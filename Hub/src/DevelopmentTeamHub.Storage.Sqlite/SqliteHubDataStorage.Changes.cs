using DevelopmentTeamHub.Core;
using Microsoft.Data.Sqlite;

namespace DevelopmentTeamHub.Storage.Sqlite;

/// <summary>同一工作空间事务内的参数化持久化实现。</summary>
public sealed partial class SqliteHubDataStorage
{
    #region 消费进度

    /// <inheritdoc/>
    public void AppendChange(string agent, ChangeSnapshot change, bool signal) =>
        Execute("INSERT INTO changes(agent,sender,kind,ref,summary,happened,pending) VALUES($0,$1,$2,$3,$4,$5,$6)",
            agent, change.From, change.Kind, change.Reference, change.Summary, change.At, signal);

    /// <inheritdoc/>
    public long GetCursor(string agent) =>
        Query("SELECT confirmed FROM agents WHERE id=$0", row => row.GetInt64(0), agent).Single();

    /// <inheritdoc/>
    public void ConfirmCursor(string agent, long through)
    {
        // 1. 只接受此成员时间线上存在的序号，旧确认不能覆盖其他进程推进的游标。
        if (Execute("""
            UPDATE agents SET confirmed=max(confirmed,$0) WHERE id=$1
            AND ($0=0 OR EXISTS(SELECT 1 FROM changes WHERE agent=$1 AND seq=$0))
            """, through, agent) != 1) throw new HubException("invalid_cursor", "游标不属于当前收件人。");
        // 2. 已实际获取并确认的变化无需重复提醒，不等价于已读或接手。
        Execute("UPDATE changes SET pending=0 WHERE agent=$0 AND seq<=$1 AND pending=1", agent, through);
    }

    /// <inheritdoc/>
    public IReadOnlyList<ChangeSnapshot> GetChanges(string agent, long after, int? limit) =>
        Query("""
            SELECT seq,sender,kind,ref,summary,happened FROM changes
            WHERE agent=$0 AND seq>$1 ORDER BY seq LIMIT $2
            """, row => new ChangeSnapshot(row.GetInt64(0), row.GetString(1), row.GetString(2),
                row.GetString(3), row.GetString(4), row.GetString(5)), agent, after, limit ?? -1);

    #endregion

    #region 待通知清单

    /// <inheritdoc/>
    public IReadOnlyList<NotificationSnapshot> GetPending(string sender) =>
        Query("""
            SELECT c.agent,s.session,max(c.seq),count(*) FROM changes c
            LEFT JOIN sessions s ON s.agent=c.agent AND s.ended IS NULL
            WHERE c.sender=$0 AND c.pending=1 GROUP BY c.agent,s.session ORDER BY c.agent
            """, row => new NotificationSnapshot(row.GetString(0), Text(row, 1), row.GetInt64(2), row.GetInt64(3)), sender);

    /// <inheritdoc/>
    public int MarkNotified(string sender, string recipient, long through) =>
        Execute("""
            UPDATE changes SET pending=0 WHERE sender=$0 AND agent=$1 AND seq<=$2 AND pending=1
            AND EXISTS(SELECT 1 FROM changes WHERE sender=$0 AND agent=$1 AND seq=$2)
            """, sender, recipient, through);

    /// <inheritdoc/>
    public void ResolveSignals(string category, string reference, string? agent) =>
        Execute("""
            UPDATE changes SET pending=0 WHERE pending=1 AND substr(kind,1,length($0))=$0
            AND ref=$1 AND ($2 IS NULL OR agent=$2)
            """, category, reference, agent);

    #endregion

    #region 写入去重

    /// <inheritdoc/>
    public RequestSnapshot? GetRequest(string agent, string key) =>
        Query("SELECT fingerprint,result FROM requests WHERE agent=$0 AND token=$1",
            row => new RequestSnapshot(row.GetString(0), row.GetString(1)), agent, key).SingleOrDefault();

    /// <inheritdoc/>
    public void AddRequest(string agent, string key, RequestSnapshot request) =>
        Execute("INSERT INTO requests(agent,token,fingerprint,result) VALUES($0,$1,$2,$3)",
            agent, key, request.Fingerprint, request.ResultJson);

    #endregion
}
