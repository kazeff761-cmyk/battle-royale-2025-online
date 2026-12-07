'use strict';
/**
 * Autenticação por token HMAC-SHA256 (sem dependência extra de JWT).
 * Formato: base64url(header) + '.' + base64url(payload) + '.' + base64url(sig)
 * payload: { sub, username, role, iat, exp } — expiração de 8h, emissor br2025.
 * Senhas: bcryptjs (hashSync/compareSync).
 */
const crypto = require('crypto');
const bcrypt = require('bcryptjs');

const ISSUER = 'br2025';
const TOKEN_TTL_MS = 8 * 60 * 60 * 1000;

function b64url(buf) {
  return Buffer.from(buf).toString('base64url');
}

function signToken(secret, user) {
  const header = b64url(JSON.stringify({ alg: 'HS256', typ: 'JWT' }));
  const now = Date.now();
  const payload = b64url(JSON.stringify({
    iss: ISSUER,
    sub: user.id,
    username: user.username,
    role: user.role,
    iat: now,
    exp: now + TOKEN_TTL_MS,
  }));
  const sig = crypto.createHmac('sha256', secret).update(`${header}.${payload}`).digest('base64url');
  return `${header}.${payload}.${sig}`;
}

function verifyToken(secret, token) {
  if (!token || typeof token !== 'string') return null;
  const parts = token.split('.');
  if (parts.length !== 3) return null;
  const [header, payload, sig] = parts;
  const expected = crypto.createHmac('sha256', secret).update(`${header}.${payload}`).digest('base64url');
  const a = Buffer.from(sig);
  const b = Buffer.from(expected);
  if (a.length !== b.length || !crypto.timingSafeEqual(a, b)) return null;
  let data;
  try {
    data = JSON.parse(Buffer.from(payload, 'base64url').toString('utf8'));
  } catch {
    return null;
  }
  if (data.iss !== ISSUER || typeof data.sub !== 'number' || Date.now() > data.exp) return null;
  return data;
}

function hashPassword(password) {
  return bcrypt.hashSync(password, 10);
}

function checkPassword(password, hash) {
  return bcrypt.compareSync(password, hash);
}

/** Middleware Express: exige Bearer válido e carrega o usuário do banco. */
function requireAuth(db, secret) {
  return (req, res, next) => {
    const auth = req.headers.authorization || '';
    const token = auth.startsWith('Bearer ') ? auth.slice(7) : null;
    const data = verifyToken(secret, token);
    if (!data) return res.status(401).json({ error: 'unauthorized', message: 'Token inválido ou expirado.' });
    const user = db.prepare('SELECT * FROM users WHERE id=?').get(data.sub);
    if (!user) return res.status(401).json({ error: 'unauthorized', message: 'Usuário não encontrado.' });
    req.user = user;
    req.tokenData = data;
    next();
  };
}

/**
 * Mapa de permissões por cargo (validado no servidor em cada rota).
 * proprietario: tudo. administrador: players/diamonds/rank/verified/items/
 * announcements/maintenance/staff-create-moderador-suporte (+ban, audit,
 * matches.read). moderador: ban/unban/announcements. suporte: somente
 * leitura de players e announcements.
 */
const PERMS = {
  proprietario: ['*'],
  administrador: ['players.read', 'diamonds', 'rank', 'verified', 'items', 'announcements', 'maintenance', 'staff', 'audit', 'matches.read', 'ban'],
  moderador: ['players.read', 'announcements', 'ban', 'matches.read'],
  suporte: ['players.read', 'announcements.read', 'matches.read'],
};

function can(user, perm) {
  if (!user) return false;
  const list = PERMS[user.role] || [];
  return list.includes('*') || list.includes(perm);
}

/** Middleware: exige uma das permissões listadas. */
function requirePerm(...perms) {
  return (req, res, next) => {
    if (!req.user) return res.status(401).json({ error: 'unauthorized' });
    if (perms.some((p) => can(req.user, p))) return next();
    return res.status(403).json({ error: 'forbidden', message: `O cargo ${req.user.role} não pode fazer isso.` });
  };
}

module.exports = {
  ISSUER,
  TOKEN_TTL_MS,
  signToken,
  verifyToken,
  hashPassword,
  checkPassword,
  requireAuth,
  requirePerm,
  can,
  PERMS,
};
