# GameCrewKit · Hub 构建与回归

[套件首页](../README.md) · [Hub 接入](README.md) · [命令示例](OPERATIONS.md) · [组件版本](../THIRD-PARTY.md)

## 从源码开始

以下命令在**源码根目录**执行，使用 Windows x64、.NET 10 SDK 和 PowerShell 7。首次还原需要能取得锁文件列出的包。本地已解压的 Windows 包包含运行时和示例，可以直接按[第六章演示](../examples/README.md)操作。即用包不含开发工具或源代码。

```powershell
dotnet restore GameCrewKit.sln --locked-mode
dotnet build GameCrewKit.sln -c Release --no-restore -p:GenerateDocumentationFile=true
$checks = './Hub/tests/DevelopmentTeamHub.Tests/bin/Release/net10.0/DevelopmentTeamHub.Tests.dll'
$candidate = './Hub/src/DevelopmentTeamHub.Cli/bin/Release/net10.0/dth.exe'
dotnet $checks $candidate
pwsh -NoProfile -File ./examples/Demo.ps1 -Executable $candidate -Managed
pwsh -NoProfile -File ./examples/Demo.ps1 -Executable $candidate
```

解决方案同时列出手册、样稿与维护脚本。`Playbook/` 维护方法，`Hub/src/` 维护程序，`Hub/tests/` 验证程序，`examples/` 用随包样稿示范两者怎样一起使用。产品名统一为 GameCrewKit。保留 `DevelopmentTeamHub.*` 项目、程序集和命名空间供原有项目引用，日常命令仍用 `dth`。程序不读取手册内容来授予权限。

## 制作 Windows 包

选择新的空输出目录。下面使用 `artifacts/local-build`。已有输出时另选目录，避免覆盖前次结果。

```powershell
pwsh -NoProfile -File ./tools/BuildWindows.ps1 -OutputDirectory ./artifacts/local-build
```

构建脚本按锁文件还原，检查编译和 XML 注释，发布自带 .NET 运行时及 SQLite 的 Windows x64 程序。只收录套件手册、命令说明、演示样稿、运行时和许可清单。输出目录包含 `GameCrewKit-Windows-x64.zip`、外部 SHA-256 校验文件和 `GameCrewKit/`。核对脚本退出码和实际测试结论后再分发。

```powershell
$folder = './artifacts/local-build'
$zip = Join-Path $folder 'GameCrewKit-Windows-x64.zip'
$expected = (Get-Content -LiteralPath "$zip.sha256" -First 1).Split(' ')[0]
(Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash -eq $expected
```

包内 `SHA256SUMS.txt` 列出除清单自身之外的相对路径及指纹。指纹用于核对交付内容是否相同。

## 职责

| 模块 | 拥有的能力 | 不承担的职责 |
|---|---|---|
| Core | 成员接续、组织与调度、工作请求、联系授权、消息、任务与成果验收 | 具体桌面客户端、数据库驱动 |
| Storage.Sqlite | 数据库布局、事务、条件更新、查询和持久化 | 组队、权限批准、实际文件验收 |
| Adapters.Codex | 把宿主 CODEX_THREAD_ID 适配为会话编号 | 读取聊天内容、配置客户端或代替用户授权 |
| Cli | 解析参数、装配一次调用、组织事务和 JSON 输出 | 运行后台进程或代替成员作专业判断 |
| Tests | 以多进程调用交付入口，验证外部可观察结果 | 改动真实工作空间或模拟外部发信成功 |

## 可选组织管理

1. `IHubDataStorage` 提供可选的 `Organization` 和 `WorkRequests` 能力。未实现扩展的既有存储默认维持自由协作。SQLite 在工作空间身份检查后按数据库布局选择组织能力。CLI 只负责装配，管理约束由 Core 执行。
2. 自由空间的 `PRAGMA user_version` 仍为 1。第一次真正使用工作请求时才增加请求和步骤两张表，不重写原有记录。管理空间只有显式 `init --managed` 才能新建，格式为 2。两者不做隐式转换，只支持自由空间的旧入口遇到格式 2 应拒绝读写。两个模式分开数据目录便于旧工具按线程查找。
3. 成员代号持有稳定身份。组织关系由任职表中的直接上级及带队资格表示。部门和岗位是显示字段。组织调整在写事务内复核最新人员、任务、邀请、请求、等待方、授权及组织版本。清单指纹只检查内容变化，操作者权限单独判断。
4. 请求保留原报告人和原始证据。当前联系人、处理人和决定可随转交变化，并追加版本步骤。转为正式任务时，建单和请求决定共同提交。已转单的请求按关联工作实际状态推导 `fulfilled`，自由空间由旧客户端完成的任务同样可回查。
5. 有限直联只适用于指定人员和任务。主管会签、撤销及随任务或任职变更的关闭在写事务内完成。时限转换为统一的 UTC 时间并在使用时重新判断，不依赖后台进程。回复沿原信重新检查。普通文字的约定由执行人自行判断，业务权限不隔离能够直接访问本机文件或进程环境的人。
6. 事务内产生的工作变化进入目标成员时间线。无日常联系时由有权的主管承接提醒。`relay.pending` 是提示主管重新查询的变化，不含私信。`pending` 和 `notified` 按当前关系、授权与目标会话核对。Hub 不主动调用宿主接口。

