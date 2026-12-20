namespace DevelopmentTeamHub.Core;

/// <summary>工作空间内的共享正文、分发和个人回执用例。</summary>
public sealed partial class HubSystem
{
    #region 发送及回复

    /// <summary>一次发送只生成一份正文，任一目标缺失时不向其余成员部分投递。</summary>
    /// <param name="targets">收件成员代号。</param>
    /// <param name="subject">通信主题。</param>
    /// <param name="body">原始内容。</param>
    /// <param name="parent">回复对象，普通来信为空。</param>
    /// <param name="copies">仅供查阅的抄送成员，不产生即时提醒。</param>
    /// <returns>包含消息标识的原始正文。</returns>
    public MessageSnapshot Send(IEnumerable<string> targets, string subject, string body, string? parent = null, IEnumerable<string>? copies = null) =>
        SendContact(targets, subject, body, copies, parent, null, null, false);

    /// <summary>在同一事务中逐人核实发送依据，包括抄送。回复沿用原始上下文并复查当前权限。</summary>
    /// <param name="targets">主送人。</param>
    /// <param name="subject">主题。</param>
    /// <param name="body">正文。</param>
    /// <param name="copies">抄送人。</param>
    /// <param name="parent">回复时的原始消息。</param>
    /// <param name="grant">直联约定编号。</param>
    /// <param name="task">本次直接协作的任务。</param>
    /// <param name="inspect">是否由所辖上级发起检查。</param>
    /// <returns>已记录发送依据的消息。</returns>
    public MessageSnapshot SendContact(IEnumerable<string> targets, string subject, string body, IEnumerable<string>? copies,
        string? parent, string? grant, string? task, bool inspect)
    {
        // 1. 同一请求内部去重。新请求即使文字相同也仍是独立的消息。
        var sender = Identify().Id;
        var primary = targets.ToHashSet(StringComparer.Ordinal);
        var recipients = primary.Union(copies ?? [], StringComparer.Ordinal).ToArray();
        if (recipients.Length == 0) throw new HubException("missing_recipient", "请指定接收成员 --to。");
        foreach (var id in recipients) RequireMember(id);
        if (string.IsNullOrWhiteSpace(body)) throw new HubException("missing_text", "请提供消息内容。");
        if (parent is not null && (recipients.Length != 1 || Letter(parent).Message.Sender != recipients[0]))
            throw new HubException("invalid_reply", "回复只能发给原发件人。");

        // 2. 先对全部收件人完成判定。限定直联和越级检查只在管理空间内使用。
        string? inspector = inspect ? sender : null;
        if (IsManaged)
        {
            if (parent is not null)
            {
                (grant, inspector) = Organization.GetContact(parent);
                task = grant is null ? null : GetContactGrant(grant).Task;
            }
            CheckContact(sender, recipients, grant, task, inspector);
        }
        else if (grant is not null || task is not null || inspect)
            throw new HubException("not_managed", "自由空间直接使用 send，无需指定组织授权。");

        // 3. 正文、联系依据、收件关系和增量索引同事务提交。
        var message = new MessageSnapshot("m-" + Guid.NewGuid().ToString("N"), sender, subject, body, parent, now);
        storage.AddLetter(message, recipients);
        if (grant is not null || inspector is not null) Organization.AddContact(message.Id, grant, inspector);
        foreach (var id in recipients)
            Notify(id, sender, primary.Contains(id) ? "message.received" : "message.copy", message.Id, subject, primary.Contains(id));
        return message;
    }

