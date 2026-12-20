using System.Text.Json;

namespace DevelopmentTeamHub.Tests;

/// <summary>验证真实进程内的批量回执和只读待办不会代替成员作出未声明的决定。</summary>
internal static partial class HubChecks
{
    #region 批量收信

    /// <summary>核对同一批次任一操作失败后的回执、提醒、游标与原始消息。</summary>
    /// <param name="path">待验命令入口。使用独立数据库，避免已有回执影响结果。</param>
    private static async Task CheckBatch(string path)
    {
        // 1. 同一成员同时收到主送和抄送，第二人看到的是另一条个人时间线。
        using var box = new CliSandbox(path);
        await Result(box, "sender", "init", "--workspace", SPACE, "--agent", "lead");
        await Result(box, "reader", "join", "--workspace", SPACE, "--agent", "reviewer");
        await Result(box, "other", "join", "--workspace", SPACE, "--agent", "proof");
        var work = (await Result(box, "sender", "send", "--to", "reviewer", "--subject", "审稿",
            "--message", "本次工作正文")).GetProperty("id").GetString()!;
        var copy = (await Result(box, "sender", "send", "--to", "proof", "--cc", "reviewer",
            "--message", "查阅用正文")).GetProperty("id").GetString()!;
        var through = (await Result(box, "reader", "sync")).GetProperty("through").GetInt64();
        var foreign = (await Result(box, "other", "sync")).GetProperty("through").GetInt64();
        var hidden = (await Result(box, "sender", "send", "--to", "proof",
            "--message", "不向验收人投递")).GetProperty("id").GetString()!;

        // 2. 后一个对象或最后的序号出错，前面的阅读、签收和发件人动态都不能留下。
        await Fails(box, "reader", "missing_message", "后项不可见时整个批次失败",
            "batch", "--read", copy, "--ack", work, "--ack", hidden, "--confirm", through.ToString());
        await Fails(box, "reader", "invalid_cursor", "不能以别人的序号推进本人的批次",
            "batch", "--ack", work, "--confirm", foreign.ToString());
        var unchanged = await Result(box, "reader", "next");
        Expect(unchanged.GetProperty("unread").GetArrayLength() == 2
            && unchanged.GetProperty("updates").GetProperty("confirmed").GetInt64() == 0
            && (await Result(box, "sender", "sync")).GetProperty("changes").GetArrayLength() == 0
            && (await Result(box, "sender", "pending")).GetArrayLength() == 2,
            "失败批次完整回滚回执、进度、接手动态与待提醒");
        await Fails(box, "sender", "not_recipient", "发送人不能在批次中代收",
            "batch", "--ack", work);
        await Fails(box, "reader", "usage", "空批次不会隐式确认当前页", "batch");

        // 3. 模拟处理旧页期间又来了两封信。回包只能翻到实际返回的那一条。
        var late = (await Result(box, "sender", "send", "--to", "reviewer",
            "--subject", "追加一", "--message", "第一份新正文")).GetProperty("id").GetString()!;
        var last = (await Result(box, "sender", "send", "--to", "reviewer",
            "--subject", "追加二", "--message", "第二份新正文")).GetProperty("id").GetString()!;
        string[] request = ["batch", "--read", copy, "--ack", work, "--ack", work, "--read", work,
            "--confirm", through.ToString(), "--limit", "1"];
        var response = await Result(box, "reader", request);
        var receipts = response.GetProperty("receipts");
        var read = receipts.EnumerateArray().Single(entry => entry.GetProperty("id").GetString() == copy);
        var accepted = receipts.EnumerateArray().Single(entry => entry.GetProperty("id").GetString() == work);
        Expect(receipts.GetArrayLength() == 2 && read.GetProperty("isCopy").GetBoolean()
            && read.GetProperty("readAt").ValueKind == JsonValueKind.String
            && read.GetProperty("acceptedAt").ValueKind == JsonValueKind.Null
            && accepted.GetProperty("acceptedAt").ValueKind == JsonValueKind.String
            && !response.GetRawText().Contains("正文"), "重复编号只回一份最终回执，已读与接手分开，无正文回传");
        var page = response.GetProperty("updates");
        var edge = page.GetProperty("through").GetInt64();
        Expect(page.GetProperty("confirmed").GetInt64() == through && edge > through
            && page.GetProperty("hasMore").GetBoolean() && page.GetProperty("changes").GetArrayLength() == 1
            && page.GetProperty("changes")[0].GetProperty("reference").GetString() == late
            && page.GetProperty("changes")[0].GetProperty("sequence").GetInt64() == edge,
            "只确认调用者声明的进度，探测下一条不会越过本页最后一条");
        var retry = await Result(box, "reader", request);
        Expect(receipts.GetRawText() == retry.GetProperty("receipts").GetRawText()
            && (await Result(box, "sender", "sync")).GetProperty("changes").GetArrayLength() == 1,
            "重复批次保留初始时间，只产生一次接手动态");

        // 4. 显式确认与只做回执可分别进行。过时批次不能倒退进度或连带签收新信。
        var tail = await Result(box, "reader", "batch", "--confirm", edge.ToString(), "--limit", "1");
        Expect(!tail.GetProperty("updates").GetProperty("hasMore").GetBoolean()
            && tail.GetProperty("updates").GetProperty("changes")[0].GetProperty("reference").GetString() == last
            && (await Result(box, "reader", "inbox", "--unread")).GetArrayLength() == 2,
            "单独推进进度不代签任何信件，末页恰满时不误报还有下一页");
        var old = await Result(box, "reader", request);
        var only = await Result(box, "reader", "batch", "--read", late);
        Expect(old.GetProperty("updates").GetProperty("confirmed").GetInt64() == edge
            && only.GetProperty("updates").GetProperty("confirmed").GetInt64() == edge
            && (await Result(box, "other", "inbox", "--unread")).GetArrayLength() == 2,
            "没有确认参数不推进，旧进度不倒退，其他收件人未受影响");
        var parallel = await Task.WhenAll(Result(box, "reader", "batch", "--ack", last),
            Result(box, "reader", "batch", "--ack", last));
        Expect(parallel[0].GetProperty("receipts").GetRawText() == parallel[1].GetProperty("receipts").GetRawText()
            && (await Result(box, "sender", "sync")).GetProperty("changes").GetArrayLength() == 2,
            "并发批次只新增一条接手动态");
    }

