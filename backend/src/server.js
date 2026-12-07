'use strict';

const http = require('http');
const fs = require('fs');
const path = require('path');
const express = require('express');
const { WebSocketServer } = require('ws');
const {
  initDb,
  getSetting,
  setSetting,
  audit,
  publicUser,
  getUserByUsername,
  getUserById,
  getEquipped,
} = require('./db');
const {
  signToken,
  verifyToken,
  hashPassword,
  checkPassword,
  authRequired,
  requireMinRole,
  requireRole,
  STAFF_ROLES,
} = require('./auth');
const { levelFromXp, xpToNext, rankTier } = require('./rank');
const { MatchManager } = require('./game');
const {
  ITEMS,
  SEASONS,
  CLASSIC_PASS_LEVELS,
  CLASSIC_SEASON_ID,
  classicPassReward,
  hallPassReward,
} = require('./data');

const DEFAULT_SETUP_KEY = 'change-me-setup-key';

function err(res, status, code, message) {
  return res.status(status).json({ error: code, message });
}

function isMaintenance(db) {
  return getSetting(db, 'maintenance') === '1';
}

function maintenanceBlock(db, role) {
  return isMaintenance(db) && role === 'jogador';
}

function validUsername(username) {
  return typeof username === 'string' && /^[A-Za-z0-9_]{3,20}$/.test(username);
}

function profileOf(db, row) {
  const p = publicUser(row);
  p.xpToNext = xpToNext(row.xp);
  p.rankTier = rankTier(row.rankPoints);
  return p;
}

// ---------- rate limiting em memória ----------
function rateLimit({ windowMs, max }) {
  const buckets = new Map();
  return (req, res, next) => {
    const ip = req.ip || req.socket.remoteAddress || 'unknown';
    const now = Date.now();
    let bucket = buckets.get(ip);
    if (!bucket || now > bucket.resetAt) {
      bucket = { count: 0, resetAt: now + windowMs };
      buckets.set(ip, bucket);
    }
    bucket.count += 1;
    if (bucket.count > max) {
      return err(res, 429, 'rate_limited', 'Muitas requisições. Tente novamente em instantes.');
    }
    return next();
  };
}

const authLimiter = rateLimit({ windowMs: 60 * 1000, max: 100 });
const generalLimiter = rateLimit({ windowMs: 60 * 1000, max: 300 });

