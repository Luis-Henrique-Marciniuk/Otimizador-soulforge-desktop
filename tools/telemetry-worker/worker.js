const CORS_HEADERS = {
  'Access-Control-Allow-Origin': '*',
  'Access-Control-Allow-Methods': 'GET, POST, OPTIONS',
  'Access-Control-Allow-Headers': 'Content-Type, Authorization',
  'Access-Control-Max-Age': '86400',
};

const KV_KEY = 'telemetry:v1:summary';
const BIND_PREFIX = 'licbind:v1:';
const BIND_INDEX_KEY = 'licbind:v1:index';
const BIND_PAYLOAD_PREFIX = 'SOULFORGE-BIND-V1';
const BIND_PAYLOAD_PREFIX_V2 = 'SOULFORGE-BIND-V2';
const SHA256_RE = /^[0-9a-f]{64}$/;
const RECEIPT_TTL_MS = 48 * 3600 * 1000;
const TOUCH_INTERVAL_MS = 6 * 3600 * 1000;
const MAX_BODY_BYTES = 32 * 1024;
const MAX_ACTIVATE_BODY_BYTES = 4 * 1024;
const MAX_BATCH_EVENTS = 50;
const MAX_ACCOUNTS = 500;
const MAX_RECENT = 150;
const MAX_DAILY_DAYS = 60;

const FORBIDDEN_KEYS = new Set([
  'licensekey',
  'license_key',
  'password',
  'passwd',
  'token',
  'authtoken',
  'cookie',
  'cookies',
  'secret',
  'apikey',
  'api_key',
  'rawsave',
  'save',
  'savedata',
]);

function jsonResponse(status, payload) {
  return new Response(JSON.stringify(payload), {
    status,
    headers: {
      'Content-Type': 'application/json; charset=utf-8',
      'Cache-Control': 'no-store',
      ...CORS_HEADERS,
    },
  });
}

function cleanText(value, maxLen = 64) {
  if (typeof value !== 'string') return '';
  return value.replace(/[\x00-\x1f\x7f]/g, '').trim().slice(0, maxLen);
}

function cleanId(value, maxLen = 64) {
  return cleanText(value, maxLen).replace(/[^a-zA-Z0-9_:\-\.]/g, '');
}

function timingSafeEqual(a, b) {
  const enc = new TextEncoder();
  const ab = enc.encode(String(a || ''));
  const bb = enc.encode(String(b || ''));
  if (ab.length !== bb.length) return false;
  let diff = 0;
  for (let i = 0; i < ab.length; i += 1) {
    diff |= ab[i] ^ bb[i];
  }
  return diff === 0;
}

function requireAdmin(request, env) {
  const expected = String(env.ADMIN_TOKEN || '').trim();
  if (!expected) {
    return jsonResponse(503, { ok: false, error: 'ADMIN_TOKEN secret not configured.' });
  }
  const auth = String(request.headers.get('Authorization') || '');
  const token = auth.startsWith('Bearer ') ? auth.slice(7).trim() : '';
  if (!token || !timingSafeEqual(token, expected)) {
    return jsonResponse(401, { ok: false, error: 'Unauthorized.' });
  }
  return null;
}

function bytesToBase64(bytes) {
  let binary = '';
  for (let i = 0; i < bytes.length; i += 1) {
    binary += String.fromCharCode(bytes[i]);
  }
  return btoa(binary);
}

function buildCanonicalBindPayload(product, licenseKeyHash, hwidHash, boundAt, receiptExpiresAt) {
  return [
    BIND_PAYLOAD_PREFIX,
    String(product || '').trim().toLowerCase(),
    String(licenseKeyHash || '').trim().toLowerCase(),
    String(hwidHash || '').trim().toLowerCase(),
    String(boundAt || '').trim(),
    String(receiptExpiresAt || '').trim(),
  ].join('|');
}

