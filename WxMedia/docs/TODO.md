# 剩余工作清单

> 使用方式：按 ID 逐项实现，完成一项把 `[ ]` 改成 `[x]`，并同步更新 README / 架构文档。
> 优先级：P0 必须优先，P1 完整体验，P2 可选增强。
> 规模：S 约半天内，M 约 1-2 天，L 需要先做技术验证。

## 当前基线

| 程序 | 已完成 | 未完成 |
|---|---|---|
| `WxImage` | 打开图片/文件夹、拖放、命令行、WIC 解码、上一张/下一张、适应窗口/原始大小、滚轮缩放、拖动平移、旋转、全屏、幻灯片、状态栏、图片格式关联、图标、单实例、窗口位置恢复 | GIF 动画、EXIF 方向、大图限制、幻灯片配置、测试 |
| `WxMusic` | 播放、播放列表、四种模式、封面、LRC、桌面歌词、持久化、单实例、音频关联 | 文件夹导入、URL、倍速、托盘/任务栏、多播放列表、列表重排/搜索 |
| `WxVideo` | Media Engine HWND 播放、打开/拖放/命令行、seek/音量、全屏、控制条、单实例、错误提示、视频格式关联与图标 | 音轨、字幕、倍速 UI、截图、画中画 |
| `WxNote` | RichEdit 纯文本编辑、编码/换行符、查找替换、转到行、时间日期、字体/换行/缩放、主题、最近文件、单实例、文本格式关联与图标 | 打印、多窗口、二进制文件识别、大文件异步加载 |
| 共享层 | `wxcore`、`wxui`、`wxaudio`、`wximage`、`wxvideo`、`wxnote`、CMake 静态库、`SingleInstance`、窗口位置、日志轮转、共享版本号、通用关联脚本、CMakePresets | MSVC 验证 |
| 发布 | 本机构建脚本 / `cmake --preset` | CI、安装器、卸载、默认应用引导、格式矩阵、正式命名 |

---

## 一、工程与构建（P0）

- [ ] **S01 MSVC 构建验证**
  - 用 VS2022 + Windows 10/11 SDK 构建四个 exe。
  - 修复 MinGW 与 MSVC 的头文件/链接差异。
  - 验收：`WxImage.exe`、`WxMusic.exe`、`WxVideo.exe`、`WxNote.exe`、`WxMusicCoreTests.exe`、`WxNoteTests.exe` 全部生成，无编译警告。
  - 文件：`CMakeLists.txt`、`libs/*/CMakeLists.txt`、`apps/*/CMakeLists.txt`
  - 备注：当前开发机未装 MSVC；`vs2022-x64` 预设已备好，有 VS2022 后直接验证。

- [x] **S02 增加 CMakePresets.json**
  - 预设 `vs2022-x64`、`mingw-release`、`debug`。
  - 验收：一条 `cmake --preset` + `cmake --build --preset` 完成构建。
  - 文件：`CMakePresets.json`

- [x] **S03 通用文件关联脚本**
  - 现有 `tools/register-file-associations.ps1` 只支持 WxMusic 格式。
  - 改成 `-App music|image|video|note` 四种配置，或拆成多个脚本共享函数。
  - 验收：三种应用都能注册/注销，`DefaultIcon` 指向正确资源 ID。
  - 文件：`tools/register-file-associations.ps1`

- [x] **S04 共享单实例模块**
  - 当前只有 WxMusic 有单实例逻辑，WxImage/WxVideo 每次打开新窗口。
  - 在 `wxcore` 增加 `SingleInstance`：命名互斥量、查找窗口、`WM_COPYDATA` 转发命令行路径。
  - 验收：WxImage/WxVideo 第二次启动把文件转交给已有窗口。
  - 文件：`libs/wxcore/include/wxcore/SingleInstance.h`（新建）、`src/SingleInstance.cpp`（新建）

