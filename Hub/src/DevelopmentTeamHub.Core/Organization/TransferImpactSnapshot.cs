namespace DevelopmentTeamHub.Core;

/// <summary>同一读取时点的组织交接清单。提交时需重新核实相关记录未变。</summary>
/// <param name="Position">当前任职。</param>
/// <param name="Reports">直属成员代号。</param>
/// <param name="Invitations">尚未接手的下级。</param>
/// <param name="Tasks">未结承办、验收及原派工任务。</param>
/// <param name="Requests">仍需处理或接收结果的请求。</param>
/// <param name="Grants">需要重新核实的直联。</param>
/// <param name="Waiting">根据公开工作记录确认的等待方及相应编号。</param>
/// <param name="Check">本次清单及组织版本对应的有效性凭据。</param>
public sealed record TransferImpactSnapshot(
    PositionSnapshot Position,
    IReadOnlyList<string> Reports,
    IReadOnlyList<InvitationSnapshot> Invitations,
    IReadOnlyList<WorkItemSnapshot> Tasks,
    IReadOnlyList<WorkRequestSnapshot> Requests,
    IReadOnlyList<ContactGrantSnapshot> Grants,
    IReadOnlyList<WaitingMemberSnapshot> Waiting,
    string Check);
