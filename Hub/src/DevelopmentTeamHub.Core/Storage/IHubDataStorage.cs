namespace DevelopmentTeamHub.Core;

/// <summary>一个工作空间内的事务视图。所有快照与返回列表均和存储状态分离。</summary>
/// <remarks>调用入口在同一事务内核对绑定并完成一次用例。只有显式提交成功才对其他进程可见。</remarks>
public interface IHubDataStorage
{
    #region 可选的协作能力

    /// <summary>管理视图仅统计本人的未读信件和进度未确认的订阅更新。</summary>
    /// <param name="agent">本次有效身份。</param>
    /// <returns>主送与抄送的未读条数、未确认的成果通知数。</returns>
    (int Direct, int Copies, int Publications) GetAttentionCounts(string agent)
    {
        // 1. 无单独计数能力的存储沿用个人收件契约。
        var letters = GetLetters(agent, false, true, null, 0);
        var copies = letters.Count(l => l.Receipts.Any(r => r.Agent == agent && r.IsCopy));
        var publications = GetChanges(agent, GetCursor(agent), null).Count(change => change.Kind == "artifact.published");
        return (letters.Count - copies, copies, publications);
    }

    /// <summary>仅管理空间提供的当前事务组织视图。既有存储保持自由协作。</summary>
    IOrganizationDataStorage? Organization => null;

    /// <summary>本事务可用的工作请求存储，与命令幂等凭据独立。</summary>
    IWorkRequestDataStorage? WorkRequests => null;

    /// <summary>可选的强度流水。未实现此扩展的存储继续提供原有协作能力。</summary>
    IEffortDataStorage? Efforts => null;

    #endregion

    #region 成员绑定

    /// <summary>按代号读取名册。</summary>
    /// <param name="id">成员代号。</param>
    /// <returns>存在时返回成员快照。</returns>
    AgentSnapshot? GetMember(string id);

    /// <summary>反查当前有效会话。</summary>
    /// <param name="session">带平台前缀的会话。</param>
    /// <returns>生效的成员或空。</returns>
    AgentSnapshot? FindSession(string session);

    /// <summary>读取含待命及离岗成员的完整名册。</summary>
    /// <returns>按成员代号排列的快照。</returns>
    IReadOnlyList<AgentSnapshot> GetMembers();

    /// <summary>登记成员及首个会话。</summary>
    /// <param name="agent">新成员。</param>
    /// <param name="at">登记时间。</param>
    void AddMember(AgentSnapshot agent, string at);

    /// <summary>按旧会话条件替换绑定，保留历史。</summary>
    /// <param name="agent">成员代号。</param>
    /// <param name="previous">预期旧会话。</param>
    /// <param name="current">新会话，解绑时为空。</param>
    /// <param name="at">变更时间。</param>
    void ChangeSession(string agent, string? previous, string? current, string at);

    #endregion

    #region 共享正文与独立回执

    /// <summary>原子写入正文和全部收件记录。</summary>
    /// <param name="message">正文。</param>
    /// <param name="recipients">已去重的接收成员。</param>
    void AddLetter(MessageSnapshot message, IReadOnlyList<string> recipients);

    /// <summary>只向参与者提供可见内容。</summary>
    /// <param name="viewer">查阅人。</param>
    /// <param name="id">消息编号。</param>
    /// <returns>可见正文和回执，找不到时为空。</returns>
    LetterSnapshot? GetLetter(string viewer, string id);

    /// <summary>查阅收件箱或收发历史，按提交顺序倒排。</summary>
    /// <param name="viewer">查阅人。</param>
    /// <param name="history">是否包括发件记录。</param>
    /// <param name="unread">是否只取未读收件。</param>
    /// <param name="limit">可选页面上限。</param>
    /// <param name="offset">在本次快照中跳过的记录数。</param>
    /// <returns>本页可见的记录。</returns>
    IReadOnlyList<LetterSnapshot> GetLetters(string viewer, bool history, bool unread, int? limit, int offset);

    /// <summary>记录本人已读或接手时间，同一状态保留首次记录。</summary>
    /// <param name="viewer">接收人。</param>
    /// <param name="id">消息编号。</param>
    /// <param name="accept">是否登记接手。</param>
    /// <param name="at">操作时间。</param>
    /// <returns>更新后的个人回执。</returns>
    ReceiptSnapshot MarkLetter(string viewer, string id, bool accept, string at);

    #endregion

    #region 增量和通知

    /// <summary>追加面向指定成员的变化索引。</summary>
    /// <param name="agent">接收人。</param>
    /// <param name="change">序号由存储分配。</param>
    /// <param name="signal">是否需提醒宿主直联。</param>
    void AppendChange(string agent, ChangeSnapshot change, bool signal);

    /// <summary>获取已确认的同步进度。</summary>
    /// <param name="agent">成员代号。</param>
    /// <returns>已确认序号。</returns>
    long GetCursor(string agent);

    /// <summary>仅推进到该成员实际存在的变更，关闭对应提醒。</summary>
    /// <param name="agent">成员代号。</param>
    /// <param name="through">本次已处理的最大序号。</param>
    void ConfirmCursor(string agent, long through);

