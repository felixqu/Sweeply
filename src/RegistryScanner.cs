using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Sweeply
{
    public static class RegistryScanner
    {
        private const string UninstallSubPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

        private static readonly HashSet<string> RunnerExecutables = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "msiexec.exe", "msiexec", "rundll32.exe", "rundll32", "cmd.exe", "cmd",
            "powershell.exe", "powershell", "wscript.exe", "cscript.exe", "control.exe"
        };

        public static List<InstalledApp> ScanDesktopApps()
        {
            List<InstalledApp> apps = new List<InstalledApp>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            ScanHive(RegistryHive.LocalMachine, RegistryView.Registry64, "HKLM64", false, false, apps, seen);
            ScanHive(RegistryHive.LocalMachine, RegistryView.Registry32, "HKLM32", true, false, apps, seen);
            ScanHive(RegistryHive.CurrentUser, RegistryView.Default, "HKCU", false, true, apps, seen);

            apps.Sort(delegate(InstalledApp a, InstalledApp b)
            {
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase);
            });

            return apps;
        }

        private static void ScanHive(
            RegistryHive hive,
            RegistryView view,
            string hiveLabel,
            bool isWow6432,
            bool isCurrentUser,
            List<InstalledApp> results,
            HashSet<string> seen)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey uninstallRoot = baseKey.OpenSubKey(UninstallSubPath, false))
                {
                    if (uninstallRoot == null) return;

                    string[] subNames = uninstallRoot.GetSubKeyNames();
                    for (int i = 0; i < subNames.Length; i++)
                    {
                        string subName = subNames[i];
                        try
                        {
                            using (RegistryKey sub = uninstallRoot.OpenSubKey(subName, false))
                            {
                                if (sub == null) continue;

                                string displayName = GetString(sub, "DisplayName");
                                string uninstallStr = GetString(sub, "UninstallString");
                                string quietUninstallStr = GetString(sub, "QuietUninstallString");
                                string installLoc = NormalizeDirPath(GetString(sub, "InstallLocation"));
                                string displayIcon = GetString(sub, "DisplayIcon");
                                string publisher = GetString(sub, "Publisher");
                                string version = GetString(sub, "DisplayVersion");
                                string installDateRaw = GetString(sub, "InstallDate");
                                long sizeKb = GetLong(sub, "EstimatedSize");

                                // Skip hidden system components and Windows updates
                                int sysComp = GetInt(sub, "SystemComponent");
                                if (sysComp == 1) continue;

                                string parentKey = GetString(sub, "ParentKeyName");
                                if (!string.IsNullOrWhiteSpace(parentKey)) continue;

                                string releaseType = GetString(sub, "ReleaseType");
                                if (!string.IsNullOrWhiteSpace(releaseType))
                                {
                                    string rt = releaseType.ToLowerInvariant();
                                    if (rt == "update" || rt == "hotfix" || rt == "security update") continue;
                                }

                                // Skip entries with no uninstall string AND no install location AND no icon
                                if (string.IsNullOrWhiteSpace(uninstallStr) && string.IsNullOrWhiteSpace(quietUninstallStr) && string.IsNullOrWhiteSpace(installLoc))
                                {
                                    continue;
                                }

                                // Detect hidden companion components (e.g. Adobe CCX Process / CoreSync / CC Library
                                // that intentionally leave DisplayName blank so Windows Settings hides them)
                                bool isHiddenComponent = false;
                                if (string.IsNullOrWhiteSpace(displayName))
                                {
                                    string inferredName;
                                    string inferredPub;
                                    string inferredVer;
                                    if (!TryInferHiddenComponent(subName, uninstallStr, quietUninstallStr, publisher, version, out inferredName, out inferredPub, out inferredVer))
                                    {
                                        continue;
                                    }
                                    displayName = inferredName;
                                    if (string.IsNullOrWhiteSpace(publisher)) publisher = inferredPub;
                                    if (string.IsNullOrWhiteSpace(version)) version = inferredVer;
                                    isHiddenComponent = true;
                                }

                                string fullRegPath = BuildFullRegistryPath(isCurrentUser, isWow6432, subName);
                                if (seen.Contains(fullRegPath)) continue;
                                seen.Add(fullRegPath);

                                // If InstallLocation is blank, check companion Electron/NSIS GUID key or infer from UninstallString / DisplayIcon
                                if (string.IsNullOrWhiteSpace(installLoc))
                                {
                                    installLoc = TryReadCompanionInstallLocation(hive, view, subName);
                                }
                                if (string.IsNullOrWhiteSpace(installLoc))
                                {
                                    installLoc = InferSafeInstallDir(uninstallStr, displayIcon);
                                }

                                string brokenReason;
                                bool isBroken = DetectBrokenEntry(uninstallStr, quietUninstallStr, installLoc, displayIcon, out brokenReason);

                                InstalledApp app = new InstalledApp();
                                app.Id = "REG:" + fullRegPath;
                                app.DisplayName = displayName.Trim();
                                app.Version = string.IsNullOrWhiteSpace(version) ? "—" : version.Trim();
                                app.Publisher = string.IsNullOrWhiteSpace(publisher) ? "未知发布者" : publisher.Trim();
                                app.InstallDateRaw = installDateRaw ?? string.Empty;
                                app.InstallDateText = FormatHelper.FormatInstallDate(installDateRaw);
                                app.SizeKb = sizeKb;
                                app.SizeText = FormatHelper.FormatKb(sizeKb);
                                app.RegistryHiveLabel = hiveLabel;
                                app.RegistryKeyPath = fullRegPath;
                                app.RegistrySubKeyName = subName;
                                app.IsWow6432 = isWow6432;
                                app.IsCurrentUser = isCurrentUser;
                                app.InstallLocation = installLoc ?? string.Empty;
                                app.UninstallString = uninstallStr ?? string.Empty;
                                app.QuietUninstallString = quietUninstallStr ?? string.Empty;
                                app.DisplayIcon = displayIcon ?? string.Empty;
                                app.IsBroken = isBroken;
                                app.IsHiddenComponent = isHiddenComponent;
                                app.BrokenReason = brokenReason;
                                app.Category = isBroken ? AppCategory.Broken : AppCategory.Desktop;
                                app.CategoryBadge = isBroken ? "失效残留" : (isHiddenComponent ? "隐藏组件" : "桌面应用");

                                results.Add(app);
                            }
                        }
                        catch
                        {
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static bool TryInferHiddenComponent(
            string subName,
            string uninstallStr,
            string quietUninstallStr,
            string existingPub,
            string existingVer,
            out string displayName,
            out string publisher,
            out string version)
        {
            displayName = string.Empty;
            publisher = existingPub ?? string.Empty;
            version = existingVer ?? string.Empty;

            string cmd = !string.IsNullOrWhiteSpace(uninstallStr) ? uninstallStr : quietUninstallStr;
            if (string.IsNullOrWhiteSpace(cmd)) return false;

            // Skip generic Windows / MSI system stubs without explicit product metadata
            string exe = ExtractExecutablePath(cmd);
            string exeName = string.IsNullOrWhiteSpace(exe) ? string.Empty : Path.GetFileName(exe);
            if (RunnerExecutables.Contains(exeName)) return false;

            // Extract --productName="..." (Adobe HDBox and similar suite installers)
            Match pm = Regex.Match(cmd, @"--productName=""([^""]+)""", RegexOptions.IgnoreCase);
            if (!pm.Success) pm = Regex.Match(cmd, @"--productName=([^\s]+)", RegexOptions.IgnoreCase);
            if (pm.Success)
            {
                displayName = pm.Groups[1].Value.Trim();
            }

            Match vm = Regex.Match(cmd, @"--productVersion=([^\s""]+)", RegexOptions.IgnoreCase);
            if (vm.Success && string.IsNullOrWhiteSpace(version))
            {
                version = vm.Groups[1].Value.Trim();
            }

            // Fallback: use non-GUID subkey name when uninstaller points to a real third-party path outside Windows dir
            if (string.IsNullOrWhiteSpace(displayName))
            {
                if (LooksLikeGuid(subName) || string.IsNullOrWhiteSpace(exe) || !Path.IsPathRooted(exe)) return false;
                if (exe.StartsWith(@"C:\Windows\", StringComparison.OrdinalIgnoreCase)) return false;
                displayName = subName.Trim();
            }

            // Infer well-known suite publisher prefix when omitted
            if (cmd.IndexOf(@"\Adobe\", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (string.IsNullOrWhiteSpace(publisher)) publisher = "Adobe";
                if (displayName.IndexOf("Adobe", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    displayName = "Adobe " + displayName;
                }
            }

            return !string.IsNullOrWhiteSpace(displayName);
        }

        private static string BuildFullRegistryPath(bool isCurrentUser, bool isWow6432, string subName)
        {
            if (isCurrentUser)
            {
                return @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + subName;
            }
            if (isWow6432)
            {
                return @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\" + subName;
            }
            return @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + subName;
        }

        private static string TryReadCompanionInstallLocation(RegistryHive hive, RegistryView view, string subName)
        {
            if (!LooksLikeGuid(subName)) return string.Empty;
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey key = baseKey.OpenSubKey(@"SOFTWARE\" + subName, false))
                {
                    if (key != null)
                    {
                        string loc = NormalizeDirPath(GetString(key, "InstallLocation"));
                        if (!string.IsNullOrWhiteSpace(loc)) return loc;
                    }
                }
            }
            catch
            {
            }
            return string.Empty;
        }

        public static bool LooksLikeGuid(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            string s = text.Trim().Trim('{', '}');
            Guid g;
            return Guid.TryParse(s, out g);
        }

        private static bool DetectBrokenEntry(
            string uninstallStr,
            string quietUninstallStr,
            string installLoc,
            string displayIcon,
            out string reason)
        {
            reason = string.Empty;
            string cmd = !string.IsNullOrWhiteSpace(uninstallStr) ? uninstallStr : quietUninstallStr;
            if (!string.IsNullOrWhiteSpace(cmd))
            {
                string exePath = ExtractExecutablePath(cmd);
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    string fn = Path.GetFileName(exePath);
                    if (!RunnerExecutables.Contains(fn))
                    {
                        // Only check paths rooted on a local drive
                        if (Path.IsPathRooted(exePath) && exePath.Length >= 3 && exePath[1] == ':')
                        {
                            if (!File.Exists(exePath))
                            {
                                reason = "找不到卸载程序 (" + Path.GetFileName(exePath) + ")";
                                return true;
                            }
                        }
                    }
                }
            }

            // Check if InstallLocation exists but is completely empty AND DisplayIcon exe is also missing
            if (!string.IsNullOrWhiteSpace(installLoc) && Path.IsPathRooted(installLoc) && installLoc.Length >= 3 && installLoc[1] == ':')
            {
                if (!Directory.Exists(installLoc))
                {
                    // If it's an MSI entry whose install directory is gone, verify icon/uninstall too
                    if (IsMsiCommand(cmd))
                    {
                        string iconFile = ExtractIconFilePath(displayIcon);
                        if (!string.IsNullOrWhiteSpace(iconFile) && Path.IsPathRooted(iconFile) && !File.Exists(iconFile))
                        {
                            reason = "安装目录与程序图标均已丢失";
                            return true;
                        }
                    }
                }
                else if (IsDirectoryEmpty(installLoc))
                {
                    string iconFile = ExtractIconFilePath(displayIcon);
                    if (string.IsNullOrWhiteSpace(iconFile) || !File.Exists(iconFile))
                    {
                        reason = "安装目录为空文件夹";
                        return true;
                    }
                }
            }

            return false;
        }

        public static bool IsMsiCommand(string cmd)
        {
            if (string.IsNullOrWhiteSpace(cmd)) return false;
            return cmd.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string ExtractExecutablePath(string commandLine)
        {
            if (string.IsNullOrWhiteSpace(commandLine)) return string.Empty;
            string s = Environment.ExpandEnvironmentVariables(commandLine.Trim());

            // Case 1: Quoted path "..."
            if (s.StartsWith("\""))
            {
                int endQuote = s.IndexOf('"', 1);
                if (endQuote > 1)
                {
                    return s.Substring(1, endQuote - 1).Trim();
                }
            }

            // Case 2: Unquoted path containing known executable extension
            Match m = Regex.Match(s, @"^([A-Za-z]:\\.+?\.(?:exe|bat|cmd|msi|vbs|com))(?:\s|$)", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                return m.Groups[1].Value.Trim();
            }

            // Case 3: First whitespace-delimited token
            int spaceIdx = s.IndexOf(' ');
            if (spaceIdx > 0)
            {
                return s.Substring(0, spaceIdx).Trim().Trim('"');
            }
            return s.Trim('"');
        }

        public static string ExtractArguments(string commandLine)
        {
            if (string.IsNullOrWhiteSpace(commandLine)) return string.Empty;
            string s = Environment.ExpandEnvironmentVariables(commandLine.Trim());

            if (s.StartsWith("\""))
            {
                int endQuote = s.IndexOf('"', 1);
                if (endQuote > 1 && endQuote + 1 < s.Length)
                {
                    return s.Substring(endQuote + 1).Trim();
                }
                return string.Empty;
            }

            Match m = Regex.Match(s, @"^([A-Za-z]:\\.+?\.(?:exe|bat|cmd|msi|vbs|com))(?:\s+(.*))?$", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                return m.Groups[2].Success ? m.Groups[2].Value.Trim() : string.Empty;
            }

            int spaceIdx = s.IndexOf(' ');
            if (spaceIdx > 0 && spaceIdx + 1 < s.Length)
            {
                return s.Substring(spaceIdx + 1).Trim();
            }
            return string.Empty;
        }

        public static string ExtractIconFilePath(string displayIcon)
        {
            if (string.IsNullOrWhiteSpace(displayIcon)) return string.Empty;
            string raw = displayIcon.Trim();
            int commaIdx = raw.LastIndexOf(',');
            if (commaIdx > 0)
            {
                int idx;
                if (int.TryParse(raw.Substring(commaIdx + 1).Trim().Trim('"'), out idx))
                {
                    raw = raw.Substring(0, commaIdx);
                }
            }
            return Environment.ExpandEnvironmentVariables(raw.Trim().Trim('"'));
        }

        private static string InferSafeInstallDir(string uninstallStr, string displayIcon)
        {
            string[] candidates = new string[]
            {
                ExtractExecutablePath(uninstallStr),
                ExtractIconFilePath(displayIcon)
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                string file = candidates[i];
                if (string.IsNullOrWhiteSpace(file)) continue;
                if (!Path.IsPathRooted(file) || file.Length < 4 || file[1] != ':') continue;

                string fn = Path.GetFileName(file);
                if (RunnerExecutables.Contains(fn)) continue;

                string dir = Path.GetDirectoryName(file);
                if (RemnantScanner.IsSafeRemovableAppDir(dir))
                {
                    return NormalizeDirPath(dir);
                }
            }

            return string.Empty;
        }

        public static string NormalizeDirPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            string p = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            if (Path.IsPathRooted(p) &&
                p.IndexOf('%') < 0 &&
                !p.StartsWith(@"\\?\", StringComparison.Ordinal) &&
                !p.StartsWith(@"\\.\", StringComparison.Ordinal))
            {
                try
                {
                    p = Path.GetFullPath(p);
                }
                catch { }
            }
            if (p.Length > 3)
            {
                p = p.TrimEnd('\\', '/');
            }
            return p;
        }

        public static bool IsDirectoryEmpty(string dir)
        {
            try
            {
                return !Directory.EnumerateFileSystemEntries(dir).Any();
            }
            catch
            {
                return false;
            }
        }

        private static string GetString(RegistryKey key, string name)
        {
            try
            {
                object val = key.GetValue(name);
                return val == null ? string.Empty : val.ToString();
            }
            catch
            {
                return string.Empty;
            }
        }

        private static int GetInt(RegistryKey key, string name)
        {
            try
            {
                object val = key.GetValue(name);
                if (val == null) return 0;
                return Convert.ToInt32(val);
            }
            catch
            {
                return 0;
            }
        }

        private static long GetLong(RegistryKey key, string name)
        {
            try
            {
                object val = key.GetValue(name);
                if (val == null) return 0;
                return Convert.ToInt64(val);
            }
            catch
            {
                return 0;
            }
        }
    }
}
