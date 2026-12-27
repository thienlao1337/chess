// Pure helpers around the FEN piece placement. Squares are named: 'e4'.

export const FILES = 'abcdefgh';
export const NAMES = { p: 'pawn', n: 'knight', b: 'bishop', r: 'rook', q: 'queen', k: 'king' };
const VALUES = { p: 1, n: 3, b: 3, r: 5, q: 9, k: 0 };
const START = { p: 8, n: 2, b: 2, r: 2, q: 1 };

export const colorOf = (letter) => (letter === letter.toUpperCase() ? 'white' : 'black');

/** 'rnbqkbnr/pppp…' → Map { 'a8' → 'r', … } */
export function parsePlacement(placement) {
  const pieces = new Map();
  placement.split('/').forEach((rank, row) => {
    let file = 0;
    for (const char of rank) {
      if (/\d/.test(char)) file += Number(char);
      else pieces.set(`${FILES[file++]}${8 - row}`, char);
    }
  });
  return pieces;
}

const distance = (a, b) => Math.max(Math.abs(a.charCodeAt(0) - b.charCodeAt(0)), Math.abs(a[1] - b[1]));

/**
 * What to animate between two positions: pieces that stay, pieces that travel (from → to), and the
 * rest that vanish or appear. Works for any two positions, so jumping through a game animates too.
 */
export function diff(before, after) {
  const gone = new Map([...before].filter(([square, piece]) => after.get(square) !== piece));
  const fresh = new Map([...after].filter(([square, piece]) => before.get(square) !== piece));
  const moved = [];
  for (const [to, piece] of fresh) {
    const from = [...gone].filter(([, other]) => other === piece).map(([square]) => square)
      .sort((a, b) => distance(a, to) - distance(b, to))[0];
    if (!from) continue;
    moved.push({ from, to });
    gone.delete(from);
    fresh.delete(to);
  }
  return { moved, removed: [...gone.keys()], added: [...fresh.keys()] };
}

/** The board right after a player's own move, before the server has confirmed it. */
export function applyLocally(pieces, uci) {
  const next = new Map(pieces);
  const [from, to] = [uci.slice(0, 2), uci.slice(2, 4)];
  const piece = next.get(from);
  const promotion = uci[4];
  if (piece.toLowerCase() === 'p' && from[0] !== to[0] && !next.has(to)) next.delete(to[0] + from[1]); // en passant
  if (piece.toLowerCase() === 'k' && distance(from, to) === 2) {
    const [rookFrom, rookTo] = to[0] === 'g' ? ['h', 'f'] : ['a', 'd'];
    next.set(rookTo + from[1], next.get(rookFrom + from[1]));
    next.delete(rookFrom + from[1]);
  }
  next.delete(from);
  next.set(to, promotion ? (piece === 'P' ? promotion.toUpperCase() : promotion) : piece);
  return next;
}

/** Pieces each side has lost, and who is ahead in material (positive: White). */
export function material(pieces) {
  const count = {};
  let balance = 0;
  for (const piece of pieces.values()) {
    count[piece] = (count[piece] ?? 0) + 1;
    balance += VALUES[piece.toLowerCase()] * (colorOf(piece) === 'white' ? 1 : -1);
  }
  const lost = (toLetter) => Object.keys(START).reverse()
    .flatMap((type) => Array(Math.max(0, START[type] - (count[toLetter(type)] ?? 0))).fill(toLetter(type)));
  return { balance, white: lost((type) => type.toUpperCase()), black: lost((type) => type) };
}
