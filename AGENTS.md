# AGENTS.md

给在本仓库工作的 AI 编码助手（Claude Code / Cursor / Codex 等）的说明，人类贡献者同样适用。
写代码前先读这一页；与 `Makefile`、`scripts/verify-version.ps1` 冲突时，以脚本的实际校验逻辑为准。

## 项目是什么

**DevEnv**（产品显示名「燧岚开发盒子」）是 Windows 桌面工具：.NET 10 + WPF 薄宿主 + Vue 3 单页界面（整个进程只有一个 WebView2），把开发环境管理和几个自研小工具收进同一个壳。熔岩翻译也在主 WebView2 内加载翻译站；截图 / OCR / 取色 / 语音浮层保持原生 WPF。解决方案文件是 `DevEnv.sln`。

| 路径 | 角色 |
|------|------|
| `DevEnv/` | 主程序（`WinExe`，WPF 薄宿主）：托盘、全局热键、剪贴板监视、熔岩翻译、原生浮层、可选组件入口与自研自更新；主界面是单个 WebView2 承载的 Vue SPA。**程序集名 / 进程名为 `燧岚开发盒子`**（产出 `燧岚开发盒子.exe`） |
| `DevEnv.Core/` | 应用服务层（普通类库）：数据持久化，以及熔岩 / 网络 / 进程 / 剪贴板 / 翻译 / 右键菜单 / 更新等业务编排，按功能分 `LavaEnv/`、`NetworkWatch/`、`ProcessWatch/`、`Clipboard/`、`Translator/` 子目录；界面**进程内直调**，没有 HTTP |
| `DevEnv.Tests/` | 单元测试工程（xunit 2.9 + Microsoft.NET.Test.Sdk）：只引用 `DevEnv.Core`，覆盖纯逻辑、序列化与文件/路径处理；`make test` 执行，CI 发版前也会跑一遍 |
| `website/` | Vue 3 + Vite 官网与文档站（首页 + `guide/**/*.md` 文档 + `/downloads` 软件下载站，正文由 markdown-it 渲染；下载站数据在 `src/data/software.json`）→ Cloudflare Pages，主站项目 `devenv-docs`（https://devenv.cn/），旧文档镜像项目 `devbox-docs`（https://docs.devenv.cn/） |
| `docs/` | 子项目说明文档（纯 Markdown，**不是**文档站，别往里放构建配置） |
| `webui/` | Vue 3 + Vite + TypeScript + Pinia + Element Plus 单页：主窗口全部界面（菜单、工作区、26 个工具、设置、关于、剪贴板、文件预览），构建产物嵌入 exe |
| `scripts/` | 发布与版本校验的 PowerShell 脚本 |

**功能模块是 `DevEnv.Core` / `DevEnv` 工程内的子目录，不再有独立工程**。新功能按 `DevEnv.Core/<模块>/{Models,Services}` + `webui/src/tools/<模块>` 放置，命名空间与目录一致（`DevEnv.Core.<模块>.*` / `DevEnv.Host.*`）。不要为功能模块恢复独立 `Program.cs`、独立 `sln` 或独立入口；宿主入口统一是 `DevEnv/Program.cs`（只负责分发 `--updater` 助手模式后启动 WPF `App`）。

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
- **设置全部在 Vue 设置页**：`webui/src/pages/SettingsPage.vue` 的平铺四页签「常规」「快捷键」「语音与截屏」「服务与模型」，数据经 bridge 的 `settings.*` / `sigxor.settings.*` / `sigxor.service.*` / `sigxor.component.*` / `sigxor.model.*` 读写。旧 WPF 设置窗、`SettingsDialogHost`、`HotkeysSettingsView` 与 SigXor 的三个设置视图已删除，不要再恢复。**「关于与帮助」是 SPA 的 `#/about` 路由**，从顶部菜单「帮助」进入。主窗口顶部菜单、工作区工具栏与状态栏都在 Vue 里（`MenuBar.vue` / `WorkspaceToolbar.vue` / `StatusBar.vue`），不要再造 WPF 菜单 / 设置框。
- **快捷键统一在「设置 → 快捷键」**：显示主窗口 / 熔岩剪贴板 / 熔岩翻译由 `GlobalHotkeys` 通过 `RegisterHotKey` 注册（`data.json` 的 `Config.ShowWindowHotkey` / `Config.ClipboardHotkey` / `Config.TranslatorHotkey`，默认 `Ctrl+Alt+D` / `Ctrl+Space` / `Alt+Space`）；语音键、截屏组合、文件预览打开 / 关闭键也都在该页修改。全局组合键用 `HotkeyRecorderBox` 录制，录制期间 `HotkeyCaptureState` 会挂起 `GlobalHotkeys`；常规页保存走 `SettingsService.SaveGeneral`，快捷键页走 `SaveHotkeys`，两者不得互相覆盖。
- **自检探针**：SigXor 有 33 个 XAML（7 个窗口 + 15 个预览视图 + 7 个 WebView2 宿主，另有 3 个设置视图与 `SigXorStyles`），而 WPF 的 XAML 异常是静默的（AGENTS.md 第 12 条），靠肉眼点菜单不可靠。改动模块后跑：

 ```bash
 DevEnv\bin\Release\net10.0-windows\燧岚开发盒子.exe --sigxor-check %TEMP%\sigxor.txt
 ```

 三组探针：窗口 / 视图能否加载、预览内容能否渲染、深浅主题切换是否生效。单个探针也有独立开关：`--sigxor-smoke` / `--sigxor-preview-smoke` / `--sigxor-theme-smoke`。设置页的四个页签由 `--webui-check` 覆盖；旧的 `--settings-check` 已删除。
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