function createApp(db, manager) {
  const app = express();
  app.disable('x-powered-by');
  app.use((req, res, next) => {
    res.setHeader('Access-Control-Allow-Origin', '*');
    res.setHeader('Access-Control-Allow-Headers', 'Content-Type, Authorization, x-setup-key');
    res.setHeader('Access-Control-Allow-Methods', 'GET, POST, DELETE, OPTIONS');
    if (req.method === 'OPTIONS') return res.sendStatus(204);
    return next();
  });
  app.use(express.json({ limit: '1mb' }));
  app.use('/api', generalLimiter);

  // ---------- saúde / status ----------
  app.get('/health', (req, res) => res.json({ status: 'ok' }));

  app.get('/api/status', (req, res) => {
    const announcements = db
      .prepare('SELECT id, text, createdAt FROM announcements ORDER BY createdAt DESC LIMIT 20')
      .all();
    res.json({
      season: {
        id: getSetting(db, 'season_id'),
        name: getSetting(db, 'season_name'),
        endsAt: getSetting(db, 'season_ends_at'),
      },
      maintenance: isMaintenance(db),
      announcements,
      playersOnline: manager ? manager.onlineCount() : 0,
    });
  });

  // ---------- setup do proprietário (1ª vez) ----------
  app.post('/api/setup/owner', authLimiter, (req, res) => {
    const setupKey = process.env.OWNER_SETUP_KEY || DEFAULT_SETUP_KEY;
    if (req.headers['x-setup-key'] !== setupKey) {
      return err(res, 403, 'forbidden', 'Chave de setup inválida.');
    }
    const existing = db.prepare("SELECT id FROM users WHERE role = 'proprietario' LIMIT 1").get();
    if (existing) {
      return err(res, 403, 'owner_exists', 'Já existe um proprietário cadastrado.');
    }
    const { username, password } = req.body || {};
    if (!validUsername(username)) {
      return err(res, 400, 'invalid_input', 'Nome de usuário inválido (3-20 caracteres, letras, números e _).');
    }
    if (typeof password !== 'string' || password.length < 8) {
      return err(res, 400, 'invalid_input', 'A senha precisa ter no mínimo 8 caracteres.');
    }
    if (getUserByUsername(db, username)) {
      return err(res, 409, 'username_taken', 'Nome de usuário já está em uso.');
    }
    const info = db
      .prepare(
        `INSERT INTO users (username, displayName, passwordHash, role, createdAt)
         VALUES (?, ?, ?, 'proprietario', ?)`
      )
      .run(username, username, hashPassword(password), new Date().toISOString());
    const user = getUserById(db, Number(info.lastInsertRowid));
    audit(db, username, 'owner_setup', username, 'Primeiro proprietário criado via setup.');
    return res.status(201).json({ token: signToken(user), user: publicUser(user) });
  });

  // ---------- auth ----------
  app.post('/api/auth/register', authLimiter, (req, res) => {
    if (isMaintenance(db)) {
      return err(res, 503, 'maintenance', 'Servidor em manutenção. Tente novamente mais tarde.');
    }
    const { username, displayName, password } = req.body || {};
    if (!validUsername(username)) {
      return err(res, 400, 'invalid_input', 'Nome de usuário inválido (3-20 caracteres, letras, números e _).');
    }
    if (typeof password !== 'string' || password.length < 8) {
      return err(res, 400, 'invalid_input', 'A senha precisa ter no mínimo 8 caracteres.');
    }
    if (getUserByUsername(db, username)) {
      return err(res, 409, 'username_taken', 'Nome de usuário já está em uso.');
    }
    const info = db
      .prepare(
        `INSERT INTO users (username, displayName, passwordHash, role, createdAt)
         VALUES (?, ?, ?, 'jogador', ?)`
      )
      .run(username, displayName || username, hashPassword(password), new Date().toISOString());
    const user = getUserById(db, Number(info.lastInsertRowid));
    return res.status(201).json({ token: signToken(user), user: publicUser(user) });
  });

  app.post('/api/auth/login', authLimiter, (req, res) => {
    const { username, password } = req.body || {};
    const user = typeof username === 'string' ? getUserByUsername(db, username) : null;
    if (!user || !checkPassword(password || '', user.passwordHash)) {
      return err(res, 401, 'invalid_credentials', 'Usuário ou senha inválidos.');
    }
    if (user.banned) {
      return err(res, 403, 'banned', 'Conta banida.' + (user.banReason ? ` Motivo: ${user.banReason}` : ''));
    }
    if (maintenanceBlock(db, user.role)) {
      return err(res, 503, 'maintenance', 'Servidor em manutenção. Tente novamente mais tarde.');
    }
    return res.json({ token: signToken(user), user: publicUser(user) });
  });

  // ---------- jogador ----------
  app.get('/api/player/profile', authRequired, (req, res) => {
    const user = getUserById(db, req.user.sub);
    if (!user) return err(res, 404, 'not_found', 'Usuário não encontrado.');
    return res.json(profileOf(db, user));
  });

  app.get('/api/player/inventory', authRequired, (req, res) => {
    const rows = db
      .prepare(
        `SELECT i.id, i.name, i.type, i.price, i.rarity, inv.equipped
         FROM inventory inv JOIN items i ON i.id = inv.itemId WHERE inv.userId = ?`
      )
      .all(req.user.sub);
    return res.json({
      items: rows.map((r) => ({
        id: r.id,
        name: r.name,
        type: r.type,
        price: r.price,
        rarity: r.rarity,
        equipped: !!r.equipped,
      })),
      equipped: getEquipped(db, req.user.sub),
    });
  });

  app.post('/api/player/equip', authRequired, (req, res) => {
    const { itemId } = req.body || {};
    const item = db.prepare('SELECT * FROM items WHERE id = ?').get(itemId);
    if (!item) return err(res, 404, 'item_not_found', 'Item não encontrado.');
    const owned = db
      .prepare('SELECT 1 FROM inventory WHERE userId = ? AND itemId = ?')
      .get(req.user.sub, itemId);
    if (!owned) {
      return err(res, 403, 'not_owned', 'Você não possui este item.');
    }
    const equip = db.transaction(() => {
      db.prepare(
        `UPDATE inventory SET equipped = 0 WHERE userId = ? AND itemId IN
         (SELECT id FROM items WHERE type = ?)`
      ).run(req.user.sub, item.type);
      db.prepare('UPDATE inventory SET equipped = 1 WHERE userId = ? AND itemId = ?').run(
        req.user.sub,
        itemId
      );
    });
    equip();
    return res.json({ equipped: getEquipped(db, req.user.sub) });
  });

  app.get('/api/player/history', authRequired, (req, res) => {
    const rows = db
      .prepare(
        `SELECT mp.matchId, m.mode, m.status, m.startedAt, m.endedAt,
                mp.placement, mp.kills, mp.xpEarned, mp.diamondsEarned
         FROM match_players mp JOIN matches m ON m.id = mp.matchId
         WHERE mp.userId = ? ORDER BY m.id DESC LIMIT 50`
      )
      .all(req.user.sub);
    return res.json({ history: rows });
  });

  // ---------- loja ----------
  app.get('/api/shop', authRequired, (req, res) => {
    const items = db.prepare('SELECT id, name, type, price, rarity FROM items ORDER BY price ASC').all();
    const owned = db
      .prepare('SELECT itemId FROM inventory WHERE userId = ?')
      .all(req.user.sub)
      .map((r) => r.itemId);
    return res.json({ items, owned, equipped: getEquipped(db, req.user.sub) });
  });

  app.post('/api/shop/buy', authRequired, (req, res) => {
    const { itemId } = req.body || {};
    const item = db.prepare('SELECT * FROM items WHERE id = ?').get(itemId);
    if (!item) return err(res, 404, 'item_not_found', 'Item não encontrado.');
    const user = getUserById(db, req.user.sub);
    if (!user) return err(res, 404, 'not_found', 'Usuário não encontrado.');
    const owned = db
      .prepare('SELECT 1 FROM inventory WHERE userId = ? AND itemId = ?')
      .get(req.user.sub, itemId);
    if (owned) return err(res, 409, 'already_owned', 'Você já possui este item.');
    if (user.diamonds < item.price) {
      return err(res, 402, 'insufficient_diamonds', 'Diamantes insuficientes.');
    }
    const buy = db.transaction(() => {
      db.prepare('UPDATE users SET diamonds = diamonds - ? WHERE id = ?').run(item.price, req.user.sub);
      db.prepare('INSERT INTO inventory (userId, itemId, equipped) VALUES (?, ?, 0)').run(
        req.user.sub,
        itemId
      );
    });
    buy();
    audit(db, req.user.username, 'shop_buy', itemId, `Comprou ${item.name} por ${item.price} diamantes.`);
    const updated = getUserById(db, req.user.sub);
    return res.json({
      diamonds: updated.diamonds,
      item: { id: item.id, name: item.name, type: item.type, price: item.price, rarity: item.rarity },
    });
  });

  // ---------- passes ----------
  function claimedLevels(userId, seasonId) {
    return db
      .prepare('SELECT level FROM season_pass_claims WHERE userId = ? AND seasonId = ?')
      .all(userId, seasonId)
      .map((r) => r.level);
  }

  app.get('/api/pass', authRequired, (req, res) => {
    const user = getUserById(db, req.user.sub);
    if (!user) return err(res, 404, 'not_found', 'Usuário não encontrado.');
    const level = levelFromXp(user.xp);
    const classicClaimed = claimedLevels(req.user.sub, CLASSIC_SEASON_ID);
    const classicRewards = [];
    for (let lv = 1; lv <= CLASSIC_PASS_LEVELS; lv += 1) {
      classicRewards.push({ level: lv, ...classicPassReward(lv), claimed: classicClaimed.includes(lv) });
    }
    const seasons = SEASONS.map((season, index) => {
      const claimed = claimedLevels(req.user.sub, season.id);
      const progress = Math.max(0, Math.min(10, level - index * 10));
      const rewards = [];
      for (let lv = 1; lv <= 10; lv += 1) {
        rewards.push({
          level: lv,
          globalLevel: index * 10 + lv,
          ...hallPassReward(index, lv),
          claimed: claimed.includes(lv),
        });
      }
      return { id: season.id, year: season.year, name: season.name, theme: season.theme, progress, claimed, rewards };
    });
    return res.json({
      level,
      xp: user.xp,
      xpToNext: xpToNext(user.xp),
      rewards: classicRewards,
      claimed: classicClaimed,
      seasons,
    });
  });

  app.post('/api/pass/claim', authRequired, (req, res) => {
    const { seasonId, level } = req.body || {};
    const user = getUserById(db, req.user.sub);
    if (!user) return err(res, 404, 'not_found', 'Usuário não encontrado.');
    const lv = Number(level);
    if (!Number.isInteger(lv) || lv < 1) {
      return err(res, 404, 'invalid_level', 'Nível inválido.');
    }
    const playerLevel = levelFromXp(user.xp);
    let reward;
    let claimSeasonId;
    let requiredLevel;
    if (seasonId) {
      const seasonIndex = SEASONS.findIndex((s) => s.id === seasonId);
      if (seasonIndex === -1) {
        return err(res, 404, 'season_not_found', 'Temporada não encontrada.');
      }
      if (lv > 10) return err(res, 404, 'invalid_level', 'Nível inválido para esta temporada.');
      requiredLevel = seasonIndex * 10 + lv;
      reward = hallPassReward(seasonIndex, lv);
      claimSeasonId = seasonId;
    } else {
      if (lv > CLASSIC_PASS_LEVELS) {
        return err(res, 404, 'invalid_level', 'Nível inválido para o passe clássico.');
      }
      requiredLevel = lv;
      reward = classicPassReward(lv);
      claimSeasonId = CLASSIC_SEASON_ID;
    }
    if (playerLevel < requiredLevel) {
      return err(res, 403, 'level_not_reached', `Você precisa do nível ${requiredLevel} para resgatar esta recompensa.`);
    }
    const already = db
      .prepare('SELECT 1 FROM season_pass_claims WHERE userId = ? AND seasonId = ? AND level = ?')
      .get(req.user.sub, claimSeasonId, lv);
    if (already) {
      return err(res, 409, 'already_claimed', 'Recompensa já resgatada.');
    }
    const claim = db.transaction(() => {
      db.prepare('INSERT INTO season_pass_claims (userId, seasonId, level) VALUES (?, ?, ?)').run(
        req.user.sub,
        claimSeasonId,
        lv
      );
      if (reward.type === 'diamonds') {
        db.prepare('UPDATE users SET diamonds = diamonds + ? WHERE id = ?').run(reward.amount, req.user.sub);
      } else if (reward.type === 'item') {
        db.prepare('INSERT OR IGNORE INTO inventory (userId, itemId, equipped) VALUES (?, ?, 0)').run(
          req.user.sub,
          reward.itemId
        );
      }
    });
    claim();
    audit(
      db,
      req.user.username,
      'pass_claim',
      `${claimSeasonId}:${lv}`,
      `Resgatou ${reward.type === 'diamonds' ? `${reward.amount} diamantes` : reward.itemId} do passe.`
    );
    const updated = getUserById(db, req.user.sub);
    return res.json({ reward, diamonds: updated.diamonds, profile: profileOf(db, updated) });
  });

  // ---------- ranking ----------
  app.get('/api/ranking', (req, res) => {
    const limit = Math.max(1, Math.min(100, Number(req.query.limit) || 50));
    const ranking = db
      .prepare(
        `SELECT username, displayName, rankPoints, level, wins, kills, verified
         FROM users ORDER BY rankPoints DESC, wins DESC LIMIT ?`
      )
      .all(limit)
      .map((r) => ({ ...r, verified: !!r.verified }));
    return res.json({ ranking });
  });

  // ---------- amigos ----------
  app.get('/api/friends', authRequired, (req, res) => {
    const rows = db
      .prepare('SELECT userId, friendId, status FROM friends WHERE userId = ? OR friendId = ?')
      .all(req.user.sub, req.user.sub);
    const friends = [];
    for (const row of rows) {
      const otherId = row.userId === req.user.sub ? row.friendId : row.userId;
      const other = getUserById(db, otherId);
      if (!other) continue;
      friends.push({ id: other.id, username: other.username, displayName: other.displayName, status: row.status });
    }
    return res.json({ friends });
  });

  app.post('/api/friends/request', authRequired, (req, res) => {
    const { username } = req.body || {};
    const target = typeof username === 'string' ? getUserByUsername(db, username) : null;
    if (!target) return err(res, 404, 'user_not_found', 'Usuário não encontrado.');
    if (target.id === req.user.sub) {
      return err(res, 400, 'invalid_input', 'Você não pode adicionar a si mesmo.');
    }
    const existing = db
      .prepare(
        'SELECT 1 FROM friends WHERE (userId = ? AND friendId = ?) OR (userId = ? AND friendId = ?)'
      )
      .get(req.user.sub, target.id, target.id, req.user.sub);
    if (existing) {
      return err(res, 409, 'already_friends', 'Já existe um pedido ou amizade com este usuário.');
    }
    db.prepare('INSERT INTO friends (userId, friendId, status) VALUES (?, ?, ?)').run(
      req.user.sub,
      target.id,
      'pending'
    );
    return res.json({ status: 'pending' });
  });

  app.post('/api/friends/:id/accept', authRequired, (req, res) => {
    const requesterId = Number(req.params.id);
    const row = db
      .prepare("SELECT 1 FROM friends WHERE userId = ? AND friendId = ? AND status = 'pending'")
      .get(requesterId, req.user.sub);
    if (!row) return err(res, 404, 'friend_request_not_found', 'Pedido de amizade não encontrado.');
    db.prepare("UPDATE friends SET status = 'accepted' WHERE userId = ? AND friendId = ?").run(
      requesterId,
      req.user.sub
    );
    return res.json({ status: 'accepted' });
  });

  app.post('/api/friends/:id/decline', authRequired, (req, res) => {
    const requesterId = Number(req.params.id);
    const row = db
      .prepare("SELECT 1 FROM friends WHERE userId = ? AND friendId = ? AND status = 'pending'")
      .get(requesterId, req.user.sub);
    if (!row) return err(res, 404, 'friend_request_not_found', 'Pedido de amizade não encontrado.');
    db.prepare('DELETE FROM friends WHERE userId = ? AND friendId = ?').run(requesterId, req.user.sub);
    return res.json({ status: 'declined' });
  });

  app.delete('/api/friends/:id', authRequired, (req, res) => {
    const otherId = Number(req.params.id);
    db.prepare(
      'DELETE FROM friends WHERE (userId = ? AND friendId = ?) OR (userId = ? AND friendId = ?)'
    ).run(req.user.sub, otherId, otherId, req.user.sub);
    return res.json({ ok: true });
  });

  // ---------- partidas (REST) ----------
  app.post('/api/matches/create', authRequired, (req, res) => {
    const { mode } = req.body || {};
    if (!['solo', 'duo', 'squad'].includes(mode)) {
      return err(res, 400, 'invalid_input', 'Modo inválido. Use solo, duo ou squad.');
    }
    const matchId = manager.createMatch(mode, req.user.sub);
    return res.status(201).json({ matchId });
  });

  app.get('/api/matches', authRequired, (req, res) => {
    const rows = db
      .prepare('SELECT id, mode, status, winnerId, startedAt, endedAt FROM matches ORDER BY id DESC LIMIT 50')
      .all();
    return res.json({ matches: rows });
  });

  app.get('/api/matches/:id', authRequired, (req, res) => {
    const match = db
      .prepare('SELECT id, mode, status, winnerId, startedAt, endedAt FROM matches WHERE id = ?')
      .get(Number(req.params.id));
    if (!match) return err(res, 404, 'match_not_found', 'Partida não encontrada.');
    const players = db
      .prepare(
        `SELECT mp.userId, u.username, mp.placement, mp.kills, mp.xpEarned, mp.diamondsEarned
         FROM match_players mp JOIN users u ON u.id = mp.userId WHERE mp.matchId = ?`
      )
      .all(match.id);
    return res.json({ ...match, players });
  });

  // ---------- admin ----------
  const staffOnly = [authRequired, requireMinRole('suporte')];
  const modOnly = [authRequired, requireMinRole('moderador')];
  const adminOnly = [authRequired, requireMinRole('administrador')];
  const ownerOrAdmin = [authRequired, requireRole('proprietario', 'administrador')];

  app.get('/api/admin/users', staffOnly, (req, res) => {
    const { search, role } = req.query;
    let sql =
      'SELECT id, username, displayName, role, diamonds, level, rankPoints, verified, banned FROM users WHERE 1=1';
    const params = [];
    if (role) {
      sql += ' AND role = ?';
      params.push(role);
    }
    if (search) {
      sql += ' AND (username LIKE ? OR displayName LIKE ?)';
      params.push(`%${search}%`, `%${search}%`);
    }
    sql += ' ORDER BY id ASC LIMIT 200';
    const users = db
      .prepare(sql)
      .all(...params)
      .map((u) => ({ ...u, verified: !!u.verified, banned: !!u.banned }));
    return res.json({ users });
  });

  app.post('/api/admin/users/:id/diamonds', modOnly, (req, res) => {
    const target = getUserById(db, Number(req.params.id));
    if (!target) return err(res, 404, 'not_found', 'Usuário não encontrado.');
    const amount = Number(req.body?.amount);
    if (!Number.isInteger(amount)) {
      return err(res, 400, 'invalid_input', 'amount precisa ser um número inteiro.');
    }
    const updated = db.transaction(() => {
      const next = Math.max(0, target.diamonds + amount);
      db.prepare('UPDATE users SET diamonds = ? WHERE id = ?').run(next, target.id);
      return getUserById(db, target.id);
    })();
    audit(db, req.user.username, 'diamonds_adjust', target.username, `Ajuste de ${amount} diamantes (saldo: ${updated.diamonds}).`);
    return res.json({ user: publicUser(updated) });
  });

  app.post('/api/admin/users/:id/ban', modOnly, (req, res) => {
    const target = getUserById(db, Number(req.params.id));
    if (!target) return err(res, 404, 'not_found', 'Usuário não encontrado.');
    if (target.role === 'proprietario') {
      return err(res, 403, 'forbidden', 'Não é possível banir o proprietário.');
    }
    const reason = typeof req.body?.reason === 'string' ? req.body.reason : null;
    db.prepare('UPDATE users SET banned = 1, banReason = ? WHERE id = ?').run(reason, target.id);
    audit(db, req.user.username, 'ban', target.username, reason || '');
    return res.json({ user: publicUser(getUserById(db, target.id)) });
  });

  app.post('/api/admin/users/:id/unban', modOnly, (req, res) => {
    const target = getUserById(db, Number(req.params.id));
    if (!target) return err(res, 404, 'not_found', 'Usuário não encontrado.');
    db.prepare('UPDATE users SET banned = 0, banReason = NULL WHERE id = ?').run(target.id);
    audit(db, req.user.username, 'unban', target.username, '');
    return res.json({ user: publicUser(getUserById(db, target.id)) });
  });

  app.post('/api/admin/users/:id/verify', modOnly, (req, res) => {
    const target = getUserById(db, Number(req.params.id));
    if (!target) return err(res, 404, 'not_found', 'Usuário não encontrado.');
    const verified = req.body?.verified === true;
    db.prepare('UPDATE users SET verified = ? WHERE id = ?').run(verified ? 1 : 0, target.id);
    audit(db, req.user.username, 'verify', target.username, verified ? 'verificado' : 'verificação removida');
    return res.json({ user: publicUser(getUserById(db, target.id)) });
  });

  app.post('/api/admin/users/:id/role', staffOnly, (req, res) => {
    const target = getUserById(db, Number(req.params.id));
    if (!target) return err(res, 404, 'not_found', 'Usuário não encontrado.');
    const { role } = req.body || {};
    if (!['jogador', 'suporte', 'moderador', 'administrador', 'proprietario'].includes(role)) {
      return err(res, 400, 'invalid_input', 'Papel inválido.');
    }
    if (target.id === req.user.sub) {
      return err(res, 403, 'forbidden', 'Você não pode mudar o seu próprio papel.');
    }
    if (role === 'administrador' || role === 'proprietario') {
      if (req.user.role !== 'proprietario') {
        return err(res, 403, 'forbidden', 'Só o proprietário pode conceder administrador ou proprietário.');
      }
    } else if (req.user.role !== 'proprietario' && req.user.role !== 'administrador') {
      return err(res, 403, 'forbidden', 'Sem permissão para mudar papéis.');
    }
    db.prepare('UPDATE users SET role = ? WHERE id = ?').run(role, target.id);
    audit(db, req.user.username, 'role_change', target.username, `Papel alterado para ${role}.`);
    return res.json({ user: publicUser(getUserById(db, target.id)) });
  });

  app.post('/api/admin/staff', ownerOrAdmin, (req, res) => {
    const { username, password, displayName, role } = req.body || {};
    if (!['administrador', 'moderador', 'suporte'].includes(role)) {
      return err(res, 400, 'invalid_input', 'Papel de equipe inválido. Use administrador, moderador ou suporte.');
    }
    if (role === 'administrador' && req.user.role !== 'proprietario') {
      return err(res, 403, 'forbidden', 'Só o proprietário pode criar administradores.');
    }
    if (!validUsername(username)) {
      return err(res, 400, 'invalid_input', 'Nome de usuário inválido (3-20 caracteres, letras, números e _).');
    }
    if (typeof password !== 'string' || password.length < 8) {
      return err(res, 400, 'invalid_input', 'A senha precisa ter no mínimo 8 caracteres.');
    }
    if (getUserByUsername(db, username)) {
      return err(res, 409, 'username_taken', 'Nome de usuário já está em uso.');
    }
    const info = db
      .prepare(
        `INSERT INTO users (username, displayName, passwordHash, role, createdAt)
         VALUES (?, ?, ?, ?, ?)`
      )
      .run(username, displayName || username, hashPassword(password), role, new Date().toISOString());
    const user = getUserById(db, Number(info.lastInsertRowid));
    audit(db, req.user.username, 'staff_create', username, `Conta de equipe criada (${role}).`);
    return res.status(201).json({ user: publicUser(user) });
  });

  app.delete('/api/admin/staff/:id', ownerOrAdmin, (req, res) => {
    const target = getUserById(db, Number(req.params.id));
    if (!target || target.role === 'jogador') {
      return err(res, 404, 'staff_not_found', 'Conta de equipe não encontrada.');
    }
    if (target.role === 'proprietario') {
      return err(res, 403, 'forbidden', 'Não é possível remover o proprietário.');
    }
    if (target.id === req.user.sub) {
      return err(res, 403, 'forbidden', 'Você não pode remover a sua própria conta.');
    }
    db.prepare('DELETE FROM users WHERE id = ?').run(target.id);
    audit(db, req.user.username, 'staff_remove', target.username, `Conta de equipe removida (${target.role}).`);
    return res.json({ ok: true });
  });

  app.get('/api/admin/audit', adminOnly, (req, res) => {
    const rows = db
      .prepare('SELECT id, actorUsername, action, target, details, createdAt FROM audit ORDER BY id DESC LIMIT 100')
      .all();
    return res.json({ audit: rows });
  });

  app.get('/api/admin/matches', staffOnly, (req, res) => {
    const rows = db
      .prepare('SELECT id, mode, status, winnerId, startedAt, endedAt FROM matches ORDER BY id DESC LIMIT 100')
      .all();
    return res.json({ matches: rows });
  });

  app.post('/api/admin/announcements', modOnly, (req, res) => {
    const { text } = req.body || {};
    if (typeof text !== 'string' || text.trim().length === 0) {
      return err(res, 400, 'invalid_input', 'Texto do aviso é obrigatório.');
    }
    const info = db
      .prepare('INSERT INTO announcements (text, createdAt) VALUES (?, ?)')
      .run(text.trim(), new Date().toISOString());
    const row = db.prepare('SELECT id, text, createdAt FROM announcements WHERE id = ?').get(Number(info.lastInsertRowid));
    audit(db, req.user.username, 'announcement_create', null, text.trim());
    return res.status(201).json({ announcement: row });
  });

  app.get('/api/admin/announcements', staffOnly, (req, res) => {
    const rows = db
      .prepare('SELECT id, text, createdAt FROM announcements ORDER BY createdAt DESC LIMIT 50')
      .all();
    return res.json({ announcements: rows });
  });

  app.post('/api/admin/maintenance', adminOnly, (req, res) => {
    const enabled = req.body?.enabled === true;
    setSetting(db, 'maintenance', enabled ? '1' : '0');
    audit(db, req.user.username, 'maintenance', null, enabled ? 'Manutenção ligada.' : 'Manutenção desligada.');
    return res.json({ maintenance: enabled });
  });

  app.post('/api/admin/backup', adminOnly, async (req, res) => {
    const dataDir = path.dirname(path.resolve(process.env.DB_PATH || path.join(__dirname, '..', 'data', 'ff25.db')));
    fs.mkdirSync(dataDir, { recursive: true });
    const stamp = new Date().toISOString().replace(/[:.]/g, '-');
    const file = `backup-${stamp}.db`;
    const dest = path.join(dataDir, file);
    try {
      await db.backup(dest);
    } catch (e) {
      return err(res, 500, 'backup_failed', `Falha ao criar backup: ${e.message}`);
    }
    audit(db, req.user.username, 'backup', file, 'Backup do banco criado.');
    return res.json({ file });
  });

  app.get('/api/admin/backups', adminOnly, (req, res) => {
    const dataDir = path.dirname(path.resolve(process.env.DB_PATH || path.join(__dirname, '..', 'data', 'ff25.db')));
    let backups = [];
    try {
      backups = fs
        .readdirSync(dataDir)
        .filter((f) => f.startsWith('backup-') && f.endsWith('.db'))
        .sort()
        .reverse();
    } catch {
      backups = [];
    }
    return res.json({ backups });
  });

  // ---------- painel (outro subagente) ----------
  const panelDir = path.join(__dirname, '..', '..', 'panel');
  app.use('/panel', (req, res, next) => {
    if (!fs.existsSync(path.join(panelDir, 'index.html'))) {
      return err(res, 404, 'panel_not_available', 'Painel administrativo ainda não foi construído.');
    }
    return express.static(panelDir)(req, res, next);
  });

  // ---------- 404 / erros ----------
  app.use((req, res) => err(res, 404, 'not_found', 'Rota não encontrada.'));
  app.use((e, req, res, next) => {
    if (e && e.type === 'entity.parse.failed') {
      return err(res, 400, 'invalid_json', 'Corpo JSON inválido.');
    }
    console.error(e);
    return err(res, 500, 'internal_error', 'Erro interno do servidor.');
  });

  return app;
}

