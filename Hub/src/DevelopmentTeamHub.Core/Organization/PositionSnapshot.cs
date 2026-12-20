namespace DevelopmentTeamHub.Core;

/// <summary>管理空间内一个稳定成员的任职。是否在线由会话记录独立决定。</summary>
/// <param name="Agent">成员代号。</param>
/// <param name="Manager">唯一直属负责人，顶层负责人为空。</param>
/// <param name="IsManager">能否组织直属团队，岗位名称不授予此权利。</param>
/// <param name="IsRetired">任职是否已终止，历史记录继续保留。</param>
/// <param name="NextSession">经负责人核准、尚未接手的新会话。</param>
public sealed record PositionSnapshot(
    string Agent,
    string? Manager,
    bool IsManager,
    bool IsRetired,
    string? NextSession);
