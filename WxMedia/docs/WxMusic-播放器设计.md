# WxMusic 播放器设计与实现方案

> 目标平台：Windows 10 / 11 x64
> 技术栈：C++20 + MSVC v143 + Win32 API + Windows 系统组件
> 约束：不引入任何第三方库
> UI 目标：紧凑、简约、原生 Windows 风格、不过度设计
> 系统集成：注册常用音频格式，引导用户设为默认播放器
> 文档日期：2026-10-27

---

## 一、目标与范围

### 1.1 产品目标

做一个**本地音乐播放器**：打开文件即可播放，界面像 Windows 自带工具一样克制，操作路径短，长期使用稳定。

核心体验：

1. 拖入文件或按 Ctrl+O，立即开始播放。
2. 紧凑窗口内一屏可见封面、标题、歌手、进度、音量。
3. 上一首/下一首、四种播放模式、自动续播行为正确。
4. 播放列表可增删、可持久化，重启后还在。
5. 有 LRC 歌词时显示桌面歌词，没有歌词时不打扰。
6. 注册常用音频格式，用户可把 WxMusic 设为默认播放器。
7. 浅色/深色跟随系统，高 DPI 下布局正常。

### 1.2 范围内

- 本地音频文件播放（含常见格式，具体取决于系统解码器）。
- 播放控制、进度跳转、音量/静音、播放模式。
- 播放列表管理。
- 元数据读取、内嵌封面显示。
- LRC 歌词解析、桌面歌词浮窗。
- 状态持久化（音量、模式、窗口位置、播放列表）。
- 单实例、命令行打开、文件拖放、快捷键。
- 常用音频格式注册、默认应用引导、应用与文件类型图标。
- 浅色/深色、高 DPI、高对比度、键盘可访问。

### 1.3 范围外

- 在线搜索、下载、多音源、账号、会员、云同步。
- 音效处理、均衡器、可视化、频谱、淡入淡出、无缝播放。
- 皮肤系统、主题商店、自定义强调色、Mica/Acrylic 特效。
- 多播放列表管理、智能歌单、播放统计。
- 移动端、跨平台、网络串流服务。
- DRM/加密内容。
- 绕过 Windows 默认应用保护、静默改写用户选择的默认播放器。

### 1.4 优先级定义

| 级别 | 含义 |
|---|---|
| P0 | MVP 必须完成，缺失则不可用 |
| P1 | 完整体验必须完成 |
| P2 | 可选增强，MVP 之后再做 |

### 1.5 术语

| 术语 | 含义 |
|---|---|
| Track | 一首曲目，包含路径、标题、歌手、专辑、时长、封面 |
| Playlist | 当前播放列表，一个有序 Track 集合 |
| Current | 当前选中/正在播放的曲目索引 |
| Mode | 顺序 / 循环 / 随机 / 单曲 |
| Ready | 曲目已加载、时长已知、可以播放 |

---

## 二、功能规格

### 2.1 功能清单

| ID | 功能 | 优先级 | 验收标准 |
|---|---|---|---|
| FR-01 | 打开文件 | P0 | 多选；替换当前列表；开始播放第一个文件 |
| FR-02 | 文件拖放 | P0 | 拖入窗口；追加到当前列表；列表为空时开始播放 |
| FR-03 | 打开文件夹 | P1 | 递归扫描支持的扩展名；后台执行；完成前 UI 不卡顿 |
| FR-04 | 播放 / 暂停 | P0 | 空格或按钮切换；状态与图标同步 |
| FR-05 | 停止 | P1 | 停止并回到 0；当前曲目保持选中 |
| FR-06 | 上一首 / 下一首 | P0 | 按当前模式正确推进；无下一首时停止 |
| FR-07 | 进度显示与跳转 | P0 | 显示当前/总时长；点击或拖拽 seek；加载中禁用 |
| FR-08 | 音量 / 静音 | P0 | 0-100；静音保留原音量；重启后恢复 |
| FR-09 | 播放模式 | P0 | 顺序/循环/随机/单曲；按钮与菜单同步；行为符合定义 |
| FR-10 | 自动续播 | P0 | 一曲结束按模式自动下一首；最后一曲按模式停止或循环 |
| FR-11 | 播放列表管理 | P0 | 添加、移除、清空、双击播放、当前曲标记 |
| FR-12 | 元数据 | P1 | 读取标题/歌手/专辑/时长；缺失时回退文件名 |
| FR-13 | 封面 | P1 | 显示内嵌封面；无封面显示占位；异步加载不卡 UI |
| FR-14 | LRC 歌词 | P1 | 读取同名 .lrc；解析时间戳；无歌词显示「暂无歌词」 |
| FR-15 | 桌面歌词 | P1 | 双行显示、置顶、可拖动、可锁定、位置保存 |
| FR-16 | 状态持久化 | P1 | 列表、音量、模式、窗口/歌词位置、上次曲目恢复 |
| FR-17 | 快捷键 | P1 | 播放、seek、音量、列表、歌词均可键盘操作 |
| FR-18 | 单实例 / 命令行 | P1 | 第二次启动把文件交给已有实例并退出 |
| FR-19 | 错误处理与日志 | P1 | 文件缺失、格式不支持、设备失败有明确提示；日志可查 |
| FR-20 | 主题 / DPI / 无障碍 | P1 | 跟随系统浅色/深色；100/150/200% 正常；键盘焦点可见 |
| FR-21 | URL 播放 | P2 | 文件菜单打开 http(s) 地址；错误可提示 |
| FR-22 | 托盘 / 任务栏 / 媒体键 | P2 | 托盘控制、任务栏按钮、媒体键播放控制 |
| FR-23 | 播放倍速 | P2 | 0.5x-2.0x，菜单切换，重载后保持 |
| FR-24 | 音频格式关联 | P0 | `.mp3 .wav .flac .m4a .aac .wma .ogg` 出现在「打开方式」与「默认应用」中 |
| FR-25 | 默认播放器引导 | P1 | 未设置 UserChoice 的格式可安全设为默认；已有用户选择的格式只引导不覆盖 |
| FR-26 | 应用与格式图标 | P0 | 应用图标 + 7 种格式图标 + 通用音频图标，资源 ID 固定 |

### 2.2 文件导入行为

| 入口 | 行为 |
|---|---|
| 文件 → 打开文件 | 用所选文件替换当前播放列表，选中并播放第一个 |
| 文件 → 打开文件夹 | 递归扫描音频文件，用结果替换当前列表，播放第一个 |
| 拖放到主窗口 | 追加到当前列表；若列表为空则播放第一个 |
| 播放列表窗口 → 添加文件 | 追加到当前列表，不打断正在播放的曲目 |
| 命令行参数 | 打开文件时替换当前列表并播放 |

支持的扩展名：`.mp3 .wav .flac .m4a .aac .wma .ogg`。实际能否播放由系统解码器决定，不能播放时提示具体格式。

文件关联后，在资源管理器双击音频文件应启动 WxMusic；已有实例时通过 `WM_COPYDATA` 把路径交给已有窗口并播放。

### 2.3 播放模式

