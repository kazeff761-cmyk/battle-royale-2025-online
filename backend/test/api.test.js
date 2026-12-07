'use strict';
/**
 * Testes HTTP da API (servidor real, DB temporário, porta 3211).
 * Cobre: health/status, setup do proprietário, auth, perfil, loja,
 * passe, amigos, partidas HTTP, ranking, temporada, histórico e
 * todas as rotas admin + permissões por cargo.
 */
const test = require('node:test');
const assert = require('node:assert/strict');
const { startTestServer, api, register } = require('./helpers');

let srv;
let ownerToken; let adminToken; let modToken; let supToken;
let alice; let bob; // {token, player}
let matchId;

test.before(async () => { srv = await startTestServer(3211); });
test.after(() => srv.stop());

test('health e status', async () => {
  const h = await api(srv.base, 'GET', '/health');
  assert.equal(h.status, 200);
  assert.equal(h.json.ok, true);
  const s = await api(srv.base, 'GET', '/api/status');
  assert.equal(s.status, 200);
  assert.equal(s.json.maintenance, false);
  assert.equal(s.json.season.id, 'T1');
  const season = await api(srv.base, 'GET', '/api/season');
  assert.equal(season.json.id, 'T1');
  assert.match(season.json.name, /Temporada 1/);
});

test('setup do proprietário: cria uma vez, segunda vez 409', async () => {
  const r1 = await api(srv.base, 'POST', '/api/setup/owner', { username: 'dono', password: 'senha1234' }, null, { 'x-setup-key': 'test-setup-key' });
  assert.equal(r1.status, 201);
  const bad = await api(srv.base, 'POST', '/api/setup/owner', { username: 'outro', password: 'senha1234' }, null, { 'x-setup-key': 'chave-errada' });
  assert.equal(bad.status, 403);
  const r2 = await api(srv.base, 'POST', '/api/setup/owner', { username: 'dono2', password: 'senha1234' }, null, { 'x-setup-key': 'test-setup-key' });
  assert.equal(r2.status, 409);
  const login = await api(srv.base, 'POST', '/api/auth/login', { username: 'dono', password: 'senha1234' });
  assert.equal(login.status, 200);
  ownerToken = login.json.token;
  assert.equal(login.json.player.role, 'proprietario');
});

test('registro e login de jogadores', async () => {
  alice = await register(srv.base, 'alice');
  bob = await register(srv.base, 'bob');
  assert.equal(alice.player.role, 'jogador');
  assert.equal(alice.player.level, 1);
  assert.equal(alice.player.rankTier, 'Bronze III');
  assert.equal(alice.player.diamonds, 0);
  const dup = await api(srv.base, 'POST', '/api/auth/register', { username: 'alice', password: 'senha1234' });
  assert.equal(dup.status, 400);
  const short = await api(srv.base, 'POST', '/api/auth/register', { username: 'ab', password: 'senha1234' });
  assert.equal(short.status, 400);
  const wrong = await api(srv.base, 'POST', '/api/auth/login', { username: 'alice', password: 'errada123' });
  assert.equal(wrong.status, 401);
  const noAuth = await api(srv.base, 'GET', '/api/player/profile');
  assert.equal(noAuth.status, 401);
  const badToken = await api(srv.base, 'GET', '/api/player/profile', undefined, 'token-invalido');
  assert.equal(badToken.status, 401);
});

test('perfil: ler e trocar displayName', async () => {
  const p = await api(srv.base, 'GET', '/api/player/profile', undefined, alice.token);
  assert.equal(p.json.player.username, 'alice');
  const up = await api(srv.base, 'PATCH', '/api/player/profile', { displayName: 'Alice Pro' }, alice.token);
  assert.equal(up.status, 200);
  assert.equal(up.json.player.displayName, 'Alice Pro');
});

