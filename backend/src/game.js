'use strict';

const { audit, getEquipped } = require('./db');
const { levelFromXp } = require('./rank');
const {
  WEAPONS,
  DEFAULT_WEAPON,
  SHOOT_COOLDOWN_MS,
  MAX_MOVE_PER_TICK_M,
  MATCH_TARGET_PLAYERS,
} = require('./data');

// Fases: waiting -> plane -> falling -> playing -> ended
const PHASE_WAITING_MS = 2000;
const PHASE_PLANE_MS = 3000;
const PHASE_FALLING_MS = 3000;
const TICK_MS = 2000;
const ZONE_SHRINK_MS = 45000;
const ZONE_DAMAGE_PER_TICK = 5;
const BOT_SHOT_MIN_DMG = 5;
const BOT_SHOT_MAX_DMG = 8;
const BOT_SHOT_RANGE_M = 100;
const BOT_SHOT_CHANCE = 0.3;

// Recompensas de fim de partida (tudo calculado no servidor).
const REWARD = {
  winXp: 200,
  winDiamonds: 50,
  winRankPoints: 30,
  killXp: 25,
  killDiamonds: 5,
  killRankPoints: 3,
  participationXp: 50,
  top10RankPoints: 10,
};

function dist3D(a, b) {
  const dx = a.x - b.x;
  const dy = (a.y || 0) - (b.y || 0);
  const dz = a.z - b.z;
  return Math.sqrt(dx * dx + dy * dy + dz * dz);
}

function randomSpawn() {
  return { x: Math.round((Math.random() - 0.5) * 500), y: 0, z: Math.round((Math.random() - 0.5) * 500) };
}

class MatchManager {
  constructor(db) {
    this.db = db;
    this.matches = new Map(); // matchId -> match
    this.connections = new Set(); // ws autenticados
    this.wsLookup = new Map(); // ws -> { matchId, playerKey }
  }

  // ---------- ciclo de vida ----------

  createMatch(mode, creatorId) {
    const now = new Date().toISOString();
    const info = this.db
      .prepare('INSERT INTO matches (mode, status, startedAt) VALUES (?, ?, ?)')
      .run(mode, 'waiting', now);
    const matchId = Number(info.lastInsertRowid);
    const match = {
      id: matchId,
      mode,
      phase: 'waiting',
      players: new Map(),
      zone: { x: 0, z: 0, radius: 400 },
      vehicles: [
        { id: 1, x: 120, z: 80 },
        { id: 2, x: -160, z: 210 },
        { id: 3, x: 60, z: -190 },
      ],
      timers: [],
      tickTimer: null,
      zoneTimer: null,
      started: false,
      ended: false,
      createdAt: now,
    };
    this.matches.set(matchId, match);
    return matchId;
  }

  teamIdFor(mode, index) {
    if (mode === 'solo') return index;
    if (mode === 'duo') return Math.floor(index / 2);
    return Math.floor(index / 4); // squad
  }

  addPlayer(match, player) {
    const index = match.players.size;
    player.teamId = this.teamIdFor(match.mode, index);
    match.players.set(player.key, player);
  }

  fillBots(match) {
    const existingBots = [...match.players.values()].filter((p) => p.isBot).length;
    const botsNeeded = Math.max(0, MATCH_TARGET_PLAYERS - match.players.size);
    for (let i = 0; i < botsNeeded; i += 1) {
      const n = existingBots + i + 1;
      const spawn = randomSpawn();
      this.addPlayer(match, {
        key: `bot-${n}`,
        id: `bot-${n}`,
        username: `Bot-${n}`,
        isBot: true,
        ws: null,
        ...spawn,
        rotY: 0,
        hp: 100,
        alive: true,
        kills: 0,
        weaponId: null,
        lastShotAt: 0,
        lastPos: { ...spawn },
        diedAt: null,
      });
    }
  }

  joinMatch(matchId, user, ws) {
    const match = this.matches.get(matchId);
    if (!match) {
      const err = new Error('Partida não encontrada.');
      err.code = 'match_not_found';
      throw err;
    }
    if (match.ended || match.phase === 'ended') {
      const err = new Error('Partida já terminou.');
      err.code = 'match_ended';
      throw err;
    }
    const key = `user-${user.id}`;
    if (match.players.has(key)) return match; // rejoin: mantém o jogador
    if (match.players.size >= MATCH_TARGET_PLAYERS) {
      const err = new Error('Partida cheia.');
      err.code = 'match_full';
      throw err;
    }
    const equipped = getEquipped(this.db, user.id);
    const spawn = randomSpawn();
    this.addPlayer(match, {
      key,
      id: user.id,
      username: user.username,
      isBot: false,
      ws,
      ...spawn,
      rotY: 0,
      hp: 100,
      alive: true,
      kills: 0,
      weaponId: equipped.arma,
      lastShotAt: 0,
      lastPos: { ...spawn },
      diedAt: null,
    });
    this.wsLookup.set(ws, { matchId, playerKey: key });
    if (!match.started) {
      match.started = true;
      this.fillBots(match);
      this.schedulePhase(match);
    }
    this.broadcast(match, { type: 'player_joined', player: this.publicPlayer(match.players.get(key)) });
    this.sendState(match);
    return match;
  }

