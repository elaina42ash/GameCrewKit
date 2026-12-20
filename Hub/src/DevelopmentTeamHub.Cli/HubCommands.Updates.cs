using DevelopmentTeamHub.Core;

namespace DevelopmentTeamHub.Cli;

/// <summary>组织同一工作空间内的回执与增量结果。原有用例检查本人权限并维护时间线。</summary>
internal sealed partial class HubCommands
{
    #region 一次处理多封信

    /// <summary>仅处理逐项列出的消息和显式确认的序号，返回每封信的最终回执与紧接着的一页变化。</summary>
    /// <param name="limit">本次返回的变化条数上限，不限制需处理的回执。</param>
    /// <returns>不含信件正文的提交结果。外层事务成功后才能输出。</returns>
    private object ReceiveBatch(int? limit)
    {
        // 1. 同一编号只处理一次。接手本身已包含阅读，只有明确列在 --ack 下才可接手。
        var acceptIds = input.Many("ack").ToHashSet(StringComparer.Ordinal);
        var messageIds = input.Many("read").Union(input.Many("ack"), StringComparer.Ordinal);
        long? confirm = input.Has("confirm") ? input.Number("confirm") : null;

        // 2. 在 HubCli 已取得的写事务内执行。任一回执或进度失败均向外传播，由事务统一回滚。
        var receipts = messageIds.Select(id =>
        {
            var receipt = hub.Receive(id, acceptIds.Contains(id));
            return new { id, receipt.ReadAt, receipt.AcceptedAt, receipt.IsCopy };
        }).ToArray();
        var (page, hasMore) = ReadPage(confirm, null, limit);
        return new { receipts, updates = new { page.Confirmed, page.Through, hasMore, page.Changes } };
    }

    #endregion

    #region 个人待办简报

    /// <summary>首次接续读取当前可行动的摘要，指定起点时只投影本页涉及的任务与来信。</summary>
    /// <param name="limit">变化页的大小，未指定起点时也限制当前未读信的数量。</param>
    /// <returns>本次事务的只读提示。待提醒人来自发件记录，独立于自己的收件时间线。</returns>
    private object NextBrief(int? limit)
    {
        // 1. 增量页的 through 只来自变化索引。不能拿邮箱的最新编号或其他成员的序号推算。
        long? after = input.Has("after") ? input.Number("after") : null;
        var (page, hasMore) = ReadPage(null, after, limit);
        var incremental = after.HasValue;
        var work = BriefTasks(page, incremental);
        var (unread, hasMoreUnread) = BriefUnread(page, incremental, limit);

        // 2. 当前任务才是可执行动作的依据。报告提交时的引用，不跟随同名成果之后的发布。
        var tasks = work.Select(task => new { task.Id, task.Title, task.State, task.Version }).ToArray();
        var reviews = work.Where(task => task.State == "submitted").Select(task => new
        {
            task = task.Id,
            task.Version,
            artifact = task.Artifact is null ? null : new { id = task.Artifact, task.Revision }
        }).ToArray();

        // 3. 发出的提醒即使没有自己的新变化也可能待发送，始终返回当前清单。
        var changes = page.Changes.Select(BriefChange).ToArray();
        var updates = new { page.Confirmed, page.Through, hasMore, changes };
        var pending = hub.Pending();
        var decisions = Decisions(incremental ? page : null);
        return decisions is null ? new { tasks, reviews, unread, hasMoreUnread, updates, pending }
            : new { tasks, reviews, unread, hasMoreUnread, updates, pending, decisions };
    }

    /// <summary>用变化中的任务编号限定本页范围，仍由核心判断当前归属和可执行状态。</summary>
    /// <param name="page">当前成员本页变化。</param>
    /// <param name="incremental">是否只关心本页涉及的任务。</param>
    /// <returns>只属于本人的当前执行或验收任务。</returns>
    private IReadOnlyList<WorkItemSnapshot> BriefTasks(SyncResult page, bool incremental)
    {
        // 1. 未限定起点时保留已同步但没完成的工作。没有任务变化的增量查询无需扫描全部任务。
        if (!incremental) return hub.NextTasks();
        var changed = page.Changes.Where(change => change.Kind.StartsWith("task.", StringComparison.Ordinal))
            .Select(change => change.Reference).ToHashSet(StringComparer.Ordinal);
        return changed.Count == 0 ? [] : hub.NextTasks().Where(task => changed.Contains(task.Id)).ToArray();
    }

