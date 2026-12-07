'use strict';

// XP acumulado necessário para ALCANÇAR o nível L:
// nível 1 = 0 XP; nível 2 = 100 XP; nível 3 = 300 XP; nível 4 = 600 XP...
// Cada nível exige 100*level XP acumulados: xpForLevel(L) = 50*(L-1)*L.
function xpForLevel(level) {
  if (level <= 1) return 0;
  return 50 * (level - 1) * level;
}

function levelFromXp(xp) {
  const x = Math.max(0, Math.floor(xp || 0));
  let level = 1;
  while (xpForLevel(level + 1) <= x) level += 1;
  return level;
}

function xpToNext(xp) {
  const level = levelFromXp(xp);
  return xpForLevel(level + 1) - Math.max(0, Math.floor(xp || 0));
}

function rankTier(rankPoints) {
  const p = Math.max(0, Math.floor(rankPoints || 0));
  if (p < 100) return 'Bronze';
  if (p < 300) return 'Prata';
  if (p < 600) return 'Ouro';
  if (p < 1000) return 'Platina';
  if (p < 1500) return 'Diamante';
  if (p < 2000) return 'Mestre';
  return 'Lendário';
}

module.exports = { xpForLevel, levelFromXp, xpToNext, rankTier };
