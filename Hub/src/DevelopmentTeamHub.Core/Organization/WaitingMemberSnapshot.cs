namespace DevelopmentTeamHub.Core;

/// <summary>由协作记录确认的等待关系。仅列成员及工作编号，不推测私信中的意图。</summary>
/// <param name="Agent">正在等待输入的成员代号。</param>
/// <param name="Kind">等待请求裁定、验收、成果、前置任务或直联会签。</param>
/// <param name="Reference">等待方对应的请求、任务或授权编号。</param>
/// <param name="DependsOn">等待的关联任务，非依赖和成果场景为空。</param>
public sealed record WaitingMemberSnapshot(string Agent, string Kind, string Reference, string? DependsOn);
