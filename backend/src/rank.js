'use strict';
/**
 * Regras de progressão do FF 25.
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

// ---------------------------------------------------------------------------
// Hall das Temporadas — 9 passes originais, um por ano (2017–2025).
// Nomes e temas INVENTADOS para o FF 25; nada aqui copia passes, temas,
// personagens ou recompensas do Free Fire (Garena). As recompensas usam
// só diamantes e os 12 itens do catálogo do servidor (SEED_ITEMS em
// db.js): cada temporada tem 10 níveis — diamantes nos níveis 1–4 e
// 6–9, item no 5 e no 10 (os itens giram entre as temporadas).
// Progresso: o nível global do jogador vem do XP (levelFromXp). A
// temporada i (0 = 2017) cobre os níveis globais i*10+1 .. i*10+10, ou
// seja, 2017 = níveis 1–10, 2018 = 11–20, ..., 2025 = 81–90.
// ---------------------------------------------------------------------------

/** Os 12 itens do catálogo, na mesma ordem do SEED_ITEMS (db.js). */
const SEASON_PASS_ITEM_IDS = [
  'skin-selva', 'skin-lobo', 'skin-neon', 'skin-dourada',
  'pers-rafa', 'pers-luna', 'pers-kai',
  'arma-pistola', 'arma-espingarda', 'arma-m4', 'arma-sniper', 'arma-ak',
];

const SEASON_PASS_DEFS = [
  { id: 'S2017', year: 2017, name: 'Origens da Ilha', theme: 'A primeira expedição à ilha: selva e ruínas.' },
  { id: 'S2018', year: 2018, name: 'Tempestade Neon', theme: 'A cidade acende: neon, chuva e noites elétricas.' },
  { id: 'S2019', year: 2019, name: 'Reino de Gelo', theme: 'O inverno chega: nevasca e picos gelados.' },
  { id: 'S2020', year: 2020, name: 'Areia e Fogo', theme: 'O deserto queima: dunas e forjas antigas.' },
  { id: 'S2021', year: 2021, name: 'Maré Sombria', theme: 'O oceano revolto: piratas e tesouros afundados.' },
  { id: 'S2022', year: 2022, name: 'Céu de Aço', theme: 'A era das máquinas: dirigíveis e drones.' },
  { id: 'S2023', year: 2023, name: 'Floresta Ancestral', theme: 'A selva desperta: totens e caçadores lendários.' },
  { id: 'S2024', year: 2024, name: 'Eclipse Dourado', theme: 'O eclipse coroa a ilha: ouro e campeões.' },
  { id: 'S2025', year: 2025, name: 'Horizonte Final', theme: 'A batalha final pelo futuro da ilha.' },
];

function seasonDiamondAmount(seasonIndex, level) {
  const base = 25 + 25 * seasonIndex;
  switch (level) {
    case 3: case 4: return base + 25;
    case 6: case 7: return base + 50;
    case 8: case 9: return base + 75;
    default: return base;
  }
}

function seasonPassRewards(seasonIndex) {
  const rewards = [];
  for (let level = 1; level <= 10; level++) {
    if (level === 5 || level === 10) {
      const itemIndex = level === 5
        ? (seasonIndex * 2) % SEASON_PASS_ITEM_IDS.length
        : (seasonIndex * 2 + 1) % SEASON_PASS_ITEM_IDS.length;
      rewards.push({ level, type: 'item', itemId: SEASON_PASS_ITEM_IDS[itemIndex] });
    } else {
      rewards.push({ level, type: 'diamonds', amount: seasonDiamondAmount(seasonIndex, level) });
    }
  }
  return rewards;
}

const SEASON_PASSES = SEASON_PASS_DEFS.map((def, index) => ({
  ...def,
  rewards: seasonPassRewards(index),
}));

function seasonIndexById(seasonId) {
  return SEASON_PASSES.findIndex((s) => s.id === seasonId);
}

function seasonPassById(seasonId) {
  const index = seasonIndexById(seasonId);
  return index >= 0 ? SEASON_PASSES[index] : null;
}

/** Nível global (1..90) da recompensa de uma temporada. */
function seasonGlobalLevel(seasonIndex, level) {
  return seasonIndex * 10 + level;
}

function seasonPassReward(seasonId, level) {
  const index = seasonIndexById(seasonId);
  if (index < 0) return null;
  const reward = SEASON_PASSES[index].rewards.find((r) => r.level === level) || null;
  if (!reward) return null;
  return { ...reward, seasonId, globalLevel: seasonGlobalLevel(index, level) };
}

/** Quantos níveis (0..10) o jogador já liberou numa temporada. */
function seasonProgress(playerLevel, seasonIndex) {
  return Math.max(0, Math.min(10, playerLevel - seasonIndex * 10));
}

module.exports = {
  TIERS,
  levelFromXp,
  rankTier,
  rankPointsDeltaForPlacement,
  xpForPlacement,
  PASS_REWARDS,
  passRewardForLevel,
  SEASON_PASSES,
  seasonPassById,
  seasonPassReward,
  seasonProgress,
  seasonGlobalLevel,
};
