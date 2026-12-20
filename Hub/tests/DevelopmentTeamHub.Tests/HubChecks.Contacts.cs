namespace DevelopmentTeamHub.Tests;

/// <summary>验证限定直联、越级检查、消息私有性及关联任务完成时的有效范围。</summary>
internal static partial class HubChecks
{
    #region 消息与直联

    /// <summary>从未授权的成员开始，核实单方申请、会签、限定发送、撤销和到期。</summary>
    /// <param name="box">已经生成正式任务 animation 和 program 的隔离空间。</param>
    private static async Task CheckContactsAsync(CliSandbox box)
    {
        // 1. 有一个不合法的抄送也不能投递部分正文。上级检查只可沿原信回答。
        await Fails(box, "dev", "contact_required", "同一主管下的员工也不能随意直联",
            "send", "--to", "qa", "--message", "越权");
        await Fails(box, "dev", "contact_required", "越权抄送导致整个发送回滚",
            "send", "--to", "tech", "--cc", "artist", "--message", "不能部分投递");
        Expect((await Result(box, "tech", "inbox")).GetArrayLength() == 0, "合法主送人未收到失败批次");
        await Fails(box, "lead", "contact_required", "上级明确标记越级检查", "send", "--to", "dev", "--message", "检查");
        await Fails(box, "visual", "not_superior", "平级部门不可借检查绕过通信授权",
            "send", "--to", "dev", "--inspect", "--message", "进度");
        var inspection = await Result(box, "lead", "send", "--to", "dev", "--inspect", "--message", "上次记录在哪");
        var answer = await Result(box, "dev", "reply", inspection.GetProperty("id").GetString()!, "--message", "已有记录第 3 项");
        var context = await Result(box, "lead", "show", answer.GetProperty("id").GetString()!);
        Expect(context.GetProperty("inspector").GetString() == "lead", "回答保留检查发起人和原始链路");
        await Fails(box, "dev", "contact_required", "一次检查不会建立长期越级联系", "send", "--to", "lead", "--message", "额外请求");

        // 2. 两组独立带队，受邀方能看到待决事项但不能提前使用。
        string[] contact = ["send", "--to", "artist", "--grant", "G", "--task", "animation", "--message", "只核对尺寸"];
        var grant = await Result(box, "tech", "link", "grant", "G", "--from", "dev", "--to", "artist",
            "--scope", "尺寸核对", "--task", "animation");
        Expect(grant.GetProperty("state").GetString() == "pending" && grant.GetProperty("approver").GetString() == "visual",
            "跨组直联等待另一直属主管会签");
        var view = await Result(box, "visual", "overview");
        Expect(view.GetProperty("decisions").GetProperty("approvals").GetArrayLength() == 1 &&
            view.GetProperty("members").GetInt32() == 2, "主管可见本组两人和本人待会签授权");
        var impact = (await Result(box, "lead", "org", "impact", "visual")).GetProperty("waiting");
        Expect(impact.EnumerateArray().Any(row => row.GetProperty("agent").GetString() == "tech" &&
            row.GetProperty("kind").GetString() == "approval" && row.GetProperty("reference").GetString() == "G"),
            "会签前能确认正在等待答复的另一主管");
        await Fails(box, "dev", "grant_inactive", "单方申请不能直接使用", contact);
        await Fails(box, "tech", "not_grant_manager", "申请主管不可自行代签", "link", "approve", "G", "--version", "1");
        await Result(box, "visual", "link", "approve", "G", "--version", "1");
        await Fails(box, "dev", "contact_scope", "限定授权不能移到其他任务上",
            "send", "--to", "artist", "--grant", "G", "--task", "program", "--message", "错误任务");
        await Fails(box, "qa", "contact_scope", "同组其他人不能沿用授权", contact);
        await Fails(box, "dev", "contact_scope", "直联不能带入额外的抄送人", [.. contact, "--cc", "tech"]);
        var letter = await Result(box, "dev", contact);
        var id = letter.GetProperty("id").GetString()!;
        var received = await Result(box, "artist", "show", id);
        Expect(received.GetProperty("grant").GetProperty("scope").GetString() == "尺寸核对", "接收人能从原信查到授权范围");
        await Fails(box, "lead", "missing_message", "上级检查不开放员工私信正文", "show", id);
        await Result(box, "artist", "reply", id, "--message", "已核对");
        await Fails(box, "dev", "not_direct_manager", "获得直联仍不能派工",
            "task", "create", "lateral", "--to", "artist", "--title", "新工作");
        await Fails(box, "tech", "stale_grant", "不能用旧版本撤销已会签授权", "link", "revoke", "G", "--version", "1", "--note", "旧版本");
        await Result(box, "visual", "link", "revoke", "G", "--version", "2", "--note", "范围调整");
        await Fails(box, "artist", "grant_inactive", "撤销后沿旧信回复也被拒绝", "reply", id, "--message", "尝试继续");
        Expect(!(await Result(box, "dev", "pending")).EnumerateArray().Any(s => s.GetProperty("agent").GetString() == "artist"),
            "撤销后不建议使用旧授权继续催办");

        // 3. 无后台计时器时，过期授权也不能延续或催办。使用实际时间点，避免假设机器运行速度。
        await Fails(box, "lead", "invalid_deadline", "不接受缺少时区的时间",
            "link", "grant", "bad", "--from", "dev", "--to", "qa", "--task", "program", "--scope", "交接",
            "--until", "2035-06-01T12:00:00");
        var end = DateTimeOffset.UtcNow.AddSeconds(3);
        await Result(box, "lead", "link", "grant", "timed", "--from", "dev", "--to", "qa", "--task", "program",
            "--scope", "预审", "--until", end.ToString("O"));
        var timed = await Result(box, "dev", "send", "--to", "qa", "--grant", "timed", "--task", "program", "--message", "预审");
        var remaining = end - DateTimeOffset.UtcNow;
        if (remaining > TimeSpan.Zero) await Task.Delay(remaining + TimeSpan.FromMilliseconds(50));
        await Fails(box, "qa", "grant_inactive", "到期后不能沿原信回复",
            "reply", timed.GetProperty("id").GetString()!, "--message", "已到期");
        Expect((await Result(box, "lead", "link", "show", "timed")).GetProperty("state").GetString() == "expired" &&
            !(await Result(box, "dev", "pending")).EnumerateArray().Any(s => s.GetProperty("agent").GetString() == "qa"),
            "到期后展示实际状态并停止直联提醒");
    }

