using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Sweeply
{
    public static class RemnantScanner
    {
        private static readonly HashSet<string> StopWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "windows", "microsoft", "system", "common", "shared", "tools", "tool", "helper",
            "update", "updater", "setup", "installer", "uninstall", "uninstaller", "client",
            "server", "desktop", "pro", "plus", "lite", "free", "home", "edition", "app",
            "apps", "application", "soft", "software", "team", "inc", "corp", "corporation",
            "ltd", "llc", "co", "data", "temp", "tmp", "cache", "config", "local", "roaming",
            "program", "programs", "files", "x64", "x86", "64bit", "32bit", "win64", "win32",
            "chinese", "english", "final", "beta", "alpha", "release", "studio", "player",
            "manager", "service", "runtime", "driver", "drivers", "sdk", "framework", "core",
            "user", "users", "public", "default", "intel", "amd", "nvidia", "google", "adobe"
        };

        private static readonly HashSet<string> ProtectedRegKeyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Microsoft", "Windows", "Classes", "Policies", "Clients", "RegisteredApplications",
            "WOW6432Node", "Intel", "AMD", "NVIDIA Corporation", "ODBC", "MozillaPlugins"
        };

        public static List<RemnantItem> ScanRemnants(InstalledApp app)
        {
            List<RemnantItem> items = new List<RemnantItem>();
            if (app == null) return items;

            HashSet<string> seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> tokens = BuildSearchTokens(app);
            string installDir = RegistryScanner.NormalizeDirPath(app.InstallLocation);

            // 1. Appx specific leftover folder (%LOCALAPPDATA%\Packages\<PackageFamilyName>)
            if (app.IsAppx)
            {
                if (!string.IsNullOrWhiteSpace(app.PackageFamilyName))
                {
                    string pkgData = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "Packages",
                        app.PackageFamilyName);
                    if (Directory.Exists(pkgData))
                    {
                        AddDirectoryRemnant(items, seenKeys, pkgData, RemnantKind.UserDataDir, RemnantRisk.UserData, false);
                    }
                }
                return items;
            }

            // 2. App's own Uninstall registry key (if still exists)
            if (!string.IsNullOrWhiteSpace(app.RegistryKeyPath))
            {
                if (RegistryKeyExists(app.RegistryKeyPath))
                {
                    AddItem(items, seenKeys, new RemnantItem
                    {
                        IsSelected = true,
                        Kind = RemnantKind.RegistryKey,
                        Risk = RemnantRisk.Safe,
                        KindLabel = "卸载注册表项",
                        RiskLabel = "安全清理",
                        Path = app.RegistryKeyPath,
                        Detail = app.IsBroken ? "已失效的软件列表登记项（清理后将从系统“安装的应用”中移除）" : "应用卸载注册表登记项",
                        RequiresAdmin = !app.IsCurrentUser,
                        IsWow6432 = app.IsWow6432
                    });
                }
            }

            // 3. Companion Electron-builder / NSIS GUID registry keys (HKLM/HKCU\SOFTWARE\<GUID>)
            if (!string.IsNullOrWhiteSpace(app.RegistrySubKeyName) && RegistryScanner.LooksLikeGuid(app.RegistrySubKeyName))
            {
                string guid = app.RegistrySubKeyName;
                CheckAndAddGuidKey(items, seenKeys, @"HKLM\SOFTWARE\" + guid, false, true);
                CheckAndAddGuidKey(items, seenKeys, @"HKLM\SOFTWARE\WOW6432Node\" + guid, true, true);
                CheckAndAddGuidKey(items, seenKeys, @"HKCU\SOFTWARE\" + guid, false, false);
            }

            // 4. Install Directory (and inferred dir from UninstallString/DisplayIcon if different)
            HashSet<string> installDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(installDir) && IsSafeRemovableAppDir(installDir))
            {
                installDirs.Add(installDir);
            }
            string uninstExe = RegistryScanner.ExtractExecutablePath(app.UninstallString);
            if (!string.IsNullOrWhiteSpace(uninstExe) && Path.IsPathRooted(uninstExe))
            {
                string parent = RegistryScanner.NormalizeDirPath(Path.GetDirectoryName(uninstExe));
                if (IsSafeRemovableAppDir(parent)) installDirs.Add(parent);
            }

            foreach (string dir in installDirs)
            {
                if (Directory.Exists(dir))
                {
                    bool empty = RegistryScanner.IsDirectoryEmpty(dir);
                    AddDirectoryRemnant(
                        items,
                        seenKeys,
                        dir,
                        empty ? RemnantKind.EmptyInstallDir : RemnantKind.InstallDir,
                        empty ? RemnantRisk.Safe : RemnantRisk.Caution,
                        true);
                }
            }

            // 5. User data & config directories (%USERPROFILE%, %APPDATA%, %LOCALAPPDATA%, ProgramData)
            if (tokens.Count > 0)
            {
                string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string localPrograms = Path.Combine(localAppData, "Programs");
                string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
                string common64 = Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles);
                string common32 = Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86);

                ScanMatchingSubDirs(items, seenKeys, userProfile, tokens, installDirs, true);
                ScanMatchingSubDirs(items, seenKeys, appData, tokens, installDirs, false);
                ScanMatchingSubDirs(items, seenKeys, localAppData, tokens, installDirs, false);
                ScanMatchingSubDirs(items, seenKeys, localPrograms, tokens, installDirs, false);
                ScanMatchingSubDirs(items, seenKeys, programData, tokens, installDirs, false);
                ScanMatchingSubDirs(items, seenKeys, common64, tokens, installDirs, false);
                ScanMatchingSubDirs(items, seenKeys, common32, tokens, installDirs, false);

                // 6. Software registry keys matching distinctive app token
                ScanMatchingSoftwareRegKeys(items, seenKeys, RegistryHive.CurrentUser, RegistryView.Default, @"HKCU\SOFTWARE", false, false, tokens);
                ScanMatchingSoftwareRegKeys(items, seenKeys, RegistryHive.LocalMachine, RegistryView.Registry64, @"HKLM\SOFTWARE", false, true, tokens);
                ScanMatchingSoftwareRegKeys(items, seenKeys, RegistryHive.LocalMachine, RegistryView.Registry32, @"HKLM\SOFTWARE\WOW6432Node", true, true, tokens);
            }

            // 7. Shortcuts on Desktop and Start Menu
            ScanShortcuts(items, seenKeys, app, tokens, installDirs);

            // 8. Startup Run registry entries & Scheduled Tasks
            ScanStartupEntries(items, seenKeys, installDirs, uninstExe);
            ScanScheduledTaskRemnants(items, seenKeys, installDirs);

            // 9. Environment PATH entries pointing into install directories
            ScanPathEntries(items, seenKeys, installDirs);

            // Sort: Safe first -> Caution -> UserData
            items.Sort(delegate(RemnantItem a, RemnantItem b)
            {
                int r = a.Risk.CompareTo(b.Risk);
                if (r != 0) return r;
                return string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
            });

            return items;
        }

        private static void CheckAndAddGuidKey(List<RemnantItem> items, HashSet<string> seen, string fullPath, bool isWow, bool requiresAdmin)
        {
            if (RegistryKeyExists(fullPath))
            {
                AddItem(items, seen, new RemnantItem
                {
                    IsSelected = true,
                    Kind = RemnantKind.RegistryKey,
                    Risk = RemnantRisk.Safe,
                    KindLabel = "安装器伴生注册表",
                    RiskLabel = "安全清理",
                    Path = fullPath,
                    Detail = "Electron / NSIS 安装器伴生 GUID 注册表键",
                    RequiresAdmin = requiresAdmin,
                    IsWow6432 = isWow
                });
            }
        }

        private static void AddDirectoryRemnant(
            List<RemnantItem> items,
            HashSet<string> seen,
            string dir,
            RemnantKind kind,
            RemnantRisk risk,
            bool selectByDefault)
        {
            int fileCount;
            long totalBytes;
            DateTime lastMod;
            MeasureDirectory(dir, out fileCount, out totalBytes, out lastMod);

            string kindLabel;
            string riskLabel;
            if (kind == RemnantKind.EmptyInstallDir)
            {
                kindLabel = "空安装目录";
                riskLabel = "安全清理";
            }
            else if (kind == RemnantKind.InstallDir)
            {
                kindLabel = "安装目录残留";
                riskLabel = "确认后清理";
            }
            else
            {
                kindLabel = "用户数据/配置";
                riskLabel = "用户数据";
            }

            string detail = string.Format(
                "{0} 个文件，共 {1}  ·  修改时间 {2}",
                fileCount,
                FormatHelper.FormatBytes(totalBytes),
                lastMod == DateTime.MinValue ? "未知" : lastMod.ToString("yyyy-MM-dd HH:mm"));

            AddItem(items, seen, new RemnantItem
            {
                IsSelected = selectByDefault,
                Kind = kind,
                Risk = risk,
                KindLabel = kindLabel,
                RiskLabel = riskLabel,
                Path = dir,
                Detail = detail,
                RequiresAdmin = PathRequiresAdmin(dir),
                SizeBytes = totalBytes,
                FileCount = fileCount
            });
        }

        private static void ScanMatchingSubDirs(
            List<RemnantItem> items,
            HashSet<string> seen,
            string rootDir,
            HashSet<string> tokens,
            HashSet<string> installDirs,
            bool isUserProfileRoot)
        {
            if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir)) return;

            try
            {
                string[] dirs = Directory.GetDirectories(rootDir);
                for (int i = 0; i < dirs.Length; i++)
                {
                    string d = RegistryScanner.NormalizeDirPath(dirs[i]);
                    if (installDirs.Contains(d)) continue;
                    if (!IsSafeRemovableAppDir(d)) continue;

                    string name = Path.GetFileName(d);
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    // In %USERPROFILE%, skip standard Windows folders
                    if (isUserProfileRoot)
                    {
                        string lower = name.ToLowerInvariant();
                        if (lower == "desktop" || lower == "documents" || lower == "downloads" ||
                            lower == "pictures" || lower == "music" || lower == "videos" ||
                            lower == "appdata" || lower == "contacts" || lower == "favorites" ||
                            lower == "links" || lower == "saved games" || lower == "searches" ||
                            lower == "onedrive" || lower == ".gemini" || lower == ".ssh" || lower == ".git")
                        {
                            continue;
                        }
                    }

                    if (FolderNameMatchesTokens(name, tokens, isUserProfileRoot))
                    {
                        AddDirectoryRemnant(items, seen, d, RemnantKind.UserDataDir, RemnantRisk.UserData, false);
                    }
                }
            }
            catch
            {
            }
        }

        private static void ScanMatchingSoftwareRegKeys(
            List<RemnantItem> items,
            HashSet<string> seen,
            RegistryHive hive,
            RegistryView view,
            string prefix,
            bool isWow,
            bool requiresAdmin,
            HashSet<string> tokens)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey sw = baseKey.OpenSubKey("SOFTWARE", false))
                {
                    if (sw == null) return;
                    string[] names = sw.GetSubKeyNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        string sub = names[i];
                        if (ProtectedRegKeyNames.Contains(sub)) continue;
                        if (ExactOrStrongMatch(sub, tokens))
                        {
                            string full = prefix + "\\" + sub;
                            AddItem(items, seen, new RemnantItem
                            {
                                IsSelected = false,
                                Kind = RemnantKind.RegistryKey,
                                Risk = RemnantRisk.Caution,
                                KindLabel = "软件配置注册表",
                                RiskLabel = "确认后清理",
                                Path = full,
                                Detail = "匹配应用名称的 SOFTWARE 注册表配置键",
                                RequiresAdmin = requiresAdmin,
                                IsWow6432 = isWow
                            });
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static void ScanShortcuts(
            List<RemnantItem> items,
            HashSet<string> seen,
            InstalledApp app,
            HashSet<string> tokens,
            HashSet<string> installDirs)
        {
            string[] roots = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Start Menu\Programs"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\Start Menu\Programs")
            };

            string appNameClean = NormalizeCompact(app.DisplayName);

            Type wshShellType = null;
            object wshShell = null;
            if (installDirs.Count > 0)
            {
                try
                {
                    wshShellType = Type.GetTypeFromProgID("WScript.Shell");
                    if (wshShellType != null) wshShell = Activator.CreateInstance(wshShellType);
                }
                catch
                {
                    wshShellType = null;
                    wshShell = null;
                }
            }

            try
            {
                for (int r = 0; r < roots.Length; r++)
                {
                    string root = roots[r];
                    if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;

                    try
                    {
                        string[] lnks = Directory.GetFiles(root, "*.lnk", SearchOption.AllDirectories);
                        for (int i = 0; i < lnks.Length; i++)
                        {
                            string lnk = lnks[i];
                            string baseName = Path.GetFileNameWithoutExtension(lnk);
                            string compact = NormalizeCompact(baseName);

                            bool matchByName = (!string.IsNullOrEmpty(appNameClean) && appNameClean.Length >= 4 &&
                                                string.Equals(compact, appNameClean, StringComparison.OrdinalIgnoreCase));

                            bool matchByTarget = false;
                            if (!matchByName && installDirs.Count > 0)
                            {
                                matchByTarget = ShortcutReferencesDirs(lnk, installDirs, wshShell, wshShellType);
                            }

                            if (matchByName || matchByTarget)
                            {
                                AddItem(items, seen, new RemnantItem
                                {
                                    IsSelected = true,
                                    Kind = RemnantKind.Shortcut,
                                    Risk = RemnantRisk.Safe,
                                    KindLabel = "快捷方式",
                                    RiskLabel = "安全清理",
                                    Path = lnk,
                                    Detail = matchByTarget ? "指向该应用安装目录的快捷方式" : "匹配应用名称的快捷方式",
                                    RequiresAdmin = PathRequiresAdmin(lnk)
                                });
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }
            finally
            {
                if (wshShell != null)
                {
                    try { Marshal.FinalReleaseComObject(wshShell); } catch { }
                }
            }
        }

        public static bool IsPathInsideDir(string candidatePath, string dir)
        {
            string normCand = RegistryScanner.NormalizeDirPath(candidatePath);
            string normDir = RegistryScanner.NormalizeDirPath(dir);
            if (string.IsNullOrWhiteSpace(normCand) || string.IsNullOrWhiteSpace(normDir) || normDir.Length < 4)
            {
                return false;
            }
            return string.Equals(normCand, normDir, StringComparison.OrdinalIgnoreCase) ||
                   normCand.StartsWith(normDir + "\\", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TextContainsDirWithBoundary(string text, string dir)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrWhiteSpace(dir)) return false;
            string normDir = RegistryScanner.NormalizeDirPath(dir);
            if (string.IsNullOrWhiteSpace(normDir) || normDir.Length < 4) return false;

            string normalizedText = text.Replace('/', '\\');
            int pos = 0;
            while (pos < normalizedText.Length)
            {
                int idx = normalizedText.IndexOf(normDir, pos, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) break;

                bool leftOk = true;
                if (idx > 0)
                {
                    char prev = normalizedText[idx - 1];
                    if (char.IsLetterOrDigit(prev) || prev == '\\' || prev == '/' || prev == '_' || prev == '-' || prev == '.')
                    {
                        leftOk = false;
                    }
                }

                int end = idx + normDir.Length;
                bool rightOk = true;
                if (end < normalizedText.Length)
                {
                    char next = normalizedText[end];
                    rightOk = (next == '\\' || next == '/' || next == '"' || next == '\'' ||
                               next == '\0' || next == ')' || next == ',' || next == ';' ||
                               char.IsWhiteSpace(next));
                }

                if (leftOk && rightOk) return true;
                pos = idx + 1;
            }
            return false;
        }

        public static bool CommandReferencesDir(string commandLine, string dir)
        {
            if (string.IsNullOrWhiteSpace(commandLine) || string.IsNullOrWhiteSpace(dir)) return false;

            string exe = RegistryScanner.ExtractExecutablePath(commandLine);
            if (!string.IsNullOrWhiteSpace(exe) && IsPathInsideDir(exe, dir))
            {
                return true;
            }

            string expanded = Environment.ExpandEnvironmentVariables(commandLine);
            return TextContainsDirWithBoundary(expanded, dir);
        }

        private static bool ShortcutReferencesDirs(string lnkPath, HashSet<string> installDirs, object wshShell, Type wshShellType)
        {
            // 1. Prefer exact COM shortcut metadata (TargetPath / WorkingDirectory / Arguments)
            if (wshShell != null && wshShellType != null)
            {
                object shortcut = null;
                try
                {
                    shortcut = wshShellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, wshShell, new object[] { lnkPath });
                    if (shortcut != null)
                    {
                        Type st = shortcut.GetType();
                        string targetPath = st.InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null) as string ?? string.Empty;
                        string workingDir = st.InvokeMember("WorkingDirectory", BindingFlags.GetProperty, null, shortcut, null) as string ?? string.Empty;
                        string arguments = st.InvokeMember("Arguments", BindingFlags.GetProperty, null, shortcut, null) as string ?? string.Empty;

                        if (!string.IsNullOrWhiteSpace(targetPath) ||
                            !string.IsNullOrWhiteSpace(workingDir) ||
                            !string.IsNullOrWhiteSpace(arguments))
                        {
                            foreach (string dir in installDirs)
                            {
                                if (IsPathInsideDir(targetPath, dir) ||
                                    IsPathInsideDir(workingDir, dir) ||
                                    CommandReferencesDir(arguments, dir))
                                {
                                    return true;
                                }
                            }
                            return false;
                        }
                    }
                }
                catch
                {
                }
                finally
                {
                    if (shortcut != null)
                    {
                        try { Marshal.FinalReleaseComObject(shortcut); } catch { }
                    }
                }
            }

            // 2. Fallback: raw bytes scan with strict path-separator boundaries
            try
            {
                byte[] data = File.ReadAllBytes(lnkPath);
                string ascii = Encoding.ASCII.GetString(data);
                string unicode = Encoding.Unicode.GetString(data);
                foreach (string dir in installDirs)
                {
                    if (dir.Length < 5) continue;
                    if (TextContainsDirWithBoundary(ascii, dir) ||
                        TextContainsDirWithBoundary(unicode, dir))
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static void ScanStartupEntries(
            List<RemnantItem> items,
            HashSet<string> seen,
            HashSet<string> installDirs,
            string uninstExe)
        {
            if (installDirs.Count == 0) return;

            CheckRunKey(items, seen, RegistryHive.CurrentUser, RegistryView.Default, @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run", false, false, installDirs);
            CheckRunKey(items, seen, RegistryHive.LocalMachine, RegistryView.Registry64, @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run", false, true, installDirs);
            CheckRunKey(items, seen, RegistryHive.LocalMachine, RegistryView.Registry32, @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", true, true, installDirs);
        }

        private static void CheckRunKey(
            List<RemnantItem> items,
            HashSet<string> seen,
            RegistryHive hive,
            RegistryView view,
            string displayKeyPath,
            bool isWow,
            bool requiresAdmin,
            HashSet<string> installDirs)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey run = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    if (run == null) return;
                    string[] valueNames = run.GetValueNames();
                    for (int i = 0; i < valueNames.Length; i++)
                    {
                        string valName = valueNames[i];
                        string val = run.GetValue(valName) as string;
                        if (string.IsNullOrWhiteSpace(val)) continue;

                        foreach (string dir in installDirs)
                        {
                            if (CommandReferencesDir(val, dir))
                            {
                                AddItem(items, seen, new RemnantItem
                                {
                                    IsSelected = true,
                                    Kind = RemnantKind.StartupEntry,
                                    Risk = RemnantRisk.Safe,
                                    KindLabel = "开机自启项",
                                    RiskLabel = "安全清理",
                                    Path = displayKeyPath,
                                    ValueName = valName,
                                    Detail = "启动命令: " + val,
                                    RequiresAdmin = requiresAdmin,
                                    IsWow6432 = isWow
                                });
                                break;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static void ScanScheduledTaskRemnants(
            List<RemnantItem> items,
            HashSet<string> seen,
            HashSet<string> installDirs)
        {
            if (installDirs.Count == 0) return;
            try
            {
                List<StartupItem> all = StartupManager.ScanScheduledTasksOnly();
                for (int i = 0; i < all.Count; i++)
                {
                    StartupItem s = all[i];
                    if (s.Source != StartupSource.ScheduledTask) continue;
                    string exe = RegistryScanner.NormalizeDirPath(s.ExecutablePath);
                    if (string.IsNullOrWhiteSpace(exe)) continue;

                    foreach (string dir in installDirs)
                    {
                        if (IsPathInsideDir(exe, dir))
                        {
                            AddItem(items, seen, new RemnantItem
                            {
                                IsSelected = true,
                                Kind = RemnantKind.ScheduledTask,
                                Risk = RemnantRisk.Safe,
                                KindLabel = "计划任务自启",
                                RiskLabel = "安全清理",
                                Path = s.LocationPath,
                                Detail = "触发方式: " + (s.TriggerSummary ?? "计划任务") + "  ·  命令: " + s.Command,
                                RequiresAdmin = true
                            });
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        private static void ScanPathEntries(List<RemnantItem> items, HashSet<string> seen, HashSet<string> installDirs)
        {
            if (installDirs.Count == 0) return;

            CheckEnvPath(items, seen, EnvironmentVariableTarget.User, "用户 PATH", false, installDirs);
            CheckEnvPath(items, seen, EnvironmentVariableTarget.Machine, "系统 PATH", true, installDirs);
        }

        private static void CheckEnvPath(
            List<RemnantItem> items,
            HashSet<string> seen,
            EnvironmentVariableTarget target,
            string scopeLabel,
            bool requiresAdmin,
            HashSet<string> installDirs)
        {
            try
            {
                bool isMachine = (target == EnvironmentVariableTarget.Machine);
                RegistryHive hive = isMachine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
                string subPath = isMachine
                    ? @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment"
                    : @"Environment";

                string raw = null;
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (RegistryKey key = baseKey.OpenSubKey(subPath, false))
                {
                    if (key == null) return;
                    raw = key.GetValue("Path", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                }

                if (string.IsNullOrWhiteSpace(raw)) return;

                string[] parts = raw.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    string rawPart = parts[i].Trim();
                    if (rawPart.Length == 0) continue;

                    string expanded = RegistryScanner.NormalizeDirPath(Environment.ExpandEnvironmentVariables(rawPart));
                    if (string.IsNullOrWhiteSpace(expanded)) continue;

                    foreach (string dir in installDirs)
                    {
                        if (string.Equals(expanded, dir, StringComparison.OrdinalIgnoreCase) ||
                            expanded.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase))
                        {
                            string detail = (rawPart.IndexOf('%') >= 0)
                                ? ("环境变量 PATH 中指向该应用安装目录的条目（展开路径: " + expanded + "）")
                                : "环境变量 PATH 中指向该应用安装目录的条目";

                            AddItem(items, seen, new RemnantItem
                            {
                                IsSelected = true,
                                Kind = RemnantKind.PathEntry,
                                Risk = RemnantRisk.Safe,
                                KindLabel = scopeLabel,
                                RiskLabel = "安全清理",
                                Path = rawPart,
                                ValueName = isMachine ? "Machine" : "User",
                                Detail = detail,
                                RequiresAdmin = requiresAdmin
                            });
                            break;
                        }
                    }
                }
            }
            catch
            {
            }
        }

        public static HashSet<string> BuildSearchTokens(InstalledApp app)
        {
            HashSet<string> tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Clean DisplayName without version numbers
            string nameNoVer = Regex.Replace(app.DisplayName ?? string.Empty, @"\b\d+(\.\d+)+\b", " ");
            string compactFull = NormalizeCompact(nameNoVer);
            if (compactFull.Length >= 4 && !StopWords.Contains(compactFull))
            {
                tokens.Add(compactFull);
            }

            // Individual meaningful words (e.g. "AiPy" from "AiPy Pro")
            MatchCollection words = Regex.Matches(nameNoVer, @"[A-Za-z][A-Za-z0-9]{3,}");
            for (int i = 0; i < words.Count; i++)
            {
                string w = words[i].Value.ToLowerInvariant();
                if (!StopWords.Contains(w) && w.Length >= 4)
                {
                    tokens.Add(w);
                }
            }

            // Folder name of InstallLocation (e.g. "AiPyPro")
            if (!string.IsNullOrWhiteSpace(app.InstallLocation))
            {
                string leaf = Path.GetFileName(app.InstallLocation.TrimEnd('\\'));
                string compactLeaf = NormalizeCompact(leaf);
                if (compactLeaf.Length >= 4 && !StopWords.Contains(compactLeaf))
                {
                    tokens.Add(compactLeaf);
                }
            }

            return tokens;
        }

        private static bool FolderNameMatchesTokens(string folderName, HashSet<string> tokens, bool allowPrefixWithDot)
        {
            string trimmed = folderName.TrimStart('.', '_', '@');
            string compact = NormalizeCompact(trimmed);
            if (compact.Length < 4) return false;
            if (StopWords.Contains(compact)) return false;

            foreach (string t in tokens)
            {
                if (string.Equals(compact, t, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                // Match dot-folders or suffixed folders like ".aipyapp", "aipywork", "aipy-updater"
                if (t.Length >= 4 && compact.StartsWith(t, StringComparison.OrdinalIgnoreCase))
                {
                    string suffix = compact.Substring(t.Length);
                    if (suffix == "app" || suffix == "work" || suffix == "data" || suffix == "config" ||
                        suffix == "pro" || suffix == "updater" || suffix == "desktop" || suffix == "client" ||
                        suffix == "cache" || suffix == "log" || suffix == "logs" ||
                        (allowPrefixWithDot && folderName.StartsWith(".") && suffix.Length <= 6))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool ExactOrStrongMatch(string regKeyName, HashSet<string> tokens)
        {
            string compact = NormalizeCompact(regKeyName);
            if (compact.Length < 4 || StopWords.Contains(compact)) return false;
            foreach (string t in tokens)
            {
                if (string.Equals(compact, t, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static string NormalizeCompact(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return string.Empty;
            return Regex.Replace(s.ToLowerInvariant(), @"[^a-z0-9\u4e00-\u9fff]", string.Empty);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetLongPathName(string lpszShortPath, StringBuilder lpszLongPath, uint cchBuffer);

        private static string ResolveLongPathIfExists(string fullPath)
        {
            if (string.IsNullOrWhiteSpace(fullPath) || fullPath.IndexOf('~') < 0) return fullPath;
            try
            {
                if (!Directory.Exists(fullPath) && !File.Exists(fullPath)) return fullPath;
                StringBuilder sb = new StringBuilder(512);
                uint len = GetLongPathName(fullPath, sb, (uint)sb.Capacity);
                if (len > (uint)sb.Capacity)
                {
                    sb = new StringBuilder((int)len + 1);
                    len = GetLongPathName(fullPath, sb, (uint)sb.Capacity);
                }
                if (len > 0)
                {
                    string resolved = sb.ToString();
                    return resolved.Length > 3 ? resolved.TrimEnd('\\', '/') : resolved;
                }
            }
            catch { }
            return fullPath;
        }

        private static string ReadKnownUserDownloadsDir()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", false))
                {
                    if (k != null)
                    {
                        string val = k.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string;
                        if (!string.IsNullOrWhiteSpace(val))
                        {
                            return Environment.ExpandEnvironmentVariables(val.Trim());
                        }
                    }
                }
            }
            catch { }
            return string.Empty;
        }

        private static void AddForbiddenDir(HashSet<string> set, string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath) || !Path.IsPathRooted(rawPath)) return;
            try
            {
                string canonical = ResolveLongPathIfExists(Path.GetFullPath(rawPath));
                if (canonical.Length > 3) canonical = canonical.TrimEnd('\\', '/');
                set.Add(canonical);
            }
            catch { }
        }

        public static bool IsSafeRemovableAppDir(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return false;
            string raw = Environment.ExpandEnvironmentVariables(dir.Trim().Trim('"'));
            if (string.IsNullOrWhiteSpace(raw)) return false;

            if (raw.IndexOf('"') >= 0 || raw.IndexOf('*') >= 0 || raw.IndexOf('?') >= 0) return false;
            for (int i = 0; i < raw.Length; i++)
            {
                if (char.IsControl(raw[i])) return false;
            }

            // Reject UNC paths and Win32 device prefixes
            if (raw.StartsWith(@"\\", StringComparison.Ordinal) || raw.StartsWith("//", StringComparison.Ordinal)) return false;
            if (!Path.IsPathRooted(raw)) return false;

            string full;
            try
            {
                full = ResolveLongPathIfExists(Path.GetFullPath(raw));
            }
            catch
            {
                return false;
            }

            if (full.Length > 3) full = full.TrimEnd('\\', '/');
            if (full.Length <= 3 || !char.IsLetter(full[0]) || full[1] != ':' || full[2] != '\\') return false;

            // 1. Drive-independent system & shared root protection (covers C:, D:, E:, etc.)
            string rel = full.Substring(3).ToLowerInvariant();
            string[] forbiddenPrefixes = new string[]
            {
                "windows",
                @"program files\windowsapps",
                @"programdata\microsoft",
                "$recycle.bin",
                "system volume information",
                "recovery"
            };
            for (int i = 0; i < forbiddenPrefixes.Length; i++)
            {
                string pref = forbiddenPrefixes[i];
                if (rel == pref || rel.StartsWith(pref + "\\", StringComparison.Ordinal)) return false;
            }

            string[] forbiddenRelExact = new string[]
            {
                "program files",
                "program files (x86)",
                @"program files\common files",
                @"program files (x86)\common files",
                "programdata",
                "users",
                @"users\public",
                @"users\default",
                "perflogs",
                "boot",
                "efi",
                "temp",
                "tmp",
                "software",
                "apps",
                "games",
                "programs",
                "programfiles",
                "tools"
            };
            for (int i = 0; i < forbiddenRelExact.Length; i++)
            {
                if (rel == forbiddenRelExact[i]) return false;
            }

            // 2. Runtime OS SpecialFolder protection (handles Windows on non-C: drives)
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrWhiteSpace(winDir) && Path.IsPathRooted(winDir))
            {
                try
                {
                    string canonWin = ResolveLongPathIfExists(Path.GetFullPath(winDir)).TrimEnd('\\', '/');
                    if (string.Equals(full, canonWin, StringComparison.OrdinalIgnoreCase) ||
                        full.StartsWith(canonWin + "\\", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
                catch { }
            }

            HashSet<string> forbiddenExact = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            Environment.SpecialFolder[] protectedFolders = new Environment.SpecialFolder[]
            {
                Environment.SpecialFolder.System,
                Environment.SpecialFolder.SystemX86,
                Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonProgramFiles,
                Environment.SpecialFolder.CommonProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData,
                Environment.SpecialFolder.UserProfile,
                Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolder.Desktop,
                Environment.SpecialFolder.DesktopDirectory,
                Environment.SpecialFolder.CommonDesktopDirectory,
                Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.CommonDocuments,
                Environment.SpecialFolder.MyPictures,
                Environment.SpecialFolder.CommonPictures,
                Environment.SpecialFolder.MyMusic,
                Environment.SpecialFolder.CommonMusic,
                Environment.SpecialFolder.MyVideos,
                Environment.SpecialFolder.CommonVideos,
                Environment.SpecialFolder.StartMenu,
                Environment.SpecialFolder.CommonStartMenu,
                Environment.SpecialFolder.Programs,
                Environment.SpecialFolder.CommonPrograms,
                Environment.SpecialFolder.Startup,
                Environment.SpecialFolder.CommonStartup,
                Environment.SpecialFolder.Favorites,
                Environment.SpecialFolder.Recent,
                Environment.SpecialFolder.SendTo
            };
            for (int i = 0; i < protectedFolders.Length; i++)
            {
                AddForbiddenDir(forbiddenExact, Environment.GetFolderPath(protectedFolders[i]));
            }

            if (!string.IsNullOrWhiteSpace(localAppData))
            {
                AddForbiddenDir(forbiddenExact, Path.Combine(localAppData, "Programs"));
                AddForbiddenDir(forbiddenExact, Path.Combine(localAppData, "Packages"));
                AddForbiddenDir(forbiddenExact, Path.Combine(localAppData, "Temp"));
                AddForbiddenDir(forbiddenExact, Path.Combine(localAppData, "Microsoft"));
            }
            if (!string.IsNullOrWhiteSpace(appData))
            {
                AddForbiddenDir(forbiddenExact, Path.Combine(appData, "Microsoft"));
            }

            AddForbiddenDir(forbiddenExact, ReadKnownUserDownloadsDir());
            AddForbiddenDir(forbiddenExact, Environment.GetEnvironmentVariable("OneDrive"));
            AddForbiddenDir(forbiddenExact, Environment.GetEnvironmentVariable("OneDriveConsumer"));
            AddForbiddenDir(forbiddenExact, Environment.GetEnvironmentVariable("OneDriveCommercial"));

            // Fallback user library roots (protects even when SpecialFolder returns empty)
            if (!string.IsNullOrWhiteSpace(userProfile))
            {
                string[] userLibs = new string[]
                {
                    "Desktop", "Documents", "Downloads", "Pictures", "Music", "Videos",
                    "OneDrive", "AppData", @"AppData\Local", @"AppData\Roaming", @"AppData\LocalLow",
                    "Contacts", "Favorites", "Links", "Saved Games", "Searches",
                    ".ssh", ".gemini", ".git"
                };
                for (int i = 0; i < userLibs.Length; i++)
                {
                    AddForbiddenDir(forbiddenExact, Path.Combine(userProfile, userLibs[i]));
                }

                // Protect any direct user profile folder (<UsersRoot>\<username>)
                try
                {
                    string usersRoot = Path.GetDirectoryName(Path.GetFullPath(userProfile).TrimEnd('\\', '/'));
                    if (!string.IsNullOrWhiteSpace(usersRoot))
                    {
                        string canonUsersRoot = usersRoot.TrimEnd('\\', '/');
                        string parent = Path.GetDirectoryName(full);
                        if (!string.IsNullOrWhiteSpace(parent) &&
                            string.Equals(parent.TrimEnd('\\', '/'), canonUsersRoot, StringComparison.OrdinalIgnoreCase))
                        {
                            return false;
                        }
                    }
                }
                catch { }
            }

            if (forbiddenExact.Contains(full)) return false;

            // 3. Sweeply self-protection (executable directory & data directory)
            try
            {
                string selfDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                if (!string.IsNullOrWhiteSpace(selfDir))
                {
                    string canonSelf = ResolveLongPathIfExists(Path.GetFullPath(selfDir)).TrimEnd('\\', '/');
                    if (string.Equals(full, canonSelf, StringComparison.OrdinalIgnoreCase) ||
                        canonSelf.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
            }
            catch { }

            if (!string.IsNullOrWhiteSpace(localAppData))
            {
                try
                {
                    string sweeplyData = ResolveLongPathIfExists(Path.GetFullPath(Path.Combine(localAppData, "Sweeply"))).TrimEnd('\\', '/');
                    if (string.Equals(full, sweeplyData, StringComparison.OrdinalIgnoreCase) ||
                        sweeplyData.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase) ||
                        full.StartsWith(sweeplyData + "\\", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
                catch { }
            }

            return true;
        }

        public static bool PathRequiresAdmin(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrWhiteSpace(userProfile) && IsPathInsideDir(path, userProfile))
            {
                return false;
            }
            return true;
        }

        public static bool RegistryKeyExists(string fullPath)
        {
            RegistryHive hive;
            RegistryView view;
            string subPath;
            if (!TryParseRegistryPath(fullPath, out hive, out view, out subPath)) return false;

            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey key = baseKey.OpenSubKey(subPath, false))
                {
                    return key != null;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool TryParseRegistryPath(string fullPath, out RegistryHive hive, out RegistryView view, out string subPath)
        {
            hive = RegistryHive.CurrentUser;
            view = RegistryView.Default;
            subPath = string.Empty;

            if (string.IsNullOrWhiteSpace(fullPath)) return false;
            string p = fullPath.Trim();

            if (p.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase))
            {
                hive = RegistryHive.LocalMachine;
                subPath = p.Substring(5);
            }
            else if (p.StartsWith(@"HKEY_LOCAL_MACHINE\", StringComparison.OrdinalIgnoreCase))
            {
                hive = RegistryHive.LocalMachine;
                subPath = p.Substring(19);
            }
            else if (p.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase))
            {
                hive = RegistryHive.CurrentUser;
                subPath = p.Substring(5);
            }
            else if (p.StartsWith(@"HKEY_CURRENT_USER\", StringComparison.OrdinalIgnoreCase))
            {
                hive = RegistryHive.CurrentUser;
                subPath = p.Substring(18);
            }
            else
            {
                return false;
            }

            if (hive == RegistryHive.LocalMachine)
            {
                if (subPath.StartsWith(@"SOFTWARE\WOW6432Node\", StringComparison.OrdinalIgnoreCase))
                {
                    view = RegistryView.Registry32;
                    subPath = @"SOFTWARE\" + subPath.Substring(21);
                }
                else
                {
                    view = RegistryView.Registry64;
                }
            }
            return !string.IsNullOrWhiteSpace(subPath);
        }

        public static long MeasureDirectoryBytesFast(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return 0;
            int count;
            long bytes;
            DateTime lastMod;
            MeasureDirectory(dir, out count, out bytes, out lastMod);
            return bytes;
        }

        private static void MeasureDirectory(string dir, out int fileCount, out long totalBytes, out DateTime lastMod)
        {
            fileCount = 0;
            totalBytes = 0;
            lastMod = DateTime.MinValue;

            try
            {
                DirectoryInfo di = new DirectoryInfo(dir);
                lastMod = di.LastWriteTime;

                Stack<string> stack = new Stack<string>();
                stack.Push(dir);

                int scannedFiles = 0;
                while (stack.Count > 0 && scannedFiles < 20000)
                {
                    string current = stack.Pop();
                    try
                    {
                        string[] files = Directory.GetFiles(current);
                        for (int i = 0; i < files.Length; i++)
                        {
                            try
                            {
                                FileInfo fi = new FileInfo(files[i]);
                                fileCount++;
                                scannedFiles++;
                                totalBytes += fi.Length;
                                if (fi.LastWriteTime > lastMod) lastMod = fi.LastWriteTime;
                            }
                            catch { }
                        }

                        string[] subDirs = Directory.GetDirectories(current);
                        for (int i = 0; i < subDirs.Length; i++)
                        {
                            try
                            {
                                FileAttributes attr = File.GetAttributes(subDirs[i]);
                                // Never traverse symlinks / junctions!
                                if ((attr & FileAttributes.ReparsePoint) != 0) continue;
                                stack.Push(subDirs[i]);
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
            }
            catch
            {
            }
        }

        private static void AddItem(List<RemnantItem> items, HashSet<string> seen, RemnantItem item)
        {
            string dedup = item.Kind.ToString() + "|" + (item.Path ?? string.Empty) + "|" + (item.ValueName ?? string.Empty);
            if (seen.Contains(dedup)) return;
            seen.Add(dedup);
            items.Add(item);
        }
    }
}
