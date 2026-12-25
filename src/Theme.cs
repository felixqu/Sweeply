using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace Sweeply
{
    public class ThemePalette
    {
        public string CanvasBg;
        public string SurfaceBg;
        public string HeaderBg;
        public string SubtleBg;
        public string ColumnHeaderBg;
        public string Border;
        public string SubtleBorder;
        public string HoverBg;
        public string SelectedBg;
        public string SelectedBorder;
        public string TextPrimary;
        public string TextSecondary;
        public string TextMuted;
        public string TextHint;
        public string Accent;
        public string AccentSoftBg;
        public string AccentSoftFg;
        public string DangerBg;
        public string DangerFg;
        public string DangerSoftBg;
        public string DangerSoftFg;
        public string AmberBg;
        public string AmberBorder;
        public string AmberSoftBg;
        public string AmberSoftFg;
        public string AmberDot;
        public string GreenSoftBg;
        public string GreenSoftFg;
        public string GreenBorder;
        public string GreenDot;
        public string TealSoftBg;
        public string TealSoftFg;
        public string TealDot;
        public string PurpleSoftBg;
        public string PurpleSoftFg;
        public string PurpleBorder;
        public string PurpleDot;
        public string NeutralPillBg;
        public string NeutralPillFg;
        public string NeutralDot;
        public string SecondaryBtnBg;
        public string SecondaryBtnFg;
        public string SecondaryBtnBorder;
        public string SecondaryIconFg;
        public string InputBg;
        public string InputFocusBg;
        public string ScrollThumb;
        public string ScrollThumbHover;
        public string ScrollThumbDrag;
        public string ScrollTrackHover;
        public string ShadowColor;
        public double ShadowOpacity;
        public string SegmentedBg;
        public string SegmentedActiveBg;
    }

    public static class FluentTheme
    {
        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_CAPTION_COLOR = 35;
        private const int DWMWA_TEXT_COLOR = 36;
        private const int DWMWCP_ROUND = 2;

        public static ThemePreference CurrentMode { get; private set; }
        public static bool IsDark { get; private set; }
        public static ThemePalette Palette { get; private set; }

        static FluentTheme()
        {
            SetThemeMode(AppSettings.Current.ThemeMode, false);
        }

        public static void SetThemeMode(ThemePreference mode, bool persist)
        {
            CurrentMode = mode;
            bool dark = (mode == ThemePreference.Dark) ||
                        (mode == ThemePreference.System && AppSettings.DetectWindowsDarkTheme());
            IsDark = dark;
            Palette = dark ? BuildDarkPalette() : BuildLightPalette();

            if (persist)
            {
                AppSettings.Current.ThemeMode = mode;
                AppSettings.Save();
            }

            if (Application.Current != null)
            {
                Application.Current.Resources.MergedDictionaries.Clear();
                Application.Current.Resources.MergedDictionaries.Add(CreateGlobalResources());
            }
        }

        public static bool RefreshIfFollowingSystem()
        {
            if (CurrentMode != ThemePreference.System) return false;
            bool nowDark = AppSettings.DetectWindowsDarkTheme();
            if (nowDark == IsDark) return false;
            SetThemeMode(ThemePreference.System, false);
            return true;
        }

        private static ThemePalette BuildLightPalette()
        {
            return new ThemePalette
            {
                CanvasBg = "#F4F6FB",
                SurfaceBg = "#FFFFFF",
                HeaderBg = "#FFFFFF",
                SubtleBg = "#F8FAFC",
                ColumnHeaderBg = "#FAFBFE",
                Border = "#E2E8F0",
                SubtleBorder = "#EDF2F7",
                HoverBg = "#F8FAFC",
                SelectedBg = "#EFF6FF",
                SelectedBorder = "#BFDBFE",
                TextPrimary = "#0F172A",
                TextSecondary = "#334155",
                TextMuted = "#64748B",
                TextHint = "#94A3B8",
                Accent = "#0067C0",
                AccentSoftBg = "#EFF6FF",
                AccentSoftFg = "#0284C7",
                DangerBg = "#C42B1C",
                DangerFg = "#FFFFFF",
                DangerSoftBg = "#FEE2E2",
                DangerSoftFg = "#991B1B",
                AmberBg = "#D97706",
                AmberBorder = "#FCD34D",
                AmberSoftBg = "#FFFBEB",
                AmberSoftFg = "#B45309",
                AmberDot = "#F59E0B",
                GreenSoftBg = "#DCFCE7",
                GreenSoftFg = "#166534",
                GreenBorder = "#86EFAC",
                GreenDot = "#22C55E",
                TealSoftBg = "#CCFBF1",
                TealSoftFg = "#0F766E",
                TealDot = "#14B8A6",
                PurpleSoftBg = "#F3E8FF",
                PurpleSoftFg = "#7E22CE",
                PurpleBorder = "#E9D5FF",
                PurpleDot = "#A855F7",
                NeutralPillBg = "#F1F5F9",
                NeutralPillFg = "#475569",
                NeutralDot = "#64748B",
                SecondaryBtnBg = "#FFFFFF",
                SecondaryBtnFg = "#1E293B",
                SecondaryBtnBorder = "#CBD5E1",
                SecondaryIconFg = "#475569",
                InputBg = "#F8FAFC",
                InputFocusBg = "#FFFFFF",
                ScrollThumb = "#CBD5E1",
                ScrollThumbHover = "#94A3B8",
                ScrollThumbDrag = "#64748B",
                ScrollTrackHover = "#0D0F172A",
                ShadowColor = "#0F172A",
                ShadowOpacity = 0.045,
                SegmentedBg = "#F1F5F9",
                SegmentedActiveBg = "#FFFFFF"
            };
        }

        private static ThemePalette BuildDarkPalette()
        {
            return new ThemePalette
            {
                CanvasBg = "#111622",
                SurfaceBg = "#1A202E",
                HeaderBg = "#161B27",
                SubtleBg = "#212838",
                ColumnHeaderBg = "#171D2A",
                Border = "#2A3346",
                SubtleBorder = "#232B3C",
                HoverBg = "#222A3B",
                SelectedBg = "#1E2E47",
                SelectedBorder = "#3B82F6",
                TextPrimary = "#F1F5F9",
                TextSecondary = "#CBD5E1",
                TextMuted = "#94A3B8",
                TextHint = "#64748B",
                Accent = "#3B82F6",
                AccentSoftBg = "#172742",
                AccentSoftFg = "#60A5FA",
                DangerBg = "#DC2626",
                DangerFg = "#FFFFFF",
                DangerSoftBg = "#3D181C",
                DangerSoftFg = "#FCA5A5",
                AmberBg = "#D97706",
                AmberBorder = "#854D0E",
                AmberSoftBg = "#332510",
                AmberSoftFg = "#FBBF24",
                AmberDot = "#FBBF24",
                GreenSoftBg = "#123123",
                GreenSoftFg = "#4ADE80",
                GreenBorder = "#166534",
                GreenDot = "#4ADE80",
                TealSoftBg = "#113231",
                TealSoftFg = "#2DD4BF",
                TealDot = "#2DD4BF",
                PurpleSoftBg = "#2C1B40",
                PurpleSoftFg = "#C084FC",
                PurpleBorder = "#581C87",
                PurpleDot = "#C084FC",
                NeutralPillBg = "#263043",
                NeutralPillFg = "#94A3B8",
                NeutralDot = "#94A3B8",
                SecondaryBtnBg = "#22293A",
                SecondaryBtnFg = "#E2E8F0",
                SecondaryBtnBorder = "#354159",
                SecondaryIconFg = "#94A3B8",
                InputBg = "#131926",
                InputFocusBg = "#171E2E",
                ScrollThumb = "#3D4960",
                ScrollThumbHover = "#5C6D8A",
                ScrollThumbDrag = "#7D91B3",
                ScrollTrackHover = "#1AFFFFFF",
                ShadowColor = "#000000",
                ShadowOpacity = 0.28,
                SegmentedBg = "#111622",
                SegmentedActiveBg = "#263147"
            };
        }

        public static void ApplyWindowChrome(Window window, string captionHex)
        {
            if (window == null) return;

            Action applyNow = delegate
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(window).Handle;
                    if (hwnd == IntPtr.Zero) return;

                    int darkFlag = IsDark ? 1 : 0;
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkFlag, sizeof(int));

                    int corner = DWMWCP_ROUND;
                    DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

                    Color c = (Color)ColorConverter.ConvertFromString(captionHex);
                    int colorRef = c.R | (c.G << 8) | (c.B << 16);
                    DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref colorRef, sizeof(int));

                    Color tc = (Color)ColorConverter.ConvertFromString(Palette.TextPrimary);
                    int textRef = tc.R | (tc.G << 8) | (tc.B << 16);
                    DwmSetWindowAttribute(hwnd, DWMWA_TEXT_COLOR, ref textRef, sizeof(int));
                }
                catch { }
            };

            if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
            {
                applyNow();
            }
            else
            {
                window.SourceInitialized += delegate { applyNow(); };
            }
        }

        public static ResourceDictionary CreateGlobalResources()
        {
            ThemePalette p = Palette;
            string xaml =
                "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
                "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">" +

                // Thin modern Fluent ScrollBar (Vertical & Horizontal) that smoothly expands on mouse hover
                "  <Style TargetType=\"ScrollBar\">" +
                "    <Setter Property=\"Background\" Value=\"Transparent\"/>" +
                "    <Style.Triggers>" +
                "      <Trigger Property=\"Orientation\" Value=\"Vertical\">" +
                "        <Setter Property=\"Width\" Value=\"13\"/>" +
                "        <Setter Property=\"MinWidth\" Value=\"13\"/>" +
                "        <Setter Property=\"Template\">" +
                "          <Setter.Value>" +
                "            <ControlTemplate TargetType=\"ScrollBar\">" +
                "              <Grid x:Name=\"sbRoot\" Background=\"Transparent\" Margin=\"0,3,2,3\">" +
                "                <Border x:Name=\"trackBg\" Background=\"Transparent\" CornerRadius=\"5.5\" Width=\"11\" HorizontalAlignment=\"Right\"/>" +
                "                <Track x:Name=\"PART_Track\" IsDirectionReversed=\"True\">" +
                "                  <Track.Thumb>" +
                "                    <Thumb>" +
                "                      <Thumb.Template>" +
                "                        <ControlTemplate TargetType=\"Thumb\">" +
                "                          <Border Background=\"Transparent\">" +
                "                            <Border x:Name=\"thumbPill\" Width=\"4\" Background=\"" + p.ScrollThumb + "\" CornerRadius=\"2\" HorizontalAlignment=\"Right\" Margin=\"0,0,2,0\"/>" +
                "                          </Border>" +
                "                          <ControlTemplate.Triggers>" +
                "                            <DataTrigger Binding=\"{Binding IsMouseOver, RelativeSource={RelativeSource AncestorType=ScrollBar}}\" Value=\"True\">" +
                "                              <Setter TargetName=\"thumbPill\" Property=\"Background\" Value=\"" + p.ScrollThumbHover + "\"/>" +
                "                              <Setter TargetName=\"thumbPill\" Property=\"CornerRadius\" Value=\"4.5\"/>" +
                "                              <Setter TargetName=\"thumbPill\" Property=\"Margin\" Value=\"0,0,1,0\"/>" +
                "                              <DataTrigger.EnterActions>" +
                "                                <BeginStoryboard>" +
                "                                  <Storyboard>" +
                "                                    <DoubleAnimation Storyboard.TargetName=\"thumbPill\" Storyboard.TargetProperty=\"Width\" To=\"9\" Duration=\"0:0:0.12\"/>" +
                "                                  </Storyboard>" +
                "                                </BeginStoryboard>" +
                "                              </DataTrigger.EnterActions>" +
                "                              <DataTrigger.ExitActions>" +
                "                                <BeginStoryboard>" +
                "                                  <Storyboard>" +
                "                                    <DoubleAnimation Storyboard.TargetName=\"thumbPill\" Storyboard.TargetProperty=\"Width\" To=\"4\" Duration=\"0:0:0.15\"/>" +
                "                                  </Storyboard>" +
                "                                </BeginStoryboard>" +
                "                              </DataTrigger.ExitActions>" +
                "                            </DataTrigger>" +
                "                            <Trigger Property=\"IsDragging\" Value=\"True\">" +
                "                              <Setter TargetName=\"thumbPill\" Property=\"Background\" Value=\"" + p.ScrollThumbDrag + "\"/>" +
                "                              <Setter TargetName=\"thumbPill\" Property=\"Width\" Value=\"9\"/>" +
                "                              <Setter TargetName=\"thumbPill\" Property=\"CornerRadius\" Value=\"4.5\"/>" +
                "                              <Setter TargetName=\"thumbPill\" Property=\"Margin\" Value=\"0,0,1,0\"/>" +
                "                            </Trigger>" +
                "                          </ControlTemplate.Triggers>" +
                "                        </ControlTemplate>" +
                "                      </Thumb.Template>" +
                "                    </Thumb>" +
                "                  </Track.Thumb>" +
                "                </Track>" +
                "              </Grid>" +
                "              <ControlTemplate.Triggers>" +
                "                <Trigger Property=\"IsMouseOver\" Value=\"True\">" +
                "                  <Setter TargetName=\"trackBg\" Property=\"Background\" Value=\"" + p.ScrollTrackHover + "\"/>" +
                "                </Trigger>" +
                "              </ControlTemplate.Triggers>" +
                "            </ControlTemplate>" +
                "          </Setter.Value>" +
                "        </Setter>" +
                "      </Trigger>" +
                "      <Trigger Property=\"Orientation\" Value=\"Horizontal\">" +
                "        <Setter Property=\"Width\" Value=\"Auto\"/>" +
                "        <Setter Property=\"MinWidth\" Value=\"0\"/>" +
                "        <Setter Property=\"Height\" Value=\"13\"/>" +
                "        <Setter Property=\"MinHeight\" Value=\"13\"/>" +
                "        <Setter Property=\"Template\">" +
                "          <Setter.Value>" +
                "            <ControlTemplate TargetType=\"ScrollBar\">" +
                "              <Grid x:Name=\"sbRootH\" Background=\"Transparent\" Margin=\"3,0,3,2\">" +
                "                <Border x:Name=\"trackBgH\" Background=\"Transparent\" CornerRadius=\"5.5\" Height=\"11\" VerticalAlignment=\"Bottom\"/>" +
                "                <Track x:Name=\"PART_Track\" IsDirectionReversed=\"False\">" +
                "                  <Track.Thumb>" +
                "                    <Thumb>" +
                "                      <Thumb.Template>" +
                "                        <ControlTemplate TargetType=\"Thumb\">" +
                "                          <Border Background=\"Transparent\">" +
                "                            <Border x:Name=\"thumbPillH\" Height=\"4\" Background=\"" + p.ScrollThumb + "\" CornerRadius=\"2\" VerticalAlignment=\"Bottom\" Margin=\"0,0,0,2\"/>" +
                "                          </Border>" +
                "                          <ControlTemplate.Triggers>" +
                "                            <DataTrigger Binding=\"{Binding IsMouseOver, RelativeSource={RelativeSource AncestorType=ScrollBar}}\" Value=\"True\">" +
                "                              <Setter TargetName=\"thumbPillH\" Property=\"Background\" Value=\"" + p.ScrollThumbHover + "\"/>" +
                "                              <Setter TargetName=\"thumbPillH\" Property=\"CornerRadius\" Value=\"4.5\"/>" +
                "                              <Setter TargetName=\"thumbPillH\" Property=\"Margin\" Value=\"0,0,0,1\"/>" +
                "                              <DataTrigger.EnterActions>" +
                "                                <BeginStoryboard>" +
                "                                  <Storyboard>" +
                "                                    <DoubleAnimation Storyboard.TargetName=\"thumbPillH\" Storyboard.TargetProperty=\"Height\" To=\"9\" Duration=\"0:0:0.12\"/>" +
                "                                  </Storyboard>" +
                "                                </BeginStoryboard>" +
                "                              </DataTrigger.EnterActions>" +
                "                              <DataTrigger.ExitActions>" +
                "                                <BeginStoryboard>" +
                "                                  <Storyboard>" +
                "                                    <DoubleAnimation Storyboard.TargetName=\"thumbPillH\" Storyboard.TargetProperty=\"Height\" To=\"4\" Duration=\"0:0:0.15\"/>" +
                "                                  </Storyboard>" +
                "                                </BeginStoryboard>" +
                "                              </DataTrigger.ExitActions>" +
                "                            </DataTrigger>" +
                "                            <Trigger Property=\"IsDragging\" Value=\"True\">" +
                "                              <Setter TargetName=\"thumbPillH\" Property=\"Background\" Value=\"" + p.ScrollThumbDrag + "\"/>" +
                "                              <Setter TargetName=\"thumbPillH\" Property=\"Height\" Value=\"9\"/>" +
                "                              <Setter TargetName=\"thumbPillH\" Property=\"CornerRadius\" Value=\"4.5\"/>" +
                "                              <Setter TargetName=\"thumbPillH\" Property=\"Margin\" Value=\"0,0,0,1\"/>" +
                "                            </Trigger>" +
                "                          </ControlTemplate.Triggers>" +
                "                        </ControlTemplate>" +
                "                      </Thumb.Template>" +
                "                    </Thumb>" +
                "                  </Track.Thumb>" +
                "                </Track>" +
                "              </Grid>" +
                "              <ControlTemplate.Triggers>" +
                "                <Trigger Property=\"IsMouseOver\" Value=\"True\">" +
                "                  <Setter TargetName=\"trackBgH\" Property=\"Background\" Value=\"" + p.ScrollTrackHover + "\"/>" +
                "                </Trigger>" +
                "              </ControlTemplate.Triggers>" +
                "            </ControlTemplate>" +
                "          </Setter.Value>" +
                "        </Setter>" +
                "      </Trigger>" +
                "    </Style.Triggers>" +
                "  </Style>" +

                // Modern Fluent CheckBox
                "  <Style TargetType=\"CheckBox\">" +
                "    <Setter Property=\"Cursor\" Value=\"Hand\"/>" +
                "    <Setter Property=\"VerticalContentAlignment\" Value=\"Center\"/>" +
                "    <Setter Property=\"Foreground\" Value=\"" + p.TextSecondary + "\"/>" +
                "    <Setter Property=\"Template\">" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType=\"CheckBox\">" +
                "          <StackPanel Orientation=\"Horizontal\" VerticalAlignment=\"Center\">" +
                "            <Border x:Name=\"box\" Width=\"17\" Height=\"17\" CornerRadius=\"4.5\" Background=\"" + p.SurfaceBg + "\" BorderBrush=\"" + p.TextMuted + "\" BorderThickness=\"1.5\" VerticalAlignment=\"Center\">" +
                "              <Path x:Name=\"mark\" Data=\"M 3.5,8.5 L 6.8,11.8 L 12.8,4.8\" Stroke=\"#FFFFFF\" StrokeThickness=\"2\" StrokeStartLineCap=\"Round\" StrokeEndLineCap=\"Round\" StrokeLineJoin=\"Round\" Visibility=\"Collapsed\"/>" +
                "            </Border>" +
                "            <ContentPresenter Margin=\"8,0,0,0\" VerticalAlignment=\"Center\"/>" +
                "          </StackPanel>" +
                "          <ControlTemplate.Triggers>" +
                "            <Trigger Property=\"IsChecked\" Value=\"True\">" +
                "              <Setter TargetName=\"box\" Property=\"Background\" Value=\"" + p.Accent + "\"/>" +
                "              <Setter TargetName=\"box\" Property=\"BorderBrush\" Value=\"" + p.Accent + "\"/>" +
                "              <Setter TargetName=\"mark\" Property=\"Visibility\" Value=\"Visible\"/>" +
                "            </Trigger>" +
                "            <Trigger Property=\"IsMouseOver\" Value=\"True\">" +
                "              <Setter TargetName=\"box\" Property=\"BorderBrush\" Value=\"" + p.Accent + "\"/>" +
                "            </Trigger>" +
                "            <Trigger Property=\"IsEnabled\" Value=\"False\">" +
                "              <Setter Property=\"Opacity\" Value=\"0.45\"/>" +
                "            </Trigger>" +
                "          </ControlTemplate.Triggers>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +

                // Windows 11 Fluent Pill ToggleSwitch (Button-based so async UAC never breaks OneWay DataBinding!)
                "  <Style x:Key=\"FluentToggleSwitch\" TargetType=\"Button\">" +
                "    <Setter Property=\"Cursor\" Value=\"Hand\"/>" +
                "    <Setter Property=\"FocusVisualStyle\" Value=\"{x:Null}\"/>" +
                "    <Setter Property=\"Template\">" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType=\"Button\">" +
                "          <Border x:Name=\"track\" Width=\"40\" Height=\"22\" CornerRadius=\"11\" Background=\"" + p.NeutralPillBg + "\" BorderBrush=\"" + p.SecondaryBtnBorder + "\" BorderThickness=\"1.2\" Padding=\"2\">" +
                "            <Ellipse x:Name=\"knob\" Width=\"14\" Height=\"14\" Fill=\"" + p.TextMuted + "\" HorizontalAlignment=\"Left\" VerticalAlignment=\"Center\" Margin=\"1,0,0,0\"/>" +
                "          </Border>" +
                "          <ControlTemplate.Triggers>" +
                "            <DataTrigger Binding=\"{Binding IsEnabled}\" Value=\"True\">" +
                "              <Setter TargetName=\"track\" Property=\"Background\" Value=\"" + p.Accent + "\"/>" +
                "              <Setter TargetName=\"track\" Property=\"BorderBrush\" Value=\"" + p.Accent + "\"/>" +
                "              <Setter TargetName=\"knob\" Property=\"Fill\" Value=\"#FFFFFF\"/>" +
                "              <Setter TargetName=\"knob\" Property=\"HorizontalAlignment\" Value=\"Right\"/>" +
                "              <Setter TargetName=\"knob\" Property=\"Margin\" Value=\"0,0,1,0\"/>" +
                "            </DataTrigger>" +
                "            <Trigger Property=\"IsMouseOver\" Value=\"True\">" +
                "              <Setter TargetName=\"track\" Property=\"Opacity\" Value=\"0.88\"/>" +
                "            </Trigger>" +
                "            <Trigger Property=\"IsEnabled\" Value=\"False\">" +
                "              <Setter Property=\"Opacity\" Value=\"0.4\"/>" +
                "            </Trigger>" +
                "          </ControlTemplate.Triggers>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +

                // Sleek rounded ListBoxItem
                "  <Style x:Key=\"AppListItemStyle\" TargetType=\"ListBoxItem\">" +
                "    <Setter Property=\"HorizontalContentAlignment\" Value=\"Stretch\"/>" +
                "    <Setter Property=\"Padding\" Value=\"0\"/>" +
                "    <Setter Property=\"Margin\" Value=\"4,3\"/>" +
                "    <Setter Property=\"Cursor\" Value=\"Hand\"/>" +
                "    <Setter Property=\"FocusVisualStyle\" Value=\"{x:Null}\"/>" +
                "    <Setter Property=\"Template\">" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType=\"ListBoxItem\">" +
                "          <Border x:Name=\"rowBd\" Background=\"Transparent\" BorderBrush=\"Transparent\" BorderThickness=\"1\" CornerRadius=\"9\">" +
                "            <Grid>" +
                "              <Border x:Name=\"accentBar\" Width=\"3.5\" Height=\"28\" CornerRadius=\"2\" Background=\"" + p.Accent + "\" HorizontalAlignment=\"Left\" VerticalAlignment=\"Center\" Margin=\"2,0,0,0\" Visibility=\"Collapsed\"/>" +
                "              <ContentPresenter Margin=\"4,0,0,0\"/>" +
                "            </Grid>" +
                "          </Border>" +
                "          <ControlTemplate.Triggers>" +
                "            <Trigger Property=\"IsMouseOver\" Value=\"True\">" +
                "              <Setter TargetName=\"rowBd\" Property=\"Background\" Value=\"" + p.HoverBg + "\"/>" +
                "              <Setter TargetName=\"rowBd\" Property=\"BorderBrush\" Value=\"" + p.Border + "\"/>" +
                "            </Trigger>" +
                "            <Trigger Property=\"IsSelected\" Value=\"True\">" +
                "              <Setter TargetName=\"rowBd\" Property=\"Background\" Value=\"" + p.SelectedBg + "\"/>" +
                "              <Setter TargetName=\"rowBd\" Property=\"BorderBrush\" Value=\"" + p.SelectedBorder + "\"/>" +
                "              <Setter TargetName=\"accentBar\" Property=\"Visibility\" Value=\"Visible\"/>" +
                "            </Trigger>" +
                "          </ControlTemplate.Triggers>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +

                // Modern Fluent ComboBox
                "  <Style TargetType=\"ComboBox\">" +
                "    <Setter Property=\"Foreground\" Value=\"" + p.TextPrimary + "\"/>" +
                "    <Setter Property=\"Background\" Value=\"" + p.SurfaceBg + "\"/>" +
                "    <Setter Property=\"BorderBrush\" Value=\"" + p.SecondaryBtnBorder + "\"/>" +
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
                "                  <Border x:Name=\"cbBd\" Background=\"" + p.SecondaryBtnBg + "\" BorderBrush=\"" + p.SecondaryBtnBorder + "\" BorderThickness=\"1\" CornerRadius=\"7\">" +
                "                    <Path Data=\"M 0,0 L 4.5,4.5 L 9,0\" Stroke=\"" + p.TextMuted + "\" StrokeThickness=\"1.6\" StrokeStartLineCap=\"Round\" StrokeEndLineCap=\"Round\" HorizontalAlignment=\"Right\" VerticalAlignment=\"Center\" Margin=\"0,0,10,0\"/>" +
                "                  </Border>" +
                "                  <ControlTemplate.Triggers>" +
                "                    <Trigger Property=\"IsMouseOver\" Value=\"True\">" +
                "                      <Setter TargetName=\"cbBd\" Property=\"BorderBrush\" Value=\"" + p.Accent + "\"/>" +
                "                      <Setter TargetName=\"cbBd\" Property=\"Background\" Value=\"" + p.HoverBg + "\"/>" +
                "                    </Trigger>" +
                "                  </ControlTemplate.Triggers>" +
                "                </ControlTemplate>" +
                "              </ToggleButton.Template>" +
                "            </ToggleButton>" +
                "            <ContentPresenter IsHitTestVisible=\"False\" Content=\"{TemplateBinding SelectionBoxItem}\" VerticalAlignment=\"Center\" Margin=\"10,0,26,0\"/>" +
                "            <Popup IsOpen=\"{TemplateBinding IsDropDownOpen}\" Placement=\"Bottom\" AllowsTransparency=\"True\" Focusable=\"False\" PopupAnimation=\"Slide\">" +
                "              <Border Margin=\"0,4,0,8\" Background=\"" + p.SurfaceBg + "\" BorderBrush=\"" + p.Border + "\" BorderThickness=\"1\" CornerRadius=\"8\" Padding=\"4\" MinWidth=\"{TemplateBinding ActualWidth}\">" +
                "                <Border.Effect><DropShadowEffect BlurRadius=\"16\" ShadowDepth=\"4\" Opacity=\"0.22\" Color=\"#000000\"/></Border.Effect>" +
                "                <StackPanel IsItemsHost=\"True\"/>" +
                "              </Border>" +
                "            </Popup>" +
                "          </Grid>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +

                "  <Style TargetType=\"ComboBoxItem\">" +
                "    <Setter Property=\"Foreground\" Value=\"" + p.TextPrimary + "\"/>" +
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
                "              <Setter TargetName=\"cbiBd\" Property=\"Background\" Value=\"" + p.HoverBg + "\"/>" +
                "            </Trigger>" +
                "            <Trigger Property=\"IsSelected\" Value=\"True\">" +
                "              <Setter TargetName=\"cbiBd\" Property=\"Background\" Value=\"" + p.SelectedBg + "\"/>" +
                "            </Trigger>" +
                "          </ControlTemplate.Triggers>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +

                // Fluent ContextMenu
                "  <Style TargetType=\"ContextMenu\">" +
                "    <Setter Property=\"Background\" Value=\"" + p.SurfaceBg + "\"/>" +
                "    <Setter Property=\"BorderBrush\" Value=\"" + p.Border + "\"/>" +
                "    <Setter Property=\"Foreground\" Value=\"" + p.TextPrimary + "\"/>" +
                "    <Setter Property=\"Template\">" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType=\"ContextMenu\">" +
                "          <Border Background=\"" + p.SurfaceBg + "\" BorderBrush=\"" + p.Border + "\" BorderThickness=\"1\" CornerRadius=\"8\" Padding=\"4\">" +
                "            <Border.Effect><DropShadowEffect BlurRadius=\"14\" ShadowDepth=\"3\" Opacity=\"0.20\" Color=\"#000000\"/></Border.Effect>" +
                "            <StackPanel IsItemsHost=\"True\"/>" +
                "          </Border>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +

                "  <Style TargetType=\"MenuItem\">" +
                "    <Setter Property=\"Foreground\" Value=\"" + p.TextPrimary + "\"/>" +
                "    <Setter Property=\"Padding\" Value=\"10,6\"/>" +
                "    <Setter Property=\"Cursor\" Value=\"Hand\"/>" +
                "    <Setter Property=\"Template\">" +
                "      <Setter.Value>" +
                "        <ControlTemplate TargetType=\"MenuItem\">" +
                "          <Border x:Name=\"miBd\" Background=\"Transparent\" CornerRadius=\"5\" Padding=\"{TemplateBinding Padding}\">" +
                "            <ContentPresenter ContentSource=\"Header\" VerticalAlignment=\"Center\"/>" +
                "          </Border>" +
                "          <ControlTemplate.Triggers>" +
                "            <Trigger Property=\"IsHighlighted\" Value=\"True\">" +
                "              <Setter TargetName=\"miBd\" Property=\"Background\" Value=\"" + p.HoverBg + "\"/>" +
                "            </Trigger>" +
                "          </ControlTemplate.Triggers>" +
                "        </ControlTemplate>" +
                "      </Setter.Value>" +
                "    </Setter>" +
                "  </Style>" +

                "</ResourceDictionary>";

            return (ResourceDictionary)XamlReader.Parse(xaml);
        }

        // Crisp 16x16 inline vector icon paths
        public const string IconSearch = "M 7,1.5 A 5.5,5.5 0 1 0 7,12.5 A 5.5,5.5 0 1 0 7,1.5 Z M 11.2,11.2 L 14.5,14.5";
        public const string IconRefresh = "M 13.5,8 A 5.5,5.5 0 1 1 11.9,4.1 M 12.2,1.5 L 12.2,4.6 L 9.1,4.6";
        public const string IconFolder = "M 1.5,3.5 L 6,3.5 L 7.5,5.2 L 14.5,5.2 L 14.5,12.8 L 1.5,12.8 Z";
        public const string IconShield = "M 8,1.5 L 13.5,3.8 L 13.5,8.2 C 13.5,11.5 11,13.6 8,14.8 C 5,13.6 2.5,11.5 2.5,8.2 L 2.5,3.8 Z";
        public const string IconTrash = "M 2.5,4.2 L 13.5,4.2 M 6,4.2 L 6,2.3 L 10,2.3 L 10,4.2 M 4,4.2 L 4.7,13.8 L 11.3,13.8 L 12,4.2 M 6.6,7 L 6.6,11.2 M 9.4,7 L 9.4,11.2";
        public const string IconSparkle = "M 8,1.5 L 9.6,6.4 L 14.5,8 L 9.6,9.6 L 8,14.5 L 6.4,9.6 L 1.5,8 L 6.4,6.4 Z";
        public const string IconBrain = "M 6,2.5 C 3.8,2.5 2.5,4.2 2.5,6.2 C 2.5,7.4 3.1,8.3 3.5,8.8 C 3.1,9.5 3,10.5 3.6,11.6 C 4.3,12.8 5.6,13.5 7,13.5 L 7.5,13.5 L 7.5,2.5 Z M 10,2.5 C 12.2,2.5 13.5,4.2 13.5,6.2 C 13.5,7.4 12.9,8.3 12.5,8.8 C 12.9,9.5 13,10.5 12.4,11.6 C 11.7,12.8 10.4,13.5 9,13.5 L 8.5,13.5 L 8.5,2.5 Z";
        public const string IconWarning = "M 8,2 L 14.5,13.5 L 1.5,13.5 Z M 8,6.2 L 8,9.8 M 8,11.6 L 8,11.9";
        public const string IconCheck = "M 2.5,8.5 L 6.2,12.2 L 13.5,4.2";
        public const string IconLock = "M 4,7.2 L 12,7.2 L 12,13.5 L 4,13.5 Z M 5.5,7.2 L 5.5,5 C 5.5,3.4 6.6,2.2 8,2.2 C 9.4,2.2 10.5,3.4 10.5,5 L 10.5,7.2";
        public const string IconMoon = "M 13,9.8 A 5.5,5.5 0 1 1 6.2,3 A 4.4,4.4 0 0 0 13,9.8 Z";
        public const string IconSun = "M 8,4.6 A 3.4,3.4 0 1 0 8,11.4 A 3.4,3.4 0 1 0 8,4.6 Z M 8,1.4 L 8,2.8 M 8,13.2 L 8,14.6 M 1.4,8 L 2.8,8 M 13.2,8 L 14.6,8 M 3.3,3.3 L 4.3,4.3 M 11.7,11.7 L 12.7,12.7 M 12.7,3.3 L 11.7,4.3 M 4.3,11.7 L 3.3,12.7";
        public const string IconSystem = "M 2,3 L 14,3 L 14,11 L 2,11 Z M 5.5,13.8 L 10.5,13.8 M 8,11 L 8,13.8";
        public const string IconPower = "M 8,1.8 L 8,7.6 M 4.6,3.8 A 5.4,5.4 0 1 0 11.4,3.8";
        public const string IconApps = "M 2,2 L 6.8,2 L 6.8,6.8 L 2,6.8 Z M 9.2,2 L 14,2 L 14,6.8 L 9.2,6.8 Z M 2,9.2 L 6.8,9.2 L 6.8,14 L 2,14 Z M 9.2,9.2 L 14,9.2 L 14,14 L 9.2,14 Z";
        public const string IconInfo = "M 8,1.5 A 6.5,6.5 0 1 0 8,14.5 A 6.5,6.5 0 1 0 8,1.5 Z M 8,7.2 L 8,11.2 M 8,4.6 L 8,5.0";

        public static UIElement CreateVectorIcon(string pathData, string strokeHex, double size, double strokeWidth)
        {
            Canvas c = new Canvas { Width = size, Height = size };
            System.Windows.Shapes.Path p = new System.Windows.Shapes.Path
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
                    Opacity = 0.24,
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
            cv.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 4,17.5 C 9.5,20.5 16.5,14.5 19.5,6"),
                Stroke = Brushes.White,
                StrokeThickness = 2.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            cv.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 8,20 C 13,20.8 18,17.2 20.2,12"),
                Stroke = new SolidColorBrush(Color.FromArgb(165, 255, 255, 255)),
                StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            cv.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 7.5,3 L 8.8,6.2 L 12,7.5 L 8.8,8.8 L 7.5,12 L 6.2,8.8 L 3,7.5 L 6.2,6.2 Z"),
                Fill = Brushes.White
            });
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
                BlurRadius = IsDark ? 18 : 14,
                ShadowDepth = 2,
                Direction = 270,
                Opacity = Palette.ShadowOpacity,
                Color = (Color)ColorConverter.ConvertFromString(Palette.ShadowColor)
            };
        }

        public static string GetPastelColorForName(string name, out string fgHex)
        {
            string[] lightBgs = new string[] { "#DBEAFE", "#E0E7FF", "#FCE7F3", "#DCFCE7", "#FEF3C7", "#CCFBF1", "#F3E8FF", "#FFE4E6" };
            string[] lightFgs = new string[] { "#1D4ED8", "#4338CA", "#BE185D", "#15803D", "#B45309", "#0F766E", "#7E22CE", "#BE123C" };
            string[] darkBgs = new string[] { "#1B2E4B", "#23254D", "#401C32", "#143425", "#3B2B12", "#123433", "#2E1C42", "#401B24" };
            string[] darkFgs = new string[] { "#60A5FA", "#818CF8", "#F472B6", "#4ADE80", "#FBBF24", "#2DD4BF", "#C084FC", "#FB7185" };

            int hash = 0;
            if (!string.IsNullOrEmpty(name))
            {
                for (int i = 0; i < name.Length; i++)
                {
                    hash = (hash * 31 + name[i]) & 0x7FFFFFFF;
                }
            }
            int idx = hash % lightBgs.Length;
            if (IsDark)
            {
                fgHex = darkFgs[idx];
                return darkBgs[idx];
            }
            fgHex = lightFgs[idx];
            return lightBgs[idx];
        }
    }
}