| 模式 | 一曲结束后 | 下一首 | 上一首 |
|---|---|---|---|
| 顺序 | 有下一首则播放，否则停止 | 索引 +1，越界停止 | 索引 -1，越界停在 0 |
| 循环 | 有下一首则播放，否则回到 0 | 索引 +1，末曲回 0 | 索引 -1，首曲到末尾 |
| 随机 | 随机选一首，避免与当前相同 | 随机，避免当前 | 优先回退播放历史 |
| 单曲 | 从头重播当前曲 | 重播当前曲 | 重播当前曲 |

规则：

- 单曲模式不改变列表索引。
- 随机模式维护一条历史栈，上一首先回退历史；历史为空时随机。
- 列表只有一首时，随机等于重播。
- 手动点「下一首/上一首」与自动续播使用同一套推进逻辑。

### 2.4 播放列表行为

- 双击曲目：设为当前并播放。
- Enter：同双击。
- Delete：从列表移除，不删除磁盘文件。
- 右键菜单：播放、从列表移除、在资源管理器中显示。
- 移除当前曲：
  - 后面还有曲目：播放原位置的下一首。
  - 当前是最后一首：播放新的最后一首。
  - 列表为空：停止并进入空状态。
- 清空列表：二次确认，停止播放，回到空状态。
- 当前曲目用**加粗文字**标记；选中行使用系统高亮，不整行染色。
- 缺失文件：保留在列表中并标记「文件缺失」；播放时跳过并提示。

### 2.5 元数据与封面

| 数据 | 来源 | 回退 |
|---|---|---|
| 标题 | Shell Property System `PKEY_Title` | 文件名（去扩展名） |
| 歌手 | `PKEY_Music_Artist` | 不显示 |
| 专辑 | `PKEY_Music_AlbumTitle` | 不显示 |
| 时长 | 播放引擎 `GetDuration()` | 属性系统 `PKEY_Media_Duration` |
| 封面 | 系统缩略图接口读取内嵌封面 | 灰底 + 音符占位 |

- 元数据与封面在工作线程读取，不阻塞 UI。
- 快速切换曲目时，过期请求结果不得覆盖新曲目信息。
- 封面只读取内嵌资源，不联网下载。
- 封面缓存键：文件路径 + 修改时间 + 文件大小。

### 2.6 歌词

- 歌词文件：与音频同目录、同名、扩展名 `.lrc`。
- 支持时间戳格式：`[mm:ss.xx]`、`[mm:ss.xxx]`、一行多个时间戳。
- 支持 `[offset:±毫秒]`。
- 忽略 `[ti:] [ar:] [al:] [by:]` 等元数据标签。
- 编码识别：UTF-8 BOM → UTF-16 BOM → UTF-8 严格解码 → 系统 ANSI 代码页。
- 当前行：最后一个时间戳小于等于播放位置的行。
- 无歌词文件或解析为空：歌词按钮可用，桌面歌词显示「暂无歌词」。
- 不实现逐字歌词、翻译歌词、在线歌词。

### 2.7 桌面歌词

- 双行：当前行 22pt Semibold，下一行 13pt、60% 不透明度。
- 默认 560×80 DIP，整窗 20% 黑色背景，保证浅色桌面可读。
- 白色文字 + 1px 深色偏移描边。
- 左键拖动；右键菜单：锁定位置、重置位置、隐藏。
- 锁定后不可拖动，可选点击穿透。
- 位置保存；启动与显示器变化时校正到可见区域。
- 只在当前行变化时重绘，不随播放进度高频刷新。

### 2.8 状态持久化

**注册表** `HKCU\Software\WxMusic\Player`：

| 值 | 类型 | 说明 |
|---|---|---|
| Volume | DWORD | 0-100 |
| Muted | DWORD | 0/1 |
| PlayMode | DWORD | 0-3 |
| LastTrack | String | 上次曲目路径 |
| LastPositionMs | QWORD | 上次播放位置 |
| MainX / MainY / MainW / MainH | DWORD | 主窗口位置与大小 |
| PlaylistX / PlaylistY / PlaylistW / PlaylistH | DWORD | 播放列表窗口 |
| LyricsX / LyricsY | DWORD | 桌面歌词位置 |
| AlwaysOnTop | DWORD | 主窗口置顶 |
| LyricsLocked | DWORD | 歌词窗锁定 |

**播放列表文件** `%APPDATA%\WxMusic\playlist.wxpl`：

