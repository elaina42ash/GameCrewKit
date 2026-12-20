# 第六章 · 首次打断教学

[套件首页](../README.md) · [对应的手册任务](../Playbook/Tasks.md) · [逐步操作](../Hub/OPERATIONS.md#管理模式实战)

**制作人的要求**　第一次错过打断后，玩家还有机会观察敌人并重试。先交设计稿和复核依据，动画时长和实际学习效果留待可玩版验证。

先读[初稿 R3](encounter/Encounter-R3.md)。玩家错过后，敌人完成挥击。下一次打断机会从哪里开始？如果你也找不到，已经发现了本轮要复核的问题。

## 在本机跑一次

在解压后的 GameCrewKit 根目录使用 PowerShell 7。演示运行真正的 `dth.exe`，使用临时工作空间与虚构身份，核对随包样稿的实际文件内容。结束后清理演示数据。不会创建、唤醒或联系真实成员。

```powershell
pwsh -NoProfile -File ./examples/Demo.ps1 -Managed
```

### 这次由谁负责

手册中的小组由项目负责人直接带队。这里演示小组扩编后的同一项设计工作，新增主策划和美术负责人。项目负责人只需协调目标、安排复核与收稿。

```text
林岚  lead    项目负责人
├─ 唐宁  design  主策划
│  └─ 顾言  level   关卡策划
├─ 方屿  art     美术负责人
│  └─ 苏禾  motion  动作美术
└─ 周澄  qa      测试工程师
```

### 运行时看什么

| 工作 | 谁决定 | 可以核对的结果 |
|---|---|---|
| 顾言发现缺少动作依据 | 唐宁转交原请求 `order`，方屿给苏禾派 `pose` | 请求保留原始证据，关联一项正式任务 |
| 两人核对动作顺序 | 唐宁提出直联 `cues`，方屿会签 | 直联限 `pose`，验收后关闭。[A1 只有姿势顺序](encounter/Pose-A1.md) |
| 顾言交设计任务 `branch` | 唐宁退回 [R3](encounter/Encounter-R3.md)，核实 [R4](encounter/Encounter-R4.md) 后接收 | 旧稿保留。退回期间 `review` 仍等待输入 |
| 周澄独立复核 | 林岚核对复核依据并收稿 | 核对 A1、R3、R4 的具体文件与修订号，区分此次已验证和留待实测的内容 |

演示中的专业判断按预设情节执行，程序验证的是工作流、依赖、版本和指纹。运行成功不能证明玩家掌握了打断操作。真实工作按[验收手册](../Playbook/Acceptance.md)查参与人、实测范围和证据。

## 只试基本通信

省略 `-Managed`，运行三人的自由空间演示。它展示主送与抄送、工作交接、交稿和依赖解锁。此处承办人自行转派的操作只用于自由模式，管理空间由直属负责人决定。

```powershell
pwsh -NoProfile -File ./examples/Demo.ps1
```

从源码运行时，先用 Release 构建，再为脚本补上 `-Executable ./Hub/src/DevelopmentTeamHub.Cli/bin/Release/net10.0/dth.exe`。
