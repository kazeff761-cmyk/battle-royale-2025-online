'use strict';

// Catálogo de itens do FF 25 (12 itens, lista oficial do projeto).
const ITEMS = [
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

// Hall das Temporadas — 9 passes originais, 10 níveis cada.
const SEASONS = [
  { id: 'S2017', year: 2017, name: 'Origens da Ilha', theme: 'selva e ruínas' },
  { id: 'S2018', year: 2018, name: 'Tempestade Neon', theme: 'neon e tempestade' },
  { id: 'S2019', year: 2019, name: 'Reino de Gelo', theme: 'gelo e neve' },
  { id: 'S2020', year: 2020, name: 'Areia e Fogo', theme: 'areia e fogo' },
  { id: 'S2021', year: 2021, name: 'Maré Sombria', theme: 'mar e sombras' },
  { id: 'S2022', year: 2022, name: 'Céu de Aço', theme: 'aço e céu' },
  { id: 'S2023', year: 2023, name: 'Floresta Ancestral', theme: 'floresta ancestral' },
  { id: 'S2024', year: 2024, name: 'Eclipse Dourado', theme: 'eclipse dourado' },
  { id: 'S2025', year: 2025, name: 'Horizonte Final', theme: 'horizonte final' },
];

const CLASSIC_PASS_LEVELS = 30;
const CLASSIC_SEASON_ID = 'CLASSIC';

// Recompensa do passe clássico (30 níveis).
// Níveis 10/20/30 dão item; os demais dão diamantes = 20 + 10*level.
function classicPassReward(level) {
  if (level === 10) return { type: 'item', itemId: 'skin-neon' };
  if (level === 20) return { type: 'item', itemId: 'arma-m4' };
  if (level === 30) return { type: 'item', itemId: 'skin-dourada' };
  return { type: 'diamonds', amount: 20 + 10 * level };
}

// Recompensa do Hall das Temporadas.
// seasonIndex: 0 = 2017 ... 8 = 2025. level: 1..10.
// Item no nível 5 (item nº (índice*2)%12) e no nível 10 (item nº (índice*2+1)%12).
// Diamantes nos demais: base = 25 + 25*índice; 3-4 = base+25; 6-7 = base+50; 8-9 = base+75.
function hallPassReward(seasonIndex, level) {
  if (level === 5) return { type: 'item', itemId: ITEMS[(seasonIndex * 2) % ITEMS.length].id };
  if (level === 10) return { type: 'item', itemId: ITEMS[(seasonIndex * 2 + 1) % ITEMS.length].id };
  const base = 25 + 25 * seasonIndex;
  let amount = base;
  if (level === 3 || level === 4) amount = base + 25;
  if (level === 6 || level === 7) amount = base + 50;
  if (level === 8 || level === 9) amount = base + 75;
  return { type: 'diamonds', amount };
}

// Armas: alcance (m) e dano máximo por tiro. Tudo validado no servidor.
const WEAPONS = {
  'arma-pistola': { range: 60, maxDamage: 15 },
  'arma-espingarda': { range: 30, maxDamage: 40 },
  'arma-m4': { range: 120, maxDamage: 25 },
  'arma-sniper': { range: 200, maxDamage: 90 },
  'arma-ak': { range: 110, maxDamage: 30 },
};
const DEFAULT_WEAPON = { range: 50, maxDamage: 12 }; // sem arma equipada
const SHOOT_COOLDOWN_MS = 300;
const MAX_MOVE_PER_TICK_M = 50; // teletransporte: movimento maior que isso é rejeitado
const MATCH_TARGET_PLAYERS = 50; // partida completa: até 50 jogadores (bots completam)

module.exports = {
  ITEMS,
  SEASONS,
  CLASSIC_PASS_LEVELS,
  CLASSIC_SEASON_ID,
  classicPassReward,
  hallPassReward,
  WEAPONS,
  DEFAULT_WEAPON,
  SHOOT_COOLDOWN_MS,
  MAX_MOVE_PER_TICK_M,
  MATCH_TARGET_PLAYERS,
};
