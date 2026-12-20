namespace DevelopmentTeamHub.Core;

/// <summary>尚未确认提醒的本地变化索引。仅用于核对当前转达路径，不包含消息正文。</summary>
/// <param name="Sequence">变化序号。</param>
/// <param name="Sender">引起变化的成员。</param>
/// <param name="Recipient">待行动成员。</param>
/// <param name="Kind">变化种类。</param>
/// <param name="Reference">相关对象代号。</param>
/// <param name="Grant">消息使用的直联编号。</param>
/// <param name="Inspector">发起检查的上级。</param>
public sealed record SignalSnapshot(
    long Sequence,
    string Sender,
    string Recipient,
    string Kind,
    string Reference,
    string? Grant,
    string? Inspector);
