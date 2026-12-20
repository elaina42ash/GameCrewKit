using System.Text;
using System.Text.Json;

namespace DevelopmentTeamHub.Tests;

/// <summary>用五个隔离身份回放相同的六项编辑工作，比较命令次数和实际 JSON 输出体积。</summary>
/// <remarks>只在测试入口显式传入 --compare 时执行。每次运行均使用独立目录，不复制正式数据。</remarks>
internal sealed class WorkflowReplay
{
    #region 样本与计量

    // 空间名保持一致，避免把空间名的字节差异计入某种工作方式。
    private const string SPACE = "协作回放";
    // 当前运行的隔离进程环境，由比较入口负责释放。
    private readonly CliSandbox sandbox;
    // 只在本来就需要处理信件时合并回执和进度。
    private readonly bool batch;
    // 仅在检查依赖状态时使用简报，需读正文和实际验收时两组仍使用完整版。
    private readonly bool brief;
    // 每个观察者上次检查依赖时看到的序号。观察不替成员提交进度。
    private readonly Dictionary<string, long> observed = new(StringComparer.Ordinal);
    // 成功启动并核对的命令次数。
    private int calls;
    // 完整 JSON 信封的 UTF-8 字节，不含终端末尾换行。
    private long bytes;
    // 接手和查阅次数分开统计，以发现漏收及抄送被误签。
    private int accepted;
    // 仅作参考的抄送信件数量。
    private int copies;

    /// <summary>为一个指定的启动入口建立一次独立的操作计数。</summary>
    /// <param name="sandbox">本次专属的工作空间。</param>
    /// <param name="batch">是否合并已经明确的回执。</param>
    /// <param name="brief">是否按变化检查依赖。</param>
    private WorkflowReplay(CliSandbox sandbox, bool batch, bool brief)
    {
        this.sandbox = sandbox;
        this.batch = batch;
        this.brief = brief;
    }

    /// <summary>运行旧包、候选包原命令和三种可选策略，逐组核实结果，输出可复核的汇总。</summary>
    /// <param name="baseline">原包可执行入口。</param>
    /// <param name="candidate">本轮构建或解压的入口。</param>
    internal static async Task CompareAsync(string baseline, string candidate)
    {
        // 1. 两组原命令用于核对兼容性。然后分别切换回执、依赖观察，最后合用。
        foreach (var (mode, path, batch, brief) in new[]
        {
            ("baseline", baseline, false, false),
            ("compatible", candidate, false, false),
            ("batch", candidate, true, false),
            ("brief", candidate, false, true),
            ("both", candidate, true, true)
        })
        {
            using var box = new CliSandbox(path);
            var run = new WorkflowReplay(box, batch, brief);
            await run.ExecuteAsync();
            Console.WriteLine(JsonSerializer.Serialize(new { mode, run.calls, run.bytes, run.accepted, run.copies }));
        }
    }

    /// <summary>统一统计完整返回值，包含通知、身份信息、额外查询和最终核对成本。</summary>
    /// <param name="actor">合成的线程身份。</param>
    /// <param name="args">单次 CLI 参数。</param>
    /// <returns>本次业务结果，失败由沙箱中止测试。</returns>
    private async Task<JsonElement> CallAsync(string actor, params string[] args)
    {
        // 1. 请求及计量均基于真实子进程返回的 JSON，不合成估算长度。
        var reply = await sandbox.Invoke(actor, args);
        calls++;
        bytes += Encoding.UTF8.GetByteCount(reply.GetRawText());
        return reply.GetProperty("result");
    }

    #endregion

    #region 六项工作的条件与交接

