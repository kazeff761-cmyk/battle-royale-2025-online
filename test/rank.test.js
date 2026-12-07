'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const { levelFromXp, rankTier, rankPointsDeltaForPlacement, xpForPlacement } = require('../src/rank');

test('level = floor(sqrt(xp/100))+1', () => {
  assert.equal(levelFromXp(0), 1);
  assert.equal(levelFromXp(99), 1);
  assert.equal(levelFromXp(100), 2);
  assert.equal(levelFromXp(400), 3);
  assert.equal(levelFromXp(900), 4);
  assert.equal(levelFromXp(10000), 11);
});

test('rankTier: limites e subníveis I/II/III', () => {
  assert.equal(rankTier(0), 'Bronze III');
  assert.equal(rankTier(100), 'Bronze II');
  assert.equal(rankTier(150), 'Bronze I');
  assert.equal(rankTier(200), 'Prata III');
  assert.equal(rankTier(500), 'Ouro III');
  assert.equal(rankTier(900), 'Platina III');
  assert.equal(rankTier(1400), 'Diamante III');
  assert.equal(rankTier(1500), 'Diamante III');
  assert.equal(rankTier(1800), 'Diamante I');
  assert.equal(rankTier(2000), 'Mestre III');
  assert.equal(rankTier(3000), 'Lendário');
  assert.equal(rankTier(99999), 'Lendário');
});

test('rankPoints delta por colocação (-20..+40)', () => {
  assert.equal(rankPointsDeltaForPlacement(1, 50), 40);
  assert.equal(rankPointsDeltaForPlacement(10, 50), 20);
  assert.equal(rankPointsDeltaForPlacement(25, 50), 10);
  assert.equal(rankPointsDeltaForPlacement(30, 50), 0);
  assert.equal(rankPointsDeltaForPlacement(50, 50), -20);
});

test('XP da partida: 50 + 25/abate + bônus', () => {
  assert.equal(xpForPlacement(1, 0), 250);
  assert.equal(xpForPlacement(5, 2), 200);
  assert.equal(xpForPlacement(20, 1), 125);
  assert.equal(xpForPlacement(40, 0), 50);
});
