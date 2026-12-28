import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import crypto from 'node:crypto';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import worker from './worker.js';

const __filename = fileURLToPath(import.meta.url);
const WORKER_DIR = path.dirname(__filename);
const DESKTOP_ROOT = path.resolve(WORKER_DIR, '..', '..');

const privPath = path.join(os.homedir(), '.soulforge-desktop', 'issuer-keys', 'bind-private-key.jwk');
const pubXmlPath = path.join(os.homedir(), '.soulforge-desktop', 'issuer-keys', 'bind-public-key.xml');

if (!fs.existsSync(privPath) || !fs.existsSync(pubXmlPath)) {
  throw new Error('Execute primeiro: node tools/telemetry-worker/generate-bind-keys.mjs');
}

const privJwkRaw = fs.readFileSync(privPath, 'utf8');
const pubXml = fs.readFileSync(pubXmlPath, 'utf8').trim();

class MemoryKV {
  constructor() { this.map = new Map(); }
  async get(key, type) {
    const val = this.map.get(key);
    if (val === undefined) return null;
    if (type === 'json') return JSON.parse(val);
    return val;
  }
  async put(key, value) { this.map.set(key, String(value)); }
  async delete(key) { this.map.delete(key); }
}

const env = {
  TELEMETRY_KV: new MemoryKV(),
  BIND_PRIVATE_KEY_JWK: privJwkRaw,
  ADMIN_TOKEN: 'test-admin-secret-12345',
  SKIP_MANIFEST_FETCH: '1',
};

let passed = 0;
let failed = 0;
function check(name, cond, detail = '') {
  if (cond) {
    passed += 1;
    console.log(`  [PASS] ${name}`);
  } else {
    failed += 1;
    console.error(`  [FAIL] ${name} :: ${detail}`);
  }
}

async function req(method, route, { body, auth } = {}) {
  const headers = {};
  if (body !== undefined) headers['Content-Type'] = 'application/json';
  if (auth) headers.Authorization = `Bearer ${auth}`;
  const r = await worker.fetch(new Request(`https://test.local${route}`, {
    method,
    headers,
    body: body !== undefined ? JSON.stringify(body) : undefined,
  }), env);
  return { status: r.status, raw: await r.text() };
}

function sha256(s) {
  return crypto.createHash('sha256').update(s, 'utf8').digest('hex').toLowerCase();
}

console.log('==> Testando Worker de Ativacao Unica PC+Conta (JS + cross-check C# RS256)');

const licHash = sha256('SF-MONTH-TEST1-23456-789AB-CDEF0');
const legacyLicHash = sha256('SF-MONTH-LEGAC-23456-789AB-CDEF0');
const pcA = sha256('SFM-AAAA-BBBB-CCCC');
const pcB = sha256('SFM-1111-2222-3333');
const profDefault = sha256('default');
const profAlt1 = sha256('alt1');

// 1) Health check
const health = await req('GET', '/health');
const healthJson = JSON.parse(health.raw);
check('Worker /health activationReady', health.status === 200 && healthJson.activationReady === true, health.raw);

// 2) First activation on PC-A + default (V2)
const act1 = await req('POST', '/v1/license/activate', {
  body: { licenseKeyHash: licHash, hwidHash: pcA, profileHash: profDefault, profile: 'default', licenseId: 'sf-monthly-t1', appVersion: '2.1.1' },
});
const act1Json = JSON.parse(act1.raw);
check('1st activation PC-A+default returns 200 v2 firstActivation=true', act1.status === 200 && act1Json.ok && act1Json.schemaVersion === 2 && act1Json.firstActivation === true && Boolean(act1Json.signature), act1.raw);

// 3) Repeat activation on PC-A + default
const act2 = await req('POST', '/v1/license/activate', {
  body: { licenseKeyHash: licHash, hwidHash: pcA, profileHash: profDefault, profile: 'default', licenseId: 'sf-monthly-t1', appVersion: '2.1.1' },
});
const act2Json = JSON.parse(act2.raw);
check('Repeat check PC-A+default returns 200 firstActivation=false', act2.status === 200 && act2Json.ok && act2Json.firstActivation === false, act2.raw);

// 4) Second tab (alt1) on SAME PC-A rejected (403 already_used_account)
const actAlt = await req('POST', '/v1/license/activate', {
  body: { licenseKeyHash: licHash, hwidHash: pcA, profileHash: profAlt1, profile: 'alt1', licenseId: 'sf-monthly-t1', appVersion: '2.1.1' },
});
const actAltJson = JSON.parse(actAlt.raw);
check('2nd account/tab on SAME PC rejected 403 already_used_account', actAlt.status === 403 && actAltJson.status === 'already_used_account', actAlt.raw);

// 5) Second PC-B + default rejected (403 already_used)
const actB = await req('POST', '/v1/license/activate', {
  body: { licenseKeyHash: licHash, hwidHash: pcB, profileHash: profDefault, profile: 'default', licenseId: 'sf-monthly-t1', appVersion: '2.1.1' },
});
const actBJson = JSON.parse(actB.raw);
check('2nd PC-B rejected 403 already_used', actB.status === 403 && actBJson.status === 'already_used', actB.raw);