    #endregion

    #region 个人待办简报

    /// <summary>检验初次简报、翻页与恢复。个人变化、当前未读和本人待通知他人的事项分别核对。</summary>
    /// <param name="path">待验命令入口。</param>
    private static async Task CheckBrief(string path)
    {
        // 1. 接收一封信并只确认时间线，留下未读。另有一条本人发出的未提醒信件。
        using var box = new CliSandbox(path);
        await Result(box, "a", "init", "--workspace", SPACE, "--agent", "editor");
        await Result(box, "b", "join", "--workspace", SPACE, "--agent", "author");
        await Result(box, "c", "join", "--workspace", SPACE, "--agent", "other");
        var first = (await Result(box, "a", "send", "--to", "author", "--subject", "保留的旧信",
            "--message", "只应出现在完整版的正文")).GetProperty("id").GetString()!;
        var cursor = (await Result(box, "b", "sync")).GetProperty("through").GetInt64().ToString();
        await Result(box, "b", "sync", "--confirm", cursor);
        await Result(box, "b", "send", "--to", "other", "--message", "仍需提醒");
        var home = await Result(box, "b", "next", "--brief");
        Expect(home.GetProperty("unread").GetArrayLength() == 1
            && home.GetProperty("unread")[0].GetProperty("id").GetString() == first
            && home.GetProperty("unread")[0].GetProperty("subject").GetString() == "保留的旧信"
            && !home.GetRawText().Contains("只应出现在完整版") && home.GetProperty("pending").GetArrayLength() == 1,
            "简报保留已同步但未读的旧信与待提醒对象，不回传正文");
        var empty = await Result(box, "b", "next", "--after", cursor);
        Expect(empty.GetProperty("unread").GetArrayLength() == 0
            && empty.GetProperty("updates").GetProperty("changes").GetArrayLength() == 0
            && empty.GetProperty("pending")[0].GetProperty("session").GetString() == "codex:c",
            "无新增变化时不重发旧信，但保留正在等待宿主提醒的会话");

        // 2. 插入其他成员的变化制造序号空洞。限页不能用邮箱最新一封顶替本页的第一封。
        var copy = (await Result(box, "a", "send", "--to", "other", "--cc", "author",
            "--subject", "校对", "--message", "副本正文")).GetProperty("id").GetString()!;
        await Result(box, "a", "send", "--to", "other", "--message", "其他成员的私信");
        var latest = (await Result(box, "a", "send", "--to", "author", "--message", "最新正文"))
            .GetProperty("id").GetString()!;
        await Result(box, "a", "task", "create", "draft", "--title", "准备稿件", "--to", "author");
        var tip = await Result(box, "b", "next", "--brief", "--after", cursor, "--limit", "1");
        var page = tip.GetProperty("updates");
        var cutoff = page.GetProperty("through").GetInt64().ToString();
        Expect(page.GetProperty("hasMore").GetBoolean() && tip.GetProperty("unread").GetArrayLength() == 1
            && tip.GetProperty("unread")[0].GetProperty("isCopy").GetBoolean()
            && tip.GetProperty("unread")[0].GetProperty("id").GetString() == copy
            && tip.GetProperty("tasks").GetArrayLength() == 0 && !tip.GetRawText().Contains("正文"),
            "增量首页按个人变化取抄送，不混入其他人或下一页的消息和任务");
        var rest = await Result(box, "b", "next", "--after", cutoff, "--limit", "2");
        var restUpdates = rest.GetProperty("updates");
        var end = restUpdates.GetProperty("through").GetInt64().ToString();
        Expect(!restUpdates.GetProperty("hasMore").GetBoolean() && restUpdates.GetProperty("changes").GetArrayLength() == 2
            && rest.GetProperty("unread")[0].GetProperty("id").GetString() == latest
            && rest.GetProperty("tasks")[0].GetProperty("id").GetString() == "draft"
            && rest.GetProperty("tasks")[0].GetProperty("version").GetInt64() == 1,
            "实际序号翻页完整返回后续待办，恰满一页不误报");
        var small = await Result(box, "b", "next", "--brief", "--limit", "1");
        var original = await Result(box, "b", "next");
        Expect(small.GetProperty("hasMoreUnread").GetBoolean() && small.GetProperty("unread").GetArrayLength() == 1
            && original.GetProperty("unread").GetArrayLength() == 3 && original.GetRawText().Contains("副本正文")
            && original.GetProperty("updates").GetProperty("confirmed").GetInt64().ToString() == cursor
            && !original.TryGetProperty("hasMoreUnread", out _),
            "简报只读，旧 next 仍返回完整的未读正文和原格式");
        await Result(box, "b", "read", copy);
        var replay = await Result(box, "b", "next", "--after", cursor, "--limit", "1");
        Expect(replay.GetProperty("unread").GetArrayLength() == 0
            && replay.GetProperty("updates").GetProperty("through").GetInt64().ToString() == cutoff
            && (await Result(box, "b", "next", "--after", end)).GetProperty("tasks").GetArrayLength() == 0,
            "回看已读变化不伪造未读，未变任务不重复返回");
        await Fails(box, "b", "usage", "简报不得隐式改进度", "next", "--brief", "--confirm", end);
        await Fails(box, "b", "usage", "增量页长沿用正数契约", "next", "--after", end, "--limit", "0");

        // 3. 同名新稿登记后，简报仍必须引用任务当时提交的版本。验收和退回使用明确的任务版本。
        await Result(box, "a", "subscribe", "text");
        await Result(box, "b", "task", "accept", "draft", "--version", "1");
        await Result(box, "b", "publish", "text", "--revision", "R1", "--path", "first.md", "--digest", "abc");
        await Result(box, "b", "task", "submit", "draft", "--version", "2", "--artifact", "text", "--revision", "R1");
        await Result(box, "b", "publish", "text", "--revision", "R2", "--path", "second.md", "--digest", "xyz");
        var review = await Result(box, "a", "next", "--brief", "--after", "0", "--limit", "2147483647");
        var target = review.GetProperty("reviews")[0];
        Expect(target.GetProperty("task").GetString() == "draft" && target.GetProperty("version").GetInt64() == 3
            && target.GetProperty("artifact").GetProperty("id").GetString() == "text"
            && target.GetProperty("artifact").GetProperty("revision").GetString() == "R1"
            && review.GetProperty("updates").GetProperty("changes").EnumerateArray().Any(change =>
                change.GetProperty("kind").GetString() == "artifact.published" && change.GetProperty("revision").GetString() == "R2"),
            "发布动态可见新稿，待验任务仍绑定交验时的 R1");
        await Result(box, "a", "task", "return", "draft", "--version", "3", "--note", "请补校样");
        var past = await Result(box, "a", "next", "--after", "0");
        Expect(past.GetProperty("reviews").GetArrayLength() == 0 && past.GetProperty("tasks").GetArrayLength() == 0,
            "复读历史提交通知不复活已经退回的待验稿");
        await Fails(box, "a", "stale_task", "不能按简报中的旧版本批准已退稿件",
            "task", "approve", "draft", "--version", "3");
    }

    #endregion
}
