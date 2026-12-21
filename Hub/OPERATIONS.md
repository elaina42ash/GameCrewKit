# GameCrewKit · Hub 操作手册

[套件首页](../README.md) · [接入卡](../TEAM.md) · [第六章示例](../examples/README.md) · [命令返回与排查](#命令返回与排查)

先选一种读法。**只想观察流程**，从 Windows 包根目录执行 `pwsh -NoProfile -File ./examples/Demo.ps1 -Managed`，脚本会自动准备和清理临时空间。**要在真实团队中操作**，先取得相应委托，按接入卡核对当前身份和工作空间，再选用相关步骤。

## 推理强度与线程调度

**全员禁用 Ultra。** 只有制作人明确指定的在任顶层 AI 项目负责人可使用 XHigh 或 Max。直属负责人给下级选择 Low、Medium 或 High，带队资格不提高上限。手册协作和自由空间遵守相同规则，由团队核对。以下命令用于已有的管理空间。

示例沿用[接入卡](../TEAM.md)中的 `$dth`、`$project` 和数据根目录。源码构建后可在源码根目录设置 `$dth = (Resolve-Path './Hub/src/DevelopmentTeamHub.Cli/bin/Release/net10.0/dth.exe').Path`。请确认实际程序的 `help` 中有强度命令。示例中的成员、档位、线程和任务均须按实际委托替换。

### 制作人指定顶层负责人

先由制作人选择负责人的实际线程档位。管理空间已有顶层成员后，制作人在独立 PowerShell 终端中指定相同档位。使用与团队一致的 `DTH_HOME`，明确传入工作空间。不要在员工线程中删除或伪造 `CODEX_THREAD_ID`。

```powershell
# 制作人操作。lead 是本空间当前唯一在任的顶层负责人
& $dth effort designate lead --workspace $project --effort max
```

顶层可选 `low`、`medium`、`high`、`xhigh`、`max`。命令记录决定，不改变 Codex 界面或当前回合。接替人需重新指定。顶层负责人也不能给自己运行 `effort set`。

### 直属负责人分配档位

下例由主策划为直属关卡策划 `level` 安排工作。新建前核实同一项目下的线程操作授权。已有成员跳过新建及邀请。

```powershell
# 创建前。仅准备首回合参数，不会建线程或邀请
& $dth effort prepare level --effort medium

# 已由获授权人员创建线程并核实实际编号后
& $dth org invite level --session $levelThread
# 等本人在目标线程完成 join，确认名册中的直属关系后再设置常规档位
& $dth effort set level --effort medium
& $dth effort show level
```

创建者将返回的 `result.parameters.thinking` 传给宿主 `create_thread`，另行提供已授权的目标项目、标题和正文。首回合参数不等于正式任职或持久设置。为已有成员准备接续线程时用 `effort prepare level`，不带新档位。实际换绑仍走[同一成员换线程](#同一成员换线程)。

```powershell
# 可在建单时指定临时档位。request assign 也接受 --effort
& $dth task create retry --to level --title '复查第二次举锤的输入窗口' --effort high

# 读取本次任务，实际执行前重新核对版本
$work = (& $dth task show retry | ConvertFrom-Json).result.task
& $dth effort show level --task retry
& $dth effort dispatch level --session $levelThread --task retry --version $work.version
```

本例任务请求的 `thinking` 为 `high`。普通提醒不带任务参数，仍按常规的 `medium`。任务只有在 `ready` 或 `active` 时才可生成执行请求。生成参数不会代替接手或验收。

```powershell
# 下面是各自独立的操作，按需选择。任务变更后重新读取版本
& $dth effort set level --task retry --version $work.version --effort low
& $dth effort clear level --task retry --version $work.version
& $dth effort dispatch level --session $levelThread
& $dth effort history level
```

省略 `--task` 和 `--version` 时，`set` 或 `clear` 针对常规配置。查询的 `source` 可为 `producer`、`member`、`task` 或 `unset`。未设置时不生成可能继承高档位的请求。常规设置随成员换线程和调组保留。任务完成、改派或调组后原临时档位失效，正常退回返工仍按原承接关系处理。

### 核对执行结果

1. 检查退出码、`result.action`、目标会话和任务。联系已有线程时将本次 `result.parameters.threadId` 和 `result.parameters.thinking` 一起传给宿主 `send_message_to_thread`。转换后的线程编号不含内部的 `codex:` 前缀。不得只在正文里描述强度，或省略参数继承上次设置。
2. 直属负责人可指定本次执行的任务。其他人仅在 `pending` 允许本人转达时生成普通提醒，不能附带任务、改档或扩大原联系权限。实际提醒成功后再按原流程使用 `notified`。任务切换、接替、重绑或设置变化后重新取得参数，不能复用旧 JSON。
3. `prepare` 和 `dispatch` 返回 `verification = unverified`。只有原调度人拿到对应宿主回合的实际档位证据后，才可用返回的 `result.request.sequence` 登记比对。没有证据就保留未核实。若宿主不支持指定档位或结果不符，先报告主管，不省略档位重发。

```powershell
# 仅当实际回合已有可回查的证据时，由原调度人填写
& $dth effort report --request $requestSequence --status matched --note $evidence
& $dth effort history level
```

不一致时用 `mismatch`。历史中 `report.basis` 指向请求序号，`dispatch.basis` 指向配置序号。人工核对不会更改档位。配置、请求和回报可分别回查。`set`、`clear`、`report` 支持 `--key`。调度生成不允许重放。

## 管理模式实战

第六章第一次教玩家打断蓄力。顾言要设计错过后的第二次机会，先向主管请求动作依据。他可以和苏禾核对线索，制作安排由两人的主管决定。测试工程师最后独立核对设计。这六个角色与[演示脚本](../examples/Demo.ps1)相同。

每个代码块中的注释标明执行人。**真实团队由每位成员在自己的线程中执行本人那一段。** 下文用 `$dth` 指向可执行文件绝对路径，`$kit` 指向已解压的 GameCrewKit 根目录。各线程核实本团队相同的 `DTH_HOME` 和 `DTH_WORKSPACE`。`$designThread` 等变量是邀请方事先核实的宿主线程 ID。保留各自的 `CODEX_THREAD_ID`。

演示数字只适用于这一组步骤。真实操作先用 `task show`、`request show` 或 `link show` 核对版本和依据。`--version` 是这条工作记录的当前版本，`--revision` 是交稿人登记的文件版本，二者各自独立。

### 组建团队

下面的示例只展示 Hub 中的协作记录。实际创建或联系员工线程时，还要执行[推理强度与线程调度](#推理强度与线程调度)中的核对。示例脚本使用隔离身份，不会联系真实线程。

```powershell
# 项目负责人林岚，仅在新的空空间初始化
& $dth init --managed --agent lead --name 林岚 --team 项目部 --role 项目负责人
& $dth org invite design --session $designThread --manager
& $dth org invite art --session $artThread --manager
& $dth org invite qa --session $qaThread

# 主策划唐宁
& $dth join --agent design --name 唐宁 --team 策划部 --role 主策划
& $dth org invite level --session $levelThread

# 美术负责人方屿
& $dth join --agent art --name 方屿 --team 美术部 --role 美术负责人
& $dth org invite motion --session $motionThread

# 关卡策划顾言
& $dth join --agent level --name 顾言 --team 策划部 --role 关卡策划

# 动作美术苏禾
& $dth join --agent motion --name 苏禾 --team 美术部 --role 动作美术

# 测试工程师周澄
& $dth join --agent qa --name 周澄 --team 测试部 --role 测试工程师
& $dth whoami
& $dth org show
```

`org show` 给出当前模式、任职关系、绑定状态和本人尚未接手的下级邀请。`manager` 指直属负责人，`isManager` 表示能否带队。部门和岗位用于展示。主管可以继续建立下级团队。正式任职前需要取消邀请时，由发出邀请的主管执行 `org cancel 成员代号`。

### 请求只写一次

```powershell
# 关卡策划顾言
& $dth request create order --title '第六章需要蓄力动作顺序' --note '错过打断后需要找到可以重试的姿势' --key ask-order

# 主策划唐宁
& $dth overview
& $dth request show order
& $dth request forward order --to art --version 1 --note '请核实动作顺序，时长另测'

# 美术负责人方屿
& $dth request show order
& $dth request assign order --task pose --to motion --version 2 --note '提交关键姿势依据' --key assign-pose

# 主策划唐宁
& $dth task create branch --title '第六章打断与重试分支' --to level --depends pose

# 项目负责人林岚
& $dth task create review --title '独立复核分支和动作依据' --to qa --depends pose --depends branch

# 动作美术苏禾
& $dth next --brief
& $dth task show pose
& $dth request show order
```

- 执行成员的请求交直属负责人。带队者可以用 `--to` 选另一位主管。顶层负责人没有默认上级，需明确指定处理人。自由空间的请求也要显式指定处理人。
- `request list` 列全部请求。`request show` 中的 `request.evidence` 保留原始依据，`steps` 给出每次决定。请求、正式任务和成果都在空间内共享。私人内容留在邮箱。
- 只需答复时用 `request resolve order --version N --note 答复`。不采纳时用 `request decline order --version N --note 原因`。这两种处理都不会创建任务。
- 指定处理人用 `request assign` 将请求和新任务一次落库。可以附 `--title`、`--reviewer` 和多项 `--depends`。同一请求只能产生一份正式任务。直到任务验收完成，请求都显示 `assigned`。退回补交沿用本任务，完成后请求显示 `fulfilled`。
- 新工作也可由直属负责人直接使用 `task create`。承办人必须是其直属成员，验收人默认是派工者，也可指定其直属成员。越级查看进度不产生越级派工权。

### 何时允许直接联系

日常联系限直属上下级、负责人之间及本人。主送和抄送逐一核对。上级需要向所辖下级核实已有事实时，可用 `send --to level --inspect --message '已交稿件的登记位置在哪里'`。下级用 `reply` 沿原信回答，不能据此自行向上级发起另一项越级联系。

唐宁和方屿只允许顾言、苏禾就 `pose` 直接核对动作。顾言从自己的收件箱确认这封信的编号 `$messageId`，与发信人收到的 `result.id` 对应。

```powershell
# 主策划唐宁
& $dth link grant cues --from level --to motion --task pose --scope '核对蓄力与恢复的姿势顺序'

# 美术负责人方屿
& $dth link show cues
& $dth link approve cues --version 1 --note '只核对动作顺序'

# 动作美术苏禾
& $dth send --to level --grant cues --task pose --message '是否要标出错过后第一次恢复收步？'

# 关卡策划顾言
& $dth inbox --unread
& $dth show $messageId
& $dth reply $messageId --message '需要，用它清除旧提示。'
```

共同上级可以一次批准。由一方直属主管发起时，另一位指定主管确认后才生效。`link list` 可查状态。按需附加未来的绝对时间，例如 `--until 2030-01-01T08:00:00+08:00`。时间必须精确到秒并带时区。未指定时间时仍受任务、人员与撤销约束。

签发或会签主管可用 `link revoke cues --version N --note 原因` 结束或拒绝授权。到期显示 `expired`，任务完成显示 `closed`，撤销显示 `revoked`。发送及沿原信回复都会重新核对。直联只允许约定的两人和任务，不能扩大收件范围。事项文字供人和 Agent 判断，Hub 不会自动从正文判定新增工作。

### 提交动作依据

苏禾登记[动作依据 A1](../examples/encounter/Pose-A1.md)，原件保留在指定位置。Hub 只保存引用，不上传或代管文件。这里的 `$kit` 用 `Split-Path -Parent (Split-Path -Parent $dth)` 即可从解压包的程序路径得到。

```powershell
# 动作美术苏禾
& $dth task accept pose --version 1
$path = (Resolve-Path -LiteralPath (Join-Path $kit 'examples/encounter/Pose-A1.md')).Path
$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash
& $dth publish poses --revision A1 --path $path --digest $hash
& $dth task submit pose --version 2 --artifact poses --revision A1

# 美术负责人方屿，核对原件、指纹和适用范围后批准
& $dth next
& $dth artifact poses --revision A1
& $dth task approve pose --version 3 --note '仅采用姿势顺序'

# 关卡策划顾言
& $dth request show order
& $dth link show cues
& $dth task show branch
```

此时请求已履行 `fulfilled`，任务直联已关闭 `closed`，关卡稿解除等待，工作版本从 1 变成 2。周澄的复核仍缺少关卡稿，状态为 `blocked`。

### 退回初稿并复验修订稿

[初稿 R3](../examples/encounter/Encounter-R3.md)停在本轮结束。[修订稿 R4](../examples/encounter/Encounter-R4.md)补上了恢复收步、清空旧输入和再次尝试。两份文件分别保留。验收人应读取这次提交明确引用的稿件。

```powershell
# 关卡策划顾言
& $dth task accept branch --version 2
$path = (Resolve-Path -LiteralPath (Join-Path $kit 'examples/encounter/Encounter-R3.md')).Path
$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash
& $dth publish encounter --revision R3 --path $path --digest $hash
& $dth task submit branch --version 3 --artifact encounter --revision R3

# 主策划唐宁，查 R3 的交验记录和实物
& $dth next
& $dth task return branch --version 4 --note '错过后没有再次尝试的路径'
& $dth task show review

# 关卡策划顾言，按已约定的重试要求修订
& $dth task accept branch --version 5
$path = (Resolve-Path -LiteralPath (Join-Path $kit 'examples/encounter/Encounter-R4.md')).Path
$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash
& $dth publish encounter --revision R4 --path $path --digest $hash
& $dth task submit branch --version 6 --artifact encounter --revision R4

# 主策划唐宁，重新查看当前提交，核对 R4 新增的路径
& $dth next
& $dth task show branch
& $dth task approve branch --version 7 --note '已补足重试准备和再次尝试'
```

### 独立复核和收稿

周澄查阅这三份记录，先确认各引用都属于获准范围，再核对真实原件和指纹。沿首次成功、错过后成功、连续错过三条路径走读设计。仅有动作顺序时，实际时长和玩家理解仍需另测。最后的结论按实际情况填写。

```powershell
# 测试工程师周澄
& $dth next --brief
& $dth task accept review --version 2
& $dth artifact poses --revision A1
& $dth artifact encounter --revision R3
& $dth artifact encounter --revision R4
& $dth task submit review --version 3 --note '已核对 A1、R3 和 R4 指纹。R4 增加恢复收步后的重试路径，实际时长和玩家理解待测。'

# 项目负责人林岚，核对复核结论与证据
& $dth next
& $dth task show review
& $dth task approve review --version 4 --note '接收分支设计复核，保留可玩版实测事项'
& $dth overview
```

### 负责人巡查

日常从 `overview` 开始。团队人数与任务状态按本人及所辖下级统计，自由空间汇总全组。未绑定成员另列于 `unbound`。不同部门即使重名也不会获得彼此的调度权。需要核对单项时再查详情。

| 字段 | 优先处理什么 |
|---|---|
| `decisions.requests`、`decisions.approvals` | 本人当前待决定的请求和待会签授权 |
| `reviews` | 本人实际待验的版本，原稿用 `next` 或 `task show` 核对 |
| `waiting`、`delegated` | 缺少的前置任务、下级待决定的请求编号 |
| `states`、`departments` | 全部和按部门汇总的当前工作状态 |
| `unread.direct`、`unread.copies` | 本人的未读主送、未读抄送，分开计数 |
| `unconfirmedPublications` | 个人确认进度之后收到的成果订阅更新数 |
| `pending` | 应由本人提醒的目标。需要原生联系时再查当前会话和序号 |

工作状态由 Hub 更新到相关成员的记录。如果发起者和执行者之间没有日常联系，任务提醒可由主管转达。主管收到的 `relay.pending` 是检查提醒列表的线索。请用当前 `pending` 决定是否仍要提示，避免因旧变化重复联系。普通私信不会自动复制给管理层。

## 人员调整与接续

### 先看影响，再执行一次变更

```powershell
# 林岚准备让已经接手的同级成员 backup 接替 art
$impact = (& $dth org impact art | ConvertFrom-Json).result
$impact
$impact.waiting

# 确认旧岗停写、接替人和各项工作去向后再执行
& $dth org replace art --to backup --check $impact.check --note '原主管已交齐动作资料，接替人已核实'
& $dth org show
& $dth org history
```

`org impact` 由本人或所辖上级查询。清单列出直属成员、待接手邀请、未结的承办与验收、原派工任务、关联请求和需要复核的直联。`waiting` 按工作编号列出等待裁定、验收、交付、前置输入或会签的成员。清单不会从私人通信猜测承诺。关键事项应登记在请求或任务中。

进行以下任一变更时都要使用该成员刚核对过的 `--check` 和 `--note`。清单在写入前还会核对一次。若出现新稿、新的下游依赖或任职变化，请重新核对后再作决定。

| 调整 | 执行人和效果 |
|---|---|
| `org appoint motion --name 新姓名` | 直属主管更正显示姓名。代号、会话、工作记录和联系授权保留 |
| `org appoint motion --manager --team 美术部 --role 组长` | 直属主管调整带队资格、部门或岗位。改为执行成员用 `--member`，先移交下级、邀请及待决定请求 |
| `org move motion --to design` | 统筹原主管与新主管的上级办理。原直属主管负责验收的未结承办事项、由原主管待裁定的本人请求随之切换。另行指定的验收人保留 |
| `org replace art --to backup` | 直属主管指定已绑定的同级成员或原主管的直属成员接手。顶层负责人自行交给已绑定的直属成员 |
| `org retire art` | 没有接替者时由直属负责人接管管理工作。原成员仍有承办任务时，先明确改派或选接替者。顶层负责人必须明确接替者 |

接替时保留已完成事项与原派工人。换承办人的在制任务回到待领取，已交稿件保留原件等待验收。若独立验收会变为作者自验，本次切换整体撤回。先由承办人的现任直属主管执行 `task reviewer 任务号 --version N --to 新验收人 --note 理由` 或另选接替人。只改派单项工作时用 `task handoff 任务号 --version N --to 新承办人 --note 交接说明`。改派双方都须归这位主管直接管理。已提交的工作先完成验收或按依据退回。`task show` 的 `steps` 与 `transfers` 记录任务版本和人员变化。

### 同一成员换线程

1. 直属负责人用 `org authorize motion --session 新线程ID` 核准下一条线程。顶层负责人需在原线程自行预先核准。待接续安排可用 `org cancel motion` 撤销。
2. 确认原线程停止写入。原线程可以使用 `leave` 临时解除绑定，不会撤销任职。
3. 新线程用 `rebind --workspace 项目ID --agent motion --previous codex:旧线程ID` 接续。已 `leave` 时旧会话写 `none`。执行 `whoami` 和 `next` 核对。自由空间不需要预授权。
4. 同一成员的待办和私人邮箱继续保留。不同成员接替时，原成员的私人邮箱留在原身份下。换线程、改派及职责变动后，涉及的直联需重新核对。Hub 不会替你在宿主中创建、关闭、归档或删除线程。

## 一份成果的完整交接

这里换到另一个**自由空间**，对应不加 `-Managed` 的演示。假设已登记项目负责人 lead、关卡策划 level 和测试工程师 qa。管理空间的改派由直属负责人决定。真实团队按现有委托执行，工具允许的操作仍要核实权限。

### 派工和交接

```powershell
# 关卡策划顾言，向周澄主送，向林岚抄送
& $dth send --to qa --cc lead --message '请复核第六章重试路径' --key first

# 测试工程师周澄，先用本人收件箱确认消息号，再按实际决定接手
& $dth inbox --unread
& $dth ack $messageId

# 项目负责人林岚
& $dth task create draft --title '提交第六章修订稿' --to level --reviewer qa
& $dth task create cases --title '整理重试测试用例' --to level --depends draft

# 关卡策划顾言
& $dth task handoff cases --version 1 --to qa --note '用核对后的分支编写用例'
& $dth task accept draft --version 1
$path = (Resolve-Path -LiteralPath (Join-Path $kit 'examples/encounter/Encounter-R4.md')).Path
$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash
& $dth publish encounter --revision R4 --path $path --digest $hash --key post-r4
& $dth task submit draft --version 2 --artifact encounter --revision R4 --key submit-r4
```

新工作只能引用已有的前置任务。`cases` 转交后仍要等 `draft` 通过。纯文字交验可用 `task submit 编号 --version N --note 结论`。每个成果版本保留独立原件。使用同一路径替换文件时，要另行核对历史原件是否仍可找回。

### 验收人核实

```powershell
$next = (& $dth next | ConvertFrom-Json).result
$review = $next.reviews | Where-Object task -eq 'draft'
$review.artifact
```

检查验收范围、原件与 `$review.artifact.digest`。可以先执行 `subscribe encounter` 关注以后该成果的发布，取消关注用 `unsubscribe encounter`。如需返工，执行 `task return draft --version $review.version --note '请补全依据'`。制作者重新领取、登记新稿和交验。验收人重新读 `next`，核对当前版本，避免沿用旧结论。

**确认合格时**，批准刚刚核对过的版本。

```powershell
& $dth task approve draft --version $review.version --note '已核实重试准备分支'
& $dth task show cases
```

到这里，周澄可以领取 `cases`。演示运行到任务解锁即结束。真实团队还要跟进测试用例的制作和验收。

## 如何避免重复发信

下例使用自由空间。管理空间请先核实每位收件人的联系方式。对一次发送的重试使用同一个 `--key`。收件人和抄送人可重复指定，重复对象只收到一份，主送优先。不同内容误用原键时返回 `key_conflict`。完全相同的两条独立消息需要两个不同的键，也可以省略键。

```powershell
& $dth send --to level --to qa --cc lead --subject '复核范围' --message '只重查重试分支。' --key retry-42
& $dth history --limit 10
& $dth inbox --unread --limit 10
```

发件人的成功回执返回消息编号，可用 `show 编号` 查看每个收件人的进度。收件人只看到自己的回执。回复只回给原发件人，不会自动回复全体。多行文本可从标准输入以 UTF-8 传入，例如 `Get-Content -Raw -Encoding UTF8 -LiteralPath $file | & $dth send --to level --stdin`。PowerShell 管道可能添加行尾换行，逐字节交付请登记文件及指纹。

## 增量同步与外部提醒

| 要确认的事实 | 使用的命令 | 结果 |
|---|---|---|
| 目前可执行的工作 | next | 工作、待验版本、未读、更新与待通知人 |
| 我见到过哪些变化 | sync --limit 10 | changes、through 和已确认位置 confirmed |
| 我已处理这一页变化 | sync --confirm N | 推进本人的增量游标，同时取下一页 |
| 需要回看已确认变化 | sync --after 0 | 重读，不回退确认游标 |
| 需要等待依赖 | wait --seconds 45 | 有变化提前返回，超时正常返回空 changes |
| 谁还需要提醒 | pending | 对同一接收者合并，给出当前会话和 through |
| 我已发外部提示 | notified --to 代号 --session 会话 --through N | 只关闭覆盖范围，不代签 |
| 收件人已阅读或接手 | read 或 ack | 更新个人回执，不变更工作阶段 |

确认变化不等于读信。收到信也不等于已开始任务。确认游标必须来自自己的时间线，别人的序号不可使用。当前待提醒列表按接收人合并，通知目标的 session 为空时表示暂时没有活动绑定。重新绑定后再核对。发件人关闭提示前，应独立确认原生发信结果，Hub 无法代为核实。

## 简报和批量回执

### 选合适的读取方式

所有 `next` 形式均为只读，不会标记已读、签收、领取任务或推进游标。已经知道要看正文或审稿时直接读完整版。若先取摘要又逐封打开，可能增加调用次数。

| 使用场景 | 命令 | 实际范围 |
|---|---|---|
| 阅读、返工或验收 | `next` | 保持原有完整结构和正文 |
| 刚接续，快速了解当前工作 | `next --brief` | 所有当前可行动任务、未读标题、个人未确认变化和待提醒人 |
| 已掌握当前工作，只跟进后续变化 | `next --after N` | 读取本人序号 N 之后的变化，只列出本页涉及且当前仍可处理的任务、待验稿和未读信，也可写 `next --brief --after N` |

简报的 `tasks` 只保留任务编号、标题、状态和版本。已提交的文件可从 `reviews[].artifact` 得到 `id` 和 `revision`。必须使用这次提交的修订号核对原件，另有更新版本也不能擅自替换。纯文字交验的 `artifact` 为空，用 `task show 编号` 读取说明。简报 `unread` 只列 `id / sender / subject / isCopy`。用 `show 消息号` 读取正文。

`updates.changes` 按个人序号排列。每条简要索引保留 `sequence / from / kind / reference`。成果发布另列 `revision`。查某条变化的完整说明可用 `sync --after 上次起点`。变化是历史，任务和回执状态以查询这一刻为准。已经被退回的旧稿不会重新成为待验稿。同一任务多次改变时，不同页可能指向它的同一个当前版本。

当前应由本人提醒的事项可能没有对应的本人收件变化。两种简报都会返回当前完整的 `pending`，包括会话和提醒范围，不能因本页没有新信就忽略它。写命令的待提醒建议在最外层 `notify`。两者都不会替代实际宿主提醒。

### 读取一页和下一页

```powershell
$page = (& $dth next --brief --limit 10 | ConvertFrom-Json).result
$page.tasks
$page.reviews
$page.unread
$page.pending
$page.updates.changes

# 只翻页，不确认。先保留并处理当前页，不要用最后看到的序号覆盖尚未处理的内容。
if ($page.updates.hasMore) {
    $following = (& $dth next --after $page.updates.through --limit 10 | ConvertFrom-Json).result
    $following
}
```

- `updates.hasMore` 指本人变化是否还有下一页。用实际返回的 `through` 翻页，不能用记录数相加。没有新变化时，`through` 等于本次读取起点。只使用本人从 Hub 获得的序号。
- 不带 `--after` 的简报按完整邮箱的未读顺序独立限制未读数。若 `hasMoreUnread` 为真，可用 `inbox --unread` 获取剩余信件。这个顺序与变化页不同，`through` 不能当成未读邮件的翻页标记。
- 带 `--after` 时按变化页定位来信，`hasMoreUnread` 为假，后续是否还有变化看 `updates.hasMore`。增量页为空不表示老任务全部完成。丢失接续记录时重新读 `next` 或 `next --brief`。
- `--limit` 是正整数。简报不截断已有可行动任务或待提醒人。未启用工作请求的自由空间沿用原 `next` 格式。管理空间及已使用请求的自由空间另有 `decisions`。带 `--after` 时，只有本页变化涉及且当前仍需本人决定的请求或授权会列入其中。`sync`、`wait` 仍按变化序号读取。

### 把已处理的事项合并提交

假设你已经逐封核对，决定只读甲、接手乙和丙，并且确实处理完本人一整页变化。将下列变量换成该次实际消息号和已处理位置。临时查阅、仅知标题、未核实作者或未处理的信件不要自动加入。

```powershell
$answer = & $dth batch --read $readId --ack $firstId --ack $secondId --confirm $processedThrough --limit 10
if ($LASTEXITCODE -ne 0) { throw '先核对错误代号和原操作，再决定是否重试。' }
$saved = $answer | ConvertFrom-Json
$saved.result.receipts
$saved.result.updates
$saved.notify
```

| 动作 | 结果 |
|---|---|
| `--read 消息号` | 本人已读，已有接手时间不清空 |
| `--ack 消息号` | 本人明确接手并标记已读，首次接手给发件人一条变化，不代替 `task accept` |
| `--confirm N` | 仅确认本人已处理到的 N，与阅读、接手相互独立。允许单独使用 |
| `--limit N` | 仅限制返回的下一页变化，不截断回执 |

至少指定一项处理动作。每封信重复写选项，不用逗号拼接。相同编号只处理一次，同时明确给出 `--read` 和 `--ack` 时按接手处理。以 `receipts[].id` 对应原消息，核对 `readAt / acceptedAt / isCopy`。不要依赖选项顺序。

可先执行 `batch --read 消息甲 --ack 消息乙`，未指定 `--confirm` 时不会推进进度。只有确实处理完截至 N 的全部变化，才应声明 `--confirm N`。Hub 按本人时间线检查序号归属，不能推断成员是否真正完成阅读。确认变化不会代签未读信，仍可能消除对应的待提醒标记。

同一批次中任一消息不可见、本人不是收件人或确认序号不属于本人，整批回滚。参数错误也不会执行。保留原单条命令可分开核实。回执和进度沿用首次处理时间及单调推进语义，重复同一批次不会二次通知。批次没有 `--key`，重试时返回最新可见的变化，结果可能和上一次不同。若进程中断导致结果未知，可先查 `show` 与 `sync`。确认旧页期间到达的新变化会出现在 `result.updates` 或其后续页中，不会自动确认。

## 命令返回与排查

除帮助外，成功写入标准输出的单个 JSON 包含 `ok / workspace / actor / replayed / result / notify`。失败输出写入标准错误，包含 `error.code` 和中文说明。PowerShell 用 `$LASTEXITCODE` 检查退出状态。结果本身仍需根据业务用例验收。

| 退出码 | 含义 | 下一步 |
|---|---|---|
| 0 | 本次调用正常结束 | 查看 result，等待超时和空结果也可能是 0 |
| 2 | 命令参数、身份、工作状态或版本冲突 | 根据稳定错误代号调整 |
| 3 | 存储或 I/O 问题 | 检查数据目录和磁盘，输出丢失时用相同请求号核实 |
| 4 | 内部故障 | 保留最小复现步骤和脱敏诊断 |

- `no_session` 表示当前 shell 未获得宿主会话标识。请在目标 Codex 线程执行员工命令。独立终端可用隔离演示和制作人指定命令。
- `producer_only`、`not_root` 分别表示当前调用来自员工线程、目标不是现任顶层负责人。不要修改线程身份绕过检查。
- `ultra_disabled`、`effort_limit`、`invalid_effort` 分别表示 Ultra 全员禁用、超出授权范围、档位未知或属于其他模式。失败保留原值。
- `effort_unset` 表示缺少明确档位。请制作人或直属主管设置。`wrong_owner` 需核对当前承接人。`invalid_dispatch` 需核对原调度人及请求序号。`not_managed` 表示空间未启用组织管理。
- `not_bound`、`workspace_missing`、`workspace_ambiguous` 分别表示没有当前绑定、空间不存在、同线程关联多个空间。核实实际项目标识和 DTH_HOME。
- `mode_mismatch` 表示已有空间的模式与初始化参数不一致。`unsupported_schema` 表示当前入口不能读该布局。确认程序路径、项目 ID 和数据根目录，不要降低格式号或删除旧库。
- `invitation_required`、`session_not_authorized` 表示新员工邀请或同人接续尚未与本线程匹配。请直属负责人核对代号和会话。
- `not_direct_manager`、`not_manager` 表示无法安排这项工作。可用 `org show` 核实直属关系，改为向主管提交请求。`wrong_decider` 时核对请求当前处理人。
- `contact_required`、`contact_scope`、`grant_inactive` 分别表示需要联系途径、超出约定范围、授权未生效或已结束。请查原任务和 `link show`，包括回复和抄送。
- `stale_impact`、`stale_request`、`stale_grant`、`stale_task` 表示原清单或版本已过时。重新核对涉及的工作，再决定是否继续。不要自动换用最新版本重试。
- `review_conflict` 表示交接会破坏原来的独立验收。`successor_required` 表示没有可用的承接人。先明确责任去向再调整。
- `wrong_actor`、`wrong_state` 表示当前成员或工作阶段不符合这次操作。收稿人和执行人按派工记录确定。
- `stale_session` 表示旧会话与当前绑定不符，先查名册。离岗后待接的工作不会消失。
- 本地数据库放在 `%LOCALAPPDATA%\DevelopmentTeamHub\workspaces\<空间标识摘要>\hub.db`。按需给当前进程设置绝对路径 DTH_HOME。多个进程需要指向同一数据目录。备份时停止该空间所有写入并完整复制该空间目录，恢复前保留当前目录副本。
- 只供同一台可信主机和同一操作系统用户的协作使用。数据库和消息明文保存在本地。会话标识仅用于定位，能控制本机文件或进程环境的人员并不受这些业务边界隔离。不要收录密钥或其他敏感材料。
