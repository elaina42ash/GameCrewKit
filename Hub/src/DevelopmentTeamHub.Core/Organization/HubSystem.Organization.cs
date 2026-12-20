namespace DevelopmentTeamHub.Core;

/// <summary>在当前工作空间内建立任职和会话接续依据。</summary>
public sealed partial class HubSystem
{
    #region 当前组织

    /// <summary>真实存储布局决定模式，单条命令不能临时切换。</summary>
    public bool IsManaged => storage.Organization is not null;

    /// <summary>只允许在明确建立的组织空间使用任职写入。</summary>
    private IOrganizationDataStorage Organization => storage.Organization
        ?? throw new HubException("not_managed", "此空间为自由协作模式。请在独立的新空间使用 init --managed。");

    /// <summary>获得当前管理视图的人员范围。自由空间按原规则共享，执行人只看自己，负责人看本组及下级。</summary>
    /// <returns>在岗人员的独立名册快照，包含暂离会话者。</returns>
    public IReadOnlyList<AgentSnapshot> GetOverviewMembers()
    {
        // 1. 管理视图基于汇报关系，不能用相同部门名代替管理关系。
        var actor = Identify().Id;
        var members = storage.GetMembers();
        if (!IsManaged) return members;
        var rules = new ReportingRules(Organization.GetPositions());
        return members.Where(m => rules.Covers(actor, m.Id)).ToList().AsReadOnly();
    }

    /// <summary>读取有效任职，离职历史不能再用于调度。</summary>
    /// <param name="id">成员代号。</param>
    /// <returns>仍在任的组织记录。</returns>
    private PositionSnapshot ActivePosition(string id) =>
        Organization.GetPosition(id) is { IsRetired: false } position ? position
            : throw new HubException("not_active", $"成员 {id} 尚未在岗或已结束任职，请核对 org show。");

    /// <summary>依据真实任职判断当前是否可以带队。</summary>
    /// <param name="id">成员代号。</param>
    /// <returns>负责人任职记录。</returns>
    private PositionSnapshot ManagerPosition(string id) =>
        ActivePosition(id) is { IsManager: true } manager ? manager
            : throw new HubException("not_manager", $"成员 {id} 没有带队职责。工作需求请用 request create 交直属负责人。");

    /// <summary>检查给指定成员派工的唯一直属关系。</summary>
    /// <param name="actor">发起人。</param>
    /// <param name="target">拟调度对象。</param>
    private void RequireDirectManager(string actor, string target)
    {
        // 1. 旧任务创建人、工作接收人和临时直联人均不因此获得调度权。
        var member = ActivePosition(target);
        if (member.Manager != actor)
            throw new HubException("not_direct_manager",
                $"不能直接调度 {target}。其直属负责人为 {member.Manager ?? "制作人"}。请提交工作请求或由负责人协调。");
        ManagerPosition(actor);
    }

    /// <summary>将一项实际生效的组织决定和相关成员的增量放进同一事务。</summary>
    /// <param name="actor">操作者。</param>
    /// <param name="operation">操作名。</param>
    /// <param name="member">原任职或受影响的代号。</param>
    /// <param name="target">接任人或负责人。</param>
    /// <param name="note">决定依据。</param>
    /// <returns>可以回查的历史条目。</returns>
    private OrganizationStepSnapshot RecordOrganization(string actor, string operation, string member, string? target, string note)
    {
        // 1. 版本从当前写事务读取，不使用本机时钟排序。
        var step = new OrganizationStepSnapshot(Organization.GetOrganizationVersion() + 1, actor, operation, member, target, note, now);
        Organization.AddOrganizationStep(step);
        foreach (var id in new[] { member, target }.OfType<string>().Distinct(StringComparer.Ordinal))
            if (id != actor && Organization.GetPosition(id) is { IsRetired: false })
                Notify(id, actor, "org." + operation, member, note, false);
        return step;
    }

    #endregion

    #region 邀请及接手