// 6) Legacy V1 (PC-only) KV record auto-migrates to PC+Account
await env.TELEMETRY_KV.put('licbind:v1:' + legacyLicHash, JSON.stringify({
  v: 1,
  licenseKeyHash: legacyLicHash,
  hwidHash: pcA,
  licenseId: 'sf-legacy-1',
  boundAt: '2026-12-28T16:00:00Z',
  lastSeenAt: '2026-12-28T16:00:00Z',
  activations: 1,
  appVersion: '2.1.0',
}));
const legacyV1Resp = await req('POST', '/v1/license/activate', {
  body: { licenseKeyHash: legacyLicHash, hwidHash: pcA, licenseId: 'sf-legacy-1', appVersion: '2.1.0' },
});
const legacyMigOk = await req('POST', '/v1/license/activate', {
  body: { licenseKeyHash: legacyLicHash, hwidHash: pcA, profileHash: profDefault, profile: 'default', licenseId: 'sf-legacy-1', appVersion: '2.1.1' },
});
const legacyAltFail = await req('POST', '/v1/license/activate', {
  body: { licenseKeyHash: legacyLicHash, hwidHash: pcA, profileHash: profAlt1, profile: 'alt1', licenseId: 'sf-legacy-1', appVersion: '2.1.1' },
});
check('Legacy v1 record auto-migrates to PC+Account and blocks 2nd tab',
  legacyV1Resp.status === 200 &&
  legacyMigOk.status === 200 &&
  legacyAltFail.status === 403 && JSON.parse(legacyAltFail.raw).status === 'already_used_account',
  `${legacyV1Resp.status} / ${legacyMigOk.status} / ${legacyAltFail.status} ${legacyAltFail.raw}`);

// 7) Admin endpoints auth check
const bindNoAuth = await req('GET', '/v1/license/bindings');
check('Admin GET /v1/license/bindings without token -> 401', bindNoAuth.status === 401, String(bindNoAuth.status));

const bindOk = await req('GET', '/v1/license/bindings', { auth: 'test-admin-secret-12345' });
const bindOkJson = JSON.parse(bindOk.raw);
check('Admin GET /v1/license/bindings lists PC-A+default entry', bindOk.status === 200 && bindOkJson.bindings[licHash]?.profile === 'default', bindOk.raw);

