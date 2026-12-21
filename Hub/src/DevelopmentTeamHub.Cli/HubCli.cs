using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DevelopmentTeamHub.Adapters.Codex;
using DevelopmentTeamHub.Core;
using DevelopmentTeamHub.Storage.Sqlite;
using Microsoft.Data.Sqlite;

namespace DevelopmentTeamHub.Cli;

/// <summary>命令行组合入口。每次调用绑定一个宿主会话、一个工作空间和一个短事务。</summary>
internal static class HubCli
{
    #region 输入与输出

    // 结果直接写入终端，禁止将输出原样嵌入 HTML。
    private static readonly JsonSerializerOptions JSON = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>运行一次本地调用。所有成功的写入都在输出前完成提交。</summary>
    /// <param name="args">命令行参数。</param>
    /// <returns>0 表示成功，2 表示输入或协作条件不满足，3 表示持久化问题，4 表示意外故障。</returns>
    internal static int Main(string[] args)
    {
        Console.InputEncoding = Encoding.UTF8;
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
        {
            Console.WriteLine(Usage.HELP);
            return 0;
        }

        try
        {
            // 1. 会话和空间分别确定。初始登记必须提供负责人核实的空间标识。
            var input = new CliInvocation(args);
            var home = GetHome();
            if (input.Name == "effort designate")
            {
                // 2. 制作人没有员工会话，单独处理，不能进入其他命令的身份或重放路径。
                Console.WriteLine(DesignateEffort(home, input));
                return 0;
            }
            var session = new CodexSessionProvider().GetSession();
            var workspace = input.Optional("workspace") ?? Environment.GetEnvironmentVariable("DTH_WORKSPACE");
            if (string.IsNullOrWhiteSpace(workspace))
            {
                if (input.Name is "init" or "join" or "rebind") throw CliInvocation.Usage("登记时请指定 --workspace 项目标识。");
                workspace = SqliteHubDataStorage.Locate(home, session);
            }
            // 3. 等待时每次独立读取，绝不持事务睡眠。
            var response = input.Name == "wait"
                ? Wait(home, workspace, session, input)
                : Run(home, workspace, session, input);
            Console.WriteLine(response);
            return 0;
        }
        catch (HubException error) { return Error(2, error.Code, error.Message); }
        catch (SqliteException error)
        {
            return Error(3, "database", $"SQLite {error.SqliteErrorCode}/{error.SqliteExtendedErrorCode}。请核对数据库、锁和访问权限，重试前用原请求号查证。");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Error(3, "io", "本地读写未完成，请检查 DTH_HOME、权限及磁盘。输出中断时请使用原请求号核实结果。");
        }
        catch (Exception error)
        {
            return Error(4, "internal", "未预期的本地错误 " + error.GetType().Name + "。请保留操作步骤并检查提交结果。");
        }
    }

    /// <summary>输出结构化失败信息，不泄漏堆栈、连接字符串或消息正文。</summary>
    /// <param name="exit">进程退出状态。</param>
    /// <param name="code">机器可判别的错误代号。</param>
    /// <param name="message">给调用者的提示。</param>
    /// <returns>指定的非零状态。</returns>
    private static int Error(int exit, string code, string message)
    {
        Console.Error.WriteLine(JsonSerializer.Serialize(new { ok = false, error = new { code, message } }, JSON));
        return exit;
    }

