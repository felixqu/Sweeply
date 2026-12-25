using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Sweeply
{
    public class AboutDialog : Window
    {
        public const string AppVersion = "1.5.0";
        public const string RepoUrl = "https://github.com/felixqu/Sweeply";
        public const string ReleasesUrl = "https://github.com/felixqu/Sweeply/releases";

        public AboutDialog()
        {
            ThemePalette p = FluentTheme.Palette;

            Title = "关于 Sweeply";
            Width = 560;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = UiFactory.Brush(p.CanvasBg);
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            FluentTheme.ApplyWindowChrome(this, p.CanvasBg);

            Grid root = new Grid { Margin = new Thickness(20, 14, 20, 18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Main card
            Border mainCard = UiFactory.CreateCard();
            StackPanel cardStack = new StackPanel();

            // Hero gradient header
            LinearGradientBrush heroGrad = new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString(p.AccentSoftBg),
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
                Padding = new Thickness(22, 22, 22, 18)
            };

            StackPanel heroCenter = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            Border logoWrap = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = FluentTheme.CreateBrandLogo(56)
            };
            heroCenter.Children.Add(logoWrap);

            StackPanel nameLine = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 4)
            };
            nameLine.Children.Add(new TextBlock
            {
                Text = "Sweeply 轻扫",
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                Foreground = UiFactory.Brush(p.TextPrimary)
            });
            Border verPill = UiFactory.CreatePill("v" + AppVersion, p.AccentSoftBg, p.AccentSoftFg);
            verPill.Margin = new Thickness(8, 2, 0, 0);
            nameLine.Children.Add(verPill);
            heroCenter.Children.Add(nameLine);

            heroCenter.Children.Add(new TextBlock
            {
                Text = "轻量级原生 Windows 11 应用卸载、深度残留清理与开机自启管理工具",
                FontSize = 12,
                Foreground = UiFactory.Brush(p.TextMuted),
                TextAlignment = TextAlignment.Center
            });
            hero.Child = heroCenter;
            cardStack.Children.Add(hero);

            // Body
            StackPanel body = new StackPanel { Margin = new Thickness(20, 16, 20, 20) };

            // 2x2 Info Grid
            Grid infoGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            infoGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            infoGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            infoGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            AddInfoChip(infoGrid, 0, 0, "当前版本", "v" + AppVersion + " (x64 单文件便携版)");
            AddInfoChip(infoGrid, 0, 2, "开源协议", "MIT License");
            AddInfoChip(infoGrid, 2, 0, "技术架构", "C# WPF · .NET 4.x（零外部依赖）");
            AddInfoChip(infoGrid, 2, 2, "当前权限", CleanupEngine.IsCurrentProcessAdmin() ? "管理员模式" : "标准用户（按需单次 UAC）");
            body.Children.Add(infoGrid);

            // Feature & Safety Summary Box
            Border featBox = new Border
            {
                Background = UiFactory.Brush(p.SubtleBg),
                BorderBrush = UiFactory.Brush(p.SubtleBorder),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(0, 0, 0, 14)
            };
            StackPanel featStack = new StackPanel();
            featStack.Children.Add(new TextBlock
            {
                Text = "核心特性与安全承诺",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiFactory.Brush(p.TextPrimary),
                Margin = new Thickness(0, 0, 0, 6)
            });
            featStack.Children.Add(MakeBullet("覆盖桌面应用、隐藏伴生组件、失效僵尸残留、Store 与 Windows 自带应用"));
            featStack.Children.Add(MakeBullet("统一管理注册表 Run、启动文件夹与计划任务，自动检测失效与跨来源重复"));
            featStack.Children.Add(MakeBullet("文件优先移入回收站，注册表/计划任务删除前自动导出 .reg / .xml 备份"));
            featStack.Children.Add(MakeBullet("支持 OpenAI 兼容大模型分析，API Key 经本机 DPAPI 加密，绝不上传文件内容"));
            featBox.Child = featStack;
            body.Children.Add(featBox);

            // Quick Action Links Row
            Grid linksGrid = new Grid();
            linksGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            linksGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            linksGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            linksGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            linksGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button btnRepo = UiFactory.CreateIconButton(FluentTheme.IconSparkle, "GitHub 仓库", p.AccentSoftBg, p.AccentSoftFg, p.SelectedBorder, p.AccentSoftFg);
            btnRepo.Padding = new Thickness(8, 7, 8, 7);
            btnRepo.Click += delegate { OpenUrl(RepoUrl); };
            Grid.SetColumn(btnRepo, 0);
            linksGrid.Children.Add(btnRepo);

            Button btnRelease = UiFactory.CreateIconButton(FluentTheme.IconRefresh, "检查更新", p.SecondaryBtnBg, p.SecondaryBtnFg, p.SecondaryBtnBorder, p.SecondaryIconFg);
            btnRelease.Padding = new Thickness(8, 7, 8, 7);
            btnRelease.Click += delegate { OpenUrl(ReleasesUrl); };
            Grid.SetColumn(btnRelease, 2);
            linksGrid.Children.Add(btnRelease);

            Button btnDataDir = UiFactory.CreateIconButton(FluentTheme.IconFolder, "数据与备份", p.SecondaryBtnBg, p.SecondaryBtnFg, p.SecondaryBtnBorder, p.SecondaryIconFg);
            btnDataDir.Padding = new Thickness(8, 7, 8, 7);
            btnDataDir.Click += delegate
            {
                try
                {
                    string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sweeply");
                    Directory.CreateDirectory(dir);
                    Process.Start("explorer.exe", dir);
                }
                catch { }
            };
            Grid.SetColumn(btnDataDir, 4);
            linksGrid.Children.Add(btnDataDir);

            body.Children.Add(linksGrid);
            cardStack.Children.Add(body);
            mainCard.Child = cardStack;
            Grid.SetRow(mainCard, 0);
            root.Children.Add(mainCard);

            // Footer
            DockPanel footer = new DockPanel { Margin = new Thickness(2, 14, 2, 0) };
            Button btnClose = UiFactory.CreateSecondaryButton("关闭");
            btnClose.MinWidth = 88;
            btnClose.Click += delegate { Close(); };
            DockPanel.SetDock(btnClose, Dock.Right);
            footer.Children.Add(btnClose);

            footer.Children.Add(new TextBlock
            {
                Text = "© 2026 Felix · Made for Windows 11",
                FontSize = 11.5,
                Foreground = UiFactory.Brush(p.TextHint),
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetRow(footer, 1);
            root.Children.Add(footer);

            Content = root;
            PreviewKeyDown += delegate(object s, KeyEventArgs ke)
            {
                if (ke.Key == Key.Escape) Close();
            };
        }

        private void AddInfoChip(Grid grid, int row, int col, string label, string value)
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
            sp.Children.Add(new TextBlock
            {
                Text = value,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiFactory.Brush(p.TextPrimary),
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            chip.Child = sp;
            Grid.SetRow(chip, row);
            Grid.SetColumn(chip, col);
            grid.Children.Add(chip);
        }

        private TextBlock MakeBullet(string text)
        {
            return new TextBlock
            {
                Text = "•  " + text,
                FontSize = 11.5,
                Foreground = UiFactory.Brush(FluentTheme.Palette.TextSecondary),
                Margin = new Thickness(0, 2, 0, 2),
                TextWrapping = TextWrapping.Wrap
            };
        }

        private static void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            }
            catch { }
        }
    }
}
