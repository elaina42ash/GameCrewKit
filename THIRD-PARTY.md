# 随包组件

下列组件用于 Windows x64 自包含交付。软件本身不依赖 Unity、AI 模型或远程数据库。实际版本以程序目录中的 `dth.deps.json` 和 `dth.runtimeconfig.json` 为准。

| 组件 | 使用方式 | 随包声明 |
|---|---|---|
| Microsoft.NETCore.App.Runtime.win-x64 10.0.16 | 自包含 .NET 运行环境 | 运行时包内的 LICENSE.TXT、THIRD-PARTY-NOTICES.TXT，打包时复制为 licenses/dotnet-runtime-*.txt |
| Microsoft.Data.Sqlite 和 Microsoft.Data.Sqlite.Core 10.0.16 | SQLite 数据访问 | [MIT 原文](licenses/Microsoft.Data.Sqlite-LICENSE.txt) |
| SQLitePCLRaw 2.1.14 的 core、bundle_e_sqlite3、provider.e_sqlite3、lib.e_sqlite3 | 数据库平台适配和原生组件 | [Apache-2.0 原文](licenses/Apache-2.0.txt)，Copyright 2014-2024 SourceGear, LLC |
| SQLite | 嵌入式数据库引擎 | [SQLite 项目声明](https://sqlite.org/copyright.html) |

组件来源为 [NuGet](https://www.nuget.org/packages/Microsoft.Data.Sqlite/10.0.16)、[Microsoft.Data.Sqlite 源码许可](https://github.com/dotnet/efcore/blob/v10.0.16/LICENSE.txt)、[SQLitePCL.raw](https://github.com/ericsink/SQLitePCL.raw) 和 [Apache 软件基金会](https://www.apache.org/licenses/LICENSE-2.0.txt)。不包含实际项目数据或 Codex 客户端。
