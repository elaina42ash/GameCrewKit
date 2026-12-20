namespace DevelopmentTeamHub.Core;

/// <summary>两人就一项工作直接联系的约定。任务完成、撤销及截止时刻分别检查。</summary>
/// <param name="Id">授权代号。</param>
/// <param name="First">一方成员。</param>
/// <param name="Second">另一方成员。</param>
/// <param name="Task">对应的正式任务。</param>
/// <param name="Scope">允许协作的事项，供双方核对。</param>
/// <param name="Until">可选的最晚截止时间，统一保存为协调世界时。</param>
/// <param name="Issuer">发起授权的负责人。</param>
/// <param name="Approver">跨组时需要共同确认的另一位负责人。</param>
/// <param name="State">待确认、生效、已撤销、任务已结束或已到期。</param>
/// <param name="Version">授权修订序号。</param>
/// <param name="Note">最近一次决定或收回原因。</param>
/// <param name="At">最近变更时点。</param>
public sealed record ContactGrantSnapshot(
    string Id,
    string First,
    string Second,
    string Task,
    string Scope,
    string? Until,
    string Issuer,
    string? Approver,
    string State,
    long Version,
    string? Note,
    string At);
