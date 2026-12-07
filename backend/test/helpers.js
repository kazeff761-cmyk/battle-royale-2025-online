'use strict';
/** Auxiliares dos testes: sobe o servidor real num subprocesso, com DB temporário. */
const { spawn } = require('node:child_process');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

async function startTestServer(port) {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'br2025-test-'));
  const dbPath = path.join(tmp, 'game.db');
  const env = {
    ...process.env,
    PORT: String(port),
    DB_PATH: dbPath,
    JWT_SECRET: 'test-secret-123',
    OWNER_SETUP_KEY: 'test-setup-key',
    MATCH_TOTAL_PLAYERS: '6',
    MATCH_ZONE_PHASE_SECONDS: '5,5,5,5,5',
  };
  const proc = spawn('node', [path.join(__dirname, '..', 'src', 'server.js')], { env, stdio: ['ignore', 'pipe', 'pipe'] });
  let stderr = '';
  proc.stderr.on('data', (d) => { stderr += d.toString(); });
  const base = `http://127.0.0.1:${port}`;
  const deadline = Date.now() + 15000;
  let lastErr = null;
  while (Date.now() < deadline) {
    try {
      const r = await fetch(`${base}/health`);
      if (r.ok) return { base, proc, tmp, stderr: () => stderr, stop: () => { try { proc.kill(); } catch { /* ignore */ } } };
    } catch (e) { lastErr = e; }
    await new Promise((r) => setTimeout(r, 200));
  }
  proc.kill();
  throw new Error(`servidor de teste não subiu na porta ${port}: ${lastErr?.message} stderr=${stderr}`);
}

async function api(base, method, p, body, token, extraHeaders) {
  const res = await fetch(`${base}${p}`, {
    method,
    headers: {
      'content-type': 'application/json',
      ...(token ? { authorization: `Bearer ${token}` } : {}),
      ...(extraHeaders || {}),
    },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  let json = null;
  const text = await res.text();
  try { json = JSON.parse(text); } catch { json = null; }
  return { status: res.status, json, text, headers: res.headers };
}

async function register(base, username, password = 'senha1234') {
  const r = await api(base, 'POST', '/api/auth/register', { username, password });
  if (r.status !== 201) throw new Error(`register ${username} falhou: ${r.status} ${r.text}`);
  return r.json;
}

module.exports = { startTestServer, api, register };
