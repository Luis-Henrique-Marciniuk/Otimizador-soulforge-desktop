using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SoulForgeDesktop
{
    public static class I18n
    {
        public const string LangPtBr = "pt-BR";
        public const string LangEn = "en";

        private static readonly Dictionary<string, string> PtBr = BuildPtBr();
        private static readonly Dictionary<string, string> En = BuildEn();

        public static string Normalize(string lang)
        {
            if (!string.IsNullOrEmpty(lang) && lang.Trim().StartsWith("en", StringComparison.OrdinalIgnoreCase))
            {
                return LangEn;
            }
            return LangPtBr;
        }

        public static bool IsEnglish(string lang)
        {
            return string.Equals(Normalize(lang), LangEn, StringComparison.Ordinal);
        }

        public static string GetLangFilePath(string profile)
        {
            return Path.Combine(ProfileManager.GetProfileDataDir(profile), "lang.txt");
        }

        public static string LoadProfileLang(string profile)
        {
            try
            {
                string path = GetLangFilePath(profile);
                if (!File.Exists(path))
                {
                    return LangPtBr;
                }
                string raw = File.ReadAllText(path, Encoding.UTF8);
                return Normalize(raw);
            }
            catch
            {
                return LangPtBr;
            }
        }

        public static string SaveProfileLang(string profile, string lang)
        {
            string normalized = Normalize(lang);
            try
            {
                string dir = ProfileManager.GetProfileDataDir(profile);
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(GetLangFilePath(profile), normalized, new UTF8Encoding(false));
            }
            catch
            {
                // Ignora falha ao persistir preferência de idioma
            }
            return normalized;
        }

        public static string T(string lang, string key)
        {
            Dictionary<string, string> table = IsEnglish(lang) ? En : PtBr;
            string value;
            if (table.TryGetValue(key, out value))
            {
                return value;
            }
            if (PtBr.TryGetValue(key, out value))
            {
                return value;
            }
            return key;
        }

        public static string Format(string lang, string key, params object[] args)
        {
            return string.Format(T(lang, key), args);
        }

        private static Dictionary<string, string> BuildPtBr()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
            d["btn.accounts"] = "Contas";
            d["tip.accounts"] = "Abrir, alternar ou gerenciar várias contas (em abas ou janelas separadas)";
            d["tip.profile"] = "Conta ativa nesta aba. Clique para gerenciar contas.";
            d["btn.reload"] = "Recarregar";
            d["tip.reload"] = "Recarrega o jogo e o script do Optimizer nesta aba";
            d["btn.update"] = "Atualizar";
            d["tip.update"] = "Procura uma nova versão oficial do Optimizer no GitHub";
            d["btn.revalidate"] = "Revalidar SHA-256";
            d["tip.revalidate"] = "Conferir integridade do script (avançado)";
            d["btn.autoupdate.on"] = "✓ Auto-Update: ON";
            d["btn.autoupdate.off"] = "✕ Auto-Update: OFF";
            d["tip.autoupdate"] = "Baixa e aplica automaticamente novas versões mais recentes";
            d["btn.lang"] = "PT-BR";
            d["tip.lang"] = "Alternar idioma entre PT-BR e EN";
            d["btn.folder"] = "Pasta";
            d["tip.folder"] = "Abre a pasta local do aplicativo";
            d["btn.exit"] = "Sair";
            d["tip.exit"] = "Fecha o aplicativo completamente";
            d["badge.assistant.on"] = "Assistente: ON";
            d["badge.assistant.off"] = "Assistente: OFF";
            d["badge.pending.zero"] = "Fila: 0";
            d["badge.pending.n"] = "Fila: {0}";
            d["tip.queue.empty"] = "Nenhuma ação pendente na fila. Clique para abrir o painel do Optimizer.";
            d["tip.queue.pending"] = "{0} ação(ões) aguardando aprovação:\n{1}\n\nClique para abrir a Fila de Aprovação.";
            d["tip.addtab"] = "Abrir outra conta em nova aba (+) · botão direito: gerenciar contas";

            d["tray.diag"] = "Diagnóstico / Avançado";
            d["tray.tooltip.auto.on"] = "Auto:ON";
            d["tray.tooltip.auto.off"] = "Auto:OFF";
            d["tray.tooltip.queue"] = "Fila:{0}";

            d["tray.show"] = "Mostrar janela";
            d["tray.accounts"] = "Gerenciar contas...";
            d["tray.reload"] = "Recarregar jogo + script";
            d["tray.update"] = "Verificar atualização";
            d["tray.revalidate"] = "Revalidar SHA-256 da release";
            d["tray.autoupdate.on"] = "Atualização automática: ON";
            d["tray.autoupdate.off"] = "Atualização automática: OFF";
            d["tray.lang"] = "Idioma: PT-BR (mudar para EN)";
            d["tray.folder"] = "Abrir pasta";
            d["tray.exit"] = "Sair";
            d["tray.assistant.on"] = "Modo Assistente: ON (somente leitura)";
            d["tray.assistant.off"] = "Modo Assistente: OFF";
            d["tray.pending"] = "Fila de Aprovação: {0} pendente(s)";
            d["tray.state.running"] = "Rodando";
            d["tray.state.paused"] = "Pausado";
            d["tray.state.assistant"] = "Assistente (read-only)";
            d["tray.state.stopped"] = "Parada de segurança";
            d["tray.state.update"] = "Atualização disponível";
            d["tray.minimized.title"] = "SoulForge Desktop";
            d["tray.minimized.body"] = "O app continua rodando na bandeja. Use 'Sair' no menu da bandeja para encerrar.";

            d["acct.title"] = "Gerenciar Contas — SoulForge Desktop";
            d["acct.info"] = "Cada conta tem login e dados isolados (pasta própria) e pode rodar em abas ou janelas:";
            d["acct.open"] = "Aberta";
            d["acct.closed"] = "Fechada";
            d["acct.current"] = "(atual)";
            d["acct.openTabs"] = "Abrir em aba(s)";
            d["acct.openWin"] = "Nova janela";
            d["acct.remove"] = "Remover";
            d["acct.newLabel"] = "Nova conta (ex.: alt1, conta2, farm):";
            d["acct.addOpen"] = "Adicionar && Abrir";
            d["acct.pickOne"] = "Marque ou selecione pelo menos uma conta.";
            d["acct.noRemoveDefault"] = "O perfil 'default' não pode ser removido.";
            d["acct.alreadyOtherWin"] = "A conta '{0}' já está aberta em outra janela. Ela foi colocada em foco.";
            d["acct.quickTitle"] = "Nova aba de conta";
            d["acct.quickPrompt"] = "Escolha uma conta salva ou digite um nome novo:";
            d["acct.openBtn"] = "Abrir aba";
            d["acct.cancelBtn"] = "Cancelar";

            d["msg.updateTitle"] = "SoulForge Desktop - Atualização";
            d["msg.shaTitle"] = "SoulForge Desktop - Revalidar SHA-256";
            d["msg.reloadAfterUpd"] = "Deseja recarregar esta aba agora para usar o novo optimizer.user.js?";
            d["msg.reloadAfterSha"] = "Deseja recarregar esta aba agora para usar o optimizer.user.js ressincronizado?";
            d["msg.shaDiffPrompt"] = "Mesma versão (v{0}), mas o SHA-256 local difere da release publicada.\r\n\r\nLocal:  {1}\r\nRemoto: {2}\r\n\r\nDeseja baixar e ressincronizar com a release publicada agora?";
            d["msg.shaNewerPrompt"] = "Há uma release mais nova disponível (v{0}).\r\n\r\nDeseja baixar e atualizar agora?";
            d["msg.wv2Missing"] = "O Microsoft Edge WebView2 Runtime não foi encontrado neste PC.\r\nInstale o WebView2 Runtime para abrir o SoulForge Desktop.";
            d["msg.scriptReloaded"] = "optimizer.user.js atualizado no disco e recarregado nas abas abertas.";
            d["msg.autoUpdTitle"] = "Atualização automática";
            d["msg.autoUpdOn"] = "Ativada: novas versões SemVer do optimizer.user.js serão aplicadas automaticamente.";
            d["msg.autoUpdOff"] = "Desativada: você será apenas notificado quando houver versão SemVer mais nova.";
            d["msg.updApplied"] = "optimizer.user.js atualizado para {0} e recarregado automaticamente.";
            d["msg.updAvail"] = "Nova versão encontrada ({0}). Use 'Atualizar' para instalar.";
            d["msg.pendingTitle"] = "{0} ação(ões) pronta(s) para revisar";
            d["msg.pendingBody"] = "Abra a janela para revisar e aprovar.";
            d["msg.safetyTitle"] = "Parada de segurança";
            d["msg.assistTitle"] = "Sugestão do Assistente";
            d["msg.error"] = "Erro";
            d["msg.warning"] = "Aviso";
            d["upd.banner.ready"] = "Novo optimizer.user.js ({0}) pronto. Recarregue quando quiser (seu perfil será preservado).";
            d["upd.banner.deferred"] = "Update ({0}) adiado — recarregando automaticamente em {1} min.";
            d["upd.banner.waitingQueue"] = "Aguardando fim da Fila de Aprovação para recarregar {0}...";
            d["upd.banner.exeReady"] = "Nova versão do app ({0}) disponível.";
            d["upd.banner.exeUpdating"] = "Atualizando OtimizadorSoulForge.exe para {0} (reiniciará automaticamente)...";
            d["upd.btn.reloadNow"] = "Recarregar agora";
            d["upd.btn.defer"] = "Adiar (5 min)";
            d["upd.btn.updateExe"] = "Atualizar .exe";
            d["upd.exeRestarting"] = "OtimizadorSoulForge.exe atualizado! Reiniciando...";

            d["lic.btn.active"] = "Licença: Ativa · expira em {0}";
            d["lic.btn.trial"] = "Trial: {0} dia(s)";
            d["lic.btn.trial1"] = "Trial: 1 dia";
            d["lic.btn.blocked"] = "Licença: Bloqueada";
            d["lic.btn.checking"] = "Licença: Validando...";
            d["lic.tip"] = "Status da licença desta conta. Clique para gerenciar ou ativar uma chave.";
            d["lic.overlay.title"] = "Licença SoulForge necessária";
            d["lic.overlay.prompt"] = "Cole sua chave de licença para desbloquear o Otimizador nesta conta:";
            d["lic.overlay.activate"] = "Ativar / Tentar novamente";
            d["lic.overlay.checking"] = "Validando licença...";
            d["lic.overlay.hwidLabel"] = "ID deste PC (envie ao administrador para travar a licença):";
            d["lic.overlay.copyHwid"] = "Copiar ID do PC";
            d["lic.overlay.copied"] = "Copiado!";
            d["lic.dialog.title"] = "Licença SoulForge — Perfil: {0}";
            d["lic.dialog.status"] = "Status:";
            d["lic.dialog.plan"] = "Plano:";
            d["lic.dialog.id"] = "ID:";
            d["lic.dialog.expires"] = "Expira em:";
            d["lic.dialog.binding"] = "Trava de PC:";
            d["lic.dialog.binding.locked"] = "Travada neste PC (HWID)";
            d["lic.dialog.binding.unbound"] = "Sem trava de PC (legado v1)";
            d["lic.dialog.binding.mismatch"] = "Vinculada a outro PC";
            d["lic.dialog.activation"] = "Ativação:";
            d["lic.dialog.activation.bound"] = "Ativada neste PC e conta";
            d["lic.dialog.activation.pending"] = "Ativação automática pendente";
            d["lic.dialog.activation.used"] = "Já ativada em outro PC/conta";
            d["lic.dialog.hwid"] = "ID deste PC (HWID):";
            d["lic.dialog.path"] = "Arquivo local:";
            d["lic.dialog.keyLabel"] = "Chave de licença (license.key):";
            d["lic.dialog.saveBtn"] = "Salvar & Validar";
            d["lic.dialog.closeBtn"] = "Fechar";
            d["lic.reason.missing"] = "Nenhuma chave encontrada para este perfil (license.key ausente).";
            d["lic.reason.not_found"] = "Licença não encontrada no repositório público do Soulforge.";
            d["lic.reason.invalid_signature"] = "Assinatura criptográfica RS256 inválida.";
            d["lic.reason.key_mismatch"] = "A chave informada não corresponde ao manifesto assinado.";
            d["lic.reason.hwid_mismatch"] = "Esta licença já está vinculada a outro computador.";
            d["lic.reason.already_used"] = "Esta licença já foi ativada em outro computador.";
            d["lic.reason.already_used_account"] = "Esta licença já está ativada em outra conta/aba.";
            d["lic.reason.activation_offline"] = "Sem conexão para confirmar a ativação única e sem recibo local válido.";
            d["lic.reason.activation_invalid"] = "Recibo de ativação inválido ou adulterado.";
            d["lic.reason.expired"] = "Licença expirada.";
            d["lic.reason.revoked"] = "Licença revogada.";
            d["lic.reason.wrong_product"] = "Licença de outro produto (esperado: soulforge).";
            d["lic.reason.offline_no_cache"] = "Sem conexão para validar a licença e sem cache recente válido (máx. 24h).";
            d["lic.reason.invalid_json"] = "Manifesto de licença inválido ou corrompido.";
            return d;
        }

        private static Dictionary<string, string> BuildEn()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
            d["btn.accounts"] = "Accounts";
            d["tip.accounts"] = "Open, switch, or manage multiple accounts (as tabs or separate windows)";
            d["tip.profile"] = "Active account in this tab. Click to manage accounts.";
            d["btn.reload"] = "Reload";
            d["tip.reload"] = "Reload the game and the Optimizer script in this tab";
            d["btn.update"] = "Update";
            d["tip.update"] = "Check for a newer official Optimizer release on GitHub";
            d["btn.revalidate"] = "Revalidate SHA-256";
            d["tip.revalidate"] = "Check script integrity (advanced)";
            d["btn.autoupdate.on"] = "✓ Auto-Update: ON";
            d["btn.autoupdate.off"] = "✕ Auto-Update: OFF";
            d["tip.autoupdate"] = "Automatically download and apply newer SemVer releases";
            d["btn.lang"] = "EN";
            d["tip.lang"] = "Switch language between PT-BR and EN";
            d["btn.folder"] = "Folder";
            d["tip.folder"] = "Open the local application folder";
            d["btn.exit"] = "Exit";
            d["tip.exit"] = "Close the application completely";
            d["badge.assistant.on"] = "Assistant: ON";
            d["badge.assistant.off"] = "Assistant: OFF";
            d["badge.pending.zero"] = "Queue: 0";
            d["badge.pending.n"] = "Queue: {0}";
            d["tip.queue.empty"] = "No actions pending in the queue. Click to open the Optimizer panel.";
            d["tip.queue.pending"] = "{0} action(s) awaiting approval:\n{1}\n\nClick to open the Approval Queue.";
            d["tip.addtab"] = "Open another account in a new tab (+) · right-click: manage accounts";

            d["tray.diag"] = "Diagnostics / Advanced";
            d["tray.tooltip.auto.on"] = "Auto:ON";
            d["tray.tooltip.auto.off"] = "Auto:OFF";
            d["tray.tooltip.queue"] = "Queue:{0}";

            d["tray.show"] = "Show window";
            d["tray.accounts"] = "Manage accounts...";
            d["tray.reload"] = "Reload game + script";
            d["tray.update"] = "Check for updates";
            d["tray.revalidate"] = "Revalidate release SHA-256";
            d["tray.autoupdate.on"] = "Auto-Update: ON";
            d["tray.autoupdate.off"] = "Auto-Update: OFF";
            d["tray.lang"] = "Language: EN (switch to PT-BR)";
            d["tray.folder"] = "Open folder";
            d["tray.exit"] = "Exit";
            d["tray.assistant.on"] = "Assistant Mode: ON (read-only)";
            d["tray.assistant.off"] = "Assistant Mode: OFF";
            d["tray.pending"] = "Approval Queue: {0} pending";
            d["tray.state.running"] = "Running";
            d["tray.state.paused"] = "Paused";
            d["tray.state.assistant"] = "Assistant (read-only)";
            d["tray.state.stopped"] = "Safety stop";
            d["tray.state.update"] = "Update available";
            d["tray.minimized.title"] = "SoulForge Desktop";
            d["tray.minimized.body"] = "Still running in the system tray. Use 'Exit' in the tray menu to quit.";

            d["acct.title"] = "Manage Accounts — SoulForge Desktop";
            d["acct.info"] = "Each account has isolated login/data and can run in browser tabs or windows:";
            d["acct.open"] = "Open";
            d["acct.closed"] = "Closed";
            d["acct.current"] = "(current)";
            d["acct.openTabs"] = "Open in tab(s)";
            d["acct.openWin"] = "New window";
            d["acct.remove"] = "Remove";
            d["acct.newLabel"] = "New account (e.g., alt1, acc2, farm):";
            d["acct.addOpen"] = "Add && Open";
            d["acct.pickOne"] = "Check or select at least one account.";
            d["acct.noRemoveDefault"] = "The 'default' profile cannot be removed.";
            d["acct.alreadyOtherWin"] = "Account '{0}' is already open in another window. It has been brought to focus.";
            d["acct.quickTitle"] = "New account tab";
            d["acct.quickPrompt"] = "Pick a saved account or type a new name:";
            d["acct.openBtn"] = "Open tab";
            d["acct.cancelBtn"] = "Cancel";

            d["msg.updateTitle"] = "SoulForge Desktop - Update";
            d["msg.shaTitle"] = "SoulForge Desktop - Revalidate SHA-256";
            d["msg.reloadAfterUpd"] = "Reload this tab now to use the new optimizer.user.js?";
            d["msg.reloadAfterSha"] = "Reload this tab now to use the resynchronized optimizer.user.js?";
            d["msg.shaDiffPrompt"] = "Same version (v{0}), but the local SHA-256 differs from the published release.\r\n\r\nLocal:  {1}\r\nRemote: {2}\r\n\r\nDownload and resynchronize with the published release now?";
            d["msg.shaNewerPrompt"] = "A newer release is available (v{0}).\r\n\r\nDownload and update now?";
            d["msg.wv2Missing"] = "Microsoft Edge WebView2 Runtime was not found on this PC.\r\nInstall WebView2 Runtime to run SoulForge Desktop.";
            d["msg.scriptReloaded"] = "optimizer.user.js updated on disk and reloaded across open tabs.";
            d["msg.autoUpdTitle"] = "Auto-Update";
            d["msg.autoUpdOn"] = "Enabled: newer SemVer releases of optimizer.user.js will be applied automatically.";
            d["msg.autoUpdOff"] = "Disabled: you will only be notified when a newer SemVer release is available.";
            d["msg.updApplied"] = "optimizer.user.js updated to {0} and reloaded automatically.";
            d["msg.updAvail"] = "New version found ({0}). Use 'Update' to install.";
            d["msg.pendingTitle"] = "{0} action(s) ready to review";
            d["msg.pendingBody"] = "Open the window to review and approve.";
            d["msg.safetyTitle"] = "Safety stop";
            d["msg.assistTitle"] = "Assistant suggestion";
            d["msg.error"] = "Error";
            d["msg.warning"] = "Warning";
            d["upd.banner.ready"] = "New optimizer.user.js ({0}) ready. Reload when convenient (your profile is preserved).";
            d["upd.banner.deferred"] = "Update ({0}) deferred — auto-reloading in {1} min.";
            d["upd.banner.waitingQueue"] = "Waiting for Approval Queue to finish before reloading {0}...";
            d["upd.banner.exeReady"] = "New desktop app version ({0}) available.";
            d["upd.banner.exeUpdating"] = "Updating OtimizadorSoulForge.exe to {0} (will restart automatically)...";
            d["upd.btn.reloadNow"] = "Reload now";
            d["upd.btn.defer"] = "Defer (5 min)";
            d["upd.btn.updateExe"] = "Update .exe";
            d["upd.exeRestarting"] = "OtimizadorSoulForge.exe updated! Restarting...";

            d["lic.btn.active"] = "License: Active · exp. {0}";
            d["lic.btn.trial"] = "Trial: {0} day(s)";
            d["lic.btn.trial1"] = "Trial: 1 day";
            d["lic.btn.blocked"] = "License: Blocked";
            d["lic.btn.checking"] = "License: Checking...";
            d["lic.tip"] = "License status for this account. Click to manage or activate a key.";
            d["lic.overlay.title"] = "SoulForge License Required";
            d["lic.overlay.prompt"] = "Paste your license key to unlock the Optimizer for this account:";
            d["lic.overlay.activate"] = "Activate / Retry";
            d["lic.overlay.checking"] = "Validating license...";
            d["lic.overlay.hwidLabel"] = "This PC ID (send to the admin to lock your license):";
            d["lic.overlay.copyHwid"] = "Copy PC ID";
            d["lic.overlay.copied"] = "Copied!";
            d["lic.dialog.title"] = "SoulForge License — Profile: {0}";
            d["lic.dialog.status"] = "Status:";
            d["lic.dialog.plan"] = "Plan:";
            d["lic.dialog.id"] = "ID:";
            d["lic.dialog.expires"] = "Expires:";
            d["lic.dialog.binding"] = "PC Lock:";
            d["lic.dialog.binding.locked"] = "Locked to this PC (HWID)";
            d["lic.dialog.binding.unbound"] = "No PC lock (legacy v1)";
            d["lic.dialog.binding.mismatch"] = "Bound to another PC";
            d["lic.dialog.activation"] = "Activation:";
            d["lic.dialog.activation.bound"] = "Activated on this PC & account";
            d["lic.dialog.activation.pending"] = "Automatic activation pending";
            d["lic.dialog.activation.used"] = "Already activated on another PC/account";
            d["lic.dialog.hwid"] = "This PC ID (HWID):";
            d["lic.dialog.path"] = "Local file:";
            d["lic.dialog.keyLabel"] = "License key (license.key):";
            d["lic.dialog.saveBtn"] = "Save & Validate";
            d["lic.dialog.closeBtn"] = "Close";
            d["lic.reason.missing"] = "No license key found for this profile (license.key missing).";
            d["lic.reason.not_found"] = "License not found in the Soulforge public repository.";
            d["lic.reason.invalid_signature"] = "Invalid RS256 cryptographic signature.";
            d["lic.reason.key_mismatch"] = "The provided key does not match the signed manifest.";
            d["lic.reason.hwid_mismatch"] = "This license is already bound to another computer.";
            d["lic.reason.already_used"] = "This license has already been activated on another computer.";
            d["lic.reason.already_used_account"] = "This license is already activated on another account/tab.";
            d["lic.reason.activation_offline"] = "Offline with no valid local activation receipt.";
            d["lic.reason.activation_invalid"] = "Invalid or tampered activation receipt.";
            d["lic.reason.expired"] = "License expired.";
            d["lic.reason.revoked"] = "License revoked.";
            d["lic.reason.wrong_product"] = "License is for a different product (expected: soulforge).";
            d["lic.reason.offline_no_cache"] = "Offline with no valid recent license cache (max 24h).";
            d["lic.reason.invalid_json"] = "Invalid or corrupted license manifest.";
            return d;
        }
    }
}
