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
|  - Votos / links externos abertos no navegador padrão do sistema  |
+---------------------------------+---------------------------------+
                                  | IPC (WebMessageReceived / PostWebMessageAsJson)
+---------------------------------v---------------------------------+
|  AccountTabPage (WebView2 isolado por perfil)                     |
|  %USERPROFILE%\.soulforge-desktop\profiles\<conta>\webview2       |
|  + optimizer.user.js                                              |
|    - Motor DPS-first (BALANCE_CONFIG + caps por classe + overflow)|
|    - 6 abas (Home, Times, Fusão, Forja/Expedições, Market, Troca) |
|    - Detector local de drift de esquema/invariantes               |
+---------------------------------+---------------------------------+
                                  | Mutex local + escrita atômica
+---------------------------------v---------------------------------+
|  CrossAccountBus (%USERPROFILE%\.soulforge-desktop\shared\)       |
|  roster-sync.json (somente snapshots não-sensíveis, itens livres) |
+-------------------------------------------------------------------+
```

### Tudo o que já foi implementado

#### 1. Shell Desktop Windows (C# / .NET Framework 4.8 + WebView2)
- **HUB superior enxuto em linha única**: abas estilo navegador (`default`, `alt1`, `+`), **Recarregar**, toggle **Auto-Update: ON/OFF** (habilitado por padrão no 1º uso), seletor **PT-BR / EN** sincronizado por perfil, indicador **Fila: N** (com clique para focar a fila) e **Sair**.
- **Multi-conta simultânea**: `--profile <conta>` / abas com `Mutex` por perfil e cache WebView2 totalmente isolado em `%USERPROFILE%\.soulforge-desktop\profiles\<conta>\webview2`.
- **Bandeja do Windows (`TrayIconManager`)**: notificações nativas para ações pendentes na fila, parada de segurança e atualização disponível; menu de diagnóstico avançado (**Revalidar SHA-256**, **Abrir pasta**).
- **Auto-update seguro (`Updater.cs`)**: fonte única `VERSION` → `src/GeneratedVersion.cs`, headers `NoCache`/`NoStore`, SemVer estrito (`remoteVersion > localVersion` para evitar falso alerta), conferência SHA-256, reload com opções **Recarregar agora / Adiar** para atualizações de `optimizer.user.js` e substituição de `.exe` apenas em mudança real de binário.
- **Votos no navegador padrão**: handler IPC seguro (`open_external_url`) validando `http`/`https` via `UseShellExecute = true`.

#### 2. Motor de Avaliação DPS-First (`BALANCE_CONFIG`)
- **Configuração centralizada**: `baseCaps`, `hardCaps`, `allowPassiveCapOverflow`, `overflowableStats`, `classCapOverrides` (pronto para plugar novos caps de patch por `subclassId`/`classId`), `roleWeights`, `brecha` (`+60%/6s`, teto `4%` proc), `groupBonus`, `reactions` e `scoring` (`netDpsWeight: 0.75`, `scoreWeight: 0.25`).
- **Eficiência real de DPS (`heroDpsEfficiency`)**: usa apenas o atributo ofensivo principal (`ATK` físico ou `MATK` mágico), respeita caps com overflow passivo controlado e penaliza stats sem retorno de dano no papel do herói (`wastedPenalty`).
- **Deltas padronizados (`+% DPS líq.`)**: exibidos de forma consistente em Home, Previews, Fila de Aprovação, Times, Fusão, Nima & Ferrão, Ascensão `★` e histórico de execução (`formatSwapGainHistory`).

#### 3. Abas e Recursos do `optimizer.user.js`
- **Home**:
  - Seletor explícito de modo (`Farm`, `World Boss`, `Profundezas` — sem vazamento de `DEPTHS`).
  - Ação principal **Melhorar o time** restrita exclusivamente ao trio ativo (gear livre, skills e pontos livres).
  - Motor unificado entre **Melhorar o time** e **Pré-visualizar ações**, com filtros (`Tudo`, `Gear livre`, `Reforge/Fusão/Ascensão`) e diagnóstico detalhado dos motivos de ocultação.
  - Presets de objetivo (`Rush de Mapa`, `Farm de Baús/Ouro`, `Preparação de Boss`).
  - **Modo Assistente (read-only)**, **Fila de Aprovação** e toggle **Auto-Equipe ao trocar de time** (`sfo.autoEquipOnPartySwap`).
- **Heróis & Times**:
  - Ranking **Top 3** para **Farm**, **World Boss** e **Profundezas** usando dados vivos, reações elementais, bônus de grupo, **Brecha (+60%/6s, teto 4% proc)** e **resistências/imunidades aplicadas diretamente no DPS líquido** (sem ocultar heróis resistentes do pódio).
  - Comparativo `(ATUAL)` vs `#1`, **troca atômica de party (`applyPartyAtomic`)** e histórico detalhado com `% DPS líq.` ganho e ranking da conta.
  - **O que melhorar em cada herói**: arma, **armaduras e ascensão `★` com cópias livres**, 2º traço/Semente de Traço, skills/pontos livres, aviso de eficiência DPS e teto **`MAX_TECHNIQUE_RANK = 5`** (sem alerta falso de Tomo quando já está `MAX (5/5)`).
