namespace DevelopmentTeamHub.Core;

/// <summary>一页按提交序号排列的增量，返回数据不等同于消费者确认。</summary>
/// <param name="Confirmed">调用时已持久确认的序号。</param>
/// <param name="Through">完整处理页面后可确认的序号。</param>
/// <param name="Changes">仅属于调用成员的变化。</param>
public sealed record SyncResult(
    long Confirmed,
    long Through,
    IReadOnlyList<ChangeSnapshot> Changes);
