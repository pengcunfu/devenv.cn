# AGENTS.md

给在本仓库工作的 AI 编码助手（Claude Code / Cursor / Codex 等）的说明，人类贡献者同样适用。
写代码前先读这一页；与 `Makefile`、`scripts/verify-version.ps1` 冲突时，以脚本的实际校验逻辑为准。

## 项目是什么

**DevEnv**（产品显示名「燧岚开发盒子」）是 Windows 桌面工具：.NET 10 + 原生 WPF 界面，把开发环境管理和几个自研小工具收进同一个壳。只有熔岩翻译窗内嵌 WebView2（DOM 填充需要真实浏览器）。解决方案文件是 `DevEnv.sln`。

| 路径 | 角色 |
|------|------|
| `DevEnv/` | 主程序（`WinExe`，WPF）：全部界面、托盘、全局热键、剪贴板轮询、可选组件入口与自研自更新；**程序集名 / 进程名为 `燧岚开发盒子`**（产出 `燧岚开发盒子.exe`） |
| `DevEnv.Core/` | 应用服务层（普通类库）：数据持久化，以及熔岩 / 网络 / 进程 / 剪贴板 / 翻译 / 右键菜单 / 更新等业务编排，按功能分 `LavaEnv/`、`NetworkWatch/`、`ProcessWatch/`、`Clipboard/`、`Translator/` 子目录；界面**进程内直调**，没有 HTTP |
| `DevEnv.Tests/` | 单元测试工程（xunit 2.9 + Microsoft.NET.Test.Sdk）：只引用 `DevEnv.Core`，覆盖纯逻辑、序列化与文件/路径处理；`make test` 执行，CI 发版前也会跑一遍 |
| `website/` | Vue 3 + Vite 官网与文档站（首页 + `guide/**/*.md` 文档 + `/downloads` 软件下载站，正文由 markdown-it 渲染；下载站数据在 `src/data/software.json`）→ Cloudflare Pages，主站项目 `devenv-docs`（https://devenv.cn/），旧文档镜像项目 `devbox-docs`（https://docs.devenv.cn/） |
| `docs/` | 子项目说明文档（纯 Markdown，**不是**文档站，别往里放构建配置） |
| `webui/` | Vue 3 + Vite + TypeScript 单页壳（P0 迁移中）：主窗口界面，构建产物嵌入 exe |
| `scripts/` | 发布与版本校验的 PowerShell 脚本 |

**功能模块是 `DevEnv.Core` / `DevEnv` 工程内的子目录，不再有独立工程**。新功能按 `DevEnv.Core/<模块>/{Models,Services}` + `DevEnv/{Views,ViewModels,Windows}` 放置，命名空间与目录一致（`DevEnv.Core.<模块>.*` / `DevEnv.Host.*`）。不要为功能模块恢复独立 `Program.cs`、独立 `sln` 或独立入口；宿主入口统一是 `DevEnv/Program.cs`（只负责分发 `--updater` 助手模式后启动 WPF `App`）。

### SigXor 模块（文件快速预览 / 语音输入 / 截图 OCR 取色）

原 SigXor 独立应用已并入本仓库，代码保留原结构但**命名空间与目录已改写**：

| 位置 | 内容 |
|------|------|
| `DevEnv.Core/SigXor/` | 纯逻辑：HexDocument、文件类型识别、编码检测、Office / RTF / ODF 解析、CSV 解析、Markdown 渲染、快捷键与屏幕几何。命名空间 `DevEnv.Core.SigXor.*` |
| `DevEnv/SigXor/` | WPF 界面与系统能力：预览浮窗、语音输入、截图 / OCR / 取色。命名空间 `DevEnv.Host.SigXor.*` |
| `DevEnv/SigXor/SigXorHost.cs` | **模块装配入口**。原 SigXor 的 `App` 已改造为此类：不再继承 `Application`、不再自带托盘 / 单实例 / 独立入口（这些统一由 `DevEnv.Host.App` 提供），只保留模块自己的接线与生命周期 |
| `DevEnv/SigXor/SigXorStyles.xaml` | 原 `App.xaml` 里的 `EngineToggle` 样式，已改为 `ResourceDictionary` 并入主 `App.xaml` |
| `DevEnv.Tests/` 根目录 | SigXor 的 12 个测试文件（`namespace DevEnv.Tests.SigXor`），与 DevEnv 原有测试同工程 |

约定：

- **不要再引入第二套基础设施**。托盘、单实例、自启动、更新、异常日志一律用 DevEnv 现有的（`TrayIconHost`、`SingleInstance`、`AutostartHelper`、`CoreServices.Update` + `DevEnv.Core/Updates`）。SigXor 自带的 `TrayIconService` / `SingleInstanceService` / `Updater` / `App` / `Program` 是未接线的遗留代码，**已删除**，不要接回去；模块的更新窗口只能包装 `CoreServices.Update`。
- 模块要暴露能力给宿主，走 `DevEnv.Core.HostCallbacks`（`OnOpenFilePreview` / `OnOpenScreenshot` / `OnOpenSigXorSettings` / `OnOpenSigXorUpdate`），不要在 Core 里直接碰 UI。
- SigXor 的数据目录仍是 `文档\FNSoftware\SigXor`（与 DevEnv 的 `文档\FNSoftware\DevEnv` 并存），旧版 SigXor 配置与模型在首次启动时自动迁移。
- 全局键盘钩子：SigXor 用自己的 `GlobalHotkeyService`（`WH_KEYBOARD_LL`，处理预览键 / 关闭键 / 语音键 / 反引号），与 DevEnv 的 `RegisterHotKey` 体系**并存但不冲突**（前者管预览与语音，后者管显示窗口、熔岩剪贴板与熔岩翻译）。多个 SigXor 功能共用一个钩子时靠 `GlobalHotkeyRouter` 的**优先级**排序：截图 300 > 语音 200 > 预览 100。快捷键录制期间 `HotkeyCaptureState.IsCapturing` 为 true，路由直接放行按键，避免录制时触发截图 / 语音 / 预览。
- **开机自启只有一个开关**：DevEnv「设置 → 常规」里的 `SelfStarting`（data.json）是唯一事实来源，落盘到注册表 `HKCU\...\Run`。SigXor 的设置页里**不再有**同名勾选框（已并入宿主设置对话框），需要改自启就去宿主的「常规」页签。
- **设置统一在宿主设置对话框里**：SigXor 原独立设置窗口（`DevEnv/SigXor/SettingsWindow.*`）**已删除**，内容拆成四个视图（`DevEnv/SigXor/Views/SigXorGeneralView.xaml` / `SigXorVoiceView.xaml` / `SigXorServiceView.xaml` 与宿主 `DevEnv/Views/HotkeysSettingsView.xaml`），并入燧岚开发盒子设置对话框的**平铺四页签**（**不要二级页签**）：「常规」= 主程序设置 + 文件预览的常规选项，「快捷键」= 所有程序绑定的快捷键，「语音与截屏」，「服务与模型」。中间三页签的内容由 `SettingsDialogHost.Sections`（`ISettingsSections`）在运行时注入（`SigXorHost.CreateSettingsSections`）。**「关于与帮助」已独立为模态框**：`DevEnv/Windows/AboutHelpWindow.xaml`（`AboutHelpDialogHost`）承载 `DevEnv/Views/AboutHelpView.xaml`，从主窗口菜单「帮助(_H) → 关于与帮助…」打开，不要再放回设置页签；不要再造第二个模态设置框。主窗口顶部菜单栏保留「系统工具」「内置工具」「实用工具」「设置」「帮助」：设置从主窗口菜单「设置(_O)」（`ShortcutsWindow.OnSettingsMenuClick` → `SettingsDialogHost.Open()`）进入，内置工具与实用工具从启动器顶部菜单进入；托盘右键菜单不再提供设置入口。**设置窗口与主窗口保持相同的大小和位置**：`SettingsDialogHost.Open` 在主窗口可见时复制它的 `Left/Top/Width/Height`（最大化 / 最小化时用 `RestoreBounds`），主窗口隐藏时使用启动器的默认几何；不要恢复成固定 820 × 720 或 `CenterOwner`。
- **快捷键统一在「设置 → 快捷键」**：显示主窗口 / 熔岩剪贴板 / 熔岩翻译由 `GlobalHotkeys` 通过 `RegisterHotKey` 注册（`data.json` 的 `Config.ShowWindowHotkey` / `Config.ClipboardHotkey` / `Config.TranslatorHotkey`，默认 `Ctrl+Alt+D` / `Ctrl+Space` / `Alt+Space`）；语音键、截屏组合、文件预览打开 / 关闭键也都在该页修改。全局组合键用 `HotkeyRecorderBox` 录制，录制期间 `HotkeyCaptureState` 会挂起 `GlobalHotkeys`；常规页保存走 `SettingsService.SaveGeneral`，快捷键页走 `SaveHotkeys`，两者不得互相覆盖。
- **自检探针**：SigXor 有 33 个 XAML（7 个窗口 + 15 个预览视图 + 7 个 WebView2 宿主，另有 3 个设置视图与 `SigXorStyles`），而 WPF 的 XAML 异常是静默的（AGENTS.md 第 12 条），靠肉眼点菜单不可靠。改动模块后跑：

 ```bash
 DevEnv\bin\Release\net10.0-windows\燧岚开发盒子.exe --sigxor-check %TEMP%\sigxor.txt
 ```

 三组探针：窗口 / 视图能否加载、预览内容能否渲染、深浅主题切换是否生效。单个探针也有独立开关：`--sigxor-smoke` / `--sigxor-preview-smoke` / `--sigxor-theme-smoke`。合并设置对话框后另有 `--settings-check`：验证设置窗口平铺的「常规」「快捷键」「语音与截屏」「服务与模型」四个页签都能加载并切换，同时验证独立的「关于与帮助」模态窗口能显示且包含检查更新按钮。
