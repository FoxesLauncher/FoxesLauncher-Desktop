# 架构说明

> 适用范围：FoxesLauncher Desktop v0.1.0 骨架（2027-01）
> 相关文档：[README](../README.md) · [路线图](roadmap.md)

## 1. 目标与边界

FoxesLauncher Desktop 是一个全新的 Minecraft 启动器，不基于 PCL2 源码或资源。骨架阶段的目标是：

1. 用 **Core / Platform / Backend / Desktop** 四层明确边界，使启动核心和 UI 可以独立演进；
2. 选定 **.NET 10 + Avalonia 12 + ProjBobcat 2.1.2**，并用一条真实的纵向切片验证；
3. 为后续下载、账号、实例、加载器等模块提供可扩展的入口，而不是一次性堆叠功能。

**非目标（当前阶段）**：微软在线账号、整合包导出、崩溃分析、自动更新和联机；加载器安装、实例管理（含实例备份与恢复）、启动前自动补全、基础 Modrinth 搜索/安装/历史版本选择/重复 mod 检测与清理/缺失依赖检查与补装/更新、Modrinth 整合包导入与基于 Yggdrasil/authlib-injector 的外置登录已作为阶段 0 的纵向切片实现。

## 2. 分层与依赖规则

```text
┌──────────────────────── FoxesLauncher.Desktop ────────────────────────┐
│ Avalonia Views / ViewModels / Styles / AppHost（组合根）              │
└───────────────┬──────────────────────┬───────────────────────┬────────┘
                │                      │                       │
                ▼                      ▼                       ▼
     FoxesLauncher.Backend     FoxesLauncher.Platform    FoxesLauncher.Core
     ProjBobcat 适配          路径、Java 发现与探测      模型、接口、设置、校验
                │                      │                       ▲
                └──────────────────────┴───────────────────────┘
```

| 项目 | 职责 | 允许依赖 | 明确不允许 |
| --- | --- | --- | --- |
| `FoxesLauncher.Core` | 领域模型；`IGameLauncher`、`IJavaRuntimeProvider`、`ISettingsService`、`IAppPaths`、`IModCatalogService`、`IExternalAccountService`；设置与校验；Java 选择纯策略 | BCL、`Microsoft.Extensions.Logging.Abstractions` | Avalonia、ProjBobcat、平台 API 封装 |
| `FoxesLauncher.Platform` | `AppPaths`（各平台目录与便携模式）、`JavaRuntimeProvider`（候选路径 + 进程探测 + 输出解析） | Core、DI/Logging 抽象 | Avalonia、ProjBobcat |
| `FoxesLauncher.Backend` | 实现 `IGameLauncher`、`IModCatalogService`、`IExternalAccountService` 等：ProjBobcat 版本扫描、启动参数映射、离线/外置 Yggdrasil 认证与 authlib-injector、事件与日志、会话生命周期、实例备份与恢复、Modrinth 搜索、安装、历史版本选择、重复 mod 检测与清理、缺失依赖检查与补装、更新、Modrinth 整合包导入 | Core、ProjBobcat、DI/Logging 抽象 | Avalonia、视图模型 |
| `FoxesLauncher.Desktop` | 组合根、依赖注入、Serilog、Avalonia 外壳与主题、页面与 ViewModel、导航 | 全部 src 项目、Avalonia、CommunityToolkit.Mvvm | 直接调用 ProjBobcat API |

`Core` 的接口是实现替换的接缝：以后要引入 CmlLib.Core、整合包安装器、更多 Java 下载源，都可以作为新的 Backend / Platform 实现接入，而不影响页面。

## 3. 组合根与启动顺序

1. `Program.Main` 先解析 `AppPaths`（支持 `FOXESLAUNCHER_HOME` 覆盖），通过 `AppLogging.Create` 在 Avalonia 初始化之前建立 Serilog 文件/Debug 日志，然后写入第一条启动日志，再调用 `AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace().StartWithClassicDesktopLifetime(args)`。
2. 如果启动过程中任何环节抛出异常（包括 Avalonia 初始化、组合根、窗口创建），`Program.Main` 会写入 `Log.Fatal`、`Console.Error` 与兜底文件 `startup-errors.log`，并在 Windows 交互会话中显示“FoxesLauncher 启动失败”对话框（`--no-error-dialog` 可跳过），最后返回退出码 1。`startup-errors.log` 优先写到应用日志目录，失败时回退 `%LOCALAPPDATA%\FoxesLauncher\logs` 或系统临时目录。
3. `App.OnFrameworkInitializationCompleted` 在桌面生命周期中调用 `AppHost.Create(args)`。`AppHost` 复用已配置的 `Log.Logger`，用 `Host.CreateApplicationBuilder` 建立组合根，注册 `IAppPaths`、`AddHttpClient()`（安装、Modrinth 与外置登录共用 `IHttpClientFactory`）、`AddPlatformServices()`、`AddProjBobcatBackend()`、`JsonSettingsService` 与 `AddDesktopServices()`，`host.Start()` 后返回 `IHost`。
4. `App` 从容器解析 `MainWindowViewModel` 并设置到 `MainWindow`；`OnOpened` 等待 `MainWindowViewModel.InitializeAsync()`，触发当前页面的首次数据加载。
5. 退出时 `App.OnDesktopExit` 停止并释放 Host、刷新 Serilog。

**为什么把日志提前到 `Program.Main`？** 早期版本只有在 `AppHost` 才配置 Serilog；如果失败发生在 Avalonia 初始化或窗口创建之前，`Program` 的 catch 调用 `Log.Fatal` 时仍是无输出 Logger，`dotnet run` 会静默返回，用户既看不到窗口也找不到日志。现在无论失败发生在哪个阶段，都会留下日志与可见错误。`AppLogging`、`Program.ReportFatalStartupError` 与错误对话框只在启动失败路径使用，不影响正常启动。

**为什么页面数据在 `OnOpened` 之后加载？** 页面 ViewModel 的构造不应触发 I/O 或 Java 探测；这样设计器、单元测试与真实启动都更可控，也避免在 Avalonia 同步上下文尚未就绪时启动异步回调。

## 4. 设置与路径

### 4.1 应用目录（`Platform/AppPaths.cs`）

- Windows：配置 `%APPDATA%\FoxesLauncher`，数据/缓存/日志在 `%LOCALAPPDATA%\FoxesLauncher`，默认游戏目录 `%APPDATA%\.minecraft`。
- macOS：`~/Library/Application Support/FoxesLauncher`、`~/Library/Caches/FoxesLauncher`、`~/Library/Logs/FoxesLauncher`，默认游戏目录 `~/Library/Application Support/minecraft`。
- Linux：遵循 `XDG_CONFIG_HOME` / `XDG_DATA_HOME` / `XDG_CACHE_HOME`，缺省为 `~/.config`、`~/.local/share`、`~/.cache`；默认游戏目录 `~/.minecraft`。
- 便携模式：设置 `FOXESLAUNCHER_HOME` 后，所有目录位于该根目录下（`config/`、`data/`、`cache/`、`logs/`、`.minecraft/`）。测试与演示均使用该模式，不触碰用户真实游戏目录。

`AppPaths.CreatePortable(root)` 不依赖环境变量，供测试与后续便携版使用。

### 4.2 设置模型与持久化

- 模型：`Core/Settings/LauncherSettings.cs`，不可变 `record`：`GameDirectory`、`JavaExecutablePath`、`PlayerName`、`MinMemoryMb`、`MaxMemoryMb`、`VersionIsolationMode`（`Auto` / `Always` / `Never`，默认 `Auto`；JSON 中为 `"versionIsolationMode": "auto" | "always" | "never"`）、`WindowWidth` / `WindowHeight`（默认 0/0，即游戏默认窗口）、`GcMode`（`G1` / `Zgc` / `Parallel` / `Serial` / `JvmDefault`，默认 `G1`；JSON 为 `"gcMode": "g1" | "zgc" | "parallel" | "serial" | "jvmDefault"`）、`AdditionalJvmArguments`（空格分隔字符串，默认空）、`LaunchFullscreen`（默认 `false`，JSON 为 `"launchFullscreen"`；为真时忽略窗口宽高）、`AutoRepairBeforeLaunch`（默认 `false`，JSON 为 `"autoRepairBeforeLaunch"`；开启后启动时自动补全可修复缺失，见 7.14）。
- 旧设置迁移：`JsonSettingsService` 仅在 JSON 不存在 `versionIsolationMode` 时读取旧布尔字段 `enableVersionIsolation`：`true` → `Always`，`false` → `Auto`（旧默认值）；新字段优先，不覆盖已保存的三态设置。迁移只发生在读取时，用户下次保存设置才会以新格式写回。
- 隔离策略：`Core/Services/VersionIsolationPolicy.cs` 的 `ShouldIsolate(mode, versionDirectory)` 是唯一判定入口，界面（首页启动目录说明）与后端启动共用。`Always` / `Never` 直接返回；`Auto` 检查版本目录下是否存在实例数据标记（`mods`、`config`、`saves`、`resourcepacks`、`shaderpacks`、`options.txt`、`servers.dat`、`.fabric`、`.mixin.out`）。
- 下载源：`LauncherSettings.DownloadSource`（`Official` / `Bmclapi`，默认 `Official`；JSON 中为 `"downloadSource": "official" | "bmclapi"`）。安装与补全使用该设置；BMCLAPI 不可用时回退官方源。所有枚举（`versionIsolationMode`、`downloadSource`、`gcMode`）以 camelCase 字符串写入 JSON。
- 校验：`LauncherSettingsValidator` 与 `LauncherRules` 共享同一套规则，界面与写入层使用同一校验器。允许环境变量（例如 `%APPDATA%\.minecraft`），规范化后展开并去除末尾分隔符。窗口分辨率、GC 与额外 JVM 参数同样走 `LauncherRules`（见 7.11）；全屏与启动前自动补全都是布尔开关，不参与窗口分辨率/补全校验。
- 持久化：`JsonSettingsService` 使用 camelCase、UTF-8 无 BOM、缩进输出；写入时先写同目录临时文件，再 `File.Move(..., overwrite: true)`，避免半写文件。
- 损坏处理：JSON 解析失败或读取失败时记录警告并回退默认设置，不静默删除原文件；首次运行的文件缺失只返回默认值，不强行创建文件。
- 并发：服务内部用 `SemaphoreSlim` 串行化加载/保存；`LoadAsync` 缓存当前快照，`SaveAsync` 校验失败抛出 `SettingsValidationException`，不写文件。
- UI 侧：设置页编辑可变的表单字段（包括窗口分辨率、GC、额外 JVM 参数、全屏与启动前自动补全），只有点击「保存设置」才会构造不可变快照并保存；切换页面丢弃未保存修改（有「还原修改」按钮）。首页/版本页每次激活都从 `ISettingsService` 读取最新值。
- 按版本启动覆盖：不属于 `LauncherSettings`，单独存于 `<ConfigDirectory>/version-launch-options.json`（`{"versions": {"<版本 ID>": VersionLaunchOptions}}`），由 `IVersionLaunchOptionsService` / `JsonVersionLaunchOptionsService` 读写；整组覆盖内存/窗口/GC/额外 JVM 参数（见 7.13），不影响全局设置文件与旧字段迁移；文件缺失或损坏按“没有覆盖”处理，无效条目加载时忽略。

### 4.3 时间与路径注意点

- 所有保存到设置的路径都应是绝对路径；相对路径会被校验拒绝。
- `LauncherSettingsValidator.Normalize` 对无法解析的路径保持原样，由 `Validate` 报错；不会把相对路径悄悄变成“当前目录下的路径”。

## 5. 版本发现

入口：`IGameLauncher.GetInstalledVersionsAsync(gameDirectory)`，实现为 `Backend/ProjBobcatGameLauncher.cs`。

```text
gameDirectory
  ├─ 不存在 / 没有 versions 目录 → 返回空列表（不创建任何目录）
  └─ 有 versions：
       Task.Run：
         DefaultVersionLocator(root, ClientToken)
           ├─ GetAllGames()（同步 I/O，枚举 versions 子目录）
           └─ 每个版本 → ProjBobcatGameVersionMapper.Map
                 ├─ VersionInfo：Id=目录名，Name=档案名，MinecraftVersion=GameBaseVersion，
                 │              Loader=按目录名/继承来源识别，RequiredJavaMajor=javaVersion.majorVersion
                 └─ BrokenVersionInfo：IsBroken=true，BrokenReason=中文原因
       排序：可用版本在前，按 MinecraftVersion 自然倒序（1.20.1 高于 1.9.0）、Name 升序；损坏版本在后
```

要点：

- **加载器识别**是启发式：把版本目录名、`inheritsFrom`、`RawVersion.MainClass` 与 `RawVersion.Libraries[].Name` 合并为提示文本，按 `neoforge → forge → quilt → fabric → optifine → liteloader` 的顺序判断（NeoForge 必须先于 Forge、Quilt 必须先于 Fabric，因为库名可能包含 `forge` / `fabric`）。自包含实例（如 `EndlessMC`：目录名不含加载器字样，`mainClass` 为 `net.fabricmc.loader.impl.launch.knot.KnotClient`）必须靠 `mainClass` 与库名识别；只检查目录名的旧逻辑会把它误标为“原版”。未知或原版归为 `Vanilla`。
- **损坏版本**仍会列出，方便用户看到问题；UI 对损坏版本显示“已损坏”标签、原因面板与“无法启动/版本文件不完整”，并确保首页不会默认选中它。
- **ProjBobcat 的写入行为**：`DefaultVersionLocator` 的构造器会创建/读取 `launcher_profiles.json`（即使随后在对象初始化器中替换解析器，构造器也已经访问过该文件）；只要存在真实版本，`GetAllGames()` 还会为每个版本调用 `ProcessProfile` 写回档案。这是启动核心的既有行为。若目录中没有 `versions` 或版本目录不存在，适配器会提前返回/失败，不会创建目录；如果游戏目录只读或档案损坏，构造器/枚举会抛异常，扫描返回空列表并记录日志，启动会以“无法准备启动环境”失败。
- **损坏原因修复**：`GameBrokenReason.ParentVersionNotFound` 的枚举值是 `0`，`HasFlag(0)` 恒为 `true`，因此不能使用它判断父版本问题；映射器只检查 `Parent` 标志位。相关回归测试在 `Backend.Tests/ProjBobcatGameVersionMapperTests.cs`。
- 扫描失败（I/O、意外异常）会记录错误并返回空列表；页面不崩溃，用户可重试。错误细节在日志中。
- 启动前会再次检查版本目录是否存在，并检查 `BrokenVersionInfo`，避免将明显损坏的版本交给启动流程。

## 6. Java 发现、探测与选择

### 6.1 发现（`Platform/JavaRuntimeProvider.cs`）

候选来源：

1. 启动器数据目录下的 `java/<component>/bin/java[.exe]`（由「下载并安装 Java」安装；也兼容 `Contents/Home/bin` 布局，忽略 `.staging-*` 临时目录）；
2. `JAVA_HOME`、`JDK_HOME` 下的 `bin/java[.exe]`；
3. `PATH` 中的 `java[.exe]`；
4. 各平台常见位置：
   - Windows：`Program Files` / `Program Files (x86)` / `LocalAppData` 下的 Java、Eclipse Adoptium、Microsoft、Zulu、BellSoft、Amazon Corretto、Azul、OpenJDK、JetBrains、Android Studio JBR；`Minecraft Launcher\runtime` 递归查找；
   - macOS：`/Library/Java/JavaVirtualMachines`、用户级同路径、`/opt/homebrew/opt/openjdk*`、`/usr/local/opt/openjdk*`、Android Studio JBR；
   - Linux：`/usr/lib/jvm`、`/usr/lib64/jvm`、`/usr/java`、`~/.jdks`、`~/.sdkman/candidates/java`、`/usr/local/sdkman/candidates/java`、常见 Android Studio / OpenJDK 路径；
5. 默认游戏目录下的 `runtime/`（Minecraft 自带运行时）。

托管运行时排在最前，避免被系统里大量候选挤出上限。限制候选数量（48）并去重；每个候选执行 `java -XshowSettings:properties -version`，超时 8 秒。输出解析为纯函数 `JavaVersionOutputParser`：

- 读取 `java.version`、`java.vendor`、`os.arch`，缺失时用版本横幅与主机架构回退；
- 支持 `1.8.0_402`（主版本 8）与 `25.0.5`、`21`、`11.0.2+9` 等格式；
- 架构规整为 `x64` / `x86` / `arm64`（其他值回退到主机架构或 `unknown`）。

发现流程串行探测，避免同时拉起多个 JVM；对上层是异步的，不阻塞 Avalonia UI 线程。

### 6.2 选择策略（`Core/Services/JavaRuntimeSelector.cs`，纯函数，可测试）

1. 有版本要求主版本时：先看满足要求（主版本 ≥ 要求）的运行时。若其中有 64 位候选，只在 64 位候选中选择：优先精确主版本，否则选择高于要求的最小主版本；若没有任何 64 位满足要求，再在 32 位候选中按同样规则选择。这样在“32 位 JDK 17 + 64 位 JDK 21”并存时会选择 64 位 21，避免 32 位 JVM 的堆上限影响用户配置的内存。
2. 如果所有运行时都低于要求，则回退到最高版本（64 位优先），随后由后端拒绝自动启动并给出提示。
3. 没有主版本要求时：优先 64 位，再选最高主版本。
4. 忽略主版本 ≤ 0 或路径为空的记录。

### 6.3 后端解析顺序（`ProjBobcatGameLauncher.ResolveJavaAsync`）

```text
设置中手动填写 Java：
  ProbeAsync(路径)
    ├─ null → 失败：“无法识别设置中指定的 Java 可执行文件…”
    └─ 成功 → 使用它（低于版本建议时仅记录 Warning，尊重用户选择；由用户承担兼容性）
未填写（自动）：
  DiscoverAsync() → JavaRuntimeSelector.Select(requiredMajor)
    ├─ null → 失败：“未检测到可用的 Java 运行时…”
    ├─ 主版本低于要求 → 失败：“该版本需要 Java X 或更高版本，但本机只检测到 Java Y…”
    └─ 成功 → 使用它
```

首页的环境卡片为了与后端一致：若手动指定的 Java 不在常规发现列表中，首页会单独 `ProbeAsync` 它并展示；否则显示“Java 不可用”。设置页的「重新检测」只刷新常规发现列表，保存时仍会校验路径存在。

## 7. 启动、安装与资源补全

### 7.1 映射到 ProjBobcat 2.1.2

`ProjBobcatGameLauncher.LaunchAsync` 的顺序：

1. 校验 `LaunchRequest`（`LaunchRequestValidator`：版本 ID 不允许路径字符、目录为绝对路径、玩家名规则、内存范围、最小 ≤ 最大、窗口分辨率、GC 与额外 JVM 参数，规则见 7.11；全屏为布尔值，不单独校验）。
2. 检查 `versions/<versionId>` 是否存在；否则返回“未找到版本…”。
3. 在 `Task.Run` 中创建 `DefaultVersionLocator`（绑定内存账号解析器，`ClientToken` 为稳定的启动器常量）并调用 `GetGame(versionId)` 解析版本与档案；locator 构造会读写 `launcher_profiles.json`，因此不能放在 UI 线程。
4. 解决 Java（见第 6 节）。
5. 计算版本隔离：`VersionIsolationPolicy.ShouldIsolate(request.VersionIsolationMode, versions/<versionId>)` → `useVersionIsolation`，游戏目录为 `versions/<versionId>` 或游戏根。与首页“启动目录”说明使用同一个 Core 策略。
6. 启动前检查（`LaunchPreflight.Inspect`，在 `Task.Run` 中）：调用 `locator.ResolveGame(versionInfo, NativeReplacementPolicy.Disabled, javaInfo)`，用**解析后**的 `Libraries` / `Natives` 检查文件是否存在（已按平台规则过滤并去重，避免直接检查原始 JSON 造成误报）；检查根版本客户端 jar；资源索引缺失只记为警告。Errors 阻断启动（最多列出 4 条并附其余数量），Warnings 通过启动进度报告后继续。检查放在 Java 解析之后、创建会话之前：缺 Java 仍然先报 Java 错误，缺文件时不会把残缺版本交给 JVM。后端启动前的这次预检始终执行；首页的启动前自动补全（见 7.14）只是在调用后端之前先补全可修复缺失，不会绕过这次权威检查。
   - 另有两类隔离提示（均为警告）：版本含实例数据但本次为共享启动；已隔离但 mod 只在根 `mods` 而版本目录没有。
7. 创建 `DefaultGameCore`（`GameLogResolver = DefaultGameLogResolver`）、`LaunchSession` 并登记到会话字典，然后才启动进程（避免进程退出事件早于登记而丢失清理）。
8. 构造 `LaunchSettings`：
   - `GameName = versionInfo.Name`（用于从 `launcher_profiles.json` 查档案）；`Version = versionId`（版本目录名）；
   - `VersionInsulation = useVersionIsolation`：这是 ProjBobcat 2.1.2 实际决定 `--gameDir` 与进程工作目录的字段（见第 11 节）；
   - `GamePath` 为隔离目录（如启用）或游戏根；`GameResourcePath = root`（2.1.2 中两者仅出现在启动参数日志里，不参与路径计算；因是 `required` 仍按语义填写）；
   - `UseShellExecute = false` 以捕获 stdout/stderr；
   - `NativeReplacementPolicy = Disabled`（骨架阶段最安全，不替换本地原生库）；
   - `GameArguments`：`Java = JavaRuntimeInfo(path, OSPlatform, Architecture, false, false)`；内存、GC、窗口分辨率、额外 JVM 参数、全屏与 `AdvanceArguments` 来自 `GameLaunchOptionMapper.Map(request)`（见 7.11）；`ServerSettings = new ServerSettings()`（默认空对象，不产生服务器参数；用于让 ProjBobcat 2.1.2 输出 `AdvanceArguments`）、`JoinWorldName = null`、`AdvanceArguments = --fullscreen` 或 null；
   - `Authenticator = OfflineAuthenticator { Username = PlayerName, LauncherAccountParser = locator.LauncherAccountParser }`；
   - `GameEnvironmentVariables = []`、`UseV4NetworkingStack = false`、`PreferUtf8Encoding = true`、`AutoApplyFixForOldMultiPlayerGame = false`、`OldGameTrustStorePath = null`。
9. 在 `Task.Run` 中调用 `core.LaunchTaskAsync(settings)`（避免阻塞 UI 线程，也避免在 Avalonia 同步上下文上死锁）。
10. 成功：返回 PID 与耗时；失败：释放会话，把 `ErrorType` 与 `ErrorModel` 组合成面向用户的中文错误。进程启动后，游戏的生命周期由会话事件继续跟踪。

> **真实实例验证（2027-01-02）**：把 `D:\PCL2\.minecraft\versions\EndlessMC` 复制到临时游戏目录（`libraries` / `assets` 用只读 junction 共享，`mods` 与 `config` 复制），使用默认 `auto` 设置启动。启动器识别为 Fabric，首页显示“启动目录：实例隔离（自动）· versions\EndlessMC”；预检通过；游戏日志出现 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1` 与 `Loading 148 mods:`，进入标题画面；优雅关闭后退出码 0，原实例日志时间戳未变。Fabric 的入口来自版本 JSON 自身的 `mainClass` 与库，不需要额外启动参数。

**预检也服务于界面**：`IGameLauncher.CheckPreflightAsync` 复用同一 `LaunchPreflight.Inspect`，供首页在选中版本后提前展示结果（`LaunchPreflightResult`：`Errors` / `Warnings` / `CanRepair`）。默认存在阻断错误时首页禁用启动并显示「补全资源」；补全成功后重新检查，通过后才重新启用启动。开启启动前自动补全（7.14）后，可补全错误不再禁用启动，点击启动会先补全并复检再调用后端。真正启动时后端仍会再执行一次预检，作为权威判定；界面结果不会是唯一的保障。

### 7.2 会话与事件

- 每个 `LaunchSession` 持有 `DefaultGameCore`、进度回调以及三个事件订阅：
  - `LaunchLogEventDelegate` → 启动阶段日志（经脱敏后转发）；
  - `GameLogEventDelegate` → 游戏 stdout/stderr（来自 ProjBobcat 的日志解析器）；
  - `GameExitEventDelegate` → 退出码，发出 `LaunchLogKind.GameExited` 条目并清理。
- 退出清理延后到线程池执行 `session.Dispose()`，避免在 ProjBobcat 的事件分发过程中释放其内部事件表；会话通过 `ConcurrentDictionary` 保证只释放一次。
- 启动失败时同步释放会话。`ProjBobcatGameLauncher.Dispose()` 释放仍存活的会话（应用退出时由 DI 容器调用）；这不会主动结束已启动的游戏进程。
- 日志流通过 `IProgress<LaunchLogEntry>` 向上层传递，而不是让 Backend 直接依赖 UI。UI 在命令执行线程（Avalonia UI 线程）创建 `Progress<T>`，回调自动回到 UI 线程；Backend 内部另有 try/catch 保护，UI 回调异常不会中断启动流程。
- **快速退出竞态**：游戏进程可能在 `LaunchAsync` 的续体回到 UI 线程之前就退出（ProjBobcat 通过 `Task.Run(WaitForExit).ContinueWith(...)` 在后台触发退出事件）。`HomePageViewModel` 为每次启动分配会话编号，并记录“本次启动是否已收到 GameExited”；若续体发现退出已处理，就不再设置 `IsGameRunning = true` 或覆盖退出状态。迟到的旧会话日志/退出事件会被忽略。这样启动按钮不会永久卡在“游戏运行中”。`HomePageViewModelTests.LaunchCommand_WhenExitArrivesBeforeLaunchReturns_DoesNotStickInRunningState` 用 `TaskCompletionSource` 确定性地复现了该顺序。

### 7.3 日志内容与敏感信息

ProjBobcat 的 `LaunchLogEventDelegate` 会发出完整的启动命令行（包含 `--accessToken` 与玩家名），错误文本也可能携带服务端返回的凭据。因此采取统一的脱敏路径：

- `Core/Security/SensitiveDataRedactor.cs` 提供统一规则：JSON 凭据字段、`Authorization` 头、`--accessToken/--username/...` 命令行参数、裸 Bearer 令牌、`access_token=.../refresh_token: ...` 键值对；并对长度设限（默认 1200 字符）。
- `Backend/LaunchLogSanitizer.cs`：启动进度条目若包含 `--accessToken`、`--username`、`auth_access_token` 或换行，会被**整条**替换为“启动参数已生成（敏感内容已隐藏）。”；其它进度、游戏输出、退出信息、`ErrorModel` 字段与异常消息在进入 UI/日志前统一脱敏并截断；启动失败日志只记录脱敏后的异常消息与类型，不把原始异常对象（可能带 URL/响应体）交给 Serilog。
- `HomePageViewModel` 在 `SetStatus` 与 `AddLog` 出口再次脱敏与截断，作为 UI 边界的纵深防御；启动/加载异常只记录脱敏后的异常消息。首页日志最多 400 行（最新在上）。
- 回归测试覆盖 Core 的各类凭据格式、Backend 的错误/退出/游戏日志脱敏，以及前端状态与日志行为。外置登录已把密码/令牌限制在内存并脱敏错误；接入微软登录后仍应审计认证库的异常文本、HTTP 错误体与诊断导出路径。

### 7.4 账号解析器（`Backend/InMemoryLauncherAccountParser.cs`）

ProjBobcat 2.1.2 的 `DefaultLauncherAccountParser` 构造函数会初始化 `LauncherAccount`，但该属性又带 `required` 且没有 `[SetsRequiredMembers]`，直接 `new` 会触发 CS9035；官方默认实现还会立即读写 `launcher_accounts.json`。当前：

- 离线启动与外置 Yggdrasil 登录都只在本次进程内有效，因此实现一个极简的 `ILauncherAccountParser` 内存版本（外置登录的 `YggdrasilAuthenticator` 也把选中档案写入它）；
- 不写 `launcher_accounts.json`，也不需要游戏目录的账号写权限；外置账号的密码、访问令牌与登录状态由 `ExternalAccountService` 另行保存在内存中；
- 微软账号、多账号与令牌持久化尚未实现；接入时应使用系统凭据库，并替换/扩展该内存实现（见 7.16 与 7.4 扩展指南）。

### 7.5 边界：尚未做的启动保障

- 后端启动流程本身不会补全资源：默认情况下有阻断错误时不会交给 JVM；开启首页「启动前自动补全」时，首页会在调用后端之前重新预检、补全可修复缺失并复检（见 7.14）；预检只检查本地文件是否存在，不校验哈希（哈希校验发生在补全中）；
- 预检为 Warning 的问题（例如资源索引缺失、隔离设置与实例数据不一致）不会阻止启动，也不一定都能通过「补全资源」修复；
- 不处理旧版多人游戏 TLS 修复（`AutoApplyFixForOldMultiPlayerGame=false`）；
- 不设置窗口标题（`WindowTitle=null`，避免 Windows P/Invoke 与权限问题）；
- 不自动选择 Java 安装、不检测 Java 发行版完整性；
- 启动取消（`CancellationToken`）仅作用于启动前校验与 Java 探测，无法取消已交给 ProjBobcat 的启动流程；
- 不阻止重复启动：UI 通过 `IsLaunching/IsGameRunning` 禁用按钮，但后端本身没有进程级互斥；若未来支持多实例/多窗口，应在 Backend 或服务层增加限制；
- 游戏目录必须可写：ProjBobcat 的 `DefaultVersionLocator` 构造器会访问 `launcher_profiles.json`，只读目录或损坏的档案会表现为扫描为空/启动准备失败；当前只在日志中保留原因，UI 尚未区分“无版本”与“读取失败”；
- 扫描与启动准备各自创建 locator 并写档案，若用户在一局启动准备期间刷新版本页，可能并发写 `launcher_profiles.json`；后续应替换档案存储或在适配器内串行化。

### 7.6 版本安装与资源补全（`Backend/GameInstallService.cs`）

接口在 `Core/Abstractions/IGameInstallService.cs`：`GetAvailableVersionsAsync`、`InstallVersionAsync`、`CompleteResourcesAsync`；模型包括 `RemoteVersion`、`InstallRequestValidator`、`InstallStage`、`InstallProgress`、`InstallResult`、`InstallVersionRequest`、`CompleteResourcesRequest`。`Core` 不暴露任何 ProjBobcat 类型。

**原版安装**：

1. 读取版本清单（官方 `piston-meta` 或 `BMCLAPI`），映射为 `RemoteVersion`（ID、类型、发布时间、最新正式版/快照标记）；
2. 下载所选版本的原始版本 JSON（BMCLAPI 为 `/version/<id>/json`，失败回退清单中的官方 URL）；校验其包含非空 `mainClass`、`downloads.client` 且 `id` 与清单一致；
3. 写入 `versions/<id>/<id>.json`（临时文件 + 原子移动）。若该版本已有有效版本 JSON 则不覆盖，只补全缺失文件，因此安装可重入；
4. 调用共享的资源补全流程。安装固定使用清单版本 ID 作为目录名，不做自定义命名。

**资源补全**（安装与首页「补全资源」共用）：

1. `DefaultVersionLocator.GetGame` → `VersionInfo` → `ResolveGame(..., NativeReplacementPolicy.Disabled, 平台/架构信息)`，与启动预检/启动参数使用同一套解析，天然覆盖继承链、OS 规则与 Fabric/Forge 等加载器库；
2. 生成下载计划：根版本客户端 jar（`versions/<RootVersion>/<RootVersion>.jar`）、`resolved.Libraries` 与 `resolved.Natives` 对应的 `libraries/` 文件、资源索引 `assets/indexes/<id>.json`，以及索引中的 `assets/objects/<hash[..2]>/<hash>`；按目标路径去重。`rootVersionId` 与资源索引 ID 必须能安全作为目录名，库路径必须落在 `libraries/` 内（`SafePath.ResolveUnder`，拒绝越界）；
3. 只下载缺失或 SHA1 校验不匹配的文件：**临时文件 → SHA1 校验 → 原子移动**；已存在且校验通过的文件跳过；并发 8 路（`Parallel.ForEachAsync`）；每个文件按候选 URL 依次尝试、每个 URL 最多 2 次；命名 HttpClient 关闭总超时，由每次请求的取消令牌控制单次超时（180 秒）；失败文件汇总为 `InstallResult.Failure`，不会留下半写文件；
4. 进度：`InstallProgress` 含阶段（`Preparing` / `VersionFiles` / `Assets` / `Completed`）、消息、完成度（优先按字节，缺失大小时按文件数）与计数；UI 通过 `Progress<T>` 回到 UI 线程，并且只在安装/补全仍进行时接受进度，避免迟到的回调覆盖完成状态；
5. 只写所选游戏目录，不读取或修改其它实例，不涉及账号凭据。

**边界**：仅安装现代原版版本（版本 JSON 带 `downloads.client` 与 `assetIndex`）；更老版本缺字段时返回明确错误；不安装加载器（Fabric/Quilt 见 7.8、Forge/NeoForge 见 7.9，其它加载器后续）；不校验/补全旧版 virtual assets 与 logging 配置；不更新 `launcher_profiles.json`（由后续 locator 扫描时处理）。`launcher_profiles.json` 损坏时，补全/预检/启动解析都可能失败并给出解析错误，目前未自动修复。

**真实 E2E（2027-01-02，Windows）**：在全新的游戏目录中通过「安装版本」页（BMCLAPI）安装 1.21.8，4359 个文件、约 530 MB，耗时约 46 秒；随后删除一个 lwjgl 运行库，首页预检显示“发现 1 个问题，可补全资源”并禁用启动；点击「补全资源」只重新下载 1 个文件（跳过 4357 个已有文件），预检恢复通过；启动原版 1.21.8 进入标题画面，优雅关闭后退出码 0。测试目录随后清理。

### 7.7 下载源与镜像（`Backend/DownloadUrlResolver.cs`）

- `DownloadSource.Official` 全部使用官方地址；`DownloadSource.Bmclapi` 优先 BMCLAPI，并在候选列表中保留官方地址作为回退；回退按**每个文件**进行，覆盖客户端 jar、运行库、资源索引与资源对象。
- 已验证的 BMCLAPI 映射：清单 `/mc/game/version_manifest_v2.json`；版本 JSON `/version/<id>/json`；客户端 `/version/<id>/client`；库 `/maven/<maven path>`（含 Fabric/Quilt/Forge maven 主机改写）；资源索引 `/v1/packages/<sha1>/<id>.json`（改写 `piston-meta` 主机）；资源对象 `/assets/<2>/<hash>`。
- 版本 JSON 中只有 Maven 坐标（没有 `downloads`）的库（Fabric/Quilt 常见）按 `group:artifact:version[:classifier][@ext]` 推导路径，并从对应 maven 主机下载；该逻辑可供后续加载器安装复用。
- 镜像可能限流（HTTP 429）或重置连接；实现按 URL 重试并回退官方源，不保证所有文件都走镜像。真实安装时观察到镜像连接重置，重试/回退后安装成功。
- 单次下载超时按文件大小区分：小于 8 MB 的文件 30 秒、较大的文件 120 秒；超时视为连接卡住，立即尝试下一个来源（同一 URL 不再重试），普通 HTTP 错误则在同一 URL 重试一次。

### 7.8 Fabric 与 Quilt 加载器安装（`Backend/MetaLoaderInstallService.cs`、`Backend/FabricLoaderInstallService.cs`、`Backend/QuiltLoaderInstallService.cs`）

接口：`Core/Abstractions/ILoaderInstallService.cs`（`GetLoaderVersionsAsync`、`InstallLoaderAsync`），模型 `LoaderVersionOption`、`LoaderInstallRequest`（默认版本名：Fabric `{mc}-fabric-{loader}`、Quilt `{mc}-quilt-{loader}`、Forge `{mc}-forge-{Forge版本}`、NeoForge `neoforge-{NeoForge版本}`）与 `InstallRequestValidator.Validate(LoaderInstallRequest)`。`Backend/CompositeLoaderInstallService.cs` 按 `GameLoaderKind` 分派：Fabric/Quilt 走 `MetaLoaderInstallService` 的 profile 管线（本节），Forge 与 NeoForge 走官方安装器（7.9）。**不复用** ProjBobcat 的 `FabricInstaller`/`QuiltInstaller`（原因见第 11 节）。

公共逻辑在抽象基类 `MetaLoaderInstallService`，子类只提供 Meta 地址与校验特征：

| 项目 | Fabric（`FabricLoaderInstallService`） | Quilt（`QuiltLoaderInstallService`） |
| --- | --- | --- |
| Meta 根 / API | `https://meta.fabricmc.net` / `v2` | `https://meta.quiltmc.org` / `v3` |
| 版本列表 | `/v2/versions/loader/<mc>`，`loader.version` + `loader.stable`，保持官方顺序 | `/v3/versions/loader/<mc>`，无 stable 标记且顺序不固定：稳定版（版本号不含 `-` 预发布后缀）优先，同组按 `VersionStringComparer` 倒序 |
| mainClass 校验 | 含 `fabric` | 含 `quilt` |
| 目标版本名 | `<mc>-fabric-<loader>` | `<mc>-quilt-<loader>` |

