using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace DevelopmentTeamHub.Tests;

/// <summary>通过独立子进程调用真实 CLI，每次显式覆盖子进程的身份与数据目录。</summary>
/// <remarks>仅模拟宿主环境变量，不与真实 Codex 用户线程通信，禁止测试写入正式名册。</remarks>
internal sealed class CliSandbox : IDisposable
{
    #region 隔离目录与程序

    // 只持有本次测试临时目录，不接收外部清理目标。
    private readonly string home = Path.Combine(Path.GetTempPath(), "dth-tests-" + Guid.NewGuid().ToString("N"));
    // 明确指定的真实可执行文件或程序集。
    private readonly string executable;

    /// <summary>为一个独立测试集合建立临时数据根目录。</summary>
    /// <param name="path">CLI 可执行文件或入口 DLL。</param>
    internal CliSandbox(string path)
    {
        executable = Path.GetFullPath(path);
        if (!File.Exists(executable)) throw new FileNotFoundException("请先构建命令行入口。", executable);
        Directory.CreateDirectory(home);
    }

    /// <summary>清理本次测试生成且位于临时根下的目录。</summary>
    public void Dispose()
    {
        // 1. 只删除本实例分配的临时目录，不接受用户指定的清理路径。
        var root = Path.GetFullPath(Path.GetTempPath());
        var target = Path.GetFullPath(home);
        if (Path.GetDirectoryName(target) == Path.TrimEndingDirectorySeparator(root)
            && Path.GetFileName(target).StartsWith("dth-tests-", StringComparison.Ordinal)
            && Directory.Exists(target) && !File.GetAttributes(target).HasFlag(FileAttributes.ReparsePoint))
            Directory.Delete(target, true);
    }

    #endregion

    #region 命令执行

    /// <summary>验证争用同一工作版本时只能成功或返回明确的过期错误。</summary>
    /// <param name="session">模拟成员会话。</param>
    /// <param name="args">带有预期版本的操作。</param>
    /// <returns>本调用是否赢得提交。</returns>
    internal async Task<bool> Race(string session, string[] args) =>
        (await Invoke(session, args, allowStale: true)).GetProperty("ok").GetBoolean();

    /// <summary>启动一个新进程并核对返回协议。失败用例必须返回匹配的错误代号。</summary>
    /// <param name="session">合成线程，为空时验证未提供身份的情况。</param>
    /// <param name="args">逐个传入的参数，绕开 shell 字符转义差异。</param>
    /// <param name="error">预期失败代号，空表示成功。</param>
    /// <param name="text">可选的管道文本。</param>
    /// <param name="allowStale">仅在争用同一任务版本时允许明确的冲突结果。</param>
    /// <returns>解析后的独立 JSON 结果。</returns>
    /// <param name="alternate">兼容性测试在同一隔离根中调用的另一份真实程序。</param>
    internal async Task<JsonElement> Invoke(string? session, string[] args, string? error = null, string? text = null,
        bool allowStale = false, string? alternate = null)
    {
        // 1. 只改变子进程环境。明确去除上游提供的正式工作空间参数。
        var entry = alternate is null ? executable : Path.GetFullPath(alternate);
        var dll = entry.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
        var start = new ProcessStartInfo(dll ? "dotnet" : entry)
        {
            WorkingDirectory = home,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            StandardInputEncoding = new UTF8Encoding(false)
        };
        start.Environment["DTH_HOME"] = home;
        start.Environment.Remove("DTH_WORKSPACE");
        if (session is null) start.Environment.Remove("CODEX_THREAD_ID");
        else start.Environment["CODEX_THREAD_ID"] = session;
        if (dll) start.ArgumentList.Add(entry);
        foreach (var arg in args) start.ArgumentList.Add(arg);

        // 2. 并行消费两个输出通道，关闭标准输入使管道命令可以结束。
        using var child = Process.Start(start) ?? throw new InvalidOperationException("无法启动 dth。");
        var stdout = child.StandardOutput.ReadToEndAsync();
        var stderr = child.StandardError.ReadToEndAsync();
        if (text is not null) await child.StandardInput.WriteAsync(text);
        child.StandardInput.Close();
        await child.WaitForExitAsync();
        var output = (await stdout).Trim();
        var failure = (await stderr).Trim();
        if (allowStale && child.ExitCode == 2) error = "stale_task";

        // 3. 正常操作不得偷偷附带错误，业务失败不得返回成功码或无关原因。
        if ((error is null && (child.ExitCode != 0 || failure.Length != 0))
            || (error is not null && (child.ExitCode != 2 || output.Length != 0)))
            throw new InvalidOperationException($"{session} {string.Join(' ', args)} -> {child.ExitCode} {output} {failure}");
        var result = JsonSerializer.Deserialize<JsonElement>(error is null ? output : failure);
        if (result.GetProperty("ok").GetBoolean() != (error is null)
            || (error is not null && result.GetProperty("error").GetProperty("code").GetString() != error))
            throw new InvalidOperationException($"预期 {error ?? "成功"}，实际为 {result}");
        return result;
    }

    #endregion
}
