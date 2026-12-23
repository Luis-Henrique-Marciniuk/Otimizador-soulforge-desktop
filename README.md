# Otimizador SoulForge Desktop

[![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4?style=flat-square)](https://dotnet.microsoft.com/)
[![WebView2](https://img.shields.io/badge/Microsoft-WebView2-0078D4?style=flat-square)](https://developer.microsoft.com/microsoft-edge/webview2/)
[![Architecture](https://img.shields.io/badge/Local--First-No%20Telemetry-2EA043?style=flat-square)](#pt-br)
[![Languages](https://img.shields.io/badge/i18n-PT--BR%20%7C%20EN-F3B54A?style=flat-square)](#en)
[![Latest Release](https://img.shields.io/github/v/release/Luis-Henrique-Marciniuk/Otimizador-soulforge-desktop?style=flat-square&label=Release)](https://github.com/Luis-Henrique-Marciniuk/Otimizador-soulforge-desktop/releases/latest)

[Português](#pt-br) | [English](#en) | [GitHub About & Topics](#github-about)

### Download rápido para usar / Quick download (3 steps)

[![Baixar agora](https://img.shields.io/badge/Download-OtimizadorSoulForge--win--x64.zip-2EA043?style=for-the-badge&logo=windows)](https://github.com/Luis-Henrique-Marciniuk/Otimizador-soulforge-desktop/releases/latest/download/OtimizadorSoulForge-win-x64.zip)

1. **Baixe** o arquivo [**`OtimizadorSoulForge-win-x64.zip`**](https://github.com/Luis-Henrique-Marciniuk/Otimizador-soulforge-desktop/releases/latest/download/OtimizadorSoulForge-win-x64.zip) (link direto da última versão).
2. **Extraia** o `.zip` em qualquer pasta.
3. **Abra `OtimizadorSoulForge.exe`** — já inclui o script + DLLs do WebView2 e baixa futuras atualizações de `optimizer.user.js` automaticamente pelo GitHub Releases.

> **Dica:** Para compartilhar com amigos, envie este link direto:
> `https://github.com/Luis-Henrique-Marciniuk/Otimizador-soulforge-desktop/releases/latest/download/OtimizadorSoulForge-win-x64.zip`
> *(Não use o botão verde **`Code → Download ZIP`** para rodar o app — ele contém apenas o código-fonte.)*

---

<a id="pt-br"></a>
## Português

Aplicativo desktop Windows **100% local-first** (sem telemetria, sem analytics, sem sincronização em nuvem) para **SoulForge Idle**, combinando um shell nativo em **C# (.NET Framework 4.8 + Microsoft WebView2)** com o userscript **`optimizer.user.js`**.

> Endpoints externos permitidos apenas:
> - `https://jogar.soulforgeidle.com/` (o jogo)
> - Releases oficiais de `Luis-Henrique-Marciniuk/Otimizador-soulforge-desktop`

### Arquitetura Executiva

```text
+-------------------------------------------------------------------+
|  OtimizadorSoulForge.exe (.NET Framework 4.8 + WinForms)          |
|  - HUB superior em linha única: abas [default][alt1][+]           |
|    + Recarregar | Auto-Update: ON/OFF | PT-BR/EN | Fila: N | Sair |
|  - TrayIconManager (Diagnóstico/Avançado + Tooltip dinâmico)      |
|  - Updater.cs (SemVer estrito + validação SHA-256 + no-cache)     |
+---------------------------------+---------------------------------+
                                  | IPC (WebMessageReceived / PostWebMessageAsJson)
+---------------------------------v---------------------------------+
|  AccountTabPage (WebView2 isolado por perfil)                     |
|  %USERPROFILE%\.soulforge-desktop\profiles\<conta>\webview2       |
|  + optimizer.user.js (6 abas, Fusão separada, Fila de Aprovação)  |
+---------------------------------+---------------------------------+
                                  | Mutex local + escrita atômica
+---------------------------------v---------------------------------+
|  CrossAccountBus (%USERPROFILE%\.soulforge-desktop\shared\)       |
|  roster-sync.json (somente snapshots não-sensíveis, itens livres) |
+-------------------------------------------------------------------+
```

### Decisões Técnicas

| Tema | Decisão | Por quê |
| --- | --- | --- |
| **Isolamento multi-conta** | `--profile <conta>` + mutex por perfil + pasta `profiles\<conta>\webview2` | Rodar `default`, `alt1`, etc. em paralelo na mesma janela (abas) ou em janelas distintas sem colisão de sessão/cookies/`localStorage`. |
| **Troca atômica + Auto-Equipe** | `applyPartyAtomic` + `sfo.autoEquipOnPartySwap` | Revalida `heroes`, `roster` e `uid`s vivos no momento da execução, eliminando erros de party *stale*, e equipa automaticamente o melhor item livre (respeitando `locked`, `bound`, sets protegidos e `Fila de Aprovação`). |
| **Ranking vivo de times** | Cálculo bruto vs líquido (reações, grupo, **Brecha +60%/6s** com teto de 4% no proc e resistência elemental) | Nunca esconde heróis resistentes do Top 3: aplica a penalidade diretamente no dano líquido e exibe o alerta explícito junto do comparativo `(ATUAL)` vs `#1`. |
| **Troca entre contas segura** | Barramento local `roster-sync.json` com whitelist + `isItemFreeForCrossSwap` | Nunca sugere ou envia itens equipados (`heroes`/`roster`), `locked`, `bound`, skins, `smithReforge`, expedições/runs, sets/únicas protegidos ou upados por padrão. |
| **Updater anti-falso-alerta** | Fonte única `VERSION` → `src/GeneratedVersion.cs` + SemVer + SHA-256 | Check silencioso só alerta quando `remoteVersion > localVersion`; divergência de hash na mesma versão fica exposta em `HashDiffersSameVersion` para ação manual na bandeja. |
| **Leveza (CPU/RAM/disco)** | `sfoInterval` pausado em aba oculta, resize com debounce, ring buffers (`FORGE_LOG <= 50`, `ERR_MAX <= 100`), snapshot de contas deduplicado e limpeza de `.old`/logs > 7 dias | Evita loops ociosos em WebView2 ocultos, regravações desnecessárias em disco e acúmulo de artefatos temporários. |

### Screenshots / GIFs (opcional)

<details>
<summary>Ver espaço reservado para prints do HUB e do painel (<code>docs/assets/</code>)</summary>

- `docs/assets/hub-multiconta.png` — HUB superior enxuto com abas `default` e `alt1`
- `docs/assets/painel-times.png` — Aba **Heróis & Times** com Top 3, reações, Brecha e alerta de resistência
- `docs/assets/fila-aprovacao.png` — **Fila de Aprovação** e Modo Assistente

</details>

### Segurança e Controles

- **`LEGACY_AUTO = false`** por padrão (automações legadas em segundo plano desligadas).
- **Modo Assistente (read-only)**: bloqueia envio de comandos ao jogo.
- **Fila de Aprovação**: revisão explícita antes de trocar party, equipar em lote, forjar, limpar mochila, comprar ou enviar correio.
- **Limpeza Seletiva (`sfo.cleanPolicy`)**: raridade máxima, somente itens não usados e preservação de sets/únicas.
- **Fusão Lendário+**: bloqueia raridade `>= 3` sem `runa_de_vinculo` quando ativo.

### Compilação local

Requisitos: Windows 10/11, .NET Framework 4.8 e **Microsoft Edge WebView2 Runtime**.

```powershell
node --check optimizer.user.js
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\dist\OtimizadorSoulForge.exe
```

O `build.ps1` gera `dist\OtimizadorSoulForge-vX.Y.Z-win-x64.zip` contendo apenas os 5 arquivos necessários em runtime (`OtimizadorSoulForge.exe`, `optimizer.user.js`, `Microsoft.Web.WebView2.Core.dll`, `Microsoft.Web.WebView2.WinForms.dll`, `WebView2Loader.dll`).

### Aviso legal

Ferramenta auxiliar independente, de uso pessoal/educacional e **sem afiliação oficial** com os desenvolvedores de **SoulForge Idle**. Use por sua conta e risco e respeite os termos do jogo.

---

<a id="en"></a>
## English

A **100% local-first** Windows desktop app (no telemetry, no analytics, no cloud sync) for **SoulForge Idle**, pairing a native **C# (.NET Framework 4.8 + Microsoft WebView2)** shell with the **`optimizer.user.js`** userscript.

> Only allowed external endpoints:
> - `https://jogar.soulforgeidle.com/` (the game)
> - Official releases from `Luis-Henrique-Marciniuk/Otimizador-soulforge-desktop`

### Technical Decisions

| Area | Decision | Rationale |
| --- | --- | --- |
| **Multi-account isolation** | `--profile <account>` + per-profile mutex + `profiles\<account>\webview2` | Run `default`, `alt1`, etc. side-by-side in browser-style tabs or separate windows with zero session/cookie/`localStorage` collision. |
| **Atomic swap + Auto-Equip** | `applyPartyAtomic` + `sfo.autoEquipOnPartySwap` | Revalidates live `heroes`, `roster`, and `uid`s right before swapping to eliminate stale-party errors, then equips the best free gear (respecting locks, bound items, protected sets, and the Approval Queue). |
| **Live-data team ranking** | Gross vs net damage (reactions, group bonus, **Breach +60%/6s** capped at 4% proc, elemental resistance) | Keeps resistant heroes visible in the Top 3 while penalizing net damage and showing explicit resistance badges alongside `(CURRENT)` vs `#1`. |
| **Safe cross-account swap** | Local `roster-sync.json` bus + `isItemFreeForCrossSwap` | Never suggests or mails equipped (`heroes`/`roster`), `locked`, `bound`, skin, `smithReforge`, expedition/run, protected set/unique, or upgraded items by default. |
| **Anti-false-alert updater** | Single source `VERSION` → `src/GeneratedVersion.cs` + SemVer + SHA-256 | Silent checks trigger `UpdateAvailable` strictly when `remoteVersion > localVersion`; same-version hash mismatches surface via `HashDiffersSameVersion` in the tray. |
| **Resource hygiene** | Hidden-tab interval gating, debounced resize, bounded ring buffers, deduplicated bus writes, `.old`/stale log cleanup | Cuts idle CPU/RAM usage across multiple WebView2 tabs and avoids unnecessary disk churn. |

### Screenshots / GIFs (optional)

<details>
<summary>Reserved slots for screenshots in <code>docs/assets/</code></summary>

- `docs/assets/hub-multiconta.png` — Minimal single-row HUB with `default` and `alt1` tabs
- `docs/assets/painel-times.png` — **Heroes & Teams** tab with Top 3, reactions, Breach, and resistance badges
- `docs/assets/fila-aprovacao.png` — **Approval Queue** and Assistant Mode

</details>

### Disclaimer

Independent, unofficial auxiliary tool with **no official affiliation** with SoulForge Idle. Use responsibly and at your own discretion.

---

<a id="github-about"></a>
## GitHub About & Topics (copy & paste)

**About (short description):**
> Local-first Windows desktop shell (.NET Framework 4.8 + WebView2) and userscript optimizer for SoulForge Idle — multi-account tabs, live net-damage team ranking, atomic party swap, approval queue, PT-BR/EN, and SHA-256 SemVer updater.

**Recommended Topics:**
`soulforge-idle` `csharp` `dotnet-framework` `webview2` `winforms` `userscript` `javascript` `multi-account` `local-first` `windows-desktop` `semver` `sha256` `i18n` `automation-assistant`
