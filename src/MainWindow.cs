using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Sweeply
{
    public static class UiFactory
    {
        public static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        public static Border CreateCard()
        {
            return new Border
            {
                Background = Brushes.White,
                BorderBrush = Brush("#E2E8F0"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Effect = FluentTheme.SubtleCardShadow()
            };
        }

        public static Border CreatePill(string text, string bgHex, string fgHex)
        {
            return new Border
            {
                Background = Brush(bgHex),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 2.5, 8, 2.5),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brush(fgHex)
                }
            };
        }

        public static Border CreateDotPill(string text, string bgHex, string fgHex, string dotHex)
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = Brush(dotHex),
                Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            sp.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush(fgHex)
            });
            return new Border
            {
                Background = Brush(bgHex),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 3, 8, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Child = sp
            };
        }

        public static Border CreateIconPill(string iconPath, string text, string bgHex, string fgHex)
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            UIElement ico = FluentTheme.CreateVectorIcon(iconPath, fgHex, 13, 1.8);
            sp.Children.Add(ico);
            sp.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush(fgHex),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            return new Border
            {
                Background = Brush(bgHex),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 5, 10, 5),
                VerticalAlignment = VerticalAlignment.Center,
                Child = sp
            };
        }

        public static Button CreatePrimaryButton(string text)
        {
            return StyleButton(text, "#0067C0", "#FFFFFF", "#0067C0");
        }

        public static Button CreateDangerButton(string text)
        {
            return StyleButton(text, "#C42B1C", "#FFFFFF", "#C42B1C");
        }

        public static Button CreateAmberButton(string text)
        {
            return StyleButton(text, "#D97706", "#FFFFFF", "#D97706");
        }

        public static Button CreateSecondaryButton(string text)
        {
            return StyleButton(text, "#FFFFFF", "#1E293B", "#CBD5E1");
        }

        public static Button CreateIconButton(string iconPath, string text, string bgHex, string fgHex, string borderHex, string iconHex)
        {
            Button btn = StyleButton(string.Empty, bgHex, fgHex, borderHex);
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            UIElement ico = FluentTheme.CreateVectorIcon(iconPath, iconHex, 14, 1.8);
            sp.Children.Add(ico);
            TextBlock tb = new TextBlock
            {
                Text = text,
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            sp.Children.Add(tb);
            btn.Content = sp;
            btn.Tag = tb;
            return btn;
        }

        public static void SetIconButtonLabel(Button btn, string newText)
        {
            TextBlock tb = btn.Tag as TextBlock;
            if (tb != null) tb.Text = newText;
            else btn.Content = newText;
        }

        public static Button CreateLinkButton(string text)
        {
            return new Button
            {
                Content = text,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = Brush("#0067C0"),
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Padding = new Thickness(4, 1, 4, 1),
                Cursor = Cursors.Hand
            };
        }

        private static Button StyleButton(string text, string bgHex, string fgHex, string borderHex)
        {
            Button btn = new Button
            {
                Content = text,
                Background = Brush(bgHex),
                Foreground = Brush(fgHex),
                BorderBrush = Brush(borderHex),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 8, 14, 8),
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Cursor = Cursors.Hand
            };

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "bd";
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7.5));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);
            tpl.VisualTree = border;

            Trigger disabledTrigger = new Trigger { Property = Button.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.42));
            tpl.Triggers.Add(disabledTrigger);

            Trigger hoverTrigger = new Trigger { Property = Button.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.88));
            tpl.Triggers.Add(hoverTrigger);

            Trigger pressTrigger = new Trigger { Property = Button.IsPressedProperty, Value = true };
            pressTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.78));
            tpl.Triggers.Add(pressTrigger);

            btn.Template = tpl;
            return btn;
        }
    }

    public class MainWindow : Window
    {
        private enum FilterMode
        {
            All,
            Desktop,
            Broken,
            StoreApp,
            WindowsInbox
        }

        private class StatTile
        {
            public FilterMode Mode;
            public Border Card;
            public Border AccentTop;
            public TextBlock CountText;
            public TextBlock SubText;
            public string ActiveBorderHex;
            public string ActiveBgHex;
        }

        private List<InstalledApp> _allApps = new List<InstalledApp>();
        private List<InstalledApp> _filteredApps = new List<InstalledApp>();
        private FilterMode _currentFilter = FilterMode.All;
        private InstalledApp _selectedApp;

        private readonly ListBox _appListBox;
        private readonly TextBox _searchBox;
        private readonly Button _clearSearchBtn;
        private readonly ComboBox _sortCombo;
        private readonly TextBlock _listCountText;
        private readonly TextBlock _statusText;
        private readonly ProgressBar _loadingBar;
        private readonly StackPanel _inspectorContent;
        private readonly List<StatTile> _statTiles = new List<StatTile>();

        public MainWindow()
        {
            Title = "Sweeply — Windows 应用卸载与深度残留清理";
            Width = 1220;
            Height = 790;
            MinWidth = 960;
            MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = UiFactory.Brush("#F4F6FB");
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            FluentTheme.ApplyWindowChrome(this, "#FFFFFF");

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Stat Filter Tiles
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Split workspace
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

            // ===== Row 0: Seamless White Header =====
            Border header = new Border
            {
                Background = Brushes.White,
                BorderBrush = UiFactory.Brush("#E6ECF4"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(22, 12, 22, 14)
            };
            DockPanel headerDock = new DockPanel();

            StackPanel brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            UIElement logo = FluentTheme.CreateBrandLogo(38);
            Border logoWrap = new Border { Margin = new Thickness(0, 0, 13, 0), Child = logo };
            brand.Children.Add(logoWrap);

            StackPanel titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            StackPanel nameRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            nameRow.Children.Add(new TextBlock
            {
                Text = "Sweeply",
                FontSize = 19,
                FontWeight = FontWeights.Bold,
                Foreground = UiFactory.Brush("#0F172A")
            });
            Border verPill = UiFactory.CreatePill("轻扫卸载", "#EFF6FF", "#0284C7");
            verPill.Margin = new Thickness(8, 1, 0, 0);
            nameRow.Children.Add(verPill);
            titleStack.Children.Add(nameRow);

            titleStack.Children.Add(new TextBlock
            {
                Text = "桌面应用 · 失效残留清理 · Microsoft Store · Windows 自带应用",
                FontSize = 11.5,
                Foreground = UiFactory.Brush("#64748B"),
                Margin = new Thickness(0, 2, 0, 0)
            });
            brand.Children.Add(titleStack);
            DockPanel.SetDock(brand, Dock.Left);
            headerDock.Children.Add(brand);

            StackPanel topActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };

            if (CleanupEngine.IsCurrentProcessAdmin())
            {
                Border adminBadge = UiFactory.CreateIconPill(FluentTheme.IconShield, "管理员模式", "#DCFCE7", "#166534");
                adminBadge.Margin = new Thickness(0, 0, 10, 0);
                topActions.Children.Add(adminBadge);
            }
            else
            {
                Button btnAdmin = UiFactory.CreateIconButton(FluentTheme.IconShield, "管理员重启", "#FFFFFF", "#334155", "#CBD5E1", "#475569");
                btnAdmin.Margin = new Thickness(0, 0, 10, 0);
                btnAdmin.Click += delegate
                {
                    if (CleanupEngine.RestartAsAdmin())
                    {
                        Application.Current.Shutdown();
                    }
                };
                topActions.Children.Add(btnAdmin);
            }

            Button btnBackupDir = UiFactory.CreateIconButton(FluentTheme.IconFolder, "备份目录", "#FFFFFF", "#334155", "#CBD5E1", "#475569");
            btnBackupDir.Margin = new Thickness(0, 0, 10, 0);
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

            Button btnRefresh = UiFactory.CreateIconButton(FluentTheme.IconRefresh, "刷新扫描", "#0067C0", "#FFFFFF", "#0067C0", "#FFFFFF");
            btnRefresh.Click += async delegate { await LoadAllAppsAsync(); };
            topActions.Children.Add(btnRefresh);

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

            AddStatTile(kpiGrid, 0, FilterMode.All, "全部应用", "已安装总览", "#0067C0", "#EFF6FF");
            AddStatTile(kpiGrid, 2, FilterMode.Desktop, "桌面应用", "Win32 / MSI", "#2563EB", "#EFF6FF");
            AddStatTile(kpiGrid, 4, FilterMode.Broken, "失效残留", "系统洁净", "#D97706", "#FFFBEB");
            AddStatTile(kpiGrid, 6, FilterMode.StoreApp, "Store 应用", "Microsoft Store", "#0D9488", "#F0FDFA");
            AddStatTile(kpiGrid, 8, FilterMode.WindowsInbox, "Windows 自带", "内置预装组件", "#7C3AED", "#FAF5FF");

            Grid.SetRow(kpiGrid, 1);
            root.Children.Add(kpiGrid);

            // ===== Row 2: Main Split (Left App List + Right Inspector) =====
            Grid mainGrid = new Grid { Margin = new Thickness(22, 0, 22, 14) };
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.68, GridUnitType.Star) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star), MinWidth = 360 });

            // Left Card: Search Bar + Sticky Header + Virtualized App List
            Border listCard = UiFactory.CreateCard();
            Grid listLayout = new Grid();
            listLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Search & Sort
            listLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Column headers
            listLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // List

            // Search + Sort toolbar inside left card
            Border searchHeader = new Border
            {
                Padding = new Thickness(14, 11, 14, 11),
                BorderBrush = UiFactory.Brush("#F1F5F9"),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            DockPanel searchDock = new DockPanel();

            StackPanel rightControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _listCountText = new TextBlock
            {
                Text = "0 项",
                FontSize = 11.5,
                Foreground = UiFactory.Brush("#94A3B8"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
            rightControls.Children.Add(_listCountText);

            _sortCombo = new ComboBox
            {
                Width = 136,
                Height = 32,
                VerticalContentAlignment = VerticalAlignment.Center,
                FontSize = 12
            };
            _sortCombo.Items.Add("失效残留优先");
            _sortCombo.Items.Add("名称 A - Z");
            _sortCombo.Items.Add("体积从大到小");
            _sortCombo.Items.Add("安装日期最新");
            _sortCombo.SelectedIndex = 0;
            _sortCombo.SelectionChanged += delegate { ApplyFilterAndSort(); };
            rightControls.Children.Add(_sortCombo);
            DockPanel.SetDock(rightControls, Dock.Right);
            searchDock.Children.Add(rightControls);

            // Fluent Search Input
            Border searchBorder = new Border
            {
                Background = UiFactory.Brush("#F8FAFC"),
                BorderBrush = UiFactory.Brush("#E2E8F0"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7.5),
                Height = 34,
                Margin = new Thickness(0, 0, 12, 0)
            };
            Grid sg = new Grid();
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            UIElement magIcon = FluentTheme.CreateVectorIcon(FluentTheme.IconSearch, "#94A3B8", 14, 1.8);
            Border magWrap = new Border { Margin = new Thickness(10, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Child = magIcon };
            Grid.SetColumn(magWrap, 0);
            sg.Children.Add(magWrap);

            TextBlock searchHint = new TextBlock
            {
                Text = "搜索应用名称、发布者、包名或安装路径...",
                Foreground = UiFactory.Brush("#94A3B8"),
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 0, 0),
                IsHitTestVisible = false
            };
            Grid.SetColumn(searchHint, 1);
            sg.Children.Add(searchHint);

            _searchBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                VerticalContentAlignment = VerticalAlignment.Center,
                FontSize = 12.5,
                Foreground = UiFactory.Brush("#0F172A"),
                CaretBrush = UiFactory.Brush("#0067C0")
            };
            _searchBox.GotFocus += delegate
            {
                searchBorder.Background = Brushes.White;
                searchBorder.BorderBrush = UiFactory.Brush("#0067C0");
            };
            _searchBox.LostFocus += delegate
            {
                searchBorder.Background = UiFactory.Brush("#F8FAFC");
                searchBorder.BorderBrush = UiFactory.Brush("#E2E8F0");
            };
            _searchBox.TextChanged += delegate
            {
                bool empty = string.IsNullOrEmpty(_searchBox.Text);
                searchHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                _clearSearchBtn.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
                ApplyFilterAndSort();
            };
            Grid.SetColumn(_searchBox, 1);
            sg.Children.Add(_searchBox);

            _clearSearchBtn = new Button
            {
                Content = "×",
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = UiFactory.Brush("#94A3B8"),
                FontSize = 15,
                Padding = new Thickness(8, 0, 10, 2),
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed
            };
            _clearSearchBtn.Click += delegate { _searchBox.Text = string.Empty; _searchBox.Focus(); };
            Grid.SetColumn(_clearSearchBtn, 2);
            sg.Children.Add(_clearSearchBtn);

            searchBorder.Child = sg;
            searchDock.Children.Add(searchBorder);
            searchHeader.Child = searchDock;
            Grid.SetRow(searchHeader, 0);
            listLayout.Children.Add(searchHeader);

            // Sticky table column header
            Border colHeader = new Border
            {
                Background = UiFactory.Brush("#FAFBFE"),
                BorderBrush = UiFactory.Brush("#F1F5F9"),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(20, 7, 22, 7)
            };
            Grid chGrid = new Grid();
            chGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            chGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
            chGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
            chGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });

            chGrid.Children.Add(MakeColLabel("应用名称", HorizontalAlignment.Left, 0));
            chGrid.Children.Add(MakeColLabel("类型", HorizontalAlignment.Center, 1));
            chGrid.Children.Add(MakeColLabel("安装日期", HorizontalAlignment.Right, 2));
            chGrid.Children.Add(MakeColLabel("大小", HorizontalAlignment.Right, 3));
            colHeader.Child = chGrid;
            Grid.SetRow(colHeader, 1);
            listLayout.Children.Add(colHeader);

            // Virtualized App ListBox with Fluent rounded selection
            _appListBox = new ListBox
            {
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Padding = new Thickness(4, 6, 4, 6),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                ItemTemplate = BuildAppItemTemplate()
            };
            object itemStyle = Application.Current != null ? Application.Current.TryFindResource("AppListItemStyle") : null;
            if (itemStyle is Style)
            {
                _appListBox.ItemContainerStyle = (Style)itemStyle;
            }
            VirtualizingStackPanel.SetIsVirtualizing(_appListBox, true);
            VirtualizingStackPanel.SetVirtualizationMode(_appListBox, VirtualizationMode.Recycling);
            ScrollViewer.SetHorizontalScrollBarVisibility(_appListBox, ScrollBarVisibility.Disabled);

            _appListBox.SelectionChanged += delegate
            {
                _selectedApp = _appListBox.SelectedItem as InstalledApp;
                RenderInspector();
            };
            _appListBox.MouseDoubleClick += delegate
            {
                if (_selectedApp != null && _selectedApp.IsBroken)
                {
                    ScanAndCleanRemnantsAsync(_selectedApp);
                }
            };
            _appListBox.ContextMenu = BuildContextMenu();

            Grid.SetRow(_appListBox, 2);
            listLayout.Children.Add(_appListBox);
            listCard.Child = listLayout;
            Grid.SetColumn(listCard, 0);
            mainGrid.Children.Add(listCard);

            // Right Card: Polished Detail Inspector
            Border inspectorCard = UiFactory.CreateCard();
            ScrollViewer inspectorScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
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
                Background = Brushes.White,
                BorderBrush = UiFactory.Brush("#E6ECF4"),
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
                Foreground = UiFactory.Brush("#0067C0"),
                Background = UiFactory.Brush("#E2E8F0"),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(_loadingBar, Dock.Right);
            footerDock.Children.Add(_loadingBar);

            _statusText = new TextBlock
            {
                Text = "准备就绪",
                FontSize = 11.5,
                Foreground = UiFactory.Brush("#64748B"),
                VerticalAlignment = VerticalAlignment.Center
            };
            footerDock.Children.Add(_statusText);
            footer.Child = footerDock;
            Grid.SetRow(footer, 3);
            root.Children.Add(footer);

            Content = root;
            RenderInspector();
            UpdateStatTileVisuals();

            Loaded += async delegate { await LoadAllAppsAsync(); };
        }

        private TextBlock MakeColLabel(string text, HorizontalAlignment align, int col)
        {
            TextBlock tb = new TextBlock
            {
                Text = text,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiFactory.Brush("#94A3B8"),
                HorizontalAlignment = align
            };
            Grid.SetColumn(tb, col);
            return tb;
        }

        private void AddStatTile(Grid grid, int col, FilterMode mode, string title, string sub, string accentHex, string activeBgHex)
        {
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
                Foreground = UiFactory.Brush("#0F172A")
            };
            TextBlock titleTb = new TextBlock
            {
                Text = title,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiFactory.Brush("#334155"),
                Margin = new Thickness(0, 2, 0, 0)
            };
            TextBlock subTb = new TextBlock
            {
                Text = sub,
                FontSize = 10.5,
                Foreground = UiFactory.Brush("#94A3B8"),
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
                Background = Brushes.White,
                BorderBrush = UiFactory.Brush("#E2E8F0"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Cursor = Cursors.Hand,
                Effect = FluentTheme.SubtleCardShadow(),
                Child = outer
            };

            StatTile tile = new StatTile
            {
                Mode = mode,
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
                _currentFilter = mode;
                UpdateStatTileVisuals();
                ApplyFilterAndSort();
            };
            card.MouseEnter += delegate
            {
                if (_currentFilter != mode) card.BorderBrush = UiFactory.Brush("#CBD5E1");
            };
            card.MouseLeave += delegate
            {
                UpdateStatTileVisuals();
            };

            Grid.SetColumn(card, col);
            grid.Children.Add(card);
        }

        private void UpdateStatTileVisuals()
        {
            bool hasBroken = _allApps.Any(delegate(InstalledApp a) { return a.IsBroken; });

            for (int i = 0; i < _statTiles.Count; i++)
            {
                StatTile t = _statTiles[i];
                bool active = (t.Mode == _currentFilter);

                if (t.Mode == FilterMode.Broken)
                {
                    if (hasBroken)
                    {
                        t.CountText.Foreground = UiFactory.Brush("#B45309");
                        t.SubText.Text = "发现可清理僵尸项";
                        t.SubText.Foreground = UiFactory.Brush("#D97706");
                    }
                    else
                    {
                        t.CountText.Foreground = UiFactory.Brush("#15803D");
                        t.SubText.Text = "系统洁净无残留";
                        t.SubText.Foreground = UiFactory.Brush("#16A34A");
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
                    t.Card.Background = (t.Mode == FilterMode.Broken && hasBroken) ? UiFactory.Brush("#FFFDF5") : Brushes.White;
                    t.Card.BorderBrush = (t.Mode == FilterMode.Broken && hasBroken) ? UiFactory.Brush("#FCD34D") : UiFactory.Brush("#E2E8F0");
                    t.AccentTop.Visibility = Visibility.Collapsed;
                }
            }
        }

        private ContextMenu BuildContextMenu()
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
                else if (_selectedApp.IsBroken)
                {
                    ScanAndCleanRemnantsAsync(_selectedApp);
                }
                else
                {
                    await UninstallDesktopFlowAsync(_selectedApp);
                }
            };

            MenuItem miScan = new MenuItem { Header = "仅深度扫描残留项" };
            miScan.Click += delegate { if (_selectedApp != null) ScanAndCleanRemnantsAsync(_selectedApp); };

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
                    try { Clipboard.SetText(txt); } catch { }
                }
            };

            cm.Items.Add(miUninst);
            cm.Items.Add(miScan);
            cm.Items.Add(new Separator());
            cm.Items.Add(miOpenDir);
            cm.Items.Add(miCopy);
            return cm;
        }

        private DataTemplate BuildAppItemTemplate()
        {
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
                "    <TextBlock Text=\"{Binding DisplayName}\" FontSize=\"13.5\" FontWeight=\"SemiBold\" Foreground=\"#0F172A\" TextTrimming=\"CharacterEllipsis\"/>" +
                "    <TextBlock Text=\"{Binding Subtitle}\" FontSize=\"11.5\" Foreground=\"#64748B\" Margin=\"0,4,0,0\" TextTrimming=\"CharacterEllipsis\"/>" +
                "  </StackPanel>" +
                "  <Border Grid.Column=\"2\" CornerRadius=\"6\" Padding=\"8,3\" VerticalAlignment=\"Center\" HorizontalAlignment=\"Center\">" +
                "    <Border.Style>" +
                "      <Style TargetType=\"Border\">" +
                "        <Setter Property=\"Background\" Value=\"#EFF6FF\"/>" +
                "        <Style.Triggers>" +
                "          <DataTrigger Binding=\"{Binding Category}\" Value=\"Broken\">" +
                "            <Setter Property=\"Background\" Value=\"#FEF3C7\"/>" +
                "          </DataTrigger>" +
                "          <DataTrigger Binding=\"{Binding Category}\" Value=\"StoreApp\">" +
                "            <Setter Property=\"Background\" Value=\"#CCFBF1\"/>" +
                "          </DataTrigger>" +
                "          <DataTrigger Binding=\"{Binding Category}\" Value=\"WindowsInbox\">" +
                "            <Setter Property=\"Background\" Value=\"#F3E8FF\"/>" +
                "          </DataTrigger>" +
                "          <DataTrigger Binding=\"{Binding IsSystemProtected}\" Value=\"True\">" +
                "            <Setter Property=\"Background\" Value=\"#F1F5F9\"/>" +
                "          </DataTrigger>" +
                "        </Style.Triggers>" +
                "      </Style>" +
                "    </Border.Style>" +
                "    <TextBlock Text=\"{Binding CategoryBadge}\" FontSize=\"10.5\" FontWeight=\"SemiBold\">" +
                "      <TextBlock.Style>" +
                "        <Style TargetType=\"TextBlock\">" +
                "          <Setter Property=\"Foreground\" Value=\"#0369A1\"/>" +
                "          <Style.Triggers>" +
                "            <DataTrigger Binding=\"{Binding Category}\" Value=\"Broken\">" +
                "              <Setter Property=\"Foreground\" Value=\"#B45309\"/>" +
                "            </DataTrigger>" +
                "            <DataTrigger Binding=\"{Binding Category}\" Value=\"StoreApp\">" +
                "              <Setter Property=\"Foreground\" Value=\"#0F766E\"/>" +
                "            </DataTrigger>" +
                "            <DataTrigger Binding=\"{Binding Category}\" Value=\"WindowsInbox\">" +
                "              <Setter Property=\"Foreground\" Value=\"#7E22CE\"/>" +
                "            </DataTrigger>" +
                "            <DataTrigger Binding=\"{Binding IsSystemProtected}\" Value=\"True\">" +
                "              <Setter Property=\"Foreground\" Value=\"#64748B\"/>" +
                "            </DataTrigger>" +
                "          </Style.Triggers>" +
                "        </Style>" +
                "      </TextBlock.Style>" +
                "    </TextBlock>" +
                "  </Border>" +
                "  <TextBlock Grid.Column=\"3\" Text=\"{Binding InstallDateText}\" FontSize=\"11.5\" Foreground=\"#64748B\" VerticalAlignment=\"Center\" HorizontalAlignment=\"Right\"/>" +
                "  <TextBlock Grid.Column=\"4\" Text=\"{Binding SizeText}\" FontSize=\"12\" FontWeight=\"SemiBold\" Foreground=\"#334155\" VerticalAlignment=\"Center\" HorizontalAlignment=\"Right\"/>" +
                "</Grid>" +
                "</DataTemplate>";

            return (DataTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        private async Task LoadAllAppsAsync()
        {
            _loadingBar.Visibility = Visibility.Visible;
            _statusText.Text = "正在全面扫描桌面应用、失效残留、Microsoft Store 及 Windows 自带应用...";

            List<InstalledApp> desktop = null;
            List<InstalledApp> appx = null;

            await Task.Run(delegate
            {
                desktop = RegistryScanner.ScanDesktopApps();
                appx = AppxScanner.ScanAppxPackages();
            });

            _allApps = new List<InstalledApp>();
            if (desktop != null) _allApps.AddRange(desktop);
            if (appx != null) _allApps.AddRange(appx);

            int desktopCount = _allApps.Count(delegate(InstalledApp a) { return a.Category == AppCategory.Desktop; });
            int brokenCount = _allApps.Count(delegate(InstalledApp a) { return a.Category == AppCategory.Broken; });
            int storeCount = _allApps.Count(delegate(InstalledApp a) { return a.Category == AppCategory.StoreApp; });
            int inboxCount = _allApps.Count(delegate(InstalledApp a) { return a.Category == AppCategory.WindowsInbox; });

            SetTileCount(FilterMode.All, _allApps.Count);
            SetTileCount(FilterMode.Desktop, desktopCount);
            SetTileCount(FilterMode.Broken, brokenCount);
            SetTileCount(FilterMode.StoreApp, storeCount);
            SetTileCount(FilterMode.WindowsInbox, inboxCount);

            UpdateStatTileVisuals();
            ApplyFilterAndSort();

            _loadingBar.Visibility = Visibility.Collapsed;
            _statusText.Text = string.Format(
                "扫描完成 · 共 {0} 个应用（桌面 {1} · Store {2} · Windows 自带 {3} · 失效残留 {4}）",
                _allApps.Count, desktopCount, storeCount, inboxCount, brokenCount);

            // Background high-quality icon extraction
            List<InstalledApp> snapshot = new List<InstalledApp>(_allApps);
            await Task.Run(delegate
            {
                for (int i = 0; i < snapshot.Count; i++)
                {
                    InstalledApp app = snapshot[i];
                    if (app.IconLoaded) continue;
                    app.IconLoaded = true;
                    ImageSource icon = IconHelper.LoadAppIcon(app);
                    if (icon != null)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            app.IconImage = icon;
                            if (_selectedApp == app) RenderInspector();
                        }));
                    }
                }
            });
        }

        private void SetTileCount(FilterMode mode, int count)
        {
            for (int i = 0; i < _statTiles.Count; i++)
            {
                if (_statTiles[i].Mode == mode)
                {
                    _statTiles[i].CountText.Text = count.ToString();
                    break;
                }
            }
        }

        private void ApplyFilterAndSort()
        {
            string query = (_searchBox != null ? _searchBox.Text : string.Empty).Trim();
            IEnumerable<InstalledApp> q = _allApps;

            switch (_currentFilter)
            {
                case FilterMode.Desktop:
                    q = q.Where(delegate(InstalledApp a) { return a.Category == AppCategory.Desktop; });
                    break;
                case FilterMode.Broken:
                    q = q.Where(delegate(InstalledApp a) { return a.Category == AppCategory.Broken; });
                    break;
                case FilterMode.StoreApp:
                    q = q.Where(delegate(InstalledApp a) { return a.Category == AppCategory.StoreApp; });
                    break;
                case FilterMode.WindowsInbox:
                    q = q.Where(delegate(InstalledApp a) { return a.Category == AppCategory.WindowsInbox; });
                    break;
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

            int sortIdx = _sortCombo != null ? _sortCombo.SelectedIndex : 0;
            if (sortIdx == 0)
            {
                q = q.OrderByDescending(delegate(InstalledApp a) { return a.IsBroken ? 1 : 0; })
                     .ThenBy(delegate(InstalledApp a) { return a.DisplayName; }, StringComparer.CurrentCultureIgnoreCase);
            }
            else if (sortIdx == 1)
            {
                q = q.OrderBy(delegate(InstalledApp a) { return a.DisplayName; }, StringComparer.CurrentCultureIgnoreCase);
            }
            else if (sortIdx == 2)
            {
                q = q.OrderByDescending(delegate(InstalledApp a) { return a.SizeKb; })
                     .ThenBy(delegate(InstalledApp a) { return a.DisplayName; }, StringComparer.CurrentCultureIgnoreCase);
            }
            else if (sortIdx == 3)
            {
                q = q.OrderByDescending(delegate(InstalledApp a) { return a.InstallDateRaw ?? string.Empty; })
                     .ThenBy(delegate(InstalledApp a) { return a.DisplayName; }, StringComparer.CurrentCultureIgnoreCase);
            }

            _filteredApps = q.ToList();
            _appListBox.ItemsSource = _filteredApps;
            if (_listCountText != null)
            {
                _listCountText.Text = string.Format("显示 {0} / {1} 项", _filteredApps.Count, _allApps.Count);
            }

            if (_selectedApp != null && !_filteredApps.Contains(_selectedApp))
            {
                _selectedApp = null;
                RenderInspector();
            }
        }

        private void RenderInspector()
        {
            _inspectorContent.Children.Clear();

            if (_selectedApp == null)
            {
                StackPanel empty = new StackPanel
                {
                    Margin = new Thickness(24, 72, 24, 24),
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                Border logoWrap = new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Child = FluentTheme.CreateBrandLogo(54)
                };
                empty.Children.Add(logoWrap);
                empty.Children.Add(new TextBlock
                {
                    Text = "选择左侧应用查看详情",
                    FontSize = 15.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = UiFactory.Brush("#1E293B"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 16, 0, 6)
                });
                empty.Children.Add(new TextBlock
                {
                    Text = "点击任意应用即可卸载、扫描残留目录与注册表，\n或移除不需要的 Windows 自带应用。",
                    FontSize = 12,
                    Foreground = UiFactory.Brush("#64748B"),
                    TextAlignment = TextAlignment.Center,
                    LineHeight = 19
                });

                Border tipsCard = new Border
                {
                    Background = UiFactory.Brush("#F8FAFC"),
                    BorderBrush = UiFactory.Brush("#E2E8F0"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(14, 12, 14, 12),
                    Margin = new Thickness(0, 22, 0, 0)
                };
                StackPanel tipList = new StackPanel();
                tipList.Children.Add(MakeTipLine("• 卸载后自动扫描空目录、GUID 注册表与用户数据"));
                tipList.Children.Add(MakeTipLine("• 文件优先进回收站，注册表自动导出 .reg 备份"));
                tipList.Children.Add(MakeTipLine("• 右键列表项可快速定位目录或扫描残留"));
                tipsCard.Child = tipList;
                empty.Children.Add(tipsCard);

                _inspectorContent.Children.Add(empty);
                return;
            }

            InstalledApp app = _selectedApp;

            // Hero Header with subtle category-tinted gradient
            string heroTopHex = "#F0F7FF";
            string badgeBg = "#DBEAFE", badgeFg = "#1D4ED8", dotHex = "#3B82F6";
            if (app.IsBroken) { heroTopHex = "#FFFBEB"; badgeBg = "#FEF3C7"; badgeFg = "#B45309"; dotHex = "#F59E0B"; }
            else if (app.IsSystemProtected) { heroTopHex = "#F8FAFC"; badgeBg = "#E2E8F0"; badgeFg = "#475569"; dotHex = "#64748B"; }
            else if (app.Category == AppCategory.WindowsInbox) { heroTopHex = "#FAF5FF"; badgeBg = "#F3E8FF"; badgeFg = "#7E22CE"; dotHex = "#A855F7"; }
            else if (app.Category == AppCategory.StoreApp) { heroTopHex = "#F0FDFA"; badgeBg = "#CCFBF1"; badgeFg = "#0F766E"; dotHex = "#14B8A6"; }

            LinearGradientBrush heroGrad = new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString(heroTopHex),
                Colors.White,
                new Point(0, 0),
                new Point(0, 1));
            heroGrad.Freeze();

            Border hero = new Border
            {
                Background = heroGrad,
                BorderBrush = UiFactory.Brush("#F1F5F9"),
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
                Background = Brushes.White,
                BorderBrush = UiFactory.Brush("#E2E8F0"),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Effect = FluentTheme.SubtleCardShadow()
            };
            Grid iconInner = new Grid();
            if (app.IconImage != null)
            {
                Image img = new Image
                {
                    Source = app.IconImage,
                    Width = 38,
                    Height = 38,
                    Stretch = Stretch.Uniform
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                iconInner.Children.Add(img);
            }
            else
            {
                iconTile.Background = UiFactory.Brush(app.MonogramBg);
                iconInner.Children.Add(new TextBlock
                {
                    Text = app.Monogram,
                    FontSize = 20,
                    FontWeight = FontWeights.Bold,
                    Foreground = UiFactory.Brush(app.MonogramFg),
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
                Text = app.DisplayName,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Foreground = UiFactory.Brush("#0F172A"),
                TextWrapping = TextWrapping.Wrap
            });
            nameStack.Children.Add(new TextBlock
            {
                Text = app.Publisher,
                FontSize = 12,
                Foreground = UiFactory.Brush("#64748B"),
                Margin = new Thickness(0, 3, 0, 7),
                TextWrapping = TextWrapping.Wrap
            });
            Border pill = UiFactory.CreateDotPill(app.CategoryBadge, badgeBg, badgeFg, dotHex);
            pill.HorizontalAlignment = HorizontalAlignment.Left;
            nameStack.Children.Add(pill);

            Grid.SetColumn(nameStack, 1);
            headGrid.Children.Add(nameStack);
            hero.Child = headGrid;
            _inspectorContent.Children.Add(hero);

            // Body section with clean padding
            StackPanel body = new StackPanel { Margin = new Thickness(18, 14, 18, 18) };

            // 2x2 Quick Stat Grid
            Grid metaGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metaGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            metaGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            metaGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            AddMetaChip(metaGrid, 0, 0, "版本", app.Version);
            AddMetaChip(metaGrid, 0, 2, "预估体积", app.SizeText);
            AddMetaChip(metaGrid, 2, 0, "安装日期", app.InstallDateText);
            AddMetaChip(metaGrid, 2, 2, "来源", app.IsAppx ? (app.IsWindowsInbox ? "Windows 内置" : "Microsoft Store") : app.RegistryHiveLabel);
            body.Children.Add(metaGrid);

            // Contextual Banner
            if (app.IsBroken)
            {
                AddInfoBanner(body, FluentTheme.IconWarning, "#FFFBEB", "#FCD34D", "#92400E",
                    "失效残留：" + app.BrokenReason + "。\n下方体积仅是注册表历史估算值，可直接深度扫描并彻底清除空目录与注册表。");
            }
            else if (app.IsSystemProtected)
            {
                AddInfoBanner(body, FluentTheme.IconLock, "#F8FAFC", "#CBD5E1", "#475569",
                    "Windows 核心系统组件，已受保护禁止卸载，避免影响开始菜单、设置或系统安全。");
            }
            else if (app.Category == AppCategory.WindowsInbox)
            {
                AddInfoBanner(body, FluentTheme.IconSparkle, "#FAF5FF", "#E9D5FF", "#6B21A8",
                    "Windows 自带预装应用。卸载后如需恢复，通常可在 Microsoft Store 重新安装。");
            }

            // Primary & Secondary Action Buttons
            StackPanel actions = new StackPanel { Margin = new Thickness(0, 2, 0, 16) };

            if (app.IsAppx)
            {
                CheckBox chkProv = new CheckBox
                {
                    Content = "同时移除系统预装包（防止新建用户装回，需管理员）",
                    FontSize = 11.8,
                    Foreground = UiFactory.Brush("#334155"),
                    Margin = new Thickness(0, 0, 0, 7),
                    IsChecked = false,
                    Visibility = app.IsWindowsInbox ? Visibility.Visible : Visibility.Collapsed
                };
                CheckBox chkAllUsers = new CheckBox
                {
                    Content = "为本机所有用户卸载（需管理员）",
                    FontSize = 11.8,
                    Foreground = UiFactory.Brush("#334155"),
                    Margin = new Thickness(0, 0, 0, 12),
                    IsChecked = false
                };
                if (!app.IsSystemProtected)
                {
                    actions.Children.Add(chkProv);
                    actions.Children.Add(chkAllUsers);
                }

                Button btnUninstAppx = UiFactory.CreateIconButton(
                    FluentTheme.IconTrash,
                    app.IsWindowsInbox ? "卸载 Windows 自带应用" : "卸载 Store 应用",
                    "#C42B1C", "#FFFFFF", "#C42B1C", "#FFFFFF");
                btnUninstAppx.IsEnabled = !app.IsSystemProtected;
                btnUninstAppx.Margin = new Thickness(0, 0, 0, 8);
                btnUninstAppx.Click += async delegate
                {
                    await UninstallAppxFlowAsync(app, chkProv.IsChecked == true, chkAllUsers.IsChecked == true);
                };
                actions.Children.Add(btnUninstAppx);

                Button btnScanAppx = UiFactory.CreateIconButton(
                    FluentTheme.IconSparkle, "扫描本地残留数据",
                    "#FFFFFF", "#1E293B", "#CBD5E1", "#0067C0");
                btnScanAppx.Click += delegate { ScanAndCleanRemnantsAsync(app); };
                actions.Children.Add(btnScanAppx);
            }
            else if (app.IsBroken)
            {
                Button btnDeepClean = UiFactory.CreateIconButton(
                    FluentTheme.IconSparkle, "深度扫描并彻底清理残留",
                    "#D97706", "#FFFFFF", "#D97706", "#FFFFFF");
                btnDeepClean.Click += delegate { ScanAndCleanRemnantsAsync(app); };
                actions.Children.Add(btnDeepClean);
            }
            else
            {
                Button btnUninst = UiFactory.CreateIconButton(
                    FluentTheme.IconTrash, "卸载并深度扫描残留",
                    "#C42B1C", "#FFFFFF", "#C42B1C", "#FFFFFF");
                btnUninst.Margin = new Thickness(0, 0, 0, 8);
                btnUninst.Click += async delegate { await UninstallDesktopFlowAsync(app); };
                actions.Children.Add(btnUninst);

                Button btnScanOnly = UiFactory.CreateIconButton(
                    FluentTheme.IconSparkle, "仅深度扫描残留项",
                    "#FFFFFF", "#1E293B", "#CBD5E1", "#0067C0");
                btnScanOnly.Click += delegate { ScanAndCleanRemnantsAsync(app); };
                actions.Children.Add(btnScanOnly);
            }
            body.Children.Add(actions);

            // Technical Detail Cards
            if (!string.IsNullOrWhiteSpace(app.PrimaryLocation))
            {
                AddDetailBox(body, "安装目录", app.PrimaryLocation, "打开目录", delegate(Button btn)
                {
                    if (Directory.Exists(app.PrimaryLocation))
                    {
                        try { Process.Start("explorer.exe", "\"" + app.PrimaryLocation + "\""); } catch { }
                    }
                    else
                    {
                        MessageBox.Show(this, "目录已不存在：" + app.PrimaryLocation, "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                });
            }

            if (!string.IsNullOrWhiteSpace(app.RegistryKeyPath))
            {
                AddDetailBox(body, "注册表位置", app.RegistryKeyPath, "复制", CopyWithFeedback(app.RegistryKeyPath));
            }

            if (!string.IsNullOrWhiteSpace(app.UninstallString))
            {
                AddDetailBox(body, "卸载命令", app.UninstallString, "复制", CopyWithFeedback(app.UninstallString));
            }

            if (!string.IsNullOrWhiteSpace(app.PackageFullName))
            {
                AddDetailBox(body, "Appx 包全名", app.PackageFullName, "复制", CopyWithFeedback(app.PackageFullName));
            }

            _inspectorContent.Children.Add(body);
        }

        private TextBlock MakeTipLine(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 11.5,
                Foreground = UiFactory.Brush("#475569"),
                Margin = new Thickness(0, 2, 0, 2)
            };
        }

        private Action<Button> CopyWithFeedback(string text)
        {
            return async delegate(Button btn)
            {
                try { Clipboard.SetText(text); } catch { }
                object orig = btn.Content;
                btn.Content = "已复制 ✓";
                btn.Foreground = UiFactory.Brush("#15803D");
                await Task.Delay(1400);
                btn.Content = orig;
                btn.Foreground = UiFactory.Brush("#0067C0");
            };
        }

        private void AddMetaChip(Grid grid, int row, int col, string label, string value)
        {
            Border chip = new Border
            {
                Background = UiFactory.Brush("#F8FAFC"),
                BorderBrush = UiFactory.Brush("#EDF2F7"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 8, 10, 8)
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 10.5,
                Foreground = UiFactory.Brush("#94A3B8")
            });
            sp.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(value) ? "—" : value,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiFactory.Brush("#1E293B"),
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            chip.Child = sp;
            Grid.SetRow(chip, row);
            Grid.SetColumn(chip, col);
            grid.Children.Add(chip);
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

        private void AddDetailBox(StackPanel parent, string label, string value, string actionText, Action<Button> onAction)
        {
            Border box = new Border
            {
                Background = UiFactory.Brush("#F8FAFC"),
                BorderBrush = UiFactory.Brush("#EDF2F7"),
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
                Foreground = UiFactory.Brush("#64748B"),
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
                Foreground = UiFactory.Brush("#334155"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(-2, 4, 0, 0)
            });

            box.Child = sp;
            parent.Children.Add(box);
        }

        private async Task UninstallDesktopFlowAsync(InstalledApp app)
        {
            MessageBoxResult dr = MessageBox.Show(
                this,
                "即将运行“" + app.DisplayName + "”自带的卸载程序。\n卸载结束后，Sweeply 将自动深度扫描其残留文件和注册表项。\n\n是否继续？",
                "卸载并深度扫描",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (dr != MessageBoxResult.Yes) return;

            _loadingBar.Visibility = Visibility.Visible;
            _statusText.Text = "正在运行 " + app.DisplayName + " 的官方卸载程序，请在弹出的窗口中完成卸载...";

            string err = string.Empty;
            bool ok = await Task.Run(delegate
            {
                return CleanupEngine.LaunchStandardUninstaller(app, out err);
            });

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
                    ScanAndCleanRemnantsAsync(app);
                }
                return;
            }

            _statusText.Text = "官方卸载已完成，正在深度扫描残留文件与注册表...";
            await Task.Delay(1200);
            ScanAndCleanRemnantsAsync(app);
        }

        private async Task UninstallAppxFlowAsync(InstalledApp app, bool removeProvisioned, bool allUsers)
        {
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

            _loadingBar.Visibility = Visibility.Visible;
            _statusText.Text = "正在卸载 " + app.DisplayName + "...";

            string err = string.Empty;
            bool ok = await Task.Run(delegate
            {
                return AppxScanner.UninstallAppx(app, removeProvisioned, allUsers, out err);
            });

            _loadingBar.Visibility = Visibility.Collapsed;

            if (!ok)
            {
                MessageBox.Show(this, "卸载失败：\n" + err, "卸载失败", MessageBoxButton.OK, MessageBoxImage.Error);
                _statusText.Text = "卸载失败：" + app.DisplayName;
                return;
            }

            _statusText.Text = "已卸载 " + app.DisplayName + "，正在检查本地残留...";
            List<RemnantItem> remnants = await Task.Run(delegate { return RemnantScanner.ScanRemnants(app); });
            if (remnants.Count > 0)
            {
                RemnantDialog dlg = new RemnantDialog(app, remnants);
                dlg.Owner = this;
                dlg.ShowDialog();
            }
            else
            {
                MessageBox.Show(this, "“" + app.DisplayName + "”已成功卸载，且未发现残留数据目录。", "卸载完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }

            await LoadAllAppsAsync();
        }

        private async void ScanAndCleanRemnantsAsync(InstalledApp app)
        {
            if (app == null) return;

            _loadingBar.Visibility = Visibility.Visible;
            _statusText.Text = "正在深度扫描 " + app.DisplayName + " 的残留目录、注册表、快捷方式、自启项与 PATH...";

            List<RemnantItem> remnants = await Task.Run(delegate
            {
                return RemnantScanner.ScanRemnants(app);
            });

            _loadingBar.Visibility = Visibility.Collapsed;
            _statusText.Text = string.Format("深度扫描完成：发现 {0} 项残留。", remnants.Count);

            RemnantDialog dlg = new RemnantDialog(app, remnants);
            dlg.Owner = this;
            bool? res = dlg.ShowDialog();
            if (res == true || dlg.CleanupExecuted)
            {
                await LoadAllAppsAsync();
            }
        }
    }
}