  schedulePhase(match) {
    match.timers.push(
      setTimeout(() => this.setPhase(match, 'plane'), PHASE_WAITING_MS),
      setTimeout(() => this.setPhase(match, 'falling'), PHASE_WAITING_MS + PHASE_PLANE_MS),
      setTimeout(() => this.setPhase(match, 'playing'), PHASE_WAITING_MS + PHASE_PLANE_MS + PHASE_FALLING_MS)
    );
  }

  setPhase(match, phase) {
    if (match.ended) return;
    match.phase = phase;
    if (phase === 'playing') {
      match.tickTimer = setInterval(() => this.tick(match), TICK_MS);
      match.zoneTimer = setInterval(() => this.shrinkZone(match), ZONE_SHRINK_MS);
    }
    this.sendState(match);
  }

  // ---------- mensagens do cliente ----------

  handleMessage(ws, msg) {
    const entry = this.wsLookup.get(ws);
    if (!entry) {
      this.send(ws, { type: 'error', code: 'not_in_match', message: 'Você não está em uma partida.' });
      return;
    }
    const match = this.matches.get(entry.matchId);
    const player = match ? match.players.get(entry.playerKey) : null;
    if (!match || !player) {
      this.send(ws, { type: 'error', code: 'not_in_match', message: 'Você não está em uma partida.' });
      return;
    }
    switch (msg.type) {
      case 'move':
        this.handleMove(match, player, msg);
        break;
      case 'shoot':
        this.handleShoot(match, player, msg);
        break;
      case 'jump':
      case 'parachute':
        // Ações aceitas; sem efeito no estado além de validação de participação.
        break;
      case 'loot':
        // Loot não é modelado no servidor nesta versão; aceito sem efeito.
        break;
      case 'leave':
        this.leaveMatch(ws, match, player);
        break;
      default:
        this.send(ws, { type: 'error', code: 'unknown_message', message: 'Mensagem desconhecida.' });
    }
  }

  handleMove(match, player, msg) {
    if (!player.alive) return;
    const x = Number(msg.x);
    const y = Number(msg.y ?? 0);
    const z = Number(msg.z);
    if (!Number.isFinite(x) || !Number.isFinite(y) || !Number.isFinite(z)) return;
    const next = { x, y, z };
    const moved = dist3D(player.lastPos, next);
    if (moved > MAX_MOVE_PER_TICK_M) {
      // Teletransporte: rejeita a posição e registra em auditoria.
      audit(
        this.db,
        player.username,
        'teleport_rejected',
        `match:${match.id}`,
        `Movimento de ${moved.toFixed(1)}m em um tick (limite ${MAX_MOVE_PER_TICK_M}m).`
      );
      this.send(player.ws, {
        type: 'error',
        code: 'teleport_rejected',
        message: 'Movimento inválido rejeitado pelo servidor.',
      });
      return;
    }
    player.x = x;
    player.y = y;
    player.z = z;
    if (Number.isFinite(Number(msg.rotY))) player.rotY = Number(msg.rotY);
    player.lastPos = { ...next };
  }

  weaponFor(player) {
    if (player.weaponId && WEAPONS[player.weaponId]) return WEAPONS[player.weaponId];
    return DEFAULT_WEAPON;
  }

  handleShoot(match, player, msg) {
    const fail = (code, message) => {
      if (player.ws) this.send(player.ws, { type: 'error', code, message });
    };
    if (match.phase !== 'playing') return fail('not_playing', 'Ainda não é possível atirar nesta fase.');
    if (!player.alive) return fail('dead', 'Jogador morto não pode atirar.');
    const target = [...match.players.values()].find((p) => String(p.id) === String(msg.targetId));
    if (!target) return fail('target_not_found', 'Alvo não encontrado.');
    if (!target.alive) return fail('target_dead', 'O alvo já está morto.');
    if (target.teamId === player.teamId) {
      return fail('friendly_fire', 'Não é possível atirar em companheiro de time.');
    }
    const now = Date.now();
    if (now - player.lastShotAt < SHOOT_COOLDOWN_MS) {
      return fail('rate_limited', 'Tiro muito rápido. Aguarde 300ms entre tiros.');
    }
    const weapon = this.weaponFor(player);
    const distance = dist3D(player, target);
    if (distance > weapon.range) {
      return fail('out_of_range', 'Alvo fora do alcance da arma.');
    }
    const damage = Number(msg.damage);
    if (!Number.isFinite(damage) || damage <= 0 || damage > weapon.maxDamage) {
      audit(
        this.db,
        player.username,
        'invalid_damage',
        `match:${match.id}`,
        `Dano ${msg.damage} rejeitado (máximo da arma: ${weapon.maxDamage}).`
      );
      return fail('invalid_damage', 'Dano acima do máximo permitido para a arma.');
    }
    player.lastShotAt = now;
    this.applyDamage(match, target, damage, player);
  }

