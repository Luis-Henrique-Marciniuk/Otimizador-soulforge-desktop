# Soulforge Telemetry & Single-Use Activation Worker (Cloudflare Free Tier)

Endpoint unificado (zero dependências) para:
1. **Ativação Única / Trava automática no 1º uso** (`POST /v1/license/activate`, `GET /v1/license/bindings`, `POST /v1/license/reset`) — o usuário nunca precisa enviar ID do PC; a chave `SF-...` trava automaticamente no 1º PC e devolve recibo assinado em **RS256**.
2. **Telemetria de uso opt-in** (`POST /v1/events`, `GET /v1/report`).

## Segurança & Privacidade
- **Ativação única:** aceita apenas hashes SHA-256 irreversíveis (`licenseKeyHash`, `hwidHash`). Chave privada `bind-private-key.jwk` fica **fora do repositório** (`%USERPROFILE%\.soulforge-desktop\issuer-keys\`) e só entra na Cloudflare via `wrangler secret`.
- **Telemetria:** bloqueia (`HTTP 400`) qualquer campo sensível (`licenseKey`, `password`, `token`, `cookie`, `secret`, `rawSave`, `save`, etc.).
- **Rotas admin protegidas:** `GET /v1/report`, `GET /v1/license/bindings` e `POST /v1/license/reset` exigem `Authorization: Bearer <ADMIN_TOKEN>`.

## Deploy em 5 passos (PowerShell)

```powershell
# 1. Gerar o par RSA-2048 exclusivo de ativação (salvo fora do Git)
node tools\telemetry-worker\generate-bind-keys.mjs

cd tools\telemetry-worker

# 2. Criar o namespace KV e copiar o "id" para wrangler.toml
npx.cmd wrangler kv namespace create TELEMETRY_KV

# 3. Definir o token privado de admin (guarde para colar no Local Admin)
npx.cmd wrangler secret put ADMIN_TOKEN

# 4. Enviar a chave privada de ativação como secret (nunca commitar!)
Get-Content "$env:USERPROFILE\.soulforge-desktop\issuer-keys\bind-private-key.jwk" -Raw | npx.cmd wrangler secret put BIND_PRIVATE_KEY_JWK

# 5. Publicar o Worker
npx.cmd wrangler deploy
```

> Dica: use `npx.cmd` no PowerShell se a política bloquear `npx.ps1`.

## Conectar ao Desktop, Otimizador e Local Admin
1. **Ativação única (`src/LicenseVerifier.cs`):** defina `SOULFORGE_ACTIVATION_URL = "https://soulforge-telemetry.<seu-subdominio>.workers.dev";` (e garanta que `EmbeddedBindPublicKeyXml` bate com `%USERPROFILE%\.soulforge-desktop\issuer-keys\bind-public-key.xml`), depois rode `.\build.ps1`.
2. **Telemetria (`optimizer.user.js`):** opcional — defina `TELEMETRY_DEFAULT_ENDPOINT = 'https://soulforge-telemetry.<seu-subdominio>.workers.dev/v1/events'`.
3. **Local Admin (`tools/local-admin/`):** na aba **Uso & Contas (Telemetria)**, informe a **URL base do Worker** e o **ADMIN_TOKEN** (salvos localmente em `tools/local-admin/data/telemetry-config.json`, gitignored). A aba **Licenças** passará a exibir automaticamente quais chaves estão **Ativadas (1 PC)** e habilitará o botão **Resetar PC**.
