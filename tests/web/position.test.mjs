// The browser's own share of the logic: what to animate, and showing a move before the server confirms it.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { applyLocally, diff, material, parsePlacement } from '../../src/Chess.Web/wwwroot/js/position.js';

const START = parsePlacement('rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR');

test('reads a FEN placement', () => {
  assert.equal(START.size, 32);
  assert.equal(START.get('a8'), 'r');
  assert.equal(START.get('e1'), 'K');
  assert.equal(parsePlacement('8/8/8/3pP3/8/8/8/8').get('d5'), 'p');
});

test('a move travels, a captured piece vanishes', () => {
  const before = parsePlacement('8/8/8/3p4/4P3/8/8/8');
  assert.deepEqual(diff(before, applyLocally(before, 'e4d5')), { moved: [{ from: 'e4', to: 'd5' }], removed: ['d5'], added: [] });
});

test('castling moves king and rook, on both sides of the board', () => {
  const before = parsePlacement('r3k2r/8/8/8/8/8/8/R3K2R');
  assert.deepEqual([...applyLocally(before, 'e1g1')].filter(([square]) => square[1] === '1').sort(), [['a1', 'R'], ['f1', 'R'], ['g1', 'K']]);
  assert.deepEqual([...applyLocally(before, 'e8c8')].filter(([square]) => square[1] === '8').sort(), [['c8', 'k'], ['d8', 'r'], ['h8', 'r']]);
});

test('en passant removes the pawn next to the target', () => {
  const after = applyLocally(parsePlacement('8/8/8/3pP3/8/8/8/8'), 'e5d6');
  assert.deepEqual([...after], [['d6', 'P']]);
});

test('promotion replaces the pawn, in the colour that moved', () => {
  assert.equal(applyLocally(parsePlacement('8/P7/8/8/8/8/8/8'), 'a7a8n').get('a8'), 'N');
  assert.equal(applyLocally(parsePlacement('8/8/8/8/8/8/p7/8'), 'a2a1q').get('a1'), 'q');
  assert.deepEqual(diff(parsePlacement('8/P7/8/8/8/8/8/8'), parsePlacement('N7/8/8/8/8/8/8/8')), { moved: [], removed: ['a7'], added: ['a8'] });
});

test('counts lost pieces and the lead', () => {
  assert.deepEqual(material(START), { balance: 0, white: [], black: [] });
  const queenDown = new Map(START);
  queenDown.delete('d1');
  queenDown.delete('a7');
  assert.deepEqual(material(queenDown), { balance: -8, white: ['Q'], black: ['p'] });
});
