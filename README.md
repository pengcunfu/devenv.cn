# 燧岚开发盒子

燧岚出品的 Windows 开发环境管理工具。产品显示名、程序集名与进程名均为 **燧岚开发盒子**（`燧岚开发盒子.exe`）；发布资产前缀仍为 **DevEnv**，官网/文档域名 **devenv.cn**。已安装 `Fireneb DevEnv.exe` 的旧版无法跨文件名自动更新，需要一次性下载新包迁移。

[![Release](https://github.com/pengcunfu/devenv.cn/actions/workflows/release.yml/badge.svg)](https://github.com/pengcunfu/devenv.cn/actions/workflows/release.yml)
[![Version](https://img.shields.io/github/v/release/pengcunfu/devenv.cn?label=release)](https://github.com/pengcunfu/devenv.cn/releases/latest)
[![Docs](https://img.shields.io/badge/docs-devenv.cn-blue)](https://devenv.cn/)
[![License: Apache 2.0](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](https://github.com/pengcunfu/devenv.cn/blob/master/LICENSE)

Windows 上的开发环境管理工具：应用与服务集中管理、熔岩绿色版环境、熔岩网页翻译、网络监控、进程监控、服务监控、熔岩剪贴板、文件解锁与粉碎、C 盘清理、正则测试、文本对比、批量重命名、颜色工具、系统信息，以及内置的 WxImage 图片查看器、WxMusic 音乐播放器、WxVideo 视频播放器、WxNote 记事本与 WiFi 密码查看器（均为 C# + WebView 页面）。

**当前版本：1.3.1** · 品牌：燧岚 · 开源协议：[Apache License 2.0](LICENSE)

## 下载与更新

从 [Releases](https://github.com/pengcunfu/devenv.cn/releases/latest) 下载：

- **安装版（推荐）**：`DevEnv-<ver>-win-x64-setup.exe`，安装到当前用户目录（`%LOCALAPPDATA%\Programs\DevEnv`），开始菜单可启动，卸载时默认保留用户数据
- **便携版**：`DevEnv-<ver>-win-x64.zip`，解压到任意可写目录后运行 `燧岚开发盒子.exe`

目标机需安装 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)。程序自带自研更新器，可在「设置 → 关于与帮助」检查更新并自动替换重启。Office 结构化预览、OCR 与语音引擎是可选组件，在第一次使用或「设置 → 服务与模型」中按需下载。

## 文档

完整使用与发版说明见在线文档：**https://devenv.cn/**

本地预览 / 部署文档：

```bash
cd website
npm install
npm run dev       # 本地预览
npm run deploy    # 构建并部署到 Cloudflare Pages（首次会浏览器登录）
```

## 技术栈

- .NET 10 · WPF 薄宿主
- Vue 3 + Vite + TypeScript + Pinia + Element Plus，运行在单个 WebView2
- 熔岩翻译窗是第二个独立 WebView2；截图 / OCR / 取色 / 语音浮层保持原生
- Windows 10+（x64）

## 从源码运行

```bash
git clone https://github.com/pengcunfu/devenv.cn.git
cd DevEnv

make build                # 构建整个解决方案（DevEnv.sln，Release）
make run                  # 编译并以 Debug 运行主程序（启动前先关闭已在运行的实例）
make test                 # 服务层单元测试（DevEnv.Tests，Release）
```

界面是 Vue 单页壳，`make build` 会先构建 `webui/`，需要 Node.js 20+ 与 npm；构建完成后 `webui/dist` 嵌入 exe。

## 发版（维护者）

1. 更新 `VERSION`、`DevEnv/DevEnv.csproj`、`CHANGELOG.md`
2. `git tag v2.0.0 && git push origin v2.0.0`
3. GitHub Actions 自动构建便携包、安装程序、组件包与更新清单并创建 Release

详见 [版本发布](https://devenv.cn/guide/releases)。

## 参与贡献

欢迎提交 Issue 与 Pull Request。仓库地址：[pengcunfu/devenv.cn](https://github.com/pengcunfu/devenv.cn)

## 许可证

本项目采用 [Apache License 2.0](LICENSE) 开源，版权与归属声明见 [NOTICE](NOTICE)。
