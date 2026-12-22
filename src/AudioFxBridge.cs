namespace SoundCloudDesktop
{
    internal static class AudioFxBridge
    {
        public const string InitScript = @"
(() => {
  'use strict';
  if (window.__awAudioFxLoaded) return;
  if (!location.hostname || location.hostname.indexOf('soundcloud.com') === -1) return;
  window.__awAudioFxLoaded = true;

  const STORAGE_KEY = 'aw_audio_fx_v1';
  const BANDS = [32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];
  const BAND_LABELS = ['32', '64', '125', '250', '500', '1K', '2K', '4K', '8K', '16K'];

  const PRESETS = {
    flat:      { name: 'Flat',         gains: [0, 0, 0, 0, 0, 0, 0, 0, 0, 0],     bass: 0,  boost: 100 },
    bass:      { name: 'Bass Boost',   gains: [7, 6, 4, 2, 0, 0, 1, 2, 2, 2],     bass: 8,  boost: 115 },
    phonk:     { name: 'Phonk / Trap', gains: [8, 7, 5, 1, -1, 0, 2, 4, 5, 4],    bass: 10, boost: 125 },
    vocal:     { name: 'Vocal',        gains: [-2, -1, 0, 2, 4, 5, 4, 2, 1, 0],   bass: 0,  boost: 105 },
    club:      { name: 'Club',         gains: [4, 4, 3, 1, 0, 1, 3, 4, 4, 3],     bass: 5,  boost: 120 },
    night:     { name: 'Night',        gains: [-3, -2, 0, 1, 2, 2, 1, 0, -1, -2], bass: 0,  boost: 85  }
  };

  function defaultState() {
    return {
      enabled: true,
      preset: 'flat',
      gains: [0, 0, 0, 0, 0, 0, 0, 0, 0, 0],
      bassDb: 0,
      boostPct: 100,
      limiter: true,
      visualizer: true
    };
  }

  function loadState() {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      if (!raw) return defaultState();
      const parsed = JSON.parse(raw);
      const s = defaultState();
      if (typeof parsed.enabled === 'boolean') s.enabled = parsed.enabled;
      if (typeof parsed.preset === 'string' && PRESETS[parsed.preset]) s.preset = parsed.preset;
      else s.preset = 'custom';
      if (Array.isArray(parsed.gains) && parsed.gains.length === BANDS.length) {
        s.gains = parsed.gains.map(v => Math.max(-12, Math.min(12, Number(v) || 0)));
      }
      if (typeof parsed.bassDb === 'number') s.bassDb = Math.max(0, Math.min(15, parsed.bassDb));
      if (typeof parsed.boostPct === 'number') s.boostPct = Math.max(50, Math.min(300, Math.round(parsed.boostPct)));
      if (typeof parsed.limiter === 'boolean') s.limiter = parsed.limiter;
      if (typeof parsed.visualizer === 'boolean') s.visualizer = parsed.visualizer;
      return s;
    } catch (_) {
      return defaultState();
    }
  }

  let state = loadState();
  function saveState() {
    try { localStorage.setItem(STORAGE_KEY, JSON.stringify(state)); } catch (_) {}
  }

  // ---- Shared Web Audio Graph (own AudioContext + foreign AudioContext interception) ----
  let ctx = null;
  let preamp = null;
  let filters = [];
  let bassFilter = null;
  let limiterNode = null;
  let bypassGain = null;
  let analyser = null;
  let graphReady = false;
  let ownChain = null;
  const chains = new Set();
  const ctxChains = new WeakMap();
  const hookedMedia = new WeakSet();
  const boundMedia = new WeakSet();
  const activeMedia = new Set();

  const origAudioNodeConnect = (window.AudioNode && AudioNode.prototype.connect) ? AudioNode.prototype.connect : null;
  const origAudioNodeDisconnect = (window.AudioNode && AudioNode.prototype.disconnect) ? AudioNode.prototype.disconnect : null;

  function applyParamsToChain(chain) {
    if (!chain || !chain.ctx) return;
    if (chain.ctx.state === 'closed') {
      chains.delete(chain);
      return;
    }
    const now = chain.ctx.currentTime;
    const active = !!state.enabled;
    const gainVal = active ? (state.boostPct / 100) : 1.0;
    try {
      chain.preamp.gain.setTargetAtTime(gainVal, now, 0.015);
      for (let i = 0; i < chain.filters.length; i++) {
        chain.filters[i].gain.setTargetAtTime(active ? (state.gains[i] || 0) : 0, now, 0.015);
      }
      chain.bassFilter.gain.setTargetAtTime(active ? (state.bassDb || 0) : 0, now, 0.015);
      if (active && state.limiter) {
        chain.limiterNode.threshold.setTargetAtTime(-3, now, 0.015);
        chain.limiterNode.ratio.setTargetAtTime(12, now, 0.015);
      } else {
        chain.limiterNode.threshold.setTargetAtTime(0, now, 0.015);
        chain.limiterNode.ratio.setTargetAtTime(1, now, 0.015);
      }
    } catch (_) {}
  }

  function createFxChain(targetCtx) {
    if (!targetCtx) return null;
    if (ctxChains.has(targetCtx)) return ctxChains.get(targetCtx);
    try {
      const chPreamp = targetCtx.createGain();
      const chFilters = BANDS.map(freq => {
        const f = targetCtx.createBiquadFilter();
        f.type = 'peaking';
        f.frequency.value = freq;
        f.Q.value = 1.4;
        f.gain.value = 0;
        return f;
      });
      const chBass = targetCtx.createBiquadFilter();
      chBass.type = 'lowshelf';
      chBass.frequency.value = 85;
      chBass.gain.value = 0;

      const chLimiter = targetCtx.createDynamicsCompressor();
      chLimiter.threshold.value = -3;
      chLimiter.knee.value = 6;
      chLimiter.ratio.value = 12;
      chLimiter.attack.value = 0.003;
      chLimiter.release.value = 0.15;

      const chAnalyser = targetCtx.createAnalyser();
      chAnalyser.fftSize = 512;
      chAnalyser.smoothingTimeConstant = 0.72;

      const conn = origAudioNodeConnect || AudioNode.prototype.connect;
      let prev = chPreamp;
      for (const f of chFilters) {
        conn.call(prev, f);
        prev = f;
      }
      conn.call(prev, chBass);
      conn.call(chBass, chLimiter);
      conn.call(chLimiter, chAnalyser);
      conn.call(chAnalyser, targetCtx.destination);

      const chain = {
        ctx: targetCtx,
        preamp: chPreamp,
        filters: chFilters,
        bassFilter: chBass,
        limiterNode: chLimiter,
        analyser: chAnalyser
      };
      ctxChains.set(targetCtx, chain);
      chains.add(chain);
      applyParamsToChain(chain);
      return chain;
    } catch (_) {
      return null;
    }
  }

  if (origAudioNodeConnect) {
    AudioNode.prototype.connect = function (dest) {
      if (dest && window.AudioDestinationNode && dest instanceof AudioDestinationNode && dest.context && !dest.context.__awFxOwnCtx) {
        if (!(window.OfflineAudioContext && dest.context instanceof OfflineAudioContext)) {
          const chain = createFxChain(dest.context);
          if (chain && this !== chain.analyser && this !== chain.limiterNode && this !== chain.preamp) {
            const args = Array.prototype.slice.call(arguments);
            args[0] = chain.preamp;
            origAudioNodeConnect.apply(this, args);
            startVisualizerLoop();
            return dest;
          }
        }
      }
      return origAudioNodeConnect.apply(this, arguments);
    };
  }

  if (origAudioNodeDisconnect) {
    AudioNode.prototype.disconnect = function (dest) {
      if (dest && window.AudioDestinationNode && dest instanceof AudioDestinationNode && dest.context && ctxChains.has(dest.context)) {
        const chain = ctxChains.get(dest.context);
        if (chain && this !== chain.analyser) {
          const args = Array.prototype.slice.call(arguments);
          args[0] = chain.preamp;
          try { return origAudioNodeDisconnect.apply(this, args); } catch (_) {}
        }
      }
      return origAudioNodeDisconnect.apply(this, arguments);
    };
  }

  function ensureGraph() {
    if (graphReady && ownChain && ownChain.ctx && ownChain.ctx.state !== 'closed') return true;
    const AC = window.AudioContext || window.webkitAudioContext;
    if (!AC) return false;
    try {
      ctx = new AC();
      ctx.__awFxOwnCtx = true;
      ownChain = createFxChain(ctx);
      if (!ownChain) return false;
      preamp = ownChain.preamp;
      filters = ownChain.filters;
      bassFilter = ownChain.bassFilter;
      limiterNode = ownChain.limiterNode;
      bypassGain = ctx.createGain();
      bypassGain.gain.value = 1;
      analyser = ownChain.analyser;
      graphReady = true;
      applyParamsToChain(ownChain);
      return true;
    } catch (_) {
      return false;
    }
  }

  function resumeAllContexts() {
    chains.forEach(chain => {
      if (!chain || !chain.ctx) return;
      if (chain.ctx.state === 'closed') {
        chains.delete(chain);
        return;
      }
      if (chain.ctx.state === 'suspended') {
        chain.ctx.resume().catch(() => {});
      }
    });
  }

  function applyAudioParams() {
    scanExistingMedia();
    resumeAllContexts();
    chains.forEach(chain => applyParamsToChain(chain));
  }

  function isCorsSafeUrl(rawUrl) {
    if (!rawUrl || typeof rawUrl !== 'string') return false;
    if (rawUrl.indexOf('blob:') === 0 || rawUrl.indexOf('data:') === 0) return true;
    try {
      const u = new URL(rawUrl, location.href);
      const h = (u.hostname || '').toLowerCase();
      if (u.origin === location.origin || h === '127.0.0.1' || h === 'localhost') return true;
      if (h === 'sndcdn.com' || h.endsWith('.sndcdn.com') || h === 'soundcloud.com' || h.endsWith('.soundcloud.com')) return true;
    } catch (_) {}
    return false;
  }

  function ensureCorsForUrl(el, url) {
    if (!el || el.crossOrigin || el.__awCorsFailed) return;
    if (isCorsSafeUrl(url)) {
      try {
        el.crossOrigin = 'anonymous';
        el.__awAutoCors = true;
      } catch (_) {}
    }
  }

  function isWebAudioSafe(el) {
    if (!el) return false;
    if (el.srcObject) return true;
    const srcUrl = el.currentSrc || el.src || '';
    if (!srcUrl) return false;
    if (srcUrl.indexOf('blob:') === 0 || srcUrl.indexOf('data:') === 0) return true;
    if (el.id === 'aw-engine-audio' || !!el.crossOrigin) return true;
    try {
      const u = new URL(srcUrl, location.href);
      if (u.origin === location.origin || u.hostname === '127.0.0.1' || u.hostname === 'localhost') return true;
    } catch (_) {}
    return false;
  }

  function trackMediaElement(el) {
    if (!el) return;
    activeMedia.add(el);
    if (boundMedia.has(el)) return;
    boundMedia.add(el);
    try {
      el.addEventListener('playing', () => {
        hookMediaElement(el);
        resumeAllContexts();
        startVisualizerLoop();
      });
      el.addEventListener('loadedmetadata', () => {
        hookMediaElement(el);
      });
      el.addEventListener('pause', () => {
        if (!el.ended && !(isFinite(el.duration) && el.duration > 0 && el.currentTime >= el.duration - 0.5) && !window.__awPausingOthers && document.hasFocus()) {
          window.__awUserPaused = true;
        }
      });
      el.addEventListener('error', () => {
        if (el.__awAutoCors && !el.__awCorsFailed && !hookedMedia.has(el)) {
          const curSrc = el.currentSrc || el.src || '';
          if (curSrc && curSrc.indexOf('blob:') !== 0 && curSrc.indexOf('data:') !== 0) {
            el.__awCorsFailed = true;
            el.__awAutoCors = false;
            try {
              const wasPaused = el.paused;
              el.removeAttribute('crossorigin');
              el.crossOrigin = null;
              if (wasPaused) el.autoplay = false;
              el.load();
            } catch (_) {}
          }
        }
      });
    } catch (_) {}
  }

  function hookMediaElement(el) {
    if (!el) return;
    trackMediaElement(el);
    if (hookedMedia.has(el) || !isWebAudioSafe(el)) return;
    if (!ensureGraph()) return;
    try {
      const node = ctx.createMediaElementSource(el);
      const conn = origAudioNodeConnect || AudioNode.prototype.connect;
      conn.call(node, preamp);
      hookedMedia.add(el);
      applyParamsToChain(ownChain);
      if (ctx && ctx.state === 'suspended') ctx.resume().catch(() => {});
      el.addEventListener('play', () => {
        if (ctx && ctx.state === 'suspended') ctx.resume().catch(() => {});
        startVisualizerLoop();
      });
    } catch (_) {}
  }

  try {
    const srcDesc = Object.getOwnPropertyDescriptor(HTMLMediaElement.prototype, 'src');
    if (srcDesc && typeof srcDesc.set === 'function') {
      Object.defineProperty(HTMLMediaElement.prototype, 'src', {
        configurable: true,
        enumerable: srcDesc.enumerable,
        get: srcDesc.get,
        set: function (val) {
          trackMediaElement(this);
          ensureCorsForUrl(this, String(val || ''));
          return srcDesc.set.call(this, val);
        }
      });
    }
  } catch (_) {}

  try {
    const origSetAttr = Element.prototype.setAttribute;
    Element.prototype.setAttribute = function (name, val) {
      if (this instanceof HTMLMediaElement && String(name || '').toLowerCase() === 'src') {
        trackMediaElement(this);
        ensureCorsForUrl(this, String(val || ''));
      }
      return origSetAttr.apply(this, arguments);
    };
  } catch (_) {}

  try {
    const origCreateElement = document.createElement.bind(document);
    document.createElement = function (tag) {
      const el = origCreateElement.apply(document, arguments);
      const tn = String(tag || '').toLowerCase();
      if (tn === 'audio' || tn === 'video') trackMediaElement(el);
      return el;
    };
  } catch (_) {}

  try {
    if (typeof window.Audio === 'function' && !window.Audio.__awFxWrapped) {
      const OrigAudio = window.Audio;
      const WrappedAudio = function (url) {
        const inst = new OrigAudio();
        trackMediaElement(inst);
        if (arguments.length && url != null && String(url)) {
          ensureCorsForUrl(inst, String(url));
          inst.src = url;
        }
        return inst;
      };
      WrappedAudio.prototype = OrigAudio.prototype;
      WrappedAudio.__awFxWrapped = true;
      window.Audio = WrappedAudio;
    }
  } catch (_) {}

  window.__awSetAllVolume = function (vol, muted) {
    try {
      const v = Math.max(0, Math.min(1, Number(vol)));
      const m = !!muted;
      activeMedia.forEach(el => {
        if (!el) return;
        try {
          if (Number.isFinite(v)) el.volume = v;
          el.muted = m;
        } catch (_) {}
      });
      document.querySelectorAll('audio, video').forEach(el => {
        if (!el) return;
        try {
          if (Number.isFinite(v)) el.volume = v;
          el.muted = m;
        } catch (_) {}
      });
    } catch (_) {}
  };

  window.__awPauseAllExcept = function (keepEl) {
    window.__awPausingOthers = true;
    try {
      activeMedia.forEach(el => {
        if (el && el !== keepEl && !el.paused) {
          try { el.pause(); } catch (_) {}
        }
      });
      document.querySelectorAll('audio, video').forEach(el => {
        if (el && el !== keepEl && !el.paused) {
          try { el.pause(); } catch (_) {}
        }
      });
    } catch (_) {} finally {
      window.__awPausingOthers = false;
    }
  };

  const origPlay = HTMLMediaElement.prototype.play;
  HTMLMediaElement.prototype.play = function () {
    if (window.__awUserPaused && !document.hasFocus()) {
      return Promise.resolve();
    }
    window.__awUserPaused = false;
    window.__awPauseAllExcept(this);
    if (this && this.id !== 'aw-engine-audio' && window.__scEngineState && window.__scEngineState.active) {
      window.__scEngineState.active = false;
      window.__scEngineState.mode = 'idle';
      window.__scEngineState.playing = false;
    }
    hookMediaElement(this);
    resumeAllContexts();
    startVisualizerLoop();
    return origPlay.apply(this, arguments);
  };

  document.addEventListener('playing', e => {
    if (e && e.target instanceof HTMLMediaElement) {
      hookMediaElement(e.target);
    }
  }, true);

  function scanExistingMedia() {
    activeMedia.forEach(el => hookMediaElement(el));
    document.querySelectorAll('audio, video').forEach(el => hookMediaElement(el));
  }

  function getActiveFrequencyBins() {
    let bestBins = null;
    let bestMax = 0;
    chains.forEach(chain => {
      if (!chain || !chain.ctx || chain.ctx.state !== 'running' || !chain.analyser) return;
      try {
        const b = new Uint8Array(chain.analyser.frequencyBinCount);
        chain.analyser.getByteFrequencyData(b);
        let m = 0;
        for (let i = 0; i < b.length; i++) {
          if (b[i] > m) m = b[i];
        }
        if (m > bestMax || !bestBins) {
          bestMax = m;
          bestBins = b;
        }
      } catch (_) {}
    });
    if (bestBins) return bestBins;
    if (analyser) {
      try {
        const b = new Uint8Array(analyser.frequencyBinCount);
        analyser.getByteFrequencyData(b);
        return b;
      } catch (_) {}
    }
    return null;
  }

  // ---- Sleep Timer ----
  let sleepEndAt = 0;
  let sleepInterval = 0;
  let sleepFading = false;

  function formatRemaining(ms) {
    const total = Math.max(0, Math.ceil(ms / 1000));
    const m = Math.floor(total / 60);
    const s = total % 60;
    return String(m).padStart(2, '0') + ':' + String(s).padStart(2, '0');
  }

  function pausePlayback() {
    window.__awUserPaused = true;
    let pausedAny = false;
    activeMedia.forEach(el => {
      try {
        if (!el.paused) { el.pause(); pausedAny = true; }
      } catch (_) {}
    });
    document.querySelectorAll('audio, video').forEach(el => {
      try {
        if (!el.paused) { el.pause(); pausedAny = true; }
      } catch (_) {}
    });
    const btn = document.querySelector('.playControl.playing, button.playControls__play.playing');
    if (btn && !pausedAny) btn.click();
    else if (btn) {
      // ensure SoundCloud UI state reflects pause
      setTimeout(() => {
        const stillPlaying = document.querySelector('.playControl.playing, button.playControls__play.playing');
        if (stillPlaying) stillPlaying.click();
      }, 80);
    }
  }

  function triggerSleepFinish() {
    if (sleepFading) return;
    sleepFading = true;
    clearSleepTimer(false);
    chains.forEach(chain => {
      if (!chain || !chain.ctx || chain.ctx.state === 'closed' || !chain.preamp) return;
      try {
        const now = chain.ctx.currentTime;
        chain.preamp.gain.cancelScheduledValues(now);
        chain.preamp.gain.setValueAtTime(chain.preamp.gain.value, now);
        chain.preamp.gain.linearRampToValueAtTime(0.01, now + 2.8);
      } catch (_) {}
    });
    showToast('Sleep Timer: затухание и пауза...');
    setTimeout(() => {
      pausePlayback();
      sleepFading = false;
      applyAudioParams();
      updateTimerUi();
    }, 3000);
  }

  function setSleepMinutes(mins) {
    if (!mins || mins <= 0) {
      clearSleepTimer(true);
      return;
    }
    sleepEndAt = Date.now() + mins * 60 * 1000;
    if (!sleepInterval) {
      sleepInterval = setInterval(() => {
        if (!sleepEndAt) return;
        const left = sleepEndAt - Date.now();
        if (left <= 0) {
          triggerSleepFinish();
        } else {
          updateTimerUi();
        }
      }, 500);
    }
    updateTimerUi();
    showToast('Таймер сна: ' + mins + ' мин');
  }

  function clearSleepTimer(announce) {
    sleepEndAt = 0;
    if (sleepInterval) {
      clearInterval(sleepInterval);
      sleepInterval = 0;
    }
    updateTimerUi();
    if (announce) showToast('Таймер сна выключен');
  }

  // ---- Like helper for Global Hotkeys ----
  window.__awToggleLike = function () {
    const btn =
      document.querySelector('.playbackSoundBadge__like') ||
      document.querySelector('.playControls button[aria-label*=""Like""], .playControls button[title*=""Like""]');
    if (btn) {
      btn.click();
      const liked = btn.classList.contains('sc-button-selected') || btn.getAttribute('aria-pressed') === 'true';
      showToast(liked ? 'Убрано из лайков' : 'Добавлено в лайки ♥');
    }
  };

  // ---- Accent Color Helper ----
  function getAccentColor() {
    try {
      const cs = getComputedStyle(document.documentElement);
      const ac = cs.getPropertyValue('--sc-accent') || cs.getPropertyValue('--tb-accent');
      if (ac && ac.trim()) return ac.trim();
    } catch (_) {}
    return '#ff5500';
  }

  function parseAccentRgb(raw) {
    const s = String(raw || '').trim();
    const hex = s.match(/^#([0-9a-f]{3}|[0-9a-f]{6})$/i);
    if (hex) {
      let h = hex[1];
      if (h.length === 3) h = h[0] + h[0] + h[1] + h[1] + h[2] + h[2];
      return [
        parseInt(h.slice(0, 2), 16),
        parseInt(h.slice(2, 4), 16),
        parseInt(h.slice(4, 6), 16)
      ];
    }
    const rgb = s.match(/rgba?\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)/i);
    if (rgb) return [Number(rgb[1]), Number(rgb[2]), Number(rgb[3])];
    return [255, 85, 0];
  }

  function sampleLogSpectrum(bins, count) {
    const out = new Array(count);
    if (!bins || !bins.length) {
      for (let i = 0; i < count; i++) out[i] = 0;
      return out;
    }
    const minBin = 1;
    const maxBin = Math.max(minBin + 1, Math.floor(bins.length * 0.82));
    const logMin = Math.log(minBin);
    const logMax = Math.log(maxBin);
    for (let i = 0; i < count; i++) {
      const f0 = Math.exp(logMin + (i / count) * (logMax - logMin));
      const f1 = Math.exp(logMin + ((i + 1) / count) * (logMax - logMin));
      const b0 = Math.max(0, Math.min(bins.length - 1, Math.floor(f0)));
      const b1 = Math.max(b0, Math.min(bins.length - 1, Math.ceil(f1)));
      let sum = 0;
      let peak = 0;
      const n = b1 - b0 + 1;
      for (let j = b0; j <= b1; j++) {
        const v = bins[j];
        sum += v;
        if (v > peak) peak = v;
      }
      out[i] = (sum / n * 0.6 + peak * 0.4) / 255;
    }
    return out;
  }

  // ---- Live Spectrum Visualizer (Fluent Dark Meter) ----
  let visCanvas = null;
  let visCtx = null;
  let visRaf = 0;
  let visLastW = 0;
  let visLastDpr = 0;
  const VIS_BARS = 56;
  const visLevels = new Float32Array(VIS_BARS);
  const visPeaks = new Float32Array(VIS_BARS);
  const visPeakVel = new Float32Array(VIS_BARS);

  function ensureVisualizer() {
    if (visCanvas) return;
    visCanvas = document.createElement('canvas');
    visCanvas.id = 'aw-visualizer';
    visCanvas.style.cssText = [
      'position:fixed',
      'left:0',
      'right:0',
      'bottom:48px',
      'width:100%',
      'height:36px',
      'pointer-events:none',
      'z-index:890',
      'opacity:0.95',
      'transition:opacity .2s ease'
    ].join(';');
    document.documentElement.appendChild(visCanvas);
    visCtx = visCanvas.getContext('2d');
    window.addEventListener('resize', resizeVisualizer);
    resizeVisualizer();
  }

  function resizeVisualizer() {
    if (!visCanvas) return;
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    const w = Math.max(320, window.innerWidth);
    const h = 36;
    visLastW = w;
    visLastDpr = dpr;
    visCanvas.width = Math.floor(w * dpr);
    visCanvas.height = Math.floor(h * dpr);
    if (visCtx) visCtx.setTransform(dpr, 0, 0, dpr, 0, 0);
  }

  function anyPlaying() {
    for (const el of activeMedia) {
      if (!el.paused && !el.ended) return true;
    }
    return !!document.querySelector('.playControl.playing, button.playControls__play.playing');
  }

  function drawVisualizer() {
    visRaf = 0;
    if (!visCanvas || !visCtx) return;
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    const w = Math.max(320, window.innerWidth);
    const h = 36;
    if (w !== visLastW || dpr !== visLastDpr) {
      resizeVisualizer();
    }
    visCtx.setTransform(dpr, 0, 0, dpr, 0, 0);
    visCtx.clearRect(0, 0, w, h);

    if (!state.visualizer) {
      visCanvas.style.opacity = '0';
      return;
    }
    visCanvas.style.opacity = '0.95';

    const playing = anyPlaying();
    const bins = playing ? getActiveFrequencyBins() : null;
    const sampled = (bins && playing) ? sampleLogSpectrum(bins, VIS_BARS) : null;

    let maxActivity = 0;
    for (let i = 0; i < VIS_BARS; i++) {
      const target = sampled ? sampled[i] : 0;
      const next = visLevels[i] * 0.72 + target * 0.28;
      visLevels[i] = next < 0.002 ? 0 : next;

      if (visLevels[i] >= visPeaks[i]) {
        visPeaks[i] = visLevels[i];
        visPeakVel[i] = 0;
      } else {
        visPeakVel[i] += 0.0014;
        const nextPeak = visPeaks[i] - visPeakVel[i];
        visPeaks[i] = nextPeak > visLevels[i] ? nextPeak : visLevels[i];
        if (visPeaks[i] < 0.002) {
          visPeaks[i] = 0;
          visPeakVel[i] = 0;
        }
      }
      if (visLevels[i] > maxActivity) maxActivity = visLevels[i];
      if (visPeaks[i] > maxActivity) maxActivity = visPeaks[i];
    }

    const rgb = parseAccentRgb(getAccentColor());
    const gap = 3;
    const totalW = Math.min(w - 24, 760);
    const barW = Math.max(2, Math.floor((totalW - gap * (VIS_BARS - 1)) / VIS_BARS));
    const actualW = barW * VIS_BARS + gap * (VIS_BARS - 1);
    const startX = Math.round((w - actualW) * 0.5);
    const baseY = h - 1;
    const usableH = h - 6;

    // Subtle 1px Fluent baseline
    visCtx.fillStyle = 'rgba(255,255,255,0.08)';
    visCtx.fillRect(startX, baseY, actualW, 1);

    const grad = visCtx.createLinearGradient(0, baseY, 0, 2);
    grad.addColorStop(0, 'rgba(' + rgb[0] + ',' + rgb[1] + ',' + rgb[2] + ',0.45)');
    grad.addColorStop(1, 'rgba(' + rgb[0] + ',' + rgb[1] + ',' + rgb[2] + ',0.95)');

    for (let i = 0; i < VIS_BARS; i++) {
      const lv = visLevels[i];
      const bh = Math.max(2, Math.round(lv * usableH));
      const x = startX + i * (barW + gap);
      const y = baseY - bh;

      visCtx.fillStyle = lv > 0.005 ? grad : 'rgba(' + rgb[0] + ',' + rgb[1] + ',' + rgb[2] + ',0.28)';
      if (visCtx.roundRect) {
        visCtx.beginPath();
        visCtx.roundRect(x, y, barW, bh, [2, 2, 0, 0]);
        visCtx.fill();
      } else {
        visCtx.fillRect(x, y, barW, bh);
      }

      if (visPeaks[i] > 0.04) {
        const peakY = Math.max(0, baseY - Math.round(visPeaks[i] * usableH) - 3);
        visCtx.fillStyle = 'rgba(255,255,255,0.75)';
        visCtx.fillRect(x, peakY, barW, 2);
      }
    }

    if (playing || maxActivity > 0.002) {
      visRaf = requestAnimationFrame(drawVisualizer);
    }
  }

  function startVisualizerLoop() {
    ensureVisualizer();
    if (!visRaf && state.visualizer) {
      visRaf = requestAnimationFrame(drawVisualizer);
    }
  }

  // ---- Toast ----
  let toastEl = null;
  let toastTimer = 0;
  function showToast(msg) {
    return;
    if (!toastEl) {
      toastEl = document.createElement('div');
      toastEl.id = 'aw-fx-toast';
      toastEl.style.cssText = [
        'position:fixed',
        'bottom:96px',
        'right:18px',
        'padding:8px 14px',
        'border-radius:10px',
        'background:rgba(16,16,24,.94)',
        'color:#f4f4fa',
        'border:1px solid rgba(168,85,247,.5)',
        'font:600 12px/1.3 ""Segoe UI"",system-ui,sans-serif',
        'box-shadow:0 8px 24px rgba(0,0,0,.45)',
        'z-index:2147483647',
        'pointer-events:none',
        'opacity:0',
        'transform:translateY(6px)',
        'transition:opacity .18s,transform .18s'
      ].join(';');
      document.documentElement.appendChild(toastEl);
    }
    toastEl.textContent = msg;
    toastEl.style.borderColor = getAccentColor();
    toastEl.style.opacity = '1';
    toastEl.style.transform = 'translateY(0)';
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => {
      if (toastEl) {
        toastEl.style.opacity = '0';
        toastEl.style.transform = 'translateY(6px)';
      }
    }, 1800);
  }

  // ---- Audio Studio UI (Pill + Drawer) ----
  let pillBtn = null;
  let drawerEl = null;
  let drawerOpen = false;
  let sliderEls = [];
  let valLabelEls = [];
  let boostSlider = null;
  let boostLabel = null;
  let bassSlider = null;
  let bassLabel = null;
  let masterBtn = null;
  let limiterBtn = null;
  let visBtn = null;
  let clutchBtn = null;
  let timerBadge = null;

  // ---- Clutch Mode (Ctrl+Alt+C -> smooth 12% ducking) ----
  let clutchActive = false;
  let clutchSavedVol = 0.85;
  let clutchRampTimer = 0;

  function getCurrentPlayerVol() {
    try {
      if (window.__scSmartEngine && typeof window.__scSmartEngine.getVolume === 'function') {
        const v = Number(window.__scSmartEngine.getVolume());
        if (Number.isFinite(v)) return Math.max(0, Math.min(1, v));
      }
      for (const el of activeMedia) {
        if (el && !el.paused && Number.isFinite(el.volume)) return el.volume;
      }
      const dom = document.querySelector('audio, video');
      if (dom && Number.isFinite(dom.volume)) return dom.volume;
    } catch (_) {}
    return 0.85;
  }

  function applyRampedVol(val) {
    const v = Math.max(0, Math.min(1, Number(val)));
    try {
      if (window.__scSmartEngine && typeof window.__scSmartEngine.setVolume === 'function') {
        window.__scSmartEngine.setVolume(v);
      }
      if (typeof window.__awSetAllVolume === 'function') {
        window.__awSetAllVolume(v, false);
      }
    } catch (_) {}
  }

  window.__awToggleClutch = function () {
    if (clutchRampTimer) {
      clearInterval(clutchRampTimer);
      clutchRampTimer = 0;
    }
    const startVol = getCurrentPlayerVol();
    if (!clutchActive) {
      clutchSavedVol = startVol > 0.16 ? startVol : 0.85;
      clutchActive = true;
    } else {
      clutchActive = false;
    }
    const targetVol = clutchActive ? 0.12 : clutchSavedVol;
    let step = 0;
    const steps = 8;
    clutchRampTimer = setInterval(() => {
      step++;
      const t = step / steps;
      const v = startVol + (targetVol - startVol) * t;
      applyRampedVol(v);
      if (step >= steps) {
        clearInterval(clutchRampTimer);
        clutchRampTimer = 0;
        applyRampedVol(targetVol);
      }
    }, 30);
    updateUiFromState();
    showToast(clutchActive
      ? 'Clutch Mode: ON (12%)'
      : 'Clutch Mode: OFF (' + Math.round(targetVol * 100) + '%)');
  };
  let presetBtns = {};

  function injectStyles() {
    if (document.getElementById('aw-fx-style')) return;
    const st = document.createElement('style');
    st.id = 'aw-fx-style';
    st.textContent = `
      #aw-fx-pill{
        display:none!important;
      }
      #aw-fx-pill:hover{background:rgba(255,255,255,.08);}
      #aw-fx-drawer{
        position:fixed;right:14px;bottom:94px;top:auto;max-height:calc(100vh - 160px);width:430px;max-width:calc(100vw - 28px);
        z-index:2147483646;overflow-y:auto;
        background:#2c2c2c;
        border:1px solid rgba(255,255,255,.08);border-radius:8px;padding:14px 16px;
        color:#f3f3f3;font:12px/1.35 ""Segoe UI Variable Text"",""Segoe UI"",system-ui,sans-serif;
        box-shadow:0 8px 32px rgba(0,0,0,.45);
        display:none;
      }
      #aw-fx-drawer.open{display:block;}
      .aw-fx-hd{display:flex;align-items:center;justify-content:space-between;margin-bottom:10px;gap:8px;}
      .aw-fx-title{font-weight:600;font-size:13.5px;letter-spacing:0;}
      .aw-fx-btn{
        padding:5px 10px;border-radius:5px;border:1px solid rgba(255,255,255,.08);
        background:rgba(255,255,255,.05);color:#f3f3f3;font:500 11.5px/1 ""Segoe UI Variable Text"",""Segoe UI"",system-ui,sans-serif;
        cursor:pointer;transition:background .12s,border-color .12s;
      }
      .aw-fx-btn:hover{background:rgba(255,255,255,.08);}
      .aw-fx-btn:active{background:rgba(255,255,255,.03);}
      .aw-fx-btn.act{background:var(--sc-accent,#a855f7);color:#ffffff;border-color:transparent;font-weight:600;}
      .aw-fx-presets{display:flex;flex-wrap:wrap;gap:6px;margin-bottom:12px;}
      .aw-fx-eq{
        display:grid;grid-template-columns:repeat(10,1fr);gap:4px;
        padding:10px 6px;border-radius:6px;background:rgba(255,255,255,.04);
        border:1px solid rgba(255,255,255,.06);margin-bottom:12px;
      }
      .aw-eq-col{display:flex;flex-direction:column;align-items:center;gap:5px;}
      .aw-eq-val{font-size:10px;color:#b8b8c0;font-variant-numeric:tabular-nums;}
      .aw-eq-lbl{font-size:10px;color:#9a9aa2;font-weight:500;}
      .aw-eq-wrap{height:96px;display:flex;align-items:center;justify-content:center;}
      .aw-eq-range{
        writing-mode:vertical-lr;direction:rtl;
        width:18px;height:88px;accent-color:var(--sc-accent,#a855f7);cursor:pointer;
      }
      .aw-fx-row{display:flex;align-items:center;justify-content:space-between;gap:10px;margin-bottom:9px;}
      .aw-fx-row label{font-weight:500;color:#d6d6dc;min-width:118px;font-size:11.5px;}
      .aw-fx-row input[type=range]{flex:1;accent-color:var(--sc-accent,#a855f7);cursor:pointer;}
      .aw-fx-num{min-width:48px;text-align:right;font-weight:600;font-variant-numeric:tabular-nums;}
      .aw-fx-toggles{display:flex;flex-wrap:wrap;gap:6px;margin-bottom:10px;}
      .aw-fx-sleep{padding-top:9px;border-top:1px solid rgba(255,255,255,.08);display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:6px;}
      .aw-fx-sleep-btns{display:flex;gap:5px;flex-wrap:wrap;}
    `;
    document.documentElement.appendChild(st);
  }

  function updateUiFromState() {
    if (!drawerEl) return;
    if (masterBtn) {
      masterBtn.textContent = state.enabled ? 'FX: ON' : 'FX: OFF';
      masterBtn.classList.toggle('act', !!state.enabled);
    }
    if (limiterBtn) limiterBtn.classList.toggle('act', !!state.limiter);
    if (visBtn) visBtn.classList.toggle('act', !!state.visualizer);
    if (clutchBtn) clutchBtn.classList.toggle('act', !!clutchActive);
    Object.keys(presetBtns).forEach(k => {
      presetBtns[k].classList.toggle('act', state.preset === k);
    });
    for (let i = 0; i < BANDS.length; i++) {
      if (sliderEls[i]) sliderEls[i].value = String(state.gains[i]);
      if (valLabelEls[i]) {
        const g = state.gains[i];
        valLabelEls[i].textContent = (g > 0 ? '+' : '') + g;
      }
    }
    if (boostSlider) boostSlider.value = String(state.boostPct);
    if (boostLabel) boostLabel.textContent = state.boostPct + '%';
    if (bassSlider) bassSlider.value = String(state.bassDb);
    if (bassLabel) bassLabel.textContent = '+' + state.bassDb + ' dB';
    updateTimerUi();
  }

  function updateTimerUi() {
    const active = sleepEndAt > 0 && sleepEndAt > Date.now();
    const txt = active ? formatRemaining(sleepEndAt - Date.now()) : '';
    if (pillBtn) {
      pillBtn.textContent = active ? ('FX · ' + txt) : (state.enabled ? 'FX' : 'FX (Off)');
    }
    if (timerBadge) {
      timerBadge.textContent = active ? ('Осталось: ' + txt) : 'Сон: выкл';
    }
  }

  function buildUi() {
    if (pillBtn) return;
    injectStyles();

    pillBtn = document.createElement('button');
    pillBtn.id = 'aw-fx-pill';
    pillBtn.title = 'Audio Studio (Ctrl+E): 10-band EQ, Bass Boost, Booster 300%, Visualizer, Sleep Timer';
    pillBtn.textContent = state.enabled ? 'FX' : 'FX (Off)';
    pillBtn.onclick = () => window.__awToggleAudioFx();
    document.documentElement.appendChild(pillBtn);

    drawerEl = document.createElement('div');
    drawerEl.id = 'aw-fx-drawer';

    const hd = document.createElement('div');
    hd.className = 'aw-fx-hd';
    const title = document.createElement('div');
    title.className = 'aw-fx-title';
    title.textContent = 'Audio Studio · EQ & Booster';

    const hdBtns = document.createElement('div');
    hdBtns.style.cssText = 'display:flex;gap:6px;align-items:center;';
    masterBtn = document.createElement('button');
    masterBtn.className = 'aw-fx-btn';
    masterBtn.onclick = () => {
      state.enabled = !state.enabled;
      saveState();
      applyAudioParams();
      updateUiFromState();
    };
    const closeBtn = document.createElement('button');
    closeBtn.className = 'aw-fx-btn';
    closeBtn.textContent = '×';
    closeBtn.onclick = () => window.__awToggleAudioFx(false);
    hdBtns.appendChild(masterBtn);
    hdBtns.appendChild(closeBtn);
    hd.appendChild(title);
    hd.appendChild(hdBtns);
    drawerEl.appendChild(hd);

    const presetsRow = document.createElement('div');
    presetsRow.className = 'aw-fx-presets';
    Object.keys(PRESETS).forEach(key => {
      const b = document.createElement('button');
      b.className = 'aw-fx-btn';
      b.textContent = PRESETS[key].name;
      b.onclick = () => {
        const p = PRESETS[key];
        state.preset = key;
        state.gains = p.gains.slice();
        state.bassDb = p.bass;
        state.boostPct = p.boost;
        state.enabled = true;
        saveState();
        applyAudioParams();
        updateUiFromState();
      };
      presetBtns[key] = b;
      presetsRow.appendChild(b);
    });
    drawerEl.appendChild(presetsRow);

    const eqGrid = document.createElement('div');
    eqGrid.className = 'aw-fx-eq';
    sliderEls = [];
    valLabelEls = [];
    for (let i = 0; i < BANDS.length; i++) {
      const col = document.createElement('div');
      col.className = 'aw-eq-col';

      const val = document.createElement('div');
      val.className = 'aw-eq-val';

      const wrap = document.createElement('div');
      wrap.className = 'aw-eq-wrap';
      const rng = document.createElement('input');
      rng.type = 'range';
      rng.className = 'aw-eq-range';
      rng.min = '-12';
      rng.max = '12';
      rng.step = '1';
      rng.oninput = () => {
        state.gains[i] = Number(rng.value) || 0;
        state.preset = 'custom';
        saveState();
        applyAudioParams();
        updateUiFromState();
      };
      wrap.appendChild(rng);

      const lbl = document.createElement('div');
      lbl.className = 'aw-eq-lbl';
      lbl.textContent = BAND_LABELS[i];

      col.appendChild(val);
      col.appendChild(wrap);
      col.appendChild(lbl);
      eqGrid.appendChild(col);
      sliderEls.push(rng);
      valLabelEls.push(val);
    }
    drawerEl.appendChild(eqGrid);

    const boostRow = document.createElement('div');
    boostRow.className = 'aw-fx-row';
    const boostLblTitle = document.createElement('label');
    boostLblTitle.textContent = 'Громкость (Booster)';
    boostSlider = document.createElement('input');
    boostSlider.type = 'range';
    boostSlider.min = '50';
    boostSlider.max = '300';
    boostSlider.step = '5';
    boostSlider.oninput = () => {
      state.boostPct = Number(boostSlider.value) || 100;
      state.preset = 'custom';
      saveState();
      applyAudioParams();
      updateUiFromState();
    };
    boostLabel = document.createElement('span');
    boostLabel.className = 'aw-fx-num';
    boostRow.appendChild(boostLblTitle);
    boostRow.appendChild(boostSlider);
    boostRow.appendChild(boostLabel);
    drawerEl.appendChild(boostRow);

    const bassRow = document.createElement('div');
    bassRow.className = 'aw-fx-row';
    const bassLblTitle = document.createElement('label');
    bassLblTitle.textContent = 'Bass Boost (85 Hz)';
    bassSlider = document.createElement('input');
    bassSlider.type = 'range';
    bassSlider.min = '0';
    bassSlider.max = '15';
    bassSlider.step = '1';
    bassSlider.oninput = () => {
      state.bassDb = Number(bassSlider.value) || 0;
      state.preset = 'custom';
      saveState();
      applyAudioParams();
      updateUiFromState();
    };
    bassLabel = document.createElement('span');
    bassLabel.className = 'aw-fx-num';
    bassRow.appendChild(bassLblTitle);
    bassRow.appendChild(bassSlider);
    bassRow.appendChild(bassLabel);
    drawerEl.appendChild(bassRow);

    const toggles = document.createElement('div');
    toggles.className = 'aw-fx-toggles';
    limiterBtn = document.createElement('button');
    limiterBtn.className = 'aw-fx-btn';
    limiterBtn.textContent = 'Лимитер (без хрипа)';
    limiterBtn.onclick = () => {
      state.limiter = !state.limiter;
      saveState();
      applyAudioParams();
      updateUiFromState();
    };
    visBtn = document.createElement('button');
    visBtn.className = 'aw-fx-btn';
    visBtn.textContent = 'Визуализатор спектра';
    visBtn.onclick = () => {
      state.visualizer = !state.visualizer;
      saveState();
      updateUiFromState();
      if (state.visualizer) startVisualizerLoop();
      else if (visCanvas) visCanvas.style.opacity = '0';
    };
    clutchBtn = document.createElement('button');
    clutchBtn.className = 'aw-fx-btn';
    clutchBtn.textContent = 'Clutch 12%';
    clutchBtn.title = 'Приглушить музыку для шагов (Ctrl+Alt+C)';
    clutchBtn.onclick = () => {
      if (window.__awToggleClutch) window.__awToggleClutch();
    };
    toggles.appendChild(limiterBtn);
    toggles.appendChild(visBtn);
    toggles.appendChild(clutchBtn);
    drawerEl.appendChild(toggles);

    const sleepRow = document.createElement('div');
    sleepRow.className = 'aw-fx-sleep';
    timerBadge = document.createElement('span');
    timerBadge.style.cssText = 'font-weight:700;color:#d6d6e6;font-size:11.5px;';
    const sleepBtns = document.createElement('div');
    sleepBtns.className = 'aw-fx-sleep-btns';
    [15, 30, 45, 60].forEach(m => {
      const sb = document.createElement('button');
      sb.className = 'aw-fx-btn';
      sb.textContent = m + 'м';
      sb.onclick = () => setSleepMinutes(m);
      sleepBtns.appendChild(sb);
    });
    const offBtn = document.createElement('button');
    offBtn.className = 'aw-fx-btn';
    offBtn.textContent = 'Выкл';
    offBtn.onclick = () => clearSleepTimer(true);
    sleepBtns.appendChild(offBtn);

    sleepRow.appendChild(timerBadge);
    sleepRow.appendChild(sleepBtns);
    drawerEl.appendChild(sleepRow);

    document.documentElement.appendChild(drawerEl);
    updateUiFromState();
  }

  const fftReadBufs = new WeakMap();
  window.__awGetFftData = function () {
    const playing = anyPlaying();
    if (playing && !chains.size) {
      ensureGraph();
      scanExistingMedia();
    }
    let bestAnalyser = null;
    let bestCtx = null;
    let bestBins = null;
    let bestMax = 0;
    chains.forEach(chain => {
      if (!chain || !chain.ctx || chain.ctx.state !== 'running' || !chain.analyser) return;
      try {
        const len = chain.analyser.frequencyBinCount;
        let b = fftReadBufs.get(chain.analyser);
        if (!b || b.length !== len) {
          b = new Uint8Array(len);
          fftReadBufs.set(chain.analyser, b);
        }
        chain.analyser.getByteFrequencyData(b);
        let m = 0;
        for (let i = 0; i < len; i++) {
          if (b[i] > m) m = b[i];
        }
        if (m > bestMax || !bestBins) {
          bestMax = m;
          bestBins = b;
          bestAnalyser = chain.analyser;
          bestCtx = chain.ctx;
        }
      } catch (_) {}
    });
    if (!bestBins && analyser) {
      try {
        const len = analyser.frequencyBinCount;
        let b = fftReadBufs.get(analyser);
        if (!b || b.length !== len) {
          b = new Uint8Array(len);
          fftReadBufs.set(analyser, b);
        }
        analyser.getByteFrequencyData(b);
        let m = 0;
        for (let i = 0; i < len; i++) {
          if (b[i] > m) m = b[i];
        }
        bestMax = m;
        bestBins = b;
        bestAnalyser = analyser;
        bestCtx = ctx;
      } catch (_) {}
    }
    if (!bestBins || !bestAnalyser) return null;
    return {
      bins: bestBins,
      sampleRate: (bestCtx && bestCtx.sampleRate) ? bestCtx.sampleRate : 48000,
      fftSize: bestAnalyser.fftSize || 512,
      playing: playing,
      peak: bestMax
    };
  };

  window.__awGetSpectrum = function (barCount) {
    const count = Math.max(8, Math.min(64, Number(barCount) || 48));
    if (!state.visualizer) return [];
    if (anyPlaying() && !chains.size) {
      ensureGraph();
      scanExistingMedia();
    }
    const bins = getActiveFrequencyBins();
    if (!bins) return null;
    try {
      const out = sampleLogSpectrum(bins, count);
      let max = 0;
      for (let i = 0; i < count; i++) {
        if (out[i] > max) max = out[i];
      }
      return max > 0.01 ? out : null;
    } catch (_) {
      return null;
    }
  };

  window.__awToggleAudioFx = function (force) {
    buildUi();
    ensureGraph();
    scanExistingMedia();
    resumeAllContexts();
    drawerOpen = typeof force === 'boolean' ? force : !drawerOpen;
    if (drawerEl) drawerEl.classList.toggle('open', drawerOpen);
    updateUiFromState();
  };

  window.addEventListener('keydown', e => {
    if ((e.ctrlKey || e.metaKey) && !e.altKey && !e.shiftKey && String(e.key || '').toLowerCase() === 'e') {
      e.preventDefault();
      window.__awToggleAudioFx();
    } else if (e.key === 'Escape' && drawerOpen) {
      window.__awToggleAudioFx(false);
    }
  }, true);

  function init() {
    buildUi();
    ensureVisualizer();
    scanExistingMedia();
    startVisualizerLoop();
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', init, { once: true });
  } else {
    init();
  }
  setInterval(scanExistingMedia, 2500);
})();

";
    }
}