namespace DevelopmentTeamHub.Storage.Sqlite;

/// <summary>工作空间首个存储布局。创建与版本登记处在同一个写事务中。</summary>
internal static class HubSchema
{
    // 存储格式编号仅用于识别可读布局，和产品发布节奏无关。
    internal const int FORMAT = 1;
    // 管理空间在旧客户端可读布局之外，避免旧写入路径忽略组织决定。
    internal const int MANAGED_FORMAT = 2;

    // 首次写入强度流水时建立。prepare 早于加入名册，故目标代号不能依赖已存在的成员行。
    internal const string EFFORT_ENTRIES = """
        CREATE TABLE effort_entries (
            seq INTEGER PRIMARY KEY, agent TEXT NOT NULL, operation TEXT NOT NULL, actor TEXT REFERENCES agents(id),
            effort TEXT CHECK(effort IN ('low','medium','high','xhigh','max')),
            task TEXT REFERENCES tasks(id), task_version INTEGER, org_version INTEGER NOT NULL,
            session TEXT, basis INTEGER REFERENCES effort_entries(seq), observation TEXT, evidence TEXT, happened TEXT NOT NULL
        );
        CREATE INDEX effort_settings ON effort_entries(agent,task,seq)
            WHERE operation IN ('producer','member','task');
        CREATE INDEX effort_history ON effort_entries(agent,seq);
        """;

    // 自由空间首次主动使用工作请求时按需创建。沿用 requests 表作为原有命令重放凭据。
    internal const string WORK_REQUESTS = """
        CREATE TABLE work_requests (
            id TEXT PRIMARY KEY, author TEXT NOT NULL REFERENCES agents(id), contact TEXT NOT NULL REFERENCES agents(id),
            title TEXT NOT NULL, evidence TEXT, decider TEXT NOT NULL REFERENCES agents(id), state TEXT NOT NULL,
            version INTEGER NOT NULL, task TEXT UNIQUE REFERENCES tasks(id), note TEXT, created TEXT NOT NULL
        );
        CREATE TABLE request_steps (
            request TEXT NOT NULL REFERENCES work_requests(id), version INTEGER NOT NULL, actor TEXT NOT NULL REFERENCES agents(id),
            operation TEXT NOT NULL, decider TEXT NOT NULL REFERENCES agents(id), contact TEXT NOT NULL REFERENCES agents(id),
            note TEXT, happened TEXT NOT NULL, PRIMARY KEY(request,version)
        );
        """;

    // 任职关系只有一份当前记录。处理人、授权和交接历史均引用稳定编号。
    internal const string ORGANIZATION = """
        CREATE TABLE positions (
            agent TEXT PRIMARY KEY REFERENCES agents(id), manager TEXT REFERENCES agents(id),
            leads INTEGER NOT NULL, retired INTEGER NOT NULL, next_session TEXT UNIQUE
        );
        CREATE TABLE invitations (
            agent TEXT PRIMARY KEY, manager TEXT NOT NULL REFERENCES agents(id),
            leads INTEGER NOT NULL, session TEXT NOT NULL UNIQUE
        );
        CREATE TABLE org_steps (
            version INTEGER PRIMARY KEY, actor TEXT NOT NULL REFERENCES agents(id), operation TEXT NOT NULL,
            member TEXT NOT NULL, target TEXT, note TEXT NOT NULL, happened TEXT NOT NULL
        );
        CREATE TABLE work_transfers (
            task TEXT NOT NULL, version INTEGER NOT NULL,
            previous_owner TEXT NOT NULL REFERENCES agents(id), owner TEXT NOT NULL REFERENCES agents(id),
            previous_reviewer TEXT NOT NULL REFERENCES agents(id), reviewer TEXT NOT NULL REFERENCES agents(id),
            reason TEXT NOT NULL, PRIMARY KEY(task,version), FOREIGN KEY(task,version) REFERENCES steps(task,version)
        );
        CREATE TABLE contact_grants (
            id TEXT PRIMARY KEY, first_agent TEXT NOT NULL REFERENCES agents(id), second_agent TEXT NOT NULL REFERENCES agents(id),
            task TEXT NOT NULL REFERENCES tasks(id), scope TEXT NOT NULL, until_at TEXT, issuer TEXT NOT NULL REFERENCES agents(id),
            approver TEXT REFERENCES agents(id), state TEXT NOT NULL, version INTEGER NOT NULL, note TEXT, happened TEXT NOT NULL
        );
        CREATE TABLE message_contacts (
            message TEXT PRIMARY KEY REFERENCES messages(id), grant_id TEXT REFERENCES contact_grants(id),
            inspector TEXT REFERENCES agents(id)
        );
        CREATE INDEX contacts_by_grant ON message_contacts(grant_id);
        """;