    /// <summary>确定数据目录，禁止把缺失的本地目录静默映射到当前工程。</summary>
    /// <returns>独立于宿主工作目录的根路径。</returns>
    private static string GetHome()
    {
        var configured = Environment.GetEnvironmentVariable("DTH_HOME");
        if (!string.IsNullOrWhiteSpace(configured)) return Path.GetFullPath(configured);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(local)) throw CliInvocation.Usage("当前用户无本地应用目录，请指定 DTH_HOME。");
        return Path.Combine(local, "DevelopmentTeamHub");
    }

    #endregion

    #region 一次性事务与幂等提交

    /// <summary>制作人从独立本机终端明确指定工作空间和顶层成员，正常线程无法使用此入口。</summary>
    /// <param name="home">团队的数据根目录。</param>
    /// <param name="input">只接受指定命令的显式参数。</param>
    /// <returns>事务已提交的制作人决定，未执行外部操作。</returns>
    private static string DesignateEffort(string home, CliInvocation input)
    {
        // 1. 此入口不根据环境默认空间或旧线程猜测授权目标。
        CodexSessionProvider.RequireProducerTerminal();
        var workspace = input.Need("workspace");
        using var data = SqliteHubDataStorage.Open(home, workspace, true, false);
        var result = new HubSystem(data, string.Empty).DesignateEffort(input.Id, input.Need("effort"));

        // 2. 保持员工命令的返回结构，制作人没有员工代号，也没有代发提醒。
        var response = JsonSerializer.Serialize(new { ok = true, workspace, actor = (string?)null,
            replayed = false, result, notify = Array.Empty<NotificationSnapshot>() }, JSON);
        data.Commit();
        return response;
    }

    /// <summary>在一次事务内核实身份、执行业务、记录重放信息和取得通知建议。</summary>
    /// <param name="home">数据目录。</param>
    /// <param name="workspace">目标空间。</param>
    /// <param name="session">当前会话。</param>
    /// <param name="input">已解析的命令。</param>
    /// <returns>已提交结果的 JSON 文本。</returns>
    private static string Run(string home, string workspace, string session, CliInvocation input)
    {
        // 1. 写入先获取事务再核对身份，换岗期间不会使用旧绑定提交。
        using var data = SqliteHubDataStorage.Open(home, workspace, input.Writes, input.Name == "init", input.Has("managed"));
        var hub = new HubSystem(data, session);
        var actor = input.Name is "join" or "init" or "rebind" ? input.Need("agent") : hub.Identify().Id;
        var key = input.Optional("key");
        var prior = key is null ? null : data.GetRequest(actor, key);
        var fingerprint = key is null ? null : input.Fingerprint();

        // 2. 数据库内重放原始业务结果。通知提示始终从当下的名册与处理进度计算。
        JsonElement result;
        if (prior is not null)
        {
            if (prior.Fingerprint != fingerprint)
                throw new HubException("key_conflict", "同一成员的该请求号已经用于不同内容。");
            result = JsonSerializer.Deserialize<JsonElement>(prior.ResultJson);
        }
        else
        {
            var value = new HubCommands(hub, data, input, actor).Execute();
            result = JsonSerializer.SerializeToElement(value, JSON);
            if (key is not null) data.AddRequest(actor, key, new RequestSnapshot(fingerprint!, result.GetRawText()));
        }
        var notify = input.Writes && input.Name != "leave" && data.FindSession(session) is not null ? hub.Pending() : [];
        var response = JsonSerializer.Serialize(new { ok = true, workspace, actor, replayed = prior is not null, result, notify }, JSON);
        // 3. 预先完成序列化，只有事务成功后才把结果交给调用方。
        data.Commit();
        return response;
    }

    #endregion

    #region 有界等待

    /// <summary>等待当前成员的变化。进程随超时退出，不开常驻服务，读取期间不推进确认位置。</summary>
    /// <param name="home">数据目录。</param>
    /// <param name="workspace">目标空间。</param>
    /// <param name="session">当前会话。</param>
    /// <param name="input">含等待秒数的参数。</param>
    /// <returns>有更新或超时的最后一次读取结果。</returns>
    private static string Wait(string home, string workspace, string session, CliInvocation input)
    {
        // 1. 使用单调时钟，不受系统时区或日期变化影响。每秒检测一次，最后一轮仅等待剩余时长。
        var seconds = input.Number("seconds");
        if (seconds >= TimeSpan.MaxValue.TotalSeconds) throw CliInvocation.Usage("等待时长超出系统时间范围。");
        var timeout = TimeSpan.FromSeconds(seconds);
        var timer = Stopwatch.StartNew();
        var interval = TimeSpan.FromSeconds(1);
        while (true)
        {
            // 2. 退出短读事务后才等待，只有可见变化才能结束等待，不会替其他成员消费。
            var response = Run(home, workspace, session, input);
            using var document = JsonDocument.Parse(response);
            var changed = document.RootElement.GetProperty("result").GetProperty("changes").GetArrayLength() > 0;
            var remaining = timeout - timer.Elapsed;
            if (changed || remaining <= TimeSpan.Zero) return response;
            Thread.Sleep(remaining < interval ? remaining : interval);
        }
    }

    #endregion
}
