namespace DevelopmentTeamHub.Core;

/// <summary>任务交接和验收用例。任务图仅表达已确立的直接依赖，不自动决定岗位或人员安排。</summary>
public sealed partial class HubSystem
{
    #region 工作创建与查找

    /// <summary>读取最新工作快照。</summary>
    /// <param name="id">工作编号。</param>
    /// <returns>有明确版本的当前快照。</returns>
    public WorkItemSnapshot GetWork(string id) => storage.GetTask(id)
        ?? throw new HubException("missing_task", $"未找到任务 {id}。");

    /// <summary>创建工作，允许合并多个已登记的前置任务，初始依赖固定以避免环。</summary>
    /// <param name="id">唯一工作编号。</param>
    /// <param name="title">工作目的及交付约定。</param>
    /// <param name="owner">执行成员。</param>
    /// <param name="reviewer">验收成员，省略时由发起人验收。</param>
    /// <param name="depends">已存在的直接前置工作。</param>
    /// <returns>首个工作版本。</returns>
    public WorkItemSnapshot CreateWork(string id, string title, string owner, string? reviewer, IEnumerable<string> depends)
    {
        // 1. 所有输入就绪后才写入。新工作只能引用已建立的节点。
        var creator = Identify().Id;
        if (storage.GetTask(id) is not null) throw new HubException("task_exists", "该任务编号已存在。");
        RequireMember(owner);
        reviewer ??= creator;
        RequireMember(reviewer);
        if (IsManaged)
        {
            RequireDirectManager(creator, owner);
            // 指定验收本身会产生工作，不能用此参数跨级派工。
            if (reviewer != creator) RequireDirectManager(creator, reviewer);
        }
        var inputs = depends.Distinct(StringComparer.Ordinal).ToArray();
        var ready = inputs.Select(GetWork).ToArray().All(input => input.State == "done");
        // 2. 未核齐前置时只记录依赖，无需催促执行人。
        var work = new WorkItemSnapshot(id, title, creator, owner, reviewer, ready ? "ready" : "blocked", 1, null, null, null);
        storage.SaveTask(work, inputs, creator, "create", now);
        Notify(owner, creator, "task." + work.State, id, title, ready);
        return work;
    }

    /// <summary>汇总成员当前可以执行或验收的工作。返回时不领取任何一项。</summary>
    /// <returns>个人行动列表。</returns>
    public IReadOnlyList<WorkItemSnapshot> NextTasks()
    {
        var agent = Identify().Id;
        return storage.GetTasks().Where(work => work.Owner == agent && work.State is "ready" or "active"
            || work.Reviewer == agent && work.State == "submitted").ToList().AsReadOnly();
    }

    #endregion

    #region 条件提交与交接

