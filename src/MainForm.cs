using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SoundCloudDesktop
{
    internal sealed class MainForm : Form
    {
        private readonly AppSettings _settings;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        private readonly Icon _appIcon;
        private readonly ToolTip _toolTip = new ToolTip();
        private readonly List<ToolStripMenuItem> _themeMenuItems = new List<ToolStripMenuItem>();

        private ThemeDefinition _activeTheme;

        private WebView2 _webView;
        private CoreWebView2Environment _env;
        private CoreWebView2Controller _controller;

        private Panel _toolbar;
        private FlowLayoutPanel _leftGroup;
        private FlowLayoutPanel _rightGroup;
        private WaveBrandControl _brandMark;
        private Panel _sepLeft;
        private Panel _sepRight;
        private Panel _sepWinControls;
        private PillToolbarButton _btnBack;
        private PillToolbarButton _btnForward;
        private PillToolbarButton _btnReload;
        private PillToolbarButton _btnHome;
        private PillToolbarButton _btnLikes;
        private PillToolbarButton _btnLibrary;
        private PillToolbarButton _btnUpload;
        private PillToolbarButton _btnWave;
        private Label _lblNowPlaying;
        private PillToolbarButton _btnPrev;
        private PillToolbarButton _btnPlayPause;
        private PillToolbarButton _btnNext;
        private PillToolbarButton _btnFx;
        private PillToolbarButton _btnLyrics;
        private PillToolbarButton _btnTheme;
        private PillToolbarButton _btnTopMost;
        private PillToolbarButton _btnSettings;
        private PillToolbarButton _btnDesign;
        private PillToolbarButton _btnEdit;
        private PillToolbarButton _btnWinMin;
        private PillToolbarButton _btnWinMax;
        private PillToolbarButton _btnWinClose;
        private PillToolbarButton[] _toolbarButtons;
        private List<ToolbarItemDef> _customizableToolbarItems;
        private string[] _defaultToolbarOrder;
        private Form _toolbarEditDialog;
        private bool _toolbarEditMode;
        private Dictionary<PillToolbarButton, string> _savedToolbarTooltips = new Dictionary<PillToolbarButton, string>();
        private readonly Dictionary<PillToolbarButton, int> _baseButtonWidths = new Dictionary<PillToolbarButton, int>();

        private sealed class ToolbarItemDef
        {
            public readonly string Key;
            public readonly string Label;
            public readonly PillToolbarButton Button;
            public readonly bool IsLeft;

            public ToolbarItemDef(string key, string label, PillToolbarButton button, bool isLeft)
            {
                Key = key;
                Label = label;
                Button = button;
                IsLeft = isLeft;
            }

            public override string ToString()
            {
                return Label;
            }
        }

        private ContextMenuStrip _themeMenu;
        private ToolStripMenuItem _miThemeClearBg;
        private ToolStripMenuItem _miThemeDim;
        private ToolStripMenuItem _miDimLight;
        private ToolStripMenuItem _miDimMedium;
        private ToolStripMenuItem _miDimHeavy;
        private ToolStripMenuItem _miThemeBlur;
        private ToolStripMenuItem _miBlurNone;
        private ToolStripMenuItem _miBlurSoft;
        private ToolStripMenuItem _miBlurStrong;
        private ToolStripMenuItem _miThemeDynamicAccent;
        private string _cachedCustomBgPath = "";
        private string _cachedCustomBgDataUri = "";
        private ContextMenuStrip _settingsMenu;
        private ToolStripMenuItem _miSettingsToolbar;
        private ToolStripMenuItem _miSettingsMini;
        private ToolStripMenuItem _miSettingsFullscreen;
        private ToolStripMenuItem _miSettingsBorderless;
        private ToolStripMenuItem _miSettingsTheme;
        private ToolStripMenuItem _miSettingsTopMost;
        private ToolStripMenuItem _miSettingsCleanMode;
        private ToolStripMenuItem _miSettingsCloseToTray;
        private ToolStripMenuItem _miSettingsDiscordRpc;
        private ToolStripMenuItem _miSettingsLyrics;
        private ToolStripMenuItem _miLyricsLrclib;
        private ToolStripMenuItem _miLyricsYandex;
        private ToolStripMenuItem _miSettingsAudioQuality;
        private ToolStripMenuItem _miQualityHigh;
        private ToolStripMenuItem _miQualityAuto;
        private ToolStripMenuItem _miQualityMp3;
        private ToolStripMenuItem _miSettingsNetwork;
        private ToolStripMenuItem _miBypassEnabled;
        private ToolStripMenuItem _miDohEnabled;
        private ToolStripMenuItem _miModeAuto;
        private ToolStripMenuItem _miModeTlsSplit;
        private ToolStripMenuItem _miModeTlsMulti;
        private ToolStripMenuItem _miModeTcpSplit;
        private ToolStripMenuItem _miModeOff;
        private ToolStripMenuItem _miScopeSoundCloud;
        private ToolStripMenuItem _miScopeAll;
        private ToolStripMenuItem _miAutoRegionUnlock;

        private NotifyIcon _trayIcon;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _miTrayShowHide;
        private ToolStripMenuItem _miTrayPlayPause;
        private ToolStripMenuItem _miTrayTheme;
        private ToolStripMenuItem _miTrayTopMost;
        private ToolStripMenuItem _miTrayCloseToTray;
        private ToolStripMenuItem _miTrayBypass;

        private BypassProxy _bypassProxy;
        private DiscordRpcClient _discordRpc;
        private bool _hotkeysRegistered;

        private const int HK_PLAY_PAUSE = 1001;
        private const int HK_NEXT = 1002;
        private const int HK_PREV = 1003;
        private const int HK_LIKE = 1004;
        private const int HK_MINI = 1005;
        private const int HK_AUDIO_FX = 1006;
        private const int HK_CLUTCH = 1007;

        private System.Windows.Forms.Timer _copiedTimer;
        private bool _copiedFlashActive;
        private string _nowPlayingText = "SoundCloud";
        private string _currentTrackUrl = "";
        private string _pendingUrl;
        private bool _isPlaying;
        private bool _webReady;
        private bool _isMiniMode;
        private bool _isFullscreen;
        private bool _isLyricsOpen;
        private bool _isLyricsPageOpen;
        private bool _allowExit;
        private volatile bool _stopPipe;

        private Rectangle _normalBounds;
        private FormWindowState _normalWindowState;
        private Rectangle _fsSavedBounds;
        private FormWindowState _fsSavedWindowState;

        private int _lastToggleTick;
        private Point _dragDownScreen;
        private bool _dragPending;
        private bool _suppressNowPlayingClick;
        private bool _applyingChrome;

        public MainForm(string initialUrl)
        {
            _settings = AppSettings.Load();
            _activeTheme = ThemeCatalog.GetById(_settings.ThemeId);
            _settings.ThemeId = _activeTheme.Id;
            _pendingUrl = initialUrl;
            _appIcon = LoadAppIcon();

            Text = "SoundCloud";
            BackColor = _activeTheme.BodyBg;
            MinimumSize = new Size(420, 140);
            KeyPreview = true;
            if (_appIcon != null)
            {
                Icon = _appIcon;
            }

            RestoreInitialBounds();
            ApplyWindowChrome();
            BuildToolbar();
            BuildThemeMenu();
            BuildSettingsMenu();
            BuildWebView();
            BuildTrayIcon();
            ApplyThemeToShell();

            _copiedTimer = new System.Windows.Forms.Timer();
            _copiedTimer.Interval = 1500;
            _copiedTimer.Tick += OnCopiedTimerTick;

            _discordRpc = new DiscordRpcClient(_settings.DiscordRpcEnabled);

            Load += OnFormLoad;
            FormClosing += OnMainFormClosing;
            Resize += OnMainFormResize;
            Move += OnMainFormMove;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            bool dark = _activeTheme == null || _activeTheme.DarkTitleBar;
            NativeMethods.EnableDarkTitleBar(Handle, dark);
            RegisterGlobalHotkeys();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY)
            {
                DispatchGlobalHotkey(m.WParam.ToInt32());
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == NativeMethods.WM_NCHITTEST
                && _settings != null
                && _settings.Borderless
                && !_isFullscreen
                && !_isMiniMode
                && WindowState == FormWindowState.Normal)
            {
                base.WndProc(ref m);
                int lp = m.LParam.ToInt32();
                int sx = (short)(lp & 0xFFFF);
                int sy = (short)((lp >> 16) & 0xFFFF);
                Point pt = PointToClient(new Point(sx, sy));
                const int grip = 6;
                bool left = pt.X <= grip;
                bool right = pt.X >= ClientSize.Width - grip;
                bool top = pt.Y <= grip;
                bool bottom = pt.Y >= ClientSize.Height - grip;

                if (top && left) { m.Result = new IntPtr(NativeMethods.HTTOPLEFT); return; }
                if (top && right) { m.Result = new IntPtr(NativeMethods.HTTOPRIGHT); return; }
                if (bottom && left) { m.Result = new IntPtr(NativeMethods.HTBOTTOMLEFT); return; }
                if (bottom && right) { m.Result = new IntPtr(NativeMethods.HTBOTTOMRIGHT); return; }
                if (left) { m.Result = new IntPtr(NativeMethods.HTLEFT); return; }
                if (right) { m.Result = new IntPtr(NativeMethods.HTRIGHT); return; }
                if (top) { m.Result = new IntPtr(NativeMethods.HTTOP); return; }
                if (bottom) { m.Result = new IntPtr(NativeMethods.HTBOTTOM); return; }
                return;
            }
            base.WndProc(ref m);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (HandleShortcut(keyData))
            {
                return true;
            }

            if (keyData == (Keys.Control | Keys.K) || keyData == (Keys.Control | Keys.L))
            {
                if (_webReady && _webView != null && !_webView.Focused)
                {
                    _webView.Focus();
                    RunScript("if (window.__scDesktop) window.__scDesktop.focusSearch();");
                    return true;
                }
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private Icon LoadAppIcon()
        {
            try
            {
                Icon exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (exeIcon != null) return exeIcon;
            }
            catch
            {
            }

            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string[] candidates = new string[]
                {
                    Path.Combine(baseDir, "assets\\soundcloud.ico"),
                    Path.Combine(baseDir, "..\\assets\\soundcloud.ico")
                };
                for (int i = 0; i < candidates.Length; i++)
                {
                    string path = Path.GetFullPath(candidates[i]);
                    if (File.Exists(path))
                    {
                        return new Icon(path);
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        private void RestoreInitialBounds()
        {
            Size = new Size(_settings.WindowWidth, _settings.WindowHeight);
            if (_settings.WindowX >= 0 && _settings.WindowY >= 0 && IsPointVisibleOnScreen(_settings.WindowX, _settings.WindowY))
            {
                StartPosition = FormStartPosition.Manual;
                Location = new Point(_settings.WindowX, _settings.WindowY);
            }
            else
            {
                StartPosition = FormStartPosition.CenterScreen;
            }

            if (_settings.IsMaximized)
            {
                WindowState = FormWindowState.Maximized;
            }

            TopMost = _settings.AlwaysOnTop;
            _normalBounds = new Rectangle(Location, Size);
            _normalWindowState = _settings.IsMaximized ? FormWindowState.Maximized : FormWindowState.Normal;
        }

        private static bool IsPointVisibleOnScreen(int x, int y)
        {
            Rectangle probe = new Rectangle(x, y, 120, 60);
            Screen[] screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                if (screens[i].WorkingArea.IntersectsWith(probe))
                {
                    return true;
                }
            }
            return false;
        }

        private void BuildToolbar()
        {
            _toolbar = new Panel();
            _toolbar.Dock = DockStyle.Top;
            _toolbar.Height = 38;
            _toolbar.BackColor = _activeTheme.ToolbarBg;
            _toolbar.Padding = new Padding(8, 5, 8, 5);
            _toolbar.Paint += OnToolbarPaint;

            FlowLayoutPanel leftGroup = new FlowLayoutPanel();
            _leftGroup = leftGroup;
            leftGroup.Dock = DockStyle.Left;
            leftGroup.AutoSize = true;
            leftGroup.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            leftGroup.WrapContents = false;
            leftGroup.BackColor = Color.Transparent;
            leftGroup.Margin = new Padding(0);
            leftGroup.Padding = new Padding(0);

            _brandMark = new WaveBrandControl();
            _brandMark.Width = 28;
            _brandMark.Height = 28;
            _brandMark.Margin = new Padding(0, 0, 6, 0);
            _brandMark.Cursor = Cursors.Hand;
            _brandMark.AccentColor = _activeTheme.AccentColor;
            _brandMark.ToolbarBgColor = _activeTheme.ToolbarBg;
            _toolTip.SetToolTip(_brandMark, "AuraWave \u2014 SoundCloud Desktop");
            _brandMark.Click += delegate { NavigateTo(_settings.HomeUrl); };

            _btnBack = CreateToolbarButton("\u2190", 28, "Back (Alt+Left)", false, false);
            _btnBack.Click += delegate { GoBack(); };

            _btnForward = CreateToolbarButton("\u2192", 28, "Forward (Alt+Right)", false, false);
            _btnForward.Click += delegate { GoForward(); };

            _btnReload = CreateToolbarButton("\u21BB", 28, "Reload (F5 / Ctrl+R)", false, false);
            _btnReload.Click += delegate { ReloadPage(); };

            _sepLeft = new Panel();
            _sepLeft.Width = 1;
            _sepLeft.Height = 18;
            _sepLeft.BackColor = _activeTheme.BorderColor;
            _sepLeft.Margin = new Padding(5, 5, 5, 5);

            _btnHome = CreateToolbarButton("Home", 50, "Discover", false, false);
            _btnHome.Click += delegate { NavigateTo(_settings.HomeUrl); };

            _btnLikes = CreateToolbarButton("Likes", 48, "Likes", false, false);
            _btnLikes.Click += delegate { NavigateTo("https://soundcloud.com/you/likes"); };

            _btnLibrary = CreateToolbarButton("Library", 54, "Library", false, false);
            _btnLibrary.Click += delegate { NavigateTo("https://soundcloud.com/you/library"); };

            _btnUpload = CreateToolbarButton("Upload", 54, "Upload", false, false);
            _btnUpload.Click += delegate { NavigateTo("https://soundcloud.com/upload"); };

            _btnWave = CreateToolbarButton("\u266B \u0412\u043E\u043B\u043D\u0430", 72, "\u041C\u043E\u044F \u0432\u043E\u043B\u043D\u0430 \u2014 \u0431\u0435\u0441\u043A\u043E\u043D\u0435\u0447\u043D\u044B\u0439 \u043F\u043E\u0442\u043E\u043A \u043F\u043E \u0432\u0430\u0448\u0435\u043C\u0443 \u0432\u043A\u0443\u0441\u0443", true, true);
            _btnWave.Margin = new Padding(5, 0, 2, 0);
            _btnWave.Click += delegate { OpenMyWave(); };

            leftGroup.Controls.Add(_brandMark);
            leftGroup.Controls.Add(_btnBack);
            leftGroup.Controls.Add(_btnForward);
            leftGroup.Controls.Add(_btnReload);
            leftGroup.Controls.Add(_sepLeft);
            leftGroup.Controls.Add(_btnHome);
            leftGroup.Controls.Add(_btnLikes);
            leftGroup.Controls.Add(_btnLibrary);
            leftGroup.Controls.Add(_btnUpload);
            leftGroup.Controls.Add(_btnWave);

            FlowLayoutPanel rightGroup = new FlowLayoutPanel();
            _rightGroup = rightGroup;
            rightGroup.Dock = DockStyle.Right;
            rightGroup.AutoSize = true;
            rightGroup.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            rightGroup.WrapContents = false;
            rightGroup.BackColor = Color.Transparent;
            rightGroup.Margin = new Padding(0);
            rightGroup.Padding = new Padding(0);

            _btnPrev = CreateToolbarButton("|\u25C0", 28, "Previous", false, false);
            _btnPrev.Click += delegate { PrevTrack(); };

            _btnPlayPause = CreateToolbarButton("\u25B6", 34, "Play / Pause", true, false);
            _btnPlayPause.Click += delegate { TogglePlayPause(); };

            _btnNext = CreateToolbarButton("\u25B6|", 28, "Next", false, false);
            _btnNext.Click += delegate { NextTrack(); };

            _sepRight = new Panel();
            _sepRight.Width = 1;
            _sepRight.Height = 18;
            _sepRight.BackColor = _activeTheme.BorderColor;
            _sepRight.Margin = new Padding(5, 5, 5, 5);

            _btnFx = CreateToolbarButton("FX", 34, "Audio Studio: 10-Band EQ, Bass Boost, Booster 300%, Visualizer, Sleep Timer (Ctrl+E)", true, false);
            _btnFx.Click += delegate { ToggleAudioFx(); };

            _btnLyrics = CreateToolbarButton("Lyrics", 52, "Lyrics Page (Right-click: Mini Panel)", true, false);
            _btnLyrics.Click += delegate { OpenLyricsPage(); };
            _btnLyrics.MouseUp += delegate(object s, MouseEventArgs me)
            {
                if (me.Button == MouseButtons.Right)
                {
                    ToggleLyrics();
                }
            };

            _btnTheme = CreateToolbarButton("\u0421\u0442\u0438\u043B\u044C", 58, "\u0412\u044B\u0431\u043E\u0440 \u0441\u0442\u0438\u043B\u044F: Retro, Snoop Dogg, Yandex Wave...", true, true);
            _btnTheme.Click += OnThemeButtonClick;

            _btnTopMost = CreateToolbarButton("Pin", 40, "Always on Top", true, false);
            _btnTopMost.Click += delegate { ToggleAlwaysOnTop(); };

            _btnSettings = CreateToolbarButton("\u2699", 30, "Settings", false, false);
            _btnSettings.Click += OnSettingsButtonClick;

            _btnDesign = CreateToolbarButton("Design", 50, "Toggle Visual Design Mode (hover & click panels to customize)", true, false);
            _btnDesign.Click += delegate { ToggleCustomThemeStudio(); };

            _btnEdit = CreateToolbarButton("Edit", 38, "Customize Toolbar (highlights buttons while open)", false, false);
            _btnEdit.Click += OnEditToolbarClick;

            _sepWinControls = new Panel();
            _sepWinControls.Width = 1;
            _sepWinControls.Height = 18;
            _sepWinControls.BackColor = _activeTheme.BorderColor;
            _sepWinControls.Margin = new Padding(5, 5, 5, 5);

            _btnWinMin = CreateToolbarButton("\u2014", 28, "Minimize", false, false);
            _btnWinMin.Click += delegate { WindowState = FormWindowState.Minimized; };

            _btnWinMax = CreateToolbarButton("\u25A1", 28, "Maximize / Restore", false, false);
            _btnWinMax.Click += delegate { ToggleMaximizeRestore(); };

            _btnWinClose = CreateToolbarButton("\u2715", 30, "Close", false, false);
            _btnWinClose.IsCloseButton = true;
            _btnWinClose.Click += delegate { Close(); };

            rightGroup.Controls.Add(_btnPrev);
            rightGroup.Controls.Add(_btnPlayPause);
            rightGroup.Controls.Add(_btnNext);
            rightGroup.Controls.Add(_sepRight);
            rightGroup.Controls.Add(_btnFx);
            rightGroup.Controls.Add(_btnLyrics);
            rightGroup.Controls.Add(_btnTheme);
            rightGroup.Controls.Add(_btnTopMost);
            rightGroup.Controls.Add(_btnDesign);
            rightGroup.Controls.Add(_btnEdit);
            rightGroup.Controls.Add(_btnSettings);
            rightGroup.Controls.Add(_sepWinControls);
            rightGroup.Controls.Add(_btnWinMin);
            rightGroup.Controls.Add(_btnWinMax);
            rightGroup.Controls.Add(_btnWinClose);

            _toolbarButtons = new PillToolbarButton[]
            {
                _btnBack, _btnForward, _btnReload,
                _btnHome, _btnLikes, _btnLibrary, _btnUpload, _btnWave,
                _btnPrev, _btnPlayPause, _btnNext,
                _btnFx, _btnLyrics, _btnTheme, _btnTopMost, _btnSettings, _btnDesign, _btnEdit,
                _btnWinMin, _btnWinMax, _btnWinClose
            };

            _customizableToolbarItems = new List<ToolbarItemDef>
            {
                new ToolbarItemDef("back", "Back", _btnBack, true),
                new ToolbarItemDef("forward", "Forward", _btnForward, true),
                new ToolbarItemDef("reload", "Reload", _btnReload, true),
                new ToolbarItemDef("home", "Home", _btnHome, true),
                new ToolbarItemDef("likes", "Likes", _btnLikes, true),
                new ToolbarItemDef("library", "Library", _btnLibrary, true),
                new ToolbarItemDef("upload", "Upload", _btnUpload, true),
                new ToolbarItemDef("wave", "Wave", _btnWave, true),
                new ToolbarItemDef("prev", "Previous", _btnPrev, false),
                new ToolbarItemDef("playpause", "Play / Pause", _btnPlayPause, false),
                new ToolbarItemDef("next", "Next", _btnNext, false),
                new ToolbarItemDef("fx", "FX", _btnFx, false),
                new ToolbarItemDef("lyrics", "Lyrics", _btnLyrics, false),
                new ToolbarItemDef("theme", "Theme", _btnTheme, false),
                new ToolbarItemDef("pin", "Pin", _btnTopMost, false),
                new ToolbarItemDef("settings", "Settings", _btnSettings, false)
            };
            _defaultToolbarOrder = new string[_customizableToolbarItems.Count];
            for (int i = 0; i < _customizableToolbarItems.Count; i++)
            {
                _defaultToolbarOrder[i] = _customizableToolbarItems[i].Key;
            }

            _lblNowPlaying = new Label();
            _lblNowPlaying.Dock = DockStyle.Fill;
            _lblNowPlaying.AutoEllipsis = true;
            _lblNowPlaying.TextAlign = ContentAlignment.MiddleLeft;
            _lblNowPlaying.ForeColor = _activeTheme.TextMuted;
            _lblNowPlaying.BackColor = Color.Transparent;
            _lblNowPlaying.Font = new Font("Segoe UI", 9f);
            _lblNowPlaying.Padding = new Padding(10, 0, 10, 0);
            _lblNowPlaying.Cursor = Cursors.Hand;
            _lblNowPlaying.Text = "SoundCloud";
            _lblNowPlaying.Click += OnNowPlayingClick;
            _toolTip.SetToolTip(_lblNowPlaying, "Click to copy current track URL");

            AttachToolbarDragHandlers(_toolbar, false);
            AttachToolbarDragHandlers(_lblNowPlaying, true);

            _toolbar.Controls.Add(_lblNowPlaying);
            _toolbar.Controls.Add(leftGroup);
            _toolbar.Controls.Add(rightGroup);

            ApplyToolbarCustomization();
        }

        private List<ToolbarItemDef> GetOrderedToolbarItems()
        {
            Dictionary<string, ToolbarItemDef> byKey = new Dictionary<string, ToolbarItemDef>(StringComparer.OrdinalIgnoreCase);
            foreach (ToolbarItemDef item in _customizableToolbarItems)
            {
                byKey[item.Key] = item;
            }
            List<ToolbarItemDef> result = new List<ToolbarItemDef>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(_settings.ToolbarOrder))
            {
                string[] parts = _settings.ToolbarOrder.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    string key = parts[i].Trim();
                    ToolbarItemDef item;
                    if (byKey.TryGetValue(key, out item) && seen.Add(key))
                    {
                        result.Add(item);
                    }
                }
            }
            foreach (ToolbarItemDef item in _customizableToolbarItems)
            {
                if (seen.Add(item.Key))
                {
                    result.Add(item);
                }
            }
            return result;
        }

        private HashSet<string> GetHiddenToolbarKeys()
        {
            HashSet<string> hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(_settings.ToolbarHidden))
            {
                string[] parts = _settings.ToolbarHidden.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    string key = parts[i].Trim();
                    if (key.Length > 0) hidden.Add(key);
                }
            }
            return hidden;
        }

        private void ApplyToolbarCustomization()
        {
            if (_toolbar == null || _customizableToolbarItems == null) return;

            string size = AppSettings.NormalizeToolbarSize(_settings.ToolbarSize);
            int tbHeight = 38;
            Padding tbPad = new Padding(8, 5, 8, 5);
            int btnHeight = 28;
            float fontSize = 9.0f;
            float widthScale = 1.0f;
            int brandSize = 28;
            int sepHeight = 18;
            int sepMarginY = 5;

            if (size == "S")
            {
                tbHeight = 32;
                tbPad = new Padding(6, 3, 6, 3);
                btnHeight = 24;
                fontSize = 8.2f;
                widthScale = 0.86f;
                brandSize = 24;
                sepHeight = 15;
                sepMarginY = 4;
            }
            else if (size == "L")
            {
                tbHeight = 46;
                tbPad = new Padding(10, 6, 10, 6);
                btnHeight = 34;
                fontSize = 10.0f;
                widthScale = 1.18f;
                brandSize = 34;
                sepHeight = 22;
                sepMarginY = 6;
            }

            int customH = AppSettings.NormalizeToolbarHeight(_settings.ToolbarHeight);
            if (customH >= 32)
            {
                tbHeight = customH;
                if (btnHeight > tbHeight - 6) btnHeight = Math.Max(22, tbHeight - 6);
                int padY = Math.Max(2, (tbHeight - btnHeight) / 2);
                tbPad = new Padding(tbPad.Left, padY, tbPad.Right, padY);
                brandSize = Math.Max(22, Math.Min(36, btnHeight));
                sepHeight = Math.Max(14, btnHeight - 8);
                sepMarginY = Math.Max(2, (btnHeight - sepHeight) / 2);
            }

            Color effectiveBg = GetEffectiveToolbarBg();
            _toolbar.BackColor = effectiveBg;
            _leftGroup.BackColor = effectiveBg;
            _rightGroup.BackColor = effectiveBg;
            if (_lblNowPlaying != null) _lblNowPlaying.BackColor = effectiveBg;
            _brandMark.BackColor = effectiveBg;
            _brandMark.ToolbarBgColor = effectiveBg;

            _toolbar.SuspendLayout();
            _leftGroup.SuspendLayout();
            _rightGroup.SuspendLayout();

            _toolbar.Height = tbHeight;
            _toolbar.Padding = tbPad;
            _brandMark.Width = brandSize;
            _brandMark.Height = brandSize;
            _sepLeft.Height = sepHeight;
            _sepLeft.Margin = new Padding(5, sepMarginY, 5, sepMarginY);
            _sepRight.Height = sepHeight;
            _sepRight.Margin = new Padding(5, sepMarginY, 5, sepMarginY);
            _sepWinControls.Height = sepHeight;
            _sepWinControls.Margin = new Padding(5, sepMarginY, 5, sepMarginY);

            foreach (PillToolbarButton btn in _toolbarButtons)
            {
                int baseW;
                if (_baseButtonWidths.TryGetValue(btn, out baseW))
                {
                    btn.Width = Math.Max(22, (int)Math.Round(baseW * widthScale));
                }
                btn.Height = btnHeight;
                btn.BackColor = effectiveBg;
                btn.ToolbarBgColor = effectiveBg;
                FontStyle style = btn.IsHighlighted ? FontStyle.Bold : FontStyle.Regular;
                Font oldFont = btn.Font;
                btn.Font = new Font("Segoe UI", fontSize, style);
                if (oldFont != null) oldFont.Dispose();
                btn.Invalidate();
            }
            _brandMark.Invalidate();

            HashSet<string> hidden = GetHiddenToolbarKeys();
            List<ToolbarItemDef> ordered = GetOrderedToolbarItems();

            _leftGroup.Controls.Clear();
            _leftGroup.Controls.Add(_brandMark);
            bool leftSepAdded = false;
            foreach (ToolbarItemDef item in ordered)
            {
                if (!item.IsLeft) continue;
                item.Button.Visible = !hidden.Contains(item.Key);
                if (!leftSepAdded && (item.Key == "home" || item.Key == "likes" || item.Key == "library" || item.Key == "upload" || item.Key == "wave"))
                {
                    _leftGroup.Controls.Add(_sepLeft);
                    leftSepAdded = true;
                }
                _leftGroup.Controls.Add(item.Button);
            }

            _rightGroup.Controls.Clear();
            bool rightSepAdded = false;
            foreach (ToolbarItemDef item in ordered)
            {
                if (item.IsLeft) continue;
                if (string.Equals(item.Key, "settings", StringComparison.OrdinalIgnoreCase)) continue;
                item.Button.Visible = !hidden.Contains(item.Key);
                if (!rightSepAdded && (item.Key == "fx" || item.Key == "lyrics" || item.Key == "theme" || item.Key == "pin"))
                {
                    _rightGroup.Controls.Add(_sepRight);
                    rightSepAdded = true;
                }
                _rightGroup.Controls.Add(item.Button);
            }
            if (!rightSepAdded)
            {
                _rightGroup.Controls.Add(_sepRight);
            }
            _rightGroup.Controls.Add(_btnDesign);
            _rightGroup.Controls.Add(_btnEdit);
            _btnSettings.Visible = !hidden.Contains("settings");
            _rightGroup.Controls.Add(_btnSettings);
            _rightGroup.Controls.Add(_sepWinControls);
            _rightGroup.Controls.Add(_btnWinMin);
            _rightGroup.Controls.Add(_btnWinMax);
            _rightGroup.Controls.Add(_btnWinClose);

            _leftGroup.ResumeLayout(true);
            _rightGroup.ResumeLayout(true);
            _toolbar.ResumeLayout(true);
            if (_webView != null)
            {
                _webView.PerformLayout();
            }
            PerformLayout();
            _toolbar.Invalidate(true);
            _toolbar.Update();
            if (_webView != null)
            {
                _webView.Invalidate();
            }
            EmitToolbarState();
        }

        private void SetToolbarEditMode(bool active)
        {
            _toolbarEditMode = active;
            if (_btnEdit != null)
            {
                _btnEdit.IsHighlighted = active;
                _btnEdit.Invalidate();
            }
            if (_customizableToolbarItems == null) return;
            foreach (ToolbarItemDef item in _customizableToolbarItems)
            {
                PillToolbarButton btn = item.Button;
                if (btn == null) continue;
                btn.IsEditMode = active;
                if (active)
                {
                    if (!_savedToolbarTooltips.ContainsKey(btn))
                    {
                        _savedToolbarTooltips[btn] = _toolTip.GetToolTip(btn) ?? "";
                    }
                    _toolTip.SetToolTip(btn, item.Label + " \u2014 Customize in Edit panel (show/hide/reorder)");
                }
                else
                {
                    string orig;
                    if (_savedToolbarTooltips.TryGetValue(btn, out orig))
                    {
                        _toolTip.SetToolTip(btn, orig);
                    }
                }
                btn.Invalidate();
            }
            if (!active)
            {
                _savedToolbarTooltips.Clear();
            }
        }

        private void OnEditToolbarClick(object sender, EventArgs e)
        {
            if (_toolbarEditDialog != null && !_toolbarEditDialog.IsDisposed)
            {
                _toolbarEditDialog.Close();
                return;
            }

            Form dlg = new Form();
            _toolbarEditDialog = dlg;
            dlg.Text = "Customize Toolbar";
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.MaximizeBox = false;
            dlg.MinimizeBox = false;
            dlg.ShowInTaskbar = false;
            dlg.StartPosition = FormStartPosition.Manual;
            dlg.ClientSize = new Size(280, 382);
            dlg.BackColor = _activeTheme.ToolbarBg;
            dlg.ForeColor = _activeTheme.TextPrimary;
            dlg.Font = new Font("Segoe UI", 9f);
            bool dark = _activeTheme == null || _activeTheme.DarkTitleBar;
            dlg.Load += delegate { NativeMethods.EnableDarkTitleBar(dlg.Handle, dark); };
            dlg.FormClosed += delegate
            {
                if (_toolbarEditDialog == dlg) _toolbarEditDialog = null;
                SetToolbarEditMode(false);
                dlg.Dispose();
            };

            Point anchor = _btnEdit.PointToScreen(new Point(_btnEdit.Width - dlg.Width, _btnEdit.Height + 2));
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int x = Math.Max(area.Left + 8, Math.Min(anchor.X, area.Right - dlg.Width - 8));
            int y = Math.Max(area.Top + 8, Math.Min(anchor.Y, area.Bottom - dlg.Height - 8));
            dlg.Location = new Point(x, y);

            Label lblSize = new Label();
            lblSize.Text = "Toolbar Size";
            lblSize.ForeColor = _activeTheme.TextMuted;
            lblSize.Location = new Point(12, 10);
            lblSize.AutoSize = true;
            dlg.Controls.Add(lblSize);

            Button btnSizeS = CreateDialogButton("S", 12, 30, 44, 26);
            Button btnSizeM = CreateDialogButton("M", 62, 30, 44, 26);
            Button btnSizeL = CreateDialogButton("L", 112, 30, 44, 26);
            dlg.Controls.Add(btnSizeS);
            dlg.Controls.Add(btnSizeM);
            dlg.Controls.Add(btnSizeL);

            Action updateSizeButtons = delegate
            {
                string cur = AppSettings.NormalizeToolbarSize(_settings.ToolbarSize);
                btnSizeS.BackColor = cur == "S" ? _activeTheme.AccentColor : _activeTheme.ButtonHover;
                btnSizeM.BackColor = cur == "M" ? _activeTheme.AccentColor : _activeTheme.ButtonHover;
                btnSizeL.BackColor = cur == "L" ? _activeTheme.AccentColor : _activeTheme.ButtonHover;
            };
            updateSizeButtons();

            btnSizeS.Click += delegate { _settings.ToolbarSize = "S"; updateSizeButtons(); ApplyToolbarCustomization(); _settings.Save(); };
            btnSizeM.Click += delegate { _settings.ToolbarSize = "M"; updateSizeButtons(); ApplyToolbarCustomization(); _settings.Save(); };
            btnSizeL.Click += delegate { _settings.ToolbarSize = "L"; updateSizeButtons(); ApplyToolbarCustomization(); _settings.Save(); };

            Label lblItems = new Label();
            lblItems.Text = "Buttons (checked = visible)";
            lblItems.ForeColor = _activeTheme.TextMuted;
            lblItems.Location = new Point(12, 66);
            lblItems.AutoSize = true;
            dlg.Controls.Add(lblItems);

            CheckedListBox list = new CheckedListBox();
            list.Location = new Point(12, 86);
            list.Size = new Size(188, 206);
            list.BackColor = _activeTheme.BodyBg;
            list.ForeColor = _activeTheme.TextPrimary;
            list.BorderStyle = BorderStyle.FixedSingle;
            list.CheckOnClick = true;
            dlg.Controls.Add(list);

            bool suppressItemCheck = false;
            Action populateList = delegate
            {
                suppressItemCheck = true;
                list.Items.Clear();
                HashSet<string> hidden = GetHiddenToolbarKeys();
                List<ToolbarItemDef> ordered = GetOrderedToolbarItems();
                foreach (ToolbarItemDef item in ordered)
                {
                    list.Items.Add(item, !hidden.Contains(item.Key));
                }
                suppressItemCheck = false;
            };
            populateList();

            Action persistList = delegate
            {
                List<string> orderKeys = new List<string>();
                List<string> hiddenKeys = new List<string>();
                for (int i = 0; i < list.Items.Count; i++)
                {
                    ToolbarItemDef item = (ToolbarItemDef)list.Items[i];
                    orderKeys.Add(item.Key);
                    if (!list.GetItemChecked(i))
                    {
                        hiddenKeys.Add(item.Key);
                    }
                }
                _settings.ToolbarOrder = string.Join(",", orderKeys.ToArray());
                _settings.ToolbarHidden = string.Join(",", hiddenKeys.ToArray());
                ApplyToolbarCustomization();
                _settings.Save();
            };

            list.ItemCheck += delegate(object s, ItemCheckEventArgs ce)
            {
                if (suppressItemCheck) return;
                dlg.BeginInvoke((MethodInvoker)delegate { persistList(); });
            };

            Button btnUp = CreateDialogButton("Up", 208, 86, 60, 28);
            Button btnDown = CreateDialogButton("Down", 208, 120, 60, 28);
            dlg.Controls.Add(btnUp);
            dlg.Controls.Add(btnDown);

            btnUp.Click += delegate
            {
                int idx = list.SelectedIndex;
                if (idx <= 0) return;
                suppressItemCheck = true;
                object item = list.Items[idx];
                bool isChecked = list.GetItemChecked(idx);
                list.Items.RemoveAt(idx);
                list.Items.Insert(idx - 1, item);
                list.SetItemChecked(idx - 1, isChecked);
                list.SelectedIndex = idx - 1;
                suppressItemCheck = false;
                persistList();
            };

            btnDown.Click += delegate
            {
                int idx = list.SelectedIndex;
                if (idx < 0 || idx >= list.Items.Count - 1) return;
                suppressItemCheck = true;
                object item = list.Items[idx];
                bool isChecked = list.GetItemChecked(idx);
                list.Items.RemoveAt(idx);
                list.Items.Insert(idx + 1, item);
                list.SetItemChecked(idx + 1, isChecked);
                list.SelectedIndex = idx + 1;
                suppressItemCheck = false;
                persistList();
            };

            Button btnDesignMode = CreateDialogButton("Visual Design Mode (Pick Panels)", 12, 302, 256, 30);
            btnDesignMode.BackColor = _activeTheme.ButtonHover;
            btnDesignMode.FlatAppearance.BorderColor = _activeTheme.AccentColor;
            dlg.Controls.Add(btnDesignMode);
            btnDesignMode.Click += delegate
            {
                dlg.Close();
                ToggleCustomThemeStudio();
            };

            Button btnReset = CreateDialogButton("Reset", 12, 342, 80, 28);
            Button btnDone = CreateDialogButton("Done", 188, 342, 80, 28);
            btnDone.BackColor = _activeTheme.AccentColor;
            dlg.Controls.Add(btnReset);
            dlg.Controls.Add(btnDone);

            btnReset.Click += delegate
            {
                _settings.ToolbarHidden = "";
                _settings.ToolbarOrder = "";
                _settings.ToolbarSize = "M";
                _settings.ToolbarHeight = 0;
                _settings.ToolbarBgColor = "";
                updateSizeButtons();
                populateList();
                ApplyToolbarCustomization();
                _settings.Save();
            };

            btnDone.Click += delegate { dlg.Close(); };

            SetToolbarEditMode(true);
            dlg.Show(this);
        }

        private Button CreateDialogButton(string text, int x, int y, int width, int height)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Location = new Point(x, y);
            btn.Size = new Size(width, height);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = _activeTheme.BorderColor;
            btn.FlatAppearance.BorderSize = 1;
            btn.BackColor = _activeTheme.ButtonHover;
            btn.ForeColor = _activeTheme.TextPrimary;
            btn.Cursor = Cursors.Hand;
            return btn;
        }

        private PillToolbarButton CreateToolbarButton(string text, int width, string tooltip, bool isPill, bool isHighlighted)
        {
            PillToolbarButton btn = new PillToolbarButton();
            btn.Text = text;
            btn.Width = width;
            btn.Height = 28;
            _baseButtonWidths[btn] = width;
            btn.Margin = new Padding(2, 0, 2, 0);
            btn.Padding = new Padding(0);
            btn.IsPillStyle = isPill;
            btn.IsHighlighted = isHighlighted;
            btn.AccentColor = _activeTheme.AccentColor;
            btn.HoverColor = _activeTheme.ButtonHover;
            btn.DownColor = _activeTheme.ButtonDown;
            btn.ToolbarBgColor = _activeTheme.ToolbarBg;
            btn.BorderTint = _activeTheme.BorderColor;
            btn.ForeColor = _activeTheme.TextPrimary;
            btn.Font = new Font("Segoe UI", 9f, isHighlighted ? FontStyle.Bold : FontStyle.Regular);
            btn.Cursor = Cursors.Hand;
            btn.TabStop = false;
            if (!string.IsNullOrEmpty(tooltip))
            {
                _toolTip.SetToolTip(btn, tooltip);
            }
            return btn;
        }

        private void OnToolbarPaint(object sender, PaintEventArgs e)
        {
            Color borderColor = _activeTheme != null ? _activeTheme.BorderColor : Color.FromArgb(40, 40, 40);
            using (Pen p = new Pen(borderColor))
            {
                e.Graphics.DrawLine(p, 0, _toolbar.Height - 1, _toolbar.Width, _toolbar.Height - 1);
            }
        }

        private void BuildThemeMenu()
        {
            DarkMenuRenderer renderer = new DarkMenuRenderer(_activeTheme);
            _themeMenu = new ContextMenuStrip();
            _themeMenu.Renderer = renderer;
            _themeMenu.ShowImageMargin = true;
            PopulateThemeMenuItems(_themeMenu.Items);

            _themeMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miCustomStudio = new ToolStripMenuItem("Custom Theme Studio...");
            miCustomStudio.Click += delegate { OpenCustomThemeStudio(); };
            _themeMenu.Items.Add(miCustomStudio);

            ToolStripMenuItem miChooseBg = new ToolStripMenuItem("Choose Background Image...");
            miChooseBg.Click += delegate { ChooseCustomBackgroundImage(); };
            _themeMenu.Items.Add(miChooseBg);

            _miThemeClearBg = new ToolStripMenuItem("Clear Background Image");
            _miThemeClearBg.Click += delegate { ClearCustomBackgroundImage(); };
            _themeMenu.Items.Add(_miThemeClearBg);

            _miThemeDim = new ToolStripMenuItem("Background Dim");
            _miThemeDim.DropDown.Renderer = renderer;
            _miDimLight = new ToolStripMenuItem("Light (30%)");
            _miDimLight.Click += delegate { SetCustomBgDim(30); };
            _miDimMedium = new ToolStripMenuItem("Medium (55%)");
            _miDimMedium.Click += delegate { SetCustomBgDim(55); };
            _miDimHeavy = new ToolStripMenuItem("Heavy (75%)");
            _miDimHeavy.Click += delegate { SetCustomBgDim(75); };
            _miThemeDim.DropDownItems.Add(_miDimLight);
            _miThemeDim.DropDownItems.Add(_miDimMedium);
            _miThemeDim.DropDownItems.Add(_miDimHeavy);
            _themeMenu.Items.Add(_miThemeDim);

            _miThemeBlur = new ToolStripMenuItem("Background Blur");
            _miThemeBlur.DropDown.Renderer = renderer;
            _miBlurNone = new ToolStripMenuItem("None (0px)");
            _miBlurNone.Click += delegate { SetCustomBgBlur(0); };
            _miBlurSoft = new ToolStripMenuItem("Soft (8px)");
            _miBlurSoft.Click += delegate { SetCustomBgBlur(8); };
            _miBlurStrong = new ToolStripMenuItem("Strong (16px)");
            _miBlurStrong.Click += delegate { SetCustomBgBlur(16); };
            _miThemeBlur.DropDownItems.Add(_miBlurNone);
            _miThemeBlur.DropDownItems.Add(_miBlurSoft);
            _miThemeBlur.DropDownItems.Add(_miBlurStrong);
            _themeMenu.Items.Add(_miThemeBlur);

            _miThemeDynamicAccent = new ToolStripMenuItem("Dynamic Cover Accent");
            _miThemeDynamicAccent.Click += delegate { ToggleDynamicCoverAccent(); };
            _themeMenu.Items.Add(_miThemeDynamicAccent);
        }

        private void BuildSettingsMenu()
        {
            DarkMenuRenderer renderer = new DarkMenuRenderer(_activeTheme);
            _settingsMenu = new ContextMenuStrip();
            _settingsMenu.Renderer = renderer;
            _settingsMenu.ShowImageMargin = true;

            _miSettingsToolbar = new ToolStripMenuItem("Show Toolbar (Ctrl+H)");
            _miSettingsToolbar.Click += delegate { ToggleToolbar(); };

            _miSettingsMini = new ToolStripMenuItem("Mini-Player (Ctrl+M)");
            _miSettingsMini.Click += delegate { ToggleMiniMode(); };

            _miSettingsFullscreen = new ToolStripMenuItem("Fullscreen (F11)");
            _miSettingsFullscreen.Click += delegate { ToggleFullscreen(); };

            _miSettingsBorderless = new ToolStripMenuItem("Borderless Window (No Titlebar)");
            _miSettingsBorderless.Click += delegate { ToggleBorderless(); };

            _miSettingsTheme = new ToolStripMenuItem("Theme");
            _miSettingsTheme.DropDown.Renderer = renderer;
            PopulateThemeMenuItems(_miSettingsTheme.DropDownItems);

            _miSettingsTopMost = new ToolStripMenuItem("Always on Top");
            _miSettingsTopMost.Click += delegate { ToggleAlwaysOnTop(); };

            _miSettingsCleanMode = new ToolStripMenuItem("Block Ads && Upsells");
            _miSettingsCleanMode.Click += delegate { ToggleCleanMode(); };

            _miSettingsCloseToTray = new ToolStripMenuItem("Close to Tray");
            _miSettingsCloseToTray.Click += delegate { ToggleCloseToTray(); };

            _miSettingsDiscordRpc = new ToolStripMenuItem("Discord Rich Presence");
            _miSettingsDiscordRpc.Click += delegate { ToggleDiscordRpc(); };

            _miSettingsLyrics = new ToolStripMenuItem("Lyrics");
            _miSettingsLyrics.DropDown.Renderer = renderer;
            _miLyricsLrclib = new ToolStripMenuItem("LRCLIB (Default, Yandex fallback)");
            _miLyricsLrclib.Click += delegate { SetLyricsProvider("lrclib"); };
            _miLyricsYandex = new ToolStripMenuItem("Yandex Music (LRCLIB fallback)");
            _miLyricsYandex.Click += delegate { SetLyricsProvider("yandex"); };
            ToolStripMenuItem miYandexToken = new ToolStripMenuItem("Set Yandex Music Token...");
            miYandexToken.Click += delegate { ShowYandexTokenDialog(); };
            ToolStripMenuItem miOpenLyricsPage = new ToolStripMenuItem("Open Lyrics Page");
            miOpenLyricsPage.Click += delegate { OpenLyricsPage(); };
            _miSettingsLyrics.DropDownItems.Add(miOpenLyricsPage);
            _miSettingsLyrics.DropDownItems.Add(new ToolStripSeparator());
            _miSettingsLyrics.DropDownItems.Add(_miLyricsLrclib);
            _miSettingsLyrics.DropDownItems.Add(_miLyricsYandex);
            _miSettingsLyrics.DropDownItems.Add(new ToolStripSeparator());
            _miSettingsLyrics.DropDownItems.Add(miYandexToken);

            _miSettingsAudioQuality = new ToolStripMenuItem("Audio Quality");
            _miSettingsAudioQuality.DropDown.Renderer = renderer;
            _miQualityHigh = new ToolStripMenuItem("High (Prefer Opus)");
            _miQualityHigh.Click += delegate { SetAudioQuality("high"); };
            _miQualityAuto = new ToolStripMenuItem("Auto (SoundCloud Default)");
            _miQualityAuto.Click += delegate { SetAudioQuality("auto"); };
            _miQualityMp3 = new ToolStripMenuItem("Standard (Prefer MP3)");
            _miQualityMp3.Click += delegate { SetAudioQuality("mp3"); };
            _miSettingsAudioQuality.DropDownItems.Add(_miQualityHigh);
            _miSettingsAudioQuality.DropDownItems.Add(_miQualityAuto);
            _miSettingsAudioQuality.DropDownItems.Add(_miQualityMp3);

            _miSettingsNetwork = new ToolStripMenuItem("Network / Anti-DPI");
            _miSettingsNetwork.DropDown.Renderer = renderer;
            _miBypassEnabled = new ToolStripMenuItem("Bypass DPI (No VPN)");
            _miBypassEnabled.Click += delegate { ToggleDpiBypass(); };
            _miDohEnabled = new ToolStripMenuItem("DNS-over-HTTPS (DoH)");
            _miDohEnabled.Click += delegate { ToggleDoh(); };
            _miModeAuto = new ToolStripMenuItem("Mode: Auto (Recommended)");
            _miModeAuto.Click += delegate { SetBypassMode("auto"); };
            _miModeTlsSplit = new ToolStripMenuItem("Mode: TLS Record Split (SNI)");
            _miModeTlsSplit.Click += delegate { SetBypassMode("tls_split"); };
            _miModeTlsMulti = new ToolStripMenuItem("Mode: TLS Multi-Fragment (Strict)");
            _miModeTlsMulti.Click += delegate { SetBypassMode("tls_multi"); };
            _miModeTcpSplit = new ToolStripMenuItem("Mode: TCP Segment Split");
            _miModeTcpSplit.Click += delegate { SetBypassMode("tcp_split"); };
            _miModeOff = new ToolStripMenuItem("Mode: Direct (Off)");
            _miModeOff.Click += delegate { SetBypassMode("off"); };
            _miScopeSoundCloud = new ToolStripMenuItem("Scope: SoundCloud Only (Split)");
            _miScopeSoundCloud.Click += delegate { SetProxyScope("soundcloud"); };
            _miScopeAll = new ToolStripMenuItem("Scope: All Traffic");
            _miScopeAll.Click += delegate { SetProxyScope("all"); };
            _miAutoRegionUnlock = new ToolStripMenuItem("Auto-Unlock All Regions");
            _miAutoRegionUnlock.Click += delegate { ToggleAutoRegionUnlock(); };
            ToolStripMenuItem miAutoProxy = new ToolStripMenuItem("Auto-Detect Local Region Proxy");
            miAutoProxy.Click += delegate { AutoDetectProxyFromMenu(); };
            ToolStripMenuItem miFindForeign = new ToolStripMenuItem("Find Fast Foreign Node");
            miFindForeign.Click += delegate { FindForeignNodeFromMenu(); };
            ToolStripMenuItem miCheckRegion = new ToolStripMenuItem("Check Active Region...");
            miCheckRegion.Click += delegate { CheckRegionFromMenu(); };
            ToolStripMenuItem miCustomProxy = new ToolStripMenuItem("Set Region / Custom Proxy...");
            miCustomProxy.Click += delegate { ShowCustomProxyDialog(); };
            _miSettingsNetwork.DropDownItems.Add(_miBypassEnabled);
            _miSettingsNetwork.DropDownItems.Add(_miDohEnabled);
            _miSettingsNetwork.DropDownItems.Add(_miAutoRegionUnlock);
            _miSettingsNetwork.DropDownItems.Add(new ToolStripSeparator());
            _miSettingsNetwork.DropDownItems.Add(_miModeAuto);
            _miSettingsNetwork.DropDownItems.Add(_miModeTlsSplit);
            _miSettingsNetwork.DropDownItems.Add(_miModeTlsMulti);
            _miSettingsNetwork.DropDownItems.Add(_miModeTcpSplit);
            _miSettingsNetwork.DropDownItems.Add(_miModeOff);
            _miSettingsNetwork.DropDownItems.Add(new ToolStripSeparator());
            _miSettingsNetwork.DropDownItems.Add(_miScopeSoundCloud);
            _miSettingsNetwork.DropDownItems.Add(_miScopeAll);
            _miSettingsNetwork.DropDownItems.Add(new ToolStripSeparator());
            _miSettingsNetwork.DropDownItems.Add(miAutoProxy);
            _miSettingsNetwork.DropDownItems.Add(miFindForeign);
            _miSettingsNetwork.DropDownItems.Add(miCheckRegion);
            _miSettingsNetwork.DropDownItems.Add(miCustomProxy);

            ToolStripMenuItem miZoomIn = new ToolStripMenuItem("Zoom In (Ctrl++)");
            miZoomIn.Click += delegate { AdjustZoom(0.1); };

            ToolStripMenuItem miZoomOut = new ToolStripMenuItem("Zoom Out (Ctrl+-)");
            miZoomOut.Click += delegate { AdjustZoom(-0.1); };

            ToolStripMenuItem miZoomReset = new ToolStripMenuItem("Reset Zoom (Ctrl+0)");
            miZoomReset.Click += delegate { SetZoom(1.0); };

            ToolStripMenuItem miCopyUrl = new ToolStripMenuItem("Copy Track URL");
            miCopyUrl.Click += delegate { CopyCurrentTrackUrl(); };

            ToolStripMenuItem miOpenExternal = new ToolStripMenuItem("Open Current Page in Browser");
            miOpenExternal.Click += delegate
            {
                string url = GetCurrentUrl();
                if (!string.IsNullOrEmpty(url))
                {
                    OpenExternalUrl(url);
                }
            };

            ToolStripMenuItem miOpenWave = new ToolStripMenuItem("\u041E\u0442\u043A\u0440\u044B\u0442\u044C \u041C\u043E\u044E \u0432\u043E\u043B\u043D\u0443");
            miOpenWave.Click += delegate { OpenMyWave(); };

            ToolStripMenuItem miExit = new ToolStripMenuItem("Exit");
            miExit.Click += delegate { ExitApplication(); };

            _settingsMenu.Items.Add(miOpenWave);
            _settingsMenu.Items.Add(new ToolStripSeparator());
            _settingsMenu.Items.Add(_miSettingsToolbar);
            _settingsMenu.Items.Add(_miSettingsMini);
            _settingsMenu.Items.Add(_miSettingsFullscreen);
            _settingsMenu.Items.Add(_miSettingsBorderless);
            _settingsMenu.Items.Add(_miSettingsTheme);
            _settingsMenu.Items.Add(new ToolStripSeparator());
            _settingsMenu.Items.Add(_miSettingsTopMost);
            _settingsMenu.Items.Add(_miSettingsCleanMode);
            _settingsMenu.Items.Add(_miSettingsCloseToTray);
            _settingsMenu.Items.Add(_miSettingsDiscordRpc);
            _settingsMenu.Items.Add(_miSettingsLyrics);
            _settingsMenu.Items.Add(_miSettingsAudioQuality);
            _settingsMenu.Items.Add(_miSettingsNetwork);
            _settingsMenu.Items.Add(new ToolStripSeparator());
            _settingsMenu.Items.Add(miZoomIn);
            _settingsMenu.Items.Add(miZoomOut);
            _settingsMenu.Items.Add(miZoomReset);
            _settingsMenu.Items.Add(new ToolStripSeparator());
            _settingsMenu.Items.Add(miCopyUrl);
            _settingsMenu.Items.Add(miOpenExternal);
            _settingsMenu.Items.Add(new ToolStripSeparator());
            _settingsMenu.Items.Add(miExit);
        }

        private void BuildWebView()
        {
            _webView = new WebView2();
            _webView.Dock = DockStyle.Fill;
            _webView.DefaultBackgroundColor = _activeTheme.BodyBg;
            _webView.ZoomFactorChanged += OnWebViewZoomFactorChanged;
            _webView.KeyDown += OnWebViewKeyDown;

            Controls.Add(_webView);
            Controls.Add(_toolbar);
            _webView.BringToFront();
        }

        private void BuildTrayIcon()
        {
            DarkMenuRenderer renderer = new DarkMenuRenderer(_activeTheme);
            _trayMenu = new ContextMenuStrip();
            _trayMenu.Renderer = renderer;

            _miTrayShowHide = new ToolStripMenuItem("Show / Hide");
            _miTrayShowHide.Click += delegate { ToggleWindowVisibility(); };

            _miTrayPlayPause = new ToolStripMenuItem("Play / Pause");
            _miTrayPlayPause.Click += delegate { TogglePlayPause(); };

            ToolStripMenuItem miTrayNext = new ToolStripMenuItem("Next");
            miTrayNext.Click += delegate { NextTrack(); };

            ToolStripMenuItem miTrayPrev = new ToolStripMenuItem("Previous");
            miTrayPrev.Click += delegate { PrevTrack(); };

            ToolStripMenuItem miTrayLyricsPage = new ToolStripMenuItem("Open Lyrics Page");
            miTrayLyricsPage.Click += delegate { OpenLyricsPage(); };

            ToolStripMenuItem miTrayMyWave = new ToolStripMenuItem("\u041E\u0442\u043A\u0440\u044B\u0442\u044C \u041C\u043E\u044E \u0432\u043E\u043B\u043D\u0443");
            miTrayMyWave.Click += delegate { OpenMyWave(); };

            _miTrayTheme = new ToolStripMenuItem("Theme");
            _miTrayTheme.DropDown.Renderer = renderer;
            PopulateThemeMenuItems(_miTrayTheme.DropDownItems);

            _miTrayTopMost = new ToolStripMenuItem("Always on Top");
            _miTrayTopMost.Click += delegate { ToggleAlwaysOnTop(); };

            _miTrayCloseToTray = new ToolStripMenuItem("Close to Tray");
            _miTrayCloseToTray.Click += delegate { ToggleCloseToTray(); };

            _miTrayBypass = new ToolStripMenuItem("Bypass DPI (No VPN)");
            _miTrayBypass.Click += delegate { ToggleDpiBypass(); };

            ToolStripMenuItem miTrayExit = new ToolStripMenuItem("Exit");
            miTrayExit.Click += delegate { ExitApplication(); };

            _trayMenu.Items.Add(_miTrayShowHide);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(_miTrayPlayPause);
            _trayMenu.Items.Add(miTrayNext);
            _trayMenu.Items.Add(miTrayPrev);
            _trayMenu.Items.Add(miTrayMyWave);
            _trayMenu.Items.Add(miTrayLyricsPage);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(_miTrayTheme);
            _trayMenu.Items.Add(_miTrayTopMost);
            _trayMenu.Items.Add(_miTrayCloseToTray);
            _trayMenu.Items.Add(_miTrayBypass);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(miTrayExit);

            _trayIcon = new NotifyIcon();
            _trayIcon.Text = "SoundCloud";
            if (_appIcon != null)
            {
                _trayIcon.Icon = _appIcon;
            }
            _trayIcon.ContextMenuStrip = _trayMenu;
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate { ShowAndFocusWindow(); };
        }

        private void PopulateThemeMenuItems(ToolStripItemCollection items)
        {
            ThemeDefinition[] themes = ThemeCatalog.All;
            for (int i = 0; i < themes.Length; i++)
            {
                ThemeDefinition theme = themes[i];
                string themeId = theme.Id;
                ToolStripMenuItem item = new ToolStripMenuItem(theme.DisplayName);
                item.Tag = themeId;
                item.Click += delegate
                {
                    SetTheme(themeId);
                };
                items.Add(item);
                _themeMenuItems.Add(item);
            }
        }

        private async void OnFormLoad(object sender, EventArgs e)
        {
            StartPipeServer();

            try
            {
                string browserArgs = "--disable-features=CalculateNativeWinOcclusion,IntensiveWakeUpThrottling,UseEcoQoSForBackgroundProcess,Translate --disable-background-timer-throttling --disable-backgrounding-occluded-windows --disable-renderer-backgrounding --autoplay-policy=no-user-gesture-required --disable-quic";
                try
                {
                    _bypassProxy = BypassProxy.Start(BypassConfig.FromSettings(_settings));
                    browserArgs = _bypassProxy.GetWebView2BrowserArgs();
                    if (_settings.AutoRegionUnlock && string.IsNullOrEmpty(_settings.CustomProxy))
                    {
                        StartAutoRegionUnlock(true);
                    }
                }
                catch
                {
                    _bypassProxy = null;
                }

                CoreWebView2EnvironmentOptions options = new CoreWebView2EnvironmentOptions(browserArgs);
                _env = await CoreWebView2Environment.CreateAsync(null, AppSettings.UserDataFolder, options);
                await _webView.EnsureCoreWebView2Async(_env);

                CoreWebView2 core = _webView.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled = true;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreDevToolsEnabled = true;

                await core.AddScriptToExecuteOnDocumentCreatedAsync(WebBridge.InitScript);
                await core.AddScriptToExecuteOnDocumentCreatedAsync(CustomThemeStudioBridge.InitScript);
                await core.AddScriptToExecuteOnDocumentCreatedAsync(AudioFxBridge.InitScript);
                await core.AddScriptToExecuteOnDocumentCreatedAsync(LyricsBridge.InitScript);

                core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
                core.WebResourceRequested += OnCoreWebResourceRequested;
                core.WebMessageReceived += OnCoreWebMessageReceived;
                core.NewWindowRequested += OnCoreNewWindowRequested;
                core.NavigationCompleted += OnCoreNavigationCompleted;
                core.HistoryChanged += OnCoreHistoryChanged;

                HookControllerAccelerator();

                _webView.ZoomFactor = _settings.ZoomFactor;
                _webReady = true;

                string startUrl = Program.IsValidSoundCloudUrl(_pendingUrl) ? _pendingUrl : _settings.HomeUrl;
                _pendingUrl = null;
                core.Navigate(startUrl);
                UpdateNavButtons();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Failed to initialize WebView2 Runtime.\n\n" + ex.Message,
                    "SoundCloud Desktop",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void HookControllerAccelerator()
        {
            try
            {
                FieldInfo field = typeof(WebView2).GetField("_coreWebView2Controller", BindingFlags.Instance | BindingFlags.NonPublic);
                if (field != null)
                {
                    CoreWebView2Controller controller = field.GetValue(_webView) as CoreWebView2Controller;
                    if (controller != null)
                    {
                        _controller = controller;
                        _controller.AcceleratorKeyPressed += OnControllerAcceleratorKeyPressed;
                    }
                }
            }
            catch
            {
                // Fallback to WebView2.KeyDown
            }
        }

        private void OnControllerAcceleratorKeyPressed(object sender, CoreWebView2AcceleratorKeyPressedEventArgs e)
        {
            if (e.KeyEventKind != CoreWebView2KeyEventKind.KeyDown &&
                e.KeyEventKind != CoreWebView2KeyEventKind.SystemKeyDown)
            {
                return;
            }

            Keys key = (Keys)e.VirtualKey;
            Keys modifiers = Control.ModifierKeys;
            Keys combined = key | modifiers;

            if (HandleShortcut(combined))
            {
                e.Handled = true;
            }
        }

        private void OnWebViewKeyDown(object sender, KeyEventArgs e)
        {
            if (HandleShortcut(e.KeyData))
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        private bool HandleShortcut(Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Y))
            {
                if (PassDebounce()) ToggleLyrics();
                return true;
            }
            if (keyData == (Keys.Control | Keys.M))
            {
                if (PassDebounce()) ToggleMiniMode();
                return true;
            }
            if (keyData == (Keys.Control | Keys.H))
            {
                if (PassDebounce()) ToggleToolbar();
                return true;
            }
            if (keyData == Keys.F11)
            {
                if (PassDebounce()) ToggleFullscreen();
                return true;
            }
            if (keyData == Keys.F5 || keyData == (Keys.Control | Keys.R))
            {
                ReloadPage();
                return true;
            }
            if (keyData == (Keys.Alt | Keys.Left))
            {
                GoBack();
                return true;
            }
            if (keyData == (Keys.Alt | Keys.Right))
            {
                GoForward();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Oemplus) || keyData == (Keys.Control | Keys.Add))
            {
                AdjustZoom(0.1);
                return true;
            }
            if (keyData == (Keys.Control | Keys.OemMinus) || keyData == (Keys.Control | Keys.Subtract))
            {
                AdjustZoom(-0.1);
                return true;
            }
            if (keyData == (Keys.Control | Keys.D0) || keyData == (Keys.Control | Keys.NumPad0))
            {
                SetZoom(1.0);
                return true;
            }
            return false;
        }

        private bool PassDebounce()
        {
            int now = Environment.TickCount;
            if (unchecked(now - _lastToggleTick) < 160)
            {
                return false;
            }
            _lastToggleTick = now;
            return true;
        }

        private void OnCoreNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            ApplyPageModes();
            UpdateNavButtons();
        }

        private void OnCoreHistoryChanged(object sender, object e)
        {
            UpdateNavButtons();
        }

        private void OnCoreWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                string raw = e.TryGetWebMessageAsString();
                if (string.IsNullOrWhiteSpace(raw)) return;

                Dictionary<string, object> msg = _json.Deserialize<Dictionary<string, object>>(raw);
                if (msg == null) return;

                string msgType = GetString(msg, "type");
                if (string.Equals(msgType, "playerState", StringComparison.Ordinal))
                {
                    HandlePlayerStateMessage(msg);
                }
                else if (string.Equals(msgType, "lyricsRequest", StringComparison.Ordinal))
                {
                    string lkey = GetString(msg, "key");
                    string lartist = GetString(msg, "artist");
                    string ltitle = GetString(msg, "title");
                    string prefProvider = _settings.LyricsProvider;
                    string ymToken = _settings.YandexMusicToken;
                    double ldur = 0;
                    try { if (msg.ContainsKey("duration") && msg["duration"] != null) ldur = Convert.ToDouble(msg["duration"], CultureInfo.InvariantCulture); } catch { }
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        string res;
                        try { res = LyricsService.Fetch(lartist, ltitle, ldur, prefProvider, ymToken); }
                        catch { res = "{\"found\":false}"; }
                        try
                        {
                            string js = "window.__scLyrics&&window.__scLyrics.onData(" + _json.Serialize(lkey) + "," + res + ");";
                            BeginInvoke((MethodInvoker)delegate { RunScript(js); });
                        }
                        catch { }
                    });
                }
                else if (string.Equals(msgType, "openExternal", StringComparison.Ordinal))
                {
                    string extUrl = GetString(msg, "url");
                    if (!string.IsNullOrWhiteSpace(extUrl) && extUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    {
                        OpenExternalUrl(extUrl);
                    }
                }
                else if (string.Equals(msgType, "openLyricsSettings", StringComparison.Ordinal))
                {
                    BeginInvoke((MethodInvoker)delegate { ShowYandexTokenDialog(); });
                }
                else if (string.Equals(msgType, "openRegionSettings", StringComparison.Ordinal))
                {
                    BeginInvoke((MethodInvoker)delegate { ShowCustomProxyDialog(); });
                }
                else if (string.Equals(msgType, "setLyricsProvider", StringComparison.Ordinal))
                {
                    string prov = GetString(msg, "provider");
                    BeginInvoke((MethodInvoker)delegate { SetLyricsProvider(prov); });
                }
                else if (string.Equals(msgType, "setTheme", StringComparison.Ordinal))
                {
                    string reqThemeId = GetString(msg, "themeId");
                    if (!string.IsNullOrWhiteSpace(reqThemeId))
                    {
                        BeginInvoke((MethodInvoker)delegate { SetTheme(reqThemeId); });
                    }
                }
                else if (string.Equals(msgType, "setToolbarStyle", StringComparison.Ordinal))
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        bool doReset = false;
                        if (msg.ContainsKey("reset") && msg["reset"] is bool) doReset = (bool)msg["reset"];
                        if (doReset)
                        {
                            _settings.ToolbarHeight = 0;
                            _settings.ToolbarBgColor = "";
                            _settings.ToolbarSize = "M";
                        }
                        else
                        {
                            if (msg.ContainsKey("height") && msg["height"] != null)
                            {
                                try
                                {
                                    int h = Convert.ToInt32(msg["height"], CultureInfo.InvariantCulture);
                                    _settings.ToolbarHeight = AppSettings.NormalizeToolbarHeight(h);
                                }
                                catch { }
                            }
                            if (msg.ContainsKey("bgColor"))
                            {
                                string bg = GetString(msg, "bgColor");
                                _settings.ToolbarBgColor = AppSettings.NormalizeHexColor(bg);
                            }
                            if (msg.ContainsKey("size"))
                            {
                                string sz = GetString(msg, "size");
                                if (!string.IsNullOrWhiteSpace(sz))
                                {
                                    _settings.ToolbarSize = AppSettings.NormalizeToolbarSize(sz);
                                }
                            }
                        }
                        ApplyToolbarCustomization();
                        _settings.Save();
                    });
                }
                else if (string.Equals(msgType, "openToolbarCustomize", StringComparison.Ordinal))
                {
                    BeginInvoke((MethodInvoker)delegate { OnEditToolbarClick(null, EventArgs.Empty); });
                }
                else if (string.Equals(msgType, "autoUnlockRegion", StringComparison.Ordinal))
                {
                    StartAutoRegionUnlock(false);
                }
                else if (string.Equals(msgType, "checkRegion", StringComparison.Ordinal))
                {
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        BypassProxy.RegionCheckResult res = BypassProxy.CheckExitRegion(null);
                        EmitRegionStatus(res.Ok, res.Country, res.Ip, res.Unrestricted, res.Error, _settings.CustomProxy);
                    });
                }
                else if (string.Equals(msgType, "searchUnblockedTrack", StringComparison.Ordinal))
                {
                    object reqIdObj = msg.ContainsKey("requestId")
                        ? msg["requestId"]
                        : (msg.ContainsKey("id") ? msg["id"] : null);
                    string uArtist = GetString(msg, "artist");
                    string uTitle = GetString(msg, "title");
                    string uClientId = GetString(msg, "clientId");
                    if (string.IsNullOrEmpty(uClientId)) uClientId = GetString(msg, "client_id");
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        Dictionary<string, object> resDict = BypassProxy.SearchUnblockedScTrackObject(uArtist, uTitle, uClientId);
                        resDict["requestId"] = reqIdObj;
                        try
                        {
                            string payloadJson = new JavaScriptSerializer().Serialize(resDict);
                            string js = "window.__scUnblockResult&&window.__scUnblockResult(" + payloadJson + ");";
                            if (!IsDisposed)
                            {
                                BeginInvoke((MethodInvoker)delegate { RunScript(js); });
                            }
                        }
                        catch
                        {
                        }
                    });
                }
                else if (string.Equals(msgType, "lyricsState", StringComparison.Ordinal))
                {
                    SetLyricsState(GetBool(msg, "open"), GetBool(msg, "pageOpen"));
                }
                else if (string.Equals(msgType, "nav", StringComparison.Ordinal))
                {
                    string action = GetString(msg, "action");
                    if (string.Equals(action, "back", StringComparison.Ordinal))
                    {
                        GoBack();
                    }
                    else if (string.Equals(action, "forward", StringComparison.Ordinal))
                    {
                        GoForward();
                    }
                }
                else if (string.Equals(msgType, "shortcut", StringComparison.Ordinal))
                {
                    string action = GetString(msg, "action");
                    if (string.Equals(action, "toggleMini", StringComparison.Ordinal))
                    {
                        if (PassDebounce()) ToggleMiniMode();
                    }
                    else if (string.Equals(action, "toggleToolbar", StringComparison.Ordinal))
                    {
                        if (PassDebounce()) ToggleToolbar();
                    }
                    else if (string.Equals(action, "toggleFullscreen", StringComparison.Ordinal))
                    {
                        if (PassDebounce()) ToggleFullscreen();
                    }
                }
            }
            catch
            {
                // Ignore malformed messages from page
            }
        }

        private void HandlePlayerStateMessage(Dictionary<string, object> msg)
        {
            bool playing = GetBool(msg, "playing");
            string title = GetString(msg, "title");
            string artist = GetString(msg, "artist");
            string trackUrl = GetString(msg, "trackUrl");
            string artworkUrl = GetString(msg, "artworkUrl");
            string pageUrl = GetString(msg, "pageUrl");
            double positionSec = GetDouble(msg, "positionSec");
            double durationSec = GetDouble(msg, "durationSec");

            _isPlaying = playing;
            if (_discordRpc != null)
            {
                _discordRpc.Update(title, artist, artworkUrl, playing, positionSec, durationSec);
            }
            if (!string.IsNullOrWhiteSpace(trackUrl))
            {
                _currentTrackUrl = trackUrl.Trim();
            }
            else if (!string.IsNullOrWhiteSpace(pageUrl))
            {
                _currentTrackUrl = pageUrl.Trim();
            }

            string display;
            if (!string.IsNullOrWhiteSpace(artist) && !string.IsNullOrWhiteSpace(title))
            {
                display = artist.Trim() + " \u2014 " + title.Trim();
            }
            else if (!string.IsNullOrWhiteSpace(title))
            {
                display = title.Trim();
            }
            else
            {
                display = "";
            }

            string prefix = _isPlaying ? "\u25B6 " : "";
            if (!string.IsNullOrEmpty(display))
            {
                Text = prefix + display + " \u2014 SoundCloud";
                _nowPlayingText = display;
                if (_trayIcon != null)
                {
                    _trayIcon.Text = Truncate(prefix + display, 63);
                }
            }
            else
            {
                Text = "SoundCloud";
                _nowPlayingText = "SoundCloud";
                if (_trayIcon != null)
                {
                    _trayIcon.Text = "SoundCloud";
                }
            }

            if (!_copiedFlashActive)
            {
                _lblNowPlaying.Text = _nowPlayingText;
                _lblNowPlaying.ForeColor = !string.IsNullOrEmpty(display) ? _activeTheme.TextPrimary : _activeTheme.TextMuted;
            }

            _btnPlayPause.Text = _isPlaying ? "\u275A\u275A" : "\u25B6";
            _btnPlayPause.ForeColor = _isPlaying ? _activeTheme.AccentColor : _activeTheme.TextPrimary;
            if (_miTrayPlayPause != null)
            {
                _miTrayPlayPause.Text = _isPlaying ? "Pause" : "Play";
            }
        }

        private void OnCoreNewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            string uriText = e.Uri;
            Uri uri;
            if (string.IsNullOrWhiteSpace(uriText) || !Uri.TryCreate(uriText, UriKind.Absolute, out uri))
            {
                e.Handled = true;
                return;
            }

            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                e.Handled = true;
                return;
            }

            if (IsInAppOrAuthHost(uri.Host) && _env != null)
            {
                e.Handled = true;
                CoreWebView2Deferral deferral = e.GetDeferral();
                bool completed = false;
                AuthPopupForm popup = new AuthPopupForm(_env, _appIcon, _activeTheme, delegate(CoreWebView2 core)
                {
                    if (completed) return;
                    completed = true;
                    try
                    {
                        e.NewWindow = core;
                    }
                    finally
                    {
                        deferral.Complete();
                    }
                });
                popup.FormClosed += delegate
                {
                    if (!completed)
                    {
                        completed = true;
                        try { deferral.Complete(); } catch { }
                    }
                };
                popup.Show(this);
            }
            else
            {
                e.Handled = true;
                OpenExternalUrl(uriText);
            }
        }

        private static bool IsInAppOrAuthHost(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;
            string[] allowedRoots = new string[]
            {
                "soundcloud.com",
                "sndcdn.com",
                "accounts.google.com",
                "appleid.apple.com",
                "facebook.com",
                "login.live.com",
                "login.microsoftonline.com",
                "twitter.com",
                "x.com",
                "github.com",
                "recaptcha.net",
                "challenges.cloudflare.com"
            };

            for (int i = 0; i < allowedRoots.Length; i++)
            {
                string root = allowedRoots[i];
                if (string.Equals(host, root, StringComparison.OrdinalIgnoreCase) ||
                    host.EndsWith("." + root, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static void OpenExternalUrl(string url)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(url);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch
            {
            }
        }

        private void OnCoreWebResourceRequested(object sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            if (_settings == null || !_settings.BlockAds || _env == null) return;
            string rawUri = e.Request != null ? e.Request.Uri : null;
            if (string.IsNullOrEmpty(rawUri)) return;

            Uri uri;
            if (!Uri.TryCreate(rawUri, UriKind.Absolute, out uri)) return;

            bool isSoundCloudApi;
            if (!IsBlockedAdRequest(uri, out isSoundCloudApi)) return;

            try
            {
                if (isSoundCloudApi)
                {
                    byte[] payload = Encoding.UTF8.GetBytes("{\"collection\":[],\"ads\":[],\"next_href\":null}");
                    MemoryStream stream = new MemoryStream(payload);
                    e.Response = _env.CreateWebResourceResponse(
                        stream,
                        200,
                        "OK",
                        "Content-Type: application/json\r\nAccess-Control-Allow-Origin: https://soundcloud.com");
                }
                else
                {
                    e.Response = _env.CreateWebResourceResponse(null, 403, "Blocked", "");
                }
            }
            catch
            {
            }
        }

        private static bool IsBlockedAdRequest(Uri uri, out bool isSoundCloudApi)
        {
            isSoundCloudApi = false;
            string host = uri.Host ?? "";
            string pathAndQuery = (uri.AbsolutePath + uri.Query) ?? "";

            string[] blockedAdHosts = new string[]
            {
                "ads.soundcloud.com",
                "audio-ads.soundcloud.com",
                "ad-delivery.soundcloud.com",
                "ads-api.soundcloud.com",
                "promoted.soundcloud.com",
                "eventlogger.soundcloud.com",
                "adswizz.com",
                "2mdn.net",
                "doubleclick.net",
                "googlesyndication.com",
                "googleadservices.com",
                "googletagservices.com",
                "googletagmanager.com",
                "google-analytics.com",
                "imasdk.googleapis.com",
                "pagead2.googlesyndication.com",
                "adservice.google.com",
                "innovid.com",
                "serving-sys.com",
                "flashtalking.com",
                "adsrvr.org",
                "adnxs.com",
                "rubiconproject.com",
                "pubmatic.com",
                "openx.net",
                "criteo.com",
                "criteo.net",
                "taboola.com",
                "outbrain.com",
                "scorecardresearch.com",
                "quantserve.com",
                "moatads.com",
                "doubleverify.com",
                "adsafeprotected.com",
                "amazon-adsystem.com",
                "branch.io",
                "app.link",
                "krxd.net",
                "demdex.net",
                "omtrdc.net",
                "rlcdn.com",
                "casalemedia.com",
                "33across.com",
                "indexww.com",
                "sharethrough.com",
                "smartadserver.com",
                "yieldmo.com",
                "spotxchange.com",
                "teads.tv",
                "bidswitch.net",
                "ads-twitter.com",
                "analytics.twitter.com"
            };

            if (HostMatchesAny(host, blockedAdHosts))
            {
                isSoundCloudApi = host.EndsWith("soundcloud.com", StringComparison.OrdinalIgnoreCase);
                return true;
            }

            string[] soundCloudApiHosts = new string[]
            {
                "api-v2.soundcloud.com",
                "api.soundcloud.com",
                "api-mobi.soundcloud.com"
            };

            if (HostMatchesAny(host, soundCloudApiHosts))
            {
                string path = uri.AbsolutePath ?? "";
                if (path.IndexOf("/ads", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf("/audio-ads", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf("/video-ads", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf("/visual-ads", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf("/vast", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf("/promoted", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf("/commercials", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf("/monetization/ads", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf("/monetization/offers", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf("/me/upsell", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf("/upsell", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf("/sponsored", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    pathAndQuery.IndexOf("ad_urn=", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    pathAndQuery.IndexOf("ad_id=", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    pathAndQuery.IndexOf("promoted_by=", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    isSoundCloudApi = true;
                    return true;
                }
            }

            return false;
        }

        private static bool HostMatchesAny(string host, string[] roots)
        {
            if (string.IsNullOrEmpty(host) || roots == null) return false;
            for (int i = 0; i < roots.Length; i++)
            {
                string root = roots[i];
                if (string.Equals(host, root, StringComparison.OrdinalIgnoreCase) ||
                    host.EndsWith("." + root, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private void ApplyPageModes()
        {
            if (!_webReady || _webView == null || _webView.CoreWebView2 == null) return;
            string cleanArg = _settings.HideUpsellBanners ? "true" : "false";
            string adArg = _settings.BlockAds ? "true" : "false";
            string miniArg = _isMiniMode ? "true" : "false";
            string themeId = _activeTheme != null ? _activeTheme.Id : "original";
            string escapedThemeId = EscapeJsString(themeId);
            string aq = EscapeJsString(AppSettings.NormalizeAudioQuality(_settings.AudioQuality));
            string bgDataUri = string.Equals(themeId, "custom", StringComparison.OrdinalIgnoreCase) ? EscapeJsString(GetCustomBgDataUri()) : "";
            string dynAccentArg = _settings.DynamicCoverAccent ? "true" : "false";
            string bgDim = Math.Max(0, Math.Min(90, _settings.CustomBgDim)).ToString(CultureInfo.InvariantCulture);
            string bgBlur = Math.Max(0, Math.Min(24, _settings.CustomBgBlur)).ToString(CultureInfo.InvariantCulture);
            string script = "if (window.__scDesktop) { window.__scDesktop.setCleanMode(" + cleanArg + "); if (window.__scDesktop.setAdBlock) window.__scDesktop.setAdBlock(" + adArg + "); window.__scDesktop.setMiniMode(" + miniArg + "); if (window.__scDesktop.setTheme) window.__scDesktop.setTheme(\"" + escapedThemeId + "\"); if (window.__scDesktop.setCustomBg) window.__scDesktop.setCustomBg(\"" + bgDataUri + "\", " + bgDim + ", " + bgBlur + "); if (window.__scDesktop.setDynamicCoverAccent) window.__scDesktop.setDynamicCoverAccent(" + dynAccentArg + "); if (window.__scDesktop.setAudioQuality) window.__scDesktop.setAudioQuality(\"" + aq + "\"); }";
            RunScript(script);
            EmitToolbarState();
        }

        private Color GetEffectiveToolbarBg()
        {
            string hex = AppSettings.NormalizeHexColor(_settings != null ? _settings.ToolbarBgColor : "");
            if (!string.IsNullOrEmpty(hex))
            {
                try { return ColorTranslator.FromHtml(hex); } catch { }
            }
            return _activeTheme != null ? _activeTheme.ToolbarBg : Color.FromArgb(20, 20, 24);
        }

        private void EmitToolbarState()
        {
            if (!_webReady || _webView == null || _webView.CoreWebView2 == null || _settings == null) return;
            string sz = AppSettings.NormalizeToolbarSize(_settings.ToolbarSize);
            int customH = AppSettings.NormalizeToolbarHeight(_settings.ToolbarHeight);
            int effH = _toolbar != null ? _toolbar.Height : (sz == "S" ? 32 : (sz == "L" ? 46 : 38));
            string normHex = AppSettings.NormalizeHexColor(_settings.ToolbarBgColor);
            bool bgEnabled = !string.IsNullOrEmpty(normHex);
            Color fallbackBg = _activeTheme != null ? _activeTheme.ToolbarBg : Color.FromArgb(20, 20, 24);
            string displayHex = bgEnabled
                ? normHex
                : string.Format(CultureInfo.InvariantCulture, "#{0:x2}{1:x2}{2:x2}", fallbackBg.R, fallbackBg.G, fallbackBg.B);
            string js = "window.__scToolbarState={height:" + effH.ToString(CultureInfo.InvariantCulture)
                + ",customHeight:" + customH.ToString(CultureInfo.InvariantCulture)
                + ",bgEnabled:" + (bgEnabled ? "true" : "false")
                + ",bgColor:\"" + EscapeJsString(displayHex) + "\""
                + ",size:\"" + EscapeJsString(sz) + "\"};";
            RunScript(js);
        }

        private static string EscapeJsString(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("'", "\\'")
                .Replace("\r", "\\r")
                .Replace("\n", "\\n");
        }

        private void RunScript(string script)
        {
            try
            {
                if (_webReady && _webView != null && _webView.CoreWebView2 != null)
                {
                    _webView.CoreWebView2.ExecuteScriptAsync(script);
                }
            }
            catch
            {
            }
        }

        private void UpdateNavButtons()
        {
            bool ready = _webReady && _webView != null && _webView.CoreWebView2 != null;
            _btnBack.Enabled = ready && _webView.CoreWebView2.CanGoBack;
            _btnForward.Enabled = ready && _webView.CoreWebView2.CanGoForward;
            Color primary = _activeTheme != null ? _activeTheme.TextPrimary : Color.FromArgb(232, 232, 232);
            Color muted = _activeTheme != null ? _activeTheme.TextMuted : Color.FromArgb(156, 156, 156);
            _btnBack.ForeColor = _btnBack.Enabled ? primary : muted;
            _btnForward.ForeColor = _btnForward.Enabled ? primary : muted;
        }

        private void GoBack()
        {
            if (_webReady && _webView != null && _webView.CoreWebView2 != null && _webView.CoreWebView2.CanGoBack)
            {
                _webView.CoreWebView2.GoBack();
            }
        }

        private void GoForward()
        {
            if (_webReady && _webView != null && _webView.CoreWebView2 != null && _webView.CoreWebView2.CanGoForward)
            {
                _webView.CoreWebView2.GoForward();
            }
        }

        private void ReloadPage()
        {
            _isLyricsOpen = false;
            UpdateUiState();
            if (_webReady && _webView != null && _webView.CoreWebView2 != null)
            {
                _webView.CoreWebView2.Reload();
            }
        }

        private void NavigateTo(string url)
        {
            SetLyricsState(false, false);
            if (_webReady && _webView != null && _webView.CoreWebView2 != null)
            {
                _webView.CoreWebView2.Navigate(url);
            }
            else
            {
                _pendingUrl = url;
            }
        }

        private void PrevTrack()
        {
            RunScript("if (window.__scDesktop) window.__scDesktop.prev();");
        }

        private void TogglePlayPause()
        {
            RunScript("if (window.__scDesktop) window.__scDesktop.togglePlay();");
        }

        private void NextTrack()
        {
            RunScript("if (window.__scDesktop) window.__scDesktop.next();");
        }

        private void ToggleAudioFx()
        {
            RunScript("if (window.__awToggleAudioFx) window.__awToggleAudioFx();");
        }

        private void ToggleLikeTrack()
        {
            RunScript("if (window.__awToggleLike) window.__awToggleLike(); else if (window.__scDesktop && window.__scDesktop.toggleLike) window.__scDesktop.toggleLike();");
        }

        private void ToggleDiscordRpc()
        {
            _settings.DiscordRpcEnabled = !_settings.DiscordRpcEnabled;
            if (_discordRpc != null)
            {
                _discordRpc.SetEnabled(_settings.DiscordRpcEnabled);
            }
            UpdateUiState();
            _settings.Save();
        }

        private void RegisterGlobalHotkeys()
        {
            if (_hotkeysRegistered || !IsHandleCreated || _settings == null || !_settings.GlobalHotkeysEnabled) return;
            const uint MOD_ALT = 0x0001;
            const uint MOD_CONTROL = 0x0002;
            const uint MOD_NOREPEAT = 0x4000;
            uint mods = MOD_CONTROL | MOD_ALT | MOD_NOREPEAT;

            NativeMethods.RegisterHotKey(Handle, HK_PLAY_PAUSE, mods, (uint)Keys.Space);
            NativeMethods.RegisterHotKey(Handle, HK_NEXT, mods, (uint)Keys.Right);
            NativeMethods.RegisterHotKey(Handle, HK_PREV, mods, (uint)Keys.Left);
            NativeMethods.RegisterHotKey(Handle, HK_LIKE, mods, (uint)Keys.L);
            NativeMethods.RegisterHotKey(Handle, HK_MINI, mods, (uint)Keys.M);
            NativeMethods.RegisterHotKey(Handle, HK_AUDIO_FX, mods, (uint)Keys.E);
            NativeMethods.RegisterHotKey(Handle, HK_CLUTCH, mods, (uint)Keys.C);
            _hotkeysRegistered = true;
        }

        private void UnregisterGlobalHotkeys()
        {
            if (!_hotkeysRegistered || !IsHandleCreated) return;
            NativeMethods.UnregisterHotKey(Handle, HK_PLAY_PAUSE);
            NativeMethods.UnregisterHotKey(Handle, HK_NEXT);
            NativeMethods.UnregisterHotKey(Handle, HK_PREV);
            NativeMethods.UnregisterHotKey(Handle, HK_LIKE);
            NativeMethods.UnregisterHotKey(Handle, HK_MINI);
            NativeMethods.UnregisterHotKey(Handle, HK_AUDIO_FX);
            NativeMethods.UnregisterHotKey(Handle, HK_CLUTCH);
            _hotkeysRegistered = false;
        }

        private void DispatchGlobalHotkey(int id)
        {
            switch (id)
            {
                case HK_PLAY_PAUSE: TogglePlayPause(); break;
                case HK_NEXT: NextTrack(); break;
                case HK_PREV: PrevTrack(); break;
                case HK_LIKE: ToggleLikeTrack(); break;
                case HK_MINI: if (PassDebounce()) ToggleMiniMode(); break;
                case HK_AUDIO_FX: ToggleAudioFx(); break;
                case HK_CLUTCH: RunScript("if (window.__awToggleClutch) window.__awToggleClutch();"); break;
            }
        }

        private void ToggleToolbar()
        {
            if (_isMiniMode || _isFullscreen) return;
            _settings.ShowToolbar = !_settings.ShowToolbar;
            UpdateUiState();
            _settings.Save();
        }

        private void ToggleAlwaysOnTop()
        {
            _settings.AlwaysOnTop = !_settings.AlwaysOnTop;
            if (!_isMiniMode)
            {
                TopMost = _settings.AlwaysOnTop;
            }
            UpdateUiState();
            _settings.Save();
        }

        private void ToggleCleanMode()
        {
            bool next = !(_settings.BlockAds || _settings.HideUpsellBanners);
            _settings.BlockAds = next;
            _settings.HideUpsellBanners = next;
            ApplyPageModes();
            UpdateUiState();
            _settings.Save();
        }

        private void ToggleCloseToTray()
        {
            _settings.CloseToTray = !_settings.CloseToTray;
            UpdateUiState();
            _settings.Save();
        }

        private void ToggleMiniMode()
        {
            if (_isFullscreen)
            {
                ToggleFullscreen();
            }

            if (!_isMiniMode)
            {
                _normalWindowState = WindowState;
                _normalBounds = (WindowState == FormWindowState.Normal) ? Bounds : RestoreBounds;

                _isMiniMode = true;
                if (WindowState == FormWindowState.Maximized)
                {
                    WindowState = FormWindowState.Normal;
                }

                MinimumSize = new Size(360, 110);
                MaximizeBox = false;
                TopMost = true;
                Size = new Size(480, 148);
                EnsureWindowOnScreen();
                RunScript("if (window.__scDesktop) window.__scDesktop.setMiniMode(true);");
            }
            else
            {
                _isMiniMode = false;
                RunScript("if (window.__scDesktop) window.__scDesktop.setMiniMode(false);");

                MinimumSize = new Size(420, 140);
                MaximizeBox = true;
                TopMost = _settings.AlwaysOnTop;
                Bounds = _normalBounds;
                WindowState = _normalWindowState;
            }

            UpdateUiState();
        }

        private void ToggleFullscreen()
        {
            if (_isMiniMode)
            {
                ToggleMiniMode();
            }

            if (!_isFullscreen)
            {
                _fsSavedWindowState = WindowState;
                _fsSavedBounds = (WindowState == FormWindowState.Normal) ? Bounds : RestoreBounds;
                _isFullscreen = true;

                FormBorderStyle = FormBorderStyle.None;
                if (WindowState == FormWindowState.Maximized)
                {
                    WindowState = FormWindowState.Normal;
                }
                WindowState = FormWindowState.Maximized;
            }
            else
            {
                _isFullscreen = false;
                ApplyWindowChrome();
                WindowState = _fsSavedWindowState;
                if (_fsSavedWindowState == FormWindowState.Normal)
                {
                    Bounds = _fsSavedBounds;
                }
                ApplyWindowChrome();
            }

            UpdateUiState();
        }

        private void EnsureWindowOnScreen()
        {
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            int x = Math.Max(wa.Left, Math.Min(Left, wa.Right - Width));
            int y = Math.Max(wa.Top, Math.Min(Top, wa.Bottom - Height));
            Location = new Point(x, y);
        }

        private void AdjustZoom(double delta)
        {
            SetZoom(_settings.ZoomFactor + delta);
        }

        private void SetZoom(double factor)
        {
            double clamped = Math.Max(0.5, Math.Min(2.0, Math.Round(factor, 2)));
            _settings.ZoomFactor = clamped;
            if (_webView != null)
            {
                _webView.ZoomFactor = clamped;
            }
            _settings.Save();
        }

        private void OnWebViewZoomFactorChanged(object sender, EventArgs e)
        {
            if (_webView != null)
            {
                double clamped = Math.Max(0.5, Math.Min(2.0, Math.Round(_webView.ZoomFactor, 2)));
                _settings.ZoomFactor = clamped;
            }
        }

        private void OnThemeButtonClick(object sender, EventArgs e)
        {
            UpdateThemeMenuChecks();
            _themeMenu.Show(_btnTheme, new Point(0, _btnTheme.Height));
        }

        private void OnSettingsButtonClick(object sender, EventArgs e)
        {
            UpdateUiState();
            _settingsMenu.Show(_btnSettings, new Point(0, _btnSettings.Height));
        }

        private void OnNowPlayingClick(object sender, EventArgs e)
        {
            if (_suppressNowPlayingClick)
            {
                _suppressNowPlayingClick = false;
                return;
            }
            CopyCurrentTrackUrl();
        }

        private void AttachToolbarDragHandlers(Control ctrl, bool isNowPlaying)
        {
            ctrl.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && _settings.Borderless && !_isFullscreen)
                {
                    _dragPending = true;
                    _dragDownScreen = ctrl.PointToScreen(e.Location);
                }
            };
            ctrl.MouseMove += delegate(object sender, MouseEventArgs e)
            {
                if (!_dragPending || e.Button != MouseButtons.Left || !_settings.Borderless || _isFullscreen)
                {
                    return;
                }
                Point cur = ctrl.PointToScreen(e.Location);
                if (Math.Abs(cur.X - _dragDownScreen.X) > 4 || Math.Abs(cur.Y - _dragDownScreen.Y) > 4)
                {
                    _dragPending = false;
                    if (isNowPlaying) _suppressNowPlayingClick = true;
                    if (WindowState == FormWindowState.Maximized)
                    {
                        int normW = (_normalBounds.Width >= 420) ? _normalBounds.Width : 1024;
                        int normH = (_normalBounds.Height >= 140) ? _normalBounds.Height : 720;
                        WindowState = FormWindowState.Normal;
                        ApplyWindowChrome();
                        int nx = Math.Max(0, cur.X - normW / 2);
                        int ny = Math.Max(0, cur.Y - 16);
                        Bounds = new Rectangle(nx, ny, normW, normH);
                    }
                    NativeMethods.ReleaseCapture();
                    NativeMethods.SendMessage(Handle, NativeMethods.WM_NCLBUTTONDOWN, new IntPtr(NativeMethods.HTCAPTION), IntPtr.Zero);
                }
            };
            ctrl.MouseUp += delegate
            {
                _dragPending = false;
            };
            ctrl.DoubleClick += delegate
            {
                if (_settings.Borderless && !_isFullscreen && !_isMiniMode)
                {
                    if (isNowPlaying) _suppressNowPlayingClick = true;
                    ToggleMaximizeRestore();
                }
            };
        }

        private void ToggleBorderless()
        {
            if (_isFullscreen) return;
            _settings.Borderless = !_settings.Borderless;
            _settings.Save();
            ApplyWindowChrome();
            UpdateUiState();
        }

        private void ToggleMaximizeRestore()
        {
            if (_isFullscreen || _isMiniMode) return;
            if (WindowState == FormWindowState.Maximized)
            {
                WindowState = FormWindowState.Normal;
            }
            else
            {
                Screen scr = Screen.FromControl(this);
                Rectangle wa = scr.WorkingArea;
                Rectangle sb = scr.Bounds;
                MaximizedBounds = new Rectangle(wa.X - sb.X, wa.Y - sb.Y, wa.Width, wa.Height);
                WindowState = FormWindowState.Maximized;
            }
            ApplyWindowChrome();
            UpdateUiState();
        }

        private void ApplyWindowChrome()
        {
            if (_applyingChrome) return;
            _applyingChrome = true;
            try
            {
                if (_isFullscreen)
                {
                    if (MaximizedBounds != Rectangle.Empty) MaximizedBounds = Rectangle.Empty;
                    if (Padding != Padding.Empty) Padding = Padding.Empty;
                    if (FormBorderStyle != FormBorderStyle.None) FormBorderStyle = FormBorderStyle.None;
                    return;
                }

                if (_settings != null && _settings.Borderless)
                {
                    Screen scr = Screen.FromControl(this);
                    Rectangle wa = scr.WorkingArea;
                    Rectangle sb = scr.Bounds;
                    Rectangle targetMax = new Rectangle(wa.X - sb.X, wa.Y - sb.Y, wa.Width, wa.Height);
                    if (MaximizedBounds != targetMax) MaximizedBounds = targetMax;
                    if (FormBorderStyle != FormBorderStyle.None) FormBorderStyle = FormBorderStyle.None;
                    Padding targetPad = (WindowState == FormWindowState.Maximized) ? Padding.Empty : new Padding(4, 0, 4, 4);
                    if (Padding != targetPad) Padding = targetPad;
                }
                else
                {
                    if (MaximizedBounds != Rectangle.Empty) MaximizedBounds = Rectangle.Empty;
                    if (Padding != Padding.Empty) Padding = Padding.Empty;
                    if (FormBorderStyle != FormBorderStyle.Sizable) FormBorderStyle = FormBorderStyle.Sizable;
                }
            }
            finally
            {
                _applyingChrome = false;
            }
        }

        private void CopyCurrentTrackUrl()
        {
            string url = GetCurrentUrl();
            if (string.IsNullOrEmpty(url)) return;

            try
            {
                Clipboard.SetText(url);
                _copiedFlashActive = true;
                _lblNowPlaying.Text = "Copied!";
                _lblNowPlaying.ForeColor = _activeTheme.AccentColor;
                _copiedTimer.Stop();
                _copiedTimer.Start();
            }
            catch
            {
            }
        }

        private string GetCurrentUrl()
        {
            if (!string.IsNullOrWhiteSpace(_currentTrackUrl))
            {
                return _currentTrackUrl;
            }
            if (_webView != null && _webView.Source != null)
            {
                return _webView.Source.AbsoluteUri;
            }
            return "https://soundcloud.com";
        }

        private void OnCopiedTimerTick(object sender, EventArgs e)
        {
            _copiedTimer.Stop();
            _copiedFlashActive = false;
            _lblNowPlaying.Text = _nowPlayingText;
            UpdateNowPlayingColors();
        }

        private void SetTheme(string themeId)
        {
            ThemeDefinition theme = ThemeCatalog.GetById(themeId);
            _activeTheme = theme;
            _settings.ThemeId = theme.Id;
            _settings.Save();

            ApplyThemeToShell();
            ApplyPageModes();
        }

        private void OpenCustomThemeStudio()
        {
            EmitToolbarState();
            RunScript("if (window.__scOpenCustomStudio) window.__scOpenCustomStudio();");
        }

        private void ToggleCustomThemeStudio()
        {
            EmitToolbarState();
            RunScript("if (window.__scToggleCustomStudio) window.__scToggleCustomStudio(); else if (window.__scOpenCustomStudio) window.__scOpenCustomStudio();");
        }

        private void ChooseCustomBackgroundImage()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Choose Background Image";
                dlg.Filter = "Images (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp";
                dlg.Multiselect = false;
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.FileName))
                {
                    _settings.CustomBgPath = dlg.FileName;
                    _cachedCustomBgPath = "";
                    _cachedCustomBgDataUri = "";
                    SetTheme("custom");
                }
            }
        }

        private void ClearCustomBackgroundImage()
        {
            _settings.CustomBgPath = "";
            _cachedCustomBgPath = "";
            _cachedCustomBgDataUri = "";
            _settings.Save();
            ApplyPageModes();
            UpdateThemeMenuChecks();
        }

        private void SetCustomBgDim(int dim)
        {
            _settings.CustomBgDim = Math.Max(0, Math.Min(90, dim));
            _settings.Save();
            ApplyPageModes();
            UpdateThemeMenuChecks();
        }

        private void SetCustomBgBlur(int blur)
        {
            _settings.CustomBgBlur = Math.Max(0, Math.Min(24, blur));
            _settings.Save();
            ApplyPageModes();
            UpdateThemeMenuChecks();
        }

        private void ToggleDynamicCoverAccent()
        {
            _settings.DynamicCoverAccent = !_settings.DynamicCoverAccent;
            _settings.Save();
            ApplyPageModes();
            UpdateThemeMenuChecks();
        }

        private string GetCustomBgDataUri()
        {
            string path = _settings.CustomBgPath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                _cachedCustomBgPath = "";
                _cachedCustomBgDataUri = "";
                return "";
            }
            if (string.Equals(_cachedCustomBgPath, path, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(_cachedCustomBgDataUri))
            {
                return _cachedCustomBgDataUri;
            }
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                string ext = Path.GetExtension(path).ToLowerInvariant();
                string mime = "image/jpeg";
                if (ext == ".png") mime = "image/png";
                else if (ext == ".webp") mime = "image/webp";
                string dataUri = "data:" + mime + ";base64," + Convert.ToBase64String(bytes);
                _cachedCustomBgPath = path;
                _cachedCustomBgDataUri = dataUri;
                return dataUri;
            }
            catch
            {
                return "";
            }
        }

        private void ApplyThemeToShell()
        {
            ThemeDefinition theme = _activeTheme;
            if (theme == null) return;

            BackColor = theme.BodyBg;

            if (IsHandleCreated)
            {
                NativeMethods.EnableDarkTitleBar(Handle, theme.DarkTitleBar);
            }

            Color effToolbarBg = GetEffectiveToolbarBg();
            if (_toolbar != null)
            {
                _toolbar.BackColor = effToolbarBg;
            }
            if (_leftGroup != null) _leftGroup.BackColor = effToolbarBg;
            if (_rightGroup != null) _rightGroup.BackColor = effToolbarBg;
            if (_lblNowPlaying != null) _lblNowPlaying.BackColor = effToolbarBg;

            if (_brandMark != null)
            {
                _brandMark.AccentColor = theme.AccentColor;
                _brandMark.BackColor = effToolbarBg;
                _brandMark.ToolbarBgColor = effToolbarBg;
                _brandMark.Invalidate();
            }

            if (_sepLeft != null) _sepLeft.BackColor = theme.BorderColor;
            if (_sepRight != null) _sepRight.BackColor = theme.BorderColor;
            if (_sepWinControls != null) _sepWinControls.BackColor = theme.BorderColor;

            if (_toolbarButtons != null)
            {
                for (int i = 0; i < _toolbarButtons.Length; i++)
                {
                    PillToolbarButton btn = _toolbarButtons[i];
                    if (btn != null)
                    {
                        btn.ForeColor = theme.TextPrimary;
                        btn.AccentColor = theme.AccentColor;
                        btn.HoverColor = theme.ButtonHover;
                        btn.DownColor = theme.ButtonDown;
                        btn.BackColor = effToolbarBg;
                        btn.ToolbarBgColor = effToolbarBg;
                        btn.BorderTint = theme.BorderColor;
                        btn.Invalidate();
                    }
                }
            }
            if (_toolbar != null)
            {
                _toolbar.Invalidate(true);
            }

            if (_webView != null)
            {
                _webView.DefaultBackgroundColor = theme.BodyBg;
            }

            DarkMenuRenderer renderer = new DarkMenuRenderer(theme);
            if (_settingsMenu != null) _settingsMenu.Renderer = renderer;
            if (_trayMenu != null) _trayMenu.Renderer = renderer;
            if (_themeMenu != null) _themeMenu.Renderer = renderer;
            if (_miThemeDim != null && _miThemeDim.DropDown != null) _miThemeDim.DropDown.Renderer = renderer;
            if (_miThemeBlur != null && _miThemeBlur.DropDown != null) _miThemeBlur.DropDown.Renderer = renderer;
            if (_miSettingsTheme != null && _miSettingsTheme.DropDown != null)
            {
                _miSettingsTheme.DropDown.Renderer = renderer;
            }
            if (_miSettingsLyrics != null && _miSettingsLyrics.DropDown != null)
            {
                _miSettingsLyrics.DropDown.Renderer = renderer;
            }
            if (_miSettingsAudioQuality != null && _miSettingsAudioQuality.DropDown != null)
            {
                _miSettingsAudioQuality.DropDown.Renderer = renderer;
            }
            if (_miSettingsNetwork != null && _miSettingsNetwork.DropDown != null)
            {
                _miSettingsNetwork.DropDown.Renderer = renderer;
            }
            if (_miTrayTheme != null && _miTrayTheme.DropDown != null)
            {
                _miTrayTheme.DropDown.Renderer = renderer;
            }

            UpdateUiState();
        }

        private void UpdateNowPlayingColors()
        {
            if (_lblNowPlaying == null || _activeTheme == null) return;
            if (_copiedFlashActive)
            {
                _lblNowPlaying.ForeColor = _activeTheme.AccentColor;
            }
            else
            {
                _lblNowPlaying.ForeColor = string.Equals(_nowPlayingText, "SoundCloud", StringComparison.Ordinal)
                    ? _activeTheme.TextMuted
                    : _activeTheme.TextPrimary;
            }
        }

        private void UpdateThemeMenuChecks()
        {
            string activeId = _activeTheme != null ? _activeTheme.Id : "original";
            for (int i = 0; i < _themeMenuItems.Count; i++)
            {
                ToolStripMenuItem item = _themeMenuItems[i];
                string itemId = item.Tag as string;
                item.Checked = string.Equals(itemId, activeId, StringComparison.OrdinalIgnoreCase);
            }
            if (_miThemeClearBg != null) _miThemeClearBg.Enabled = !string.IsNullOrEmpty(_settings.CustomBgPath);
            if (_miDimLight != null) _miDimLight.Checked = _settings.CustomBgDim <= 35;
            if (_miDimMedium != null) _miDimMedium.Checked = _settings.CustomBgDim > 35 && _settings.CustomBgDim <= 65;
            if (_miDimHeavy != null) _miDimHeavy.Checked = _settings.CustomBgDim > 65;
            if (_miBlurNone != null) _miBlurNone.Checked = _settings.CustomBgBlur <= 2;
            if (_miBlurSoft != null) _miBlurSoft.Checked = _settings.CustomBgBlur > 2 && _settings.CustomBgBlur <= 12;
            if (_miBlurStrong != null) _miBlurStrong.Checked = _settings.CustomBgBlur > 12;
            if (_miThemeDynamicAccent != null) _miThemeDynamicAccent.Checked = _settings.DynamicCoverAccent;
        }

        private void UpdateUiState()
        {
            _toolbar.Visible = _settings.ShowToolbar && !_isMiniMode && !_isFullscreen && !_isLyricsPageOpen;

            bool showWinCtrls = _settings.Borderless && !_isFullscreen && !_isMiniMode;
            if (_sepWinControls != null) _sepWinControls.Visible = showWinCtrls;
            if (_btnWinMin != null) _btnWinMin.Visible = showWinCtrls;
            if (_btnWinMax != null)
            {
                _btnWinMax.Visible = showWinCtrls;
                _btnWinMax.Text = (WindowState == FormWindowState.Maximized) ? "\u2750" : "\u25A1";
            }
            if (_btnWinClose != null) _btnWinClose.Visible = showWinCtrls;

            _btnPlayPause.ForeColor = _isPlaying ? _activeTheme.AccentColor : _activeTheme.TextPrimary;
            _btnPlayPause.IsHighlighted = _isPlaying;
            _btnPlayPause.Invalidate();
            if (_btnLyrics != null)
            {
                _btnLyrics.ForeColor = _isLyricsOpen ? _activeTheme.AccentColor : _activeTheme.TextPrimary;
                _btnLyrics.IsHighlighted = _isLyricsOpen;
                _btnLyrics.Invalidate();
            }
            if (_btnWave != null)
            {
                _btnWave.ForeColor = _activeTheme.AccentColor;
                _btnWave.IsHighlighted = true;
                _btnWave.Invalidate();
            }
            _btnTheme.ForeColor = _activeTheme.AccentColor;
            _btnTheme.IsHighlighted = true;
            _btnTheme.Invalidate();
            _btnTopMost.ForeColor = _settings.AlwaysOnTop ? _activeTheme.AccentColor : _activeTheme.TextPrimary;
            _btnTopMost.IsHighlighted = _settings.AlwaysOnTop;
            _btnTopMost.Invalidate();

            UpdateNavButtons();
            UpdateNowPlayingColors();
            UpdateThemeMenuChecks();

            if (_miSettingsToolbar != null) _miSettingsToolbar.Checked = _settings.ShowToolbar;
            if (_miSettingsMini != null) _miSettingsMini.Checked = _isMiniMode;
            if (_miSettingsFullscreen != null) _miSettingsFullscreen.Checked = _isFullscreen;
            if (_miSettingsBorderless != null) _miSettingsBorderless.Checked = _settings.Borderless;
            if (_miSettingsTopMost != null) _miSettingsTopMost.Checked = _settings.AlwaysOnTop;
            if (_miSettingsCleanMode != null) _miSettingsCleanMode.Checked = (_settings.BlockAds || _settings.HideUpsellBanners);
            if (_miSettingsCloseToTray != null) _miSettingsCloseToTray.Checked = _settings.CloseToTray;
            if (_miSettingsDiscordRpc != null) _miSettingsDiscordRpc.Checked = _settings.DiscordRpcEnabled;
            bool isYandex = string.Equals(_settings.LyricsProvider, "yandex", StringComparison.OrdinalIgnoreCase);
            if (_miLyricsLrclib != null) _miLyricsLrclib.Checked = !isYandex;
            if (_miLyricsYandex != null) _miLyricsYandex.Checked = isYandex;

            string aq = AppSettings.NormalizeAudioQuality(_settings.AudioQuality);
            if (_miQualityHigh != null) _miQualityHigh.Checked = (aq == "high");
            if (_miQualityAuto != null) _miQualityAuto.Checked = (aq == "auto");
            if (_miQualityMp3 != null) _miQualityMp3.Checked = (aq == "mp3");

            if (_miTrayTopMost != null) _miTrayTopMost.Checked = _settings.AlwaysOnTop;
            if (_miTrayCloseToTray != null) _miTrayCloseToTray.Checked = _settings.CloseToTray;
            if (_miTrayBypass != null) _miTrayBypass.Checked = _settings.DpiBypassEnabled;

            if (_miBypassEnabled != null) _miBypassEnabled.Checked = _settings.DpiBypassEnabled;
            if (_miDohEnabled != null) _miDohEnabled.Checked = _settings.DohEnabled;
            string bypassMode = BypassConfig.NormalizeMode(_settings.DpiBypassMode);
            if (_miModeAuto != null) _miModeAuto.Checked = (bypassMode == "auto");
            if (_miModeTlsSplit != null) _miModeTlsSplit.Checked = (bypassMode == "tls_split");
            if (_miModeTlsMulti != null) _miModeTlsMulti.Checked = (bypassMode == "tls_multi");
            if (_miModeTcpSplit != null) _miModeTcpSplit.Checked = (bypassMode == "tcp_split");
            if (_miModeOff != null) _miModeOff.Checked = (bypassMode == "off");
            string proxyScope = AppSettings.NormalizeProxyScope(_settings.ProxyScope);
            if (_miScopeSoundCloud != null) _miScopeSoundCloud.Checked = (proxyScope == "soundcloud");
            if (_miScopeAll != null) _miScopeAll.Checked = (proxyScope == "all");
            if (_miAutoRegionUnlock != null) _miAutoRegionUnlock.Checked = _settings.AutoRegionUnlock;
        }

        private void UpdateBypassConfig()
        {
            if (_bypassProxy != null)
            {
                _bypassProxy.UpdateConfig(BypassConfig.FromSettings(_settings));
            }
        }

        private void ToggleDpiBypass()
        {
            _settings.DpiBypassEnabled = !_settings.DpiBypassEnabled;
            _settings.Save();
            UpdateBypassConfig();
            UpdateUiState();
        }

        private void ToggleDoh()
        {
            _settings.DohEnabled = !_settings.DohEnabled;
            _settings.Save();
            UpdateBypassConfig();
            UpdateUiState();
        }

        private void SetBypassMode(string mode)
        {
            _settings.DpiBypassMode = BypassConfig.NormalizeMode(mode);
            _settings.Save();
            UpdateBypassConfig();
            UpdateUiState();
        }

        private void SetProxyScope(string scope)
        {
            _settings.ProxyScope = AppSettings.NormalizeProxyScope(scope);
            _settings.Save();
            UpdateBypassConfig();
            UpdateUiState();
        }

        private void OpenMyWave()
        {
            if (!Visible || WindowState == FormWindowState.Minimized)
            {
                ShowAndFocusWindow();
            }
            RunScript("window.__scOpenMyWave && window.__scOpenMyWave();");
        }

        private void ToggleAutoRegionUnlock()
        {
            _settings.AutoRegionUnlock = !_settings.AutoRegionUnlock;
            _settings.Save();
            UpdateUiState();
            if (_settings.AutoRegionUnlock && string.IsNullOrEmpty(_settings.CustomProxy))
            {
                StartAutoRegionUnlock(true);
            }
        }

        private void EmitRegionStatus(bool ok, string country, string ip, bool unrestricted, string error, string autoProxy)
        {
            if (IsDisposed) return;
            try
            {
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["ok"] = ok;
                payload["country"] = country ?? "";
                payload["ip"] = ip ?? "";
                payload["unrestricted"] = unrestricted;
                payload["error"] = error ?? "";
                payload["auto_proxy"] = autoProxy ?? "";
                string js = "window.__scRegionStatus&&window.__scRegionStatus(" + new JavaScriptSerializer().Serialize(payload) + ");";
                BeginInvoke((MethodInvoker)delegate
                {
                    if (_webReady) RunScript(js);
                });
            }
            catch
            {
            }
        }

        private void StartAutoRegionUnlock(bool onlyIfRestricted)
        {
            int excludePort = (_bypassProxy != null) ? _bypassProxy.Port : -1;
            ThreadPool.QueueUserWorkItem(delegate
            {
                if (onlyIfRestricted)
                {
                    BypassProxy.RegionCheckResult cur = BypassProxy.CheckExitRegion(null);
                    if (cur.Ok && cur.Unrestricted)
                    {
                        EmitRegionStatus(true, cur.Country, cur.Ip, true, "", _settings.CustomProxy);
                        return;
                    }
                }

                BypassProxy.AutoUnlockResult found = BypassProxy.AutoDetectAndApplyLocalProxy(excludePort);
                if (!found.Found && !onlyIfRestricted)
                {
                    found = BypassProxy.ProbeForeignProxies();
                }

                if (IsDisposed) return;

                if (found.Found)
                {
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            if (IsDisposed) return;
                            bool isLocal = string.Equals(found.Source, "local", StringComparison.OrdinalIgnoreCase);
                            if (isLocal)
                            {
                                if (!onlyIfRestricted || string.IsNullOrEmpty(_settings.CustomProxy))
                                {
                                    _settings.CustomProxy = found.ProxyUrl;
                                    _settings.ProxyScope = "soundcloud";
                                    _settings.Save();
                                    UpdateBypassConfig();
                                    UpdateUiState();
                                }
                            }
                            else if (_bypassProxy != null)
                            {
                                BypassConfig liveCfg = BypassConfig.FromSettings(_settings);
                                liveCfg.CustomProxy = found.ProxyUrl;
                                liveCfg.ProxyScope = "soundcloud";
                                _bypassProxy.UpdateConfig(liveCfg);
                            }
                            EmitRegionStatus(true, found.Country, found.Ip, true, "", found.ProxyUrl);
                        });
                    }
                    catch
                    {
                    }
                }
                else
                {
                    BypassProxy.RegionCheckResult cur = BypassProxy.CheckExitRegion(null);
                    string err = !string.IsNullOrEmpty(found.Error) ? found.Error : cur.Error;
                    EmitRegionStatus(cur.Ok, cur.Country, cur.Ip, cur.Unrestricted, err, _settings.CustomProxy);
                }
            });
        }

        private void FindForeignNodeFromMenu()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                BypassProxy.AutoUnlockResult found = BypassProxy.ProbeForeignProxies();
                if (IsDisposed) return;
                BeginInvoke((MethodInvoker)delegate
                {
                    if (IsDisposed) return;
                    if (found.Found)
                    {
                        _settings.CustomProxy = found.ProxyUrl;
                        _settings.ProxyScope = "soundcloud";
                        _settings.Save();
                        UpdateBypassConfig();
                        UpdateUiState();
                        EmitRegionStatus(true, found.Country, found.Ip, true, "", found.ProxyUrl);
                        MessageBox.Show(this,
                            "Connected to foreign node: " + found.Country + " (" + found.Ip + ")\nProxy: " + found.ProxyUrl + "\nScope: SoundCloud Only",
                            "Find Fast Foreign Node",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                    else
                    {
                        MessageBox.Show(this,
                            "No responsive unrestricted foreign node found right now.\n" + (found.Error ?? "") + "\nYou can enter a custom proxy or connect WARP/v2rayN locally.",
                            "Find Fast Foreign Node",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                    }
                });
            });
        }

        private void AutoDetectProxyFromMenu()
        {
            int excludePort = (_bypassProxy != null) ? _bypassProxy.Port : -1;
            ThreadPool.QueueUserWorkItem(delegate
            {
                BypassProxy.DetectedLocalProxy found = BypassProxy.AutoDetectLocalProxy(excludePort);
                if (IsDisposed) return;
                BeginInvoke((MethodInvoker)delegate
                {
                    if (IsDisposed) return;
                    if (found != null)
                    {
                        _settings.CustomProxy = found.Url;
                        _settings.ProxyScope = "soundcloud";
                        _settings.Save();
                        UpdateBypassConfig();
                        UpdateUiState();
                        MessageBox.Show(this,
                            "Detected: " + found.Label + "\nApplied proxy: " + found.Url + "\nScope: SoundCloud Only",
                            "Auto-Detect Region Proxy",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                    else
                    {
                        MessageBox.Show(this,
                            "No local WARP / V2Ray / Hiddify / Nekoray / Clash / Tor proxy found on loopback ports.\nUse 'Set Region / Custom Proxy...' to enter one manually.",
                            "Auto-Detect Region Proxy",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                });
            });
        }

        private void CheckRegionFromMenu()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                BypassProxy.RegionCheckResult res = BypassProxy.CheckExitRegion(null);
                if (IsDisposed) return;
                BeginInvoke((MethodInvoker)delegate
                {
                    if (IsDisposed) return;
                    string modeLabel = string.IsNullOrEmpty(_settings.CustomProxy)
                        ? ("Direct / Anti-DPI (" + BypassConfig.NormalizeMode(_settings.DpiBypassMode) + ")")
                        : ("Proxy (" + AppSettings.NormalizeProxyScope(_settings.ProxyScope) + "): " + _settings.CustomProxy);
                    string msg = res.Ok
                        ? ("Exit Region: " + res.Country + "\nExit IP: " + res.Ip + "\nRoute: " + modeLabel)
                        : ("Region check failed: " + res.Error + "\nRoute: " + modeLabel);
                    MessageBox.Show(this, msg, "Active Region Status", MessageBoxButtons.OK,
                        res.Ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                });
            });
        }

        private void ShowCustomProxyDialog()
        {
            string origProxy = _settings.CustomProxy;
            string origScope = _settings.ProxyScope;
            using (Form dlg = new Form())
            {
                dlg.Text = "Region & Upstream Proxy";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.ClientSize = new Size(460, 232);
                dlg.BackColor = _activeTheme.ToolbarBg;
                dlg.ForeColor = _activeTheme.TextPrimary;

                Label lbl = new Label();
                lbl.Text = "Upstream proxy (http://, https://, socks5://, socks5h://) for geo-locked tracks:";
                lbl.AutoSize = false;
                lbl.Bounds = new Rectangle(14, 14, 432, 20);
                lbl.ForeColor = _activeTheme.TextPrimary;

                TextBox tb = new TextBox();
                tb.Bounds = new Rectangle(14, 40, 432, 24);
                tb.Text = _settings.CustomProxy ?? "";
                tb.BackColor = _activeTheme.BodyBg;
                tb.ForeColor = _activeTheme.TextPrimary;

                Label lblScope = new Label();
                lblScope.Text = "Routing Scope:";
                lblScope.AutoSize = false;
                lblScope.Bounds = new Rectangle(14, 76, 110, 22);
                lblScope.ForeColor = _activeTheme.TextPrimary;

                RadioButton rbSc = new RadioButton();
                rbSc.Text = "SoundCloud Only (Split)";
                rbSc.Bounds = new Rectangle(130, 74, 175, 24);
                rbSc.ForeColor = _activeTheme.TextPrimary;

                RadioButton rbAll = new RadioButton();
                rbAll.Text = "All Traffic";
                rbAll.Bounds = new Rectangle(312, 74, 130, 24);
                rbAll.ForeColor = _activeTheme.TextPrimary;

                if (AppSettings.NormalizeProxyScope(_settings.ProxyScope) == "all")
                {
                    rbAll.Checked = true;
                }
                else
                {
                    rbSc.Checked = true;
                }

                Label lblStatus = new Label();
                lblStatus.Text = "Tip: Auto-Detect scans WARP (40000), v2rayN/Hiddify (10808/10809), Clash (7890), Tor (9050).";
                lblStatus.AutoSize = false;
                lblStatus.Bounds = new Rectangle(14, 108, 432, 36);
                lblStatus.ForeColor = _activeTheme.TextMuted;

                Button btnAuto = new Button();
                btnAuto.Text = "Auto-Detect";
                btnAuto.Bounds = new Rectangle(14, 152, 98, 28);
                btnAuto.FlatStyle = FlatStyle.Flat;
                btnAuto.Click += delegate
                {
                    btnAuto.Enabled = false;
                    lblStatus.Text = "Scanning local proxy ports...";
                    int excludePort = (_bypassProxy != null) ? _bypassProxy.Port : -1;
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        BypassProxy.DetectedLocalProxy found = BypassProxy.AutoDetectLocalProxy(excludePort);
                        if (dlg.IsDisposed) return;
                        try
                        {
                            dlg.BeginInvoke((MethodInvoker)delegate
                            {
                                if (dlg.IsDisposed) return;
                                btnAuto.Enabled = true;
                                if (found != null)
                                {
                                    tb.Text = found.Url;
                                    rbSc.Checked = true;
                                    lblStatus.Text = "Detected " + found.Label + " -> " + found.Url;
                                }
                                else
                                {
                                    lblStatus.Text = "No local proxy detected on common ports.";
                                }
                            });
                        }
                        catch
                        {
                        }
                    });
                };

                Button btnTest = new Button();
                btnTest.Text = "Test Region";
                btnTest.Bounds = new Rectangle(120, 152, 98, 28);
                btnTest.FlatStyle = FlatStyle.Flat;
                btnTest.Click += delegate
                {
                    string candidate = (tb.Text ?? "").Trim();
                    if (!string.IsNullOrEmpty(candidate))
                    {
                        BypassProxy.ParsedProxyUrl parsed;
                        string err;
                        if (!BypassProxy.TryParseCustomProxyUrl(candidate, out parsed, out err))
                        {
                            lblStatus.Text = "Invalid proxy URL: " + err;
                            return;
                        }
                    }
                    _settings.CustomProxy = candidate;
                    _settings.ProxyScope = rbAll.Checked ? "all" : "soundcloud";
                    UpdateBypassConfig();
                    btnTest.Enabled = false;
                    lblStatus.Text = "Checking exit region via 1.1.1.1/cdn-cgi/trace...";
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        BypassProxy.RegionCheckResult res = BypassProxy.CheckExitRegion(null);
                        if (dlg.IsDisposed) return;
                        try
                        {
                            dlg.BeginInvoke((MethodInvoker)delegate
                            {
                                if (dlg.IsDisposed) return;
                                btnTest.Enabled = true;
                                lblStatus.Text = res.Ok
                                    ? ("Active Exit Region: " + res.Country + " (IP: " + res.Ip + ")")
                                    : ("Region check failed: " + res.Error);
                            });
                        }
                        catch
                        {
                        }
                    });
                };

                Button btnClear = new Button();
                btnClear.Text = "Clear";
                btnClear.Bounds = new Rectangle(14, 188, 80, 30);
                btnClear.FlatStyle = FlatStyle.Flat;
                btnClear.Click += delegate
                {
                    tb.Text = "";
                    lblStatus.Text = "Custom proxy cleared (Direct + Anti-DPI mode).";
                };

                Button btnOk = new Button();
                btnOk.Text = "Save";
                btnOk.Bounds = new Rectangle(276, 188, 80, 30);
                btnOk.FlatStyle = FlatStyle.Flat;
                btnOk.Click += delegate
                {
                    string candidate = (tb.Text ?? "").Trim();
                    if (!string.IsNullOrEmpty(candidate))
                    {
                        BypassProxy.ParsedProxyUrl parsed;
                        string err;
                        if (!BypassProxy.TryParseCustomProxyUrl(candidate, out parsed, out err))
                        {
                            MessageBox.Show(dlg, err, "Region & Upstream Proxy", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                    }
                    dlg.DialogResult = DialogResult.OK;
                    dlg.Close();
                };

                Button btnCancel = new Button();
                btnCancel.Text = "Cancel";
                btnCancel.DialogResult = DialogResult.Cancel;
                btnCancel.Bounds = new Rectangle(366, 188, 80, 30);
                btnCancel.FlatStyle = FlatStyle.Flat;

                dlg.Controls.Add(lbl);
                dlg.Controls.Add(tb);
                dlg.Controls.Add(lblScope);
                dlg.Controls.Add(rbSc);
                dlg.Controls.Add(rbAll);
                dlg.Controls.Add(lblStatus);
                dlg.Controls.Add(btnAuto);
                dlg.Controls.Add(btnTest);
                dlg.Controls.Add(btnClear);
                dlg.Controls.Add(btnOk);
                dlg.Controls.Add(btnCancel);
                dlg.AcceptButton = btnOk;
                dlg.CancelButton = btnCancel;

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _settings.CustomProxy = (tb.Text ?? "").Trim();
                    _settings.ProxyScope = rbAll.Checked ? "all" : "soundcloud";
                    _settings.Save();
                    UpdateBypassConfig();
                    UpdateUiState();
                }
                else
                {
                    _settings.CustomProxy = origProxy;
                    _settings.ProxyScope = origScope;
                    UpdateBypassConfig();
                }
            }
        }

        private void SetAudioQuality(string mode)
        {
            _settings.AudioQuality = AppSettings.NormalizeAudioQuality(mode);
            _settings.Save();
            UpdateUiState();
            ApplyPageModes();
        }

        private void SetLyricsState(bool open, bool pageOpen)
        {
            _isLyricsOpen = open;
            _isLyricsPageOpen = pageOpen;
            UpdateUiState();
        }

        private void ToggleLyrics()
        {
            RunScript("window.__scLyricsToggle && window.__scLyricsToggle();");
        }

        private void OpenLyricsPage()
        {
            if (!Visible || WindowState == FormWindowState.Minimized)
            {
                Show();
                WindowState = _normalWindowState;
            }
            Activate();
            RunScript("window.__scLyricsOpenPage && window.__scLyricsOpenPage();");
        }

        private void SetLyricsProvider(string providerId)
        {
            _settings.LyricsProvider = string.Equals(providerId, "yandex", StringComparison.OrdinalIgnoreCase) ? "yandex" : "lrclib";
            _settings.Save();
            bool isYandex = string.Equals(_settings.LyricsProvider, "yandex", StringComparison.OrdinalIgnoreCase);
            if (_miLyricsLrclib != null) _miLyricsLrclib.Checked = !isYandex;
            if (_miLyricsYandex != null) _miLyricsYandex.Checked = isYandex;

            string aq = AppSettings.NormalizeAudioQuality(_settings.AudioQuality);
            if (_miQualityHigh != null) _miQualityHigh.Checked = (aq == "high");
            if (_miQualityAuto != null) _miQualityAuto.Checked = (aq == "auto");
            if (_miQualityMp3 != null) _miQualityMp3.Checked = (aq == "mp3");
            RunScript("window.__scLyrics&&window.__scLyrics.reload();");
        }

        private void ShowYandexTokenDialog()
        {
            using (Form dlg = new Form())
            {
                dlg.Text = "Yandex Music Token";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.ClientSize = new Size(420, 140);
                dlg.BackColor = _activeTheme.ToolbarBg;
                dlg.ForeColor = _activeTheme.TextPrimary;

                Label lbl = new Label();
                lbl.Text = "Paste Yandex Music OAuth token (or set YANDEX_MUSIC_TOKEN env var):";
                lbl.AutoSize = false;
                lbl.Bounds = new Rectangle(14, 14, 392, 20);
                lbl.ForeColor = _activeTheme.TextPrimary;

                TextBox tb = new TextBox();
                tb.Bounds = new Rectangle(14, 42, 392, 24);
                tb.UseSystemPasswordChar = true;
                tb.Text = _settings.YandexMusicToken ?? "";
                tb.BackColor = _activeTheme.BodyBg;
                tb.ForeColor = _activeTheme.TextPrimary;

                Button btnClear = new Button();
                btnClear.Text = "Clear";
                btnClear.Bounds = new Rectangle(14, 86, 80, 30);
                btnClear.FlatStyle = FlatStyle.Flat;
                btnClear.Click += delegate { tb.Text = ""; };

                Button btnOk = new Button();
                btnOk.Text = "Save";
                btnOk.DialogResult = DialogResult.OK;
                btnOk.Bounds = new Rectangle(236, 86, 80, 30);
                btnOk.FlatStyle = FlatStyle.Flat;

                Button btnCancel = new Button();
                btnCancel.Text = "Cancel";
                btnCancel.DialogResult = DialogResult.Cancel;
                btnCancel.Bounds = new Rectangle(326, 86, 80, 30);
                btnCancel.FlatStyle = FlatStyle.Flat;

                dlg.Controls.Add(lbl);
                dlg.Controls.Add(tb);
                dlg.Controls.Add(btnClear);
                dlg.Controls.Add(btnOk);
                dlg.Controls.Add(btnCancel);
                dlg.AcceptButton = btnOk;
                dlg.CancelButton = btnCancel;

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _settings.YandexMusicToken = (tb.Text ?? "").Trim();
                    _settings.Save();
                    RunScript("window.__scLyrics&&window.__scLyrics.reload();");
                }
            }
        }

        private void ToggleWindowVisibility()
        {
            if (Visible && WindowState != FormWindowState.Minimized)
            {
                Hide();
            }
            else
            {
                ShowAndFocusWindow();
            }
        }

        private void ShowAndFocusWindow()
        {
            if (!Visible)
            {
                Show();
            }
            if (WindowState == FormWindowState.Minimized)
            {
                NativeMethods.ShowWindow(Handle, NativeMethods.SW_RESTORE);
            }
            Activate();
            BringToFront();
            NativeMethods.SetForegroundWindow(Handle);
        }

        private void StartPipeServer()
        {
            Thread t = new Thread(PipeListenerLoop);
            t.IsBackground = true;
            t.Start();
        }

        private void PipeListenerLoop()
        {
            while (!_stopPipe)
            {
                try
                {
                    using (NamedPipeServerStream server = new NamedPipeServerStream(Program.PipeName, PipeDirection.In))
                    {
                        server.WaitForConnection();
                        if (_stopPipe) break;

                        using (StreamReader reader = new StreamReader(server, Encoding.UTF8))
                        {
                            string line = reader.ReadLine();
                            if (!_stopPipe && line != null)
                            {
                                string msg = line.Trim();
                                BeginInvoke(new Action(delegate
                                {
                                    ShowAndFocusWindow();
                                    if (!string.IsNullOrEmpty(msg) &&
                                        !string.Equals(msg, "FOCUS", StringComparison.OrdinalIgnoreCase) &&
                                        Program.IsValidSoundCloudUrl(msg))
                                    {
                                        NavigateTo(msg);
                                    }
                                }));
                            }
                        }
                    }
                }
                catch
                {
                    if (_stopPipe) break;
                    Thread.Sleep(200);
                }
            }
        }

        private void OnMainFormMove(object sender, EventArgs e)
        {
            CaptureNormalBounds();
        }

        private void OnMainFormResize(object sender, EventArgs e)
        {
            CaptureNormalBounds();
            ApplyWindowChrome();
            if (_btnWinMax != null)
            {
                _btnWinMax.Text = (WindowState == FormWindowState.Maximized) ? "\u2750" : "\u25A1";
            }
        }

        private void CaptureNormalBounds()
        {
            if (_isMiniMode || _isFullscreen) return;
            if (WindowState == FormWindowState.Normal)
            {
                _normalWindowState = FormWindowState.Normal;
                _normalBounds = Bounds;
            }
            else if (WindowState == FormWindowState.Maximized)
            {
                _normalWindowState = FormWindowState.Maximized;
                _normalBounds = RestoreBounds;
            }
        }

        private void SaveSettingsBounds()
        {
            Rectangle b = (_isMiniMode || _isFullscreen)
                ? _normalBounds
                : (WindowState == FormWindowState.Normal ? Bounds : RestoreBounds);

            if (b.Width >= 420 && b.Height >= 140)
            {
                _settings.WindowX = b.X;
                _settings.WindowY = b.Y;
                _settings.WindowWidth = b.Width;
                _settings.WindowHeight = b.Height;
            }

            _settings.IsMaximized = (_isMiniMode || _isFullscreen)
                ? (_normalWindowState == FormWindowState.Maximized)
                : (WindowState == FormWindowState.Maximized);

            _settings.Save();
        }

        private void ExitApplication()
        {
            _allowExit = true;
            Close();
        }

        private void OnMainFormClosing(object sender, FormClosingEventArgs e)
        {
            SaveSettingsBounds();

            if (!_allowExit && e.CloseReason == CloseReason.UserClosing && _settings.CloseToTray)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            _stopPipe = true;
            UnregisterGlobalHotkeys();

            if (_discordRpc != null)
            {
                try { _discordRpc.Dispose(); } catch { }
                _discordRpc = null;
            }

            if (_bypassProxy != null)
            {
                try { _bypassProxy.Dispose(); } catch { }
                _bypassProxy = null;
            }

            if (_controller != null)
            {
                try { _controller.AcceleratorKeyPressed -= OnControllerAcceleratorKeyPressed; } catch { }
            }

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }

            if (_copiedTimer != null)
            {
                _copiedTimer.Stop();
                _copiedTimer.Dispose();
            }
        }

        private static string GetString(Dictionary<string, object> map, string key)
        {
            object val;
            if (map != null && map.TryGetValue(key, out val) && val != null)
            {
                return Convert.ToString(val, CultureInfo.InvariantCulture);
            }
            return "";
        }

        private static bool GetBool(Dictionary<string, object> map, string key)
        {
            object val;
            if (map != null && map.TryGetValue(key, out val) && val != null)
            {
                if (val is bool) return (bool)val;
                bool parsed;
                if (bool.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), out parsed))
                {
                    return parsed;
                }
            }
            return false;
        }

        private static double GetDouble(Dictionary<string, object> map, string key)
        {
            object val;
            if (map != null && map.TryGetValue(key, out val) && val != null)
            {
                if (val is double) return (double)val;
                if (val is decimal) return (double)(decimal)val;
                if (val is int) return (int)val;
                if (val is long) return (long)val;
                double parsed;
                if (double.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                {
                    return parsed;
                }
            }
            return 0.0;
        }

        private static string Truncate(string value, int maxLen)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value.Length <= maxLen) return value;
            return value.Substring(0, maxLen - 3) + "...";
        }

        private static GraphicsPath CreateRoundedRectPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
            if (d > rect.Width) d = rect.Width;
            if (d > rect.Height) d = rect.Height;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private sealed class WaveBrandControl : Control
        {
            public Color AccentColor = Color.FromArgb(168, 85, 247);
            public Color ToolbarBgColor = Color.FromArgb(19, 19, 28);
            private bool _hovered;

            public WaveBrandControl()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                _hovered = true;
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hovered = false;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(ToolbarBgColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                Rectangle rect = new Rectangle(1, 1, Width - 3, Height - 3);
                using (GraphicsPath path = CreateRoundedRectPath(rect, 7))
                {
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(_hovered ? 48 : 28, AccentColor)))
                    {
                        g.FillPath(fill, path);
                    }
                    using (Pen border = new Pen(Color.FromArgb(_hovered ? 170 : 105, AccentColor), 1f))
                    {
                        g.DrawPath(border, path);
                    }
                }

                float[] heights = new float[] { 6f, 13f, 9f, 11f };
                float barWidth = 2.2f;
                float gap = 2.2f;
                float totalW = heights.Length * barWidth + (heights.Length - 1) * gap;
                float startX = (Width - totalW) / 2f;
                float cy = Height / 2f;

                using (SolidBrush barBrush = new SolidBrush(AccentColor))
                {
                    for (int i = 0; i < heights.Length; i++)
                    {
                        float h = heights[i];
                        float x = startX + i * (barWidth + gap);
                        float y = cy - (h / 2f);
                        g.FillRectangle(barBrush, x, y, barWidth, h);
                    }
                }
            }
        }

        private sealed class PillToolbarButton : Button
        {
            public bool IsPillStyle;
            public bool IsHighlighted;
            public bool IsCloseButton;
            public bool IsEditMode;
            public Color AccentColor = Color.FromArgb(255, 85, 0);
            public Color HoverColor = Color.FromArgb(40, 40, 40);
            public Color DownColor = Color.FromArgb(55, 55, 55);
            public Color ToolbarBgColor = Color.FromArgb(20, 20, 20);
            public Color BorderTint = Color.FromArgb(50, 50, 50);

            private bool _hovered;
            private bool _pressed;

            public PillToolbarButton()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                _hovered = true;
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hovered = false;
                _pressed = false;
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs mevent)
            {
                base.OnMouseDown(mevent);
                if (mevent.Button == MouseButtons.Left)
                {
                    _pressed = true;
                    Invalidate();
                }
            }

            protected override void OnMouseUp(MouseEventArgs mevent)
            {
                base.OnMouseUp(mevent);
                _pressed = false;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs pevent)
            {
                Graphics g = pevent.Graphics;
                g.Clear(ToolbarBgColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;

                int radius = 5;
                Rectangle rect = new Rectangle(1, 1, Math.Max(4, Width - 3), Math.Max(4, Height - 3));

                Color fillColor = Color.Transparent;
                if (IsCloseButton && _hovered)
                {
                    fillColor = _pressed ? Color.FromArgb(196, 17, 32) : Color.FromArgb(232, 17, 35);
                }
                else if (_pressed && Enabled)
                {
                    fillColor = DownColor;
                }
                else if (_hovered && Enabled)
                {
                    fillColor = HoverColor;
                }
                else if (IsHighlighted)
                {
                    fillColor = Color.FromArgb(28, AccentColor);
                }
                else if (IsPillStyle)
                {
                    fillColor = Color.FromArgb(14, BorderTint);
                }

                using (GraphicsPath path = CreateRoundedRectPath(rect, radius))
                {
                    if (fillColor.A > 0)
                    {
                        using (SolidBrush fill = new SolidBrush(fillColor))
                        {
                            g.FillPath(fill, path);
                        }
                    }

                    if (!IsCloseButton && ((_hovered && Enabled) || IsPillStyle || IsHighlighted || IsEditMode))
                    {
                        if (IsEditMode)
                        {
                            Color dashColor = _hovered
                                ? Color.FromArgb(220, AccentColor)
                                : Color.FromArgb(90, AccentColor);
                            using (Pen border = new Pen(dashColor, 1f))
                            {
                                border.DashStyle = DashStyle.Dash;
                                g.DrawPath(border, path);
                            }
                        }
                        else
                        {
                            int alpha = _hovered ? 56 : (IsHighlighted ? 44 : 26);
                            Color borderColor = Color.FromArgb(alpha, BorderTint);
                            using (Pen border = new Pen(borderColor, 1f))
                            {
                                g.DrawPath(border, path);
                            }
                        }
                    }
                }

                Color textColor = (IsCloseButton && _hovered)
                    ? Color.White
                    : (Enabled ? ForeColor : Color.FromArgb(115, ForeColor));
                TextRenderer.DrawText(
                    g,
                    Text,
                    Font,
                    new Rectangle(0, 0, Width, Height),
                    textColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
    }
}
