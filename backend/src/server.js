'use strict';
/**
 * FF 25 — backend real.
 * Express + WebSocket puro (`ws`) + SQLite persistente (node:sqlite).
 * Sem Socket.IO, sem store em memória (o estado de jogo vive no SQLite;
 * o estado transitório da partida — posições, bots — vive no MatchManager
 * e é persistido ao fim da partida).
 *
 * API (base /api, JSON). Auth: Bearer com token HMAC-SHA256 (ver src/auth.js),
 * 8h de validade, emissor br2025. Senhas com bcryptjs.
 * Rate limit em memória por IP: 120 req/min em /api/auth/*, 300/min no resto.
 * Painel estático servido em /panel (../panel).
 */
const fs = require('fs');
const path = require('path');
const http = require('http');
const express = require('express');
const { WebSocketServer } = require('ws');

// .env simples (sem dependência extra): KEY=VALOR, ignora comentários.
(function loadDotEnv() {
  const envPath = path.join(__dirname, '..', '.env');
  if (!fs.existsSync(envPath)) return;
  for (const line of fs.readFileSync(envPath, 'utf8').split('\n')) {
    const t = line.trim();
    if (!t || t.startsWith('#')) continue;
    const i = t.indexOf('=');
    if (i > 0 && !process.env[t.slice(0, i).trim()]) {
      process.env[t.slice(0, i).trim()] = t.slice(i + 1).trim();
    }
  }
})();

const { initDb, getSetting, setSetting, auditLog, publicPlayer, refreshLevel } = require('./db');
const { signToken, verifyToken, hashPassword, checkPassword, requireAuth, requirePerm, PERMS } = require('./auth');
const { levelFromXp, rankTier, PASS_REWARDS, passRewardForLevel, SEASON_PASSES, seasonPassById, seasonPassReward, seasonProgress } = require('./rank');
const { MatchManager } = require('./match');

const PORT = parseInt(process.env.PORT || '3000', 10);
const JWT_SECRET = process.env.JWT_SECRET || null;
if (!JWT_SECRET) console.warn('[AVISO] JWT_SECRET não definido — usando segredo aleatório desta execução (tokens não sobrevivem a reinício).');
const SECRET = JWT_SECRET || require('crypto').randomBytes(32).toString('hex');
const OWNER_SETUP_KEY = process.env.OWNER_SETUP_KEY || '';
const DB_PATH = path.resolve(__dirname, '..', process.env.DB_PATH || './data/game.db');
const PANEL_DIR = path.resolve(__dirname, '..', 'panel');

const db = initDb(DB_PATH);
const manager = new MatchManager(db);
const app = express();
app.use(express.json({ limit: '1mb' }));

// ---------------------------------------------------------------------------
// Rate limit simples em memória, por IP (janela deslizante de 60s).
// ---------------------------------------------------------------------------
function rateLimit(maxPerMin) {
  const hits = new Map(); // ip -> {count, resetAt}
  return (req, res, next) => {
    const ip = req.ip || req.socket.remoteAddress || 'unknown';
    const now = Date.now();
    const slot = hits.get(ip);
    if (!slot || now > slot.resetAt) {
      hits.set(ip, { count: 1, resetAt: now + 60_000 });
      return next();
    }
    slot.count += 1;
    if (slot.count > maxPerMin) {
      return res.status(429).json({ error: 'rate_limited', message: 'Muitas requisições. Tente novamente em instantes.' });
    }
    next();
  };
}
app.use('/api/auth', rateLimit(120));
app.use('/api', rateLimit(300));

const auth = requireAuth(db, SECRET);

// Manutenção: jogadores (role jogador) recebem 503, exceto /api/status.
// Versão por rota (após o auth): usa req.user.
function maintenanceGuard(req, res, next) {
  if (getSetting(db, 'maintenance', '0') === '1' && req.user && req.user.role === 'jogador') {
    return res.status(503).json({ error: 'maintenance', message: getSetting(db, 'maintenance_message', '') || 'Servidor em manutenção.' });
  }
  next();
}

// Versão por caminho (antes do auth): decodifica o Bearer para saber o cargo.
// Cobre TODAS as rotas de jogador de uma vez (perfil, histórico, inventário,
// passe, amigos, loja, partidas); rotas admin e /api/status não passam aqui.
app.use(['/api/player', '/api/friends', '/api/shop', '/api/pass', '/api/matches'], (req, res, next) => {
  if (getSetting(db, 'maintenance', '0') !== '1') return next();
  const authHeader = req.headers.authorization || '';
  const data = verifyToken(SECRET, authHeader.startsWith('Bearer ') ? authHeader.slice(7) : '');
  if (data && data.role === 'jogador') {
    return res.status(503).json({ error: 'maintenance', message: getSetting(db, 'maintenance_message', '') || 'Servidor em manutenção.' });
  }
  next();
});