### Vue 单页壳（主窗口）

- 入口：托盘单击、「显示主窗口」、二次启动或 `Ctrl+Alt+D` → `WebShellHost.Open()` → `DevEnv/WebShell/WebShellWindow.xaml(.cs)`。主界面是单个 WebView2 承载的 Vue SPA，**没有原生标题栏**：程序图标、标题、最小化 / 最大化 / 关闭与拖动区由 `MenuBar.vue` 在同一行绘制（`window.minimize` / `window.toggleMaximize` / `window.drag` / `window.close`，最大化按工作区修正 `WM_GETMINMAXINFO`，`WS_THICKFRAME` 保留边缘缩放）；默认 960 × 680 DIP，首次显示经 `CursorScreen` 居中到鼠标所在显示器工作区，主界面非置顶，失焦不自动收起，`Esc` / Win 键 / 托盘退出才收起。熔岩翻译加载外站页面时 SPA 被卸载，注入的浮动条同样提供拖动与窗口按钮。
- 顶部菜单（`webui/src/components/chrome/MenuBar.vue`）：「系统工具」「内置工具」「实用工具」「设置」「帮助」；工作区工具栏切换开发环境 / 熔岩环境；内容区、26 个工具、设置、关于、剪贴板与文件预览全部是 SPA 路由。**不要再恢复任何 WPF 启动器、工具窗、设置窗或关于窗**。
- 工具目录：C# 侧 `DevEnv/Infrastructure/ToolCatalog.cs` 供 bridge 的 `catalog.get` 使用；前端菜单与懒加载路由在 `webui/src`。新增工具要同时更新 `ToolCatalog`、`WebShellBridge.MigratedToolRoutes`、Vue 路由与页面，并在 `--webui-full-check` 里补一条工具页检查。开发环境 / 熔岩环境固定为 `#/devenv` / `#/lava`。
- **WxMedia 与 WiFi 密码查看器已改为 C# + WebView**：WxImage / WxMusic / WxVideo / WxNote / WiFi 密码查看器都是 SPA 路由（`#/tools/wx-*`、`#/tools/wifi-password`），界面在 `webui/src/tools/`，逻辑在 `DevEnv.Core`（WiFi 扫描 `Wifi/`、文本读写 `TextTools/`）与 bridge 的 `files.list` / `files.url` / `media.urls` / `text.read` / `text.write`；音频视频通过 `files.local` 的 Range 响应交给 HTML5 `<audio>/<video>`。不再有内嵌 C++ exe、`BundledTools` 或 `scripts/build-bundled-tools.ps1`；旧 `WiFiPasswordViewer/` 与 `WxMedia/` 目录已在迁移完成后删除。新增 / 删除这类工具要同时改 `ToolCatalog.UtilityDefinitions`、`WebShellBridge.MigratedToolRoutes`、Vue 路由与页面，并补 `--webui-full-check` 工具页检查。
- **多屏跟鼠标**：主窗口、旧预览回退窗等在**首次显示**时经 `CursorScreen` 居中到鼠标所在显示器工作区，不要用 `SystemParameters.WorkArea`（只描述主屏）或 `CenterScreen`。已可见的窗口不要强行挪位置；有可见 Owner 的模态框继续 `CenterOwner`。
- **快捷方式数据**：`data.json` 的 `LauncherLayout`、`NativeAtomList` / `FolderAtomList` / `WebAtomList` 仍保留，供旧数据兼容与开始菜单 / 快速访问同步使用，但界面已经全部移除，不要再恢复排序、分组、框选或添加按钮。`ShortcutService.EnsureStartMenuShortcuts` 仍可能在首次真实启动时后台补建受管开始菜单快捷方式。
- **开始菜单与快速访问同步**：`StartMenuService` / `QuickAccessService` 的读写与对账逻辑保留在 `DevEnv.Core`，不再有 WPF 界面入口；Shell COM 必须在 STA 线程调用，读不到列表时跳过本次对账、绝不据此删数据。
- **启动时预热**：`App.OnStartup` 在 `DispatcherPriority.ApplicationIdle` 调 `WebShellHost.PrewarmAsync()`，以最终几何、`Window.Opacity=0`、`ShowActivated=false` 显示一次再隐藏；`ShowAndActivate` 负责 `Opacity=1`、`Show()` / `Activate()` 与一次重绘。**不要**给主窗口加 `Deactivated` 或窗口外点击钩子来自动隐藏。
- `DEVENV_START_PAGE` 经 `WebShellHost.RouteForStartPage` 转到 SPA：`devenv|lava` 进入工作区，`network|processes|services|ports|speed|net-repair|arp-guard|json|hosts|hash|codec|file-tools|disk-cleaner|image|startup|context-menu|regex|text-diff|batch-rename|color|sysinfo` 进入对应工具路由，`settings` / `about` 进入对应页面，`tools|builtin|utility` 只打开主界面。
- 旧壳探针 `--shortcuts-check` / `--windows-check` / `--settings-check` 已删除；参数仍被识别但只写一条“请使用 --webui-full-check”的报告并退出。
- 自检：`燧岚开发盒子.exe --webui-check %TEMP%\webui.txt` 与 `--webui-full-check`。

