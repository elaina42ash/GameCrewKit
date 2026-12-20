namespace DevelopmentTeamHub.Core;

/// <summary>针对明确工作版本发起的单次动作。只携带该动作需要的交接信息。</summary>
/// <param name="Id">工作编号。</param>
/// <param name="Version">操作者实际查阅的版本。</param>
/// <param name="Operation">操作名称。</param>
/// <param name="Target">交接后的承接成员。</param>
/// <param name="Artifact">提交成果编号。</param>
/// <param name="Revision">提交成果的具体版本。</param>
/// <param name="Note">补充说明或复验结论。</param>
public sealed record WorkChangeRequest(
    string Id,
    long Version,
    string Operation,
    string? Target,
    string? Artifact,
    string? Revision,
    string? Note);