// ---------------------------------------------------------------------------
// Validação
// ---------------------------------------------------------------------------
function validUsername(u) {
  return typeof u === 'string' && u.length >= 3 && u.length <= 24 && /^[A-Za-z0-9_.\-]+$/.test(u);
}
function validPassword(p) {
  return typeof p === 'string' && p.length >= 8;
}
function seasonInfo() {
  return {
    id: getSetting(db, 'season_id', 'T1'),
    name: getSetting(db, 'season_name', 'Temporada 1 — Origens'),
    endsAt: getSetting(db, 'season_endsAt', ''),
  };
}
function latestAnnouncements(limit = 5) {
  return db.prepare('SELECT id, message, createdAt FROM announcements ORDER BY id DESC LIMIT ?').all(limit);
}

// ---------------------------------------------------------------------------
// Públicas
// ---------------------------------------------------------------------------
app.get('/health', (req, res) => res.json({ ok: true, service: 'br2025-backend', time: new Date().toISOString() }));

app.get('/api/status', (req, res) => {
  res.json({
    maintenance: getSetting(db, 'maintenance', '0') === '1',
    message: getSetting(db, 'maintenance_message', ''),
    announcements: latestAnnouncements(5),
    season: seasonInfo(),
  });
});

app.get('/api/season', (req, res) => res.json(seasonInfo()));

// Setup do proprietário — uma única vez, com x-setup-key.
app.post('/api/setup/owner', (req, res) => {
  if (!OWNER_SETUP_KEY) return res.status(503).json({ error: 'setup_disabled', message: 'OWNER_SETUP_KEY não configurado no servidor.' });
  if (req.headers['x-setup-key'] !== OWNER_SETUP_KEY) {
    return res.status(403).json({ error: 'forbidden', message: 'x-setup-key inválida.' });
  }
  const exists = db.prepare("SELECT COUNT(*) AS n FROM users WHERE role='proprietario'").get().n;
  if (exists > 0) return res.status(409).json({ error: 'already_setup', message: 'O proprietário já foi criado.' });
  const { username, password } = req.body || {};
  if (!validUsername(username)) return res.status(400).json({ error: 'invalid_username', message: 'Usuário de 3 a 24 caracteres (letras, números, _ . -).' });
  if (!validPassword(password)) return res.status(400).json({ error: 'invalid_password', message: 'Senha com no mínimo 8 caracteres.' });
  try {
    const r = db.prepare('INSERT INTO users(username,displayName,passwordHash,role) VALUES(?,?,?,?)')
      .run(username.trim(), username.trim(), hashPassword(password), 'proprietario');
    auditLog(db, r.lastInsertRowid, 'proprietario', 'setup_owner', username, 'Conta de proprietário criada na configuração inicial.');
    return res.status(201).json({ ok: true, message: 'Proprietário criado. Faça login.' });
  } catch {
    return res.status(400).json({ error: 'username_taken', message: 'Usuário já existe.' });
  }
});

// ---------------------------------------------------------------------------
// Auth (jogadores)
// ---------------------------------------------------------------------------
function issueToken(user) {
  return { token: signToken(SECRET, user), player: publicPlayer(user) };
}

app.post('/api/auth/register', (req, res) => {
  const { username, password } = req.body || {};
  if (!validUsername(username)) return res.status(400).json({ error: 'invalid_username', message: 'Usuário de 3 a 24 caracteres (letras, números, _ . -).' });
  if (!validPassword(password)) return res.status(400).json({ error: 'invalid_password', message: 'Senha com no mínimo 8 caracteres.' });
  const displayName = typeof req.body.displayName === 'string' && req.body.displayName.trim()
    ? req.body.displayName.trim().slice(0, 24) : username.trim();
  try {
    const r = db.prepare('INSERT INTO users(username,displayName,passwordHash,role) VALUES(?,?,?,?)')
      .run(username.trim(), displayName, hashPassword(password), 'jogador');
    const user = db.prepare('SELECT * FROM users WHERE id=?').get(r.lastInsertRowid);
    auditLog(db, user.id, 'jogador', 'register', String(user.id), `Jogador ${user.username} registrado.`);
    return res.status(201).json(issueToken(user));
  } catch {
    return res.status(400).json({ error: 'username_taken', message: 'Usuário já existe.' });
  }
});

app.post('/api/auth/login', (req, res) => {
  const { username, password } = req.body || {};
  const user = db.prepare('SELECT * FROM users WHERE username=?').get(String(username || '').trim());
  if (!user || !checkPassword(String(password || ''), user.passwordHash)) {
    return res.status(401).json({ error: 'invalid_credentials', message: 'Usuário ou senha inválidos.' });
  }
  if (user.banned) return res.status(403).json({ error: 'banned', message: 'Conta banida.' + (user.banReason ? ` Motivo: ${user.banReason}` : '') });
  return res.json(issueToken(user));
});

// ---------------------------------------------------------------------------
// Jogador
// ---------------------------------------------------------------------------
app.get('/api/player/profile', auth, (req, res) => res.json({ player: publicPlayer(req.user) }));

app.patch('/api/player/profile', auth, (req, res) => {
  const { displayName } = req.body || {};
  if (typeof displayName !== 'string' || !displayName.trim() || displayName.trim().length > 24) {
    return res.status(400).json({ error: 'invalid_displayName', message: 'displayName de 1 a 24 caracteres.' });
  }
  db.prepare('UPDATE users SET displayName=? WHERE id=?').run(displayName.trim(), req.user.id);
  const user = db.prepare('SELECT * FROM users WHERE id=?').get(req.user.id);
  res.json({ player: publicPlayer(user) });
});

