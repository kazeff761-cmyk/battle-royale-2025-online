'use strict';
/**
 * Regras de progressão do Battle Royale 2025.
 * - level = floor(sqrt(xp / 100)) + 1
 * - rankTier(points): Bronze <200, Prata <500, Ouro <900, Platina <1400,
 *   Diamante <2000, Mestre <3000, Lendário >=3000, com subníveis I/II/III
 *   (III = terço inferior do intervalo, I = terço superior). Lendário não
 *   tem subnível.
 */

const TIERS = [
  { name: 'Bronze', min: 0, max: 200 },
  { name: 'Prata', min: 200, max: 500 },
  { name: 'Ouro', min: 500, max: 900 },
  { name: 'Platina', min: 900, max: 1400 },
  { name: 'Diamante', min: 1400, max: 2000 },
  { name: 'Mestre', min: 2000, max: 3000 },
  { name: 'Lendário', min: 3000, max: Infinity },
];

function levelFromXp(xp) {
  return Math.floor(Math.sqrt(Math.max(0, xp) / 100)) + 1;
}

function rankTier(points) {
  const p = Math.max(0, points || 0);
  const tier = TIERS.find((t) => p >= t.min && p < t.max) || TIERS[TIERS.length - 1];
  if (tier.name === 'Lendário') return 'Lendário';
  const progress = (p - tier.min) / (tier.max - tier.min);
  const sub = progress < 1 / 3 ? 'III' : progress < 2 / 3 ? 'II' : 'I';
  return `${tier.name} ${sub}`;
}

/** Delta de rankPoints por colocação (50 jogadores): -20..+40. */
function rankPointsDeltaForPlacement(placement, totalPlayers) {
  if (placement <= 1) return 40;
  if (placement <= 10) return 20;
  if (placement <= 25) return 10;
  if (placement <= Math.ceil(totalPlayers * 0.8)) return 0;
  return -20;
}

/** XP da partida: 50 base + 25 por abate + bônus por colocação. */
function xpForPlacement(placement, kills) {
  let xp = 50 + kills * 25;
  if (placement === 1) xp += 200;
  else if (placement <= 10) xp += 100;
  else if (placement <= 25) xp += 50;
  return xp;
}

/**
 * Recompensas do Passe (níveis 1..30). `claimed` é controlado por
 * pass_claims; o nível do jogador vem do XP (levelFromXp).
 */
const PASS_REWARDS = [
  { level: 1, type: 'diamonds', amount: 25 },
  { level: 2, type: 'diamonds', amount: 25 },
  { level: 3, type: 'diamonds', amount: 50 },
  { level: 4, type: 'diamonds', amount: 50 },
  { level: 5, type: 'item', itemId: 'skin-selva', name: 'Camuflagem Selva' },
  { level: 6, type: 'diamonds', amount: 50 },
  { level: 7, type: 'diamonds', amount: 75 },
  { level: 8, type: 'diamonds', amount: 75 },
  { level: 9, type: 'diamonds', amount: 100 },
  { level: 10, type: 'item', itemId: 'arma-pistola', name: 'Pistola Relâmpago' },
  { level: 11, type: 'diamonds', amount: 100 },
  { level: 12, type: 'diamonds', amount: 100 },
  { level: 13, type: 'diamonds', amount: 125 },
  { level: 14, type: 'diamonds', amount: 125 },
  { level: 15, type: 'item', itemId: 'arma-espingarda', name: 'Espingarda Fênix' },
  { level: 16, type: 'diamonds', amount: 150 },
  { level: 17, type: 'diamonds', amount: 150 },
  { level: 18, type: 'diamonds', amount: 175 },
  { level: 19, type: 'diamonds', amount: 175 },
  { level: 20, type: 'item', itemId: 'skin-neon', name: 'Neon Urbano' },
  { level: 21, type: 'diamonds', amount: 200 },
  { level: 22, type: 'diamonds', amount: 200 },
  { level: 23, type: 'diamonds', amount: 225 },
  { level: 24, type: 'diamonds', amount: 225 },
  { level: 25, type: 'item', itemId: 'pers-rafa', name: 'Rafa — Tanque' },
  { level: 26, type: 'diamonds', amount: 250 },
  { level: 27, type: 'diamonds', amount: 250 },
  { level: 28, type: 'diamonds', amount: 275 },
  { level: 29, type: 'diamonds', amount: 275 },
  { level: 30, type: 'item', itemId: 'skin-dourada', name: 'Dourada Real' },
];

function passRewardForLevel(level) {
  return PASS_REWARDS.find((r) => r.level === level) || null;
}

module.exports = {
  TIERS,
  levelFromXp,
  rankTier,
  rankPointsDeltaForPlacement,
  xpForPlacement,
  PASS_REWARDS,
  passRewardForLevel,
};
