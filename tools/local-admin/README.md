# Soulforge Local Admin

Painel web 100% local (zero dependências npm, bind estrito em `http://127.0.0.1:8787`) para gerenciar:
- **Aba 1 — Licenças (Fluxo B / fail-closed):** emitir (via `soulforge-license-issuer`), copiar chave, listar, revogar e publicar `dist-public` (exibindo os comandos `git` antes de executar).
- **Aba 2 — Versões & Release (SemVer):** validar (`node --check`), atualizar `VERSION` + rodar `build.ps1` (com `-ForceExe` opcional, desmarcado por padrão) e gerar/confirmar comandos de `commit`/`tag`/`push`.

## Segurança
- Bind exclusivo em `127.0.0.1` (recusa `0.0.0.0`).
- Proteção contra DNS-rebinding (`Host`), CORS (`Origin`) e CSRF (`X-Session-Token`).
- Notas locais ficam em `tools/local-admin/data/` (no `.gitignore`, nunca servidas via HTTP).
- `CustomerRef` e observações **nunca** entram em JSONs públicos nem em commits.
- `.github/workflows/release.yml` e `update-source.txt` são protegidos e nunca tocados pelo painel.

## Como abrir
```powershell
node .\tools\local-admin\server.mjs --host 127.0.0.1 --port 8787 --open
```
Ou dê duplo clique em `tools\local-admin\start-admin.bat`.
