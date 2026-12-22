using System;
using System.Windows;

namespace Sweeply
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            // Headless elevated worker mode (invoked via single UAC prompt for HKLM / admin cleanup)
            if (args != null && args.Length >= 2 && string.Equals(args[0], "--elevated-clean", StringComparison.OrdinalIgnoreCase))
            {
                return CleanupEngine.RunElevatedWorker(args[1]);
            }

            // Headless read-only self-test mode (for build verification)
            if (args != null && args.Length >= 1 && string.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
            {
                return RunSelfTest(args.Length >= 2 ? args[1] : null);
            }

            Application app = new Application();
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
                var desktop = RegistryScanner.ScanDesktopApps();
                var appx = AppxScanner.ScanAppxPackages();

                int broken = 0;
                for (int i = 0; i < desktop.Count; i++)
                {
                    if (desktop[i].IsBroken) broken++;
                }

                int inbox = 0, store = 0, protectedCnt = 0;
                for (int i = 0; i < appx.Count; i++)
                {
                    if (appx[i].IsWindowsInbox) inbox++;
                    else store++;
                    if (appx[i].IsSystemProtected) protectedCnt++;
                }

                bool safetyOk =
                    !RemnantScanner.IsSafeRemovableAppDir(@"C:\") &&
                    !RemnantScanner.IsSafeRemovableAppDir(@"C:\Windows") &&
                    !RemnantScanner.IsSafeRemovableAppDir(@"C:\Program Files") &&
                    !RemnantScanner.IsSafeRemovableAppDir(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) &&
                    RemnantScanner.IsSafeRemovableAppDir(@"C:\AiPyPro");

                sb.AppendLine("SELF_TEST: PASS");
                sb.AppendLine(string.Format("DesktopApps: {0} (Broken: {1})", desktop.Count, broken));
                sb.AppendLine(string.Format("AppxApps: {0} (WindowsInbox: {1}, Store: {2}, Protected: {3})", appx.Count, inbox, store, protectedCnt));
                sb.AppendLine(string.Format("SafetyGuardOk: {0}", safetyOk));

                for (int i = 0; i < desktop.Count && i < 200; i++)
                {
                    if (desktop[i].IsBroken)
                    {
                        sb.AppendLine("  BrokenSample: " + desktop[i].DisplayName + " | " + desktop[i].BrokenReason);
                    }
                }

                if (desktop.Count > 0)
                {
                    var remnants = RemnantScanner.ScanRemnants(desktop[0]);
                    sb.AppendLine(string.Format("RemnantScanSample ({0}): {1} items", desktop[0].DisplayName, remnants.Count));
                }

                // Verify Global Fluent ResourceDictionary, MainWindow, and RemnantDialog instantiate cleanly
                ResourceDictionary resDict = FluentTheme.CreateGlobalResources();
                MainWindow testWin = new MainWindow();
                testWin.Resources.MergedDictionaries.Add(resDict);
                RemnantDialog testDlg = new RemnantDialog(desktop.Count > 0 ? desktop[0] : null, new System.Collections.Generic.List<RemnantItem>());
                testDlg.Resources.MergedDictionaries.Add(resDict);
                sb.AppendLine("WpfFluentUI: OK (" + testWin.Title + ")");
                testDlg.Close();
                testWin.Close();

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
