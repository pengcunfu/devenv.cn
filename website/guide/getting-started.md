# 快速开始

## 下载与安装

1. 打开 [GitHub Releases](https://github.com/pengcunfu/devenv.cn/releases/latest)
2. 选择下载方式：
   - **安装版（推荐）**：`DevEnv-<ver>-win-x64-setup.exe`，按向导安装到当前用户目录（`%LOCALAPPDATA%\Programs\DevEnv`），无需管理员权限
   - **便携版**：`DevEnv-<ver>-win-x64.zip`，解压到任意可写目录（例如 `D:\Tools\DevEnv`）
3. 目标机安装 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)（程序不携带运行时；安装程序会检测并提示）
4. 从开始菜单、桌面快捷方式或解压目录运行 `燧岚开发盒子.exe`

> 当前版本 **v1.4.0**：[安装程序](https://github.com/pengcunfu/devenv.cn/releases/download/v1.4.0/DevEnv-1.4.0-win-x64-setup.exe) · [便携包](https://github.com/pengcunfu/devenv.cn/releases/download/v1.4.0/DevEnv-1.4.0-win-x64.zip)。

::: tip
安装版与便携版都支持应用内更新：打开主窗口菜单「帮助 → 关于与帮助」可检查并自动升级；Office 结构化预览、OCR 与语音引擎在第一次使用或「设置 → 服务与模型」中按需下载。
:::

## 运行

解压后运行 `燧岚开发盒子.exe`（进程名 `燧岚开发盒子`）。启动后直接显示**主窗口（启动器）**；收起后驻留托盘，可用单击托盘图标、右键「显示主窗口」或 `Ctrl+Alt+D` 重新打开，`Ctrl+Space` 打开熔岩剪贴板、`Alt+Space` 打开熔岩翻译，主界面菜单栏的「设置」打开设置对话框，关于与帮助从「帮助」菜单以独立模态框打开（快捷键均可在「设置 → 快捷键」修改）。开发环境与熔岩环境直接显示在主窗口内容区（菜单栏下方的工具栏可切换工作区），网络 / 进程 / 服务监控、端口管理、网络测速等功能从启动器顶部「内置工具」菜单以**独立窗口**打开，Windows 系统工具从「系统工具」菜单打开，JSON / Hosts / 编码等小工具从「实用工具」菜单打开。首次运行会在用户文档目录生成数据：

`文档\FNSoftware\DevEnv\`

| 文件 | 说明 |
|------|------|
| `data.json` | 主程序业务数据与偏好（托盘、自启等） |
| `config.json` | 熔岩环境模块配置 |
| `icons\` | 应用/网站图标缓存 |
| `logs\` | 开发环境服务的运行日志 |

::: tip
用户数据保存在文档目录，升级 / 重装不会丢失。
:::

## 界面概览

- **主窗口（启动器）**：单击托盘、右键「显示主窗口」或 `Ctrl+Alt+D` 打开默认 960 × 680 DIP、水平垂直居中的启动器（使用 Windows 默认窗口边框与标题栏，可最大化 / 最小化，内容配色与 Windows 11 开始菜单一致并跟随系统浅 / 深色，打开与收起直接显示、隐藏），顶部菜单栏按分类收纳全部工具：「系统工具」是 Windows 管理程序，「内置工具」是监控 / 窗口入口，「实用工具」是 JSON / Hosts / 编码 / 图像 / WxImage / WxMusic / WxVideo / WxNote / WiFi 密码查看器等小工具；菜单栏下方的工具栏切换「开发环境 / 熔岩环境」工作区并管理开发环境服务，熔岩页的「工具」下拉菜单提供应用目录 / 下载缓存 / 数据目录 / 环境变量 / 官方文档，内容区显示当前工作区；单击菜单项即启动，`Esc` 关闭，`F5` 刷新
- **文件快速预览**：在资源管理器或桌面选中文件按空格预览；选中文件夹按空格会打开内置文件管理器，可导航目录、双击文件夹进入、双击文件继续预览，标题栏左右箭头返回上一项
- **托盘与全局热键**：单击托盘打开主窗口；`Ctrl+Space` 打开熔岩剪贴板、`Alt+Space` 打开熔岩翻译（并自动填充剪贴板文本）；快捷键可在「设置 → 快捷键」统一修改
- **开发环境**：主窗口内容区即可配置、启停自定义后台服务并访问目录
- **熔岩环境**：主窗口工具栏切到「熔岩环境」后即可管理绿色版进程、软件下载与镜像配置（见 [熔岩快速开始](./lava/getting-started.md)）
- **熔岩翻译**：网页翻译站，按 `Alt+Space` 或从托盘右键菜单打开（见 [翻译快速开始](./translator/getting-started.md)）
- **网络监控**：按进程查看连接与速率（见 [网络监控快速开始](./networkwatch/getting-started.md)）
- **端口管理 / 网络测速**：各自独立工具窗，从「内置工具 → 监控」进入
- **进程监控**：实时 CPU / 内存、搜索排序与结束进程（见 [进程监控快速开始](./processwatch/getting-started.md)）
- **服务监控**：Windows 服务启停、启动类型与依赖查看，替代系统服务面板（见 [服务监控快速开始](./servicewatch/getting-started.md)）
- **熔岩剪贴板**：文本/图片历史，按 `Ctrl+Space` 或从托盘右键菜单打开（见 [剪贴板快速开始](./clipboard/getting-started.md)）
- **设置**：从主窗口菜单栏的「设置」打开，窗口与主窗口同尺寸同位置，包含常规选项、快捷键、语音与截屏、服务与模型四个页签
- **关于与帮助**：从主窗口菜单栏的「帮助 → 关于与帮助」打开独立模态框，包含产品信息、检查更新与帮助文档入口

## 常见问题

**SmartScreen / 杀毒软件拦截？**  
未签名安装器可能被 Windows SmartScreen 提示，选择「仍要运行」即可；可添加信任或使用 [从源码构建](./build.md) 自行编译。

**需要 32 位版本？**  
当前 Release 仅提供 win-x64；如有需求可在 [Issues](https://github.com/pengcunfu/devenv.cn/issues) 中反馈。

## 下一步

- [功能概览](./features.md)
- [配置说明](./configuration.md)
- [版本发布](./releases.md)
- [开源协议](./license.md)