    /// <summary>在未绑定的目标线程上预留一次本人直属任职。</summary>
    /// <param name="agent">新代号。</param>
    /// <param name="targetSession">负责人已核实的目标会话。</param>
    /// <param name="leads">是否授权此成员带队。</param>
    /// <returns>尚未被新成员接收的邀请。</returns>
    public InvitationSnapshot Invite(string agent, string targetSession, bool leads)
    {
        // 1. 不能借岗位名称、重复代号或已有会话增加管理权。
        var actor = ManagerPosition(Identify().Id).Agent;
        if (storage.GetMember(agent) is not null || Organization.GetInvitations().Any(i => i.Agent == agent))
            throw new HubException("agent_exists", "该代号已使用或已有待接手邀请。");
        RequireAvailableSession(targetSession);

        // 2. 接受者登记前不建立可派工成员或假定已接手。
        var invite = new InvitationSnapshot(agent, actor, leads, targetSession);
        Organization.AddInvitation(invite);
        RecordOrganization(actor, "invite", agent, actor, leads ? "邀请带队" : "邀请执行");
        return invite;
    }

    /// <summary>检查会话是否已经绑定或由另一项接续保留。</summary>
    /// <param name="targetSession">规范化后的目标会话。</param>
    private void RequireAvailableSession(string targetSession)
    {
        if (storage.FindSession(targetSession) is not null
            || Organization.GetInvitations().Any(i => i.Session == targetSession)
            || Organization.GetPositions().Any(p => p.NextSession == targetSession))
            throw new HubException("session_in_use", "目标线程已绑定或已被一次邀请、接续占用。");
    }

    /// <summary>决定首次登记时的直属关系。只有全新管理空间的首位成员为顶层负责人。</summary>
    /// <param name="id">拟登记成员。</param>
    /// <returns>与本次会话匹配的有效任职。</returns>
    private PositionSnapshot TakeInvitation(string id)
    {
        // 1. 创建者与第一次建表处在同一事务，后续 init 和 join 使用同一检查。
        if (Organization.GetOrganizationVersion() == 0 && storage.GetMembers().Count == 0)
            return new PositionSnapshot(id, null, true, false, null);
        var invitation = Organization.GetInvitations().SingleOrDefault(i => i.Agent == id && i.Session == session)
            ?? throw new HubException("invitation_required", "请让直属负责人用 org invite 核对本会话及成员代号。");

        // 2. 接手时再次核实上级，消费专属邀请。
        ManagerPosition(invitation.Manager);
        Organization.RemoveInvitation(id);
        return new PositionSnapshot(id, invitation.Manager, invitation.IsManager, false, null);
    }

    /// <summary>为同一成员核准替换线程，旧线程仍工作到新线程明确接手。</summary>
    /// <param name="agent">仍在任的成员。</param>
    /// <param name="targetSession">允许接手的新会话。</param>
    /// <returns>接续决定，尚未切换持有人。</returns>
    public OrganizationStepSnapshot AuthorizeSession(string agent, string targetSession)
    {
        // 1. 直属负责人决定接续。顶层负责人可为自己的替换线程预先安排。
        var actor = Identify().Id;
        var current = ActivePosition(agent);
        if (current.Manager is not null || agent != actor) RequireDirectManager(actor, agent);
        RequireAvailableSession(targetSession);

        // 2. 仅保存指定会话，接手时还需核对旧会话。
        Organization.SavePosition(current with { NextSession = targetSession });
        return RecordOrganization(actor, "authorize", agent, current.Manager, "已核准接续线程，待核实旧线程停写");
    }

    /// <summary>撤回尚未接手的岗位邀请或线程接续。</summary>
    /// <param name="agent">拟接手的成员代号。</param>
    /// <returns>撤销依据。</returns>
    public OrganizationStepSnapshot CancelInvitation(string agent)
    {
        // 1. 尚未成为成员时由原邀请者撤销。
        var actor = Identify().Id;
        var invite = Organization.GetInvitations().SingleOrDefault(i => i.Agent == agent);
        if (invite is not null && invite.Manager == actor) Organization.RemoveInvitation(agent);
        else if (Organization.GetPosition(agent) is { NextSession: not null } current &&
                 (current.Manager ?? current.Agent) == actor)
            Organization.SavePosition(current with { NextSession = null });
        else throw new HubException("no_invitation", "没有由你负责的未接手邀请或线程接续。");

        // 2. 撤回不能中断当前有效线程。
        return RecordOrganization(actor, "cancel", agent, null, "撤销未接手的安排");
    }

    #endregion
}
