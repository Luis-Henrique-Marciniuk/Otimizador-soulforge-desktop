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

console.log('==> Testando Worker de Ativacao Unica (JS + cross-check C# RS256)');

const licHash = sha256('SF-MONTH-TEST1-23456-789AB-CDEF0');
const pcA = sha256('SFM-AAAA-BBBB-CCCC');
const pcB = sha256('SFM-1111-2222-3333');

// 1) Health check
const health = await req('GET', '/health');
const healthJson = JSON.parse(health.raw);
check('Worker /health activationReady', health.status === 200 && healthJson.activationReady === true, health.raw);

// 2) First activation on PC-A
const act1 = await req('POST', '/v1/license/activate', {
  body: { licenseKeyHash: licHash, hwidHash: pcA, licenseId: 'sf-monthly-t1', appVersion: '2.0.3' },
});
const act1Json = JSON.parse(act1.raw);
check('1st activation PC-A returns 200 firstActivation=true', act1.status === 200 && act1Json.ok && act1Json.firstActivation === true && Boolean(act1Json.signature), act1.raw);

// 3) Repeat activation on PC-A
const act2 = await req('POST', '/v1/license/activate', {
  body: { licenseKeyHash: licHash, hwidHash: pcA, licenseId: 'sf-monthly-t1', appVersion: '2.0.3' },
});
const act2Json = JSON.parse(act2.raw);
check('Repeat check PC-A returns 200 firstActivation=false', act2.status === 200 && act2Json.ok && act2Json.firstActivation === false, act2.raw);

// 4) Second PC-B rejected (403 already_used)
const actB = await req('POST', '/v1/license/activate', {
  body: { licenseKeyHash: licHash, hwidHash: pcB, licenseId: 'sf-monthly-t1', appVersion: '2.0.3' },
});
const actBJson = JSON.parse(actB.raw);
check('2nd PC-B rejected 403 already_used', actB.status === 403 && actBJson.status === 'already_used', actB.raw);

// 5) Admin endpoints auth check
const bindNoAuth = await req('GET', '/v1/license/bindings');
check('Admin GET /v1/license/bindings without token -> 401', bindNoAuth.status === 401, String(bindNoAuth.status));

const bindOk = await req('GET', '/v1/license/bindings', { auth: 'test-admin-secret-12345' });
const bindOkJson = JSON.parse(bindOk.raw);
check('Admin GET /v1/license/bindings lists PC-A entry', bindOk.status === 200 && Boolean(bindOkJson.bindings[licHash]), bindOk.raw);

