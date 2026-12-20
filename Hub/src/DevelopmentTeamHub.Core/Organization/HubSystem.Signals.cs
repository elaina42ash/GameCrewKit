namespace DevelopmentTeamHub.Core;

/// <summary>管理空间中区分变化来源与可以发出下一次宿主提醒的人。</summary>
public sealed partial class HubSystem
{
    /// <summary>查询本人可以处理的提醒。已有的自由空间沿用原收发人合并规则。</summary>
    /// <returns>每位目标成员的当前会话、最高序号及覆盖条数。</returns>
    public IReadOnlyList<NotificationSnapshot> Pending()
    {
        // 1. 转达只针对需要对方查看待办的短提示，不转移发起人或向主管复制私信。
        var actor = Identify().Id;
        if (!IsManaged) return storage.GetPending(actor);
        return RoutedSignals(actor).GroupBy(s => s.Recipient, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new NotificationSnapshot(group.Key, RequireMember(group.Key).Session,
                group.Max(s => s.Sequence), group.LongCount())).ToList().AsReadOnly();
    }

    /// <summary>以当前关系重新判断每条待提醒的转达方。过期消息仍能查阅，不再提示主动直联。</summary>
    /// <param name="actor">需要查询提醒的成员。</param>
    /// <returns>当前允许此成员转达的变化。</returns>
    private IEnumerable<SignalSnapshot> RoutedSignals(string actor)
    {
        // 1. 同一事务内一次建立任职和有效授权索引，避免逐条读取信件。
        var positions = Organization.GetPositions().Where(p => !p.IsRetired).ToDictionary(p => p.Agent, StringComparer.Ordinal);
        var rules = new ReportingRules(positions.Values);
        var grants = GetContactGrants().ToDictionary(g => g.Id, StringComparer.Ordinal);
        foreach (var signal in Organization.GetSignals())
        {
            if (!positions.TryGetValue(signal.Recipient, out var target)) continue;
            if (signal.Kind == "grant.pending" &&
                (!grants.TryGetValue(signal.Reference, out var meeting) || meeting.State != "pending")) continue;

            // 2. 原信只能由当前有权的发件人直接提醒，过期或调组后不可借提醒继续通信。
            var direct = positions.TryGetValue(signal.Sender, out var sender) && ReportingRules.CanCommunicate(sender, target);
            if (signal.Kind == "message.received")
            {
                if (signal.Grant is not null)
                    direct = grants.TryGetValue(signal.Grant, out var grant) && grant.State == "active";
                if (signal.Inspector is not null)
                    direct = rules.IsAbove(signal.Inspector, signal.Inspector == signal.Sender ? target.Agent : signal.Sender);
                if (direct && signal.Sender == actor) yield return signal;
                continue;
            }

            // 3. 任务解锁等系统事实已交给实际接收人。无直联时由接收方主管提示，收件人自己查原件。
            if (ReportingRules.ReminderOwner(sender, target) == actor) yield return signal;
        }
    }
}
