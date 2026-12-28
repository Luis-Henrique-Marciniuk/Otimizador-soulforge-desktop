import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import crypto from 'node:crypto';
import { spawn, spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const __filename = fileURLToPath(import.meta.url);
const ADMIN_DIR = path.dirname(__filename);
const DESKTOP_ROOT = path.resolve(ADMIN_DIR, '..', '..');
const ISSUER_ROOT = path.resolve(
  process.env.SOULFORGE_ISSUER_DIR || path.join(DESKTOP_ROOT, '..', 'soulforge-license-issuer')
);
const PUBLIC_LICENSES_ROOT = path.resolve(
  process.env.SOULFORGE_PUBLIC_LICENSES_DIR || path.join(DESKTOP_ROOT, '..', 'soulforge-licenses-public')
);

const DATA_DIR = path.join(ADMIN_DIR, 'data');
const NOTES_PATH = path.join(DATA_DIR, 'notes.json');
const KEYS_PATH = path.join(DATA_DIR, 'issued-keys.json');
const RELEASE_NOTES_PATH = path.join(DATA_DIR, 'release-notes-2.0.0.json');
const CHECKLIST_PATH = path.join(DATA_DIR, 'release-checklist-2.0.0.json');
const TELEMETRY_CONFIG_PATH = path.join(DATA_DIR, 'telemetry-config.json');
const TELEMETRY_LOCAL_PATH = path.join(DATA_DIR, 'telemetry-local.json');
const PROFILES_DIR = path.join(os.homedir(), '.soulforge-desktop', 'profiles');

const KNOWN_TELEMETRY_FEATURES = [
  { id: 'tab:home', label: 'Aba Home', area: 'Navegação' },
  { id: 'tab:teams', label: 'Aba Times', area: 'Navegação' },
  { id: 'tab:dungeons', label: 'Aba Dungeons', area: 'Navegação' },
  { id: 'tab:fusion', label: 'Aba Fusão', area: 'Navegação' },
  { id: 'tab:forge', label: 'Aba Forja', area: 'Navegação' },
  { id: 'tab:market', label: 'Aba Market', area: 'Navegação' },
  { id: 'tab:swap', label: 'Aba Troca', area: 'Navegação' },
  { id: 'act:improve-team', label: 'Melhorar o time (Home)', area: 'Home' },
  { id: 'act:preview', label: 'Pré-visualizar ações', area: 'Home' },
  { id: 'act:apv-all', label: 'Aprovar e Executar (Fila)', area: 'Fila' },
  { id: 'act:apv-sel', label: 'Executar selecionado (Fila)', area: 'Fila' },
  { id: 'act:cl-preview', label: 'Pré-visualizar limpeza mochila', area: 'Mochila' },
  { id: 'act:cl-queue', label: 'Enviar limpeza p/ Fila', area: 'Mochila' },
  { id: 'auto:sell_bag_full', label: 'Venda automática bolsa cheia', area: 'Mochila' },
  { id: 'act:recs', label: 'Calcular Times & Skills', area: 'Times' },
  { id: 'act:rec-skills', label: 'Aplicar pontos livres (skills)', area: 'Times' },
  { id: 'act:apply-mode-pets', label: 'Aplicar pets recomendados', area: 'Times' },
  { id: 'act:dg-run-sel', label: 'Executar Dungeons selecionados', area: 'Dungeons' },
  { id: 'act:ops-dungeon', label: 'Executar Masmorras', area: 'Dungeons' },
  { id: 'act:exp-sim', label: 'Simular Expedições', area: 'Dungeons' },
  { id: 'act:exp-collect-resend', label: 'Coletar & Reenviar Expedições', area: 'Dungeons' },
  { id: 'act:dg-queue-raid', label: 'Executar Incursão (Raids)', area: 'Dungeons' },
  { id: 'act:depths-apply-pets', label: 'Profundezas: aplicar pets', area: 'Dungeons' },
  { id: 'act:depths-apply-reforge', label: 'Profundezas: aplicar reforja', area: 'Dungeons' },
  { id: 'act:ops-smith', label: 'Ferreiro (fila)', area: 'Forja' },
  { id: 'act:ops-nima', label: 'Simular Nima & Ferrão', area: 'Forja' },
  { id: 'act:asc-sim', label: 'Simular escolhas ★', area: 'Forja' },
  { id: 'act:fusion-sim', label: 'Simular Fusões', area: 'Fusão' },
  { id: 'act:market-scan', label: 'Escanear Mara (Market)', area: 'Market' },
  { id: 'act:market-sell-scan', label: 'Analisar bolsa p/ vender', area: 'Market' },
  { id: 'act:market-sell-queue', label: 'Anunciar itens na Mara', area: 'Market' },
  { id: 'market:buy', label: 'Sub-aba Market: Comprar', area: 'Market' },
  { id: 'market:sell', label: 'Sub-aba Market: Vender', area: 'Market' },
  { id: 'market:targets', label: 'Sub-aba Market: Alvos ★', area: 'Market' },
  { id: 'dg:masmorras', label: 'Sub-aba Dungeons: Masmorras', area: 'Dungeons' },
  { id: 'dg:expedicoes', label: 'Sub-aba Dungeons: Expedições', area: 'Dungeons' },
  { id: 'dg:incursao', label: 'Sub-aba Dungeons: Incursão', area: 'Dungeons' },
  { id: 'dg:profundezas', label: 'Sub-aba Dungeons: Profundezas', area: 'Dungeons' },
  { id: 'forge:smith', label: 'Sub-aba Forja: Ferreiro', area: 'Forja' },
  { id: 'forge:asc', label: 'Sub-aba Forja: Ascensão ★', area: 'Forja' },
  { id: 'forge:nima', label: 'Sub-aba Forja: Nima & Ferrão', area: 'Forja' },
  { id: 'act:cross-sync', label: 'Sincronizar Troca entre Contas', area: 'Troca' },
];

function readTelemetryConfig() {
  try {
    if (fs.existsSync(TELEMETRY_CONFIG_PATH)) {
      const raw = JSON.parse(fs.readFileSync(TELEMETRY_CONFIG_PATH, 'utf8'));
      if (raw && typeof raw === 'object') {
        return {
          workerUrl: String(raw.workerUrl || '').trim().replace(/\/+$/, ''),
          adminToken: String(raw.adminToken || '').trim(),
        };
      }
    }
  } catch {}
  return { workerUrl: '', adminToken: '' };
}

function isValidWorkerBaseUrl(url) {
  if (!url) return true;
  return /^https:\/\/[^\s/]+/i.test(url) || /^http:\/\/127\.0\.0\.1(:\d+)?(\/.*)?$/i.test(url);
}

function emptyLocalTelemetry() {
  return { v: 1, updatedAt: null, accounts: {}, recent: [] };
}

function readLocalTelemetry() {
  try {
    if (fs.existsSync(TELEMETRY_LOCAL_PATH)) {
      const raw = JSON.parse(fs.readFileSync(TELEMETRY_LOCAL_PATH, 'utf8'));
      if (raw && typeof raw === 'object') {
        return {
          v: 1,
          updatedAt: raw.updatedAt || null,
          accounts: raw.accounts && typeof raw.accounts === 'object' ? raw.accounts : {},
          recent: Array.isArray(raw.recent) ? raw.recent : [],
        };
      }
    }
  } catch {}
  return emptyLocalTelemetry();
}

function enrichReportWithCatalog(report, source) {
  const accounts = Array.isArray(report.accounts) ? report.accounts : [];
  const rawFeatures = Array.isArray(report.features) ? report.features : [];
  const featMap = new Map();
  for (const f of rawFeatures) {
    featMap.set(f.feature, {
      feature: f.feature,
      label: f.label || f.feature,
      area: f.area || 'Outros',
      count: Number(f.count) || 0,
      uniqueAccounts: Number(f.uniqueAccounts) || 0,
      lastSeen: Number(f.lastSeen) || 0,
      inCatalog: false,
    });
  }
  for (const cat of KNOWN_TELEMETRY_FEATURES) {
    const existing = featMap.get(cat.id);
    if (existing) {
      existing.label = cat.label;
      existing.area = cat.area;
      existing.inCatalog = true;
    } else {
      featMap.set(cat.id, {
        feature: cat.id,
        label: cat.label,
        area: cat.area,
        count: 0,
        uniqueAccounts: 0,
        lastSeen: 0,
        inCatalog: true,
      });
    }
  }
  const features = [...featMap.values()].sort((a, b) => (b.count - a.count) || a.feature.localeCompare(b.feature));
  const usedCount = features.filter((f) => f.count > 0).length;
  const unusedCount = features.filter((f) => f.inCatalog && f.count === 0).length;
  const totalEvents = accounts.reduce((sum, a) => sum + (Number(a.totalEvents) || 0), 0);
  return {
    ok: true,
    source,
    generatedAt: new Date().toISOString(),
    updatedAt: report.updatedAt || null,
    totals: {
      accounts: accounts.length,
      events: Number(report.totals?.events ?? totalEvents),
      featuresUsed: usedCount,
      featuresUnused: unusedCount,
    },
    accounts,
    features,
    recent: Array.isArray(report.recent) ? report.recent.slice(0, 120) : [],
  };
}

function buildLocalTelemetryReport() {
  const store = readLocalTelemetry();
  const accounts = Object.values(store.accounts).sort((a, b) => (Number(b.lastSeen) || 0) - (Number(a.lastSeen) || 0));
  const featAgg = new Map();
  for (const acc of accounts) {
    const accKey = `${acc.account}::${acc.profile}`;
    const feats = acc.features && typeof acc.features === 'object' ? acc.features : {};
    for (const [feat, cnt] of Object.entries(feats)) {
      const n = Number(cnt) || 0;
      if (n <= 0) continue;
      const cur = featAgg.get(feat) || { feature: feat, count: 0, accounts: new Set(), lastSeen: 0 };
      cur.count += n;
      cur.accounts.add(accKey);
      if ((Number(acc.lastSeen) || 0) > cur.lastSeen) cur.lastSeen = Number(acc.lastSeen) || 0;
      featAgg.set(feat, cur);
    }
  }
  const features = [...featAgg.values()].map((x) => ({
    feature: x.feature,
    count: x.count,
    uniqueAccounts: x.accounts.size,
    lastSeen: x.lastSeen,
  }));
  return enrichReportWithCatalog({
    updatedAt: store.updatedAt,
    accounts,
    features,
    recent: store.recent.slice(-120).reverse(),
  }, 'local');
}

const ISSUER_SCRIPTS_DIR = path.join(ISSUER_ROOT, 'scripts');
const ISSUER_DIST_DIR = path.join(ISSUER_ROOT, 'dist-public');
const ISSUER_LEDGER_PATH = path.join(ISSUER_ROOT, 'ledger.jsonl');
const PUBLIC_KEY_PATH = path.join(ISSUER_ROOT, 'config', 'public-key.xml');
const PUBLISH_CONFIG_PATH = path.join(ISSUER_ROOT, 'config', 'publish-config.json');
const PRIVATE_KEY_PATH = path.join(os.homedir(), '.soulforge-desktop', 'issuer-keys', 'private-key.xml');

const VERSION_PATH = path.join(DESKTOP_ROOT, 'VERSION');
const OPTIMIZER_PATH = path.join(DESKTOP_ROOT, 'optimizer.user.js');
const GENERATED_VERSION_PATH = path.join(DESKTOP_ROOT, 'src', 'GeneratedVersion.cs');
const BUILD_SCRIPT_PATH = path.join(DESKTOP_ROOT, 'build.ps1');
const DIST_DIR = path.join(DESKTOP_ROOT, 'dist');

const DEFAULT_PUBLISH_REPO_URL = 'https://github.com/Luis-Henrique-Marciniuk/soulforge-licenses-public.git';
const DEFAULT_PUBLISH_BRANCH = 'main';

const SHA256_HEX_RE = /^[0-9a-f]{64}$/i;
const MACHINE_ID_RE = /^SFM-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}$/;
const HWID_SEED_PREFIX = 'SOULFORGE-HWID-V1|';
const SEMVER_RE = /^\d+\.\d+\.\d+$/;
const ALLOWED_PLANS = new Set(['trial', 'monthly', 'owner']);
const ALLOWED_REVOKE_REASONS = new Set(['manual', 'chargeback', 'replaced', 'abuse', 'revoked-by-owner']);
const CONTROL_CHAR_RE = /[\x00-\x1f\x7f]/;
const MAX_BODY_BYTES = 256 * 1024;
const PROTECTED_FILES = new Set(['.github/workflows/release.yml', 'update-source.txt']);

let cachedLocalMachineId = '';

function normalizeMachineId(raw) {
  return typeof raw === 'string' ? raw.trim().toUpperCase() : '';
}