test('loja: catálogo, 402 sem diamantes, compra, 409 duplicada, equipar', async () => {
  const shop = await api(srv.base, 'GET', '/api/shop', undefined, alice.token);
  assert.equal(shop.status, 200);
  assert.ok(shop.json.items.length >= 12);
  const lobo = shop.json.items.find((i) => i.id === 'skin-lobo');
  assert.equal(lobo.price, 300);
  const poor = await api(srv.base, 'POST', '/api/shop/buy', { itemId: 'skin-lobo' }, alice.token);
  assert.equal(poor.status, 402);
  assert.equal(poor.json.error, 'insufficient_diamonds');
  // Admin dá diamantes.
  const grant = await api(srv.base, 'POST', `/api/admin/players/${alice.player.id}/diamonds`, { delta: 2000, reason: 'teste' }, ownerToken);
  assert.equal(grant.status, 200);
  assert.equal(grant.json.player.diamonds, 2000);
  const buy = await api(srv.base, 'POST', '/api/shop/buy', { itemId: 'skin-lobo' }, alice.token);
  assert.equal(buy.status, 200);
  assert.equal(buy.json.player.diamonds, 1700);
  const dup = await api(srv.base, 'POST', '/api/shop/buy', { itemId: 'skin-lobo' }, alice.token);
  assert.equal(dup.status, 409);
  const inv = await api(srv.base, 'GET', '/api/player/inventory', undefined, alice.token);
  assert.ok(inv.json.inventory.some((i) => i.id === 'skin-lobo'));
  const equip = await api(srv.base, 'POST', '/api/player/equip', { itemId: 'skin-lobo', slot: 'skin' }, alice.token);
  assert.equal(equip.status, 200);
  assert.equal(equip.json.equipped.skin, 'skin-lobo');
  const wrongSlot = await api(srv.base, 'POST', '/api/player/equip', { itemId: 'skin-lobo', slot: 'arma' }, alice.token);
  assert.equal(wrongSlot.status, 400);
  const notOwned = await api(srv.base, 'POST', '/api/player/equip', { itemId: 'arma-ak', slot: 'arma' }, alice.token);
  assert.equal(notOwned.status, 403);
});

test('passe: ver, resgatar nível 1, 409 duplicado, 403 nível alto', async () => {
  const pass = await api(srv.base, 'GET', '/api/pass', undefined, alice.token);
  assert.equal(pass.json.level, 1);
  assert.ok(pass.json.rewards.length >= 30);
  assert.deepEqual(pass.json.claimed, []);
  const claim = await api(srv.base, 'POST', '/api/pass/claim', { level: 1 }, alice.token);
  assert.equal(claim.status, 200);
  assert.equal(claim.json.reward.type, 'diamonds');
  assert.equal(claim.json.player.diamonds, 1725); // 1700 + 25
  const dup = await api(srv.base, 'POST', '/api/pass/claim', { level: 1 }, alice.token);
  assert.equal(dup.status, 409);
  const high = await api(srv.base, 'POST', '/api/pass/claim', { level: 30 }, alice.token);
  assert.equal(high.status, 403);
});

