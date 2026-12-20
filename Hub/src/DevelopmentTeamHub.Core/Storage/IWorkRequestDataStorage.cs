namespace DevelopmentTeamHub.Core;

/// <summary>存取协作工作请求和处理历史。与任务和命令重放凭据处在同一事务。</summary>
public interface IWorkRequestDataStorage
{
    /// <summary>当前空间是否已启用请求记录。自由空间首次提出请求后才有此表。</summary>
    bool HasWorkRequests { get; }

    /// <summary>读取一份请求。</summary>
    /// <param name="id">请求编号。</param>
    /// <returns>不存在时为空。</returns>
    WorkRequestSnapshot? GetWorkRequest(string id);

    /// <summary>查找一个正式任务对应的原始请求。</summary>
    /// <param name="task">任务编号。</param>
    /// <returns>普通派工没有对应请求。</returns>
    WorkRequestSnapshot? GetTaskRequest(string task);

    /// <summary>按提出顺序获取请求。</summary>
    /// <returns>当前事务的独立快照。</returns>
    IReadOnlyList<WorkRequestSnapshot> GetWorkRequests();

    /// <summary>查阅同一原件的历次处理。</summary>
    /// <param name="id">请求编号。</param>
    /// <returns>按版本排列的处理记录。</returns>
    IReadOnlyList<WorkRequestStepSnapshot> GetWorkRequestSteps(string id);

    /// <summary>新增请求或按上一版本提交处理结果，同时保留历史。</summary>
    /// <param name="request">本次生效的请求。</param>
    /// <param name="step">本次操作依据。</param>
    void SaveWorkRequest(WorkRequestSnapshot request, WorkRequestStepSnapshot step);
}
