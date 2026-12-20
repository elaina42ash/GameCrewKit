namespace DevelopmentTeamHub.Core;

/// <summary>工作项的版本快照。每次状态或归属变化都会推进版本。</summary>
/// <param name="Id">工作编号。</param>
/// <param name="Title">工作说明。</param>
/// <param name="Creator">派工人。</param>
/// <param name="Owner">当前承接成员。</param>
/// <param name="Reviewer">指定验收成员。</param>
/// <param name="State">当前阶段。</param>
/// <param name="Version">用于条件提交的工作版本。</param>
/// <param name="Artifact">最近一次提交的成果编号。</param>
/// <param name="Revision">提交的具体版本。</param>
/// <param name="Note">最近一次交接、提交或验收备注。</param>
public sealed record WorkItemSnapshot(
    string Id,
    string Title,
    string Creator,
    string Owner,
    string Reviewer,
    string State,
    long Version,
    string? Artifact,
    string? Revision,
    string? Note);