  applyDamage(match, target, damage, attacker) {
    target.hp -= damage;
    if (target.hp > 0) return;
    target.hp = 0;
    target.alive = false;
    target.diedAt = Date.now();
    if (attacker) attacker.kills += 1;
    this.broadcast(match, {
      type: 'player_died',
      playerId: target.id,
      killerId: attacker ? attacker.id : null,
    });
    this.checkEnd(match);
  }

  leaveMatch(ws, match, player) {
    match.players.delete(player.key);
    this.wsLookup.delete(ws);
    this.broadcast(match, { type: 'player_left', playerId: player.id });
    this.sendState(match);
    const humansLeft = [...match.players.values()].some((p) => !p.isBot);
    if (!humansLeft) this.endMatch(match);
  }

  handleDisconnect(ws) {
    this.connections.delete(ws);
    const entry = this.wsLookup.get(ws);
    if (!entry) return;
    const match = this.matches.get(entry.matchId);
    const player = match ? match.players.get(entry.playerKey) : null;
    if (match && player) this.leaveMatch(ws, match, player);
  }

  // ---------- loop do jogo ----------

  tick(match) {
    if (match.ended || match.phase !== 'playing') return;
    this.botAct(match);
    // Dano da zona para quem está fora dela.
    for (const player of match.players.values()) {
      if (!player.alive) continue;
      const d = Math.hypot(player.x - match.zone.x, player.z - match.zone.z);
      if (d > match.zone.radius) {
        this.applyDamage(match, player, ZONE_DAMAGE_PER_TICK, null);
        if (match.ended) return;
      }
    }
    this.sendState(match);
    this.checkEnd(match);
  }

  botAct(match) {
    for (const bot of match.players.values()) {
      if (!bot.isBot || !bot.alive) continue;
      // Move-se para dentro da zona ou vagueia.
      const dZone = Math.hypot(bot.x - match.zone.x, bot.z - match.zone.z);
      let nx = bot.x;
      let nz = bot.z;
      if (dZone > match.zone.radius * 0.8) {
        const step = 12;
        nx += ((match.zone.x - bot.x) / dZone) * step;
        nz += ((match.zone.z - bot.z) / dZone) * step;
      } else {
        nx += (Math.random() - 0.5) * 20;
        nz += (Math.random() - 0.5) * 20;
      }
      bot.x = Math.round(nx);
      bot.z = Math.round(nz);
      bot.lastPos = { x: bot.x, y: bot.y, z: bot.z };
      // Atira no inimigo mais próximo, com dano baixo.
      const enemies = [...match.players.values()].filter(
        (p) => p.alive && p.teamId !== bot.teamId
      );
      if (enemies.length === 0) continue;
      let nearest = enemies[0];
      let nearestDist = dist3D(bot, nearest);
      for (const enemy of enemies) {
        const d = dist3D(bot, enemy);
        if (d < nearestDist) {
          nearest = enemy;
          nearestDist = d;
        }
      }
      if (nearestDist <= BOT_SHOT_RANGE_M && Math.random() < BOT_SHOT_CHANCE) {
        const damage = BOT_SHOT_MIN_DMG + Math.floor(Math.random() * (BOT_SHOT_MAX_DMG - BOT_SHOT_MIN_DMG + 1));
        this.applyDamage(match, nearest, damage, bot);
        if (match.ended) return;
      }
    }
  }

  shrinkZone(match) {
    if (match.ended || match.phase !== 'playing') return;
    match.zone.radius = Math.max(30, Math.round(match.zone.radius * 0.7));
    match.zone.x += Math.round((Math.random() - 0.5) * 40);
    match.zone.z += Math.round((Math.random() - 0.5) * 40);
    this.broadcast(match, { type: 'zone_update', ...match.zone });
    this.sendState(match);
  }

  checkEnd(match) {
    if (match.ended) return;
    const aliveTeams = new Set(
      [...match.players.values()].filter((p) => p.alive).map((p) => p.teamId)
    );
    if (aliveTeams.size <= 1) this.endMatch(match);
  }