app.get('/api/player/history', auth, (req, res) => {
  const rows = db.prepare(
    `SELECT mp.*, m.mode, m.status, m.season, m.createdAt, m.endedAt, m.winnerId
     FROM match_players mp JOIN matches m ON m.id=mp.matchId
     WHERE mp.playerId=? ORDER BY m.id DESC LIMIT 50`,
  ).all(String(req.user.id));
  res.json({ history: rows });
});

app.get('/api/ranking', (req, res) => {
  const limit = Math.max(1, Math.min(100, parseInt(req.query.limit, 10) || 50));
  const rows = db.prepare(
    "SELECT id, username, displayName, rankPoints, xp, kills, wins, matches FROM users WHERE role='jogador' AND banned=0 ORDER BY rankPoints DESC, xp DESC LIMIT ?",
  ).all(limit);
  res.json({
    season: seasonInfo(),
    ranking: rows.map((r, i) => ({
      rank: i + 1, id: r.id, username: r.username, displayName: r.displayName,
      rankPoints: r.rankPoints, rankTier: rankTier(r.rankPoints), level: levelFromXp(r.xp),
      kills: r.kills, wins: r.wins, matches: r.matches,
    })),
  });
});

// ---------------------------------------------------------------------------
// Amigos
// ---------------------------------------------------------------------------
function friendView(row, meId) {
  const otherId = row.requesterId === meId ? row.addresseeId : row.requesterId;
  const other = db.prepare('SELECT * FROM users WHERE id=?').get(otherId);
  return {
    id: row.id,
    friend: other ? { id: other.id, username: other.username, displayName: other.displayName } : null,
    status: row.status,
    direction: row.requesterId === meId ? 'outgoing' : 'incoming',
    createdAt: row.createdAt,
  };
}

app.post('/api/friends/request', auth, maintenanceGuard, (req, res) => {
  const target = db.prepare('SELECT * FROM users WHERE username=?').get(String(req.body?.username || '').trim());
  if (!target) return res.status(404).json({ error: 'user_not_found', message: 'Usuário não encontrado.' });
  if (target.id === req.user.id) return res.status(400).json({ error: 'cannot_friend_self', message: 'Você não pode adicionar a si mesmo.' });
  const existing = db.prepare(
    'SELECT * FROM friends WHERE (requesterId=? AND addresseeId=?) OR (requesterId=? AND addresseeId=?)',
  ).get(req.user.id, target.id, target.id, req.user.id);
  if (existing) return res.status(409).json({ error: 'already_exists', message: 'Já existe um pedido ou amizade com este usuário.', friendship: friendView(existing, req.user.id) });
  const r = db.prepare('INSERT INTO friends(requesterId,addresseeId,status) VALUES(?,?,?)').run(req.user.id, target.id, 'pending');
  const row = db.prepare('SELECT * FROM friends WHERE id=?').get(r.lastInsertRowid);
  res.status(201).json({ friendship: friendView(row, req.user.id) });
});

app.post('/api/friends/:id/accept', auth, maintenanceGuard, (req, res) => {
  const row = db.prepare('SELECT * FROM friends WHERE id=?').get(req.params.id);
  if (!row) return res.status(404).json({ error: 'not_found' });
  if (row.addresseeId !== req.user.id) return res.status(403).json({ error: 'forbidden', message: 'Só quem recebeu o pedido pode aceitar.' });
  if (row.status !== 'pending') return res.status(409).json({ error: 'not_pending', message: 'Pedido já respondido.' });
  db.prepare("UPDATE friends SET status='accepted' WHERE id=?").run(row.id);
  res.json({ friendship: friendView(db.prepare('SELECT * FROM friends WHERE id=?').get(row.id), req.user.id) });
});

app.post('/api/friends/:id/decline', auth, maintenanceGuard, (req, res) => {
  const row = db.prepare('SELECT * FROM friends WHERE id=?').get(req.params.id);
  if (!row) return res.status(404).json({ error: 'not_found' });
  if (row.addresseeId !== req.user.id) return res.status(403).json({ error: 'forbidden', message: 'Só quem recebeu o pedido pode recusar.' });
  if (row.status !== 'pending') return res.status(409).json({ error: 'not_pending', message: 'Pedido já respondido.' });
  db.prepare('DELETE FROM friends WHERE id=?').run(row.id);
  res.json({ ok: true });
});

app.get('/api/friends', auth, (req, res) => {
  const rows = db.prepare('SELECT * FROM friends WHERE requesterId=? OR addresseeId=? ORDER BY id DESC').all(req.user.id, req.user.id);
  res.json({ friends: rows.map((r) => friendView(r, req.user.id)) });
});

app.delete('/api/friends/:id', auth, (req, res) => {
  const row = db.prepare('SELECT * FROM friends WHERE id=?').get(req.params.id);
  if (!row) return res.status(404).json({ error: 'not_found' });
  if (row.requesterId !== req.user.id && row.addresseeId !== req.user.id) {
    return res.status(403).json({ error: 'forbidden' });
  }
  db.prepare('DELETE FROM friends WHERE id=?').run(row.id);
  res.json({ ok: true });
});

