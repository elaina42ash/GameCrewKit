using System.Text.Json;

namespace DevelopmentTeamHub.Tests;

/// <summary>对一对多消息与增量通知进行进程间验证。</summary>
internal static partial class HubChecks
{
    /// <summary>重放多人分发、回执、管道与异常中断恢复。</summary>
    /// <param name="box">专用测试环境。</param>
    private static async Task CheckMail(CliSandbox box)
    {
        // 1. 检查原子发送、同一请求重放和不同请求的边界。
        await Fails(box, "alpha", "unknown_agent", "多人发送中一个目标无效时整笔回滚", "send", "--to", "writer", "--to", "missing", "--message", "请勿落盘");
        Expect((await Result(box, "beta", "inbox")).GetArrayLength() == 0, "回滚后没有部分投递");
        string[] send = ["send", "--to", "writer", "--to", "writer", "--cc", "proof", "--subject", "校对", "--message", "稿件 '正文' 日本語 🛶", "--key", "draft-1"];
        var first = await box.Invoke("alpha", send);
        var message = first.GetProperty("result").GetProperty("id").GetString()!;
        var routes = first.GetProperty("notify");
        Expect(routes.GetArrayLength() == 1 && routes[0].GetProperty("agent").GetString() == "writer", "只主动提醒主送人");
        var again = await box.Invoke("alpha", send);
        Expect(again.GetProperty("replayed").GetBoolean() && again.GetProperty("result").GetProperty("id").GetString() == message, "相同请求只持久化一次");
        await Fails(box, "alpha", "key_conflict", "同一请求号不能替换正文", "send", "--to", "writer", "--message", "替换", "--key", "draft-1");
        var history = await Result(box, "alpha", "history");
        Expect(history.GetArrayLength() == 1 && history[0].GetProperty("receipts").GetArrayLength() == 2, "一份正文、两份独立回执");
        var received = await Result(box, "gamma", "inbox", "--unread");
        Expect(received[0].GetProperty("receipts").GetArrayLength() == 1 && received[0].GetProperty("message").GetProperty("body").GetString() == send[10], "抄送收件与多语言正文");
        await Fails(box, "delta", "missing_message", "无关成员按编号也无法读取来信", "show", message);
        await Fails(box, "delta", "missing_message", "无关成员不能跟帖", "reply", message, "--message", "无权回复");
        await Fails(box, "alpha", "not_recipient", "发件人不能冒领", "ack", message);

        // 2. 仅查看不修改进度。确认同步与接手为两个互不代替的动作。
        Expect(received[0].GetProperty("receipts")[0].GetProperty("isCopy").GetBoolean()
            && !history[0].GetProperty("receipts")[1].GetProperty("isCopy").GetBoolean(), "历史记录保留主送和抄送区别");
        var peek = await Result(box, "beta", "sync", "--limit", "1");
        var cursor = peek.GetProperty("through").GetInt64().ToString();
        Expect((await Result(box, "beta", "sync")).GetProperty("changes").GetArrayLength() == 1, "同步输出丢失可重读");
        await Fails(box, "gamma", "invalid_cursor", "不能使用其他成员的游标", "sync", "--confirm", cursor);
        Expect((await Result(box, "beta", "sync", "--confirm", cursor)).GetProperty("changes").GetArrayLength() == 0, "按本人游标推进");
        Expect((await Result(box, "beta", "inbox", "--unread")).GetArrayLength() == 1, "同步确认没有误标已读");
        var read = await Result(box, "beta", "read", message);
        Expect(read.GetProperty("acceptedAt").ValueKind == JsonValueKind.Null && (await Result(box, "gamma", "inbox", "--unread")).GetArrayLength() == 1, "已读不代表接手且不影响抄送人");
        var ack = await Result(box, "beta", "ack", message);
        var duplicate = await Result(box, "beta", "ack", message);
        Expect(ack.GetRawText() == duplicate.GetRawText() && ack.GetProperty("acceptedAt").ValueKind == JsonValueKind.String, "重复接手保留首次时间");
        Expect((await Result(box, "alpha", "sync")).GetProperty("changes").GetArrayLength() == 1, "接手只通知一次");
        Expect((await Result(box, "alpha", "pending")).GetArrayLength() == 0, "确认处理后撤销提醒");
        Expect((await Result(box, "gamma", "sync")).GetProperty("changes")[0].GetProperty("kind").GetString() == "message.copy", "抄送有清晰标记");
        var text = "第一行\n--正文\n包含 | & $ 空格\n";
        var reply = (await box.Invoke("beta", ["reply", message, "--stdin"], text: text)).GetProperty("result");
        var original = await Result(box, "alpha", "show", reply.GetProperty("id").GetString()!);
        Expect(original.GetProperty("message").GetProperty("body").GetString() == text && reply.GetProperty("replyTo").GetString() == message, "管道回复保留原文和父引用");
        Expect(!first.GetProperty("result").TryGetProperty("body", out _) && !again.GetProperty("result").TryGetProperty("body", out _)
            && !reply.TryGetProperty("body", out _), "发送和重试只返回凭据，正文不重复进入发送者上下文");
        Expect((await Result(box, "gamma", "inbox")).GetArrayLength() == 1, "私下回复不会自动抄送");
        Expect((await Result(box, "alpha", "history", "--limit", "1", "--offset", "1"))[0].GetProperty("message").GetProperty("id").GetString() == message, "分页按消息而非回执数量计算");

        // 3. 在通知发出之后追加新消息，迟到的宿主回执不能抹去新消息。
        await Result(box, "alpha", "send", "--to", "writer", "--message", "同文");
        var through = (await Result(box, "alpha", "pending"))[0].GetProperty("through").GetInt64().ToString();
        await Result(box, "alpha", "send", "--to", "writer", "--message", "同文");
        Expect((await Result(box, "alpha", "pending"))[0].GetProperty("count").GetInt32() == 2, "独立发送同文保留两封，通知合并");
        await Fails(box, "alpha", "stale_session", "错误目标线程不能确认已提醒", "notified", "--to", "writer", "--through", through, "--session", "nobody");
        var confirmed = await Result(box, "alpha", "notified", "--to", "writer", "--through", through, "--session", "beta");
        Expect(confirmed.GetProperty("cleared").GetInt32() == 1 && (await Result(box, "alpha", "pending"))[0].GetProperty("count").GetInt32() == 1, "旧批次只消除覆盖范围内的提醒");
        Expect((await Result(box, "beta", "inbox", "--unread")).GetArrayLength() == 2, "外部通知不等于收件签收");
        Expect((await Result(box, "delta", "wait", "--seconds", "0")).GetProperty("changes").GetArrayLength() == 0, "零秒等待正常返回");
        var waiting = Result(box, "delta", "wait", "--seconds", "8");
        await Result(box, "alpha", "send", "--to", "observer", "--message=--使用等号");
        Expect((await waiting).GetProperty("changes").GetArrayLength() == 1, "等待进程不持有写锁，其他进程可投递");
    }
}
