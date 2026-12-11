# WxNote 记事本设计

## 目标

用原生 Win32 实现一个可替代 Windows 系统记事本的纯文本编辑器：

- 轻量：不引入第三方运行时库，仅依赖系统 RichEdit、通用对话框和 Shell。
- 纯文本：只编辑和保存文本，不产生富文本格式。
- 编码友好：能识别常见 BOM，保留原编码和换行符，避免打开再保存后内容变化。
- 与套件一致：共享 `wxcore` / `wxui`，沿用单实例、日志、窗口位置、文件关联模式。

## 非目标

首版不做打印、多窗口、Markdown 预览、语法高亮、富文本排版、云同步。
按套件约定，WxNote 当前是单实例单窗口：第二次启动会把文件转交给已有窗口。

## 模块

```
libs/wxnote/
  TextFile.h/.cpp      编码探测、解码、编码、换行符检测与转换、清洗
apps/WxNote/
  main.cpp             进程入口、单实例、消息循环
  NoteWindow.h/.cpp    主窗口、RichEdit、菜单、文件、设置、查找
  NoteDialogs.h/.cpp   查找/替换（无模式）、转到行（模式）
  NoteSettings.h/.cpp  注册表设置与最近文件
  FileText.h/.cpp      文件读取/写入、错误文本
  resource/            菜单加速键、对话框、图标、manifest、版本信息
```

`wxnote` 不依赖 UI，可被 `WxNoteTests` 直接测试。

## 编辑器选型

使用 RichEdit 4.1：

- 动态加载 `Msftedit.dll`，窗口类 `MSFTEDIT_CLASS`（`RICHEDIT50W`）。
- `EM_SETTEXTMODE` 设置为 `TM_RICHTEXT | TM_MULTILEVELUNDO | TM_MULTICODEPAGE`。
  使用 rich 模式是为了让字体、文字颜色和深色主题生效；为保持纯文本语义，所有富文本入口都被拦截：
  - 子类化拦截 `WM_PASTE` 和 Ctrl+V，只从剪贴板取 `CF_UNICODETEXT`（回退 `CF_TEXT`），插入纯文本。
  - 拦截 Ctrl+B/I/U，避免 RichEdit 改变字符格式。
  - 右击使用自建菜单（撤销/重做/剪切/复制/粘贴/删除/全选），不启用 RichEdit 的富文本上下文菜单。
  - 设置 `ES_NOOLEDRAGDROP`，避免 OLE 富文本拖放；文件拖放走 `WM_DROPFILES`。
- `EM_SETUNDOLIMIT` 允许多级撤销；`EM_EXLIMITTEXT` 上限 128M 字符（64 MB 文件全为 LF 时，CRLF 归一化后约为 128M 字符）。
- 保存时始终用 `EM_GETTEXTEX` + `GT_USECRLF` 取纯文本，富文本格式不会写入文件。
- 自动换行：`EM_SETTARGETDEVICE`；水平滚动条：`EM_SHOWSCROLLBAR`。
- 缩放：`EM_SETZOOM`，只改变显示，不改变保存内容。
- 字体/文字颜色：`CHARFORMAT2W` + `SCF_ALL/SCF_DEFAULT`；主题变化只更新颜色。
- 背景：`EM_SETBKGNDCOLOR`。

不使用普通 `EDIT` 的原因：撤销层级、查找、缩放、主题文字颜色和大文本处理都更弱。

## 编码与换行符

探测顺序：

1. UTF-8 BOM `EF BB BF` → UTF-8 BOM
2. UTF-16 LE BOM `FF FE` → UTF-16 LE
3. UTF-16 BE BOM `FE FF` → UTF-16 BE
4. 严格 UTF-8 校验通过 → UTF-8（无 BOM）
5. 否则 → ANSI（`CP_ACP`）

加载时：

- 去掉 BOM。
- `\0`、孤立代理项替换为 `U+FFFD`。
- CRLF / LF / CR 统一转换为 CRLF 交给编辑器；记录原文件的主导换行符。

