# Qt 迁移规划：.NET WPF → Qt 6 / C++

> 状态：**已搁置** · 2026-12-11 决定不迁移 Qt，改为优化现有 .NET 实现；本文件仅作备选方案记录。
>
> 目标：**入口先换成 C++/Qt，主页（启动器）先迁到 Qt，.NET 以独立后台进程保留**；之后按工具逐个移植，最后彻底移除 .NET。迁移期间不追求"一次换完"，但要求每一步都能独立发版、可回退。

---

## 0. 结论先行

1. **过渡架构采用双进程**：`燧岚开发盒子.exe`（Qt 6 外壳）作为唯一入口，启动并托管 `DevEnv.Backend.exe`（现有 .NET 10 WPF 宿主，以 `--backend` 模式运行）。两者用本机命名管道 + JSON-RPC 通信。
2. **不做 WPF 窗口嵌入 Qt**，也不做 hostfxr 进程内托管。WPF 与 Qt 各自持有顶层窗口，跨进程只传"打开什么、显示什么"这类命令，边界清晰，后续删除 .NET 时不需要拆接线。
3. **主页分两步**：第一步 Qt 复刻启动器的窗口骨架、菜单栏与工具目录；开发环境 / 熔岩环境这两块 WPF 内容在过渡期先用旧的 .NET 工具窗打开，第二步再在 Qt 里重做。
4. **托盘、全局热键、开机自启、单实例、更新器**是"入口级"基础设施，必须尽早从 .NET 搬到 Qt；其中托盘与热键可以放到第二阶段，但接口在第一天就要留好。
5. 最终形态里不保留 WPF，也不保留 .NET 运行时依赖；OCR / 语音 / Office 解析这类重组件要么用原生库重做，要么以独立原生组件进程存在。

---

## 1. 现状盘点

### 1.1 代码规模

| 区域 | 文件数 | 行数（约） | 迁移难度 |
|------|-------:|-----------:|----------|
| `DevEnv/`（WPF 宿主） | 303 | 34,000 | 高，界面与系统集成都在这里 |
| `DevEnv.Core/`（服务层） | 190 | 25,700 | 中高，纯业务可逐模块移植 |
| 其中 `SigXor`（预览 / 语音 / OCR / 截图） | 156 | 16,700 | 最高，外部依赖多 |
| 其余 Core 模块 | — | 约 9,000 | 中，多数是 Win32 / 文件 / 网络逻辑 |

结论：这是一次**重写级迁移**，不是包一层壳。双进程方案的价值是让"主页先换"和"功能逐个换"可以并行推进。

### 1.2 入口级基础设施（必须先迁或先接管）

| 能力 | 现状位置 | 迁移策略 |
|------|----------|----------|
| 单实例 / 二次启动唤醒 | `DevEnv/Infrastructure/SingleInstance.cs` | 第一阶段迁到 Qt；后端 `--backend` 模式下完全跳过 |
| 托盘 | `TrayIconHost`（WinForms NotifyIcon） | 第一阶段暂留 .NET，事件经 Bridge 转发给 Qt；第二阶段迁到 Qt |
| 全局热键（显示窗口 / 剪贴板 / 翻译） | `GlobalHotkeys`（RegisterHotKey） | 第二阶段迁到 Qt；设置页仍在 .NET，保存后通过事件通知 Qt 重新注册 |
| SigXor 低级键盘钩子（预览 / 语音） | `GlobalHotkeyService` + `GlobalHotkeyRouter` | 跟随 SigXor 留在 .NET，最后迁 |
| 开机自启 | `AutostartHelper`（HKCU Run） | 第一阶段必须修正路径（见风险），第二阶段迁到 Qt |
| 更新 | `UpdateService` + `Updater` | 过渡期继续由 .NET 执行，但必须支持"安装根目录"参数；第四阶段改为独立 C++ `updater.exe` |
| 提权子进程 | `--context-menu-apply` / `--network-repair-apply` / `--arp-guard-apply` / `--edit-hosts` | 先由 Qt 把参数转给后端；后续随对应工具迁移 |
| 自检探针 | `--shortcuts-check` 等十余个开关 | Qt 识别后转发给后端并透传退出码 |
| 文件关联 / 二次启动带文件 | 命名管道 `FilePipe` → 空格预览 | Qt 接管单实例后经 Bridge `preview.open` 转发 |

