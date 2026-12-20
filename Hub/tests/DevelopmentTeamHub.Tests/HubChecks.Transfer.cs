using System.Text.Json;

namespace DevelopmentTeamHub.Tests;

/// <summary>多级组织的真实交接回归。清单、变更与回查使用不同的命令进程。</summary>
internal static partial class HubChecks
{
    #region 会话接续

    /// <summary>单独组建模拟团队，验证会话切换与原岗接替的区别。</summary>
    /// <param name="entry">当前交付入口。</param>
    private static async Task CheckTransferAsync(string entry)
    {
        // 1. 对错误线程、撤销的邀请及尚未指定接班人的顶层离开做反向检查。
        using var box = new CliSandbox(entry);
        await Result(box, "root", "init", "--workspace", SPACE, "--agent", "root", "--managed");
        await Fails(box, "root", "successor_required", "顶层管理不会因一次 leave 失去全部接续入口", "leave");
        await Result(box, "root", "org", "invite", "pending", "--session", "p1");
        await Fails(box, "p2", "invitation_required", "新员工必须匹配邀请会话", "join", "--workspace", SPACE, "--agent", "pending");
        await Result(box, "root", "org", "cancel", "pending");
        await Fails(box, "p1", "invitation_required", "撤销邀请后原会话不能接手", "join", "--workspace", SPACE, "--agent", "pending");
        await EnrollAsync(box, "root", "head", true);
        await EnrollAsync(box, "root", "other", true);
        await EnrollAsync(box, "root", "replacement");
        await EnrollAsync(box, "head", "worker");
        await EnrollAsync(box, "head", "peer");

        // 2. 一次接续只能由获准线程消费，旧联系、旧投递依据均不沿用。
        await Result(box, "head", "task", "create", "T", "--title", "准备稿件", "--to", "worker");
        await Result(box, "head", "link", "grant", "before", "--from", "worker", "--to", "peer", "--task", "T", "--scope", "对稿");
        var privateId = (await Result(box, "head", "send", "--to", "worker", "--message", "个人证据")).GetProperty("id").GetString()!;
        await Result(box, "head", "org", "appoint", "worker", "--name", "闻宁",
            "--check", await ImpactAsync(box, "head", "worker"), "--note", "姓名更正");
        var renamed = await Result(box, "worker", "whoami");
        Expect(renamed.GetProperty("id").GetString() == "worker" && renamed.GetProperty("name").GetString() == "闻宁" &&
            (await Result(box, "worker", "link", "show", "before")).GetProperty("state").GetString() == "active",
            "仅改显示姓名保留原代号、会话和现有直联");
        await Fails(box, "other", "not_direct_manager", "其他主管不能核准线程", "org", "authorize", "worker", "--session", "next");
        await Result(box, "head", "org", "authorize", "worker", "--session", "next");
        await Fails(box, "wrong", "session_not_authorized", "未经核实的新线程不能占用接续",
            "rebind", "--agent", "worker", "--previous", "worker", "--workspace", SPACE);
        await Result(box, "next", "rebind", "--agent", "worker", "--previous", "worker", "--workspace", SPACE);
        await Fails(box, "worker", "not_bound", "新线程生效后旧线程停写", "whoami", "--workspace", SPACE);
        var continued = await Result(box, "next", "next");
        Expect(continued.GetProperty("tasks").GetArrayLength() == 1 && continued.GetProperty("unread").GetArrayLength() == 1,
            "同一成员换线程保留任务与邮箱");
        Expect((await Result(box, "peer", "link", "show", "before")).GetProperty("state").GetString() == "revoked",
            "同人换线程需重新核实直联");
        await Result(box, "next", "leave");
        await Result(box, "head", "org", "authorize", "worker", "--session", "resumed");
        await Result(box, "resumed", "rebind", "--agent", "worker", "--previous", "none", "--workspace", SPACE);
        Expect((await Result(box, "resumed", "show", privateId)).GetProperty("message").GetProperty("sender").GetString() == "head",
            "离开后经核准的同人接续仍可查看原信");
        await CheckSuccessionAsync(box);
        await CheckReorganizationAsync(box);
    }

    #endregion

    #region 主管接任

