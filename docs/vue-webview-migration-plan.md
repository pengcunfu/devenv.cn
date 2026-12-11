# Vue 单页 + 主 WebView2 + 独立翻译窗迁移规划

> 状态：**P0–P6 已落地** · 2026-12-11
>
> 后续更新：熔岩翻译已改为复用主 WebView2（导航到翻译站并在页面右上角注入浮动条），不再保留独立翻译窗；本文下方关于“独立翻译窗 / 第二个 WebView2”的段落是当时的规划记录。
>
> 目标：把现有 WPF 界面整体改写为 Vue 3 单页应用，运行在**一个常驻 WebView2** 里；`DevEnv.Core` 业务层原样复用；托盘、全局热键、单实例、更新器、截图/语音等系统级能力继续留在 WPF/Win32 宿主。
>
> 前置事实：程序已经集成 `Microsoft.Web.WebView2 1.0.3537.50`，目前只用于熔岩翻译窗与 SigXor 的 7 类预览宿主；主界面是纯 WPF。

---

## 0. 结论先行

1. **可行，而且不需要换技术栈**：保留 WPF 作为薄壳，只把界面层换成 Vue 3 + Vite + TypeScript，单页运行在一个常驻 WebView2 中；`DevEnv.Core` 的 12 个服务类与全部数据模型继续使用。
2. **一个 WebView2 只能挂在一个顶层窗口上**。因此工具窗、设置、关于、剪贴板、文件预览、翻译入口都要变成 SPA 路由或页内模态；不能再像现在这样同时开 21 个独立工具窗。
3. **不要恢复 HTTP API**。上一代 React 版本用本机 `:35174` 的 Minimal API，已经被移除；这次用进程内 `WebMessage` JSON-RPC，不引入端口、token 与回环请求。
4. **截图/OCR/取色/语音浮层建议保留原生**：它们依赖跨程序置顶、透明、无激活、每显示器定位、GDI 截屏与 `SendInput`，单个 WebView2 窗口无法可靠替代。应用页面全部 Vue，系统浮层保留 WPF，是风险最低的边界。
5. **翻译保留独立 WebView2 窗口（已确认）**：主界面用第一个 WebView2，熔岩翻译窗继续用第二个 WebView2 + WPF 外壳。翻译站无法与 SPA 同时显示在同一个 WebView 里，独立窗是保留 DOM 填充和现有交互的最稳方案；整个程序最多两个 WebView，不再有 7 个预览宿主。
6. **不做灰度发布（已确认）**：开发期保留 `--webui` 内部开关用于对照，但不对外发布中间版本；功能对齐后直接发 2.0.0，一次性切到 Vue 壳并删除旧界面。每个功能迁移完成即删除对应 WPF 视图，避免长期双实现。

---

## 1. 现状盘点（迁移依据）

| 区域 | 规模 | 说明 |
|------|-----:|------|
| `DevEnv/` 宿主 | 15 个 Window XAML + 30 个 View XAML + 50 个 ViewModel | 启动器、21 个工具窗、设置/关于、剪贴板、翻译、SigXor |
| 直接 UI 代码 | 6,907 行 XAML + 6,191 行 code-behind + 8,395 行 ViewModel ≈ 21,500 行 | 不含 Core 与原生能力 |
| `DevEnv/` 全部 XAML | 88 个 | 其中 SigXor 26 个（含 7 类 WebView2 宿主） |
| `DevEnv.Core/` | 197 个 `.cs` | 服务、模型、Win32/Shell 封装、OCR/语音/更新/组件 |
| 交互控件 | 70 按钮 / 18 菜单项 / 64 表格列 / 22 输入框 | 大部分是表格 + 表单，适合 Web 实现 |
| 工具窗 | 21 个 id | 网络/进程/服务/端口/测速/断网修复/ARP/JSON/Hosts/哈希/编码/文件工具/C 盘清理/图像/启动项/右键菜单/正则/文本对比/批量重命名/颜色/系统信息 |
| 自检探针 | 10 个命令行开关 | `--shortcuts-check`、`--windows-check`、`--sigxor-*` 等 |

界面盘点里有一个有利结论：**没有 TreeView、没有真正的图表控件、没有 RichTextBox/FlowDocument**。最大的页面（`NetworkRepairView` 532 行、`ArpGuardView` 394 行、`LavaView` 345 行、`ContextMenuView` 333 行）都是表格 + 表单 + 页签，不是图形密集型。工作量主要来自实时 `DataGrid`、菜单/工具栏、原生浮层与嵌套 WebView2，而不是复杂可视化。`MainWindow.xaml` 是旧版左导航壳，当前无任何生产调用，迁移时直接删除。

现有分层很清楚：

- `DevEnv.Core` 提供数据与命令，界面基本只是绑定 + 少量视图逻辑。
- `HostCallbacks` 是 Core 反向调用宿主的唯一接缝（文件对话框、托盘、打开窗口、剪贴板、提权重启）。
- `WebAssets` 已经把嵌入资源按内容指纹解压到 `%LOCALAPPDATA%`，并用虚拟主机映射给 WebView2，这套机制可以直接复用到 SPA 静态资源。
- `ISettingsSections` 直接返回 WPF `UserControl`，是 Core 里唯一明显的 UI 框架耦合，迁移时必须改成纯数据描述。

---

## 2. 两个 WebView 的能力边界

| 界面 | 单 WebView2 方案 | 结论 |
|------|------------------|------|
| 启动器主界面、菜单栏、工具栏 | Vue 路由 + 组件 | ✅ 直接做 |
| 21 个工具窗 | 同窗口内路由切换，`KeepAlive` 保留状态 | ✅ 不能并排多开 |
| 设置、关于、确认/输入框 | Vue 模态或路由 | ✅ 不再开原生窗口 |
| 剪贴板 | 路由，`Ctrl+Space` 唤起 | ✅ |
| 文件预览 13 类 | 主窗口切“预览模式”，内容用 Vue/iframe/HTML5 | ✅ 见 §2.1 |
| 文件夹预览与历史 | Vue 列表 + Bridge | ✅ |
| 截图选区 / 取色 / OCR 结果 | 建议保留原生顶层窗口 | ⚠️ 见 §2.2 |
| 语音输入浮层 | 建议保留原生每屏 HUD | ⚠️ 见 §2.2 |
| 熔岩翻译 | 独立 WebView2 窗口，共两个 WebView | ✅ 已确认 |
| 托盘、全局热键、单实例、更新器、文件对话框 | 原生，不涉及 WebView | ✅ 保持现状 |

### 2.1 文件预览：复用主窗口

一个 WebView 不能同时显示主界面和独立预览窗。推荐：