function buildCanonicalBindPayloadV2(product, licenseKeyHash, hwidHash, profileHash, boundAt, receiptExpiresAt) {
  return [
    BIND_PAYLOAD_PREFIX_V2,
    String(product || '').trim().toLowerCase(),
    String(licenseKeyHash || '').trim().toLowerCase(),
    String(hwidHash || '').trim().toLowerCase(),
    String(profileHash || '').trim().toLowerCase(),
    String(boundAt || '').trim(),
    String(receiptExpiresAt || '').trim(),
  ].join('|');
}

async function signBindReceipt(env, licenseKeyHash, hwidHash, boundAt, receiptExpiresAt, profileHash = '') {
  const jwkRaw = String(env.BIND_PRIVATE_KEY_JWK || '').trim();
  if (!jwkRaw) {
    throw new Error('BIND_PRIVATE_KEY_JWK secret not configured.');
  }
  const jwk = JSON.parse(jwkRaw);
  const key = await crypto.subtle.importKey(
    'jwk',
    jwk,
    { name: 'RSASSA-PKCS1-v1_5', hash: 'SHA-256' },
    false,
    ['sign']
  );
  const canonical = (profileHash && SHA256_RE.test(profileHash))
    ? buildCanonicalBindPayloadV2('soulforge', licenseKeyHash, hwidHash, profileHash, boundAt, receiptExpiresAt)
    : buildCanonicalBindPayload('soulforge', licenseKeyHash, hwidHash, boundAt, receiptExpiresAt);
  const sigBuf = await crypto.subtle.sign(
    'RSASSA-PKCS1-v1_5',
    key,
    new TextEncoder().encode(canonical)
  );
  return bytesToBase64(new Uint8Array(sigBuf));
}

async function verifyManifestExists(env, licenseKeyHash) {
  if (env.SKIP_MANIFEST_FETCH === '1') {
    return { ok: true };
  }
  const baseUrl = String(
    env.LICENSES_BASE_URL || 'https://raw.githubusercontent.com/Luis-Henrique-Marciniuk/soulforge-licenses-public/main'
  ).trim().replace(/\/+$/, '');
  const resp = await fetch(`${baseUrl}/${licenseKeyHash}.json`, {
    headers: { 'Cache-Control': 'no-cache' },
  });
  if (resp.status === 404) {
    return { ok: false, status: 'not_found' };
  }
  if (!resp.ok) {
    return { ok: false, status: 'manifest_unreachable', httpStatus: resp.status };
  }
  let manifest;
  try {
    manifest = await resp.json();
  } catch {
    return { ok: false, status: 'invalid_manifest' };
  }
  if (!manifest || String(manifest.product || '').toLowerCase() !== 'soulforge') {
    return { ok: false, status: 'wrong_product' };
  }
  if (String(manifest.status || '').toLowerCase() !== 'active') {
    return { ok: false, status: 'revoked' };
  }
  return { ok: true };
}

async function loadBindIndex(env) {
  const raw = await env.TELEMETRY_KV.get(BIND_INDEX_KEY, 'json');
  if (!raw || typeof raw !== 'object') {
    return { v: 1, updatedAt: null, bindings: {} };
  }
  return {
    v: 1,
    updatedAt: raw.updatedAt || null,
    bindings: raw.bindings && typeof raw.bindings === 'object' ? raw.bindings : {},
  };
}

function hasForbiddenKey(obj) {
  if (!obj || typeof obj !== 'object') return false;
  for (const key of Object.keys(obj)) {
    if (FORBIDDEN_KEYS.has(key.toLowerCase())) return key;
  }
  return null;
}

function emptySummary() {
  return {
    v: 1,
    totalEvents: 0,
    updatedAt: null,
    accounts: {},
    features: {},
    daily: {},
    recent: [],
  };
}