- **预览内容类型共 13 种**（`ContentKind`）：Text / Code / Image / Svg / Archive / Csv / Font / Document / Markdown / WebPage / Audio / Video / Pdf / Binary。新增类型要同时改 `DevEnv.Core/SigXor/FileTypeDetector.cs` 与 `DevEnv/SigXor/ViewModels/PreviewViewModel.cs` 的分发，并补一条预览探针用例。
- **文件夹预览使用文件管理器**：文件夹不进入 `ContentKind` 分发，`PreviewViewModel.LoadFolderAsync` 直接创建 `FolderContentViewModel`，由 `FolderView` 渲染目录导航（后退 / 前进 / 上级 / 刷新 / 路径输入 / 在资源管理器中打开）、文件列表与状态栏；双击或回车文件夹进入下级目录，双击或回车文件通过 `ShellPreviewViewModel.AppendFiles` 追加预览历史后打开，窗口左右箭头可以返回文件夹。`ShellPreviewWindow` 在焦点位于 `ListView` 时不拦截方向键，交给列表自己导航。`ShellPreviewWindow.xaml` 必须为 `FolderContentViewModel` 保留 `DataTemplate`（缺了会退化成 VM 的类名文本，`--sigxor-smoke` 有断言）。
- **空格预览带浏览历史**：`DevEnv.Core/SigXor/PreviewHistory.cs` 在窗口打开期间去重保留预览过的文件，`ShellPreviewViewModel` 用它的 `MovePrevious` / `MoveNext` 提供 `Previous` / `Next`，标题栏左右箭头、`←` / `→` 与原来的 `↑` / `↓` 共用；标题栏「小窗」按钮会保存当前几何后置顶并缩到屏幕右上角，点「还原」恢复大小与位置，小窗期间收起键盘提示与置顶按钮；窗口已打开时在资源管理器或桌面换选文件再按空格会追加预览并保留原队列，选中项没变才按「再按一次空格关闭」处理（`ShellPreviewService._lastSelectionKey`）。预览 / 关闭快捷键都是单键，`OnKeyPressed` 在 `Alt` / `Ctrl` / `Win` 按下时必须直接放行，否则低级键盘钩子会吞掉 `RegisterHotKey` 注册的 `Alt` + 空格（熔岩翻译）等组合键。资源管理器选中项走 `ExplorerSelectionService`（Shell.Application）：Win11 多标签下同一 HWND 对应多个标签页对象，必须按 z 序找当前标签页的 `ShellTabWindowClass` 宿主，再用 `IShellBrowser.GetWindow` 匹配对应标签页，不能取第一个匹配项；桌面选中项走 `DesktopSelectionService`（`SHELLDLL_DefView` 下的 `SysListView32`，跨进程读写 `LVITEM`，再按桌面目录回查省略的扩展名）；`InputFocusClassifier.IsDesktopClass` 判断 `Progman` / `WorkerW` / `SHELLDLL_DefView`。
- **webassets 是嵌入 exe 的资源**（`EmbeddedResource` + `LogicalName="webassets/..."`），运行时由 `DevEnv/SigXor/WebAssets.cs` 按内容指纹解压到 `%LOCALAPPDATA%\SigXor\WebAssets\{指纹}`。**不要**改成复制到输出目录——WebView2 的虚拟主机映射只接受真实目录。
- **语法高亮配色跟随主题**（`SyntaxHighlightingService`）：深色主题用 VS Code Dark，浅色主题用 VS Code Light，`ThemeManager.ThemeChanged` 触发后重新注册定义，已打开的 `TextView` 重新取一次定义并刷新。`TextView` 的编辑器底色 / 前景 / 行号颜色必须走 `DynamicResource`（`SurfaceBrush` / `TextPrimaryBrush` / `TextMutedBrush`），**不要写死深色**，否则浅色主题下会是一块黑底。文本预览支持 `Ctrl` + 鼠标滚轮缩放字号（`PreviewTextZoom`，8 到 72），缩放值在会话内沿用，新建文本 / Markdown / 网页源码视图时用 `PreviewTextZoom.Resolve(设置字号)` 取实际字号；在设置里保存新的默认字号后调用 `PreviewTextZoom.Reset()`。**Markdown 与本地网页预览默认进入源码视图**（`MarkdownContentViewModel.UseRendered` / `WebContentViewModel.UseRendered` 默认 false，渲染在工具条按需切换，Markdown 的 Markdig 也只在切到渲染时执行），不要把它改回默认渲染。其余界面颜色同样一律走 `DynamicResource`，截图 / 取色 / 选区 / 语音浮窗的功能性黑白配色除外（见上一条）。
- **截图 / 取色 / 选区 / 语音浮窗里的黑白配色是功能性颜色**，必须保持不透明与高对比，不随主题变化（`scripts/theme-sigxor-xaml.ps1` 已把它们列为例外）。
- **合并脚本**：`scripts/merge-sigxor.ps1`（搬运）+ `scripts/rewrite-sigxor-namespace.ps1`（改写命名空间）+ `scripts/verify-sigxor-merge.ps1`（逐字校验）。合并 SigXor 新版本后跑一次 verify，确认「除预期的宿主适配外与源仓库逐字一致」。

### 可选组件与自更新

