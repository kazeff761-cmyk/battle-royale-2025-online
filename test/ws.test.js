'use strict';
/**
 * Testes WebSocket + motor de partida (servidor real, DB temporário, porta 3212).
 * Cobre: handshake com token, join, avião, loot, drop, movimento, anticheat
 * (teleporte), tiro autoritativo, morte, zona, anúncio via WS, cadência de
 * tiro (rate limit + kick) e fim da partida com persistência.
 */
const test = require('node:test');
const assert = require('node:assert/strict');
const { startTestServer, api, register } = require('./helpers');

let srv;
let ownerToken;
let alice; let bob; let carol;
let matchId;

class WSClient {
  constructor(url) {
    this.ws = new WebSocket(url);
    this.msgs = [];
    this.closed = false;
    this.ws.addEventListener('message', (ev) => {
      try { this.msgs.push(JSON.parse(ev.data.toString())); } catch { /* ignore */ }
    });
    this.ws.addEventListener('close', () => { this.closed = true; });
  }

  open() {
    return new Promise((resolve, reject) => {
      this.ws.addEventListener('open', resolve, { once: true });
      this.ws.addEventListener('error', reject, { once: true });
    });
  }

  send(obj) { this.ws.send(JSON.stringify(obj)); }

  find(pred) { return this.msgs.find(pred); }

  async waitFor(pred, timeoutMs = 15000, label = 'mensagem') {
    const deadline = Date.now() + timeoutMs;
    while (Date.now() < deadline) {
      const m = this.find(pred);
      if (m) return m;
      if (this.closed && !this.find(pred)) throw new Error(`WS fechou antes de receber: ${label}`);
      await new Promise((r) => setTimeout(r, 100));
    }
    throw new Error(`timeout esperando ${label} (${timeoutMs}ms). Recebidas: ${JSON.stringify(this.msgs.map((m) => m.type))}`);
  }

  close() { try { this.ws.close(); } catch { /* ignore */ } }
}

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

test.before(async () => {
  srv = await startTestServer(3212);
  await api(srv.base, 'POST', '/api/setup/owner', { username: 'dono', password: 'senha1234' }, null, { 'x-setup-key': 'test-setup-key' });
  const login = await api(srv.base, 'POST', '/api/auth/login', { username: 'dono', password: 'senha1234' });
  ownerToken = login.json.token;
  alice = await register(srv.base, 'alice');
  bob = await register(srv.base, 'bob');
  carol = await register(srv.base, 'carol');
});
test.after(() => srv.stop());