## 推理强度的执行边界

1. `HubSystem` 从本次事务读取有效任职、直属关系、当前会话和工作版本。`ReasoningEffortRules` 只接收档位与是否享有顶层例外，逐项判定允许值。任何人都不能使用 Ultra，未知值和持续工作模式不能用作档位。没有明确设置时 `show` 返回 `unset`，生成实际请求会失败。
2. 制作人通过独立终端对指定工作空间中的现任顶层负责人写入 `producer` 决定。带有宿主线程身份的命令不能走此入口。该检查依赖本机互信，不能防止能够清除环境标识、修改本地文件或直接访问数据库的进程冒充操作者。顶层换人后重新指定，不根据成员显示名、负责人资格或历史会话授予高档位。
3. `IEffortDataStorage` 是可选扩展。SQLite 只在管理空间首次写入时按事务创建 `effort_entries` 及索引，不更改原布局号、原表列或旧查询结果。按代号、工作编号及序号取最新配置，清除也是一次决定。常规配置跟随稳定代号，任务档位还核对当时的直属负责人、组织版本与工作步骤，因此原程序先改派再派回也不会恢复旧临时设置。建单和转单携带的档位失败会使整个事务回滚。
4. `prepare` 和 `dispatch` 生成本次宿主调用所需的档位及目标参数，不接受幂等键，避免返回已失效的旧调度。CLI 在提交前通过 `CodexEffortAdapter` 映射参数，提交后才返回。原有 `pending` 合并和 `notified` 的覆盖范围不变。非直属转达只能核对当前允许的普通提醒。
5. 请求的 `verification` 初始为 `unverified`。人工 `report` 单独追加并引用原请求，不覆盖原始记录或工作状态。宿主负责选择模型、接受参数和执行回合，Hub 不会写全局设置或直接发信。真实宿主验证需要制作人授权及实际线程证据。

### 隔离回归

常规套件和 `--managed` 都包含推理检查。只运行本项时，沿用上方的 `$checks` 和 `$candidate`。第二条命令的 `$managedBaseline` 必须指向**已支持管理空间、尚未增加强度命令**的程序，例如提交 `f308d4f` 构建的入口。它与下文 `--compat` 所需的自由空间旧版不同。

```powershell
dotnet $checks --effort $candidate
dotnet $checks --effort-compat $managedBaseline $candidate
```

检查覆盖全员禁用 Ultra、直属配置与越级拒绝、顶层交接、临时覆盖、调组往返、接续后拒绝旧会话、代转范围、并发重放、非法转单回滚和新旧程序交替访问。用例只在独立数据根中模拟员工与制作人入口，不会修改真实线程。

## 持久化和并发

1. 稳定成员代号与会话分离。按原始工作空间标识生成目录摘要并核对数据库内部标识。未指定空间时只接受唯一匹配。旧线程和新线程交替时，在写事务内检查当前绑定。
2. SQLite 使用本机文件和默认回滚日志。短写事务先取得写权限再读。读取、等待和宿主发信不持有长写锁。数据库内部的主键、外键和生效会话唯一索引共同保证记录关系。
3. 同一笔写入在一个事务中登记业务结果、成员增量、提醒建议和可选请求号。发送只写一份正文，重放表保存凭据。命令行输出失败时可按原键查询原结果。幂等键范围是一个空间中的一个成员。目标顺序变化不会使同一批人变成另一份发送请求。
4. 变化以工作空间内递增序号排序，成员只能确认自己实际拥有的序号。每名成员记录一个确认位置。同步检查点不替代读信、接手或验收。主动提醒按当前提示人和接收人合并，使用当时实际投递的会话及最高序号收尾。
5. 每次操作均重新核对工作版本。新工作只引用已存在的前置任务，完成后在同事务内核实所有直接下游。交接改变承接成员，不绕过前置条件。验收快照引用明确版本。版本号表示特定任务的状态修订次序，与成果编号和软件版本无关。

