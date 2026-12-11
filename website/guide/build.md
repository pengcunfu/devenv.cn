# 从源码构建

## 环境要求

- Windows 10+
- [.NET 10 SDK](https://dotnet.microsoft.com/download)（使用本机安装的 SDK，不通过 `global.json` 固定版本）
- Git

界面是原生 WPF，构建与运行不需要 Node.js。只有克隆文档站并本地预览时才需要 Node.js 20+。

## 克隆与运行（开发）

```bash
git clone https://github.com/pengcunfu/devenv.cn.git
cd DevEnv

make build   # 构建整个解决方案，等价于 dotnet build DevEnv.sln -c Release

# 编译并运行主程序（WPF），等价于 dotnet run --project DevEnv/DevEnv.csproj -c Debug
make run
```

`make run` 内部调用 `dotnet run`：有改动时增量编译后启动，没有改动时直接启动，因此不必先执行 `make build`。

`make build` 与 `make run` 都会先执行 `scripts/stop-app.ps1`，把正在运行的 `燧岚开发盒子.exe`（含托盘实例）正常关闭再构建，避免输出文件被旧的进程占用；更新器助手进程（命令行含 `--updater`）会被跳过，以免打断升级。

编译产物位于各项目自己的 `bin/`、`obj/` 目录，例如 `DevEnv/bin/Release/net10.0-windows/燧岚开发盒子.exe`、`DevEnv.Core/bin/Release/net10.0-windows/`。`make clean` 会清理各项目产物，并兼容清理旧的仓库根目录 `bin/`、`obj/` 残留。

设置 `DarkMode` 为 true（或在「设置」对话框中勾选深色模式）即可切换深色主题。调试时可用环境变量直接启动到指定页：`DEVENV_START_PAGE=lava make run`。

## 本地发布（单文件）

仓库提供了发布脚本：框架依赖单文件发布（目标机需装对应 .NET Desktop Runtime）：

```powershell
.\scripts\publish.ps1          # 默认 Release / win-x64
.\scripts\publish.ps1 -Zip     # 额外生成 DevEnv-<ver>-win-x64.zip
```

等价的手动流程：

```bash
dotnet publish DevEnv/DevEnv.csproj ^
  -c Release ^
  -r win-x64 ^
  --no-self-contained ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -o ./publish/win-x64
```

在 `publish/win-x64` 目录运行 `燧岚开发盒子.exe`。发布目录只有 **exe + NOTICE**：图标、熔岩配置模板、`7zr.exe` 与 LICENSE 都嵌在 exe 里，首次使用时解压到 `%LOCALAPPDATA%\DevEnv\BundledResources\`，不需要旁边的 `Resources/` 或 WebView2 XML 文档。

### 本地打包便携发布（可选）

发布由 GitHub Actions 全自动完成；本地联调时可直接跑：

```powershell
make package
# 或
.\scripts\package-release.ps1 -OutputDir .\publish\release
```

脚本会：

1. 用 `--no-self-contained` 发布瘦身单文件 exe（基础包约 50 MB）
2. 用 `-p:DevEnvIncludeOptionalComponents=true -p:PublishSingleFile=false` 再做一次完整发布，提取 Office / OCR / 语音组件文件
3. 生成 3 个组件 zip、便携 app zip、`latest.json` 与 `components.json`

本地联调更新时：

- `DEVENV_UPDATE_MANIFEST=http://127.0.0.1:<port>/latest.json` 覆盖更新清单
- `DEVENV_COMPONENTS_MANIFEST=http://127.0.0.1:<port>/components.json` 覆盖组件清单
- `DEVENV_OCR_MODEL_MIRROR` / `DEVENV_SPEECH_MODEL_MIRROR` 追加模型下载镜像
- 打包时设置 `COMPONENT_MIRROR_BASE` 可给 `components.json` 追加组件包镜像地址

发布/更新流程不再使用 Velopack，也不需要 `vpk`。

## 修改版本号

发布前请同步以下位置：

1. 根目录 `VERSION`
2. `DevEnv/DevEnv.csproj` 中的 `<Version>` 等属性
3. `CHANGELOG.md` 对应版本条目

应用内版本从程序集信息读取。

## 文档站点（Vue + Vite → Cloudflare Pages）

项目名：`devenv-docs`（主站 **https://devenv.cn/**）· 旧文档镜像：`devbox-docs`（https://docs.devenv.cn/，备用 `https://devbox-docs.pages.dev/`）

站点首页是 Vue 组件，指南正文仍以 Markdown 维护在 `website/guide/`，由 `markdown-it` 渲染，不再使用 VitePress。

```bash
cd website
npm install
npm run dev       # 本地预览（Vite 开发服务器）
npm run build     # 预渲染静态页面到 website/dist
npm run preview   # 本地预览构建产物
npm run deploy    # 构建并部署（等价于 .\deploy.ps1）
```

::: tip 本地一键部署
`website/deploy.ps1` 会检查 Cloudflare 登录（未登录自动 `wrangler login`）、必要时创建 Pages 项目，再部署 `dist/`。也可使用 API Token：设置 `CLOUDFLARE_API_TOKEN`（建议同时设置 `CLOUDFLARE_ACCOUNT_ID`）。
:::

文档站不经过 GitHub Actions：推送只提交源码，不会自动上线。更新文档后在本机执行 `npm run deploy`（或仓库根目录 `make deploy-web`）即可发布。
