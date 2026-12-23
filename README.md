# Otimizador SoulForge Desktop

Aplicativo desktop Windows **100% local** (sem telemetria, sem analytics e sem sincronização em nuvem) para **SoulForge Idle**, combinando um shell nativo em **C# (.NET Framework 4.8 + Microsoft WebView2)** com o userscript **`optimizer.user.js`**.

> Endpoints externos permitidos apenas:
> - `https://jogar.soulforgeidle.com/` (o jogo)
> - Releases oficiais do repositório configurado em `update-source.txt` (`Luis-Henrique-Marciniuk/Otimizador-soulforge-desktop`)

---

## Principais Recursos

### 1. Multi-conta simultânea (abas estilo navegador)
- Barra superior de **abas estilo navegador** com botão **`+`** para abrir e alternar contas (ex.: `default`, `alt1`, `conta2`) na mesma janela, ou em janelas separadas via **`Contas`**.
- Isolamento total de sessão, cookies e `localStorage` por perfil em:
  `%USERPROFILE%\.soulforge-desktop\profiles\<conta>\webview2`
- Registro persistente de perfis em `%USERPROFILE%\.soulforge-desktop\profiles.json`.
- Mutex por perfil (`Local\SoulForgeDesktop_Profile_<conta>`) e foco automático via Win32 (`RegisterWindowMessage` + `PostMessage`) ao tentar abrir uma conta que já está em execução.
- Também aceita linha de comando: `OtimizadorSoulForge.exe --profile <conta>` (ou `--account <conta>`).

### 2. Interface amigável e 5 abas reais no Optimizer
Painel do `optimizer.user.js` separado em abas com scroll vertical isolado (`overflow-y: auto`, `min-height: 0`, `overscroll-behavior: contain`):
- **Home**: 1 ação principal destacada (**Melhorar o time**), badges de estado (**Modo Assistente**, **Fila de Aprovação**, **Trava Lendário+**), presets de objetivo (`Rush de Mapa`, `Farm de Baús/Ouro`, `Preparação de Boss`), controles de segurança e atividade recente.
- **Heróis & Times**: Top 3 times para **Farm**, **World Boss** e **Profundezas** usando dados vivos do jogo (reações, combos, bônus de grupo, **Brecha +60%/6s** com teto de 4% no dano próprio da reação, e **resistência/desvantagem aplicada no dano líquido** sem ocultar heróis do pódio). Inclui comparativo `(ATUAL)` vs `#1`, skills recomendadas por modo e diagnóstico do que melhorar em cada herói.
- **Market**: `buildMarketShoppingList(save, mode)` cruzando carências do trio (`runa_de_vinculo`, `semente_de_traco`, `pergaminho_de_tecnica`, `tomo_de_tecnica`, `conversor_elemental`, `u_transbordar`, armas atrasadas e ofertas vivas da Mara), ordenado por **ganho estimado / custo** e com marcação `Na fila`.
- **Troca (Contas)**: barramento local em `%USERPROFILE%\.soulforge-desktop\shared\roster-sync.json` (apenas snapshots não-sensíveis) comparando upgrades entre contas abertas. **Somente itens livres** da mochila podem ser sugeridos ou enfileirados para correio (nunca itens equipados em `heroes`/`roster`, `locked`, `bound`, `visual/skin`, `smithReforge`, expedições/runs ou protegidos pela política local). Itens já upados (`refine > 0` ou `stars > 0`) ficam bloqueados por padrão.
- **Forja & Masmorras**: planos com aprovação para Masmorras por objetivo (`Biblioteca`, `Forja`, `Ninho`, `Profundezas`), Ferreiro completo (refino, ascensão ★ e reforja), Artesã Nima / Mestre Ferrão e Limpeza Seletiva de Mochila (`sfo.cleanPolicy`).

### 3. Segurança e controle manual
- **`LEGACY_AUTO = false`** por padrão: todas as automações legadas em segundo plano ficam desativadas.
- **Modo Assistente (somente leitura)**: bloqueia todo envio de comandos ao jogo e apenas calcula/exibe sugestões.
- **Fila de Aprovação obrigatória**: ações em lote (incluindo `Melhorar o time`, troca de party, forja, limpeza, compras e correio) só executam após revisão e aprovação explícita (**Aprovar e Executar**, **Executar só o selecionado** ou item individual).
- **Aplicação atômica de party (`applyPartyAtomic`)**: revalida `heroes` + `roster` + `uid`s vivos no momento da execução para evitar erros de party desatualizada.
- **Fusão Lendário+ protegida**: `sfo.fuseBondRuneOnlyLegendaryPlus` (padrão `true`) bloqueia fusões `rarity >= 3` sem `runa_de_vinculo`.
- **Limpeza seletiva (`sfo.cleanPolicy`)**: raridade máxima configurável, apenas itens não usados e preservação de conjuntos/únicas.

### 4. Idioma PT-BR e EN
- Seletor **PT-BR / EN** na barra superior do app, na bandeja (`TrayIconManager`) e no cabeçalho do painel `optimizer.user.js`.
- Persistido por perfil em `%USERPROFILE%\.soulforge-desktop\profiles\<conta>\lang.txt` e sincronizado bidirecionalmente entre o executável C# e o userscript.

