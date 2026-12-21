using System.Text.Json;

namespace DevelopmentTeamHub.Tests;

/// <summary>在真实子进程中验证多级组织、请求转交与任务权限，测试身份不接触宿主团队。</summary>
internal static partial class HubChecks
{
    #region 组织测试入口

    /// <summary>邀请和接手分别由两个进程完成，身份名称不参与权限判断。</summary>
    /// <param name="box">隔离工作空间。</param>
    /// <param name="manager">邀请人会话。</param>
    /// <param name="member">被邀请的代号及模拟线程。</param>
    /// <param name="leads">是否带队。</param>
    private static async Task EnrollAsync(CliSandbox box, string manager, string member, bool leads = false)
    {
        // 1. 模拟负责人核对目标线程，成员自行接手。
        string[] invite = ["org", "invite", member, "--session", member];
        await box.Invoke(manager, leads ? [.. invite, "--manager"] : invite);
        await Result(box, member, "join", "--agent", member, "--workspace", SPACE,
            "--team", manager, "--role", "项目负责人");
    }

    /// <summary>使用同一份可追溯清单发起组织操作。</summary>
    /// <param name="box">隔离工作空间。</param>
    /// <param name="manager">准备查看的主管。</param>
    /// <param name="member">交接目标。</param>
    /// <returns>从实际响应中取得的交接指纹。</returns>
    private static async Task<string> ImpactAsync(CliSandbox box, string manager, string member) =>
        (await Result(box, manager, "org", "impact", member)).GetProperty("check").GetString()!;

    /// <summary>使用同一模拟项目完成组织、请求和实际派工检查。</summary>
    /// <param name="entry">本次真实入口。</param>
    private static async Task CheckManagedAsync(string entry)
    {
        // 1. 管理空间的初始化不能被第二次 init、自报岗位、伪造的接续申请绕过。
        using var box = new CliSandbox(entry);
        await Result(box, "lead", "init", "--workspace", SPACE, "--agent", "lead", "--managed");
        await Fails(box, "stranger", "mode_mismatch", "普通初始化不能重置管理空间", "init", "--workspace", SPACE, "--agent", "intruder");
        await Fails(box, "stranger", "invitation_required", "第二次管理初始化不能创建另一名根主管",
            "init", "--workspace", SPACE, "--agent", "intruder", "--managed");
        await Fails(box, "stranger", "session_not_authorized", "知道上级旧会话仍不能接管",
            "rebind", "--workspace", SPACE, "--agent", "lead", "--previous", "lead");
        await EnrollAsync(box, "lead", "tech", true);
        await EnrollAsync(box, "lead", "visual", true);
        await EnrollAsync(box, "tech", "dev");
        await EnrollAsync(box, "tech", "qa");
        await EnrollAsync(box, "visual", "artist");
        await Fails(box, "dev", "not_manager", "岗位自称负责人没有带队权", "org", "invite", "fake", "--session", "fake");
        await Fails(box, "visual", "not_superior", "不能取得平级主管的交接清单", "org", "impact", "tech");
        await Fails(box, "lead", "not_direct_manager", "上级不能越过主管派工", "task", "create", "jump", "--title", "越级", "--to", "dev");
        await Fails(box, "tech", "not_direct_manager", "不能借验收人字段跨组派工", "task", "create", "side",
            "--title", "验收", "--to", "dev", "--reviewer", "artist");
        await Fails(box, "dev", "not_direct_manager", "普通员工禁止给同事建单", "task", "create", "peer", "--title", "直接建单", "--to", "qa");

        // 2. 创建真实的待验任务。按原派工可以正常领取和提交，不能自行改派。
        await Result(box, "tech", "task", "create", "program", "--title", "整合", "--to", "dev", "--reviewer", "qa");
        await Result(box, "dev", "task", "accept", "program", "--version", "1");
        await Fails(box, "dev", "not_direct_manager", "当前承接人不可自行把工作交给别人",
            "task", "handoff", "program", "--version", "2", "--to", "qa", "--note", "转派");
        await Fails(box, "tech", "not_direct_manager", "主管不可跨组改派",
            "task", "handoff", "program", "--version", "2", "--to", "artist", "--note", "跨组");
        await Fails(box, "tech", "review_conflict", "不能把独立验收任务直接改派给同一位验收人",
            "task", "handoff", "program", "--version", "2", "--to", "qa", "--note", "自验");
        var count = (await Result(box, "lead", "tasks")).GetArrayLength();
        Expect(count == 1, "失败派工没有留下任务");
        await CheckRequestsAsync(box);
        await CheckContactsAsync(box);
        await CheckDeliveryAsync(box);
        await CheckTransferAsync(entry);
        await CheckEffortAsync(entry);
    }

