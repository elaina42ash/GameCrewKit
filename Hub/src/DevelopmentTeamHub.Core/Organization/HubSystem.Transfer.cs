using System.Security.Cryptography;
using System.Text.Json;

namespace DevelopmentTeamHub.Core;

/// <summary>组织调整以一次核对过的清单为边界。在同一写事务切换人员、工作、验收与请求。</summary>
public sealed partial class HubSystem
{
    #region 交接核对

    /// <summary>列出任职变动会影响的下级、待接手邀请、开放工作、请求及直联。</summary>
    /// <param name="agent">被核对的成员。</param>
    /// <returns>独立快照，凭据只用于识别清单变化，不授予变更权。</returns>
    public TransferImpactSnapshot GetTransferImpact(string agent)
    {
        // 1. 只允许本人和其管理链查看接续清单，不读他人信件。
        var actor = Identify().Id;
        var position = ActivePosition(agent);
        var positions = Organization.GetPositions();
        var rules = new ReportingRules(positions);
        if (!rules.Covers(actor, agent)) throw new HubException("not_superior", "仅本人及所辖上级可核对交接清单。");
        var reports = positions.Where(p => !p.IsRetired && p.Manager == agent).Select(p => p.Agent).ToList().AsReadOnly();
        var invitations = Organization.GetInvitations().Where(i => i.Manager == agent).ToList().AsReadOnly();
        var tasks = storage.GetTasks().Where(t => t.State != "done" &&
            (t.Owner == agent || t.Reviewer == agent || t.Creator == agent)).ToList().AsReadOnly();
        var allRequests = WorkRequests.GetWorkRequests();
        var requests = allRequests.Where(r => r.State is "open" or "assigned" &&
            (r.Contact == agent || r.Decider == agent)).ToList().AsReadOnly();

        // 2. 跨组统筹时还要看到下级可能随调组失效的约定。
        var related = tasks.Where(t => t.Owner == agent).Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        var grants = GetContactGrants().Where(g => g.State is "active" or "pending" &&
            (Involves(g, agent) || related.Contains(g.Task) || rules.IsAbove(agent, g.First) || rules.IsAbove(agent, g.Second)))
            .ToList().AsReadOnly();

        // 3. 下游任务可能属于另一个部门，既要出现在清单中，也要参与实际切换前的复核。
        var waiting = GetWaitingMembers(agent, tasks, allRequests, grants).Where(row => row.Agent != agent)
            .Distinct().OrderBy(row => row.Agent, StringComparer.Ordinal).ThenBy(row => row.Kind, StringComparer.Ordinal)
            .ThenBy(row => row.Reference, StringComparer.Ordinal).ThenBy(row => row.DependsOn, StringComparer.Ordinal)
            .ToList().AsReadOnly();
        var basis = new { version = Organization.GetOrganizationVersion(), position, reports, invitations, tasks, requests, grants, waiting };
        var check = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(basis)));
        return new TransferImpactSnapshot(position, reports, invitations, tasks, requests, grants, waiting, check);
    }

    /// <summary>从明确的协作关系提取等待方，不将同组、抄送或历史派工人当作当前责任。</summary>
    /// <param name="agent">交接成员。</param>
    /// <param name="tasks">相关的未结任务。</param>
    /// <param name="requests">包含跨组交付来源的工作请求。</param>
    /// <param name="grants">与本次交接相关的直联。</param>
    /// <returns>每项等待的成员及可追溯的依据。</returns>
    private IEnumerable<WaitingMemberSnapshot> GetWaitingMembers(string agent, IReadOnlyList<WorkItemSnapshot> tasks,
        IReadOnlyList<WorkRequestSnapshot> requests, IReadOnlyList<ContactGrantSnapshot> grants)
    {
        // 1. 待决定和待验收分别指向当前联系人及交稿者，避免误认最初的发起人。
        foreach (var grant in grants.Where(g => g.State == "pending" && g.Approver == agent))
            yield return new WaitingMemberSnapshot(grant.Issuer, "approval", grant.Id, null);
        var involved = tasks.Where(t => t.Owner == agent || t.Reviewer == agent).ToDictionary(t => t.Id, StringComparer.Ordinal);
        foreach (var request in requests)
        {
            if (request.State == "open" && request.Decider == agent)
                yield return new WaitingMemberSnapshot(request.Contact, "request", request.Id, null);
            if (request.State == "assigned" && request.Task is { } work && involved.ContainsKey(work))
                yield return new WaitingMemberSnapshot(request.Contact, "delivery", request.Id, work);
        }

        // 2. 同一名成员可能等待多项输入，保留每条直接依赖及真正被阻塞的工作编号。
        foreach (var work in involved.Values)
        {
            if (work.State == "submitted" && work.Reviewer == agent)
                yield return new WaitingMemberSnapshot(work.Owner, "review", work.Id, null);
            foreach (var downstream in storage.GetDependents(work.Id).Where(t => t.State == "blocked"))
                yield return new WaitingMemberSnapshot(downstream.Owner, "dependency", downstream.Id, work.Id);
        }
    }

    /// <summary>在实际提交事务中重读交接范围。</summary>
    /// <param name="agent">被调整的成员。</param>
    /// <param name="check">核对时取得的清单指纹。</param>
    /// <returns>仍与原决定相符的记录。</returns>
    private TransferImpactSnapshot RequireImpact(string agent, string check)
    {
        var actual = GetTransferImpact(agent);
        if (actual.Check != check)
            throw new HubException("stale_impact", "核对后组织或待办已有变化。请重新检查 org impact，再决定如何交接。");
        return actual;
    }

    #endregion

    #region 调组与职责调整

    /// <summary>按已核对的组织决定切换直属负责人，保留任职和该成员的实际成果。</summary>
    /// <param name="agent">被调整的成员。</param>
    /// <param name="target">新直属负责人。</param>
    /// <param name="check">确认过的影响清单。</param>
    /// <param name="note">调整依据。</param>
    /// <returns>组织切换生效记录。</returns>
    public OrganizationStepSnapshot MoveMember(string agent, string target, string check, string note)
    {
        // 1. 当前主管或共同上级只能在可统筹的范围内调组，不允许把自己放到下级之下。
        var actor = ManagerPosition(Identify().Id).Agent;
        var impact = RequireImpact(agent, check);
        var old = impact.Position;
        ManagerPosition(target);
        var rules = new ReportingRules(Organization.GetPositions());
        if (old.Manager is null || target == agent || rules.IsAbove(agent, target))
            throw new HubException("organization_cycle", "不能形成管理环。顶层负责人更换请使用 org replace。");
        if (!rules.Covers(actor, old.Manager) || !rules.Covers(actor, target))
            throw new HubException("not_superior", "跨组调整由能够统筹双方的负责人办理。");
        if (old.Manager == target) throw new HubException("same_manager", "当前直属负责人未变化。");

        // 2. 保留执行者和进度。原主管负责的验收随管理关系切换，独立指定的验收人保持不变。
        Organization.SavePosition(old with { Manager = target, NextSession = null });
        foreach (var task in impact.Tasks.Where(t => t.Owner == agent && t.Reviewer == old.Manager))
            SwitchWork(task, agent, target, actor, note);
        foreach (var request in impact.Requests.Where(r => r.State == "open" && r.Contact == agent && r.Decider == old.Manager))
            SwitchRequest(request, target, agent, actor, note);

        // 3. 通知原主管停止旧调度，原来单独核准的联系不扩展到新关系。
        RevokeRelatedGrants(agent, note, actor);
        if (actor != old.Manager) Notify(old.Manager, actor, "org.moved", agent, note, false);
        return RecordOrganization(actor, "move", agent, target, note);
    }

    /// <summary>由直属负责人明确调整成员带队职责及名册文字，名称变化本身不授予调度权。</summary>
    /// <param name="agent">直属成员。</param>
    /// <param name="leads">是否带队，空值表示保留。</param>
    /// <param name="team">新的部门显示名，可省略。</param>
    /// <param name="role">新的岗位显示名，可省略。</param>
    /// <param name="check">已核对的清单。</param>
    /// <param name="note">变更理由。</param>
    /// <param name="name">新的显示姓名，可省略。更正姓名不更换成员身份。</param>
    /// <returns>已生效的任职记录。</returns>
    public OrganizationStepSnapshot Appoint(string agent, bool? leads, string? team, string? role, string check, string note,
        string? name = null)
    {
        // 1. 不能使待接手下级或待决定请求失去负责人。
        var actor = Identify().Id;
        RequireDirectManager(actor, agent);
        var impact = RequireImpact(agent, check);
        var old = impact.Position;
        if (leads == false && (impact.Reports.Count != 0 || impact.Invitations.Count != 0 ||
            impact.Requests.Any(r => r.Decider == agent && r.State == "open")))
            throw new HubException("outstanding_management", "请先移交下级、邀请及待决定的请求。");

        // 2. 姓名校正不影响职责、接续和通信。实际调整任职时，再让主管重新核对授权。
        var member = RequireMember(agent);
        Organization.UpdateProfile(agent, name ?? member.Name, team ?? member.Team, role ?? member.Role);
        if ((leads ?? old.IsManager) != old.IsManager || (team ?? member.Team) != member.Team || (role ?? member.Role) != member.Role)
        {
            Organization.SavePosition(old with { IsManager = leads ?? old.IsManager, NextSession = null });
            RevokeRelatedGrants(agent, note, actor);
        }
        return RecordOrganization(actor, "appoint", agent, old.Manager, note);
    }

    #endregion

    #region 离任与接替

    /// <summary>核实停写后一次性交接。未指定接替者时，由直属负责人接管管理待办，仍需制作的任务须先明确去向。</summary>
    /// <param name="agent">结束任职的成员。</param>
    /// <param name="successor">同组同级或原直属下级的接替人，单纯撤岗时为空。</param>
    /// <param name="check">本次确认的清单。</param>
    /// <param name="note">停写、接手和未尽事项的依据。</param>
    /// <returns>唯一生效的组织变更记录。</returns>
    public OrganizationStepSnapshot EndPosition(string agent, string? successor, string check, string note)
    {
        // 1. 操作者必须有权撤换原岗位。顶层负责人只能将管理权交给自己的直属成员。
        var actor = ManagerPosition(Identify().Id).Agent;
        var impact = RequireImpact(agent, check);
        var old = impact.Position;
        if (old.Manager is not null || actor != agent) RequireDirectManager(actor, agent);
        if (successor is null && (old.Manager is null || impact.Tasks.Any(t => t.Owner == agent)))
            throw new HubException("successor_required", "顶层管理权或尚在承办的任务需要接手人。请先改派，或用 org replace 指定接替者。");
        var receiver = successor ?? actor;
        if (successor is not null)
        {
            var replacement = ActivePosition(receiver);
            if (receiver == agent || (replacement.Manager != agent && replacement.Manager != old.Manager) ||
                RequireMember(receiver).Session is null)
                throw new HubException("invalid_successor", "接替者应为已接手的同级成员或原负责人的直属成员。");
            Organization.SavePosition(replacement with { Manager = old.Manager,
                IsManager = old.IsManager || replacement.IsManager, NextSession = null });
        }

        // 2. 同一生效点转移下级和待接手邀请。原主管预许的新会话先撤回，避免未来误接手。
        foreach (var id in impact.Reports.Where(id => id != receiver))
        {
            Organization.SavePosition(ActivePosition(id) with { Manager = receiver, NextSession = null });
            Notify(id, actor, "org.manager", receiver, note, false);
            RevokeRelatedGrants(id, "直属负责人变更，需复核联系", actor);
        }
        foreach (var invitation in impact.Invitations)
        {
            Organization.RemoveInvitation(invitation.Agent);
            Organization.AddInvitation(invitation with { Manager = receiver });
        }

        // 3. 接管未结执行、验收和决策。原作者与原派工人始终保留在历史中。
        foreach (var work in impact.Tasks.Where(t => t.Owner == agent || t.Reviewer == agent))
            SwitchWork(work, work.Owner == agent ? receiver : work.Owner, work.Reviewer == agent ? receiver : work.Reviewer, actor, note);
        foreach (var request in impact.Requests)
            SwitchRequest(request, request.Decider == agent ? receiver : request.Decider,
                request.Contact == agent ? receiver : request.Contact, actor, note);

        // 4. 终止旧任职。保持原邮箱私有，不将旧会话或直联授权复制到接替者。
        Organization.SavePosition(old with { Manager = null, IsRetired = true, IsManager = false, NextSession = null });
        RevokeRelatedGrants(agent, note, actor);
        if (successor is not null) RevokeRelatedGrants(receiver, "接替新任职，需复核联系", actor);
        if (RequireMember(agent).Session is { } previous) storage.ChangeSession(agent, previous, null, now);
        return RecordOrganization(actor, successor is null ? "retire" : "replace", agent, receiver, note);
    }

    #endregion

    #region 未结事项接续

    /// <summary>由执行人当前直属负责人调整未结任务的验收人，保留已有交验稿。</summary>
    /// <param name="id">正式任务编号。</param>
    /// <param name="version">需匹配的任务版本。</param>
    /// <param name="reviewer">新验收人，可由负责人本人或其直属成员承担。</param>
    /// <param name="note">调整依据。</param>
    /// <returns>调整后的任务。</returns>
    public WorkItemSnapshot ChangeReviewer(string id, long version, string reviewer, string note)
    {
        // 1. 指定验收涉及工作调度，沿用原有派工边界。
        var actor = Identify().Id;
        var task = GetWork(id);
        if (version != task.Version) throw new HubException("stale_task", "任务版本已变化。");
        if (task.State == "done") throw new HubException("wrong_state", "已完成的任务保留原验收历史。");
        RequireDirectManager(actor, task.Owner);
        if (reviewer != actor) RequireDirectManager(actor, reviewer);

        // 2. 更新实际接收待审工作的人，并使原验收凭据失效。
        SwitchWork(task, task.Owner, reviewer, actor, note);
        return GetWork(id);
    }

    /// <summary>保留交验稿与版本依据，接替正在制作的工作需重新明确接手。</summary>
    /// <param name="work">原任务。</param>
    /// <param name="owner">新执行人。</param>
    /// <param name="reviewer">新验收人。</param>
    /// <param name="actor">组织调整操作者。</param>
    /// <param name="note">调整依据。</param>
    private void SwitchWork(WorkItemSnapshot work, string owner, string reviewer, string actor, string note)
    {
        // 1. 不能因换人把原来分开的制作和验收悄悄合并。
        if (owner == reviewer && work.Owner != work.Reviewer)
            throw new HubException("review_conflict", $"任务 {work.Id} 会变为同人制作和验收，请先调整验收人或选择其他接替者。");
        var state = work.Owner != owner && work.State == "active" ? "ready" : work.State;
        var next = work with { Owner = owner, Reviewer = reviewer, State = state, Version = work.Version + 1 };
        storage.SaveTask(next, null, actor, "transfer", now);
        Organization.AddWorkTransfer(new WorkTransferSnapshot(work.Id, next.Version, work.Owner, owner, work.Reviewer, reviewer, note));
        if (work.Owner != owner) CloseTaskGrants(work.Id, actor, false);

        // 2. 交接原因和前后任按步骤版本单独保存，任务的原始交付依据继续有效。
        storage.ResolveSignals("task.", work.Id, null);
        foreach (var id in new[] { owner, reviewer, work.Owner, work.Reviewer }.Distinct(StringComparer.Ordinal))
            Notify(id, actor, "task.transfer", work.Id, note,
                (id == owner && state == "ready") || (id == reviewer && state == "submitted"));
    }

    /// <summary>变更请求的实际去向，原始报告人与历史决定保持不变。</summary>
    /// <param name="request">仍有后续的工作请求。</param>
    /// <param name="decider">后续处理人。</param>
    /// <param name="contact">后续答复接收人。</param>
    /// <param name="actor">交接人。</param>
    /// <param name="note">交接原因。</param>
    private void SwitchRequest(WorkRequestSnapshot request, string decider, string contact, string actor, string note) =>
        SaveRequestDecision(request with { Decider = decider, Contact = contact, Version = request.Version + 1, Note = note },
            actor, "transfer");

    #endregion
}