保存时：

- 按菜单选择的编码和换行符输出。
- UTF-8 BOM / UTF-16 LE/BE 写 BOM；UTF-8 默认不写 BOM。
- ANSI 无法表示全部字符时提示改用 UTF-8，不静默丢字。
- 新文档默认 UTF-8 + CRLF。

首版不处理 UTF-16 无 BOM 的启发式检测；这类文件会按 ANSI/UTF-8 打开，需要用户另存或后续增强。

## 主要功能

### 文件

- 新建、打开、保存、另存为
- 命令行打开、拖放打开、单实例转发
- 只读文件保存时引导另存为
- 最近使用最多 10 个
- 设为默认记事本：注册 `.txt .log .ini .md` 候选，并打开系统“默认应用”设置

### 编辑

- 撤销 / 重做（RichEdit 多级）
- 剪切 / 复制 / 粘贴（粘贴强制纯文本）
- 删除、全选、插入时间/日期
- 查找 / 查找下一个 / 替换 / 全部替换
- 转到行

查找规则：

- 区分大小写、全字匹配、循环查找、向上/向下。
- 从当前选区之后/之前开始；未找到且允许循环时从另一端再找。
- “替换”仅在当前选区确实匹配时替换，否则先找下一个。
- “全部替换”从文档头循环，按替换后的选区位置推进，避免死循环。

### 格式与视图

- 自动换行
- 字体（系统字体对话框）
- 编码：ANSI / UTF-8 / UTF-8 BOM / UTF-16 LE / UTF-16 BE
- 换行符：Windows (CRLF) / Unix (LF) / Mac (CR)
- 缩放：10% - 500%，Ctrl+滚轮
- 状态栏：行列/选中字符数、编码、换行符、缩放

## 快捷键

| 快捷键 | 功能 |
|---|---|
| Ctrl+N | 新建 |
| Ctrl+O | 打开 |
| Ctrl+S | 保存 |
| Ctrl+Shift+S | 另存为 |
| Ctrl+Z / Ctrl+Y | 撤销 / 重做 |
| Ctrl+X / C / V / A | 剪切 / 复制 / 粘贴 / 全选 |
| Ctrl+F | 查找 |
| F3 | 查找下一个 |
| Ctrl+H | 替换 |
| Ctrl+G | 转到行 |
| F5 | 插入时间/日期 |
| Ctrl++ / Ctrl+- / Ctrl+0 | 放大 / 缩小 / 恢复 100% |
| Ctrl+滚轮 | 缩放 |

## 设置与运行数据

`HKCU\Software\WxNote\Editor`：

- 窗口位置/大小/显示状态（`wxcore::WindowPlacement`）
- `FontFace`、`FontPointTenths`、`FontWeight`、`FontItalic`、`FontCharset`
- `WordWrap`、`Zoom`、`StatusBar`
- `Recent`（`REG_MULTI_SZ`）

日志：`%LOCALAPPDATA%\WxNote\logs\app.log`

## 文件关联

| 扩展 | ProgID | 图标资源 |
|---|---|---|
| `.txt` | `WxNote.txt` | 2 |
| `.log` | `WxNote.log` | 3 |
| `.ini` | `WxNote.ini` | 4 |
| `.md` | `WxNote.md` | 5 |

图标由 `tools/generate-note-icons.ps1` 生成到 `assets/icons/note/`。
注册脚本：`tools/register-file-associations.ps1 -App note`。

## 已知限制

- 无打印。
- 单窗口；不能同时并排编辑两个文档。
- 无 UTF-16 无 BOM 检测、无二进制文件提示、无大文件异步加载。
- 单文件读取上限 64 MB；超过时提示不支持打开，避免一次性占用过多内存。
- 编码切换会标记文档已修改，因为保存后的字节会变化。
- 深色主题下 RichEdit 的滚动条/IME 界面仍由系统绘制，可能保持浅色。