    /// <summary>从旧清单到原件核实，再执行包含下级、邀请、私信、任务和待决工作的交接。</summary>
    /// <param name="box">已完成换线程测试的团队。</param>
    private static async Task CheckSuccessionAsync(CliSandbox box)
    {
        // 1. 清单生成后出现真正的新交稿，旧清单必须失效。
        await Result(box, "resumed", "task", "accept", "T", "--version", "1");
        await Result(box, "resumed", "request", "create", "open", "--title", "需要决定");
        await Result(box, "head", "org", "invite", "late", "--session", "late");
        await Result(box, "head", "link", "grant", "G", "--from", "worker", "--to", "peer", "--task", "T", "--scope", "补证");
        var secret = (await Result(box, "root", "send", "--to", "head", "--message", "原主管私信")).GetProperty("id").GetString()!;
        var stale = await ImpactAsync(box, "root", "head");
        await Result(box, "resumed", "task", "submit", "T", "--version", "2", "--note", "定稿路径");
        await Fails(box, "root", "stale_impact", "核对后出现新稿不能按旧清单撤换负责人",
            "org", "replace", "head", "--to", "replacement", "--note", "接替", "--check", stale);
        var impact = await Result(box, "root", "org", "impact", "head");
        Expect(impact.GetProperty("reports").GetArrayLength() == 2 && impact.GetProperty("invitations").GetArrayLength() == 1 &&
            impact.GetProperty("tasks").GetArrayLength() == 1 && impact.GetProperty("requests").GetArrayLength() == 1 &&
            impact.GetProperty("grants").GetArrayLength() == 1, "接替清单同时列明下级、未接手邀请、待验稿、待决和直联");
        var waiting = impact.GetProperty("waiting");
        Expect(waiting.GetArrayLength() == 2 && waiting.EnumerateArray().All(row => row.GetProperty("agent").GetString() == "worker") &&
            waiting.EnumerateArray().Any(row => row.GetProperty("kind").GetString() == "request" && row.GetProperty("reference").GetString() == "open") &&
            waiting.EnumerateArray().Any(row => row.GetProperty("kind").GetString() == "review" && row.GetProperty("reference").GetString() == "T") &&
            !impact.GetRawText().Contains("原主管私信", StringComparison.Ordinal), "同一人的待答复和待验稿分别列出，清单不含私信");
        var check = impact.GetProperty("check").GetString()!;

        // 2. 故意选择原稿作者为新主管，确认半途遇到自验冲突时前面的人员更新全部回滚。
        await Fails(box, "root", "review_conflict", "接替造成作者自验时回滚整个交接",
            "org", "replace", "head", "--to", "worker", "--note", "不能自验", "--check", check);
        Expect(await ImpactAsync(box, "root", "head") == check, "失败交接没有改变任职、任务、请求和授权");
        await Result(box, "root", "org", "replace", "head", "--to", "replacement", "--note", "核实停写和接手", "--check", check);
        await Fails(box, "head", "not_bound", "原主管会话失效", "members", "--workspace", SPACE);
        await Fails(box, "head", "not_active", "原主管不能以同一代号重新占岗", "rebind", "--previous", "none", "--agent", "head", "--workspace", SPACE);
        await Fails(box, "replacement", "missing_message", "接替不继承原主管的私信", "show", secret);
        var todo = await Result(box, "replacement", "next");
        Expect(todo.GetProperty("reviews").GetArrayLength() == 1 && todo.GetProperty("decisions").GetProperty("requests").GetArrayLength() == 1,
            "新主管可在一次查询中收到待验稿和未裁定请求");
        var review = await Result(box, "replacement", "task", "show", "T");
        var task = review.GetProperty("task");
        var change = review.GetProperty("transfers")[0];
        Expect(change.GetProperty("previousReviewer").GetString() == "head" &&
            change.GetProperty("reviewer").GetString() == "replacement" && change.GetProperty("version").GetInt64() == 4 &&
            change.GetProperty("reason").GetString() == "核实停写和接手", "任务版本可追溯验收前后任及组织切换原因");
        Expect(task.GetProperty("creator").GetString() == "head" && task.GetProperty("note").GetString() == "定稿路径" &&
            task.GetProperty("reviewer").GetString() == "replacement" && task.GetProperty("state").GetString() == "submitted",
            "保留原派工人和提交原件，验收人按同一切换点变化");
        await Fails(box, "replacement", "stale_task", "接班人不能使用旧验收版本", "task", "approve", "T", "--version", "3");
        await Result(box, "replacement", "task", "approve", "T", "--version", "4");
        await Result(box, "replacement", "request", "resolve", "open", "--version", "2", "--note", "已有证据");
        await Result(box, "late", "join", "--workspace", SPACE, "--agent", "late");
        var org = (await Result(box, "root", "org", "show")).GetProperty("positions");
        Expect(org.EnumerateArray().Count(p => p.GetProperty("manager").GetString() == "replacement") == 3,
            "邀请中的新人与在岗成员归属同一位新主管");
        Expect((await Result(box, "replacement", "link", "show", "G")).GetProperty("state").GetString() == "revoked",
            "原主管批准的直联未转给接替者");
    }

