import { api, seats } from './api.js';
import { Board } from './board.js';
import { el, pieceIcon, setHeading, toast } from './dom.js';
import { applyLocally, material, parsePlacement } from './position.js';
import { describe, playerName } from './texts.js';

/** The computer often answers in a few milliseconds. Let the player's own move arrive first. */
const REPLY_DELAY = 420;
const other = (color) => (color === 'white' ? 'black' : 'white');

/** The page of one game. The server's state is the only truth; this shows it and sends wishes. */
class GamePage {
  #game;
  #seat;
  #flipped = false;
  #ply = 0; // which position is on the board; normally the last one
  #sentMove = null; // shown at once, before the server confirms it
  #hint = null;
  #movedAt = 0;
  #board = new Board((move) => this.#play(move));
  #strips = { top: el('div.strip'), bottom: el('div.strip') };
  #side = el('aside.side');
  #offline = el('p.offline', { hidden: true }, 'Connection lost. Trying again.');

  constructor(main, game) {
    this.#game = game;
    this.#seat = seats.of(game.id);
    this.#ply = game.moves.length;
    main.replaceChildren(el('div.wrap.game', {},
      el('div.table', {}, this.#offline, this.#strips.top, this.#board.root, this.#strips.bottom), this.#side));
    document.addEventListener('keydown', (event) => {
      if (event.target.closest('input, dialog') || event.altKey || event.ctrlKey || event.metaKey) return;
      if (event.key === 'ArrowLeft') this.#browse(this.#ply - 1);
      if (event.key === 'ArrowRight') this.#browse(this.#ply + 1);
    });
    this.#render();
    api.watch(game.id, (next) => this.#receive(next), (online) => { this.#offline.hidden = online; });
  }

  #receive(next) {
    if (next.version <= this.#game.version) return;
    const wait = this.#movedAt + REPLY_DELAY - performance.now();
    if (wait > 0 && next.moves.length > this.#game.moves.length && next.moves.length % 2 === (this.#seat?.color === 'white' ? 0 : 1)) {
      setTimeout(() => this.#receive(next), wait);
      return;
    }
    const following = this.#ply === this.#game.moves.length;
    this.#game = next;
    this.#hint = null;
    this.#sentMove = null;
    if (following || this.#ply > next.moves.length) this.#ply = next.moves.length;
    this.#render();
  }

  /** Runs a request; its answer is a new state, its refusal a message. */
  async #send(action, body) {
    try {
      this.#receive(await action(this.#game.id, this.#seat.token, body));
    } catch (error) {
      toast(error.message);
      this.#sentMove = null;
      this.#render();
    }
  }

  #play(move) {
    this.#sentMove = move;
    this.#movedAt = performance.now();
    this.#hint = null;
    this.#render();
    this.#send(api.move, { move, ply: this.#game.moves.length });
  }

  async #askHint() {
    try {
      const { version } = this.#game;
      const { move } = await api.hint(this.#game.id, this.#seat.token);
      if (version !== this.#game.version) return;
      this.#hint = move;
      this.#render();
    } catch (error) {
      toast(error.message);
    }
  }

  #browse(ply) {
    this.#ply = Math.min(Math.max(ply, 0), this.#game.moves.length);
    this.#render();
  }

  get #myTurn() {
    const { status, turn, waitingForFriend } = this.#game;
    return status === 'inProgress' && turn === this.#seat?.color && !waitingForFriend && !this.#sentMove;
  }

  #render() {
    const game = this.#game;
    const me = this.#seat?.color;
    const { title, subtitle } = describe(game, me);
    setHeading(title, subtitle);

    const latest = this.#ply === game.moves.length;
    let pieces = parsePlacement(game.positions[this.#ply]);
    let last = game.moves[this.#ply - 1]?.uci;
    const mate = game.moves[this.#ply - 1]?.san.match(/[+#]$/);
    if (latest && this.#sentMove) {
      pieces = applyLocally(pieces, this.#sentMove);
      last = this.#sentMove;
    }
    const mover = this.#ply % 2 === 0 ? 'K' : 'k';
    const check = mate && !this.#sentMove ? [...pieces].find(([, piece]) => piece === mover)?.[0] : null;
    const orientation = this.#flipped ? other(me ?? 'white') : me ?? 'white';
    this.#board.show(pieces, {
      orientation, last, check,
      moves: latest && this.#myTurn ? game.legalMoves : [],
      hint: latest ? this.#hint : null,
    });
    this.#renderStrip(this.#strips.top, other(orientation), pieces);
    this.#renderStrip(this.#strips.bottom, orientation, pieces);
    this.#renderSide();
  }

  #renderStrip(node, color, pieces) {
    const { balance, ...lost } = material(pieces);
    const lead = color === 'white' ? balance : -balance;
    const toMove = this.#game.status === 'inProgress' && this.#game.turn === color && !this.#game.waitingForFriend;
    node.classList.toggle('active', toMove);
    node.replaceChildren(
      el('span.name', {}, playerName(this.#game, color, this.#seat?.color)),
      el('span.lost', { 'aria-hidden': 'true' }, lost[other(color)].map(pieceIcon)),
      lead > 0 ? el('span.lead', { title: 'Ahead in material' }, `+${lead}`) : '');
  }

  #renderSide() {
    const game = this.#game;
    const over = game.status !== 'inProgress';
    const button = (label, onclick, props = {}) => el(`button.btn${props.primary ? '.primary' : ''}`, { type: 'button', onclick, disabled: props.disabled }, label);
    const parts = [];
    if (game.waitingForFriend) parts.push(this.#seat ? this.#invitation() : this.#joinPanel());
    if (game.moves.length > 0 || !game.waitingForFriend) parts.push(this.#moveList());

    const actions = [];
    if (this.#seat && !over && game.opponent === 'computer') {
      actions.push(button('Hint', () => this.#askHint(), { disabled: !this.#myTurn }));
      actions.push(button('Take back', () => this.#send(api.undo), { disabled: !this.#myTurn || game.moves.length < 2 }));
    }
    actions.push(button('Turn board', () => { this.#flipped = !this.#flipped; this.#render(); }));
    if (this.#seat && !over && !game.waitingForFriend) {
      actions.push(button('Resign', () => confirm('Resign this game?') && this.#send(api.resign)));
    }
    if (over) {
      if (this.#seat && game.opponent === 'computer' && game.status !== 'resigned') actions.push(button('Take back', () => this.#send(api.undo)));
      actions.push(el('a.btn', { href: `/api/games/${game.id}/pgn`, download: `chess-${game.id}.pgn` }, 'Save as PGN'));
      actions.unshift(el('a.btn.primary', { href: '/' }, 'New game'));
    }
    parts.push(el('div.actions', {}, actions));
    this.#side.replaceChildren(...parts);
    const list = this.#side.querySelector('.moves ol');
    const current = list?.querySelector('[aria-current]');
    if (current) list.scrollTop = current.offsetTop - list.clientHeight / 2;
  }

  #moveList() {
    const { moves } = this.#game;
    const rows = [];
    const entry = (ply) => moves[ply - 1] && el('button', {
      type: 'button', 'aria-current': ply === this.#ply ? 'true' : undefined, onclick: () => this.#browse(ply),
    }, moves[ply - 1].san);
    for (let ply = 1; ply <= moves.length; ply += 2) {
      rows.push(el('li', {}, el('span.number', {}, `${(ply + 1) / 2}.`), entry(ply), entry(ply + 1)));
    }
    const jump = (label, symbol, ply) => el('button.btn', {
      type: 'button', 'aria-label': label, disabled: ply < 0 || ply > moves.length || ply === this.#ply, onclick: () => this.#browse(ply),
    }, symbol);
    return el('section.panel.moves', {}, el('h2', {}, 'Moves'),
      moves.length ? el('ol', {}, rows) : el('p.muted', {}, 'Drag a piece, or click it and then its new square.'),
      el('div.jumps', {}, jump('First position', '«', 0), jump('Previous move', '‹', this.#ply - 1),
        jump('Next move', '›', this.#ply + 1), jump('Current position', '»', moves.length)));
  }

  #invitation() {
    const link = location.href;
    const field = el('input', { readonly: true, value: link, 'aria-label': 'Link to this game', onfocus: () => field.select() });
    return el('section.panel.invite', {}, el('h2', {}, 'Invite your friend'),
      el('p.muted', {}, 'Send this link. The game starts as soon as it is opened and accepted.'), field,
      el('button.btn.primary', {
        type: 'button',
        onclick: async () => {
          try {
            await navigator.clipboard.writeText(link);
            toast('Link copied');
          } catch {
            field.focus();
          }
        },
      }, 'Copy link'));
  }

  #joinPanel() {
    return el('section.panel.invite', {}, el('h2', {}, 'You are invited'),
      el('p.muted', {}, 'The other seat is free.'),
      el('button.btn.primary', {
        type: 'button',
        onclick: async () => {
          try {
            const seat = await api.join(this.#game.id);
            seats.add(seat);
            this.#seat = seats.of(this.#game.id);
            this.#receive(seat.game);
            this.#render();
          } catch (error) {
            toast(error.message);
          }
        },
      }, 'Join the game'));
  }
}

export async function showGame(main, id) {
  document.body.classList.add('playing');
  setHeading('Chess', 'Loading the game');
  try {
    new GamePage(main, await api.get(id));
  } catch (error) {
    setHeading(error.status === 404 ? 'No such game' : 'This did not work', error.message);
    main.replaceChildren(el('div.wrap', {}, el('a.btn.primary', { href: '/' }, 'New game')));
  }
}