    /// <summary>核实承接身份、当前阶段和版本，更新工作履历及相关人的增量通知。</summary>
    /// <param name="change">包含操作者已知版本号的变更。</param>
    /// <returns>提交后的工作快照。调用方还需提交外层事务。</returns>
    public WorkItemSnapshot ChangeWork(WorkChangeRequest change)
    {
        // 1. 两位操作者看到同一版本时仅允许首次有效提交。迟到的验收不会改写新稿。
        var actor = Identify().Id;
        var work = GetWork(change.Id);
        if (work.Version != change.Version)
            throw new HubException("stale_task", $"任务当前版本为 {work.Version}，请重新读取详情和对应成果。");
        var next = work with { Version = work.Version + 1, Note = change.Note };
        if (IsManaged && change.Operation == "handoff")
        {
            // 调组后由当前直属负责人调度，原派工人不永久保有改派权。
            RequireDirectManager(actor, work.Owner);
            RequireDirectManager(actor, change.Target ?? throw new HubException("missing_target", "请指定接手成员。"));
            if (change.Target == work.Reviewer && work.Owner != work.Reviewer)
                throw new HubException("review_conflict", "改派后该任务会变为同人制作与验收，请先明确另一位验收人。");
        }
        var target = change.Operation switch
        {
            "accept" or "submit" => work.Owner,
            "return" or "approve" => work.Reviewer,
            "handoff" when IsManaged => actor,
            "handoff" when actor == work.Creator => work.Creator,
            "handoff" => work.Owner,
            _ => throw new HubException("unknown_operation", "未知工作动作。")
        };
        if (target != actor) throw new HubException("wrong_actor", "当前成员不是这一操作的承接人、验收人或指定交接人。");

        // 2. 每个动作只消费对应阶段的有效版本，退回后的新提交必须明确给出自己的依据。
        next = change.Operation switch
        {
            "accept" when work.State == "ready" => next with { State = "active" },
            "handoff" when work.State is "blocked" or "ready" or "active" =>
                next with
                {
                    Owner = RequireMember(change.Target ?? throw new HubException("missing_target", "请指定承接人。")).Id,
                    State = work.State == "blocked" ? "blocked" : "ready"
                },
            "submit" when work.State == "active" => Submission(next, change),
            "return" when work.State == "submitted" => next with { State = "ready" },
            "approve" when work.State == "submitted" => next with { State = "done" },
            _ => throw new HubException("wrong_state", $"任务当前为 {work.State}，无法执行 {change.Operation}。")
        };
        storage.SaveTask(next, null, actor, change.Operation, now);
        if (IsManaged && change.Operation == "handoff")
            Organization.AddWorkTransfer(new WorkTransferSnapshot(work.Id, next.Version, work.Owner, next.Owner,
                work.Reviewer, next.Reviewer, change.Note ?? ""));
        if (IsManaged && (next.State == "done" || change.Operation == "handoff"))
            CloseTaskGrants(next.Id, actor, next.State == "done");
        // 3. 合并旧提醒、保留历史，只让下一位需要行动的人收到即时提醒。
        storage.ResolveSignals("task.", work.Id, null);
        var action = next.State switch { "ready" => next.Owner, "submitted" => next.Reviewer, _ => null };
        var coordinator = IsManaged ? ActivePosition(next.Owner).Manager : work.Creator;
        var affected = new[] { coordinator, work.Owner, next.Owner, next.Reviewer, action };
        foreach (var member in affected.OfType<string>().Distinct(StringComparer.Ordinal))
        {
            if (member != actor)
                Notify(member, actor, "task." + change.Operation, work.Id, $"{next.Title} · {next.State} · #{next.Version}", member == action);
        }
        if (next.State == "done")
        {
            ReleaseDependents(next.Id, actor);
            if (storage.WorkRequests?.GetTaskRequest(next.Id) is { } request)
                Notify(request.Contact, actor, "request.fulfilled", request.Id, next.Id);
        }
        return next;
    }

    /// <summary>提交确切版本或纯文字交付，不自动把最新版当作验收对象。</summary>
    /// <param name="work">待提交的新版本。</param>
    /// <param name="change">提交依据。</param>
    /// <returns>已绑定本次依据的待验收工作。</returns>
    private WorkItemSnapshot Submission(WorkItemSnapshot work, WorkChangeRequest change)
    {
        // 1. 成果引用完整时锁定指定版本，原始项目文件仍由项目自己维护。
        if ((change.Artifact is null) != (change.Revision is null))
            throw new HubException("incomplete_artifact", "请同时提供 --artifact 与 --revision。");
        if (change.Artifact is not null && storage.GetArtifact(change.Artifact, change.Revision) is null)
            throw new HubException("missing_artifact", "未找到指定成果版本。");
        if (change.Artifact is null && string.IsNullOrWhiteSpace(change.Note))
            throw new HubException("missing_delivery", "请在 --note 中说明交付内容，或指定已登记的成果版本。");
        return work with { State = "submitted", Artifact = change.Artifact, Revision = change.Revision };
    }

    /// <summary>只核对当前完成项的直接下游。最后一项前置通过才解除等待。</summary>
    /// <param name="id">已通过验收的工作。</param>
    /// <param name="actor">本次验收人。</param>
    private void ReleaseDependents(string id, string actor)
    {
        // 1. 联合检查依赖并提交解锁，两者与验收共用同一事务。
        foreach (var item in storage.GetDependents(id))
        {
            if (item.State != "blocked" || !storage.GetDependencies(item.Id).All(input => GetWork(input).State == "done"))
                continue;
            var ready = item with { State = "ready", Version = item.Version + 1 };
            storage.SaveTask(ready, null, actor, "unblock", now);
            Notify(ready.Owner, actor, "task.ready", ready.Id, ready.Title);
        }
    }

    #endregion
}