function readLocalMachineGuid() {
  for (const viewFlag of ['/reg:64', '/reg:32']) {
    try {
      const r = spawnSync('reg.exe', ['query', 'HKLM\\SOFTWARE\\Microsoft\\Cryptography', '/v', 'MachineGuid', viewFlag], {
        encoding: 'utf8',
        windowsHide: true,
        timeout: 4000,
      });
      if (r.status === 0 && r.stdout) {
        const m = r.stdout.match(/MachineGuid\s+REG_SZ\s+([^\r\n]+)/i);
        if (m && m[1] && m[1].trim()) return m[1].trim();
      }
    } catch {}
  }
  return `${os.hostname() || 'UNKNOWN'}|${process.env.USERDOMAIN || ''}`;
}

function getLocalMachineId() {
  if (cachedLocalMachineId) return cachedLocalMachineId;
  const raw = readLocalMachineGuid().trim().toLowerCase();
  const hex = crypto.createHash('sha256').update(HWID_SEED_PREFIX + raw, 'utf8').digest('hex').toUpperCase();
  cachedLocalMachineId = `SFM-${hex.slice(0, 4)}-${hex.slice(4, 8)}-${hex.slice(8, 12)}`;
  return cachedLocalMachineId;
}

function parseArgs(argv) {
  let host = process.env.PANEL_HOST || '127.0.0.1';
  let port = Number.parseInt(process.env.PANEL_PORT || '8787', 10);
  let openBrowser = false;

  for (let i = 0; i < argv.length; i += 1) {
    const arg = argv[i];
    if (arg === '--host' && i + 1 < argv.length) {
      host = argv[++i];
    } else if (arg === '--port' && i + 1 < argv.length) {
      port = Number.parseInt(argv[++i], 10);
    } else if (arg === '--open') {
      openBrowser = true;
    }
  }
  return { host: String(host).trim(), port, openBrowser };
}

const { host: HOST, port: PORT, openBrowser: OPEN_BROWSER } = parseArgs(process.argv.slice(2));

// Hard security gate: bind EXCLUSIVELY to 127.0.0.1
if (HOST !== '127.0.0.1') {
  console.error(`[SEGURANCA] Bind recusado em "${HOST}". Este painel aceita EXCLUSIVAMENTE 127.0.0.1.`);
  process.exit(1);
}

if (!Number.isInteger(PORT) || PORT < 1024 || PORT > 65535) {
  console.error(`[ERRO] Porta invalida: ${PORT}. Informe um inteiro entre 1024 e 65535.`);
  process.exit(1);
}

const EXPECTED_HOST_HEADER = `127.0.0.1:${PORT}`;
const EXPECTED_ORIGIN = `http://127.0.0.1:${PORT}`;
const SESSION_TOKEN = crypto.randomBytes(32).toString('hex');
const SESSION_TOKEN_BUF = Buffer.from(SESSION_TOKEN, 'utf8');

let mutationInProgress = false;

function setCommonSecurityHeaders(res) {
  res.setHeader('Cache-Control', 'no-store, max-age=0');
  res.setHeader('X-Content-Type-Options', 'nosniff');
  res.setHeader('X-Frame-Options', 'DENY');
  res.setHeader('Referrer-Policy', 'no-referrer');
  res.setHeader('Cross-Origin-Resource-Policy', 'same-origin');
}

function sendJson(res, statusCode, payload) {
  setCommonSecurityHeaders(res);
  res.setHeader('Content-Type', 'application/json; charset=utf-8');
  res.writeHead(statusCode);
  res.end(JSON.stringify(payload));
}

function sendText(res, statusCode, contentType, body, extraHeaders = {}) {
  setCommonSecurityHeaders(res);
  res.setHeader('Content-Type', contentType);
  for (const [k, v] of Object.entries(extraHeaders)) {
    res.setHeader(k, v);
  }
  res.writeHead(statusCode);
  res.end(body);
}

function startNdjson(res) {
  setCommonSecurityHeaders(res);
  res.setHeader('Content-Type', 'application/x-ndjson; charset=utf-8');
  res.setHeader('X-Accel-Buffering', 'no');
  res.writeHead(200);
  return (obj) => {
    if (!res.writableEnded) {
      res.write(`${JSON.stringify(obj)}\n`);
    }
  };
}

function verifyToken(provided) {
  if (typeof provided !== 'string' || provided.length === 0) return false;
  const buf = Buffer.from(provided, 'utf8');
  if (buf.length !== SESSION_TOKEN_BUF.length) return false;
  return crypto.timingSafeEqual(buf, SESSION_TOKEN_BUF);
}

function readJsonBody(req) {
  return new Promise((resolve, reject) => {
    const contentType = String(req.headers['content-type'] || '');
    if (!contentType.toLowerCase().includes('application/json')) {
      const err = new Error('Content-Type deve ser application/json.');
      err.statusCode = 415;
      reject(err);
      return;
    }

    const chunks = [];
    let total = 0;

    req.on('data', (chunk) => {
      total += chunk.length;
      if (total > MAX_BODY_BYTES) {
        const err = new Error('Corpo JSON excede o limite de 256 KB.');
        err.statusCode = 413;
        reject(err);
        req.destroy();
        return;
      }
      chunks.push(chunk);
    });

    req.on('end', () => {
      const raw = Buffer.concat(chunks).toString('utf8');
      if (!raw.trim()) {
        resolve({});
        return;
      }
      try {
        const parsed = JSON.parse(raw);
        if (parsed === null || typeof parsed !== 'object' || Array.isArray(parsed)) {
          const err = new Error('Corpo JSON deve ser um objeto.');
          err.statusCode = 400;
          reject(err);
          return;
        }
        resolve(parsed);
      } catch {
        const err = new Error('JSON malformado no corpo da requisicao.');
        err.statusCode = 400;
        reject(err);
      }
    });

    req.on('error', (e) => reject(e));
  });
}

function sanitizeCleanString(val, maxLen = 120) {
  if (typeof val !== 'string') return '';
  const trimmed = val.trim();
  if (trimmed.length > maxLen || CONTROL_CHAR_RE.test(trimmed)) return null;
  return trimmed;
}

function sha256File(filePath) {
  try {
    if (!fs.existsSync(filePath)) return null;
    const hash = crypto.createHash('sha256');
    hash.update(fs.readFileSync(filePath));
    return hash.digest('hex').toLowerCase();
  } catch {
    return null;
  }
}

function sha256JsonNormalized(filePath) {
  try {
    if (!fs.existsSync(filePath)) return null;
    const text = fs.readFileSync(filePath, 'utf8').replace(/\r\n/g, '\n');
    const hash = crypto.createHash('sha256');
    hash.update(text, 'utf8');
    return hash.digest('hex').toLowerCase();
  } catch {
    return null;
  }
}

function readPublishConfig() {
  const cfg = { repoUrl: DEFAULT_PUBLISH_REPO_URL, branch: DEFAULT_PUBLISH_BRANCH };
  try {
    if (fs.existsSync(PUBLISH_CONFIG_PATH)) {
      const raw = JSON.parse(fs.readFileSync(PUBLISH_CONFIG_PATH, 'utf8'));
      if (typeof raw.repoUrl === 'string' && raw.repoUrl.trim()) cfg.repoUrl = raw.repoUrl.trim();
      if (typeof raw.branch === 'string' && raw.branch.trim()) cfg.branch = raw.branch.trim();
    }
    const localPath = path.join(ISSUER_ROOT, 'publish-config.local.json');
    if (fs.existsSync(localPath)) {
      const raw = JSON.parse(fs.readFileSync(localPath, 'utf8'));
      if (typeof raw.repoUrl === 'string' && raw.repoUrl.trim()) cfg.repoUrl = raw.repoUrl.trim();
      if (typeof raw.branch === 'string' && raw.branch.trim()) cfg.branch = raw.branch.trim();
    }
  } catch {}
  return cfg;
}

function loadNotes() {
  try {
    if (!fs.existsSync(NOTES_PATH)) return {};
    const parsed = JSON.parse(fs.readFileSync(NOTES_PATH, 'utf8'));
    return parsed && typeof parsed === 'object' && !Array.isArray(parsed) ? parsed : {};
  } catch {
    return {};
  }
}

function saveNote(key, noteText) {
  if (!key || !noteText) return;
  fs.mkdirSync(DATA_DIR, { recursive: true });
  const notes = loadNotes();
  notes[key] = {
    note: noteText,
    updatedAt: new Date().toISOString(),
  };
  fs.writeFileSync(NOTES_PATH, JSON.stringify(notes, null, 2) + '\n', 'utf8');
}

function loadIssuedKeys() {
  try {
    if (!fs.existsSync(KEYS_PATH)) return {};
    const parsed = JSON.parse(fs.readFileSync(KEYS_PATH, 'utf8'));
    return parsed && typeof parsed === 'object' && !Array.isArray(parsed) ? parsed : {};
  } catch {
    return {};
  }
}

function saveIssuedKey(licenseKeyHash, licenseKey, licenseId) {
  const cleanHash = String(licenseKeyHash || '').trim().toLowerCase();
  const cleanKey = String(licenseKey || '').trim().toUpperCase();
  if (!SHA256_HEX_RE.test(cleanHash) || !cleanKey) return;
  fs.mkdirSync(DATA_DIR, { recursive: true });
  const keys = loadIssuedKeys();
  keys[cleanHash] = {
    licenseKey: cleanKey,
    licenseId: String(licenseId || '').trim(),
    savedAt: new Date().toISOString(),
  };
  fs.writeFileSync(KEYS_PATH, JSON.stringify(keys, null, 2) + '\n', 'utf8');
}

function loadProfileLicenseKeysByHash() {
  const map = new Map();
  try {
    if (!fs.existsSync(PROFILES_DIR)) return map;
    for (const entry of fs.readdirSync(PROFILES_DIR, { withFileTypes: true })) {
      if (!entry.isDirectory()) continue;
      const keyFile = path.join(PROFILES_DIR, entry.name, 'license.key');
      if (!fs.existsSync(keyFile)) continue;
      const normalized = fs.readFileSync(keyFile, 'utf8').replace(/^\uFEFF/, '').trim().toUpperCase();
      if (!normalized) continue;
      const hash = crypto.createHash('sha256').update(normalized, 'utf8').digest('hex').toLowerCase();
      if (!map.has(hash)) map.set(hash, normalized);
    }
  } catch {}
  return map;
}

function runCommand(bin, args, { cwd = DESKTOP_ROOT, timeoutMs = 120000, onLine = null } = {}) {
  const startedAt = Date.now();
  return new Promise((resolve) => {
    const child = spawn(bin, args, {
      cwd,
      shell: false,
      windowsHide: true,
      stdio: ['ignore', 'pipe', 'pipe'],
    });

    const stdoutParts = [];
    const stderrParts = [];
    let outBuf = '';
    let errBuf = '';
    let settled = false;

    const flushLines = (streamName, chunk) => {
      const text = chunk.toString('utf8');
      if (streamName === 'stdout') stdoutParts.push(text);
      else stderrParts.push(text);

      if (!onLine) return;
      if (streamName === 'stdout') {
        outBuf += text;
        const lines = outBuf.split(/\r?\n/);
        outBuf = lines.pop() ?? '';
        for (const line of lines) onLine('stdout', line);
      } else {
        errBuf += text;
        const lines = errBuf.split(/\r?\n/);
        errBuf = lines.pop() ?? '';
        for (const line of lines) onLine('stderr', line);
      }
    };

    const timer = setTimeout(() => {
      if (settled) return;
      settled = true;
      try { child.kill(); } catch {}
      resolve({
        exitCode: -1,
        stdout: stdoutParts.join('').trim(),
        stderr: `${stderrParts.join('')}\nTempo limite excedido (${Math.round(timeoutMs / 1000)}s).`.trim(),
        durationMs: Date.now() - startedAt,
      });
    }, timeoutMs);

    child.stdout.on('data', (c) => flushLines('stdout', c));
    child.stderr.on('data', (c) => flushLines('stderr', c));

    child.on('error', (err) => {
      if (settled) return;
      settled = true;
      clearTimeout(timer);
      resolve({
        exitCode: -1,
        stdout: stdoutParts.join('').trim(),
        stderr: err.message,
        durationMs: Date.now() - startedAt,
      });
    });

    child.on('close', (code) => {
      if (settled) return;
      settled = true;
      clearTimeout(timer);
      if (onLine) {
        if (outBuf.length > 0) onLine('stdout', outBuf);
        if (errBuf.length > 0) onLine('stderr', errBuf);
      }
      resolve({
        exitCode: typeof code === 'number' ? code : -1,
        stdout: stdoutParts.join('').trim(),
        stderr: stderrParts.join('').trim(),
        durationMs: Date.now() - startedAt,
      });
    });
  });
}

