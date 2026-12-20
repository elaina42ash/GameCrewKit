using System.Globalization;

namespace DevelopmentTeamHub.Core;

/// <summary>限定直联由组织关系决定签发者，授权对象与事项不随消息转发扩散。</summary>
public sealed partial class HubSystem
{
    #region 授权和会签

    /// <summary>为两名在岗成员提出一项任务内的直联。共同上级可直接确认，否则等待另一组负责人会签。</summary>
    /// <param name="id">新授权的唯一编号。</param>
    /// <param name="first">第一名成员。</param>
    /// <param name="second">第二名成员。</param>
    /// <param name="task">尚未完成的任务。</param>
    /// <param name="scope">双方允许核对的事项。</param>
    /// <param name="until">可选的截止时刻，包含秒及明确时区。</param>
    /// <returns>已生效或待会签的直联记录。</returns>
    public ContactGrantSnapshot GrantContact(string id, string first, string second, string task, string scope, string? until)
    {
        // 1. 一次约定只涉及两人。到期后不可复用原编号扩大范围。
        var actor = ManagerPosition(Identify().Id).Agent;
        if (Organization.GetGrant(id) is not null)
            throw new HubException("grant_exists", "授权编号已使用，请核实原约定。");
        if (first == second || string.IsNullOrWhiteSpace(scope))
            throw new HubException("invalid_grant", "请明确两名不同的成员和协作事项。");
        if (GetWork(task).State == "done")
            throw new HubException("task_finished", "任务已结束，请选择仍在进行的工作。");
        var end = NormalizeDeadline(until);
        var left = ActivePosition(first);
        var right = ActivePosition(second);

        // 2. 同一上级可统一安排。分别带队时，仅一方同意不能开放跨组直联。
        var rules = new ReportingRules(Organization.GetPositions());
        string? approver = null;
        if (!(rules.IsAbove(actor, first) && rules.IsAbove(actor, second)))
        {
            var other = left.Manager == actor ? right : right.Manager == actor ? left : null;
            if (other?.Manager is null)
                throw new HubException("not_grant_manager", "需由双方直属负责人会签，或由共同上级统一安排。");
            approver = ManagerPosition(other.Manager).Agent;
        }

        // 3. 仅会签需要下一位立即行动。双方可以从工作入口查询约定。
        var grant = new ContactGrantSnapshot(id, first, second, task, scope, end, actor, approver,
            approver is null ? "active" : "pending", 1, null, now);
        SaveGrantDecision(grant, actor);
        return grant;
    }

    /// <summary>确认或撤销当前版本的授权。过期和任务结束都不能继续会签。</summary>
    /// <param name="id">授权编号。</param>
    /// <param name="version">本次决定依据的版本。</param>
    /// <param name="approve">确认待会签约定时为真，撤销时为假。</param>
    /// <param name="note">判断依据，撤销时提供。</param>
    /// <returns>变更后的约定。</returns>
    public ContactGrantSnapshot DecideGrant(string id, long version, bool approve, string? note)
    {
        // 1. 将迟到的决定与已经撤销的版本区分开。
        var actor = ManagerPosition(Identify().Id).Agent;
        var grant = GetContactGrant(id);
        if (grant.Version != version) throw new HubException("stale_grant", "直联版本已变化，请重新核对。");
        if (grant.State is not ("pending" or "active") || (approve && grant.State != "pending"))
            throw new HubException("grant_inactive", $"当前授权为 {grant.State}，无法执行该操作。");
        if (actor != grant.Approver && (approve || actor != grant.Issuer))
            throw new HubException("not_grant_manager", "请由指定的会签人确认，或由签发、会签负责人撤销。");

        // 2. 会签后仍以原任务、对象和期限为准。
        var next = grant with { State = approve ? "active" : "revoked", Version = version + 1, Note = note, At = now };
        SaveGrantDecision(next, actor);
        return next;
    }

    /// <summary>将截止时间统一为可按字典序比较的 UTC 往返格式。</summary>
    /// <param name="value">带 Z 或时区偏移的绝对时间，省略时随任务结束。</param>
    /// <returns>绝对截止时刻或空。</returns>
    private string? NormalizeDeadline(string? value)
    {
        if (value is null) return null;
        // 1. 拒绝隐含本机时区的时间，避免换机后各自解释。
        if (!DateTimeOffset.TryParseExact(value,
            ["yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", "O"],
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date))
            throw new HubException("invalid_deadline", "请提供含秒和时区的截止时间，如 2030-01-01T08:00:00+08:00。");
        var end = date.ToString("O", CultureInfo.InvariantCulture);
        if (string.CompareOrdinal(end, now) <= 0) throw new HubException("invalid_deadline", "截止时间必须晚于本次决定。");
        return end;
    }

