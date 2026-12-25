using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace Sweeply
{
    public enum ThemePreference
    {
        System,
        Light,
        Dark
    }

    public class AppSettingsData
    {
        public ThemePreference ThemeMode { get; set; }
        public double WindowWidth { get; set; }
        public double WindowHeight { get; set; }
        public bool IsMaximized { get; set; }

        // LLM / AI Advisor configuration (API key encrypted via Windows DPAPI CurrentUser)
        public string AiPreset { get; set; }
        public string AiBaseUrl { get; set; }
        public string AiApiKey { get; set; }
        public string AiModel { get; set; }

        public AppSettingsData()
        {
            ThemeMode = ThemePreference.System;
            WindowWidth = 1240;
            WindowHeight = 800;
            IsMaximized = false;
            AiPreset = "DeepSeek";
            AiBaseUrl = "https://api.deepseek.com/v1";
            AiApiKey = string.Empty;
            AiModel = "deepseek-chat";
        }

        public static bool IsLoopbackEndpoint(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            Uri uri;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri)) return false;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return uri.IsLoopback;
        }

        public static bool IsLocalOrPrivateEndpoint(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            Uri uri;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri)) return false;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            if (uri.IsLoopback) return true;

            string host = (uri.Host ?? string.Empty).Trim('[', ']');
            if (string.IsNullOrWhiteSpace(host)) return false;

            IPAddress ip;
            if (IPAddress.TryParse(host, out ip))
            {
                if (IPAddress.IsLoopback(ip)) return true;
                byte[] b = ip.GetAddressBytes();
                if (ip.AddressFamily == AddressFamily.InterNetwork && b.Length == 4)
                {
                    if (b[0] == 10) return true;                                  // 10.0.0.0/8
                    if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;     // 172.16.0.0/12
                    if (b[0] == 192 && b[1] == 168) return true;                  // 192.168.0.0/16
                    if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return true;    // 100.64.0.0/10 (Tailscale / CGNAT)
                    if (b[0] == 169 && b[1] == 254) return true;                  // 169.254.0.0/16 (link-local)
                    if (b[0] == 127) return true;                                 // 127.0.0.0/8
                    return false;
                }
                if (ip.AddressFamily == AddressFamily.InterNetworkV6 && b.Length == 16)
                {
                    return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || (b[0] & 0xFE) == 0xFC; // fc00::/7 ULA
                }
                return false;
            }

            // Single-label intranet hostname or reserved local domain suffix
            if (host.IndexOf('.') < 0) return true;
            return host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
                   host.EndsWith(".lan", StringComparison.OrdinalIgnoreCase) ||
                   host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase) ||
                   host.EndsWith(".home.arpa", StringComparison.OrdinalIgnoreCase);
        }

        public bool IsAiConfigured()
        {
            if (string.IsNullOrWhiteSpace(AiBaseUrl) || string.IsNullOrWhiteSpace(AiModel)) return false;
            Uri uri;
            if (!Uri.TryCreate(AiBaseUrl.Trim(), UriKind.Absolute, out uri)) return false;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            // Loopback and private LAN / Tailscale self-hosted endpoints (HTTP or HTTPS, key optional)
            if (IsLocalOrPrivateEndpoint(AiBaseUrl)) return true;
            // Public internet endpoints must use HTTPS and have a non-empty API key
            return string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
                   !string.IsNullOrWhiteSpace(AiApiKey);
        }
    }

    public static class AppSettings
    {
        private static AppSettingsData _current;
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Sweeply.DPAPI.v1");
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static string SettingsPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Sweeply",
                    "settings.ini");
            }
        }

        public static AppSettingsData Current
        {
            get
            {
                if (_current == null) _current = LoadFromPath(SettingsPath);
                return _current;
            }
        }

        public static AppSettingsData Reload()
        {
            _current = LoadFromPath(SettingsPath);
            return _current;
        }

        public static AppSettingsData LoadFromPath(string path)
        {
            AppSettingsData data = new AppSettingsData();
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return data;

            string[] lines = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    lines = File.ReadAllLines(path, Encoding.UTF8);
                    break;
                }
                catch (IOException)
                {
                    if (attempt < 2) System.Threading.Thread.Sleep(40);
                }
                catch
                {
                    break;
                }
            }
            if (lines == null) return data;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = (lines[i] ?? string.Empty).Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string val = line.Substring(eq + 1).Trim();

                if (key == "theme")
                {
                    if (string.Equals(val, "dark", StringComparison.OrdinalIgnoreCase)) data.ThemeMode = ThemePreference.Dark;
                    else if (string.Equals(val, "light", StringComparison.OrdinalIgnoreCase)) data.ThemeMode = ThemePreference.Light;
                    else data.ThemeMode = ThemePreference.System;
                }
                else if (key == "width")
                {
                    double w;
                    if (double.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out w) && w >= 900 && w <= 3840) data.WindowWidth = w;
                }
                else if (key == "height")
                {
                    double h;
                    if (double.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out h) && h >= 580 && h <= 2160) data.WindowHeight = h;
                }
                else if (key == "maximized")
                {
                    data.IsMaximized = string.Equals(val, "true", StringComparison.OrdinalIgnoreCase);
                }
                else if (key == "ai_preset")
                {
                    if (!string.IsNullOrWhiteSpace(val)) data.AiPreset = val;
                }
                else if (key == "ai_base_url")
                {
                    if (!string.IsNullOrWhiteSpace(val)) data.AiBaseUrl = val;
                }
                else if (key == "ai_model")
                {
                    if (!string.IsNullOrWhiteSpace(val)) data.AiModel = val;
                }
                else if (key == "ai_key_enc")
                {
                    data.AiApiKey = UnprotectString(val);
                }
            }

            return data;
        }

        public static string SanitizeIniValue(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            return value.Replace("\r", string.Empty).Replace("\n", string.Empty).Trim();
        }

        public static void Save()
        {
            string ignored;
            TrySave(out ignored);
        }

        public static bool TrySave(out string errorMessage)
        {
            return TrySaveToPath(SettingsPath, Current, out errorMessage);
        }

        public static bool TrySaveToPath(string path, AppSettingsData d, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (string.IsNullOrWhiteSpace(path) || d == null)
            {
                errorMessage = "配置路径或数据为空。";
                return false;
            }

            string encKey = string.Empty;
            if (!string.IsNullOrEmpty(d.AiApiKey))
            {
                string protectErr;
                if (!TryProtectString(d.AiApiKey, out encKey, out protectErr))
                {
                    errorMessage = "API Key 本机 DPAPI 加密失败：" + protectErr;
                    return false;
                }
            }

            string tempPath = path + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                string themeVal = "system";
                if (d.ThemeMode == ThemePreference.Light) themeVal = "light";
                else if (d.ThemeMode == ThemePreference.Dark) themeVal = "dark";

                string safePreset = SanitizeIniValue(string.IsNullOrEmpty(d.AiPreset) ? "DeepSeek" : d.AiPreset);
                string safeUrl = SanitizeIniValue(d.AiBaseUrl);
                string safeModel = SanitizeIniValue(d.AiModel);

                List<string> lines = new List<string>();
                lines.Add("theme=" + themeVal);
                lines.Add("width=" + Math.Round(d.WindowWidth).ToString(System.Globalization.CultureInfo.InvariantCulture));
                lines.Add("height=" + Math.Round(d.WindowHeight).ToString(System.Globalization.CultureInfo.InvariantCulture));
                lines.Add("maximized=" + (d.IsMaximized ? "true" : "false"));
                lines.Add("ai_preset=" + safePreset);
                lines.Add("ai_base_url=" + safeUrl);
                lines.Add("ai_model=" + safeModel);
                lines.Add("ai_key_enc=" + encKey);

                File.WriteAllLines(tempPath, lines.ToArray(), Utf8NoBom);

                Exception copyErr = null;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    try
                    {
                        File.Copy(tempPath, path, true);
                        copyErr = null;
                        break;
                    }
                    catch (IOException ex)
                    {
                        copyErr = ex;
                        if (attempt < 2) System.Threading.Thread.Sleep(50);
                    }
                }
                if (copyErr != null)
                {
                    errorMessage = "写入配置文件失败：" + copyErr.Message;
                    return false;
                }

                // Read-back verification ensures disk matches saved values
                AppSettingsData verified = LoadFromPath(path);
                bool ok =
                    string.Equals(verified.AiBaseUrl ?? string.Empty, safeUrl, StringComparison.Ordinal) &&
                    string.Equals(verified.AiModel ?? string.Empty, safeModel, StringComparison.Ordinal) &&
                    string.Equals(verified.AiApiKey ?? string.Empty, d.AiApiKey ?? string.Empty, StringComparison.Ordinal);
                if (!ok)
                {
                    errorMessage = "配置写入后回读校验不一致，请检查目录权限或磁盘空间。";
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                errorMessage = "保存配置文件异常：" + ex.Message;
                return false;
            }
            finally
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            }
        }

        public static void SaveWindowGeometry(double width, double height, bool isMaximized)
        {
            SaveWindowGeometryToPath(SettingsPath, width, height, isMaximized);
        }

        public static bool SaveWindowGeometryToPath(string path, double width, double height, bool isMaximized)
        {
            try
            {
                // Always reload latest on-disk settings first so closing a window never overwrites saved LLM/theme config
                AppSettingsData disk = LoadFromPath(path);
                if (width >= 900 && width <= 3840) disk.WindowWidth = width;
                if (height >= 580 && height <= 2160) disk.WindowHeight = height;
                disk.IsMaximized = isMaximized;

                if (_current != null && string.Equals(path, SettingsPath, StringComparison.OrdinalIgnoreCase))
                {
                    _current.WindowWidth = disk.WindowWidth;
                    _current.WindowHeight = disk.WindowHeight;
                    _current.IsMaximized = disk.IsMaximized;
                }

                string err;
                return TrySaveToPath(path, disk, out err);
            }
            catch
            {
                return false;
            }
        }

        private static bool TryProtectString(string plain, out string encoded, out string errorMessage)
        {
            encoded = string.Empty;
            errorMessage = string.Empty;
            if (string.IsNullOrEmpty(plain)) return true;
            try
            {
                byte[] raw = Encoding.UTF8.GetBytes(plain);
                byte[] enc = ProtectedData.Protect(raw, Entropy, DataProtectionScope.CurrentUser);
                encoded = Convert.ToBase64String(enc);
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        private static string UnprotectString(string encoded)
        {
            if (string.IsNullOrWhiteSpace(encoded)) return string.Empty;
            try
            {
                byte[] enc = Convert.FromBase64String(encoded.Trim());
                byte[] raw = ProtectedData.Unprotect(enc, Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(raw);
            }
            catch
            {
                return string.Empty;
            }
        }

        public static bool DetectWindowsDarkTheme()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("AppsUseLightTheme");
                        if (v != null && Convert.ToInt32(v) == 0) return true;
                    }
                }
            }
            catch { }
            return false;
        }
    }
}
