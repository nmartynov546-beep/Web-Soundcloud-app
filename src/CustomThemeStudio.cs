using System;

namespace SoundCloudDesktop
{
    internal static class CustomThemeStudioBridge
    {
        public static readonly string InitScript = @"
(function () {
    if (window.top !== window) return;
    if (window.__scCustomStudioInit) return;
    window.__scCustomStudioInit = true;

    const CFG_KEY = 'sc_custom_studio_cfg_v1';
    const DB_NAME = 'sc_custom_studio_db';
    const DB_STORE = 'photos';
    const REGIONS = [
        { key: 'global',  label: 'Global' },
        { key: 'main',    label: 'Main Content' },
        { key: 'sidebar', label: 'Sidebar' },
        { key: 'header',  label: 'Header' },
        { key: 'player',  label: 'Player Bar' },
        { key: 'lyrics',  label: 'Lyrics' }
    ];
    const PRESET_PAGES = [
        { key: '*',            label: 'All Pages (Default)' },
        { key: '/discover',    label: 'Home (/discover)' },
        { key: '/you/likes',   label: 'Likes (/you/likes)' },
        { key: '/you/library', label: 'Library (/you/library)' },
        { key: '/feed',        label: 'Feed (/feed)' },
        { key: '/search',      label: 'Search (/search)' }
    ];
    const INTERVALS = [
        { sec: 10,  label: '10s' },
        { sec: 30,  label: '30s' },
        { sec: 60,  label: '60s' },
        { sec: 180, label: '3m' },
        { sec: 300, label: '5m' }
    ];

    function defaultRegion(key) {
        if (key === 'global') return { enabled: true, color: '#0d0d10', opacity: 100, photos: [] };
        if (key === 'header') return { enabled: false, color: '#141418', opacity: 78, photos: [] };
        if (key === 'player') return { enabled: false, color: '#141418', opacity: 84, photos: [] };
        if (key === 'lyrics') return { enabled: false, color: '#141418', opacity: 58, photos: [] };
        return { enabled: false, color: '#141418', opacity: 65, photos: [] };
    }

    function defaultPageCfg() {
        return {
            slideshowInterval: 30,
            regions: {
                global: defaultRegion('global'),
                main: defaultRegion('main'),
                sidebar: defaultRegion('sidebar'),
                header: defaultRegion('header'),
                player: defaultRegion('player'),
                lyrics: defaultRegion('lyrics')
            }
        };
    }

    function defaultLayout() {
        return {
            sidebarPos: 'right',
            hidden: [],
            sidebarOrder: [],
            panels: {
                main:    { width: null, radius: null, padding: null, offsetX: 0, offsetY: 0 },
                sidebar: { width: null, height: null, radius: null, padding: null, offsetX: 0, offsetY: 0 },
                header:  { height: null, radius: null, padding: null, offsetX: 0, offsetY: 0 },
                player:  { height: null, radius: null, padding: null, offsetX: 0, offsetY: 0 },
                lyrics:  { radius: null, padding: null, offsetX: 0, offsetY: 0 }
            },
            global: {
                radius: null,
                padding: null
            }
        };
    }

    function clampOptNum(val, min, max) {
        if (val === null || val === undefined || val === '') return null;
        const n = Number(val);
        if (!isFinite(n)) return null;
        return Math.max(min, Math.min(max, Math.round(n)));
    }

    function clampOffset(val, min, max) {
        if (val === null || val === undefined || val === '') return 0;
        const n = Number(val);
        if (!isFinite(n)) return 0;
        return Math.max(min, Math.min(max, Math.round(n)));
    }

    function defaultConfig() {
        return {
            autoPhotoAccent: true,
            general: {
                accent: '#a855f7',
                surfaceOpacity: 62,
                blur: 8,
                dim: 15,
                surfaceTint: '#141418'
            },
            layout: defaultLayout(),
            pages: {
                '*': defaultPageCfg()
            }
        };
    }

    function normalizePath(p) {
        if (!p || p === '*') return '*';
        let s = String(p).split('?')[0].split('#')[0].trim();
        if (!s.startsWith('/')) s = '/' + s;
        if (s.length > 1 && s.endsWith('/')) s = s.slice(0, -1);
        return s.toLowerCase();
    }

    function loadConfig() {
        try {
            const raw = localStorage.getItem(CFG_KEY);
            if (!raw) return defaultConfig();
            const parsed = JSON.parse(raw);
            const def = defaultConfig();
            const cfg = {
                autoPhotoAccent: parsed && typeof parsed.autoPhotoAccent === 'boolean' ? parsed.autoPhotoAccent : true,
                general: Object.assign({}, def.general, parsed && parsed.general ? parsed.general : {}),
                layout: defaultLayout(),
                pages: {}
            };
            if (parsed && parsed.layout && typeof parsed.layout === 'object') {
                const sl = parsed.layout;
                cfg.layout.sidebarPos = sl.sidebarPos === 'left' ? 'left' : 'right';
                if (Array.isArray(sl.hidden)) {
                    const seenIds = Object.create(null);
                    cfg.layout.hidden = sl.hidden.filter(function (h) {
                        if (!h || typeof h !== 'object' || typeof h.selector !== 'string' || !h.selector.trim()) return false;
                        const id = String(h.id || h.selector);
                        if (seenIds[id]) return false;
                        seenIds[id] = true;
                        return true;
                    }).map(function (h) {
                        return {
                            id: String(h.id || h.selector),
                            label: String(h.label || h.selector),
                            selector: String(h.selector),
                            region: typeof h.region === 'string' ? h.region : ''
                        };
                    });
                }
                if (Array.isArray(sl.sidebarOrder)) {
                    const seenMods = Object.create(null);
                    cfg.layout.sidebarOrder = sl.sidebarOrder.filter(function (s) {
                        if (typeof s !== 'string') return false;
                        const k = s.trim().toLowerCase();
                        if (!k || !/^[a-z0-9_-]+$/.test(k) || seenMods[k]) return false;
                        seenMods[k] = true;
                        return true;
                    }).map(function (s) { return s.trim().toLowerCase(); });
                }
                const sp = (sl.panels && typeof sl.panels === 'object') ? sl.panels : {};
                if (sp.main) {
                    cfg.layout.panels.main.width = clampOptNum(sp.main.width, 800, 1920);
                    cfg.layout.panels.main.radius = clampOptNum(sp.main.radius, 0, 24);
                    cfg.layout.panels.main.padding = clampOptNum(sp.main.padding, 0, 32);
                    cfg.layout.panels.main.offsetX = clampOffset(sp.main.offsetX, -1200, 1200);
                    cfg.layout.panels.main.offsetY = clampOffset(sp.main.offsetY, -800, 800);
                }
                if (sp.sidebar) {
                    cfg.layout.panels.sidebar.width = clampOptNum(sp.sidebar.width, 200, 520);
                    cfg.layout.panels.sidebar.height = clampOptNum(sp.sidebar.height, 240, 1200);
                    cfg.layout.panels.sidebar.radius = clampOptNum(sp.sidebar.radius, 0, 24);
                    cfg.layout.panels.sidebar.padding = clampOptNum(sp.sidebar.padding, 0, 32);
                    cfg.layout.panels.sidebar.offsetX = clampOffset(sp.sidebar.offsetX, -1200, 1200);
                    cfg.layout.panels.sidebar.offsetY = clampOffset(sp.sidebar.offsetY, -800, 800);
                }
                if (sp.header) {
                    cfg.layout.panels.header.height = clampOptNum(sp.header.height, 36, 80);
                    cfg.layout.panels.header.radius = clampOptNum(sp.header.radius, 0, 24);
                    cfg.layout.panels.header.padding = clampOptNum(sp.header.padding, 0, 32);
                    cfg.layout.panels.header.offsetX = clampOffset(sp.header.offsetX, -1200, 1200);
                    cfg.layout.panels.header.offsetY = clampOffset(sp.header.offsetY, -800, 800);
                }
                if (sp.player) {
                    cfg.layout.panels.player.height = clampOptNum(sp.player.height, 40, 88);
                    cfg.layout.panels.player.radius = clampOptNum(sp.player.radius, 0, 24);
                    cfg.layout.panels.player.padding = clampOptNum(sp.player.padding, 0, 32);
                    cfg.layout.panels.player.offsetX = clampOffset(sp.player.offsetX, -1200, 1200);
                    cfg.layout.panels.player.offsetY = clampOffset(sp.player.offsetY, -800, 800);
                }
                if (sp.lyrics) {
                    cfg.layout.panels.lyrics.radius = clampOptNum(sp.lyrics.radius, 0, 24);
                    cfg.layout.panels.lyrics.padding = clampOptNum(sp.lyrics.padding, 0, 32);
                    cfg.layout.panels.lyrics.offsetX = clampOffset(sp.lyrics.offsetX, -1200, 1200);
                    cfg.layout.panels.lyrics.offsetY = clampOffset(sp.lyrics.offsetY, -800, 800);
                }
                if (sl.global && typeof sl.global === 'object') {
                    cfg.layout.global.radius = clampOptNum(sl.global.radius, 0, 24);
                    cfg.layout.global.padding = clampOptNum(sl.global.padding, 0, 32);
                }
            }
            const srcPages = (parsed && parsed.pages && typeof parsed.pages === 'object') ? parsed.pages : {};
            const keys = Object.keys(srcPages);
            if (keys.indexOf('*') === -1) cfg.pages['*'] = defaultPageCfg();
            for (let i = 0; i < keys.length; i++) {
                const pk = normalizePath(keys[i]);
                const sp = srcPages[keys[i]] || {};
                const dp = defaultPageCfg();
                dp.slideshowInterval = Number(sp.slideshowInterval) || 30;
                for (let r = 0; r < REGIONS.length; r++) {
                    const rk = REGIONS[r].key;
                    const sr = sp.regions && sp.regions[rk] ? sp.regions[rk] : null;
                    if (sr) {
                        dp.regions[rk] = {
                            enabled: rk === 'global' ? true : !!sr.enabled,
                            color: typeof sr.color === 'string' ? sr.color : dp.regions[rk].color,
                            opacity: typeof sr.opacity === 'number' ? Math.max(0, Math.min(100, sr.opacity)) : dp.regions[rk].opacity,
                            photos: Array.isArray(sr.photos) ? sr.photos.filter(Boolean).map(function (ph) {
                                return {
                                    id: String(ph.id || ''),
                                    posX: typeof ph.posX === 'number' ? Math.max(0, Math.min(100, ph.posX)) : 50,
                                    posY: typeof ph.posY === 'number' ? Math.max(0, Math.min(100, ph.posY)) : 50,
                                    zoom: typeof ph.zoom === 'number' ? Math.max(25, Math.min(300, ph.zoom)) : 100
                                };
                            }).filter(function (ph) { return !!ph.id; }) : []
                        };
                    }
                }
                cfg.pages[pk] = dp;
            }
            return cfg;
        } catch (_) {
            return defaultConfig();
        }
    }

    let studioCfg = loadConfig();
    let studioRev = 1;
    let dbPromise = null;
    const photoCache = Object.create(null); // id -> dataUrl
    const photoAccentCache = new Map(); // id -> '#rrggbb' or ''
    let photoAccentSeq = 0;
    let currentAutoAccent = '';
    let currentAutoAccentPhotoId = '';
    let lastAppliedAccentKey = '';
    let activeLayerIdx = 0;
    let slideIndex = 0;
    let slideTimer = null;
    let lastRoutePath = normalizePath(location.pathname || '/');
    let lastAppliedBgKey = '';

    function saveConfig() {
        try {
            localStorage.setItem(CFG_KEY, JSON.stringify(studioCfg));
        } catch (_) {}
        studioRev++;
        applyStudioAll(true);
    }

    function openDb() {
        if (dbPromise) return dbPromise;
        dbPromise = new Promise(function (resolve, reject) {
            try {
                const req = indexedDB.open(DB_NAME, 1);
                req.onupgradeneeded = function () {
                    const db = req.result;
                    if (!db.objectStoreNames.contains(DB_STORE)) {
                        db.createObjectStore(DB_STORE, { keyPath: 'id' });
                    }
                };
                req.onsuccess = function () { resolve(req.result); };
                req.onerror = function () { reject(req.error); };
            } catch (err) {
                reject(err);
            }
        });
        return dbPromise;
    }

    function dbPutPhoto(id, dataUrl) {
        photoCache[id] = dataUrl;
        photoAccentCache.delete(id);
        return openDb().then(function (db) {
            return new Promise(function (resolve, reject) {
                const tx = db.transaction(DB_STORE, 'readwrite');
                tx.objectStore(DB_STORE).put({ id: id, dataUrl: dataUrl, ts: Date.now() });
                tx.oncomplete = function () { resolve(); };
                tx.onerror = function () { reject(tx.error); };
            });
        }).catch(function () {});
    }

    function dbGetPhoto(id) {
        if (!id) return Promise.resolve('');
        if (photoCache[id]) return Promise.resolve(photoCache[id]);
        return openDb().then(function (db) {
            return new Promise(function (resolve) {
                const tx = db.transaction(DB_STORE, 'readonly');
                const req = tx.objectStore(DB_STORE).get(id);
                req.onsuccess = function () {
                    const val = req.result && req.result.dataUrl ? req.result.dataUrl : '';
                    if (val) photoCache[id] = val;
                    resolve(val);
                };
                req.onerror = function () { resolve(''); };
            });
        }).catch(function () { return ''; });
    }

    function dbDeletePhoto(id) {
        delete photoCache[id];
        photoAccentCache.delete(id);
        return openDb().then(function (db) {
            return new Promise(function (resolve) {
                const tx = db.transaction(DB_STORE, 'readwrite');
                tx.objectStore(DB_STORE).delete(id);
                tx.oncomplete = function () { resolve(); };
                tx.onerror = function () { resolve(); };
            });
        }).catch(function () {});
    }

    function compressImageFile(file) {
        return new Promise(function (resolve, reject) {
            const reader = new FileReader();
            reader.onerror = function () { reject(new Error('read failed')); };
            reader.onload = function () {
                const img = new Image();
                img.onerror = function () { reject(new Error('decode failed')); };
                img.onload = function () {
                    try {
                        const maxDim = 1920;
                        let w = img.naturalWidth || img.width;
                        let h = img.naturalHeight || img.height;
                        if (w > maxDim || h > maxDim) {
                            const scale = Math.min(maxDim / w, maxDim / h);
                            w = Math.max(1, Math.round(w * scale));
                            h = Math.max(1, Math.round(h * scale));
                        }
                        const c = document.createElement('canvas');
                        c.width = w;
                        c.height = h;
                        const ctx = c.getContext('2d');
                        ctx.drawImage(img, 0, 0, w, h);
                        const isPng = file.type === 'image/png' && file.size < 600000;
                        const out = isPng ? c.toDataURL('image/png') : c.toDataURL('image/jpeg', 0.86);
                        resolve(out);
                    } catch (e) {
                        resolve(String(reader.result || ''));
                    }
                };
                img.src = String(reader.result || '');
            };
            reader.readAsDataURL(file);
        });
    }

    function hexToRgbStr(hex) {
        if (!hex || typeof hex !== 'string') return '20, 20, 24';
        let h = hex.trim().replace('#', '');
        if (h.length === 3) h = h[0] + h[0] + h[1] + h[1] + h[2] + h[2];
        if (h.length !== 6) return '20, 20, 24';
        const n = parseInt(h, 16);
        if (isNaN(n)) return '20, 20, 24';
        return ((n >> 16) & 255) + ', ' + ((n >> 8) & 255) + ', ' + (n & 255);
    }

    function rgbToHsl(r, g, b) {
        const rn = r / 255, gn = g / 255, bn = b / 255;
        const max = Math.max(rn, gn, bn), min = Math.min(rn, gn, bn);
        const l = (max + min) / 2;
        if (max === min) return { h: 0, s: 0, l: l };
        const d = max - min;
        const s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        let h = 0;
        if (max === rn) h = (gn - bn) / d + (gn < bn ? 6 : 0);
        else if (max === gn) h = (bn - rn) / d + 2;
        else h = (rn - gn) / d + 4;
        return { h: h / 6, s: s, l: l };
    }

    function hslToHex(h, s, l) {
        function hue2rgb(p, q, t) {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1 / 6) return p + (q - p) * 6 * t;
            if (t < 1 / 2) return q;
            if (t < 2 / 3) return p + (q - p) * (2 / 3 - t) * 6;
            return p;
        }
        let r, g, b;
        if (s === 0) {
            r = g = b = l;
        } else {
            const q = l < 0.5 ? l * (1 + s) : l + s - l * s;
            const p = 2 * l - q;
            r = hue2rgb(p, q, h + 1 / 3);
            g = hue2rgb(p, q, h);
            b = hue2rgb(p, q, h - 1 / 3);
        }
        function toHex(v) {
            const n = Math.max(0, Math.min(255, Math.round(v * 255)));
            return (n < 16 ? '0' : '') + n.toString(16);
        }
        return '#' + toHex(r) + toHex(g) + toHex(b);
    }

    function extractPhotoAccent(photoId, dataUrl) {
        if (photoId && photoAccentCache.has(photoId)) {
            return Promise.resolve(photoAccentCache.get(photoId));
        }
        if (!dataUrl) return Promise.resolve('');
        return new Promise(function (resolve) {
            const img = new Image();
            img.onerror = function () {
                if (photoId) photoAccentCache.set(photoId, '');
                resolve('');
            };
            img.onload = function () {
                let result = '';
                try {
                    const size = 24;
                    const c = document.createElement('canvas');
                    c.width = size;
                    c.height = size;
                    const ctx = c.getContext('2d');
                    ctx.drawImage(img, 0, 0, size, size);
                    const data = ctx.getImageData(0, 0, size, size).data;
                    const bins = [];
                    for (let i = 0; i < 24; i++) bins.push({ w: 0, r: 0, g: 0, b: 0 });
                    function fillBins(minL, maxL, minS, minScore) {
                        for (let i = 0; i < data.length; i += 4) {
                            if (data[i + 3] < 128) continue;
                            const r = data[i], g = data[i + 1], b = data[i + 2];
                            const hsl = rgbToHsl(r, g, b);
                            if (hsl.l < minL || hsl.l > maxL || hsl.s < minS) continue;
                            const score = hsl.s * (1 - Math.abs(hsl.l - 0.52) * 1.4);
                            if (score <= minScore) continue;
                            const bi = Math.min(23, Math.floor(hsl.h * 24));
                            const bin = bins[bi];
                            bin.w += score;
                            bin.r += r * score;
                            bin.g += g * score;
                            bin.b += b * score;
                        }
                    }
                    fillBins(0.08, 0.92, 0.14, 0.05);
                    let best = null;
                    for (let i = 0; i < bins.length; i++) {
                        if (bins[i].w > 0 && (!best || bins[i].w > best.w)) best = bins[i];
                    }
                    if (!best) {
                        // Soft fallback for moody/hazy photos with subtle color (e.g. twilight sky, metallic tones)
                        fillBins(0.06, 0.94, 0.06, 0.01);
                        for (let i = 0; i < bins.length; i++) {
                            if (bins[i].w > 0 && (!best || bins[i].w > best.w)) best = bins[i];
                        }
                    }
                    if (best) {
                        const avgR = best.r / best.w;
                        const avgG = best.g / best.w;
                        const avgB = best.b / best.w;
                        const hsl = rgbToHsl(avgR, avgG, avgB);
                        const normS = Math.max(0.52, Math.min(0.88, hsl.s));
                        const normL = Math.max(0.54, Math.min(0.68, hsl.l));
                        result = hslToHex(hsl.h, normS, normL);
                    }
                } catch (_) {
                    result = '';
                }
                if (photoId) photoAccentCache.set(photoId, result);
                resolve(result);
            };
            img.src = dataUrl;
        });
    }

    function getActiveAccentPhoto(pageCfg) {
        if (!pageCfg || !pageCfg.regions) return null;
        const g = pageCfg.regions.global;
        if (g && g.photos && g.photos.length > 0) {
            return g.photos[slideIndex % g.photos.length];
        }
        const order = ['main', 'sidebar', 'header', 'player', 'lyrics'];
        for (let i = 0; i < order.length; i++) {
            const r = pageCfg.regions[order[i]];
            if (r && r.enabled && r.photos && r.photos.length > 0) {
                return r.photos[slideIndex % r.photos.length];
            }
        }
        return null;
    }

    function getEffectiveAccent() {
        const fallback = (studioCfg.general && studioCfg.general.accent) ? studioCfg.general.accent : '#a855f7';
        if (window.__scDesktopThemeId === 'custom' && studioCfg.autoPhotoAccent && currentAutoAccent) {
            return currentAutoAccent;
        }
        return fallback;
    }

    function syncAccentUi(accentHex) {
        const inp = document.getElementById('scs-accent');
        const lbl = document.getElementById('scs-accent-val');
        const chk = document.getElementById('scs-auto-accent');
        if (inp && document.activeElement !== inp && inp.value.toLowerCase() !== accentHex.toLowerCase()) {
            inp.value = accentHex;
        }
        if (lbl && lbl.textContent.toLowerCase() !== accentHex.toLowerCase()) {
            lbl.textContent = accentHex;
        }
        if (chk) {
            chk.checked = !!studioCfg.autoPhotoAccent;
        }
    }

    function updateDynamicAccentVars() {
        const isCustom = window.__scDesktopThemeId === 'custom';
        const hasPhotoAccent = !!(isCustom && studioCfg.autoPhotoAccent && currentAutoAccentPhotoId && currentAutoAccent);
        const autoActive = !!(isCustom && studioCfg.autoPhotoAccent && getActiveAccentPhoto(getEffectivePageCfg(location.pathname || '/')));
        window.__scPhotoAccentActive = autoActive;
        const effective = getEffectiveAccent();
        const effectiveRgb = hexToRgbStr(effective);
        syncAccentUi(effective);
        const root = document.documentElement;
        if (!isCustom) {
            if (root && root.style && !window.__scDesktopDynamicAccent) {
                root.style.removeProperty('--sc-accent');
                root.style.removeProperty('--sc-accent-rgb');
            }
            lastAppliedAccentKey = '';
            return;
        }
        const shouldApply = hasPhotoAccent || autoActive || !window.__scDesktopDynamicAccent;
        if (shouldApply) {
            if (root && root.style) {
                root.style.setProperty('--sc-accent', effective, 'important');
                root.style.setProperty('--sc-accent-rgb', effectiveRgb, 'important');
            }
            const dyn = document.getElementById('sc-custom-studio-dyn-css');
            if (dyn && dyn.textContent) {
                let next = dyn.textContent;
                if (/--sc-accent:\s*[^;]+;/.test(next)) {
                    next = next.replace(/--sc-accent:\s*[^;]+;/, '--sc-accent: ' + effective + ' !important;');
                } else {
                    next = next.replace(/html\.sc-theme-custom\s*\{/, 'html.sc-theme-custom {\n  --sc-accent: ' + effective + ' !important;');
                }
                if (/--sc-accent-rgb:\s*[^;]+;/.test(next)) {
                    next = next.replace(/--sc-accent-rgb:\s*[^;]+;/, '--sc-accent-rgb: ' + effectiveRgb + ' !important;');
                } else {
                    next = next.replace(/html\.sc-theme-custom\s*\{/, 'html.sc-theme-custom {\n  --sc-accent-rgb: ' + effectiveRgb + ' !important;');
                }
                if (next !== dyn.textContent) {
                    dyn.textContent = next;
                }
            }
        } else if (root && root.style) {
            root.style.removeProperty('--sc-accent');
            root.style.removeProperty('--sc-accent-rgb');
        }
        if (window.__scCustomStudioState) {
            window.__scCustomStudioState.accent = effective;
            window.__scCustomStudioState.accentRgb = effectiveRgb;
        }
        const accentKey = effective + '|' + (autoActive ? 'p' : 'm') + '|' + (window.__scDesktopDynamicAccent ? '1' : '0');
        if (accentKey !== lastAppliedAccentKey) {
            lastAppliedAccentKey = accentKey;
            studioRev++;
            window.__scCustomStudioRev = studioRev;
        }
    }

    function syncAutoPhotoAccent(pageCfg) {
        const isCustom = window.__scDesktopThemeId === 'custom';
        if (!isCustom || !studioCfg.autoPhotoAccent) {
            photoAccentSeq++;
            currentAutoAccentPhotoId = '';
            currentAutoAccent = '';
            window.__scPhotoAccentActive = false;
            updateDynamicAccentVars();
            return;
        }
        const photo = getActiveAccentPhoto(pageCfg);
        if (!photo || !photo.id) {
            photoAccentSeq++;
            currentAutoAccentPhotoId = '';
            currentAutoAccent = '';
            window.__scPhotoAccentActive = false;
            updateDynamicAccentVars();
            return;
        }
        window.__scPhotoAccentActive = true;
        if (photoAccentCache.has(photo.id)) {
            photoAccentSeq++;
            currentAutoAccentPhotoId = photo.id;
            currentAutoAccent = photoAccentCache.get(photo.id) || '';
            updateDynamicAccentVars();
            return;
        }
        const seq = ++photoAccentSeq;
        dbGetPhoto(photo.id).then(function (dataUrl) {
            if (seq !== photoAccentSeq || window.__scDesktopThemeId !== 'custom' || !studioCfg.autoPhotoAccent) return;
            if (!dataUrl) {
                currentAutoAccentPhotoId = '';
                currentAutoAccent = '';
                window.__scPhotoAccentActive = false;
                updateDynamicAccentVars();
                return;
            }
            extractPhotoAccent(photo.id, dataUrl).then(function (hex) {
                if (seq !== photoAccentSeq || window.__scDesktopThemeId !== 'custom' || !studioCfg.autoPhotoAccent) return;
                currentAutoAccentPhotoId = photo.id;
                currentAutoAccent = hex || '';
                window.__scPhotoAccentActive = true;
                updateDynamicAccentVars();
            });
        });
    }

    function getEffectivePageCfg(pathname) {
        const p = normalizePath(pathname);
        const def = studioCfg.pages['*'] || defaultPageCfg();
        const specific = studioCfg.pages[p];
        if (!specific) return def;
        const merged = {
            slideshowInterval: specific.slideshowInterval || def.slideshowInterval || 30,
            regions: {}
        };
        for (let i = 0; i < REGIONS.length; i++) {
            const rk = REGIONS[i].key;
            const sr = specific.regions && specific.regions[rk];
            const dr = def.regions && def.regions[rk] ? def.regions[rk] : defaultRegion(rk);
            if (rk === 'global') {
                merged.regions.global = (sr && sr.photos && sr.photos.length > 0) ? sr : dr;
            } else {
                merged.regions[rk] = (sr && sr.enabled) ? sr : dr;
            }
        }
        return merged;
    }

    function ensureStudioDom() {
        if (!document.body) return null;
        let wrap = document.getElementById('sc-studio-bg-wrap');
        if (!wrap) {
            wrap = document.createElement('div');
            wrap.id = 'sc-studio-bg-wrap';
            wrap.innerHTML = '<div id=""sc-studio-bg-a""></div><div id=""sc-studio-bg-b""></div><div id=""sc-studio-bg-dim""></div>';
            document.body.insertBefore(wrap, document.body.firstChild);
        }
        let fab = document.getElementById('sc-studio-fab');
        if (!fab) {
            fab = document.createElement('button');
            fab.id = 'sc-studio-fab';
            fab.type = 'button';
            fab.textContent = 'Custom Studio';
            fab.title = 'Open Custom Theme Studio';
            fab.addEventListener('click', function () { openStudioModal(); });
            document.body.appendChild(fab);
        }
        return wrap;
    }

    function ensureBaseStyle() {
        let st = document.getElementById('sc-custom-studio-base-css');
        if (st) return;
        st = document.createElement('style');
        st.id = 'sc-custom-studio-base-css';
        st.textContent = `
            #sc-studio-bg-wrap {
                position: fixed !important;
                inset: 0 !important;
                width: 100vw !important;
                height: 100vh !important;
                z-index: 0 !important;
                pointer-events: none;
                display: none;
                overflow: hidden;
            }
            #sc-studio-bg-a, #sc-studio-bg-b {
                position: absolute;
                inset: -24px;
                min-width: 100vw !important;
                min-height: 100vh !important;
                background-repeat: no-repeat;
                opacity: 0;
                transition: opacity 0.85s ease;
                will-change: opacity;
            }
            #sc-studio-bg-dim {
                position: fixed !important;
                inset: 0 !important;
                width: 100vw !important;
                height: 100vh !important;
                pointer-events: none;
            }
            #sc-studio-fab {
                position: fixed;
                right: 14px;
                bottom: 58px;
                z-index: 2147483000;
                display: none;
                padding: 5px 10px;
                border-radius: 5px;
                border: 1px solid rgba(255, 255, 255, 0.14);
                background: rgba(28, 28, 32, 0.90);
                color: #e8e8ec;
                font: 600 11px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                cursor: pointer;
                backdrop-filter: blur(10px);
            }
            #sc-studio-fab:hover {
                background: rgba(42, 42, 48, 0.96);
                border-color: var(--sc-accent, #a855f7);
            }
            html.sc-theme-custom #sc-studio-fab {
                display: inline-flex;
                align-items: center;
            }
            .l-sidebar-right {
                max-height: calc(100vh - 110px);
                overflow-y: auto;
                overflow-x: hidden;
                scrollbar-width: thin;
                padding-bottom: 12px;
                box-sizing: border-box;
            }
            html.sc-design-mode {
                background: #141416 !important;
                overflow: hidden !important;
                width: 100% !important;
                height: 100% !important;
            }
            html.sc-design-mode body {
                position: fixed !important;
                top: 0 !important;
                left: 0 !important;
                width: var(--sc-obs-vw, 100vw) !important;
                height: var(--sc-obs-vh, 100vh) !important;
                min-width: 0 !important;
                min-height: 0 !important;
                max-width: none !important;
                max-height: none !important;
                margin: 0 !important;
                transform-origin: 0 0 !important;
                transform: translate(var(--sc-obs-tx, 0px), var(--sc-obs-ty, 0px)) scale(var(--sc-obs-scale, 1)) !important;
                overflow-y: auto !important;
                overflow-x: hidden !important;
                box-sizing: border-box !important;
            }
            html.sc-design-mode #sc-studio-fab {
                display: none !important;
            }
            #sc-design-canvas-bg {
                position: fixed;
                z-index: -1;
                pointer-events: none;
                background: var(--sc-obs-canvas-bg, transparent);
            }
            #sc-design-canvas-frame {
                position: fixed;
                z-index: 2147483639;
                pointer-events: none;
                border: 1px solid rgba(255, 255, 255, 0.14);
                box-shadow: 0 8px 28px rgba(0, 0, 0, 0.55);
                box-sizing: border-box;
                display: none;
            }
            html.sc-design-pick body * {
                cursor: crosshair !important;
            }
            html.sc-design-pick #sc-design-drawer,
            html.sc-design-pick #sc-design-drawer *,
            html.sc-design-pick #sc-design-topbar,
            html.sc-design-pick #sc-design-topbar * {
                cursor: default !important;
            }
            html.sc-design-pick #sc-design-handles .sc-design-handle[data-axis=""x""] {
                cursor: ew-resize !important;
            }
            html.sc-design-pick #sc-design-handles .sc-design-handle[data-axis=""y""] {
                cursor: ns-resize !important;
            }
            html.sc-design-pick #sc-design-handles .sc-design-move-grip {
                cursor: grab !important;
            }
            html.sc-design-pick #sc-design-handles .sc-design-move-grip:active {
                cursor: grabbing !important;
            }
            #sc-design-shields {
                position: fixed;
                inset: 0;
                z-index: 2147483640;
                pointer-events: none;
            }
            .sc-design-shield {
                position: fixed;
                pointer-events: auto;
                background: transparent;
                cursor: crosshair !important;
                box-sizing: border-box;
            }
            #sc-design-handles {
                position: fixed;
                inset: 0;
                z-index: 2147483644;
                pointer-events: none;
            }
            .sc-design-move-grip {
                position: fixed;
                pointer-events: auto;
                display: inline-flex;
                align-items: center;
                gap: 4px;
                height: 22px;
                padding: 0 7px;
                border-radius: 4px;
                background: #202024;
                color: #f4f4f8;
                border: 1px solid var(--sc-accent, #a855f7);
                box-shadow: 0 2px 8px rgba(0, 0, 0, 0.45);
                font: 600 10px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                white-space: nowrap;
                cursor: grab;
                user-select: none;
                touch-action: none;
                box-sizing: border-box;
            }
            .sc-design-move-grip:hover {
                background: #2c2c34;
            }
            .sc-design-move-grip:active {
                cursor: grabbing;
            }
            .sc-design-move-grip .sc-grip-dots {
                color: var(--sc-accent, #a855f7);
                letter-spacing: -1px;
                font-size: 11px;
                line-height: 1;
            }
            .sc-design-handle {
                position: fixed;
                pointer-events: auto;
                display: flex;
                align-items: center;
                justify-content: center;
                background: transparent;
                touch-action: none;
            }
            .sc-design-handle[data-axis=""x""] { cursor: ew-resize; }
            .sc-design-handle[data-axis=""y""] { cursor: ns-resize; }
            .sc-design-handle-grip {
                border-radius: 3px;
                background: var(--sc-accent, #a855f7);
                border: 1px solid rgba(255, 255, 255, 0.42);
                box-shadow: 0 1px 4px rgba(0, 0, 0, 0.50);
                pointer-events: none;
            }
            .sc-design-handle[data-axis=""x""] .sc-design-handle-grip {
                width: 4px;
                height: 36px;
            }
            .sc-design-handle[data-axis=""y""] .sc-design-handle-grip {
                width: 36px;
                height: 4px;
            }
            .sc-design-handle:hover .sc-design-handle-grip {
                filter: brightness(1.18);
            }
            #sc-design-drag-shield {
                position: fixed;
                inset: 0;
                z-index: 2147483647;
                background: transparent;
                display: none;
            }
            #sc-design-snap-v, #sc-design-snap-h {
                position: fixed;
                z-index: 2147483644;
                pointer-events: none;
                background: var(--sc-accent, #a855f7);
                box-shadow: 0 0 0 0.5px rgba(255, 255, 255, 0.25);
                display: none;
            }
            #sc-design-snap-v { width: 1px; }
            #sc-design-snap-h { height: 1px; }
            #sc-design-size-tip {
                position: fixed;
                z-index: 2147483647;
                pointer-events: none;
                background: #1c1c1f;
                color: #f4f4f8;
                border: 1px solid var(--sc-accent, #a855f7);
                border-radius: 4px;
                padding: 3px 7px;
                font: 600 11px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                font-variant-numeric: tabular-nums;
                box-shadow: 0 4px 12px rgba(0, 0, 0, 0.45);
                white-space: nowrap;
                display: none;
            }
            .scs-seg {
                display: inline-flex;
                border: 1px solid rgba(255, 255, 255, 0.12);
                border-radius: 5px;
                overflow: hidden;
                background: #202024;
            }
            .scs-seg button {
                background: transparent;
                border: none;
                color: #b8b8c6;
                padding: 4px 10px;
                font: 500 11px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                cursor: pointer;
            }
            .scs-seg button + button {
                border-left: 1px solid rgba(255, 255, 255, 0.10);
            }
            .scs-seg button.active {
                background: var(--sc-accent, #a855f7);
                color: #ffffff;
                font-weight: 600;
            }
            .scs-vis-grid {
                display: grid;
                grid-template-columns: repeat(4, minmax(0, 1fr));
                gap: 4px;
            }
            .scs-vis-btn {
                background: #2a2a30;
                color: #dcdce4;
                border: 1px solid rgba(255, 255, 255, 0.10);
                border-radius: 4px;
                padding: 4px 4px;
                font: 500 10px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                cursor: pointer;
                text-align: center;
                white-space: nowrap;
                overflow: hidden;
                text-overflow: ellipsis;
            }
            .scs-vis-btn:hover { background: #36363e; }
            .scs-vis-btn.is-hidden {
                background: #1b1b1e;
                color: #7c7c88;
                border-style: dashed;
                text-decoration: line-through;
            }
            .scs-hidden-list {
                display: flex;
                flex-direction: column;
                gap: 4px;
            }
            .scs-hidden-item {
                display: flex;
                align-items: center;
                justify-content: space-between;
                gap: 6px;
                padding: 4px 6px;
                border-radius: 4px;
                background: #1c1c20;
                border: 1px solid rgba(255, 255, 255, 0.08);
                font-size: 11px;
                color: #c8c8d4;
            }
            .scs-hidden-item span {
                overflow: hidden;
                text-overflow: ellipsis;
                white-space: nowrap;
            }
            .scs-el-list {
                display: flex;
                flex-direction: column;
                gap: 4px;
                max-height: 240px;
                overflow-y: auto;
                scrollbar-width: thin;
                scrollbar-color: rgba(255, 255, 255, 0.20) transparent;
            }
            .scs-el-row {
                display: flex;
                align-items: center;
                justify-content: space-between;
                gap: 6px;
                padding: 4px 6px;
                border-radius: 4px;
                background: #1c1c20;
                border: 1px solid rgba(255, 255, 255, 0.08);
                font-size: 11px;
                color: #dcdce6;
                transition: border-color 0.12s ease, background-color 0.12s ease;
            }
            .scs-el-row:hover {
                background: #28282f;
                border-color: rgba(var(--sc-accent-rgb, 168, 85, 247), 0.55);
            }
            .scs-el-row.is-hidden {
                background: #17171a;
                border-style: dashed;
                color: #7c7c88;
            }
            .scs-el-name {
                flex: 1 1 auto;
                min-width: 0;
                overflow: hidden;
                text-overflow: ellipsis;
                white-space: nowrap;
            }
            .scs-el-row.is-hidden .scs-el-name {
                text-decoration: line-through;
            }
            .scs-el-actions {
                display: inline-flex;
                align-items: center;
                gap: 3px;
                flex-shrink: 0;
            }
            .scs-el-btn {
                background: #2a2a30;
                color: #dcdce4;
                border: 1px solid rgba(255, 255, 255, 0.10);
                border-radius: 4px;
                padding: 2px 5px;
                min-width: 22px;
                height: 20px;
                font: 500 10px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                line-height: 1;
                cursor: pointer;
                display: inline-flex;
                align-items: center;
                justify-content: center;
            }
            .scs-el-btn:hover { background: #383842; }
            .scs-el-btn:disabled {
                opacity: 0.35;
                cursor: default;
                pointer-events: none;
            }
            .scs-el-btn.is-toggle-hidden {
                background: rgba(var(--sc-accent-rgb, 168, 85, 247), 0.18);
                border-color: rgba(var(--sc-accent-rgb, 168, 85, 247), 0.45);
                color: #ececf4;
            }
            .scs-el-meta {
                display: inline-flex;
                align-items: center;
                gap: 6px;
                font-size: 10px;
                color: #9e9ea8;
            }
            .scs-tab.is-hidden {
                opacity: 0.55;
                text-decoration: line-through;
            }
            .scs-note {
                padding: 6px 8px;
                border-radius: 4px;
                border: 1px solid rgba(255, 255, 255, 0.10);
                background: #1c1c20;
                color: #a8a8b4;
                font-size: 11px;
                display: flex;
                align-items: center;
                justify-content: space-between;
                gap: 6px;
            }
            html.sc-design-pick #sc-design-drawer button,
            html.sc-design-pick #sc-design-drawer select,
            html.sc-design-pick #sc-design-drawer input[type=""range""],
            html.sc-design-pick #sc-design-drawer input[type=""color""],
            html.sc-design-pick #sc-design-drawer input[type=""checkbox""],
            html.sc-design-pick #sc-design-drawer .scs-thumb-img,
            html.sc-design-pick #sc-design-topbar button,
            html.sc-design-pick #sc-design-topbar input[type=""range""],
            html.sc-design-pick #sc-design-topbar input[type=""color""] {
                cursor: pointer !important;
            }
            html.sc-design-pick #sc-design-drawer input[type=""number""],
            html.sc-design-pick #sc-design-topbar input[type=""number""] {
                cursor: text !important;
            }
            html.sc-design-pick #sc-design-drawer .scs-crop-frame {
                cursor: grab !important;
            }
            html.sc-design-pick #sc-design-drawer .scs-crop-frame:active {
                cursor: grabbing !important;
            }
            #sc-design-topbar {
                position: fixed;
                top: 0;
                left: 0;
                right: 0;
                height: 40px;
                z-index: 2147483646;
                display: flex;
                align-items: center;
                justify-content: space-between;
                gap: 8px;
                padding: 0 10px;
                background: #1c1c1f;
                color: #eaeaf0;
                border-bottom: 1px solid rgba(255, 255, 255, 0.10);
                box-sizing: border-box;
                font: 400 11px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                user-select: none;
            }
            .sctb-left, .sctb-right {
                display: flex;
                align-items: center;
                gap: 6px;
                flex-shrink: 0;
            }
            .sctb-center {
                display: flex;
                align-items: center;
                gap: 5px;
                flex: 1 1 auto;
                min-width: 0;
                justify-content: center;
                overflow-x: auto;
                overflow-y: hidden;
                scrollbar-width: none;
                white-space: nowrap;
                padding: 0 4px;
            }
            .sctb-center::-webkit-scrollbar {
                display: none;
            }
            .sctb-brand {
                font-size: 12px;
                font-weight: 600;
                color: #f4f4f8;
                padding-right: 6px;
                border-right: 1px solid rgba(255, 255, 255, 0.10);
                white-space: nowrap;
            }
            #sc-design-drawer {
                position: fixed;
                top: 40px;
                right: 0;
                bottom: 0;
                width: 320px;
                max-width: 92vw;
                z-index: 2147483645;
                background: #1c1c1f;
                color: #eaeaf0;
                border-left: 1px solid rgba(255, 255, 255, 0.10);
                display: flex;
                flex-direction: column;
                overflow: hidden;
                font: 400 12px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
            }
            .scs-pos-grid {
                display: grid;
                grid-template-columns: repeat(2, minmax(0, 1fr));
                gap: 6px 8px;
            }
            .scs-num, .scqb-num {
                width: 48px;
                height: 22px;
                padding: 0 4px;
                border-radius: 4px;
                border: 1px solid rgba(255, 255, 255, 0.14);
                background: #161619;
                color: #f0f0f5;
                font: 500 11px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                font-variant-numeric: tabular-nums;
                box-sizing: border-box;
                outline: none;
            }
            .scs-num:focus, .scqb-num:focus {
                border-color: var(--sc-accent, #a855f7);
            }
            .scs-num-row {
                display: flex;
                align-items: center;
                gap: 6px;
            }
            #sc-design-hover-box {
                position: fixed;
                z-index: 2147483642;
                pointer-events: none;
                border: 2px solid var(--sc-accent, #a855f7);
                background: rgba(var(--sc-accent-rgb, 168, 85, 247), 0.08);
                border-radius: 3px;
                box-sizing: border-box;
                display: none;
            }
            #sc-design-hover-badge {
                position: fixed;
                z-index: 2147483643;
                pointer-events: none;
                background: #1c1c1f;
                color: #f4f4f8;
                border: 1px solid var(--sc-accent, #a855f7);
                border-radius: 4px;
                padding: 2px 7px;
                font: 600 11px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                white-space: nowrap;
                box-shadow: 0 4px 12px rgba(0, 0, 0, 0.45);
                display: none;
            }
            #sc-design-sel-box {
                position: fixed;
                z-index: 2147483641;
                pointer-events: none;
                border: 1px dashed var(--sc-accent, #a855f7);
                background: transparent;
                border-radius: 3px;
                box-sizing: border-box;
                display: none;
            }
            .scqb-label {
                font-weight: 600;
                color: #f4f4f8;
                padding-right: 4px;
                border-right: 1px solid rgba(255, 255, 255, 0.12);
            }
            .scqb-range {
                width: 70px;
                accent-color: var(--sc-accent, #a855f7);
                margin: 0;
            }
            .scqb-val {
                min-width: 28px;
                text-align: right;
                color: #c8c8d2;
                font-variant-numeric: tabular-nums;
            }
            .scqb-color {
                width: 22px;
                height: 20px;
                border: 1px solid rgba(255, 255, 255, 0.18);
                border-radius: 4px;
                background: transparent;
                padding: 0;
                cursor: pointer;
            }
            .scqb-btn {
                background: #2c2c32;
                color: #ececf2;
                border: 1px solid rgba(255, 255, 255, 0.12);
                border-radius: 4px;
                padding: 3px 7px;
                font: 500 11px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                cursor: pointer;
            }
            .scqb-btn:hover { background: #383842; }
            .scqb-btn:disabled {
                opacity: 0.4;
                cursor: default;
                pointer-events: none;
            }
            .scqb-hist-btn {
                padding: 3px 6px;
                min-width: 24px;
                line-height: 1.1;
                font-size: 13px;
            }
            .scqb-btn-danger {
                color: #f0b4b4;
                border-color: rgba(248, 113, 113, 0.28);
            }
            .scqb-btn-danger:hover {
                background: rgba(248, 113, 113, 0.16);
                color: #ffd0d0;
            }
            .scqb-sep {
                width: 1px;
                height: 16px;
                background: rgba(255, 255, 255, 0.12);
                margin: 0 1px;
            }
            .scqb-mini-lbl {
                color: #9e9ea8;
                font-size: 10px;
                font-weight: 600;
            }
            .scs-head {
                display: flex;
                align-items: center;
                justify-content: space-between;
                gap: 6px;
                padding: 10px 12px;
                border-bottom: 1px solid rgba(255, 255, 255, 0.08);
                background: #222226;
                flex-shrink: 0;
            }
            .scs-title { font-size: 13px; font-weight: 600; color: #f4f4f8; white-space: nowrap; }
            .scs-head-actions { display: flex; align-items: center; gap: 6px; }
            .scs-pick-btn {
                background: #2a2a30;
                color: #d4d4de;
                border: 1px solid rgba(255, 255, 255, 0.12);
                border-radius: 5px;
                padding: 4px 8px;
                font: 600 11px 'Segoe UI Variable Text', 'Segoe UI', system-ui, sans-serif;
                cursor: pointer;
                white-space: nowrap;
            }
            .scs-pick-btn:hover { background: #34343c; }
            .scs-pick-btn.active {
                background: rgba(var(--sc-accent-rgb, 168, 85, 247), 0.22);
                border-color: var(--sc-accent, #a855f7);
                color: #f8f8fc;
            }
            .scs-hint-bar {
                padding: 6px 12px;
                background: #202024;
                border-bottom: 1px solid rgba(255, 255, 255, 0.07);
                color: #a6a6b2;
                font-size: 11px;
                flex-shrink: 0;
            }
            .scs-body {
                padding: 10px 12px;
                overflow-y: auto;
                display: flex;
                flex-direction: column;
                gap: 10px;
                flex: 1;
                scrollbar-width: thin;
                scrollbar-color: rgba(255, 255, 255, 0.20) transparent;
            }
            .scs-section {
                background: #232327;
                border: 1px solid rgba(255, 255, 255, 0.08);
                border-radius: 6px;
                padding: 10px;
                display: flex;
                flex-direction: column;
                gap: 8px;
            }
            .scs-sec-title {
                font-size: 10px;
                font-weight: 600;
                text-transform: uppercase;
                letter-spacing: 0.05em;
                color: #9e9ea8;
            }
            .scs-grid-colors {
                display: grid;
                grid-template-columns: minmax(0, 1.75fr) minmax(0, 1fr);
                gap: 8px 10px;
            }
            .scs-field {
                display: flex;
                flex-direction: column;
                gap: 3px;
            }
            .scs-field label {
                display: flex;
                justify-content: space-between;
                color: #c8c8d2;
                font-size: 11px;
            }
            .scs-field input[type=""range""] {
                width: 100%;
                accent-color: var(--sc-accent, #a855f7);
                margin: 0;
            }
            .scs-row {
                display: flex;
                align-items: center;
                gap: 6px;
                flex-wrap: wrap;
            }
            .scs-select, .scs-btn {
                background: #2c2c32;
                color: #ececf2;
                border: 1px solid rgba(255, 255, 255, 0.12);
                border-radius: 5px;
                padding: 4px 8px;
                font: inherit;
                font-size: 11px;
                cursor: pointer;
            }
            .scs-select { max-width: 100%; }
            .scs-btn:hover { background: #36363e; }
            .scs-btn-primary {
                background: var(--sc-accent, #a855f7);
                border-color: transparent;
                color: #ffffff;
                font-weight: 600;
            }
            .scs-btn-primary:hover { filter: brightness(1.08); }
            .scs-tabs {
                display: flex;
                gap: 4px;
                flex-wrap: wrap;
            }
            .scs-tab {
                padding: 4px 7px;
                border-radius: 4px;
                border: 1px solid rgba(255, 255, 255, 0.10);
                background: #2a2a30;
                color: #c4c4ce;
                cursor: pointer;
                font-size: 11px;
            }
            .scs-tab.active {
                background: var(--sc-accent, #a855f7);
                color: #ffffff;
                border-color: transparent;
                font-weight: 600;
            }
            .scs-photos {
                display: flex;
                gap: 6px;
                flex-wrap: wrap;
            }
            .scs-thumb {
                width: 84px;
                background: #18181b;
                border: 1px solid rgba(255, 255, 255, 0.12);
                border-radius: 5px;
                overflow: hidden;
                display: flex;
                flex-direction: column;
            }
            .scs-thumb.selected { border-color: var(--sc-accent, #a855f7); }
            .scs-thumb-img {
                width: 84px;
                height: 50px;
                background-size: cover;
                background-position: center;
                cursor: pointer;
            }
            .scs-thumb-bar {
                display: flex;
                justify-content: space-between;
                padding: 2px;
                background: #202024;
            }
            .scs-thumb-bar button {
                background: transparent;
                border: none;
                color: #d0d0d8;
                cursor: pointer;
                font-size: 11px;
                padding: 1px 4px;
                border-radius: 3px;
            }
            .scs-thumb-bar button:hover { background: rgba(255, 255, 255, 0.12); }
            .scs-crop-box {
                background: #18181b;
                border: 1px solid rgba(255, 255, 255, 0.12);
                border-radius: 6px;
                padding: 8px;
                display: flex;
                flex-direction: column;
                gap: 6px;
            }
            .scs-crop-frame {
                width: 100%;
                height: 140px;
                border-radius: 5px;
                border: 1px solid rgba(255, 255, 255, 0.16);
                background-color: #101013;
                background-repeat: no-repeat;
                cursor: grab;
                user-select: none;
                position: relative;
            }
            .scs-crop-frame:active { cursor: grabbing; }
            .scs-crop-hint {
                position: absolute;
                left: 6px;
                bottom: 5px;
                padding: 2px 6px;
                border-radius: 4px;
                background: rgba(0, 0, 0, 0.68);
                color: #e4e4ec;
                font-size: 10px;
                pointer-events: none;
            }
            .scs-foot {
                display: flex;
                justify-content: space-between;
                align-items: center;
                padding: 9px 12px;
                border-top: 1px solid rgba(255, 255, 255, 0.08);
                background: #222226;
                flex-shrink: 0;
            }
            .scs-color {
                width: 30px;
                height: 22px;
                border: 1px solid rgba(255, 255, 255, 0.16);
                border-radius: 4px;
                background: transparent;
                padding: 0;
                cursor: pointer;
            }
        `;
        (document.head || document.documentElement).appendChild(st);
    }

    function applyPhotoStyle(el, url, photo) {
        if (!el || !url) return;
        const posX = photo ? photo.posX : 50;
        const posY = photo ? photo.posY : 50;
        const zoom = photo ? photo.zoom : 100;
        el.style.backgroundImage = 'url(""' + url.replace(/""/g, '') + '"")';
        el.style.backgroundPosition = posX.toFixed(1) + '% ' + posY.toFixed(1) + '%';
        el.style.backgroundSize = zoom.toFixed(0) + '% auto';
        el.style.backgroundRepeat = 'no-repeat';
    }

    function cssPhotoProps(url, photo) {
        if (!url) return '';
        const posX = photo ? photo.posX : 50;
        const posY = photo ? photo.posY : 50;
        const zoom = photo ? photo.zoom : 100;
        const sz = zoom.toFixed(0) + '% auto';
        return 'background-image: url(""' + url.replace(/""/g, '') + '"") !important; background-position: ' + posX.toFixed(1) + '% ' + posY.toFixed(1) + '% !important; background-size: ' + sz + ' !important; background-repeat: no-repeat !important;';
    }

    function cssRegionBgProps(url, photo, rgb, alpha, fixed) {
        if (!url) return 'background-color: rgba(' + rgb + ', ' + alpha + ') !important;';
        const posX = photo ? photo.posX : 50;
        const posY = photo ? photo.posY : 50;
        const zoom = photo ? photo.zoom : 100;
        const sz = zoom.toFixed(0) + '% auto';
        const safeUrl = url.replace(/""/g, '');
        const att = fixed ? ' background-attachment: fixed !important;' : '';
        return 'background-color: transparent !important; background-image: url(""' + safeUrl + '"") !important; background-position: ' + posX.toFixed(1) + '% ' + posY.toFixed(1) + '% !important; background-size: ' + sz + ' !important; background-repeat: no-repeat !important;' + att;
    }

    function stopSlideTimer() {
        if (slideTimer) {
            clearInterval(slideTimer);
            slideTimer = null;
        }
    }

    function renderGlobalBg(pageCfg, forceImmediate) {
        const wrap = ensureStudioDom();
        if (!wrap) return;
        const isCustom = window.__scDesktopThemeId === 'custom';
        const g = pageCfg.regions.global;
        const photos = (g && g.photos) ? g.photos : [];
        const legacyBg = document.getElementById('sc-desktop-custom-bg');
        const legacyDim = document.getElementById('sc-desktop-custom-bg-dim');

        const dimEl = document.getElementById('sc-studio-bg-dim');

        if (!isCustom || photos.length === 0) {
            wrap.style.display = 'none';
            if (dimEl) {
                dimEl.style.opacity = '0';
                dimEl.style.backgroundColor = 'transparent';
            }
            stopSlideTimer();
            lastAppliedBgKey = '';
            return;
        }

        if (legacyBg) legacyBg.style.display = 'none';
        if (legacyDim) legacyDim.style.display = 'none';
        wrap.style.display = 'block';

        const layerA = document.getElementById('sc-studio-bg-a');
        const layerB = document.getElementById('sc-studio-bg-b');
        const blurPx = Math.max(0, Math.min(24, Number(studioCfg.general.blur) || 0));
        const dimPct = Math.max(0, Math.min(90, Number(studioCfg.general.dim) || 0));
        layerA.style.filter = 'blur(' + blurPx + 'px)';
        layerB.style.filter = 'blur(' + blurPx + 'px)';
        dimEl.style.opacity = '1';
        dimEl.style.backgroundColor = 'rgba(10, 10, 14, ' + (dimPct / 100).toFixed(2) + ')';

        if (slideIndex >= photos.length) slideIndex = 0;
        const curPhoto = photos[slideIndex];
        const bgKey = curPhoto.id + ':' + curPhoto.posX + ':' + curPhoto.posY + ':' + curPhoto.zoom + ':' + blurPx + ':' + dimPct;

        dbGetPhoto(curPhoto.id).then(function (url) {
            if (!url || window.__scDesktopThemeId !== 'custom') return;
            if (bgKey === lastAppliedBgKey && !forceImmediate) return;
            const samePhoto = lastAppliedBgKey.split(':')[0] === curPhoto.id;
            lastAppliedBgKey = bgKey;
            if (samePhoto) {
                const curEl = activeLayerIdx === 0 ? layerA : layerB;
                applyPhotoStyle(curEl, url, curPhoto);
                curEl.style.opacity = '1';
            } else {
                const nextIdx = activeLayerIdx === 0 ? 1 : 0;
                const nextEl = nextIdx === 0 ? layerA : layerB;
                const prevEl = activeLayerIdx === 0 ? layerA : layerB;
                applyPhotoStyle(nextEl, url, curPhoto);
                nextEl.style.opacity = '1';
                prevEl.style.opacity = '0';
                activeLayerIdx = nextIdx;
            }
        });

        stopSlideTimer();
        if (photos.length > 1) {
            const intervalMs = Math.max(5, Number(pageCfg.slideshowInterval) || 30) * 1000;
            slideTimer = setInterval(function () {
                if (window.__scDesktopThemeId !== 'custom') return;
                const eff = getEffectivePageCfg(location.pathname || '/');
                const arr = eff.regions.global.photos || [];
                if (arr.length <= 1) return;
                slideIndex = (slideIndex + 1) % arr.length;
                renderGlobalBg(eff, true);
                syncAutoPhotoAccent(eff);
            }, intervalMs);
        }
    }

    const CORE_PANEL_DEFS = {
        header:  { label: 'Header',       selector: '.header' },
        main:    { label: 'Main Content', selector: '.l-main' },
        sidebar: { label: 'Sidebar',      selector: '.l-sidebar-right' },
        player:  { label: 'Player Bar',   selector: '.playControls' }
    };

    const PANEL_SIZE_META = {
        sidebar: { prop: 'width',  label: 'Width',     shortLabel: 'W', min: 200, max: 520,  fallback: 300 },
        main:    { prop: 'width',  label: 'Max Width', shortLabel: 'W', min: 800, max: 1920, fallback: 960 },
        header:  { prop: 'height', label: 'Height',    shortLabel: 'H', min: 36,  max: 80,   fallback: 46  },
        player:  { prop: 'height', label: 'Height',    shortLabel: 'H', min: 40,  max: 88,   fallback: 48  }
    };

    const SIDEBAR_HEIGHT_META = { prop: 'height', label: 'Max Height', shortLabel: 'H', min: 240, max: 1200, fallback: 600 };

    const MOVABLE_PANELS = {
        main: true,
        sidebar: true,
        header: true,
        player: true,
        lyrics: true
    };

    function ensureLayoutObj() {
        if (!studioCfg.layout || typeof studioCfg.layout !== 'object') {
            studioCfg.layout = defaultLayout();
        }
        if (!Array.isArray(studioCfg.layout.hidden)) studioCfg.layout.hidden = [];
        if (!Array.isArray(studioCfg.layout.sidebarOrder)) studioCfg.layout.sidebarOrder = [];
        const defPanels = defaultLayout().panels;
        if (!studioCfg.layout.panels || typeof studioCfg.layout.panels !== 'object') {
            studioCfg.layout.panels = defPanels;
        }
        const pKeys = Object.keys(defPanels);
        for (let i = 0; i < pKeys.length; i++) {
            const pk = pKeys[i];
            if (!studioCfg.layout.panels[pk] || typeof studioCfg.layout.panels[pk] !== 'object') {
                studioCfg.layout.panels[pk] = defPanels[pk];
            } else {
                if (typeof studioCfg.layout.panels[pk].offsetX !== 'number' || !isFinite(studioCfg.layout.panels[pk].offsetX)) {
                    studioCfg.layout.panels[pk].offsetX = 0;
                }
                if (typeof studioCfg.layout.panels[pk].offsetY !== 'number' || !isFinite(studioCfg.layout.panels[pk].offsetY)) {
                    studioCfg.layout.panels[pk].offsetY = 0;
                }
            }
        }
        if (!studioCfg.layout.global || typeof studioCfg.layout.global !== 'object') {
            studioCfg.layout.global = defaultLayout().global;
        }
        return studioCfg.layout;
    }

    function isCorePanelHidden(key) {
        const lay = ensureLayoutObj();
        const id = 'panel:' + key;
        return lay.hidden.some(function (h) { return h.id === id; });
    }

    function toggleCorePanelHidden(key, forceHide) {
        const def = CORE_PANEL_DEFS[key];
        if (!def) return;
        const lay = ensureLayoutObj();
        const id = 'panel:' + key;
        const idx = lay.hidden.findIndex(function (h) { return h.id === id; });
        const shouldHide = typeof forceHide === 'boolean' ? forceHide : (idx === -1);
        if (shouldHide && idx === -1) {
            lay.hidden.push({ id: id, label: def.label, selector: def.selector, region: key });
        } else if (!shouldHide && idx !== -1) {
            lay.hidden.splice(idx, 1);
        }
        saveConfig();
    }

    function hideBlockEntry(block) {
        if (!block || !block.selector) return;
        const lay = ensureLayoutObj();
        const id = block.id || ('block:' + block.selector);
        if (lay.hidden.some(function (h) { return h.id === id; })) return;
        lay.hidden.push({ id: id, label: block.label || block.selector, selector: block.selector, region: block.region || '' });
        saveConfig();
    }

    function restoreHiddenById(id) {
        const lay = ensureLayoutObj();
        const idx = lay.hidden.findIndex(function (h) { return h.id === id; });
        if (idx !== -1) {
            lay.hidden.splice(idx, 1);
            saveConfig();
        }
    }

    function applyLayoutCss() {
        const lay = ensureLayoutObj();
        const styleId = 'sc-custom-studio-layout-css';
        let st = document.getElementById(styleId);
        const css = [];

        const sidebarHidden = isCorePanelHidden('sidebar');
        const headerHidden = isCorePanelHidden('header');
        const playerHidden = isCorePanelHidden('player');
        const mainHidden = isCorePanelHidden('main');
        const pMain = lay.panels.main || {};
        const pSide = lay.panels.sidebar || {};
        const pHead = lay.panels.header || {};
        const pPlay = lay.panels.player || {};
        const pLyr = lay.panels.lyrics || {};
        const gLay = lay.global || {};

        // Hidden panels & blocks (applies across all themes)
        for (let i = 0; i < lay.hidden.length; i++) {
            const h = lay.hidden[i];
            if (!h || !h.selector) continue;
            // Guard against ever hiding studio UI
            if (h.selector.indexOf('sc-design') !== -1 || h.selector.indexOf('sc-studio') !== -1) continue;
            css.push(h.selector + ' { display: none !important; }');
        }
        if (headerHidden) {
            css.push('.l-container.l-content { padding-top: 0 !important; }');
        }
        if (playerHidden) {
            css.push('body, .l-container.l-content { padding-bottom: 0 !important; }');
        }
        if (sidebarHidden) {
            css.push('.l-main, .l-fluid-fixed .l-main { margin-right: 0 !important; margin-left: 0 !important; padding-right: 0 !important; }');
        }

        // Sidebar inner module reorder (only emitted when user has reordered)
        if (!sidebarHidden && Array.isArray(lay.sidebarOrder) && lay.sidebarOrder.length > 0) {
            css.push('.l-sidebar-right, .l-sidebar-right [data-sc-mod-parent=""1""] { display: flex !important; flex-direction: column !important; }');
            css.push('.l-sidebar-right > [data-sc-mod], .l-sidebar-right [data-sc-mod-parent=""1""] > [data-sc-mod] { order: 999; }');
            for (let i = 0; i < lay.sidebarOrder.length; i++) {
                const modSlug = lay.sidebarOrder[i];
                if (!modSlug || !/^[a-z0-9_-]+$/i.test(modSlug)) continue;
                css.push('.l-sidebar-right [data-sc-mod=""' + modSlug + '""] { order: ' + (i + 1) + ' !important; }');
            }
        }

        const hasContentOffset = !!(pMain.offsetX || pMain.offsetY || pSide.offsetX || pSide.offsetY);

        // Flex layout rules for Sidebar Position, Sidebar Width, Main Max Width, or hidden Sidebar
        const needFlexLayout = (lay.sidebarPos === 'left' || pSide.width !== null || pMain.width !== null || sidebarHidden) && !mainHidden;
        if (needFlexLayout) {
            const sbW = pSide.width !== null ? pSide.width : 300;
            css.push('.l-fluid-fixed { display: flex !important; flex-direction: row !important; align-items: flex-start !important; gap: 24px !important; position: relative !important; }');
            css.push('.l-fluid-fixed::before, .l-fluid-fixed::after { display: none !important; content: none !important; }');
            css.push('.l-fluid-fixed > .l-main, .l-main { position: relative !important; top: auto !important; left: auto !important; right: auto !important; float: none !important; margin-left: 0 !important; margin-right: 0 !important; flex: 1 1 0% !important; min-width: 0 !important; width: auto !important; order: 1 !important; box-sizing: border-box !important; }');
            if (!sidebarHidden) {
                css.push('.l-fluid-fixed > .l-sidebar-right, .l-sidebar-right { position: relative !important; top: auto !important; left: auto !important; right: auto !important; float: none !important; margin: 0 !important; flex: 0 0 ' + sbW + 'px !important; width: ' + sbW + 'px !important; max-width: ' + sbW + 'px !important; min-width: 0 !important; box-sizing: border-box !important; order: ' + (lay.sidebarPos === 'left' ? '0' : '2') + ' !important; }');
            }
            if (pMain.width !== null) {
                const sbExtra = sidebarHidden ? 0 : (sbW + 24);
                const containerMax = pMain.width + sbExtra + 60;
                css.push('.l-container.l-content { width: 100% !important; max-width: min(' + containerMax + 'px, 100%) !important; box-sizing: border-box !important;' + (hasContentOffset ? ' overflow: visible !important;' : ' overflow-x: hidden !important;') + ' }');
                css.push('.l-main, .l-fluid-fixed > .l-main { max-width: min(' + pMain.width + 'px, 100%) !important; }');
                if (sidebarHidden) {
                    css.push('.l-fluid-fixed { justify-content: center !important; }');
                }
            } else if (pSide.width !== null && !sidebarHidden) {
                const minContainer = Math.max(1240, 860 + sbW + 84);
                css.push('.l-container.l-content { width: 100% !important; max-width: min(' + minContainer + 'px, 100%) !important; box-sizing: border-box !important;' + (hasContentOffset ? ' overflow: visible !important;' : '') + ' }');
            }
        } else if (hasContentOffset) {
            css.push('.l-container.l-content { overflow: visible !important; }');
        }

        // Protect full-width bottom player bar when not hidden
        if (!playerHidden) {
            css.push('html:not(.sc-desktop-mini) .playControls { position: fixed !important; left: 0 !important; right: 0 !important; bottom: 0 !important; width: 100% !important; max-width: 100% !important; z-index: 1000 !important; visibility: visible !important; }');
            css.push('html:not(.sc-desktop-mini) .playControls__inner, html:not(.sc-desktop-mini) .playControls__elements { max-width: 100% !important; box-sizing: border-box !important; }');
        }

        // Header height
        if (pHead.height !== null && !headerHidden) {
            const hh = pHead.height;
            const delta = hh - 46;
            css.push('.header, .header__inner, .header__logo, .header__logoLink { height: ' + hh + 'px !important; min-height: ' + hh + 'px !important; }');
            css.push('.header__inner { display: flex !important; align-items: center !important; }');
            css.push('.header__navMenu > li, .header__navMenu > li > a { height: ' + hh + 'px !important; line-height: ' + hh + 'px !important; }');
            if (delta !== 0) {
                css.push('#content { margin-top: ' + delta + 'px !important; }');
            }
        }

        // Player bar height
        if (pPlay.height !== null && !playerHidden) {
            const ph = pPlay.height;
            css.push('.playControls, .playControls__inner, .playControls__wrapper, .playControls__bg { height: ' + ph + 'px !important; min-height: ' + ph + 'px !important; }');
            css.push('.playControls__elements { height: ' + ph + 'px !important; align-items: center !important; }');
            css.push('body, .l-container.l-content { padding-bottom: ' + (ph + 16) + 'px !important; }');
        }

        // Sidebar max height & safe clearance above player bar
        if (!sidebarHidden) {
            if (pSide.height !== null) {
                css.push('.l-sidebar-right, .l-fluid-fixed > .l-sidebar-right { max-height: ' + pSide.height + 'px !important; overflow-y: auto !important; overflow-x: hidden !important; scrollbar-width: thin !important; padding-bottom: 12px !important; box-sizing: border-box !important; }');
            } else {
                const headClr = headerHidden ? 0 : (pHead.height !== null ? pHead.height : 46);
                const playClr = playerHidden ? 0 : (pPlay.height !== null ? pPlay.height : 48);
                const sideClr = headClr + playClr + 16;
                css.push('.l-sidebar-right, .l-fluid-fixed > .l-sidebar-right { max-height: calc(100vh - ' + sideClr + 'px) !important; overflow-y: auto !important; overflow-x: hidden !important; scrollbar-width: thin !important; padding-bottom: 12px !important; box-sizing: border-box !important; }');
            }
        }

        // Corner radius (global default first, then per-region overrides)
        if (gLay.radius !== null) {
            css.push('.l-main, .l-sidebar-right, .homeSduiEmbed, .sidebarModule { border-radius: ' + gLay.radius + 'px !important; }');
        }
        if (pMain.radius !== null) {
            css.push('.l-main, .homeSduiEmbed { border-radius: ' + pMain.radius + 'px !important; }');
        }
        if (pSide.radius !== null) {
            css.push('.l-sidebar-right, .l-sidebar-right .sidebarModule { border-radius: ' + pSide.radius + 'px !important; }');
        }
        if (pHead.radius !== null) {
            css.push('.header { border-radius: ' + pHead.radius + 'px !important; }');
        }
        if (pPlay.radius !== null) {
            css.push('.playControls, .playControls__inner, .playControls__bg { border-radius: ' + pPlay.radius + 'px !important; }');
        }
        if (pLyr.radius !== null) {
            css.push('#sc-lyr-page .card, #sc-lyr-page .vibe, #sc-lyr-page .stage, #sc-lyr-page .top, #sc-lyr-page .isl { border-radius: ' + pLyr.radius + 'px !important; }');
        }

        // Panel padding (global default first, then per-region overrides)
        if (gLay.padding !== null) {
            css.push('.l-main, .l-sidebar-right { padding: ' + gLay.padding + 'px !important; box-sizing: border-box !important; }');
        }
        if (pMain.padding !== null) {
            css.push('.l-main { padding: ' + pMain.padding + 'px !important; box-sizing: border-box !important; }');
        }
        if (pSide.padding !== null) {
            css.push('.l-sidebar-right { padding: ' + pSide.padding + 'px !important; box-sizing: border-box !important; }');
        }
        if (pHead.padding !== null) {
            css.push('.header__inner { padding-left: ' + pHead.padding + 'px !important; padding-right: ' + pHead.padding + 'px !important; box-sizing: border-box !important; }');
        }
        if (pPlay.padding !== null) {
            css.push('.playControls__elements { padding-left: ' + pPlay.padding + 'px !important; padding-right: ' + pPlay.padding + 'px !important; box-sizing: border-box !important; }');
        }
        if (pLyr.padding !== null) {
            css.push('#sc-lyr-page .card, #sc-lyr-page .vibe { padding: ' + pLyr.padding + 'px !important; box-sizing: border-box !important; }');
        }

        // Free panel positioning offsets (X / Y, using CSS translate so it never collides with transform)
        const offsetSelectors = {
            main: '.l-main',
            sidebar: '.l-sidebar-right',
            header: '.header',
            player: 'html:not(.sc-desktop-mini) .playControls',
            lyrics: '#sc-lyr-page.on, #scl-overlay'
        };
        const offKeys = ['main', 'sidebar', 'header', 'player', 'lyrics'];
        for (let i = 0; i < offKeys.length; i++) {
            const ok = offKeys[i];
            if (isCorePanelHidden(ok)) continue;
            const po = lay.panels[ok];
            if (!po) continue;
            const ox = Math.round(Number(po.offsetX) || 0);
            const oy = Math.round(Number(po.offsetY) || 0);
            if (ox !== 0 || oy !== 0) {
                css.push(offsetSelectors[ok] + ' { translate: ' + ox + 'px ' + oy + 'px !important; }');
            }
        }

        if (css.length === 0) {
            if (st) st.textContent = '';
            return;
        }
        if (!st) {
            st = document.createElement('style');
            st.id = styleId;
            (document.head || document.documentElement).appendChild(st);
        }
        st.textContent = css.join('\n');
    }

    async function applyStudioAll(forceImmediate) {
        ensureBaseStyle();
        stampPanelModules();
        attachSidebarObserver();
        applyLayoutCss();
        const isCustom = window.__scDesktopThemeId === 'custom';
        const dynId = 'sc-custom-studio-dyn-css';
        let dyn = document.getElementById(dynId);
        if (!isCustom) {
            if (dyn) dyn.textContent = '';
            const wrap = document.getElementById('sc-studio-bg-wrap');
            if (wrap) wrap.style.display = 'none';
            stopSlideTimer();
            photoAccentSeq++;
            currentAutoAccentPhotoId = '';
            currentAutoAccent = '';
            window.__scPhotoAccentActive = false;
            lastAppliedAccentKey = '';
            if (document.documentElement && document.documentElement.style && !window.__scDesktopDynamicAccent) {
                document.documentElement.style.removeProperty('--sc-accent');
                document.documentElement.style.removeProperty('--sc-accent-rgb');
            }
            window.__scCustomStudioState = null;
            window.__scCustomStudioRev = studioRev;
            return;
        }

        const pageCfg = getEffectivePageCfg(location.pathname || '/');
        renderGlobalBg(pageCfg, forceImmediate);

        const activePh = studioCfg.autoPhotoAccent ? getActiveAccentPhoto(pageCfg) : null;
        if (studioCfg.autoPhotoAccent && activePh && activePh.id) {
            window.__scPhotoAccentActive = true;
            if (photoAccentCache.has(activePh.id)) {
                currentAutoAccentPhotoId = activePh.id;
                currentAutoAccent = photoAccentCache.get(activePh.id) || '';
            }
        } else {
            window.__scPhotoAccentActive = false;
            currentAutoAccentPhotoId = '';
            currentAutoAccent = '';
        }
        // Kick off photo accent extraction immediately without waiting for region bg image reads
        syncAutoPhotoAccent(pageCfg);

        const gen = studioCfg.general;
        const accent = getEffectiveAccent();
        const accentRgb = hexToRgbStr(accent);
        const surfRgb = hexToRgbStr(gen.surfaceTint || '#141418');
        const surfAlpha = (Math.max(0, Math.min(100, Number(gen.surfaceOpacity) || 62)) / 100).toFixed(2);
        const surf2Alpha = Math.min(0.95, parseFloat(surfAlpha) + 0.12).toFixed(2);

        const lay = studioCfg.layout || defaultLayout();
        const pPlay = (lay.panels && lay.panels.player) ? lay.panels.player : {};
        const playerHidden = isCorePanelHidden('player');
        const botPad = playerHidden ? 0 : (pPlay.height !== null && pPlay.height !== undefined ? (pPlay.height + 16) : 64);

        const css = [];
        css.push('html.sc-theme-custom {');
        if (window.__scPhotoAccentActive || !window.__scDesktopDynamicAccent) {
            css.push('  --sc-accent: ' + accent + ' !important;');
            css.push('  --sc-accent-rgb: ' + accentRgb + ' !important;');
        }
        css.push('  --sc-bg-rgb: ' + surfRgb + ' !important;');
        css.push('  --sc-surface: rgba(' + surfRgb + ', ' + surfAlpha + ') !important;');
        css.push('  --sc-surface-2: rgba(' + surfRgb + ', ' + surf2Alpha + ') !important;');
        css.push('  --sc-scroll-track: transparent !important;');
        css.push('}');
        css.push('html.sc-theme-custom, html.sc-theme-custom body { margin: 0 !important; padding-right: 0 !important; }');
        css.push('html.sc-theme-custom body, html.sc-theme-custom #app, html.sc-theme-custom #content, html.sc-theme-custom .l-container.l-content, html.sc-theme-custom .l-fluid-fixed { min-height: 100vh !important; }');

        const regionSelectors = {
            main: 'html.sc-theme-custom .l-main, html.sc-theme-custom .l-fluid-fixed .l-main',
            sidebar: 'html.sc-theme-custom .l-sidebar-right',
            header: 'html.sc-theme-custom .header',
            player: 'html.sc-theme-custom .playControls::before',
            lyrics: 'html.sc-theme-custom #sc-lyr-page .card, html.sc-theme-custom #sc-lyr-page .vibe, html.sc-theme-custom #sc-lyr-page .stage, html.sc-theme-custom #sc-lyr-page .top, html.sc-theme-custom #sc-lyr-page .isl'
        };

        const rMain = pageCfg.regions.main;
        const rSide = pageCfg.regions.sidebar;
        const mainEn = !!(rMain && rMain.enabled);
        const sideEn = !!(rSide && rSide.enabled);
        const mainHasPhotos = !!(mainEn && rMain.photos && rMain.photos.length > 0);
        const seamlessMainBg = mainHasPhotos && !sideEn;

        if (!sideEn) {
            css.push('html.sc-theme-custom .l-sidebar-right, html.sc-theme-custom .streamSidebar { background: transparent !important; background-color: transparent !important; box-shadow: none !important; border: 0 !important; }');
        }
        if (!mainEn) {
            css.push('html.sc-theme-custom .l-main, html.sc-theme-custom #content, html.sc-theme-custom .l-container.l-content, html.sc-theme-custom .l-fluid-fixed, html.sc-theme-custom .homeSduiEmbed { background: transparent !important; background-color: transparent !important; box-shadow: none !important; }');
        } else if (seamlessMainBg) {
            css.push('html.sc-theme-custom .l-main, html.sc-theme-custom .l-fluid-fixed .l-main, html.sc-theme-custom .l-container.l-content, html.sc-theme-custom .l-fluid-fixed, html.sc-theme-custom .homeSduiEmbed { background: transparent !important; background-color: transparent !important; box-shadow: none !important; }');
        } else {
            css.push('html.sc-theme-custom #content, html.sc-theme-custom .l-container.l-content, html.sc-theme-custom .l-fluid-fixed, html.sc-theme-custom .homeSduiEmbed { background: transparent !important; background-color: transparent !important; box-shadow: none !important; }');
        }

        const regionState = {};
        const rKeys = ['main', 'sidebar', 'header', 'player', 'lyrics'];
        for (let i = 0; i < rKeys.length; i++) {
            const rk = rKeys[i];
            const r = pageCfg.regions[rk];
            if (r && r.enabled) {
                const rgb = hexToRgbStr(r.color || gen.surfaceTint || '#141418');
                const alpha = (Math.max(0, Math.min(100, Number(r.opacity))) / 100).toFixed(2);
                regionState[rk] = { enabled: true, rgb: rgb, alpha: parseFloat(alpha) };
                let ph = null;
                let url = '';
                if (r.photos && r.photos.length > 0) {
                    ph = r.photos[slideIndex % r.photos.length];
                    url = await dbGetPhoto(ph.id);
                }
                if (rk === 'lyrics') {
                    css.push(regionSelectors.lyrics + ' { background-color: rgba(' + rgb + ', ' + alpha + ') !important; }');
                    if (url) {
                        css.push('html.sc-theme-custom #sc-lyr-page { ' + cssPhotoProps(url, ph) + ' }');
                    }
                } else if (rk === 'main') {
                    const bgCss = cssRegionBgProps(url, ph, rgb, alpha, true);
                    const targetSel = (url && !sideEn) ? 'html.sc-theme-custom #content' : regionSelectors.main;
                    css.push(targetSel + ' { ' + bgCss + ' min-height: 100vh !important; padding-bottom: ' + botPad + 'px !important; margin-bottom: 0 !important; }');
                } else if (rk === 'sidebar') {
                    const bgCss = cssRegionBgProps(url, ph, rgb, alpha, true);
                    css.push(regionSelectors.sidebar + ' { ' + bgCss + ' padding-bottom: ' + botPad + 'px !important; margin-bottom: 0 !important; }');
                } else {
                    const photoCss = url ? cssPhotoProps(url, ph) : '';
                    css.push(regionSelectors[rk] + ' { background-color: rgba(' + rgb + ', ' + alpha + ') !important; ' + photoCss + ' }');
                }
            } else {
                regionState[rk] = { enabled: false, rgb: surfRgb, alpha: parseFloat(surfAlpha) };
            }
        }

        if (!dyn) {
            dyn = document.createElement('style');
            dyn.id = dynId;
            (document.head || document.documentElement).appendChild(dyn);
        }
        dyn.textContent = css.join('\n');

        window.__scCustomStudioState = {
            surfaceRgb: surfRgb,
            surfaceAlpha: parseFloat(surfAlpha),
            accent: accent,
            accentRgb: accentRgb,
            main: regionState.main,
            sidebar: regionState.sidebar
        };
        updateDynamicAccentVars();
        window.__scCustomStudioRev = studioRev;
    }

    // Watch SPA navigation
    function checkRouteChange() {
        const cur = normalizePath(location.pathname || '/');
        if (cur !== lastRoutePath) {
            lastRoutePath = cur;
            slideIndex = 0;
            applyStudioAll(true);
            setTimeout(function () { stampPanelModules(); attachSidebarObserver(); }, 350);
            setTimeout(function () { stampPanelModules(); attachSidebarObserver(); }, 1100);
        } else {
            attachSidebarObserver();
            if (document.querySelector('.l-sidebar-right > :not([data-sc-mod]):not([data-sc-mod-parent]):not(.mobileApps):not(.mobileAppsButtons):not(.l-footer):not(.localeSelector):not(script):not(style), .l-sidebar-right [data-sc-mod-parent=""1""] > :not([data-sc-mod]):not(.mobileApps):not(.mobileAppsButtons):not(.l-footer):not(.localeSelector):not(script):not(style)')) {
                stampPanelModules();
            }
        }
    }
    try {
        const origPush = history.pushState;
        history.pushState = function () {
            const r = origPush.apply(this, arguments);
            setTimeout(checkRouteChange, 50);
            return r;
        };
        const origReplace = history.replaceState;
        history.replaceState = function () {
            const r = origReplace.apply(this, arguments);
            setTimeout(checkRouteChange, 50);
            return r;
        };
        window.addEventListener('popstate', function () { setTimeout(checkRouteChange, 50); });
    } catch (_) {}
    setInterval(checkRouteChange, 600);

    // Hook theme switching so Studio activates/deactivates cleanly
    setInterval(function () {
        const isCustom = window.__scDesktopThemeId === 'custom';
        const hadState = !!window.__scCustomStudioState;
        if (isCustom && !hadState) applyStudioAll(true);
        else if (!isCustom && hadState) applyStudioAll(true);
    }, 500);

    // Visual Design Mode (non-blocking right-side Inspector + live region picker)
    let activeDesignClose = null;

    function getRegionLabel(key) {
        for (let i = 0; i < REGIONS.length; i++) {
            if (REGIONS[i].key === key) return REGIONS[i].label;
        }
        return 'Global';
    }

    function queryElementForRegion(key) {
        if (key === 'lyrics') return document.querySelector('#sc-lyr-page.on') || document.querySelector('#scl-overlay');
        if (key === 'player') return document.querySelector('.playControls');
        if (key === 'header') return document.querySelector('.header');
        if (key === 'sidebar') return document.querySelector('.l-sidebar-right, [class*=""sidebarRight""]');
        if (key === 'main') return document.querySelector('.l-main') || document.querySelector('.homeSduiEmbed') || document.querySelector('#content');
        return document.documentElement;
    }

    function isSemanticClassName(cls) {
        if (!cls || cls.length < 3 || cls.length > 48) return false;
        if (/^(css|sc|mui|Mui|l-|g-|m-|p-|is-|has-|active|selected|hidden|visible|clearfix|u-|js-)/i.test(cls)) return false;
        if (/^[a-z]{1,2}[0-9a-z_-]{1,3}$/i.test(cls)) return false;
        if (/[0-9a-f]{7,}/i.test(cls)) return false;
        return /^[a-zA-Z][a-zA-Z0-9_-]*$/.test(cls);
    }

    function escapeCssIdent(s) {
        if (window.CSS && typeof window.CSS.escape === 'function') return window.CSS.escape(s);
        return String(s).replace(/([^a-zA-Z0-9_-])/g, '\\$1');
    }

    function extractBlockLabel(el, fallback) {
        if (!el) return fallback;
        try {
            const h = el.querySelector('h1, h2, h3, .sidebarHeader__title, .sidebarModule__header');
            if (h && h.textContent) {
                const txt = h.textContent.replace(/\s+/g, ' ').trim();
                if (txt && txt.length <= 42) return txt;
            }
        } catch (_) {}
        return fallback;
    }

    function slugifyModName(s) {
        return String(s || '')
            .toLowerCase()
            .replace(/['""’`]/g, '')
            .replace(/[^a-z0-9]+/g, '-')
            .replace(/^-+|-+$/g, '')
            .slice(0, 40);
    }

    function escapeHtmlText(s) {
        return String(s || '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/""/g, '&quot;');
    }

    function isIgnoredSidebarModule(el) {
        if (!el || !el.tagName) return true;
        const tag = el.tagName.toLowerCase();
        if (tag === 'script' || tag === 'style' || tag === 'link' || tag === 'meta' || tag === 'noscript') return true;
        if (el.id && (el.id.indexOf('sc-design') === 0 || el.id.indexOf('sc-studio') === 0)) return true;
        if (el.matches && el.matches('.mobileApps, .mobileAppsButtons, .l-footer, footer.l-footer, .localeSelector')) return true;
        if (el.querySelector && el.querySelector(':scope > .mobileAppsButtons, :scope > .mobileApps, :scope > .l-footer, :scope > .localeSelector')) {
            const hasOther = el.querySelector(':scope > :not(.mobileAppsButtons):not(.mobileApps):not(.l-footer):not(.localeSelector):not(script):not(style)');
            if (!hasOther) return true;
        }
        if (el.matches && el.matches('.sidebarModule')) {
            if (el.querySelector('.mobileAppsButtons, .mobileApps, .l-footer, .localeSelector')) {
                const text = (el.textContent || '').replace(/\s+/g, ' ').trim();
                if (!el.querySelector('iframe.webiEmbeddedModuleIframe') && text.length < 120) return true;
            }
        }
        return false;
    }

    function resolveSidebarModMeta(el, idx) {
        if (!el) return { slug: 'mod-' + (idx + 1), label: 'Sidebar Module ' + (idx + 1) };
        const iframe = el.matches('iframe.webiEmbeddedModuleIframe') ? el : el.querySelector('iframe.webiEmbeddedModuleIframe');
        if (iframe) {
            const src = String(iframe.getAttribute('src') || '');
            if (src.indexOf('credit-tracker') !== -1 || src.indexOf('artist-tools') !== -1 || src.indexOf('insights') !== -1) {
                return { slug: 'credit-tracker', label: 'Insights / Artist Tools', altId: 'block:credit-tracker' };
            }
            const m = src.match(/\/([a-z0-9_-]{3,36})(?:\?|#|$)/i);
            if (m && m[1]) {
                const s = slugifyModName(m[1]);
                if (s && s !== 'embed' && s !== 'index') {
                    const pretty = m[1].replace(/[-_]+/g, ' ').replace(/\b\w/g, function (c) { return c.toUpperCase(); });
                    return { slug: s, label: pretty };
                }
            }
        }
        const clsList = Array.prototype.slice.call(el.classList || []);
        const nestedMod = el.querySelector('.sidebarModule');
        const allCls = clsList.concat(nestedMod ? Array.prototype.slice.call(nestedMod.classList || []) : []);
        const clsJoined = allCls.join(' ');
        if (/\blikesModule\b/i.test(clsJoined)) return { slug: 'likes', label: 'Likes' };
        if (/\b(listeningHistory|historyModule)\b/i.test(clsJoined)) return { slug: 'listening-history', label: 'Listening History' };
        if (/\bwhoToFollow\b/i.test(clsJoined)) return { slug: 'who-to-follow', label: 'Artists you should follow' };
        if (/\b(newTracks|artistShortcutsModule)\b/i.test(clsJoined)) return { slug: 'new-tracks', label: 'New Tracks' };
        if (/\b(homeCreditTracker|creditTracker|artistTools|insightsModule)\b/i.test(clsJoined)) return { slug: 'credit-tracker', label: 'Insights / Artist Tools', altId: 'block:credit-tracker' };

        const heading = extractBlockLabel(el, '');
        if (heading) {
            if (/\bnew\s*tracks?/i.test(heading)) return { slug: 'new-tracks', label: 'New Tracks' };
            if (/artists?\s+you\s+should\s+follow|who\s+to\s+follow/i.test(heading)) return { slug: 'who-to-follow', label: 'Artists you should follow' };
            if (/^likes(\b|view|\d)/i.test(heading)) return { slug: 'likes', label: 'Likes' };
            if (/listening\s+history/i.test(heading)) return { slug: 'listening-history', label: 'Listening History' };
            if (/\b(insights?|artist\s+tools?|credit\s*tracker|upload\s+limit|next\s+pro)\b/i.test(heading)) {
                return { slug: 'credit-tracker', label: 'Insights / Artist Tools', altId: 'block:credit-tracker' };
            }
            const slugH = slugifyModName(heading);
            if (slugH) return { slug: slugH, label: heading };
        }

        for (let i = 0; i < allCls.length; i++) {
            const c = allCls[i];
            if (isSemanticClassName(c) && c !== 'sidebarModule' && c !== 'sidebarContent' && c !== 'webiEmbeddedModule') {
                const slugC = slugifyModName(c.replace(/Module$/i, ''));
                const labelC = c.replace(/Module$/i, '').replace(/([a-z])([A-Z])/g, '$1 $2').replace(/[-_]+/g, ' ').trim();
                if (slugC) return { slug: slugC, label: labelC || ('Module ' + (idx + 1)) };
            }
        }
        return { slug: 'mod-' + (idx + 1), label: 'Sidebar Block ' + (idx + 1) };
    }

    function isSidebarModuleWrapper(el) {
        if (!el || !el.matches || !el.children || el.children.length === 0) return false;
        if (el.matches('.sidebarModule, iframe.webiEmbeddedModuleIframe')) return false;
        if (el.matches('.streamSidebar')) return true;
        if (el.querySelector(':scope > .mobileApps, :scope > .mobileAppsButtons, :scope > .l-footer, :scope > .localeSelector')) {
            return !!el.querySelector('.sidebarModule:not(.mobileApps), iframe.webiEmbeddedModuleIframe');
        }
        if (el.querySelectorAll('.sidebarModule').length > 1) return true;
        if (el.children.length === 1 && el.querySelector('.streamSidebar')) return true;
        return false;
    }

    function getSidebarModuleElements() {
        const sidebar = document.querySelector('.l-sidebar-right');
        if (!sidebar) return [];
        const out = [];
        function collectFrom(parent) {
            const children = Array.prototype.slice.call(parent.children || []);
            for (let i = 0; i < children.length; i++) {
                const ch = children[i];
                if (!ch || !ch.tagName) continue;
                const tag = ch.tagName.toLowerCase();
                if (tag === 'script' || tag === 'style' || tag === 'link' || tag === 'meta' || tag === 'noscript') continue;
                if (ch.id && (ch.id.indexOf('sc-design') === 0 || ch.id.indexOf('sc-studio') === 0)) continue;
                if (ch.matches && ch.matches('.mobileApps, .mobileAppsButtons, .l-footer, footer.l-footer, .localeSelector')) continue;
                if (isSidebarModuleWrapper(ch)) {
                    if (ch.getAttribute('data-sc-mod-parent') !== '1') {
                        ch.setAttribute('data-sc-mod-parent', '1');
                    }
                    collectFrom(ch);
                    continue;
                }
                if (isIgnoredSidebarModule(ch)) continue;
                out.push(ch);
            }
        }
        collectFrom(sidebar);
        return out;
    }

    function stampSidebarModules() {
        const els = getSidebarModuleElements();
        const used = Object.create(null);
        const result = [];
        for (let i = 0; i < els.length; i++) {
            const el = els[i];
            const meta = resolveSidebarModMeta(el, i);
            let slug = meta.slug || ('mod-' + (i + 1));
            if (used[slug]) {
                let n = 2;
                while (used[slug + '-' + n]) n++;
                slug = slug + '-' + n;
            }
            used[slug] = true;
            if (el.getAttribute('data-sc-mod') !== slug) {
                el.setAttribute('data-sc-mod', slug);
            }
            const altIds = [];
            if (meta.altId) altIds.push(meta.altId);
            if (slug === 'credit-tracker' && altIds.indexOf('block:credit-tracker') === -1) altIds.push('block:credit-tracker');
            const id = (slug === 'credit-tracker') ? 'block:credit-tracker' : ('block:sidebar:' + slug);
            const selector = '.l-sidebar-right [data-sc-mod=""' + slug + '""]';
            result.push({
                key: slug,
                id: id,
                altIds: altIds,
                label: meta.label,
                selector: selector,
                region: 'sidebar',
                el: el
            });
        }
        return result;
    }

    const HEADER_ITEM_DEFS = [
        { key: 'logo',          label: 'Logo',          selectors: ['.header__logo', '.header__logoLink'] },
        { key: 'nav',           label: 'Nav Menu',      selectors: ['.header__navWrapper', '.header__navMenu'] },
        { key: 'search',        label: 'Search',        selectors: ['.header__middle', '.headerSearch'] },
        { key: 'artist-studio', label: 'Artist Studio', selectors: ['.header__creatorHubLink', '.header__artistStudioLink', 'a[href*=""artist-studio""]', 'a[href*=""for-artists""]', 'a[href*=""/artists""]', 'a[href*=""artists.soundcloud""]'], textRe: /^(artist\s*studio|for\s*artists?)$/i },
        { key: 'upload',        label: 'Upload',        selectors: ['.header__upload', 'a[href=""/upload""]', 'a[href*=""/upload""]'], textRe: /^upload$/i },
        { key: 'profile',       label: 'Profile',       selectors: ['.header__userNavItem:has(.header__userNavButton)', '.header__userNavButton', '.header__userNavUsernameButton', '.userNav__button'] },
        { key: 'notifications', label: 'Notifications', selectors: ['.header__userNavItem:has(.header__notifications)', '.header__userNavItem:has(a[href*=""/notifications""])', '.header__notifications', '.header__notificationsButton', 'button[aria-label*=""notification"" i]', 'a[href*=""/notifications""]'], textRe: /^notifications?$/i },
        { key: 'messages',      label: 'Messages',      selectors: ['.header__userNavItem:has(.header__messages)', '.header__userNavItem:has(a[href*=""/messages""])', '.header__messages', '.header__messagesButton', 'button[aria-label*=""message"" i]', 'a[href*=""/messages""]'], textRe: /^messages?$/i },
        { key: 'more',          label: 'More ...',      selectors: ['.header__userNavItem:has(.header__moreButton)', '.header__moreMenu', '.header__moreButton', 'button[aria-label*=""more"" i]'], textRe: /^more(\s*\.{3}|\u2026)?$/i }
    ];

    function liftHeaderWrapper(el, header) {
        if (!el || !header) return el;
        const navItem = el.closest('.header__userNavItem, li');
        if (navItem && header.contains(navItem) && navItem !== header) {
            const controls = navItem.querySelectorAll('a, button');
            if (controls.length <= 1) return navItem;
        }
        return el;
    }

    function stampHeaderItems() {
        const header = document.querySelector('.header');
        if (!header) return [];
        const claimed = [];
        const items = [];
        for (let i = 0; i < HEADER_ITEM_DEFS.length; i++) {
            const def = HEADER_ITEM_DEFS[i];
            let found = null;
            for (let j = 0; j < def.selectors.length; j++) {
                try {
                    const cand = header.querySelector(def.selectors[j]);
                    if (cand) { found = cand; break; }
                } catch (_) {}
            }
            if (!found && def.textRe) {
                const nodes = header.querySelectorAll('a, button');
                for (let j = 0; j < nodes.length; j++) {
                    const n = nodes[j];
                    const t = (n.textContent || '').replace(/\s+/g, ' ').trim();
                    const aria = (n.getAttribute('aria-label') || '').trim();
                    if ((t && def.textRe.test(t)) || (aria && def.textRe.test(aria))) {
                        found = n;
                        break;
                    }
                }
            }
            if (!found) continue;
            if (def.key !== 'logo' && def.key !== 'nav' && def.key !== 'search') {
                found = liftHeaderWrapper(found, header);
            }
            if (claimed.indexOf(found) !== -1) continue;
            claimed.push(found);
            if (found.getAttribute('data-sc-hdr') !== def.key) {
                found.setAttribute('data-sc-hdr', def.key);
            }
            items.push({
                key: def.key,
                id: 'block:header:' + def.key,
                altIds: [],
                label: def.label,
                selector: '.header [data-sc-hdr=""' + def.key + '""]',
                region: 'header',
                el: found
            });
        }
        return items;
    }

    function stampMainModules() {
        const container = document.querySelector('.l-main') || document.querySelector('#content');
        if (!container) return [];
        const candidates = [];
        const seenEls = [];
        function addCand(el) {
            if (!el || seenEls.indexOf(el) !== -1) return;
            if (el === container) return;
            if (el.id && (el.id.indexOf('sc-design') === 0 || el.id.indexOf('sc-studio') === 0)) return;
            for (let k = 0; k < seenEls.length; k++) {
                if (seenEls[k].contains(el)) return;
            }
            const tag = el.tagName ? el.tagName.toLowerCase() : '';
            if (tag === 'script' || tag === 'style' || tag === 'link') return;
            seenEls.push(el);
            candidates.push(el);
        }

        const primary = container.querySelectorAll('.homeSduiEmbed, .mixedSelectionModule, .lazyLoadingList');
        for (let i = 0; i < primary.length; i++) addCand(primary[i]);
        const direct = container.children || [];
        for (let i = 0; i < direct.length; i++) {
            const ch = direct[i];
            if (ch.matches && (ch.matches('.homeSduiEmbed, .mixedSelectionModule, .lazyLoadingList, section, article') || ch.querySelector('h1, h2, h3'))) {
                if (!seenEls.some(function (s) { return ch.contains(s); })) {
                    addCand(ch);
                }
            }
        }

        const used = Object.create(null);
        const items = [];
        for (let i = 0; i < candidates.length; i++) {
            const el = candidates[i];
            let label = '';
            let slug = '';
            let id = '';
            let altIds = [];
            let selector = '';
            if (el.matches('.homeSduiEmbed')) {
                label = 'Home SDUI Embed';
                slug = 'home-sdui';
                id = 'block:home-sdui';
                altIds = ['block:.homeSduiEmbed'];
                selector = '.homeSduiEmbed';
            } else {
                const heading = extractBlockLabel(el, '');
                if (heading) {
                    label = heading;
                    slug = slugifyModName(heading);
                } else if (el.matches('.mixedSelectionModule')) {
                    label = 'Featured Section ' + (i + 1);
                    slug = 'mixed-selection-' + (i + 1);
                } else if (el.matches('.lazyLoadingList')) {
                    label = 'Track / Feed List ' + (i + 1);
                    slug = 'feed-list-' + (i + 1);
                } else {
                    label = 'Section ' + (i + 1);
                    slug = 'section-' + (i + 1);
                }
                if (!slug) slug = 'section-' + (i + 1);
                if (used[slug]) {
                    let n = 2;
                    while (used[slug + '-' + n]) n++;
                    slug = slug + '-' + n;
                }
                id = 'block:main:' + slug;
                selector = '[data-sc-main-mod=""' + slug + '""]';
            }
            used[slug] = true;
            if (el.getAttribute('data-sc-main-mod') !== slug) {
                el.setAttribute('data-sc-main-mod', slug);
            }
            items.push({
                key: slug,
                id: id,
                altIds: altIds,
                label: label,
                selector: selector,
                region: 'main',
                el: el
            });
        }
        return items;
    }

    function stampPanelModules() {
        try { stampSidebarModules(); } catch (_) {}
        try { stampHeaderItems(); } catch (_) {}
        try { stampMainModules(); } catch (_) {}
    }

    let sidebarObserver = null;
    let sidebarObservedEl = null;
    let modStampTimer = 0;

    function scheduleModuleStamp() {
        if (modStampTimer) return;
        modStampTimer = setTimeout(function () {
            modStampTimer = 0;
            stampPanelModules();
        }, 150);
    }

    function attachSidebarObserver() {
        if (typeof MutationObserver === 'undefined') return;
        const sb = document.querySelector('.l-sidebar-right');
        if (!sb) {
            if (sidebarObserver) { sidebarObserver.disconnect(); sidebarObserver = null; sidebarObservedEl = null; }
            return;
        }
        if (sb === sidebarObservedEl) return;
        if (sidebarObserver) { sidebarObserver.disconnect(); sidebarObserver = null; }
        sidebarObservedEl = sb;
        sidebarObserver = new MutationObserver(function () {
            scheduleModuleStamp();
        });
        try {
            sidebarObserver.observe(sb, { childList: true, subtree: true });
        } catch (_) {}
    }

    function getPanelElementItems(regionKey) {
        if (regionKey === 'sidebar') {
            const list = stampSidebarModules();
            const order = ensureLayoutObj().sidebarOrder || [];
            if (order.length > 0) {
                const posMap = Object.create(null);
                for (let i = 0; i < order.length; i++) posMap[order[i]] = i;
                list.sort(function (a, b) {
                    const ai = posMap[a.key] !== undefined ? posMap[a.key] : 9999;
                    const bi = posMap[b.key] !== undefined ? posMap[b.key] : 9999;
                    if (ai !== bi) return ai - bi;
                    return 0;
                });
            }
            return list;
        }
        if (regionKey === 'header') return stampHeaderItems();
        if (regionKey === 'main') return stampMainModules();
        return [];
    }

    function isPanelItemHidden(item) {
        if (!item) return false;
        const lay = ensureLayoutObj();
        return lay.hidden.some(function (h) {
            if (!h) return false;
            if (h.id === item.id || h.selector === item.selector) return true;
            if (item.altIds && item.altIds.indexOf(h.id) !== -1) return true;
            if (item.el && h.selector && h.id && h.id.indexOf('panel:') !== 0) {
                try { if (item.el.matches(h.selector)) return true; } catch (_) {}
            }
            return false;
        });
    }

    function setPanelItemHidden(item, shouldHide) {
        if (!item) return;
        const lay = ensureLayoutObj();
        for (let i = lay.hidden.length - 1; i >= 0; i--) {
            const h = lay.hidden[i];
            if (!h) continue;
            const matchId = h.id === item.id || h.selector === item.selector || (item.altIds && item.altIds.indexOf(h.id) !== -1);
            let matchSel = false;
            if (!matchId && item.el && h.selector && h.id && h.id.indexOf('panel:') !== 0) {
                try { matchSel = item.el.matches(h.selector); } catch (_) {}
            }
            if (matchId || matchSel) lay.hidden.splice(i, 1);
        }
        if (shouldHide) {
            lay.hidden.push({ id: item.id, label: item.label, selector: item.selector, region: item.region || '' });
        }
        saveConfig();
    }

    function moveSidebarItemOrder(slug, dir, liveItems) {
        const lay = ensureLayoutObj();
        const liveKeys = liveItems.map(function (it) { return it.key; });
        const idx = liveKeys.indexOf(slug);
        if (idx === -1) return false;
        const targetIdx = idx + dir;
        if (targetIdx < 0 || targetIdx >= liveKeys.length) return false;
        const nextLive = liveKeys.slice();
        const tmp = nextLive[idx];
        nextLive[idx] = nextLive[targetIdx];
        nextLive[targetIdx] = tmp;
        // Preserve any previously saved slugs not currently mounted on this route
        const extras = (lay.sidebarOrder || []).filter(function (k) { return nextLive.indexOf(k) === -1; });
        lay.sidebarOrder = nextLive.concat(extras);
        saveConfig();
        return true;
    }

    function buildBlockInfo(el, regionKey) {
        if (!el || !el.matches) return null;
        if (el.matches('iframe.webiEmbeddedModuleIframe')) {
            const src = String(el.getAttribute('src') || '');
            if (src.indexOf('credit-tracker') !== -1) {
                const wrap = el.closest('.l-sidebar-right [data-sc-mod]') || el.closest('.homeCreditTracker') || el.closest('.l-sidebar-right [data-sc-mod-parent=""1""] > *') || el.closest('.l-sidebar-right > *');
                if (wrap && wrap.parentElement && !wrap.matches('.streamSidebar')) {
                    if (wrap.getAttribute('data-sc-mod') !== 'credit-tracker') wrap.setAttribute('data-sc-mod', 'credit-tracker');
                    return {
                        id: 'block:credit-tracker',
                        label: 'Insights / Artist Tools',
                        selector: '.l-sidebar-right [data-sc-mod=""credit-tracker""]',
                        region: 'sidebar',
                        el: wrap
                    };
                }
                return {
                    id: 'block:credit-tracker',
                    label: 'Insights / Artist Tools',
                    selector: 'iframe.webiEmbeddedModuleIframe[src*=""credit-tracker""]',
                    region: 'sidebar',
                    el: el
                };
            }
            if (src.indexOf('home-sdui') !== -1) {
                const wrap = el.closest('.homeSduiEmbed');
                return {
                    id: 'block:home-sdui',
                    label: 'Home SDUI Embed',
                    selector: wrap ? '.homeSduiEmbed' : 'iframe.webiEmbeddedModuleIframe[src*=""home-sdui""]',
                    region: 'main',
                    el: wrap || el
                };
            }
        }
        if (el.matches('.homeSduiEmbed')) {
            return { id: 'block:home-sdui', label: 'Home SDUI Embed', selector: '.homeSduiEmbed', region: 'main', el: el };
        }
        if (regionKey === 'sidebar') {
            stampSidebarModules();
            const tagged = el.closest('.l-sidebar-right [data-sc-mod]');
            if (tagged) {
                const modSlug = tagged.getAttribute('data-sc-mod');
                const meta = resolveSidebarModMeta(tagged, 0);
                return {
                    id: modSlug === 'credit-tracker' ? 'block:credit-tracker' : ('block:sidebar:' + modSlug),
                    label: meta.label || extractBlockLabel(tagged, 'Sidebar Block'),
                    selector: '.l-sidebar-right [data-sc-mod=""' + modSlug + '""]',
                    region: 'sidebar',
                    el: tagged
                };
            }
        }
        return null;
    }

    function resolveIframeRegion(iframe) {
        if (!iframe) return { key: 'main', label: 'Main Content', el: document.querySelector('.l-main') || document.querySelector('#content'), block: null };
        const src = String(iframe.getAttribute('src') || '');
        const sidebarWrap = iframe.closest('.l-sidebar-right, [class*=""sidebarRight""]');
        if (sidebarWrap || src.indexOf('credit-tracker') !== -1) {
            const sideEl = sidebarWrap || document.querySelector('.l-sidebar-right, [class*=""sidebarRight""]') || iframe;
            return { key: 'sidebar', label: 'Sidebar', el: sideEl, block: buildBlockInfo(iframe, 'sidebar') };
        }
        const headerWrap = iframe.closest('.header');
        if (headerWrap) return { key: 'header', label: 'Header', el: headerWrap, block: null };
        const playerWrap = iframe.closest('.playControls');
        if (playerWrap) return { key: 'player', label: 'Player Bar', el: playerWrap, block: null };
        const mainEl = iframe.closest('.homeSduiEmbed, .l-main, #content') || document.querySelector('.l-main') || document.querySelector('.homeSduiEmbed') || iframe;
        return { key: 'main', label: 'Main Content', el: mainEl, block: buildBlockInfo(iframe, 'main') };
    }

    function detectRegionFromElement(el) {
        if (!el) return { key: 'global', label: 'Global', el: document.documentElement, block: null };
        if (el.classList && el.classList.contains('sc-design-shield') && el.__scResolved) {
            return el.__scResolved;
        }
        if (!el.closest) return { key: 'global', label: 'Global', el: document.documentElement, block: null };
        if (el.closest('#sc-design-drawer, #sc-design-topbar, #sc-design-qb-file, #scs-file-input, #sc-studio-fab, #sc-design-handles, .sc-design-handle, .sc-design-move-grip, #sc-design-canvas-frame, #sc-design-canvas-bg, #sc-design-drag-shield, #sc-design-size-tip, #sc-design-snap-v, #sc-design-snap-h')) return null;
        let match = el.closest('#sc-lyr-page.on, #scl-overlay');
        if (match) return { key: 'lyrics', label: 'Lyrics', el: match, block: null };
        match = el.closest('.playControls');
        if (match) return { key: 'player', label: 'Player Bar', el: match, block: null };
        match = el.closest('.header');
        if (match) return { key: 'header', label: 'Header', el: match, block: null };
        match = el.closest('.l-sidebar-right, [class*=""sidebarRight""]');
        if (match) return { key: 'sidebar', label: 'Sidebar', el: match, block: buildBlockInfo(el, 'sidebar') };
        match = el.closest('.homeSduiEmbed');
        if (match) return { key: 'main', label: 'Main Content', el: document.querySelector('.l-main') || match, block: buildBlockInfo(match, 'main') };
        match = el.closest('.l-main');
        if (match) return { key: 'main', label: 'Main Content', el: match, block: null };
        match = el.closest('#content');
        if (match) return { key: 'main', label: 'Main Content', el: match, block: null };
        return { key: 'global', label: 'Global', el: document.documentElement, block: null };
    }

    function isOwnDesignUi(target) {
        return !!(target && target.closest && target.closest('#sc-design-drawer, #sc-design-topbar, #sc-design-qb-file, #scs-file-input, #sc-studio-fab, #sc-design-handles, .sc-design-handle, .sc-design-move-grip, #sc-design-canvas-frame, #sc-design-canvas-bg, #sc-design-drag-shield, #sc-design-size-tip, #sc-design-snap-v, #sc-design-snap-h'));
    }

    function openStudioModal() {
        ensureBaseStyle();
        if (activeDesignClose) {
            return;
        }

        const TOPBAR_H = 40;
        const SNAP_THRESHOLD = 10;
        const MAX_HISTORY = 40;
        let selPage = '*';
        let selRegion = 'global';
        let selPhotoIdx = -1;
        let pickMode = true;
        let zoomMode = 'fit';
        let previewScale = 1;
        let panX = 0;
        let panY = 0;
        let canvasLeft = 0;
        let canvasTop = TOPBAR_H;
        let canvasW = window.innerWidth;
        let canvasH = window.innerHeight;
        let undoStack = [];
        let redoStack = [];
        let activeGestureKey = '';
        let activeGestureSnap = '';
        let selectedEl = null;
        let selectedBlock = null;
        let hoveredRegion = null;
        let previewHighlightEl = null;
        let previewHighlightLabel = '';
        let suppressNextClick = false;
        let cleanupCropListeners = null;
        let cleanupHandleDrag = null;
        let cleanupPendingMove = null;
        let overlayRaf = 0;
        let shieldTimer = 0;
        let closed = false;

        const savedScrollX = window.scrollX || document.documentElement.scrollLeft || 0;
        const savedScrollY = window.scrollY || document.documentElement.scrollTop || 0;
        const origHtmlBg = (function () {
            try {
                const bg = getComputedStyle(document.documentElement).backgroundColor;
                if (bg && bg !== 'transparent' && bg !== 'rgba(0, 0, 0, 0)') return bg;
            } catch (_) {}
            return 'transparent';
        })();

        const rootEl = document.documentElement;
        rootEl.style.setProperty('--sc-obs-canvas-bg', origHtmlBg);
        rootEl.classList.add('sc-design-mode');
        rootEl.classList.add('sc-design-pick');

        const canvasBg = document.createElement('div');
        canvasBg.id = 'sc-design-canvas-bg';
        const canvasFrame = document.createElement('div');
        canvasFrame.id = 'sc-design-canvas-frame';
        const shieldsLayer = document.createElement('div');
        shieldsLayer.id = 'sc-design-shields';
        const handlesLayer = document.createElement('div');
        handlesLayer.id = 'sc-design-handles';
        const dragShield = document.createElement('div');
        dragShield.id = 'sc-design-drag-shield';
        const snapGuideV = document.createElement('div');
        snapGuideV.id = 'sc-design-snap-v';
        const snapGuideH = document.createElement('div');
        snapGuideH.id = 'sc-design-snap-h';
        const sizeTip = document.createElement('div');
        sizeTip.id = 'sc-design-size-tip';
        const hoverBox = document.createElement('div');
        hoverBox.id = 'sc-design-hover-box';
        const hoverBadge = document.createElement('div');
        hoverBadge.id = 'sc-design-hover-badge';
        const selBox = document.createElement('div');
        selBox.id = 'sc-design-sel-box';
        const topbar = document.createElement('div');
        topbar.id = 'sc-design-topbar';
        const drawer = document.createElement('div');
        drawer.id = 'sc-design-drawer';

        const qbFileInput = document.createElement('input');
        qbFileInput.id = 'sc-design-qb-file';
        qbFileInput.type = 'file';
        qbFileInput.accept = 'image/*';
        qbFileInput.multiple = true;
        qbFileInput.style.cssText = 'position:fixed;left:-9999px;top:0;width:1px;height:1px;opacity:0;pointer-events:none;';

        // Append ALL Studio UI directly to document.documentElement OUTSIDE body so it stays crisp at 1:1 DPI
        rootEl.appendChild(canvasBg);
        rootEl.appendChild(canvasFrame);
        rootEl.appendChild(shieldsLayer);
        rootEl.appendChild(selBox);
        rootEl.appendChild(hoverBox);
        rootEl.appendChild(hoverBadge);
        rootEl.appendChild(handlesLayer);
        rootEl.appendChild(snapGuideV);
        rootEl.appendChild(snapGuideH);
        rootEl.appendChild(dragShield);
        rootEl.appendChild(sizeTip);
        rootEl.appendChild(topbar);
        rootEl.appendChild(drawer);
        rootEl.appendChild(qbFileInput);

        function ensurePageObj(pk) {
            const k = normalizePath(pk);
            if (!studioCfg.pages[k]) studioCfg.pages[k] = defaultPageCfg();
            return studioCfg.pages[k];
        }

        function snapshotCfg() {
            try { return JSON.stringify(studioCfg); } catch (_) { return ''; }
        }

        function updateHistoryButtons() {
            if (closed) return;
            const undoBtn = topbar.querySelector('#sctb-undo');
            const redoBtn = topbar.querySelector('#sctb-redo');
            const canUndo = undoStack.length > 0 || !!(activeGestureSnap && activeGestureSnap !== snapshotCfg());
            if (undoBtn) undoBtn.disabled = !canUndo;
            if (redoBtn) redoBtn.disabled = redoStack.length === 0;
        }

        function pushSnapshot(snap) {
            if (!snap) return;
            if (snap === snapshotCfg()) return;
            if (undoStack.length > 0 && undoStack[undoStack.length - 1] === snap) return;
            undoStack.push(snap);
            if (undoStack.length > MAX_HISTORY) undoStack.shift();
            redoStack.length = 0;
            updateHistoryButtons();
        }

        function flushGestureEdit() {
            if (!activeGestureSnap) return;
            const s = activeGestureSnap;
            activeGestureKey = '';
            activeGestureSnap = '';
            pushSnapshot(s);
        }

        function resetGestureHistory() {
            activeGestureKey = '';
            activeGestureSnap = '';
        }

        function beginGestureEdit(key) {
            if (activeGestureKey === key && activeGestureSnap) {
                updateHistoryButtons();
                return;
            }
            flushGestureEdit();
            activeGestureKey = key;
            activeGestureSnap = snapshotCfg();
            updateHistoryButtons();
        }

        function commitGestureEdit(key) {
            if (key && activeGestureKey !== key) return;
            flushGestureEdit();
            updateHistoryButtons();
        }

        function applyHistorySnapshot(json) {
            if (!json || closed) return;
            try {
                studioCfg = JSON.parse(json);
            } catch (_) {
                return;
            }
            if (typeof studioCfg.autoPhotoAccent !== 'boolean') studioCfg.autoPhotoAccent = true;
            resetGestureHistory();
            try {
                localStorage.setItem(CFG_KEY, JSON.stringify(studioCfg));
            } catch (_) {}
            studioRev++;
            if (selRegion !== 'toolbar') {
                selectedEl = selRegion === 'global' ? document.documentElement : queryElementForRegion(selRegion);
                const pageObj = ensurePageObj(selPage);
                const regObj = pageObj.regions[selRegion];
                if (regObj && selPhotoIdx >= regObj.photos.length) {
                    selPhotoIdx = regObj.photos.length - 1;
                }
            }
            applyLayoutCss();
            applyStudioAll(true);
            renderModal();
            renderTopbar();
            scheduleOverlaySync();
            updateHistoryButtons();
        }

        function undoEdit() {
            flushGestureEdit();
            if (undoStack.length === 0) return;
            const cur = snapshotCfg();
            const prev = undoStack.pop();
            if (cur) {
                redoStack.push(cur);
                if (redoStack.length > MAX_HISTORY) redoStack.shift();
            }
            applyHistorySnapshot(prev);
        }

        function redoEdit() {
            flushGestureEdit();
            if (redoStack.length === 0) return;
            const cur = snapshotCfg();
            const next = redoStack.pop();
            if (cur) {
                undoStack.push(cur);
                if (undoStack.length > MAX_HISTORY) undoStack.shift();
            }
            applyHistorySnapshot(next);
        }

        function hideSnapGuides() {
            snapGuideV.style.display = 'none';
            snapGuideH.style.display = 'none';
        }

        function showSnapGuideV(canvasX) {
            const rightLimit = Math.max(80, window.innerWidth - getDrawerWidth());
            const top = Math.max(TOPBAR_H, canvasTop);
            const bot = Math.min(window.innerHeight, canvasTop + canvasH);
            const vx = Math.round(canvasLeft + canvasX * previewScale);
            if (vx < 0 || vx > rightLimit || bot <= top) {
                snapGuideV.style.display = 'none';
                return;
            }
            snapGuideV.style.left = vx + 'px';
            snapGuideV.style.top = Math.round(top) + 'px';
            snapGuideV.style.height = Math.round(bot - top) + 'px';
            snapGuideV.style.display = 'block';
        }

        function showSnapGuideH(canvasY) {
            const rightLimit = Math.max(80, window.innerWidth - getDrawerWidth());
            const left = Math.max(0, canvasLeft);
            const right = Math.min(rightLimit, canvasLeft + canvasW);
            const vy = Math.round(canvasTop + canvasY * previewScale);
            if (vy < TOPBAR_H || vy > window.innerHeight || right <= left) {
                snapGuideH.style.display = 'none';
                return;
            }
            snapGuideH.style.top = vy + 'px';
            snapGuideH.style.left = Math.round(left) + 'px';
            snapGuideH.style.width = Math.round(right - left) + 'px';
            snapGuideH.style.display = 'block';
        }

        function findBestSnap(rawVal, candidates, minBound, maxBound) {
            let best = null;
            let bestDist = SNAP_THRESHOLD + 0.0001;
            for (let i = 0; i < candidates.length; i++) {
                const c = candidates[i];
                const d = Math.abs(c.val - rawVal);
                if (d <= SNAP_THRESHOLD && d < bestDist) {
                    const rounded = Math.round(c.val);
                    if (rounded >= minBound && rounded <= maxBound) {
                        bestDist = d;
                        best = { val: rounded, guide: c.guide };
                    }
                }
            }
            return best;
        }

        function getDrawerWidth() {
            const r = drawer.getBoundingClientRect();
            return r.width > 0 ? r.width : 320;
        }

        function updateCanvasTransform() {
            if (closed) return;
            const vw = window.innerWidth;
            const vh = window.innerHeight;
            const dw = getDrawerWidth();
            const areaW = Math.max(80, vw - dw);
            const areaH = Math.max(80, vh - TOPBAR_H);
            let scale = 1;
            let tx = 0;
            let ty = TOPBAR_H;
            if (zoomMode === 'fit') {
                const fitScale = Math.min((vw - dw - 24) / Math.max(1, vw), (vh - TOPBAR_H - 24) / Math.max(1, vh));
                scale = Math.max(0.25, Math.min(1, fitScale));
                panX = 0;
                panY = 0;
                tx = Math.round((areaW - vw * scale) / 2);
                ty = Math.round(TOPBAR_H + (areaH - vh * scale) / 2);
            } else {
                scale = 1;
                const minPanX = Math.min(0, areaW - vw);
                const minPanY = Math.min(0, areaH - vh);
                panX = Math.max(minPanX, Math.min(0, panX));
                panY = Math.max(minPanY, Math.min(0, panY));
                tx = Math.round(panX);
                ty = Math.round(TOPBAR_H + panY);
            }
            previewScale = scale;
            canvasLeft = tx;
            canvasTop = ty;
            canvasW = Math.round(vw * scale);
            canvasH = Math.round(vh * scale);

            rootEl.style.setProperty('--sc-obs-vw', vw + 'px');
            rootEl.style.setProperty('--sc-obs-vh', vh + 'px');
            rootEl.style.setProperty('--sc-obs-scale', String(scale));
            rootEl.style.setProperty('--sc-obs-tx', tx + 'px');
            rootEl.style.setProperty('--sc-obs-ty', ty + 'px');

            canvasBg.style.left = tx + 'px';
            canvasBg.style.top = ty + 'px';
            canvasBg.style.width = canvasW + 'px';
            canvasBg.style.height = canvasH + 'px';

            canvasFrame.style.display = 'block';
            canvasFrame.style.left = (tx - 1) + 'px';
            canvasFrame.style.top = (ty - 1) + 'px';
            canvasFrame.style.width = (canvasW + 2) + 'px';
            canvasFrame.style.height = (canvasH + 2) + 'px';

            const fitBtn = topbar.querySelector('#sctb-fit');
            const pctBtn = topbar.querySelector('#sctb-100');
            const zoomPct = Math.round(scale * 100);
            if (fitBtn) {
                fitBtn.classList.toggle('active', zoomMode === 'fit');
                fitBtn.textContent = zoomMode === 'fit' ? ('Fit ' + zoomPct + '%') : 'Fit';
            }
            if (pctBtn) {
                pctBtn.classList.toggle('active', zoomMode === '100');
                pctBtn.textContent = '100%';
            }
        }

        function setZoomMode(mode) {
            zoomMode = mode === '100' ? '100' : 'fit';
            if (zoomMode === 'fit') {
                panX = 0;
                panY = 0;
            }
            updateCanvasTransform();
            scheduleOverlaySync();
        }

        function isPointInCanvas(x, y) {
            const rightLimit = Math.max(80, window.innerWidth - getDrawerWidth());
            if (x < 0 || x >= rightLimit || y < TOPBAR_H || y >= window.innerHeight) return false;
            return x >= canvasLeft - 2 && x <= canvasLeft + canvasW + 2 && y >= canvasTop - 2 && y <= canvasTop + canvasH + 2;
        }

        function getDisplayRect(key, el) {
            const vw = window.innerWidth;
            const vh = window.innerHeight;
            const rightLimit = Math.max(80, vw - getDrawerWidth());
            if (key === 'global' || !el || el === document.documentElement || el === document.body) {
                const l = Math.max(0, canvasLeft);
                const t = Math.max(TOPBAR_H, canvasTop);
                const r = Math.min(rightLimit, canvasLeft + canvasW);
                const b = Math.min(vh, canvasTop + canvasH);
                return { left: l, top: t, right: r, bottom: b, width: Math.max(0, r - l), height: Math.max(0, b - t) };
            }
            const r = el.getBoundingClientRect();
            const left = Math.max(0, Math.min(rightLimit, r.left));
            const top = Math.max(TOPBAR_H, Math.min(vh, r.top));
            const right = Math.max(left, Math.min(rightLimit, r.right));
            const bottom = Math.max(top, Math.min(vh, r.bottom));
            return { left: left, top: top, right: right, bottom: bottom, width: right - left, height: bottom - top };
        }

        function applyBoxRect(box, rect) {
            if (!rect || rect.width < 2 || rect.height < 2) {
                box.style.display = 'none';
                return;
            }
            box.style.display = 'block';
            box.style.left = Math.round(rect.left) + 'px';
            box.style.top = Math.round(rect.top) + 'px';
            box.style.width = Math.round(rect.width) + 'px';
            box.style.height = Math.round(rect.height) + 'px';
        }

        function formatSizeBadge(regionKey, el) {
            const pObj = ensureLayoutObj().panels[regionKey];
            const ox = pObj ? Math.round(Number(pObj.offsetX) || 0) : 0;
            const oy = pObj ? Math.round(Number(pObj.offsetY) || 0) : 0;
            const target = el || queryElementForRegion(regionKey);
            let w = 0, h = 0;
            if (target && target.getBoundingClientRect) {
                const r = target.getBoundingClientRect();
                w = Math.round(r.width / Math.max(0.1, previewScale));
                h = Math.round(r.height / Math.max(0.1, previewScale));
            }
            return ox + ', ' + oy + ' \u00b7 ' + w + ' \u00d7 ' + h;
        }

        function positionSizeTip(clientX, clientY) {
            const tw = sizeTip.offsetWidth || 120;
            const lx = Math.min(window.innerWidth - tw - 8, Math.max(8, clientX + 14));
            const ty = Math.max(TOPBAR_H + 6, Math.min(window.innerHeight - 28, clientY - 28));
            sizeTip.style.left = Math.round(lx) + 'px';
            sizeTip.style.top = Math.round(ty) + 'px';
        }

        function syncPosAndSizeInputs(regionKey) {
            const lay = ensureLayoutObj();
            const pObj = lay.panels[regionKey];
            if (pObj) {
                const ox = Math.round(Number(pObj.offsetX) || 0);
                const oy = Math.round(Number(pObj.offsetY) || 0);
                const tbOx = topbar.querySelector('#sctb-ox');
                const tbOy = topbar.querySelector('#sctb-oy');
                if (tbOx && document.activeElement !== tbOx) tbOx.value = String(ox);
                if (tbOy && document.activeElement !== tbOy) tbOy.value = String(oy);
                const drOx = drawer.querySelector('#scs-ox');
                const drOxRng = drawer.querySelector('#scs-ox-rng');
                const drOy = drawer.querySelector('#scs-oy');
                const drOyRng = drawer.querySelector('#scs-oy-rng');
                if (drOx && document.activeElement !== drOx) drOx.value = String(ox);
                if (drOxRng) drOxRng.value = String(Math.max(-600, Math.min(600, ox)));
                if (drOy && document.activeElement !== drOy) drOy.value = String(oy);
                if (drOyRng) drOyRng.value = String(Math.max(-400, Math.min(400, oy)));
            }
            const meta = PANEL_SIZE_META[regionKey];
            if (meta && pObj) {
                const cur = pObj[meta.prop];
                const num = cur !== null ? cur : meta.fallback;
                const txt = cur !== null ? (Math.round(cur) + 'px') : 'auto';
                const drRng = drawer.querySelector('#scs-lay-size');
                const drVal = drawer.querySelector('#scs-lay-size-val');
                if (drRng) drRng.value = String(num);
                if (drVal) drVal.textContent = cur !== null ? (Math.round(cur) + 'px') : 'Default';
                const tbRng = topbar.querySelector('#sctb-size');
                const tbVal = topbar.querySelector('#sctb-size-val');
                if (tbRng) tbRng.value = String(num);
                if (tbVal) tbVal.textContent = txt;
            }
            if (regionKey === 'sidebar' && pObj) {
                const curH = pObj.height !== undefined ? pObj.height : null;
                const numH = curH !== null ? curH : SIDEBAR_HEIGHT_META.fallback;
                const txtH = curH !== null ? (Math.round(curH) + 'px') : 'Auto';
                const drH = drawer.querySelector('#scs-lay-sb-h');
                const drHVal = drawer.querySelector('#scs-lay-sb-h-val');
                const drHAuto = drawer.querySelector('#scs-lay-sb-h-auto');
                if (drH) drH.value = String(numH);
                if (drHVal) drHVal.textContent = txtH;
                if (drHAuto) drHAuto.disabled = curH === null;
                const tbH = topbar.querySelector('#sctb-sb-h');
                const tbHVal = topbar.querySelector('#sctb-sb-h-val');
                if (tbH) tbH.value = String(numH);
                if (tbHVal) tbHVal.textContent = curH !== null ? (Math.round(curH) + 'px') : 'auto';
            }
        }

        function syncShields() {
            if (!pickMode || closed) {
                shieldsLayer.style.display = 'none';
                while (shieldsLayer.firstChild) shieldsLayer.removeChild(shieldsLayer.firstChild);
                return;
            }
            shieldsLayer.style.display = 'block';
            const vw = window.innerWidth;
            const vh = window.innerHeight;
            const rightLimit = Math.max(80, vw - getDrawerWidth());
            const iframes = document.querySelectorAll('iframe.webiEmbeddedModuleIframe, .homeSduiEmbed iframe, .l-sidebar-right iframe');
            const needed = [];
            for (let i = 0; i < iframes.length; i++) {
                const f = iframes[i];
                if (!f || !f.isConnected) continue;
                const r = f.getBoundingClientRect();
                if (r.width < 8 || r.height < 8) continue;
                const left = Math.max(0, Math.min(rightLimit, r.left));
                const top = Math.max(TOPBAR_H, Math.min(vh, r.top));
                const right = Math.max(left, Math.min(rightLimit, r.right));
                const bottom = Math.max(top, Math.min(vh, r.bottom));
                if (right - left < 8 || bottom - top < 8) continue;
                const cs = getComputedStyle(f);
                if (cs.display === 'none' || cs.visibility === 'hidden' || parseFloat(cs.opacity) === 0) continue;
                needed.push({ iframe: f, left: left, top: top, width: right - left, height: bottom - top });
            }
            while (shieldsLayer.children.length > needed.length) {
                shieldsLayer.removeChild(shieldsLayer.lastChild);
            }
            for (let i = 0; i < needed.length; i++) {
                const item = needed[i];
                let sh = shieldsLayer.children[i];
                if (!sh) {
                    sh = document.createElement('div');
                    sh.className = 'sc-design-shield';
                    shieldsLayer.appendChild(sh);
                }
                sh.style.left = Math.round(item.left) + 'px';
                sh.style.top = Math.round(item.top) + 'px';
                sh.style.width = Math.round(item.width) + 'px';
                sh.style.height = Math.round(item.height) + 'px';
                sh.__scResolved = resolveIframeRegion(item.iframe);
            }
        }

        function createHandleEl(edge, axis, title) {
            const h = document.createElement('div');
            h.className = 'sc-design-handle';
            h.setAttribute('data-edge', edge);
            h.setAttribute('data-axis', axis);
            h.title = title;
            const grip = document.createElement('div');
            grip.className = 'sc-design-handle-grip';
            h.appendChild(grip);
            h.addEventListener('mousedown', function (ev) {
                ev.preventDefault();
                ev.stopPropagation();
                startHandleResize(edge, axis, ev);
            });
            return h;
        }

        function startPanelMove(regionKey, startX, startY, initialMoveEv) {
            if (!MOVABLE_PANELS[regionKey] || closed) return;
            const lay = ensureLayoutObj();
            const pObj = lay.panels[regionKey];
            if (!pObj) return;
            if (cleanupHandleDrag) { cleanupHandleDrag(); cleanupHandleDrag = null; }
            flushGestureEdit();
            const beforeSnap = snapshotCfg();
            const origX = Math.round(Number(pObj.offsetX) || 0);
            const origY = Math.round(Number(pObj.offsetY) || 0);
            const targetEl = selectedEl || queryElementForRegion(regionKey);
            const startScale = Math.max(0.1, previewScale);
            const logW = window.innerWidth;
            const logH = window.innerHeight;
            let hasRect = false;
            let baseLeft = 0, baseTop = 0, elW = 0, elH = 0;
            if (targetEl && targetEl.getBoundingClientRect) {
                const r = targetEl.getBoundingClientRect();
                if (r.width > 0 && r.height > 0) {
                    hasRect = true;
                    elW = r.width / startScale;
                    elH = r.height / startScale;
                    baseLeft = (r.left - canvasLeft) / startScale - origX;
                    baseTop = (r.top - canvasTop) / startScale - origY;
                }
            }
            const xCands = [{ val: 0, guide: hasRect ? ((baseLeft > 10 && baseLeft < logW - 10) ? baseLeft : (baseLeft + elW / 2)) : (logW / 2) }];
            const yCands = [{ val: 0, guide: hasRect ? ((baseTop > 10 && baseTop < logH - 10) ? baseTop : (baseTop + elH / 2)) : (logH / 2) }];
            if (hasRect) {
                xCands.push({ val: -baseLeft, guide: 0 });
                xCands.push({ val: (logW / 2) - (baseLeft + elW / 2), guide: logW / 2 });
                xCands.push({ val: logW - (baseLeft + elW), guide: logW });
                yCands.push({ val: -baseTop, guide: 0 });
                yCands.push({ val: (logH / 2) - (baseTop + elH / 2), guide: logH / 2 });
                yCands.push({ val: logH - (baseTop + elH), guide: logH });
            }

            dragShield.style.cursor = 'grabbing';
            dragShield.style.display = 'block';
            sizeTip.style.display = 'block';
            sizeTip.textContent = formatSizeBadge(regionKey, targetEl);
            positionSizeTip(initialMoveEv ? initialMoveEv.clientX : startX, initialMoveEv ? initialMoveEv.clientY : startY);

            function onDragMove(ev) {
                const s = Math.max(0.1, previewScale);
                const dx = (ev.clientX - startX) / s;
                const dy = (ev.clientY - startY) / s;
                let nextX = clampOffset(origX + dx, -1200, 1200);
                let nextY = clampOffset(origY + dy, -800, 800);
                if (!ev.altKey) {
                    const snapX = findBestSnap(origX + dx, xCands, -1200, 1200);
                    const snapY = findBestSnap(origY + dy, yCands, -800, 800);
                    if (snapX) {
                        nextX = snapX.val;
                        showSnapGuideV(snapX.guide);
                    } else {
                        snapGuideV.style.display = 'none';
                    }
                    if (snapY) {
                        nextY = snapY.val;
                        showSnapGuideH(snapY.guide);
                    } else {
                        snapGuideH.style.display = 'none';
                    }
                } else {
                    hideSnapGuides();
                }
                pObj.offsetX = nextX;
                pObj.offsetY = nextY;
                applyLayoutCss();
                sizeTip.textContent = formatSizeBadge(regionKey, targetEl);
                positionSizeTip(ev.clientX, ev.clientY);
                syncPosAndSizeInputs(regionKey);
                if (regionKey === selRegion) {
                    syncSelectionOverlay();
                    syncShields();
                }
            }

            function stopDrag() {
                window.removeEventListener('mousemove', onDragMove, true);
                window.removeEventListener('mouseup', stopDrag, true);
                hideSnapGuides();
                dragShield.style.display = 'none';
                sizeTip.style.display = 'none';
                cleanupHandleDrag = null;
                suppressNextClick = true;
                setTimeout(function () { suppressNextClick = false; }, 0);
                pushSnapshot(beforeSnap);
                saveConfig();
                syncShields();
                syncSelectionOverlay();
            }

            cleanupHandleDrag = stopDrag;
            window.addEventListener('mousemove', onDragMove, true);
            window.addEventListener('mouseup', stopDrag, true);
            if (initialMoveEv) onDragMove(initialMoveEv);
        }

        function startHandleResize(edge, axis, downEv) {
            const meta = (selRegion === 'sidebar' && axis === 'y') ? SIDEBAR_HEIGHT_META : PANEL_SIZE_META[selRegion];
            if (!meta || !selectedEl || closed) return;
            if (cleanupHandleDrag) { cleanupHandleDrag(); cleanupHandleDrag = null; }
            flushGestureEdit();
            const beforeSnap = snapshotCfg();
            const lay = ensureLayoutObj();
            const pObj = lay.panels[selRegion];
            const elRect = selectedEl.getBoundingClientRect();
            const startScale = Math.max(0.1, previewScale);
            const logW = window.innerWidth;
            const logH = window.innerHeight;
            const baseLeft = (elRect.left - canvasLeft) / startScale;
            const baseRight = (elRect.right - canvasLeft) / startScale;
            const baseTop = (elRect.top - canvasTop) / startScale;
            const baseBottom = (elRect.bottom - canvasTop) / startScale;
            const startVal = pObj[meta.prop] !== null
                ? pObj[meta.prop]
                : Math.round((axis === 'x' ? elRect.width : elRect.height) / startScale);
            const startX = downEv.clientX;
            const startY = downEv.clientY;
            const regionKey = selRegion;
            const edgeCands = axis === 'x'
                ? [{ val: 0, guide: 0 }, { val: logW / 2, guide: logW / 2 }, { val: logW, guide: logW }]
                : [{ val: 0, guide: 0 }, { val: logH / 2, guide: logH / 2 }, { val: logH, guide: logH }];

            dragShield.style.cursor = axis === 'x' ? 'ew-resize' : 'ns-resize';
            dragShield.style.display = 'block';
            sizeTip.style.display = 'block';
            sizeTip.textContent = formatSizeBadge(regionKey, selectedEl);
            positionSizeTip(startX, startY);

            function onDragMove(ev) {
                const s = Math.max(0.1, previewScale);
                let delta = 0;
                if (edge === 'right') delta = (ev.clientX - startX) / s;
                else if (edge === 'left') delta = (startX - ev.clientX) / s;
                else if (edge === 'bottom') delta = (ev.clientY - startY) / s;
                else if (edge === 'top') delta = (startY - ev.clientY) / s;
                let next = Math.max(meta.min, Math.min(meta.max, Math.round(startVal + delta)));
                hideSnapGuides();
                if (!ev.altKey) {
                    let rawEdge = 0;
                    if (edge === 'right') rawEdge = baseRight + delta;
                    else if (edge === 'left') rawEdge = baseLeft - delta;
                    else if (edge === 'bottom') rawEdge = baseBottom + delta;
                    else if (edge === 'top') rawEdge = baseTop - delta;
                    const snap = findBestSnap(rawEdge, edgeCands, -10000, 10000);
                    if (snap) {
                        let snapDelta = 0;
                        if (edge === 'right') snapDelta = snap.val - baseRight;
                        else if (edge === 'left') snapDelta = baseLeft - snap.val;
                        else if (edge === 'bottom') snapDelta = snap.val - baseBottom;
                        else if (edge === 'top') snapDelta = baseTop - snap.val;
                        const cand = Math.round(startVal + snapDelta);
                        if (cand >= meta.min && cand <= meta.max) {
                            next = cand;
                            if (axis === 'x') showSnapGuideV(snap.guide);
                            else showSnapGuideH(snap.guide);
                        }
                    }
                }
                pObj[meta.prop] = next;
                applyLayoutCss();
                sizeTip.textContent = formatSizeBadge(regionKey, selectedEl);
                positionSizeTip(ev.clientX, ev.clientY);
                syncPosAndSizeInputs(regionKey);
                if (regionKey === selRegion) {
                    syncSelectionOverlay();
                    syncShields();
                }
            }

            function stopDrag() {
                window.removeEventListener('mousemove', onDragMove, true);
                window.removeEventListener('mouseup', stopDrag, true);
                hideSnapGuides();
                dragShield.style.display = 'none';
                sizeTip.style.display = 'none';
                cleanupHandleDrag = null;
                suppressNextClick = true;
                setTimeout(function () { suppressNextClick = false; }, 0);
                pushSnapshot(beforeSnap);
                saveConfig();
                syncShields();
                syncSelectionOverlay();
            }

            cleanupHandleDrag = stopDrag;
            window.addEventListener('mousemove', onDragMove, true);
            window.addEventListener('mouseup', stopDrag, true);
        }

        function syncHandles(rect) {
            while (handlesLayer.firstChild) handlesLayer.removeChild(handlesLayer.firstChild);
            if (closed || !rect || rect.width < 12 || rect.height < 12) return;
            if (isCorePanelHidden(selRegion)) return;
            const thickness = 10;
            const rightLimit = Math.max(80, window.innerWidth - getDrawerWidth());

            // Top-left Move grip for movable panels
            if (MOVABLE_PANELS[selRegion]) {
                const grip = document.createElement('div');
                grip.id = 'sc-design-move-grip';
                grip.className = 'sc-design-move-grip';
                grip.title = 'Drag to move ' + getRegionLabel(selRegion) + ' (X/Y)';
                const shortLbl = selRegion === 'main' ? 'Main' : (selRegion === 'player' ? 'Player' : getRegionLabel(selRegion));
                grip.innerHTML = '<span class=""sc-grip-dots"">\u22ee\u22ee</span><span>' + shortLbl + '</span>';
                const gx = Math.max(4, Math.min(rightLimit - 92, rect.left + 4));
                const gy = rect.top >= TOPBAR_H + 26 ? rect.top - 22 : Math.max(TOPBAR_H + 4, rect.top + 4);
                grip.style.left = Math.round(gx) + 'px';
                grip.style.top = Math.round(gy) + 'px';
                grip.addEventListener('mousedown', function (ev) {
                    ev.preventDefault();
                    ev.stopPropagation();
                    startPanelMove(selRegion, ev.clientX, ev.clientY, null);
                });
                handlesLayer.appendChild(grip);
            }

            if (selRegion === 'sidebar' || selRegion === 'main') {
                const label = selRegion === 'sidebar' ? 'Drag to resize Sidebar width' : 'Drag to resize Main Content max width';
                const cy = rect.top + rect.height / 2;
                const clampedH = Math.max(40, Math.min(rect.height, 140));
                const top = Math.max(TOPBAR_H + 4, Math.min(window.innerHeight - clampedH - 4, cy - clampedH / 2));
                if (rect.left >= 0 && rect.left <= rightLimit) {
                    const lh = createHandleEl('left', 'x', label);
                    lh.style.left = Math.round(rect.left - thickness / 2) + 'px';
                    lh.style.top = Math.round(top) + 'px';
                    lh.style.width = thickness + 'px';
                    lh.style.height = Math.round(clampedH) + 'px';
                    handlesLayer.appendChild(lh);
                }
                if (rect.right <= rightLimit - 2) {
                    const rh = createHandleEl('right', 'x', label);
                    rh.style.left = Math.round(rect.right - thickness / 2) + 'px';
                    rh.style.top = Math.round(top) + 'px';
                    rh.style.width = thickness + 'px';
                    rh.style.height = Math.round(clampedH) + 'px';
                    handlesLayer.appendChild(rh);
                }
                if (selRegion === 'sidebar' && rect.bottom >= TOPBAR_H + 8 && rect.bottom <= window.innerHeight + 2) {
                    const cx = rect.left + rect.width / 2;
                    const clampedW = Math.max(48, Math.min(rect.width, 140));
                    const bh = createHandleEl('bottom', 'y', 'Drag to resize Sidebar max height');
                    bh.style.left = Math.round(Math.max(4, Math.min(rightLimit - clampedW - 4, cx - clampedW / 2))) + 'px';
                    bh.style.top = Math.round(Math.max(TOPBAR_H + 2, Math.min(window.innerHeight - thickness - 2, rect.bottom - thickness / 2))) + 'px';
                    bh.style.width = Math.round(clampedW) + 'px';
                    bh.style.height = thickness + 'px';
                    handlesLayer.appendChild(bh);
                }
            } else if (selRegion === 'header') {
                const cx = rect.left + rect.width / 2;
                const clampedW = Math.max(60, Math.min(rect.width, 160));
                const bh = createHandleEl('bottom', 'y', 'Drag to resize Header height');
                bh.style.left = Math.round(Math.max(4, cx - clampedW / 2)) + 'px';
                bh.style.top = Math.round(Math.max(TOPBAR_H + 2, rect.bottom - thickness / 2)) + 'px';
                bh.style.width = Math.round(clampedW) + 'px';
                bh.style.height = thickness + 'px';
                handlesLayer.appendChild(bh);
            } else if (selRegion === 'player') {
                const cx = rect.left + rect.width / 2;
                const clampedW = Math.max(60, Math.min(rect.width, 160));
                const th = createHandleEl('top', 'y', 'Drag to resize Player Bar height');
                th.style.left = Math.round(Math.max(4, cx - clampedW / 2)) + 'px';
                th.style.top = Math.round(Math.max(TOPBAR_H + 2, rect.top - thickness / 2)) + 'px';
                th.style.width = Math.round(clampedW) + 'px';
                th.style.height = thickness + 'px';
                handlesLayer.appendChild(th);
            }
        }

        function setPreviewHighlight(el, label) {
            previewHighlightEl = el || null;
            previewHighlightLabel = label || '';
            if (!previewHighlightEl || !previewHighlightEl.isConnected || closed) {
                if (!pickMode || !hoveredRegion) {
                    hoverBox.style.display = 'none';
                    hoverBadge.style.display = 'none';
                } else {
                    syncHoverOverlay();
                }
                return;
            }
            const rect = getDisplayRect(selRegion, previewHighlightEl);
            if (!rect || rect.width < 2 || rect.height < 2) {
                hoverBox.style.display = 'none';
                hoverBadge.style.display = 'none';
                return;
            }
            applyBoxRect(hoverBox, rect);
            hoverBadge.textContent = previewHighlightLabel || 'Element';
            hoverBadge.style.display = 'block';
            const bw = hoverBadge.offsetWidth || 100;
            const bh = hoverBadge.offsetHeight || 20;
            const rightLimit = Math.max(80, window.innerWidth - getDrawerWidth());
            const bx = Math.max(6, Math.min(rect.left + 4, rightLimit - bw - 6));
            let by = rect.top >= TOPBAR_H + bh + 6 ? rect.top - bh - 4 : rect.top + 6;
            by = Math.max(TOPBAR_H + 4, Math.min(by, window.innerHeight - bh - 6));
            hoverBadge.style.left = Math.round(bx) + 'px';
            hoverBadge.style.top = Math.round(by) + 'px';
        }

        function syncHoverOverlay() {
            if (previewHighlightEl && previewHighlightEl.isConnected && !closed) {
                setPreviewHighlight(previewHighlightEl, previewHighlightLabel);
                return;
            }
            if (!pickMode || !hoveredRegion || closed) {
                hoverBox.style.display = 'none';
                hoverBadge.style.display = 'none';
                return;
            }
            if (hoveredRegion.key !== 'global' && (!hoveredRegion.el || !hoveredRegion.el.isConnected)) {
                hoveredRegion.el = queryElementForRegion(hoveredRegion.key);
            }
            const rect = getDisplayRect(hoveredRegion.key, hoveredRegion.el);
            applyBoxRect(hoverBox, rect);
            if (rect.width < 4 || rect.height < 4) {
                hoverBadge.style.display = 'none';
                return;
            }
            const blockSuffix = (hoveredRegion.block && hoveredRegion.block.label && hoveredRegion.block.label !== hoveredRegion.label)
                ? (' \u203a ' + hoveredRegion.block.label)
                : '';
            const hintAction = (MOVABLE_PANELS[hoveredRegion.key] && hoveredRegion.key === selRegion) ? 'Drag to move' : 'Click to edit';
            hoverBadge.textContent = hoveredRegion.label + blockSuffix + ' \u00b7 ' + hintAction;
            hoverBadge.style.display = 'block';
            const bw = hoverBadge.offsetWidth || 120;
            const bh = hoverBadge.offsetHeight || 20;
            const rightLimit = Math.max(80, window.innerWidth - getDrawerWidth());
            let bx = Math.max(6, Math.min(rect.left + 4, rightLimit - bw - 6));
            let by = rect.top >= TOPBAR_H + bh + 6 ? rect.top - bh - 4 : rect.top + 6;
            by = Math.max(TOPBAR_H + 4, Math.min(by, window.innerHeight - bh - 6));
            hoverBadge.style.left = Math.round(bx) + 'px';
            hoverBadge.style.top = Math.round(by) + 'px';
        }

        function postHostMsg(obj) {
            try {
                if (window.chrome && window.chrome.webview && typeof window.chrome.webview.postMessage === 'function') {
                    window.chrome.webview.postMessage(JSON.stringify(obj));
                }
            } catch (_) {}
        }

        function getToolbarState() {
            const def = { height: 38, customHeight: 0, bgEnabled: false, bgColor: '#13131c', size: 'M' };
            if (!window.__scToolbarState || typeof window.__scToolbarState !== 'object') return def;
            const s = window.__scToolbarState;
            return {
                height: Math.max(32, Math.min(64, Number(s.height) || 38)),
                customHeight: Number(s.customHeight) || 0,
                bgEnabled: !!s.bgEnabled,
                bgColor: typeof s.bgColor === 'string' && /^#[0-9a-f]{6}$/i.test(s.bgColor) ? s.bgColor : '#13131c',
                size: (s.size === 'S' || s.size === 'L') ? s.size : 'M'
            };
        }

        function syncSelectionOverlay() {
            if (closed) {
                selBox.style.display = 'none';
                while (handlesLayer.firstChild) handlesLayer.removeChild(handlesLayer.firstChild);
                return;
            }
            if (selRegion === 'toolbar') {
                selBox.style.display = 'none';
                while (handlesLayer.firstChild) handlesLayer.removeChild(handlesLayer.firstChild);
                return;
            }
            if (!selectedEl && selRegion !== 'global') {
                selectedEl = queryElementForRegion(selRegion);
            }
            if (selRegion !== 'global' && selectedEl && !selectedEl.isConnected) {
                selectedEl = queryElementForRegion(selRegion);
            }
            const target = selRegion === 'global' ? document.documentElement : selectedEl;
            if (target && !isCorePanelHidden(selRegion)) {
                const rect = getDisplayRect(selRegion, target);
                applyBoxRect(selBox, rect);
                syncHandles(rect);
            } else {
                selBox.style.display = 'none';
                while (handlesLayer.firstChild) handlesLayer.removeChild(handlesLayer.firstChild);
            }
        }

        function scheduleOverlaySync() {
            if (overlayRaf || closed) return;
            overlayRaf = requestAnimationFrame(function () {
                overlayRaf = 0;
                syncShields();
                syncHoverOverlay();
                syncSelectionOverlay();
            });
        }

        function resetPanelPosition(rk) {
            const lay = ensureLayoutObj();
            if (!MOVABLE_PANELS[rk] || !lay.panels[rk]) return;
            flushGestureEdit();
            const beforeSnap = snapshotCfg();
            lay.panels[rk].offsetX = 0;
            lay.panels[rk].offsetY = 0;
            pushSnapshot(beforeSnap);
            saveConfig();
            syncPosAndSizeInputs(rk);
            syncShields();
            syncSelectionOverlay();
        }

        function syncTopbarValues() {
            if (closed || selRegion === 'toolbar') return;
            const pageObj = ensurePageObj(selPage);
            const isGlobal = selRegion === 'global';
            const regObj = pageObj.regions[selRegion];
            const opVal = isGlobal ? studioCfg.general.surfaceOpacity : regObj.opacity;
            const tintVal = isGlobal ? studioCfg.general.surfaceTint : regObj.color;
            const rng = topbar.querySelector('#sctb-op');
            const lbl = topbar.querySelector('#sctb-op-val');
            const clr = topbar.querySelector('#sctb-color');
            if (rng) rng.value = String(opVal);
            if (lbl) lbl.textContent = Math.round(opVal) + '%';
            if (clr) clr.value = tintVal;
            syncPosAndSizeInputs(selRegion);
        }

        function renderTopbar() {
            if (closed) return;
            const pageObj = ensurePageObj(selPage);
            const isGlobal = selRegion === 'global';
            const isToolbar = selRegion === 'toolbar';
            const isMovable = !!MOVABLE_PANELS[selRegion];
            const regObj = isToolbar ? defaultRegion('global') : pageObj.regions[selRegion];
            const opVal = isGlobal ? studioCfg.general.surfaceOpacity : regObj.opacity;
            const tintVal = isGlobal ? studioCfg.general.surfaceTint : regObj.color;
            const meta = PANEL_SIZE_META[selRegion];
            const lay = ensureLayoutObj();
            const pObj = isMovable ? lay.panels[selRegion] : null;
            const ox = pObj ? Math.round(Number(pObj.offsetX) || 0) : 0;
            const oy = pObj ? Math.round(Number(pObj.offsetY) || 0) : 0;
            const sizeVal = meta && lay.panels[selRegion][meta.prop] !== null ? lay.panels[selRegion][meta.prop] : (meta ? meta.fallback : 0);
            const sizeTxt = meta ? (lay.panels[selRegion][meta.prop] !== null ? (lay.panels[selRegion][meta.prop] + 'px') : 'auto') : '';
            const sbHStored = (selRegion === 'sidebar' && lay.panels.sidebar.height !== null && lay.panels.sidebar.height !== undefined) ? lay.panels.sidebar.height : null;
            const sbHVal = sbHStored !== null ? sbHStored : SIDEBAR_HEIGHT_META.fallback;
            const sbHTxt = sbHStored !== null ? (sbHStored + 'px') : 'auto';
            const canHidePanel = !!CORE_PANEL_DEFS[selRegion];
            const canHideBlock = !!(selectedBlock && selectedBlock.selector && selectedBlock.region === selRegion);
            const zoomPct = Math.round(previewScale * 100);
            const regionLabel = isToolbar ? 'Top Toolbar' : getRegionLabel(selRegion);

            let centerHtml = '';
            if (isToolbar) {
                centerHtml = '<span class=""scqb-label"">Top Toolbar</span>'
                    + '<span style=""color:#9e9ea8;font-size:11px"">Edit height, background &amp; button size in Inspector \u2192</span>';
            } else {
                centerHtml = ''
                    + '<span class=""scqb-label"">' + regionLabel + '</span>'
                    + (isMovable
                        ? '<span class=""scqb-mini-lbl"">X</span>'
                          + '<input type=""number"" class=""scqb-num"" id=""sctb-ox"" min=""-1200"" max=""1200"" step=""1"" value=""' + ox + '"" title=""Horizontal offset (px)"">'
                          + '<span class=""scqb-mini-lbl"">Y</span>'
                          + '<input type=""number"" class=""scqb-num"" id=""sctb-oy"" min=""-800"" max=""800"" step=""1"" value=""' + oy + '"" title=""Vertical offset (px)"">'
                          + '<span class=""scqb-sep""></span>'
                        : '')
                    + (meta
                        ? '<span class=""scqb-mini-lbl"">' + meta.shortLabel + '</span>'
                          + '<input type=""range"" min=""' + meta.min + '"" max=""' + meta.max + '"" class=""scqb-range"" id=""sctb-size"" value=""' + sizeVal + '"" title=""' + meta.label + '"" style=""width:58px"">'
                          + '<span class=""scqb-val"" id=""sctb-size-val"" style=""min-width:34px"">' + sizeTxt + '</span>'
                          + (selRegion === 'sidebar'
                              ? '<span class=""scqb-mini-lbl"">H</span>'
                                + '<input type=""range"" min=""' + SIDEBAR_HEIGHT_META.min + '"" max=""' + SIDEBAR_HEIGHT_META.max + '"" class=""scqb-range"" id=""sctb-sb-h"" value=""' + sbHVal + '"" title=""Sidebar Max Height"" style=""width:58px"">'
                                + '<span class=""scqb-val"" id=""sctb-sb-h-val"" style=""min-width:34px"">' + sbHTxt + '</span>'
                              : '')
                          + '<span class=""scqb-sep""></span>'
                        : '')
                    + '<span class=""scqb-mini-lbl"">Op</span>'
                    + '<input type=""range"" min=""0"" max=""100"" class=""scqb-range"" id=""sctb-op"" value=""' + opVal + '"" title=""Opacity"" style=""width:54px"">'
                    + '<span class=""scqb-val"" id=""sctb-op-val"">' + Math.round(opVal) + '%</span>'
                    + '<input type=""color"" class=""scqb-color"" id=""sctb-color"" value=""' + tintVal + '"" title=""Tint Color"">'
                    + '<button type=""button"" class=""scqb-btn"" id=""sctb-photo"" title=""Add photo to this region"">+ Photo</button>'
                    + (canHidePanel
                        ? '<button type=""button"" class=""scqb-btn scqb-btn-danger"" id=""sctb-hide"" title=""Hide ' + regionLabel + '"">' + (isCorePanelHidden(selRegion) ? 'Show' : 'Hide') + '</button>'
                        : '')
                    + (canHideBlock
                        ? '<button type=""button"" class=""scqb-btn scqb-btn-danger"" id=""sctb-hide-block"" title=""Hide block: ' + selectedBlock.label.replace(/""/g, '') + '"">Hide Block</button>'
                        : '')
                    + (isMovable
                        ? '<button type=""button"" class=""scqb-btn"" id=""sctb-reset-pos"" title=""Reset X/Y position"">Reset Pos</button>'
                        : '')
                    + '<button type=""button"" class=""scqb-btn"" id=""sctb-reset"" title=""Reset this region"">Reset</button>';
            }

            topbar.innerHTML = ''
                + '<div class=""sctb-left"">'
                + '  <span class=""sctb-brand"">Design Studio</span>'
                + '  <button type=""button"" class=""scs-pick-btn' + (pickMode ? ' active' : '') + '"" id=""sctb-pick-toggle"" title=""Toggle hover & click picking on the preview canvas"">Pick on Page</button>'
                + '  <div class=""scs-seg"" id=""sctb-zoom"">'
                + '    <button type=""button"" id=""sctb-fit"" class=""' + (zoomMode === 'fit' ? 'active' : '') + '"" title=""Fit entire screen inside preview area"">' + (zoomMode === 'fit' ? ('Fit ' + zoomPct + '%') : 'Fit') + '</button>'
                + '    <button type=""button"" id=""sctb-100"" class=""' + (zoomMode === '100' ? 'active' : '') + '"" title=""View at 100% actual size"">100%</button>'
                + '  </div>'
                + '  <button type=""button"" class=""scqb-btn scqb-hist-btn"" id=""sctb-undo"" title=""Undo (Ctrl+Z)""' + (undoStack.length === 0 && !(activeGestureSnap && activeGestureSnap !== snapshotCfg()) ? ' disabled' : '') + '>\u21b6</button>'
                + '  <button type=""button"" class=""scqb-btn scqb-hist-btn"" id=""sctb-redo"" title=""Redo (Ctrl+Y / Ctrl+Shift+Z)""' + (redoStack.length === 0 ? ' disabled' : '') + '>\u21b7</button>'
                + '</div>'
                + '<div class=""sctb-center"">' + centerHtml + '</div>'
                + '<div class=""sctb-right"">'
                + '  <button type=""button"" class=""scs-btn scs-btn-primary"" id=""sctb-done"">Done (Esc)</button>'
                + '</div>';

            topbar.querySelector('#sctb-pick-toggle').onclick = function () { setPickMode(!pickMode); };
            topbar.querySelector('#sctb-fit').onclick = function () { setZoomMode('fit'); };
            topbar.querySelector('#sctb-100').onclick = function () { setZoomMode('100'); };
            topbar.querySelector('#sctb-undo').onclick = function () { undoEdit(); };
            topbar.querySelector('#sctb-redo').onclick = function () { redoEdit(); };
            topbar.querySelector('#sctb-done').onclick = function () { closeStudio(); };

            if (isToolbar) return;

            const tbOx = topbar.querySelector('#sctb-ox');
            const tbOy = topbar.querySelector('#sctb-oy');
            if (tbOx && pObj) {
                tbOx.oninput = function (e) {
                    beginGestureEdit('tb-ox');
                    pObj.offsetX = clampOffset(e.target.value, -1200, 1200);
                    saveConfig();
                    syncPosAndSizeInputs(selRegion);
                    syncShields();
                    syncSelectionOverlay();
                    updateHistoryButtons();
                };
                tbOx.onchange = function (e) {
                    beginGestureEdit('tb-ox');
                    pObj.offsetX = clampOffset(e.target.value, -1200, 1200);
                    saveConfig();
                    commitGestureEdit('tb-ox');
                    syncPosAndSizeInputs(selRegion);
                    syncShields();
                    syncSelectionOverlay();
                };
            }
            if (tbOy && pObj) {
                tbOy.oninput = function (e) {
                    beginGestureEdit('tb-oy');
                    pObj.offsetY = clampOffset(e.target.value, -800, 800);
                    saveConfig();
                    syncPosAndSizeInputs(selRegion);
                    syncShields();
                    syncSelectionOverlay();
                    updateHistoryButtons();
                };
                tbOy.onchange = function (e) {
                    beginGestureEdit('tb-oy');
                    pObj.offsetY = clampOffset(e.target.value, -800, 800);
                    saveConfig();
                    commitGestureEdit('tb-oy');
                    syncPosAndSizeInputs(selRegion);
                    syncShields();
                    syncSelectionOverlay();
                };
            }

            if (meta) {
                const tbSizeEl = topbar.querySelector('#sctb-size');
                tbSizeEl.oninput = function (e) {
                    const v = Number(e.target.value);
                    beginGestureEdit('tb-size');
                    lay.panels[selRegion][meta.prop] = v;
                    topbar.querySelector('#sctb-size-val').textContent = Math.round(v) + 'px';
                    saveConfig();
                    syncPosAndSizeInputs(selRegion);
                    syncShields();
                    syncSelectionOverlay();
                    updateHistoryButtons();
                };
                tbSizeEl.onchange = function () { commitGestureEdit('tb-size'); };
            }
            const tbSbHEl = topbar.querySelector('#sctb-sb-h');
            if (tbSbHEl) {
                tbSbHEl.oninput = function (e) {
                    const v = Number(e.target.value);
                    beginGestureEdit('tb-sb-h');
                    lay.panels.sidebar.height = v;
                    topbar.querySelector('#sctb-sb-h-val').textContent = Math.round(v) + 'px';
                    saveConfig();
                    syncPosAndSizeInputs('sidebar');
                    syncShields();
                    syncSelectionOverlay();
                    updateHistoryButtons();
                };
                tbSbHEl.onchange = function () { commitGestureEdit('tb-sb-h'); };
            }

            const hideBtn = topbar.querySelector('#sctb-hide');
            if (hideBtn) {
                hideBtn.onclick = function () {
                    flushGestureEdit();
                    const beforeSnap = snapshotCfg();
                    toggleCorePanelHidden(selRegion);
                    pushSnapshot(beforeSnap);
                    renderModal();
                    renderTopbar();
                    syncShields();
                    syncSelectionOverlay();
                };
            }
            const hideBlockBtn = topbar.querySelector('#sctb-hide-block');
            if (hideBlockBtn) {
                hideBlockBtn.onclick = function () {
                    flushGestureEdit();
                    const beforeSnap = snapshotCfg();
                    hideBlockEntry(selectedBlock);
                    pushSnapshot(beforeSnap);
                    selectedBlock = null;
                    renderModal();
                    renderTopbar();
                    syncShields();
                    syncSelectionOverlay();
                };
            }
            const resetPosBtn = topbar.querySelector('#sctb-reset-pos');
            if (resetPosBtn) {
                resetPosBtn.onclick = function () { resetPanelPosition(selRegion); };
            }

            const tbOpEl = topbar.querySelector('#sctb-op');
            tbOpEl.oninput = function (e) {
                const v = Number(e.target.value);
                beginGestureEdit('tb-op');
                topbar.querySelector('#sctb-op-val').textContent = Math.round(v) + '%';
                if (isGlobal) {
                    studioCfg.general.surfaceOpacity = v;
                    const drOp = drawer.querySelector('#scs-op');
                    const drLbl = drawer.querySelector('#scs-op-val');
                    if (drOp) drOp.value = String(v);
                    if (drLbl) drLbl.textContent = Math.round(v) + '%';
                } else {
                    regObj.opacity = v;
                    regObj.enabled = true;
                    const drOp = drawer.querySelector('#scs-reg-op');
                    const drLbl = drawer.querySelector('#scs-reg-op-val');
                    const drEn = drawer.querySelector('#scs-reg-en');
                    if (drOp) drOp.value = String(v);
                    if (drLbl) drLbl.textContent = Math.round(v) + '%';
                    if (drEn) drEn.checked = true;
                }
                saveConfig();
                updateHistoryButtons();
            };
            tbOpEl.onchange = function () { commitGestureEdit('tb-op'); };

            const tbColorEl = topbar.querySelector('#sctb-color');
            tbColorEl.oninput = function (e) {
                const c = e.target.value;
                beginGestureEdit('tb-color');
                if (isGlobal) {
                    studioCfg.general.surfaceTint = c;
                    const drTint = drawer.querySelector('#scs-tint');
                    const drTintVal = drawer.querySelector('#scs-tint-val');
                    if (drTint) drTint.value = c;
                    if (drTintVal) drTintVal.textContent = c;
                } else {
                    regObj.color = c;
                    regObj.enabled = true;
                    const drClr = drawer.querySelector('#scs-reg-color');
                    const drEn = drawer.querySelector('#scs-reg-en');
                    if (drClr) drClr.value = c;
                    if (drEn) drEn.checked = true;
                }
                saveConfig();
                updateHistoryButtons();
            };
            tbColorEl.onchange = function () { commitGestureEdit('tb-color'); };

            topbar.querySelector('#sctb-photo').onclick = function () {
                qbFileInput.value = '';
                qbFileInput.click();
            };

            topbar.querySelector('#sctb-reset').onclick = function () {
                resetRegion(selRegion);
            };
        }

        function resetRegion(rk) {
            flushGestureEdit();
            const beforeSnap = snapshotCfg();
            const pageObj = ensurePageObj(selPage);
            const oldPhotos = (pageObj.regions[rk] && pageObj.regions[rk].photos) ? pageObj.regions[rk].photos : [];
            for (let i = 0; i < oldPhotos.length; i++) {
                dbDeletePhoto(oldPhotos[i].id);
            }
            const lay = ensureLayoutObj();
            if (rk === 'global') {
                pageObj.regions.global = defaultRegion('global');
                studioCfg.general.surfaceOpacity = 62;
                studioCfg.general.surfaceTint = '#141418';
                lay.global = defaultLayout().global;
            } else {
                pageObj.regions[rk] = defaultRegion(rk);
                if (lay.panels[rk]) lay.panels[rk] = defaultLayout().panels[rk];
                if (CORE_PANEL_DEFS[rk]) toggleCorePanelHidden(rk, false);
            }
            selPhotoIdx = -1;
            pushSnapshot(beforeSnap);
            saveConfig();
            renderModal();
            renderTopbar();
            syncShields();
            syncSelectionOverlay();
        }

        async function addPhotosToRegion(files, rk) {
            if (!files || !files.length) return;
            flushGestureEdit();
            const beforeSnap = snapshotCfg();
            const pageObj = ensurePageObj(selPage);
            const regObj = pageObj.regions[rk];
            if (!regObj) return;
            let added = 0;
            for (let i = 0; i < files.length; i++) {
                try {
                    const dataUrl = await compressImageFile(files[i]);
                    const id = 'img_' + Date.now() + '_' + Math.floor(Math.random() * 100000);
                    await dbPutPhoto(id, dataUrl);
                    regObj.photos.push({ id: id, posX: 50, posY: 50, zoom: 100 });
                    if (rk !== 'global') regObj.enabled = true;
                    added++;
                } catch (_) {}
            }
            if (added > 0) {
                pushSnapshot(beforeSnap);
                if (rk === selRegion) {
                    selPhotoIdx = regObj.photos.length - 1;
                    if (selPage === '*' || normalizePath(selPage) === normalizePath(location.pathname || '/')) {
                        slideIndex = selPhotoIdx;
                    }
                }
                saveConfig();
                if (!closed) {
                    renderModal();
                    renderTopbar();
                }
            }
        }

        qbFileInput.onchange = function () {
            const files = Array.from(qbFileInput.files || []);
            addPhotosToRegion(files, selRegion);
        };

        function setPickMode(on) {
            pickMode = !!on;
            rootEl.classList.toggle('sc-design-pick', pickMode);
            if (!pickMode) {
                hoveredRegion = null;
                hoverBox.style.display = 'none';
                hoverBadge.style.display = 'none';
            }
            syncShields();
            const btn = topbar.querySelector('#sctb-pick-toggle');
            if (btn) btn.classList.toggle('active', pickMode);
            const hint = drawer.querySelector('#scs-hint-bar');
            if (hint) {
                hint.textContent = pickMode
                    ? 'Click any panel to select. Drag selected panel or grip to move (X/Y).'
                    : 'Picker paused \u2014 page clicks work normally.';
            }
        }

        function onMouseMove(ev) {
            if (!pickMode || closed || cleanupHandleDrag || cleanupPendingMove) return;
            if (isOwnDesignUi(ev.target) || !isPointInCanvas(ev.clientX, ev.clientY)) {
                hoveredRegion = null;
                hoverBox.style.display = 'none';
                hoverBadge.style.display = 'none';
                return;
            }
            const hit = detectRegionFromElement(ev.target) || detectRegionFromElement(document.elementFromPoint(ev.clientX, ev.clientY));
            if (!hit) {
                hoveredRegion = null;
                hoverBox.style.display = 'none';
                hoverBadge.style.display = 'none';
                return;
            }
            hoveredRegion = hit;
            syncHoverOverlay();
        }

        function onPageMouseDown(ev) {
            if (!pickMode || closed) return;
            if (isOwnDesignUi(ev.target)) return;
            ev.preventDefault();
            ev.stopPropagation();
            if (ev.button !== 0 || !isPointInCanvas(ev.clientX, ev.clientY)) return;
            if (!MOVABLE_PANELS[selRegion] || isCorePanelHidden(selRegion)) return;
            const hit = detectRegionFromElement(ev.target) || detectRegionFromElement(document.elementFromPoint(ev.clientX, ev.clientY));
            if (!hit || hit.key !== selRegion) return;

            const startX = ev.clientX;
            const startY = ev.clientY;
            const regionKey = selRegion;
            if (cleanupPendingMove) { cleanupPendingMove(); cleanupPendingMove = null; }

            const onPendingMove = function (mv) {
                if (Math.hypot(mv.clientX - startX, mv.clientY - startY) >= 4) {
                    if (cleanupPendingMove) { cleanupPendingMove(); cleanupPendingMove = null; }
                    startPanelMove(regionKey, startX, startY, mv);
                }
            };
            const onPendingUp = function () {
                if (cleanupPendingMove) { cleanupPendingMove(); cleanupPendingMove = null; }
            };
            cleanupPendingMove = function () {
                window.removeEventListener('mousemove', onPendingMove, true);
                window.removeEventListener('mouseup', onPendingUp, true);
            };
            window.addEventListener('mousemove', onPendingMove, true);
            window.addEventListener('mouseup', onPendingUp, true);
        }

        function onInterceptPointer(ev) {
            if (!pickMode || closed) return;
            if (isOwnDesignUi(ev.target)) return;
            ev.preventDefault();
            ev.stopPropagation();
        }

        function onPickClick(ev) {
            if (!pickMode || closed) return;
            if (suppressNextClick) {
                ev.preventDefault();
                ev.stopPropagation();
                suppressNextClick = false;
                return;
            }
            if (isOwnDesignUi(ev.target)) return;
            ev.preventDefault();
            ev.stopPropagation();
            if (!isPointInCanvas(ev.clientX, ev.clientY)) return;
            const hit = detectRegionFromElement(ev.target) || detectRegionFromElement(document.elementFromPoint(ev.clientX, ev.clientY));
            if (!hit) return;
            selRegion = hit.key;
            selectedEl = hit.el;
            selectedBlock = hit.block || null;
            selPhotoIdx = -1;
            renderModal();
            renderTopbar();
            syncSelectionOverlay();
        }

        function onWheel(ev) {
            if (closed || zoomMode !== '100') return;
            const rightLimit = Math.max(80, window.innerWidth - getDrawerWidth());
            if (ev.clientX >= rightLimit || ev.clientY < TOPBAR_H) return;
            const b = document.body;
            let panned = false;
            if (ev.shiftKey || Math.abs(ev.deltaX) > 0) {
                panX -= (ev.shiftKey && Math.abs(ev.deltaX) === 0) ? ev.deltaY : ev.deltaX;
                panned = true;
            }
            if (!ev.shiftKey && ev.deltaY !== 0 && b) {
                const atBottom = b.scrollTop + b.clientHeight >= b.scrollHeight - 1;
                if (ev.altKey || (ev.deltaY > 0 && atBottom && panY > (window.innerHeight - TOPBAR_H - window.innerHeight)) || (ev.deltaY < 0 && panY < 0)) {
                    panY -= ev.deltaY;
                    panned = true;
                }
            }
            if (panned) {
                ev.preventDefault();
                updateCanvasTransform();
                scheduleOverlaySync();
            }
        }

        function isTextInputFocused(target) {
            const el = target || document.activeElement;
            if (!el || !el.tagName) return false;
            const tag = el.tagName.toLowerCase();
            if (tag === 'textarea' || el.isContentEditable) return true;
            if (tag === 'input') {
                const t = String(el.type || 'text').toLowerCase();
                return t === 'text' || t === 'search' || t === 'url' || t === 'email' || t === 'password' || t === 'tel';
            }
            return false;
        }

        function onKeyDown(ev) {
            if (ev.key === 'Escape') {
                ev.preventDefault();
                ev.stopPropagation();
                closeStudio();
                return;
            }
            if ((ev.ctrlKey || ev.metaKey) && !ev.altKey && !isTextInputFocused(ev.target)) {
                const k = String(ev.key || '').toLowerCase();
                if (k === 'z' && !ev.shiftKey) {
                    ev.preventDefault();
                    ev.stopPropagation();
                    undoEdit();
                } else if (k === 'y' || (k === 'z' && ev.shiftKey)) {
                    ev.preventDefault();
                    ev.stopPropagation();
                    redoEdit();
                }
            }
        }

        function onViewportChange() {
            updateCanvasTransform();
            scheduleOverlaySync();
        }

        function closeStudio() {
            if (closed) return;
            closed = true;
            if (activeDesignClose === closeStudio) activeDesignClose = null;
            if (overlayRaf) { cancelAnimationFrame(overlayRaf); overlayRaf = 0; }
            if (shieldTimer) { clearInterval(shieldTimer); shieldTimer = 0; }
            if (cleanupCropListeners) { cleanupCropListeners(); cleanupCropListeners = null; }
            if (cleanupHandleDrag) { cleanupHandleDrag(); cleanupHandleDrag = null; }
            if (cleanupPendingMove) { cleanupPendingMove(); cleanupPendingMove = null; }
            previewHighlightEl = null;
            previewHighlightLabel = '';
            hideSnapGuides();
            undoStack.length = 0;
            redoStack.length = 0;
            resetGestureHistory();
            window.removeEventListener('mousemove', onMouseMove, true);
            window.removeEventListener('mousedown', onPageMouseDown, true);
            window.removeEventListener('mouseup', onInterceptPointer, true);
            window.removeEventListener('click', onPickClick, true);
            window.removeEventListener('wheel', onWheel, true);
            window.removeEventListener('keydown', onKeyDown, true);
            window.removeEventListener('scroll', onViewportChange, true);
            window.removeEventListener('resize', onViewportChange);
            rootEl.classList.remove('sc-design-mode');
            rootEl.classList.remove('sc-design-pick');
            rootEl.style.removeProperty('--sc-obs-vw');
            rootEl.style.removeProperty('--sc-obs-vh');
            rootEl.style.removeProperty('--sc-obs-scale');
            rootEl.style.removeProperty('--sc-obs-tx');
            rootEl.style.removeProperty('--sc-obs-ty');
            rootEl.style.removeProperty('--sc-obs-canvas-bg');
            canvasBg.remove();
            canvasFrame.remove();
            shieldsLayer.remove();
            handlesLayer.remove();
            snapGuideV.remove();
            snapGuideH.remove();
            dragShield.remove();
            sizeTip.remove();
            hoverBox.remove();
            hoverBadge.remove();
            selBox.remove();
            topbar.remove();
            drawer.remove();
            qbFileInput.remove();
            applyLayoutCss();
            try {
                if (savedScrollX || savedScrollY) window.scrollTo(savedScrollX, savedScrollY);
            } catch (_) {}
        }

        activeDesignClose = closeStudio;

        window.addEventListener('mousemove', onMouseMove, true);
        window.addEventListener('mousedown', onPageMouseDown, true);
        window.addEventListener('mouseup', onInterceptPointer, true);
        window.addEventListener('click', onPickClick, true);
        window.addEventListener('wheel', onWheel, { capture: true, passive: false });
        window.addEventListener('keydown', onKeyDown, true);
        window.addEventListener('scroll', onViewportChange, true);
        window.addEventListener('resize', onViewportChange);
        shieldTimer = setInterval(function () {
            if (closed) return;
            if (pickMode) syncShields();
            scheduleOverlaySync();
        }, 400);

        function renderModal() {
            if (cleanupCropListeners) { cleanupCropListeners(); cleanupCropListeners = null; }
            previewHighlightEl = null;
            previewHighlightLabel = '';
            hoverBox.style.display = 'none';
            hoverBadge.style.display = 'none';
            const prevElListScroll = (function () {
                const el = drawer.querySelector('.scs-el-list');
                return el ? el.scrollTop : 0;
            })();
            const isToolbarSel = selRegion === 'toolbar';
            const hasPanelElements = selRegion === 'sidebar' || selRegion === 'header' || selRegion === 'main';
            const panelElItems = hasPanelElements ? getPanelElementItems(selRegion) : [];
            const hiddenPanelElCount = panelElItems.filter(isPanelItemHidden).length;
            const tbState = getToolbarState();
            const pageObj = ensurePageObj(selPage);
            const regObj = isToolbarSel ? defaultRegion('global') : pageObj.regions[selRegion];
            const curPath = normalizePath(location.pathname || '/');

            const pageOptions = [];
            const seenPages = Object.create(null);
            for (let i = 0; i < PRESET_PAGES.length; i++) {
                seenPages[PRESET_PAGES[i].key] = true;
                pageOptions.push(PRESET_PAGES[i]);
            }
            if (!seenPages[curPath]) {
                seenPages[curPath] = true;
                pageOptions.splice(1, 0, { key: curPath, label: 'Current (' + curPath + ')' });
            }
            const cfgPages = Object.keys(studioCfg.pages);
            for (let i = 0; i < cfgPages.length; i++) {
                if (!seenPages[cfgPages[i]]) {
                    seenPages[cfgPages[i]] = true;
                    pageOptions.push({ key: cfgPages[i], label: cfgPages[i] });
                }
            }

            const lay = ensureLayoutObj();
            const isCustomTheme = window.__scDesktopThemeId === 'custom';
            const sizeMeta = PANEL_SIZE_META[selRegion];
            const sizeStored = sizeMeta ? lay.panels[selRegion][sizeMeta.prop] : null;
            const sizeUiVal = sizeMeta ? (sizeStored !== null ? sizeStored : sizeMeta.fallback) : 0;
            const sbHStored = (selRegion === 'sidebar' && lay.panels.sidebar.height !== null && lay.panels.sidebar.height !== undefined) ? lay.panels.sidebar.height : null;
            const sbHUiVal = sbHStored !== null ? sbHStored : SIDEBAR_HEIGHT_META.fallback;
            const radTargetObj = selRegion === 'global' ? lay.global : (lay.panels[selRegion] || lay.global);
            const radStored = radTargetObj.radius;
            const radUiVal = radStored !== null ? radStored : 0;
            const padStored = radTargetObj.padding;
            const padUiVal = padStored !== null ? padStored : 0;

            const isMovableSel = !!MOVABLE_PANELS[selRegion];
            const posObj = isMovableSel ? lay.panels[selRegion] : null;
            const posXVal = posObj ? Math.round(Number(posObj.offsetX) || 0) : 0;
            const posYVal = posObj ? Math.round(Number(posObj.offsetY) || 0) : 0;

            const displayAccent = getEffectiveAccent();
            drawer.innerHTML = ''
                + '<div class=""scs-head"">'
                + '  <div class=""scs-title"">Design Inspector</div>'
                + '  <div class=""scs-head-actions"">'
                + '    <button type=""button"" class=""scs-btn"" id=""scs-layout-reset"" style=""padding:3px 7px;font-size:10px"">Reset Layout</button>'
                + '  </div>'
                + '</div>'
                + '<div class=""scs-hint-bar"" id=""scs-hint-bar"">'
                + (pickMode ? 'Click any panel to select. Drag selected panel or grip to move (X/Y).' : 'Picker paused \u2014 page clicks work normally.')
                + '</div>'
                + '<div class=""scs-body"">'
                + '  <div class=""scs-section"">'
                + '    <div class=""scs-row"" style=""justify-content:space-between"">'
                + '      <div class=""scs-sec-title"">Panel Layout (All Themes)</div>'
                + (isMovableSel ? '      <button type=""button"" class=""scs-btn"" id=""scs-pos-reset"" style=""padding:2px 6px;font-size:10px"">Reset Pos</button>' : '')
                + '    </div>'
                + '    <div class=""scs-tabs"" id=""scs-region-tabs"">'
                + REGIONS.map(function (r) {
                    const active = r.key === selRegion ? ' active' : '';
                    const isHid = isCorePanelHidden(r.key);
                    const dot = (r.key !== 'global' && pageObj.regions[r.key].enabled) ? ' \u2022' : '';
                    return '<button type=""button"" class=""scs-tab' + active + (isHid ? ' is-hidden' : '') + '"" data-reg=""' + r.key + '"">' + r.label + dot + '</button>';
                }).join('')
                + '<button type=""button"" class=""scs-tab' + (isToolbarSel ? ' active' : '') + '"" data-reg=""toolbar"">Top Toolbar</button>'
                + '    </div>'
                + (isToolbarSel
                    ? '<div class=""scs-field"">'
                      + '  <label><span>Top Toolbar Height</span><span id=""scs-tb-h-val"">' + (tbState.customHeight >= 32 ? (tbState.customHeight + 'px') : ('Default (' + tbState.height + 'px)')) + '</span></label>'
                      + '  <input type=""range"" min=""32"" max=""64"" id=""scs-tb-h"" value=""' + tbState.height + '"">'
                      + '</div>'
                      + '<div class=""scs-row"" style=""justify-content:space-between"">'
                      + '  <label class=""scs-row"" style=""cursor:pointer""><input type=""checkbox"" id=""scs-tb-bg-en""' + (tbState.bgEnabled ? ' checked' : '') + '> Custom Background</label>'
                      + '  <input type=""color"" class=""scs-color"" id=""scs-tb-bg"" value=""' + tbState.bgColor + '"" title=""Toolbar Background Color"">'
                      + '</div>'
                      + '<div class=""scs-row"" style=""justify-content:space-between"">'
                      + '  <span style=""color:#c8c8d2;font-size:11px"">Button Size</span>'
                      + '  <div class=""scs-seg"" id=""scs-tb-size"">'
                      + '    <button type=""button"" data-sz=""S"" class=""' + (tbState.size === 'S' ? 'active' : '') + '"">S</button>'
                      + '    <button type=""button"" data-sz=""M"" class=""' + (tbState.size === 'M' ? 'active' : '') + '"">M</button>'
                      + '    <button type=""button"" data-sz=""L"" class=""' + (tbState.size === 'L' ? 'active' : '') + '"">L</button>'
                      + '  </div>'
                      + '</div>'
                      + '<div class=""scs-row"">'
                      + '  <button type=""button"" class=""scs-btn scs-btn-primary"" id=""scs-tb-customize"">Customize Toolbar\u2026</button>'
                      + '  <button type=""button"" class=""scs-btn"" id=""scs-tb-reset"">Reset</button>'
                      + '</div>'
                    : (isMovableSel
                        ? '<div class=""scs-pos-grid"">'
                          + '  <div class=""scs-field"">'
                          + '    <label><span>X Offset</span><span style=""color:#8e8e9a"">px</span></label>'
                          + '    <div class=""scs-num-row"">'
                          + '      <input type=""range"" min=""-600"" max=""600"" id=""scs-ox-rng"" value=""' + Math.max(-600, Math.min(600, posXVal)) + '"" style=""flex:1"">'
                          + '      <input type=""number"" class=""scs-num"" id=""scs-ox"" min=""-1200"" max=""1200"" step=""1"" value=""' + posXVal + '"">'
                          + '    </div>'
                          + '  </div>'
                          + '  <div class=""scs-field"">'
                          + '    <label><span>Y Offset</span><span style=""color:#8e8e9a"">px</span></label>'
                          + '    <div class=""scs-num-row"">'
                          + '      <input type=""range"" min=""-400"" max=""400"" id=""scs-oy-rng"" value=""' + Math.max(-400, Math.min(400, posYVal)) + '"" style=""flex:1"">'
                          + '      <input type=""number"" class=""scs-num"" id=""scs-oy"" min=""-800"" max=""800"" step=""1"" value=""' + posYVal + '"">'
                          + '    </div>'
                          + '  </div>'
                          + '</div>'
                        : '')
                      + (sizeMeta
                        ? '<div class=""scs-field"">'
                          + '  <label><span>' + getRegionLabel(selRegion) + ' ' + sizeMeta.label + '</span><span id=""scs-lay-size-val"">' + (sizeStored !== null ? (sizeStored + 'px') : 'Default') + '</span></label>'
                          + '  <input type=""range"" min=""' + sizeMeta.min + '"" max=""' + sizeMeta.max + '"" id=""scs-lay-size"" value=""' + sizeUiVal + '"">'
                          + '</div>'
                        : '')
                      + (selRegion === 'sidebar'
                        ? '<div class=""scs-field"">'
                          + '  <label><span>Sidebar Max Height</span><span style=""display:inline-flex;align-items:center;gap:6px""><span id=""scs-lay-sb-h-val"">' + (sbHStored !== null ? (sbHStored + 'px') : 'Auto') + '</span><button type=""button"" class=""scs-btn"" id=""scs-lay-sb-h-auto"" style=""padding:1px 5px;font-size:10px""' + (sbHStored === null ? ' disabled' : '') + '>Auto</button></span></label>'
                          + '  <input type=""range"" min=""' + SIDEBAR_HEIGHT_META.min + '"" max=""' + SIDEBAR_HEIGHT_META.max + '"" id=""scs-lay-sb-h"" value=""' + sbHUiVal + '"">'
                          + '</div>'
                        : '')
                      + '<div class=""scs-field"">'
                      + '  <label><span>' + (selRegion === 'global' ? 'Panel Corner Radius' : (getRegionLabel(selRegion) + ' Corner Radius')) + '</span><span id=""scs-lay-rad-val"">' + (radStored !== null ? (radStored + 'px') : 'Default') + '</span></label>'
                      + '  <input type=""range"" min=""0"" max=""24"" id=""scs-lay-rad"" value=""' + radUiVal + '"">'
                      + '</div>'
                      + '<div class=""scs-field"">'
                      + '  <label><span>' + (selRegion === 'global' ? 'Panel Padding' : (getRegionLabel(selRegion) + ' Padding')) + '</span><span id=""scs-lay-pad-val"">' + (padStored !== null ? (padStored + 'px') : 'Default') + '</span></label>'
                      + '  <input type=""range"" min=""0"" max=""32"" id=""scs-lay-pad"" value=""' + padUiVal + '"">'
                      + '</div>')
                + '    <div class=""scs-row"" style=""justify-content:space-between"">'
                + '      <span style=""color:#c8c8d2;font-size:11px"">Sidebar Position</span>'
                + '      <div class=""scs-seg"" id=""scs-sb-pos"">'
                + '        <button type=""button"" data-pos=""left"" class=""' + (lay.sidebarPos === 'left' ? 'active' : '') + '"">Left</button>'
                + '        <button type=""button"" data-pos=""right"" class=""' + (lay.sidebarPos !== 'left' ? 'active' : '') + '"">Right</button>'
                + '      </div>'
                + '    </div>'
                + '    <div class=""scs-field"">'
                + '      <label><span>Show / Hide Panels</span></label>'
                + '      <div class=""scs-vis-grid"" id=""scs-vis-grid"">'
                + ['header', 'main', 'sidebar', 'player'].map(function (pk) {
                    const hid = isCorePanelHidden(pk);
                    const lbl = pk === 'main' ? 'Main' : (pk === 'player' ? 'Player' : CORE_PANEL_DEFS[pk].label);
                    return '<button type=""button"" class=""scs-vis-btn' + (hid ? ' is-hidden' : '') + '"" data-vis=""' + pk + '"" title=""' + (hid ? 'Show ' : 'Hide ') + CORE_PANEL_DEFS[pk].label + '"">' + lbl + '</button>';
                }).join('')
                + '      </div>'
                + '    </div>'
                + (lay.hidden.length > 0
                    ? '<div class=""scs-field"">'
                      + '  <label><span>Hidden Panels (' + lay.hidden.length + ')</span></label>'
                      + '  <div class=""scs-hidden-list"" id=""scs-hidden-list"">'
                      + lay.hidden.map(function (h) {
                          return '<div class=""scs-hidden-item""><span title=""' + h.selector.replace(/""/g, '') + '"">' + h.label + '</span><button type=""button"" class=""scs-btn"" data-restore=""' + h.id.replace(/""/g, '') + '"" style=""padding:2px 6px;font-size:10px"">Restore</button></div>';
                      }).join('')
                      + '  </div>'
                      + '</div>'
                    : '<div style=""color:#7e7e8c;font-size:10px"">No hidden panels. Select any panel or block to hide it.</div>')
                + '  </div>'
                + (hasPanelElements
                    ? '  <div class=""scs-section"" id=""scs-panel-elements"">'
                      + '    <div class=""scs-row"" style=""justify-content:space-between;gap:4px"">'
                      + '      <div class=""scs-sec-title"">Panel Elements \u00b7 ' + (selRegion === 'main' ? 'Main' : getRegionLabel(selRegion)) + '</div>'
                      + '      <div class=""scs-el-meta"">'
                      + (hiddenPanelElCount > 0 ? ('<span>' + hiddenPanelElCount + ' hidden</span><button type=""button"" class=""scs-el-btn"" id=""scs-el-show-all"" title=""Show all elements in this panel"">Show All</button>') : '')
                      + (selRegion === 'sidebar' && lay.sidebarOrder.length > 0 ? '<button type=""button"" class=""scs-el-btn"" id=""scs-el-reset-order"" title=""Reset sidebar module order"">Reset Order</button>' : '')
                      + '      </div>'
                      + '    </div>'
                      + (panelElItems.length > 0
                          ? '    <div class=""scs-el-list"" id=""scs-el-list"">'
                            + panelElItems.map(function (it, idx) {
                                const isHid = isPanelItemHidden(it);
                                const safeLbl = escapeHtmlText(it.label);
                                const safeSel = escapeHtmlText(it.selector);
                                const moveBtns = selRegion === 'sidebar'
                                    ? '<button type=""button"" class=""scs-el-btn"" data-el-move=""-1"" data-el-idx=""' + idx + '"" title=""Move up""' + (idx === 0 ? ' disabled' : '') + '>\u2191</button>'
                                      + '<button type=""button"" class=""scs-el-btn"" data-el-move=""1"" data-el-idx=""' + idx + '"" title=""Move down""' + (idx === panelElItems.length - 1 ? ' disabled' : '') + '>\u2193</button>'
                                    : '';
                                return '<div class=""scs-el-row' + (isHid ? ' is-hidden' : '') + '"" data-el-idx=""' + idx + '"" title=""' + safeLbl + ' (' + safeSel + ')"">'
                                    + '<span class=""scs-el-name"">' + safeLbl + '</span>'
                                    + '<span class=""scs-el-actions"">' + moveBtns
                                    + '<button type=""button"" class=""scs-el-btn' + (isHid ? ' is-toggle-hidden' : '') + '"" data-el-toggle=""' + idx + '"" title=""' + (isHid ? 'Show ' : 'Hide ') + safeLbl + '"">' + (isHid ? 'Show' : 'Hide') + '</button>'
                                    + '</span></div>';
                            }).join('')
                            + '    </div>'
                          : '<div style=""color:#7e7e8c;font-size:10px"">No inner elements found on this page yet.</div>')
                      + '  </div>'
                    : '')
                + '  <div class=""scs-section"">'
                + '    <div class=""scs-sec-title"">Target Page &amp; Appearance</div>'
                + (!isCustomTheme
                    ? '<div class=""scs-note""><span>Colors &amp; photos need Custom theme.</span><button type=""button"" class=""scs-btn scs-btn-primary"" id=""scs-use-custom"" style=""padding:2px 7px;font-size:10px"">Use Custom</button></div>'
                    : '')
                + '    <div class=""scs-row"">'
                + '      <select class=""scs-select"" id=""scs-page"" style=""flex:1"">'
                + pageOptions.map(function (o) {
                    return '<option value=""' + o.key + '""' + (o.key === selPage ? ' selected' : '') + '>' + o.label + '</option>';
                }).join('')
                + '      </select>'
                + '      <select class=""scs-select"" id=""scs-interval"" title=""Slideshow interval"">'
                + INTERVALS.map(function (iv) {
                    return '<option value=""' + iv.sec + '""' + (Number(pageObj.slideshowInterval) === iv.sec ? ' selected' : '') + '>' + iv.label + '</option>';
                }).join('')
                + '      </select>'
                + '    </div>'
                + (selRegion !== 'global' && !isToolbarSel
                    ? '<div class=""scs-row"" style=""justify-content:space-between"">'
                      + '  <label class=""scs-row"" style=""cursor:pointer""><input type=""checkbox"" id=""scs-reg-en""' + (regObj.enabled ? ' checked' : '') + '> Override region</label>'
                      + '  <input type=""color"" class=""scs-color"" id=""scs-reg-color"" value=""' + regObj.color + '"" title=""Region Tint"">'
                      + '</div>'
                      + '<div class=""scs-field"">'
                      + '  <label><span>Region Opacity</span><span id=""scs-reg-op-val"">' + regObj.opacity + '%</span></label>'
                      + '  <input type=""range"" min=""0"" max=""100"" id=""scs-reg-op"" value=""' + regObj.opacity + '"">'
                      + '</div>'
                    : '')
                + (!isToolbarSel
                    ? '    <div class=""scs-row"">'
                      + '      <button type=""button"" class=""scs-btn scs-btn-primary"" id=""scs-add-photos"">+ Add Photos</button>'
                      + '      <button type=""button"" class=""scs-btn"" id=""scs-reg-reset"">Reset Region</button>'
                      + '      <input type=""file"" id=""scs-file-input"" accept=""image/*"" multiple style=""position:fixed;left:-9999px;top:0;width:1px;height:1px;opacity:0;pointer-events:none;"">'
                      + '    </div>'
                      + '    <div class=""scs-photos"" id=""scs-photos-list""></div>'
                      + '    <div id=""scs-crop-mount""></div>'
                    : '<div style=""color:#7e7e8c;font-size:10px"">Select a web region (Global, Main, Sidebar, Header, Player, Lyrics) to manage page backgrounds and photos.</div>')
                + '  </div>'
                + '  <div class=""scs-section"">'
                + '    <div class=""scs-sec-title"">Global Appearance</div>'
                + '    <div class=""scs-grid-colors"">'
                + '      <div class=""scs-field""><label><span>Accent</span><span id=""scs-accent-val"">' + displayAccent + '</span></label><div class=""scs-row"" style=""flex-wrap:nowrap;gap:6px""><input type=""color"" class=""scs-color"" id=""scs-accent"" value=""' + displayAccent + '""><label style=""display:inline-flex;align-items:center;gap:4px;font-size:10px;color:#b8b8c4;cursor:pointer;white-space:nowrap;user-select:none"" title=""Automatically extract accent color from active background photo""><input type=""checkbox"" id=""scs-auto-accent""' + (studioCfg.autoPhotoAccent ? ' checked' : '') + ' style=""margin:0;accent-color:var(--sc-accent,#a855f7)"">Auto from Photo</label></div></div>'
                + '      <div class=""scs-field""><label><span>Tint</span><span id=""scs-tint-val"">' + studioCfg.general.surfaceTint + '</span></label><input type=""color"" class=""scs-color"" id=""scs-tint"" value=""' + studioCfg.general.surfaceTint + '""></div>'
                + '    </div>'
                + '    <div class=""scs-field""><label><span>Card / Surface Opacity</span><span id=""scs-op-val"">' + studioCfg.general.surfaceOpacity + '%</span></label><input type=""range"" min=""0"" max=""100"" id=""scs-op"" value=""' + studioCfg.general.surfaceOpacity + '""></div>'
                + '    <div class=""scs-field""><label><span>Background Blur</span><span id=""scs-blur-val"">' + studioCfg.general.blur + 'px</span></label><input type=""range"" min=""0"" max=""24"" id=""scs-blur"" value=""' + studioCfg.general.blur + '""></div>'
                + '    <div class=""scs-field""><label><span>Background Dim</span><span id=""scs-dim-val"">' + studioCfg.general.dim + '%</span></label><input type=""range"" min=""0"" max=""90"" id=""scs-dim"" value=""' + studioCfg.general.dim + '""></div>'
                + '  </div>'
                + '</div>'
                + '<div class=""scs-foot"">'
                + '  <button type=""button"" class=""scs-btn"" id=""scs-reset"">Reset All</button>'
                + '  <button type=""button"" class=""scs-btn scs-btn-primary"" id=""scs-done"">Done (Esc)</button>'
                + '</div>';

            const regResetBtn = drawer.querySelector('#scs-reg-reset');
            if (regResetBtn) regResetBtn.onclick = function () { resetRegion(selRegion); };
            const posResetBtn = drawer.querySelector('#scs-pos-reset');
            if (posResetBtn) posResetBtn.onclick = function () { resetPanelPosition(selRegion); };
            drawer.querySelector('#scs-done').onclick = function () { closeStudio(); };
            drawer.querySelector('#scs-layout-reset').onclick = function () {
                flushGestureEdit();
                const beforeSnap = snapshotCfg();
                studioCfg.layout = defaultLayout();
                selectedBlock = null;
                pushSnapshot(beforeSnap);
                saveConfig();
                renderModal();
                renderTopbar();
                syncShields();
                syncSelectionOverlay();
            };
            if (isMovableSel && posObj) {
                const oxRng = drawer.querySelector('#scs-ox-rng');
                const oxNum = drawer.querySelector('#scs-ox');
                const oyRng = drawer.querySelector('#scs-oy-rng');
                const oyNum = drawer.querySelector('#scs-oy');
                const applyOx = function (val, key) {
                    beginGestureEdit(key);
                    const v = clampOffset(val, -1200, 1200);
                    posObj.offsetX = v;
                    applyLayoutCss();
                    syncPosAndSizeInputs(selRegion);
                    syncShields();
                    syncSelectionOverlay();
                    updateHistoryButtons();
                };
                const applyOy = function (val, key) {
                    beginGestureEdit(key);
                    const v = clampOffset(val, -800, 800);
                    posObj.offsetY = v;
                    applyLayoutCss();
                    syncPosAndSizeInputs(selRegion);
                    syncShields();
                    syncSelectionOverlay();
                    updateHistoryButtons();
                };
                if (oxRng) {
                    oxRng.oninput = function (e) { applyOx(e.target.value, 'dr-ox'); };
                    oxRng.onchange = function () { saveConfig(); commitGestureEdit('dr-ox'); };
                }
                if (oxNum) {
                    oxNum.oninput = function (e) { applyOx(e.target.value, 'dr-ox'); };
                    oxNum.onchange = function (e) { applyOx(e.target.value, 'dr-ox'); saveConfig(); commitGestureEdit('dr-ox'); };
                }
                if (oyRng) {
                    oyRng.oninput = function (e) { applyOy(e.target.value, 'dr-oy'); };
                    oyRng.onchange = function () { saveConfig(); commitGestureEdit('dr-oy'); };
                }
                if (oyNum) {
                    oyNum.oninput = function (e) { applyOy(e.target.value, 'dr-oy'); };
                    oyNum.onchange = function (e) { applyOy(e.target.value, 'dr-oy'); saveConfig(); commitGestureEdit('dr-oy'); };
                }
            }
            const useCustomBtn = drawer.querySelector('#scs-use-custom');
            if (useCustomBtn) {
                useCustomBtn.onclick = function () {
                    if (window.__scDesktop && typeof window.__scDesktop.setTheme === 'function') {
                        window.__scDesktop.setTheme('custom');
                    }
                    setTimeout(function () {
                        applyStudioAll(true);
                        if (!closed) renderModal();
                    }, 80);
                };
            }
            const laySizeInput = drawer.querySelector('#scs-lay-size');
            if (laySizeInput && sizeMeta) {
                laySizeInput.oninput = function (e) {
                    const v = Number(e.target.value);
                    beginGestureEdit('dr-size');
                    lay.panels[selRegion][sizeMeta.prop] = v;
                    drawer.querySelector('#scs-lay-size-val').textContent = Math.round(v) + 'px';
                    saveConfig();
                    syncPosAndSizeInputs(selRegion);
                    syncShields();
                    syncSelectionOverlay();
                    updateHistoryButtons();
                };
                laySizeInput.onchange = function () { commitGestureEdit('dr-size'); };
            }
            const laySbHInput = drawer.querySelector('#scs-lay-sb-h');
            if (laySbHInput) {
                laySbHInput.oninput = function (e) {
                    const v = Number(e.target.value);
                    beginGestureEdit('dr-sb-h');
                    lay.panels.sidebar.height = v;
                    drawer.querySelector('#scs-lay-sb-h-val').textContent = Math.round(v) + 'px';
                    const autoBtn = drawer.querySelector('#scs-lay-sb-h-auto');
                    if (autoBtn) autoBtn.disabled = false;
                    saveConfig();
                    syncPosAndSizeInputs('sidebar');
                    syncShields();
                    syncSelectionOverlay();
                    updateHistoryButtons();
                };
                laySbHInput.onchange = function () { commitGestureEdit('dr-sb-h'); };
            }
            const laySbHAuto = drawer.querySelector('#scs-lay-sb-h-auto');
            if (laySbHAuto) {
                laySbHAuto.onclick = function () {
                    flushGestureEdit();
                    const beforeSnap = snapshotCfg();
                    lay.panels.sidebar.height = null;
                    pushSnapshot(beforeSnap);
                    saveConfig();
                    syncPosAndSizeInputs('sidebar');
                    syncShields();
                    syncSelectionOverlay();
                };
            }
            const layRadInput = drawer.querySelector('#scs-lay-rad');
            if (layRadInput) {
                layRadInput.oninput = function (e) {
                    const v = Number(e.target.value);
                    beginGestureEdit('dr-rad');
                    radTargetObj.radius = v;
                    drawer.querySelector('#scs-lay-rad-val').textContent = Math.round(v) + 'px';
                    saveConfig();
                    updateHistoryButtons();
                };
                layRadInput.onchange = function () { commitGestureEdit('dr-rad'); };
            }
            const layPadInput = drawer.querySelector('#scs-lay-pad');
            if (layPadInput) {
                layPadInput.oninput = function (e) {
                    const v = Number(e.target.value);
                    beginGestureEdit('dr-pad');
                    radTargetObj.padding = v;
                    drawer.querySelector('#scs-lay-pad-val').textContent = Math.round(v) + 'px';
                    saveConfig();
                    syncShields();
                    syncSelectionOverlay();
                    updateHistoryButtons();
                };
                layPadInput.onchange = function () { commitGestureEdit('dr-pad'); };
            }
            if (isToolbarSel) {
                const tbH = drawer.querySelector('#scs-tb-h');
                const tbBgEn = drawer.querySelector('#scs-tb-bg-en');
                const tbBg = drawer.querySelector('#scs-tb-bg');
                const tbCust = drawer.querySelector('#scs-tb-customize');
                const tbReset = drawer.querySelector('#scs-tb-reset');
                if (tbH) {
                    const applyTbH = function (e) {
                        const v = Number(e.target.value);
                        drawer.querySelector('#scs-tb-h-val').textContent = Math.round(v) + 'px';
                        window.__scToolbarState = Object.assign({}, getToolbarState(), { height: v, customHeight: v });
                        postHostMsg({ type: 'setToolbarStyle', height: v });
                    };
                    tbH.oninput = applyTbH;
                    tbH.onchange = applyTbH;
                }
                if (tbBgEn) {
                    tbBgEn.onchange = function (e) {
                        const en = !!e.target.checked;
                        const col = tbBg ? tbBg.value : tbState.bgColor;
                        window.__scToolbarState = Object.assign({}, getToolbarState(), { bgEnabled: en, bgColor: col });
                        postHostMsg({ type: 'setToolbarStyle', bgColor: en ? col : '' });
                    };
                }
                if (tbBg) {
                    const applyTbBg = function (e) {
                        const col = e.target.value;
                        if (tbBgEn) tbBgEn.checked = true;
                        window.__scToolbarState = Object.assign({}, getToolbarState(), { bgEnabled: true, bgColor: col });
                        postHostMsg({ type: 'setToolbarStyle', bgColor: col });
                    };
                    tbBg.oninput = applyTbBg;
                    tbBg.onchange = applyTbBg;
                }
                const tbSzBtns = drawer.querySelectorAll('#scs-tb-size button');
                for (let i = 0; i < tbSzBtns.length; i++) {
                    tbSzBtns[i].onclick = function () {
                        const sz = this.getAttribute('data-sz') || 'M';
                        window.__scToolbarState = Object.assign({}, getToolbarState(), { size: sz });
                        postHostMsg({ type: 'setToolbarStyle', size: sz });
                        for (let j = 0; j < tbSzBtns.length; j++) tbSzBtns[j].classList.toggle('active', tbSzBtns[j] === this);
                        setTimeout(function () {
                            if (!closed && selRegion === 'toolbar') renderModal();
                        }, 100);
                    };
                }
                if (tbCust) {
                    tbCust.onclick = function () { postHostMsg({ type: 'openToolbarCustomize' }); };
                }
                if (tbReset) {
                    tbReset.onclick = function () {
                        window.__scToolbarState = { height: 38, customHeight: 0, bgEnabled: false, bgColor: '#13131c', size: 'M' };
                        postHostMsg({ type: 'setToolbarStyle', reset: true });
                        setTimeout(function () {
                            if (!closed && selRegion === 'toolbar') renderModal();
                        }, 100);
                    };
                }
            }
            const sbPosBtns = drawer.querySelectorAll('#scs-sb-pos button');
            for (let i = 0; i < sbPosBtns.length; i++) {
                sbPosBtns[i].onclick = function () {
                    flushGestureEdit();
                    const beforeSnap = snapshotCfg();
                    lay.sidebarPos = this.getAttribute('data-pos') === 'left' ? 'left' : 'right';
                    pushSnapshot(beforeSnap);
                    saveConfig();
                    renderModal();
                    syncShields();
                    syncSelectionOverlay();
                };
            }
            const visBtns = drawer.querySelectorAll('#scs-vis-grid .scs-vis-btn');
            for (let i = 0; i < visBtns.length; i++) {
                visBtns[i].onclick = function () {
                    const pk = this.getAttribute('data-vis');
                    flushGestureEdit();
                    const beforeSnap = snapshotCfg();
                    toggleCorePanelHidden(pk);
                    pushSnapshot(beforeSnap);
                    renderModal();
                    renderTopbar();
                    syncShields();
                    syncSelectionOverlay();
                };
            }
            const restoreBtns = drawer.querySelectorAll('[data-restore]');
            for (let i = 0; i < restoreBtns.length; i++) {
                restoreBtns[i].onclick = function () {
                    flushGestureEdit();
                    const beforeSnap = snapshotCfg();
                    restoreHiddenById(this.getAttribute('data-restore'));
                    pushSnapshot(beforeSnap);
                    renderModal();
                    renderTopbar();
                    syncShields();
                    syncSelectionOverlay();
                };
            }
            if (hasPanelElements) {
                const elListBox = drawer.querySelector('#scs-el-list');
                if (elListBox && prevElListScroll > 0) elListBox.scrollTop = prevElListScroll;
                const elShowAllBtn = drawer.querySelector('#scs-el-show-all');
                if (elShowAllBtn) {
                    elShowAllBtn.onclick = function () {
                        flushGestureEdit();
                        const beforeSnap = snapshotCfg();
                        for (let i = 0; i < panelElItems.length; i++) {
                            if (isPanelItemHidden(panelElItems[i])) {
                                setPanelItemHidden(panelElItems[i], false);
                            }
                        }
                        pushSnapshot(beforeSnap);
                        renderModal();
                        renderTopbar();
                        syncShields();
                        syncSelectionOverlay();
                    };
                }
                const elResetOrderBtn = drawer.querySelector('#scs-el-reset-order');
                if (elResetOrderBtn) {
                    elResetOrderBtn.onclick = function () {
                        flushGestureEdit();
                        const beforeSnap = snapshotCfg();
                        lay.sidebarOrder = [];
                        pushSnapshot(beforeSnap);
                        saveConfig();
                        renderModal();
                        renderTopbar();
                        syncShields();
                        syncSelectionOverlay();
                    };
                }
                const elRows = drawer.querySelectorAll('.scs-el-row');
                for (let i = 0; i < elRows.length; i++) {
                    elRows[i].addEventListener('mouseenter', function () {
                        const idx = Number(this.getAttribute('data-el-idx'));
                        const it = panelElItems[idx];
                        if (it && it.el && !isPanelItemHidden(it)) {
                            setPreviewHighlight(it.el, getRegionLabel(selRegion) + ' \u203a ' + it.label);
                        }
                    });
                    elRows[i].addEventListener('mouseleave', function () {
                        setPreviewHighlight(null, '');
                    });
                }
                const elToggleBtns = drawer.querySelectorAll('[data-el-toggle]');
                for (let i = 0; i < elToggleBtns.length; i++) {
                    elToggleBtns[i].onclick = function (ev) {
                        ev.stopPropagation();
                        const idx = Number(this.getAttribute('data-el-toggle'));
                        const it = panelElItems[idx];
                        if (!it) return;
                        flushGestureEdit();
                        const beforeSnap = snapshotCfg();
                        setPanelItemHidden(it, !isPanelItemHidden(it));
                        pushSnapshot(beforeSnap);
                        renderModal();
                        renderTopbar();
                        syncShields();
                        syncSelectionOverlay();
                    };
                }
                const elMoveBtns = drawer.querySelectorAll('[data-el-move]');
                for (let i = 0; i < elMoveBtns.length; i++) {
                    elMoveBtns[i].onclick = function (ev) {
                        ev.stopPropagation();
                        const idx = Number(this.getAttribute('data-el-idx'));
                        const dir = Number(this.getAttribute('data-el-move'));
                        const it = panelElItems[idx];
                        if (!it || !dir) return;
                        flushGestureEdit();
                        const beforeSnap = snapshotCfg();
                        if (moveSidebarItemOrder(it.key, dir, panelElItems)) {
                            pushSnapshot(beforeSnap);
                            renderModal();
                            renderTopbar();
                            syncShields();
                            syncSelectionOverlay();
                        }
                    };
                }
            }
            drawer.querySelector('#scs-reset').onclick = function () {
                flushGestureEdit();
                const beforeSnap = snapshotCfg();
                studioCfg = defaultConfig();
                photoAccentSeq++;
                currentAutoAccent = '';
                currentAutoAccentPhotoId = '';
                selPage = '*';
                selRegion = 'global';
                selectedEl = document.documentElement;
                selectedBlock = null;
                selPhotoIdx = -1;
                pushSnapshot(beforeSnap);
                saveConfig();
                renderModal();
                renderTopbar();
                syncShields();
                syncSelectionOverlay();
            };

            const drAccentEl = drawer.querySelector('#scs-accent');
            drAccentEl.oninput = function (e) {
                beginGestureEdit('dr-accent');
                studioCfg.general.accent = e.target.value;
                studioCfg.autoPhotoAccent = false;
                currentAutoAccent = '';
                currentAutoAccentPhotoId = '';
                photoAccentSeq++;
                const autoChk = drawer.querySelector('#scs-auto-accent');
                if (autoChk) autoChk.checked = false;
                drawer.querySelector('#scs-accent-val').textContent = e.target.value;
                saveConfig();
                updateHistoryButtons();
            };
            drAccentEl.onchange = function () { commitGestureEdit('dr-accent'); };
            const drAutoAccentEl = drawer.querySelector('#scs-auto-accent');
            if (drAutoAccentEl) {
                drAutoAccentEl.onchange = function (e) {
                    flushGestureEdit();
                    const beforeSnap = snapshotCfg();
                    studioCfg.autoPhotoAccent = !!e.target.checked;
                    if (!studioCfg.autoPhotoAccent) {
                        currentAutoAccent = '';
                        currentAutoAccentPhotoId = '';
                        photoAccentSeq++;
                    }
                    pushSnapshot(beforeSnap);
                    saveConfig();
                    updateHistoryButtons();
                };
            }
            const drTintEl = drawer.querySelector('#scs-tint');
            drTintEl.oninput = function (e) {
                beginGestureEdit('dr-tint');
                studioCfg.general.surfaceTint = e.target.value;
                drawer.querySelector('#scs-tint-val').textContent = e.target.value;
                saveConfig();
                syncTopbarValues();
                updateHistoryButtons();
            };
            drTintEl.onchange = function () { commitGestureEdit('dr-tint'); };
            const drOpEl = drawer.querySelector('#scs-op');
            drOpEl.oninput = function (e) {
                beginGestureEdit('dr-op');
                studioCfg.general.surfaceOpacity = Number(e.target.value);
                drawer.querySelector('#scs-op-val').textContent = studioCfg.general.surfaceOpacity + '%';
                saveConfig();
                syncTopbarValues();
                updateHistoryButtons();
            };
            drOpEl.onchange = function () { commitGestureEdit('dr-op'); };
            const drBlurEl = drawer.querySelector('#scs-blur');
            drBlurEl.oninput = function (e) {
                beginGestureEdit('dr-blur');
                studioCfg.general.blur = Number(e.target.value);
                drawer.querySelector('#scs-blur-val').textContent = studioCfg.general.blur + 'px';
                saveConfig();
                updateHistoryButtons();
            };
            drBlurEl.onchange = function () { commitGestureEdit('dr-blur'); };
            const drDimEl = drawer.querySelector('#scs-dim');
            drDimEl.oninput = function (e) {
                beginGestureEdit('dr-dim');
                studioCfg.general.dim = Number(e.target.value);
                drawer.querySelector('#scs-dim-val').textContent = studioCfg.general.dim + '%';
                saveConfig();
                updateHistoryButtons();
            };
            drDimEl.onchange = function () { commitGestureEdit('dr-dim'); };

            drawer.querySelector('#scs-page').onchange = function (e) {
                selPage = e.target.value;
                selPhotoIdx = -1;
                renderModal();
                renderTopbar();
            };
            drawer.querySelector('#scs-interval').onchange = function (e) {
                flushGestureEdit();
                const beforeSnap = snapshotCfg();
                pageObj.slideshowInterval = Number(e.target.value) || 30;
                pushSnapshot(beforeSnap);
                saveConfig();
            };

            const tabBtns = drawer.querySelectorAll('.scs-tab');
            for (let i = 0; i < tabBtns.length; i++) {
                tabBtns[i].onclick = function () {
                    selRegion = this.getAttribute('data-reg');
                    selectedEl = selRegion === 'toolbar' ? null : queryElementForRegion(selRegion);
                    selectedBlock = null;
                    selPhotoIdx = -1;
                    renderModal();
                    renderTopbar();
                    syncSelectionOverlay();
                };
            }

            if (selRegion !== 'global' && !isToolbarSel) {
                drawer.querySelector('#scs-reg-en').onchange = function (e) {
                    flushGestureEdit();
                    const beforeSnap = snapshotCfg();
                    regObj.enabled = !!e.target.checked;
                    pushSnapshot(beforeSnap);
                    saveConfig();
                    renderModal();
                    syncTopbarValues();
                };
                const drRegColorEl = drawer.querySelector('#scs-reg-color');
                drRegColorEl.oninput = function (e) {
                    beginGestureEdit('dr-reg-color');
                    regObj.color = e.target.value;
                    regObj.enabled = true;
                    drawer.querySelector('#scs-reg-en').checked = true;
                    saveConfig();
                    syncTopbarValues();
                    updateHistoryButtons();
                };
                drRegColorEl.onchange = function () { commitGestureEdit('dr-reg-color'); };
                const drRegOpEl = drawer.querySelector('#scs-reg-op');
                drRegOpEl.oninput = function (e) {
                    beginGestureEdit('dr-reg-op');
                    regObj.opacity = Number(e.target.value);
                    regObj.enabled = true;
                    drawer.querySelector('#scs-reg-en').checked = true;
                    drawer.querySelector('#scs-reg-op-val').textContent = regObj.opacity + '%';
                    saveConfig();
                    syncTopbarValues();
                    updateHistoryButtons();
                };
                drRegOpEl.onchange = function () { commitGestureEdit('dr-reg-op'); };
            }

            const fileInput = drawer.querySelector('#scs-file-input');
            const addPhotosBtn = drawer.querySelector('#scs-add-photos');
            if (addPhotosBtn && fileInput) {
                addPhotosBtn.onclick = function () {
                    fileInput.value = '';
                    fileInput.click();
                };
                fileInput.onchange = function () {
                    const files = Array.from(fileInput.files || []);
                    addPhotosToRegion(files, selRegion);
                };
            }

            // Render photo thumbnails
            const listEl = drawer.querySelector('#scs-photos-list');
            if (!listEl) {
                // Toolbar tab selected; skip web photo list & crop mount
            } else if (!regObj.photos.length) {
                listEl.innerHTML = '<span style=""color:#848492;font-size:11px"">No photos added for this page/region.</span>';
            } else {
                regObj.photos.forEach(function (ph, idx) {
                    const card = document.createElement('div');
                    card.className = 'scs-thumb' + (idx === selPhotoIdx ? ' selected' : '');
                    const imgDiv = document.createElement('div');
                    imgDiv.className = 'scs-thumb-img';
                    imgDiv.title = 'Click to crop / position';
                    imgDiv.onclick = function () {
                        selPhotoIdx = (selPhotoIdx === idx) ? -1 : idx;
                        if (selPhotoIdx !== -1 && (selPage === '*' || normalizePath(selPage) === normalizePath(location.pathname || '/'))) {
                            slideIndex = idx;
                            applyStudioAll(true);
                        }
                        renderModal();
                    };
                    dbGetPhoto(ph.id).then(function (u) {
                        if (u) applyPhotoStyle(imgDiv, u, ph);
                    });

                    const bar = document.createElement('div');
                    bar.className = 'scs-thumb-bar';
                    const bPrev = document.createElement('button');
                    bPrev.textContent = '<';
                    bPrev.title = 'Move Left';
                    bPrev.onclick = function () {
                        if (idx <= 0) return;
                        flushGestureEdit();
                        const beforeSnap = snapshotCfg();
                        const t = regObj.photos[idx - 1];
                        regObj.photos[idx - 1] = regObj.photos[idx];
                        regObj.photos[idx] = t;
                        if (selPhotoIdx === idx) selPhotoIdx = idx - 1;
                        pushSnapshot(beforeSnap);
                        saveConfig();
                        renderModal();
                    };
                    const bNext = document.createElement('button');
                    bNext.textContent = '>';
                    bNext.title = 'Move Right';
                    bNext.onclick = function () {
                        if (idx >= regObj.photos.length - 1) return;
                        flushGestureEdit();
                        const beforeSnap = snapshotCfg();
                        const t = regObj.photos[idx + 1];
                        regObj.photos[idx + 1] = regObj.photos[idx];
                        regObj.photos[idx] = t;
                        if (selPhotoIdx === idx) selPhotoIdx = idx + 1;
                        pushSnapshot(beforeSnap);
                        saveConfig();
                        renderModal();
                    };
                    const bDel = document.createElement('button');
                    bDel.textContent = '\u00d7';
                    bDel.title = 'Delete';
                    bDel.onclick = function () {
                        flushGestureEdit();
                        const beforeSnap = snapshotCfg();
                        const removed = regObj.photos.splice(idx, 1)[0];
                        if (removed) dbDeletePhoto(removed.id);
                        if (selPhotoIdx >= regObj.photos.length) selPhotoIdx = regObj.photos.length - 1;
                        pushSnapshot(beforeSnap);
                        saveConfig();
                        renderModal();
                    };
                    bar.appendChild(bPrev);
                    bar.appendChild(bNext);
                    bar.appendChild(bDel);
                    card.appendChild(imgDiv);
                    card.appendChild(bar);
                    listEl.appendChild(card);
                });
            }

            // Inline crop / focal-area editor
            const cropMount = drawer.querySelector('#scs-crop-mount');
            if (cropMount && selPhotoIdx >= 0 && selPhotoIdx < regObj.photos.length) {
                const ph = regObj.photos[selPhotoIdx];
                const box = document.createElement('div');
                box.className = 'scs-crop-box';
                box.innerHTML = ''
                    + '<div class=""scs-row"" style=""justify-content:space-between"">'
                    + '  <span class=""scs-sec-title"">Crop / Focal Area (#' + (selPhotoIdx + 1) + ')</span>'
                    + '  <button type=""button"" class=""scs-btn"" id=""scs-crop-reset"">Reset Crop</button>'
                    + '</div>'
                    + '<div class=""scs-crop-frame"" id=""scs-crop-frame""><div class=""scs-crop-hint"" id=""scs-crop-hint"">Drag (' + Math.round(ph.posX) + '%, ' + Math.round(ph.posY) + '%)</div></div>'
                    + '<div class=""scs-row"">'
                    + '  <span style=""color:#b8b8c4"">Zoom: <b id=""scs-crop-zoom-val"">' + Math.round(ph.zoom) + '%</b></span>'
                    + '  <input type=""range"" min=""25"" max=""300"" id=""scs-crop-zoom"" value=""' + Math.round(ph.zoom) + '"" style=""flex:1;accent-color:var(--sc-accent,#a855f7)"">'
                    + '</div>';
                cropMount.appendChild(box);

                const frame = box.querySelector('#scs-crop-frame');
                const hint = box.querySelector('#scs-crop-hint');
                const zoomInput = box.querySelector('#scs-crop-zoom');
                const zoomVal = box.querySelector('#scs-crop-zoom-val');

                dbGetPhoto(ph.id).then(function (u) {
                    if (u) applyPhotoStyle(frame, u, ph);
                });

                let dragging = false;
                let startX = 0, startY = 0, origPosX = 50, origPosY = 50;
                let cropBeforeSnap = '';
                frame.addEventListener('mousedown', function (ev) {
                    flushGestureEdit();
                    cropBeforeSnap = snapshotCfg();
                    dragging = true;
                    startX = ev.clientX;
                    startY = ev.clientY;
                    origPosX = ph.posX;
                    origPosY = ph.posY;
                    ev.preventDefault();
                });
                const onMove = function (ev) {
                    if (!dragging) return;
                    const rect = frame.getBoundingClientRect();
                    const dx = ((ev.clientX - startX) / Math.max(1, rect.width)) * 100;
                    const dy = ((ev.clientY - startY) / Math.max(1, rect.height)) * 100;
                    ph.posX = Math.max(0, Math.min(100, origPosX - dx));
                    ph.posY = Math.max(0, Math.min(100, origPosY - dy));
                    frame.style.backgroundPosition = ph.posX.toFixed(1) + '% ' + ph.posY.toFixed(1) + '%';
                    hint.textContent = 'Drag (' + Math.round(ph.posX) + '%, ' + Math.round(ph.posY) + '%)';
                    saveConfig();
                };
                const onUp = function () {
                    if (!dragging) return;
                    dragging = false;
                    pushSnapshot(cropBeforeSnap);
                    cropBeforeSnap = '';
                };
                window.addEventListener('mousemove', onMove);
                window.addEventListener('mouseup', onUp);
                cleanupCropListeners = function () {
                    window.removeEventListener('mousemove', onMove);
                    window.removeEventListener('mouseup', onUp);
                };

                zoomInput.oninput = function (ev) {
                    beginGestureEdit('crop-zoom');
                    ph.zoom = Math.max(25, Math.min(300, Number(ev.target.value) || 100));
                    zoomVal.textContent = Math.round(ph.zoom) + '%';
                    frame.style.backgroundSize = ph.zoom.toFixed(0) + '% auto';
                    frame.style.backgroundRepeat = 'no-repeat';
                    saveConfig();
                    updateHistoryButtons();
                };
                zoomInput.onchange = function () { commitGestureEdit('crop-zoom'); };
                box.querySelector('#scs-crop-reset').onclick = function () {
                    flushGestureEdit();
                    const beforeSnap = snapshotCfg();
                    ph.posX = 50;
                    ph.posY = 50;
                    ph.zoom = 100;
                    pushSnapshot(beforeSnap);
                    saveConfig();
                    renderModal();
                };
            }
        }

        stampPanelModules();
        attachSidebarObserver();
        updateCanvasTransform();
        renderModal();
        renderTopbar();
        syncShields();
        syncSelectionOverlay();
    }

    window.__scOpenCustomStudio = openStudioModal;
    window.__scCloseCustomStudio = function () {
        if (activeDesignClose) activeDesignClose();
    };
    window.__scToggleCustomStudio = function () {
        if (activeDesignClose) activeDesignClose();
        else openStudioModal();
    };

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', function () { applyStudioAll(true); });
    } else {
        applyStudioAll(true);
    }
})();
";
    }
}
