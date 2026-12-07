'use strict';

// Testes de API do backend FF 25 (rebuild).
// Sobe o servidor em processo, em porta efêmera, com banco temporário.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const WebSocket = require('ws');

const tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), 'ff25-test-'));
const dbPath = path.join(tmpDir, 'ff25.db');
process.env.DB_PATH = dbPath;
process.env.JWT_SECRET = 'test-jwt-secret';
process.env.OWNER_SETUP_KEY = 'test-setup-key';
process.env.SEASON_ID = 'S2025';
process.env.SEASON_NAME = 'Horizonte Final';

const { createServer } = require('../src/server');

let base;
let server;
let db;
let manager;

async function api(method, p, opts = {}) {
  const headers = { 'Content-Type': 'application/json', ...(opts.headers || {}) };
  if (opts.token) headers.Authorization = `Bearer ${opts.token}`;
  const res = await fetch(`${base}${p}`, {
    method,
    headers,
    body: opts.body === undefined ? undefined : JSON.stringify(opts.body),
  });
  let json = null;
  try {
    json = await res.json();
  } catch {
    json = null;
  }
  return { status: res.status, json };
}

async function register(username, password = 'senha1234') {
  const r = await api('POST', '/api/auth/register', { body: { username, displayName: username, password } });
  assert.equal(r.status, 201, `registro de ${username}: ${JSON.stringify(r.json)}`);
  return r.json;
}

async function login(username, password = 'senha1234') {
  return api('POST', '/api/auth/login', { body: { username, password } });
}

let owner; // { token, user }
let jogador1; // { token, user }

test.before(async () => {
  const started = await createServer(0, dbPath);
  server = started.server;
  db = started.db;
  manager = started.manager;
  base = `http://127.0.0.1:${started.port}`;
});

test.after(async () => {
  manager.shutdown();
  await new Promise((resolve) => server.close(resolve));
  db.close();
  fs.rmSync(tmpDir, { recursive: true, force: true });
});

test('health e status', async () => {
  const h = await api('GET', '/health');
  assert.equal(h.status, 200);
  assert.deepEqual(h.json, { status: 'ok' });

  const s = await api('GET', '/api/status');
  assert.equal(s.status, 200);
  assert.equal(s.json.season.id, 'S2025');
  assert.equal(s.json.season.name, 'Horizonte Final');
  assert.equal(typeof s.json.season.endsAt, 'string');
  assert.equal(s.json.maintenance, false);
  assert.deepEqual(s.json.announcements, []);
  assert.equal(s.json.playersOnline, 0);
});

test('setup owner: chave errada 403, ok na 1ª vez, 403 na 2ª vez', async () => {
  const wrong = await api('POST', '/api/setup/owner', {
    headers: { 'x-setup-key': 'chave-errada' },
    body: { username: 'dono', password: 'senha1234' },
  });
  assert.equal(wrong.status, 403);

  const ok = await api('POST', '/api/setup/owner', {
    headers: { 'x-setup-key': 'test-setup-key' },
    body: { username: 'dono', password: 'senha1234' },
  });
  assert.equal(ok.status, 201, JSON.stringify(ok.json));
  assert.equal(ok.json.user.role, 'proprietario');
  assert.equal(typeof ok.json.token, 'string');
  owner = ok.json;

  const again = await api('POST', '/api/setup/owner', {
    headers: { 'x-setup-key': 'test-setup-key' },
    body: { username: 'outro', password: 'senha1234' },
  });
  assert.equal(again.status, 403);
  assert.equal(again.json.error, 'owner_exists');
});

test('auth: registro, duplicado 409, senha curta 400, login ok, login errado 401', async () => {
  jogador1 = await register('jogador1');
  assert.equal(jogador1.user.role, 'jogador');
  assert.equal(jogador1.user.diamonds, 0);

  const dup = await api('POST', '/api/auth/register', {
    body: { username: 'jogador1', displayName: 'jogador1', password: 'senha1234' },
  });
  assert.equal(dup.status, 409);

  const short = await api('POST', '/api/auth/register', {
    body: { username: 'curto', displayName: 'curto', password: '123' },
  });
  assert.equal(short.status, 400);

  const ok = await login('jogador1');
  assert.equal(ok.status, 200);
  assert.equal(typeof ok.json.token, 'string');
  assert.equal(ok.json.user.username, 'jogador1');

  const bad = await login('jogador1', 'senha-errada');
  assert.equal(bad.status, 401);
  assert.equal(bad.json.error, 'invalid_credentials');

  const missing = await login('inexistente');
  assert.equal(missing.status, 401);
});