- **Fusão (aba dedicada)**:
  - Simulador **Antes vs. Depois** de heróis e pets elegíveis avaliado em **todas as formações da conta**.
  - Trava de segurança **Fusão Lendário+ só com `runa_de_vinculo`** (`sfo.fuseBondRuneOnlyLegendaryPlus`), custo real, saldo restante e botão individual **Enviar p/ Fila**.
- **Forja & Masmorras (com sub-aba Expedições)**:
  - **Escolha de Ascensão (`★` / traços)**: compara cada opção pendente com `% DPS líq.`, `Δ` vs demais opções, impacto em SP/recarga/conjunto, selo **Recomendada** e lista de armaduras que compensam ascender.
  - **Masmorras por objetivo** (`biblioteca`, `forja`, `ninho`, `profundezas`) com parada de segurança após derrotas seguidas.
  - **Ferreiro** (refino seguro, ascensão `★`, reforja com prioridade DPS) e **Artesã Nima & Mestre Ferrão** com simulação **Antes vs. Depois**, nomes legíveis, comparação com o item equipado, melhor encaixe entre formações e bloqueio de receitas incompletas.
  - **Limpeza seletiva de mochila (`sfo.cleanPolicy`)**: destino (`gold`, `desmontar`, `material`) com recomendação automática, checkboxes por raridade com contagem real, toggle `Incluir itens de conjunto` (desligado por padrão), proteção de equipados/`locked`/`bound`/únicas e prévia obrigatória.
  - **Expedições (sub-aba)**: simulador usando apenas heróis do **Roster** (nunca desmonta a Party ativa), mostrando formação recomendada, chance estimada de sucesso, duração, recompensa esperada e alertas de prontidão (ex.: sem arma, pontos livres, traço morto).
- **Market**:
  - Restrito exclusivamente ao **trio ativo (`Party`)**, ocultando itens sem ganho positivo ou para outros times.
  - Lista todas as linhas compráveis disponíveis com filtros de moeda, orçamento, itens acessíveis e marcação explícita de itens de **ascensão**.
- **Troca entre Contas (Local)**:
  - Barramento `roster-sync.json` local sugerindo upgrades entre contas abertas.
  - **Somente itens livres da mochila** (bloqueia equipados em `heroes`/`roster`, `locked`, `bound`, skins, `smithReforge`, expedições/runs e itens upados por padrão).

#### 4. Detector Local de Drift de Esquema & Invariantes
- **`detectSchemaDrift`**: valida no boot, após carregar fórmulas, no `render()` (com debounce) e no ciclo de 30s as chaves e tipos dos módulos críticos: `party`, `roster`, `inventory`, `forge`, `fusion`, `market` e `expeditions`.
- **Invariantes numéricas**: detecta `NaN`/`Infinity` em `dps`, `rarity`/`slot` inválidos, `techniqueRank > MAX_TECHNIQUE_RANK`, arrays inesperadamente vazios e chaves removidas frente ao último snapshot íntegro (`schemaSignature` leve salvo por perfil em `localStorage`, sem dados pessoais/tokens).
- **Captura integrada com `safeSection`**: exceções de renderização e divergências entram no ring buffer local (`sfo.driftLog`, até 40 entradas deduplicadas).
- **Aviso discreto + JSON pronto para IDE**: banner **"Possível drift de patch detectado"** com lista dos módulos afetados e botão **"Copiar diagnóstico"** gerando JSON enxuto (`{ scriptVersion, profile, timestamp, modulesAffected, missingFields, invalidValues, lastErrors }`).

### Decisões Técnicas

