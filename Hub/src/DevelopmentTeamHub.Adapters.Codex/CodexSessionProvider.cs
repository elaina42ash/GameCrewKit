using DevelopmentTeamHub.Core;

namespace DevelopmentTeamHub.Adapters.Codex;

/// <summary>从 Codex 命令子进程获取所属线程。身份线索不能替代项目和授权核对。</summary>
public sealed class CodexSessionProvider : ISessionProvider
{
    /// <inheritdoc/>
    public string GetSession()
    {
        // 1. 仅使用宿主提供的线程编号，不用当前目录、显示名或工作回合猜测成员。
        var thread = Environment.GetEnvironmentVariable("CODEX_THREAD_ID");
        return string.IsNullOrWhiteSpace(thread)
            ? throw new HubException("no_session", "缺少 CODEX_THREAD_ID。请从目标 Codex 线程执行，或使用隔离演示。")
            : "codex:" + thread;
    }

    /// <summary>将宿主原始编号和已带前缀的标识统一，用于交接时核对旧线程。</summary>
    /// <param name="value">预期旧线程。</param>
    /// <returns>带平台前缀的会话标识。</returns>
    public static string Normalize(string value) => value.StartsWith("codex:", StringComparison.Ordinal)
        ? value : "codex:" + value;

    /// <summary>制作人命令只能从独立终端进入，共享系统账号的本地进程仍须互信。</summary>
    public static void RequireProducerTerminal()
    {
        // 1. 明确拒绝已有宿主身份的调用，不能通过命令行开关让 AI 冒充制作人。
        if (Environment.GetEnvironmentVariable("CODEX_THREAD_ID") is not null)
            throw new HubException("producer_only", "请由制作人在独立本机终端操作，AI 线程不能指定顶层档位。");
    }
}