// 8) Cross-verify exact Worker V2 receipt JSON in compiled C# LicenseVerifier.cs
const tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), 'sf-bind-cs-'));
try {
  const receiptPath = path.join(tmpDir, 'receipt-v2.json');
  const receiptV1Path = path.join(tmpDir, 'receipt-v1.json');
  const pubPath = path.join(tmpDir, 'pub.xml');
  fs.writeFileSync(receiptPath, act1.raw, 'utf8');
  fs.writeFileSync(receiptV1Path, legacyV1Resp.raw, 'utf8');
  fs.writeFileSync(pubPath, pubXml, 'utf8');

  const psPath = path.join(tmpDir, 'verify-cs.ps1');
  const psScript = `
$ErrorActionPreference = 'Stop'
$tmp = '${tmpDir.replace(/'/g, "''")}'
$stub = Join-Path $tmp 'Stubs.cs'
$cs = 'namespace SoulForgeDesktop { public static class GeneratedVersion { public const string AppVersion = "2.1.0"; } public static class Program { public static string SanitizeProfileName(string p) { return string.IsNullOrWhiteSpace(p) ? "default" : p.Trim(); } } public static class ProfileManager { public static string GetProfileDataDir(string p) { return System.IO.Path.GetTempPath(); } } public static class I18n { public static string T(string l, string k) { return k; } public static string Format(string l, string k, params object[] a) { return string.Format(k, a); } } }'
[IO.File]::WriteAllText($stub, $cs, (New-Object Text.UTF8Encoding($false)))
$verifier = '${path.join(DESKTOP_ROOT, 'src', 'LicenseVerifier.cs').replace(/'/g, "''")}'
Add-Type -Path @($stub, $verifier) -ReferencedAssemblies @('System.dll','System.Core.dll','System.Net.Http.dll','System.Web.Extensions.dll')

$raw = [IO.File]::ReadAllText('${receiptPath.replace(/'/g, "''")}', [Text.Encoding]::UTF8)
$rawV1 = [IO.File]::ReadAllText('${receiptV1Path.replace(/'/g, "''")}', [Text.Encoding]::UTF8)
$pub = [IO.File]::ReadAllText('${pubPath.replace(/'/g, "''")}', [Text.Encoding]::UTF8).Trim()
$embPub = [SoulForgeDesktop.LicenseVerifier]::BindPublicKeyXml
$licHash = '${licHash}'
$legacyHash = '${legacyLicHash}'
$pcA = '${pcA}'
$pcB = '${pcB}'
$pDef = '${profDefault}'
$pAlt = '${profAlt1}'
$now = [DateTime]::UtcNow

$rPubMatch = ($pub -eq $embPub)
$rOk = [SoulForgeDesktop.LicenseVerifier]::ValidateBindingReceiptJson($raw, $licHash, $pcA, $embPub, $now, $pDef)
$rWrongAcc = [SoulForgeDesktop.LicenseVerifier]::ValidateBindingReceiptJson($raw, $licHash, $pcA, $embPub, $now, $pAlt)
$rWrongPc = [SoulForgeDesktop.LicenseVerifier]::ValidateBindingReceiptJson($raw, $licHash, $pcB, $embPub, $now, $pDef)
$rDowngrade = [SoulForgeDesktop.LicenseVerifier]::ValidateBindingReceiptJson($rawV1, $legacyHash, $pcA, $embPub, $now, $pDef)
$tamperedSig = $raw -replace '"signature"\\s*:\\s*"([^"]{8})', '"signature":"AAAAAAAA'
$rTamper = [SoulForgeDesktop.LicenseVerifier]::ValidateBindingReceiptJson($tamperedSig, $licHash, $pcA, $embPub, $now, $pDef)
$future = $now.AddDays(5)
$rExp = [SoulForgeDesktop.LicenseVerifier]::ValidateBindingReceiptJson($raw, $licHash, $pcA, $embPub, $future, $pDef)

Write-Output ("PUB_MATCH=" + $rPubMatch)
Write-Output ("OK=" + $rOk.IsValid + ":" + $rOk.StatusCode)
Write-Output ("WRONG_ACC=" + $rWrongAcc.IsValid + ":" + $rWrongAcc.StatusCode)
Write-Output ("WRONG_PC=" + $rWrongPc.IsValid + ":" + $rWrongPc.StatusCode)
Write-Output ("DOWNGRADE=" + $rDowngrade.IsValid + ":" + $rDowngrade.StatusCode)
Write-Output ("TAMPER=" + $rTamper.IsValid + ":" + $rTamper.StatusCode)
Write-Output ("EXPIRED=" + $rExp.IsValid + ":" + $rExp.StatusCode)
`;
  fs.writeFileSync(psPath, psScript, 'utf8');
  const csRun = spawnSync('powershell.exe', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', psPath], { encoding: 'utf8' });
  const out = (csRun.stdout || '').trim();
  check('C# EmbeddedBindPublicKeyXml matches generated key', out.includes('PUB_MATCH=True'), out + csRun.stderr);
  check('C# validates Worker V2 receipt for PC-A+default', out.includes('OK=True:bound'), out + csRun.stderr);
  check('C# rejects Worker V2 receipt on PC-A+alt1 (already_used_account)', out.includes('WRONG_ACC=False:already_used_account'), out + csRun.stderr);
  check('C# rejects Worker V2 receipt on PC-B+default (already_used)', out.includes('WRONG_PC=False:already_used'), out + csRun.stderr);
  check('C# rejects V1 downgrade when profileHash required', out.includes('DOWNGRADE=False:activation_invalid'), out + csRun.stderr);
  check('C# rejects tampered Worker signature (activation_invalid)', out.includes('TAMPER=False:activation_invalid'), out + csRun.stderr);
  check('C# rejects expired Worker receipt (activation_offline)', out.includes('EXPIRED=False:activation_offline'), out + csRun.stderr);
} finally {
  fs.rmSync(tmpDir, { recursive: true, force: true });
}

// 9) Reset PC+Account -> PC-B+alt1 can activate, PC-A+default is now rejected
const resetRes = await req('POST', '/v1/license/reset', {
  auth: 'test-admin-secret-12345',
  body: { licenseKeyHash: licHash },
});
check('Admin POST /v1/license/reset -> 200', resetRes.status === 200, resetRes.raw);

const actBAfterReset = await req('POST', '/v1/license/activate', {
  body: { licenseKeyHash: licHash, hwidHash: pcB, profileHash: profAlt1, profile: 'alt1', licenseId: 'sf-monthly-t1', appVersion: '2.1.1' },
});
const actBAfterJson = JSON.parse(actBAfterReset.raw);
check('After reset, PC-B+alt1 activates firstActivation=true', actBAfterReset.status === 200 && actBAfterJson.firstActivation === true, actBAfterReset.raw);

const actAAfterSwap = await req('POST', '/v1/license/activate', {
  body: { licenseKeyHash: licHash, hwidHash: pcA, profileHash: profDefault, profile: 'default', licenseId: 'sf-monthly-t1', appVersion: '2.1.1' },
});
check('After reset+rebind to PC-B+alt1, PC-A+default rejected 403', actAAfterSwap.status === 403, actAAfterSwap.raw);

console.log(`==> Resultado test-activation: ${passed} passou, ${failed} falhou.`);
if (failed > 0) process.exit(1);
