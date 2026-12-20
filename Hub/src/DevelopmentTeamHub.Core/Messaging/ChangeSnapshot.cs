namespace DevelopmentTeamHub.Core;

/// <summary>成员专属的增量索引，详情由相应对象查询，避免复制正文。</summary>
/// <param name="Sequence">工作空间内单调递增的顺序号，可不连续。</param>
/// <param name="From">产生变化的成员。</param>
/// <param name="Kind">发生的事实。</param>
/// <param name="Reference">对象标识。</param>
/// <param name="Summary">简要信息。</param>
/// <param name="At">发生时的 UTC 时间。</param>
public sealed record ChangeSnapshot(
    long Sequence,
    string From,
    string Kind,
    string Reference,
    string Summary,
    string At);