async function loadSummary(env) {
  if (!env.TELEMETRY_KV) return emptySummary();
  const raw = await env.TELEMETRY_KV.get(KV_KEY, 'json');
  if (!raw || typeof raw !== 'object') return emptySummary();
  return {
    v: 1,
    totalEvents: Number(raw.totalEvents) || 0,
    updatedAt: raw.updatedAt || null,
    accounts: raw.accounts && typeof raw.accounts === 'object' ? raw.accounts : {},
    features: raw.features && typeof raw.features === 'object' ? raw.features : {},
    daily: raw.daily && typeof raw.daily === 'object' ? raw.daily : {},
    recent: Array.isArray(raw.recent) ? raw.recent : [],
  };
}

function pruneSummary(summary) {
  const accKeys = Object.keys(summary.accounts);
  if (accKeys.length > MAX_ACCOUNTS) {
    accKeys.sort((a, b) => (Number(summary.accounts[a].lastSeen) || 0) - (Number(summary.accounts[b].lastSeen) || 0));
    for (const oldKey of accKeys.slice(0, accKeys.length - MAX_ACCOUNTS)) {
      delete summary.accounts[oldKey];
    }
  }
  const dayKeys = Object.keys(summary.daily).sort();
  if (dayKeys.length > MAX_DAILY_DAYS) {
    for (const oldDay of dayKeys.slice(0, dayKeys.length - MAX_DAILY_DAYS)) {
      delete summary.daily[oldDay];
    }
  }
  if (summary.recent.length > MAX_RECENT) {
    summary.recent = summary.recent.slice(-MAX_RECENT);
  }
}

