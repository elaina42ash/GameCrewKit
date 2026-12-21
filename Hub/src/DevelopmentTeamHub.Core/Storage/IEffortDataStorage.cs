namespace DevelopmentTeamHub.Core;

/// <summary>同一工作空间事务中的推理强度流水。只保存事实，当前权限和配置由 HubSystem 核对。</summary>
public interface IEffortDataStorage
{
    /// <summary>读取指定范围内最后一次配置，包括清除记录。调度与回报不能覆盖配置。</summary>
    /// <param name="agent">成员代号。</param>
    /// <param name="task">工作编号，为空时读取常规配置。</param>
    /// <returns>最后一次决定，没有记录时为空。</returns>
    EffortEntrySnapshot? GetEffortSetting(string agent, string? task);

    /// <summary>按流水号查找核对所指向的原始请求。</summary>
    /// <param name="sequence">空间内强度流水号。</param>
    /// <returns>对应记录，不存在时为空。</returns>
    EffortEntrySnapshot? GetEffortEntry(long sequence);

    /// <summary>读取成员的配置、调度和回报历史。</summary>
    /// <param name="agent">目标成员代号。</param>
    /// <returns>按流水号排序的只读记录。</returns>
    IReadOnlyList<EffortEntrySnapshot> GetEffortHistory(string agent);

    /// <summary>向当前写事务追加一笔强度流水。</summary>
    /// <param name="entry">由业务层核对后的记录。</param>
    /// <returns>获得独立流水号的记录，事务提交后生效。</returns>
    EffortEntrySnapshot AddEffortEntry(EffortEntrySnapshot entry);
}
