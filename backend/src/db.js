'use strict';

const fs = require('fs');
const path = require('path');
const Database = require('better-sqlite3');
const { ITEMS } = require('./data');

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
  banReason TEXT,
  kills INTEGER NOT NULL DEFAULT 0,
  wins INTEGER NOT NULL DEFAULT 0,
  matches INTEGER NOT NULL DEFAULT 0,
  createdAt TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS items (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  type TEXT NOT NULL,
  price INTEGER NOT NULL,
  rarity TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS inventory (
  userId INTEGER NOT NULL,
  itemId TEXT NOT NULL,
  equipped INTEGER NOT NULL DEFAULT 0,
  PRIMARY KEY (userId, itemId),
  FOREIGN KEY (userId) REFERENCES users(id),
  FOREIGN KEY (itemId) REFERENCES items(id)
);
CREATE TABLE IF NOT EXISTS friends (
  userId INTEGER NOT NULL,
  friendId INTEGER NOT NULL,
  status TEXT NOT NULL,
  PRIMARY KEY (userId, friendId),
  FOREIGN KEY (userId) REFERENCES users(id),
  FOREIGN KEY (friendId) REFERENCES users(id)
);
CREATE TABLE IF NOT EXISTS matches (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  mode TEXT NOT NULL,
  status TEXT NOT NULL,
  winnerId INTEGER,
  startedAt TEXT,
  endedAt TEXT
);
CREATE TABLE IF NOT EXISTS match_players (
  matchId INTEGER NOT NULL,
  userId INTEGER NOT NULL,
  placement INTEGER,
  kills INTEGER NOT NULL DEFAULT 0,
  xpEarned INTEGER NOT NULL DEFAULT 0,
  diamondsEarned INTEGER NOT NULL DEFAULT 0,
  PRIMARY KEY (matchId, userId),
  FOREIGN KEY (matchId) REFERENCES matches(id),
  FOREIGN KEY (userId) REFERENCES users(id)
);
CREATE TABLE IF NOT EXISTS season_pass_claims (
  userId INTEGER NOT NULL,
  seasonId TEXT NOT NULL,
  level INTEGER NOT NULL,
  PRIMARY KEY (userId, seasonId, level),
  FOREIGN KEY (userId) REFERENCES users(id)
);
CREATE TABLE IF NOT EXISTS audit (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  actorUsername TEXT NOT NULL,
  action TEXT NOT NULL,
  target TEXT,
  details TEXT,
  createdAt TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS settings (
  key TEXT PRIMARY KEY,
  value TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS announcements (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  text TEXT NOT NULL,
  createdAt TEXT NOT NULL
);
`;

function initDb(dbPath) {
  const resolved = path.resolve(dbPath);
  fs.mkdirSync(path.dirname(resolved), { recursive: true });
  const db = new Database(resolved);
  db.exec(SCHEMA);

  // Catálogo de itens (idempotente).
  const insertItem = db.prepare(
    'INSERT OR IGNORE INTO items (id, name, type, price, rarity) VALUES (?, ?, ?, ?, ?)'
  );
  const seedItems = db.transaction(() => {
    for (const item of ITEMS) insertItem.run(item.id, item.name, item.type, item.price, item.rarity);
  });
  seedItems();

  // Temporada atual: criada na 1ª inicialização, termina em 90 dias.
  const seasonId = process.env.SEASON_ID || 'S2025';
  const seasonName = process.env.SEASON_NAME || 'Horizonte Final';
  const endsAt = new Date(Date.now() + 90 * 24 * 3600 * 1000).toISOString();
  const insertSetting = db.prepare(
    "INSERT INTO settings (key, value) SELECT ?, ? WHERE NOT EXISTS (SELECT 1 FROM settings WHERE key = ?)"
  );
  const seedSettings = db.transaction(() => {
    insertSetting.run('season_id', seasonId, 'season_id');
    insertSetting.run('season_name', seasonName, 'season_name');
    insertSetting.run('season_ends_at', endsAt, 'season_ends_at');
    insertSetting.run('maintenance', '0', 'maintenance');
  });
  seedSettings();

  return db;
}

function getSetting(db, key) {
  const row = db.prepare('SELECT value FROM settings WHERE key = ?').get(key);
  return row ? row.value : null;
}

function setSetting(db, key, value) {
  db.prepare(
    'INSERT INTO settings (key, value) VALUES (?, ?) ON CONFLICT(key) DO UPDATE SET value = excluded.value'
  ).run(key, value);
}

function audit(db, actorUsername, action, target, details) {
  db.prepare(
    'INSERT INTO audit (actorUsername, action, target, details, createdAt) VALUES (?, ?, ?, ?, ?)'
  ).run(actorUsername, action, target || null, details || null, new Date().toISOString());
}

// Visão pública do usuário (nunca expõe passwordHash).
function publicUser(row) {
  if (!row) return null;
  return {
    id: row.id,
    username: row.username,
    displayName: row.displayName,
    role: row.role,
    diamonds: row.diamonds,
    xp: row.xp,
    level: row.level,
    rankPoints: row.rankPoints,
    verified: !!row.verified,
    banned: !!row.banned,
    kills: row.kills,
    wins: row.wins,
    matches: row.matches,
  };
}

function getUserByUsername(db, username) {
  return db.prepare('SELECT * FROM users WHERE username = ?').get(username);
}

function getUserById(db, id) {
  return db.prepare('SELECT * FROM users WHERE id = ?').get(id);
}

// Mapa de itens equipados: { skin, personagem, arma } (ids ou null).
function getEquipped(db, userId) {
  const rows = db
    .prepare(
      `SELECT i.id, i.type FROM inventory inv
       JOIN items i ON i.id = inv.itemId
       WHERE inv.userId = ? AND inv.equipped = 1`
    )
    .all(userId);
  const equipped = { skin: null, personagem: null, arma: null };
  for (const row of rows) {
    if (row.type === 'skin') equipped.skin = row.id;
    else if (row.type === 'personagem') equipped.personagem = row.id;
    else if (row.type === 'arma') equipped.arma = row.id;
  }
  return equipped;
}

module.exports = {
  initDb,
  getSetting,
  setSetting,
  audit,
  publicUser,
  getUserByUsername,
  getUserById,
  getEquipped,
};