- [x] **S05 通用窗口设置**
  - 当前 `Settings` 在 `wxaudio`，且与音乐字段耦合。
  - 在 `wxcore` 增加窗口位置/大小/最大化状态读写，WxImage/WxVideo 复用。
  - 验收：WxImage 关闭再打开恢复窗口位置；WxMusic 行为不变。
  - 文件：`libs/wxcore`、`libs/wxaudio/Settings.*`、`apps/WxImage/src/ImageViewerWindow.*`

- [x] **S06 日志轮转与级别**
  - 当前日志无限追加。
  - 增加 1 MB 轮转、保留 3 份；错误/信息级别。
  - 验收：日志超过阈值自动轮转，不丢当天重要记录。
  - 文件：`libs/wxcore/src/Log.cpp`

- [x] **S07 共享版本信息**
  - 四个 exe 的 `VERSIONINFO` 目前各自手写。
  - 建立共享版本号头文件/CMake 变量，资源脚本引用。
  - 验收：改一处版本号，四个 exe 文件属性同步。
  - 文件：`CMakeLists.txt`、`apps/*/resource/*.rc`、`version.h`（新建）
  - 备注：四个 exe 的资源脚本均引用根目录 `version.h`。

---

## 二、WxImage 完善

- [ ] **I01 GIF 动画**
  - 使用 WIC 读取多帧和帧延迟，定时切换帧。
  - 支持暂停/继续动画；切换图片时释放定时器。
  - 验收：动态 GIF 正常播放，内存不随播放增长。
  - 文件：`libs/wximage/ImageLoader.*`、`apps/WxImage/src/ImageViewerWindow.*`

- [ ] **I02 EXIF 自动方向**
  - 读取图片方向标签（WIC metadata 或 Shell `PKEY_Photo_Orientation`）。
  - 首次解码时应用方向，避免与手动旋转叠加错误。
  - 验收：手机竖拍照片按正确方向显示；手动旋转仍可用。
  - 文件：`libs/wximage/ImageLoader.*`

- [x] **I03 WxImage 单实例**
  - 接入 S04。
  - 第二次打开图片时，已有窗口切换到新文件。
  - 验收：双击多张图片不会堆积多个 WxImage 进程。
  - 文件：`apps/WxImage/src/main.cpp`、`ImageViewerWindow.*`

- [ ] **I04 超大图片保护**
  - 解码前检查宽高/像素数；超过阈值（例如 100 MP）提示或按比例预缩放。
  - 避免一次性分配超大 DIB 导致卡死/崩溃。
  - 验收：打开 20000×20000 图片有明确提示，不崩溃。
  - 文件：`libs/wximage/ImageLoader.cpp`

- [ ] **I05 幻灯片配置**
  - 间隔可选 2/5/10 秒；循环开关。
  - 记住设置（注册表或通用设置）。
  - 验收：修改间隔后立即生效，重启保留。
  - 文件：`apps/WxImage/src/ImageViewerWindow.*`、`libs/wxcore`/`wxaudio` 设置参考

- [ ] **I06 大文件夹扫描异步化**
  - 当前 `ScanFolder` 在 UI 线程执行，超大目录会卡界面。
  - 改为工作线程扫描，完成后回传列表。
  - 验收：10000 个文件目录打开时 UI 不冻结。
  - 文件：`libs/wximage/ImageLoader.*`、`ImageViewerWindow.*`

- [ ] **I07 全屏与多显示器细节**
  - 在全屏/最大化/普通窗口之间恢复正确位置。
  - 显示器拔插后回到可见区域。
  - 验收：双屏来回拖动后全屏和退出都正常。
  - 文件：`ImageViewerWindow.cpp`

- [ ] **I08 图片缺失/损坏处理**
  - 当前文件被删除/重命名后，下一张/重新打开要给出明确提示。
  - 损坏图片不应卡住导航，允许继续上一张/下一张。
  - 验收：删除当前图片后按下一张正常跳过。
  - 文件：`ImageViewerWindow.cpp`、`ImageLoader.cpp`

- [ ] **I09 缩放质量**
  - 小图放大/大图缩小的平滑度评估；必要时使用 WIC 缩放或 GDI+ 高质量插值。
  - 验收：常见照片在 25%-400% 下无明显锯齿/模糊异常。
  - 文件：`ImageViewerWindow::Paint`、`wximage`

