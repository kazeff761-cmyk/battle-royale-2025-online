'use strict';

const crypto = require('crypto');
const bcrypt = require('bcryptjs');

const ROLE_RANK = { jogador: 0, suporte: 1, moderador: 2, administrador: 3, proprietario: 4 };
const STAFF_ROLES = ['suporte', 'moderador', 'administrador', 'proprietario'];
const TOKEN_TTL_MS = 8 * 3600 * 1000; // 8h

function getJwtSecret() {
  return process.env.JWT_SECRET || 'dev-jwt-secret-change-me';
}

function b64url(input) {
  return Buffer.from(input).toString('base64url');
}

// Token HMAC-SHA256: base64url(payload).base64url(sig)
// payload: { sub, username, role, exp }
function signToken(user) {
  const payload = {
    sub: user.id,
    username: user.username,
    role: user.role,
    exp: Date.now() + TOKEN_TTL_MS,
  };
  const payloadB64 = b64url(JSON.stringify(payload));
  const sig = crypto.createHmac('sha256', getJwtSecret()).update(payloadB64).digest('base64url');
  return `${payloadB64}.${sig}`;
}

function verifyToken(token) {
  if (typeof token !== 'string') return null;
  const parts = token.split('.');
  if (parts.length !== 2) return null;
  const [payloadB64, sig] = parts;
  const expected = crypto.createHmac('sha256', getJwtSecret()).update(payloadB64).digest('base64url');
  const sigBuf = Buffer.from(sig);
  const expBuf = Buffer.from(expected);
  if (sigBuf.length !== expBuf.length || !crypto.timingSafeEqual(sigBuf, expBuf)) return null;
  let payload;
  try {
    payload = JSON.parse(Buffer.from(payloadB64, 'base64url').toString('utf8'));
  } catch {
    return null;
  }
  if (!payload || typeof payload.sub !== 'number' || !payload.username || !payload.role) return null;
  if (typeof payload.exp !== 'number' || payload.exp <= Date.now()) return null;
  return payload;
}

function hashPassword(password) {
  return bcrypt.hashSync(password, 10);
}

function checkPassword(password, hash) {
  try {
    return bcrypt.compareSync(password, hash);
  } catch {
    return false;
  }
}

// Middleware: exige Authorization: Bearer <token>. Anexa req.user {sub, username, role}.
function authRequired(req, res, next) {
  const header = req.headers.authorization || '';
  const match = header.match(/^Bearer\s+(.+)$/);
  const payload = match ? verifyToken(match[1]) : null;
  if (!payload) {
    return res.status(401).json({ error: 'unauthorized', message: 'Token inválido ou ausente.' });
  }
  req.user = payload;
  return next();
}

// Middleware: exige papel mínimo na hierarquia
// proprietario > administrador > moderador > suporte > jogador.
function requireMinRole(role) {
  return (req, res, next) => {
    const rank = ROLE_RANK[req.user.role] ?? 0;
    if (rank < (ROLE_RANK[role] ?? 0)) {
      return res.status(403).json({ error: 'forbidden', message: 'Sem permissão para esta ação.' });
    }
    return next();
  };
}

// Middleware: exige um dos papéis listados.
function requireRole(...roles) {
  return (req, res, next) => {
    if (!roles.includes(req.user.role)) {
      return res.status(403).json({ error: 'forbidden', message: 'Sem permissão para esta ação.' });
    }
    return next();
  };
}

module.exports = {
  ROLE_RANK,
  STAFF_ROLES,
  signToken,
  verifyToken,
  hashPassword,
  checkPassword,
  authRequired,
  requireMinRole,
  requireRole,
};