test('WS: join, avião, loot, drop, tiro, morte, zona e fim da partida', { timeout: 180000 }, async () => {
  const created = await api(srv.base, 'POST', '/api/matches/create', { mode: 'solo' }, alice.token);
  assert.equal(created.status, 201);
  matchId = created.json.matchId;

  const A = new WSClient(`ws://127.0.0.1:3212/ws?token=${alice.token}`);
  const B = new WSClient(`ws://127.0.0.1:3212/ws?token=${bob.token}`);
  await A.open();
  await B.open();
  await A.waitFor((m) => m.type === 'connected', 5000, 'connected A');
  await B.waitFor((m) => m.type === 'connected', 5000, 'connected B');
  A.send({ type: 'join', matchId, username: 'alice' });
  B.send({ type: 'join', matchId, username: 'bob' });
  await A.waitFor((m) => m.type === 'match:joined', 5000, 'match:joined');
  const plane = await A.waitFor((m) => m.type === 'plane', 15000, 'plane');
  assert.ok(plane.from && plane.to);
  const spawned = await A.waitFor((m) => m.type === 'loot:spawned', 5000, 'loot:spawned');
  assert.ok(spawned.loot.length >= 50, `loot esperado >=50, veio ${spawned.loot.length}`);
  const weaponLoot = spawned.loot.find((l) => l.kind === 'weapon');
  assert.ok(weaponLoot, 'nenhum loot de arma no spawn');

  // A e B caem no mesmo ponto do loot de arma.
  A.send({ type: 'drop', x: weaponLoot.x, z: weaponLoot.z });
  B.send({ type: 'drop', x: weaponLoot.x, z: weaponLoot.z });
  await sleep(500);
  A.send({ type: 'loot', lootId: weaponLoot.lootId });
  const taken = await A.waitFor((m) => m.type === 'loot:taken', 5000, 'loot:taken');
  assert.ok(taken.effect.startsWith('weapon:'));
  const myWeapon = taken.weapon;
  assert.ok(['rifle', 'smg', 'shotgun', 'sniper'].includes(myWeapon));

  // Movimento válido: B vê A se mover.
  await sleep(600);
  A.send({ type: 'move', x: weaponLoot.x + 5, y: 0, z: weaponLoot.z, rotY: 0 });
  const moved = await B.waitFor((m) => m.type === 'player:moved' && m.id === String(alice.player.id) && m.x === weaponLoot.x + 5, 5000, 'player:moved');
  assert.equal(moved.x, weaponLoot.x + 5);

  // Anticheat: teleporte para o canto oposto é rejeitado.
  const farX = weaponLoot.x < 400 ? 750 : 50;
  const farZ = weaponLoot.z < 400 ? 750 : 50;
  A.send({ type: 'move', x: farX, y: 0, z: farZ, rotY: 0 });
  const tpErr = await A.waitFor((m) => m.type === 'error' && m.code === 'teleport_rejected', 5000, 'teleport_rejected');
  assert.ok(tpErr.message.includes('teleporte'));

  // Tiro autoritativo: A atira em B (mesma posição) até matar.
  const dmgPerShot = { rifle: 24, smg: 16, shotgun: 40, sniper: 80 }[myWeapon];
  const shotsNeeded = Math.ceil(100 / dmgPerShot);
  for (let i = 0; i < shotsNeeded; i++) {
    A.send({ type: 'shoot', targetId: String(bob.player.id), weaponId: myWeapon });
    await sleep(250);
  }
  const hit = await A.waitFor((m) => m.type === 'player:hit' && m.targetId === String(bob.player.id), 5000, 'player:hit');
  assert.ok(hit.hp < 100);
  const died = await A.waitFor(
    (m) => m.type === 'player:died' && m.id === String(bob.player.id), 10000, 'player:died',
  );
  assert.equal(died.killerId, String(alice.player.id));

  // Zona encolhe (fases de 5s neste servidor de teste).
  const zone = await A.waitFor((m) => m.type === 'zone' && m.phase >= 1, 20000, 'zone phase>=1');
  assert.ok(zone.radius < 400);

  // Anúncio do admin chega por WS.
  await api(srv.base, 'POST', '/api/admin/announcements', { message: 'Aviso WS de teste' }, ownerToken);
  const ann = await A.waitFor((m) => m.type === 'announcement' && m.message === 'Aviso WS de teste', 5000, 'announcement');
  assert.ok(ann);

  // Fim da partida: bots se enfrentam + zona; A recebe o resultado.
  const ended = await A.waitFor((m) => m.type === 'match:ended', 120000, 'match:ended');
  assert.ok(ended.placement >= 1 && ended.placement <= 6);
  assert.ok(ended.xpEarned >= 50);
  assert.equal(ended.kills >= 1, true);
  const endedB = await B.waitFor((m) => m.type === 'match:ended', 5000, 'match:ended (B)');
  assert.ok(endedB.placement > 1);

  // Persistência: histórico + XP de Alice.
  const hist = await api(srv.base, 'GET', '/api/player/history', undefined, alice.token);
  const mine = hist.json.history.find((h) => String(h.matchId) === String(matchId));
  assert.ok(mine, 'partida não apareceu no histórico');
  assert.ok(mine.xpEarned > 0);
  const profile = await api(srv.base, 'GET', '/api/player/profile', undefined, alice.token);
  assert.ok(profile.json.player.xp > 0);
  assert.ok(profile.json.player.kills >= 1);
  assert.equal(profile.json.player.matches, 1);

  // Anticheat registrado em auditoria.
  const audit = await api(srv.base, 'GET', '/api/admin/audit?limit=100', undefined, ownerToken);
  assert.ok(audit.json.audit.some((a) => a.action === 'anticheat_teleport'));

  A.close();
  B.close();
});

test('WS: cadência de tiro — 5 violações = kick', { timeout: 60000 }, async () => {
  const created = await api(srv.base, 'POST', '/api/matches/create', { mode: 'solo' }, carol.token);
  const m2 = created.json.matchId;
  const C = new WSClient(`ws://127.0.0.1:3212/ws?token=${carol.token}`);
  await C.open();
  C.send({ type: 'join', matchId: m2, username: 'carol' });
  await C.waitFor((m) => m.type === 'plane', 15000, 'plane (match2)');
  const spawned = C.find((m) => m.type === 'loot:spawned');
  const weaponLoot = spawned.loot.find((l) => l.kind === 'weapon');
  C.send({ type: 'drop', x: weaponLoot.x, z: weaponLoot.z });
  await sleep(500);
  C.send({ type: 'loot', lootId: weaponLoot.lootId });
  const taken = await C.waitFor((m) => m.type === 'loot:taken', 5000, 'loot:taken (C)');
  // 6 tiros instantâneos num alvo distante: o 1º passa na cadência (e falha
  // no alcance), os 5 seguintes violam a cadência -> kick.
  for (let i = 0; i < 6; i++) {
    C.send({ type: 'shoot', targetId: 'bot-0', weaponId: taken.weapon });
  }
  const rateErr = await C.waitFor((m) => m.type === 'error' && m.code === 'rate_limited', 5000, 'rate_limited');
  assert.ok(rateErr);
  const deadline = Date.now() + 10000;
  while (Date.now() < deadline && !C.closed) await sleep(100);
  assert.ok(C.closed, 'esperava kick (WS fechado) após 5 violações de cadência');
  C.close();
});

test('WS: token inválido é rejeitado no upgrade', async () => {
  const bad = new WSClient('ws://127.0.0.1:3212/ws?token=invalido');
  const deadline = Date.now() + 5000;
  let errored = false;
  bad.ws.addEventListener('error', () => { errored = true; });
  while (Date.now() < deadline && !bad.closed && !errored) await sleep(100);
  assert.ok(bad.closed || errored, 'WS com token inválido deveria ser rejeitado');
  bad.close();
});
