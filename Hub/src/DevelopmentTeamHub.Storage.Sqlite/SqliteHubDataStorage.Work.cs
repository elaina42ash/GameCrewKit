using DevelopmentTeamHub.Core;
using Microsoft.Data.Sqlite;

namespace DevelopmentTeamHub.Storage.Sqlite;

/// <summary>同一工作空间事务内的参数化持久化实现。</summary>
public sealed partial class SqliteHubDataStorage
{
    #region 工作及版本

    // 避免将物理列顺序作为快照契约。
    private const string WORK = "SELECT id,title,creator,owner,reviewer,state,version,artifact,revision,note FROM tasks";

    /// <summary>读取一个工作项版本。</summary>
    /// <param name="row">当前行。</param>
    /// <returns>与读取器分离的快照。</returns>
    private static WorkItemSnapshot Work(SqliteDataReader row) =>
        new(row.GetString(0), row.GetString(1), row.GetString(2), row.GetString(3), row.GetString(4),
            row.GetString(5), row.GetInt64(6), Text(row, 7), Text(row, 8), Text(row, 9));

    /// <inheritdoc/>
    public WorkItemSnapshot? GetTask(string id) => Query(WORK + " WHERE id=$0", Work, id).SingleOrDefault();

    /// <inheritdoc/>
    public IReadOnlyList<WorkItemSnapshot> GetTasks() => Query(WORK + " ORDER BY rowid", Work);

    /// <inheritdoc/>
    public IReadOnlyList<string> GetDependencies(string id) =>
        Query("SELECT prerequisite FROM dependencies WHERE task=$0 ORDER BY prerequisite", row => row.GetString(0), id);

    /// <inheritdoc/>
    public IReadOnlyList<WorkItemSnapshot> GetDependents(string id) =>
        Query(WORK + " WHERE id IN (SELECT task FROM dependencies WHERE prerequisite=$0) ORDER BY id", Work, id);

    /// <inheritdoc/>
    public IReadOnlyList<WorkStepSnapshot> GetSteps(string id) =>
        Query("""
            SELECT version,actor,operation,state,owner,artifact,revision,note,happened
            FROM steps WHERE task=$0 ORDER BY version
            """, row => new WorkStepSnapshot(row.GetInt64(0), row.GetString(1), row.GetString(2), row.GetString(3),
                row.GetString(4), Text(row, 5), Text(row, 6), Text(row, 7), row.GetString(8)), id);

    /// <inheritdoc/>
    public void SaveTask(WorkItemSnapshot item, IReadOnlyList<string>? prerequisites, string actor, string operation, string at)
    {
        // 1. 新建时一次登记所有依赖。后续操作必须消费紧邻的前一版本。
        if (prerequisites is not null)
        {
            Execute("INSERT INTO tasks(id,title,creator,owner,reviewer,state,version,note) VALUES($0,$1,$2,$3,$4,$5,$6,$7)",
                item.Id, item.Title, item.Creator, item.Owner, item.Reviewer, item.State, item.Version, item.Note);
            foreach (var prerequisite in prerequisites)
                Execute("INSERT INTO dependencies(task,prerequisite) VALUES($0,$1)", item.Id, prerequisite);
        }
        else if (Execute("""
            UPDATE tasks SET owner=$0,state=$1,version=$2,artifact=$3,revision=$4,note=$5,reviewer=$8
            WHERE id=$6 AND version=$7
            """, item.Owner, item.State, item.Version, item.Artifact, item.Revision, item.Note, item.Id, item.Version - 1, item.Reviewer) != 1)
            throw new HubException("stale_task", "工作已变化，请重新读取。");

        // 2. 每次交接、退回、变更和通过的依据均与当前版本一起提交。
        Execute("""
            INSERT INTO steps(task,version,actor,operation,state,owner,artifact,revision,note,happened)
            VALUES($0,$1,$2,$3,$4,$5,$6,$7,$8,$9)
            """, item.Id, item.Version, actor, operation, item.State, item.Owner, item.Artifact, item.Revision, item.Note, at);
    }

    #endregion

    #region 成果与订阅

    // 成果按明确版本查阅，不按字符串排序推断先后。
    private const string ARTIFACTS = "SELECT id,revision,location,digest,author,note,created FROM artifacts";

    /// <summary>构造保留原始引用及作者的版本信息。</summary>
    /// <param name="row">当前行。</param>
    /// <returns>成果快照。</returns>
    private static ArtifactSnapshot Artifact(SqliteDataReader row) =>
        new(row.GetString(0), row.GetString(1), row.GetString(2), Text(row, 3), row.GetString(4), Text(row, 5), row.GetString(6));

    /// <inheritdoc/>
    public ArtifactSnapshot? GetArtifact(string id, string? revision) =>
        Query(ARTIFACTS + " WHERE id=$0 AND ($1 IS NULL OR revision=$1) ORDER BY seq DESC LIMIT 1", Artifact, id, revision).SingleOrDefault();

    /// <inheritdoc/>
    public IReadOnlyList<ArtifactSnapshot> GetArtifacts(string? id) =>
        Query(ARTIFACTS + " WHERE ($0 IS NULL OR id=$0) ORDER BY seq DESC", Artifact, id);

    /// <inheritdoc/>
    public void AddArtifact(ArtifactSnapshot artifact) => Execute("""
        INSERT INTO artifacts(id,revision,location,digest,author,note,created) VALUES($0,$1,$2,$3,$4,$5,$6)
        """, artifact.Id, artifact.Revision, artifact.Location, artifact.Digest, artifact.Author, artifact.Note, artifact.CreatedAt);

    /// <inheritdoc/>
    public void SetSubscription(string agent, string artifact, bool enabled)
    {
        // 1. 重复订阅同一项不生成额外投递。
        if (enabled) Execute("INSERT INTO subscriptions(agent,artifact) VALUES($0,$1) ON CONFLICT DO NOTHING", agent, artifact);
        else Execute("DELETE FROM subscriptions WHERE agent=$0 AND artifact=$1", agent, artifact);
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> GetSubscribers(string artifact) =>
        Query("SELECT agent FROM subscriptions WHERE artifact=$0 ORDER BY agent", row => row.GetString(0), artifact);

    /// <inheritdoc/>
    public IReadOnlyList<string> GetSubscriptions(string agent) =>
        Query("SELECT artifact FROM subscriptions WHERE agent=$0 ORDER BY artifact", row => row.GetString(0), agent);

    #endregion
}
