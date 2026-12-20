# GameCrewKit

**AI 游戏开发团队协作套件**

你担任制作人，提出想让玩家获得的体验。AI 项目负责人据此组建团队，安排策划、程序、美术和测试协作，跟进到一个你能亲自检查的版本。

[给 AI 负责人的接入卡](TEAM.md) · [团队手册](Playbook/README.md) · [本地协作工具](Hub/README.md) · [试跑六人关卡评审](examples/README.md)

## 从一项游戏需求开始

> 第六章第一次遇到蓄力敌人。玩家错过打断时机后，应该还有一次看懂动作、重新尝试的机会。

这句话会影响关卡分支、动作提示和测试方式。GameCrewKit 把两件事放在一起。**Playbook** 帮助团队决定谁负责、谁能调整范围、拿什么验收。**Hub** 让每个线程查到该接的任务、正在等的输入和这次要核对的稿件。

| 制作人关心的事 | 团队如何处理 | 可以检查的结果 |
|---|---|---|
| 第一次失败后，玩家接下来能做什么？ | 关卡策划画出成功、错过、重试三条路径 | [关卡修订稿 R4](examples/encounter/Encounter-R4.md) |
| 还没拿到带时间信息的动画，哪些结论可信？ | 动作美术先交姿势顺序，保留待测时长 | [动作依据 A1](examples/encounter/Pose-A1.md) |
| 修订是否真的补上了缺口？ | 测试岗对照旧稿和修订稿独立复核，负责人按证据收稿 | [从退回到复核的全过程](examples/README.md) |

这是设计评审示例。玩家是否真的看懂了提示，还需要可玩版本和试玩观察。

## 第一次使用

**已经拿到 Windows 包**　完整解压，保留 `bin` 和其他目录。把根目录 `TEAM.md` 的绝对路径交给项目负责人，由它组织团队并操作工具。套件自带运行时。文档和演示可离线阅读或运行。

**拿到源码**　可以直接阅读手册。需要本地工具时，按[构建说明](Hub/ENGINEERING.md)生成 Windows x64 包。运行记录留在本机，不需要服务端、游戏引擎插件或修改用户级规范。

**想先看看团队怎样合作**　在解压目录打开 PowerShell 7，运行六人演示。它使用临时数据和虚构成员，不接触你的真实员工线程或游戏项目。

```powershell
pwsh -NoProfile -File ./examples/Demo.ps1 -Managed
```

## 给项目负责人的第一条消息

把方括号替换成你的实际情况。已经有委托的团队先接续当前工作，保留原有权限和采用版本。

> 请担任《[游戏名]》的 AI 项目负责人，读取 [GameCrewKit 的 TEAM.md 绝对路径]，核对 [本地项目入口]。这轮希望玩家能 [具体体验]，请交付 [可检查的结果]。可操作范围是 [项目资料、线程与验证权限]，需由我决定的是 [保留事项]。请先核实已有成果，指出谁维护、谁复核、当前还缺什么，在授权内组织团队跟进到 [结束条件]。

需要委托负责人实际创建线程、派工和跨组通信时，使用[完整委托示例](Playbook/README.md#制作人首次委托)，按需保留许可。仓库中的文字本身不授予权限。

## 按角色进入

| 你当前负责 | 先看这里 |
|---|---|
| 确认目标、授权和交付 | [负责人边界](Playbook/Leadership.md) · [如何验收](Playbook/Acceptance.md) |
| 建立或调整团队 | [组织与调整](Playbook/Organization.md) · [专业分工](Playbook/Roles.md) · [成员与线程](Playbook/Members.md) |
| 接手、协作或换人 | [任务](Playbook/Tasks.md) · [通信](Playbook/Collaboration.md) · [交接](Playbook/Handoff.md) |
| 维护采用版本和决策 | [项目首页](Playbook/Information.md) · [决策](Playbook/Decisions.md) · [成果](Playbook/Artifacts.md) · [迭代](Playbook/Iteration.md) |
| 操作工具或维护源码 | [命令示例](Hub/OPERATIONS.md) · [工程与回归](Hub/ENGINEERING.md) |

## 现有团队与使用边界

- 原 DevelopmentTeam 的协作内容现在位于 `Playbook/`。原 DevelopmentTeamHub 的本地工具现在由 `Hub/` 维护。既有 `dth` 命令、数据目录和工作空间模式继续有效，详见[已有项目接续](Hub/README.md#已有项目接续)。
- Hub 面向同一台可信电脑上的 Codex 项目线程，使用本地 SQLite。它不会自行创建线程、唤醒空闲成员或读取其他线程的聊天记录。实际发信和线程管理由获得授权的成员通过宿主完成。
- 团队方法可以用于不同引擎。游戏源文件、真实名册、项目授权和验收材料留在本地。工程的开发规范沿用项目自己的约定。

[MIT 许可证](LICENSE) · [随包组件与许可](THIRD-PARTY.md)
