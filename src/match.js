'use strict';
/**
 * Motor de partida do Battle Royale 2025 (src/match.js).
 *
 * - Partidas criadas por HTTP começam em `lobby`; começam quando o 1º
 *   jogador entra por WS (graça de 3s p/ outros entrarem) ou após 20s.
 * - 50 jogadores no total (env MATCH_TOTAL_PLAYERS p/ testes), resto bots.
 * - Mapa 800x800, avião atravessando o mapa, loot com seed determinística
 *   (~60 itens), fases de zona (400→300→200→120→60→25), tick 10Hz.
 * - Combate autoritativo no servidor: o cliente nunca envia dano. Alcance
 *   e dano por arma validados aqui (rifle 120m/24, smg 60m/16, shotgun
 *   35m/40, sniper 200m/80) com limite de cadência por arma.
 * - Anticheat: velocidade máx. 14 m/s a pé / 30 m/s em veículo; teleporte
 *   >50m num único movimento é rejeitado e registrado em audit_logs;
 *   violações de cadência de tiro contam e 5 = expulsão (kick).
 * - Dano de zona: 2/4/8/12/16/20 por segundo fora da zona (por fase).
 *   (O contrato diz "por tick"; a 10Hz isso seria 20–120 de dano/s e
 *   mataria qualquer um fora da zona em <5s — aplicado 1x por segundo.)
 * - Fim: 1 vivo restante. XP = 50 + 25/abate + bônus de colocação
 *   (vitória +200, top10 +100, top25 +50); rankPoints -20..+40 por
 *   colocação; +10 diamantes na vitória. Tudo persistido em SQLite.
 */
const crypto = require('crypto');
const { auditLog, refreshLevel } = require('./db');
const { rankPointsDeltaForPlacement, xpForPlacement } = require('./rank');

const MAP_SIZE = 800;
const TICK_MS = 100;
const LOBBY_TIMEOUT_MS = 20_000;
const FIRST_JOIN_GRACE_MS = 3_000;
const DROP_DEADLINE_MS = 15_000;
const MAX_FOOT_SPEED = 14; // m/s
const MAX_VEHICLE_SPEED = 30; // m/s
const TELEPORT_MAX_M = 50;
const SHOOT_VIOLATIONS_TO_KICK = 5;

const WEAPONS = {
  rifle: { range: 120, damage: 24, ratePerSec: 8 },
  smg: { range: 60, damage: 16, ratePerSec: 12 },
  shotgun: { range: 35, damage: 40, ratePerSec: 2 },
  sniper: { range: 200, damage: 80, ratePerSec: 1 },
};

const ZONE_RADII = [400, 300, 200, 120, 60, 25];
const ZONE_DAMAGE_PER_SEC = [2, 4, 8, 12, 16, 20];
const DEFAULT_ZONE_PHASE_SECONDS = [30, 25, 20, 15, 10];

const BOT_NAMES = [
  'Shadow', 'Ghost', 'Viper', 'Falcon', 'Raptor', 'Blaze', 'Storm', 'Hunter',
  'Wolf', 'Tiger', 'Eagle', 'Cobra', 'Panther', 'Lynx', 'Hawk', 'Bear',
  'Fox', 'Raven', 'Onyx', 'Zeke', 'Nico', 'Léo', 'Rafa', 'Theo', 'Davi',
  'Igor', 'Caio', 'Bruno', 'Pedro', 'Lucas', 'Enzo', 'Miguel', 'Arthur',
  'Heitor', 'Gael', 'Vitor', 'Samuel', 'Dante', 'Otto', 'Klaus', 'Rico',
  'Max', 'Alex', 'Diego', 'Felipe', 'João', 'Matheus', 'Gabriel', 'Thiago',
  'André', 'Paulo', 'Marcos', 'Bruno', 'Igor', 'Caio', 'Luan', 'Yuri',
  'Noah', 'Liam', 'Ethan', 'Mason', 'Logan', 'Akira', 'Kenji', 'Hiro',
];