- 空格预览 / 文件关联 / 托盘“文件快速预览”都让**主窗口切到预览模式**：保存主界面几何与路由，窗口按鼠标所在屏定位，`Topmost=true`，路由到 `#/preview`。
- 预览内容全部在 SPA 内完成：
  - 文本/代码：CodeMirror 6（只读模式，虚拟滚动）
  - Hex：虚拟化十六进制视图，按页向宿主取数据
  - Markdown：默认源码视图，按需 Vue 渲染
  - 图片/SVG：`<img>` + 缩放/平移
  - 音频/视频：HTML5 `<audio>/<video>` + Range 请求
  - PDF：pdf.js
  - Office：复用现有 `webassets`（mammoth/pptxjs/xlsx），放进沙箱 iframe
  - CSV：虚拟表格
  - 压缩包：宿主 7zr 列目录，Vue 渲染
  - 字体：`@font-face` + 样例文本
  - 网页：本地 HTML 用沙箱 iframe，远程页按需切源码/外部浏览器
  - 二进制：十六进制视图
- 标题栏左右箭头、`←/→`、小窗模式由 Vue 工具条 + 宿主窗口命令实现。
- 预览结束按 `Esc` 恢复主界面几何与路由；主窗口原本隐藏则重新隐藏。
- 代价：预览期间主界面不可见；不能一边预览一边操作主界面。
- 现在的 `ShellPreviewWindow` 是无边框、置顶、960×680 的浮窗，带“小窗”按钮；复用主窗口后，预览模式通过 Win32 去掉 `WS_CAPTION` 实现无边框外观（保留 `WS_THICKFRAME` 缩放边框），窗口按钮与拖动由 Vue 预览页标题栏负责，退出预览时恢复原生标题栏、几何与置顶状态。
- 文件预览的“资源管理器选中项 + 空格开关”仍由宿主 `ShellPreviewService` 负责；Web 页面不接触 Shell 选中项。
- 拖放真实路径要单独验证：`<input type=file>` 和 WebView2 的 HTML5 拖放都拿不到完整本地路径，文件解锁/粉碎、批量重命名这类必须用路径的功能优先走原生文件对话框；如果必须保留拖入，需在宿主侧做原生 drop 处理或接受功能降级。

### 2.2 截图 / OCR / 取色 / 语音：保留原生

这些不是普通页面，而是系统级覆盖层：

- 截图选区窗口覆盖整个虚拟桌面，无边框、透明、`Topmost`、按物理像素和每屏 DPI 定位。
- 截图预览、工具条、OCR 结果窗同样是透明/置顶/无边框窗口。
- 语音浮层每个显示器一个，要求 `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`、`ShowActivated=false`、不抢焦点，识别结果还要用 `SendInput` 注入到先前的前台窗口。
- WebView2 控件依附在宿主 HWND 上，不能单独跨程序置顶，也不能可靠地做透明 + 无激活 + 像素级坐标。

建议：**这些窗口继续用 WPF/Win32**，但把“设置、结果列表、历史、触发入口”放进 SPA。这样应用界面 100% Vue，系统浮层保持原生，不为浮层再增加 WebView。若坚持把选区 UI 也 Vue 化，需要单独做技术验证，风险高。

### 2.3 熔岩翻译：保留独立 WebView2 窗口（已确认）

主界面之外保留一个独立的翻译窗口：WPF 外壳 + WebView2，沿用现在的结构。

- 主 SPA 的 `#/translator` 页面负责入口、默认站点、剪贴板文本预览与“打开翻译”。
- 翻译窗继续承载站点下拉、填充按钮、状态行和外部翻译站，DOM 填充仍用 `WebFillAutomation.BuildFillScript`。
- 翻译窗与主 WebView 共用 `WebView2EnvironmentFactory` 的共享 Environment（同用户数据目录），减少一份 Chromium 进程；引用计数归零时再释放。
- 这是整个程序第二个、也是最后一个 WebView。SigXor 的 7 个预览宿主全部删除，改为主 SPA 内的 iframe、HTML5 媒体、pdf.js 与内联 SVG。
- 翻译窗的 WPF 外壳（约 44 行 XAML）是界面里唯一保留的原生应用窗口；如果要求连这层也 Vue 化，需要第三个 WebView 或向外部页面注入 Vue 浮层，不建议。
- 关闭翻译窗只隐藏；当前 `TranslatorWindow.TearDown` 会释放 WebView2 控件，共享 Environment 按引用计数保留，再次打开时重建控件。主 SPA 的 WebView 始终常驻。

---

## 3. 目标架构

```
┌──────────────────── 燧岚开发盒子.exe（WPF 薄壳） ────────────────────┐
│ 单实例 / 托盘 / 全局热键 / 开始菜单互斥 / 更新器 / 提权子进程        │
│ 文件对话框 / 剪贴板监听 / 截图 / OCR / 语音 / 原生覆盖层             │
│                                                                      │
│ ┌──────────────── WebShellWindow（主窗口） ─────────────────────┐   │
│ │  单个 WebView2                                                  │   │
│ │  Vue 3 SPA（hash router）                                       │   │
│ │  启动器 / 开发环境 / 熔岩环境 / 监控 / 实用工具 / 设置 /         │   │
│ │  关于 / 剪贴板 / 文件预览 / 翻译入口                             │   │
│ └─────────────────────────────────────────────────────────────────┘   │
│                                                                      │
│ ┌──────────────── TranslatorWindow（第二个 WebView2） ──────────┐   │
│ │  WPF 外壳（站点下拉/填充/状态）+ WebView2 外部翻译站            │   │
│ └─────────────────────────────────────────────────────────────────┘   │
│                                                                      │
│                                                                      │
│ WebShellBridge：WebMessage JSON-RPC（请求/响应 + 事件）              │
│                                                                      │
│ DevEnv.Core：服务 / 模型 / 进程 / 网络 / Shell / OCR / 语音 / 更新    │
└──────────────────────────────────────────────────────────────────────┘
```

### 3.1 目录结构

```
webui/                                  # 新增：Vue 3 + Vite + TypeScript
  package.json
  vite.config.ts
  tsconfig.json
  index.html
  src/
    main.ts
    App.vue
    router/index.ts                     # hash 路由
    bridge/
      transport.ts                      # WebView2 / Mock 两种实现
      rpc.ts                            # id、超时、错误、事件分发
      contracts.ts                      # 方法名 → 参数/返回值类型
      events.ts
      mock.ts                           # 浏览器内 UI 开发用假数据
    stores/                             # Pinia
    layouts/ShellLayout.vue
    components/
      chrome/                           # 菜单栏、工作区工具栏、状态栏
      ui/                               # Button/Input/Select/Modal/Tabs/Table...
      charts/
      editors/                          # CodeMirror、Hex、Markdown
    pages/
      devenv/ lava/ monitor/ tools/
      settings/ about/ clipboard/
      preview/ translator/
    styles/                             # tokens、light/dark、scrollbar
  tests/

DevEnv/WebShell/                        # 新增：单窗口宿主
  WebShellWindow.xaml(.cs)              # 原生标题栏 + 一个 WebView2
  WebShellHost.cs                       # Open(route, mode)、预览模式、几何
  WebShellBridge.cs                     # 消息分发、事件推送、错误日志
  WebUiAssets.cs                        # 嵌入资源指纹解压
  WebResourceServer.cs                  # 动态文件 / 图标 / Range
  WebShellFallbackWindow.xaml(.cs)      # WebView2 缺失/崩溃时的原生提示
  Handlers/                             # 按域拆分的桥接方法
    AppMethods.cs
    SettingsMethods.cs
    DevEnvMethods.cs
    LavaMethods.cs
    NetworkMethods.cs
    ProcessMethods.cs
    ServiceMethods.cs
    ClipboardMethods.cs
    PreviewMethods.cs
    TranslatorMethods.cs
    UpdateMethods.cs
    UtilityMethods.cs

DevEnv.Core/Bridge/Contracts/           # 与 DevEnv.Tests 共享的纯 DTO
DevEnv/SigXor/Toolkit/                  # 截图/OCR/语音原生能力保持不动
```