test('hall das temporadas: listar 9 passes, resgatar, 409, 403, 404', async () => {
  const shop = await api(srv.base, 'GET', '/api/shop', undefined, bob.token);
  const shopIds = shop.json.items.map((i) => i.id);
  const pass = await api(srv.base, 'GET', '/api/pass', undefined, bob.token);
  assert.equal(pass.status, 200);
  assert.equal(pass.json.seasons.length, 9);
  assert.deepEqual(pass.json.seasons.map((s) => s.year), [2017, 2018, 2019, 2020, 2021, 2022, 2023, 2024, 2025]);
  assert.ok(pass.json.seasons.every((s) => s.rewards.length === 10));
  // Jogador nível 1: liberou 1 nível da temporada 2017, nenhum das outras.
  assert.equal(pass.json.seasons[0].level, 1);
  assert.equal(pass.json.seasons[1].level, 0);
  assert.equal(pass.json.seasons[8].level, 0);
  // Recompensas usam só diamantes e os itens do catálogo do servidor.
  for (const s of pass.json.seasons) {
    for (const r of s.rewards) {
      assert.ok(r.type === 'diamonds' || r.type === 'item');
      assert.equal(r.globalLevel, (s.year - 2017) * 10 + r.level);
      if (r.type === 'diamonds') assert.ok(r.amount > 0);
      if (r.type === 'item') assert.ok(shopIds.includes(r.itemId), `item ${r.itemId} fora do catálogo`);
    }
  }
  assert.equal(pass.json.seasons[0].rewards[4].type, 'item');
  assert.equal(pass.json.seasons[0].rewards[4].itemId, 'skin-selva');
  // Resgatar nível 1 de 2017 (25 diamantes) e tentar de novo (409).
  const claim = await api(srv.base, 'POST', '/api/pass/claim', { seasonId: 'S2017', level: 1 }, bob.token);
  assert.equal(claim.status, 200);
  assert.equal(claim.json.reward.type, 'diamonds');
  assert.equal(claim.json.reward.amount, 25);
  assert.equal(claim.json.reward.seasonId, 'S2017');
  assert.equal(claim.json.player.diamonds, 25);
  const dup = await api(srv.base, 'POST', '/api/pass/claim', { seasonId: 'S2017', level: 1 }, bob.token);
  assert.equal(dup.status, 409);
  // Nível 2 de 2017 e nível 1 de 2025: jogador nível 1 não alcançou (403).
  const high = await api(srv.base, 'POST', '/api/pass/claim', { seasonId: 'S2017', level: 2 }, bob.token);
  assert.equal(high.status, 403);
  const far = await api(srv.base, 'POST', '/api/pass/claim', { seasonId: 'S2025', level: 1 }, bob.token);
  assert.equal(far.status, 403);
  // Temporada inexistente (404) e nível fora da temporada (404).
  const bad = await api(srv.base, 'POST', '/api/pass/claim', { seasonId: 'S9999', level: 1 }, bob.token);
  assert.equal(bad.status, 404);
  const badLevel = await api(srv.base, 'POST', '/api/pass/claim', { seasonId: 'S2017', level: 11 }, bob.token);
  assert.equal(badLevel.status, 404);
  // O passe clássico continua igual (compatibilidade).
  const legacy = await api(srv.base, 'GET', '/api/pass', undefined, bob.token);
  assert.ok(legacy.json.rewards.length >= 30);
  assert.deepEqual(legacy.json.seasons[0].claimed, [1]);
});

test('amigos: pedido, duplicado 409, aceitar, listar, excluir', async () => {
  const req1 = await api(srv.base, 'POST', '/api/friends/request', { username: 'bob' }, alice.token);
  assert.equal(req1.status, 201);
  assert.equal(req1.json.friendship.status, 'pending');
  const fid = req1.json.friendship.id;
  const dup = await api(srv.base, 'POST', '/api/friends/request', { username: 'bob' }, alice.token);
  assert.equal(dup.status, 409);
  const self = await api(srv.base, 'POST', '/api/friends/request', { username: 'alice' }, alice.token);
  assert.equal(self.status, 400);
  const ghost = await api(srv.base, 'POST', '/api/friends/request', { username: 'ninguem' }, alice.token);
  assert.equal(ghost.status, 404);
  const accept = await api(srv.base, 'POST', `/api/friends/${fid}/accept`, undefined, bob.token);
  assert.equal(accept.status, 200);
  assert.equal(accept.json.friendship.status, 'accepted');
  const list = await api(srv.base, 'GET', '/api/friends', undefined, alice.token);
  assert.ok(list.json.friends.some((f) => f.friend.username === 'bob' && f.status === 'accepted'));
  const del = await api(srv.base, 'DELETE', `/api/friends/${fid}`, undefined, alice.token);
  assert.equal(del.status, 200);
  const list2 = await api(srv.base, 'GET', '/api/friends', undefined, alice.token);
  assert.equal(list2.json.friends.length, 0);
});

test('partidas HTTP: criar, ler, listar; ranking; histórico vazio', async () => {
  const bad = await api(srv.base, 'POST', '/api/matches/create', { mode: 'x' }, alice.token);
  assert.equal(bad.status, 400);
  const created = await api(srv.base, 'POST', '/api/matches/create', { mode: 'solo' }, alice.token);
  assert.equal(created.status, 201);
  assert.equal(created.json.status, 'lobby');
  matchId = created.json.matchId;
  const one = await api(srv.base, 'GET', `/api/matches/${matchId}`, undefined, alice.token);
  assert.equal(one.status, 200);
  assert.equal(one.json.match.mode, 'solo');
  const mine = await api(srv.base, 'GET', '/api/matches', undefined, alice.token);
  assert.ok(mine.json.matches.some((m) => String(m.id) === String(matchId)));
  const rank = await api(srv.base, 'GET', '/api/ranking?limit=50');
  assert.equal(rank.status, 200);
  assert.ok(rank.json.ranking.length >= 2);
  assert.equal(rank.json.ranking[0].rank, 1);
  const hist = await api(srv.base, 'GET', '/api/player/history', undefined, alice.token);
  assert.deepEqual(hist.json.history, []);
});

