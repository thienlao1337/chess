import { el, pieceIcon } from './dom.js';
import { FILES, NAMES, colorOf, diff, parsePlacement } from './position.js';

const SQUARES = [...'87654321'].flatMap((rank) => [...FILES].map((file) => file + rank));
const isDark = (square) => (FILES.indexOf(square[0]) + Number(square[1])) % 2 === 1;
const DRAG_THRESHOLD = 5;

/** A picture of a position, for the start page. */
export function boardPicture(placement, orientation = 'white') {
  const pieces = parsePlacement(placement);
  const squares = orientation === 'white' ? SQUARES : [...SQUARES].reverse();
  return el('div.board.picture', { 'aria-hidden': 'true' }, squares.map((square) =>
    el(`span.square.${isDark(square) ? 'dark' : 'light'}`, {}, pieces.has(square) && pieceIcon(pieces.get(square)))));
}

/**
 * The interactive board. It knows which moves are allowed only from the list it is given,
 * and reports the chosen one. Works by dragging, by two clicks, and with the keyboard.
 */
export class Board {
  #squares = new Map();
  #icons = new Map();
  #pieces = new Map();
  #layer = el('div.pieces');
  #options = { orientation: 'white', moves: [] };
  #selected = null;
  #drag = null;
  #onMove;