### 3.2 宿主职责

- `WebShellHost` 取代 `ShortcutWindowHost` + `ToolWindowHost` 的显示职责：
  - `Open(route, mode)`：正常显示、切换路由、必要时前置。
  - `OpenPreview(paths)`：保存几何、切预览模式、传给 SPA。
  - `OpenClipboard()`、`OpenSettings(tab)`、`OpenAbout()`。
  - `OpenTranslator(siteId, text)`：打开/前置独立的 `TranslatorWindow`（第二个 WebView2），不占用主 SPA。
  - 托盘、热键、二次启动、`DEVENV_START_PAGE` 全部映射到这些方法。
- 保留的宿主能力：`TrayIconHost`、`GlobalHotkeys`、`SingleInstance`、`ShellStartMenu`、`WinKeyDismissHook`、`CliptboardWatcher`、`UpdateService`、提权子进程、原生覆盖层。
- `App.ExitApp` 的释放顺序沿用现有逻辑，最后 `Environment.Exit(0)` 防 WebView2 拖住退出。

### 3.3 Bridge 协议

传输：`window.chrome.webview.postMessage(JSON)` + `CoreWebView2.WebMessageReceived`。

```json
{"id":7,"method":"process.snapshot","params":{"sort":"cpu"}}
{"id":7,"result":{...}}
{"id":7,"error":{"code":"E_DENIED","message":"..."}}
{"event":"clipboard.captured","payload":{...}}
```

约定：

- 每个请求带自增 `id`；5 秒默认超时，下载/扫描/更新单独放宽；支持 `cancel`。
- 所有方法名固定白名单；参数做类型与范围校验；未知方法直接拒绝。
- **origin 校验**：只接受 `https://devenv.local/` 的消息。预览用的外部/不可信页面从另一个虚拟主机或沙箱 iframe 提供，不能调用 bridge。
- 不使用 `AddHostObjectToScript`，不暴露任意 .NET 对象。
- 长任务在后台线程执行；Shell COM（开始菜单、快速访问）走专用 STA 线程；文件对话框回 UI 线程。
- **快捷键录制不要依赖 WebView 的 keydown**：Win/Alt 组合键、被 `RegisterHotKey` 注册的组合键在 Chromium 里不可靠。录制期间由宿主低级键盘钩子捕获按键，经事件推给 Vue 显示；`HotkeyCaptureState.IsCapturing` 继续同时挂起 `GlobalHotkeys` 与 SigXor 的 `GlobalHotkeyService`。
- 事件推送合并/节流：进程/网络 1 Hz，下载进度 200–500 ms，剪贴板按事件。
- 二进制不要 base64 塞消息：图片、音频、视频、PDF、字体走 `https://files.local/...`，支持 Range；只允许当前预览/图标白名单内的路径。
- 所有 JS 未捕获异常、未处理 Promise、console error 经 bridge 写 `%LOCALAPPDATA%\DevEnv\crash.log`。

### 3.4 静态资源与虚拟主机

- Vite 构建产物嵌入 exe，复用 `WebAssets` 的 SHA256 指纹解压模式，落到 `%LOCALAPPDATA%\DevEnv\WebShell\{hash}`。
- 静态 SPA 映射到 `https://devenv.local/`；使用 hash 路由，避免 history 模式的文件回退问题。
- 用户文件/图标用 `https://files.local/` + `WebResourceRequested`，带路径白名单、规范化、Content-Type、Range、Cache-Control。
- 现有 `webassets`（Office/Markdown/音视频播放器）继续映射到独立虚拟主机，供沙箱 iframe 引用。
- 注意：`SetVirtualHostNameToFolderMapping` 映射的请求不会触发 `WebResourceRequested`，动态内容必须用独立主机名 + 过滤器，现有 `AudioWebHost`/`PdfWebHost` 已经验证过这个做法。

### 3.5 WebView2 壳层设置与安全

- 关闭状态栏、自动填充、密码保存；发布版关闭 DevTools；`--webui-devtools` 或 Debug 才开。
- 禁止导航离开 `devenv.local`（翻译模式与外部链接除外）；`file:`、`.exe/.msi/.bat/.cmd` 一律拦截。
- `NewWindowRequested`：外部链接交给默认浏览器，不在应用内开新窗口。
- `DownloadStarting`：交给原生保存对话框或直接拒绝。
- 自定义右键菜单用 Vue 实现；文本复制/粘贴保留 Chromium 默认行为。
- CSP：`default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; media-src 'self' blob:; connect-src 'self'`；开发模式额外放行 Vite HMR。
- Markdown/HTML/Office 预览放在沙箱 iframe，不加 `allow-same-origin`；不可信内容不能访问 bridge。

---

## 4. Vue 侧设计

### 4.1 路由

```
#/devenv                        开发环境
#/lava                          熔岩环境（进程/目录/下载/镜像/扫描/数据）
#/tools/network                 网络监控（流量/端口/测速）
#/tools/processes
#/tools/services
#/tools/ports
#/tools/speed
#/tools/net-repair
#/tools/arp-guard
#/tools/json
#/tools/hosts
#/tools/hash
#/tools/codec
#/tools/file-tools
#/tools/disk-cleaner
#/tools/image
#/tools/startup
#/tools/context-menu
#/tools/regex
#/tools/text-diff
#/tools/batch-rename
#/tools/color
#/tools/sysinfo
#/clipboard
#/settings?tab=general|hotkeys|voice|service
#/about
#/preview?...
#/translator
```

- 21 个工具全部有路由；`KeepAlive` 缓存页面状态。
- 工具页打开方式：`ShellHost.Open("/tools/network")`，不再是新窗口。
- `DEVENV_START_PAGE` 直接映射到路由；`tools|builtin|utility` 映射为打开对应菜单。
- 二次启动传入的文件路径映射到 `#/preview`。

### 4.2 组件与依赖建议

