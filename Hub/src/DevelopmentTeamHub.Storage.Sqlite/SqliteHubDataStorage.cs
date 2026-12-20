using System.Security.Cryptography;
using System.Text;
using DevelopmentTeamHub.Core;
using Microsoft.Data.Sqlite;

namespace DevelopmentTeamHub.Storage.Sqlite;

/// <summary>每次命令持有一个短事务，独占其连接，避免不同线程共享事务上下文。</summary>
/// <remarks>写命令先取得 SQLite 写事务再读取有效身份。读命令使用延迟事务获得一致快照。</remarks>
public sealed partial class SqliteHubDataStorage : IHubDataStorage, IOrganizationDataStorage, IWorkRequestDataStorage, IDisposable
{
    #region 事务生命周期

    // 当前调用私有的数据库连接。
    private readonly SqliteConnection connection;
    // 关闭前未提交的更改由 SQLite 回滚。
    private readonly SqliteTransaction transaction;

    /// <summary>接管已经验证的连接和事务。</summary>
    /// <param name="connection">独占连接。</param>
    /// <param name="transaction">本次命令的事务。</param>
    /// <param name="workspace">工作空间实际标识。</param>
    /// <param name="managed">已由数据库格式确认的组织管理模式。</param>
    private SqliteHubDataStorage(SqliteConnection connection, SqliteTransaction transaction, string workspace, bool managed)
    {
        this.connection = connection;
        this.transaction = transaction;
        Workspace = workspace;
        Organization = managed ? this : null;
    }

    /// <summary>从数据库元数据核实的工作空间标识。</summary>
    public string Workspace { get; }

    /// <inheritdoc/>
    public IOrganizationDataStorage? Organization { get; }

    /// <inheritdoc/>
    public IWorkRequestDataStorage WorkRequests => this;

    /// <summary>根据显式标识连接一个空间，只有初始化操作能创建文件和目录。</summary>
    /// <param name="home">仅存放本地数据的根目录。</param>
    /// <param name="workspace">由团队统一指定的项目标识。</param>
    /// <param name="write">本次用例是否需要写事务。</param>
    /// <param name="create">是否为显式初始化。</param>
    /// <returns>需要提交并释放的事务视图。</returns>
    public static SqliteHubDataStorage Open(string home, string workspace, bool write, bool create) =>
        Open(home, workspace, write, create, false);

    /// <summary>创建时指定工作模式，读取既有空间时使用库内格式，不隐式迁移。</summary>
    /// <param name="home">数据根目录。</param>
    /// <param name="workspace">项目标识。</param>
    /// <param name="write">是否开启写事务。</param>
    /// <param name="create">是否执行初始化。</param>
    /// <param name="managed">初始化时是否明确启用组织管理。</param>
    /// <returns>核实身份及格式后的单次事务视图。</returns>
    public static SqliteHubDataStorage Open(string home, string workspace, bool write, bool create, bool managed)
    {
        // 1. 项目标识只参与摘要，避免被当作文件系统路径。
        var directory = Path.Combine(home, "workspaces", Folder(workspace));
        var file = Path.Combine(directory, "hub.db");
        if (create) Directory.CreateDirectory(directory);
        else if (!File.Exists(file)) throw new HubException("workspace_missing", "找不到工作空间，请核对项目标识和 DTH_HOME。");

        // 2. 打开时核对库内原始标识，复制错数据库不会被静默采用。
        return Connect(file, workspace, write, create, managed);
    }

    /// <summary>在已登记的工作空间中定位当前线程，不从目录和姓名推算项目。</summary>
    /// <param name="home">数据目录。</param>
    /// <param name="session">宿主会话。</param>
    /// <returns>唯一的对应空间。未绑定或多重匹配均要求调用方明确选择。</returns>
    public static string Locate(string home, string session)
    {
        // 1. 按空间只读核对当前绑定，文件中不会维护第二套全局名册。
        var directory = Path.Combine(home, "workspaces");
        string? found = null;
        if (Directory.Exists(directory))
        {
            foreach (var dir in Directory.EnumerateDirectories(directory))
            {
                var file = Path.Combine(dir, "hub.db");
                if (!File.Exists(file)) continue;
                using var db = Connect(file, null, false, false);
                if (db.FindSession(session) is null) continue;
                if (found is not null)
                    throw new HubException("workspace_ambiguous", "本线程登记了多个空间，请指定 --workspace。");
                found = db.Workspace;
            }
        }
        // 2. 之后在目标事务内再次检查会话，避免查找和实际操作之间的换岗。
        return found ?? throw new HubException("not_bound", "线程未绑定。首次使用请指定 --workspace 执行 init 或 join。");
    }

    /// <summary>将业务结果、变化索引与去重记录一并提交。</summary>
    public void Commit()
    {
        // 1. 提交异常由 CLI 转为明确的持久化失败，不能提前输出成功。
        transaction.Commit();
    }

    /// <summary>结束命令并释放资源，处理异常时不保留半笔写入。</summary>
    public void Dispose()
    {
        // 1. 先结束事务，异常路径同样释放连接。
        try { transaction.Dispose(); }
        finally { connection.Dispose(); }
    }

