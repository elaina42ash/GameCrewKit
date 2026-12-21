using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DevelopmentTeamHub.Core;

namespace DevelopmentTeamHub.Cli;

/// <summary>解析一次命令行调用，保留参数值的大小写和正文空白，拒绝歧义参数。</summary>
internal sealed class CliInvocation
{
    #region 命令契约

    // 多个接收人、前置项及批次里的消息编号均可逐项指定。
    private static readonly string[] REPEATED = ["to", "cc", "depends", "read", "ack"];
    // 无值开关只在明确支持它们的命令里生效。
    private static readonly string[] FLAGS = ["stdin", "unread", "brief", "managed", "manager", "member", "inspect"];
    // 由命令精确声明可用选项。写入前发现参数拼错时不能悄悄执行另一种含义。
    private static readonly Dictionary<string, string> OPTIONS = new(StringComparer.Ordinal)
    {
        ["init"] = "agent name role team managed",
        ["effort designate"] = "effort",
        ["effort set"] = "effort task version key",
        ["effort clear"] = "task version key",
        ["effort show"] = "task",
        ["effort history"] = "",
        ["effort prepare"] = "effort",
        ["effort dispatch"] = "session task version",
        ["effort report"] = "request status note key",
        ["org show"] = "",
        ["org history"] = "",
        ["org invite"] = "session manager key",
        ["org authorize"] = "session key",
        ["org cancel"] = "key",
        ["org impact"] = "",
        ["org appoint"] = "check note manager member name team role key",
        ["org move"] = "check note to key",
        ["org replace"] = "check note to key",
        ["org retire"] = "check note key",
        ["request create"] = "title note to key",
        ["request show"] = "",
        ["request list"] = "",
        ["request forward"] = "version to note key",
        ["request decline"] = "version note key",
        ["request resolve"] = "version note key",
        ["request assign"] = "version task to reviewer title note depends effort key",
        ["link grant"] = "from to task scope until key",
        ["link approve"] = "version note key",
        ["link revoke"] = "version note key",
        ["link show"] = "",
        ["link list"] = "",
        ["overview"] = "",
        ["task reviewer"] = "version to note key",
        ["join"] = "agent name role team",
        ["rebind"] = "agent previous",
        ["whoami"] = "",
        ["members"] = "",
        ["leave"] = "",
        ["status"] = "",
        ["next"] = "limit brief after",
        ["send"] = "to cc subject message stdin key grant task inspect",
        ["reply"] = "message stdin key",
        ["inbox"] = "unread limit offset",
        ["history"] = "limit offset",
        ["show"] = "",
        ["read"] = "",
        ["ack"] = "",
        ["batch"] = "read ack confirm limit",
        ["sync"] = "after confirm limit",
        ["wait"] = "after seconds limit",
        ["pending"] = "",
        ["notified"] = "to through session",
        ["tasks"] = "",
        ["task create"] = "title to reviewer depends effort key",
        ["task show"] = "",
        ["task accept"] = "version key",
        ["task submit"] = "version artifact revision note key",
        ["task return"] = "version note key",
        ["task approve"] = "version note key",
        ["task handoff"] = "version note to key",
        ["publish"] = "revision path digest note key",
        ["artifact"] = "revision",
        ["artifacts"] = "",
        ["subscribe"] = "",
        ["unsubscribe"] = "",
        ["subscriptions"] = ""
    };
    // 当前调用的选项，解析后仅在本进程内读取。
    private readonly Dictionary<string, List<string>> values = new(StringComparer.Ordinal);

    /// <summary>命令名。工作操作包含子命令。</summary>
    internal string Name { get; }

    /// <summary>单个位置参数，只有显式接收对象编号的命令可用。</summary>
    internal string Id { get; } = "";

    /// <summary>确定命令是否需要打开写事务。纯查询不取得数据库写锁。</summary>
    internal bool Writes => Name is "init" or "join" or "rebind" or "leave" or "send" or "reply" or "read" or "ack"
        or "batch" or "notified" or "publish" or "subscribe" or "unsubscribe"
        or "effort designate" or "effort set" or "effort clear" or "effort prepare" or "effort dispatch" or "effort report"
        or "org invite" or "org authorize" or "org cancel" or "org appoint" or "org move" or "org replace" or "org retire"
        or "request create" or "request forward" or "request decline" or "request resolve" or "request assign"
        or "link grant" or "link approve" or "link revoke"
        || (Name.StartsWith("task ", StringComparison.Ordinal) && Name != "task show")
        || (Name == "sync" && Has("confirm"));

    #endregion

    #region 参数解析

