namespace DevelopmentTeamHub.Core;

/// <summary>待接手岗位。只有指定会话实际登记后，成员才进入有效组织。</summary>
/// <param name="Agent">预留的成员代号。</param>
/// <param name="Manager">邀请者兼直属负责人。</param>
/// <param name="IsManager">是否带队。</param>
/// <param name="Session">获准登记的目标会话。</param>
public sealed record InvitationSnapshot(
    string Agent,
    string Manager,
    bool IsManager,
    string Session);
