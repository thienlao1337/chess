import { showGame } from './game.js';
import { showLobby } from './lobby.js';

document.getElementById('theme').addEventListener('click', () => {
  const root = document.documentElement;
  const dark = root.dataset.theme ? root.dataset.theme === 'dark' : matchMedia('(prefers-color-scheme: dark)').matches;
  root.dataset.theme = dark ? 'light' : 'dark';
  localStorage.setItem('chess.theme', root.dataset.theme);
});

const main = document.getElementById('main');
const [, page, id] = location.pathname.split('/');
if (page === 'g' && id) showGame(main, id);
else showLobby(main);