// ---------------------------------------------------------------------------
// Loja / inventário / equipar
// ---------------------------------------------------------------------------
app.get('/api/shop', auth, (req, res) => {
  res.json({ items: db.prepare('SELECT * FROM items ORDER BY price ASC').all() });
});

app.post('/api/shop/buy', auth, maintenanceGuard, (req, res) => {
  const { itemId } = req.body || {};
  const item = db.prepare('SELECT * FROM items WHERE id=?').get(itemId);
  if (!item) return res.status(404).json({ error: 'item_not_found', message: 'Item não encontrado.' });
  const owned = db.prepare('SELECT 1 FROM inventory WHERE userId=? AND itemId=?').get(req.user.id, item.id);
  if (owned) return res.status(409).json({ error: 'already_owned', message: 'Você já possui este item.' });
  const user = db.prepare('SELECT * FROM users WHERE id=?').get(req.user.id);
  if (user.diamonds < item.price) {
    return res.status(402).json({ error: 'insufficient_diamonds', message: `Faltam diamantes (preço ${item.price}, você tem ${user.diamonds}).`, price: item.price, diamonds: user.diamonds });
  }
  db.prepare('UPDATE users SET diamonds=diamonds-? WHERE id=?').run(item.price, user.id);
  db.prepare('INSERT INTO inventory(userId,itemId) VALUES(?,?)').run(user.id, item.id);
  auditLog(db, user.id, 'jogador', 'shop_buy', item.id, `Comprou ${item.name} por ${item.price} diamantes (${user.diamonds} -> ${user.diamonds - item.price}).`);
  const fresh = db.prepare('SELECT * FROM users WHERE id=?').get(user.id);
  res.json({ ok: true, item, player: publicPlayer(fresh) });
});

app.get('/api/player/inventory', auth, (req, res) => {
  const rows = db.prepare(
    'SELECT i.*, inv.acquiredAt FROM inventory inv JOIN items i ON i.id=inv.itemId WHERE inv.userId=? ORDER BY inv.acquiredAt DESC',
  ).all(req.user.id);
  res.json({ inventory: rows, equipped: publicPlayer(req.user).equipped });
});

app.post('/api/player/equip', auth, maintenanceGuard, (req, res) => {
  const { itemId, slot } = req.body || {};
  if (!['skin', 'personagem', 'arma'].includes(slot)) {
    return res.status(400).json({ error: 'invalid_slot', message: 'slot deve ser skin, personagem ou arma.' });
  }
  const item = db.prepare('SELECT * FROM items WHERE id=?').get(itemId);
  if (!item) return res.status(404).json({ error: 'item_not_found' });
  if (item.type !== slot) return res.status(400).json({ error: 'slot_mismatch', message: `O item é do tipo ${item.type}, não cabe no slot ${slot}.` });
  const owned = db.prepare('SELECT 1 FROM inventory WHERE userId=? AND itemId=?').get(req.user.id, item.id);
  if (!owned) return res.status(403).json({ error: 'not_owned', message: 'Você não possui este item.' });
  const equipped = publicPlayer(req.user).equipped;
  equipped[slot] = item.id;
  db.prepare('UPDATE users SET equipped=? WHERE id=?').run(JSON.stringify(equipped), req.user.id);
  res.json({ ok: true, equipped });
});

// ---------------------------------------------------------------------------
// Passe
// ---------------------------------------------------------------------------
app.get('/api/pass', auth, (req, res) => {
  const user = db.prepare('SELECT * FROM users WHERE id=?').get(req.user.id);
  const claimed = db.prepare('SELECT level FROM pass_claims WHERE userId=? ORDER BY level').all(user.id).map((r) => r.level);
  const playerLevel = levelFromXp(user.xp);
  // Hall das Temporadas: as 9 temporadas com o progresso do jogador em
  // cada uma. O nome do item vem do catálogo (fonte única em db.js).
  const seasons = SEASON_PASSES.map((season, seasonIndex) => {
    const claimedSeason = db.prepare(
      'SELECT level FROM season_pass_claims WHERE userId=? AND seasonId=? ORDER BY level',
    ).all(user.id, season.id).map((r) => r.level);
    return {
      id: season.id,
      year: season.year,
      name: season.name,
      theme: season.theme,
      level: seasonProgress(playerLevel, seasonIndex),
      rewards: season.rewards.map((r) => {
        const out = { level: r.level, globalLevel: seasonIndex * 10 + r.level, type: r.type };
        if (r.type === 'diamonds') {
          out.amount = r.amount;
        } else {
          out.itemId = r.itemId;
          const item = db.prepare('SELECT name FROM items WHERE id=?').get(r.itemId);
          out.name = item ? item.name : r.itemId;
        }
        return out;
      }),
      claimed: claimedSeason,
    };
  });
  res.json({ level: playerLevel, xp: user.xp, rewards: PASS_REWARDS, claimed, seasons });
});