- **基础包只带 Magick.NET 等核心依赖**。以下三类重依赖不在 `燧岚开发盒子.exe` 里，改为从 GitHub Release 的组件 zip 按需安装：
  - `office`：`DocumentFormat.OpenXml`（Office 结构化预览，下载约 2 MB，安装后约 8.5 MB）
  - `ocr`：`RapidOcrNet` + `SkiaSharp` + `Clipper2` + `System.Numerics.Tensors` + `onnxruntime`（下载约 12 MB，安装后约 30 MB）
  - `voice`：`org.k2fsa.sherpa.onnx` + `onnxruntime`（下载约 8 MB，安装后约 21 MB）
- 源码仍保留这些 `PackageReference`（直接引用类型，去掉会破坏编译）；`DevEnv/DevEnv.csproj` 的 `RemoveOptionalComponentsFromPublish` target 在生成 deps.json 与单文件 bundle 之前把运行时文件剔除。组件打包用 `-p:DevEnvIncludeOptionalComponents=true` 的完整发布；不要用 `ExcludeAssets` 改编译引用。
- 组件清单 `components.json` 与组件 zip 放在 GitHub Release；App 通过 `https://github.com/pengcunfu/devenv.cn/releases/latest/download/components.json` 读取，支持 `urls` 数组回退镜像，`DEVENV_COMPONENTS_MANIFEST` 可覆盖地址。安装目录是 `%LOCALAPPDATA%\DevEnv\Components\<id>\<version>`，状态在 `state.json`；下载校验 SHA256，解压做 zip-slip 校验。
- 运行时由 `DevEnv.Core/Components/ComponentLoader` 的默认 `AssemblyLoadContext.Resolving` 从组件目录加载托管 DLL；**不要**调用 `SetDefaultDllDirectories` 改进程级 DLL 搜索路径。OCR / 语音各自目录内带完整 `onnxruntime` 闭包（同一版本），原生 DLL 与托管 DLL 放在同一个组件目录。
- 缺组件时：Office 结构化预览自动降级到 WebView2 网页引擎并在提示面板给安装入口；截图 OCR / 语音输入给出“请到 设置 → 服务与模型 下载”的提示，不构造引擎；语音自动启动在组件缺失时直接跳过。
- **不再使用 Velopack**。发布物是便携 `DevEnv-<ver>-win-x64.zip` 与 NSIS 安装程序 `DevEnv-<ver>-win-x64-setup.exe`。**zip 内只有 `燧岚开发盒子.exe` + `NOTICE`**，解压即用：图标、熔岩配置模板、`Resources/tools/7zr.exe` 与 `LICENSE` 都作为 `bundled/...` 嵌入资源编译进 exe，由 `DevEnv.Core/BundledResources` 在首次使用时解压到 `%LOCALAPPDATA%\DevEnv\BundledResources\{内容指纹}`（同指纹目录直接复用，旧指纹目录隔 1 小时清理），托盘 / 窗口图标、系统工具 PNG、软件目录与进程定义、config / mirrors 模板、7z 解压都从这里取路径；不要改回往发布目录写 `Resources/`。自研更新器在 `DevEnv.Core/Updates/`，流程是 `latest.json` → 下载 zip + SHA256 → 解压暂存 → 启动 `燧岚开发盒子.exe --updater apply --payload <staging> --pid <pid> --to <ver>` → 旧进程退出后备份 exe（旧包若有 `Resources/` 也一并备份），覆盖载荷、启动新版；新版启动成功写 `.update_ok`，30~45 秒看门狗未见标记或进程提前退出则恢复 `.bak` 并重启旧版，升级成功后删除旧 `Resources/` 残留。日志在 `%LOCALAPPDATA%\DevEnv\updater.log`。
- **Windows 安装程序（NSIS）**：`scripts/installer.nsi` 生成 `DevEnv-<ver>-win-x64-setup.exe`，与便携 zip 一起发布。固定安装到 `%LOCALAPPDATA%\Programs\DevEnv`（`RequestExecutionLevel user`，无需管理员，内置自更新可直接替换文件），创建开始菜单快捷方式与可选桌面快捷方式，写入 HKCU 卸载信息；安装 / 卸载前用 taskkill 关闭运行实例，安装入口检测 x64 与 .NET 10 Desktop Runtime（缺失时可打开下载页）；卸载默认保留 `文档\FNSoftware\DevEnv` 与 `文档\FNSoftware\SigXor`，用户选择时才删除。`scripts/package-release.ps1` 默认构建安装程序（自动查找 `NSIS_DIR`、`D:\App\Package\NSIS3.11`、Program Files 下的 makensis，也可传 `-NsisDir`，`-SkipInstaller` 跳过）；CI 缺 NSIS 时用 Chocolatey 安装。`.nsi` 含中文，必须以 UTF-8 BOM 保存。
- `UpdateService.CanUpdate` 只在便携目录可写、不是 `燧岚开发盒子.dll` 开发构建、也不是旧 Velopack `current\` 布局时为 true；否则关于页提示手动下载。旧 Velopack 用户需要一次性下载便携 zip 迁移。

### 启动器（Launchpad）

- 入口：托盘单击、「显示主窗口」、二次启动或 `Ctrl+Alt+D` → `ShortcutWindowHost.Open()` → `DevEnv/Windows/ShortcutsWindow.xaml(.cs)`（**产品主窗口**）。使用 Windows 默认窗口边框与标题栏（`DevEnv.Core/Services/LauncherGeometry.cs`：默认 960 × 680 DIP，在工作区内水平、垂直居中，可用系统标题栏最大化 / 最小化，最小化后可从任务栏还原；内容配色与 Windows 11 开始菜单一致，系统「应用模式」为浅色时用 `Themes/Launcher.Light.xaml`，深色时用 `Themes/Launcher.Dark.xaml`），顶部是**菜单栏**（「系统工具」「内置工具」「实用工具」「设置」「帮助」），菜单栏下方是**工作区工具栏**（「开发环境 / 熔岩环境」切换，开发环境专属的添加服务 / 刷新 / 日志目录 / 表格视图 / 卡片视图，以及熔岩环境专属的「工具」下拉菜单），内容区在开发环境服务列表（表格 / 卡片）与熔岩环境页之间切换；启动器不再提供搜索框。「帮助 → 关于与帮助…」打开独立的模态框（不再放在设置页签里）。**全部系统工具收进菜单栏**：顶栏「系统工具(_S)」按分类生成子菜单（`SystemToolMenus`，数据来自 `ShortcutService.GetSystemTools / RunSystemTool`），分类下是带图标的工具项，点击即运行，主界面保持打开。**主界面是普通非置顶窗口**：启动程序后直接显示；从主界面打开的工具窗 / 翻译 / 剪贴板都挂它做 Owner。**主界面失去焦点或被其它窗口挡在后面时保持可见，不会自动隐藏**，只有按 `Esc`、按 Win 键打开开始菜单或右键「关闭启动器」才会收起。**本地应用 / 文件夹 / 网站 / 开始菜单的快捷方式界面已移除**：不要再新增 `ShortcutCategoryView` 或 `shortcut-*` 工具窗；`ShortcutService` 与 `LauncherLayout` 数据保留用于兼容旧 data.json 与开始菜单同步，但启动器不再展示或编辑这些快捷方式。**内置工具也全部收进顶部菜单**：顶栏「内置工具(_T)」按分类生成两组子菜单（`BuiltinToolMenus`，数据来自 `ShortcutLauncherViewModel.BuiltinToolDefinitions`），监控 = 网络监控 / 进程监控 / 服务监控 / 端口管理 / 网络测速，窗口入口 = 熔岩翻译 / 熔岩剪贴板；开发环境与熔岩环境已并入内容区，不再出现在该菜单。**实用工具同样在顶部菜单**：顶栏「实用工具(_U)」按用途生成四组子菜单（`UtilityToolMenus`，数据来自 `UtilityToolDefinitions`），文本与编码 = JSON / 编码工具箱 / 正则测试 / 文本对比 / WxNote，文件与图像 = 图像转换 / 哈希 / 文件解锁 / 批量重命名 / 颜色工具，媒体与文档 = WxImage / WxMusic / WxVideo，系统维护 = Hosts / C 盘清理 / 启动项 / 右键菜单 / 断网修复 / ARP 防护 / WiFi 密码查看器 / 系统信息。叶子项用与内容区网格一致的彩色圆角底 + 白色字形，点击即打开对应工具窗或启动内嵌 exe，主界面保持打开。**开发环境与熔岩环境共用内容区**：`DevEnv/Views/DevEnvView.xaml` / `LavaView.xaml` 分别作为 `ShortcutsWindow` 的 `DevEnvHost` / `LavaHost` 嵌入，`DataContext` 绑定 `ShortcutLauncherViewModel.DevEnv` / `.Lava`；工作区由工具栏的「开发环境 / 熔岩环境」切换，只有当前工作区轮询服务状态，窗口收起时两者都停止。两者都不再注册为独立工具窗（`ToolWindowHost` 已移除 `devenv` / `lava`），熔岩页原来的目录 / 工具 / 帮助收进工具栏的「工具」下拉菜单（仅熔岩工作区显示）。`GetPageEntries(BuiltinToolsPage)` 返回空，新增工具一律加进 `BuiltinToolDefinitions` 或 `UtilityToolDefinitions`，不要恢复内容区工具网格。翻译 / 剪贴板走各自专用窗口，其余一律 `ToolWindowHost.Open`，**主窗口顶部不再有「工具」菜单**。代码里的 `ShortcutsWindow` / `ShortcutWindowHost` 是历史类名，界面与文档一律称「启动器」。
- **内嵌独立小工具**：WxMedia（WxImage / WxMusic / WxVideo / WxNote）与 WiFi 密码查看器是独立 C++ exe，预编译后放在 `DevEnv/Resources/apps/`（故意入库的发布资源），`DevEnv.csproj` 以 `LogicalName="bundled/apps/..."` 嵌入主 exe；运行时由 `DevEnv.Core/BundledResources` 解压到本地缓存，`DevEnv.Core/BundledTools.Catalog` 维护工具键与文件名，`ShortcutLauncherViewModel.RunInternalTool` 用 `Process.Start` 从缓存启动，发布目录仍只有一个 exe。**C++ 工具必须静态链接 GCC 运行时**（MinGW 下加 `-static -static-libgcc -static-libstdc++`），否则脱离 MinGW PATH 从缓存启动会报缺少 `libstdc++-6.dll` / `libgcc_s_seh-1.dll`。更新这些 exe 跑 `scripts/build-bundled-tools.ps1`（需要 cmake + MinGW，脚本会用临时盘符规避非 ASCII 路径），然后重新 `make build`。新增 / 删除工具要同时改 `BundledTools.Catalog` 与 `UtilityToolDefinitions`，菜单分类顺序在 `UtilityCategoryOrder`。
- **使用 Windows 默认窗口，不再自绘透明外壳**：窗口保持 `WindowStyle="SingleBorderWindow"`（不写 `WindowStyle` / `AllowsTransparency`）与系统标题栏、边框，背景由 `Window.Background` 绑定到 `LauncherBackgroundBrush` 提供，不再抓取桌面做磨砂、不做圆角裁剪与玻璃高光。窗口不播放整窗入场 / 退场动画，也没有自定义视觉特效：打开直接 `Show()`，收起直接 `Hide()`；分类窗口里的文件夹浮层动画保留。菜单栏使用 `Themes/Controls.xaml` 的隐式 `Menu` 与 `TopLevelMenuItemStyle`（顶层项 `BasedOn` 隐式 `MenuItem`），外观对齐 Windows 11 原生菜单（Flyout）：菜单栏透明无底色、顶层项 32 DIP / 子菜单项 30 DIP 高、弹层圆角 8 + 1 像素描边 + 4 DIP 内边距、条目悬停是内缩的圆角高亮，条目带图标位 / 快捷键（`InputGestureText`）/ 勾选标记 / Segoe MDL2 子菜单箭头。弹层展开方向在模板里按 `Role` 切换（`TopLevelHeader` / `TopLevelItem` 向下，二级与右键菜单向右），所以工具窗里直接写 `<Menu>` + `<MenuItem>` 也能得到原生方向。**不要**为启动器单独定义菜单样式，也不要恢复早期那种窄行高 + 细线箭头 + 无图标列的紧凑自绘样式。配色跟随 **Windows 的系统应用模式**（`HKCU\...\Themes\Personalize\AppsUseLightTheme`），不是 DevEnv 自己的 `DarkMode`；两套调色板 `Themes/Launcher.Light.xaml` / `Launcher.Dark.xaml` 的 key 完全一致，由 `ShortcutsWindow.ApplySystemColorScheme` 在打开前整块替换，新增颜色必须同时加进两套文件并用 `DynamicResource` 引用，不要写死色值。
- **多屏跟鼠标**：启动器、工具窗、翻译 / 剪贴板、空格预览等在**首次显示**时经 `CursorScreen` 居中到鼠标所在显示器工作区，不要用 `SystemParameters.WorkArea`（只描述主屏）或 `CenterScreen`。已可见的窗口不要强行挪位置；有可见 Owner 的模态框继续 `CenterOwner`。
- 交互：启动器内容区是开发环境 / 熔岩环境工作区，工具栏切换工作区、管理开发环境服务与视图并提供熔岩环境「工具」下拉菜单，顶部菜单栏运行其它工具；`Esc` 关闭、`F5` 同时刷新工具菜单与当前工作区，不再有搜索框、框选 / 拖动 / 添加按钮与页签切换。分类窗口沿用原来的图标管理交互：拖入 `.exe` / 文件夹添加、右键运行 / 定位 / 改名 / 刷新图标 / 移除；**点击空白处开始框选**，拖动空白绘制选框多选（`Ctrl` + 单击切换选中），拖动卡片调整顺序，把卡片拖到另一个卡片的图标中心合并成启动器文件夹；点击文件夹磁贴会在居中的浮层卡片里展开组内条目，浮层没有返回按钮，点击卡片外空白或按 `Esc` 收起；窗口内 `Esc` 依次退出文件夹 / 清选择 / 清搜索，不关闭窗口（关闭走标题栏）。磁贴悬停抬升；文件夹浮层以 90% → 100% 的 `BackEase` 回弹弹出并让暗底淡入。**启动器整窗不播入场 / 退场动画**：打开直接显示，收起直接隐藏。
- **快捷方式数据**：`data.json` 的 `LauncherLayout`、`NativeAtomList` / `FolderAtomList` / `WebAtomList` 仍保留，供旧数据兼容与开始菜单 / 快速访问同步使用，但启动器已没有对应界面，不要再恢复排序、分组、框选或添加按钮。`--shortcuts-check` 覆盖启动器菜单栏分类与工具完整性、内置工具分组、开发环境 / 熔岩环境内容区与工作区切换、无搜索框、设置入口与基本窗口交互；文件夹浏览改由空格预览的文件管理器承担。
- **开始菜单双向同步**：`StartMenuService` 负责读写 `开始菜单\程序`；启动器添加本地应用时自动在 `%APPDATA%\Microsoft\Windows\Start Menu\Programs\燧岚开发盒子\` 创建 `.lnk`，移除时只删这个受管目录里的文件，外部安装器已有的同目标快捷方式不重复创建也不删除。`NativeAtomList` 的 `StartMenuLink` 记录受管文件名、`StartMenuChecked` 记录是否已检查；旧数据在真实启动预热后由 `ShortcutService.EnsureStartMenuShortcuts` 后台补建一次（`--shortcuts-check` 探针提前返回，不会写开始菜单）。独立「开始菜单」窗口由 `StartMenuIndex` 递归读取用户与公共 `Programs`（用户覆盖公共），跳过受管目录与 `Startup`，按一级文件夹分组并以只读文件夹浮层展示；已经收进启动器的条目按解析目标 / `.lnk` 路径 / URL 隐藏，该窗口只允许启动、添加到启动器与定位文件，不参与 `LauncherLayout`、框选、拖动与分组。开始菜单读取与图标提取在后台线程完成，结果缓存 5 分钟。
- **「文件夹」页与资源管理器快速访问双向同步**：`QuickAccessService` 通过 Shell 命名空间 `shell:::{679f85cb-0220-4080-b29b-5540cc05aab6}` 读取固定文件夹，用 `pintohome` / `unpinfromhome` 动词固定与取消固定。启动器添加文件夹时自动固定、移除时取消固定（换路径时先取消旧目录）；启动预热与每次重载时由 `ShortcutService.SyncQuickAccess` 导入快速访问里新增的固定项、移除已在资源管理器里取消固定的条目，`FolderAtomList` 的 `QuickAccessPinned` 记录同步状态，手动添加且从未同步的条目不参与删除。Shell COM 必须在 STA 线程调用（后台加载时自动切专用 STA 线程），读不到列表时跳过本次对账、绝不据此删数据；固定 / 取消固定后要等列表确认再返回，避免紧随其后的同步把条目重新导入或删错。离线的移动盘 / 网络盘仍按已固定处理，不因暂时读不到目录而删除启动器条目。
- **预热要落在最终几何**：`ApplyScreenBounds` 的差异比较必须同时处理 `NaN`（新窗口 `Left/Top/Width/Height` 是 `NaN`，`Math.Abs(NaN) > x` 恒 false，漏判会让窗口带着 `NaN` 显示、由 WPF 临时挑位置）；标准窗口不能靠根元素透明隐身，预热用 `Window.Opacity=0` 显示一次再隐藏，完成后恢复 `Opacity=1`。
- **启动时预热，不要按需创建**：`App.OnStartup` 在 `DispatcherPriority.ApplicationIdle` 调 `ShortcutWindowHost.Prewarm()`，以最终几何、`Window.Opacity=0`、`ShowActivated=false` 显示一次再隐藏，让 WPF 完成 HWND / 模板 / 布局 / 首帧；`ShowPage` 里另有保险，未预热就直接 `Show` 时会先补预热。按需创建会让“可见”发生在布局之前，表现为先闪空白再闪内容。
- **显示/激活只做一次**：`ShortcutWindowHost.Open` 不再补 `Show()` / `Activate()`，统一由 `ShowPage` 负责；激活用 `GetForegroundWindow()` 判断，只在确实不在前台时调用一次 `WindowPlacement.ForceForeground`。**不要给启动器加 `Deactivated` 或窗口外点击钩子来自动隐藏**：主界面失焦后必须保持可见，用户切到别的程序再回来时窗口还在原处；Win 键钩子只用于打开开始菜单前收起启动器。**无 `pageId` 再打开时内容不变**（托盘 /「显示主窗口」保留上次工作区与菜单状态，并恢复当前工作区的轮询），显式的 `ShowPage("builtin")` 或 `DEVENV_START_PAGE=builtin` 才会重新定位工具菜单，`tools` / `builtin` / `utility` 只展开顶部的系统工具 / 内置工具 / 实用工具菜单，`lava` / `devenv` 切换内容区工作区；`apps` 等四个 id 已在 `ShortcutWindowHost.Open` 里转到独立窗口，不再进入启动器。
- 数据仍走 `ShortcutService`；原先的 `AppsView` / `FoldersView` / `WebsView` 与对应 ViewModel **已删除**，不要再恢复卡片页。
- `DEVENV_START_PAGE=tools|utility|builtin` 经 `ShortcutWindowHost` 路由：`tools` 打开启动器并展开「系统工具」菜单，`builtin` 展开「内置工具」菜单，`utility` 展开「实用工具」菜单；`DEVENV_START_PAGE=devenv|lava` 由 `App.OpenFeatureOrLauncher` 显示主窗口并切到对应工作区，`network|processes|services|ports|speed|net-repair` 由 `App.OpenFeatureOrLauncher` → `ToolWindowHost.Open`。启动器窗口单实例、非模态、非置顶。
- 图标：贴近 Windows 11 开始菜单「已固定」——卡片格 **90 × 112**、图标 **48px**（普通应用不套灰底板，文件夹磁贴才有圆角底板）、标题**最多两行换行**（固定 32 DIP 高，超出省略）；悬停 / 选中为抬升白底圆角（无描边、不缩放）。`IconHelper.ExtractExecutableIcon` 仍优先提取 256px，旧版 32px 缓存会在打开时自动升级。内置工具用品牌色圆角底 + 白色 Segoe MDL2 字形；文件夹卡片用资源管理器里的文件夹图标（`IconHelper.EnsureFolderIcon` 走 Shell 大图标列表取 256px，文件夹属性里的自定义图标同样生效，右键「刷新图标」可重新读取），其余缺图标回退灰色 `KindGlyph`。网站卡片优先用 Edge 的站点图标：`EdgeFavoritesService` 读取 `%LOCALAPPDATA%\Microsoft\Edge*\User Data\<profile>\Bookmarks` 与 `Favicons`（SQLite，只读），按精确网址、同源、同主机匹配收藏，未收藏时复用 Edge 已缓存的同站 favicon；结果缓存在 `icons\edge_<hash>.png`，5 分钟缓存，右键「刷新图标」强制重读；Edge 未安装或数据库被占用时静默保留原抓取图标。
- 自检：`DevEnv\bin\Release\net10.0-windows\燧岚开发盒子.exe --shortcuts-check %TEMP%\shortcuts.txt`，验证启动器窗口加载、系统工具 / 内置工具 / 实用工具菜单栏分类与工具完整性、设置入口、内容区承载开发环境 / 熔岩环境与工作区切换、工具栏熔岩「工具」菜单、`DEVENV_START_PAGE=tools|builtin|utility` 路由（三者都应展开对应菜单）与 `lava|devenv` 工作区路由、主窗口非置顶、失去焦点不自动隐藏，以及数据绑定错误（WPF 的 XAML / 绑定异常是静默的）。

### 功能工具窗（独立入口）

- 网络监控、进程监控、服务监控、端口管理、网络测速与 JSON / Hosts 等实用工具一律走 `ToolWindowHost`（`DevEnv/Windows/ToolWindow.xaml`）：每个 id 单实例、非模态、带底部状态栏。**开发环境与熔岩环境是例外**：两者嵌在主窗口内容区（`ShortcutsWindow.DevEnvHost` / `LavaHost`），不再注册为工具窗；**不要**再恢复带左侧导航的复合 `MainWindow`。
- 新增功能工具时：在 `ToolWindowHost.Tools` 注册视图工厂，并在 `ShortcutLauncherViewModel.BuiltinToolDefinitions`（环境 / 监控 / 窗口入口）或 `UtilityToolDefinitions`（实用工具，只进顶部菜单）加一条（含分类 / 字形 / 底色）；`HostCallbacks.OnActivateTab` 与 `DEVENV_START_PAGE` 对已注册 id 直接 `ToolWindowHost.Open`。
- 全局热键挂在 `App` 启动时创建的**隐藏 HWND**（`_hotkeyWindow`）上，不再依赖功能窗。托盘「显示主窗口」、单击托盘、`Ctrl+Alt+D`、二次启动只打开**启动器**；翻译窗 / 剪贴板窗的 owner 在启动器可见时挂到启动器，否则不挂。
- `OnShowDevelopmentWindow` / `OnShowMonitorWindow` 仅作兼容：分别显示主窗口（开发环境）与打开 `network` 工具窗。
- 自检：`DevEnv\bin\Release\net10.0-windows\燧岚开发盒子.exe --windows-check %TEMP%\windows.txt`，验证已注册的功能工具（含启动项管理、C 盘清理与右键菜单管理等）都能打开、重复打开复用同一实例。
- 右键菜单管理分「已有菜单」「自定义项」两页。已有菜单读取 HKCR 的 `*` / `Directory` / `Directory\Background` / `DesktopBackground` / `AllFilesystemObjects` 下 `shell` 与 `shellex\ContextMenuHandlers`；命令项通过 HKCU 影子键写 `LegacyDisable` 禁用，COM 扩展通过 `HKCU\Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked` 写 CLSID 禁用，均不需要管理员。删除前用 `reg export` 备份到 `文档\FNSoftware\DevEnv\ContextMenu\backups\`，HKLM 项走提权子进程。自定义项作用域是文件 / 文件夹 / 文件夹空白处 / 桌面，分别对应 `*` / `Directory` / `Directory\Background` / `DesktopBackground`；不要把桌面写成 `Directory\Background`。
- **断网修复**（`net-repair`）入口在「实用工具 → 系统维护」，诊断（网卡 / 网关 / 外网 / DNS / 代理 / Hosts / 劫持）只读，修复按需提权：普通权限下由 `燧岚开发盒子.exe --network-repair-apply <请求文件>` 子进程执行 `netsh` / `powershell` / `sc.exe` 并回写 JSON 结果，主程序不整体提权。Hosts 清理先备份到 `文档\FNSoftware\DevEnv\NetworkRepair\hosts\`，历史在 `history.json`；Winsock / TCP-IP 重置需要在结果里标记「重启后生效」。自检：`--network-repair-check %TEMP%\netrepair.txt`（只读检测 + 工具窗加载 + 自动诊断）。
- **ARP 防护**（`arp-guard`）入口在「实用工具 → 系统维护」，属于自研的 ARP 欺骗检测与静态绑定防护：`DevEnv.Core/ArpGuard/{Models,Native,Services}` 用 `GetIpNetTable` 读取 IPv4 ARP 表，用 `CreateIpNetEntry` / `SetIpNetEntry` / `DeleteIpNetEntry` 写静态条目（需要管理员），用 `SendARP` 做网关探测与 /24 扫描；`ArpTableAnalyzer` 是纯逻辑，比对网关基线（`settings.json` 的 `Gateways`）与静态绑定，识别网关 MAC 变化、绑定被改写、同一 MAC 多 IP、组播 / 空 MAC 等。监控由 `ArpGuardService` 的后台循环执行（随程序启动按 `AutoStart` 开启，只读不写）；写静态条目在普通权限下走 `燧岚开发盒子.exe --arp-guard-apply <请求文件>` 提权子进程，不做整程序提权。网关 MAC 首次监控时自动记为基线（网关 MAC 同时对应其他 IP 时不记），路由器更换后用窗口里的「重新学习网关基线」更新。数据目录 `文档\FNSoftware\DevEnv\ArpGuard\`（`settings.json` / `events.json`）；托盘气泡经 `HostCallbacks.OnArpThreatDetected`。只做轮询 ARP 表与静态绑定，不抓包、不装驱动，IPv4 专用。自检：`--arp-guard-check %TEMP%\arpguard.txt`。

### 启动器与开始菜单

- **与开始菜单互斥**：开始菜单是置顶窗口，启动器显示时会抢前台。老版本 Windows 由 `StartMenuExperienceHost` 承载，**新版 Windows 11（实测 build 26200）改由 `SearchHost` 承载**，窗口类仍是 `Windows.UI.Core.CoreWindow`、标题「搜索」；`ShellStartMenu` 两种宿主都要认，只认前者会在新系统上永远检测不到。打开启动器前 `ShortcutWindowHost.Open` 经 `ShellStartMenu.DismissIfOpen()` 给开始菜单发 Esc（开始菜单在前台时直接发，否则先 `SetForegroundWindow`），并延迟约 120ms 再显示；启动器可见期间 `WinKeyDismissHook` 监听真实 Win 键按下（只监听不拦截，开始菜单照常弹出），先把自己的窗口收起，避免开始菜单被压在启动器下面。Win 钩子只在可见期间安装，隐藏后卸载。
- 启动器**不设 Owner**：从托盘（主窗隐藏）唤起时只允许出现启动器本身，不把别的窗口一起拉出来。
- 启动行为：`App.OnStartup` 在 `ApplicationIdle` 预热启动器后**直接显示主界面**（`ShortcutWindowHost.Open()`），不再只驻留托盘；带 `DEVENV_START_PAGE` 调试路由时只打开目标页 / 工具窗，不额外弹主界面。托盘单击 / 「显示主窗口」 / `Ctrl+Alt+D` / 二次启动仍可唤出主界面，开发环境与熔岩环境直接在主窗口内容区管理，其它功能工具从启动器「内置工具」进入。从主界面打开的工具窗 / 分类窗口 / 翻译 / 剪贴板都挂它做 Owner；主界面失去焦点后保持可见，不会自动收起。给窗口挂 Owner 前必须确认宿主窗口 `IsVisible`——owner 隐藏时 owned 窗口不会显示（翻译窗、剪贴板窗已按此处理）。
- 托盘入口：**单击托盘图标 = 显示主窗口（启动器）**（`TrayIconHost.MouseClick` → `MainWindowRequested` → `ShortcutWindowHost.Open()`），与右键「显示主窗口」、`Ctrl+Alt+D`、二次启动一致。**设置**从主窗口菜单「设置(_O)」进入；**熔岩翻译 / 熔岩剪贴板 / 文件快速预览 / 区域截图**仍在托盘右键；**不要**再加「启动器…」「启动语音服务」「停止语音服务」「语音与截屏设置…」（语音与截屏只在设置页）。**快捷应用**（SigXor `LauncherWindow`）已移除；启动器类名 `ShortcutsWindow` / `ShortcutWindowHost` 保持不变。
- 与 SigXor 的 `GlobalHotkeyService` 是两个独立钩子，互不影响。

### 性能与诊断

- **启动追踪**：`DEVENV_STARTUP_TRACE=1` 会把各启动阶段耗时、工作集 / 私有内存写入 `%LOCALAPPDATA%\DevEnv\startup.log`（每次启动覆盖）。排查启动或内存问题先用它拿基线，不要靠肉眼猜。
- **全局热键宿主是消息窗口**：`EnsureHotkeyHost` 用 `HwndSource` + `HWND_MESSAGE`，不要改回隐藏的 WPF `Window`；后者会多一次窗口模板 / 合成器初始化，实测多约 130 ms。
- **剪贴板是事件驱动**：`ClipboardWatcher` 用 `AddClipboardFormatListener` / `WM_CLIPBOARDUPDATE`，事件路径保留 2 秒兜底轮询；大图 PNG 编码在线程池执行，编码完成后再回到 UI 线程触发 `Captured`。不要恢复 400 ms 常驻轮询或把编码放回 UI 线程。
- **启动器图标按显示尺寸解码**：`FilePathToImageConverter` 的 `ConverterParameter=96` 让 256px 缓存图标按 96px 解码，并按 48 MB / 512 项做 LRU。新增图标使用时不要传 `DecodePixelWidth` 之外的值，也不要去掉上限。
- **语音引擎空闲释放**：语音服务启动后连续 10 分钟无操作会释放模型（实测约 300 MB），下一次按语音键自动重新加载；按住不放时，加载完成后会继续进入录音。`DEVENV_VOICE_IDLE_SECONDS` 可把 10 分钟改成更短的时间用于自检，`DEVENV_DISABLE_VOICE_AUTOSTART=1` 可跳过启动预加载。
- **注入按键**：`DEVENV_ALLOW_INJECTED_HOTKEYS=1` 只用于自动化验证热键链路；默认忽略 `LLKHF_INJECTED`，避免程序自己注入文字时再次触发热键。
- **发布瘦身**：`DevEnv.csproj` 的 `RemoveOptionalComponentsFromPublish` 会剔除可选组件资产与 TraceEvent 的 arm64 / x86 原生副本。不要为了“完整性”把它们加回基础包；组件 zip 仍用 `-p:DevEnvIncludeOptionalComponents=true` 完整发布。

## 常用命令

```bash
make build                        # 构建全部（Release，= dotnet build DevEnv.sln -c Release）；产物在各项目的 bin/Release
make webui                        # 构建 Vue 单页壳（首次 npm install，之后 npm run build）
make run                          # 以 Debug 配置编译并运行主程序（产物在 bin/Debug，避免锁住 make build 的 Release 输出）
make test                         # 跑单元测试（DevEnv.Tests，xunit，Release）
make verify                       # 校验 VERSION / csproj / CHANGELOG 三处一致
make publish                      # 框架依赖单文件发布到 publish/win-x64/（约 50 MB）
make package                      # 便携 app zip + NSIS 安装程序 + 3 个组件 zip + latest.json → publish/release/
make web                          # 官网 / 文档站本地预览（vite dev server）
make deploy-web                   # 官网 / 文档站构建并部署到 Cloudflare Pages（仅本机执行，不走 CI）
```

调试主程序时可用环境变量直接启动到指定页：`DEVENV_START_PAGE=lava make run`（`devenv` / `lava` 显示主窗口对应工作区，`network` / `processes` / `services` / `ports` / `speed` / `net-repair` 打开对应工具窗，`tools` / `utility` / `builtin` 展开启动器顶部菜单）。

### Vue 单页壳（P0，迁移中）

- `webui/` 是 Vue 3 + Vite + TypeScript + Pinia + Element Plus 单页；`make build` 会先构建它，`DevEnv.csproj` 把 `webui/dist` 以 `LogicalName="webui/..."` 嵌入 exe，运行时由 `DevEnv/WebShell/WebUiAssets.cs` 按内容指纹解压到 `%LOCALAPPDATA%\DevEnv\WebShell\WebUI\{hash}`。
- 默认入口：从 2.0 起默认启动 Vue 单页壳；`--legacy-shell` 或 `DEVENV_SHELL=legacy` 回退旧 WPF 壳，`--webui` / `DEVENV_SHELL=web` 仍保留为显式强制。单页通过 `DevEnv/WebShell/WebShellBridge.cs` 的 WebMessage JSON-RPC 调用 `DevEnv.Core`，不恢复 HTTP API。
- 主窗口 `WebShellHost` 只创建一个 WebView2；翻译窗仍是第二个 WebView2 并共用 `WebView2EnvironmentFactory`。截图 / OCR / 取色 / 语音浮层保持原生。
- 设置四页签已迁到 Vue：`SettingsPage.vue` + `GeneralTab` / `HotkeysTab` / `VoiceTab` / `ServiceTab`；快捷键用宿主 `HotkeyCaptureService`（临时 `WH_KEYBOARD_LL`，录制期间 `HotkeyCaptureState` 挂起全局热键），服务/模型/组件操作走 `sigxor.*` bridge，下载与安装用后台任务 + 进度事件。
- 未迁移的工具由 SPA 的 `tool.open` 调回 `ToolWindowHost`，打开旧工具窗；迁移完成一个就删除对应 WPF 视图。
- P2–P3 已迁移全部 21 个工具（14 个表单/文件工具 + 进程/服务/网络/端口/测速/断网修复/ARP），页面在 `webui/src/tools/`，按路由懒加载；`catalog.get` 对已迁移项返回 `action="route"` + `route`，`MenuBar` 直接 `router.push`。新增迁移时只需在 `WebShellBridge.MigratedToolRoutes` / `MigratedSystemToolRoutes` 加一条并新建页面。
- P3 已迁移开发环境（`#/devenv`，`DevEnvWorkspace.vue`）与熔岩环境（`#/lava`，`LavaWorkspace.vue`）；P4 已迁移剪贴板（`#/clipboard`），web 模式下快捷键 / 托盘 / bridge 都直接打开 SPA 路由，旧 `ClipboardWindow` 只服务旧壳。
- P5 已迁移文件预览：空格预览 / 文件关联经 `ShellPreviewService` → `WebShellHost.ShowPreview` 复用主窗口进入 `#/preview`；Bridge 为 `preview.current/close/load/markdown/saveText/saveHex/toggleSmall/openLegacy`，文本（可编辑保存）、图片（缩放拖动）、SVG、PDF、音视频、字体、CSV、Markdown（源码 / Markdig 渲染）、网页、压缩包、二进制（可编辑）、文件夹（后退 / 前进 / 上级）与 Office（`@vue-office/docx` / `excel` / `pptx`，字节走 `files.local`）都在 SPA 内完成；「小窗」由宿主保存几何后置顶缩到鼠标屏右上角。旧 `office-preview.html/js` 仅供旧 WPF 回退。
- 自检：`燧岚开发盒子.exe --webui-check %TEMP%\webui.txt`，覆盖窗口 / Bridge / 菜单 / 设置四页签 / 主题 / RPC / `files.local` Range / 翻译窗第二个 WebView2 / JS 未捕获错误；`--webui-full-check` 会额外初始化 SigXor，读取真实设置与服务状态、验证设置保存往返，用 `SendInput` 注入 `Ctrl+Alt+F10` 验证快捷键录制，并检查全部 21 个工具页、开发/熔岩工作区、剪贴板与文件预览（文本预览 / 保存、图片/CSV/二进制/压缩包/PDF/SVG/音频/字体/Office/文件夹类型，以及 Office 组件实际渲染），还有监控快照、断网适配器/历史、ARP 状态（当前 104 项 PASS）。旧壳探针 `--shortcuts-check` 等保持不变。
- `files.local` 的 206 响应必须用限长流（`RangeReadStream`），WebView2 会读完整个传入的 Stream，不认 `Content-Length`。

