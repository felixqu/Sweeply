using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Serialization;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

namespace Sweeply
{
    public static class StartupManager
    {
        private const string RunSubPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        private const string ApprovedRunSubPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        private const string ApprovedRun32SubPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";
        private const string ApprovedFolderSubPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";

        public static List<StartupItem> ScanStartupItems()
        {
            List<StartupItem> items = new List<StartupItem>();

            ScanRunKey(RegistryHive.CurrentUser, RegistryView.Default, StartupSource.RegistryCurrentUser,
                @"HKCU\" + RunSubPath, "用户注册表 (HKCU)", false, ApprovedRunSubPath, items);

            ScanRunKey(RegistryHive.LocalMachine, RegistryView.Registry64, StartupSource.RegistryLocalMachine64,
                @"HKLM\" + RunSubPath, "系统注册表 64位", true, ApprovedRunSubPath, items);

            ScanRunKey(RegistryHive.LocalMachine, RegistryView.Registry32, StartupSource.RegistryLocalMachine32,
                @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "系统注册表 32位", true, ApprovedRun32SubPath, items);

            string userStartupDir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            ScanStartupFolder(userStartupDir, StartupSource.UserStartupFolder, "用户启动文件夹", false,
                RegistryHive.CurrentUser, items);

            string commonStartupDir = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
            ScanStartupFolder(commonStartupDir, StartupSource.CommonStartupFolder, "公共启动文件夹", true,
                RegistryHive.LocalMachine, items);

            AnnotateDuplicatesAndDisambiguate(items);

            items.Sort(delegate(StartupItem a, StartupItem b)
            {
                int m = (b.IsTargetMissing ? 1 : 0).CompareTo(a.IsTargetMissing ? 1 : 0);
                if (m != 0) return m;
                int d = (b.IsDuplicate ? 1 : 0).CompareTo(a.IsDuplicate ? 1 : 0);
                if (d != 0) return d;
                // Keep duplicate pairs and same-app entries grouped cleanly together!
                int nameCmp = string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase);
                if (nameCmp != 0) return nameCmp;
                return a.Source.CompareTo(b.Source);
            });

            return items;
        }

        private static void AnnotateDuplicatesAndDisambiguate(List<StartupItem> items)
        {
            // 1. Populate ExecutableFileName for every item
            for (int i = 0; i < items.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(items[i].ExecutablePath))
                {
                    try { items[i].ExecutableFileName = Path.GetFileName(items[i].ExecutablePath); }
                    catch { items[i].ExecutableFileName = string.Empty; }
                }
            }

            // 2. Detect true duplicate startup entries (same normalized target exe + args registered in multiple places)
            Dictionary<string, List<StartupItem>> byCommand = new Dictionary<string, List<StartupItem>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < items.Count; i++)
            {
                string key = NormalizeCommandKey(items[i]);
                if (string.IsNullOrEmpty(key)) continue;
                List<StartupItem> bucket;
                if (!byCommand.TryGetValue(key, out bucket))
                {
                    bucket = new List<StartupItem>();
                    byCommand[key] = bucket;
                }
                bucket.Add(items[i]);
            }

            foreach (KeyValuePair<string, List<StartupItem>> kv in byCommand)
            {
                if (kv.Value.Count > 1)
                {
                    for (int i = 0; i < kv.Value.Count; i++)
                    {
                        StartupItem cur = kv.Value[i];
                        cur.IsDuplicate = true;
                        List<string> others = new List<string>();
                        for (int j = 0; j < kv.Value.Count; j++)
                        {
                            if (i == j) continue;
                            others.Add(kv.Value[j].SourceLabel + " [" + kv.Value[j].Name + "]");
                        }
                        cur.DuplicateHint = string.Format(
                            "检测到重复自启项（共 {0} 份完全相同的启动命令）：另一处位于 {1}。通常只需保留 1 份，多余条目可直接禁用或删除。",
                            kv.Value.Count,
                            string.Join("、", others.ToArray()));
                    }
                }
            }

            // 3. Disambiguate different executables that share the exact same ProductName (e.g. 3x "WebSocket Server")
            Dictionary<string, List<StartupItem>> byTitle = new Dictionary<string, List<StartupItem>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < items.Count; i++)
            {
                string t = (items[i].DisplayName ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(t)) continue;
                List<StartupItem> bucket;
                if (!byTitle.TryGetValue(t, out bucket))
                {
                    bucket = new List<StartupItem>();
                    byTitle[t] = bucket;
                }
                bucket.Add(items[i]);
            }