    #endregion

    #region 空间识别与初始化

    /// <summary>把标识映射为固定的安全目录名。</summary>
    /// <param name="id">区分大小写的原始值。</param>
    /// <returns>完整目录名。</returns>
    private static string Folder(string id) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(id)));

    /// <summary>打开连接，校验布局并交出事务所有权。失败时主动释放资源。</summary>
    /// <param name="file">工作空间数据库。</param>
    /// <param name="workspace">调用方预期标识，枚举时为空。</param>
    /// <param name="write">是否申请写入。</param>
    /// <param name="create">是否初始化新库。</param>
    /// <param name="managed">仅在初始化时指定的目标模式。</param>
    /// <returns>可用的工作空间事务视图。</returns>
    private static SqliteHubDataStorage Connect(string file, string? workspace, bool write, bool create, bool managed = false)
    {
        // 1. 禁用连接池，CLI 退出前即释放文件锁。沿用提供程序的锁等待超时。
        var settings = new SqliteConnectionStringBuilder
        {
            DataSource = file,
            Pooling = false,
            ForeignKeys = true,
            Mode = create ? SqliteOpenMode.ReadWriteCreate : write ? SqliteOpenMode.ReadWrite : SqliteOpenMode.ReadOnly
        };
        var db = new SqliteConnection(settings.ToString());
        try
        {
            db.Open();
            var tx = db.BeginTransaction(deferred: !write);
            // 2. 整个首次建表和首位成员登记使用同一事务。
            using var command = db.CreateCommand();
            command.Transaction = tx;
            command.CommandText = "PRAGMA user_version";
            var format = Convert.ToInt32(command.ExecuteScalar());
            if (format == 0 && create)
            {
                format = managed ? HubSchema.MANAGED_FORMAT : HubSchema.FORMAT;
                command.CommandText = HubSchema.CREATE
                    + (managed ? HubSchema.ORGANIZATION + HubSchema.WORK_REQUESTS : "")
                    + $"\nPRAGMA user_version={format}; INSERT INTO workspace VALUES(1,$workspace);";
                command.Parameters.AddWithValue("$workspace", workspace!);
                command.ExecuteNonQuery();
            }
            else if (format is not (HubSchema.FORMAT or HubSchema.MANAGED_FORMAT))
                throw new HubException("unsupported_schema", "数据库布局无法识别，请核对数据根目录和工具版本。");

            // 3. 目录、显式标识和库内登记必须指向同一工作空间。
            if (create && managed != (format == HubSchema.MANAGED_FORMAT))
                throw new HubException("mode_mismatch", "已有空间与初始化模式不一致。请使用原模式，另选空数据目录建立新团队。");

            command.CommandText = "SELECT identifier FROM workspace WHERE slot=1";
            var actual = command.ExecuteScalar() as string;
            if (actual is null || (workspace is not null && actual != workspace)
                || Path.GetFileName(Path.GetDirectoryName(file)) != Folder(actual))
                throw new HubException("workspace_mismatch", "工作空间标识与数据库目录不匹配。");
            return new SqliteHubDataStorage(db, tx, actual, format == HubSchema.MANAGED_FORMAT);
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }

    #endregion

    #region 参数化访问

    /// <summary>把固定模板与位置参数组合为当前事务内的命令。</summary>
    /// <param name="sql">源码定义的 SQL，参数名从 $0 开始。</param>
    /// <param name="values">顺序参数，空值转换为数据库空值。</param>
    /// <returns>由调用方释放的命令。</returns>
    private SqliteCommand Command(string sql, params object?[] values)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        for (var index = 0; index < values.Length; index++)
            command.Parameters.AddWithValue("$" + index, values[index] ?? DBNull.Value);
        return command;
    }

    /// <summary>执行单条写入，供条件提交核对受影响行数。</summary>
    /// <param name="sql">写入模板。</param>
    /// <param name="values">参数。</param>
    /// <returns>影响的行数。</returns>
    private int Execute(string sql, params object?[] values)
    {
        using var command = Command(sql, values);
        return command.ExecuteNonQuery();
    }

    /// <summary>在读取器关闭前物化独立的只读快照。</summary>
    /// <typeparam name="T">单行契约。</typeparam>
    /// <param name="sql">查询模板。</param>
    /// <param name="map">行映射。</param>
    /// <param name="values">参数。</param>
    /// <returns>独立的结果页。</returns>
    private IReadOnlyList<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params object?[] values)
    {
        using var command = Command(sql, values);
        using var reader = command.ExecuteReader();
        var results = new List<T>();
        while (reader.Read()) results.Add(map(reader));
        return results.AsReadOnly();
    }

    /// <summary>读取可空文本。</summary>
    /// <param name="row">当前结果行。</param>
    /// <param name="column">列序号。</param>
    /// <returns>字符串或空。</returns>
    private static string? Text(SqliteDataReader row, int column) => row.IsDBNull(column) ? null : row.GetString(column);

    #endregion
}
