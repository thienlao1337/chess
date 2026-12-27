/** el('button.btn.primary', { type: 'button', onclick }, 'Play') */
export function el(selector, props = {}, ...children) {
  const [tag, ...classes] = selector.split('.');
  const node = document.createElement(tag || 'div');
  if (classes.length) node.className = classes.join(' ');
  for (const [name, value] of Object.entries(props)) {
    if (value === undefined || value === null || value === false) continue;
    if (name.startsWith('on')) node.addEventListener(name.slice(2), value);
    else node.setAttribute(name, value === true ? '' : value);
  }
  node.append(...children.flat().filter((child) => child !== null && child !== undefined && child !== false));
  return node;
}

const SVG = 'http://www.w3.org/2000/svg';

/** One chess piece from its FEN letter. */
export function pieceIcon(letter) {
  const svg = document.createElementNS(SVG, 'svg');
  const use = document.createElementNS(SVG, 'use');
  use.setAttribute('href', `/pieces.svg#${letter.toLowerCase()}`);
  svg.setAttribute('class', `piece ${letter === letter.toUpperCase() ? 'white' : 'black'}`);
  svg.setAttribute('aria-hidden', 'true');
  svg.append(use);
  return svg;
}

let hideToast;
export function toast(message) {
  const node = document.getElementById('toast');
  node.textContent = message;
  node.classList.add('shown');
  clearTimeout(hideToast);
  hideToast = setTimeout(() => node.classList.remove('shown'), 3500);
}

export function setHeading(title, subtitle) {
  const heading = document.getElementById('title');
  if (heading.textContent !== title) heading.textContent = title;
  document.getElementById('subtitle').textContent = subtitle;
  document.title = title === 'Chess' ? title : `${title} · Chess`;
}
