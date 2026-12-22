using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SoundCloudDesktop
{
    internal sealed class AppSettings
    {
        public int WindowX = -1;
        public int WindowY = -1;
        public int WindowWidth = 1280;
        public int WindowHeight = 820;
        public bool IsMaximized = false;
        public bool CloseToTray = true;
        public bool AlwaysOnTop = false;
        public bool Borderless = false;
        public bool ShowToolbar = true;
        public bool HideUpsellBanners = true;
        public bool BlockAds = true;
        public double ZoomFactor = 1.0;
        public string HomeUrl = "https://soundcloud.com/discover";
        public string ThemeId = "original";
        public string CustomBgPath = "";
        public int CustomBgDim = 55;
        public int CustomBgBlur = 8;
        public bool DynamicCoverAccent = false;
        public string LyricsProvider = "lrclib";
        public string YandexMusicToken = "";
        public string AudioQuality = "high";
        public bool DpiBypassEnabled = true;
        public string DpiBypassMode = "auto";
        public bool DohEnabled = true;
        public string CustomProxy = "";
        public string ProxyScope = "soundcloud";
        public bool AutoRegionUnlock = true;
        public bool DiscordRpcEnabled = true;
        public bool GlobalHotkeysEnabled = true;
        public string ToolbarHidden = "";
        public string ToolbarOrder = "";
        public string ToolbarSize = "M";
        public int ToolbarHeight = 0;
        public string ToolbarBgColor = "";

        public static string AppDataRoot
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "SoundCloudDesktop");
            }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(AppDataRoot, "settings.cfg"); }
        }

        public static string UserDataFolder
        {
            get { return Path.Combine(AppDataRoot, "WebView2Profile"); }
        }

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            try
            {
                if (!File.Exists(SettingsPath)) return s;
                string[] lines = File.ReadAllLines(SettingsPath, Encoding.UTF8);
                Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string raw in lines)
                {
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    int idx = raw.IndexOf('=');
                    if (idx <= 0) continue;
                    string k = raw.Substring(0, idx).Trim();
                    string v = raw.Substring(idx + 1).Trim();
                    map[k] = v;
                }

                s.WindowX = ReadInt(map, "WindowX", s.WindowX);
                s.WindowY = ReadInt(map, "WindowY", s.WindowY);
                s.WindowWidth = Math.Max(420, ReadInt(map, "WindowWidth", s.WindowWidth));
                s.WindowHeight = Math.Max(140, ReadInt(map, "WindowHeight", s.WindowHeight));
                s.IsMaximized = ReadBool(map, "IsMaximized", s.IsMaximized);
                s.CloseToTray = ReadBool(map, "CloseToTray", s.CloseToTray);
                s.AlwaysOnTop = ReadBool(map, "AlwaysOnTop", s.AlwaysOnTop);
                s.Borderless = ReadBool(map, "Borderless", s.Borderless);
                s.ShowToolbar = ReadBool(map, "ShowToolbar", s.ShowToolbar);
                s.HideUpsellBanners = ReadBool(map, "HideUpsellBanners", s.HideUpsellBanners);
                s.BlockAds = ReadBool(map, "BlockAds", s.BlockAds);
                s.ZoomFactor = Math.Max(0.5, Math.Min(2.0, ReadDouble(map, "ZoomFactor", s.ZoomFactor)));
                string home;
                if (map.TryGetValue("HomeUrl", out home) && home.StartsWith("https://soundcloud.com", StringComparison.OrdinalIgnoreCase))
                {
                    s.HomeUrl = home;
                }
                string themeId;
                if (map.TryGetValue("ThemeId", out themeId))
                {
                    s.ThemeId = ThemeCatalog.GetById(themeId).Id;
                }
                string customBgPath;
                if (map.TryGetValue("CustomBgPath", out customBgPath))
                {
                    s.CustomBgPath = customBgPath.Trim();
                }
                s.CustomBgDim = Math.Max(0, Math.Min(90, ReadInt(map, "CustomBgDim", s.CustomBgDim)));
                s.CustomBgBlur = Math.Max(0, Math.Min(24, ReadInt(map, "CustomBgBlur", s.CustomBgBlur)));
                s.DynamicCoverAccent = ReadBool(map, "DynamicCoverAccent", false);
                string lyricsProvider;
                if (map.TryGetValue("LyricsProvider", out lyricsProvider))
                {
                    s.LyricsProvider = string.Equals(lyricsProvider, "yandex", StringComparison.OrdinalIgnoreCase) ? "yandex" : "lrclib";
                }
                string ymToken;
                if (map.TryGetValue("YandexMusicToken", out ymToken))
                {
                    s.YandexMusicToken = ymToken.Trim();
                }
                string aq;
                if (map.TryGetValue("AudioQuality", out aq))
                {
                    string norm = aq.Trim().ToLowerInvariant();
                    s.AudioQuality = (norm == "auto" || norm == "mp3" || norm == "high") ? norm : "high";
                }
                s.DpiBypassEnabled = ReadBool(map, "DpiBypassEnabled", s.DpiBypassEnabled);
                string bypassMode;
                if (map.TryGetValue("DpiBypassMode", out bypassMode))
                {
                    s.DpiBypassMode = BypassConfig.NormalizeMode(bypassMode);
                }
                s.DohEnabled = ReadBool(map, "DohEnabled", s.DohEnabled);
                string customProxy;
                if (map.TryGetValue("CustomProxy", out customProxy))
                {
                    s.CustomProxy = customProxy.Trim();
                }
                string proxyScope;
                if (map.TryGetValue("ProxyScope", out proxyScope))
                {
                    s.ProxyScope = NormalizeProxyScope(proxyScope);
                }
                s.AutoRegionUnlock = ReadBool(map, "AutoRegionUnlock", true);
                s.DiscordRpcEnabled = ReadBool(map, "DiscordRpcEnabled", true);
                s.GlobalHotkeysEnabled = ReadBool(map, "GlobalHotkeysEnabled", true);
                string tbHidden;
                if (map.TryGetValue("ToolbarHidden", out tbHidden))
                {
                    s.ToolbarHidden = tbHidden.Trim();
                }
                string tbOrder;
                if (map.TryGetValue("ToolbarOrder", out tbOrder))
                {
                    s.ToolbarOrder = tbOrder.Trim();
                }
                string tbSize;
                if (map.TryGetValue("ToolbarSize", out tbSize))
                {
                    s.ToolbarSize = NormalizeToolbarSize(tbSize);
                }
                s.ToolbarHeight = NormalizeToolbarHeight(ReadInt(map, "ToolbarHeight", 0));
                string tbBg;
                if (map.TryGetValue("ToolbarBgColor", out tbBg))
                {
                    s.ToolbarBgColor = NormalizeHexColor(tbBg);
                }
            }
            catch
            {
                // Fallback to defaults if file is corrupted
            }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(AppDataRoot);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("WindowX=" + WindowX.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("WindowY=" + WindowY.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("WindowWidth=" + WindowWidth.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("WindowHeight=" + WindowHeight.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("IsMaximized=" + IsMaximized.ToString());
                sb.AppendLine("CloseToTray=" + CloseToTray.ToString());
                sb.AppendLine("AlwaysOnTop=" + AlwaysOnTop.ToString());
                sb.AppendLine("Borderless=" + Borderless.ToString());
                sb.AppendLine("ShowToolbar=" + ShowToolbar.ToString());
                sb.AppendLine("HideUpsellBanners=" + HideUpsellBanners.ToString());
                sb.AppendLine("BlockAds=" + BlockAds.ToString());
                sb.AppendLine("ZoomFactor=" + ZoomFactor.ToString("0.00", CultureInfo.InvariantCulture));
                sb.AppendLine("HomeUrl=" + HomeUrl);
                sb.AppendLine("ThemeId=" + ThemeCatalog.GetById(ThemeId).Id);
                if (!string.IsNullOrEmpty(CustomBgPath))
                {
                    sb.AppendLine("CustomBgPath=" + CustomBgPath.Trim());
                }
                sb.AppendLine("CustomBgDim=" + Math.Max(0, Math.Min(90, CustomBgDim)).ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("CustomBgBlur=" + Math.Max(0, Math.Min(24, CustomBgBlur)).ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("DynamicCoverAccent=" + DynamicCoverAccent.ToString());
                sb.AppendLine("LyricsProvider=" + (string.Equals(LyricsProvider, "yandex", StringComparison.OrdinalIgnoreCase) ? "yandex" : "lrclib"));
                if (!string.IsNullOrEmpty(YandexMusicToken))
                {
                    sb.AppendLine("YandexMusicToken=" + YandexMusicToken);
                }
                sb.AppendLine("AudioQuality=" + NormalizeAudioQuality(AudioQuality));
                sb.AppendLine("DpiBypassEnabled=" + DpiBypassEnabled.ToString());
                sb.AppendLine("DpiBypassMode=" + BypassConfig.NormalizeMode(DpiBypassMode));
                sb.AppendLine("DohEnabled=" + DohEnabled.ToString());
                if (!string.IsNullOrEmpty(CustomProxy))
                {
                    sb.AppendLine("CustomProxy=" + CustomProxy.Trim());
                }
                sb.AppendLine("ProxyScope=" + NormalizeProxyScope(ProxyScope));
                sb.AppendLine("AutoRegionUnlock=" + AutoRegionUnlock);
                sb.AppendLine("DiscordRpcEnabled=" + DiscordRpcEnabled);
                sb.AppendLine("GlobalHotkeysEnabled=" + GlobalHotkeysEnabled);
                if (!string.IsNullOrEmpty(ToolbarHidden))
                {
                    sb.AppendLine("ToolbarHidden=" + ToolbarHidden.Trim());
                }
                if (!string.IsNullOrEmpty(ToolbarOrder))
                {
                    sb.AppendLine("ToolbarOrder=" + ToolbarOrder.Trim());
                }
                sb.AppendLine("ToolbarSize=" + NormalizeToolbarSize(ToolbarSize));
                if (ToolbarHeight > 0)
                {
                    sb.AppendLine("ToolbarHeight=" + NormalizeToolbarHeight(ToolbarHeight).ToString(CultureInfo.InvariantCulture));
                }
                string normTbBg = NormalizeHexColor(ToolbarBgColor);
                if (!string.IsNullOrEmpty(normTbBg))
                {
                    sb.AppendLine("ToolbarBgColor=" + normTbBg);
                }
                File.WriteAllText(SettingsPath, sb.ToString(), Encoding.UTF8);
            }
            catch
            {
                // Best effort save
            }
        }

        public static string NormalizeAudioQuality(string val)
        {
            if (string.IsNullOrEmpty(val)) return "high";
            string norm = val.Trim().ToLowerInvariant();
            return (norm == "auto" || norm == "mp3" || norm == "high") ? norm : "high";
        }

        public static string NormalizeToolbarSize(string val)
        {
            if (string.IsNullOrEmpty(val)) return "M";
            string norm = val.Trim().ToUpperInvariant();
            return (norm == "S" || norm == "M" || norm == "L") ? norm : "M";
        }

        public static int NormalizeToolbarHeight(int val)
        {
            if (val <= 0) return 0;
            return Math.Max(32, Math.Min(64, val));
        }

        public static string NormalizeHexColor(string val)
        {
            if (string.IsNullOrWhiteSpace(val)) return "";
            string s = val.Trim();
            if (!s.StartsWith("#", StringComparison.Ordinal)) s = "#" + s;
            if (s.Length != 7) return "";
            for (int i = 1; i < 7; i++)
            {
                char c = s[i];
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex) return "";
            }
            return s.ToLowerInvariant();
        }

        public static string NormalizeProxyScope(string val)
        {
            if (string.IsNullOrEmpty(val)) return "soundcloud";
            string norm = val.Trim().ToLowerInvariant();
            if (norm == "all" || norm == "global") return "all";
            return "soundcloud";
        }

        private static int ReadInt(Dictionary<string, string> map, string key, int def)
        {
            string val;
            int parsed;
            if (map.TryGetValue(key, out val) && int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                return parsed;
            return def;
        }

        private static bool ReadBool(Dictionary<string, string> map, string key, bool def)
        {
            string val;
            bool parsed;
            if (map.TryGetValue(key, out val) && bool.TryParse(val, out parsed))
                return parsed;
            return def;
        }

        private static double ReadDouble(Dictionary<string, string> map, string key, double def)
        {
            string val;
            double parsed;
            if (map.TryGetValue(key, out val) && double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                return parsed;
            return def;
        }
    }
}
