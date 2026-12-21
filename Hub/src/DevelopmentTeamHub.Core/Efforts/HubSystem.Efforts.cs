namespace DevelopmentTeamHub.Core;

/// <summary>在同一事务内按当前任职裁定常规及任务强度。所有历史都以稳定成员代号归属。</summary>
public sealed partial class HubSystem
{
    #region 授权与配置

    /// <summary>沿用组织管理的可选扩展边界。自由空间不推断谁拥有配置权。</summary>
    private IEffortDataStorage Efforts => storage.Efforts
        ?? throw new HubException("effort_unavailable", "当前存储未提供推理强度管理。");

    /// <summary>制作人从独立的本机入口指定唯一在任的顶层负责人。共享系统账号仍属于同一信任边界。</summary>
    /// <param name="agent">制作人明确任命的顶层成员。</param>
    /// <param name="effort">本次明确指定的常规档位。</param>
    /// <returns>制作人决定的流水，不能证明宿主已采用该档位。</returns>
    public EffortEntrySnapshot DesignateEffort(string agent, string effort)
    {
        // 1. 只接收独立制作人入口的调用。线程内没有提升为制作人的参数。
        if (session != string.Empty)
            throw new HubException("producer_only", "请由制作人在独立本机终端指定顶层档位。");
        if (ActivePosition(agent) is not { Manager: null, IsManager: true })
            throw new HubException("not_root", "只能指定在任的顶层负责人。");

        // 2. 只为本人的稳定代号记录决定，接班人不继承顶层例外。
        return SaveEffortSetting(agent, null, "producer", ReasoningEffortRules.RequireAllowed(effort, true), null);
    }

    /// <summary>直属负责人设置或清除下属的常规档位或任务临时档位。调整不推进任务的业务状态。</summary>
    /// <param name="agent">被调度成员。</param>
    /// <param name="effort">期望档位，空值明确清除。</param>
    /// <param name="task">临时档位的任务编号，空值表示常规配置。</param>
    /// <param name="version">本次核对过的任务版本，仅任务配置需要。</param>
    /// <returns>已写入当前事务的配置历史。</returns>
    public EffortEntrySnapshot SetEffort(string agent, string? effort, string? task = null, long? version = null)
    {
        // 1. 每次重读直属关系。历史派工、跨组直联和带队资格均不能代替此项检查。
        var actor = Identify().Id;
        RequireDirectManager(actor, agent);
        var level = effort is null ? null : ReasoningEffortRules.RequireAllowed(effort, false);

        // 2. 指定临时档位时锁定任务及承接人，避免迟到的调整落在接替人身上。
        var work = RequireEffortWork(agent, task, version);
        if (work?.State == "done") throw new HubException("wrong_state", "已验收的任务不能再调整推理强度。");
        return SaveEffortSetting(agent, actor, work is null ? "member" : "task", level, work);
    }

    /// <summary>保留设置和清除的原始依据，旧记录不能因新决定为空而重新生效。</summary>
    /// <param name="agent">目标代号。</param>
    /// <param name="actor">操作成员，制作人为空。</param>
    /// <param name="operation">常规配置、制作人指定或任务配置。</param>
    /// <param name="level">核准的档位，清除时为空。</param>
    /// <param name="work">任务配置所对应的当前工作。</param>
    /// <returns>带有流水号的决定。</returns>
    private EffortEntrySnapshot SaveEffortSetting(string agent, string? actor, string operation, string? level, WorkItemSnapshot? work)
    {
        // 1. 记录当时的任务和组织版本，后续查询可识别人员往返调动。
        return Efforts.AddEffortEntry(new EffortEntrySnapshot(0, agent, operation, actor, level,
            work?.Id, work?.Version, Organization.GetOrganizationVersion(), RequireMember(agent).Session,
            null, null, null, now));
    }

    #endregion

    #region 读取与适用范围

    /// <summary>查询本人或管理范围内成员的当前配置，不写入调度记录。</summary>
    /// <param name="agent">成员稳定代号。</param>
    /// <param name="task">需单独核对的任务，省略时只查常规档位。</param>
    /// <returns>本次查询快照，未配置时标记 unset。</returns>
    public EffortSnapshot GetEffort(string agent, string? task = null)
    {
        // 1. 组织查看权不授予调整权限，也不代表可以直接联系目标。
        RequireEffortVisibility(agent);
        var work = task is null ? null : GetWork(task);
        if (work is not null && work.Owner != agent)
            throw new HubException("wrong_owner", "指定成员不是该任务的当前承接人。");
        return ResolveEffort(ActivePosition(agent), work);
    }

