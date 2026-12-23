using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SoulForgeDesktop
{
    public sealed class MainForm : Form
    {
        private const string GameUrl = "https://jogar.soulforgeidle.com/";
        private const string GameOrigin = "https://jogar.soulforgeidle.com";
        private const string ScriptFileName = "optimizer.user.js";

        private readonly string _appDir;
        private readonly string _profileDir;
        private readonly MenuStrip _menuStrip;
        private readonly ToolStripMenuItem _reloadItem;
        private readonly ToolStripMenuItem _updateItem;
        private readonly ToolStripMenuItem _openFolderItem;
        private readonly ToolStripMenuItem _exitItem;
        private readonly WebView2 _webView;
        private readonly TrayIconManager _tray;
        private readonly JavaScriptSerializer _json;

        private string _registeredScriptId;
        private bool _busy;
        private bool _allowExit;
        private bool _trayHintShown;
        private bool _updateAvailable;
        private string _lastApprovalBalloonSig;
        private string _lastSafetyBalloonSig;
        private TrayState _baseTrayState;

        public MainForm()
        {
            _appDir = AppDomain.CurrentDomain.BaseDirectory;
            _profileDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".soulforge-desktop",
                "profile");
            _json = new JavaScriptSerializer();
            _baseTrayState = TrayState.Paused;

            Text = "SoulForge Desktop - Otimizador";
            Width = 1280;
            Height = 800;
            StartPosition = FormStartPosition.CenterScreen;

            _menuStrip = new MenuStrip();
            _menuStrip.Dock = DockStyle.Top;

            _reloadItem = new ToolStripMenuItem("Recarregar jogo + script");
            _reloadItem.Click += OnReloadClick;

            _updateItem = new ToolStripMenuItem("Verificar atualização");
            _updateItem.Click += OnCheckUpdateClick;

            _openFolderItem = new ToolStripMenuItem("Abrir pasta do app");
            _openFolderItem.Click += OnOpenFolderClick;

            _exitItem = new ToolStripMenuItem("Sair");
            _exitItem.Click += OnExitClick;

            _menuStrip.Items.Add(_reloadItem);
            _menuStrip.Items.Add(_updateItem);
            _menuStrip.Items.Add(_openFolderItem);
            _menuStrip.Items.Add(_exitItem);

            _webView = new WebView2();
            _webView.Dock = DockStyle.Fill;

            Controls.Add(_webView);
            Controls.Add(_menuStrip);
            _webView.BringToFront();
            MainMenuStrip = _menuStrip;

            _tray = new TrayIconManager(
                delegate { ShowAndActivate(); },
                delegate { BeginReloadFromTray(); },
                delegate { BeginCheckUpdateFromTray(); },
                delegate { OpenAppFolder(); },
                delegate { ExitApplication(); });

            Shown += OnMainFormShown;
        }

        private async void OnMainFormShown(object sender, EventArgs e)
        {
            await InitializeWebViewAsync();
        }

        private async Task InitializeWebViewAsync()
        {
            try
            {
                if (!Directory.Exists(_profileDir))
                {
                    Directory.CreateDirectory(_profileDir);
                }

                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, _profileDir);
                await _webView.EnsureCoreWebView2Async(env);

                _webView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;

                await RegisterOptimizerScriptAsync();
                _webView.CoreWebView2.Navigate(GameUrl);

                _tray.SetState(TrayState.Running, "SoulForge Desktop - Rodando");
                _baseTrayState = TrayState.Running;

                StartBackgroundUpdateCheck();
            }
            catch (WebView2RuntimeNotFoundException)
            {
                _tray.SetState(TrayState.SafetyStop, "SoulForge - WebView2 ausente");
                _tray.ShowBalloon("WebView2 ausente", "Instale o Microsoft Edge WebView2 Runtime para usar o app.", ToolTipIcon.Error);
                MessageBox.Show(
                    "O Microsoft Edge WebView2 Runtime não foi encontrado neste PC.\r\nInstale o WebView2 Runtime para abrir o SoulForge Desktop.",
                    "SoulForge Desktop - WebView2 ausente",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                _tray.SetState(TrayState.SafetyStop, "SoulForge - Erro ao iniciar");
                _tray.ShowBalloon("Erro ao iniciar", ex.Message, ToolTipIcon.Error);
                MessageBox.Show(
                    "Falha ao inicializar o navegador embutido:\r\n\r\n" + ex.Message,
                    "SoulForge Desktop - Erro",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private async void StartBackgroundUpdateCheck()
        {
            try
            {
                await Task.Delay(5000);
                if (IsDisposed || _allowExit)
                {
                    return;
                }

                UpdateResult result = await Updater.CheckAvailableAsync(_appDir);
                if (IsDisposed || _allowExit)
                {
                    return;
                }

                if (result != null && result.Success && result.UpdateAvailable)
                {
                    _updateAvailable = true;
                    string ver = string.IsNullOrEmpty(result.RemoteOptimizerVersion)
                        ? result.RemoteVersion
                        : result.RemoteOptimizerVersion;
                    _tray.SetState(TrayState.UpdateAvailable, "SoulForge - Atualização disponível: " + ver);
                    _tray.ShowBalloon(
                        "Atualização disponível",
                        "Nova versão do optimizer.user.js encontrada (" + ver + "). Use 'Verificar atualização' para instalar.",
                        ToolTipIcon.Info);
                }
            }
            catch
            {
                // Verificação silenciosa não interrompe o uso do app
            }
        }

        private void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (IsDisposed || _allowExit)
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
            }
            catch
            {
                // Mensagem malformada ignorada com segurança
            }
        }

        private void HandleApprovalPending(Dictionary<string, object> msg)
        {
            int count = ReadInt(msg, "count");
            if (count > 0)
            {
                string title = ReadString(msg, "title");
                string summary = ReadString(msg, "summary");
                if (string.IsNullOrEmpty(title))
                {
                    title = string.Format("{0} ação(ões) pronta(s) para revisar", count);
                }

                _tray.SetState(TrayState.PendingApproval, string.Format("SoulForge - {0} ação(ões) pendente(s)", count));

                string sig = count + "|" + summary;
                if (!string.Equals(sig, _lastApprovalBalloonSig, StringComparison.Ordinal))
                {
                    _lastApprovalBalloonSig = sig;
                    _tray.ShowBalloon(
                        title,
                        string.IsNullOrEmpty(summary) ? "Abra a janela para revisar e aprovar." : summary,
                        ToolTipIcon.Warning);
                }
            }
            else
            {
                _lastApprovalBalloonSig = string.Empty;
                RestoreSteadyTrayState();
            }
        }

        private void HandleSafetyStop(Dictionary<string, object> msg)
        {
            string reason = ReadString(msg, "reason");
            if (string.IsNullOrEmpty(reason))
            {
                reason = "Parada de segurança acionada.";
            }

            _baseTrayState = TrayState.SafetyStop;
            _tray.SetState(TrayState.SafetyStop, "SoulForge - Parada de segurança");

            if (!string.Equals(reason, _lastSafetyBalloonSig, StringComparison.Ordinal))
            {
                _lastSafetyBalloonSig = reason;
                _tray.ShowBalloon("Parada de segurança", reason, ToolTipIcon.Error);
            }
        }

        private void HandleStatusMessage(Dictionary<string, object> msg)
        {
            string state = ReadString(msg, "state").ToLowerInvariant();
            string text = ReadString(msg, "text");

            if (state == "stopped")
            {
                _baseTrayState = TrayState.SafetyStop;
                _tray.SetState(TrayState.SafetyStop, "SoulForge - Parado: " + text);
            }
            else if (state == "pending")
            {
                _tray.SetState(TrayState.PendingApproval, "SoulForge - " + (string.IsNullOrEmpty(text) ? "Ações pendentes" : text));
            }
            else if (state == "assistant")
            {
                _lastSafetyBalloonSig = string.Empty;
                _baseTrayState = TrayState.Assistant;
                if (!_updateAvailable)
                {
                    _tray.SetState(TrayState.Assistant, "SoulForge - Modo Assistente (read-only)");
                }
            }
            else if (state == "paused")
            {
                _lastSafetyBalloonSig = string.Empty;
                _baseTrayState = TrayState.Paused;
                if (!_updateAvailable)
                {
                    _tray.SetState(TrayState.Paused, "SoulForge - Pausado");
                }
            }
            else if (state == "running")
            {
                _lastSafetyBalloonSig = string.Empty;
                _baseTrayState = TrayState.Running;
                if (!_updateAvailable)
                {
                    _tray.SetState(TrayState.Running, "SoulForge - Rodando");
                }
            }
        }

        private void HandleAssistantSuggestion(Dictionary<string, object> msg)
        {
            string title = ReadString(msg, "title");
            int count = ReadInt(msg, "count");
            _baseTrayState = TrayState.Assistant;
            _tray.SetState(TrayState.Assistant, string.Format("SoulForge - Assistente ({0} sugestão/ões)", count));
            if (!string.IsNullOrEmpty(title))
            {
                _tray.ShowBalloon("Sugestão do Assistente", title, ToolTipIcon.Info);
            }
        }

        private void RestoreSteadyTrayState()
        {
            if (_updateAvailable && _baseTrayState != TrayState.SafetyStop)
            {
                _tray.SetState(TrayState.UpdateAvailable, "SoulForge - Atualização disponível");
                return;
            }

            switch (_baseTrayState)
            {
                case TrayState.Assistant:
                    _tray.SetState(TrayState.Assistant, "SoulForge - Modo Assistente (read-only)");
                    break;
                case TrayState.Paused:
                    _tray.SetState(TrayState.Paused, "SoulForge - Pausado");
                    break;
                case TrayState.SafetyStop:
                    _tray.SetState(TrayState.SafetyStop, "SoulForge - Parada de segurança");
                    break;
                default:
                    _tray.SetState(TrayState.Running, "SoulForge - Rodando");
                    break;
            }
        }

        private async Task RegisterOptimizerScriptAsync()
        {
            if (_webView.CoreWebView2 == null)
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
                    // Ignora se o ID anterior já não estiver registrado
                }
                _registeredScriptId = null;
            }

            string scriptPath = Path.Combine(_appDir, ScriptFileName);
            if (!File.Exists(scriptPath))
            {
                MessageBox.Show(
                    "Arquivo não encontrado:\r\n" + scriptPath + "\r\n\r\nO jogo será carregado sem o otimizador.",
                    "SoulForge Desktop - Aviso",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            string rawScript = File.ReadAllText(scriptPath, Encoding.UTF8);
            string wrappedScript = BuildInjectedScript(rawScript);
            _registeredScriptId = await _webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(wrappedScript);
        }

        private static string BuildInjectedScript(string rawScript)
        {
            StringBuilder sb = new StringBuilder(rawScript.Length + 640);
            sb.AppendLine("(function () {");
            sb.AppendLine("  try {");
            sb.AppendLine("    if (window.top !== window.self) return;");
            sb.AppendLine("    if (window.location.origin !== '" + GameOrigin + "') return;");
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

        private async void OnReloadClick(object sender, EventArgs e)
        {
            await ReloadGameAndScriptAsync();
        }

        private async void BeginReloadFromTray()
        {
            await ReloadGameAndScriptAsync();
        }

        private async Task ReloadGameAndScriptAsync()
        {
            if (_busy || _webView.CoreWebView2 == null)
            {
                return;
            }

            SetBusy(true);
            try
            {
                await RegisterOptimizerScriptAsync();
                _webView.CoreWebView2.Reload();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Erro ao recarregar o jogo e o script:\r\n\r\n" + ex.Message,
                    "SoulForge Desktop - Erro",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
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
            UpdateResult result = null;
            try
            {
                result = await Updater.CheckAndUpdateAsync(_appDir);
            }
            finally
            {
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

            MessageBoxIcon icon = result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning;
            MessageBox.Show(
                result.Message,
                "SoulForge Desktop - Atualização",
                MessageBoxButtons.OK,
                icon);

            if (result.Updated && _webView.CoreWebView2 != null)
            {
                DialogResult answer = MessageBox.Show(
                    "Deseja recarregar o jogo agora para usar o novo optimizer.user.js?",
                    "SoulForge Desktop - Atualização",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (answer == DialogResult.Yes)
                {
                    await ReloadGameAndScriptAsync();
                }
            }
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
                MessageBox.Show(
                    "Não foi possível abrir a pasta do aplicativo:\r\n\r\n" + ex.Message,
                    "SoulForge Desktop - Erro",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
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
                    _tray.ShowBalloon(
                        "SoulForge Desktop",
                        "O app continua rodando na bandeja do sistema. Use o menu 'Sair' para encerrar.",
                        ToolTipIcon.Info);
                }
                return;
            }

            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _tray.Dispose();
            if (_webView != null)
            {
                _webView.Dispose();
            }
            base.OnFormClosed(e);
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _reloadItem.Enabled = !busy;
            _updateItem.Enabled = !busy;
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
    }
}