- 文件头：magic `WXPL` + 版本号 + 编码标识。
- 每条记录：路径、标题、歌手、专辑、时长，制表符分隔，UTF-8。
- 转义：`\` `\t` `\n` 使用反斜杠转义。
- 写入：临时文件 + `MoveFileExW(MOVEFILE_REPLACE_EXISTING)` 原子替换。
- 读取：逐行解析；坏行跳过并记录日志；版本不匹配时按空列表处理并提示。

启动恢复：恢复列表与选中曲目，不自动播放；音量、静音、模式、窗口位置直接恢复。

---

## 三、技术栈与工程约束

### 3.1 允许与不允许

| 类别 | 允许 | 不允许 |
|---|---|---|
| 语言运行时 | C++ 标准库、C 运行时 | Boost、Abseil |
| UI | Win32、comctl32、GDI、DWM、DirectWrite | Qt、wxWidgets、ImGui、WebView2 |
| 音频 | Media Foundation（系统组件） | FFmpeg、libmpg123、BASS、SDL |
| 元数据 | Shell Property System、WIC | TagLib |
| 网络 | Media Foundation 网络源、WinHTTP | libcurl、cpr |
| 存储 | 注册表、自定义文件 | SQLite、JSON 库 |
| 测试 | 自写控制台测试工程 | GoogleTest、Catch2 |

**说明**：Media Foundation、WIC、Shell Property System、DirectWrite、WinHTTP 都是 Windows 自带组件，随系统提供，不随程序分发，不属于第三方库。

`tools/` 下的 PowerShell 脚本只用于图标生成和开发期注册，不进入应用运行时，也不作为发布依赖。

### 3.2 编译配置

| 项 | 设置 |
|---|---|
| IDE | Visual Studio 2022 |
| 工具集 | MSVC v143 |
| 标准 | C++20 |
| 架构 | x64 |
| 字符集 | Unicode（`UNICODE` / `_UNICODE`） |
| 运行库 | `/MT`（静态 CRT，单 exe 分发） |
| 警告 | `/W4 /permissive- /utf-8` |
| 宏 | `WIN32_LEAN_AND_MEAN`、`NOMINMAX` |
| 资源 | `.rc` 图标、版本信息、manifest（Common Controls v6、Per-Monitor V2 DPI、longPathAware） |

**链接库**（按需）：

`user32.lib gdi32.lib comctl32.lib dwmapi.lib ole32.lib oleaut32.lib shell32.lib shlwapi.lib propsys.lib advapi32.lib mfplat.lib mfuuid.lib windowscodecs.lib winhttp.lib`

### 3.3 音频方案

采用 **Media Foundation `IMFMediaEngine`**。

| 能力 | 说明 |
|---|---|
| 本地文件 | `SetSource(L"path")` |
| HTTP(S) | `SetSource(L"https://...")`（P2 功能） |
| 播放/暂停/停止 | `Play` / `Pause` / `Stop` |
| 跳转 | `SetCurrentTime(秒)` |
| 时长/位置 | `GetDuration()` / `GetCurrentTime()` |
| 音量/静音 | `SetVolume(0-1)` / `SetMuted` |
| 倍速 | `SetPlaybackRate`（P2） |
| 事件 | `IMFMediaEngineNotify` 的 `LOADEDMETADATA` / `ENDED` / `ERROR` / `TIMEUPDATE` / `DURATIONCHANGE` |

不选 MCI 的原因：MCI 不支持 HTTP，格式覆盖窄，逐应用音量控制弱。Media Foundation 是系统组件，能力与维护成本更合适。

**格式边界**：MP3、WAV、FLAC、AAC/M4A、WMA 等能否播放取决于系统已安装的 Media Foundation 解码器；Windows N 版本需要安装 Media Feature Pack。程序不内置解码器。

---

## 四、系统 API 映射

| 功能 | 实现 |
|---|---|
| 主窗口 | 标准 `WS_OVERLAPPEDWINDOW`；系统标题栏；`WM_SIZE` 手动布局 |
| 菜单 | `CreateMenuW` / `AppendMenuW`；标准加速键 |
| 状态栏 | `STATUSCLASSNAME` |
| 播放条 | 自绘内容区 `WM_PAINT` + 内存 DC 双缓冲 |
| 按钮 | 自绘扁平按钮或 `BS_OWNERDRAW`；系统字体图标 |
| 进度条 | 自绘轨道 + 滑块；鼠标/键盘 seek |
| 音量 | 自绘按钮 + 自绘滑块 |
| 播放 | `IMFMediaEngine` |
| 事件 | `IMFMediaEngineNotify` + `PostMessage` 回 UI 线程 |
| 文件选择 | `IFileOpenDialog`（多选、扩展名过滤） |
| 文件夹扫描 | `FindFirstFileW` / `FindNextFileW`，工作线程递归 |
| 拖放 | `DragAcceptFiles` + `WM_DROPFILES` |
| 元数据 | `SHCreateItemFromParsingName` + `IPropertyStore` |
| 内嵌封面 | `IShellItemImageFactory::GetImage` |
| 外部图片解码 | WIC（`IWICImagingFactory`） |
| 歌词解析 | 自写 LRC 解析器 |
| 桌面歌词 | `WS_EX_LAYERED | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` |
| 字体 | `SystemParametersInfoW(SPI_GETNONCLIENTMETRICS)` + `CreateFontW` |
| 图标 | Segoe Fluent Icons / Segoe MDL2 Assets；缺失时 GDI 绘制 |
| 设置 | `RegSetValueExW` / `RegQueryValueExW` |
| 文件关联 | `RegCreateKeyExW` / `RegSetValueExW` 写 ProgID、OpenWithProgids、Capabilities |
| 默认应用引导 | `ShellExecuteW(L"ms-settings:defaultapps")`；`AssocQueryStringW` 检测当前默认 |
| 关联刷新 | `SHChangeNotify(SHCNE_ASSOCCHANGED)` |
| 图标资源 | `.rc` 的 `ICON` 资源 + `LoadIconW` / `LoadImageW` |
| 播放列表文件 | `CreateFileW` + 临时文件 + `MoveFileExW` |
| 单实例 | `CreateMutexW` + `FindWindowW` + `WM_COPYDATA` |
| 快捷键 | `WM_KEYDOWN`、`RegisterHotKey`（P2 全局） |
| 媒体键 | `WM_APPCOMMAND`（P2） |
| 托盘 | `Shell_NotifyIconW`（P2） |
| 任务栏按钮 | `ITaskbarList3`（P2） |
| 深色标题栏 | `DwmSetWindowAttribute(DWMWA_USE_IMMERSIVE_DARK_MODE)` |
| DPI | `SetProcessDpiAwarenessContext(PER_MONITOR_AWARE_V2)` + `WM_DPICHANGED` |
| 错误文本 | `FormatMessageW` |
| 日志 | 自写文件日志 + `OutputDebugStringW` |

---

## 五、工程结构

> 当前实现已迁移到多应用仓库：WxMusic 外壳在 `apps/WxMusic`，音频逻辑在 `libs/wxaudio`，共享能力在 `libs/wxcore` / `libs/wxui`。下面保留按逻辑模块划分的结构说明。

```
src/
  main.cpp                     WinMain、单实例、COM/MF 初始化、消息循环
  app/
    App.h/.cpp                 应用协调：命令分发、状态、生命周期
  core/
    Track.h                    曲目模型
    PlaylistModel.h/.cpp       列表、当前索引、模式推进、随机历史
    PlayMode.h                 模式枚举
    Lyrics.h                   歌词行与歌词集合
    LyricsParser.h/.cpp        LRC 解析
    LyricController.h/.cpp     当前行索引与查询
  media/
    PlayerEngine.h/.cpp        IMFMediaEngine 封装与事件
    MediaFoundationInit.h/.cpp MFStartup / MFShutdown / 工厂
  platform/
    Settings.h/.cpp            注册表读写
    PlaylistStore.h/.cpp       播放列表文件读写
    ShellMetadata.h/.cpp       属性系统元数据
    CoverLoader.h/.cpp         封面读取与缓存
    FileAssociation.h/.cpp     注册表关联、默认应用检测、SHChangeNotify
    Dpi.h/.cpp                 DPI 缩放
  ui/
    MainWindow.h/.cpp
    PlayerBar.h/.cpp
    ProgressBarCtrl.h/.cpp
    VolumeControl.h/.cpp
    PlaylistWindow.h/.cpp
    DesktopLyricsWindow.h/.cpp
    AboutDialog.h/.cpp
  util/
    Utf.h/.cpp                 UTF-8/UTF-16 转换
    File.h/.cpp                路径、原子写入、存在性
    Log.h/.cpp                 日志
  resource/
    app.rc                     # 包含 ../../assets/icons/icons.rc
    app.manifest
    icons.rc                   # 可选：复制图标后在本目录定义资源