流程（两者共用）：

1. 校验请求与版本 ID；目标必须继承一个已安装的原版版本：`versions/<mc>/<mc>.json` 存在、`mainClass` 非空、JSON 的 `id` 必须等于目录名；目标版本 ID 不能与原版相同。
2. 目标目录保护：`versions/<target>` 已存在时——有同名 JSON 且 `inheritsFrom=<mc>` 且 `mainClass` 含对应加载器特征（Fabric 为 `fabric`，Quilt 为 `quilt`）→ 视为继续补全（不重写 JSON）；否则失败（不删除、不覆盖任何已有文件）。目录存在但没有同名 JSON → 失败。
3. 获取官方 Meta：列表 `https://meta.fabricmc.net/v2/versions/loader/<mc>` 或 `https://meta.quiltmc.org/v3/versions/loader/<mc>`；profile 为在列表地址后追加 `/<loader>/profile/json`。列表 404 → 空列表（该版本没有该加载器）；profile 404 → “不支持该版本”；其它网络错误 → 明确的中文错误。
4. 用 `JsonNode` 解析 profile：校验 `inheritsFrom == mc`、`mainClass` 含加载器特征、`libraries` 非空；**只改写 `id` 为目标版本 ID**，`arguments.jvm`、`libraries` 等字段原样保留；原子写入 `versions/<target>/<target>.json`。
5. 复用 `IGameInstallService.CompleteResourcesAsync`：`ResolveGame` 合并原版与加载器库；原版客户端 jar、原版资源与已存在的原版库被跳过；Fabric/Quilt 库（profile 中通常是 Maven 坐标 + `url`）经 `DownloadUrlResolver` 下载；`DownloadSource.Bmclapi` 下 `maven.fabricmc.net` 与 `maven.quiltmc.org` 的库走 BMCLAPI 镜像（`DownloadUrlResolver` 已含这两台主机），`meta.*` 元数据仍走官方。
6. 目标目录不需要子版本 jar；启动时 ProjBobcat 使用父版本 jar，`RootVersion` 指向原版，加载器的 `mainClass` 与 JVM 参数来自子版本 JSON。

**真实 E2E（2027-01-02，Windows）**：全新目录安装原版 1.21.8 后，通过安装页安装 Fabric 0.20.1：写入的 JSON 含 8 个库，资源补全下载 8 个文件（4,670,627 字节）、跳过 4357 个已有文件；把 4 个 mod jar（Fabric API、Sodium、Lithium、FerriteCore）放入 `versions/1.21.8-fabric-0.20.1/mods` 后，首页显示 Fabric 与“实例隔离（自动）”，预检通过；游戏日志出现 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1` 与 `Loading 50 mods:`，进入标题画面，优雅关闭退出码 0。原版目录未被修改。另在全新夹具安装原版 1.21.8 后经安装页安装 Quilt：Quilt 区列出 313 个版本并默认选中 0.30.2（稳定版）；写入 `1.21.8-quilt-0.30.2.json`（`mainClass = org.quiltmc.loader.impl.launch.knot.KnotClient`，11 个库，保留 2 个官方 JVM 参数），补全新增 11 个文件（7,043,318 字节）、跳过 4357 个已有文件；首页显示 Quilt、预检通过，启动后日志出现 `Loading Minecraft 1.21.8 with Quilt Loader 0.30.2` 与 `Loading 4 mods:`，进入 `Minecraft* 1.21.8` 标题画面，退出码 0；原版目录未被修改。两个夹具均已清理。

**边界**：每个服务只接受自己的加载器请求（由 Composite 分派）；Fabric/Quilt 不提供自定义版本名；Meta 元数据无镜像回退；Quilt Meta v3 没有 stable 标记，稳定版按“版本号不含预发布后缀”推断；旧版原版若缺少标准目录或 JSON 的 `id` 不匹配会被拒绝；Forge 与 NeoForge 走 7.9 的官方安装器；OptiFine、LiteLoader 待后续设计。

### 7.9 Forge 与 NeoForge 加载器安装（`Backend/ForgeLoaderInstallService.cs`、`Backend/ForgeInstallerRunner.cs`、`Backend/NeoForgeLoaderInstallService.cs`、`Backend/NeoForgeInstallerRunner.cs`、`Backend/InstallerProcessRunner.cs`、`Backend/LoaderInstallerSupport.cs`）

接口仍为 `ILoaderInstallService`；`CompositeLoaderInstallService` 按 `GameLoaderKind` 分派（Fabric → `FabricLoaderInstallService`，Forge → `ForgeLoaderInstallService`，NeoForge → `NeoForgeLoaderInstallService`）。Forge 与 NeoForge 都走**官方安装器**，与 Fabric/Quilt 的 profile 写入方式不同；两者共用 `InstallerProcessRunner`（Java 进程、600 秒超时、输出尾部、进程树清理）与 `LoaderInstallerSupport`（`launcher_profiles.json` 保障与原版 JSON 校验）。以下先列 Forge 流程，再列 NeoForge 流程：

1. 版本列表：读取 Forge Maven 元数据 `net/minecraftforge/forge/maven-metadata.xml`（官方 `maven.minecraftforge.net`，失败则回退 BMCLAPI `/maven/...`），筛选以 `<mc>-` 开头的版本并取后缀（如 `58.1.26`），按数字段倒序排序；Forge 元数据没有稳定版标记，默认选择最新版本。1.21.8 实测有 35 个版本。
2. 前置：必须已安装对应原版（`versions/<mc>/<mc>.json`，`mainClass` 非空且 `id` 等于目录名）；`javaVersion.majorVersion` 作为 Java 要求。目标版本名固定为 `<mc>-forge-<forgeVersion>`（请求中 `VersionId` 若与默认值不同会被校验拒绝）；若同名目录已存在且是 Forge 实例（`inheritsFrom=<mc>` 且 `mainClass` 含 `forge`）则跳过安装器只补全资源，否则拒绝覆盖。
3. `launcher_profiles.json`：官方安装器要求该文件存在且含 `profiles` 对象。缺失时由本服务原子写入最小有效档案（含原版 profile 与稳定 clientToken）；文件损坏时直接失败并提示修复/备份后删除，不覆盖用户档案。
4. Java：Forge 安装器本身需要 Java。`LoaderInstallRequest.JavaExecutablePath` 非空时 `ProbeAsync` 该路径，否则 `DiscoverAsync` + `JavaRuntimeSelector.Select(runtimes, requiredJava)`；找不到或版本低于要求时给出中文错误，不下载安装器。
5. 安装器下载：`https://maven.minecraftforge.net/net/minecraftforge/forge/<mc>-<ver>/forge-<mc>-<ver>-installer.jar`；BMCLAPI 下载源优先 `/maven/...` 镜像，失败回退官方；下载到临时目录，尽量校验同 URL 的 `.sha1` 附属文件（拿不到则继续），校验失败不运行；`finally` 清理临时目录。
6. 运行安装器：`ProcessForgeInstallerRunner` 以 `java -jar <installer> --installClient <游戏根目录>` 启动（工作目录为游戏根目录），UTF-8 读取 stdout/stderr，逐行回调；整体 600 秒超时或取消时结束进程树；仅转发关键行（`Downloading` / `Installing` / `Injecting` / `Successfully` / `Running` / `Processor` / `Extracting` / `Validating` / `Checksum` / `Building` / `Target Directory` / 错误与异常等），过滤 `Copying` / `Patching` 等噪声；保留最后 40 行用于失败摘要。
7. 成功判定：退出码为 0、没有错误输出，并且 `versions/<target>/<target>.json` 已生成；否则返回失败并附输出尾部摘要（不会删除安装器已写入的文件，需用户检查后重试）。
8. 成功后再调用 `IGameInstallService.CompleteResourcesAsync` 复用补全流程（客户端 jar、运行库、资源等；已存在的文件跳过），返回 `InstallResult.VersionId` 为目标版本 ID。
9. 可测试性：`IForgeInstallerRunner` 抽象出安装器进程，单元测试用 `FakeForgeInstallerRunner` 覆盖成功、失败、缺 JSON、镜像、SHA1、幂等与目录保护；真实安装器只在手工 E2E 中使用。

**NeoForge 流程**：

1. 版本列表：`NeoForgeLoaderInstallService` 读取 `https://neoforged.forgecdn.net/api/maven/versions/releases/net/neoforged/neoforge`（`{isSnapshot, versions}`），按 Minecraft 版本映射前缀过滤：1.21+ 为 `{minor}.{patch}.`（1.21.8 → `21.8.`，1.21 → `21.0.`）；1.20.1 → `47.1.`、1.20.2 → `20.2.`、1.20.3/4 → `20.4.`、1.20.5/6 → `20.6.`；无映射或列表 404 返回空列表，其它错误给出中文提示。稳定版（版本号不含 `-`）优先，同组按 `VersionStringComparer` 倒序并去重；1.21.8 实测共 56 个版本（稳定版 + beta），默认 21.8.57。只接受 NeoForge 请求。
2. 前置与目录：原版 JSON 校验、`launcher_profiles.json` 保障与 Forge 共用 `LoaderInstallerSupport`。目标版本 ID 固定为 `neoforge-<NeoForge 版本>`（**不含 Minecraft 版本前缀**），请求中不同的 `VersionId` 会被 `InstallRequestValidator` 拒绝。同名目录已存在且是 NeoForge 实例（`inheritsFrom == mc`、`id == 目标 ID`，且 `mainClass` 含 `neoforge`/`bootstraplauncher` 或任一库名含 `neoforged`/`neoforge`）→ 跳过安装器只补全资源；存在但不像 NeoForge 实例（或没有同名 JSON）→ 拒绝覆盖。
3. Java：同 Forge，按原版 JSON 的 `javaVersion.majorVersion` 校验设置的 Java 或自动发现结果，错误文案使用 NeoForge；不满足要求时不会下载/运行安装器。
4. 安装器下载：`https://neoforged.forgecdn.net/releases/net/neoforged/neoforge/<ver>/neoforge-<ver>-installer.jar` 到 `%TEMP%/FoxesLauncher/neoforge-installers/<guid>/`；尽量校验同 URL 的 `.sha1`（拿不到则继续，校验失败不运行）；`finally` 清理临时目录。**不使用 `--mirror`**：安装器的 `--mirror` 只影响 Mojang 下载，不会改变它从 `maven.neoforged.net` 下载自身库的行为。
5. 依赖预取（解决 `maven.neoforged.net` 不可达）：读取安装器 zip 根目录内嵌的 `install_profile.json` 与 `version.json`，收集所有 `libraries[].downloads.artifact`（1.21.8 / 21.8.57 共 56 个唯一 artifact、约 18.9 MB）；`<root>/libraries/<path>` 已存在且 SHA1 与大小匹配的跳过；其余从 `https://neoforged.forgecdn.net/releases/<maven 路径>` 以 8 路并发下载到 `.part`，校验 SHA1 与大小后原子移动；拒绝绝对路径与 `..` 越界；缺失/不匹配/下载失败返回“准备 NeoForge 依赖失败：…”且不运行安装器。进度消息为“正在从 ForgeCDN 准备 NeoForge 依赖（n/N）…”。实测：安装器直接运行会因缺少 `com.machinezoo.noexception:noexception:1.7.1`、`net.fabricmc:sponge-mixin` 等库打印 `These libraries failed to download` 并退出 1；先补齐 31 个缺失库（约 10.7 MB）后安装器成功输出 `Successfully installed client into launcher.`。
6. 运行安装器：`ProcessNeoForgeInstallerRunner` 以 `java -jar <installer> --installClient <游戏根目录>` 启动（工作目录为游戏根目录），逐行回调 stdout/stderr；整体 600 秒超时或取消时结束进程树；仅转发关键行（`Downloading` / `Installing` / `Injecting` / `Successfully` / `Running` / `Processor` / `Extracting` / `Validating` / `Checksum` / `Building` / `Target Directory` / 错误与异常等）；保留最后 30 行用于失败摘要。
7. 成功判定：退出码为 0 且无错误输出，并且 `versions/<target>/<target>.json` 已生成；否则返回失败并附输出尾部摘要（不删除安装器已写入的文件）。
8. 成功后调用 `IGameInstallService.CompleteResourcesAsync` 复用补全流程，返回 `InstallResult.VersionId = target`。
9. 可测试性：`INeoForgeInstallerRunner` 抽象安装器进程；`NeoForgeFixture` 在测试中动态构造带 `install_profile.json`/`version.json` 的安装器 zip，并注册 ForgeCDN 版本 API、安装器、`.sha1` 与库 URL；单元测试覆盖元数据过滤/排序/旧版前缀、预取与 SHA1/大小校验、已有效跳过、安装器 SHA1/404、假安装器失败/缺 JSON、目录保护、幂等、缺父原版、损坏档案、缺 Java 与非 NeoForge 请求。真实安装器与 ForgeCDN 只在手工 E2E 中使用。

**真实 E2E（2027-01-02，Windows，Forge）**：全新目录通过安装页（BMCLAPI）安装原版 1.21.8 后，Forge 区列出 35 个版本并默认选中 58.1.26；点击「安装 Forge」后自动选择 Java 21，安装器日志显示 `Downloading library from https://maven.creeperhost.net/...`，成功生成 `versions/1.21.8-forge-58.1.26/1.21.8-forge-58.1.26.json`（25,344 字节）；补全阶段新增 0 个文件、跳过 4395 个已有文件。首页选择该版本显示 **Forge**、预检通过；启动 `Minecraft* Forge 1.21.8`，游戏日志出现 `ModLauncher 10.2.4` 与 `--launchTarget forge_client`，进入标题画面，优雅关闭退出码 0。夹具已清理。

**真实 E2E（2027-01-02，Windows，NeoForge）**：全新夹具通过安装页（BMCLAPI）安装原版 1.21.8 后，NeoForge 区从 ForgeCDN 元数据列出 56 个版本并默认选中 21.8.57；点击「安装 NeoForge」后先从 ForgeCDN 预取 56 个库（约 19 MB，逐文件 SHA1/大小校验），再运行官方安装器（`--installClient`），约 33 秒完成，生成 `versions/neoforge-21.8.57/neoforge-21.8.57.json`（19,314 字节；`id = neoforge-21.8.57`、`inheritsFrom = 1.21.8`、`mainClass = cpw.mods.bootstraplauncher.BootstrapLauncher`、43 个库、10 个 game 参数与 15 个 jvm 参数）；补全阶段新增 0 个文件、跳过 4389 个已有文件。`libraries` 中确认存在 `com.machinezoo.noexception:noexception:1.7.1`、`net.fabricmc:sponge-mixin:0.15.2+mixin.0.8.7`、`net.neoforged.fancymodloader:bootstraplauncher:9.0.18` 与 `neoforge-21.8.57-universal.jar`；`launcher_profiles.json` 存在（1,651 字节）。首页选择 `neoforge-21.8.57` 显示 **NeoForge**、需要 Java 21、预检通过；启动后窗口标题为 `Minecraft NeoForge* 1.21.8`，游戏日志出现 ModLauncher 9.0、`Launching target 'neoforgeclient'` 与 `NeoForge mod loading, version 21.8.57, for MC 1.21.8`，进入标题画面后优雅关闭，退出码 0。安装器在游戏根目录留下 `neoforge-21.8.57-installer.jar.log`（30,097 字节）；夹具已清理。

**边界（Forge）**：官方安装器会创建/更新 `launcher_profiles.json`，并可能创建/更新 `versions/<mc>/<mc>.jar`；没有回滚或备份，失败时保留安装器已写入的文件；不提供自定义版本名；安装器进度没有百分比，仅转发关键输出行；Forge 元数据只有官方与 BMCLAPI 两个来源。

**边界（NeoForge）**：元数据、安装器与安装器内嵌依赖的库全部依赖 `neoforged.forgecdn.net`（无其它镜像回退）；安装器自身仍会尝试 `maven.neoforged.net`，因此必须先预取。安装器内嵌清单之外若还有动态下载的库（如处理器运行时另行下载），在 `maven.neoforged.net` 不可达时仍可能失败。已实测仅 Windows 上 1.21.8 + 21.8.57；1.20.x 等旧版前缀映射只由单元测试覆盖。安装器会在游戏根目录留下 `neoforge-<版本>-installer.jar.log`；`launcher_profiles.json` 与父版本 jar 的副作用、无回滚与不提供自定义版本名同 Forge。首次安装需下载约 6 MB 安装器与约 19 MB 依赖，耗时取决于网络。
### 7.10 实例管理（`Backend/GameInstanceService.cs`、`Platform/SystemExternalShell.cs`）

Core：`IGameInstanceService`（`CountModsAsync`、`ListModsAsync`、`SetModEnabledAsync`、`DeleteModAsync`、`DeleteVersionAsync`）、`ModFileInfo`、`ModFileOperationResult`、`InstanceDeleteResult`、`IExternalShell`。Backend 的 `GameInstanceService` 负责 mod 统计/列表/启用禁用/删除与删除版本目录；Platform 的 `SystemExternalShell` 用系统文件管理器打开目录（Windows 资源管理器 / macOS Finder / Linux xdg-open，`UseShellExecute=true`），界面层只依赖 `IExternalShell` 以便测试。

- **mod 统计与列表**：`CountModsAsync` 只统计 `versions/<id>/mods` 顶层的 `*.jar`（启用状态；不含 `.jar.disabled`）；`ListModsAsync` 同时列出 `.jar` 与 `.jar.disabled`，展示名为去掉后缀的名称，按展示名不区分大小写排序；只读顶层文件，忽略其它扩展名与子目录；目录不存在返回空；在 `Task.Run` 中执行。
- **启用/禁用**：`SetModEnabledAsync` 只接受纯文件名（无路径分隔符、无首尾空白、以 `.jar` 或 `.jar.disabled` 结尾），把 `<name>.jar` ↔ `<name>.jar.disabled` 重命名互换；源不存在、目标已存在、版本目录或 mods 目录为 `ReparsePoint`（junction/符号链接）时失败且不改动文件；不读取或改写 mod 内容。
- **删除 mod**：`DeleteModAsync` 只删除 mods 顶层指定的 `.jar`/`.jar.disabled` 文件；同样拒绝链接 mods 目录与非法文件名；不触碰其它 mod、存档或配置。
- **删除版本**：仅当版本 ID 安全、游戏目录为绝对路径、目标 `versions/<id>` 是 `versions/` 的直接子目录时执行；目标必须是实际目录，若带 `ReparsePoint`（junction/符号链接）则拒绝，避免误删链接指向的位置；使用 `Directory.Delete(recursive: true)`；失败（文件占用/权限）返回中文原因；不修改其它版本、assets 或 `launcher_profiles.json`。
- **首页交互**：选中版本后与预检并行统计 mod 数，显示“mods：N 个 / 无”。「打开实例目录」优先打开版本目录，不存在时打开游戏根目录并记录日志；「删除版本」先进入内联二次确认（显示版本名、将删除的目录与“无法恢复”），确认期间禁用启动、补全与版本切换；游戏运行中（`IsGameRunning`）、启动中、补全中、加载中均不可删除；确认后调用服务、写日志、重新加载环境并提示“已删除版本 X。”。取消直接关闭确认；切换版本也会收起确认。
- **首页 Mod 管理**：「管理 mod」在首页展开面板，显示摘要（总数 / 启用 / 禁用）；每行展示名称、状态、大小与文件名，提供「启用/禁用」与行内删除二次确认（删除 → 确认删除 / 取消）；「打开 mods 目录」会在目录不存在时创建再打开。面板底部另有「从 Modrinth 安装 mod」区（见 7.15）；搜索结果每项可展开兼容历史版本列表并安装指定版本（见 7.17）；可检测同一 mod 的多个已启用版本并逐个确认删除（见 7.18）；可检查已安装 mod 的缺失必需依赖并按固定版本优先补装（见 7.19）。操作成功后重新加载列表、刷新首页 mod 数量并写入状态与日志；失败时在面板与状态栏显示中文原因。切换版本、刷新环境或删除版本会收起面板；面板加载中、空目录、错误分别有提示；游戏运行中、启动中、补全中、删除版本中拒绝启用/禁用与删除并提示。切换版本或刷新后过期请求按编号丢弃。「游戏版本」页另行提供实例 zip 备份与从备份恢复（见 7.20）。
- **限制**：运行状态只来自本启动器当前会话，无法检测外部进程启动的游戏（删除/重命名可能因占用失败并提示）；不提供重命名、备份/回收站；不清理残留的 profile 条目；共享模式（`Never`）下存档位于根 `.minecraft/saves`，删除版本目录不会删除它们。Mod 管理只覆盖 `versions/<id>/mods` 顶层（共享根 `mods` 不在范围内），不读取 mod 元数据、不做依赖/兼容性检查；同名 `.jar` 与 `.jar.disabled` 并存时启用/禁用会报冲突，需要手动处理；删除不可恢复；禁用状态仅通过后缀表达，由加载器决定是否忽略。

**Mod 管理真实 E2E（2027-01-02，Windows）**：全新夹具安装原版 1.21.8 + Fabric 0.20.1，只读复制 `EndlessMC` 的 4 个 mod（Fabric API、Sodium、Lithium、FerriteCore）到 `versions/1.21.8-fabric-0.20.1/mods`；首页显示 `mods：4 个`，面板列出 4 个已启用 mod，基线启动 `Loading 50 mods:`、退出码 0。禁用 Sodium 后文件重命名为 `.jar.disabled`，首页 `mods：3 个`、面板“共 4 个 mod：3 个已启用，1 个已禁用。”；行内确认删除 Lithium 后面板“共 3 个 mod：2 个已启用，1 个已禁用。”、首页 `mods：2 个`。再次启动 `Loading 48 mods:`，顶层加载列表为 fabric-api、fabricloader、ferritecore、java、minecraft，无 sodium/lithium，退出码 0；再启用 Sodium 后恢复 `.jar`、面板“共 3 个 mod：3 个已启用，0 个已禁用。”、首页 `mods：3 个`。`EndlessMC` 源目录仍为 53 个 jar，夹具已清理。

### 7.11 启动选项（`Backend/GameLaunchOptionMapper.cs`、`Core/Models/LauncherRules.cs`）

启动选项默认是全局设置（在设置页编辑、保存在 `settings.json`），单个版本可在首页「启动设置」中整组覆盖内存/窗口/GC/额外 JVM 参数与全屏（见 7.13）；生效值通过 `LaunchRequest` 传到后端：

1. **模型与默认值**：`LauncherSettings` / `LaunchRequest` 新增 `WindowWidth`、`WindowHeight`（默认 0/0，表示使用游戏默认窗口）、`GcMode`（`GameGcMode`：`G1` / `Zgc` / `Parallel` / `Serial` / `JvmDefault`，默认 `G1`，保持此前的固定行为）、`AdditionalJvmArguments`（默认空字符串）与 `LaunchFullscreen`（默认 `false`，JSON `launchFullscreen`；为真时忽略窗口宽高）。JSON 字段为 `windowWidth`、`windowHeight`、`gcMode`、`additionalJvmArguments`、`launchFullscreen`（`gcMode` 用 camelCase 字符串）。旧设置文件缺少字段时使用默认值。
2. **校验**：`LauncherRules` 提供共享规则，`LauncherSettingsValidator` 与 `LaunchRequestValidator` 都调用，设置页保存前与启动后端使用同一套判断：
   - 分辨率：`0×0` 表示自动；宽高要么同时为 0，要么同时设置，宽 640–7680、高 360–4320；只填一边或越界给出中文错误。
   - GC：必须为已定义的枚举值（防止手改 JSON 为未知整数）。
   - 额外 JVM 参数：最多 512 字符、32 项，单项最多 160 字符；不能含换行/控制字符或引号（按空白拆分，不支持引号）；每项必须以 `-` 开头；禁止 `-Xms`/`-Xmx`（请用内存设置）与 `-cp`/`-classpath`/`-jar`。`LauncherRules.ParseAdditionalJvmArguments` 返回拆分后的令牌列表。
   - 全屏：布尔开关，不参与窗口分辨率校验；全屏时忽略窗口宽高（宽高仍可保留在设置/覆盖中，关闭全屏后生效）。
