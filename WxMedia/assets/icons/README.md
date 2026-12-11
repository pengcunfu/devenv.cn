# WxMedia 图标资产（临时名称）

平面风格图标：蓝色圆角方块 + 白色图形。无渐变、无阴影、无第三方字体。

- 音频：白色播放三角
- 图片：白色太阳 + 山形
- 视频：白色画框 + 播放三角
- 文本：白色文档 + 彩色文字行

## 目录

```
assets/icons/
  app/
    wxmusic.svg           矢量源文件
    wxmusic-1024.png      展示/商店用大图
    wxmusic-256.png       预览
    wxmusic.ico           多尺寸应用图标（16-256）
  files/
    audio.*               通用音频文件图标
    mp3.*  wav.*  flac.*  m4a.*  aac.*  wma.*  ogg.*
  image/
    wximage.*             WxImage 应用图标
    jpg.* png.* gif.* bmp.* webp.* tif.* ico.*
  video/
    wxvideo.*             WxVideo 应用图标
    mp4.* mov.* avi.* wmv.* mkv.*
  note/
    wxnote.*              WxNote 应用图标
    txt.* log.* ini.* md.*
  preview.png             音频图标预览（96/32/16）
  icons.rc                音频图标资源脚本（参考）
```

每个格式目录项包含：

- `.svg`：矢量源，可继续编辑。
- `-256.png`：256×256 PNG。
- `.ico`：包含 16 / 20 / 24 / 32 / 40 / 48 / 64 / 128 / 256 多尺寸，PNG 压缩。

## 设计与颜色

| 图标 | 颜色 |
|---|---|
| 应用 | `#0067C0` |
| MP3 | `#0067C0` |
| WAV | `#0F7B6C` |
| FLAC | `#7A4DBF` |
| M4A | `#C2410C` |
| AAC | `#B42318` |
| WMA | `#2E7D32` |
| OGG | `#8A6D00` |
| 通用音频 | `#0067C0` |
| WxImage | `#0067C0` |
| JPG | `#0067C0` |
| PNG | `#0F7B6C` |
| GIF | `#7A4DBF` |
| BMP | `#C2410C` |
| WebP | `#B42318` |
| TIFF | `#2E7D32` |
| ICO | `#8A6D00` |
| WxVideo | `#0067C0` |
| MP4 | `#0067C0` |
| MOV | `#0F7B6C` |
| AVI | `#7A4DBF` |
| WMV | `#C2410C` |
| MKV | `#B42318` |
| WxNote | `#0067C0` |
| TXT | `#0067C0` |
| LOG | `#0F7B6C` |
| INI | `#7A4DBF` |
| MD | `#C2410C` |

音频格式图标为白色文档 + 右上折角 + 播放三角 + 底部色带；图片格式图标为白色文档 + 图片场景 + 底部色带；视频格式图标为白色文档 + 彩色画框/播放三角 + 底部色带；文本格式图标为白色文档 + 彩色文字行 + 底部色带。48px 及以上显示格式文字，小尺寸只保留色带，保证 16px 下仍可区分。

## exe 资源索引

`icons.rc` 按以下顺序定义，资源 ID 与注册表 `DefaultIcon` 对应：

| ID | 资源 | 用途 |
|---|---|---|
| 1 | app/wxmusic.ico | 应用图标 |
| 2 | files/mp3.ico | `.mp3` |
| 3 | files/wav.ico | `.wav` |
| 4 | files/flac.ico | `.flac` |
| 5 | files/m4a.ico | `.m4a` |
| 6 | files/aac.ico | `.aac` |
| 7 | files/wma.ico | `.wma` |
| 8 | files/ogg.ico | `.ogg` |
| 9 | files/audio.ico | 通用音频 |

WxImage 资源（`apps/WxImage/resource/icons.rc`）：

