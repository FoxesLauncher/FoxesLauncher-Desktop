# 路线图

> 更新日期：2027-01-02
> 状态：阶段 0 骨架完成；自动版本隔离、加载器识别、启动前检查、启动前自动补全、原版版本安装、按需资源补全、Fabric/Quilt/Forge/NeoForge 加载器安装、实例管理（mod 数量/打开目录/删除/Mod 管理/Modrinth 搜索与安装/更新检查与安全更新）、账号（离线 / 外置 Yggdrasil 登录）、启动选项（窗口分辨率/GC/额外 JVM 参数/全屏，含首页按版本覆盖）、与 Java 运行时下载（Minecraft 官方）已实现；Windows 已用真实 Fabric 模组实例、全新安装的原版 1.21.8、自建 Fabric 实例（含 4 个 mod，验证 Mod 禁用/删除/再启用）、Forge 58.1.26 实例、Quilt 0.30.2 实例、NeoForge 21.8.57 实例、实例操作夹具、自定义启动选项（全局与按版本覆盖，含重启保留、恢复全局、命令行与窗口尺寸核对）与全屏启动（全局与按版本覆盖：`--fullscreen`、无窗口宽高、整屏 1366×768）、启动前自动补全（删除 lwjgl 运行库后点启动自动只补 1 个文件并启动）、下载的官方 Java 21 运行时、Modrinth 搜索/安装与必需依赖（Fabric 1.21.8：Sodium 0.7.3 单独安装；Iris 自动安装 pinned Sodium 0.7.2，Mod Menu 自动安装 Fabric API 与 Text Placeholder API，并随游戏加载）、Modrinth 更新检查与安全更新（Fabric 1.21.8：Sodium 0.7.2 → 0.7.3，旧文件移除、新文件 SHA1/大小与 Modrinth 一致并随游戏加载、再次检查无更新）与外置登录（本地 mock Yggdrasil + 真实 authlib-injector 1.2.8：错误密码被拒、登录/缓存、重启后需重新登录、游戏以 AuthProbe 启动并退出码 0、退出登录后禁用启动）验证；三平台 CI 已通过（2027-01-02，747 项测试）。微软账号、OptiFine/LiteLoader、后台自动修复与 Linux/macOS 真机游戏启动待后续阶段。

技术选型已确定：**.NET 10 / C# / Avalonia 12 / ProjBobcat 2.1.2**，采用 Core / Platform / Backend / Desktop 分层。总规划见团队规划文档；本文件记录本仓库的实际进度与下一步。

## 阶段 0：骨架与验证（当前）

