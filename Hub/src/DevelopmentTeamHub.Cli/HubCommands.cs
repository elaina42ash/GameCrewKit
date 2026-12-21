using DevelopmentTeamHub.Adapters.Codex;
using DevelopmentTeamHub.Core;

namespace DevelopmentTeamHub.Cli;

/// <summary>将 CLI 输入映射为核心用例或已核实身份的只读查询，不发起宿主操作。</summary>
internal sealed partial class HubCommands
{
    #region 本次命令

    // 单次调用装配的用例入口。
    private readonly HubSystem hub;
    // 同事务内的读写接口。
    private readonly IHubDataStorage data;
    // 已完成词法检查的参数。
    private readonly CliInvocation input;
    // 经过绑定检查的调用人，注册时为待登记的成员。
    private readonly string actor;

    /// <summary>绑定同一事务的操作与读取能力。</summary>
    /// <param name="hub">协作用例。</param>
    /// <param name="data">事务视图。</param>
    /// <param name="input">命令选项。</param>
    /// <param name="actor">当前成员代号。</param>
    internal HubCommands(HubSystem hub, IHubDataStorage data, CliInvocation input, string actor)
    {
        this.hub = hub;
        this.data = data;
        this.input = input;
        this.actor = actor;
    }

    #endregion

    #region 分派与结果

    /// <summary>执行具体操作，返回仍待外层统一提交的业务结果。</summary>
    /// <returns>可序列化的独立快照。</returns>
    internal object Execute()
    {
        // 1. 解析公共分页参数，未指定时返回匹配集。
        var id = input.Id;
        var limit = input.Page("limit");
        var offset = input.Page("offset") ?? 0;
        // 2. 所有动作在同一已核对的工作空间内完成。
        return input.Name switch
        {
            "init" or "join" => hub.Join(actor, input.Optional("name") ?? actor, input.Optional("team"), input.Optional("role")),
            "whoami" => hub.Identify(),
            "members" => data.GetMembers(),
            "rebind" => hub.Rebind(actor, input.Need("previous") == "none" ? null : CodexSessionProvider.Normalize(input.Need("previous"))),
            "leave" => hub.Leave(),
            "send" => Dispatch(hub.SendContact(input.Many("to"), input.Optional("subject") ?? "", input.Need("message"),
                input.Many("cc"), null, input.Optional("grant"), input.Optional("task"), input.Has("inspect"))),
            "reply" => Dispatch(hub.Reply(id, input.Need("message"))),
            "inbox" => data.GetLetters(actor, false, input.Has("unread"), limit, offset),
            "history" => data.GetLetters(actor, true, false, limit, offset),
            "show" => ShowLetter(id),
            "read" or "ack" => hub.Receive(id, input.Name == "ack"),
            "batch" => ReceiveBatch(limit),
            "pending" => hub.Pending(),
            "notified" => new { cleared = hub.Notified(input.Need("to"), CodexSessionProvider.Normalize(input.Need("session")), input.Number("through")) },
            "sync" or "wait" => hub.Sync(input.Has("confirm") ? input.Number("confirm") : null,
                input.Has("after") ? input.Number("after") : null, limit),
            "next" => input.Has("brief") || input.Has("after") ? NextBrief(limit) : Next(limit),
            "status" => new { members = data.GetMembers(), tasks = data.GetTasks(), pending = hub.Pending() },
            "tasks" => data.GetTasks(),
            "task create" => CreateWork(),
            "task show" => ShowTask(id),
            "task reviewer" => hub.ChangeReviewer(id, input.Number("version"), input.Need("to"), input.Need("note")),
            "task accept" or "task submit" or "task return" or "task approve" or "task handoff" => ChangeTask(),
            "publish" => hub.Publish(id, input.Need("revision"), input.Need("path"), input.Optional("digest"), input.Optional("note")),
            "artifact" => data.GetArtifact(id, input.Optional("revision")) ?? throw new HubException("missing_artifact", "未找到成果记录。"),
            "artifacts" => data.GetArtifacts(null),
            "subscribe" or "unsubscribe" => SetSubscription(),
            "subscriptions" => data.GetSubscriptions(actor),
            _ when input.Name.StartsWith("effort ", StringComparison.Ordinal) => ExecuteEffort(),
            _ => ExecuteCoordination()
        };
    }

    /// <summary>仅返回投递凭据，防止长正文再次进入发送者上下文或写入重放表。</summary>
    /// <param name="message">本次写入的正文快照。</param>
    /// <returns>可通过 show 回查的邮件凭据。</returns>
    private static object Dispatch(MessageSnapshot message) =>
        new { message.Id, message.Sender, message.Subject, message.ReplyTo, message.CreatedAt };

    /// <summary>汇总个人待办与待验成果，使用当次提交的指定版本，不读取成果内容。</summary>
    /// <param name="limit">消息页及增量页大小。</param>
    /// <returns>当前工作、验收依据、未读与待通知清单。</returns>
    private object Next(int? limit)
    {
        // 1. 从待验任务直接取得指定版本，避免新登记的版本替换本次验收依据。
        var tasks = hub.NextTasks();
        var reviews = tasks.Where(task => task.State == "submitted")
            .Select(task => new
            {
                task = task.Id,
                task.Version,
                artifact = task.Artifact is null ? null : data.GetArtifact(task.Artifact, task.Revision)
            }).ToArray();
        // 2. 查询不推进游标，待消费者处理成功后自行确认。
        var unread = data.GetLetters(actor, false, true, limit, 0);
        var updates = hub.Sync(null, null, limit);
        var pending = hub.Pending();
        var decisions = Decisions(null);
        return decisions is null ? new { tasks, reviews, unread, updates, pending }
            : new { tasks, reviews, unread, updates, pending, decisions };
    }

    /// <summary>组合动作的必要依赖，退回和换人需保留可查阅的说明。</summary>
    /// <returns>变更后的快照。</returns>
    private WorkItemSnapshot ChangeTask()
    {
        var action = input.Name["task ".Length..];
        return hub.ChangeWork(new WorkChangeRequest(input.Id, input.Number("version"), action,
            action == "handoff" ? input.Need("to") : null, input.Optional("artifact"), input.Optional("revision"),
            action is "handoff" or "return" ? input.Need("note") : input.Optional("note")));
    }

    /// <summary>设置本人订阅，允许成果首次发布前订阅编号。</summary>
    /// <returns>更新后的个人订阅列表。</returns>
    private IReadOnlyList<string> SetSubscription()
    {
        // 1. 只更新本人的成果订阅。
        data.SetSubscription(actor, input.Id, input.Name == "subscribe");
        return data.GetSubscriptions(actor);
    }

    #endregion
}