app.post('/api/pass/claim', auth, maintenanceGuard, (req, res) => {
  const level = parseInt(req.body?.level, 10);
  const seasonId = typeof req.body?.seasonId === 'string' ? req.body.seasonId.trim() : '';
  // --- Resgate de uma temporada do Hall (2017–2025) ---
  if (seasonId) {
    const season = seasonPassById(seasonId);
    if (!season) return res.status(404).json({ error: 'season_not_found', message: 'Temporada não encontrada.' });
    const reward = seasonPassReward(seasonId, level);
    if (!reward) return res.status(404).json({ error: 'reward_not_found', message: 'Não há recompensa para esse nível da temporada.' });
    const user = db.prepare('SELECT * FROM users WHERE id=?').get(req.user.id);
    const playerLevel = levelFromXp(user.xp);
    if (playerLevel < reward.globalLevel) {
      return res.status(403).json({ error: 'level_too_low', message: `Você está no nível ${playerLevel}; a recompensa é do nível global ${reward.globalLevel} (${season.name}).` });
    }
    const already = db.prepare('SELECT 1 FROM season_pass_claims WHERE userId=? AND seasonId=? AND level=?').get(user.id, seasonId, level);
    if (already) return res.status(409).json({ error: 'already_claimed', message: 'Recompensa já resgatada.' });
    if (reward.type === 'diamonds') {
      db.prepare('UPDATE users SET diamonds=diamonds+? WHERE id=?').run(reward.amount, user.id);
      auditLog(db, user.id, 'jogador', 'season_pass_claim_diamonds', `${seasonId}:${level}`, `Resgatou ${reward.amount} diamantes do passe ${season.name} (nível ${level}).`);
    } else {
      const item = db.prepare('SELECT * FROM items WHERE id=?').get(reward.itemId);
      if (!item) return res.status(500).json({ error: 'reward_item_missing', message: 'Item da recompensa não existe no catálogo.' });
      db.prepare('INSERT OR IGNORE INTO inventory(userId,itemId) VALUES(?,?)').run(user.id, item.id);
      auditLog(db, user.id, 'jogador', 'season_pass_claim_item', `${seasonId}:${level}`, `Resgatou o item ${item.name} do passe ${season.name} (nível ${level}).`);
    }
    db.prepare('INSERT INTO season_pass_claims(userId,seasonId,level) VALUES(?,?,?)').run(user.id, seasonId, level);
    const fresh = db.prepare('SELECT * FROM users WHERE id=?').get(user.id);
    return res.json({ ok: true, reward, player: publicPlayer(fresh) });
  }
  // --- Resgate do passe clássico (níveis 1..30, compatibilidade) ---
  const reward = passRewardForLevel(level);
  if (!reward) return res.status(404).json({ error: 'reward_not_found', message: 'Não há recompensa para esse nível.' });
  const user = db.prepare('SELECT * FROM users WHERE id=?').get(req.user.id);
  if (levelFromXp(user.xp) < level) {
    return res.status(403).json({ error: 'level_too_low', message: `Você está no nível ${levelFromXp(user.xp)}; a recompensa é do nível ${level}.` });
  }
  const already = db.prepare('SELECT 1 FROM pass_claims WHERE userId=? AND level=?').get(user.id, level);
  if (already) return res.status(409).json({ error: 'already_claimed', message: 'Recompensa já resgatada.' });
  if (reward.type === 'diamonds') {
    db.prepare('UPDATE users SET diamonds=diamonds+? WHERE id=?').run(reward.amount, user.id);
    auditLog(db, user.id, 'jogador', 'pass_claim_diamonds', String(level), `Resgatou ${reward.amount} diamantes do passe (nível ${level}).`);
  } else {
    const item = db.prepare('SELECT * FROM items WHERE id=?').get(reward.itemId);
    if (!item) return res.status(500).json({ error: 'reward_item_missing', message: 'Item da recompensa não existe no catálogo.' });
    db.prepare('INSERT OR IGNORE INTO inventory(userId,itemId) VALUES(?,?)').run(user.id, item.id);
    auditLog(db, user.id, 'jogador', 'pass_claim_item', String(level), `Resgatou o item ${item.name} do passe (nível ${level}).`);
  }
  db.prepare('INSERT INTO pass_claims(userId,level) VALUES(?,?)').run(user.id, level);
  const fresh = db.prepare('SELECT * FROM users WHERE id=?').get(user.id);
  res.json({ ok: true, reward, player: publicPlayer(fresh) });
});

// ---------------------------------------------------------------------------
// Partidas (HTTP)
// ---------------------------------------------------------------------------
app.post('/api/matches/create', auth, maintenanceGuard, (req, res) => {
  const mode = req.body?.mode || 'solo';
  if (!['solo', 'duo', 'squad'].includes(mode)) {
    return res.status(400).json({ error: 'invalid_mode', message: 'mode deve ser solo, duo ou squad.' });
  }
  const season = seasonInfo();
  const r = db.prepare("INSERT INTO matches(mode,status,season,createdBy) VALUES(?, 'lobby', ?, ?)").run(mode, season.id, req.user.id);
  const row = db.prepare('SELECT * FROM matches WHERE id=?').get(r.lastInsertRowid);
  manager.createRuntime(row);
  res.status(201).json({ matchId: String(row.id), mode: row.mode, status: row.status, season: row.season, createdAt: row.createdAt });
});

