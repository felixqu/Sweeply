using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Sweeply
{
    public class MainWindow : Window
    {
        private enum SectionMode
        {
            Apps,
            Startup
        }

        private enum AppFilterMode
        {
            All,
            Desktop,
            Broken,
            StoreApp,
            WindowsInbox
        }

        private enum StartupFilterMode
        {
            All,
            Enabled,
            Disabled,
            Missing,
            ScheduledTasks
        }

        private class StatTile
        {
            public int FilterKey;
            public Border Card;
            public Border AccentTop;
            public TextBlock CountText;
            public TextBlock SubText;
            public string ActiveBorderHex;
            public string ActiveBgHex;
        }

        private SectionMode _section = SectionMode.Apps;
        private AppFilterMode _appFilter = AppFilterMode.All;
        private StartupFilterMode _startupFilter = StartupFilterMode.All;

        private List<InstalledApp> _allApps = new List<InstalledApp>();
        private List<InstalledApp> _filteredApps = new List<InstalledApp>();
        private InstalledApp _selectedApp;

        private List<StartupItem> _allStartups = new List<StartupItem>();
        private List<StartupItem> _filteredStartups = new List<StartupItem>();
        private StartupItem _selectedStartup;
        private bool _suppressStartupToggleEvent;
        private bool _isActionBusy;

        private bool TryBeginBusyAction()
        {
            if (_isActionBusy)
            {
                ShowToast("当前有正在执行的操作，请稍候...", true);
                return false;
            }
            _isActionBusy = true;
            return true;
        }

        private void EndBusyAction()
        {
            _isActionBusy = false;
            if (_loadingBar != null) _loadingBar.Visibility = Visibility.Collapsed;
        }

        private string _searchQuery = string.Empty;
        private int _appSortIndex = 0;
        private int _startupSortIndex = 0;
        private string _lastStatusText = "准备就绪";

        private readonly DispatcherTimer _searchDebounce;
        private readonly DispatcherTimer _toastTimer;
        private CancellationTokenSource _iconLoadCts;
        private CancellationTokenSource _sizeCalcCts;
        private int _loadGeneration;

        // Dynamic UI references
        private ListBox _mainListBox;
        private TextBox _searchBox;
        private Button _clearSearchBtn;
        private ComboBox _sortCombo;
        private TextBlock _listCountText;
        private TextBlock _statusText;
        private ProgressBar _loadingBar;
        private StackPanel _inspectorContent;
        private TextBlock _startupTabBadgeText;
        private Border _startupTabBadgeBorder;
        private Border _actionAlertBar;
        private TextBlock _actionAlertText;
        private Button _actionAlertBtn;
        private Border _toastBorder;
        private TextBlock _toastText;
        private readonly List<StatTile> _statTiles = new List<StatTile>();

        public MainWindow()
        {
            Title = "Sweeply — Windows 应用卸载、深度清理与开机自启管理";
            AppSettingsData cfg = AppSettings.Current;
            Width = cfg.WindowWidth;
            Height = cfg.WindowHeight;
            MinWidth = 980;
            MinHeight = 640;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            if (cfg.IsMaximized) WindowState = WindowState.Maximized;
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");

            _searchDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _searchDebounce.Tick += delegate
            {
                _searchDebounce.Stop();
                ApplyFilterAndSort();
            };

            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2600) };
            _toastTimer.Tick += delegate
            {
                _toastTimer.Stop();
                HideToast();
            };

            FluentTheme.ApplyWindowChrome(this, FluentTheme.Palette.HeaderBg);
            RebuildLayout();

            PreviewKeyDown += OnWindowKeyDown;
            Closing += OnWindowClosing;
            SystemEvents.UserPreferenceChanged += OnSystemUserPreferenceChanged;
            Loaded += async delegate
            {
                await LoadAllDataAsync();
            };
        }

        private void OnSystemUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (FluentTheme.RefreshIfFollowingSystem())
                {
                    FluentTheme.ApplyWindowChrome(this, FluentTheme.Palette.HeaderBg);
                    RebuildLayout();
                    RefreshVisibleDataBindings();
                }
            }));
        }

        private void SaveCurrentWindowGeometry()
        {
            double w = Width;
            double h = Height;
            bool isMax = (WindowState == WindowState.Maximized);
            if (isMax && RestoreBounds.Width >= 900 && RestoreBounds.Height >= 580)
            {
                w = RestoreBounds.Width;
                h = RestoreBounds.Height;
            }
            AppSettings.SaveWindowGeometry(w, h, isMax);
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            SystemEvents.UserPreferenceChanged -= OnSystemUserPreferenceChanged;
            CancelBackgroundWorkers();
            SaveCurrentWindowGeometry();
        }

        private void CancelBackgroundWorkers()
        {
            if (_iconLoadCts != null)
            {
                try { _iconLoadCts.Cancel(); _iconLoadCts.Dispose(); } catch { }
                _iconLoadCts = null;
            }
            if (_sizeCalcCts != null)
            {
                try { _sizeCalcCts.Cancel(); _sizeCalcCts.Dispose(); } catch { }
                _sizeCalcCts = null;
            }
        }

        private async void OnWindowKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (_searchBox != null)
                {
                    _searchBox.Focus();
                    _searchBox.SelectAll();
                    e.Handled = true;
                }
            }
            else if (e.Key == Key.F5)
            {
                e.Handled = true;
                if (_isActionBusy)
                {
                    ShowToast("当前有正在执行的操作，完成后将自动刷新", true);
                    return;
                }
                await LoadAllDataAsync();
            }
            else if (e.Key == Key.Escape && _searchBox != null && !string.IsNullOrEmpty(_searchBox.Text))
            {
                _searchBox.Text = string.Empty;
                e.Handled = true;
            }
        }

        private void ShowToast(string message, bool isWarning = false)
        {
            if (_toastBorder == null || _toastText == null) return;
            ThemePalette p = FluentTheme.Palette;
            _toastBorder.Background = UiFactory.Brush(isWarning ? p.AmberSoftBg : p.SurfaceBg);
            _toastBorder.BorderBrush = UiFactory.Brush(isWarning ? p.AmberBorder : p.SelectedBorder);
            _toastText.Foreground = UiFactory.Brush(isWarning ? p.AmberSoftFg : p.TextPrimary);
            _toastText.Text = message;

            _toastBorder.Visibility = Visibility.Visible;
            DoubleAnimation fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160));
            _toastBorder.BeginAnimation(UIElement.OpacityProperty, fadeIn);

            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private void HideToast()
        {
            if (_toastBorder == null || _toastBorder.Visibility != Visibility.Visible) return;
            DoubleAnimation fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(220));
            fadeOut.Completed += delegate
            {
                if (_toastBorder != null && _toastBorder.Opacity <= 0.05)
                {
                    _toastBorder.Visibility = Visibility.Collapsed;
                }
            };
            _toastBorder.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        private void RebuildLayout()
        {
            ThemePalette p = FluentTheme.Palette;
            Background = UiFactory.Brush(p.CanvasBg);
            _statTiles.Clear();

            Grid outerOverlayHost = new Grid();

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Stat Filter Tiles
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Split workspace
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

            // ===== Row 0: Seamless Header =====
            Border header = new Border
            {
                Background = UiFactory.Brush(p.HeaderBg),
                BorderBrush = UiFactory.Brush(p.Border),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(22, 11, 22, 13)
            };
            DockPanel headerDock = new DockPanel();

            StackPanel leftGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            leftGroup.Children.Add(new Border { Margin = new Thickness(0, 0, 12, 0), Child = FluentTheme.CreateBrandLogo(36) });

            StackPanel titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 22, 0) };
            StackPanel nameRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            nameRow.Children.Add(new TextBlock
            {
                Text = "Sweeply",
                FontSize = 18.5,
                FontWeight = FontWeights.Bold,
                Foreground = UiFactory.Brush(p.TextPrimary)
            });
            Border verPill = UiFactory.CreatePill("v1.5", p.AccentSoftBg, p.AccentSoftFg);
            verPill.Margin = new Thickness(7, 1, 0, 0);
            verPill.Cursor = Cursors.Hand;
            verPill.ToolTip = "关于 Sweeply";
            verPill.MouseLeftButtonUp += delegate { OpenAboutDialog(); };
            nameRow.Children.Add(verPill);
            titleStack.Children.Add(nameRow);
            titleStack.Children.Add(new TextBlock
            {
                Text = "轻扫卸载 · 深度残留清理 · 开机自启",
                FontSize = 11,
                Foreground = UiFactory.Brush(p.TextMuted),
                Margin = new Thickness(0, 1, 0, 0)
            });
            leftGroup.Children.Add(titleStack);

            Border segHost = new Border
            {
                Background = UiFactory.Brush(p.SegmentedBg),
                BorderBrush = UiFactory.Brush(p.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(3),
                VerticalAlignment = VerticalAlignment.Center
            };
            StackPanel segRow = new StackPanel { Orientation = Orientation.Horizontal };
            segRow.Children.Add(CreateSectionTab(SectionMode.Apps, FluentTheme.IconApps, "应用卸载"));
            segRow.Children.Add(CreateSectionTab(SectionMode.Startup, FluentTheme.IconPower, "开机自启"));
            segHost.Child = segRow;
            leftGroup.Children.Add(segHost);

            DockPanel.SetDock(leftGroup, Dock.Left);
            headerDock.Children.Add(leftGroup);

            StackPanel topActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };

            bool aiReady = AppSettings.Current.IsAiConfigured();
            Button btnAiCfg = UiFactory.CreateIconButton(
                FluentTheme.IconSparkle,
                aiReady ? "AI 已配置" : "AI 配置",
                aiReady ? p.AccentSoftBg : p.SecondaryBtnBg,
                aiReady ? p.AccentSoftFg : p.SecondaryBtnFg,
                aiReady ? p.SelectedBorder : p.SecondaryBtnBorder,
                aiReady ? p.AccentSoftFg : p.SecondaryIconFg);
            btnAiCfg.Margin = new Thickness(0, 0, 9, 0);
            btnAiCfg.Click += delegate { OpenAiSettingsDialog(); };
            topActions.Children.Add(btnAiCfg);

            string themeIcon = FluentTheme.IconSystem;
            string themeLabel = "跟随系统 ▾";
            string themeIconColor = p.SecondaryIconFg;
            if (FluentTheme.CurrentMode == ThemePreference.Light)
            {
                themeIcon = FluentTheme.IconSun;
                themeLabel = "浅色模式 ▾";
                themeIconColor = "#D97706";
            }
            else if (FluentTheme.CurrentMode == ThemePreference.Dark)
            {
                themeIcon = FluentTheme.IconMoon;
                themeLabel = "夜间模式 ▾";
                themeIconColor = "#60A5FA";
            }

            Button btnTheme = UiFactory.CreateIconButton(
                themeIcon,
                themeLabel,
                p.SecondaryBtnBg,
                p.SecondaryBtnFg,
                p.SecondaryBtnBorder,
                themeIconColor);
            btnTheme.Margin = new Thickness(0, 0, 9, 0);
            btnTheme.Click += delegate
            {
                ContextMenu menu = BuildThemeMenu();
                menu.PlacementTarget = btnTheme;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                menu.IsOpen = true;
            };
            topActions.Children.Add(btnTheme);

            if (CleanupEngine.IsCurrentProcessAdmin())
            {
                Border adminBadge = UiFactory.CreateIconPill(FluentTheme.IconShield, "管理员", p.GreenSoftBg, p.GreenSoftFg);
                adminBadge.Margin = new Thickness(0, 0, 9, 0);
                topActions.Children.Add(adminBadge);
            }
            else
            {
                Button btnAdmin = UiFactory.CreateIconButton(FluentTheme.IconShield, "管理员重启", p.SecondaryBtnBg, p.SecondaryBtnFg, p.SecondaryBtnBorder, p.SecondaryIconFg);
                btnAdmin.Margin = new Thickness(0, 0, 9, 0);
                btnAdmin.Click += delegate
                {
                    SaveCurrentWindowGeometry();
                    if (CleanupEngine.RestartAsAdmin())
                    {
                        Application.Current.Shutdown();
                    }
                };
                topActions.Children.Add(btnAdmin);
            }

            Button btnBackupDir = UiFactory.CreateIconButton(FluentTheme.IconFolder, "备份目录", p.SecondaryBtnBg, p.SecondaryBtnFg, p.SecondaryBtnBorder, p.SecondaryIconFg);
            btnBackupDir.Margin = new Thickness(0, 0, 9, 0);
            btnBackupDir.Click += delegate
            {
                try
                {
                    Directory.CreateDirectory(CleanupEngine.BackupRootDir);
                    Process.Start("explorer.exe", CleanupEngine.BackupRootDir);
                }
                catch { }
            };
            topActions.Children.Add(btnBackupDir);

            Button btnRefresh = UiFactory.CreateIconButton(FluentTheme.IconRefresh, "刷新 (F5)", p.Accent, "#FFFFFF", p.Accent, "#FFFFFF");
            btnRefresh.Margin = new Thickness(0, 0, 9, 0);
            btnRefresh.Click += async delegate
            {
                if (_isActionBusy)
                {
                    ShowToast("当前有正在执行的操作，完成后将自动刷新", true);
                    return;
                }
                await LoadAllDataAsync();
            };
            topActions.Children.Add(btnRefresh);

            Button btnAbout = UiFactory.CreateIconButton(FluentTheme.IconInfo, "关于", p.SecondaryBtnBg, p.SecondaryBtnFg, p.SecondaryBtnBorder, p.SecondaryIconFg);
            btnAbout.Click += delegate { OpenAboutDialog(); };
            topActions.Children.Add(btnAbout);

            headerDock.Children.Add(topActions);
            header.Child = headerDock;
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // ===== Row 1: 5 Interactive KPI Filter Cards =====
            Grid kpiGrid = new Grid { Margin = new Thickness(22, 16, 22, 12) };
            for (int c = 0; c < 5; c++)
            {
                kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (c < 4) kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            }

            if (_section == SectionMode.Apps)
            {
                AddStatTile(kpiGrid, 0, (int)AppFilterMode.All, "全部应用", "已安装总览", p.Accent, p.AccentSoftBg);
                AddStatTile(kpiGrid, 2, (int)AppFilterMode.Desktop, "桌面应用", "Win32 / MSI", p.Accent, p.AccentSoftBg);
                AddStatTile(kpiGrid, 4, (int)AppFilterMode.Broken, "失效残留", "系统洁净", p.AmberBg, p.AmberSoftBg);
                AddStatTile(kpiGrid, 6, (int)AppFilterMode.StoreApp, "Store 应用", "Microsoft Store", p.TealDot, p.TealSoftBg);
                AddStatTile(kpiGrid, 8, (int)AppFilterMode.WindowsInbox, "Windows 自带", "内置预装组件", p.PurpleDot, p.PurpleSoftBg);
            }
            else
            {
                AddStatTile(kpiGrid, 0, (int)StartupFilterMode.All, "全部自启项", "注册表 + 目录 + 任务", p.Accent, p.AccentSoftBg);
                AddStatTile(kpiGrid, 2, (int)StartupFilterMode.Enabled, "已启用", "自动运行中", p.GreenDot, p.GreenSoftBg);
                AddStatTile(kpiGrid, 4, (int)StartupFilterMode.Disabled, "已禁用", "与系统原生同步", p.NeutralDot, p.NeutralPillBg);
                AddStatTile(kpiGrid, 6, (int)StartupFilterMode.Missing, "目标丢失", "无失效自启项", p.AmberBg, p.AmberSoftBg);
                AddStatTile(kpiGrid, 8, (int)StartupFilterMode.ScheduledTasks, "计划任务", "任务计划程序", p.PurpleDot, p.PurpleSoftBg);
            }

            Grid.SetRow(kpiGrid, 1);
            root.Children.Add(kpiGrid);

            // ===== Row 2: Main Split Workspace =====
            Grid mainGrid = new Grid { Margin = new Thickness(22, 0, 22, 14) };
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.68, GridUnitType.Star) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star), MinWidth = 365 });

            // Left Card
            Border listCard = UiFactory.CreateCard();
            Grid listLayout = new Grid();
            listLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Search & Sort
            listLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Contextual Action Bar (dead startup cleanup / broken jump)
            listLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Column headers
            listLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // List

            // Search & Sort Header
            Border searchHeader = new Border
            {
                Padding = new Thickness(14, 11, 14, 11),
                BorderBrush = UiFactory.Brush(p.SubtleBorder),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            DockPanel searchDock = new DockPanel();

            StackPanel rightControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _listCountText = new TextBlock
            {
                Text = "0 项",
                FontSize = 11.5,
                Foreground = UiFactory.Brush(p.TextHint),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
            rightControls.Children.Add(_listCountText);

            _sortCombo = new ComboBox
            {
                Width = 144,
                Height = 32,
                VerticalContentAlignment = VerticalAlignment.Center,
                FontSize = 12
            };
            if (_section == SectionMode.Apps)
            {
                _sortCombo.Items.Add("失效残留优先");
                _sortCombo.Items.Add("名称 A - Z");
                _sortCombo.Items.Add("体积从大到小");
                _sortCombo.Items.Add("安装日期最新");
                _sortCombo.SelectedIndex = _appSortIndex;
                _sortCombo.SelectionChanged += delegate
                {
                    _appSortIndex = _sortCombo.SelectedIndex;
                    ApplyFilterAndSort();
                };
            }
            else
            {
                _sortCombo.Items.Add("异常与重复优先");
                _sortCombo.Items.Add("名称 A - Z");
                _sortCombo.Items.Add("已启用优先");
                _sortCombo.Items.Add("按来源分组");
                _sortCombo.SelectedIndex = _startupSortIndex;
                _sortCombo.SelectionChanged += delegate
                {
                    _startupSortIndex = _sortCombo.SelectedIndex;
                    ApplyFilterAndSort();
                };
            }
            rightControls.Children.Add(_sortCombo);
            DockPanel.SetDock(rightControls, Dock.Right);
            searchDock.Children.Add(rightControls);

            // Fluent Search Input
            Border searchBorder = new Border
            {
                Background = UiFactory.Brush(p.InputBg),
                BorderBrush = UiFactory.Brush(p.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7.5),
                Height = 34,
                Margin = new Thickness(0, 0, 12, 0)
            };
            Grid sg = new Grid();
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border magWrap = new Border
            {
                Margin = new Thickness(10, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = FluentTheme.CreateVectorIcon(FluentTheme.IconSearch, p.TextHint, 14, 1.8)
            };
            Grid.SetColumn(magWrap, 0);
            sg.Children.Add(magWrap);

            TextBlock searchHint = new TextBlock
            {
                Text = _section == SectionMode.Apps
                    ? "搜索应用名称、发布者、包名或路径 (Ctrl+F)..."
                    : "搜索自启项、计划任务、触发方式或路径 (Ctrl+F)...",
                Foreground = UiFactory.Brush(p.TextHint),
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 0, 0),
                IsHitTestVisible = false,
                Visibility = string.IsNullOrEmpty(_searchQuery) ? Visibility.Visible : Visibility.Collapsed
            };
            Grid.SetColumn(searchHint, 1);
            sg.Children.Add(searchHint);

            _searchBox = new TextBox
            {
                Text = _searchQuery,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                VerticalContentAlignment = VerticalAlignment.Center,
                FontSize = 12.5,
                Foreground = UiFactory.Brush(p.TextPrimary),
                CaretBrush = UiFactory.Brush(p.Accent)
            };
            _searchBox.GotFocus += delegate
            {
                searchBorder.Background = UiFactory.Brush(p.InputFocusBg);
                searchBorder.BorderBrush = UiFactory.Brush(p.Accent);
            };
            _searchBox.LostFocus += delegate
            {
                searchBorder.Background = UiFactory.Brush(p.InputBg);
                searchBorder.BorderBrush = UiFactory.Brush(p.Border);
            };
            _searchBox.TextChanged += delegate
            {
                _searchQuery = _searchBox.Text ?? string.Empty;
                bool empty = string.IsNullOrEmpty(_searchQuery);
                searchHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                _clearSearchBtn.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
                _searchDebounce.Stop();
                _searchDebounce.Start();
            };
            Grid.SetColumn(_searchBox, 1);
            sg.Children.Add(_searchBox);

            _clearSearchBtn = new Button
            {
                Content = "×",
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = UiFactory.Brush(p.TextHint),
                FontSize = 15,
                Padding = new Thickness(8, 0, 10, 2),
                Cursor = Cursors.Hand,
                Visibility = string.IsNullOrEmpty(_searchQuery) ? Visibility.Collapsed : Visibility.Visible
            };
            _clearSearchBtn.Click += delegate { _searchBox.Text = string.Empty; _searchBox.Focus(); };
            Grid.SetColumn(_clearSearchBtn, 2);
            sg.Children.Add(_clearSearchBtn);

            searchBorder.Child = sg;
            searchDock.Children.Add(searchBorder);
            searchHeader.Child = searchDock;
            Grid.SetRow(searchHeader, 0);
            listLayout.Children.Add(searchHeader);

            // Contextual Alert Strip (e.g., One-Click Clean Missing Startup Items)
            _actionAlertBar = new Border
            {
                Background = UiFactory.Brush(p.AmberSoftBg),
                BorderBrush = UiFactory.Brush(p.AmberBorder),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(14, 8, 14, 8),
                Visibility = Visibility.Collapsed
            };
            DockPanel alertDock = new DockPanel();
            _actionAlertBtn = UiFactory.CreateIconButton(FluentTheme.IconSparkle, "一键清理", p.AmberBg, "#FFFFFF", p.AmberBg, "#FFFFFF");
            _actionAlertBtn.Padding = new Thickness(11, 5, 11, 5);
            _actionAlertBtn.FontSize = 11.5;
            _actionAlertBtn.Click += OnActionAlertButtonClick;
            DockPanel.SetDock(_actionAlertBtn, Dock.Right);
            alertDock.Children.Add(_actionAlertBtn);

            StackPanel alertLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            alertLeft.Children.Add(FluentTheme.CreateVectorIcon(FluentTheme.IconWarning, p.AmberSoftFg, 14, 1.9));
            _actionAlertText = new TextBlock
            {
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Foreground = UiFactory.Brush(p.AmberSoftFg),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            alertLeft.Children.Add(_actionAlertText);
            alertDock.Children.Add(alertLeft);
            _actionAlertBar.Child = alertDock;
            Grid.SetRow(_actionAlertBar, 1);
            listLayout.Children.Add(_actionAlertBar);

            // Column Header Strip
            Border colHeader = new Border
            {
                Background = UiFactory.Brush(p.ColumnHeaderBg),
                BorderBrush = UiFactory.Brush(p.SubtleBorder),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(20, 7, 22, 7)
            };
            Grid chGrid = new Grid();
            if (_section == SectionMode.Apps)
            {
                chGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                chGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
                chGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
                chGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
                chGrid.Children.Add(MakeColLabel("应用名称", HorizontalAlignment.Left, 0));
                chGrid.Children.Add(MakeColLabel("类型", HorizontalAlignment.Center, 1));
                chGrid.Children.Add(MakeColLabel("安装日期", HorizontalAlignment.Right, 2));
                chGrid.Children.Add(MakeColLabel("大小", HorizontalAlignment.Right, 3));
            }
            else
            {
                chGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                chGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
                chGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });
                chGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
                chGrid.Children.Add(MakeColLabel("自启项目", HorizontalAlignment.Left, 0));
                chGrid.Children.Add(MakeColLabel("位置来源", HorizontalAlignment.Center, 1));
                chGrid.Children.Add(MakeColLabel("状态", HorizontalAlignment.Center, 2));
                chGrid.Children.Add(MakeColLabel("开关", HorizontalAlignment.Right, 3));
            }
            colHeader.Child = chGrid;
            Grid.SetRow(colHeader, 2);
            listLayout.Children.Add(colHeader);

            // Main Virtualized ListBox
            _mainListBox = new ListBox
            {
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Padding = new Thickness(4, 6, 4, 6),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                ItemTemplate = _section == SectionMode.Apps ? BuildAppItemTemplate() : BuildStartupItemTemplate()
            };
            object itemStyle = Application.Current != null ? Application.Current.TryFindResource("AppListItemStyle") : null;
            if (itemStyle is Style)
            {
                _mainListBox.ItemContainerStyle = (Style)itemStyle;
            }
            VirtualizingStackPanel.SetIsVirtualizing(_mainListBox, true);
            VirtualizingStackPanel.SetVirtualizationMode(_mainListBox, VirtualizationMode.Recycling);
            ScrollViewer.SetHorizontalScrollBarVisibility(_mainListBox, ScrollBarVisibility.Disabled);

            _mainListBox.SelectionChanged += delegate
            {
                if (_section == SectionMode.Apps)
                {
                    _selectedApp = _mainListBox.SelectedItem as InstalledApp;
                }
                else
                {
                    _selectedStartup = _mainListBox.SelectedItem as StartupItem;
                }
                RenderInspector();
            };

            if (_section == SectionMode.Apps)
            {
                _mainListBox.MouseDoubleClick += async delegate
                {
                    if (_selectedApp != null && _selectedApp.IsBroken) await ScanAndCleanRemnantsAsync(_selectedApp);
                };
                _mainListBox.ContextMenu = BuildAppContextMenu();
            }
            else
            {
                _mainListBox.AddHandler(Button.ClickEvent, new RoutedEventHandler(OnStartupRowToggleClicked));
                _mainListBox.ContextMenu = BuildStartupContextMenu();
            }

            Grid.SetRow(_mainListBox, 3);
            listLayout.Children.Add(_mainListBox);
            listCard.Child = listLayout;
            Grid.SetColumn(listCard, 0);
            mainGrid.Children.Add(listCard);

            // Right Card: Inspector
            Border inspectorCard = UiFactory.CreateCard();
            ScrollViewer inspectorScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _inspectorContent = new StackPanel();
            inspectorScroll.Content = _inspectorContent;
            inspectorCard.Child = inspectorScroll;
            Grid.SetColumn(inspectorCard, 2);
            mainGrid.Children.Add(inspectorCard);

            Grid.SetRow(mainGrid, 2);
            root.Children.Add(mainGrid);

            // ===== Row 3: Minimal Status Footer =====
            Border footer = new Border
            {
                Background = UiFactory.Brush(p.HeaderBg),
                BorderBrush = UiFactory.Brush(p.Border),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(22, 8, 22, 8)
            };
            DockPanel footerDock = new DockPanel();
            _loadingBar = new ProgressBar
            {
                Width = 140,
                Height = 4,
                IsIndeterminate = true,
                Visibility = Visibility.Collapsed,
                Foreground = UiFactory.Brush(p.Accent),
                Background = UiFactory.Brush(p.Border),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(_loadingBar, Dock.Right);
            footerDock.Children.Add(_loadingBar);

            _statusText = new TextBlock
            {
                Text = _lastStatusText,
                FontSize = 11.5,
                Foreground = UiFactory.Brush(p.TextMuted),
                VerticalAlignment = VerticalAlignment.Center
            };
            footerDock.Children.Add(_statusText);
            footer.Child = footerDock;
            Grid.SetRow(footer, 3);
            root.Children.Add(footer);

            outerOverlayHost.Children.Add(root);

            // Floating Fluent Toast Notification (bottom-right)
            _toastText = new TextBlock
            {
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = UiFactory.Brush(p.TextPrimary),
                VerticalAlignment = VerticalAlignment.Center
            };
            _toastBorder = new Border
            {
                Background = UiFactory.Brush(p.SurfaceBg),
                BorderBrush = UiFactory.Brush(p.SelectedBorder),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(15, 9, 15, 9),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 26, 46),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                Effect = FluentTheme.SubtleCardShadow(),
                Child = _toastText
            };
            outerOverlayHost.Children.Add(_toastBorder);

            Content = outerOverlayHost;
            UpdateStatTileVisuals();
            UpdateActionAlertBar();
            RenderInspector();
        }

        private async void OnActionAlertButtonClick(object sender, RoutedEventArgs e)
        {
            if (_section == SectionMode.Apps)
            {
                _appFilter = AppFilterMode.Broken;
                UpdateStatTileVisuals();
                ApplyFilterAndSort();
                return;
            }

            if (_isActionBusy)
            {
                ShowToast("当前有正在执行的操作，请稍候...", true);
                return;
            }

            List<StartupItem> missing = _allStartups.Where(delegate(StartupItem s) { return s.IsTargetMissing; }).ToList();
            if (missing.Count == 0) return;

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("确定要一键清理全部 {0} 个目标已丢失的失效自启项吗？\n\n", missing.Count);
            for (int i = 0; i < missing.Count && i < 8; i++)
            {
                sb.AppendFormat("• {0}（{1}）\n", missing[i].DisplayName, missing[i].SourceLabel);
            }
            if (missing.Count > 8) sb.AppendFormat("… 以及其余 {0} 项\n", missing.Count - 8);
            sb.Append("\n删除前将自动备份 .reg / .xml 文件，且仅弹出一次管理员 UAC 确认。");

            if (MessageBox.Show(this, sb.ToString(), "一键清理失效自启项", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            if (!TryBeginBusyAction()) return;
            try
            {
                _loadingBar.Visibility = Visibility.Visible;
                SetStatus(string.Format("正在批量备份并清理 {0} 个失效自启项...", missing.Count));

                CleanupSummary summary = await Task.Run(delegate
                {
                    return StartupManager.DeleteStartupItemsBatch(missing, true, true);
                });

                _loadingBar.Visibility = Visibility.Collapsed;
                if (summary.SucceededCount > 0)
                {
                    await LoadAllDataAsync();
                    ShowToast(string.Format("已清理并验证 {0} 个失效自启项（失败 {1} 项）", summary.SucceededCount, summary.FailedCount), summary.FailedCount > 0);
                }
                else if (summary.UserCanceledElevation)
                {
                    ShowToast("已取消管理员授权", true);
                }
                else
                {
                    ShowToast("清理未成功，请检查权限或重试", true);
                }
            }
            finally
            {
                EndBusyAction();
            }
        }

        private void UpdateActionAlertBar()
        {
            if (_actionAlertBar == null) return;

            if (_section == SectionMode.Apps)
            {
                int broken = _allApps.Count(delegate(InstalledApp a) { return a.IsBroken; });
                if (broken > 0 && _appFilter != AppFilterMode.Broken)
                {
                    _actionAlertText.Text = string.Format("检测到 {0} 个找不到卸载程序或目录为空的失效残留应用", broken);
                    UiFactory.SetIconButtonLabel(_actionAlertBtn, "立即查看");
                    _actionAlertBar.Visibility = Visibility.Visible;
                }
                else
                {
                    _actionAlertBar.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                int missing = _allStartups.Count(delegate(StartupItem s) { return s.IsTargetMissing; });
                if (missing > 0)
                {
                    _actionAlertText.Text = string.Format("检测到 {0} 个目标文件已丢失的失效自启 / 计划任务项", missing);
                    UiFactory.SetIconButtonLabel(_actionAlertBtn, string.Format("一键清理 ({0})", missing));
                    _actionAlertBar.Visibility = Visibility.Visible;
                }
                else
                {
                    _actionAlertBar.Visibility = Visibility.Collapsed;
                }
            }
        }

        private Border CreateSectionTab(SectionMode mode, string iconPath, string label)
        {
            ThemePalette p = FluentTheme.Palette;
            bool active = (_section == mode);

            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(FluentTheme.CreateVectorIcon(iconPath, active ? p.AccentSoftFg : p.TextMuted, 13.5, 1.8));
            sp.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 12.5,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium,
                Foreground = UiFactory.Brush(active ? p.TextPrimary : p.TextMuted),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });

            if (mode == SectionMode.Startup)
            {
                int enCount = _allStartups.Count(delegate(StartupItem s) { return s.IsEnabled; });
                _startupTabBadgeText = new TextBlock
                {
                    Text = enCount.ToString(),
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = UiFactory.Brush(active ? p.AccentSoftFg : p.TextMuted)
                };
                _startupTabBadgeBorder = new Border
                {
                    Background = UiFactory.Brush(active ? p.AccentSoftBg : p.NeutralPillBg),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(5, 1, 5, 1),
                    Margin = new Thickness(6, 0, 0, 0),
                    Visibility = _allStartups.Count > 0 ? Visibility.Visible : Visibility.Collapsed,
                    Child = _startupTabBadgeText
                };
                sp.Children.Add(_startupTabBadgeBorder);
            }

            Border tab = new Border
            {
                Background = active ? UiFactory.Brush(p.SegmentedActiveBg) : Brushes.Transparent,
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12, 6, 12, 6),
                Cursor = Cursors.Hand,
                Child = sp
            };
            if (active) tab.Effect = FluentTheme.SubtleCardShadow();

            tab.MouseLeftButtonUp += delegate
            {
                if (_section != mode)
                {
                    _section = mode;
                    _searchQuery = string.Empty;
                    RebuildLayout();
                    RefreshVisibleDataBindings();
                }
            };
            return tab;
        }

        private TextBlock MakeColLabel(string text, HorizontalAlignment align, int col)
        {
            TextBlock tb = new TextBlock
            {
                Text = text,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiFactory.Brush(FluentTheme.Palette.TextHint),
                HorizontalAlignment = align
            };
            Grid.SetColumn(tb, col);
            return tb;
        }

        private void AddStatTile(Grid grid, int col, int filterKey, string title, string sub, string accentHex, string activeBgHex)
        {
            ThemePalette p = FluentTheme.Palette;

            Border accentTop = new Border
            {
                Height = 3,
                CornerRadius = new CornerRadius(10, 10, 0, 0),
                Background = UiFactory.Brush(accentHex),
                Visibility = Visibility.Collapsed
            };

            TextBlock countTb = new TextBlock
            {
                Text = "—",
                FontSize = 21,
                FontWeight = FontWeights.Bold,
                Foreground = UiFactory.Brush(p.TextPrimary)
            };
            TextBlock titleTb = new TextBlock
            {
                Text = title,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiFactory.Brush(p.TextSecondary),
                Margin = new Thickness(0, 2, 0, 0)
            };
            TextBlock subTb = new TextBlock
            {
                Text = sub,
                FontSize = 10.5,
                Foreground = UiFactory.Brush(p.TextHint),
                Margin = new Thickness(0, 1, 0, 0)
            };

            StackPanel body = new StackPanel { Margin = new Thickness(14, 10, 14, 11) };
            body.Children.Add(countTb);
            body.Children.Add(titleTb);
            body.Children.Add(subTb);

            StackPanel outer = new StackPanel();
            outer.Children.Add(accentTop);
            outer.Children.Add(body);

            Border card = new Border
            {
                Background = UiFactory.Brush(p.SurfaceBg),
                BorderBrush = UiFactory.Brush(p.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Cursor = Cursors.Hand,
                Effect = FluentTheme.SubtleCardShadow(),
                Child = outer
            };

            StatTile tile = new StatTile
            {
                FilterKey = filterKey,
                Card = card,
                AccentTop = accentTop,
                CountText = countTb,
                SubText = subTb,
                ActiveBorderHex = accentHex,
                ActiveBgHex = activeBgHex
            };
            _statTiles.Add(tile);

            card.MouseLeftButtonUp += delegate
            {
                if (_section == SectionMode.Apps) _appFilter = (AppFilterMode)filterKey;
                else _startupFilter = (StartupFilterMode)filterKey;
                UpdateStatTileVisuals();
                UpdateActionAlertBar();
                ApplyFilterAndSort();
            };
            card.MouseEnter += delegate
            {
                int activeKey = _section == SectionMode.Apps ? (int)_appFilter : (int)_startupFilter;
                if (activeKey != filterKey) card.BorderBrush = UiFactory.Brush(p.SecondaryBtnBorder);
            };
            card.MouseLeave += delegate { UpdateStatTileVisuals(); };

            Grid.SetColumn(card, col);
            grid.Children.Add(card);
        }

        private void UpdateStatTileCounts()
        {
            if (_section == SectionMode.Apps)
            {
                SetTileCount((int)AppFilterMode.All, _allApps.Count);
                SetTileCount((int)AppFilterMode.Desktop, _allApps.Count(delegate(InstalledApp a) { return a.Category == AppCategory.Desktop; }));
                SetTileCount((int)AppFilterMode.Broken, _allApps.Count(delegate(InstalledApp a) { return a.Category == AppCategory.Broken; }));
                SetTileCount((int)AppFilterMode.StoreApp, _allApps.Count(delegate(InstalledApp a) { return a.Category == AppCategory.StoreApp; }));
                SetTileCount((int)AppFilterMode.WindowsInbox, _allApps.Count(delegate(InstalledApp a) { return a.Category == AppCategory.WindowsInbox; }));
            }
            else
            {
                SetTileCount((int)StartupFilterMode.All, _allStartups.Count);
                SetTileCount((int)StartupFilterMode.Enabled, _allStartups.Count(delegate(StartupItem s) { return s.IsEnabled; }));
                SetTileCount((int)StartupFilterMode.Disabled, _allStartups.Count(delegate(StartupItem s) { return !s.IsEnabled; }));
                SetTileCount((int)StartupFilterMode.Missing, _allStartups.Count(delegate(StartupItem s) { return s.IsTargetMissing; }));
                SetTileCount((int)StartupFilterMode.ScheduledTasks, _allStartups.Count(delegate(StartupItem s) { return s.Source == StartupSource.ScheduledTask; }));
            }
        }

        private void SetTileCount(int filterKey, int count)
        {
            for (int i = 0; i < _statTiles.Count; i++)
            {
                if (_statTiles[i].FilterKey == filterKey)
                {
                    _statTiles[i].CountText.Text = count.ToString();
                    break;
                }
            }
        }

        private void UpdateStatTileVisuals()
        {
            ThemePalette p = FluentTheme.Palette;
            int activeKey = _section == SectionMode.Apps ? (int)_appFilter : (int)_startupFilter;
            bool hasAlert = _section == SectionMode.Apps
                ? _allApps.Any(delegate(InstalledApp a) { return a.IsBroken; })
                : _allStartups.Any(delegate(StartupItem s) { return s.IsTargetMissing; });
            int alertKey = _section == SectionMode.Apps ? (int)AppFilterMode.Broken : (int)StartupFilterMode.Missing;

            for (int i = 0; i < _statTiles.Count; i++)
            {
                StatTile t = _statTiles[i];
                bool active = (t.FilterKey == activeKey);
                bool isAlertTile = (t.FilterKey == alertKey);

                if (isAlertTile)
                {
                    if (hasAlert)
                    {
                        t.CountText.Foreground = UiFactory.Brush(p.AmberSoftFg);
                        t.SubText.Text = _section == SectionMode.Apps ? "发现可清理僵尸项" : "发现失效自启项";
                        t.SubText.Foreground = UiFactory.Brush(p.AmberSoftFg);
                    }
                    else
                    {
                        t.CountText.Foreground = UiFactory.Brush(p.GreenSoftFg);
                        t.SubText.Text = _section == SectionMode.Apps ? "系统洁净无残留" : "无失效自启项";
                        t.SubText.Foreground = UiFactory.Brush(p.GreenSoftFg);
                    }
                }

                if (active)
                {
                    t.Card.Background = UiFactory.Brush(t.ActiveBgHex);
                    t.Card.BorderBrush = UiFactory.Brush(t.ActiveBorderHex);
                    t.AccentTop.Visibility = Visibility.Visible;
                }
                else
                {
                    t.Card.Background = (isAlertTile && hasAlert) ? UiFactory.Brush(p.AmberSoftBg) : UiFactory.Brush(p.SurfaceBg);
                    t.Card.BorderBrush = (isAlertTile && hasAlert) ? UiFactory.Brush(p.AmberBorder) : UiFactory.Brush(p.Border);
                    t.AccentTop.Visibility = Visibility.Collapsed;
                }
            }
        }

        private ContextMenu BuildThemeMenu()
        {
            ContextMenu cm = new ContextMenu();
            cm.Items.Add(CreateThemeMenuItem(ThemePreference.Light, "浅色模式", "已切换至浅色模式"));
            cm.Items.Add(CreateThemeMenuItem(ThemePreference.Dark, "夜间模式", "已切换至夜间模式"));
            cm.Items.Add(CreateThemeMenuItem(ThemePreference.System, "跟随系统", "已设为跟随 Windows 系统主题"));
            return cm;
        }

        private MenuItem CreateThemeMenuItem(ThemePreference mode, string label, string toastMsg)
        {
            bool active = (FluentTheme.CurrentMode == mode);
            MenuItem mi = new MenuItem { Header = (active ? "✓  " : "     ") + label };
            mi.Click += delegate
            {
                FluentTheme.SetThemeMode(mode, true);
                FluentTheme.ApplyWindowChrome(this, FluentTheme.Palette.HeaderBg);
                RebuildLayout();
                RefreshVisibleDataBindings();
                ShowToast(toastMsg);
            };
            return mi;
        }

        private ContextMenu BuildAppContextMenu()
        {
            ContextMenu cm = new ContextMenu();
            MenuItem miUninst = new MenuItem { Header = "卸载并深度扫描残留" };
            miUninst.Click += async delegate
            {
                if (_selectedApp == null) return;
                if (_selectedApp.IsAppx)
                {
                    if (!_selectedApp.IsSystemProtected) await UninstallAppxFlowAsync(_selectedApp, false, false);
                }
                else if (_selectedApp.IsBroken) await ScanAndCleanRemnantsAsync(_selectedApp);
                else await UninstallDesktopFlowAsync(_selectedApp);
            };
            MenuItem miScan = new MenuItem { Header = "仅深度扫描残留项" };
            miScan.Click += async delegate { if (_selectedApp != null) await ScanAndCleanRemnantsAsync(_selectedApp); };
            MenuItem miAi = new MenuItem { Header = "AI 智能分析（用途与卸载建议）" };
            miAi.Click += delegate { if (_selectedApp != null) TriggerAiAnalysisForSelectedApp(false); };
            MenuItem miOpenDir = new MenuItem { Header = "在资源管理器打开安装目录" };
            miOpenDir.Click += delegate
            {
                if (_selectedApp != null && !string.IsNullOrWhiteSpace(_selectedApp.PrimaryLocation) && Directory.Exists(_selectedApp.PrimaryLocation))
                {
                    try { Process.Start("explorer.exe", "\"" + _selectedApp.PrimaryLocation + "\""); } catch { }
                }
            };
            MenuItem miCopy = new MenuItem { Header = "复制注册表路径 / 包名" };
            miCopy.Click += delegate
            {
                if (_selectedApp == null) return;
                string txt = !string.IsNullOrWhiteSpace(_selectedApp.RegistryKeyPath) ? _selectedApp.RegistryKeyPath : _selectedApp.PackageFullName;
                if (!string.IsNullOrWhiteSpace(txt))
                {
                    try { Clipboard.SetText(txt); ShowToast("已复制到剪贴板"); } catch { }
                }
            };

            cm.Items.Add(miUninst);
            cm.Items.Add(miScan);
            cm.Items.Add(miAi);
            cm.Items.Add(miOpenDir);
            cm.Items.Add(miCopy);
            return cm;
        }

        private ContextMenu BuildStartupContextMenu()
        {
            ContextMenu cm = new ContextMenu();
            MenuItem miToggle = new MenuItem { Header = "切换启用 / 禁用" };
            miToggle.Click += async delegate
            {
                if (_selectedStartup != null) await ToggleStartupItemAsync(_selectedStartup, !_selectedStartup.IsEnabled);
            };
            MenuItem miAi = new MenuItem { Header = "AI 智能分析（用途与关闭建议）" };
            miAi.Click += delegate { if (_selectedStartup != null) TriggerAiAnalysisForSelectedStartup(false); };
            MenuItem miLocate = new MenuItem { Header = "定位目标可执行文件" };
            miLocate.Click += delegate
            {
                if (_selectedStartup != null && !string.IsNullOrWhiteSpace(_selectedStartup.ExecutablePath) && File.Exists(_selectedStartup.ExecutablePath))
                {
                    try { Process.Start("explorer.exe", "/select,\"" + _selectedStartup.ExecutablePath + "\""); } catch { }
                }
            };
            MenuItem miDelete = new MenuItem { Header = "删除此开机自启项" };
            miDelete.Click += async delegate
            {
                if (_selectedStartup != null) await DeleteStartupItemFlowAsync(_selectedStartup);
            };

            cm.Items.Add(miToggle);
            cm.Items.Add(miAi);
            cm.Items.Add(miLocate);
            cm.Items.Add(miDelete);
            return cm;
        }

        private DataTemplate BuildAppItemTemplate()
        {
            ThemePalette p = FluentTheme.Palette;
            string xaml =
                "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
                "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +
                "<Grid Margin=\"10,12,14,12\" MinHeight=\"42\">" +
                "  <Grid.ColumnDefinitions>" +
                "    <ColumnDefinition Width=\"50\"/>" +
                "    <ColumnDefinition Width=\"*\"/>" +
                "    <ColumnDefinition Width=\"96\"/>" +
                "    <ColumnDefinition Width=\"86\"/>" +
                "    <ColumnDefinition Width=\"76\"/>" +
                "  </Grid.ColumnDefinitions>" +
                "  <Grid Width=\"40\" Height=\"40\" HorizontalAlignment=\"Left\" VerticalAlignment=\"Center\">" +
                "    <Border CornerRadius=\"10\" Background=\"{Binding MonogramBg}\">" +
                "      <Border.Style>" +
                "        <Style TargetType=\"Border\">" +
                "          <Setter Property=\"Visibility\" Value=\"Visible\"/>" +
                "          <Style.Triggers>" +
                "            <DataTrigger Binding=\"{Binding HasIcon}\" Value=\"True\">" +
                "              <Setter Property=\"Visibility\" Value=\"Collapsed\"/>" +
                "            </DataTrigger>" +
                "          </Style.Triggers>" +
                "        </Style>" +
                "      </Border.Style>" +
                "      <TextBlock Text=\"{Binding Monogram}\" FontWeight=\"Bold\" FontSize=\"15\" Foreground=\"{Binding MonogramFg}\" HorizontalAlignment=\"Center\" VerticalAlignment=\"Center\"/>" +
                "    </Border>" +
                "    <Image Source=\"{Binding IconImage}\" Width=\"34\" Height=\"34\" Stretch=\"Uniform\" RenderOptions.BitmapScalingMode=\"HighQuality\"/>" +
                "  </Grid>" +
                "  <StackPanel Grid.Column=\"1\" VerticalAlignment=\"Center\" Margin=\"4,0,10,0\">" +
                "    <TextBlock Text=\"{Binding DisplayName}\" FontSize=\"13.5\" FontWeight=\"SemiBold\" Foreground=\"" + p.TextPrimary + "\" TextTrimming=\"CharacterEllipsis\"/>" +
                "    <TextBlock Text=\"{Binding Subtitle}\" FontSize=\"11.5\" Foreground=\"" + p.TextMuted + "\" Margin=\"0,4,0,0\" TextTrimming=\"CharacterEllipsis\"/>" +
                "  </StackPanel>" +
                "  <Border Grid.Column=\"2\" CornerRadius=\"6\" Padding=\"8,3\" VerticalAlignment=\"Center\" HorizontalAlignment=\"Center\">" +
                "    <Border.Style>" +
                "      <Style TargetType=\"Border\">" +
                "        <Setter Property=\"Background\" Value=\"" + p.AccentSoftBg + "\"/>" +
                "        <Style.Triggers>" +
                "          <DataTrigger Binding=\"{Binding Category}\" Value=\"Broken\">" +
                "            <Setter Property=\"Background\" Value=\"" + p.AmberSoftBg + "\"/>" +
                "          </DataTrigger>" +
                "          <DataTrigger Binding=\"{Binding Category}\" Value=\"StoreApp\">" +
                "            <Setter Property=\"Background\" Value=\"" + p.TealSoftBg + "\"/>" +
                "          </DataTrigger>" +
                "          <DataTrigger Binding=\"{Binding Category}\" Value=\"WindowsInbox\">" +
                "            <Setter Property=\"Background\" Value=\"" + p.PurpleSoftBg + "\"/>" +
                "          </DataTrigger>" +
                "          <DataTrigger Binding=\"{Binding IsSystemProtected}\" Value=\"True\">" +
                "            <Setter Property=\"Background\" Value=\"" + p.NeutralPillBg + "\"/>" +
                "          </DataTrigger>" +
                "        </Style.Triggers>" +
                "      </Style>" +
                "    </Border.Style>" +
                "    <TextBlock Text=\"{Binding CategoryBadge}\" FontSize=\"10.5\" FontWeight=\"SemiBold\">" +
                "      <TextBlock.Style>" +
                "        <Style TargetType=\"TextBlock\">" +
                "          <Setter Property=\"Foreground\" Value=\"" + p.AccentSoftFg + "\"/>" +
                "          <Style.Triggers>" +
                "            <DataTrigger Binding=\"{Binding Category}\" Value=\"Broken\">" +
                "              <Setter Property=\"Foreground\" Value=\"" + p.AmberSoftFg + "\"/>" +
                "            </DataTrigger>" +
                "            <DataTrigger Binding=\"{Binding Category}\" Value=\"StoreApp\">" +
                "              <Setter Property=\"Foreground\" Value=\"" + p.TealSoftFg + "\"/>" +
                "            </DataTrigger>" +
                "            <DataTrigger Binding=\"{Binding Category}\" Value=\"WindowsInbox\">" +
                "              <Setter Property=\"Foreground\" Value=\"" + p.PurpleSoftFg + "\"/>" +
                "            </DataTrigger>" +
                "            <DataTrigger Binding=\"{Binding IsSystemProtected}\" Value=\"True\">" +
                "              <Setter Property=\"Foreground\" Value=\"" + p.NeutralPillFg + "\"/>" +
                "            </DataTrigger>" +
                "          </Style.Triggers>" +
                "        </Style>" +
                "      </TextBlock.Style>" +
                "    </TextBlock>" +
                "  </Border>" +
                "  <TextBlock Grid.Column=\"3\" Text=\"{Binding InstallDateText}\" FontSize=\"11.5\" Foreground=\"" + p.TextMuted + "\" VerticalAlignment=\"Center\" HorizontalAlignment=\"Right\"/>" +
                "  <TextBlock Grid.Column=\"4\" Text=\"{Binding SizeText}\" FontSize=\"12\" FontWeight=\"SemiBold\" Foreground=\"" + p.TextSecondary + "\" VerticalAlignment=\"Center\" HorizontalAlignment=\"Right\"/>" +
                "</Grid>" +
                "</DataTemplate>";

            return (DataTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        private DataTemplate BuildStartupItemTemplate()
        {
            ThemePalette p = FluentTheme.Palette;
            string xaml =
                "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
                "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +
                "<Grid Margin=\"10,12,14,12\" MinHeight=\"42\">" +
                "  <Grid.ColumnDefinitions>" +
                "    <ColumnDefinition Width=\"50\"/>" +
                "    <ColumnDefinition Width=\"*\"/>" +
                "    <ColumnDefinition Width=\"120\"/>" +
                "    <ColumnDefinition Width=\"84\"/>" +
                "    <ColumnDefinition Width=\"66\"/>" +
                "  </Grid.ColumnDefinitions>" +
                "  <Grid Width=\"40\" Height=\"40\" HorizontalAlignment=\"Left\" VerticalAlignment=\"Center\">" +
                "    <Border CornerRadius=\"10\" Background=\"{Binding MonogramBg}\">" +
                "      <Border.Style>" +
                "        <Style TargetType=\"Border\">" +
                "          <Setter Property=\"Visibility\" Value=\"Visible\"/>" +
                "          <Style.Triggers>" +
                "            <DataTrigger Binding=\"{Binding HasIcon}\" Value=\"True\">" +
                "              <Setter Property=\"Visibility\" Value=\"Collapsed\"/>" +
                "            </DataTrigger>" +
                "          </Style.Triggers>" +
                "        </Style>" +
                "      </Border.Style>" +
                "      <TextBlock Text=\"{Binding Monogram}\" FontWeight=\"Bold\" FontSize=\"15\" Foreground=\"{Binding MonogramFg}\" HorizontalAlignment=\"Center\" VerticalAlignment=\"Center\"/>" +
                "    </Border>" +
                "    <Image Source=\"{Binding IconImage}\" Width=\"34\" Height=\"34\" Stretch=\"Uniform\" RenderOptions.BitmapScalingMode=\"HighQuality\"/>" +
                "  </Grid>" +
                "  <StackPanel Grid.Column=\"1\" VerticalAlignment=\"Center\" Margin=\"4,0,10,0\">" +
                "    <StackPanel Orientation=\"Horizontal\" VerticalAlignment=\"Center\">" +
                "      <TextBlock Text=\"{Binding DisplayName}\" FontSize=\"13.5\" FontWeight=\"SemiBold\" Foreground=\"" + p.TextPrimary + "\" TextTrimming=\"CharacterEllipsis\"/>" +
                "      <Border CornerRadius=\"5\" Padding=\"6,1.5\" Margin=\"7,0,0,0\" VerticalAlignment=\"Center\" Background=\"" + p.AmberSoftBg + "\">" +
                "        <Border.Style>" +
                "          <Style TargetType=\"Border\">" +
                "            <Setter Property=\"Visibility\" Value=\"Collapsed\"/>" +
                "            <Style.Triggers>" +
                "              <DataTrigger Binding=\"{Binding IsDuplicate}\" Value=\"True\">" +
                "                <Setter Property=\"Visibility\" Value=\"Visible\"/>" +
                "              </DataTrigger>" +
                "            </Style.Triggers>" +
                "          </Style>" +
                "        </Border.Style>" +
                "        <TextBlock Text=\"重复自启\" FontSize=\"10\" FontWeight=\"SemiBold\" Foreground=\"" + p.AmberSoftFg + "\"/>" +
                "      </Border>" +
                "    </StackPanel>" +
                "    <TextBlock Text=\"{Binding Subtitle}\" FontSize=\"11.5\" Foreground=\"" + p.TextMuted + "\" Margin=\"0,4,0,0\" TextTrimming=\"CharacterEllipsis\"/>" +
                "  </StackPanel>" +
                "  <TextBlock Grid.Column=\"2\" Text=\"{Binding SourceLabel}\" FontSize=\"11.5\" Foreground=\"" + p.TextMuted + "\" VerticalAlignment=\"Center\" HorizontalAlignment=\"Center\" TextTrimming=\"CharacterEllipsis\"/>" +
                "  <Border Grid.Column=\"3\" CornerRadius=\"6\" Padding=\"8,3\" VerticalAlignment=\"Center\" HorizontalAlignment=\"Center\">" +
                "    <Border.Style>" +
                "      <Style TargetType=\"Border\">" +
                "        <Setter Property=\"Background\" Value=\"" + p.GreenSoftBg + "\"/>" +
                "        <Style.Triggers>" +
                "          <DataTrigger Binding=\"{Binding IsEnabled}\" Value=\"False\">" +
                "            <Setter Property=\"Background\" Value=\"" + p.NeutralPillBg + "\"/>" +
                "          </DataTrigger>" +
                "          <DataTrigger Binding=\"{Binding IsTargetMissing}\" Value=\"True\">" +
                "            <Setter Property=\"Background\" Value=\"" + p.AmberSoftBg + "\"/>" +
                "          </DataTrigger>" +
                "        </Style.Triggers>" +
                "      </Style>" +
                "    </Border.Style>" +
                "    <TextBlock Text=\"{Binding StatusLabel}\" FontSize=\"10.5\" FontWeight=\"SemiBold\">" +
                "      <TextBlock.Style>" +
                "        <Style TargetType=\"TextBlock\">" +
                "          <Setter Property=\"Foreground\" Value=\"" + p.GreenSoftFg + "\"/>" +
                "          <Style.Triggers>" +
                "            <DataTrigger Binding=\"{Binding IsEnabled}\" Value=\"False\">" +
                "              <Setter Property=\"Foreground\" Value=\"" + p.NeutralPillFg + "\"/>" +
                "            </DataTrigger>" +
                "            <DataTrigger Binding=\"{Binding IsTargetMissing}\" Value=\"True\">" +
                "              <Setter Property=\"Foreground\" Value=\"" + p.AmberSoftFg + "\"/>" +
                "            </DataTrigger>" +
                "          </Style.Triggers>" +
                "        </Style>" +
                "      </TextBlock.Style>" +
                "    </TextBlock>" +
                "  </Border>" +
                "  <Button Grid.Column=\"4\" Style=\"{DynamicResource FluentToggleSwitch}\" Tag=\"{Binding}\" HorizontalAlignment=\"Right\" VerticalAlignment=\"Center\"/>" +
                "</Grid>" +
                "</DataTemplate>";

            return (DataTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        private async void OnStartupRowToggleClicked(object sender, RoutedEventArgs e)
        {
            if (_suppressStartupToggleEvent) return;
            Button btn = e.OriginalSource as Button;
            if (btn == null) return;
            StartupItem item = btn.Tag as StartupItem;
            if (item == null) return;

            e.Handled = true;
            _suppressStartupToggleEvent = true;
            try
            {
                await ToggleStartupItemAsync(item, !item.IsEnabled);
            }
            finally
            {
                _suppressStartupToggleEvent = false;
            }
        }

        // Progressive parallel loading: Desktop apps + Startups render in <100ms while Appx loads in parallel!
        private async Task LoadAllDataAsync()
        {
            int gen = Interlocked.Increment(ref _loadGeneration);
            CancelBackgroundWorkers();

            _loadingBar.Visibility = Visibility.Visible;
            SetStatus("正在并行扫描桌面应用、开机自启与计划任务...");

            Task<List<InstalledApp>> desktopTask = Task.Run(delegate { return RegistryScanner.ScanDesktopApps(); });
            Task<List<StartupItem>> startupTask = Task.Run(delegate { return StartupManager.ScanStartupItems(); });
            Task<List<InstalledApp>> appxTask = Task.Run(delegate { return AppxScanner.ScanAppxPackages(); });

            // Stage 1: Show Desktop apps & Startup items immediately without waiting for slow Appx PowerShell!
            await Task.WhenAll(desktopTask, startupTask);
            if (gen != _loadGeneration) return;

            List<InstalledApp> desktop = desktopTask.Result ?? new List<InstalledApp>();
            _allApps = new List<InstalledApp>(desktop);
            _allStartups = startupTask.Result ?? new List<StartupItem>();

            UpdateStartupTabBadge();
            RefreshVisibleDataBindings();
            SetStatus(string.Format("已加载 {0} 个桌面应用与 {1} 个自启项，正在加载 Store / Windows 自带应用...", desktop.Count, _allStartups.Count));

            // Kick off fast parallel icon loading for stage 1 items
            CancellationTokenSource cts = new CancellationTokenSource();
            CancellationToken iconToken = cts.Token;
            _iconLoadCts = cts;
            StartParallelIconLoading(desktop, _allStartups, iconToken);

            // Stage 2: Merge Store & Windows Inbox apps seamlessly preserving scroll offset
            List<InstalledApp> appx = await appxTask;
            if (gen != _loadGeneration) return;

            if (appx != null && appx.Count > 0)
            {
                ScrollViewer sv = FindDescendantScrollViewer(_mainListBox);
                double offset = sv != null ? sv.VerticalOffset : 0;

                _allApps.AddRange(appx);
                RefreshVisibleDataBindings();
                if (sv != null && _section == SectionMode.Apps) sv.ScrollToVerticalOffset(offset);

                StartParallelIconLoading(appx, null, iconToken);
            }

            int brokenCount = _allApps.Count(delegate(InstalledApp a) { return a.Category == AppCategory.Broken; });
            int enabledStartups = _allStartups.Count(delegate(StartupItem s) { return s.IsEnabled; });
            int missingStartups = _allStartups.Count(delegate(StartupItem s) { return s.IsTargetMissing; });

            _loadingBar.Visibility = Visibility.Collapsed;
            SetStatus(string.Format(
                "扫描完成 · 应用 {0} 项（失效残留 {1}） · 自启与计划任务 {2} 项（已启用 {3} · 目标丢失 {4}）",
                _allApps.Count, brokenCount, _allStartups.Count, enabledStartups, missingStartups));
        }

        private void StartParallelIconLoading(List<InstalledApp> apps, List<StartupItem> startups, CancellationToken token)
        {
            List<InstalledApp> appsSnapshot = (apps != null && apps.Count > 0) ? new List<InstalledApp>(apps) : null;
            List<StartupItem> startupsSnapshot = (startups != null && startups.Count > 0) ? new List<StartupItem>(startups) : null;
            if (appsSnapshot == null && startupsSnapshot == null) return;

            Task.Run(delegate
            {
                ParallelOptions opts = new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token };
                try
                {
                    if (startupsSnapshot != null)
                    {
                        Parallel.ForEach(startupsSnapshot, opts, delegate(StartupItem s)
                        {
                            if (token.IsCancellationRequested || s.IconLoaded) return;
                            s.IconLoaded = true;
                            ImageSource icon = IconHelper.LoadStartupIcon(s);
                            if (icon != null && !token.IsCancellationRequested)
                            {
                                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                                {
                                    if (token.IsCancellationRequested) return;
                                    s.IconImage = icon;
                                    if (_section == SectionMode.Startup && _selectedStartup == s) RenderInspector();
                                }));
                            }
                        });
                    }
                    if (appsSnapshot != null)
                    {
                        Parallel.ForEach(appsSnapshot, opts, delegate(InstalledApp a)
                        {
                            if (token.IsCancellationRequested || a.IconLoaded) return;
                            a.IconLoaded = true;
                            ImageSource icon = IconHelper.LoadAppIcon(a);
                            if (icon != null && !token.IsCancellationRequested)
                            {
                                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                                {
                                    if (token.IsCancellationRequested) return;
                                    a.IconImage = icon;
                                    if (_section == SectionMode.Apps && _selectedApp == a) RenderInspector();
                                }));
                            }
                        });
                    }
                }
                catch (OperationCanceledException) { }
                catch { }
            });
        }

        private void RefreshVisibleDataBindings()
        {
            UpdateStatTileCounts();
            UpdateStatTileVisuals();
            UpdateActionAlertBar();
            ApplyFilterAndSort();
            RenderInspector();
        }

        private void SetStatus(string msg)
        {
            _lastStatusText = msg;
            if (_statusText != null) _statusText.Text = msg;
        }

        private void ApplyFilterAndSort()
        {
            string query = (_searchQuery ?? string.Empty).Trim();

            if (_section == SectionMode.Apps)
            {
                IEnumerable<InstalledApp> q = _allApps;
                switch (_appFilter)
                {
                    case AppFilterMode.Desktop: q = q.Where(delegate(InstalledApp a) { return a.Category == AppCategory.Desktop; }); break;
                    case AppFilterMode.Broken: q = q.Where(delegate(InstalledApp a) { return a.Category == AppCategory.Broken; }); break;
                    case AppFilterMode.StoreApp: q = q.Where(delegate(InstalledApp a) { return a.Category == AppCategory.StoreApp; }); break;
                    case AppFilterMode.WindowsInbox: q = q.Where(delegate(InstalledApp a) { return a.Category == AppCategory.WindowsInbox; }); break;
                }

                if (!string.IsNullOrEmpty(query))
                {
                    q = q.Where(delegate(InstalledApp a)
                    {
                        return (a.DisplayName != null && a.DisplayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                               (a.Publisher != null && a.Publisher.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                               (a.PackageName != null && a.PackageName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                               (a.PrimaryLocation != null && a.PrimaryLocation.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                    });
                }

                if (_appSortIndex == 0)
                    q = q.OrderByDescending(delegate(InstalledApp a) { return a.IsBroken ? 1 : 0; }).ThenBy(delegate(InstalledApp a) { return a.DisplayName; }, StringComparer.CurrentCultureIgnoreCase);
                else if (_appSortIndex == 1)
                    q = q.OrderBy(delegate(InstalledApp a) { return a.DisplayName; }, StringComparer.CurrentCultureIgnoreCase);
                else if (_appSortIndex == 2)
                    q = q.OrderByDescending(delegate(InstalledApp a) { return a.SizeKb; }).ThenBy(delegate(InstalledApp a) { return a.DisplayName; }, StringComparer.CurrentCultureIgnoreCase);
                else
                    q = q.OrderByDescending(delegate(InstalledApp a) { return a.InstallDateRaw ?? string.Empty; }).ThenBy(delegate(InstalledApp a) { return a.DisplayName; }, StringComparer.CurrentCultureIgnoreCase);

                _filteredApps = q.ToList();
                _mainListBox.ItemsSource = _filteredApps;
                if (_listCountText != null) _listCountText.Text = string.Format("显示 {0} / {1} 项", _filteredApps.Count, _allApps.Count);

                if (_selectedApp != null && _filteredApps.Contains(_selectedApp)) _mainListBox.SelectedItem = _selectedApp;
                else if (_selectedApp != null) { _selectedApp = null; RenderInspector(); }
            }
            else
            {
                IEnumerable<StartupItem> q = _allStartups;
                switch (_startupFilter)
                {
                    case StartupFilterMode.Enabled: q = q.Where(delegate(StartupItem s) { return s.IsEnabled; }); break;
                    case StartupFilterMode.Disabled: q = q.Where(delegate(StartupItem s) { return !s.IsEnabled; }); break;
                    case StartupFilterMode.Missing: q = q.Where(delegate(StartupItem s) { return s.IsTargetMissing; }); break;
                    case StartupFilterMode.ScheduledTasks: q = q.Where(delegate(StartupItem s) { return s.Source == StartupSource.ScheduledTask; }); break;
                }

                if (!string.IsNullOrEmpty(query))
                {
                    q = q.Where(delegate(StartupItem s)
                    {
                        return (s.DisplayName != null && s.DisplayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                               (s.Name != null && s.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                               (s.Publisher != null && s.Publisher.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                               (s.LocationPath != null && s.LocationPath.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                               (s.TriggerSummary != null && s.TriggerSummary.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                               (s.Command != null && s.Command.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                    });
                }

                if (_startupSortIndex == 0)
                    q = q.OrderByDescending(delegate(StartupItem s) { return s.IsTargetMissing ? 1 : 0; })
                         .ThenByDescending(delegate(StartupItem s) { return s.IsDuplicate ? 1 : 0; })
                         .ThenBy(delegate(StartupItem s) { return s.DisplayName; }, StringComparer.CurrentCultureIgnoreCase)
                         .ThenBy(delegate(StartupItem s) { return s.Source; });
                else if (_startupSortIndex == 1)
                    q = q.OrderBy(delegate(StartupItem s) { return s.DisplayName; }, StringComparer.CurrentCultureIgnoreCase)
                         .ThenBy(delegate(StartupItem s) { return s.Source; });
                else if (_startupSortIndex == 2)
                    q = q.OrderByDescending(delegate(StartupItem s) { return s.IsEnabled ? 1 : 0; })
                         .ThenBy(delegate(StartupItem s) { return s.DisplayName; }, StringComparer.CurrentCultureIgnoreCase);
                else
                    q = q.OrderBy(delegate(StartupItem s) { return s.Source; })
                         .ThenBy(delegate(StartupItem s) { return s.DisplayName; }, StringComparer.CurrentCultureIgnoreCase);

                _filteredStartups = q.ToList();
                _mainListBox.ItemsSource = _filteredStartups;
                if (_listCountText != null) _listCountText.Text = string.Format("显示 {0} / {1} 项", _filteredStartups.Count, _allStartups.Count);

                if (_selectedStartup != null && _filteredStartups.Contains(_selectedStartup)) _mainListBox.SelectedItem = _selectedStartup;
                else if (_selectedStartup != null) { _selectedStartup = null; RenderInspector(); }
            }
        }

        private void RenderInspector()
        {
            _inspectorContent.Children.Clear();
            if (_section == SectionMode.Apps) RenderAppInspector();
            else RenderStartupInspector();
        }

        private void RenderEmptyInspector(string title, string desc, string[] tips)
        {
            ThemePalette p = FluentTheme.Palette;
            StackPanel empty = new StackPanel
            {
                Margin = new Thickness(24, 72, 24, 24),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            empty.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Center, Child = FluentTheme.CreateBrandLogo(54) });
            empty.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiFactory.Brush(p.TextPrimary),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 16, 0, 6)
            });
            empty.Children.Add(new TextBlock
            {
                Text = desc,
                FontSize = 12,
                Foreground = UiFactory.Brush(p.TextMuted),
                TextAlignment = TextAlignment.Center,
                LineHeight = 19
            });

            Border tipsCard = new Border
            {
                Background = UiFactory.Brush(p.SubtleBg),
                BorderBrush = UiFactory.Brush(p.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 22, 0, 0)
            };
            StackPanel tipList = new StackPanel();
            for (int i = 0; i < tips.Length; i++)
            {
                tipList.Children.Add(new TextBlock
                {
                    Text = tips[i],
                    FontSize = 11.5,
                    Foreground = UiFactory.Brush(p.TextSecondary),
                    Margin = new Thickness(0, 2, 0, 2)
                });
            }
            tipsCard.Child = tipList;
            empty.Children.Add(tipsCard);
            _inspectorContent.Children.Add(empty);
        }

        private void RenderAppInspector()
        {
            if (_selectedApp == null)
            {
                RenderEmptyInspector(
                    "选择左侧应用查看详情",
                    "点击任意应用即可卸载、扫描残留目录与注册表，\n或移除不需要的 Windows 自带应用。",
                    new string[]
                    {
                        "• 卸载后自动扫描空目录、GUID 注册表、计划任务与用户数据",
                        "• 文件优先进回收站，注册表/任务自动导出备份",
                        "• 快捷键：Ctrl+F 快速搜索 · F5 刷新扫描"
                    });
                return;
            }

            ThemePalette p = FluentTheme.Palette;
            InstalledApp app = _selectedApp;

            string heroTopHex = p.AccentSoftBg;
            string badgeBg = p.AccentSoftBg, badgeFg = p.AccentSoftFg, dotHex = p.Accent;
            if (app.IsBroken) { heroTopHex = p.AmberSoftBg; badgeBg = p.AmberSoftBg; badgeFg = p.AmberSoftFg; dotHex = p.AmberDot; }
            else if (app.IsSystemProtected) { heroTopHex = p.SubtleBg; badgeBg = p.NeutralPillBg; badgeFg = p.NeutralPillFg; dotHex = p.NeutralDot; }
            else if (app.Category == AppCategory.WindowsInbox) { heroTopHex = p.PurpleSoftBg; badgeBg = p.PurpleSoftBg; badgeFg = p.PurpleSoftFg; dotHex = p.PurpleDot; }
            else if (app.Category == AppCategory.StoreApp) { heroTopHex = p.TealSoftBg; badgeBg = p.TealSoftBg; badgeFg = p.TealSoftFg; dotHex = p.TealDot; }

            AddInspectorHero(heroTopHex, app.IconImage, app.Monogram, app.MonogramBg, app.MonogramFg, app.DisplayName, app.Publisher, app.CategoryBadge, badgeBg, badgeFg, dotHex);

            StackPanel body = new StackPanel { Margin = new Thickness(18, 14, 18, 18) };

            Grid metaGrid = Create2x2Grid();
            AddMetaChip(metaGrid, 0, 0, "版本", app.Version);
            TextBlock sizeChipVal = AddMetaChip(metaGrid, 0, 2, "预估体积", app.SizeText);
            AddMetaChip(metaGrid, 2, 0, "安装日期", app.InstallDateText);
            AddMetaChip(metaGrid, 2, 2, "来源", app.IsAppx ? (app.IsWindowsInbox ? "Windows 内置" : "Microsoft Store") : app.RegistryHiveLabel);
            body.Children.Add(metaGrid);

            // Async compute actual disk size when registry omitted EstimatedSize
            if (!app.IsAppx && !app.IsBroken && app.SizeKb == 0 &&
                !string.IsNullOrWhiteSpace(app.InstallLocation) && Directory.Exists(app.InstallLocation))
            {
                ComputeRealAppSizeAsync(app, sizeChipVal);
            }

            if (app.IsBroken)
            {
                AddInfoBanner(body, FluentTheme.IconWarning, p.AmberSoftBg, p.AmberBorder, p.AmberSoftFg,
                    "失效残留：" + app.BrokenReason + "。\n显示的体积仅为注册表历史估算值，可直接深度扫描并彻底清除空目录与注册表。");
            }
            else if (app.IsSystemProtected)
            {
                AddInfoBanner(body, FluentTheme.IconLock, p.SubtleBg, p.Border, p.TextMuted,
                    "Windows 核心系统组件，已受保护禁止卸载，避免影响开始菜单、设置或系统安全。");
            }
            else if (app.Category == AppCategory.WindowsInbox)
            {
                AddInfoBanner(body, FluentTheme.IconSparkle, p.PurpleSoftBg, p.PurpleBorder, p.PurpleSoftFg,
                    "Windows 自带预装应用。卸载后如需恢复，通常可在 Microsoft Store 重新安装。");
            }

            StackPanel actions = new StackPanel { Margin = new Thickness(0, 2, 0, 16) };
            if (app.IsAppx)
            {
                CheckBox chkProv = new CheckBox
                {
                    Content = "同时移除系统预装包（防止新建用户装回，需管理员）",
                    FontSize = 11.8,
                    Margin = new Thickness(0, 0, 0, 7),
                    IsChecked = false,
                    Visibility = app.IsWindowsInbox ? Visibility.Visible : Visibility.Collapsed
                };
                CheckBox chkAllUsers = new CheckBox
                {
                    Content = "为本机所有用户卸载（需管理员）",
                    FontSize = 11.8,
                    Margin = new Thickness(0, 0, 0, 12),
                    IsChecked = false
                };
                if (!app.IsSystemProtected) { actions.Children.Add(chkProv); actions.Children.Add(chkAllUsers); }

                Button btnUninstAppx = UiFactory.CreateIconButton(
                    FluentTheme.IconTrash,
                    app.IsWindowsInbox ? "卸载 Windows 自带应用" : "卸载 Store 应用",
                    p.DangerBg, p.DangerFg, p.DangerBg, p.DangerFg);
                btnUninstAppx.IsEnabled = !app.IsSystemProtected;
                btnUninstAppx.Margin = new Thickness(0, 0, 0, 8);
                btnUninstAppx.Click += async delegate { await UninstallAppxFlowAsync(app, chkProv.IsChecked == true, chkAllUsers.IsChecked == true); };
                actions.Children.Add(btnUninstAppx);

                Button btnScanAppx = UiFactory.CreateIconButton(FluentTheme.IconSparkle, "扫描本地残留数据", p.SecondaryBtnBg, p.SecondaryBtnFg, p.SecondaryBtnBorder, p.AccentSoftFg);
                btnScanAppx.Click += async delegate { await ScanAndCleanRemnantsAsync(app); };
                actions.Children.Add(btnScanAppx);
            }
            else if (app.IsBroken)
            {
                Button btnDeepClean = UiFactory.CreateIconButton(FluentTheme.IconSparkle, "深度扫描并彻底清理残留", p.AmberBg, "#FFFFFF", p.AmberBg, "#FFFFFF");
                btnDeepClean.Click += async delegate { await ScanAndCleanRemnantsAsync(app); };
                actions.Children.Add(btnDeepClean);
            }
            else
            {
                Button btnUninst = UiFactory.CreateIconButton(FluentTheme.IconTrash, "卸载并深度扫描残留", p.DangerBg, p.DangerFg, p.DangerBg, p.DangerFg);
                btnUninst.Margin = new Thickness(0, 0, 0, 8);
                btnUninst.Click += async delegate { await UninstallDesktopFlowAsync(app); };
                actions.Children.Add(btnUninst);

                Button btnScanOnly = UiFactory.CreateIconButton(FluentTheme.IconSparkle, "仅深度扫描残留项", p.SecondaryBtnBg, p.SecondaryBtnFg, p.SecondaryBtnBorder, p.AccentSoftFg);
                btnScanOnly.Click += async delegate { await ScanAndCleanRemnantsAsync(app); };
                actions.Children.Add(btnScanOnly);
            }
            body.Children.Add(actions);

            // AI Smart Advisor Insight Card
            AddAiAdvisorCard(
                body,
                "APP|" + app.Id,
                "AI 智能分析：这是干啥的 / 能否卸载？",
                delegate(bool force) { TriggerAiAnalysisForSelectedApp(force); });

            if (!string.IsNullOrWhiteSpace(app.PrimaryLocation))
            {
                AddDetailBox(body, "安装目录", app.PrimaryLocation, "打开目录", delegate(Button btn)
                {
                    if (Directory.Exists(app.PrimaryLocation)) try { Process.Start("explorer.exe", "\"" + app.PrimaryLocation + "\""); } catch { }
                    else ShowToast("目录已不存在", true);
                });
            }
            if (!string.IsNullOrWhiteSpace(app.RegistryKeyPath))
                AddDetailBox(body, "注册表位置", app.RegistryKeyPath, "复制", CopyWithFeedback(app.RegistryKeyPath));
            if (!string.IsNullOrWhiteSpace(app.UninstallString))
                AddDetailBox(body, "卸载命令", app.UninstallString, "复制", CopyWithFeedback(app.UninstallString));
            if (!string.IsNullOrWhiteSpace(app.PackageFullName))
                AddDetailBox(body, "Appx 包全名", app.PackageFullName, "复制", CopyWithFeedback(app.PackageFullName));

            _inspectorContent.Children.Add(body);
        }

        private async void ComputeRealAppSizeAsync(InstalledApp app, TextBlock chipText)
        {
            if (_sizeCalcCts != null)
            {
                try { _sizeCalcCts.Cancel(); _sizeCalcCts.Dispose(); } catch { }
            }
            CancellationTokenSource cts = new CancellationTokenSource();
            _sizeCalcCts = cts;
            CancellationToken token = cts.Token;

            chipText.Text = "计算中...";
            long bytes = await Task.Run(delegate
            {
                if (token.IsCancellationRequested) return 0L;
                return RemnantScanner.MeasureDirectoryBytesFast(app.InstallLocation);
            });

            if (token.IsCancellationRequested) return;
            if (bytes > 0)
            {
                app.SizeKb = bytes / 1024L;
                app.SizeText = FormatHelper.FormatBytes(bytes);
                if (_selectedApp == app) chipText.Text = app.SizeText;
            }
            else if (_selectedApp == app)
            {
                chipText.Text = "—";
            }
        }

        private void RenderStartupInspector()
        {
            if (_selectedStartup == null)
            {
                RenderEmptyInspector(
                    "选择左侧自启项查看详情",
                    "支持一键启用/禁用开机自启（与任务管理器、任务计划程序原生同步），\n自动检测失效项与跨位置重复登记的自启项。",
                    new string[]
                    {
                        "• 统一管理注册表 Run、启动文件夹与第三方计划任务",
                        "• 删除前自动导出 .reg / .xml 备份或移入回收站",
                        "• 快捷键：Ctrl+F 快速搜索 · F5 刷新扫描"
                    });
                return;
            }

            ThemePalette p = FluentTheme.Palette;
            StartupItem item = _selectedStartup;

            string heroTop = item.IsTargetMissing ? p.AmberSoftBg : (item.IsEnabled ? p.GreenSoftBg : p.SubtleBg);
            string badgeBg = item.IsTargetMissing ? p.AmberSoftBg : (item.IsEnabled ? p.GreenSoftBg : p.NeutralPillBg);
            string badgeFg = item.IsTargetMissing ? p.AmberSoftFg : (item.IsEnabled ? p.GreenSoftFg : p.NeutralPillFg);
            string dotHex = item.IsTargetMissing ? p.AmberDot : (item.IsEnabled ? p.GreenDot : p.NeutralDot);

            AddInspectorHero(
                heroTop,
                item.IconImage,
                item.Monogram,
                item.MonogramBg,
                item.MonogramFg,
                item.DisplayName,
                string.IsNullOrWhiteSpace(item.Publisher) ? item.Name : item.Publisher,
                item.StatusLabel,
                badgeBg,
                badgeFg,
                dotHex);

            StackPanel body = new StackPanel { Margin = new Thickness(18, 14, 18, 18) };

            Grid metaGrid = Create2x2Grid();
            AddMetaChip(metaGrid, 0, 0, "当前状态", item.StatusLabel);
            AddMetaChip(metaGrid, 0, 2, "位置来源", item.SourceLabel);
            AddMetaChip(metaGrid, 2, 0, item.Source == StartupSource.ScheduledTask ? "触发方式" : "修改权限",
                item.Source == StartupSource.ScheduledTask ? (item.TriggerSummary ?? "计划任务") : (item.RequiresAdmin ? "需管理员 (UAC)" : "当前用户"));
            AddMetaChip(metaGrid, 2, 2, "目标文件", item.IsTargetMissing ? "已丢失" : "正常存在");
            body.Children.Add(metaGrid);

            if (item.IsTargetMissing)
            {
                AddInfoBanner(body, FluentTheme.IconWarning, p.AmberSoftBg, p.AmberBorder, p.AmberSoftFg,
                    "检测到失效自启项：该项指向的可执行文件已不存在（很可能是软件卸载后残留的启动项），建议直接删除。");
            }
            if (item.IsDuplicate && !string.IsNullOrWhiteSpace(item.DuplicateHint))
            {
                AddInfoBanner(body, FluentTheme.IconWarning, p.AmberSoftBg, p.AmberBorder, p.AmberSoftFg, item.DuplicateHint);
            }
            else if (!item.IsTargetMissing && item.RequiresAdmin && !CleanupEngine.IsCurrentProcessAdmin())
            {
                AddInfoBanner(body, FluentTheme.IconShield, p.AccentSoftBg, p.Border, p.AccentSoftFg,
                    "此项位于系统级位置（HKLM、公共目录或计划任务），切换状态或删除时会弹出一次管理员 UAC 确认。");
            }

            StackPanel actions = new StackPanel { Margin = new Thickness(0, 2, 0, 16) };

            Button btnToggle = UiFactory.CreateIconButton(
                FluentTheme.IconPower,
                item.IsEnabled ? "禁用此开机自启" : "启用此开机自启",
                item.IsEnabled ? p.SecondaryBtnBg : p.Accent,
                item.IsEnabled ? p.SecondaryBtnFg : "#FFFFFF",
                item.IsEnabled ? p.SecondaryBtnBorder : p.Accent,
                item.IsEnabled ? p.AmberSoftFg : "#FFFFFF");
            btnToggle.Margin = new Thickness(0, 0, 0, 8);
            btnToggle.Click += async delegate { await ToggleStartupItemAsync(item, !item.IsEnabled); };
            actions.Children.Add(btnToggle);

            Button btnDelete = UiFactory.CreateIconButton(
                FluentTheme.IconTrash,
                "彻底删除此自启项（自动备份）",
                p.DangerBg, p.DangerFg, p.DangerBg, p.DangerFg);
            btnDelete.Click += async delegate { await DeleteStartupItemFlowAsync(item); };
            actions.Children.Add(btnDelete);

            body.Children.Add(actions);

            // AI Smart Advisor Insight Card
            AddAiAdvisorCard(
                body,
                "STARTUP|" + item.Id,
                "AI 智能分析：这是干啥的 / 能否关闭？",
                delegate(bool force) { TriggerAiAnalysisForSelectedStartup(force); });

            AddDetailBox(body, "自启键名 / 文件名", item.Name, "复制", CopyWithFeedback(item.Name));
            AddDetailBox(body, "启动命令", item.Command, "复制", CopyWithFeedback(item.Command));

            if (!string.IsNullOrWhiteSpace(item.ExecutablePath))
            {
                AddDetailBox(body, "目标程序路径", item.ExecutablePath, "定位文件", delegate(Button btn)
                {
                    if (File.Exists(item.ExecutablePath)) try { Process.Start("explorer.exe", "/select,\"" + item.ExecutablePath + "\""); } catch { }
                    else ShowToast("目标文件已不存在", true);
                });
            }

            AddDetailBox(body, item.Source == StartupSource.ScheduledTask ? "计划任务路径" : "注册表 / 启动目录位置", item.LocationPath, "复制", CopyWithFeedback(item.LocationPath));
            _inspectorContent.Children.Add(body);
        }

        private void AddInspectorHero(
            string heroTopHex,
            ImageSource iconImg,
            string monogram,
            string monogramBg,
            string monogramFg,
            string title,
            string subtitle,
            string badgeText,
            string badgeBg,
            string badgeFg,
            string dotHex)
        {
            ThemePalette p = FluentTheme.Palette;
            LinearGradientBrush heroGrad = new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString(heroTopHex),
                (Color)ColorConverter.ConvertFromString(p.SurfaceBg),
                new Point(0, 0),
                new Point(0, 1));
            heroGrad.Freeze();

            Border hero = new Border
            {
                Background = heroGrad,
                BorderBrush = UiFactory.Brush(p.SubtleBorder),
                BorderThickness = new Thickness(0, 0, 0, 1),
                CornerRadius = new CornerRadius(12, 12, 0, 0),
                Padding = new Thickness(18, 18, 18, 16)
            };

            Grid headGrid = new Grid();
            headGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
            headGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border iconTile = new Border
            {
                Width = 54,
                Height = 54,
                CornerRadius = new CornerRadius(13),
                Background = UiFactory.Brush(p.SurfaceBg),
                BorderBrush = UiFactory.Brush(p.Border),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Effect = FluentTheme.SubtleCardShadow()
            };
            Grid iconInner = new Grid();
            if (iconImg != null)
            {
                Image img = new Image { Source = iconImg, Width = 38, Height = 38, Stretch = Stretch.Uniform };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                iconInner.Children.Add(img);
            }
            else
            {
                iconTile.Background = UiFactory.Brush(monogramBg);
                iconInner.Children.Add(new TextBlock
                {
                    Text = monogram,
                    FontSize = 20,
                    FontWeight = FontWeights.Bold,
                    Foreground = UiFactory.Brush(monogramFg),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            iconTile.Child = iconInner;
            Grid.SetColumn(iconTile, 0);
            headGrid.Children.Add(iconTile);

            StackPanel nameStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            nameStack.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Foreground = UiFactory.Brush(p.TextPrimary),
                TextWrapping = TextWrapping.Wrap
            });
            nameStack.Children.Add(new TextBlock
            {
                Text = subtitle,
                FontSize = 12,
                Foreground = UiFactory.Brush(p.TextMuted),
                Margin = new Thickness(0, 3, 0, 7),
                TextWrapping = TextWrapping.Wrap
            });
            Border pill = UiFactory.CreateDotPill(badgeText, badgeBg, badgeFg, dotHex);
            pill.HorizontalAlignment = HorizontalAlignment.Left;
            nameStack.Children.Add(pill);

            Grid.SetColumn(nameStack, 1);
            headGrid.Children.Add(nameStack);
            hero.Child = headGrid;
            _inspectorContent.Children.Add(hero);
        }

        private Grid Create2x2Grid()
        {
            Grid g = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            return g;
        }

        private Action<Button> CopyWithFeedback(string text)
        {
            return async delegate(Button btn)
            {
                try { Clipboard.SetText(text); } catch { }
                ShowToast("已复制到剪贴板");
                object orig = btn.Content;
                btn.Content = "已复制 ✓";
                btn.Foreground = UiFactory.Brush(FluentTheme.Palette.GreenSoftFg);
                await Task.Delay(1400);
                btn.Content = orig;
                btn.Foreground = UiFactory.Brush(FluentTheme.Palette.AccentSoftFg);
            };
        }

        private TextBlock AddMetaChip(Grid grid, int row, int col, string label, string value)
        {
            ThemePalette p = FluentTheme.Palette;
            Border chip = new Border
            {
                Background = UiFactory.Brush(p.SubtleBg),
                BorderBrush = UiFactory.Brush(p.SubtleBorder),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 8, 10, 8)
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = label, FontSize = 10.5, Foreground = UiFactory.Brush(p.TextHint) });
            TextBlock valTb = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(value) ? "—" : value,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiFactory.Brush(p.TextPrimary),
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            sp.Children.Add(valTb);
            chip.Child = sp;
            Grid.SetRow(chip, row);
            Grid.SetColumn(chip, col);
            grid.Children.Add(chip);
            return valTb;
        }

        private void AddInfoBanner(StackPanel parent, string iconPath, string bgHex, string borderHex, string fgHex, string text)
        {
            Border b = new Border
            {
                Background = UiFactory.Brush(bgHex),
                BorderBrush = UiFactory.Brush(borderHex),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 14)
            };
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border ico = new Border
            {
                Margin = new Thickness(0, 2, 9, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Child = FluentTheme.CreateVectorIcon(iconPath, fgHex, 15, 1.8)
            };
            Grid.SetColumn(ico, 0);
            g.Children.Add(ico);

            TextBlock tb = new TextBlock
            {
                Text = text,
                FontSize = 11.8,
                Foreground = UiFactory.Brush(fgHex),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 18
            };
            Grid.SetColumn(tb, 1);
            g.Children.Add(tb);

            b.Child = g;
            parent.Children.Add(b);
        }

        private void OpenAboutDialog()
        {
            AboutDialog dlg = new AboutDialog();
            dlg.Owner = this;
            dlg.ShowDialog();
        }

        private bool OpenAiSettingsDialog()
        {
            AiSettingsDialog dlg = new AiSettingsDialog();
            dlg.Owner = this;
            bool? res = dlg.ShowDialog();
            if (res == true || dlg.Saved)
            {
                AppSettings.Reload();
                RebuildLayout();
                RefreshVisibleDataBindings();
                ShowToast("大模型配置已加密保存（" + AppSettings.Current.AiModel + "）");
                return true;
            }
            return false;
        }

        private string _analyzingCacheKey = string.Empty;

        private void AddAiAdvisorCard(StackPanel parent, string cacheKey, string buttonText, Action<bool> onAnalyze)
        {
            ThemePalette p = FluentTheme.Palette;
            Border card = new Border
            {
                Background = UiFactory.Brush(p.SubtleBg),
                BorderBrush = UiFactory.Brush(p.SelectedBorder),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(13, 11, 13, 11),
                Margin = new Thickness(0, 0, 0, 14)
            };

            StackPanel sp = new StackPanel();

            bool isBusy = string.Equals(_analyzingCacheKey, cacheKey, StringComparison.OrdinalIgnoreCase);
            AiAdviceResult cached = null;
            bool hasCached = !isBusy && AiAdvisor.TryGetCached(cacheKey, out cached) && cached != null && cached.Success;

            if (isBusy)
            {
                StackPanel busyRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                busyRow.Children.Add(FluentTheme.CreateVectorIcon(FluentTheme.IconSparkle, p.AccentSoftFg, 15, 1.9));
                busyRow.Children.Add(new TextBlock
                {
                    Text = "正在调用 " + AppSettings.Current.AiModel + " 分析中...",
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = UiFactory.Brush(p.AccentSoftFg),
                    Margin = new Thickness(8, 0, 0, 0)
                });
                sp.Children.Add(busyRow);
                sp.Children.Add(new ProgressBar
                {
                    Height = 3.5,
                    IsIndeterminate = true,
                    Foreground = UiFactory.Brush(p.Accent),
                    Background = UiFactory.Brush(p.Border),
                    BorderThickness = new Thickness(0),
                    Margin = new Thickness(0, 9, 0, 2)
                });
            }
            else if (hasCached)
            {
                DockPanel head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                Button reBtn = UiFactory.CreateLinkButton("重新分析");
                reBtn.Click += delegate { onAnalyze(true); };
                DockPanel.SetDock(reBtn, Dock.Right);
                head.Children.Add(reBtn);

                StackPanel pills = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                pills.Children.Add(FluentTheme.CreateVectorIcon(FluentTheme.IconSparkle, p.AccentSoftFg, 14, 1.9));

                string vBg = p.AccentSoftBg, vFg = p.AccentSoftFg, vDot = p.Accent;
                if (cached.VerdictTone == "green") { vBg = p.GreenSoftBg; vFg = p.GreenSoftFg; vDot = p.GreenDot; }
                else if (cached.VerdictTone == "amber") { vBg = p.AmberSoftBg; vFg = p.AmberSoftFg; vDot = p.AmberDot; }
                else if (cached.VerdictTone == "red") { vBg = p.DangerSoftBg; vFg = p.DangerSoftFg; vDot = "#EF4444"; }

                Border verdictPill = UiFactory.CreateDotPill(cached.Verdict, vBg, vFg, vDot);
                verdictPill.Margin = new Thickness(7, 0, 0, 0);
                pills.Children.Add(verdictPill);

                if (!string.IsNullOrWhiteSpace(cached.RiskLevel))
                {
                    Border riskPill = UiFactory.CreatePill(cached.RiskLevel, p.NeutralPillBg, p.NeutralPillFg);
                    riskPill.Margin = new Thickness(6, 0, 0, 0);
                    pills.Children.Add(riskPill);
                }
                head.Children.Add(pills);
                sp.Children.Add(head);

                sp.Children.Add(new TextBlock
                {
                    Text = cached.Summary,
                    FontSize = 12,
                    FontWeight = FontWeights.Medium,
                    Foreground = UiFactory.Brush(p.TextPrimary),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 18.5
                });

                if (!string.IsNullOrWhiteSpace(cached.Reason))
                {
                    sp.Children.Add(new TextBlock
                    {
                        Text = "建议说明：" + cached.Reason,
                        FontSize = 11.5,
                        Foreground = UiFactory.Brush(p.TextSecondary),
                        TextWrapping = TextWrapping.Wrap,
                        LineHeight = 18,
                        Margin = new Thickness(0, 6, 0, 0)
                    });
                }

                sp.Children.Add(new TextBlock
                {
                    Text = string.Format("模型：{0}  ·  耗时 {1} ms（AI 建议仅供参考）", cached.ModelUsed, cached.ElapsedMs),
                    FontSize = 10.5,
                    Foreground = UiFactory.Brush(p.TextHint),
                    Margin = new Thickness(0, 7, 0, 0)
                });
            }
            else
            {
                DockPanel header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                Button cfgLink = UiFactory.CreateLinkButton(AppSettings.Current.IsAiConfigured() ? "切换模型" : "去配置");
                cfgLink.Click += delegate { OpenAiSettingsDialog(); };
                DockPanel.SetDock(cfgLink, Dock.Right);
                header.Children.Add(cfgLink);

                StackPanel labelRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                labelRow.Children.Add(FluentTheme.CreateVectorIcon(FluentTheme.IconSparkle, p.AccentSoftFg, 14, 1.8));
                labelRow.Children.Add(new TextBlock
                {
                    Text = "AI 智能顾问",
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = UiFactory.Brush(p.TextPrimary),
                    Margin = new Thickness(6, 0, 0, 0)
                });
                header.Children.Add(labelRow);
                sp.Children.Add(header);

                Button btnAnalyze = UiFactory.CreateIconButton(
                    FluentTheme.IconSparkle,
                    buttonText,
                    p.AccentSoftBg,
                    p.AccentSoftFg,
                    p.SelectedBorder,
                    p.AccentSoftFg);
                btnAnalyze.Click += delegate { onAnalyze(false); };
                sp.Children.Add(btnAnalyze);
            }

            card.Child = sp;
            parent.Children.Add(card);
        }

        private async void TriggerAiAnalysisForSelectedApp(bool forceRefresh)
        {
            InstalledApp app = _selectedApp;
            if (app == null) return;
            if (!AppSettings.Current.IsAiConfigured())
            {
                if (!OpenAiSettingsDialog()) return;
                if (!AppSettings.Current.IsAiConfigured()) return;
            }

            string key = "APP|" + app.Id;
            if (forceRefresh) AiAdvisor.RemoveCached(key);
            _analyzingCacheKey = key;
            RenderInspector();

            AiAdviceResult res = await Task.Run(delegate { return AiAdvisor.AnalyzeApp(app, forceRefresh); });

            if (string.Equals(_analyzingCacheKey, key, StringComparison.OrdinalIgnoreCase))
            {
                _analyzingCacheKey = string.Empty;
            }

            if (!res.Success)
            {
                ShowToast(res.ErrorMessage, true);
            }
            if (_selectedApp == app) RenderInspector();
        }

        private async void TriggerAiAnalysisForSelectedStartup(bool forceRefresh)
        {
            StartupItem item = _selectedStartup;
            if (item == null) return;
            if (!AppSettings.Current.IsAiConfigured())
            {
                if (!OpenAiSettingsDialog()) return;
                if (!AppSettings.Current.IsAiConfigured()) return;
            }

            string key = "STARTUP|" + item.Id;
            if (forceRefresh) AiAdvisor.RemoveCached(key);
            _analyzingCacheKey = key;
            RenderInspector();

            AiAdviceResult res = await Task.Run(delegate { return AiAdvisor.AnalyzeStartup(item, forceRefresh); });

            if (string.Equals(_analyzingCacheKey, key, StringComparison.OrdinalIgnoreCase))
            {
                _analyzingCacheKey = string.Empty;
            }

            if (!res.Success)
            {
                ShowToast(res.ErrorMessage, true);
            }
            if (_selectedStartup == item) RenderInspector();
        }

        private void AddDetailBox(StackPanel parent, string label, string value, string actionText, Action<Button> onAction)
        {
            ThemePalette p = FluentTheme.Palette;
            Border box = new Border
            {
                Background = UiFactory.Brush(p.SubtleBg),
                BorderBrush = UiFactory.Brush(p.SubtleBorder),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(11, 8, 11, 8),
                Margin = new Thickness(0, 0, 0, 9)
            };
            StackPanel sp = new StackPanel();
            DockPanel top = new DockPanel();
            if (!string.IsNullOrEmpty(actionText) && onAction != null)
            {
                Button link = UiFactory.CreateLinkButton(actionText);
                link.Click += delegate { onAction(link); };
                DockPanel.SetDock(link, Dock.Right);
                top.Children.Add(link);
            }
            top.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiFactory.Brush(p.TextMuted),
                VerticalAlignment = VerticalAlignment.Center
            });
            sp.Children.Add(top);

            sp.Children.Add(new TextBox
            {
                Text = value,
                IsReadOnly = true,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                FontSize = 11.5,
                Foreground = UiFactory.Brush(p.TextSecondary),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(-2, 4, 0, 0)
            });

            box.Child = sp;
            parent.Children.Add(box);
        }

        private void UpdateStartupTabBadge()
        {
            if (_startupTabBadgeText == null || _startupTabBadgeBorder == null) return;
            int enCount = _allStartups.Count(delegate(StartupItem s) { return s.IsEnabled; });
            _startupTabBadgeText.Text = enCount.ToString();
            _startupTabBadgeBorder.Visibility = _allStartups.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private ScrollViewer FindDescendantScrollViewer(DependencyObject root)
        {
            if (root == null) return null;
            if (root is ScrollViewer) return (ScrollViewer)root;
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                ScrollViewer found = FindDescendantScrollViewer(VisualTreeHelper.GetChild(root, i));
                if (found != null) return found;
            }
            return null;
        }

        private async Task ToggleStartupItemAsync(StartupItem item, bool enable)
        {
            if (!TryBeginBusyAction()) return;
            try
            {
                _loadingBar.Visibility = Visibility.Visible;
                SetStatus(string.Format("正在{0}自启项：{1}...", enable ? "启用" : "禁用", item.DisplayName));

                StartupActionResult res = await Task.Run(delegate
                {
                    return StartupManager.SetStartupEnabled(item, enable);
                });

                _loadingBar.Visibility = Visibility.Collapsed;
                if (res.Success)
                {
                    item.IsEnabled = enable;
                    SetStatus(item.DisplayName + " — " + res.Message);
                    ShowToast(string.Format("已{0} {1}", enable ? "启用" : "禁用", item.DisplayName));
                    UpdateStartupTabBadge();
                    UpdateStatTileCounts();
                    UpdateStatTileVisuals();

                    if (_startupFilter == StartupFilterMode.Enabled || _startupFilter == StartupFilterMode.Disabled)
                    {
                        ScrollViewer sv = FindDescendantScrollViewer(_mainListBox);
                        double offset = sv != null ? sv.VerticalOffset : 0;
                        ApplyFilterAndSort();
                        if (sv != null) sv.ScrollToVerticalOffset(offset);
                    }

                    if (_selectedStartup == item) RenderInspector();
                }
                else
                {
                    SetStatus("操作失败：" + res.Message);
                    ShowToast("操作失败：" + res.Message, true);
                }
            }
            finally
            {
                EndBusyAction();
            }
        }

        private async Task DeleteStartupItemFlowAsync(StartupItem item)
        {
            if (_isActionBusy)
            {
                ShowToast("当前有正在执行的操作，请稍候...", true);
                return;
            }

            string safetyNote = "删除前自动导出 .reg 注册表备份";
            if (item.Source == StartupSource.UserStartupFolder || item.Source == StartupSource.CommonStartupFolder)
                safetyNote = "快捷方式将移入回收站";
            else if (item.Source == StartupSource.ScheduledTask)
                safetyNote = "删除前自动导出 .xml 计划任务备份";

            string msg = string.Format(
                "确定要删除开机自启项“{0}”吗？\n\n• 来源：{1}\n• 安全保护：{2}",
                item.DisplayName,
                item.SourceLabel,
                safetyNote);

            if (MessageBox.Show(this, msg, "确认删除开机自启项", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            if (!TryBeginBusyAction()) return;
            try
            {
                _loadingBar.Visibility = Visibility.Visible;
                SetStatus("正在删除自启项：" + item.DisplayName + "...");

                StartupActionResult res = await Task.Run(delegate
                {
                    return StartupManager.DeleteStartupItem(item, true, true);
                });

                _loadingBar.Visibility = Visibility.Collapsed;
                if (res.Success)
                {
                    ScrollViewer sv = FindDescendantScrollViewer(_mainListBox);
                    double offset = sv != null ? sv.VerticalOffset : 0;

                    _allStartups.Remove(item);
                    if (_selectedStartup == item) _selectedStartup = null;
                    SetStatus(item.DisplayName + " — " + res.Message);
                    ShowToast("已删除 " + item.DisplayName);
                    UpdateStartupTabBadge();
                    UpdateStatTileCounts();
                    UpdateStatTileVisuals();
                    UpdateActionAlertBar();
                    ApplyFilterAndSort();
                    if (sv != null) sv.ScrollToVerticalOffset(offset);
                    RenderInspector();
                }
                else
                {
                    SetStatus("删除失败：" + res.Message);
                    ShowToast("删除失败：" + res.Message, true);
                }
            }
            finally
            {
                EndBusyAction();
            }
        }

        private async Task UninstallDesktopFlowAsync(InstalledApp app)
        {
            if (_isActionBusy)
            {
                ShowToast("当前有正在执行的操作，请稍候...", true);
                return;
            }

            MessageBoxResult dr = MessageBox.Show(
                this,
                "即将运行“" + app.DisplayName + "”自带的卸载程序。\n卸载结束后，Sweeply 将自动深度扫描其残留文件和注册表项。\n\n是否继续？",
                "卸载并深度扫描",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (dr != MessageBoxResult.Yes) return;

            if (!TryBeginBusyAction()) return;
            try
            {
                _loadingBar.Visibility = Visibility.Visible;
                SetStatus("正在运行 " + app.DisplayName + " 的官方卸载程序，请在弹出的窗口中完成卸载...");

                string err = string.Empty;
                bool ok = await Task.Run(delegate { return CleanupEngine.LaunchStandardUninstaller(app, out err); });
                _loadingBar.Visibility = Visibility.Collapsed;

                if (!ok)
                {
                    MessageBoxResult fallback = MessageBox.Show(
                        this,
                        err + "\n\n是否直接执行深度残留扫描与强制清理？",
                        "卸载程序未运行",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);
                    if (fallback == MessageBoxResult.Yes)
                    {
                        await ScanAndCleanRemnantsCoreAsync(app, true);
                    }
                    else if (!string.IsNullOrWhiteSpace(app.RegistryKeyPath) && !RemnantScanner.RegistryKeyExists(app.RegistryKeyPath))
                    {
                        await LoadAllDataAsync();
                    }
                    return;
                }

                SetStatus("官方卸载已完成，正在深度扫描残留文件与注册表...");
                await Task.Delay(1000);
                await ScanAndCleanRemnantsCoreAsync(app, true);
            }
            finally
            {
                EndBusyAction();
            }
        }

        private async Task UninstallAppxFlowAsync(InstalledApp app, bool removeProvisioned, bool allUsers)
        {
            if (_isActionBusy)
            {
                ShowToast("当前有正在执行的操作，请稍候...", true);
                return;
            }

            string extra = "";
            if (removeProvisioned) extra += "\n• 同时移除系统预装包（Provisioned Package）";
            if (allUsers) extra += "\n• 为所有用户移除";

            MessageBoxResult dr = MessageBox.Show(
                this,
                "确定要卸载“" + app.DisplayName + "”吗？" + extra + "\n\n卸载完成后将检查是否还有本地数据残留。",
                "确认卸载应用",
                MessageBoxButton.YesNo,
                app.IsWindowsInbox ? MessageBoxImage.Warning : MessageBoxImage.Question);
            if (dr != MessageBoxResult.Yes) return;

            if (!TryBeginBusyAction()) return;
            try
            {
                _loadingBar.Visibility = Visibility.Visible;
                SetStatus("正在卸载 " + app.DisplayName + "...");

                string err = string.Empty;
                bool ok = await Task.Run(delegate { return AppxScanner.UninstallAppx(app, removeProvisioned, allUsers, out err); });
                _loadingBar.Visibility = Visibility.Collapsed;

                if (!ok)
                {
                    MessageBox.Show(this, "卸载失败：\n" + err, "卸载失败", MessageBoxButton.OK, MessageBoxImage.Error);
                    SetStatus("卸载失败：" + app.DisplayName);
                    return;
                }

                SetStatus("已卸载 " + app.DisplayName + "，正在检查本地残留...");
                List<RemnantItem> remnants = await Task.Run(delegate { return RemnantScanner.ScanRemnants(app); });
                if (remnants.Count > 0)
                {
                    RemnantDialog dlg = new RemnantDialog(app, remnants);
                    dlg.Owner = this;
                    dlg.ShowDialog();
                }
                else
                {
                    ShowToast("已成功卸载 " + app.DisplayName + "（无残留数据）");
                }

                await LoadAllDataAsync();
            }
            finally
            {
                EndBusyAction();
            }
        }

        private async Task ScanAndCleanRemnantsAsync(InstalledApp app, bool forceRefreshAfterClose = false)
        {
            if (app == null) return;
            if (!TryBeginBusyAction()) return;
            try
            {
                await ScanAndCleanRemnantsCoreAsync(app, forceRefreshAfterClose);
            }
            finally
            {
                EndBusyAction();
            }
        }

        private async Task ScanAndCleanRemnantsCoreAsync(InstalledApp app, bool forceRefreshAfterClose)
        {
            _loadingBar.Visibility = Visibility.Visible;
            SetStatus("正在深度扫描 " + app.DisplayName + " 的残留目录、注册表、快捷方式、自启项、计划任务与 PATH...");

            List<RemnantItem> remnants = await Task.Run(delegate { return RemnantScanner.ScanRemnants(app); });
            _loadingBar.Visibility = Visibility.Collapsed;
            SetStatus(string.Format("深度扫描完成：发现 {0} 项残留。", remnants.Count));

            RemnantDialog dlg = new RemnantDialog(app, remnants);
            dlg.Owner = this;
            bool? res = dlg.ShowDialog();
            if (forceRefreshAfterClose || res == true || dlg.CleanupExecuted)
            {
                await LoadAllDataAsync();
                if (dlg.CleanupExecuted) ShowToast("残留清理已完成并刷新列表");
            }
        }
    }
}