| Tema | Decisão | Por quê |
| --- | --- | --- |
| **Isolamento multi-conta** | `--profile <conta>` + mutex por perfil + pasta `profiles\<conta>\webview2` | Rodar múltiplas contas em paralelo sem colisão de sessão/cookies/`localStorage`. |
| **Motor DPS-first** | `BALANCE_CONFIG` + `classCapOverrides` + `effectiveStatCap` | Centraliza caps, pesos e regras de rebalance em um único ponto fácil de atualizar após patches. |
| **Troca atômica + Auto-Equipe** | `applyPartyAtomic` + `sfo.autoEquipOnPartySwap` | Elimina erros de party *stale* e equipa automaticamente o melhor item livre com histórico `% DPS líq.`. |
| **Ranking vivo de times** | Bruto vs DPS líquido (reações, grupo, **Brecha +60%/6s** teto 4%, resistência) | Nunca esconde heróis resistentes do Top 3; penaliza no DPS líquido e exibe alerta explícito. |
| **Detecção local de drift** | `detectSchemaDrift` + `safeSection` + ring buffer `sfo.driftLog` | Avisa rapidamente quando um patch do servidor muda campos ou gera `NaN`, sem telemetria e sem travar o painel. |
| **Updater anti-falso-alerta** | Fonte única `VERSION` → `src/GeneratedVersion.cs` + SemVer + SHA-256 | Check silencioso só alerta quando `remoteVersion > localVersion`; divergência na mesma versão fica na bandeja. |
| **Leveza (CPU/RAM/disco)** | `sfoInterval` pausado em aba oculta, debounce, ring buffers, limpeza de `.old`/logs > 7 dias | Reduz uso ocioso em abas WebView2 ocultas e evita acúmulo de artefatos temporários. |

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
- **100% local**: nenhuma telemetria, analytics ou envio de diagnóstico externo.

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

### Implemented Features

#### 1. Windows Desktop Shell (C# / .NET Framework 4.8 + WebView2)
- **Minimal single-row top HUB**: browser-style account tabs (`default`, `alt1`, `+`), **Reload**, **Auto-Update: ON/OFF** toggle (ON by default on first launch), profile-synced **PT-BR / EN** selector, clickable **Queue: N** badge, and **Exit**.
- **Simultaneous multi-account**: `--profile <account>` / tabs with per-profile `Mutex` and isolated storage at `%USERPROFILE%\.soulforge-desktop\profiles\<account>\webview2`.
- **System Tray (`TrayIconManager`)**: native notifications for pending approval items, safety stops, and updates; advanced diagnostics menu (**Revalidate SHA-256**, **Open folder**).
- **Safe SemVer + SHA-256 auto-updater (`Updater.cs`)**: single source `VERSION` → `src/GeneratedVersion.cs`, `NoCache`/`NoStore` headers, strict `remoteVersion > localVersion` check (anti-false-alert), live script updates with **Reload now / Defer**, and `.exe` replacement reserved for binary version/hash changes.
- **System browser votes**: safe `open_external_url` IPC handler validating `http`/`https` via `UseShellExecute = true`.

#### 2. DPS-First Modular Engine (`BALANCE_CONFIG`)
- **Centralized balance config**: `baseCaps`, `hardCaps`, `allowPassiveCapOverflow`, `overflowableStats`, `classCapOverrides` (plug future patch caps by `subclassId`/`classId`), `roleWeights`, `brecha` (`+60%/6s`, `4%` proc cap), `groupBonus`, `reactions`, and `scoring` (`netDpsWeight: 0.75`, `scoreWeight: 0.25`).
- **True DPS efficiency (`heroDpsEfficiency`)**: uses only the hero's primary damage stat (`ATK` physical or `MATK` magic), applies controlled passive cap overflow, and penalizes wasted off-role stats (`wastedPenalty`).
- **Standardized `+% net DPS` deltas**: unified across Home, Previews, Approval Queue, Teams, Fusion, Nima & Ferrao, `★` Ascension, and execution history (`formatSwapGainHistory`).