**编译检查与测试统一用 `make build` / `make test`，不要用 `make run` 代替**：`make build` 固定写入 Release 输出，`make run` 固定以 Debug 运行。两个目标都会先执行 `scripts/stop-app.ps1`，把正在运行的 `燧岚开发盒子.exe`（含托盘实例）关掉再构建，所以不会出现输出文件被占用导致 `dotnet build` 失败；脚本以 `--updater` 开头的更新器助手进程会跳过。只有确实要启动界面时才用 `make run`。

**发布固定用 `--no-self-contained`**：`.NET 10` SDK 在 `PublishSingleFile=true` 时会推断 `SelfContained=true`，而 `--self-contained false` 的空格写法不会被转发为显式 `false`，会把整个 Desktop Runtime 打进 exe（约 255 MB）。脚本、CI 与本机发布统一写 `--no-self-contained`。

## 硬性约定

1. **提交信息用中文**，格式为「`类型: 标题`」加详细正文（正文逐条写清改了什么、为什么、影响范围）。类型沿用仓库历史：`功能:` `修复:` `重构:` `性能:` `文档:` `样式:` `测试:` `杂项:`。
2. **提交信息里绝不能出现 AI 署名或生成标记**——`Co-Authored-By:`、`Generated with ...`、`Signed-off-by:` 一律不加，无论用哪个工具执行。工具默认会加，必须手动去掉。
3. **`Makefile` 必须保持纯 ASCII**。GNU Make 在 Windows 上会转码 makefile 里的非 ASCII 文本，UTF-8 注释和字符串在 `make help` 里会变成乱码。自检：`LC_ALL=C grep -c '[^ -~\t]' Makefile` 结果必须是 `0`。中文说明写到脚本或文档里，不要写进 Makefile。
4. **版本号有三处单一事实来源，必须同改**：`VERSION`、`DevEnv/DevEnv.csproj`（`Version` / `AssemblyVersion` / `FileVersion` / `InformationalVersion`，后两者形如 `X.Y.Z.0`）、`CHANGELOG.md` 里的 `## [x.y.z] - 日期`。改完跑 `make verify`；CI 会重复校验同一件事，不一致就构建失败。
5. **构建产物保留在各项目目录**。使用 .NET SDK 默认的 `<项目目录>/bin/`、`<项目目录>/obj/`，不要通过 `Directory.Build.props` 或 csproj 重定向到仓库根目录；仓库不保留 `global.json`，使用本机安装且支持 .NET 10 的 SDK。根目录的 `Directory.Build.props` 只放跨项目共用的构建开关（当前只有本机 `NuGetAudit=false`，CI 仍开启审计），不要在里面重定向输出目录。
6. **品牌、显示名与程序标识**：产品显示名为 **燧岚开发盒子**（域名 devenv.cn）；界面文案 / `Product` / 托盘 / 关于页 / 安装器 / **程序集名 / 进程名 / 产物** 全部是 `燧岚开发盒子`（产出 `燧岚开发盒子.exe`，代码里用 `DevEnv.Core.HostIdentity` 取文件名，不要另写字面量）。上一版曾用 `Fireneb DevEnv`，该名称只作为升级迁移名称保留，**已安装 `Fireneb DevEnv.exe` 的用户无法跨文件名自动更新，需要一次性下载新包**。项目目录仍为 `DevEnv` / `DevEnv.Core`，命名空间为 `DevEnv.Host` / `DevEnv.Core`；**用户数据目录、本地缓存、Release 资产前缀、仓库与域名继续用 `DevEnv`**（`文档\FNSoftware\DevEnv`、`%LOCALAPPDATA%\DevEnv`）。旧版用户数据在 `文档\FNSoftware\DevBox` 时，启动时会迁入 `data.json` / `icons`。
7. **构建产物不入库**。`website/` 的 `.gitignore` 已忽略 `node_modules`、`dist` 等；`DevEnv.Core/LavaEnv/Resources/tools/7zr.exe` 与 `DevEnv/Resources/apps/*.exe`（内嵌的 WxMedia 与 WiFi 密码查看器）是**故意入库**的例外：前者让 CI 全新克隆也能解压 7z / tar.gz，后者由 `scripts/build-bundled-tools.ps1` 预编译后随主 exe 发布，`.NET` 构建流程不负责编译它们。
8. **全局热键跟随宿主生命周期**：主窗句柄就绪后注册，窗口关闭时释放；句柄重建时需 `Rebind` 补注册。
9. **改功能就同步文档**：模块级改动更新 `website/guide/` 下对应指南与 `CHANGELOG.md`；发版流程见 `website/guide/releases.md`。
10. **WPF 与 WinForms 同名类型必须显式别名**。`DevEnv.Host` 同时开了 `UseWPF` 与 `UseWindowsForms`（后者只为托盘与文件对话框），并已 `<Using Remove="System.Windows.Forms" />`；需要时写 `using Forms = System.Windows.Forms;`、`using WpfClipboard = System.Windows.Clipboard;`，**不要**裸写 `using System.Windows.Forms;`。
11. **颜色一律走主题资源**。界面颜色只能用 `Themes/Palette.*.xaml` 里的 key（控件样式已统一用 `DynamicResource`），不要在 XAML 里写死颜色，否则深色主题会露白。菜单只用 `Menu*` 这组 key（`MenuForegroundBrush` / `MenuMutedBrush` / `MenuPopupBackgroundBrush` / `MenuPopupBorderBrush` / `MenuHoverBrush` / `MenuSeparatorBrush`），四套调色板（`Palette.Light/Dark` 与 `Launcher.Light/Dark`）必须同步定义同名 key：启动器在窗口级合并 `Launcher.*`，菜单跟随 Windows 系统应用模式；工具窗仍跟随 DevEnv 自己的深浅色设置。
12. **页面级 XAML 异常是静默的**。视图加载失败不会弹窗，只会整页不显示；排查先看 `%LOCALAPPDATA%\DevEnv\crash.log`。
13. **工具一律开独立非模态窗口**。菜单栏下的各项走 `Infrastructure/ToolWindowHost`，不嵌入主窗内容区；新增工具时在 `ToolWindowHost.Tools` 注册即可，每工具只保留一个窗口实例。**唯一例外是开发环境与熔岩环境**：它们固定嵌在主窗口内容区，不要再注册成工具窗。
14. **样式不能跨兄弟类型 `BasedOn`**。WPF 只允许 `BasedOn` 自己或自己的基类；`CheckBox` 与 `RadioButton` 互不为基类，公共部分必须抽到 `ToggleButton` 基样式上。
15. **服务层逻辑改动要配测试**。`DevEnv.Tests` 只引用 `DevEnv.Core`，测纯函数、序列化与文件/路径处理；测不了的东西（注册表、提权、进程、界面）不要硬写，要测就把逻辑抽成可注入的纯函数。涉及格式化的断言必须锁 `InvariantCulture`（见 `InvariantCultureScope`），否则换个语言环境就红。测试文件放在 `DevEnv.Tests/` 根目录，一个被测类型一个文件。**当前测试用例已整体移除，只保留测试工程与辅助设施，待统一重写；重写时仍按本约定执行**。
16. **文档站不用 VitePress**。`website/` 是 Vue 3 + Vite 官网：首页为 Vue 组件，指南正文继续维护在 `website/guide/**/*.md`，由 `src/docs/markdown.ts` 渲染。不要为了加文档重新引入 VitePress 或把正文改成 Vue 组件。
17. **用户数据与配置统一放在 `文档\FNSoftware\DevEnv\`**。宿主 `data.json`、熔岩环境配置与各模块配置都放这里，模块用子目录区分（如 `Translator/`、`Clipboard/`、`ContextMenu/`）；不要在用户主目录（如 `%USERPROFILE%\.lava_translator`）或 `文档\FNSoftware\` 下给功能模块另建独立目录。`文档\FNSoftware\SigXor`（文件预览 / 语音 / OCR 模块）与 `%LOCALAPPDATA%\DevEnv` 下的缓存、组件与更新产物是既有例外。
18. **WPF 菜单不能当主菜单**。`Themes/Controls.xaml` 的隐式 `Menu` 样式设了 `IsMainMenu="False"`：Alt 在本程序里是全局键（右 Alt 语音键，语音键也可配置成左 Alt），保留主菜单会让单独按一下 Alt 抬起时把键盘焦点从编辑框移到菜单栏，之后输入的字符被当成访问键吞掉。`Alt + 字母` 访问键不受影响；不要改成 `True`，菜单栏一律走隐式样式，不要单独覆盖。启动器菜单栏也使用这套默认样式，只对顶层项套 `TopLevelMenuItemStyle`，不要为它另写一套自定义菜单模板。