    /// <summary>同一组工作包含四项准备、汇总和独立复查。封面退回两次，正文退回四次。</summary>
    private async Task ExecuteAsync()
    {
        // 1. 登记负责人和四名成员，准备共同要求与两份直交参考。
        await CallAsync("chief", "init", "--workspace", SPACE, "--agent", "chief");
        foreach (var member in new[] { "author", "artist", "editor", "proof" })
            await CallAsync(member, "join", "--workspace", SPACE, "--agent", member);
        await CallAsync("chief", "send", "--to", "author", "--to", "artist", "--to", "editor", "--to", "proof",
            "--subject", "交付范围", "--message", "每一稿单独留存，核对引用和原件再签收。");
        await CallAsync("author", "send", "--to", "artist", "--to", "editor", "--cc", "proof",
            "--subject", "编辑约定", "--message", "来稿使用同一份目录和参考清单。");
        await CallAsync("chief", "send", "--to", "proof", "--cc", "editor",
            "--subject", "独立复查", "--message", "检查送审和归档的版本相同。");

        // 2. 所有工作先登记。检查每项通过后的可领取性，不靠预设的通过次数省略查询。
        await CallAsync("chief", "task", "create", "plan", "--to", "author", "--title", "整理目录");
        await CallAsync("chief", "task", "create", "art", "--to", "artist", "--title", "封面排版");
        await CallAsync("chief", "task", "create", "draft", "--to", "editor", "--reviewer", "proof", "--title", "正文交验");
        await CallAsync("chief", "task", "create", "check", "--to", "proof", "--title", "独立审校");
        await CallAsync("chief", "task", "create", "bundle", "--to", "editor", "--title", "收齐四稿",
            "--depends", "plan", "--depends", "art", "--depends", "draft", "--depends", "check");
        await CallAsync("chief", "task", "create", "verify", "--to", "proof", "--title", "复查收录件", "--depends", "bundle");
        await CheckReadyAsync("editor", "bundle", false);
        await SubmitAsync("plan", "author", "chief", 1);
        await CheckReadyAsync("editor", "bundle", false);
        await SubmitAsync("art", "artist", "chief", 3);
        await CheckReadyAsync("editor", "bundle", false);
        await SubmitAsync("draft", "editor", "proof", 5);
        await CheckReadyAsync("editor", "bundle", false);
        await SubmitAsync("check", "proof", "chief", 1);
        await CheckReadyAsync("editor", "bundle", true);
        await CheckReadyAsync("proof", "verify", false);
        await SubmitAsync("bundle", "editor", "chief", 1);
        await CheckReadyAsync("proof", "verify", true);
        await SubmitAsync("verify", "proof", "chief", 1);

        // 3. 核对独立预期，不能让两个版本以相同方式漏项却被判为一致。
        var tasks = await CallAsync("chief", "tasks");
        if (tasks.GetArrayLength() != 6 || accepted != 13 || copies != 8)
            throw new InvalidOperationException($"请复核六项任务及主送、抄送回执 {accepted}/{copies}。");
        foreach (var (id, version) in new[] { ("plan", 4), ("art", 10), ("draft", 16), ("check", 4), ("bundle", 5), ("verify", 5) })
        {
            var task = tasks.EnumerateArray().Single(row => row.GetProperty("id").GetString() == id);
            if (task.GetProperty("state").GetString() != "done" || task.GetProperty("version").GetInt32() != version)
                throw new InvalidOperationException("工作状态与手工推导的版本不符 " + id);
        }
        foreach (var actor in new[] { "chief", "author", "artist", "editor", "proof" })
        {
            var result = await CallAsync(actor, "next");
            if (new[] { "tasks", "reviews", "unread", "pending" }.Any(key => result.GetProperty(key).GetArrayLength() != 0))
                throw new InvalidOperationException("仍有待办、未读或未处理的提醒 " + actor);
        }
    }

    /// <summary>在同样的七个交接点检查下游状态。首次读摘要，后续只需看本成员新增的变化。</summary>
    /// <param name="actor">下游成员。</param>
    /// <param name="id">待解除阻塞的工作。</param>
    /// <param name="ready">这一步应否刚刚放行。</param>
    private async Task CheckReadyAsync(string actor, string id, bool ready)
    {
        // 1. 观察不写回任何游标。只有实际完成处理的地方才会确认。
        string[] command = !brief ? ["next"] : observed.TryGetValue(actor, out var after)
            ? ["next", "--after", after.ToString()] : ["next", "--brief"];
        var result = await CallAsync(actor, command);
        observed[actor] = result.GetProperty("updates").GetProperty("through").GetInt64();
        var released = result.GetProperty("tasks").EnumerateArray().Any(task =>
            task.GetProperty("id").GetString() == id && task.GetProperty("state").GetString() == "ready");
        if (released != ready) throw new InvalidOperationException("下游放行时机错误 " + id);
    }