app.get('/api/matches', auth, (req, res) => {
  const rows = db.prepare(
    `SELECT DISTINCT m.* FROM matches m
     LEFT JOIN match_players mp ON mp.matchId=m.id
     WHERE m.createdBy=? OR mp.playerId=? ORDER BY m.id DESC LIMIT 50`,
  ).all(req.user.id, String(req.user.id));
  res.json({ matches: rows });
});

app.get('/api/matches/:id', auth, (req, res) => {
  const match = db.prepare('SELECT * FROM matches WHERE id=?').get(req.params.id);
  if (!match) return res.status(404).json({ error: 'match_not_found' });
  const isParticipant = match.createdBy === req.user.id
    || db.prepare('SELECT 1 FROM match_players WHERE matchId=? AND playerId=?').get(match.id, String(req.user.id));
  const isStaff = req.user.role !== 'jogador';
  if (!isParticipant && !isStaff) return res.status(403).json({ error: 'forbidden' });
  const players = db.prepare('SELECT * FROM match_players WHERE matchId=? ORDER BY placement ASC').all(match.id);
  res.json({ match, players });
});

// ---------------------------------------------------------------------------
// Admin
// ---------------------------------------------------------------------------
const admin = express.Router();
admin.use(auth);
admin.use((req, res, next) => {
  // Qualquer cargo de equipe pode bater nas rotas admin; cada rota exige sua permissão.
  if (req.user.role === 'jogador') return res.status(403).json({ error: 'forbidden', message: 'Rota administrativa.' });
  next();
});

admin.get('/players', requirePerm('players.read'), (req, res) => {
  const q = (req.query.q || '').trim();
  const limit = Math.max(1, Math.min(200, parseInt(req.query.limit, 10) || 100));
  const rows = q
    ? db.prepare('SELECT * FROM users WHERE username LIKE ? OR displayName LIKE ? ORDER BY id DESC LIMIT ?').all(`%${q}%`, `%${q}%`, limit)
    : db.prepare('SELECT * FROM users ORDER BY id DESC LIMIT ?').all(limit);
  res.json({ players: rows.map(publicPlayer) });
});

admin.post('/players/:id/diamonds', requirePerm('diamonds'), (req, res) => {
  const delta = parseInt(req.body?.delta, 10);
  const reason = String(req.body?.reason || '').trim();
  if (!Number.isFinite(delta) || delta === 0) return res.status(400).json({ error: 'invalid_delta', message: 'delta deve ser um inteiro diferente de zero.' });
  const target = db.prepare('SELECT * FROM users WHERE id=?').get(req.params.id);
  if (!target) return res.status(404).json({ error: 'user_not_found' });
  const next = Math.max(0, target.diamonds + delta);
  db.prepare('UPDATE users SET diamonds=? WHERE id=?').run(next, target.id);
  auditLog(db, req.user.id, req.user.role, delta > 0 ? 'diamonds_grant' : 'diamonds_remove', String(target.id),
    `${delta > 0 ? '+' : ''}${delta} diamantes para ${target.username} (${target.diamonds} -> ${next}). Motivo: ${reason || 'sem motivo'}`);
  res.json({ ok: true, player: publicPlayer(db.prepare('SELECT * FROM users WHERE id=?').get(target.id)) });
});

admin.post('/players/:id/rank', requirePerm('rank'), (req, res) => {
  const rankPoints = parseInt(req.body?.rankPoints, 10);
  if (!Number.isFinite(rankPoints) || rankPoints < 0) return res.status(400).json({ error: 'invalid_rankPoints', message: 'rankPoints deve ser um inteiro >= 0.' });
  const target = db.prepare('SELECT * FROM users WHERE id=?').get(req.params.id);
  if (!target) return res.status(404).json({ error: 'user_not_found' });
  db.prepare('UPDATE users SET rankPoints=? WHERE id=?').run(rankPoints, target.id);
  auditLog(db, req.user.id, req.user.role, 'rank_set', String(target.id), `Patente de ${target.username}: ${target.rankPoints} -> ${rankPoints} (${rankTier(rankPoints)}).`);
  res.json({ ok: true, player: publicPlayer(db.prepare('SELECT * FROM users WHERE id=?').get(target.id)) });
});

admin.post('/players/:id/verified', requirePerm('verified'), (req, res) => {
  const verified = req.body?.verified ? 1 : 0;
  const target = db.prepare('SELECT * FROM users WHERE id=?').get(req.params.id);
  if (!target) return res.status(404).json({ error: 'user_not_found' });
  db.prepare('UPDATE users SET verified=? WHERE id=?').run(verified, target.id);
  auditLog(db, req.user.id, req.user.role, verified ? 'verified_grant' : 'verified_remove', String(target.id),
    verified ? `Selo de verificado concedido a ${target.username}.` : `Selo de verificado removido de ${target.username}.`);
  res.json({ ok: true, verified: !!verified });
});

