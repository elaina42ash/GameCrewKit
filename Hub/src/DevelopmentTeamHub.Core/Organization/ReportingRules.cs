namespace DevelopmentTeamHub.Core;

/// <summary>对一次事务已读取的任职关系作纯判断，不依赖岗位名称、部门字符串或线程标题。</summary>
/// <remarks>每个在岗成员只有一个上级。沿父关系向上查找，所需步数随实际层数增长。</remarks>
internal sealed class ReportingRules
{
    // 调用方传入的快照已脱离持久化状态，按稳定代号精确匹配。
    private readonly Dictionary<string, PositionSnapshot> positions;

    /// <summary>构造一次组织判断使用的索引。</summary>
    /// <param name="current">当前组织的任职快照。</param>
    internal ReportingRules(IEnumerable<PositionSnapshot> current) =>
        positions = current.Where(p => !p.IsRetired).ToDictionary(p => p.Agent, StringComparer.Ordinal);

    /// <summary>查询是否为任意层级的上级，不包含本人。</summary>
    /// <param name="superior">拟检查或统筹的负责人。</param>
    /// <param name="member">被检查成员。</param>
    /// <returns>本人沿有效管理链能到达该上级时为真。</returns>
    internal bool IsAbove(string superior, string member)
    {
        // 1. 组织写入时禁止成环。读入损坏关系时也不能无限遍历。
        var cursor = member;
        for (var depth = 0; depth < positions.Count; depth++)
        {
            if (!positions.TryGetValue(cursor, out var current) || current.Manager is null) return false;
            if (current.Manager == superior) return true;
            cursor = current.Manager;
        }
        return false;
    }

    /// <summary>判断本人是否就是目标负责人或有权统筹其所在层级。</summary>
    /// <param name="actor">发起人编号。</param>
    /// <param name="manager">目标负责人编号。</param>
    /// <returns>在该负责人管理范围内时为真。</returns>
    internal bool Covers(string actor, string manager) => actor == manager || IsAbove(actor, manager);

    /// <summary>找出可以转达系统待办的人。成员由其主管提醒，跨级汇报顶层时由来源主管协调。</summary>
    /// <param name="sender">变化来源，原任职已经结束时为空。</param>
    /// <param name="target">本次需要行动的接收人。</param>
    /// <returns>提醒人代号。没有仍在任的提醒人时只能由接收方查收。</returns>
    internal static string? ReminderOwner(PositionSnapshot? sender, PositionSnapshot target) =>
        sender is { IsRetired: false } && CanCommunicate(sender, target) ? sender.Agent : target.Manager ?? sender?.Manager;

    /// <summary>判断两人能否使用日常通信渠道。越级检查和临时直联另行核对。</summary>
    /// <param name="sender">发起人。</param>
    /// <param name="target">主送或抄送成员。</param>
    /// <returns>直属关系、本人或两位在岗负责人之间可以直接沟通。</returns>
    internal static bool CanCommunicate(PositionSnapshot sender, PositionSnapshot target) =>
        sender.Agent == target.Agent || sender.Manager == target.Agent || target.Manager == sender.Agent ||
        (sender.IsManager && target.IsManager);
}
