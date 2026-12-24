using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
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

            // Convert MsiExec /I {GUID} -> /X {GUID} so it actually uninstalls
            if (RegistryScanner.IsMsiCommand(exe))
            {
                args = Regex.Replace(args, @"(^|\s)/I(\s|$)", "$1/X$2", RegexOptions.IgnoreCase);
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
                       x.Kind == RemnantKind.ScheduledTask;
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
                string planPath = Path.Combine(Path.GetTempPath(), "sweeply_plan_" + tempGuid + ".xml");
                string resultPath = Path.Combine(Path.GetTempPath(), "sweeply_result_" + tempGuid + ".xml");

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
                if (!File.Exists(planPath)) return 2;
                CleanupPlan plan = DeserializeFromFile<CleanupPlan>(planPath);
                if (plan == null || plan.Items == null) return 3;

                if (plan.BackupRegistry && !string.IsNullOrWhiteSpace(plan.BackupDir))
                {
                    try { Directory.CreateDirectory(plan.BackupDir); } catch { }
                }

                List<CleanupItemResult> results = ExecutePlanItems(
                    plan.Items,
                    plan.UseRecycleBin,
                    plan.BackupRegistry,
                    plan.BackupDir);

                if (!string.IsNullOrWhiteSpace(plan.ResultPath))
                {
                    SerializeToFile(plan.ResultPath, results);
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
                            RemovePathEntrySafe(item.Path, item.ValueName, res);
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

            if (useRecycleBin)
            {
                try
                {
                    FileSystem.DeleteDirectory(dirPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                }
                catch
                {
                    // Fallback to direct delete if Recycle Bin fails (e.g. long path or empty root folder restriction)
                    ClearAttributesRecursive(dirPath);
                    Directory.Delete(dirPath, true);
                }
            }
            else
            {
                ClearAttributesRecursive(dirPath);
                Directory.Delete(dirPath, true);
            }

            bool gone = !Directory.Exists(dirPath);
            res.Success = gone;
            res.VerifiedGone = gone;
            res.Message = gone ? (useRecycleBin ? "已移入回收站并验证删除" : "已永久删除并验证") : "删除后目录仍存在（可能被进程占用）";
        }

        private static void DeleteFileSafe(string filePath, bool useRecycleBin, CleanupItemResult res)
        {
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
                bool gone = (key.GetValue(valueName) == null);
                res.Success = gone;
                res.VerifiedGone = gone;
                res.Message = gone ? "已删除自启/注册表值并验证" : "删除后值仍存在";
            }
        }

        private static void RemovePathEntrySafe(string entryToRemove, string scope, CleanupItemResult res)
        {
            EnvironmentVariableTarget target = string.Equals(scope, "Machine", StringComparison.OrdinalIgnoreCase)
                ? EnvironmentVariableTarget.Machine
                : EnvironmentVariableTarget.User;

            string current = Environment.GetEnvironmentVariable("Path", target) ?? string.Empty;
            string normRemove = RegistryScanner.NormalizeDirPath(entryToRemove);

            List<string> kept = new List<string>();
            string[] parts = current.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string norm = RegistryScanner.NormalizeDirPath(parts[i]);
                if (!string.Equals(norm, normRemove, StringComparison.OrdinalIgnoreCase))
                {
                    kept.Add(parts[i]);
                }
            }

            string updated = string.Join(";", kept.ToArray());
            Environment.SetEnvironmentVariable("Path", updated, target);

            string verify = Environment.GetEnvironmentVariable("Path", target) ?? string.Empty;
            bool gone = !verify.Split(';').Any(delegate(string p)
            {
                return string.Equals(RegistryScanner.NormalizeDirPath(p), normRemove, StringComparison.OrdinalIgnoreCase);
            });

            res.Success = gone;
            res.VerifiedGone = gone;
            res.Message = gone ? "已从 PATH 移除并验证" : "移除 PATH 条目失败";
        }

        private static void ExportRegistryKey(string fullPath, string backupDir, int index)
        {
            try
            {
                Directory.CreateDirectory(backupDir);
                string fileName = string.Format("{0:D2}_reg_backup.reg", index);
                string outFile = Path.Combine(backupDir, fileName);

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

        private static void WaitForNewTempUninstallers(HashSet<int> existingPids)
        {
            try
            {
                List<Process> spawned = new List<Process>();
                Process[] all = Process.GetProcesses();
                for (int i = 0; i < all.Length; i++)
                {
                    bool keep = false;
                    try
                    {
                        if (!existingPids.Contains(all[i].Id) && IsLikelyTempUninstaller(all[i].ProcessName))
                        {
                            spawned.Add(all[i]);
                            keep = true;
                        }
                    }
                    catch { }
                    if (!keep) all[i].Dispose();
                }

                for (int i = 0; i < spawned.Count; i++)
                {
                    try { spawned[i].WaitForExit(); } catch { }
                    finally { spawned[i].Dispose(); }
                }
            }
            catch { }
        }

        private static bool IsLikelyTempUninstaller(string procName)
        {
            if (string.IsNullOrWhiteSpace(procName)) return false;
            string n = procName.ToLowerInvariant();
            return n == "au_" || n.StartsWith("au_") || n.StartsWith("_iu") ||
                   n.StartsWith("un_") || n.StartsWith("unins") || n.StartsWith("~nsu");
        }

        private static void ClearAttributesRecursive(string dir)
        {
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*", System.IO.SearchOption.AllDirectories))
                {
                    try { File.SetAttributes(f, FileAttributes.Normal); } catch { }
                }
            }
            catch
            {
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