### 1.3 两个已验证的有利条件

- `Updater.CopyPayload` **递归复制**整个暂存目录，`ExtractZipSafe` 支持嵌套条目。旧版 .NET 更新器可以直接把新版的"文件夹布局"覆盖到安装目录，**老用户升级到 Qt 版不需要额外桥接版本**。
- 更新器是先把自己改名成 `.bak`、再复制载荷、再启动新 exe，所以新 exe 可以是 Qt 程序；新程序只要在启动成功后写 `.update_ok`，看门狗就能正常确认。

---

## 2. 过渡架构

```
用户双击 / 开机自启 / 文件关联
              │
              ▼
燧岚开发盒子.exe            【Qt 6 / C++，唯一入口，安装根目录】
  ├─ 单实例、托盘、全局热键、开机自启（第二阶段起全部在这里）
  ├─ 启动器窗口（主页：菜单栏 + 工具目录 + 开发/熔岩工作区）
  ├─ Bridge 客户端（QLocalSocket，JSON-RPC）
  ├─ QProcess + Job Object 托管后端进程
  └─ 更新流程：下载 / 校验 / 启动更新器 / 写 .update_ok
              │  本机命名管道（当前用户 ACL + 会话随机 token）
              ▼
runtime\DevEnv.Backend.exe   【.NET 10 WPF，--backend 模式】
  ├─ CoreServices（现有业务层原样保留）
  ├─ 未迁移窗口：工具窗、翻译、剪贴板、设置、关于、SigXor
  ├─ 托盘 / 热键 / 自启（第一阶段暂留，第二阶段移除）
  └─ Bridge 服务端（后台线程收消息，Dispatcher 回 UI 线程）
```

### 生命周期约定

1. **只有 Qt 持有单实例互斥体**；后端是子进程，不参与单实例判断。
2. Qt 创建 Job Object（`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`）并绑定后端，Qt 崩溃时后端随之退出，不会留下孤儿托盘。
3. 正常退出：Qt 调 `app.quit` → 后端关闭所有窗口并退出 → Qt 等待 3 秒 → 未退出则 `TerminateProcess`。
4. 后端崩溃：Qt 自动重启，最多 3 次（指数退避）；仍失败则显示"后台服务异常"窗口并提供日志路径，主页进入只读降级状态。
5. **不要出现两个写入者**：过渡期 `data.json` 只由 .NET 写；Qt 的窗口几何、上次工作区等写自己的 `shell/ui.json`。

---

## 3. 关键技术决策

| 决策 | 建议 | 理由 | 备选与代价 |
|------|------|------|-----------|
| Qt UI 技术 | **Qt Widgets**（QSS + 自定义 delegate + QPropertyAnimation） | 桌面工具、原生菜单、托盘、Win32 互操作最直接；无 QML 运行时；团队排障简单 | Qt Quick 视觉动画更强，但菜单 / 托盘 / 原生集成要绕，且两套渲染栈 |
| 互操作方式 | **独立进程 + 命名管道 JSON-RPC** | 崩溃隔离；两个 UI 消息循环互不干扰；删除某个 .NET 功能时只删 RPC 方法 | hostfxr 进程内托管：单进程但复杂度、崩溃耦合、调试成本都高 |
| WPF 窗口嵌入 | **不做** | WPF HWND 重父到 Qt 的焦点 / DPI / 激活 / 菜单问题多，收益只是"看起来像一体" | `QWindow::fromWinId` + `SetParent`，仅作为最后手段 |
| 主页内容区 | 第一阶段用旧 .NET 工具窗承接开发 / 熔岩环境，第二阶段 Qt 重做 | 不阻塞"主页先换"；功能不丢 | 直接在 Qt 重做核心页会拖慢第一个版本 |
| Qt 部署 | **动态链接 + 文件夹发布**（windeployqt） | LGPL 合规；增量更新简单；可替换 Qt DLL | 单文件打包更快但维护差、LGPL 处理麻烦 |
| Qt 版本 / 编译器 | **Qt 6.8 LTS + MSVC 2022 x64 + CMake 3.27+** | 稳定、长期支持、与 Win32 集成成熟 | MinGW 与现有 C++ 小工具链一致，但与 .NET / MSVC 生态割裂 |
| 更新器 | 过渡期沿用 .NET 更新器（加 `--install-root`），第四阶段换独立 C++ `updater.exe` | 不阻塞主页迁移；独立更新器最终不受两个 UI 生命周期影响 | 立刻重写会拉长 P0/P1 |
| 数据写入 | 过渡期 **.NET 单写**，Qt 只读或经 RPC 写 | 避免两进程同时改 `data.json` 造成丢配置 | Qt 直接读写，需要文件锁 + 合并逻辑，风险大 |