  constructor(onMove) {
    this.#onMove = onMove;
    const grid = el('div.squares', { role: 'grid', 'aria-label': 'Chessboard' });
    for (let row = 0; row < 8; row++) {
      grid.append(el('div.row', { role: 'row' }, SQUARES.slice(row * 8, row * 8 + 8).map((square) => {
        const node = el(
          `button.square.${isDark(square) ? 'dark' : 'light'}`,
          { type: 'button', role: 'gridcell', tabindex: '-1', 'data-square': square },
          el('i.file', {}, square[0]), el('i.rank', {}, square[1]));
        this.#squares.set(square, node);
        return node;
      })));
    }
    this.root = el('div.board', {}, grid, this.#layer);
    this.grid = grid;
    grid.addEventListener('pointerdown', (event) => this.#press(event));
    grid.addEventListener('pointermove', (event) => this.#dragTo(event));
    grid.addEventListener('pointerup', (event) => this.#release(event));
    grid.addEventListener('pointercancel', () => this.#dropDrag());
    grid.addEventListener('click', (event) => {
      // Mouse and touch are handled above; a click without a pointer is Enter, Space or a screen reader.
      if (event.detail === 0) this.#choose(event.target.closest('[data-square]')?.dataset.square);
    });
    grid.addEventListener('keydown', (event) => this.#navigate(event));
  }

  /** @param options orientation, moves (UCI), last (UCI), check (square), hint (UCI) */
  show(pieces, options) {
    const turned = options.orientation !== this.#options.orientation;
    const changes = diff(this.#pieces, pieces);
    this.#options = options;
    this.root.classList.toggle('black', options.orientation === 'black');
    if (changes.moved.length || changes.removed.length || changes.added.length) this.#select(null);

    // Take all travelling icons off first: two pieces may swap squares.
    const travelling = changes.moved.map(({ from, to }) => {
      const icon = this.#icons.get(from);
      this.#icons.delete(from);
      return { icon, to };
    });
    for (const square of changes.removed) {
      this.#icons.get(square)?.remove();
      this.#icons.delete(square);
    }
    for (const { icon, to } of travelling) this.#icons.set(to, icon);
    for (const square of changes.added) {
      const icon = pieceIcon(pieces.get(square));
      this.#layer.append(icon);
      this.#icons.set(square, icon);
    }
    this.#pieces = pieces;
    if (turned) this.root.classList.add('still');
    for (const [square, icon] of this.#icons) this.#place(icon, square);
    if (turned) requestAnimationFrame(() => this.root.classList.remove('still'));
    this.#paint();
  }

  #place(icon, square) {
    const [column, row] = this.#cell(square);
    icon.style.transform = `translate(${column * 100}%, ${row * 100}%)`;
  }

  #cell(square) {
    const file = FILES.indexOf(square[0]);
    const rank = Number(square[1]) - 1;
    return this.#options.orientation === 'white' ? [file, 7 - rank] : [7 - file, rank];
  }

  #targets(from) {
    return new Set(this.#options.moves.filter((move) => move.startsWith(from)).map((move) => move.slice(2, 4)));
  }

  #paint() {
    const { last, check, hint } = this.#options;
    const targets = this.#selected ? this.#targets(this.#selected) : new Set();
    const focusable = this.grid.querySelector('[tabindex="0"]')?.dataset.square ?? (this.#options.orientation === 'white' ? 'e2' : 'e7');
    for (const [square, node] of this.#squares) {
      const piece = this.#pieces.get(square);
      node.classList.toggle('last', Boolean(last) && (last.startsWith(square) || last.slice(2, 4) === square));
      node.classList.toggle('hint', Boolean(hint) && (hint.startsWith(square) || hint.slice(2, 4) === square));
      node.classList.toggle('check', check === square);
      node.classList.toggle('selected', this.#selected === square);
      node.classList.toggle('target', targets.has(square));
      node.classList.toggle('occupied', Boolean(piece));
      node.classList.toggle('movable', this.#targets(square).size > 0);
      node.tabIndex = square === focusable ? 0 : -1;
      const parts = [square, piece ? `${colorOf(piece)} ${NAMES[piece.toLowerCase()]}` : 'empty'];
      if (check === square) parts.push('in check');
      if (targets.has(square)) parts.push('possible move');
      node.setAttribute('aria-label', parts.join(', '));
      node.setAttribute('aria-selected', String(this.#selected === square));
    }
  }

  #select(square) {
    this.#selected = square;
    this.#paint();
  }

  /** A click: pick a piece, drop it on a target, or put it back. */
  #choose(square) {
    if (!square) return;
    if (this.#selected && this.#targets(this.#selected).has(square)) this.#finish(this.#selected, square);
    else this.#select(square !== this.#selected && this.#targets(square).size > 0 ? square : null);
  }

  async #finish(from, to) {
    const moves = this.#options.moves.filter((move) => move.startsWith(from + to));
    this.#select(null);
    const move = moves.length > 1 ? await this.#askPromotion(to, moves) : moves[0];
    if (move) this.#onMove(move);
  }

  #askPromotion(square, moves) {
    const white = square[1] === '8';
    return new Promise((resolve) => {
      const dialog = el('dialog.promotion', { 'aria-label': 'Promote the pawn to' }, moves.map((move) =>
        el('button', { type: 'button', 'aria-label': NAMES[move[4]], onclick: () => { resolve(move); dialog.close(); } },
          pieceIcon(white ? move[4].toUpperCase() : move[4]))));
      dialog.addEventListener('click', (event) => event.target === dialog && dialog.close());
      dialog.addEventListener('close', () => { resolve(null); dialog.remove(); });
      this.root.append(dialog);
      dialog.showModal();
    });
  }

  #press(event) {
    if (event.button !== 0) return;
    const square = event.target.closest('[data-square]')?.dataset.square;
    if (!square) return;
    const wasSelected = this.#selected === square;
    if (this.#targets(square).size === 0) {
      this.#choose(square);
      return;
    }
    if (!wasSelected) this.#select(square);
    this.#drag = { square, wasSelected, x: event.clientX, y: event.clientY, active: false };
    this.grid.setPointerCapture(event.pointerId);
  }

  #dragTo(event) {
    const drag = this.#drag;
    if (!drag) return;
    if (!drag.active && Math.hypot(event.clientX - drag.x, event.clientY - drag.y) < DRAG_THRESHOLD) return;
    const icon = this.#icons.get(drag.square);
    drag.active = true;
    icon.classList.add('dragging');
    const box = this.grid.getBoundingClientRect();
    const size = box.width / 8;
    icon.style.transform = `translate(${event.clientX - box.left - size / 2}px, ${event.clientY - box.top - size / 2}px)`;
  }

  #release(event) {
    const drag = this.#drag;
    if (!drag) return;
    this.#dropDrag();
    if (!drag.active) {
      if (drag.wasSelected) this.#select(null);
      return;
    }
    const box = this.grid.getBoundingClientRect();
    const column = Math.floor(((event.clientX - box.left) / box.width) * 8);
    const row = Math.floor(((event.clientY - box.top) / box.height) * 8);
    const to = [...this.#squares.keys()].find((square) => {
      const [c, r] = this.#cell(square);
      return c === column && r === row;
    });
    if (to && this.#targets(drag.square).has(to)) this.#finish(drag.square, to);
  }

  #dropDrag() {
    if (!this.#drag) return;
    const icon = this.#icons.get(this.#drag.square);
    icon?.classList.remove('dragging');
    if (icon) this.#place(icon, this.#drag.square);
    this.#drag = null;
  }

  #navigate(event) {
    const step = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, 1], ArrowDown: [0, -1] }[event.key];
    if (event.key === 'Escape') this.#select(null);
    const square = event.target.closest('[data-square]')?.dataset.square;
    if (!step || !square) return;
    event.preventDefault();
    event.stopPropagation(); // elsewhere the arrows walk through the game
    const sign = this.#options.orientation === 'white' ? 1 : -1;
    const file = FILES[FILES.indexOf(square[0]) + step[0] * sign];
    const next = this.#squares.get(`${file}${Number(square[1]) + step[1] * sign}`);
    if (!next) return;
    event.target.tabIndex = -1;
    next.tabIndex = 0;
    next.focus();
  }
}
