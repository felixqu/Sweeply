using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Serialization;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

namespace Sweeply
{
    public static class CleanupEngine
    {
        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(
            IntPtr hWnd,
            uint Msg,
            UIntPtr wParam,
            string lParam,
            uint fuFlags,
            uint uTimeout,
            out UIntPtr lpdwResult);

        private const uint WM_SETTINGCHANGE = 0x001A;
        private const uint SMTO_ABORTIFHUNG = 0x0002;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        private const int MaxTempUninstallerWaitMs = 10 * 60 * 1000;

        public static string BackupRootDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Sweeply",
                    "Backups");
            }
        }

        public static string IpcDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Sweeply",
                    "IPC");
            }
        }

        private static readonly HashSet<string> ProtectedSoftwareRegKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Microsoft", "Windows", "Classes", "Policies", "Clients", "RegisteredApplications",
            "WOW6432Node", "ODBC", "MozillaPlugins", "DefaultUserEnvironment", "Partners", "OEM",
            "Intel", "AMD", "NVIDIA Corporation", "Qualcomm", "Realtek", "ASUS", "Dell", "HP", "Lenovo"
        };

        private static bool HasReparsePointAttribute(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            try
            {
                if (!File.Exists(path) && !Directory.Exists(path)) return false;
                return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            }
            catch
            {
                // Fail closed if attributes cannot be inspected
                return true;
            }
        }

        private static bool IsPathUnderDirectory(string candidateFullPath, string rootDir)
        {
            if (string.IsNullOrWhiteSpace(candidateFullPath) || string.IsNullOrWhiteSpace(rootDir)) return false;
            try
            {
                string cand = Path.GetFullPath(candidateFullPath).TrimEnd('\\', '/');
                string root = Path.GetFullPath(rootDir).TrimEnd('\\', '/');
                return cand.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static bool IsSingleUserProfileSubPath(string candidateFullPath, string suffixRelativePath, bool requireDirectChild)
        {
            try
            {
                string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string usersRoot = Path.GetDirectoryName(userProfile);
                if (string.IsNullOrWhiteSpace(usersRoot)) return false;

                string normUsersRoot = Path.GetFullPath(usersRoot).TrimEnd('\\', '/');
                string normCand = Path.GetFullPath(candidateFullPath).TrimEnd('\\', '/');
                string prefix = normUsersRoot + "\\";
                if (!normCand.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;

                string rest = normCand.Substring(prefix.Length);
                int firstSlash = rest.IndexOf('\\');
                if (firstSlash <= 0) return false;

                string userSeg = rest.Substring(0, firstSlash);
                if (string.IsNullOrWhiteSpace(userSeg) || userSeg.IndexOf('/') >= 0 || userSeg == "." || userSeg == "..") return false;

                string afterUser = rest.Substring(firstSlash + 1);
                string normSuffix = suffixRelativePath.Trim('\\', '/');
                if (requireDirectChild)
                {
                    return string.Equals(afterUser, normSuffix, StringComparison.OrdinalIgnoreCase);
                }
                return afterUser.StartsWith(normSuffix + "\\", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static bool ValidateElevatedIpcPaths(
            string planPath,
            string expectedPlanPrefix,
            string expectedResultPrefix,
            string declaredResultPath,
            string declaredBackupDir,
            bool requirePlanFileExists,
            out string canonicalPlanPath,
            out string validatedResultPath,
            out string validatedBackupDir)
        {
            canonicalPlanPath = string.Empty;
            validatedResultPath = string.Empty;
            validatedBackupDir = string.Empty;

            try
            {
                if (string.IsNullOrWhiteSpace(planPath) ||
                    !Path.IsPathRooted(planPath) ||
                    planPath.IndexOf('"') >= 0 ||
                    planPath.IndexOf('\r') >= 0 ||
                    planPath.IndexOf('\n') >= 0)
                {
                    return false;
                }

                string fullPlan = Path.GetFullPath(planPath);
                if (requirePlanFileExists && !File.Exists(fullPlan)) return false;

                string fileName = Path.GetFileName(fullPlan);
                string pattern = "^" + Regex.Escape(expectedPlanPrefix) + "([0-9a-f]{32})\\.xml$";
                Match m = Regex.Match(fileName, pattern, RegexOptions.IgnoreCase);
                if (!m.Success) return false;
                string guid = m.Groups[1].Value;

                string ipcDir = Path.GetDirectoryName(fullPlan);
                if (string.IsNullOrWhiteSpace(ipcDir)) return false;
                ipcDir = ipcDir.TrimEnd('\\', '/');

                string sweeplyRoot = Path.GetDirectoryName(ipcDir);
                if (string.IsNullOrWhiteSpace(sweeplyRoot)) return false;
                sweeplyRoot = sweeplyRoot.TrimEnd('\\', '/');

                string ownIpcDir = Path.GetFullPath(IpcDir).TrimEnd('\\', '/');
                bool trustedIpcDir =
                    string.Equals(ipcDir, ownIpcDir, StringComparison.OrdinalIgnoreCase) ||
                    IsSingleUserProfileSubPath(ipcDir, @"AppData\Local\Sweeply\IPC", true);
                if (!trustedIpcDir) return false;

                if (HasReparsePointAttribute(sweeplyRoot) ||
                    HasReparsePointAttribute(ipcDir) ||
                    HasReparsePointAttribute(fullPlan))
                {
                    return false;
                }

                string expectedResultPath = Path.Combine(ipcDir, expectedResultPrefix + guid + ".xml");
                if (!string.IsNullOrWhiteSpace(declaredResultPath))
                {
                    if (!Path.IsPathRooted(declaredResultPath) ||
                        declaredResultPath.IndexOf('"') >= 0 ||
                        declaredResultPath.IndexOf('\r') >= 0 ||
                        declaredResultPath.IndexOf('\n') >= 0)
                    {
                        return false;
                    }
                    if (!string.Equals(Path.GetFullPath(declaredResultPath), expectedResultPath, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
                if (HasReparsePointAttribute(expectedResultPath)) return false;

                string safeBackup = string.Empty;
                if (!string.IsNullOrWhiteSpace(declaredBackupDir))
                {
                    if (!Path.IsPathRooted(declaredBackupDir) ||
                        declaredBackupDir.IndexOf('"') >= 0 ||
                        declaredBackupDir.IndexOf('\r') >= 0 ||
                        declaredBackupDir.IndexOf('\n') >= 0)
                    {
                        return false;
                    }
                    string canonicalBackup = Path.GetFullPath(declaredBackupDir).TrimEnd('\\', '/');
                    string expectedBackupsParent = Path.Combine(sweeplyRoot, "Backups").TrimEnd('\\', '/');
                    string backupParent = Path.GetDirectoryName(canonicalBackup);
                    if (string.IsNullOrWhiteSpace(backupParent) ||
                        !string.Equals(backupParent.TrimEnd('\\', '/'), expectedBackupsParent, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                    if (HasReparsePointAttribute(expectedBackupsParent) || HasReparsePointAttribute(canonicalBackup))
                    {
                        return false;
                    }
                    safeBackup = canonicalBackup;
                }

                canonicalPlanPath = fullPlan;
                validatedResultPath = expectedResultPath;
                validatedBackupDir = safeBackup;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsSafeRemovableShortcutFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) ||
                !Path.IsPathRooted(filePath) ||
                filePath.IndexOf('"') >= 0)
            {
                return false;
            }
            for (int i = 0; i < filePath.Length; i++)
            {
                if (char.IsControl(filePath[i])) return false;
            }

            try
            {
                string full = Path.GetFullPath(filePath);
                string fileName = Path.GetFileName(full);
                if (string.IsNullOrWhiteSpace(fileName) ||
                    string.Equals(fileName, "desktop.ini", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                string parentDir = Path.GetDirectoryName(full);
                if (string.IsNullOrWhiteSpace(parentDir)) return false;
                parentDir = parentDir.TrimEnd('\\', '/');

                string userStartup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                string commonStartup = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
                if ((!string.IsNullOrWhiteSpace(userStartup) && string.Equals(parentDir, Path.GetFullPath(userStartup).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(commonStartup) && string.Equals(parentDir, Path.GetFullPath(commonStartup).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) ||
                    IsSingleUserProfileSubPath(parentDir, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup", true))
                {
                    return true;
                }

                string ext = Path.GetExtension(full).ToLowerInvariant();
                if (ext != ".lnk" && ext != ".url") return false;

                string[] allowedRoots = new string[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Start Menu\Programs"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\Start Menu\Programs")
                };

                for (int i = 0; i < allowedRoots.Length; i++)
                {
                    if (IsPathUnderDirectory(full, allowedRoots[i])) return true;
                }

                if (IsSingleUserProfileSubPath(full, @"Desktop", false) ||
                    IsSingleUserProfileSubPath(full, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs", false))
                {
                    return true;
                }

                return false;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsSafeRemovableRegistryKey(string fullPath)
        {
            if (string.IsNullOrWhiteSpace(fullPath) ||
                fullPath.IndexOf('"') >= 0 ||
                fullPath.IndexOf('\r') >= 0 ||
                fullPath.IndexOf('\n') >= 0)
            {
                return false;
            }

            RegistryHive hive;
            RegistryView view;
            string subPath;
            if (!RemnantScanner.TryParseRegistryPath(fullPath, out hive, out view, out subPath)) return false;

            subPath = (subPath ?? string.Empty).TrimEnd('\\');
            if (string.IsNullOrWhiteSpace(subPath) ||
                subPath.IndexOf("..", StringComparison.Ordinal) >= 0 ||
                subPath.IndexOf(@"\\", StringComparison.Ordinal) >= 0)
            {
                return false;
            }

            string[] segs = subPath.Split('\\');
            if (segs.Length < 2 || !string.Equals(segs[0], "SOFTWARE", StringComparison.OrdinalIgnoreCase)) return false;
            for (int i = 0; i < segs.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(segs[i])) return false;
            }

            if (string.Equals(segs[1], "Microsoft", StringComparison.OrdinalIgnoreCase))
            {
                return segs.Length == 6 &&
                       string.Equals(segs[2], "Windows", StringComparison.OrdinalIgnoreCase) &&
                       string.Equals(segs[3], "CurrentVersion", StringComparison.OrdinalIgnoreCase) &&
                       string.Equals(segs[4], "Uninstall", StringComparison.OrdinalIgnoreCase) &&
                       !string.IsNullOrWhiteSpace(segs[5]);
            }

            if (ProtectedSoftwareRegKeys.Contains(segs[1])) return false;
            return true;
        }

        public static bool IsSafeRemovableRegistryValueKey(string fullPath, string valueName)
        {
            if (string.IsNullOrWhiteSpace(valueName) ||
                string.IsNullOrWhiteSpace(fullPath) ||
                fullPath.IndexOf('"') >= 0 ||
                fullPath.IndexOf('\r') >= 0 ||
                fullPath.IndexOf('\n') >= 0)
            {
                return false;
            }

            RegistryHive hive;
            RegistryView view;
            string subPath;
            if (!RemnantScanner.TryParseRegistryPath(fullPath, out hive, out view, out subPath)) return false;

            subPath = (subPath ?? string.Empty).TrimEnd('\\');
            if (string.Equals(subPath, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(subPath, @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return IsSafeRemovableRegistryKey(fullPath);
        }

        public static bool IsCurrentProcessAdmin()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(id);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool RestartAsAdmin()
        {
            try
            {
                string exe = Assembly.GetExecutingAssembly().Location;
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exe;
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static string NormalizeMsiUninstallArgs(string args)
        {
            if (string.IsNullOrEmpty(args)) return string.Empty;
            return Regex.Replace(args, @"(^|\s)[/-]I(?=\s|\{|""|$)", "$1/X", RegexOptions.IgnoreCase);
        }

        public static bool LaunchStandardUninstaller(InstalledApp app, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (app == null || string.IsNullOrWhiteSpace(app.UninstallString))
            {
                errorMessage = "该应用没有可用的卸载命令。";
                return false;
            }

            string cmd = app.UninstallString.Trim();
            string exe = RegistryScanner.ExtractExecutablePath(cmd);
            string args = RegistryScanner.ExtractArguments(cmd);

            if (string.IsNullOrWhiteSpace(exe))
            {
                errorMessage = "无法解析卸载命令: " + cmd;
                return false;
            }

            // Convert MsiExec /I{GUID} or /I {GUID} -> /X{GUID} so it actually uninstalls
            if (RegistryScanner.IsMsiCommand(exe))
            {
                args = NormalizeMsiUninstallArgs(args);
            }
            else if (Path.IsPathRooted(exe) && !File.Exists(exe))
            {
                errorMessage = "找不到卸载程序文件: " + exe;
                return false;
            }

            try
            {
                // Snapshot existing temp uninstaller PIDs (NSIS Au_.exe / Inno _iu*.tmp) before launching
                HashSet<int> existingHelperPids = SnapshotTempUninstallerPids();

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exe;
                psi.Arguments = args;
                psi.UseShellExecute = true;
                if (Path.IsPathRooted(exe) && File.Exists(exe))
                {
                    psi.WorkingDirectory = Path.GetDirectoryName(exe);
                }

                Stopwatch sw = Stopwatch.StartNew();
                using (Process proc = Process.Start(psi))
                {
                    if (proc != null)
                    {
                        proc.WaitForExit();
                    }
                }
                sw.Stop();

                // Many NSIS / Inno Setup / Electron uninstallers copy themselves to %TEMP% and exit the parent immediately.
                // If parent exited quickly (< 4s), wait for any newly spawned temp uninstaller child process to finish.
                if (sw.ElapsedMilliseconds < 4000)
                {
                    System.Threading.Thread.Sleep(600);
                    WaitForNewTempUninstallers(existingHelperPids);
                }

                return true;
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223)
                {
                    errorMessage = "用户取消了卸载程序的 UAC 授权。";
                    return false;
                }
                errorMessage = "启动卸载程序失败: " + ex.Message;
                return false;
            }
            catch (Exception ex)
            {
                errorMessage = "启动卸载程序失败: " + ex.Message;
                return false;
            }
        }

        public static CleanupSummary ExecuteCleanup(
            string appName,
            List<RemnantItem> selectedItems,
            bool useRecycleBin,
            bool backupRegistry)
        {
            CleanupSummary summary = new CleanupSummary();
            if (selectedItems == null || selectedItems.Count == 0)
            {
                return summary;
            }

            string safeApp = Regex.Replace(appName ?? "App", @"[^A-Za-z0-9\u4e00-\u9fff_-]", "_");
            if (safeApp.Length > 40) safeApp = safeApp.Substring(0, 40);

            string backupDir = Path.Combine(
                BackupRootDir,
                DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + safeApp);

            bool hasRegItems = selectedItems.Any(delegate(RemnantItem x)
            {
                return x.Kind == RemnantKind.RegistryKey ||
                       x.Kind == RemnantKind.RegistryValue ||
                       x.Kind == RemnantKind.StartupEntry ||
                       x.Kind == RemnantKind.ScheduledTask ||
                       x.Kind == RemnantKind.PathEntry;
            });

            if (backupRegistry && hasRegItems)
            {
                try
                {
                    Directory.CreateDirectory(backupDir);
                    summary.BackupDir = backupDir;
                }
                catch { }
            }

            bool isAdmin = IsCurrentProcessAdmin();
            List<CleanupPlanItem> directItems = new List<CleanupPlanItem>();
            List<CleanupPlanItem> elevatedItems = new List<CleanupPlanItem>();

            for (int i = 0; i < selectedItems.Count; i++)
            {
                RemnantItem item = selectedItems[i];
                CleanupPlanItem pi = new CleanupPlanItem
                {
                    Kind = item.Kind.ToString(),
                    Path = item.Path,
                    ValueName = item.ValueName,
                    IsWow6432 = item.IsWow6432
                };

                if (!isAdmin && item.RequiresAdmin)
                {
                    elevatedItems.Add(pi);
                }
                else
                {
                    directItems.Add(pi);
                }
            }

            // 1. Execute non-admin items (or all items if already admin) directly
            if (directItems.Count > 0)
            {
                List<CleanupItemResult> res = ExecutePlanItems(directItems, useRecycleBin, backupRegistry, backupDir);
                summary.Results.AddRange(res);
            }

            // 2. Batch all admin-only items into a SINGLE elevated worker call
            if (elevatedItems.Count > 0)
            {
                string tempGuid = Guid.NewGuid().ToString("N");
                Directory.CreateDirectory(IpcDir);
                string planPath = Path.Combine(IpcDir, "sweeply_plan_" + tempGuid + ".xml");
                string resultPath = Path.Combine(IpcDir, "sweeply_result_" + tempGuid + ".xml");

                try
                {
                    CleanupPlan plan = new CleanupPlan
                    {
                        AppName = appName,
                        UseRecycleBin = useRecycleBin,
                        BackupRegistry = backupRegistry,
                        BackupDir = backupDir,
                        ResultPath = resultPath,
                        Items = elevatedItems
                    };

                    SerializeToFile(planPath, plan);

                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = Assembly.GetExecutingAssembly().Location;
                    psi.Arguments = string.Format("--elevated-clean \"{0}\"", planPath);
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";
                    psi.WindowStyle = ProcessWindowStyle.Hidden;

                    using (Process proc = Process.Start(psi))
                    {
                        if (proc != null)
                        {
                            proc.WaitForExit();
                        }
                    }

                    if (File.Exists(resultPath))
                    {
                        List<CleanupItemResult> elevResults = DeserializeFromFile<List<CleanupItemResult>>(resultPath);
                        if (elevResults != null)
                        {
                            summary.Results.AddRange(elevResults);
                        }
                    }
                    else
                    {
                        for (int i = 0; i < elevatedItems.Count; i++)
                        {
                            summary.Results.Add(new CleanupItemResult
                            {
                                Path = elevatedItems[i].Path,
                                Kind = elevatedItems[i].Kind,
                                Success = false,
                                VerifiedGone = false,
                                Message = "提权清理进程未返回结果。"
                            });
                        }
                    }
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    if (ex.NativeErrorCode == 1223)
                    {
                        summary.UserCanceledElevation = true;
                        for (int i = 0; i < elevatedItems.Count; i++)
                        {
                            summary.Results.Add(new CleanupItemResult
                            {
                                Path = elevatedItems[i].Path,
                                Kind = elevatedItems[i].Kind,
                                Success = false,
                                VerifiedGone = false,
                                Message = "用户取消了管理员 UAC 授权。"
                            });
                        }
                    }
                    else
                    {
                        for (int i = 0; i < elevatedItems.Count; i++)
                        {
                            summary.Results.Add(new CleanupItemResult
                            {
                                Path = elevatedItems[i].Path,
                                Kind = elevatedItems[i].Kind,
                                Success = false,
                                VerifiedGone = false,
                                Message = "启动提权进程失败: " + ex.Message
                            });
                        }
                    }
                }
                finally
                {
                    try { if (File.Exists(planPath)) File.Delete(planPath); } catch { }
                    try { if (File.Exists(resultPath)) File.Delete(resultPath); } catch { }
                }
            }

            // Compute tallies and write cleanup log
            for (int i = 0; i < summary.Results.Count; i++)
            {
                if (summary.Results[i].Success) summary.SucceededCount++;
                else summary.FailedCount++;
            }

            WriteCleanupLog(backupDir, appName, summary);
            return summary;
        }

        public static int RunElevatedWorker(string planPath)
        {
            try
            {
                string canonicalPlanPath, dummyResult, dummyBackup;
                if (!ValidateElevatedIpcPaths(
                    planPath,
                    "sweeply_plan_",
                    "sweeply_result_",
                    null,
                    null,
                    true,
                    out canonicalPlanPath,
                    out dummyResult,
                    out dummyBackup))
                {
                    return 4;
                }

                CleanupPlan plan = DeserializeFromFile<CleanupPlan>(canonicalPlanPath);
                if (plan == null || plan.Items == null) return 3;

                string validatedResultPath, validatedBackupDir;
                if (!ValidateElevatedIpcPaths(
                    canonicalPlanPath,
                    "sweeply_plan_",
                    "sweeply_result_",
                    plan.ResultPath,
                    plan.BackupDir,
                    true,
                    out canonicalPlanPath,
                    out validatedResultPath,
                    out validatedBackupDir))
                {
                    return 5;
                }

                if (plan.BackupRegistry && !string.IsNullOrWhiteSpace(validatedBackupDir))
                {
                    try { Directory.CreateDirectory(validatedBackupDir); } catch { }
                }

                List<CleanupItemResult> results = ExecutePlanItems(
                    plan.Items,
                    plan.UseRecycleBin,
                    plan.BackupRegistry,
                    validatedBackupDir);

                if (!string.IsNullOrWhiteSpace(validatedResultPath))
                {
                    SerializeToFile(validatedResultPath, results);
                }
                return 0;
            }
            catch
            {
                return 1;
            }
        }

        private static List<CleanupItemResult> ExecutePlanItems(
            List<CleanupPlanItem> items,
            bool useRecycleBin,
            bool backupRegistry,
            string backupDir)
        {
            List<CleanupItemResult> results = new List<CleanupItemResult>();
            int regBackupIndex = 1;

            for (int i = 0; i < items.Count; i++)
            {
                CleanupPlanItem item = items[i];
                RemnantKind kind;
                if (!Enum.TryParse<RemnantKind>(item.Kind, out kind))
                {
                    continue;
                }

                CleanupItemResult res = new CleanupItemResult
                {
                    Path = item.Path,
                    Kind = item.Kind
                };

                try
                {
                    switch (kind)
                    {
                        case RemnantKind.EmptyInstallDir:
                        case RemnantKind.InstallDir:
                        case RemnantKind.UserDataDir:
                            DeleteDirectorySafe(item.Path, useRecycleBin, res);
                            break;

                        case RemnantKind.Shortcut:
                            DeleteFileSafe(item.Path, useRecycleBin, res);
                            break;

                        case RemnantKind.RegistryKey:
                            DeleteRegistryKeySafe(item.Path, backupRegistry, backupDir, ref regBackupIndex, res);
                            break;

                        case RemnantKind.RegistryValue:
                        case RemnantKind.StartupEntry:
                            DeleteRegistryValueSafe(item.Path, item.ValueName, backupRegistry, backupDir, ref regBackupIndex, res);
                            break;

                        case RemnantKind.ScheduledTask:
                            StartupActionResult taskRes = StartupManager.ExecuteTaskDeleteDirect(item.Path, backupRegistry, backupDir);
                            res.Success = taskRes.Success;
                            res.VerifiedGone = taskRes.Success;
                            res.Message = taskRes.Message;
                            break;

                        case RemnantKind.PathEntry:
                            RemovePathEntrySafe(item.Path, item.ValueName, backupRegistry, backupDir, ref regBackupIndex, res);
                            break;
                    }
                }
                catch (Exception ex)
                {
                    res.Success = false;
                    res.VerifiedGone = false;
                    res.Message = ex.Message;
                }

                results.Add(res);
            }

            return results;
        }

        private static void DeleteDirectorySafe(string dirPath, bool useRecycleBin, CleanupItemResult res)
        {
            if (!RemnantScanner.IsSafeRemovableAppDir(dirPath))
            {
                res.Success = false;
                res.Message = "安全拦截：禁止删除系统核心或共享父目录。";
                return;
            }

            if (!Directory.Exists(dirPath))
            {
                res.Success = true;
                res.VerifiedGone = true;
                res.Message = "目录已不存在。";
                return;
            }

            bool rootIsReparse = (File.GetAttributes(dirPath) & FileAttributes.ReparsePoint) != 0;
            bool fellBackDirect = false;
            if (rootIsReparse)
            {
                DeleteDirectoryNoFollowReparse(dirPath);
            }
            else if (useRecycleBin)
            {
                try
                {
                    FileSystem.DeleteDirectory(dirPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                }
                catch
                {
                    // Fallback to reparse-point-safe direct delete if Recycle Bin fails
                    fellBackDirect = true;
                    DeleteDirectoryNoFollowReparse(dirPath);
                }
            }
            else
            {
                DeleteDirectoryNoFollowReparse(dirPath);
            }

            bool gone = !Directory.Exists(dirPath);
            res.Success = gone;
            res.VerifiedGone = gone;
            if (gone)
            {
                if (rootIsReparse)
                {
                    res.Message = "已解除目录联接/符号链接（未触及目标目录）并验证删除";
                }
                else if (useRecycleBin && !fellBackDirect)
                {
                    res.Message = "已移入回收站并验证删除";
                }
                else if (fellBackDirect)
                {
                    res.Message = "回收站不可用，已安全永久删除并验证";
                }
                else
                {
                    res.Message = "已永久删除并验证";
                }
            }
            else
            {
                res.Message = "删除后目录仍存在（可能被进程占用）";
            }
        }

        private static void DeleteFileSafe(string filePath, bool useRecycleBin, CleanupItemResult res)
        {
            if (!IsSafeRemovableShortcutFile(filePath))
            {
                res.Success = false;
                res.Message = "安全拦截：仅允许删除桌面、开始菜单或启动文件夹中的快捷方式与启动项。";
                return;
            }

            if (!File.Exists(filePath))
            {
                res.Success = true;
                res.VerifiedGone = true;
                res.Message = "文件已不存在。";
                return;
            }

            if (useRecycleBin)
            {
                try
                {
                    FileSystem.DeleteFile(filePath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                }
                catch
                {
                    File.SetAttributes(filePath, FileAttributes.Normal);
                    File.Delete(filePath);
                }
            }
            else
            {
                File.SetAttributes(filePath, FileAttributes.Normal);
                File.Delete(filePath);
            }

            bool gone = !File.Exists(filePath);
            if (gone)
            {
                try
                {
                    string full = Path.GetFullPath(filePath);
                    string parentDir = Path.GetDirectoryName(full);
                    if (!string.IsNullOrWhiteSpace(parentDir))
                    {
                        parentDir = parentDir.TrimEnd('\\', '/');
                        string userStartup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                        string commonStartup = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
                        string fileName = Path.GetFileName(full);

                        if ((!string.IsNullOrWhiteSpace(userStartup) && string.Equals(parentDir, Path.GetFullPath(userStartup).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) ||
                            IsSingleUserProfileSubPath(parentDir, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup", true))
                        {
                            StartupManager.TryDeleteApprovedEntry(StartupSource.UserStartupFolder, fileName);
                        }
                        else if (!string.IsNullOrWhiteSpace(commonStartup) && string.Equals(parentDir, Path.GetFullPath(commonStartup).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                        {
                            StartupManager.TryDeleteApprovedEntry(StartupSource.CommonStartupFolder, fileName);
                        }
                    }
                }
                catch { }
            }

            res.Success = gone;
            res.VerifiedGone = gone;
            res.Message = gone ? (useRecycleBin ? "已移入回收站并验证删除" : "已删除并验证") : "文件仍存在";
        }

        private static void DeleteRegistryKeySafe(
            string fullPath,
            bool backupRegistry,
            string backupDir,
            ref int backupIndex,
            CleanupItemResult res)
        {
            if (!IsSafeRemovableRegistryKey(fullPath))
            {
                res.Success = false;
                res.Message = "安全拦截：禁止删除受保护的系统注册表键。";
                return;
            }

            RegistryHive hive;
            RegistryView view;
            string subPath;
            if (!RemnantScanner.TryParseRegistryPath(fullPath, out hive, out view, out subPath))
            {
                res.Success = false;
                res.Message = "无法解析注册表路径。";
                return;
            }

            if (!RemnantScanner.RegistryKeyExists(fullPath))
            {
                res.Success = true;
                res.VerifiedGone = true;
                res.Message = "注册表键已不存在。";
                return;
            }

            if (backupRegistry && !string.IsNullOrWhiteSpace(backupDir))
            {
                ExportRegistryKey(fullPath, backupDir, backupIndex++);
            }

            int lastSlash = subPath.LastIndexOf('\\');
            if (lastSlash <= 0)
            {
                res.Success = false;
                res.Message = "安全拦截：禁止删除顶级注册表键。";
                return;
            }

            string parentPath = subPath.Substring(0, lastSlash);
            string leafName = subPath.Substring(lastSlash + 1);

            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
            using (RegistryKey parent = baseKey.OpenSubKey(parentPath, true))
            {
                if (parent == null)
                {
                    res.Success = false;
                    res.Message = "无法以写入权限打开父注册表键。";
                    return;
                }
                parent.DeleteSubKeyTree(leafName, false);
            }

            bool gone = !RemnantScanner.RegistryKeyExists(fullPath);
            res.Success = gone;
            res.VerifiedGone = gone;
            res.Message = gone ? (backupRegistry ? "已备份 .reg 并删除验证" : "已删除并验证") : "删除后注册表键仍存在";
        }

        private static void DeleteRegistryValueSafe(
            string fullPath,
            string valueName,
            bool backupRegistry,
            string backupDir,
            ref int backupIndex,
            CleanupItemResult res)
        {
            if (!IsSafeRemovableRegistryValueKey(fullPath, valueName))
            {
                res.Success = false;
                res.Message = "安全拦截：禁止修改受保护的系统注册表键值。";
                return;
            }

            RegistryHive hive;
            RegistryView view;
            string subPath;
            if (!RemnantScanner.TryParseRegistryPath(fullPath, out hive, out view, out subPath))
            {
                res.Success = false;
                res.Message = "无法解析注册表路径。";
                return;
            }

            if (backupRegistry && !string.IsNullOrWhiteSpace(backupDir))
            {
                ExportRegistryKey(fullPath, backupDir, backupIndex++);
            }

            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
            using (RegistryKey key = baseKey.OpenSubKey(subPath, true))
            {
                if (key == null)
                {
                    res.Success = true;
                    res.VerifiedGone = true;
                    res.Message = "注册表键已不存在。";
                    return;
                }

                key.DeleteValue(valueName, false);
                if (string.Equals(subPath.TrimEnd('\\'), @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", StringComparison.OrdinalIgnoreCase))
                {
                    StartupSource src = (hive == RegistryHive.CurrentUser)
                        ? StartupSource.RegistryCurrentUser
                        : (view == RegistryView.Registry32 ? StartupSource.RegistryLocalMachine32 : StartupSource.RegistryLocalMachine64);
                    StartupManager.TryDeleteApprovedEntry(src, valueName);
                }

                bool gone = (key.GetValue(valueName) == null);
                res.Success = gone;
                res.VerifiedGone = gone;
                res.Message = gone ? "已删除自启/注册表值并验证" : "删除后值仍存在";
            }
        }

        public static string RemovePathEntryFromRaw(string rawPath, string entryToRemove, out int removedCount)
        {
            removedCount = 0;
            if (string.IsNullOrEmpty(rawPath)) return string.Empty;

            string normRemoveRaw = RegistryScanner.NormalizeDirPath(entryToRemove ?? string.Empty);
            string normRemoveExpanded = RegistryScanner.NormalizeDirPath(
                Environment.ExpandEnvironmentVariables(entryToRemove ?? string.Empty));

            List<string> kept = new List<string>();
            string[] parts = rawPath.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string trimmed = parts[i].Trim();
                if (trimmed.Length == 0) continue;

                string normPartRaw = RegistryScanner.NormalizeDirPath(trimmed);
                string normPartExpanded = RegistryScanner.NormalizeDirPath(
                    Environment.ExpandEnvironmentVariables(trimmed));

                bool match =
                    (!string.IsNullOrEmpty(normRemoveRaw) && string.Equals(normPartRaw, normRemoveRaw, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(normRemoveExpanded) && string.Equals(normPartExpanded, normRemoveExpanded, StringComparison.OrdinalIgnoreCase));

                if (match)
                {
                    removedCount++;
                }
                else
                {
                    kept.Add(trimmed);
                }
            }

            return string.Join(";", kept.ToArray());
        }

        private static void RemovePathEntrySafe(
            string entryToRemove,
            string scope,
            bool backupRegistry,
            string backupDir,
            ref int backupIndex,
            CleanupItemResult res)
        {
            bool isMachine = string.Equals(scope, "Machine", StringComparison.OrdinalIgnoreCase);
            RegistryHive hive = isMachine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
            string subPath = isMachine
                ? @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment"
                : @"Environment";
            string fullDisplayPath = (isMachine ? @"HKLM\" : @"HKCU\") + subPath;

            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
            using (RegistryKey key = baseKey.OpenSubKey(subPath, true))
            {
                if (key == null)
                {
                    res.Success = false;
                    res.Message = "无法以写入权限打开环境变量注册表键。";
                    return;
                }

                object rawObj = key.GetValue("Path", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (rawObj == null)
                {
                    res.Success = true;
                    res.VerifiedGone = true;
                    res.Message = "PATH 环境变量不存在，无需移除。";
                    return;
                }

                RegistryValueKind origKind = key.GetValueKind("Path");
                string rawCurrent = rawObj as string ?? string.Empty;

                int removedCount;
                string updated = RemovePathEntryFromRaw(rawCurrent, entryToRemove, out removedCount);
                if (removedCount == 0)
                {
                    res.Success = true;
                    res.VerifiedGone = true;
                    res.Message = "PATH 中已不存在该条目。";
                    return;
                }

                if (isMachine && string.IsNullOrWhiteSpace(updated))
                {
                    res.Success = false;
                    res.Message = "安全拦截：拒绝将系统 PATH 清空。";
                    return;
                }

                if (backupRegistry && !string.IsNullOrWhiteSpace(backupDir))
                {
                    ExportRegistryKey(fullDisplayPath, backupDir, backupIndex++);
                }

                RegistryValueKind kindToWrite =
                    (origKind == RegistryValueKind.ExpandString || isMachine || updated.IndexOf('%') >= 0)
                        ? RegistryValueKind.ExpandString
                        : origKind;

                key.SetValue("Path", updated, kindToWrite);

                try
                {
                    UIntPtr dummy;
                    SendMessageTimeout(new IntPtr(0xFFFF), WM_SETTINGCHANGE, UIntPtr.Zero, "Environment", SMTO_ABORTIFHUNG, 3000, out dummy);
                }
                catch { }

                string verifyRaw = key.GetValue("Path", string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? string.Empty;
                int stillPresent;
                RemovePathEntryFromRaw(verifyRaw, entryToRemove, out stillPresent);
                bool kindOk = (kindToWrite != RegistryValueKind.ExpandString || key.GetValueKind("Path") == RegistryValueKind.ExpandString);
                bool gone = (stillPresent == 0) && kindOk;

                res.Success = gone;
                res.VerifiedGone = (stillPresent == 0);
                if (gone)
                {
                    string backupNote = (backupRegistry && !string.IsNullOrWhiteSpace(backupDir)) ? "已备份 .reg 并" : "已";
                    string typeNote = (kindToWrite == RegistryValueKind.ExpandString) ? "（已保留 REG_EXPAND_SZ 类型）" : "";
                    res.Message = backupNote + "从 PATH 移除并验证" + typeNote;
                }
                else
                {
                    res.Message = (stillPresent > 0)
                        ? "移除 PATH 条目失败"
                        : "PATH 条目已移除，但注册表值类型校验未通过";
                }
            }
        }

        private static void ExportRegistryKey(string fullPath, string backupDir, int index)
        {
            try
            {
                Directory.CreateDirectory(backupDir);
                int slot = index < 1 ? 1 : index;
                string outFile = Path.Combine(backupDir, string.Format("{0:D2}_reg_backup.reg", slot));
                while (File.Exists(outFile) && slot < 999)
                {
                    slot++;
                    outFile = Path.Combine(backupDir, string.Format("{0:D2}_reg_backup.reg", slot));
                }

                string regPath = fullPath;
                if (regPath.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase))
                {
                    regPath = @"HKEY_LOCAL_MACHINE\" + regPath.Substring(5);
                }
                else if (regPath.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase))
                {
                    regPath = @"HKEY_CURRENT_USER\" + regPath.Substring(5);
                }

                string regViewFlag = regPath.IndexOf(@"\WOW6432Node\", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "/reg:32"
                    : "/reg:64";

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "reg.exe";
                psi.Arguments = string.Format("export \"{0}\" \"{1}\" /y {2}", regPath, outFile, regViewFlag);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;

                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(10000);
                }
            }
            catch
            {
            }
        }

        private static void WriteCleanupLog(string backupDir, string appName, CleanupSummary summary)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(backupDir)) return;
                Directory.CreateDirectory(backupDir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("Sweeply Cleanup Log");
                sb.AppendLine("Time: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("App: " + (appName ?? ""));
                sb.AppendLine(string.Format("Succeeded: {0}, Failed: {1}", summary.SucceededCount, summary.FailedCount));
                sb.AppendLine(new string('-', 60));
                for (int i = 0; i < summary.Results.Count; i++)
                {
                    CleanupItemResult r = summary.Results[i];
                    sb.AppendLine(string.Format("[{0}] ({1}) {2} -> {3}",
                        r.Success ? "OK" : "FAIL",
                        r.Kind,
                        r.Path,
                        r.Message));
                }
                File.WriteAllText(Path.Combine(backupDir, "cleanup_log.txt"), sb.ToString(), Encoding.UTF8);
            }
            catch
            {
            }
        }

        private static HashSet<int> SnapshotTempUninstallerPids()
        {
            HashSet<int> pids = new HashSet<int>();
            try
            {
                Process[] all = Process.GetProcesses();
                for (int i = 0; i < all.Length; i++)
                {
                    try
                    {
                        if (IsLikelyTempUninstaller(all[i].ProcessName))
                        {
                            pids.Add(all[i].Id);
                        }
                    }
                    catch { }
                    finally { all[i].Dispose(); }
                }
            }
            catch { }
            return pids;
        }

        private static string TryGetProcessImagePath(Process proc)
        {
            if (proc == null) return string.Empty;
            IntPtr hProc = IntPtr.Zero;
            try
            {
                hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, proc.Id);
                if (hProc != IntPtr.Zero)
                {
                    StringBuilder sb = new StringBuilder(1024);
                    uint size = (uint)sb.Capacity;
                    if (QueryFullProcessImageName(hProc, 0, sb, ref size) && size > 0)
                    {
                        return sb.ToString(0, (int)size);
                    }
                }
            }
            catch { }
            finally
            {
                if (hProc != IntPtr.Zero)
                {
                    try { CloseHandle(hProc); } catch { }
                }
            }

            try
            {
                ProcessModule mod = proc.MainModule;
                if (mod != null && !string.IsNullOrWhiteSpace(mod.FileName))
                {
                    return mod.FileName;
                }
            }
            catch { }
            return string.Empty;
        }

        public static bool IsTempUninstallerPath(string imagePath)
        {
            if (string.IsNullOrWhiteSpace(imagePath)) return false;
            try
            {
                string userTemp = Path.GetTempPath();
                if (!string.IsNullOrWhiteSpace(userTemp) && IsPathUnderDirectory(imagePath, userTemp))
                {
                    return true;
                }
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                if (!string.IsNullOrWhiteSpace(winDir))
                {
                    string winTemp = Path.Combine(winDir, "Temp");
                    if (IsPathUnderDirectory(imagePath, winTemp)) return true;
                }
            }
            catch { }
            return false;
        }

        public static bool IsLikelyTempUninstallerProcess(string procName, string imagePath)
        {
            if (!IsLikelyTempUninstaller(procName)) return false;
            if (!string.IsNullOrWhiteSpace(imagePath))
            {
                return IsTempUninstallerPath(imagePath);
            }
            // Fallback when image path is inaccessible (e.g. elevated child): accept only highly specific temp prefixes
            string n = procName.ToLowerInvariant();
            return n == "au_" || n.StartsWith("au_") || n.StartsWith("_iu") || n.StartsWith("~nsu");
        }

        private static void WaitForNewTempUninstallers(HashSet<int> existingPids)
        {
            List<Process> spawned = new List<Process>();
            try
            {
                Process[] all = Process.GetProcesses();
                for (int i = 0; i < all.Length; i++)
                {
                    bool keep = false;
                    try
                    {
                        if (!existingPids.Contains(all[i].Id) && IsLikelyTempUninstaller(all[i].ProcessName))
                        {
                            string imagePath = TryGetProcessImagePath(all[i]);
                            if (IsLikelyTempUninstallerProcess(all[i].ProcessName, imagePath))
                            {
                                spawned.Add(all[i]);
                                keep = true;
                            }
                        }
                    }
                    catch { }
                    if (!keep) all[i].Dispose();
                }

                Stopwatch waitSw = Stopwatch.StartNew();
                for (int i = 0; i < spawned.Count; i++)
                {
                    int remaining = MaxTempUninstallerWaitMs - (int)waitSw.ElapsedMilliseconds;
                    if (remaining <= 0) break;
                    try { spawned[i].WaitForExit(remaining); } catch { }
                }
            }
            catch { }
            finally
            {
                for (int i = 0; i < spawned.Count; i++)
                {
                    try { spawned[i].Dispose(); } catch { }
                }
            }
        }

        private static bool IsLikelyTempUninstaller(string procName)
        {
            if (string.IsNullOrWhiteSpace(procName)) return false;
            string n = procName.ToLowerInvariant();
            return n == "au_" || n.StartsWith("au_") || n.StartsWith("_iu") ||
                   n.StartsWith("un_") || n.StartsWith("unins") || n.StartsWith("~nsu");
        }

        public static void DeleteDirectoryNoFollowReparse(string rootDir)
        {
            if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir)) return;

            FileAttributes rootAttr = File.GetAttributes(rootDir);
            if ((rootAttr & FileAttributes.ReparsePoint) != 0)
            {
                // Unlink junction / directory symlink itself without touching target or its attributes
                Directory.Delete(rootDir, false);
                return;
            }

            Stack<string> walkStack = new Stack<string>();
            Stack<string> deleteOrder = new Stack<string>();
            Exception firstError = null;
            walkStack.Push(rootDir);

            while (walkStack.Count > 0)
            {
                string current = walkStack.Pop();
                FileAttributes dirAttr;
                try
                {
                    dirAttr = File.GetAttributes(current);
                }
                catch (Exception ex)
                {
                    if (firstError == null) firstError = ex;
                    continue;
                }

                if ((dirAttr & FileAttributes.ReparsePoint) != 0)
                {
                    // Never enumerate or clear attributes inside a reparse point!
                    try
                    {
                        Directory.Delete(current, false);
                    }
                    catch (Exception ex)
                    {
                        if (firstError == null) firstError = ex;
                    }
                    continue;
                }

                try
                {
                    string[] files = Directory.GetFiles(current);
                    for (int i = 0; i < files.Length; i++)
                    {
                        string file = files[i];
                        try
                        {
                            FileAttributes fAttr = File.GetAttributes(file);
                            // Never call SetAttributes on file symlinks (follows link target on Win32)
                            if ((fAttr & FileAttributes.ReparsePoint) == 0 &&
                                (fAttr & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System)) != 0)
                            {
                                try { File.SetAttributes(file, FileAttributes.Normal); } catch { }
                            }
                            File.Delete(file);
                        }
                        catch (Exception ex)
                        {
                            if (firstError == null) firstError = ex;
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (firstError == null) firstError = ex;
                }

                deleteOrder.Push(current);

                try
                {
                    string[] subDirs = Directory.GetDirectories(current);
                    for (int i = 0; i < subDirs.Length; i++)
                    {
                        walkStack.Push(subDirs[i]);
                    }
                }
                catch (Exception ex)
                {
                    if (firstError == null) firstError = ex;
                }
            }

            while (deleteOrder.Count > 0)
            {
                string emptyDir = deleteOrder.Pop();
                try
                {
                    FileAttributes dAttr = File.GetAttributes(emptyDir);
                    if ((dAttr & FileAttributes.ReadOnly) != 0 && (dAttr & FileAttributes.ReparsePoint) == 0)
                    {
                        try { File.SetAttributes(emptyDir, dAttr & ~FileAttributes.ReadOnly); } catch { }
                    }
                    Directory.Delete(emptyDir, false);
                }
                catch (Exception ex)
                {
                    if (firstError == null) firstError = ex;
                }
            }

            if (Directory.Exists(rootDir) && firstError != null)
            {
                throw firstError;
            }
        }

        private static void SerializeToFile<T>(string path, T obj)
        {
            XmlSerializer xs = new XmlSerializer(typeof(T));
            using (StreamWriter sw = new StreamWriter(path, false, Encoding.UTF8))
            {
                xs.Serialize(sw, obj);
            }
        }

        private static T DeserializeFromFile<T>(string path)
        {
            XmlSerializer xs = new XmlSerializer(typeof(T));
            using (StreamReader sr = new StreamReader(path, Encoding.UTF8))
            {
                return (T)xs.Deserialize(sr);
            }
        }
    }
}
