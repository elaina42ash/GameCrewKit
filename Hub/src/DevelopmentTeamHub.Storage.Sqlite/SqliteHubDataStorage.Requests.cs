using DevelopmentTeamHub.Core;
using Microsoft.Data.Sqlite;

namespace DevelopmentTeamHub.Storage.Sqlite;

/// <summary>协作请求的当前状态、原始依据和逐版裁定记录。</summary>
public sealed partial class SqliteHubDataStorage
{
    // 旧程序在自由空间完成任务时不会写请求表，因此完成状态由实际关联任务推导。
    private const string WORK_REQUESTS = """
        SELECT r.id,r.author,r.contact,r.title,r.evidence,r.decider,
               CASE WHEN t.state='done' THEN 'fulfilled' ELSE r.state END,r.version,r.task,r.note,r.created
        FROM work_requests r LEFT JOIN tasks t ON r.task=t.id
        """;

    /// <inheritdoc/>
    public bool HasWorkRequests => Organization is not null ||
        Query("SELECT 1 FROM sqlite_master WHERE type='table' AND name='work_requests'", row => row.GetInt32(0)).Count != 0;

    /// <summary>映射当前决定和未改变的原件。</summary>
    /// <param name="row">请求与关联任务的连接行。</param>
    /// <returns>本次读取时点的请求。</returns>
    private static WorkRequestSnapshot WorkRequest(SqliteDataReader row) =>
        new(row.GetString(0), row.GetString(1), row.GetString(2), row.GetString(3), Text(row, 4),
            row.GetString(5), row.GetString(6), row.GetInt64(7), Text(row, 8), Text(row, 9), row.GetString(10));

    /// <inheritdoc/>
    public WorkRequestSnapshot? GetWorkRequest(string id) => HasWorkRequests
        ? Query(WORK_REQUESTS + " WHERE r.id=$0", WorkRequest, id).SingleOrDefault() : null;

    /// <inheritdoc/>
    public WorkRequestSnapshot? GetTaskRequest(string task) => HasWorkRequests
        ? Query(WORK_REQUESTS + " WHERE r.task=$0", WorkRequest, task).SingleOrDefault() : null;

    /// <inheritdoc/>
    public IReadOnlyList<WorkRequestSnapshot> GetWorkRequests() => HasWorkRequests
        ? Query(WORK_REQUESTS + " ORDER BY r.rowid", WorkRequest) : [];

    /// <inheritdoc/>
    public IReadOnlyList<WorkRequestStepSnapshot> GetWorkRequestSteps(string id) => HasWorkRequests
        ? Query("""
            SELECT version,actor,operation,decider,contact,note,happened FROM request_steps
            WHERE request=$0 ORDER BY version
            """, row => new WorkRequestStepSnapshot(row.GetInt64(0), row.GetString(1), row.GetString(2),
                row.GetString(3), row.GetString(4), Text(row, 5), row.GetString(6)), id) : [];

    /// <inheritdoc/>
    public void SaveWorkRequest(WorkRequestSnapshot request, WorkRequestStepSnapshot step)
    {
        // 1. 只有用户在自由空间第一次主动提出请求才补充独立表，不改变基础格式及原表。
        if (request.Version == 1)
        {
            if (!HasWorkRequests) Execute(HubSchema.WORK_REQUESTS);
            Execute("""
                INSERT INTO work_requests(id,author,contact,title,evidence,decider,state,version,task,note,created)
                VALUES($0,$1,$2,$3,$4,$5,$6,$7,$8,$9,$10)
                """, request.Id, request.Author, request.Contact, request.Title, request.Evidence, request.Decider,
                request.State, request.Version, request.Task, request.Note, request.CreatedAt);
        }
        else if (Execute("""
            UPDATE work_requests SET contact=$0,decider=$1,state=$2,version=$3,task=$4,note=$5
            WHERE id=$6 AND version=$7
            """, request.Contact, request.Decider, request.State, request.Version, request.Task, request.Note,
            request.Id, request.Version - 1) != 1)
            throw new HubException("stale_request", "请求已变化，请重新读取。");

        // 2. 追加记录与建单或转交一并提交，失败时不留下半条决定。
        Execute("""
            INSERT INTO request_steps(request,version,actor,operation,decider,contact,note,happened)
            VALUES($0,$1,$2,$3,$4,$5,$6,$7)
            """, request.Id, step.Version, step.Actor, step.Operation, step.Decider, step.Contact, step.Note, step.At);
    }
}
