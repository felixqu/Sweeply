using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace Sweeply
{
    public enum ThemePreference
    {
        System,
        Light,
        Dark
    }

    public class AppSettingsData
    {
        public ThemePreference ThemeMode { get; set; }
        public double WindowWidth { get; set; }
        public double WindowHeight { get; set; }
        public bool IsMaximized { get; set; }

        public AppSettingsData()
        {
            ThemeMode = ThemePreference.System;
            WindowWidth = 1240;
            WindowHeight = 800;
            IsMaximized = false;
        }
    }

    public static class AppSettings
    {
        private static AppSettingsData _current;

        public static string SettingsPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Sweeply",
                    "settings.ini");
            }
        }

        public static AppSettingsData Current
        {
            get
            {
                if (_current == null) _current = Load();
                return _current;
            }
        }

        private static AppSettingsData Load()
        {
            AppSettingsData data = new AppSettingsData();
            try
            {
                if (File.Exists(SettingsPath))
                {
                    string[] lines = File.ReadAllLines(SettingsPath);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = (lines[i] ?? string.Empty).Trim();
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                        string val = line.Substring(eq + 1).Trim();

                        if (key == "theme")
                        {
                            if (string.Equals(val, "dark", StringComparison.OrdinalIgnoreCase)) data.ThemeMode = ThemePreference.Dark;
                            else if (string.Equals(val, "light", StringComparison.OrdinalIgnoreCase)) data.ThemeMode = ThemePreference.Light;
                            else data.ThemeMode = ThemePreference.System;
                        }
                        else if (key == "width")
                        {
                            double w;
                            if (double.TryParse(val, out w) && w >= 900 && w <= 3840) data.WindowWidth = w;
                        }
                        else if (key == "height")
                        {
                            double h;
                            if (double.TryParse(val, out h) && h >= 580 && h <= 2160) data.WindowHeight = h;
                        }
                        else if (key == "maximized")
                        {
                            data.IsMaximized = string.Equals(val, "true", StringComparison.OrdinalIgnoreCase);
                        }
                    }
                }
            }
            catch { }

            return data;
        }

        public static void Save()
        {
            try
            {
                AppSettingsData d = Current;
                string dir = Path.GetDirectoryName(SettingsPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                string themeVal = "system";
                if (d.ThemeMode == ThemePreference.Light) themeVal = "light";
                else if (d.ThemeMode == ThemePreference.Dark) themeVal = "dark";

                List<string> lines = new List<string>();
                lines.Add("theme=" + themeVal);
                lines.Add("width=" + Math.Round(d.WindowWidth).ToString(System.Globalization.CultureInfo.InvariantCulture));
                lines.Add("height=" + Math.Round(d.WindowHeight).ToString(System.Globalization.CultureInfo.InvariantCulture));
                lines.Add("maximized=" + (d.IsMaximized ? "true" : "false"));
                File.WriteAllLines(SettingsPath, lines.ToArray());
            }
            catch { }
        }

        public static bool DetectWindowsDarkTheme()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("AppsUseLightTheme");
                        if (v != null && Convert.ToInt32(v) == 0) return true;
                    }
                }
            }
            catch { }
            return false;
        }
    }
}
