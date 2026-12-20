using System.Text.Json;

namespace DevelopmentTeamHub.Tests;

/// <summary>真实子进程同时访问本地数据的正确性验证，不收集性能基准。</summary>
internal static partial class HubChecks
{
    /// <summary>同时发送多组写请求，并在不同进程中重放同一个提交。</summary>
    /// <param name="box">测试目录。</param>
    private static async Task CheckConcurrency(CliSandbox box)
    {
        // 1. 使用多批独立写入，每位发件人有多封不同的信。
        var senders = new[] { "alpha", "beta", "gamma" };
        var writes = Enumerable.Range(0, 12).Select(index => box.Invoke(senders[index % senders.Length],
            ["send", "--to", "observer", "--subject", "并发批次", "--message", $"内容 {index}", "--key", $"parallel-{index}"]));
        var results = await Task.WhenAll(writes);
        Expect(results.Select(item => item.GetProperty("result").GetProperty("id").GetString()).Distinct().Count() == 12, "十二笔独立写入均返回独立结果");
        var letters = (await Result(box, "delta", "inbox")).EnumerateArray()
            .Select(item => item.GetProperty("message")).Where(msg => msg.GetProperty("subject").GetString() == "并发批次").ToArray();
        Expect(letters.Length == 12 && letters.Select(msg => msg.GetProperty("body").GetString()).Distinct().Count() == 12, "并发写入无覆盖和丢失");

        // 2. 同一成员的同一请求并发重放，数据库只产生一笔效果。
        var same = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => box.Invoke("alpha",
            ["send", "--to", "observer", "--subject", "唯一批次", "--message", "只要一份", "--key", "same-request"])));
        Expect(same.Count(item => !item.GetProperty("replayed").GetBoolean()) == 1
            && same.Select(item => item.GetProperty("result").GetProperty("id").GetString()).Distinct().Count() == 1, "八进程重放同一请求只提交一次");
        var unique = (await Result(box, "delta", "inbox")).EnumerateArray()
            .Count(item => item.GetProperty("message").GetProperty("subject").GetString() == "唯一批次");
        Expect(unique == 1, "收件箱没有重复记录");

        // 3. 两个独立调用同时消费同一版本。重复动作也必须明确指定相同重试身份。
        var claims = Enumerable.Range(0, 6).Select(async index =>
        {
            // 各调用有单独请求号，只有首个能取得该版本。
            var output = await box.Race("delta", ["task", "accept", "C", "--version", "3", "--key", $"claim-{index}"]);
            return output;
        });
        var winners = await Task.WhenAll(claims);
        Expect(winners.Count(item => item) == 1, "六进程争用同一任务版本，只有一次有效推进");
        var final = await Result(box, "alpha", "task", "show", "C");
        Expect(final.GetProperty("steps").GetArrayLength() == 4 && final.GetProperty("task").GetProperty("state").GetString() == "active", "条件提交和历史原子一致");
    }

    /// <summary>跨空间隔离、解绑和接替。</summary>
    /// <param name="box">测试目录。</param>
    private static async Task CheckSwitch(CliSandbox box)
    {
        // 1. 同一成员迁入新线程，用户未读、已接手、已同步状态全部保留。
        var before = await Result(box, "beta", "history");
        var cursor = (await Result(box, "beta", "sync")).GetProperty("confirmed").GetInt64();
        await Fails(box, "epsilon", "stale_session", "错误的旧线程不能抢占", "rebind", "--workspace", SPACE, "--agent", "writer", "--previous", "missing");
        await Result(box, "epsilon", "rebind", "--workspace", SPACE, "--agent", "writer", "--previous", "beta");
        await Fails(box, "beta", "not_bound", "旧会话失效", "inbox", "--workspace", SPACE);
        var after = await Result(box, "epsilon", "history");
        Expect(before.GetRawText() == after.GetRawText() && (await Result(box, "epsilon", "sync")).GetProperty("confirmed").GetInt64() == cursor, "换线程后收发历史、回执和游标连续");
        await Result(box, "epsilon", "leave");
        await Result(box, "alpha", "send", "--to", "writer", "--message", "离岗留言");
        var pending = await Result(box, "alpha", "pending");
        Expect(pending.EnumerateArray().Single(p => p.GetProperty("agent").GetString() == "writer").GetProperty("session").ValueKind == JsonValueKind.Null, "离岗时不会投给旧线程");
        await Result(box, "zeta", "rebind", "--workspace", SPACE, "--agent", "writer", "--previous", "none");
        Expect((await Result(box, "zeta", "inbox"))[0].GetProperty("message").GetProperty("body").GetString() == "离岗留言", "接替者收到离岗消息");

        // 2. 同一线程进入两个明确授权的工作空间后不允许猜测。分别核对记录和名册。
        const string SECOND = "另一项业务";
        await Result(box, "alpha", "init", "--workspace", SECOND, "--agent", "lead");
        await Fails(box, "alpha", "workspace_ambiguous", "多空间线程必须明确目标", "next");
        Expect((await Result(box, "alpha", "history", "--workspace", SECOND)).GetArrayLength() == 0
            && (await Result(box, "alpha", "members", "--workspace", SECOND)).GetArrayLength() == 1, "同名同线程隔离其他项目");
        await Fails(box, "alpha", "unknown_agent", "跨项目不能误发", "send", "--workspace", SECOND, "--to", "writer", "--message", "不得跨项目");
        Expect((await Result(box, "alpha", "history", "--workspace", SPACE)).GetArrayLength() > 0, "原空间数据保持完整");
    }
}
