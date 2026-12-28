using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace SoulForgeDesktop
{
    public sealed class MainForm : Form
    {
        private const string ScriptFileName = "optimizer.user.js";
        private const int AutoUpdateIntervalMs = 30 * 60 * 1000;
        private const int WatcherDebounceMs = 600;
        private const int DeferReloadMinutes = 5;
        private const int DeferReloadIntervalMs = DeferReloadMinutes * 60 * 1000;

        private readonly string _appDir;
        private readonly string _primaryProfileName;
        private readonly string _autoUpdatePrefPath;
        private readonly uint _activateMsgId;

        private readonly ToolTip _toolTip;
        private readonly Panel _hubBar;
        private readonly FlowLayoutPanel _tabsFlow;
        private readonly FlowLayoutPanel _controlsFlow;
        private readonly HubPillButton _addTabBtn;
        private readonly HubPillButton _reloadBtn;
        private readonly HubPillButton _autoUpdateBtn;
        private readonly HubPillButton _langBtn;
        private readonly HubPillButton _licenseBtn;
        private readonly HubPillButton _queueBtn;
        private readonly HubPillButton _exitBtn;
        private readonly Panel _updateBanner;
        private readonly Label _updateBannerLabel;
        private readonly FlowLayoutPanel _updateBannerActions;
        private readonly HubPillButton _updateReloadNowBtn;
        private readonly HubPillButton _updateDeferBtn;
        private readonly HubPillButton _updateExeBtn;
        private readonly Panel _contentHost;

        private readonly List<AccountTabPage> _accountTabs;
        private readonly Dictionary<AccountTabPage, AccountTabChip> _tabChips;
        private AccountTabPage _activeTab;

        private readonly TrayIconManager _tray;
        private readonly Timer _updateTimer;
        private readonly Timer _reloadDebounceTimer;
        private readonly Timer _deferredReloadTimer;
        private FileSystemWatcher _fileWatcher;

        private readonly Font _uiFont;
        private readonly Font _uiBoldFont;
        private Icon _appIcon;

        private string _lang;
        private bool _busy;
        private bool _allowExit;
        private bool _trayHintShown;
        private bool _updateAvailable;
        private bool _autoUpdateEnabled;
        private bool _suppressWatcher;
        private bool _pendingScriptReload;
        private bool _pendingReloadWhenIdle;
        private bool _pendingExeAutoApplyWhenIdle;
        private string _lastAutoExeAttemptSha = string.Empty;
        private string _pendingUpdateVersion = string.Empty;
        private string _pendingExeUrl = string.Empty;
        private string _pendingExeSha = string.Empty;
        private string _pendingExeVersion = string.Empty;

        private static GraphicsPath CreateRoundedPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            if (d > rect.Width) d = rect.Width;
            if (d > rect.Height) d = rect.Height;
            if (d <= 0)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private sealed class HubPillButton : Control
        {
            private Color _fill;
            private Color _hoverFill;
            private Color _border;
            private Color _textColor;
            private bool _hovered;
            private bool _pressed;
            private int _padX = 11;
            private int _minW = 0;

            public HubPillButton(string text, Font font, int height, int padX, int minWidth)
            {
                DoubleBuffered = true;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                Font = font;
                Height = height;
                _padX = padX;
                _minW = minWidth;
                Cursor = Cursors.Hand;
                BackColor = Color.FromArgb(20, 18, 28);
                _fill = Color.FromArgb(29, 26, 40);
                _hoverFill = Color.FromArgb(46, 42, 64);
                _border = Color.FromArgb(46, 42, 64);
                _textColor = Color.FromArgb(242, 240, 247);
                Margin = new Padding(0, 6, 6, 6);
                Text = text;
                FitWidth();
            }

            public void SetPalette(Color fill, Color hoverFill, Color border, Color textColor)
            {
                _fill = fill;
                _hoverFill = hoverFill;
                _border = border;
                _textColor = textColor;
                Invalidate();
            }

            protected override void OnTextChanged(EventArgs e)
            {
                base.OnTextChanged(e);
                FitWidth();
                Invalidate();
            }

            protected override void OnFontChanged(EventArgs e)
            {
                base.OnFontChanged(e);
                FitWidth();
                Invalidate();
            }

            private void FitWidth()
            {
                Size sz = TextRenderer.MeasureText(Text ?? string.Empty, Font, new Size(int.MaxValue, Height), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                int w = sz.Width + (_padX * 2);
                if (w < _minW) w = _minW;
                Width = w;
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                _hovered = true;
                Invalidate();
                base.OnMouseEnter(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                _hovered = false;
                _pressed = false;
                Invalidate();
                base.OnMouseLeave(e);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    _pressed = true;
                    Invalidate();
                }
                base.OnMouseDown(e);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                _pressed = false;
                Invalidate();
                base.OnMouseUp(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.Clear(Parent != null ? Parent.BackColor : BackColor);

                Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
                Color bg = !Enabled ? Color.FromArgb(29, 26, 40) : (_pressed ? ControlPaint.Dark(_hoverFill, 0.08f) : (_hovered ? _hoverFill : _fill));
                Color fg = !Enabled ? Color.FromArgb(165, 160, 184) : _textColor;
                Color bd = !Enabled ? Color.FromArgb(46, 42, 64) : (_hovered ? ControlPaint.Light(_border, 0.18f) : _border);

                using (GraphicsPath path = CreateRoundedPath(rect, 7))
                {
                    using (SolidBrush br = new SolidBrush(bg))
                    {
                        e.Graphics.FillPath(br, path);
                    }
                    using (Pen pen = new Pen(bd, 1f))
                    {
                        e.Graphics.DrawPath(pen, path);
                    }
                }

                TextRenderer.DrawText(
                    e.Graphics,
                    Text ?? string.Empty,
                    Font,
                    new Rectangle(0, 0, Width, Height),
                    fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
        }

        private sealed class AccountTabChip : Control
        {
            private readonly AccountTabPage _tab;
            private readonly Font _boldFont;
            private bool _active;
            private bool _showClose;
            private bool _hovered;
            private bool _closeHovered;

            public event Action<AccountTabPage> Activated;
            public event Action<AccountTabPage> CloseRequested;

            public AccountTabChip(AccountTabPage tab, Font font, Font boldFont)
            {
                _tab = tab;
                _boldFont = boldFont;
                DoubleBuffered = true;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
                Font = font;
                Height = 32;
                Margin = new Padding(0, 6, 5, 6);
                Cursor = Cursors.Hand;
                BackColor = Color.FromArgb(20, 18, 28);
                RecalcWidth();
            }

            public void UpdateVisual(bool active, bool showClose)
            {
                _active = active;
                _showClose = showClose;
                RecalcWidth();
                Invalidate();
            }

            private void RecalcWidth()
            {
                string label = GetDisplayText();
                Size sz = TextRenderer.MeasureText(label, _boldFont, new Size(220, Height), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                int w = 26 + Math.Min(140, sz.Width) + (_showClose ? 24 : 12);
                if (w < 86) w = 86;
                Width = w;
            }

            private string GetDisplayText()
            {
                if (_tab.PendingCount > 0)
                {
                    return _tab.ProfileName + " (" + _tab.PendingCount + ")";
                }
                return _tab.ProfileName;
            }

            private Rectangle GetCloseRect()
            {
                return new Rectangle(Width - 22, (Height - 16) / 2, 16, 16);
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                _hovered = true;
                Invalidate();
                base.OnMouseEnter(e);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                bool overClose = _showClose && GetCloseRect().Contains(e.Location);
                if (overClose != _closeHovered)
                {
                    _closeHovered = overClose;
                    Invalidate();
                }
                base.OnMouseMove(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                _hovered = false;
                _closeHovered = false;
                Invalidate();
                base.OnMouseLeave(e);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (_showClose && GetCloseRect().Contains(e.Location))
                    {
                        Action<AccountTabPage> closeHandler = CloseRequested;
                        if (closeHandler != null) closeHandler(_tab);
                        return;
                    }
                    Action<AccountTabPage> actHandler = Activated;
                    if (actHandler != null) actHandler(_tab);
                }
                else if (e.Button == MouseButtons.Middle && _showClose)
                {
                    Action<AccountTabPage> closeHandler = CloseRequested;
                    if (closeHandler != null) closeHandler(_tab);
                }
                base.OnMouseDown(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.Clear(Parent != null ? Parent.BackColor : BackColor);

                Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
                Color bg = _active
                    ? Color.FromArgb(46, 42, 64)
                    : (_hovered ? Color.FromArgb(37, 33, 52) : Color.FromArgb(29, 26, 40));
                Color border = _active ? Color.FromArgb(245, 183, 59) : (_hovered ? Color.FromArgb(78, 72, 104) : Color.FromArgb(46, 42, 64));

                using (GraphicsPath path = CreateRoundedPath(rect, 7))
                {
                    using (SolidBrush br = new SolidBrush(bg))
                    {
                        e.Graphics.FillPath(br, path);
                    }
                    using (Pen pen = new Pen(border, 1f))
                    {
                        e.Graphics.DrawPath(pen, path);
                    }
                }

                if (_active)
                {
                    using (SolidBrush accent = new SolidBrush(Color.FromArgb(245, 183, 59)))
                    {
                        e.Graphics.FillRectangle(accent, 10, Height - 3, Width - 20, 2);
                    }
                }

                Color dotColor = Color.FromArgb(52, 199, 123);
                if (_tab.BaseTrayState == TrayState.SafetyStop) dotColor = Color.FromArgb(224, 82, 96);
                else if (_tab.PendingCount > 0) dotColor = Color.FromArgb(229, 164, 59);
                else if (_tab.AssistantModeOn) dotColor = Color.FromArgb(255, 208, 102);
                else if (!_tab.IsInitialized) dotColor = Color.FromArgb(165, 160, 184);

                using (SolidBrush dot = new SolidBrush(dotColor))
                {
                    e.Graphics.FillEllipse(dot, 10, (Height - 8) / 2, 8, 8);
                }

                int textRightPad = _showClose ? 24 : 10;
                Rectangle textRect = new Rectangle(23, 0, Math.Max(20, Width - 23 - textRightPad), Height - (_active ? 2 : 0));
                Color fg = _active ? Color.FromArgb(242, 240, 247) : (_hovered ? Color.FromArgb(225, 222, 236) : Color.FromArgb(165, 160, 184));
                TextRenderer.DrawText(
                    e.Graphics,
                    GetDisplayText(),
                    _active ? _boldFont : Font,
                    textRect,
                    fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

                if (_showClose)
                {
                    Rectangle cr = GetCloseRect();
                    if (_closeHovered)
                    {
                        using (GraphicsPath cp = CreateRoundedPath(cr, 4))
                        using (SolidBrush cbg = new SolidBrush(Color.FromArgb(110, 44, 58)))
                        {
                            e.Graphics.FillPath(cbg, cp);
                        }
                    }
                    TextRenderer.DrawText(
                        e.Graphics,
                        "×",
                        _boldFont,
                        cr,
                        _closeHovered ? Color.White : Color.FromArgb(176, 160, 178),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                }
            }
        }

        public MainForm() : this("default")
        {
        }

        public MainForm(string profileName)
        {
            _appDir = AppDomain.CurrentDomain.BaseDirectory;
            _primaryProfileName = Program.SanitizeProfileName(profileName);
            _autoUpdatePrefPath = Path.Combine(ProfileManager.GetProfileDataDir(_primaryProfileName), "auto-update.txt");
            _activateMsgId = ProfileManager.GetActivateMessageId(_primaryProfileName);
            _lang = I18n.LoadProfileLang(_primaryProfileName);
            _autoUpdateEnabled = LoadAutoUpdatePreference();
            _accountTabs = new List<AccountTabPage>();
            _tabChips = new Dictionary<AccountTabPage, AccountTabChip>();

            _uiFont = new Font("Segoe UI", 9f, FontStyle.Regular);
            _uiBoldFont = new Font("Segoe UI", 9f, FontStyle.Bold);

            _toolTip = new ToolTip();
            _toolTip.InitialDelay = 250;
            _toolTip.ReshowDelay = 120;
            _toolTip.AutoPopDelay = 10000;
            _toolTip.ShowAlways = true;

            ProfileManager.EnsureProfileSaved(_primaryProfileName);
            CleanupOldExecutable();

            Width = 1320;
            Height = 840;
            MinimumSize = new Size(820, 560);
            BackColor = Color.FromArgb(20, 18, 28);
            StartPosition = FormStartPosition.CenterScreen;
            _appIcon = LoadAppIcon();
            if (_appIcon != null)
            {
                Icon = _appIcon;
            }

            // HUB superior único: abas de contas à esquerda + 5 controles essenciais à direita
            _hubBar = new Panel();
            _hubBar.Dock = DockStyle.Top;
            _hubBar.Height = 44;
            _hubBar.BackColor = Color.FromArgb(20, 18, 28);
            _hubBar.Padding = new Padding(8, 0, 4, 1);
            _hubBar.Paint += OnHubBarPaint;

            _controlsFlow = new FlowLayoutPanel();
            _controlsFlow.Dock = DockStyle.Right;
            _controlsFlow.AutoSize = true;
            _controlsFlow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _controlsFlow.WrapContents = false;
            _controlsFlow.FlowDirection = FlowDirection.LeftToRight;
            _controlsFlow.BackColor = Color.FromArgb(20, 18, 28);
            _controlsFlow.Padding = new Padding(6, 0, 0, 0);

            _reloadBtn = new HubPillButton("Recarregar", _uiFont, 32, 11, 86);
            _reloadBtn.SetPalette(
                Color.FromArgb(29, 26, 40),
                Color.FromArgb(46, 42, 64),
                Color.FromArgb(46, 42, 64),
                Color.FromArgb(242, 240, 247));
            _reloadBtn.Click += OnReloadClick;

            _autoUpdateBtn = new HubPillButton("", _uiBoldFont, 32, 11, 134);
            _autoUpdateBtn.Click += OnToggleAutoUpdateClick;

            _langBtn = new HubPillButton("PT-BR", _uiBoldFont, 32, 11, 62);
            _langBtn.SetPalette(
                Color.FromArgb(25, 48, 72),
                Color.FromArgb(35, 66, 98),
                Color.FromArgb(62, 108, 150),
                Color.FromArgb(182, 226, 255));
            _langBtn.Click += OnToggleLanguageClick;

            _licenseBtn = new HubPillButton("Licença: Validando...", _uiBoldFont, 32, 10, 110);
            _licenseBtn.Click += OnLicenseButtonClick;

            _queueBtn = new HubPillButton("Fila: 0", _uiBoldFont, 32, 11, 74);
            _queueBtn.Click += OnQueueButtonClick;

            _exitBtn = new HubPillButton("Sair", _uiFont, 32, 11, 56);
            _exitBtn.Margin = new Padding(2, 6, 4, 6);
            _exitBtn.SetPalette(
                Color.FromArgb(56, 26, 36),
                Color.FromArgb(84, 34, 48),
                Color.FromArgb(120, 52, 70),
                Color.FromArgb(255, 182, 188));
            _exitBtn.Click += OnExitClick;

            _controlsFlow.Controls.Add(_reloadBtn);
            _controlsFlow.Controls.Add(_autoUpdateBtn);
            _controlsFlow.Controls.Add(_langBtn);
            _controlsFlow.Controls.Add(_licenseBtn);
            _controlsFlow.Controls.Add(_queueBtn);
            _controlsFlow.Controls.Add(_exitBtn);

            _tabsFlow = new FlowLayoutPanel();
            _tabsFlow.Dock = DockStyle.Fill;
            _tabsFlow.WrapContents = false;
            _tabsFlow.FlowDirection = FlowDirection.LeftToRight;
            _tabsFlow.BackColor = Color.FromArgb(20, 18, 28);
            _tabsFlow.Padding = Padding.Empty;
            _tabsFlow.AutoScroll = false;

            _addTabBtn = new HubPillButton("+", _uiBoldFont, 32, 8, 32);
            _addTabBtn.SetPalette(
                Color.FromArgb(29, 26, 40),
                Color.FromArgb(46, 42, 64),
                Color.FromArgb(245, 183, 59),
                Color.FromArgb(255, 208, 102));
            _addTabBtn.Click += delegate { PromptOpenNewAccountTab(); };
            _addTabBtn.MouseUp += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Right)
                {
                    ShowAccountsManagerDialog();
                }
            };
            _tabsFlow.Controls.Add(_addTabBtn);

            _hubBar.Controls.Add(_tabsFlow);
            _hubBar.Controls.Add(_controlsFlow);

            // Banner compacto para atualização do script (Recarregar agora / Adiar) e binário (.exe)
            _updateBanner = new Panel();
            _updateBanner.Dock = DockStyle.Top;
            _updateBanner.Height = 38;
            _updateBanner.BackColor = Color.FromArgb(40, 32, 18);
            _updateBanner.Padding = new Padding(12, 0, 8, 0);
            _updateBanner.Visible = false;
            _updateBanner.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen pen = new Pen(Color.FromArgb(245, 183, 59), 1f))
                {
                    pe.Graphics.DrawLine(pen, 0, _updateBanner.Height - 1, _updateBanner.Width, _updateBanner.Height - 1);
                }
            };

            _updateBannerActions = new FlowLayoutPanel();
            _updateBannerActions.Dock = DockStyle.Right;
            _updateBannerActions.AutoSize = true;
            _updateBannerActions.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _updateBannerActions.WrapContents = false;
            _updateBannerActions.FlowDirection = FlowDirection.LeftToRight;
            _updateBannerActions.BackColor = _updateBanner.BackColor;

            _updateReloadNowBtn = new HubPillButton(I18n.T(_lang, "upd.btn.reloadNow"), _uiBoldFont, 26, 10, 96);
            _updateReloadNowBtn.Margin = new Padding(0, 5, 6, 5);
            _updateReloadNowBtn.SetPalette(Color.FromArgb(245, 183, 59), Color.FromArgb(255, 208, 102), Color.FromArgb(255, 208, 102), Color.FromArgb(20, 18, 28));
            _updateReloadNowBtn.Click += async delegate { await ExecutePendingScriptReloadAsync(); };

            _updateDeferBtn = new HubPillButton(I18n.T(_lang, "upd.btn.defer"), _uiFont, 26, 10, 88);
            _updateDeferBtn.Margin = new Padding(0, 5, 6, 5);
            _updateDeferBtn.SetPalette(Color.FromArgb(29, 26, 40), Color.FromArgb(46, 42, 64), Color.FromArgb(46, 42, 64), Color.FromArgb(242, 240, 247));
            _updateDeferBtn.Click += delegate { DeferPendingScriptReload(); };

            _updateExeBtn = new HubPillButton(I18n.T(_lang, "upd.btn.updateExe"), _uiBoldFont, 26, 10, 96);
            _updateExeBtn.Margin = new Padding(0, 5, 2, 5);
            _updateExeBtn.SetPalette(Color.FromArgb(28, 86, 56), Color.FromArgb(36, 108, 70), Color.FromArgb(72, 168, 112), Color.FromArgb(196, 255, 214));
            _updateExeBtn.Visible = false;
            _updateExeBtn.Click += async delegate { await ApplyPendingBinaryUpdateAsync(false); };

            _updateBannerActions.Controls.Add(_updateReloadNowBtn);
            _updateBannerActions.Controls.Add(_updateDeferBtn);
            _updateBannerActions.Controls.Add(_updateExeBtn);

            _updateBannerLabel = new Label();
            _updateBannerLabel.Dock = DockStyle.Fill;
            _updateBannerLabel.ForeColor = Color.FromArgb(255, 232, 176);
            _updateBannerLabel.Font = _uiBoldFont;
            _updateBannerLabel.TextAlign = ContentAlignment.MiddleLeft;
            _updateBannerLabel.AutoEllipsis = true;

            _updateBanner.Controls.Add(_updateBannerLabel);
            _updateBanner.Controls.Add(_updateBannerActions);

            _contentHost = new Panel();
            _contentHost.Dock = DockStyle.Fill;
            _contentHost.BackColor = Color.FromArgb(20, 18, 28);

            Controls.Add(_contentHost);
            Controls.Add(_updateBanner);
            Controls.Add(_hubBar);
            _contentHost.BringToFront();

            AccountTabPage primaryTab = AddAccountTabControl(_primaryProfileName, true);
            _activeTab = primaryTab;
            SelectAccountTab(primaryTab);

            _tray = new TrayIconManager(
                _primaryProfileName,
                _lang,
                delegate { ShowAndActivate(); },
                delegate { ShowAccountsManagerDialog(); },
                delegate { BeginReloadFromTray(); },
                delegate { BeginCheckUpdateFromTray(); },
                delegate { BeginRevalidateShaFromTray(); },
                delegate { ToggleAutoUpdate(); },
                _autoUpdateEnabled,
                delegate { ToggleLanguage(); },
                delegate { OpenAppFolder(); },
                delegate { ExitApplication(); });

            ApplyLanguageToUi();
            UpdateHubVisuals();

            _reloadDebounceTimer = new Timer();
            _reloadDebounceTimer.Interval = WatcherDebounceMs;
            _reloadDebounceTimer.Tick += OnReloadDebounceTick;

            _updateTimer = new Timer();
            _updateTimer.Interval = AutoUpdateIntervalMs;
            _updateTimer.Tick += OnAutoUpdateTimerTick;

            _deferredReloadTimer = new Timer();
            _deferredReloadTimer.Interval = DeferReloadIntervalMs;
            _deferredReloadTimer.Tick += async delegate
            {
                _deferredReloadTimer.Stop();
                if (_pendingScriptReload)
                {
                    await ExecutePendingScriptReloadAsync();
                }
            };

            Shown += OnMainFormShown;
        }

        private void OnHubBarPaint(object sender, PaintEventArgs e)
        {
            using (Pen pen = new Pen(Color.FromArgb(46, 42, 64), 1f))
            {
                e.Graphics.DrawLine(pen, 0, _hubBar.Height - 1, _hubBar.Width, _hubBar.Height - 1);
            }
        }

        private Icon LoadAppIcon()
        {
            try
            {
                Icon assoc = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (assoc != null) return assoc;
            }
            catch { }
            try
            {
                string fallback = Path.Combine(_appDir, "app.ico");
                if (File.Exists(fallback)) return new Icon(fallback);
            }
            catch { }
            return null;
        }

        private AccountTabPage AddAccountTabControl(string profileName, bool isPrimary)
        {
            AccountTabPage tab = new AccountTabPage(profileName, isPrimary);
            tab.StateChanged += OnAccountTabStateChanged;
            tab.BalloonRequested += OnAccountTabBalloonRequested;
            tab.RosterBusUpdated += OnRosterBusUpdated;
            tab.LanguageChanged += OnAccountTabLanguageChanged;
            tab.InitFailed += OnAccountTabInitFailed;
            tab.ScriptUpdateActionRequested += OnScriptUpdateActionRequested;
            tab.ExternalUrlRequested += OnAccountTabExternalUrlRequested;
            tab.Visible = false;

            AccountTabChip chip = new AccountTabChip(tab, _uiFont, _uiBoldFont);
            chip.Activated += SelectAccountTab;
            chip.CloseRequested += CloseAccountTab;

            _accountTabs.Add(tab);
            _tabChips[tab] = chip;
            _contentHost.Controls.Add(tab);

            int addIdx = _tabsFlow.Controls.IndexOf(_addTabBtn);
            _tabsFlow.Controls.Add(chip);
            if (addIdx >= 0)
            {
                _tabsFlow.Controls.SetChildIndex(chip, addIdx);
            }

            RefreshTabChips();
            return tab;
        }

        private void SelectAccountTab(AccountTabPage tab)
        {
            if (tab == null || IsDisposed || !_accountTabs.Contains(tab))
            {
                return;
            }

            _activeTab = tab;
            for (int i = 0; i < _accountTabs.Count; i++)
            {
                AccountTabPage cur = _accountTabs[i];
                bool isSel = cur == tab;
                cur.Visible = isSel;
                if (isSel)
                {
                    cur.BringToFront();
                }
            }

            _lang = tab.Language;
            if (_tray != null)
            {
                ApplyLanguageToUi();
                RestoreSteadyTrayState();
            }
            else
            {
                RefreshTabChips();
            }
        }

        private void RefreshTabChips()
        {
            bool showClose = _accountTabs.Count > 1;
            for (int i = 0; i < _accountTabs.Count; i++)
            {
                AccountTabPage tab = _accountTabs[i];
                AccountTabChip chip;
                if (_tabChips.TryGetValue(tab, out chip))
                {
                    chip.UpdateVisual(tab == _activeTab, showClose);
                }
            }
        }

        private void ApplyLanguageToUi()
        {
            if (IsDisposed)
            {
                return;
            }

            string prof = _activeTab != null ? _activeTab.ProfileName : _primaryProfileName;
            Text = "Optimizer · [" + prof + "] — SoulForge Desktop";

            _reloadBtn.Text = I18n.T(_lang, "btn.reload");
            _langBtn.Text = I18n.T(_lang, "btn.lang");
            _exitBtn.Text = I18n.T(_lang, "btn.exit");
            _updateReloadNowBtn.Text = I18n.T(_lang, "upd.btn.reloadNow");
            _updateDeferBtn.Text = I18n.T(_lang, "upd.btn.defer");
            _updateExeBtn.Text = I18n.T(_lang, "upd.btn.updateExe");
            RefreshUpdateBanner();

            _toolTip.SetToolTip(_reloadBtn, I18n.T(_lang, "tip.reload"));
            _toolTip.SetToolTip(_autoUpdateBtn, I18n.T(_lang, "tip.autoupdate"));
            _toolTip.SetToolTip(_langBtn, I18n.T(_lang, "tip.lang"));
            _toolTip.SetToolTip(_exitBtn, I18n.T(_lang, "tip.exit"));
            _toolTip.SetToolTip(_addTabBtn, I18n.T(_lang, "tip.addtab"));

            _tray.SetActiveProfile(prof);
            _tray.ApplyLanguage(_lang);
            UpdateHubVisuals();
        }

        private void UpdateHubVisuals()
        {
            if (IsDisposed)
            {
                return;
            }

            bool assistantOn = _activeTab != null && _activeTab.AssistantModeOn;
            int pendingCount = _activeTab != null ? _activeTab.PendingCount : 0;
            string pendingSummary = _activeTab != null ? _activeTab.PendingSummary : string.Empty;

            if (_autoUpdateEnabled)
            {
                _autoUpdateBtn.Text = I18n.T(_lang, "btn.autoupdate.on");
                _autoUpdateBtn.SetPalette(
                    Color.FromArgb(24, 70, 46),
                    Color.FromArgb(30, 88, 58),
                    Color.FromArgb(62, 148, 96),
                    Color.FromArgb(148, 246, 180));
            }
            else
            {
                _autoUpdateBtn.Text = I18n.T(_lang, "btn.autoupdate.off");
                _autoUpdateBtn.SetPalette(
                    Color.FromArgb(56, 32, 46),
                    Color.FromArgb(74, 42, 60),
                    Color.FromArgb(124, 68, 86),
                    Color.FromArgb(240, 174, 186));
            }

            if (pendingCount > 0)
            {
                _queueBtn.Text = I18n.Format(_lang, "badge.pending.n", pendingCount);
                _queueBtn.SetPalette(
                    Color.FromArgb(88, 58, 18),
                    Color.FromArgb(112, 74, 22),
                    Color.FromArgb(224, 168, 62),
                    Color.FromArgb(255, 220, 128));
                _toolTip.SetToolTip(_queueBtn, I18n.Format(_lang, "tip.queue.pending", pendingCount, string.IsNullOrEmpty(pendingSummary) ? "-" : pendingSummary));
            }
            else
            {
                _queueBtn.Text = I18n.T(_lang, "badge.pending.zero");
                _queueBtn.SetPalette(
                    Color.FromArgb(29, 26, 40),
                    Color.FromArgb(46, 42, 64),
                    Color.FromArgb(46, 42, 64),
                    Color.FromArgb(165, 160, 184));
                _toolTip.SetToolTip(_queueBtn, I18n.T(_lang, "tip.queue.empty"));
            }

            if (_activeTab != null && _activeTab.IsLicenseChecking)
            {
                _licenseBtn.Text = I18n.T(_lang, "lic.btn.checking");
                _licenseBtn.SetPalette(
                    Color.FromArgb(29, 26, 40),
                    Color.FromArgb(46, 42, 64),
                    Color.FromArgb(46, 42, 64),
                    Color.FromArgb(165, 160, 184));
            }
            else if (_activeTab != null && _activeTab.IsLicenseValid)
            {
                bool isTrial = string.Equals(_activeTab.LicenseResult.Plan, "trial", StringComparison.OrdinalIgnoreCase);
                _licenseBtn.Text = LicenseVerifier.FormatShortStatus(_activeTab.LicenseResult, _lang);
                if (isTrial)
                {
                    _licenseBtn.SetPalette(
                        Color.FromArgb(62, 46, 18),
                        Color.FromArgb(84, 62, 24),
                        Color.FromArgb(245, 183, 59),
                        Color.FromArgb(255, 208, 102));
                }
                else
                {
                    _licenseBtn.SetPalette(
                        Color.FromArgb(24, 64, 44),
                        Color.FromArgb(30, 82, 56),
                        Color.FromArgb(52, 199, 123),
                        Color.FromArgb(182, 248, 212));
                }
            }
            else
            {
                _licenseBtn.Text = I18n.T(_lang, "lic.btn.blocked");
                _licenseBtn.SetPalette(
                    Color.FromArgb(64, 24, 34),
                    Color.FromArgb(86, 30, 44),
                    Color.FromArgb(224, 82, 96),
                    Color.FromArgb(255, 192, 200));
            }
            _toolTip.SetToolTip(_licenseBtn, I18n.T(_lang, "lic.tip"));

            _tray.SetAutoUpdateChecked(_autoUpdateEnabled);
            _tray.SetStatusSummary(assistantOn, pendingCount);
            RefreshTabChips();
        }

        private async void OnLicenseButtonClick(object sender, EventArgs e)
        {
            if (_activeTab == null) return;
            AccountTabPage tab = _activeTab;
            LicenseCheckResult res = tab.LicenseResult;
            using (Form dlg = new Form())
            {
                dlg.Text = I18n.Format(_lang, "lic.dialog.title", tab.ProfileName);
                dlg.Width = 480;
                dlg.Height = 310;
                dlg.BackColor = Color.FromArgb(29, 26, 40);
                dlg.ForeColor = Color.FromArgb(242, 240, 247);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;

                string statusTxt = (res != null && res.IsValid)
                    ? LicenseVerifier.FormatShortStatus(res, _lang)
                    : LicenseVerifier.DescribeFailure(res, _lang);
                string activationTxt;
                if (res != null && (string.Equals(res.StatusCode, "already_used", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(res.StatusCode, "already_used_account", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(res.StatusCode, "hwid_mismatch", StringComparison.OrdinalIgnoreCase)))
                {
                    activationTxt = I18n.T(_lang, "lic.dialog.activation.used");
                }
                else if (res != null && (res.IsActivationBound || res.IsHwidBound))
                {
                    activationTxt = I18n.T(_lang, "lic.dialog.activation.bound");
                }
                else
                {
                    activationTxt = I18n.T(_lang, "lic.dialog.activation.pending");
                }
                Label info = new Label();
                info.Left = 16;
                info.Top = 14;
                info.Width = 440;
                info.Height = 112;
                info.ForeColor = (res != null && res.IsValid) ? Color.FromArgb(52, 199, 123) : Color.FromArgb(224, 82, 96);
                info.Text =
                    I18n.T(_lang, "lic.dialog.status") + " " + statusTxt + "\r\n" +
                    I18n.T(_lang, "lic.dialog.plan") + " " + (res != null && !string.IsNullOrEmpty(res.Plan) ? res.Plan : "-") + "\r\n" +
                    I18n.T(_lang, "lic.dialog.id") + " " + (res != null && !string.IsNullOrEmpty(res.LicenseId) ? res.LicenseId : "-") + "\r\n" +
                    I18n.T(_lang, "lic.dialog.expires") + " " + (res != null && !string.IsNullOrEmpty(res.ExpiresAt) ? res.ExpiresAt : "-") + "\r\n" +
                    I18n.T(_lang, "lic.dialog.activation") + " " + activationTxt + "\r\n" +
                    I18n.T(_lang, "lic.dialog.path") + " " + LicenseVerifier.GetLicenseKeyPath(tab.ProfileName);

                Label keyLbl = new Label();
                keyLbl.Left = 16;
                keyLbl.Top = 136;
                keyLbl.Width = 440;
                keyLbl.Text = I18n.T(_lang, "lic.dialog.keyLabel");

                TextBox tb = new TextBox();
                tb.Left = 16;
                tb.Top = 160;
                tb.Width = 434;
                tb.Font = new Font("Consolas", 9.75f, FontStyle.Regular);
                tb.BackColor = Color.FromArgb(20, 18, 28);
                tb.ForeColor = Color.FromArgb(242, 240, 247);
                tb.Text = LicenseVerifier.LoadProfileLicenseKey(tab.ProfileName);

                Button btnSave = new Button();
                btnSave.Text = I18n.T(_lang, "lic.dialog.saveBtn");
                btnSave.Left = 16;
                btnSave.Top = 204;
                btnSave.Width = 160;
                btnSave.Height = 32;
                btnSave.FlatStyle = FlatStyle.Flat;
                btnSave.BackColor = Color.FromArgb(245, 183, 59);
                btnSave.ForeColor = Color.FromArgb(20, 18, 28);
                btnSave.DialogResult = DialogResult.OK;

                Button btnClose = new Button();
                btnClose.Text = I18n.T(_lang, "lic.dialog.closeBtn");
                btnClose.Left = 356;
                btnClose.Top = 204;
                btnClose.Width = 94;
                btnClose.Height = 32;
                btnClose.FlatStyle = FlatStyle.Flat;
                btnClose.BackColor = Color.FromArgb(46, 42, 64);
                btnClose.ForeColor = Color.FromArgb(242, 240, 247);
                btnClose.DialogResult = DialogResult.Cancel;

                dlg.Controls.Add(info);
                dlg.Controls.Add(keyLbl);
                dlg.Controls.Add(tb);
                dlg.Controls.Add(btnSave);
                dlg.Controls.Add(btnClose);
                dlg.AcceptButton = btnSave;
                dlg.CancelButton = btnClose;

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    await tab.ApplyLicenseKeyAndVerifyAsync(tb.Text, _appDir);
                    UpdateHubVisuals();
                }
            }
        }

        private void OnQueueButtonClick(object sender, EventArgs e)
        {
            if (_activeTab != null)
            {
                _activeTab.FocusApprovalQueue();
            }
        }

        private void CloseAccountTab(AccountTabPage tab)
        {
            if (tab == null || _accountTabs.Count <= 1)
            {
                return;
            }

            int idx = _accountTabs.IndexOf(tab);
            AccountTabChip chip;
            if (_tabChips.TryGetValue(tab, out chip))
            {
                _tabsFlow.Controls.Remove(chip);
                _tabChips.Remove(tab);
                chip.Dispose();
            }

            _contentHost.Controls.Remove(tab);
            _accountTabs.Remove(tab);
            tab.Dispose();

            int nextIdx = Math.Max(0, Math.Min(idx - 1, _accountTabs.Count - 1));
            SelectAccountTab(_accountTabs[nextIdx]);
        }

        private async Task<bool> OpenAccountInTabAsync(string profileName)
        {
            string safe = Program.SanitizeProfileName(profileName);
            ProfileManager.EnsureProfileSaved(safe);

            for (int i = 0; i < _accountTabs.Count; i++)
            {
                if (string.Equals(_accountTabs[i].ProfileName, safe, StringComparison.OrdinalIgnoreCase))
                {
                    SelectAccountTab(_accountTabs[i]);
                    return true;
                }
            }

            AccountTabPage tab = AddAccountTabControl(safe, false);
            if (!tab.TryAcquireSecondaryMutex())
            {
                AccountTabChip chip;
                if (_tabChips.TryGetValue(tab, out chip))
                {
                    _tabsFlow.Controls.Remove(chip);
                    _tabChips.Remove(tab);
                    chip.Dispose();
                }
                _contentHost.Controls.Remove(tab);
                _accountTabs.Remove(tab);
                tab.Dispose();
                RefreshTabChips();

                ProfileManager.SignalActivateProfile(safe);
                MessageBox.Show(
                    I18n.Format(_lang, "acct.alreadyOtherWin", safe),
                    I18n.T(_lang, "btn.accounts"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return false;
            }

            SelectAccountTab(tab);
            await tab.InitializeAsync(_appDir);
            return true;
        }

        private void PromptOpenNewAccountTab()
        {
            using (Form dlg = new Form())
            {
                dlg.Text = I18n.T(_lang, "acct.quickTitle");
                dlg.Width = 370;
                dlg.Height = 170;
                dlg.BackColor = Color.FromArgb(29, 26, 40);
                dlg.ForeColor = Color.FromArgb(242, 240, 247);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;

                Label lbl = new Label();
                lbl.Text = I18n.T(_lang, "acct.quickPrompt");
                lbl.Left = 14;
                lbl.Top = 14;
                lbl.Width = 330;

                ComboBox cb = new ComboBox();
                cb.Left = 14;
                cb.Top = 42;
                cb.Width = 325;
                cb.DropDownStyle = ComboBoxStyle.DropDown;
                cb.BackColor = Color.FromArgb(20, 18, 28);
                cb.ForeColor = Color.FromArgb(242, 240, 247);

                List<string> saved = ProfileManager.LoadProfiles();
                for (int i = 0; i < saved.Count; i++)
                {
                    cb.Items.Add(saved[i]);
                }
                cb.Text = saved.Contains("alt1") ? "alt2" : "alt1";

                Button ok = new Button();
                ok.Text = I18n.T(_lang, "acct.openBtn");
                ok.Left = 175;
                ok.Top = 84;
                ok.Width = 85;
                ok.Height = 28;
                ok.FlatStyle = FlatStyle.Flat;
                ok.BackColor = Color.FromArgb(245, 183, 59);
                ok.ForeColor = Color.FromArgb(20, 18, 28);
                ok.DialogResult = DialogResult.OK;

                Button cancel = new Button();
                cancel.Text = I18n.T(_lang, "acct.cancelBtn");
                cancel.Left = 266;
                cancel.Top = 84;
                cancel.Width = 73;
                cancel.Height = 28;
                cancel.FlatStyle = FlatStyle.Flat;
                cancel.BackColor = Color.FromArgb(46, 42, 64);
                cancel.ForeColor = Color.FromArgb(242, 240, 247);
                cancel.DialogResult = DialogResult.Cancel;

                dlg.Controls.Add(lbl);
                dlg.Controls.Add(cb);
                dlg.Controls.Add(ok);
                dlg.Controls.Add(cancel);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;

                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(cb.Text))
                {
                    BeginOpenAccountInTab(cb.Text);
                }
            }
        }

        private async void BeginOpenAccountInTab(string profileName)
        {
            await OpenAccountInTabAsync(profileName);
        }

        private async void OnAccountTabStateChanged(AccountTabPage tab)
        {
            if (IsDisposed)
            {
                return;
            }
            if (tab == _activeTab)
            {
                UpdateHubVisuals();
                RestoreSteadyTrayState();
            }
            else
            {
                RefreshTabChips();
            }

            if (_pendingExeAutoApplyWhenIdle && !AnyTabApprovalRunning())
            {
                _pendingExeAutoApplyWhenIdle = false;
                await ApplyPendingBinaryUpdateAsync(true);
                return;
            }

            if (_pendingReloadWhenIdle && !AnyTabApprovalRunning())
            {
                await ExecutePendingScriptReloadAsync();
            }
        }

        private bool AnyTabApprovalRunning()
        {
            for (int i = 0; i < _accountTabs.Count; i++)
            {
                if (_accountTabs[i].IsApprovalRunning)
                {
                    return true;
                }
            }
            return false;
        }

        private void OnAccountTabExternalUrlRequested(AccountTabPage tab, string url)
        {
            if (IsDisposed || string.IsNullOrEmpty(url))
            {
                return;
            }
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri))
            {
                return;
            }
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(uri.AbsoluteUri);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                _tray.ShowBalloon("SoulForge Desktop", ex.Message, ToolTipIcon.Warning);
            }
        }

        private async void OnScriptUpdateActionRequested(AccountTabPage tab, string action)
        {
            if (IsDisposed) return;
            if (string.Equals(action, "reload", StringComparison.OrdinalIgnoreCase))
            {
                await ExecutePendingScriptReloadAsync();
            }
            else if (string.Equals(action, "defer", StringComparison.OrdinalIgnoreCase))
            {
                DeferPendingScriptReload();
            }
        }

        private void ShowScriptUpdateBanner(string version)
        {
            _pendingScriptReload = true;
            _pendingUpdateVersion = string.IsNullOrEmpty(version) ? "nova" : version;
            _pendingReloadWhenIdle = false;
            _deferredReloadTimer.Stop();
            RefreshUpdateBanner();
            for (int i = 0; i < _accountTabs.Count; i++)
            {
                _accountTabs[i].NotifyScriptUpdateReady(_pendingUpdateVersion, DeferReloadMinutes);
            }
        }

        private void ShowBinaryUpdateBanner(string version, string exeUrl, string exeSha)
        {
            _pendingExeVersion = version ?? string.Empty;
            _pendingExeUrl = exeUrl ?? string.Empty;
            _pendingExeSha = exeSha ?? string.Empty;
            RefreshUpdateBanner();
        }

        private void RefreshUpdateBanner()
        {
            if (IsDisposed || _updateBanner == null) return;
            bool hasExe = !string.IsNullOrEmpty(_pendingExeUrl) && !string.IsNullOrEmpty(_pendingExeSha);
            bool show = _pendingScriptReload || hasExe;
            _updateBanner.Visible = show;
            if (!show) return;

            _updateReloadNowBtn.Visible = _pendingScriptReload;
            _updateDeferBtn.Visible = _pendingScriptReload;
            _updateExeBtn.Visible = hasExe;

            if (hasExe && _pendingExeAutoApplyWhenIdle)
            {
                _updateBannerLabel.Text = I18n.Format(_lang, "upd.banner.waitingQueue", "v" + _pendingExeVersion.TrimStart('v', 'V'));
            }
            else if (_pendingScriptReload && _pendingReloadWhenIdle)
            {
                _updateBannerLabel.Text = I18n.Format(_lang, "upd.banner.waitingQueue", _pendingUpdateVersion);
            }
            else if (_pendingScriptReload && _deferredReloadTimer != null && _deferredReloadTimer.Enabled)
            {
                _updateBannerLabel.Text = I18n.Format(_lang, "upd.banner.deferred", _pendingUpdateVersion, DeferReloadMinutes);
            }
            else if (_pendingScriptReload)
            {
                _updateBannerLabel.Text = I18n.Format(_lang, "upd.banner.ready", _pendingUpdateVersion);
            }
            else
            {
                _updateBannerLabel.Text = I18n.Format(_lang, "upd.banner.exeReady", "v" + _pendingExeVersion.TrimStart('v', 'V'));
            }
        }

        private void DeferPendingScriptReload()
        {
            if (!_pendingScriptReload || IsDisposed) return;
            _pendingReloadWhenIdle = false;
            _deferredReloadTimer.Stop();
            _deferredReloadTimer.Start();
            RefreshUpdateBanner();
        }

        private async Task ExecutePendingScriptReloadAsync()
        {
            if (!_pendingScriptReload || IsDisposed) return;
            if (AnyTabApprovalRunning())
            {
                _pendingReloadWhenIdle = true;
                RefreshUpdateBanner();
                return;
            }
            _pendingReloadWhenIdle = false;
            _deferredReloadTimer.Stop();
            _pendingScriptReload = false;
            await ReloadAllTabsAsync();
            RefreshUpdateBanner();
            _tray.ShowBalloon(I18n.T(_lang, "btn.reload"), I18n.T(_lang, "msg.scriptReloaded"), ToolTipIcon.Info);
        }

        private async Task TriggerForcedBinaryUpdateAsync(string version, string exeUrl, string exeSha)
        {
            ShowBinaryUpdateBanner(version, exeUrl, exeSha);
            if (string.IsNullOrEmpty(exeSha) || string.Equals(_lastAutoExeAttemptSha, exeSha, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            _lastAutoExeAttemptSha = exeSha;
            if (AnyTabApprovalRunning())
            {
                _pendingExeAutoApplyWhenIdle = true;
                RefreshUpdateBanner();
                return;
            }
            await ApplyPendingBinaryUpdateAsync(true);
        }

        private async Task ApplyPendingBinaryUpdateAsync(bool silent = false)
        {
            if (_busy || string.IsNullOrEmpty(_pendingExeUrl) || string.IsNullOrEmpty(_pendingExeSha))
            {
                return;
            }
            if (AnyTabApprovalRunning())
            {
                _pendingExeAutoApplyWhenIdle = true;
                RefreshUpdateBanner();
                return;
            }
            _pendingExeAutoApplyWhenIdle = false;
            _updateBanner.Visible = true;
            _updateBannerLabel.Text = I18n.Format(_lang, "upd.banner.exeUpdating", "v" + _pendingExeVersion.TrimStart('v', 'V'));
            SetBusy(true);
            UpdateResult res = null;
            try
            {
                res = await Updater.DownloadAndStageExeUpdateAsync(_appDir, _pendingExeUrl, _pendingExeSha, _pendingExeVersion);
            }
            finally
            {
                SetBusy(false);
            }
            if (res == null || !res.Success)
            {
                string errMsg = res != null ? res.Message : I18n.T(_lang, "msg.error");
                RefreshUpdateBanner();
                if (silent)
                {
                    _tray.ShowBalloon(I18n.T(_lang, "msg.updateTitle"), errMsg, ToolTipIcon.Warning);
                }
                else
                {
                    MessageBox.Show(errMsg, I18n.T(_lang, "msg.updateTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return;
            }
            if (res.BinaryUpdated)
            {
                _tray.ShowBalloon(I18n.T(_lang, "msg.updateTitle"), I18n.T(_lang, "upd.exeRestarting"), ToolTipIcon.Info);
                string newExe = Path.Combine(_appDir, "OtimizadorSoulForge.exe");
                try
                {
                    Process.Start(newExe, "--profile \"" + _primaryProfileName + "\" --wait-pid " + Process.GetCurrentProcess().Id);
                }
                catch { }
                ExitApplication();
            }
            else
            {
                _pendingExeUrl = string.Empty;
                _pendingExeSha = string.Empty;
                RefreshUpdateBanner();
            }
        }

        private void OnAccountTabBalloonRequested(AccountTabPage tab, string title, string body, ToolTipIcon icon)
        {
            if (IsDisposed)
            {
                return;
            }
            _tray.ShowBalloon("[" + tab.ProfileName + "] " + title, body, icon);
        }

        private void OnRosterBusUpdated(string busJson)
        {
            if (IsDisposed)
            {
                return;
            }
            for (int i = 0; i < _accountTabs.Count; i++)
            {
                _accountTabs[i].SendRosterBusJson(busJson);
            }
        }

        private void OnAccountTabLanguageChanged(AccountTabPage tab, string nextLang)
        {
            if (IsDisposed)
            {
                return;
            }
            if (tab == _activeTab)
            {
                _lang = I18n.Normalize(nextLang);
                ApplyLanguageToUi();
            }
        }

        private void OnAccountTabInitFailed(AccountTabPage tab, Exception ex)
        {
            if (IsDisposed)
            {
                return;
            }

            if (ex is WebView2RuntimeNotFoundException)
            {
                _tray.SetState(TrayState.SafetyStop, "WebView2");
                MessageBox.Show(I18n.T(_lang, "msg.wv2Missing"), "SoulForge Desktop", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            else
            {
                _tray.SetState(TrayState.SafetyStop, I18n.T(_lang, "msg.error"));
                MessageBox.Show(ex.Message, "SoulForge Desktop - " + I18n.T(_lang, "msg.error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (_activateMsgId != 0 && m.Msg == (int)_activateMsgId)
            {
                ShowAndActivate();
                return;
            }
            base.WndProc(ref m);
        }

        private void CleanupOldExecutable()
        {
            DateTime nowUtc = DateTime.UtcNow;
            try
            {
                string[] oldFiles = Directory.GetFiles(_appDir, "OtimizadorSoulForge.exe*.old");
                for (int i = 0; i < oldFiles.Length; i++)
                {
                    try { File.Delete(oldFiles[i]); } catch { }
                }

                string[] staleAppFiles = new string[] { "optimizer.user.js.tmp", "optimizer.user.js.bak" };
                for (int i = 0; i < staleAppFiles.Length; i++)
                {
                    string path = Path.Combine(_appDir, staleAppFiles[i]);
                    if (File.Exists(path) && (nowUtc - File.GetLastWriteTimeUtc(path)).TotalHours > 24)
                    {
                        try { File.Delete(path); } catch { }
                    }
                }
            }
            catch
            {
            }

            try
            {
                string profilesRoot = Path.Combine(ProfileManager.GetRootDir(), "profiles");
                if (Directory.Exists(profilesRoot))
                {
                    string[] logs = Directory.GetFiles(profilesRoot, "*.log", SearchOption.AllDirectories);
                    for (int i = 0; i < logs.Length; i++)
                    {
                        if ((nowUtc - File.GetLastWriteTimeUtc(logs[i])).TotalDays > 7)
                        {
                            try { File.Delete(logs[i]); } catch { }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private bool LoadAutoUpdatePreference()
        {
            try
            {
                if (!File.Exists(_autoUpdatePrefPath))
                {
                    return true;
                }
                string raw = File.ReadAllText(_autoUpdatePrefPath, Encoding.UTF8).Trim();
                if (string.Equals(raw, "0", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                return true;
            }
            catch
            {
                return true;
            }
        }

        private void SaveAutoUpdatePreference(bool enabled)
        {
            try
            {
                string dir = Path.GetDirectoryName(_autoUpdatePrefPath);
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(_autoUpdatePrefPath, enabled ? "1" : "0", Encoding.UTF8);
            }
            catch
            {
            }
        }

        private void OnToggleAutoUpdateClick(object sender, EventArgs e)
        {
            ToggleAutoUpdate();
        }

        private void ToggleAutoUpdate()
        {
            _autoUpdateEnabled = !_autoUpdateEnabled;
            SaveAutoUpdatePreference(_autoUpdateEnabled);
            UpdateHubVisuals();

            _tray.ShowBalloon(
                I18n.T(_lang, "msg.autoUpdTitle"),
                I18n.T(_lang, _autoUpdateEnabled ? "msg.autoUpdOn" : "msg.autoUpdOff"),
                ToolTipIcon.Info);
        }

        private void OnToggleLanguageClick(object sender, EventArgs e)
        {
            ToggleLanguage();
        }

        private void ToggleLanguage()
        {
            string nextLang = I18n.IsEnglish(_lang) ? I18n.LangPtBr : I18n.LangEn;
            _lang = nextLang;
            if (_activeTab != null)
            {
                _activeTab.SetLanguage(nextLang, true);
            }
            else
            {
                I18n.SaveProfileLang(_primaryProfileName, nextLang);
            }
            ApplyLanguageToUi();
            RestoreSteadyTrayState();
        }

        private async void OnMainFormShown(object sender, EventArgs e)
        {
            if (_activeTab != null)
            {
                await _activeTab.InitializeAsync(_appDir);
            }
            StartFileWatcher();
            _updateTimer.Start();
            StartBackgroundUpdateCheck(2500);
        }

        private void StartFileWatcher()
        {
            if (_fileWatcher != null)
            {
                return;
            }

            try
            {
                FileSystemWatcher watcher = new FileSystemWatcher(_appDir, ScriptFileName);
                watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName;
                watcher.SynchronizingObject = this;
                watcher.Changed += OnScriptFileEvent;
                watcher.Created += OnScriptFileEvent;
                watcher.Renamed += OnScriptFileRenamed;
                watcher.EnableRaisingEvents = true;
                _fileWatcher = watcher;
            }
            catch
            {
            }
        }

        private void OnScriptFileEvent(object sender, FileSystemEventArgs e)
        {
            ScheduleHotReload();
        }

        private void OnScriptFileRenamed(object sender, RenamedEventArgs e)
        {
            ScheduleHotReload();
        }

        private void ScheduleHotReload()
        {
            if (_suppressWatcher || IsDisposed || _allowExit)
            {
                return;
            }
            _reloadDebounceTimer.Stop();
            _reloadDebounceTimer.Start();
        }

        private async void OnReloadDebounceTick(object sender, EventArgs e)
        {
            _reloadDebounceTimer.Stop();
            if (_suppressWatcher || _busy || IsDisposed || _allowExit)
            {
                return;
            }

            string scriptPath = Path.Combine(_appDir, ScriptFileName);
            if (!File.Exists(scriptPath))
            {
                return;
            }

            string currentSha;
            try
            {
                currentSha = Updater.ComputeSha256(scriptPath);
            }
            catch
            {
                _reloadDebounceTimer.Start();
                return;
            }

            bool anyChanged = false;
            for (int i = 0; i < _accountTabs.Count; i++)
            {
                AccountTabPage tab = _accountTabs[i];
                if (string.IsNullOrEmpty(tab.LastLoadedScriptSha) ||
                    !string.Equals(currentSha, tab.LastLoadedScriptSha, StringComparison.OrdinalIgnoreCase))
                {
                    anyChanged = true;
                    break;
                }
            }
            if (!anyChanged)
            {
                return;
            }

            string ver = Updater.ExtractLocalScriptVersion(scriptPath);
            if (AnyTabApprovalRunning())
            {
                _pendingReloadWhenIdle = true;
                ShowScriptUpdateBanner(ver);
                _tray.ShowBalloon(I18n.T(_lang, "btn.reload"), I18n.Format(_lang, "upd.banner.waitingQueue", _pendingUpdateVersion), ToolTipIcon.Info);
                return;
            }

            SetBusy(true);
            try
            {
                _pendingScriptReload = false;
                _pendingReloadWhenIdle = false;
                _deferredReloadTimer.Stop();
                await ReloadAllTabsAsync();
                RefreshUpdateBanner();
                _tray.ShowBalloon(I18n.T(_lang, "btn.reload"), I18n.T(_lang, "msg.scriptReloaded"), ToolTipIcon.Info);
            }
            catch
            {
                ShowScriptUpdateBanner(ver);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void OnAutoUpdateTimerTick(object sender, EventArgs e)
        {
            await RunBackgroundUpdateCheckAsync();
        }

        private async void StartBackgroundUpdateCheck(int delayMs)
        {
            try
            {
                await Task.Delay(delayMs);
                await RunBackgroundUpdateCheckAsync();
            }
            catch
            {
            }
        }

        private async Task RunBackgroundUpdateCheckAsync()
        {
            if (IsDisposed || _allowExit || _busy)
            {
                return;
            }

            try
            {
                if (_autoUpdateEnabled)
                {
                    SetBusy(true);
                    _suppressWatcher = true;
                    UpdateResult result = null;
                    try
                    {
                        result = await Updater.CheckAndUpdateAsync(_appDir, true);
                    }
                    finally
                    {
                        _suppressWatcher = false;
                        SetBusy(false);
                    }

                    if (IsDisposed || _allowExit || result == null)
                    {
                        return;
                    }

                    if (result.Success && result.BinaryUpdateAvailable)
                    {
                        await TriggerForcedBinaryUpdateAsync(result.RemoteVersion, result.RemoteExeUrl, result.RemoteExeSha256);
                        if (_allowExit || IsDisposed)
                        {
                            return;
                        }
                    }
                    if (result.Success && result.Updated)
                    {
                        _updateAvailable = false;
                        string ver = !string.IsNullOrEmpty(result.RemoteVersion)
                            ? ("v" + result.RemoteVersion.TrimStart('v', 'V'))
                            : result.RemoteOptimizerVersion;
                        RestoreSteadyTrayState();
                        if (AnyTabApprovalRunning())
                        {
                            _pendingReloadWhenIdle = true;
                            ShowScriptUpdateBanner(ver);
                            _tray.ShowBalloon(
                                I18n.T(_lang, "msg.autoUpdTitle"),
                                I18n.Format(_lang, "upd.banner.waitingQueue", ver),
                                ToolTipIcon.Info);
                        }
                        else
                        {
                            SetBusy(true);
                            try
                            {
                                _pendingScriptReload = false;
                                _pendingReloadWhenIdle = false;
                                _deferredReloadTimer.Stop();
                                await ReloadAllTabsAsync();
                                RefreshUpdateBanner();
                                _tray.ShowBalloon(
                                    I18n.T(_lang, "msg.autoUpdTitle"),
                                    I18n.T(_lang, "msg.scriptReloaded"),
                                    ToolTipIcon.Info);
                            }
                            finally
                            {
                                SetBusy(false);
                            }
                        }
                    }
                    return;
                }

                UpdateResult avail = await Updater.CheckAvailableAsync(_appDir);
                if (IsDisposed || _allowExit)
                {
                    return;
                }

                if (avail != null && avail.Success && avail.BinaryUpdateAvailable)
                {
                    await TriggerForcedBinaryUpdateAsync(avail.RemoteVersion, avail.RemoteExeUrl, avail.RemoteExeSha256);
                    if (_allowExit || IsDisposed)
                    {
                        return;
                    }
                }
                if (avail != null && avail.Success && avail.UpdateAvailable)
                {
                    _updateAvailable = true;
                    string ver = !string.IsNullOrEmpty(avail.RemoteVersion)
                        ? ("v" + avail.RemoteVersion.TrimStart('v', 'V'))
                        : avail.RemoteOptimizerVersion;
                    _tray.SetState(TrayState.UpdateAvailable, ver);
                    _tray.ShowBalloon(
                        I18n.T(_lang, "tray.state.update"),
                        I18n.Format(_lang, "msg.updAvail", ver),
                        ToolTipIcon.Info);
                }
            }
            catch
            {
            }
        }

        private void RestoreSteadyTrayState()
        {
            if (_activeTab == null)
            {
                return;
            }

            if (_updateAvailable && _activeTab.BaseTrayState != TrayState.SafetyStop)
            {
                _tray.SetState(TrayState.UpdateAvailable, I18n.T(_lang, "tray.state.update"));
                return;
            }

            if (_activeTab.PendingCount > 0 && _activeTab.BaseTrayState != TrayState.SafetyStop)
            {
                _tray.SetState(TrayState.PendingApproval, I18n.Format(_lang, "badge.pending.n", _activeTab.PendingCount));
                return;
            }

            switch (_activeTab.BaseTrayState)
            {
                case TrayState.Assistant:
                    _tray.SetState(TrayState.Assistant, I18n.T(_lang, "tray.state.assistant"));
                    break;
                case TrayState.Paused:
                    _tray.SetState(TrayState.Paused, I18n.T(_lang, "tray.state.paused"));
                    break;
                case TrayState.SafetyStop:
                    _tray.SetState(TrayState.SafetyStop, I18n.T(_lang, "tray.state.stopped"));
                    break;
                default:
                    _tray.SetState(TrayState.Running, I18n.T(_lang, "tray.state.running"));
                    break;
            }
        }

        private async void OnReloadClick(object sender, EventArgs e)
        {
            await ReloadActiveTabAsync();
        }

        private async void BeginReloadFromTray()
        {
            await ReloadActiveTabAsync();
        }

        private async Task ReloadActiveTabAsync()
        {
            if (_busy || _activeTab == null)
            {
                return;
            }

            SetBusy(true);
            try
            {
                await _activeTab.ReloadAsync(_appDir);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "SoulForge Desktop - " + I18n.T(_lang, "msg.error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task ReloadAllTabsAsync()
        {
            for (int i = 0; i < _accountTabs.Count; i++)
            {
                try
                {
                    await _accountTabs[i].ReloadAsync(_appDir);
                }
                catch
                {
                }
            }
        }

        private async void BeginCheckUpdateFromTray()
        {
            await CheckUpdateInteractiveAsync();
        }

        private async Task CheckUpdateInteractiveAsync()
        {
            if (_busy)
            {
                return;
            }

            SetBusy(true);
            _suppressWatcher = true;
            UpdateResult result = null;
            try
            {
                result = await Updater.CheckAndUpdateAsync(_appDir, true);
            }
            finally
            {
                _suppressWatcher = false;
                SetBusy(false);
            }

            if (result == null)
            {
                return;
            }

            if (result.Success && result.BinaryUpdateAvailable)
            {
                await TriggerForcedBinaryUpdateAsync(result.RemoteVersion, result.RemoteExeUrl, result.RemoteExeSha256);
                if (_allowExit || IsDisposed)
                {
                    return;
                }
            }

            if (result.Success)
            {
                _updateAvailable = false;
                RestoreSteadyTrayState();
            }

            MessageBox.Show(
                result.Message,
                I18n.T(_lang, "msg.updateTitle"),
                MessageBoxButtons.OK,
                result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);

            if (result.Updated && _activeTab != null && _activeTab.CoreWebView2 != null)
            {
                if (MessageBox.Show(I18n.T(_lang, "msg.reloadAfterUpd"), I18n.T(_lang, "msg.updateTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    await ReloadAllTabsAsync();
                }
            }
        }

        private async void BeginRevalidateShaFromTray()
        {
            await RevalidateReleaseShaInteractiveAsync();
        }

        private async Task RevalidateReleaseShaInteractiveAsync()
        {
            if (_busy)
            {
                return;
            }

            SetBusy(true);
            UpdateResult avail = null;
            try
            {
                avail = await Updater.CheckAvailableAsync(_appDir);
            }
            finally
            {
                SetBusy(false);
            }

            if (avail == null)
            {
                return;
            }

            if (!avail.Success)
            {
                MessageBox.Show(avail.Message, I18n.T(_lang, "msg.shaTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (avail.HashDiffersSameVersion)
            {
                string prompt = I18n.Format(
                    _lang,
                    "msg.shaDiffPrompt",
                    string.IsNullOrEmpty(avail.LocalVersion) ? Updater.AppVersion : avail.LocalVersion.TrimStart('v', 'V'),
                    avail.LocalSha256,
                    avail.RemoteSha256);
                if (MessageBox.Show(prompt, I18n.T(_lang, "msg.shaTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                {
                    return;
                }
            }
            else if (avail.UpdateAvailable)
            {
                string prompt = I18n.Format(
                    _lang,
                    "msg.shaNewerPrompt",
                    string.IsNullOrEmpty(avail.RemoteVersion) ? "?" : avail.RemoteVersion.TrimStart('v', 'V'));
                if (MessageBox.Show(prompt, I18n.T(_lang, "msg.shaTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                {
                    return;
                }
            }
            else
            {
                MessageBox.Show(avail.Message, I18n.T(_lang, "msg.shaTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            SetBusy(true);
            _suppressWatcher = true;
            UpdateResult applyResult = null;
            try
            {
                applyResult = await Updater.CheckAndUpdateAsync(_appDir, false);
            }
            finally
            {
                _suppressWatcher = false;
                SetBusy(false);
            }

            if (applyResult == null)
            {
                return;
            }

            if (applyResult.Success)
            {
                _updateAvailable = false;
                RestoreSteadyTrayState();
            }

            MessageBox.Show(
                applyResult.Message,
                I18n.T(_lang, "msg.shaTitle"),
                MessageBoxButtons.OK,
                applyResult.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);

            if (applyResult.Updated && _activeTab != null && _activeTab.CoreWebView2 != null)
            {
                if (MessageBox.Show(I18n.T(_lang, "msg.reloadAfterSha"), I18n.T(_lang, "msg.shaTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    await ReloadAllTabsAsync();
                }
            }
        }

        private void ShowAccountsManagerDialog()
        {
            using (Form dlg = new Form())
            {
                dlg.Text = I18n.T(_lang, "acct.title");
                dlg.Width = 470;
                dlg.Height = 365;
                dlg.BackColor = Color.FromArgb(29, 26, 40);
                dlg.ForeColor = Color.FromArgb(242, 240, 247);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;

                Label info = new Label();
                info.Text = I18n.T(_lang, "acct.info");
                info.Left = 14;
                info.Top = 12;
                info.Width = 430;
                info.Height = 30;
                info.ForeColor = Color.FromArgb(165, 160, 184);

                CheckedListBox list = new CheckedListBox();
                list.Left = 14;
                list.Top = 44;
                list.Width = 430;
                list.Height = 160;
                list.CheckOnClick = true;
                list.BackColor = Color.FromArgb(20, 18, 28);
                list.ForeColor = Color.FromArgb(242, 240, 247);

                List<string> profileNames = new List<string>();
                Action refreshList = delegate
                {
                    list.Items.Clear();
                    profileNames = ProfileManager.LoadProfiles();
                    for (int i = 0; i < profileNames.Count; i++)
                    {
                        string p = profileNames[i];
                        bool running = ProfileManager.IsProfileRunning(p);
                        bool isCur = _activeTab != null && string.Equals(p, _activeTab.ProfileName, StringComparison.OrdinalIgnoreCase);
                        string label = p + "   [" + I18n.T(_lang, running ? "acct.open" : "acct.closed") + "]" + (isCur ? ("  " + I18n.T(_lang, "acct.current")) : "");
                        list.Items.Add(label, !running);
                    }
                };
                refreshList();

                Button btnOpenTabs = new Button();
                btnOpenTabs.Text = I18n.T(_lang, "acct.openTabs");
                btnOpenTabs.Left = 14;
                btnOpenTabs.Top = 214;
                btnOpenTabs.Width = 148;
                btnOpenTabs.Height = 28;
                btnOpenTabs.FlatStyle = FlatStyle.Flat;
                btnOpenTabs.BackColor = Color.FromArgb(27, 77, 50);
                btnOpenTabs.ForeColor = Color.FromArgb(164, 248, 192);
                btnOpenTabs.Click += delegate
                {
                    List<string> targets = GetCheckedOrSelected(list, profileNames);
                    if (targets.Count == 0)
                    {
                        MessageBox.Show(I18n.T(_lang, "acct.pickOne"), I18n.T(_lang, "btn.accounts"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    for (int i = 0; i < targets.Count; i++)
                    {
                        BeginOpenAccountInTab(targets[i]);
                    }
                    refreshList();
                };

                Button btnOpenWin = new Button();
                btnOpenWin.Text = I18n.T(_lang, "acct.openWin");
                btnOpenWin.Left = 170;
                btnOpenWin.Top = 214;
                btnOpenWin.Width = 140;
                btnOpenWin.Height = 28;
                btnOpenWin.FlatStyle = FlatStyle.Flat;
                btnOpenWin.BackColor = Color.FromArgb(46, 42, 64);
                btnOpenWin.ForeColor = Color.FromArgb(242, 240, 247);
                btnOpenWin.Click += delegate
                {
                    List<string> targets = GetCheckedOrSelected(list, profileNames);
                    if (targets.Count == 0)
                    {
                        MessageBox.Show(I18n.T(_lang, "acct.pickOne"), I18n.T(_lang, "btn.accounts"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    for (int i = 0; i < targets.Count; i++)
                    {
                        ProfileManager.LaunchOrFocusProfile(targets[i], Application.ExecutablePath, _appDir);
                    }
                    refreshList();
                };

                Button btnRemove = new Button();
                btnRemove.Text = I18n.T(_lang, "acct.remove");
                btnRemove.Left = 318;
                btnRemove.Top = 214;
                btnRemove.Width = 126;
                btnRemove.Height = 28;
                btnRemove.FlatStyle = FlatStyle.Flat;
                btnRemove.BackColor = Color.FromArgb(59, 36, 48);
                btnRemove.ForeColor = Color.FromArgb(255, 175, 185);
                btnRemove.Click += delegate
                {
                    int idx = list.SelectedIndex;
                    if (idx < 0 || idx >= profileNames.Count)
                    {
                        return;
                    }
                    string p = profileNames[idx];
                    if (string.Equals(p, "default", StringComparison.OrdinalIgnoreCase))
                    {
                        MessageBox.Show(I18n.T(_lang, "acct.noRemoveDefault"), I18n.T(_lang, "btn.accounts"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    ProfileManager.RemoveProfile(p);
                    refreshList();
                };

                Label lblNew = new Label();
                lblNew.Text = I18n.T(_lang, "acct.newLabel");
                lblNew.Left = 14;
                lblNew.Top = 254;
                lblNew.Width = 280;
                lblNew.ForeColor = Color.FromArgb(165, 160, 184);

                TextBox tbNew = new TextBox();
                tbNew.Left = 14;
                tbNew.Top = 276;
                tbNew.Width = 285;
                tbNew.BackColor = Color.FromArgb(20, 18, 28);
                tbNew.ForeColor = Color.FromArgb(242, 240, 247);

                Button btnAdd = new Button();
                btnAdd.Text = I18n.T(_lang, "acct.addOpen");
                btnAdd.Left = 306;
                btnAdd.Top = 274;
                btnAdd.Width = 138;
                btnAdd.Height = 26;
                btnAdd.FlatStyle = FlatStyle.Flat;
                btnAdd.BackColor = Color.FromArgb(245, 183, 59);
                btnAdd.ForeColor = Color.FromArgb(20, 18, 28);
                btnAdd.Click += delegate
                {
                    if (string.IsNullOrEmpty(tbNew.Text.Trim()))
                    {
                        return;
                    }
                    string safe = Program.SanitizeProfileName(tbNew.Text);
                    tbNew.Text = string.Empty;
                    BeginOpenAccountInTab(safe);
                    refreshList();
                };

                dlg.Controls.Add(info);
                dlg.Controls.Add(list);
                dlg.Controls.Add(btnOpenTabs);
                dlg.Controls.Add(btnOpenWin);
                dlg.Controls.Add(btnRemove);
                dlg.Controls.Add(lblNew);
                dlg.Controls.Add(tbNew);
                dlg.Controls.Add(btnAdd);
                dlg.AcceptButton = btnAdd;

                dlg.ShowDialog(this);
            }
        }

        private static List<string> GetCheckedOrSelected(CheckedListBox list, List<string> profileNames)
        {
            List<string> result = new List<string>();
            for (int i = 0; i < list.CheckedIndices.Count; i++)
            {
                int idx = list.CheckedIndices[i];
                if (idx >= 0 && idx < profileNames.Count)
                {
                    result.Add(profileNames[idx]);
                }
            }
            if (result.Count == 0 && list.SelectedIndex >= 0 && list.SelectedIndex < profileNames.Count)
            {
                result.Add(profileNames[list.SelectedIndex]);
            }
            return result;
        }

        private void OpenAppFolder()
        {
            try
            {
                Process.Start("explorer.exe", _appDir);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "SoulForge Desktop - " + I18n.T(_lang, "msg.error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnExitClick(object sender, EventArgs e)
        {
            ExitApplication();
        }

        private void ShowAndActivate()
        {
            if (IsDisposed)
            {
                return;
            }
            if (!Visible)
            {
                Show();
            }
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            Activate();
        }

        private void ExitApplication()
        {
            _allowExit = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowExit && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                if (!_trayHintShown)
                {
                    _trayHintShown = true;
                    _tray.ShowBalloon(I18n.T(_lang, "tray.minimized.title"), I18n.T(_lang, "tray.minimized.body"), ToolTipIcon.Info);
                }
                return;
            }

            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_updateTimer != null)
            {
                _updateTimer.Stop();
                _updateTimer.Dispose();
            }
            if (_reloadDebounceTimer != null)
            {
                _reloadDebounceTimer.Stop();
                _reloadDebounceTimer.Dispose();
            }
            if (_deferredReloadTimer != null)
            {
                _deferredReloadTimer.Stop();
                _deferredReloadTimer.Dispose();
            }
            if (_fileWatcher != null)
            {
                _fileWatcher.EnableRaisingEvents = false;
                _fileWatcher.Dispose();
                _fileWatcher = null;
            }
            foreach (AccountTabChip chip in _tabChips.Values)
            {
                try { chip.Dispose(); } catch { }
            }
            _tabChips.Clear();
            for (int i = 0; i < _accountTabs.Count; i++)
            {
                try { _accountTabs[i].Dispose(); } catch { }
            }
            _accountTabs.Clear();
            _toolTip.Dispose();
            _tray.Dispose();
            if (_appIcon != null)
            {
                _appIcon.Dispose();
                _appIcon = null;
            }
            _uiFont.Dispose();
            _uiBoldFont.Dispose();
            base.OnFormClosed(e);
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _reloadBtn.Enabled = !busy;
        }
    }
}
