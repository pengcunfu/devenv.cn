# Vue 壳功能对账（P0–P6 已落地）

> 每迁移一个功能就更新一行：旧实现 → 新路由 → Bridge 方法 → 状态。
> 状态：`P0 壳`（仅路由/占位）、`P1`…`P6`、`已迁移`、`保留原生`。
> P6 已删除旧 WPF 启动器、工具视图 / ViewModel、设置 / 关于 / 剪贴板壳与旧探针；`DevEnv/Windows` 只剩翻译窗与提权 Hosts 编辑器，`DevEnv/Views` 只剩 `HostsEditorView`。

## 外壳与基础设施

| 功能 | 旧实现 | 新实现 | 状态 |
|------|--------|--------|------|
| 主窗口 / 标题栏 | `ShortcutsWindow`（已删除） | `WebShellWindow` + 单 WebView2 | P6 已迁移 |
| 顶部菜单栏 | `ShortcutsWindow` 菜单（已删除） | `MenuBar.vue` + `catalog.get` | P6 已迁移 |
| 工作区工具栏 | `ShortcutsWindow` 工具栏（已删除） | `WorkspaceToolbar.vue` | P3 已迁移 |
| 状态栏 | `ShortcutsWindow` 底栏（已删除） | `StatusBar.vue` | P6 已迁移 |
| 设置（四页签） | `SettingsWindow`（已删除） | `SettingsPage.vue` + General/Hotkeys/Voice/Service | P6 已迁移 |
| SigXor 设置 / 服务与模型 | 旧设置四页签（已删除） | `sigxor.settings.*` / `sigxor.service.*` / `sigxor.component.*` / `sigxor.model.*` | P6 已迁移 |
| 关于与帮助 | `AboutHelpWindow`（已删除） | `AboutPage.vue` + `update.check` | P6 已迁移 |
| Toast / 确认 / 输入 | 原生对话框（已删除） | Element Plus `ElMessage` / `ElMessageBox` | P6 已迁移 |
| 全局热键 | `GlobalHotkeys` | 原生保留 | 保留原生 |
| 托盘 | `TrayIconHost` | 原生保留 | 保留原生 |
| 单实例 / 二次启动 | `SingleInstance` | 原生保留 | 保留原生 |
| Win 键收起 | `WinKeyDismissHook` | 原生保留，WebShell 已接 | P6 已迁移 |
| 快捷键录制 | `HotkeyRecorderBox`（已删除） | `HotkeyCaptureService` 宿主钩子 + `HotkeyInput.vue` | P6 已迁移 |
| 更新器 | `UpdateService` | 原生保留；`.update_ok` 等 SPA ready；关于页可检查更新 | P6 已迁移 |
| 文件对话框 | `HostCallbacks.Pick*` | 原生保留，经 bridge | 保留原生 |
| 开机自启 | `AutostartHelper` | 原生保留 | 保留原生 |

## 工作区

| 功能 | 旧实现 | 新路由 | Bridge 方法 | 状态 |
|------|--------|--------|-------------|------|
| 开发环境 | `DevEnvView` | `#/devenv` | `devenv.*` | P3 已迁移 |
| 熔岩环境 | `LavaView`（6 页签） | `#/lava` | `lava.*` | P3 已迁移 |

## 工具（21 个）

