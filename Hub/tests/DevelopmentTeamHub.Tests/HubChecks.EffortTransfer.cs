namespace DevelopmentTeamHub.Tests;

/// <summary>检查调组、改派、换线程以及旧程序变更之后的有效档位。</summary>
internal static partial class HubChecks
{
    #region 组织交接

    /// <summary>在已有临时配置的任务上切换承接关系和成员会话。</summary>
    /// <param name="box">已完成档位和任务检查的隔离环境。</param>
    /// <returns>调动检查完成的任务。</returns>
    private static async Task CheckEffortTransferAsync(CliSandbox box)
    {
        // 1. 改派后转回原承接人，原临时配置仍然失效。
        await Result(box, "tech", "task", "handoff", "A", "--to", "peer", "--version", "1", "--note", "移交");
        await Result(box, "tech", "task", "handoff", "A", "--to", "dev", "--version", "2", "--note", "交还");
        var returned = await Result(box, "tech", "effort", "show", "dev", "--task", "A");
        Expect(returned.GetProperty("source").GetString() == "member", "往返改派不复活旧临时档位");

        // 2. 预核准只改变接手续证，正式接手后旧线程不可再调度。
        var fresh = await Result(box, "tech", "effort", "prepare", "dev");
        Expect(fresh.GetProperty("parameters").GetProperty("thinking").GetString() == "high", "接续线程按原常规配置创建");
        await Fails(box, "tech", "usage", "接续不能夹带新档位", "effort", "prepare", "dev", "--effort", "ultra");
        await Result(box, "tech", "org", "authorize", "dev", "--session", "dev2");
        await Result(box, "dev2", "rebind", "--workspace", SPACE, "--agent", "dev", "--previous", "dev");
        await Fails(box, "tech", "stale_session", "拒绝旧会话", "effort", "dispatch", "dev", "--session", "dev");
        var newSession = await Result(box, "tech", "effort", "dispatch", "dev", "--session", "dev2");
        Expect(newSession.GetProperty("parameters").GetProperty("threadId").GetString() == "dev2" &&
            newSession.GetProperty("parameters").GetProperty("thinking").GetString() == "high", "换线程保留本人设置");

        // 3. 新主管获得唯一配置权，原主管即使曾经派工也无权修改。
        await Result(box, "tech", "effort", "set", "dev", "--task", "A", "--version", "3", "--effort", "low");
        await Result(box, "root", "org", "move", "dev", "--to", "art",
            "--check", await ImpactAsync(box, "root", "dev"), "--note", "调组");
        await Fails(box, "tech", "not_direct_manager", "原主管失去配置权", "effort", "set", "dev", "--effort", "medium");
        var moved = await Result(box, "art", "effort", "show", "dev", "--task", "A");
        Expect(moved.GetProperty("effort").GetString() == "high", "调组保留常规档位，停止原主管的任务覆盖");
        await Result(box, "art", "effort", "set", "dev", "--effort", "medium");
        await Result(box, "root", "org", "move", "dev", "--to", "tech",
            "--check", await ImpactAsync(box, "root", "dev"), "--note", "调回");
        var movedBack = await Result(box, "dev2", "effort", "show", "dev", "--task", "A");
        Expect(movedBack.GetProperty("effort").GetString() == "medium", "回到原组后不恢复上次任务的档位");
        await Result(box, "tech", "effort", "clear", "dev");
        await Fails(box, "tech", "effort_unset", "清除后不依赖可能超限的宿主默认值", "effort", "dispatch", "dev", "--session", "dev2");

        // 4. 顶层接班人不继承原负责人的 Max，也不能再用原来的员工档位代表制作人的决定。
        await Result(box, "root", "org", "replace", "root", "--to", "tech", "--note", "制作人确认交接",
            "--check", await ImpactAsync(box, "root", "root"));
        await Fails(box, "root", "not_bound", "离任的原负责人失去配置入口", "effort", "set", "art",
            "--workspace", SPACE, "--effort", "low");
        await Fails(box, null, "not_active", "离任后不因直属上级为空继续享受例外", "effort", "designate", "root",
            "--workspace", SPACE, "--effort", "max");
        await Fails(box, "tech", "effort_unset", "新顶层没有自动提级或继承", "effort", "prepare", "tech");
        await box.Invoke(null, ["effort", "designate", "tech", "--workspace", SPACE, "--effort", "xhigh"]);
        var successor = await Result(box, "tech", "effort", "prepare", "tech");
        Expect(successor.GetProperty("parameters").GetProperty("thinking").GetString() == "xhigh", "新顶层独立指定后可接续");
    }