- [x] **I10 图片关联脚本**
  - 接入 S03，给 WxImage 提供命令行注册/注销。
  - 验收：不打开程序也能注册/注销图片格式。
  - 文件：`tools/register-file-associations.ps1`

- [ ] **I11 WxImage 测试**
  - `ScanFolder` 扩展名过滤、排序。
  - WIC 解码每种格式（准备测试夹具）。
  - 旋转后宽高互换。
  - 缩放/适应窗口计算边界。
  - 验收：测试可独立运行，不需要人工点界面。
  - 文件：`tests/`（新建 ImageTests 或扩展现有测试工程）

---

## 三、WxVideo MVP（P0）

- [x] **V01 视频渲染方案验证**
  - 对比 `IMFMediaEngineEx` 无窗口交换链 与 `IMFMediaSession + EVR`。
  - 目标：Win32 窗口内渲染、可全屏、可 seek、支持系统解码器。
  - 产出： `docs/视频渲染选型.md`，明确最终方案与限制。
  - 文件：`libs/wxvideo`
  - 结论：MVP 采用 `IMFMediaEngine` + `MF_MEDIA_ENGINE_PLAYBACK_HWND`。

- [x] **V02 打开与播放视频**
  - 打开文件对话框、拖放、命令行。
  - 播放/暂停/停止、seek、音量/静音。
  - 验收：MP4/H.264 可播放、暂停、拖动进度、调音量。
  - 文件：`libs/wxvideo`、`apps/WxVideo`

- [x] **V03 视频窗口与全屏**
  - 保持宽高比、窗口缩放、双击/ F11 全屏、Esc 退出。
  - 全屏时隐藏菜单/控制条。
  - 验收：16:9/4:3 视频不变形，全屏切换正常。
  - 文件：`apps/WxVideo`

- [x] **V04 播放控制条**
  - 进度、时间、播放/暂停、音量、全屏按钮。
  - 鼠标静止 2 秒后自动隐藏，移动鼠标恢复。
  - 验收：全屏下操作可发现，控制条不遮挡过多画面。
  - 文件：`apps/WxVideo`
  - 备注：进度条 + 时间；播放/音量/全屏走快捷键与菜单，后续可再加显式按钮。

- [x] **V05 错误与解码提示**
  - 文件不存在、格式不支持、缺少解码器、音频设备失败分别提示。
  - 验收：错误信息可读，不崩溃。
  - 文件：`libs/wxvideo`、`apps/WxVideo`

---

## 四、WxVideo 完善（P1/P2）

- [ ] **V06 音轨选择**
  - 列出视频内音频流，切换音轨。
  - 验收：多音轨 MP4 可切换。
- [ ] **V07 SRT 字幕**
  - 自动查找同名 `.srt`，解析并叠加显示。
  - 支持开关、字号/位置基础设置。
  - 验收：UTF-8/ANSI SRT 正常显示，时间同步。
- [ ] **V08 播放倍速**
  - 0.5x-2.0x，声音不变调由系统解码器能力决定。
- [ ] **V09 截图**
  - 保存当前帧为 PNG/JPEG（WIC 编码）。
- [ ] **V10 画中画/置顶**
  - 始终置顶；可选迷你窗口。
- [ ] **V11 单实例与播放列表**
  - 接入 S04；视频列表/上一集/下一集可选。
- [x] **V12 视频格式关联与图标**
  - `.mp4 .m4v .mov .avi .wmv .mkv` 等。
  - 生成 WxVideo 应用图标与格式图标。
  - 菜单「设为默认视频播放器…」走 `wxcore::FileAssociation`；脚本 `-App video` 与程序内格式表/图标索引一致。
- [ ] **V13 视频测试矩阵**
  - 编码、容器、分辨率、音轨、字幕、损坏文件逐项记录。
  - 文件：`docs/视频格式矩阵.md`

---

## 五、WxNote 记事本

- [x] **N01 应用外壳与编辑器**
  - RichEdit 4.1（`Msftedit.dll`）、纯文本语义（rich 模式 + 纯文本粘贴/格式化拦截）、多级撤销、拖放/命令行/单实例、主题与 DPI。
  - 文件：`apps/WxNote`、`libs/wxnote`