3. **界面**：`SettingsPageViewModel` 暴露 `WindowWidth` / `WindowHeight`（`NumericUpDown`，0–7680 / 0–4320）、`GcModeOptions`（5 个带说明的选项，默认 G1）、`SelectedGcMode`、`AdditionalJvmArguments`（`TextBox`，MaxLength 512）与 `LaunchFullscreen`（`CheckBox`「全屏启动（忽略窗口宽高；使用显示器当前分辨率）」）；`Apply` 从设置回填、`BuildDraft` 写回。`HomePageViewModel` 启动时把五项（含全屏）写入 `LaunchRequest`。
4. **映射**：`GameLaunchOptionMapper.Map(request)` 返回 `GameLaunchOptionValues`（内存、`GcType`、`ResolutionModel?`、额外参数列表、`AdvanceArguments`），`ProjBobcatGameLauncher` 再构造 `GameArguments`（`Java` 仍由启动器填入）。映射为 `G1 → G1Gc`、`Zgc → ZGc`、`Parallel → ParallelGc`、`Serial → SerialGc`、`JvmDefault → Disable`（ProjBobcat 不输出 GC 参数）；`0×0 → Resolution = null`，否则 `ResolutionModel { Width, Height, FullScreen = false }`；额外参数按空白拆分。全屏（`LaunchFullscreen`）时 `Resolution = null`（不传 `--width/--height`）且 `AdvanceArguments = "--fullscreen"`，否则 `AdvanceArguments = null`。映射独立可单测，不启动 JVM。
5. **ProjBobcat 2.1.2 的实际拼接**（见第 11 节）：`AdditionalJvmArguments` 先于 `-Xms/-Xmx` 与 GC 参数输出；`Resolution` 只有在版本 `arguments.game` 包含 `has_custom_resolution` 且非默认时才追加 `--width/--height`；`ResolutionModel.FullScreen` 未被使用，全屏改用 `GameArguments.AdvanceArguments`。`AdvanceArguments` 由 `ParseAdditionalArguments` 追加在游戏参数末尾，但该方法有两个前提：版本解析出的 `AvailableGameArguments` 必须含 `has_custom_resolution`，且在 `ServerSettings` 与回退 `ServerSettings` 均为 null 时会在追加 `AdvanceArguments` 之前提前返回。因此启动器总是给 `GameArguments.ServerSettings` 传一个默认空 `ServerSettings`（`IsDefault()` 为 true，不产生 `--server` / `--quickPlay*` 参数）；对缺少 `has_custom_resolution` 的旧版/自定义版本，窗口宽高与 `--fullscreen` 都不会被追加。
6. **日志**：启动时只记录摘要（如“启动选项：内存 1024–2048 MB，GC ZGC，窗口 960×540，额外 JVM 参数 2 项。”，全屏时显示“窗口 全屏”），不打印额外参数内容；真实 JVM 命令行仍会被 ProjBobcat 的 `LaunchLogEventDelegate` 发出，由既有日志脱敏规则处理。
7. **真实 E2E（2027-01-02，Windows）**：全新夹具安装原版 1.21.8 后，在设置页把窗口设为 960×540、GC 选「ZGC（低延迟）」、额外参数填 `-Dfile.encoding=UTF-8 -Dfoxes.e2e=launch-options` 并保存；先验证只填宽度并写 `-Xmx2G` 时保存被拒绝并显示“窗口宽度和高度需要同时设置…”与“内存请在内存设置中调整…”，且未写文件。保存后 `settings.json` 写入 `"windowWidth": 960`、`"windowHeight": 540`、`"gcMode": "zgc"`、`"additionalJvmArguments": "-Dfile.encoding=UTF-8 -Dfoxes.e2e=launch-options"`。首页启动后进程命令行确认含 `-Xms1024m -Xmx2048m -XX:+UseZGC -Dfile.encoding=UTF-8 -Dfoxes.e2e=launch-options --width 960 --height 540`；游戏窗口外框 962×572（客户区 960×540），进入标题画面，优雅关闭退出码 0；夹具与临时文件已清理。另用全新夹具安装原版 1.21.8 做全屏 E2E：首页「启动设置」勾选全屏并保存（窗口字段仍填 1024×576）时覆盖文件写入 `"launchFullscreen": true`、摘要“按版本覆盖 · … 窗口 全屏 …”，命令行含 `--fullscreen`、无 `--width/--height`，游戏窗口外框为整屏 1366×768，进入标题画面后退出码 0；「恢复全局」后覆盖为空、摘要在“窗口 游戏默认”，再在设置页勾选全屏并保存（`settings.json` 写入 `"launchFullscreen": true`）后摘要“跟随全局 · … 窗口 全屏 …”，再次启动命令行同样含 `--fullscreen`、无窗口宽高，窗口 1366×768，退出码 0；夹具已清理。

8. **按版本覆盖**：见 7.13。首页「启动设置」的覆盖优先于全局值，但只覆盖内存/窗口/GC/额外 JVM 参数；Java、下载源、版本隔离与玩家名仍取全局设置。

**边界**：全局启动选项是所有版本的默认值，单个版本可在首页「启动设置」中覆盖内存/窗口/GC/额外 JVM 参数与全屏（见 7.13）；支持全屏（`--fullscreen`，由 `GameArguments.AdvanceArguments` 追加；全屏时忽略窗口宽高且不传 `--width/--height`），但它依赖 ProjBobcat 2.1.2 的 `ParseAdditionalArguments` 路径：仅当版本 `AvailableGameArguments` 含 `has_custom_resolution` 时窗口/全屏参数才会追加，旧版或缺少该标记的自定义版本勾选全屏不会生效；全屏只实测 Windows 原版 1.21.8（整屏 1366×768）；不检测 GC 与 Java 版本是否兼容（ZGC 需要 JDK 17+，不兼容时由 JVM 启动失败并显示日志）；额外 JVM 参数不支持引号与换行、不能含空格分隔的参数值；额外参数会原样出现在系统进程列表中（启动器日志只记录数量）。

### 7.12 Java 运行时下载（设置页与首页一键下载）（`Backend/MojangJavaRuntimeInstallService.cs`、`Platform/JavaRuntimeProvider.cs`、`Desktop/ViewModels/SettingsPageViewModel.cs`、`Desktop/ViewModels/HomePageViewModel.cs`、`Desktop/Views/HomePageView.axaml`）

为没有合适 Java 的用户提供 Minecraft 官方 Java 运行时下载；由用户显式触发，不改动系统 Java。设置页可手动选择主版本并填入路径；首页在自动模式缺少合适 Java 时提供一键下载，完成后自动选用、不写设置：

1. 接口与结果：Core `IJavaInstallService.InstallAsync(requiredMajorVersion, progress, ct)` → `JavaInstallResult`（成功：可执行文件路径、探测主版本、显示名、下载字节数、文件数；失败：中文原因）；进度为 `JavaInstallProgress`；`LauncherRules.IsSupportedJavaDownloadMajor` 限定 8 / 17 / 21 / 25，`ManagedJavaDirectoryName = "java"`。
2. 组件映射：8 → `jre-legacy`、17 → `java-runtime-gamma`、21 → `java-runtime-delta`、25 → `java-runtime-epsilon`。平台键由 OS + 进程架构决定（Windows `windows-x64` / `windows-x86` / `windows-arm64`，macOS `mac-os` / `mac-os-arm64`，Linux `linux` / `linux-i386`；官方清单没有的平台/架构返回明确失败）。
3. 清单：先取 `https://launchermeta.mojang.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json`，按平台与组件找到 `manifest.url` / `sha1`；再下载运行时清单并校验 SHA1；解析 `files`（directory / file / link）。组件缺失或 `version.name` 为空（如 windows-x86 的 java-runtime-delta）视为不支持。
4. 下载与校验：`files[].downloads.raw` 逐文件下载（8 路并发、单文件 120 秒超时、整体 600 秒超时），每个文件流式写入暂存目录并计算 SHA1，校验 `raw.sha1` 与 `raw.size`；任一失败即终止并清理。清单相对路径经 `ResolveUnderRoot` 校验，拒绝 `..`、绝对路径与越界目标（离线单测覆盖）。
5. 组装：先下载到 `<data>/java/.staging-<guid>`；Unix 上为 `link` 创建符号链接、为 `executable` 文件补执行位；完成后删除已有的 `<data>/java/<component>` 并移动暂存目录为目标目录。最后 `ProbeAsync(<target>/bin/java[.exe])` 验证真实可执行；探测失败会删除目标目录并返回失败；`finally` 清理暂存目录。
6. 发现：`JavaRuntimeProvider` 的候选列表最前面加入 `<data>/java/<component>/bin/java[.exe]`（及 `Contents/Home/bin` 布局），忽略 `.staging-*`；这样下载的运行时不会被系统里的 48 个候选挤掉，并可在留空 Java 路径时被自动选择。
7. 界面：设置页 Java 区域新增「没有合适的 Java？下载 Minecraft 官方运行时」：主版本下拉（Java 21 推荐 / 17 / 8 / 25）、进度条与状态文本；下载期间禁用按钮；成功后自动探测并填入 `JavaExecutablePath`，提示点击「保存设置」后生效；保存时校验路径存在。加载/刷新设置页不会自动触发下载。
8. **真实 E2E（2027-01-02，Windows，全新夹具）**：安装原版 1.21.8 后，在设置页选择 Java 21 并点击「下载并安装 Java」：实际下载并校验 402 个文件、100,488,844 字节，安装到 `data\java\java-runtime-delta`；`java.exe -version` 输出 `openjdk version "21.0.13.1"`（Microsoft build）；探测列表首项为 `Microsoft 21.0.13.1 (x64)` 并自动填入路径；保存后启动原版 1.21.8，启动日志显示 `使用 Java 21：…\data\java\java-runtime-delta\bin\java.exe`，进程 `ExecutablePath` 指向该下载运行时；进入 `Minecraft 1.21.8` 窗口，优雅关闭退出码 0。夹具（含下载的运行时）已清理。
9. **首页一键下载**：`HomePageViewModel` 注入 `IJavaInstallService`；`UpdateJavaDownloadState` 在“设置有效 + 未手动指定 Java 路径 + 选中且未损坏的版本 + 存在可下载目标主版本 + 当前自动选择的 Java 缺失或低于版本要求”时置 `NeedsJavaDownload`；面板 `ShowJavaDownloadPanel = NeedsJavaDownload || IsDownloadingJava || HasJavaDownloadMessage` 显示在首页运行环境卡片下方：标题“缺少可用的 Java 运行时 / Java 运行时已就绪”、所需版本与约 100 MB 说明、进度条、状态消息与「下载 Java N」按钮。目标主版本取版本 `javaVersion.majorVersion` 向上映射到 8/17/21/25（未知 → 21；>25 不提供）。`DownloadJavaCommand` 仅在 `NeedsJavaDownload`、未下载、未加载、未启动且设置有效时可执行；与设置页相同地以锁 + 会话号隔离进度与终态；完成后 `DiscoverAsync`（并合并手动路径探测）→ `UpdateJavaDisplay`，自动按版本要求选用，不写 `settings.json`、不自动启动；成功/仍不满足/失败/异常分别更新消息、状态与日志（`AddLog` 记录下载路径）。切换版本、刷新首页（`LoadAsync`）清空下载提示；下载中仍显示进度；`IsDownloadingJava` / `IsLoading` / `IsLaunching` 变化时刷新命令可执行性。
10. **真实 E2E（2027-01-02，Windows，首页一键下载）**：全新夹具 `D:\FoxesJavaE2E`（便携模式，游戏目录 `D:\FoxesJavaE2E\game`，`javaExecutablePath` 为空），在剥离 `JAVA_HOME` / `JDK_HOME` 且 `PATH` 仅含 Windows 系统目录的进程中启动（本机 JDK 均不可见）。经安装页（BMCLAPI）安装原版 1.21.8 后回首页：Java 卡片“未检测到 Java”，状态提示“未检测到 Java 运行时，可点击「下载 Java 21」安装官方运行时后再启动。”，下方显示“缺少可用的 Java 运行时”面板与「下载 Java 21」。点击后显示“正在下载 Java 21 运行时（java-runtime-delta）：38%，文件 401/402…”，下载 402 个文件、100,488,844 字节到 `home\data\java\java-runtime-delta`；完成后卡片“Java 21 / 自动选择 · Microsoft 21.0.13.1 (x64)”、面板“Java 运行时已就绪”与“已下载并安装 Java 21（…）：…\java.exe。已自动选用，现在可以启动游戏。”、状态“Java 21 已就绪，现在可以启动游戏。”、按钮隐藏，`settings.json` 的 `javaExecutablePath` 仍为空。启动游戏：进程 `ExecutablePath` 为下载的 `java-runtime-delta\bin\java.exe`，界面日志显示“使用 Java 21：…”，游戏进入 `Minecraft 1.21.8` 标题画面，优雅关闭退出码 0；夹具（含下载的运行时）已清理。

**边界**：只从 Mojang 官方运行时清单下载，没有镜像、断点续传或旧组件清理；每个运行时约 100 MB；重复安装会先删除同组件旧目录再移动新目录，若移动失败旧运行时不会回滚（需重新下载）；不修改系统 Java；自动模式下缺少合适 Java 时首页会提示并可一键下载（不会自动触发，且手动指定 Java 路径时不提示）；官方清单没有 Linux arm64 等平台，会提示不支持；只在 Windows 上真机验证，Linux/macOS 的链接/执行位与探测逻辑仅由单元测试与代码覆盖。下载、校验或探测失败不会留下目标运行时（暂存目录清理；探测失败会删除目标目录）。首页一键下载仅在自动模式且存在可下载目标主版本时显示；不写设置、不自动启动；下载后仍不满足要求时保留面板与错误并可重试。

### 7.13 按版本启动设置（`Core/Settings/VersionLaunchOptions.cs`、`Core/Settings/JsonVersionLaunchOptionsService.cs`、`Desktop/ViewModels/HomePageViewModel.cs`、`Desktop/Views/HomePageView.axaml`）

目标：允许为单个游戏版本覆盖内存、窗口、GC、额外 JVM 参数与全屏启动，而不影响设置页的全局启动选项与其它版本。

1. 模型与校验：`VersionLaunchOptions`（`MinMemoryMb`、`MaxMemoryMb`、`WindowWidth`、`WindowHeight`、`GcMode`、`AdditionalJvmArguments`、`LaunchFullscreen`）是不可变 record，`FromSettings(global)` 用于新建覆盖时以全局值预填。`VersionLaunchOptionsValidator` 复用 `LauncherRules`（内存范围、最小≤最大、分辨率 0×0 或成对且 640×360–7680×4320、GC 枚举、额外 JVM 参数长度/数量/危险项）并使用与全局设置相同的中文错误文案，`Normalize` 去除额外参数首尾空白。
2. 持久化：`IVersionLaunchOptionsService`（`LoadAsync` / `SaveAsync(versionId, options)` / `DeleteAsync(versionId)`）；`JsonVersionLaunchOptionsService` 读写 `<ConfigDirectory>/version-launch-options.json`，格式 `{ "versions": { "<版本 ID>": { "minMemoryMb": 1536, ... } } }`，camelCase、缩进、UTF-8 无 BOM、容忍注释与尾随逗号；版本 ID 经 `InstallRequestValidator.IsSafeVersionId` 校验，加载与查找不区分大小写；`SemaphoreSlim` 串行化；保存/删除先写同目录临时文件再 `File.Move(..., overwrite: true)`；删除最后一个覆盖后写入 `"versions": {}`。文件缺失/空/损坏（`JsonException`、IO、权限）→ 记日志并按“没有覆盖”处理，不修改 `settings.json`；无效条目（内存/窗口/GC/参数非法、版本 ID 非法、值为 null）加载时忽略并记警告，下一次保存会丢弃这些无效条目；`launchFullscreen` 为错误类型时整份文件 JSON 解析失败、按“没有覆盖”处理。
3. 首页状态：`HomePageViewModel` 在 `LoadAsync` 中加载全局设置后加载覆盖字典（读取失败只记警告并清空）；`SelectedVersionLaunchLabel` 计算当前版本生效摘要（“启动选项：跟随全局 · 内存 …，GC …，窗口 …，额外 JVM 参数 N 项”或“启动选项：按版本覆盖 · …”），`VersionLaunchPanelGlobalHint` 显示全局值；`HasVersionLaunchOverride` 控制「恢复全局」是否可见/可执行。`OnSelectedVersionChanged` 关闭面板并刷新摘要。
4. 面板：`IsVersionLaunchPanelOpen` 控制卡片显隐；`ToggleVersionLaunchPanelCommand` 打开时以覆盖值（无覆盖则全局值）预填 `VersionLaunchMinMemoryMb` / `VersionLaunchMaxMemoryMb` / `VersionLaunchWindowWidth` / `VersionLaunchWindowHeight` / `SelectedVersionLaunchGcMode` / `VersionLaunchAdditionalJvmArguments` / `VersionLaunchFullscreen`，同时关闭 mod 面板与删除确认；打开 mod 面板或请求删除版本会关闭启动设置面板。`SaveVersionLaunchOptionsCommand` 校验并保存，成功后写回规范化值、刷新摘要、状态与日志（日志只记内存/GC/窗口/额外参数数量，不打印参数内容）；失败（校验或 IO）显示面板内错误且不改变已保存覆盖。`ClearVersionLaunchOverrideCommand` 调用 `DeleteAsync`、移除内存条目、以全局值回填字段并刷新摘要，状态提示“已清除版本 X 的启动设置，恢复为全局设置。”。切换版本、关闭面板或点击「启动游戏」时丢弃未保存修改（启动前 `CloseVersionLaunchPanel`）；启动始终使用已保存覆盖或全局设置。
5. 启动合并：`LaunchAsync` 通过 `ResolveEffectiveLaunchOptions(versionId)` 取覆盖或 `FromSettings(_settings)`，再校验一次；`LaunchRequest` 的内存/窗口/GC/额外参数/全屏来自生效值，`JavaExecutablePath`、`PlayerName`、`VersionIsolationMode` 等仍来自全局；请求日志附加“启动选项：使用版本 <id> 的专属设置。/使用全局设置。”，后端 `ProjBobcatGameLauncher` 的摘要打印生效值。
6. 删除版本：`ConfirmDeleteVersionAsync` 在删除版本目录成功后尽力调用 `DeleteAsync(version.Id)` 并移除内存条目；清理失败只记警告，不阻断删除。
7. 测试与 E2E：Core 覆盖校验、规范化、`FromSettings`、JSON 往返/多版本/覆盖写/非法输入不写文件/非法版本 ID/删除/空文件/损坏恢复/无效条目忽略/大小写无关/全屏字段；Desktop 覆盖首页摘要、面板预填与关闭、保存后启动请求、非法值不保存、服务异常、恢复全局、切换版本、删除清理、加载失败、未保存修改丢弃、与 mod/删除确认面板互斥、全屏覆盖与全局全屏预填、覆盖关闭全屏时优先于全局全屏；真实 E2E 见第 10 节（2027-01-02：设置 1536–2560 MB、1024×576、ParallelGC、`-Dfoxes.e2e=version-options` 并保存，重启后保留；启动命令行与窗口外框 1026×608 核对；「恢复全局」后回到 1024–2048 MB、G1、默认窗口 856×512，退出码 0；全屏 E2E：按版本全屏（窗口字段仍为 1024×576）与设置页全局全屏两次启动命令行均含 `--fullscreen`、无 `--width/--height`，窗口整屏 1366×768，退出码 0）。

**边界**：只覆盖内存/窗口/GC/额外 JVM 参数与全屏五组选项，按整组保存，不支持只覆盖其中一项；Java、下载源、版本隔离、玩家名与启动前行为仍使用全局设置；游戏运行中可编辑并保存，但对正在运行的游戏不生效，下次启动生效；未保存修改在切换版本、关闭面板或启动时丢弃（启动使用已保存的覆盖或全局值）；损坏文件按无覆盖处理，不修改 `settings.json`；无自定义版本/按配置档案（profile）切换，也无“另存为全局”；删除版本时尽力清理覆盖（失败只记日志）。

### 7.14 启动前自动补全（`Core/Settings/LauncherSettings.cs`、`Desktop/ViewModels/HomePageViewModel.cs`、`Desktop/Views/SettingsPageView.axaml`、`Desktop/Views/HomePageView.axaml`）

目标：在用户点击「启动游戏」时自动修复预检可补全的缺失/损坏文件，避免“缺文件 → 去点补全 → 再回来启动”的来回操作；默认关闭，保持保守行为。

1. 设置：`LauncherSettings.AutoRepairBeforeLaunch`（默认 `false`，JSON `"autoRepairBeforeLaunch"`）；设置页新增「启动前检查」分区与复选框「启动前自动补全缺失或损坏的资源」，`SettingsPageViewModel` 的 `Apply` / `BuildDraft` 传递；无额外校验规则，全局设置（不按版本覆盖）。
2. 首页可启动判定：`CanLaunch` 在有预检错误时，仅当 `AutoRepairBeforeLaunch && PreflightCanRepair` 仍允许启动；`PreflightCanRepair` 变化也会触发 `LaunchCommand` 重新判定。预检卡片在错误可补全且开启自动补全时显示“已开启启动前自动补全：点击「启动游戏」会先补全缺失文件，再继续启动。”；状态栏文案相应变为“先补全再启动”的提示（`LoadAsync` 与预检状态更新共用 `BuildRepairablePreflightStatusMessage`）。
3. 启动流程（`LaunchAsync`）：在原有设置/覆盖校验、日志清空、`IsLaunching = true` 之后、调用后端 `LaunchAsync` 之前，若开启自动补全则 `await TryAutoRepairBeforeLaunchAsync(selected)`：
   - 先 `RefreshPreflightAsync(updateStatus:false)` 重新预检（读取磁盘最新状态，避免首页状态过期）；无错误直接继续；有错误但 `CanRepair=false` → 设错误状态并中止（不补全、不启动）。
   - 若可补全：记录“启动前检查发现缺少运行文件，已开启自动补全：先补全资源，再启动游戏。”，调用共用补全实现 `RunRepairAsync(selected, autoRepair: true)`：设置 `IsRepairing`/进度，只下载缺失或 SHA1 校验失败的文件（与手动「补全资源」完全相同的 `CompleteResourcesAsync`、进度互斥锁、镜像回退与日志），成功后重新预检；返回是否补全成功且预检通过。
   - 自动补全失败 → 状态/日志为“启动前自动补全失败：…”，不启动；补全成功但复检仍有错误 → “资源自动补全后仍未通过启动前检查：…”，不启动；成功 → 状态“资源已自动补全，正在启动游戏…”，继续构造并提交启动请求。
   - `IsLaunching` 在自动补全前已为 true，避免重复点击；`IsRepairing` 期间按钮显示“正在补全资源…”，完成后显示“正在启动…”。`LaunchAsync` 的 finally 复位 `IsLaunching`，`RunRepairAsync` 的 finally 复位 `IsRepairing` 与进度。补全/预检异常由 `RunRepairAsync` 捕获；`LaunchAsync` 外层 catch 仍兜底。
4. 手动「补全资源」：`RepairResourcesAsync` 改为校验后调用 `RunRepairAsync(selected, autoRepair:false)`；手动路径的日志/状态文案（“开始补全 …”“资源已补全（新增 N 个文件），可以启动游戏了。”“补全资源失败：…”“资源补全后仍有问题：…”）保持不变，`CanRepair` 判定不变。
5. 边界：默认关闭；仅点击「启动游戏」时触发，不后台/定时自动修复；仅当 `CanRepair` 为真时自动补全；只处理客户端 jar、运行库/本地库、资源索引与资源对象，不修复版本 JSON、旧版 virtual assets、logging 配置、存档与 mods；不提供单独的“自动补全取消”按钮（关闭启动器可终止进程与请求）；补全/复检期间禁用启动、手动补全、版本切换等冲突操作；自动补全使用全局设置，不读取按版本覆盖（补全没有按版本差异）；不写 `version-launch-options.json`；不改变后端启动前复检（失败仍会返回错误并刷新首页预检）。
6. 测试与 E2E：Desktop 覆盖默认禁用时启动按钮禁用、开启后可启动+提示、自动补全只调用一次并继续启动（日志顺序、请求参数、`CompleteResourcesAsync` 请求）、无需补全直接启动、补全失败不启动、补全后仍失败不启动、预检变为不可补全不补全不启动；Core 覆盖 `autoRepairBeforeLaunch` 默认 false 与 JSON 往返；真实 E2E 见第 10 节（2027-01-02：删除 `lwjgl-3.3.3.jar` → 默认预检阻断；开启后启动自动只补 1 个文件 785,029 字节并恢复 SHA1，游戏启动进入标题画面，退出码 0）。

### 7.15 Modrinth 搜索、安装与更新（含必需依赖）（`Backend/ModrinthService.cs`、`Core/Abstractions/IModCatalogService.cs`、`Desktop/ViewModels/HomePageViewModel.cs`、`Desktop/ViewModels/ModrinthProjectViewModel.cs`、`Desktop/Views/HomePageView.axaml`）

目标：在首页 Mod 管理面板内完成“按当前实例筛选搜索 → 安装最新兼容版本（并递归安装必需依赖）→ 检查已安装 mod 更新 → 安全更新单个 mod → 刷新 mod 列表/数量”的闭环，不离开启动器。实际调用 Modrinth v2 API 与 CDN，无镜像或离线缓存。

