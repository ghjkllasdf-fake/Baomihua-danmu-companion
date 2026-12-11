# 开发与构建

普通用户请下载 Release；源码包只供开发，不包含便携运行时或构建产物。

## 原生 0.2 构建（当前）

当前入口是 `desktop/NativeHost` 与 `desktop/NativeProbe`，版本由 `desktop/NativeCommon.props` 固定。用户运行、采样、自启动、更新、WebView2 前置环境安装和卸载无需 PowerShell。本文的 PowerShell 命令仅用于开发环境准备和补充测试，发行构建使用下面的原生入口。

本地工具由 `native-toolchain.json` 固定：.NET SDK 10.0.403／运行时 10.0.14、WebView2 SDK 1.0.4314.35、Windows 投影 10.0.26100.84、微软 Evergreen Bootstrapper 1.3.307.15、Inno Setup 7.1.1。当前仅使用系统共享 Evergreen Runtime，不下载或分发历史 Fixed Runtime。按清单的官方来源准备 `.deps` 原始归档及对应解压目录；构建器校验归档、投影 DLL、引导程序和编译器，不修改全局 SDK。Node/npm 与 UI 依赖见后文和 `ui/package-lock.json`。

```text
npm.cmd --prefix ui ci --ignore-scripts
npm.cmd --prefix ui run lint
npm.cmd --prefix ui test
npm.cmd --prefix ui run test:e2e
.deps\dotnet\dotnet.exe run --project tests/NativeDistribution/NativeDistribution.csproj -c Release
node --test tests/release-package.test.mjs tests/native-archive.test.mjs tests/installer-guard.test.mjs tests/watcher-installer.test.mjs tests/browser-prerequisite.test.mjs tests/source-state.test.mjs
node scripts/check-release-mutation.mjs
node scripts/build-release.mjs --version 0.2.7.2 --installer-only
node scripts/build-release.mjs --version 0.2.7.2 --installer-only --include-api
node scripts/test-release.mjs --version 0.2.7.2 --installer-payload ABS_PAYLOAD
```

运行本地 .NET 时将 `DOTNET_CLI_HOME` 指向 `.deps/dotnet-home`。最终构建要求干净且已提交的源码；构建器强制 `npm ci --ignore-scripts`、.NET locked restore，并在构建后核对 HEAD、Git 状态和全部非忽略源文件字节。`--allow-dirty` 仅生成候选，不得用作最终交付。禁止覆盖同名产物。安装包和本地 `SHA256SUMS.txt` 位于 `artifacts/releases/0.2.7.2/`；普通版应用文件不得超过 210 MiB，includeAPI 使用独立的 350 MiB 预算，且白名单拒绝私有浏览器目录。

`test-release.mjs` 必须对最终字节运行：校验 ZIP、移动到中文／空格路径、在隔离数据目录和受限环境下完成真实握手、记录所有观测到的后代进程及系统稳定 Runtime 实际路径、确认退出；还实际执行自定义目录安装、拒绝已有安装直接换目录、原位重装、安装清单内同名替换文件覆盖、卸载及额外用户文件保留测试。若本机已有真实安装记录或同名开始菜单目录，它会拒绝运行，不会覆盖或卸载用户安装。测试报告保留在忽略的 `artifacts/shared-beta/final-validation/`，通过后仅清理本次测试目录。

非 `app` profile 使用隔离 `data-root/profile`，测试禁止读写真实 API 或浏览器数据。正常应用配置使用 `%LOCALAPPDATA%/BaomihuaDanmuCompanion`，不再使用程序目录下的 `.cache`。启动项迁移须用户显式操作；卸载按 Inno 安装日志删除程序文件（包括同名替换文件），只清理指向本安装的开机快捷方式；不递归清空目录或删除个人数据。

构建命令不会创建或推送 tag、GitHub Release。远程发布须单独取得授权：先审查并验证最终字节，推送相同来源提交的发布分支／标签，再创建 draft Release、上传限定文件、核对远程哈希后发布；`-beta.N` 版本标为 prerelease，`0.2.7.2` 正式版不标 prerelease，不重写旧标签／附件。不要上传本机完整日志。Windows 10 的完整 OS 验收、长期真实播放器及既有性能目标不因打包成功而视为通过。

历史上的 0.2.3 同版本重发是单次授权的例外，不改变一般禁止重写旧标签／附件的规则。旧版的字节摘要与撤回证据保留本地；相同版本不会触发更新提示。

