using DevelopmentTeamHub.Core;

namespace DevelopmentTeamHub.Adapters.Codex;

/// <summary>把已裁定的强度请求映射成宿主参数。不会创建、发送或唤醒线程。</summary>
public static class CodexEffortAdapter
{
    /// <summary>保留原请求编号，将内部会话还原为桌面端线程编号。配置历史不能直接当作调度指令。</summary>
    /// <param name="dispatch">当前事务经 Core 核准的创建或联系结果。</param>
    /// <returns>操作名、待传递的宿主字段及未核对状态，调用方另行提供已获授权的正文和目标项目。</returns>
    public static object ToHostRequest(EffortDispatchResult dispatch)
    {
        // 1. 只映射明确的宿主参数，拒绝缺失档位和无法定位的目标。
        var request = dispatch.Request;
        var thinking = request.Effort ?? throw new HubException("effort_unset", "缺少已核准的推理强度。");
        var verification = "unverified";
        if (request.Operation == "prepare")
            return new { request, action = "create_thread", parameters = new { thinking }, verification };
        if (request.Operation != "dispatch" || request.Session is not { } session ||
            !session.StartsWith("codex:", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(session["codex:".Length..]))
            throw new HubException("invalid_dispatch", "没有匹配本次调度的 Codex 会话。");

        // 2. 宿主使用原始线程编号，数据库中的会话仍保留平台前缀。
        return new { request, action = "send_message_to_thread",
            parameters = new { threadId = session["codex:".Length..], thinking }, verification };
    }
}