#### 3. Optimizer Tabs & Simulators (`optimizer.user.js`)
- **Home**: explicit mode selector (`Farm`, `World Boss`, `Depths` — no `DEPTHS` leak), active-trio-only **Improve Team**, unified evaluation engine with **Preview actions** (filters & hidden-reason diagnostics), goal presets, **Assistant Mode**, **Approval Queue**, and **Auto-equip on party swap**.
- **Heroes & Teams**: live **Top 3** for Farm/WB/Depths with elemental reactions, group bonuses, **Breach (+60%/6s, 4% proc cap)**, elemental resistance penalties applied to net DPS (keeping resistant heroes visible), `(CURRENT)` vs `#1` comparison, **atomic party swap (`applyPartyAtomic`)** with real `% net DPS` history, **Armor & `★` ascension** recommendations, wasted-stat alerts, and **`MAX_TECHNIQUE_RANK = 5`** cap awareness.
- **Fusion (dedicated tab)**: Before vs. After hero/pet fusion simulator evaluated across **all account formations**, real cost/balance, and **Legendary+ `runa_de_vinculo` guard**.
- **Forge & Dungeons (with Expeditions sub-tab)**: `★` Ascension choice comparator (`% net DPS`, `Δ` vs alternatives, SP/CD/set impact, **Recommended** badge), goal-based Dungeons with loss-streak stop, Blacksmith, Nima & Ferrao Before vs. After craft simulator with readable names and formation fit, **Selective Bag Cleanup** (destination recommendation, per-rarity checkboxes with counts, set toggle off by default, mandatory preview), and **Roster-only Expeditions** simulator with readiness alerts.
- **Market**: restricted strictly to the **active Party**, showing all purchasable positive-gain rows with currency, budget, affordability, and **ascension** material filters.
- **Cross-Account Swap (Local)**: `roster-sync.json` local bus matching **free bag items only** (blocks equipped `heroes`/`roster`, `locked`, `bound`, skins, `smithReforge`, expeditions/runs, and upgraded items by default).

#### 4. Local Schema Drift & Invariants Detector
- **`detectSchemaDrift`**: checks keys and types of `party`, `roster`, `inventory`, `forge`, `fusion`, `market`, and `expeditions` on boot, after loading game formulas, on debounced `render()`, and on the 30s interval.
- **Numeric invariants**: catches `NaN`/`Infinity` DPS, invalid `rarity`/`slot`, `techniqueRank > MAX_TECHNIQUE_RANK`, unexpected empty arrays, and keys missing from the last healthy per-profile `schemaSignature` snapshot (no personal data or tokens).
- **`safeSection` integration**: render exceptions and drift events are recorded in the bounded local ring buffer (`sfo.driftLog`, max 40 deduplicated entries).
- **Discrete banner + IDE-ready JSON**: shows **"Possible patch drift detected"** with affected modules and a 1-click **"Copy diagnostics"** button exporting `{ scriptVersion, profile, timestamp, modulesAffected, missingFields, invalidValues, lastErrors }`.

### Technical Decisions

| Area | Decision | Rationale |
| --- | --- | --- |
| **Multi-account isolation** | `--profile <account>` + per-profile mutex + `profiles\<account>\webview2` | Run multiple accounts side-by-side with zero session/cookie/`localStorage` collision. |
| **DPS-first engine** | `BALANCE_CONFIG` + `classCapOverrides` + `effectiveStatCap` | One place to update class caps, weights, and rebalance rules after game patches. |
| **Atomic swap + Auto-Equip** | `applyPartyAtomic` + `sfo.autoEquipOnPartySwap` | Eliminates stale-party errors and equips best free gear with `% net DPS` history. |
| **Live-data team ranking** | Gross vs net DPS (reactions, group bonus, **Breach +60%/6s** 4% cap, resistance) | Keeps resistant heroes visible in Top 3 while penalizing net DPS with explicit badges. |
| **Local drift detection** | `detectSchemaDrift` + `safeSection` + `sfo.driftLog` ring buffer | Flags patch breakage or `NaN` immediately, 100% locally and without crashing the panel. |
| **Anti-false-alert updater** | Single source `VERSION` → `src/GeneratedVersion.cs` + SemVer + SHA-256 | Silent checks trigger only when `remoteVersion > localVersion`; same-version hash mismatches stay in the tray. |
| **Resource hygiene** | Hidden-tab interval gating, debounce, bounded ring buffers, `.old`/stale log cleanup | Reduces idle CPU/RAM across WebView2 tabs and avoids disk churn. |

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
> Local-first Windows desktop shell (.NET Framework 4.8 + WebView2) and DPS-first userscript optimizer for SoulForge Idle — multi-account tabs, live net-DPS team ranking, expeditions, armor/ascension sims, schema drift detector, approval queue, PT-BR/EN, and SHA-256 SemVer updater.

**Recommended Topics:**
`soulforge-idle` `csharp` `dotnet-framework` `webview2` `winforms` `userscript` `javascript` `multi-account` `local-first` `windows-desktop` `semver` `sha256` `i18n` `automation-assistant`
