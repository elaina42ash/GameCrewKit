namespace DevelopmentTeamHub.Core;

/// <summary>由本次调度用例核准的请求。公开历史快照不能直接作为适配器的输入。</summary>
/// <remarks>只在当前调用内映射并提交。上一次结果不代表新的组织关系、会话或任务版本仍然有效。</remarks>
public sealed class EffortDispatchResult
{
    /// <summary>本次核准后写入事务的只读请求。</summary>
    public EffortEntrySnapshot Request { get; }

    /// <summary>仅由 Core 在完成权限、档位和目标核对后构造。</summary>
    /// <param name="request">创建或联系线程的请求流水。</param>
    internal EffortDispatchResult(EffortEntrySnapshot request) => Request = request;
}