| 工具 | 旧实现 | 新路由 | Bridge 方法 | 状态 |
|------|--------|--------|-------------|------|
| 网络监控 | `ToolWindowHost: network` | `#/tools/network` | `network.snapshot` | P3 已迁移 |
| 进程监控 | `processes` | `#/tools/processes` | `process.snapshot/kill` | P3 已迁移 |
| 服务监控 | `services` | `#/tools/services` | `service.*` | P3 已迁移 |
| 端口管理 | `ports` | `#/tools/ports` | `network.ports/killPort` | P3 已迁移 |
| 网络测速 | `speed` | `#/tools/speed` | `network.speed*` | P3 已迁移 |
| 断网修复 | `net-repair` | `#/tools/net-repair` | `netrepair.*` | P3 已迁移 |
| ARP 防护 | `arp-guard` | `#/tools/arp-guard` | `arp.*` | P3 已迁移 |
| JSON | `json` | `#/tools/json` | `json.format` | P2 已迁移 |
| 编码工具箱 | `codec` | `#/tools/codec` | `codec.convert` | P2 已迁移 |
| 正则测试 | `regex` | `#/tools/regex` | `regex.test` | P2 已迁移 |
| 文本对比 | `text-diff` | `#/tools/text-diff` | `textdiff.compare` | P2 已迁移 |
| 哈希 | `hash` | `#/tools/hash` | `hash.calculate` | P2 已迁移 |
| 批量重命名 | `batch-rename` | `#/tools/batch-rename` | `batchrename.preview/apply` | P2 已迁移 |
| 颜色工具 | `color` | `#/tools/color` | `color.convert` | P2 已迁移 |
| 图像转换 | `image` | `#/tools/image` | `image.convert` | P2 已迁移 |
| 文件解锁 / 粉碎 | `file-tools` | `#/tools/file-tools` | `filetools.scan/endProcess/shred` | P2 已迁移 |
| Hosts | `hosts` | `#/tools/hosts` | `hosts.get/save` | P2 已迁移 |
| 启动项 | `startup` | `#/tools/startup` | `startup.get/add/delete` | P2 已迁移 |
| 右键菜单 | `context-menu` | `#/tools/context-menu` | `contextmenu.*` | P2 已迁移 |
| C 盘清理 | `disk-cleaner` | `#/tools/disk-cleaner` | `disk.scan/clean` | P2 已迁移 |
| 系统信息 | `sysinfo` | `#/tools/sysinfo` | `sysinfo.get` | P2 已迁移 |

## 窗口入口

| 功能 | 旧实现 | 新实现 | 状态 |
|------|--------|--------|------|
| 熔岩翻译 | `TranslatorWindow`（已删除） | 主 WebView2 内加载翻译站 + 注入浮动条 | P6 已迁移 |
| 熔岩剪贴板 | `ClipboardWindow`（已删除） | `#/clipboard` | P6 已迁移 |
| 文件快速预览 | `ShellPreviewWindow`（仅不支持格式回退） | `#/preview` | P5 已迁移 |
| 截图 / OCR / 取色 | SigXor 原生浮层 | 保留原生 | 保留原生 |
| 语音输入 | 原生浮层 + 模型 | 保留原生；设置进 SPA | 保留原生 |
| WxMedia 四件套 | `BundledTools`（已删除） | `#/tools/wx-image` / `wx-music` / `wx-video` / `wx-note`，C# + WebView | 已迁移 |
| WiFi 密码查看器 | 独立 C++ exe（已删除） | `#/tools/wifi-password`，C# netsh 扫描 + Vue 表格 | 已迁移 |

## 预览（13 类 + 文件夹）

| 类型 | 新实现 | 状态 |
|------|--------|------|
| Text / Code | 源码 `<pre>` + textarea 编辑，原子保存并保留原编码 / BOM | P5 已迁移 |
| Hex | 64 KB 十六进制视图；未截断文件可编辑并原子保存 | P5 已迁移 |
| Image | `<img>` + `files.local`，滚轮缩放 / 拖动 / 适应窗口 | P5 已迁移 |
| Svg | `<img>` + `files.local` | P5 已迁移 |
| Archive | ZIP/TAR/TAR.GZ 列目录，7z/rar 提示 | P5 已迁移 |
| Csv | Vue 表格（最多 500 行 / 80 列） | P5 已迁移 |
| Font | `@font-face` + 样例文本 | P5 已迁移 |
| Document | Vue 组件 `@vue-office/docx` / `excel` / `pptx`，字节经 `files.local` | P5 已迁移 |
| Markdown | 默认源码；按需 Markdig 渲染（`preview.markdown`，原始 HTML 已转义） | P5 已迁移 |
| WebPage | 源码 + 沙箱 iframe | P5 已迁移 |
| Audio / Video | HTML5 + `files.local` Range | P5 已迁移 |
| Pdf | iframe 内置 PDF 查看器 | P5 已迁移 |
| Binary | 64 KB 十六进制视图，未截断可编辑 | P5 已迁移 |
| Folder | Vue 列表导航，后退 / 前进 / 上级，双击进入 / 打开文件 | P5 已迁移 |

预览沿用主窗口的原生标题栏；标题栏「小窗」保存当前几何后置顶缩到鼠标所在屏右上角，点「还原」恢复。文件队列用 `←` / `→` 与标题栏箭头切换，文件夹内另有后退 / 前进 / 上级。文本、Markdown 源码与 Hex 可直接编辑，保存走 `AtomicFile` 并保留原编码 / BOM。
