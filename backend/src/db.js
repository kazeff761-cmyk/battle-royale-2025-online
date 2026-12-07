'use strict';
/**
 * Persistência SQLite (node:sqlite DatabaseSync, arquivo data/game.db, WAL).
 * Tabelas: users, friends, matches, match_players, items, inventory,
 * pass_claims, season_pass_claims, announcements, audit_logs, settings.
 * Padrões reutilizados do painel admin: permissões validadas no servidor,
 * auditoria de toda mutação admin e de toda mudança de diamantes.
 */
const fs = require('fs');
const path = require('path');
const { DatabaseSync } = require('node:sqlite');
const { levelFromXp, rankTier } = require('./rank');

/** Catálogo inicial (~12 itens: skins/personagens/armas, 50–1500 diamantes). */
const SEED_ITEMS = [
  { id: 'skin-selva', name: 'Camuflagem Selva', type: 'skin', price: 150, rarity: 'Comum' },
  { id: 'skin-lobo', name: 'Lobo Cinzento', type: 'skin', price: 300, rarity: 'Raro' },
  { id: 'skin-neon', name: 'Neon Urbano', type: 'skin', price: 800, rarity: 'Épico' },
  { id: 'skin-dourada', name: 'Dourada Real', type: 'skin', price: 1200, rarity: 'Épico' },
  { id: 'pers-rafa', name: 'Rafa — Tanque', type: 'personagem', price: 500, rarity: 'Raro' },
  { id: 'pers-luna', name: 'Luna — Médica', type: 'personagem', price: 900, rarity: 'Épico' },
  { id: 'pers-kai', name: 'Kai — Atirador', type: 'personagem', price: 1000, rarity: 'Lendário' },
  { id: 'arma-pistola', name: 'Pistola Relâmpago', type: 'arma', price: 50, rarity: 'Comum' },
  { id: 'arma-espingarda', name: 'Espingarda Fênix', type: 'arma', price: 400, rarity: 'Raro' },
  { id: 'arma-m4', name: 'M4 Neon', type: 'arma', price: 700, rarity: 'Épico' },
  { id: 'arma-sniper', name: 'AWP Gelo', type: 'arma', price: 1100, rarity: 'Épico' },
  { id: 'arma-ak', name: 'AK-47 Dourada', type: 'arma', price: 1500, rarity: 'Lendário' },
];

const SCHEMA = `
CREATE TABLE IF NOT EXISTS users (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  username TEXT UNIQUE NOT NULL,
  displayName TEXT NOT NULL,
  passwordHash TEXT NOT NULL,
  role TEXT NOT NULL DEFAULT 'jogador',
  diamonds INTEGER NOT NULL DEFAULT 0,
  xp INTEGER NOT NULL DEFAULT 0,
  level INTEGER NOT NULL DEFAULT 1,
  rankPoints INTEGER NOT NULL DEFAULT 0,
  verified INTEGER NOT NULL DEFAULT 0,
  banned INTEGER NOT NULL DEFAULT 0,
  banReason TEXT NOT NULL DEFAULT '',
  kills INTEGER NOT NULL DEFAULT 0,
  wins INTEGER NOT NULL DEFAULT 0,
  matches INTEGER NOT NULL DEFAULT 0,
  equipped TEXT NOT NULL DEFAULT '{}',
  createdAt TEXT NOT NULL DEFAULT (datetime('now'))
);
CREATE TABLE IF NOT EXISTS friends (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  requesterId INTEGER NOT NULL REFERENCES users(id),
  addresseeId INTEGER NOT NULL REFERENCES users(id),
  status TEXT NOT NULL DEFAULT 'pending',
  createdAt TEXT NOT NULL DEFAULT (datetime('now')),
  UNIQUE(requesterId, addresseeId)
);
CREATE TABLE IF NOT EXISTS matches (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  mode TEXT NOT NULL DEFAULT 'solo',
  status TEXT NOT NULL DEFAULT 'lobby',
  season TEXT NOT NULL DEFAULT 'T1',
  createdBy INTEGER REFERENCES users(id),
  createdAt TEXT NOT NULL DEFAULT (datetime('now')),
  endedAt TEXT,
  winnerId TEXT
);
CREATE TABLE IF NOT EXISTS match_players (
  matchId INTEGER NOT NULL REFERENCES matches(id),
  playerId TEXT NOT NULL,
  isBot INTEGER NOT NULL DEFAULT 0,
  placement INTEGER,
  kills INTEGER NOT NULL DEFAULT 0,
  damage REAL NOT NULL DEFAULT 0,
  xpEarned INTEGER NOT NULL DEFAULT 0,
  alive INTEGER NOT NULL DEFAULT 1,
  PRIMARY KEY (matchId, playerId)
);
CREATE TABLE IF NOT EXISTS items (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  type TEXT NOT NULL,
  price INTEGER NOT NULL DEFAULT 0,
  rarity TEXT NOT NULL DEFAULT 'Comum',
  season TEXT NOT NULL DEFAULT 'T1'
);
CREATE TABLE IF NOT EXISTS inventory (
  userId INTEGER NOT NULL REFERENCES users(id),
  itemId TEXT NOT NULL REFERENCES items(id),
  acquiredAt TEXT NOT NULL DEFAULT (datetime('now')),
  PRIMARY KEY (userId, itemId)
);
CREATE TABLE IF NOT EXISTS pass_claims (
  userId INTEGER NOT NULL REFERENCES users(id),
  level INTEGER NOT NULL,
  claimedAt TEXT NOT NULL DEFAULT (datetime('now')),
  PRIMARY KEY (userId, level)
);
CREATE TABLE IF NOT EXISTS season_pass_claims (
  userId INTEGER NOT NULL REFERENCES users(id),
  seasonId TEXT NOT NULL,
  level INTEGER NOT NULL,
  claimedAt TEXT NOT NULL DEFAULT (datetime('now')),
  PRIMARY KEY (userId, seasonId, level)
);
CREATE TABLE IF NOT EXISTS announcements (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  message TEXT NOT NULL,
  createdAt TEXT NOT NULL DEFAULT (datetime('now')),
  createdBy INTEGER REFERENCES users(id)
);
CREATE TABLE IF NOT EXISTS audit_logs (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  actorId INTEGER,
  actorRole TEXT NOT NULL DEFAULT 'sistema',
  action TEXT NOT NULL,
  targetId TEXT NOT NULL DEFAULT '',
  details TEXT NOT NULL DEFAULT '',
  createdAt TEXT NOT NULL DEFAULT (datetime('now'))
);
CREATE TABLE IF NOT EXISTS settings (
  key TEXT PRIMARY KEY,
  value TEXT NOT NULL
);
`;

