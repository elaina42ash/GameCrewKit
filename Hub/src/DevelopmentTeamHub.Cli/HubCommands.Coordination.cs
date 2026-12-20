using DevelopmentTeamHub.Adapters.Codex;
using DevelopmentTeamHub.Core;

namespace DevelopmentTeamHub.Cli;

/// <summary>将协作命令映射到同一事务的业务入口，查询按实际模式组织响应。</summary>
internal sealed partial class HubCommands
{
    #region 管理与协作操作

    /// <summary>处理组织、请求及联系授权。所有写操作仍由外层事务和请求号统一保护。</summary>
    /// <returns>快照或当前查询结果。</returns>
    private object ExecuteCoordination()
    {
        // 1. 解析输入时仅指定目标，本人身份和权限由业务入口从当前会话核实。
        var id = input.Id;
        var target = input.Optional("to");
        var note = input.Optional("note");
        return input.Name switch
        {
            "org show" => ShowOrganization(),
            "org history" => data.Organization?.GetOrganizationSteps() ?? throw new HubException("not_managed", "自由空间没有管理历史。"),
            "org invite" => hub.Invite(id, TargetSession(), input.Has("manager")),
            "org authorize" => hub.AuthorizeSession(id, TargetSession()),
            "org cancel" => hub.CancelInvitation(id),
            "org impact" => hub.GetTransferImpact(id),
            "org move" => hub.MoveMember(id, input.Need("to"), input.Need("check"), input.Need("note")),
            "org appoint" => hub.Appoint(id, input.Has("manager") ? true : input.Has("member") ? false : null,
                input.Optional("team"), input.Optional("role"), input.Need("check"), input.Need("note"), input.Optional("name")),
            "org retire" or "org replace" => hub.EndPosition(id, input.Name == "org replace" ? input.Need("to") : null,
                input.Need("check"), input.Need("note")),
            "request create" => hub.CreateRequest(id, input.Need("title"), note, target),
            "request show" => new { request = hub.GetWorkRequest(id), steps = data.WorkRequests!.GetWorkRequestSteps(id) },
            "request list" => data.WorkRequests!.GetWorkRequests(),
            "request assign" => hub.AssignRequest(id, input.Number("version"), input.Need("task"), input.Need("to"),
                input.Optional("reviewer"), input.Many("depends"), input.Optional("title"), input.Need("note")),
            "request forward" or "request resolve" or "request decline" => hub.DecideRequest(id, input.Number("version"),
                input.Name["request ".Length..], input.Need("note"), target),
            "link grant" => hub.GrantContact(id, input.Need("from"), input.Need("to"), input.Need("task"),
                input.Need("scope"), input.Optional("until")),
            "link approve" => hub.DecideGrant(id, input.Number("version"), true, note),
            "link revoke" => hub.DecideGrant(id, input.Number("version"), false, input.Need("note")),
            "link show" => hub.GetContactGrant(id),
            "link list" => hub.GetContactGrants(),
            "overview" => Overview(),
            _ => throw CliInvocation.Usage("命令未识别，请运行 dth help。")
        };
    }

    /// <summary>只转换明确核实的目标线程，不根据姓名推断身份。</summary>
    /// <returns>完整会话标识。</returns>
    private string TargetSession()
    {
        var session = CodexSessionProvider.Normalize(input.Need("session"));
        if (string.IsNullOrWhiteSpace(session["codex:".Length..]))
            throw CliInvocation.Usage("请提供完整的目标线程标识。");
        return session;
    }

    #endregion

    #region 调查依据

    /// <summary>组合名册与唯一的直接汇报关系，未接手邀请与在岗成员分列。</summary>
    /// <returns>当前空间模式及组织快照。</returns>
    private object ShowOrganization()
    {
        // 1. 自由空间保持现有名册。管理空间把接续标识限定在当事人和直属负责人。
        if (data.Organization is not { } organization) return new { mode = "free", members = data.GetMembers() };
        var members = data.GetMembers().ToDictionary(m => m.Id, StringComparer.Ordinal);
        var positions = organization.GetPositions().Select(p => new
        {
            p.Agent, p.Manager, p.IsManager, p.IsRetired,
            members[p.Agent].Name, members[p.Agent].Team, members[p.Agent].Role,
            bound = members[p.Agent].Session is not null,
            nextSession = actor == p.Agent || actor == p.Manager ? p.NextSession : null
        }).ToArray();

        // 2. 只有本人发出的邀请出现在自己的待接手列表中。
        return new { mode = "managed", version = organization.GetOrganizationVersion(), positions,
            invitations = organization.GetInvitations().Where(i => i.Manager == actor).ToArray() };
    }

    /// <summary>查询原件时附上关联请求编号，不把工作请求正文复制到任务中。</summary>
    /// <param name="id">任务编号。</param>
    /// <returns>任务和变更历史，关联请求按需查阅。</returns>
    private object ShowTask(string id)
    {
        var task = hub.GetWork(id);
        var depends = data.GetDependencies(id);
        var steps = data.GetSteps(id);
        var request = data.WorkRequests?.GetTaskRequest(id);
        if (data.Organization is { } organization)
            return new { task, depends, steps, request = request?.Id, transfers = organization.GetWorkTransfers(id) };
        return request is null ? new { task, depends, steps } : new { task, depends, steps, request = request.Id };
    }

    /// <summary>本人可见的原信可附带当时的检查人或直联依据，方便判断能否继续回复。</summary>
    /// <param name="id">消息代号。</param>
    /// <returns>当前可见的消息、回执及适用的授权。</returns>
    private object ShowLetter(string id)
    {
        // 1. 先按原收件关系检查可见性，再查联系依据。
        var letter = hub.Letter(id);
        if (data.Organization is not { } organization) return letter;
        var (grant, inspector) = organization.GetContact(id);
        return new { letter.Message, letter.Receipts, inspector, grant = grant is null ? null : hub.GetContactGrant(grant) };
    }

    #endregion
}
