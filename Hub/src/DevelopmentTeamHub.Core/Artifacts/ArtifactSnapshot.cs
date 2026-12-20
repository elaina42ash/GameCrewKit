namespace DevelopmentTeamHub.Core;

/// <summary>不可改写的成果登记，保留引用，原始内容由项目维护。</summary>
/// <param name="Id">成果代号。</param>
/// <param name="Revision">该成果的明确版本。</param>
/// <param name="Location">项目文件位置或外部引用。</param>
/// <param name="Digest">提交人提供的指纹，未提供时为空。</param>
/// <param name="Author">登记成员。</param>
/// <param name="Note">使用范围或其他说明。</param>
/// <param name="CreatedAt">登记时间。</param>
public sealed record ArtifactSnapshot(
    string Id,
    string Revision,
    string Location,
    string? Digest,
    string Author,
    string? Note,
    string CreatedAt);
