using System;
using System.Drawing;

namespace SoundCloudDesktop
{
    internal sealed class ThemeDefinition
    {
        public string Id;
        public string DisplayName;
        public bool DarkTitleBar;
        public Color ToolbarBg;
        public Color BodyBg;
        public Color BorderColor;
        public Color AccentColor;
        public Color TextPrimary;
        public Color TextMuted;
        public Color ButtonHover;
        public Color ButtonDown;
        public Color MenuBg;
        public Color MenuHover;
        public Color MenuBorder;
        public Color MenuText;
        public Color MenuMuted;
    }

    internal static class ThemeCatalog
    {
        public static readonly ThemeDefinition[] All = new ThemeDefinition[]
        {
            Create(
                "original",
                "Original Web (Dark Shell)",
                true,
                0x141414, 0x121212, 0x282828, 0xFF5500,
                0xE8E8E8, 0x9C9C9C, 0x2C2C2C, 0x3E3E3E,
                0x181818, 0x2E2E2E, 0x343434, 0xEEEEEE, 0x787878),
            Create(
                "dark",
                "Dark Obsidian",
                true,
                0x161618, 0x111113, 0x2D2D32, 0xFF5500,
                0xECECEF, 0x9A9AA2, 0x2B2B30, 0x3A3A42,
                0x1B1B1E, 0x2E2E35, 0x383840, 0xF0F0F4, 0x888892),
            Create(
                "amoled",
                "Midnight OLED",
                true,
                0x050505, 0x000000, 0x1E1E1E, 0xFF5500,
                0xF2F2F2, 0x8A8A8A, 0x1A1A1A, 0x2A2A2A,
                0x0A0A0A, 0x202020, 0x282828, 0xF2F2F2, 0x777777),
            Create(
                "light",
                "Light Classic",
                false,
                0xF4F4F6, 0xFFFFFF, 0xDCDCE0, 0xFF5500,
                0x1A1A1D, 0x66666E, 0xE4E4E8, 0xD4D4DA,
                0xFFFFFF, 0xEFEFF3, 0xD2D2D8, 0x1A1A1D, 0x888890),
            Create(
                "cyber",
                "Synthwave Purple",
                true,
                0x151022, 0x0E0A18, 0x2D2246, 0xC05CFF,
                0xF0E9FF, 0x9D8EC0, 0x271D40, 0x372959,
                0x191329, 0x2C2147, 0x3A2B5C, 0xF2ECFF, 0x8A78B0),
            Create(
                "ocean",
                "Deep Ocean",
                true,
                0x0E1722, 0x091018, 0x1E3044, 0x22B8CF,
                0xE6F1FA, 0x85A1BA, 0x19293B, 0x233A52,
                0x111C29, 0x1D3045, 0x29415C, 0xE8F3FC, 0x7A96B0),
            Create(
                "aurawave",
                "AuraWave Midnight",
                true,
                0x13131C, 0x0E0E14, 0x28283A, 0xA855F7,
                0xF0F0F7, 0x9898B0, 0x1F1F2E, 0x2D2D42,
                0x161622, 0x242436, 0x2E2E44, 0xF0F0F7, 0x9898B0),
            Create(
                "retro",
                "Retro Synth / 80s Cassette",
                true,
                0x1B1222, 0x130C1A, 0x42284E, 0xFF7A2F,
                0xFFF1DF, 0xC7A899, 0x2A1B36, 0x3A254A,
                0x1E1426, 0x2E1F3B, 0x4A2E58, 0xFFF1DF, 0xC7A899),
            Create(
                "snoop",
                "Snoop Dogg / West Coast Gold",
                true,
                0x0D1A14, 0x08120D, 0x244032, 0xF5C542,
                0xF4F8EC, 0x97B3A2, 0x162B21, 0x213E30,
                0x0F1F18, 0x193226, 0x2A4B3A, 0xF4F8EC, 0x97B3A2),
            Create(
                "yandex",
                "\u041C\u043E\u044F \u0432\u043E\u043B\u043D\u0430 (Yandex Pulse)",
                true,
                0x141418, 0x0C0C0F, 0x2A2A32, 0xFFCC00,
                0xF7F7FA, 0x9B9BA8, 0x22222A, 0x2E2E38,
                0x18181D, 0x26262E, 0x343440, 0xF7F7FA, 0x9B9BA8)
        };

        public static ThemeDefinition GetById(string id)
        {
            if (!string.IsNullOrEmpty(id))
            {
                string trimmed = id.Trim();
                for (int i = 0; i < All.Length; i++)
                {
                    if (string.Equals(All[i].Id, trimmed, StringComparison.OrdinalIgnoreCase))
                    {
                        return All[i];
                    }
                }
            }
            return All[0];
        }

        private static ThemeDefinition Create(
            string id,
            string displayName,
            bool darkTitleBar,
            int toolbarBg,
            int bodyBg,
            int borderColor,
            int accentColor,
            int textPrimary,
            int textMuted,
            int buttonHover,
            int buttonDown,
            int menuBg,
            int menuHover,
            int menuBorder,
            int menuText,
            int menuMuted)
        {
            ThemeDefinition theme = new ThemeDefinition();
            theme.Id = id;
            theme.DisplayName = displayName;
            theme.DarkTitleBar = darkTitleBar;
            theme.ToolbarBg = Hex(toolbarBg);
            theme.BodyBg = Hex(bodyBg);
            theme.BorderColor = Hex(borderColor);
            theme.AccentColor = Hex(accentColor);
            theme.TextPrimary = Hex(textPrimary);
            theme.TextMuted = Hex(textMuted);
            theme.ButtonHover = Hex(buttonHover);
            theme.ButtonDown = Hex(buttonDown);
            theme.MenuBg = Hex(menuBg);
            theme.MenuHover = Hex(menuHover);
            theme.MenuBorder = Hex(menuBorder);
            theme.MenuText = Hex(menuText);
            theme.MenuMuted = Hex(menuMuted);
            return theme;
        }

        private static Color Hex(int rgb)
        {
            return Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        }
    }
}