admin.post('/players/:id/ban', requirePerm('ban'), (req, res) => {
  const reason = String(req.body?.reason || '').trim();
  const target = db.prepare('SELECT * FROM users WHERE id=?').get(req.params.id);
  if (!target) return res.status(404).json({ error: 'user_not_found' });
  if (target.role === 'proprietario') return res.status(403).json({ error: 'forbidden', message: 'O proprietário não pode ser banido.' });
  db.prepare('UPDATE users SET banned=1, banReason=? WHERE id=?').run(reason, target.id);
  auditLog(db, req.user.id, req.user.role, 'ban', String(target.id), `Banido ${target.username}. Motivo: ${reason || 'sem motivo'}`);
  res.json({ ok: true, banned: true });
});

admin.post('/players/:id/unban', requirePerm('ban'), (req, res) => {
  const target = db.prepare('SELECT * FROM users WHERE id=?').get(req.params.id);
  if (!target) return res.status(404).json({ error: 'user_not_found' });
  db.prepare('UPDATE users SET banned=0, banReason=? WHERE id=?').run('', target.id);
  auditLog(db, req.user.id, req.user.role, 'unban', String(target.id), `Desbanido ${target.username}.`);
  res.json({ ok: true, banned: false });
});

admin.post('/players/:id/grant-item', requirePerm('items'), (req, res) => {
  const { itemId } = req.body || {};
  const target = db.prepare('SELECT * FROM users WHERE id=?').get(req.params.id);
  const item = db.prepare('SELECT * FROM items WHERE id=?').get(itemId);
  if (!target || !item) return res.status(404).json({ error: 'not_found', message: 'Jogador ou item não encontrado.' });
  db.prepare('INSERT OR IGNORE INTO inventory(userId,itemId) VALUES(?,?)').run(target.id, item.id);
  auditLog(db, req.user.id, req.user.role, 'grant_item', String(target.id), `Item ${item.name} entregue a ${target.username}.`);
  res.json({ ok: true, item });
});

admin.post('/staff', requirePerm('staff'), (req, res) => {
  const { username, password, role } = req.body || {};
  if (!validUsername(username)) return res.status(400).json({ error: 'invalid_username' });
  if (!validPassword(password)) return res.status(400).json({ error: 'invalid_password', message: 'Senha com no mínimo 8 caracteres.' });
  if (!['administrador', 'moderador', 'suporte'].includes(role)) {
    return res.status(400).json({ error: 'invalid_role', message: 'Cargo deve ser administrador, moderador ou suporte.' });
  }
  // Administrador só cria moderador/suporte (nunca outro administrador).
  if (req.user.role === 'administrador' && role === 'administrador') {
    return res.status(403).json({ error: 'forbidden', message: 'Administrador só pode criar moderador ou suporte.' });
  }
  try {
    const r = db.prepare('INSERT INTO users(username,displayName,passwordHash,role) VALUES(?,?,?,?)')
      .run(username.trim(), username.trim(), hashPassword(password), role);
    auditLog(db, req.user.id, req.user.role, 'staff_create', String(r.lastInsertRowid), `Conta de equipe ${username} criada com cargo ${role}.`);
    res.status(201).json({ ok: true, id: r.lastInsertRowid, username: username.trim(), role });
  } catch {
    res.status(400).json({ error: 'username_taken', message: 'Usuário já existe.' });
  }
});

admin.get('/staff', requirePerm('staff'), (req, res) => {
  const rows = db.prepare("SELECT * FROM users WHERE role IN ('proprietario','administrador','moderador','suporte') ORDER BY id").all();
  res.json({ staff: rows.map(publicPlayer) });
});

admin.delete('/staff/:id', requirePerm('staff'), (req, res) => {
  const target = db.prepare('SELECT * FROM users WHERE id=?').get(req.params.id);
  if (!target) return res.status(404).json({ error: 'not_found', message: 'Usuário não encontrado.' });
  if (target.role === 'proprietario') return res.status(403).json({ error: 'forbidden', message: 'O proprietário não pode ser removido.' });
  if (target.id === req.user.id) return res.status(403).json({ error: 'forbidden', message: 'Você não pode remover a sua própria conta.' });
  db.prepare('DELETE FROM users WHERE id=?').run(target.id);
  auditLog(db, req.user.id, req.user.role, 'staff_remove', String(target.id), `Conta de equipe ${target.username} (${target.role}) removida.`);
  res.json({ ok: true, username: target.username });
});

admin.post('/items', requirePerm('items'), (req, res) => {
  const { id, name, type, price, rarity } = req.body || {};
  if (!id || !name || !['skin', 'personagem', 'arma'].includes(type) || !Number.isFinite(parseInt(price, 10))) {
    return res.status(400).json({ error: 'invalid_item', message: 'Informe id, name, type (skin/personagem/arma) e price.' });
  }
  db.prepare('INSERT INTO items(id,name,type,price,rarity,season) VALUES(?,?,?,?,?,?) ON CONFLICT(id) DO UPDATE SET name=excluded.name, type=excluded.type, price=excluded.price, rarity=excluded.rarity')
    .run(String(id), String(name), type, parseInt(price, 10), String(rarity || 'Comum'), seasonInfo().id);
  auditLog(db, req.user.id, req.user.role, 'item_upsert', String(id), `Item ${name} (${type}, ${price} diamantes) criado/atualizado.`);
  res.json({ ok: true, item: db.prepare('SELECT * FROM items WHERE id=?').get(String(id)) });
});

