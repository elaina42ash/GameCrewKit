using DevelopmentTeamHub.Core;
using Microsoft.Data.Sqlite;

namespace DevelopmentTeamHub.Storage.Sqlite;

/// <summary>强度流水与组织、工作状态共用一个事务。读取旧工作空间时不创建表。</summary>
public sealed partial class SqliteHubDataStorage : IEffortDataStorage
{
    #region 布局与映射

    // 显式列序与读取函数对应，避免依赖表中字段的物理顺序。
    private const string EFFORT_COLUMNS = """
        SELECT seq,agent,operation,actor,effort,task,task_version,org_version,session,basis,observation,evidence,happened
        FROM effort_entries
        """;

    /// <inheritdoc/>
    public IEffortDataStorage? Efforts => Organization is null ? null : this;

    /// <summary>仅探测当前事务内是否已有强度记录表。</summary>
    private bool HasEffortEntries => Query(
        "SELECT 1 FROM sqlite_master WHERE type='table' AND name='effort_entries'", row => row.GetInt32(0)).Count != 0;

    /// <summary>将单行数据脱离读取器，保留未指定档位、未绑定会话与未核实的区别。</summary>
    /// <param name="row">当前强度流水行。</param>
    /// <returns>独立不可变快照。</returns>
    private static EffortEntrySnapshot ReadEffortEntry(SqliteDataReader row) =>
        new(row.GetInt64(0), row.GetString(1), row.GetString(2), Text(row, 3), Text(row, 4), Text(row, 5),
            row.IsDBNull(6) ? null : row.GetInt64(6), row.GetInt64(7), Text(row, 8),
            row.IsDBNull(9) ? null : row.GetInt64(9), Text(row, 10), Text(row, 11), row.GetString(12));

    #endregion

    #region 决定与历史

    /// <inheritdoc/>
    public EffortEntrySnapshot? GetEffortSetting(string agent, string? task) => HasEffortEntries
        ? Query(EFFORT_COLUMNS + " WHERE agent=$0 AND task IS $1 AND operation IN ('producer','member','task')" +
            " ORDER BY seq DESC LIMIT 1", ReadEffortEntry, agent, task).SingleOrDefault() : null;

    /// <inheritdoc/>
    public EffortEntrySnapshot? GetEffortEntry(long sequence) => HasEffortEntries
        ? Query(EFFORT_COLUMNS + " WHERE seq=$0", ReadEffortEntry, sequence).SingleOrDefault() : null;

    /// <inheritdoc/>
    public IReadOnlyList<EffortEntrySnapshot> GetEffortHistory(string agent) => HasEffortEntries
        ? Query(EFFORT_COLUMNS + " WHERE agent=$0 ORDER BY seq", ReadEffortEntry, agent) : [];

    /// <inheritdoc/>
    public EffortEntrySnapshot AddEffortEntry(EffortEntrySnapshot entry)
    {
        // 1. 沿用既有布局编号，首次建表与业务写入一同提交或回滚。
        if (!HasEffortEntries) Execute(HubSchema.EFFORT_ENTRIES);

        // 2. 序号由数据库分配，配置、请求和人工回报分别保留。
        var sequence = Query("""
            INSERT INTO effort_entries(agent,operation,actor,effort,task,task_version,org_version,
                                       session,basis,observation,evidence,happened)
            VALUES($0,$1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11) RETURNING seq
            """, row => row.GetInt64(0), entry.Agent, entry.Operation, entry.Actor, entry.Effort, entry.Task,
            entry.TaskVersion, entry.OrganizationVersion, entry.Session, entry.Basis,
            entry.Observation, entry.Evidence, entry.At).Single();
        return entry with { Sequence = sequence };
    }

    #endregion
}
