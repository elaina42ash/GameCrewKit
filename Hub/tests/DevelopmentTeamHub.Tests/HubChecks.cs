using System.Text.Json;

namespace DevelopmentTeamHub.Tests;

/// <summary>真实进程集成用例。任何断言失败都以非零退出，避免仅凭脚本运行结束误判通过。</summary>
internal static partial class HubChecks
{
    #region 测试入口

    // 样本覆盖中文、路径保留字符及大小写，数据库路径不能直接拼接该值。
    private const string SPACE = "隔离项目:/协作团队";
    // 成功检查点数，程序单线程顺序汇总。
    private static int passed;

    /// <summary>针对本地构建、发布目录或独立解压的 CLI 执行同一组场景。</summary>
    /// <param name="args">常规验收指定一个入口，--managed 测管理场景，--effort 测档位。--effort-compat、--compat 和 --compare 接收原版及候选入口。</param>
    /// <returns>全部通过返回零，任何失败均返回非零。</returns>
    internal static async Task<int> Main(string[] args)
    {
        try
        {
            // 1. 对照回放需要旧包，仅由维护者显式发起，不给正常构建增加旧版本依赖。
            if (args is ["--compat", var baseline, var current])
            {
                await CheckCompatibilityAsync(baseline, current);
                Console.WriteLine($"PASS {passed} 项新旧入口兼容检查。");
                return 0;
            }
            if (args is ["--effort-compat", var originalHub, var candidateHub])
            {
                await CheckEffortCompatibilityAsync(originalHub, candidateHub);
                Console.WriteLine($"PASS {passed} 项强度扩展兼容检查。");
                return 0;
            }
            if (args is ["--effort", var effort])
            {
                await CheckEffortAsync(effort);
                Console.WriteLine($"PASS {passed} 项推理强度检查。");
                return 0;
            }
            if (args is ["--managed", var managed])
            {
                await CheckManagedAsync(managed);
                Console.WriteLine($"PASS {passed} 项组织协作检查。");
                return 0;
            }
            if (args is ["--compare", var original, var candidate])
            {
                await WorkflowReplay.CompareAsync(original, candidate);
                return 0;
            }

            // 2. 用单独的工作空间核查一批回执与新到变化之间的边界。
            await CheckBatch(args.Single());
            await CheckBrief(args.Single());
            // 3. 用同一组隔离身份覆盖全链路，保留多次命令启动后的持久状态。
            using var box = new CliSandbox(args.Single());
            await CheckIdentity(box);
            await CheckMail(box);
            await CheckWork(box);
            await CheckConcurrency(box);
            await CheckSwitch(box);
            await CheckManagedAsync(args.Single());
            Console.WriteLine($"PASS {passed} 项检查，测试数据为独立进程和独立本地工作空间。");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }

    /// <summary>断言可观察行为并留出可追溯名称。</summary>
    /// <param name="condition">已从真实输出计算的条件。</param>
    /// <param name="title">验证目标。</param>
    private static void Expect(bool condition, string title)
    {
        if (!condition) throw new InvalidOperationException("未通过 " + title);
        Console.WriteLine($"OK {++passed:D2}  {title}");
    }

    /// <summary>简化读取成功结果。</summary>
    /// <param name="box">隔离环境。</param>
    /// <param name="session">输入的模拟线程。</param>
    /// <param name="args">调用参数。</param>
    /// <returns>业务结果。</returns>
    private static async Task<JsonElement> Result(CliSandbox box, string session, params string[] args) =>
        (await box.Invoke(session, args)).GetProperty("result");

    /// <summary>检查具体错误代号，防止其它故障被误认为正确拒绝。</summary>
    /// <param name="box">隔离环境。</param>
    /// <param name="session">模拟线程或缺失身份。</param>
    /// <param name="code">预期错误。</param>
    /// <param name="title">检查说明。</param>
    /// <param name="args">调用参数。</param>
    private static async Task Fails(CliSandbox box, string? session, string code, string title, params string[] args)
    {
        await box.Invoke(session, args, code);
        Expect(true, title);
    }

    #endregion

    #region 成员注册

    /// <summary>检查未登记身份、重登和冲突绑定。</summary>
    /// <param name="box">隔离环境。</param>
    private static async Task CheckIdentity(CliSandbox box)
    {
        // 1. 没有宿主身份或空间时不得自动建库。
        await Fails(box, null, "no_session", "无宿主身份", "whoami");
        await Fails(box, "alpha", "workspace_missing", "未初始化不写入", "join", "--workspace", SPACE, "--agent", "lead");
        await Fails(box, "alpha", "usage", "绑定不靠工作目录猜测", "init", "--agent", "lead");
        var leader = await Result(box, "alpha", "init", "--workspace", SPACE, "--agent", "lead", "--name", "主编");
        Expect(leader.GetProperty("session").GetString() == "codex:alpha", "会话映射");
        // 2. 用非游戏团队验证通用性。
        foreach (var (session, agent) in new[] { ("beta", "writer"), ("gamma", "proof"), ("delta", "observer") })
            await Result(box, session, "join", "--workspace", SPACE, "--agent", agent, "--name", "同名成员");
        await Result(box, "beta", "join", "--workspace", SPACE, "--agent", "writer", "--name", "同名成员");
        Expect((await Result(box, "alpha", "members")).GetArrayLength() == 4, "同名不冲突，重复登记不增员");
        await Fails(box, "epsilon", "agent_exists", "不能覆盖既有员工", "join", "--workspace", SPACE, "--agent", "writer");
        await Fails(box, "gamma", "session_in_use", "同一会话不误绑多人", "join", "--workspace", SPACE, "--agent", "other");
        await Fails(box, "epsilon", "not_bound", "未绑定者不能查看名册", "members", "--workspace", SPACE);
        await Fails(box, "beta", "usage", "拒绝拼错的选项", "send", "--to", "proof", "--mesage", "未提交");
    }

    #endregion
}