    #endregion

    #region 调组与退出

    /// <summary>验证管理环、调组后原派工人、撤岗、人员接替及顶层负责人交接。</summary>
    /// <param name="box">已有替任主管的团队。</param>
    private static async Task CheckReorganizationAsync(CliSandbox box)
    {
        // 1. 晋升后可建立子组，调整不能形成管理环。
        await Result(box, "replacement", "org", "appoint", "peer", "--manager", "--team", "新组", "--role", "组长",
            "--check", await ImpactAsync(box, "replacement", "peer"), "--note", "晋升");
        await EnrollAsync(box, "peer", "child");
        await Fails(box, "root", "organization_cycle", "不能把上级挂到自己的下级",
            "org", "move", "replacement", "--to", "peer", "--note", "循环", "--check", await ImpactAsync(box, "root", "replacement"));
        await Fails(box, "replacement", "outstanding_management", "尚有下级不能静默撤销带队资格",
            "org", "appoint", "peer", "--member", "--check", await ImpactAsync(box, "replacement", "peer"), "--note", "撤岗");
        await Result(box, "replacement", "org", "retire", "peer", "--check", await ImpactAsync(box, "replacement", "peer"), "--note", "并组");
        await Result(box, "replacement", "task", "create", "sub", "--to", "child", "--title", "并组后派工");
        Expect((await Result(box, "child", "next")).GetProperty("tasks").GetArrayLength() == 1, "撤岗后原直属上级接管下级团队");

        // 2. 原创建者不永久掌握调度权。新主管可改验收人及接手人。
        await Result(box, "replacement", "task", "create", "new", "--to", "worker", "--title", "调组中的稿件");
        await Result(box, "root", "org", "move", "worker", "--to", "other", "--note", "跨组接手",
            "--check", await ImpactAsync(box, "root", "worker"));
        await Fails(box, "replacement", "not_direct_manager", "旧创建人不能继续改派调组成员的任务",
            "task", "handoff", "new", "--version", "2", "--to", "late", "--note", "旧主管试改");
        await EnrollAsync(box, "other", "editor");
        await EnrollAsync(box, "other", "reviewer");
        await Result(box, "other", "task", "reviewer", "new", "--to", "reviewer", "--version", "2", "--note", "独立复核");
        await Result(box, "other", "task", "handoff", "new", "--to", "editor", "--note", "改派", "--version", "3");
        await Result(box, "editor", "task", "accept", "new", "--version", "4");
        var impact = await ImpactAsync(box, "other", "editor");
        await Fails(box, "other", "successor_required", "不能让在制工作没有接手人",
            "org", "retire", "editor", "--check", impact, "--note", "尚未转交");
        await Result(box, "other", "org", "replace", "editor", "--to", "worker", "--note", "原稿停写", "--check", impact);
        var assigned = (await Result(box, "resumed", "task", "show", "new")).GetProperty("task");
        Expect(assigned.GetProperty("owner").GetString() == "worker" && assigned.GetProperty("state").GetString() == "ready" &&
            assigned.GetProperty("reviewer").GetString() == "reviewer", "接替在制工作回到待接手，独立验收人保留");

        // 3. 顶层交接后，原根无绑定且唯一的新根能核对整个团队。
        await Result(box, "root", "org", "replace", "root", "--to", "other", "--note", "根主管接替",
            "--check", await ImpactAsync(box, "root", "root"));
        var roster = (await Result(box, "other", "org", "show")).GetProperty("positions");
        Expect(roster.EnumerateArray().Count(p => !p.GetProperty("isRetired").GetBoolean() &&
            p.GetProperty("manager").ValueKind == JsonValueKind.Null) == 1, "整个组织始终只有一个有效根");
        var history = (await Result(box, "other", "org", "history")).EnumerateArray().ToArray();
        Expect(history.Select((s, index) => s.GetProperty("version").GetInt64() == index + 1).All(ok => ok),
            "组织历史连续，失败操作未留下伪记录");
    }

    #endregion
}
