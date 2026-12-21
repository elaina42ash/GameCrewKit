namespace DevelopmentTeamHub.Cli;

/// <summary>本地帮助与 Codex 员工可以直接执行的操作说明。</summary>
internal static class Usage
{
    // 所有成功命令输出一个 UTF-8 JSON 对象。这里只描述实际实现的功能。
    internal const string HELP = """
        GameCrewKit · Hub  |  dth  |  AI 游戏开发团队协作套件
        团队从套件根目录 TEAM.md 接入，岗位与交接见 Playbook，命令示例见 Hub/OPERATIONS.md。

        首次接入先核对项目与数据目录。负责人建空间，员工在各自的线程登记。
          dth init --workspace PROJECT --agent lead --name 林岚 [--team 项目部 --role 项目负责人] [--managed]
          dth join --workspace PROJECT --agent motion --name 苏禾 [--team 美术部 --role 动作美术]
          dth whoami | members | status
          dth next [--brief] [--after N] [--limit N]
          next 保留完整正文。--brief 看当前摘要，--after 按本人序号只看本页变化涉及的待办。
          两种摘要都保留发出的 pending。翻页看 updates.hasMore 和 through，查询不确认进度。
          dth leave
          dth rebind --workspace PROJECT --agent art --previous codex:旧线程ID
          已离岗时 --previous none。换线程只替换绑定，旧员工的收件箱和进度保留。

        可选组织管理
          init --managed 仅用于新空间。新成员先由直属主管邀请，再到指定线程执行 join。
          dth org show | org history | overview
          dth org invite MEMBER --session 目标线程 [--manager]    dth org cancel MEMBER
          dth org authorize MEMBER --session 新线程    接续者再用 rebind 核对旧会话
          dth org impact MEMBER    以下操作先核实清单，用返回的 check 和真实依据。
          dth org appoint MEMBER [--manager | --member] [--name 姓名] [--team 部门] [--role 岗位] --check CHECK --note 依据
          dth org move MEMBER --to 新主管 --check CHECK --note 依据
          dth org replace MEMBER --to 接替人 --check CHECK --note 依据
          dth org retire MEMBER --check CHECK --note 依据
          直属负责人派工和改派。上级可检查，执行成员通过工作请求提出新需求。

        推理强度（管理空间）
          全员禁用 ultra。制作人在独立本机终端指定顶层负责人，可选 low、medium、high、xhigh、max。
          dth effort designate ROOT --workspace PROJECT --effort max
          只有直属负责人可以调整下属，所有下属仅可使用 low、medium、high。
          dth effort set MEMBER --effort LEVEL [--task T --version N] [--key K]
          dth effort clear MEMBER [--task T --version N] [--key K]
          dth effort show MEMBER [--task T]    dth effort history MEMBER
          dth effort prepare MEMBER [--effort LEVEL]    首次创建必须指定，换线程接续已有常规配置
          dth effort dispatch MEMBER --session 目标线程 [--task T --version N]
          dth effort report --request 请求流水号 --status matched|mismatch --note 核对依据 [--key K]
          prepare 和 dispatch 只生成这一次的宿主参数。未核实时保持 unverified，不要将 notified 当作核对。

        工作请求与转交
          dth request create R --title 问题 [--note 原始证据] [--to 处理人]
          dth request list    dth request show R
          dth request forward R --version N --to 处理人 --note 理由
          dth request resolve R --version N --note 答复    dth request decline R --version N --note 理由
          dth request assign R --version N --task T --to 成员 --note 依据 [--title 范围] [--reviewer 验收人] [--depends 任务] [--effort LEVEL]
          自由空间显式指定处理人。管理空间默认交直属负责人。next 中 decisions 列本人待决定和待会签项。

        限定直联
          dth link grant G --from A --to B --task T --scope 事项 [--until 2030-01-01T00:00:00Z]
          dth link approve G --version N [--note 依据]    dth link revoke G --version N --note 原因
          dth link list    dth link show G
          同组或共同上级可直接批准。跨组由另一主管会签。消息带 --grant G --task T，回复沿原信复核。

        邮箱与回执
          dth send --to art [--to qa] [--cc lead] [--subject 主题] --message 正文 [--key 业务请求号]
          管理空间可用 send --to 下级 --inspect --message 已有事实询问，或 send --to 对方 --grant G --task T --message 正文
          dth inbox [--unread] [--limit N] [--offset N]    dth history [--limit N] [--offset N]
          dth show MSG    dth read MSG    dth ack MSG    dth reply MSG --message 正文
          dth batch [--read MSG ...] [--ack MSG ...] [--confirm N] [--limit N]
          每封信重复写选项。至少指定一项处理动作。同一编号显式 ack 优先，任一项失败则全部回滚。
          只确认实际处理到的序号。receipts 逐信返回，updates 给出下一页，重复处理不重复通知。
          send/reply 可用 --stdin 接收管道文本，只返回凭据。抄送不催办。查阅、已读和接手分开记录。

        增量与宿主通知
          dth sync [--after N | --confirm N] [--limit N]    dth wait --seconds N [--after N] [--limit N]
          dth pending    dth notified --to art --session codex:线程ID --through N
          先处理 changes，再以 through 确认。仅在有权且确实向目标线程发过提醒后使用 notified。
          本工具不会发送外部消息、创建真实会话、代替用户授权或自动开启新回合。

        协作与交接
          dth task create T --title 说明 --to art [--reviewer qa] [--depends 前置编号] [--effort LEVEL]
          dth tasks    dth task show T    dth task accept T --version N
          dth task submit T --version N [--artifact A --revision R] [--note 交付说明]
          dth task return T --version N --note 退回原因    dth task approve T --version N [--note 依据]
          dth task handoff T --version N --to 成员 --note 交接内容
          dth task reviewer T --version N --to 验收人 --note 交接内容    仅管理空间
          dth publish A --revision R --path 位置 [--digest 指纹] [--note 备注]
          dth artifact A [--revision R]    dth artifacts    dth subscribe A    dth unsubscribe A    dth subscriptions
          发送、回复、发布、工作、组织、请求和直联变更支持 --key。重放相同请求只写一次，换内容需换键。
          简报只含待验稿编号和修订号。验收前用完整 next 或 artifact A --revision R 核对指纹与原件。

        选项放在命令和对象编号之后。可用 --workspace 或 DTH_WORKSPACE 指定空间。
        DTH_HOME 指定本机数据根目录。为兼容已有项目，默认仍用本地应用数据目录下的 DevelopmentTeamHub。
        """;
}
