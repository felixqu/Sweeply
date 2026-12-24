using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sweeply
{
    public static class IconHelper
    {
        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern uint ExtractIconEx(string szFileName, int nIconIndex, IntPtr[] phiconLarge, IntPtr[] phiconSmall, uint nIcons);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        // Thread-safe frozen ImageSource cache keyed by resolved path + index (makes refreshes near-instant)
        private static readonly ConcurrentDictionary<string, ImageSource> Cache =
            new ConcurrentDictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public static ImageSource LoadAppIcon(InstalledApp app)
        {
            if (app == null) return null;

            try
            {
                if (app.IsAppx && !string.IsNullOrWhiteSpace(app.AppxLogoPath) && File.Exists(app.AppxLogoPath))
                {
                    return GetOrLoadImageFile(app.AppxLogoPath);
                }

                // 1. Try DisplayIcon
                if (!string.IsNullOrWhiteSpace(app.DisplayIcon))
                {
                    ImageSource src = ExtractFromIconSpec(app.DisplayIcon);
                    if (src != null) return src;
                }

                // 2. Try executable extracted from UninstallString
                if (!string.IsNullOrWhiteSpace(app.UninstallString))
                {
                    string exe = RegistryScanner.ExtractExecutablePath(app.UninstallString);
                    if (!string.IsNullOrWhiteSpace(exe) && File.Exists(exe))
                    {
                        string fileName = Path.GetFileName(exe).ToLowerInvariant();
                        if (fileName != "msiexec.exe" && fileName != "rundll32.exe" && fileName != "cmd.exe")
                        {
                            ImageSource src = GetOrExtractFromFile(exe, 0);
                            if (src != null) return src;
                        }
                    }
                }

                // 3. Try first main exe in InstallLocation
                if (!string.IsNullOrWhiteSpace(app.InstallLocation) && Directory.Exists(app.InstallLocation))
                {
                    try
                    {
                        string[] exes = Directory.GetFiles(app.InstallLocation, "*.exe", SearchOption.TopDirectoryOnly);
                        for (int i = 0; i < exes.Length; i++)
                        {
                            string fn = Path.GetFileName(exes[i]).ToLowerInvariant();
                            if (fn.Contains("unins") || fn.Contains("update") || fn.Contains("crash")) continue;
                            ImageSource src = GetOrExtractFromFile(exes[i], 0);
                            if (src != null) return src;
                        }
                    }
                    catch { }
                }
            }
            catch { }

            return null;
        }

        public static ImageSource LoadStartupIcon(StartupItem item)
        {
            if (item == null) return null;
            try
            {
                if (!string.IsNullOrWhiteSpace(item.ExecutablePath) && File.Exists(item.ExecutablePath))
                {
                    ImageSource src = GetOrExtractFromFile(item.ExecutablePath, 0);
                    if (src != null) return src;
                }
                if (!string.IsNullOrWhiteSpace(item.LocationPath) && File.Exists(item.LocationPath))
                {
                    ImageSource src = GetOrExtractFromFile(item.LocationPath, 0);
                    if (src != null) return src;
                }
            }
            catch { }
            return null;
        }

        private static ImageSource GetOrLoadImageFile(string path)
        {
            string key = "IMG|" + path;
            ImageSource cached;
            if (Cache.TryGetValue(key, out cached)) return cached;

            ImageSource loaded = LoadImageFile(path);
            Cache.TryAdd(key, loaded);
            return loaded;
        }

        private static ImageSource GetOrExtractFromFile(string filePath, int iconIndex)
        {
            string key = "ICO|" + filePath + "|" + iconIndex;
            ImageSource cached;
            if (Cache.TryGetValue(key, out cached)) return cached;

            ImageSource loaded = ExtractFromFile(filePath, iconIndex);
            Cache.TryAdd(key, loaded);
            return loaded;
        }

        private static ImageSource LoadImageFile(string path)
        {
            try
            {
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 40;
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private static ImageSource ExtractFromIconSpec(string spec)
        {
            string raw = spec.Trim();
            int iconIndex = 0;
            string path = raw;

            int commaIdx = raw.LastIndexOf(',');
            if (commaIdx > 0)
            {
                string after = raw.Substring(commaIdx + 1).Trim().Trim('"');
                int parsed;
                if (int.TryParse(after, out parsed))
                {
                    iconIndex = parsed;
                    path = raw.Substring(0, commaIdx);
                }
            }

            path = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            if (!File.Exists(path)) return null;

            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp")
            {
                return GetOrLoadImageFile(path);
            }

            return GetOrExtractFromFile(path, iconIndex);
        }

        private static ImageSource ExtractFromFile(string filePath, int iconIndex)
        {
            IntPtr[] large = new IntPtr[1];
            IntPtr[] small = new IntPtr[1];
            try
            {
                uint count = ExtractIconEx(filePath, iconIndex, large, small, 1);
                IntPtr hIcon = large[0] != IntPtr.Zero ? large[0] : small[0];
                if (count > 0 && hIcon != IntPtr.Zero)
                {
                    BitmapSource bs = Imaging.CreateBitmapSourceFromHIcon(
                        hIcon,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromWidthAndHeight(36, 36));
                    bs.Freeze();
                    return bs;
                }
            }
            catch { }
            finally
            {
                if (large[0] != IntPtr.Zero) DestroyIcon(large[0]);
                if (small[0] != IntPtr.Zero) DestroyIcon(small[0]);
            }

            try
            {
                using (Icon ico = Icon.ExtractAssociatedIcon(filePath))
                {
                    if (ico != null)
                    {
                        BitmapSource bs = Imaging.CreateBitmapSourceFromHIcon(
                            ico.Handle,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromWidthAndHeight(36, 36));
                        bs.Freeze();
                        return bs;
                    }
                }
            }
            catch { }

            return null;
        }
    }
}