---

## 4. 目录与发布产物

### 4.1 仓库目录

```
qt/                              C++ / Qt 工程（CMake，独立于 DevEnv.sln）
  CMakeLists.txt
  CMakePresets.json
  shell/                         main.cpp、进程托管、单实例、启动顺序
  bridge/                        协议编解码、QLocalSocket 客户端
  platform/win32/                托盘、热键、自启、前台激活、DPI、Job Object
  ui/launcher/                   启动器窗口、菜单构建、主题、工具目录
  core/                          逐步积累的 C++ 业务层（对应 DevEnv.Core 的移植目标）
  resources/                     qss、图标、rc
  tests/                         Qt Test / Catch2
  README.md                      本机构建步骤（Qt 安装、CMAKE_PREFIX_PATH）
DevEnv/                          过渡期保留，作为后端
DevEnv.Core/                     过渡期保留
DevEnv.Tests/                    过渡期保留
```

### 4.2 安装目录（发布物）

```
燧岚开发盒子.exe                   Qt 外壳（CMake 产物先叫 DevEnvShell.exe，打包时改名）
Qt6Core.dll / Qt6Gui.dll / Qt6Widgets.dll / Qt6Network.dll ...
platforms\qwindows.dll
imageformats\...
styles\...
runtime\
  DevEnv.Backend.exe              .NET 单文件发布（AssemblyName 用 -p:AssemblyName=DevEnv.Backend）
  NOTICE
NOTICE
LICENSE
```

- **exe 名称**：CMake 目标建议输出 `DevEnvShell.exe`，由 `package-release.ps1` 改名为 `燧岚开发盒子.exe`，避免 CMake / MSVC / NSIS 在中文目标名上的编码坑；开发时直接运行 `DevEnvShell.exe`。
- **任务栏分组**：Qt 与后端都调用 `SetCurrentProcessExplicitAppUserModelID("Suilan.DevEnv")`，否则两个进程会在任务栏分成两组图标。
- **体积**：Qt 动态部署约 25–35 MB，.NET 框架依赖单文件约 10–50 MB，zip 总体会比现在明显变大。这是过渡期成本，最终移除 .NET 后会回落。
- **License**：Qt LGPLv3 动态链接即可满足；随包附 `LICENSE.LGPL3` 与 Qt 版权声明，并在 `NOTICE` 增加条目。不要静态链接 Qt。

### 4.3 构建入口

```bash
make qt-build      # cmake --build（需要 Qt 6.8 + MSVC 2022）
make qt-run        # 构建并启动 Qt 外壳（后端自动拉起）
make build         # 过渡期仍可单独构建 .NET（后端 / 旧界面）
make package       # 同时产出 Qt 外壳 + runtime/ + zip + NSIS
```

`Makefile` 保持纯 ASCII；Qt 路径、中文说明写进 `qt/README.md` 或 PowerShell 脚本。

---

## 5. Bridge 协议 v1（草案）

传输：`QLocalServer`（Windows 下即命名管道）+ 换行分隔的 UTF-8 JSON。
管道名：`FNSoftware.DevEnv.Bridge.<随机后缀>`，后缀由 Qt 每次启动生成；`hello` 必须携带同样的随机 token。后端以 `--backend --bridge <name> --token <token> --install-root <dir>` 启动。

### 方法（Qt → 后端）

| 方法 | 参数 | 说明 |
|------|------|------|
| `hello` | `protocol`, `shellVersion`, `token`, `pid` | 握手，返回后端版本与能力列表 |
| `catalog.get` | — | 返回系统工具 / 内置工具 / 实用工具的分组、ID、标题、字形、底色、图标 |
| `tool.open` | `id`, `args?` | 打开已注册的工具窗 |
| `settings.open` | `page`, `geometry?` | 打开设置对话框，可传入启动器几何以对齐大小位置 |
| `about.open` | — | 关于与帮助 |
| `preview.open` | `paths[]` | 文件快速预览（文件关联 / 二次启动） |
| `update.check` / `update.apply` | — | 过渡期由后端执行 |
| `hotkeys.get` | — | 读取当前三大热键绑定 |
| `app.ping` / `app.quit` | — | 健康检查 / 优雅退出 |

