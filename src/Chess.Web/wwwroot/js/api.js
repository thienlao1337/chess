// The REST API, the event stream, and the seats this browser holds.

export class ApiError extends Error {
  constructor(status, message) {
    super(message);
    this.status = status;
  }
}

async function request(path, { method = 'GET', token, body } = {}) {
  let response;
  try {
    response = await fetch(path, {
      method,
      headers: { ...(token && { 'X-Player-Token': token }), ...(body && { 'Content-Type': 'application/json' }) },
      body: body && JSON.stringify(body),
    });
  } catch {
    throw new ApiError(0, 'No connection to the server.');
  }
  const data = await response.json().catch(() => null);
  if (response.ok) return data;
  throw new ApiError(response.status, response.status === 429
    ? 'Too many requests. Wait a moment.'
    : data?.detail ?? 'Something went wrong on the server.');
}

const act = (action) => (id, token, body) => request(`/api/games/${encodeURIComponent(id)}/${action}`, { method: 'POST', token, body });

export const api = {
  create: (body) => request('/api/games', { method: 'POST', body }),
  get: (id) => request(`/api/games/${encodeURIComponent(id)}`),
  join: act('join'),
  move: act('moves'),
  undo: act('undo'),
  resign: act('resign'),
  hint: act('hint'),
  /** Calls back with the current state and with every later one. Reconnects on its own. */
  watch(id, onGame, onConnection) {
    const source = new EventSource(`/api/games/${encodeURIComponent(id)}/events`);
    source.addEventListener('game', (event) => onGame(JSON.parse(event.data)));
    source.addEventListener('open', () => onConnection(true));
    source.addEventListener('error', () => onConnection(false));
    return () => source.close();
  },
};

const KEY = 'chess.seats';
const MAX_SEATS = 30;

/** { id, color, token }[], newest first. Losing them only turns the player into a spectator. */
export const seats = {
  all() {
    try {
      const stored = JSON.parse(localStorage.getItem(KEY));
      return Array.isArray(stored) ? stored : [];
    } catch {
      return [];
    }
  },
  of: (id) => seats.all().find((seat) => seat.id === id),
  add({ color, token, game }) {
    const others = seats.all().filter((seat) => seat.id !== game.id);
    localStorage.setItem(KEY, JSON.stringify([{ id: game.id, color, token }, ...others].slice(0, MAX_SEATS)));
  },
  remove: (id) => localStorage.setItem(KEY, JSON.stringify(seats.all().filter((seat) => seat.id !== id))),
};
