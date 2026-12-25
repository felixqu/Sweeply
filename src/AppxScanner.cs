using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Xml;

namespace Sweeply
{
    public static class AppxScanner
    {
        // Critical Windows OS shell / security packages that must never be uninstalled
        private static readonly HashSet<string> ProtectedPackages = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Microsoft.Windows.ShellExperienceHost",
            "Microsoft.Windows.StartMenuExperienceHost",
            "Microsoft.Windows.Search",
            "Microsoft.Windows.CloudExperienceHost",
            "Microsoft.Windows.ContentDeliveryManager",
            "Microsoft.Windows.SecHealthUI",
            "Microsoft.Windows.OOBENetworkCaptivePortal",
            "Microsoft.Windows.OOBENetworkConnectionFlow",
            "Microsoft.AAD.BrokerPlugin",
            "Microsoft.AccountsControl",
            "Microsoft.AsyncTextService",
            "Microsoft.BioEnrollment",
            "Microsoft.CredDialogHost",
            "Microsoft.ECApp",
            "Microsoft.LockApp",
            "Microsoft.Win32WebViewHost",
            "Microsoft.Windows.Apprep.ChxApp",
            "Microsoft.Windows.AssignedAccessLockApp",
            "Microsoft.Windows.CallingShellApp",
            "Microsoft.Windows.CapturePicker",
            "Microsoft.Windows.NarratorQuickStart",
            "Microsoft.Windows.ParentalControls",
            "Microsoft.Windows.PeopleExperienceHost",
            "Microsoft.Windows.PinningConfirmationDialog",
            "Microsoft.Windows.XGpuEjectDialog",
            "Microsoft.WindowsAppRuntime",
            "Microsoft.UI.Xaml",
            "Microsoft.DesktopAppInstaller",
            "Microsoft.WindowsStore",
            "Microsoft.StorePurchaseApp",
            "windows.immersivecontrolpanel",
            "Windows.CBSPreview",
            "Windows.PrintDialog",
            "MicrosoftWindows.Client.CBS",
            "MicrosoftWindows.Client.Core",
            "MicrosoftWindows.Client.WebExperience",
            "MicrosoftWindows.UndockedDevKit",
            "NcsiUwpApp"
        };

