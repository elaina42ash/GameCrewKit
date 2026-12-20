using DevelopmentTeamHub.Core;
using Microsoft.Data.Sqlite;

namespace DevelopmentTeamHub.Storage.Sqlite;

/// <summary>同一工作空间事务内的参数化持久化实现。</summary>
public sealed partial class SqliteHubDataStorage
{
    #region 成员与现任会话

    // 所有身份反查只使用当前绑定，不会把停写线程作为新通知的目的地。
    private const string AGENTS = """
        SELECT a.id,a.name,a.team,a.role,s.session FROM agents a
        LEFT JOIN sessions s ON s.agent=a.id AND s.ended IS NULL
        """;

    /// <summary>映射成员与可选的当前绑定。</summary>
    /// <param name="row">名册行。</param>
    /// <returns>独立快照。</returns>
    private static AgentSnapshot Member(SqliteDataReader row) =>
        new(row.GetString(0), row.GetString(1), Text(row, 2), Text(row, 3), Text(row, 4));

    /// <inheritdoc/>
    public AgentSnapshot? GetMember(string id) => Query(AGENTS + " WHERE a.id=$0", Member, id).SingleOrDefault();

    /// <inheritdoc/>
    public AgentSnapshot? FindSession(string session) => Query(AGENTS + " WHERE s.session=$0", Member, session).SingleOrDefault();

    /// <inheritdoc/>
    public IReadOnlyList<AgentSnapshot> GetMembers() => Query(AGENTS + " ORDER BY a.id", Member);

    /// <inheritdoc/>
    public void AddMember(AgentSnapshot agent, string at)
    {
        // 1. 名册与会话一并写入，注册失败时全部回滚。
        Execute("INSERT INTO agents(id,name,team,role) VALUES($0,$1,$2,$3)", agent.Id, agent.Name, agent.Team, agent.Role);
        ChangeSession(agent.Id, null, agent.Session, at);
    }

    /// <inheritdoc/>
    public void ChangeSession(string agent, string? previous, string? current, string at)
    {
        // 1. 消费指定旧会话，保留原始绑定和失效时点。
        if (previous is not null && Execute("UPDATE sessions SET ended=$0 WHERE agent=$1 AND session=$2 AND ended IS NULL",
            at, agent, previous) != 1)
            throw new HubException("stale_session", "旧绑定已变化，请重新核对名册。");
        // 2. 只有在存在新承接线程时才追加生效记录。
        if (current is not null) Execute("INSERT INTO sessions(agent,session,started) VALUES($0,$1,$2)", agent, current, at);
    }

    #endregion

    #region 正文、历史和回执

    /// <inheritdoc/>
    public void AddLetter(MessageSnapshot message, IReadOnlyList<string> recipients)
    {
        // 1. 一封信只持久化一次正文，回执的主键由消息和成员共同组成。
        Execute("INSERT INTO messages(id,sender,subject,body,parent,created) VALUES($0,$1,$2,$3,$4,$5)",
            message.Id, message.Sender, message.Subject, message.Body, message.ReplyTo, message.CreatedAt);
        foreach (var agent in recipients)
            Execute("INSERT INTO receipts(message,agent) VALUES($0,$1)", message.Id, agent);
    }

    /// <inheritdoc/>
    public LetterSnapshot? GetLetter(string viewer, string id) => ReadLetters(viewer, id, true, false, null, 0).SingleOrDefault();

    /// <inheritdoc/>
    public IReadOnlyList<LetterSnapshot> GetLetters(string viewer, bool history, bool unread, int? limit, int offset) =>
        ReadLetters(viewer, null, history, unread, limit, offset);

