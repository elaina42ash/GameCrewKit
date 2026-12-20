namespace DevelopmentTeamHub.Core;

/// <summary>一份协作请求的当前去向。保留原始报告人，负责人决定如何处理。</summary>
/// <param name="Id">请求编号。</param>
/// <param name="Author">原始报告人。</param>
/// <param name="Contact">接收答复的当前成员。</param>
/// <param name="Title">需要解决的问题。</param>
/// <param name="Evidence">原始依据或位置。</param>
/// <param name="Decider">当前处理人或最终裁定者。</param>
/// <param name="State">等待决定、已答复、已拒绝、已派工或已完成。</param>
/// <param name="Version">请求版本。</param>
/// <param name="Task">正式派工后唯一关联的任务。</param>
/// <param name="Note">最近一次处理意见。</param>
/// <param name="CreatedAt">首次提出时间。</param>
public sealed record WorkRequestSnapshot(
    string Id,
    string Author,
    string Contact,
    string Title,
    string? Evidence,
    string Decider,
    string State,
    long Version,
    string? Task,
    string? Note,
    string CreatedAt);
