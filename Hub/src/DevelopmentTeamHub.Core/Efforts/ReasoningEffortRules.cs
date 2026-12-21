namespace DevelopmentTeamHub.Core;

/// <summary>按制作人确定的档位范围判断输入。权限取决于生效任职和指定来源，不依赖岗位名称。</summary>
internal static class ReasoningEffortRules
{
    /// <summary>规范化请求并限制档位。未知值及其他工作模式不能充当推理强度。</summary>
    /// <param name="effort">外部传入或从历史读取的档位。</param>
    /// <param name="isDesignatedRoot">目标是否为制作人明确指定的在任顶层负责人。</param>
    /// <returns>符合上限的小写档位。越限时以业务错误拒绝，不自动降档。</returns>
    public static string RequireAllowed(string effort, bool isDesignatedRoot) =>
        effort.Trim().ToLowerInvariant() switch
        {
            "low" => "low",
            "medium" => "medium",
            "high" => "high",
            "xhigh" when isDesignatedRoot => "xhigh",
            "max" when isDesignatedRoot => "max",
            "ultra" => throw new HubException("ultra_disabled", "团队全员禁用 Ultra，制作人指定的负责人也不例外。"),
            "xhigh" or "max" => throw new HubException("effort_limit", "只有制作人明确指定的顶层负责人可以超过 High。"),
            _ => throw new HubException("invalid_effort", "请使用 low、medium、high。制作人还可为顶层负责人指定 xhigh 或 max。")
        };
}