            foreach (KeyValuePair<string, List<StartupItem>> kv in byTitle)
            {
                if (kv.Value.Count <= 1) continue;

                // Check if items under the same title point to DIFFERENT executables
                HashSet<string> uniqueKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    uniqueKeys.Add(NormalizeCommandKey(kv.Value[i]));
                }

                if (uniqueKeys.Count > 1)
                {
                    for (int i = 0; i < kv.Value.Count; i++)
                    {
                        StartupItem it = kv.Value[i];
                        string tag = !string.IsNullOrWhiteSpace(it.Name) ? it.Name : it.ExecutableFileName;
                        if (!string.IsNullOrWhiteSpace(tag) &&
                            it.DisplayName.IndexOf(tag, StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            it.DisplayName = it.DisplayName + " (" + tag + ")";
                        }
                    }
                }
            }
        }

        private static string NormalizeCommandKey(StartupItem item)
        {
            if (item == null) return string.Empty;
            string exe = RegistryScanner.NormalizeDirPath(item.ExecutablePath);
            string args = RegistryScanner.ExtractArguments(item.Command);
            if (!string.IsNullOrWhiteSpace(exe))
            {
                string normArgs = Regex.Replace((args ?? string.Empty).Trim(), @"\s+", " ").ToLowerInvariant();
                return exe.ToLowerInvariant() + "|" + normArgs;
            }
            return Regex.Replace((item.Command ?? string.Empty).Trim(), @"\s+", " ").ToLowerInvariant();
        }

        private static void ScanRunKey(
            RegistryHive hive,
            RegistryView view,
            StartupSource source,
            string fullKeyDisplay,
            string sourceLabel,
            bool requiresAdmin,
            string approvedSubPath,
            List<StartupItem> results)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey runKey = baseKey.OpenSubKey(RunSubPath, false))
                {
                    if (runKey == null) return;

                    string[] names = runKey.GetValueNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        string valName = names[i];
                        if (string.IsNullOrWhiteSpace(valName)) continue;

                        string cmd = runKey.GetValue(valName) as string;
                        if (string.IsNullOrWhiteSpace(cmd)) continue;

                        string exePath = RegistryScanner.ExtractExecutablePath(cmd);
                        bool missing = false;
                        if (!string.IsNullOrWhiteSpace(exePath) && Path.IsPathRooted(exePath) && exePath.Length >= 3 && exePath[1] == ':')
                        {
                            missing = !File.Exists(exePath);
                        }

                        string fileDesc = string.Empty;
                        string company = string.Empty;
                        if (!missing && !string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
                        {
                            ReadFileVersionMeta(exePath, out fileDesc, out company);
                        }

                        bool enabled = ReadStartupApprovedEnabled(hive, approvedSubPath, valName);

                        StartupItem item = new StartupItem();
                        item.Id = source.ToString() + "|" + valName;
                        item.Name = valName;
                        item.DisplayName = !string.IsNullOrWhiteSpace(fileDesc) ? fileDesc : valName;
                        item.Publisher = company;
                        item.Command = cmd;
                        item.ExecutablePath = exePath ?? string.Empty;
                        item.LocationPath = fullKeyDisplay;
                        item.Source = source;
                        item.SourceLabel = sourceLabel;
                        item.RequiresAdmin = requiresAdmin;
                        item.IsTargetMissing = missing;
                        item.IsEnabled = enabled;

                        results.Add(item);
                    }
                }
            }
            catch
            {
            }
        }

        private static void ScanStartupFolder(
            string folderPath,
            StartupSource source,
            string sourceLabel,
            bool requiresAdmin,
            RegistryHive approvedHive,
            List<StartupItem> results)
        {
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) return;

            try
            {
                string[] files = Directory.GetFiles(folderPath);
                for (int i = 0; i < files.Length; i++)
                {
                    string file = files[i];
                    string fileName = Path.GetFileName(file);
                    if (string.Equals(fileName, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;

                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    string targetPath = file;
                    string command = file;
                    if (ext == ".lnk")
                    {
                        string resolved = ResolveShortcutTarget(file);
                        if (!string.IsNullOrWhiteSpace(resolved))
                        {
                            targetPath = resolved;
                            command = resolved;
                        }
                    }

                    bool missing = !string.IsNullOrWhiteSpace(targetPath) &&
                                   Path.IsPathRooted(targetPath) &&
                                   targetPath.Length >= 3 &&
                                   targetPath[1] == ':' &&
                                   !File.Exists(targetPath);

                    string fileDesc = string.Empty;
                    string company = string.Empty;
                    if (!missing && File.Exists(targetPath))
                    {
                        ReadFileVersionMeta(targetPath, out fileDesc, out company);
                    }

                    bool enabled = ReadStartupApprovedEnabled(approvedHive, ApprovedFolderSubPath, fileName);

                    StartupItem item = new StartupItem();
                    item.Id = source.ToString() + "|" + fileName;
                    item.Name = fileName;
                    item.DisplayName = Path.GetFileNameWithoutExtension(fileName);
                    item.Publisher = company;
                    item.Command = command;
                    item.ExecutablePath = targetPath;
                    item.LocationPath = file;
                    item.Source = source;
                    item.SourceLabel = sourceLabel;
                    item.RequiresAdmin = requiresAdmin;
                    item.IsTargetMissing = missing;
                    item.IsEnabled = enabled;

                    results.Add(item);
                }
            }
            catch
            {
            }
        }

        private static bool ReadStartupApprovedEnabled(RegistryHive hive, string subPath, string valueName)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (RegistryKey key = baseKey.OpenSubKey(subPath, false))
                {
                    if (key == null) return true;
                    byte[] data = key.GetValue(valueName) as byte[];
                    if (data == null || data.Length == 0) return true;

                    // Windows Task Manager convention: even first byte (0x02 / 0x06) = Enabled; odd (0x03 / 0x07) = Disabled
                    return (data[0] % 2) == 0;
                }
            }
            catch
            {
                return true;
            }
        }

        public static StartupActionResult SetStartupEnabled(StartupItem item, bool enable)
        {
            if (item == null)
            {
                return new StartupActionResult { Success = false, Message = "无效的自启项。" };
            }

            if (item.RequiresAdmin && !CleanupEngine.IsCurrentProcessAdmin())
            {
                return RunElevatedStartupAction(new StartupActionPlan
                {
                    Action = "Toggle",
                    Source = item.Source.ToString(),
                    Name = item.Name,
                    LocationPath = item.LocationPath,
                    Enable = enable
                });
            }

            return ExecuteToggleDirect(item.Source, item.Name, enable);
        }

        public static StartupActionResult DeleteStartupItem(StartupItem item, bool useRecycleBin, bool backupRegistry)
        {
            if (item == null)
            {
                return new StartupActionResult { Success = false, Message = "无效的自启项。" };
            }

            string safeName = Regex.Replace(item.DisplayName ?? item.Name ?? "Startup", @"[^A-Za-z0-9\u4e00-\u9fff_-]", "_");
            if (safeName.Length > 36) safeName = safeName.Substring(0, 36);
            string backupDir = Path.Combine(
                CleanupEngine.BackupRootDir,
                DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_Startup_" + safeName);

            if (item.RequiresAdmin && !CleanupEngine.IsCurrentProcessAdmin())
            {
                return RunElevatedStartupAction(new StartupActionPlan
                {
                    Action = "Delete",
                    Source = item.Source.ToString(),
                    Name = item.Name,
                    LocationPath = item.LocationPath,
                    UseRecycleBin = useRecycleBin,
                    BackupRegistry = backupRegistry,
                    BackupDir = backupDir
                });
            }

            return ExecuteDeleteDirect(item.Source, item.Name, item.LocationPath, useRecycleBin, backupRegistry, backupDir);
        }

        public static int RunElevatedStartupWorker(string planPath)
        {
            try
            {
                if (!File.Exists(planPath)) return 2;
                StartupActionPlan plan = DeserializeFromFile<StartupActionPlan>(planPath);
                if (plan == null) return 3;

                StartupSource src;
                if (!Enum.TryParse<StartupSource>(plan.Source, out src)) return 4;

                StartupActionResult res;
                if (string.Equals(plan.Action, "Toggle", StringComparison.OrdinalIgnoreCase))
                {
                    res = ExecuteToggleDirect(src, plan.Name, plan.Enable);
                }
                else
                {
                    res = ExecuteDeleteDirect(src, plan.Name, plan.LocationPath, plan.UseRecycleBin, plan.BackupRegistry, plan.BackupDir);
                }

                if (!string.IsNullOrWhiteSpace(plan.ResultPath))
                {
                    SerializeToFile(plan.ResultPath, res);
                }
                return res.Success ? 0 : 1;
            }
            catch
            {
                return 1;
            }
        }

        private static StartupActionResult ExecuteToggleDirect(StartupSource source, string name, bool enable)
        {
            try
            {
                RegistryHive hive;
                string approvedSubPath;
                GetApprovedLocation(source, out hive, out approvedSubPath);

                // Standard Windows 12-byte StartupApproved payload (matches Task Manager)
                byte[] payload = new byte[12];
                payload[0] = enable ? (byte)0x02 : (byte)0x03;
                if (!enable)
                {
                    long ft = DateTime.Now.ToFileTime();
                    byte[] ts = BitConverter.GetBytes(ft);
                    Array.Copy(ts, 0, payload, 4, 8);
                }

                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (RegistryKey key = baseKey.CreateSubKey(approvedSubPath))
                {
                    if (key == null)
                    {
                        return new StartupActionResult { Success = false, Message = "无法写入 StartupApproved 注册表键。" };
                    }
                    key.SetValue(name, payload, RegistryValueKind.Binary);
                }

                bool verified = ReadStartupApprovedEnabled(hive, approvedSubPath, name) == enable;
                return new StartupActionResult
                {
                    Success = verified,
                    Message = verified
                        ? (enable ? "已启用开机自启（与任务管理器同步）" : "已禁用开机自启（与任务管理器同步）")
                        : "状态写入后校验不匹配。"
                };
            }
            catch (Exception ex)
            {
                return new StartupActionResult { Success = false, Message = ex.Message };
            }
        }

        private static StartupActionResult ExecuteDeleteDirect(
            StartupSource source,
            string name,
            string locationPath,
            bool useRecycleBin,
            bool backupRegistry,
            string backupDir)
        {
            try
            {
                if (source == StartupSource.UserStartupFolder || source == StartupSource.CommonStartupFolder)
                {
                    if (File.Exists(locationPath))
                    {
                        if (useRecycleBin)
                        {
                            try
                            {
                                FileSystem.DeleteFile(locationPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                            }
                            catch
                            {
                                File.SetAttributes(locationPath, FileAttributes.Normal);
                                File.Delete(locationPath);
                            }
                        }
                        else
                        {
                            File.SetAttributes(locationPath, FileAttributes.Normal);
                            File.Delete(locationPath);
                        }
                    }

                    // Clean up matching StartupApproved entry if any
                    RegistryHive hive;
                    string approvedPath;
                    GetApprovedLocation(source, out hive, out approvedPath);
                    TryDeleteApprovedValue(hive, approvedPath, name);

                    bool gone = !File.Exists(locationPath);
                    return new StartupActionResult
                    {
                        Success = gone,
                        Message = gone ? (useRecycleBin ? "已将启动项移入回收站并验证删除" : "已永久删除启动文件") : "删除后文件仍存在。"
                    };
                }

                // Registry Run entry
                RegistryHive regHive = source == StartupSource.RegistryCurrentUser
                    ? RegistryHive.CurrentUser
                    : RegistryHive.LocalMachine;
                RegistryView regView = source == StartupSource.RegistryLocalMachine32
                    ? RegistryView.Registry32
                    : (source == StartupSource.RegistryLocalMachine64 ? RegistryView.Registry64 : RegistryView.Default);

                string savedBackupDir = string.Empty;
                if (backupRegistry && !string.IsNullOrWhiteSpace(backupDir))
                {
                    ExportRunKeyBackup(locationPath, backupDir);
                    savedBackupDir = backupDir;
                }

                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(regHive, regView))
                using (RegistryKey runKey = baseKey.OpenSubKey(RunSubPath, true))
                {
                    if (runKey != null)
                    {
                        runKey.DeleteValue(name, false);
                    }
                }

                RegistryHive appHive;
                string appPath;
                GetApprovedLocation(source, out appHive, out appPath);
                TryDeleteApprovedValue(appHive, appPath, name);

                bool stillExists = false;
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(regHive, regView))
                using (RegistryKey runKey = baseKey.OpenSubKey(RunSubPath, false))
                {
                    if (runKey != null && runKey.GetValue(name) != null) stillExists = true;
                }

                return new StartupActionResult
                {
                    Success = !stillExists,
                    BackupDir = savedBackupDir,
                    Message = !stillExists ? "已备份 .reg 并删除该开机自启项" : "删除后注册表值仍存在。"
                };
            }
            catch (Exception ex)
            {
                return new StartupActionResult { Success = false, Message = ex.Message };
            }
        }

        private static StartupActionResult RunElevatedStartupAction(StartupActionPlan plan)
        {
            string tempId = Guid.NewGuid().ToString("N");
            string planPath = Path.Combine(Path.GetTempPath(), "sweeply_startup_plan_" + tempId + ".xml");
            string resultPath = Path.Combine(Path.GetTempPath(), "sweeply_startup_res_" + tempId + ".xml");
            plan.ResultPath = resultPath;

            try
            {
                SerializeToFile(planPath, plan);
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Assembly.GetExecutingAssembly().Location;
                psi.Arguments = string.Format("--elevated-startup \"{0}\"", planPath);
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                using (Process proc = Process.Start(psi))
                {
                    if (proc != null) proc.WaitForExit();
                }

                if (File.Exists(resultPath))
                {
                    StartupActionResult res = DeserializeFromFile<StartupActionResult>(resultPath);
                    if (res != null) return res;
                }
                return new StartupActionResult { Success = false, Message = "提权操作未返回结果。" };
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223)
                {
                    return new StartupActionResult { Success = false, Message = "已取消管理员 UAC 授权。" };
                }
                return new StartupActionResult { Success = false, Message = ex.Message };
            }
            finally
            {
                try { if (File.Exists(planPath)) File.Delete(planPath); } catch { }
                try { if (File.Exists(resultPath)) File.Delete(resultPath); } catch { }
            }
        }

        private static void GetApprovedLocation(StartupSource source, out RegistryHive hive, out string subPath)
        {
            switch (source)
            {
                case StartupSource.RegistryCurrentUser:
                    hive = RegistryHive.CurrentUser;
                    subPath = ApprovedRunSubPath;
                    break;
                case StartupSource.RegistryLocalMachine32:
                    hive = RegistryHive.LocalMachine;
                    subPath = ApprovedRun32SubPath;
                    break;
                case StartupSource.UserStartupFolder:
                    hive = RegistryHive.CurrentUser;
                    subPath = ApprovedFolderSubPath;
                    break;
                case StartupSource.CommonStartupFolder:
                    hive = RegistryHive.LocalMachine;
                    subPath = ApprovedFolderSubPath;
                    break;
                default:
                    hive = RegistryHive.LocalMachine;
                    subPath = ApprovedRunSubPath;
                    break;
            }
        }

        private static void TryDeleteApprovedValue(RegistryHive hive, string subPath, string name)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (RegistryKey key = baseKey.OpenSubKey(subPath, true))
                {
                    if (key != null) key.DeleteValue(name, false);
                }
            }
            catch { }
        }

        private static void ExportRunKeyBackup(string fullKeyDisplay, string backupDir)
        {
            try
            {
                Directory.CreateDirectory(backupDir);
                string outFile = Path.Combine(backupDir, "startup_run_backup.reg");
                string regPath = fullKeyDisplay;
                if (regPath.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase))
                    regPath = @"HKEY_LOCAL_MACHINE\" + regPath.Substring(5);
                else if (regPath.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase))
                    regPath = @"HKEY_CURRENT_USER\" + regPath.Substring(5);

                string viewFlag = regPath.IndexOf(@"\WOW6432Node\", StringComparison.OrdinalIgnoreCase) >= 0 ? "/reg:32" : "/reg:64";
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "reg.exe";
                psi.Arguments = string.Format("export \"{0}\" \"{1}\" /y {2}", regPath, outFile, viewFlag);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(10000);
                }
            }
            catch { }
        }

        private static void ReadFileVersionMeta(string exePath, out string description, out string company)
        {
            description = string.Empty;
            company = string.Empty;
            try
            {
                FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exePath);
                if (fvi != null)
                {
                    if (!string.IsNullOrWhiteSpace(fvi.ProductName)) description = fvi.ProductName.Trim();
                    else if (!string.IsNullOrWhiteSpace(fvi.FileDescription)) description = fvi.FileDescription.Trim();
                    if (!string.IsNullOrWhiteSpace(fvi.CompanyName)) company = fvi.CompanyName.Trim();
                }
            }
            catch { }
        }

        private static string ResolveShortcutTarget(string lnkPath)
        {
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return string.Empty;
                object shell = Activator.CreateInstance(shellType);
                object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                if (shortcut != null)
                {
                    object target = shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null);
                    if (target != null) return target.ToString();
                }
            }
            catch { }
            return string.Empty;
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
