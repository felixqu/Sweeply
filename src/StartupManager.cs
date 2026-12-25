using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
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

            ScanScheduledTasks(items);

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

        public static List<StartupItem> ScanScheduledTasksOnly()
        {
            List<StartupItem> items = new List<StartupItem>();
            ScanScheduledTasks(items);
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

            // 2. Detect TRUE duplicate startup entries with high precision:
            //    - Same normalized target command across DIFFERENT sources (e.g. HKLM64 + HKLM32, or Registry Run + Scheduled Task)
            //    - OR two Scheduled Tasks with the EXACT SAME command AND same trigger type (avoids false positives on Daily vs OnUnlock tasks!)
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
                if (kv.Value.Count <= 1) continue;

                // Determine if this bucket represents genuine duplication
                bool hasDifferentSources = false;
                bool hasDuplicateScheduledTrigger = false;
                HashSet<string> schedTriggers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                StartupSource firstSource = kv.Value[0].Source;

                for (int i = 0; i < kv.Value.Count; i++)
                {
                    if (kv.Value[i].Source != firstSource) hasDifferentSources = true;
                    if (kv.Value[i].Source == StartupSource.ScheduledTask)
                    {
                        string trig = kv.Value[i].TriggerSummary ?? string.Empty;
                        if (!schedTriggers.Add(trig)) hasDuplicateScheduledTrigger = true;
                    }
                }

                if (!hasDifferentSources && !hasDuplicateScheduledTrigger && firstSource == StartupSource.ScheduledTask)
                {
                    continue;
                }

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
                        "检测到重复自启项（共 {0} 份相同启动命令）：另一处位于 {1}。通常只需保留 1 份，多余条目可直接禁用或删除。",
                        kv.Value.Count,
                        string.Join("、", others.ToArray()));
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

        private static void ReleaseCom(object comObj)
        {
            if (comObj != null)
            {
                try
                {
                    if (Marshal.IsComObject(comObj))
                    {
                        Marshal.FinalReleaseComObject(comObj);
                    }
                }
                catch { }
            }
        }

        private static void ScanScheduledTasks(List<StartupItem> results)
        {
            object comService = null;
            object rootFolderObj = null;
            try
            {
                Type tsType = Type.GetTypeFromProgID("Schedule.Service");
                if (tsType == null) return;

                comService = Activator.CreateInstance(tsType);
                dynamic service = comService;
                service.Connect();
                rootFolderObj = service.GetFolder("\\");
                WalkTaskFolder(rootFolderObj, results);
            }
            catch
            {
            }
            finally
            {
                ReleaseCom(rootFolderObj);
                ReleaseCom(comService);
            }
        }

        private static void WalkTaskFolder(dynamic folder, List<StartupItem> results)
        {
            if (folder == null) return;
            string folderPath = string.Empty;
            try { folderPath = (string)folder.Path; } catch { return; }

            // Skip Windows core OS task folders so users don't accidentally break OS internals
            if (folderPath.StartsWith(@"\Microsoft\Windows", StringComparison.OrdinalIgnoreCase) ||
                folderPath.StartsWith(@"\Microsoft\XblGameSave", StringComparison.OrdinalIgnoreCase) ||
                folderPath.StartsWith(@"\SoftLanding", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            object tasksObj = null;
            try
            {
                tasksObj = folder.GetTasks(1); // TASK_ENUM_HIDDEN = 1
                dynamic tasks = tasksObj;
                int count = (int)tasks.Count;
                for (int i = 1; i <= count; i++)
                {
                    object taskObj = null;
                    object defObj = null;
                    try
                    {
                        taskObj = tasks[i];
                        dynamic task = taskObj;
                        string taskName = (string)task.Name;
                        string taskPath = (string)task.Path;
                        bool enabled = (bool)task.Enabled;

                        defObj = task.Definition;
                        if (defObj == null) continue;
                        dynamic def = defObj;

                        string execPath = string.Empty;
                        string execArgs = string.Empty;
                        object actionsObj = null;
                        try
                        {
                            actionsObj = def.Actions;
                            dynamic actions = actionsObj;
                            int actCount = (int)actions.Count;
                            for (int a = 1; a <= actCount; a++)
                            {
                                object actObj = null;
                                try
                                {
                                    actObj = actions[a];
                                    dynamic act = actObj;
                                    int actType = (int)act.Type;
                                    if (actType == 0) // TASK_ACTION_EXEC
                                    {
                                        execPath = (string)(act.Path ?? string.Empty);
                                        execArgs = (string)(act.Arguments ?? string.Empty);
                                        break;
                                    }
                                }
                                finally
                                {
                                    ReleaseCom(actObj);
                                }
                            }
                        }
                        catch { }
                        finally
                        {
                            ReleaseCom(actionsObj);
                        }

                        if (string.IsNullOrWhiteSpace(execPath)) continue;

                        string cleanExe = CleanTaskExePath(execPath);
                        if (string.IsNullOrWhiteSpace(cleanExe)) continue;

                        string lowerExe = cleanExe.ToLowerInvariant();
                        if (lowerExe.StartsWith(@"c:\windows\system32\msfeedssync.exe")) continue;

                        string triggerSummary = DescribeTaskTriggers(def);
                        string author = string.Empty;
                        object regInfoObj = null;
                        try
                        {
                            regInfoObj = def.RegistrationInfo;
                            if (regInfoObj != null)
                            {
                                dynamic regInfo = regInfoObj;
                                if (regInfo.Author != null)
                                {
                                    author = ((string)regInfo.Author).Trim();
                                    if (author.Contains("\\") || author.StartsWith("S-1-5-")) author = string.Empty;
                                }
                            }
                        }
                        catch { }
                        finally
                        {
                            ReleaseCom(regInfoObj);
                        }

                        bool missing = false;
                        if (Path.IsPathRooted(cleanExe) && cleanExe.Length >= 3 && cleanExe[1] == ':')
                        {
                            missing = !File.Exists(cleanExe);
                        }

                        string fileDesc = string.Empty;
                        string company = string.Empty;
                        if (!missing && File.Exists(cleanExe))
                        {
                            ReadFileVersionMeta(cleanExe, out fileDesc, out company);
                        }

                        string fullCmd = string.IsNullOrWhiteSpace(execArgs)
                            ? ("\"" + cleanExe + "\"")
                            : ("\"" + cleanExe + "\" " + execArgs.Trim());

                        StartupItem item = new StartupItem();
                        item.Id = "TASK|" + taskPath;
                        item.Name = taskName;
                        item.TaskPath = taskPath;
                        item.DisplayName = CleanTaskDisplayName(taskName, fileDesc);
                        item.Publisher = !string.IsNullOrWhiteSpace(company) ? company : author;
                        item.Command = fullCmd;
                        item.ExecutablePath = cleanExe;
                        item.LocationPath = taskPath;
                        item.Source = StartupSource.ScheduledTask;
                        item.SourceLabel = "计划任务";
                        item.TriggerSummary = triggerSummary;
                        item.RequiresAdmin = true;
                        item.IsTargetMissing = missing;
                        item.IsEnabled = enabled;

                        results.Add(item);
                    }
                    catch { }
                    finally
                    {
                        ReleaseCom(defObj);
                        ReleaseCom(taskObj);
                    }
                }
            }
            catch { }
            finally
            {
                ReleaseCom(tasksObj);
            }

            object subFoldersObj = null;
            try
            {
                subFoldersObj = folder.GetFolders(0);
                dynamic subFolders = subFoldersObj;
                int subCount = (int)subFolders.Count;
                for (int i = 1; i <= subCount; i++)
                {
                    object subFolderObj = null;
                    try
                    {
                        subFolderObj = subFolders[i];
                        WalkTaskFolder(subFolderObj, results);
                    }
                    catch { }
                    finally
                    {
                        ReleaseCom(subFolderObj);
                    }
                }
            }
            catch { }
            finally
            {
                ReleaseCom(subFoldersObj);
            }
        }

        private static string CleanTaskExePath(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string s = Environment.ExpandEnvironmentVariables(raw.Trim());
            while (s.Length >= 2 && s.StartsWith("\"") && s.EndsWith("\""))
            {
                s = s.Substring(1, s.Length - 2).Trim();
            }
            if (s.StartsWith("\""))
            {
                s = RegistryScanner.ExtractExecutablePath(s);
            }
            return s.Trim('"').Trim();
        }

        private static string CleanTaskDisplayName(string taskName, string fileDesc)
        {
            string cleanTask = Regex.Replace(taskName ?? string.Empty, @"[-_\s]*S-1-5-[0-9-]+$", string.Empty).Trim();
            cleanTask = Regex.Replace(cleanTask, @"_\{[0-9A-Fa-f-]+\}$", string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(cleanTask)) cleanTask = taskName ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(fileDesc) &&
                !fileDesc.Equals("Application", StringComparison.OrdinalIgnoreCase) &&
                cleanTask.Length > 26 &&
                Regex.IsMatch(cleanTask, @"[0-9A-Fa-f]{8,}"))
            {
                return fileDesc;
            }
            return cleanTask;
        }

        private static string DescribeTaskTriggers(dynamic def)
        {
            bool hasBoot = false;
            bool hasLogon = false;
            bool hasSchedule = false;
            bool hasEvent = false;
            object triggersObj = null;
            try
            {
                triggersObj = def.Triggers;
                dynamic triggers = triggersObj;
                int count = (int)triggers.Count;
                for (int i = 1; i <= count; i++)
                {
                    object trigObj = null;
                    try
                    {
                        trigObj = triggers[i];
                        int t = (int)((dynamic)trigObj).Type;
                        if (t == 8) hasBoot = true;
                        else if (t == 9) hasLogon = true;
                        else if (t == 1 || t == 2 || t == 3 || t == 4 || t == 5) hasSchedule = true;
                        else if (t == 0 || t == 6 || t == 7 || t == 11) hasEvent = true;
                    }
                    finally
                    {
                        ReleaseCom(trigObj);
                    }
                }
            }
            catch { }
            finally
            {
                ReleaseCom(triggersObj);
            }

            if (hasBoot && hasLogon) return "开机 / 登录启动";
            if (hasBoot) return "开机启动";
            if (hasLogon && hasSchedule) return "登录 + 定时运行";
            if (hasLogon) return "登录时启动";
            if (hasSchedule) return "定时 / 周期运行";
            if (hasEvent) return "事件 / 解锁触发";
            return "按需触发";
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

            if (item.Source == StartupSource.ScheduledTask)
            {
                StartupActionResult direct = ExecuteTaskToggleDirect(item.LocationPath, enable);
                if (direct.Success || CleanupEngine.IsCurrentProcessAdmin())
                {
                    return direct;
                }
                return RunElevatedStartupAction(new StartupActionPlan
                {
                    Action = "Toggle",
                    Source = item.Source.ToString(),
                    Name = item.Name,
                    LocationPath = item.LocationPath,
                    Enable = enable
                });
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

        public static CleanupSummary DeleteStartupItemsBatch(List<StartupItem> items, bool useRecycleBin, bool backup)
        {
            List<RemnantItem> mapped = new List<RemnantItem>();
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    StartupItem s = items[i];
                    if (s == null) continue;

                    RemnantKind kind = RemnantKind.StartupEntry;
                    if (s.Source == StartupSource.ScheduledTask) kind = RemnantKind.ScheduledTask;
                    else if (s.Source == StartupSource.UserStartupFolder || s.Source == StartupSource.CommonStartupFolder) kind = RemnantKind.Shortcut;

                    mapped.Add(new RemnantItem
                    {
                        IsSelected = true,
                        Kind = kind,
                        Path = s.LocationPath,
                        ValueName = s.Name,
                        RequiresAdmin = s.RequiresAdmin,
                        IsWow6432 = (s.Source == StartupSource.RegistryLocalMachine32)
                    });
                }
            }

            return CleanupEngine.ExecuteCleanup("BatchStartupCleanup", mapped, useRecycleBin, backup);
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

            if (item.Source == StartupSource.ScheduledTask)
            {
                StartupActionResult direct = ExecuteTaskDeleteDirect(item.LocationPath, backupRegistry, backupDir);
                if (direct.Success || CleanupEngine.IsCurrentProcessAdmin())
                {
                    return direct;
                }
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

        public static bool IsSafeScheduledTaskPath(string taskPath)
        {
            if (string.IsNullOrWhiteSpace(taskPath) ||
                taskPath.IndexOf('"') >= 0 ||
                taskPath.IndexOf('\r') >= 0 ||
                taskPath.IndexOf('\n') >= 0 ||
                taskPath.IndexOf("..", StringComparison.Ordinal) >= 0)
            {
                return false;
            }

            string p = taskPath.Trim();
            if (!p.StartsWith("\\")) p = "\\" + p;
            if (p == "\\" || p.EndsWith("\\") || p.IndexOf("\\\\", StringComparison.Ordinal) >= 0)
            {
                return false;
            }

            if (p.Equals(@"\Microsoft\Windows", StringComparison.OrdinalIgnoreCase) ||
                p.StartsWith(@"\Microsoft\Windows\", StringComparison.OrdinalIgnoreCase) ||
                p.Equals(@"\Microsoft\XblGameSave", StringComparison.OrdinalIgnoreCase) ||
                p.StartsWith(@"\Microsoft\XblGameSave\", StringComparison.OrdinalIgnoreCase) ||
                p.Equals(@"\SoftLanding", StringComparison.OrdinalIgnoreCase) ||
                p.StartsWith(@"\SoftLanding\", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return true;
        }

        public static int RunElevatedStartupWorker(string planPath)
        {
            try
            {
                string canonicalPlanPath, dummyResult, dummyBackup;
                if (!CleanupEngine.ValidateElevatedIpcPaths(
                    planPath,
                    "sweeply_startup_plan_",
                    "sweeply_startup_res_",
                    null,
                    null,
                    true,
                    out canonicalPlanPath,
                    out dummyResult,
                    out dummyBackup))
                {
                    return 5;
                }

                StartupActionPlan plan = DeserializeFromFile<StartupActionPlan>(canonicalPlanPath);
                if (plan == null) return 3;

                string validatedResultPath, validatedBackupDir;
                if (!CleanupEngine.ValidateElevatedIpcPaths(
                    canonicalPlanPath,
                    "sweeply_startup_plan_",
                    "sweeply_startup_res_",
                    plan.ResultPath,
                    plan.BackupDir,
                    true,
                    out canonicalPlanPath,
                    out validatedResultPath,
                    out validatedBackupDir))
                {
                    return 6;
                }

                StartupSource src;
                if (!Enum.TryParse<StartupSource>(plan.Source, out src)) return 4;

                StartupActionResult res;
                if (string.Equals(plan.Action, "Toggle", StringComparison.OrdinalIgnoreCase))
                {
                    res = (src == StartupSource.ScheduledTask)
                        ? ExecuteTaskToggleDirect(plan.LocationPath, plan.Enable)
                        : ExecuteToggleDirect(src, plan.Name, plan.Enable);
                }
                else if (string.Equals(plan.Action, "Delete", StringComparison.OrdinalIgnoreCase))
                {
                    res = (src == StartupSource.ScheduledTask)
                        ? ExecuteTaskDeleteDirect(plan.LocationPath, plan.BackupRegistry, validatedBackupDir)
                        : ExecuteDeleteDirect(src, plan.Name, plan.LocationPath, plan.UseRecycleBin, plan.BackupRegistry, validatedBackupDir);
                }
                else
                {
                    return 7;
                }

                if (!string.IsNullOrWhiteSpace(validatedResultPath))
                {
                    SerializeToFile(validatedResultPath, res);
                }
                return res.Success ? 0 : 1;
            }
            catch
            {
                return 1;
            }
        }

        public static StartupActionResult ExecuteTaskToggleDirect(string taskPath, bool enable)
        {
            if (!IsSafeScheduledTaskPath(taskPath))
            {
                return new StartupActionResult { Success = false, Message = "安全拦截：禁止修改或删除 Windows 核心计划任务。" };
            }

            object serviceObj = null;
            object folderObj = null;
            object taskObj = null;
            try
            {
                Type tsType = Type.GetTypeFromProgID("Schedule.Service");
                if (tsType == null) return new StartupActionResult { Success = false, Message = "无法初始化计划任务服务。" };

                serviceObj = Activator.CreateInstance(tsType);
                dynamic service = serviceObj;
                service.Connect();

                string folderPath, taskName;
                SplitTaskPath(taskPath, out folderPath, out taskName);
                folderObj = service.GetFolder(folderPath);
                dynamic folder = folderObj;
                taskObj = folder.GetTask(taskName);
                dynamic task = taskObj;
                task.Enabled = enable;

                bool verified = ((bool)task.Enabled) == enable;
                return new StartupActionResult
                {
                    Success = verified,
                    Message = verified
                        ? (enable ? "已启用计划任务（与任务计划程序同步）" : "已禁用计划任务（与任务计划程序同步）")
                        : "计划任务状态写入后校验失败。"
                };
            }
            catch (Exception ex)
            {
                return new StartupActionResult { Success = false, Message = ex.Message };
            }
            finally
            {
                ReleaseCom(taskObj);
                ReleaseCom(folderObj);
                ReleaseCom(serviceObj);
            }
        }

        public static StartupActionResult ExecuteTaskDeleteDirect(string taskPath, bool backupXml, string backupDir)
        {
            if (!IsSafeScheduledTaskPath(taskPath))
            {
                return new StartupActionResult { Success = false, Message = "安全拦截：禁止修改或删除 Windows 核心计划任务。" };
            }

            object serviceObj = null;
            object folderObj = null;
            try
            {
                Type tsType = Type.GetTypeFromProgID("Schedule.Service");
                if (tsType == null) return new StartupActionResult { Success = false, Message = "无法初始化计划任务服务。" };

                serviceObj = Activator.CreateInstance(tsType);
                dynamic service = serviceObj;
                service.Connect();

                string folderPath, taskName;
                SplitTaskPath(taskPath, out folderPath, out taskName);
                folderObj = service.GetFolder(folderPath);
                dynamic folder = folderObj;

                string savedBackupDir = string.Empty;
                if (backupXml && !string.IsNullOrWhiteSpace(backupDir))
                {
                    object taskObj = null;
                    try
                    {
                        taskObj = folder.GetTask(taskName);
                        string xml = (string)((dynamic)taskObj).Xml;
                        if (!string.IsNullOrWhiteSpace(xml))
                        {
                            Directory.CreateDirectory(backupDir);
                            string xmlFileName = BuildUniqueBackupFileName("task", taskName, ".xml", backupDir);
                            File.WriteAllText(Path.Combine(backupDir, xmlFileName), xml, Encoding.Unicode);
                            savedBackupDir = backupDir;
                        }
                    }
                    catch { }
                    finally
                    {
                        ReleaseCom(taskObj);
                    }
                }

                folder.DeleteTask(taskName, 0);

                bool stillExists = false;
                object checkObj = null;
                try
                {
                    checkObj = folder.GetTask(taskName);
                    if (checkObj != null) stillExists = true;
                }
                catch { stillExists = false; }
                finally
                {
                    ReleaseCom(checkObj);
                }

                return new StartupActionResult
                {
                    Success = !stillExists,
                    BackupDir = savedBackupDir,
                    Message = !stillExists
                        ? (string.IsNullOrEmpty(savedBackupDir) ? "已删除计划任务并验证" : "已备份 .xml 并删除计划任务")
                        : "删除后计划任务仍存在。"
                };
            }
            catch (Exception ex)
            {
                return new StartupActionResult { Success = false, Message = ex.Message };
            }
            finally
            {
                ReleaseCom(folderObj);
                ReleaseCom(serviceObj);
            }
        }

        private static void SplitTaskPath(string fullTaskPath, out string folderPath, out string taskName)
        {
            string p = (fullTaskPath ?? string.Empty).Trim();
            if (!p.StartsWith("\\")) p = "\\" + p;
            int idx = p.LastIndexOf('\\');
            if (idx <= 0)
            {
                folderPath = "\\";
                taskName = p.TrimStart('\\');
            }
            else
            {
                folderPath = p.Substring(0, idx);
                taskName = p.Substring(idx + 1);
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
                    if (!CleanupEngine.IsSafeRemovableShortcutFile(locationPath))
                    {
                        return new StartupActionResult
                        {
                            Success = false,
                            Message = "安全拦截：仅允许删除启动文件夹内的启动项文件。"
                        };
                    }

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

                string canonicalKeyDisplay = source == StartupSource.RegistryCurrentUser
                    ? @"HKCU\" + RunSubPath
                    : (source == StartupSource.RegistryLocalMachine32
                        ? @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"
                        : @"HKLM\" + RunSubPath);

                string savedBackupDir = string.Empty;
                if (backupRegistry && !string.IsNullOrWhiteSpace(backupDir))
                {
                    ExportRunKeyBackup(canonicalKeyDisplay, backupDir);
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
            Directory.CreateDirectory(CleanupEngine.IpcDir);
            string planPath = Path.Combine(CleanupEngine.IpcDir, "sweeply_startup_plan_" + tempId + ".xml");
            string resultPath = Path.Combine(CleanupEngine.IpcDir, "sweeply_startup_res_" + tempId + ".xml");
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

        public static void TryDeleteApprovedEntry(StartupSource source, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            RegistryHive hive;
            string subPath;
            GetApprovedLocation(source, out hive, out subPath);
            TryDeleteApprovedValue(hive, subPath, name);
        }

        public static string BuildUniqueBackupFileName(string prefix, string itemLabel, string extension, string backupDir)
        {
            string safeLabel = Regex.Replace(itemLabel ?? string.Empty, @"[^A-Za-z0-9\u4e00-\u9fff_-]", "_");
            safeLabel = Regex.Replace(safeLabel, @"_+", "_").Trim('_');
            if (string.IsNullOrEmpty(safeLabel)) safeLabel = "item";
            if (safeLabel.Length > 40) safeLabel = safeLabel.Substring(0, 40).TrimEnd('_');
            if (string.IsNullOrEmpty(safeLabel)) safeLabel = "item";

            string baseName = prefix + "_" + safeLabel;
            string candidate = baseName + extension;
            if (!string.IsNullOrWhiteSpace(backupDir))
            {
                int suffix = 2;
                while (File.Exists(Path.Combine(backupDir, candidate)) && suffix < 1000)
                {
                    candidate = baseName + "_" + suffix + extension;
                    suffix++;
                }
                if (File.Exists(Path.Combine(backupDir, candidate)))
                {
                    candidate = baseName + "_" + Guid.NewGuid().ToString("N").Substring(0, 6) + extension;
                }
            }
            return candidate;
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
                string regPath = fullKeyDisplay;
                if (regPath.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase))
                    regPath = @"HKEY_LOCAL_MACHINE\" + regPath.Substring(5);
                else if (regPath.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase))
                    regPath = @"HKEY_CURRENT_USER\" + regPath.Substring(5);

                string viewFlag = regPath.IndexOf(@"\WOW6432Node\", StringComparison.OrdinalIgnoreCase) >= 0 ? "/reg:32" : "/reg:64";
                string label = regPath.StartsWith(@"HKEY_CURRENT_USER\", StringComparison.OrdinalIgnoreCase)
                    ? "hkcu"
                    : (viewFlag == "/reg:32" ? "hklm32" : "hklm64");
                string outFile = Path.Combine(backupDir, BuildUniqueBackupFileName("startup_run", label, ".reg", backupDir));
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
            object shell = null;
            object shortcut = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return string.Empty;
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                if (shortcut != null)
                {
                    object target = shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null);
                    if (target != null) return target.ToString();
                }
            }
            catch { }
            finally
            {
                if (shortcut != null) { try { Marshal.FinalReleaseComObject(shortcut); } catch { } }
                if (shell != null) { try { Marshal.FinalReleaseComObject(shell); } catch { } }
            }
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
