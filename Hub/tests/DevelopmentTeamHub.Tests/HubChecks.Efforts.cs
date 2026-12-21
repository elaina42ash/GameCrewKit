using System.Text.Json;

namespace DevelopmentTeamHub.Tests;

/// <summary>使用独立数据根、模拟线程身份和真实命令行验证推理权限，不连接真实宿主。</summary>
internal static partial class HubChecks
{
    #region 全局上限和树形授权

    /// <summary>核对制作人、指派的顶层、带队者和执行者各自的边界。</summary>
    /// <param name="entry">候选 CLI 文件。</param>
    /// <returns>所有隔离检查完成的任务。</returns>
    private static async Task CheckEffortAsync(string entry)
    {
        // 1. 管理空间以任职而非显示岗位决定权限，现有用户首次查询不获得隐式授权。
        using var box = new CliSandbox(entry);
        await Result(box, "root", "init", "--workspace", SPACE, "--agent", "root", "--managed");
        await EnrollAsync(box, "root", "tech", true);
        await EnrollAsync(box, "root", "art", true);
        await EnrollAsync(box, "tech", "dev");
        await EnrollAsync(box, "tech", "peer");
        var initial = await Result(box, "root", "effort", "show", "root");
        Expect(initial.GetProperty("source").GetString() == "unset" && initial.GetProperty("effort").ValueKind == JsonValueKind.Null,
            "自建顶层不等于获得制作人指定");
        await Fails(box, "root", "producer_only", "AI 线程不能自称制作人", "effort", "designate", "root",
            "--workspace", SPACE, "--effort", "max");
        await Fails(box, null, "not_root", "制作人例外不能授予下级主管", "effort", "designate", "tech",
            "--workspace", SPACE, "--effort", "max");
        await Fails(box, null, "ultra_disabled", "顶层也禁止混合大小写 Ultra", "effort", "designate", "root",
            "--workspace", SPACE, "--effort", " Ultra ");
        await Fails(box, null, "invalid_effort", "持续工作不可当作档位", "effort", "designate", "root",
            "--workspace", SPACE, "--effort", "persistent");
        foreach (var level in new[] { "low", "medium", "high", "xhigh", "max" })
        {
            await box.Invoke(null, ["effort", "designate", "root", "--workspace", SPACE, "--effort", level]);
            var top = await Result(box, "root", "effort", "show", "root");
            Expect(top.GetProperty("effort").GetString() == level && top.GetProperty("source").GetString() == "producer",
                "制作人可以明确指定顶层 " + level);
        }

        // 2. 主管、普通成员和接手前的候选人执行同一组限制。
        foreach (var (manager, agent) in new[] { ("root", "tech"), ("tech", "dev") })
        {
            foreach (var level in new[] { "low", "medium", "high" })
            {
                var allowed = await Result(box, manager, "effort", "set", agent, "--effort", level);
                Expect(allowed.GetProperty("effort").GetString() == level, agent + " 合法设置 " + level);
            }
            foreach (var (level, error) in new[] { ("xhigh", "effort_limit"), ("Max", "effort_limit"),
                         ("ultra", "ultra_disabled"), ("persistent", "invalid_effort"), ("9", "invalid_effort") })
                await Fails(box, manager, error, agent + " 拒绝 " + level, "effort", "set", agent, "--effort", level);
            var history = await Result(box, agent, "effort", "history", agent);
            Expect(history.GetArrayLength() == 3 && history[2].GetProperty("effort").GetString() == "high",
                "越限不覆盖档位，也不留下伪成功记录");
        }
        await Fails(box, "dev", "not_direct_manager", "员工不能自行提级", "effort", "set", "dev", "--effort", "high");
        await Fails(box, "root", "not_direct_manager", "顶层不能越级配置", "effort", "set", "dev", "--effort", "low");
        await Fails(box, "art", "not_direct_manager", "平级不能清除其他组的档位", "effort", "clear", "dev");
        await Fails(box, "dev", "not_superior", "不能查看同事的调度记录", "effort", "history", "peer");
        await Fails(box, "tech", "effort_limit", "新员工首回合也受限", "effort", "prepare", "new", "--effort", "xhigh");
        await Fails(box, "tech", "ultra_disabled", "创建请求禁用 Ultra", "effort", "prepare", "new", "--effort", "ULTRA");
        await Fails(box, "dev", "not_manager", "执行成员无权准备招人", "effort", "prepare", "new", "--effort", "low");
        var prepare = await Result(box, "tech", "effort", "prepare", "new", "--effort", "Medium");
        Expect(prepare.GetProperty("action").GetString() == "create_thread" &&
            prepare.GetProperty("parameters").GetProperty("thinking").GetString() == "medium" &&
            prepare.GetProperty("verification").GetString() == "unverified", "首回合有档位，未伪造宿主确认");

        // 3. 在同一批身份上继续检查调度、交接和实际历史。
        await CheckEffortRemindersAsync(box);
        await CheckEffortWorkAsync(box);
        await CheckEffortTransferAsync(box);
    }

