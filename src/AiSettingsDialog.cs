using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Sweeply
{
    public class AiSettingsDialog : Window
    {
        private readonly ComboBox _presetCombo;
        private readonly TextBlock _presetHint;
        private readonly TextBox _baseUrlBox;
        private readonly PasswordBox _apiKeyPwdBox;
        private readonly TextBox _apiKeyPlainBox;
        private readonly CheckBox _showKeyCheck;
        private readonly Border _modelInputWrap;
        private readonly TextBox _modelBox;
        private readonly Button _btnFetchModels;
        private readonly Popup _modelPopup;
        private readonly ListBox _modelPopupList;
        private readonly TextBlock _modelPopupHeader;
        private readonly TextBlock _testStatus;
        private readonly Button _btnTest;
        private readonly Button _btnSave;

        private readonly List<string> _availableModels = new List<string>();
        private readonly string _origPreset;
        private readonly string _origBaseUrl;
        private readonly string _origApiKey;
        private readonly string _origModel;
        private bool _updatingPreset;
        private bool _selectingModel;
        private bool _bypassUnsavedPrompt;

        public bool Saved { get; private set; }

        public AiSettingsDialog()
        {
            ThemePalette p = FluentTheme.Palette;
            AppSettingsData cfg = AppSettings.Reload();
            _origPreset = cfg.AiPreset ?? "DeepSeek";
            _origBaseUrl = (cfg.AiBaseUrl ?? string.Empty).Trim();
            _origApiKey = (cfg.AiApiKey ?? string.Empty).Trim();
            _origModel = (cfg.AiModel ?? string.Empty).Trim();

            Title = "AI 大模型配置 — Sweeply";
            Width = 600;
            MinHeight = 500;
            MaxHeight = 680;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = UiFactory.Brush(p.CanvasBg);
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            FluentTheme.ApplyWindowChrome(this, p.CanvasBg);

            Grid root = new Grid { Margin = new Thickness(22, 16, 22, 18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Form card
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Status
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Buttons

            // Row 0: Header
            StackPanel headerRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            Border iconWell = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(10),
                Background = UiFactory.Brush(p.AccentSoftBg),
                Margin = new Thickness(0, 0, 12, 0),
                Child = FluentTheme.CreateVectorIcon(FluentTheme.IconSparkle, p.AccentSoftFg, 18, 1.9)
            };
            headerRow.Children.Add(iconWell);
            StackPanel titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(new TextBlock
            {
                Text = "接入大模型（OpenAI 兼容接口）",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiFactory.Brush(p.TextPrimary)
            });
            titleStack.Children.Add(new TextBlock
            {
                Text = "分析陌生软件与自启项用途，给出卸载 / 关闭建议；API Key 本机 DPAPI 加密保存",
                FontSize = 11.5,
                Foreground = UiFactory.Brush(p.TextMuted),
                Margin = new Thickness(0, 2, 0, 0)
            });
            headerRow.Children.Add(titleStack);
            Grid.SetRow(headerRow, 0);
            root.Children.Add(headerRow);

            // Row 1: Form card
            Border formCard = UiFactory.CreateCard();
            formCard.Padding = new Thickness(18, 16, 18, 16);
            StackPanel form = new StackPanel();

            // Preset selector
            form.Children.Add(MakeFieldLabel("服务商预设"));
            _presetCombo = new ComboBox
            {
                Height = 34,
                FontSize = 12.5,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 5, 0, 4)
            };
            int selectedIdx = 0;
            for (int i = 0; i < AiAdvisor.Presets.Length; i++)
            {
                _presetCombo.Items.Add(AiAdvisor.Presets[i].Name);
                if (string.Equals(AiAdvisor.Presets[i].Name, cfg.AiPreset, StringComparison.OrdinalIgnoreCase))
                {
                    selectedIdx = i;
                }
            }
            _presetCombo.SelectedIndex = selectedIdx;
            _presetHint = new TextBlock
            {
                Text = AiAdvisor.Presets[selectedIdx].Hint,
                FontSize = 11,
                Foreground = UiFactory.Brush(p.TextHint),
                Margin = new Thickness(0, 0, 0, 12)
            };
            _presetCombo.SelectionChanged += OnPresetChanged;
            form.Children.Add(_presetCombo);
            form.Children.Add(_presetHint);

            // Base URL
            form.Children.Add(MakeFieldLabel("API Base URL"));
            _baseUrlBox = MakeStyledTextBox(cfg.AiBaseUrl);
            form.Children.Add(WrapInput(_baseUrlBox, 12));

            // API Key
            DockPanel keyHeader = new DockPanel();
            _showKeyCheck = new CheckBox
            {
                Content = "显示明文",
                FontSize = 11.5,
                IsChecked = false
            };
            DockPanel.SetDock(_showKeyCheck, Dock.Right);
            keyHeader.Children.Add(_showKeyCheck);
            keyHeader.Children.Add(MakeFieldLabel("API Key（Ollama 本地模型可留空）"));
            form.Children.Add(keyHeader);

            Grid keyInputGrid = new Grid();
            _apiKeyPwdBox = new PasswordBox
            {
                Password = cfg.AiApiKey ?? string.Empty,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                VerticalContentAlignment = VerticalAlignment.Center,
                FontSize = 12.5,
                Foreground = UiFactory.Brush(p.TextPrimary),
                CaretBrush = UiFactory.Brush(p.Accent),
                Padding = new Thickness(10, 0, 10, 0)
            };
            _apiKeyPlainBox = MakeStyledTextBox(cfg.AiApiKey ?? string.Empty);
            _apiKeyPlainBox.Visibility = Visibility.Collapsed;

            _showKeyCheck.Checked += delegate
            {
                _apiKeyPlainBox.Text = _apiKeyPwdBox.Password;
                _apiKeyPwdBox.Visibility = Visibility.Collapsed;
                _apiKeyPlainBox.Visibility = Visibility.Visible;
            };
            _showKeyCheck.Unchecked += delegate
            {
                _apiKeyPwdBox.Password = _apiKeyPlainBox.Text;
                _apiKeyPlainBox.Visibility = Visibility.Collapsed;
                _apiKeyPwdBox.Visibility = Visibility.Visible;
            };

            keyInputGrid.Children.Add(_apiKeyPwdBox);
            keyInputGrid.Children.Add(_apiKeyPlainBox);
            form.Children.Add(WrapInput(keyInputGrid, 12));

            // Model Name + Fetch Models Button + Filterable Model Picker Popup
            form.Children.Add(MakeFieldLabel("模型名称（可直接输入，或从供应商拉取列表后选择）"));

            Grid modelRow = new Grid { Margin = new Thickness(0, 5, 0, 4) };
            modelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            modelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(9) });
            modelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid modelInner = new Grid();
            modelInner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            modelInner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _modelBox = MakeStyledTextBox(cfg.AiModel);
            _modelBox.TextChanged += delegate
            {
                if (_selectingModel) return;
                if (_modelPopup != null && _modelPopup.IsOpen)
                {
                    RefreshModelPopupItems(_modelBox.Text);
                }
            };
            Grid.SetColumn(_modelBox, 0);
            modelInner.Children.Add(_modelBox);

            Button btnDrop = new Button
            {
                Content = "▾",
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = UiFactory.Brush(p.TextMuted),
                FontSize = 13,
                Padding = new Thickness(9, 0, 10, 0),
                Cursor = Cursors.Hand,
                FocusVisualStyle = null,
                ToolTip = "展开 / 收起模型列表"
            };
            btnDrop.Click += delegate
            {
                if (_modelPopup.IsOpen)
                {
                    _modelPopup.IsOpen = false;
                }
                else
                {
                    RefreshModelPopupItems(string.Empty);
                    _modelPopup.IsOpen = true;
                }
            };
            Grid.SetColumn(btnDrop, 1);
            modelInner.Children.Add(btnDrop);

            _modelInputWrap = new Border
            {
                Background = UiFactory.Brush(p.InputBg),
                BorderBrush = UiFactory.Brush(p.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7.5),
                Height = 34,
                Child = modelInner
            };
            Grid.SetColumn(_modelInputWrap, 0);
            modelRow.Children.Add(_modelInputWrap);

            _btnFetchModels = UiFactory.CreateIconButton(
                FluentTheme.IconRefresh,
                "拉取模型",
                p.AccentSoftBg,
                p.AccentSoftFg,
                p.SelectedBorder,
                p.AccentSoftFg);
            _btnFetchModels.Height = 34;
            _btnFetchModels.Padding = new Thickness(12, 0, 12, 0);
            _btnFetchModels.Click += OnFetchModelsClick;
            Grid.SetColumn(_btnFetchModels, 2);
            modelRow.Children.Add(_btnFetchModels);

            form.Children.Add(modelRow);

            // Filterable Fluent Model Picker Popup
            _modelPopupHeader = new TextBlock
            {
                Text = "推荐模型（点击右侧「拉取模型」获取该供应商全部模型）",
                FontSize = 10.5,
                Foreground = UiFactory.Brush(p.TextHint),
                Margin = new Thickness(8, 4, 8, 6)
            };
            _modelPopupList = new ListBox
            {
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                MaxHeight = 210,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            object itemStyle = Application.Current != null ? Application.Current.TryFindResource("AppListItemStyle") : null;
            if (itemStyle is Style) _modelPopupList.ItemContainerStyle = (Style)itemStyle;
            ScrollViewer.SetHorizontalScrollBarVisibility(_modelPopupList, ScrollBarVisibility.Disabled);
            _modelPopupList.ItemTemplate = BuildModelOptionTemplate();
            _modelPopupList.SelectionChanged += delegate
            {
                string picked = _modelPopupList.SelectedItem as string;
                if (!string.IsNullOrWhiteSpace(picked))
                {
                    _selectingModel = true;
                    _modelBox.Text = picked;
                    _modelBox.CaretIndex = picked.Length;
                    _selectingModel = false;
                    _modelPopup.IsOpen = false;
                }
            };

            StackPanel popupStack = new StackPanel();
            popupStack.Children.Add(_modelPopupHeader);
            popupStack.Children.Add(_modelPopupList);

            Border popupBorder = new Border
            {
                Background = UiFactory.Brush(p.SurfaceBg),
                BorderBrush = UiFactory.Brush(p.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(4, 4, 4, 6),
                Width = 408,
                Effect = FluentTheme.SubtleCardShadow(),
                Child = popupStack
            };

            _modelPopup = new Popup
            {
                PlacementTarget = _modelInputWrap,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                AllowsTransparency = true,
                PopupAnimation = PopupAnimation.Slide,
                VerticalOffset = 4,
                Child = popupBorder
            };

            form.Children.Add(new TextBlock
            {
                Text = "隐私说明：仅发送应用/自启项的名称、发布者与路径元数据，不上传任何本地文件内容。",
                FontSize = 11,
                Foreground = UiFactory.Brush(p.TextHint),
                Margin = new Thickness(0, 8, 0, 0),
                TextWrapping = TextWrapping.Wrap
            });

            formCard.Child = form;
            Grid.SetRow(formCard, 1);
            root.Children.Add(formCard);

            // Row 2: Status
            _testStatus = new TextBlock
            {
                Text = cfg.IsAiConfigured() ? "当前已配置模型：" + cfg.AiModel : "填好 Base URL 与 API Key 后，可点击「拉取模型」自动获取可选列表。",
                FontSize = 12,
                Foreground = UiFactory.Brush(cfg.IsAiConfigured() ? p.GreenSoftFg : p.TextMuted),
                Margin = new Thickness(2, 10, 2, 10),
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetRow(_testStatus, 2);
            root.Children.Add(_testStatus);

            // Row 3: Buttons
            DockPanel bottom = new DockPanel();
            _btnTest = UiFactory.CreateIconButton(FluentTheme.IconSparkle, "测试连接", p.SecondaryBtnBg, p.SecondaryBtnFg, p.SecondaryBtnBorder, p.AccentSoftFg);
            _btnTest.Click += OnTestClick;
            DockPanel.SetDock(_btnTest, Dock.Left);
            bottom.Children.Add(_btnTest);

            StackPanel rightBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button btnCancel = UiFactory.CreateSecondaryButton("取消");
            btnCancel.MinWidth = 82;
            btnCancel.Margin = new Thickness(0, 0, 10, 0);
            btnCancel.Click += delegate { _bypassUnsavedPrompt = true; DialogResult = false; };

            _btnSave = UiFactory.CreateIconButton(FluentTheme.IconCheck, "保存配置", p.Accent, "#FFFFFF", p.Accent, "#FFFFFF");
            _btnSave.MinWidth = 112;
            _btnSave.Click += OnSaveClick;

            rightBtns.Children.Add(btnCancel);
            rightBtns.Children.Add(_btnSave);
            bottom.Children.Add(rightBtns);
            Grid.SetRow(bottom, 3);
            root.Children.Add(bottom);

            Content = root;
            SeedSuggestedModels(selectedIdx);

            Closing += OnDialogClosing;
            PreviewKeyDown += delegate(object s, KeyEventArgs ke)
            {
                if (ke.Key == Key.Escape)
                {
                    if (_modelPopup.IsOpen) { _modelPopup.IsOpen = false; ke.Handled = true; }
                    else { ke.Handled = true; Close(); }
                }
            };
        }

        private bool HasUnsavedChanges()
        {
            string curPreset = _presetCombo.SelectedItem != null ? _presetCombo.SelectedItem.ToString() : "自定义";
            string curUrl = (_baseUrlBox.Text ?? string.Empty).Trim();
            string curKey = GetCurrentApiKey();
            string curModel = (_modelBox.Text ?? string.Empty).Trim();

            return !string.Equals(curPreset, _origPreset, StringComparison.Ordinal) ||
                   !string.Equals(curUrl, _origBaseUrl, StringComparison.Ordinal) ||
                   !string.Equals(curKey, _origApiKey, StringComparison.Ordinal) ||
                   !string.Equals(curModel, _origModel, StringComparison.Ordinal);
        }

        private void OnDialogClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_bypassUnsavedPrompt || !HasUnsavedChanges()) return;

            MessageBoxResult dr = MessageBox.Show(
                this,
                "您修改了大模型配置但尚未保存，是否保存后再关闭？",
                "未保存的配置",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);

            if (dr == MessageBoxResult.Cancel)
            {
                e.Cancel = true;
            }
            else if (dr == MessageBoxResult.Yes)
            {
                e.Cancel = true;
                Dispatcher.BeginInvoke(new Action(delegate { OnSaveClick(this, new RoutedEventArgs()); }));
            }
        }

        private DataTemplate BuildModelOptionTemplate()
        {
            ThemePalette p = FluentTheme.Palette;
            string xaml =
                "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" +
                "<TextBlock Text=\"{Binding}\" FontSize=\"12.5\" Foreground=\"" + p.TextPrimary + "\" Padding=\"10,6\" TextTrimming=\"CharacterEllipsis\"/>" +
                "</DataTemplate>";
            return (DataTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        private void SeedSuggestedModels(int presetIdx)
        {
            _availableModels.Clear();
            if (presetIdx >= 0 && presetIdx < AiAdvisor.Presets.Length)
            {
                string[] suggested = AiAdvisor.Presets[presetIdx].SuggestedModels;
                if (suggested != null) _availableModels.AddRange(suggested);
            }
            _modelPopupHeader.Text = "预设推荐模型（点击「拉取模型」可从供应商获取全部模型）";
            RefreshModelPopupItems(string.Empty);
        }

        private void RefreshModelPopupItems(string filter)
        {
            string q = (filter ?? string.Empty).Trim();
            List<string> matches;
            if (string.IsNullOrEmpty(q))
            {
                matches = new List<string>(_availableModels);
            }
            else
            {
                matches = _availableModels.Where(delegate(string m)
                {
                    return m.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                }).ToList();
            }
            _modelPopupList.SelectedItem = null;
            _modelPopupList.ItemsSource = matches;
        }

        private TextBlock MakeFieldLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiFactory.Brush(FluentTheme.Palette.TextSecondary),
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private TextBox MakeStyledTextBox(string initial)
        {
            ThemePalette p = FluentTheme.Palette;
            return new TextBox
            {
                Text = initial ?? string.Empty,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                VerticalContentAlignment = VerticalAlignment.Center,
                FontSize = 12.5,
                Foreground = UiFactory.Brush(p.TextPrimary),
                CaretBrush = UiFactory.Brush(p.Accent),
                Padding = new Thickness(10, 0, 10, 0)
            };
        }

        private Border WrapInput(UIElement child, double bottomMargin)
        {
            ThemePalette p = FluentTheme.Palette;
            return new Border
            {
                Background = UiFactory.Brush(p.InputBg),
                BorderBrush = UiFactory.Brush(p.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7.5),
                Height = 34,
                Margin = new Thickness(0, 5, 0, bottomMargin),
                Child = child
            };
        }

        private string GetCurrentApiKey()
        {
            return _showKeyCheck.IsChecked == true ? (_apiKeyPlainBox.Text ?? string.Empty).Trim() : (_apiKeyPwdBox.Password ?? string.Empty).Trim();
        }

        private void OnPresetChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_updatingPreset) return;
            int idx = _presetCombo.SelectedIndex;
            if (idx < 0 || idx >= AiAdvisor.Presets.Length) return;

            _updatingPreset = true;
            AiPresetInfo info = AiAdvisor.Presets[idx];
            _presetHint.Text = info.Hint;
            if (!info.Name.StartsWith("自定义"))
            {
                _baseUrlBox.Text = info.BaseUrl;
                _selectingModel = true;
                _modelBox.Text = info.DefaultModel;
                _selectingModel = false;
            }
            SeedSuggestedModels(idx);
            _updatingPreset = false;
        }

        private async void OnFetchModelsClick(object sender, RoutedEventArgs e)
        {
            ThemePalette p = FluentTheme.Palette;
            string url = (_baseUrlBox.Text ?? string.Empty).Trim();
            string key = GetCurrentApiKey();

            _btnFetchModels.IsEnabled = false;
            _btnTest.IsEnabled = false;
            UiFactory.SetIconButtonLabel(_btnFetchModels, "拉取中...");
            _testStatus.Foreground = UiFactory.Brush(p.TextMuted);
            _testStatus.Text = "正在从供应商拉取可用模型列表（GET /models）...";

            ModelListResult res = await Task.Run(delegate
            {
                return AiAdvisor.FetchModels(url, key);
            });

            _btnFetchModels.IsEnabled = true;
            _btnTest.IsEnabled = true;
            UiFactory.SetIconButtonLabel(_btnFetchModels, "拉取模型");

            if (res.Success && res.Models.Count > 0)
            {
                _availableModels.Clear();
                _availableModels.AddRange(res.Models);
                _modelPopupHeader.Text = string.Format("已拉取 {0} 个模型（点击选择，在输入框打字可筛选）", res.Models.Count);
                RefreshModelPopupItems(string.Empty);

                _testStatus.Foreground = UiFactory.Brush(p.GreenSoftFg);
                _testStatus.Text = string.Format("✓ 已拉取 {0} 个模型（耗时 {1} ms），请在下拉列表中选择一个模型。", res.Models.Count, res.ElapsedMs);

                // Automatically open picker popup so the user can choose right away
                _modelPopup.IsOpen = true;
            }
            else
            {
                _testStatus.Foreground = UiFactory.Brush(p.DangerSoftFg);
                _testStatus.Text = "✗ " + (string.IsNullOrWhiteSpace(res.ErrorMessage) ? "拉取模型列表失败。" : res.ErrorMessage);
            }
        }

        private async void OnTestClick(object sender, RoutedEventArgs e)
        {
            ThemePalette p = FluentTheme.Palette;
            string url = (_baseUrlBox.Text ?? string.Empty).Trim();
            string key = GetCurrentApiKey();
            string model = (_modelBox.Text ?? string.Empty).Trim();

            _btnTest.IsEnabled = false;
            _btnSave.IsEnabled = false;
            _testStatus.Foreground = UiFactory.Brush(p.TextMuted);
            _testStatus.Text = "正在测试大模型连接，请稍候...";

            AiAdviceResult res = await Task.Run(delegate
            {
                return AiAdvisor.TestConnection(url, key, model);
            });

            _btnTest.IsEnabled = true;
            _btnSave.IsEnabled = true;

            if (res.Success)
            {
                _testStatus.Foreground = UiFactory.Brush(p.GreenSoftFg);
                _testStatus.Text = string.Format("✓ 连接成功！模型 {0} 响应正常（延迟 {1} ms）", res.ModelUsed, res.ElapsedMs);
            }
            else
            {
                _testStatus.Foreground = UiFactory.Brush(p.DangerSoftFg);
                _testStatus.Text = "✗ " + res.ErrorMessage;
            }
        }

        private void OnSaveClick(object sender, RoutedEventArgs e)
        {
            string url = (_baseUrlBox.Text ?? string.Empty).Trim();
            string model = (_modelBox.Text ?? string.Empty).Trim();
            string key = GetCurrentApiKey();
            if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(model))
            {
                MessageBox.Show(this, "请填写完整的 API Base URL 和模型名称。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string validationErr;
            if (!AiAdvisor.ValidateEndpointForRequest(url, key, out validationErr))
            {
                MessageBox.Show(this, validationErr, "安全校验未通过", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            AppSettingsData cfg = AppSettings.Current;
            cfg.AiPreset = _presetCombo.SelectedItem != null ? _presetCombo.SelectedItem.ToString() : "自定义";
            cfg.AiBaseUrl = url;
            cfg.AiApiKey = key;
            cfg.AiModel = model;

            string saveErr;
            if (!AppSettings.TrySave(out saveErr))
            {
                MessageBox.Show(this, "保存大模型配置失败：\n" + saveErr, "保存失败", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            AiAdvisor.ClearCache();

            Saved = true;
            _bypassUnsavedPrompt = true;
            DialogResult = true;
        }
    }
}
