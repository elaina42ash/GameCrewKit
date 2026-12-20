namespace DevelopmentTeamHub.Core;

/// <summary>组织关系生效历史，顺序由同一空间的版本决定。</summary>
/// <param name="Version">组织版本。</param>
/// <param name="Actor">实际操作者。</param>
/// <param name="Operation">生效动作。</param>
/// <param name="Member">受影响的原成员或拟入岗代号。</param>
/// <param name="Target">新负责人、接替者或关联对象。</param>
/// <param name="Note">决定依据或任职说明。</param>
/// <param name="At">生效时间，采用协调世界时。</param>
public sealed record OrganizationStepSnapshot(
    long Version,
    string Actor,
    string Operation,
    string Member,
    string? Target,
    string Note,
    string At);