## 工作状态

| 当前 | 可执行动作 | 后续 |
|---|---|---|
| blocked | 最后一项前置通过 | ready |
| ready | 当前承接人 accept | active |
| active | 当前承接人 submit | submitted |
| submitted | 指定验收人 return 或 approve | ready 或 done |
| blocked、ready、active | 自由空间由原派工人或承接人 handoff，管理空间由双方直属负责人 handoff | 保持 blocked 或重新 ready |
| 任何未结任务 | 管理空间的现任直属主管调整验收人 | 状态与已交成果保留，任务版本递增 |

文本提交有交付说明，文件提交有确定的成果代号和版本。个人信件和回执按收发关系可见。任务、请求、组织记录、直联约定和成果供同空间团队查阅。同一用户能控制的本机进程共享信任边界。本工具不适合互不信任的多租户部署。

## 执行验收

运行上方的控制台集成测试。测试以独立进程调用真实发布入口，失败返回非零值并指出用例。可将同一套测试指向解压副本。测试还会在独立临时工作空间验证并发发送、幂等提交、版本竞争、退回、重复验收、订阅、会话替换、离岗后投递、恢复及多空间隔离。

真实 Codex 交互需另行验证。建议在用户授权的同一项目创建隔离成员，确认各自的线程标识、名册和项目 ID，先故意遗漏一项验收依据并退回，再复用原线程复验。先尝试旧版验收，必须看到 stale_task，再确认当前待验稿与实物一致。下游只在审批通过时解锁。结束时先留好证据，成员自行 leave，再由有权的主持人归档相应验收线程。

运行时升级时一并核对根目录的组件版本、打包脚本、NuGet 锁文件与许可证。当前格式为工作空间内独立的 SQLite 数据库。工具不会在读到不兼容布局时自动重建。

### 管理模式与双向兼容检查

下文沿用上方定义的 `$checks` 及 `$candidate`。默认集成套件包含自由和管理两种模式。只跑组织回归时用 `--managed`。新旧入口验证时，`$baseline` 指向原来只支持自由空间的旧 `dth.exe`。已经支持管理空间的旧包会读懂布局 2，不适合作为这个拒绝访问用例的对照。`$candidate` 指向新 `dth.exe`。所有身份和空间均由测试程序在隔离目录构造。

```powershell
dotnet $checks --managed $candidate
dotnet $checks --compat $baseline $candidate
pwsh -NoProfile -File examples/Demo.ps1 -Executable $candidate -Managed
```

组织回归包括越权派工与改派、代理转达、直联会签与真实时间到期、下级与请求移交、接替回滚、姓名更正、待验稿及下游等待关系。兼容检查往返读写自由空间、验证原结果结构，并用旧入口实际尝试访问管理空间。演示脚本中的虚构会话只传给子进程，不能据此认定已经通过真实 Codex 线程验收。

### 批量回执与简报的回归检查

`batch` 和单封回执共用原有收件权限、首次接手通知和时间戳。CLI 在一个写事务中处理明确列出的消息，再提交可选的进度。遇到不可见消息或不属于本人的确认序号，已执行的回执、通知和进度都必须回滚。`next --brief` 与 `next --after N` 只读取当前事务的快照。探测下一页多读的记录不得计入本页的 `through`，待提醒人也不能被本人收件序号过滤。

编译 Release 后，可把两个已有的 CLI 入口传给测试程序。两个入口可以是独立运行包中的 `dth.exe` 或构建输出中的 `dth.dll`。下面的两个变量需指定为实际文件路径。

```powershell
dotnet $checks --compare $baseline $candidate
```

程序用五个隔离空间依次运行原包、候选包原命令、只合并回执、只缩短依赖查询、两者合用。每组由五个模拟身份完成四项准备、汇总和独立复查，包含六次退回。实际读正文与验收时仍用完整版。任一组的任务结果、版本、收件状态或提醒与预期不符就以非零状态结束。

每组输出一行 JSON。`calls` 是实际 CLI 调用数，`bytes` 是成功响应的完整 JSON 按 UTF-8 计算的字节数，不含行末换行符。`accepted` 和 `copies` 分别统计签收和抄送已读。数据包括建组和收尾核对，只反映该固定流程，不用于估算真实线程的上下文消耗或响应延迟。