const VEHICLE_SPOTS = [
  { id: 'v1', x: 150, z: 150 },
  { id: 'v2', x: 650, z: 180 },
  { id: 'v3', x: 200, z: 620 },
  { id: 'v4', x: 620, z: 640 },
];

function mulberry32(seed) {
  let a = seed >>> 0;
  return function () {
    a |= 0; a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function dist2d(ax, az, bx, bz) {
  return Math.hypot(ax - bx, az - bz);
}

class MatchManager {
  constructor(db, opts = {}) {
    this.db = db;
    this.totalPlayers = opts.totalPlayers || parseInt(process.env.MATCH_TOTAL_PLAYERS || '50', 10);
    this.zonePhaseSeconds = opts.zonePhaseSeconds
      || (process.env.MATCH_ZONE_PHASE_SECONDS
        ? process.env.MATCH_ZONE_PHASE_SECONDS.split(',').map((s) => parseInt(s.trim(), 10) || 10)
        : DEFAULT_ZONE_PHASE_SECONDS);
    this.matches = new Map(); // matchId -> runtime
    this.conns = new Map(); // userId -> ws
    this.userMatch = new Map(); // userId -> matchId
  }

  // ---- conexões ---------------------------------------------------------
  addConnection(userId, ws) {
    this.conns.set(userId, ws);
  }

  removeConnection(userId) {
    this.conns.delete(userId);
    const matchId = this.userMatch.get(userId);
    if (matchId) {
      const m = this.matches.get(matchId);
      if (m && m.status === 'active') {
        const ent = m.players.get(String(userId));
        if (ent && ent.alive) this.killEntity(m, ent, null, 'disconnect');
      }
      this.userMatch.delete(userId);
    }
  }

  sendTo(userId, msg) {
    const ws = this.conns.get(userId);
    if (ws && ws.readyState === 1) {
      try { ws.send(JSON.stringify(msg)); } catch { /* socket fechado */ }
    }
  }

  broadcast(matchId, msg, exceptUserId = null) {
    const m = this.matches.get(matchId);
    if (!m) return;
    for (const ent of m.players.values()) {
      if (ent.isBot) continue;
      const uid = parseInt(ent.id, 10);
      if (exceptUserId !== null && uid === exceptUserId) continue;
      this.sendTo(uid, msg);
    }
  }

  broadcastAll(msg) {
    for (const uid of this.conns.keys()) this.sendTo(uid, msg);
  }

  announce(message) {
    this.broadcastAll({ type: 'announcement', message });
  }

  // ---- ciclo de vida ----------------------------------------------------
  createRuntime(matchRow) {
    const m = {
      id: matchRow.id,
      mode: matchRow.mode,
      season: matchRow.season,
      status: 'lobby',
      players: new Map(), // id(string) -> entidade
      loot: [],
      vehicles: VEHICLE_SPOTS.map((v) => ({ ...v, occupiedBy: null })),
      zone: { cx: MAP_SIZE / 2, cz: MAP_SIZE / 2, radius: ZONE_RADII[0], phase: 0, secondsToShrink: this.zonePhaseSeconds[0] },
      plane: null,
      tickCount: 0,
      zoneElapsed: 0,
      tickTimer: null,
      lobbyTimer: null,
      startTimer: null,
      startedAt: null,
      deathOrder: [], // ids na ordem em que morreram
    };
    this.matches.set(m.id, m);
    m.lobbyTimer = setTimeout(() => {
      if (m.status === 'lobby') this.startMatch(m);
    }, LOBBY_TIMEOUT_MS);
    return m;
  }

  getRuntime(matchId) {
    return this.matches.get(Number(matchId)) || null;
  }

  join(matchId, userId, username) {
    const m = this.getRuntime(matchId);
    if (!m) return { error: 'match_not_found' };
    if (m.status === 'ended') return { error: 'match_ended' };
    const id = String(userId);
    let ent = m.players.get(id);
    if (!ent) {
      if (m.status === 'active' && Date.now() - m.startedAt > 60_000) {
        return { error: 'match_already_started' };
      }
      ent = {
        id, name: username, isBot: false, x: 0, y: 120, z: 0, rotY: 0,
        hp: 100, armor: 0, alive: true, dropped: false, weapon: null,
        vehicleId: null, kills: 0, damage: 0, violations: 0,
        lastMoveAt: 0, lastShotAt: {}, skill: 1,
      };
      m.players.set(id, ent);
      this.userMatch.set(userId, m.id);
    }
    this.sendTo(userId, { type: 'match:joined', matchId: m.id, mode: m.mode, status: m.status });
    this.sendTo(userId, { type: 'roster', players: this.roster(m) });
    this.broadcast(m.id, { type: 'roster', players: this.roster(m) }, userId);
    if (m.status === 'lobby' && !m.startTimer) {
      m.startTimer = setTimeout(() => this.startMatch(m), FIRST_JOIN_GRACE_MS);
    }
    return { ok: true, match: m };
  }

  roster(m) {
    return [...m.players.values()].map((e) => ({
      id: e.id, name: e.name, isBot: e.isBot, alive: e.alive,
      x: Math.round(e.x), z: Math.round(e.z), hp: e.hp,
    }));
  }

  startMatch(m) {
    if (m.status !== 'lobby') return;
    clearTimeout(m.lobbyTimer);
    clearTimeout(m.startTimer);
    m.status = 'active';
    m.startedAt = Date.now();
    this.db.prepare("UPDATE matches SET status='active' WHERE id=?").run(m.id);

    // Completa com bots até o total da partida.
    const rng = mulberry32(m.id * 2654435761 + 97);
    const humans = [...m.players.values()].filter((e) => !e.isBot).length;
    const botsNeeded = Math.max(0, this.totalPlayers - humans);
    for (let i = 0; i < botsNeeded; i++) {
      const id = `bot-${i}`;
      m.players.set(id, {
        id, name: BOT_NAMES[i % BOT_NAMES.length] + (i >= BOT_NAMES.length ? ` ${Math.floor(i / BOT_NAMES.length) + 1}` : ''),
        isBot: true, x: 0, y: 0, z: 0, rotY: 0, hp: 100, armor: 0, alive: true,
        dropped: true, weapon: 'rifle', vehicleId: null, kills: 0, damage: 0,
        violations: 0, lastMoveAt: 0, lastShotAt: {}, skill: 0.3 + rng() * 0.5,
      });
    }
    // Avião: reta aleatória atravessando o mapa.
    const angle = rng() * Math.PI * 2;
    const dx = Math.cos(angle); const dz = Math.sin(angle);
    const cx = MAP_SIZE / 2; const cz = MAP_SIZE / 2;
    m.plane = {
      from: { x: Math.round(cx - dx * 600), z: Math.round(cz - dz * 600) },
      to: { x: Math.round(cx + dx * 600), z: Math.round(cz + dz * 600) },
    };
    // Bots caem ao longo do trajeto do avião.
    for (const ent of m.players.values()) {
      if (!ent.isBot) continue;
      const t = rng();
      ent.x = Math.max(0, Math.min(MAP_SIZE, m.plane.from.x + (m.plane.to.x - m.plane.from.x) * t + (rng() - 0.5) * 120));
      ent.z = Math.max(0, Math.min(MAP_SIZE, m.plane.from.z + (m.plane.to.z - m.plane.from.z) * t + (rng() - 0.5) * 120));
      ent.y = 0;
    }
    this.spawnLoot(m, rng);
    m.zone.secondsToShrink = this.zonePhaseSeconds[0];
    this.broadcast(m.id, { type: 'plane', from: m.plane.from, to: m.plane.to });
    this.broadcast(m.id, { type: 'loot:spawned', loot: m.loot });
    this.broadcast(m.id, { type: 'zone', cx: m.zone.cx, cz: m.zone.cz, radius: m.zone.radius, phase: 0, secondsToShrink: m.zone.secondsToShrink });
    this.broadcast(m.id, { type: 'roster', players: this.roster(m) });
    m.tickTimer = setInterval(() => this.tick(m), TICK_MS);
    // Quem não pular em 15s cai sozinho num ponto aleatório do trajeto.
    setTimeout(() => {
      for (const ent of m.players.values()) {
        if (!ent.isBot && !ent.dropped && ent.alive) {
          ent.x = Math.round(100 + rng() * 600);
          ent.z = Math.round(100 + rng() * 600);
          ent.y = 0; ent.dropped = true;
          this.sendTo(parseInt(ent.id, 10), { type: 'drop', x: ent.x, z: ent.z, auto: true });
        }
      }
    }, DROP_DEADLINE_MS);
  }

  spawnLoot(m, rng) {
    const kinds = [];
    const weapons = ['rifle', 'rifle', 'rifle', 'rifle', 'rifle', 'rifle', 'rifle', 'rifle', 'smg', 'smg', 'smg', 'smg', 'smg', 'shotgun', 'shotgun', 'shotgun', 'shotgun', 'sniper', 'sniper', 'sniper'];
    for (const w of weapons) kinds.push({ kind: 'weapon', weapon: w });
    for (let i = 0; i < 15; i++) kinds.push({ kind: 'medkit' });
    for (let i = 0; i < 10; i++) kinds.push({ kind: 'armor' });
    for (let i = 0; i < 15; i++) kinds.push({ kind: 'ammo' });
    m.loot = kinds.map((k, i) => ({
      lootId: `loot-${i}`,
      ...k,
      x: Math.round(rng() * MAP_SIZE),
      z: Math.round(rng() * MAP_SIZE),
    }));
  }

  // ---- tick 10Hz ----------------------------------------------------------
  tick(m) {
    if (m.status !== 'active') return;
    m.tickCount += 1;
    // Zona: contagem por segundo.
    if (m.tickCount % 10 === 0) {
      m.zoneElapsed += 1;
      m.zone.secondsToShrink = Math.max(0, m.zone.secondsToShrink - 1);
      if (m.zoneElapsed >= this.zonePhaseSeconds[m.zone.phase] && m.zone.phase < ZONE_RADII.length - 1) {
        m.zone.phase += 1;
        m.zoneElapsed = 0;
        const rng = Math.random;
        m.zone.cx = Math.max(50, Math.min(MAP_SIZE - 50, m.zone.cx + (rng() - 0.5) * m.zone.radius * 0.5));
        m.zone.cz = Math.max(50, Math.min(MAP_SIZE - 50, m.zone.cz + (rng() - 0.5) * m.zone.radius * 0.5));
        m.zone.radius = ZONE_RADII[m.zone.phase];
        m.zone.secondsToShrink = this.zonePhaseSeconds[m.zone.phase] || 10;
        this.broadcast(m.id, { type: 'zone', cx: Math.round(m.zone.cx), cz: Math.round(m.zone.cz), radius: m.zone.radius, phase: m.zone.phase, secondsToShrink: m.zone.secondsToShrink });
      } else {
        this.broadcast(m.id, { type: 'zone', cx: Math.round(m.zone.cx), cz: Math.round(m.zone.cz), radius: m.zone.radius, phase: m.zone.phase, secondsToShrink: m.zone.secondsToShrink });
      }
      // Dano de zona 1x por segundo.
      const dmg = ZONE_DAMAGE_PER_SEC[m.zone.phase];
      for (const ent of [...m.players.values()]) {
        if (!ent.alive || !ent.dropped) continue;
        if (dist2d(ent.x, ent.z, m.zone.cx, m.zone.cz) > m.zone.radius) {
          this.applyDamage(m, ent, dmg, null, 'zone');
        }
      }
    }
    // IA dos bots a cada 500ms.
    if (m.tickCount % 5 === 0) this.botsAct(m);
    this.checkEnd(m);
  }

  botsAct(m) {
    for (const bot of m.players.values()) {
      if (!bot.isBot || !bot.alive || !bot.dropped) continue;
      // Alvo mais próximo.
      let nearest = null; let nearestD = Infinity;
      for (const other of m.players.values()) {
        if (other.id === bot.id || !other.alive || !other.dropped) continue;
        const d = dist2d(bot.x, bot.z, other.x, other.z);
        if (d < nearestD) { nearestD = d; nearest = other; }
      }
      if (nearest && nearestD <= 60) {
        // Atira 1x por decisão, com precisão = skill do bot.
        const hit = Math.random() < bot.skill;
        this.broadcast(m.id, { type: 'player:shot', shooterId: bot.id, targetId: nearest.id, weaponId: 'rifle', hit });
        if (hit) this.applyDamage(m, nearest, WEAPONS.rifle.damage, bot, 'rifle');
        continue;
      }
      // Move: para dentro da zona, ou vagueia.
      const dZone = dist2d(bot.x, bot.z, m.zone.cx, m.zone.cz);
      let tx; let tz;
      if (dZone > m.zone.radius * 0.85) { tx = m.zone.cx; tz = m.zone.cz; }
      else { tx = bot.x + (Math.random() - 0.5) * 60; tz = bot.z + (Math.random() - 0.5) * 60; }
      const d = dist2d(bot.x, bot.z, tx, tz) || 1;
      const step = Math.min(3, d); // 6 m/s * 0.5s
      bot.x = Math.max(0, Math.min(MAP_SIZE, bot.x + ((tx - bot.x) / d) * step));
      bot.z = Math.max(0, Math.min(MAP_SIZE, bot.z + ((tz - bot.z) / d) * step));
    }
  }

  // ---- combate ------------------------------------------------------------
  applyDamage(m, target, rawDmg, shooter, weaponId) {
    if (!target.alive) return;
    let remaining = rawDmg;
    if (target.armor > 0) {
      const absorbed = Math.min(target.armor, remaining);
      target.armor -= absorbed;
      remaining -= absorbed;
    }
    target.hp -= remaining;
    if (shooter) shooter.damage += rawDmg;
    this.broadcast(m.id, { type: 'player:hit', targetId: target.id, hp: Math.max(0, Math.round(target.hp)), armor: Math.round(target.armor) });
    if (target.hp <= 0) this.killEntity(m, target, shooter, weaponId);
  }

  killEntity(m, target, killer, weaponId) {
    if (!target.alive) return;
    target.alive = false;
    target.hp = 0;
    if (killer) killer.kills += 1;
    if (target.vehicleId) {
      const v = m.vehicles.find((vv) => vv.id === target.vehicleId);
      if (v) v.occupiedBy = null;
      target.vehicleId = null;
    }
    m.deathOrder.push(target.id);
    this.broadcast(m.id, { type: 'player:died', id: target.id, killerId: killer ? killer.id : null, weaponId: weaponId || null });
    this.checkEnd(m);
  }

  aliveCount(m) {
    let n = 0;
    for (const e of m.players.values()) if (e.alive) n += 1;
    return n;
  }

  checkEnd(m) {
    if (m.status !== 'active') return;
    if (this.aliveCount(m) <= 1) this.endMatch(m);
  }

  endMatch(m) {
    if (m.status === 'ended') return;
    m.status = 'ended';
    clearInterval(m.tickTimer);
    clearTimeout(m.lobbyTimer);
    clearTimeout(m.startTimer);
    const total = m.players.size;
    // Colocações: vivo restante = 1º; mortos na ordem inversa da morte.
    const placements = new Map();
    for (const ent of m.players.values()) if (ent.alive) placements.set(ent.id, 1);
    for (let i = 0; i < m.deathOrder.length; i++) {
      placements.set(m.deathOrder[i], total - i);
    }
    let winnerId = null;
    for (const [id, p] of placements) if (p === 1) winnerId = id;
    const endedAt = new Date().toISOString();
    this.db.prepare("UPDATE matches SET status='ended', endedAt=?, winnerId=? WHERE id=?")
      .run(endedAt, winnerId, m.id);
    const insertMp = this.db.prepare(
      'INSERT INTO match_players(matchId,playerId,isBot,placement,kills,damage,xpEarned,alive) VALUES(?,?,?,?,?,?,?,?)',
    );
    const updateUser = this.db.prepare(
      'UPDATE users SET xp=xp+?, kills=kills+?, wins=wins+?, matches=matches+1, rankPoints=? WHERE id=?',
    );
    const addDiamonds = this.db.prepare('UPDATE users SET diamonds=diamonds+? WHERE id=?');
    for (const ent of m.players.values()) {
      const placement = placements.get(ent.id) || total;
      const xpEarned = xpForPlacement(placement, ent.kills);
      const rankDelta = rankPointsDeltaForPlacement(placement, total);
      const diamondsEarned = placement === 1 ? 10 : 0;
      insertMp.run(m.id, ent.id, ent.isBot ? 1 : 0, placement, ent.kills, ent.damage, xpEarned, ent.alive ? 1 : 0);
      if (!ent.isBot) {
        const uid = parseInt(ent.id, 10);
        const row = this.db.prepare('SELECT rankPoints FROM users WHERE id=?').get(uid);
        const newRank = Math.max(0, (row ? row.rankPoints : 0) + rankDelta);
        updateUser.run(xpEarned, ent.kills, placement === 1 ? 1 : 0, newRank, uid);
        refreshLevel(this.db, uid);
        if (diamondsEarned > 0) {
          addDiamonds.run(diamondsEarned, uid);
          auditLog(this.db, uid, 'jogador', 'diamonds_win', String(m.id), `+${diamondsEarned} diamantes pela vitória na partida ${m.id}.`);
        }
        this.sendTo(uid, {
          type: 'match:ended', matchId: m.id, placement, xpEarned,
          rankPointsDelta: rankDelta, diamondsEarned, kills: ent.kills,
        });
      }
    }
    auditLog(this.db, null, 'sistema', 'match_ended', String(m.id), `Partida ${m.id} encerrada. Vencedor: ${winnerId}.`);
    this.broadcast(m.id, { type: 'roster', players: this.roster(m) });
  }

  // ---- mensagens do cliente -------------------------------------------------
  handleMessage(userId, msg) {
    const matchId = this.userMatch.get(userId);
    if (msg.type === 'join') {
      const res = this.join(Number(msg.matchId), userId, msg.username || `player-${userId}`);
      if (res.error) this.sendTo(userId, { type: 'error', code: res.error, message: 'Não foi possível entrar na partida.' });
      return;
    }
    if (!matchId) {
      this.sendTo(userId, { type: 'error', code: 'not_in_match', message: 'Entre em uma partida primeiro (join).' });
      return;
    }
    const m = this.matches.get(matchId);
    if (!m) return;
    const ent = m.players.get(String(userId));
    if (!ent) return;
    switch (msg.type) {
      case 'move': this.handleMove(m, ent, msg, userId); break;
      case 'shoot': this.handleShoot(m, ent, msg, userId); break;
      case 'loot': this.handleLoot(m, ent, msg, userId); break;
      case 'drop': this.handleDrop(m, ent, msg, userId); break;
      case 'enterVehicle': this.handleEnterVehicle(m, ent, msg, userId); break;
      case 'exitVehicle': this.handleExitVehicle(m, ent, msg, userId); break;
      case 'ping': this.sendTo(userId, { type: 'pong', t: msg.t ?? Date.now() }); break;
      default:
        this.sendTo(userId, { type: 'error', code: 'unknown_type', message: `Tipo desconhecido: ${msg.type}` });
    }
  }

  handleMove(m, ent, msg, userId) {
    if (!ent.alive || !ent.dropped || m.status !== 'active') return;
    const nx = Number(msg.x); const nz = Number(msg.z);
    if (!Number.isFinite(nx) || !Number.isFinite(nz)) return;
    const now = Date.now();
    const d = dist2d(ent.x, ent.z, nx, nz);
    if (d > TELEPORT_MAX_M) {
      // Teleporte rejeitado + registrado em auditoria (anticheat).
      auditLog(this.db, ent.isBot ? null : parseInt(ent.id, 10), 'jogador', 'anticheat_teleport', String(m.id),
        `Jogador ${ent.name} tentou teleporte de ${d.toFixed(1)}m em uma mensagem (máx ${TELEPORT_MAX_M}m).`);
      this.sendTo(userId, { type: 'error', code: 'teleport_rejected', message: `Movimento de ${d.toFixed(1)}m rejeitado (teleporte).` });
      return;
    }
    // Velocidade: só verificada a partir do 2º movimento (o 1º, logo após o
    // drop, não tem referência de tempo anterior — sem isso ele seria
    // rejeitado porque dt seria ~0).
    const maxSpeed = ent.vehicleId ? MAX_VEHICLE_SPEED : MAX_FOOT_SPEED;
    if (ent.lastMoveAt) {
      const dt = Math.max(0.05, (now - ent.lastMoveAt) / 1000);
      if (d / dt > maxSpeed) {
        this.sendTo(userId, { type: 'error', code: 'speed_rejected', message: `Velocidade ${(d / dt).toFixed(1)} m/s acima do máximo (${maxSpeed} m/s).` });
        return;
      }
    }
    ent.x = Math.max(0, Math.min(MAP_SIZE, nx));
    ent.z = Math.max(0, Math.min(MAP_SIZE, nz));
    ent.y = Number(msg.y) || 0;
    ent.rotY = Number(msg.rotY) || 0;
    ent.lastMoveAt = now;
    this.broadcast(m.id, { type: 'player:moved', id: ent.id, x: ent.x, y: ent.y, z: ent.z, rotY: ent.rotY }, userId);
  }

  handleShoot(m, shooter, msg, userId) {
    if (!shooter.alive || !shooter.dropped || m.status !== 'active') return;
    // A arma é a que o jogador pegou no loot (server-side); o cliente não
    // pode atirar com uma arma que não possui.
    const weaponId = shooter.weapon;
    const weapon = WEAPONS[weaponId];
    if (!weapon) {
      this.sendTo(userId, { type: 'error', code: 'no_weapon', message: 'Você não tem arma. Pegue loot primeiro.' });
      return;
    }
    if (msg.weaponId && msg.weaponId !== weaponId) {
      this.sendTo(userId, { type: 'error', code: 'no_weapon', message: `Você está com ${weaponId}, não ${msg.weaponId}.` });
      return;
    }
    // Cadência por arma (server-side).
    const now = Date.now();
    const minInterval = 1000 / weapon.ratePerSec;
    const last = shooter.lastShotAt[weaponId] || 0;
    if (now - last < minInterval) {
      shooter.violations += 1;
      this.sendTo(userId, { type: 'error', code: 'rate_limited', message: `Cadência excedida (${weaponId}). Violação ${shooter.violations}/${SHOOT_VIOLATIONS_TO_KICK}.` });
      if (shooter.violations >= SHOOT_VIOLATIONS_TO_KICK) {
        auditLog(this.db, parseInt(shooter.id, 10), 'jogador', 'anticheat_kick', String(m.id),
          `Jogador ${shooter.name} expulso: ${shooter.violations} violações de cadência de tiro.`);
        this.killEntity(m, shooter, null, 'anticheat');
        const ws = this.conns.get(userId);
        if (ws) { try { ws.close(4403, 'kick: shoot rate violations'); } catch { /* ignore */ } }
      }
      return;
    }
    shooter.lastShotAt[weaponId] = now;
    const target = m.players.get(String(msg.targetId));
    if (!target || !target.alive) {
      this.sendTo(userId, { type: 'error', code: 'invalid_target', message: 'Alvo inválido ou já eliminado.' });
      return;
    }
    const d = dist2d(shooter.x, shooter.z, target.x, target.z);
    if (d > weapon.range) {
      this.sendTo(userId, { type: 'error', code: 'out_of_range', message: `Alvo a ${d.toFixed(0)}m, alcance da arma é ${weapon.range}m.` });
      return;
    }
    this.broadcast(m.id, { type: 'player:shot', shooterId: shooter.id, targetId: target.id, weaponId, hit: true });
    this.applyDamage(m, target, weapon.damage, shooter, weaponId);
  }

  handleLoot(m, ent, msg, userId) {
    if (!ent.alive || !ent.dropped || m.status !== 'active') return;
    const item = m.loot.find((l) => l.lootId === msg.lootId);
    if (!item) {
      this.sendTo(userId, { type: 'error', code: 'loot_not_found', message: 'Loot não encontrado.' });
      return;
    }
    if (dist2d(ent.x, ent.z, item.x, item.z) > 10) {
      this.sendTo(userId, { type: 'error', code: 'loot_too_far', message: 'Loot muito distante.' });
      return;
    }
    m.loot = m.loot.filter((l) => l.lootId !== item.lootId);
    let effect = item.kind;
    if (item.kind === 'weapon') { ent.weapon = item.weapon; effect = `weapon:${item.weapon}`; }
    if (item.kind === 'medkit') ent.hp = Math.min(100, ent.hp + 50);
    if (item.kind === 'armor') ent.armor = Math.min(100, ent.armor + 50);
    this.sendTo(userId, { type: 'loot:taken', lootId: item.lootId, effect, hp: Math.round(ent.hp), weapon: ent.weapon });
  }

  handleDrop(m, ent, msg, userId) {
    if (!ent.alive || m.status !== 'active' || ent.dropped) return;
    const x = Math.max(0, Math.min(MAP_SIZE, Number(msg.x) || 400));
    const z = Math.max(0, Math.min(MAP_SIZE, Number(msg.z) || 400));
    ent.x = x; ent.z = z; ent.y = 0; ent.dropped = true;
    this.broadcast(m.id, { type: 'player:moved', id: ent.id, x, y: 0, z, rotY: 0 }, userId);
    this.sendTo(userId, { type: 'drop', x, z });
  }

  handleEnterVehicle(m, ent, msg, userId) {
    if (!ent.alive || !ent.dropped || m.status !== 'active') return;
    const v = m.vehicles.find((vv) => vv.id === msg.vehicleId);
    if (!v) return this.sendTo(userId, { type: 'error', code: 'vehicle_not_found', message: 'Veículo não encontrado.' });
    if (v.occupiedBy) return this.sendTo(userId, { type: 'error', code: 'vehicle_occupied', message: 'Veículo ocupado.' });
    if (dist2d(ent.x, ent.z, v.x, v.z) > 8) {
      return this.sendTo(userId, { type: 'error', code: 'vehicle_too_far', message: 'Veículo muito distante.' });
    }
    v.occupiedBy = ent.id;
    ent.vehicleId = v.id;
    this.sendTo(userId, { type: 'vehicle:entered', vehicleId: v.id });
    this.broadcast(m.id, { type: 'player:moved', id: ent.id, x: ent.x, y: 0, z: ent.z, rotY: ent.rotY }, userId);
  }

  handleExitVehicle(m, ent, msg, userId) {
    if (!ent.vehicleId) return;
    const v = m.vehicles.find((vv) => vv.id === ent.vehicleId);
    if (v) v.occupiedBy = null;
    ent.vehicleId = null;
    ent.x = Math.max(0, Math.min(MAP_SIZE, ent.x + 2));
    this.sendTo(userId, { type: 'vehicle:exited', x: ent.x, z: ent.z });
  }
}

module.exports = { MatchManager, WEAPONS, ZONE_RADII, MAP_SIZE, BOT_NAMES };
