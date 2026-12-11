# OpenClipboard

[English](README.en.md) | **简体中文**

**你的剪贴板历史，随取随用。**

一款轻量、开源的剪贴板历史管理器。全局热键从桌面底部呼出全宽面板，横向卡片记录文本、图片、文件等内容，支持搜索、收藏、来源应用图标识别与本地隐私存储，让每一次复制都可追溯、可复用。

[官网](https://www.openclipboard.cc.cd) · [下载最新版](https://github.com/gzymomo/openclipboard/releases) · [反馈建议](https://github.com/gzymomo/openclipboard/issues)

[![Windows build](https://github.com/gzymomo/openclipboard/actions/workflows/win.yml/badge.svg)](https://github.com/gzymomo/openclipboard/actions/workflows/win.yml)
[![Linux build](https://github.com/gzymomo/openclipboard/actions/workflows/linux.yml/badge.svg)](https://github.com/gzymomo/openclipboard/actions/workflows/linux.yml)
[![macOS build](https://github.com/gzymomo/openclipboard/actions/workflows/macos.yml/badge.svg)](https://github.com/gzymomo/openclipboard/actions/workflows/macos.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

---

## 为什么选择 OpenClipboard

- **随手唤起，不卡工作流**：全局热键（默认 `F2`）从桌面底部呼出固定全宽面板，不打断当前操作
- **历史一目了然**：横向卡片列表按时间展示，双击即可复制回剪贴板
- **内容类型更清晰**：文本、图片、文件、颜色、URL、JSON、XML、Markdown 等类型化卡片与预览（含 JSON/XML 高亮、Markdown 渲染）
- **知道“从哪复制的”**：记录来源应用名称与图标（Windows/macOS 优先支持，Linux X11 尽力识别，Wayland 自动降级）
- **本地优先，隐私可控**：数据存储在本地 SQLite，不依赖云同步，可配置保留期限、清理与收藏策略
- **跨平台可用**：支持 Windows、macOS、Linux（x64 / ARM64）

> 预览与功能演示：**https://www.openclipboard.cc.cd**

![OpenClipboard 预览](docs/assets/demo.png)

## 核心功能

- **多类型剪贴板历史**：自动记录文本、图片、文件（及颜色/URL/JSON/XML/Markdown 等识别类型）
- **横向卡片面板**：桌面底部全宽、固定尺寸面板；类型着色卡片头、来源图标、收藏标记与内容预览
- **搜索与收藏**：快速筛选历史，收藏常用条目（收藏项可不受过期清理影响）
- **高效操作**：双击复制、多选与右键菜单（复制/收藏/删除）、一键跳转最新
- **顺序粘贴队列**：把多次复制录成有序队列，或圈选历史项建队列，之后连续按 `Ctrl+V` 按复制顺序依次贴出
- **系统集成**：托盘驻留、全局热键、开机自启（按平台能力支持）
- **个性化设置**：多语言界面、激活/快速复制热键、历史保留期限、透明度/毛玻璃效果、滚轮速度等
- **数据管理**：本地 SQLite 存储、清空历史、支持从旧版 Windows 数据库导入

## 顺序粘贴队列

把多次复制的内容组成一个有序队列，之后在目标应用里**连续按 `Ctrl+V`** 就能按复制顺序依次贴出（macOS 也支持 `Cmd+V`）。队列只引用历史条目，不额外复制内容、不写数据库。

**建立队列（两种方式）**

- **录制**：按 `F2` 呼出主面板，点工具栏的「录制序列」。面板会自动隐藏，之后每次复制都入队；再次呼出面板点「停止录制 (N)」，第 1 条立即写入剪贴板。
- **圈选**：在主面板中 `Ctrl` + 左键逐张点选历史卡片，或 `Shift` + 左键选一段连续卡片；右键 →「按顺序粘贴」。队列按**复制时间升序**排列（与点击顺序无关），第 1 条立即写入剪贴板。

**粘贴过程**

按一次 `Ctrl+V` 贴出当前项，约 120ms 后自动把下一条写入剪贴板，等待下一次 `Ctrl+V`。队列中尚未消费的项在历史里保持选中；每贴出一条，该条取消选中。队列取完后自动结束并弹一次「序列已完成」提示，此后 `Ctrl+V` 恢复正常行为。序列激活时再点工具栏按钮可取消剩余队列并清除选中。

**说明**

- 支持历史能捕获的所有类型：文本、颜色、URL、JSON、XML、Markdown、图片、文件；最终粘贴效果取决于目标应用支持的剪贴板格式。
- 录制时只有真正按了 `Ctrl/Cmd+C` 才会把重复内容入队；轮询重复读到同一份内容不会产生条目。
- 序列只保存在内存中，退出应用即清空；历史条目被删除或过期清理后，对应项不会再出现在队列里。
- 若历史处于搜索/收藏筛选状态，未加载进列表的队列项仍会正常粘贴，但无法显示选中高亮。

## 下载与运行

前往 [**GitHub Releases**](https://github.com/gzymomo/openclipboard/releases) 下载对应平台的预编译包（Windows / macOS / Linux，x64 / ARM64）。

- **跨平台版（推荐，活跃维护）**：`OpenClipboard.App`（.NET 10 + Avalonia）
  - **Windows**：发布为自包含的 `.zip` 与 `.exe` 安装包（x64 / ARM64），**无需安装 .NET**；可免安装解压运行或使用安装程序安装
  - **Linux**：发布为自包含的 `.deb` 包（amd64 / arm64），**无需安装 .NET**；可通过 `dpkg` 安装
  - **macOS**：发布为自包含的 `.dmg`（内含 `OpenClipboard.app`），**无需安装 .NET**；双击挂载后拖入「应用程序」即可
- **Windows 经典版（WPF，维护较少）**：`Clipboard.Desktop`（.NET Framework 4.7.2）
  - Windows 10/11 通常已自带所需 .NET Framework；旧系统可能需安装 [.NET Framework 4.7.2+](https://dotnet.microsoft.com/download/dotnet-framework)

### 使用提示
- 启动后默认驻留托盘，按 `F2`（可在设置中修改）呼出面板
- 全局热键可用性受系统权限/桌面环境影响：macOS 需辅助功能权限；Linux Wayland 下热键需要读取原始输入设备，`.deb` 安装时会自动创建 `openclipboard` 系统组并配置 udev 规则，使本应用可读取 `/dev/input/event*`（安装后需**重新登录一次**生效）。这意味着应用能读取全部键盘输入，请知悉；若介意，可改用托盘图标呼出。来源应用识别在 Wayland 下仍会降级
- Linux 若使用免安装的 `.zip` 而非 `.deb`，Wayland 下没有上述授权，全局热键不可用（Xorg 会话不受影响），请通过托盘图标打开面板
- macOS 包为 ad-hoc 签名、未公证；从 dmg 拖出应用后首次打开如提示「无法验证开发者」，执行一次：
  ```sh
  xattr -dr com.apple.quarantine /Applications/OpenClipboard.app
  ```
- 跨平台版数据目录：各平台应用数据目录下 `OpenClipboard/cross-platform.db`（与旧版 WPF 数据库分开，可在设置/功能中导入旧库）

## 从源码构建

### 跨平台版（.NET 10）

```sh
dotnet build src/OpenClipboard.CrossPlatform.slnx -c Release
dotnet run --project src/OpenClipboard.App/OpenClipboard.App.csproj
```

发布示例（Windows x64，自包含）：

```sh
dotnet publish src/OpenClipboard.App/OpenClipboard.App.csproj -c Release -r win-x64 --self-contained true
```

Linux 使用自包含发布并打包为 `.deb`（需 `dpkg-deb`）：

```sh
dotnet publish src/OpenClipboard.App/OpenClipboard.App.csproj -c Release -r linux-x64 --self-contained true
chmod +x installer/linux/package-deb.sh
installer/linux/package-deb.sh \
  src/OpenClipboard.App/bin/Release/net10.0/linux-x64/publish \
  1.1.7 amd64 artifacts/openclipboard_1.1.7_amd64.deb
```

macOS 使用独立的自包含打包流程，产物是内含 `OpenClipboard.app` 的 `.dmg`：

```sh
dotnet publish src/OpenClipboard.App/OpenClipboard.App.csproj -c Release -r osx-x64 \
  --self-contained true
installer/macos/package.sh \
  src/OpenClipboard.App/bin/Release/net10.0/osx-x64/publish \
  1.1.7 artifacts/OpenClipboard-osx-x64-1.1.7.dmg
```

> 不要用 `-p:AssemblyName=OpenClipboard` 全局覆盖程序集名，它会被应用到所有 ProjectReference 并导致 `Ambiguous project name`。`package.sh` 只在 bundle 内把 apphost 重命名为 `OpenClipboard`，程序集名和 `avares://OpenClipboard.App/...` 资源 URI 保持不变。
>
> apphost 改名是安全的：宿主内部仍然查找 `OpenClipboard.App.dll`；但 macOS 会把以 `.App` 结尾的可执行文件当成应用包，Gatekeeper 会直接结束进程。

### 图标尺寸

`src/OpenClipboard.App/Assets/Icons/` 提供 16 / 24 / 32 / 48 / 64 / 128 / 256 / 512 / 1024 九种 PNG：

- 托盘菜单使用 32px，窗口图标仍使用 `logo.png`（128px）
- macOS 的 `.icns` 由这套尺寸生成，不再把 128px 图放大到 1024
- Linux `.deb` 会把各尺寸安装到 `usr/share/icons/hicolor/`，由桌面环境按场景挑选
- Windows 的 `Assets/app.ico` 包含 16 / 24 / 32 / 48 / 64 / 128 / 256 七个原生尺寸

> 所有尺寸都由 `tools/render-icons.swift` 用 CoreGraphics 在目标分辨率原生绘制，不存在缩放模糊。16/24px 使用为菜单栏单独简化的图形（像素对齐、去掉渐变、减少细线），避免细节挤压发糊。`app.ico` 由 `tools/make-ico.py` 从这套 PNG 组装：
>
> ```sh
> swift tools/render-icons.swift
> python3 tools/make-ico.py
> ```

### Windows 经典版（WPF）

```powershell
.\build.ps1                    # 构建并打包
.\build-installer.ps1          # 生成安装包（NSIS）
```

## 项目结构

```text
src/
  OpenClipboard.App/             # 跨平台 Avalonia 主程序（net10.0，推荐）
  OpenClipboard.App.Tests/       # 跨平台测试
  OpenClipboard.CrossPlatform.slnx
  Clipboard.Desktop/             # Windows WPF 经典版（net472）
  Clipboard.Data/                # 数据模型与枚举
docs/                            # 官网/宣传页源码（GitHub Pages）
.github/workflows/               # CI（版本 tag 或手动触发）
```

## 隐私与说明

- 剪贴板历史默认仅保存在本地 SQLite 数据库，不上传云端
- 请在共享设备或敏感环境中结合自身需求配置保留与清理策略
- 来源应用识别、热键、透明效果等能力受操作系统权限与桌面环境限制，部分场景会自动降级

## 许可证与免责声明

- 本项目基于 [MIT License](LICENSE) 开源
- 本项目由反编译产物整理、重建而来，仅用于学习、研究与互操作性目的；与任何原软件厂商无关，也不包含其商标或品牌信息
- 请在使用、分发前自行确认你拥有相应权利并遵守当地法律；软件按“现状”提供，不附带任何明示或暗示担保

---

**官网：** https://www.openclipboard.cc.cd  
**下载：** https://github.com/gzymomo/openclipboard/releases