    /// <summary>读取未读信摘要。增量模式仅核对本页中的来信，不将邮箱的独立分页误用为变化分页。</summary>
    /// <param name="page">个人变化页。</param>
    /// <param name="incremental">是否按变化顺序精确定位来信。</param>
    /// <param name="limit">接续时的未读信页长，增量模式由变化页决定上限。</param>
    /// <returns>去除正文后的未读信，以及接续模式是否有更多旧信。</returns>
    private (object[] Unread, bool HasMoreUnread) BriefUnread(SyncResult page, bool incremental, int? limit)
    {
        // 1. 处理旧页时来信可能已经读过。只核对本人的回执，抄送和主送仍可区分。
        IEnumerable<LetterSnapshot> letters;
        var hasMoreUnread = false;
        if (incremental)
        {
            letters = page.Changes.Where(change => change.Kind is "message.received" or "message.copy")
                .Select(change => hub.Letter(change.Reference));
        }
        else
        {
            var inbox = data.GetLetters(actor, false, true, ProbeLimit(limit), 0);
            hasMoreUnread = limit.HasValue && inbox.Count > limit.Value;
            letters = inbox.Take(limit ?? inbox.Count);
        }

        // 2. 发给自己时可能还能看到其他收件人的回执，不能把这些状态当作自己的或放入简报。
        var unread = new List<object>();
        foreach (var letter in letters)
        {
            var receipt = letter.Receipts.Single(row => row.Agent == actor);
            if (receipt.ReadAt is null)
                unread.Add(new { letter.Message.Id, letter.Message.Sender, letter.Message.Subject, receipt.IsCopy });
        }
        return (unread.ToArray(), hasMoreUnread);
    }

    /// <summary>压缩重复的标题与时间，保留定位变化所需的顺序、来源、类别和对象。</summary>
    /// <param name="change">已经过收件人过滤的变化。</param>
    /// <returns>发布通知额外保留确切修订号，避免回查时误取最新版。</returns>
    private static object BriefChange(ChangeSnapshot change) =>
        change.Kind == "artifact.published"
            ? new { change.Sequence, change.From, change.Kind, change.Reference, revision = change.Summary }
            : new { change.Sequence, change.From, change.Kind, change.Reference };

    #endregion

    #region 按本人时间线分页

    /// <summary>在同一次事务里读取变化并判断有无下一页，探测行不能成为建议确认位置。</summary>
    /// <param name="confirm">本人明确声明已处理的序号，空值不推进持久进度。</param>
    /// <param name="after">临时回看起点，空值沿用持久进度。</param>
    /// <param name="limit">调用者实际请求的页长。</param>
    /// <returns>本页及是否仍有后续变化。</returns>
    private (SyncResult Page, bool HasMore) ReadPage(long? confirm, long? after, int? limit)
    {
        // 1. 多取一条作探测，保留旧有的无上限和最大整数语义。
        var page = hub.Sync(confirm, after, ProbeLimit(limit));
        if (limit is null || page.Changes.Count <= limit.Value) return (page, false);

        // 2. 各成员序号并不连续，必须从真实返回的最后一条获取 through。
        var visible = page.Changes.Take(limit.Value).ToArray();
        return (new SyncResult(page.Confirmed, visible[^1].Sequence, visible), true);
    }

    /// <summary>将正数页长转为带一条探测记录的查询上限。</summary>
    /// <param name="limit">已通过 CLI 检查的页长。</param>
    /// <returns>无上限或已达整数边界时维持原值。</returns>
    private static int? ProbeLimit(int? limit) => limit is < int.MaxValue ? limit + 1 : limit;

    #endregion
}
