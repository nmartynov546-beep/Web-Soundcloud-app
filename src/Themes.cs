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
                0x18181D, 0x26262E, 0x343440, 0xF7F7FA, 0x9B9BA8),
            Create(
                "graphite",
                "Graphite / Slate",
                true,
                0x2B2D31, 0x1E1F22, 0x383A40, 0x60A5FA,
                0xF2F3F5, 0x949BA4, 0x35373C, 0x404249,
                0x232428, 0x35373C, 0x3F4147, 0xF2F3F5, 0x949BA4),
            Create(
                "nord",
                "Midnight Blue / Nord",
                true,
                0x242D3A, 0x1B222C, 0x344052, 0x88C0D0,
                0xECEFF4, 0x9AA5B8, 0x2E3847, 0x384456,
                0x1F2732, 0x2E3847, 0x3B4759, 0xECEFF4, 0x9AA5B8),
            Create(
                "dracula",
                "Muted Plum / Dracula",
                true,
                0x282A36, 0x1E1F29, 0x3B3E52, 0xBD93F9,
                0xF8F8F2, 0x9FA3BD, 0x343746, 0x414558,
                0x21222C, 0x343746, 0x44475A, 0xF8F8F2, 0x9FA3BD),
            Create(
                "gruvbox",
                "Warm Espresso / Gruvbox",
                true,
                0x282828, 0x1D2021, 0x3C3836, 0xD79921,
                0xEBDBB2, 0xA89984, 0x363432, 0x45413E,
                0x222324, 0x32302F, 0x45403D, 0xEBDBB2, 0xA89984),
            Create(
                "forest",
                "Deep Moss / Forest",
                true,
                0x1D2621, 0x141B17, 0x2E3D34, 0x73B088,
                0xE8F1EB, 0x8EA395, 0x26322B, 0x303F36,
                0x18201C, 0x26322B, 0x34443B, 0xE8F1EB, 0x8EA395),
            Create(
                "sakura",
                "Dusk Rose / Sakura",
                true,
                0x282026, 0x1D171C, 0x3D303A, 0xD98EA8,
                0xF5ECF0, 0xAE9AA4, 0x342A32, 0x42353F,
                0x211A20, 0x342A32, 0x463843, 0xF5ECF0, 0xAE9AA4),
            Create(
                "paper",
                "Warm Paper / Light Fluent",
                false,
                0xF3F3F3, 0xFFFFFF, 0xE0E0E4, 0xFF5500,
                0x1F2328, 0x57606A, 0xE6E6EA, 0xD8D8DE,
                0xFFFFFF, 0xF0F0F4, 0xD6D6DC, 0x1F2328, 0x6E7781),
            Create(
                "custom",
                "Custom Background Image",
                true,
                0x16161C, 0x0E0E14, 0x2C2C38, 0x60A5FA,
                0xF2F3F7, 0xA6AAB8, 0x24242E, 0x323240,
                0x18181F, 0x282834, 0x383848, 0xF2F3F7, 0x989CAC)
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