| 需求 | 建议 |
|------|------|
| 框架 | Vue 3.5 + TypeScript + Vite + Pinia + Vue Router（hash） |
| UI 组件库 | Element Plus（按需引入），负责表单、表格、弹窗、页签、下拉、通知、进度条 |
| 表格/虚拟滚动 | 大表用 Element Plus `el-table-v2`（虚拟化）；小表用 `el-table`；必要时补 `@tanstack/vue-virtual` |
| 代码编辑/高亮 | CodeMirror 6；只读预览可配 highlight.js |
| Markdown | markdown-it + DOMPurify |
| PDF | pdfjs-dist |
| 图表 | 现有界面没有真正的图表，测速是进度条 + 指标卡；如后续要画流量曲线，用轻量 SVG 或 uPlot 即可 |
| 文本对比 | `diff` |
| 图标 | Element Plus 图标 + 内联 SVG；系统工具磁贴继续用 Segoe MDL2/Fluent 字形 |
| 样式 | Element Plus 主题变量 + 自有 CSS tokens，复刻 Windows 11 观感 |
| 顶部菜单栏 | 用少量自定义 Vue 组件复刻 Win11 Flyout，不直接用 `el-menu` 的默认外观 |

不建议引入 Element Plus/Naive UI 整套：它们的视觉与 Windows 11 原生菜单差异大，按需定制的成本更低。

Element Plus 的落地方式：

- 用 `unplugin-vue-components` + `unplugin-auto-import` 按需引入，避免全量样式与组件进包。
- 深浅色用 Element Plus 的 CSS 变量 + `html.dark`，把 `--el-bg-color`、`--el-text-color-*`、`--el-border-color-*`、`--el-color-primary`、`--el-border-radius-*` 映射到 DevEnv 的调色板。
- 大表统一用 `el-table-v2`；进程/服务/端口/熔岩表格共用一套列定义、排序、行高亮与空状态封装。
- 顶部菜单栏与工作区工具栏用自定义组件；`el-dropdown`/`el-sub-menu` 只负责弹层行为，外观按 Win11 重写。
- `ElMessage`/`ElMessageBox`/`ElNotification` 替代原生的 Toast、确认框、通知；文件选择仍走原生对话框。

### 4.3 主题

- 把 `Themes/Palette.Light/Dark.xaml` 的 42 个 key 与 `Launcher.Light/Dark.xaml` 的 key 原样映射为 CSS 变量，两套主题 key 必须一一对应。
- 宿主读取 `AppsUseLightTheme`，通过 `theme.changed` 事件推给 SPA；`<html data-theme="light|dark">`。
- WebView2 创建时把 `DefaultBackgroundColor` 设为主题底色，避免首帧白闪。
- 启动器跟随 Windows 应用模式，工具页跟随 DevEnv 自己的深浅设置，保持现有规则。

### 4.4 开发模式

- `npm run dev` 启动 Vite；宿主用 `DEVENV_WEBUI_URL=http://localhost:5173` 加载，支持 HMR。
- 浏览器里直接开发 UI 时用 `MockTransport`，按 `contracts.ts` 返回假数据；不需要启动 .NET。
- 生产构建 `npm run build`，产物嵌入 exe。
- `npm run typecheck`（vue-tsc）与 `npm run test`（Vitest）进 CI。

---

## 5. 迁移路线（可对照、可回退）

### P0：技术验证与骨架（约 1 周）

- 新建 `webui/`（Vue 3 + Vite + TS）与 `DevEnv/WebShell/`。
- 单窗口 + 单 WebView2，加载嵌入的 SPA，`#/` 能显示。
- Bridge 往返：`app.ready`、`app.ping`、`settings.get`、`catalog.get`；事件推送一条。
- 资源指纹解压 + `devenv.local` 虚拟主机；文件 Range 服务。
- 主题推送、中文 IME、文件对话框、拖放（如需要走原生）、单文件发布。
- 验证 PDF/视频/Office iframe 在虚拟主机下的加载。
- 验证预览模式：主窗口切路由、`Topmost`、恢复几何。
- 验证独立翻译窗：共享 WebView2 Environment、打开/前置、DOM 填充、关闭隐藏。
- 输出 `--webui-check` 探针：窗口加载、bridge 往返、路由、主题、无 console error。

**验收**：`make build` 产出单 exe，`--webui` 启动 Vue 壳；`--webui-check` 通过。（P6 起默认入口已切到 Vue 壳）

### P1：外壳与设置（约 2–3 周）

- 菜单栏（系统工具/内置工具/实用工具/设置/帮助）、工作区工具栏、状态栏。
- 启动器数据 `catalog.get`：系统工具、内置工具、实用工具分组、字形、底色。
- 设置四页签（常规/快捷键/语音与截屏/服务与模型）改为 Vue；`ISettingsSections` 改为纯数据描述。
- 快捷键录制：宿主低级钩子捕获按键 → Vue 显示；保存仍走 `SettingsService.SaveHotkeys`；录制期间挂起 `GlobalHotkeys` 与 SigXor 钩子。
- 关于与帮助模态、确认/输入对话框、Toast/状态栏。
- 主题、窗口几何、`DEVENV_START_PAGE` 路由。
- `--shortcuts-check` 改为对 SPA 的 DOM 断言（或新增 `--webui-check` 覆盖）。

**验收**：日常启动、菜单、设置、热键、主题全部走新壳；旧壳仍可 `--legacy-shell` 启动。

### P2：简单工具（约 3–4 周）

JSON、编码工具箱、正则、文本对比、哈希、批量重命名、颜色、图像转换、文件解锁/粉碎、Hosts、启动项、右键菜单、C 盘清理、系统信息。

每个工具：Bridge 方法 + Vue 页面 + 删除旧 View/ViewModel。文件选择走原生对话框，长任务显示进度/可取消。`FileToolView` 的拖入真实路径需要单独验证，必要时降级为“选择文件/文件夹”。

### P3：开发环境 / 熔岩 / 监控（约 4–6 周）

- 开发环境服务表格、启停、日志、配置编辑。
- 熔岩环境 7 个页签：进程、目录、下载、镜像、软件目录、扫描、数据目录；下载进度改为事件推送（当前是轮询）。
- 网络/进程/服务/端口/测速：虚拟表格、趋势图、结束进程、提权重启。
- 断网修复、ARP 防护。
- 大数据量验收：1 万行表格滚动 60 fps，事件 1 Hz。

### P4：剪贴板 / 翻译 / 更新 / 组件（约 2–3 周）

- 剪贴板：热键唤起 SPA 路由，图片走文件服务，搜索/删除/清空/导出。
- 翻译：保留现有独立 WebView2 窗口；主 SPA 提供翻译入口页、默认站点与打开动作。
- 设置里的更新检查、下载进度、重启；组件下载/卸载。
- `.update_ok` 改为**收到 SPA `app.ready` 且首帧成功后才写**，防止坏 UI 更新被看门狗误判成功。

### P5：SigXor 预览（约 4–6 周）