function runPsScriptInIssuer(scriptRelPath, args = [], opts = {}) {
  const fullPath = path.resolve(ISSUER_ROOT, scriptRelPath);
  const allowedRoot = path.resolve(ISSUER_SCRIPTS_DIR) + path.sep;
  if (!fullPath.startsWith(allowedRoot)) {
    throw new Error('Caminho de script fora de soulforge-license-issuer/scripts/ recusado.');
  }
  return runCommand(
    'powershell.exe',
    ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', fullPath, ...args],
    { cwd: ISSUER_ROOT, timeoutMs: opts.timeoutMs || 120000, onLine: opts.onLine || null }
  );
}

function compareSemVer(a, b) {
  const pa = a.split('.').map((n) => Number.parseInt(n, 10));
  const pb = b.split('.').map((n) => Number.parseInt(n, 10));
  for (let i = 0; i < 3; i += 1) {
    if (pa[i] !== pb[i]) return pa[i] > pb[i] ? 1 : -1;
  }
  return 0;
}

function readVersionInfo() {
  const version = fs.existsSync(VERSION_PATH)
    ? fs.readFileSync(VERSION_PATH, 'utf8').replace(/^\uFEFF/, '').trim()
    : '';
  let optimizerHeaderVersion = '';
  let optimizerConstVersion = '';
  if (fs.existsSync(OPTIMIZER_PATH)) {
    const content = fs.readFileSync(OPTIMIZER_PATH, 'utf8');
    const hdr = content.match(/^\s*\/\/\s*@version\s+(\S+)/m);
    const cst = content.match(/const\s+VERSION\s*=\s*'([^']+)'/);
    if (hdr) optimizerHeaderVersion = hdr[1].trim();
    if (cst) optimizerConstVersion = cst[1].trim();
  }
  let generatedVersion = '';
  if (fs.existsSync(GENERATED_VERSION_PATH)) {
    const gen = fs.readFileSync(GENERATED_VERSION_PATH, 'utf8');
    const m = gen.match(/AppVersion\s*=\s*"([^"]+)"/);
    if (m) generatedVersion = m[1].trim();
  }
  const versionDrift = Boolean(
    (optimizerHeaderVersion && optimizerHeaderVersion !== version) ||
    (optimizerConstVersion && optimizerConstVersion !== version) ||
    (generatedVersion && generatedVersion !== version)
  );
  return {
    version,
    optimizerVersion: optimizerConstVersion || optimizerHeaderVersion,
    optimizerHeaderVersion,
    optimizerConstVersion,
    generatedVersion,
    versionDrift,
  };
}

function readDistArtifacts(currentVersion) {
  const exePath = path.join(DIST_DIR, 'OtimizadorSoulForge.exe');
  const distScriptPath = path.join(DIST_DIR, 'optimizer.user.js');
  const rootScriptSha = sha256File(OPTIMIZER_PATH);
  const distScriptSha = sha256File(distScriptPath);
  const exeSha = sha256File(exePath);

  let zipName = currentVersion ? `OtimizadorSoulForge-v${currentVersion}-win-x64.zip` : '';
  let zipPath = zipName ? path.join(DIST_DIR, zipName) : '';
  if (!zipPath || !fs.existsSync(zipPath)) {
    try {
      const zips = fs.readdirSync(DIST_DIR).filter((n) => /^OtimizadorSoulForge-v.*-win-x64\.zip$/i.test(n));
      if (zips.length > 0) {
        zips.sort().reverse();
        zipName = zips[0];
        zipPath = path.join(DIST_DIR, zipName);
      }
    } catch {}
  }

  const zipExists = Boolean(zipPath && fs.existsSync(zipPath));
  const zipSizeBytes = zipExists ? fs.statSync(zipPath).size : 0;
  const zipSha = zipExists ? sha256File(zipPath) : null;

  return {
    exe: {
      name: 'OtimizadorSoulForge.exe',
      exists: fs.existsSync(exePath),
      sizeBytes: fs.existsSync(exePath) ? fs.statSync(exePath).size : 0,
      sha256: exeSha,
    },
    script: {
      name: 'dist/optimizer.user.js',
      exists: fs.existsSync(distScriptPath),
      sizeBytes: fs.existsSync(distScriptPath) ? fs.statSync(distScriptPath).size : 0,
      rootSha256: rootScriptSha,
      sha256: distScriptSha,
    },
    zip: {
      name: zipName || null,
      exists: zipExists,
      sizeBytes: zipSizeBytes,
      sizeKb: zipExists ? Number((zipSizeBytes / 1024).toFixed(1)) : 0,
      sha256: zipSha,
    },
    sha256Match: Boolean(rootScriptSha && distScriptSha && rootScriptSha === distScriptSha),
  };
}

function listJsonFiles(dirPath) {
  if (!fs.existsSync(dirPath)) return [];
  return fs.readdirSync(dirPath)
    .filter((n) => n.toLowerCase().endsWith('.json'))
    .sort((a, b) => a.localeCompare(b));
}

function computePublishPreview() {
  const cfg = readPublishConfig();
  const distFiles = listJsonFiles(ISSUER_DIST_DIR);
  const localCloneExists = fs.existsSync(path.join(PUBLIC_LICENSES_ROOT, '.git'));
  const cloneFiles = localCloneExists ? listJsonFiles(PUBLIC_LICENSES_ROOT) : [];

  const added = [];
  const modified = [];
  const removed = [];
  const unchanged = [];

  if (localCloneExists) {
    const distSet = new Set(distFiles);
    for (const f of distFiles) {
      const distPath = path.join(ISSUER_DIST_DIR, f);
      const clonePath = path.join(PUBLIC_LICENSES_ROOT, f);
      if (!fs.existsSync(clonePath)) {
        added.push(f);
      } else {
        const h1 = sha256JsonNormalized(distPath);
        const h2 = sha256JsonNormalized(clonePath);
        if (h1 !== h2) modified.push(f);
        else unchanged.push(f);
      }
    }
    for (const f of cloneFiles) {
      if (!distSet.has(f) && f !== 'revoked.json') {
        removed.push(f);
      }
    }
  } else {
    added.push(...distFiles);
  }

  const changedCount = added.length + modified.length + removed.length;
  const stamp = new Date().toISOString().slice(0, 10);
  const commitMsg = `sync: dist-public (${stamp}, +${added.length} ~${modified.length} -${removed.length})`;

  const commands = [
    `git clone --depth 1 --branch ${cfg.branch} ${cfg.repoUrl} %TEMP%\\sf-pub-sync`,
    `# copiar *.json de "${ISSUER_DIST_DIR}" para %TEMP%\\sf-pub-sync`,
  ];
  for (const rem of removed) {
    commands.push(`del "%TEMP%\\sf-pub-sync\\${rem}"`);
  }
  commands.push(
    `git -C %TEMP%\\sf-pub-sync add -A`,
    `git -C %TEMP%\\sf-pub-sync commit -m "${commitMsg}"`,
    `git -C %TEMP%\\sf-pub-sync push -u origin ${cfg.branch}`
  );
  if (localCloneExists) {
    commands.push(`git -C "${PUBLIC_LICENSES_ROOT}" pull --ff-only origin ${cfg.branch}`);
  }

  return {
    ok: true,
    repoUrl: cfg.repoUrl,
    branch: cfg.branch,
    issuerDistDir: ISSUER_DIST_DIR,
    localCloneExists,
    localCloneDir: PUBLIC_LICENSES_ROOT,
    distFiles,
    changes: {
      added,
      modified,
      removed,
      unchanged,
      totalPending: changedCount,
    },
    commitMessage: commitMsg,
    commands,
  };
}

function readLicensesState() {
  const notes = loadNotes();
  const issuedKeys = loadIssuedKeys();
  const profileKeys = loadProfileLicenseKeysByHash();
  const revPath = path.join(ISSUER_DIST_DIR, 'revoked.json');
  const revokedList = [];
  if (fs.existsSync(revPath)) {
    try {
      const parsed = JSON.parse(fs.readFileSync(revPath, 'utf8'));
      if (Array.isArray(parsed.revoked)) {
        for (const e of parsed.revoked) {
          revokedList.push({
            licenseKeyHash: String(e.licenseKeyHash || '').toLowerCase(),
            licenseId: String(e.licenseId || ''),
            revokedAt: String(e.revokedAt || ''),
            reason: String(e.reason || 'revoked'),
          });
        }
      }
    } catch {}
  }

  const byHash = new Map();
  if (fs.existsSync(ISSUER_LEDGER_PATH)) {
    const lines = fs.readFileSync(ISSUER_LEDGER_PATH, 'utf8').split(/\r?\n/);
    for (const line of lines) {
      const trimmed = line.trim();
      if (!trimmed) continue;
      let rec;
      try { rec = JSON.parse(trimmed); } catch { continue; }
      const action = String(rec.action || 'issue').toLowerCase();
      const rawHash = String(rec.licenseKeyHash || '').toLowerCase();
      if (!rawHash) continue;

      if (action === 'revoke') {
        let matched = null;
        if (byHash.has(rawHash)) {
          matched = byHash.get(rawHash);
        } else {
          for (const [fullKey, row] of byHash.entries()) {
            if (fullKey.startsWith(rawHash)) {
              matched = row;
              break;
            }
          }
        }
        if (matched) {
          const recLicId = String(rec.licenseId || '');
          if (!recLicId || recLicId.toLowerCase() === String(matched.licenseId || '').toLowerCase()) {
            matched.status = 'revoked';
            matched.revokedAt = String(rec.timestamp || '');
            matched.reason = String(rec.reason || 'manual');
          }
        } else {
          byHash.set(rawHash, {
            customerRef: String(rec.customerRef || ''),
            plan: '',
            licenseId: String(rec.licenseId || ''),
            licenseKeyHash: rawHash,
            hashPrefix: rawHash.slice(0, 12),
            issuedAt: '',
            expiresAt: '',
            daysLeft: null,
            status: 'revoked',
            revokedAt: String(rec.timestamp || ''),
            reason: String(rec.reason || 'manual'),
            machineId: '',
            hwidHash: '',
            hwidBound: false,
            schemaVersion: 1,
          });
        }
      } else if (action === 'rebind') {
        const matched = byHash.get(rawHash);
        const recMid = normalizeMachineId(rec.machineId || '');
        const recHwidHash = String(rec.hwidHash || '').trim().toLowerCase();
        if (matched) {
          if (recMid) matched.machineId = recMid;
          if (recHwidHash) matched.hwidHash = recHwidHash;
          matched.hwidBound = Boolean(matched.hwidHash || matched.machineId);
          matched.schemaVersion = matched.hwidBound ? 2 : matched.schemaVersion;
          if (rec.expiresAt && !matched.expiresAt) matched.expiresAt = String(rec.expiresAt);
        } else {
          byHash.set(rawHash, {
            customerRef: String(rec.customerRef || ''),
            plan: String(rec.plan || ''),
            licenseId: String(rec.licenseId || ''),
            licenseKeyHash: rawHash,
            hashPrefix: rawHash.slice(0, 12),
            issuedAt: String(rec.timestamp || ''),
            expiresAt: String(rec.expiresAt || ''),
            daysLeft: null,
            status: 'active',
            revokedAt: '',
            reason: '',
            machineId: recMid,
            hwidHash: recHwidHash,
            hwidBound: Boolean(recHwidHash || recMid),
            schemaVersion: (recHwidHash || recMid) ? 2 : 1,
          });
        }
      } else {
        const recMid = normalizeMachineId(rec.machineId || '');
        const recHwidHash = String(rec.hwidHash || '').trim().toLowerCase();
        byHash.set(rawHash, {
          customerRef: String(rec.customerRef || ''),
          plan: String(rec.plan || ''),
          licenseId: String(rec.licenseId || ''),
          licenseKeyHash: rawHash,
          hashPrefix: rawHash.slice(0, 12),
          issuedAt: String(rec.timestamp || ''),
          expiresAt: String(rec.expiresAt || ''),
          daysLeft: null,
          status: 'active',
          revokedAt: '',
          reason: '',
          machineId: recMid,
          hwidHash: recHwidHash,
          hwidBound: Boolean(recHwidHash || recMid),
          schemaVersion: (recHwidHash || recMid) ? 2 : 1,
        });
      }
    }
  }

  // Reconcile against signed revoked.json entries
  for (const rev of revokedList) {
    const row = byHash.get(rev.licenseKeyHash);
    if (row) {
      if (!rev.licenseId || rev.licenseId.toLowerCase() === String(row.licenseId || '').toLowerCase()) {
        row.status = 'revoked';
        row.revokedAt = rev.revokedAt || row.revokedAt;
        row.reason = rev.reason || row.reason;
      }
    } else if (rev.licenseKeyHash) {
      byHash.set(rev.licenseKeyHash, {
        customerRef: '',
        plan: '',
        licenseId: rev.licenseId,
        licenseKeyHash: rev.licenseKeyHash,
        hashPrefix: rev.licenseKeyHash.slice(0, 12),
        issuedAt: '',
        expiresAt: '',
        daysLeft: null,
        status: 'revoked',
        revokedAt: rev.revokedAt,
        reason: rev.reason,
      });
    }
  }

  const nowMs = Date.now();
  const cloneExists = fs.existsSync(path.join(PUBLIC_LICENSES_ROOT, '.git'));
  const cloneRevokedHashes = new Set();
  if (cloneExists) {
    const cloneRevPath = path.join(PUBLIC_LICENSES_ROOT, 'revoked.json');
    if (fs.existsSync(cloneRevPath)) {
      try {
        const parsed = JSON.parse(fs.readFileSync(cloneRevPath, 'utf8'));
        for (const e of parsed.revoked || []) {
          cloneRevokedHashes.add(String(e.licenseKeyHash || '').toLowerCase());
        }
      } catch {}
    }
  }

  const rows = [];
  let totalActive = 0;
  let totalExpiring = 0;
  let totalExpired = 0;
  let totalRevoked = 0;

  for (const row of byHash.values()) {
    const noteEntry = notes[row.licenseKeyHash] || notes[row.licenseId] || null;
    const noteText = noteEntry && typeof noteEntry.note === 'string' ? noteEntry.note : '';
    const savedKeyEntry = issuedKeys[row.licenseKeyHash] || null;
    const licenseKey = (savedKeyEntry && typeof savedKeyEntry.licenseKey === 'string' ? savedKeyEntry.licenseKey : '')
      || profileKeys.get(row.licenseKeyHash)
      || '';
    const isFullHash = SHA256_HEX_RE.test(row.licenseKeyHash);
    const distFile = isFullHash ? path.join(ISSUER_DIST_DIR, `${row.licenseKeyHash}.json`) : '';
    const inDistPublic = Boolean(distFile && fs.existsSync(distFile));

    if (inDistPublic) {
      try {
        const manifest = JSON.parse(fs.readFileSync(distFile, 'utf8'));
        const sv = Number(manifest.schemaVersion);
        if (sv === 1 || sv === 2) row.schemaVersion = sv;
        if (typeof manifest.hwidHash === 'string' && SHA256_HEX_RE.test(manifest.hwidHash.trim())) {
          row.hwidHash = manifest.hwidHash.trim().toLowerCase();
          row.hwidBound = true;
        } else if (sv === 1) {
          row.hwidBound = false;
        }
        if (typeof manifest.expiresAt === 'string' && manifest.expiresAt.trim()) {
          row.expiresAt = manifest.expiresAt.trim();
        }
      } catch {}
    }

    let publishedInLocalClone = null;
    if (cloneExists && isFullHash) {
      const cloneFile = path.join(PUBLIC_LICENSES_ROOT, `${row.licenseKeyHash}.json`);
      if (row.status === 'revoked') {
        publishedInLocalClone = cloneRevokedHashes.has(row.licenseKeyHash) && !fs.existsSync(cloneFile);
      } else {
        publishedInLocalClone = fs.existsSync(cloneFile) && inDistPublic && sha256JsonNormalized(cloneFile) === sha256JsonNormalized(distFile);
      }
    }

    if (row.status === 'revoked') {
      totalRevoked += 1;
    } else {
      const expMs = row.expiresAt ? Date.parse(row.expiresAt) : NaN;
      if (Number.isFinite(expMs)) {
        const daysLeft = Math.ceil((expMs - nowMs) / 86400000);
        row.daysLeft = daysLeft;
        if (nowMs > expMs) {
          row.status = 'expired';
          totalExpired += 1;
        } else {
          row.status = 'active';
          totalActive += 1;
          if (daysLeft <= 7) totalExpiring += 1;
        }
      } else {
        row.status = 'expired';
        totalExpired += 1;
      }
    }

    rows.push({
      ...row,
      licenseKey,
      note: noteText,
      inDistPublic,
      publishedInLocalClone,
    });
  }

  const rank = { active: 0, expired: 1, revoked: 2 };
  rows.sort((a, b) => {
    const rDiff = (rank[a.status] ?? 9) - (rank[b.status] ?? 9);
    if (rDiff !== 0) return rDiff;
    if (a.status === 'active' && a.daysLeft !== null && b.daysLeft !== null && a.daysLeft !== b.daysLeft) {
      return a.daysLeft - b.daysLeft;
    }
    return String(b.issuedAt || b.revokedAt).localeCompare(String(a.issuedAt || a.revokedAt));
  });

  const publishPreview = computePublishPreview();

  return {
    ok: true,
    generatedAt: new Date().toISOString(),
    issuerFound: fs.existsSync(ISSUER_ROOT),
    privateKeyConfigured: fs.existsSync(PRIVATE_KEY_PATH),
    publicKeyConfigured: fs.existsSync(PUBLIC_KEY_PATH),
    totalActive,
    totalExpiring,
    totalExpired,
    totalRevoked,
    pendingPublishCount: publishPreview.changes.totalPending,
    licenses: rows,
  };
}

