namespace DevelopmentTeamHub.Core;

/// <summary>同一发起人发往同一接收人的一组待通知事项，仅作宿主直联提示。</summary>
/// <param name="Agent">目标成员。</param>
/// <param name="Session">当前线程，仅在可路由时存在。</param>
/// <param name="Through">此批提示覆盖的最大序号。</param>
/// <param name="Count">包含的变更数。</param>
public sealed record NotificationSnapshot(
    string Agent,
    string? Session,
    long Through,
    long Count);
