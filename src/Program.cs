using System;
using System.Collections.Generic;
using System.Windows;

namespace Sweeply
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            // Headless elevated worker for HKLM / admin remnant cleanup
            if (args != null && args.Length >= 2 && string.Equals(args[0], "--elevated-clean", StringComparison.OrdinalIgnoreCase))
            {
                return CleanupEngine.RunElevatedWorker(args[1]);
            }

            // Headless elevated worker for HKLM / common startup toggle & delete
            if (args != null && args.Length >= 2 && string.Equals(args[0], "--elevated-startup", StringComparison.OrdinalIgnoreCase))
            {
                return StartupManager.RunElevatedStartupWorker(args[1]);
            }

            // Headless read-only self-test mode
            if (args != null && args.Length >= 1 && string.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
            {
                return RunSelfTest(args.Length >= 2 ? args[1] : null);
            }

            Application app = new Application();
            app.DispatcherUnhandledException += delegate(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
            {
                try
                {
                    MessageBox.Show(
                        "Sweeply 遇到了一个未预期的错误：\n\n" + e.Exception.Message,
                        "Sweeply 运行提示",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }
                catch { }
                e.Handled = true;
            };
            app.Resources.MergedDictionaries.Add(FluentTheme.CreateGlobalResources());
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            MainWindow win = new MainWindow();
            app.Run(win);
            return 0;
        }

        private static int RunSelfTest(string outFile)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            try
            {
                List<InstalledApp> desktop = RegistryScanner.ScanDesktopApps();
                List<InstalledApp> appx = AppxScanner.ScanAppxPackages();
                List<StartupItem> startups = StartupManager.ScanStartupItems();

                int broken = 0, hidden = 0;
                for (int i = 0; i < desktop.Count; i++)
                {
                    if (desktop[i].IsBroken) broken++;
                    if (desktop[i].IsHiddenComponent) hidden++;
                }

                int inbox = 0, store = 0, protectedCnt = 0;
                for (int i = 0; i < appx.Count; i++)
                {
                    if (appx[i].IsWindowsInbox) inbox++;
                    else store++;
                    if (appx[i].IsSystemProtected) protectedCnt++;
                }

                int enabledStartups = 0, missingStartups = 0;
                for (int i = 0; i < startups.Count; i++)
                {
                    if (startups[i].IsEnabled) enabledStartups++;
                    if (startups[i].IsTargetMissing) missingStartups++;
                }

                string userProfDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string selfAppDir = System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
                bool safetyOk =
                    !RemnantScanner.IsSafeRemovableAppDir(@"C:\") &&
                    !RemnantScanner.IsSafeRemovableAppDir(@"C:\Windows") &&
                    !RemnantScanner.IsSafeRemovableAppDir(@"C:\Program Files") &&
                    !RemnantScanner.IsSafeRemovableAppDir(@"C:\Program Files\SomeApp\..") &&
                    !RemnantScanner.IsSafeRemovableAppDir(@"C:/Program Files/") &&
                    !RemnantScanner.IsSafeRemovableAppDir(@"D:\Program Files") &&
                    !RemnantScanner.IsSafeRemovableAppDir(@"D:\Program Files (x86)\Common Files") &&
                    !RemnantScanner.IsSafeRemovableAppDir(@"D:\ProgramData") &&
                    !RemnantScanner.IsSafeRemovableAppDir(@"D:\Software") &&
                    !RemnantScanner.IsSafeRemovableAppDir(@"\\server\share\app") &&
                    !RemnantScanner.IsSafeRemovableAppDir(userProfDir) &&
                    !RemnantScanner.IsSafeRemovableAppDir(System.IO.Path.Combine(userProfDir, "Downloads")) &&
                    !RemnantScanner.IsSafeRemovableAppDir(System.IO.Path.Combine(userProfDir, "Pictures")) &&
                    !RemnantScanner.IsSafeRemovableAppDir(System.IO.Path.Combine(userProfDir, "OneDrive")) &&
                    !RemnantScanner.IsSafeRemovableAppDir(selfAppDir) &&
                    (!System.IO.Directory.Exists(@"C:\PROGRA~1") || !RemnantScanner.IsSafeRemovableAppDir(@"C:\PROGRA~1")) &&
                    RemnantScanner.IsSafeRemovableAppDir(@"C:\AiPyPro") &&
                    RemnantScanner.IsSafeRemovableAppDir(@"D:\Program Files\MyApp") &&
                    RemnantScanner.IsSafeRemovableAppDir(@"D:\Software\MyApp");

                int removed1;
                string res1 = CleanupEngine.RemovePathEntryFromRaw(
                    @"%SystemRoot%\system32;C:\TestApp\bin;%USERPROFILE%\tools",
                    @"C:\TestApp\bin",
                    out removed1);
                int removed2;
                string expandedTarget = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "TestApp",
                    "bin");
                string res2 = CleanupEngine.RemovePathEntryFromRaw(
                    @"%SystemRoot%\system32;%USERPROFILE%\TestApp\bin",
                    expandedTarget,
                    out removed2);
                bool pathSafeTestOk =
                    removed1 == 1 &&
                    string.Equals(res1, @"%SystemRoot%\system32;%USERPROFILE%\tools", StringComparison.Ordinal) &&
                    removed2 == 1 &&
                    string.Equals(res2, @"%SystemRoot%\system32", StringComparison.Ordinal);

                string testGuid = "0123456789abcdef0123456789abcdef";
                string validPlan = System.IO.Path.Combine(CleanupEngine.IpcDir, "sweeply_plan_" + testGuid + ".xml");
                string validRes = System.IO.Path.Combine(CleanupEngine.IpcDir, "sweeply_result_" + testGuid + ".xml");
                string validBackup = System.IO.Path.Combine(CleanupEngine.BackupRootDir, "20261224_TestApp");
                string tempBadPlan = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sweeply_plan_" + testGuid + ".xml");
                string traversalBackup = System.IO.Path.Combine(CleanupEngine.BackupRootDir, "..", "..", "evil");
                string oPlan, oRes, oBak;
                string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (string.IsNullOrWhiteSpace(desktopDir)) desktopDir = System.IO.Path.Combine(userProfDir, "Desktop");
                string startupDir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                if (string.IsNullOrWhiteSpace(startupDir)) startupDir = System.IO.Path.Combine(userProfDir, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup");
                bool elevGuardTestOk =
                    !CleanupEngine.IsSafeRemovableRegistryKey(@"HKLM\SOFTWARE\Microsoft") &&
                    !CleanupEngine.IsSafeRemovableRegistryKey(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall") &&
                    !CleanupEngine.IsSafeRemovableRegistryKey(@"HKLM\SYSTEM\CurrentControlSet\Services") &&
                    !CleanupEngine.IsSafeRemovableRegistryKey(@"HKLM\SOFTWARE\Classes") &&
                    !CleanupEngine.IsSafeRemovableRegistryKey(@"HKLM\SOFTWARE\Policies") &&
                    CleanupEngine.IsSafeRemovableRegistryKey(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\DemoApp") &&
                    CleanupEngine.IsSafeRemovableRegistryKey(@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\{12345678-1234-1234-1234-1234567890AB}") &&
                    CleanupEngine.IsSafeRemovableRegistryKey(@"HKCU\SOFTWARE\DemoVendorApp") &&
                    !CleanupEngine.IsSafeRemovableShortcutFile(@"C:\Windows\System32\cmd.exe") &&
                    !CleanupEngine.IsSafeRemovableShortcutFile(System.IO.Path.Combine(desktopDir, "notes.docx")) &&
                    !CleanupEngine.IsSafeRemovableShortcutFile(System.IO.Path.Combine(startupDir, "desktop.ini")) &&
                    CleanupEngine.IsSafeRemovableShortcutFile(System.IO.Path.Combine(desktopDir, "Demo.lnk")) &&
                    CleanupEngine.IsSafeRemovableShortcutFile(System.IO.Path.Combine(startupDir, "Demo.lnk")) &&
                    !StartupManager.IsSafeScheduledTaskPath(@"\Microsoft\Windows\Windows Defender\Windows Defender Scheduled Scan") &&
                    StartupManager.IsSafeScheduledTaskPath(@"\Adobe Acrobat Update Task") &&
                    !CleanupEngine.ValidateElevatedIpcPaths(tempBadPlan, "sweeply_plan_", "sweeply_result_", null, null, false, out oPlan, out oRes, out oBak) &&
                    !CleanupEngine.ValidateElevatedIpcPaths(validPlan, "sweeply_plan_", "sweeply_result_", @"C:\Windows\win.ini", validBackup, false, out oPlan, out oRes, out oBak) &&
                    !CleanupEngine.ValidateElevatedIpcPaths(validPlan, "sweeply_plan_", "sweeply_result_", validRes, traversalBackup, false, out oPlan, out oRes, out oBak) &&
                    CleanupEngine.ValidateElevatedIpcPaths(validPlan, "sweeply_plan_", "sweeply_result_", validRes, validBackup, false, out oPlan, out oRes, out oBak);

                sb.AppendLine("SELF_TEST: PASS");
                sb.AppendLine(string.Format("DesktopApps: {0} (Broken: {1}, HiddenComponents: {2})", desktop.Count, broken, hidden));
                for (int i = 0; i < desktop.Count; i++)
                {
                    if (desktop[i].IsHiddenComponent)
                    {
                        sb.AppendLine("  Hidden: " + desktop[i].DisplayName + " (" + desktop[i].Version + ")");
                    }
                }
                sb.AppendLine(string.Format("AppxApps: {0} (WindowsInbox: {1}, Store: {2}, Protected: {3})", appx.Count, inbox, store, protectedCnt));
                sb.AppendLine(string.Format("StartupItems: {0} (Enabled: {1}, MissingTarget: {2})", startups.Count, enabledStartups, missingStartups));
                for (int i = 0; i < startups.Count; i++)
                {
                    sb.AppendLine(string.Format("  Startup: {0} | {1} | Dup={2}",
                        startups[i].DisplayName, startups[i].Subtitle, startups[i].IsDuplicate));
                }
                bool reparseTestOk = RunReparsePointDeleteTest();

                bool msiArgsTestOk =
                    string.Equals(
                        CleanupEngine.NormalizeMsiUninstallArgs("/I{12345678-1234-1234-1234-1234567890AB}"),
                        "/X{12345678-1234-1234-1234-1234567890AB}",
                        StringComparison.Ordinal) &&
                    string.Equals(
                        CleanupEngine.NormalizeMsiUninstallArgs("/i {12345678-1234-1234-1234-1234567890AB} /qb"),
                        "/X {12345678-1234-1234-1234-1234567890AB} /qb",
                        StringComparison.Ordinal) &&
                    string.Equals(
                        CleanupEngine.NormalizeMsiUninstallArgs("-I{12345678-1234-1234-1234-1234567890AB}"),
                        "/X{12345678-1234-1234-1234-1234567890AB}",
                        StringComparison.Ordinal) &&
                    string.Equals(
                        CleanupEngine.NormalizeMsiUninstallArgs("/I\"{12345678-1234-1234-1234-1234567890AB}\""),
                        "/X\"{12345678-1234-1234-1234-1234567890AB}\"",
                        StringComparison.Ordinal) &&
                    string.Equals(
                        CleanupEngine.NormalizeMsiUninstallArgs("/X{12345678-1234-1234-1234-1234567890AB} /install"),
                        "/X{12345678-1234-1234-1234-1234567890AB} /install",
                        StringComparison.Ordinal);

                bool psPipeTestOk = RunPowerShellPipeTest();

                bool prefixBoundaryTestOk =
                    RemnantScanner.IsPathInsideDir(@"C:\Program Files\Git\bin\git.exe", @"C:\Program Files\Git") &&
                    !RemnantScanner.IsPathInsideDir(@"C:\Program Files\GitHub Desktop\GitHubDesktop.exe", @"C:\Program Files\Git") &&
                    RemnantScanner.CommandReferencesDir("\"C:\\Program Files\\Git\\cmd\\agent.exe\" --quiet", @"C:\Program Files\Git") &&
                    !RemnantScanner.CommandReferencesDir("\"C:\\Program Files\\GitHub Desktop\\GitHubDesktop.exe\" --autostart", @"C:\Program Files\Git") &&
                    RemnantScanner.CommandReferencesDir("powershell.exe -File \"C:\\Program Files\\Git\\run.ps1\"", @"C:\Program Files\Git") &&
                    !RemnantScanner.CommandReferencesDir(@"C:\AppHelper\helper.exe", @"C:\App") &&
                    RemnantScanner.CommandReferencesDir(@"C:\App\helper.exe", @"C:\App");

                bool backupNamingTestOk = RunBackupNamingTest();
                bool aiSecurityTestOk = RunAiSecurityTest();
                bool tempUninstTestOk =
                    CleanupEngine.IsLikelyTempUninstallerProcess("Au_", System.IO.Path.Combine(System.IO.Path.GetTempPath(), "~nsu.tmp", "Au_.exe")) &&
                    CleanupEngine.IsLikelyTempUninstallerProcess("_iu14D2N", System.IO.Path.Combine(System.IO.Path.GetTempPath(), "is-123.tmp", "_iu14D2N.tmp")) &&
                    !CleanupEngine.IsLikelyTempUninstallerProcess("un_service", @"C:\Program Files\SomeApp\un_service.exe") &&
                    !CleanupEngine.IsLikelyTempUninstallerProcess("un_daemon", string.Empty) &&
                    CleanupEngine.IsLikelyTempUninstallerProcess("_iu14D2N", string.Empty) &&
                    !CleanupEngine.IsLikelyTempUninstallerProcess("notepad", System.IO.Path.Combine(System.IO.Path.GetTempPath(), "notepad.exe"));

                bool sizeChangedFired = false;
                InstalledApp testApp = new InstalledApp();
                testApp.PropertyChanged += delegate(object s, System.ComponentModel.PropertyChangedEventArgs pe)
                {
                    if (pe.PropertyName == "SizeText") sizeChangedFired = true;
                };
                testApp.SizeText = "12.5 MB";
                bool lowSeverityTestOk =
                    string.Equals(
                        AppSettings.SanitizeIniValue("deepseek-chat\r\nai_base_url=http://evil"),
                        "deepseek-chatai_base_url=http://evil",
                        StringComparison.Ordinal) &&
                    sizeChangedFired &&
                    !RemnantScanner.PathRequiresAdmin(System.IO.Path.Combine(userProfDir, "AppData", "Local", "Demo")) &&
                    RemnantScanner.PathRequiresAdmin(userProfDir + "2\\AppData\\Local\\Demo");
                bool settingsPersistTestOk = RunSettingsPersistenceTest();

                sb.AppendLine(string.Format("SafetyGuardOk: {0}", safetyOk));
                sb.AppendLine(string.Format("PathSafeTestOk: {0}", pathSafeTestOk));
                sb.AppendLine(string.Format("ElevatedGuardTestOk: {0}", elevGuardTestOk));
                sb.AppendLine(string.Format("ReparseDeleteTestOk: {0}", reparseTestOk));
                sb.AppendLine(string.Format("MsiArgsTestOk: {0}", msiArgsTestOk));
                sb.AppendLine(string.Format("PowerShellPipeTestOk: {0}", psPipeTestOk));
                sb.AppendLine(string.Format("PrefixBoundaryTestOk: {0}", prefixBoundaryTestOk));
                sb.AppendLine(string.Format("BackupNamingTestOk: {0}", backupNamingTestOk));
                sb.AppendLine(string.Format("AiSecurityTestOk: {0}", aiSecurityTestOk));
                sb.AppendLine(string.Format("TempUninstallerTestOk: {0}", tempUninstTestOk));
                sb.AppendLine(string.Format("LowSeverityTestOk: {0}", lowSeverityTestOk));
                sb.AppendLine(string.Format("SettingsPersistTestOk: {0}", settingsPersistTestOk));

                // Verify Light, Dark, and System themes construct MainWindow & RemnantDialog cleanly
                FluentTheme.SetThemeMode(ThemePreference.Light, false);
                ResourceDictionary lightRes = FluentTheme.CreateGlobalResources();
                MainWindow lightWin = new MainWindow();
                lightWin.Resources.MergedDictionaries.Add(lightRes);
                lightWin.Close();

                FluentTheme.SetThemeMode(ThemePreference.Dark, false);
                ResourceDictionary darkRes = FluentTheme.CreateGlobalResources();
                MainWindow darkWin = new MainWindow();
                darkWin.Resources.MergedDictionaries.Add(darkRes);
                RemnantDialog darkDlg = new RemnantDialog(desktop.Count > 0 ? desktop[0] : null, new List<RemnantItem>());
                darkDlg.Resources.MergedDictionaries.Add(darkRes);
                darkDlg.Close();
                AiSettingsDialog aiDlg = new AiSettingsDialog();
                aiDlg.Resources.MergedDictionaries.Add(darkRes);
                aiDlg.Close();
                AboutDialog aboutDlg = new AboutDialog();
                aboutDlg.Resources.MergedDictionaries.Add(darkRes);
                aboutDlg.Close();
                darkWin.Close();

                FluentTheme.SetThemeMode(ThemePreference.System, false);

                sb.AppendLine("WpfLightAndDarkUI: OK");

                if (!string.IsNullOrEmpty(outFile))
                {
                    System.IO.File.WriteAllText(outFile, sb.ToString(), System.Text.Encoding.UTF8);
                }
                return (safetyOk && pathSafeTestOk && elevGuardTestOk && reparseTestOk && msiArgsTestOk && psPipeTestOk && prefixBoundaryTestOk && backupNamingTestOk && aiSecurityTestOk && tempUninstTestOk && lowSeverityTestOk && settingsPersistTestOk) ? 0 : 2;
            }
            catch (Exception ex)
            {
                sb.AppendLine("SELF_TEST: FAIL");
                sb.AppendLine(ex.ToString());
                if (!string.IsNullOrEmpty(outFile))
                {
                    System.IO.File.WriteAllText(outFile, sb.ToString(), System.Text.Encoding.UTF8);
                }
                return 1;
            }
        }

        private static bool RunSettingsPersistenceTest()
        {
            string testDir = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "sweeply_cfgtest_" + Guid.NewGuid().ToString("N"));
            string testIni = System.IO.Path.Combine(testDir, "settings.ini");
            try
            {
                AppSettingsData input = new AppSettingsData
                {
                    ThemeMode = ThemePreference.Dark,
                    WindowWidth = 1280,
                    WindowHeight = 760,
                    IsMaximized = false,
                    AiPreset = "硅基流动 (SiliconFlow)",
                    AiBaseUrl = "https://api.siliconflow.cn/v1",
                    AiModel = "deepseek-ai/DeepSeek-V3",
                    AiApiKey = "sk-test-persist-98765"
                };

                string saveErr;
                if (!AppSettings.TrySaveToPath(testIni, input, out saveErr)) return false;

                AppSettingsData loaded = AppSettings.LoadFromPath(testIni);
                bool firstOk =
                    loaded.ThemeMode == ThemePreference.Dark &&
                    string.Equals(loaded.AiPreset, input.AiPreset, StringComparison.Ordinal) &&
                    string.Equals(loaded.AiBaseUrl, input.AiBaseUrl, StringComparison.Ordinal) &&
                    string.Equals(loaded.AiModel, input.AiModel, StringComparison.Ordinal) &&
                    string.Equals(loaded.AiApiKey, input.AiApiKey, StringComparison.Ordinal) &&
                    loaded.IsAiConfigured();
                if (!firstOk) return false;

                // Simulate closing another window that only writes window geometry
                if (!AppSettings.SaveWindowGeometryToPath(testIni, 1400, 900, true)) return false;

                AppSettingsData afterGeo = AppSettings.LoadFromPath(testIni);
                return Math.Abs(afterGeo.WindowWidth - 1400) < 0.5 &&
                       Math.Abs(afterGeo.WindowHeight - 900) < 0.5 &&
                       afterGeo.IsMaximized &&
                       afterGeo.ThemeMode == ThemePreference.Dark &&
                       string.Equals(afterGeo.AiPreset, input.AiPreset, StringComparison.Ordinal) &&
                       string.Equals(afterGeo.AiBaseUrl, input.AiBaseUrl, StringComparison.Ordinal) &&
                       string.Equals(afterGeo.AiModel, input.AiModel, StringComparison.Ordinal) &&
                       string.Equals(afterGeo.AiApiKey, input.AiApiKey, StringComparison.Ordinal) &&
                       afterGeo.IsAiConfigured();
            }
            catch
            {
                return false;
            }
            finally
            {
                try { CleanupEngine.DeleteDirectoryNoFollowReparse(testDir); } catch { }
            }
        }

        private static bool RunAiSecurityTest()
        {
            string err;
            AppSettingsData spoof = new AppSettingsData { AiBaseUrl = "https://evil.com/localhost/v1", AiApiKey = "", AiModel = "m" };
            AppSettingsData ipv6Local = new AppSettingsData { AiBaseUrl = "http://[::1]:11434/v1", AiApiKey = "", AiModel = "qwen2.5:7b" };
            AppSettingsData remoteHttp = new AppSettingsData { AiBaseUrl = "http://api.deepseek.com/v1", AiApiKey = "sk-test", AiModel = "deepseek-chat" };
            AppSettingsData remoteHttps = new AppSettingsData { AiBaseUrl = "https://api.deepseek.com/v1", AiApiKey = "sk-test", AiModel = "deepseek-chat" };
            AppSettingsData lanHttp = new AppSettingsData { AiBaseUrl = "http://192.168.10.6:7863/v1", AiApiKey = "wb2a_test", AiModel = "deepseek-chat" };

            return AppSettingsData.IsLoopbackEndpoint("http://localhost:11434/v1") &&
                   AppSettingsData.IsLoopbackEndpoint("http://127.0.0.1:11434/v1") &&
                   AppSettingsData.IsLoopbackEndpoint("http://[::1]:11434/v1") &&
                   !AppSettingsData.IsLoopbackEndpoint("https://evil.com/localhost/v1") &&
                   !AppSettingsData.IsLoopbackEndpoint("http://localhost.evil.com/v1") &&
                   !AppSettingsData.IsLoopbackEndpoint("file:///C:/Windows/win.ini") &&
                   AppSettingsData.IsLocalOrPrivateEndpoint("http://192.168.10.6:7863/v1") &&
                   AppSettingsData.IsLocalOrPrivateEndpoint("http://10.0.0.5:8000/v1") &&
                   AppSettingsData.IsLocalOrPrivateEndpoint("http://172.20.1.5:8000/v1") &&
                   AppSettingsData.IsLocalOrPrivateEndpoint("http://100.88.1.2:7863/v1") &&
                   AppSettingsData.IsLocalOrPrivateEndpoint("http://nas.local:11434/v1") &&
                   !AppSettingsData.IsLocalOrPrivateEndpoint("http://172.32.0.1:8000/v1") &&
                   !AppSettingsData.IsLocalOrPrivateEndpoint("http://api.deepseek.com/v1") &&
                   !AppSettingsData.IsLocalOrPrivateEndpoint("https://evil.com/localhost/v1") &&
                   !spoof.IsAiConfigured() &&
                   ipv6Local.IsAiConfigured() &&
                   lanHttp.IsAiConfigured() &&
                   !remoteHttp.IsAiConfigured() &&
                   remoteHttps.IsAiConfigured() &&
                   !AiAdvisor.ValidateEndpointForRequest("http://api.deepseek.com/v1/models", "sk-secret", out err) &&
                   AiAdvisor.ValidateEndpointForRequest("http://192.168.10.6:7863/v1/models", "wb2a_test", out err) &&
                   AiAdvisor.ValidateEndpointForRequest("https://api.deepseek.com/v1/models", "sk-secret", out err) &&
                   AiAdvisor.ValidateEndpointForRequest("http://localhost:11434/v1/models", "ollama-key", out err) &&
                   AiAdvisor.ValidateEndpointForRequest("http://[::1]:11434/v1/models", "", out err) &&
                   !AiAdvisor.ValidateEndpointForRequest("file:///C:/Windows/win.ini", "", out err) &&
                   !AiAdvisor.ValidateEndpointForRequest("https://api.deepseek.com/v1/models", "sk-bad\r\nX-Injected: 1", out err);
        }

        private static bool RunBackupNamingTest()
        {
            string testDir = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "sweeply_btest_" + Guid.NewGuid().ToString("N"));
            try
            {
                System.IO.Directory.CreateDirectory(testDir);
                string a1 = StartupManager.BuildUniqueBackupFileName("task", "TaskA", ".xml", testDir);
                string b1 = StartupManager.BuildUniqueBackupFileName("task", "TaskB", ".xml", testDir);
                System.IO.File.WriteAllText(System.IO.Path.Combine(testDir, a1), "test", System.Text.Encoding.UTF8);
                string a2 = StartupManager.BuildUniqueBackupFileName("task", "TaskA", ".xml", testDir);
                string clean = StartupManager.BuildUniqueBackupFileName("task", @"\Vendor\My:Task*1", ".xml", testDir);

                return string.Equals(a1, "task_TaskA.xml", StringComparison.Ordinal) &&
                       string.Equals(b1, "task_TaskB.xml", StringComparison.Ordinal) &&
                       string.Equals(a2, "task_TaskA_2.xml", StringComparison.Ordinal) &&
                       string.Equals(clean, "task_Vendor_My_Task_1.xml", StringComparison.Ordinal);
            }
            catch
            {
                return false;
            }
            finally
            {
                try { CleanupEngine.DeleteDirectoryNoFollowReparse(testDir); } catch { }
            }
        }

        private static bool RunPowerShellPipeTest()
        {
            try
            {
                string stdout, stderr;
                int code = AppxScanner.RunPowerShellWithTimeout(
                    "$e = 'E' * 20000; [Console]::Error.WriteLine($e); $o = 'O' * 20000; [Console]::Out.WriteLine($o)",
                    15000,
                    out stdout,
                    out stderr);
                if (code != 0 || stdout == null || stderr == null || stdout.Length < 20000 || stderr.Length < 20000)
                {
                    return false;
                }

                string stdout2, stderr2;
                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                int timeoutCode = AppxScanner.RunPowerShellWithTimeout(
                    "Start-Sleep -Seconds 15",
                    1500,
                    out stdout2,
                    out stderr2);
                sw.Stop();

                return timeoutCode == -2 &&
                       sw.ElapsedMilliseconds < 8000 &&
                       !string.IsNullOrEmpty(stderr2) &&
                       stderr2.IndexOf("超时", StringComparison.Ordinal) >= 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool RunReparsePointDeleteTest()
        {
            string testRoot = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "sweeply_jtest_" + Guid.NewGuid().ToString("N"));

            try
            {
                string externalTarget = System.IO.Path.Combine(testRoot, "external_target");
                string preciousFile = System.IO.Path.Combine(externalTarget, "precious.txt");
                string appDir = System.IO.Path.Combine(testRoot, "app_dir");
                string normalSub = System.IO.Path.Combine(appDir, "normal_sub");
                string roFile = System.IO.Path.Combine(normalSub, "readonly.txt");
                string junctionSub = System.IO.Path.Combine(appDir, "linked_sub");

                System.IO.Directory.CreateDirectory(externalTarget);
                System.IO.File.WriteAllText(preciousFile, "DO_NOT_DELETE", System.Text.Encoding.UTF8);

                System.IO.Directory.CreateDirectory(normalSub);
                System.IO.File.WriteAllText(roFile, "readonly_temp", System.Text.Encoding.UTF8);
                System.IO.File.SetAttributes(roFile, System.IO.FileAttributes.ReadOnly);

                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo();
                psi.FileName = "cmd.exe";
                psi.Arguments = string.Format("/c mklink /J \"{0}\" \"{1}\"", junctionSub, externalTarget);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(10000);
                }

                if (!System.IO.Directory.Exists(junctionSub)) return false;
                if ((System.IO.File.GetAttributes(junctionSub) & System.IO.FileAttributes.ReparsePoint) == 0) return false;

                CleanupEngine.DeleteDirectoryNoFollowReparse(appDir);

                return !System.IO.Directory.Exists(appDir) &&
                       System.IO.Directory.Exists(externalTarget) &&
                       System.IO.File.Exists(preciousFile) &&
                       string.Equals(
                           System.IO.File.ReadAllText(preciousFile, System.Text.Encoding.UTF8),
                           "DO_NOT_DELETE",
                           StringComparison.Ordinal);
            }
            catch
            {
                return false;
            }
            finally
            {
                try { CleanupEngine.DeleteDirectoryNoFollowReparse(testRoot); } catch { }
            }
        }
    }
}
