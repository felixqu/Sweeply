using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Sweeply
{
    public static class FluentTheme
    {
        // Windows 11 DWM APIs for seamless title bar color and native rounded corners
        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_CAPTION_COLOR = 35;
        private const int DWMWA_TEXT_COLOR = 36;
        private const int DWMWCP_ROUND = 2;

        public static void ApplyWindowChrome(Window window, string captionHex)
        {
            if (window == null) return;
            window.SourceInitialized += delegate
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(window).Handle;
                    if (hwnd == IntPtr.Zero) return;

                    int corner = DWMWCP_ROUND;
                    DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

                    Color c = (Color)ColorConverter.ConvertFromString(captionHex);
                    int colorRef = c.R | (c.G << 8) | (c.B << 16);
                    DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref colorRef, sizeof(int));

                    int textRef = 0x0F | (0x17 << 8) | (0x2A << 16);
                    DwmSetWindowAttribute(hwnd, DWMWA_TEXT_COLOR, ref textRef, sizeof(int));
                }
                catch
                {
                }
            };
        }

        public static ResourceDictionary CreateGlobalResources()
        {
            string xaml =
                "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
                "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +

                // Thin modern Fluent ScrollBar that smoothly expands on mouse hover
                "  <Style TargetType=\"ScrollBar\">" +
                "    <Setter Property=\"Width\" Value=\"13\"/>" +
                "    <Setter Property=\"MinWidth\" Value=\"13\"/>" +
                "    <Setter Property=\"Background\" Value=\"Transparent\"/>" +
                "    <Setter Property=\"Template\">" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType=\"ScrollBar\">" +
                "          <Grid x:Name=\"sbRoot\" Background=\"Transparent\" Margin=\"0,3,2,3\">" +
                "            <Border x:Name=\"trackBg\" Background=\"Transparent\" CornerRadius=\"5.5\" Width=\"11\" HorizontalAlignment=\"Right\"/>" +
                "            <Track x:Name=\"PART_Track\" IsDirectionReversed=\"True\">" +
                "              <Track.Thumb>" +
                "                <Thumb>" +
                "                  <Thumb.Template>" +
                "                    <ControlTemplate TargetType=\"Thumb\">" +
                "                      <Border Background=\"Transparent\">" +
                "                        <Border x:Name=\"thumbPill\" Width=\"4\" Background=\"#CBD5E1\" CornerRadius=\"2\" HorizontalAlignment=\"Right\" Margin=\"0,0,2,0\"/>" +
                "                      </Border>" +
                "                      <ControlTemplate.Triggers>" +
                "                        <DataTrigger Binding=\"{Binding IsMouseOver, RelativeSource={RelativeSource AncestorType=ScrollBar}}\" Value=\"True\">" +
                "                          <Setter TargetName=\"thumbPill\" Property=\"Background\" Value=\"#94A3B8\"/>" +
                "                          <Setter TargetName=\"thumbPill\" Property=\"CornerRadius\" Value=\"4.5\"/>" +
                "                          <Setter TargetName=\"thumbPill\" Property=\"Margin\" Value=\"0,0,1,0\"/>" +
                "                          <DataTrigger.EnterActions>" +
                "                            <BeginStoryboard>" +
                "                              <Storyboard>" +
                "                                <DoubleAnimation Storyboard.TargetName=\"thumbPill\" Storyboard.TargetProperty=\"Width\" To=\"9\" Duration=\"0:0:0.12\"/>" +
                "                              </Storyboard>" +
                "                            </BeginStoryboard>" +
                "                          </DataTrigger.EnterActions>" +
                "                          <DataTrigger.ExitActions>" +
                "                            <BeginStoryboard>" +
                "                              <Storyboard>" +
                "                                <DoubleAnimation Storyboard.TargetName=\"thumbPill\" Storyboard.TargetProperty=\"Width\" To=\"4\" Duration=\"0:0:0.15\"/>" +
                "                              </Storyboard>" +
                "                            </BeginStoryboard>" +
                "                          </DataTrigger.ExitActions>" +
                "                        </DataTrigger>" +
                "                        <Trigger Property=\"IsDragging\" Value=\"True\">" +
                "                          <Setter TargetName=\"thumbPill\" Property=\"Background\" Value=\"#64748B\"/>" +
                "                          <Setter TargetName=\"thumbPill\" Property=\"Width\" Value=\"9\"/>" +
                "                          <Setter TargetName=\"thumbPill\" Property=\"CornerRadius\" Value=\"4.5\"/>" +
                "                          <Setter TargetName=\"thumbPill\" Property=\"Margin\" Value=\"0,0,1,0\"/>" +
                "                        </Trigger>" +
                "                      </ControlTemplate.Triggers>" +
                "                    </ControlTemplate>" +
                "                  </Thumb.Template>" +
                "                </Thumb>" +
                "              </Track.Thumb>" +
                "            </Track>" +
                "          </Grid>" +
                "          <ControlTemplate.Triggers>" +
                "            <Trigger Property=\"IsMouseOver\" Value=\"True\">" +
                "              <Setter TargetName=\"trackBg\" Property=\"Background\" Value=\"#0D0F172A\"/>" +
                "            </Trigger>" +
                "          </ControlTemplate.Triggers>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +

                // Modern Fluent CheckBox
                "  <Style TargetType=\"CheckBox\">" +
                "    <Setter Property=\"Cursor\" Value=\"Hand\"/>" +
                "    <Setter Property=\"VerticalContentAlignment\" Value=\"Center\"/>" +
                "    <Setter Property=\"Template\">" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType=\"CheckBox\">" +
                "          <StackPanel Orientation=\"Horizontal\" VerticalAlignment=\"Center\">" +
                "            <Border x:Name=\"box\" Width=\"17\" Height=\"17\" CornerRadius=\"4.5\" Background=\"#FFFFFF\" BorderBrush=\"#94A3B8\" BorderThickness=\"1.5\" VerticalAlignment=\"Center\">" +
                "              <Path x:Name=\"mark\" Data=\"M 3.5,8.5 L 6.8,11.8 L 12.8,4.8\" Stroke=\"#FFFFFF\" StrokeThickness=\"2\" StrokeStartLineCap=\"Round\" StrokeEndLineCap=\"Round\" StrokeLineJoin=\"Round\" Visibility=\"Collapsed\"/>" +
                "            </Border>" +
                "            <ContentPresenter Margin=\"8,0,0,0\" VerticalAlignment=\"Center\"/>" +
                "          </StackPanel>" +
                "          <ControlTemplate.Triggers>" +
                "            <Trigger Property=\"IsChecked\" Value=\"True\">" +
                "              <Setter TargetName=\"box\" Property=\"Background\" Value=\"#0067C0\"/>" +
                "              <Setter TargetName=\"box\" Property=\"BorderBrush\" Value=\"#0067C0\"/>" +
                "              <Setter TargetName=\"mark\" Property=\"Visibility\" Value=\"Visible\"/>" +
                "            </Trigger>" +
                "            <Trigger Property=\"IsMouseOver\" Value=\"True\">" +
                "              <Setter TargetName=\"box\" Property=\"BorderBrush\" Value=\"#0067C0\"/>" +
                "            </Trigger>" +
                "            <Trigger Property=\"IsEnabled\" Value=\"False\">" +
                "              <Setter Property=\"Opacity\" Value=\"0.45\"/>" +
                "            </Trigger>" +
                "          </ControlTemplate.Triggers>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +

                // Sleek rounded ListBoxItem (replaces default harsh WPF blue selection!)
                "  <Style x:Key=\"AppListItemStyle\" TargetType=\"ListBoxItem\">" +
                "    <Setter Property=\"HorizontalContentAlignment\" Value=\"Stretch\"/>" +
                "    <Setter Property=\"Padding\" Value=\"0\"/>" +
                "    <Setter Property=\"Margin\" Value=\"4,3\"/>" +
                "    <Setter Property=\"Cursor\" Value=\"Hand\"/>" +
                "    <Setter Property=\"Template\">" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType=\"ListBoxItem\">" +
                "          <Border x:Name=\"rowBd\" Background=\"Transparent\" BorderBrush=\"Transparent\" BorderThickness=\"1\" CornerRadius=\"9\">" +
                "            <Grid>" +
                "              <Border x:Name=\"accentBar\" Width=\"3.5\" Height=\"28\" CornerRadius=\"2\" Background=\"#0067C0\" HorizontalAlignment=\"Left\" VerticalAlignment=\"Center\" Margin=\"2,0,0,0\" Visibility=\"Collapsed\"/>" +
                "              <ContentPresenter Margin=\"4,0,0,0\"/>" +
                "            </Grid>" +
                "          </Border>" +
                "          <ControlTemplate.Triggers>" +
                "            <Trigger Property=\"IsMouseOver\" Value=\"True\">" +
                "              <Setter TargetName=\"rowBd\" Property=\"Background\" Value=\"#F8FAFC\"/>" +
                "              <Setter TargetName=\"rowBd\" Property=\"BorderBrush\" Value=\"#E2E8F0\"/>" +
                "            </Trigger>" +
                "            <Trigger Property=\"IsSelected\" Value=\"True\">" +
                "              <Setter TargetName=\"rowBd\" Property=\"Background\" Value=\"#EFF6FF\"/>" +
                "              <Setter TargetName=\"rowBd\" Property=\"BorderBrush\" Value=\"#BFDBFE\"/>" +
                "              <Setter TargetName=\"accentBar\" Property=\"Visibility\" Value=\"Visible\"/>" +
                "            </Trigger>" +
                "          </ControlTemplate.Triggers>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +

                // Modern Fluent ComboBox
                "  <Style TargetType=\"ComboBox\">" +
                "    <Setter Property=\"Foreground\" Value=\"#1E293B\"/>" +
                "    <Setter Property=\"Background\" Value=\"#FFFFFF\"/>" +
                "    <Setter Property=\"BorderBrush\" Value=\"#CBD5E1\"/>" +
                "    <Setter Property=\"BorderThickness\" Value=\"1\"/>" +
                "    <Setter Property=\"Padding\" Value=\"10,0,28,0\"/>" +
                "    <Setter Property=\"Cursor\" Value=\"Hand\"/>" +
                "    <Setter Property=\"Template\">" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType=\"ComboBox\">" +
                "          <Grid>" +
                "            <ToggleButton x:Name=\"toggle\" Focusable=\"False\" IsChecked=\"{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}\" ClickMode=\"Press\">" +
                "              <ToggleButton.Template>" +
                "                <ControlTemplate TargetType=\"ToggleButton\">" +
                "                  <Border x:Name=\"cbBd\" Background=\"#FFFFFF\" BorderBrush=\"#CBD5E1\" BorderThickness=\"1\" CornerRadius=\"7\">" +
                "                    <Path Data=\"M 0,0 L 4.5,4.5 L 9,0\" Stroke=\"#64748B\" StrokeThickness=\"1.6\" StrokeStartLineCap=\"Round\" StrokeEndLineCap=\"Round\" HorizontalAlignment=\"Right\" VerticalAlignment=\"Center\" Margin=\"0,0,10,0\"/>" +
                "                  </Border>" +
                "                  <ControlTemplate.Triggers>" +
                "                    <Trigger Property=\"IsMouseOver\" Value=\"True\">" +
                "                      <Setter TargetName=\"cbBd\" Property=\"BorderBrush\" Value=\"#94A3B8\"/>" +
                "                      <Setter TargetName=\"cbBd\" Property=\"Background\" Value=\"#F8FAFC\"/>" +
                "                    </Trigger>" +
                "                  </ControlTemplate.Triggers>" +
                "                </ControlTemplate>" +
                "              </ToggleButton.Template>" +
                "            </ToggleButton>" +
                "            <ContentPresenter IsHitTestVisible=\"False\" Content=\"{TemplateBinding SelectionBoxItem}\" VerticalAlignment=\"Center\" Margin=\"10,0,26,0\"/>" +
                "            <Popup IsOpen=\"{TemplateBinding IsDropDownOpen}\" Placement=\"Bottom\" AllowsTransparency=\"True\" Focusable=\"False\" PopupAnimation=\"Slide\">" +
                "              <Border Margin=\"0,4,0,8\" Background=\"#FFFFFF\" BorderBrush=\"#E2E8F0\" BorderThickness=\"1\" CornerRadius=\"8\" Padding=\"4\" MinWidth=\"{TemplateBinding ActualWidth}\">" +
                "                <Border.Effect><DropShadowEffect BlurRadius=\"14\" ShadowDepth=\"3\" Opacity=\"0.12\" Color=\"#0F172A\"/></Border.Effect>" +
                "                <StackPanel IsItemsHost=\"True\"/>" +
                "              </Border>" +
                "            </Popup>" +
                "          </Grid>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +

                "  <Style TargetType=\"ComboBoxItem\">" +
                "    <Setter Property=\"Padding\" Value=\"10,7\"/>" +
                "    <Setter Property=\"Cursor\" Value=\"Hand\"/>" +
                "    <Setter Property=\"Template\">" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType=\"ComboBoxItem\">" +
                "          <Border x:Name=\"cbiBd\" Background=\"Transparent\" CornerRadius=\"5\" Padding=\"{TemplateBinding Padding}\">" +
                "            <ContentPresenter/>" +
                "          </Border>" +
                "          <ControlTemplate.Triggers>" +
                "            <Trigger Property=\"IsHighlighted\" Value=\"True\">" +
                "              <Setter TargetName=\"cbiBd\" Property=\"Background\" Value=\"#F1F5F9\"/>" +
                "            </Trigger>" +
                "            <Trigger Property=\"IsSelected\" Value=\"True\">" +
                "              <Setter TargetName=\"cbiBd\" Property=\"Background\" Value=\"#EFF6FF\"/>" +
                "            </Trigger>" +
                "          </ControlTemplate.Triggers>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +

                "</ResourceDictionary>";

            return (ResourceDictionary)XamlReader.Parse(xaml);
        }

        // Crisp 16x16 / 20x20 inline vector icon paths
        public const string IconSearch = "M 7,1.5 A 5.5,5.5 0 1 0 7,12.5 A 5.5,5.5 0 1 0 7,1.5 Z M 11.2,11.2 L 14.5,14.5";
        public const string IconRefresh = "M 13.5,8 A 5.5,5.5 0 1 1 11.9,4.1 M 12.2,1.5 L 12.2,4.6 L 9.1,4.6";
        public const string IconFolder = "M 1.5,3.5 L 6,3.5 L 7.5,5.2 L 14.5,5.2 L 14.5,12.8 L 1.5,12.8 Z";
        public const string IconShield = "M 8,1.5 L 13.5,3.8 L 13.5,8.2 C 13.5,11.5 11,13.6 8,14.8 C 5,13.6 2.5,11.5 2.5,8.2 L 2.5,3.8 Z";
        public const string IconTrash = "M 2.5,4.2 L 13.5,4.2 M 6,4.2 L 6,2.3 L 10,2.3 L 10,4.2 M 4,4.2 L 4.7,13.8 L 11.3,13.8 L 12,4.2 M 6.6,7 L 6.6,11.2 M 9.4,7 L 9.4,11.2";
        public const string IconSparkle = "M 8,1.5 L 9.6,6.4 L 14.5,8 L 9.6,9.6 L 8,14.5 L 6.4,9.6 L 1.5,8 L 6.4,6.4 Z";
        public const string IconWarning = "M 8,2 L 14.5,13.5 L 1.5,13.5 Z M 8,6.2 L 8,9.8 M 8,11.6 L 8,11.9";
        public const string IconCheck = "M 2.5,8.5 L 6.2,12.2 L 13.5,4.2";
        public const string IconCopy = "M 5.5,5.5 L 13.5,5.5 L 13.5,13.5 L 5.5,13.5 Z M 3.5,10.5 L 2.5,10.5 L 2.5,2.5 L 10.5,2.5 L 10.5,3.5";
        public const string IconLock = "M 4,7.2 L 12,7.2 L 12,13.5 L 4,13.5 Z M 5.5,7.2 L 5.5,5 C 5.5,3.4 6.6,2.2 8,2.2 C 9.4,2.2 10.5,3.4 10.5,5 L 10.5,7.2";

        public static UIElement CreateVectorIcon(string pathData, string strokeHex, double size, double strokeWidth)
        {
            Canvas c = new Canvas { Width = size, Height = size };
            Path p = new Path
            {
                Data = Geometry.Parse(pathData),
                Stroke = UiFactory.Brush(strokeHex),
                StrokeThickness = strokeWidth,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Stretch = Stretch.Uniform,
                Width = size,
                Height = size
            };
            c.Children.Add(p);
            return c;
        }

        public static UIElement CreateBrandLogo(double size)
        {
            Border b = new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size * 0.26),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 10,
                    ShadowDepth = 2,
                    Opacity = 0.22,
                    Color = (Color)ColorConverter.ConvertFromString("#0284C7")
                }
            };
            LinearGradientBrush grad = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1)
            };
            grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#1D4ED8"), 0.0));
            grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#0284C7"), 0.55));
            grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#06B6D4"), 1.0));
            grad.Freeze();
            b.Background = grad;

            Viewbox vb = new Viewbox { Width = size * 0.68, Height = size * 0.68 };
            Canvas cv = new Canvas { Width = 24, Height = 24 };
            // Sweeping arc
            cv.Children.Add(new Path
            {
                Data = Geometry.Parse("M 4,17.5 C 9.5,20.5 16.5,14.5 19.5,6"),
                Stroke = Brushes.White,
                StrokeThickness = 2.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            // Secondary subtle trail
            cv.Children.Add(new Path
            {
                Data = Geometry.Parse("M 8,20 C 13,20.8 18,17.2 20.2,12"),
                Stroke = new SolidColorBrush(Color.FromArgb(165, 255, 255, 255)),
                StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            // Sparkle star
            cv.Children.Add(new Path
            {
                Data = Geometry.Parse("M 7.5,3 L 8.8,6.2 L 12,7.5 L 8.8,8.8 L 7.5,12 L 6.2,8.8 L 3,7.5 L 6.2,6.2 Z"),
                Fill = Brushes.White
            });
            // Tiny dot
            Ellipse dot = new Ellipse { Width = 2.6, Height = 2.6, Fill = new SolidColorBrush(Color.FromArgb(215, 255, 255, 255)) };
            Canvas.SetLeft(dot, 12.2);
            Canvas.SetTop(dot, 4.0);
            cv.Children.Add(dot);

            vb.Child = cv;
            b.Child = vb;
            return b;
        }

        public static DropShadowEffect SubtleCardShadow()
        {
            return new DropShadowEffect
            {
                BlurRadius = 14,
                ShadowDepth = 2,
                Direction = 270,
                Opacity = 0.045,
                Color = (Color)ColorConverter.ConvertFromString("#0F172A")
            };
        }

        public static string GetPastelColorForName(string name, out string fgHex)
        {
            string[] bgs = new string[] { "#DBEAFE", "#E0E7FF", "#FCE7F3", "#DCFCE7", "#FEF3C7", "#CCFBF1", "#F3E8FF", "#FFE4E6" };
            string[] fgs = new string[] { "#1D4ED8", "#4338CA", "#BE185D", "#15803D", "#B45309", "#0F766E", "#7E22CE", "#BE123C" };
            int hash = 0;
            if (!string.IsNullOrEmpty(name))
            {
                for (int i = 0; i < name.Length; i++)
                {
                    hash = (hash * 31 + name[i]) & 0x7FFFFFFF;
                }
            }
            int idx = hash % bgs.Length;
            fgHex = fgs[idx];
            return bgs[idx];
        }
    }
}