    /// <summary>查询本人与所辖成员的调度历史。离任记录由现任顶层负责人保管。</summary>
    /// <param name="agent">目标代号。</param>
    /// <returns>按顺序排列的历史，不代表对当前档位的授权。</returns>
    public IReadOnlyList<EffortEntrySnapshot> GetEffortHistory(string agent)
    {
        // 1. 邀请前的创建请求仅对发起人可见。已离任者不再具有访问权。
        var actor = Identify().Id;
        var position = Organization.GetPosition(agent);
        if (position is null)
            return Efforts.GetEffortHistory(agent).Where(entry => entry.Actor == actor).ToList().AsReadOnly();
        if (!position.IsRetired || ActivePosition(actor).Manager is not null) RequireEffortVisibility(agent);
        return Efforts.GetEffortHistory(agent);
    }

    /// <summary>复用现有管理链的本人及上级查看范围。</summary>
    /// <param name="agent">希望查看的成员。</param>
    private void RequireEffortVisibility(string agent)
    {
        // 1. 失效任职不能依据历史关系查阅他人记录。
        var actor = ActivePosition(Identify().Id).Agent;
        if (!new ReportingRules(Organization.GetPositions()).Covers(actor, agent))
            throw new HubException("not_superior", "只能核对本人或所辖成员的强度记录。");
    }

    /// <summary>在写入或生成宿主请求前核对工作版本和归属。</summary>
    /// <param name="agent">当前承接人。</param>
    /// <param name="task">可选工作编号。</param>
    /// <param name="version">调用方核对的工作版本。</param>
    /// <returns>当前工作，常规配置时为空。</returns>
    private WorkItemSnapshot? RequireEffortWork(string agent, string? task, long? version)
    {
        // 1. 配对检查避免遗漏任务编号后误改成员常规配置。
        if ((task is null) != (version is null))
            throw new HubException("usage", "请同时指定 --task 和 --version。");
        if (task is null) return null;
        var work = GetWork(task);
        if (work.Version != version) throw new HubException("stale_task", "任务版本已变化，请重新核对。");
        if (work.Owner != agent) throw new HubException("wrong_owner", "指定成员不是该任务的当前承接人。");
        return work;
    }

    /// <summary>解析当前生效范围并再次校验档位。旧客户端的组织变更也会参与本次判断。</summary>
    /// <param name="position">当前有效任职。</param>
    /// <param name="work">已核对归属的任务，普通提醒时为空。</param>
    /// <returns>明确区分顶层决定、直属决定、临时决定和未配置状态的快照。</returns>
    private EffortSnapshot ResolveEffort(PositionSnapshot position, WorkItemSnapshot? work)
    {
        // 1. 顶层任职必须匹配制作人指定。下级调组保留合法常规设置，晋升顶层后重新等待指定。
        var agent = position.Agent;
        var regular = Efforts.GetEffortSetting(agent, null);
        var root = position.Manager is null;
        if (root && regular is not { Operation: "producer", Actor: null }) regular = null;
        var designated = root && position.IsManager && regular?.Effort is not null;
        var baseLevel = regular?.Effort is { } level ? ReasoningEffortRules.RequireAllowed(level, designated) : null;

        // 2. 任务强度只覆盖本次执行。完成、改派和更换直属负责人都会终止原临时决定。
        var chosen = regular;
        if (!root && work is { State: not "done" } &&
            Efforts.GetEffortSetting(agent, work.Id) is { Effort: not null, Operation: "task" } setting &&
            setting.Actor == position.Manager && IsCurrentAssignment(setting, work))
            chosen = setting;
        var effective = chosen?.Effort is { } value ? ReasoningEffortRules.RequireAllowed(value, designated) : null;
        return new EffortSnapshot(agent, position.Manager, designated ? "max" : "high", baseLevel,
            work?.Id, work?.Version, effective, effective is null ? "unset" : chosen!.Operation,
            effective is null ? null : chosen!.Sequence);
    }

    /// <summary>核实同一人仍在原交付关系中工作，防止改派后又转回时旧设置复活。</summary>
    /// <param name="setting">曾核准的临时配置。</param>
    /// <param name="work">当前任务。</param>
    /// <returns>期间未换人、未重新派工且未调组时为真。</returns>
    private bool IsCurrentAssignment(EffortEntrySnapshot setting, WorkItemSnapshot work)
    {
        // 1. 正常接手、退回、修改验收人和更换同一成员的线程不改变工作归属。
        if (setting.TaskVersion is not { } version || version > work.Version) return false;
        if (version < work.Version && storage.GetSteps(work.Id).Any(step =>
            step.Version > version && (step.Owner != work.Owner || step.Operation == "handoff"))) return false;

        // 2. 调组即使没有修改任务版本，也会留下独立的组织步骤。
        return setting.OrganizationVersion == Organization.GetOrganizationVersion() ||
            !Organization.GetOrganizationSteps().Any(step => step.Version > setting.OrganizationVersion &&
                step.Member == work.Owner && step.Operation == "move");
    }

    #endregion
}
