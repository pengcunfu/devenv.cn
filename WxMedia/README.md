# WxMedia（临时名称）

C++20 / Win32 / MSVC，轻量 Windows 工具集（媒体 + 文本）。四个独立 exe，共享同一套静态库：

| 程序 | 定位 | 状态 |
|---|---|---|
| `WxImage` | 图片查看器 | 基础查看/缩放/平移/旋转/全屏/幻灯片已实现 |
| `WxMusic` | 音乐播放器 | 功能完整 |
| `WxVideo` | 视频播放器 | Media Engine HWND 播放 MVP；格式关联与图标已落地 |
| `WxNote` | 纯文本记事本 | 编辑/编码/查找替换/自动换行/关联已实现 |

> `WxMedia` 是临时工程名，最终名称确定后统一修改目录、CMake `project()` 和安装信息。

架构说明：`docs/架构.md`  
WxMusic 设计文档：`docs/WxMusic-播放器设计.md`  
剩余工作清单：`docs/TODO.md`

![WxMusic](docs/screenshot.png)

## 为什么拆开

- 图片、音乐、视频、文本的交互模型不同，各自一个窗口和一套快捷键。
- 每个 exe 只链接自己需要的库，图片/视频程序不会拖入音频播放列表和歌词代码。
- 单实例、默认应用、文件关联按程序划分，打开图片不会打断正在播放的音乐。
- 共享 `wxcore` / `wxui`，设置、DPI、主题、文件关联、日志只维护一份。

## 目录

```
libs/
  wxcore/       日志、UTF、ComPtr、封面缩略图、文件关联
  wxui/         主题、DPI、通用占位窗口
  wxaudio/      曲目、播放列表、播放模式、Media Foundation 音频、LRC、音乐设置
  wximage/      WIC 解码、文件夹图片扫描
  wxvideo/      Media Engine 视频引擎
  wxnote/       文本编码、换行符、纯文本读写逻辑
apps/
  WxMusic/      音乐播放器外壳 + 资源
  WxImage/      图片查看器外壳
  WxVideo/      视频播放器外壳
  WxNote/       记事本外壳 + 资源
assets/icons/   应用与音/图/视频/文本格式图标、SVG/PNG/ICO
docs/           设计文档、截图、视频选型、WxNote 设计
tests/          播放列表/LRC、文本编码核心测试
tools/          图标生成、文件关联注册脚本
```

## WxVideo 已实现

- 打开视频、拖放、命令行；单实例转发
- Media Foundation Media Engine（HWND 渲染）
- 播放 / 暂停 / 停止、进度拖动、音量 / 静音
- 保持宽高比、F11 / 双击全屏、Esc 退出
- 全屏控制条：鼠标移动显示，静止 2 秒隐藏
- 文件缺失 / 解码错误可读提示
- `.mp4 .m4v .mov .avi .wmv .mkv` 文件关联与「设为默认视频播放器」引导

选型说明：`docs/视频渲染选型.md`  
尚未实现：音轨切换、SRT 字幕、倍速菜单、截图、画中画。

## WxNote 已实现

- 新建 / 打开 / 保存 / 另存为；命令行、拖放、单实例转发
- RichEdit 编辑器：多级撤销/重做、纯文本粘贴、自动换行、字体、缩放
- 编码识别与保存：ANSI / UTF-8 / UTF-8 BOM / UTF-16 LE/BE，保留原换行符（CRLF / LF / CR）
- 查找 / 查找下一个 / 替换 / 全部替换 / 转到行 / 插入时间日期
- 最近使用（最多 10 个）、窗口位置、字体、换行、缩放、状态栏持久化
- 浅色 / 深色主题、Per-Monitor DPI、四段状态栏（行列 / 编码 / 换行 / 缩放）
- `.txt .log .ini .md` 文件关联与“设为默认记事本”引导

首版不做打印和多窗口，窗口模式遵循套件单实例约定。设计说明：`docs/WxNote-记事本设计.md`

## WxImage 已实现

![WxImage](docs/wximage.png)

- 打开图片、打开文件夹、拖放、命令行打开
- WIC 解码 JPG / PNG / BMP / GIF / TIFF / WebP / ICO
- 同目录上一张 / 下一张（循环）
- 适应窗口、原始大小、滚轮缩放、拖动平移、双击切换
- 向左 / 向右旋转
- 全屏（F11 / Enter，Esc 退出）
- 幻灯片（Space，5 秒间隔）
- 状态栏显示文件名、尺寸、缩放比例、序号
- 图片格式关联与「设为默认图片查看器」引导

当前限制：GIF 只显示第一帧；未读取 EXIF 自动方向。已支持单实例与窗口位置恢复。

## WxMusic 已实现

