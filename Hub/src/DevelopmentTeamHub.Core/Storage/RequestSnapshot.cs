namespace DevelopmentTeamHub.Core;

/// <summary>已提交写入的重放依据，结果在原事务中落盘。</summary>
/// <param name="Fingerprint">规范化请求的指纹。</param>
/// <param name="ResultJson">原始业务结果的 JSON。</param>
public sealed record RequestSnapshot(
    string Fingerprint,
    string ResultJson);
