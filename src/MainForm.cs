using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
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

        private string _registeredScriptId;
        private bool _busy;

        public MainForm()
        {
            _appDir = AppDomain.CurrentDomain.BaseDirectory;
            _profileDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".soulforge-desktop",
                "profile");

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

                await RegisterOptimizerScriptAsync();
                _webView.CoreWebView2.Navigate(GameUrl);
            }
            catch (WebView2RuntimeNotFoundException)
            {
                MessageBox.Show(
                    "O Microsoft Edge WebView2 Runtime não foi encontrado neste PC.\r\nInstale o WebView2 Runtime para abrir o SoulForge Desktop.",
                    "SoulForge Desktop - WebView2 ausente",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Falha ao inicializar o navegador embutido:\r\n\r\n" + ex.Message,
                    "SoulForge Desktop - Erro",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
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
            Close();
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _reloadItem.Enabled = !busy;
            _updateItem.Enabled = !busy;
        }
    }
}
