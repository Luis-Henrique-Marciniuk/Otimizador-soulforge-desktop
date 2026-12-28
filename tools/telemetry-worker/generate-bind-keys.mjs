import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';

const __filename = fileURLToPath(import.meta.url);
const WORKER_DIR = path.dirname(__filename);
const DESKTOP_ROOT = path.resolve(WORKER_DIR, '..', '..');

const args = new Set(process.argv.slice(2));
const force = args.has('--force');

const outDir = path.join(os.homedir(), '.soulforge-desktop', 'issuer-keys');
const privPath = path.join(outDir, 'bind-private-key.jwk');
const pubXmlPath = path.join(outDir, 'bind-public-key.xml');

function assertOutsideRepo(targetPath, repoRoot) {
  const fullTarget = path.resolve(targetPath);
  const fullRepo = path.resolve(repoRoot) + path.sep;
  if (fullTarget.toLowerCase().startsWith(fullRepo.toLowerCase()) || fullTarget.toLowerCase() === path.resolve(repoRoot).toLowerCase()) {
    throw new Error(`SEGURANCA: caminho proibido dentro do repositorio Git: ${fullTarget}`);
  }
}

function base64UrlToBase64(b64u) {
  const normalized = String(b64u || '').replace(/-/g, '+').replace(/_/g, '/');
  const padLen = (4 - (normalized.length % 4)) % 4;
  return normalized + '='.repeat(padLen);
}

function jwkToPublicXml(jwk) {
  if (!jwk || typeof jwk.n !== 'string' || typeof jwk.e !== 'string') {
    throw new Error('JWK invalido: campos n e e obrigatorios.');
  }
  const mod = base64UrlToBase64(jwk.n);
  const exp = base64UrlToBase64(jwk.e);
  return `<RSAKeyValue><Modulus>${mod}</Modulus><Exponent>${exp}</Exponent></RSAKeyValue>`;
}

assertOutsideRepo(privPath, DESKTOP_ROOT);
assertOutsideRepo(pubXmlPath, DESKTOP_ROOT);
fs.mkdirSync(outDir, { recursive: true });

let privateJwk;
if (fs.existsSync(privPath) && !force) {
  privateJwk = JSON.parse(fs.readFileSync(privPath, 'utf8'));
  console.log(`==> Reutilizando par existente: ${privPath}`);
} else {
  const { privateKey } = crypto.generateKeyPairSync('rsa', {
    modulusLength: 2048,
    publicExponent: 0x10001,
  });
  privateJwk = privateKey.export({ format: 'jwk' });
  fs.writeFileSync(privPath, JSON.stringify(privateJwk, null, 2) + '\n', { encoding: 'utf8', mode: 0o600 });
  console.log(`==> Novo par RSA-2048 gerado em: ${privPath}`);
}

const publicXml = jwkToPublicXml({ n: privateJwk.n, e: privateJwk.e });
fs.writeFileSync(pubXmlPath, publicXml + '\n', 'utf8');
console.log(`==> Chave publica XML salva em: ${pubXmlPath}`);
console.log('');
console.log('PUBLIC_KEY_XML=' + publicXml);