    /// <summary>完整读取承接和验收依据。按候选轮次退回原任务，最终批准指定版本。</summary>
    /// <param name="id">工作及成果编号。</param>
    /// <param name="owner">制作者。</param>
    /// <param name="reviewer">独立审稿人。</param>
    /// <param name="rounds">第几稿才通过。</param>
    private async Task SubmitAsync(string id, string owner, string reviewer, int rounds)
    {
        for (var round = 1; round <= rounds; round++)
        {
            // 1. 取得真实可领版本，退稿后必须看到上一次给出的原因。
            var work = await ProcessInboxAsync(owner);
            var task = work.GetProperty("tasks").EnumerateArray().Single(row => row.GetProperty("id").GetString() == id);
            if (round > 1 && task.GetProperty("note").GetString() != "请按批注修订")
                throw new InvalidOperationException("未取回返工依据 " + id);
            var active = await CallAsync(owner, "task", "accept", id, "--version", task.GetProperty("version").ToString());
            var revision = $"R{round}";
            var path = $"{id}/{revision}.md";
            await CallAsync(owner, "publish", id, "--revision", revision, "--path", path, "--digest", $"{id}-{round}");
            await CallAsync(owner, "task", "submit", id, "--version", active.GetProperty("version").ToString(),
                "--artifact", id, "--revision", revision);

            // 2. 两种方式均完整读取交验稿。回放只检查引用，未把样本路径冒充实际文件。
            var entry = await ProcessInboxAsync(reviewer);
            var review = entry.GetProperty("reviews").EnumerateArray().Single(row => row.GetProperty("task").GetString() == id);
            var artifact = review.GetProperty("artifact");
            if (artifact.GetProperty("location").GetString() != path || artifact.GetProperty("revision").GetString() != revision
                || artifact.GetProperty("digest").GetString() != $"{id}-{round}")
                throw new InvalidOperationException("验收引用偏离交稿 " + id);
            var version = review.GetProperty("version").ToString();
            if (round == rounds)
                await CallAsync(reviewer, "task", "approve", id, "--version", version);
            else
            {
                await CallAsync(reviewer, "task", "return", id, "--version", version, "--note", "请按批注修订");
                await CallAsync(reviewer, "send", "--to", owner, "--cc", reviewer == "chief" ? "editor" : "chief",
                    "--subject", "标注位置", "--message", $"请看批注清单 {id}/{revision}，保留上一稿以便复核。");
            }
        }
    }

    #endregion

    #region 处理信件和进度

    /// <summary>先取到全部正文。用相同的收件人决策，对比逐条调用与批次处理。</summary>
    /// <param name="actor">模拟收件人。</param>
    /// <returns>本次查阅时的完整待办，供后续实际验收。</returns>
    private async Task<JsonElement> ProcessInboxAsync(string actor)
    {
        // 1. 只以当前本人收件记录作为依据，抄送仅查阅。没有来信时两组均沿用 sync。
        var result = await CallAsync(actor, "next");
        var updates = result.GetProperty("updates");
        var confirm = updates.GetProperty("through").ToString();
        var options = new List<string> { "batch", "--confirm", confirm };
        foreach (var letter in result.GetProperty("unread").EnumerateArray())
        {
            var message = letter.GetProperty("message");
            if (string.IsNullOrEmpty(message.GetProperty("body").GetString()))
                throw new InvalidOperationException("查阅时没有正文");
            var id = message.GetProperty("id").GetString()!;
            var copy = letter.GetProperty("receipts")[0].GetProperty("isCopy").GetBoolean();
            if (copy) copies++;
            else accepted++;
            var action = copy ? "read" : "ack";
            if (batch)
            {
                options.Add("--" + action);
                options.Add(id);
            }
            else
            {
                var receipt = await CallAsync(actor, action, id);
                if (copy != (receipt.GetProperty("acceptedAt").ValueKind == JsonValueKind.Null))
                    throw new InvalidOperationException("单条回执与处理意图不符");
            }
        }

        // 2. 进度和回执各自验证，不能只根据退出码判定成功。
        if (batch && result.GetProperty("unread").GetArrayLength() > 0)
        {
            var saved = await CallAsync(actor, options.ToArray());
            var receipts = saved.GetProperty("receipts");
            if (receipts.GetArrayLength() != result.GetProperty("unread").GetArrayLength()
                || receipts.EnumerateArray().Any(row => row.GetProperty("isCopy").GetBoolean()
                    != (row.GetProperty("acceptedAt").ValueKind == JsonValueKind.Null)))
                throw new InvalidOperationException("批量回执与处理意图不符");
            updates = saved.GetProperty("updates");
        }
        else updates = await CallAsync(actor, "sync", "--confirm", confirm);
        if (updates.GetProperty("confirmed").ToString() != confirm)
            throw new InvalidOperationException("未按处理页推进进度");
        return result;
    }

    #endregion
}