正式版可用 `X.Y.Z`，或在同一三段版本上追加正整数修订号 `X.Y.Z.R`；Beta 仍只用 `X.Y.Z-beta.N`。检查更新按各段数值排序，`X.Y.Z.0` 与 `X.Y.Z` 等价，因此不要另发 `.0` 标签。Windows 文件版本的数字段上限是 65535；四段正式版还要用作 .NET `AssemblyVersion`，因此各段最多 65534。不要使用前导零。四段正式版的 `Version`、`AssemblyVersion`、`FileVersion`、发行标签（去掉 `v`）、清单版本和文件名使用同一完整版本号，不再额外拼 `.0`。

更新提示按公开标签而非 EXE 文件版本判断。历史 Beta 的 Windows 文件版本 `X.Y.Z.N` 可能与四段正式版重合；两者的公开版本仍不同，不能用文件版本来判断是否为同一发行。安装器仍按产品 ID 和安装路径原位安装，不用文件版本阻止覆盖或降级。0.2.4 及更老的三段检查器需要先通过三段正式版升级，不能直接发现四段版本。

### 播放器快捷按钮与托盘冷启动

快捷按钮由单独的受管 Probe 只读读取控制栏状态，不触发播放器 UIA、不写入播放器。运行时及对象结构通过验证、控制栏资源与已验证布局匹配时才显示；探测不可用不影响公共 SMTC 同步、弹幕或托盘。标准版与 includeAPI 使用共用的显示偏好与渲染路径。冷启动通过 `--tray-cold-runtime` 验证加载表面和真实 WebView 绘制；字幕切换需在最终包上实际回归。

用户可在“更多设置”中单独开启随爆米花启动。启用后，应用在当前用户启动文件夹创建独立快捷方式，并由隐藏的 --watch-player 进程轮询播放器窗口；同一个播放器会话最多拉起一个伴侣，播放器保持打开时用户退出伴侣不会反复拉起，关闭并重新打开播放器后才再次触发。关闭开关会删除该快捷方式并让 watcher 退出。监听仅依据播放器窗口是否存在，不绑定播放器版本或私有版本号；无法识别时不影响普通托盘启动。

### 安装器与随播放器启动守护进程

“随爆米花自动启动”的 watcher 以 `DanmuCompanion.exe --watch-player` 运行并保持程序文件映射；仅从托盘退出主程序时，Inno 无法直接删除正在运行的 `DanmuCompanion.exe`。安装器在替换文件前通过命名互斥体 `Local\BaomihuaDanmuCompanion.PlayerLaunch` 检测该进程，使用 `taskkill /F /IM DanmuCompanion.exe` 停止它并等待互斥体释放；安装成功后在 `ssPostInstall` 按用户现有的启动快捷方式恢复，安装失败或取消时在 `DeinitializeSetup` 恢复。守护进程无法停止时安装中止并提示用户手动结束带 `--watch-player` 的进程，而不是留下新旧混合文件。该处理只影响安装阶段，不改变主程序的单实例互斥体或 watch 参数。

### 播放器倍速诊断组件与许可输入

Probe 单独引用 `Microsoft.Diagnostics.Runtime` 3.1.512801；以 `desktop/NativeProbe/packages.lock.json` 为准，新增的托管输出共 11 个 DLL：

```text
Microsoft.Diagnostics.Runtime.dll                         3.1.512801
Microsoft.Diagnostics.NETCore.Client.dll                  0.2.410101
Microsoft.Bcl.AsyncInterfaces.dll                         1.1.0
Microsoft.Extensions.Configuration.dll                    2.1.1
Microsoft.Extensions.Configuration.Abstractions.dll       2.1.1
Microsoft.Extensions.Configuration.Binder.dll             2.1.1
Microsoft.Extensions.DependencyInjection.Abstractions.dll  2.1.1
Microsoft.Extensions.Logging.dll                          2.1.1
Microsoft.Extensions.Logging.Abstractions.dll             2.1.1
Microsoft.Extensions.Options.dll                          2.1.1
Microsoft.Extensions.Primitives.dll                       2.1.1
```

使用同一固定依赖的 locked restore，不按“当前最新版”重新选择许可。包 nuspec 中未选中的 .NET Standard 依赖组不等于本目标实际新增的运行文件。