    /// <summary>按序号增量读取，不更改消费进度。</summary>
    /// <param name="agent">接收人。</param>
    /// <param name="after">不包含的起始序号。</param>
    /// <param name="limit">可选上限。</param>
    /// <returns>递增变化列表。</returns>
    IReadOnlyList<ChangeSnapshot> GetChanges(string agent, long after, int? limit);

    /// <summary>合并当前发件人尚需路由的接收人。</summary>
    /// <param name="sender">发件成员。</param>
    /// <returns>包含当前会话的通知清单。</returns>
    IReadOnlyList<NotificationSnapshot> GetPending(string sender);

    /// <summary>记录实际已执行的外部提醒，不修改收件进度。</summary>
    /// <param name="sender">发件人。</param>
    /// <param name="recipient">接收人。</param>
    /// <param name="through">提醒覆盖的最大序号。</param>
    /// <returns>本次关闭的待通知数。</returns>
    int MarkNotified(string sender, string recipient, long through);

    /// <summary>消除该对象已处理的过期提醒，保留变化历史。</summary>
    /// <param name="category">变更类型的固定前缀。</param>
    /// <param name="reference">对象代号。</param>
    /// <param name="agent">限定接收人，空则匹配所有关联人。</param>
    void ResolveSignals(string category, string reference, string? agent);

    #endregion

    #region 工作与交接

    /// <summary>查阅当前工作。</summary>
    /// <param name="id">工作编号。</param>
    /// <returns>任务快照或空。</returns>
    WorkItemSnapshot? GetTask(string id);

    /// <summary>查询当前工作表。</summary>
    /// <returns>工作快照列表。</returns>
    IReadOnlyList<WorkItemSnapshot> GetTasks();

    /// <summary>读取工作前置项。</summary>
    /// <param name="id">工作编号。</param>
    /// <returns>工作编号列表。</returns>
    IReadOnlyList<string> GetDependencies(string id);

    /// <summary>读取直接等待本项的工作。</summary>
    /// <param name="id">前置工作编号。</param>
    /// <returns>受影响的快照。</returns>
    IReadOnlyList<WorkItemSnapshot> GetDependents(string id);

    /// <summary>按版本查阅履历。</summary>
    /// <param name="id">工作编号。</param>
    /// <returns>已提交变更。</returns>
    IReadOnlyList<WorkStepSnapshot> GetSteps(string id);

    /// <summary>写入新工作或按上一版本提交更改，并保留履历。</summary>
    /// <param name="item">已裁定的快照。</param>
    /// <param name="prerequisites">仅首次提供依赖。</param>
    /// <param name="actor">提交成员。</param>
    /// <param name="operation">本次动作。</param>
    /// <param name="at">提交时间。</param>
    void SaveTask(WorkItemSnapshot item, IReadOnlyList<string>? prerequisites, string actor, string operation, string at);

    #endregion

    #region 成果与订阅

    /// <summary>读取指定成果或其最新登记。</summary>
    /// <param name="id">成果编号。</param>
    /// <param name="revision">明确版本，空时读取最近登记。</param>
    /// <returns>命中时返回快照。</returns>
    ArtifactSnapshot? GetArtifact(string id, string? revision);

    /// <summary>查询成果登记记录。</summary>
    /// <param name="id">指定成果，空则列出全部。</param>
    /// <returns>按发布时间倒排的成果。</returns>
    IReadOnlyList<ArtifactSnapshot> GetArtifacts(string? id);

    /// <summary>登记新成果引用。</summary>
    /// <param name="artifact">不可变的版本信息。</param>
    void AddArtifact(ArtifactSnapshot artifact);

    /// <summary>设置成员对某项成果的订阅关系。</summary>
    /// <param name="agent">订阅成员。</param>
    /// <param name="artifact">成果编号。</param>
    /// <param name="enabled">是否订阅。</param>
    void SetSubscription(string agent, string artifact, bool enabled);

    /// <summary>查询成果订阅成员。</summary>
    /// <param name="artifact">成果编号。</param>
    /// <returns>订阅成员代号。</returns>
    IReadOnlyList<string> GetSubscribers(string artifact);

    /// <summary>查询个人已有订阅。</summary>
    /// <param name="agent">订阅成员。</param>
    /// <returns>成果编号列表。</returns>
    IReadOnlyList<string> GetSubscriptions(string agent);

    #endregion

    #region 写入重放

    /// <summary>读取该成员此前提交的请求记录。</summary>
    /// <param name="agent">操作成员。</param>
    /// <param name="key">发送方指定的幂等键。</param>
    /// <returns>原始结果或空。</returns>
    RequestSnapshot? GetRequest(string agent, string key);

    /// <summary>在同一事务内登记成功的写请求。</summary>
    /// <param name="agent">操作成员。</param>
    /// <param name="key">幂等键。</param>
    /// <param name="request">请求指纹及结果。</param>
    void AddRequest(string agent, string key, RequestSnapshot request);

    #endregion
}
