namespace DevelopmentTeamHub.Core;

/// <summary>工作请求集中保存原始依据。决定转交、答复或正式派工时保留同一条版本链。</summary>
public sealed partial class HubSystem
{
    #region 报告与查询

    /// <summary>当前事务的工作请求能力，区别于幂等键存储。</summary>
    private IWorkRequestDataStorage WorkRequests => storage.WorkRequests
        ?? throw new HubException("requests_unavailable", "当前存储未提供工作请求能力。");

    /// <summary>读取一份请求的当前处理结果。</summary>
    /// <param name="id">工作请求编号。</param>
    /// <returns>同一请求的最新版本。</returns>
    public WorkRequestSnapshot GetWorkRequest(string id) => WorkRequests.GetWorkRequest(id)
        ?? throw new HubException("missing_request", $"找不到工作请求 {id}。");

    /// <summary>发起工作请求。执行成员的请求交直属负责人，管理者可以直接协调。</summary>
    /// <param name="id">新请求编号。</param>
    /// <param name="title">问题说明。</param>
    /// <param name="evidence">原始依据或路径，转交时保留。</param>
    /// <param name="target">显式决策人，管理空间中可省略为直属负责人。</param>
    /// <returns>等待决策的原始请求。</returns>
    public WorkRequestSnapshot CreateRequest(string id, string title, string? evidence, string? target)
    {
        // 1. 自由空间无直属关系，显式指定处理者。管理空间不允许越过自己的负责人。
        var actor = Identify().Id;
        if (WorkRequests.GetWorkRequest(id) is not null)
            throw new HubException("request_exists", "请求编号已存在，请核对原记录。");
        if (IsManaged)
        {
            var origin = ActivePosition(actor);
            target ??= origin.Manager;
            if (!origin.IsManager && target != origin.Manager)
                throw new HubException("not_direct_manager", $"请将请求交给直属负责人 {origin.Manager}。");
        }
        if (target is null) throw new HubException("missing_decider", "没有默认上级，请用 --to 指定处理人。");
        RequireMember(target);
        if (IsManaged) ManagerPosition(target);

        // 2. 提出请求不创建任务。决策人与提出人共享一个编号。
        var request = new WorkRequestSnapshot(id, actor, actor, title, evidence, target, "open", 1, null, null, now);
        SaveRequestDecision(request, actor, "create");
        return request;
    }

    #endregion

    #region 负责人决定

    /// <summary>转交同一请求，或记录拒绝、已有依据答复。</summary>
    /// <param name="id">请求编号。</param>
    /// <param name="version">当前操作依据。</param>
    /// <param name="operation">转交、答复或拒绝。</param>
    /// <param name="note">决定及理由。</param>
    /// <param name="target">转交时的新负责人。</param>
    /// <returns>处理后的当前版本。</returns>
    public WorkRequestSnapshot DecideRequest(string id, long version, string operation, string note, string? target)
    {
        // 1. 只有当前处理人能决定下一步，发起人保留查询权。
        var actor = Identify().Id;
        var request = RequireDecision(id, version, actor);
        var state = operation switch
        {
            "forward" => "open",
            "decline" => "declined",
            "resolve" => "resolved",
            _ => throw new HubException("unknown_operation", "未知请求操作。")
        };
        if (operation == "forward")
        {
            if (target is null) throw new HubException("missing_decider", "请指定转交对象。");
            RequireMember(target);
            if (IsManaged) ManagerPosition(target);
        }

        // 2. 处理意见进入历史，原始问题和证据保持不变。
        var next = request with { Decider = operation == "forward" ? target! : actor, State = state,
            Version = version + 1, Note = note };
        SaveRequestDecision(next, actor, operation);
        return next;
    }

    /// <summary>复用正式派工权限和任务依赖，在同一事务内将请求转成唯一的任务。</summary>
    /// <param name="id">请求编号。</param>
    /// <param name="version">经办人已读版本。</param>
    /// <param name="task">新任务编号。</param>
    /// <param name="owner">实际执行人。</param>
    /// <param name="reviewer">指定验收人。</param>
    /// <param name="depends">事先存在的任务依赖。</param>
    /// <param name="title">明确后的工作范围，省略时使用原问题。</param>
    /// <param name="note">派工决定。</param>
    /// <returns>含新任务引用的请求。</returns>
    public WorkRequestSnapshot AssignRequest(string id, long version, string task, string owner, string? reviewer,
        IEnumerable<string> depends, string? title, string note)
    {
        // 1. 复用建单路径，不允许借转交或派工绕过直属关系。
        var actor = Identify().Id;
        var request = RequireDecision(id, version, actor);
        CreateWork(task, title ?? request.Title, owner, reviewer, depends);

        // 2. 关联和建单一起提交，失败时由外层事务回滚。
        var next = request with { State = "assigned", Task = task, Version = version + 1, Note = note };
        SaveRequestDecision(next, actor, "assign");
        return next;
    }

    /// <summary>验证请求仍待本人处理并匹配实际版本。</summary>
    /// <param name="id">请求代号。</param>
    /// <param name="version">预期版本。</param>
    /// <param name="actor">实际操作人。</param>
    /// <returns>本事务当前可裁定的原件。</returns>
    private WorkRequestSnapshot RequireDecision(string id, long version, string actor)
    {
        var request = GetWorkRequest(id);
        if (request.Version != version) throw new HubException("stale_request", "工作请求已有新版本，请重新核对。");
        if (request.State != "open") throw new HubException("request_closed", "请求已有决定，请查看关联任务或答复。");
        if (request.Decider != actor) throw new HubException("wrong_decider", "仅当前处理人可以作出决定。");
        if (IsManaged) ManagerPosition(actor);
        return request;
    }

    /// <summary>写入依据并撤下上一位的催办。普通转发只更新报告人的可查进度。</summary>
    /// <param name="request">本次操作后的工作请求。</param>
    /// <param name="actor">实际经办人。</param>
    /// <param name="operation">这次决定的类型。</param>
    private void SaveRequestDecision(WorkRequestSnapshot request, string actor, string operation)
    {
        // 1. 不把原件反复复制到每位经手人的邮箱。
        var step = new WorkRequestStepSnapshot(request.Version, actor, operation, request.Decider,
            request.Contact, request.Note, now);
        WorkRequests.SaveWorkRequest(request, step);
        storage.ResolveSignals("request.", request.Id, null);

        // 2. 只有需要下一步行动的人才产生待提醒项。决定本身保留原接收人的处理记录。
        var kind = "request." + operation;
        if (request.State == "open") Notify(request.Decider, actor, kind, request.Id, request.Title);
        if (request.Contact != request.Decider && request.Contact != actor)
            Notify(request.Contact, actor, kind, request.Id, request.State, request.State is "resolved" or "declined");
        if (actor != request.Decider && actor != request.Contact)
            Notify(actor, actor, kind, request.Id, request.State, false);
    }

    #endregion
}