- [x] **N02 编码与换行符**
  - ANSI / UTF-8 / UTF-8 BOM / UTF-16 LE/BE 探测与保存；CRLF/LF/CR 保留与切换；ANSI 不可表示时提示改用 UTF-8。
  - 测试：`tests/NoteTests.cpp`

- [x] **N03 文件操作与最近文件**
  - 新建/打开/保存/另存为、只读文件另存为、未保存提示、最近使用（最多 10 个）、窗口位置/字体/缩放持久化。

- [x] **N04 查找替换**
  - 查找/查找下一个/替换/全部替换、区分大小写、全字匹配、循环查找、向上/向下、转到行、插入时间日期。

- [x] **N05 视图与状态**
  - 自动换行、字体、缩放（菜单/Ctrl+滚轮）、四段状态栏、浅色/深色主题。

- [x] **N06 文件关联与图标**
  - `.txt .log .ini .md`、应用/格式图标、`-App note` 注册脚本、程序内“设为默认记事本”。

- [x] **N07 测试**
  - `WxNoteTests` 覆盖编码、BOM、换行符、清洗；自动化冒烟覆盖保存编码、LF 保留、全部替换、单实例转发。

- [ ] **N08 打印（暂缓）**
  - 系统打印对话框、分页、边距；首版按用户决定不做。

- [ ] **N09 多窗口（暂缓）**
  - 当前遵循套件单实例单窗口约定；如后续需要，可增加“新建窗口”并在文档中说明差异。

- [ ] **N10 二进制/超大文件**
  - 非 UTF-16 内容中的 NUL 检测与提示；大文件异步读取或只读预览。

---

## 六、WxMusic 剩余功能

- [ ] **M01 文件夹递归导入**
  - 文件菜单增加“打开文件夹”，后台递归扫描音频。
  - 大目录不阻塞 UI。
  - 文件：`apps/WxMusic/src/MainWindow.*`

- [ ] **M02 URL 播放**
  - 文件菜单“打开 URL”，支持 http/https。
  - Track 增加 `isUrl` 流程、标题回退、错误分类。
  - 验收：可直接播放可访问的音频 URL。
  - 文件：`wxaudio/PlayerEngine`、`MainWindow`

- [ ] **M03 播放倍速**
  - 菜单 0.5x-2.0x，持久化。
  - 文件：`PlayerEngine::SetRate`、`MainWindow`

- [ ] **M04 托盘与任务栏媒体按钮**
  - `Shell_NotifyIcon`、`ITaskbarList3`、`WM_APPCOMMAND`。
  - 验收：最小化到托盘；任务栏缩略图播放/暂停/上一首/下一首。
  - 文件：`MainWindow`、`wxcore`/`wxui`

- [ ] **M05 多播放列表**
  - 保存/切换多个列表；删除/重命名。
  - 文件：`PlaylistStore`、`PlaylistWindow`

- [ ] **M06 播放列表重排与多选**
  - 拖拽排序、Ctrl/Shift 多选删除。
  - 文件：`PlaylistWindow`、`PlaylistModel`

- [ ] **M07 播放列表搜索过滤**
  - 按标题/歌手过滤。
  - 文件：`PlaylistWindow`

- [ ] **M08 歌词增强**
  - 翻译行显示、逐字歌词（如数据存在）。
  - 桌面歌词字体/透明度/锁定行为细化。
  - 文件：`LyricsParser`、`DesktopLyricsWindow`

- [ ] **M09 设置界面**
  - 输出设备、默认音量、歌词开关、启动行为。
  - 注意不要破坏“跟随系统”的默认策略。
  - 文件：`apps/WxMusic`

- [ ] **M10 封面/元数据异步批量加载**
  - 文件夹导入时后台读取元数据与封面，避免阻塞。
  - 文件：`ShellMetadata`、`CoverLoader`、`MainWindow`

---

## 七、套件与发布

