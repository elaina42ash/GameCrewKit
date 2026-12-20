namespace DevelopmentTeamHub.Core;

/// <summary>工作流中某次已提交的变更，用于回查交接和返工。</summary>
/// <param name="Version">变更后的版本号。</param>
/// <param name="Actor">执行人。</param>
/// <param name="Operation">动作名。</param>
/// <param name="State">变更后的状态。</param>
/// <param name="Owner">变更后的负责人。</param>
/// <param name="Artifact">关联成果。</param>
/// <param name="Revision">绑定的成果版本。</param>
/// <param name="Note">本次说明。</param>
/// <param name="At">提交时刻。</param>
public sealed record WorkStepSnapshot(
    long Version,
    string Actor,
    string Operation,
    string State,
    string Owner,
    string? Artifact,
    string? Revision,
    string? Note,
    string At);
