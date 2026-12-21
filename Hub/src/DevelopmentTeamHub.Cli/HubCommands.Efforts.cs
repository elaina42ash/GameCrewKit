using DevelopmentTeamHub.Adapters.Codex;
using DevelopmentTeamHub.Core;

namespace DevelopmentTeamHub.Cli;

/// <summary>将强度配置、请求及核对交给当前工作空间的事务。业务权限统一由 Core 判断。</summary>
internal sealed partial class HubCommands
{
    #region 强度配置和调度

    /// <summary>运行员工可调用的强度命令。创建和联系只生成参数，不执行外部投递。</summary>
    /// <returns>配置决定、查询快照、宿主请求或人工核对记录。</returns>
    private object ExecuteEffort()
    {
        // 1. 工作编号与版本由 Core 成对核对，普通提醒不代选工作。
        var id = input.Id;
        var task = input.Optional("task");
        long? version = input.Has("version") ? input.Number("version") : null;
        return input.Name switch
        {
            "effort set" => hub.SetEffort(id, input.Need("effort"), task, version),
            "effort clear" => hub.SetEffort(id, null, task, version),
            "effort show" => hub.GetEffort(id, task),
            "effort history" => hub.GetEffortHistory(id),
            "effort prepare" => CodexEffortAdapter.ToHostRequest(hub.PrepareEffort(id, input.Optional("effort"))),
            "effort dispatch" => CodexEffortAdapter.ToHostRequest(hub.DispatchEffort(id, TargetSession(), task, version)),
            "effort report" => hub.ReportEffort(input.Number("request"), input.Need("status"), input.Need("note")),
            _ => throw CliInvocation.Usage("未知强度命令。")
        };
    }

    #endregion

    #region 建单与转单

    /// <summary>一次事务内建立工作并按需指定临时档位，配置失败时整笔回滚。</summary>
    /// <returns>沿用既有建单结果。</returns>
    private WorkItemSnapshot CreateWork()
    {
        // 1. 采用实际落库的承接人与版本，不改变老客户端读取的工作结构。
        var work = hub.CreateWork(input.Id, input.Need("title"), input.Need("to"), input.Optional("reviewer"), input.Many("depends"));
        if (input.Optional("effort") is { } level) hub.SetEffort(work.Owner, level, work.Id, work.Version);
        return work;
    }

    /// <summary>工作请求转单与临时档位共用同一事务，失败时仍保留原请求的待决定状态。</summary>
    /// <returns>沿用既有工作请求的结果结构。</returns>
    private WorkRequestSnapshot AssignRequest()
    {
        // 1. 只有转单成功才核对新任务，强度不改变请求版本或任务版本。
        var task = input.Need("task");
        var request = hub.AssignRequest(input.Id, input.Number("version"), task, input.Need("to"),
            input.Optional("reviewer"), input.Many("depends"), input.Optional("title"), input.Need("note"));
        if (input.Optional("effort") is { } level)
        {
            var work = hub.GetWork(task);
            hub.SetEffort(work.Owner, level, work.Id, work.Version);
        }
        return request;
    }

    #endregion
}