function createServer(port, dbPath) {
  const resolvedDbPath =
    dbPath || process.env.DB_PATH || path.join(__dirname, '..', 'data', 'ff25.db');
  const db = initDb(resolvedDbPath);
  const manager = new MatchManager(db);
  const app = createApp(db, manager);
  const server = http.createServer(app);
  const wss = new WebSocketServer({ server, path: '/ws' });

  wss.on('connection', (ws, req) => {
    let payload = null;
    try {
      const url = new URL(req.url || '', 'http://localhost');
      payload = verifyToken(url.searchParams.get('token'));
    } catch {
      payload = null;
    }
    if (!payload) {
      manager.send(ws, { type: 'error', code: 'unauthorized', message: 'Token inválido ou ausente.' });
      ws.close();
      return;
    }
    manager.registerConnection(ws);
    manager.send(ws, { type: 'connected', userId: payload.sub, username: payload.username });
    ws.on('message', (data) => {
      let msg;
      try {
        msg = JSON.parse(data.toString());
      } catch {
        return manager.send(ws, { type: 'error', code: 'invalid_json', message: 'Mensagem inválida.' });
      }
      if (msg.type === 'join') {
        try {
          manager.joinMatch(Number(msg.matchId), { id: payload.sub, username: payload.username }, ws);
        } catch (e) {
          manager.send(ws, { type: 'error', code: e.code || 'join_failed', message: e.message || 'Falha ao entrar na partida.' });
        }
        return;
      }
      manager.handleMessage(ws, msg);
    });
    ws.on('close', () => manager.handleDisconnect(ws));
    ws.on('error', () => manager.handleDisconnect(ws));
  });

  const listenPort = port ?? (Number(process.env.PORT) || 3000);
  return new Promise((resolve) => {
    server.listen(listenPort, () => {
      resolve({ app, server, db, manager, wss, port: server.address().port });
    });
  });
}

async function main() {
  if (!process.env.JWT_SECRET) {
    console.warn('[ff25] AVISO: JWT_SECRET não definido — usando segredo padrão de desenvolvimento.');
  }
  if (!process.env.OWNER_SETUP_KEY) {
    console.warn('[ff25] AVISO: OWNER_SETUP_KEY não definido — usando valor padrão. Defina a variável em produção.');
  }
  const { server, db, manager, port } = await createServer();
  console.log(`[ff25] Backend ouvindo na porta ${port}`);
  const shutdown = () => {
    console.log('[ff25] Encerrando...');
    manager.shutdown();
    server.close(() => {
      db.close();
      process.exit(0);
    });
  };
  process.on('SIGINT', shutdown);
  process.on('SIGTERM', shutdown);
}

if (require.main === module) {
  main().catch((e) => {
    console.error(e);
    process.exit(1);
  });
}

module.exports = { createApp, createServer };