    // 每个数据库只有一个工作空间，外键限定所有消息、回执和工作关系的范围。
    internal const string CREATE = """
        CREATE TABLE workspace (slot INTEGER PRIMARY KEY CHECK(slot=1), identifier TEXT NOT NULL);
        CREATE TABLE agents (
            id TEXT PRIMARY KEY NOT NULL, name TEXT NOT NULL, team TEXT, role TEXT,
            confirmed INTEGER NOT NULL DEFAULT 0
        );
        CREATE TABLE sessions (
            agent TEXT NOT NULL REFERENCES agents(id), session TEXT NOT NULL,
            started TEXT NOT NULL, ended TEXT
        );
        CREATE UNIQUE INDEX current_agent ON sessions(agent) WHERE ended IS NULL;
        CREATE UNIQUE INDEX current_session ON sessions(session) WHERE ended IS NULL;
        CREATE TABLE messages (
            seq INTEGER PRIMARY KEY, id TEXT UNIQUE NOT NULL, sender TEXT NOT NULL REFERENCES agents(id),
            subject TEXT NOT NULL, body TEXT NOT NULL, parent TEXT REFERENCES messages(id), created TEXT NOT NULL
        );
        CREATE INDEX outbox ON messages(sender,seq);
        CREATE TABLE receipts (
            message TEXT NOT NULL REFERENCES messages(id), agent TEXT NOT NULL REFERENCES agents(id),
            seen TEXT, accepted TEXT, PRIMARY KEY (message,agent)
        );
        CREATE INDEX inbox ON receipts(agent,message);
        CREATE TABLE changes (
            seq INTEGER PRIMARY KEY AUTOINCREMENT, agent TEXT NOT NULL REFERENCES agents(id),
            sender TEXT NOT NULL REFERENCES agents(id), kind TEXT NOT NULL, ref TEXT NOT NULL,
            summary TEXT NOT NULL, happened TEXT NOT NULL, pending INTEGER NOT NULL
        );
        CREATE INDEX timeline ON changes(agent,seq);
        CREATE INDEX copied_mail ON changes(agent,ref) WHERE kind='message.copy';
        CREATE INDEX pending_pings ON changes(sender,agent,seq) WHERE pending=1;
        CREATE TABLE requests (
            agent TEXT NOT NULL REFERENCES agents(id), token TEXT NOT NULL, fingerprint TEXT NOT NULL,
            result TEXT NOT NULL, PRIMARY KEY(agent,token)
        );
        CREATE TABLE artifacts (
            seq INTEGER PRIMARY KEY, id TEXT NOT NULL, revision TEXT NOT NULL, location TEXT NOT NULL,
            digest TEXT, author TEXT NOT NULL REFERENCES agents(id), note TEXT, created TEXT NOT NULL,
            UNIQUE(id,revision)
        );
        CREATE TABLE subscriptions (
            agent TEXT NOT NULL REFERENCES agents(id), artifact TEXT NOT NULL, PRIMARY KEY(agent,artifact)
        );
        CREATE TABLE tasks (
            id TEXT PRIMARY KEY NOT NULL, title TEXT NOT NULL, creator TEXT NOT NULL REFERENCES agents(id),
            owner TEXT NOT NULL REFERENCES agents(id), reviewer TEXT NOT NULL REFERENCES agents(id),
            state TEXT NOT NULL, version INTEGER NOT NULL, artifact TEXT, revision TEXT, note TEXT,
            FOREIGN KEY(artifact,revision) REFERENCES artifacts(id,revision)
        );
        CREATE TABLE dependencies (
            task TEXT NOT NULL REFERENCES tasks(id), prerequisite TEXT NOT NULL REFERENCES tasks(id),
            PRIMARY KEY(task,prerequisite)
        );
        CREATE INDEX waiting ON dependencies(prerequisite);
        CREATE TABLE steps (
            task TEXT NOT NULL REFERENCES tasks(id), version INTEGER NOT NULL, actor TEXT NOT NULL REFERENCES agents(id),
            operation TEXT NOT NULL, state TEXT NOT NULL, owner TEXT NOT NULL REFERENCES agents(id),
            artifact TEXT, revision TEXT, note TEXT, happened TEXT NOT NULL, PRIMARY KEY(task,version)
        );
        """;
}
