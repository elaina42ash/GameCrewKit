namespace DevelopmentTeamHub.Core;

/// <summary>单次 CLI 进程内的协作用例入口。所有读写共用当前空间的一个事务。</summary>
/// <remarks>事务提交和外部线程投递分别由调用入口及宿主负责，系统不依赖具体数据库或客户端。</remarks>
public sealed partial class HubSystem
{
    #region 运行上下文

    // 本次调用的唯一事务视图。
    private readonly IHubDataStorage storage;
    // 本次调用的宿主会话，不能被当作新增权限。
    private readonly string session;
    // 业务变更使用同一 UTC 时点，严格顺序由数据库序号确定。
    private readonly string now;

    /// <summary>组装工作空间入口。身份读取在当前事务内完成。</summary>
    /// <param name="storage">调用方持有的事务。</param>
    /// <param name="session">宿主会话标识。</param>
    public HubSystem(IHubDataStorage storage, string session)
    {
        this.storage = storage;
        this.session = session;
        now = DateTimeOffset.UtcNow.ToString("O");
    }

    /// <summary>读取本人当前的有效身份。未接入和已离岗线程不能冒用历史绑定。</summary>
    /// <returns>本人名册记录。</returns>
    public AgentSnapshot Identify() => storage.FindSession(session)
        ?? throw new HubException("not_bound", "本线程在当前空间没有生效绑定，请确认项目和交接记录。");

    /// <summary>读取一名真实登记成员，无活动线程时仍允许向其邮箱留言。</summary>
    /// <param name="id">稳定代号。</param>
    /// <returns>名册快照。</returns>
    private AgentSnapshot RequireMember(string id) => storage.GetMember(id)
        ?? throw new HubException("unknown_agent", $"名册中没有成员 {id}，请核对 members。");

    #endregion

    #region 名册与会话

    /// <summary>创建新的成员绑定。对同一身份的精确重复登记不产生额外历史。</summary>
    /// <param name="id">稳定代号。</param>
    /// <param name="name">显示名。</param>
    /// <param name="team">团队名。</param>
    /// <param name="role">岗位名称。</param>
    /// <returns>当前绑定。</returns>
    public AgentSnapshot Join(string id, string name, string? team, string? role)
    {
        // 1. 新人、重复登记和替换旧会话分开处理，不能用同名注册覆盖在岗员工。
        var member = new AgentSnapshot(id, name, team, role, session);
        var old = storage.GetMember(id);
        if (old == member) return old;
        if (old is not null) throw new HubException("agent_exists", "该代号已经登记。换线程时请用 rebind 并核对旧会话。");
        if (storage.FindSession(session) is not null) throw new HubException("session_in_use", "本线程已有成员身份。");

        // 2. 管理模式只能消费指定线程的邀请，自由模式保留原登记契约。
        var position = IsManaged ? TakeInvitation(id) : null;
        storage.AddMember(member, now);
        if (position is not null)
        {
            Organization.SavePosition(position);
            RecordOrganization(id, "join", id, position.Manager, position.IsManager ? "负责人接手" : "成员接手");
        }
        return member;
    }

    /// <summary>从新线程接续既有成员，保留全部邮箱、任务、进度与回执。</summary>
    /// <param name="id">接续的成员。</param>
    /// <param name="previous">调用方从名册核实的旧会话，已离岗则为空。</param>
    /// <returns>新线程的有效绑定。</returns>
    public AgentSnapshot Rebind(string id, string? previous)
    {
        // 1. 只有旧绑定尚未变化才能消费这次交接。
        var member = RequireMember(id);
        if (member.Session != previous) throw new HubException("stale_session", "预期的旧线程和当前名册不同，未执行交接。");
        if (member.Session == session) return member;
        if (storage.FindSession(session) is not null) throw new HubException("session_in_use", "目标线程已有成员身份。");

        // 2. 管理空间另查新会话的核准记录。知道旧会话编号本身不能接管主管身份。
        if (IsManaged)
        {
            var position = ActivePosition(id);
            if (position.NextSession != session)
                throw new HubException("session_not_authorized", "请先由直属负责人核准目标会话，顶层负责人由本人预先核准。");
            Organization.SavePosition(position with { NextSession = null });
            RevokeRelatedGrants(id, "线程接续，需重新核对直联", id);
            RecordOrganization(id, "rebind", id, position.Manager, "新会话已接手，原会话停用");
        }

        // 3. 不复制邮箱或重置游标，以成员身份继续处理。
        storage.ChangeSession(id, previous, session, now);
        return member with { Session = session };
    }