1. **Core 接缝与模型**：`IModCatalogService.SearchModsAsync(query, minecraftVersion, loader, limit = 8, ct)` 与 `InstallLatestAsync(ModInstallRequest, ct)`；`ModProjectSummary`（ProjectId/Slug/Title/Description/Author/Downloads）、`ModInstallRequest`（GameDirectory/VersionId/MinecraftVersion/Loader/ProjectId/ProjectTitle）、`ModInstallResult`（Succeeded/ErrorMessage/FileName/VersionNumber/VersionType/BytesDownloaded/AlreadyInstalled/`Dependencies`，`Success`/`Failure` 工厂可带依赖结果）、`ModDependencyInstallResult`（ProjectId/Title/FileName/VersionNumber/AlreadyInstalled/Succeeded/ErrorMessage）。`ModrinthService` 在 `BackendServiceCollectionExtensions` 注册为 `IModCatalogService` 单例；HTTP 通过 `IHttpClientFactory` 的 `GameInstallService.HttpClientName`（客户端总超时为无限，具体请求用链接 CTS 控制 30 / 30 / 30 / 180 秒超时）。更新另有 `CheckUpdatesAsync(ModUpdateCheckRequest, ct)` 与 `UpdateInstalledAsync(ModUpdateRequest, ct)`；`ModUpdateCheckRequest`（GameDirectory/VersionId/MinecraftVersion/Loader）、`ModUpdateInfo`（ProjectId/ProjectTitle/CurrentFileName/CurrentSha1/LatestVersionNumber/LatestVersionType/LatestFileName/LatestFileSha1）、`ModUpdateCheckResult`（Succeeded/ErrorMessage/ScannedCount/IdentifiedCount/Updates）、`ModUpdateRequest`（GameDirectory/VersionId/MinecraftVersion/Loader/ProjectId/ProjectTitle/CurrentFileName/CurrentSha1/ExpectedLatestSha1）、`ModUpdateResult`（Succeeded/ErrorMessage/OldFileName/NewFileName/VersionNumber/VersionType/BytesDownloaded/NewFileAlreadyPresent）；更新查询/版本列表/项目标题各 30 秒超时、下载 180 秒。
2. **搜索**：仅允许 `Fabric` / `Quilt` / `Forge` / `NeoForge`，分别映射为 `fabric` / `quilt` / `forge` / `neoforge`；`BuildSearchUrl` 生成 `/search?query=…&limit=…&index=relevance&facets=…`，facets 为 `[["project_type:mod"],["versions:<mc>"],["categories:<loader>"]]`；query 去首尾空格并截断到 64 字符，limit 夹在 1–20（UI 固定传 8）；请求带 `User-Agent: FoxesLauncher/0.1.0 (+…)` 与 `Accept: application/json`。解析 `hits`：跳过空或非法的 `project_id`（`^[A-Za-z0-9_-]{1,64}$`），标题为空时回退 slug / project_id，描述为空保留、超过 240 字符截断并加 `…`，下载数读 `downloads`；HTTP 非 2xx、超时、`HttpRequestException` 与坏 JSON 都转为中文错误（消息经脱敏与截断），返回至多 `limit` 项。
3. **版本选择与依赖读取**：`BuildVersionsUrl` 请求 `/project/{projectId}/version?loaders=["<loader>"]&game_versions=["<mc>"]`（JSON 数组经 URL 编码）。安装前校验 loader、Minecraft 版本 ID、项目 ID、游戏目录为绝对路径、版本 ID 安全、`versions/<id>` 存在且是 `versions/` 的直接子目录，并拒绝 reparse point 形式的版本目录与链接的 mods 目录（`SafePath.ResolveUnder`）。解析版本数组：过滤 `loaders` 含当前 loader 且 `game_versions` 含当前 MC 的条目；每条取主文件（`primary=true` 优先，否则首个），要求 `https`、安全的 `.jar` 纯文件名（≤180 字符、不含 `/\:*?"<>|` 与控制字符、首尾无空白、`Path.GetFileName` 等于原名）、40 位十六进制 SHA1、`size` 在 1–256 MB；优先取 `version_type=release`，否则取接口顺序中的首个兼容版本。同时读取所选版本的 `dependencies` 数组（`project_id`、`version_id`、`dependency_type`），`version_id` 需符合 `^[A-Za-z0-9_-]{1,64}$`，否则视为未指定。根项目 ID 使用版本响应中的 `project_id`（缺失时回退请求 ID），用于自依赖/循环判断。没有兼容版本、项目 404、版本列表 HTTP 非 2xx、坏 JSON 均返回失败文案（例如“没有找到与 Fabric · Minecraft 1.21.8 兼容的 mod 版本。”）。
4. **必需依赖解析**：`ResolveDependencyPlanAsync` 从根版本开始深度优先处理 `required` 依赖（忽略 `optional` / `embedded` / `incompatible`）。每个依赖先取项目标题（`GET /project/{id}`，失败时回退项目 ID，只影响展示），再选版本：若声明 `version_id`，请求 `GET /version/{versionId}` 并要求 `project_id` 匹配、`loaders`/`game_versions` 兼容且主文件合法；该请求失败、不兼容或不属于该项目时回退到该依赖的最新兼容版本（记录日志）。未指定 `version_id` 或回退时，按与根相同的最新兼容规则选择（release 优先，否则首个兼容；无兼容即失败）。`visited` 以项目 ID 去重并阻断自依赖/循环；依赖上限 16 个、层级上限 8（超过返回中文失败）；计划按“传递依赖在前、直接依赖在后”收集。依赖解析在安装任何新文件之前完成，解析失败不改动 mods 目录。标题、pinned 版本与依赖版本列表各 30 秒超时；依赖解析逐项串行。
5. **安装与校验**：先为根 mod 计算 `SafePath.ResolveUnder(modsDirectory, fileName)` 目标并确认父目录就是 mods 目录；创建 mods 目录。若根目标已存在：SHA1 与期望一致则标记根 `alreadyInstalled`（仍继续解析/安装必需依赖），不同则立即失败“mods 目录已存在同名文件 …，为避免覆盖已取消安装…”且不解析依赖、不改动 mods 目录。依赖按计划顺序逐个安装：每个依赖同样先检查目标同名文件（相同跳过并标记 `AlreadyInstalled`，不同则失败），再下载到 `mods/.<fileName>.<guid>.part`（`ResponseHeadersRead` 流式写入，180 秒超时），先校验文件长度等于 `size`、再校验 SHA1；都通过后 `File.Move(temp, target, overwrite: false)` 原子落位。某个依赖失败时根 mod 不安装（已存在的根文件保留），返回失败并带已尝试的依赖结果；根 mod 最后安装，若根下载/校验失败，已成功安装的依赖保留并随失败结果返回。同名比较只按文件名与 SHA1，不检测同一项目的其它文件名/版本。大小或 SHA1 不符时不落盘并在 `finally` 删除 `.part`；HTTP/网络/IO/权限错误映射为中文失败；调用方取消向上传播。
6. **更新检查**：`CheckUpdatesAsync` 校验加载器、Minecraft 版本 ID 与实例/版本目录（拒绝链接与越界）；`versions/<id>/mods` 不存在时成功返回 `ScannedCount=0`。只枚举顶层已启用的 `.jar`（忽略 `.jar.disabled`、其它扩展名与子目录），逐个计算 SHA1（读失败的文件记 Warning 并跳过，相同 SHA1 只保留首个文件名）。以每批最多 64 个哈希调用 `POST /v2/version_files/update`，请求体 `{"hashes":[…],"algorithm":"sha1","loaders":["<loader>"],"game_versions":["<mc>"]}`；响应为“当前哈希 → 最新兼容版本对象”。只接受属于本批的哈希，并复用与安装相同的版本/主文件校验；`IdentifiedCount` 按响应中命中的哈希计数（含已最新）。`/version_files/update` 对已最新的哈希也会原样返回当前版本，因此只有“最新主文件 SHA1 ≠ 当前文件 SHA1”才列为更新；同一项目的多个旧版本文件各自列出。更新项按项目 ID、当前文件名排序，项目标题经 `GET /project/{id}` 按项目缓存查询，失败回退项目 ID。HTTP 非 2xx、超时、网络失败、坏 JSON 与扫描目录失败返回中文错误（超时/网络失败保留已扫描与已识别计数，HTTP 失败带状态码）。
7. **安全更新**：`UpdateInstalledAsync` 校验加载器、Minecraft 版本、项目 ID、两个 40 位十六进制 SHA1、当前文件名安全与实例目录，确认当前文件存在且 SHA1 等于 `CurrentSha1`（否则“当前 mod 文件内容已变化，请重新检查更新。”）。再复用安装的 `FetchLatestCompatibleAsync` 重查最新兼容版本：若最新主文件 SHA1 == 当前 SHA1 返回“当前已是最新版本，无需更新。”；若与 `ExpectedLatestSha1` 不同返回“该 mod 的最新版本已变化，请重新检查更新。”；新文件名必须安全。之后：① 目标同名：下载到 `mods/.<fileName>.<guid>.part`，校验大小与 SHA1 后再次确认旧文件 SHA1 未变，再 `File.Move(temp, target, overwrite: true)`；② 目标不同名且已存在：SHA1 与最新一致则确认旧文件未变后删除旧文件，返回 `NewFileAlreadyPresent=true`、`BytesDownloaded=0`（不重下）；不同则失败并保留两文件；③ 目标不同名且不存在：下载校验、再次确认旧文件后 `File.Move(temp, newTarget, overwrite: false)` 再删除旧文件；删除旧文件失败时尝试删除新文件回滚（并报告是否回滚成功）。下载/校验/HTTP/IO 失败保留旧文件并清理 `.part`；更新不安装新版本新增的依赖、不修改 `.jar.disabled`、不处理同一项目的其它旧版本文件。
8. **界面**：`HomePageViewModel` 注入 `IModCatalogService`；暴露 `ModrinthResults`、`ModrinthSearchText`、`IsSearchingModrinth`、`IsInstallingModrinthMod`、`HasSearchedModrinth`、`HasModrinthResults`、`HasModrinthSearchError` / `ModrinthSearchError`、`ModrinthMessage` / `HasModrinthMessage` / `ModrinthMessageIsError`，以及 `IsModrinthSupported`（非损坏且加载器受支持）、`IsModrinthUnsupported`、`ModrinthLoaderHint`、`ModrinthFilterHint`（显示筛选条件、目标 mods 目录与“会自动安装必需依赖（不安装可选/嵌入依赖）”）、`ModrinthSearchButtonText`、`ShowModrinthEmptyHint`。`SearchModrinthCommand` 仅在 Mod 面板打开、加载器受支持、设置有效、未加载 mod 且未搜索/安装时可执行；空 query 只提示不请求；每次搜索用 `_modrinthSearchRequestId` 丢弃过期结果。`InstallModrinthProjectCommand` 行级 `IsInstalling` / `IsInstalled` 防重入；游戏运行、启动、补全、删除版本或正在安装 mod 时拒绝并给出 Warning 状态；成功后置 `item.IsInstalled = true`，消息列出必需依赖（已存在的标“已存在”），日志逐个记录依赖安装/跳过，状态在新建根时标注“含 N 个必需依赖”，再调用 `ReloadModsAsync` 与 `RefreshModsCountAsync` 刷新列表与首页 `mods：N 个`。安装失败时，若 `result.Dependencies` 中已有成功安装的依赖，消息追加“已安装的必需依赖：…”，并刷新 mod 列表/数量；否则保持原状并显示中文原因；根项目保持可重试。`ModrinthProjectViewModel` 展示标题、简介（空则“（没有简介）”）、`作者 X · N 次下载` 与安装按钮（正在安装… / 已安装 / 安装最新版）。关闭 Mod 面板（含切换版本、刷新环境）时 `ResetModrinthSearchState` 清空结果、错误、消息与搜索文本并递增请求编号；搜索/安装期间搜索按钮不可用，安装期间对 mod 的启用/禁用、删除与再次安装会被拒绝。`HomePageView.axaml` 在 Mod 管理中加分隔线与「从 Modrinth 安装 mod」区块；不支持的加载器显示 `ModrinthLoaderHint` 并隐藏搜索区。更新区（`ModUpdateViewModel`：ProjectId/Title/CurrentFileName/CurrentSha1/LatestVersionNumber/LatestFileName/LatestFileSha1、`ChangeLabel` = “当前 … → 最新 …（…”）、`UpdateCommand`/`IsUpdating`/`IsUpdated`/`UpdateButtonText`）：`ModrinthUpdates`、`IsCheckingModrinthUpdates`、`HasModrinthUpdates`、`ModrinthUpdateMessage`/`HasModrinthUpdateMessage`/`ModrinthUpdateMessageIsError`、`ModrinthUpdateButtonText`（检查中… / 检查更新）。`CheckModrinthUpdatesCommand` 仅在 Mod 面板打开、加载器受支持、设置有效、未加载 mod 且未搜索/安装/检查时可执行；调用 `CheckUpdatesAsync`，按 `_modrinthUpdateRequestId` 丢弃过期结果；成功无更新显示“未发现可用更新：已检查 N 个已启用 jar，识别 M 个 Modrinth mod。”，有更新显示“发现 K 个可用更新（…）。”并列出更新项；失败显示错误并写日志/状态；检查为只读。更新项 `UpdateCommand` 在游戏运行/启动/补全/删除版本/安装或检查中拒绝并给出 Warning；调用 `UpdateInstalledAsync`（携带 CurrentFileName/CurrentSha1/ExpectedLatestSha1）；成功置 `IsUpdated = true`（按钮“已更新”不可再点），消息区分“已更新至 …（新文件，大小），旧文件 … 已移除”与“已存在新文件 …，旧文件 … 已移除”，写日志/状态并刷新列表/数量；失败显示“更新 X 失败：…”，保留条目可重试并刷新列表/数量。关闭面板/切换版本/刷新环境清空更新状态；启停/删除/安装成功后清空更新列表避免陈旧；检查/更新与搜索、安装、启停/删除互斥。
9. **边界与测试**：只支持 Fabric / Quilt / Forge / NeoForge 精确匹配（Quilt 不回退 Fabric，原版/OptiFine 等显示不支持）；搜索只取前 8 项，无分页/排序/分类/图标/项目页；根 mod 只取最新兼容版本（release 优先，否则首个兼容），不提供卸载/同一 mod 多版本自动冲突处理（历史版本选择见 7.17；重复 mod 检测与清理见 7.18），不读取 jar 元数据或判断实际运行兼容性（除 Modrinth 声明的 loader 与 game_versions 外）。依赖自动安装只处理 `required`：pinned `version_id` 优先、不可用回退最新兼容；optional/embedded/incompatible 忽略；上限 16 个/8 层；先装依赖后装根；解析失败不改动 mods 目录；依赖失败不安装根（已存在根保留），根失败时已装依赖保留；只比较同名文件，已装同一 mod 的其它版本（文件名不同）会与新文件共存，不自动停用/删除；不解决依赖之间的版本冲突，不做事务回滚。只下载主文件（无主文件时取首个），只写 `versions/<id>/mods`，不写共享根 `mods` 与其它版本；同名同 SHA1 跳过、不同拒绝覆盖；只校验 HTTPS、大小与 SHA1；无镜像/缓存/离线/断点续传/进度百分比，只有按钮“正在安装…”与状态消息；API 限流或网络失败只显示错误、不自动重试；逐请求超时（30/30/30/180 秒），无总超时。更新检查只针对已启用 `.jar` 的 SHA1，不读取 jar 元数据：Modrinth 上不存在的自编译/修改版或未知来源 jar 不会列出；已是最新的 jar 只计入“识别”；每批最多 64 个哈希，逐请求 30 秒超时，无总超时/重试/缓存；同一 mod 的多个旧版本文件各自列为更新；更新只处理所选单个文件，不自动安装新版本新增依赖、不批量更新、无自动定时检查/忽略版本；当前文件或最新版本在检查后变化时拒绝并要求重新检查；同名冲突保留两文件，异名写入后删除旧文件失败时会尝试删除新文件回滚。测试：Backend 的 Modrinth 测试共 138 项（基础 37 + 依赖 15 + 更新 25 + 历史版本 22（见 7.17）+ 重复 mod 11（见 7.18）+ 缺失依赖 28（见 7.19）：检查 8 项覆盖批量查询/过滤已最新/忽略 .jar.disabled 与未知哈希/64 个一批/HTTP 失败/空目录/不支持加载器/同项目两个旧版本分别列出；更新 17 项覆盖异名替换并移除旧文件、同名覆盖、新文件已存在仅删旧、同名冲突、当前文件变化、最新版本变化、已是最新、当前文件缺失、非法当前文件名、非法校验信息、下载 SHA1 不符、下载失败、版本列表失败、不装新依赖、不支持加载器）；Desktop 的 Modrinth 测试共 62 项（基础 11 + 依赖 3 + 更新 12 + 历史版本 10（见 7.17）+ 重复 mod 12（见 7.18）+ 缺失依赖 14（见 7.19）：检查列表与计数、无更新、服务失败、异常、面板/加载器禁用、检查中互斥、关闭面板丢弃过期结果、更新成功刷新、新文件已存在、失败可重试、游戏运行中拒绝、启停 mod 清理陈旧条目；另切换版本用例覆盖更新状态清理）。真实 E2E 见第 10 节。

### 7.16 Modrinth 整合包导入（`Backend/ModrinthModpackImportService.cs`、`Core/Abstractions/IModpackImportService.cs`、`Desktop/ViewModels/InstallPageViewModel.cs`、`Desktop/Views/InstallPageView.axaml`）

目标：在「安装版本」页导入本地 Modrinth `.mrpack`，自动完成“安装声明的 Minecraft → 安装唯一加载器 → 下载并校验整合包文件 → 解压覆盖文件 → 刷新实例列表”，复用既有安装/加载器/下载能力。

1. **Core 接缝与模型**：`IModpackImportService.ImportAsync(ModpackImportRequest, IProgress<InstallProgress>?, ct)`；`ModpackImportRequest`（GameDirectory/ModpackFilePath/InstanceName/DownloadSource/JavaExecutablePath）、`ModpackImportResult`（Succeeded/ErrorMessage/VersionId/ModpackName/ModpackVersion/MinecraftVersion/Loader/LoaderVersion/PlannedFileCount/DownloadedFiles/SkippedFiles/UnsupportedFiles/OverrideFiles/DownloadedBytes）。`ModrinthModpackImportService` 在 `BackendServiceCollectionExtensions` 注册为单例，依赖 `IGameInstallService`、`ILoaderInstallService` 与 `IHttpClientFactory`（复用 `GameInstallService.HttpClientName`）。
2. **请求与归档校验**：`.mrpack` 必须是绝对路径、以 `.mrpack` 结尾、存在、大小 1 B–512 MB；`ZipFile.OpenRead` 失败提示不是有效归档；zip 条目上限 6000。根目录必须有 `modrinth.index.json`（读取上限 8 MB，UTF-8）。`GameDirectory` 必须绝对路径（`ProjBobcatGameLauncher.NormalizeDirectory`）；`InstanceName` 若填写必须是安全版本 ID。
3. **索引解析**：根为对象；`formatVersion == 1`；`game == "minecraft"`；`name` 缺省“未命名整合包”（≤120 字符）；`versionId` 可空；`dependencies.minecraft` 必须为安全版本 ID；唯一受支持加载器键 `fabric-loader` / `quilt-loader` / `forge` / `neoforge`（0 个 → 未声明；多个 → 拒绝），其值必须安全。`files` 必须为数组（≤2000）；每项：`path`（相对 `/` 路径，≤400 字符、无 `\`、无控制字符、每段 ≤200、非 `.`/`..`、无 `< > : " | ? *`、首尾无空格、不以 `.` 结尾、非 Windows 保留设备名）；`env.client` 缺省 `required`，只允许 `required` / `optional` / `unsupported`；`unsupported` 计入 `UnsupportedFiles` 并跳过（不要求哈希/大小/URL）；其余：`hashes.sha1` 必须 40 位十六进制，`hashes.sha512` 可选但出现时必须 128 位十六进制；`fileSize` 1 B–512 MB；`downloads` 至少一个 HTTPS URL（去重、最多 8 个）；重复路径（大小写不敏感）拒绝；累计大小 >4 GB 拒绝。
4. **目标实例名与路径保护**：Fabric / Quilt：`InstanceName` 优先；否则“整合包名 版本”（清洗 `/:*?"<>|` 与控制字符为 `-`、折叠空白、去首尾与结尾点、名 ≤80、版本 ≤40、总 ≤128；为空/保留名时回退 `modpack-<mc>-<loader>-<loader 版本>`；等于 MC 版本时追加 `-modpack`）。Forge / NeoForge：必须使用 `LoaderInstallRequest.DefaultVersionId`（`<mc>-forge-<loader>` / `neoforge-<loader>`）；自定义其它名字直接失败。实例名不能等于原版版本名。文件与 overrides 不得写 `versions/` 或 `<实例名>.json`（在任何安装前校验；加载器返回意外实例名时重新校验）。
5. **安装编排**：阶段进度映射：Minecraft 0–45%、加载器 45–60%、整合包文件 60–92%、overrides 92–100%。先 `InstallVersionAsync(mc, DownloadSource)`（已存在时补全缺失文件）；失败即返回“安装 Minecraft … 失败”；再 `InstallLoaderAsync`（Fabric/Quilt 传实例名；Forge/NeoForge 传空或默认名；`JavaExecutablePath` 可为空、trim 后传给 Forge/NeoForge；`DownloadSource` 透传）；失败返回“安装 {loader} {version} 失败”；之后以加载器返回的 `VersionId` 为准。只写 `versions/<实例>/…` 与 MC/加载器目录；`versions/<实例>` 若为链接/联接则拒绝。
6. **文件下载与续传**：按索引顺序串行；目标已存在且大小与 SHA1 一致 → `SkippedFiles++`；否则下载到同目录 `.<文件名>.<guid>.part`（不占用目标），先按 URL 顺序尝试（HTTP 非 2xx、单请求 180 秒超时、网络/写入/权限错误、Content-Length 与声明不符、实际大小与声明不符、超过声明大小、SHA1/SHA512 不符都会尝试下一个 URL，最终返回“下载整合包文件 {路径} 失败：…”）；成功后 `File.Move(overwrite: true)`；失败保留目标原文件并清理临时文件。`DownloadedFiles`/`DownloadedBytes` 只在成功后累加；失败返回部分计数（`DownloadedFiles`/`SkippedFiles`/`DownloadedBytes` 等）供 UI 与日志使用。
7. **overrides**：收集 `overrides/` 与 `client-overrides/`（忽略目录项）；每项路径同样验证（路径、Windows 保留名、受保护路径）；条目数 ≤2000、单文件 ≤256 MB、总 ≤512 MB（ZIP 声明的 `Length` 与实际读取都限制）；先 `overrides` 后 `client-overrides`（后者覆盖前者）；写到同目录临时文件再 `Move(overwrite: true)`；失败保留已完成覆盖并返回错误。
8. **界面**：`InstallPageViewModel` 注入 `IModpackImportService`，新增 `ModpackFilePath`、`ModpackInstanceName`、`IsImportingModpack`、`ImportModpackButtonText`（正在导入… / 导入整合包）、`ModpackTargetLabel` 与 `ImportModpackCommand`；`CanImportModpack = !IsLoading && !IsInstalling && IsGameDirectoryValid`；命令与其它安装共用 `IsInstalling` 互斥，使用同一 `_progressGate` / `_installSessionId` 过滤迟到进度；空路径提示不调用服务；请求携带 trim 后的路径、实例名（空 → null）、`DownloadSource` 与设置中的 Java 路径（空 → null）。成功后把 MC 与实例 ID 加入已安装集合并 `ApplyFilter`、刷新已安装版本/加载器列表，显示摘要（“已导入整合包「名称 版本」到实例“…”（Minecraft … · 加载器 …）：下载 N 个文件（大小），跳过 N 个已有文件，忽略 N 个不支持的文件，解压 N 个覆盖文件。可回到首页选择该实例启动。”）；失败/异常/取消显示错误并保留重试；进度消息沿用 `InstallProgress`。`InstallPageView.axaml` 在 NeoForge 与进度卡片之间新增「导入 Modrinth 整合包（.mrpack）」卡片（路径、实例名、目标提示、导入按钮与限制说明）。
9. **边界与测试**：只支持 Modrinth formatVersion 1；不支持 CurseForge/其它格式、导出、升级差异清理（不删除已移除或实例原有文件）、可选文件勾选（required+optional 全装）、包外依赖、脚本；Forge/NeoForge 固定实例名；不修改系统 Java/其它实例；HTTP 只接受 HTTPS 且无镜像/代理；无字节级进度/取消按钮/断点续传（重试重新校验并跳过已完成文件）；失败不回滚已安装 MC/加载器/已写文件。测试：Backend 新增 52 项（Fabric 全流程与计数/校验、跳过已有与替换不符、重复导入、索引缺失/坏 JSON/非 zip/格式/游戏/无或多加载器/缺 MC、不安全路径（12 例）、受保护路径（4 例）、重复路径、无效 env、无 HTTPS URL、不安全 overrides、MC 安装失败、加载器安装失败、首 URL 失败回退、全部 URL 失败与临时文件清理、SHA1/SHA512/大小不符保留旧文件、默认实例名派生/清洗/保留名/空名/128 上限、自定义实例名、非法实例名、四种加载器映射与 Forge/NeoForge 固定名、Forge 自定义名拒绝、进度单调、请求校验）；Desktop 新增 7 项（成功摘要与刷新、空路径、失败重试、异常恢复、导入中互斥与进度、无效游戏目录禁用、实例名留空/自定义与目标提示）。真实 E2E 见第 10 节。

### 7.17 Modrinth 历史版本选择（`Backend/ModrinthService.cs`、`Core/Models/ModVersionSummary.cs`、`Core/Models/ModVersionInstallRequest.cs`、`Core/Abstractions/IModCatalogService.cs`、`Desktop/ViewModels/HomePageViewModel.cs`、`Desktop/ViewModels/ModrinthProjectViewModel.cs`、`Desktop/ViewModels/ModrinthVersionViewModel.cs`、`Desktop/Views/HomePageView.axaml`）

目标：在首页 Mod 管理面板的 Modrinth 搜索结果中展开某个 mod 的兼容历史版本列表，让用户安装指定版本（而非最新版），复用最新版的下载校验、依赖解析与同名防护语义，不离开启动器。

1. **Core 接缝与模型**：`ModVersionSummary`（`VersionId`、`VersionNumber`、`VersionType`、`FileName`、`FileSha1`、`FileSizeBytes`、`PublishedAt`）；`ModVersionInstallRequest`（`GameDirectory`、`VersionId`、`MinecraftVersion`、`Loader`、`ProjectId`、`ProjectTitle`、`ModVersionId`）；`IModCatalogService.GetVersionsAsync(projectId, minecraftVersion, loader, limit = 10, ct)` 返回兼容版本摘要列表，`InstallSpecificVersionAsync(request, ct)` 安装指定版本。
2. **版本列表**：`GetVersionsAsync` 校验加载器（仅 Fabric/Quilt/Forge/NeoForge）、Minecraft 版本 ID 与项目 ID（非法 → `ArgumentException`），复用 `BuildVersionsUrl`（按实例加载器与 Minecraft 版本过滤），请求 30 秒超时；404 → “Modrinth 上不存在该项目，或项目已被移除。”，其它非 2xx → “获取 Modrinth 版本列表失败（HTTP n）。请稍后重试。”，超时/网络/坏 JSON → 对应中文错误；逐项用 `SelectVersion` 过滤（兼容 loader/game_versions 且主文件合法），跳过非法/空版本 ID 与 `project_id` 不匹配的项；按 API 顺序返回，上限夹在 1–20（UI 传 10），`date_published` 解析为 `PublishedAt`（无法解析为 null），不按版本类型筛选。
3. **指定版本安装**：`InstallSpecificVersionAsync` 校验加载器、Minecraft 版本、项目 ID、版本 ID 与实例目录；用 `FetchVersionByIdAsync(selected: true)` 取指定版本（不存在 → “所选 mod 版本不存在或已被移除。”，HTTP/网络/超时/坏 JSON 与不兼容/不属于该项目各有中文错误，不兼容 → “所选版本与当前加载器或 Minecraft 版本不兼容。”，不属于该项目 → “所选版本不属于该项目。”）；随后构造 `ModInstallRequest` 并复用 `InstallResolvedAsync`（自 `InstallLatestAsync` 抽取：根目标检查 → `ResolveDependencyPlanAsync` → 依赖按传递顺序安装 → 根安装），不访问最新版本列表，也不安装其它版本或删除已有文件。
4. **依赖与同名规则**：与最新版完全一致：仅 `required`，pinned `version_id` 优先、不可用回退最新兼容，optional/embedded/incompatible 忽略，上限 16 个/8 层，先依赖后根；同名同 SHA1 跳过、同名不同拒绝覆盖并保留原文件；依赖失败不安装根（已存在根保留），根失败时已装依赖保留；不解决依赖间版本冲突、不处理同一 mod 多版本共存。
5. **界面**：`ModrinthProjectViewModel` 新增 `Versions`、`IsVersionListOpen`、`IsLoadingVersions`、`HasVersions`、`HasVersionError`、`VersionError`、`VersionShowEmptyHint`、`ToggleVersionsButtonText`（历史版本 / 收起版本 / 读取中…）与 `ToggleVersionsCommand`；`ModrinthVersionViewModel` 显示版本号、类型（正式版/测试版/内测版）、大小、本地日期与文件名，提供「安装」「已安装」「正在安装…」状态。`HomePageViewModel.ToggleModrinthVersionsAsync` 一次只展开一个项目，展开时收起其它项目并递增 `_modrinthVersionsRequestId`，调用 `GetVersionsAsync(..., limit: 10)`；切换版本、关闭面板、重新搜索或收起时按编号/状态丢弃过期结果并收起列表（`ResetModrinthVersionItems` 在搜索与 `ResetModrinthSearchState` 中调用）；加载失败在对应结果内显示错误并保留重试。`InstallModrinthVersionAsync` 与最新版共用互斥守卫（游戏运行中、启动、修复、删除版本、安装或检查更新时拒绝并提示）与 `ApplyModrinthInstallSuccessAsync` / `ApplyModrinthInstallFailureAsync` / `ApplyModrinthInstallException`（重置更新状态、刷新 mod 列表与数量）；成功只标记该版本项「已安装」，不改项目的「已安装最新版」状态。`HomePageView.axaml` 在每条结果右侧新增「历史版本」按钮，展开区显示加载中/错误/空提示与版本列表。
6. **边界与测试**：只列出当前加载器与 Minecraft 版本兼容且主文件合法的版本，最多 10 项、按 API 顺序（通常发布时间倒序），不按 release/beta/alpha 筛选，不提供版本搜索/分页/加载更多；只安装所选版本的主文件及其必需依赖，不安装最新版、不删除其它版本、不处理同一 mod 多版本冲突；安装历史版本不会把搜索结果标记为「已安装最新版」，之后「检查更新」仍可能把旧文件列为可更新；版本列表加载失败只在对应结果内显示并可重试；切换项目、重新搜索、关闭面板或切换版本会收起并丢弃过期结果；一次只展开一个项目。测试：Backend 新增 22 项（版本列表元数据/顺序/上限/空列表/404/HTTP 500/坏 JSON/不支持加载器/非法参数；指定版本安装不改装最新版、pinned 依赖、版本不兼容/不属于该项目/不存在/非法版本 ID、同名同 SHA1 跳过与不同拒绝、HTTP 500/坏 JSON/不支持加载器/依赖失败保留已装依赖）（Modrinth 测试截至 7.17 共 99 项，含 7.18、7.19 后 Backend 共 138 项）；Desktop 新增 10 项（加载历史版本与详情、空列表/收起、加载失败、关闭面板丢弃过期结果、指定版本安装并刷新、带依赖、失败重试、游戏运行中拒绝、新搜索重置版本列表、切换项目只展开一个；含 7.18、7.19 后 Desktop Modrinth 测试共 62 项）。真实 E2E 见第 10 节。

### 7.18 Modrinth 重复 mod 检测与清理（`Backend/ModrinthService.cs`、`Core/Models/ModDuplicateCheckRequest.cs`、`Core/Models/ModDuplicateCheckResult.cs`、`Core/Models/ModDuplicateGroup.cs`、`Core/Models/ModDuplicateFile.cs`、`Core/Abstractions/IModCatalogService.cs`、`Desktop/ViewModels/HomePageViewModel.cs`、`Desktop/ViewModels/ModDuplicateGroupViewModel.cs`、`Desktop/ViewModels/ModDuplicateFileViewModel.cs`、`Desktop/Views/HomePageView.axaml`）

目标：在首页 Mod 管理面板内检测同一 Modrinth 项目同时启用了多个版本的重复 mod（同一 mod 的多个 jar 可能让加载器报重复 mod 错误），列出每一组并让用户逐个确认删除多余文件，复用已有 SHA1 识别、mod 文件删除与列表刷新能力，不离开启动器。

