# GameCrewKit

**GameCrewKit 是一套让多个 Codex 线程分工做游戏的本地协作工具。** 你在一个对话里提需求。经你授权，AI 项目负责人安排同一项目里的其他线程设计关卡、写代码、画素材、做测试，再把试玩入口和结果交给你。

- [**Playbook · 团队手册**](Playbook/README.md) 写清谁来做、谁来验、什么时候找你拍板。手册也可以单独用。
- [**Hub · 命令行工具**](Hub/README.md) 让同一台电脑上的线程共用任务、消息和交付记录。测试能查到该验哪一版，你不用在几个对话之间来回传话。

**[下载 Win64](https://github.com/elaina42ash/GameCrewKit/releases/latest/download/GameCrewKit-Windows-x64.zip)** · **[复制提示词](#复制提示词)** · [架构](#技术架构) · [目录](#仓库结构)

![傍晚的游戏工作室，画师在拆解举锤动作，同伴正在试这一关。](docs/images/studio.png)

**「巨像第二次举锤，我按了空格，怎么还是挨了一下？」**

负责人可以先让测试复现，再把操作步骤交给程序排查。如果按键一直有效，只是举锤动作让人误判了时机，接下来就该找策划和美术一起看。

我们做游戏时有过一张挺尴尬的分工表。项目负责人那一栏写着「游戏设计、决策、美术、三维表现、界面、整合与交付」。后来把活儿分出去了，才发现交接本身也费时间。拿下面这关举个例子。

## 关卡策划交了 R4，测试怎么还在看 R3？

第六章，玩家第一次遇到会蓄力的敌人。你给关卡策划留了句话。

> 第一下没打断也没关系。让玩家再看一次举锤的动作，给他第二次机会。

顾言交了[初稿 R3](examples/encounter/Encounter-R3.md)。打断成功，敌人踉跄，教学结束。错过时机，锤子落地，提示消失。

主策划唐宁把稿子退了回来。要是玩家站在原地等了半天，敌人再也没有举锤，测试该不该报个 Bug？初稿的最后一格只写了「本轮结束」。

![R3 写到挥击落地就结束了。R4 补上敌人收步时清除旧输入、再次举锤时重新开放打断的两步。](docs/images/retry.svg)

顾言在[修订稿 R4](examples/encounter/Encounter-R4.md) 里补上了这两步。唐宁验收通过后，测试工程师周澄才拿到复核任务。

这时周澄手里应该有**三份材料**。看 [A1](examples/encounter/Pose-A1.md) 确认敌人收步的姿势，翻 R3 找到当初漏掉的分支，再沿着 R4 走一遍，看看连续错过两次还能不能重试。

**R3 是对照，R4 才是这次要验的稿子。** 顾言交稿时指定了版本。哪怕他明天又交了 R5，今天这条提交指向的仍然是 R4。Hub 记下文件位置、修订号和提交人提供的指纹，团队负责把每一稿分开保存。

## 六个人怎么配合

![林岚直接管理主策划唐宁、测试工程师周澄和美术负责人方屿。唐宁带顾言，方屿带苏禾。两位主管同意后，顾言和苏禾可直接核对动作顺序。](docs/images/crew.svg)

那份动作稿是怎么来的？顾言把缺少动作依据的问题交给唐宁。唐宁将同一条请求转给美术负责人方屿，由方屿安排动作美术苏禾出稿。

两位负责人同意后，苏禾和顾言可以直接对着图聊。动作稿一通过，这次直联就结束了。要是顾言还想加一段受击动画，得再找唐宁商量。苏禾不用因为收到一句「顺便做一下」就放下手里的活。

[这次演示](examples/README.md)用了六个人。实际开几个岗位，由负责人看工作量定。同一时间，一个线程只担任一个岗位。

## 在本机跑一遍

完整解压 [Windows x64 版](https://github.com/elaina42ash/GameCrewKit/releases/latest)，在能看到 `TEAM.md` 和 `bin` 的目录打开 PowerShell 7，运行下面这条命令。

```powershell
.\examples\Demo.ps1 -Managed
```

**留意第 5 步。** 初稿被退回时，复核任务继续等待。修订稿通过后，测试才能接手。每个岗位用到的命令都列在[操作手册](Hub/OPERATIONS.md#管理模式实战)里。

脚本用六个模拟身份调用包里的 `dth.exe`，逐份核对样稿。它会在结束后清理临时数据库，全程不会创建真实线程。至于玩家能不能看懂举锤动作，还得把这一关做出来，让人玩一次。

## 复制提示词

在 Codex 里打开**自己的游戏项目**，选一个线程当负责人。挑一段发给它就行，不用自己给每个岗位写提示词。

### 先试试它怎么带队

**发给准备带队的线程。** 只读，不用装 Hub。这段适合手头只有一个想法的时候。

```text
我想请你带队做个教学关。
先读 GitHub 上这份团队手册。
仓库是 elaina42ash/GameCrewKit，
从 TEAM.md 读起。

玩家第一次没拦住巨像的锤子，
我想再给他一次看懂动作的机会。

你会把第一件事交给谁？
假如美术还没交动画，谁能先做？
今天收工前，我能看到什么？

只在这里聊，先别动项目，
也别建线程或联系其他人。
```

### 直接组队，做个我能玩的版本

**发给新项目的负责人。** 把 `D:\GameCrewKit` 换成 [Windows 版](https://github.com/elaina42ash/GameCrewKit/releases/latest) 的解压目录。下面这段会授权本项目组队、通信、使用本机 Hub、制作和测试。只想看方案就用上一段。

```text
你当项目负责人，我来试玩。
先读 D:\GameCrewKit\TEAM.md。

做一间能在浏览器里玩的练习室。
巨像举锤时，我按空格能打断它。
错过了，等它站稳再来一次。
打断成功就收招，按 R 重新开始。

现在开工。人手和分工你定。
我允许你和下级负责人在本项目
创建或复用本轮员工线程。
负责人可以互发消息协调，
给直属成员派工，成员可回报。
跨组先由负责人转达。需要直联时，
双方负责人可授权成员就具体事项
在约定时间内直接沟通。

用本机 Hub 记录分工、交稿和验收。
新团队用管理模式，有旧记录先接续。
你负责带队，制作交给专业岗位。
有人接手后告诉我谁在做什么。
团队可以新建 ParryLab 目录，
只在里面写游戏和测试文件，
用本机浏览器运行、修订和复测。

请没参与制作的人实测三种情况。
第一锤就拦住，第二锤才拦住，
连漏两锤以后再拦住。
没通过就修好再验。
都通过就把试玩入口和结果给我。
做不到的部分直说，别算通过。
```

**怎么知道真的开工了？** 看负责人给出的实际接手记录和第一份可检查的成果。Hub 记录工作，创建和联系线程用的是 Codex。环境不支持时，负责人应说明卡在哪一步。

### 接手、返工和交付

点开你遇到的情况，挑一段发给负责人。把游戏名、按键和问题换成你自己的。

<details>
<summary><strong>接手旧项目</strong> · 先弄清楚游戏做到哪儿了</summary>

发给准备接手的负责人。把 `D:\GameCrewKit` 换成你的解压目录。只读调查，保留原团队和数据。

```text
帮我接手这款 Unity 战棋。
先读 D:\GameCrewKit\TEAM.md。

上次我已经能把人质救出来了，
但不记得撤离那段做到了哪儿。
请查本地首页、交接和实际文件。
如果已有 Hub，核对原空间和身份，
别重新建一支队伍。

告诉我从哪个场景开始，
怎么走到撤离点，最后谁验过。
哪些跑过，哪些还只写在稿里？
先只读，别改项目或联系成员。
```

</details>

<details>
<summary><strong>试玩返工</strong> · 第二锤我又挨了一下</summary>

发给练习室的项目负责人。允许在原任务内复现、修复和复测。

```text
我刚试了练习室，第一锤没拦住。
第二锤我按了空格，还是挨了打。

请让测试先复现，帮我弄清一件事。
是没给第二次机会，按键没生效，
还是画面让我以为已经能按了？

先别调慢怪物，也别放宽打断时机。
确认是原功能的问题就在原范围修，
让测试用同一套操作再试新旧两版。
给我复现步骤和能重试的入口。
```

</details>

<details>
<summary><strong>我来改设计</strong> · 这一段我自己写</summary>

发给项目负责人。调整本轮分工，先交接，暂不动实现。

```text
第二次举锤前怎么提醒玩家，
这段设计我自己写。

请先确认谁还在改这段，
等对方停笔，把当前稿和分歧给我。
其他部分照常做。

我交稿前，先别按旧稿改游戏。
等我发回新稿，你再安排策划复核，
把受影响的任务和后续安排告诉我。
```

</details>

<details>
<summary><strong>查进度</strong> · 我现在能玩到哪一步</summary>

发给项目负责人。只查已有记录，不打断正在工作的成员。

```text
我只有五分钟，想自己试一遍。
查一下当前版本和团队记录，
不用叫大家再报一次进度。

先把能打开的入口和操作发给我。
还玩不到的地方，说清卡在哪儿、
现在谁在跟、有没有事需要我定。
如果只有设计稿，就把稿子给我看。
```

</details>

<details>
<summary><strong>隔天续做</strong> · 从昨天停下的地方继续</summary>

发给原项目负责人。只接续仍在授权范围内的工作。

```text
接着昨天的练习室做。
先看本地交接和 Hub 里的待办，
确认哪一版在用、哪一版还在等验收。

已经有人在改的别重复派工。
能在原授权内继续的，你直接推进。
有两份稿子说法不一致时，
先查最后一次决定，别按文件日期猜。
这轮结束给我看从昨天到今天的变化。
```

</details>

<details>
<summary><strong>验收交付</strong> · 我想拿到测试玩过的那一版</summary>

发给项目负责人。允许在原范围内独立复验并交付本地版本，不发布到外部。

```text
功能先做到这里，验一下练习室。

让没参与这版制作的人从试玩入口进，
先连漏两锤，第三锤按空格，
成功后按 R，这次先别按空格，
看看上一局的按键会不会误触发。

请把实际测过的那一版给我，
附上入口、按键和复验结果。
如果验完又改过，先复测改动的地方。
没测过就标出来，不用上传或发布。
```

</details>

想自己写委托，可以从[制作人首次委托](Playbook/README.md#制作人首次委托)里选出需要的权限。项目里已有的授权和分工以实际记录为准。

## 技术架构

**Codex 运行线程，Hub 共享工作记录。** 各线程按需调用命令行工具 `dth.exe`。Hub 从 `CODEX_THREAD_ID` 识别当前线程，处理完本次命令后退出。它用 C# 和 .NET 10 编写，通过 `Microsoft.Data.Sqlite` 读写本机的 SQLite 数据库。整个套件运行在游戏工程之外，无需部署服务器或安装引擎插件。

![顾言提交 R4，唐宁验收，周澄查待办。三个 Codex 线程分别调用 dth.exe 并取得 JSON。命令行入口组合线程适配器、协作规则和 SQLite 存储。](docs/images/architecture.svg)

### 一份关卡稿怎样交到测试手里

1. **顾言交稿。** 用 `publish` 登记 R4，再用 `task submit` 指定这次交验的版本。Hub 保存文件位置、版本和可选的指纹，原稿留在游戏项目里。
2. **唐宁验收。** 用 `next` 找到待验的 R4，打开原件检查。执行 `task approve` 时，Hub 核对验收人和任务版本。最后一项前置任务通过后，同一笔事务把复核任务从 `blocked` 改成 `ready`。
3. **周澄接手。** 用 `next --brief` 查到待办，领取任务后用 `artifact` 查指定版本。若她的线程已空闲，需要由获授权的成员通过 Codex 提醒她。Hub 不会自行唤醒线程。

### 源码模块与依赖

`Cli` 直接引用其余三个工程。`Adapters.Codex` 和 `Storage.Sqlite` 各自只引用 `Core`。`Core` 自己定义 `IHubDataStorage` 等接口，可以独立于 Codex 和 SQLite 编译。

| 模块 | 负责什么 |
|---|---|
| [`Cli`](https://github.com/elaina42ash/GameCrewKit/tree/main/Hub/src/DevelopmentTeamHub.Cli) | 解析命令，选定工作空间，装配模块。事务提交后返回 JSON |
| [`Adapters.Codex`](https://github.com/elaina42ash/GameCrewKit/tree/main/Hub/src/DevelopmentTeamHub.Adapters.Codex) | 从宿主读取当前线程编号，不读取聊天内容 |
| [`Core`](https://github.com/elaina42ash/GameCrewKit/tree/main/Hub/src/DevelopmentTeamHub.Core) | 处理成员身份、派工、消息、任务依赖与验收 |
| [`Storage.Sqlite`](https://github.com/elaina42ash/GameCrewKit/tree/main/Hub/src/DevelopmentTeamHub.Storage.Sqlite) | 实现存储接口，用事务读写本机的 `hub.db` |

**协作记录留在本机。** 团队用 `DTH_WORKSPACE` 指定项目，用 `DTH_HOME` 指定数据根目录。默认位置是 `%LOCALAPPDATA%\DevelopmentTeamHub`。接手旧项目时先核对原数据位置，再用 `whoami` 和 `next --brief` 查身份和待办。详见[已有项目接续](Hub/README.md#已有项目接续)。

## 仓库结构

**[Windows x64 即用包](https://github.com/elaina42ash/GameCrewKit/releases/latest)** 解压后就能用。把根目录下的 [TEAM.md](TEAM.md) 路径发给负责人。`bin` 目录里有 `dth.exe`、.NET 运行时和 SQLite，使用时保留整个目录。运行上面的演示需要 PowerShell 7。

**从源码构建**需要 .NET 10 SDK。用 `GameCrewKit.sln` 打开解决方案，目标框架统一写在 `Directory.Build.props` 里。四个模块的工程名都保留了 `DevelopmentTeamHub.` 前缀，方便原有项目继续引用。

```text
GameCrewKit/
├─ TEAM.md           线程入口
├─ Playbook/         团队手册
├─ Hub/
│  ├─ README.md      接入说明
│  ├─ OPERATIONS.md  命令示例
│  ├─ ENGINEERING.md 构建步骤
│  ├─ src/           四个模块
│  └─ tests/         回归测试
├─ examples/
│  ├─ Demo.ps1       演示脚本
│  └─ encounter/     关卡样稿
├─ docs/images/      首页配图
├─ tools/            打包脚本
└─ GameCrewKit.sln   解决方案
```

[模块源码](https://github.com/elaina42ash/GameCrewKit/tree/main/Hub/src) · [多进程测试](https://github.com/elaina42ash/GameCrewKit/tree/main/Hub/tests) · [构建指南](Hub/ENGINEERING.md) · [打包脚本](https://github.com/elaina42ash/GameCrewKit/blob/main/tools/BuildWindows.ps1)

[工作交接](Playbook/Handoff.md) · [审查与验收](Playbook/Acceptance.md) · [MIT 许可](LICENSE) · [第三方组件](THIRD-PARTY.md)
