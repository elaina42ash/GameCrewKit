namespace DevelopmentTeamHub.Core;

/// <summary>成员名册快照。成员身份在更换会话时保留，当前会话可以为空。</summary>
/// <param name="Id">工作空间内的稳定代号。</param>
/// <param name="Name">对人显示的姓名。</param>
/// <param name="Team">自定义团队名。</param>
/// <param name="Role">自定义职责。</param>
/// <param name="Session">生效的外部会话标识，离岗时为空。</param>
public sealed record AgentSnapshot(
    string Id,
    string Name,
    string? Team,
    string? Role,
    string? Session);
