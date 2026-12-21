namespace DevelopmentTeamHub.Core;

/// <summary>准备创建或联系 Codex 线程所需的请求依据。外部投递和实际执行由宿主负责。</summary>
public sealed partial class HubSystem
{
    #region 线程创建与调度

    /// <summary>为新成员准备首回合，或按现有成员的常规档位准备接续线程。此操作本身不建立任职。</summary>
    /// <param name="agent">拟邀请或接续的代号。</param>
    /// <param name="effort">新员工首次联系档位。已有成员必须使用已经核定的常规设置。</param>
    /// <returns>尚未得到宿主确认的创建请求。</returns>
    public EffortDispatchResult PrepareEffort(string agent, string? effort)
    {
        // 1. 新成员无论是否准备带队都只享有普通上限。创建凭据不授予邀请或更新现有配置的权限。
        var actor = Identify().Id;
        if (storage.GetMember(agent) is null)
        {
            ManagerPosition(actor);
            if (Organization.GetInvitations().Any(invitation => invitation.Agent == agent))
                throw new HubException("agent_exists", "此代号已有目标线程，请核实邀请状态。");
            var level = ReasoningEffortRules.RequireAllowed(effort ??
                throw new HubException("effort_unset", "创建新员工时请明确 --effort。"), false);
            return RecordEffortRequest(agent, actor, "prepare", level, null, null, null);
        }

        // 2. 接续只换线程。顶层负责人能够接续自己，但不能因此决定自己的档位。
        var position = ActivePosition(agent);
        if (position.Manager is not null || actor != agent) RequireDirectManager(actor, agent);
        if (effort is not null) throw new HubException("usage", "接续现有成员不接受临时档位，请先核对常规配置。");
        var setting = ResolveEffort(position, null);
        return RecordEffortRequest(agent, actor, "prepare", RequireConfiguredEffort(setting), setting.Basis, null, null);
    }

    /// <summary>按当前绑定生成一次联系请求。跨组转达仅使用收件人的常规档位，不允许指定工作。</summary>
    /// <param name="agent">目标代号。</param>
    /// <param name="expectedSession">核实过的目标会话，必须与当前绑定一致。</param>
    /// <param name="task">本回合指定的工作，普通提醒时为空。</param>
    /// <param name="version">对应的任务版本。</param>
    /// <returns>本次请求的独立序号及配置依据，不会清除待提醒项。</returns>
    public EffortDispatchResult DispatchEffort(string agent, string expectedSession, string? task, long? version)
    {
        // 1. 临时授权或代转提醒不产生派工权。本人不能靠调度入口改写自身档位。
        var actor = Identify().Id;
        var position = ActivePosition(agent);
        if (task is not null || position.Manager == actor) RequireDirectManager(actor, agent);
        else if (!Pending().Any(item => item.Agent == agent))
            throw new HubException("not_direct_manager", "请由直属负责人派工。代转提醒需有当前 pending 依据。");

        // 2. 生成参数前重新读取名册、当前工作版本及档位，不能重用换岗前的会话。
        var target = RequireMember(agent);
        if (target.Session is null || target.Session != expectedSession)
            throw new HubException("stale_session", "目标未绑定或会话已变化，请重新核对 members 和 pending。");
        var work = RequireEffortWork(agent, task, version);
        if (work is not null && work.State is not ("ready" or "active"))
            throw new HubException("wrong_state", "指定执行任务须处于可接手或执行中状态。");
        var setting = ResolveEffort(position, work);
        return RecordEffortRequest(agent, actor, "dispatch", RequireConfiguredEffort(setting),
            setting.Basis, target.Session, work);
    }

    /// <summary>未明确设置时不生成可能继承高档位的宿主调用参数。</summary>
    /// <param name="setting">当前常规或任务配置。</param>
    /// <returns>已核准的请求档位。</returns>
    private static string RequireConfiguredEffort(EffortSnapshot setting) => setting.Effort
        ?? throw new HubException("effort_unset", setting.Manager is null
            ? "请先由制作人明确指定顶层负责人档位。" : "请由直属负责人设置成员常规档位或本次任务档位。");

    /// <summary>保存等待宿主执行的请求，保留当时的会话和配置来源。</summary>
    /// <param name="agent">目标代号。</param>
    /// <param name="actor">本次调度人。</param>
    /// <param name="operation">创建或联系。</param>
    /// <param name="level">已核准档位。</param>
    /// <param name="basis">常规或临时配置的序号，初次创建时为空。</param>
    /// <param name="targetSession">联系的目标会话，新建时为空。</param>
    /// <param name="work">指定执行的工作，普通提醒时为空。</param>
    /// <returns>仅供本次宿主参数映射使用的核准结果。</returns>
    private EffortDispatchResult RecordEffortRequest(string agent, string actor, string operation, string level,
        long? basis, string? targetSession, WorkItemSnapshot? work)
    {
        // 1. 写入参数依据，不发送消息、不更改任务状态，也不确认实际生效。
        var request = Efforts.AddEffortEntry(new EffortEntrySnapshot(0, agent, operation, actor, level,
            work?.Id, work?.Version, Organization.GetOrganizationVersion(), targetSession, basis, null, null, now));
        return new EffortDispatchResult(request);
    }

    #endregion

    #region 执行证据

    /// <summary>原调度人按具体请求记录人工比对结论。不能据此授予权限或声称宿主自动认证。</summary>
    /// <param name="sequence">生成参数时返回的请求流水号。</param>
    /// <param name="observation">实际档位与请求档位一致或不一致。</param>
    /// <param name="evidence">用于定位该回合的真实核对依据。</param>
    /// <returns>单独的观察记录，原始请求及配置不变。</returns>
    public EffortEntrySnapshot ReportEffort(long sequence, string observation, string evidence)
    {
        // 1. 只能为本人发出的请求补充依据。已换绑的旧回合仍按当时的会话存档。
        var actor = Identify().Id;
        var request = Efforts.GetEffortEntry(sequence);
        if (request is not { Operation: "prepare" or "dispatch" } || request.Actor != actor)
            throw new HubException("invalid_dispatch", "请指定本人实际生成的强度请求序号。");
        if (observation is not ("matched" or "mismatch") || string.IsNullOrWhiteSpace(evidence))
            throw new HubException("usage", "请用 matched 或 mismatch 并提供本回合核对依据。");

        // 2. 比对结果只属于这次请求，不回写常规或任务档位。
        return Efforts.AddEffortEntry(new EffortEntrySnapshot(0, request.Agent, "report", actor, null, request.Task,
            request.TaskVersion, Organization.GetOrganizationVersion(), request.Session, sequence, observation, evidence, now));
    }

    #endregion
}