    #endregion

    #region 任务与调度

    /// <summary>越级检查与向上汇报只能取用既有的目标档位，不能变相派工。</summary>
    /// <param name="box">已配置直属成员和顶层档位的隔离空间。</param>
    /// <returns>提醒范围检查完成的任务。</returns>
    private static async Task CheckEffortRemindersAsync(CliSandbox box)
    {
        // 1. 检查当前提醒范围，避免把同组、带队或曾经有权联系当作永久资格。
        await Fails(box, "root", "not_direct_manager", "无转达依据不能越级取调度参数",
            "effort", "dispatch", "dev", "--session", "dev");
        await Result(box, "root", "send", "--inspect", "--to", "dev", "--message", "核对已有工作");
        var pending = (await Result(box, "root", "pending")).EnumerateArray()
            .Single(row => row.GetProperty("agent").GetString() == "dev");
        var reminder = await Result(box, "root", "effort", "dispatch", "dev", "--session", "dev");
        Expect(reminder.GetProperty("parameters").GetProperty("thinking").GetString() == "high",
            "越级提醒使用目标的合法设置，不继承顶层 Max");
        await Fails(box, "root", "not_direct_manager", "检查权不允许越级调度任务",
            "effort", "dispatch", "dev", "--session", "dev", "--task", "X", "--version", "1");
        await Result(box, "root", "notified", "--to", "dev", "--session", "dev", "--through", pending.GetProperty("through").ToString());
        await Fails(box, "root", "not_direct_manager", "原提醒结束后不能继续用旧依据联系",
            "effort", "dispatch", "dev", "--session", "dev");

        // 2. 向顶层汇报只能读取其制作人配置，不能从这次请求取得配置权。
        await Result(box, "tech", "send", "--to", "root", "--message", "已有结论");
        var upward = await Result(box, "tech", "effort", "dispatch", "root", "--session", "root");
        Expect(upward.GetProperty("parameters").GetProperty("thinking").GetString() == "max" &&
            upward.GetProperty("parameters").GetProperty("threadId").GetString() == "root", "顶层档位仅用于顶层目标");
        await Fails(box, "tech", "not_direct_manager", "待提醒不授予向上修改权",
            "effort", "set", "root", "--effort", "low");
    }

