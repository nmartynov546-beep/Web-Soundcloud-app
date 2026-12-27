using System;

namespace SoundCloudDesktop
{
    internal static class WebBridge
    {
        public static readonly string InitScript = @"
(function () {
    if (window.__scDesktopInit) return;
    window.__scDesktopInit = true;

    const STYLE_ID = 'sc-desktop-injected-style';
    const THEME_IDS = ['aurawave', 'retro', 'snoop', 'yandex', 'dark', 'amoled', 'light', 'cyber', 'ocean', 'graphite', 'nord', 'dracula', 'gruvbox', 'forest', 'sakura', 'paper', 'custom'];

    if (typeof window.__scDesktopThemeId !== 'string') {
        window.__scDesktopThemeId = 'original';
    }
    if (typeof window.__scDesktopAdBlock !== 'boolean') {
        window.__scDesktopAdBlock = true;
    }
    if (typeof window.__scDesktopAudioQuality !== 'string') {
        window.__scDesktopAudioQuality = 'high';
    }
    if (typeof window.__awUserPaused !== 'boolean') {
        window.__awUserPaused = false;
    }
    if (typeof window.__scDesktopDynamicAccent !== 'boolean') {
        window.__scDesktopDynamicAccent = false;
    }
    if (!window.__scDesktopCustomBg) {
        window.__scDesktopCustomBg = { dataUri: '', dim: 55, blur: 8 };
    }

    function isAnyPlaybackActive() {
        try {
            if (window.__scEngineState && window.__scEngineState.active) {
                const ea = document.getElementById('aw-engine-audio');
                if (ea && !ea.paused && !ea.ended) return true;
            }
            const pb = document.querySelector('.playControls__play.playing, .playControl.playing');
            if (pb) return true;
            const medias = document.querySelectorAll('audio, video');
            for (let i = 0; i < medias.length; i++) {
                if (medias[i] && !medias[i].paused && !medias[i].ended) return true;
            }
        } catch (_) {}
        return false;
    }

    // Guard navigator.mediaSession so OS/SMTC/YouTube audio-focus events never toggle a paused track back into playing
    (function installMediaSessionGuard() {
        try {
            const ms = navigator.mediaSession;
            if (!ms || typeof ms.setActionHandler !== 'function' || ms.__awMsGuarded) return;
            ms.__awMsGuarded = true;
            const origSetHandler = ms.setActionHandler.bind(ms);
            const rawHandlers = Object.create(null);

            function strictPauseHandler(details) {
                window.__awUserPaused = true;
                try { ms.playbackState = 'paused'; } catch (_) {}
                if (window.__scEngineState && window.__scEngineState.active) {
                    const ea = document.getElementById('aw-engine-audio');
                    if (ea && !ea.paused) {
                        try { ea.pause(); } catch (_) {}
                    }
                    return;
                }
                if (!isAnyPlaybackActive()) return;
                const fn = rawHandlers.pause || rawHandlers.stop;
                if (typeof fn === 'function') {
                    try { fn(details); } catch (_) {}
                }
                try {
                    const medias = document.querySelectorAll('audio, video');
                    for (let i = 0; i < medias.length; i++) {
                        if (medias[i] && !medias[i].paused) medias[i].pause();
                    }
                } catch (_) {}
            }

            function safePlayHandler(details) {
                if (isAnyPlaybackActive()) return;
                if (window.__awUserPaused && !document.hasFocus()) return;
                window.__awUserPaused = false;
                if (window.__scEngineState && window.__scEngineState.active) {
                    const ea = document.getElementById('aw-engine-audio');
                    if (ea && ea.paused) {
                        try { ea.play().catch(function () {}); } catch (_) {}
                    }
                    return;
                }
                const fn = rawHandlers.play;
                if (typeof fn === 'function') {
                    try { fn(details); } catch (_) {}
                }
            }

            ms.setActionHandler = function (action, handler) {
                rawHandlers[action] = handler;
                if (action === 'pause' || action === 'stop') {
                    return origSetHandler(action, handler ? strictPauseHandler : null);
                }
                if (action === 'play') {
                    return origSetHandler(action, handler ? safePlayHandler : null);
                }
                return origSetHandler(action, handler);
            };
        } catch (_) {}
    })();

    function normalizeThemeId(themeId) {
        if (typeof themeId !== 'string') return 'original';
        const normalized = themeId.trim().toLowerCase();
        return THEME_IDS.indexOf(normalized) !== -1 ? normalized : 'original';
    }

    function applyThemeClass(themeId) {
        const resolved = normalizeThemeId(themeId);
        window.__scDesktopThemeId = resolved;
        const root = document.documentElement;
        if (!root || !root.classList) return;

        const classes = Array.prototype.slice.call(root.classList);
        for (let i = 0; i < classes.length; i++) {
            if (classes[i].indexOf('sc-theme-') === 0) {
                root.classList.remove(classes[i]);
            }
        }
        if (resolved !== 'original') {
            root.classList.add('sc-theme-' + resolved);
        }
        try {
            root.dataset.scTheme = resolved;
            root.dataset.scDark = (resolved === 'light' || resolved === 'paper') ? '0' : '1';
        } catch (_) {}
    }

    function syncThemeClass() {
        const root = document.documentElement;
        if (!root || !root.classList) return;
        let themeSrc = window.__scDesktopThemeId;
        try { if (window.top !== window && window.top.__scDesktopThemeId) themeSrc = window.top.__scDesktopThemeId; } catch (_) {}
        const resolved = normalizeThemeId(themeSrc);
        const expected = resolved !== 'original' ? ('sc-theme-' + resolved) : null;
        const classes = Array.prototype.slice.call(root.classList);
        let hasExpected = expected === null;
        let hasStale = false;
        for (let i = 0; i < classes.length; i++) {
            const cls = classes[i];
            if (cls.indexOf('sc-theme-') === 0) {
                if (cls === expected) {
                    hasExpected = true;
                } else {
                    hasStale = true;
                }
            }
        }
        if (!hasExpected || hasStale) {
            applyThemeClass(resolved);
        }
    }

    function ensureStyle() {
        syncThemeClass();
        if (document.getElementById(STYLE_ID)) return;
        const style = document.createElement('style');
        style.id = STYLE_ID;
        style.textContent = `
            /* Custom scrollbar (defaults to SoundCloud dark look for 'original') */
            ::-webkit-scrollbar { width: 10px; height: 10px; }
            ::-webkit-scrollbar-track { background: var(--sc-scroll-track, #141414); }
            ::-webkit-scrollbar-thumb {
                background: var(--sc-scroll-thumb, #383838);
                border-radius: 5px;
                border: 2px solid var(--sc-scroll-track, #141414);
            }
            ::-webkit-scrollbar-thumb:hover { background: var(--sc-accent, #ff5500); }

            /* Default tokens (used by lyrics overlay/page even in 'original' theme) */
            :root {
                --sc-bg: #121212;
                --sc-bg-rgb: 18, 18, 18;
                --sc-surface: #181818;
                --sc-surface-2: #222222;
                --sc-border: #2d2d2d;
                --sc-text: #ffffff;
                --sc-muted: #9a9aa2;
                --sc-accent: #ff5500;
                --sc-accent-rgb: 255, 85, 0;
                --sc-accent-text: #ffffff;
            }

            /* Theme token definitions (never active for 'original') */
            html.sc-theme-aurawave {
                color-scheme: dark;
                --sc-bg: #0e0e14;
                --sc-bg-rgb: 14, 14, 20;
                --sc-surface: #13131c;
                --sc-surface-2: #1f1f2e;
                --sc-border: #28283a;
                --sc-text: #f0f0f7;
                --sc-muted: #9898b0;
                --sc-accent: #a855f7;
                --sc-accent-rgb: 168, 85, 247;
                --sc-accent-text: #ffffff;
                --sc-scroll-track: #0e0e14;
                --sc-scroll-thumb: #2d2d42;
            }
            html.sc-theme-retro {
                color-scheme: dark;
                --sc-bg: #130c1a;
                --sc-bg-rgb: 19, 12, 26;
                --sc-surface: #1b1222;
                --sc-surface-2: #2a1b36;
                --sc-border: #42284e;
                --sc-text: #fff1df;
                --sc-muted: #c7a899;
                --sc-accent: #ff7a2f;
                --sc-accent-rgb: 255, 122, 47;
                --sc-accent-text: #160903;
                --sc-scroll-track: #130c1a;
                --sc-scroll-thumb: #4a2e58;
            }
            html.sc-theme-snoop {
                color-scheme: dark;
                --sc-bg: #08120d;
                --sc-bg-rgb: 8, 18, 13;
                --sc-surface: #0d1a14;
                --sc-surface-2: #162b21;
                --sc-border: #244032;
                --sc-text: #f4f8ec;
                --sc-muted: #97b3a2;
                --sc-accent: #f5c542;
                --sc-accent-rgb: 245, 197, 66;
                --sc-accent-text: #07130d;
                --sc-scroll-track: #08120d;
                --sc-scroll-thumb: #2a4b3a;
            }
            html.sc-theme-yandex {
                color-scheme: dark;
                --sc-bg: #0c0c0f;
                --sc-bg-rgb: 12, 12, 15;
                --sc-surface: #141418;
                --sc-surface-2: #22222a;
                --sc-border: #2a2a32;
                --sc-text: #f7f7fa;
                --sc-muted: #9b9ba8;
                --sc-accent: #ffcc00;
                --sc-accent-rgb: 255, 204, 0;
                --sc-accent-text: #101014;
                --sc-scroll-track: #0c0c0f;
                --sc-scroll-thumb: #2e2e38;
            }
            html.sc-theme-dark {
                color-scheme: dark;
                --sc-bg: #111113;
                --sc-bg-rgb: 17, 17, 19;
                --sc-surface: #18181b;
                --sc-surface-2: #222226;
                --sc-border: #2d2d32;
                --sc-text: #ececef;
                --sc-muted: #9a9aa2;
                --sc-accent: #ff5500;
                --sc-accent-rgb: 255, 85, 0;
                --sc-accent-text: #ffffff;
                --sc-scroll-track: #111113;
                --sc-scroll-thumb: #35353b;
            }
            html.sc-theme-amoled {
                color-scheme: dark;
                --sc-bg: #000000;
                --sc-bg-rgb: 0, 0, 0;
                --sc-surface: #0a0a0a;
                --sc-surface-2: #141414;
                --sc-border: #1e1e1e;
                --sc-text: #f2f2f2;
                --sc-muted: #8a8a8a;
                --sc-accent: #ff5500;
                --sc-accent-rgb: 255, 85, 0;
                --sc-accent-text: #ffffff;
                --sc-scroll-track: #000000;
                --sc-scroll-thumb: #2b2b2b;
            }
            html.sc-theme-light {
                color-scheme: light;
                --sc-bg: #ffffff;
                --sc-bg-rgb: 255, 255, 255;
                --sc-surface: #f4f4f6;
                --sc-surface-2: #e9e9ee;
                --sc-border: #dcdce0;
                --sc-text: #1a1a1d;
                --sc-muted: #66666e;
                --sc-accent: #ff5500;
                --sc-accent-rgb: 255, 85, 0;
                --sc-accent-text: #ffffff;
                --sc-scroll-track: #f4f4f6;
                --sc-scroll-thumb: #c4c4cc;
            }
            html.sc-theme-cyber {
                color-scheme: dark;
                --sc-bg: #0e0a18;
                --sc-bg-rgb: 14, 10, 24;
                --sc-surface: #151022;
                --sc-surface-2: #1f1733;
                --sc-border: #2d2246;
                --sc-text: #f0e9ff;
                --sc-muted: #9d8ec0;
                --sc-accent: #c05cff;
                --sc-accent-rgb: 192, 92, 255;
                --sc-accent-text: #ffffff;
                --sc-scroll-track: #0e0a18;
                --sc-scroll-thumb: #3a2b5c;
            }
            html.sc-theme-ocean {
                color-scheme: dark;
                --sc-bg: #091018;
                --sc-bg-rgb: 9, 16, 24;
                --sc-surface: #0e1722;
                --sc-surface-2: #152233;
                --sc-border: #1e3044;
                --sc-text: #e6f1fa;
                --sc-muted: #85a1ba;
                --sc-accent: #22b8cf;
                --sc-accent-rgb: 34, 184, 207;
                --sc-accent-text: #06131a;
                --sc-scroll-track: #091018;
                --sc-scroll-thumb: #263d56;
            }
            html.sc-theme-graphite {
                color-scheme: dark;
                --sc-bg: #1e1f22;
                --sc-bg-rgb: 30, 31, 34;
                --sc-surface: #2b2d31;
                --sc-surface-2: #35373c;
                --sc-border: #383a40;
                --sc-text: #f2f3f5;
                --sc-muted: #949ba4;
                --sc-accent: #60a5fa;
                --sc-accent-rgb: 96, 165, 250;
                --sc-accent-text: #0b1220;
                --sc-scroll-track: #1e1f22;
                --sc-scroll-thumb: #404249;
            }
            html.sc-theme-nord {
                color-scheme: dark;
                --sc-bg: #1b222c;
                --sc-bg-rgb: 27, 34, 44;
                --sc-surface: #242d3a;
                --sc-surface-2: #2e3847;
                --sc-border: #344052;
                --sc-text: #eceff4;
                --sc-muted: #9aa5b8;
                --sc-accent: #88c0d0;
                --sc-accent-rgb: 136, 192, 208;
                --sc-accent-text: #0f1720;
                --sc-scroll-track: #1b222c;
                --sc-scroll-thumb: #3b4759;
            }
            html.sc-theme-dracula {
                color-scheme: dark;
                --sc-bg: #1e1f29;
                --sc-bg-rgb: 30, 31, 41;
                --sc-surface: #282a36;
                --sc-surface-2: #343746;
                --sc-border: #3b3e52;
                --sc-text: #f8f8f2;
                --sc-muted: #9fa3bd;
                --sc-accent: #bd93f9;
                --sc-accent-rgb: 189, 147, 249;
                --sc-accent-text: #151020;
                --sc-scroll-track: #1e1f29;
                --sc-scroll-thumb: #44475a;
            }
            html.sc-theme-gruvbox {
                color-scheme: dark;
                --sc-bg: #1d2021;
                --sc-bg-rgb: 29, 32, 33;
                --sc-surface: #282828;
                --sc-surface-2: #363432;
                --sc-border: #3c3836;
                --sc-text: #ebdbb2;
                --sc-muted: #a89984;
                --sc-accent: #d79921;
                --sc-accent-rgb: 215, 153, 33;
                --sc-accent-text: #1a1407;
                --sc-scroll-track: #1d2021;
                --sc-scroll-thumb: #45403d;
            }
            html.sc-theme-forest {
                color-scheme: dark;
                --sc-bg: #141b17;
                --sc-bg-rgb: 20, 27, 23;
                --sc-surface: #1d2621;
                --sc-surface-2: #26322b;
                --sc-border: #2e3d34;
                --sc-text: #e8f1eb;
                --sc-muted: #8ea395;
                --sc-accent: #73b088;
                --sc-accent-rgb: 115, 176, 136;
                --sc-accent-text: #0b1610;
                --sc-scroll-track: #141b17;
                --sc-scroll-thumb: #34443b;
            }
            html.sc-theme-sakura {
                color-scheme: dark;
                --sc-bg: #1d171c;
                --sc-bg-rgb: 29, 23, 28;
                --sc-surface: #282026;
                --sc-surface-2: #342a32;
                --sc-border: #3d303a;
                --sc-text: #f5ecf0;
                --sc-muted: #ae9aa4;
                --sc-accent: #d98ea8;
                --sc-accent-rgb: 217, 142, 168;
                --sc-accent-text: #1f0e16;
                --sc-scroll-track: #1d171c;
                --sc-scroll-thumb: #463843;
            }
            html.sc-theme-paper {
                color-scheme: light;
                --sc-bg: #ffffff;
                --sc-bg-rgb: 255, 255, 255;
                --sc-surface: #f3f3f3;
                --sc-surface-2: #e9e9ec;
                --sc-border: #e0e0e4;
                --sc-text: #1f2328;
                --sc-muted: #57606a;
                --sc-accent: #ff5500;
                --sc-accent-rgb: 255, 85, 0;
                --sc-accent-text: #ffffff;
                --sc-scroll-track: #f3f3f3;
                --sc-scroll-thumb: #c8c8d0;
            }
            html.sc-theme-custom {
                color-scheme: dark;
                --sc-bg: rgba(14, 14, 20, 0.52);
                --sc-bg-rgb: 14, 14, 20;
                --sc-surface: rgba(20, 20, 28, 0.72);
                --sc-surface-2: rgba(34, 34, 46, 0.78);
                --sc-border: rgba(255, 255, 255, 0.12);
                --sc-text: #f2f3f7;
                --sc-muted: #b0b4c2;
                --sc-accent: #60a5fa;
                --sc-accent-rgb: 96, 165, 250;
                --sc-accent-text: #0b1220;
                --sc-scroll-track: rgba(14, 14, 20, 0.5);
                --sc-scroll-thumb: rgba(255, 255, 255, 0.22);
            }
            #sc-desktop-custom-bg {
                position: fixed;
                inset: -24px;
                z-index: -2;
                background-size: cover;
                background-position: center;
                background-repeat: no-repeat;
                pointer-events: none;
                display: none;
            }
            #sc-desktop-custom-bg-dim {
                position: fixed;
                inset: 0;
                z-index: -1;
                pointer-events: none;
                display: none;
            }
            html.sc-theme-custom #sc-desktop-custom-bg,
            html.sc-theme-custom #sc-desktop-custom-bg-dim {
                display: block;
            }

            /* Map SoundCloud native CSS custom properties so buttons/toggles/icons follow theme */
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom),
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) body {
                --special-color: var(--sc-accent);
                --special-rgb: var(--sc-accent-rgb);
                --font-special-color: var(--sc-accent);
                --primary-color: var(--sc-accent);
                --secondary-color: var(--sc-surface-2);
                --surface-color: var(--sc-surface);
                --background-base-color: var(--sc-bg);
                --background-surface: var(--sc-surface);
                --background-surface-color: var(--sc-bg);
                --surface-primary: var(--sc-surface);
                --surface-secondary: var(--sc-surface-2);
                --border-primary: var(--sc-border);
                --border-secondary: var(--sc-border);
                --highlight-color: var(--sc-surface-2);
                --background-highlight-color: var(--sc-surface-2);
                --font-primary-color: var(--sc-text);
                --font-secondary-color: var(--sc-muted);
                --link-color: var(--sc-accent);
                --font-link-color: var(--sc-accent);
                --button-special-background-color: var(--sc-accent);
                --button-special-font-color: var(--sc-accent-text);
                --button-special-border-color: var(--sc-accent);
                --button-primary-background-color: var(--sc-accent);
                --button-primary-font-color: var(--sc-accent-text);
                --button-primary-border-color: var(--sc-accent);
                --button-secondary-background-color: var(--sc-surface-2);
                --button-secondary-font-color: var(--sc-text);
                --button-secondary-border-color: var(--sc-border);
                --button-secondary-selected-background-color: var(--sc-accent);
                --button-secondary-selected-font-color: var(--sc-accent-text);
                --button-secondary-selected-border-color: var(--sc-accent);
                --button-tertiary-background-color: var(--sc-surface-2);
                --button-tertiary-font-color: var(--sc-text);
                --button-tertiary-selected-font-color: var(--sc-accent);
                --checkbox-checked-background-color: var(--sc-accent);
                --checkbox-checked-border-color: var(--sc-accent);
                --toggle-on-body-background-color: var(--sc-accent);
            }

            /* Scoped theme styles (shared across all non-original themes via CSS variables) */
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) body,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) #app,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) #content,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .l-container,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .l-content,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .l-main,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .l-sidebar-right,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .l-fluid-fixed,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .stream__list,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .home,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .homeMain,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .trendingByGenre,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .likesModule,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .lazyLoadingList,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .l-inner-fullwidth,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-background-dark,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-background-light,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-background-white {
                background-color: var(--sc-bg) !important;
                color: var(--sc-text) !important;
                border-color: var(--sc-border) !important;
            }

            /* Custom theme: keep layout shells transparent so global wallpaper flows seamlessly edge-to-edge without stacked tint or sidebar seam */
            html.sc-theme-custom {
                background-color: #0d0d10 !important;
                --sc-scroll-track: transparent;
                margin: 0 !important;
                padding-right: 0 !important;
                width: 100% !important;
                min-height: 100vh !important;
            }
            html.sc-theme-custom ::-webkit-scrollbar-track {
                background: transparent !important;
            }
            html.sc-theme-custom body {
                margin: 0 !important;
                padding-right: 0 !important;
                width: 100% !important;
            }
            html.sc-theme-custom body,
            html.sc-theme-custom #app,
            html.sc-theme-custom #content,
            html.sc-theme-custom .l-container,
            html.sc-theme-custom .l-content,
            html.sc-theme-custom .l-main,
            html.sc-theme-custom .l-sidebar-right,
            html.sc-theme-custom .streamSidebar,
            html.sc-theme-custom .l-fluid-fixed,
            html.sc-theme-custom .stream__list,
            html.sc-theme-custom .home,
            html.sc-theme-custom .homeMain,
            html.sc-theme-custom .trendingByGenre,
            html.sc-theme-custom .likesModule,
            html.sc-theme-custom .lazyLoadingList,
            html.sc-theme-custom .l-inner-fullwidth,
            html.sc-theme-custom .sc-background-dark,
            html.sc-theme-custom .sc-background-light,
            html.sc-theme-custom .sc-background-white {
                background: transparent !important;
                background-color: transparent !important;
                box-shadow: none !important;
            }
            html.sc-theme-custom .l-sidebar-right,
            html.sc-theme-custom .streamSidebar {
                border: 0 !important;
            }
            html.sc-theme-custom body,
            html.sc-theme-custom #app,
            html.sc-theme-custom #content,
            html.sc-theme-custom .l-container.l-content,
            html.sc-theme-custom .l-fluid-fixed {
                min-height: 100vh !important;
            }

            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .soundList__item,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sound__body,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .header,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .modal__modal,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .dropdownContent,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .commentForm__wrapper,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .listenEngagement,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .trackItem,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .compactTrackListItem,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sidebarModule,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .whoToFollowModule,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .mixedSelectionModule,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .recentlyPlayedModule,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playableTile,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .audibleTile,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .tileGallery__sliderPanel,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .queue,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .queue__panel,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .queueItemView,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .artistTools,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .artistTools__item,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .artistTools__tile,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .artistToolsModule,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .insightsModule,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .artistInsights,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .creatorInsights,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .trendingByGenre__item,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .trendingByGenre__chip,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .likesModule__item,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .mixedSelectionModule__content,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-secondary,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-tertiary {
                background-color: var(--sc-surface) !important;
                color: var(--sc-text) !important;
                border-color: var(--sc-border) !important;
            }

            /* Ensure light themes override SoundCloud dark-mode tokens and nested dark containers */
            html[data-sc-dark=""0""],
            html[data-sc-dark=""0""] body,
            html[data-sc-dark=""0""] .theme-dark,
            html[data-sc-dark=""0""] [data-theme=""dark""] {
                color-scheme: light !important;
                --color-background: var(--sc-bg) !important;
                --color-surface: var(--sc-surface) !important;
                --color-surface-hover: var(--sc-surface-2) !important;
                --color-text: var(--sc-text) !important;
                --color-text-secondary: var(--sc-muted) !important;
                --background-base-color: var(--sc-bg) !important;
                --background-surface: var(--sc-surface) !important;
                --background-surface-color: var(--sc-bg) !important;
                --background-dark-color: var(--sc-bg) !important;
                --surface-dark-color: var(--sc-surface) !important;
                --surface-primary: var(--sc-surface) !important;
                --surface-secondary: var(--sc-surface-2) !important;
                --font-primary-color: var(--sc-text) !important;
                --font-secondary-color: var(--sc-muted) !important;
                --font-dark-color: var(--sc-text) !important;
                --border-primary: var(--sc-border) !important;
                --border-secondary: var(--sc-border) !important;
            }
            html[data-sc-dark=""0""] .theme-dark,
            html[data-sc-dark=""0""] [data-theme=""dark""],
            html[data-sc-dark=""0""] .home *,
            html[data-sc-dark=""0""] .mixedSelectionModule *,
            html[data-sc-dark=""0""] .trendingByGenre *,
            html[data-sc-dark=""0""] .likesModule *,
            html[data-sc-dark=""0""] .artistTools *,
            html[data-sc-dark=""0""] .insightsModule * {
                border-color: var(--sc-border) !important;
            }
            html[data-sc-dark=""0""] .mixedSelectionModule,
            html[data-sc-dark=""0""] .trendingByGenre,
            html[data-sc-dark=""0""] .likesModule,
            html[data-sc-dark=""0""] .artistTools,
            html[data-sc-dark=""0""] .insightsModule {
                color: var(--sc-text) !important;
            }

            /* Modern frosted SoundCloud redesign across themed modes */
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .header {
                background-color: rgba(var(--sc-bg-rgb, 24, 24, 24), 0.56) !important;
                backdrop-filter: blur(18px) saturate(1.4) !important;
                -webkit-backdrop-filter: blur(18px) saturate(1.4) !important;
                border-bottom: 1px solid var(--sc-border) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .header__inner,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .header__left,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .header__middle,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .header__right,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .header__logo,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .header__navMenu,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .header__userNav {
                background: transparent !important;
                background-color: transparent !important;
                backdrop-filter: none !important;
                -webkit-backdrop-filter: none !important;
                border-bottom: 0 !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playableTile,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .audibleTile,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sound__body,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sidebarModule,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .whoToFollowModule,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .mixedSelectionModule,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .recentlyPlayedModule {
                border-radius: 14px !important;
                border: 1px solid var(--sc-border) !important;
                transition: transform .22s cubic-bezier(.22,1,.36,1), box-shadow .22s ease, border-color .22s ease !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playableTile:hover,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .audibleTile:hover {
                transform: translateY(-3px) !important;
                border-color: rgba(var(--sc-accent-rgb), 0.55) !important;
                box-shadow: 0 12px 28px rgba(0, 0, 0, 0.34) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playableTile__artwork,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .audibleTile__artwork {
                border-radius: 10px !important;
                overflow: hidden !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playControls::before {
                content: '' !important;
                position: absolute !important;
                inset: 0 !important;
                z-index: -1 !important;
                pointer-events: none !important;
                border-radius: inherit !important;
                background-color: rgba(var(--sc-bg-rgb, 24, 24, 24), 0.56) !important;
                backdrop-filter: blur(18px) saturate(1.4) !important;
                -webkit-backdrop-filter: blur(18px) saturate(1.4) !important;
                border-top: 1px solid var(--sc-border) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playControls,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playControls__bg,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playControls__wrapper,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playControls__inner {
                background: transparent !important;
                background-color: transparent !important;
                border: 0 !important;
                isolation: auto !important;
                backdrop-filter: none !important;
                -webkit-backdrop-filter: none !important;
                transform: none !important;
                filter: none !important;
                opacity: 1 !important;
                will-change: auto !important;
                contain: none !important;
                overflow: visible !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playControls__elements,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playControls__soundBadge,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackSoundBadge {
                background: transparent !important;
                background-color: transparent !important;
                border: 0 !important;
            }
            .queue,
            .queue__panel {
                z-index: 260 !important;
            }

            /* Signature Style 1: AuraWave Midnight (cosmic violet-pink-cyan obsidian) */
            html.sc-theme-aurawave body,
            html.sc-theme-aurawave #app {
                background-image: radial-gradient(circle at 16% 18%, rgba(168, 85, 247, 0.16), transparent 46%), radial-gradient(circle at 84% 78%, rgba(34, 211, 238, 0.12), transparent 48%), radial-gradient(circle at 52% 42%, rgba(236, 72, 153, 0.08), transparent 54%) !important;
                background-attachment: fixed !important;
            }
            html.sc-theme-aurawave .playControl {
                background-image: linear-gradient(135deg, #a855f7, #ec4899) !important;
                box-shadow: 0 0 18px rgba(168, 85, 247, 0.45) !important;
            }

            /* Signature Style 2: Retro Synth / 80s Cassette (warm analog amber/magenta glows + subtle CRT scanlines) */
            html.sc-theme-retro body,
            html.sc-theme-retro #app {
                background-image: radial-gradient(circle at 18% 14%, rgba(255, 122, 47, 0.16), transparent 45%), radial-gradient(circle at 82% 82%, rgba(236, 72, 153, 0.15), transparent 48%) !important;
                background-attachment: fixed !important;
            }
            html.sc-theme-retro body::after {
                content: '';
                position: fixed;
                inset: 0;
                pointer-events: none;
                z-index: 2147482000;
                background: repeating-linear-gradient(0deg, rgba(255, 241, 223, 0.025) 0px, rgba(255, 241, 223, 0.025) 1px, transparent 1px, transparent 3px);
                opacity: 0.65;
            }
            html.sc-theme-retro .playableTile:hover,
            html.sc-theme-retro .audibleTile:hover,
            html.sc-theme-retro .playControl {
                box-shadow: 0 0 18px rgba(255, 122, 47, 0.36), 0 0 32px rgba(236, 72, 153, 0.22) !important;
            }

            /* Signature Style 3: Snoop Dogg / West Coast Gold (24K gold borders + emerald velvet ambient glow) */
            html.sc-theme-snoop body,
            html.sc-theme-snoop #app {
                background-image: radial-gradient(circle at 20% 12%, rgba(245, 197, 66, 0.13), transparent 42%), radial-gradient(circle at 82% 84%, rgba(16, 185, 129, 0.14), transparent 48%) !important;
                background-attachment: fixed !important;
            }
            html.sc-theme-snoop .playableTile,
            html.sc-theme-snoop .audibleTile,
            html.sc-theme-snoop .sound__body,
            html.sc-theme-snoop .playControls,
            html.sc-theme-snoop .playControls::before,
            html.sc-theme-snoop .header {
                border-color: rgba(245, 197, 66, 0.34) !important;
            }
            html.sc-theme-snoop .playControl,
            html.sc-theme-snoop .sc-button-cta {
                background-image: linear-gradient(135deg, #f5c542, #d99b1e) !important;
                box-shadow: 0 0 18px rgba(245, 197, 66, 0.42) !important;
            }

            /* Signature Style 4: Yandex Wave (red-gold pulse accents & crisp obsidian cards) */
            html.sc-theme-yandex body,
            html.sc-theme-yandex #app {
                background-image: radial-gradient(circle at 18% 16%, rgba(255, 51, 51, 0.11), transparent 44%), radial-gradient(circle at 82% 80%, rgba(255, 204, 0, 0.10), transparent 48%) !important;
                background-attachment: fixed !important;
            }
            html.sc-theme-yandex .playControl,
            html.sc-theme-yandex .sc-button-cta {
                background-image: linear-gradient(135deg, #ff3333, #ffcc00) !important;
                box-shadow: 0 0 18px rgba(255, 204, 0, 0.36) !important;
            }

            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .g-tabs {
                background-color: transparent !important;
                border-color: var(--sc-border) !important;
                color: var(--sc-text) !important;
            }

            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) input,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) textarea,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .headerSearch__input {
                background-color: var(--sc-surface-2) !important;
                color: var(--sc-text) !important;
                border-color: var(--sc-border) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) input::placeholder,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) textarea::placeholder {
                color: var(--sc-muted) !important;
            }

            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .trackList__item {
                width: 100% !important;
                box-sizing: border-box !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .trackItem {
                width: 100% !important;
                box-sizing: border-box !important;
                margin: 0 0 4px 0 !important;
                padding-right: 16px !important;
                border: 1px solid var(--sc-border) !important;
                border-radius: 10px !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .trackItem:hover {
                margin: 0 0 4px 0 !important;
                padding-right: 16px !important;
                background-color: var(--sc-surface-2) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .trackItem__additional,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .trackItem__actions {
                right: 12px !important;
                padding-right: 4px !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .trackItem__actions {
                background: transparent !important;
                background-color: transparent !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .compactTrackListItem:hover,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .dropdownContent a:hover,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .dropdownContent button:hover {
                background-color: var(--sc-surface-2) !important;
            }

            /* Borders */
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-border-light,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-border-light-top,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-border-light-bottom,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-border-light-left,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-border-light-right {
                border-color: var(--sc-border) !important;
            }

            /* Primary and muted text + links */
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) h1,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) h2,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) h3,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) h4,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-text,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-link-primary,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-link-dark,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .soundTitle__title,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .trackItem__trackTitle,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .compactTrackListItem__trackTitle,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackSoundBadge__titleLink {
                color: var(--sc-text) !important;
            }

            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-text-light,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-text-secondary,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-link-light,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-link-secondary,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .soundTitle__username,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .soundTitle__uploadTime,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .trackItem__username,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .compactTrackListItem__userName,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackSoundBadge__lightLink,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackTimeline__duration,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-ministats {
                color: var(--sc-muted) !important;
            }

            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) a {
                color: var(--sc-text);
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) a:hover,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-link-primary:hover,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-link-dark:hover,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .soundTitle__title:hover,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackSoundBadge__titleLink:hover {
                color: var(--sc-accent) !important;
            }

            /* Layout fix for bottom player bar & rounded buttons across all themes */
            .playControls,
            .playControls__inner,
            .playControls__wrapper {
                width: 100% !important;
                max-width: 100% !important;
                min-width: 0 !important;
                box-sizing: border-box !important;
                overflow: visible !important;
            }
            .playControls__inner {
                padding-left: 12px !important;
                padding-right: 12px !important;
            }
            .playControls__elements {
                width: 100% !important;
                min-width: 0 !important;
                display: flex !important;
                align-items: center !important;
                gap: 4px !important;
                overflow: visible !important;
                box-sizing: border-box !important;
            }
            .playControls__control,
            .playControls__volume,
            .volume,
            .skipControl,
            .playControl,
            .shuffleControl,
            .repeatControl,
            .volume__button {
                flex-shrink: 0 !important;
                overflow: visible !important;
                box-sizing: border-box !important;
            }
            .playControls__volume,
            .volume {
                position: relative !important;
                z-index: 80 !important;
            }
            .volume__sliderWrapper {
                z-index: 260 !important;
                pointer-events: auto !important;
                background-color: var(--sc-surface-2, #1c1c24) !important;
                border: 1px solid var(--sc-border, rgba(255,255,255,.18)) !important;
                border-radius: 10px !important;
                box-shadow: 0 12px 30px rgba(0,0,0,.62) !important;
            }
            .volume.expanded .volume__sliderWrapper,
            .playControls__volume:hover .volume__sliderWrapper,
            .volume:hover .volume__sliderWrapper {
                pointer-events: auto !important;
            }
            .playControls__timeline {
                flex: 1 1 220px !important;
                min-width: 120px !important;
            }
            .playControls__soundBadge {
                width: auto !important;
                flex: 0 1 360px !important;
                min-width: 180px !important;
                max-width: 38vw !important;
                overflow: visible !important;
                box-sizing: border-box !important;
            }
            .playbackSoundBadge {
                width: 100% !important;
                min-width: 0 !important;
                display: flex !important;
                align-items: center !important;
                overflow: visible !important;
                box-sizing: border-box !important;
            }
            .playbackSoundBadge__titleContextContainer {
                flex: 1 1 80px !important;
                min-width: 60px !important;
                overflow: hidden !important;
            }
            .playbackSoundBadge__actions {
                display: inline-flex !important;
                align-items: center !important;
                flex-shrink: 0 !important;
                gap: 4px !important;
                margin-left: 8px !important;
                margin-right: 2px !important;
                overflow: visible !important;
            }
            .playbackSoundBadge__actions .sc-button,
            .playbackSoundBadge__actions button {
                width: 26px !important;
                min-width: 26px !important;
                max-width: 26px !important;
                height: 26px !important;
                min-height: 26px !important;
                max-height: 26px !important;
                box-sizing: border-box !important;
                padding: 0 !important;
                border-radius: 4px !important;
            }
            .playbackSoundBadge__showQueue {
                width: 26px !important;
                min-width: 26px !important;
                max-width: 26px !important;
                height: 26px !important;
                min-height: 26px !important;
                max-height: 26px !important;
                padding: 0 !important;
                margin: 0 !important;
                border-radius: 4px !important;
                display: inline-flex !important;
                align-items: center !important;
                justify-content: center !important;
                overflow: visible !important;
                box-sizing: border-box !important;
                flex-shrink: 0 !important;
                position: relative !important;
            }
            .playbackSoundBadge__showQueue svg,
            .playbackSoundBadge__queueIcon {
                width: 16px !important;
                height: 16px !important;
                min-width: 16px !important;
                min-height: 16px !important;
                max-width: 16px !important;
                max-height: 16px !important;
                padding: 0 !important;
                margin: 0 !important;
                display: block !important;
                position: static !important;
                transform: none !important;
                overflow: visible !important;
                flex-shrink: 0 !important;
            }
            .sc-button-play {
                box-sizing: border-box !important;
            }

            /* Buttons, playback controls, progress bars, and active navigation tabs */
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .skipControl,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .shuffleControl,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .repeatControl,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .volume__button,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackSoundBadge__showQueue {
                background-color: var(--sc-surface-2) !important;
                color: var(--sc-text) !important;
                border-color: var(--sc-border) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .skipControl svg,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .shuffleControl svg,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .repeatControl svg,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .volume__button svg,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackSoundBadge__showQueue svg {
                color: var(--sc-text) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button:hover,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .skipControl:hover,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .shuffleControl:hover,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .repeatControl:hover,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .volume__button:hover,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackSoundBadge__showQueue:hover {
                border-color: var(--sc-accent) !important;
                color: var(--sc-accent) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .shuffleControl.m-shuffling,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .repeatControl.m-one,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .repeatControl.m-all,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-like.sc-button-selected,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-repost.sc-button-selected,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-follow.sc-button-selected,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-active,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackSoundBadge__showQueue.m-active,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackSoundBadge__showQueue[aria-expanded='true'] {
                background-color: var(--sc-surface-2) !important;
                border-color: var(--sc-accent) !important;
                color: var(--sc-accent) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .repeatControl.m-one .playControls__repeatIcon,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .repeatControl.m-all .playControls__repeatIcon,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .repeatControl.m-one svg,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .repeatControl.m-all svg,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .shuffleControl.m-shuffling svg,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-like.sc-button-selected svg,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-repost.sc-button-selected svg,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackSoundBadge__showQueue.m-active svg,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackSoundBadge__showQueue[aria-expanded='true'] svg,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .repeatControl.m-one svg *,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .repeatControl.m-all svg *,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .shuffleControl.m-shuffling svg * {
                color: var(--sc-accent) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .repeatControl.m-one svg [fill]:not([fill='none']),
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .repeatControl.m-all svg [fill]:not([fill='none']),
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .shuffleControl.m-shuffling svg [fill]:not([fill='none']),
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-like.sc-button-selected svg [fill]:not([fill='none']),
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-repost.sc-button-selected svg [fill]:not([fill='none']),
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackSoundBadge__showQueue.m-active svg [fill]:not([fill='none']),
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackSoundBadge__showQueue[aria-expanded='true'] svg [fill]:not([fill='none']) {
                fill: var(--sc-accent) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .repeatControl.m-one svg [stroke]:not([stroke='none']),
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .repeatControl.m-all svg [stroke]:not([stroke='none']),
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .shuffleControl.m-shuffling svg [stroke]:not([stroke='none']) {
                stroke: var(--sc-accent) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-selected:not(.sc-button-like):not(.sc-button-repost):not(.sc-button-follow),
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-cta,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-primary,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-orange,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-play,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playControl,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playControl.playing {
                background-color: var(--sc-accent) !important;
                border-color: var(--sc-accent) !important;
                color: var(--sc-accent-text) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-selected:not(.sc-button-like):not(.sc-button-repost):not(.sc-button-follow) svg,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-cta svg,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-primary svg,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-play svg,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playControl svg {
                color: var(--sc-accent-text) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playControl svg [fill]:not([fill='none']),
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-play svg [fill]:not([fill='none']),
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-cta svg [fill]:not([fill='none']),
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-selected:not(.sc-button-like):not(.sc-button-repost):not(.sc-button-follow) svg [fill]:not([fill='none']) {
                fill: var(--sc-accent-text) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playControl:hover,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-play:hover,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .sc-button-cta:hover {
                filter: brightness(1.1) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) svg [fill='#ff5500' i],
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) svg [fill='#f50' i] {
                fill: var(--sc-accent) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) svg [stroke='#ff5500' i],
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) svg [stroke='#f50' i] {
                stroke: var(--sc-accent) !important;
            }

            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackTimeline__progressBar,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .volume__sliderProgress,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackTimeline__progressHandle,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .volume__sliderHandle {
                background-color: var(--sc-accent) !important;
                border-color: var(--sc-accent) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackTimeline__progressBackground,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .volume__sliderBackground {
                background-color: var(--sc-border) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .playbackTimeline__timePassed {
                color: var(--sc-accent) !important;
            }

            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .g-tabs-link {
                color: var(--sc-muted) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .g-tabs-link:hover {
                color: var(--sc-text) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .g-tabs-link.active,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .g-tabs-link[aria-selected='true'],
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .header__navMenu > li > a.selected,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .header__navMenu > li > a[aria-current='page'],
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .header__navMenu > li > a.active,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .g-nav-item.active > .g-nav-link,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .g-nav-link.active,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .g-nav-item.active > a {
                color: var(--sc-accent) !important;
                border-color: var(--sc-accent) !important;
            }
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .g-nav-item.active > .g-nav-link,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .g-nav-link.active,
            html:is(.sc-theme-aurawave, .sc-theme-retro, .sc-theme-snoop, .sc-theme-yandex, .sc-theme-dark, .sc-theme-amoled, .sc-theme-light, .sc-theme-cyber, .sc-theme-ocean, .sc-theme-graphite, .sc-theme-nord, .sc-theme-dracula, .sc-theme-gruvbox, .sc-theme-forest, .sc-theme-sakura, .sc-theme-paper, .sc-theme-custom) .g-nav-item.active > a {
                background-color: rgba(var(--sc-accent-rgb, 168, 85, 247), 0.16) !important;
                font-weight: 700 !important;
            }

            /* Geo-Unblock button & Smart Shuffle / My Wave UI */
            .aw-unlock-wrap,
            .aw-unlock-wrap *,
            .sound__unavailable,
            .blockedTrackMessage,
            .trackItem__unavailable {
                pointer-events: auto !important;
            }
            .aw-unblock-btn {
                display: inline-flex;
                align-items: center;
                gap: 6px;
                padding: 6px 12px;
                margin: 6px 0;
                border-radius: 5px;
                border: 1px solid transparent;
                background: var(--sc-accent, #a855f7);
                color: #ffffff !important;
                font: 600 12px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                cursor: pointer;
                transition: filter .12s ease;
                z-index: 99 !important;
                position: relative;
                pointer-events: auto !important;
            }
            .aw-unblock-btn * {
                pointer-events: none;
            }
            .aw-unblock-btn:hover {
                filter: brightness(1.06);
            }
            .aw-unblock-btn.busy {
                opacity: 0.75;
                cursor: wait;
            }
            #aw-page-unlock-fab {
                position: fixed;
                right: 20px;
                bottom: 66px;
                z-index: 2147483640;
                display: none;
                align-items: center;
                gap: 8px;
                padding: 8px 14px;
                border-radius: 6px;
                border: 1px solid rgba(255, 255, 255, 0.08);
                background: var(--sc-accent, #a855f7);
                color: #ffffff !important;
                font: 600 12.5px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                cursor: pointer;
                pointer-events: auto !important;
                box-shadow: 0 8px 32px rgba(0, 0, 0, 0.45);
                transition: filter .12s ease;
            }
            #aw-page-unlock-fab.on {
                display: inline-flex;
            }
            #aw-page-unlock-fab:hover {
                filter: brightness(1.06);
            }
            .aw-shuffle-pill {
                display: inline-flex;
                align-items: center;
                gap: 5px;
                height: 26px;
                padding: 0 10px;
                border-radius: 5px;
                border: 1px solid rgba(255, 255, 255, 0.08);
                background: rgba(255, 255, 255, 0.05);
                color: var(--sc-muted, #b4b4bc);
                font: 500 11.5px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                cursor: pointer;
                flex-shrink: 0;
                white-space: nowrap;
                position: relative;
                z-index: 25;
                transition: background .12s ease, border-color .12s ease;
            }
            .aw-shuffle-pill:hover {
                background: rgba(255, 255, 255, 0.08);
            }
            .aw-shuffle-pill.on {
                border-color: transparent;
                background: var(--sc-accent, #a855f7);
                color: #fff;
            }
            #aw-wave-modal {
                position: fixed;
                inset: 0;
                z-index: 2147483640;
                display: none;
                align-items: center;
                justify-content: center;
                background: rgba(0, 0, 0, 0.56);
                font-family: 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                color: var(--sc-text, #f3f3f3);
            }
            #aw-wave-modal.on { display: flex; }
            .aw-wave-box {
                width: min(860px, 94vw);
                max-height: 90vh;
                overflow-y: auto;
                background: #2c2c2c;
                border: 1px solid rgba(255, 255, 255, 0.08);
                border-radius: 8px;
                padding: 20px 24px;
                box-shadow: 0 8px 32px rgba(0, 0, 0, 0.45);
                display: flex;
                flex-direction: column;
                gap: 16px;
            }
            .aw-wave-head {
                display: flex;
                align-items: center;
                justify-content: space-between;
                gap: 12px;
            }
            .aw-wave-title {
                font-size: 18px;
                font-weight: 600;
                letter-spacing: 0;
                display: flex;
                align-items: center;
                gap: 10px;
            }
            .aw-wave-badge {
                font-size: 10px;
                font-weight: 600;
                text-transform: uppercase;
                padding: 3px 8px;
                border-radius: 5px;
                background: rgba(255, 255, 255, 0.06);
                color: var(--sc-text, #f3f3f3);
                border: 1px solid rgba(255, 255, 255, 0.08);
            }
            .aw-wave-hero {
                display: grid;
                grid-template-columns: 200px 1fr;
                gap: 22px;
                align-items: center;
                background: rgba(255, 255, 255, 0.04);
                border: 1px solid rgba(255, 255, 255, 0.06);
                border-radius: 6px;
                padding: 16px;
            }
            .aw-wave-orb-wrap {
                position: relative;
                width: 190px;
                height: 190px;
                margin: 0 auto;
                display: flex;
                align-items: center;
                justify-content: center;
            }
            #aw-wave-orb {
                width: 190px;
                height: 190px;
                display: block;
            }
            .aw-wave-orb-btn {
                position: absolute;
                width: 56px;
                height: 56px;
                border-radius: 50%;
                border: 1px solid rgba(255, 255, 255, 0.14);
                background: rgba(32, 32, 32, 0.86);
                color: #fff;
                font-size: 20px;
                cursor: pointer;
                transition: background .12s ease;
            }
            .aw-wave-orb-btn:hover { background: rgba(44, 44, 44, 0.94); }
            .aw-wave-now {
                display: flex;
                flex-direction: column;
                gap: 10px;
                min-width: 0;
            }
            .aw-wave-track-row {
                display: flex;
                align-items: center;
                gap: 12px;
            }
            .aw-wave-art {
                width: 58px;
                height: 58px;
                border-radius: 6px;
                background: #202020 center/cover no-repeat;
                border: 1px solid rgba(255, 255, 255, 0.08);
                flex-shrink: 0;
            }
            .aw-wave-meta { min-width: 0; flex: 1; }
            .aw-wave-tt {
                font-size: 16px;
                font-weight: 600;
                white-space: nowrap;
                overflow: hidden;
                text-overflow: ellipsis;
            }
            .aw-wave-ar {
                font-size: 13px;
                color: var(--sc-muted, #a0a0a8);
                margin-top: 2px;
                white-space: nowrap;
                overflow: hidden;
                text-overflow: ellipsis;
            }
            .aw-wave-actions {
                display: flex;
                flex-wrap: wrap;
                gap: 8px;
            }
            .aw-wave-btn {
                padding: 7px 14px;
                border-radius: 5px;
                border: 1px solid rgba(255, 255, 255, 0.08);
                background: rgba(255, 255, 255, 0.05);
                color: var(--sc-text, #f3f3f3);
                font: 500 12px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                cursor: pointer;
                transition: background .12s ease, border-color .12s ease;
            }
            .aw-wave-btn:hover {
                background: rgba(255, 255, 255, 0.08);
            }
            .aw-wave-btn:active {
                background: rgba(255, 255, 255, 0.03);
            }
            .aw-wave-btn.pri {
                background: var(--sc-accent, #a855f7);
                color: var(--sc-accent-text, #fff);
                border-color: transparent;
                font-weight: 600;
            }
            .aw-wave-btn.liked {
                border-color: rgba(236, 72, 153, 0.45);
                color: #f472b6;
                background: rgba(236, 72, 153, 0.12);
            }
            .aw-wave-filters {
                display: flex;
                flex-direction: column;
                gap: 10px;
            }
            .aw-wave-frow {
                display: flex;
                align-items: center;
                flex-wrap: wrap;
                gap: 7px;
            }
            .aw-wave-flbl {
                width: 96px;
                font-size: 11px;
                font-weight: 600;
                text-transform: uppercase;
                letter-spacing: 0.04em;
                color: var(--sc-muted, #a0a0a8);
                flex-shrink: 0;
            }
            .aw-wave-chip {
                padding: 5px 12px;
                border-radius: 5px;
                border: 1px solid rgba(255, 255, 255, 0.08);
                background: rgba(255, 255, 255, 0.05);
                color: var(--sc-text, #f3f3f3);
                font: 500 12px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                cursor: pointer;
                transition: background .12s ease, border-color .12s ease;
            }
            .aw-wave-chip:hover {
                background: rgba(255, 255, 255, 0.08);
            }
            .aw-wave-chip.on {
                background: var(--sc-accent, #a855f7);
                color: var(--sc-accent-text, #fff);
                border-color: transparent;
                font-weight: 600;
            }
            .aw-wave-stat {
                font-size: 11.5px;
                color: var(--sc-muted, #9898b0);
            }
            @media (max-width: 680px) {
                .aw-wave-hero { grid-template-columns: 1fr; }
            }

            /* Optional clean mode & ad-blocker: hide ads, promoted posts, and promo/upsell banners */
            html.sc-desktop-clean .header__goUpsell,
            html.sc-desktop-clean .header__goUpsell_link,
            html.sc-desktop-clean .header__upsell,
            html.sc-desktop-clean .sidebarModule__upsell,
            html.sc-desktop-clean .l-product-banners,
            html.sc-desktop-clean .announcements,
            html.sc-desktop-clean .mobileAppUpsell,
            html.sc-desktop-clean [class*='UpsellBanner'],
            html.sc-desktop-clean [class*='upsellBanner'],
            html.sc-desktop-clean [class*='upsell' i],
            html.sc-desktop-clean [class*='GoBanner'],
            html.sc-desktop-clean [data-testid*='upsell' i],
            html.sc-desktop-clean [data-testid*='ad-' i],
            html.sc-desktop-clean [data-testid*='promoted' i],
            html.sc-desktop-clean .adBanner,
            html.sc-desktop-clean .visualSound__ad,
            html.sc-desktop-clean .audioAd,
            html.sc-desktop-clean .displayAd,
            html.sc-desktop-clean .promotedTrack,
            html.sc-desktop-clean .promotedSound,
            html.sc-desktop-clean .spotlight__promoted,
            html.sc-desktop-clean [class*='AdSlot'],
            html.sc-desktop-clean [class*='adSlot'],
            html.sc-desktop-clean [class*='Promoted'],
            html.sc-desktop-clean [id*='google_ads'],
            html.sc-desktop-clean iframe[src*='doubleclick'],
            html.sc-desktop-clean iframe[src*='googlesyndication'],
            html.sc-desktop-clean iframe[src*='adswizz'],
            html.sc-desktop-clean .sc-desktop-ad-hidden {
                display: none !important;
            }

            /* Hide SoundCloud sidebar GO MOBILE card and Legal/Language footer */
            .mobileApps,
            .mobileAppsButtons,
            .sidebarModule:has(.mobileAppsButtons),
            .sidebarModule:has(.mobileApps),
            .l-footer,
            footer.l-footer,
            .localeSelector,
            .sidebarModule:has(.l-footer),
            .l-sidebar-right .l-footer,
            .l-sidebar-right .localeSelector {
                display: none !important;
            }

            /* Mini-Player mode */
            html.sc-desktop-mini body {
                overflow: hidden !important;
                background: var(--sc-bg, #141414) !important;
            }
            html.sc-desktop-mini .header,
            html.sc-desktop-mini #content,
            html.sc-desktop-mini .announcements {
                visibility: hidden !important;
                pointer-events: none !important;
            }
            html.sc-desktop-mini .playControls {
                position: fixed !important;
                top: 0 !important;
                left: 0 !important;
                right: 0 !important;
                bottom: 0 !important;
                height: 100vh !important;
                width: 100vw !important;
                z-index: 999999 !important;
                background: var(--sc-surface, #181818) !important;
                border-top: none !important;
                display: flex !important;
                align-items: center !important;
                justify-content: center !important;
                padding: 0 12px !important;
                box-sizing: border-box !important;
            }
            html.sc-desktop-mini .playControls::before {
                display: none !important;
            }
            html.sc-desktop-mini .playControls__inner {
                width: 100% !important;
                max-width: 100% !important;
                height: auto !important;
            }
            html.sc-desktop-mini .playControls__wrapper {
                width: 100% !important;
                min-width: 0 !important;
                padding: 0 !important;
                display: flex !important;
                flex-wrap: wrap !important;
                align-items: center !important;
                justify-content: space-between !important;
                gap: 6px !important;
            }
            html.sc-desktop-mini .playControls__soundBadge {
                width: 100% !important;
                min-width: 0 !important;
                order: -1 !important;
                margin-bottom: 4px !important;
            }
            html.sc-desktop-mini .playControls__timeline {
                flex: 1 1 200px !important;
                min-width: 120px !important;
                margin: 0 8px !important;
            }
            /* SDUI embedded iframes (home-sdui, credit-tracker, ...) use MUI dark palette: scDeskEmbedRemap() marks dark surfaces/light text */
            html[data-sc-embed]:not([data-sc-embed=original]) .sdui-carousel-nav-overlay--left { background-image: linear-gradient(to right, rgba(var(--sc-bg-rgb), 0.9), rgba(var(--sc-bg-rgb), 0)) !important; }
            html[data-sc-embed]:not([data-sc-embed=original]) .sdui-carousel-nav-overlay--right { background-image: linear-gradient(to left, rgba(var(--sc-bg-rgb), 0.9), rgba(var(--sc-bg-rgb), 0)) !important; }
            /* Clean edge-to-edge SDUI embeds (home-sdui seamless, credit-tracker matching sidebar cards) */
            html[class*=""sc-theme-""] .homeSduiEmbed,
            html[class*=""sc-theme-""] .homeSduiEmbed .webiEmbeddedModule,
            html[class*=""sc-theme-""] .l-main .webiEmbeddedModule:has(iframe[src*=""home-sdui""]) {
                background: transparent !important;
                background-color: transparent !important;
                border: 0 !important;
                box-shadow: none !important;
            }
            .l-sidebar-right .homeCreditTracker,
            .l-sidebar-right .sidebarModule:has(iframe[src*=""credit-tracker""]),
            .l-sidebar-right .sidebarModule:has(iframe.webiEmbeddedModuleIframe),
            .l-sidebar-right .webiEmbeddedModule:not(.sidebarModule .webiEmbeddedModule):not(.homeCreditTracker .webiEmbeddedModule) {
                padding: 0 !important;
                overflow: hidden !important;
                background: var(--sc-surface) !important;
                background-color: var(--sc-surface) !important;
                border: 1px solid var(--sc-border) !important;
                border-radius: 10px !important;
                box-sizing: border-box !important;
            }
            .l-sidebar-right .sidebarModule .webiEmbeddedModule,
            .l-sidebar-right .homeCreditTracker .webiEmbeddedModule {
                padding: 0 !important;
                overflow: hidden !important;
                background: transparent !important;
                background-color: transparent !important;
                border: 0 !important;
                box-sizing: border-box !important;
            }
            .l-sidebar-right .homeCreditTracker > *,
            .l-sidebar-right .sidebarModule:has(iframe[src*=""credit-tracker""]) > *,
            .l-sidebar-right .sidebarModule:has(iframe.webiEmbeddedModuleIframe) > *,
            .l-sidebar-right .webiEmbeddedModule > * {
                margin: 0 !important;
            }
            .l-sidebar-right iframe.webiEmbeddedModuleIframe,
            iframe.webiEmbeddedModuleIframe,
            iframe[src*=""home-sdui""] {
                width: 100% !important;
                display: block !important;
                margin: 0 !important;
                border: 0 !important;
                background: transparent !important;
                background-color: transparent !important;
            }
            html[data-sc-embed-kind=""home-sdui""]:not([data-sc-embed=""original""]),
            html[data-sc-embed-kind=""home-sdui""]:not([data-sc-embed=""original""]) body,
            html[data-sc-embed-kind=""home-sdui""]:not([data-sc-embed=""original""]) #root,
            html[data-sc-embed-kind=""home-sdui""]:not([data-sc-embed=""original""]) #__next,
            html[data-sc-embed-kind=""home-sdui""]:not([data-sc-embed=""original""]) #app,
            html[data-sc-embed-kind=""home-sdui""]:not([data-sc-embed=""original""]) #content,
            html[data-sc-embed-kind=""home-sdui""]:not([data-sc-embed=""original""]) main,
            html[data-sc-embed-kind=""home-sdui""]:not([data-sc-embed=""original""]) body > div:first-of-type,
            html[data-sc-embed-kind=""home-sdui""]:not([data-sc-embed=""original""]) body > *:first-child:not(.MuiCard-root):not(.MuiPaper-root),
            html[data-sc-embed-kind=""home-sdui""]:not([data-sc-embed=""original""]) #root > *:first-child:not(.MuiCard-root):not(.MuiPaper-root) {
                background: transparent !important;
                background-color: transparent !important;
            }
            html[data-sc-embed-kind=""credit-tracker""]:not([data-sc-embed=""original""]),
            html[data-sc-embed-kind=""credit-tracker""]:not([data-sc-embed=""original""]) body {
                margin: 0 !important;
                padding: 0 !important;
                width: 100% !important;
                overflow: hidden !important;
                background: transparent !important;
                background-color: transparent !important;
                box-sizing: border-box !important;
            }
            html[data-sc-embed-kind=""credit-tracker""]:not([data-sc-embed=""original""]) #root,
            html[data-sc-embed-kind=""credit-tracker""]:not([data-sc-embed=""original""]) #__next,
            html[data-sc-embed-kind=""credit-tracker""]:not([data-sc-embed=""original""]) #app,
            html[data-sc-embed-kind=""credit-tracker""]:not([data-sc-embed=""original""]) main {
                background: transparent !important;
                background-color: transparent !important;
            }
            html[data-sc-embed-kind=""credit-tracker""]:not([data-sc-embed=""original""]) body > *:first-child {
                width: 100% !important;
                margin: 0 !important;
                padding: 12px !important;
                box-sizing: border-box !important;
                background: transparent !important;
                background-color: transparent !important;
                border: 0 !important;
                box-shadow: none !important;
            }
            html[data-sc-embed-kind=""credit-tracker""]:not([data-sc-embed=""original""]) .MuiCard-root:not(.MuiCard-root .MuiCard-root):not(.MuiPaper-root .MuiCard-root),
            html[data-sc-embed-kind=""credit-tracker""]:not([data-sc-embed=""original""]) .MuiPaper-root:not(.MuiPaper-root .MuiPaper-root):not(.MuiCard-root .MuiPaper-root) {
                width: 100% !important;
                margin: 0 !important;
                box-sizing: border-box !important;
                background: transparent !important;
                background-color: transparent !important;
                box-shadow: none !important;
                border: 0 !important;
            }
            html[data-sc-embed-kind=""credit-tracker""]:not([data-sc-embed=""original""]) .MuiCardContent-root {
                padding: 0 !important;
                box-sizing: border-box !important;
            }
            html[data-sc-embed-kind=""credit-tracker""]:not([data-sc-embed=""original""]) [data-sc-light-btn=""1""],
            html[data-sc-embed-kind=""credit-tracker""]:not([data-sc-embed=""original""]) [data-sc-light-btn=""1""] *,
            html[data-sc-embed]:not([data-sc-embed=""original""]) [data-sc-light-btn=""1""],
            html[data-sc-embed]:not([data-sc-embed=""original""]) [data-sc-light-btn=""1""] * {
                color: #18181b !important;
                fill: currentColor !important;
            }
        `;
        (document.head || document.documentElement).appendChild(style);
    }

    function sendMsg(payload) {
        try {
            if (window.chrome && window.chrome.webview) {
                window.chrome.webview.postMessage(JSON.stringify(payload));
            }
        } catch (_) {}
    }

    function parseClockSec(txt) {
        if (!txt) return 0;
        const clean = String(txt).replace(/[^0-9:]/g, '');
        if (!clean) return 0;
        const parts = clean.split(':');
        let sec = 0;
        for (let i = 0; i < parts.length; i++) {
            const n = parseInt(parts[i], 10);
            if (!isFinite(n)) return 0;
            sec = sec * 60 + n;
        }
        return sec >= 0 ? sec : 0;
    }

    function getTrackState() {
        const eng = window.__scEngineState;
        if (eng && eng.active && eng.title) {
            const ea = document.getElementById('aw-engine-audio');
            let pos = (ea && isFinite(ea.currentTime) && ea.currentTime >= 0) ? ea.currentTime : (Number(eng.currentTime) || 0);
            let dur = (ea && isFinite(ea.duration) && ea.duration > 0) ? ea.duration : (Number(eng.duration) || 0);
            if (!isFinite(pos) || pos < 0) pos = 0;
            if (!isFinite(dur) || dur < 0) dur = 0;
            return {
                type: 'playerState',
                playing: !!eng.playing,
                title: eng.title || '',
                artist: eng.artist || '',
                trackUrl: eng.permalink || location.href,
                artworkUrl: upscaleArtUrl(eng.artwork || ''),
                positionSec: pos,
                durationSec: dur,
                pageUrl: location.href,
                canGoBack: history.length > 1
            };
        }
        const playBtn = document.querySelector('.playControl');
        const isPlaying = !!(playBtn && playBtn.classList.contains('playing'));
        const titleEl = document.querySelector('.playbackSoundBadge__titleLink');
        const artistEl = document.querySelector('.playbackSoundBadge__lightLink');

        let title = '';
        let artist = '';
        let trackUrl = '';
        let artworkUrl = '';

        if (navigator.mediaSession && navigator.mediaSession.metadata) {
            title = navigator.mediaSession.metadata.title || '';
            artist = navigator.mediaSession.metadata.artist || '';
            const arts = navigator.mediaSession.metadata.artwork;
            if (arts && arts.length) {
                artworkUrl = upscaleArtUrl(arts[arts.length - 1].src || '');
            }
        }

        if (!title && titleEl) {
            title = (titleEl.getAttribute('title') || titleEl.textContent || '').trim();
        }
        if (!artist && artistEl) {
            artist = (artistEl.getAttribute('title') || artistEl.textContent || '').trim();
        }
        if (titleEl && titleEl.href) {
            trackUrl = titleEl.href;
        }
        if (!artworkUrl) {
            const artEl = document.querySelector('.playbackSoundBadge__avatar .sc-artwork, .playbackSoundBadge__avatar span[style*=background-image]');
            if (artEl) {
                const bg = artEl.style.backgroundImage || getComputedStyle(artEl).backgroundImage || '';
                const m = /url\([""']?([^""')]+)[""']?\)/i.exec(bg);
                if (m && m[1]) artworkUrl = upscaleArtUrl(m[1]);
            }
        }

        let positionSec = 0;
        let durationSec = 0;
        const wrapEl = document.querySelector('.playbackTimeline__progressWrapper[aria-valuenow]');
        if (wrapEl) {
            const vNow = parseFloat(wrapEl.getAttribute('aria-valuenow'));
            const vMax = parseFloat(wrapEl.getAttribute('aria-valuemax'));
            if (isFinite(vNow) && vNow >= 0) positionSec = vNow;
            if (isFinite(vMax) && vMax > 1) durationSec = vMax;
        }
        if (positionSec <= 0) {
            const passedEl = document.querySelector('.playbackTimeline__timePassed span[aria-hidden]') ||
                document.querySelector('.playbackTimeline__timePassed span:not(.sc-visuallyhidden)');
            if (passedEl) positionSec = parseClockSec(passedEl.textContent);
        }
        if (durationSec <= 1) {
            const durEl = document.querySelector('.playbackTimeline__duration span[aria-hidden]') ||
                document.querySelector('.playbackTimeline__duration span:not(.sc-visuallyhidden)');
            if (durEl) {
                const rawDurTxt = (durEl.textContent || '').trim();
                const parsedDur = parseClockSec(rawDurTxt);
                if (parsedDur > 0) {
                    durationSec = (rawDurTxt.indexOf('-') === 0 || rawDurTxt.indexOf('\u2212') === 0)
                        ? (positionSec + parsedDur)
                        : parsedDur;
                }
            }
        }
        if (positionSec <= 0 || durationSec <= 0) {
            const medias = document.querySelectorAll('audio');
            for (let i = 0; i < medias.length; i++) {
                const m = medias[i];
                if (!m) continue;
                if (!m.paused || (durationSec <= 0 && isFinite(m.duration) && m.duration > 0)) {
                    if (positionSec <= 0 && isFinite(m.currentTime) && m.currentTime >= 0) positionSec = m.currentTime;
                    if (durationSec <= 0 && isFinite(m.duration) && m.duration > 0) durationSec = m.duration;
                    if (!m.paused) break;
                }
            }
        }

        return {
            type: 'playerState',
            playing: isPlaying,
            title: title,
            artist: artist,
            trackUrl: trackUrl,
            artworkUrl: upscaleArtUrl(artworkUrl),
            positionSec: positionSec,
            durationSec: durationSec,
            pageUrl: location.href,
            canGoBack: history.length > 1
        };
    }

    // Smart Engine state shared with Lyrics.cs
    const engineState = window.__scEngineState = {
        active: false,
        mode: 'sc',
        playing: false,
        title: '',
        artist: '',
        artwork: '',
        permalink: '',
        duration: 0,
        currentTime: 0,
        rate: 1.0,
        liked: false,
        codec: 'OPUS',
        regionNode: '',
        regionOk: false,
        shuffleOn: false,
        queueCount: 0,
        queue: [],
        waveMood: 'Любое',
        waveChar: 'Любимое',
        waveLang: 'Любой',
        waveAct: 'Любое'
    };

    const sniffStore = {
        clientId: '',
        oauthToken: '',
        tracks: [],
        trackMap: Object.create(null),
        blockedMap: Object.create(null),
        lastPlaylistUrl: ''
    };
    try {
        sniffStore.clientId = localStorage.getItem('aw_client_id') || '';
        sniffStore.oauthToken = localStorage.getItem('aw_oauth_token') || '';
    } catch (_) {}

    function upscaleArtUrl(u) {
        if (!u) return '';
        if (!/sndcdn\.com/i.test(u)) return u;
        return u.replace(/-(?:large|t\d+x\d+|badge|small|tiny|crop|mini)(\.[a-z0-9]+(?:\?.*)?)$/i, '-t500x500$1');
    }

    function normalizeTrackObj(t) {
        if (!t || typeof t !== 'object') return null;
        if (t.track && typeof t.track === 'object') t = t.track;
        if (t.origin && typeof t.origin === 'object') t = t.origin;
        if (!t.title || (t.kind && t.kind !== 'track')) return null;
        const id = String(t.id || t.urn || t.permalink_url || t.title);
        const artist = (t.user && t.user.username) ? t.user.username : (t.publisher_metadata && t.publisher_metadata.artist ? t.publisher_metadata.artist : '');
        const art = upscaleArtUrl(t.artwork_url || (t.user && t.user.avatar_url) || '');
        const wfUrl = String(t.waveform_url || '');
        const trans = (t.media && Array.isArray(t.media.transcodings)) ? t.media.transcodings : [];
        const pol = typeof t.policy === 'string' ? t.policy.toUpperCase() : 'ALLOW';
        const mon = typeof t.monetization_model === 'string' ? t.monetization_model.toUpperCase() : '';
        const blocked = (pol === 'BLOCK') || (trans.length === 0 && mon === 'BLACKBOX');
        const perm = String(t.permalink_url || '');
        const normTitle = String(t.title || '');
        if (wfUrl) {
            const wmap = window.__awWaveMap = window.__awWaveMap || Object.create(null);
            if (perm) {
                wmap[perm] = wfUrl;
                try { wmap[new URL(perm, 'https://soundcloud.com').pathname] = wfUrl; } catch (_) {}
            }
            if (normTitle) wmap[normTitle.toLowerCase()] = wfUrl;
        }
        return {
            id: id,
            numId: Number(t.id) || 0,
            title: normTitle,
            artist: String(artist || ''),
            artwork: art,
            waveformUrl: wfUrl,
            duration: (Number(t.duration) || 0) / 1000,
            permalink: perm,
            genre: String(t.genre || ''),
            tagList: String(t.tag_list || ''),
            transcodings: trans,
            blocked: blocked,
            snipped: !!(trans.length && trans.every(function (x) { return x && x.snipped; }))
        };
    }

    function recordSniffedTrack(raw) {
        const item = normalizeTrackObj(raw);
        if (!item) return;
        if (item.blocked) {
            sniffStore.blockedMap[item.id] = item;
            if (item.permalink) sniffStore.blockedMap[item.permalink] = item;
            if (item.title) sniffStore.blockedMap[item.title.toLowerCase()] = item;
            return;
        }
        if (!item.transcodings || !item.transcodings.length) return;
        if (!sniffStore.trackMap[item.id]) {
            sniffStore.trackMap[item.id] = item;
            sniffStore.tracks.push(item);
            if (sniffStore.tracks.length > 300) {
                const old = sniffStore.tracks.shift();
                if (old) delete sniffStore.trackMap[old.id];
            }
        }
    }

    function sniffApiMeta(url, data) {
        try {
            if (url) {
                const cm = url.match(/[?&]client_id=([A-Za-z0-9_-]+)/);
                if (cm && cm[1] && cm[1] !== sniffStore.clientId) {
                    sniffStore.clientId = cm[1];
                    try { localStorage.setItem('aw_client_id', cm[1]); } catch (_) {}
                }
                if (url.indexOf('/playlists/') !== -1 || url.indexOf('/likes') !== -1 || url.indexOf('/stream') !== -1) {
                    sniffStore.lastPlaylistUrl = url;
                }
            }
            if (!data || typeof data !== 'object') return;
            if (Array.isArray(data)) {
                for (let i = 0; i < data.length; i++) recordSniffedTrack(data[i]);
                return;
            }
            recordSniffedTrack(data);
            const keys = ['collection', 'tracks', 'items', 'sections'];
            for (let k = 0; k < keys.length; k++) {
                const arr = data[keys[k]];
                if (Array.isArray(arr)) {
                    for (let j = 0; j < arr.length; j++) {
                        recordSniffedTrack(arr[j]);
                        if (arr[j] && Array.isArray(arr[j].tracks)) {
                            for (let m = 0; m < arr[j].tracks.length; m++) recordSniffedTrack(arr[j].tracks[m]);
                        }
                    }
                }
            }
        } catch (_) {}
    }

    function getOAuthFromCookie() {
        try {
            const m = document.cookie.match(/(?:^|;\s*)oauth_token=([^;]+)/);
            if (m && m[1]) {
                sniffStore.oauthToken = decodeURIComponent(m[1]).trim();
                try { localStorage.setItem('aw_oauth_token', sniffStore.oauthToken); } catch (_) {}
            }
        } catch (_) {}
        return sniffStore.oauthToken || '';
    }

    function discoverClientId() {
        if (sniffStore.clientId) return sniffStore.clientId;
        try {
            const c = localStorage.getItem('aw_client_id') || localStorage.getItem('aw_sc_cid');
            if (c && c.length >= 16) { sniffStore.clientId = c; return c; }
        } catch (_) {}
        try {
            const entries = performance.getEntriesByType('resource') || [];
            for (let i = entries.length - 1; i >= 0; i--) {
                const nm = entries[i] && entries[i].name ? entries[i].name : '';
                const m = nm.match(/[?&]client_id=([A-Za-z0-9_-]+)/);
                if (m && m[1]) {
                    sniffStore.clientId = m[1];
                    try { localStorage.setItem('aw_client_id', m[1]); } catch (_) {}
                    return m[1];
                }
            }
        } catch (_) {}
        return '';
    }

    let clientIdPromise = null;
    async function ensureClientId() {
        const existing = discoverClientId();
        if (existing) return existing;
        if (clientIdPromise) return await clientIdPromise;
        clientIdPromise = (async function () {
            try {
                const scripts = Array.prototype.slice.call(document.querySelectorAll('script[src*=\x22sndcdn.com/assets\x22], script[src*=\x22/assets/\x22]'))
                    .map(function (s) { return s.src; })
                    .filter(Boolean);
                const tail = scripts.slice(-6).reverse();
                for (let i = 0; i < tail.length; i++) {
                    try {
                        const r = await fetch(tail[i]);
                        if (!r || !r.ok) continue;
                        const txt = await r.text();
                        const m = txt.match(/client_id\s*[:=]\s*[\x22\x27]([a-zA-Z0-9_-]{20,40})[\x22\x27]/)
                            || txt.match(/[?&]client_id=([a-zA-Z0-9_-]{20,40})/);
                        if (m && m[1]) {
                            sniffStore.clientId = m[1];
                            try { localStorage.setItem('aw_client_id', m[1]); } catch (_) {}
                            return m[1];
                        }
                    } catch (_) {}
                }
            } catch (_) {}
            return sniffStore.clientId || '';
        })();
        try {
            return await clientIdPromise;
        } finally {
            clientIdPromise = null;
        }
    }

    async function scApiGet(pathOrUrl) {
        const cid = await ensureClientId();
        const tok = sniffStore.oauthToken || getOAuthFromCookie();
        let u = pathOrUrl.indexOf('http') === 0 ? pathOrUrl : ('https://api-v2.soundcloud.com' + pathOrUrl);
        if (cid && u.indexOf('client_id=') === -1) {
            u += (u.indexOf('?') === -1 ? '?' : '&') + 'client_id=' + encodeURIComponent(cid);
        }
        const headers = {};
        if (tok) headers['Authorization'] = 'OAuth ' + tok;
        const r = await fetch(u, { headers: headers, credentials: 'include' });
        if (!r || !r.ok) throw new Error('HTTP ' + (r ? r.status : 0));
        return await r.json();
    }

    // Layer 2 Ad-Blocker & Legitimate Transcoding Quality Preference
    const AD_URL_RE = /(?:doubleclick\.net|googlesyndication\.com|googleadservices\.com|googletagservices\.com|2mdn\.net|imasdk\.googleapis\.com|adswizz\.com|ads\.soundcloud\.com|audio-ads\.soundcloud\.com|ad-delivery\.soundcloud\.com|ads-api\.soundcloud\.com|promoted\.soundcloud\.com|eventlogger\.soundcloud\.com|moatads\.com|adsafeprotected\.com|doubleverify\.com|scorecardresearch\.com|quantserve\.com|adsrvr\.org|adnxs\.com|rubiconproject\.com|pubmatic\.com|openx\.net|criteo\.|taboola\.|outbrain\.|amazon-adsystem\.|innovid\.com|serving-sys\.com|flashtalking\.com|\/(?:audio-ads|video-ads|visual-ads|ads|vast|promoted|commercials|monetization\/(?:ads|offers)|me\/upsell|upsells?|sponsored)(?:[/?#]|$))/i;

    function isAdEntry(item) {
        if (!item || typeof item !== 'object') return false;
        if (item.ad_urn || item.is_promoted || item.promoted_by || item.sponsor || item.is_ad || item.ad_id || item.sponsored || item.promotion) return true;
        if (item.urn && typeof item.urn === 'string' && /^soundcloud:ads:/i.test(item.urn)) return true;
        if (item.type === 'ad' || item.kind === 'ad' || item.kind === 'promoted' || item.type === 'promoted' || item.type === 'promoted-track' || item.type === 'upsell') return true;
        if (item.ad && typeof item.ad === 'object') return true;
        if (item.track && typeof item.track === 'object' && (item.track.ad_urn || item.track.is_promoted || item.track.promoted_by || item.track.is_ad || item.track.ad_id || item.track.sponsored || item.track.kind === 'ad')) return true;
        return false;
    }

    // Legitimately reorder non-paywalled transcodings already granted by the server (never spoofs subscription or unlocks Go+ streams).
    function scoreTranscoding(t, mode) {
        if (!t || typeof t !== 'object') return 0;
        if (t.snipped === true) return -100;
        const fmt = t.format || {};
        const mime = (fmt.mime_type || '').toLowerCase();
        const proto = (fmt.protocol || '').toLowerCase();
        const preset = (t.preset || '').toLowerCase();
        const isOpus = mime.indexOf('opus') !== -1 || preset.indexOf('opus') === 0;
        const isMp3 = mime.indexOf('mpeg') !== -1 || preset.indexOf('mp3') === 0;
        const isProg = proto === 'progressive';
        if (mode === 'mp3') {
            if (isMp3 && isProg) return 30;
            if (isMp3) return 20;
            if (isOpus) return 10;
            return 5;
        }
        // 'high' mode: prefer Opus (higher perceptual quality at standard tier), then progressive/HLS MP3
        if (isOpus) return 30;
        if (isMp3 && isProg) return 20;
        if (isMp3) return 10;
        return 5;
    }

    function reorderTranscodings(obj) {
        const mode = window.__scDesktopAudioQuality || 'high';
        if (mode === 'auto' || !obj || !obj.media || !Array.isArray(obj.media.transcodings) || obj.media.transcodings.length < 2) return;
        obj.media.transcodings.sort(function (a, b) {
            return scoreTranscoding(b, mode) - scoreTranscoding(a, mode);
        });
    }

    function sanitizePayload(data, depth) {
        if (!data || typeof data !== 'object' || (depth || 0) > 8) return data;
        const nextDepth = (depth || 0) + 1;
        if (Array.isArray(data)) {
            const out = [];
            for (let i = 0; i < data.length; i++) {
                if (!window.__scDesktopAdBlock || !isAdEntry(data[i])) {
                    out.push(sanitizePayload(data[i], nextDepth));
                }
            }
            return out;
        }
        reorderTranscodings(data);
        if (window.__scDesktopAdBlock) {
            if (Array.isArray(data.ads)) data.ads = [];
            if (Array.isArray(data.promoted_tracks)) data.promoted_tracks = [];
        }
        const arrayKeys = ['collection', 'sections', 'items', 'cards', 'tracks'];
        for (let k = 0; k < arrayKeys.length; k++) {
            const key = arrayKeys[k];
            if (Array.isArray(data[key])) {
                const filtered = [];
                for (let i = 0; i < data[key].length; i++) {
                    if (!window.__scDesktopAdBlock || !isAdEntry(data[key][i])) {
                        filtered.push(sanitizePayload(data[key][i], nextDepth));
                    }
                }
                data[key] = filtered;
            }
        }
        if (data.track && typeof data.track === 'object') {
            reorderTranscodings(data.track);
        }
        return data;
    }

    let lastGeoblockTrackId = '';
    function inspectGeoblock(data, depth) {
        if (!data || typeof data !== 'object' || (depth || 0) > 4) return;
        const nextDepth = (depth || 0) + 1;
        if (Array.isArray(data)) {
            for (let i = 0; i < data.length; i++) {
                inspectGeoblock(data[i], nextDepth);
            }
            return;
        }
        if (data.kind === 'track' && typeof data.policy === 'string') {
            const pol = data.policy.toUpperCase();
            const trans = (data.media && Array.isArray(data.media.transcodings)) ? data.media.transcodings : null;
            const mon = typeof data.monetization_model === 'string' ? data.monetization_model.toUpperCase() : '';
            const blocked = (pol === 'BLOCK') || (trans !== null && trans.length === 0 && mon === 'BLACKBOX');
            if (blocked) {
                const tid = String(data.id || data.permalink_url || data.title || 'track');
                if (tid !== lastGeoblockTrackId) {
                    lastGeoblockTrackId = tid;
                    try {
                        window.dispatchEvent(new CustomEvent('aurawave-geoblock', {
                            detail: {
                                id: data.id || 0,
                                title: data.title || '',
                                artist: (data.user && data.user.username) ? data.user.username : '',
                                policy: pol,
                                monetization: mon
                            }
                        }));
                    } catch (_) {}
                }
            }
        }
        if (data.track && typeof data.track === 'object') {
            inspectGeoblock(data.track, nextDepth);
        }
        if (Array.isArray(data.collection)) {
            inspectGeoblock(data.collection, nextDepth);
        }
    }

    function installNetworkAdFilter() {
        if (window.__scDesktopNetFilter) return;
        window.__scDesktopNetFilter = true;

        if (typeof window.fetch === 'function') {
            const origFetch = window.fetch.bind(window);
            window.fetch = function (input, init) {
                const url = typeof input === 'string' ? input : (input && input.url ? input.url : '');
                try {
                    if (init && init.headers) {
                        const h = init.headers;
                        const auth = typeof h.get === 'function' ? h.get('Authorization') : (h.Authorization || h.authorization || '');
                        if (auth && /OAuth\s+([^\s]+)/i.test(auth)) {
                            const tok = auth.match(/OAuth\s+([^\s]+)/i)[1];
                            if (tok && tok !== sniffStore.oauthToken) {
                                sniffStore.oauthToken = tok;
                                try { localStorage.setItem('aw_oauth_token', tok); } catch (_) {}
                            }
                        }
                    }
                } catch (_) {}
                if (window.__scDesktopAdBlock && url && AD_URL_RE.test(url)) {
                    return Promise.resolve(new Response(JSON.stringify({ collection: [], ads: [], next_href: null }), {
                        status: 200,
                        headers: { 'Content-Type': 'application/json' }
                    }));
                }
                return origFetch(input, init).then(function (resp) {
                    if (!resp || !resp.ok || !url || (url.indexOf('api-v2.soundcloud.com') === -1 && url.indexOf('api.soundcloud.com') === -1)) {
                        return resp;
                    }
                    const shouldClean = window.__scDesktopAdBlock || (window.__scDesktopAudioQuality && window.__scDesktopAudioQuality !== 'auto');
                    const ct = (resp.headers && resp.headers.get('content-type')) || '';
                    if (ct.indexOf('application/json') === -1) return resp;
                    if (!shouldClean) {
                        resp.clone().json().then(function (json) {
                            sniffApiMeta(url, json);
                            inspectGeoblock(json, 0);
                        }).catch(function () {});
                        return resp;
                    }
                    return resp.clone().json().then(function (json) {
                        sniffApiMeta(url, json);
                        inspectGeoblock(json, 0);
                        const clean = sanitizePayload(json, 0);
                        return new Response(JSON.stringify(clean), {
                            status: resp.status,
                            statusText: resp.statusText,
                            headers: resp.headers
                        });
                    }).catch(function () {
                        return resp;
                    });
                });
            };
        }

        if (window.XMLHttpRequest && window.XMLHttpRequest.prototype) {
            const origOpen = window.XMLHttpRequest.prototype.open;
            const origSend = window.XMLHttpRequest.prototype.send;
            const origSetHdr = window.XMLHttpRequest.prototype.setRequestHeader;
            if (typeof origSetHdr === 'function') {
                window.XMLHttpRequest.prototype.setRequestHeader = function (name, value) {
                    try {
                        if (String(name || '').toLowerCase() === 'authorization' && value && /OAuth\s+([^\s]+)/i.test(String(value))) {
                            const tok = String(value).match(/OAuth\s+([^\s]+)/i)[1];
                            if (tok && tok !== sniffStore.oauthToken) {
                                sniffStore.oauthToken = tok;
                                try { localStorage.setItem('aw_oauth_token', tok); } catch (_) {}
                            }
                        }
                    } catch (_) {}
                    return origSetHdr.apply(this, arguments);
                };
            }
            window.XMLHttpRequest.prototype.open = function (method, url) {
                this.__scUrl = typeof url === 'string' ? url : '';
                return origOpen.apply(this, arguments);
            };
            window.XMLHttpRequest.prototype.send = function () {
                const xhr = this;
                const url = xhr.__scUrl || '';
                if (window.__scDesktopAdBlock && url && AD_URL_RE.test(url)) {
                    try {
                        Object.defineProperty(xhr, 'readyState', { configurable: true, get: function () { return 4; } });
                        Object.defineProperty(xhr, 'status', { configurable: true, get: function () { return 200; } });
                        Object.defineProperty(xhr, 'responseText', { configurable: true, get: function () { return '{\x22collection\x22:[],\x22ads\x22:[],\x22next_href\x22:null}'; } });
                        Object.defineProperty(xhr, 'response', { configurable: true, get: function () { return '{\x22collection\x22:[],\x22ads\x22:[],\x22next_href\x22:null}'; } });
                        setTimeout(function () {
                            if (typeof xhr.onreadystatechange === 'function') xhr.onreadystatechange();
                            if (typeof xhr.onload === 'function') xhr.onload();
                        }, 0);
                    } catch (_) {}
                    return;
                }
                if (url && (url.indexOf('api-v2.soundcloud.com') !== -1 || url.indexOf('api.soundcloud.com') !== -1)) {
                    xhr.addEventListener('readystatechange', function () {
                        if (xhr.readyState !== 4 || xhr.status !== 200) return;
                        try {
                            const raw = xhr.responseText;
                            if (!raw || raw.charAt(0) !== '{') return;
                            const parsed = JSON.parse(raw);
                            sniffApiMeta(url, parsed);
                            inspectGeoblock(parsed, 0);
                            const shouldClean = window.__scDesktopAdBlock || (window.__scDesktopAudioQuality && window.__scDesktopAudioQuality !== 'auto');
                            if (!shouldClean) return;
                            const clean = JSON.stringify(sanitizePayload(parsed, 0));
                            Object.defineProperty(xhr, 'responseText', { configurable: true, get: function () { return clean; } });
                            Object.defineProperty(xhr, 'response', { configurable: true, get: function () { return xhr.responseType === 'json' ? JSON.parse(clean) : clean; } });
                        } catch (_) {}
                    });
                }
                return origSend.apply(this, arguments);
            };
        }
    }

    installNetworkAdFilter();

    let savedVolumes = new WeakMap();
    function scrubAdsFromDomAndAudio() {
        if (!window.__scDesktopAdBlock) return;
        const selectors = [
            '.header__goUpsell',
            '.header__upsell',
            '.sidebarModule__upsell',
            '.l-product-banners',
            '.adBanner',
            '.visualSound__ad',
            '.audioAd',
            '.displayAd',
            '.promotedTrack',
            '.promotedSound',
            '.spotlight__promoted',
            '.mobileAppUpsell',
            '[class*=\'UpsellBanner\']',
            '[class*=\'upsellBanner\']',
            '[class*=\'AdSlot\']',
            '[class*=\'adSlot\']',
            '[data-testid*=\'upsell\' i]',
            '[data-testid*=\'ad-\' i]',
            '[data-testid*=\'promoted\' i]'
        ];
        const nodes = document.querySelectorAll(selectors.join(','));
        for (let i = 0; i < nodes.length; i++) {
            nodes[i].classList.add('sc-desktop-ad-hidden');
        }

        const cards = document.querySelectorAll('.soundList__item, .searchList__item, .stream__item, .compactTrackList__item, .playableTile, .carouselItem');
        for (let i = 0; i < cards.length; i++) {
            const card = cards[i];
            if (card.classList.contains('sc-desktop-ad-hidden')) continue;
            if (card.querySelector('.promotedTrack, .promotedSound, .soundContext__promoted, [class*=\'promoted\' i], [class*=\'AdSlot\'], [data-testid*=\'promoted\' i]')) {
                card.classList.add('sc-desktop-ad-hidden');
            }
        }

        const adPlaying = !!document.querySelector('.playControls__ad, .playbackSoundBadge__ad, .audioAd.isPlaying, .visualSound__ad, .playControls.is-ad, .playbackSoundBadge.is-ad');
        const media = document.querySelectorAll('audio, video');
        for (let i = 0; i < media.length; i++) {
            const m = media[i];
            if (adPlaying) {
                if (!savedVolumes.has(m)) {
                    savedVolumes.set(m, { muted: m.muted, volume: m.volume });
                }
                m.muted = true;
                if (!m.paused && isFinite(m.duration) && m.duration > 0.2 && m.currentTime < m.duration - 0.15) {
                    try { m.currentTime = m.duration - 0.05; } catch (_) {}
                }
            } else if (savedVolumes.has(m)) {
                const prev = savedVolumes.get(m);
                savedVolumes.delete(m);
                m.muted = prev.muted;
                m.volume = prev.volume;
            }
        }
        if (adPlaying && isAnyPlaybackActive()) {
            const nextBtn = document.querySelector('.skipControl__next:not(.disabled)');
            if (nextBtn) nextBtn.click();
        }
    }

    // =========================================================================
    // Smart Engine: Audio Controller, Anti-Repeat Shuffle, Geo-Unlock & My Wave
    // =========================================================================
    let engineAudio = null;
    let engineVolume = 0.85;
    let engineMuted = false;
    let isSyncingToNative = false;
    let isApplyingEngineVol = false;
    let syncToNativeTimer = 0;
    let pendingNativeVolSync = false;
    let lastNativeSyncTarget = null;
    let lastEngineSetAt = 0;
    let nativeVolDebounceTimer = 0;
    let nativeVolCalibTimer = 0;
    try {
        const sv = parseFloat(localStorage.getItem('aw_volume'));
        if (Number.isFinite(sv) && sv >= 0 && sv <= 1) engineVolume = sv;
        engineMuted = localStorage.getItem('aw_muted') === '1';
    } catch (_) {}

    function beginSyncToNative() {
        isSyncingToNative = true;
        if (syncToNativeTimer) clearTimeout(syncToNativeTimer);
        syncToNativeTimer = setTimeout(function () {
            isSyncingToNative = false;
            syncToNativeTimer = 0;
        }, 400);
    }

    function applyVolumeToAllAudio(skipEvent) {
        const v = Math.max(0, Math.min(1, engineVolume));
        isApplyingEngineVol = true;
        try {
            if (engineAudio) {
                engineAudio.volume = v;
                engineAudio.muted = !!engineMuted;
            }
            if (engineState.active && window.__awSetAllVolume) window.__awSetAllVolume(v, !!engineMuted);
        } finally {
            setTimeout(function () { isApplyingEngineVol = false; }, 0);
        }
        if (skipEvent) return;
        try {
            window.dispatchEvent(new CustomEvent('aurawave-volume-changed', {
                detail: { volume: v, muted: !!engineMuted }
            }));
        } catch (_) {}
    }

    ['play', 'playing', 'loadedmetadata'].forEach(function (evName) {
        try {
            document.addEventListener(evName, function (ev) {
                if (isApplyingEngineVol) return;
                const t = ev && ev.target;
                if (!t || (t.tagName !== 'AUDIO' && t.tagName !== 'VIDEO')) return;
                if (!engineState.active && t !== engineAudio) return;
                applyVolumeToAllAudio(true);
            }, true);
        } catch (_) {}
    });

    function readNativeVolumeSlider() {
        const box = document.querySelector('.volume');
        const sl = document.querySelector('.volume__sliderWrapper[aria-valuenow], .volume__sliderWrapper [role=\'slider\'][aria-valuenow]');
        const raw = sl ? parseFloat(sl.getAttribute('aria-valuenow') || '') : NaN;
        const hasVal = Number.isFinite(raw);
        const vol = hasVal ? Math.max(0, Math.min(1, raw > 1 ? raw / 100 : raw)) : null;
        const muted = !!(box && box.classList.contains('muted')) || (hasVal && vol === 0);
        return { volume: vol, muted: muted, hasBox: !!box, hasValue: hasVal };
    }

    function syncFromNative() {
        if (isSyncingToNative || pendingNativeVolSync || isSwitchingTrack) return false;
        const nv = readNativeVolumeSlider();
        if (!nv.hasBox && !nv.hasValue) return false;
        if (Date.now() - lastEngineSetAt < 1500 && lastNativeSyncTarget !== null && nv.hasValue && Math.abs(nv.volume - lastNativeSyncTarget) <= 0.035 && nv.muted === !!engineMuted) {
            return false;
        }
        let nextVol = engineVolume;
        let nextMuted = !!engineMuted;
        if (nv.muted) {
            nextMuted = true;
            if (nv.hasValue && nv.volume > 0) nextVol = nv.volume;
        } else {
            nextMuted = false;
            if (nv.hasValue) nextVol = nv.volume;
        }
        if (Math.abs(nextVol - engineVolume) < 0.001 && nextMuted === !!engineMuted) return false;
        engineVolume = nextVol;
        engineMuted = nextMuted;
        try {
            localStorage.setItem('aw_volume', String(engineVolume));
            localStorage.setItem('aw_muted', engineMuted ? '1' : '0');
        } catch (_) {}
        applyVolumeToAllAudio();
        return true;
    }

    function dispatchNativeVolClick(target, clientX, clientY) {
        const down = { bubbles: true, cancelable: true, view: window, clientX: clientX, clientY: clientY, button: 0, buttons: 1 };
        const up = { bubbles: true, cancelable: true, view: window, clientX: clientX, clientY: clientY, button: 0, buttons: 0 };
        try { if (typeof PointerEvent === 'function') target.dispatchEvent(new PointerEvent('pointerdown', Object.assign({ pointerId: 1, pointerType: 'mouse', isPrimary: true }, down))); } catch (_) {}
        try { target.dispatchEvent(new MouseEvent('mousedown', down)); } catch (_) {}
        try { if (typeof PointerEvent === 'function') target.dispatchEvent(new PointerEvent('pointerup', Object.assign({ pointerId: 1, pointerType: 'mouse', isPrimary: true }, up))); } catch (_) {}
        try { target.dispatchEvent(new MouseEvent('mouseup', up)); } catch (_) {}
    }

    function syncNativeVolumeDom(v, muted) {
        if (nativeVolCalibTimer) {
            clearTimeout(nativeVolCalibTimer);
            nativeVolCalibTimer = 0;
        }
        const clamped = Math.max(0, Math.min(1, Number(v) || 0));
        lastNativeSyncTarget = clamped;
        lastEngineSetAt = Date.now();
        const box = document.querySelector('.volume');
        const btn = box ? box.querySelector('.volume__button') : document.querySelector('.volume__button');
        if (box && btn && box.classList.contains('muted') !== !!muted) {
            try { btn.click(); } catch (_) {}
        }
        if (muted) {
            pendingNativeVolSync = false;
            return;
        }
        const bg = document.querySelector('.volume__sliderBackground') || document.querySelector('.volume__sliderWrapper');
        const wrap = document.querySelector('.volume__sliderWrapper');
        const slider = document.querySelector('.volume__sliderWrapper[aria-valuenow], .volume__sliderWrapper [role=\'slider\'][aria-valuenow], .volume__sliderWrapper [role=\'slider\']');
        const prog = document.querySelector('.volume__sliderProgress');
        const target = bg || wrap;
        const rect = target && target.getBoundingClientRect ? target.getBoundingClientRect() : null;
        if (target && rect && rect.height > 0) {
            pendingNativeVolSync = false;
            const before = readNativeVolumeSlider().volume;
            const clientX = rect.left + rect.width / 2;
            const clientY = rect.bottom - clamped * rect.height;
            dispatchNativeVolClick(target, clientX, clientY);
            const calibrate = function () {
                if (engineMuted || Math.abs(engineVolume - clamped) > 0.0005) return;
                const actual = readNativeVolumeSlider().volume;
                if (actual !== null && Math.abs(actual - clamped) > 0.004) {
                    const corrected = Math.max(0, Math.min(1, clamped + (clamped - actual)));
                    const r = target.getBoundingClientRect ? target.getBoundingClientRect() : rect;
                    if (r && r.height > 0) {
                        dispatchNativeVolClick(target, r.left + r.width / 2, r.bottom - corrected * r.height);
                    }
                    applyVolumeToAllAudio(true);
                }
            };
            const after = readNativeVolumeSlider().volume;
            if (after !== null && after !== before) {
                if (Math.abs(after - clamped) > 0.004) calibrate();
            } else {
                nativeVolCalibTimer = setTimeout(function () {
                    nativeVolCalibTimer = 0;
                    calibrate();
                }, 20);
            }
        } else {
            pendingNativeVolSync = true;
            const maxVal = slider ? parseFloat(slider.getAttribute('aria-valuemax') || '1') : 1;
            const ariaVal = (Number.isFinite(maxVal) && maxVal > 1.5) ? String(Math.round(clamped * 100)) : clamped.toFixed(2);
            if (wrap && wrap.hasAttribute('aria-valuenow')) wrap.setAttribute('aria-valuenow', ariaVal);
            if (slider) slider.setAttribute('aria-valuenow', ariaVal);
            if (prog) prog.style.height = Math.round(clamped * 100) + '%';
        }
    }

    function flushPendingNativeVolSync() {
        if (!pendingNativeVolSync) return;
        const tryFlush = function () {
            if (!pendingNativeVolSync) return false;
            const bg = document.querySelector('.volume__sliderBackground') || document.querySelector('.volume__sliderWrapper');
            const rect = bg && bg.getBoundingClientRect ? bg.getBoundingClientRect() : null;
            if (rect && rect.height > 0) {
                beginSyncToNative();
                syncNativeVolumeDom(engineVolume, engineMuted);
                return true;
            }
            return false;
        };
        if (!tryFlush()) setTimeout(tryFlush, 60);
    }

    function scheduleNativeVolumeSync() {
        if (nativeVolDebounceTimer) clearTimeout(nativeVolDebounceTimer);
        nativeVolDebounceTimer = setTimeout(function () {
            nativeVolDebounceTimer = 0;
            beginSyncToNative();
            syncNativeVolumeDom(engineVolume, engineMuted);
        }, 40);
    }

    function setMasterVolume(v) {
        const n = Number(v);
        if (!Number.isFinite(n)) return;
        engineVolume = Math.max(0, Math.min(1, n));
        if (n > 0 && engineMuted) engineMuted = false;
        lastNativeSyncTarget = engineVolume;
        lastEngineSetAt = Date.now();
        try {
            localStorage.setItem('aw_volume', String(engineVolume));
            localStorage.setItem('aw_muted', engineMuted ? '1' : '0');
        } catch (_) {}
        beginSyncToNative();
        applyVolumeToAllAudio();
        scheduleNativeVolumeSync();
    }

    function toggleMasterMute() {
        engineMuted = !engineMuted;
        lastNativeSyncTarget = engineVolume;
        lastEngineSetAt = Date.now();
        try { localStorage.setItem('aw_muted', engineMuted ? '1' : '0'); } catch (_) {}
        if (nativeVolDebounceTimer) {
            clearTimeout(nativeVolDebounceTimer);
            nativeVolDebounceTimer = 0;
        }
        beginSyncToNative();
        applyVolumeToAllAudio();
        syncNativeVolumeDom(engineVolume, engineMuted);
        return engineMuted;
    }

    let activeHls = null;
    let activeMseUrl = '';
    let isSwitchingTrack = false;
    let hlsLoadPromise = null;
    let waveHistory = [];
    let waveQueue = [];
    let waveIndex = -1;
    let waveBusy = false;
    let waveDislikedArtists = Object.create(null);
    let waveDislikedIds = Object.create(null);
    let waveLikes = Object.create(null);
    try {
        const savedWL = JSON.parse(localStorage.getItem('aw_wave_likes') || '{}');
        if (savedWL && typeof savedWL === 'object') waveLikes = savedWL;
    } catch (_) {}

    function ensureHlsJs() {
        if (typeof window.Hls !== 'undefined') return Promise.resolve(window.Hls);
        if (hlsLoadPromise) return hlsLoadPromise;
        hlsLoadPromise = new Promise(function (resolve) {
            try {
                const s = document.createElement('script');
                s.src = 'https://cdn.jsdelivr.net/npm/hls.js@1/dist/hls.min.js';
                s.async = true;
                const timer = setTimeout(function () { resolve(window.Hls || null); }, 6000);
                s.onload = function () { clearTimeout(timer); resolve(window.Hls || null); };
                s.onerror = function () { clearTimeout(timer); resolve(null); };
                (document.head || document.documentElement).appendChild(s);
            } catch (_) {
                resolve(null);
            }
        });
        return hlsLoadPromise;
    }

    function cleanupHlsAndMse() {
        if (activeHls) {
            try { activeHls.destroy(); } catch (_) {}
            activeHls = null;
        }
        if (activeMseUrl) {
            try { URL.revokeObjectURL(activeMseUrl); } catch (_) {}
            activeMseUrl = '';
        }
    }

    async function playHlsViaMse(au, m3u8Url) {
        try {
            if (typeof MediaSource === 'undefined' || !MediaSource.isTypeSupported('audio/mpeg')) return false;
            const mResp = await fetch(m3u8Url);
            if (!mResp || !mResp.ok) return false;
            const mText = await mResp.text();
            const lines = mText.split(/\r?\n/);
            const segUrls = [];
            for (let i = 0; i < lines.length; i++) {
                const l = lines[i].trim();
                if (!l || l.charAt(0) === '#') continue;
                try { segUrls.push(new URL(l, m3u8Url).href); } catch (_) {}
            }
            if (!segUrls.length) return false;
            cleanupHlsAndMse();
            const ms = new MediaSource();
            const objUrl = URL.createObjectURL(ms);
            activeMseUrl = objUrl;
            au.src = objUrl;
            await new Promise(function (resolve, reject) {
                ms.addEventListener('sourceopen', async function () {
                    try {
                        const sb = ms.addSourceBuffer('audio/mpeg');
                        const appendBuf = function (buf) {
                            return new Promise(function (res, rej) {
                                const onEnd = function () { sb.removeEventListener('updateend', onEnd); sb.removeEventListener('error', onErr); res(); };
                                const onErr = function (e) { sb.removeEventListener('updateend', onEnd); sb.removeEventListener('error', onErr); rej(e); };
                                sb.addEventListener('updateend', onEnd);
                                sb.addEventListener('error', onErr);
                                sb.appendBuffer(buf);
                            });
                        };
                        const firstN = Math.min(segUrls.length, 3);
                        for (let i = 0; i < firstN; i++) {
                            if (activeMseUrl !== objUrl) return;
                            const sr = await fetch(segUrls[i]);
                            if (!sr.ok) break;
                            await appendBuf(await sr.arrayBuffer());
                        }
                        resolve(true);
                        for (let i = firstN; i < segUrls.length; i++) {
                            if (activeMseUrl !== objUrl) return;
                            const sr = await fetch(segUrls[i]);
                            if (!sr.ok) break;
                            await appendBuf(await sr.arrayBuffer());
                        }
                        if (activeMseUrl === objUrl && ms.readyState === 'open' && !sb.updating) {
                            try { ms.endOfStream(); } catch (_) {}
                        }
                    } catch (err) {
                        reject(err);
                    }
                }, { once: true });
            });
            await au.play();
            return true;
        } catch (_) {
            return false;
        }
    }

    function ensureEngineAudio() {
        if (engineAudio && engineAudio.isConnected) return engineAudio;
        engineAudio = document.getElementById('aw-engine-audio');
        if (!engineAudio) {
            engineAudio = document.createElement('audio');
            engineAudio.id = 'aw-engine-audio';
            engineAudio.crossOrigin = 'anonymous';
            engineAudio.style.display = 'none';
            (document.body || document.documentElement).appendChild(engineAudio);
        }
        engineAudio.volume = Math.max(0, Math.min(1, engineVolume));
        engineAudio.muted = !!engineMuted;
        if (!engineAudio.__awBound) {
            engineAudio.__awBound = true;
            engineAudio.addEventListener('timeupdate', function () {
                if (!engineState.active) return;
                engineState.currentTime = isFinite(engineAudio.currentTime) ? engineAudio.currentTime : 0;
                if (isFinite(engineAudio.duration) && engineAudio.duration > 0) {
                    engineState.duration = engineAudio.duration;
                }
                syncNativePlayerBar();
                try {
                    if (navigator.mediaSession && typeof navigator.mediaSession.setPositionState === 'function' && engineState.duration > 0) {
                        navigator.mediaSession.setPositionState({
                            duration: engineState.duration,
                            playbackRate: engineAudio.playbackRate || 1,
                            position: Math.min(engineState.duration, engineState.currentTime)
                        });
                    }
                } catch (_) {}
            });
            engineAudio.addEventListener('play', function () {
                if (!engineState.active) return;
                applyVolumeToAllAudio(true);
                window.__awUserPaused = false;
                engineState.playing = true;
                try { if (navigator.mediaSession) navigator.mediaSession.playbackState = 'playing'; } catch (_) {}
                syncWaveModalUi();
                syncNativePlayerBar();
                pushStateIfChanged(true);
            });
            engineAudio.addEventListener('pause', function () {
                if (!engineState.active) return;
                if (!isSwitchingTrack && !engineAudio.ended) {
                    window.__awUserPaused = true;
                }
                engineState.playing = false;
                try { if (navigator.mediaSession) navigator.mediaSession.playbackState = 'paused'; } catch (_) {}
                syncWaveModalUi();
                syncNativePlayerBar();
                pushStateIfChanged(true);
            });
            engineAudio.addEventListener('ended', function () {
                if (!engineState.active || isSwitchingTrack || window.__awUserPaused) return;
                if (engineState.mode === 'wave') {
                    waveNext();
                } else if (engineState.mode === 'shuffle' && smartShuffle.enabled) {
                    smartShuffle.next();
                } else {
                    engineState.playing = false;
                    pushStateIfChanged(true);
                }
            });
            engineAudio.addEventListener('error', function () {
                if (isSwitchingTrack || !engineState.active || engineAudio.paused || !engineState.playing || window.__awUserPaused) return;
                if (engineState.mode === 'wave') {
                    setTimeout(function () {
                        if (isSwitchingTrack || !engineState.active || window.__awUserPaused) return;
                        waveNext();
                    }, 450);
                } else if (engineState.mode === 'shuffle' && smartShuffle.enabled) {
                    setTimeout(function () {
                        if (isSwitchingTrack || !engineState.active || window.__awUserPaused) return;
                        smartShuffle.next();
                    }, 450);
                }
            });
        }
        return engineAudio;
    }

    let bypassPlayHook = false;

    function fmtClockSec(sec) {
        const s = Math.max(0, Math.floor(Number(sec) || 0));
        const m = Math.floor(s / 60);
        const r = s % 60;
        return m + ':' + (r < 10 ? ('0' + r) : String(r));
    }

    function syncNativePlayerBar() {
        if (!engineState.active) {
            const oldOv = document.getElementById('aw-native-art-ov');
            if (oldOv) oldOv.remove();
            return;
        }
        try {
            const tl = document.querySelector('.playbackSoundBadge__titleLink');
            if (tl && engineState.title) {
                tl.setAttribute('title', engineState.title);
                if (engineState.permalink) tl.setAttribute('href', engineState.permalink);
                const vis = tl.querySelector('span[aria-hidden], span:not(.sc-visuallyhidden)');
                if (vis) {
                    if (vis.textContent !== engineState.title) vis.textContent = engineState.title;
                } else if (tl.textContent !== engineState.title) {
                    tl.textContent = engineState.title;
                }
            }
            const al = document.querySelector('.playbackSoundBadge__lightLink');
            if (al && engineState.artist) {
                al.setAttribute('title', engineState.artist);
                if (al.textContent !== engineState.artist) al.textContent = engineState.artist;
            }
            const avBox = document.querySelector('.playbackSoundBadge__avatar');
            if (avBox) {
                if (engineState.artwork) {
                    if (getComputedStyle(avBox).position === 'static') avBox.style.position = 'relative';
                    let ov = document.getElementById('aw-native-art-ov');
                    if (!ov || !avBox.contains(ov)) {
                        if (ov) ov.remove();
                        ov = document.createElement('img');
                        ov.id = 'aw-native-art-ov';
                        ov.alt = '';
                        ov.style.cssText = 'position:absolute;inset:0;width:100%;height:100%;object-fit:cover;border-radius:inherit;z-index:2;pointer-events:none;display:block;';
                        avBox.appendChild(ov);
                    }
                    if (ov.src !== engineState.artwork) ov.src = engineState.artwork;
                    ov.style.display = 'block';
                } else {
                    const ov = document.getElementById('aw-native-art-ov');
                    if (ov) ov.remove();
                }
            }
            const pb = document.querySelector('.playControls__play, .playControl');
            if (pb) {
                pb.classList.toggle('playing', !!engineState.playing);
                const lbl = engineState.playing ? 'Pause current' : 'Play current';
                pb.setAttribute('title', lbl);
                pb.setAttribute('aria-label', lbl);
            }
            const dur = Number(engineState.duration) || 0;
            const pos = Math.max(0, Number(engineState.currentTime) || 0);
            const passedEl = document.querySelector('.playbackTimeline__timePassed span[aria-hidden], .playbackTimeline__timePassed span:not(.sc-visuallyhidden)');
            if (passedEl) {
                const tStr = fmtClockSec(pos);
                if (passedEl.textContent !== tStr) passedEl.textContent = tStr;
            }
            const durEl = document.querySelector('.playbackTimeline__duration span[aria-hidden], .playbackTimeline__duration span:not(.sc-visuallyhidden)');
            if (durEl && dur > 0) {
                const dStr = fmtClockSec(dur);
                if (durEl.textContent !== dStr) durEl.textContent = dStr;
            }
            const pct = dur > 0 ? Math.min(100, (pos / dur) * 100) : 0;
            const barEl = document.querySelector('.playbackTimeline__progressBar');
            if (barEl) barEl.style.width = pct.toFixed(2) + '%';
            const hdlEl = document.querySelector('.playbackTimeline__progressHandle');
            if (hdlEl) hdlEl.style.left = pct.toFixed(2) + '%';
            const wrapEl = document.querySelector('.playbackTimeline__progressWrapper');
            if (wrapEl && dur > 0) {
                wrapEl.setAttribute('aria-valuenow', String(Math.floor(pos)));
                wrapEl.setAttribute('aria-valuemax', String(Math.floor(dur)));
            }
        } catch (_) {}
    }

    function pauseNativeScAudio() {
        try {
            const pb = document.querySelector('.playControls__play, .playControl');
            if (pb && pb.classList.contains('playing')) {
                bypassPlayHook = true;
                try { pb.click(); } finally { setTimeout(function () { bypassPlayHook = false; }, 0); }
            }
        } catch (_) {}
        const all = document.querySelectorAll('audio, video');
        for (let i = 0; i < all.length; i++) {
            if (all[i] && all[i].id !== 'aw-engine-audio' && !all[i].paused) {
                try { all[i].pause(); } catch (_) {}
            }
        }
        if (window.__awPauseAllExcept) {
            window.__awPauseAllExcept(document.getElementById('aw-engine-audio'));
        }
    }

    function stopEngineAudio() {
        isSwitchingTrack = true;
        cleanupHlsAndMse();
        engineState.active = false;
        engineState.playing = false;
        if (engineAudio) {
            try { engineAudio.pause(); engineAudio.removeAttribute('src'); engineAudio.load(); } catch (_) {}
        }
        syncWaveModalUi();
        syncNativePlayerBar();
        pushStateIfChanged(true);
        setTimeout(function () { isSwitchingTrack = false; }, 120);
    }

    async function resolveStreamUrl(track) {
        if (!track) return null;
        const cid = await ensureClientId();
        const tok = sniffStore.oauthToken || getOAuthFromCookie();
        const headers = {};
        if (tok) headers['Authorization'] = 'OAuth ' + tok;

        let direct = track.directUrl || '';
        if (!direct && track.transcodingUrl && track.transcodingUrl.indexOf('api-v2.soundcloud.com') === -1 && track.transcodingUrl.indexOf('/stream/') === -1) {
            direct = track.transcodingUrl;
        }
        if (direct) {
            if (direct.indexOf('api-v2.soundcloud.com') !== -1 || direct.indexOf('/stream/') !== -1) {
                try {
                    const sep0 = direct.indexOf('?') === -1 ? '?' : '&';
                    const u0 = cid ? (direct + sep0 + 'client_id=' + encodeURIComponent(cid)) : direct;
                    const r0 = await fetch(u0, { headers: headers, credentials: 'include' });
                    if (r0 && r0.ok) {
                        const j0 = await r0.json();
                        direct = (j0 && j0.url) ? j0.url : '';
                    } else {
                        direct = '';
                    }
                } catch (_) { direct = ''; }
            }
            if (direct) {
                const isHls0 = /\.m3u8(\?|$)/i.test(direct) || /\/hls(?:\/|\?|$)/i.test(direct);
                return { url: direct, codec: isHls0 ? 'HLS/UNBLOCK' : 'MP3/UNBLOCK', isHls: isHls0 };
            }
        }

        if ((track.stub || !track.transcodings || !track.transcodings.length) && /^\d+$/.test(String(track.id)) && cid && !track.transcodingUrl) {
            try {
                const arr = await scApiGet('/tracks?ids=' + encodeURIComponent(track.id));
                if (Array.isArray(arr) && arr.length) {
                    const hyd = normalizeTrackObj(arr[0]);
                    if (hyd) Object.assign(track, hyd, { stub: false });
                }
            } catch (_) {}
        }
        if (track.blocked) return null;

        const candidates = [];
        if (track.transcodingUrl) {
            candidates.push({ url: track.transcodingUrl, format: { protocol: '', mime_type: '' } });
        }
        if (Array.isArray(track.transcodings) && track.transcodings.length) {
            const list = track.transcodings.slice().filter(function (t) { return t && !t.snipped && t.url; });
            list.sort(function (a, b) {
                const ap = (a.format && a.format.protocol === 'progressive') ? 1000 : 200;
                const bp = (b.format && b.format.protocol === 'progressive') ? 1000 : 200;
                const amt = String((a.format && a.format.mime_type) || '').toLowerCase();
                const bmt = String((b.format && b.format.mime_type) || '').toLowerCase();
                const am = amt.indexOf('mpeg') !== -1 ? 300 : (amt.indexOf('mp4a') !== -1 ? 240 : (amt.indexOf('opus') !== -1 ? 180 : 0));
                const bm = bmt.indexOf('mpeg') !== -1 ? 300 : (bmt.indexOf('mp4a') !== -1 ? 240 : (bmt.indexOf('opus') !== -1 ? 180 : 0));
                return (bp + bm) - (ap + am);
            });
            for (let i = 0; i < list.length; i++) candidates.push(list[i]);
        }

        for (let i = 0; i < candidates.length; i++) {
            const tr = candidates[i];
            if (!tr || !tr.url) continue;
            try {
                const sep = tr.url.indexOf('?') === -1 ? '?' : '&';
                const u = cid ? (tr.url + sep + 'client_id=' + encodeURIComponent(cid)) : tr.url;
                const res = await fetch(u, { headers: headers, credentials: 'include' });
                if (!res || !res.ok) continue;
                const js = await res.json();
                if (js && js.url) {
                    const proto = ((tr.format && tr.format.protocol) || '').toLowerCase();
                    const mt = ((tr.format && tr.format.mime_type) || '').toLowerCase();
                    const isHls = proto === 'hls' || /\.m3u8(\?|$)/i.test(js.url) || /\/hls(?:\/|\?|$)/i.test(js.url);
                    const fmtCodec = mt.indexOf('opus') !== -1 ? (isHls ? 'HLS/OPUS' : 'OPUS') : (mt.indexOf('mp4a') !== -1 ? 'AAC/HLS' : (isHls ? 'HLS/MP3' : 'MP3'));
                    track.codec = fmtCodec;
                    return { url: js.url, codec: fmtCodec, isHls: isHls };
                }
            } catch (_) {}
        }
        return null;
    }

    async function playEngineTrack(track, mode) {
        if (!track) return false;
        const resolved = await resolveStreamUrl(track);
        if (!resolved || !resolved.url) return false;
        pauseNativeScAudio();
        const a = ensureEngineAudio();

        isSwitchingTrack = true;
        cleanupHlsAndMse();
        try { a.pause(); a.removeAttribute('src'); a.load(); } catch (_) {}

        a.playbackRate = engineState.rate || 1.0;
        engineState.active = true;
        engineState.mode = mode || 'wave';
        engineState.title = track.title || 'SoundCloud Track';
        engineState.artist = track.artist || 'SoundCloud';
        engineState.artwork = upscaleArtUrl(track.artwork || '');
        engineState.waveformUrl = track.waveformUrl || '';
        engineState.permalink = track.permalink || '';
        const rawDur = Number(track.duration) || 0;
        engineState.duration = rawDur > 10000 ? (rawDur / 1000) : rawDur;
        engineState.currentTime = 0;
        engineState.codec = resolved.codec || track.codec || 'MP3';
        engineState.liked = !!waveLikes[track.id];

        let started = false;
        try {
            if (resolved.isHls) {
                const HlsLib = await ensureHlsJs();
                if (HlsLib && HlsLib.isSupported()) {
                    const hls = new HlsLib({ enableWorker: true, lowLatencyMode: false });
                    activeHls = hls;
                    started = await new Promise(function (resolve) {
                        let settled = false;
                        const finish = function (v) { if (!settled) { settled = true; resolve(v); } };
                        const guard = setTimeout(function () { finish(false); }, 7000);
                        hls.on(HlsLib.Events.MANIFEST_PARSED, async function () {
                            clearTimeout(guard);
                            try { await a.play(); finish(true); } catch (_) { finish(true); }
                        });
                        hls.on(HlsLib.Events.ERROR, function (_ev, data) {
                            if (data && data.fatal) { clearTimeout(guard); finish(false); }
                        });
                        hls.loadSource(resolved.url);
                        hls.attachMedia(a);
                    });
                    if (!started) {
                        cleanupHlsAndMse();
                        started = await playHlsViaMse(a, resolved.url);
                    }
                } else if (a.canPlayType && a.canPlayType('application/vnd.apple.mpegurl')) {
                    a.src = resolved.url;
                    await a.play();
                    started = true;
                } else {
                    started = await playHlsViaMse(a, resolved.url);
                }
            } else {
                a.src = resolved.url;
                await a.play();
                started = true;
            }
        } catch (_) {
            started = false;
        } finally {
            setTimeout(function () { isSwitchingTrack = false; }, 120);
        }

        engineState.playing = started && !a.paused;
        if (!started) {
            engineState.active = false;
            cleanupHlsAndMse();
            syncWaveModalUi();
            return false;
        }
        try {
            if (navigator.mediaSession) {
                navigator.mediaSession.metadata = new MediaMetadata({
                    title: engineState.title,
                    artist: engineState.artist,
                    album: mode === 'wave' ? 'Моя волна' : 'AuraWave All-Regions',
                    artwork: engineState.artwork ? [{ src: engineState.artwork, sizes: '500x500', type: 'image/jpeg' }] : []
                });
            }
        } catch (_) {}
        syncWaveModalUi();
        syncNativePlayerBar();
        pushStateIfChanged(true);
        return true;
    }

    // -------------------------------------------------------------------------
    // Smart Fisher-Yates Anti-Repeat Shuffle
    // -------------------------------------------------------------------------
    const SHUFFLE_STORE_KEY = 'aw_shuffle_recent';
    const SHUFFLE_TTL_MS = 86400000;

    function loadRecentShuffle() {
        try {
            const raw = JSON.parse(localStorage.getItem(SHUFFLE_STORE_KEY) || '[]');
            if (!Array.isArray(raw)) return [];
            const cutoff = Date.now() - SHUFFLE_TTL_MS;
            return raw.filter(function (x) { return x && x.ts && x.ts >= cutoff; });
        } catch (_) {
            return [];
        }
    }

    function markRecentShuffle(track) {
        if (!track) return;
        const list = loadRecentShuffle().filter(function (x) { return x.id !== track.id; });
        list.push({ id: track.id, artist: (track.artist || '').toLowerCase(), ts: Date.now() });
        while (list.length > 400) list.shift();
        try { localStorage.setItem(SHUFFLE_STORE_KEY, JSON.stringify(list)); } catch (_) {}
    }

    function fisherYates(arr) {
        const copy = arr.slice();
        for (let i = copy.length - 1; i > 0; i--) {
            const j = Math.floor(Math.random() * (i + 1));
            const tmp = copy[i];
            copy[i] = copy[j];
            copy[j] = tmp;
        }
        return copy;
    }

    function antiRepeatShuffle(tracks) {
        const seen = Object.create(null);
        const unique = [];
        for (let i = 0; i < tracks.length; i++) {
            const t = tracks[i];
            if (!t || !t.id || seen[t.id]) continue;
            seen[t.id] = true;
            unique.push(t);
        }
        const recent = loadRecentShuffle();
        const recentSet = Object.create(null);
        for (let r = 0; r < recent.length; r++) recentSet[recent[r].id] = true;
        const fresh = fisherYates(unique.filter(function (t) { return !recentSet[t.id]; }));
        const stale = fisherYates(unique.filter(function (t) { return !!recentSet[t.id]; }));
        const combined = fresh.concat(stale);
        // Anti-same-artist spacing pass
        for (let i = 1; i < combined.length; i++) {
            const prevArt = (combined[i - 1].artist || '').toLowerCase();
            const curArt = (combined[i].artist || '').toLowerCase();
            if (prevArt && curArt && prevArt === curArt) {
                for (let j = i + 1; j < Math.min(combined.length, i + 16); j++) {
                    const candArt = (combined[j].artist || '').toLowerCase();
                    if (candArt !== prevArt) {
                        const tmp = combined[i];
                        combined[i] = combined[j];
                        combined[j] = tmp;
                        break;
                    }
                }
            }
        }
        return combined;
    }

    function makeTrackStubCs(rawId) {
        const id = String(rawId);
        if (sniffStore.trackMap[id]) return sniffStore.trackMap[id];
        return {
            id: id,
            numId: Number(rawId) || 0,
            stub: true,
            title: 'Track #' + id,
            artist: 'SoundCloud',
            artwork: '',
            duration: 0,
            permalink: '',
            transcodings: [],
            blocked: false
        };
    }

    function spaceArtistsCs(arr) {
        for (let i = 1; i < arr.length; i++) {
            const prevArt = (arr[i - 1].artist || '').toLowerCase();
            const curArt = (arr[i].artist || '').toLowerCase();
            if (prevArt && curArt && prevArt !== 'soundcloud' && prevArt === curArt) {
                for (let j = i + 1; j < Math.min(arr.length, i + 14); j++) {
                    const candArt = (arr[j].artist || '').toLowerCase();
                    if (candArt && candArt !== prevArt) {
                        const tmp = arr[i]; arr[i] = arr[j]; arr[j] = tmp;
                        break;
                    }
                }
            }
        }
        return arr;
    }

    async function hydrateStubSliceCs(items, start, count) {
        const needIds = [];
        const idxById = Object.create(null);
        const end = Math.min(items.length, start + count);
        for (let i = start; i < end; i++) {
            const it = items[i];
            if (it && (it.stub || !it.transcodings || !it.transcodings.length) && /^\d+$/.test(String(it.id))) {
                needIds.push(String(it.id));
                idxById[String(it.id)] = i;
            }
        }
        if (!needIds.length) return;
        try {
            const resp = await scApiGet('/tracks?ids=' + needIds.join(','));
            const arr = Array.isArray(resp) ? resp : ((resp && Array.isArray(resp.collection)) ? resp.collection : []);
            for (let i = 0; i < arr.length; i++) {
                const nt = normalizeTrackObj(arr[i]);
                if (!nt) continue;
                const idx = idxById[String(nt.id)];
                if (typeof idx === 'number' && idx < items.length) {
                    items[idx] = nt;
                }
            }
        } catch (_) {}
    }

    let shuffleBuildSeq = 0;
    const smartShuffle = {
        enabled: false,
        queue: [],
        idx: -1,
        lastPath: '',
        buildQueue: async function () {
            const mySeq = ++shuffleBuildSeq;
            this.lastPath = location.pathname || '';
            const byId = Object.create(null);
            const pool = [];
            const addNode = function (n) {
                if (!n || typeof n !== 'object') return;
                if (n.track && typeof n.track === 'object') n = n.track;
                if (n.origin && typeof n.origin === 'object') n = n.origin;
                if (n.id && !n.title && (!n.media || !n.media.transcodings)) {
                    const idStr = String(n.id);
                    if (!byId[idStr]) { byId[idStr] = true; pool.push(makeTrackStubCs(idStr)); }
                    return;
                }
                const nt = normalizeTrackObj(n);
                if (nt && !nt.blocked && !byId[nt.id]) {
                    if ((nt.transcodings && nt.transcodings.length) || /^\d+$/.test(nt.id)) {
                        byId[nt.id] = true;
                        pool.push(nt);
                    }
                }
            };
            const walk = function (node, dp) {
                if (!node || typeof node !== 'object' || dp > 4) return;
                if (Array.isArray(node)) {
                    for (let i = 0; i < node.length; i++) walk(node[i], dp + 1);
                    return;
                }
                if (Array.isArray(node.tracks)) {
                    for (let i = 0; i < node.tracks.length; i++) addNode(node.tracks[i]);
                }
                if (node.kind === 'track' || (node.title && node.media)) addNode(node);
                if (node.track) walk(node.track, dp + 1);
                if (Array.isArray(node.collection)) walk(node.collection, dp + 1);
            };

            const cid = await ensureClientId();
            const path = location.pathname || '';
            if (cid) {
                try {
                    if (/\/sets\//i.test(path)) {
                        const cleanUrl = location.origin + path.replace(/\/+$/, '');
                        const d = await scApiGet('/resolve?url=' + encodeURIComponent(cleanUrl));
                        walk(d, 0);
                    } else if (/^\/you\/likes\b/i.test(path)) {
                        let nextUrl = '/me/likes/tracks?limit=200&linked_partitioning=1';
                        let hops = 0;
                        while (nextUrl && hops < 6 && pool.length < 1000) {
                            hops++;
                            const d = await scApiGet(nextUrl);
                            walk(d, 0);
                            nextUrl = d && d.next_href ? d.next_href : '';
                        }
                    } else if (/\/likes\b/i.test(path)) {
                        const uPath = location.origin + path.replace(/\/likes.*$/i, '');
                        const u = await scApiGet('/resolve?url=' + encodeURIComponent(uPath));
                        if (u && u.id) {
                            let nextUrl = '/users/' + u.id + '/likes?limit=200&linked_partitioning=1';
                            let hops = 0;
                            while (nextUrl && hops < 6 && pool.length < 1000) {
                                hops++;
                                const d = await scApiGet(nextUrl);
                                walk(d, 0);
                                nextUrl = d && d.next_href ? d.next_href : '';
                            }
                        }
                    } else if (path.indexOf('/feed') !== -1 || path.indexOf('/stream') !== -1) {
                        let nextUrl = '/stream?limit=100&linked_partitioning=1';
                        let hops = 0;
                        while (nextUrl && hops < 5 && pool.length < 500) {
                            hops++;
                            const d = await scApiGet(nextUrl);
                            walk(d, 0);
                            nextUrl = d && d.next_href ? d.next_href : '';
                        }
                    } else if (/^\/[^/]+(?:\/(tracks|popular-tracks))?\/?$/i.test(path) && !/^\/(?:search|charts|you|settings|upload|notifications|messages|discover)\b/i.test(path)) {
                        const resObj = await scApiGet('/resolve?url=' + encodeURIComponent(location.origin + path.replace(/\/+$/, '')));
                        walk(resObj, 0);
                        if (resObj && resObj.kind === 'user' && resObj.id) {
                            let nextUrl = '/users/' + resObj.id + '/tracks?limit=200&linked_partitioning=1';
                            let hops = 0;
                            while (nextUrl && hops < 5 && pool.length < 1000) {
                                hops++;
                                const d = await scApiGet(nextUrl);
                                walk(d, 0);
                                nextUrl = d && d.next_href ? d.next_href : '';
                            }
                        }
                    } else if (sniffStore.lastPlaylistUrl) {
                        let nextUrl = sniffStore.lastPlaylistUrl;
                        let hops = 0;
                        while (nextUrl && pool.length < 600 && hops < 6) {
                            hops++;
                            const d = await scApiGet(nextUrl);
                            walk(d, 0);
                            nextUrl = d && d.next_href ? d.next_href : '';
                        }
                    }
                } catch (_) {}
            }

            if (pool.length < 15) {
                for (let i = 0; i < sniffStore.tracks.length && pool.length < 400; i++) {
                    const st = sniffStore.tracks[i];
                    if (st && !st.blocked && !byId[st.id]) { byId[st.id] = true; pool.push(st); }
                }
            }
            if (pool.length === 0) {
                const domCards = document.querySelectorAll('.soundList__item, .trackList__item, .compactTrackListItem, .playableTile');
                for (let i = 0; i < domCards.length && pool.length < 300; i++) {
                    const c = domCards[i];
                    const aTitle = c.querySelector('.soundTitle__title, .trackItem__trackTitle, .compactTrackListItem__trackTitle, .playableTile__mainHeading');
                    const aArtist = c.querySelector('.soundTitle__username, .trackItem__username, .compactTrackListItem__userName, .playableTile__usernameHeading');
                    if (aTitle && aTitle.textContent) {
                        pool.push({
                            id: aTitle.getAttribute('href') || aTitle.textContent.trim(),
                            title: aTitle.textContent.trim(),
                            artist: aArtist ? aArtist.textContent.trim() : 'SoundCloud',
                            artwork: '',
                            duration: 0,
                            permalink: aTitle.href || '',
                            domCard: c,
                            transcodings: []
                        });
                    }
                }
            }

            const ordered = antiRepeatShuffle(pool.slice(0, 1000));
            await hydrateStubSliceCs(ordered, 0, 50);
            const firstSlice = ordered.slice(0, 50).filter(function (t) { return t && !t.blocked; });
            spaceArtistsCs(firstSlice);
            this.queue = firstSlice.concat(ordered.slice(50));
            this.idx = -1;
            engineState.queue = this.queue.slice(0, 40).map(function (t) {
                return { id: t.id, title: t.title, artist: t.artist, artwork: t.artwork, duration: t.duration };
            });
            engineState.queueCount = this.queue.length;
            syncShuffleBadge();
            if (this.queue.length > 50) {
                const selfRef = this;
                (async function () {
                    for (let off = 50; off < selfRef.queue.length; off += 50) {
                        if (mySeq !== shuffleBuildSeq || !selfRef.enabled) return;
                        await new Promise(function (r) { setTimeout(r, 200); });
                        if (mySeq !== shuffleBuildSeq || !selfRef.enabled) return;
                        await hydrateStubSliceCs(selfRef.queue, off, 50);
                        syncShuffleBadge();
                    }
                })();
            }
            return this.queue;
        },
        toggle: async function (force) {
            this.enabled = typeof force === 'boolean' ? force : !this.enabled;
            engineState.shuffleOn = this.enabled;
            if (this.enabled) {
                await this.buildQueue();
            } else {
                this.queue = [];
                this.idx = -1;
                engineState.queue = [];
                engineState.queueCount = 0;
            }
            syncShuffleBadge();
            return this.enabled;
        },
        enable: function () { return this.toggle(true); },
        disable: function () { return this.toggle(false); },
        isEnabled: function () { return !!this.enabled; },
        getQueue: function () { return this.queue.slice(); },
        playAt: async function (index) {
            if (!this.queue.length) await this.buildQueue();
            if (!this.queue.length) return false;
            this.idx = ((index % this.queue.length) + this.queue.length) % this.queue.length;
            const tr = this.queue[this.idx];
            markRecentShuffle(tr);
            if (tr.stub || (tr.transcodings && tr.transcodings.length)) {
                return await playEngineTrack(tr, 'shuffle');
            }
            if (tr.domCard) {
                const playBtn = tr.domCard.querySelector('.sc-button-play, .playButton');
                if (playBtn) { playBtn.click(); return true; }
            }
            return false;
        },
        next: async function () {
            if (!this.enabled) return false;
            const curPath = location.pathname || '';
            if (!this.queue.length || this.idx >= this.queue.length - 1 || (curPath !== this.lastPath && /\/(?:sets|likes|tracks)\b/i.test(curPath))) {
                await this.buildQueue();
            }
            if (!this.queue.length) return false;
            for (let tries = 0; tries < 6 && this.queue.length; tries++) {
                const ok = await this.playAt(this.idx + 1);
                if (ok) { syncShuffleBadge(); return true; }
            }
            return false;
        }
    };
    window.__scSmartShuffle = smartShuffle;

    let bypassNextHook = false;
    let bypassPrevHook = false;

    function clickNativeNext() {
        const b = document.querySelector('.skipControl__next, .playControls__next');
        if (!b) return false;
        bypassNextHook = true;
        try { b.click(); } finally { setTimeout(function () { bypassNextHook = false; }, 0); }
        return true;
    }

    function clickNativePrev() {
        const b = document.querySelector('.skipControl__previous, .playControls__prev');
        if (!b) return false;
        bypassPrevHook = true;
        try { b.click(); } finally { setTimeout(function () { bypassPrevHook = false; }, 0); }
        return true;
    }

    function syncShuffleBadge() {
        const pill = document.getElementById('aw-smart-shuffle-pill');
        if (pill) {
            pill.classList.toggle('on', !!smartShuffle.enabled);
            pill.textContent = smartShuffle.enabled ? ('Smart Shuffle (' + smartShuffle.queue.length + ')') : 'Smart Shuffle';
        }
    }

    function hookShuffleControls() {
        if (engineState.active) syncNativePlayerBar();
        const playBtn = document.querySelector('.playControls__play, .playControl');
        if (playBtn && !playBtn.__awPlayHooked) {
            playBtn.__awPlayHooked = true;
            playBtn.addEventListener('click', function (ev) {
                if (bypassPlayHook || !engineState.active) return;
                ev.preventDefault();
                ev.stopImmediatePropagation();
                const a = ensureEngineAudio();
                if (a.paused) a.play(); else a.pause();
                syncNativePlayerBar();
            }, true);
        }
        const tlWrap = document.querySelector('.playbackTimeline__progressWrapper');
        if (tlWrap && !tlWrap.__awSeekHooked) {
            tlWrap.__awSeekHooked = true;
            tlWrap.addEventListener('click', function (ev) {
                if (!engineState.active || !(engineState.duration > 0)) return;
                const rect = tlWrap.getBoundingClientRect();
                if (!rect || rect.width <= 0) return;
                ev.preventDefault();
                ev.stopImmediatePropagation();
                const frac = Math.max(0, Math.min(0.999, (ev.clientX - rect.left) / rect.width));
                const a = ensureEngineAudio();
                a.currentTime = frac * engineState.duration;
                engineState.currentTime = a.currentTime;
                syncNativePlayerBar();
            }, true);
        }
        const oldPill = document.getElementById('aw-smart-shuffle-pill');
        if (oldPill) oldPill.remove();
        const volBox = document.querySelector('.volume');
        if (volBox && !volBox.__awVolObs) {
            try {
                const obs = new MutationObserver(function () {
                    if (isSyncingToNative || pendingNativeVolSync) return;
                    syncFromNative();
                });
                obs.observe(volBox, {
                    attributes: true,
                    attributeFilter: ['aria-valuenow', 'class'],
                    subtree: true
                });
                volBox.__awVolObs = obs;
            } catch (_) {}
            if (!volBox.__awVolHoverHooked) {
                volBox.__awVolHoverHooked = true;
                ['mouseenter', 'pointerenter'].forEach(function (evName) {
                    volBox.addEventListener(evName, flushPendingNativeVolSync);
                });
            }
        }
        const nextBtn = document.querySelector('.skipControl__next');
        if (nextBtn && !nextBtn.__awNextHooked) {
            nextBtn.__awNextHooked = true;
            nextBtn.addEventListener('click', function (ev) {
                if (bypassNextHook) return;
                if (engineState.active && engineState.mode === 'wave') {
                    ev.preventDefault();
                    ev.stopPropagation();
                    waveNext().then(function (ok) {
                        if (!ok) {
                            stopEngineAudio();
                            clickNativeNext();
                        }
                    });
                    return;
                }
                if (smartShuffle.enabled && smartShuffle.queue.length > 0) {
                    ev.preventDefault();
                    ev.stopPropagation();
                    smartShuffle.next().then(function (ok) {
                        if (!ok) {
                            stopEngineAudio();
                            clickNativeNext();
                        }
                    });
                }
            }, true);
        }
        const prevBtn = document.querySelector('.skipControl__previous');
        if (prevBtn && !prevBtn.__awPrevHooked) {
            prevBtn.__awPrevHooked = true;
            prevBtn.addEventListener('click', function (ev) {
                if (bypassPrevHook) return;
                if (engineState.active && engineState.mode === 'wave') {
                    ev.preventDefault();
                    ev.stopPropagation();
                    wavePrev().then(function (ok) {
                        if (!ok) {
                            stopEngineAudio();
                            clickNativePrev();
                        }
                    });
                }
            }, true);
        }
    }

    // -------------------------------------------------------------------------
    // Geo-Block Card Unlocker
    // -------------------------------------------------------------------------
    let unblockReqSeq = 1;
    const pendingUnblocks = Object.create(null);

    window.__scRegionStatus = function (res) {
        if (!res || typeof res !== 'object') return;
        engineState.regionOk = !!res.unrestricted;
        engineState.regionNode = res.country ? (res.country + (res.unrestricted ? ' (Unlocked)' : ' (Locked)')) : '';
        try {
            window.dispatchEvent(new CustomEvent('aurawave-region-status', { detail: res }));
        } catch (_) {}
    };

    window.__scUnblockResult = async function (res) {
        if (!res || typeof res !== 'object') return;
        const req = pendingUnblocks[res.requestId];
        if (req) delete pendingUnblocks[res.requestId];
        let played = false;
        if (res.found && res.transcodingUrl) {
            const rd = Number(res.duration) || 0;
            const durSec = rd > 10000 ? (rd / 1000) : rd;
            played = await playEngineTrack({
                id: 'unblock-' + (res.requestId || Date.now()),
                title: res.title || (req && req.title) || 'Unblocked Track',
                artist: res.artist || (req && req.artist) || 'SoundCloud',
                artwork: res.artwork || '',
                duration: durSec,
                permalink: res.permalink || '',
                directUrl: res.transcodingUrl,
                transcodingUrl: res.transcodingUrl
            }, 'unblock');
        }
        if (!played && req && req.title) {
            const cid = await ensureClientId();
            if (cid) {
                try {
                    const q = encodeURIComponent(((req.artist || '') + ' ' + req.title).trim());
                    const d = await scApiGet('/search/tracks?q=' + q + '&limit=12');
                    const items = (d && d.collection) || [];
                    for (let i = 0; i < items.length; i++) {
                        const nt = normalizeTrackObj(items[i]);
                        if (nt && !nt.blocked && nt.transcodings && nt.transcodings.length) {
                            played = await playEngineTrack(nt, 'unblock');
                            if (played) break;
                        }
                    }
                } catch (_) {}
            }
        }
        if (req && req.btn) {
            req.btn.classList.remove('busy');
            if (played) {
                req.btn.textContent = '▶ Играет (Все регионы)';
            } else {
                req.btn.textContent = '⚠ Зеркало не найдено';
                setTimeout(function () { if (req.btn) req.btn.textContent = '▶ Слушать (Все регионы)'; }, 2600);
            }
        }
    };

    function extractCardTrackMeta(card) {
        let title = '';
        let artist = '';
        const root = (card && card.querySelector) ? card : document;
        const tEl = root.querySelector('.soundTitle__title, .trackItem__trackTitle, .compactTrackListItem__trackTitle, .playableTile__mainHeading, h1, h2');
        const aEl = root.querySelector('.soundTitle__username, .trackItem__username, .compactTrackListItem__userName, .playableTile__usernameHeading');
        if (tEl) title = (tEl.textContent || '').trim();
        if (aEl) artist = (aEl.textContent || '').trim();
        if (!title) {
            const h1 = document.querySelector('.fullHero__title h1, .soundTitle__title span, h1');
            const hA = document.querySelector('.fullHero__username a, .soundTitle__username');
            if (h1) title = (h1.textContent || '').trim();
            if (hA && !artist) artist = (hA.textContent || '').trim();
        }
        if (!title) {
            const meta = sniffStore.blockedMap[location.href];
            if (meta) { title = meta.title; artist = meta.artist; }
        }
        if (!title && lastGeoblockTrackId) {
            const bm = sniffStore.blockedMap[lastGeoblockTrackId];
            if (bm) { title = bm.title; artist = bm.artist; }
        }
        if (!title && document.title) {
            const cleaned = document.title.replace(/\s*\|\s*Listen online.*$/i, '').replace(/\s*by\s+/i, ' - ').trim();
            if (cleaned && !/soundcloud/i.test(cleaned)) title = cleaned;
        }
        if (!title && location.pathname) {
            const parts = location.pathname.split('/').filter(Boolean);
            if (parts.length >= 2) {
                if (!artist) artist = decodeURIComponent(parts[0]).replace(/[-_]+/g, ' ');
                title = decodeURIComponent(parts[1]).replace(/[-_]+/g, ' ');
            }
        }
        return { title: title, artist: artist };
    }

    function ensurePageUnlockFab(show, meta) {
        let fab = document.getElementById('aw-page-unlock-fab');
        if (!show) {
            if (fab) fab.classList.remove('on');
            return;
        }
        if (!fab) {
            fab = document.createElement('button');
            fab.id = 'aw-page-unlock-fab';
            fab.type = 'button';
            fab.textContent = '🌐 Слушать трек из другого региона';
            (document.body || document.documentElement).appendChild(fab);
        }
        fab.classList.add('on');
        fab.onclick = function (ev) {
            ev.preventDefault();
            ev.stopPropagation();
            triggerGeoUnlockRequest(meta || extractCardTrackMeta(document), fab);
        };
    }

    function triggerGeoUnlockRequest(meta, btn) {
        const rid = unblockReqSeq++;
        pendingUnblocks[rid] = { artist: meta.artist, title: meta.title, btn: btn };
        if (btn) {
            btn.classList.add('busy');
            btn.textContent = '⟳ Поиск потока и прокси...';
        }
        ensureClientId().then(function (cid) {
            sendMsg({ type: 'autoUnlockRegion' });
            sendMsg({
                type: 'searchUnblockedTrack',
                requestId: rid,
                id: rid,
                artist: meta.artist || '',
                title: meta.title || '',
                clientId: cid || ''
            });
        });
    }

    function scanGeoBlockedCards() {
        const candidates = document.querySelectorAll('.soundList__item, .sound__body, .trackItem, .playableTile, .listenEngagement, .fullHero, .sc-geoblock, .sound__unavailable, .blockedTrackMessage');
        let anyBlockedOnPage = !!lastGeoblockTrackId;
        let firstBlockedMeta = null;
        for (let i = 0; i < candidates.length; i++) {
            const el = candidates[i];
            const txt = (el.textContent || '');
            const hasGeoCls = el.classList.contains('sc-geoblock') || el.classList.contains('sound__unavailable') || el.classList.contains('blockedTrackMessage') || !!el.querySelector('.sc-geoblock, .sound__unavailable, .trackItem__unavailable, .blockedTrackMessage, .playButton.disabled, .sc-button-play.sc-button-disabled');
            const isGeoText = /not available in|недоступен в вашей стране|unavailable in your country|not available in russian|blocked in your country|geo.?block|track is not available/i.test(txt);
            const hostCard = el.closest('.soundList__item, .trackItem, .playableTile, .sound__body, .fullHero') || el;
            const meta = extractCardTrackMeta(hostCard);
            const matchedApi = !!(meta.title && sniffStore.blockedMap[meta.title.toLowerCase()]);
            if (!hasGeoCls && !isGeoText && !matchedApi) continue;
            anyBlockedOnPage = true;
            if (!firstBlockedMeta && meta.title) firstBlockedMeta = meta;
            if (el.getAttribute('data-aw-unblocked') === '1' || hostCard.querySelector('.aw-unblock-btn')) {
                el.setAttribute('data-aw-unblocked', '1');
                continue;
            }
            el.setAttribute('data-aw-unblocked', '1');
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'aw-unblock-btn';
            btn.textContent = '▶ Слушать (Все регионы)';
            btn.onclick = function (ev) {
                ev.preventDefault();
                ev.stopPropagation();
                triggerGeoUnlockRequest(extractCardTrackMeta(hostCard), btn);
            };
            const targetSlot = hostCard.querySelector('.sound__waveform, .soundTitle__titleContainer, .playableTile__description, .blockedTrackMessage') || hostCard;
            targetSlot.classList.add('aw-unlock-wrap');
            targetSlot.appendChild(btn);
        }
        ensurePageUnlockFab(anyBlockedOnPage, firstBlockedMeta);
    }

    if (!window.__awGeoClickCapture) {
        window.__awGeoClickCapture = true;
        document.addEventListener('click', function (ev) {
            const tgt = ev.target;
            if (!tgt || !tgt.closest) return;
            const ub = tgt.closest('.aw-unblock-btn');
            if (ub) {
                ev.preventDefault();
                ev.stopImmediatePropagation();
                const card = ub.closest('.soundList__item, .trackItem, .playableTile, .sound__body, .fullHero, .listenEngagement') || document;
                triggerGeoUnlockRequest(extractCardTrackMeta(card), ub);
                return;
            }
            const dis = tgt.closest('.playButton.disabled, .sc-button-play.sc-button-disabled, .blockedTrackMessage');
            if (dis) {
                ev.preventDefault();
                ev.stopImmediatePropagation();
                const card = dis.closest('.soundList__item, .trackItem, .playableTile, .sound__body, .fullHero, .listenEngagement') || document;
                const btn = card.querySelector('.aw-unblock-btn') || document.getElementById('aw-page-unlock-fab');
                triggerGeoUnlockRequest(extractCardTrackMeta(card), btn);
            }
        }, true);
    }

    // -------------------------------------------------------------------------
    // 'Моя волна' (Yandex Music Style, window.__scOpenMyWave)
    // -------------------------------------------------------------------------
    let waveOrbRaf = 0;
    let waveOrbPhase = 0;
    const WAVE_MOODS = ['Любое', 'Бодрое', 'Весёлое', 'Спокойное', 'Грустное'];
    const WAVE_CHARS = ['Любимое', 'Незнакомое', 'Популярное', 'Новое'];
    const WAVE_LANGS = ['Любой', 'Русский', 'Иностранный'];
    const WAVE_ACTS = ['Любое', 'Для тренировок', 'В дороге', 'Для работы', 'Ночь', 'Вечеринка'];

    function buildWaveSearchTags() {
        const parts = [];
        const m = engineState.waveMood;
        if (m === 'Бодрое') parts.push('energetic phonk electronic');
        else if (m === 'Весёлое') parts.push('dance pop upbeat');
        else if (m === 'Спокойное') parts.push('chill lofi ambient');
        else if (m === 'Грустное') parts.push('sad indie acoustic');
        const c = engineState.waveChar;
        if (c === 'Новое') parts.push('2025 2026 remix');
        else if (c === 'Популярное') parts.push('top hits');
        const l = engineState.waveLang;
        if (l === 'Русский') parts.push('русский рэп поп');
        else if (l === 'Иностранный') parts.push('english hiphop electronic');
        const a = engineState.waveAct;
        if (a === 'Для тренировок') parts.push('workout gym bass');
        else if (a === 'В дороге') parts.push('night drive synthwave');
        else if (a === 'Для работы') parts.push('focus instrumental');
        else if (a === 'Ночь') parts.push('night chill dark');
        else if (a === 'Вечеринка') parts.push('party club house');
        return parts.join(' ').trim();
    }

    async function fetchWaveFeed() {
        if (waveBusy) return;
        waveBusy = true;
        syncWaveModalUi('Поиск треков для Моей волны...');
        const cid = await ensureClientId();
        const tok = sniffStore.oauthToken || getOAuthFromCookie();
        const collected = [];
        const headers = {};
        if (tok) headers['Authorization'] = 'OAuth ' + tok;

        async function pullEndpoint(url) {
            try {
                const res = await fetch(url, { headers: headers, credentials: 'include' });
                if (!res || !res.ok) return;
                const js = await res.json();
                sniffApiMeta(url, js);
                const list = (js && Array.isArray(js.collection)) ? js.collection : [];
                for (let i = 0; i < list.length; i++) {
                    const norm = normalizeTrackObj(list[i]);
                    if (norm && !norm.blocked && norm.transcodings.length && !waveDislikedIds[norm.id] && !waveDislikedArtists[(norm.artist || '').toLowerCase()]) {
                        collected.push(norm);
                    }
                }
            } catch (_) {}
        }

        if (cid) {
            const qStr = buildWaveSearchTags();
            const jobs = [];
            if (tok && engineState.waveChar === 'Любимое') {
                jobs.push(pullEndpoint('https://api-v2.soundcloud.com/me/likes/tracks?limit=50&client_id=' + encodeURIComponent(cid)));
                jobs.push(pullEndpoint('https://api-v2.soundcloud.com/me/play-history/tracks?limit=30&client_id=' + encodeURIComponent(cid)));
            }
            if (qStr) {
                jobs.push(pullEndpoint('https://api-v2.soundcloud.com/search/tracks?q=' + encodeURIComponent(qStr) + '&limit=40&client_id=' + encodeURIComponent(cid)));
            } else {
                jobs.push(pullEndpoint('https://api-v2.soundcloud.com/search/tracks?q=' + encodeURIComponent('electronic indie hiphop phonk') + '&limit=30&client_id=' + encodeURIComponent(cid)));
            }
            let seedId = '';
            if (sniffStore.tracks.length) {
                const pick = sniffStore.tracks[Math.floor(Math.random() * sniffStore.tracks.length)];
                if (pick && pick.numId) seedId = String(pick.numId);
            }
            if (!seedId) {
                try {
                    const tEl = document.querySelector('.playbackSoundBadge__titleLink');
                    const hr = tEl && tEl.getAttribute('href') ? tEl.getAttribute('href') : '';
                    if (hr) {
                        const rUrl = new URL(hr, location.origin).href.split('?')[0];
                        const rObj = await scApiGet('/resolve?url=' + encodeURIComponent(rUrl));
                        if (rObj && rObj.id) seedId = String(rObj.id);
                    }
                } catch (_) {}
            }
            if (seedId) {
                jobs.push(pullEndpoint('https://api-v2.soundcloud.com/tracks/' + seedId + '/related?limit=30&client_id=' + encodeURIComponent(cid)));
            }
            const kind = engineState.waveChar === 'Новое' ? 'trending' : 'top';
            jobs.push(pullEndpoint('https://api-v2.soundcloud.com/charts?kind=' + kind + '&genre=soundcloud%3Agenres%3Aall-music&limit=40&client_id=' + encodeURIComponent(cid)));
            await Promise.all(jobs);
        }

        if (collected.length < 15) {
            for (let i = 0; i < sniffStore.tracks.length; i++) {
                const t = sniffStore.tracks[i];
                if (!waveDislikedIds[t.id] && !waveDislikedArtists[(t.artist || '').toLowerCase()]) {
                    collected.push(t);
                }
            }
        }
        waveQueue = antiRepeatShuffle(collected);
        waveIndex = -1;
        engineState.queue = waveQueue.slice(0, 40).map(function (t) {
            return { id: t.id, title: t.title, artist: t.artist, artwork: t.artwork, duration: t.duration };
        });
        engineState.queueCount = waveQueue.length;
        waveBusy = false;
        syncWaveModalUi(waveQueue.length ? ('В потоке треков: ' + waveQueue.length) : (cid ? 'Поток пуст — проверьте подключение' : 'Включите любой трек в SoundCloud для запуска волны'));
    }

    async function waveNext() {
        syncWaveModalUi('Загрузка потока...');
        if (!waveQueue.length || waveIndex >= waveQueue.length - 1) {
            await fetchWaveFeed();
        }
        if (!waveQueue.length) return false;
        for (let tries = 0; tries < 8 && waveIndex < waveQueue.length - 1; tries++) {
            waveIndex++;
            const tr = waveQueue[waveIndex];
            waveHistory.push(tr);
            if (waveHistory.length > 50) waveHistory.shift();
            markRecentShuffle(tr);
            const ok = await playEngineTrack(tr, 'wave');
            if (ok) {
                syncWaveModalUi('Играет Моя волна · Осталось: ' + Math.max(0, waveQueue.length - waveIndex - 1));
                return true;
            }
        }
        syncWaveModalUi('Поток пуст — нажмите ⏭ или проверьте сеть');
        return false;
    }

    async function wavePrev() {
        if (waveHistory.length >= 2) {
            waveHistory.pop();
            const prev = waveHistory[waveHistory.length - 1];
            return await playEngineTrack(prev, 'wave');
        }
        if (engineAudio) {
            try { engineAudio.currentTime = 0; } catch (_) {}
        }
        return false;
    }

    function waveToggleLike() {
        const cur = waveHistory.length ? waveHistory[waveHistory.length - 1] : null;
        const id = cur ? cur.id : (engineState.artist + '|' + engineState.title);
        if (!id) return;
        waveLikes[id] = !waveLikes[id];
        engineState.liked = !!waveLikes[id];
        try { localStorage.setItem('aw_wave_likes', JSON.stringify(waveLikes)); } catch (_) {}
        syncWaveModalUi();
    }

    function waveDislikeAndSkip() {
        const cur = waveHistory.length ? waveHistory[waveHistory.length - 1] : null;
        if (cur) {
            waveDislikedIds[cur.id] = true;
            if (cur.artist) waveDislikedArtists[cur.artist.toLowerCase()] = true;
        }
        waveNext();
    }

    function renderWaveOrbFrame() {
        const modal = document.getElementById('aw-wave-modal');
        if (!modal || !modal.classList.contains('on')) {
            waveOrbRaf = 0;
            return;
        }
        const canvas = document.getElementById('aw-wave-orb');
        if (canvas) {
            const ctx = canvas.getContext('2d');
            const w = canvas.width, h = canvas.height;
            const cx = w / 2, cy = h / 2;
            ctx.clearRect(0, 0, w, h);
            const speed = (engineState.active && engineState.playing) ? 0.045 : 0.014;
            waveOrbPhase += speed;
            let baseRgb = getComputedStyle(document.documentElement).getPropertyValue('--sc-accent-rgb').trim() || '168, 85, 247';
            const moodMap = {
                'Бодрое': '255, 102, 42',
                'Весёлое': '250, 204, 21',
                'Спокойное': '34, 211, 238',
                'Грустное': '99, 102, 241'
            };
            if (moodMap[engineState.waveMood]) baseRgb = moodMap[engineState.waveMood];
            for (let layer = 0; layer < 4; layer++) {
                ctx.beginPath();
                const baseR = 54 + layer * 10;
                const amp = (engineState.active && engineState.playing) ? (6 + layer * 2.2) : (2.5 + layer);
                for (let deg = 0; deg <= 360; deg += 6) {
                    const rad = (deg * Math.PI) / 180;
                    const wave = Math.sin(rad * (3 + layer) + waveOrbPhase * (layer % 2 === 0 ? 1 : -1.3) + layer) * amp;
                    const r = baseR + wave;
                    const x = cx + Math.cos(rad) * r;
                    const y = cy + Math.sin(rad) * r;
                    if (deg === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
                }
                ctx.closePath();
                const alpha = 0.24 - layer * 0.04;
                ctx.fillStyle = 'rgba(' + baseRgb + ',' + alpha.toFixed(2) + ')';
                ctx.fill();
                ctx.lineWidth = 1.6;
                ctx.strokeStyle = 'rgba(' + baseRgb + ',' + (0.68 - layer * 0.12).toFixed(2) + ')';
                ctx.stroke();
            }
        }
        waveOrbRaf = requestAnimationFrame(renderWaveOrbFrame);
    }

    function syncWaveModalUi(statusText) {
        const modal = document.getElementById('aw-wave-modal');
        if (!modal) return;
        const orbBtn = document.getElementById('aw-wave-orb-btn');
        const tt = document.getElementById('aw-wave-tt');
        const ar = document.getElementById('aw-wave-ar');
        const art = document.getElementById('aw-wave-art');
        const likeBtn = document.getElementById('aw-wave-like');
        const stat = document.getElementById('aw-wave-stat');
        if (orbBtn) orbBtn.textContent = (engineState.active && engineState.mode === 'wave' && engineState.playing) ? '❚❚' : '▶';
        if (tt) tt.textContent = (engineState.active && engineState.title) ? engineState.title : 'Нажмите ▶ чтобы запустить Мою волну';
        if (ar) ar.textContent = (engineState.active && engineState.artist) ? (engineState.artist + ' · ' + engineState.waveMood + ' · ' + engineState.waveAct) : 'Персональное бесконечное радио SoundCloud';
        if (art) art.style.backgroundImage = engineState.artwork ? ('url(\'' + engineState.artwork.replace(/'/g, '%27') + '\')') : 'none';
        if (likeBtn) {
            likeBtn.classList.toggle('liked', !!engineState.liked);
            likeBtn.textContent = engineState.liked ? '♥ Нравится' : '♡ Нравится';
        }
        if (stat && statusText) stat.textContent = statusText;
    }

    function buildWaveModal() {
        let modal = document.getElementById('aw-wave-modal');
        if (modal) return modal;
        modal = document.createElement('div');
        modal.id = 'aw-wave-modal';
        modal.innerHTML =
            '<div class=\'aw-wave-box\'>' +
            '  <div class=\'aw-wave-head\'>' +
            '    <div class=\'aw-wave-title\'><span>Моя волна</span><span class=\'aw-wave-badge\'>Yandex Pulse AI</span></div>' +
            '    <button id=\'aw-wave-close\' class=\'aw-wave-btn\' type=\'button\'>✕ Закрыть</button>' +
            '  </div>' +
            '  <div class=\'aw-wave-hero\'>' +
            '    <div class=\'aw-wave-orb-wrap\'>' +
            '      <canvas id=\'aw-wave-orb\' width=\'190\' height=\'190\'></canvas>' +
            '      <button id=\'aw-wave-orb-btn\' class=\'aw-wave-orb-btn\' type=\'button\'>▶</button>' +
            '    </div>' +
            '    <div class=\'aw-wave-now\'>' +
            '      <div class=\'aw-wave-track-row\'>' +
            '        <div id=\'aw-wave-art\' class=\'aw-wave-art\'></div>' +
            '        <div class=\'aw-wave-meta\'>' +
            '          <div id=\'aw-wave-tt\' class=\'aw-wave-tt\'>Моя волна</div>' +
            '          <div id=\'aw-wave-ar\' class=\'aw-wave-ar\'>Настройте настроение и нажмите ▶</div>' +
            '        </div>' +
            '      </div>' +
            '      <div class=\'aw-wave-actions\'>' +
            '        <button id=\'aw-wave-like\' class=\'aw-wave-btn\' type=\'button\'>♡ Нравится</button>' +
            '        <button id=\'aw-wave-dislike\' class=\'aw-wave-btn\' type=\'button\'>✕ Не моё</button>' +
            '        <button id=\'aw-wave-next\' class=\'aw-wave-btn pri\' type=\'button\'>⏭ Дальше</button>' +
            '        <button id=\'aw-wave-lyrics\' class=\'aw-wave-btn\' type=\'button\'>♪ Текст песни</button>' +
            '        <button id=\'aw-wave-stop\' class=\'aw-wave-btn\' type=\'button\'>⏹ Стоп</button>' +
            '      </div>' +
            '      <div id=\'aw-wave-stat\' class=\'aw-wave-stat\'>Готово к запуску</div>' +
            '    </div>' +
            '  </div>' +
            '  <div id=\'aw-wave-filters\' class=\'aw-wave-filters\'></div>' +
            '</div>';
        (document.body || document.documentElement).appendChild(modal);

        const rows = [
            { label: 'Настроение', key: 'waveMood', items: WAVE_MOODS },
            { label: 'Характер', key: 'waveChar', items: WAVE_CHARS },
            { label: 'Язык', key: 'waveLang', items: WAVE_LANGS },
            { label: 'Занятие', key: 'waveAct', items: WAVE_ACTS }
        ];
        const fWrap = document.getElementById('aw-wave-filters');
        rows.forEach(function (r) {
            const row = document.createElement('div');
            row.className = 'aw-wave-frow';
            const lbl = document.createElement('span');
            lbl.className = 'aw-wave-flbl';
            lbl.textContent = r.label;
            row.appendChild(lbl);
            r.items.forEach(function (val) {
                const chip = document.createElement('button');
                chip.type = 'button';
                chip.className = 'aw-wave-chip' + (engineState[r.key] === val ? ' on' : '');
                chip.textContent = val;
                chip.onclick = function () {
                    engineState[r.key] = val;
                    const sibs = row.querySelectorAll('.aw-wave-chip');
                    for (let i = 0; i < sibs.length; i++) sibs[i].classList.remove('on');
                    chip.classList.add('on');
                    waveQueue = [];
                    fetchWaveFeed().then(function () {
                        if (engineState.active && engineState.mode === 'wave') waveNext();
                    });
                };
                row.appendChild(chip);
            });
            fWrap.appendChild(row);
        });

        modal.onclick = function (ev) {
            if (ev.target === modal) modal.classList.remove('on');
        };
        document.getElementById('aw-wave-close').onclick = function () { modal.classList.remove('on'); };
        document.getElementById('aw-wave-orb-btn').onclick = function () {
            if (engineState.active && engineState.mode === 'wave' && engineAudio) {
                if (engineAudio.paused) engineAudio.play(); else engineAudio.pause();
            } else {
                waveNext();
            }
        };
        document.getElementById('aw-wave-like').onclick = waveToggleLike;
        document.getElementById('aw-wave-dislike').onclick = waveDislikeAndSkip;
        document.getElementById('aw-wave-next').onclick = waveNext;
        document.getElementById('aw-wave-lyrics').onclick = function () {
            modal.classList.remove('on');
            if (typeof window.__scLyricsOpenPage === 'function') window.__scLyricsOpenPage(true);
        };
        document.getElementById('aw-wave-stop').onclick = function () {
            stopEngineAudio();
            modal.classList.remove('on');
            setTimeout(function () {
                const pb = document.querySelector('.playControls__play, .playControl');
                if (pb && !pb.classList.contains('playing')) pb.click();
                else {
                    const nxt = document.querySelector('.skipControl__next');
                    if (nxt) nxt.click();
                }
            }, 80);
        };
        return modal;
    }

    window.__scOpenMyWave = function () {
        const modal = buildWaveModal();
        modal.classList.add('on');
        syncWaveModalUi();
        if (!waveOrbRaf) waveOrbRaf = requestAnimationFrame(renderWaveOrbFrame);
        if (!waveQueue.length) {
            fetchWaveFeed().then(function () {
                if (!engineState.active) waveNext();
            });
        }
    };

    let lastQueueSnapshot = [];

    function getQueueList() {
        const out = [];
        const seen = {};
        const addItem = function (domEl, tr, src, idxHint) {
            const tt = ((tr && tr.title) || '').trim();
            if (!tt) return;
            const perm = (tr && tr.permalink) ? String(tr.permalink).split('?')[0] : '';
            const k = perm || (((tr && tr.artist) || '') + '|' + tt).toLowerCase();
            if (seen[k]) return;
            seen[k] = true;
            out.push({
                index: out.length,
                rawIndex: idxHint,
                id: (tr && tr.id) || k,
                title: tt,
                artist: ((tr && tr.artist) || 'SoundCloud').trim(),
                artwork: (tr && tr.artwork) || '',
                permalink: (tr && tr.permalink) || '',
                domEl: domEl || null,
                track: tr || null,
                source: src,
                active: !!(domEl && (domEl.classList.contains('m-active') || domEl.classList.contains('m-playing')))
            });
        };

        if (engineState.active && engineState.mode === 'wave' && waveQueue.length) {
            const wStart = Math.max(0, waveIndex + 1);
            for (let i = wStart; i < Math.min(waveQueue.length, wStart + 25); i++) {
                addItem(null, waveQueue[i], 'wave', i);
            }
        } else if (smartShuffle.enabled && smartShuffle.queue.length) {
            for (let i = 0; i < Math.min(smartShuffle.queue.length, 25); i++) {
                addItem(smartShuffle.queue[i].domCard || null, smartShuffle.queue[i], 'shuffle', i);
            }
        } else {
            const qRows = document.querySelectorAll('.queueItemView');
            for (let i = 0; i < qRows.length && out.length < 25; i++) {
                const row = qRows[i];
                const tEl = row.querySelector('.queueItemView__title, a[title], .queueItemView__trackTitle');
                const aEl = row.querySelector('.queueItemView__username, .queueItemView__artist');
                const tt = tEl ? (tEl.getAttribute('title') || tEl.textContent || '') : '';
                const ar = aEl ? (aEl.textContent || '') : 'SoundCloud';
                const hr = tEl && tEl.href ? tEl.href : '';
                addItem(row, { id: hr || tt, title: tt, artist: ar, permalink: hr }, 'queue', i);
            }
            const cards = document.querySelectorAll('.trackItem, .soundList__item, .compactTrackListItem, .playableTile, .trackList__item');
            for (let i = 0; i < cards.length && out.length < 25; i++) {
                const c = cards[i];
                const tEl = c.querySelector('.trackItem__trackTitle, .soundTitle__title, .compactTrackListItem__trackTitle, .playableTile__mainHeading');
                const aEl = c.querySelector('.trackItem__username, .soundTitle__username, .compactTrackListItem__userName, .playableTile__usernameHeading');
                if (!tEl) continue;
                const tt = tEl.getAttribute('title') || tEl.textContent || '';
                const ar = aEl ? (aEl.textContent || '') : 'SoundCloud';
                const hr = tEl.href || (tEl.closest('a') ? tEl.closest('a').href : '');
                addItem(c, { id: hr || tt, title: tt, artist: ar, permalink: hr }, 'page', i);
            }
            for (let i = 0; i < sniffStore.tracks.length && out.length < 25; i++) {
                const t = sniffStore.tracks[i];
                if (t && t.policy !== 'BLOCK') addItem(null, t, 'api', i);
            }
        }
        lastQueueSnapshot = out;
        return out.map(function (x) {
            return { index: x.index, id: x.id, title: x.title, artist: x.artist, artwork: x.artwork, permalink: x.permalink, source: x.source, active: x.active };
        });
    }

    async function playQueueItem(idx) {
        if (!lastQueueSnapshot.length) getQueueList();
        const item = lastQueueSnapshot[idx];
        if (!item) return false;
        if (item.source === 'shuffle' && typeof item.rawIndex === 'number') {
            return await smartShuffle.playAt(item.rawIndex);
        }
        if (item.domEl && item.domEl.isConnected) {
            stopEngineAudio();
            const btn = item.domEl.querySelector('.queueItemView__playButton, .sc-button-play, .playButton, .soundTitle__playButton');
            if (btn) { btn.click(); return true; }
            const lnk = item.domEl.querySelector('a[href]');
            if (lnk) { lnk.click(); return true; }
        }
        if (item.track) {
            const ok = await playEngineTrack(item.track, item.source === 'wave' ? 'wave' : 'shuffle');
            if (ok) {
                if (item.source === 'wave' && typeof item.rawIndex === 'number') {
                    waveIndex = item.rawIndex;
                    waveHistory.push(item.track);
                }
                return true;
            }
        }
        if (item.permalink) {
            try {
                const pth = new URL(item.permalink, location.origin).pathname;
                const links = document.querySelectorAll('a[href]');
                for (let i = 0; i < links.length; i++) {
                    const a = links[i];
                    if (a.closest('#sc-lyr-page') || a.closest('#sc-lyr')) continue;
                    if ((a.getAttribute('href') || '').split('?')[0] === pth) {
                        const card = a.closest('.queueItemView, .trackItem, .soundList__item, .compactTrackListItem, .playableTile, .trackList__item');
                        const btn = card && card.querySelector('.queueItemView__playButton, .sc-button-play, .playButton');
                        if (btn) { stopEngineAudio(); btn.click(); return true; }
                    }
                }
            } catch (_) {}
            stopEngineAudio();
            location.href = item.permalink;
            setTimeout(function () {
                const hp = document.querySelector('.listenEngagement .sc-button-play, .fullHero .sc-button-play, .sc-button-play');
                if (hp && !hp.classList.contains('sc-button-pause')) hp.click();
            }, 1400);
            return true;
        }
        return false;
    }

    window.__scSmartEngine = {
        state: engineState,
        togglePlay: function () {
            if (engineState.active && engineAudio) {
                if (engineAudio.paused) {
                    window.__awUserPaused = false;
                    engineAudio.play();
                } else {
                    window.__awUserPaused = true;
                    engineAudio.pause();
                }
                return true;
            }
            return false;
        },
        next: function () {
            if (engineState.active && engineState.mode === 'wave') return waveNext();
            if (smartShuffle.enabled) return smartShuffle.next();
            return Promise.resolve(false);
        },
        prev: function () {
            if (engineState.active && engineState.mode === 'wave') return wavePrev();
            return Promise.resolve(false);
        },
        clickNativeNext: clickNativeNext,
        clickNativePrev: clickNativePrev,
        getQueueList: getQueueList,
        playQueueItem: playQueueItem,
        seekTo: function (sec) {
            if (engineState.active && engineAudio && isFinite(sec)) {
                try { engineAudio.currentTime = Math.max(0, sec); return true; } catch (_) {}
            }
            return false;
        },
        setRate: function (r) {
            const rate = Math.max(0.5, Math.min(2.0, Number(r) || 1.0));
            engineState.rate = rate;
            if (engineAudio) engineAudio.playbackRate = rate;
            const dom = document.querySelectorAll('audio, video');
            for (let i = 0; i < dom.length; i++) {
                try { dom[i].playbackRate = rate; } catch (_) {}
            }
            return rate;
        },
        getVolume: function () { return engineVolume; },
        setVolume: setMasterVolume,
        isMuted: function () { return !!engineMuted; },
        toggleMute: toggleMasterMute,
        syncFromNative: syncFromNative,
        toggleLike: waveToggleLike,
        playQueueTrack: playQueueItem,
        stop: stopEngineAudio
    };

    let lastSig = '';
    let lastSentPos = 0;
    let lastSentDur = 0;
    let lastSentPlaying = false;
    let lastSentAt = 0;
    function pushStateIfChanged(force) {
        if (!(window.__scEngineState && window.__scEngineState.active)) {
            const oldOv = document.getElementById('aw-native-art-ov');
            if (oldOv) oldOv.remove();
        }
        ensureStyle();
        scrubAdsFromDomAndAudio();
        hookShuffleControls();
        scanGeoBlockedCards();
        const st = getTrackState();
        try {
            if (navigator.mediaSession && st.title) {
                navigator.mediaSession.playbackState = st.playing ? 'playing' : 'paused';
            }
        } catch (_) {}
        const sig = [st.playing, st.title, st.artist, st.trackUrl, st.artworkUrl, st.pageUrl].join('|');
        const nowMs = Date.now();
        const pos = Number(st.positionSec) || 0;
        const dur = Number(st.durationSec) || 0;
        const durBecameValid = (dur > 1 && !(lastSentDur > 1)) || (dur > 1 && Math.abs(dur - lastSentDur) > 2);
        let seekJumped = false;
        if (st.playing && lastSentPlaying && sig === lastSig && lastSentAt > 0) {
            const expectedPos = lastSentPos + (nowMs - lastSentAt) / 1000;
            if (Math.abs(pos - expectedPos) > 2.5) seekJumped = true;
        }
        if (force || sig !== lastSig || durBecameValid || seekJumped) {
            lastSig = sig;
            lastSentPos = pos;
            lastSentDur = dur;
            lastSentPlaying = !!st.playing;
            lastSentAt = nowMs;
            sendMsg(st);
        }
    }

    window.__awGetWaveformForTrack = function (trackUrl, title) {
        try {
            const es = window.__scEngineState;
            const wmap = window.__awWaveMap || {};
            let url = (es && es.active && es.waveformUrl) ? es.waveformUrl : '';
            if (!url && trackUrl) {
                url = wmap[trackUrl] || '';
                if (!url) {
                    try { url = wmap[new URL(trackUrl, location.origin).pathname] || ''; } catch (_) {}
                }
            }
            if (!url && title) url = wmap[String(title).trim().toLowerCase()] || '';
            if (!url) return null;

            const cache = window.__awWaveCache = window.__awWaveCache || Object.create(null);
            if (Array.isArray(cache[url]) || (cache[url] && cache[url].length)) return cache[url];
            if (cache[url] === 'pending' || cache[url] === 'err') return null;

            cache[url] = 'pending';
            fetch(url).then(function (r) { return r.ok ? r.json() : null; }).then(function (js) {
                if (js && Array.isArray(js.samples) && js.samples.length) {
                    const maxH = Math.max(1, Number(js.height) || 140);
                    const arr = new Float32Array(js.samples.length);
                    for (let i = 0; i < js.samples.length; i++) {
                        arr[i] = Math.max(0.04, Math.min(1, Number(js.samples[i] || 0) / maxH));
                    }
                    cache[url] = arr;
                } else {
                    cache[url] = 'err';
                }
            }).catch(function () { cache[url] = 'err'; });
            return null;
        } catch (_) {
            return null;
        }
    };

    window.__scDesktop = {
        getTrackState: getTrackState,
        togglePlay: function () {
            if (window.__scSmartEngine && window.__scSmartEngine.togglePlay()) {
                setTimeout(function () { pushStateIfChanged(true); }, 120);
                return;
            }
            const btn = document.querySelector('.playControl');
            if (btn) {
                window.__awUserPaused = btn.classList.contains('playing');
                btn.click();
            }
            setTimeout(function () { pushStateIfChanged(true); }, 120);
        },
        next: function () {
            window.__awUserPaused = false;
            if (window.__scSmartEngine && window.__scSmartEngine.next()) {
                setTimeout(function () { pushStateIfChanged(true); }, 180);
                return;
            }
            const btn = document.querySelector('.skipControl__next');
            if (btn) btn.click();
            setTimeout(function () { pushStateIfChanged(true); }, 180);
        },
        prev: function () {
            window.__awUserPaused = false;
            if (window.__scSmartEngine && window.__scSmartEngine.prev()) {
                setTimeout(function () { pushStateIfChanged(true); }, 180);
                return;
            }
            const btn = document.querySelector('.skipControl__previous');
            if (btn) btn.click();
            setTimeout(function () { pushStateIfChanged(true); }, 180);
        },
        toggleLike: function () {
            const btn = document.querySelector('.playbackSoundBadge__like, .sc-button-like.playbackSoundBadge__like, .listenEngagement__footer .sc-button-like');
            if (btn) btn.click();
        },
        focusSearch: function () {
            const input = document.querySelector('.headerSearch__input, input[type=\x27search\x27]');
            if (input) {
                input.focus();
                input.select();
            }
        },
        setCleanMode: function (enabled) {
            ensureStyle();
            document.documentElement.classList.toggle('sc-desktop-clean', !!enabled);
        },
        setAdBlock: function (enabled) {
            window.__scDesktopAdBlock = !!enabled;
            ensureStyle();
            document.documentElement.classList.toggle('sc-desktop-clean', !!enabled);
            if (enabled) scrubAdsFromDomAndAudio();
        },
        setMiniMode: function (enabled) {
            ensureStyle();
            document.documentElement.classList.toggle('sc-desktop-mini', !!enabled);
        },
        setTheme: function (themeId) {
            applyThemeClass(themeId);
            ensureStyle();
            applyCustomBgLayer();
            if (window.__scDesktopDynamicAccent && !window.__scPhotoAccentActive) sampleCoverAccent();
        },
        setCustomBg: function (dataUri, dim, blur) {
            window.__scDesktopCustomBg = {
                dataUri: typeof dataUri === 'string' ? dataUri : '',
                dim: (typeof dim === 'number' && !isNaN(dim)) ? Math.max(0, Math.min(90, dim)) : 55,
                blur: (typeof blur === 'number' && !isNaN(blur)) ? Math.max(0, Math.min(24, blur)) : 8
            };
            applyCustomBgLayer();
        },
        setDynamicCoverAccent: function (enabled) {
            window.__scDesktopDynamicAccent = !!enabled;
            if (enabled) {
                sampleCoverAccent();
            } else {
                clearDynamicAccent();
            }
        },
        setAudioQuality: function (mode) {
            window.__scDesktopAudioQuality = (mode === 'auto' || mode === 'mp3' || mode === 'high') ? mode : 'high';
        },
        getTrackUrl: function () {
            const st = getTrackState();
            return st.trackUrl || location.href;
        }
    };

    // Mouse Back / Forward hardware buttons
    window.addEventListener('mouseup', function (e) {
        if (e.button === 3) {
            e.preventDefault();
            sendMsg({ type: 'nav', action: 'back' });
        } else if (e.button === 4) {
            e.preventDefault();
            sendMsg({ type: 'nav', action: 'forward' });
        }
    }, true);

    // Keyboard shortcuts routed reliably to native host or search bar
    window.addEventListener('keydown', function (e) {
        if ((e.ctrlKey || e.metaKey) && !e.shiftKey && !e.altKey) {
            const k = (e.key || '').toLowerCase();
            if (k === 'k' || k === 'l') {
                e.preventDefault();
                window.__scDesktop.focusSearch();
            } else if (k === 'm') {
                e.preventDefault();
                sendMsg({ type: 'shortcut', action: 'toggleMini' });
            } else if (k === 'h') {
                e.preventDefault();
                sendMsg({ type: 'shortcut', action: 'toggleToolbar' });
            }
        } else if (e.key === 'F11') {
            e.preventDefault();
            sendMsg({ type: 'shortcut', action: 'toggleFullscreen' });
        }
    }, true);

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', function () {
            ensureStyle();
            pushStateIfChanged(true);
        });
    } else {
        ensureStyle();
        pushStateIfChanged(true);
    }

    function applyCustomBgLayer() {
        try {
            const cfg = window.__scDesktopCustomBg || { dataUri: '', dim: 55, blur: 8 };
            if (!document.body) return;
            let bg = document.getElementById('sc-desktop-custom-bg');
            let dim = document.getElementById('sc-desktop-custom-bg-dim');
            if (window.__scDesktopThemeId !== 'custom' || !cfg.dataUri) {
                if (bg) bg.style.display = 'none';
                if (dim) dim.style.display = 'none';
                return;
            }
            if (!bg) {
                bg = document.createElement('div');
                bg.id = 'sc-desktop-custom-bg';
                document.body.insertBefore(bg, document.body.firstChild);
            }
            if (!dim) {
                dim = document.createElement('div');
                dim.id = 'sc-desktop-custom-bg-dim';
                document.body.insertBefore(dim, bg.nextSibling);
            }
            bg.style.backgroundImage = 'url(\x22' + cfg.dataUri.replace(/\x22/g, '') + '\x22)';
            bg.style.filter = 'blur(' + cfg.blur + 'px)';
            bg.style.display = 'block';
            dim.style.backgroundColor = 'rgba(10, 10, 14, ' + (cfg.dim / 100).toFixed(2) + ')';
            dim.style.display = 'block';
        } catch (_) {}
    }

    let __lastAccentSrc = '';
    function clearDynamicAccent() {
        __lastAccentSrc = '';
        if (window.__scPhotoAccentActive) return;
        try {
            const root = document.documentElement;
            if (root && root.style) {
                root.style.removeProperty('--sc-accent');
                root.style.removeProperty('--sc-accent-rgb');
            }
        } catch (_) {}
    }

    function sampleCoverAccent() {
        if (!window.__scDesktopDynamicAccent || window.__scPhotoAccentActive) return;
        try {
            const img = document.querySelector('.playbackSoundBadge__avatar img, .playbackSoundBadge .sc-artwork img, .fullHero__artwork img');
            if (!img || !img.complete || !img.naturalWidth) return;
            const src = img.currentSrc || img.src || '';
            if (!src || src === __lastAccentSrc) return;
            __lastAccentSrc = src;

            const probe = new Image();
            probe.crossOrigin = 'anonymous';
            probe.onload = function () {
                try {
                    const c = document.createElement('canvas');
                    c.width = 16;
                    c.height = 16;
                    const ctx = c.getContext('2d');
                    ctx.drawImage(probe, 0, 0, 16, 16);
                    const data = ctx.getImageData(0, 0, 16, 16).data;
                    let r = 0, g = 0, b = 0, n = 0;
                    for (let i = 0; i < data.length; i += 4) {
                        if (data[i + 3] < 128) continue;
                        const mx = Math.max(data[i], data[i + 1], data[i + 2]);
                        const mn = Math.min(data[i], data[i + 1], data[i + 2]);
                        if (mx < 35 || mn > 225) continue;
                        r += data[i];
                        g += data[i + 1];
                        b += data[i + 2];
                        n++;
                    }
                    if (n > 0 && window.__scDesktopDynamicAccent && !window.__scPhotoAccentActive) {
                        r = Math.round(r / n);
                        g = Math.round(g / n);
                        b = Math.round(b / n);
                        const root = document.documentElement;
                        root.style.setProperty('--sc-accent', 'rgb(' + r + ', ' + g + ', ' + b + ')');
                        root.style.setProperty('--sc-accent-rgb', r + ', ' + g + ', ' + b);
                    }
                } catch (_) {}
            };
            probe.src = src;
        } catch (_) {}
    }

    // SoundCloud SDUI embeds (/n/embeds/*) are same-origin MUI iframes with hardcoded dark colors.
    // Real selectors: iframe.webiEmbeddedModuleIframe > html.mui-theme-dark (home-sdui, credit-tracker). Classes are hashed (emotion), so remap by computed color.
    const scEmbedSeen = new WeakMap();
    let scEmbedKey = '';
    function scDeskEmbedRemap() {
        try {
            if (window.top === window) return;
            const root = document.documentElement;
            if (!root || !document.body) return;
            const id = normalizeThemeId(window.__scDesktopThemeId);
            const light = id === 'light' || id === 'paper';
            let studioState = null;
            let studioRev = 0;
            try {
                if (id === 'custom' && window.top) {
                    studioState = window.top.__scCustomStudioState || null;
                    studioRev = window.top.__scCustomStudioRev || 0;
                }
            } catch (_) {}
            const embedPath = location.pathname || '';
            const isCreditTracker = embedPath.indexOf('credit-tracker') !== -1;
            const isHomeSdui = embedPath.indexOf('home-sdui') !== -1;
            const key = id + ':' + studioRev + (isCreditTracker ? ':ct' : (isHomeSdui ? ':hs' : ''));
            root.setAttribute('data-sc-embed', id);
            if (id === 'custom' && studioState && studioState.accent) {
                root.style.setProperty('--sc-accent', studioState.accent, 'important');
                if (studioState.accentRgb) root.style.setProperty('--sc-accent-rgb', studioState.accentRgb, 'important');
            } else {
                root.style.removeProperty('--sc-accent');
                root.style.removeProperty('--sc-accent-rgb');
            }
            if (isCreditTracker) {
                root.setAttribute('data-sc-embed-kind', 'credit-tracker');
                if (id === 'custom' && studioState && studioState.sidebar && studioState.sidebar.enabled) {
                    const sbAlpha = studioState.sidebar.alpha;
                    const sb2Alpha = Math.min(0.95, sbAlpha + 0.12);
                    root.style.setProperty('--sc-surface', 'rgba(' + studioState.sidebar.rgb + ', ' + sbAlpha.toFixed(2) + ')');
                    root.style.setProperty('--sc-surface-2', 'rgba(' + studioState.sidebar.rgb + ', ' + sb2Alpha.toFixed(2) + ')');
                } else {
                    root.style.removeProperty('--sc-surface');
                    root.style.removeProperty('--sc-surface-2');
                }
            } else if (isHomeSdui) {
                root.setAttribute('data-sc-embed-kind', 'home-sdui');
            }
            const vw = root.clientWidth || window.innerWidth || 0;
            const vh = root.clientHeight || window.innerHeight || 0;
            const all = document.querySelectorAll('body *');
            const redo = key !== scEmbedKey;
            scEmbedKey = key;
            const scrim = new Map();
            function hasScrim(el) {
                let n = 0;
                for (let p = el; p && p !== root && n < 14; p = p.parentElement, n++) {
                    let v = scrim.get(p);
                    if (v === undefined) {
                        const bi = getComputedStyle(p).backgroundImage;
                        v = bi !== 'none' && (bi.indexOf('url(') !== -1 || bi.indexOf('rgba(0, 0, 0') !== -1 || bi.indexOf('rgb(0, 0, 0') !== -1);
                        scrim.set(p, v);
                    }
                    if (v) return true;
                }
                return false;
            }
            for (let i = 0; i < all.length; i++) {
                const e = all[i];
                if (!redo && scEmbedSeen.has(e)) continue;
                scEmbedSeen.set(e, 1);
                if (e.tagName === 'IMG' || e.tagName === 'VIDEO' || e.tagName === 'SCRIPT' || e.tagName === 'STYLE') continue;
                const cs = getComputedStyle(e);
                if (id === 'original') {
                    if (e.__scEmb) { e.style.removeProperty('background-color'); e.style.removeProperty('color'); e.removeAttribute('data-sc-light-btn'); e.__scEmb = 0; }
                    continue;
                }
                const isBtn = e.tagName === 'BUTTON' || (e.getAttribute && e.getAttribute('role') === 'button') || (e.classList && e.classList.contains('MuiButton-root'));
                const m = cs.backgroundColor.match(/[\d.]+/g);
                if (m && m.length >= 3) {
                    const a = m.length > 3 ? parseFloat(m[3]) : 1;
                    const mnBg = Math.min(+m[0], +m[1], +m[2]);
                    const mx = Math.max(+m[0], +m[1], +m[2]);
                    if (isBtn && a > 0.5 && mnBg > 180) {
                        e.setAttribute('data-sc-light-btn', '1');
                        e.style.setProperty('color', '#18181b', 'important');
                        e.__scEmb = 1;
                    } else if (e.hasAttribute && e.hasAttribute('data-sc-light-btn')) {
                        e.removeAttribute('data-sc-light-btn');
                    }
                    const isCard = !!(e.classList && e.classList.contains('MuiCard-root'));
                    const isPaper = !!(e.classList && e.classList.contains('MuiPaper-root'));
                    const isRootId = e.id === 'root' || e.id === '__next' || e.id === 'app' || e.id === 'content' || e.tagName === 'MAIN';
                    if (a > 0.3 && mx < 90) {
                        const rect = e.getBoundingClientRect ? e.getBoundingClientRect() : null;
                        if (rect && (rect.width === 0 || rect.height === 0)) {
                            scEmbedSeen.delete(e);
                            continue;
                        }
                        const surf = mx >= 28;
                        const isNeutral = (mx - mnBg) < 25;
                        const isOuterByGeom = !!(rect && vw > 0 && vh > 0 && rect.width >= vw * 0.85 && rect.height >= vh * 0.72);
                        const isOuterHome = isHomeSdui && (isRootId || e.parentElement === document.body || (!isCard && rect && vw > 0 && vh > 0 && rect.width >= Math.max(400, vw * 0.9) && rect.height >= Math.max(300, vh * 0.85)));
                        const isOuterCredit = isCreditTracker && (isRootId || e.parentElement === document.body || isOuterByGeom);
                        if (isCreditTracker && isBtn && (!isNeutral || !surf)) continue;
                        let v;
                        if (isCreditTracker) {
                            if (isOuterCredit) {
                                v = 'transparent';
                            } else {
                                const radius = parseFloat(cs.borderTopLeftRadius) || 0;
                                const hasBorder = (parseFloat(cs.borderTopWidth) || 0) >= 0.5 && cs.borderTopColor !== 'rgba(0, 0, 0, 0)';
                                const isSubCard = (isBtn && isNeutral && surf) || isCard || isPaper || surf || radius >= 4 || hasBorder;
                                v = isSubCard ? 'var(--sc-surface-2)' : 'transparent';
                            }
                        } else if (isHomeSdui) {
                            if (isOuterHome) {
                                v = 'transparent';
                            } else if (id === 'custom') {
                                let rgb = 'var(--sc-bg-rgb)';
                                let alpha = 0.55;
                                if (studioState) {
                                    const reg = studioState.main;
                                    if (reg && reg.enabled) {
                                        rgb = reg.rgb;
                                        alpha = reg.alpha;
                                    } else {
                                        rgb = studioState.surfaceRgb || rgb;
                                        alpha = typeof studioState.surfaceAlpha === 'number' ? studioState.surfaceAlpha : alpha;
                                    }
                                }
                                v = (surf || isCard) ? ('rgba(' + rgb + ', ' + alpha.toFixed(2) + ')') : 'transparent';
                            } else {
                                v = (surf || isCard) ? 'var(--sc-surface)' : 'transparent';
                            }
                        } else if (id === 'custom') {
                            let rgb = 'var(--sc-bg-rgb)';
                            let alpha = 0.55;
                            if (studioState) {
                                const reg = studioState.main;
                                if (reg && reg.enabled) {
                                    rgb = reg.rgb;
                                    alpha = reg.alpha;
                                } else {
                                    rgb = studioState.surfaceRgb || rgb;
                                    alpha = typeof studioState.surfaceAlpha === 'number' ? studioState.surfaceAlpha : alpha;
                                }
                            }
                            v = surf ? ('rgba(' + rgb + ', ' + alpha.toFixed(2) + ')') : 'transparent';
                        } else {
                            v = surf ? 'var(--sc-surface)' : 'var(--sc-bg)';
                        }
                        if (!isCreditTracker && id !== 'custom' && v !== 'transparent' && a < 0.97) v = 'rgba(var(--sc-bg-rgb), ' + a + ')';
                        e.style.setProperty('background-color', v, 'important');
                        e.__scEmb = 1;
                    }
                }
                if (light && !(e.closest && e.closest('[data-sc-light-btn=""1""]'))) {
                    const c = cs.color.match(/[\d.]+/g);
                    if (c && c.length >= 3) {
                        const ca = c.length > 3 ? parseFloat(c[3]) : 1;
                        const mn = Math.min(+c[0], +c[1], +c[2]);
                        if (ca > 0.3 && mn > 120 && !hasScrim(e)) {
                            e.style.setProperty('color', (ca < 0.85 || mn < 200) ? 'var(--sc-muted)' : 'var(--sc-text)', 'important');
                            e.__scEmb = 1;
                        }
                    }
                }
            }
        } catch (_) {}
    }

    setInterval(function () { syncThemeClass(); scDeskEmbedRemap(); pushStateIfChanged(false); if (window.__scDesktopDynamicAccent && !window.__scPhotoAccentActive) sampleCoverAccent(); }, 900);
})();
";
    }
}
