using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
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
        private const string AddTabTag = "ADD_TAB";

        private readonly string _appDir;
        private readonly string _primaryProfileName;
        private readonly string _autoUpdatePrefPath;
        private readonly uint _activateMsgId;

        private readonly ToolStrip _toolStrip;
        private readonly ToolStripButton _profileBadgeItem;
        private readonly ToolStripButton _accountsItem;
        private readonly ToolStripButton _reloadItem;
        private readonly ToolStripButton _updateItem;
        private readonly ToolStripButton _revalidateShaItem;
        private readonly ToolStripButton _autoUpdateItem;
        private readonly ToolStripButton _langItem;
        private readonly ToolStripLabel _assistantBadgeItem;
        private readonly ToolStripLabel _pendingBadgeItem;
        private readonly ToolStripButton _openFolderItem;
        private readonly ToolStripButton _exitItem;

        private readonly TabControl _tabControl;
        private readonly TabPage _addTabPage;
        private readonly List<AccountTabPage> _accountTabs;
        private AccountTabPage _activeTab;

        private readonly TrayIconManager _tray;
        private readonly Timer _updateTimer;
        private readonly Timer _reloadDebounceTimer;
        private FileSystemWatcher _fileWatcher;

        private string _lang;
        private bool _busy;
        private bool _allowExit;
        private bool _trayHintShown;
        private bool _updateAvailable;
        private bool _autoUpdateEnabled;
        private bool _suppressWatcher;
        private bool _handlingAddTab;

        private sealed class DarkColorTable : ProfessionalColorTable
        {
            private static readonly Color Bg = Color.FromArgb(25, 20, 38);
            private static readonly Color BgHover = Color.FromArgb(44, 36, 66);
            private static readonly Color BgPressed = Color.FromArgb(58, 46, 86);
            private static readonly Color Border = Color.FromArgb(62, 50, 88);

            public override Color ToolStripDropDownBackground { get { return Bg; } }
            public override Color ToolStripGradientBegin { get { return Bg; } }
            public override Color ToolStripGradientMiddle { get { return Bg; } }
            public override Color ToolStripGradientEnd { get { return Bg; } }
            public override Color ToolStripBorder { get { return Border; } }
            public override Color ButtonSelectedHighlight { get { return BgHover; } }
            public override Color ButtonSelectedBorder { get { return Color.FromArgb(130, 108, 178); } }
            public override Color ButtonSelectedGradientBegin { get { return BgHover; } }
            public override Color ButtonSelectedGradientMiddle { get { return BgHover; } }
            public override Color ButtonSelectedGradientEnd { get { return BgHover; } }
            public override Color ButtonPressedGradientBegin { get { return BgPressed; } }
            public override Color ButtonPressedGradientMiddle { get { return BgPressed; } }
            public override Color ButtonPressedGradientEnd { get { return BgPressed; } }
            public override Color ButtonCheckedGradientBegin { get { return Color.FromArgb(27, 77, 50); } }
            public override Color ButtonCheckedGradientMiddle { get { return Color.FromArgb(27, 77, 50); } }
            public override Color ButtonCheckedGradientEnd { get { return Color.FromArgb(27, 77, 50); } }
            public override Color SeparatorDark { get { return Border; } }
            public override Color SeparatorLight { get { return Color.FromArgb(35, 28, 52); } }
        }

        private sealed class DarkToolStripRenderer : ToolStripProfessionalRenderer
        {
            public DarkToolStripRenderer() : base(new DarkColorTable())
            {
                RoundedEdges = false;
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                using (Pen p = new Pen(Color.FromArgb(62, 50, 88), 1f))
                {
                    e.Graphics.DrawLine(p, 0, e.ToolStrip.Height - 1, e.ToolStrip.Width, e.ToolStrip.Height - 1);
                }
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.Enabled ? e.Item.ForeColor : Color.FromArgb(120, 112, 138);
                base.OnRenderItemText(e);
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

            ProfileManager.EnsureProfileSaved(_primaryProfileName);
            CleanupOldExecutable();

            Width = 1320;
            Height = 840;
            BackColor = Color.FromArgb(18, 14, 28);
            StartPosition = FormStartPosition.CenterScreen;

            Font barFont = new Font("Segoe UI", 8.75f, FontStyle.Regular);
            Font boldFont = new Font("Segoe UI", 8.75f, FontStyle.Bold);

            _toolStrip = new ToolStrip();
            _toolStrip.Dock = DockStyle.Top;
            _toolStrip.GripStyle = ToolStripGripStyle.Hidden;
            _toolStrip.RenderMode = ToolStripRenderMode.Professional;
            _toolStrip.Renderer = new DarkToolStripRenderer();
            _toolStrip.BackColor = Color.FromArgb(25, 20, 38);
            _toolStrip.ForeColor = Color.FromArgb(243, 238, 230);
            _toolStrip.Padding = new Padding(6, 4, 6, 4);
            _toolStrip.AutoSize = false;
            _toolStrip.Height = 36;
            _toolStrip.Font = barFont;

            _profileBadgeItem = MakeBarButton("[" + _primaryProfileName + "]", boldFont, Color.FromArgb(243, 181, 74), Color.FromArgb(52, 38, 18));
            _profileBadgeItem.Click += OnManageAccountsClick;

            _accountsItem = MakeBarButton("Contas", barFont, Color.FromArgb(243, 238, 230), Color.FromArgb(36, 29, 54));
            _accountsItem.Click += OnManageAccountsClick;

            _reloadItem = MakeBarButton("Recarregar", barFont, Color.FromArgb(243, 238, 230), Color.FromArgb(36, 29, 54));
            _reloadItem.Click += OnReloadClick;

            _updateItem = MakeBarButton("Atualizar", barFont, Color.FromArgb(243, 238, 230), Color.FromArgb(36, 29, 54));
            _updateItem.Click += OnCheckUpdateClick;

            _revalidateShaItem = MakeBarButton("Revalidar SHA-256", barFont, Color.FromArgb(204, 194, 224), Color.FromArgb(36, 29, 54));
            _revalidateShaItem.Click += OnRevalidateShaClick;

            _autoUpdateItem = MakeBarButton("", boldFont, Color.FromArgb(124, 242, 163), Color.FromArgb(27, 77, 50));
            _autoUpdateItem.CheckOnClick = false;
            _autoUpdateItem.Click += OnToggleAutoUpdateClick;

            _langItem = MakeBarButton("", boldFont, Color.FromArgb(182, 224, 255), Color.FromArgb(29, 52, 76));
            _langItem.Click += OnToggleLanguageClick;

            _exitItem = MakeBarButton("Sair", barFont, Color.FromArgb(255, 166, 166), Color.FromArgb(58, 28, 36));
            _exitItem.Alignment = ToolStripItemAlignment.Right;
            _exitItem.Click += OnExitClick;

            _openFolderItem = MakeBarButton("Pasta", barFont, Color.FromArgb(220, 212, 236), Color.FromArgb(36, 29, 54));
            _openFolderItem.Alignment = ToolStripItemAlignment.Right;
            _openFolderItem.Click += OnOpenFolderClick;

            _pendingBadgeItem = MakeBarLabel("", boldFont, Color.FromArgb(165, 156, 184), Color.FromArgb(34, 28, 48));
            _pendingBadgeItem.Alignment = ToolStripItemAlignment.Right;

            _assistantBadgeItem = MakeBarLabel("", boldFont, Color.FromArgb(165, 156, 184), Color.FromArgb(34, 28, 48));
            _assistantBadgeItem.Alignment = ToolStripItemAlignment.Right;

            _toolStrip.Items.Add(_profileBadgeItem);
            _toolStrip.Items.Add(_accountsItem);
            _toolStrip.Items.Add(new ToolStripSeparator());
            _toolStrip.Items.Add(_reloadItem);
            _toolStrip.Items.Add(_updateItem);
            _toolStrip.Items.Add(_revalidateShaItem);
            _toolStrip.Items.Add(_autoUpdateItem);
            _toolStrip.Items.Add(_langItem);
            _toolStrip.Items.Add(_exitItem);
            _toolStrip.Items.Add(_openFolderItem);
            _toolStrip.Items.Add(_pendingBadgeItem);
            _toolStrip.Items.Add(_assistantBadgeItem);

            // Barra de abas estilo navegador (multi-conta isolada por perfil)
            _tabControl = new TabControl();
            _tabControl.Dock = DockStyle.Fill;
            _tabControl.DrawMode = TabDrawMode.OwnerDrawFixed;
            _tabControl.SizeMode = TabSizeMode.Fixed;
            _tabControl.ItemSize = new Size(164, 30);
            _tabControl.Padding = new Point(8, 4);
            _tabControl.Appearance = TabAppearance.Normal;
            _tabControl.DrawItem += OnTabControlDrawItem;
            _tabControl.MouseDown += OnTabControlMouseDown;
            _tabControl.SelectedIndexChanged += OnTabControlSelectedIndexChanged;

            AccountTabPage primaryTab = CreateAccountTab(_primaryProfileName, true);
            _activeTab = primaryTab;
            _tabControl.TabPages.Add(primaryTab);

            _addTabPage = new TabPage("+");
            _addTabPage.Tag = AddTabTag;
            _addTabPage.BackColor = Color.FromArgb(18, 14, 28);
            _tabControl.TabPages.Add(_addTabPage);
            _tabControl.SelectedTab = primaryTab;

            Controls.Add(_tabControl);
            Controls.Add(_toolStrip);
            _tabControl.BringToFront();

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
            UpdateTopBarVisuals();

            _reloadDebounceTimer = new Timer();
            _reloadDebounceTimer.Interval = WatcherDebounceMs;
            _reloadDebounceTimer.Tick += OnReloadDebounceTick;

            _updateTimer = new Timer();
            _updateTimer.Interval = AutoUpdateIntervalMs;
            _updateTimer.Tick += OnAutoUpdateTimerTick;

            Shown += OnMainFormShown;
        }

        private AccountTabPage CreateAccountTab(string profileName, bool isPrimary)
        {
            AccountTabPage tab = new AccountTabPage(profileName, isPrimary);
            tab.StateChanged += OnAccountTabStateChanged;
            tab.BalloonRequested += OnAccountTabBalloonRequested;
            tab.RosterBusUpdated += OnRosterBusUpdated;
            tab.LanguageChanged += OnAccountTabLanguageChanged;
            tab.InitFailed += OnAccountTabInitFailed;
            _accountTabs.Add(tab);
            return tab;
        }

        private static ToolStripButton MakeBarButton(string text, Font font, Color fore, Color back)
        {
            ToolStripButton btn = new ToolStripButton(text);
            btn.DisplayStyle = ToolStripItemDisplayStyle.Text;
            btn.Font = font;
            btn.ForeColor = fore;
            btn.BackColor = back;
            btn.Padding = new Padding(7, 2, 7, 2);
            btn.Margin = new Padding(2, 2, 2, 2);
            btn.AutoSize = true;
            return btn;
        }

        private static ToolStripLabel MakeBarLabel(string text, Font font, Color fore, Color back)
        {
            ToolStripLabel lbl = new ToolStripLabel(text);
            lbl.Font = font;
            lbl.ForeColor = fore;
            lbl.BackColor = back;
            lbl.Padding = new Padding(7, 3, 7, 3);
            lbl.Margin = new Padding(3, 2, 3, 2);
            lbl.AutoSize = true;
            return lbl;
        }

        private void ApplyLanguageToUi()
        {
            if (IsDisposed)
            {
                return;
            }

            string prof = _activeTab != null ? _activeTab.ProfileName : _primaryProfileName;
            Text = "Optimizer · [" + prof + "] — SoulForge Desktop";
            _profileBadgeItem.Text = "[" + prof + "]";
            _profileBadgeItem.ToolTipText = I18n.T(_lang, "tip.profile");
            _accountsItem.Text = I18n.T(_lang, "btn.accounts");
            _accountsItem.ToolTipText = I18n.T(_lang, "tip.accounts");
            _reloadItem.Text = I18n.T(_lang, "btn.reload");
            _reloadItem.ToolTipText = I18n.T(_lang, "tip.reload");
            _updateItem.Text = I18n.T(_lang, "btn.update");
            _updateItem.ToolTipText = I18n.T(_lang, "tip.update");
            _revalidateShaItem.Text = I18n.T(_lang, "btn.revalidate");
            _revalidateShaItem.ToolTipText = I18n.T(_lang, "tip.revalidate");
            _autoUpdateItem.ToolTipText = I18n.T(_lang, "tip.autoupdate");
            _langItem.Text = I18n.T(_lang, "btn.lang");
            _langItem.ToolTipText = I18n.T(_lang, "tip.lang");
            _openFolderItem.Text = I18n.T(_lang, "btn.folder");
            _openFolderItem.ToolTipText = I18n.T(_lang, "tip.folder");
            _exitItem.Text = I18n.T(_lang, "btn.exit");
            _exitItem.ToolTipText = I18n.T(_lang, "tip.exit");
            _addTabPage.ToolTipText = I18n.T(_lang, "tip.addtab");

            _tray.SetActiveProfile(prof);
            _tray.ApplyLanguage(_lang);
            UpdateTopBarVisuals();
        }

        private void UpdateTopBarVisuals()
        {
            if (IsDisposed)
            {
                return;
            }

            bool assistantOn = _activeTab != null && _activeTab.AssistantModeOn;
            int pendingCount = _activeTab != null ? _activeTab.PendingCount : 0;

            _autoUpdateItem.Checked = _autoUpdateEnabled;
            if (_autoUpdateEnabled)
            {
                _autoUpdateItem.Text = I18n.T(_lang, "btn.autoupdate.on");
                _autoUpdateItem.ForeColor = Color.FromArgb(124, 242, 163);
                _autoUpdateItem.BackColor = Color.FromArgb(27, 77, 50);
            }
            else
            {
                _autoUpdateItem.Text = I18n.T(_lang, "btn.autoupdate.off");
                _autoUpdateItem.ForeColor = Color.FromArgb(238, 166, 178);
                _autoUpdateItem.BackColor = Color.FromArgb(59, 36, 48);
            }

            if (assistantOn)
            {
                _assistantBadgeItem.Text = I18n.T(_lang, "badge.assistant.on");
                _assistantBadgeItem.ForeColor = Color.FromArgb(127, 216, 255);
                _assistantBadgeItem.BackColor = Color.FromArgb(26, 69, 94);
            }
            else
            {
                _assistantBadgeItem.Text = I18n.T(_lang, "badge.assistant.off");
                _assistantBadgeItem.ForeColor = Color.FromArgb(165, 156, 184);
                _assistantBadgeItem.BackColor = Color.FromArgb(34, 28, 48);
            }

            if (pendingCount > 0)
            {
                _pendingBadgeItem.Text = I18n.Format(_lang, "badge.pending.n", pendingCount);
                _pendingBadgeItem.ForeColor = Color.FromArgb(255, 209, 102);
                _pendingBadgeItem.BackColor = Color.FromArgb(92, 61, 18);
            }
            else
            {
                _pendingBadgeItem.Text = I18n.T(_lang, "badge.pending.zero");
                _pendingBadgeItem.ForeColor = Color.FromArgb(165, 156, 184);
                _pendingBadgeItem.BackColor = Color.FromArgb(34, 28, 48);
            }

            _tray.SetAutoUpdateChecked(_autoUpdateEnabled);
            _tray.SetStatusSummary(assistantOn, pendingCount);
            _tabControl.Invalidate();
        }

        private void OnTabControlDrawItem(object sender, DrawItemEventArgs e)
        {
            TabPage page = _tabControl.TabPages[e.Index];
            Rectangle rect = e.Bounds;
            bool isSelected = e.Index == _tabControl.SelectedIndex;
            bool isAddTab = string.Equals(Convert.ToString(page.Tag), AddTabTag, StringComparison.Ordinal);

            Color bg = isSelected ? Color.FromArgb(43, 35, 64) : Color.FromArgb(28, 22, 42);
            if (isAddTab)
            {
                bg = Color.FromArgb(32, 26, 48);
            }

            using (SolidBrush br = new SolidBrush(bg))
            {
                e.Graphics.FillRectangle(br, rect);
            }

            using (Pen border = new Pen(Color.FromArgb(62, 50, 88), 1f))
            {
                e.Graphics.DrawRectangle(border, rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
            }

            if (isSelected && !isAddTab)
            {
                using (SolidBrush accent = new SolidBrush(Color.FromArgb(243, 181, 74)))
                {
                    e.Graphics.FillRectangle(accent, rect.X, rect.Y, rect.Width, 3);
                }
            }

            if (isAddTab)
            {
                using (Font plusFont = new Font("Segoe UI", 12f, FontStyle.Bold))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(243, 181, 74)))
                {
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    e.Graphics.DrawString("+", plusFont, tb, rect, sf);
                }
                return;
            }

            AccountTabPage acct = page as AccountTabPage;
            Color dotColor = Color.FromArgb(79, 214, 122);
            if (acct != null)
            {
                if (acct.BaseTrayState == TrayState.SafetyStop) dotColor = Color.FromArgb(224, 82, 79);
                else if (acct.PendingCount > 0) dotColor = Color.FromArgb(245, 185, 66);
                else if (acct.AssistantModeOn) dotColor = Color.FromArgb(79, 195, 247);
                else if (!acct.IsInitialized) dotColor = Color.FromArgb(150, 150, 165);
            }

            using (SolidBrush dot = new SolidBrush(dotColor))
            {
                e.Graphics.FillEllipse(dot, rect.X + 10, rect.Y + (rect.Height - 8) / 2, 8, 8);
            }

            string title = page.Text;
            if (acct != null && acct.PendingCount > 0)
            {
                title = title + " (" + acct.PendingCount + ")";
            }

            Color textColor = isSelected ? Color.FromArgb(250, 246, 240) : Color.FromArgb(182, 174, 200);
            Rectangle textRect = new Rectangle(rect.X + 24, rect.Y, rect.Width - 46, rect.Height);
            using (Font f = new Font("Segoe UI", 8.75f, isSelected ? FontStyle.Bold : FontStyle.Regular))
            using (SolidBrush tb = new SolidBrush(textColor))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Near;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                e.Graphics.DrawString(title, f, tb, textRect, sf);
            }

            if (_accountTabs.Count > 1)
            {
                Rectangle closeRect = GetCloseButtonRect(rect);
                using (Font xf = new Font("Segoe UI", 8.5f, FontStyle.Bold))
                using (SolidBrush xb = new SolidBrush(Color.FromArgb(185, 160, 170)))
                {
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    e.Graphics.DrawString("×", xf, xb, closeRect, sf);
                }
            }
        }

        private static Rectangle GetCloseButtonRect(Rectangle tabRect)
        {
            return new Rectangle(tabRect.Right - 22, tabRect.Y + (tabRect.Height - 16) / 2, 16, 16);
        }

        private void OnTabControlMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            for (int i = 0; i < _tabControl.TabPages.Count; i++)
            {
                Rectangle rect = _tabControl.GetTabRect(i);
                if (!rect.Contains(e.Location))
                {
                    continue;
                }

                TabPage page = _tabControl.TabPages[i];
                if (string.Equals(Convert.ToString(page.Tag), AddTabTag, StringComparison.Ordinal))
                {
                    BeginInvoke(new Action(PromptOpenNewAccountTab));
                    return;
                }

                AccountTabPage acct = page as AccountTabPage;
                if (acct != null && _accountTabs.Count > 1 && GetCloseButtonRect(rect).Contains(e.Location))
                {
                    CloseAccountTab(acct);
                    return;
                }
            }
        }

        private void OnTabControlSelectedIndexChanged(object sender, EventArgs e)
        {
            TabPage sel = _tabControl.SelectedTab;
            if (sel == null)
            {
                return;
            }

            if (string.Equals(Convert.ToString(sel.Tag), AddTabTag, StringComparison.Ordinal))
            {
                if (_handlingAddTab)
                {
                    return;
                }
                _handlingAddTab = true;
                try
                {
                    if (_activeTab != null && _tabControl.TabPages.Contains(_activeTab))
                    {
                        _tabControl.SelectedTab = _activeTab;
                    }
                    BeginInvoke(new Action(PromptOpenNewAccountTab));
                }
                finally
                {
                    _handlingAddTab = false;
                }
                return;
            }

            AccountTabPage acct = sel as AccountTabPage;
            if (acct != null)
            {
                _activeTab = acct;
                _lang = acct.Language;
                ApplyLanguageToUi();
                RestoreSteadyTrayState();
            }
        }

        private void CloseAccountTab(AccountTabPage tab)
        {
            if (tab == null || _accountTabs.Count <= 1)
            {
                return;
            }

            int idx = _tabControl.TabPages.IndexOf(tab);
            _tabControl.TabPages.Remove(tab);
            _accountTabs.Remove(tab);
            tab.Dispose();

            int nextIdx = Math.Max(0, Math.Min(idx - 1, _accountTabs.Count - 1));
            _activeTab = _accountTabs[nextIdx];
            _tabControl.SelectedTab = _activeTab;
            _lang = _activeTab.Language;
            ApplyLanguageToUi();
            RestoreSteadyTrayState();
        }

        private async Task<bool> OpenAccountInTabAsync(string profileName)
        {
            string safe = Program.SanitizeProfileName(profileName);
            ProfileManager.EnsureProfileSaved(safe);

            // Se já está aberta em uma aba desta janela, apenas seleciona
            for (int i = 0; i < _accountTabs.Count; i++)
            {
                if (string.Equals(_accountTabs[i].ProfileName, safe, StringComparison.OrdinalIgnoreCase))
                {
                    _tabControl.SelectedTab = _accountTabs[i];
                    return true;
                }
            }

            // Se já estiver aberta em outra janela, foca aquela janela
            AccountTabPage tab = CreateAccountTab(safe, false);
            if (!tab.TryAcquireSecondaryMutex())
            {
                _accountTabs.Remove(tab);
                tab.Dispose();
                ProfileManager.SignalActivateProfile(safe);
                MessageBox.Show(
                    I18n.Format(_lang, "acct.alreadyOtherWin", safe),
                    I18n.T(_lang, "btn.accounts"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return false;
            }

            int insertIdx = _tabControl.TabPages.IndexOf(_addTabPage);
            if (insertIdx < 0)
            {
                _tabControl.TabPages.Add(tab);
            }
            else
            {
                _tabControl.TabPages.Insert(insertIdx, tab);
            }

            _tabControl.SelectedTab = tab;
            await tab.InitializeAsync(_appDir);
            return true;
        }

        private void PromptOpenNewAccountTab()
        {
            using (Form dlg = new Form())
            {
                dlg.Text = I18n.T(_lang, "acct.quickTitle");
                dlg.Width = 360;
                dlg.Height = 165;
                dlg.BackColor = Color.FromArgb(24, 19, 36);
                dlg.ForeColor = Color.FromArgb(243, 238, 230);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;

                Label lbl = new Label();
                lbl.Text = I18n.T(_lang, "acct.quickPrompt");
                lbl.Left = 14;
                lbl.Top = 14;
                lbl.Width = 320;

                ComboBox cb = new ComboBox();
                cb.Left = 14;
                cb.Top = 40;
                cb.Width = 315;
                cb.DropDownStyle = ComboBoxStyle.DropDown;
                cb.BackColor = Color.FromArgb(16, 13, 26);
                cb.ForeColor = Color.FromArgb(243, 238, 230);

                List<string> saved = ProfileManager.LoadProfiles();
                for (int i = 0; i < saved.Count; i++)
                {
                    cb.Items.Add(saved[i]);
                }
                cb.Text = saved.Contains("alt1") ? "alt2" : "alt1";

                Button ok = new Button();
                ok.Text = I18n.T(_lang, "acct.openBtn");
                ok.Left = 165;
                ok.Top = 80;
                ok.Width = 85;
                ok.Height = 28;
                ok.FlatStyle = FlatStyle.Flat;
                ok.BackColor = Color.FromArgb(233, 150, 47);
                ok.ForeColor = Color.FromArgb(30, 18, 6);
                ok.DialogResult = DialogResult.OK;

                Button cancel = new Button();
                cancel.Text = I18n.T(_lang, "acct.cancelBtn");
                cancel.Left = 256;
                cancel.Top = 80;
                cancel.Width = 73;
                cancel.Height = 28;
                cancel.FlatStyle = FlatStyle.Flat;
                cancel.BackColor = Color.FromArgb(44, 36, 66);
                cancel.ForeColor = Color.FromArgb(243, 238, 230);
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

        private void OnAccountTabStateChanged(AccountTabPage tab)
        {
            if (IsDisposed)
            {
                return;
            }
            if (tab == _activeTab)
            {
                UpdateTopBarVisuals();
                RestoreSteadyTrayState();
            }
            else
            {
                _tabControl.Invalidate();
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
                MessageBox.Show(
                    I18n.T(_lang, "msg.wv2Missing"),
                    "SoulForge Desktop",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            else
            {
                _tray.SetState(TrayState.SafetyStop, I18n.T(_lang, "msg.error"));
                MessageBox.Show(
                    ex.Message,
                    "SoulForge Desktop - " + I18n.T(_lang, "msg.error"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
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
            try
            {
                string oldPath = Path.Combine(_appDir, "OtimizadorSoulForge.exe.old");
                if (File.Exists(oldPath))
                {
                    File.Delete(oldPath);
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
            UpdateTopBarVisuals();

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
            StartBackgroundUpdateCheck(10000);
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

            await ReloadAllTabsAsync();
            _tray.ShowBalloon(I18n.T(_lang, "btn.reload"), I18n.T(_lang, "msg.scriptReloaded"), ToolTipIcon.Info);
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

                    if (result.Success && result.Updated)
                    {
                        _updateAvailable = false;
                        string ver = !string.IsNullOrEmpty(result.RemoteVersion)
                            ? ("v" + result.RemoteVersion.TrimStart('v', 'V'))
                            : result.RemoteOptimizerVersion;
                        await ReloadAllTabsAsync();
                        RestoreSteadyTrayState();
                        _tray.ShowBalloon(
                            I18n.T(_lang, "msg.autoUpdTitle"),
                            I18n.Format(_lang, "msg.updApplied", ver),
                            ToolTipIcon.Info);
                    }
                    return;
                }

                UpdateResult avail = await Updater.CheckAvailableAsync(_appDir);
                if (IsDisposed || _allowExit)
                {
                    return;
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

        private async void OnCheckUpdateClick(object sender, EventArgs e)
        {
            await CheckUpdateInteractiveAsync();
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
                DialogResult answer = MessageBox.Show(
                    I18n.T(_lang, "msg.reloadAfterUpd"),
                    I18n.T(_lang, "msg.updateTitle"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (answer == DialogResult.Yes)
                {
                    await ReloadAllTabsAsync();
                }
            }
        }

        private async void OnRevalidateShaClick(object sender, EventArgs e)
        {
            await RevalidateReleaseShaInteractiveAsync();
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

        private void OnManageAccountsClick(object sender, EventArgs e)
        {
            ShowAccountsManagerDialog();
        }

        private void ShowAccountsManagerDialog()
        {
            using (Form dlg = new Form())
            {
                dlg.Text = I18n.T(_lang, "acct.title");
                dlg.Width = 470;
                dlg.Height = 365;
                dlg.BackColor = Color.FromArgb(24, 19, 36);
                dlg.ForeColor = Color.FromArgb(243, 238, 230);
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
                info.ForeColor = Color.FromArgb(204, 194, 224);

                CheckedListBox list = new CheckedListBox();
                list.Left = 14;
                list.Top = 44;
                list.Width = 430;
                list.Height = 160;
                list.CheckOnClick = true;
                list.BackColor = Color.FromArgb(16, 13, 26);
                list.ForeColor = Color.FromArgb(243, 238, 230);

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
                btnOpenWin.BackColor = Color.FromArgb(44, 36, 66);
                btnOpenWin.ForeColor = Color.FromArgb(243, 238, 230);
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
                lblNew.ForeColor = Color.FromArgb(204, 194, 224);

                TextBox tbNew = new TextBox();
                tbNew.Left = 14;
                tbNew.Top = 276;
                tbNew.Width = 285;
                tbNew.BackColor = Color.FromArgb(16, 13, 26);
                tbNew.ForeColor = Color.FromArgb(243, 238, 230);

                Button btnAdd = new Button();
                btnAdd.Text = I18n.T(_lang, "acct.addOpen");
                btnAdd.Left = 306;
                btnAdd.Top = 274;
                btnAdd.Width = 138;
                btnAdd.Height = 26;
                btnAdd.FlatStyle = FlatStyle.Flat;
                btnAdd.BackColor = Color.FromArgb(233, 150, 47);
                btnAdd.ForeColor = Color.FromArgb(30, 18, 6);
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

        private void OnOpenFolderClick(object sender, EventArgs e)
        {
            OpenAppFolder();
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
            if (_fileWatcher != null)
            {
                _fileWatcher.EnableRaisingEvents = false;
                _fileWatcher.Dispose();
                _fileWatcher = null;
            }
            for (int i = 0; i < _accountTabs.Count; i++)
            {
                try { _accountTabs[i].Dispose(); } catch { }
            }
            _accountTabs.Clear();
            _tray.Dispose();
            base.OnFormClosed(e);
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _reloadItem.Enabled = !busy;
            _updateItem.Enabled = !busy;
            _revalidateShaItem.Enabled = !busy;
        }
    }
}
