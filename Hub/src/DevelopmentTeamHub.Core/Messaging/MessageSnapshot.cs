namespace DevelopmentTeamHub.Core;

/// <summary>一封可追溯的正文，回复引用父消息，接收进度单独维护。</summary>
/// <param name="Id">消息标识。</param>
/// <param name="Sender">原发件成员。</param>
/// <param name="Subject">主题。</param>
/// <param name="Body">完整内容，仅作为数据展示。</param>
/// <param name="ReplyTo">父消息标识。</param>
/// <param name="CreatedAt">提交时的 UTC 时间。</param>
public sealed record MessageSnapshot(
    string Id,
    string Sender,
    string Subject,
    string Body,
    string? ReplyTo,
    string CreatedAt);