    #endregion

    #region 请求和决定

    /// <summary>核实转交、一次正式建单、跨组拒绝、正常结案和接续式简报。</summary>
    /// <param name="box">已有两部门及直属成员的隔离工作空间。</param>
    private static async Task CheckRequestsAsync(CliSandbox box)
    {
        // 1. 一份原件逐级转交，跨组只变更处理人。
        await Fails(box, "dev", "not_direct_manager", "执行成员不可绕过主管直接向其他部门提交请求",
            "request", "create", "skip", "--title", "绕过", "--to", "visual");
        var before = (await Result(box, "tech", "next", "--brief")).GetProperty("updates").GetProperty("through").ToString();
        var opened = await Result(box, "dev", "request", "create", "R", "--title", "缺反馈图", "--note", "原件位置");
        Expect(opened.GetProperty("decider").GetString() == "tech", "自动交给直属负责人");
        var waiting = await Result(box, "tech", "next", "--after", before);
        Expect(waiting.GetProperty("decisions").GetProperty("manager").GetString() == "lead" &&
            waiting.GetProperty("decisions").GetProperty("isManager").GetBoolean(), "待办同时标明本人的带队资格与直属上级");
        Expect(waiting.GetProperty("decisions").GetProperty("requests").GetArrayLength() == 1 &&
            !waiting.GetRawText().Contains("原件位置", StringComparison.Ordinal), "增量待决定不复制长证据");
        await Fails(box, "lead", "wrong_decider", "越级检查不能代替原主管裁定", "request", "decline", "R", "--version", "1", "--note", "越级");
        await Result(box, "tech", "request", "forward", "R", "--to", "visual", "--version", "1", "--note", "核对");
        var prior = await Result(box, "tech", "next", "--after", before);
        Expect(prior.GetProperty("decisions").GetProperty("requests").GetArrayLength() == 0, "回看历史页不会重复发出已转交的待办");
        await Fails(box, "tech", "stale_request", "旧决策人不能重复处理", "request", "resolve", "R", "--version", "1", "--note", "迟到");
        await Fails(box, "visual", "not_direct_manager", "收到请求不产生跨组调度权", "request", "assign", "R",
            "--task", "animation", "--to", "dev", "--note", "越权", "--version", "2");
        await Fails(box, "visual", "missing_task", "转单时缺少依赖整笔回滚", "request", "assign", "R",
            "--task", "animation", "--to", "artist", "--depends", "missing", "--note", "依赖", "--version", "2");

        // 2. 多进程重复提交，任务、请求和历史只推进一次。
        string[] assign = ["request", "assign", "R", "--task", "animation", "--to", "artist", "--version", "2",
            "--note", "安排制作", "--title", "反馈图", "--key", "request-R"];
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => box.Invoke("visual", assign)));
        Expect(results.Count(r => !r.GetProperty("replayed").GetBoolean()) == 1, "并发转单成功一次，其他调用返回原处理凭据");
        var evidence = await Result(box, "dev", "request", "show", "R");
        Expect(evidence.GetProperty("steps").GetArrayLength() == 3 && evidence.GetProperty("request").GetProperty("evidence").GetString() == "原件位置",
            "请求保留原件、原始报告人和三步决定");
        Expect((await Result(box, "artist", "task", "show", "animation")).GetProperty("request").GetString() == "R", "正式任务可反查请求");
        await Fails(box, "visual", "request_closed", "已转单的请求不能转出第二份任务", "request", "assign", "R",
            "--version", "3", "--task", "again", "--to", "artist", "--note", "重复");
        await Result(box, "dev", "request", "create", "answered", "--title", "资料在哪");
        await Result(box, "tech", "request", "resolve", "answered", "--version", "1", "--note", "已有记录");
        await Result(box, "dev", "request", "create", "rejected", "--title", "新增范围");
        await Result(box, "tech", "request", "decline", "rejected", "--version", "1", "--note", "超出范围");
        Expect((await Result(box, "lead", "tasks")).GetArrayLength() == 2, "答复、拒绝都不会创建任务");
    }

    #endregion
}