        // Friendly Chinese/English names for common Windows built-in apps
        private static readonly Dictionary<string, string> FriendlyNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Clipchamp.Clipchamp", "Clipchamp 视频编辑器" },
            { "Microsoft.BingNews", "Microsoft 新闻 (Bing News)" },
            { "Microsoft.BingWeather", "天气 (MSN Weather)" },
            { "Microsoft.BingSearch", "Bing 搜索" },
            { "Microsoft.Copilot", "Microsoft Copilot" },
            { "Microsoft.GamingApp", "Xbox 应用" },
            { "Microsoft.XboxGamingOverlay", "Xbox Game Bar" },
            { "Microsoft.XboxGameOverlay", "Xbox Game Bar 覆盖组件" },
            { "Microsoft.XboxIdentityProvider", "Xbox 身份验证提供程序" },
            { "Microsoft.XboxSpeechToTextOverlay", "Xbox 语音转文字" },
            { "Microsoft.Xbox.TCUI", "Xbox Live 游戏内体验" },
            { "Microsoft.GetHelp", "获取帮助 (Get Help)" },
            { "Microsoft.Getstarted", "入门提示 (Tips)" },
            { "Microsoft.WindowsFeedbackHub", "反馈中心 (Feedback Hub)" },
            { "Microsoft.MicrosoftSolitaireCollection", "微软纸牌合集" },
            { "Microsoft.MicrosoftStickyNotes", "便笺 (Sticky Notes)" },
            { "Microsoft.MicrosoftOfficeHub", "Microsoft 365 (Office Hub)" },
            { "Microsoft.OutlookForWindows", "新版 Outlook" },
            { "Microsoft.People", "人脉 (People)" },
            { "Microsoft.PowerAutomateDesktop", "Power Automate" },
            { "Microsoft.ScreenSketch", "截图工具 (Snipping Tool)" },
            { "Microsoft.Todos", "Microsoft To Do" },
            { "Microsoft.WindowsAlarms", "时钟 (Alarms & Clock)" },
            { "Microsoft.WindowsCalculator", "计算器 (Calculator)" },
            { "Microsoft.WindowsCamera", "相机 (Camera)" },
            { "Microsoft.WindowsMaps", "地图 (Maps)" },
            { "Microsoft.WindowsNotepad", "记事本 (Notepad)" },
            { "Microsoft.WindowsSoundRecorder", "录音机 (Sound Recorder)" },
            { "Microsoft.WindowsTerminal", "Windows 终端 (Terminal)" },
            { "Microsoft.Windows.Photos", "照片 (Photos)" },
            { "Microsoft.Windows.DevHome", "Dev Home" },
            { "Microsoft.Paint", "画图 (Paint)" },
            { "Microsoft.YourPhone", "手机连接 (Phone Link)" },
            { "Microsoft.ZuneMusic", "媒体播放器 (Media Player)" },
            { "Microsoft.ZuneVideo", "电影和电视 (Movies & TV)" },
            { "Microsoft.549981C3F5F10", "Cortana (小娜)" },
            { "MicrosoftCorporationII.QuickAssist", "快速助手 (Quick Assist)" },
            { "MicrosoftCorporationII.MicrosoftFamily", "Microsoft 家庭安全" },
            { "Microsoft.WindowsCommunicationsApps", "邮件和日历" },
            { "Microsoft.MixedReality.Portal", "混合现实门户" },
            { "Microsoft.SkypeApp", "Skype" },
            { "Microsoft.OneConnect", "移动套餐" },
            { "Microsoft.Whiteboard", "Microsoft Whiteboard" },
            { "Microsoft.Teams", "Microsoft Teams" },
            { "MSTeams", "Microsoft Teams (新版)" }
        };

        public static List<InstalledApp> ScanAppxPackages()
        {
            List<InstalledApp> list = new List<InstalledApp>();

            string psScript =
                "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8; " +
                "Get-AppxPackage | Where-Object { -not $_.IsFramework -and -not $_.IsResourcePackage } | ForEach-Object { " +
                "$n = $_.Name; $v = $_.Version; $fn = $_.PackageFullName; $fam = $_.PackageFamilyName; " +
                "$loc = $_.InstallLocation; $sig = $_.SignatureKind; $nr = $_.NonRemovable; $pub = $_.Publisher; " +
                "Write-Output (\"$n`t$v`t$fn`t$fam`t$loc`t$sig`t$nr`t$pub\") }";

            string output = RunPowerShellCapture(psScript);
            if (string.IsNullOrWhiteSpace(output)) return list;

            string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string[] parts = lines[i].Split('\t');
                if (parts.Length < 8) continue;

                string pkgName = parts[0].Trim();
                string version = parts[1].Trim();
                string fullName = parts[2].Trim();
                string familyName = parts[3].Trim();
                string installLoc = parts[4].Trim();
                string sigKind = parts[5].Trim();
                bool nonRemovable = string.Equals(parts[6].Trim(), "True", StringComparison.OrdinalIgnoreCase);
                string rawPublisher = parts[7].Trim();

                if (string.IsNullOrWhiteSpace(pkgName) || string.IsNullOrWhiteSpace(fullName)) continue;

                // Skip hidden runtime / codec / extension packages unless user-facing
                if (pkgName.StartsWith("Microsoft.VCLibs", StringComparison.OrdinalIgnoreCase) ||
                    pkgName.StartsWith("Microsoft.NET.", StringComparison.OrdinalIgnoreCase) ||
                    pkgName.StartsWith("Microsoft.Services.Store", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string manifestDisplay;
                string manifestPublisher;
                string logoPath;
                ReadManifestMetadata(installLoc, out manifestDisplay, out manifestPublisher, out logoPath);

                string displayName = ResolveFriendlyName(pkgName, manifestDisplay);
                string publisher = ResolvePublisher(rawPublisher, manifestPublisher);

                bool isProtected = IsProtectedPackage(pkgName, nonRemovable, sigKind);
                bool isInbox = IsWindowsInboxPackage(pkgName, sigKind, publisher);

                InstalledApp app = new InstalledApp();
                app.Id = "APPX:" + fullName;
                app.DisplayName = displayName;
                app.Version = string.IsNullOrWhiteSpace(version) ? "—" : version;
                app.Publisher = publisher;
                app.InstallDateText = "—";
                app.SizeKb = 0;
                app.SizeText = "UWP";
                app.IsAppx = true;
                app.IsWindowsInbox = isInbox;
                app.NonRemovable = nonRemovable;
                app.IsSystemProtected = isProtected;
                app.PackageName = pkgName;
                app.PackageFullName = fullName;
                app.PackageFamilyName = familyName;
                app.AppxInstallLocation = installLoc;
                app.InstallLocation = installLoc;
                app.AppxLogoPath = logoPath;
                app.SignatureKind = sigKind;
                app.Category = isInbox ? AppCategory.WindowsInbox : AppCategory.StoreApp;
                app.CategoryBadge = isProtected ? "核心组件" : (isInbox ? "Windows 自带" : "Store 应用");

                list.Add(app);
            }

            list.Sort(delegate(InstalledApp a, InstalledApp b)
            {
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase);
            });

            return list;
        }

        private static bool IsProtectedPackage(string pkgName, bool nonRemovable, string sigKind)
        {
            if (ProtectedPackages.Contains(pkgName)) return true;
            if (nonRemovable && string.Equals(sigKind, "System", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (pkgName.StartsWith("MicrosoftWindows.Client.", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static bool IsWindowsInboxPackage(string pkgName, string sigKind, string publisher)
        {
            if (string.Equals(sigKind, "System", StringComparison.OrdinalIgnoreCase)) return true;
            if (FriendlyNames.ContainsKey(pkgName)) return true;
            if (pkgName.StartsWith("Microsoft.Windows", StringComparison.OrdinalIgnoreCase)) return true;
            if (pkgName.StartsWith("Microsoft.Xbox", StringComparison.OrdinalIgnoreCase)) return true;
            if (pkgName.StartsWith("Microsoft.Bing", StringComparison.OrdinalIgnoreCase)) return true;
            if (pkgName.StartsWith("MicrosoftCorporationII.", StringComparison.OrdinalIgnoreCase)) return true;
            if (pkgName.StartsWith("Windows.", StringComparison.OrdinalIgnoreCase)) return true;
            if (pkgName.StartsWith("MicrosoftWindows.", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static string ResolveFriendlyName(string pkgName, string manifestDisplay)
        {
            string mapped;
            if (FriendlyNames.TryGetValue(pkgName, out mapped))
            {
                return mapped;
            }
            if (!string.IsNullOrWhiteSpace(manifestDisplay) &&
                !manifestDisplay.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) &&
                !manifestDisplay.StartsWith("@{", StringComparison.OrdinalIgnoreCase))
            {
                return manifestDisplay.Trim();
            }

            // Clean up package name (e.g. Microsoft.WindowsCalculator -> WindowsCalculator)
            string cleaned = pkgName;
            if (cleaned.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase) && cleaned.Length > 10)
            {
                cleaned = cleaned.Substring(10);
            }
            return cleaned;
        }

        private static string ResolvePublisher(string rawPublisher, string manifestPublisher)
        {
            if (!string.IsNullOrWhiteSpace(manifestPublisher) &&
                !manifestPublisher.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
            {
                return manifestPublisher.Trim();
            }
            if (!string.IsNullOrWhiteSpace(rawPublisher))
            {
                if (rawPublisher.IndexOf("CN=Microsoft Corporation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    rawPublisher.IndexOf("CN=Microsoft Windows", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return "Microsoft Corporation";
                }
                // Extract CN=...
                int cn = rawPublisher.IndexOf("CN=", StringComparison.OrdinalIgnoreCase);
                if (cn >= 0)
                {
                    string rest = rawPublisher.Substring(cn + 3);
                    int comma = rest.IndexOf(',');
                    if (comma > 0) rest = rest.Substring(0, comma);
                    return rest.Trim().Trim('"');
                }
            }
            return "Microsoft Store";
        }

        private static void ReadManifestMetadata(string installLoc, out string displayName, out string publisherDisplay, out string logoPath)
        {
            displayName = string.Empty;
            publisherDisplay = string.Empty;
            logoPath = string.Empty;

            if (string.IsNullOrWhiteSpace(installLoc)) return;
            string manifestFile = Path.Combine(installLoc, "AppxManifest.xml");
            if (!File.Exists(manifestFile)) return;

            try
            {
                XmlDocument doc = new XmlDocument();
                doc.Load(manifestFile);

                XmlNodeList props = doc.GetElementsByTagName("DisplayName");
                if (props.Count > 0 && props[0] != null)
                {
                    displayName = props[0].InnerText ?? string.Empty;
                }

                XmlNodeList pubs = doc.GetElementsByTagName("PublisherDisplayName");
                if (pubs.Count > 0 && pubs[0] != null)
                {
                    publisherDisplay = pubs[0].InnerText ?? string.Empty;
                }

                XmlNodeList logos = doc.GetElementsByTagName("Logo");
                if (logos.Count > 0 && logos[0] != null && !string.IsNullOrWhiteSpace(logos[0].InnerText))
                {
                    string relLogo = logos[0].InnerText.Trim().Replace('/', '\\');
                    logoPath = ResolveScaledLogoPath(installLoc, relLogo);
                }
            }
            catch
            {
            }
        }

        private static string ResolveScaledLogoPath(string installLoc, string relLogo)
        {
            string direct = Path.Combine(installLoc, relLogo);
            if (File.Exists(direct)) return direct;

            try
            {
                string dir = Path.GetDirectoryName(direct);
                string baseName = Path.GetFileNameWithoutExtension(direct);
                string ext = Path.GetExtension(direct);
                if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return string.Empty;

                string[] preferred = new string[]
                {
                    baseName + ".scale-100" + ext,
                    baseName + ".scale-125" + ext,
                    baseName + ".scale-150" + ext,
                    baseName + ".scale-200" + ext,
                    baseName + ".targetsize-48" + ext,
                    baseName + ".targetsize-32" + ext
                };

                for (int i = 0; i < preferred.Length; i++)
                {
                    string p = Path.Combine(dir, preferred[i]);
                    if (File.Exists(p)) return p;
                }

                string[] matches = Directory.GetFiles(dir, baseName + "*" + ext);
                if (matches.Length > 0) return matches[0];
            }
            catch
            {
            }
            return string.Empty;
        }

        public static bool UninstallAppx(InstalledApp app, bool removeProvisioned, bool allUsers, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (app == null || string.IsNullOrWhiteSpace(app.PackageFullName))
            {
                errorMessage = "缺少有效的 Appx 包名。";
                return false;
            }
            if (app.IsSystemProtected)
            {
                errorMessage = "该组件属于 Windows 核心系统组件，已受保护禁止卸载。";
                return false;
            }

            string escapedFull = app.PackageFullName.Replace("'", "''");
            string escapedName = (app.PackageName ?? string.Empty).Replace("'", "''");

            StringBuilder sb = new StringBuilder();
            sb.Append("$ErrorActionPreference = 'Stop'; ");
            if (allUsers)
            {
                sb.AppendFormat("Remove-AppxPackage -Package '{0}' -AllUsers; ", escapedFull);
            }
            else
            {
                sb.AppendFormat("Remove-AppxPackage -Package '{0}'; ", escapedFull);
            }

            if (removeProvisioned && !string.IsNullOrWhiteSpace(escapedName))
            {
                sb.AppendFormat(
                    "Get-AppxProvisionedPackage -Online | Where-Object {{ $_.DisplayName -eq '{0}' }} | Remove-AppxProvisionedPackage -Online | Out-Null; ",
                    escapedName);
            }

            bool needElevation = (allUsers || removeProvisioned) && !CleanupEngine.IsCurrentProcessAdmin();
            if (needElevation)
            {
                return RunElevatedPowerShell(sb.ToString(), out errorMessage);
            }

            string stdout, stderr;
            int code = RunPowerShell(sb.ToString(), out stdout, out stderr);
            if (code == 0)
            {
                return true;
            }

            // If failed due to permissions, retry once with UAC elevation
            if (!CleanupEngine.IsCurrentProcessAdmin() &&
                (stderr.IndexOf("Access is denied", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 stderr.IndexOf("0x80070005", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 stderr.IndexOf("elevation", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return RunElevatedPowerShell(sb.ToString(), out errorMessage);
            }

            errorMessage = string.IsNullOrWhiteSpace(stderr) ? ("卸载失败，退出码: " + code) : stderr.Trim();
            return false;
        }

        private static string RunPowerShellCapture(string script)
        {
            string stdout, stderr;
            RunPowerShell(script, out stdout, out stderr);
            return stdout;
        }

        private static int RunPowerShell(string script, out string stdout, out string stderr)
        {
            return RunPowerShellWithTimeout(script, 60000, out stdout, out stderr);
        }

        public static int RunPowerShellWithTimeout(string script, int timeoutMs, out string stdout, out string stderr)
        {
            stdout = string.Empty;
            stderr = string.Empty;
            if (timeoutMs <= 0) timeoutMs = 60000;

            try
            {
                string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script ?? string.Empty));
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.CreateNoWindow = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;

                using (Process proc = Process.Start(psi))
                {
                    if (proc == null) return -1;

                    // Drain stdout and stderr concurrently to prevent pipe buffer deadlock
                    Task<string> outTask = proc.StandardOutput.ReadToEndAsync();
                    Task<string> errTask = proc.StandardError.ReadToEndAsync();

                    bool exited = proc.WaitForExit(timeoutMs);
                    if (!exited)
                    {
                        try { proc.Kill(); } catch { }
                        try { proc.WaitForExit(3000); } catch { }
                        try { Task.WaitAll(new Task[] { outTask, errTask }, 2000); } catch { }

                        if (outTask.Status == TaskStatus.RanToCompletion && outTask.Result != null)
                        {
                            stdout = outTask.Result;
                        }
                        string partialErr = (errTask.Status == TaskStatus.RanToCompletion && errTask.Result != null)
                            ? errTask.Result.Trim()
                            : string.Empty;
                        string timeoutMsg = "PowerShell 执行超时（>" + timeoutMs + "ms），已强制终止。";
                        stderr = string.IsNullOrEmpty(partialErr) ? timeoutMsg : (partialErr + Environment.NewLine + timeoutMsg);
                        return -2;
                    }

                    try { Task.WaitAll(new Task[] { outTask, errTask }, 5000); } catch { }
                    if (outTask.Status == TaskStatus.RanToCompletion && outTask.Result != null)
                    {
                        stdout = outTask.Result;
                    }
                    if (errTask.Status == TaskStatus.RanToCompletion && errTask.Result != null)
                    {
                        stderr = errTask.Result;
                    }
                    return proc.ExitCode;
                }
            }
            catch (Exception ex)
            {
                stderr = ex.Message;
                return -1;
            }
        }

        private static bool RunElevatedPowerShell(string script, out string errorMessage)
        {
            errorMessage = string.Empty;
            try
            {
                string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + encoded;
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                using (Process proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        errorMessage = "无法启动管理员 PowerShell。";
                        return false;
                    }
                    proc.WaitForExit();
                    if (proc.ExitCode == 0) return true;
                    errorMessage = "管理员卸载返回错误码: " + proc.ExitCode;
                    return false;
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223)
                {
                    errorMessage = "已取消管理员权限授权（UAC）。";
                    return false;
                }
                errorMessage = ex.Message;
                return false;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }
    }
}
