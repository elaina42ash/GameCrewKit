using DevelopmentTeamHub.Core;
using Microsoft.Data.Sqlite;

namespace DevelopmentTeamHub.Storage.Sqlite;

/// <summary>在当前事务内保存任职、直联依据和管理历史。</summary>
public sealed partial class SqliteHubDataStorage
{
    #region 任职和邀请

    // 读取整张组织与单人任职时使用完全相同的列。
    private const string POSITIONS = "SELECT agent,manager,leads,retired,next_session FROM positions";

    /// <summary>将当前行分离为任职快照。</summary>
    /// <param name="row">按任职列顺序排列的行。</param>
    /// <returns>保留已结束任职标志的记录。</returns>
    private static PositionSnapshot Position(SqliteDataReader row) =>
        new(row.GetString(0), Text(row, 1), row.GetBoolean(2), row.GetBoolean(3), Text(row, 4));

    /// <inheritdoc/>
    public PositionSnapshot? GetPosition(string agent) =>
        Query(POSITIONS + " WHERE agent=$0", Position, agent).SingleOrDefault();

    /// <inheritdoc/>
    public IReadOnlyList<PositionSnapshot> GetPositions() => Query(POSITIONS + " ORDER BY agent", Position);

    /// <inheritdoc/>
    public void SavePosition(PositionSnapshot position) =>
        Execute("""
            INSERT INTO positions(agent,manager,leads,retired,next_session) VALUES($0,$1,$2,$3,$4)
            ON CONFLICT(agent) DO UPDATE SET manager=$1,leads=$2,retired=$3,next_session=$4
            """, position.Agent, position.Manager, position.IsManager, position.IsRetired, position.NextSession);

    /// <inheritdoc/>
    public void UpdateProfile(string agent, string name, string? team, string? role) =>
        Execute("UPDATE agents SET name=$1,team=$2,role=$3 WHERE id=$0", agent, name, team, role);

    /// <inheritdoc/>
    public IReadOnlyList<InvitationSnapshot> GetInvitations() =>
        Query("SELECT agent,manager,leads,session FROM invitations ORDER BY agent",
            row => new InvitationSnapshot(row.GetString(0), row.GetString(1), row.GetBoolean(2), row.GetString(3)));

    /// <inheritdoc/>
    public void AddInvitation(InvitationSnapshot invitation) =>
        Execute("INSERT INTO invitations(agent,manager,leads,session) VALUES($0,$1,$2,$3)",
            invitation.Agent, invitation.Manager, invitation.IsManager, invitation.Session);

    /// <inheritdoc/>
    public void RemoveInvitation(string agent) => Execute("DELETE FROM invitations WHERE agent=$0", agent);

    /// <inheritdoc/>
    public long GetOrganizationVersion() =>
        Query("SELECT coalesce(max(version),0) FROM org_steps", row => row.GetInt64(0)).Single();

    /// <inheritdoc/>
    public void AddOrganizationStep(OrganizationStepSnapshot step) =>
        Execute("INSERT INTO org_steps(version,actor,operation,member,target,note,happened) VALUES($0,$1,$2,$3,$4,$5,$6)",
            step.Version, step.Actor, step.Operation, step.Member, step.Target, step.Note, step.At);

    /// <inheritdoc/>
    public IReadOnlyList<OrganizationStepSnapshot> GetOrganizationSteps() =>
        Query("SELECT version,actor,operation,member,target,note,happened FROM org_steps ORDER BY version",
            row => new OrganizationStepSnapshot(row.GetInt64(0), row.GetString(1), row.GetString(2),
                row.GetString(3), Text(row, 4), row.GetString(5), row.GetString(6)));

    #endregion

    #region 任务交接说明

    /// <inheritdoc/>
    public void AddWorkTransfer(WorkTransferSnapshot transfer) =>
        Execute("""
            INSERT INTO work_transfers(task,version,previous_owner,owner,previous_reviewer,reviewer,reason)
            VALUES($0,$1,$2,$3,$4,$5,$6)
            """, transfer.Task, transfer.Version, transfer.PreviousOwner, transfer.Owner, transfer.PreviousReviewer,
            transfer.Reviewer, transfer.Reason);

