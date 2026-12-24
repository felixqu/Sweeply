using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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
            ThemePalette p = FluentTheme.Palette;
            return new Border
            {
                Background = Brush(p.SurfaceBg),
                BorderBrush = Brush(p.Border),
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
            sp.Children.Add(FluentTheme.CreateVectorIcon(iconPath, fgHex, 13, 1.8));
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

        public static Button CreateSecondaryButton(string text)
        {
            ThemePalette p = FluentTheme.Palette;
            return StyleButton(text, p.SecondaryBtnBg, p.SecondaryBtnFg, p.SecondaryBtnBorder);
        }

        public static Button CreateIconButton(string iconPath, string text, string bgHex, string fgHex, string borderHex, string iconHex)
        {
            Button btn = StyleButton(string.Empty, bgHex, fgHex, borderHex);
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(FluentTheme.CreateVectorIcon(iconPath, iconHex, 14, 1.8));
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
                Foreground = Brush(FluentTheme.Palette.AccentSoftFg),
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Padding = new Thickness(4, 1, 4, 1),
                Cursor = Cursors.Hand,
                FocusVisualStyle = null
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
                Padding = new Thickness(13, 7.5, 13, 7.5),
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Cursor = Cursors.Hand,
                FocusVisualStyle = null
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
}