    /// <summary>核对临时档位、原子回滚和请求证据边界。</summary>
    /// <param name="box">已建立上下级关系的隔离空间。</param>
    /// <returns>任务和宿主参数检查完成的任务。</returns>
    private static async Task CheckEffortWorkAsync(CliSandbox box)
    {
        // 1. 由新建和转单两条入口提出非法档位，必须与原操作一起回滚。
        await Fails(box, "tech", "ultra_disabled", "建单不能夹带 Ultra", "task", "create", "W", "--to", "dev",
            "--title", "初稿", "--effort", "ultra");
        await Fails(box, "tech", "missing_task", "非法建单没有残留", "task", "show", "W");
        await Result(box, "dev", "request", "create", "R", "--title", "需求");
        await Fails(box, "tech", "effort_limit", "转单不能越限", "request", "assign", "R", "--to", "dev",
            "--version", "1", "--task", "A", "--effort", "max", "--note", "不应生效");
        await Result(box, "tech", "request", "assign", "R", "--to", "dev", "--version", "1",
            "--task", "A", "--effort", "low", "--note", "合法转单");
        var assigned = await Result(box, "dev", "effort", "show", "dev", "--task", "A");
        Expect(assigned.GetProperty("effort").GetString() == "low", "非法转单还原原请求版本，合法转单保留临时设置");
        await Result(box, "tech", "task", "create", "W", "--to", "dev", "--title", "初稿", "--effort", "medium");
        await Fails(box, "tech", "wrong_owner", "不能借其他人的任务设置档位", "effort", "set", "peer",
            "--task", "W", "--version", "1", "--effort", "low");
        await Fails(box, "tech", "effort_limit", "任务不能临时突破 High", "effort", "set", "dev",
            "--task", "W", "--version", "1", "--effort", "xhigh");
        await Fails(box, "tech", "usage", "漏填任务编号不能误改常规档位", "effort", "clear", "dev", "--version", "1");

        // 2. 多条提醒合并后，普通提醒和任务执行分别解析，二者都不能消费待办。
        var regular = await Result(box, "tech", "effort", "dispatch", "dev", "--session", "dev");
        var request = await Result(box, "tech", "effort", "dispatch", "dev", "--session", "codex:dev", "--task", "W", "--version", "1");
        var parameters = request.GetProperty("parameters");
        Expect(regular.GetProperty("parameters").GetProperty("thinking").GetString() == "high" &&
            parameters.GetProperty("thinking").GetString() == "medium" && parameters.GetProperty("threadId").GetString() == "dev" &&
            request.GetProperty("verification").GetString() == "unverified", "多任务调度按指定目标取档，不假定已生效");
        Expect((await Result(box, "tech", "pending")).GetArrayLength() != 0, "生成参数没有代发或清除 pending");
        var number = request.GetProperty("request").GetProperty("sequence").ToString();
        await Fails(box, "dev", "invalid_dispatch", "不能替调度人伪造回报", "effort", "report", "--request", number,
            "--status", "matched", "--note", "无依据");
        var report = await Result(box, "tech", "effort", "report", "--request", number, "--status", "mismatch", "--note", "隔离样本");
        Expect(report.GetProperty("basis").ToString() == number && report.GetProperty("effort").ValueKind == JsonValueKind.Null,
            "人工比对引用原请求，不覆盖配置");
        await Result(box, "dev", "task", "accept", "W", "--version", "1");
        await Fails(box, "tech", "stale_task", "已领取后拒绝旧版本调度", "effort", "dispatch", "dev",
            "--session", "dev", "--task", "W", "--version", "1");
        var current = await Result(box, "dev", "effort", "show", "dev", "--task", "W");
        Expect(current.GetProperty("source").GetString() == "task", "正常领取不丢失临时档位");
        await Result(box, "tech", "effort", "clear", "dev", "--task", "W", "--version", "2");
        Expect((await Result(box, "dev", "effort", "show", "dev", "--task", "W")).GetProperty("source").GetString() == "member",
            "清除任务设置只恢复常规档位");

        // 3. 多进程重试采用原有请求键，调度不能重放历史参数。
        string[] command = ["effort", "set", "dev", "--task", "W", "--version", "2", "--effort", "low", "--key", "effort-W"];
        var writes = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => box.Invoke("tech", command)));
        Expect(writes.Count(value => !value.GetProperty("replayed").GetBoolean()) == 1, "并发调整使用原请求键只生效一次");
        await Fails(box, "tech", "usage", "联系请求必须重新计算", "effort", "dispatch", "dev", "--session", "dev", "--key", "old");
        await Result(box, "dev", "task", "submit", "W", "--version", "2", "--note", "成稿");
        await Result(box, "tech", "task", "approve", "W", "--version", "3");
        var done = await Result(box, "dev", "effort", "show", "dev", "--task", "W");
        Expect(done.GetProperty("effort").GetString() == "high", "任务结束后常规设置恢复");
        await Fails(box, "tech", "wrong_state", "已验收的任务不能重新调度", "effort", "dispatch", "dev",
            "--session", "dev", "--task", "W", "--version", "4");
    }

    #endregion
}
