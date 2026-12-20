using System.Text.Json;

namespace DevelopmentTeamHub.Tests;

/// <summary>覆盖实际派工、交接、多项依赖、成果订阅和旧版本验收。</summary>
internal static partial class HubChecks
{
    /// <summary>以编辑部工作为样例测试工作流，避免依赖游戏岗位或固定组织结构。</summary>
    /// <param name="box">隔离环境。</param>
    private static async Task CheckWork(CliSandbox box)
    {
        // 1. 先订阅，再登记版本。重复发布不允许覆盖，重新执行相同请求可以安全重放。
        await Result(box, "gamma", "subscribe", "chapter");
        await Result(box, "gamma", "subscribe", "chapter");
        Expect((await Result(box, "gamma", "subscriptions")).GetArrayLength() == 1, "订阅幂等");
        string[] publish = ["publish", "chapter", "--revision", "稿一", "--path", "稿件/第三章.md", "--key", "publish-1"];
        await box.Invoke("beta", publish);
        Expect((await box.Invoke("beta", publish)).GetProperty("replayed").GetBoolean(), "成果登记重放");
        await Fails(box, "beta", "revision_exists", "相同版本不能悄悄覆盖", "publish", "chapter", "--revision", "稿一", "--path", "另一个文件");
        var changes = await Result(box, "gamma", "sync");
        Expect(changes.GetProperty("changes").EnumerateArray().Count(c => c.GetProperty("kind").GetString() == "artifact.published") == 1, "同一成果只通知一次");
        await Result(box, "gamma", "unsubscribe", "chapter");

        // 2. 依赖两份输入，先交接再陆续完成。中途不能越过验收。
        await Result(box, "alpha", "task", "create", "A", "--title", "写作", "--to", "writer", "--reviewer", "proof");
        await Result(box, "alpha", "task", "create", "B", "--title", "插图", "--to", "writer");
        var blocked = await Result(box, "alpha", "task", "create", "C", "--title", "出版", "--to", "writer", "--depends", "A", "--depends", "B");
        Expect(blocked.GetProperty("state").GetString() == "blocked", "多份输入尚未核齐");
        await Fails(box, "beta", "wrong_state", "阻塞工作不能误领", "task", "accept", "C", "--version", "1");
        await Fails(box, "delta", "wrong_actor", "无关成员不能覆盖归属", "task", "handoff", "C", "--to", "observer", "--version", "1", "--note", "改派");
        await Result(box, "beta", "task", "handoff", "C", "--version", "1", "--to", "observer", "--note", "等文稿插图齐备");
        Expect((await Result(box, "delta", "next")).GetProperty("tasks").GetArrayLength() == 0, "换人未解除依赖");
        await Fails(box, "alpha", "missing_task", "前置不存在时不写入半成品", "task", "create", "bad", "--title", "无效依赖", "--to", "writer", "--depends", "A", "--depends", "missing");
        Expect((await Result(box, "alpha", "tasks")).GetArrayLength() == 3, "前置缺失完整回滚");

        // 3. 在退回后重交，以过期的验收动作确认不会签入旧稿。
        string[] accept = ["task", "accept", "A", "--version", "1", "--key", "accept-A"];
        await box.Invoke("beta", accept);
        Expect((await box.Invoke("beta", accept)).GetProperty("replayed").GetBoolean(), "领取重试不会重复推进版本");
        await Fails(box, "beta", "missing_artifact", "未登记的版本无法交验", "task", "submit", "A", "--version", "2", "--artifact", "chapter", "--revision", "稿二");
        await Result(box, "beta", "task", "submit", "A", "--version", "2", "--artifact", "chapter", "--revision", "稿一");
        var firstReview = (await Result(box, "gamma", "next")).GetProperty("reviews")[0].GetProperty("artifact");
        Expect(firstReview.GetProperty("digest").ValueKind == JsonValueKind.Null, "待验列表直接呈现缺失指纹");
        await Fails(box, "beta", "wrong_actor", "执行人不能替指定审校人验收", "task", "approve", "A", "--version", "3");
        await Result(box, "gamma", "task", "return", "A", "--version", "3", "--note", "缺少尾注");
        await Result(box, "beta", "task", "accept", "A", "--version", "4");
        await Result(box, "beta", "publish", "chapter", "--revision", "稿二", "--path", "稿件/第三章-修订.md", "--digest", "示例指纹");
        await Result(box, "beta", "task", "submit", "A", "--version", "5", "--artifact", "chapter", "--revision", "稿二");
        await Fails(box, "gamma", "stale_task", "旧验收操作不能通过新稿", "task", "approve", "A", "--version", "3");
        await Result(box, "beta", "publish", "chapter", "--revision", "其他分支", "--path", "另一路径");
        var secondReview = (await Result(box, "gamma", "next")).GetProperty("reviews")[0].GetProperty("artifact");
        Expect(secondReview.GetProperty("digest").GetString() == "示例指纹" &&
            secondReview.GetProperty("revision").GetString() == "稿二", "新增登记不会替换当前待验稿");
        var accepted = await Result(box, "gamma", "task", "approve", "A", "--version", "6");
        Expect(accepted.GetProperty("revision").GetString() == "稿二" && (await Result(box, "alpha", "task", "show", "A")).GetProperty("steps").GetArrayLength() == 7, "退回、复验与历史版本完整");
        Expect((await Result(box, "gamma", "artifact", "chapter", "--revision", "稿一")).GetProperty("location").GetString() == "稿件/第三章.md", "显式引用仍指向旧稿");
        Expect((await Result(box, "gamma", "sync")).GetProperty("changes").EnumerateArray().Count(c => c.GetProperty("kind").GetString() == "artifact.published") == 1, "取消订阅生效");
        Expect((await Result(box, "alpha", "task", "show", "C")).GetProperty("task").GetProperty("state").GetString() == "blocked", "一项通过不提前放行");

        // 4. 最后一项通过时更新同一事务中的接班人待办。
        await Result(box, "beta", "task", "accept", "B", "--version", "1");
        await Result(box, "beta", "task", "submit", "B", "--version", "2", "--note", "已完成");
        await Result(box, "alpha", "task", "approve", "B", "--version", "3");
        var released = (await Result(box, "delta", "next")).GetProperty("tasks");
        Expect(released.GetArrayLength() == 1 && released[0].GetProperty("version").GetInt32() == 3 && released[0].GetProperty("owner").GetString() == "observer", "只解锁当前承接人的工作");
        await Fails(box, "beta", "wrong_actor", "原承接人不能重新领取", "task", "accept", "C", "--version", "3");
        Expect((await Result(box, "alpha", "task", "show", "C")).GetProperty("steps")[1].GetProperty("note").GetString() == "等文稿插图齐备", "交接说明可回溯");
    }
}