- 打开音频文件（多选）、拖放文件、命令行打开
- 播放 / 暂停 / 停止、上一首 / 下一首
- 顺序 / 循环 / 随机 / 单曲四种模式，播放结束自动续播
- 进度显示、点击拖拽跳转、音量/静音
- 播放列表窗口、持久化
- Shell 属性读取标题 / 歌手 / 专辑 / 时长
- 内嵌封面；无内嵌时回退同目录 `cover.jpg` / `folder.jpg` / `front.jpg` 等
- LRC 歌词（UTF-8/UTF-16/ANSI，多时间戳、offset）
- 桌面歌词：双行、置顶、拖动、锁定、位置持久化
- 单实例、浅色/深色、Per-Monitor DPI、键盘快捷键
- `.mp3 .wav .flac .m4a .aac .wma .ogg` 文件关联与默认应用引导

WxMusic 尚未实现：文件夹递归导入、在线 URL、倍速、托盘/任务栏媒体按钮、多播放列表。

## 构建

> 当前环境没有安装 MSVC，代码已用 MinGW-w64 15.2 完成编译与运行验证。MSVC 工程由 CMake 生成，首次用 VS2022 构建时如遇 SDK 差异按提示补齐。

### 预设（推荐）

```powershell
cmake --preset mingw-release
cmake --build --preset mingw-release -j 8

# 有 VS2022 时：
cmake --preset vs2022-x64
cmake --build --preset vs2022-x64
```

产物：

```
build-mingw\bin\WxImage.exe   # 或 build\bin\（MSVC）
build-mingw\bin\WxMusic.exe
build-mingw\bin\WxVideo.exe
build-mingw\bin\WxNote.exe
build-mingw\bin\WxMusicCoreTests.exe
build-mingw\bin\WxNoteTests.exe
```

MSVC 使用 `/MT` 静态 CRT。版本号统一在根目录 `version.h`。

## 测试

```powershell
cmake --build build-mingw --target WxMusicCoreTests WxNoteTests
.\build-mingw\bin\WxMusicCoreTests.exe
.\build-mingw\bin\WxNoteTests.exe
```

WxMusicCoreTests 覆盖播放列表索引、四种模式、随机不重复、删除/插入当前曲、LRC 多时间戳与 offset。  
WxNoteTests 覆盖 UTF-8/UTF-16 探测、ANSI 回退、BOM、换行符检测与转换、编码往返、NUL/孤立代理项清洗。

## 文件关联

| 程序 | 菜单 | 格式 |
|---|---|---|
| WxMusic | 文件 → 设为默认播放器… | `.mp3 .wav .flac .m4a .aac .wma .ogg` |
| WxImage | 文件 → 设为默认图片查看器… | `.jpg .jpeg .jfif .png .bmp .gif .tif .tiff .webp .ico` |
| WxVideo | 文件 → 设为默认视频播放器… | `.mp4 .m4v .mov .avi .wmv .mkv` |
| WxNote | 文件 → 设为默认记事本… | `.txt .log .ini .md` |

开发期脚本（`-App music|image|video|note`）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/register-file-associations.ps1 `
  -App music -ExePath "build-mingw\bin\WxMusic.exe" -OpenSettings

powershell -NoProfile -ExecutionPolicy Bypass -File tools/register-file-associations.ps1 `
  -App image -ExePath "build-mingw\bin\WxImage.exe"

powershell -NoProfile -ExecutionPolicy Bypass -File tools/register-file-associations.ps1 `
  -App video -ExePath "build-mingw\bin\WxVideo.exe"

powershell -NoProfile -ExecutionPolicy Bypass -File tools/register-file-associations.ps1 `
  -App note -ExePath "build-mingw\bin\WxNote.exe"

powershell -NoProfile -ExecutionPolicy Bypass -File tools/register-file-associations.ps1 `
  -App video -Unregister
```

程序内「设为默认…」走 `wxcore::FileAssociation`，格式表与图标资源 ID 与脚本一致。  
Windows 10/11 不允许程序静默覆盖用户已有的默认应用；仅对尚未产生 UserChoice 的扩展可尝试写入默认 ProgID。

## 运行数据

- WxMusic 设置：`HKCU\Software\WxMusic\Player`
- WxImage 窗口：`HKCU\Software\WxImage\Viewer`
- WxNote 设置 / 最近文件：`HKCU\Software\WxNote\Editor`
- 播放列表：`%APPDATA%\WxMusic\playlist.wxpl`
- 日志：`%LOCALAPPDATA%\WxMusic|WxImage|WxVideo|WxNote\logs\app.log`（超过 1 MB 轮转，保留 3 份）

## 平台要求

- Windows 10 / 11 x64
- WIC（图片）、Media Foundation（音频/视频）、RichEdit 4.1（文本）
- Windows N 版本需要安装 Media Feature Pack
