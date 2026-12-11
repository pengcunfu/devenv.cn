# WiFi 密码查看器

Windows 平台的本机 WiFi 密码查看工具（C++ 重写版）。

## 特性

- 列出本机保存的全部 WiFi 配置文件，并显示对应密码
- 当前连接 WiFi 名称后追加「 (当前连接)」标记
- 密码显示/隐藏、单条复制（右键菜单 / 双击）
- 一键导出扫描结果（点击「导出」按钮，可自定义保存位置）
- 非管理员运行时提示一键以管理员身份重启
- 浅色经典界面（Win32 原生控件 + Common Controls 6.0），单个 exe 约 1.1MB，无第三方运行库
- 兼容中英文 Windows 系统的 netsh 输出，自动处理 GBK/UTF-8 编码
- 界面与旧版 Python 版本保持一致：固定窗口 450×650、窗口标题「查看本地WiFi密码 V0.2.1.0」、
  浅色 windowsvista 风格配色、默认系统字体、顶部刷新按钮、三列表格（序号 / WiFi名称 / WiFi密码）、
  底部工具标签与状态栏

界面预览：

![界面预览](docs/screenshot.png)

## 环境要求

- Windows 10/11（使用系统自带的 Common Controls 6.0 原生控件）
- CMake 3.22+
- MinGW-w64（推荐 [w64devkit](https://github.com/skeeto/w64devkit)，GCC 16 + Ninja 开箱即用）

本机工具链示例位置：`D:\Tools\Env\w64devkit\w64devkit`、`D:\Tools\Env\cmake-4.4.0-windows-x86_64`。

## 在新电脑上开发

项目不依赖系统级安装，运行仓库内的一键脚本即可准备好全部工具链：

```powershell
git clone <仓库地址>
cd WiFiPasswordViewer
powershell -ExecutionPolicy Bypass -File tools\install_deps.ps1
```

脚本会自动完成：

- 检测 PATH 中的 CMake（需 >= 3.22），没有则下载便携版
- 下载安装 w64devkit（GCC + Ninja + windres），默认装到 `D:\Tools\Env`（该目录不存在时用 `%USERPROFILE%\Tools\Env`）
- 生成机器相关的 `CMakeUserPresets.json`（已被 gitignore），提供带本机工具链路径的
  `mingw-release-local` / `mingw-debug-local` preset

指定其他安装目录：

```powershell
powershell -ExecutionPolicy Bypass -File tools\install_deps.ps1 -InstallRoot D:\Dev\Tools
```

装好后即可构建（无需手动改任何文件）：

```bash
cmake --preset mingw-release-local
cmake --build --preset mingw-release-local
```

> 仓库内置的 `mingw-release` / `mingw-debug` preset 不带工具链路径，仅适用于已把
> GCC/Ninja 加入 PATH 的环境；`-local` 后缀的 preset 由安装脚本生成，自带完整路径。

## 命令速查

仓库根目录的 `Makefile` 把下面这些零散命令收敛成统一入口，裸跑 `make` 或 `make help`
即可看到全部目标：

```bash
make deps            # 安装 CMake + w64devkit，生成本机预设
make build           # 配置并构建（Release）
make rebuild         # 清空 build/ 后重新构建
make dist            # 构建并复制产物到 dist/
make run             # 构建后直接运行
make screenshot      # 构建后渲染界面到 docs/screenshot.png
make icon            # 重新生成 src/resources/icon.ico
make clean           # 删除 build/
```

任意目标都可追加 `CONFIG=debug` 切到调试构建，例如 `make run CONFIG=debug`。

`Makefile` 只是 `tools/` 下 PowerShell 脚本的薄封装（构建逻辑仍在 `tools/build.ps1`），
不重复实现工具链探测与预设选择。

## 构建

一键构建（自动选择 CMake 与本地工具链预设）：

```powershell
powershell -ExecutionPolicy Bypass -File tools\build.ps1            # Release
powershell -ExecutionPolicy Bypass -File tools\build.ps1 -Debug     # Debug
powershell -ExecutionPolicy Bypass -File tools\build.ps1 -Clean     # 清空后重新构建
powershell -ExecutionPolicy Bypass -File tools\build.ps1 -Publish   # 构建并复制到 dist\
```

也可以直接双击 `tools\build.cmd` 构建 Release。脚本找不到 CMake 时可加
`-InstallDeps` 自动先运行 `tools\install_deps.ps1`。

项目自带可移植的 `CMakePresets.json`（构建类型与输出目录），工具链路径由
`tools/install_deps.ps1` 生成的 `CMakeUserPresets.json` 提供；在未运行安装脚本的
机器上构建时，也可以按下面的方式手动指定工具链：

```bash
cmake --preset mingw-release
cmake --build --preset mingw-release
```

产物：`build/release/bin/WiFiPasswordViewer.exe`。

调试构建：

```bash
cmake --preset mingw-debug
cmake --build --preset mingw-debug
```

如果使用其他位置的 MinGW，配置时指定：

```bash
cmake -B build -G Ninja \
  -DCMAKE_C_COMPILER=<mingw>/bin/gcc.exe \
  -DCMAKE_CXX_COMPILER=<mingw>/bin/g++.exe \
  -DCMAKE_MAKE_PROGRAM=<mingw>/bin/ninja.exe \
  -DMINGW_TOOLCHAIN_BIN=<mingw>/bin
```

> `MINGW_TOOLCHAIN_BIN` 用于让 GCC 找到 `as`/`ld`，并在 RC 编译时指定 windres 的预处理器；工具链已在 PATH 中时可留空。

## 命令行自检

程序支持无界面的命令行自检，方便自动化验证：

```bash
WiFiPasswordViewer.exe --screenshot <png路径>  # 渲染界面并导出 PNG（自动退出）
```

## 技术栈

- C++20
- CMake + Ninja + MinGW-w64
- Win32 API + Common Controls 6.0（Button / ListView / StatusBar / TaskDialog 原生控件，应用清单声明 v6 依赖与 PerMonitorV2 DPI 感知）
- netsh（`wlan show profiles` / `show profile ... key=clear`）

## 说明

- 部分 WiFi 密码需要管理员权限才能读取，程序会检测并提示一键以管理员身份重启。
- 源码目录结构：`src/core`（netsh 调用与解析）、`src/ui`（Win32 原生控件界面）、`tools`（图标生成脚本）。
