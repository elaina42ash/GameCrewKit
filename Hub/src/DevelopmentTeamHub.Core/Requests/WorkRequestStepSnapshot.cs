namespace DevelopmentTeamHub.Core;

/// <summary>请求的一次处理，只引用原件，不复制问题和证据。</summary>
/// <param name="Version">处理后的请求版本。</param>
/// <param name="Actor">实际操作者。</param>
/// <param name="Operation">提出、转交、答复、拒绝、派工或人员接替。</param>
/// <param name="Decider">操作后的决策人。</param>
/// <param name="Contact">操作后的联系人。</param>
/// <param name="Note">此次决定依据。</param>
/// <param name="At">发生时间。</param>
public sealed record WorkRequestStepSnapshot(
    long Version,
    string Actor,
    string Operation,
    string Decider,
    string Contact,
    string? Note,
    string At);