- 13 类 `ContentKind` 逐个迁移；文件夹预览、预览历史、小窗模式。
- Office 复用 webassets；PDF 用 pdf.js；音视频用 HTML5 + Range；文本/代码用 CodeMirror。
- 删除 7 个 WebView2 宿主与 `WebViewHostPool`、15 个 WPF 预览视图。
- 截图/OCR/取色/语音浮层保持原生；其设置页与结果入口在 SPA。

### P6：收尾与 2.0.0（约 2–3 周）

- 删除旧启动器、21 个工具视图/ViewModel、设置/关于/剪贴板/翻译 WPF 壳、旧主题与控件样式。
- 只在 `DevEnv` 保留宿主基础设施与原生覆盖层。
- 安装器检测 WebView2 Runtime（缺失时给下载入口）；便携版原生错误提示。
- 更新探针、CI、`AGENTS.md`、`website/guide/`、`CHANGELOG.md`、`README.md`。
- 版本升 2.0.0，三处同改。

### 过渡策略

- 开发期加一个内部开关 `--webui`（或 `DEVENV_SHELL=web`）用于新旧壳对照，不对外发布中间版本。
- 新壳里未迁移的工具通过 bridge 调 `legacy.openTool(id)`，打开旧的 `ToolWindowHost`。这些是原生窗口，不新增 WebView，因此“两个 WebView”的上限仍然成立。
- 每个功能迁移完成就删旧实现，维护一份 `docs/feature-inventory.md` 式的对账表；功能全部对齐后直接发 2.0.0，删除旧壳与 `--webui` 开关。
- 因为不做灰度，2.0 前必须用对账表 + 探针 + 实机清单把功能逐项过一遍；`--webui` 开发开关保留到发布前最后一刻，方便出问题时回退对照。

预估：直接 UI 代码约 21,500 行，重写成 Vue 不是逐行翻译，但表格/表单/菜单的交互细节仍需逐页对齐。1 名熟悉 Vue + Element Plus + WPF 的开发者约 4–6 个月；两条线并行约 2.5–3 个月。SigXor 预览是最大变量。

---

## 6. 构建、测试与发布

### 6.1 构建

- `webui/` 独立 npm 工程；`.gitignore` 加 `node_modules`、`dist`。
- `make webui` 执行 `npm ci`（首次）+ `npm run build`；`make build`/`publish`/`package` 先依赖它。
- csproj 用 `EmbeddedResource` 把 `webui/dist/**` 以 `LogicalName="webui/..."` 嵌入；构建前检查 dist 是否存在，缺失时给出明确错误（`SkipWebUiBuild=true` 可跳过）。
- CI 增加 Node 24 + `npm ci` + `npm run build`；缓存 npm。
- 版本号通过 Vite `define` 从根 `VERSION` 注入，保持单一事实来源。
- 单文件发布仍是一个 exe；SPA 资源在首次运行时解压到本地缓存。

### 6.2 测试

| 层次 | 手段 |
|------|------|
| Core / 协议 | xunit：Bridge DTO 序列化、路径校验、错误码、Range 解析 |
| 前端单元 | Vitest：stores、工具函数、组件状态 |
| 前端类型 | `vue-tsc --noEmit` |
| UI 回归 | Playwright + MockTransport，在普通浏览器里跑路由与交互 |
| 宿主集成 | `--webui-check`：加载 SPA、bridge 往返、菜单/路由/DOM 断言、主题切换、console error 捕获、`CapturePreviewAsync` 截图 |
| 旧探针 | 迁移期间保留；最终按功能重写到 SPA |
| 升级 | 从上一版真实安装目录跑一次更新 + 回滚；坏 UI 不写 `.update_ok` |

注意：GDI `CopyFromScreen` 抓不到 WebView2 画面，验证 WebView 内容用 `CoreWebView2.CapturePreviewAsync` 或 `ExecuteScriptAsync` 读 DOM。

### 6.3 性能预算

- 冷启动到首帧 ≤ 1.2 s（当前基线先用 `DEVENV_STARTUP_TRACE=1` 记录）。
- 空闲内存 ≤ 250 MB；预览大文件 ≤ 500 MB。
- 1 万行虚拟表格滚动 ≥ 55 fps。
- Bridge 事件合并；单次请求 payload 上限（大文件分页）。
- WebView 隐藏时不销毁，保证再次唤起即时显示。

### 6.4 安装与运行时

- WebView2 Runtime 从“翻译窗可选依赖”变成“整个应用必需”。NSIS 安装器必须检测，缺失时下载 Evergreen Runtime 或给出明确入口。
- 便携 zip 启动时检测失败，显示原生错误窗口与下载链接，不进入 SPA。
- 更新器逻辑不变；新版启动成功后等 SPA 握手再写 `.update_ok`。

---

## 7. 风险与规避

| 风险 | 影响 | 规避 |
|------|------|------|
| 单窗口失去多工具并排 | 用户习惯变化 | 路由 + KeepAlive + 快速切换；明确取舍 |
| WebView2 Runtime 缺失 | 整个应用打不开 | 安装器强制检测；原生 fallback 窗口 |
| 截图/语音浮层 Vue 化 | 透明/置顶/不抢焦点不可靠 | 保留原生；只把设置与结果放 SPA |
| 两个 WebView 共用 Environment | 进程复用失败或用户数据目录冲突 | P0 验证共享 Environment 与引用计数；必要时翻译窗独立用户数据目录 |
| 大表格/大文件卡顿 | 监控与预览体验下降 | 虚拟滚动、分页、事件节流、Range |
| 拖放拿不到真实路径 | 文件解锁/粉碎、批量重命名体验退化 | 优先原生文件对话框；P0 验证宿主原生 drop，验证不过就明确降级 |
| 快捷键录制在 WebView 里收不到 Win/Alt 组合 | 无法改热键 | 宿主低级钩子录制，Vue 只负责显示 |
| 不可信 HTML/Markdown 调用 bridge | 安全风险 | 沙箱 iframe + origin 校验 + CSP + 路径白名单 |
| JS 异常静默 | 页面空白难排查 | 全局 errorHandler → crash.log；`--webui-check` 捕获 console |
| Node 进入构建链 | 构建环境变重 | 固定 Node 版本、CI 缓存、dist 缺失时明确报错 |
| 旧壳/新壳双实现拖长 | 维护成本翻倍 | 开发期用 `--webui` 对照，每个功能迁移即删旧实现；禁止长期并存 |
| 更新把坏 UI 当成功 | 用户无法使用 | SPA `app.ready` 后才写 `.update_ok` |

---

## 8. 已确认决策

| # | 决策 | 结论 |
|---|------|------|
| 1 | 翻译 | 保留独立 WebView2 窗口，共两个 WebView；保留现有 WPF 外壳与 DOM 填充 |
| 2 | 截图/OCR/取色/语音浮层 | 保留原生顶层窗口；应用页面全部 Vue |
| 3 | 窗口外观 | 使用 Windows 原生标题栏与边框 |
| 4 | 工具窗 | 改为单窗口内路由，不能并排多开 |
| 5 | 发布节奏 | 不灰度，功能对齐后直接发 2.0.0 |
| 6 | 前端技术栈 | Vue 3 + Element Plus + TypeScript + Vite |

