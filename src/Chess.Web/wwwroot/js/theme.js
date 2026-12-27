// Runs before the first paint so a chosen theme does not flash the other one.
const stored = localStorage.getItem('chess.theme');
if (stored) document.documentElement.dataset.theme = stored;