    /// <summary>先取可见正文页再连接回执，避免一对多收件占用多个分页位置。</summary>
    /// <param name="viewer">当前成员。</param>
    /// <param name="id">可选的单封查询。</param>
    /// <param name="history">是否含发件。</param>
    /// <param name="unread">是否只含未读。</param>
    /// <param name="limit">页面大小。</param>
    /// <param name="offset">页内起点。</param>
    /// <returns>正文及对当前成员可见的回执。</returns>
    private IReadOnlyList<LetterSnapshot> ReadLetters(string viewer, string? id, bool history, bool unread, int? limit, int offset)
    {
        // 1. 发件人可核对所有回执，收件人看不到其他人的处理进度。
        var rows = Query("""
            WITH page AS (
                SELECT m.* FROM messages m
                LEFT JOIN receipts mine ON mine.message=m.id AND mine.agent=$0
                WHERE ($1 IS NULL OR m.id=$1)
                  AND (mine.agent IS NOT NULL OR ($2 AND m.sender=$0))
                  AND (NOT $3 OR (mine.agent IS NOT NULL AND mine.seen IS NULL))
                ORDER BY m.seq DESC LIMIT $4 OFFSET $5
            )
            SELECT p.id,p.sender,p.subject,p.body,p.parent,p.created,r.agent,r.seen,r.accepted,
                   EXISTS(SELECT 1 FROM changes c WHERE c.agent=r.agent AND c.ref=p.id AND c.kind='message.copy')
            FROM page p JOIN receipts r ON r.message=p.id AND (p.sender=$0 OR r.agent=$0)
            ORDER BY p.seq DESC,r.agent
            """, row => (
                Message: new MessageSnapshot(row.GetString(0), row.GetString(1), row.GetString(2), row.GetString(3), Text(row, 4), row.GetString(5)),
                Receipt: new ReceiptSnapshot(row.GetString(6), Text(row, 7), Text(row, 8), row.GetBoolean(9))),
            viewer, id, history, unread, limit ?? -1, offset);
        // 2. 仍按正文顺序输出，不重复拼接给不同成员的文本。
        return rows.GroupBy(entry => entry.Message.Id).Select(group => new LetterSnapshot(
            group.First().Message, group.Select(entry => entry.Receipt).ToList().AsReadOnly())).ToList().AsReadOnly();
    }

    /// <inheritdoc/>
    public (int Direct, int Copies, int Publications) GetAttentionCounts(string agent)
    {
        // 1. 与收件箱沿用同一抄送判据，汇总时不加载任何信件正文。
        var counts = Query("""
            SELECT count(*),count(c.seq) FROM receipts r
            LEFT JOIN changes c ON c.agent=r.agent AND c.ref=r.message AND c.kind='message.copy'
            WHERE r.agent=$0 AND r.seen IS NULL
            """, row => (Total: row.GetInt32(0), Copies: row.GetInt32(1)), agent).Single();
        // 2. 成果通知以个人确认进度为界，与主送和抄送的已读状态相互独立。
        var publications = Query("""
            SELECT count(*) FROM changes WHERE agent=$0 AND seq>$1 AND kind='artifact.published'
            """, row => row.GetInt32(0), agent, GetCursor(agent)).Single();
        return (counts.Total - counts.Copies, counts.Copies, publications);
    }

    /// <inheritdoc/>
    public ReceiptSnapshot MarkLetter(string viewer, string id, bool accept, string at) =>
        Query("""
            UPDATE receipts SET seen=coalesce(seen,$0),accepted=CASE WHEN $1 THEN coalesce(accepted,$0) ELSE accepted END
            WHERE agent=$2 AND message=$3 RETURNING agent,seen,accepted
                ,EXISTS(SELECT 1 FROM changes c WHERE c.agent=$2 AND c.ref=$3 AND c.kind='message.copy')
            """, row => new ReceiptSnapshot(row.GetString(0), Text(row, 1), Text(row, 2), row.GetBoolean(3)),
            at, accept, viewer, id).SingleOrDefault() ?? throw new HubException("missing_message", "收件箱中没有该消息。");

    #endregion
}