export default {
  async fetch(request, env) {
    if (request.method === 'OPTIONS') {
      return new Response(null, { status: 204, headers: CORS_HEADERS });
    }

    const url = new URL(request.url);

    if (request.method === 'GET' && url.pathname === '/health') {
      return jsonResponse(200, {
        ok: true,
        service: 'soulforge-telemetry-and-activation',
        activationReady: Boolean(env.TELEMETRY_KV && env.BIND_PRIVATE_KEY_JWK),
      });
    }

    // ==================== SINGLE-USE LICENSE ACTIVATION ====================
    if (request.method === 'POST' && url.pathname === '/v1/license/activate') {
      if (!env.TELEMETRY_KV) {
        return jsonResponse(503, { ok: false, error: 'TELEMETRY_KV binding missing.' });
      }
      if (!env.BIND_PRIVATE_KEY_JWK) {
        return jsonResponse(503, { ok: false, error: 'BIND_PRIVATE_KEY_JWK secret missing.' });
      }

      const rawText = await request.text();
      if (new TextEncoder().encode(rawText).length > MAX_ACTIVATE_BODY_BYTES) {
        return jsonResponse(413, { ok: false, error: 'Payload too large (max 4 KB).' });
      }
      let body;
      try {
        body = JSON.parse(rawText);
      } catch {
        return jsonResponse(400, { ok: false, error: 'Invalid JSON.' });
      }
      if (!body || typeof body !== 'object' || Array.isArray(body)) {
        return jsonResponse(400, { ok: false, error: 'Expected JSON object.' });
      }
      const badKey = hasForbiddenKey(body);
      if (badKey) {
        return jsonResponse(400, { ok: false, error: `Forbidden sensitive field: ${badKey}` });
      }

      const licenseKeyHash = String(body.licenseKeyHash || '').trim().toLowerCase();
      const hwidHash = String(body.hwidHash || '').trim().toLowerCase();
      const profileHash = String(body.profileHash || '').trim().toLowerCase();
      const profile = cleanId(body.profile, 40);
      const licenseId = cleanId(body.licenseId, 80);
      const appVersion = cleanId(body.appVersion, 24);

      if (!SHA256_RE.test(licenseKeyHash) || !SHA256_RE.test(hwidHash)) {
        return jsonResponse(400, { ok: false, error: 'Invalid licenseKeyHash or hwidHash (expected 64-hex SHA-256).' });
      }
      if (profileHash && !SHA256_RE.test(profileHash)) {
        return jsonResponse(400, { ok: false, error: 'Invalid profileHash (expected 64-hex SHA-256).' });
      }

      const nowMs = Date.now();
      const nowIso = new Date(nowMs).toISOString().replace(/\.\d{3}Z$/, 'Z');
      const receiptExpiresAt = new Date(nowMs + RECEIPT_TTL_MS).toISOString().replace(/\.\d{3}Z$/, 'Z');
      const bindKey = BIND_PREFIX + licenseKeyHash;

      let existing = await env.TELEMETRY_KV.get(bindKey, 'json');
      let firstActivation = false;

      if (!existing || typeof existing !== 'object' || !SHA256_RE.test(String(existing.hwidHash || ''))) {
        const manCheck = await verifyManifestExists(env, licenseKeyHash);
        if (!manCheck.ok) {
          const code = manCheck.status === 'not_found' ? 404 : (manCheck.status === 'revoked' ? 403 : 502);
          return jsonResponse(code, { ok: false, status: manCheck.status });
        }

        existing = {
          v: profileHash ? 2 : 1,
          licenseKeyHash,
          hwidHash,
          profileHash: profileHash || '',
          profile: profile || '',
          licenseId,
          boundAt: nowIso,
          lastSeenAt: nowIso,
          activations: 1,
          appVersion,
        };
        await env.TELEMETRY_KV.put(bindKey, JSON.stringify(existing));

        const idx = await loadBindIndex(env);
        idx.bindings[licenseKeyHash] = {
          licenseId,
          profile: profile || '',
          boundAt: nowIso,
          lastSeenAt: nowIso,
          activations: 1,
          appVersion,
        };
        idx.updatedAt = nowIso;
        await env.TELEMETRY_KV.put(BIND_INDEX_KEY, JSON.stringify(idx));
        firstActivation = true;
      } else if (existing.hwidHash !== hwidHash) {
        return jsonResponse(403, {
          ok: false,
          status: 'already_used',
          error: 'License already activated on another computer.',
        });
      } else {
        let needsSave = false;
        if (profileHash) {
          if (!existing.profileHash) {
            // Auto-migrate legacy PC-only record from v2.1.0 to PC+Account
            existing.v = 2;
            existing.profileHash = profileHash;
            existing.profile = profile || '';
            needsSave = true;
          } else if (existing.profileHash !== profileHash) {
            return jsonResponse(403, {
              ok: false,
              status: 'already_used_account',
              error: 'License already activated on another account/tab.',
            });
          } else if (profile && !existing.profile) {
            existing.profile = profile;
            needsSave = true;
          }
        }

        const lastMs = Date.parse(existing.lastSeenAt || '') || 0;
        if (needsSave || nowMs - lastMs >= TOUCH_INTERVAL_MS) {
          existing.lastSeenAt = nowIso;
          if (appVersion) existing.appVersion = appVersion;
          if (licenseId && !existing.licenseId) existing.licenseId = licenseId;
          await env.TELEMETRY_KV.put(bindKey, JSON.stringify(existing));

          const idx = await loadBindIndex(env);
          idx.bindings[licenseKeyHash] = {
            licenseId: existing.licenseId || licenseId,
            profile: existing.profile || profile || '',
            boundAt: existing.boundAt,
            lastSeenAt: nowIso,
            activations: Number(existing.activations) || 1,
            appVersion: existing.appVersion || appVersion,
          };
          idx.updatedAt = nowIso;
          await env.TELEMETRY_KV.put(BIND_INDEX_KEY, JSON.stringify(idx));
        }
      }

      const boundAt = String(existing.boundAt || nowIso);
      const useV2 = Boolean(profileHash);
      const signature = await signBindReceipt(env, licenseKeyHash, hwidHash, boundAt, receiptExpiresAt, useV2 ? profileHash : '');

      const payload = {
        ok: true,
        status: 'bound',
        firstActivation,
        schemaVersion: useV2 ? 2 : 1,
        product: 'soulforge',
        licenseKeyHash,
        hwidHash,
        boundAt,
        receiptExpiresAt,
        alg: 'RS256',
        signature,
      };
      if (useV2) {
        payload.profileHash = profileHash;
      }
      return jsonResponse(200, payload);
    }

    if (request.method === 'GET' && url.pathname === '/v1/license/bindings') {
      const authErr = requireAdmin(request, env);
      if (authErr) return authErr;
      if (!env.TELEMETRY_KV) {
        return jsonResponse(503, { ok: false, error: 'TELEMETRY_KV binding missing.' });
      }
      const idx = await loadBindIndex(env);
      return jsonResponse(200, {
        ok: true,
        updatedAt: idx.updatedAt,
        bindings: idx.bindings,
      });
    }

    if (request.method === 'POST' && url.pathname === '/v1/license/reset') {
      const authErr = requireAdmin(request, env);
      if (authErr) return authErr;
      if (!env.TELEMETRY_KV) {
        return jsonResponse(503, { ok: false, error: 'TELEMETRY_KV binding missing.' });
      }
      let body;
      try {
        body = await request.json();
      } catch {
        return jsonResponse(400, { ok: false, error: 'Invalid JSON.' });
      }
      const licenseKeyHash = String(body && body.licenseKeyHash || '').trim().toLowerCase();
      if (!SHA256_RE.test(licenseKeyHash)) {
        return jsonResponse(400, { ok: false, error: 'Invalid licenseKeyHash.' });
      }
      await env.TELEMETRY_KV.delete(BIND_PREFIX + licenseKeyHash);
      const idx = await loadBindIndex(env);
      delete idx.bindings[licenseKeyHash];
      idx.updatedAt = new Date().toISOString().replace(/\.\d{3}Z$/, 'Z');
      await env.TELEMETRY_KV.put(BIND_INDEX_KEY, JSON.stringify(idx));
      return jsonResponse(200, { ok: true, reset: true, licenseKeyHash });
    }

    // ==================== TELEMETRY ====================
    if (request.method === 'POST' && url.pathname === '/v1/events') {
      if (!env.TELEMETRY_KV) {
        return jsonResponse(503, { ok: false, error: 'TELEMETRY_KV binding missing.' });
      }
      const rawText = await request.text();
      if (new TextEncoder().encode(rawText).length > MAX_BODY_BYTES) {
        return jsonResponse(413, { ok: false, error: 'Payload too large (max 32 KB).' });
      }
      let body;
      try {
        body = JSON.parse(rawText);
      } catch {
        return jsonResponse(400, { ok: false, error: 'Invalid JSON.' });
      }
      if (!body || typeof body !== 'object') {
        return jsonResponse(400, { ok: false, error: 'Expected JSON object.' });
      }
      const topBad = hasForbiddenKey(body);
      if (topBad) {
        return jsonResponse(400, { ok: false, error: `Forbidden sensitive field: ${topBad}` });
      }
      if (!Array.isArray(body.events) || body.events.length === 0 || body.events.length > MAX_BATCH_EVENTS) {
        return jsonResponse(400, { ok: false, error: `events must be an array (1..${MAX_BATCH_EVENTS}).` });
      }

      const accepted = [];
      const now = Date.now();
      for (const item of body.events) {
        if (!item || typeof item !== 'object' || Array.isArray(item)) {
          return jsonResponse(400, { ok: false, error: 'Invalid event item.' });
        }
        const badKey = hasForbiddenKey(item);
        if (badKey) {
          return jsonResponse(400, { ok: false, error: `Forbidden sensitive field: ${badKey}` });
        }
        const account = cleanText(item.account, 60) || 'unknown';
        const profile = cleanText(item.profile, 60) || 'default';
        const ver = cleanId(item.ver, 24) || 'unknown';
        const event = cleanId(item.event, 32) || 'action';
        const feature = cleanId(item.feature, 64) || 'unknown';
        const tab = cleanId(item.tab, 24);
        const mode = cleanId(item.mode, 24);
        const rawTs = Number(item.ts);
        const ts = Number.isFinite(rawTs) && rawTs > 1700000000000 && rawTs <= now + 86400000 ? rawTs : now;
        accepted.push({ account, profile, ver, event, feature, tab, mode, ts });
      }

      const summary = await loadSummary(env);
      for (const ev of accepted) {
        const accKey = `${ev.account}::${ev.profile}`;
        const acc = summary.accounts[accKey] || {
          account: ev.account,
          profile: ev.profile,
          ver: ev.ver,
          firstSeen: ev.ts,
          lastSeen: ev.ts,
          totalEvents: 0,
          lastTab: ev.tab,
          lastMode: ev.mode,
          features: {},
        };
        acc.ver = ev.ver;
        if (!acc.firstSeen || ev.ts < acc.firstSeen) acc.firstSeen = ev.ts;
        if (ev.ts >= (acc.lastSeen || 0)) {
          acc.lastSeen = ev.ts;
          if (ev.tab) acc.lastTab = ev.tab;
          if (ev.mode) acc.lastMode = ev.mode;
        }
        acc.totalEvents = (Number(acc.totalEvents) || 0) + 1;
        acc.features[ev.feature] = (Number(acc.features[ev.feature]) || 0) + 1;
        summary.accounts[accKey] = acc;

        const feat = summary.features[ev.feature] || { count: 0, accounts: [], lastSeen: 0 };
        feat.count = (Number(feat.count) || 0) + 1;
        if (!Array.isArray(feat.accounts)) feat.accounts = [];
        if (!feat.accounts.includes(accKey) && feat.accounts.length < MAX_ACCOUNTS) feat.accounts.push(accKey);
        if (ev.ts >= (feat.lastSeen || 0)) feat.lastSeen = ev.ts;
        summary.features[ev.feature] = feat;

        const day = new Date(ev.ts).toISOString().slice(0, 10);
        const dayEntry = summary.daily[day] || { events: 0, accounts: [] };
        dayEntry.events = (Number(dayEntry.events) || 0) + 1;
        if (!Array.isArray(dayEntry.accounts)) dayEntry.accounts = [];
        if (!dayEntry.accounts.includes(accKey) && dayEntry.accounts.length < MAX_ACCOUNTS) dayEntry.accounts.push(accKey);
        summary.daily[day] = dayEntry;

        summary.recent.push(ev);
        summary.totalEvents = (Number(summary.totalEvents) || 0) + 1;
      }

      summary.updatedAt = new Date(now).toISOString();
      pruneSummary(summary);
      await env.TELEMETRY_KV.put(KV_KEY, JSON.stringify(summary));

      return jsonResponse(200, { ok: true, accepted: accepted.length });
    }

    if (request.method === 'GET' && url.pathname === '/v1/report') {
      const authErr = requireAdmin(request, env);
      if (authErr) return authErr;

      const summary = await loadSummary(env);
      const accounts = Object.values(summary.accounts).sort((a, b) => (Number(b.lastSeen) || 0) - (Number(a.lastSeen) || 0));
      const features = Object.entries(summary.features).map(([feature, info]) => ({
        feature,
        count: Number(info.count) || 0,
        uniqueAccounts: Array.isArray(info.accounts) ? info.accounts.length : 0,
        lastSeen: Number(info.lastSeen) || 0,
      })).sort((a, b) => b.count - a.count);

      return jsonResponse(200, {
        ok: true,
        generatedAt: new Date().toISOString(),
        updatedAt: summary.updatedAt,
        totals: {
          accounts: accounts.length,
          events: summary.totalEvents,
          featuresUsed: features.filter((f) => f.count > 0).length,
        },
        accounts,
        features,
        daily: summary.daily,
        recent: summary.recent.slice(-100).reverse(),
      });
    }

    return jsonResponse(404, { ok: false, error: 'Not found.' });
  },
};