    /// <summary>检查消息路径，直联只核对客观字段，文字内容仍由协作者遵守约定。</summary>
    /// <param name="sender">实际发件成员。</param>
    /// <param name="recipients">合并后的主送和抄送对象。</param>
    /// <param name="grant">可选的直联授权。</param>
    /// <param name="task">工作范围。</param>
    /// <param name="inspector">检查会话原发起人。</param>
    private void CheckContact(string sender, string[] recipients, string? grant, string? task, string? inspector)
    {
        // 1. 约定必须同时指定人、任务和仍然有效的授权。回复也不能延续过期许可。
        var source = ActivePosition(sender);
        if (grant is not null || task is not null)
        {
            if (grant is null || task is null || inspector is not null)
                throw new HubException("contact_scope", "限定直联同时指定 --grant 和 --task，与 --inspect 分开。");
            var permit = GetContactGrant(grant);
            if (permit.State != "active" || GetWork(permit.Task).State == "done")
                throw new HubException("grant_inactive", "直联未生效或已终止，请经直属负责人协调。");
            var partner = sender == permit.First ? permit.Second : sender == permit.Second ? permit.First : null;
            if (permit.Task != task || recipients.Length != 1 || recipients[0] != partner)
                throw new HubException("contact_scope", "直联仅限约定的任务和双方，不可转授或添加其他收件人。");
            ActivePosition(recipients[0]);
            return;
        }

        // 2. 检查仅由上级发起，原收件人可沿原消息回答。调组后重新判断上下级关系。
        if (inspector is not null)
        {
            var rules = new ReportingRules(Organization.GetPositions());
            if (recipients.Any(id => inspector == sender ? !rules.IsAbove(inspector, id)
                    : id != inspector || !rules.IsAbove(inspector, sender)))
                throw new HubException("not_superior", "越级检查仅限所辖下级及原检查的直接回复。");
            return;
        }

        // 3. 普通消息只沿直属关系或负责人间传递，抄送同样受约束。
        foreach (var id in recipients)
            if (!ReportingRules.CanCommunicate(source, ActivePosition(id)))
                throw new HubException("contact_required", $"与 {id} 未建立日常联系。请提供有效直联，或经 {source.Manager ?? "所属负责人"} 协调。");
    }

    /// <summary>只回复原作者，不默认抄送其他接收人。</summary>
    /// <param name="id">本人收到的消息。</param>
    /// <param name="body">回复内容。</param>
    /// <returns>带有父消息引用的新信。</returns>
    public MessageSnapshot Reply(string id, string body)
    {
        // 1. 确认接收关系后复用原主题。
        var letter = Letter(id);
        if (!letter.Receipts.Any(row => row.Agent == Identify().Id))
            throw new HubException("not_recipient", "仅收件人可以回复该信。");
        return Send([letter.Message.Sender], letter.Message.Subject, body, id);
    }

    #endregion

    #region 查阅与接手

    /// <summary>查阅收发范围内的一封消息，不变更回执。</summary>
    /// <param name="id">消息代号。</param>
    /// <returns>可见正文及回执。</returns>
    public LetterSnapshot Letter(string id) => storage.GetLetter(Identify().Id, id)
        ?? throw new HubException("missing_message", "个人记录中没有这封信。");

    /// <summary>显式记录阅读或接手，重复操作保留最初时间并避免重复通知。</summary>
    /// <param name="id">消息代号。</param>
    /// <param name="accept">为真时记录接手并同时确认阅读。</param>
    /// <returns>本人对应的回执。</returns>
    public ReceiptSnapshot Receive(string id, bool accept)
    {
        // 1. 自己的回执变化不能替同组成员签收。
        var agent = Identify().Id;
        var letter = Letter(id);
        var old = letter.Receipts.FirstOrDefault(row => row.Agent == agent)
            ?? throw new HubException("not_recipient", "本人不在收件名单中。");
        var receipt = storage.MarkLetter(agent, id, accept, now);
        // 2. 只在首次接手时给作者增加一条可查询的状态，不产生回执风暴。
        storage.ResolveSignals("message.received", id, agent);
        if (old.AcceptedAt is null && receipt.AcceptedAt is not null)
            Notify(letter.Message.Sender, agent, "message.accepted", id, letter.Message.Subject, false);
        return receipt;
    }

    #endregion
}
