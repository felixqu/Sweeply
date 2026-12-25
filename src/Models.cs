using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Media;

namespace Sweeply
{
    public enum AppCategory
    {
        Desktop,
        Broken,
        StoreApp,
        WindowsInbox
    }

    public enum RemnantKind
    {
        EmptyInstallDir,
        InstallDir,
        UserDataDir,
        RegistryKey,
        RegistryValue,
        Shortcut,
        StartupEntry,
        ScheduledTask,
        PathEntry
    }

    public enum RemnantRisk
    {
        Safe,
        Caution,
        UserData
    }

    public enum StartupSource
    {
        RegistryCurrentUser,
        RegistryLocalMachine64,
        RegistryLocalMachine32,
        UserStartupFolder,
        CommonStartupFolder,
        ScheduledTask
    }

    public class InstalledApp : INotifyPropertyChanged
    {
        private ImageSource _iconImage;
        private bool _iconLoaded;
        private string _sizeText;

        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string Version { get; set; }
        public string Publisher { get; set; }
        public string InstallDateRaw { get; set; }
        public string InstallDateText { get; set; }
        public long SizeKb { get; set; }
        public string SizeText
        {
            get { return _sizeText; }
            set
            {
                if (!string.Equals(_sizeText, value, StringComparison.Ordinal))
                {
                    _sizeText = value;
                    OnPropertyChanged("SizeText");
                }
            }
        }

        public AppCategory Category { get; set; }
        public string CategoryBadge { get; set; }
        public string BrokenReason { get; set; }
        public bool IsBroken { get; set; }
        public bool IsHiddenComponent { get; set; }
        public bool IsAppx { get; set; }
        public bool IsWindowsInbox { get; set; }
        public bool NonRemovable { get; set; }
        public bool IsSystemProtected { get; set; }

        // Desktop / Registry metadata
        public string RegistryHiveLabel { get; set; }
        public string RegistryKeyPath { get; set; }
        public string RegistrySubKeyName { get; set; }
        public bool IsWow6432 { get; set; }
        public bool IsCurrentUser { get; set; }
        public string InstallLocation { get; set; }
        public string UninstallString { get; set; }
        public string QuietUninstallString { get; set; }
        public string DisplayIcon { get; set; }

        // Appx metadata
        public string PackageName { get; set; }
        public string PackageFullName { get; set; }
        public string PackageFamilyName { get; set; }
        public string AppxInstallLocation { get; set; }
        public string AppxLogoPath { get; set; }
        public string SignatureKind { get; set; }

        public string Monogram
        {
            get
            {
                if (string.IsNullOrWhiteSpace(DisplayName)) return "?";
                return DisplayName.Trim().Substring(0, 1).ToUpperInvariant();
            }
        }

        public string MonogramBg
        {
            get
            {
                if (IsBroken) return FluentTheme.IsDark ? "#3D2B10" : "#FEF3C7";
                string fg;
                return FluentTheme.GetPastelColorForName(DisplayName, out fg);
            }
        }

        public string MonogramFg
        {
            get
            {
                if (IsBroken) return FluentTheme.IsDark ? "#FBBF24" : "#B45309";
                string fg;
                FluentTheme.GetPastelColorForName(DisplayName, out fg);
                return fg;
            }
        }

        public bool IconLoaded
        {
            get { return _iconLoaded; }
            set { _iconLoaded = value; }
        }

        public ImageSource IconImage
        {
            get { return _iconImage; }
            set
            {
                _iconImage = value;
                OnPropertyChanged("IconImage");
                OnPropertyChanged("HasIcon");
            }
        }

        public bool HasIcon
        {
            get { return _iconImage != null; }
        }

        public string Subtitle
        {
            get
            {
                string pub = string.IsNullOrWhiteSpace(Publisher) ? "未知发布者" : Publisher;
                if (IsBroken && !string.IsNullOrWhiteSpace(BrokenReason))
                {
                    return pub + "  ·  " + BrokenReason;
                }
                if (IsSystemProtected)
                {
                    return pub + "  ·  系统核心组件（已保护）";
                }
                if (IsHiddenComponent)
                {
                    return pub + "  ·  Windows 设置隐藏的后台伴生组件";
                }
                return pub;
            }
        }

