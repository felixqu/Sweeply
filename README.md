# Sweeply（轻扫）

轻量级原生 Windows 11 应用卸载、深度残留清理与开机自启管理工具（C# WPF 单文件便携 `.exe`，约 250 KB，零外部运行依赖）。

## 功能特性

- **全类型应用管理**
  - **传统桌面应用**：直读 64 位 / 32 位 `HKLM` 与 `HKCU` 卸载注册表，提取高画质原生图标，支持追踪 NSIS / Inno Setup 临时子卸载进程并在卸载完成后自动刷新列表。
  - **失效残留自动检测**：自动识别“找不到卸载程序”或“安装目录为空”的僵尸条目，顶部统计卡高亮一键筛选。
  - **Microsoft Store 与 Windows 自带应用（Appx）**：支持卸载 UWP / Store 及 Windows 内置应用，可选同时移除系统预装包（`Remove-AppxProvisionedPackage`）或为所有用户卸载，并自动保护核心系统外壳组件以防误删。
- **开机自启管理（v1.1 / v1.2）**
  - 统一扫描 **用户注册表（HKCU）**、**系统注册表（HKLM 64/32位）**、**用户及公共启动文件夹**，以及 **第三方 Windows 计划任务（Task Scheduler）**（自动排除 `\Microsoft\Windows\*` 核心系统任务）。
  - 一键启用 / 禁用开关原生同步 **任务管理器**（`StartupApproved`）与 **任务计划程序**（`Schedule.Service`），随时可恢复。
  - 自动标出目标文件已丢失的**失效自启项**、自动为同名不同程序消歧，并自动识别**跨位置（注册表/计划任务/64与32位）重复自启项**；删除前自动导出 `.reg` / `.xml` 备份或移入回收站。
- **深度残留扫描与分级清理**
  - 安装目录 / 空安装目录（内置系统目录安全拦截，禁止删除 `C:\Windows`、`Program Files`、用户根目录等）
  - 卸载注册表项及 **Electron / NSIS 伴生 GUID 注册表键**（`HKLM/HKCU\SOFTWARE\<GUID>`）
  - 用户配置与工作区目录（`%USERPROFILE%`、`%APPDATA%`、`%LOCALAPPDATA%`、`ProgramData`、`LocalAppData\Packages`）
  - 桌面与开始菜单快捷方式、开机自启项（`Run`）、用户与系统环境变量 `PATH`
  - 区分 **安全清理**（默认勾选）与 **用户数据**（展示文件数与体积，默认不勾选）
- **安全保护与单次 UAC 提权**
  - 文件/目录删除默认**优先移入回收站**（可恢复）
  - 删除注册表前**自动导出 `.reg` 备份**并写入 `cleanup_log.txt`（保存于 `%LOCALAPPDATA%\Sweeply\Backups\`）
  - 清理 `HKLM` / 系统路径或修改系统级自启项时合并为**单次 UAC 提权**执行，并逐项验证结果
- **性能优化与交互体验（v1.3 全面优化）**
  - **渐进并行加载**：桌面应用、开机自启、计划任务与 Appx 并行扫描，启动百毫秒级首屏渲染；内置线程安全图标缓存与 4 线程并发图标加载，二次刷新近乎瞬时。
  - **搜索防抖 + 快捷键**：120ms 搜索防抖、`Ctrl+F` 搜索、`F5` 刷新、`Esc` 清空/关闭；窗口尺寸与最大化状态自动记忆。
  - **一键清理失效自启 + 精准去重**：自启页支持 4 种排序、发现失效项时自动浮现「一键清理」横幅（单次 UAC + 自动备份）；优化计划任务跨触发器去重精度，消除误报；选中无预估体积的桌面应用时后台异步测算实际磁盘占用；轻量 Toast 浮动提示替代打断式弹窗。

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
│   ├── Models.cs          # 应用、残留与开机自启数据模型
│   ├── AppSettings.cs     # 主题、窗口尺寸与最大化状态持久化
│   ├── Theme.cs           # 浅色/夜间双套 Fluent 主题、DWM 深色标题栏与矢量图标
│   ├── UiFactory.cs       # 统一 Fluent 卡片、徽章与按钮工厂
│   ├── IconHelper.cs      # 带线程安全缓存的 Win32 / Appx / 自启项图标提取
│   ├── RegistryScanner.cs # 64/32 位注册表应用扫描与失效条目检测
│   ├── AppxScanner.cs     # Store / Windows 内置应用枚举与卸载
│   ├── StartupManager.cs  # 开机自启扫描、任务管理器同步开关与安全删除
│   ├── RemnantScanner.cs  # 多维度深度残留扫描器
│   ├── CleanupEngine.cs   # 卸载子进程追踪、回收站删除、.reg 备份与单次 UAC 提权
│   ├── RemnantDialog.cs   # 深度残留勾选与验证报告弹窗
│   ├── MainWindow.cs      # 主界面（应用卸载 + 开机自启双视图）
│   └── Program.cs         # 入口（含 --elevated-clean、--elevated-startup 与 --self-test）
├── assets/Sweeply.ico     # 多分辨率自定义应用图标
├── scripts/gen_icon.ps1   # 图标生成脚本
├── app.manifest           # 高分屏 DPI 与权限清单
└── build.ps1              # 一键编译脚本
```

## License

[MIT](./LICENSE)