### 5. Versionamento SemVer e Atualizador anti-falso-alerta
- Fonte única de versão no arquivo **`VERSION`** (`X.Y.Z`).
- O **`build.ps1`** lê `VERSION` e gera automaticamente **`src/GeneratedVersion.cs`** (`GeneratedVersion.AppVersion`, usado por `Updater.AppVersion`).
- **`Updater.cs`**:
  - A verificação silenciosa de boot/timer só marca `UpdateAvailable = true` quando `remoteVersion > localVersion` (SemVer).
  - Quando `remoteVersion == localVersion` com hash diferente, expõe `HashDiffersSameVersion = true` sem disparar falso alerta; o usuário pode conferir e ressincronizar manualmente pelo botão **Revalidar SHA-256** (*Conferir integridade do script (avançado)*).
  - Sempre valida o **SHA-256** do arquivo baixado antes de substituir o `optimizer.user.js` local (com backup `.bak` em caso de falha).

---

## Estrutura do Projeto

- `VERSION` — versão SemVer atual do aplicativo/otimizador.
- `build.ps1` — gera `src/GeneratedVersion.cs`, baixa/valida assinatura Authenticode da Microsoft para as DLLs do WebView2 (`Microsoft.Web.WebView2`), compila `src/*.cs` com `csc.exe` (.NET Framework 4.8) e copia os artefatos para `dist/`.
- `optimizer.user.js` — userscript local-only com motor de simulação, recomendações, fila de aprovação, 5 abas e i18n PT-BR/EN.
- `src/`
  - `Program.cs` — entry point, parse de `--profile`/`--account` e mutex por perfil.
  - `MainForm.cs` — barra superior em tema escuro, abas estilo navegador (`+`/`×`), Gerenciador de Contas, hot-reload e auto-update.
  - `AccountTabPage.cs` — aba isolada (`WebView2` + perfil + idioma + IPC).
  - `TrayIconManager.cs` — ícone dinâmico na bandeja com status, fila e idioma.
  - `ProfileManager.cs` — persistência em `profiles.json` e foco entre janelas.
  - `CrossAccountBus.cs` — barramento local `shared/roster-sync.json` com mutex e gravação atômica.
  - `Updater.cs` — verificação SemVer, `HashDiffersSameVersion` e download com validação SHA-256.
  - `I18n.cs` — dicionário PT-BR / EN persistido por perfil.
  - `GeneratedVersion.cs` — gerado automaticamente pelo `build.ps1` a partir de `VERSION`.
- `scripts/publish-release.ps1` — automatiza bump SemVer (`-Bump auto|patch|minor|major`), validações, build, commit, tag e push opcional (`-Push`).

---

## Como Compilar e Executar

Requisitos: Windows 10/11, .NET Framework 4.8 e **Microsoft Edge WebView2 Runtime**.

```powershell
# Validar sintaxe do userscript
node --check optimizer.user.js

# Compilar para dist\OtimizadorSoulForge.exe
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# Abrir conta padrão
.\dist\OtimizadorSoulForge.exe

# Abrir outra conta diretamente via CLI
.\dist\OtimizadorSoulForge.exe --profile alt1
```

---

## Como Publicar uma Release (SemVer)

Você pode dar duplo clique em **`publicar.bat`** (atalho interativo que faz bump + build + commit + tag + push) ou rodar via PowerShell:

```powershell
# Simular sem alterar arquivos ou Git
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\publish-release.ps1 -Bump auto -DryRun

# Bump + validação + build + commit + tag + push (dispara GitHub Actions)
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\publish-release.ps1 -Bump auto -Message "feat: descricao da mudanca" -Push
```

Ao receber a tag `vX.Y.Z`, o GitHub Actions (`windows-latest`) valida a consistência das versões, executa `node --check` e `build.ps1`, e publica automaticamente:
- `optimizer.user.js`
- `OtimizadorSoulForge.exe`
- `OtimizadorSoulForge-win-x64.zip` (portátil com as DLLs do WebView2)
- `manifest.json` (com SHA-256 e tamanho de todos os artefatos)

Regras:
- `BREAKING CHANGE:` / `!:` → **MAJOR** (`X+1.0.0`)
- `feat:` → **MINOR** (`X.Y+1.0`)
- `fix:` ou fallback → **PATCH** (`X.Y.Z+1`)
- Binários (`dist/`, `.packages/`, `*.exe`, `*.dll`, `*.zip`, `*.old`) nunca são versionados no Git.

---

## Self-Test e Solução de Problemas

- O `optimizer.user.js` executa um autoteste interno (`selfTest`) após carregar o jogo e ignora automaticamente materiais especiais/de chefe conhecidos (como `brasa_da_origem`, `fragmento_de_brasa`, `trofeu_de_chefe`, `semente_de_traco` e `conversor_elemental`).
- Caso o ícone da bandeja ainda mostre o formato antigo após uma atualização local, encerre a instância anterior pelo menu **Sair** da bandeja e abra novamente `dist\OtimizadorSoulForge.exe`.