test('loja: sem saldo 402, compra ok, duplicado 409, equipar sem ter 403, equipar ok', async () => {
  const user = await register('lojista');

  const noMoney = await api('POST', '/api/shop/buy', { token: user.token, body: { itemId: 'arma-pistola' } });
  assert.equal(noMoney.status, 402);

  const grant = await api('POST', `/api/admin/users/${user.user.id}/diamonds`, {
    token: owner.token,
    body: { amount: 1000 },
  });
  assert.equal(grant.status, 200, JSON.stringify(grant.json));
  assert.equal(grant.json.user.diamonds, 1000);

  const buy = await api('POST', '/api/shop/buy', { token: user.token, body: { itemId: 'skin-lobo' } });
  assert.equal(buy.status, 200);
  assert.equal(buy.json.diamonds, 700);
  assert.equal(buy.json.item.id, 'skin-lobo');

  const dup = await api('POST', '/api/shop/buy', { token: user.token, body: { itemId: 'skin-lobo' } });
  assert.equal(dup.status, 409);

  const equipMissing = await api('POST', '/api/player/equip', { token: user.token, body: { itemId: 'arma-m4' } });
  assert.equal(equipMissing.status, 403);

  const equip = await api('POST', '/api/player/equip', { token: user.token, body: { itemId: 'skin-lobo' } });
  assert.equal(equip.status, 200);
  assert.equal(equip.json.equipped.skin, 'skin-lobo');

  const shop = await api('GET', '/api/shop', { token: user.token });
  assert.equal(shop.status, 200);
  assert.equal(shop.json.items.length, 12);
  assert.ok(shop.json.owned.includes('skin-lobo'));
  assert.equal(shop.json.equipped.skin, 'skin-lobo');

  const inv = await api('GET', '/api/player/inventory', { token: user.token });
  assert.equal(inv.status, 200);
  assert.equal(inv.json.items.length, 1);
  assert.equal(inv.json.equipped.skin, 'skin-lobo');
});

test('passes: 9 seasons, claim 2017 nível 1 = 25 diamantes, duplicado 409, nível alto 403, temporada inválida 404, clássico ok', async () => {
  const user = await register('passageiro');
  const pass = await api('GET', '/api/pass', { token: user.token });
  assert.equal(pass.status, 200);
  // Compatibilidade do formato antigo: level/xp/xpToNext/rewards/claimed no topo.
  assert.equal(pass.json.level, 1);
  assert.equal(pass.json.xp, 0);
  assert.equal(pass.json.xpToNext, 100);
  assert.equal(pass.json.rewards.length, 30);
  assert.deepEqual(pass.json.claimed, []);
  // Hall das Temporadas: 9 passes.
  assert.equal(pass.json.seasons.length, 9);
  const years = pass.json.seasons.map((s) => s.year);
  assert.deepEqual(years, [2017, 2018, 2019, 2020, 2021, 2022, 2023, 2024, 2025]);
  assert.equal(pass.json.seasons[0].name, 'Origens da Ilha');
  assert.equal(pass.json.seasons[8].name, 'Horizonte Final');
  for (const s of pass.json.seasons) {
    assert.equal(s.rewards.length, 10);
    assert.equal(typeof s.progress, 'number');
    assert.ok(s.progress >= 0 && s.progress <= 10);
  }
  assert.equal(pass.json.seasons[0].progress, 1); // nível 1, temporada 2017

  const before = (await api('GET', '/api/player/profile', { token: user.token })).json;
  assert.equal(before.diamonds, 0);

  const claim1 = await api('POST', '/api/pass/claim', {
    token: user.token,
    body: { seasonId: 'S2017', level: 1 },
  });
  assert.equal(claim1.status, 200, JSON.stringify(claim1.json));
  assert.deepEqual(claim1.json.reward, { type: 'diamonds', amount: 25 });
  assert.equal(claim1.json.diamonds, 25);

  const dup = await api('POST', '/api/pass/claim', {
    token: user.token,
    body: { seasonId: 'S2017', level: 1 },
  });
  assert.equal(dup.status, 409);

  const high = await api('POST', '/api/pass/claim', {
    token: user.token,
    body: { seasonId: 'S2017', level: 10 },
  });
  assert.equal(high.status, 403);

  const badSeason = await api('POST', '/api/pass/claim', {
    token: user.token,
    body: { seasonId: 'S2099', level: 1 },
  });
  assert.equal(badSeason.status, 404);

  const classic = await api('POST', '/api/pass/claim', {
    token: user.token,
    body: { level: 1 },
  });
  assert.equal(classic.status, 200, JSON.stringify(classic.json));
  assert.deepEqual(classic.json.reward, { type: 'diamonds', amount: 30 });
  assert.equal(classic.json.diamonds, 55); // 25 + 30

  const classicDup = await api('POST', '/api/pass/claim', {
    token: user.token,
    body: { level: 1 },
  });
  assert.equal(classicDup.status, 409);

  const classicBad = await api('POST', '/api/pass/claim', {
    token: user.token,
    body: { level: 99 },
  });
  assert.equal(classicBad.status, 404);
});

