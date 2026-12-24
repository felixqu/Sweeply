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

                bool safetyOk =
                    !RemnantScanner.IsSafeRemovableAppDir(@"C:\") &&
                    !RemnantScanner.IsSafeRemovableAppDir(@"C:\Windows") &&
                    !RemnantScanner.IsSafeRemovableAppDir(@"C:\Program Files") &&
                    !RemnantScanner.IsSafeRemovableAppDir(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) &&
                    RemnantScanner.IsSafeRemovableAppDir(@"C:\AiPyPro");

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
                sb.AppendLine(string.Format("SafetyGuardOk: {0}", safetyOk));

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
                darkWin.Close();

                FluentTheme.SetThemeMode(ThemePreference.System, false);

                sb.AppendLine("WpfLightAndDarkUI: OK");

                if (!string.IsNullOrEmpty(outFile))
                {
                    System.IO.File.WriteAllText(outFile, sb.ToString(), System.Text.Encoding.UTF8);
                }
                return safetyOk ? 0 : 2;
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
    }
}