    #endregion

    #region 有效性和收回

    /// <summary>读取一份包含实际有效性的约定。</summary>
    /// <param name="id">授权编号。</param>
    /// <returns>当前时点的有效状态，查询不修改数据库。</returns>
    public ContactGrantSnapshot GetContactGrant(string id) =>
        EffectiveGrant(Organization.GetGrant(id) ?? throw new HubException("missing_grant", "未找到这项直联约定。"));

    /// <summary>读取当前任务授权及其到期状态。</summary>
    /// <returns>包括已到期记录的顺序快照。</returns>
    public IReadOnlyList<ContactGrantSnapshot> GetContactGrants() =>
        Organization.GetGrants().Select(EffectiveGrant).ToList().AsReadOnly();

    /// <summary>在没有后台计时器的前提下检查当前时间。</summary>
    /// <param name="grant">已持久化的约定。</param>
    /// <returns>到期状态仅在本次读取中推断。</returns>
    private ContactGrantSnapshot EffectiveGrant(ContactGrantSnapshot grant) =>
        grant.State is "active" or "pending" && grant.Until is not null && string.CompareOrdinal(grant.Until, now) <= 0
            ? grant with { State = "expired" } : grant;

    /// <summary>按实际状态维护会签待办及双方的可查记录。</summary>
    /// <param name="grant">已核对本次修订号的约定。</param>
    /// <param name="actor">实际决定者或触发任务关闭的人。</param>
    private void SaveGrantDecision(ContactGrantSnapshot grant, string actor)
    {
        // 1. 撤销时停止历史消息的催办，不删除个人邮箱和旧证据。
        Organization.SaveGrant(grant);
        storage.ResolveSignals("grant.", grant.Id, null);
        if (grant.State is "revoked" or "closed") Organization.ResolveGrantSignals(grant.Id);

        // 2. 会签收件人只产生一条需要处理的提醒。
        foreach (var id in new[] { grant.First, grant.Second, grant.Issuer, grant.Approver }.OfType<string>().Distinct(StringComparer.Ordinal))
            if (id != actor)
                Notify(id, actor, "grant." + grant.State, grant.Id, grant.Task, grant.State == "pending" && id == grant.Approver);
    }

    /// <summary>判断身份变化是否涉及该项直联。</summary>
    /// <param name="grant">待核对的直联。</param>
    /// <param name="agent">即将变化的成员。</param>
    /// <returns>参与人或负责人发生变化时为真。</returns>
    private static bool Involves(ContactGrantSnapshot grant, string agent) =>
        grant.First == agent || grant.Second == agent || grant.Issuer == agent || grant.Approver == agent;

    /// <summary>成员换岗、接续或离开时，原任职相关的未结直联需要重新确认。</summary>
    /// <param name="agent">被调整的成员。</param>
    /// <param name="reason">本次收回原因。</param>
    /// <param name="actor">执行人。</param>
    private void RevokeRelatedGrants(string agent, string reason, string actor)
    {
        // 1. 下级随主管转组时，共同上级的旧统筹范围也可能变化。
        var rules = new ReportingRules(Organization.GetPositions());
        foreach (var grant in GetContactGrants().Where(g => g.State is "active" or "pending"))
            if (Involves(grant, agent) || (grant.Approver is null &&
                (!rules.IsAbove(grant.Issuer, grant.First) || !rules.IsAbove(grant.Issuer, grant.Second))))
                SaveGrantDecision(grant with { State = "revoked", Version = grant.Version + 1, Note = reason, At = now }, actor);
    }

    /// <summary>正式任务的交接和完成会终止依附于该工作的约定。</summary>
    /// <param name="task">任务编号。</param>
    /// <param name="actor">执行任务操作的人。</param>
    /// <param name="finished">正常结案时为真，改派时为假。</param>
    private void CloseTaskGrants(string task, string actor, bool finished)
    {
        foreach (var grant in GetContactGrants().Where(g => g.Task == task && g.State is "active" or "pending"))
            SaveGrantDecision(grant with { State = finished ? "closed" : "revoked", Version = grant.Version + 1,
                Note = finished ? "关联任务已完成" : "任务改派，需重新确认", At = now }, actor);
    }

    #endregion
}