原生诊断输入来自 `Microsoft.NETCore.App.Runtime.win-x64` 8.0.28 的 `runtimes/win-x64/native/mscordaccore.dll`，发布到应用根目录为 `Baomihua.PlayerRate.Dac.dll`。原 DLL 长度为 1,348,488 字节，SHA256 为 `6f7a3520fb5a30d1c747e7d232b219c1c97a2270429da7aa1f572ac2c60b28be`；重命名后必须保持相同字节。`native-toolchain.json` 的 `playerRateDac` 固定 NuGet 归档来源与 SHA512，`runtimeFiles` 固定 DLL SHA256，Probe 的 `PackageDownload` 固定包版本。Probe 从自身目录加载固定 DAC，不从播放器目录加载或锁定播放器的诊断 DLL，也不创建 DAC 运行时缓存。应用目标仍是 .NET 10；只分发此诊断文件，不新增 .NET 8 运行环境要求。

倍速定位对受支持播放器的文件身份及对象结构进行核对，非挂起地读取当前进程状态；后续绑定通过只读进程句柄读取，不执行播放器代码、注入模块或修改设置。此说明不是对所有播放器版本、权限策略或 DPI 环境的兼容保证，局部采样耗时也不等于端到端响应或性能验收。

每次后台定位（包括首次冷初始化、绑定失效及换进程后的重绑）使用独立的 8 秒上限；这不是采样或交互响应等待时间，也不延长原有媒体调用与采样帧期限。定位期间继续正常采样，真正超时仍回收自有 Probe；模块范围复用诊断目标已有清单，不重复全量枚举系统模块。Probe 失败只报告异常类型及代码位置，不输出异常消息中的播放器数据，宿主最多保留末尾 4096 字符，原有 stderr 总量上限不变。

0.2.3 重发修复正常 SMTC 读数间隔被当作中断而造成的弹幕提前消失、重复出现。公共 SMTC 同步支持正常约 5 秒一次的时间线锚点，在有效锚点间校准、推算进度；媒体身份、新鲜度和播放连续性仍须核对。`PlaybackRate` 可空，不能把缺失值默认成 1；未提供倍速时，需两段一致的锚点间隔校准，该路径首次同步可能约 10 秒，未知倍速变化响应受后续锚点限制，不能承诺 500ms 或把轮询间隔当成响应时间。

生产 Probe 保留只读 `ReadPlayback`，复用固定的只读 graph 和诊断组件，并按播放器构建核对进程文件身份及运行时布局；通过核验的原生进度、时长、状态和倍速只作可选精度增强，不是公共 SMTC 同步的前提。不能把版本文字或旧安装曾可用当作新路径运行验收。生产路径不通过 UIA 读取播放控件、字幕菜单或媒体库详情树；有效信息不足时报告不可用，不猜进度或倍速。

此调整不改变字幕内容、个人配置、安装流程或依赖，不注入代码、不调用播放器设置接口。保留的 UIA 代码及未显式传入该只读采样器的旧诊断入口，不代表发行包生产路径；不能用这些入口的“只读”名称推断它们不会阻塞播放器。

字幕交互的既有验收环境未运行外部界面自动化／可访问性调试工具，不是对所有外部工具的兼容保证。Release 保留退出相关工具并重启播放器的处理建议，不认定唯一根因、不承诺屏蔽所有外部 UIA 请求。重发修复的实际效果须由新精确候选及匹配 QA 证据确认，不能沿用旧版 GO。

#### 固定源码与许可归属

