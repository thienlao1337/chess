const other = (color) => (color === 'white' ? 'black' : 'white');
const capital = (word) => word[0].toUpperCase() + word.slice(1);

const DRAWS = {
  stalemate: 'Stalemate',
  fiftyMoveRule: 'Fifty moves without progress',
  threefoldRepetition: 'The same position three times',
  insufficientMaterial: 'Not enough pieces left to mate',
};

/** Heading and second line for a game, as seen by the player of `me` or by a spectator (undefined). */
export function describe(game, me) {
  const computer = game.opponent === 'computer';
  const against = computer ? `${capital(game.level)} computer` : 'A friend';
  const subtitle = me ? `${against}, you play ${capital(me)}` : 'You are watching';
  if (game.status === 'inProgress') {
    if (game.waitingForFriend) return { title: 'Waiting for your friend', subtitle };
    const check = game.inCheck ? 'Check. ' : '';
    if (!me) return { title: `${check}${capital(game.turn)} to move`, subtitle };
    if (game.turn === me) return { title: `${check}Your move`, subtitle };
    return { title: computer ? 'The computer is thinking' : "Your friend's move", subtitle };
  }
  if (DRAWS[game.status]) return { title: 'Draw', subtitle: DRAWS[game.status] };
  const winner = game.result === '1-0' ? 'white' : 'black';
  const how = game.status === 'checkmate' ? 'Checkmate' : `${capital(other(winner))} resigned`;
  if (!me) return { title: `${capital(winner)} wins`, subtitle: how };
  return { title: winner === me ? 'You win' : 'You lose', subtitle: `${how}. ${subtitle}` };
}

export const playerName = (game, color, me) => {
  if (color === me) return 'You';
  if (game.opponent === 'computer') return color === game.computerColor ? `Computer, ${game.level}` : 'Player';
  return me ? 'Your friend' : capital(color);
};