assets/
  icons/
    app/wxmusic.ico            # 应用图标
    files/*.ico                # 7 种格式 + 通用音频
    icons.rc                   # 资源 ID 定义
    preview.png
    README.md
tools/
  generate-icons.ps1           # 生成 PNG/ICO/SVG
  register-file-associations.ps1
tests/
  CoreTests.cpp                播放列表、模式、LRC、持久化
```

**依赖方向**：

```
ui → app → core / media / platform
media / platform → core 类型
core 不依赖窗口和 Win32 UI
```

- UI 只发命令，不直接持有 `IMFMediaEngine`。
- 播放列表只有一份实例，由 `App` 持有，主窗口与播放列表窗口共享。
- 平台层封装 COM/注册表/文件系统，便于替换与测试。

---

## 六、核心设计

### 6.1 Track 模型

```cpp
struct Track {
    std::wstring source;      // 本地路径或 URL
    std::wstring title;       // 标题，空则用文件名
    std::wstring artist;
    std::wstring album;
    int64_t durationMs = 0;
    bool isUrl = false;
    bool missing = false;     // 文件缺失标记
};
```

规则：

- `source` 是唯一标识；同一路径不重复添加。
- `title` 为空时显示 `source` 的文件名（去扩展名）。
- URL 曲目的 `title` 为空时显示 URL 最后一段。
- `missing` 只在加载列表时设置；文件恢复后重新检测。

### 6.2 播放列表模型

```cpp
class PlaylistModel {
public:
    void Append(Track track);
    void Insert(size_t index, Track track);
    void Remove(size_t index);
    void Clear();

    size_t Size() const;
    const Track& At(size_t index) const;
    int CurrentIndex() const;          // -1 表示无当前曲
    void SetCurrent(size_t index);

    void SetMode(PlayMode mode);
    PlayMode Mode() const;

    // 返回下一个索引；无可用曲目返回 -1
    int NextIndex(bool fromEnded);
    int PrevIndex();

private:
    std::vector<Track> tracks_;
    int current_ = -1;
    PlayMode mode_ = PlayMode::Order;
    std::vector<int> randomHistory_;
    std::mt19937 rng_;
};
```

索引调整规则：

- 删除索引小于当前的曲目：当前索引 -1。
- 删除当前曲目：保持索引不变（原来的下一首移到该位置）；若超出末尾则指向新的最后一首；列表为空则 -1。
- 插入位置小于等于当前：当前索引 +1。
- 清空：当前索引 -1，清空历史。

### 6.3 播放状态机

```
IDLE
  └─ Load(track) ──→ LOADING
LOADING
  ├─ LOADEDMETADATA / CANPLAY ──→ READY
  ├─ ERROR ──→ ERROR
  └─ Cancel / Stop ──→ IDLE
READY
  └─ Play ──→ PLAYING
PLAYING
  ├─ Pause ──→ PAUSED
  ├─ Stop ──→ IDLE
  ├─ ENDED ──→ 按模式推进
  └─ ERROR ──→ ERROR
PAUSED
  ├─ Play ──→ PLAYING
  └─ Stop ──→ IDLE
ERROR
  ├─ 重试 ──→ LOADING
  ├─ 下一首 ──→ LOADING
  └─ 停止 ──→ IDLE
```

UI 约束：

- `LOADING`：显示「正在加载…」，禁用 seek 和上一首/下一首以外的操作。
- `READY/PLAYING/PAUSED`：seek 可用。
- `ERROR`：状态栏显示原因，允许重试或跳到下一首。
- `IDLE`：进度归零，控制按钮禁用（打开文件、列表、歌词仍可用）。

### 6.4 事件与线程模型

```
IMFMediaEngineNotify（引擎线程）
  → 将事件封装为 PlayerEvent
  → PostMessageW(hwnd, WM_APP_PLAYER_EVENT, ...)
  → UI 线程处理：
       LOADEDMETADATA → 更新时长/状态
       ENDED          → PlaylistModel 推进 → Load 下一首
       ERROR          → 读取错误码 → 提示/日志
       DURATIONCHANGE → 更新总时长
       TIMEUPDATE     → 可选，若使用定时器则忽略
```

- 引擎回调线程不直接操作窗口、不直接改 UI 状态。
- 所有播放状态变更在 UI 线程串行执行。
- 元数据/封面工作线程使用 `std::jthread`；每个任务带 `generation`，结果回来时 generation 不匹配则丢弃。
- 工作线程调用 COM（WIC、Property System）前各自 `CoInitializeEx(COINIT_MULTITHREADED)`。
- 日志使用互斥锁保护文件写入。

### 6.5 进度与 seek

- 使用 `SetTimer` 200ms 读取 `GetCurrentTime()`，**不**同时订阅 `TIMEUPDATE`，避免双通道刷新。
- 暂停时 `KillTimer`，播放时重新 `SetTimer`。
- 拖拽：
  1. 鼠标按下：进入 `dragging`，停止位置回写。
  2. 移动：只更新时间和滑块预览。
  3. 释放：`SetCurrentTime(目标秒)`，恢复回写。
- seek 目标限制在 `[0, duration]`；`duration <= 0` 时禁用。
- 时间显示使用 `mm:ss`，超过 1 小时用 `h:mm:ss`。

### 6.6 音量与静音

- UI 0-100 映射到引擎 0.0-1.0。
- 静音时保存 `volumeBeforeMute`，滑块保持原值。
- 取消静音恢复原值；滑块拖到 0 视为静音，但不覆盖保存值。
- 音量、静音变化后写入注册表（可延迟 500ms 合并写入）。

### 6.7 错误模型

```cpp
enum class PlayerError {
    None,
    FileNotFound,
    AccessDenied,
    UnsupportedFormat,
    DecodeFailed,
    NetworkFailed,
    DeviceFailed,
    Unknown
};
```

| 错误 | 用户提示 |
|---|---|
| FileNotFound | 无法播放：文件不存在或已被移动 |
| AccessDenied | 无法播放：没有访问权限 |
| UnsupportedFormat | 无法播放：系统缺少该格式的解码器 |
| DecodeFailed | 无法播放：文件损坏或编码无法解码 |
| NetworkFailed | 无法播放：网络连接失败 |
| DeviceFailed | 音频设备不可用，请检查输出设备 |
| Unknown | 无法播放：未知错误（附错误码） |

- 状态栏始终有简短状态；致命错误用 `MessageBoxW`。
- 日志记录时间、曲目、错误码、HRESULT、系统消息。
- 日志路径：`%LOCALAPPDATA%\WxMusic\logs\app.log`；单文件 1 MB，保留 3 个。

### 6.8 LRC 解析

```cpp
struct LyricLine {
    int64_t timestampMs;
    std::wstring text;
};

struct Lyrics {
    std::vector<LyricLine> lines;   // 按时间排序
    bool hasTimestamp = false;
};

Lyrics ParseLrc(const std::wstring& content);
int FindLineIndex(const Lyrics& lyrics, int64_t positionMs); // -1 表示无
```

解析规则：

- 跳过空行。
- 提取一行开头的所有 `[...]` 标签。
- 时间标签支持 `mm:ss`、`mm:ss.x`、`mm:ss.xx`、`mm:ss.xxx`。
- `offset` 为全局偏移，正数表示歌词提前。
- 同一行的多个时间标签生成多条歌词记录。
- 无时间标签的文本忽略。
- 解析后按时间稳定排序。
- 查找使用二分查找，返回最后一个 `timestamp <= position` 的索引。

编码处理：

1. 有 UTF-8 BOM：按 UTF-8 解码。
2. 有 UTF-16 LE/BE BOM：按 UTF-16 解码。
3. 无 BOM：先按 UTF-8 严格解码；失败后使用 `MultiByteToWideChar(CP_ACP)`。

### 6.9 歌词控制器

- 订阅播放位置更新。
- 仅当 `FindLineIndex` 结果变化时通知 UI。
- 当前行与下一行一起提供给桌面歌词窗口。
- 切换曲目时清空并重新加载歌词文件。
- 无歌词时返回空状态，不报错。

---

## 七、关键实现要点

1. **初始化顺序**：`SetProcessDpiAwarenessContext` → `CoInitializeEx(STA)` → `InitCommonControlsEx` → `MFStartup` → 创建引擎工厂与引擎 → 创建窗口 → 消息循环 → 逆序释放 → `MFShutdown` → `CoUninitialize`。
2. **引擎创建**：`CoCreateInstance(CLSID_MFMediaEngineClassFactory)` → `CreateInstance` → 保存 `IMFMediaEngine` 与通知对象。
3. **事件跨线程**：`EventNotify` 只做事件入队和 `PostMessage`；所有 UI 操作在窗口线程执行。
4. **ENDED 推进**：统一调用 `PlaylistModel::NextIndex(fromEnded=true)`；单曲模式重播当前曲；顺序模式最后一曲停止。
5. **进度刷新**：定时器与 `TIMEUPDATE` 二选一；推荐定时器，逻辑简单可控。
6. **Seek 防抖**：拖拽期间禁止位置回写，释放后再提交。
7. **元数据异步**：工作线程读属性系统与封面，结果带 generation 回 UI；过期结果丢弃。
8. **封面缓存**：内存缓存 `HBITMAP`，键为路径 + 修改时间 + 文件大小；UI 负责 `DeleteObject`。
9. **Unicode 全链路**：窗口、文件、注册表、ListView 全部使用 `W` API；内部 `std::wstring`。
10. **播放列表持久化**：版本化文件、转义、原子替换、坏行容错。
11. **歌词编码**：BOM 优先，UTF-8 严格解码失败后回退系统 ANSI。
12. **桌面歌词窗口**：分层窗口 + 置顶 + 不占任务栏；只在行变化时重绘。
13. **多显示器**：保存位置在启动与 `WM_DISPLAYCHANGE` 时限制到工作区。
14. **长路径**：manifest 开启 `longPathAware`；必要时内部加 `\\?\` 前缀。
15. **单实例**：`CreateMutexW` 检测；第二实例用 `WM_COPYDATA` 传递文件路径后退出。
16. **部署**：Release 产出单个 exe（`/MT`），图标与 manifest 内嵌；不附带 DLL。
17. **崩溃防护**：所有 `HRESULT` 检查；COM 指针使用 RAII；禁止在引擎回调中抛异常。

---

## 八、UI 设计规范

### 8.1 设计原则

1. **紧凑优先**：没有大块留白，主窗口一屏完成播放，减少高度与宽度占用。
2. **原生优先**：标准窗口边框、标准菜单栏、标准状态栏、系统字体、系统颜色。
3. **内容优先**：一屏只放封面、曲目信息、进度、控制四块内容。
4. **少即是多**：没有装饰性元素、没有卡片、没有推荐位。
5. **克制动效**：只保留 hover / pressed / focus，不做渐变、阴影、滑入滑出、缩放动画。
6. **系统一致**：跟随浅色/深色、DPI、高对比度；不提供皮肤系统。

**窗口形态**：主窗口 + 播放列表窗口 + 桌面歌词浮窗 + 标准对话框。

### 8.2 主窗口

- 标准 `WS_OVERLAPPEDWINDOW`，保留系统标题栏与最小化/最大化/关闭。
- 默认 **520×280 DIP**，最小 **420×240 DIP**，可调整大小。
- 菜单栏：文件 / 播放 / 视图 / 帮助。
- 底部标准状态栏。
- 横向布局：封面在左，标题、进度、控制都在右侧一列，避免窗口过高。

```
┌────────────────────────────────────────────┐
│ 文件(F)  播放(P)  视图(V)  帮助(H)          │
├────────────────────────────────────────────┤
│  ┌──────────┐  夜的第七章                    │
│  │          │  周杰伦 · 依然范特西            │
│  │ 封面 128 │                                │
│  │          │  01:23 ─────●─────── 03:46     │
│  │          │  [◀][▶][▶]  🔊 ── 顺序 列表 歌词 │
│  └──────────┘                                │
├────────────────────────────────────────────┤
│ 就绪                                        │
└────────────────────────────────────────────┘
```

布局规则：

| 区域 | 规格 |
|---|---|
| 内容边距 | 16 DIP；左右两列间距 12 DIP |
| 封面 | 默认 128×128 DIP；460-519 时 112，420-459 时 96；无封面显示灰底音符 |
| 右列 | 标题、歌手/专辑、进度、控制自上而下排列；整体与封面垂直居中 |
| 曲目信息 | 标题 15pt，一行；歌手/专辑各一行；超出省略号 |
| 进度区 | 右列宽度；时间 9pt，固定宽度对齐 |
| 控制区 | 右列底部；左：上一首/播放暂停/下一首；右：音量、模式、列表、歌词 |
| 状态栏 | 系统默认高度与颜色 |

空状态：

- 封面显示灰底音符占位。
- 标题「未在播放」，副标题「打开音频文件开始播放」。
- 播放、上一首、下一首、进度禁用；打开文件、列表、歌词可用。
- 不显示示例曲目、假封面、欢迎页。

### 8.3 菜单与快捷键

| 菜单 | 项目 | 快捷键 |
|---|---|---|
| 文件 | 打开文件… | Ctrl+O |
| 文件 | 打开文件夹… | Ctrl+Shift+O |
| 文件 | 打开 URL…（P2） | Ctrl+U |
| 文件 | 设为默认播放器… | 无 |
| 文件 | 退出 | Alt+F4 |
| 播放 | 播放 / 暂停 | Space |
| 播放 | 停止 | Ctrl+. |
| 播放 | 上一首 | Ctrl+Left |
| 播放 | 下一首 | Ctrl+Right |
| 播放 | 快退 5 秒 | Left |
| 播放 | 快进 5 秒 | Right |
| 播放 | 音量 +5 / -5 | Up / Down |
| 播放 | 静音 | M |
| 播放 | 播放模式 | 子菜单：顺序/循环/随机/单曲 |
| 播放 | 播放速度（P2） | 子菜单：0.5x-2.0x |
| 视图 | 播放列表 | Ctrl+L |
| 视图 | 桌面歌词 | Ctrl+D |
| 视图 | 始终置顶 | 勾选项 |
| 帮助 | 关于 | 无 |

- 使用标准 Win32 菜单与加速键，不额外放工具栏。
- 所有图标按钮必须有中文 Tooltip，包含快捷键。

### 8.4 控件

**传输按钮**：

- 28×28 DIP；播放暂停 32×32。
- 默认透明；hover 浅灰圆角 4px；pressed 更深；键盘焦点显示系统焦点矩形。
- 图标：Segoe Fluent Icons（Win11）/ Segoe MDL2 Assets（Win10）；缺失时 GDI 绘制三角形/双竖线/竖线。
- 不使用 emoji，不改变按钮主色。

**进度条**：

- 4 DIP 轨道；已播放部分系统强调色；hover 显示 10 DIP 圆形滑块。
- 点击或拖动 seek；拖动时只更新时间文字，释放后提交。
- 键盘 Left/Right 步进 5 秒。
- 加载中禁用；总时长未知时轨道为空。

**音量**：

- 扬声器按钮 22×22（点击区域 28×28）+ 64 DIP 细滑块。
- 宽度 < 520 DIP 时隐藏滑块，只保留静音按钮；音量仍可用键盘调节。
- 单击图标静音/取消静音；Tooltip「音量 45%」。
- 滑块样式与进度条一致，无渐变。

**播放模式**：

- 40×24 DIP 文本按钮，显示「顺序」「循环」「随机」「单曲」。
- 单击循环切换；Tooltip「播放模式：顺序（点击切换）」。
- 菜单中提供完整选项。

**列表 / 歌词按钮**：

- 28×28 图标按钮；Tooltip「播放列表 (Ctrl+L)」「桌面歌词 (Ctrl+D)」。
- 激活时用浅灰背景表示。

**状态提示**：

- 普通状态只写状态栏。
- 致命错误使用 `MessageBoxW`，文案具体。
- 加载中状态栏显示「正在加载…」，不弹模态进度框。

### 8.5 视觉规格

**颜色**：

| 用途 | 浅色 | 深色 |
|---|---|---|
| 窗口背景 | `#FFFFFF` | `#202020` |
| 主文字 | `#1A1A1A` | `#FFFFFF` |
| 次要文字 | `#6B6B6B` | `#A0A0A0` |
| 分隔线 | `#E5E5E5` | `#3A3A3A` |
| Hover | `#F2F2F2` | `#2D2D2D` |
| Pressed | `#E5E5E5` | `#383838` |
| 强调色 | 系统强调色，缺省 `#0067C0` | 系统强调色，缺省 `#4CC2FF` |
| 禁用文字 | `#A0A0A0` | `#6B6B6B` |

- 高对比度模式全部使用系统颜色（`COLOR_WINDOW`、`COLOR_WINDOWTEXT`、`COLOR_HIGHLIGHT`）。
- 深色模式跟随系统 `AppsUseLightTheme`；标题栏用 DWM 深色属性。
- 不使用渐变、投影、半透明卡片、彩色标签。

**字体**：

| 用途 | 字体 | 字号 | 字重 |
|---|---|---|---|
| 界面默认 | Segoe UI / Microsoft YaHei UI | 9pt | 常规 |
| 曲目标题 | 同上 | 15pt | Semibold |
| 歌手/专辑 | 同上 | 9pt | 常规，次要色 |
| 时间 | 同上 | 9pt | 常规 |
| 当前歌词 | 同上 | 22pt | Semibold |
| 下一句歌词 | 同上 | 13pt | 常规 |

- 字体基准来自 `SPI_GETNONCLIENTMETRICS`，不硬编码像素字号。
- 不嵌入第三方字体。

**间距**：

- 8 DIP 网格；常用 6 / 8 / 12 / 16。
- 控件间距 6；区块间距 12；内容边距 16。
- 不使用大圆角卡片、悬浮阴影、装饰性留白。

### 8.6 播放列表窗口

- 标准 `WS_OVERLAPPEDWINDOW`，默认 420×360 DIP，最小 340×260 DIP。
- 非模态、单实例、位置持久化。
- 标题「播放列表」。
- 主体 `ListView`（`LVS_REPORT`）：

| 列 | 宽度 | 内容 |
|---|---|---|
| 标题 | 自适应 | 曲目名 |
| 歌手 | 120 DIP | 歌手 |
| 时长 | 64 DIP | `mm:ss` |

- 当前曲目加粗；选中行使用系统高亮。
- 交互：
  - 双击 / Enter：播放。
  - Delete：从列表移除。
  - 右键：播放、从列表移除、在资源管理器中显示。
  - 拖入文件：追加。
- 底部右侧标准按钮：「添加文件…」「清空列表」。
- 空状态：居中灰色文字「播放列表为空，拖入音频文件或按 Ctrl+O 添加」。
- 不显示封面缩略图、彩色标签、卡片布局。

### 8.7 桌面歌词窗口

- 无边框、置顶、不占任务栏；默认 560×80 DIP。
- 当前行 22pt Semibold 白色；下一行 13pt 白色 60%。
- 整窗 20% 黑色背景；不使用圆角卡片、渐变、阴影、动画。
- 文字 1px 深色偏移描边，保证复杂壁纸可读。
- 左键拖动；右键菜单：锁定位置、重置位置、隐藏。
- 锁定后不可拖动，可选点击穿透。
- 位置保存并在显示器变化时校正。
- 只在当前行变化时重绘。

### 8.8 对话框

- 「关于」：标准对话框，名称、版本、版权、「确定」按钮。
- 错误：`MessageBoxW`，标题「WxMusic」，正文具体原因。
- 清空列表：标准 `MB_YESNO | MB_ICONQUESTION`。
- 不使用自定义圆角、遮罩、动画弹窗。

### 8.9 响应式与 DPI

- 所有尺寸使用 DIP，按 `WM_DPICHANGED` 缩放。
- 宽度 ≥ 520 DIP：封面 128，完整控制区。
- 宽度 460-519 DIP：封面 112，隐藏音量滑块（保留静音按钮），按钮 24、间距 4。
- 宽度 420-459 DIP：封面 96，模式按钮缩为 36，隐藏音量滑块。
- 宽度不足时优先压缩封面，不压缩进度条和主要传输按钮。
- 长标题/歌手使用省略号，不换行撑高布局。
- 启动与显示器变化时把窗口限制在工作区。
- 高对比度模式使用系统颜色与焦点矩形。

### 8.10 键盘与可访问性

- Tab 顺序：进度条 → 上一首 → 播放/暂停 → 下一首 → 音量 → 模式 → 列表 → 歌词。
- 图标按钮设置 UIA 可访问名称。
- 进度条与音量提供当前值、范围、可操作说明。
- 焦点矩形必须可见；关键控件不依赖 hover。
- 状态不只靠颜色表达：播放/暂停、静音、模式、选中行都有图标或文字变化。

### 8.11 不采用的设计

- 自定义无边框主窗口、自绘标题栏、自绘最小化/关闭按钮。
- 渐变、投影、发光、半透明卡片、圆角卡片墙。
- 滑入、淡入、缩放、弹跳动画。
- 皮肤/主题商店、自定义强调色面板。
- Emoji 图标、彩色流派标签、热度标识、彩色行背景。
- 封面轮播、歌词摘要行、推荐位、首页/发现页。
- 主窗口内嵌播放列表网格或专辑卡片。
- Mica / Acrylic / 毛玻璃等特效。
- 第三方图标包或第三方字体。

### 8.12 UI 验收清单

- [ ] 浅色/深色下文字、分隔线、hover 对比度正常。
- [ ] 100% / 150% / 200% DPI 布局不重叠、不裁切。
- [ ] 默认 520×280 DIP 下内容完整，无滚动条、无大片空白。
- [ ] 420 DIP 最小宽度下控件完整可用。
- [ ] 仅键盘可完成：打开、播放/暂停、seek、音量、模式、列表、歌词。
- [ ] 空状态、无封面、超长标题、无歌词显示合理。
- [ ] 加载中、格式不支持、文件丢失有明确提示。
- [ ] 播放列表窗口单实例、位置恢复、双击播放、Delete 移除正常。
- [ ] 桌面歌词可拖动、锁定、重置，多显示器不跑出屏幕。
- [ ] 高对比度模式不依赖自定义颜色。
- [ ] 主窗口无自定义标题栏、无动画、无装饰性卡片。

---

## 九、文件关联与图标资产

### 9.1 目标与系统限制

目标：

- WxMusic 出现在 `.mp3 .wav .flac .m4a .aac .wma .ogg` 的「打开方式」与「默认应用」列表中。
- 资源管理器中这些格式显示 WxMusic 的平面格式图标。
- 用户可以把 WxMusic 设为默认播放器。
- 双击文件能启动 WxMusic 并播放；已有实例时转交给已有窗口。

**Windows 10/11 限制**：

- 系统不允许程序静默把自己设为默认应用。
- 不要修改 `UserChoice` 哈希或使用未公开接口绕过保护。
- 正确做法：注册候选与 Capabilities，由用户在「设置 > 应用 > 默认应用」中选择。
- 首次运行可以提示一次，但不反复打扰；菜单中保留「设为默认播放器…」入口。

**注册范围**：

- 默认写入 `HKCU\Software\Classes`，不需要管理员权限。
- 不做全机器注册；如果以后提供安装包，可再由安装程序写 `HKLM`。
- 卸载时只删除 WxMusic 自己创建的键，不尝试恢复用户之前的默认应用。

### 9.2 注册表结构

以 `.mp3` 为例，其余格式同理。

| 键 | 值 | 说明 |
|---|---|---|
| `HKCU\Software\Classes\WxMusic.mp3` | 默认 = `MP3 音频文件` | ProgID |
| 同上 | `FriendlyTypeName` = `MP3 音频文件` | 显示名称 |
| 同上 | `PerceivedType` = `audio` | 感知类型 |
| 同上 | `Content Type` = `audio/mpeg` | MIME |
| `...\WxMusic.mp3\DefaultIcon` | `"C:\...\WxMusic.exe",-2` | 格式图标资源 ID（负数表示资源 ID） |
| `...\WxMusic.mp3\shell\open\command` | `"C:\...\WxMusic.exe" "%1"` | 打开命令 |
| `...\WxMusic.mp3\shell\play\command` | 同上 | 兼容 play 动词 |
| `HKCU\Software\Classes\.mp3\OpenWithProgids` | `WxMusic.mp3` = 空字符串 | 打开方式候选 |
| `HKCU\Software\Classes\Applications\WxMusic.exe` | `FriendlyAppName` = `WxMusic` | 应用注册 |
| 同上 | `SupportedTypes` 下各扩展名 = 空字符串 | 支持类型 |
| 同上 | `DefaultIcon` = `"C:\...\WxMusic.exe",-1` | 应用图标资源 ID |
| 同上 | `shell\open\command` | 打开命令 |
| `HKCU\Software\WxMusic\Capabilities` | `ApplicationName`、`ApplicationDescription`、`ApplicationIcon` | 默认应用信息 |
| `...\Capabilities\FileAssociations` | `.mp3` = `WxMusic.mp3` 等 | 能力声明 |
| `HKCU\Software\RegisteredApplications` | `WxMusic` = `Software\WxMusic\Capabilities` | 让应用出现在默认应用列表 |

`DefaultIcon` 逗号后的负数表示资源 ID，正数表示零基图标序号。本项目统一使用负资源 ID（`-1` 到 `-9`），与 `icons.rc` 保持一致。

注册完成后调用：

```cpp
SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, nullptr, nullptr);
```

注意：

- 不写 `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.mp3\UserChoice`。
- 默认注册只写 `OpenWithProgids`，不覆盖 `.ext` 默认值。
- 用户显式执行「设为默认（未指定格式）」时，才对**没有 UserChoice** 的扩展名写入 `.ext` 默认 ProgID；已有 UserChoice 的格式绝不修改。
- 如果 exe 路径变化，需要重新注册，否则 `DefaultIcon` 和打开命令会失效。

### 9.3 设为默认播放器流程

1. 安装或首次运行时，注册 9.2 的全部候选键。
2. 菜单「文件 → 设为默认播放器…」打开 Windows 设置：
   - `Start-Process "ms-settings:defaultapps"`，或 C++ 中 `ShellExecuteW(..., L"ms-settings:defaultapps", ...)`。
3. 设置页中搜索 WxMusic，按文件类型选择。
4. 可选用 `SHOpenWithDialog` 对示例文件弹出「打开方式」，让用户勾选「始终使用此应用」。
5. 启动时用 `AssocQueryStringW(ASSOCSTR_EXECUTABLE, ext, "open", ...)` 检查当前默认程序；如果未指向 WxMusic，不做强制修改，只在菜单/状态中提供引导。
6. 「设为默认播放器…」可提供两个动作：
   - **设置未指定格式**：逐个检查 `FileExts\.ext\UserChoice`；不存在时把 `.ext` 默认值写成 WxMusic ProgID；存在时跳过并列出需要手动选择的格式。
   - **打开系统设置**：调用 `ms-settings:defaultapps`，由用户完成剩余选择。

**不要**：

- 不循环弹窗要求设为默认。
- 不修改系统 `UserChoice`。
- 不删除用户已有的默认应用注册。

### 9.4 图标资源

平面图标设计：

- 应用图标：`#0067C0` 圆角方块 + 白色播放三角。
- 文件图标：白色文档 + 右上折角 + 播放三角 + 底部色带。
- 48px 及以上显示格式文字，小尺寸只保留色带，保证 16px 可区分。
- 无渐变、无阴影、无第三方字体。

颜色：

| 图标 | 颜色 |
|---|---|
| 应用 / MP3 / 通用音频 | `#0067C0` |
| WAV | `#0F7B6C` |
| FLAC | `#7A4DBF` |
| M4A | `#C2410C` |
| AAC | `#B42318` |
| WMA | `#2E7D32` |
| OGG | `#8A6D00` |

资源 ID（与 `DefaultIcon` 一致）：

| ID | 文件 | 用途 |
|---|---|---|
| 1 | `assets/icons/app/wxmusic.ico` | 应用图标 |
| 2 | `assets/icons/files/mp3.ico` | `.mp3` |
| 3 | `assets/icons/files/wav.ico` | `.wav` |
| 4 | `assets/icons/files/flac.ico` | `.flac` |
| 5 | `assets/icons/files/m4a.ico` | `.m4a` |
| 6 | `assets/icons/files/aac.ico` | `.aac` |
| 7 | `assets/icons/files/wma.ico` | `.wma` |
| 8 | `assets/icons/files/ogg.ico` | `.ogg` |
| 9 | `assets/icons/files/audio.ico` | 通用音频 |

在 `app.rc` 中：

```rc
#include "../../assets/icons/icons.rc"
```

或复制图标到资源目录后保持同样的 ID 顺序。`icons.rc` 的路径需要按实际工程结构微调，确保 `rc.exe` 能找到文件。

图标规格：

- ICO 包含 16 / 20 / 24 / 32 / 40 / 48 / 64 / 128 / 256。
- 使用 PNG 压缩的 ICO，目标 Windows 10/11。
- 预览：`assets/icons/preview.png`。
- 说明：`assets/icons/README.md`。

![WxMusic 图标预览](assets/icons/preview.png)

重新生成：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/generate-icons.ps1
```

### 9.5 开发期注册脚本

`tools/register-file-associations.ps1`：

```powershell
# 预演，不写注册表
powershell -NoProfile -ExecutionPolicy Bypass -File tools/register-file-associations.ps1 `
  -ExePath "C:\path\to\WxMusic.exe" -IconsDir "assets\icons\files" -DryRun

# 使用独立 ico 文件注册
powershell -NoProfile -ExecutionPolicy Bypass -File tools/register-file-associations.ps1 `
  -ExePath "C:\path\to\WxMusic.exe" -IconsDir "assets\icons\files"

# 注册并对尚未产生 UserChoice 的格式尝试设为默认
powershell -NoProfile -ExecutionPolicy Bypass -File tools/register-file-associations.ps1 `
  -ExePath "C:\path\to\WxMusic.exe" -SetDefaultWhereUnset

# 使用 exe 内嵌图标并打开默认应用设置
powershell -NoProfile -ExecutionPolicy Bypass -File tools/register-file-associations.ps1 `
  -ExePath "C:\Program Files\WxMusic\WxMusic.exe" -OpenSettings

# 移除本应用创建的关联键
powershell -NoProfile -ExecutionPolicy Bypass -File tools/register-file-associations.ps1 -Unregister
```

正式程序在 C++ 中实现同样的注册逻辑，不依赖 PowerShell。

### 9.6 文件关联测试

- [ ] 7 种扩展名都出现在「打开方式」中。
- [ ] 「默认应用」列表中出现 WxMusic。
- [ ] 资源管理器显示对应格式图标，16px 下可区分。
- [ ] 双击文件启动并播放。
- [ ] 已有实例时双击文件，路径转交给已有窗口。
- [ ] 路径包含空格、中文、日文、emoji 时正常。
- [ ] 卸载/`-Unregister` 后只移除 WxMusic 的键。
- [ ] 修改默认应用后，WxMusic 不尝试改回。
- [ ] 图标缓存刷新后显示新图标：`ie4uinit.exe -show`。
- [ ] 文件能关联但系统缺少解码器时，给出明确播放错误。

---

## 十、测试与验收

### 9.1 核心逻辑测试（控制台测试工程）

使用自写 `assert` 测试，不引入测试框架。

- 播放列表：空表、单曲、多曲；添加、插入、删除、清空。
- 删除当前曲后的索引调整：中间、末尾、唯一曲。
- 四种模式的 `NextIndex` / `PrevIndex`。
- 随机模式：不连续重复；上一首优先回退历史。
- 单曲模式：索引不变，重播。
- 顺序模式末曲停止；循环模式回绕。
- 播放列表文件：正常读写、坏行跳过、版本不匹配、转义字符。
- LRC：多时间戳、offset、空行、无时间标签、边界查找。
- LRC 编码：UTF-8 BOM、UTF-16 BOM、无 BOM UTF-8、ANSI。
- 歌词当前行：首行前、行间、末行后、空歌词。

### 9.2 媒体集成测试

| 项目 | 检查 |
|---|---|
| 格式矩阵 | MP3 / WAV / FLAC / M4A / AAC / WMA，记录系统是否支持 |
| 文件异常 | 不存在、无权限、空文件、损坏文件、被占用 |
| 长路径 | > 260 字符路径 |
| Unicode | 中文、日文、emoji 文件名与标签 |
| 快速切歌 | 连续下一首/上一首 50 次，无崩溃、无错位 |
| Seek | 0、中间、末尾、超出范围 |
| ENDED | 每首结束自动续播符合模式 |
| 设备 | 播放中切换/拔出音频设备，不崩溃并提示 |
| URL（P2） | 有效、404、超时、重定向 |

### 9.3 UI 手工测试

- 浅色/深色、100%/150%/200% DPI、高对比度。
- 键盘走查：Tab 顺序、空格、方向键、Enter、Delete、Esc。
- 空列表、单曲、1000 首列表。
- 播放列表窗口最小化/还原、位置恢复、多显示器。
- 桌面歌词拖动、锁定、重置、全屏应用之上。
- 长时间播放 2 小时，内存与 UI 响应正常。

### 9.4 性能目标

| 指标 | 目标 |
|---|---|
| 冷启动 | < 1 秒（不含杀毒软件影响） |
| 打开 1000 首文件夹 | UI 不阻塞；扫描后台完成 |
| 切歌响应 | < 200ms 进入 LOADING |
| 常驻内存 | 1000 首列表 < 150 MB |
| 播放时 CPU | 空闲界面 < 3%（不含解码） |

---

## 十一、里程碑

| 阶段 | 交付物 | 退出标准 |
|---|---|---|
| M0 骨架 | VS 工程、`WinMain`、主窗口、菜单、状态栏、COM/MF 初始化、图标资源 | 能启动、能退出、无泄漏报告 |
| M1 播放核心 | 打开文件、播放/暂停、进度、seek、音量、ENDED 自动续播 | 本地单文件可完整播放 |
| M2 列表与持久化 | 播放列表窗口、拖放、四种模式、注册表与列表文件 | 重启后列表/音量/模式恢复 |
| M3 信息与歌词 | 元数据、封面、LRC、桌面歌词 | 有/无歌词场景均正常 |
| M4 系统集成 | 单实例、命令行、快捷键、深色模式、DPI、无障碍、文件关联、默认应用引导 | UI 与关联验收清单通过 |
| M5 增强（P2） | URL、倍速、托盘、任务栏按钮、媒体键 | 可选，不影响 M0-M4 |

---

## 十二、风险与边界

| 风险 | 影响 | 应对 |
|---|---|---|
| 系统缺少解码器 | 某些格式无法播放 | 明确提示；不内置第三方解码器；提供格式支持说明 |
| Windows N 版本 | 无 Media Foundation | 提示安装 Media Feature Pack |
| 引擎回调线程不确定 | 跨线程 UI 崩溃 | 回调只入队 + `PostMessage`，UI 线程统一处理 |
| 自定义绘制在高 DPI 下模糊 | 视觉质量差 | 按 DPI 缩放、使用系统字体、双缓冲 |
| 长路径/特殊字符 | 打开失败 | manifest `longPathAware`、`\\?\` 前缀、Unicode API |
| 无第三方 JSON/SQLite | 存储格式需自维护 | 版本化文件 + 转义 + 原子写入 + 容错读取 |
| 大目录扫描 | UI 卡顿 | 工作线程递归扫描，完成后一次性更新列表 |
| 第三方图标字体缺失 | 图标空白 | GDI 绘制回退 |
| Windows 默认应用保护 | 无法静默设为默认 | 只注册候选与 Capabilities，引导用户到系统设置 |
| 资源管理器图标缓存 | 修改后仍显示缓存图标 | 调用 `SHChangeNotify`，必要时提示 `ie4uinit.exe -show` |
| 关联残留 | 卸载后仍出现在打开方式 | 卸载时删除 ProgID、Applications、Capabilities、OpenWithProgids |
| 16px 格式图标辨识度 | 小尺寸看不清文字 | 小尺寸只保留色带，文字在 48px 以上显示 |
| exe 路径变化 | 关联指向过期路径 | 启动时检测并重新注册候选；不修改用户默认选择 |
| 在线播放受网络/DRM 影响 | 播放失败 | P2 功能，明确错误分类，不承诺 DRM 内容 |

---

## 十三、待确认决策

以下为建议默认值，实施前可调整：

1. **URL 播放**：建议放 P2，不进入 MVP。
2. **文件夹导入**：建议递归扫描，工作线程执行。
3. **播放列表数量**：MVP 只维护一个当前列表；多列表保存放 P2。
4. **启动恢复**：恢复列表与选中曲目不自动播放；恢复音量/模式/窗口位置。
5. **主题**：只跟随系统，不提供手动切换。
6. **托盘**：放 P2，MVP 只用主窗口与任务栏。
7. **文件关联范围**：首版注册 `.mp3 .wav .flac .m4a .aac .wma .ogg`，写入 HKCU，不要求管理员权限。
8. **默认播放器**：注册候选；对没有 UserChoice 的格式可在用户确认后安全设为默认；已有用户选择的格式只引导到系统设置，不静默改写。
9. **图标资源**：固定 1-9 的资源 ID；应用、7 种格式、通用音频各一个 ICO。