    /// <summary>本人离岗，撤销当前线程绑定，留存名册和所有工作记录。</summary>
    /// <returns>无活动会话的成员记录。</returns>
    public AgentSnapshot Leave()
    {
        // 1. 不删除线程、任务或消息，只结束本人会话。
        var member = Identify();
        if (IsManaged)
        {
            var position = ActivePosition(member.Id);
            if (position.Manager is null && position.NextSession is null)
                throw new HubException("successor_required", "顶层负责人请先核准接续线程，或用 org replace 完成管理权交接。");
            RevokeRelatedGrants(member.Id, "线程离开，待接续后重核", member.Id);
            RecordOrganization(member.Id, "leave", member.Id, position.Manager, "会话离开，任职及未结工作保留");
        }

        // 2. 会话结束不删除任职、历史署名或个人信件。
        storage.ChangeSession(member.Id, session, null, now);
        return member with { Session = null };
    }

    #endregion

    #region 事务内变化与增量同步

    /// <summary>为某个成员追加索引，自己的变更不触发自我唤醒。</summary>
    /// <param name="target">接收成员。</param>
    /// <param name="sender">来源成员。</param>
    /// <param name="kind">事实类型。</param>
    /// <param name="reference">对象代号。</param>
    /// <param name="summary">给接收人的简要说明。</param>
    /// <param name="signal">是否需要生成外部提醒建议。</param>
    private void Notify(string target, string sender, string kind, string reference, string summary, bool signal = true)
    {
        // 1. 只写本地时间线，未登记任何宿主投递成功的结论。
        storage.AppendChange(target, new ChangeSnapshot(0, sender, kind, reference, summary, now), signal && target != sender);

        // 2. 跨组待办的转达方也能从 wait 或增量得知需要查 pending。仅给目标代号，不复制原件或私信。
        if (!IsManaged || !signal || target == sender || kind == "message.received") return;
        if (Organization.GetPosition(target) is not { IsRetired: false } recipient) return;
        var relay = ReportingRules.ReminderOwner(Organization.GetPosition(sender), recipient);
        if (relay is not null && relay != sender && relay != target)
            storage.AppendChange(relay, new ChangeSnapshot(0, sender, "relay.pending", target, "请核对当前待提醒列表", now), false);
    }

    /// <summary>可先确认此前已处理的页面，再读取增量。未显式确认时可以重放。</summary>
    /// <param name="confirm">已处理的本人成员游标。</param>
    /// <param name="after">指定重放起点，默认使用持久游标。</param>
    /// <param name="limit">可选的返回条数。</param>
    /// <returns>本次变化及建议确认位置。</returns>
    public SyncResult Sync(long? confirm, long? after, int? limit)
    {
        // 1. 分离消费确认与读取，避免工具输出中断时丢失通知。
        var agent = Identify().Id;
        if (confirm.HasValue) storage.ConfirmCursor(agent, confirm.Value);
        var cursor = storage.GetCursor(agent);
        var start = after ?? cursor;
        var rows = storage.GetChanges(agent, start, limit);
        return new SyncResult(cursor, rows.Count == 0 ? start : rows[^1].Sequence, rows);
    }

    /// <summary>登记本次宿主实际提示覆盖的增量范围，避免迟到的回执抹掉新通知。</summary>
    /// <param name="target">收件成员。</param>
    /// <param name="expectedSession">实际接收提醒的外部会话。</param>
    /// <param name="through">已发送提醒的最高变更序号。</param>
    /// <returns>本次解除的提醒条数。不会代替对方确认收件。</returns>
    public int Notified(string target, string expectedSession, long through)
    {
        // 1. 换岗后不能拿旧线程的投递结果关闭新线程的提醒。
        var agent = Identify().Id;
        if (RequireMember(target).Session != expectedSession)
            throw new HubException("stale_session", "接收线程已变化，请重新核对 pending。");
        if (!IsManaged) return storage.MarkNotified(agent, target, through);

        // 2. 核对当前转达路径，旧授权或旧主管手中的回执不能代为消除新提醒。
        var signals = RoutedSignals(agent).Where(s => s.Recipient == target && s.Sequence <= through).ToArray();
        if (!signals.Any(s => s.Sequence == through)) return 0;
        return signals.Sum(s => Organization.ResolveSignal(s.Sequence));
    }

    #endregion
}
