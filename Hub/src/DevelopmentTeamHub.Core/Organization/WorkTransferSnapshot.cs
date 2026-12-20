namespace DevelopmentTeamHub.Core;

/// <summary>管理空间中一笔任务归属变更的依据，与原提交说明分开存放。</summary>
/// <param name="Task">任务编号。</param>
/// <param name="Version">变更后的任务版本，对应步骤中的操作者和生效时点。</param>
/// <param name="PreviousOwner">原承接人。</param>
/// <param name="Owner">新承接人。</param>
/// <param name="PreviousReviewer">原验收人。</param>
/// <param name="Reviewer">新验收人。</param>
/// <param name="Reason">本次调整的原因。</param>
public sealed record WorkTransferSnapshot(
    string Task,
    long Version,
    string PreviousOwner,
    string Owner,
    string PreviousReviewer,
    string Reviewer,
    string Reason);
