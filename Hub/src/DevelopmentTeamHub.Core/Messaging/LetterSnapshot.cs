namespace DevelopmentTeamHub.Core;

/// <summary>本人可见的一封消息及其回执。收件人仅看到自己的回执。</summary>
/// <param name="Message">共享正文。</param>
/// <param name="Receipts">读取时刻可见的独立回执。</param>
public sealed record LetterSnapshot(
    MessageSnapshot Message,
    IReadOnlyList<ReceiptSnapshot> Receipts);