test('ranking e perfil', async () => {
  const r = await api('GET', '/api/ranking?limit=50');
  assert.equal(r.status, 200);
  assert.ok(Array.isArray(r.json.ranking));
  assert.ok(r.json.ranking.length >= 3);
  assert.ok(r.json.ranking.some((u) => u.username === 'jogador1'));
  for (let i = 1; i < r.json.ranking.length; i += 1) {
    assert.ok(r.json.ranking[i - 1].rankPoints >= r.json.ranking[i].rankPoints);
  }

  const profile = await api('GET', '/api/player/profile', { token: jogador1.token });
  assert.equal(profile.status, 200);
  assert.equal(profile.json.username, 'jogador1');
  assert.equal(profile.json.rankTier, 'Bronze');
  assert.equal(profile.json.xpToNext, 100);
});

test('amigos: pedido, aceitar, duplicado 409, remover', async () => {
  const a = await register('amigoA');
  const b = await register('amigoB');

  const self = await api('POST', '/api/friends/request', { token: a.token, body: { username: 'amigoA' } });
  assert.equal(self.status, 400);

  const ghost = await api('POST', '/api/friends/request', { token: a.token, body: { username: 'fantasma' } });
  assert.equal(ghost.status, 404);

  const req = await api('POST', '/api/friends/request', { token: a.token, body: { username: 'amigoB' } });
  assert.equal(req.status, 200);

  const accept = await api('POST', `/api/friends/${a.user.id}/accept`, { token: b.token });
  assert.equal(accept.status, 200);

  const listA = await api('GET', '/api/friends', { token: a.token });
  assert.equal(listA.status, 200);
  assert.equal(listA.json.friends.length, 1);
  assert.equal(listA.json.friends[0].username, 'amigoB');
  assert.equal(listA.json.friends[0].status, 'accepted');

  const dup = await api('POST', '/api/friends/request', { token: a.token, body: { username: 'amigoB' } });
  assert.equal(dup.status, 409);

  const del = await api('DELETE', `/api/friends/${b.user.id}`, { token: a.token });
  assert.equal(del.status, 200);

  const empty = await api('GET', '/api/friends', { token: a.token });
  assert.deepEqual(empty.json.friends, []);
});

test('staff: criar sem permissão 403, remover suporte 200, remover proprietário 403, remover a si mesmo 403', async () => {
  const noPerm = await api('POST', '/api/admin/staff', {
    token: jogador1.token,
    body: { username: 'suporteX', password: 'senha1234', role: 'suporte' },
  });
  assert.equal(noPerm.status, 403);

  const created = await api('POST', '/api/admin/staff', {
    token: owner.token,
    body: { username: 'suporte1', password: 'senha1234', role: 'suporte' },
  });
  assert.equal(created.status, 201, JSON.stringify(created.json));
  assert.equal(created.json.user.role, 'suporte');

  const delOther = await api('DELETE', `/api/admin/staff/${created.json.user.id}`, { token: owner.token });
  assert.equal(delOther.status, 200);

  const delOwner = await api('DELETE', `/api/admin/staff/${owner.user.id}`, { token: owner.token });
  assert.equal(delOwner.status, 403);

  const delSelf = await api('DELETE', `/api/admin/staff/${owner.user.id}`, { token: owner.token });
  assert.equal(delSelf.status, 403);

  const delMissing = await api('DELETE', '/api/admin/staff/99999', { token: owner.token });
  assert.equal(delMissing.status, 404);
});