1. **Core 接缝与模型**：`ModDuplicateCheckRequest`（`GameDirectory`、`VersionId`）；`ModDuplicateFile`（`FileName`、`VersionNumber`、`VersionId`、`VersionType`、`PublishedAt`）；`ModDuplicateGroup`（`ProjectId`、`ProjectTitle`、`Files`）；`ModDuplicateCheckResult`（`Succeeded`、`ErrorMessage`、`ScannedCount`、`IdentifiedCount`、`Groups`）；`IModCatalogService.CheckDuplicatesAsync(request, ct)` 只读检测，不删除文件。
2. **检测**：`ModrinthService.CheckDuplicatesAsync` 校验实例目录，扫描 `versions/<id>/mods` 顶层已启用 `.jar`（忽略 `.jar.disabled`、其它扩展名与子目录），逐个计算 SHA1（失败只记警告并跳过该文件；同一 SHA1 收集全部文件名）；每批最多 64 个哈希 `POST /v2/version_files`（仅 `hashes` 与 `algorithm: sha1`，不传 `loaders`/`game_versions`），解析 `project_id`、`id`、`version_number`、`version_type`、`date_published`；按 `project_id` 分组，仅保留文件总数 ≥2 的组；组内按发布时间从新到旧排序（无法解析日期的最后，其次版本号与文件名），同一哈希的多个文件名全部列出；项目标题复用 `TryGetProjectTitleAsync`（30 秒超时，失败回退项目 ID）；组按标题、项目 ID 排序。错误：缺/非法实例目录、链接/越界拒绝（复用 `TryResolveInstance`）；“扫描 mods 目录失败：…”；HTTP → “检查 Modrinth 重复 mod 失败（HTTP n）。请稍后重试。”；超时 → “检查 Modrinth 重复 mod 超时，请检查网络后重试。”；网络 → “检查 Modrinth 重复 mod 失败：…”；坏 JSON/非对象 → “Modrinth 返回了无法解析的重复 mod 数据。”；空目录或无重复返回成功空组。
3. **界面**：`ModDuplicateGroupViewModel`（`ProjectId`、`Title`、`Files`、`SummaryLabel`（同时启用 N 个版本 / 仅保留 1 个版本）、`RefreshSummary`）；`ModDuplicateFileViewModel`（`FileName`、`VersionNumber`（空→“未知版本”）、`TypeLabel`、`DetailLabel`（版本号 · 类型 · 本地日期 · 文件名）、`IsConfirmingDelete`、`RequestDeleteCommand`/`ConfirmDeleteCommand`/`CancelDeleteCommand`）。`HomePageViewModel` 新增 `ModrinthDuplicates`、`IsCheckingModrinthDuplicates`、`HasModrinthDuplicates`、`ModrinthDuplicateMessage`/`HasModrinthDuplicateMessage`/`ModrinthDuplicateMessageIsError`、`ModrinthDuplicateButtonText`（检测中… / 检测重复 mod）与 `CheckModrinthDuplicatesCommand`（面板打开、受支持加载器、未加载/搜索/安装/检查更新/检测中；`_modrinthDuplicateRequestId` 丢弃过期结果）。成功有组时消息“发现 N 组重复 mod（已扫描 X 个已启用 jar，识别 Y 个 Modrinth mod）：…”并显示警告状态；无重复时“未发现重复 mod：…”并显示成功状态；失败/异常在区内显示错误并保留重试。`HomePageView.axaml` 在更新区与安装区之间新增「检测重复 mod（同一 mod 多版本）」区（按钮、加载提示、消息、重复组列表与每文件「删除」/「确认删除」/「取消」）。
4. **清理**：`HomePageViewModel.ConfirmDeleteDuplicateModAsync` 与 mod 管理共用互斥守卫（游戏运行中、启动、修复、删除版本、安装、检查更新或检测中拒绝并提示），逐个内联确认（`RequestDeleteDuplicateModAsync` 只让一个文件进入确认态）；调用 `IGameInstanceService.DeleteModAsync` 只删所选文件；成功后从组中移除该文件并刷新摘要，剩余 <2 个时移除整组并更新 `HasModrinthDuplicates`；消息区分“仅保留 <文件名>”与“仍有 N 个版本”，写入日志与状态；随后重置更新检查状态（旧文件可能列出更新）、`ReloadModsAsync` 与刷新首页 mod 数量；失败/异常保留文件与组、清除确认态并显示错误。删除成功不清空重复消息。
5. **过期与互斥**：`ResetModrinthDuplicateState` 递增 `_modrinthDuplicateRequestId`、清空列表/消息并复位检测中；在关闭面板、启用/禁用 mod、删除 mod、安装最新版/历史版成败（有依赖保留时）、更新检查成功/失败分支调用；检测只读，可与游戏运行并存（`CanCheckModrinthDuplicates` 不检查 `IsGameRunning`）；检测中禁用搜索、更新检查、安装与其它 mod 修改；`IsCheckingModrinthDuplicates` 变化通知搜索/更新/检测命令；关闭面板或切换版本后过期结果按编号丢弃；搜索不改动重复结果。
6. **边界与测试**：只检测已启用 `.jar`，不把 `.jar.disabled`、非 jar、子目录或未识别 jar 计入冲突；不读 jar 元数据、不判断加载器/Minecraft 版本兼容性、不区分版本类型；同一 SHA1 多文件名全部列出；`/v2/version_files` 识别与更新检查的 `/v2/version_files/update` 分离（不传 loader/game_versions），每批 64 个、30 秒超时、无重试/缓存；不自动删除、不批量清理、不解决与其它项目的冲突；删除顺序与组内顺序由用户决定，不强制保留最新；检测结果不跨文件修改保留（任何 mod 修改后需重新检测）；操作成功/失败语义与 mod 管理一致。测试：Backend 新增 11 项（同项目多版本分组与排序、无重复不查标题、忽略禁用/未知/非 jar、空目录、缺版本目录、HTTP 500、坏 JSON/非对象、64 个一批且跨批次合并、同内容多文件名、标题回退），Modrinth 测试共 110 项（截至 7.18；含 7.19 后共 138 项）；Desktop 新增 12 项（检测结果与版本详情、无重复、服务失败可重试、异常、面板/加载器要求、检测中禁用搜索/更新/检测、关闭面板丢弃、内联确认删除并刷新/清理更新状态、三版本删除一个后保留组并更新摘要、删除失败保留文件、游戏运行中拒绝、启停 mod 清理过期结果；含 7.19 后 Desktop Modrinth 测试共 62 项）。真实 E2E 见第 10 节。

### 7.19 Modrinth 缺失依赖检查与补装（`Backend/ModrinthService.cs`、`Core/Models/ModDependencyCheckRequest.cs`、`Core/Models/ModMissingDependency.cs`、`Core/Models/ModDependencyCheckResult.cs`、`Core/Models/ModMissingDependencyInstallRequest.cs`、`Core/Abstractions/IModCatalogService.cs`、`Desktop/ViewModels/HomePageViewModel.cs`、`Desktop/ViewModels/MissingDependencyViewModel.cs`、`Desktop/Views/HomePageView.axaml`）

目标：在首页 Mod 管理面板内检查已安装 mod 的必需依赖是否缺失（如 Iris 依赖的 Sodium 被删除后），列出缺失项、依赖方与固定版本，并允许按“固定版本优先、不可用回退最新兼容”的规则补装，复用自动依赖安装的选择/安装语义与下载校验，不离开启动器。

1. **Core 接缝与模型**：`ModDependencyCheckRequest`（`GameDirectory`、`VersionId`、`MinecraftVersion`、`Loader`）；`ModMissingDependency`（`ProjectId`、`ProjectTitle`、`PinnedVersionId`?、`RequiredByFiles`）；`ModDependencyCheckResult`（`Succeeded`、`ErrorMessage`、`ScannedCount`、`IdentifiedCount`、`MissingDependencies`）；`ModMissingDependencyInstallRequest`（`GameDirectory`、`VersionId`、`MinecraftVersion`、`Loader`、`ProjectId`、`ProjectTitle`、`PinnedVersionId`?）；`IModCatalogService.CheckDependenciesAsync` 与 `InstallMissingDependencyAsync`。
2. **共享识别**：从重复 mod 检测中抽出 `ListEnabledJarFiles`、`HashJarFilesAsync` 与 `QueryVersionFilesAsync(hashes, operation, ct)`：每批最多 64 个 SHA1 `POST /v2/version_files`（仅 `hashes` + `algorithm: sha1`），解析 `project_id`、`id`、`version_number`、`version_type`、`date_published` 与 `dependencies`（`project_id`/`version_id`/`dependency_type`；非法项目 ID 的依赖条目跳过、非法版本 ID 视为未固定）；错误文案按 `operation` 生成（重复 mod 带尾随空格、依赖不带），重复检测与依赖检查共用同一响应解析。
3. **依赖检查**：`CheckDependenciesAsync` 校验加载器（仅 Fabric/Quilt/Forge/NeoForge）、Minecraft 版本 ID 与实例目录；扫描 `versions/<id>/mods` 顶层已启用 `.jar` 并计算 SHA1（同一 SHA1 多文件名全部保留）；识别已安装项目/版本；按 `project_id` 分组收集缺失：仅处理 `required` 依赖，忽略 `optional`/`embedded`/`incompatible`、自身依赖、无有效 `project_id` 的条目；同一 `project_id` 已有任一已安装文件即视为已满足（不校验版本是否兼容）；按缺失项目分组，附依赖方文件名（去重、排序），固定版本仅在全部声明固定版本的依赖方一致时返回（否则 null，安装取最新兼容）；项目标题复用 `TryGetProjectTitleAsync` 失败回退项目 ID；组按标题、项目 ID 排序。错误：不支持加载器/非法 MC → 失败；缺/链接/越界实例目录 → `TryResolveInstance` 文案；“扫描 mods 目录失败：…”；HTTP → “检查 Modrinth 依赖失败（HTTP n）。请稍后重试。”；超时 → “检查 Modrinth 依赖超时，请检查网络后重试。”；网络 → “检查 Modrinth 依赖失败：…”；坏 JSON/非对象 → “Modrinth 返回了无法解析的依赖数据。”；空目录/无缺失返回成功空组。
4. **补装**：`InstallMissingDependencyAsync` 校验加载器、Minecraft 版本、项目 ID、固定版本 ID（非法 → “Modrinth 依赖版本 ID 无效。”）与实例目录；构造 `ModInstallRequest`，复用 `ResolveDependencyVersionAsync`：有固定版本先 `FetchVersionByIdAsync(selected:false)`，不存在/不兼容/不属于该项目时回退 `FetchLatestCompatibleAsync`（无 pinned 直接取最新兼容）；再复用 `InstallResolvedAsync` 递归安装该依赖的必需依赖并做校验/同名防护（同名同 SHA1 跳过、不同拒绝覆盖；pinned 优先/回退、可选忽略、16 个/8 层、失败语义与安装最新版一致）；只写所选依赖及其必需依赖，不删除其它文件、不处理同一 mod 多版本冲突。
5. **界面**：`MissingDependencyViewModel`（`ProjectId`、`Title`、`PinnedVersionId`、`RequiredByLabel`（“被 … 依赖（固定版本 …）”）、`IsInstalling`、`IsInstalled`、`InstallButtonText`（安装/已安装/正在安装…）、`InstallCommand`）。`HomePageViewModel` 新增 `ModrinthMissingDependencies`、`IsCheckingModrinthDependencies`、`HasModrinthMissingDependencies`、`ModrinthDependencyMessage`/`HasModrinthDependencyMessage`/`ModrinthDependencyMessageIsError`、`ModrinthDependencyButtonText`（检测中… / 检查依赖）与 `CheckModrinthDependenciesCommand`（面板打开、受支持加载器、未加载/搜索/安装/检查更新/检测重复/检测依赖中；`_modrinthDependencyRequestId` 丢弃过期结果）。有缺失时消息“发现 N 个缺失的必需依赖（已扫描 X 个已启用 jar，识别 Y 个 Modrinth mod）：…”并显示警告状态；无缺失时“未发现缺失的必需依赖：…”并显示成功状态；失败/异常显示错误并可重试。`HomePageView.axaml` 在重复 mod 区与安装区之间新增「检查 mod 依赖（缺失的必需依赖）」区（按钮、加载提示、消息、缺失项列表与「安装」按钮）。
6. **安装结果与清理**：Home 的 `InstallMissingDependencyAsync` 与 mod 安装共用互斥守卫（游戏运行中、启动、修复、删除版本、安装、检查更新/重复检测/依赖检测中拒绝并提示）；调用服务 `InstallMissingDependencyAsync`；成功后该项标记「已安装」，消息“已安装缺失依赖 X 版本（文件，大小）。…”，状态“已安装缺失依赖：X 版本。”，日志“已从 Modrinth 安装缺失依赖：X 版本（文件，N 字节）。”，重置更新与重复状态（不清空依赖结果），刷新 mod 列表与首页 mod 数量；失败显示“安装缺失依赖 X 失败：…”并保留条目可重试，若部分必需依赖已安装则追加“已安装的必需依赖：…”并刷新列表/数量、清理过期更新/重复状态；异常记录并显示。`ResetModrinthDependencyState` 递增 `_modrinthDependencyRequestId`、清空列表/消息并复位检测中，在关闭面板、启用/禁用 mod、删除 mod、安装最新版/历史版、更新检查成功/失败、删除重复 mod 文件时调用；检测只读，可与游戏运行并存；检测中禁用搜索、更新检查、重复检测与安装。
7. **边界与测试**：只检测已启用顶层 `.jar`（忽略 `.jar.disabled`、非 jar、子目录、未识别 jar）；不读 jar 元数据、不判断依赖版本兼容性，只按项目是否存在判定；同一项目任一版本视为已满足；pinned 仅在所有依赖方一致时采用；不自动补装、不批量补装；补装只写所选依赖与必需依赖、不删除其它文件、不处理冲突；固定版本不存在/不兼容/不属于该项目回退最新兼容。测试：Backend 新增 28 项（依赖检查 15 方法/16 用例：缺失分组与 pinned、已安装满足、忽略 optional/embedded/incompatible/非法依赖、多依赖方一致 pinned 与排序、pinned 冲突、自依赖、disabled/未知/非 jar、空目录、缺版本目录、HTTP 500、坏 JSON/非对象、64 个一批、标题回退、不支持加载器、非法 MC；补装 11 方法/12 用例：固定版本+必需依赖顺序、无 pinned 取最新、pinned 不存在/不兼容/不属于该项目回退、依赖解析失败、同内容跳过、下载失败、非法 ID 两种、加载器拒绝、HTTP 失败），Modrinth 测试共 138 项；Desktop 新增 14 项（缺失列表与固定版本/依赖方显示、无 pinned 多依赖方、无缺失、失败可重试、异常、面板/加载器要求、检测中禁用搜索/更新/重复检测/依赖检测、关闭面板丢弃、补装 pinned 并刷新/清理过期状态、含必需依赖、失败重试、根失败但依赖已装刷新、运行中拒绝、启停 mod 清理过期结果），Desktop Modrinth 测试共 62 项。真实 E2E 见第 10 节。

### 7.20 实例备份与恢复（zip）（`Backend/InstanceBackupService.cs`、`Core/Abstractions/IInstanceBackupService.cs`、`Core/Models/InstanceBackupRequest.cs`、`Core/Models/InstanceBackupResult.cs`、`Core/Models/InstanceBackupInfo.cs`、`Core/Models/InstanceRestoreRequest.cs`、`Core/Models/InstanceRestoreResult.cs`、`Desktop/ViewModels/VersionsPageViewModel.cs`、`Desktop/ViewModels/BackupEntryViewModel.cs`、`Desktop/Views/VersionsPageView.axaml`）

目标：在「游戏版本」页把某个实例目录备份为 zip，并能从备份恢复为一个新的版本目录（不覆盖已有版本），补齐实例数据安全与复制能力；不触碰 libraries/assets、其它版本或 launcher_profiles.json。

1. **Core 接缝与模型**：`IInstanceBackupService`：`BackupAsync(InstanceBackupRequest { GameDirectory, VersionId })`、`RestoreAsync(InstanceRestoreRequest { GameDirectory, BackupFilePath, TargetVersionId? })`、`ListBackupsAsync(GameDirectory)`；结果 `InstanceBackupResult`（`Succeeded`、`ErrorMessage`、`BackupFilePath`、`FileCount`、`SourceBytes`、`ArchiveBytes`）、`InstanceRestoreResult`（`Succeeded`、`ErrorMessage`、`VersionId`、`FileCount`、`TotalBytes`）、`InstanceBackupInfo`（`FilePath`、`FileName`、`SizeBytes`、`CreatedAt`）。
2. **备份**：`InstanceBackupService.BackupAsync` 校验游戏目录/版本 ID 与 `versions/<id>` 存在、拒绝链接版本目录；手动遍历实例目录（不跟随链接；遇到链接目录/文件直接失败），把每个普通文件相对路径用 `ModrinthModpackImportService.TryNormalizeRelativePath` 校验（拒绝非法/保留名/过长路径），限制 20000 个文件、单文件 2 GB、总计 8 GB；`<游戏目录>/backups` 不存在时创建（若为文件或链接拒绝）；文件名 `<版本名>-<yyyyMMdd-HHmmss>[-N].zip`（同名顺延 `-2`、`-3`…，最多 100 次）；按相对路径排序写入 zip（条目 `<版本名>/<相对路径>`，`CompressionLevel.Optimal`，尽量保留文件修改时间），先写 `<最终名>.part` 再 `File.Move`（不覆盖）；失败/取消清理 `.part`；返回 zip 路径、文件数、源字节数、压缩包字节数；日志记录结果。
3. **列出备份**：`ListBackupsAsync` 只列 `<游戏目录>/backups` 顶层 `*.zip`（忽略其它文件/目录；backups 为链接时返回空），逐项读取 `FilePath`/`FileName`/`SizeBytes`/`CreatedAt`（文件最后写入时间，本地时区偏移），按时间从新到旧、文件名排序；读取失败跳过该文件；目录不存在/无效游戏目录返回空。
4. **恢复校验**：`RestoreAsync` 校验游戏目录为绝对路径；备份路径必须为绝对路径、`.zip`、存在且 ≤4 GB；`ZipFile.OpenRead` 失败（`InvalidDataException`）→ “备份文件不是有效的 zip 压缩包，或压缩包已损坏。”；遍历全部条目（不先解压）：拒绝符号链接（ExternalAttributes 高位文件类型 `0xA000`）、含 `\` 或以 `/` 开头/空名的路径；要求每条目位于单一版本根目录下（根名须通过 `IsSafeVersionId` 与 `TryNormalizeRelativePath`）；目录条目跳过；其余相对路径用 `TryNormalizeRelativePath`（拒绝 `..`、空段、非法/保留名等）并去重（Windows 大小写不敏感）；限制 20000 文件、单文件 2 GB、解压总计 8 GB；必须恰有一个 `<根>/<根>.json`（≤8 MB）；读取并用 `JsonNode` 解析为 JSON 对象（坏 JSON/非对象失败）；结束后计算目标版本名（请求值 trim 后非空则用之，否则 `<根>-restored`），要求通过 `IsSafeVersionId` 与 `TryNormalizeRelativePath`（拒绝 `..`、含分隔符、Windows 保留名、结尾点等）；目标目录 `versions/<目标名>` 必须不存在（目录或文件）否则 “恢复目标版本“X”已存在，请填写新的版本名或先删除该版本。”；只新建目标目录，不触碰其它版本/`launcher_profiles.json`。
5. **解压**：改写版本 JSON 的 `id` 为目标版本名（保留其它字段，缩进输出），版本 JSON 文件名同时改为 `<目标版本名>.json`（启动核心按目录同名 JSON 识别版本；不保留旧文件名）；其余条目按相对路径写入目标目录（`SafePath.ResolveUnder` 防越界）；版本 JSON 用 UTF-8 无 BOM 写入；解压失败/取消尽力删除已创建的目标目录；成功后记录日志并返回目标版本名、文件数、总字节数；不校验 JSON 内部 libraries/assets 完整性（交给启动前预检）。
6. **界面**：`VersionsPageViewModel` 注入 `IInstanceBackupService`；新增 `Backups`、`SelectedBackupVersion`（默认第一个非损坏版本）、`RestoreTargetName`、`IsBackingUp`/`IsRestoring`、`HasBackups`、`BackupMessage`/`HasBackupMessage`/`BackupMessageIsError`、`BackupButtonText`（正在备份… / 备份所选版本）、`BackupSelectedVersionCommand`（`!IsLoading && !IsBackingUp && !IsRestoring && HasVersions && 选中非损坏版本`）；打开/刷新页面时 `LoadAsync` 重新扫描版本、默认选中第一个可启动版本并 `LoadBackupsAsync`；`BackupSelectedVersionAsync` 调 `BackupAsync`，成功消息“已备份版本 X 到 backups\<文件名>（N 个文件，源大小 …，压缩包 …）。”并刷新备份列表，失败/异常显示错误并保留重试；`RestoreBackupAsync(BackupEntryViewModel)` 先做游戏目录与互斥守卫，`RestoreTargetName` trim 后为空传 `null`，成功后消息“已从备份 <文件名> 恢复为版本 X（N 个文件，…），已刷新版本列表。”并重新加载版本、选中恢复出的版本、刷新备份列表；失败/异常显示错误并保持列表；`BackupEntryViewModel` 显示文件名与“大小 · 本地时间 · 文件名”，提供「恢复」/「正在恢复…」命令；备份中禁止再备份、恢复被忽略；恢复中禁用备份与全部恢复按钮；`VersionsPageView.axaml` 在版本卡片下方新增「备份与恢复」卡片（说明、版本选择 + 备份按钮、恢复目标版本名输入框、消息、空提示、备份列表与逐项恢复）。
7. **边界与测试**：备份仅 `versions/<id>` 普通文件（不含 libraries/assets、其它版本、共享根 mods），不跟随链接；备份失败保留原文件并清理 `.part`；恢复只建新目录、不覆盖、不改其它版本/profile/共享目录；不校验 JSON 内部完整性；不支持取消/进度/暂停、增量/加密/压缩级别/云同步、自动清理旧备份；备份列表仅本地 `backups/` 顶层 zip；恢复可接受任意绝对路径 `.zip`（仍完整校验内容）；真实 E2E 仅 Windows 上 Fabric 1.21.8 + Iris 1.9.6 + Sodium 0.7.2 + 配置标记文件。测试：Backend 新增 23 项（备份 zip 条目/内容/源与归档大小、同名顺延、缺版本/非法目录与非安全 ID、backups 为文件拒绝、列表排序与过滤；恢复全部文件含嵌套/中文、JSON 改名并改写 id、显式目标、目标已存在保留原文件、无效路径/目录/扩展名、坏 zip、路径穿越/非法条目（5 种）/多根/缺 JSON/重复路径/符号链接、非法目标名（4 种）），Backend 测试合计 426 项；Desktop 新增 13 项（备份列表加载与默认选择、无备份、备份创建与刷新/消息、无可用或损坏版本禁用、失败与异常、备份中禁用并忽略恢复、恢复留空目标传 null 并刷新/选中恢复版本、显式目标去空白、恢复中禁用备份与恢复、失败重试、异常、备份列表读取失败仍显示版本），Desktop 测试合计 228 项。真实 E2E 见第 10 节。

## 8. 线程模型

| 场景 | 线程 | 说明 |
| --- | --- | --- |
| 启动入口 / 日志初始化 | UI 线程（Avalonia 启动前） | `Program.Main` 建立日志；失败时显示对话框并返回 1 |
| 页面首次加载 / 刷新 | UI 线程发起，I/O 由 `Task.Run` 或异步 API 完成 | Java 探测与版本扫描并行；恢复后回到 UI 上下文更新属性 |
| 版本扫描 | 线程池 | ProjBobcat 同步遍历、解析与档案写入；入口只做轻量的路径规范化与存在性检查 |
| Java 发现 / 探测 | 线程池（`DiscoverAsync`/`ProbeAsync` 内部用 `Task.Run` 包裹；每个 JVM 一个进程，串行） | 8 秒超时，取消令牌可中止；调用方线程不执行候选枚举、`File.Exists` 或进程启动 |
| 启动准备（locator、版本解析、档案写入） | 线程池 | `LaunchAsync` 中 `Task.Run` 创建 locator 并调用 `GetGame`；避免在 UI 线程同步读写 `launcher_profiles.json` 与版本 JSON |
| 启动调用 | 线程池 | `Task.Run(() => core.LaunchTaskAsync(...))` |
| ProjBobcat 日志/退出事件 | 线程池 / 进程输出线程 | 转换为 `IProgress<LaunchLogEntry>`；UI 的 `Progress<T>` 会 post 回 UI 线程 |
| 设置保存 | 异步 + 信号量 | 临时文件 + 原子移动，不阻塞 UI |
| 启动选项校验与映射 | UI 线程（保存与构造请求）及启动准备线程（映射） | 纯计算，不访问网络或磁盘；日志只记录选项摘要，不打印额外参数内容 |
| 按版本启动设置 | UI 线程发起，JSON 读写异步；服务内 `SemaphoreSlim` 串行化 | 读 `<config>/version-launch-options.json`；保存/删除写临时文件后原子替换；启动前丢弃未保存修改，请求使用已加载的覆盖或全局值 |
| Java 运行时下载 | UI 线程发起，HTTP 与文件 I/O 异步；8 路并发 | 写入暂存目录并逐文件校验 SHA1；进度经 `Progress<T>` 回 UI；进度回调与终止状态在同一互斥锁内写入，迟到的回调不会覆盖失败/完成百分比；完成后探测可执行文件；不阻塞 UI |
| 首页缺少 Java 时一键下载 | UI 线程发起，HTTP 与文件 I/O 异步；复用 8 路并发下载 | 与设置页共用 `MojangJavaRuntimeInstallService` 与同一套锁/会话号进度互斥；完成后重新 `DiscoverAsync` 并按版本要求自动选用（不写设置）；`IsDownloadingJava`、`IsLoading`、`IsLaunching` 期间按钮禁用；切换版本/刷新只清提示、不取消下载；无取消按钮，进度由服务 `Progress<JavaInstallProgress>` 报告 |
| Mod 列出 / 启用禁用 / 删除 | UI 线程发起，文件操作在线程池 | 只操作 `versions/<id>/mods` 顶层；重命名/删除快速完成；错误以中文返回；切换版本/刷新时关闭面板并丢弃过期结果 |
| 版本安装 / 补全资源 | UI 线程发起，HTTP 与文件 I/O 异步 | 8 路并发下载；进度经 `Progress<T>` 回 UI；预检/补全期间禁用冲突操作 |
| 启动前自动补全 | UI 线程发起，预检与补全异步 | 启动流程内先重新预检；可补全时复用补全管线（8 路并发、逐文件 SHA1、进度经 `Progress<T>` 在互斥锁内回写）；再次预检通过后才调用后端启动 |
| Forge / NeoForge 安装器进程 | 后台进程 + 线程池 | stdout/stderr 逐行回调，仅关键行转为进度；整体 600 秒超时；取消/超时结束进程树；失败保留输出尾部（Forge 40 行、NeoForge 30 行） |
| NeoForge 依赖预取 | UI 线程发起，HTTP 与文件 I/O 异步；8 路并发 | 读取安装器 zip 内嵌清单；只下载缺失或校验失败者；SHA1/大小校验 + `.part` 原子移动；进度消息经 `Progress<T>` 回 UI |
| Modrinth 搜索 / 安装 | UI 线程发起，HTTP 与文件 I/O 异步；依赖解析逐项串行 | 搜索/版本列表/项目标题/pinned 版本各 30 秒超时、文件下载 180 秒；依赖解析在安装任何新文件前完成（上限 16 个/8 层）；依赖按“传递依赖在前、直接依赖在后”先安装，根 mod 最后；下载写同目录 `.part`，校验大小与 SHA1 后原子移动；无进度百分比，只有“正在安装…”与状态消息；关闭面板/切换版本/刷新后过期搜索按编号丢弃；安装期间对 mod 的启用/禁用、删除与再次安装被拒绝 |
| Modrinth 更新检查 / 更新 | UI 线程发起，HTTP 与文件 I/O 异步 | 更新查询/版本列表/项目标题各 30 秒超时、下载 180 秒；每批最多 64 个 SHA1；检查/更新与搜索、安装、启停/删除互斥；关闭面板/切换版本后过期结果按编号丢弃；更新前重查当前文件 SHA1 与最新兼容版本，临时 `.part` 校验后原子移动；无进度百分比，只有“检查中… / 正在更新…”与状态消息 |
| Modrinth 整合包导入 | UI 线程发起，Minecraft/加载器安装与文件下载异步；下载串行 | 复用安装/加载器进度映射（MC 0–45%、加载器 45–60%、文件 60–92%、overrides 92–100%）；每个文件写同目录 `.part` 后原子移动，单请求 180 秒超时、URL 顺序回退；`ZipArchive` 限制条目/大小；失败保留已完成文件，重试跳过已校验文件；导入与其它安装互斥；进度回调用锁/会话号过滤迟到值 |
| Modrinth 历史版本 | UI 线程发起，HTTP 异步；版本列表逐项解析 | 版本列表 30 秒超时；一次只展开一个项目；切换版本/重新搜索/关闭面板/收起按编号丢弃过期结果；安装与最新版安装、更新检查互斥（游戏运行中、启动、修复、删除版本时拒绝）；安装复用依赖解析与 30/180 秒超时；失败保留旧文件并可重试 |
| Modrinth 重复 mod 检测 / 清理 | UI 线程发起，HTTP 与文件 I/O 异步；哈希分批串行 | 识别请求每批 64 个 SHA1、30 秒超时，标题查询 30 秒、失败回退项目 ID；检测只读可与游戏运行并存；删除需内联确认，游戏运行中/启动/修复/删除版本/安装/检查更新/检测中拒绝；切换版本/关闭面板按编号丢弃过期结果；删除后刷新 mod 列表/数量并清理过期更新状态 |
| Modrinth 缺失依赖检查 / 补装 | UI 线程发起，HTTP 与文件 I/O 异步；哈希分批串行，补装串行 | 识别请求每批 64 个 SHA1、30 秒超时，标题查询与固定版本/版本列表各 30 秒、下载 180 秒；检测只读可与游戏运行并存；补装与安装/更新/重复检测/依赖检测互斥（游戏运行中、启动、修复、删除版本时拒绝）；切换版本/关闭面板按编号丢弃过期检测结果，修改 mod 后清理结果；补装成功刷新 mod 列表/数量并清理过期更新/重复状态 |
| 实例备份 / 恢复 | UI 线程发起，zip 读写与文件 I/O 异步；备份/恢复串行 | 备份先写 `.part` 再移动、不覆盖；恢复先完整校验归档再解压，目标已存在拒绝、失败清理目标目录；备份与恢复互斥（一次一个），备份中忽略恢复、恢复中禁用备份与恢复；不提供取消/进度；列表读取失败在卡片内显示错误、不阻断版本列表 |
| 外置登录 / authlib-injector 准备 | UI 线程发起，认证请求、元数据与 Agent 下载均异步 | `YggdrasilAuthenticator` 认证 30 秒超时；元数据 30 秒；Agent 单流下载 120 秒、上限 10 MB，SHA256 校验后原子移动；`LoginAsync` 由 `SemaphoreSlim` 串行化；无进度百分比，按钮显示“登录中…”；密码/令牌仅内存；登录期间禁用保存/还原/下载 Java |
| 退出清理 | UI 线程触发 Host 停止；会话释放可在线程池 | 见第 3、7 节 |

ViewModels 不在后台线程直接操作 Avalonia 控件。除 `Progress<T>` 外，页面中不使用定时器或后台循环；所有 UI 属性变更都发生在从 UI 上下文发起的 `await` 之后。

## 9. 界面层

- **应用壳**：`MainWindow.axaml` 左侧深咖色侧边栏（品牌、`ListBox` 导航、核心信息卡、版本信息），右侧为 `ContentControl` + `DataTemplate` 选页；四个页面（首页、游戏版本、安装版本、设置）的 ViewModel 与 View 通过 `App.axaml` 的隐式 `DataTemplate` 绑定。
- **游戏版本页**：展示已安装版本卡片（名称、Minecraft 版本、加载器标签、Java 要求、ID、损坏原因）与当前游戏目录；「安装新版本」「重新扫描」；下方「备份与恢复」卡片：说明、版本下拉框（默认第一个可启动版本）+「备份所选版本」（正在备份… / 备份所选版本）、恢复目标版本名输入框（留空为 `<原名>-restored`）、消息（含错误样式）、无备份提示、备份列表（文件名、“大小 · 本地时间 · 文件名”、恢复 / 正在恢复…）；备份成功刷新列表并显示“已备份版本 … 到 backups\…”；恢复成功刷新版本列表并选中恢复出的版本；备份中禁用备份、恢复被忽略，恢复中禁用备份与恢复；备份列表读取失败在卡片内显示错误、不阻断版本列表（见 7.20）。
- **安装版本页**：搜索 + “显示快照与旧版本”筛选远程版本；`ListBox` 虚拟化显示（默认只显示正式版）；选中版本后安装，显示进度条、状态与“已安装”标记；游戏目录与下载源取自设置。同一页的「安装 Fabric 加载器」区域列出已安装的原版版本（仅 Vanilla、非损坏）与 Fabric 版本（默认最新稳定版）；原版安装成功后会刷新并选中新版本，便于紧接着安装 Fabric。同页的「安装 Quilt 加载器」区域列出已安装的原版与 Quilt 版本（服务已按稳定版优先排序，默认选择最新稳定版）；原版安装成功后同样会刷新并选中新版本。同页的「安装 Forge 加载器」区域同样列出已安装的原版与 Forge 版本（默认最新），显示将创建的版本名与“由 Forge 官方安装器创建”；缺少原版时提示先安装原版；安装期间显示安装器关键输出行。同页的「安装 NeoForge 加载器」区域列出已安装的原版与 NeoForge 版本（默认最新稳定版，显示“共 N 个 NeoForge 版本（默认选择最新稳定版）”），目标版本名显示为“将创建版本：neoforge-<版本>（由 NeoForge 官方安装器创建）”；缺少原版时提示；安装期间显示 ForgeCDN 依赖预取与安装器关键输出行。进度与结果在底部统一显示；安装期间禁用按钮，避免并发安装。页面底部另有「导入 Modrinth 整合包（.mrpack）」卡片：路径输入、可选实例名、目标提示、导入按钮与限制说明；导入期间按钮变“正在导入…”并禁用其它安装；成功后底部显示摘要与「回到首页启动」，失败显示错误并保留重试。
- **首页预检**：选中版本后异步调用 `CheckPreflightAsync`；通过/警告/错误分别展示，缺失可修复文件时显示「补全资源」；修复进度使用同一 `InstallProgress`。预检结果不阻塞版本切换；过期结果用请求编号丢弃。开启启动前自动补全且错误可补全时，预检卡片额外显示“已开启启动前自动补全：点击「启动游戏」会先补全缺失文件，再继续启动。”，启动按钮保持可用，状态栏提示会先补全再启动。
- **首页实例操作**：快捷启动卡显示启用 mod 数量与当前启动选项摘要（“跟随全局/按版本覆盖”及生效内容），并以 2×2 排列「打开实例目录」「管理 mod」「启动设置」「删除版本」；删除使用内联二次确认，失败原因显示在状态与日志中。首屏还显示账号模式标签（离线模式 / 外置登录）与玩家名或“外置账号 · 未登录/未就绪”，外置账号未就绪时在快速启动卡片提示原因并禁用启动。
- **首页 Java 一键下载**：Java 卡片显示当前选用或“未检测到 Java”；自动模式且当前版本没有合适 Java 时，运行环境卡片下方显示下载面板（标题、所需 Java 与约 100 MB 说明、进度条、状态消息与「下载 Java N」按钮）；下载中按钮显示“正在下载…”并禁用；成功后标题/消息变为“Java 运行时已就绪”，卡片更新为下载的运行时并自动选用，按钮隐藏；失败/异常显示错误并允许重试；手动指定 Java 路径时不显示；切换版本或刷新首页清空提示。
- **首页 Mod 管理**：「管理 mod」在首页展开面板：摘要（总数/启用/禁用）、每行展示名/状态/大小/文件名、启用/禁用、行内删除二次确认（删除 → 确认删除 / 取消）、「打开 mods 目录」；空目录、加载中、错误分别提示；切换版本/刷新时收起。面板底部另有「从 Modrinth 安装 mod」区：显示当前筛选条件（加载器 · Minecraft 版本 · 目标 mods），提供搜索框、搜索/安装按钮与结果列表（标题/简介/作者/下载数），并显示搜索中、无结果、错误、安装成功/跳过/失败消息；不支持的加载器只显示提示。安装成功时列出必需依赖（已存在的标“已存在”），根失败但已安装依赖时追加提示并刷新 mod 列表/数量；失败原因同时显示在面板与状态/日志中。搜索结果每项提供「历史版本」按钮（可收起；读取中…），展开后列出兼容版本（版本号、类型/大小/日期/文件名）与「安装」「已安装」「正在安装…」按钮；一次只展开一个项目，加载失败/空列表在结果内提示，切换版本/重新搜索/关闭面板收起并丢弃过期结果（见 7.17）。面板中还有「检查 Modrinth 更新」区（仅受支持加载器可见）：说明只扫描已启用 `.jar`、忽略 `.jar.disabled`、校验后替换/移除旧文件且不自动安装新版本依赖；「检查更新」按钮（检查中… / 检查更新）、检查消息（含已检查/识别数量与错误样式）、更新条目（标题、当前文件 → 最新版本/文件、更新按钮：正在更新… / 已更新 / 更新）。检查/更新期间相关按钮禁用；更新成功刷新 mod 列表与数量，失败保留条目可重试；切换版本/关闭面板清空更新状态。面板中还有「检测重复 mod（同一 mod 多版本）」区（仅受支持加载器可见）：说明按已启用 `.jar` 的 SHA1 识别同一项目的多个版本、忽略 `.jar.disabled` 与未识别 jar；「检测重复 mod」按钮（检测中… / 检测重复 mod）、消息（含已扫描/识别数量与错误样式）、重复组（标题、同时启用 N 个版本、文件列表：版本号与类型/日期/文件名、删除 → 确认删除 / 取消，一次只确认一个）；检测失败可重试；删除成功刷新 mod 列表与数量并清理过期更新状态，失败保留文件；切换版本/关闭面板或修改 mod 后清理过期结果（见 7.18）。面板中还有「检查 mod 依赖（缺失的必需依赖）」区（仅受支持加载器可见）：说明按已启用 `.jar` 的 SHA1 识别版本与 required 依赖、同一项目任一版本视为已满足、忽略 `.jar.disabled`/未识别 jar、不检查版本兼容；「检查依赖」按钮（检测中… / 检查依赖）、消息（含已扫描/识别数量与错误样式）、缺失项列表（标题、被 … 依赖（固定版本 …）、安装 → 已安装 / 正在安装…）；检测失败可重试；补装成功标记该项「已安装」、刷新 mod 列表与数量并清理过期更新与重复状态，失败保留条目；切换版本/关闭面板或修改 mod 后清理过期结果（见 7.19）。
- **首页按版本启动设置**：「启动设置」展开「按版本启动设置」卡片（同时收起 mod 面板与删除确认），显示当前版本、全局启动选项摘要与最小/最大内存、窗口宽高、全屏启动复选框、GC、额外 JVM 参数字段；「保存此版本设置」校验后写入覆盖并更新摘要、状态与日志，「恢复全局」删除覆盖并回填全局值；切换版本、关闭面板或启动时丢弃未保存修改；与 mod 面板、删除确认互斥。
- **设置页**：顶部「账号」区提供账号类型（离线 / 外置 Yggdrasil）、Yggdrasil API 根地址、邮箱/用户名、不保存的密码输入框（`PasswordChar`）、「登录并准备」「退出登录」、登录状态与帮助说明；外置模式下保存前校验服务器/邮箱，离线模式忽略这些字段。随后是游戏目录、Java、玩家名、版本隔离、下载源、内存、「启动选项」（窗口宽度/高度、全屏、GC、额外 JVM 参数）与「启动前检查」（「启动前自动补全缺失或损坏的资源」复选框）分区展示；保存前统一校验，错误以中文列在保存按钮下方；「还原修改」重新读取上次保存值。GC、账号类型与启动选项下拉框的选项 `ToString()` 返回中文标签以便无障碍读取；账号输入框与按钮额外设置 `AutomationProperties.Name`。Java 区域另有「没有合适的 Java？下载 Minecraft 官方运行时」：主版本下拉（Java 21 推荐 / 17 / 8 / 25）、进度条与状态；下载完成后自动探测并填入 Java 路径，需点击「保存设置」生效；下载状态与保存状态分别显示。
- **MVVM**：CommunityToolkit.Mvvm 的 partial 属性与 `[RelayCommand]`；页面 VM 通过构造函数注入接口。项目启用 Avalonia 12 的编译绑定，每个 View / DataTemplate 都声明 `x:DataType`。
- **图标**：界面内联图标是 `Styles/Icons.axaml` 的 `StreamGeometry`；侧边栏图标以 SVG 路径字符串放在 VM 中，由视图层 `GeometryConverter` 解析，使 VM 单元测试不依赖 Avalonia 平台初始化。
- **主题**：`Styles/Palette.axaml` 定义暖纸色 + 深咖 + 狐狸橙的色板，并覆盖 Fluent 2 的 `SystemAccentColor`；按钮与侧边栏导航使用自定义 `ControlTheme`（不依赖 Fluent 2 内部模板），普通输入控件复用 Fluent 2 并调整密度与圆角。
- **字体**：`Inter` 优先，中文回退 `Microsoft YaHei UI / PingFang SC / Noto Sans CJK SC / WenQuanYi Micro Hei`；终端与 ID 使用等宽字体回退链。**注意**：若系统没有任何可用的 CJK 字体，中文会显示为缺字；Linux 发行版需自行安装 CJK 字体（CI 不校验视觉渲染）。
- **对比度**：正文次要色 `#6E6055`、弱化文字 `#7A6A5C` 对纸色/白色背景达到或超过 WCAG AA 4.5:1；侧边栏弱化文字为 `#A09182`；警告色 `#9C5E0C` 在浅色面板上达到 AA。仅用于禁用/装饰或大号标题的浅色不在正文对比度要求内。
- **无障碍**：`NavigationItemViewModel.ToString()` 返回页面标签，使侧边栏 `ListBoxItem` 的 UI Automation 名称可读；首页仅图标的刷新按钮提供 `AutomationProperties.Name="重新检测本地环境"`；账号模式、服务器、邮箱、密码输入框与登录/退出按钮也提供可读名称；其他按钮均有可见文字，按钮保留键盘焦点样式。尚未实现表单标签的 `Label.Target` 关联、状态实时播报（live region）与日志文本可选中复制。
- **响应式**：页面内容使用 `ScrollViewer`；环境卡片三等分；版本卡片使用 `WrapPanel` 自动换列。默认窗口 1220×800，最小 1000×620（DIP）；在 1366×768@150% 等极小工作区下仍建议最大化，尚未实现基于断点的重排。