    #endregion

    #region 既有空间

    /// <summary>使用支持组织模式的上一版本建立两个空间，交替操作验证可选扩展。</summary>
    /// <param name="baseline">尚无强度扩展、已支持管理空间的原程序。</param>
    /// <param name="entry">待测程序。</param>
    /// <returns>兼容检查完成的任务。</returns>
    private static async Task CheckEffortCompatibilityAsync(string baseline, string entry)
    {
        // 1. 自由空间保留原契约，不把第一个登记者提升成管理者。
        using var box = new CliSandbox(entry);
        await box.Invoke("free", ["init", "--workspace", "free", "--agent", "free"], alternate: baseline);
        await Fails(box, "free", "not_managed", "自由空间不能以首位成员冒充主管", "effort", "set", "free", "--effort", "high");
        var free = await box.Invoke("free", ["whoami"], alternate: baseline);
        Expect(free.GetProperty("actor").GetString() == "free", "自由空间仍可由旧程序读取");

        // 2. 管理空间先留存旧成员、任务和收件，首次只读不依赖新表。
        await box.Invoke("root", ["init", "--managed", "--workspace", SPACE, "--agent", "root"], alternate: baseline);
        await box.Invoke("root", ["org", "invite", "dev", "--session", "dev"], alternate: baseline);
        await box.Invoke("dev", ["join", "--workspace", SPACE, "--agent", "dev"], alternate: baseline);
        await box.Invoke("root", ["task", "create", "A", "--to", "dev", "--title", "原任务"], alternate: baseline);
        await box.Invoke("root", ["send", "--to", "dev", "--message", "原信件"], alternate: baseline);
        var prior = await Result(box, "dev", "effort", "show", "dev");
        Expect(prior.GetProperty("source").GetString() == "unset", "旧管理空间不需要重建或猜档");
        await Result(box, "root", "effort", "set", "dev", "--effort", "medium");
        await Result(box, "root", "effort", "set", "dev", "--task", "A", "--version", "1", "--effort", "low");

        // 3. 原程序能读原信并领取旧任务。新程序重新核实任务状态并保留档位依据。
        var inbox = await box.Invoke("dev", ["inbox"], alternate: baseline);
        Expect(inbox.GetProperty("result")[0].GetProperty("message").GetProperty("body").GetString() == "原信件",
            "增加强度记录后原程序仍可读旧信件");
        await box.Invoke("dev", ["task", "accept", "A", "--version", "1"], alternate: baseline);
        var current = await Result(box, "dev", "effort", "show", "dev", "--task", "A");
        Expect(current.GetProperty("effort").GetString() == "low" && current.GetProperty("taskVersion").GetInt64() == 2,
            "原程序领取后仍可从新程序核对当前任务");
        var regular = await Result(box, "dev", "effort", "show", "dev");
        Expect(regular.GetProperty("regular").GetString() == "medium", "新旧程序交替操作保留常规档位");

        // 4. 原程序不了解强度记录。仅凭原有组织、工作步骤也必须能识别已中断的任务安排。
        await EnrollAsync(box, "root", "other", true);
        await box.Invoke("root", ["org", "move", "dev", "--to", "other", "--note", "旧入口调出",
            "--check", await ImpactAsync(box, "root", "dev")], alternate: baseline);
        await box.Invoke("root", ["org", "move", "dev", "--to", "root", "--note", "旧入口调回",
            "--check", await ImpactAsync(box, "root", "dev")], alternate: baseline);
        var moved = await Result(box, "dev", "effort", "show", "dev", "--task", "A");
        Expect(moved.GetProperty("source").GetString() == "member" && moved.GetProperty("effort").GetString() == "medium",
            "旧入口往返调组后临时决定仍失效");
    }

    #endregion
}