test('manutenção: login jogador 503, staff loga', async () => {
  const mod = await api('POST', '/api/admin/staff', {
    token: owner.token,
    body: { username: 'mod1', password: 'senha1234', role: 'moderador' },
  });
  assert.equal(mod.status, 201);

  try {
    const on = await api('POST', '/api/admin/maintenance', { token: owner.token, body: { enabled: true } });
    assert.equal(on.status, 200);
    assert.equal(on.json.maintenance, true);

    const regBlocked = await api('POST', '/api/auth/register', {
      body: { username: 'bloqueado', displayName: 'bloqueado', password: 'senha1234' },
    });
    assert.equal(regBlocked.status, 503);

    const playerLogin = await login('jogador1');
    assert.equal(playerLogin.status, 503);
    assert.equal(playerLogin.json.error, 'maintenance');

    const staffLogin = await login('mod1');
    assert.equal(staffLogin.status, 200);
  } finally {
    const off = await api('POST', '/api/admin/maintenance', { token: owner.token, body: { enabled: false } });
    assert.equal(off.status, 200);
    assert.equal(off.json.maintenance, false);
  }

  const playerLogin = await login('jogador1');
  assert.equal(playerLogin.status, 200);

  const delMod = await api('DELETE', `/api/admin/staff/${mod.json.user.id}`, { token: owner.token });
  assert.equal(delMod.status, 200);
});

test('admin: ban/unban/verify/diamonds negativo/auditoria/backup', async () => {
  const target = await register('alvo1');
  const ban = await api('POST', `/api/admin/users/${target.user.id}/ban`, {
    token: owner.token,
    body: { reason: 'teste' },
  });
  assert.equal(ban.status, 200);
  assert.equal(ban.json.user.banned, true);

  const bannedLogin = await login('alvo1');
  assert.equal(bannedLogin.status, 403);

  const unban = await api('POST', `/api/admin/users/${target.user.id}/unban`, { token: owner.token, body: {} });
  assert.equal(unban.status, 200);
  assert.equal(unban.json.user.banned, false);

  const verify = await api('POST', `/api/admin/users/${target.user.id}/verify`, {
    token: owner.token,
    body: { verified: true },
  });
  assert.equal(verify.status, 200);
  assert.equal(verify.json.user.verified, true);

  const neg = await api('POST', `/api/admin/users/${target.user.id}/diamonds`, {
    token: owner.token,
    body: { amount: -50 },
  });
  assert.equal(neg.status, 200);
  assert.equal(neg.json.user.diamonds, 0); // não deixa negativo

  const auditRes = await api('GET', '/api/admin/audit', { token: owner.token });
  assert.equal(auditRes.status, 200);
  assert.ok(auditRes.json.audit.length > 0);
  assert.ok(auditRes.json.audit.some((a) => a.action === 'ban'));

  const backup = await api('POST', '/api/admin/backup', { token: owner.token, body: {} });
  assert.equal(backup.status, 200, JSON.stringify(backup.json));
  assert.ok(backup.json.file.startsWith('backup-'));

  const backups = await api('GET', '/api/admin/backups', { token: owner.token });
  assert.equal(backups.status, 200);
  assert.ok(backups.json.backups.includes(backup.json.file));

  const auditForbidden = await api('GET', '/api/admin/audit', { token: jogador1.token });
  assert.equal(auditForbidden.status, 403);
});

