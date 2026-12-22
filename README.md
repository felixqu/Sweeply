# Sweeply（轻扫）

轻量级原生 Windows 11 应用卸载与深度残留清理工具（C# WPF 单文件便携 `.exe`，仅约 170 KB，零外部运行依赖）。

## 功能特性

- **全类型应用管理**
  - **传统桌面应用**：直读 64 位 / 32 位 `HKLM` 与 `HKCU` 卸载注册表，提取高画质原生图标。
  - **失效残留自动检测**：自动识别“找不到卸载程序”或“安装目录为空”的僵尸条目，顶部统计卡高亮一键筛选。
  - **Microsoft Store 与 Windows 自带应用（Appx）**：支持卸载 UWP / Store 及 Windows 内置应用，可选同时移除系统预装包（`Remove-AppxProvisionedPackage`）或为所有用户卸载，并自动保护核心系统外壳组件以防误删。
- **深度残留扫描与分级清理**
  - 安装目录 / 空安装目录（内置系统目录安全拦截，禁止删除 `C:\Windows`、`Program Files`、用户根目录等）
  - 卸载注册表项及 **Electron / NSIS 伴生 GUID 注册表键**（`HKLM/HKCU\SOFTWARE\<GUID>`）
  - 用户配置与工作区目录（`%USERPROFILE%`、`%APPDATA%`、`%LOCALAPPDATA%`、`ProgramData`、`LocalAppData\Packages`）
  - 桌面与开始菜单快捷方式、开机自启项（`Run`）、用户与系统环境变量 `PATH`
  - 区分 **安全清理**（默认勾选）与 **用户数据**（展示文件数与体积，默认不勾选）
- **安全保护与单次 UAC 提权**
  - 文件/目录删除默认**优先移入回收站**（可恢复）
  - 删除注册表前**自动导出 `.reg` 备份**并写入 `cleanup_log.txt`（保存于 `%LOCALAPPDATA%\Sweeply\Backups\`）
  - 清理 `HKLM` / 系统路径时合并为**单次 UAC 提权**执行，并逐项验证删除结果
- **Windows 11 Fluent 界面**
  - 原生 DWM 融合标题栏与圆角窗口、PerMonitorV2 高分屏适配、悬停自动放大滚动条、自定义矢量图标与分级清理报告。

## 快速使用

直接前往 [Releases](https://github.com/felixqu/Sweeply/releases) 页面下载最新的 **`Sweeply.exe`**，双击即可运行，无需安装。

## 从源码编译

无需安装 Visual Studio 或额外 .NET SDK，直接使用 Windows 内置 .NET Framework 4.x 编译器即可一键构建：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

编译产物位于 `dist\Sweeply.exe`。

## 项目结构

```text
Sweeply/
├── src/
│   ├── Models.cs          # 数据模型与格式化工具
│   ├── Theme.cs           # Windows 11 Fluent 控件样式、DWM 窗口美化与矢量图标
│   ├── IconHelper.cs      # Win32 / Appx 原生应用图标提取
│   ├── RegistryScanner.cs # 64/32 位注册表应用扫描与失效条目检测
│   ├── AppxScanner.cs     # Store / Windows 内置应用枚举与卸载
│   ├── RemnantScanner.cs  # 多维度深度残留扫描器
│   ├── CleanupEngine.cs   # 回收站删除、.reg 备份与单次 UAC 提权清理引擎
│   ├── RemnantDialog.cs   # 深度残留勾选与验证报告弹窗
│   ├── MainWindow.cs      # 主界面
│   └── Program.cs         # 入口（含 --elevated-clean 与 --self-test 模式）
├── assets/Sweeply.ico     # 多分辨率自定义应用图标
├── scripts/gen_icon.ps1   # 图标生成脚本
├── app.manifest           # 高分屏 DPI 与权限清单
└── build.ps1              # 一键编译脚本
```

## License

[MIT](./LICENSE)
