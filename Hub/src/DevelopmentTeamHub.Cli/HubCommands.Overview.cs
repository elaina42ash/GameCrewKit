using DevelopmentTeamHub.Core;

namespace DevelopmentTeamHub.Cli;

/// <summary>在同一事务内整理负责人待办与下级进展。只查本人的未读计数，不复制成员私信。</summary>
internal sealed partial class HubCommands
{
    #region 待决事项

    /// <summary>读取当前需要本人作决定的请求和会签，增量查询只返回本页仍有效的变化。</summary>
    /// <param name="page">增量页，空值表示核对全部待办。</param>
    /// <returns>不含原始证据的摘要，未使用新能力的自由空间返回空。</returns>
    private object? Decisions(SyncResult? page)
    {
        // 1. 保留既有自由空间的 next 响应结构。只把请求与授权编号在各自类别中匹配。
        if (!hub.IsManaged && data.WorkRequests?.HasWorkRequests != true) return null;
        var requestIds = page?.Changes.Where(c => c.Kind.StartsWith("request.", StringComparison.Ordinal))
            .Select(c => c.Reference).ToHashSet(StringComparer.Ordinal);
        var grantIds = page?.Changes.Where(c => c.Kind.StartsWith("grant.", StringComparison.Ordinal))
            .Select(c => c.Reference).ToHashSet(StringComparer.Ordinal);

        // 2. 按当前状态过滤，回看旧页不会把已转出的请求或已撤销的会签重新排进待办。
        var requests = data.WorkRequests!.GetWorkRequests()
            .Where(r => r.State == "open" && r.Decider == actor && (requestIds is null || requestIds.Contains(r.Id)))
            .Select(r => new { r.Id, r.Title, r.Contact, r.Version }).ToArray();
        var grants = hub.IsManaged ? hub.GetContactGrants() : [];
        var approvals = grants.Where(g => g.State == "pending" && g.Approver == actor && (grantIds is null || grantIds.Contains(g.Id)))
            .Select(g => new { g.Id, g.First, g.Second, g.Task, g.Scope, g.Until, g.Version }).ToArray();
        if (data.Organization?.GetPosition(actor) is { } position)
            return new { position.Manager, position.IsManager, requests, approvals };
        return new { requests, approvals };
    }

    #endregion

    #region 当前管理视图

    /// <summary>将实际工作状态按直属范围汇总，区分等待决定、验收、输入与普通知会。</summary>
    /// <returns>只读概况，详细正文和历史仍从各自入口查阅。</returns>
    private object Overview()
    {
        // 1. 专业部门仅用于展示。先按真实管理链缩小范围，再按团队名称聚合。
        var members = hub.GetOverviewMembers();
        var ids = members.Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
        var all = data.GetTasks().ToDictionary(t => t.Id, StringComparer.Ordinal);
        var work = all.Values.Where(t => ids.Contains(t.Owner)).ToArray();
        var departments = members.GroupBy(m => m.Team, StringComparer.Ordinal).Select(group =>
        {
            var team = group.Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
            var local = work.Where(t => team.Contains(t.Owner)).ToArray();
            return new { team = group.Key, members = team.Count, states = CountStates(local) };
        }).ToArray();

        // 2. 区分当前需要自己判断的事项与下级正在处理的进度，等待原因只列未完成的直接依赖。
        var waiting = work.Where(t => t.State == "blocked").Select(t => new
        {
            t.Id, t.Owner, missing = data.GetDependencies(t.Id).Where(id => all[id].State != "done").ToArray()
        }).ToArray();
        var reviews = all.Values.Where(t => t.State == "submitted" && t.Reviewer == actor)
            .Select(t => new { t.Id, t.Version, t.Owner, t.Artifact, t.Revision }).ToArray();
        var open = data.WorkRequests!.GetWorkRequests().Where(r => r.State == "open" && ids.Contains(r.Decider)).ToArray();
        var (direct, copies, publications) = data.GetAttentionCounts(actor);
        var positions = data.Organization?.GetPositions();

        // 3. 不补发通知、不推进游标，保留可执行的原任务和个人待提醒路径。
        return new
        {
            mode = hub.IsManaged ? "managed" : "free",
            scope = actor,
            members = members.Count,
            directReports = positions?.Where(p => !p.IsRetired && p.Manager == actor).Select(p => p.Agent).ToArray(),
            unbound = members.Where(m => m.Session is null).Select(m => m.Id).ToArray(),
            invitations = data.Organization?.GetInvitations().Count(i => i.Manager == actor),
            decisions = Decisions(null),
            reviews,
            states = CountStates(work),
            departments,
            waiting,
            delegated = open.Where(r => r.Decider != actor).Select(r => new { r.Id, r.Decider, r.Version }).ToArray(),
            unread = new { direct, copies },
            unconfirmedPublications = publications,
            pending = hub.Pending()
        };
    }

    /// <summary>直接统计真实状态，未提交工作与待验工作分开表示。</summary>
    /// <param name="work">同一视图范围的任务。</param>
    /// <returns>状态名及其数量，包含零项。</returns>
    private static object CountStates(WorkItemSnapshot[] work) => new
    {
        ready = work.Count(t => t.State == "ready"),
        active = work.Count(t => t.State == "active"),
        blocked = work.Count(t => t.State == "blocked"),
        submitted = work.Count(t => t.State == "submitted"),
        done = work.Count(t => t.State == "done")
    };

    #endregion
}