function initDb(dbPath) {
  const dir = path.dirname(dbPath);
  if (dir && dir !== '.') fs.mkdirSync(dir, { recursive: true });
  const db = new DatabaseSync(dbPath);
  db.exec('PRAGMA journal_mode=WAL');
  db.exec('PRAGMA foreign_keys=ON');
  db.exec(SCHEMA);

  // Temporada padrão (pode vir de env via seedSeason abaixo).
  const seasonId = process.env.SEASON_ID || 'T1';
  const seasonName = process.env.SEASON_NAME || 'Temporada 1 — Origens';
  const endsAt = new Date(Date.now() + 90 * 24 * 60 * 60 * 1000).toISOString();
  db.prepare("INSERT OR IGNORE INTO settings(key,value) VALUES('season_id',?)").run(seasonId);
  db.prepare("INSERT OR IGNORE INTO settings(key,value) VALUES('season_name',?)").run(seasonName);
  db.prepare("INSERT OR IGNORE INTO settings(key,value) VALUES('season_endsAt',?)").run(endsAt);
  db.prepare("INSERT OR IGNORE INTO settings(key,value) VALUES('maintenance','0')").run();
  db.prepare("INSERT OR IGNORE INTO settings(key,value) VALUES('maintenance_message','')").run();

  // Catálogo inicial (INSERT OR IGNORE: não sobrescreve itens editados).
  const insertItem = db.prepare(
    'INSERT OR IGNORE INTO items(id,name,type,price,rarity,season) VALUES(?,?,?,?,?,?)',
  );
  for (const it of SEED_ITEMS) insertItem.run(it.id, it.name, it.type, it.price, it.rarity, 'T1');
  return db;
}

function getSetting(db, key, fallback = null) {
  const row = db.prepare('SELECT value FROM settings WHERE key=?').get(key);
  return row ? row.value : fallback;
}

function setSetting(db, key, value) {
  db.prepare('INSERT INTO settings(key,value) VALUES(?,?) ON CONFLICT(key) DO UPDATE SET value=excluded.value')
    .run(key, String(value));
}

/** Toda mutação admin e toda mudança de diamantes passa por aqui. */
function auditLog(db, actorId, actorRole, action, targetId, details) {
  db.prepare('INSERT INTO audit_logs(actorId,actorRole,action,targetId,details) VALUES(?,?,?,?,?)')
    .run(actorId ?? null, actorRole || 'sistema', action, String(targetId ?? ''), details || '');
}

/** Visão pública do jogador — nunca inclui passwordHash. */
function publicPlayer(row) {
  if (!row) return null;
  let equipped = {};
  try { equipped = JSON.parse(row.equipped || '{}'); } catch { equipped = {}; }
  return {
    id: row.id,
    username: row.username,
    displayName: row.displayName,
    role: row.role,
    diamonds: row.diamonds,
    xp: row.xp,
    level: levelFromXp(row.xp),
    rankPoints: row.rankPoints,
    rankTier: rankTier(row.rankPoints),
    verified: !!row.verified,
    banned: !!row.banned,
    banReason: row.banReason || '',
    kills: row.kills,
    wins: row.wins,
    matches: row.matches,
    equipped,
    createdAt: row.createdAt,
  };
}

function refreshLevel(db, userId) {
  const row = db.prepare('SELECT xp FROM users WHERE id=?').get(userId);
  if (row) db.prepare('UPDATE users SET level=? WHERE id=?').run(levelFromXp(row.xp), userId);
}

module.exports = {
  SEED_ITEMS,
  initDb,
  getSetting,
  setSetting,
  auditLog,
  publicPlayer,
  refreshLevel,
};