  endMatch(match) {
    if (match.ended) return;
    match.ended = true;
    match.phase = 'ended';
    for (const timer of match.timers) clearTimeout(timer);
    if (match.tickTimer) clearInterval(match.tickTimer);
    if (match.zoneTimer) clearInterval(match.zoneTimer);

    const players = [...match.players.values()];
    const aliveTeams = new Set(players.filter((p) => p.alive).map((p) => p.teamId));
    const winnerTeam = aliveTeams.size === 1 ? [...aliveTeams][0] : null;

    // Colocação: time vencedor = 1º; demais por kills (desc) e morte mais tardia.
    const losers = players
      .filter((p) => p.teamId !== winnerTeam)
      .sort((a, b) => b.kills - a.kills || (b.diedAt || 0) - (a.diedAt || 0));
    const placementOf = new Map();
    for (const p of players) {
      if (p.teamId === winnerTeam) placementOf.set(p.key, 1);
    }
    losers.forEach((p, i) => placementOf.set(p.key, i + 2));

    const endedAt = new Date().toISOString();
    let winnerId = null;
    for (const p of players) {
      if (p.teamId === winnerTeam && !p.isBot) {
        winnerId = p.id;
        break;
      }
    }

    const persist = this.db.transaction(() => {
      this.db
        .prepare("UPDATE matches SET status = 'ended', winnerId = ?, endedAt = ? WHERE id = ?")
        .run(winnerId, endedAt, match.id);
      for (const p of players) {
        if (p.isBot) continue;
        const placement = placementOf.get(p.key);
        const won = placement === 1;
        const xp = REWARD.participationXp + p.kills * REWARD.killXp + (won ? REWARD.winXp : 0);
        const diamonds = p.kills * REWARD.killDiamonds + (won ? REWARD.winDiamonds : 0);
        const rankPoints =
          p.kills * REWARD.killRankPoints +
          (won ? REWARD.winRankPoints : 0) +
          (placement <= 10 ? REWARD.top10RankPoints : 0);
        const row = this.db.prepare('SELECT * FROM users WHERE id = ?').get(p.id);
        if (!row) continue;
        const newXp = row.xp + xp;
        this.db
          .prepare(
            `UPDATE users SET xp = ?, level = ?, diamonds = diamonds + ?, rankPoints = rankPoints + ?,
             kills = kills + ?, wins = wins + ?, matches = matches + 1 WHERE id = ?`
          )
          .run(newXp, levelFromXp(newXp), diamonds, rankPoints, p.kills, won ? 1 : 0, p.id);
        this.db
          .prepare(
            'INSERT INTO match_players (matchId, userId, placement, kills, xpEarned, diamondsEarned) VALUES (?, ?, ?, ?, ?, ?)'
          )
          .run(match.id, p.id, placement, p.kills, xp, diamonds);
        if (p.ws) {
          this.send(p.ws, {
            type: 'match_ended',
            placement,
            xp,
            rankPoints,
            diamonds,
            kills: p.kills,
          });
        }
      }
    });
    persist();
    this.broadcast(match, { type: 'match_state', phase: 'ended', players: [], alive: 0, zone: match.zone, vehicles: match.vehicles });
    this.matches.delete(match.id);
  }

  // ---------- envio ----------

  publicPlayer(p) {
    return {
      id: p.id,
      username: p.username,
      x: Math.round(p.x * 10) / 10,
      y: Math.round((p.y || 0) * 10) / 10,
      z: Math.round(p.z * 10) / 10,
      hp: Math.max(0, Math.round(p.hp)),
      alive: p.alive,
      teamId: p.teamId,
    };
  }

  matchState(match) {
    const players = [...match.players.values()].map((p) => this.publicPlayer(p));
    return {
      type: 'match_state',
      phase: match.phase,
      players,
      alive: players.filter((p) => p.alive).length,
      zone: { ...match.zone },
      vehicles: match.vehicles.map((v) => ({ ...v })),
    };
  }

  send(ws, obj) {
    if (!ws) return;
    try {
      if (ws.readyState === 1) ws.send(JSON.stringify(obj));
    } catch {
      // Conexão já fechada; ignora.
    }
  }

  broadcast(match, obj, exceptKey) {
    for (const p of match.players.values()) {
      if (p.isBot || !p.ws) continue;
      if (exceptKey && p.key === exceptKey) continue;
      this.send(p.ws, obj);
    }
  }

  sendState(match) {
    this.broadcast(match, this.matchState(match));
  }

  onlineCount() {
    return this.connections.size;
  }

  registerConnection(ws) {
    this.connections.add(ws);
  }

  shutdown() {
    for (const match of this.matches.values()) {
      for (const timer of match.timers) clearTimeout(timer);
      if (match.tickTimer) clearInterval(match.tickTimer);
      if (match.zoneTimer) clearInterval(match.zoneTimer);
    }
    this.matches.clear();
    for (const ws of this.connections) {
      try {
        ws.close();
      } catch {
        // ignora
      }
    }
    this.connections.clear();
    this.wsLookup.clear();
  }
}

module.exports = { MatchManager };