P0 仍需用实机验证的技术点（不是产品决策）：

1. 单个 WebView2 在主窗口内加载嵌入 SPA 的冷启动时间与内存。
2. 预览模式复用主窗口时的置顶、几何恢复、`Esc` 行为。
3. 独立翻译窗与主 WebView 共用 Environment 时的进程复用与用户数据目录冲突。
4. `files.local` 的 Range 请求在 PDF、音频、视频上的兼容性。
5. 拖放真实文件路径是否可行；不可行则相关工具降级为原生文件选择。
6. 快捷键录制用宿主低级钩子回传 Vue 的可行性。
7. 单文件发布下嵌入资源指纹解压、WebView2 Runtime 检测、安装器升级。

---

## 9. 建议的下一步

1. 边界已冻结（§8），按“主 SPA + 独立翻译窗 + 原生浮层”开工。
2. 做 P0 spike：单窗口 + 单 WebView2 + Bridge + 嵌入资源 + Element Plus 壳 + 预览模式，先跑通一条端到端链路。
3. 建立 `docs/feature-parity.md` 对账表（旧视图 → 新路由 → bridge 方法 → 状态），按表推进。
4. 从“启动器外壳 + 设置 + 简单工具”开始，先把新壳变成日常可用入口，再迁监控与预览。

---

## 10. P0 落地记录（2026-12-11）

P0 已完成并通过自检，代码仍以开发开关接入，日常入口默认还是旧壳。

### 已落地

| 区域 | 文件 |
|------|------|
| Vue 工程 | `webui/`：Vue 3 + TypeScript + Vite + Pinia + Vue Router（hash）+ Element Plus |
| 前端壳 | `webui/src/layouts/ShellLayout.vue`、`components/chrome/*`、`pages/*` |
| Bridge | `webui/src/bridge/{contracts,transport,rpc,mock}.ts` |
| 宿主窗口 | `DevEnv/WebShell/WebShellWindow.xaml(.cs)`、`WebShellHost.cs` |
| Bridge 服务端 | `DevEnv/WebShell/WebShellBridge.cs`、`WebShellContracts.cs` |
| 资源与文件服务 | `DevEnv/WebShell/WebUiAssets.cs`、`WebResourceServer.cs` |
| 自检 | `DevEnv/WebShell/WebShellProbe.cs`（`--webui-check`） |
| 启动接入 | `App.xaml.cs`：`--webui` / `DEVENV_SHELL=web`，启动路由、退出清理、`.update_ok` 延后 |
| 构建 | `Makefile` 的 `webui` 目标；`DevEnv.csproj` 嵌入 `webui/dist`；CI 增加 Node 构建 |

### 验证结果

```bash
make build
DevEnv\bin\Release\net10.0-windows\燧岚开发盒子.exe --webui-check %TEMP%\webui-check.txt
```

- `--webui-check`：18 项全部 PASS（窗口、WebView2、app.ready、三组菜单、设置页、主题双向、RPC 往返、files.local Range、翻译窗第二个 WebView2、无 JS 未捕获错误、无启动错误）。
- 单文件发布：`make publish` 产出 51.93 MB，发布版 `--webui-check` 18/18 通过。
- 旧壳 `--shortcuts-check`：69 项全部通过；`--windows-check` 49/49；`--sigxor-check` 三组全部通过。
- `make test`：41 个测试全部通过。
- `--webui` 实机启动：`startup.log` 记录 `webui mode` → `webui ready` 约 2.5 s（进程启动到 SPA 握手约 3.7 s），工作集约 500 MB（其中包含 SigXor 语音预加载；P1 再做内存优化）。

### P0 踩到的点

1. **WebView2 的 206 响应必须用限长流**：只设置 `Content-Range` / `Content-Length` 并给 `FileStream` 定位，WebView2 仍会把整个流读完；`files.local` 已改用 `RangeReadStream` 包装。
2. **这个 WebView2 包没有 `ConsoleMessageReceived`**：控制台错误捕获改为 SPA 内的 `window.__devenvErrors` 数组，探针读取该数组。
3. **`SetVirtualHostNameToFolderMapping` 只认真实目录**：沿用 `WebAssets` 的 SHA256 指纹解压模式，缓存到 `%LOCALAPPDATA%\DevEnv\WebShell\WebUI\{hash}`。
4. **Element Plus 先全量引入**：P0 包体约 1.08 MB JS + 380 KB CSS；P1 改按需引入并拆分懒加载。
5. **预览模式、快捷键录制、拖放真实路径、翻译窗关闭/重开的窗口级行为**仍待 P1/P5 实机验证；P0 已验证主 SPA 与翻译窗可同时持有 WebView2、共享 Environment。

### 下一步

1. P1：把菜单栏、工作区工具栏、设置四页签、关于、Toast/确认框全部切到 Vue；快捷键录制改宿主钩子。
2. 建立 `docs/feature-parity.md`，按 21 个工具逐项迁移。
3. P1 同时做内存与冷启动优化：Element Plus 按需、路由懒加载、可选组件延迟加载。

---

## 11. P1 落地记录（2026-12-11）

P1 已完成：设置四页签、宿主快捷键录制、SigXor 服务/模型/组件管理、关于页更新入口都接入了 Vue；旧壳探针保持不变。

### 已落地

| 区域 | 内容 |
|------|------|
| 设置页 | `SettingsPage.vue` + `GeneralTab` / `HotkeysTab` / `VoiceTab` / `ServiceTab`，四页签平铺 |
| 主设置 | 托盘、自启、深色模式、环境目录、语言；`settings.saveGeneral` |
| 文件预览设置 | 备份、启动检查更新、等宽字体、文本字号、Hex 字号、每行字节数；`SigXorHost.GetSettingsSnapshot/ApplySettings` |
| 快捷键 | 主窗口/剪贴板/翻译用宿主 `WH_KEYBOARD_LL` 录制（`HotkeyCaptureService`）；语音/截屏/预览键按原选项保存 |
| 语音与截屏 | 引擎、语言、剪贴板粘贴、自动启动、通知、调试、保存 WAV、长按阈值、输入延迟 |
| 服务与模型 | 语音服务启停；SenseVoice/OCR 模型下载、删除、打开目录、旧版迁移；Office/OCR/语音组件安装、删除、打开目录；进度事件 |
| 关于与帮助 | 检查更新、打开官网/文档/日志目录 |
| 桥接 | `settings.saveHotkeys`、`hotkeys.*`、`sigxor.settings.*`、`sigxor.service.*`、`sigxor.component.*`、`sigxor.model.*`、`update.check`、`shell.openUrl/openLogs` |
| 自检 | `--webui-check` 与新增 `--webui-full-check`（初始化 SigXor，验证真实设置与服务状态） |

### 验证结果