    /// <summary>从进程参数中确定命令和选项，需要时把标准输入作为消息正文。</summary>
    /// <param name="args">已经过宿主 shell 分词的参数。</param>
    internal CliInvocation(string[] args)
    {
        // 1. 确认动作并区分对象编号和值，不扩展文件路径和转义内容。
        var offset = 0;
        Name = args[offset++];
        if (Name is "task" or "org" or "request" or "link" or "effort" && args.Length > offset) Name += " " + args[offset++];
        if (!OPTIONS.TryGetValue(Name, out var allowed))
            throw Usage($"未知命令 {Name}。运行 dth help 查看用法。");
        if (Name is "reply" or "show" or "read" or "ack" or "publish" or "artifact" or "subscribe" or "unsubscribe"
            or "org invite" or "org authorize" or "org cancel" or "org impact" or "org appoint" or "org move" or "org replace" or "org retire"
            or "request create" or "request show" or "request forward" or "request decline" or "request resolve" or "request assign"
            or "link grant" or "link approve" or "link revoke" or "link show"
            or "effort designate" or "effort set" or "effort clear" or "effort show" or "effort history" or "effort prepare" or "effort dispatch"
            || Name.StartsWith("task ", StringComparison.Ordinal))
        {
            if (offset == args.Length || args[offset].StartsWith("--", StringComparison.Ordinal)
                || string.IsNullOrWhiteSpace(args[offset])) throw Usage($"{Name} 需要一个对象编号。");
            Id = args[offset++];
        }

        // 2. 对于以 -- 开头的正文，使用 --message=原文 或 --stdin。
        while (offset < args.Length)
        {
            var token = args[offset++];
            if (!token.StartsWith("--", StringComparison.Ordinal)) throw Usage("存在多余参数。");
            var pair = token[2..].Split('=', 2);
            var key = pair[0];
            if (key.Length == 0 || (key != "workspace" && !allowed.Split(' ').Contains(key)))
                throw Usage($"{Name} 不支持 --{key}。");
            var multiple = REPEATED.Contains(key) && (key != "to" || Name == "send");
            if (!multiple && values.ContainsKey(key)) throw Usage($"--{key} 只能指定一次。");
            var flag = FLAGS.Contains(key);
            if (flag && pair.Length > 1) throw Usage($"--{key} 不接受值。");
            string value;
            if (flag) value = "true";
            else if (pair.Length == 2) value = pair[1];
            else if (offset < args.Length && !args[offset].StartsWith("--", StringComparison.Ordinal)) value = args[offset++];
            else throw Usage($"--{key} 缺少值。");
            if (string.IsNullOrWhiteSpace(value)) throw Usage($"--{key} 不能为空。");
            if (!values.TryGetValue(key, out var list)) values.Add(key, list = []);
            list.Add(value);
        }

        // 3. 仅显式要求且有重定向时消费输入，避免无人值守时等待终端。
        if (Has("stdin"))
        {
            if (Has("message") || !Console.IsInputRedirected)
                throw Usage("--stdin 需要重定向的 UTF-8 正文，不能同时指定 --message。");
            values["message"] = [Console.In.ReadToEnd()];
            values.Remove("stdin");
        }
        if (Has("manager") && Has("member")) throw Usage("带队和执行身份只能选择一种。");
        if (Name == "org appoint" && !Has("manager") && !Has("member") && !Has("role") && !Has("team") && !Has("name"))
            throw Usage("请说明如何调整带队资格、姓名、部门或岗位。");
        if (Has("confirm") && Has("after")) throw Usage("确认进度和临时重放请分两次执行。");
        if (Name == "batch" && !Has("read") && !Has("ack") && !Has("confirm"))
            throw Usage("batch 需要明确指定 --read、--ack 或 --confirm。");
    }

    /// <summary>判断选项是否存在。</summary>
    /// <param name="key">无前缀参数名。</param>
    /// <returns>是否已指定。</returns>
    internal bool Has(string key) => values.ContainsKey(key);

    /// <summary>读取单值选项。</summary>
    /// <param name="key">选项名称。</param>
    /// <returns>未指定时为空。</returns>
    internal string? Optional(string key) => values.GetValueOrDefault(key)?[0];

    /// <summary>读取本动作必需的值。</summary>
    /// <param name="key">选项名称。</param>
    /// <returns>参数原文。</returns>
    internal string Need(string key) => Optional(key) ?? throw Usage($"缺少 --{key}。");

    /// <summary>读取一组成员或任务代号。</summary>
    /// <param name="key">可重复的选项名。</param>
    /// <returns>未指定时返回空序列。</returns>
    internal IEnumerable<string> Many(string key) => values.TryGetValue(key, out var list) ? list.AsReadOnly() : [];

    /// <summary>读取非负序号，避免负值被当作重放或无限结果。</summary>
    /// <param name="key">参数名。</param>
    /// <returns>有效序号。</returns>
    internal long Number(string key) => long.TryParse(Need(key), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
        ? value : throw Usage($"--{key} 必须是非负整数。");

    /// <summary>解析可选的分页参数。</summary>
    /// <param name="key">分页键。</param>
    /// <returns>合法分页数字或空。</returns>
    internal int? Page(string key)
    {
        if (!Has(key)) return null;
        var number = Number(key);
        if (number > int.MaxValue || (key == "limit" && number == 0)) throw Usage($"--{key} 超出分页范围。");
        return (int)number;
    }

    /// <summary>依据实际动作和有效载荷计算指纹，保留原始文本，排除路由信息。</summary>
    /// <returns>用于检测同一幂等键携带不同操作的摘要。</returns>
    internal string Fingerprint()
    {
        // 1. 用 JSON 编码消除分隔符歧义，集合按确定顺序排列。
        var options = values.Where(pair => pair.Key is not "workspace" and not "key")
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new { pair.Key, Arguments = pair.Value.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal) });
        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { Name, Id, options })));
    }

    /// <summary>使用稳定代号返回命令输入错误。</summary>
    /// <param name="message">纠正方法。</param>
    /// <returns>交由入口格式化的异常。</returns>
    internal static HubException Usage(string message) => new("usage", message);

    #endregion
}
