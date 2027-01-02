<div align="center">

<img src="docs/assets/foxes-logo.svg" width="104" alt="FoxesLauncher 标志" />

# FoxesLauncher Desktop

**基于 .NET 10、Avalonia 12 与 ProjBobcat 2.1.2 的跨平台 Minecraft 启动器**

[![License: MIT](https://img.shields.io/badge/license-MIT-orange.svg)](LICENSE)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4.svg)](https://dotnet.microsoft.com/)
[![Avalonia](https://img.shields.io/badge/Avalonia-12.2.2-8B5CF6.svg)](https://avaloniaui.net/)
[![ProjBobcat](https://img.shields.io/badge/ProjBobcat-2.1.2-F47B2A.svg)](https://github.com/Corona-Studio/ProjBobcat)
[![CI](https://github.com/FoxesLauncher/FoxesLauncher-Desktop/actions/workflows/ci.yml/badge.svg)](https://github.com/FoxesLauncher/FoxesLauncher-Desktop/actions/workflows/ci.yml)

</div>

> **独立项目声明**：FoxesLauncher Desktop 是由终章 EndlessMC 组织维护的独立重写项目，与旧版 PCL2 分支（`FoxesLauncher/`）不共享代码、美术资源或构建产物，也不是 PCL 官方产品。PCL2 仅作为功能与交互方向的参考。

## 当前状态

**v0.1.0 · 早期骨架**。这一阶段的目标不是做完整启动器，而是把可持续演进的项目基础搭好，并用一条真实可运行的纵向切片验证技术选型：

- 解决方案分层：`Core`（领域与抽象）、`Platform`（系统能力）、`Backend`（ProjBobcat 适配）、`Desktop`（Avalonia 界面）。
- Avalonia 12 / Fluent 2 桌面外壳：自有的狐狸品牌、暖色主题、侧边栏导航，以及首页、游戏版本、安装版本、资源包、设置五个页面。
- 真实接入 **ProjBobcat 2.1.2**：扫描本地已安装版本，结合版本名、继承来源、`mainClass` 与 `libraries` 识别加载器，标记损坏版本，离线/外置登录启动并接收启动进度与游戏日志。
- **自动版本隔离**：按版本目录内的实例数据（`mods`、`config`、`saves` 等）自动决定使用 `versions/<版本>` 还是共享 `.minecraft` 根目录；可在设置中选择“自动（推荐）/ 始终隔离 / 始终共享”，首页会显示本次实际启动目录。
- **启动前检查与补全**：选中版本后即检查客户端 jar、解析后的运行库与本地库（按当前操作系统规则筛选后）以及资源索引，并给出隔离提示；缺文件时首页直接显示缺失项、禁用启动并可一键「补全资源」——只下载缺失或校验失败的文件并做 SHA1 校验。真正启动前后端还会再检查一次。
- **启动前自动补全**：在「设置」→「启动前检查」勾选「启动前自动补全缺失或损坏的资源」后，如果预检发现可补全的缺失/损坏文件，首页仍允许点击「启动游戏」并在预检卡片与状态栏提示会先补全；启动时会重新预检，只补全缺失或校验失败的文件（复用与手动补全相同的下载/校验/进度/日志），再次预检通过后才继续启动。补全失败、补全后仍有问题或遇到不可补全的错误时不会启动并显示原因。默认关闭（保持“缺文件时禁用启动、手动点补全资源”的行为）。
- **原版版本安装**：在「安装版本」页浏览版本清单（默认只看正式版，可显示快照与旧版本、搜索版本号），安装原版版本：版本 JSON、客户端 jar、运行库、本地库、资源索引与资源对象。下载源可在设置中选择 **Mojang 官方源**或 **BMCLAPI 镜像**（镜像失败按文件回退官方源）；已存在且校验通过的文件会跳过。
- **Fabric 加载器安装**：在「安装版本」页为已安装的原版版本安装 Fabric：从官方 Fabric Meta 读取版本列表（默认最新稳定版）与 profile JSON，保留官方 JVM 参数，写入新版本目录并补全 Fabric 运行库；不会修改原版目录、删除已有实例，也不覆盖同名非 Fabric 版本。目标版本名为 `<Minecraft 版本>-fabric-<加载器版本>`。
- **Quilt 加载器安装**：在「安装版本」页为已安装的原版版本安装 Quilt：读取官方 Quilt Meta v3 的版本列表（按版本号自然排序、稳定版优先，默认最新稳定版；1.21.8 有 313 个版本，默认 0.30.2）与 profile JSON（保留官方 JVM 参数与 `arguments`），写入新版本目录并补全 Quilt 运行库；不会修改原版目录，也不覆盖同名非 Quilt 实例。目标版本名为 `<Minecraft 版本>-quilt-<加载器版本>`。
- **Forge 加载器安装**：在「安装版本」页选择已安装的原版与 Forge 版本（从 Forge Maven 元数据读取可用版本，默认最新），由 Forge 官方安装器（`--installClient`）安装；自动选择满足版本要求的 Java（也支持设置中手动指定），缺少 `launcher_profiles.json` 时创建最小有效档案，损坏时拒绝运行并提示修复。安装器负责下载 Forge 库并运行处理器，通常需要几十秒到数分钟；目标版本名为 `<Minecraft 版本>-forge-<Forge 版本>`，不覆盖已有非 Forge 实例。
- **NeoForge 加载器安装**：在「安装版本」页选择已安装的原版与 NeoForge 版本（列表来自 ForgeCDN 的 NeoForge Maven 元数据，默认最新稳定版；1.21.8 对应 `21.8.*`，共 56 个版本，默认 21.8.57）。元数据与安装器都从 ForgeCDN 获取；由于当前网络到 `maven.neoforged.net` 不可达，启动器会读取安装器内嵌的 `install_profile.json` 与 `version.json`，先把其中缺失的库（1.21.8 约 56 个、19 MB）按 SHA1/大小从 ForgeCDN 预取到 `libraries`，再用所选 Java 运行官方安装器（`--installClient`）。自动选择满足要求的 Java，缺失 `launcher_profiles.json` 时创建最小有效档案，损坏时拒绝运行；目标版本目录固定为 `neoforge-<NeoForge 版本>`（不含 Minecraft 版本前缀），已存在且是 NeoForge 实例时跳过安装器只补全资源，否则拒绝覆盖；首次安装通常需要 1–3 分钟。
- **实例管理**：首页显示选中版本的 mod 数量（`mods` 下的启用 jar，例如“mods：3 个”），提供「打开实例目录」「管理 mod」与「删除版本」。删除需要二次确认，会把 `versions/<版本名>` 目录（含 mods、saves 与配置）移到游戏目录的 `trash/` 回收站（可在「游戏版本」页恢复或永久删除，见「版本回收站」），拒绝链接形式的目录，不触碰其它版本与 assets；游戏运行中不可删除。
- **实例备份与恢复**：在「游戏版本」页的「备份与恢复」区选择版本并点「备份所选版本」，把 `versions/<版本名>` 目录（含 mods、config、saves 等）打包为 `<游戏目录>/backups/<版本名>-<yyyyMMdd-HHmmss>.zip`（重名自动加 `-2` 等后缀；只复制文件、不跟随链接；最多 20000 个文件、单文件 2 GB、总计 8 GB）。备份列表显示文件名、大小与时间；点某个备份的「恢复」可把它恢复为**新版本目录**（默认 `<原名>-restored`，也可在输入框指定版本名；版本 JSON 会改名为新版本名并把 `id` 改写为它；目标已存在时拒绝、不覆盖，原版本与其它版本不受影响）。备份与恢复失败保留原有文件、显示中文错误并可重试；不提供取消/进度百分比。
- **实例导出为 Modrinth 整合包（.mrpack）**：在「游戏版本」页的「导出 Modrinth 整合包（.mrpack）」区选择版本，填写整合包名称（必填，≤100 字符）、版本（可留空，默认 `1.0.0`）与输出绝对路径（必须以 `.mrpack` 结尾，已存在时拒绝覆盖），点「导出整合包」：启动器读取实例版本 JSON 确定 Minecraft 与加载器（仅 Fabric / Quilt / Forge / NeoForge），计算 `mods/` 顶层已启用 `.jar` 的 SHA1/SHA512，每批 64 个 SHA1 经 `POST /v2/version_files` 在 Modrinth 识别；识别成功的 mod 写入 `modrinth.index.json` 的 `files`（记录 `path`、SHA1/SHA512、`env`、下载地址与大小，不打包进压缩包），未识别的 mod 与 `config/` 目录文件放入 `overrides/`（保留目录结构）；压缩包只含 `modrinth.index.json` 与 `overrides/`，先写 `.part` 再移动；导出只读实例、不修改实例文件；不提供取消/进度百分比/可选文件挑选，也不支持 `.jar.disabled`、`mods` 子目录、CurseForge 或整合包更新管理。
- **版本重命名**：在「游戏版本」页的「重命名版本」区选择版本并填写新版本名（不能含路径分隔符或 Windows 保留名，也不能以空格或点结尾），点「重命名版本」：把 `versions/<旧名>` 重命名为 `versions/<新名>`，版本 JSON 改名为 `<新名>.json` 并改写 `id`（`inheritsFrom`、`mainClass`、`libraries` 等保留），mods、config、saves 等文件原样保留；若其它版本通过 `inheritsFrom` 引用了该版本（例如原版被 Fabric / Quilt / Forge / NeoForge 实例继承），或目标版本已存在、目录为链接、版本 JSON 缺失/损坏，会拒绝并保留原版本。成功后版本列表刷新并选中新版本，已保存的按版本专属启动设置会一并迁移；不修改 `launcher_profiles.json` 与其它版本。
- **版本回收站**：首页「删除版本」不再直接永久删除，而是先把 `versions/<版本名>` 移到 `<游戏目录>/trash/<版本名>-<yyyyMMdd-HHmmss>/<版本名>/`（软删除，保留全部文件与专属启动设置）。「游戏版本」页的「回收站」区列出条目（版本、大小、本地时间、条目名），可「恢复」回 `versions/<原版本名>`（目标已存在时拒绝、不覆盖，恢复后刷新版本列表并选中）或「永久删除」（行内二次确认；同时清理没有其它已安装版本或回收站条目使用的专属启动设置）。条目名冲突自动加 `-2` 等后缀；拒绝链接目录、链接回收站/条目/版本目录；失败显示中文错误并可重试；不提供批量操作、自动清理或回收站容量上限。
- **资源包管理**：侧边栏「资源包」页选择实例后列出 `versions/<版本名>/resourcepacks` 顶层的 `.zip` 与文件夹资源包，显示类型、大小、文件名与启用状态（来自该实例 `options.txt` 的 `resourcePacks`）；点「启用/禁用」把 `file/<资源包名>` 加入或移出 `resourcePacks`（禁用时同时清理 `incompatibleResourcePacks`），保留其它 options.txt 行与已有资源包/内置项，写入采用临时文件 + 替换；「导入资源包」把本地 `.zip` 复制到实例 `resourcepacks/`（校验 zip 可读、根目录 `pack.mcmeta` 为 JSON 对象、不覆盖同名文件、上限 512 MB、先写 `.part`）；删除需行内二次确认（zip 文件或整个文件夹，同时清理 options.txt 条目）；「打开资源包文件夹」在文件管理器打开该目录。只管理当前实例，不修改共享 `.minecraft` 根目录或其它版本；游戏运行中修改可能被游戏退出时写回覆盖或占用，建议先关闭游戏；修改后需重启游戏生效。
- **Mod 管理**：首页「管理 mod」列出 `versions/<版本名>/mods` 顶层的 `.jar` 与 `.jar.disabled`（展示名、大小、启用/禁用状态）；启用/禁用通过重命名互换（禁用为 `.jar.disabled`，加载器会忽略）；删除需要行内二次确认；可「打开 mods 目录」（不存在时创建）。只操作该版本的 mods 目录，拒绝路径越界与链接形式的 mods 目录，游戏运行中不可修改；不读取 mod 元数据；Modrinth 更新检查使用已启用 jar 的 SHA1 识别项目（见下条）。
- **Modrinth 搜索与安装**：首页「管理 mod」面板内可按当前实例的加载器（Fabric / Quilt / Forge / NeoForge）与 Minecraft 版本筛选搜索 Modrinth，列出相关度前 8 项（标题、简介、作者、下载数）；点「安装最新版」取最新兼容版本（优先 `release`，否则首个兼容版本），并递归安装所选版本声明的必需依赖（`required`；优先依赖指定的 `version_id`，不可用时回退该依赖的最新兼容版本；忽略 optional / embedded / incompatible；最多 16 个依赖、8 层），必需依赖先于根 mod 安装。所有文件均下载主文件并校验 SHA1 与大小后写入 `versions/<版本名>/mods`；同名同 SHA1 跳过下载，同名不同拒绝覆盖并保留原文件；依赖失败时根 mod 不安装（已存在的根 mod 保留），根失败时已成功安装的依赖保留。只按实例声明的加载器精确筛选（Quilt 不回退 Fabric 版），不读取 jar 元数据，不检测同一 mod 的其他版本/项目冲突；只写目标实例的 mods，拒绝链接目录与路径越界；失败显示中文原因。
- **Modrinth 历史版本选择**：在 Modrinth 搜索结果点「历史版本」可展开该 mod 的兼容版本列表（最多 10 项，按 Modrinth 接口顺序，通常发布时间倒序），每项显示版本号、类型（正式版/测试版/内测版）、大小、发布日期与主文件名；点「安装」只安装所选版本的主文件并递归安装该版本声明的必需依赖（规则与最新版相同），校验 SHA1/大小后写入实例 `mods` 并刷新列表与数量。同名同 SHA1 跳过、不同拒绝覆盖；不安装其它版本、不删除已存在的新/旧版本、不处理多版本共存冲突；安装历史版本不会把结果标记为“已安装最新版”，之后更新检查可能把旧文件列为可更新。切换项目、重新搜索、关闭面板会收起并丢弃过期版本列表；版本列表加载失败只在对应结果内显示并保留重试。
- **Modrinth 重复 mod 检测与清理**：在「管理 mod」面板的「检测重复 mod（同一 mod 多版本）」区点「检测重复 mod」：启动器按已启用 `.jar` 的 SHA1 通过 Modrinth 识别所属项目，把同一项目对应 2 个及以上文件的组列出（忽略 `.jar.disabled`、未识别的 jar 与其它扩展名），组内按发布时间从新到旧显示版本号、类型、日期与文件名；同一 mod 同时启用多个版本可能让加载器报重复 mod 错误，建议每组只保留一个版本。每个文件可点「删除」→「确认删除」/「取消」单独移除，删除只删所选文件并刷新列表与数量、清理过期的更新检查状态；不自动删除、不处理同一 mod 与其它项目的冲突、不读 jar 元数据、不判断加载器/Minecraft 版本兼容性。切换版本、关闭面板会丢弃过期结果；启用/禁用、删除、安装或更新 mod 后会清理过期结果；检测失败在区内显示错误并可重试。
- **Modrinth 缺失依赖检查与补装**：在「管理 mod」面板的「检查 mod 依赖（缺失的必需依赖）」区点「检查依赖」：启动器按已启用 `.jar` 的 SHA1 通过 Modrinth 识别项目与版本，读取各版本声明的必需依赖（`required`），若某个必需依赖对应项目在实例中没有任何已启用文件，则列为缺失并显示被哪些已安装文件依赖、依赖方声明的固定版本（多个依赖方指定不一致或未指定时不固定版本）；同一项目已安装任一版本即视为已满足，忽略 `.jar.disabled`、未识别 jar 与 optional/embedded/incompatible 依赖，不检查依赖版本是否兼容。缺失项点「安装」：优先安装依赖方指定的固定版本，不可用时回退到当前实例加载器与 Minecraft 版本的最新兼容版本，并自动安装该依赖的必需依赖；下载校验、同名防护与安装最新版一致；成功后该项标记「已安装」，刷新 mod 列表与数量并清理过期的重复/更新结果。检测只读，检测中禁用搜索/更新/重复检测/安装；安装需游戏未运行，失败保留条目可重试；切换版本、关闭面板或修改 mod 后清理过期结果。
- **Modrinth 更新检查与安全更新**：首页「管理 mod」面板内的「检查 Modrinth 更新」区扫描 `versions/<版本名>/mods` 顶层已启用的 `.jar`（忽略 `.jar.disabled` 与其它扩展名），计算 SHA1 后以每批最多 64 个哈希调用 Modrinth `POST /v2/version_files/update`（带当前加载器与 Minecraft 版本），只把最新主文件 SHA1 与当前文件不同的项列为更新，并按项目批量查询标题（失败回退项目 ID）；未识别或已是最新的 jar 不列出。界面显示检查数量、可用更新（当前文件 → 最新版本/文件）与错误原因；检查为只读，不改动任何文件。点「更新」时重新确认当前文件 SHA1 未变、重新查询最新兼容版本仍与检查时一致，再下载新主文件并校验大小/SHA1：同名文件原地覆盖；文件名不同则写入新文件后删除旧文件；若新文件已存在且 SHA1 一致则只移除旧文件（不重复下载），若同名不同则拒绝。下载/校验失败保留原文件；异名写入后删除旧文件失败时尝试删除新文件回滚。更新不自动安装新版本新增的必需依赖，不修改 `.jar.disabled`，也不处理同一项目的其他旧版本文件（它们会各自列为更新）；同一时间只允许一个安装/检查/更新操作。
- **Modrinth 整合包导入（.mrpack）**：在「安装版本」页底部填写本地 `.mrpack` 绝对路径（可选实例名），启动器读取 `modrinth.index.json`（formatVersion 1、game=minecraft），自动安装声明的 Minecraft 与唯一加载器（Fabric / Quilt / Forge / NeoForge），下载并校验整合包文件（`required` 与 `optional` 均安装，`env.client=unsupported` 忽略；校验大小与 SHA1，存在 SHA512 时同时校验），再解压 `overrides` 与 `client-overrides`（后者后写、覆盖同名文件；保护 `<实例名>.json` 与 `versions/`）。Fabric / Quilt 可自定义实例名，留空时默认“整合包名 版本”；Forge / NeoForge 官方安装器使用固定实例名（自定义其它名字会被拒绝）。已存在且 SHA1/大小一致的文件跳过，校验不符则替换；同一实例可重复导入以补全/更新文件并重新解压覆盖文件；失败保留已下载文件与部分计数，重试时自动跳过已校验文件。只支持 Modrinth `.mrpack`，不安装包外依赖、不删除包内已移除的旧文件、不支持 CurseForge 整合包（可用「游戏版本」页导出的 `.mrpack` 原样导入）；安全上限：`.mrpack` 512 MB、索引 8 MB、单文件 512 MB、总计 4 GB、2000 个文件、overrides 单文件 256 MB / 总计 512 MB / 2000 个；只写目标实例与 Minecraft/加载器安装所需目录，不修改系统 Java 或其它实例。
- **启动选项**：在「设置」页调整游戏窗口宽高（0 为游戏默认，宽高需同时设置）、垃圾回收器（G1 / ZGC / Parallel / Serial / 不指定）、额外 JVM 参数（空格分隔、带长度与危险参数校验）与全屏启动；启动时映射为 `-Xms/-Xmx`、GC 参数、`--width/--height`、额外 JVM 参数与 `--fullscreen`（全屏时不再传窗口宽高），并在首页日志显示选项摘要。
- **按版本启动设置**：首页选中版本后点「启动设置」，可为该版本单独覆盖最小/最大内存、窗口宽高、GC、额外 JVM 参数与全屏启动；保存到配置目录的 `version-launch-options.json`，快速启动卡片显示“跟随全局”或“按版本覆盖”的生效摘要。未覆盖的版本继续使用设置页的全局启动选项；「恢复全局」删除该版本的覆盖；删除版本时同时清理其覆盖。Java、下载源、版本隔离与玩家名仍使用全局设置。
- 本机 Java 发现与版本探测（`JAVA_HOME`、`PATH`、常见安装目录、Minecraft 自带运行时与启动器数据目录下已下载的运行时），按版本要求自动选择；也支持在设置里手动指定。
- **账号与外置登录**：设置页「账号」区域支持离线模式（离线玩家名）与外置登录（第三方 Yggdrasil / authlib-injector）。外置登录填写 Yggdrasil API 根地址、邮箱/用户名与密码，点击「登录并准备」验证凭据并自动下载/校验 authlib-injector（官方 `latest.json`，失败回退 BMCLAPI 镜像，SHA256 校验，缓存到数据目录）；密码、访问令牌与登录状态只保存在本次运行的内存中，不写入 `settings.json` 或日志，重启启动器后需重新登录。启动外置账号时使用 ProjBobcat 的 `YggdrasilAuthenticator` 再次认证，并向 JVM 加入 `-javaagent:<authlib-injector>=<API 根地址>` 与 `-Dauthlibinjector.noLogFile`；首页显示账号状态与外置玩家名，未登录或账号信息变更时禁用启动并提示。
- **Java 运行时下载**：在「设置」页的 Java 区域选择主版本（8 / 17 / 21 / 25）后点击「下载并安装 Java」，从 Minecraft 官方运行时清单（Mojang runtime manifest）下载对应组件（如 1.21.x 的 `java-runtime-delta`）到启动器数据目录的 `java` 子目录，逐文件校验 SHA1、校验清单哈希与路径安全；安装后自动探测并填入 Java 路径，不修改系统 Java。
- **缺少 Java 时的一键下载**：首页「运行环境」下方在“自动模式 + 当前版本没有合适 Java”时显示下载面板（说明版本所需 Java、将下载的官方组件与约 100 MB 大小），点「下载 Java N」后复用 `IJavaInstallService` 下载并校验 Minecraft 官方运行时，完成后自动重新探测并按版本要求选用，**不需要保存设置**、不修改 `settings.json`；同时更新 Java 卡片、快捷状态与启动日志。失败保留重试，迟到进度不会覆盖终态；手动指定了 Java 路径（即使不可用或过低）时不显示该面板，需前往设置处理。
- 设置校验与 JSON 持久化；Serilog 文件日志；启动日志默认隐藏访问令牌等敏感内容。
- 1101 项自动化测试（Core 268 / Platform 36 / Backend 519 / Desktop 278），以及 Windows、Linux、macOS 三平台构建、测试、发布的 GitHub Actions 工作流。

已经验证的内容：

- Windows 上窗口与页面渲染、导航、设置保存与校验、ProjBobcat 本地版本扫描；
- 使用**合成版本目录 + 模拟 Java 运行时**跑通“离线认证 → 生成参数 → 启动进程 → 转发日志 → 退出并恢复状态”的完整链路；
- **真实模组实例端到端验证（Windows）**：把维护者本机的 `EndlessMC`（自包含 Fabric 1.21.8 实例，版本目录中有 53 个 mod jar）复制到临时游戏目录、以只读方式共用 `libraries` 与 `assets`，在默认的“自动”隔离模式下启动。启动器识别为 **Fabric**，首页显示“启动目录：实例隔离（自动）· versions\EndlessMC”；游戏日志出现 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1` 与 `Loading 148 mods:`，进入标题画面后正常关闭，退出码 0。真实 `D:\PCL2\.minecraft` 的日志时间戳未变，原实例未被写入；
- **全新目录安装 → 预检 → 补全 → 启动端到端验证（Windows）**：在全新游戏目录中通过「安装版本」页（BMCLAPI 镜像）安装原版 1.21.8，下载 4359 个文件、约 530 MB（约 46 秒），首页预检通过并启动到标题画面（退出码 0）。随后删除一个 lwjgl 运行库，首页预检显示“发现 1 个问题，可补全资源”并禁用启动；点击「补全资源」后只重新下载该文件（跳过 4357 个已有文件），预检恢复通过并重新启用启动。测试目录、进程与临时配置已清理；
- **安装 Fabric 并加载 mod 的端到端验证（Windows）**：在全新目录中通过安装页（BMCLAPI）依次安装原版 1.21.8 与 Fabric 0.20.1（Fabric 新增 8 个文件、约 4.7 MB，其余 4357 个已有文件被跳过）；版本 JSON 保留了官方 `arguments.jvm`。向 `versions\1.21.8-fabric-0.20.1\mods` 放入 4 个 mod（Fabric API、Sodium、Lithium、FerriteCore）后，首页显示 **Fabric** 与“启动目录：实例隔离（自动）”；游戏日志出现 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1` 与 `Loading 50 mods:`（Fabric API 的模块也会计入），进入标题画面后优雅关闭，退出码 0；
- **安装 Forge 的端到端验证（Windows）**：在全新目录安装原版 1.21.8 后，安装页列出 35 个 Forge 版本（默认 58.1.26）；点击「安装 Forge」后自动选用 Java 21 运行官方安装器，安装器日志显示依赖下载并成功写入版本；资源补全阶段新增 0 个文件、跳过 4395 个已有文件。首页选择 `1.21.8-forge-58.1.26`（显示 **Forge**、预检通过），启动 `Minecraft* Forge 1.21.8`：日志显示 ModLauncher 10.2.4 与 `--launchTarget forge_client`，进入标题画面后优雅关闭，退出码 0。夹具已清理；
- **安装 NeoForge 的端到端验证（Windows）**：在全新夹具中经安装页（BMCLAPI）安装原版 1.21.8 后，NeoForge 区从 ForgeCDN 元数据列出 56 个版本并默认选中最新稳定版 21.8.57；点击「安装 NeoForge」后先由 ForgeCDN 预取安装器内嵌依赖清单的 56 个库（约 19 MB，逐文件 SHA1/大小校验），再运行官方安装器（`--installClient`），约 33 秒完成，生成 `versions\neoforge-21.8.57\neoforge-21.8.57.json`（`mainClass` 为 `cpw.mods.bootstraplauncher.BootstrapLauncher`、43 个库），补全阶段新增 0 个文件、跳过 4389 个已有文件。首页选择 `neoforge-21.8.57`（显示 **NeoForge**、需要 Java 21、预检通过），启动后窗口标题为 `Minecraft NeoForge* 1.21.8`，日志显示 ModLauncher 9.0、`Launching target 'neoforgeclient'` 与 `NeoForge mod loading, version 21.8.57, for MC 1.21.8`，进入标题画面后优雅关闭，退出码 0；安装器在游戏根目录留下 `neoforge-21.8.57-installer.jar.log`。夹具已清理；
- **安装 Quilt 的端到端验证（Windows）**：在全新夹具中通过安装页（BMCLAPI）安装原版 1.21.8 后，安装页的 Quilt 区列出 313 个版本并默认选中 0.30.2（稳定版）；点击「安装 Quilt」写入 `1.21.8-quilt-0.30.2.json`（`mainClass` 为 `org.quiltmc.loader.impl.launch.knot.KnotClient`，保留 2 个官方 JVM 参数），资源补全新增 11 个文件（7,043,318 字节）、跳过 4357 个已有文件。首页显示 **Quilt** 且预检通过，启动后游戏日志出现 `Loading Minecraft 1.21.8 with Quilt Loader 0.30.2` 与 `Loading 4 mods:`（Minecraft、MixinExtras、OpenJDK、Quilt Loader），进入 `Minecraft* 1.21.8` 标题画面后优雅关闭，退出码 0；原版目录未被修改，夹具已清理；
- **Java 运行时下载与启动的端到端验证（Windows）**：在全新夹具中通过安装页（BMCLAPI）安装原版 1.21.8 后，在设置页 Java 区域选择「Java 21（推荐）」并点击「下载并安装 Java」：下载 Minecraft 官方 `java-runtime-delta`（402 个文件、100,488,844 字节，逐文件 SHA1 与清单 SHA1 校验），安装到 `home\data\java\java-runtime-delta`，`java.exe -version` 为 `openjdk version "21.0.13.1"`（Microsoft build）；界面自动填入 Java 路径，探测列表首项显示 `Microsoft 21.0.13.1 (x64)`。保存设置后首页启动原版 1.21.8，启动日志显示“使用 Java 21：…\data\java\java-runtime-delta\bin\java.exe”，进程 `ExecutablePath` 也指向该下载的运行时；进入 `Minecraft 1.21.8` 窗口后优雅关闭，退出码 0；夹具已清理（包含下载的运行时）；
- **首页缺少 Java 时一键下载的端到端验证（Windows）**：全新夹具 `D:\FoxesJavaE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesJavaE2E\game`，`settings.json` 的 `javaExecutablePath` 为空），以剥离 `JAVA_HOME` / `JDK_HOME` 且 `PATH` 仅含 Windows 系统目录的环境启动启动器（本机已安装的 JDK 均不可见）。经安装页（BMCLAPI）安装原版 1.21.8 后回到首页：Java 卡片显示“未检测到 Java”，快速启动卡片状态提示“未检测到 Java 运行时，可点击「下载 Java 21」安装官方运行时后再启动。”，下方出现“缺少可用的 Java 运行时”面板（说明所选版本需要 Java 21、将下载 Minecraft 官方 Java 21 运行时）与「下载 Java 21」按钮。点击后先显示“正在下载 Java 21 运行时（java-runtime-delta）：38%，文件 401/402…”，随后下载 Minecraft 官方 `java-runtime-delta`（402 个文件、100,488,844 字节，逐文件 SHA1 与清单 SHA1 校验）到 `home\data\java\java-runtime-delta`；完成后 Java 卡片变为“Java 21 / 自动选择 · Microsoft 21.0.13.1 (x64)”，面板标题“Java 运行时已就绪”，消息“已下载并安装 Java 21（Microsoft 21.0.13.1 (x64)）：D:\FoxesJavaE2E\home\data\java\java-runtime-delta\bin\java.exe。已自动选用，现在可以启动游戏。”，状态“Java 21 已就绪，现在可以启动游戏。”，按钮隐藏；`settings.json` 的 `javaExecutablePath` 仍为空（未写设置）。点击「启动游戏」：游戏进程 `ExecutablePath` 为 `D:\FoxesJavaE2E\home\data\java\java-runtime-delta\bin\java.exe`，界面日志显示“使用 Java 21：…”；游戏进入 `Minecraft 1.21.8` 标题画面，优雅关闭后退出码 0；夹具（含下载的运行时）已清理；
- **实例操作端到端验证（Windows）**：在含 2 个版本与 3 个 mod 的临时夹具中，首页显示 `mods：3 个`；「打开实例目录」在资源管理器中打开了该版本目录；删除二次确认可以取消，确认后仅 `versions/TestInstance`（含 mods、saves、配置）被删除，同级版本与 assets 保留，首页自动切换到剩余版本并显示“已删除版本 TestInstance。”。夹具与打开的窗口已清理（该 E2E 执行时删除为永久删除；当前「删除版本」会先移到回收站，见版本回收站端到端验证）；
- **实例备份与恢复端到端验证（Windows）**：全新夹具 `D:\FoxesBackupE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesBackupE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8 与 Fabric 0.20.1，在「管理 mod」安装 Iris Shaders 1.9.6（自动安装 pinned Sodium 0.7.2），并在实例目录写入配置标记文件 `config\foxes-backup-e2e.toml`（`marker = "foxes-backup-e2e"`）。打开「游戏版本」页，在「备份与恢复」选择 `1.21.8-fabric-0.20.1` 并点「备份所选版本」：消息“已备份版本 1.21.8-fabric-0.20.1 到 backups\1.21.8-fabric-0.20.1-20270102-131316.zip（4 个文件，源大小 4.2 MB，压缩包 3.8 MB）。”，`backups` 目录生成 4,007,514 字节 zip（条目为 `1.21.8-fabric-0.20.1/` 下的版本 JSON、`config\foxes-backup-e2e.toml`、`mods\iris-fabric-1.9.6+mc1.21.8.jar` 2,742,813 字节、`mods\sodium-fabric-0.7.2+mc1.21.8.jar` 1,620,053 字节；版本 JSON `id` 仍为 `1.21.8-fabric-0.20.1`），列表出现该备份并显示“3.8 MB · 2027-01-02 13:13”。恢复目标留空点该备份的「恢复」：消息“已从备份 1.21.8-fabric-0.20.1-20270102-131316.zip 恢复为版本 1.21.8-fabric-0.20.1-restored（4 个文件，4.2 MB），已刷新版本列表。”，版本列表从 2 个变为 3 个并选中恢复出的版本；磁盘上 `versions\1.21.8-fabric-0.20.1-restored` 的版本 JSON 为 `1.21.8-fabric-0.20.1-restored.json`（`id` 已改写、`inheritsFrom=1.21.8`、`mainClass=net.fabricmc.loader.impl.launch.knot.KnotClient`），两个 mod 与配置标记文件内容一致，原实例 `1.21.8-fabric-0.20.1` 保持不变。回首页选择 `1.21.8-fabric-0.20.1-restored · Fabric`：启动目录 `versions\1.21.8-fabric-0.20.1-restored`、`mods：2 个`、启动前检查通过；启动后游戏日志 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1`、`Loading 17 mods:` 含 `- iris 1.9.6+mc1.21.8` 与 `- sodium 0.7.2+mc1.21.8`，窗口 `Minecraft* 1.21.8`，优雅关闭退出码 0；夹具已清理。
- **实例导出与重新导入端到端验证（Windows）**：全新夹具 `D:\FoxesExportE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesExportE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8 与 Fabric 0.20.1，在「管理 mod」安装 Iris Shaders 1.9.6（自动安装 pinned Sodium 0.7.2），并写入配置标记文件 `config\foxes-export-e2e.toml`（`marker = "foxes-export-e2e"`）。打开「游戏版本」页的「导出 Modrinth 整合包（.mrpack）」区，选择 `1.21.8-fabric-0.20.1`、填写名称 `Foxes Export E2E`、版本 `1.0.0`、输出路径 `D:\FoxesExportE2E\out\FoxesExportE2E.mrpack` 并点「导出整合包」：消息“已导出整合包「Foxes Export E2E 1.0.0」到 D:\FoxesExportE2E\out\FoxesExportE2E.mrpack：2 个 Modrinth 文件，0 个随包 mod，1 个覆盖文件（压缩包 911 B）。”，生成 911 字节 `.mrpack`（仅 2 个条目：`modrinth.index.json` 1,337 字节与 `overrides/config/foxes-export-e2e.toml` 28 字节，不含 mod jar）；索引 `formatVersion=1`、`game=minecraft`、`name=Foxes Export E2E`、`versionId=1.0.0`，`files` 为 `mods/iris-fabric-1.9.6+mc1.21.8.jar`（SHA1 `70fc97aa5eef2df2085a078ecb17d6bfce6756dd`、大小 2,742,813）与 `mods/sodium-fabric-0.7.2+mc1.21.8.jar`（SHA1 `ee58562bc918993d62ca457e46b2782fbdde3aaf`、大小 1,620,053），均带 SHA512、`env` 的 client/server 均为 `required` 与 Modrinth CDN 下载地址；`dependencies` 为 `minecraft=1.21.8`、`fabric-loader=0.20.1`。随后在「安装版本」页底部填写该 `.mrpack` 绝对路径、实例名留空并点「导入整合包」：消息“已导入整合包「Foxes Export E2E 1.0.0」到实例“Foxes Export E2E 1.0.0”（Minecraft 1.21.8 · Fabric 0.20.1）：下载 2 个文件（4.2 MB），跳过 0 个已有文件，忽略 0 个不支持的文件，解压 1 个覆盖文件。可回到首页选择该实例启动。”；新实例 `versions\Foxes Export E2E 1.0.0` 的版本 JSON `id=Foxes Export E2E 1.0.0`、`inheritsFrom=1.21.8`、Fabric `mainClass`，两个 mod jar 的大小与 SHA1 与索引一致，配置标记文件内容一致。回首页选择 `Foxes Export E2E 1.0.0 · Fabric`（启动目录 `versions\Foxes Export E2E 1.0.0`、`mods：2 个`、启动前检查通过）启动：游戏日志 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1`、`Loading 17 mods:` 含 `- iris 1.9.6+mc1.21.8` 与 `- sodium 0.7.2+mc1.21.8`，窗口 `Minecraft* 1.21.8`，优雅关闭退出码 0；夹具已清理。
- **版本重命名端到端验证（Windows）**：全新夹具 `D:\FoxesRenameE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesRenameE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8 与 Fabric 0.20.1，在「管理 mod」安装 Iris Shaders 1.9.6（自动安装 pinned Sodium 0.7.2）、写入配置标记 `config\foxes-rename-e2e.toml`（`marker = "foxes-rename-e2e"`），并在首页「启动设置」为 `1.21.8-fabric-0.20.1` 保存专属启动选项（内存 1536–2560 MB、窗口 1024×576、额外 JVM 参数 `-Dfoxes.rename.e2e=1`），`home\config\version-launch-options.json` 出现该键。打开「游戏版本」页的「重命名版本」区：选择原版 `1.21.8`、新名 `1.21.8-custom` 点「重命名版本」被拒绝并显示“有其它版本继承自该版本（1.21.8-fabric-0.20.1），重命名会破坏它们的继承关系；请先重命名或移除这些版本。”，两个版本目录保持不变；选择 `1.21.8-fabric-0.20.1`、新名 `1.21.8` 被拒绝并显示“目标版本“1.21.8”已存在，请更换版本名或先移除该版本。”；改为 `1.21.8-fabric-custom` 后点「重命名版本」：消息“已把版本 1.21.8-fabric-0.20.1 重命名为 1.21.8-fabric-custom（versions/1.21.8-fabric-custom），已刷新版本列表。该版本的专属启动设置已一并迁移。”，版本卡片与下拉框刷新为 `1.21.8-fabric-custom · Fabric` 并选中。核对磁盘：`versions\1.21.8-fabric-0.20.1` 已不存在；`versions\1.21.8-fabric-custom` 中版本 JSON 改名为 `1.21.8-fabric-custom.json` 且 `id=1.21.8-fabric-custom`、`inheritsFrom=1.21.8`、Fabric `mainClass`、8 个库，2 个 mod（Iris 2,742,813 字节 SHA1 `70fc97aa…`、Sodium 1,620,053 字节 SHA1 `ee58562b…`）与配置标记内容不变，原版 `1.21.8` 保持不变，`version-launch-options.json` 的键迁移为 `1.21.8-fabric-custom` 且值不变，无 `.tmp`/`.part` 残留。回首页选择 `1.21.8-fabric-custom · Fabric`：启动目录 `versions\1.21.8-fabric-custom`、`mods：2 个`、启动前检查通过、启动选项显示“按版本覆盖 · 内存 1536–2560 MB，GC G1，窗口 1024×576，额外 JVM 参数 1 项”；启动后进程命令行含 `-Xms1536m -Xmx2560m --width 1024 --height 576 -Dfoxes.rename.e2e=1` 与 `--gameDir ...\1.21.8-fabric-custom`，游戏日志 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1`、`Loading 17 mods:` 含 `- iris 1.9.6+mc1.21.8` 与 `- sodium 0.7.2+mc1.21.8`，窗口 `Minecraft* 1.21.8`，优雅关闭退出码 0；夹具已清理。
- **资源包管理端到端验证（Windows）**：全新夹具 `D:\FoxesPacksE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesPacksE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8 与 Fabric 0.20.1；从客户端 jar 的 `version.json` 读到 `pack_version.resource=64`，据此制作 `FoxesE2EPack.zip`（312 字节，根目录含 `pack.mcmeta`）、`Bogus.zip`（无 `pack.mcmeta`）与文件夹资源包 `FoxesFolderPack`（放入实例 `resourcepacks/`）。打开侧边栏「资源包」页并选择 `1.21.8-fabric-0.20.1`：初始列出 `FoxesFolderPack`（未启用 · 文件夹 · 82 B）；在「导入资源包（.zip）」填写 `D:\FoxesPacksE2E\FoxesE2EPack.zip` 点「导入资源包」：消息“已导入资源包 FoxesE2EPack.zip（312 B）。可点击「启用」使其随游戏加载。”，列表变为 2 项（0 个已启用）；点 `FoxesE2EPack.zip` 的「启用」→ 消息“已启用资源包 FoxesE2EPack.zip。”；点 `FoxesFolderPack` 的「启用」→ 消息“已启用资源包 FoxesFolderPack。”，计数“共 2 个资源包（2 个已启用）”，磁盘 `options.txt` 写入 `resourcePacks:["vanilla","file/FoxesE2EPack.zip","file/FoxesFolderPack"]`。回首页选择 `1.21.8-fabric-0.20.1 · Fabric` 启动：游戏日志 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1` 与 `Reloading ResourceManager: vanilla, file/FoxesE2EPack.zip, file/FoxesFolderPack`，标题画面 `Minecraft* 1.21.8`，优雅关闭退出码 0；游戏退出后 `options.txt`（148 行）仍保留 `resourcePacks:["vanilla","file/FoxesE2EPack.zip","file/FoxesFolderPack"]` 与 `incompatibleResourcePacks:[]`。回到「资源包」页点 `FoxesE2EPack.zip` 的「禁用」→ 消息“已禁用资源包 FoxesE2EPack.zip。”，`options.txt` 变为 `resourcePacks:["vanilla","file/FoxesFolderPack"]`；再尝试导入同名 `FoxesE2EPack.zip` 被拒绝并提示“resourcepacks 中已存在同名资源包：FoxesE2EPack.zip。请先删除或重命名原文件。”，导入 `Bogus.zip` 被拒绝并提示“所选文件不是有效的资源包：压缩包根目录缺少 pack.mcmeta。”；再次启动：日志 `Reloading ResourceManager: vanilla, file/FoxesFolderPack`（zip 不再加载）、退出码 0。删除 `FoxesFolderPack`：点「删除」→「确认删除文件夹」（显示“将删除该文件夹及其中的所有文件，并从 options.txt 移除其条目，无法恢复。”）→ 消息“已删除资源包 FoxesFolderPack。”，文件夹消失、`options.txt` 为 `resourcePacks:["vanilla"]`；再删除 `FoxesE2EPack.zip`（「删除」→「确认删除」）→ 消息“已删除资源包 FoxesE2EPack.zip。”，列表显示空提示、`resourcepacks/` 为空；夹具已清理。
- **版本回收站端到端验证（Windows）**：全新夹具 `D:\FoxesTrashE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesTrashE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8（4363 个文件，单实例），写入实例 `config\foxes-trash-e2e.toml`（`marker = "foxes-trash-e2e"`，27 字节）与 `saves\FoxesWorld\level.dat`（16 字节），并在首页「启动设置」保存 `1.21.8` 的专属覆盖（内存 1536–2560 MB、GC G1、额外 JVM 参数 `-Dfoxes.trash.e2e=1`，`version-launch-options.json` 写入该版本）。首页点「删除版本」：确认文案说明“将把 versions/1.21.8 目录移到游戏目录的 trash/ 回收站（可在「游戏版本」页恢复或永久删除）…该版本的启动设置会保留”，确认后状态“已删除版本 1.21.8（已移到回收站，可在「游戏版本」页恢复）。”；`versions` 为空，`trash\1.21.8-20270102-170224\1.21.8` 保留 4 个文件（`1.21.8.jar` 29,525,242 字节、`1.21.8.json` 43,783 字节、`config\foxes-trash-e2e.toml`、`saves\FoxesWorld\level.dat`，合计 29,569,068 字节 / 28.2 MB），`version-launch-options.json` 仍含 `"1.21.8"`，后端日志“已将版本移到回收站：versions/1.21.8 → trash/1.21.8-20270102-170224（4 个文件，29569068 字节）”。打开「游戏版本」页：回收站卡片列出“版本 1.21.8”与“28.2 MB · 2027-01-02 17:02 · 1.21.8-20270102-170224”及「恢复」「永久删除」按钮；点「恢复」后消息“已从回收站恢复版本 1.21.8（4 个文件，28.2 MB），已刷新版本列表。”，版本列表回到 1 个版本且三个下拉框均为 `1.21.8 · 原版`，回收站显示空提示，`versions\1.21.8` 的 jar/JSON/配置/存档原样保留、`trash` 为空、专属启动设置仍在。回首页启动恢复出的实例：启动目录 `versions\1.21.8`、启动选项“按版本覆盖 · 内存 1536–2560 MB，GC G1，窗口 游戏默认，额外 JVM 参数 1 项”、启动前检查通过；进程命令行含 `-Xms1536`、`-Xmx2560`、`-Dfoxes.trash.e2e=1` 与 `--gameDir "D:\FoxesTrashE2E\game\versions\1.21.8"`，游戏日志 `Setting user: Foxes`、`Reloading ResourceManager: vanilla`，窗口 `Minecraft 1.21.8`，优雅关闭退出码 0（日志“游戏已启动：1.21.8，PID 19980”“游戏进程退出：1.21.8，退出码 0”，界面“游戏进程已退出（退出码 0）。”）。游戏退出后再次在首页删除同一版本：进入新条目 `trash\1.21.8-20270102-170417`（游戏写入日志等后共 83 个文件、50,030,222 字节 / 47.7 MB）；「游戏版本」页回收站卡片显示“47.7 MB · 2027-01-02 17:04 · 1.21.8-20270102-170417”，点「永久删除」出现「确认永久删除」「取消」与提示“将永久删除回收站条目 1.21.8-20270102-170417（版本 1.21.8 的所有文件），无法恢复；不会删除已安装的版本。”，点「确认永久删除」后消息“已永久删除回收站条目 1.21.8-20270102-170417（版本 1.21.8）。”、回收站空提示、`trash` 与 `versions` 均为空，`version-launch-options.json` 变为 `{"versions": {}}`（日志“已永久删除回收站条目：trash/1.21.8-20270102-170417”“已清除版本 1.21.8 的启动设置覆盖”）；夹具已清理。
- **Mod 管理端到端验证（Windows）**：在全新夹具中经安装页安装原版 1.21.8 与 Fabric 0.20.1，并从维护者本机 `EndlessMC` 只读复制 4 个 mod（Fabric API、Sodium、Lithium、FerriteCore）到实例 mods 目录（源目录仍为 53 个 jar）。首页显示 `mods：4 个`；打开「管理 mod」列出 4 个已启用 mod（fabric-api、sodium、ferritecore、lithium），基线启动日志显示 `Loading 50 mods:`、退出码 0。点击 Sodium 的「禁用」后磁盘文件重命名为 `.jar.disabled`，首页显示 `mods：3 个`、面板显示“共 4 个 mod：3 个已启用，1 个已禁用。”；点击 Lithium 的「删除」→ 行内「确认删除」后文件被删除，面板显示“共 3 个 mod：2 个已启用，1 个已禁用。”、首页显示 `mods：2 个`。再次启动日志显示 `Loading 48 mods:`，顶层加载列表为 fabric-api、fabricloader、ferritecore、java、minecraft，**不再出现 sodium 与 lithium**，退出码 0。随后点击 Sodium 的「启用」，文件恢复为 `.jar`、面板显示“共 3 个 mod：3 个已启用，0 个已禁用。”、首页 `mods：3 个`。夹具已清理；
- **启动选项端到端验证（Windows）**：在全新夹具中通过安装页（BMCLAPI）安装原版 1.21.8 后，在设置页把窗口设为 960×540、GC 选择「ZGC（低延迟）」、额外 JVM 参数填入 `-Dfile.encoding=UTF-8 -Dfoxes.e2e=launch-options` 并保存；保存前先验证只填宽度并写 `-Xmx2G` 会被拒绝并显示中文错误（不写入文件）。首页启动后进程命令行确认包含 `-Xms1024m -Xmx2048m -XX:+UseZGC -Dfile.encoding=UTF-8 -Dfoxes.e2e=launch-options --width 960 --height 540`；游戏窗口外框 962×572（客户区 960×540），进入标题画面并优雅关闭，退出码 0；夹具已清理；
- **按版本启动设置端到端验证（Windows）**：全新夹具经安装页（BMCLAPI）安装原版 1.21.8，全局为内存 1024–2048 MB、默认窗口、G1、无额外参数；首页摘要显示“启动选项：跟随全局 · 内存 1024–2048 MB，GC G1，窗口 游戏默认，额外 JVM 参数 0 项”。打开「启动设置」把当前版本改为内存 1536–2560 MB、窗口 1024×576、ParallelGC、额外 JVM 参数 `-Dfoxes.e2e=version-options` 并保存：`home\config\version-launch-options.json` 写入该版本条目，`settings.json` 保持全局值不变，摘要变为“按版本覆盖 …”，出现「恢复全局」。重启启动器后摘要与面板字段仍为覆盖值；启动后进程命令行确认包含 `-Xms1536m -Xmx2560m -XX:+UseParallelGC -Dfoxes.e2e=version-options --width 1024 --height 576`，游戏窗口外框 1026×608（客户区 1024×576），进入标题画面并优雅关闭，退出码 0。随后点「恢复全局」：覆盖文件变为 `{"versions": {}}`、面板字段回到全局值、摘要回到“跟随全局”；再次启动的命令行只含 `-Xms1024m -Xmx2048m`，不含 ParallelGC、额外参数与 `--width/--height`，窗口外框恢复默认 856×512，退出码 0。夹具已清理；
- **全屏启动端到端验证（Windows）**：全新夹具经安装页（BMCLAPI）安装原版 1.21.8 后，在首页「启动设置」勾选「全屏启动（忽略窗口宽高；使用显示器当前分辨率）」并保存（窗口字段仍填 1024×576 以验证被忽略）：`home\config\version-launch-options.json` 写入 `"launchFullscreen": true`，摘要显示“按版本覆盖 · 内存 1024–2048 MB，GC G1，窗口 全屏，额外 JVM 参数 0 项”。启动后进程命令行含 `--fullscreen`、不含 `--width`/`--height`，游戏窗口外框为整屏 `1366×768`（显示器分辨率），进入标题画面并优雅关闭，退出码 0。点「恢复全局」后覆盖文件为 `{"versions": {}}`、摘要回到“跟随全局 · … 窗口 游戏默认”；在设置页勾选「全屏启动（忽略窗口宽高；使用显示器当前分辨率）」并保存，`settings.json` 写入 `"launchFullscreen": true`、首页摘要显示“跟随全局 · … 窗口 全屏 …”，再次启动命令行同样含 `--fullscreen`、无 `--width`/`--height`，窗口为整屏 1366×768，退出码 0；夹具已清理；
- **启动前自动补全端到端验证（Windows）**：全新夹具经安装页（BMCLAPI）安装原版 1.21.8 后，删除 `libraries\org\lwjgl\lwjgl\3.3.3\lwjgl-3.3.3.jar`（785,029 字节，SHA1 `29589B5F87ED335A6C7E7EE6A5775F81F97ECB84`）并刷新首页：默认（自动补全关闭）显示“启动前检查：发现 1 个问题，可补全资源”、`启动游戏` 禁用、可手动「补全资源」。在设置页勾选「启动前自动补全缺失或损坏的资源」并保存（`settings.json` 写入 `"autoRepairBeforeLaunch": true`）后回到首页：预检卡片显示“已开启启动前自动补全：点击「启动游戏」会先补全缺失文件，再继续启动。”，状态栏显示“先补全再启动”，`启动游戏` 可用。点击「启动游戏」后自动补全只下载 1 个文件（785,029 字节、跳过 4357 个已有文件），`lwjgl-3.3.3.jar` 恢复且 SHA1 与删除前一致；日志显示“启动前检查发现缺少运行文件，已开启自动补全：先补全资源，再启动游戏。”、“启动前自动补全 1.21.8 的缺失资源…”、“资源补全完成：新增 1 个文件，跳过 4357 个已有文件。”与“资源已自动补全，正在启动游戏…”，随后游戏（PID 41140）进入 `Minecraft 1.21.8` 标题画面，优雅关闭后退出码 0，首页恢复“启动前检查通过”。夹具已清理；
- **Modrinth 搜索与安装端到端验证（Windows）**：全新夹具 `D:\FoxesModrinthE2E` 以 `FOXESLAUNCHER_HOME` 启动（实际游戏目录为便携默认 `home\.minecraft`），经安装页（BMCLAPI）安装原版 1.21.8 与 Fabric 0.20.1 后，在首页选择 `1.21.8-fabric-0.20.1 · Fabric` 并打开「管理 mod」：面板显示「从 Modrinth 安装 mod」及筛选条件“Fabric · Minecraft 1.21.8；安装到 versions/1.21.8-fabric-0.20.1/mods”。搜索 `sodium` 真实返回 8 项（Sodium、Sodium Extra、Reese's Sodium Options 等），Sodium 显示作者 jellysquid3 与 272,930,085 次下载。点击 Sodium 的「安装最新版」后：`sodium-fabric-0.7.3+mc1.21.8.jar` 写入 `versions\1.21.8-fabric-0.20.1\mods`（1,621,285 字节，SHA1 `c9ed2b00385ea191e81ea4da51c008755fe90a26`，与 Modrinth 记录一致）；面板显示“共 1 个 mod：1 个已启用，0 个已禁用。”、首页 `mods：1 个`、按钮变为「已安装」；日志记录“已从 Modrinth 安装 mod：sodium-fabric-0.7.3+mc1.21.8.jar（mc1.21.8-0.7.3-fabric，1621285 字节）”。随后点击「启动游戏」，窗口标题 `Minecraft* 1.21.8`；游戏日志 `versions\1.21.8-fabric-0.20.1\logs\latest.log` 显示 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1`、`Loading 12 mods:` 含 `- sodium 0.7.3+mc1.21.8` 及 `Loaded configuration file for Sodium: 42 options available`；优雅关闭后退出码 0。夹具已清理；
- **Modrinth 必需依赖自动安装端到端验证（Windows）**：全新夹具 `D:\FoxesModrinthDepsE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesModrinthDepsE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8 与 Fabric 0.20.1 后，在 `1.21.8-fabric-0.20.1 · Fabric` 的「管理 mod」中搜索 `iris` 并安装 Iris Shaders：自动先安装 pinned 依赖 Sodium 0.7.2（`sodium-fabric-0.7.2+mc1.21.8.jar`，1,620,053 字节，SHA1 `ee58562bc918993d62ca457e46b2782fbdde3aaf`），再安装 Iris 1.9.6+1.21.8-fabric（`iris-fabric-1.9.6+mc1.21.8.jar`，2,742,813 字节，SHA1 `70fc97aa5eef2df2085a078ecb17d6bfce6756dd`）；界面显示“已安装 Iris Shaders 1.9.6+1.21.8-fabric（iris-fabric-1.9.6+mc1.21.8.jar，2.6 MB）。 必需依赖：Sodium mc1.21.8-0.7.2-fabric；可选/嵌入依赖不会自动安装，请按 mod 说明处理。”。再搜索 `modmenu` 并安装 Mod Menu 15.0.2（`modmenu-15.0.2.jar`，1,087,256 字节，SHA1 `25230ceed86d58915532d935bae6132364b530eb`）：自动安装 Text Placeholder API 2.7.2+1.21.8（`placeholder-api-2.7.2+1.21.8.jar`，263,060 字节，SHA1 `f538eec8d6ec2e1af3c9e8ee73e4a4787abcd9cc`）与 Fabric API 0.136.1+1.21.8（`fabric-api-0.136.1+1.21.8.jar`，2,269,700 字节，SHA1 `56a377bdbf4d83a90d6863ca91b4776f7f09a46b`），状态“已安装 mod：Mod Menu 15.0.2（含 2 个必需依赖）。”。5 个 jar 的 SHA1/大小均与 Modrinth 记录一致；面板“共 5 个 mod：5 个已启用，0 个已禁用。”、首页 `mods：5 个`。随后启动游戏：日志 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1`、`Loading 54 mods:` 含 `- fabric-api 0.136.1+1.21.8`、`- iris 1.9.6+mc1.21.8`、`- modmenu 15.0.2`、`- placeholder-api 2.7.2+1.21.8`、`- sodium 0.7.2+mc1.21.8`，窗口 `Minecraft* 1.21.8`，优雅关闭后退出码 0；夹具已清理；
- **Modrinth 更新检查与安全更新端到端验证（Windows）**：全新夹具 `D:\FoxesUpdateE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesUpdateE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8 与 Fabric 0.20.1 后，把 Modrinth 上的旧版 `sodium-fabric-0.7.2+mc1.21.8.jar`（1,620,053 字节，SHA1 `ee58562bc918993d62ca457e46b2782fbdde3aaf`）放入 `versions\1.21.8-fabric-0.20.1\mods`。在首页选择 `1.21.8-fabric-0.20.1 · Fabric` 并打开「管理 mod」，点「检查更新」：界面显示“发现 1 个可用更新（已检查 1 个已启用 jar，识别 1 个 Modrinth mod）。”与“当前 sodium-fabric-0.7.2+mc1.21.8.jar → 最新 mc1.21.8-0.7.3-fabric（sodium-fabric-0.7.3+mc1.21.8.jar）”。点「更新」后提示“已更新 Sodium 至 mc1.21.8-0.7.3-fabric（sodium-fabric-0.7.3+mc1.21.8.jar，1.5 MB），旧文件 sodium-fabric-0.7.2+mc1.21.8.jar 已移除。”，按钮变为「已更新」；目录中只剩 `sodium-fabric-0.7.3+mc1.21.8.jar`（1,621,285 字节，SHA1 `c9ed2b00385ea191e81ea4da51c008755fe90a26`，与 Modrinth 记录一致），面板“共 1 个 mod：1 个已启用，0 个已禁用。”、首页 `mods：1 个`。随后启动游戏：日志 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1`、`Loading 12 mods:` 含 `- sodium 0.7.3+mc1.21.8`，窗口 `Minecraft* 1.21.8`，优雅关闭后退出码 0；再次点「检查更新」显示“未发现可用更新：已检查 1 个已启用 jar，识别 1 个 Modrinth mod。”且更新列表清空；夹具已清理；
- **Modrinth 历史版本选择端到端验证（Windows）**：全新夹具 `D:\FoxesVersionE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesVersionE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8 与 Fabric 0.20.1；在首页 `1.21.8-fabric-0.20.1 · Fabric` 打开「管理 mod」，搜索 `sodium` 后点击第一项 Sodium 的「历史版本」：版本列表按接口顺序显示 4 个兼容版本——`mc1.21.8-0.7.3-fabric`（正式版 · 1.5 MB · 2025-11-11 · `sodium-fabric-0.7.3+mc1.21.8.jar`）、`mc1.21.8-0.7.2-fabric`（2025-10-10）、`mc1.21.8-0.7.0-fabric`、`mc1.21.6-0.6.13-fabric`，每项带「安装」按钮。点击 0.7.2 的「安装」后：消息“已安装 Sodium mc1.21.8-0.7.2-fabric（sodium-fabric-0.7.2+mc1.21.8.jar，1.5 MB）。”，状态“已安装 mod：Sodium mc1.21.8-0.7.2-fabric。”，日志“已从 Modrinth 安装 mod：Sodium mc1.21.8-0.7.2-fabric（sodium-fabric-0.7.2+mc1.21.8.jar，1620053 字节）。”；版本列表中 0.7.2 变为「已安装」，0.7.3 仍为「安装」；`mods` 目录只有 `sodium-fabric-0.7.2+mc1.21.8.jar`（1,620,053 字节，SHA1 `ee58562bc918993d62ca457e46b2782fbdde3aaf`），未安装 0.7.3；首页 `mods：1 个`。启动该实例：游戏日志 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1`、`Loading 12 mods:` 含 `- sodium 0.7.2+mc1.21.8`，窗口 `Minecraft* 1.21.8`，优雅关闭后退出码 0；夹具已清理；
- **Modrinth 重复 mod 检测与清理端到端验证（Windows）**：全新夹具 `D:\FoxesDupE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesDupE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8 与 Fabric 0.20.1；在首页 `1.21.8-fabric-0.20.1 · Fabric` 的「管理 mod」中搜索 `sodium`，先点「安装最新版」安装 0.7.3（`sodium-fabric-0.7.3+mc1.21.8.jar`，1,621,285 字节，SHA1 `c9ed2b00385ea191e81ea4da51c008755fe90a26`），再点「历史版本」安装 0.7.2（`sodium-fabric-0.7.2+mc1.21.8.jar`，1,620,053 字节，SHA1 `ee58562bc918993d62ca457e46b2782fbdde3aaf`），此时 `mods` 目录同时存在两个已启用文件、首页显示 `mods：2 个`。点「检测重复 mod」：显示“发现 1 组重复 mod（已扫描 2 个已启用 jar，识别 2 个 Modrinth mod）…”，Sodium 组显示“同时启用 2 个版本”，按发布时间倒序列出 `mc1.21.8-0.7.3-fabric`（2025-11-11）与 `mc1.21.8-0.7.2-fabric`（2025-10-10），每项带「删除」按钮；日志“Modrinth 重复 mod 检查完成：扫描 2 个已启用 jar，识别 2 个 Modrinth mod，发现 1 组重复”。在 0.7.2 行点「删除」出现「确认删除」/「取消」（0.7.3 行仍为「删除」），点「确认删除」后：消息“已删除重复 mod 文件 sodium-fabric-0.7.2+mc1.21.8.jar；Sodium 仅保留 sodium-fabric-0.7.3+mc1.21.8.jar。”，状态“已删除重复 mod 文件 sodium-fabric-0.7.2+mc1.21.8.jar。”，重复组从列表消失，`mods` 目录仅剩 `sodium-fabric-0.7.3+mc1.21.8.jar`（SHA1 与安装时一致），首页 `mods：1 个`，mod 列表“共 1 个 mod：1 个已启用，0 个已禁用。”。启动该实例：日志 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1`、`Loading 12 mods:` 含 `- sodium 0.7.3+mc1.21.8`，窗口 `Minecraft* 1.21.8`，优雅关闭退出码 0；夹具已清理。
- **Modrinth 缺失依赖检查与补装端到端验证（Windows）**：全新夹具 `D:\FoxesDepE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesDepE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8 与 Fabric 0.20.1；在首页 `1.21.8-fabric-0.20.1 · Fabric` 的「管理 mod」中搜索 `iris` 并点「安装最新版」：自动先安装 pinned 的 `sodium-fabric-0.7.2+mc1.21.8.jar`（1,620,053 字节，SHA1 `ee58562bc918993d62ca457e46b2782fbdde3aaf`），再安装 `iris-fabric-1.9.6+mc1.21.8.jar`（2,742,813 字节，SHA1 `70fc97aa5eef2df2085a078ecb17d6bfce6756dd`），消息“已安装 Iris Shaders 1.9.6+1.21.8-fabric（iris-fabric-1.9.6+mc1.21.8.jar，2.6 MB）。 必需依赖：Sodium mc1.21.8-0.7.2-fabric；…”，首页 `mods：2 个`。随后在 Mod 列表删除 `sodium-fabric-0.7.2+mc1.21.8.jar`（内联确认；`mods` 目录仅剩 iris、首页 `mods：1 个`），点「检查依赖」：显示“发现 1 个缺失的必需依赖（已扫描 1 个已启用 jar，识别 1 个 Modrinth mod）：缺少依赖的 mod 可能无法正常加载，建议补装。”，Sodium 卡片显示“被 iris-fabric-1.9.6+mc1.21.8.jar 依赖（固定版本 pJRT8Zxt）”与「安装」按钮，状态“发现 1 个缺失的必需依赖。”，日志“Modrinth 依赖检查完成：扫描 1 个已启用 jar，识别 1 个 Modrinth mod，发现 1 个缺失的必需依赖”。点「安装」：补装 pinned 的 `sodium-fabric-0.7.2+mc1.21.8.jar`（1,620,053 字节，SHA1 与 Iris 的依赖一致；未装 0.7.3），消息“已安装缺失依赖 Sodium mc1.21.8-0.7.2-fabric（sodium-fabric-0.7.2+mc1.21.8.jar，1.5 MB）。”，状态“已安装缺失依赖：Sodium mc1.21.8-0.7.2-fabric。”，日志“已从 Modrinth 安装缺失依赖：Sodium mc1.21.8-0.7.2-fabric（sodium-fabric-0.7.2+mc1.21.8.jar，1620053 字节）。”，该项变为「已安装」，`mods` 目录恢复两个文件、首页 `mods：2 个`。启动该实例：日志 `Loading Minecraft 1.21.8 with Fabric Loader 0.20.1`、`Loading 17 mods:` 含 `- iris 1.9.6+mc1.21.8` 与 `- sodium 0.7.2+mc1.21.8`，窗口 `Minecraft* 1.21.8`，优雅关闭退出码 0；夹具已清理。
- **Modrinth 整合包导入端到端验证（Windows）**：全新夹具 `D:\FoxesPackE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesPackE2E\game`），把 Modrinth 上真实的 Fabulously Optimized 6.5.0 `.mrpack`（177,589 字节，SHA1 `1a4bbb5303d79251a946771527b0056fd61ffbe8`；索引声明 Minecraft 1.21.1 + `fabric-loader` 0.19.3、50 个文件约 44 MB、63 个覆盖文件）放入夹具。在「安装版本」页底部填写路径、实例名留空并点「导入整合包」：首次在安装 Minecraft 1.21.1（3,890 个文件）与 Fabric 0.19.3 后，下载第 22/50 个文件 `mods/fabricskyboxes-0.7.4+mc1.21.jar` 时遇到一次 `cdn.modrinth.com` 网络错误（界面“导入整合包失败：下载整合包文件 … 失败：网络错误：An error occurred while sending the request.”），已下载的 21 个文件保留；再次点击导入后显示“跳过 21 个已有文件”、下载其余 29 个文件（14.1 MB），最终状态“已导入整合包「Fabulously Optimized 6.5.0」到实例“Fabulously Optimized 6.5.0”（Minecraft 1.21.1 · Fabric 0.19.3）：下载 29 个文件（14.1 MB），跳过 21 个已有文件，忽略 0 个不支持的文件，解压 63 个覆盖文件。可回到首页选择该实例启动。”。核对磁盘：索引的 50 个文件全部存在且大小/SHA1 与索引一致（48 个 mod jar + 2 个资源包；overrides 另含 1 个资源包，共 3 个），63 个覆盖文件内容与 `overrides/` 完全一致，版本 JSON `inheritsFrom=1.21.1`、`mainClass=net.fabricmc.loader.impl.launch.knot.KnotClient`、8 个库，`mods` 含 sodium 0.6.13、lithium 0.15.3、iris 1.8.8、fabric-api 0.116.12、modmenu 11.0.4。回首页选择 `Fabulously Optimized 6.5.0 · Fabric`（显示 `mods：48 个`、预检通过）并启动：游戏日志 `Loading Minecraft 1.21.1 with Fabric Loader 0.19.3`、`Loading 151 mods:` 含 fabric-api、sodium、sodium-extra、lithium、iris，窗口 `Minecraft* 1.21.1` 标题画面显示“Fabulously Optimized 6.5.0 / Minecraft 1.21.1/Foxes/Fabric（44 个模组）”，优雅关闭后退出码 0；夹具（含下载的游戏与整合包文件）已清理；
- **外置登录（Yggdrasil / authlib-injector）端到端验证（Windows）**：全新夹具 `D:\FoxesAuthE2E`（`FOXESLAUNCHER_HOME` 便携模式，游戏目录 `D:\FoxesAuthE2E\game`）经安装页（BMCLAPI）安装原版 1.21.8，并使用本地 mock Yggdrasil（`http://127.0.0.1:18766`，仅用于测试）与真实 authlib-injector 1.2.8。设置页选择「外置登录（Yggdrasil / authlib-injector）」并填写 API 根地址、邮箱 `player@example.com` 后：**错误密码** → mock 返回 403，界面显示“外置登录失败：邮箱/用户名或密码错误，或该账号无权登录。”；**正确密码** → 官方元数据下载并校验 `authlib-injector-1.2.8.jar`（349,681 字节，SHA256 `9c7f4343e6c82034958ffb48c14a2cb0c85928be7283103ce17da00c6d5a7b10`，缓存于 `home\data\authlib-injector`），界面显示“已登录：AuthProbe。请点击「保存设置」保存账号模式与服务器后再启动。”；保存后 `settings.json` 写入 `"accountMode": "externalYggdrasil"`、`"externalAuthServer": "http://127.0.0.1:18766"`、`"externalEmail": "player@example.com"`，不含密码/令牌。重启启动器后登录状态未保留：首页显示“外置登录 / 外置账号 · 未登录”、提示“外置账号尚未登录：请到「设置」→「账号」登录后再启动。”且 `启动游戏` 禁用；重新登录（复用缓存，不重复下载）后显示“已登录：AuthProbe。返回首页即可启动。”。启动 1.21.8 后进程命令行确认包含 `-Dauthlibinjector.noLogFile`、`-javaagent:"D:\FoxesAuthE2E\home\data\authlib-injector\authlib-injector-1.2.8.jar"=http://127.0.0.1:18766`、`--username AuthProbe`、`--uuid 11111111-2222-3333-4444-555555555555`、`--userType msa`（访问令牌存在但不输出）；游戏日志显示 `Environment: Environment[sessionHost=http://127.0.0.1:62923/https/sessionserver.mojang.com, servicesHost=...]` 与 `Setting user: AuthProbe`，窗口 `Minecraft 1.21.8`，优雅关闭后退出码 0；游戏目录未生成 `authlib-injector.log`；对 `home` 配置与日志扫描未发现测试密码或访问令牌。mock 日志确认登录、启动各认证一次并请求元数据与 profile。随后点击「退出登录」→ 首页回到“外置账号 · 未登录”且启动禁用。夹具、mock 与临时文件已清理；
- **三平台 CI 已通过**：Windows / Linux / macOS 均完成构建、1101 项测试、自包含发布与产物上传，最新结果见 [Actions 工作流](https://github.com/FoxesLauncher/FoxesLauncher-Desktop/actions/workflows/ci.yml)。

**尚未验证**：微软正版账号（Microsoft OAuth）、真实第三方 Yggdrasil 认证服务器（外置登录目前只以本地 mock Yggdrasil + 真实 authlib-injector 验证）、Linux/macOS 真机游戏启动、OptiFine / LiteLoader 加载器安装、旧版原版、CurseForge 整合包，以及后台自动修复。NeoForge 目前只在 Windows 上实测了 1.21.8 + 21.8.57（元数据、安装器与依赖都走 ForgeCDN，需要该镜像可达）；其它 Minecraft 版本的版本前缀映射仅由单元测试覆盖。已有版本 JSON 自带的 Fabric / Quilt / Forge / NeoForge 等加载器无需“注入”即可随版本启动（已用 Fabric、Forge、Quilt 与 NeoForge 验证）；目前可安装的加载器为 Fabric、Quilt、Forge 与 NeoForge。Modrinth 真实网络只在 Windows 上实测了 Fabric 1.21.8：Sodium 0.7.3，以及 Iris（pinned Sodium 0.7.2）与 Mod Menu（Fabric API、Text Placeholder API）的依赖自动安装与游戏加载，以及 Sodium 0.7.2 → 0.7.3 的更新检查、安全替换与更新后再次检查无更新、通过「历史版本」安装 Sodium 0.7.2（非最新版）并随游戏加载，同一实例同时启用 Sodium 0.7.2 与 0.7.3 时「检测重复 mod」列出 1 组重复、确认删除 0.7.2 后仅剩 0.7.3 并随游戏加载，以及删除 Iris 依赖的 Sodium 0.7.2 后「检查依赖」列出 1 个缺失依赖（固定版本 pJRT8Zxt）并补装回 pinned 0.7.2、Iris + Sodium 0.7.2 随游戏加载；另外实测了 Fabulously Optimized 6.5.0 整合包导入（Fabric 1.21.1 + 0.19.3，50 个文件/63 个覆盖文件校验一致，游戏 `Loading 151 mods:`、退出码 0）；实例备份与恢复只在 Windows 上实测了 Fabric 1.21.8 实例（Iris + Sodium 0.7.2 + 配置标记文件，恢复到新版本名并启动退出码 0）；实例导出与重新导入只在 Windows 上实测了 Fabric 1.21.8 + Iris 1.9.6 + Sodium 0.7.2（导出 911 字节 `.mrpack` 后导入为 `Foxes Export E2E 1.0.0` 并启动 `Loading 17 mods:`、退出码 0）；版本重命名只在 Windows 上实测了 Fabric 1.21.8 + Iris 1.9.6 + Sodium 0.7.2（含启动设置迁移、命令行参数核对与启动退出码 0）；资源包启用/禁用只在 Windows 上实测了 Fabric 1.21.8（zip 与文件夹资源包随游戏加载、禁用 zip 后不再加载、退出码 0，导入/删除/错误路径均经界面验证）；版本回收站只在 Windows 上实测了原版 1.21.8（删除移到 trash/、回收站恢复并保留启动设置与实例文件、恢复后启动退出码 0、再次删除后永久删除并清理启动设置）；其它加载器、版本、依赖组合与失败路径由单元测试覆盖。详见[路线图](docs/roadmap.md)。

## 界面预览

![首页](docs/images/home.png)

![Fabric 实例](docs/images/fabric.png)

![游戏版本](docs/images/versions.png)

![安装版本](docs/images/install.png)

![设置](docs/images/settings.png)

## 已实现与未实现

| 能力 | 状态 |
| --- | --- |
| 解决方案分层、集中包版本管理、统一代码规范 | ✅ |
| Avalonia 12 Fluent 2 外壳与四页导航（首页 / 游戏版本 / 安装版本 / 设置） | ✅ |
| 设置读写、校验、原子落盘、`FOXESLAUNCHER_HOME` 便携模式 | ✅ |
| ProjBobcat 版本扫描、加载器识别（含自包含实例的 `mainClass`/`libraries` 判断）、损坏版本提示 | ✅ |
| Java 发现 / 探测 / 按版本要求自动选择 / 手动指定 | ✅ |
| 离线/外置登录启动、启动前文件自检、实时启动与游戏日志、退出码、运行状态恢复 |（合成版本 + 模拟 Java 验证；真实原版、Fabric、Quilt、Forge 与 NeoForge 实例验证） |
| 外置登录（Yggdrasil / authlib-injector） | ✅（真实 Windows 1.21.8 + 本地 mock Yggdrasil：错误密码被拒；登录并缓存 authlib-injector 1.2.8；重启后需重新登录；游戏以 `AuthProbe` 启动、日志 `Setting user: AuthProbe`、退出码 0；退出登录后禁用启动。真实第三方认证服务器未验证） |
| 自动版本隔离（自动 / 始终隔离 / 始终共享）与旧设置迁移 | ✅（真实 EndlessMC 自动隔离验证） |
| 首页启动前检查（缺文件时提示/默认禁用启动）与一键补全缺失/损坏文件 | ✅（真实删除运行库后默认阻断并只补全该文件） |
| 启动前自动补全（设置开关；启动时先补全再启动；失败/仍缺文件不启动） | ✅（真实原版 1.21.8：删除 lwjgl 运行库后开启自动补全，点「启动游戏」只补 1 个文件并成功启动，退出码 0；失败/补全后仍失败/不可补全不启动由单元测试覆盖） |
| 原版版本安装（版本清单、客户端 jar、运行库、本地库、资源索引与资源） | ✅（BMCLAPI 真实安装 1.21.8；官方源路径由单元测试覆盖） |
| 下载源选择（Mojang 官方 / BMCLAPI 镜像）与逐文件回退 | ✅（设置中切换；镜像失败回退官方） |
| Fabric 加载器安装（官方 Meta profile、保留 JVM 参数、库下载） | ✅（真实 1.21.8 + Fabric 0.20.1 安装并加载 50 个 mod 启动） |
| Forge 加载器安装（官方安装器、自动 Java 选择、launcher_profiles 保障） | ✅（真实 1.21.8 + Forge 58.1.26 安装并启动到标题画面） |
| Quilt 加载器安装（官方 Meta v3 profile、保留 JVM 参数、稳定版排序） | ✅（真实 1.21.8 + Quilt 0.30.2 安装并启动到标题画面） |
| NeoForge 加载器安装（ForgeCDN 元数据/安装器、内嵌依赖预取与 SHA1、固定版本名 `neoforge-<版本>`） | ✅（真实 1.21.8 + NeoForge 21.8.57 安装并启动到 `Minecraft NeoForge* 1.21.8` 标题画面） |
| 真实 Minecraft 启动（Windows 本机） | ✅ 已用 Fabric 1.21.8 模组实例、全新安装的原版 1.21.8、自制 Fabric / Quilt / Forge / NeoForge 实例（含通过 Modrinth 安装 Sodium 0.7.3 的 Fabric 实例）验证；OptiFine 等加载器安装未实现 |
| 实例管理（mod 数量、打开实例目录、删除版本二次确认；删除先移到回收站） | ✅（真实夹具与原版 1.21.8 验证；删除仅移动版本目录，不触碰其它版本与 assets；回收站恢复/永久删除见下行） |
| 实例备份与恢复（zip 备份、恢复到新版本目录） | ✅（真实 Fabric 1.21.8：备份 4 个文件（4,006,433 → 4,007,514 字节 zip，含 2 个 mod 与配置标记文件），恢复为 `1.21.8-fabric-0.20.1-restored`（版本 JSON 改名并改写 id、原实例不变），启动 `Loading 17 mods:` 含 iris 与 sodium 0.7.2、退出码 0） |
| 实例导出为 Modrinth 整合包（.mrpack，Modrinth 识别 mod 写入索引、未知 mod 与 config 放入 overrides） | ✅（真实 Windows Fabric 1.21.8：Iris 1.9.6 + pinned Sodium 0.7.2 与 config 标记导出为 911 字节 `.mrpack`，索引 2 个文件含 SHA1/SHA512、下载地址与 fabric-loader 0.20.1 依赖，`overrides/config` 1 个文件、无随包 mod；经本启动器导入为新实例后启动 `Loading 17 mods:`、退出码 0） |
| 版本重命名（versions/<旧名> → 新名，改写版本 JSON id，迁移按版本启动设置） | ✅（真实 Fabric 1.21.8：`1.21.8-fabric-0.20.1` → `1.21.8-fabric-custom`，版本 JSON 改名并改写 id、`inheritsFrom=1.21.8`/8 个库保留、mods 与 config 不变，按版本启动设置 1536–2560 MB / 1024×576 / 额外参数迁移；启动日志 `Loading 17 mods:`、命令行 `-Xms1536m -Xmx2560m --width 1024 --height 576 -Dfoxes.rename.e2e=1`、退出码 0；重命名被继承的原版与目标已存在均被拒绝） |
| 版本回收站（删除移到 trash/、恢复回 versions/<原名>、永久删除） | ✅（真实原版 1.21.8：删除 `1.21.8` 移到 `trash/1.21.8-<时间>/1.21.8`，配置标记/存档与专属启动设置保留；回收站卡片「恢复」后版本列表恢复、消息与文件核对一致、垃圾条目目录消失；恢复后启动退出码 0 且启动设置仍生效；再次删除后「永久删除」清空回收站与条目、并清理无其它使用者的专属启动设置） |
| 资源包管理（列出 zip/文件夹资源包、启用/禁用写入 options.txt、导入、删除二次确认、打开文件夹） | ✅（真实 Fabric 1.21.8：`FoxesFolderPack` + 312 字节 `FoxesE2EPack.zip`（`pack_format` 64）导入并启用 → `options.txt` 写入两项 → 启动日志 `Reloading ResourceManager: vanilla, file/FoxesE2EPack.zip, file/FoxesFolderPack`、退出码 0；禁用 zip 后再次启动日志只剩 `file/FoxesFolderPack`；同名导入与缺少 `pack.mcmeta` 被拒绝；删除文件夹/zip 并清理 `options.txt`） |
| Mod 管理（列出、启用/禁用、删除二次确认、打开 mods 目录） | ✅（真实 Fabric 1.21.8 + 4 个 mod：禁用 Sodium、删除 Lithium 后加载数从 50 降到 48，且两者不再出现在加载列表；再启用 Sodium 恢复） |
| Modrinth 搜索与安装（按加载器/版本筛选、最新兼容版、必需依赖自动安装、SHA1/大小校验、同名防护） | ✅（真实 Fabric 1.21.8：搜索 `sodium` 返回 8 项，安装 Sodium 0.7.3；搜索 `iris` 自动安装 pinned Sodium 0.7.2，搜索 `modmenu` 自动安装 Fabric API 与 Text Placeholder API；5 个 jar 的 SHA1/大小均与 Modrinth 一致；游戏日志 `Loading 54 mods:` 含 iris、sodium、modmenu、fabric-api、placeholder-api，退出码 0） |
| Modrinth 历史版本选择（兼容版本列表、指定版本安装） | ✅（真实 Fabric 1.21.8：Sodium「历史版本」列出 4 个兼容版本；安装 0.7.2 后仅 `sodium-fabric-0.7.2+mc1.21.8.jar`（1,620,053 字节，SHA1 `ee58562b…`），游戏日志 `Loading 12 mods:` 含 `- sodium 0.7.2+mc1.21.8`、退出码 0；0.7.2 显示「已安装」） |
| Modrinth 重复 mod 检测与清理（同一 mod 多版本、逐个确认删除） | ✅（真实 Fabric 1.21.8：同时启用 Sodium 0.7.2 与 0.7.3 时检测出 1 组重复并显示 2 个版本；确认删除 0.7.2 后仅剩 `sodium-fabric-0.7.3+mc1.21.8.jar`（SHA1 `c9ed2b00…`），`Loading 12 mods:` 含 `- sodium 0.7.3+mc1.21.8`、退出码 0） |
| Modrinth 缺失依赖检查与补装（必需依赖、固定版本优先/回退） | ✅（真实 Fabric 1.21.8：安装 Iris 自动装 pinned Sodium 0.7.2 后删除 Sodium，再「检查依赖」列出 Sodium（固定版本 pJRT8Zxt，被 `iris-fabric-1.9.6+mc1.21.8.jar` 依赖）；补装回 `sodium-fabric-0.7.2+mc1.21.8.jar`（SHA1 `ee58562b…`），`Loading 17 mods:` 含 iris 与 `sodium 0.7.2+mc1.21.8`、退出码 0） |
| Modrinth 更新检查与安全更新（SHA1 识别、按加载器/版本取最新、文件替换/移除、失败回滚） | ✅（真实 Fabric 1.21.8：Sodium 0.7.2 → 0.7.3，旧文件移除且新文件 SHA1/大小与 Modrinth 一致，游戏日志 `Loading 12 mods:` 含 `- sodium 0.7.3+mc1.21.8`、退出码 0，再次检查无更新） |
| Modrinth 整合包导入（.mrpack，自动安装 MC/加载器、校验文件、应用 overrides） | ✅（真实 Windows：Fabulously Optimized 6.5.0，50 个文件与 63 个覆盖文件校验一致，游戏以 Fabric 0.19.3 加载 151 个 mods、退出码 0；首次网络失败后重试跳过 21 个已校验文件、下载其余 29 个） |
| 启动选项（窗口分辨率、GC、额外 JVM 参数、全屏） | ✅（真实原版 1.21.8 启动：命令行含 `-XX:+UseZGC`、`--width 960 --height 540` 与额外参数；窗口客户区 960×540；全屏时命令行含 `--fullscreen` 且无 `--width/--height`、窗口整屏 1366×768；非法组合保存被拒绝） |
| 按版本启动设置（内存/窗口/GC/额外 JVM 参数/全屏覆盖、恢复全局、随版本删除清理） | ✅（真实原版 1.21.8：1536–2560 MB / 1024×576 / ParallelGC / 额外参数启动并退出码 0；全屏覆盖传入 `--fullscreen` 且窗口整屏 1366×768；重启后保留；恢复全局后回到 1024–2048 MB 与默认窗口） |
| 微软正版登录（Microsoft OAuth）与系统凭据库 | 计划中（阶段 1） |
| Java 运行时下载（Minecraft 官方运行时清单、按主版本、逐文件 SHA1、自动探测与填入） | ✅（真实 Windows：Java 21 运行时 402 个文件约 100 MB；下载后用其启动原版 1.21.8 退出码 0；Linux/macOS 路径未真机验证） |
| 缺少 Java 时首页一键下载（自动模式、按版本要求映射、下载后自动选用、不写设置） | ✅（真实 Windows：剥离本机 Java 环境后，原版 1.21.8 首页显示下载面板；下载 Java 21（402 个文件、100,488,844 字节）后卡片/日志/状态更新，`settings.json` 未改；启动进程使用下载的 `java-runtime-delta`，退出码 0） |
| 全屏启动 | ✅（真实原版 1.21.8：全局与按版本覆盖均传入 `--fullscreen`、不传窗口宽高，窗口整屏 1366×768、退出码 0；不支持的版本见下方边界） |
| OptiFine / LiteLoader 安装 | 计划中（阶段 2；OptiFine 需单独适配其安装器/下载流程，LiteLoader 与旧版 Forge 后续评估） |
| 资源下载测速、断点续传、后台自动修复与完整校验 | 计划中（阶段 1） |
| 整合包更新管理/可选文件挑选与 CurseForge 整合包，光影管理，以及 Mod 元数据/依赖版本兼容检查与卸载 | 计划中（阶段 2） |
| 崩溃分析、服务器列表、自动更新、EasyTier 联机 | 计划中（阶段 3–4） |

## 技术栈

| 组件 | 版本 | 说明 |
| --- | --- | --- |
| .NET | `net10.0` | `global.json` 允许在安装 SDK 11 时使用更高 SDK 构建；CI 使用 .NET 10 |
| Avalonia | 12.2.2 | `Avalonia.Desktop`、`Avalonia.Themes.Fluent2`、`Avalonia.Fonts.Inter` |
| CommunityToolkit.Mvvm | 8.4.2 | source generator 驱动的 MVVM |
| ProjBobcat | 2.1.2 | 稳定版，MIT；启动核心仅存在于 `Backend` 项目 |
| Microsoft.Extensions.Hosting | 10.0.16 | 组合根、DI、`IHttpClientFactory` 预留 |
| Serilog | 4.4.2 | 文件 + Debug 日志（`Serilog.Sinks.File` 8.0.0） |
| xUnit | v3 3.2.2 | 测试；`Microsoft.NET.Test.Sdk` 18.13.0、`xunit.runner.visualstudio` 3.1.5 |

图标路径来自 [Lucide](https://lucide.dev/)（ISC），狐狸标志为本项目原创。完整许可见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。

## 快速开始

### 环境要求

- Windows 10/11、Linux 或 macOS。
- [.NET SDK 10.0](https://dotnet.microsoft.com/download/dotnet/10.0) 或更新版本（本仓库用 SDK 11.0.100 验证过 `net10.0` 构建）。
- 可用的 Java 运行时。游戏目录可以是空的——原版版本可在「安装版本」页安装；已有版本或加载器实例也可以直接使用。项目本身**不包含** Minecraft 游戏文件。

### 运行

```powershell
git clone https://github.com/FoxesLauncher/FoxesLauncher-Desktop.git
cd FoxesLauncher-Desktop

dotnet restore FoxesLauncher.Desktop.slnx
dotnet run --project src/FoxesLauncher.Desktop
```

首次启动时：

1. 默认游戏目录为系统 Minecraft 目录（Windows：`%APPDATA%\.minecraft`；macOS：`~/Library/Application Support/minecraft`；Linux：`~/.minecraft`），可在「设置」中修改。
2. 默认使用自动 Java 选择：启动器会扫描本机 Java（包括启动器数据目录下已下载的运行时），并按版本 JSON 中的 `javaVersion.majorVersion` 选择最合适的运行时。也可以在「设置」中填写 `java.exe` / `java` 的绝对路径。若本机没有合适的 Java：自动模式下首页会出现「缺少可用的 Java 运行时」面板，直接点「下载 Java N」即可从 Minecraft 官方运行时清单下载对应组件（约 100 MB）到数据目录的 `java` 子目录，逐文件校验 SHA1，完成后自动探测并选用，无需保存设置；也可以在「设置」页 Java 区域选择主版本后点击「下载并安装 Java」，此时会填入 Java 路径，需点击「保存设置」后生效。
3. 首页选择版本后点击「启动游戏」。默认使用**离线模式**：在「设置」→「离线玩家名」填写 3–16 位玩家名。也可以使用**外置登录**：在「设置」→「账号」选择「外置登录（Yggdrasil / authlib-injector）」，填写 Yggdrasil API 根地址（例如 `https://littleskin.cn/api/yggdrasil`，不要包含 `/authserver`）、邮箱/用户名与密码，点击「登录并准备」，登录成功后再点击「保存设置」。登录状态只在本次运行有效，重启启动器后需重新登录。
4. 版本隔离默认「自动」：版本目录里存在 `mods`、`config`、`saves`、`resourcepacks`、`shaderpacks`、`options.txt`、`servers.dat`、`.fabric`、`.mixin.out` 之一时，用 `versions/<版本名>` 作为游戏目录；否则共享 `.minecraft` 根目录。首页“快速启动”下方会显示本次实际使用的启动目录。设置中可改为「始终隔离」或「始终共享」。
5. 还没有版本或想安装原版？打开「安装版本」页，搜索并选择版本后点击「安装所选版本」。默认下载源为 Mojang 官方源，国内网络建议在「设置」中改为 BMCLAPI 镜像；安装 1.21.8 约需下载 530 MB（4359 个文件）。
6. 安装原版后，可以在同一页的「安装 Fabric 加载器」区域选择原版版本与 Fabric 版本，点击「安装 Fabric」。加载器库通常只有几 MB；随后把 mod 放进 `versions/<版本名>/mods`，回首页选择 Fabric 版本启动即可（Fabric API 等 mod 自行准备）。首页的「管理 mod」可以列出该实例的 mod，并直接启用/禁用或删除（详见下方“Mod 管理”说明）。
7. 也可以在同一页的「安装 Quilt 加载器」区域选择原版版本与 Quilt 版本（默认最新稳定版，例如 1.21.8 的 0.30.2），点击「安装 Quilt」。Quilt 使用官方 Meta v3 的 profile JSON（保留官方 JVM 参数）并补全运行库；库通常也只有几 MB。启动后日志会显示 `Loading Minecraft <版本> with Quilt Loader <版本>`。
8. 也可以在同一页的「安装 Forge 加载器」区域选择原版版本与 Forge 版本（例如 1.21.8 的 58.1.26），点击「安装 Forge」。Forge 官方安装器会使用 Java 下载库并运行处理器，通常需要几十秒到数分钟，且需要网络与可用 Java（版本要求来自原版 JSON，例如 1.21.8 需要 Java 21）；安装器会写入版本与库，并更新 `launcher_profiles.json` 与父版本客户端 jar。不要删除仍被其它启动器使用的 `launcher_profiles.json`。
9. 也可以在同一页的「安装 NeoForge 加载器」区域选择原版版本与 NeoForge 版本（默认最新稳定版，例如 1.21.8 的 21.8.57），点击「安装 NeoForge」。NeoForge 的元数据、安装器和安装器依赖都从 ForgeCDN 镜像获取（当前网络到 `maven.neoforged.net` 不可达）：启动器先读取安装器内嵌的依赖清单，把缺失的库预取到 `libraries`（1.21.8 约 56 个、19 MB），再运行官方安装器（`--installClient`）。首次安装通常需要 1–3 分钟且需要网络与可用 Java（1.21.8 需要 Java 21）；目标版本目录固定为 `neoforge-<NeoForge 版本>`（不含 Minecraft 版本前缀），安装器会更新 `launcher_profiles.json` 并可能创建/更新父版本客户端 jar。不要删除仍被其它启动器使用的 `launcher_profiles.json`。
10. 在「设置」页的「启动选项」可以调整游戏窗口宽高（0 表示使用游戏默认窗口；宽高需同时设置，范围 640×360 到 7680×4320）、垃圾回收器（G1 / ZGC / Parallel / Serial / 不指定）与额外 JVM 参数（空格分隔；不支持引号、换行与 `-Xms/-Xmx`，详见下方说明），也可勾选「全屏启动」（忽略窗口宽高，向游戏追加 `--fullscreen`，使用显示器当前分辨率）。保存后下次启动生效，首页启动日志会显示“启动选项：内存…，GC…，窗口…，额外 JVM 参数 N 项”。
11. 想为单个版本使用不同的内存、窗口、GC、额外 JVM 参数或全屏启动？在首页选中版本后点「启动设置」，修改并点击「保存此版本设置」。快速启动卡片会显示“启动选项：按版本覆盖 …”；「恢复全局」会删除该版本的覆盖并回到设置页的全局启动选项。Java、下载源、版本隔离与玩家名仍取全局设置；覆盖保存在配置目录的 `version-launch-options.json`。
12. 首页选中版本后会立即显示启动前检查结果：通过即可启动；缺少客户端 jar、运行库/本地库或资源索引时会列出具体缺失项并禁用启动，可点击「补全资源」修复。补全只下载缺失或校验失败的文件，不会改动存档与配置。如果不想每次手动点「补全资源」，可在「设置」→「启动前检查」勾选「启动前自动补全缺失或损坏的资源」：开启后预检发现可补全问题时仍可点击「启动游戏」，启动器会先只补全缺失/损坏文件、重新预检通过后再启动；补全失败或仍有不可补全问题时不会启动。
13. 想直接在启动器里装 mod？首页选中 Fabric / Quilt / Forge / NeoForge 实例后点「管理 mod」，在面板下方的「从 Modrinth 安装 mod」区输入关键词并点「搜索」，在结果中点「安装最新版」：启动器会取该 mod 最新兼容版本的主文件，并递归安装所选版本声明的必需依赖（优先依赖指定版本，否则最新兼容版本；忽略可选/嵌入/不兼容依赖；上限 16 个、8 层），校验 SHA1 与大小后写入 `versions/<版本名>/mods`，并自动刷新 mod 列表与数量。只按当前实例的加载器与 Minecraft 版本精确筛选（例如 Quilt 不会回退使用 Fabric 版），不会覆盖已有同名文件；可选依赖与同一 mod 的其他版本冲突仍需按 mod 说明自行处理。
14. 想更新已安装的 mod？在「管理 mod」面板的「检查 Modrinth 更新」区点「检查更新」：启动器按已启用 jar 的 SHA1 在 Modrinth 识别对应项目并查询最新兼容版本，有更新时列出“当前文件 → 最新版本/文件”。点条目右侧「更新」后会重新确认当前文件未变且最新版本仍一致，下载并校验新版本后替换同名文件、或写入新文件名并移除旧文件；不会自动安装新版本新增的依赖，最新版本已变化时需重新检查。只扫描已启用的 `.jar`（忽略 `.jar.disabled`），检查本身不改动任何文件。
15. 想直接玩整合包？在「安装版本」页底部的「导入 Modrinth 整合包（.mrpack）」填写本地 `.mrpack` 的绝对路径（可选实例名；Fabric / Quilt 可自定义，Forge / NeoForge 必须留空或使用官方安装器默认名），点「导入整合包」：启动器会自动安装声明的 Minecraft 与加载器、下载并校验整合包文件、解压 `overrides` / `client-overrides`，完成后可点「回到首页启动」选择新实例。失败后可直接重试：已存在且 SHA1/大小一致的文件会跳过，已下载的内容不会浪费。
16. 想安装某个 mod 的旧版本？在 Modrinth 搜索结果右侧点「历史版本」，展开兼容版本列表（版本号、类型、大小、日期、文件名），在目标版本点「安装」即可：只安装该版本主文件及其必需依赖，校验 SHA1/大小后写入当前实例；同名同 SHA1 跳过、同名不同拒绝覆盖。列表加载失败可再次点击重试；切换项目、重新搜索或关闭面板会自动收起。
17. 同一 mod 不小心装了两个版本？在「管理 mod」面板的「检测重复 mod（同一 mod 多版本）」区点「检测重复 mod」：启动器按已启用 `.jar` 的 SHA1 在 Modrinth 识别所属项目，把同一项目对应 2 个及以上文件的组列出（组内按发布时间从新到旧），在要移除的版本行点「删除」→「确认删除」即可；只删所选文件并刷新列表与数量，检测本身不修改文件，失败可重新检测。
18. 游戏或日志提示缺少某个 mod 的依赖？在「管理 mod」面板的「检查 mod 依赖（缺失的必需依赖）」区点「检查依赖」：启动器按已启用 `.jar` 的 SHA1 识别 Modrinth 版本并核对其必需依赖，把实例中未安装对应项目的依赖列出（显示被谁依赖与固定版本）；在缺失项点「安装」即可补装（固定版本优先，不可用回退最新兼容版本，并自动安装其依赖）。检测不修改文件，失败可重试。
19. 想给一个实例留个后路或做一份副本？打开「游戏版本」页，在「备份与恢复」里选择版本并点「备份所选版本」：会把 `versions/<版本名>` 目录（含 mods、config、saves 等）打包为游戏目录下 `backups/` 中的 zip，并出现在下方备份列表。点某个备份的「恢复」即可恢复为新版本目录（默认 `<原名>-restored`，也可在“恢复目标版本名”里指定；目标已存在时不会覆盖）；恢复出的版本带独立版本 JSON，可直接在首页启动。
20. 想把当前实例分享成 Modrinth 整合包？打开「游戏版本」页，在「导出 Modrinth 整合包（.mrpack）」区选择版本、填写整合包名称与版本（版本可留空，默认 `1.0.0`），再填写输出文件的绝对路径（例如 `D:\Packs\MyPack.mrpack`；已存在时会被拒绝），点「导出整合包」：能在 Modrinth 识别的已启用 mod 只把下载地址、SHA1/SHA512 与大小写进索引（不打包 jar），无法识别的 mod 与 `config/` 目录会放入 `overrides/`。导出后可直接把该 `.mrpack` 交给「安装版本」页的「导入整合包」验证或分享给他人；导出不会修改实例文件。
21. 想给实例换个名字？打开「游戏版本」页，在「重命名版本」区选择版本、填写新版本名（不能含路径分隔符或 Windows 保留名，也不能以空格或点结尾），点「重命名版本」：`versions/<旧名>` 会改名为 `versions/<新名>`，版本 JSON 改名为 `<新名>.json` 并把 `id` 改写为新名，mods、config、saves 等文件与 `inheritsFrom`/`libraries` 原样保留；若其它版本继承自该版本（如原版被加载器实例引用）或目标版本已存在，会拒绝且不改动任何文件。成功后版本列表刷新并选中新版本，已保存的按版本专属启动设置会一并迁移；不会修改 `launcher_profiles.json`。
22. 想管理资源包？打开侧边栏「资源包」页并选择实例：会列出该实例 `resourcepacks/` 中的 zip 与文件夹资源包及启用状态（读取 `options.txt`）；点「启用/禁用」会把 `file/<名字>` 写入或移出 `options.txt` 的 `resourcePacks`，修改后重启游戏生效。点「导入资源包」并填写本地 `.zip` 的绝对路径即可复制到实例（校验 `pack.mcmeta`、不覆盖同名文件）；删除需行内二次确认（文件夹会连同其中文件一起删除）；「打开资源包文件夹」会在文件管理器打开该目录。请在关闭游戏后修改，避免游戏退出时写回旧设置或占用文件。
23. 删除版本后还能找回吗？能。在首页选中版本点「删除版本」并确认后，`versions/<版本名>` 会先移到游戏目录的 `trash/<版本名>-<时间>/<版本名>/`（保留 mods、config、saves 与专属启动设置），首页与版本列表里不再显示它；打开「游戏版本」页的「回收站」区，点条目上的「恢复」即可把它移回 `versions/<原版本名>`（若同名版本已存在会被拒绝，不会覆盖），恢复后刷新版本列表并选中；点「永久删除」并二次确认会删除该回收站条目（以及没有其它已安装版本或回收站条目使用的专属启动设置），无法恢复。

> 如果默认的 `%APPDATA%\.minecraft` 不存在或其中没有已安装版本，界面仍会正常打开，但会显示“暂无可用版本”，启动按钮不可用。此时请到「设置」把游戏目录改为已有 `.minecraft` 的位置，再回首页点击刷新。

> 版本隔离保存在 `settings.json` 的 `"versionIsolationMode"`（`"auto"` / `"always"` / `"never"`）。旧版本的 `"enableVersionIsolation": true/false` 仅在不存在新字段时迁移：`true` → `"always"`，`false` → `"auto"`（旧默认值是 `false`，因此已有配置会变为自动隔离，实例型版本无需手动切换即可加载自带的 mod 与存档）；两字段同时存在时以新字段为准。下载源保存在 `"downloadSource"`（`"official"` / `"bmclapi"`），缺省为官方源；旧设置文件没有该字段时按官方源处理。启动选项保存在 `"windowWidth"` / `"windowHeight"`（默认 0/0）、`"gcMode"`（`"g1"` / `"zgc"` / `"parallel"` / `"serial"` / `"jvmDefault"`，默认 `"g1"`）与 `"additionalJvmArguments"`（默认空字符串）；旧设置文件缺少这些字段时使用默认值。
> 账号保存在 `settings.json` 的 `"accountMode"`（`"offline"` / `"externalYggdrasil"`）、`"externalAuthServer"` 与 `"externalEmail"`（默认离线、空地址与空邮箱）；密码与访问令牌**不保存**。外置登录的登录状态只在当前进程内存中，重启启动器后首页会显示“外置账号 · 未登录”并禁用启动，需要重新登录。外置登录要求 HTTPS；只有本机回环地址（`localhost` / `127.0.0.1` / `::1`）可使用 HTTP。authlib-injector 缓存于数据目录的 `authlib-injector/authlib-injector-<版本>.jar`。

### 运行后没有看到窗口？

正常情况下，`dotnet run` 会一直占用当前终端，直到关闭启动器窗口。如果命令立刻回到提示符，说明应用没有正常启动（或进程被环境提前终止）。

- 查看启动日志：`%LOCALAPPDATA%\FoxesLauncher\logs\startup-errors.log` 与同目录下的 `foxeslauncher-*.log`。
- 直接在终端运行已生成的可执行文件，排除 `dotnet run`/终端环境的影响：`src\FoxesLauncher.Desktop\bin\Debug\net10.0\FoxesLauncher.exe`。
- Windows 上启动早期失败现在会弹出“FoxesLauncher 启动失败”对话框并显示日志路径；自动化脚本可加 `--no-error-dialog` 让错误只输出到终端与日志。
- 如果连日志目录都没有产生，说明命令没有实际执行到应用入口（例如终端环境、进程被拦截或命令被中断）；请换一个普通 PowerShell 窗口重试，并反馈终端输出与上述日志。

### Linux 提示（安装 Java 与测试实例）

- **不需要安装官方 `Minecraft.deb`**。在当前的 Debian/Ubuntu 上它可能因 `default-jre`（会拉取较新的 OpenJDK）与已更名的 `libgdk-pixbuf-2.0-0`（包名不再是 `libgdk-pixbuf2.0-0`，见 [MCL-26901](https://bugs.mojang.com/browse/MCL-26901)）而无法安装；这是 Mojang 安装包的依赖过时，与本项目无关。FoxesLauncher 的自包含发布包（`FoxesLauncher-linux-x64`）不需要这些依赖。
- 游戏需要 Java 21（例如 Minecraft 1.21.8）：`sudo apt update && sudo apt install openjdk-21-jre`，再用 `java -version` 确认。启动器会自动发现常规位置的 Java；也可以把 Adoptium Temurin 21 JRE 解压到 `~/.jdks` 或 `/opt/java/openjdk`，或在设置中手动指定 `java` 路径。
- **不要用 root 运行启动器或游戏**：root 的默认游戏目录是 `/root/.minecraft`，普通用户看不到；普通用户的目录是 `~/.minecraft`。请以普通用户运行启动器，并确保该目录可写。
- **原版、Fabric、Quilt、Forge 与 NeoForge 都可以直接在启动器里安装**：打开「安装版本」页（建议先在设置中选 BMCLAPI 镜像）安装原版，再在同一页安装 Fabric、Quilt、Forge 或 NeoForge（按当前系统的规则下载运行库与 Linux 原生库）；首页会做启动前检查，缺文件时可补全。Forge 与 NeoForge 安装需要 Java 21（或所选版本要求的 Java）与网络（Forge 走 Forge Maven，NeoForge 走 ForgeCDN 镜像）；安装器本身会下载依赖，Linux 上尚未真机验证。把 mod 放进 `versions/<版本名>/mods` 后，首页会自动隔离该实例。测试已有模组整合包时，仍需准备一份**完整且含 Linux 原生库**的 `.minecraft`（`versions`、`libraries`、`assets` 齐全），或先用其他启动器安装；不要把只带 Windows 原生库的实例直接复制过来。启动前检查会报告缺少的客户端 jar、运行库/本地库与资源索引。也不要复制账号令牌等文件。
- 目前真机验证都在 Windows 上；Linux 首次使用建议先安装一个原版版本（例如 1.21.8）再启动，或再安装 Fabric / Quilt，用来确认 Java、下载源与 Linux 原生库路径；Forge 与 NeoForge 安装会运行官方安装器，需要额外确认网络与 Java 21。如果游戏启动失败，先看首页日志与启动前检查。

### 测试与构建

```powershell
# 运行全部测试
dotnet test FoxesLauncher.Desktop.slnx -c Release

# 仅构建
dotnet build FoxesLauncher.Desktop.slnx -c Release

# 发布当前平台的自包含版本（示例：Windows x64）
dotnet publish src/FoxesLauncher.Desktop/FoxesLauncher.Desktop.csproj `
  -c Release -r win-x64 --self-contained true -o artifacts/win-x64
```

可用的运行时标识：`win-x64`、`linux-x64`、`osx-x64`、`osx-arm64`。CI 目前分别验证 `win-x64`、`linux-x64` 与 `osx-arm64`。

每次推送到 `main` 或提交 PR，GitHub Actions 都会自动在三平台执行“还原 → 构建 → 测试 → 自包含发布 → 上传 artifact”，产物保留 7 天。最新一次运行见 [CI 运行记录](https://github.com/FoxesLauncher/FoxesLauncher-Desktop/actions/workflows/ci.yml)；点进具体运行即可在 **Artifacts** 区域下载 `FoxesLauncher-win-x64`、`FoxesLauncher-linux-x64`、`FoxesLauncher-osx-arm64`。

### 便携模式 / 隔离测试

设置环境变量 `FOXESLAUNCHER_HOME` 后，配置、数据、缓存、日志和默认游戏目录全部落在该目录下：

```text
<FOXESLAUNCHER_HOME>/
├─ config/settings.json
├─ data/
├─ cache/
├─ logs/foxeslauncher-YYYYMMDD.log
└─ .minecraft/            # 默认游戏目录
```

```powershell
$env:FOXESLAUNCHER_HOME = "D:\FoxesPortable"
dotnet run --project src/FoxesLauncher.Desktop
```

该模式也用于测试与演示，避免读写用户真实的游戏目录。

## 仓库结构

```text
FoxesLauncher-Desktop/
├─ src/
│  ├─ FoxesLauncher.Core/          # 领域模型、接口、设置、校验、Java 选择策略；不依赖 UI 或启动核心
│  ├─ FoxesLauncher.Platform/      # 跨平台应用目录、Java 发现与探测（含启动器托管运行时）
│  ├─ FoxesLauncher.Backend/       # ProjBobcat 适配器、原版安装/资源补全、Fabric/Quilt/Forge/NeoForge 安装、官方 Java 运行时下载、外置 Yggdrasil 登录与 authlib-injector、实例与 mod 管理、Modrinth 搜索与安装、更新检查与安全更新、下载源与镜像、启动前检查
│  └─ FoxesLauncher.Desktop/       # Avalonia 应用：组合根、视图、ViewModel、主题、图标
├─ tests/
│  ├─ FoxesLauncher.Core.Tests/    # 设置（含旧字段迁移与隔离策略、全屏/启动前自动补全/外置账号字段往返）、启动/安装/Fabric/Quilt/Forge/NeoForge 加载器请求校验（含窗口、GC、JVM 参数、外置账号）、按版本启动选项校验与 JSON 持久化（往返/损坏/非法项忽略/删除/大小写无关、全屏字段）、外置账号地址/邮箱/密码规则与设置校验、LauncherRules（含 Java 下载主版本与安装结果）、Java 选择、版本排序、脱敏：268 项
│  ├─ FoxesLauncher.Platform.Tests/# 路径布局、Java 输出解析、启动器托管 Java 运行时扫描：36 项
│  ├─ FoxesLauncher.Backend.Tests/ # 版本映射/加载器识别、版本发现、启动前自检、原版安装与资源补全、Fabric/Quilt/Forge 安装（HTTP 桩与假安装器；Quilt Meta v3 排序与稳定版推断）、NeoForge 安装（ForgeCDN 元数据过滤与稳定版优先、安装器 zip 内嵌依赖预取与 SHA1、已有效跳过、目录保护/幂等/失败路径）、Minecraft 官方 Java 运行时下载（清单/SHA1/路径安全/清理/探测）、Modrinth 搜索与安装（搜索 facets/解析/截断、加载器映射、版本与 loader/game_versions 筛选、release 优先、主文件、下载 SHA1/大小校验、同名一致跳过与不同拒绝覆盖、文件名/项目 ID/版本目录/链接与越界防护、HTTP 404/500/坏 JSON、临时文件清理；依赖解析：required 递归与传递顺序、pinned version_id 优先与回退、optional/embedded/incompatible 忽略、循环/重复去重、依赖冲突/已存在/根已存在、依赖失败与根失败、标题回退、依赖数量/层级上限、非法依赖 ID）、外置登录（Yggdrasil 认证与错误映射、缺少 selectedProfile、authlib-injector 元数据/镜像回退/下载/SHA256/缓存与损坏替换、会话匹配与退出、Agent 参数引号与路径防护、未登录启动快速失败）、GameArguments 映射（GC/分辨率/额外参数/全屏与 AdvanceArguments）、实例统计/安全删除与 mod 列表/启用禁用/删除（路径与链接防护）、日志脱敏与进程失败路径、Modrinth 更新检查（SHA1 批量查询/过滤已最新/忽略 .jar.disabled 与未知哈希/64 个一批/HTTP 失败/超时与网络错误、同项目两个旧版本分别列出）与安全更新（异名替换并移除旧文件、同名覆盖、新文件已存在仅移除旧文件、同名冲突拒绝、当前文件变化拒绝、最新版本变化需重查、已是最新拒绝、下载/SHA1 失败保留旧文件、不安装新版本依赖、非法文件名与校验信息/加载器拒绝）、Modrinth 整合包导入（.mrpack 解析与 formatVersion/game/依赖/加载器映射、MC/加载器安装衔接、文件 SHA1 与 SHA512/大小校验、env.client 忽略、overrides/client-overrides 顺序与覆盖、路径穿越/Windows 保留名/重复路径/受保护路径/上限校验、失败续传与部分计数、进度单调、请求校验）、Modrinth 历史版本（版本列表元数据/顺序/上限/过滤与 HTTP/404/坏 JSON 错误；指定版本安装不改装最新版、pinned 依赖、版本不兼容/不属于该项目/不存在、非法版本 ID、同名同 SHA1 跳过与不同拒绝、依赖失败保留结果、HTTP/坏 JSON/加载器拒绝）、Modrinth 重复 mod（已启用 jar 的 SHA1 识别与按项目分组、disabled/未知/非 jar 忽略、64 个一批、跨批次合并、同内容多文件名、标题回退、空目录/缺版本目录/HTTP 500/坏 JSON）、Modrinth 缺失依赖（已启用 jar 的 SHA1 识别与 required 依赖分组、pinned 一致/冲突/未指定、可选/嵌入/不兼容/自依赖/非法依赖忽略、disabled/未知/非 jar 忽略、64 个一批、标题回退、空目录/缺版本目录/HTTP 500/坏 JSON；补装固定版本优先与依赖安装顺序、无 pinned 取最新兼容、pinned 不存在/不兼容/不属于该项目回退、同内容跳过、依赖解析失败/下载失败、非法 ID/加载器拒绝）、实例备份与恢复（备份 zip 条目路径与全部文件、重名后缀、缺失/非法 ID 拒绝、backups 为文件拒绝；恢复全部文件与嵌套/中文文件名、版本 JSON 改名并改写 id、显式目标、目标已存在拒绝、无效路径/目录/扩展名、坏 zip、路径穿越/不合法条目/多根/缺 JSON/重复路径/符号链接、非法目标名）、整合包导出（Fabric 完整导出与索引字段、overrides 与随包 mod、多 mod 按路径排序、Quilt/Forge/NeoForge theory、空实例、忽略 disabled/非 jar、65 个分两批、缺 mods、创建输出目录、非法输出路径 theory、输出已存在拒绝、名称/版本非法、缺失/非法实例、版本 JSON 缺失/损坏、缺 inheritsFrom/OptiFine、缺加载器版本、HTTP 500、坏 JSON theory、config 超限、未知 mod 字节保留）、版本重命名（重命名目录/改写版本 JSON 并保留 mods/config/saves 与其它字段、子版本保留 inheritsFrom、被继承版本拒绝并列出子版本、目标已存在拒绝、非法/保留新名 theory、同名/大小写差异拒绝、缺失/损坏版本 JSON、缺源/非法目录、不改 libraries/assets/profile）、资源包管理（zip 与文件夹列表及启用状态、空目录、options.txt 缺失/损坏提示、缺失/非法版本；启用新建 options、保留其它行与顺序、禁用清理 incompatibleResourcePacks、幂等与无操作不写文件、损坏 options 拒绝且不改动、非法名称 theory、缺包/非 zip、options 路径为目录时失败并清理临时文件；导入有效 zip 并创建目录、同名拒绝保留双方、无效 zip/缺 pack.mcmeta/坏 JSON/非对象、非法源路径/扩展名/空文件/缺失、源位于 resourcepacks；删除 zip/文件夹并清理 options、损坏 options 仍可删除、缺包与非 zip 拒绝、非法名称）、版本回收站（移到 trash/ 保留全部文件与路径、条目名与计数/大小、列表按时间倒序与大小、跳过无效/空/多版本/文件条目、缺失与相对目录返回空；恢复移回 versions 并删除空条目、目标已存在拒绝且保留双方、无效条目名 theory、缺失/空/多版本条目拒绝；永久删除仅删目标条目且保留其它条目与已安装版本、非法条目名 theory；缺版本/非法 ID/相对目录/trash 为文件时删除失败；删除→恢复→再删除往返）：519 项
│  └─ FoxesLauncher.Desktop.Tests/ # 页面 ViewModel、导航、首页预检/补全/启动前自动补全（默认禁用/开启提示/自动补全再启动/无需补全直接启动/补全失败/补全后仍失败/预检变为不可补全）、实例操作/Mod 管理/Modrinth 搜索与安装（筛选参数、空查询、无结果、服务异常、已安装、游戏运行中拒绝、切换版本清理、必需依赖成功/部分失败/失败重试/列表刷新）、启动选项传递、账号设置（外置登录模式/字段/登录成功与失败/退出登录/校验/保存无密码）、首页账号就绪（未登录与信息变更阻止启动、外置登录请求与日志、运行中会话消失拒绝）、首页按版本启动设置（面板/保存/校验/恢复全局/启动生效/切换版本/删除清理/加载失败/全屏覆盖）、安装页（原版 + Fabric + Quilt + Forge + NeoForge）、隔离/下载源/启动选项（含全屏保存/还原）/Java 下载设置（含迟到进度不覆盖终态）、启动状态与日志、Modrinth 更新检查与更新（列表/计数/无更新/失败与异常/按钮禁用与互斥/关闭面板丢弃过期结果/更新刷新与已更新状态/新文件已存在/失败可重试/游戏运行中拒绝/启停 mod 清理更新列表/切换版本清理）、首页缺少 Java 时的一键下载（下载面板显示、版本要求映射、手动路径不提示、成功后自动选用与刷新、失败重试、迟到进度、下载中状态、启动中禁用、仍不满足、切换版本与刷新清理）、安装页 Modrinth 整合包导入（成功摘要与刷新、空路径、失败与异常、导入中禁用其它安装并报告进度、无效游戏目录禁用、实例名留空/自定义与目标提示）、Modrinth 历史版本选择（历史版本加载与详情、空列表与收起、加载失败、关闭面板丢弃过期结果、指定版本安装并刷新/依赖/失败重试/运行中拒绝、新搜索重置列表、切换项目只保留一个展开）、Modrinth 重复 mod 检测与清理（检测结果与版本详情、无重复、失败与异常可重试、运行中拒绝删除、检测中禁用搜索/更新、关闭面板丢弃结果、内联确认删除并刷新/清理更新状态、三个版本删除一个后保留组并更新摘要、删除失败保留文件、启停 mod 清理过期重复结果）、Modrinth 缺失依赖检查与补装（缺失依赖列表与固定版本/依赖方显示、无缺失、失败与异常可重试、检测中互斥并禁用搜索/更新/重复检测、关闭面板丢弃结果、补装 pinned 依赖并刷新/清理过期更新与重复状态、含必需依赖、失败可重试、根失败但依赖已装刷新、运行中拒绝、启停 mod 清理过期结果）、游戏版本页实例备份与恢复（备份列表加载与默认选择、无备份、创建备份并刷新列表与消息、无可用版本/损坏版本禁用、失败与异常、备份中禁用并忽略恢复、恢复留空目标传 null 并刷新版本/选中恢复版本、显式目标去空白、恢复中禁用备份与恢复、失败可重试、异常、备份列表读取失败仍显示版本）、游戏版本页整合包导出（Fabric 导出请求字段与成功消息、空白名称/相对路径/非 `.mrpack` 校验、版本留空传空串并显示默认版本、失败可重试与异常、无版本/仅损坏禁用与默认选择、导出中禁用备份并忽略恢复、备份/恢复中禁用导出、刷新清空消息并重置选择）、游戏版本页版本重命名（重命名请求字段与成功消息、启动设置迁移与无覆盖不迁移、空白名称/无效游戏目录校验、服务失败可重试与异常、迁移失败仍成功并提示、无版本/仅损坏禁用与默认选择、重命名中禁用备份/导出并忽略恢复、备份/恢复/导出中禁用并忽略重命名、刷新清空消息并重置选择）、资源包页（加载版本与资源包/启用状态与计数、空资源包提示、无效游戏目录与版本读取异常、列表失败/异常、options 警告、切换版本重新加载并清消息、启用/禁用与刷新、失败与异常、操作中禁用其它命令与版本选择、删除二次确认/取消/切换确认/失败、导入成功清空输入与失败保留输入/异常、无版本或仅损坏禁用与打开文件夹、打开文件夹创建目录与失败、刷新重载并清消息）、版本页回收站（加载条目与空状态/详情文案、恢复成功刷新并选中且保留启动设置、目标已存在与异常、永久删除二次确认/取消/切换确认/清理无其它使用者启动设置、仍有已安装版本或其它回收站条目时保留启动设置、删除失败与异常、无效游戏目录、回收站操作中禁用备份/导出/重命名并忽略它们、重命名/备份/导出中忽略恢复、回收站列表读取失败仍显示版本、刷新重载条目）：278 项
├─ docs/
│  ├─ architecture.md              # 架构、数据流、ProjBobcat 集成要点、扩展指南
│  ├─ roadmap.md                   # 阶段规划与当前进度
│  ├─ assets/foxes-logo.svg        # 原创品牌标志
│  └─ images/                      # 界面截图
├─ .github/workflows/ci.yml        # 三平台构建 / 测试 / 发布
├─ Directory.Build.props           # 公共构建属性
├─ Directory.Packages.props        # 集中包版本管理
├─ FoxesLauncher.Desktop.slnx      # 解决方案
└─ global.json                     # SDK 选择（10.0.100，rollForward: latestMajor）
```

## 架构速览

```mermaid
flowchart LR
    Desktop["FoxesLauncher.Desktop<br/>Avalonia 视图 / ViewModel / 组合根"]
    Core["FoxesLauncher.Core<br/>领域模型 / 抽象 / 设置 / 规则"]
    Backend["FoxesLauncher.Backend<br/>ProjBobcat 适配"]
    Platform["FoxesLauncher.Platform<br/>应用路径 / Java 发现"]
    ProjBobcat[("ProjBobcat 2.1.2")]
    JVM[("本机 Java")]
    Game[("Minecraft 进程")]

    Desktop --> Core
    Desktop --> Backend
    Desktop --> Platform
    Backend --> Core
    Backend --> ProjBobcat
    Backend --> JVM
    Platform --> Core
    Platform --> JVM
    ProjBobcat --> Game
```

依赖只允许指向 `Core`：`Core` 不知道 Avalonia、ProjBobcat 或操作系统；界面通过 `IGameLauncher`、`IJavaRuntimeProvider`、`ISettingsService`、`IModCatalogService` 等接口与实现解耦。启动核心被隔离在 `Backend`，为后续替换或混用 CmlLib.Core、接入下载/整合包能力留出空间。

更详细的设计、线程模型、ProjBobcat 2.1.2 的坑位与扩展步骤见 [docs/architecture.md](docs/architecture.md)。

## 启动流程

```text
首页 / 游戏版本 / 安装版本
  ├─ 版本页：IGameLauncher.GetInstalledVersionsAsync → ProjBobcat GetAllGames()
  │    └─ 映射为 GameVersion（加载器、Java 要求、损坏原因）→ 按可用性排序
  ├─ 安装页：IGameInstallService.GetAvailableVersionsAsync（官方或 BMCLAPI 版本清单）
  │    ├─ InstallVersionAsync → 写入版本 JSON（原子）→ 复用资源补全
  │    ├─ ILoaderInstallService.InstallLoaderAsync（Fabric/Quilt）→ 官方 Meta profile JSON（保留 JVM 参数，仅改写 id）
  │    │    → 写入新的版本目录 → 复用资源补全下载加载器运行库
  │    ├─ ILoaderInstallService.InstallLoaderAsync（Forge）→ 下载官方 Forge 安装器 → Java --installClient（处理 launcher_profiles）
  │    │    → 安装器创建版本与 Forge 库 → 复用资源补全补齐原版资源
  │    ├─ ILoaderInstallService.InstallLoaderAsync（NeoForge）→ ForgeCDN 元数据与安装器 → 读取安装器内嵌依赖清单，从 ForgeCDN 预取库（SHA1）
  │         → Java --installClient（处理 launcher_profiles）→ 安装器创建 versions/neoforge-<版本> → 复用资源补全
  │    └─ 「导入 Modrinth 整合包」→ IModpackImportService.ImportAsync（解析 .mrpack → 安装声明的 Minecraft 与加载器 → 下载并校验整合包文件 → 解压 overrides / client-overrides）→ 刷新已安装版本与加载器列表
  └─ 首页选中版本：IGameLauncher.CheckPreflightAsync → 通过 / 提示 / 缺失项（「补全资源」）
       ├─ IGameInstanceService.CountModsAsync → mod 数量
       ├─ 「打开实例目录」→ IExternalShell.OpenDirectory
       ├─ 「管理 mod」→ IGameInstanceService.ListModsAsync / SetModEnabledAsync / DeleteModAsync（仅 versions/<id>/mods 顶层的 .jar 与 .jar.disabled）→ 重命名/删除 → 刷新列表与 mod 数量
       │    └─ 「从 Modrinth 安装 mod」→ IModCatalogService.SearchModsAsync / InstallLatestAsync（按当前版本加载器与 Minecraft 版本筛选；取最新兼容版本主文件、递归解析并先安装必需依赖、校验 SHA1/大小后写入 versions/<id>/mods）→ 刷新列表与 mod 数量
       │    └─ 「历史版本」→ IModCatalogService.GetVersionsAsync（最多 10 个兼容版本）→ 选择后 InstallSpecificVersionAsync（按版本 ID 取版本、解析该版本必需依赖、校验后安装）→ 刷新列表与 mod 数量
       │    └─ 「检查 Modrinth 更新」→ IModCatalogService.CheckUpdatesAsync / UpdateInstalledAsync（已启用 jar 的 SHA1 批量查询最新兼容版本；确认当前文件与最新版本未变后下载校验，替换同名文件或写入新文件并移除旧文件）→ 刷新列表与 mod 数量
       │    └─ 「检测重复 mod」→ IModCatalogService.CheckDuplicatesAsync（已启用 jar 的 SHA1 经 /v2/version_files 识别项目；同一项目 ≥2 个文件成组、组内按发布时间降序；标题失败回退项目 ID）→ 逐个确认后用 IGameInstanceService.DeleteModAsync 删除所选文件 → 刷新列表与 mod 数量
       │    └─ 「检查依赖」→ IModCatalogService.CheckDependenciesAsync（已启用 jar 的 SHA1 识别项目/版本与 required 依赖；同一项目未安装则列为缺失并附固定版本与依赖方文件）→ 「安装」调 InstallMissingDependencyAsync（固定版本优先、不可用回退最新兼容，并递归安装必需依赖）→ 刷新列表与 mod 数量
       ├─ 「下载 Java N」→ IJavaInstallService.InstallAsync（自动模式缺少合适 Java 时显示；下载并校验官方运行时 → 重新探测 → 自动选用，不写设置）
       ├─ 「启动设置」→ IVersionLaunchOptionsService（config/version-launch-options.json）→ 按版本覆盖内存/窗口/GC/额外 JVM 参数；「恢复全局」删除覆盖；摘要显示跟随全局/按版本覆盖
       ├─ 「删除版本」→ 二次确认 → IGameInstanceService.TrashVersionAsync（versions/<id> → trash/<id>-<时间>/<id>/，保留文件与专属启动设置）→ 重新扫描（不删除启动设置）
       └─ 「补全资源」：IGameInstallService.CompleteResourcesAsync
            └─ 校验已有文件 SHA1，只下载缺失或校验失败的客户端 jar、运行库/本地库、资源索引与资源

游戏版本页 → IGameLauncher.GetInstalledVersionsAsync（版本卡片）→ IInstanceBackupService.ListBackupsAsync（backups/*.zip）
  ├─ 「备份所选版本」→ IInstanceBackupService.BackupAsync（versions/<id> 全部文件 → backups/<id>-<时间>.zip，先写 .part 后移动）→ 刷新备份列表
  ├─ 备份条目「恢复」→ IInstanceBackupService.RestoreAsync（校验 zip 条目/路径/上限 → 写入 versions/<目标名>，版本 JSON 改名并改写 id；目标已存在拒绝）→ 重新扫描版本并选中恢复出的版本
  ├─ 「导出整合包」→ IModpackExportService.ExportAsync（校验请求与实例 → 计算 mods 顶层 .jar 的 SHA1/SHA512 → 每批 64 个 POST /v2/version_files 识别 → 命中写入 index files，未识别 mod 与 config/ 写入 overrides → 写 modrinth.index.json → zip 的 .part 后移动；输出已存在拒绝，不修改实例）
  ├─ 「重命名版本」→ IGameInstanceService.RenameVersionAsync（校验新旧版本名/目标不存在/无其它版本 inheritsFrom 引用 → 读版本 JSON → 改名目录 → 版本 JSON 改名并改写 id，失败回滚）→ 迁移按版本启动设置 → 重新扫描版本并选中新版本
  ├─ 回收站（ListTrashAsync）：条目「恢复」→ IGameInstanceService.RestoreTrashAsync（trash/<条目>/<版本> → versions/<版本>；目标已存在、条目无效或链接时拒绝）→ 重新扫描版本并选中；条目「永久删除」→ 二次确认 → DeleteTrashEntryAsync（删除 trash/<条目>；清理无其它已安装版本/回收站条目使用的专属启动设置）→ 刷新回收站
  └─ 回收站加载在进入/刷新页面时进行，读取失败只在回收站卡片内提示，不阻断版本列表

资源包页 → IGameLauncher.GetInstalledVersionsAsync（实例选择）→ IResourcePackService.ListAsync（resourcepacks 顶层 zip/文件夹 + options.txt 的 resourcePacks 启用状态）
  ├─ 「启用/禁用」→ IResourcePackService.SetEnabledAsync（校验资源包与 options.txt → 更新 resourcePacks/incompatibleResourcePacks → 临时文件替换）→ 重新列出
  ├─ 「导入资源包」→ IResourcePackService.ImportAsync（校验绝对路径/.zip/大小/根 pack.mcmeta → 复制 .part 后移动）→ 重新列出
  ├─ 「删除」→ 二次确认 → IResourcePackService.DeleteAsync（清理 options.txt 条目 → 删除 zip 或文件夹）→ 重新列出
  └─ 「打开资源包文件夹」→ IExternalShell.OpenDirectory（versions/<id>/resourcepacks）

设置页 → 校验（账号、目录、玩家名、内存、Java 路径、窗口分辨率、GC、额外 JVM 参数、全屏等）→ settings.json（临时文件 + 原子替换）
  ├─ 「登录并准备」→ IExternalAccountService.LoginAsync → YggdrasilAuthenticator 验证账号（要求 selectedProfile）→ 下载/校验 authlib-injector（官方或 BMCLAPI，SHA256）→ 仅内存会话
  └─ 「下载并安装 Java」→ IJavaInstallService（Mojang 官方运行时清单 → 逐文件下载/SHA1 → 数据目录 java/<component> → 探测）→ 填入 Java 路径

点击「启动游戏」→ 校验启动请求与账号（外置未登录/信息变更 → 禁用并提示）→ 检查版本目录
  └─ 解决 Java：手动探测，或发现（含数据目录 java 子目录中已下载的官方运行时）后按版本要求选择
       └─ 版本隔离策略（自动 / 始终隔离 / 始终共享）→ 计算本次游戏目录（与首页显示一致）
            └─ 启动前检查：解析后的 Libraries/Natives、客户端 jar、资源索引、隔离提示
                 ├─ 有阻断错误且未开启启动前自动补全 → 不启动，界面与日志列出缺失项
                 ├─ 开启启动前自动补全且有可补全错误 → 重新预检 → CompleteResourcesAsync（只补缺失/校验失败）→ 再预检 → 通过后继续；失败/仍缺文件/不可补全则不启动
                 └─ 通过 → 构造 DefaultGameCore + LaunchSettings + OfflineAuthenticator / YggdrasilAuthenticator（外置登录：加入 authlib-injector Agent 与 -Dauthlibinjector.noLogFile）
                      └─ GameLaunchOptionMapper（按版本覆盖优先，否则全局设置）：内存 → -Xms/-Xmx；GC → GcType；窗口 → --width/--height（全屏时不传）；额外 JVM 参数 → AdditionalJvmArguments；全屏 → AdvanceArguments = "--fullscreen"
                      └─ LaunchTaskAsync → 启动进度 / 游戏 stdout+stderr / 退出事件
                           └─ IProgress<LaunchLogEntry> → 首页日志面板与状态
```

日志安全：ProjBobcat 会把完整启动参数（含访问令牌）作为一条启动日志发出，`Backend` 会识别并替换为“启动参数已生成（敏感内容已隐藏）”，不会把访问令牌写入界面或 Serilog 文件。

## 数据目录

| 内容 | Windows | macOS | Linux |
| --- | --- | --- | --- |
| 配置（`settings.json`） | `%APPDATA%\FoxesLauncher` | `~/Library/Application Support/FoxesLauncher` | `$XDG_CONFIG_HOME/FoxesLauncher` 或 `~/.config/FoxesLauncher` |
| 数据 | `%LOCALAPPDATA%\FoxesLauncher` | 同配置目录 | `$XDG_DATA_HOME/FoxesLauncher` 或 `~/.local/share/FoxesLauncher` |
| 缓存 | `%LOCALAPPDATA%\FoxesLauncher\cache` | `~/Library/Caches/FoxesLauncher` | `$XDG_CACHE_HOME/FoxesLauncher` 或 `~/.cache/FoxesLauncher` |
| 日志 | `%LOCALAPPDATA%\FoxesLauncher\logs` | `~/Library/Logs/FoxesLauncher` | `<数据目录>/logs` |
| 默认游戏目录 | `%APPDATA%\.minecraft` | `~/Library/Application Support/minecraft` | `~/.minecraft` |

外置登录按需下载的 `authlib-injector-<版本>.jar` 保存在数据目录的 `authlib-injector/` 子目录（便携模式为 `<FOXESLAUNCHER_HOME>/data/authlib-injector/`）；认证服务器、邮箱与账号模式保存在配置目录的 `settings.json`，密码与访问令牌不落盘。

## 已知限制与设计取舍

- **账号范围**：支持离线模式与外置登录（第三方 Yggdrasil + authlib-injector）；**微软正版登录（Microsoft OAuth）尚未实现**，也不接触微软凭据。离线玩家名只是本地生成的启动档案；两种模式的账号解析器都只存在于本次进程内存中，不写入 `launcher_accounts.json`。外置登录的密码、访问令牌与登录状态同样只保存在内存中，不写入 `settings.json`、日志或磁盘；重启启动器需要重新登录。
- **外置登录与 authlib-injector 的边界**：只支持 Yggdrasil 协议（`/authserver/authenticate`）与外置 authlib-injector；不实现微软 OAuth、多账号、令牌持久化/刷新或系统凭据库。认证服务器必须填写 Yggdrasil API 根地址（不要包含 `/authserver`），使用 HTTPS；仅 `localhost` / `127.0.0.1` / `::1` 允许 HTTP（便于本地认证服务器与测试）。登录要求认证服务器返回 `selectedProfile` 与访问令牌，否则无法确定档案；登录时验证一次，启动时由 ProjBobcat 的 `YggdrasilAuthenticator` 再次认证（可能产生两次认证请求），两次都使用内存中的凭据。authlib-injector 从官方 `latest.json` 获取最新版本（失败回退 BMCLAPI 镜像），下载后按元数据 SHA256 与 10 MB 大小上限校验，缓存到 `data/authlib-injector/authlib-injector-<版本>.jar`；元数据不可达时即使本地有缓存也不能完成登录；不提供自定义 Agent 版本、其它下载源或手动指定路径。启动时注入 `-Dauthlibinjector.noLogFile`（不写游戏目录 `authlib-injector.log`）与 `-javaagent:"<path>"=<API 根地址>`；Agent 路径支持空格（用引号包裹），但不能包含引号、等号或控制字符。不启用 authlib-injector 的 profile key / 聊天签名等额外功能；不保证与所有第三方认证服务器或所有 Minecraft 版本兼容。真实第三方服务器未验证，E2E 使用本地 mock Yggdrasil、真实 authlib-injector 1.2.8 与原版 1.21.8；认证服务器返回的档案名与 UUID 会作为游戏用户名/UUID，启动器只展示与使用 `selectedProfile`。authlib-injector 为第三方组件（AGPL-3.0，附 Java Agent 例外），不随应用分发，按需下载，详见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
- **ProjBobcat 会写入游戏目录**：扫描已有版本时，其 `DefaultVersionLocator` 会创建 `versions/` 并向 `launcher_profiles.json` 写入档案条目。无版本或目录不存在时，本项目的适配层会提前返回，不创建 `versions/`。游戏目录需要可写；如果 `launcher_profiles.json` 损坏或不可读，版本扫描会返回空列表、启动会提示“无法准备启动环境”；安装、补全与预检同样依赖 locator，会以解析失败告终。当前不会自动重建损坏的档案，具体原因写入日志。后续计划替换档案存储或给出更明确的诊断与自愈。
- **下载与补全的触发方式**：版本安装只在「安装版本」页点击安装时发生；默认情况下缺失文件只在首页点击「补全资源」时下载。可在设置中开启「启动前自动补全」：点击「启动游戏」时若预检有可补全问题，会先只补全缺失/校验失败的文件再启动（见下方边界）。没有后台校验、后台自动修复、断点续传或多源测速。补全只处理客户端 jar、运行库/本地库、资源索引与资源对象，不修复存档/配置，也不处理旧版 virtual assets 与 logging 配置。BMCLAPI 可能限流或重置连接，失败时会重试并回退官方源。原版安装目前仅支持带 `downloads.client` 与 `assetIndex` 的现代版本（正式版/快照）；更老的版本会返回明确错误。
- **Java 选择是启发式的**：自动模式按版本 JSON 的 `javaVersion.majorVersion` 选择主版本一致或更高的 Java；未匹配到足够新的 Java 时会明确拒绝自动启动并提示。没有覆盖全部发行版安装位置；找不到时可在设置中手动指定，或使用下方说明的 Java 运行时下载。
- **Java 运行时下载的边界**：在设置页手动选择主版本（8 / 17 / 21 / 25）后点击「下载并安装 Java」；只从 Mojang 官方运行时清单下载（按主版本映射到 `jre-legacy` / `java-runtime-gamma` / `java-runtime-delta` / `java-runtime-epsilon`），需要访问 `launchermeta.mojang.com` 与 `piston-data.mojang.com`，没有镜像、断点续传；自动模式下缺少合适 Java 时首页会提示并提供一键下载（见下条），但不会自动触发下载。每个运行时约 100 MB，安装到启动器数据目录的 `java/<component>`，重复安装会替换同组件目录；不修改系统 Java，不提供清理入口。官方清单没有 Linux arm64 等平台的运行时，这类平台会提示不支持。目前只在 Windows 上做了真机验证；下载的运行时由探测流程优先扫描，可通过「还原修改」或清空 Java 路径恢复自动/手动选择。
- **首页 Java 一键下载的边界**：仅在自动模式（未手动指定 Java 路径）且当前版本没有满足要求的 Java 时显示；手动指定路径（即使不可用或过低）时不显示，需前往设置处理；没有选中版本、版本损坏、设置无效或所需 Java 高于 25 时也不显示。支持下载 8 / 17 / 21 / 25：按版本 `javaVersion.majorVersion` 向上映射（如 22 → 25、未知要求 → 21；要求高于 25 不支持）。下载完成只重新探测并自动选用，不写 `settings.json`、不自动启动游戏；同一时间只允许一个下载，下载中「下载 Java」按钮禁用；切换版本或刷新首页会清空提示与进度文案（下载本身不取消，完成后按当前版本重新判断），没有取消按钮、断点续传或镜像；失败/异常显示中文错误并保留重试，迟到进度不会覆盖终态；下载的 Java 若仍不满足当前版本要求会保持面板与错误提示。只支持下载官方运行时，不修改系统 Java，不提供清理入口；Linux/macOS 未真机验证。
- **启动前自动补全的边界**：默认关闭；开启后只在用户点击「启动游戏」时触发，且仅当重新预检报告存在可补全问题（`CanRepair`）时才自动调用补全；仍只处理客户端 jar、运行库/本地库、资源索引与资源对象，不修复损坏的版本 JSON、旧版 virtual assets、logging 配置、存档与 mods。补全复用与手动「补全资源」相同的下载/校验/镜像回退与进度/日志；补全失败、补全后预检仍有错误、或预检变为不可补全时不会启动并显示原因。不会进行后台自动修复或静默修复（必须用户点击启动）；不会改动其它版本与启动选项；自动补全前的重新预检会读取磁盘上的最新状态。补全期间复用首页预检进度条并禁用相关操作；不提供单独的取消按钮（可关闭启动器终止下载）。已实测 Windows 上原版 1.21.8（删除一个 lwjgl 运行库 → 自动只补 1 个文件并启动，退出码 0）；其它失败路径由单元测试覆盖。
- **加载器与真实启动验证范围**：Windows 上已用真实 Fabric 1.21.8 模组实例验证自动隔离、加载器识别与启动（148 个 mod、退出码 0），用全新安装的原版 1.21.8 验证了安装、预检、补全与启动，在启动器内安装 Fabric 0.20.1 后加载 4 个 mod（共 50 个 mod 条目）正常启动，通过 Forge 官方安装器安装 Forge 58.1.26 启动到 `Minecraft* Forge 1.21.8` 标题画面（退出码 0），通过 Quilt Meta v3 安装 Quilt 0.30.2 启动到 `Minecraft* 1.21.8` 标题画面（日志显示 `Quilt Loader 0.30.2`，退出码 0），并通过 ForgeCDN 元数据/安装器与依赖预取安装 NeoForge 21.8.57 启动到 `Minecraft NeoForge* 1.21.8` 标题画面（日志显示 `Launching target 'neoforgeclient'` 与 `NeoForge mod loading, version 21.8.57`，退出码 0）。加载器来自版本 JSON / 安装器生成的 `mainClass` 与库，启动器**不需要也不执行加载器注入**；外置登录则通过 authlib-injector Java Agent 注入认证。目前**可以安装 Fabric、Quilt、Forge 与 NeoForge**：OptiFine、LiteLoader 等安装尚未实现。NeoForge 只实测了 Windows 上 1.21.8 + 21.8.57，且需要 `neoforged.forgecdn.net` 可达；其它 Minecraft 版本的版本前缀映射仅由单元测试覆盖。Linux/macOS 只在 CI 中验证了构建、测试与发布，尚未做真机游戏启动验证；微软正版账号、真实第三方 Yggdrasil 认证服务器、旧版原版/整合包与后台自动修复也未验证；启动前自动补全只实测了原版 1.21.8；Modrinth 搜索与安装只在 Windows 上实测了 Fabric 1.21.8：Sodium 0.7.3 单独安装，以及 Iris（自动安装 pinned Sodium 0.7.2）与 Mod Menu（自动安装 Fabric API、Text Placeholder API）的依赖自动安装与游戏加载；外置登录只在 Windows 上以本地 mock Yggdrasil + 真实 authlib-injector 1.2.8 + 原版 1.21.8 验证（错误密码被拒、重启后需重新登录、游戏以 `AuthProbe` 启动退出码 0、退出登录后禁用启动）。
- **实例管理的边界**：可以打开版本目录、显示 mod 数量、删除版本（先移到回收站，见下条）；不会自动备份，也不会清理 `launcher_profiles.json` 中残留的档案条目。批量管理、跨进程运行检测与删除后清理 profile 条目尚未实现；版本重命名、版本回收站、实例备份与恢复、导出见下方边界（备份存放在 `backups/`，删除版本不会删除已有备份）。删除仅在本启动器认为“游戏未运行”时允许；如果游戏由其它进程启动，删除可能因文件占用而失败并给出提示。不要用「始终共享」模式下删除版本来清理共享目录的存档——共享模式下存档在 `.minecraft/saves`，不属于版本目录，不会被删除。
- **实例备份与恢复的边界**：备份只打包 `versions/<版本名>` 目录（不包含 `libraries`/`assets`、其它版本或共享模式根目录的 `mods`），只复制普通文件，遇到链接目录/文件直接拒绝；备份写入 `<游戏目录>/backups/<版本名>-<yyyyMMdd-HHmmss>[-N].zip`（先写 `.part` 再移动；同名自动 `-2`、`-3`…）；上限 20000 个文件、单文件 2 GB、总计 8 GB；不提供取消/进度百分比/自动清理旧备份/保留策略。恢复只接受绝对路径的 `.zip`（≤4 GB），解压前校验：单一版本根目录且名称合法、条目路径安全（拒绝 `..`、绝对/反斜杠/非法字符/保留设备名/空段）、拒绝符号链接与重复路径（Windows 大小写不敏感）、必须包含 `<根>/<根>.json`（≤8 MB 且可解析的 JSON 对象）；上限同备份（归档 4 GB、解压后 8 GB、20000 文件、单文件 2 GB）；目标版本名默认 `<原名>-restored` 或输入值，需为安全版本名且不允许 Windows 保留名，目标已存在（目录或文件）时拒绝、不覆盖；只新建目标目录，不修改其它版本、`launcher_profiles.json` 或游戏共享目录；恢复出的版本 JSON 改名为 `<目标名>.json` 并改写 `id`（其余字段保留）；解压失败会尽力删除已创建的目标目录；不校验版本 JSON 内部库/资源完整性（启动前预检仍会检查），不处理备份内的路径引用或绝对路径配置；不做备份加密/压缩率选择/增量备份/云同步；备份与恢复为单线程异步操作，不可取消/暂停，失败保留已有文件并显示中文错误。真实 E2E 仅 Windows 上 Fabric 1.21.8 + Iris 1.9.6 + Sodium 0.7.2 与配置标记文件；其它加载器、版本与失败路径由单元测试覆盖。
- **版本重命名的边界**：只重命名 `versions/<id>` 直接子目录（不接受路径、链接目录）；页面只允许选择非损坏版本，后端要求 `versions/<id>/<id>.json` 存在、是普通文件且可解析为 JSON 对象；新版本名须通过 `InstallRequestValidator.IsSafeVersionId` 与 `TryNormalizeRelativePath`（拒绝路径分隔符、`.`/`..`、Windows 保留设备名如 `CON`/`NUL`/`COM1`、以空格或点结尾、控制字符），不能与原版本名相同（忽略大小写，不支持仅改大小写）；目标目录/文件已存在时拒绝且不覆盖；被其它版本 JSON 的 `inheritsFrom` 直接引用时拒绝（最多列出 3 个子版本名），需先重命名或移除子版本；不检查更深的间接引用或其它自定义字段引用。改名时把版本 JSON 改名为 `<新名>.json` 并改写 `id`，其余字段与所有文件原样保留；移动目录后改写 JSON 失败会尝试回滚目录与 JSON，回滚失败提示检查 `versions`；不修改 `libraries`/`assets`、其它版本、`launcher_profiles.json` 或游戏共享目录。按版本启动设置由界面在重命名成功后迁移（先保存新键再删除旧键；迁移失败时重命名仍成功并提示到首页重新保存，旧键可能保留）；全局启动选项、Java、下载源与隔离策略不受影响。不提供批量重命名、撤销/历史或进度/取消；不改写其它版本中指向旧名的 `inheritsFrom`，也不重命名 mods/存档内引用旧版本名的内容；游戏运行中重命名可能因目录占用失败并提示。真实 E2E 仅 Windows 上 Fabric 1.21.8 + Iris 1.9.6 + Sodium 0.7.2 + 配置标记文件（含被继承原版/目标已存在拒绝与启动设置迁移）；Quilt/Forge/NeoForge、损坏版本与失败路径由单元测试覆盖。
- **版本回收站的边界**：只管理 `<游戏目录>/trash/` 下符合本启动器结构（`trash/<条目>/<版本名>/` 且条目名安全）的目录；`trash` 为文件/链接、条目或版本目录为链接、条目无版本目录或多个版本目录时拒绝操作；列表忽略不符合结构的条目（不自动清理）。删除版本只移动 `versions/<id>` 目录（不复制），保留全部文件与专属启动设置，不修改其它版本、`libraries`/`assets`、`launcher_profiles.json`；目标版本目录不存在、游戏目录无效、`trash` 为文件/链接时失败。条目名 `<版本名>-<yyyyMMdd-HHmmss>` 冲突时追加 `-2` 等后缀（最多 200 次尝试）；不提供自定义条目名/恢复目标名、批量删除/批量恢复、回收站容量上限、自动清理/过期策略、压缩、撤销删除回收站条目或跨磁盘移动。恢复只恢复到 `versions/<原版本名>`（版本 JSON 与文件原样保留、不改写 id）；`versions/<原版本名>` 已存在时拒绝且不改动回收站与现有版本；恢复成功后尽力删除空条目目录（失败仅留下空条目，下次列表忽略）；不检查版本 JSON 完整性。永久删除需界面二次确认，递归删除 `trash/<条目>`；仅当没有其它已安装版本或其它回收站条目使用同一版本名时，才尽力清理该版本名的专属启动设置（清理失败只记日志、不阻断删除；仍有使用者时保留）；不删除对应备份。移动/恢复前统计文件数量与大小（跳过链接、读取失败按失败处理）；操作在后台线程执行、单线程串行，不提供取消/进度百分比；不检测外部进程启动的游戏（占用时失败并提示）；真实 E2E 仅 Windows 上原版 1.21.8；Fabric/Quilt/Forge/NeoForge、链接、输出失败与边界组合由单元测试覆盖。
- **资源包管理的边界**：只管理 `versions/<版本名>/resourcepacks` 顶层的 `.zip` 文件与文件夹（不扫描子目录、不识别其它扩展名、不支持共享模式根目录 `resourcepacks` 或其它版本）；启用状态只读写该实例 `options.txt` 的 `resourcePacks`（禁用时同时移除 `incompatibleResourcePacks` 中的 `file/<名字>`）；只按文件/文件夹名匹配 `file/<名字>`（忽略大小写），不读取 `pack.mcmeta` 判断兼容性、不校验 `pack_format`、不修改资源包内容；`options.txt` 不存在时启用会新建仅含 `resourcePacks` 的文件，行缺失时按 `["vanilla"]` 追加；`options.txt` 无法读取/解析或为链接时拒绝启用/禁用（删除会尽量清理，解析失败则跳过清理）；只改动 `resourcePacks`/`incompatibleResourcePacks` 两行并保留其它行、换行风格与既有条目顺序；写入用 `options.txt.foxes.tmp` + 替换，失败清理临时文件；启用/禁用只改 options，不复制或移动资源包文件。导入要求本地绝对路径 `.zip`（≤512 MB、非空、非链接），校验 zip 可读、条目 ≤20000、根目录存在 `pack.mcmeta`（≤256 KB 且为 JSON 对象），复制为 `.part` 后移动，同名拒绝覆盖、源文件已在 resourcepacks 内时拒绝；导入后不自动启用。删除需界面内二次确认，zip 直接删除、文件夹递归删除并拒绝包含链接的文件夹；不提供回收站/撤销。游戏运行中修改可能因文件占用失败，且游戏退出时可能写回旧 options；无法检测外部进程启动的游戏。不提供资源包搜索/下载/更新/排序/拖拽，也不管理共享根目录或光影包；真实 E2E 仅 Windows 上 Fabric 1.21.8（zip 与文件夹资源包、导入/启用/禁用/删除与启动日志核对）；其它加载器/版本、链接、上限与失败路径由单元测试覆盖。
- **Mod 管理的边界**：只管理 `versions/<版本名>/mods` 顶层的 `.jar` 与 `.jar.disabled` 文件；不识别其它扩展名、子目录 mod 与共享模式根目录 `mods`。禁用是追加 `.disabled` 后缀（加载器是否忽略取决于加载器本身，Fabric/Quilt 会忽略；Forge 也按扩展名忽略）；启用/禁用不会修改文件内容。若同一 mod 同时存在 `.jar` 与 `.jar.disabled`，启用/禁用会拒绝并提示先手动处理重复文件，不会覆盖。删除不可恢复、无备份；仅修改 mods 目录中的单个文件，不删除存档/配置。`mods` 目录若为链接（junction/符号链接）会拒绝启用/禁用与删除，避免改写外部目录；运行状态只来自本启动器当前会话，外部启动的游戏可能占用文件导致操作失败并提示。不读取 mod 元数据（名称取自文件名），不做依赖/版本兼容检查；Modrinth 搜索与安装见下条，CurseForge 未支持。
- **Modrinth 搜索与安装的边界**：只支持 Fabric / Quilt / Forge / NeoForge 实例，首页选中原版、OptiFine 等其它加载器时显示不支持提示；筛选按实例声明的加载器精确匹配（Quilt 不会回退到 Fabric 版），并带上实例的 Minecraft 版本。搜索只返回相关度前 8 项，无分页、排序、类型/分类筛选、图标或项目页；「安装最新版」取版本列表中的最新兼容正式版（`release`），没有正式版时取首个兼容版本；另可通过「历史版本」列出最多 10 个兼容版本并安装指定版本（见下条）。安装时会读取所选版本声明的 `required` 依赖并递归安装：优先使用依赖指定的 `version_id`（该版本不存在、不兼容或不属于该项目时回退到该依赖的最新兼容版本），否则取最新兼容版本；忽略 `optional` / `embedded` / `incompatible` 依赖；必需依赖按“传递依赖在前、直接依赖在后”的顺序先于根 mod 安装，最多 16 个依赖、8 层；依赖项目标题查询失败时回退显示项目 ID。只比较同名文件：同名同 SHA1 跳过，不同拒绝覆盖；不检测同一 mod 的其他版本/项目冲突（重复 mod 检测与清理见后文）——已装旧版本（文件名不同）时可能同时存在多个版本，也不会停用/删除旧文件；不卸载、不检查冲突，不读取 jar 元数据或判断实际运行兼容性（除 Modrinth 声明的 loader 与 game_versions 外）。某个必需依赖安装失败时根 mod 不安装（已存在的根 mod 保留）；依赖已安装但根 mod 下载/校验失败时，已安装的依赖会保留，界面刷新列表/数量并提示已安装的依赖。只下载主文件（无主文件时取首个文件，要求 HTTPS、`.jar`、安全的纯文件名、大小不超过 256 MB），下载前查同名文件：SHA1 相同则跳过下载并提示，不同则拒绝覆盖并保留原文件；下载写入同目录临时 `.part` 文件，校验大小与 SHA1 后原子移动。仅写 `versions/<版本名>/mods`，不写共享模式根目录 `mods`；拒绝链接/联接形式的版本目录或 mods 目录、拒绝路径越界与项目 ID 非法。API 请求超时 30 秒、下载超时 180 秒（逐请求超时，没有总超时）；无镜像、无离线缓存，Modrinth 限流或网络失败只显示中文错误；没有下载进度百分比，只显示“正在安装…”与状态消息；安装后的 `.jar` 为启用状态，不处理 `.jar.disabled`。真实网络 E2E 只在 Windows 上验证了 Fabric 1.21.8：Sodium 0.7.3 单独安装，以及 Iris（自动安装 pinned Sodium 0.7.2）与 Mod Menu（自动安装 Fabric API 与 Text Placeholder API）并随游戏加载；其它加载器、版本、依赖组合与失败路径由单元测试覆盖，CurseForge 未支持。
- **Modrinth 历史版本选择的边界**：只列出与当前实例加载器、Minecraft 版本兼容且主文件合法的版本，最多 10 项（按 Modrinth 接口顺序，通常发布时间倒序）；不筛选 release/beta/alpha 类型，不提供版本搜索、分页或按日期/类型过滤；只取主文件（primary 优先，否则首个）。点「安装」只安装该版本主文件与其声明的必需依赖（规则与最新版相同：pinned `version_id` 优先、不可用回退最新兼容；忽略 optional/embedded/incompatible；上限 16 个/8 层；失败语义相同）；不安装其它版本，也不删除已存在的同名/其它版本文件（同名同 SHA1 跳过、同名不同拒绝覆盖），因此可能与已安装的新版本共存而不做冲突处理；不自动降级/固定依赖版本。安装历史版本不会把搜索结果标记为“已安装最新版”，之后「检查更新」可能把该旧文件列为可更新；版本列表加载失败只在对应结果内显示错误并可重试；切换项目、重新搜索或关闭面板会收起并丢弃过期结果；一次只展开一个项目的版本列表。真实 E2E 仅 Windows 上 Fabric 1.21.8 + Sodium 0.7.2（4 个兼容版本之一）；其它项目、加载器、版本类型与失败路径由单元测试覆盖。
- **Modrinth 重复 mod 检测与清理的边界**：只扫描 `versions/<版本名>/mods` 顶层已启用的 `.jar`（忽略 `.jar.disabled`、其它扩展名与子目录），以 SHA1 经 `POST /v2/version_files` 识别 Modrinth 项目，不读取 jar 元数据，因此未识别的 jar 不参与检测；只把同一 `project_id` 对应 2 个及以上文件的组列为重复（同一 SHA1 但文件名不同会列出全部文件名），同一 mod 多个版本各自列为更新的语义不变；不判断加载器与 Minecraft 版本兼容性，也不区分 release/beta/alpha。每批最多 64 个 SHA1、逐请求 30 秒超时（无总超时、无重试/缓存），项目标题查询失败回退项目 ID；空目录/无重复正常提示，缺版本目录、链接/越界目录、mods 目录读取失败、HTTP 失败与坏 JSON 显示中文错误。检测只读，可与游戏运行并存；删除必须逐个内联确认（一次只确认一个文件），复用 `IGameInstanceService.DeleteModAsync` 只删所选文件，不删其它 mod、不做批量清理、不解决同一 mod 与其它项目的版本冲突、不处理同名文件（安装阶段已防护）；游戏运行中、启动、修复、删除版本、安装或检查更新/检测中拒绝删除；删除成功后刷新 mod 列表与数量、清理过期的更新检查结果，删除失败保留文件并显示错误；切换版本、关闭面板，或启用/禁用、删除、安装、更新 mod 后清理过期检测结果；检测中禁用搜索、更新检查与安装。真实 E2E 仅 Windows 上 Fabric 1.21.8 + Sodium 0.7.2 与 0.7.3；其它加载器、版本、文件组合与失败路径由单元测试覆盖。
- **Modrinth 缺失依赖检查与补装的边界**：只检查 `versions/<版本名>/mods` 顶层已启用的 `.jar`（忽略 `.jar.disabled`、其它扩展名与子目录），以 SHA1 经 `POST /v2/version_files` 识别 Modrinth 项目/版本并读取版本声明的依赖，不读取 jar 元数据，因此未识别的 jar 无法参与检查；只看 `required` 依赖（忽略 optional/embedded/incompatible 与自身依赖）；同一 `project_id` 已有任一已安装文件即视为已满足，不比较依赖版本与已装版本是否一致，也不判断兼容性；没有 `project_id` 或 `project_id` 非法的依赖条目被忽略；多个依赖方指定不同固定版本时不固定版本（安装取最新兼容）；每批最多 64 个 SHA1、逐请求 30 秒超时（无总超时、无重试/缓存），项目标题失败回退项目 ID；空目录/无缺失正常提示，缺版本目录、链接/越界目录、mods 读取失败、HTTP 失败、坏 JSON 与不支持加载器/非法 MC 版本显示中文错误。检测只读、可与游戏运行并存；补装优先用依赖方指定的固定版本（不存在、不兼容或不属于该项目时回退到当前实例加载器与 Minecraft 版本的最新兼容版本；请求中 pinned 版本 ID 非法直接拒绝），并递归安装该依赖声明的必需依赖（与安装最新版相同的 pinned 优先/回退、可选忽略、16 个/8 层、失败语义与同名防护）；补装只写所选依赖及其必需依赖，不删除其它文件、不处理同一 mod 多版本冲突、不验证依赖与已安装 mod 的实际版本组合；游戏运行中、启动、修复、删除版本、安装、检查更新/重复检测/依赖检测中拒绝补装；成功后标记该项「已安装」、刷新列表/数量并清理过期的更新与重复结果，失败保留条目可重试（若部分必需依赖已安装会刷新并提示）；切换版本、关闭面板，或启用/禁用、删除、安装、更新 mod 后清理过期检测结果；检测中禁用搜索、更新检查、重复检测与安装。真实 E2E 仅 Windows 上 Fabric 1.21.8 + Iris 1.9.6 + Sodium 0.7.2；其它加载器、版本、依赖组合与失败路径由单元测试覆盖。
- **Modrinth 更新检查与安全更新的边界**：只检查 `versions/<版本名>/mods` 顶层已启用的 `.jar`（`.jar.disabled` 与其它扩展名不参与），以文件 SHA1 识别 Modrinth 项目，不读取 jar 元数据，因此 Modrinth 上不存在的自编译/修改版或未知来源 jar 不会被识别或列出；已是最新的 jar 只计入“识别”不列为更新。按 `POST /v2/version_files/update` 返回的兼容最新版本判断，每批最多 64 个哈希，逐请求超时 30 秒（无总超时、无重试/缓存）；API 限流或网络失败显示中文错误。同一 mod 的多个旧版本文件会各自列为更新；更新只处理所选单个文件：同名覆盖、异名写入后删除旧文件；若新文件名已存在且 SHA1 一致则只删除旧文件，不同则拒绝更新；当前文件在检查后被改动、或最新版本在检查后变化时拒绝并要求重新检查；更新不自动安装新版本新增的必需依赖，不处理 `.jar.disabled`，不提供回滚已删除旧文件的界面操作（异名写入后删除旧文件失败时会尝试删除新文件回滚并报告结果），也不做全量事务。没有“全部更新”一键操作，无更新历史、自动定时检查或忽略此版本。真实网络 E2E 只在 Windows 上验证了 Fabric 1.21.8 + Sodium 0.7.2 → 0.7.3，其它加载器、版本与失败路径由单元测试覆盖；CurseForge 未支持。
- **Modrinth 整合包导入的边界**：只支持 Modrinth `.mrpack`（zip + `modrinth.index.json`，formatVersion 1，game = minecraft）；不支持 CurseForge 或其它整合包格式、旧版整合包，以及“升级/更新整合包”语义——重新导入同一实例会补全缺失文件、替换校验不符文件并重新解压 overrides，但不会删除新版整合包中已移除的旧 mod/文件，也不删除实例里原有的其它文件；不提供可选文件勾选（统一安装 `required` 与 `optional`，忽略 `env.client=unsupported`），不解析/补装包外依赖，不执行整合包中的脚本。必须声明且只声明一个受支持的加载器（Fabric / Quilt / Forge / NeoForge）；Fabric / Quilt 可自定义实例名，留空时默认“整合包名 版本”，Forge / NeoForge 使用官方安装器固定实例名（自定义其它名字会被拒绝）；默认名与已有实例冲突时复用该实例（若加载器/MC 不匹配则由加载器安装校验拒绝），不会自动改名；实例名不能与原版版本名相同，会清洗非法字符并截断到 128 字符。文件只接受 HTTPS 下载地址（按顺序最多 8 个，失败回退下一个）；校验大小与 SHA1，存在 SHA512 时同时校验；`overrides` 与 `client-overrides` 覆盖实例内同名文件（client 后写），并拒绝覆盖 `versions/` 与 `<实例名>.json`；拒绝不安全路径/Windows 保留名/重复路径/越界；上限：`.mrpack` 512 MB、索引 8 MB、zip 条目 6000、单文件 512 MB、总计 4 GB、2000 个文件、overrides 单文件 256 MB/总计 512 MB/2000 个；超过上限或 env.client 无效直接失败。下载串行、无字节级进度（进度为文件计数与阶段）、无断点续传/取消按钮/镜像/代理设置；重试会重新校验并跳过已完成文件；失败返回中文原因与已完成计数，保留已安装的 Minecraft/加载器与已通过校验的文件，不自动回滚。只写目标实例与 Minecraft/加载器安装所需目录；不修改系统 Java 或其它实例；Forge / NeoForge 安装器需要 Java（使用设置中的 Java 或自动选择）。真实 E2E 仅 Windows 上 Fabulously Optimized 6.5.0（Fabric 1.21.1 + 0.19.3）；Quilt/Forge/NeoForge 整合包（含固定实例名）、环境/路径/上限/哈希失败与续传由单元测试覆盖；未验证非 Modrinth CDN 外部 URL 的真实下载、`.mrpack` 中的 `server` 环境与真实 Forge/NeoForge 整合包安装。
- **Modrinth 整合包导出的边界**：只导出到本地 `.mrpack`（Modrinth 格式，formatVersion 1、game=minecraft）；只支持 Fabric / Quilt / Forge / NeoForge 实例，要求 `versions/<版本名>/<版本名>.json` 可解析且带有效 `inheritsFrom`（自包含、无 `inheritsFrom` 的实例被拒绝）、`mainClass` 与 `libraries` 能识别加载器并从库名解析加载器版本；原版、OptiFine、LiteLoader 与未知加载器被拒绝。只扫描 `versions/<版本名>/mods` 顶层已启用的 `.jar`（忽略 `.jar.disabled`、其它扩展名与子目录；遇到链接目录/文件拒绝）；每个 mod 计算 SHA1 与 SHA512，每批 64 个 SHA1 调 `POST /v2/version_files` 识别，仅当返回文件的 `hashes.sha1` 与请求哈希一致且存在 HTTPS 下载地址时才写入索引；`env` 按 Modrinth 返回的 `client_side`/`server_side` 映射（`optional` / `unsupported` 保留，其余视为 `required`）；`files` 按 `path` 排序。索引上限 2000 个 mod 文件；单个 mod ≤512 MB、识别文件总计 ≤4 GB；归档 >512 MB 失败。未识别的 mod 原样放入 `overrides/mods/<文件名>`；只收集 `config/` 递归文件到 `overrides/config/...`，不打包存档、资源包、光影、`options.txt` 等其它文件；`overrides` 上限 2000 个文件、单文件 256 MB、总计 512 MB；不跟随链接、不保留空目录。输出路径必须是绝对路径且以 `.mrpack` 结尾（不区分大小写），已存在时拒绝覆盖，父目录自动创建；先写 `<输出>.part` 再移动，失败/取消清理临时文件。名称必填、≤100 字符，版本 ≤40 字符，均不能含控制字符；版本留空按 `1.0.0`。导出只读实例、不修改任何实例文件；不提供取消按钮/进度百分比；无重试/缓存/镜像/代理设置；不写索引中的 `server` 环境、不提供可选文件勾选、不支持 CurseForge 或其它格式，也不做整合包更新管理（重新导出需换输出文件名或先删除旧文件）；未识别 mod 随包但不会列入索引，也不会自动补装依赖；`overrides` 中的 mod 与 config 会在导入时原样解压。真实 E2E 仅 Windows 上 Fabric 1.21.8 + Iris 1.9.6 + Sodium 0.7.2 + 配置标记文件（导出 911 字节 `.mrpack` 后经本启动器导入为新实例并启动、退出码 0）；Quilt/Forge/NeoForge、随包 mod、上限与失败路径由单元测试覆盖，未验证真实 Quilt/Forge/NeoForge 实例导出与在 Modrinth 上的再次分发。
- **启动选项的边界**：窗口支持宽高或全屏（`--fullscreen`）；全局启动选项是所有版本的默认值，单个版本可在首页「启动设置」中覆盖内存/窗口/GC/额外 JVM 参数（见下条）。额外 JVM 参数按空白拆分为令牌，不支持引号与换行，最多 32 项、512 个字符；必须以 `-` 开头，禁止 `-Xms/-Xmx`（请使用内存设置）与 `-cp/-classpath/-jar`。GC 选项与 Java 版本不做兼容性检测：ZGC 需要 JDK 17+（Java 21 可用），不兼容时由 JVM 启动失败并在首页日志显示错误。额外参数会原样传给 Java 进程（系统进程列表中可见），但启动器日志只记录参数数量而不打印内容；不要在其中填写访问令牌等敏感信息。
- **全屏启动的边界**：全屏由 `GameArguments.AdvanceArguments = "--fullscreen"` 追加到游戏参数末尾（ProjBobcat 2.1.2 的 `Resolution.FullScreen` 未被消费）；全屏时忽略窗口宽高且不再传 `--width/--height`，窗口宽高仍保存在设置/覆盖中，关闭全屏后生效。ProjBobcat 2.1.2 只有在版本解析出的 `AvailableGameArguments` 含 `has_custom_resolution` 时才会处理窗口/全屏参数，因此旧版或缺少该标记的自定义版本即使勾选全屏也不会传入 `--fullscreen`；此外其 `ParseAdditionalArguments` 在 `ServerSettings` 与回退 `ServerSettings` 均为空时会提前返回、跳过后面的 `AdvanceArguments`，启动器因此传入一个默认空 `ServerSettings`（不产生任何服务器参数）。仅实测 Windows 上原版 1.21.8（整屏 1366×768、退出码 0）；其它版本与平台未真机验证。
- **按版本启动设置的边界**：只覆盖最小/最大内存、窗口宽高、GC、额外 JVM 参数与全屏五组启动选项；Java、下载源、版本隔离、玩家名与启动前行为仍使用全局设置。覆盖按整组保存，不支持只覆盖其中一项，也不提供“把此版本设置另存为全局”；游戏运行中可编辑并保存，但对正在运行的游戏不生效，下次启动生效。存储于配置目录 `version-launch-options.json`（`{"versions": { "<版本 ID>": { ... } }}`，版本 ID 查找不区分大小写）；文件缺失或损坏时按“没有覆盖”处理并写日志，不会改动 `settings.json`；无效条目（内存/窗口/GC/参数不合法或版本 ID 非法）加载时被忽略；保存与删除使用临时文件 + 原子替换；未保存的面板修改在切换版本、关闭面板或启动时丢弃，直接启动使用已保存的覆盖或全局设置。删除版本时会尽力删除其覆盖（清理失败只记日志，不阻断删除）。校验规则与全局启动选项相同。
- **Fabric 安装的边界**：元数据（加载器列表与 profile JSON）来自官方 `meta.fabricmc.net`，没有镜像回退；Fabric 库在 BMCLAPI 下载源下可走镜像并回退官方。版本名固定为 `<Minecraft 版本>-fabric-<加载器版本>`，安装页不提供自定义名称；若同名目录已存在且不是对应的 Fabric 实例，会拒绝覆盖以避免破坏已有实例（可用「游戏版本」页确认目录状态）。需要先安装对应的原版版本；原版目录、存档与 mods 不会被修改。
- **Quilt 安装的边界**：元数据（加载器列表与 profile JSON）来自官方 `meta.quiltmc.org` 的 v3 API，没有镜像回退；Quilt 自己的库（`org.quiltmc:*`）在 BMCLAPI 下载源下可走镜像，其余 Fabric 库同样可走镜像并回退官方。Quilt Meta v3 的列表没有 stable 标记且顺序不固定：服务按版本号自然排序并让稳定版（版本号不带 `-beta`/`-rc` 等预发布后缀）优先，默认选择最新稳定版；1.21.8 共 313 个版本，默认 0.30.2。版本名固定为 `<Minecraft 版本>-quilt-<加载器版本>`，不提供自定义名称；同名目录已存在且不是对应的 Quilt 实例时拒绝覆盖。需要先安装对应的原版版本；原版目录、存档与 mods 不会被修改。
- **Forge 安装的边界**：通过 **Forge 官方安装器**（`java -jar forge-installer.jar --installClient <游戏目录>`）安装，需要已安装原版版本、可用 Java（按原版 JSON 的 `javaVersion.majorVersion` 自动选择或使用设置中指定的 Java）以及访问 `maven.minecraftforge.net`、`maven.creeperhost.net` 等下载源的网络；安装耗时通常几十秒到数分钟，期间界面显示安装器输出的关键行。版本列表来自 Forge Maven 元数据（官方失败时回退 BMCLAPI），默认选择最新 Forge 版本；版本名固定为 `<Minecraft 版本>-forge-<Forge 版本>`，目标目录已存在且不是该 Forge 实例时会拒绝覆盖，已是该 Forge 实例时会跳过安装器只做资源补全。Forge 安装器会更新 `launcher_profiles.json`（缺失时由启动器创建最小有效档案；文件损坏时拒绝运行并提示修复/备份后删除）并可能创建/更新 `versions/<原版>/<原版>.jar`，不会删除存档或 mods。尚未实现 OptiFine/LiteLoader 安装。
- **NeoForge 安装的边界**：元数据（版本列表）、安装器与安装器依赖全部来自 ForgeCDN 镜像（`neoforged.forgecdn.net` 的 `/api/maven/versions/releases/net/neoforged/neoforge` 与 `/releases/<maven 路径>`）；当前网络到 `maven.neoforged.net` 不可达，因此启动器会读取安装器内嵌的 `install_profile.json` 与 `version.json`，把其中 libraries 的 artifact 按 SHA1/大小从 ForgeCDN 预取到 `libraries`（1.21.8 / 21.8.57 共 56 个、约 19 MB），已存在且校验通过的文件跳过；缺少或校验失败时返回“准备 NeoForge 依赖失败”且不运行安装器。官方安装器的 `--mirror` 只影响 Mojang 下载、不改变它从 `maven.neoforged.net` 下载自身库的行为，因此这里没有使用 `--mirror`。版本列表按版本前缀映射过滤：1.21+ 用 `{次版本}.{补丁}.`（如 1.21.8 → `21.8.*`，共 56 个），1.20.1 → `47.1.*`、1.20.2 → `20.2.*`、1.20.3/4 → `20.4.*`、1.20.5/6 → `20.6.*`；稳定版（版本号不含 `-`）优先并按版本号倒序，默认最新稳定版，其它 Minecraft 版本没有映射时返回空列表；旧版映射仅经单元测试，未真机安装。版本目录固定为 `neoforge-<NeoForge 版本>`（不含 Minecraft 版本前缀）；已存在且是 NeoForge 实例（`inheritsFrom` 匹配且 `mainClass` 或库名带 NeoForge 特征）时跳过安装器只做资源补全，否则拒绝覆盖。需要先安装对应原版与可用 Java（按原版 JSON 的 `javaVersion.majorVersion` 选择；1.21.8 需要 Java 21）；安装耗时取决于网络，首次通常 1–3 分钟。安装器会更新 `launcher_profiles.json` 并可能创建/更新父版本客户端 jar，在游戏根目录留下 `neoforge-<版本>-installer.jar.log`；失败没有回滚，已下载的库与安装器写入的文件会保留。安装器使用 `--installClient`，进度没有百分比，只转发关键输出行（下载器输出另保留最后 30 行；进程整体 600 秒超时）。本机只在 Windows 上真机验证了 1.21.8 + NeoForge 21.8.57，Linux/macOS 与其它版本组合未验证。
- **界面语言为简体中文**；暂未做多语言、深色主题与高对比度主题。当前固定浅色暖色主题。
- **高 DPI / 小屏**：默认窗口为 1220×800（DIP），最小 1000×620；在 1366×768@150% 这类极小工作区下仍可能需要最大化或滚动，首页主视觉按固定宽度设计，尚未做断点式响应布局。
- **无障碍**：主要文字对比度已按 WCAG AA 调整，侧边栏条目、仅图标的刷新按钮与账号表单控件已提供可读名称；表单标签关联、状态实时播报（live region）与日志复制仍未实现。
- **单实例与自动更新**尚未实现。
- **许可证**：项目自身代码与原创资产采用 MIT（见 [LICENSE](LICENSE)）；PCL2 的任何代码、图片、音频等资源均未被复用。

完整阶段规划见 [docs/roadmap.md](docs/roadmap.md)。

## 参与开发

- 提交前运行 `dotnet build FoxesLauncher.Desktop.slnx -c Release` 与 `dotnet test FoxesLauncher.Desktop.slnx -c Release`。项目开启 `TreatWarningsAsErrors`，请保持零警告。
- 新增业务逻辑优先放在 `Core` 并通过接口暴露；ProjBobcat 相关实现放在 `Backend`；平台相关实现放在 `Platform`；Avalonia 相关内容放在 `Desktop`。
- 不要把访问令牌、账号密码或其他凭据写入日志、测试夹具或仓库配置。

## 许可证与致谢

本项目新增的代码与文档以 [MIT 许可证](LICENSE) 发布，Copyright (c) 2027 EndlessMC Organization。

- [ProjBobcat](https://github.com/Corona-Studio/ProjBobcat)（MIT）：Minecraft 启动核心。
- [Avalonia](https://avaloniaui.net/)（MIT）：跨平台 XAML UI 框架。
- [.NET](https://dotnet.microsoft.com/)（MIT）与 [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet)（MIT）。
- [Serilog](https://serilog.net/)（Apache-2.0）。
- [Lucide](https://lucide.dev/)（ISC）：界面图标路径。
- [authlib-injector](https://github.com/yushijinhun/authlib-injector)（AGPL-3.0，附 Java Agent 例外；不随应用分发，按需下载）：外置 Yggdrasil 登录的运行时 Agent。
- 感谢 [PCL2](https://github.com/Meloong-Git/PCL) 社区在启动器功能与交互上的长期探索；本项目是独立实现，未使用其代码或资源。

第三方组件的完整许可说明与版权信息见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