test('admin: equipe, permissões por cargo e banimento', async () => {
  // Proprietário cria administrador.
  const mkAdmin = await api(srv.base, 'POST', '/api/admin/staff', { username: 'admin1', password: 'senha1234', role: 'administrador' }, ownerToken);
  assert.equal(mkAdmin.status, 201);
  const adminLogin = await api(srv.base, 'POST', '/api/auth/login', { username: 'admin1', password: 'senha1234' });
  adminToken = adminLogin.json.token;
  // Administrador cria moderador, mas NÃO outro administrador.
  const mkMod = await api(srv.base, 'POST', '/api/admin/staff', { username: 'mod1', password: 'senha1234', role: 'moderador' }, adminToken);
  assert.equal(mkMod.status, 201);
  const mkAdmin2 = await api(srv.base, 'POST', '/api/admin/staff', { username: 'admin2', password: 'senha1234', role: 'administrador' }, adminToken);
  assert.equal(mkAdmin2.status, 403);
  const modLogin = await api(srv.base, 'POST', '/api/auth/login', { username: 'mod1', password: 'senha1234' });
  modToken = modLogin.json.token;
  // Suporte: só leitura.
  const mkSup = await api(srv.base, 'POST', '/api/admin/staff', { username: 'sup1', password: 'senha1234', role: 'suporte' }, ownerToken);
  assert.equal(mkSup.status, 201);
  const supLogin = await api(srv.base, 'POST', '/api/auth/login', { username: 'sup1', password: 'senha1234' });
  supToken = supLogin.json.token;
  const supRead = await api(srv.base, 'GET', '/api/admin/players', undefined, supToken);
  assert.equal(supRead.status, 200);
  const supBan = await api(srv.base, 'POST', `/api/admin/players/${alice.player.id}/ban`, { reason: 'x' }, supToken);
  assert.equal(supBan.status, 403);
  const supDiamonds = await api(srv.base, 'POST', `/api/admin/players/${alice.player.id}/diamonds`, { delta: 1 }, supToken);
  assert.equal(supDiamonds.status, 403);
  // Remover conta de equipe: proprietário remove o suporte; remover o próprio dono é proibido.
  const rmSup = await api(srv.base, 'DELETE', `/api/admin/staff/${supLogin.json.player.id}`, undefined, ownerToken);
  assert.equal(rmSup.status, 200);
  const staffList = await api(srv.base, 'GET', '/api/admin/staff', undefined, ownerToken);
  const ownerEntry = staffList.json.staff.find((s) => s.role === 'proprietario');
  const rmOwner = await api(srv.base, 'DELETE', `/api/admin/staff/${ownerEntry.id}`, undefined, ownerToken);
  assert.equal(rmOwner.status, 403);
  // Jogador comum não entra no admin.
  const playerAdmin = await api(srv.base, 'GET', '/api/admin/players', undefined, alice.token);
  assert.equal(playerAdmin.status, 403);
  // Moderador bane e desbane; login de banido dá 403.
  const ban = await api(srv.base, 'POST', `/api/admin/players/${alice.player.id}/ban`, { reason: 'teste de ban' }, modToken);
  assert.equal(ban.status, 200);
  const bannedLogin = await api(srv.base, 'POST', '/api/auth/login', { username: 'alice', password: 'senha1234' });
  assert.equal(bannedLogin.status, 403);
  assert.equal(bannedLogin.json.error, 'banned');
  const unban = await api(srv.base, 'POST', `/api/admin/players/${alice.player.id}/unban`, undefined, modToken);
  assert.equal(unban.status, 200);
  const loginAgain = await api(srv.base, 'POST', '/api/auth/login', { username: 'alice', password: 'senha1234' });
  assert.equal(loginAgain.status, 200);
  alice.token = loginAgain.json.token;
});