## 10. 测试与 CI

| 测试项目 | 覆盖重点 | 数量 |
| --- | --- | --- |
| `FoxesLauncher.Core.Tests` | 设置读写/损坏回退/校验/规范化（含全屏/启动前自动补全/外置账号字段往返）、旧布尔字段迁移、版本隔离策略、启动/安装/Fabric/Quilt/Forge/NeoForge 加载器请求校验、外置账号地址/邮箱/密码规则与设置校验（HTTPS/回环 HTTP、API 根地址、无密码落盘、离线忽略外置字段）、启动请求外置账号校验、按版本启动选项校验/规范化/`FromSettings` 与 JSON 持久化（往返、多版本、覆盖写、非法输入不写文件、非法版本 ID、删除、空文件、损坏恢复、无效条目忽略、大小写无关、全屏字段）、窗口分辨率/GC/额外 JVM 参数校验与解析、Java 下载主版本规则与安装结果、Java 选择策略、版本自然排序、凭据脱敏 | 268 |
| `FoxesLauncher.Platform.Tests` | 便携与默认路径布局、Java 输出解析、版本号/架构映射、探测健壮性、启动器托管 Java 运行时扫描（含 macOS 布局与 `.staging-*` 忽略） | 36 |
| `FoxesLauncher.Backend.Tests` | 加载器/损坏原因映射（含自包含实例的 `mainClass`/`libraries` 识别）、真实 ProjBobcat 版本扫描与数字排序、启动前自检与可修复标记、原版安装/资源补全（版本清单、客户端/运行库/索引/资源下载、SHA1 校验、可重入、镜像优先与回退、429 回退、路径防护）、Fabric 安装（Meta 列表与 profile 保真、版本目录保护、幂等、镜像库、集成预检）、Quilt 安装（Meta v3 无序列表的稳定版排序与推断、profile 保真与只改写 id、目录保护、幂等、镜像库、集成预检）、Forge 安装（元数据排序与镜像回退、Java 选择、launcher_profiles 创建/损坏、安装器 SHA1、假安装器成功/失败/缺 JSON、镜像、幂等、目录保护、集成预检）、NeoForge 安装（ForgeCDN 元数据过滤/稳定版优先/旧版前缀、安装器 zip 内嵌依赖预取与 SHA1/大小校验、已有效跳过、安装器 SHA1/404、假安装器失败/缺 JSON、目录保护、幂等、缺父原版、损坏档案、缺 Java、非 NeoForge 请求）、Minecraft 官方 Java 运行时下载（组件映射、清单哈希、逐文件 SHA1/大小、路径越界防护、404、清理与探测、旧目录替换）、启动选项映射（内存、GC 模式、窗口分辨率、额外 JVM 参数、全屏（Resolution 置空与 AdvanceArguments）、未定义枚举）、实例统计与安全删除（顶层 jar、仅删目标版本、链接拒绝、非法 ID）、mod 列表/启用禁用/删除（展示名与排序、`.jar.disabled`、内容保留、目标冲突、纯文件名与路径越界、目录缺失）、Modrinth 搜索与安装（搜索 facets/解析/截断、加载器映射、版本与 loader/game_versions 筛选、release 优先、主文件、下载 SHA1/大小校验、同名一致跳过与不同拒绝覆盖、文件名/项目 ID/版本目录/链接与越界防护、HTTP 404/500/坏 JSON、临时文件清理、必需依赖递归与传递顺序/pinned 优先与回退/忽略 optional 等/循环去重/依赖冲突与已存在/依赖或根失败/标题回退/数量与层级上限/非法依赖 ID）、Modrinth 更新检查与安全更新（SHA1 批量查询/过滤已最新/忽略 .jar.disabled 与未知哈希/64 个一批/HTTP 失败/空目录/不支持加载器、异名替换并移除旧文件/同名覆盖/新文件已存在仅删旧文件/同名冲突/当前文件变化/最新版本变化/已是最新/当前文件缺失/非法当前文件名/非法校验信息/下载 SHA1 不符与失败/版本列表失败/不装新版本依赖）、Modrinth 历史版本（版本列表元数据/顺序/上限/空列表/404/HTTP 500/坏 JSON/不支持加载器/非法参数；指定版本安装不改装最新版、pinned 依赖、不兼容/不属于该项目/不存在/非法版本 ID、同名同 SHA1 跳过与不同拒绝、依赖失败保留已装依赖、HTTP 500/坏 JSON/加载器拒绝）、Modrinth 整合包导入（.mrpack 解析与 formatVersion/game/依赖/加载器映射、MC/加载器安装衔接、文件 SHA1/SHA512/大小校验、env.client 忽略、overrides/client-overrides 顺序与覆盖、路径穿越/Windows 保留名/重复路径/受保护路径/上限、失败续传与部分计数、进度单调、请求校验）、Modrinth 重复 mod（已启用 jar 的 SHA1 识别与按项目分组、同内容多文件名、忽略 disabled/未知/非 jar、64 个一批与跨批次合并、标题回退、空目录/缺版本目录/HTTP 500/坏 JSON）、Modrinth 缺失依赖（已启用 jar 的 SHA1 识别与 required 依赖分组、pinned 一致/冲突/未指定、可选/嵌入/不兼容/自依赖/非法依赖忽略、disabled/未知/非 jar 忽略、64 个一批、标题回退、空目录/缺版本目录/HTTP 500/坏 JSON；补装固定版本优先与依赖安装顺序、无 pinned 取最新兼容、pinned 不存在/不兼容/不属于该项目回退、同内容跳过、依赖解析失败/下载失败、非法 ID/加载器拒绝）、实例备份与恢复（备份 zip 条目/内容/源与归档大小、同名顺延、缺版本/非法目录/非安全 ID、backups 为文件拒绝、列表排序与过滤；恢复嵌套/中文文件名、版本 JSON 改名并改写 id、显式目标、目标已存在保留原文件、无效路径/目录/扩展名、坏 zip、路径穿越/非法条目/多根/缺 JSON/重复路径/符号链接、非法目标名）、外置登录（Yggdrasil 认证成功/错误映射/无选中档案、authlib-injector 官方与 BMCLAPI 元数据、镜像回退、下载 SHA256/大小、缓存复用与损坏替换、无效元数据、会话匹配与退出、文件无密码/令牌、Agent 参数引号与路径防护、未登录启动快速失败、错误前缀）、显式 Java 探测、进程启动失败路径、启动/错误/退出日志脱敏 | 426 |
| `FoxesLauncher.Desktop.Tests` | 首页环境加载/状态机/启动日志/错误重试/快速退出竞态、首页启动目录与 mod 数量显示、首页预检/补全、打开实例目录、删除二次确认/取消/失败/运行中禁用、安装页（原版列表/筛选/安装进度/错误 + Fabric/Quilt/Forge/NeoForge 版本选择、安装、错误与列表失败）、设置（隔离三态/下载源/启动选项（含全屏）保存还原与非法输入拒绝、启动前自动补全开关保存/还原、Java 官方运行时下载成功/失败/填入路径/发现刷新）、首页启动选项传入请求、首页按版本启动设置（摘要/面板预填与关闭/保存/非法值不保存/服务异常/恢复全局/切换版本/删除清理/加载失败/未保存修改丢弃/面板互斥/启动请求生效/全屏覆盖与全局全屏预填/覆盖关闭全屏优先于全局）、首页 Mod 管理（打开/关闭/列表、启用/禁用、行内删除确认与取消、运行中拒绝、打开 mods 目录、切换版本收起）、首页 Modrinth 搜索与安装（不支持加载器提示、筛选参数、空查询、无结果、服务异常、安装并刷新 mod 列表与数量、失败可重试、已安装跳过、游戏运行中拒绝、切换版本清理、必需依赖成功与刷新、根失败后依赖保留并刷新、依赖失败重试）、首页 Modrinth 更新检查与更新（列表与计数、无更新、服务失败、异常、面板/加载器禁用、检查中互斥、关闭面板丢弃过期结果、更新成功刷新、新文件已存在、失败重试、游戏运行中拒绝、启停 mod 清理陈旧条目、切换版本清理）、首页 Modrinth 历史版本选择（历史版本加载与详情、空列表/错误/收起、关闭面板丢弃过期结果、指定版本安装并刷新/依赖/失败重试/运行中拒绝、新搜索重置版本列表、切换项目只展开一个）、首页 Modrinth 重复 mod 检测与清理（检测结果与版本详情、无重复、失败与异常可重试、检测中互斥并禁用搜索/更新、关闭面板丢弃结果、内联确认删除并刷新/清理更新状态、三版本删除一个后保留组并更新摘要、删除失败保留文件、运行中拒绝删除、启停 mod 清理过期结果）、首页 Modrinth 缺失依赖检查与补装（缺失依赖列表与固定版本/依赖方显示、无 pinned 多依赖方、无缺失、失败与异常可重试、检测中互斥并禁用搜索/更新/重复检测、关闭面板丢弃结果、补装 pinned 并刷新/清理过期更新与重复状态、含必需依赖、失败重试、根失败但依赖已装刷新、运行中拒绝、启停 mod 清理过期结果）、首页缺少 Java 时一键下载（自动模式无 Java/Java 过低时显示面板与目标主版本、版本要求映射 8/17/21/25 与未知默认、手动路径/无版本/要求高于 25 不提示、成功下载后自动选用并刷新卡片/状态/日志且不写设置、失败与异常可重试、迟到进度不覆盖终态、下载中进度与禁用、启动中禁用、下载后仍不满足保持重试、切换版本与刷新清理）、安装页 Modrinth 整合包导入（成功摘要与刷新、空路径、失败与异常、导入中禁用其它安装并报告进度、无效游戏目录禁用、实例名留空/自定义与目标提示）、账号设置（外置模式加载、登录成功/失败/字段校验/退出登录/保存无密码/拒绝非法保存/已有会话）、首页账号就绪（未登录禁用与提示、已登录启动请求与日志、信息变更阻止启动、会话消失拒绝启动）、启动前自动补全（默认禁用、开启后可启动与提示、自动补全再启动、无需补全直接启动、补全失败/补全后仍失败/预检变为不可补全不启动）、游戏版本页实例备份与恢复（备份列表加载与默认选择、无备份、创建备份并刷新列表与消息、无可用/损坏版本禁用、失败与异常、备份中禁用并忽略恢复、恢复留空目标传 null 并刷新/选中恢复版本、显式目标去空白、恢复中禁用备份与恢复、失败重试、异常、备份列表读取失败仍显示版本）、设置 Java 下载迟到进度不覆盖终态、版本页状态、导航 | 228 |

测试项目统一使用 **xunit.v3 3.2.2**。`.editorconfig` 对 `tests/**/*.cs` 关闭了 `xUnit1051`（测试中的临时文件调用无需逐一传取消令牌）；生产代码仍启用 `TreatWarningsAsErrors`。

`.github/workflows/ci.yml` 在 Windows、Ubuntu、macOS 上执行：

```text
restore → build (Release) → test (Release, --no-build) → publish self-contained (win-x64 / linux-x64 / osx-arm64) → upload artifact (7 天)
```