### 事件（后端 → Qt）

| 事件 | 说明 |
|------|------|
| `backend.ready` | 服务初始化完成，可以接命令 |
| `shell.show` / `shell.toggle` | 托盘单击、热键、二次启动要求显示主页 |
| `tool.activate` | 工具已打开，需要前置 |
| `hotkeys.changed` | 设置页保存了新热键，Qt 重新 RegisterHotKey |
| `hotkey.capture` | 快捷键录制开始 / 结束，Qt 期间挂起自己的热键 |
| `notify` | 托盘气泡 / 通知文案 |
| `update.status` | 下载进度、可更新、错误 |

### 约定

- 每个请求带 `id`，响应 `{id, result}` 或 `{id, error:{code,message}}`；超时 5 秒（更新、下载类单独放宽）。
- 协议带版本号，Qt 与后端不一致时拒绝启动并提示升级（避免半新半旧）。
- 所有窗口打开命令由 Qt 先 `AllowSetForegroundWindow(backendPid)`，否则后端弹的窗口抢不到前台。
- `catalog.get` 的结果由后端落盘一份 `%LOCALAPPDATA%\DevEnv\shell\catalog.json` 快照，Qt 启动时先读快照立即出界面，连上后再刷新；图标按哈希缓存在 `shell\icons\`。

---

## 6. 数据与配置归属

| 数据 | 过渡期归属 | 说明 |
|------|-----------|------|
| `文档\FNSoftware\DevEnv\data.json` | .NET 单写 | Qt 通过 `catalog.get` / `hotkeys.get` 读取，不直接写 |
| `shell\ui.json` | Qt | 窗口几何、上次工作区、菜单展开状态等纯外壳状态 |
| `shell\catalog.json` | 后端生成，Qt 只读 | 工具目录快照，避免启动依赖后端 |
| `shell\icons\` | Qt 缓存 | 从后端取图标并缓存 |
| `logs\` | 各自写 | Qt 写 `shell-*.log`，后端继续写 `crash.log` |
| SigXor 数据 | 不变 | `文档\FNSoftware\SigXor` 保持原位 |

迁移某个功能时，连同它的配置键一起迁：先读旧值，写新结构，保留只读兼容，至少跨两个版本再删旧键。

---

## 7. 分阶段路线图

> 估算按 1 名熟悉 C++/Qt 的开发者全职计算；实际会更长。每个阶段都要能独立发版。

### P0：骨架与双进程打通（约 3–5 天）

**做什么**

1. 建 `qt/`：CMake + CMakePresets，Qt 6.8 MSVC x64，`/utf-8`、`/W4`，版本号从根 `VERSION` 用 `configure_file` 生成，不新增第四处版本来源。
2. `shell/main.cpp`：QApplication、日志、参数解析、单实例、QProcess 启动 `runtime\DevEnv.Backend.exe --backend ...`、Job Object、优雅退出。
3. 技术验证（spike）：确认 `QLocalServer` 能被 .NET `NamedPipeClientStream` 连上；确认 `RegisterHotKey` / 托盘单击在 Qt 侧行为；确认 CMake 产物可被 NSIS 打包。
4. .NET 侧加 `--backend` 分支：初始化 `CoreServices`，启动 Bridge 服务端（先只实现 `hello` / `app.quit`），**不创建托盘、不注册热键、不预热启动器、不显示任何窗口**。
5. 打包改造：`package-release.ps1` 产出文件夹布局；便携 zip 递归打包；`installer.nsi` 改为 `File /r`；`stop-app.ps1` 同时结束外壳与后端。
6. CI：Windows runner 安装 Qt + NSIS，构建 .NET 后端与 Qt 外壳。

**验收**

- 双击 Qt 外壳能拉起后端，握手成功，关闭外壳后后端退出，无残留进程 / 托盘。
- 旧版 .NET 界面仍可通过 `dotnet run` 正常启动（保留回退与对照能力）。
- `make qt-build` / `make build` / `make package` 均可复现。

### P1：Qt 主页上线（约 8–12 天）

**做什么**

1. Bridge v1 完整实现：请求关联、超时、错误码、事件、重连、协议版本校验、管道 ACL。
2. 后端 `--backend` 模式完善：
   - 跳过单实例、跳过启动器预热；
   - 托盘与热键暂留 .NET，但托盘单击 / 热键 / 二次启动改为发 `shell.show` 事件；
   - `AutostartHelper` 在 backend 模式下必须写安装根目录的 Qt exe，不能写 `runtime\DevEnv.Backend.exe`；
   - `UpdateService` 增加 `--install-root`，`.update_ok` 改由 Qt 写；
   - 探针参数原样执行并透传退出码。
3. Qt 启动器：
   - 原生窗口边框、跟随 Windows 应用模式的浅 / 深配色、鼠标所在屏居中、`Esc` 收起、`F5` 刷新；
   - 顶部菜单栏「系统工具 / 内置工具 / 实用工具 / 设置 / 帮助」，数据来自 `catalog.get`；
   - 工作区工具栏「开发环境 / 熔岩环境」；
   - 开发 / 熔岩内容暂时通过 RPC 打开旧的 .NET 工具窗，主页显示明确的"旧版窗口"入口；
   - 设置 / 关于 / 更新继续用 .NET 窗口，传入启动器几何；
   - 开始菜单互斥（`ShellStartMenu` + Win 键钩子）这一阶段就要迁到 Qt，否则唤起体验倒退。
4. 二次启动与文件关联：Qt 单实例转发参数，经 `preview.open` 交给后端。
5. 自检：新增 `--shell-check`，验证窗口加载、菜单分类完整、Bridge 往返、无 Qt 断言；关键协议用 C# / C++ 共用的 golden JSON 测试。

**验收**

- 日常使用默认走 Qt 主页，所有菜单项都能打开现有工具。
- 托盘单击 / `Ctrl+Alt+D` / 二次启动都能唤起 Qt 主页。
- 从 1.3.x 用自带更新器升级到本版本，重启后主页是 Qt，`.update_ok` 正常写入。
- 旧版启动器代码仍保留，可通过 `--legacy-shell`（仅开发 / 应急）运行。

### P2：基础设施迁到 Qt（约 5–8 天）

**做什么**

1. 托盘迁到 Qt：单击显示主页、右键菜单（翻译 / 剪贴板 / 文件预览 / 区域截图 / 退出）、气泡通知。
2. 三大全局热键迁到 Qt；设置页保存时经 `hotkeys.changed` 让 Qt 重新注册；录制期间用 `hotkey.capture` 双向挂起。
3. 开机自启、单实例、前台激活、DPI / 窗口几何全部由 Qt 负责；后端删除对应启动逻辑。
4. 工具目录定义（`BuiltinToolDefinitions` / `UtilityToolDefinitions` / 系统工具分类）迁到 C++，加一个"ID 集合与 .NET 一致"的漂移测试；后端只保留按 ID 打开工具。
5. 删除 .NET 启动器（`ShortcutsWindow` 及其 ViewModel / 菜单构建）与旧预热逻辑。

**验收**

- 正常启动路径不再经过 .NET 的托盘 / 热键 / 自启 / 启动器代码。
- 冷启动主页可见时间不慢于现有版本（目标 ≤ 800 ms，后端可并行加载）。
- 快捷键录制、冲突提示、开始菜单互斥均无回归。

### P3：简单工具逐个移植（约 10–15 天）

优先选"纯逻辑 + 小窗口"的工具，建立 C++ 业务层与测试范式：

- JSON 工具、编码工具箱、正则测试、文本对比；
- 哈希、批量重命名、颜色工具、图像转换；
- 文件解锁 / 粉碎、Hosts 编辑器（含提权参数）、启动项管理。

每个工具的完成标准：Qt 窗口功能对齐 → 菜单项切到本地 → 删除对应 .NET 视图 / ViewModel / 服务入口 → 补 C++ 测试。**不做双实现长期并存**。

### P4：监控类与开发 / 熔岩环境（约 20–30 天）

- 进程、服务、端口、网络监控、网络测速；
- 开发环境服务管理、熔岩环境（下载、镜像、进程、目录）；
- 断网修复、ARP 防护、右键菜单管理、C 盘清理；
- 同步把更新器换成独立 C++ `updater.exe`，发布脚本与安装器按最终布局收敛。

这一阶段大量 Win32 / WMI / PDH / Shell COM 调用，建议先写 C++ 薄封装层并配单元测试，不要在各窗口里散着写。

### P5：SigXor 与翻译（约 30–60+ 天，最大的一块）

按功能拆，不按代码目录拆：

1. 文件快速预览：13 种内容类型逐个来；文本 / 代码 / Markdown / 图片 / 压缩包先做，Office / PDF / 字体 / 音视频后做。
2. 截图 / 取色 / 选区：纯 Win32 + Qt 绘制，可较早完成。
3. 语音输入 / OCR：`onnxruntime` 原生 C++ API + sherpa-onnx / RapidOCR 原生库；组件下载逻辑沿用现有 `components.json`。
4. 熔岩翻译：WebView2 的 C++ COM 接口（`ICoreWebView2`）嵌入 Qt 窗口，DOM 填充脚本不变；不要引入 QtWebEngine。
5. Markdown 渲染可用 `QTextDocument`，真实网页用 WebView2。

### P6：移除 .NET（约 3–5 天 + 收尾）

- 删除 `DevEnv` / `DevEnv.Core` / `DevEnv.Tests` 与 `DevEnv.sln`，或将其归档到独立分支；
- 发布物只剩 Qt 外壳 + Qt DLL + 可选原生组件；
- 安装器不再检测 .NET Desktop Runtime；卸载逻辑更新；
- 更新一次大版本（建议 2.0.0），清理安装目录残留的 `runtime\`；
- 同步更新 `AGENTS.md`（架构、硬性约定、构建命令）、`website/guide/` 与 `CHANGELOG.md`。

---

## 8. 更新与安装兼容路径

### 8.1 从当前 .NET 版升级到 Qt 版

1. 旧版 `latest.json` 指向新 zip；旧更新器下载、SHA256 校验、解压暂存。
2. `ExtractZipSafe` 支持嵌套目录，暂存根目录存在 `燧岚开发盒子.exe`，检查通过。
3. 旧更新器把旧 exe 改名为 `.bak`，`CopyPayload` 递归复制：Qt exe、Qt DLL、`runtime\` 全部落位。
4. 启动新 Qt exe，带 `--updated-to`；Qt 完成后端握手并显示主页后写 `.update_ok`。
5. 看门狗确认成功；Qt 首次启动清理 `.bak` 与上一版残留。

### 8.2 后续版本更新

- 过渡期更新器仍在 `runtime\DevEnv.Backend.exe`：Qt 把它作为 updater 启动，并传 `--install-root`。更新器对安装根目录做改名 / 覆盖，而不是只处理自己所在的 `runtime\`。
- 注意：更新器运行时自身位于 `runtime\`，必须先把自身改名，再复制新的 `runtime\`；成功后由 Qt 启动，旧更新器进程退出。
- P4 起改为独立 `updater.exe`（放在安装根目录，不参与 UI 生命周期），逻辑照搬现有看门狗与回滚。

### 8.3 回滚

- 旧更新器的回滚只恢复 exe，不回滚 Qt DLL 与 `runtime\`；回滚后旧 .NET exe 仍能运行，残留文件不影响功能，但会占空间。
- 新版 Qt 外壳在启动早期失败时**不要写 `.update_ok`**，让看门狗自动回滚。
- 在安装目录留一个 `migration.json` 记录"当前布局版本"，后续版本可据此清理残留；不要盲目删除未知目录。

---

## 9. 测试与自检

| 层次 | 手段 |
|------|------|
| 协议 | C# 与 C++ 共用的 golden JSON 固定样例；两端各自解析 / 序列化断言 |
| C++ 单元测试 | Qt Test 或 Catch2，先覆盖协议、路径、热键解析、目录模型、主题解析 |
| 集成 | `--bridge-check`：Qt 外壳 + 后端往返一圈后退出；CI 可跑 |
| 现有探针 | `--shortcuts-check` / `--windows-check` / `--sigxor-check` 等由 Qt 透传给后端，脚本不变 |
| Qt 界面 | `--shell-check`：窗口能建、菜单分类齐全、点击项有目标、无 QSS / 资源加载错误 |
| 发布 | 从上一版真实安装目录跑一次升级 + 回滚演练（本机 `DEVENV_UPDATE_MANIFEST` 指向本地清单） |
| 性能 | 冷启动到主页可见、后端就绪时间、内存占用，作为每阶段验收项 |

Qt 的布局 / 资源错误不像 WPF 那样完全静默，但样式表拼错同样会"看起来正常但没生效"，所以 `--shell-check` 要断言关键控件存在与配色 key 解析成功。

---

## 10. 风险与规避

| 风险 | 影响 | 规避 |
|------|------|------|
| 跨进程窗口 owner / 模态失效 | 从主页弹出的工具窗不能真正"属于"主页，模态不能阻塞主页 | 接受该差异；关键流程用 Bridge 协调（如更新时禁用主页操作）；不投入 HWND 重父 |
| 后端崩溃 / 启动失败 | 主页不可用或托盘消失 | Job Object + 自动重启 + 降级提示；`.update_ok` 只在成功后写 |
| 更新器在 `runtime\` 内替换自身 | 更新失败或半新半旧 | `--install-root` + 先改名自身 + 递归复制；P4 换独立 updater |
| 两个进程同时写 `data.json` | 配置丢失 | 单写者原则；Qt 只经 RPC 写 |
| 自动更新把自启项写成后端 exe | 重启后只起后端、无界面 | backend 模式禁用 `AutostartHelper` 或强制使用 `--host-exe` 路径 |
| 热键录制与 Qt 热键冲突 | 录制时误触发截图 / 预览 / 主页 | `hotkey.capture` 双向事件；录制期间 Qt 注销自己的 RegisterHotKey |
| 任务栏出现两个图标 | 体验割裂 | 两端统一 AppUserModelID |
| Qt DLL 缺失 / 被杀软误删 | 外壳起不来，无法回退 | 安装器完整性检查；发布前 `windeployqt` 清单核对；保留上一版 zip 下载 |
| LGPL 合规 | 法律风险 | 动态链接、随包许可证、允许替换 Qt DLL；不静态链接 |
| 体积增长 | 下载 / 安装变大 | 过渡期接受；Qt 只部署用到的模块；P6 移除 .NET 后回落 |
| 主线被"双实现"拖住 | 代码量翻倍、修 bug 要改两处 | 每个功能迁移完成即删除 .NET 实现；禁止长期并存 |
| 低估重写量 | 进度失控 | 以"可发版的小步"推进，每阶段单独验收；P5 单独排期 |

---

## 11. P0 立即可执行的任务清单

- [ ] 本机安装 Qt 6.8 MSVC 2022 x64 + CMake，写 `qt/README.md`（含 `CMAKE_PREFIX_PATH` 示例）。
- [ ] 建 `qt/CMakeLists.txt`、`qt/CMakePresets.json`，产物 `DevEnvShell.exe`，版本号读根 `VERSION`。
- [ ] `shell/main.cpp`：日志、单实例、QProcess 启动后端、Job Object、退出清理。
- [ ] spike：`QLocalServer` ↔ .NET `NamedPipeClientStream` 往返；Qt 托盘单击；Qt `RegisterHotKey`。
- [ ] `DevEnv/Program.cs` + `App.xaml.cs`：`--backend` 分支，只初始化服务 + Bridge 握手，不建窗口。
- [ ] `DevEnv.Core/Bridge/`：协议模型与编解码（可被 `DevEnv.Tests` 覆盖）；`DevEnv/Bridge/`：服务端。
- [ ] 打包：文件夹布局、递归 zip、NSIS `File /r`、`stop-app.ps1` 结束后端。
- [ ] `Makefile` 增加 `qt-build` / `qt-run`；CI 增加 Qt 构建任务。
- [ ] 端到端演练：Qt 外壳启动 → 后端握手 → 关闭 → 无残留。

---

## 12. 待确认事项

1. **Qt UI 技术**：是否确认用 Qt Widgets（推荐），还是希望主页用 Qt Quick / QML 做更接近 Win11 的动画效果？
2. **过渡体验**：是否接受第一阶段"开发环境 / 熔岩环境仍用旧 .NET 窗口打开"，主页只负责菜单、工具入口与外壳？还是希望主页第一期就把这两块内容也在 Qt 里重做？
3. **版本节奏**：Qt 主页先用 1.4.x 小版本发布（保留旧界面回退），还是等核心功能对齐后直接发 2.0.0？