    #endregion

    #region 依赖与交验

    /// <summary>复现两项依赖、返工和放行，验证管理汇总与收件提醒的分工。</summary>
    /// <param name="box">两组仍有待办的隔离空间。</param>
    private static async Task CheckDeliveryAsync(CliSandbox box)
    {
        // 1. 主管统筹直联，先验收美术稿，打包仍受另一项输入约束。
        await Result(box, "lead", "link", "grant", "common", "--from", "dev", "--to", "artist",
            "--task", "animation", "--scope", "交验和证据");
        await Result(box, "dev", "send", "--to", "artist", "--grant", "common", "--task", "animation", "--message", "交验");
        var beforeDependency = await ImpactAsync(box, "visual", "artist");
        await Result(box, "tech", "task", "create", "pack", "--to", "dev", "--title", "打包",
            "--depends", "animation", "--depends", "program");
        var dependents = (await Result(box, "visual", "org", "impact", "artist")).GetProperty("waiting");
        Expect(dependents.EnumerateArray().Any(row => row.GetProperty("kind").GetString() == "delivery" &&
            row.GetProperty("reference").GetString() == "R" && row.GetProperty("agent").GetString() == "dev") &&
            dependents.EnumerateArray().Any(row => row.GetProperty("kind").GetString() == "dependency" &&
            row.GetProperty("reference").GetString() == "pack" && row.GetProperty("dependsOn").GetString() == "animation"),
            "制作岗交接可追溯跨组请求人及每项等待输入的下游工作");
        await Fails(box, "visual", "stale_impact", "仅新增跨组下游依赖也需重新核对清单",
            "org", "appoint", "artist", "--name", "测试名", "--check", beforeDependency, "--note", "旧清单");
        await Result(box, "artist", "task", "accept", "animation", "--version", "1");
        await Result(box, "artist", "task", "submit", "animation", "--version", "2", "--note", "反馈图已冻结");
        await Result(box, "visual", "task", "approve", "animation", "--version", "3");
        var answered = await Result(box, "dev", "request", "show", "R");
        Expect(answered.GetProperty("request").GetProperty("state").GetString() == "fulfilled", "交付通过后原请求追踪到完成");
        Expect((await Result(box, "dev", "link", "show", "common")).GetProperty("state").GetString() == "closed", "任务完成自动关闭授权");
        var waiting = (await Result(box, "lead", "overview")).GetProperty("waiting")[0].GetProperty("missing");
        Expect(waiting.GetArrayLength() == 1 && waiting[0].GetString() == "program", "管理层仅看到尚未满足的依赖");

        // 2. 返工仍由原岗位执行。交验双方没有自由通信权时，系统待办保留，提醒交直属负责人。
        await Result(box, "dev", "task", "submit", "program", "--version", "2", "--note", "稿一");
        var alerts = (await Result(box, "tech", "pending")).EnumerateArray().Single(s => s.GetProperty("agent").GetString() == "qa");
        var changes = (await Result(box, "tech", "wait", "--seconds", "0")).GetProperty("changes");
        Expect(changes.EnumerateArray().Any(c => c.GetProperty("kind").GetString() == "relay.pending" &&
            c.GetProperty("reference").GetString() == "qa"), "等待中的主管能看见待转达的成员编号");
        Expect(!(await Result(box, "dev", "pending")).EnumerateArray().Any(s => s.GetProperty("agent").GetString() == "qa"),
            "未开放直联的验收提醒由主管转达");
        var through = alerts.GetProperty("through").ToString();
        await Fails(box, "tech", "stale_session", "错误会话不能消除待转达事项",
            "notified", "--to", "qa", "--session", "wrong", "--through", through);
        await Result(box, "tech", "notified", "--to", "qa", "--session", "qa", "--through", through);
        var reviews = (await Result(box, "qa", "overview")).GetProperty("reviews");
        Expect(reviews.GetArrayLength() == 1 && reviews[0].GetProperty("id").GetString() == "program", "转达提示不改变实际验收人或验收状态");
        await Result(box, "qa", "task", "return", "program", "--version", "3", "--note", "修原遗漏");
        await Result(box, "dev", "task", "accept", "program", "--version", "4");
        await Result(box, "dev", "task", "submit", "program", "--version", "5", "--note", "稿二");
        await Result(box, "qa", "task", "approve", "program", "--version", "6");
        Expect((await Result(box, "dev", "next", "--brief")).GetProperty("tasks").EnumerateArray()
            .Any(t => t.GetProperty("id").GetString() == "pack"), "两项输入均通过后打包人可直接接手");

        // 3. 管理层看到本人的主送和抄送计数，不接收私信原文。
        await Result(box, "tech", "send", "--to", "visual", "--cc", "lead", "--message", "仅知会项目");
        await Result(box, "visual", "send", "--to", "lead", "--message", "主管协调");
        await Result(box, "lead", "subscribe", "A");
        await Result(box, "artist", "publish", "A", "--revision", "R1", "--path", "样例路径");
        var summary = await Result(box, "lead", "overview");
        Expect(summary.GetProperty("unconfirmedPublications").GetInt32() == 1 &&
            !summary.GetRawText().Contains("样例路径", StringComparison.Ordinal), "管理摘要只计本人收到的未确认成果通知，不显示文件详情");
        var cursor = (await Result(box, "lead", "sync")).GetProperty("through").ToString();
        await Result(box, "lead", "sync", "--confirm", cursor);
        var confirmed = await Result(box, "lead", "overview");
        Expect(confirmed.GetProperty("unconfirmedPublications").GetInt32() == 0 &&
            confirmed.GetProperty("unread").GetRawText() == summary.GetProperty("unread").GetRawText(),
            "确认进度只收起订阅变化，不清空主送或抄送");
        Expect(summary.GetProperty("unread").GetProperty("copies").GetInt32() == 1 &&
            summary.GetProperty("unread").GetProperty("direct").GetInt32() == 2 &&
            !summary.GetRawText().Contains("主管协调", StringComparison.Ordinal), "主送和抄送分列，概要不携带正文");
    }

    #endregion
}