    /// <inheritdoc/>
    public IReadOnlyList<WorkTransferSnapshot> GetWorkTransfers(string task) =>
        Query("""
            SELECT task,version,previous_owner,owner,previous_reviewer,reviewer,reason FROM work_transfers
            WHERE task=$0 ORDER BY version
            """, row => new WorkTransferSnapshot(row.GetString(0), row.GetInt64(1), row.GetString(2),
                row.GetString(3), row.GetString(4), row.GetString(5), row.GetString(6)), task);

    #endregion

    #region 限定直联

    // 读取持久化状态，时间有效性由业务层统一判断。
    private const string GRANTS = """
        SELECT id,first_agent,second_agent,task,scope,until_at,issuer,approver,state,version,note,happened FROM contact_grants
        """;

    /// <summary>读取双方、会签者及授权版本。</summary>
    /// <param name="row">授权记录。</param>
    /// <returns>当前数据库内保存的授权快照。</returns>
    private static ContactGrantSnapshot Grant(SqliteDataReader row) =>
        new(row.GetString(0), row.GetString(1), row.GetString(2), row.GetString(3), row.GetString(4),
            Text(row, 5), row.GetString(6), Text(row, 7), row.GetString(8), row.GetInt64(9), Text(row, 10), row.GetString(11));

    /// <inheritdoc/>
    public ContactGrantSnapshot? GetGrant(string id) =>
        Query(GRANTS + " WHERE id=$0", Grant, id).SingleOrDefault();

    /// <inheritdoc/>
    public IReadOnlyList<ContactGrantSnapshot> GetGrants() => Query(GRANTS + " ORDER BY rowid", Grant);

    /// <inheritdoc/>
    public void SaveGrant(ContactGrantSnapshot grant)
    {
        // 1. 授权对象和用途一经提出即固定，更换范围时另开新授权。
        if (grant.Version == 1)
            Execute("""
                INSERT INTO contact_grants(id,first_agent,second_agent,task,scope,until_at,issuer,approver,state,version,note,happened)
                VALUES($0,$1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)
                """, grant.Id, grant.First, grant.Second, grant.Task, grant.Scope, grant.Until,
                grant.Issuer, grant.Approver, grant.State, grant.Version, grant.Note, grant.At);
        // 2. 迟到的批准不能复活已经撤销的约定。
        else if (Execute("""
            UPDATE contact_grants SET state=$0,version=$1,note=$2,happened=$3 WHERE id=$4 AND version=$5
            """, grant.State, grant.Version, grant.Note, grant.At, grant.Id, grant.Version - 1) != 1)
            throw new HubException("stale_grant", "直联安排已变化，请重新核对。");
    }

    /// <inheritdoc/>
    public void AddContact(string message, string? grant, string? inspector) =>
        Execute("INSERT INTO message_contacts(message,grant_id,inspector) VALUES($0,$1,$2)", message, grant, inspector);

    /// <inheritdoc/>
    public (string? Grant, string? Inspector) GetContact(string message) =>
        Query("SELECT grant_id,inspector FROM message_contacts WHERE message=$0",
            row => (Text(row, 0), Text(row, 1)), message).SingleOrDefault();

    /// <inheritdoc/>
    public void ResolveGrantSignals(string grant) =>
        Execute("""
            UPDATE changes SET pending=0 WHERE pending=1 AND kind='message.received'
            AND ref IN (SELECT message FROM message_contacts WHERE grant_id=$0)
            """, grant);

    /// <inheritdoc/>
    public IReadOnlyList<SignalSnapshot> GetSignals() =>
        Query("""
            SELECT c.seq,c.sender,c.agent,c.kind,c.ref,m.grant_id,m.inspector FROM changes c
            LEFT JOIN message_contacts m ON c.kind='message.received' AND m.message=c.ref
            WHERE c.pending=1 ORDER BY c.seq
            """, row => new SignalSnapshot(row.GetInt64(0), row.GetString(1), row.GetString(2),
                row.GetString(3), row.GetString(4), Text(row, 5), Text(row, 6)));

    /// <inheritdoc/>
    public int ResolveSignal(long sequence) =>
        Execute("UPDATE changes SET pending=0 WHERE seq=$0 AND pending=1", sequence);

    #endregion
}