test('partida: fim por eliminação, recompensas da vitória persistidas', async () => {
  const user = await register('campeao');
  const created = await api('POST', '/api/matches/create', { token: user.token, body: { mode: 'solo' } });
  assert.equal(created.status, 201);
  const matchId = created.json.matchId;

  // WS falso: só precisa de send() + readyState para o manager.
  const received = [];
  const fakeWs = {
    readyState: 1,
    send: (s) => {
      try {
        received.push(JSON.parse(s.toString()));
      } catch {
        // ignora
      }
    },
  };
  const match = manager.joinMatch(matchId, { id: user.user.id, username: user.user.username }, fakeWs);
  assert.equal(match.players.size, 50);

  // O humano elimina os 49 bots com dano direto (validação de tiro já é
  // coberta pelo caminho handleShoot; aqui força o fim da partida).
  const human = match.players.get(`user-${user.user.id}`);
  for (const p of [...match.players.values()]) {
    if (p.isBot && p.alive) manager.applyDamage(match, p, 500, human);
  }
  assert.equal(match.ended, true);

  const ended = received.find((m) => m.type === 'match_ended');
  assert.ok(ended, 'match_ended não recebido');
  assert.equal(ended.placement, 1);
  assert.equal(ended.kills, 49);
  assert.equal(ended.xp, 50 + 49 * 25 + 200); // participação + kills + vitória
  assert.equal(ended.diamonds, 49 * 5 + 50);
  assert.equal(ended.rankPoints, 49 * 3 + 30 + 10); // kills + vitória + top 10

  const profile = await api('GET', '/api/player/profile', { token: user.token });
  assert.equal(profile.json.xp, 1475);
  assert.equal(profile.json.level, 5); // 1000 XP = nível 5
  assert.equal(profile.json.diamonds, 295);
  assert.equal(profile.json.rankPoints, 187);
  assert.equal(profile.json.kills, 49);
  assert.equal(profile.json.wins, 1);
  assert.equal(profile.json.matches, 1);

  const detail = await api('GET', `/api/matches/${matchId}`, { token: user.token });
  assert.equal(detail.status, 200);
  assert.equal(detail.json.status, 'ended');
  assert.equal(detail.json.winnerId, user.user.id);
  assert.equal(detail.json.players.length, 1);
  assert.equal(detail.json.players[0].placement, 1);

  const history = await api('GET', '/api/player/history', { token: user.token });
  assert.equal(history.json.history.length, 1);
  assert.equal(history.json.history[0].placement, 1);
});

test('websocket: conectar, join, match_state chega; teletransporte rejeitado', async () => {
  const user = await register('guerreiro');
  const created = await api('POST', '/api/matches/create', { token: user.token, body: { mode: 'solo' } });
  assert.equal(created.status, 201);
  const matchId = created.json.matchId;

  const ws = new WebSocket(`${base.replace('http', 'ws')}/ws?token=${user.token}`);
  // Coleta mensagens desde a construção: o servidor envia "connected"
  // imediatamente, possivelmente antes do evento "open" do cliente.
  const received = [];
  ws.on('message', (d) => {
    try {
      received.push(JSON.parse(d.toString()));
    } catch {
      // ignora frames não-JSON
    }
  });
  const waitForBuffered = (predicate, timeoutMs = 10000) =>
    new Promise((resolve, reject) => {
      const start = Date.now();
      const check = () => {
        const found = received.find(predicate);
        if (found) return resolve(found);
        if (Date.now() - start > timeoutMs) return reject(new Error('timeout aguardando mensagem WS'));
        return setTimeout(check, 25);
      };
      check();
    });
  try {
    await new Promise((resolve, reject) => {
      ws.on('open', resolve);
      ws.on('error', reject);
    });
    const connected = await waitForBuffered((m) => m.type === 'connected');
    assert.equal(connected.userId, user.user.id);
    assert.equal(connected.username, 'guerreiro');

    ws.send(JSON.stringify({ type: 'join', matchId }));
    const state = await waitForBuffered((m) => m.type === 'match_state');
    assert.equal(state.players.length, 50); // 1 humano + 49 bots
    assert.equal(state.vehicles.length, 3);
    assert.ok(['waiting', 'plane', 'falling', 'playing'].includes(state.phase));
    assert.ok(state.players.some((p) => p.username === 'guerreiro'));
    assert.ok(state.players.some((p) => p.username === 'Bot-1'));
    assert.equal(typeof state.zone.radius, 'number');

    // Teletransporte: spawn é dentro de ±250m; pular para 9999m deve ser rejeitado.
    ws.send(JSON.stringify({ type: 'move', x: 9999, y: 0, z: 9999, rotY: 0 }));
    const tpErr = await waitForBuffered((m) => m.type === 'error' && m.code === 'teleport_rejected');
    assert.equal(tpErr.code, 'teleport_rejected');

    const list = await api('GET', '/api/matches', { token: user.token });
    assert.equal(list.status, 200);
    assert.ok(list.json.matches.some((m) => m.id === matchId));

    const history = await api('GET', '/api/player/history', { token: user.token });
    assert.equal(history.status, 200);
    assert.deepEqual(history.json.history, []);
  } finally {
    ws.close();
  }
});