### 工具路由与系统维护

- 26 个工具全部是 SPA 路由（`#/tools/<id>`），按路由懒加载；设置、关于、剪贴板、预览同样是路由。**不要再恢复 `ToolWindowHost`、独立工具窗或 WPF 内容区**。工具页与 bridge 的映射见 `webui/src/tools/` 与 `WebShellBridge.MigratedToolRoutes`。
- 新增工具：在 `ToolCatalog`（菜单目录）、`WebShellBridge.MigratedToolRoutes`（id → 路由）与 `webui/src/router` 增加条目，并新建 Vue 页面；`--webui-full-check` 会自动检查所有已迁移工具页。
- 全局热键挂在 `App` 启动时创建的**隐藏 HWND**（`_hotkeySource`）上，不依赖任何窗口；托盘「显示主窗口」、单击托盘、`Ctrl+Alt+D`、二次启动只打开 Vue 主窗口。
- `HostCallbacks.OnShowDevelopmentWindow` / `OnShowMonitorWindow` 仅作兼容：分别打开 `#/devenv` 与 `#/tools/network`。
- 右键菜单管理分「已有菜单」「自定义项」两页。已有菜单读取 HKCR 的 `*` / `Directory` / `Directory\Background` / `DesktopBackground` / `AllFilesystemObjects` 下 `shell` 与 `shellex\ContextMenuHandlers`；命令项通过 HKCU 影子键写 `LegacyDisable` 禁用，COM 扩展通过 `HKCU\Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked` 写 CLSID 禁用，均不需要管理员。删除前用 `reg export` 备份到 `文档\FNSoftware\DevEnv\ContextMenu\backups\`，HKLM 项走提权子进程。自定义项作用域是文件 / 文件夹 / 文件夹空白处 / 桌面，分别对应 `*` / `Directory` / `Directory\Background` / `DesktopBackground`；不要把桌面写成 `Directory\Background`。
- **断网修复**（`net-repair`）入口在「实用工具 → 系统维护」，诊断（网卡 / 网关 / 外网 / DNS / 代理 / Hosts / 劫持）只读，修复按需提权：普通权限下由 `燧岚开发盒子.exe --network-repair-apply <请求文件>` 子进程执行 `netsh` / `powershell` / `sc.exe` 并回写 JSON 结果，主程序不整体提权。Hosts 清理先备份到 `文档\FNSoftware\DevEnv\NetworkRepair\hosts\`，历史在 `history.json`；Winsock / TCP-IP 重置需要在结果里标记「重启后生效」。自检由 `--webui-full-check` 覆盖（适配器、历史与自动诊断）。
- **ARP 防护**（`arp-guard`）入口在「实用工具 → 系统维护」，属于自研的 ARP 欺骗检测与静态绑定防护：`DevEnv.Core/ArpGuard/{Models,Native,Services}` 用 `GetIpNetTable` 读取 IPv4 ARP 表，用 `CreateIpNetEntry` / `SetIpNetEntry` / `DeleteIpNetEntry` 写静态条目（需要管理员），用 `SendARP` 做网关探测与 /24 扫描；`ArpTableAnalyzer` 是纯逻辑，比对网关基线（`settings.json` 的 `Gateways`）与静态绑定，识别网关 MAC 变化、绑定被改写、同一 MAC 多 IP、组播 / 空 MAC 等。监控由 `ArpGuardService` 的后台循环执行（随程序启动按 `AutoStart` 开启，只读不写）；写静态条目在普通权限下走 `燧岚开发盒子.exe --arp-guard-apply <请求文件>` 提权子进程，不做整程序提权。网关 MAC 首次监控时自动记为基线（网关 MAC 同时对应其他 IP 时不记），路由器更换后用页面里的「重新学习网关基线」更新。数据目录 `文档\FNSoftware\DevEnv\ArpGuard\`（`settings.json` / `events.json`）；托盘气泡经 `HostCallbacks.OnArpThreatDetected`。只做轮询 ARP 表与静态绑定，不抓包、不装驱动，IPv4 专用。自检由 `--webui-full-check` 覆盖。

### 主窗口与开始菜单

- **与开始菜单互斥**：开始菜单是置顶窗口，主窗口显示时会抢前台。老版本 Windows 由 `StartMenuExperienceHost` 承载，**新版 Windows 11（实测 build 26200）改由 `SearchHost` 承载**，窗口类仍是 `Windows.UI.Core.CoreWindow`、标题「搜索」；`ShellStartMenu` 两种宿主都要认。打开主窗口前 `WebShellHost.Open` 经 `ShellStartMenu.DismissIfOpen()` 给开始菜单发 Esc（开始菜单在前台时直接发，否则先 `SetForegroundWindow`），并延迟约 120ms 再显示；主窗口可见期间 `WinKeyDismissHook` 监听真实 Win 键按下（只监听不拦截，开始菜单照常弹出），先把自己的窗口收起，避免开始菜单被压在主窗口下面。Win 钩子只在可见期间安装，隐藏后卸载。
- 主窗口**不设 Owner**：从托盘（主窗隐藏）唤起时只允许出现主窗口本身，不把别的窗口一起拉出来。
- 启动行为：`App.OnStartup` 在 `ApplicationIdle` 预热后**直接显示主界面**；带 `DEVENV_START_PAGE` 调试路由时只打开目标路由。托盘单击 /「显示主窗口」/ `Ctrl+Alt+D` / 二次启动仍可唤出。给窗口挂 Owner 前必须确认宿主窗口 `IsVisible`——owner 隐藏时 owned 窗口不会显示（模态框按此处理）。
- 托盘入口：**单击托盘图标 = 显示主窗口**，与右键「显示主窗口」、`Ctrl+Alt+D`、二次启动一致；**熔岩翻译 / 熔岩剪贴板 / 文件快速预览 / 区域截图**仍在托盘右键；**不要**再加「启动器…」「启动语音服务」「停止语音服务」「语音与截屏设置…」（设置只在 SPA 设置页）。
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

调试主程序时可用环境变量直接启动到指定页：`DEVENV_START_PAGE=lava make run`（`devenv` / `lava` 显示主窗口对应工作区，`network` / `processes` / `services` / `ports` / `speed` / `net-repair` / `arp-guard` 等进入对应工具路由，`settings` / `about` 进入对应页面）。

### Vue 单页壳（P0，迁移中）

- `webui/` 是 Vue 3 + Vite + TypeScript + Pinia + Element Plus 单页；`make build` 会先构建它，`DevEnv.csproj` 把 `webui/dist` 以 `LogicalName="webui/..."` 嵌入 exe，运行时由 `DevEnv/WebShell/WebUiAssets.cs` 按内容指纹解压到 `%LOCALAPPDATA%\DevEnv\WebShell\WebUI\{hash}`。
- 默认入口：从 2.0 起默认启动 Vue 单页壳；`--legacy-shell` 或 `DEVENV_SHELL=legacy` 回退旧 WPF 壳，`--webui` / `DEVENV_SHELL=web` 仍保留为显式强制。单页通过 `DevEnv/WebShell/WebShellBridge.cs` 的 WebMessage JSON-RPC 调用 `DevEnv.Core`，不恢复 HTTP API。
- 整个进程只有主窗口一个 WebView2；熔岩翻译通过同一个 WebView2 加载外部翻译站（`Alt+Space`），页面右上角注入浮动条提供「返回主页 / 站点切换 / 填充剪贴板」，回到 `devenv.local` 即恢复 SPA。截图 / OCR / 取色 / 语音浮层保持原生。
- 设置四页签已迁到 Vue：`SettingsPage.vue` + `GeneralTab` / `HotkeysTab` / `VoiceTab` / `ServiceTab`；快捷键用宿主 `HotkeyCaptureService`（临时 `WH_KEYBOARD_LL`，录制期间 `HotkeyCaptureState` 挂起全局热键），服务/模型/组件操作走 `sigxor.*` bridge，下载与安装用后台任务 + 进度事件。
- 工具全部在 SPA 路由内，`tool.open` 只做 id → 路由切换；旧 `ToolWindowHost` 与 WPF 工具视图已删除。
- P2–P3 已迁移全部 26 个工具（14 个表单/文件工具 + 进程/服务/网络/端口/测速/断网修复/ARP + WxMedia 四件套与 WiFi 密码查看器），页面在 `webui/src/tools/`，按路由懒加载；`catalog.get` 对已迁移项返回 `action="route"` + `route`，`MenuBar` 直接 `router.push`。新增迁移时只需在 `WebShellBridge.MigratedToolRoutes` / `MigratedSystemToolRoutes` 加一条并新建页面。
- P3 已迁移开发环境（`#/devenv`，`DevEnvWorkspace.vue`）与熔岩环境（`#/lava`，`LavaWorkspace.vue`）；P4 已迁移剪贴板（`#/clipboard`），web 模式下快捷键 / 托盘 / bridge 都直接打开 SPA 路由，旧 `ClipboardWindow` 只服务旧壳。
- P5 已迁移文件预览：空格预览 / 文件关联经 `ShellPreviewService` → `WebShellHost.ShowPreview` 复用主窗口进入 `#/preview`；Bridge 为 `preview.current/close/load/markdown/saveText/saveHex/toggleSmall/openLegacy`，文本（可编辑保存）、图片（缩放拖动）、SVG、PDF、音视频、字体、CSV、Markdown（源码 / Markdig 渲染）、网页、压缩包、二进制（可编辑）、文件夹与 Office（`@vue-office/docx` / `excel` / `pptx`，字节走 `files.local`）都在 SPA 内完成；「小窗」由宿主保存几何后置顶缩到鼠标屏右上角。文件夹预览是 VS Code 风格的双栏布局：左侧 `webui/src/components/preview/FileTreeNode.vue` 递归文件树按需展开（每次展开用 `preview.load` 读取子目录，单目录最多渲染 500 项），右侧复用原有预览视图显示选中文件；树顶部提供上级 / 刷新 / 在资源管理器中打开（`shell.openFolder`）。旧 `office-preview.html/js` 仅供旧 WPF 回退。
- 自检：`燧岚开发盒子.exe --webui-check %TEMP%\webui.txt`，覆盖窗口 / Bridge / 菜单 / 设置四页签 / 主题 / RPC / `files.local` Range / 翻译站点目录 / JS 未捕获错误；`--webui-full-check` 会额外初始化 SigXor，读取真实设置与服务状态、验证设置保存往返，用 `SendInput` 注入 `Ctrl+Alt+F10` 验证快捷键录制，并检查全部 26 个工具页、开发/熔岩工作区、剪贴板与文件预览（文本预览 / 保存、图片/CSV/二进制/压缩包/PDF/SVG/音频/字体/Office/文件夹类型，以及 Office 组件实际渲染），还有 WxNote 文本读写、WxImage 文件夹列表、监控快照、断网适配器/历史、ARP 状态（当前 119 项 PASS）。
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
7. **构建产物不入库**。`website/` 的 `.gitignore` 已忽略 `node_modules`、`dist` 等；`DevEnv.Core/LavaEnv/Resources/tools/7zr.exe` 是**故意入库**的例外：它让 CI 全新克隆也能解压 7z / tar.gz。WxMedia 与 WiFi 密码查看器已改为 C# + Vue，不再有 `DevEnv/Resources/apps/*.exe` 或预编译 C++ 小工具。
8. **全局热键跟随宿主生命周期**：主窗句柄就绪后注册，窗口关闭时释放；句柄重建时需 `Rebind` 补注册。
9. **改功能就同步文档**：模块级改动更新 `website/guide/` 下对应指南与 `CHANGELOG.md`；发版流程见 `website/guide/releases.md`。
10. **WPF 与 WinForms 同名类型必须显式别名**。`DevEnv.Host` 同时开了 `UseWPF` 与 `UseWindowsForms`（后者只为托盘与文件对话框），并已 `<Using Remove="System.Windows.Forms" />`；需要时写 `using Forms = System.Windows.Forms;`、`using WpfClipboard = System.Windows.Clipboard;`，**不要**裸写 `using System.Windows.Forms;`。
11. **颜色一律走主题资源**。原生 WPF 界面（Hosts 编辑器、SigXor 浮层）颜色只能用 `Themes/Palette.*.xaml` 里的 key（控件样式已统一用 `DynamicResource`），不要在 XAML 里写死颜色；Vue 界面颜色走 `webui/src/styles/tokens.css` / `theme.css` 的 CSS 变量。原生菜单只用 `Menu*` 这组 key（`MenuForegroundBrush` / `MenuMutedBrush` / `MenuPopupBackgroundBrush` / `MenuPopupBorderBrush` / `MenuHoverBrush` / `MenuSeparatorBrush`），`Palette.Light/Dark` 必须同步定义同名 key。截图 / 取色 / 选区 / 语音浮窗的功能性黑白配色是例外。
12. **页面级 XAML 异常是静默的**。视图加载失败不会弹窗，只会整页不显示；排查先看 `%LOCALAPPDATA%\DevEnv\crash.log`。
13. **工具走 SPA 路由，不再开 WPF 工具窗**。所有工具、设置、关于、剪贴板、文件预览与熔岩翻译都在单个 WebView2 内切换；`ToolWindowHost` / `ToolWindow` 与旧工具视图已删除，不要恢复。整个程序只有主窗口一个 WebView2；截图 / OCR / 取色 / 语音浮层保持原生。
14. **样式不能跨兄弟类型 `BasedOn`**。WPF 只允许 `BasedOn` 自己或自己的基类；`CheckBox` 与 `RadioButton` 互不为基类，公共部分必须抽到 `ToggleButton` 基样式上。
15. **服务层逻辑改动要配测试**。`DevEnv.Tests` 只引用 `DevEnv.Core`，测纯函数、序列化与文件/路径处理；测不了的东西（注册表、提权、进程、界面）不要硬写，要测就把逻辑抽成可注入的纯函数。涉及格式化的断言必须锁 `InvariantCulture`（见 `InvariantCultureScope`），否则换个语言环境就红。测试文件放在 `DevEnv.Tests/` 根目录，一个被测类型一个文件。**当前测试用例已整体移除，只保留测试工程与辅助设施，待统一重写；重写时仍按本约定执行**。
16. **文档站不用 VitePress**。`website/` 是 Vue 3 + Vite 官网：首页为 Vue 组件，指南正文继续维护在 `website/guide/**/*.md`，由 `src/docs/markdown.ts` 渲染。不要为了加文档重新引入 VitePress 或把正文改成 Vue 组件。
17. **用户数据与配置统一放在 `文档\FNSoftware\DevEnv\`**。宿主 `data.json`、熔岩环境配置与各模块配置都放这里，模块用子目录区分（如 `Translator/`、`Clipboard/`、`ContextMenu/`）；不要在用户主目录（如 `%USERPROFILE%\.lava_translator`）或 `文档\FNSoftware\` 下给功能模块另建独立目录。`文档\FNSoftware\SigXor`（文件预览 / 语音 / OCR 模块）与 `%LOCALAPPDATA%\DevEnv` 下的缓存、组件与更新产物是既有例外。
18. **WPF 菜单不能当主菜单**。`Themes/Controls.xaml` 的隐式 `Menu` 样式设了 `IsMainMenu="False"`：Alt 在本程序里是全局键（右 Alt 语音键，语音键也可配置成左 Alt），保留主菜单会让单独按一下 Alt 抬起时把键盘焦点从编辑框移到菜单栏，之后输入的字符被当成访问键吞掉。`Alt + 字母` 访问键不受影响；不要改成 `True`。Vue 菜单栏不依赖 WPF 菜单样式。