| ID | 资源 | 用途 |
|---|---|---|
| 1 | image/wximage.ico | WxImage 应用图标 |
| 2 | image/jpg.ico | `.jpg` `.jpeg` `.jfif` |
| 3 | image/png.ico | `.png` |
| 4 | image/gif.ico | `.gif` |
| 5 | image/bmp.ico | `.bmp` |
| 6 | image/webp.ico | `.webp` |
| 7 | image/tif.ico | `.tif` `.tiff` |
| 8 | image/ico.ico | `.ico` |

WxVideo 资源（`apps/WxVideo/resource/icons.rc`）：

| ID | 资源 | 用途 |
|---|---|---|
| 1 | video/wxvideo.ico | WxVideo 应用图标 |
| 2 | video/mp4.ico | `.mp4` `.m4v` |
| 3 | video/mov.ico | `.mov` |
| 4 | video/avi.ico | `.avi` |
| 5 | video/wmv.ico | `.wmv` |
| 6 | video/mkv.ico | `.mkv` |

WxNote 资源（`apps/WxNote/resource/icons.rc`）：

| ID | 资源 | 用途 |
|---|---|---|
| 1 | note/wxnote.ico | WxNote 应用图标 |
| 2 | note/txt.ico | `.txt` |
| 3 | note/log.ico | `.log` |
| 4 | note/ini.ico | `.ini` |
| 5 | note/md.ico | `.md` |

当前 `apps/WxMusic/resource/app.rc` 通过同目录的 `icons.rc` 引用这些文件：

```rc
#include "resource.h"
#include "icons.rc"
```

`apps/WxMusic/resource/icons.rc` 使用 `../../../assets/icons/...` 指向仓库共享图标。如果移动 exe 的资源目录，保持相对层级或把图标复制进资源目录。注册表默认图标写成：

```text
"C:\Program Files\WxMusic\WxMusic.exe",-2
```

负数表示资源 ID：`-1` 应用，`-2` MP3，`-3` WAV，依此类推。正数则表示零基图标序号，不要混用。

## 重新生成

需要 Windows PowerShell 5.1+ 与 System.Drawing（系统自带）：

```powershell
# 音频图标
powershell -NoProfile -ExecutionPolicy Bypass -File tools/generate-icons.ps1

# 图片图标
powershell -NoProfile -ExecutionPolicy Bypass -File tools/generate-image-icons.ps1

# 视频图标
powershell -NoProfile -ExecutionPolicy Bypass -File tools/generate-video-icons.ps1

# 文本图标
powershell -NoProfile -ExecutionPolicy Bypass -File tools/generate-note-icons.ps1
```

脚本会覆盖 `assets/icons/` 下对应目录的 PNG、ICO、SVG 与预览图。

## 文件关联

开发期可直接使用独立 `.ico` 文件验证：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/register-file-associations.ps1 `
  -ExePath "C:\path\to\WxMusic.exe" `
  -IconsDir "assets\icons\files" `
  -DryRun
```

去掉 `-DryRun` 写入 `HKCU\Software\Classes`。正式发布建议把图标嵌入 exe、使用资源 ID，脚本不传 `-IconsDir` 即可：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/register-file-associations.ps1 `
  -ExePath "C:\Program Files\WxMusic\WxMusic.exe"

# WxNote 文本格式
powershell -NoProfile -ExecutionPolicy Bypass -File tools/register-file-associations.ps1 `
  -App note -ExePath "C:\Program Files\WxNote\WxNote.exe"
```

Windows 10/11 不允许程序静默把自己设为默认播放器。注册完成后需要在「设置 > 应用 > 默认应用」中由用户选择 WxMusic。脚本加 `-OpenSettings` 可直接打开设置页。

若只想对**尚未产生 UserChoice** 的格式尝试设为默认，可加：

```powershell
-SetDefaultWhereUnset
```

已有用户选择的格式会被跳过，不会覆盖。

## 图标缓存

修改关联或图标后，如果资源管理器仍显示旧图标，可执行：

```powershell
ie4uinit.exe -show
```

或重启资源管理器。