| 事项 | 状态 | 说明 |
| --- | --- | --- |
| 新建独立仓库，`main` 分支 | ✅ | 不迁移旧 PCL fork 的代码与资源 |
| 解决方案、分层项目、集中包版本管理、统一构建属性 | ✅ | `FoxesLauncher.Desktop.slnx`、`Directory.*.props`、`global.json` |
| Avalonia 12 外壳、暖色主题、侧边栏导航与四页面 | ✅ | 首页 / 游戏版本 / 安装版本 / 设置；Fluent 2 + 自定义按钮/导航主题；图标为 Lucide + 原创狐狸标志 |
| 组合根、DI、Serilog、设置持久化与校验 | ✅ | `HostApplicationBuilder`、`JsonSettingsService`、便携模式 |
| 接入 ProjBobcat：扫描本地版本 | ✅ | 原版/Forge/NeoForge/Fabric/Quilt/OptiFine/LiteLoader 识别、损坏版本标记 |
| 接入 ProjBobcat：离线启动、日志、退出状态 | ✅（合成验证） | 使用合成版本目录 + 模拟 Java 运行时验证了成功、失败、日志与状态恢复 |
| 747 项自动化测试 | ✅ | Core 268 / Platform 36 / Backend 290 / Desktop 153；含快速退出竞态、旧设置迁移、隔离策略、按版本启动选项校验与 JSON 持久化（往返/损坏/非法项忽略/删除/大小写无关、全屏字段）、启动前检查、启动前自动补全（设置字段往返、默认禁用、开启后可启动提示、自动补全再启动、无需补全直接启动、补全失败/补全后仍失败/预检变为不可补全不启动）、原版安装与资源补全、Fabric 安装（HTTP 桩）、Quilt 安装（Meta v3 稳定版排序与推断、profile 保真、幂等、目录保护、镜像库）、Forge 安装（元数据、Java 选择、launcher_profiles、安装器 SHA1、假安装器成功/失败、镜像、幂等、目录保护）、NeoForge 安装（ForgeCDN 版本列表过滤/稳定版优先/旧版前缀映射、安装器 zip 内嵌依赖预取与 SHA1、已有效跳过、目录保护/幂等/失败路径）、Modrinth 搜索与安装（搜索 facets/解析/截断、加载器映射、版本与 loader/game_versions 筛选、release 优先、主文件、下载 SHA1/大小校验、同名一致跳过与不同拒绝覆盖、文件名/项目 ID/版本目录/链接与越界防护、HTTP 404/500/坏 JSON、临时文件清理；必需依赖：required 递归与传递顺序、pinned version_id 优先与回退、optional/embedded/incompatible 忽略、循环/重复去重、依赖冲突/已存在/根已存在、依赖失败与根失败、标题回退、依赖数量/层级上限、非法依赖 ID）、Modrinth 更新检查与安全更新（Backend：SHA1 批量查询/过滤已最新/忽略 .jar.disabled 与未知哈希/64 个一批/HTTP 失败、同项目两个旧版本分别列出、异名替换并移除旧文件/同名覆盖/新文件已存在仅移除旧文件/同名冲突拒绝/当前文件变化拒绝/最新版本变化需重查/已是最新拒绝/下载与 SHA1 失败保留旧文件/不装新版本依赖/非法文件名与校验信息/加载器拒绝；Desktop：检查列表与计数/无更新/失败与异常/按钮禁用与互斥/关闭面板丢弃过期结果/更新刷新与已更新状态/新文件已存在/失败重试/游戏运行中拒绝/启停 mod 清理更新列表/切换版本清理）、外置登录（地址/邮箱/密码规则与设置校验、Yggdrasil 认证与错误映射、缺少 selectedProfile、authlib-injector 元数据/镜像回退/下载/SHA256/缓存与损坏替换、会话匹配与退出、Agent 参数引号与路径防护、未登录启动快速失败、设置页登录/退出/保存与首页就绪拦截）、Java 运行时下载（官方清单解析、逐文件 SHA1、清单哈希、路径越界防护、清理与探测、托管运行时扫描）、启动选项校验与 GameArguments 映射（窗口/GC/额外 JVM 参数、全屏与 AdvanceArguments）、实例统计与安全删除、mod 列表/启用禁用/删除（纯文件名与重复冲突、路径越界、内容保留）、预检/补全/Fabric/Quilt/Forge/NeoForge/Java 下载/实例/Mod 管理/Modrinth 搜索与安装（含依赖）/外置登录/启动选项 UI 流程回归、首页按版本启动设置（面板/保存/校验/恢复全局/启动生效/切换版本/删除清理/加载失败/全屏覆盖、全局全屏预填与覆盖优先）、启动前自动补全覆盖与 Java 下载迟到进度回归 |
| 自动版本隔离 | ✅ | `VersionIsolationMode`：自动（按实例数据标记）/ 始终隔离 / 始终共享；旧 `enableVersionIsolation` 设置自动迁移；首页显示实际启动目录 |
| 加载器识别改进 | ✅ | 同时依据版本目录名、`inheritsFrom`、`mainClass` 与 `libraries`；自包含 Fabric 实例 `EndlessMC` 正确显示为 Fabric |
| 启动前检查与首页预检 | ✅ | 检查客户端 jar、ProjBobcat `ResolveGame` 解析后的运行库/本地库与资源索引；缺文件阻断并给出中文错误；首页选中版本后即展示结果，阻断错误时默认禁用启动并提供「补全资源」；开启启动前自动补全后，可补全错误不再禁用启动并显示会先补全再启动的提示；资源索引缺失与隔离配置问题仅警告 |
| 原版版本安装与下载源 | ✅ | 「安装版本」页从版本清单安装原版：版本 JSON、客户端 jar、运行库、本地库、资源索引与资源对象；设置中可选 Mojang 官方源或 BMCLAPI 镜像，镜像失败按文件回退官方；已存在且校验通过的文件跳过 |
| 按需资源补全 | ✅ | 首页「补全资源」只下载缺失或 SHA1 校验失败的文件；临时文件 + SHA1 校验 + 原子移动；8 路并发；小文件 30 秒/大文件 120 秒超时并快速回退；不后台自动修复 |
| 启动前自动补全 | ✅ | 设置页「启动前检查」开关（`autoRepairBeforeLaunch`，默认关闭）；开启且预检可补全时首页允许启动并在预检卡片/状态栏提示；启动时重新预检 → 自动补全（只补缺失/校验失败，复用进度/日志/镜像回退）→ 再预检 → 通过后启动；补全失败、补全后仍缺文件或不可补全时不启动；手动「补全资源」保持可用；E2E 删除 lwjgl 运行库后自动只补 1 个文件并启动、退出码 0 |
| Fabric 加载器安装 | ✅ | 安装页为已安装的原版安装 Fabric：官方 Meta 版本列表与 profile JSON（仅改写 id，保留 `arguments.jvm`），目录冲突保护、不覆盖已有实例；Fabric 库随下载源走官方/BMCLAPI；E2E 启动加载 50 个 mod（含 Fabric API 模块） |
| Quilt 加载器安装 | ✅ | 安装页为已安装的原版安装 Quilt：官方 Meta v3 版本列表（无 stable 标记，服务按版本号自然排序、稳定版优先并推断稳定版；1.21.8 共 313 个版本，默认 0.30.2）与 profile JSON（仅改写 id，保留 `arguments.jvm`）；目录冲突保护、不覆盖非 Quilt 实例；Quilt/Fabric 库随下载源走官方/BMCLAPI；E2E 启动 Quilt Loader 0.30.2 到标题画面 |
| Forge 加载器安装 | ✅ | 安装页为已安装的原版安装 Forge：官方 Maven 元数据（失败回退 BMCLAPI）列出 35 个版本（默认最新 58.1.26）；运行官方安装器 `--installClient` 并自动选择满足要求的 Java；缺失 `launcher_profiles.json` 时创建最小档案、损坏时拒绝运行；安装器下载尽量校验 SHA1；目标目录为已有 Forge 实例时只补全，否则拒绝覆盖 |
| NeoForge 加载器安装 | ✅ | 安装页为已安装的原版安装 NeoForge：ForgeCDN 的版本元数据（1.21.8 → `21.8.*`，共 56 个，稳定版优先，默认 21.8.57）与官方安装器；本机 `maven.neoforged.net` 不可达，因此读取安装器内嵌 `install_profile.json`/`version.json`，按 SHA1/大小从 ForgeCDN 预取 56 个库（约 19 MB）后再运行 `--installClient`；目标固定 `neoforge-<版本>`，缺失 `launcher_profiles.json` 时创建、损坏时拒绝；已有 NeoForge 实例只补全、否则拒绝覆盖；1.21.8 + 21.8.57 真实安装并启动 E2E 通过 |
| 实例管理 | ✅ | 首页显示启用 mod 数量（`mods/*.jar`）；「打开实例目录」在系统文件管理器打开版本目录；「删除版本」需内联二次确认，仅删除 `versions/<id>` 直接子目录（拒绝链接、游戏运行中禁用），不影响其它版本与 assets、不清理 profile |
| Mod 管理 | ✅ | 首页「管理 mod」列出 `versions/<id>/mods` 顶层的 `.jar` 与 `.jar.disabled`（展示名/大小/状态）；启用/禁用通过重命名互换（禁用为 `.jar.disabled`）；删除需行内二次确认；「打开 mods 目录」（缺失时创建）；拒绝路径越界、链接形式的 mods 目录与目标文件已存在，游戏运行中不改动；E2E 禁用 Sodium、删除 Lithium 后 Fabric 加载数 50→48 且加载列表不再含两者，再启用 Sodium 恢复 |
| Modrinth 搜索与安装 | ✅ | 首页 Mod 面板内按当前实例的加载器与 Minecraft 版本搜索 Modrinth（相关度前 8 项，标题/简介/作者/下载数）；「安装最新版」取最新兼容 `release`（否则首个兼容版本）的主文件，并递归安装所选版本声明的必需依赖（优先依赖指定的 `version_id`，不可用时回退最新兼容版本；忽略 optional/embedded/incompatible；最多 16 个依赖、8 层；传递依赖在前、直接依赖在后，根 mod 最后安装）；所有文件校验大小与 SHA1 后写入 `versions/<id>/mods`；同名同 SHA1 跳过、不同拒绝覆盖；依赖失败不安装根 mod，根失败时已装依赖保留；拒绝链接/越界与不安全文件名；仅支持 Fabric/Quilt/Forge/NeoForge，不读 jar 元数据、不检测同一 mod 的其他版本冲突；E2E：Sodium 0.7.3 单独安装；Iris 自动安装 pinned Sodium 0.7.2；Mod Menu 自动安装 Fabric API 与 Text Placeholder API；5 个 jar 大小/SHA1 与 Modrinth 一致，`Loading 54 mods:` 含全部并退出码 0 |
| Modrinth 更新检查与安全更新 | ✅ | 首页「管理 mod」内「检查 Modrinth 更新」扫描已启用 `.jar` 的 SHA1，批量调用 `/v2/version_files/update`（带加载器与 MC 版本），只列出最新主文件 SHA1 不同的项并批量取项目标题（失败回退项目 ID）；忽略 `.jar.disabled`、其它扩展名与未识别 jar。界面显示检查数量/更新列表/错误；「更新」重查当前文件与最新版本：异名先写新文件再删旧文件、同名原地覆盖、新文件已存在则只删旧文件、同名不同拒绝；当前文件变化/最新版本变化拒绝并要求重查；下载或 SHA1 失败保留旧文件；异名删旧失败尝试回滚新文件；更新不自动装新版本依赖。E2E：Fabric 1.21.8，Sodium 0.7.2 → 0.7.3，旧文件移除，新文件 1,621,285 字节/SHA1 `c9ed2b00385ea191e81ea4da51c008755fe90a26`，`Loading 12 mods:` 含 `- sodium 0.7.3+mc1.21.8`、退出码 0，再次检查无更新 |
| 外置登录（Yggdrasil / authlib-injector） | ✅ | 设置页「账号」支持离线/外置登录：填写 Yggdrasil API 根地址、邮箱/用户名与密码，点击「登录并准备」验证凭据（要求 `selectedProfile`）并下载/校验 authlib-injector（官方 `latest.json`，失败回退 BMCLAPI，SHA256，缓存 `data/authlib-injector`）。密码、令牌与登录状态只在内存，不写 settings/日志，重启需重登；启动时由 `YggdrasilAuthenticator` 再次认证并注入 `-javaagent` 与 `-Dauthlibinjector.noLogFile`；未登录/信息变更时首页禁用启动并提示。E2E：本地 mock Yggdrasil + 真实 authlib-injector 1.2.8 + 原版 1.21.8，错误密码被拒、重启后未登录、重新登录后游戏以 `AuthProbe` 启动（`Setting user: AuthProbe`）、退出码 0、退出登录后禁用启动；真实第三方服务器未验证 |
| 启动选项 | ✅ | 设置页可设窗口宽高（0 表示游戏默认，640×360–7680×4320）、GC（G1 / ZGC / Parallel / Serial / 不指定）与额外 JVM 参数（空格分隔，≤32 项/512 字符，禁止 `-Xms/-Xmx/-cp/-classpath/-jar` 与引号/换行）；`GameLaunchOptionMapper` 映射为 ProjBobcat `GameArguments`，首页日志只显示内存/GC/窗口/参数数量摘要；支持全屏（`AdvanceArguments = "--fullscreen"`，全屏时忽略窗口宽高且不传 `--width/--height`）；按版本覆盖见下行 |
| 按版本启动设置 | ✅ | 首页「启动设置」为当前版本覆盖内存/窗口/GC/额外 JVM 参数/全屏，保存到配置目录 `version-launch-options.json`（临时文件 + 原子替换）；快速启动卡片摘要显示“跟随全局/按版本覆盖”；「恢复全局」删除覆盖；删除版本时清理覆盖；损坏/无效条目按无覆盖处理；Java、下载源、隔离与玩家名仍为全局；E2E 验证重启保留与命令行/窗口尺寸 |
| Java 运行时下载 | ✅ | 设置页按主版本（8 / 17 / 21 / 25）从 Mojang 官方运行时清单下载（8→jre-legacy、17→java-runtime-gamma、21→java-runtime-delta、25→java-runtime-epsilon）到数据目录 `java/<component>`；逐文件 SHA1、清单哈希与路径越界防护，8 路并发；替换同组件旧目录，探测验证后填入 Java 路径；Java 发现优先扫描数据目录。Windows 真机验证通过，Linux/macOS 未真机验证 |
| GitHub Actions 三平台构建、测试、发布 | ✅ | 见 [CI 工作流](https://github.com/FoxesLauncher/FoxesLauncher-Desktop/actions/workflows/ci.yml)：win-x64 / linux-x64 / osx-arm64 全部通过，并上传 3 个自包含构建 artifact（macOS 在 `macos-15-intel` runner 上构建/测试并交叉发布 `osx-arm64` 产物） |
| 真实游戏启动验证（Windows 本机 + 真实模组实例） | ✅ | `EndlessMC`（Fabric 1.21.8，53 个 mod jar）的临时副本在默认“自动”隔离下启动：Fabric Loader 0.20.1、加载 148 个 mod、进入标题画面、退出码 0；真实 `D:\PCL2\.minecraft` 未被写入 |
| 真实安装 → 预检 → 补全 → 启动 E2E（Windows） | ✅ | 全新目录通过安装页（BMCLAPI）安装原版 1.21.8：4359 个文件、约 530 MB、约 46 秒；删除一个 lwjgl 运行库后预检阻断并只补全该文件；启动到标题画面，退出码 0；测试目录已清理 |
| Fabric 安装与 mod 加载 E2E（Windows） | ✅ | 同一环境安装 Fabric 0.20.1（8 个文件、约 4.7 MB；4357 个已有文件跳过）；版本 JSON 保留官方 JVM 参数；放入 4 个 mod 后自动隔离启动，日志显示 `Loading 50 mods:`，进入标题画面、退出码 0；原版目录未被修改 |
| 启动前自动补全 E2E（Windows） | ✅ | 全新夹具安装原版 1.21.8；删除 `lwjgl-3.3.3.jar`（785,029 字节，SHA1 `29589B5F87ED335A6C7E7EE6A5775F81F97ECB84`）并刷新首页：默认自动补全关闭 → 预检 1 个问题、启动禁用、可手动补全。设置页勾选「启动前自动补全缺失或损坏的资源」并保存（`autoRepairBeforeLaunch: true`），回首页显示“已开启启动前自动补全…”提示与“先补全再启动”状态、启动按钮可用；点击启动后自动只补 1 个文件（785,029 字节、跳过 4357 个已有文件），SHA1 与删除前一致；日志含“启动前检查发现缺少运行文件，已开启自动补全：先补全资源，再启动游戏。”、“启动前自动补全 1.21.8 的缺失资源…”、“资源补全完成：新增 1 个文件，跳过 4357 个已有文件。”、“资源已自动补全，正在启动游戏…”，游戏进入 `Minecraft 1.21.8` 标题画面，优雅关闭退出码 0，首页恢复“启动前检查通过”；夹具已清理 |
| Forge 安装与启动 E2E（Windows） | ✅ | 同一全新目录经安装页安装 Forge 58.1.26：自动选 Java 21，官方安装器写入版本 JSON（25,344 字节），补全新增 0 个文件、跳过 4395 个；首页显示 Forge、预检通过，启动 `Minecraft* Forge 1.21.8`（ModLauncher 10.2.4、`--launchTarget forge_client`）到标题画面，退出码 0；夹具已清理 |
| NeoForge 安装与启动 E2E（Windows） | ✅ | 全新夹具经安装页（BMCLAPI）安装原版 1.21.8 后，NeoForge 区列出 56 个版本并默认选中 21.8.57；点击安装后从 ForgeCDN 预取 56 个库（约 19 MB，SHA1/大小校验）并运行官方安装器，约 33 秒完成，生成 `versions/neoforge-21.8.57/neoforge-21.8.57.json`（`mainClass = cpw.mods.bootstraplauncher.BootstrapLauncher`，43 个库），补全新增 0 个文件、跳过 4389 个已有文件；首页显示 NeoForge、需要 Java 21、预检通过，启动后窗口标题 `Minecraft NeoForge* 1.21.8`，日志显示 ModLauncher 9.0、`Launching target 'neoforgeclient'` 与 `NeoForge mod loading, version 21.8.57, for MC 1.21.8`，进入标题画面后退出码 0；安装器日志 `neoforge-21.8.57-installer.jar.log` 留在游戏根目录；夹具已清理 |
| Quilt 安装与启动 E2E（Windows） | ✅ | 全新夹具经安装页安装原版 1.21.8 后，安装页 Quilt 区列出 313 个版本并默认选中 0.30.2（稳定版）；补全新增 11 个文件（7,043,318 字节）、跳过 4357 个已有文件；版本 JSON 的 `mainClass` 为 `org.quiltmc.loader.impl.launch.knot.KnotClient`、保留 2 个官方 JVM 参数。首页显示 Quilt、预检通过，启动后日志显示 `Loading Minecraft 1.21.8 with Quilt Loader 0.30.2` 与 `Loading 4 mods:`，进入 `Minecraft* 1.21.8` 标题画面后退出码 0；原版目录未被修改，夹具已清理 |
| 全屏启动 E2E（Windows） | ✅ | 全新夹具安装原版 1.21.8；首页「启动设置」勾选全屏并保存（窗口字段仍为 1024×576）：覆盖文件 `launchFullscreen: true`、摘要“按版本覆盖 · … 窗口 全屏 …”；启动命令行含 `--fullscreen`、不含 `--width/--height`，窗口外框整屏 1366×768，进入标题画面后退出码 0。恢复全局 → 覆盖为空、摘要“跟随全局 · … 窗口 游戏默认”；设置页勾选全屏并保存（`settings.json` 的 `launchFullscreen: true`），首页摘要“跟随全局 · … 窗口 全屏 …”，再启动命令行同样含 `--fullscreen`、无窗口宽高，窗口 1366×768，退出码 0；夹具已清理 |
| 实例操作 E2E（Windows） | ✅ | 2 个版本 + 3 个 mod 的临时夹具：首页显示 `mods：3 个`；打开实例目录实际呼出资源管理器；删除可取消，确认后仅目标版本（含 mods/saves/config）被删除，同级版本与 assets 保留；首页切换到剩余版本并提示成功 |
| Mod 管理 E2E（Windows） | ✅ | 全新夹具安装原版 1.21.8 + Fabric 0.20.1，只读复制 EndlessMC 的 4 个 mod（Fabric API、Sodium、Lithium、FerriteCore）：首页 `mods：4 个`，基线启动 `Loading 50 mods:`、退出码 0。面板中禁用 Sodium → 文件重命名为 `.jar.disabled`、首页 `mods：3 个`、面板“4 个 mod：3 已启用，1 已禁用”；删除 Lithium（行内确认）→ 面板“3 个 mod：2 已启用，1 已禁用”、首页 `mods：2 个`。再次启动 `Loading 48 mods:`，顶层加载列表为 fabric-api、fabricloader、ferritecore、java、minecraft，无 sodium/lithium，退出码 0。再启用 Sodium → `.jar` 恢复、面板“3 个 mod：3 已启用，0 已禁用”、首页 `mods：3 个`；EndlessMC 仍为 53 个 jar，夹具已清理 |
| Modrinth 搜索与安装 E2E（Windows） | ✅ | 全新夹具 `D:\FoxesModrinthE2E`（`FOXESLAUNCHER_HOME` 便携模式，实际游戏目录为便携默认 `home\.minecraft`）经安装页（BMCLAPI）安装原版 1.21.8 + Fabric 0.20.1；首页选 `1.21.8-fabric-0.20.1 · Fabric`，Mod 面板显示「从 Modrinth 安装 mod」与筛选“Fabric · Minecraft 1.21.8；安装到 versions/1.21.8-fabric-0.20.1/mods”。搜索 `sodium` 返回 8 项（Sodium 作者 jellysquid3、272,930,085 次下载）；点「安装最新版」下载 `sodium-fabric-0.7.3+mc1.21.8.jar`（1,621,285 字节，SHA1 `c9ed2b00385ea191e81ea4da51c008755fe90a26`，与 Modrinth 一致），面板“共 1 个 mod：1 个已启用，0 个已禁用。”、首页 `mods：1 个`、按钮「已安装」。启动后窗口 `Minecraft* 1.21.8`，游戏日志 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1`、`Loading 12 mods:` 含 `- sodium 0.7.3+mc1.21.8` 与 `Loaded configuration file for Sodium: 42 options available`，退出码 0；夹具已清理 |
| Modrinth 依赖自动安装 E2E（Windows） | ✅ | 全新夹具 `D:\FoxesModrinthDepsE2E`（便携模式，游戏目录 `D:\FoxesModrinthDepsE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8 + Fabric 0.20.1。搜索并安装 Iris Shaders：自动先安装 pinned `sodium-fabric-0.7.2+mc1.21.8.jar`（1,620,053 字节，SHA1 `ee58562bc918993d62ca457e46b2782fbdde3aaf`），再安装 `iris-fabric-1.9.6+mc1.21.8.jar`（2,742,813 字节，SHA1 `70fc97aa5eef2df2085a078ecb17d6bfce6756dd`）；消息列出必需依赖 Sodium、可选/嵌入依赖不自动安装。搜索并安装 Mod Menu 15.0.2（`modmenu-15.0.2.jar`，1,087,256 字节，SHA1 `25230ceed86d58915532d935bae6132364b530eb`）：自动安装 Text Placeholder API 2.7.2+1.21.8（`placeholder-api-2.7.2+1.21.8.jar`，263,060 字节，SHA1 `f538eec8d6ec2e1af3c9e8ee73e4a4787abcd9cc`）与 Fabric API 0.136.1+1.21.8（`fabric-api-0.136.1+1.21.8.jar`，2,269,700 字节，SHA1 `56a377bdbf4d83a90d6863ca91b4776f7f09a46b`）；5 个 jar 的 SHA1/大小均与 Modrinth 一致，面板“共 5 个 mod：5 个已启用，0 个已禁用。”、首页 `mods：5 个`、状态“已安装 mod：Mod Menu 15.0.2（含 2 个必需依赖）。”。启动游戏：`Loading Minecraft 1.21.8 with Fabric Loader 0.20.1`、`Loading 54 mods:` 含 fabric-api、iris、modmenu、placeholder-api、sodium 0.7.2，窗口 `Minecraft* 1.21.8`，优雅关闭退出码 0；夹具已清理 |
| Modrinth 更新检查 E2E（Windows） | ✅ | 全新夹具 `D:\FoxesUpdateE2E`（便携模式，游戏目录 `D:\FoxesUpdateE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8 + Fabric 0.20.1 后，把 Modrinth 的旧版 `sodium-fabric-0.7.2+mc1.21.8.jar`（1,620,053 字节，SHA1 `ee58562bc918993d62ca457e46b2782fbdde3aaf`）放入实例 mods。打开「管理 mod」点「检查更新」：显示“发现 1 个可用更新（已检查 1 个已启用 jar，识别 1 个 Modrinth mod）。”与“当前 sodium-fabric-0.7.2+mc1.21.8.jar → 最新 mc1.21.8-0.7.3-fabric（sodium-fabric-0.7.3+mc1.21.8.jar）”。点「更新」后提示“已更新 Sodium 至 mc1.21.8-0.7.3-fabric（sodium-fabric-0.7.3+mc1.21.8.jar，1.5 MB），旧文件 sodium-fabric-0.7.2+mc1.21.8.jar 已移除。”；目录只剩 `sodium-fabric-0.7.3+mc1.21.8.jar`（1,621,285 字节，SHA1 `c9ed2b00385ea191e81ea4da51c008755fe90a26`），面板“共 1 个 mod：1 个已启用，0 个已禁用。”、首页 `mods：1 个`。启动后 `Loading 12 mods:` 含 `- sodium 0.7.3+mc1.21.8`，窗口 `Minecraft* 1.21.8`，优雅关闭退出码 0；再次检查显示“未发现可用更新：已检查 1 个已启用 jar，识别 1 个 Modrinth mod。”且列表清空；夹具已清理 |
| 外置登录 E2E（Windows） | ✅ | 全新夹具 `D:\FoxesAuthE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesAuthE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8；使用本地 mock Yggdrasil（`http://127.0.0.1:18766`）与真实 authlib-injector 1.2.8。设置页选择外置登录并填 API 根地址、邮箱 `player@example.com`：错误密码 → mock 403，界面显示“外置登录失败：邮箱/用户名或密码错误，或该账号无权登录。”；正确密码 → 下载并校验 `authlib-injector-1.2.8.jar`（349,681 字节，SHA256 `9c7f4343e6c82034958ffb48c14a2cb0c85928be7283103ce17da00c6d5a7b10`），状态“已登录：AuthProbe。请点击「保存设置」…”，`settings.json` 写入 `accountMode: externalYggdrasil`、服务器与邮箱，未保存密码/令牌。重启启动器 → 首页“外置账号 · 未登录”、启动禁用；重新登录（复用缓存）→“返回首页即可启动”；启动后进程命令行含 `-Dauthlibinjector.noLogFile`、`-javaagent:"…authlib-injector-1.2.8.jar"=http://127.0.0.1:18766`、`--username AuthProbe`、`--uuid 11111111-2222-3333-4444-555555555555`、`--userType msa`；游戏日志 `Setting user: AuthProbe` 且 sessionHost/servicesHost 指向 authlib 本地代理，窗口 `Minecraft 1.21.8`，退出码 0；游戏目录无 `authlib-injector.log`，`home` 配置/日志扫描无测试密码或访问令牌；mock 记录登录与启动各认证一次、元数据与 profile 请求；退出登录后首页回到未登录且启动禁用；夹具/mock 已清理 |
| 启动选项 E2E（Windows） | ✅ | 全新夹具安装原版 1.21.8 后，在设置页填 960×540、ZGC、`-Dfile.encoding=UTF-8 -Dfoxes.e2e=launch-options` 并保存；先验证只填宽度并写 `-Xmx2G` 会被拒绝（中文错误、不写文件）。启动后进程命令行含 `-Xms1024m -Xmx2048m -XX:+UseZGC -Dfile.encoding=UTF-8 -Dfoxes.e2e=launch-options --width 960 --height 540`，游戏窗口外框 962×572（客户区 960×540），标题画面后优雅关闭退出码 0；夹具已清理 |
| 按版本启动设置 E2E（Windows） | ✅ | 全新夹具安装原版 1.21.8（全局 1024–2048 MB、默认窗口、G1）；首页摘要“跟随全局”；「启动设置」改 1536–2560 MB、1024×576、ParallelGC、`-Dfoxes.e2e=version-options` 保存 → `version-launch-options.json` 写入、`settings.json` 不变、摘要“按版本覆盖”、出现「恢复全局」；重启启动器后保留。启动命令行含 `-Xms1536m -Xmx2560m -XX:+UseParallelGC -Dfoxes.e2e=version-options --width 1024 --height 576`，窗口外框 1026×608（客户区 1024×576），进入标题画面后退出码 0。「恢复全局」后覆盖文件为 `{"versions": {}}`、字段回全局、摘要“跟随全局”；再启动仅 `-Xms1024m -Xmx2048m`、无 ParallelGC/额外参数/宽高，窗口 856×512，退出码 0；夹具已清理 |
| Java 运行时下载与启动 E2E（Windows） | ✅ | 全新夹具安装原版 1.21.8 后，在设置页选择「Java 21（推荐）」并点击「下载并安装 Java」：从 Mojang 清单下载 `java-runtime-delta`（402 个文件、100,488,844 字节，逐文件 SHA1 与清单 SHA1 校验），安装到 `data\java\java-runtime-delta`；`java.exe -version` 为 `openjdk version "21.0.13.1"`（Microsoft build）；探测列表首项显示 `Microsoft 21.0.13.1 (x64)`，界面自动填入路径；保存后启动原版 1.21.8，日志显示“使用 Java 21：…\data\java\java-runtime-delta\bin\java.exe”，进程 `ExecutablePath` 指向该下载的运行时；进入 `Minecraft 1.21.8` 窗口后优雅关闭退出码 0；夹具（含下载的运行时）已清理 |
| Linux / macOS 真机游戏启动 | ⏳ 待进行 | CI 已验证构建、747 项测试与自包含发布；尚未在真机上启动游戏 |

**阶段 0 出口标准**：Windows 真实启动（含现有 Fabric 模组实例、全新安装的原版、自建 Fabric 实例、Forge 实例、Quilt 实例、NeoForge 实例、自定义启动选项 960×540/ZGC/额外 JVM 参数、按版本启动设置（1536–2560 MB/1024×576/ParallelGC/额外 JVM 参数）、全屏启动（全局与按版本覆盖，`--fullscreen`、整屏 1366×768）、启动前自动补全（删除运行库后点启动自动只补 1 个文件并启动）、下载的官方 Java 21 运行时、Mod 管理（禁用/删除/再启用并重进游戏验证加载数）、Modrinth 搜索/安装与必需依赖（Fabric 1.21.8：Sodium 0.7.3；Iris 自动安装 pinned Sodium 0.7.2；Mod Menu 自动安装 Fabric API 与 Text Placeholder API，均随游戏加载）与外置登录（本地 mock Yggdrasil + 真实 authlib-injector 1.2.8 + 原版 1.21.8：错误密码被拒、重启后需重登、游戏以 AuthProbe 启动、退出码 0、退出登录后禁用启动））✅；三平台 CI ✅；Linux/macOS 真机启动仍待验证。已有版本 JSON 自带的加载器可随版本启动，无需额外注入；外置登录通过 authlib-injector Java Agent 注入认证；Fabric、Quilt、Forge 与 NeoForge 已可自行安装（Forge 与 NeoForge 走官方安装器；NeoForge 通过 ForgeCDN 镜像预取安装器内嵌依赖），OptiFine/LiteLoader 等其它加载器、后台自动修复与 Linux/macOS 真机验证留待后续阶段。

## 阶段 1：MVP 启动器

目标：普通玩家可以只用本启动器完成“安装原版 → 选 Java/内存 → 登录 → 启动 → 下载资源”的闭环。

- **资源补全与校验**：原版安装、按需补全（官方 / BMCLAPI、逐文件回退、SHA1 校验、预检提示 + 手动补全）与启动前自动补全（点击启动时自动补全可修复缺失）已实现；仍需覆盖旧版/整合包资源、后台自动修复、后台校验、下载测速与断点续传。
- **版本安装**：原版版本安装已完成（版本清单；默认只显示正式版，可搜索并显示快照与旧版本）；目前仅支持带 `downloads.client` 与 `assetIndex` 的现代版本；加载器安装已完成 Fabric、Quilt、Forge 与 NeoForge，OptiFine、LiteLoader 与整合包安装待后续。
- **Java 管理**：Minecraft 官方 Java 运行时下载（8 / 17 / 21 / 25，设置页手动触发，约 100 MB，逐文件 SHA1）已在阶段 0 完成并真机验证；后续在缺少合适 Java 时自动提示/一键下载、支持 Adoptium 等更多来源、Java 与 GC 兼容性提示、按版本要求强制/建议匹配，并继续优先使用系统已装的 Java。
- **账号**：离线模式与外置登录（Yggdrasil / authlib-injector）已在阶段 0 完成：设置页账号区域可切换离线/外置登录、登录并准备 authlib-injector、退出登录；密码/令牌/登录状态仅内存，首页未登录或信息变更时禁用启动。后续补微软 OAuth（设备码/浏览器）、多账号、凭据使用系统安全存储、刷新令牌持久化与完整审计日志脱敏。
- **启动设置**：游戏窗口分辨率、GC 选择、额外 JVM 参数与全屏启动（全局），以及首页按版本覆盖（内存/窗口/GC/额外 JVM 参数/全屏，含恢复全局与随版本删除清理）已在阶段 0 完成；后续补内存推荐（根据系统内存）、GC 与 Java 版本兼容性提示；版本隔离三态、自动判定与首页目录说明已在阶段 0 完成。
- **实例管理（基础）**：打开实例目录、显示 mod 数量、删除版本（带内联二次确认）与 Mod 管理（列表、启用/禁用、删除、打开 mods 目录）已完成；版本重命名、备份/恢复、回收站与批量管理待做；Modrinth 搜索与安装基础已完成（按实例加载器/版本筛选、安装最新兼容版、SHA1/大小校验、同名防护与必需依赖自动安装，见 7.15），已安装 mod 的更新检查与安全更新也已完成（见 7.15）；mod 元数据、依赖兼容性检查、同一 mod 多版本冲突检测、历史版本选择/卸载与 CurseForge 浏览下载待后续。
- **错误体验**：预检已能在首页提前展示并一键补全缺失/损坏的运行文件；后续把错误结构化（错误码/参数），并为 Java 版本、内存过大、原生库与平台不匹配等常见错误给出更具体的可操作提示；日志导出前做敏感信息清理。
- **真实客户端验证**：Windows 原版 1.21.8（含自定义窗口 960×540、ZGC 与额外 JVM 参数，以及使用下载的官方 Java 21 运行时启动）、自建 Fabric 0.20.1 实例（含 4 个 mod，已验证禁用/删除 mod 后加载数 50→48 且不再加载对应 mod）、Forge 58.1.26 实例、Quilt 0.30.2 实例与 NeoForge 21.8.57 实例已验证；按版本启动设置也已用原版 1.21.8 验证（1536–2560 MB、1024×576、ParallelGC、额外 JVM 参数，重启保留，恢复全局后回到全局值）；全屏启动（全局与按版本覆盖）验证 `--fullscreen`、不传窗口宽高、窗口整屏 1366×768、退出码 0；启动前自动补全验证删除 lwjgl 运行库后点击启动只补 1 个文件（785,029 字节，SHA1 恢复一致）并启动、退出码 0；Modrinth 在 Fabric 1.21.8 上真实搜索 sodium（8 项）并安装 Sodium 0.7.3，文件 SHA1/大小与 Modrinth 记录一致，游戏日志 `Loading 12 mods:` 含 `- sodium 0.7.3+mc1.21.8`、退出码 0；依赖自动安装验证：安装 Iris Shaders 自动先装 pinned Sodium 0.7.2，安装 Mod Menu 自动装 Fabric API 与 Text Placeholder API，5 个 jar 大小/SHA1 与 Modrinth 一致，游戏日志 `Loading 54 mods:` 含 fabric-api、iris、modmenu、placeholder-api、sodium 0.7.2，退出码 0；Modrinth 更新检查与安全更新在 Fabric 1.21.8 上验证 Sodium 0.7.2 → 0.7.3（旧文件移除、新文件 SHA1/大小与 Modrinth 一致、`Loading 12 mods:` 含 `- sodium 0.7.3+mc1.21.8`、退出码 0、再次检查无更新）；外置登录使用本地 mock Yggdrasil + 真实 authlib-injector 1.2.8 验证：错误密码被拒、登录缓存 Agent、重启后未登录、重新登录后以 `AuthProbe` 启动（`Setting user: AuthProbe`）、退出码 0、退出登录后禁用启动；未使用真实第三方认证服务器。还需在 Linux 上至少安装并启动一次。

## 阶段 2：加载器与资源下载

- 加载器安装：Fabric ✅、Quilt（1.21.8 / 0.30.2）✅、Forge（1.21.8 / 58.1.26）✅、NeoForge（1.21.8 / 21.8.57）✅；OptiFine、LiteLoader 与旧版 Forge（1.12.2 等）待后续。
  - **不要直接复用 ProjBobcat 2.1.2 的加载器安装器**：`FabricInstaller` 只写版本 JSON、不下载库、丢弃 profile 的 `arguments.jvm`，且目标目录已存在时会清空整个版本目录（可能删掉 `mods/saves`）；`QuiltInstaller` 会改写库；`HighVersionForgeInstaller` 依赖 Java 运行安装处理器且不检查退出码；ProjBobcat 也没有 NeoForge 安装器。
  - Fabric 与 Quilt 安装已按此思路实现（官方 profile JSON + 保留原始字段/参数 + 复用下载/补全，公共逻辑在 `MetaLoaderInstallService`，见 `FabricLoaderInstallService` / `QuiltLoaderInstallService`）并通过真实 E2E；Quilt Meta v3 没有 stable 标记且顺序不固定，服务按版本号自然排序、稳定版优先并默认选最新稳定版。Forge 安装走官方安装器（`ForgeLoaderInstallService` + `IForgeInstallerRunner`），已在 Java 21 下完成真实 E2E（58.1.26，启动到标题画面）。NeoForge 同样走官方安装器（`NeoForgeLoaderInstallService` + `INeoForgeInstallerRunner`，与 Forge 共用 `InstallerProcessRunner` 与 `LoaderInstallerSupport`）：当前网络到 `maven.neoforged.net` 不可达，但 `neoforged.forgecdn.net` 可访问，因此元数据、安装器与安装器内嵌依赖清单中的库都走 ForgeCDN（先预取 56 个库并校验 SHA1/大小，再运行 `--installClient`）；已在 Windows 上完成 1.21.8 + 21.8.57 的真实安装与启动 E2E（窗口 `Minecraft NeoForge* 1.21.8`、`neoforgeclient`、退出码 0）。安装器的 `--mirror` 只影响 Mojang 下载、不改变其库下载源，不能替代预取。OptiFine 需单独适配其安装器/下载流程。
- Modrinth 搜索与安装已实现：首页 Mod 面板按实例加载器（Fabric/Quilt/Forge/NeoForge）与 Minecraft 版本筛选，搜索前 8 项，安装最新兼容版本（优先 `release`），并递归自动安装必需依赖（优先 pinned `version_id`，否则最新兼容版本；忽略可选/嵌入/不兼容依赖；上限 16 个、8 层；先装依赖再装根 mod）；下载主文件并校验 SHA1/大小后写入 `versions/<id>/mods`；同名同 SHA1 跳过、不同拒绝覆盖。已安装 mod 的更新检查与安全更新已实现（SHA1 识别、批量查询、确认当前文件/最新版本、替换同名或异名移除旧文件，见 7.15）。待做：历史版本选择、同一 mod 多版本冲突检测/处理、依赖兼容性检查、卸载、图标/分页/项目页、更多加载器与版本；CurseForge 仍需申请 API Key（通过环境变量/本地配置提供，不提交仓库），可作为后续来源。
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

1. **更多加载器与真机验证**：自动版本隔离、加载器识别、启动前检查、启动前自动补全、原版安装、按需补全、Fabric/Quilt/Forge/NeoForge 安装、实例与 Mod 管理、启动选项（窗口分辨率/GC/额外 JVM 参数/全屏，含首页按版本覆盖）与 Java 运行时下载已完成；真实 Fabric 模组实例、全新安装的原版、自建 Fabric 实例（含 4 个 mod，验证 Mod 禁用/删除后加载数 50→48）、Forge 58.1.26 实例、Quilt 0.30.2 实例、NeoForge 21.8.57 实例、自定义启动选项、按版本启动设置（重启保留/恢复全局/窗口尺寸）与全屏启动（全局/按版本，整屏 1366×768）、启动前自动补全（自动只补 1 个文件并启动）、下载的官方 Java 21 运行时、Modrinth 搜索/安装与必需依赖（Fabric 1.21.8：Sodium 0.7.3；Iris 自动安装 pinned Sodium 0.7.2；Mod Menu 自动安装 Fabric API 与 Text Placeholder API）、Modrinth 更新检查与安全更新（Sodium 0.7.2 → 0.7.3，退出码 0，再次检查无更新）与外置登录（本地 mock Yggdrasil + 真实 authlib-injector 1.2.8 + 原版 1.21.8）验证通过。下一步是评估 OptiFine/LiteLoader、微软 OAuth 与账号持久化、Linux/macOS 真机启动验证，以及缺少 Java 时的自动提示/下载体验与 Modrinth 的版本选择/同一 mod 多版本冲突检测/卸载（当前只装最新兼容版；依赖已自动安装；更新检查已实现但只针对已启用 jar 的 SHA1，不读 jar 元数据）；NeoForge 还需在更多 Minecraft 版本/NeoForge 版本上验证（当前只实测 1.21.8 + 21.8.57，旧版前缀映射仅单测）。
2. **CI 持续维护**：三平台工作流已通过并上传自包含产物；macOS 在 `macos-15-intel` 上构建/测试并交叉发布 `osx-arm64`（arm64 池排队不稳定）；后续按需增加签名/Release 发布、依赖锁定、缓存与覆盖率，PR 检查保持开启。
3. **提升后端健壮性**：
   - 预检已能在首页提前展示并支持一键补全，但错误文案仍是中文字符串；后续结构化为错误码/参数，补充 Java 版本过低、内存不足、原生库与平台不匹配、旧版 virtual assets、logging 配置等诊断，启动前自动补全已实现（见 7.14）；仍需后台自动修复与后台校验；
   - 实例删除仅依据本进程 `IsGameRunning` 禁用，无法检测外部进程启动的游戏（可能因占用失败并提示）；重命名、备份/恢复、回收站、跨进程运行检测与删除后清理 `launcher_profiles.json` 待补；
   - 把内部 `LaunchSession` 提升为 Core 的 `IGameSession`（Exited/Kill/状态），并增加后端级重复启动互斥；
   - 为游戏进程退出与 App 退出顺序补充集成测试；
   - 评估替换 ProjBobcat 的档案存储 / 版本定位器：当前 locator 构造器仍会读写 `launcher_profiles.json`，只读目录或损坏档案缺少可操作的 UI 诊断，扫描与启动准备并发写档案也有风险；
   - 支持经校验的 `JAVA_HOME`/手动路径选择，并在设置页显示检测列表可直接选择。
4. **账号与安全基础**：外置登录（Yggdrasil / authlib-injector）已实现但仅内存会话；下一步实现系统凭据库封装与多账号，再接微软 OAuth；确保密码与 refresh token 永不进入日志。
5. **API 稳定与测试**：
   - 增加 Avalonia headless 冒烟测试（窗口可加载、四页导航、关键按钮状态、安装页列表）；
   - 继续补齐无障碍：表单标签关联、live region、日志可复制、键盘导航测试；侧边栏与图标按钮名称、主要文字对比度已在骨架阶段处理；
   - 将 UI 文案、颜色抽取为资源，准备多语言与主题；
   - 把 Backend/Core 的中文错误文案改为错误码 + 参数，由 UI 负责本地化；扫描结果改为 `Items + Warnings/Errors`，区分“无版本”和“读取失败”。
6. **下载架构**：原版安装与按需补全已由 `IGameInstallService` 与自研下载流程实现；后续为加载器安装/整合包/Mod 设计任务队列与进度聚合，把资源下载纳入统一的任务与重试/断点续传；Modrinth 搜索、安装与更新基础已实现（见 7.15）；后续为更多资源类型接入 Mod API（CurseForge 等）与统一任务/进度/依赖解析。
7. **配置体验**：游戏目录选择器、Java 选择下拉、默认目录说明、配置迁移/版本字段、导入旧配置。
8. **可观测性**：用户可控的日志级别与诊断导出（自动脱敏），崩溃报告入口。
9. **产品化**：单实例、启动器自更新检查、发布流水线与签名、版本信息、贡献指南。

## 决策记录（摘要）

| 决策 | 选择 | 理由 |
| --- | --- | --- |
| 目标框架 | `net10.0` | ProjBobcat 2.1.2 当前稳定版目标；Avalonia 12 支持；SDK 11 可构建；避免直接跟随 `master` 的 .NET 11 API 变动 |
| 启动核心 | ProjBobcat 2.1.2 | 与 PCL2 后端功能对应度最高；MIT；如需替换，Core 的 `IGameLauncher` 已隔离 |
| UI 框架 | Avalonia 12.2.2 + Fluent 2 | 跨平台、编译绑定、主题控件成熟；用自有控件主题降低对内部模板的耦合 |
| 架构 | Core / Platform / Backend / Desktop + 接口边界 | 启动核心、平台能力、业务规则、UI 独立演进；便于单测 |
| DI / 日志 | Microsoft.Extensions.Hosting + Serilog | 熟悉的 .NET 生态；预留 `IHttpClientFactory` 与 Hosted Service 给下载/更新 |
| 设置 | JSON 文件 + 校验 + 原子写入 | 透明、可手工修复；不存密码、访问令牌或 refresh token；账号元数据（模式/服务器/邮箱）保存在设置中，后续账号数据另用安全存储 |
| 离线账号 | 进程内解析器，不落盘 | 离线与外置登录都使用内存账号解析器，不写 `launcher_accounts.json`；避免 2.1.2 默认解析器缺陷与对游戏目录的写入；代价是重启后需重新登录外置账号，持久化留待系统凭据库 |
| 测试 | xunit.v3 + 分层单测 | 轻量、跨平台；避免骨架阶段引入 UI 自动化复杂度 |
| 版本隔离 | `Auto` / `Always` / `Never` 三态，默认 `Auto`；Auto 依据版本目录里的实例数据标记判定 | 兼容共享根目录与实例隔离两类常见布局；旧布尔设置迁移：`true` → Always，`false` → Auto |
| 启动前检查 | 基于 ProjBobcat `ResolveGame` 解析结果做本地存在性检查，不直接读原始 JSON | 平台规则过滤/去重后判断，避免把被当前 OS 排除的库误报为缺失；默认只提示、不自动下载；可显式开启启动前自动补全（见下） |
| 加载器识别 | 版本名 + `inheritsFrom` + `mainClass` + `libraries` 启发式 | 自包含整合包的目录名可能不含加载器字样；顺序 NeoForge→Forge、Quilt→Fabric |
| 原版安装 / 资源补全 | 自研下载器：版本清单 + `ResolveGame` 运行库 + SHA1 + 临时文件原子移动 + 逐文件镜像回退 | ProjBobcat 2.1.2 没有原版安装器；`DefaultResourceCompleter` 的镜像 404 不轮换、资源索引损坏会静默成功，且进度不适合单条进度条；自研可测试、可重入、支持继承链与镜像 |
| 下载源 | 设置中切换官方 / BMCLAPI；BMCLAPI 失败按文件回退官方；默认官方 | 兼顾海外与国内网络；镜像故障不阻断安装与补全 |
| 预检与补全体验 | 首页提前预检；阻断错误默认禁用启动并可一键补全；启动前后端再检；可开启启动前自动补全 | 把问题前置并给出修复路径；补全只按需执行，不自动改动用户目录；自动补全仅在用户点击启动时触发 |
| 启动前自动补全 | 设置页开关（默认关闭）；启动时重新预检，`CanRepair` 为真则复用 `CompleteResourcesAsync`（与手动补全同一进度/日志/校验），成功并再次通过预检后才继续启动；失败/仍缺文件/不可补全直接返回错误且不启动 | 只在用户明确点击启动时触发，避免后台静默写入；只补全可校验的游戏文件，不碰存档与 mods；复用补全管线避免两套逻辑；默认关闭保持既有“缺文件禁用启动 + 手动补全”的保守行为 |
| Fabric 加载器安装 | 取官方 Meta profile JSON（只改写 id，保留 `arguments.jvm`）写入新版本目录 + 复用下载/补全；不用 ProjBobcat FabricInstaller | 避免清空实例目录、丢弃加载器参数与不下载库的问题；目标目录冲突时拒绝覆盖；库可走 BMCLAPI |
| Quilt 加载器安装 | 与 Fabric 共用 `MetaLoaderInstallService` 的 profile 管线；Quilt Meta v3 列表按版本号自然排序、稳定版（不带预发布后缀）优先并默认选最新稳定版；写入新版本目录后复用下载/补全 | 不调用会改写库的 ProjBobcat `QuiltInstaller`；与 Fabric 共享目录保护、幂等与校验逻辑；Quilt Meta v3 的列表顺序和稳定标记不可靠，需要在服务内归一化 |
| 实例删除 | 只删 `versions/<id>` 直接子目录，要求二次确认；拒绝链接目录；不备份、不清理 profile；游戏运行中禁用 | 把破坏性操作限制在最小范围；避免误删共享目录、其它版本或链接指向的文件；可恢复性留待后续备份/回收站 |
| Forge 加载器安装 | 官方 Maven 元数据 + 官方安装器（`java -jar installer --installClient`）+ `IForgeInstallerRunner` 抽象；缺 `launcher_profiles.json` 时补建最小档案，损坏时拒绝 | 官方安装器负责 Forge 库与补丁处理器，自行实现处理器成本高且易错；抽象进程便于离线单测；不覆盖既有档案；失败保留输出尾部便于诊断 |
| NeoForge 加载器安装 | 官方安装器 `--installClient` + 元数据/安装器/依赖全走 ForgeCDN；读取安装器内嵌 `install_profile.json`/`version.json`，先预取 56 个库（SHA1/大小）再运行安装器；固定版本名 `neoforge-<版本>`；与 Forge 共用 `InstallerProcessRunner` 与 `LoaderInstallerSupport` | 本机 `maven.neoforged.net` 不可达；安装器的 `--mirror` 只影响 Mojang 下载，无法让它从 ForgeCDN 取库，预取安装器内嵌清单可离线单测且实测有效（补齐 31 个缺失库后安装器成功）；固定目录名与官方安装器一致；抽取公共进程/档案校验避免与 Forge 重复 |
| Mod 管理 | 首页列出 `versions/<id>/mods` 顶层 `.jar`/`.jar.disabled`；启用/禁用互换后缀；删除行内二次确认；打开目录按需创建；后端拒绝路径越界/链接 mods 目录/目标冲突，游戏运行中 UI 拒绝 | 不读取或改写 mod 内容，仅重命名/删除单个文件；避免跟随链接或越界；禁用可逆、删除需确认；只做本地文件管理，元数据、依赖与下载另行设计 |
| Modrinth 搜索与安装 | 新增 Core `IModCatalogService` 与 `ModProjectSummary`/`ModInstallRequest`/`ModInstallResult`/`ModDependencyInstallResult`；Backend `ModrinthService` 调 v2 API：搜索带 `project_type:mod`、`versions:<mc>`、`categories:<loader>` facets，版本按 `loaders`/`game_versions` 过滤并优先 `release`；安装时递归解析 `required` 依赖：优先 `/version/{version_id}` 指定的版本（不兼容/不可用时回退），否则 `/project/{id}/version` 取最新兼容；忽略 optional/embedded/incompatible；上限 16 个/8 层、循环去重、传递依赖在前、先装依赖后装根 mod；下载校验 SHA1/大小后写入 `versions/<id>/mods`；同名同 SHA1 跳过、不同拒绝覆盖；文件名/项目 ID/版本目录/链接与越界防护；只支持 Fabric/Quilt/Forge/NeoForge | 先补齐“安装一个 mod 也能实际运行”的必需依赖闭环：Iris 需要 pinned Sodium、Mod Menu 需要 Fabric API 与 Placeholder API；自动安装只处理 Modrinth 明确声明的 required 依赖，不猜 optional/embedded；只比较同名文件，不读取 jar 元数据或解决同一 mod 多版本冲突，避免越权改动未知文件；依赖失败时不安装根 mod、根失败时保留已装依赖并刷新界面；后续再补版本选择、卸载与冲突检测 |
| Modrinth 更新检查与安全更新 | 新增 Core `ModUpdateCheckRequest`/`ModUpdateInfo`/`ModUpdateCheckResult`/`ModUpdateRequest`/`ModUpdateResult` 与 `IModCatalogService.CheckUpdatesAsync`/`UpdateInstalledAsync`；`ModrinthService` 扫描已启用 `.jar` 的 SHA1，每批 64 个调用 `/v2/version_files/update`（`algorithm:sha1`、`loaders`、`game_versions`），仅保留最新主文件 SHA1 不同的项并取项目标题；更新时重查当前文件 SHA1 与最新兼容版本，下载校验后同名 `Move(overwrite:true)`、异名 `Move(overwrite:false)` 后删旧（失败回滚新文件），新文件已存在且 SHA1 一致只删旧文件；Desktop 新增 `ModUpdateViewModel` 与「检查 Modrinth 更新」区，检查/更新与安装、搜索、启停/删除、关闭面板互斥，过期结果按编号丢弃 | 先做最小可用的“发现更新 → 单个安全更新”：以 SHA1 识别，不读 jar 元数据、不猜项目；更新前双重确认当前文件与最新版本，避免覆盖用户改动或竞态；保留同名/异名冲突与失败回滚，避免把旧版本与未知文件留在目录；不自动安装新版本依赖、不批量更新、不做历史版本/自动检查；后续再做批量更新与依赖联动 |
| 外置登录（Yggdrasil / authlib-injector） | Core `IExternalAccountService` 与地址/邮箱/密码规则，设置新增 `accountMode`/`externalAuthServer`/`externalEmail`；Backend `ExternalAccountService` 用 ProjBobcat `YggdrasilAuthenticator` 验证（要求 `selectedProfile`），从官方 `latest.json`（回退 BMCLAPI）下载 authlib-injector 并校验 SHA256、缓存；密码/令牌仅内存会话；启动时 `YggdrasilAuthenticator` 再认证，注入 `-Dauthlibinjector.noLogFile` 与 `-javaagent`；首页未登录禁用启动 | 先用无需 Azure 应用注册的 Yggdrasil 外置登录补齐“真实账号启动”闭环；复用 ProjBobcat 已有认证器与内存解析器，避免自行实现 Mojang 协议；不落盘密码/令牌，重启需重登是刻意的安全取舍；authlib-injector 以 AGPL 例外下的 Java Agent 方式使用并按需下载 |
| 启动选项 | 设置页全局保存窗口/GC/额外 JVM 参数；Core 校验 → `LaunchRequest` → Backend `GameLaunchOptionMapper` → ProjBobcat `GameArguments`（Resolution/GC/AdditionalJvmArguments） | 保持 Core 不依赖 ProjBobcat；映射独立可单测；运行时日志只记录摘要不打印参数内容；额外参数按空格拆分并限制危险项；默认 G1/0×0/空参数保持既有行为 |
| 按版本启动设置 | 独立文件 `version-launch-options.json`（`versions` 映射，大小写不敏感），整组覆盖内存/窗口/GC/额外 JVM 参数/全屏；Java/下载源/隔离/玩家名仍为全局；删除版本时清理条目；「恢复全局」删除条目 | 不把每版本数据塞进 `settings.json`，避免污染全局设置与旧字段迁移；整组覆盖语义简单且校验复用 `LauncherRules`；与 `.minecraft` 目录解耦，版本删除后不残留过期条目；跨版本语义（Java/隔离）保留全局 |
| 全屏启动 | 通过 `GameArguments.AdvanceArguments = "--fullscreen"` 追加游戏参数；全屏时 `Resolution` 置空（不传 `--width/--height`）；给 `ServerSettings` 传默认空对象以绕过 ProjBobcat 2.1.2 的提前返回 | ProjBobcat 2.1.2 不消费 `Resolution.FullScreen`；`AdvanceArguments` 是唯一可追加游戏参数的入口，但其输出要求 `AvailableGameArguments` 含 `has_custom_resolution` 且 `ServerSettings` 非空（已反编译核对）；默认 `ServerSettings` 不产生服务器参数；全屏与窗口宽高互斥由映射层保证 |
| Java 运行时下载 | 使用 Mojang 官方 runtime manifest，按主版本映射组件；逐文件下载 + SHA1 + 清单 SHA1 + 路径越界防护；写入数据目录 `java/<component>`，探测验证后返回路径并由发现流程优先扫描；不修改系统 Java | 不依赖第三方 JDK 下载源（本机到 GitHub Releases 不通，Mojang 官方清单与下载可用）；官方运行时与游戏版本要求匹配；用户显式触发、不自动覆盖系统 Java；逐文件校验与路径防护可离线单测 |
| 其它加载器（计划） | OptiFine 单独适配；LiteLoader 与旧版 Forge 后续评估 | 不兼容的元数据与安装流程分开处理；NeoForge 已用官方安装器 + ForgeCDN 预取实现（见上） |
