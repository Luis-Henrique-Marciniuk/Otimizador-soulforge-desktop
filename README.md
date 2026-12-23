# Otimizador SoulForge Desktop

[Português](#pt-br) | [English](#en)

> **Download recomendado / Recommended download:** baixe o **asset compilado na aba Releases** ([releases/latest](https://github.com/Luis-Henrique-Marciniuk/Otimizador-soulforge-desktop/releases/latest)) — **`OtimizadorSoulForge-vX.Y.Z-win-x64.zip`** (pacote mínimo com `.exe`, `optimizer.user.js` e DLLs do WebView2) ou o **`OtimizadorSoulForge.exe`** avulso caso as DLLs do WebView2 já estejam na sua pasta.
>
> **Não** use o botão verde **`Code -> Download ZIP`** se você quer apenas rodar o aplicativo (aquele ZIP contém apenas código-fonte).

---

<a id="pt-br"></a>
## Português

Aplicativo desktop Windows **100% local** (sem telemetria, sem analytics e sem sincronização em nuvem) para **SoulForge Idle**, combinando um shell nativo em **C# (.NET Framework 4.8 + Microsoft WebView2)** com o userscript **`optimizer.user.js`**.

> Endpoints externos permitidos apenas:
> - `https://jogar.soulforgeidle.com/` (o jogo)
> - Releases oficiais do repositório configurado em `update-source.txt` (`Luis-Henrique-Marciniuk/Otimizador-soulforge-desktop`)

### Principais Recursos

1. **Multi-conta simultânea (abas estilo navegador e CLI)**
   - Abra várias contas em paralelo na mesma janela usando o botão **`+`** (abas como `default`, `alt1`, `conta2`) ou em janelas separadas.
   - Sessão, cookies e `localStorage` totalmente isolados por perfil em:
     `%USERPROFILE%\.soulforge-desktop\profiles\<conta>\webview2`
   - Registro local de perfis em `%USERPROFILE%\.soulforge-desktop\profiles.json`, mutex por perfil e foco automático via Win32 (`RegisterWindowMessage` + `PostMessage`) quando a conta já está aberta.
   - Também suporta linha de comando: `OtimizadorSoulForge.exe --profile <conta>` (ou `--account <conta>`).

2. **HUB superior enxuto em linha única**
   - **Esquerda**: abas das contas abertas (`default`, `alt1`, ... com indicador de status, barra dourada na aba ativa e `×` nas abas extras) + botão **`+`** (botão direito abre o Gerenciador de Contas).
   - **Direita**: apenas 5 controles claros — **`Recarregar`**, **`Auto-Update: ON/OFF`**, **`PT-BR / EN`**, **`Fila: N`** (tooltip com resumo e clique para focar a Fila de Aprovação) e **`Sair`**.
   - Recursos avançados/técnicos (**Verificar atualização**, **Revalidar SHA-256 da release** e **Abrir pasta**) ficam organizados no menu da **bandeja do Windows → `Diagnóstico / Avançado`**.

3. **5 abas internas no painel do Optimizer**
   Scroll vertical isolado por aba (`overflow-y: auto`, `min-height: 0`, `overscroll-behavior: contain`):
   - **Home**: ação principal (**Melhorar o time**), badges de estado (**Modo Assistente**, **Fila de Aprovação**, **Trava Lendário+**), presets (`Rush de Mapa`, `Farm de Baús/Ouro`, `Preparação de Boss`), controles de segurança e atividade recente.
   - **Heróis & Times**: Top 3 para **Farm**, **World Boss** e **Profundezas** com dados vivos do jogo (reações, combos, bônus de grupo, **Brecha +60%/6s** com teto de 4% no dano próprio da reação, e **resistência aplicada no dano líquido** sem ocultar heróis do pódio). Inclui comparativo `(ATUAL)` vs `#1`, skills recomendadas e diagnóstico do que melhorar em cada herói.
   - **Market**: `buildMarketShoppingList(save, mode)` cruzando carências do trio (`runa_de_vinculo`, `semente_de_traco`, `pergaminho_de_tecnica`, `tomo_de_tecnica`, `conversor_elemental`, `u_transbordar`, armas atrasadas e ofertas vivas da Mara), ordenado por **ganho estimado / custo**.
   - **Troca (Contas)**: barramento local em `%USERPROFILE%\.soulforge-desktop\shared\roster-sync.json` (somente snapshots não-sensíveis). Permite sugerir/enfileirar para correio **apenas itens livres** da mochila — bloqueia itens equipados (`heroes` ou `roster`), `locked`, `bound`, `visual/skin`, `smithReforge`, expedições/runs, sets/únicas protegidos e, por padrão, itens upados (`refine > 0` ou `stars > 0`).
   - **Forja & Masmorras**: planos com aprovação para Masmorras (`Biblioteca`, `Forja`, `Ninho`, `Profundezas`), Ferreiro completo (refino, ascensão ★ e reforja), Artesã Nima / Mestre Ferrão e **Limpeza Seletiva de Mochila** (`sfo.cleanPolicy`).

4. **Segurança e controle manual**
   - **`LEGACY_AUTO = false`** por padrão: automações legadas em segundo plano ficam desativadas.
   - **Modo Assistente (somente leitura)**: bloqueia todo comando ao jogo e apenas calcula/exibe sugestões.
   - **Fila de Aprovação obrigatória**: ações em lote (incluindo troca de party via **`applyPartyAtomic`**, forja, limpeza, compras e correio) só executam após aprovação explícita.
   - **`applyPartyAtomic`**: revalida `heroes` + `roster` + `uid`s vivos no momento da execução para evitar erros de party desatualizada.
   - **Fusão Lendário+ protegida**: `sfo.fuseBondRuneOnlyLegendaryPlus` (padrão `true`) bloqueia fusões `rarity >= 3` sem `runa_de_vinculo`.
   - **Limpeza Seletiva (`sfo.cleanPolicy`)**: raridade máxima configurável, apenas itens não usados e preservação de conjuntos/únicas.

5. **Idioma PT-BR e EN**
   - Alternância rápida na barra superior, na bandeja e no cabeçalho do `optimizer.user.js`.
   - Persistido por perfil em `%USERPROFILE%\.soulforge-desktop\profiles\<conta>\lang.txt` e sincronizado entre C# e userscript.

6. **SemVer + Anti-falso-alerta no `Updater.cs`**
   - Fonte única de versão em **`VERSION`** (`X.Y.Z`), propagada para **`src/GeneratedVersion.cs`** pelo `build.ps1`.
   - A verificação silenciosa de boot/timer só marca `UpdateAvailable = true` quando `remoteVersion > localVersion` (SemVer).
   - Se `remoteVersion == localVersion` com hash diferente, expõe `HashDiffersSameVersion = true` sem disparar falso alerta (ressincronização manual em **`Diagnóstico / Avançado → Revalidar SHA-256 da release`**).
   - Sempre valida o **SHA-256** antes de substituir o `optimizer.user.js` local (com backup `.bak` em caso de falha).

### Como compilar localmente

Requisitos: Windows 10/11, .NET Framework 4.8 e **Microsoft Edge WebView2 Runtime**.

```powershell
# Validar sintaxe do userscript
node --check optimizer.user.js

# Compilar e gerar dist\OtimizadorSoulForge.exe + pacote mínimo .zip
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# Abrir conta padrão ou específica via CLI
.\dist\OtimizadorSoulForge.exe
.\dist\OtimizadorSoulForge.exe --profile alt1
```

O `build.ps1` gera em `dist\` o pacote mínimo **`OtimizadorSoulForge-vX.Y.Z-win-x64.zip`**, contendo **apenas**:
- `OtimizadorSoulForge.exe`
- `optimizer.user.js`
- `Microsoft.Web.WebView2.Core.dll`
- `Microsoft.Web.WebView2.WinForms.dll`
- `WebView2Loader.dll`

### Publicação de Releases (SemVer)

Use o atalho **`publicar.bat`** ou rode via PowerShell:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\publish-release.ps1 -Bump auto -DryRun
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\publish-release.ps1 -Bump auto -Message "feat: ..." -Push
```

---

<a id="en"></a>
## English

A **100% local** Windows desktop application (no telemetry, no analytics, no cloud sync) for **SoulForge Idle**, pairing a native **C# (.NET Framework 4.8 + Microsoft WebView2)** shell with the **`optimizer.user.js`** userscript.

> Only allowed external endpoints:
> - `https://jogar.soulforgeidle.com/` (the game)
> - Official releases from the repository configured in `update-source.txt` (`Luis-Henrique-Marciniuk/Otimizador-soulforge-desktop`)

### Key Features

1. **Simultaneous multi-account (browser-style tabs & CLI)**
   - Run multiple accounts in parallel inside one window via the **`+`** button (`default`, `alt1`, `acc2`) or in separate windows.
   - Fully isolated session, cookies, and `localStorage` per profile under:
     `%USERPROFILE%\.soulforge-desktop\profiles\<account>\webview2`
   - Local profile registry in `%USERPROFILE%\.soulforge-desktop\profiles.json`, per-profile mutex, and automatic Win32 window focus (`RegisterWindowMessage` + `PostMessage`).
   - CLI support: `OtimizadorSoulForge.exe --profile <account>` (or `--account <account>`).

2. **Minimal single-row top HUB**
   - **Left**: open account tab chips (`default`, `alt1`, ... with status dot, gold active indicator, and `×` close button on secondary tabs) + **`+`** button (right-click opens Account Manager).
   - **Right**: only 5 essential controls — **`Reload`**, **`Auto-Update: ON/OFF`**, **`PT-BR / EN`**, **`Queue: N`** (tooltip with pending summary; click focuses the Approval Queue), and **`Exit`**.
   - Advanced tools (**Check for updates**, **Revalidate release SHA-256**, and **Open folder**) live in the Windows tray menu under **`Diagnostics / Advanced`**.

3. **5 real internal Optimizer tabs**
   Isolated vertical scrolling per tab (`overflow-y: auto`, `min-height: 0`, `overscroll-behavior: contain`):
   - **Home**: single main CTA (**Improve Team**), status badges (**Assistant Mode**, **Approval Queue**, **Legendary+ Guard**), presets (`Map Rush`, `Chest/Gold Farm`, `Boss Prep`), safety toggles, and recent activity.
   - **Heroes & Teams**: Top 3 for **Farm**, **World Boss**, and **Depths** using live game data (reactions, combos, group bonus, **Breach +60%/6s** with 4% proc cap, and **elemental resistance applied to net damage** without hiding heroes from the podium). Includes `(CURRENT)` vs `#1` comparison, skill recommendations, and per-hero improvement tips.
   - **Market**: `buildMarketShoppingList(save, mode)` matching trio gaps (`runa_de_vinculo`, `semente_de_traco`, `pergaminho_de_tecnica`, `tomo_de_tecnica`, `conversor_elemental`, `u_transbordar`, outdated weapons, and live Mara offers), sorted by **estimated gain / cost**.
   - **Account Swap**: local IPC bus at `%USERPROFILE%\.soulforge-desktop\shared\roster-sync.json` (non-sensitive snapshots only). Only **free bag items** can be suggested or queued for mail — blocks equipped items (`heroes` or `roster`), `locked`, `bound`, `visual/skin`, `smithReforge`, expeditions/runs, protected sets/uniques, and upgraded items (`refine > 0` or `stars > 0`) by default.
   - **Forge & Dungeons**: approval-gated plans for Dungeons (`Library`, `Forge`, `Nest`, `Depths`), full Blacksmith (refine, ★ ascension, reforge), Nima / Ferrao crafting, and **Selective Bag Cleanup** (`sfo.cleanPolicy`).

4. **Safety & Manual Control**
   - **`LEGACY_AUTO = false`** by default: legacy background automations stay disabled.
   - **Assistant Mode (read-only)**: blocks all outgoing game commands and only computes suggestions.
   - **Mandatory Approval Queue**: batch actions (including party swaps via **`applyPartyAtomic`**, forge, cleanup, market buys, and mail) execute only after explicit user approval.
   - **`applyPartyAtomic`**: revalidates live `heroes` + `roster` + `uid`s right before swapping to eliminate stale-party errors.
   - **Legendary+ fusion guard**: `sfo.fuseBondRuneOnlyLegendaryPlus` (default `true`) blocks `rarity >= 3` fusions without `runa_de_vinculo`.
   - **Selective Cleanup (`sfo.cleanPolicy`)**: max rarity cap, unused-only filter, and set/unique preservation.

5. **PT-BR & EN Localization**
   - Instant toggle in the top HUB, tray menu, and `optimizer.user.js` header.
   - Persisted per profile in `%USERPROFILE%\.soulforge-desktop\profiles\<account>\lang.txt` and synced across C# and JS.

6. **SemVer + Anti-False-Alert `Updater.cs`**
   - Single version source in **`VERSION`** (`X.Y.Z`), compiled into **`src/GeneratedVersion.cs`** by `build.ps1`.
   - Silent boot/timer checks set `UpdateAvailable = true` strictly when `remoteVersion > localVersion` (SemVer).
   - When `remoteVersion == localVersion` with a differing hash, `HashDiffersSameVersion = true` is exposed without firing a false alert (manual resync via tray **`Diagnostics / Advanced → Revalidate release SHA-256`**).
   - Always validates **SHA-256** before replacing local `optimizer.user.js` (with `.bak` rollback on error).

### Local Build

Requirements: Windows 10/11, .NET Framework 4.8, and **Microsoft Edge WebView2 Runtime**.

```powershell
# Validate userscript syntax
node --check optimizer.user.js

# Build dist\OtimizadorSoulForge.exe + minimal release .zip
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# Launch default or named profile
.\dist\OtimizadorSoulForge.exe
.\dist\OtimizadorSoulForge.exe --profile alt1
```

`build.ps1` outputs the minimal **`OtimizadorSoulForge-vX.Y.Z-win-x64.zip`** in `dist\`, containing **only**:
- `OtimizadorSoulForge.exe`
- `optimizer.user.js`
- `Microsoft.Web.WebView2.Core.dll`
- `Microsoft.Web.WebView2.WinForms.dll`
- `WebView2Loader.dll`

### Publishing Releases (SemVer)

Use **`publicar.bat`** or run via PowerShell:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\publish-release.ps1 -Bump auto -DryRun
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\publish-release.ps1 -Bump auto -Message "feat: ..." -Push
```
