import { api, seats } from './api.js';
import { boardPicture } from './board.js';
import { el, setHeading, toast } from './dom.js';
import { describe } from './texts.js';

const MAX_RECENT = 6;
/** Anderssen against Kieseritzky, London 1851: mate after giving away a bishop, both rooks and the queen. */
const IMMORTAL = 'r1bk3r/p2pBpNp/n4n2/1p1NP2P/6P1/3P4/P1P1K3/q5b1';

function choice(name, legend, options, checked) {
  return el('fieldset.choice', {}, el('legend', {}, legend), el('div', {}, options.map(([value, label]) =>
    el('label', {}, el('input', { type: 'radio', name, value, checked: value === checked }), el('span', {}, label)))));
}

const COLORS = [['random', 'Random'], ['white', 'White'], ['black', 'Black']];

function startForm(title, text, opponent, fields, button) {
  return el('form.panel.start', {
    onsubmit: async (event) => {
      event.preventDefault();
      const submit = event.target.querySelector('button');
      const { color, level } = Object.fromEntries(new FormData(event.target));
      submit.disabled = true;
      try {
        const seat = await api.create({ opponent, level, color: color === 'random' ? null : color });
        seats.add(seat);
        location.assign(`/g/${seat.game.id}`);
      } catch (error) {
        toast(error.message);
        submit.disabled = false;
      }
    },
  }, el('h2', {}, title), el('p.muted', {}, text), ...fields, el('button.btn.primary', { type: 'submit' }, button));
}

async function recentGames() {
  const list = await Promise.all(seats.all().slice(0, MAX_RECENT).map(async (seat) => {
    try {
      return { seat, game: await api.get(seat.id) };
    } catch (error) {
      if (error.status === 404) seats.remove(seat.id);
      return null;
    }
  }));
  const found = list.filter(Boolean);
  if (found.length === 0) return null;
  return el('section.recent', {}, el('h2', {}, 'Your games'), el('div.cards', {}, found.map(({ seat, game }) => {
    const { title, subtitle } = describe(game, seat.color);
    return el('a.panel.card', { href: `/g/${game.id}` },
      boardPicture(game.positions.at(-1), seat.color),
      el('div', {}, el('h3', {}, title), el('p.muted', {}, subtitle),
        el('p.muted', {}, game.moves.length === 0 ? 'No moves yet' : `Move ${Math.ceil(game.moves.length / 2)}, ${game.moves.at(-1).san}`)));
  })));
}

export async function showLobby(main) {
  setHeading('Chess', 'Play the computer, or send a friend a link. No account needed.');
  const recent = el('div');
  main.replaceChildren(el('div.wrap', {},
    el('div.lobby', {},
      startForm('Against the computer', 'It answers within about a second and lets you take moves back.', 'computer', [
        choice('level', 'Strength', [['easy', 'Easy'], ['medium', 'Medium'], ['hard', 'Hard']], 'medium'),
        choice('color', 'Your colour', COLORS, 'random'),
      ], 'Play'),
      startForm('With a friend', 'You get a link. Whoever opens it first plays the other side; everyone after that can watch.', 'friend', [
        choice('color', 'Your colour', COLORS, 'random'),
      ], 'Create a game link'),
      el('figure.panel.famous', {}, boardPicture(IMMORTAL),
        el('figcaption.muted', {}, 'London, 1851. Anderssen gave up a bishop, both rooks and his queen, then mated with three small pieces.'))),
    recent));
  recent.replaceWith((await recentGames()) ?? '');
}
