namespace DevelopmentTeamHub.Tests;

/// <summary>在相同隔离根中运行两个真实程序，区分可读的旧布局和必须拒绝的新布局。</summary>
internal static partial class HubChecks
{
    /// <summary>旧空间保留自由派工。明确开启管理的空间不可被旧客户端写入。</summary>
    /// <param name="baseline">支持原布局的旧入口。</param>
    /// <param name="current">本次构建或解压验证的入口。</param>
    private static async Task CheckCompatibilityAsync(string baseline, string current)
    {
        // 1. 用原程序建立原有数据，并从新程序读取确切身份、任务及消息。
        using var box = new CliSandbox(current);
        await box.Invoke("old", ["init", "--agent", "one", "--workspace", SPACE], alternate: baseline);
        await box.Invoke("two", ["join", "--agent", "two", "--workspace", SPACE], alternate: baseline);
        await box.Invoke("old", ["task", "create", "before", "--to", "two", "--title", "旧工作"], alternate: baseline);
        await box.Invoke("two", ["send", "--to", "one", "--message", "旧收件"], alternate: baseline);
        var oldInbox = await Result(box, "old", "next");
        Expect(oldInbox.GetProperty("unread").GetArrayLength() == 1 && !oldInbox.TryGetProperty("decisions", out _),
            "新程序读取旧收件，不自动改变自由空间输出");
        await Fails(box, "old", "mode_mismatch", "禁止把已有空间隐式改成管理模式", "init", "--managed",
            "--workspace", SPACE, "--agent", "one");
        await Result(box, "two", "task", "handoff", "before", "--to", "one", "--note", "自由模式", "--version", "1");
        var returned = await box.Invoke("old", ["task", "show", "before"], alternate: baseline);
        Expect(returned.GetProperty("result").GetProperty("task").GetProperty("owner").GetString() == "one", "旧程序回读新程序的自由转派");

        // 2. 可选的请求记录不阻止旧程序完成任务，新程序从关联工作读回真实状态。
        await Result(box, "two", "request", "create", "R", "--to", "one", "--title", "可选请求");
        await Result(box, "old", "request", "assign", "R", "--to", "two", "--task", "after", "--note", "安排", "--version", "1");
        await box.Invoke("two", ["task", "accept", "after", "--version", "1"], alternate: baseline);
        await box.Invoke("two", ["task", "submit", "after", "--version", "2", "--note", "提交"], alternate: baseline);
        await box.Invoke("old", ["task", "approve", "after", "--version", "3"], alternate: baseline);
        var request = (await Result(box, "two", "request", "show", "R")).GetProperty("request");
        Expect(request.GetProperty("state").GetString() == "fulfilled", "旧程序完成任务，新程序正确回查请求结果");

        // 3. 同根混用时旧程序显式指定自由空间。新布局在开始操作前就必须拒绝旧客户端。
        await Result(box, "root", "init", "--managed", "--agent", "root", "--workspace", "管理空间");
        await box.Invoke("root", ["whoami", "--workspace", "管理空间"], "unsupported_schema", alternate: baseline);
        await box.Invoke("imposter", ["join", "--workspace", "管理空间", "--agent", "unknown"], "unsupported_schema", alternate: baseline);
        Expect((await Result(box, "root", "members")).GetArrayLength() == 1, "旧入口拒绝读写管理空间，名册无新增");
        var free = await box.Invoke("old", ["whoami", "--workspace", SPACE], alternate: baseline);
        Expect(free.GetProperty("actor").GetString() == "one", "显式指定的旧空间仍可使用");
        await Result(box, "fresh", "init", "--workspace", "普通新空间", "--agent", "fresh");
        var readNew = await box.Invoke("fresh", ["whoami", "--workspace", "普通新空间"], alternate: baseline);
        Expect(readNew.GetProperty("actor").GetString() == "fresh", "原程序也能读取新建普通空间");
    }
}