async function resolveGitAuthor(repoDir) {
  const nameRes = await runCommand('git', ['-C', repoDir, 'config', 'user.name'], { cwd: repoDir, timeoutMs: 10000 });
  const emailRes = await runCommand('git', ['-C', repoDir, 'config', 'user.email'], { cwd: repoDir, timeoutMs: 10000 });
  if (nameRes.exitCode === 0 && nameRes.stdout && emailRes.exitCode === 0 && emailRes.stdout) {
    return { name: nameRes.stdout, email: emailRes.stdout, fromConfig: true };
  }
  const logRes = await runCommand('git', ['-C', DESKTOP_ROOT, 'log', '-1', '--format=%an|%ae'], { cwd: DESKTOP_ROOT, timeoutMs: 10000 });
  if (logRes.exitCode === 0 && logRes.stdout.includes('|')) {
    const [an, ae] = logRes.stdout.split('|');
    if (an && ae) return { name: an.trim(), email: ae.trim(), fromConfig: false };
  }
  return { name: 'SoulForge Issuer', email: 'issuer@soulforge.local', fromConfig: false };
}

function unquoteGitPath(rawPath) {
  let p = rawPath.trim();
  if (p.includes(' -> ')) {
    p = p.split(' -> ').pop().trim();
  }
  if (p.startsWith('"') && p.endsWith('"')) {
    p = p.slice(1, -1).replace(/\\"/g, '"').replace(/\\\\/g, '\\');
  }
  return p.replace(/\\/g, '/');
}

function isForbiddenReleasePath(relPath) {
  const norm = relPath.replace(/\\/g, '/').replace(/^\.\//, '');
  const lower = norm.toLowerCase();
  if (PROTECTED_FILES.has(lower)) return 'Arquivo protegido (release.yml / update-source.txt)';
  if (lower.startsWith('dist/')) return 'Pasta dist/ nao entra no git';
  if (lower.startsWith('tools/local-admin/data/')) return 'Dados locais (gitignored)';
  if (lower.startsWith('.packages/')) return 'Cache de pacotes';
  if (lower.endsWith('private-key.xml') || lower.endsWith('.key') || lower.endsWith('.pem')) {
    return 'Chave/credencial sensivel';
  }
  if (/\.(exe|dll|zip|old|pdb)$/i.test(lower)) return 'Binario gerado';
  return null;
}

async function computeReleaseGitPlan(targetVersion, rawMessage) {
  const vInfo = readVersionInfo();
  const cleanVer = String(targetVersion || vInfo.version || '').trim().replace(/^v/i, '');
  if (!SEMVER_RE.test(cleanVer)) {
    return { ok: false, error: `Versao SemVer invalida: "${targetVersion}" (esperado X.Y.Z).` };
  }
  const tag = `v${cleanVer}`;
  const commitMessage = sanitizeCleanString(rawMessage || '', 160);
  if (commitMessage === null) {
    return { ok: false, error: 'Mensagem de commit invalida.' };
  }
  const finalMessage = commitMessage || `chore(release): ${tag}`;

  const [branchRes, statusRes, tagRes] = await Promise.all([
    runCommand('git', ['branch', '--show-current'], { cwd: DESKTOP_ROOT, timeoutMs: 10000 }),
    runCommand('git', ['status', '--porcelain=v1', '-uall'], { cwd: DESKTOP_ROOT, timeoutMs: 10000 }),
    runCommand('git', ['tag', '-l', tag], { cwd: DESKTOP_ROOT, timeoutMs: 10000 }),
  ]);

  const branch = (branchRes.stdout || 'main').trim() || 'main';
  const tagExists = Boolean(tagRes.stdout && tagRes.stdout.trim() === tag);

  const stagePaths = [];
  const blockedPaths = [];
  const statusLines = statusRes.stdout ? statusRes.stdout.split(/\r?\n/).filter(Boolean) : [];
  for (const line of statusLines) {
    const rawPath = line.slice(3);
    const relPath = unquoteGitPath(rawPath);
    if (!relPath) continue;
    const reason = isForbiddenReleasePath(relPath);
    if (reason) {
      blockedPaths.push({ path: relPath, status: line.slice(0, 2).trim() || '?', reason });
    } else {
      stagePaths.push(relPath);
    }
  }

  const protectedModified = blockedPaths.filter((b) => PROTECTED_FILES.has(b.path.toLowerCase()));
  const uniqueStage = [...new Set(stagePaths)].sort((a, b) => a.localeCompare(b));
  const quotedStage = uniqueStage.map((p) => (p.includes(' ') ? `"${p}"` : p));

  const commands = [];
  if (quotedStage.length > 0) {
    commands.push(`git add -- ${quotedStage.join(' ')}`);
  } else {
    commands.push('# nenhum arquivo elegivel modificado para stage');
  }
  commands.push(
    `git commit -m "${finalMessage.replace(/"/g, '\\"')}"`,
    `git tag ${tag}`,
    `git push origin ${branch}`,
    `git push origin ${tag}`
  );

  return {
    ok: true,
    branch,
    targetVersion: cleanVer,
    tag,
    tagExists,
    commitMessage: finalMessage,
    stagePaths: uniqueStage,
    blockedPaths,
    protectedModified,
    commands,
    canExecute: uniqueStage.length > 0 && !tagExists && protectedModified.length === 0,
  };
}

async function getFullStatus() {
  const vInfo = readVersionInfo();
  const dist = readDistArtifacts(vInfo.version);
  const cfg = readPublishConfig();
  const [branchRes, tagRes, statusRes] = await Promise.all([
    runCommand('git', ['branch', '--show-current'], { cwd: DESKTOP_ROOT, timeoutMs: 10000 }),
    runCommand('git', ['describe', '--tags', '--abbrev=0', '--match', 'v*'], { cwd: DESKTOP_ROOT, timeoutMs: 10000 }),
    runCommand('git', ['status', '--short'], { cwd: DESKTOP_ROOT, timeoutMs: 10000 }),
  ]);
  const gitStatusLines = statusRes.stdout ? statusRes.stdout.split(/\r?\n/).filter(Boolean) : [];
  const pubPreview = computePublishPreview();

  return {
    ok: true,
    host: HOST,
    port: PORT,
    localMachineId: getLocalMachineId(),
    version: vInfo.version,
    optimizerVersion: vInfo.optimizerVersion,
    optimizerHeaderVersion: vInfo.optimizerHeaderVersion,
    optimizerConstVersion: vInfo.optimizerConstVersion,
    generatedVersion: vInfo.generatedVersion,
    versionDrift: vInfo.versionDrift,
    branch: (branchRes.stdout || '').trim() || 'HEAD',
    lastTag: tagRes.exitCode === 0 ? tagRes.stdout.trim() : '',
    gitStatus: statusRes.stdout || '',
    gitStatusLines,
    dist,
    issuer: {
      found: fs.existsSync(ISSUER_ROOT),
      issuerDir: ISSUER_ROOT,
      privateKeyConfigured: fs.existsSync(PRIVATE_KEY_PATH),
      publicKeyConfigured: fs.existsSync(PUBLIC_KEY_PATH),
      publishRepoUrl: cfg.repoUrl,
      publishBranch: cfg.branch,
      pendingPublishCount: pubPreview.changes.totalPending,
    },
  };
}

function parseIssueOutput(stdout) {
  const keyMatch = stdout.match(/^\s*(SF-(?:TRIAL|MONTH|OWNER)-[A-Z0-9-]+)\s*$/m);
  const licenseIdMatch = stdout.match(/LicenseId:\s+([^\r\n]+)/);
  const expiresMatch = stdout.match(/Expira em:\s+([^\r\n]+)/);
  const shaMatch = stdout.match(/SHA-256:\s+([0-9a-f]{64})/i);
  const machineIdMatch = stdout.match(/MachineId:\s+(SFM-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4})/i);
  const hwidShaMatch = stdout.match(/HWID SHA-256:\s+([0-9a-f]{64})/i);
  return {
    licenseKey: keyMatch ? keyMatch[1].trim() : '',
    licenseId: licenseIdMatch ? licenseIdMatch[1].trim() : '',
    expiresAt: expiresMatch ? expiresMatch[1].trim() : '',
    licenseKeyHash: shaMatch ? shaMatch[1].trim().toLowerCase() : '',
    machineId: machineIdMatch ? machineIdMatch[1].trim().toUpperCase() : '',
    hwidHash: hwidShaMatch ? hwidShaMatch[1].trim().toLowerCase() : '',
  };
}

function openInDefaultBrowser(url) {
  const child = spawn('cmd.exe', ['/c', 'start', '', url], {
    shell: false,
    windowsHide: true,
    stdio: 'ignore',
    detached: true,
  });
  child.unref();
}

async function handleApi(req, res, urlObj) {
  const origin = req.headers.origin;
  if (origin && origin !== EXPECTED_ORIGIN) {
    sendJson(res, 403, { ok: false, error: 'Origem externa bloqueada.' });
    return;
  }

  const pathname = urlObj.pathname;

  // Read-only status endpoint (allows direct local smoke test GET /api/status)
  if (req.method === 'GET' && pathname === '/api/status') {
    const status = await getFullStatus();
    sendJson(res, 200, status);
    return;
  }

  // Enforce CSRF session token on all other /api/* endpoints
  const providedToken = req.headers['x-session-token'];
  if (!verifyToken(providedToken)) {
    sendJson(res, 401, { ok: false, error: 'Token de sessao local invalido ou ausente.' });
    return;
  }

  // ---------- TAB 1: LICENSES ----------
  if (req.method === 'GET' && pathname === '/api/licenses') {
    sendJson(res, 200, readLicensesState());
    return;
  }

  if (req.method === 'GET' && pathname === '/api/licenses/bindings') {
    const cfg = readTelemetryConfig();
    if (!cfg.workerUrl || !cfg.adminToken) {
      sendJson(res, 200, { ok: true, configured: false, bindings: {} });
      return;
    }
    const ctrl = new AbortController();
    const timer = setTimeout(() => ctrl.abort(), 8000);
    try {
      const remoteResp = await fetch(`${cfg.workerUrl}/v1/license/bindings`, {
        method: 'GET',
        headers: { Authorization: `Bearer ${cfg.adminToken}` },
        signal: ctrl.signal,
      });
      const remoteData = await remoteResp.json().catch(() => null);
      if (!remoteResp.ok || !remoteData || !remoteData.ok) {
        sendJson(res, 200, {
          ok: true,
          configured: true,
          error: (remoteData && remoteData.error) || `HTTP ${remoteResp.status}`,
          bindings: {},
        });
        return;
      }
      sendJson(res, 200, {
        ok: true,
        configured: true,
        updatedAt: remoteData.updatedAt || null,
        bindings: remoteData.bindings && typeof remoteData.bindings === 'object' ? remoteData.bindings : {},
      });
    } catch (err) {
      sendJson(res, 200, {
        ok: true,
        configured: true,
        error: String(err?.message || err),
        bindings: {},
      });
    } finally {
      clearTimeout(timer);
    }
    return;
  }

  if (req.method === 'POST' && pathname === '/api/licenses/reset-binding') {
    const body = await readJsonBody(req);
    if (body.confirm !== true) {
      sendJson(res, 400, { ok: false, error: 'Confirmacao explicita obrigatoria para resetar o PC.' });
      return;
    }
    const licenseKeyHash = typeof body.licenseKeyHash === 'string' ? body.licenseKeyHash.trim().toLowerCase() : '';
    if (!SHA256_HEX_RE.test(licenseKeyHash)) {
      sendJson(res, 400, { ok: false, error: 'licenseKeyHash invalido.' });
      return;
    }
    const cfg = readTelemetryConfig();
    if (!cfg.workerUrl || !cfg.adminToken) {
      sendJson(res, 400, { ok: false, error: 'Configure a URL do Worker e ADMIN_TOKEN na aba Uso & Contas primeiro.' });
      return;
    }
    const ctrl = new AbortController();
    const timer = setTimeout(() => ctrl.abort(), 8000);
    try {
      const remoteResp = await fetch(`${cfg.workerUrl}/v1/license/reset`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          Authorization: `Bearer ${cfg.adminToken}`,
        },
        body: JSON.stringify({ licenseKeyHash }),
        signal: ctrl.signal,
      });
      const remoteData = await remoteResp.json().catch(() => null);
      if (!remoteResp.ok || !remoteData || !remoteData.ok) {
        sendJson(res, remoteResp.status || 502, {
          ok: false,
          error: (remoteData && remoteData.error) || `Worker respondeu HTTP ${remoteResp.status}`,
        });
        return;
      }
      sendJson(res, 200, { ok: true, reset: true, licenseKeyHash });
    } catch (err) {
      sendJson(res, 502, { ok: false, error: `Falha ao conectar no Worker: ${String(err?.message || err)}` });
    } finally {
      clearTimeout(timer);
    }
    return;
  }

  if (req.method === 'GET' && pathname === '/api/licenses/publish-preview') {
    sendJson(res, 200, computePublishPreview());
    return;
  }

  if (req.method === 'POST' && pathname === '/api/licenses/issue') {
    if (mutationInProgress) {
      sendJson(res, 409, { ok: false, error: 'Ja existe uma operacao em andamento.' });
      return;
    }
    const body = await readJsonBody(req);
    if (body.confirm !== true) {
      sendJson(res, 400, { ok: false, error: 'Confirmacao explicita obrigatoria para emitir licenca.' });
      return;
    }

    const customerRef = sanitizeCleanString(body.customerRef, 120);
    if (!customerRef) {
      sendJson(res, 400, { ok: false, error: 'Identificador do usuario (customerRef) obrigatorio.' });
      return;
    }
    const plan = typeof body.plan === 'string' ? body.plan.trim().toLowerCase() : '';
    if (!ALLOWED_PLANS.has(plan)) {
      sendJson(res, 400, { ok: false, error: 'Plano invalido: use trial, monthly ou owner.' });
      return;
    }
    let days = 0;
    if (body.days !== undefined && body.days !== null && body.days !== '') {
      days = Number(body.days);
      if (!Number.isInteger(days) || days < 1 || days > 3650) {
        sendJson(res, 400, { ok: false, error: 'Dias customizados invalidos (1 a 3650).' });
        return;
      }
    }
    const note = sanitizeCleanString(body.note || '', 300);
    if (note === null) {
      sendJson(res, 400, { ok: false, error: 'Observacao invalida (max 300 chars, sem caracteres de controle).' });
      return;
    }

    const machineId = normalizeMachineId(body.machineId || '');
    if (machineId && !MACHINE_ID_RE.test(machineId)) {
      sendJson(res, 400, { ok: false, error: 'ID do PC invalido. Use o formato SFM-XXXX-XXXX-XXXX.' });
      return;
    }

    const args = ['-Plan', plan, '-CustomerRef', customerRef];
    if (days > 0) args.push('-Days', String(days));
    if (machineId) args.push('-MachineId', machineId);

    mutationInProgress = true;
    try {
      const result = await runPsScriptInIssuer('scripts/issue-and-publish.ps1', args);
      const parsed = parseIssueOutput(result.stdout);
      if (result.exitCode === 0) {
        if (parsed.licenseKey && parsed.licenseKeyHash) {
          saveIssuedKey(parsed.licenseKeyHash, parsed.licenseKey, parsed.licenseId);
        }
        if (note) {
          if (parsed.licenseKeyHash) saveNote(parsed.licenseKeyHash, note);
          else if (parsed.licenseId) saveNote(parsed.licenseId, note);
        }
      }
      sendJson(res, result.exitCode === 0 ? 200 : 500, {
        ok: result.exitCode === 0,
        exitCode: result.exitCode,
        licenseKey: parsed.licenseKey,
        licenseId: parsed.licenseId,
        expiresAt: parsed.expiresAt,
        licenseKeyHash: parsed.licenseKeyHash,
        machineId: parsed.machineId || machineId,
        hwidHash: parsed.hwidHash,
        plan,
        days: days || (plan === 'trial' ? 3 : plan === 'monthly' ? 30 : 365),
        customerRef,
        note,
        stdout: result.stdout,
        stderr: result.stderr,
        durationMs: result.durationMs,
      });
    } finally {
      mutationInProgress = false;
    }
    return;
  }

  if (req.method === 'POST' && pathname === '/api/licenses/rebind') {
    if (mutationInProgress) {
      sendJson(res, 409, { ok: false, error: 'Ja existe uma operacao em andamento.' });
      return;
    }
    const body = await readJsonBody(req);
    if (body.confirm !== true) {
      sendJson(res, 400, { ok: false, error: 'Confirmacao explicita obrigatoria para vincular/trocar PC.' });
      return;
    }

    const licenseKeyHash = typeof body.licenseKeyHash === 'string' ? body.licenseKeyHash.trim().toLowerCase() : '';
    if (!SHA256_HEX_RE.test(licenseKeyHash)) {
      sendJson(res, 400, { ok: false, error: 'licenseKeyHash invalido.' });
      return;
    }
    const licenseId = sanitizeCleanString(body.licenseId || '', 80);
    const plan = typeof body.plan === 'string' ? body.plan.trim().toLowerCase() : '';
    const expiresAt = sanitizeCleanString(body.expiresAt || '', 64);
    const customerRef = sanitizeCleanString(body.customerRef || '', 120);
    const machineId = normalizeMachineId(body.machineId || '');

    if (!licenseId || !ALLOWED_PLANS.has(plan) || !expiresAt || customerRef === null) {
      sendJson(res, 400, { ok: false, error: 'Campos obrigatorios invalidos para rebind.' });
      return;
    }
    if (!MACHINE_ID_RE.test(machineId)) {
      sendJson(res, 400, { ok: false, error: 'ID do PC invalido. Use o formato SFM-XXXX-XXXX-XXXX.' });
      return;
    }

    const args = [
      '-Rebind',
      '-LicenseKeyHash', licenseKeyHash,
      '-LicenseId', licenseId,
      '-Plan', plan,
      '-ExpiresAt', expiresAt,
      '-MachineId', machineId,
    ];
    if (customerRef) args.push('-CustomerRef', customerRef);

    mutationInProgress = true;
    try {
      const result = await runPsScriptInIssuer('scripts/issue-and-publish.ps1', args);
      const parsed = parseIssueOutput(result.stdout);
      sendJson(res, result.exitCode === 0 ? 200 : 500, {
        ok: result.exitCode === 0,
        exitCode: result.exitCode,
        machineId: parsed.machineId || machineId,
        hwidHash: parsed.hwidHash,
        stdout: result.stdout,
        stderr: result.stderr,
        durationMs: result.durationMs,
      });
    } finally {
      mutationInProgress = false;
    }
    return;
  }

  if (req.method === 'POST' && pathname === '/api/licenses/revoke') {
    if (mutationInProgress) {
      sendJson(res, 409, { ok: false, error: 'Ja existe uma operacao em andamento.' });
      return;
    }
    const body = await readJsonBody(req);
    if (body.confirm !== true) {
      sendJson(res, 400, { ok: false, error: 'Confirmacao explicita obrigatoria para revogar.' });
      return;
    }

    const licenseKeyHash = typeof body.licenseKeyHash === 'string' ? body.licenseKeyHash.trim().toLowerCase() : '';
    const licenseKey = sanitizeCleanString(body.licenseKey || '', 80);
    if (!SHA256_HEX_RE.test(licenseKeyHash) && !licenseKey) {
      sendJson(res, 400, { ok: false, error: 'Informe licenseKeyHash (64 hex) ou licenseKey.' });
      return;
    }
    const reason = typeof body.reason === 'string' ? body.reason.trim() : 'manual';
    if (!ALLOWED_REVOKE_REASONS.has(reason)) {
      sendJson(res, 400, { ok: false, error: 'Motivo de revogacao invalido.' });
      return;
    }
    const licenseId = sanitizeCleanString(body.licenseId || '', 80);
    const customerRef = sanitizeCleanString(body.customerRef || '', 120);
    if (licenseId === null || customerRef === null) {
      sendJson(res, 400, { ok: false, error: 'Campos invalidos.' });
      return;
    }

    const args = ['-Revoke', '-RevokeReason', reason];
    if (SHA256_HEX_RE.test(licenseKeyHash)) args.push('-LicenseKeyHash', licenseKeyHash);
    else args.push('-LicenseKey', licenseKey);
    if (licenseId) args.push('-LicenseId', licenseId);
    if (customerRef) args.push('-CustomerRef', customerRef);

    mutationInProgress = true;
    try {
      const result = await runPsScriptInIssuer('scripts/issue-and-publish.ps1', args);
      sendJson(res, result.exitCode === 0 ? 200 : 500, {
        ok: result.exitCode === 0,
        exitCode: result.exitCode,
        stdout: result.stdout,
        stderr: result.stderr,
        durationMs: result.durationMs,
      });
    } finally {
      mutationInProgress = false;
    }
    return;
  }

  if (req.method === 'POST' && pathname === '/api/licenses/publish') {
    if (mutationInProgress) {
      sendJson(res, 409, { ok: false, error: 'Ja existe uma operacao em andamento.' });
      return;
    }
    const body = await readJsonBody(req);
    if (body.confirm !== true) {
      sendJson(res, 400, { ok: false, error: 'Confirmacao explicita obrigatoria antes de publicar dist-public.' });
      return;
    }

    mutationInProgress = true;
    const emit = startNdjson(res);
    const startedAt = Date.now();
    const tmpDir = path.join(os.tmpdir(), `sf-admin-pub-${crypto.randomUUID()}`);

    try {
      const preview = computePublishPreview();
      emit({ type: 'log', stream: 'stdout', line: `==> Validando JSONs em ${ISSUER_DIST_DIR} com config/public-key.xml` });

      const validatePs = [
        "$ErrorActionPreference='Stop'",
        `. '${path.join(ISSUER_SCRIPTS_DIR, 'lib', 'LicenseCrypto.ps1').replace(/'/g, "''")}'`,
        `$pub = Read-PublicKeyXmlOnly -PublicKeyPath '${PUBLIC_KEY_PATH.replace(/'/g, "''")}'`,
        `$dist = '${ISSUER_DIST_DIR.replace(/'/g, "''")}'`,
        "$revPath = Join-Path $dist 'revoked.json'",
        "if (-not (Test-Path -LiteralPath $revPath)) { throw 'revoked.json nao encontrado em dist-public.' }",
        "$rv = Test-RevokedJson -RawJson ([IO.File]::ReadAllText($revPath, [Text.Encoding]::UTF8)) -PublicKeyXml $pub",
        "if (-not $rv.IsValid) { throw ('revoked.json invalido: ' + $rv.Message) }",
        "$count = 0",
        "Get-ChildItem -LiteralPath $dist -Filter '*.json' | Where-Object { $_.Name -ne 'revoked.json' } | ForEach-Object {",
        "  $raw = [IO.File]::ReadAllText($_.FullName, [Text.Encoding]::UTF8)",
        "  $r = Test-LicenseJson -RawJson $raw -PublicKeyXml $pub -RevokedEntries $rv.Entries",
        "  if (-not $r.IsValid -and $r.StatusCode -notin @('expired','revoked')) { throw ($_.Name + ' invalido: ' + $r.StatusCode + ' ' + $r.Message) }",
        "  $count++",
        "}",
        "Write-Host ('OK: revoked.json + ' + $count + ' manifesto(s) validado(s) com RS256.')"
      ].join('; ');

      const valRes = await runCommand('powershell.exe', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command', validatePs], {
        cwd: ISSUER_ROOT,
        timeoutMs: 60000,
        onLine: (stream, line) => emit({ type: 'log', stream, line }),
      });
      if (valRes.exitCode !== 0) {
        emit({ type: 'done', ok: false, exitCode: valRes.exitCode, error: 'Validacao criptografica falhou; publicacao abortada.', durationMs: Date.now() - startedAt });
        res.end();
        return;
      }

      emit({ type: 'log', stream: 'stdout', line: `==> Clonando ${preview.repoUrl} (${preview.branch})` });
      const cloneRes = await runCommand('git', ['clone', '--depth', '1', '--branch', preview.branch, preview.repoUrl, tmpDir], {
        cwd: ISSUER_ROOT,
        timeoutMs: 60000,
        onLine: (stream, line) => emit({ type: 'log', stream, line }),
      });
      if (cloneRes.exitCode !== 0) {
        try { fs.rmSync(tmpDir, { recursive: true, force: true }); } catch {}
        fs.mkdirSync(tmpDir, { recursive: true });
        await runCommand('git', ['-C', tmpDir, 'init', '-b', preview.branch], { cwd: tmpDir });
        await runCommand('git', ['-C', tmpDir, 'remote', 'add', 'origin', preview.repoUrl], { cwd: tmpDir });
      }

      const distFiles = listJsonFiles(ISSUER_DIST_DIR);
      const distSet = new Set(distFiles);
      for (const f of distFiles) {
        fs.copyFileSync(path.join(ISSUER_DIST_DIR, f), path.join(tmpDir, f));
      }
      for (const existing of listJsonFiles(tmpDir)) {
        if (!distSet.has(existing) && existing !== 'revoked.json') {
          fs.unlinkSync(path.join(tmpDir, existing));
          emit({ type: 'log', stream: 'stdout', line: `==> Removido manifesto revogado/obsoleto: ${existing}` });
        }
      }

      await runCommand('git', ['-C', tmpDir, 'add', '-A'], { cwd: tmpDir });
      const statusCheck = await runCommand('git', ['-C', tmpDir, 'status', '--porcelain'], { cwd: tmpDir });
      if (!statusCheck.stdout.trim()) {
        emit({ type: 'log', stream: 'stdout', line: '==> Nenhuma alteracao pendente em dist-public para publicar.' });
        emit({ type: 'done', ok: true, exitCode: 0, pushStatus: 'no_changes', durationMs: Date.now() - startedAt });
        res.end();
        return;
      }

      const author = await resolveGitAuthor(tmpDir);
      const commitArgs = author.fromConfig
        ? ['-C', tmpDir, 'commit', '-m', preview.commitMessage]
        : ['-C', tmpDir, '-c', `user.name=${author.name}`, '-c', `user.email=${author.email}`, 'commit', '-m', preview.commitMessage];

      emit({ type: 'log', stream: 'stdout', line: `==> Commit: ${preview.commitMessage}` });
      const commitRes = await runCommand('git', commitArgs, {
        cwd: tmpDir,
        timeoutMs: 30000,
        onLine: (stream, line) => emit({ type: 'log', stream, line }),
      });
      if (commitRes.exitCode !== 0) {
        emit({ type: 'done', ok: false, exitCode: commitRes.exitCode, error: 'git commit falhou.', durationMs: Date.now() - startedAt });
        res.end();
        return;
      }

      emit({ type: 'log', stream: 'stdout', line: `==> Push para origin ${preview.branch}` });
      const pushRes = await runCommand('git', ['-C', tmpDir, 'push', '-u', 'origin', preview.branch], {
        cwd: tmpDir,
        timeoutMs: 60000,
        onLine: (stream, line) => emit({ type: 'log', stream, line }),
      });
      if (pushRes.exitCode !== 0) {
        emit({ type: 'done', ok: false, exitCode: pushRes.exitCode, error: 'git push falhou.', durationMs: Date.now() - startedAt });
        res.end();
        return;
      }

      if (fs.existsSync(path.join(PUBLIC_LICENSES_ROOT, '.git'))) {
        emit({ type: 'log', stream: 'stdout', line: `==> Sincronizando clone local ${PUBLIC_LICENSES_ROOT}` });
        await runCommand('git', ['-C', PUBLIC_LICENSES_ROOT, 'pull', '--ff-only', 'origin', preview.branch], {
          cwd: PUBLIC_LICENSES_ROOT,
          timeoutMs: 30000,
          onLine: (stream, line) => emit({ type: 'log', stream, line }),
        });
      }

      emit({ type: 'log', stream: 'stdout', line: '==> Publicacao de dist-public concluida com sucesso!' });
      emit({ type: 'done', ok: true, exitCode: 0, pushStatus: 'published', commitMessage: preview.commitMessage, durationMs: Date.now() - startedAt });
      res.end();
    } catch (err) {
      emit({ type: 'done', ok: false, exitCode: -1, error: String(err?.message || err), durationMs: Date.now() - startedAt });
      res.end();
    } finally {
      try { fs.rmSync(tmpDir, { recursive: true, force: true }); } catch {}
      mutationInProgress = false;
    }
    return;
  }

  if (req.method === 'POST' && pathname === '/api/licenses/test-crypto') {
    const emit = startNdjson(res);
    const result = await runPsScriptInIssuer('scripts/test-crypto.ps1', [], {
      timeoutMs: 180000,
      onLine: (stream, line) => emit({ type: 'log', stream, line }),
    });
    emit({ type: 'done', ok: result.exitCode === 0, exitCode: result.exitCode, durationMs: result.durationMs });
    res.end();
    return;
  }

  // ---------- TAB 2: RELEASE (SEMVER) ----------
  if (req.method === 'POST' && pathname === '/api/release/validate') {
    const emit = startNdjson(res);
    const startedAt = Date.now();
    let ok = true;

    emit({ type: 'log', stream: 'stdout', line: '==> 1/3 Verificando Node.js' });
    const nodeVer = await runCommand('node', ['--version'], {
      cwd: DESKTOP_ROOT,
      timeoutMs: 15000,
      onLine: (stream, line) => emit({ type: 'log', stream, line }),
    });
    if (nodeVer.exitCode !== 0) {
      ok = false;
      emit({ type: 'log', stream: 'stderr', line: 'Node.js nao encontrado ou falhou.' });
    }

    emit({ type: 'log', stream: 'stdout', line: '==> 2/3 Executando node --check optimizer.user.js' });
    const checkRes = await runCommand('node', ['--check', OPTIMIZER_PATH], {
      cwd: DESKTOP_ROOT,
      timeoutMs: 60000,
      onLine: (stream, line) => emit({ type: 'log', stream, line }),
    });
    if (checkRes.exitCode === 0) {
      emit({ type: 'log', stream: 'stdout', line: 'NODE_CHECK_OK=True' });
    } else {
      ok = false;
      emit({ type: 'log', stream: 'stderr', line: `NODE_CHECK_OK=False (exit ${checkRes.exitCode})` });
    }

    emit({ type: 'log', stream: 'stdout', line: '==> 3/3 Conferindo arquivos protegidos (.github/workflows/release.yml e update-source.txt)' });
    const protRes = await runCommand('git', ['status', '--porcelain', '--', '.github/workflows/release.yml', 'update-source.txt'], {
      cwd: DESKTOP_ROOT,
      timeoutMs: 15000,
    });
    if (protRes.stdout.trim()) {
      ok = false;
      emit({ type: 'log', stream: 'stderr', line: `ALERTA: arquivos protegidos modificados:\n${protRes.stdout}` });
    } else {
      emit({ type: 'log', stream: 'stdout', line: 'OK: release.yml e update-source.txt intactos.' });
    }

    emit({ type: 'done', ok, exitCode: ok ? 0 : 1, durationMs: Date.now() - startedAt });
    res.end();
    return;
  }

  if (req.method === 'POST' && pathname === '/api/release/build') {
    if (mutationInProgress) {
      sendJson(res, 409, { ok: false, error: 'Ja existe uma operacao em andamento.' });
      return;
    }
    const body = await readJsonBody(req);
    if (body.confirm !== true) {
      sendJson(res, 400, { ok: false, error: 'Confirmacao explicita obrigatoria antes de alterar VERSION e rodar build.ps1.' });
      return;
    }

    const vInfo = readVersionInfo();
    const targetVersion = String(body.targetVersion || '').trim().replace(/^v/i, '');
    const forceExe = body.forceExe === true;

    if (!SEMVER_RE.test(targetVersion)) {
      sendJson(res, 400, { ok: false, error: `Versao SemVer invalida: "${targetVersion}" (esperado X.Y.Z).` });
      return;
    }
    if (SEMVER_RE.test(vInfo.version) && compareSemVer(targetVersion, vInfo.version) < 0) {
      sendJson(res, 400, { ok: false, error: `Nova versao (${targetVersion}) nao pode ser menor que a atual (${vInfo.version}).` });
      return;
    }

    mutationInProgress = true;
    const emit = startNdjson(res);
    const startedAt = Date.now();
    try {
      emit({ type: 'log', stream: 'stdout', line: `==> Atualizando VERSION: ${vInfo.version} -> ${targetVersion}` });
      fs.writeFileSync(VERSION_PATH, `${targetVersion}\n`, 'utf8');

      emit({ type: 'log', stream: 'stdout', line: `==> Atualizando @version e const VERSION em optimizer.user.js -> ${targetVersion}` });
      const rawOpt = fs.readFileSync(OPTIMIZER_PATH, 'utf8');
      const nextOpt = rawOpt
        .replace(/^(\s*\/\/\s*@version\s+)\S+/m, `$1${targetVersion}`)
        .replace(/(const\s+VERSION\s*=\s*')[^']+(')/, `$1${targetVersion}$2`);
      if (nextOpt !== rawOpt) {
        fs.writeFileSync(OPTIMIZER_PATH, nextOpt, 'utf8');
      }

      emit({ type: 'log', stream: 'stdout', line: '==> Validando sintaxe (node --check optimizer.user.js)' });
      const chk = await runCommand('node', ['--check', OPTIMIZER_PATH], {
        cwd: DESKTOP_ROOT,
        timeoutMs: 60000,
        onLine: (stream, line) => emit({ type: 'log', stream, line }),
      });
      if (chk.exitCode !== 0) {
        emit({ type: 'done', ok: false, exitCode: chk.exitCode, error: 'node --check falhou apos atualizar VERSION.', durationMs: Date.now() - startedAt });
        res.end();
        return;
      }

      const psArgs = ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', BUILD_SCRIPT_PATH];
      if (forceExe) psArgs.push('-ForceExe');
      emit({ type: 'log', stream: 'stdout', line: `==> Executando build.ps1${forceExe ? ' -ForceExe' : ' (preservando .exe se src/*.cs nao mudou)'}` });

      const buildRes = await runCommand('powershell.exe', psArgs, {
        cwd: DESKTOP_ROOT,
        timeoutMs: 240000,
        onLine: (stream, line) => emit({ type: 'log', stream, line }),
      });
      if (buildRes.exitCode !== 0) {
        emit({ type: 'done', ok: false, exitCode: buildRes.exitCode, error: `build.ps1 falhou (exit ${buildRes.exitCode}).`, durationMs: Date.now() - startedAt });
        res.end();
        return;
      }

      const dist = readDistArtifacts(targetVersion);
      emit({ type: 'log', stream: 'stdout', line: `SHA256_MATCH=${dist.sha256Match ? 'True' : 'False'}` });
      if (dist.zip.exists) {
        emit({ type: 'log', stream: 'stdout', line: `ZIP=${dist.zip.name} (${dist.zip.sizeBytes} bytes / ${dist.zip.sizeKb} KB)` });
      }
      emit({
        type: 'meta',
        targetVersion,
        forceExe,
        dist,
        sha256Match: dist.sha256Match,
        zipSizeBytes: dist.zip.sizeBytes,
        zipSizeKb: dist.zip.sizeKb,
      });
      emit({ type: 'done', ok: true, exitCode: 0, durationMs: Date.now() - startedAt });
      res.end();
    } catch (err) {
      emit({ type: 'done', ok: false, exitCode: -1, error: String(err?.message || err), durationMs: Date.now() - startedAt });
      res.end();
    } finally {
      mutationInProgress = false;
    }
    return;
  }

  if (req.method === 'POST' && pathname === '/api/release/git-plan') {
    const body = await readJsonBody(req);
    const plan = await computeReleaseGitPlan(body.targetVersion, body.commitMessage);
    sendJson(res, plan.ok ? 200 : 400, plan);
    return;
  }

  if (req.method === 'POST' && pathname === '/api/release/git-execute') {
    if (mutationInProgress) {
      sendJson(res, 409, { ok: false, error: 'Ja existe uma operacao em andamento.' });
      return;
    }
    const body = await readJsonBody(req);
    if (body.confirm !== true) {
      sendJson(res, 400, { ok: false, error: 'Confirmacao explicita obrigatoria.' });
      return;
    }
    const plan = await computeReleaseGitPlan(body.targetVersion, body.commitMessage);
    if (!plan.ok) {
      sendJson(res, 400, plan);
      return;
    }
    if (String(body.confirmTag || '').trim() !== plan.tag) {
      sendJson(res, 400, { ok: false, error: `Digite exatamente "${plan.tag}" para confirmar Commit/Tag/Push.` });
      return;
    }
    if (!plan.canExecute) {
      sendJson(res, 400, { ok: false, error: 'Plano bloqueado (tag existente, nenhum arquivo elegivel ou arquivo protegido modificado).' });
      return;
    }

    mutationInProgress = true;
    const emit = startNdjson(res);
    const startedAt = Date.now();
    try {
      emit({ type: 'log', stream: 'stdout', line: `==> git add -- ${plan.stagePaths.join(' ')}` });
      const addRes = await runCommand('git', ['add', '--', ...plan.stagePaths], {
        cwd: DESKTOP_ROOT,
        timeoutMs: 30000,
        onLine: (stream, line) => emit({ type: 'log', stream, line }),
      });
      if (addRes.exitCode !== 0) {
        emit({ type: 'done', ok: false, exitCode: addRes.exitCode, error: 'git add falhou.', durationMs: Date.now() - startedAt });
        res.end();
        return;
      }

      const stagedRes = await runCommand('git', ['diff', '--cached', '--name-only'], { cwd: DESKTOP_ROOT, timeoutMs: 15000 });
      const stagedList = stagedRes.stdout ? stagedRes.stdout.split(/\r?\n/).filter(Boolean) : [];
      const badStaged = stagedList.filter((f) => isForbiddenReleasePath(f) !== null);
      if (badStaged.length > 0) {
        await runCommand('git', ['reset'], { cwd: DESKTOP_ROOT });
        emit({ type: 'log', stream: 'stderr', line: `ABORTADO: arquivos proibidos no stage: ${badStaged.join(', ')}` });
        emit({ type: 'done', ok: false, exitCode: 1, error: 'Arquivos proibidos detectados no stage.', durationMs: Date.now() - startedAt });
        res.end();
        return;
      }

      const author = await resolveGitAuthor(DESKTOP_ROOT);
      const commitArgs = author.fromConfig
        ? ['commit', '-m', plan.commitMessage]
        : ['-c', `user.name=${author.name}`, '-c', `user.email=${author.email}`, 'commit', '-m', plan.commitMessage];

      emit({ type: 'log', stream: 'stdout', line: `==> git commit -m "${plan.commitMessage}"` });
      const commitRes = await runCommand('git', commitArgs, {
        cwd: DESKTOP_ROOT,
        timeoutMs: 30000,
        onLine: (stream, line) => emit({ type: 'log', stream, line }),
      });
      if (commitRes.exitCode !== 0) {
        emit({ type: 'done', ok: false, exitCode: commitRes.exitCode, error: 'git commit falhou.', durationMs: Date.now() - startedAt });
        res.end();
        return;
      }

      emit({ type: 'log', stream: 'stdout', line: `==> git tag ${plan.tag}` });
      const tagRes = await runCommand('git', ['tag', plan.tag], {
        cwd: DESKTOP_ROOT,
        timeoutMs: 15000,
        onLine: (stream, line) => emit({ type: 'log', stream, line }),
      });
      if (tagRes.exitCode !== 0) {
        emit({ type: 'done', ok: false, exitCode: tagRes.exitCode, error: `git tag ${plan.tag} falhou.`, durationMs: Date.now() - startedAt });
        res.end();
        return;
      }

      emit({ type: 'log', stream: 'stdout', line: `==> git push origin ${plan.branch}` });
      const pushBranch = await runCommand('git', ['push', 'origin', plan.branch], {
        cwd: DESKTOP_ROOT,
        timeoutMs: 60000,
        onLine: (stream, line) => emit({ type: 'log', stream, line }),
      });
      if (pushBranch.exitCode !== 0) {
        await runCommand('git', ['tag', '-d', plan.tag], { cwd: DESKTOP_ROOT });
        emit({ type: 'done', ok: false, exitCode: pushBranch.exitCode, error: `git push ${plan.branch} falhou (tag local removida).`, durationMs: Date.now() - startedAt });
        res.end();
        return;
      }

      emit({ type: 'log', stream: 'stdout', line: `==> git push origin ${plan.tag}` });
      const pushTag = await runCommand('git', ['push', 'origin', plan.tag], {
        cwd: DESKTOP_ROOT,
        timeoutMs: 60000,
        onLine: (stream, line) => emit({ type: 'log', stream, line }),
      });
      if (pushTag.exitCode !== 0) {
        await runCommand('git', ['tag', '-d', plan.tag], { cwd: DESKTOP_ROOT });
        emit({ type: 'done', ok: false, exitCode: pushTag.exitCode, error: `git push ${plan.tag} falhou (tag local removida).`, durationMs: Date.now() - startedAt });
        res.end();
        return;
      }

      emit({ type: 'log', stream: 'stdout', line: `==> Release ${plan.tag} enviada para origin!` });
      emit({ type: 'done', ok: true, exitCode: 0, tag: plan.tag, durationMs: Date.now() - startedAt });
      res.end();
    } catch (err) {
      emit({ type: 'done', ok: false, exitCode: -1, error: String(err?.message || err), durationMs: Date.now() - startedAt });
      res.end();
    } finally {
      mutationInProgress = false;
    }
    return;
  }

const DEFAULT_RELEASE_NOTES_200 = {
  version: '2.0.0',
  title: 'Notas do Patch (Soulforge) — Base da v2.0.0',
  updatedAt: new Date().toISOString(),
  categories: [
    {
      id: 'classes_skills',
      title: 'Classes / Skills',
      items: [
        'Todos os 10 tetos de classe sincronizados com o worker-DtdTAyPV.js (e leitura direta de st.caps ao vivo quando disponível): knight (45/2.2/25/75), healer (50/2.2/25/60), rogue (60/3.0/35/60), espadachim (60/2.7/45/60), ninja (75/3.0/60/45), archer (75/2.5/30/45), pistoleiro (75/2.8/30/45), witch/warlock/druid (60/2.2/20/50).',
        'Removida qualquer penalidade/trava de dano entre os níveis 96 e 150, com rendimentos decrescentes de SOR/AGI perto do teto.',
        'Ajustes de skills ao vivo: Cometa da Ruína 470%, Execução Glacial 480%, Vendaval Interior (+1% ATQ e +0,6% golpe extra/nível).',
      ],
    },
    {
      id: 'wb_subclasses',
      title: 'World Boss / Subclasses / Reações',
      items: [
        'Subclasses em alta: Pistoleira da Fronteira (+22,7%), Lâmina Fantasma (+21,7%), Ninja das Sombras (+13,5%), Mestre das Feras (+10,5%), Lâmina do Ocaso (+9,5%) e Mestre das Marés (+7,8%).',
        'Subclasses ajustadas: Tempestário, Marionetista, Bruxa da Névoa, Ceifador de Almas e Piromante.',
        'Novas reações adicionadas em analyzeTeamLive: Gravidade (Terra + Sombra), Estilhaçar (Gelo + Terra) e Julgamento (Terra + Luz).',
        'Janela de interrupção do World Boss: Segurar habilidades +160% por 6s; automático +100%.',
        'Ranking real de pets de combate em wb/depths/boss avaliando pool completo (Imortais + 24 elementais), sem filtro fixo.',
      ],
    },
    {
      id: 'blacksmith_compare',
      title: 'Ferreiro / Comparação',
      items: [
        'Proteção padrão do Ferreiro para peças +10 ou mais (sem conflitar com a trava manual por perfil).',
        'Respeita o novo limite diário de compra de Minério (1.000/dia em buyOre) com retry automático pelo saldo restante.',
        'Limiar de comparação "Quase igual" definido em < 1% (BALANCE_CONFIG.scoring.nearlyEqualThresholdPct = 1.0).',
        'Auto-update do executável destravado: qualquer release com SHA-256 diferente no .exe exibe o banner de atualização.',
      ],
    },
    {
      id: 'guild_vein',
      title: 'Jazida da Guilda',
      items: [
        'Leitura local do schema real save.jazida (left de 7200s / 2h diárias, day, chests [dia, qtd]/2, chestSec, elos [semana, qtd]/2, eloSec) e galeria ativa em dungeon.jaz.gallery.',
        'Fallback seguro quando os campos da Jazida ainda não estiverem presentes no save.',
      ],
    },
  ],
};

const DEFAULT_CHECKLIST_200 = {
  version: '2.0.0',
  updatedAt: new Date().toISOString(),
  items: [
    { id: 'step-1', label: 'Validar sintaxe com node --check optimizer.user.js (e local-admin).', done: false },
    { id: 'step-2', label: 'Validar cálculo real dos 24 pets elementais / Imortais em wb (Lince Voltaico e Panda de Bambu).', done: false },
    { id: 'step-3', label: 'Rodar build.ps1 sem -ForceExe e conferir SHA256_MATCH=True.', done: false },
    { id: 'step-4', label: 'Testar ao vivo no WebView2 (tetos por classe, pós-nível 96, Equipar melhores < 1%, Reforja +10 e fila de aprovação).', done: false },
    { id: 'step-5', label: 'Subir VERSION para 2.0.0, remover trava de major no auto-update do .exe e rodar build único com -ForceExe.', done: false },
    { id: 'step-6', label: 'Copiar dist\\OtimizadorSoulForge.exe para fora de Downloads, registrar SHA-256 final e enviar ao portal de falso positivo da Microsoft.', done: false },
    { id: 'step-7', label: 'Conferir git status --short / git diff --stat e só então executar git commit + git tag v2.0.0 + git push origin main --tags.', done: false },
  ],
};

function readOrInitJsonFile(filePath, fallbackObj) {
  try {
    if (fs.existsSync(filePath)) {
      const parsed = JSON.parse(fs.readFileSync(filePath, 'utf8'));
      if (parsed && typeof parsed === 'object') return parsed;
    }
  } catch {}
  try {
    fs.mkdirSync(DATA_DIR, { recursive: true });
    fs.writeFileSync(filePath, JSON.stringify(fallbackObj, null, 2) + '\n', 'utf8');
  } catch {}
  return fallbackObj;
}

function writeJsonDataFile(filePath, obj) {
  fs.mkdirSync(DATA_DIR, { recursive: true });
  fs.writeFileSync(filePath, JSON.stringify(obj, null, 2) + '\n', 'utf8');
}

  if (req.method === 'GET' && pathname === '/api/release/notes') {
    const notes = readOrInitJsonFile(RELEASE_NOTES_PATH, DEFAULT_RELEASE_NOTES_200);
    sendJson(res, 200, { ok: true, notes });
    return;
  }

  if (req.method === 'POST' && pathname === '/api/release/notes') {
    const body = await readJsonBody(req);
    const categories = Array.isArray(body.categories) ? body.categories : null;
    if (!categories) {
      sendJson(res, 400, { ok: false, error: 'Formato invalido: esperado categories[].' });
      return;
    }
    const cleanCats = categories.slice(0, 12).map((c, idx) => ({
      id: sanitizeCleanString(String(c && c.id || `cat_${idx}`), 40) || `cat_${idx}`,
      title: sanitizeCleanString(String(c && c.title || 'Categoria'), 80) || 'Categoria',
      items: (Array.isArray(c && c.items) ? c.items : []).slice(0, 30)
        .map((it) => sanitizeCleanString(String(it || ''), 400))
        .filter((s) => s !== null && s.length > 0),
    }));
    const saved = {
      version: '2.0.0',
      title: sanitizeCleanString(String(body.title || DEFAULT_RELEASE_NOTES_200.title), 140) || DEFAULT_RELEASE_NOTES_200.title,
      updatedAt: new Date().toISOString(),
      categories: cleanCats,
    };
    writeJsonDataFile(RELEASE_NOTES_PATH, saved);
    sendJson(res, 200, { ok: true, notes: saved });
    return;
  }

  if (req.method === 'GET' && pathname === '/api/release/checklist') {
    const checklist = readOrInitJsonFile(CHECKLIST_PATH, DEFAULT_CHECKLIST_200);
    sendJson(res, 200, { ok: true, checklist });
    return;
  }

  if (req.method === 'POST' && pathname === '/api/release/checklist') {
    const body = await readJsonBody(req);
    if (body.reset === true) {
      const resetObj = {
        version: '2.0.0',
        updatedAt: new Date().toISOString(),
        items: DEFAULT_CHECKLIST_200.items.map((it) => ({ ...it, done: false })),
      };
      writeJsonDataFile(CHECKLIST_PATH, resetObj);
      sendJson(res, 200, { ok: true, checklist: resetObj });
      return;
    }
    const items = Array.isArray(body.items) ? body.items : null;
    if (!items) {
      sendJson(res, 400, { ok: false, error: 'Formato invalido: esperado items[].' });
      return;
    }
    const cur = readOrInitJsonFile(CHECKLIST_PATH, DEFAULT_CHECKLIST_200);
    const doneMap = new Map(items.map((it) => [String(it && it.id || ''), Boolean(it && it.done)]));
    const updated = {
      version: '2.0.0',
      updatedAt: new Date().toISOString(),
      items: (cur.items || DEFAULT_CHECKLIST_200.items).map((it) => ({
        id: it.id,
        label: it.label,
        done: doneMap.has(it.id) ? doneMap.get(it.id) : Boolean(it.done),
      })),
    };
    writeJsonDataFile(CHECKLIST_PATH, updated);
    sendJson(res, 200, { ok: true, checklist: updated });
    return;
  }

  if (req.method === 'GET' && pathname === '/api/telemetry/config') {
    const cfg = readTelemetryConfig();
    sendJson(res, 200, {
      ok: true,
      workerUrl: cfg.workerUrl,
      hasAdminToken: Boolean(cfg.adminToken),
    });
    return;
  }

  if (req.method === 'POST' && pathname === '/api/telemetry/config') {
    const body = await readJsonBody(req);
    const cur = readTelemetryConfig();
    const rawUrl = typeof body.workerUrl === 'string' ? body.workerUrl.trim().replace(/\/+$/, '') : cur.workerUrl;
    const cleanUrl = rawUrl.replace(/\/v1\/(events|report)$/i, '');
    if (!isValidWorkerBaseUrl(cleanUrl)) {
      sendJson(res, 400, { ok: false, error: 'URL invalida: use https://... ou http://127.0.0.1:...' });
      return;
    }
    let nextToken = cur.adminToken;
    if (body.clearToken === true) nextToken = '';
    else if (typeof body.adminToken === 'string' && body.adminToken.trim().length > 0) {
      nextToken = body.adminToken.trim().slice(0, 256);
    }
    writeJsonDataFile(TELEMETRY_CONFIG_PATH, { workerUrl: cleanUrl, adminToken: nextToken, updatedAt: new Date().toISOString() });
    sendJson(res, 200, { ok: true, workerUrl: cleanUrl, hasAdminToken: Boolean(nextToken) });
    return;
  }

  if (req.method === 'POST' && pathname === '/api/telemetry/import') {
    const body = await readJsonBody(req);
    const payload = body.payload && typeof body.payload === 'object' ? body.payload : body;
    const account = sanitizeCleanString(String(payload.account || ''), 60) || sanitizeCleanString(String(payload.profile || ''), 60);
    const profile = sanitizeCleanString(String(payload.profile || 'default'), 60) || 'default';
    if (!account) {
      sendJson(res, 400, { ok: false, error: 'JSON invalido: campo "account" ou "profile" obrigatorio.' });
      return;
    }
    const ver = sanitizeCleanString(String(payload.ver || 'unknown'), 24) || 'unknown';
    const counts = (payload.counts && typeof payload.counts === 'object' && !Array.isArray(payload.counts)) ? payload.counts : {};
    const store = readLocalTelemetry();
    const accKey = `${account}::${profile}`;
    const existing = store.accounts[accKey] || {
      account,
      profile,
      ver,
      firstSeen: 0,
      lastSeen: 0,
      totalEvents: 0,
      features: {},
    };
    existing.ver = ver;
    const fsTs = Number(payload.firstSeen) || Date.now();
    const lsTs = Number(payload.lastSeen) || Date.now();
    if (!existing.firstSeen || fsTs < existing.firstSeen) existing.firstSeen = fsTs;
    if (lsTs >= existing.lastSeen) existing.lastSeen = lsTs;
    const cleanCounts = {};
    let total = 0;
    for (const [k, v] of Object.entries(counts)) {
      const ck = String(k).replace(/[^a-zA-Z0-9_:\-\.]/g, '').slice(0, 64);
      const n = Math.max(0, Math.floor(Number(v) || 0));
      if (!ck || n <= 0) continue;
      cleanCounts[ck] = n;
      total += n;
    }
    existing.features = cleanCounts;
    existing.totalEvents = Math.max(total, Math.floor(Number(payload.totalEvents) || 0));
    store.accounts[accKey] = existing;
    if (Array.isArray(payload.recent)) {
      const cleanRecent = payload.recent.slice(-120).map((r) => ({
        account,
        profile,
        ver: String(r && r.ver || ver).slice(0, 24),
        event: String(r && r.event || 'action').slice(0, 32),
        feature: String(r && r.feature || 'unknown').slice(0, 64),
        tab: String(r && r.tab || '').slice(0, 24),
        mode: String(r && r.mode || '').slice(0, 24),
        ts: Number(r && r.ts) || lsTs,
      }));
      const merged = [...store.recent.filter((x) => !(x.account === account && x.profile === profile)), ...cleanRecent];
      merged.sort((a, b) => (Number(a.ts) || 0) - (Number(b.ts) || 0));
      store.recent = merged.slice(-200);
    }
    store.updatedAt = new Date().toISOString();
    writeJsonDataFile(TELEMETRY_LOCAL_PATH, store);
    sendJson(res, 200, { ok: true, report: buildLocalTelemetryReport() });
    return;
  }

  if (req.method === 'POST' && pathname === '/api/telemetry/clear-local') {
    writeJsonDataFile(TELEMETRY_LOCAL_PATH, emptyLocalTelemetry());
    sendJson(res, 200, { ok: true, report: buildLocalTelemetryReport() });
    return;
  }

  if (req.method === 'GET' && pathname === '/api/telemetry/report') {
    const reqSource = urlObj.searchParams.get('source') || 'auto';
    const cfg = readTelemetryConfig();
    if (reqSource === 'local' || !cfg.workerUrl || !cfg.adminToken) {
      sendJson(res, 200, buildLocalTelemetryReport());
      return;
    }
    const ctrl = new AbortController();
    const timer = setTimeout(() => ctrl.abort(), 10000);
    try {
      const remoteResp = await fetch(`${cfg.workerUrl}/v1/report`, {
        method: 'GET',
        headers: { Authorization: `Bearer ${cfg.adminToken}` },
        signal: ctrl.signal,
      });
      const remoteData = await remoteResp.json().catch(() => null);
      if (!remoteResp.ok || !remoteData || !remoteData.ok) {
        const errMsg = (remoteData && remoteData.error) || `Worker respondeu HTTP ${remoteResp.status}`;
        sendJson(res, remoteResp.status >= 400 && remoteResp.status < 600 ? remoteResp.status : 502, { ok: false, error: errMsg });
        return;
      }
      sendJson(res, 200, enrichReportWithCatalog(remoteData, 'remote'));
    } catch (err) {
      sendJson(res, 502, { ok: false, error: `Falha ao conectar no Worker: ${String(err?.message || err)}` });
    } finally {
      clearTimeout(timer);
    }
    return;
  }

  sendJson(res, 404, { ok: false, error: 'Endpoint API nao encontrado.' });
}

const server = http.createServer(async (req, res) => {
  try {
    if (req.headers.host !== EXPECTED_HOST_HEADER) {
      sendText(res, 403, 'text/plain; charset=utf-8', 'Forbidden: invalid Host header.');
      return;
    }

    const urlObj = new URL(req.url || '/', EXPECTED_ORIGIN);

    if (urlObj.pathname.startsWith('/api/')) {
      await handleApi(req, res, urlObj);
      return;
    }

    // Strict static allowlist — NEVER serve data/, ledger.jsonl or anything outside these 3 files
    if (req.method === 'GET' && (urlObj.pathname === '/' || urlObj.pathname === '/index.html')) {
      const htmlTemplate = fs.readFileSync(path.join(ADMIN_DIR, 'index.html'), 'utf8');
      const rendered = htmlTemplate.replaceAll('{{SESSION_TOKEN}}', SESSION_TOKEN);
      sendText(res, 200, 'text/html; charset=utf-8', rendered, {
        'Content-Security-Policy': "default-src 'self'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'self'",
      });
      return;
    }

    if (req.method === 'GET' && urlObj.pathname === '/styles.css') {
      const css = fs.readFileSync(path.join(ADMIN_DIR, 'styles.css'), 'utf8');
      sendText(res, 200, 'text/css; charset=utf-8', css);
      return;
    }

    if (req.method === 'GET' && urlObj.pathname === '/app.js') {
      const js = fs.readFileSync(path.join(ADMIN_DIR, 'app.js'), 'utf8');
      sendText(res, 200, 'application/javascript; charset=utf-8', js);
      return;
    }

    sendText(res, 404, 'text/plain; charset=utf-8', 'Not Found');
  } catch (err) {
    const status = Number.isInteger(err?.statusCode) ? err.statusCode : 500;
    if (!res.headersSent) {
      sendJson(res, status, { ok: false, error: String(err?.message || 'Erro interno no servidor local.') });
    } else if (!res.writableEnded) {
      res.end();
    }
  }
});

server.on('error', (err) => {
  console.error(`[ERRO] Falha ao iniciar servidor em http://${HOST}:${PORT}: ${err.message}`);
  process.exit(1);
});

server.listen(PORT, HOST, () => {
  const url = `http://${HOST}:${PORT}/`;
  console.log('============================================================');
  console.log('  SOULFORGE LOCAL ADMIN  |  VERSOES & LICENCAS (FLUXO B)');
  console.log('============================================================');
  console.log(`  URL local:     ${url}`);
  console.log(`  Bind estrito:  ${HOST}:${PORT} (CSRF token ativo)`);
  console.log(`  Emissor:       ${fs.existsSync(ISSUER_ROOT) ? ISSUER_ROOT : 'NAO ENCONTRADO'}`);
  console.log(`  Chave privada: ${fs.existsSync(PRIVATE_KEY_PATH) ? 'OK (fora do navegador)' : 'NAO ENCONTRADA'}`);
  console.log(`  Dados locais:  ${DATA_DIR} (gitignored)`);
  console.log('');
  console.log('  Pressione Ctrl+C ou feche esta janela para encerrar.');
  console.log('============================================================');

  if (OPEN_BROWSER) {
    openInDefaultBrowser(url);
  }
});

function shutdown() {
  console.log('\nEncerrando Soulforge Local Admin...');
  server.close(() => process.exit(0));
  setTimeout(() => process.exit(0), 2000).unref();
}

process.on('SIGINT', shutdown);
process.on('SIGTERM', shutdown);