test('admin: rank, verificado, grant-item, criar item, avisos, manutenção', async () => {
  const rank = await api(srv.base, 'POST', `/api/admin/players/${alice.player.id}/rank`, { rankPoints: 1500 }, adminToken);
  assert.equal(rank.status, 200);
  assert.equal(rank.json.player.rankTier, 'Diamante III');
  const ver = await api(srv.base, 'POST', `/api/admin/players/${alice.player.id}/verified`, { verified: true }, adminToken);
  assert.equal(ver.status, 200);
  assert.equal(ver.json.verified, true);
  const grantItem = await api(srv.base, 'POST', `/api/admin/players/${alice.player.id}/grant-item`, { itemId: 'arma-ak' }, adminToken);
  assert.equal(grantItem.status, 200);
  const inv = await api(srv.base, 'GET', '/api/player/inventory', undefined, alice.token);
  assert.ok(inv.json.inventory.some((i) => i.id === 'arma-ak'));
  const newItem = await api(srv.base, 'POST', '/api/admin/items', { id: 'skin-teste', name: 'Skin Teste', type: 'skin', price: 10, rarity: 'Comum' }, adminToken);
  assert.equal(newItem.status, 200);
  const shop = await api(srv.base, 'GET', '/api/shop', undefined, alice.token);
  assert.ok(shop.json.items.some((i) => i.id === 'skin-teste'));
  const notice = await api(srv.base, 'POST', '/api/admin/announcements', { message: 'Aviso de teste do servidor' }, modToken);
  assert.equal(notice.status, 201);
  const status = await api(srv.base, 'GET', '/api/status');
  assert.ok(status.json.announcements.some((a) => a.message === 'Aviso de teste do servidor'));
  // Manutenção bloqueia jogador, mas não a equipe.
  const on = await api(srv.base, 'POST', '/api/admin/maintenance', { enabled: true, message: 'em obras' }, adminToken);
  assert.equal(on.status, 200);
  const stOn = await api(srv.base, 'GET', '/api/status');
  assert.equal(stOn.json.maintenance, true);
  const blocked = await api(srv.base, 'GET', '/api/player/profile', undefined, alice.token);
  assert.equal(blocked.status, 503);
  const off = await api(srv.base, 'POST', '/api/admin/maintenance', { enabled: false, message: '' }, adminToken);
  assert.equal(off.status, 200);
  const unblocked = await api(srv.base, 'GET', '/api/player/profile', undefined, alice.token);
  assert.equal(unblocked.status, 200);
});

test('admin: auditoria, backup (só proprietário) e lista de partidas', async () => {
  const audit = await api(srv.base, 'GET', '/api/admin/audit?limit=100', undefined, ownerToken);
  assert.equal(audit.status, 200);
  const actions = audit.json.audit.map((a) => a.action);
  for (const expected of ['shop_buy', 'diamonds_grant', 'ban', 'unban', 'rank_set', 'verified_grant', 'grant_item', 'announcement_create', 'maintenance_on', 'staff_remove']) {
    assert.ok(actions.includes(expected), `auditoria sem a ação ${expected}`);
  }
  const staff = await api(srv.base, 'GET', '/api/admin/staff', undefined, ownerToken);
  assert.ok(staff.json.staff.length >= 3);
  const matches = await api(srv.base, 'GET', '/api/admin/matches', undefined, modToken);
  assert.equal(matches.status, 200);
  assert.ok(matches.json.matches.some((m) => String(m.id) === String(matchId)));
  const backupAdmin = await api(srv.base, 'GET', '/api/admin/backup', undefined, adminToken);
  assert.equal(backupAdmin.status, 403);
  const backup = await fetch(`${srv.base}/api/admin/backup`, { headers: { authorization: `Bearer ${ownerToken}` } });
  assert.equal(backup.status, 200);
  const buf = Buffer.from(await backup.arrayBuffer());
  assert.ok(buf.length > 1000, 'backup vazio demais');
  assert.equal(buf.slice(0, 6).toString(), 'SQLite');
});