// 6) Cross-verify exact Worker receipt JSON in compiled C# LicenseVerifier.cs
const tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), 'sf-bind-cs-'));
try {
  const receiptPath = path.join(tmpDir, 'receipt.json');
  const pubPath = path.join(tmpDir, 'pub.xml');
  fs.writeFileSync(receiptPath, act1.raw, 'utf8');
  fs.writeFileSync(pubPath, pubXml, 'utf8');

  const psPath = path.join(tmpDir, 'verify-cs.ps1');
  const psScript = `
$ErrorActionPreference = 'Stop'
$tmp = '${tmpDir.replace(/'/g, "''")}'
$stub = Join-Path $tmp 'Stubs.cs'
$cs = 'namespace SoulForgeDesktop { public static class GeneratedVersion { public const string AppVersion = "2.0.2"; } public static class Program { public static string SanitizeProfileName(string p) { return string.IsNullOrWhiteSpace(p) ? "default" : p.Trim(); } } public static class ProfileManager { public static string GetProfileDataDir(string p) { return System.IO.Path.GetTempPath(); } } public static class I18n { public static string T(string l, string k) { return k; } public static string Format(string l, string k, params object[] a) { return string.Format(k, a); } } }'
[IO.File]::WriteAllText($stub, $cs, (New-Object Text.UTF8Encoding($false)))
$verifier = '${path.join(DESKTOP_ROOT, 'src', 'LicenseVerifier.cs').replace(/'/g, "''")}'
Add-Type -Path @($stub, $verifier) -ReferencedAssemblies @('System.dll','System.Core.dll','System.Net.Http.dll','System.Web.Extensions.dll')

$raw = [IO.File]::ReadAllText('${receiptPath.replace(/'/g, "''")}', [Text.Encoding]::UTF8)
$pub = [IO.File]::ReadAllText('${pubPath.replace(/'/g, "''")}', [Text.Encoding]::UTF8).Trim()
$embPub = [SoulForgeDesktop.LicenseVerifier]::BindPublicKeyXml
$licHash = '${licHash}'
$pcA = '${pcA}'
$pcB = '${pcB}'
$now = [DateTime]::UtcNow

$rPubMatch = ($pub -eq $embPub)
$rOk = [SoulForgeDesktop.LicenseVerifier]::ValidateBindingReceiptJson($raw, $licHash, $pcA, $embPub, $now)
$rWrongPc = [SoulForgeDesktop.LicenseVerifier]::ValidateBindingReceiptJson($raw, $licHash, $pcB, $embPub, $now)
$tampered = $raw -replace '"bound"', '"hacked"'
$tamperedSig = $raw -replace '"signature"\\s*:\\s*"([^"]{8})', '"signature":"AAAAAAAA'
$rTamper = [SoulForgeDesktop.LicenseVerifier]::ValidateBindingReceiptJson($tamperedSig, $licHash, $pcA, $embPub, $now)
$future = $now.AddDays(5)
$rExp = [SoulForgeDesktop.LicenseVerifier]::ValidateBindingReceiptJson($raw, $licHash, $pcA, $embPub, $future)

Write-Output ("PUB_MATCH=" + $rPubMatch)
Write-Output ("OK=" + $rOk.IsValid + ":" + $rOk.StatusCode)
Write-Output ("WRONG_PC=" + $rWrongPc.IsValid + ":" + $rWrongPc.StatusCode)
Write-Output ("TAMPER=" + $rTamper.IsValid + ":" + $rTamper.StatusCode)
Write-Output ("EXPIRED=" + $rExp.IsValid + ":" + $rExp.StatusCode)
`;
  fs.writeFileSync(psPath, psScript, 'utf8');
  const csRun = spawnSync('powershell.exe', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', psPath], { encoding: 'utf8' });
  const out = (csRun.stdout || '').trim();
  check('C# EmbeddedBindPublicKeyXml matches generated key', out.includes('PUB_MATCH=True'), out + csRun.stderr);
  check('C# validates Worker RS256 receipt for PC-A', out.includes('OK=True:bound'), out + csRun.stderr);
  check('C# rejects Worker receipt on PC-B (already_used)', out.includes('WRONG_PC=False:already_used'), out + csRun.stderr);
  check('C# rejects tampered Worker signature (activation_invalid)', out.includes('TAMPER=False:activation_invalid'), out + csRun.stderr);
  check('C# rejects expired Worker receipt (activation_offline)', out.includes('EXPIRED=False:activation_offline'), out + csRun.stderr);
} finally {
  fs.rmSync(tmpDir, { recursive: true, force: true });
}

// 7) Reset PC -> PC-B can activate, PC-A is now rejected
const resetRes = await req('POST', '/v1/license/reset', {
  auth: 'test-admin-secret-12345',
  body: { licenseKeyHash: licHash },
});
check('Admin POST /v1/license/reset -> 200', resetRes.status === 200, resetRes.raw);

const actBAfterReset = await req('POST', '/v1/license/activate', {
  body: { licenseKeyHash: licHash, hwidHash: pcB, licenseId: 'sf-monthly-t1', appVersion: '2.0.3' },
});
const actBAfterJson = JSON.parse(actBAfterReset.raw);
check('After reset, PC-B activates firstActivation=true', actBAfterReset.status === 200 && actBAfterJson.firstActivation === true, actBAfterReset.raw);

const actAAfterSwap = await req('POST', '/v1/license/activate', {
  body: { licenseKeyHash: licHash, hwidHash: pcA, licenseId: 'sf-monthly-t1', appVersion: '2.0.3' },
});
check('After reset+rebind to PC-B, PC-A rejected 403', actAAfterSwap.status === 403, actAAfterSwap.raw);

console.log(`==> Resultado test-activation: ${passed} passou, ${failed} falhou.`);
if (failed > 0) process.exit(1);