admin.get('/announcements', requirePerm('announcements.read', 'announcements'), (req, res) => {
  res.json({ announcements: db.prepare('SELECT * FROM announcements ORDER BY id DESC LIMIT 50').all() });
});

admin.post('/announcements', requirePerm('announcements'), (req, res) => {
  const message = String(req.body?.message || '').trim();
  if (!message) return res.status(400).json({ error: 'invalid_message', message: 'Informe a mensagem do aviso.' });
  const r = db.prepare('INSERT INTO announcements(message,createdBy) VALUES(?,?)').run(message, req.user.id);
  auditLog(db, req.user.id, req.user.role, 'announcement_create', String(r.lastInsertRowid), `Aviso: ${message}`);
  manager.announce(message);
  res.status(201).json({ ok: true, id: r.lastInsertRowid, message });
});

admin.post('/maintenance', requirePerm('maintenance'), (req, res) => {
  const enabled = !!req.body?.enabled;
  const message = String(req.body?.message || '');
  setSetting(db, 'maintenance', enabled ? '1' : '0');
  setSetting(db, 'maintenance_message', message);
  auditLog(db, req.user.id, req.user.role, enabled ? 'maintenance_on' : 'maintenance_off', 'servidor', message ? `Mensagem: ${message}` : '');
  res.json({ ok: true, maintenance: enabled, message });
});

admin.get('/audit', requirePerm('audit'), (req, res) => {
  const limit = Math.max(1, Math.min(500, parseInt(req.query.limit, 10) || 100));
  res.json({ audit: db.prepare('SELECT * FROM audit_logs ORDER BY id DESC LIMIT ?').all(limit) });
});

admin.get('/backup', requirePerm('*'), (req, res) => {
  // Somente proprietário (PERMS proprietario=['*']; requirePerm('*') só passa p/ ele).
  if (req.user.role !== 'proprietario') return res.status(403).json({ error: 'forbidden', message: 'Backup só para o proprietário.' });
  try { db.exec('PRAGMA wal_checkpoint(TRUNCATE)'); } catch { /* segue mesmo assim */ }
  res.download(DB_PATH, 'game.db', (err) => {
    if (err && !res.headersSent) res.status(500).json({ error: 'backup_failed', message: err.message });
  });
});

admin.get('/matches', requirePerm('matches.read'), (req, res) => {
  const rows = db.prepare(
    `SELECT m.*, (SELECT COUNT(*) FROM match_players mp WHERE mp.matchId=m.id) AS players
     FROM matches m ORDER BY m.id DESC LIMIT 100`,
  ).all();
  res.json({ matches: rows });
});

app.use('/api/admin', admin);

// ---------------------------------------------------------------------------
// Painel estático (../panel) — painel integrado, mesmo banco do jogo.
// ---------------------------------------------------------------------------
if (fs.existsSync(PANEL_DIR)) {
  app.use('/panel', express.static(PANEL_DIR));
  app.get('/panel', (req, res) => res.redirect('/panel/'));
} else {
  app.get('/panel', (req, res) => res.status(404).json({ error: 'panel_not_found', message: 'Pasta ../panel não encontrada.' }));
}

app.use((req, res) => res.status(404).json({ error: 'not_found', message: 'Rota não encontrada.' }));
app.use((err, req, res, next) => {
  console.error(err);
  res.status(500).json({ error: 'internal_error', message: err.message });
});

// ---------------------------------------------------------------------------
// WebSocket — GET /ws?token=JWT (plain `ws`, sem Socket.IO).
// ---------------------------------------------------------------------------
const server = http.createServer(app);
const wss = new WebSocketServer({ noServer: true });

server.on('upgrade', (req, socket, head) => {
  const url = new URL(req.url, 'http://localhost');
  if (url.pathname !== '/ws') { socket.destroy(); return; }
  const data = verifyToken(SECRET, url.searchParams.get('token'));
  if (!data) { socket.write('HTTP/1.1 401 Unauthorized\r\n\r\n'); socket.destroy(); return; }
  wss.handleUpgrade(req, socket, head, (ws) => {
    ws.userId = data.sub;
    ws.username = data.username;
    manager.addConnection(data.sub, ws);
    ws.on('message', (raw) => {
      let msg;
      try { msg = JSON.parse(raw.toString()); } catch {
        ws.send(JSON.stringify({ type: 'error', code: 'invalid_json', message: 'Mensagem deve ser JSON.' }));
        return;
      }
      manager.handleMessage(data.sub, msg);
    });
    ws.on('close', () => manager.removeConnection(data.sub));
    ws.on('error', () => manager.removeConnection(data.sub));
    ws.send(JSON.stringify({ type: 'connected', userId: data.sub, username: data.username }));
  });
});

if (require.main === module) {
  server.listen(PORT, () => {
    console.log(`FF 25 backend na porta ${PORT} (DB: ${DB_PATH})`);
  });
}

module.exports = { app, server, db, manager };
