# 路线图

> 更新日期：2027-01-01
> 状态：阶段 0 骨架完成；Windows 真实游戏启动已由维护者验证；三平台 CI 已通过（2027-01-01）。版本隔离、加载器注入与 Linux/macOS 真机游戏启动待后续阶段。

技术选型已确定：**.NET 10 / C# / Avalonia 12 / ProjBobcat 2.1.2**，采用 Core / Platform / Backend / Desktop 分层。总规划见团队规划文档；本文件记录本仓库的实际进度与下一步。

## 阶段 0：骨架与验证（当前）

| 事项 | 状态 | 说明 |
| --- | --- | --- |
| 新建独立仓库，`main` 分支 | ✅ | 不迁移旧 PCL fork 的代码与资源 |
| 解决方案、分层项目、集中包版本管理、统一构建属性 | ✅ | `FoxesLauncher.Desktop.slnx`、`Directory.*.props`、`global.json` |
| Avalonia 12 外壳、暖色主题、侧边栏导航与三页面 | ✅ | Fluent 2 + 自定义按钮/导航主题；图标为 Lucide + 原创狐狸标志 |
| 组合根、DI、Serilog、设置持久化与校验 | ✅ | `HostApplicationBuilder`、`JsonSettingsService`、便携模式 |
| 接入 ProjBobcat：扫描本地版本 | ✅ | 原版/Forge/NeoForge/Fabric/Quilt/OptiFine/LiteLoader 识别、损坏版本标记 |
| 接入 ProjBobcat：离线启动、日志、退出状态 | ✅（合成验证） | 使用合成版本目录 + 模拟 Java 运行时验证了成功、失败、日志与状态恢复 |
| 170 项自动化测试 | ✅ | Core 76 / Platform 35 / Backend 36 / Desktop 23；含快速退出竞态与多类脱敏回归 |
| GitHub Actions 三平台构建、测试、发布 | ✅ | [运行 #53151462854](https://github.com/FoxesLauncher/FoxesLauncher-Desktop/actions/runs/53151462854) 在 win-x64 / linux-x64 / osx-arm64 上全部通过，并上传 3 个自包含构建 artifact |
| 真实游戏启动验证（Windows 本机） | ✅ | 维护者使用 `D:\PCL2\.minecraft\versions\EndlessMC` 验证启动正常；版本隔离与加载器注入尚未实现，modloader 不会自动加载 |
| Linux / macOS 真机游戏启动 | ⏳ 待进行 | CI 已验证构建、170 项测试与自包含发布；尚未在真机上启动游戏 |

**阶段 0 出口标准**：Windows 真实启动 ✅；三平台 CI ✅；Linux/macOS 真机启动仍待验证。版本隔离与加载器注入应在阶段 1 中补全后再做完整的 modloader 验证。

## 阶段 1：MVP 启动器

目标：普通玩家可以只用本启动器完成“安装原版 → 选 Java/内存 → 登录 → 启动 → 下载资源”的闭环。

- **资源补全与校验**：启动前检查 libraries / assets / natives / 客户端 jar；缺失时提供补全；复用 ProjBobcat 的 `DefaultResourceCompleter` 与 `IResourceInfoResolver` 实现；下载源可选官方 / BMCLAPI；接入 `IHttpClientFactory`。
- **版本安装**：读取 Mojang version manifest，安装原版版本；随后支持快照与旧版本。
- **Java 管理**：自动下载/安装合适的 Java（Mojang Runtime Manifest 或 Adoptium API），优先使用系统已装的 Java；按版本要求强制/建议匹配。
- **账号**：微软 OAuth（设备码/浏览器）、离线账号、外置登录（Yggdrasil / authlib-injector）；多账号；凭据使用系统安全存储；完整审计日志脱敏。
- **启动设置**：游戏窗口分辨率、JVM 参数、GC 选择、内存推荐（根据系统内存）、版本隔离默认策略与目录说明。
- **实例管理（基础）**：重命名、删除（带确认）、打开实例目录；解析版本继承与加载器。
- **错误体验**：启动前检查失败项；常见错误（Java 版本、资源缺失、内存过大）给出可操作提示；日志导出前做敏感信息清理。
- **真实客户端验证**：Windows 原版 1.20.x + 一个现代加载器；Linux 至少一次启动。

## 阶段 2：加载器与资源下载

- Forge（新旧）、NeoForge、Fabric、Quilt、OptiFine、LiteLoader 安装。
  - 优先复用 ProjBobcat 的 Forge/Fabric/Quilt/OptiFine/LiteLoader 安装器；NeoForge 仅有版本模型，需要自研安装适配或引入 CmlLib 的安装器作为补充。
- CurseForge / Modrinth 资源浏览、搜索、筛选与下载：
  - 需要申请 CurseForge API Key（通过环境变量/本地配置提供，不提交仓库）；
  - 或先做 Modrinth，再接 CurseForge。
- 整合包安装/导入、导出（阶段 4 前可先做安装）。
- 实例内容管理：Mod、资源包、光影、数据包、存档（查看/启用/删除/备份）。

## 阶段 3：PCL2 体验对齐

- 日志解析与崩溃分析（ProjBobcat 提供 LogResolver / DefaultLogAnalyzer，需做 UI 呈现与归因文案）。
- 外置登录的更多形态（统一通行证/Nide8 等，取决于合规与接口可用性）。
- 服务器列表与 Ping（MOTD、延迟、玩家数；ProjBobcat 有相关能力）。
- 自动更新（基于 FoxesUpdater 体系或独立更新源；需要签名/校验设计）。
- 下载源测速与切换、多线程任务管理、失败重试与断点续传体验。
- 主题/自定义背景/字体/音效（全部使用自有或合规素材）、深色与高对比度主题、多语言。
- 首页可定制组件、启动器通知与公告。

## 阶段 4：扩展

- EasyTier 联机模块。
- 整合包导出、皮肤管理、更多高级设置。
- 与移动端共享设计规范与品牌资源。
- 插件/扩展机制（在核心稳定后评估，避免过早抽象）。

## 近期工程待办（阶段 0.5）

按优先级：

1. **版本隔离、加载器注入与启动前检查**：真实游戏已可在 Windows 启动，但尚未按实例隔离游戏目录，也不会自动加载 Forge/Fabric 等 modloader；需补齐实例隔离与加载器参数，并增加“启动前 classpath/资源完整性”提示。Linux/macOS 真机启动验证排在其后。
2. **CI 持续维护**：三平台工作流已通过并上传自包含产物；后续按需增加签名/Release 发布、依赖锁定、缓存与覆盖率，PR 检查保持开启。
3. **提升后端健壮性**：
   - 启动前检查 Java 可执行文件、版本目录 JSON、客户端 jar/libraries 是否存在；
   - 把内部 `LaunchSession` 提升为 Core 的 `IGameSession`（Exited/Kill/状态），并增加后端级重复启动互斥；
   - 为游戏进程退出与 App 退出顺序补充集成测试；
   - 评估替换 ProjBobcat 的档案存储 / 版本定位器：当前 locator 构造器仍会读写 `launcher_profiles.json`，只读目录或损坏档案缺少可操作的 UI 诊断，扫描与启动准备并发写档案也有风险；
   - 支持经校验的 `JAVA_HOME`/手动路径选择，并在设置页显示检测列表可直接选择。
4. **账号与安全基础**：先实现系统凭据库封装与日志脱敏测试，再接微软 OAuth；确保 refresh token 永不进入日志。
5. **API 稳定与测试**：
   - 增加 Avalonia headless 冒烟测试（窗口可加载、三页导航、关键按钮状态）；
   - 继续补齐无障碍：表单标签关联、live region、日志可复制、键盘导航测试；侧边栏与图标按钮名称、主要文字对比度已在骨架阶段处理；
   - 将 UI 文案、颜色抽取为资源，准备多语言与主题；
   - 把 Backend/Core 的中文错误文案改为错误码 + 参数，由 UI 负责本地化；扫描结果改为 `Items + Warnings/Errors`，区分“无版本”和“读取失败”。
6. **下载架构**：设计 `IResourceInstaller` 与任务队列；把 ProjBobcat 的下载/Mod API 接入组合根。
7. **配置体验**：游戏目录选择器、Java 选择下拉、默认目录说明、配置迁移/版本字段、导入旧配置。
8. **可观测性**：用户可控的日志级别与诊断导出（自动脱敏），崩溃报告入口。
9. **产品化**：单实例、更新检查、发布流水线与签名、版本信息、贡献指南。

## 决策记录（摘要）

| 决策 | 选择 | 理由 |
| --- | --- | --- |
| 目标框架 | `net10.0` | ProjBobcat 2.1.2 当前稳定版目标；Avalonia 12 支持；SDK 11 可构建；避免直接跟随 `master` 的 .NET 11 API 变动 |
| 启动核心 | ProjBobcat 2.1.2 | 与 PCL2 后端功能对应度最高；MIT；如需替换，Core 的 `IGameLauncher` 已隔离 |
| UI 框架 | Avalonia 12.2.2 + Fluent 2 | 跨平台、编译绑定、主题控件成熟；用自有控件主题降低对内部模板的耦合 |
| 架构 | Core / Platform / Backend / Desktop + 接口边界 | 启动核心、平台能力、业务规则、UI 独立演进；便于单测 |
| DI / 日志 | Microsoft.Extensions.Hosting + Serilog | 熟悉的 .NET 生态；预留 `IHttpClientFactory` 与 Hosted Service 给下载/更新 |
| 设置 | JSON 文件 + 校验 + 原子写入 | 透明、可手工修复；不存敏感凭据；后续账号数据另用安全存储 |
| 离线账号 | 进程内解析器，不落盘 | 避免 2.1.2 默认解析器缺陷与对游戏目录的写入；骨架阶段足够 |
| 测试 | xunit.v3 + 分层单测 | 轻量、跨平台；避免骨架阶段引入 UI 自动化复杂度 |