| 组件 | NuGet 版本 | 源码仓库与固定提交 | 许可 |
|---|---|---|---|
| ClrMD | 3.1.512801 | [microsoft/clrmd · c9edb15](https://github.com/microsoft/clrmd/tree/c9edb15ebd4c58a1f2db3e17693124b70235faa1) | MIT |
| Diagnostics Client | 0.2.410101 | [dotnet/diagnostics · f993832](https://github.com/dotnet/diagnostics/tree/f99383213ea19741908f5aa3cf0ed400db2e5f0a) | MIT，加原始第三方声明 |
| AsyncInterfaces | 1.1.0 | [dotnet/corefx · 0f7f38c](https://github.com/dotnet/corefx/tree/0f7f38c4fd323b26da10cce95f857f77f0f09b48)，由包内 `version.txt` 标识 | MIT，加包内第三方声明 |
| Extensions.Configuration、Configuration.Abstractions、Configuration.Binder | 2.1.1 | [aspnet/Configuration · 2679cfd](https://github.com/aspnet/Configuration/tree/2679cfd94694a29230726708717ab9c4579a5d80) | Apache-2.0 |
| Extensions.DependencyInjection.Abstractions | 2.1.1 | [aspnet/DependencyInjection · 930037a](https://github.com/aspnet/DependencyInjection/tree/930037a4f8b74a9c1e30d881507a05bea0a7c2e0) | Apache-2.0 |
| Extensions.Logging、Logging.Abstractions | 2.1.1 | [aspnet/Logging · a0398f0](https://github.com/aspnet/Logging/tree/a0398f0baf9ecc8e5fb6afc3a9b89f0d49cf041e) | Apache-2.0 |
| Extensions.Options | 2.1.1 | [aspnet/Options · 686e26b](https://github.com/aspnet/Options/tree/686e26b3a2999c841d736b689b0a1a768fdecbf8) | Apache-2.0 |
| Extensions.Primitives | 2.1.1 | [aspnet/Common · dcc0f3b](https://github.com/aspnet/Common/tree/dcc0f3ba2aef1cd6b0c6403171af7c91e6094382) | Apache-2.0 |
| DAC | 8.0.28 | [dotnet/runtime · 46295af](https://github.com/dotnet/runtime/tree/46295af5828b062bbbf93a9cef50fd8cb9fbcb09) | MIT，加该包第三方声明 |

#### 随包许可文件

构建器须将下列独立输入复制进普通版和 includeAPI payload，并让对应源码保留来源与说明。路径为发布输出约定；源码工作树不要求预置生成后的 `licenses/` 目录。

| 发布目录 | 需要复制的原始文件 |
|---|---|
| `licenses/ClrMD/` | 固定 ClrMD 源码的 `LICENSE` |
| `licenses/DiagnosticsClient/` | 固定 Diagnostics 源码的 `LICENSE.TXT`、`THIRD-PARTY-NOTICES.TXT` |
| `licenses/AsyncInterfaces/` | AsyncInterfaces 1.1.0 包内的 `LICENSE.TXT`、`THIRD-PARTY-NOTICES.TXT` |
| `licenses/Extensions-2.1.1/` | nuspec 指向的 `aspnet/Home` 2.0.0 `LICENSE.txt` 告知、Apache-2.0 完整许可文本，以及五个固定 Extensions 源码仓库各自的 `LICENSE.txt`（可加仓库名前缀，避免覆盖） |
| `licenses/PlayerRateDac/` | .NET 8.0.28 runtime NuGet 包自己的 `LICENSE.TXT`、`THIRD-PARTY-NOTICES.TXT` |

每组另附 `SOURCE.txt`，记录 NuGet 标识与版本、源码提交及原文地址、校验值和上游版权；DAC 还记录原文件路径与重命名关系。当前固定 Extensions 源码根目录未包含独立 `NOTICE` 文件，不能编造该文件或据此删除其原有版权告知；以后依赖改变时重新核对。

保留原始许可文件，不以包元数据里的 Microsoft 作者字段覆盖原文的 .NET Foundation and Contributors 归属，也不将八个 Extensions 2.1.1 包归为 MIT。已有 `licenses/Dotnet/` 的 .NET 10 文件继续保留，但不能覆盖这里的独立声明。

发布白名单、文件清单、hash 和最终 ZIP／安装结果须同时核对这 11 个托管 DLL、固定 DAC 及相应许可文件。源码或许可输入更新后重新生成对应产物与清单，不将旧包哈希当作新包证明。

### 手选弹幕与识别连续性

手动选择弹幕后，在当前媒体版本和 API 服务端点内保留手选归属；窗口、片名暂时不可用不等同于换片，不因此重新应用自动分集。真正切换媒体版本或 API 服务端点才恢复自动匹配。该修复不改变季数匹配算法。

### 分集编号

分集编号不直接采用服务返回的 `episodeNumber`：该字段是来源列表的位置，先导片、采访等额外条目会把后面的集数整体推移。若分集标题写出的集数与位置不一致（说明列表被推移），匹配以标题集数为准，未写集数的条目视为非正片；若标题集数与位置完全一致，则保留服务返回的编号，避免误伤标题为创意名称的真实分集。标题完全不写集数的来源仍按服务顺序匹配；合并多季且标题带季标记的目录保留聚合顺序，由按季匹配处理。

### 多季匹配回归

`SeriesIdentity` 将已知季数归一为“片名 第N季”，沿用现有采样协议、媒体版本、旧请求隔离和来源绑定链路，不增加不兼容的消息字段。`CachedSeasonReader` 只解析当前用户爆米花既有的首页及最近观看相册缓存，核对片名、集数、分集名、文件名季号和时长。首页使用哈希文件名的 `/v2/homepage`；最近观看使用限定名称的 `/v3/albums` 缓存，且相册类型和 ID 必须同时为 `recent_play`。无关命名缓存不打开，其他端点不解码；继续拒绝过期、损坏、矛盾和超预算数据。首页停留在旧集时，可由最近观看相册中的当前集提供证据，不依赖打开详情页。

0.2.3 生产调用 `LibrarySeasonReader` 时禁用可访问性读取，季数证据来自已核对的标题、首页／最近观看缓存及同窗顺序连播的已确认连续性，不再遍历媒体库详情页 UIA 树。保留的详情页解析代码只用于旧的显式诊断／确定性测试，不作为生产回退。缓存与连续性不写入播放器文件或持久化观看记录；信息冲突或季数未知时拒绝猜测，应刷新播放器元数据或手动选片／选集。既有续播检查不代表所有缓存组合或未知播放器版本均已验收。

能力退化边界：标题没有季数、首页／最近观看缓存无有效证据，且首次打开尚无已确认的连播季数时，会安全返回季数未知，需要手动选片／选集。旧版仅靠媒体库详情页 UIA 才能识别的场景不再自动识季，因此不能视为季数识别完全无退化。不得为保持旧覆盖率而恢复生产 UIA 回退。title/cache/连续换集及 fresh-SMTC 的失效拒绝检查应针对实际无 UIA 路径；旧可访问性解析测试通过不证明该生产路径的覆盖完整。

自动匹配及手动点击「使用播放器片名」时，如果已有集号和分集名但缺少季号，伴侣可调用网易爆米花 AI Skill 提供的本地 `bmh-cli.exe`。每条命令执行前核对播放窗口、进程和标题，`doctor` 报告服务就绪后才查目录。CLI 查询总预算为 4 秒。只有同名作品和分集都能唯一对应，才优先尝试该季的独立弹幕来源。自动匹配每个播放标识尝试一次 CLI，给优先弹幕来源最多 15 秒，然后在原有总预算内回退。CLI 缺失、证据含糊、查询失败或没有可用弹幕时，回到原有匹配流程。检测到换集后重新核对，直接输入片名仍按关键词搜索。上游 CLI 的搜索和分集命令有自动启动行为，如果播放器恰好在检查后退出，仍可能被 CLI 拉起。

```text
.deps\dotnet\dotnet.exe run --project tests/NativeDistribution/NativeDistribution.csproj -c Release -- --season-match-tests
.deps\dotnet\dotnet.exe run --project tests/NativeDistribution/NativeDistribution.csproj -c Release -- --bmh-series-search-tests
.deps\dotnet\dotnet.exe run --project tests/NativeDistribution/NativeDistribution.csproj -c Release -- --season-identity-tests
.deps\dotnet\dotnet.exe run --project tests/NativeDistribution/NativeDistribution.csproj -c Release -- --seek-recovery-tests
```

完整原生套件包含这些检查。`--season-live-sampler N`、`--seek-live-sampler SECONDS` 和 `--season-live-api ABS_INCLUDEAPI_PAYLOAD N` 是显式诊断入口，既有实现仍可能创建默认 UIA 采样器；它们不等于 0.2.3 生产 Probe 的无可访问性路径，不应用于证明字幕菜单无阻塞。`--season-live-api` 另外启动自有临时服务并实际联网匹配，仅记录当前片名、来源和数量，不记录地址、令牌、路径或缓存。真实播放检查与模拟回归分开，不以演示数据代替真实结果。

跳转回归覆盖大幅前后跳转、SMTC 仍报告播放而精确进度停住、播放状态短暂缺失、缓冲恢复及原生弹幕位置连续性。时钟按采样区间内实际位置变化判断跳转，不把推算时钟与停顿媒体的差值当作重复跳转；缓冲恢复不反向移动已有场景。

显式诊断 `--seek-live-sampler SECONDS` 只读输出当前播放器与时钟状态；`--packaged-playback ABS_INCLUDEAPI_PAYLOAD SECONDS` 在隔离配置中实际加载指定成品的主程序 DLL、采样器和内置服务，并记录渲染状态。后者需要当前播放器保持可见且允许实际联网；会短暂显示真实弹幕，不操作视频。输出仅保存在忽略的 `artifacts`，含当前片名与弹幕文本，不应原样公开。

`--packaged-shutdown ABS_INCLUDEAPI_PAYLOAD SECONDS` 只验证观察器定时结束、原生握手与关闭收尾，不要求视频或弹幕出现，不能代替播放验收。观察器防止跨 Dispatcher 取样时的计时器重入，关闭前先停止取样；启动未完成或提前退出仍视为失败。

`--packaged-playback-passive ABS_INCLUDEAPI_PAYLOAD SECONDS RATE` 在同一观察器中额外检查整段无输入播放的连续性：不能重启 Probe、首个有效帧之后不能失联、已读取的原生速率必须匹配指定值且 seek revision 不能变化。录制开头不裁作热身；需另外记录输入活动确认没有用户操作。普通观察器的“加载过评论并正常退出”通过结果不能替代此连续性验收。

### 中英文资源

`NativeHost`、`NativeProbe` 共用 `SatelliteResourceLanguages=en;zh-Hans;zh-Hant`；发行合并再独立过滤并通过 payload 白名单核对。当前 .NET 程序输出只生成 `zh-Hans`、`zh-Hant` 目录，英语使用主程序集的 neutral 默认资源，区域文化回退由 .NET 处理。只裁剪程序随附的 .NET 卫星资源，不修改系统、共享 WebView2 或依赖许可证；不新增语言选择器。旧版本文件由 Inno 的合并安装日志在卸载时清理，不添加资源身份台账。

普通安装和原位升级直接由 Inno 复制程序文件，卸载使用文件名安装日志；不经额外原生写入器，也不逐文件保存磁盘身份。个人设置位于独立的数据目录，默认不随程序卸载删除。

```text
tests\NativeDistribution\bin\Release\net10.0-windows\win-x64\NativeDistribution.Tests.exe --resource-fallback-tests ABS_PAYLOAD
```

该只读测试从指定输出加载实际 WinForms 资源，核对中文简／繁体、英语及被裁剪文化的 neutral 回退；它不更改 OS 语言。最终 ZIP、安装后文件、两份 manifest 和 install-files 列表仍须分别检查。

## 开发工具与补充回归

### GitHub 新版本提醒与手动安装

更新源固定为本项目 GitHub Releases，不使用第三方版本服务器或内置 GitHub Token。ReleaseNoticeService、ReleaseNoticeTransport 和 ReleaseNoticeCatalog 只读取受限大小的版本列表，按语义版本和 stable／beta 通道选择新版。Release 地址由固定仓库与已验证 tag 构造，不使用远端正文或 html_url 导航；版本检查不依赖附件、独立 updater manifest 或安装身份登记。

自动检查仅在干净、版本一致的发行包和正常 app 配置中启动；候选／源码及隔离测试配置不自动联网。首次检查约 20–30 秒后，默认每天，可选择每天／每周／每月（24／168／720 小时，每月固定 30 天）。关闭后没有循环检查或后台维护计时器；手动检查仍可用。上次尝试、网络退避和 GitHub 限流期限持久化，重启不能绕过检查间隔或服务端期限。旧 1／6／12 小时偏好迁移为每天，旧 autoDownload 设置忽略，并在下一次保存时去除。

新契约为 github-release-notice-v1，只接受 get-update、check-update、cancel-update、set-update-preferences、open-update-page。快照不包含下载进度、安装权限或 Portable 准备状态；偏好只接收 autoCheck、channel、checkIntervalHours。旧下载、安装、重启更新、Portable 准备、更新 worker --pipe 和安装器 UPDATEJOURNAL 在线交接不再接受；启动也不执行旧程序／历史更新目录清理。

普通安装器由当前用户运行，直接使用 Inno 的文件复制、同 AppId 原位升级和合并卸载日志。用户负责安装目录内同名私人或替换文件；程序不维护磁盘身份、归属台账、修复 journal 或安装后启动交接组件。安装器只保留基本路径检查、共享 WebView2 前置提示和指向本安装的开机快捷方式清理，不递归擦除安装目录或系统运行时。

从 0.2.5.1 起，发布普通版和 includeAPI 的两个安装 EXE。0.2.6 重发时不再把对应源码 ZIP 塞进 includeAPI 安装包，安装包体积回到约 106 MB；源码通过 GitHub 标签归档链接提供，上游提交与依赖源码地址见 `backend/CORRESPONDING-SOURCE.md`。includeAPI payload 预算为 350 MiB。发布正文只列用户可感知的更新点，安装、升级、源码与 SHA-256 等细节写入 `CHANGELOG.md`。manifest 只保留在 payload 中供版本和发布校验使用，不再单独发布。最终验收重点是安装／升级／卸载、实际弹幕播放与进程退出、公开源文件和包的隐私检查，最终字节仍须交 debugger 独立质量控制和发布检查。

```text
.deps\dotnet\dotnet.exe build tests/NativeDistribution/NativeDistribution.csproj -c Release --no-restore
tests\NativeDistribution\bin\Release\net10.0-windows\win-x64\NativeDistribution.Tests.exe --release-notice-tests
node --test tests/release-notice-contract.test.mjs
node --test tests/lightweight-installer.test.mjs tests/lightweight-installer-contract.test.mjs
```

Node.js / npm 固定为 26.7.0 / 11.19.0，React / React DOM 为 19.3.1，TypeScript / Vite 为 6.0.3 / 8.3.5。原生版本由 `native-toolchain.json` 与 `desktop/NativeCommon.props` 固定。

`scripts/Setup-Desktop.ps1` 准备项目内 PowerShell 7.6.6、WebView2 和 Windows SDK，下载归档均校验固定哈希，不修改全局执行策略。PowerShell 仅供开发测试；用户程序、采样器、自启动和卸载均使用原生 EXE。完整原生 SDK 和 Inno 输入仍按本文开头的工具链清单准备。

`tests/Import-NativeTypes.ps1` 只加载当前 C# 类型，不启动应用，不读取保存的 API。现有渲染、协议、并发与资源预算测试继续使用这个入口。传入 `-ApplicationRoot` 可以加载指定成品的应用 DLL，验证实际包；默认从当前源码编译。

需要真实 WebView2 的源码测试通过 `tests/New-NativeTestApplication.ps1` 在 `.cache` 内准备当前 UI、ICO 和浏览器加载器；它不复制 EXE、API 地址或用户配置。最终包验收仍使用实际构建的完整程序，不能由这个局部 UI 测试目录代替。

`scripts/Test-Native.ps1 -Module all` 先运行 NativeDistribution，再执行共享 C# 逻辑、渲染和真实窗口回归。开机启动的隔离 EXE 快捷方式、旧启动项迁移和所有权检查由 NativeStartupTests 覆盖；包路径、完整性与进程退出由当前发布工具测试和最终包验证覆盖。测试会短暂打开自有窗口，不控制真实播放器。

Windows 安装器与发布工具回归共用本地 SDK、编译器和磁盘，完整 Node 测试按文件串行运行；不增加测试内部时限，不跳过用例。并行运行发生的超时记录仍保留，单独重跑不能替代完整测试通过。

```powershell
.\.deps\pwsh\pwsh.exe -NoProfile -STA -File scripts/Test-Native.ps1 -Module all
.\.deps\pwsh\pwsh.exe -NoProfile -STA -File scripts/Test-WebViewPrivacy.ps1
.\.deps\pwsh\pwsh.exe -NoProfile -STA -File tests/Test-SetupArchive.ps1
npm.cmd --prefix ui run test:latency
node --test --test-concurrency=1 tests/*.test.mjs
node --test backend/tests/*.test.mjs
```

真实 API 检查默认不运行、不附带账号。需要时在本机为测试进程配置 `DANMU_API_BASE`；不要把真实值写入源码、命令示例或提交历史。原生入口中的显式环境地址优先于普通版保存地址，不会覆盖其持久化值；includeAPI 使用包内服务。

API 使用当前 Windows 用户的 ProtectedData 加密，保存在 `%LOCALAPPDATA%\BaomihuaDanmuCompanion\api.dat`，显示设置位于其 `app` 子目录。原生测试的 `--profile` 和 `--data-root`、PowerShell 测试显式指定的 `.cache` 均用于隔离数据，不读写真实配置。客户端不使用 localStorage/sessionStorage 保存服务地址。

## 诊断工具

这些工具按需运行，不属于用户启动入口。只读 UIA／窗口诊断仍可能进入播放器可访问性提供器，不能因“不写设置”就认定它们不影响播放器响应；字幕问题验收须核对实际加载的生产采样路径。联网、真实播放器和演示检查分开，不以演示数据替代产品验收。

| 用途 | 入口与边界 |
|---|---|
| 当前视频与季数、跳转排查 | `--packaged-playback` 加载指定成品；`--season-live-sampler`、`--seek-live-sampler` 等旧显式诊断可能仍走 UIA，不能替代无可访问性生产路径验收；参数及隐私要求见前文 |
| 系统媒体会话 | `scripts/Inspect-MediaSessions.ps1`；只读观察 |
| 播放器与覆盖层 | `scripts/Test-PlaybackIntegration.ps1`、`scripts/Test-OverlayPresentationRuntime.ps1`；需要现有播放器，运行前核对实际观察器是否仍调用 UIA |
| 实际 API | `scripts/Test-LiveApi.ps1`、`scripts/Test-LiveAutomaticMatch.ps1`；显式环境地址，需联网 |
| 设置和播放响应 | `scripts/Test-SettingsLatency.ps1`、`tests/Run-PlaybackLatencyHost.ps1` 及各自观察器/分析器；保留源哈希和退出证据 |
| 渲染器排查 | `scripts/Measure-Overlay.ps1`、`scripts/Measure-OverlayTransparency.ps1`、`scripts/Measure-RendererReconfigure.ps1`；合成测量与真实播放分开 |
| 独立采样计时 | `scripts/Measure-ProbeTiming.ps1` + `scripts/Summarize-ProbeTiming.mjs`；不等于监督进程或屏幕呈现验收 |
| 契约核对 | `scripts/Test-SettingsContract.ps1`、`scripts/Test-SnapshotContract.ps1` |
| 原生皮肤与浏览器示意 | `tests/SkinVisualRuntime`、`tests/Test-AppearanceRuntime.ps1`；`scripts/Capture-Skins.mjs` 仅生成隔离浏览器设计演示 |

## 文档截图、隐私与许可

托盘功能图可在 UI 构建后运行 `node scripts/Capture-TrayScreenshots.mjs` 重建，使用隔离 fixture，不访问真实 API 或播放器。仓库旧托盘图仅作历史示例，不能据此核对当前默认值或布局。视频效果示意依次运行 `scripts/Capture-ReadmeOverlay.ps1`（PS7，STA）和 `node scripts/Capture-PlaybackScreenshot.mjs`，由自制动画视频和生产原生渲染器输出叠合生成。README 的播放器按钮图将 0.2.4 原生控件绘制结果叠在自制画面上，模拟播放器控制栏；它不是实际播放器、性能或多屏验收证据。

提交前运行 `node scripts/Test-PublicPrivacy.mjs` 检查 Git 索引；它不会上传数据。任何日志、缓存、私人配置、私人截图都不应进入 Git。项目原创部分使用 MIT；组包包含根 LICENSE，第三方许可保留原文。依赖审计使用 `npm.cmd --prefix ui audit --json`，零告警不等于完整安全认证。

旧 PowerShell 预览版启动器和打包器已退役，可在历史标签中查看。当前源码只使用本文开头的原生构建命令。


## 质量约定

不能通过跳过测试、删除断言、添加类型抑制或降低门槛来获得通过。播放器状态未知时必须明确显示未知，不用演示数据或手动时钟冒充自动同步。

保留的目标包括：500ms 播放响应、100ms 设置交付、连续10秒暂停零漂移；1080p / 5万条时间轴 / 实际100活动弹幕 / 60秒测试的回调间隔 p95≤20ms、p99≤33.4ms。回调间隔不是实际屏幕帧率，局部通过也不等于上述目标全部达标。

渲染资源上限保持：8192px 单边、16MiB 单位图、64MiB 活动及缓存总像素、512缓存项。真实视频、多屏、长期资源和完整使用流程仍需独立验收。

## 图标资源

当前图标采用提供的 `baomihua-danmu-icons` 素材：`assets/app.ico` 用于主程序、窗口、任务栏、启动快捷方式和安装器，`assets/tray.ico` 用于通知区域。应用 ICO 含 16、20、24、32、40、48、64、96、128、256px 共 10 帧，托盘 ICO 含 16、20、24、32、40、48、64、256px 共 8 帧。小尺寸帧有独立优化，必须保留原始 ICO 字节，不应从大图或 SVG 批量缩放重建。

`docs/assets/app-icon.png` 和 `docs/assets/tray-icon.png` 保留提供的 1024px 原稿。`assets/app.svg`、`assets/tray.svg` 是提供的位图包装 SVG，不代表可重新生成小尺寸 ICO 的矢量源。浏览器入口使用与应用相同的 `ui/public/favicon.ico`。运行包只拷贝两个原生 ICO 和浏览器 favicon.ico，SVG 包装原稿保留在源码。

```text
node scripts/Build-Icons.mjs
node scripts/Build-Icons.mjs --out artifacts/icon-preview
node --test tests/icon-assets.test.mjs
.deps\pwsh\pwsh.exe -NoProfile -File tests/Test-AppIcons.ps1
```

图标脚本只刷新浏览器副本和尺寸／灰阶预览，不改写 `assets/*.ico`。可用 `--out` 将输出放到隔离目录。原生构建后，可给 `Test-AppIcons.ps1` 传入 `-ApplicationExecutable`，逐像素核对 EXE 内嵌图标与提供的应用图标。此流程不创建 Release、不移动既有标签，也不替换发布附件。
