using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Sweeply
{
    public class RemnantDialog : Window
    {
        private readonly InstalledApp _app;
        private readonly List<RemnantItem> _items;
        private readonly ScrollViewer _listScroll;
        private readonly StackPanel _itemsPanel;
        private readonly CheckBox _chkRecycleBin;
        private readonly CheckBox _chkBackupReg;
        private readonly Button _btnClean;
        private readonly Button _btnOpenBackup;
        private readonly Button _btnClose;
        private readonly TextBlock _txtTotalCount;
        private readonly TextBlock _txtSelectedCount;
        private readonly TextBlock _txtReclaimSize;
        private readonly TextBlock _txtStatus;
        private readonly Border _uacHintPill;
        private readonly ProgressBar _progressBar;
        private string _lastBackupDir;

        public bool CleanupExecuted { get; private set; }

        public RemnantDialog(InstalledApp app, List<RemnantItem> items)
        {
            _app = app;
            _items = items ?? new List<RemnantItem>();
            ThemePalette p = FluentTheme.Palette;

            Title = "深度残留扫描与清理 — " + (app != null ? app.DisplayName : "");
            Width = 900;
            Height = 640;
            MinWidth = 740;
            MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = UiFactory.Brush(p.CanvasBg);
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            FluentTheme.ApplyWindowChrome(this, p.CanvasBg);

            Grid root = new Grid { Margin = new Thickness(20, 14, 20, 18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Row 0: Header card with stat chips
            Border headerCard = UiFactory.CreateCard();
            headerCard.Padding = new Thickness(18, 14, 18, 14);
            headerCard.Margin = new Thickness(0, 0, 0, 12);

            DockPanel headerDock = new DockPanel();
            StackPanel statsRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            statsRow.Children.Add(CreateMiniStat("发现残留", out _txtTotalCount, p.TextPrimary, p.SubtleBg));
            Border s2 = CreateMiniStat("已勾选", out _txtSelectedCount, p.AccentSoftFg, p.AccentSoftBg);
            s2.Margin = new Thickness(8, 0, 0, 0);
            statsRow.Children.Add(s2);
            Border s3 = CreateMiniStat("预计释放", out _txtReclaimSize, p.TealSoftFg, p.TealSoftBg);
            s3.Margin = new Thickness(8, 0, 0, 0);
            statsRow.Children.Add(s3);
            DockPanel.SetDock(statsRow, Dock.Right);
            headerDock.Children.Add(statsRow);

            StackPanel titleArea = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            StackPanel titleLine = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border iconWell = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(8),
                Background = UiFactory.Brush(p.AccentSoftBg),
                Margin = new Thickness(0, 0, 10, 0),
                Child = FluentTheme.CreateVectorIcon(FluentTheme.IconSparkle, p.AccentSoftFg, 16, 1.8)
            };
            titleLine.Children.Add(iconWell);

            StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock
            {
                Text = "深度残留扫描：" + (app != null ? app.DisplayName : ""),
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiFactory.Brush(p.TextPrimary)
            });
            texts.Children.Add(new TextBlock
            {
                Text = "已扫描安装目录、卸载/伴生 GUID 注册表、用户数据、快捷方式、自启项与 PATH",
                FontSize = 11.5,
                Foreground = UiFactory.Brush(p.TextMuted),
                Margin = new Thickness(0, 2, 0, 0)
            });
            titleLine.Children.Add(texts);
            titleArea.Children.Add(titleLine);

            headerDock.Children.Add(titleArea);
            headerCard.Child = headerDock;
            Grid.SetRow(headerCard, 0);
            root.Children.Add(headerCard);

            // Row 1: Selection toolbar
            DockPanel selBar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            StackPanel selBtns = new StackPanel { Orientation = Orientation.Horizontal };

            Button btnSelAll = UiFactory.CreateSecondaryButton("全选（含用户数据）");
            btnSelAll.Margin = new Thickness(0, 0, 8, 0);
            btnSelAll.Padding = new Thickness(11, 5, 11, 5);
            btnSelAll.Click += delegate { SetSelectionMode(true, true); };

            Button btnSelSafe = UiFactory.CreateSecondaryButton("仅选安全项");
            btnSelSafe.Margin = new Thickness(0, 0, 8, 0);
            btnSelSafe.Padding = new Thickness(11, 5, 11, 5);
            btnSelSafe.Click += delegate { SetSelectionMode(true, false); };

            Button btnSelNone = UiFactory.CreateSecondaryButton("取消全选");
            btnSelNone.Padding = new Thickness(11, 5, 11, 5);
            btnSelNone.Click += delegate { SetSelectionMode(false, false); };

            selBtns.Children.Add(btnSelAll);
            selBtns.Children.Add(btnSelSafe);
            selBtns.Children.Add(btnSelNone);
            DockPanel.SetDock(selBtns, Dock.Left);
            selBar.Children.Add(selBtns);

            _uacHintPill = UiFactory.CreateIconPill(FluentTheme.IconShield, "清理含系统项，将弹出一次 UAC 确认", p.AmberSoftBg, p.AmberSoftFg);
            _uacHintPill.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(_uacHintPill, Dock.Right);
            selBar.Children.Add(_uacHintPill);

            Grid.SetRow(selBar, 1);
            root.Children.Add(selBar);

            // Row 2: Remnants list card
            Border listCard = UiFactory.CreateCard();
            listCard.Padding = new Thickness(8);

            _itemsPanel = new StackPanel();
            _listScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _itemsPanel
            };

            if (_items.Count == 0)
            {
                StackPanel cleanState = new StackPanel
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(20)
                };
                Border okCircle = new Border
                {
                    Width = 52,
                    Height = 52,
                    CornerRadius = new CornerRadius(26),
                    Background = UiFactory.Brush(p.GreenSoftBg),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Child = FluentTheme.CreateVectorIcon(FluentTheme.IconCheck, p.GreenSoftFg, 24, 2.4)
                };
                cleanState.Children.Add(okCircle);
                cleanState.Children.Add(new TextBlock
                {
                    Text = "非常干净，未检测到残留项",
                    FontSize = 15,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = UiFactory.Brush(p.GreenSoftFg),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 12, 0, 4)
                });
                cleanState.Children.Add(new TextBlock
                {
                    Text = "该应用的安装目录、注册表、用户配置、快捷方式及启动项均无残余。",
                    FontSize = 12,
                    Foreground = UiFactory.Brush(p.TextMuted),
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                listCard.Child = cleanState;
            }
            else
            {
                PopulateListItems();
                listCard.Child = _listScroll;
            }
            Grid.SetRow(listCard, 2);
            root.Children.Add(listCard);

            // Row 3: Safety options card + Progress
            Border safetyCard = new Border
            {
                Background = UiFactory.Brush(p.SurfaceBg),
                BorderBrush = UiFactory.Brush(p.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 12, 0, 12)
            };
            StackPanel safetyStack = new StackPanel();
            StackPanel checksRow = new StackPanel { Orientation = Orientation.Horizontal };
            _chkRecycleBin = new CheckBox
            {
                Content = "文件/目录优先移入回收站（可随时恢复）",
                IsChecked = true,
                FontSize = 12.5,
                Foreground = UiFactory.Brush(p.TextPrimary),
                Margin = new Thickness(0, 0, 26, 0)
            };
            _chkBackupReg = new CheckBox
            {
                Content = "删除注册表前自动导出 .reg 备份",
                IsChecked = true,
                FontSize = 12.5,
                Foreground = UiFactory.Brush(p.TextPrimary)
            };
            checksRow.Children.Add(_chkRecycleBin);
            checksRow.Children.Add(_chkBackupReg);
            safetyStack.Children.Add(checksRow);

            _progressBar = new ProgressBar
            {
                Height = 4,
                IsIndeterminate = true,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 10, 0, 0),
                Foreground = UiFactory.Brush(p.Accent),
                Background = UiFactory.Brush(p.Border),
                BorderThickness = new Thickness(0)
            };
            safetyStack.Children.Add(_progressBar);

            _txtStatus = new TextBlock
            {
                FontSize = 12,
                Foreground = UiFactory.Brush(p.TextMuted),
                Margin = new Thickness(0, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                Text = "提示：绿色“安全清理”项默认勾选；蓝色“用户数据”项默认不勾选，请确认无个人重要文件后再勾。"
            };
            safetyStack.Children.Add(_txtStatus);

            safetyCard.Child = safetyStack;
            Grid.SetRow(safetyCard, 3);
            root.Children.Add(safetyCard);

            // Row 4: Action buttons
            DockPanel bottomBar = new DockPanel();
            _btnOpenBackup = UiFactory.CreateIconButton(FluentTheme.IconFolder, "打开备份目录", p.SecondaryBtnBg, p.SecondaryBtnFg, p.SecondaryBtnBorder, p.SecondaryIconFg);
            _btnOpenBackup.Visibility = Visibility.Collapsed;
            _btnOpenBackup.Click += delegate
            {
                if (!string.IsNullOrWhiteSpace(_lastBackupDir) && Directory.Exists(_lastBackupDir))
                {
                    try { Process.Start("explorer.exe", _lastBackupDir); } catch { }
                }
            };
            DockPanel.SetDock(_btnOpenBackup, Dock.Left);
            bottomBar.Children.Add(_btnOpenBackup);

            StackPanel rightBtns = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            _btnClose = UiFactory.CreateSecondaryButton("关闭");
            _btnClose.Margin = new Thickness(0, 0, 10, 0);
            _btnClose.MinWidth = 90;
            _btnClose.Click += delegate { DialogResult = CleanupExecuted; Close(); };

            _btnClean = UiFactory.CreateIconButton(FluentTheme.IconTrash, "执行深度清理", p.DangerBg, p.DangerFg, p.DangerBg, p.DangerFg);
            _btnClean.MinWidth = 160;
            _btnClean.Click += OnCleanClick;

            rightBtns.Children.Add(_btnClose);
            rightBtns.Children.Add(_btnClean);
            bottomBar.Children.Add(rightBtns);
            Grid.SetRow(bottomBar, 4);
            root.Children.Add(bottomBar);

            Content = root;
            PreviewKeyDown += delegate(object s, System.Windows.Input.KeyEventArgs ke)
            {
                if (ke.Key == System.Windows.Input.Key.Escape && _btnClose.IsEnabled)
                {
                    DialogResult = CleanupExecuted;
                    Close();
                }
            };
            UpdateSummary();
        }

        private Border CreateMiniStat(string label, out TextBlock valueTb, string valColor, string bgHex)
        {
            ThemePalette p = FluentTheme.Palette;
            valueTb = new TextBlock
            {
                Text = "0",
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = UiFactory.Brush(valColor),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            StackPanel sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(valueTb);
            sp.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 10.5,
                Foreground = UiFactory.Brush(p.TextMuted),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            return new Border
            {
                Background = UiFactory.Brush(bgHex),
                BorderBrush = UiFactory.Brush(p.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 6, 12, 6),
                MinWidth = 74,
                Child = sp
            };
        }

        private void PopulateListItems()
        {
            ThemePalette p = FluentTheme.Palette;
            _itemsPanel.Children.Clear();
            for (int i = 0; i < _items.Count; i++)
            {
                RemnantItem item = _items[i];
                Border card = new Border
                {
                    Background = UiFactory.Brush(p.SurfaceBg),
                    BorderBrush = UiFactory.Brush(p.SubtleBorder),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12, 10, 12, 10),
                    Margin = new Thickness(2, 0, 2, 6)
                };

                card.MouseEnter += delegate { card.Background = UiFactory.Brush(p.HoverBg); card.BorderBrush = UiFactory.Brush(p.Border); };
                card.MouseLeave += delegate { card.Background = UiFactory.Brush(p.SurfaceBg); card.BorderBrush = UiFactory.Brush(p.SubtleBorder); };

                Grid row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                CheckBox cb = new CheckBox
                {
                    IsChecked = item.IsSelected,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(2, 0, 12, 0)
                };
                RemnantItem captured = item;
                cb.Checked += delegate { captured.IsSelected = true; UpdateSummary(); };
                cb.Unchecked += delegate { captured.IsSelected = false; UpdateSummary(); };
                captured.PropertyChanged += delegate(object s, System.ComponentModel.PropertyChangedEventArgs e)
                {
                    if (e.PropertyName == "IsSelected" && cb.IsChecked != captured.IsSelected)
                    {
                        cb.IsChecked = captured.IsSelected;
                    }
                };
                Grid.SetColumn(cb, 0);
                row.Children.Add(cb);

                StackPanel info = new StackPanel();
                StackPanel badges = new StackPanel { Orientation = Orientation.Horizontal };

                string riskBg = p.GreenSoftBg, riskFg = p.GreenSoftFg, dotColor = p.GreenDot;
                if (item.Risk == RemnantRisk.Caution) { riskBg = p.AmberSoftBg; riskFg = p.AmberSoftFg; dotColor = p.AmberDot; }
                else if (item.Risk == RemnantRisk.UserData) { riskBg = p.AccentSoftBg; riskFg = p.AccentSoftFg; dotColor = p.Accent; }

                badges.Children.Add(UiFactory.CreateDotPill(item.RiskLabel, riskBg, riskFg, dotColor));
                Border kindPill = UiFactory.CreatePill(item.KindLabel, p.NeutralPillBg, p.NeutralPillFg);
                kindPill.Margin = new Thickness(6, 0, 0, 0);
                badges.Children.Add(kindPill);

                if (item.RequiresAdmin)
                {
                    Border adminPill = UiFactory.CreatePill("需管理员", p.DangerSoftBg, p.DangerSoftFg);
                    adminPill.Margin = new Thickness(6, 0, 0, 0);
                    badges.Children.Add(adminPill);
                }

                info.Children.Add(badges);

                info.Children.Add(new TextBlock
                {
                    Text = item.DisplayPath,
                    FontSize = 12.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = UiFactory.Brush(p.TextPrimary),
                    Margin = new Thickness(0, 5, 0, 2),
                    TextWrapping = TextWrapping.Wrap
                });

                info.Children.Add(new TextBlock
                {
                    Text = item.Detail,
                    FontSize = 11.5,
                    Foreground = UiFactory.Brush(p.TextMuted),
                    TextWrapping = TextWrapping.Wrap
                });

                Grid.SetColumn(info, 1);
                row.Children.Add(info);

                if (item.Kind == RemnantKind.EmptyInstallDir ||
                    item.Kind == RemnantKind.InstallDir ||
                    item.Kind == RemnantKind.UserDataDir ||
                    item.Kind == RemnantKind.Shortcut)
                {
                    Button openBtn = UiFactory.CreateIconButton(FluentTheme.IconFolder, "定位", p.SubtleBg, p.TextSecondary, p.Border, p.TextMuted);
                    openBtn.Padding = new Thickness(9, 5, 9, 5);
                    openBtn.VerticalAlignment = VerticalAlignment.Center;
                    openBtn.Margin = new Thickness(10, 0, 0, 0);
                    openBtn.Click += delegate
                    {
                        try
                        {
                            if (Directory.Exists(captured.Path))
                            {
                                Process.Start("explorer.exe", "\"" + captured.Path + "\"");
                            }
                            else if (File.Exists(captured.Path))
                            {
                                Process.Start("explorer.exe", "/select,\"" + captured.Path + "\"");
                            }
                        }
                        catch { }
                    };
                    Grid.SetColumn(openBtn, 2);
                    row.Children.Add(openBtn);
                }

                card.Child = row;
                _itemsPanel.Children.Add(card);
            }
        }

        private void SetSelectionMode(bool select, bool includeUserData)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (!select) _items[i].IsSelected = false;
                else _items[i].IsSelected = includeUserData || (_items[i].Risk != RemnantRisk.UserData);
            }
            UpdateSummary();
        }

        private void UpdateSummary()
        {
            int selected = 0;
            int adminCount = 0;
            long selectedBytes = 0;

            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].IsSelected)
                {
                    selected++;
                    selectedBytes += _items[i].SizeBytes;
                    if (_items[i].RequiresAdmin) adminCount++;
                }
            }

            _txtTotalCount.Text = _items.Count.ToString();
            _txtSelectedCount.Text = selected.ToString();
            _txtReclaimSize.Text = FormatHelper.FormatBytes(selectedBytes);
            _uacHintPill.Visibility = (adminCount > 0 && !CleanupEngine.IsCurrentProcessAdmin())
                ? Visibility.Visible
                : Visibility.Collapsed;

            _btnClean.IsEnabled = (selected > 0);
            UiFactory.SetIconButtonLabel(_btnClean, string.Format("执行深度清理 ({0})", selected));
        }

        private async void OnCleanClick(object sender, RoutedEventArgs e)
        {
            List<RemnantItem> selected = _items.Where(delegate(RemnantItem x) { return x.IsSelected; }).ToList();
            if (selected.Count == 0) return;

            bool useRecycle = _chkRecycleBin.IsChecked == true;
            bool backupReg = _chkBackupReg.IsChecked == true;

            int userDataSelected = selected.Count(delegate(RemnantItem x) { return x.Risk == RemnantRisk.UserData; });
            string confirmMsg = string.Format(
                "确定要清理已勾选的 {0} 项残留吗？\n\n• 文件处理：{1}\n• 注册表保护：{2}",
                selected.Count,
                useRecycle ? "优先移入回收站" : "永久删除（不可恢复）",
                backupReg ? "删除前自动导出 .reg 备份" : "不备份注册表");
            if (userDataSelected > 0)
            {
                confirmMsg += string.Format("\n• 注意：包含 {0} 项用户配置/工作区数据目录。", userDataSelected);
            }

            MessageBoxResult dr = MessageBox.Show(this, confirmMsg, "确认深度清理", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (dr != MessageBoxResult.Yes) return;

            _btnClean.IsEnabled = false;
            _btnClose.IsEnabled = false;
            _progressBar.Visibility = Visibility.Visible;
            _txtStatus.Text = "正在执行安全清理与存在性验证，如弹出管理员 UAC 请点击“是”...";

            string appName = _app != null ? _app.DisplayName : "App";
            CleanupSummary summary = await Task.Run(delegate
            {
                return CleanupEngine.ExecuteCleanup(appName, selected, useRecycle, backupReg);
            });

            _progressBar.Visibility = Visibility.Collapsed;
            _btnClose.IsEnabled = true;
            CleanupExecuted = (summary.SucceededCount > 0);

            if (!string.IsNullOrWhiteSpace(summary.BackupDir) && Directory.Exists(summary.BackupDir))
            {
                _lastBackupDir = summary.BackupDir;
                _btnOpenBackup.Visibility = Visibility.Visible;
            }

            ThemePalette p = FluentTheme.Palette;
            _itemsPanel.Children.Clear();

            Border banner = new Border
            {
                Background = UiFactory.Brush(summary.FailedCount == 0 ? p.GreenSoftBg : p.AmberSoftBg),
                BorderBrush = UiFactory.Brush(summary.FailedCount == 0 ? p.GreenBorder : p.AmberBorder),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(2, 0, 2, 10)
            };
            StackPanel bannerRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            bannerRow.Children.Add(FluentTheme.CreateVectorIcon(
                summary.FailedCount == 0 ? FluentTheme.IconCheck : FluentTheme.IconWarning,
                summary.FailedCount == 0 ? p.GreenSoftFg : p.AmberSoftFg,
                18,
                2.2));
            bannerRow.Children.Add(new TextBlock
            {
                Text = string.Format("清理报告：成功清理并验证 {0} 项，失败 {1} 项。", summary.SucceededCount, summary.FailedCount),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiFactory.Brush(summary.FailedCount == 0 ? p.GreenSoftFg : p.AmberSoftFg),
                Margin = new Thickness(10, 0, 0, 0)
            });
            banner.Child = bannerRow;
            _itemsPanel.Children.Add(banner);

            for (int i = 0; i < summary.Results.Count; i++)
            {
                CleanupItemResult r = summary.Results[i];
                Border resCard = new Border
                {
                    Background = UiFactory.Brush(p.SurfaceBg),
                    BorderBrush = UiFactory.Brush(p.SubtleBorder),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12, 9, 12, 9),
                    Margin = new Thickness(2, 0, 2, 6)
                };
                StackPanel sp = new StackPanel();
                StackPanel top = new StackPanel { Orientation = Orientation.Horizontal };
                top.Children.Add(UiFactory.CreateDotPill(
                    r.Success ? "已验证删除" : "清理失败",
                    r.Success ? p.GreenSoftBg : p.DangerSoftBg,
                    r.Success ? p.GreenSoftFg : p.DangerSoftFg,
                    r.Success ? p.GreenDot : "#EF4444"));
                top.Children.Add(new TextBlock
                {
                    Text = r.Path,
                    FontSize = 12.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = UiFactory.Brush(p.TextPrimary),
                    Margin = new Thickness(8, 0, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });
                sp.Children.Add(top);
                sp.Children.Add(new TextBlock
                {
                    Text = r.Message,
                    FontSize = 11.5,
                    Foreground = UiFactory.Brush(r.Success ? p.TextMuted : p.DangerSoftFg),
                    Margin = new Thickness(0, 4, 0, 0)
                });
                resCard.Child = sp;
                _itemsPanel.Children.Add(resCard);
            }

            _txtStatus.Text = !string.IsNullOrWhiteSpace(_lastBackupDir)
                ? "全部清理完成，注册表 .reg 备份与日志已自动保存，可点击左下角“打开备份目录”查看。"
                : "清理操作已执行完毕。";
            _txtStatus.Foreground = UiFactory.Brush(summary.FailedCount == 0 ? p.GreenSoftFg : p.AmberSoftFg);
            UiFactory.SetIconButtonLabel(_btnClean, "清理已完成");
            _btnClean.IsEnabled = false;
        }
    }
}
