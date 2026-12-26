using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SoulForgeDesktop
{
    public sealed class AccountTabPage : Panel
    {
        private const string GameUrl = "https://jogar.soulforgeidle.com/";
        private const string GameOrigin = "https://jogar.soulforgeidle.com";
        private const string ScriptFileName = "optimizer.user.js";

        private readonly string _profileName;
        private readonly string _dataDir;
        private readonly string _webViewDir;
        private readonly bool _isPrimary;
        private readonly WebView2 _webView;
        private readonly JavaScriptSerializer _json;
        private readonly Panel _licenseOverlay;
        private readonly Label _licTitleLabel;
        private readonly Label _licReasonLabel;
        private readonly Label _licPromptLabel;
        private readonly TextBox _licKeyBox;
        private readonly Button _licActivateBtn;

        private Mutex _secondaryMutex;
        private bool _ownsSecondaryMutex;
        private string _registeredScriptId;
        private string _lastLoadedScriptSha;
        private string _lastAppDir;
        private LicenseCheckResult _licenseResult;
        private bool _licenseChecking;
        private string _lang;
        private bool _initialized;
        private bool _assistantModeOn;
        private bool _approvalRunning;
        private int _pendingCount;
        private string _pendingSummary;
        private TrayState _baseTrayState;
        private string _lastApprovalBalloonSig;
        private string _lastSafetyBalloonSig;

        public event Action<AccountTabPage> StateChanged;
        public event Action<AccountTabPage, string, string, ToolTipIcon> BalloonRequested;
        public event Action<string> RosterBusUpdated;
        public event Action<AccountTabPage, string> LanguageChanged;
        public event Action<AccountTabPage, Exception> InitFailed;
        public event Action<AccountTabPage, string> ScriptUpdateActionRequested;
        public event Action<AccountTabPage, string> ExternalUrlRequested;

        public AccountTabPage(string profileName, bool isPrimary)
        {
            _profileName = Program.SanitizeProfileName(profileName);
            _isPrimary = isPrimary;
            _dataDir = ProfileManager.GetProfileDataDir(_profileName);
            _webViewDir = ProfileManager.GetProfileWebViewDir(_profileName);
            _lang = I18n.LoadProfileLang(_profileName);
            _json = new JavaScriptSerializer();
            _json.MaxJsonLength = 2 * 1024 * 1024;
            _baseTrayState = TrayState.Paused;

            _pendingSummary = string.Empty;
            Dock = DockStyle.Fill;
            BackColor = Color.FromArgb(20, 18, 28);
            Padding = Padding.Empty;

            _webView = new WebView2();
            _webView.Dock = DockStyle.Fill;
            Controls.Add(_webView);

            _licenseOverlay = new Panel();
            _licenseOverlay.Dock = DockStyle.Fill;
            _licenseOverlay.BackColor = Color.FromArgb(20, 18, 28);
            _licenseOverlay.Visible = false;

            Panel card = new Panel();
            card.Width = 480;
            card.Height = 250;
            card.BackColor = Color.FromArgb(29, 26, 40);
            card.BorderStyle = BorderStyle.FixedSingle;

            _licTitleLabel = new Label();
            _licTitleLabel.Left = 20;
            _licTitleLabel.Top = 18;
            _licTitleLabel.Width = 440;
            _licTitleLabel.Height = 28;
            _licTitleLabel.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
            _licTitleLabel.ForeColor = Color.FromArgb(245, 183, 59);

            _licReasonLabel = new Label();
            _licReasonLabel.Left = 20;
            _licReasonLabel.Top = 52;
            _licReasonLabel.Width = 440;
            _licReasonLabel.Height = 42;
            _licReasonLabel.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            _licReasonLabel.ForeColor = Color.FromArgb(224, 82, 96);

            _licPromptLabel = new Label();
            _licPromptLabel.Left = 20;
            _licPromptLabel.Top = 104;
            _licPromptLabel.Width = 440;
            _licPromptLabel.Height = 20;
            _licPromptLabel.Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            _licPromptLabel.ForeColor = Color.FromArgb(242, 240, 247);

            _licKeyBox = new TextBox();
            _licKeyBox.Left = 20;
            _licKeyBox.Top = 130;
            _licKeyBox.Width = 440;
            _licKeyBox.Font = new Font("Consolas", 10f, FontStyle.Regular);
            _licKeyBox.BackColor = Color.FromArgb(20, 18, 28);
            _licKeyBox.ForeColor = Color.FromArgb(242, 240, 247);
            _licKeyBox.Text = LicenseVerifier.LoadProfileLicenseKey(_profileName);

            _licActivateBtn = new Button();
            _licActivateBtn.Left = 20;
            _licActivateBtn.Top = 172;
            _licActivateBtn.Width = 220;
            _licActivateBtn.Height = 36;
            _licActivateBtn.FlatStyle = FlatStyle.Flat;
            _licActivateBtn.FlatAppearance.BorderColor = Color.FromArgb(255, 208, 102);
            _licActivateBtn.BackColor = Color.FromArgb(245, 183, 59);
            _licActivateBtn.ForeColor = Color.FromArgb(20, 18, 28);
            _licActivateBtn.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _licActivateBtn.Cursor = Cursors.Hand;
            _licActivateBtn.Click += async delegate
            {
                await ApplyLicenseKeyAndVerifyAsync(_licKeyBox.Text, _lastAppDir);
            };

            card.Controls.Add(_licTitleLabel);
            card.Controls.Add(_licReasonLabel);
            card.Controls.Add(_licPromptLabel);
            card.Controls.Add(_licKeyBox);
            card.Controls.Add(_licActivateBtn);
            _licenseOverlay.Controls.Add(card);
            _licenseOverlay.Resize += delegate
            {
                card.Left = Math.Max(12, (_licenseOverlay.Width - card.Width) / 2);
                card.Top = Math.Max(12, (_licenseOverlay.Height - card.Height) / 2);
            };
            Controls.Add(_licenseOverlay);
            _licenseOverlay.BringToFront();
            UpdateLicenseOverlayText();
        }

        public LicenseCheckResult LicenseResult { get { return _licenseResult; } }
        public bool IsLicenseValid { get { return _licenseResult != null && _licenseResult.IsValid; } }
        public bool IsLicenseChecking { get { return _licenseChecking; } }

        private void UpdateLicenseOverlayText()
        {
            _licTitleLabel.Text = I18n.T(_lang, "lic.overlay.title") + " · [" + _profileName + "]";
            _licPromptLabel.Text = I18n.T(_lang, "lic.overlay.prompt");
            _licActivateBtn.Text = _licenseChecking ? I18n.T(_lang, "lic.overlay.checking") : I18n.T(_lang, "lic.overlay.activate");
            _licActivateBtn.Enabled = !_licenseChecking;
            _licReasonLabel.Text = _licenseChecking
                ? I18n.T(_lang, "lic.overlay.checking")
                : LicenseVerifier.DescribeFailure(_licenseResult, _lang);
        }

        private void RemoveRegisteredScript()
        {
            if (_webView == null || _webView.CoreWebView2 == null || string.IsNullOrEmpty(_registeredScriptId))
            {
                return;
            }
            try
            {
                _webView.CoreWebView2.RemoveScriptToExecuteOnDocumentCreated(_registeredScriptId);
            }
            catch { }
            _registeredScriptId = null;
        }

        public async Task<LicenseCheckResult> ApplyLicenseKeyAndVerifyAsync(string rawKey, string appDir)
        {
            if (IsDisposed) return null;
            if (!string.IsNullOrEmpty(appDir)) _lastAppDir = appDir;
            LicenseVerifier.SaveProfileLicenseKey(_profileName, rawKey);
            _licKeyBox.Text = LicenseVerifier.LoadProfileLicenseKey(_profileName);
            LicenseCheckResult res = await VerifyLicenseAndGateAsync(_lastAppDir);
            if (res != null && res.IsValid && _webView != null && _webView.CoreWebView2 != null)
            {
                await RegisterOptimizerScriptAsync(_lastAppDir);
                _webView.CoreWebView2.Navigate(GameUrl);
            }
            return res;
        }

        private async Task<LicenseCheckResult> VerifyLicenseAndGateAsync(string appDir)
        {
            if (!string.IsNullOrEmpty(appDir)) _lastAppDir = appDir;
            _licenseChecking = true;
            UpdateLicenseOverlayText();
            RaiseStateChanged();

            LicenseCheckResult res;
            try
            {
                res = await LicenseVerifier.VerifyProfileLicenseAsync(_profileName);
            }
            catch
            {
                res = new LicenseCheckResult { IsValid = false, StatusCode = "offline_no_cache" };
            }

            _licenseResult = res;
            _licenseChecking = false;
            if (res != null && res.IsValid)
            {
                _licenseOverlay.Visible = false;
                _baseTrayState = TrayState.Running;
            }
            else
            {
                // Fail-closed: bloqueia injecao e exibe aviso de licenca
                RemoveRegisteredScript();
                _licenseOverlay.Visible = true;
                _licenseOverlay.BringToFront();
                _baseTrayState = TrayState.Paused;
            }
            UpdateLicenseOverlayText();
            RaiseStateChanged();
            return res;
        }

        public string ProfileName { get { return _profileName; } }
        public string DataDir { get { return _dataDir; } }
        public string WebViewDir { get { return _webViewDir; } }
        public bool IsPrimaryTab { get { return _isPrimary; } }
        public string Language { get { return _lang; } }
        public bool IsInitialized { get { return _initialized; } }
        public bool AssistantModeOn { get { return _assistantModeOn; } }
        public bool IsApprovalRunning { get { return _approvalRunning; } }
        public int PendingCount { get { return _pendingCount; } }
        public string PendingSummary { get { return _pendingSummary ?? string.Empty; } }
        public TrayState BaseTrayState { get { return _baseTrayState; } }
        public string LastLoadedScriptSha { get { return _lastLoadedScriptSha; } }
        public CoreWebView2 CoreWebView2 { get { return _webView != null ? _webView.CoreWebView2 : null; } }

        public bool TryAcquireSecondaryMutex()
        {
            if (_isPrimary)
            {
                return true;
            }
            if (_ownsSecondaryMutex)
            {
                return true;
            }

            try
            {
                bool createdNew;
                Mutex m = new Mutex(true, ProfileManager.GetMutexName(_profileName), out createdNew);
                if (!createdNew)
                {
                    m.Dispose();
                    return false;
                }
                _secondaryMutex = m;
                _ownsSecondaryMutex = true;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public async Task InitializeAsync(string appDir)
        {
            if (_initialized || IsDisposed)
            {
                return;
            }

            try
            {
                _lastAppDir = appDir;
                ProfileManager.EnsureProfileSaved(_profileName);
                if (!Directory.Exists(_webViewDir))
                {
                    Directory.CreateDirectory(_webViewDir);
                }

                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, _webViewDir);
                await _webView.EnsureCoreWebView2Async(env);

                _webView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
                _webView.CoreWebView2.NewWindowRequested += OnNewWindowRequested;

                LicenseCheckResult lic = await VerifyLicenseAndGateAsync(appDir);
                if (lic != null && lic.IsValid)
                {
                    await RegisterOptimizerScriptAsync(appDir);
                    _webView.CoreWebView2.Navigate(GameUrl);
                }

                _initialized = true;
                RaiseStateChanged();
            }
            catch (Exception ex)
            {
                _baseTrayState = TrayState.SafetyStop;
                RaiseStateChanged();
                Action<AccountTabPage, Exception> handler = InitFailed;
                if (handler != null)
                {
                    handler(this, ex);
                }
            }
        }

        public async Task ReloadAsync(string appDir)
        {
            if (IsDisposed || _webView == null || _webView.CoreWebView2 == null)
            {
                return;
            }

            LicenseCheckResult lic = await VerifyLicenseAndGateAsync(appDir);
            if (lic == null || !lic.IsValid)
            {
                return;
            }
            await RegisterOptimizerScriptAsync(appDir);
            _webView.CoreWebView2.Reload();
        }

        public void SetLanguage(string lang, bool pushToPage)
        {
            string normalized = I18n.SaveProfileLang(_profileName, lang);
            _lang = normalized;
            UpdateLicenseOverlayText();
            if (pushToPage)
            {
                PushLanguageToPage(normalized);
            }
        }

        public void PushLanguageToPage(string lang)
        {
            string normalized = I18n.Normalize(lang);
            string envelope = "{\"source\":\"sfo_host\",\"type\":\"set_lang\",\"lang\":" + _json.Serialize(normalized) + "}";
            PostHostMessage(envelope);
        }

        public void SendRosterBusJson(string busJson)
        {
            string safeBus = string.IsNullOrEmpty(busJson) ? "{\"updatedAt\":0,\"accounts\":{}}" : busJson;
            string envelope = "{\"source\":\"sfo_host\",\"type\":\"roster_sync_state\",\"profile\":"
                + _json.Serialize(_profileName)
                + ",\"bus\":" + safeBus + "}";
            PostHostMessage(envelope);
        }

        public void FocusApprovalQueue()
        {
            PostHostMessage("{\"source\":\"sfo_host\",\"type\":\"focus_approval_queue\"}");
        }

        public void NotifyScriptUpdateReady(string version, int deferMinutes)
        {
            string envelope = "{\"source\":\"sfo_host\",\"type\":\"script_update_ready\",\"version\":"
                + _json.Serialize(version ?? string.Empty)
                + ",\"deferMinutes\":" + deferMinutes + "}";
            PostHostMessage(envelope);
        }

        private void PostHostMessage(string envelope)
        {
            if (IsDisposed || _webView == null || _webView.CoreWebView2 == null)
            {
                return;
            }

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (!IsDisposed && _webView != null && _webView.CoreWebView2 != null)
                        {
                            _webView.CoreWebView2.PostWebMessageAsJson(envelope);
                        }
                    }));
                }
                catch
                {
                }
                return;
            }

            try
            {
                _webView.CoreWebView2.PostWebMessageAsJson(envelope);
            }
            catch
            {
            }
        }

        private async Task RegisterOptimizerScriptAsync(string appDir)
        {
            if (_webView == null || _webView.CoreWebView2 == null)
            {
                return;
            }

            if (!string.IsNullOrEmpty(_registeredScriptId))
            {
                try
                {
                    _webView.CoreWebView2.RemoveScriptToExecuteOnDocumentCreated(_registeredScriptId);
                }
                catch
                {
                }
                _registeredScriptId = null;
            }

            string scriptPath = Path.Combine(appDir, ScriptFileName);
            if (!File.Exists(scriptPath))
            {
                return;
            }

            string rawScript = File.ReadAllText(scriptPath, Encoding.UTF8);
            try
            {
                _lastLoadedScriptSha = Updater.ComputeSha256(scriptPath);
            }
            catch
            {
                _lastLoadedScriptSha = string.Empty;
            }

            string wrappedScript = BuildInjectedScript(rawScript, _profileName, _lang);
            _registeredScriptId = await _webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(wrappedScript);
        }

        private static string BuildInjectedScript(string rawScript, string profileName, string lang)
        {
            string safeProfile = (profileName ?? "default").Replace("\\", "\\\\").Replace("'", "\\'");
            string safeLang = I18n.Normalize(lang);
            StringBuilder sb = new StringBuilder(rawScript.Length + 780);
            sb.AppendLine("(function () {");
            sb.AppendLine("  try {");
            sb.AppendLine("    if (window.top !== window.self) return;");
            sb.AppendLine("    if (window.location.origin !== '" + GameOrigin + "') return;");
            sb.AppendLine("    window.__sfoProfile = '" + safeProfile + "';");
            sb.AppendLine("    window.__sfoLang = '" + safeLang + "';");
            sb.AppendLine("    if (window.__sfoInjected) return;");
            sb.AppendLine("    window.__sfoInjected = true;");
            sb.AppendLine("    var run = function () {");
            sb.AppendLine("      try {");
            sb.AppendLine(rawScript);
            sb.AppendLine("      } catch (err) {");
            sb.AppendLine("        console.error('[SoulForgeDesktop] Erro ao executar optimizer.user.js:', err);");
            sb.AppendLine("      }");
            sb.AppendLine("    };");
            sb.AppendLine("    if (document.readyState === 'loading') {");
            sb.AppendLine("      document.addEventListener('DOMContentLoaded', run, { once: true });");
            sb.AppendLine("    } else {");
            sb.AppendLine("      run();");
            sb.AppendLine("    }");
            sb.AppendLine("  } catch (err) {");
            sb.AppendLine("    console.error('[SoulForgeDesktop] Erro no carregador do optimizer.user.js:', err);");
            sb.AppendLine("  }");
            sb.AppendLine("})();");
            return sb.ToString();
        }

        private void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (IsDisposed)
            {
                return;
            }

            try
            {
                string raw = e.TryGetWebMessageAsString();
                if (string.IsNullOrEmpty(raw))
                {
                    return;
                }

                Dictionary<string, object> msg = _json.Deserialize<Dictionary<string, object>>(raw);
                if (msg == null)
                {
                    return;
                }

                string source = ReadString(msg, "source");
                if (!string.Equals(source, "sfo", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                string type = ReadString(msg, "type");
                if (string.Equals(type, "approval_pending", StringComparison.OrdinalIgnoreCase))
                {
                    HandleApprovalPending(msg);
                }
                else if (string.Equals(type, "approval_running", StringComparison.OrdinalIgnoreCase))
                {
                    object rObj;
                    bool running = false;
                    if (msg.TryGetValue("running", out rObj) && rObj != null)
                    {
                        bool.TryParse(Convert.ToString(rObj), out running);
                    }
                    if (_approvalRunning != running)
                    {
                        _approvalRunning = running;
                        RaiseStateChanged();
                    }
                }
                else if (string.Equals(type, "script_update_action", StringComparison.OrdinalIgnoreCase))
                {
                    string action = ReadString(msg, "action");
                    Action<AccountTabPage, string> uHandler = ScriptUpdateActionRequested;
                    if (uHandler != null && !string.IsNullOrEmpty(action))
                    {
                        uHandler(this, action);
                    }
                }
                else if (string.Equals(type, "open_external_url", StringComparison.OrdinalIgnoreCase))
                {
                    string rawUrl = ReadString(msg, "url");
                    Uri uri;
                    if (Uri.TryCreate(rawUrl, UriKind.Absolute, out uri) &&
                        (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
                    {
                        Action<AccountTabPage, string> eHandler = ExternalUrlRequested;
                        if (eHandler != null)
                        {
                            eHandler(this, uri.AbsoluteUri);
                        }
                    }
                }
                else if (string.Equals(type, "safety_stop", StringComparison.OrdinalIgnoreCase))
                {
                    HandleSafetyStop(msg);
                }
                else if (string.Equals(type, "status", StringComparison.OrdinalIgnoreCase))
                {
                    HandleStatusMessage(msg);
                }
                else if (string.Equals(type, "assistant_suggestion", StringComparison.OrdinalIgnoreCase))
                {
                    HandleAssistantSuggestion(msg);
                }
                else if (string.Equals(type, "roster_sync_publish", StringComparison.OrdinalIgnoreCase))
                {
                    HandleRosterSyncPublish(msg);
                }
                else if (string.Equals(type, "roster_sync_pull", StringComparison.OrdinalIgnoreCase))
                {
                    SendRosterBusJson(CrossAccountBus.ReadBusJson());
                }
                else if (string.Equals(type, "lang_changed", StringComparison.OrdinalIgnoreCase))
                {
                    string nextLang = I18n.SaveProfileLang(_profileName, ReadString(msg, "lang"));
                    _lang = nextLang;
                    Action<AccountTabPage, string> lHandler = LanguageChanged;
                    if (lHandler != null)
                    {
                        lHandler(this, nextLang);
                    }
                }
            }
            catch
            {
            }
        }

        private void HandleRosterSyncPublish(Dictionary<string, object> msg)
        {
            object snapObj;
            Dictionary<string, object> snapshot = null;
            if (msg.TryGetValue("snapshot", out snapObj) && snapObj is Dictionary<string, object>)
            {
                snapshot = (Dictionary<string, object>)snapObj;
            }
            if (snapshot == null)
            {
                snapshot = new Dictionary<string, object>(StringComparer.Ordinal);
            }

            string busJson = CrossAccountBus.UpsertSnapshot(_profileName, snapshot);
            Action<string> busHandler = RosterBusUpdated;
            if (busHandler != null)
            {
                busHandler(busJson);
            }
            else
            {
                SendRosterBusJson(busJson);
            }
        }

        private void HandleApprovalPending(Dictionary<string, object> msg)
        {
            int count = ReadInt(msg, "count");
            _pendingCount = count > 0 ? count : 0;

            if (count > 0)
            {
                string title = ReadString(msg, "title");
                string summary = ReadString(msg, "summary");
                _pendingSummary = BuildPendingSummary(msg, summary);
                RaiseStateChanged();

                if (string.IsNullOrEmpty(title))
                {
                    title = I18n.Format(_lang, "msg.pendingTitle", count);
                }

                string sig = count + "|" + summary;
                if (!string.Equals(sig, _lastApprovalBalloonSig, StringComparison.Ordinal))
                {
                    _lastApprovalBalloonSig = sig;
                    RaiseBalloon(
                        title,
                        string.IsNullOrEmpty(summary) ? I18n.T(_lang, "msg.pendingBody") : summary,
                        ToolTipIcon.Warning);
                }
            }
            else
            {
                _pendingSummary = string.Empty;
                _lastApprovalBalloonSig = string.Empty;
                RaiseStateChanged();
            }
        }

        private static string BuildPendingSummary(Dictionary<string, object> msg, string fallback)
        {
            object itemsObj;
            if (msg.TryGetValue("items", out itemsObj) && itemsObj is System.Collections.IEnumerable && !(itemsObj is string))
            {
                StringBuilder sb = new StringBuilder();
                int added = 0;
                foreach (object o in (System.Collections.IEnumerable)itemsObj)
                {
                    Dictionary<string, object> it = o as Dictionary<string, object>;
                    if (it == null)
                    {
                        continue;
                    }
                    string cat = ReadString(it, "category");
                    string ttl = ReadString(it, "title");
                    if (string.IsNullOrEmpty(ttl))
                    {
                        continue;
                    }
                    if (sb.Length > 0)
                    {
                        sb.Append("\n");
                    }
                    sb.Append("• ");
                    if (!string.IsNullOrEmpty(cat))
                    {
                        sb.Append("[").Append(cat).Append("] ");
                    }
                    sb.Append(ttl);
                    added++;
                    if (added >= 4)
                    {
                        break;
                    }
                }
                if (sb.Length > 0)
                {
                    return sb.ToString();
                }
            }
            return fallback ?? string.Empty;
        }

        private void HandleSafetyStop(Dictionary<string, object> msg)
        {
            string reason = ReadString(msg, "reason");
            if (string.IsNullOrEmpty(reason))
            {
                reason = I18n.T(_lang, "msg.safetyTitle");
            }

            _baseTrayState = TrayState.SafetyStop;
            RaiseStateChanged();

            if (!string.Equals(reason, _lastSafetyBalloonSig, StringComparison.Ordinal))
            {
                _lastSafetyBalloonSig = reason;
                RaiseBalloon(I18n.T(_lang, "msg.safetyTitle"), reason, ToolTipIcon.Error);
            }
        }

        private void HandleStatusMessage(Dictionary<string, object> msg)
        {
            string state = ReadString(msg, "state").ToLowerInvariant();
            if (state == "assistant")
            {
                _assistantModeOn = true;
                _lastSafetyBalloonSig = string.Empty;
                _baseTrayState = TrayState.Assistant;
            }
            else if (state == "stopped")
            {
                _baseTrayState = TrayState.SafetyStop;
            }
            else if (state == "paused")
            {
                _assistantModeOn = false;
                _lastSafetyBalloonSig = string.Empty;
                _baseTrayState = TrayState.Paused;
            }
            else if (state == "running")
            {
                _assistantModeOn = false;
                _lastSafetyBalloonSig = string.Empty;
                _baseTrayState = TrayState.Running;
            }
            RaiseStateChanged();
        }

        private void HandleAssistantSuggestion(Dictionary<string, object> msg)
        {
            string title = ReadString(msg, "title");
            _assistantModeOn = true;
            _baseTrayState = TrayState.Assistant;
            RaiseStateChanged();
            if (!string.IsNullOrEmpty(title))
            {
                RaiseBalloon(I18n.T(_lang, "msg.assistTitle"), title, ToolTipIcon.Info);
            }
        }

        private void OnNewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            if (e == null || string.IsNullOrEmpty(e.Uri))
            {
                return;
            }
            Uri uri;
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out uri))
            {
                return;
            }
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            string host = (uri.Host ?? string.Empty).ToLowerInvariant();
            if (host == "jogar.soulforgeidle.com" ||
                host.EndsWith(".soulforgeidle.com") ||
                host == "accounts.google.com" ||
                host == "discord.com" ||
                host == "appleid.apple.com")
            {
                return;
            }
            e.Handled = true;
            Action<AccountTabPage, string> eHandler = ExternalUrlRequested;
            if (eHandler != null)
            {
                eHandler(this, uri.AbsoluteUri);
            }
        }

        private void RaiseStateChanged()
        {
            Action<AccountTabPage> handler = StateChanged;
            if (handler != null)
            {
                handler(this);
            }
        }

        private void RaiseBalloon(string title, string body, ToolTipIcon icon)
        {
            Action<AccountTabPage, string, string, ToolTipIcon> handler = BalloonRequested;
            if (handler != null)
            {
                handler(this, title, body, icon);
            }
        }

        private static string ReadString(Dictionary<string, object> dict, string key)
        {
            object value;
            if (dict.TryGetValue(key, out value) && value != null)
            {
                return Convert.ToString(value).Trim();
            }
            return string.Empty;
        }

        private static int ReadInt(Dictionary<string, object> dict, string key)
        {
            object value;
            if (dict.TryGetValue(key, out value) && value != null)
            {
                int n;
                if (int.TryParse(Convert.ToString(value), out n))
                {
                    return n;
                }
            }
            return 0;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_webView != null)
                {
                    try
                    {
                        if (_webView.CoreWebView2 != null)
                        {
                            _webView.CoreWebView2.WebMessageReceived -= OnWebMessageReceived;
                            _webView.CoreWebView2.NewWindowRequested -= OnNewWindowRequested;
                        }
                    }
                    catch { }
                    try { _webView.Dispose(); } catch { }
                }
                if (_secondaryMutex != null)
                {
                    if (_ownsSecondaryMutex)
                    {
                        try { _secondaryMutex.ReleaseMutex(); } catch { }
                        _ownsSecondaryMutex = false;
                    }
                    try { _secondaryMutex.Dispose(); } catch { }
                    _secondaryMutex = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
