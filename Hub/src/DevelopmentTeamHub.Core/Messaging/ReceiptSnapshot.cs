namespace DevelopmentTeamHub.Core;

/// <summary>单个接收人的进度。读取和接手均由接收人明确提交。</summary>
/// <param name="Agent">接收人代号。</param>
/// <param name="ReadAt">阅读时间。</param>
/// <param name="AcceptedAt">接手时间。</param>
/// <param name="IsCopy">是否仅供查阅。与增量索引保持一致。</param>
public sealed record ReceiptSnapshot(
    string Agent,
    string? ReadAt,
    string? AcceptedAt,
    bool IsCopy);