        public string PrimaryLocation
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(InstallLocation)) return InstallLocation;
                if (!string.IsNullOrWhiteSpace(AppxInstallLocation)) return AppxInstallLocation;
                return string.Empty;
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged(string name)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(name));
            }
        }
    }

    public class StartupItem : INotifyPropertyChanged
    {
        private ImageSource _iconImage;
        private bool _isEnabled;
        private bool _iconLoaded;

        public string Id { get; set; }
        public string Name { get; set; }             // Registry value name or shortcut filename
        public string DisplayName { get; set; }
        public string Publisher { get; set; }
        public string Command { get; set; }
        public string ExecutablePath { get; set; }
        public string LocationPath { get; set; }     // Full registry key path or folder file path
        public StartupSource Source { get; set; }
        public string SourceLabel { get; set; }
        public bool RequiresAdmin { get; set; }
        public bool IsTargetMissing { get; set; }
        public bool IsDuplicate { get; set; }
        public string DuplicateHint { get; set; }
        public string ExecutableFileName { get; set; }
        public string TriggerSummary { get; set; }
        public string TaskPath { get; set; }

        public bool IsEnabled
        {
            get { return _isEnabled; }
            set
            {
                if (_isEnabled != value)
                {
                    _isEnabled = value;
                    OnPropertyChanged("IsEnabled");
                    OnPropertyChanged("StatusLabel");
                }
            }
        }

        public string StatusLabel
        {
            get
            {
                if (IsTargetMissing) return "目标丢失";
                return IsEnabled ? "已启用" : "已禁用";
            }
        }

        public string Subtitle
        {
            get
            {
                if (IsTargetMissing)
                {
                    return "找不到启动目标文件 · " + (string.IsNullOrWhiteSpace(ExecutablePath) ? Command : ExecutablePath);
                }
                List<string> parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(TriggerSummary))
                {
                    parts.Add(TriggerSummary);
                }
                if (!string.IsNullOrWhiteSpace(ExecutableFileName))
                {
                    parts.Add(ExecutableFileName);
                }
                if (!string.IsNullOrWhiteSpace(Name) &&
                    !string.Equals(Name, ExecutableFileName, StringComparison.OrdinalIgnoreCase) &&
                    (string.IsNullOrWhiteSpace(DisplayName) ||
                     DisplayName.IndexOf(Name, StringComparison.OrdinalIgnoreCase) < 0))
                {
                    parts.Add("键名: " + Name);
                }
                if (!string.IsNullOrWhiteSpace(Publisher))
                {
                    parts.Add(Publisher);
                }
                if (parts.Count == 0)
                {
                    parts.Add(SourceLabel);
                }
                return string.Join("  ·  ", parts.ToArray());
            }
        }

        public string Monogram
        {
            get
            {
                string src = !string.IsNullOrWhiteSpace(DisplayName) ? DisplayName : Name;
                if (string.IsNullOrWhiteSpace(src)) return "S";
                return src.Trim().Substring(0, 1).ToUpperInvariant();
            }
        }

        public string MonogramBg
        {
            get
            {
                if (IsTargetMissing) return FluentTheme.IsDark ? "#3D2B10" : "#FEF3C7";
                string fg;
                return FluentTheme.GetPastelColorForName(DisplayName ?? Name, out fg);
            }
        }

        public string MonogramFg
        {
            get
            {
                if (IsTargetMissing) return FluentTheme.IsDark ? "#FBBF24" : "#B45309";
                string fg;
                FluentTheme.GetPastelColorForName(DisplayName ?? Name, out fg);
                return fg;
            }
        }

        public bool IconLoaded
        {
            get { return _iconLoaded; }
            set { _iconLoaded = value; }
        }

        public ImageSource IconImage
        {
            get { return _iconImage; }
            set
            {
                _iconImage = value;
                OnPropertyChanged("IconImage");
                OnPropertyChanged("HasIcon");
            }
        }

        public bool HasIcon
        {
            get { return _iconImage != null; }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged(string name)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(name));
            }
        }
    }

    public class StartupActionPlan
    {
        public string Action { get; set; }        // "Toggle" or "Delete"
        public string Source { get; set; }
        public string Name { get; set; }
        public string LocationPath { get; set; }
        public bool Enable { get; set; }
        public bool UseRecycleBin { get; set; }
        public bool BackupRegistry { get; set; }
        public string BackupDir { get; set; }
        public string ResultPath { get; set; }
    }

    public class StartupActionResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public string BackupDir { get; set; }
    }

    public class RemnantItem : INotifyPropertyChanged
    {
        private bool _isSelected;

        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged("IsSelected");
                }
            }
        }

        public RemnantKind Kind { get; set; }
        public RemnantRisk Risk { get; set; }
        public string KindLabel { get; set; }
        public string RiskLabel { get; set; }
        public string Path { get; set; }
        public string ValueName { get; set; }
        public string Detail { get; set; }
        public bool RequiresAdmin { get; set; }
        public bool IsWow6432 { get; set; }
        public long SizeBytes { get; set; }
        public int FileCount { get; set; }

        public string DisplayPath
        {
            get
            {
                if (!string.IsNullOrEmpty(ValueName) && (Kind == RemnantKind.RegistryValue || Kind == RemnantKind.StartupEntry))
                {
                    return Path + "  [" + ValueName + "]";
                }
                return Path;
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged(string name)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(name));
            }
        }
    }

    public class CleanupPlanItem
    {
        public string Kind { get; set; }
        public string Path { get; set; }
        public string ValueName { get; set; }
        public bool IsWow6432 { get; set; }
    }

    public class CleanupPlan
    {
        public string AppName { get; set; }
        public bool UseRecycleBin { get; set; }
        public bool BackupRegistry { get; set; }
        public string BackupDir { get; set; }
        public string ResultPath { get; set; }
        public List<CleanupPlanItem> Items { get; set; }
    }

    public class CleanupItemResult
    {
        public string Path { get; set; }
        public string Kind { get; set; }
        public bool Success { get; set; }
        public bool VerifiedGone { get; set; }
        public string Message { get; set; }
    }

    public class CleanupSummary
    {
        public string BackupDir { get; set; }
        public List<CleanupItemResult> Results { get; set; }
        public int SucceededCount { get; set; }
        public int FailedCount { get; set; }
        public bool UserCanceledElevation { get; set; }

        public CleanupSummary()
        {
            Results = new List<CleanupItemResult>();
        }
    }

    public static class FormatHelper
    {
        public static string FormatBytes(long bytes)
        {
            if (bytes <= 0) return "0 B";
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double val = bytes;
            int idx = 0;
            while (val >= 1024 && idx < units.Length - 1)
            {
                val /= 1024.0;
                idx++;
            }
            if (idx == 0) return string.Format("{0} B", bytes);
            return string.Format("{0:0.##} {1}", val, units[idx]);
        }

        public static string FormatKb(long kb)
        {
            if (kb <= 0) return "—";
            return FormatBytes(kb * 1024L);
        }

        public static string FormatInstallDate(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "—";
            string s = raw.Trim();
            if (s.Length == 8)
            {
                int y, m, d;
                if (int.TryParse(s.Substring(0, 4), out y) &&
                    int.TryParse(s.Substring(4, 2), out m) &&
                    int.TryParse(s.Substring(6, 2), out d) &&
                    y >= 1995 && y <= 2100 && m >= 1 && m <= 12 && d >= 1 && d <= 31)
                {
                    return string.Format("{0:D4}-{1:D2}-{2:D2}", y, m, d);
                }
            }
            return s;
        }
    }
}
