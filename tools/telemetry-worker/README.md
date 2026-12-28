# Soulforge Telemetry Worker (Cloudflare Free Tier)

Endpoint leve (zero dependências) para receber estatísticas de uso **opt-in** do `optimizer.user.js` entre PCs/contas.

## O que é aceito / bloqueado
- **Aceito:** `{ account, profile, ver, event, feature, tab, mode, ts }` (máx. 50 eventos / 32 KB por lote).
- **Bloqueado (HTTP 400):** `licenseKey`, `password`, `token`, `cookie`, `secret`, `rawSave`, `save`, etc.
- **Leitura protegida:** `GET /v1/report` exige `Authorization: Bearer <ADMIN_TOKEN>`.

## Deploy em 3 passos

```powershell
cd tools\telemetry-worker

# 1. Criar o namespace KV e copiar o "id" para wrangler.toml
npx wrangler kv namespace create TELEMETRY_KV

# 2. Definir o token privado de leitura (guarde para colar no Local Admin)
npx wrangler secret put ADMIN_TOKEN

# 3. Publicar o Worker
npx wrangler deploy
```

## Conectar ao Otimizador e ao Local Admin
1. **No `optimizer.user.js`:** defina `TELEMETRY_DEFAULT_ENDPOINT = 'https://soulforge-telemetry.<seu-subdominio>.workers.dev/v1/events'` (ou teste antes pelo console: `__sfoDebug.setTelemetryEndpoint('https://.../v1/events')`).
2. **No `tools/local-admin/`:** abra a aba **Uso & Contas (Telemetria)**, informe a URL base do Worker (`https://soulforge-telemetry.<seu-subdominio>.workers.dev`) e o `ADMIN_TOKEN`. Eles ficam salvos apenas localmente em `tools/local-admin/data/telemetry-config.json` (gitignored).