- `make build`：0 警告 0 错误。
- `--webui-check`：20+ 项通过（含四页签渲染、SigXor 设置读取、快捷键录制启动）。
- `--webui-full-check`：27 项通过；用 `SendInput` 注入 `Ctrl+Alt+F10`，验证低级钩子捕获、Vue 输入框更新，且只更新录制中的那一项。
- 旧壳：`--shortcuts-check` 69/69、`--settings-check` 24/24、`--windows-check` 49/49、`--sigxor-check` 35/35 全部通过。
- `make test`：41/41。
- 发布版单文件 `make publish`：52 MB，`--webui-full-check` 全部通过。

### P1 关键实现点

1. **修饰键必须在钩子回调里同步读取**：把按键投递到 UI 线程后再 `GetAsyncKeyState`，快速输入时用户可能已经松开修饰键；`HotkeyCaptureService` 现在在钩子回调里算好 `HotkeyModifiers` 再投递。
2. **录制结果只更新录制中的输入框**：多个 `HotkeyInput` 同时订阅 `hotkeys.captured`，非录制项必须直接忽略，否则三个主热键会被同一次录制全部覆盖。
3. **服务/模型任务后台执行**：组件安装、模型下载、迁移都立即返回，进度与完成走 `sigxor.*.progress/done` 事件，避免 15 秒 RPC 超时。
4. **自检不真正下载模型/组件**：`--webui-full-check` 只读取状态、保存同一份设置、启动/取消录制并注入组合键；不在 CI 环境拉几百 MB 的模型。
5. **保存设置是统一动作**：页面顶部一次调用 `saveGeneral + saveHotkeys + sigxor.settings.save`，两者互不覆盖。

### P1 已知项

- 工作区工具栏动作（开发环境/熔岩环境的添加、刷新、日志目录等）仍是占位，随 P2/P3 迁移。
- Element Plus 仍全量引入（约 1.1 MB JS），P2 再做按需与路由懒加载。
- 主设置 `saveGeneral` 的写注册表副作用不在自检中触发；手工点「保存设置」即可验证。
- 模型/组件的真实下载未在自检中执行，只验证状态读取、按钮路径与保存往返。

---

## 12. P2 落地记录（2026-12-11）

P2 已完成 14 个工具（含文件解锁/粉碎与右键菜单管理）；工具菜单由 `catalog.get` 的 `action=route` 直接进 Vue 路由，未迁移工具继续 `tool.open` 回退旧窗。

### 已迁移工具

| 工具 | 路由 | Bridge |
|------|------|--------|
| JSON 格式化器 | `#/tools/json` | `json.format` |
| 编码工具箱 | `#/tools/codec` | `codec.convert` |
| 正则测试器 | `#/tools/regex` | `regex.test` |
| 文本对比 | `#/tools/text-diff` | `textdiff.compare` |
| 文件哈希 | `#/tools/hash` | `hash.calculate` |
| 颜色工具 | `#/tools/color` | `color.convert` |
| 系统信息 | `#/tools/sysinfo` | `sysinfo.get` |
| 启动项管理 | `#/tools/startup` | `startup.get/add/delete` |
| C 盘清理 | `#/tools/disk-cleaner` | `disk.scan/clean` + `disk.*` 事件 |
| Hosts 编辑器 | `#/tools/hosts` | `hosts.get/save` |
| 批量重命名 | `#/tools/batch-rename` | `batchrename.preview/apply` |
| 图像格式转换 | `#/tools/image` | `image.convert` |
| 文件解锁 / 粉碎 | `#/tools/file-tools` | `filetools.scan/endProcess/shred` + `filetools.*` 事件 |
| 右键菜单管理 | `#/tools/context-menu` | `contextmenu.*` |

公共能力：`dialog.pickFiles/pickFolder/saveFile`、`clipboard.setText`、`app.restartElevated`。

### 实现要点

- 工具页按路由懒加载，Vite 自动拆成独立 chunk；主 bundle 不再无限膨胀。
- `WebShellBridge` 的 `MigratedToolRoutes` / `MigratedSystemToolRoutes` 是唯一迁移清单：加一条即可让菜单进入 SPA，删一条即回退旧窗。
- C 盘清理是异步事件模型：`disk.scan` / `disk.clean` 立即返回，`disk.scan.done` / `disk.progress` / `disk.clean.done` 回报；清理完成后页面自动重新扫描。
- 批量重命名把预览结果整体回传再执行，落盘前服务层会按当前磁盘状态重新校验。
- 哈希文件模式、Hosts、批量重命名、图像转换都走原生文件对话框，不依赖 HTML file input 的路径限制。
- 文件解锁用 Restart Manager 扫描占用进程，结束后重新检测；粉碎用 1/3/7 遍随机覆盖，进度与完成走 `filetools.*` 事件，可取消。
- 右键菜单管理分「已有菜单 / 自定义项 / Win11 菜单」三块；切换与删除会写注册表并重启资源管理器，HKLM 项走提权子进程。

### 验证结果

- `--webui-full-check`：14 个工具页全部渲染；JSON / Base64 / 正则 / 文本对比 / 哈希 / 颜色 / 系统信息 / 启动项 / Hosts / 批量重命名预览与执行 / 文件占用检测 / 文件粉碎 / 右键菜单读取全部通过（64 项 PASS）。
- 旧壳：`--shortcuts-check` 69/69、`--settings-check` 24/24、`--windows-check` 49/49、`--sigxor-check` 35/35。
- `make test`：41/41。
- `make publish`：发布版 `--webui-full-check` 全部通过。

### 待办

- **P3**：开发环境、熔岩 6 页签、网络 / 进程 / 服务 / 端口 / 测速、断网修复、ARP 防护。
- Element Plus 仍全量引入；P3 再按需拆分。
- 批量重命名 / 图像转换的拖放路径未做，统一走文件对话框；如需要再补原生 drop。

---

## 13. P3 / P4 落地记录（2026-12-11）

P3 完成监控、开发环境与熔岩环境；P4 完成剪贴板路由。至此 21 个工具全部有 Vue 页面，主窗口只剩 SigXor 预览与旧界面清理。

### P3 已迁移

| 区域 | 内容 | Bridge |
|------|------|--------|
| 进程监控 | 搜索、排序、暂停刷新、结束进程/树、定位目录 | `process.snapshot/kill/openFolder` |
| 服务监控 | 状态过滤、排序、启停/重启/暂停/继续、启动类型、详情抽屉 | `service.*` |
| 网络监控 / 端口 / 测速 | 三页签：按进程流量、端口表与详情、Cloudflare 测速 | `network.*` |
| 开发环境 | 服务表格、启停、日志弹窗、增删改、日志目录 | `devenv.*` |
| 熔岩环境 | 服务、软件目录、下载、镜像、扫描、数据目录 | `lava.*` |
| 断网修复 | 一键诊断、健康度、检查项修复、适配器、历史 | `netrepair.*` + 事件 |
| ARP 防护 | 监控开关、设置、设备/绑定/事件、绑定网关与局域网扫描 | `arp.*` |