- [ ] **X01 确定正式名称**
  - 修改根目录、CMake `project()`、README、文档、安装信息。
  - 注意：ProgID 已注册后改名会导致关联失效，需提供迁移/重新注册。
  - 建议在公开发布前完成。

- [x] **X02 WxVideo 图标**
  - 应用图标 + 视频格式图标，沿用平面风格。
  - 文件：`assets/icons/video/`、`tools/generate-video-icons.ps1`

- [ ] **X03 安装器与卸载**
  - 复制四个 exe、图标资源（若外置）、注册文件关联。
  - 卸载时删除本应用创建的 ProgID/Capabilities，不破坏用户已有默认。
  - 可选：Inno Setup / WiX / 自写 PowerShell 安装脚本。

- [ ] **X04 首次运行默认应用引导**
  - 四个程序分别提示一次，不反复弹窗。
  - 提供“打开默认应用设置”入口。

- [ ] **X05 格式支持矩阵**
  - 记录 WxImage/WxMusic/WxVideo/WxNote 在 Windows 10/11 上实际能处理的格式。
  - 标注 Windows N 版本需要 Media Feature Pack。
  - 文件：`docs/格式支持.md`

- [ ] **X06 CI 与发布**
  - GitHub Actions：MSVC 构建、测试、产物上传。
  - 语义化版本、Release 说明、可选自动更新。
  - 文件：`.github/workflows/`

- [ ] **X07 性能与体积**
  - 打开速度、内存、静态库链接裁剪（`/Gy /OPT:REF /OPT:ICF`）。
  - 记录四个 exe 的体积基线。
  - 文件：`CMakeLists.txt`

- [ ] **X08 崩溃处理与诊断**
  - 未处理异常写日志/minidump（`DbgHelp`，系统组件）。
  - 验收：崩溃时留下可定位信息。

- [ ] **X09 文档收尾**
  - 每个程序的快捷键、菜单、限制、文件关联说明。
  - 更新 `README.md`、`docs/架构.md`、`docs/TODO.md`。

---

## 八、建议实现顺序

1. **S01 MSVC 构建验证**：先确保目标工具链可交付。
2. **S04 单实例 + S03 通用关联脚本**：四个程序共用基础能力。
3. **V01/V02/V03 视频 MVP**：当前缺口最大的产品。
4. **I01/I02/I03 WxImage 动画、EXIF、单实例**：把图片查看器补完整。
5. **N08/N09/N10 WxNote 打印、多窗口、大文件**：按后续需求补齐。
6. **M01/M02/M03 WxMusic 文件夹、URL、倍速**：补齐常用播放能力。
7. **V04-V11 视频完善**：控制条、字幕、音轨（V12 关联与图标已完成）。
8. **M04-M10 音乐完善**：托盘、多列表、搜索、设置。
9. **X01-X09 套件发布**：正式命名、安装器、CI、文档。

## 九、单项完成定义（DoD）

每项任务完成时应满足：

- [ ] 代码编译通过，无新增警告。
- [ ] 相关测试通过；没有测试的补充最小验证步骤。
- [ ] 手动验证主路径 + 一个错误路径。
- [ ] 更新受影响的 README / docs。
- [ ] 不引入第三方运行时库。
- [ ] 不破坏其他程序的现有功能。
- [ ] 文件关联相关改动附带注册/注销验证。

## 十、验证命令

```powershell
cmake --preset mingw-release
cmake --build --preset mingw-release -j 8
.\build-mingw\bin\WxMusicCoreTests.exe
.\build-mingw\bin\WxNoteTests.exe
```

MSVC：

```powershell
cmake --preset vs2022-x64
cmake --build --preset vs2022-x64
```

## 十一、暂不做

以下内容当前不列入计划，避免偏离“轻量、替换系统默认”的目标：

- 图片编辑（裁剪、调色、滤镜）。
- 视频剪辑/转码。
- 在线视频平台、账号、投屏。
- 音乐流媒体服务、歌词在线搜索。
- 富文本排版、Markdown 预览、代码高亮、云同步。
- 皮肤系统、插件市场、云同步。
- 引入 FFmpeg/Qt 等第三方运行时库。