2027-01-02 的 `main` 运行（见 [CI 工作流](https://github.com/FoxesLauncher/FoxesLauncher-Desktop/actions/workflows/ci.yml)）中，三个平台任务全部通过（构建、958 项测试、自包含发布、artifact 上传），产物为 `FoxesLauncher-win-x64`、`FoxesLauncher-linux-x64`、`FoxesLauncher-osx-arm64`。macOS 在 `macos-15-intel`（x64）runner 上构建与测试，并交叉发布 `osx-arm64` 自包含产物（arm64 池在本仓库多次长时间排队并被取消；测试与架构无关）；产物仍为 `FoxesLauncher-osx-arm64`。

**验证边界**：应用窗口、设置、真实游戏安装/预检/补全/启动由维护者在 Windows 本机验证（2027-01-02：在全新目录通过安装页以 BMCLAPI 安装原版 1.21.8，4359 个文件、约 530 MB；删除一个运行库后预检阻断并只补全该文件；启动到标题画面、退出码 0。随后在同一页安装 Fabric 0.20.1（8 个文件、约 4.7 MB；4357 个已有文件跳过），放入 4 个 mod 后在自动隔离实例中启动，日志显示 Fabric Loader 0.20.1 与 `Loading 50 mods:`，退出码 0。另用 `EndlessMC` 临时副本验证自动隔离下加载 148 个 mod、退出码 0；真实 `D:\PCL2\.minecraft` 未被写入。同一全新目录随后通过安装页安装 Forge 58.1.26：自动选择 Java 21，官方安装器成功写入版本，补全新增 0 个文件、跳过 4395 个已有文件；首页显示 Forge 并预检通过，启动 `Minecraft* Forge 1.21.8` 到标题画面（ModLauncher 10.2.4、`--launchTarget forge_client`），退出码 0。另在全新夹具安装原版 1.21.8 后，通过安装页安装 Quilt 0.30.2：安装页列出 313 个 Quilt 版本并默认选中最新稳定版，写入 `1.21.8-quilt-0.30.2.json`（`mainClass = org.quiltmc.loader.impl.launch.knot.KnotClient`，11 个库，保留 2 个官方 JVM 参数），补全新增 11 个文件（7,043,318 字节）、跳过 4357 个已有文件；首页显示 Quilt、预检通过，启动后日志显示 `Loading Minecraft 1.21.8 with Quilt Loader 0.30.2` 与 `Loading 4 mods:`，进入 `Minecraft* 1.21.8` 标题画面，退出码 0；原版目录未被修改。另在全新夹具经安装页（BMCLAPI）安装原版 1.21.8 后，NeoForge 区从 ForgeCDN 元数据列出 56 个版本并默认选中 21.8.57；点击「安装 NeoForge」后先预取 56 个库（约 19 MB，逐文件 SHA1/大小校验）再运行官方安装器（`--installClient`），约 33 秒完成，生成 `versions/neoforge-21.8.57/neoforge-21.8.57.json`（`mainClass = cpw.mods.bootstraplauncher.BootstrapLauncher`，43 个库），补全新增 0 个文件、跳过 4389 个已有文件；首页显示 NeoForge、需要 Java 21、预检通过，启动后窗口标题 `Minecraft NeoForge* 1.21.8`，日志显示 ModLauncher 9.0、`Launching target 'neoforgeclient'` 与 `NeoForge mod loading, version 21.8.57, for MC 1.21.8`，进入标题画面后优雅关闭，退出码 0；安装器日志 `neoforge-21.8.57-installer.jar.log`（30,097 字节）留在游戏根目录。另在全新夹具安装原版 1.21.8 后，通过设置页把窗口设为 960×540、GC 选 ZGC、额外 JVM 参数填 `-Dfile.encoding=UTF-8 -Dfoxes.e2e=launch-options` 并保存（此前只填宽度与 `-Xmx2G` 的保存被拒绝并显示中文错误、未写文件）；启动后进程命令行确认含 `-Xms1024m -Xmx2048m -XX:+UseZGC -Dfile.encoding=UTF-8 -Dfoxes.e2e=launch-options --width 960 --height 540`，游戏窗口外框 962×572（客户区 960×540）并进入标题画面，退出码 0。另在全新夹具经安装页（BMCLAPI）安装原版 1.21.8，全局为内存 1024–2048 MB、默认窗口、G1、无额外参数：首页摘要显示“启动选项：跟随全局 · 内存 1024–2048 MB，GC G1，窗口 游戏默认，额外 JVM 参数 0 项”。打开「启动设置」把当前版本设为 1536–2560 MB、窗口 1024×576、ParallelGC、额外 JVM 参数 `-Dfoxes.e2e=version-options` 并保存：`config/version-launch-options.json` 写入该版本条目、`settings.json` 保持全局值、摘要变为“按版本覆盖 …”、出现「恢复全局」；重启启动器后摘要与面板字段保持覆盖值；启动后命令行含 `-Xms1536m -Xmx2560m -XX:+UseParallelGC -Dfoxes.e2e=version-options --width 1024 --height 576`，窗口外框 1026×608（客户区 1024×576），进入标题画面后优雅关闭、退出码 0。随后点「恢复全局」：覆盖文件为 `{"versions": {}}`、面板字段回全局值、摘要回到“跟随全局”；再次启动命令行仅 `-Xms1024m -Xmx2048m`（无 ParallelGC、额外参数与 `--width/--height`），窗口外框恢复默认 856×512，退出码 0；夹具已清理。另在全新夹具经安装页（BMCLAPI）安装原版 1.21.8 后做全屏 E2E：首页「启动设置」勾选全屏并保存（窗口字段仍填 1024×576）：覆盖文件写入 `"launchFullscreen": true`、摘要“按版本覆盖 · … 窗口 全屏 …”，命令行含 `--fullscreen`、无 `--width`/`--height`，窗口外框整屏 1366×768，进入标题画面后退出码 0；「恢复全局」后覆盖为空、摘要“窗口 游戏默认”，在设置页勾选全屏并保存（`settings.json` 写入 `"launchFullscreen": true`）后摘要“跟随全局 · … 窗口 全屏 …”，再次启动命令行含 `--fullscreen`、无窗口宽高，窗口 1366×768，退出码 0；夹具已清理。另在全新夹具经安装页（BMCLAPI）安装原版 1.21.8 后做启动前自动补全 E2E：删除 `libraries/org/lwjgl/lwjgl/3.3.3/lwjgl-3.3.3.jar`（785,029 字节，SHA1 `29589B5F87ED335A6C7E7EE6A5775F81F97ECB84`）并刷新首页，默认（自动补全关闭）显示“启动前检查：发现 1 个问题，可补全资源”、启动按钮禁用、可手动补全；在设置页勾选「启动前自动补全缺失或损坏的资源」并保存（`settings.json` 写入 `"autoRepairBeforeLaunch": true`）后回首页，预检卡片显示“已开启启动前自动补全：点击「启动游戏」会先补全缺失文件，再继续启动。”、状态栏提示先补全再启动、启动按钮可用；点击「启动游戏」后自动只补 1 个文件（785,029 字节、跳过 4357 个已有文件），`lwjgl-3.3.3.jar` 恢复且 SHA1 与删除前一致；日志出现“启动前检查发现缺少运行文件，已开启自动补全：先补全资源，再启动游戏。”、“启动前自动补全 1.21.8 的缺失资源…”、“资源补全完成：新增 1 个文件，跳过 4357 个已有文件。”与“资源已自动补全，正在启动游戏…”，游戏进入 `Minecraft 1.21.8` 标题画面，优雅关闭后退出码 0，首页恢复“启动前检查通过”；夹具已清理。另在全新夹具安装原版 1.21.8 后，在设置页选择 Java 21 并点击「下载并安装 Java」：实际下载并校验 402 个文件、100,488,844 字节的 `java-runtime-delta` 到 `data\java\java-runtime-delta`，`java.exe -version` 为 `openjdk version "21.0.13.1"`（Microsoft build），探测列表首项显示 `Microsoft 21.0.13.1 (x64)` 并自动填入路径；保存后启动原版 1.21.8，启动日志显示 `使用 Java 21：…\data\java\java-runtime-delta\bin\java.exe`，进程 `ExecutablePath` 指向该下载运行时，进入 `Minecraft 1.21.8` 窗口后优雅关闭，退出码 0；夹具（含下载的运行时）已清理。另在全新夹具 `D:\FoxesModrinthE2E`（`FOXESLAUNCHER_HOME` 便携模式，实际游戏目录为便携默认 `home\.minecraft`）经安装页（BMCLAPI）安装原版 1.21.8 + Fabric 0.20.1，首页选择 `1.21.8-fabric-0.20.1 · Fabric` 后在「管理 mod」中搜索 `sodium`：真实返回 8 项（Sodium、Sodium Extra、Reese's Sodium Options 等），Sodium 显示作者 jellysquid3、272,930,085 次下载；点「安装最新版」下载 `sodium-fabric-0.7.3+mc1.21.8.jar`（1,621,285 字节，SHA1 `c9ed2b00385ea191e81ea4da51c008755fe90a26`，与 Modrinth 记录一致）到 `versions/1.21.8-fabric-0.20.1/mods`，面板显示“共 1 个 mod：1 个已启用，0 个已禁用。”、首页 `mods：1 个`、按钮「已安装」；启动后窗口 `Minecraft* 1.21.8`，游戏日志显示 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1`、`Loading 12 mods:` 含 `- sodium 0.7.3+mc1.21.8` 与 `Loaded configuration file for Sodium: 42 options available`，退出码 0；夹具已清理。另在全新夹具 `D:\FoxesAuthE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesAuthE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8，并使用本地 mock Yggdrasil（`http://127.0.0.1:18766`，仅测试用）与真实 authlib-injector 1.2.8：设置页选择「外置登录（Yggdrasil / authlib-injector）」并填写 API 根地址、邮箱 `player@example.com`。错误密码 → mock 返回 403，界面显示“外置登录失败：邮箱/用户名或密码错误，或该账号无权登录。”；正确密码 → 下载并校验 `authlib-injector-1.2.8.jar`（349,681 字节，SHA256 `9c7f4343e6c82034958ffb48c14a2cb0c85928be7283103ce17da00c6d5a7b10`，缓存于 `home/data/authlib-injector`），显示“已登录：AuthProbe。请点击「保存设置」…”，保存后 `settings.json` 写入 `accountMode: externalYggdrasil`、服务器与邮箱且不含密码/令牌；重启启动器后首页显示“外置账号 · 未登录”、启动禁用；重新登录（复用缓存，不重复下载）后显示“返回首页即可启动”。启动 1.21.8：进程命令行含 `-Dauthlibinjector.noLogFile`、`-javaagent:"D:\FoxesAuthE2E\home\data\authlib-injector\authlib-injector-1.2.8.jar"=http://127.0.0.1:18766`、`--username AuthProbe`、`--uuid 11111111-2222-3333-4444-555555555555`、`--userType msa`；游戏日志显示 `Environment: Environment[sessionHost=http://127.0.0.1:62923/https/sessionserver.mojang.com, servicesHost=...]` 与 `Setting user: AuthProbe`，窗口 `Minecraft 1.21.8`，退出码 0；游戏目录无 `authlib-injector.log`；`home` 配置与日志扫描未发现测试密码或访问令牌；mock 记录登录、启动各认证一次及元数据/profile 请求；退出登录后首页回到未登录并禁用启动。夹具、mock 与临时文件已清理。三态版本隔离、旧设置迁移、加载器识别、启动前检查、原版安装/补全、Fabric 安装（Meta、profile 保真、目录保护、幂等、镜像回退）、Quilt 安装（Meta v3 无序列表排序与稳定版推断、profile 保真、目录保护、幂等、镜像库）、Forge 安装（元数据、Java 选择、`launcher_profiles.json`、安装器 SHA1、假安装器与失败路径、幂等、目录保护）、NeoForge 安装（ForgeCDN 元数据过滤/稳定版优先/旧版前缀、安装器 zip 内嵌依赖预取与 SHA1/大小校验、已有效跳过、安装器 SHA1/404、假安装器失败/缺 JSON、目录保护/幂等/缺父原版/损坏档案/缺 Java）、Java 运行时下载（组件映射、清单与文件 SHA1、路径越界防护、清理与探测、托管目录扫描）、启动选项（窗口/GC/额外 JVM 参数/全屏的校验、默认值与 GameArguments 映射及 AdvanceArguments）、按版本启动选项校验/持久化（JSON 往返、损坏与非法条目忽略、删除、大小写无关、全屏字段）、首页按版本启动设置（面板/保存/校验/恢复全局/切换版本/删除清理/加载失败/未保存修改丢弃/全屏覆盖与全局全屏预填）、启动前自动补全（默认禁用、开启后可启动与提示、自动补全再启动、无需补全直接启动、补全失败/补全后仍失败/预检变为不可补全）、Java 下载迟到进度与终态互斥、Mod 管理（列表排序与 `.jar.disabled`、启用/禁用内容保留、目标冲突、纯文件名/路径越界、运行中拒绝、UI 流程）、Modrinth 搜索与安装（搜索 facets/解析/截断、加载器映射、版本与 loader/game_versions 筛选、release 优先、主文件、下载 SHA1/大小校验、同名一致跳过与不同拒绝覆盖、文件名/项目 ID/版本目录/链接与越界防护、HTTP 404/500/坏 JSON、临时文件清理；UI：不支持加载器提示、筛选参数、空查询、无结果、服务异常、安装并刷新、失败可重试、已安装跳过、游戏运行中拒绝、切换版本清理）、外置登录（地址/邮箱/密码与设置规则、Yggdrasil 认证/错误映射/缺少 selectedProfile、authlib-injector 元数据/镜像回退/下载/SHA256/缓存/损坏替换、会话匹配与退出、文件无密码/令牌、Agent 参数与路径防护、未登录启动拒绝；UI：账号加载、登录成功/失败/校验/退出、保存无密码、首页未登录/已登录/信息变更/会话消失拦截）、SHA1 校验与路径防护由单元测试覆盖（网络用本地 HTTP 桩离线测试；Forge 真实安装器仅用于手工 E2E）；真实网络只验证了 BMCLAPI 路径，Fabric Meta、Quilt Meta、Forge Maven、ForgeCDN 与 Mojang Java 运行时清单为官方源；Modrinth 搜索、版本列表、更新查询（`/v2/version_files/update` 与项目标题）与 CDN 下载只在手工 E2E 中走真实网络；authlib-injector 的官方元数据/下载（349,681 字节，SHA256 校验）只在手工 E2E 中走真实网络，Yggdrasil 认证使用本地 mock 服务器，未验证真实第三方认证服务器。Linux/macOS 已由 CI 验证构建、测试与自包含发布，但尚未做真机游戏启动验证，Java 运行时下载也只在 Windows 真机验证；微软正版账号、真实第三方 Yggdrasil 认证服务器、OptiFine/LiteLoader 安装、旧版原版与整合包未验证（全屏与启动前自动补全仅实测 Windows 原版 1.21.8；Modrinth 仅实测 Windows 上 Fabric 1.21.8 + Sodium 0.7.3，Sodium 0.7.2 → 0.7.3 的更新检查与安全替换，历史版本列表与安装 Sodium 0.7.2，重复 mod 检测与清理（Sodium 0.7.2 + 0.7.3：检测 1 组重复、确认删除 0.7.2 后仅剩 0.7.3），以及缺失依赖检查与补装（删除 Iris 依赖的 Sodium 0.7.2 后检出 1 个缺失并补装回 pinned 0.7.2，Iris + Sodium 0.7.2 随游戏加载）；外置登录仅实测 Windows 上本地 mock Yggdrasil + authlib-injector 1.2.8 + 原版 1.21.8；缺少 `has_custom_resolution` 的版本不会传入 `--fullscreen`）；NeoForge 只实测了 1.21.8 + 21.8.57，其它版本前缀映射仅由单元测试覆盖。Backend 的启动成功路径没有自动化测试（需要真实 Minecraft 或可控制的模拟 JVM）；GameArguments 映射由单元测试覆盖，参数是否真正传给 JVM 与窗口尺寸、以及下载的 Java 运行时是否真正用于启动，由真实进程 E2E 验证（原版、Fabric、Forge、Quilt 与 NeoForge 实例，自定义 960×540/ZGC/额外参数、按版本启动设置 1536–2560 MB/1024×576/ParallelGC/额外参数（重启保留，恢复全局后回到 1024–2048 MB 与默认窗口 856×512）、全屏启动（按版本与全局均 `--fullscreen`、无 `--width/--height`、整屏 1366×768）、启动前自动补全（删除 lwjgl 运行库后自动只补 1 个文件并启动），及官方 Java 21 运行时）。另在全新夹具安装原版 1.21.8 + Fabric 0.20.1，只读复制 EndlessMC 的 4 个 mod（Fabric API、Sodium、Lithium、FerriteCore）后验证 Mod 管理：基线启动 `Loading 50 mods:`；禁用 Sodium（重命名为 `.jar.disabled`）并确认删除 Lithium 后首页显示 `mods：2 个`，再次启动 `Loading 48 mods:`，顶层加载列表为 fabric-api、fabricloader、ferritecore、java、minecraft，无 sodium/lithium，退出码 0；再启用 Sodium 后恢复 `.jar` 与 `mods：3 个`；EndlessMC 仍为 53 个 jar，夹具已清理。另用含 2 个版本与 3 个 mod 的临时夹具验证实例操作：首页显示“mods：3 个”、资源管理器打开版本目录、删除可取消、确认后仅目标版本目录被删除且同级版本与 assets 保留。另在全新夹具 `D:\FoxesUpdateE2E`（便携模式，游戏目录 `D:\FoxesUpdateE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8 + Fabric 0.20.1，把旧版 `sodium-fabric-0.7.2+mc1.21.8.jar`（1,620,053 字节，SHA1 `ee58562bc918993d62ca457e46b2782fbdde3aaf`）放入实例 mods 后，在首页「管理 mod」点「检查更新」：显示“发现 1 个可用更新（已检查 1 个已启用 jar，识别 1 个 Modrinth mod）。”与“当前 sodium-fabric-0.7.2+mc1.21.8.jar → 最新 mc1.21.8-0.7.3-fabric（sodium-fabric-0.7.3+mc1.21.8.jar）”；点「更新」后提示“已更新 Sodium 至 mc1.21.8-0.7.3-fabric（sodium-fabric-0.7.3+mc1.21.8.jar，1.5 MB），旧文件 sodium-fabric-0.7.2+mc1.21.8.jar 已移除。”，目录仅剩 `sodium-fabric-0.7.3+mc1.21.8.jar`（1,621,285 字节，SHA1 `c9ed2b00385ea191e81ea4da51c008755fe90a26`），面板“共 1 个 mod：1 个已启用，0 个已禁用。”、首页 `mods：1 个`；启动后日志 `Loading 12 mods:` 含 `- sodium 0.7.3+mc1.21.8`，窗口 `Minecraft* 1.21.8`，优雅关闭退出码 0；再次检查显示“未发现可用更新：已检查 1 个已启用 jar，识别 1 个 Modrinth mod。”且更新列表清空；夹具已清理。另在全新夹具 `D:\FoxesJavaE2E`（便携模式，游戏目录 `D:\FoxesJavaE2E\game`，`javaExecutablePath` 为空），以剥离 `JAVA_HOME` / `JDK_HOME` 且 `PATH` 仅含 Windows 系统目录的环境启动（本机 JDK 均不可见）：经安装页（BMCLAPI）安装原版 1.21.8 后回首页，Java 卡片“未检测到 Java”、状态提示“未检测到 Java 运行时，可点击「下载 Java 21」安装官方运行时后再启动。”、下载面板显示“缺少可用的 Java 运行时”与「下载 Java 21」；点击后显示下载进度（“正在下载 Java 21 运行时（java-runtime-delta）：38%，文件 401/402…”）并下载 402 个文件、100,488,844 字节到 `home\data\java\java-runtime-delta`；完成后卡片“Java 21 / 自动选择 · Microsoft 21.0.13.1 (x64)”、面板“Java 运行时已就绪”与自动选用消息、状态“Java 21 已就绪，现在可以启动游戏。”、按钮隐藏，`settings.json` 的 `javaExecutablePath` 仍为空；启动游戏后进程 `ExecutablePath` 为 `home\data\java\java-runtime-delta\bin\java.exe`、界面日志“使用 Java 21：…”，进入 `Minecraft 1.21.8` 标题画面，优雅关闭退出码 0；夹具（含下载的运行时）已清理。另在全新夹具 `D:\FoxesPackE2E`（便携模式，游戏目录 `D:\FoxesPackE2E\game`）放入真实 Fabulously Optimized 6.5.0 `.mrpack`（177,589 字节；Minecraft 1.21.1 + `fabric-loader` 0.19.3、50 个文件约 44 MB、63 个覆盖文件）：在安装页底部填写路径、实例名留空并点「导入整合包」，先安装 Minecraft 1.21.1（3,890 个文件）与 Fabric 0.19.3；首次下载第 22/50 个文件 `mods/fabricskyboxes-0.7.4+mc1.21.jar` 时遇到一次 `cdn.modrinth.com` 网络错误（已下载的 21 个文件保留），重试后“跳过 21 个已有文件”、下载其余 29 个文件（14.1 MB），提示“已导入整合包「Fabulously Optimized 6.5.0」到实例“Fabulously Optimized 6.5.0”（Minecraft 1.21.1 · Fabric 0.19.3）：下载 29 个文件（14.1 MB），跳过 21 个已有文件，忽略 0 个不支持的文件，解压 63 个覆盖文件。可回到首页选择该实例启动。”；核对索引 50 个文件大小/SHA1 全部一致、63 个覆盖文件与 `overrides/` 一致、版本 JSON `inheritsFrom=1.21.1` 且为 Fabric `KnotClient`；回首页选择该实例（`mods：48 个`、预检通过）启动，游戏日志 `Loading Minecraft 1.21.1 with Fabric Loader 0.19.3`、`Loading 151 mods:` 含 fabric-api、sodium、sodium-extra、lithium、iris，窗口 `Minecraft* 1.21.1` 标题画面显示“Fabulously Optimized 6.5.0 / Minecraft 1.21.1/Foxes/Fabric（44 个模组）”，优雅关闭退出码 0；夹具已清理。另在全新夹具 `D:\FoxesVersionE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesVersionE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8 + Fabric 0.20.1，首页选择 `1.21.8-fabric-0.20.1 · Fabric` 后在「管理 mod」中搜索 `sodium`：在 Sodium 结果点「历史版本」列出 4 个兼容版本（`mc1.21.8-0.7.3-fabric`、`mc1.21.8-0.7.2-fabric`、`mc1.21.8-0.7.0-fabric`、`mc1.21.6-0.6.13-fabric`），每项显示类型/大小/日期/文件名；点 0.7.2 的「安装」后提示“已安装 Sodium mc1.21.8-0.7.2-fabric（sodium-fabric-0.7.2+mc1.21.8.jar，1.5 MB）。”，日志记录“已从 Modrinth 安装 mod：Sodium mc1.21.8-0.7.2-fabric（sodium-fabric-0.7.2+mc1.21.8.jar，1620053 字节）。”；目录仅剩 `sodium-fabric-0.7.2+mc1.21.8.jar`（1,620,053 字节，SHA1 `ee58562bc918993d62ca457e46b2782fbdde3aaf`），未安装 0.7.3，历史版本列表中 0.7.2 显示「已安装」；启动后日志 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1`、`Loading 12 mods:` 含 `- sodium 0.7.2+mc1.21.8`，窗口 `Minecraft* 1.21.8`，优雅关闭退出码 0；夹具已清理。另在全新夹具 `D:\FoxesDupE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesDupE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8 + Fabric 0.20.1，首页选择 `1.21.8-fabric-0.20.1 · Fabric` 后在「管理 mod」中搜索 `sodium`：先点「安装最新版」安装 0.7.3（`sodium-fabric-0.7.3+mc1.21.8.jar`，1,621,285 字节，SHA1 `c9ed2b00385ea191e81ea4da51c008755fe90a26`），再点「历史版本」安装 0.7.2（`sodium-fabric-0.7.2+mc1.21.8.jar`，1,620,053 字节，SHA1 `ee58562bc918993d62ca457e46b2782fbdde3aaf`），`mods` 目录同时存在两个已启用文件、首页 `mods：2 个`；点「检测重复 mod」显示“发现 1 组重复 mod（已扫描 2 个已启用 jar，识别 2 个 Modrinth mod）…”，Sodium 组显示“同时启用 2 个版本”，按发布时间倒序列出 0.7.3（2025-11-11）与 0.7.2（2025-10-10），日志“Modrinth 重复 mod 检查完成：扫描 2 个已启用 jar，识别 2 个 Modrinth mod，发现 1 组重复”；在 0.7.2 行点「删除」→「确认删除」后消息“已删除重复 mod 文件 sodium-fabric-0.7.2+mc1.21.8.jar；Sodium 仅保留 sodium-fabric-0.7.3+mc1.21.8.jar。”、重复组从列表消失、`mods` 目录仅剩 `sodium-fabric-0.7.3+mc1.21.8.jar`（SHA1 与安装时一致）、首页 `mods：1 个`；启动后日志 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1`、`Loading 12 mods:` 含 `- sodium 0.7.3+mc1.21.8`，窗口 `Minecraft* 1.21.8`，优雅关闭退出码 0；夹具已清理。另在全新夹具 `D:\FoxesDepE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesDepE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8 + Fabric 0.20.1，首页选择 `1.21.8-fabric-0.20.1 · Fabric` 后在「管理 mod」中搜索 `iris` 并点「安装最新版」：自动先安装 pinned 的 `sodium-fabric-0.7.2+mc1.21.8.jar`（1,620,053 字节，SHA1 `ee58562bc918993d62ca457e46b2782fbdde3aaf`），再安装 `iris-fabric-1.9.6+mc1.21.8.jar`（2,742,813 字节，SHA1 `70fc97aa5eef2df2085a078ecb17d6bfce6756dd`），消息“已安装 Iris Shaders 1.9.6+1.21.8-fabric（iris-fabric-1.9.6+mc1.21.8.jar，2.6 MB）。 必需依赖：Sodium mc1.21.8-0.7.2-fabric；…”，首页 `mods：2 个`；在 Mod 列表删除 `sodium-fabric-0.7.2+mc1.21.8.jar`（内联确认），`mods` 目录仅剩 iris、首页 `mods：1 个`；点「检查依赖」显示“发现 1 个缺失的必需依赖（已扫描 1 个已启用 jar，识别 1 个 Modrinth mod）：缺少依赖的 mod 可能无法正常加载，建议补装。”，Sodium 卡片显示“被 iris-fabric-1.9.6+mc1.21.8.jar 依赖（固定版本 pJRT8Zxt）”与「安装」按钮，日志“Modrinth 依赖检查完成：扫描 1 个已启用 jar，识别 1 个 Modrinth mod，发现 1 个缺失的必需依赖”；点「安装」后补装 pinned 的 `sodium-fabric-0.7.2+mc1.21.8.jar`（未安装 0.7.3），消息“已安装缺失依赖 Sodium mc1.21.8-0.7.2-fabric（sodium-fabric-0.7.2+mc1.21.8.jar，1.5 MB）。”，状态“已安装缺失依赖：Sodium mc1.21.8-0.7.2-fabric。”，该项变为「已安装」，`mods` 目录恢复两个文件、首页 `mods：2 个`；启动后日志 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1`、`Loading 17 mods:` 含 `- iris 1.9.6+mc1.21.8` 与 `- sodium 0.7.2+mc1.21.8`，窗口 `Minecraft* 1.21.8`，优雅关闭退出码 0；夹具已清理。另在全新夹具 `D:\FoxesBackupE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesBackupE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8 + Fabric 0.20.1，在「管理 mod」安装 Iris Shaders 1.9.6（自动安装 pinned Sodium 0.7.2），并在实例目录写入 `config\foxes-backup-e2e.toml`（`marker = "foxes-backup-e2e"`）；打开「游戏版本」页，选择 `1.21.8-fabric-0.20.1` 点「备份所选版本」：消息“已备份版本 1.21.8-fabric-0.20.1 到 backups\1.21.8-fabric-0.20.1-20270102-131316.zip（4 个文件，源大小 4.2 MB，压缩包 3.8 MB）。”，`backups` 目录生成 4,007,514 字节 zip（4 个条目：版本 JSON、配置标记、`iris-fabric-1.9.6+mc1.21.8.jar` 2,742,813 字节、`sodium-fabric-0.7.2+mc1.21.8.jar` 1,620,053 字节），列表显示该备份；恢复目标留空点「恢复」：消息“已从备份 1.21.8-fabric-0.20.1-20270102-131316.zip 恢复为版本 1.21.8-fabric-0.20.1-restored（4 个文件，4.2 MB），已刷新版本列表。”，版本列表由 2 个变 3 个并选中恢复版本；`versions/1.21.8-fabric-0.20.1-restored` 中版本 JSON 改名为 `1.21.8-fabric-0.20.1-restored.json` 且 `id` 已改写（`inheritsFrom=1.21.8`、`mainClass=net.fabricmc.loader.impl.launch.knot.KnotClient`），两个 mod 与配置标记内容一致，原实例保持不变；回首页选择 `1.21.8-fabric-0.20.1-restored · Fabric` 启动：启动目录 `versions\1.21.8-fabric-0.20.1-restored`、`mods：2 个`、启动前检查通过，游戏日志 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1`、`Loading 17 mods:` 含 `- iris 1.9.6+mc1.21.8` 与 `- sodium 0.7.2+mc1.21.8`，窗口 `Minecraft* 1.21.8`，优雅关闭退出码 0；夹具已清理。

## 11. ProjBobcat 2.1.2 集成备忘

这些结论来自对 NuGet 包（`lib/net10.0/ProjBobcat.dll`）和 tag `v2.1.2` 源码的核对，以及实际运行；包内 README 的示例已落后于 2.1.2，不要照抄。**升级 ProjBobcat 前请重新核对本节。**

1. **没有 `AddProjBobcat` / `IProjBobcatService`**：`UseProjBobcat()` 只注册下载/Modrinth/CurseForge 所需的 HttpClient 与设置；本项目的版本发现与启动直接构造 `DefaultGameCore`、`DefaultVersionLocator`。`UseProjBobcat` 留待下载功能引入，不要为了“凑 DI”而调用。
2. **`LaunchSettings` 的 required 成员**：`GameName`、`GamePath`、`GameResourcePath`、`Version`、`UseShellExecute`、`NativeReplacementPolicy`、`VersionLocator`、`Authenticator`、`GameArguments`、`GameEnvironmentVariables`、`UseV4NetworkingStack`、`PreferUtf8Encoding`、`AutoApplyFixForOldMultiPlayerGame`、`OldGameTrustStorePath`。`GameArguments` 的 `Java`、`MaxMemory`、`GcType` 也是 required；`MinMemory` 需小于 `MaxMemory`，否则 ProjBobcat 会回退为只传 `-Xmx2G`。
3. **账号解析器缺陷**：`DefaultLauncherAccountParser` 在 2.1.2 中无法直接 `new`（CS9035）。见 7.4；若未来需要导入官方启动器账号，优先修复方式是实现自己的 `ILauncherAccountParser` 或使用 `Activator`，但后者需评估 NativeAOT 兼容性。
4. **`GetGame` / `GetAllGames` 有副作用**：生成/更新 `launcher_profiles.json`；调用 `GetGame` 会解析版本并写档案，所以必须在启动前调用它（否则 `GetGameProfile(GameName)` 可能找不到档案）。构造 `DefaultVersionLocator` 时传入的 `ClientToken` 要保持稳定。
5. **日志捕获条件**：只有 `UseShellExecute=false` 且设置 `GameLogResolver` 时，stdout 才会通过 `GameLogEventDelegate` 转发；`LaunchWrapper` 对 stdout 仅在 resolver 非空时处理，stderr 在 resolver 为空时仍会发出原始行。必须设置 `DefaultGameLogResolver`。
6. **启动日志泄露**：`LaunchLogEventDelegate` 会发出完整的参数列表，必须脱敏（见 7.3）。
7. **Java**：`GameArguments.Java` 是 `JavaRuntimeInfo(JavaPath, JavaPlatform, JavaArch, UseSystemGlfwOnLinux, UseSystemOpenAlOnLinux)`；Java 路径为空只会在启动阶段返回 `NoJava`，所以本适配器在进入 ProjBobcat 之前自行解析 Java。ProjBobcat 不检测 Java 版本，也不自动下载 Java。
8. **版本扫描要求**：版本目录需要包含可解析的 JSON（`mainClass` 非空，且 `minecraftArguments` 或 `arguments` 至少有一个）；继承版本的父版本必须存在。缺少 JSON 的目录会产生 `BrokenVersionInfo`。
9. **平台注意**：ProjBobcat 包为 `net10.0`（非 Windows 专用 TFM），但部分辅助 API 依赖 Windows 组件；骨架使用的路径未调用这些 API。真正的 Linux/macOS 启动仍需 CI 与真机验证。
10. **合成版本启动失败的典型原因**：若版本没有 libraries/jar，生成的 `-cp` 后直接跟主类，Java 会把主类当作 classpath 值并把后续参数当作 JVM 选项（例如出现 `Unrecognized option: --username`）。这不是启动器参数映射错误，而是资源不完整；现在启动前检查会先报“缺少客户端 jar / 运行库”，不会再把这样的版本交给 JVM，资源自动补全仍是阶段 1 的工作。
11. **版本隔离与 `GamePath`**：`LaunchSettings.VersionInsulation` 是 2.1.2 中决定游戏目录的字段：`DefaultLaunchArgumentParser` 据此选择 `--gameDir`（`versions/<Version>` 或根目录），`DefaultGameCore` 据此选择进程工作目录；`libraries` / `assets` / `natives` 仍在根目录解析。自包含的 Fabric / Forge 版本不需要额外参数，`VersionInsulation=true` 即可加载版本目录下的 `mods` / `config` / `saves`。`GamePath` / `GameResourcePath` 在 2.1.2 中只被打印到启动参数日志，不参与路径计算；只改它们不会切换游戏目录。升级 ProjBobcat 时需重新核对该行为。
12. **没有原版安装器**：ProjBobcat 2.1.2 不提供原版/完整版本安装器（只有加载器与整合包安装器），原版安装与资源补全由 `GameInstallService` 自行下载，`ResolveGame` 提供权威的运行库列表。`DefaultResourceCompleter` 可用作修复引擎但有两个坑：镜像 404 不会轮换到下一个来源；资源索引损坏时会静默跳过全部资源并返回成功，需要外部校验/重试包装。进度事件也不适合直接映射为单一进度条。升级 ProjBobcat 时若引入原版安装器，应重新评估。
13. **加载器安装器的坑（已由 Fabric、Quilt、Forge 与 NeoForge 实现规避）**：`FabricInstaller` 只写版本 JSON（不下载库，且丢弃 profile 的 `arguments.jvm`），并在目标版本目录已存在时清空该目录（可能删掉 `mods/saves`）；`QuiltInstaller` 会额外改写 `org.quiltmc:hashed` 库；`HighVersionForgeInstaller` 依赖 Java 运行安装处理器、不检查处理器退出码，且 `ForgeInstallerFactory` 对快照/预发布版本不可靠；ProjBobcat 没有 NeoForge 安装器。本项目的 Fabric 与 Quilt 安装已改为自行获取官方 profile JSON（保留原始字段与 `arguments.jvm`）、写入新的版本目录并复用下载/补全流程（公共逻辑在 `MetaLoaderInstallService`，不调用 `QuiltInstaller` 以免改写 `org.quiltmc:hashed` 库）；Quilt Meta v3 的列表没有 stable 标记且顺序不固定，服务按版本号自然排序并推断稳定版。后续加载器安装继续采用该方式，不要使用会清空实例目录的安装器。Forge 官方安装器要求游戏目录已有 `launcher_profiles.json`（否则输出 `There is no Minecraft launcher profile in "...", you need to run the launcher first!` 并以 1 退出），并会创建/更新 `versions/<mc>/<mc>.jar` 与档案；本项目在运行前检查/补建最小档案，运行后校验退出码与版本 JSON，而不是依赖 `HighVersionForgeInstaller`。
14. **启动选项的拼接顺序**：`DefaultLaunchArgumentParser.ParseJvmHeadArguments` 先输出 `AdditionalJvmArguments`，再输出 `-Xms/-Xmx` 与 GC 参数（`GcType.Disable` 不输出），之后才是版本自带的 JVM 参数；`Resolution` 只有在版本 `arguments.game` 含 `has_custom_resolution` 且非默认时才追加 `--width/--height`；`ResolutionModel.FullScreen` 在 2.1.2 中未被使用，本项目改用 `GameArguments.AdvanceArguments` 追加 `--fullscreen`（见第 16 条）。额外参数里的 `-Xms/-Xmx` 会被后面的内存设置覆盖（设置页与请求校验直接拒绝）。
15. **NeoForge 官方安装器（ForgeCDN 预取）**：NeoForge 安装器与 Forge 同源，`--help` 支持 `--installClient` 与 `--mirror`，但 `--mirror` 只影响 Mojang 下载，不会改变它从 `maven.neoforged.net` 下载自身库；本机到 `maven.neoforged.net` 不可达时直接运行会失败（`These libraries failed to download`、退出码 1）。安装器 fat jar 根目录内嵌 `install_profile.json`（56 个库）与 `version.json`（43 个库），合并后 56 个唯一 artifact、约 18.9 MB，ForgeCDN 的 `/releases/<maven path>` 全部可下载；因此本项目先从 ForgeCDN 预取这些库（SHA1/大小校验）再运行安装器。安装器固定生成 `versions/neoforge-<ver>/neoforge-<ver>.json`（不含 Minecraft 版本前缀），并会在游戏根目录留下 `neoforge-<ver>-installer.jar.log`、更新 `launcher_profiles.json`。ForgeCDN 元数据 API 为 `https://neoforged.forgecdn.net/api/maven/versions/releases/net/neoforged/neoforge`（`{isSnapshot, versions}`）。
16. **全屏启动与 `AdvanceArguments`（2.1.2 反编译核对 + 实测）**：`GameArguments.AdvanceArguments` 是唯一可追加游戏参数的入口；它由 `DefaultLaunchArgumentParser.ParseAdditionalArguments` 输出在 `--width/--height` 与服务器/世界参数之后，但该方法开头要求 `ResolvedGameVersion.AvailableGameArguments` 含 `has_custom_resolution`，且当 `GameArguments.ServerSettings` 与 `FallBackGameArguments?.ServerSettings` 都为 null 时会在 `AdvanceArguments` 之前 `yield break`。因此启动器固定给 `GameArguments.ServerSettings` 一个默认空 `ServerSettings`（`Address` 空、`Port` 0，`IsDefault()` true，不产生服务器参数），全屏时 `Resolution = null` 且 `AdvanceArguments = "--fullscreen"`。实测 Windows 原版 1.21.8：命令行末尾出现 `--fullscreen`、无 `--width/--height`，窗口整屏 1366×768。缺少 `has_custom_resolution` 的旧版/自定义版本不会收到窗口或全屏参数。
17. **Modrinth API 注意点（实测 2027-01-02）**：`GET /v2/search?query=…&limit=…&index=relevance&facets=…` 与 `GET /v2/project/<id>/version?loaders=[...]&game_versions=[...]` 可用；请求需带 `User-Agent`；facets 是 JSON 数组的 URL 编码，`Uri` 会规范化 `%5B` / `%22`（测试桩以 `RequestUri.ToString()` 匹配时要用同一形式）；版本接口的过滤之外仍自行校验 `loaders` 与 `game_versions`；`version_type` 为 `release` / `beta` / `alpha`；文件 `url` 在 `https://cdn.modrinth.com/...`，文件名可能含 `+`（编码为 `%2B`），以 `hashes.sha1` 与 `size` 校验；`primary` 可能缺省，此时取首个文件；`POST /v2/version_files/update`（body：`{"hashes":[…],"algorithm":"sha1","loaders":["fabric"],"game_versions":["1.21.8"]}`）返回 `{ "<当前哈希>": { 最新兼容版本对象 } }`：旧 Sodium 0.7.2 哈希返回 0.7.3，已最新的哈希会原样返回当前版本（因此必须比较主文件 SHA1），未知哈希被省略（返回 `{}`）；项目标题用 `GET /v2/project/<id>`。本项目自行调用 API，不经过 ProjBobcat 的 Modrinth 依赖。
18. **外置 Yggdrasil 认证与 authlib-injector（实测 2027-01-02）**：`DefaultGameCore` 只识别 `OfflineAuthenticator` / `YggdrasilAuthenticator` / `MicrosoftAuthenticator`，自定义 `IAuthenticator` 会被忽略并失败，因此外置登录必须走 `YggdrasilAuthenticator`，由它请求 `{AuthServer}/authserver/authenticate`；`AuthServer` 必须是 API 根地址（不要带 `/authserver`），认证器自动追加 `/authserver/authenticate`。`AuthServer` 非空时认证器允许 `selectedProfile` 为空（仅当 `availableProfiles` 非空），但 ProjBobcat 启动需要选中档案；因此登录服务必须要求 `selectedProfile` 非空。认证器使用 `LauncherAccountParser` 的 `MojangClientToken`，会写入内存解析器；`HttpClientFactory` 必须提供（使用带 30 秒超时与 User-Agent 的包装工厂）。`DefaultGameCore` 的 `--username` / `--uuid` 取自认证结果，实测会向游戏传 `--userType msa`。它用空格拼接全部参数，`-javaagent:` 路径含空格时需自行加引号；`-javaagent:"path"=http://127.0.0.1:18766` 实测被 JVM 正确解析（E2E 路径本身不含空格，空格处理仅由单元测试/参数构造覆盖）。authlib-injector 1.2.8 在 Java 21 + MC 1.21.8 下加载，日志显示 `Authentication server`、`Transformed ... Yggdrasil...` 与 `Httpd is running on port ...`；游戏日志出现 `Environment: Environment[sessionHost=http://127.0.0.1:62923/https/sessionserver.mojang.com, ...]` 与 `Setting user: AuthProbe`，说明认证请求经 authlib 本地代理转发到 mock Yggdrasil；`-Dauthlibinjector.noLogFile` 可避免在游戏目录生成 `authlib-injector.log`。

## 12. 如何扩展

### 添加一个页面

1. 在 `Desktop/ViewModels` 新建继承 `PageViewModelBase` 的页面 VM，传入 `PageKeys` 常量；
2. 在 `Desktop/Views` 新建 `UserControl`，根元素声明 `x:DataType`；
3. 在 `App.axaml` 注册隐式 `DataTemplate`；
4. 在 `MainWindowViewModel` 中加入 `NavigationItemViewModel`；
5. 在 `DesktopServiceCollectionExtensions` 注册页面 VM；
6. 在 `Desktop.Tests` 增加状态与导航测试。

### 添加加载器安装 / 资源管理能力

原版安装与按需资源补全已由 `IGameInstallService` / `GameInstallService` 实现；加载器安装由 `ILoaderInstallService` 实现，经 `CompositeLoaderInstallService` 按加载器分派到 `MetaLoaderInstallService` 的 Fabric/Quilt 子类（7.8），或 `ForgeLoaderInstallService` / `NeoForgeLoaderInstallService`（7.9）。新增能力应复用：

1. 在 Core 定义新接口与模型（不要泄露 ProjBobcat 类型）；新的加载器可复用或扩展现有 `ILoaderInstallService`，并复用 `InstallResult`、`InstallProgress` 与 `InstallRequestValidator`；
2. 基于 profile 的加载器（Fabric/Quilt 已实现）取官方 profile JSON（保留 `arguments.jvm` 等原始字段），写入新的 `versions/<id>/<id>.json`，再用既有补全流程下载库；不要使用会清空版本目录的 ProjBobcat 安装器（见第 11 节）。新增此类加载器可继承 `MetaLoaderInstallService`，只需提供 Meta 地址/API 版本、mainClass 特征与列表排序规则；Quilt 即通过 Quilt Meta v3 与稳定版排序接入。基于安装器的加载器（Forge、NeoForge 已实现）复用 `InstallerProcessRunner` + `LoaderInstallerSupport` 与各自的 runner 接口运行官方安装器，校验退出码与版本 JSON 后再复用补全；新增此类加载器需先确认安装器来源、它自身访问的 maven/镜像、Java 要求与档案前置条件。若安装器依赖不可达的 maven，可从安装器内嵌的 `install_profile.json`/`version.json` 读取库清单并从可达镜像预取（NeoForge 即如此，且不能依赖安装器的 `--mirror`）；
3. 下载来源、镜像与重试统一走 `DownloadUrlResolver` 与下载流程；需要 CurseForge API Key 等服务端配置时通过环境变量或本地配置提供，不提交仓库；
4. 大量下载/安装任务如需后台运行，用 Hosted Service 或任务队列，UI 只订阅进度；错误与校验结果应结构化；
5. 用临时目录 + 本地 HTTP stub 测试，不依赖真实 Mojang/BMCLAPI 网络；真实网络验证作为手工 E2E。

### 接入 Modrinth 或其它 mod 来源

当前 `IModCatalogService` 由 `ModrinthService` 实现（7.15、7.17、7.18、7.19）；要增加 CurseForge 或切换来源：

1. 在 Core 复用/扩展 `IModCatalogService` 与 `ModProjectSummary` / `ModInstallRequest` / `ModInstallResult`；接口变化时保持 UI 只依赖抽象；
2. 新实现自行处理 API Key（环境变量或本地配置，不提交仓库）、限流与错误文案；搜索与版本筛选沿用“按实例加载器 + Minecraft 版本精确匹配”的语义，下载仍要求 HTTPS、SHA1/大小与安全文件名；
3. 写入前复用 `SafePath.ResolveUnder`、版本目录/链接校验与“同名同 SHA1 跳过、不同拒绝覆盖”的防护，只写 `versions/<id>/mods`；按版本安装、历史版本列表、重复 mod 检测与缺失依赖检查/补装已实现（`InstallSpecificVersionAsync` / `GetVersionsAsync` / `CheckDuplicatesAsync` / `CheckDependenciesAsync` / `InstallMissingDependencyAsync`，见 7.17、7.18、7.19），新增能力先扩展请求/结果模型并复用依赖解析/校验/同名语义，不要绕过 UI 的重入与游戏运行状态检查；
4. 注册到 `BackendServiceCollectionExtensions` 的 `IModCatalogService`；用本地 HTTP 桩覆盖成功与失败路径，真实网络作为手工 E2E。

### 接入微软账号 / 其它认证方式

外置 Yggdrasil + authlib-injector 已实现（7.16）；微软 OAuth、多账号与持久化账号仍待实现。扩展时：

1. 复用当前账号模式与展示模型，或新增 `IAccountService`；密码/refresh token 只放在 Backend 内存或系统凭据库，不进入日志或设置文件；`LaunchRequest` 目前只携带账号模式、服务器与邮箱用于匹配内存会话；
2. 微软 OAuth 使用系统凭据库加密保存 refresh token（不要用明文 JSON）；启动前按账号状态刷新令牌；
3. 注意 ProjBobcat 2.1.2 的 `DefaultGameCore` 只分派内置认证器（见第 11 节第 18 条）；若认证流程不能映射到 `OfflineAuthenticator` / `YggdrasilAuthenticator` / `MicrosoftAuthenticator`，需要调整启动核心适配层，不能直接传入自定义 `IAuthenticator`；
4. 复核 `LaunchLogEventDelegate` 脱敏、异常文本与诊断导出；含 `--accessToken` 的命令行必须整体隐藏；
5. 保留离线与外置登录作为显式选项；登录失败时不要静默回退到离线的玩家名。

### 替换启动核心

Core 的 `IGameLauncher` 是唯一入口。新增 Backend 实现（如 CmlLib 适配器）后，在 `BackendServiceCollectionExtensions` 中替换注册即可；`Core` 与 `Desktop` 不需要改动。当前 `LaunchRequest` / `LaunchResult` / `LaunchLogEntry` 已避免暴露 ProjBobcat 类型。

### 替换 Java 下载来源

`Core/Abstractions/IJavaInstallService.cs` 是入口；当前 `MojangJavaRuntimeInstallService` 使用 Mojang 官方运行时清单。替换注册后，安装结果需写入 `<data>/java/<component>/` 布局（或让 `JavaRuntimeProvider` 能发现），并在成功后用 `IJavaRuntimeProvider.ProbeAsync` 验证；设置页只依赖 `IJavaInstallService`。

## 13. 已知技术债与后续优先级

1. **更多加载器安装**（优先）：原版安装、按需补全、启动前自动补全、Fabric/Quilt/Forge/NeoForge 安装、实例管理、Modrinth 搜索、安装与更新（Fabric 1.21.8 + Sodium 0.7.3；0.7.2 → 0.7.3 更新）、Modrinth 历史版本选择（Fabric 1.21.8 + Sodium：列出 4 个兼容版本、安装 0.7.2 而非最新版并随游戏加载、退出码 0）、Modrinth 重复 mod 检测与清理（Fabric 1.21.8 + Sodium 0.7.2 + 0.7.3：检测 1 组重复、确认删除 0.7.2 后仅剩 0.7.3 并随游戏加载、退出码 0）、Modrinth 缺失依赖检查与补装（Fabric 1.21.8 + Iris 1.9.6：删除依赖的 Sodium 0.7.2 后检出 1 个缺失并按固定版本 pJRT8Zxt 补装回 0.7.2，Iris + Sodium 0.7.2 随游戏加载、退出码 0）、Modrinth 整合包导入（Fabulously Optimized 6.5.0，Fabric 1.21.1 + 0.19.3，50 个文件/63 个覆盖文件校验一致，`Loading 151 mods:`、退出码 0；首次网络失败后重试跳过 21 个已校验文件）、外置登录（本地 mock Yggdrasil + 真实 authlib-injector 1.2.8 + 原版 1.21.8）、启动选项（窗口/GC/额外 JVM 参数/全屏，含首页按版本覆盖）、Java 运行时下载与首页缺少 Java 时一键下载（自动选用、不写设置；原版 1.21.8 退出码 0）、实例备份与恢复（Fabric 1.21.8：备份含 Iris+Sodium 0.7.2 与配置标记文件的实例 → 恢复为 `1.21.8-fabric-0.20.1-restored` → 启动 `Loading 17 mods:`、退出码 0）已完成并有真实 E2E；下一步评估 OptiFine/LiteLoader，NeoForge 需在更多 Minecraft 版本上验证（当前只实测 1.21.8 + 21.8.57，旧版前缀映射仅单测）；微软账号与 Linux/macOS 真机游戏启动仍待后续；Modrinth 还需补 mod 元数据读取、依赖版本兼容性检查、卸载/依赖版本联动与同一 mod 多版本自动冲突处理（重复 mod 检测与清理、缺失依赖检查与补装已完成）；实例管理可继续补版本重命名、回收站与批量操作；整合包可继续补导出、更新管理、可选文件选择与 CurseForge/其它格式；Java 管理可继续扩展 Adoptium 等来源、下载取消/镜像与 GC 兼容性提示。
2. **预检/补全的深化**：预检已能提前展示并支持一键补全缺失/损坏的运行文件；启动前自动补全已实现（见 7.14）；后续把错误结构化（错误码与参数）、增加后台自动修复/资源校验与下载测速/断点续传，以及更细的诊断（内存不足、原生库与平台不匹配、旧版 virtual assets、logging 配置）。
3. **账号持久化与安全**：离线与外置 Yggdrasil 登录已实现，但外置账号仅内存会话、没有多账号与持久化；微软 OAuth、refresh token 刷新与系统凭据库待实现。
4. **UI 自动化与无障碍**：已补侧边栏可读名称与图标按钮名称、主要文字对比度；仍需表单标签关联、live region、日志复制、键盘导航测试与 headless 渲染测试。当前 UI 验证依赖手工操作。
5. **CI 产物与覆盖**：三平台 CI 已通过（见 [CI 工作流](https://github.com/FoxesLauncher/FoxesLauncher-Desktop/actions/workflows/ci.yml)），自包含产物保留 7 天；后续可增加 NuGet lock、代码覆盖率、构建签名与基于 tag 的 Release 发布。
6. **本地化与主题**：当前固定简体中文与浅色主题；后续抽出资源字典与主题切换。
7. **单实例、自更新、崩溃报告**：产品化前必须补齐。
8. **版本扫描性能**：每次进入首页/版本页都会重新扫描版本与 Java；后续可引入缓存与失效通知（当前 Java 探测是主要耗时）。
9. **日志增长**：首页日志限 400 行，但 Serilog 文件默认可保留 14 天 × 10 MB；发布前评估诊断导出与用户可选关闭。
10. **重复启动保护**：UI 禁用按钮，但后端没有进程级互斥；后续支持多实例前需要设计。
11. **ProjBobcat 档案存储健壮性**：`DefaultVersionLocator` 构造器会访问 `launcher_profiles.json`；只读目录/损坏档案目前仅记录日志并在 UI 表现为“无版本/准备失败”。安装、补全与预检同样依赖 locator，损坏的档案会让它们以解析失败告终。后续应替换 profile 解析器（在不触发默认构造器 I/O 的前提下）、返回结构化诊断并考虑自愈/重建档案，同时避免扫描、启动与补全并发写档案。
12. **会话边界与错误结构化**：把内部 `LaunchSession` 提升为 Core 的 `IGameSession`（Exited/Kill/状态）以根治快速退出竞态与重复启动问题；错误码与参数化文案替代 Core/Backend 直接产出中文文本。为下载、微软账号、实例模块预留 `IResourceInstaller`、`IAccountService`、`IInstanceStore`、`IJavaManager`（外置登录已有 `IExternalAccountService`）。
13. **实例管理范围**：已支持打开实例目录、mod 数量统计、Mod 管理（列表、启用/禁用、删除、打开 mods 目录）、带确认的删除版本与实例备份/恢复（见 7.20）；版本重命名、回收站、批量操作、跨进程运行检测与删除后清理 profile 条目尚未实现。删除版本目录不会删除共享根 `.minecraft/saves`（共享模式）或整合包外部的存档；用户需理解删除的只是版本目录。
14. **Forge / NeoForge 安装边界**：两者都通过官方安装器（Java 进程）安装，整体 600 秒超时，没有百分比进度、只转发关键输出行，失败保留输出尾部；安装器会更新 `launcher_profiles.json` 并可能创建/更新 `versions/<mc>/<mc>.jar`；安装失败没有回滚/备份。NeoForge 的元数据、安装器与安装器内嵌依赖全部依赖 ForgeCDN，无其它镜像回退；当前只实测 Windows 上 1.21.8 + 21.8.57，旧版前缀映射仅单测；安装器日志留在游戏根目录。
15. **启动选项范围**：窗口分辨率、GC、额外 JVM 参数与全屏已有全局设置与首页按版本覆盖（整组覆盖，见 7.13），全屏实现见 7.11 与第 11 节第 16 条；未检测 GC 与 Java 版本兼容性；额外 JVM 参数不支持引号/换行、禁止 `-Xms/-Xmx/-cp` 等；参数会出现在系统进程命令行中；后续可补参数预设；全屏依赖版本 `has_custom_resolution` 支持，缺少该标记的旧版不生效。
16. **Quilt 安装范围**：Quilt Meta v3 元数据无镜像回退；列表没有 stable 标记，稳定版依据版本号是否带 `-` 预发布后缀推断（`0.30.2` 稳定，`0.31.0-beta.1` 非稳定）；只实测了 1.21.8 + Quilt Loader 0.30.2，更旧版本与 Quilt 的其它库组合（如旧版 hashed/intermediary 处理）未验证；不提供自定义版本名；Quilt 与 Fabric 共用库下载/补全与目录保护逻辑。
17. **Java 运行时下载范围**：设置页手动触发（8 / 17 / 21 / 25 映射 `jre-legacy` / `java-runtime-gamma` / `java-runtime-delta` / `java-runtime-epsilon`），只使用 Mojang 官方运行时清单，没有镜像、断点续传、断点恢复与旧组件清理；每个运行时约 100 MB；重复安装先删旧组件再移动新目录，移动失败时不回滚；官方清单没有 Linux arm64 等平台；自动模式下缺少合适 Java 时首页会提示并提供一键下载（8/17/21/25 按版本要求向上映射、未知默认 21、>25 不提示；手动指定路径/无版本/版本损坏/设置无效不提示；不自动触发、不写设置、不自动启动、无取消按钮）；Linux/macOS 下载与执行位/链接处理未真机验证；下载的运行时留在数据目录，无清理入口。设置页与首页 Java 下载的进度回调与终止状态写入均在同一互斥锁内，迟到的 `Progress<T>` 回调不会覆盖失败/完成百分比（含回归测试）。
18. **Mod 管理范围**：只管理 `versions/<id>/mods` 顶层的 `.jar` 与 `.jar.disabled`；不读取 mod 元数据（名称取自文件名）、不做依赖/版本兼容检查；不管理共享模式根目录 `mods`；同名 `.jar` 与 `.jar.disabled` 并存时启用/禁用会报冲突需手动处理；删除不可恢复、无备份；禁用状态依赖加载器忽略 `.disabled`；只按本启动器当前会话的运行状态拒绝操作；Modrinth 搜索与安装已实现（见 7.15）；CurseForge 浏览/下载与 Mod 更新尚未实现。
19. **NeoForge 安装范围**：只从 ForgeCDN 获取元数据、安装器与安装器内嵌清单中的库，无其它镜像回退；安装器内嵌清单之外若还有动态下载的库，在 `maven.neoforged.net` 不可达时仍可能失败；预取 56 个库（约 19 MB）后才运行安装器，安装器日志 `neoforge-<版本>-installer.jar.log` 留在游戏根目录；版本前缀映射对 1.20.x 等旧版仅由单元测试覆盖，未真机安装；不提供自定义版本名；已存在且为 NeoForge 实例时只补全；失败无回滚。
20. **按版本启动设置范围**：只覆盖内存/窗口/GC/额外 JVM 参数/全屏五组选项且整组保存；Java、下载源、版本隔离、玩家名与启动前行为仍为全局；没有“另存为全局”或配置档案（profile）切换；覆盖存于 `<config>/version-launch-options.json`，文件损坏按“没有覆盖”处理、无效条目加载时忽略、下一次保存会丢弃无效条目；删除版本时清理覆盖失败只记日志；游戏运行中保存只对下次启动生效；未保存修改在切换版本、关闭面板或启动时丢弃。
21. **全屏启动范围**：全屏经 `GameArguments.AdvanceArguments` 追加 `--fullscreen`，仅当版本解析出的 `AvailableGameArguments` 含 `has_custom_resolution` 时生效（旧版/自定义版本不生效）；全屏时忽略窗口宽高且不传 `--width/--height`；只实测 Windows 原版 1.21.8（整屏 1366×768）；不处理多显示器、显示模式切换与全屏分辨率选择；全屏下仍可正常优雅关闭并上报退出码。
22. **启动前自动补全范围**：默认关闭、全局开关（不按版本）；仅在点击「启动游戏」时触发，不后台/定时运行，也不在启动失败后自动重试；只自动补全预检 `CanRepair` 的错误，不修复版本 JSON、旧版 virtual assets、logging 配置、存档与 mods；不提供单独的取消按钮；不改变后端启动前复检；不写按版本覆盖文件；仅原版 1.21.8 做真实 E2E，失败路径由单元测试覆盖。
23. **Modrinth 搜索与安装范围**：只支持 Fabric/Quilt/Forge/NeoForge 且按实例声明加载器精确匹配（Quilt 不回退 Fabric）；搜索只取前 8 项，无分页/排序/分类/图标/项目页；根 mod 默认安装最新兼容版（release 优先，否则首个兼容；历史版本选择见 7.17；重复 mod 检测与清理见 7.18；缺失依赖检查与补装见 7.19），不提供卸载、同一 mod 多版本自动冲突处理；更新检查只针对已启用 `.jar` 的 SHA1（`.jar.disabled` 不检查），不读 jar 元数据，未知/自编译 jar 不列出，已最新只计入识别；每批 64 个哈希、逐请求 30 秒、无重试/缓存；同一 mod 多个旧版本各自列出，更新只处理单个文件：同名覆盖/异名写入后删旧、新文件已存在且 SHA1 一致只删旧、同名不同拒绝、当前文件或最新版本变化需重查、下载/SHA1 失败保留旧文件、异名删旧失败尝试回滚新文件；不自动安装新版本依赖、不批量更新、无自动检查/忽略版本；不读取 jar 元数据或判断实际运行兼容性（除声明的 loader/game_versions 外）。依赖自动安装仅处理 `required`：pinned `version_id` 优先、不可用回退最新兼容；optional/embedded/incompatible 忽略；上限 16 个/8 层；先依赖后根；解析失败不改动 mods 目录；依赖失败不安装根（已存在根保留），根失败时已装依赖保留并由 UI 刷新；只比较同名文件，已装同一 mod 的其他版本（文件名不同）会与新文件共存，不自动停用/删除、不解决依赖间版本冲突、无事务回滚。只下载主文件，只写 `versions/<id>/mods`，不写共享根 `mods`；同名同 SHA1 跳过、不同拒绝覆盖；只校验 HTTPS/大小/SHA1；无镜像/离线缓存/断点续传/进度百分比；API 限流或网络失败只提示不重试；逐请求超时（30/30/30/180 秒）无总超时；新装 `.jar` 为启用状态，不处理 `.jar.disabled`；真实 E2E 仅 Windows 上 Fabric 0.20.1 + MC 1.21.8：Sodium 0.7.3 单独安装，Iris（pinned Sodium 0.7.2）与 Mod Menu（Fabric API、Text Placeholder API）的依赖自动安装，Sodium 0.7.2 → 0.7.3 的更新检查与安全替换，Sodium 历史版本列表（4 个兼容版本）与安装 0.7.2 后随游戏加载（未安装 0.7.3），以及同时启用 Sodium 0.7.2 + 0.7.3 时检测 1 组重复、确认删除 0.7.2 后仅加载 0.7.3，以及缺失依赖检查与补装（Iris 缺 Sodium → 补装 pinned 0.7.2 后 Iris + Sodium 0.7.2 随游戏加载）；其它加载器/版本/依赖组合与失败路径由单元测试覆盖；CurseForge 未支持。
24. **外置登录范围**：只支持第三方 Yggdrasil + authlib-injector；不含微软 OAuth、多账号、令牌持久化/刷新或系统凭据库。登录与启动各认证一次，要求服务器返回 `selectedProfile`；认证服务器必须是 API 根地址并使用 HTTPS（回环 HTTP 例外），不检查服务器证书固定/可信度。authlib-injector 只取官方 `latest.json` 的最新版本（失败回退 BMCLAPI），版本与下载源不可选；元数据不可达时即使有缓存也无法登录；不启用 profile key / 聊天签名；不保证兼容所有服务器与 Minecraft 版本。Agent 路径允许空格（引号包裹，但真实 E2E 路径不含空格，空格处理仅由单元测试/参数构造覆盖），拒绝引号、等号与控制字符；`-Dauthlibinjector.noLogFile` 关闭 Agent 日志文件，但 authlib 控制台日志仍会进入启动日志。密码、令牌、登录状态仅在内存，重启需重登；设置中仍会保存服务器与邮箱。真实第三方服务器未验证（仅本地 mock Yggdrasil）；authlib-injector 为 AGPL-3.0 附 Java Agent 例外，不随应用分发。
25. **Modrinth 整合包导入范围**：只支持 Modrinth `.mrpack`（formatVersion 1、game = minecraft、唯一受支持加载器），只做客户端导入；不支持 CurseForge/其它格式、导出、升级/更新语义（重新导入只补全/替换/覆盖，不删除整合包已移除或实例原有文件）、可选文件勾选（required+optional 全装）、包外依赖安装或执行整合包脚本；Fabric/Quilt 可自定义实例名（默认“整合包名 版本”），Forge/NeoForge 固定为官方安装器版本名；只接受 HTTPS URL（最多 8 个顺序回退、单请求 180 秒超时），无镜像/代理/字节级进度/取消按钮/断点续传；上限 `.mrpack` 512 MB、索引 8 MB、zip 条目 6000、单文件 512 MB、总计 4 GB、2000 个文件、overrides 单文件 256 MB/总计 512 MB/2000 个；失败保留已完成文件与部分计数，重试跳过已校验文件，不回滚已安装 MC/加载器/已写文件；不修改系统 Java 或其它实例。真实 E2E 仅 Windows + Fabulously Optimized 6.5.0（Fabric 1.21.1 + 0.19.3）；Quilt/Forge/NeoForge 整合包、固定实例名与失败路径由单元测试覆盖。
26. **Modrinth 历史版本选择范围**：只列出当前加载器与 Minecraft 版本兼容且主文件合法的版本，最多 10 项、按 API 顺序（通常发布时间倒序），不按 release/beta/alpha 筛选，不做版本搜索/分页/加载更多；只安装所选版本的主文件及其必需依赖，依赖规则与最新版一致（pinned 优先/回退最新兼容、可选/嵌入/不兼容忽略、16 个/8 层、先依赖后根）；不安装最新版、不删除其它版本、不处理同一 mod 多版本冲突或依赖间版本冲突；安装历史版本不会把搜索结果标记为「已安装最新版」，之后更新检查仍按 SHA1 列出旧文件；版本列表加载失败只在对应结果内显示并可重试；切换项目、重新搜索、关闭面板或切换版本会收起并丢弃过期结果；一次只展开一个项目；不提供取消安装/字节级进度。真实 E2E 仅 Windows 上 Fabric 1.21.8 + Sodium（4 个兼容版本、安装 0.7.2、退出码 0）；其它加载器/版本、依赖与失败路径由单元测试覆盖。
27. **Modrinth 重复 mod 检测与清理范围**：只检测 `versions/<id>/mods` 顶层已启用 `.jar`（忽略 `.jar.disabled`、其它扩展名与子目录）；以 SHA1 经 `POST /v2/version_files` 识别 Modrinth 项目，不读取 jar 元数据，未识别 jar 不参与；只把同一 `project_id` 对应 ≥2 个文件的组列为重复（同一 SHA1 多文件名全部列出）；不判断加载器/Minecraft 兼容性、不区分版本类型；每批 64 个哈希、30 秒超时、无重试/缓存；项目标题失败回退项目 ID；检测只读、不自动删除/不批量清理/不处理与其它项目冲突；删除逐个内联确认、只删所选文件、不强制保留最新；修改 mod（启用/禁用、删除、安装、更新）或切换版本/关闭面板后清理过期结果；真实 E2E 仅 Windows 上 Fabric 1.21.8 + Sodium 0.7.2/0.7.3；其它加载器、版本、文件组合与失败路径由单元测试覆盖。
28. **Modrinth 缺失依赖检查与补装范围**：只检查 `versions/<id>/mods` 顶层已启用 `.jar`（忽略 `.jar.disabled`、其它扩展名与子目录）；以 SHA1 经 `POST /v2/version_files` 识别 Modrinth 项目/版本并读取版本声明的 `required` 依赖，不读取 jar 元数据，未识别 jar 无法参与检查；忽略 optional/embedded/incompatible、自身依赖与无有效项目 ID 的依赖条目；同一 `project_id` 已有任一已安装文件即视为已满足，不比较依赖版本、不判断兼容性；多个依赖方指定不同固定版本时不固定版本（安装取最新兼容）；每批 64 个 SHA1、30 秒超时、无重试/缓存；项目标题失败回退项目 ID；检测只读、不自动补装/不批量补装；补装优先固定版本（不存在、不兼容或不属于该项目时回退最新兼容），并递归安装必需依赖（规则同安装最新版：pinned 优先/回退、可选忽略、16 个/8 层、同名同 SHA1 跳过、不同拒绝覆盖）；只写所选依赖及其必需依赖，不删除其它文件、不处理冲突；真实 E2E 仅 Windows 上 Fabric 1.21.8 + Iris 1.9.6 + Sodium 0.7.2；其它加载器、版本、依赖组合与失败路径由单元测试覆盖。
29. **实例备份与恢复范围**：备份只打包 `versions/<id>` 的全部普通文件（不含 libraries/assets、其它版本、共享根 mods），不跟随链接；写入 `<游戏目录>/backups/<id>-<yyyyMMdd-HHmmss>[-N].zip`（`.part` 写完后移动，不覆盖）；上限 20000 文件、单文件 2 GB、总计 8 GB；不提供取消/进度/暂停、增量/加密/压缩级别/云同步与自动清理旧备份。恢复只接受绝对路径 `.zip`（≤4 GB），解压前完整校验单一根目录、路径安全、符号链接、重复路径、版本 JSON（≤8 MB、JSON 对象）与上限；目标版本名默认 `<原名>-restored` 或输入值（须为安全版本名、非 Windows 保留名），目标已存在时拒绝、不覆盖；只新建目标目录，版本 JSON 改名并改写 id（其余字段与文件内容保留），不改其它版本/profile/共享目录；解压失败尽力删除目标目录；不校验版本 JSON 内部库/资源完整性（启动前预检仍会检查），不处理备份内绝对路径配置；备份列表只列 `backups/` 顶层 zip，读取失败显示卡片内错误、不阻断版本列表；真实 E2E 仅 Windows 上 Fabric 1.21.8 + Iris 1.9.6 + Sodium 0.7.2 + 配置标记文件；其它加载器、版本与失败路径由单元测试覆盖。

以上内容在 [roadmap.md](roadmap.md) 中按阶段展开。