### P4 已迁移

- 剪贴板改为 `#/clipboard`：搜索、类型过滤、文本/图片详情、复制、删除、按时间清空、导出。
- Web 模式下快捷键 / 托盘 / bridge 的剪贴板入口直接打开 SPA 路由；旧 `ClipboardWindow` 仅旧壳使用。
- 翻译窗继续保留独立 WebView2，不进入单页。

### 验证结果

- `--webui-full-check`：88 项 PASS，覆盖 21 个工具页、开发/熔岩工作区、剪贴板、监控快照、断网适配器/历史与 ARP 状态。
- 旧壳：`--shortcuts-check` 69/69、`--settings-check` 24/24、`--windows-check` 49/49、`--sigxor-check` 35/35。
- `make test`：41/41。
- 单文件发布与发布版完整自检待收尾复跑。

### 待办（P5 / P6）

- **P5**：SigXor 文件预览迁移到 SPA。建议先做 Text/Code、Image/SVG、PDF、Audio/Video、Markdown、CSV、Folder，再做 Office/Archive/Font/Hex/WebPage；预览模式复用主窗口，空格预览改由宿主路由。
- **P6**：删除旧 WPF 启动器、21 个工具视图/ViewModel、旧设置/关于/剪贴板/翻译壳与主题控件样式；安装器检测 WebView2 Runtime；CI、探针、文档、2.0.0。
- Element Plus 仍全量引入；P6 前再做按需与主 bundle 拆分。

---

## 14. P5 落地记录（2026-12-11）

文件预览已接入单页壳：空格预览、托盘 / 命令行 / 单例转发的文件路径都经 `ShellPreviewService` → `WebShellHost.ShowPreview` 复用主窗口进入 `#/preview`；主窗口保存并恢复原几何与置顶状态。

### 已支持类型

| 类型 | 实现 |
|------|------|
| Text / Code | 源码 `<pre>` + textarea 编辑，原子保存并保留原编码 / BOM，5 MB 上限 |
| Markdown | 默认源码；按需 Markdig 渲染（`preview.markdown`，`DisableHtml`） |
| WebPage | 源码 + 沙箱 iframe（`files.local`） |
| Csv | Vue 表格，最多 500 行 / 80 列 |
| Image / Svg | `<img>` + `files.local`，滚轮缩放 / 拖动 / 适应窗口 |
| Audio / Video | HTML5 + `files.local` Range |
| Pdf | iframe 内置 PDF 查看器 |
| Font | `@font-face` + 样例文本 |
| Archive | ZIP / TAR / TAR.GZ 列目录；7z / rar 给提示 |
| Binary | 64 KB 十六进制视图，未截断文件可编辑并原子保存 |
| Folder | Vue 列表导航，后退 / 前进 / 上级，双击进入 / 打开文件 |
| Office Document | Vue 组件 `@vue-office/docx` / `excel` / `pptx`，字节经 `files.local` |

### 宿主接线

- `ShellPreviewService` 在 web 模式识别 `WebShellHost.IsPreviewVisible`，空格 / Esc 切换与 Explorer 选中项判断继续生效；`ClosePreview` 调 `WebShellHost.ClosePreview`。
- 主窗口 `ShowPreview` 保存原几何 / 置顶 / 可见性，置顶居中显示；`ExitPreviewMode` 恢复并通知 SPA 返回。
- Bridge：`preview.current`、`preview.load`、`preview.close`、`preview.openLegacy`；事件 `preview.open` / `preview.closed`。
- 文件通过 `files.local` 授权路径读取；未授权路径不能访问。

### 验证结果

- `--webui-full-check`：104 项 PASS，包含文本预览进入 / 内容 / 保存 / 关闭恢复、Office 组件实际渲染，以及 Text / Image / CSV / Binary / Archive / Pdf / Svg / Audio / Font / Office / Folder 的类型识别与文件 URL。
- 旧壳：`--shortcuts-check` 69/69、`--settings-check` 24/24、`--windows-check` 49/49、`--sigxor-check` 35/35。
- `make test`：41/41。
- 发布版单文件 55.6 MB，`--webui-full-check` 104 项 PASS。

### P5 已知项

- Office、Markdown 渲染、文本 / Hex 编辑、图片缩放、文件夹历史与小窗模式已补齐；CodeMirror 语法高亮尚未接入，文本编辑目前用 textarea。
- 空格预览的 Explorer 选中项与单窗口预览模式的切换已接好，但“预览覆盖层”不再是无边框浮窗，而是带原生标题栏的主窗口。
- 旧 `office-preview.html` / `office-preview.js` 仅供旧 WPF 预览回退，不再被 SPA 使用；删除旧 WPF 预览视图时一并删除。
- P6：删除旧 WPF 预览视图 / 宿主池、旧启动器与工具视图；安装器检测 WebView2 Runtime；切换默认入口并发 2.0.0。

---

## 15. P6 第一步（2026-12-11）

- 默认入口已切到 Vue 单页壳；`--legacy-shell` / `DEVENV_SHELL=legacy` 回退旧 WPF 壳，`--webui` / `web` 仍可显式强制。
- WebView2 缺失时，`WebShellWindow` 的原生错误面板提供「安装 WebView2」按钮；NSIS 安装器在 `.onInit` 检测 WebView2 Runtime，缺失时提示并打开下载页，安装继续。
- Office 文档已改为 SPA 内的 `@vue-office` 组件，Markdown 渲染、文本 / Hex 编辑、图片缩放、文件夹历史与小窗模式也已补齐。
- 2.0.0 版本号与旧 UI 删除在最终发版批次完成。

---

## 16. P6 完成（2026-12-11）

- 删除旧 WPF 启动器（`ShortcutsWindow` / `ShortcutWindowHost` / `MainWindow`）、21 个工具视图与 ViewModel、`ToolWindowHost` / `ToolWindow`、旧设置 / 关于 / 剪贴板壳、`ViewFactory` 与对应探针。
- `DevEnv/Windows` 只保留 `TranslatorWindow` 与提权用的 `HostsEditWindow`；`DevEnv/Views` 只保留 `HostsEditorView`；`DevEnv/ViewModels` 清空。
- 工具目录抽到 `DevEnv/Infrastructure/ToolCatalog.cs`，bridge 的 `catalog.get` / `tool.open` / `RouteForStartPage` 不再依赖启动器 ViewModel。
- `--legacy-shell` / `DEVENV_SHELL=legacy` 不再回退；旧探针参数只写“请使用 `--webui-full-check`”的报告后退出。
- 保留旧 WPF 文件预览（`ShellPreviewWindow` + 预览视图 / 宿主池）只作为不支持格式的回退；`--sigxor-check` 继续覆盖原生浮层与预览回退。
- 验证：`--webui-full-check` 104 项 PASS、`--webui-check` PASS、`--sigxor-check` 全部通过、`make test` 41/41、`make build` 0 警告。
