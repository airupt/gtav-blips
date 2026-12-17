import './style.css';
import { loadBlips } from './data.js';

const input = document.querySelector('#q');
const count = document.querySelector('#count');
const grid = document.querySelector('#grid');
const toast = document.querySelector('#toast');
const params = new URLSearchParams(location.search);
input.value = params.get('q') ?? '';

let toastTimer;
function copy(text) {
  navigator.clipboard?.writeText(text);
  toast.textContent = `Copied ${text}`;
  toast.classList.add('on');
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => toast.classList.remove('on'), 1200);
}

function card(blip) {
  const el = document.createElement('div');
  el.className = 'card';
  const icon = document.createElement('div');
  icon.className = 'icon';
  icon.innerHTML = blip.svg;
  const id = document.createElement('button');
  id.className = 'id';
  id.textContent = blip.id ?? '–';
  id.title = blip.id === undefined ? 'No known ID' : 'Copy ID';
  if (blip.id !== undefined) id.onclick = () => copy(String(blip.id));
  const name = document.createElement('button');
  name.className = 'name';
  name.textContent = blip.name;
  name.title = blip.name;
  name.onclick = () => copy(blip.name);
  el.append(icon, id, name);
  return el;
}

function main(blips) {
  const cards = new Map(blips.map((b) => [b, card(b)]));

  function render() {
    const q = input.value.trim().toLowerCase();
    const exact = /^\d+$/.test(q) ? Number(q) : null;
    const rows = blips.filter((b) => !q || (exact !== null ? b.id === exact || b.hay.includes(q) : b.hay.includes(q)));
    if (exact !== null) rows.sort((a, b) => (b.id === exact) - (a.id === exact));
    grid.replaceChildren(...rows.map((b) => cards.get(b)));
    count.textContent = `${rows.length} of ${blips.length} blips`;
    const p = new URLSearchParams();
    if (input.value) p.set('q', input.value);
    history.replaceState(null, '', p.size ? `?${p}` : location.pathname);
  }

  let timer;
  input.addEventListener('input', () => { clearTimeout(timer); timer = setTimeout(render, 60); });
  render();
  input.focus();
}

loadBlips().then(main).catch((err) => {
  count.textContent = `Failed to load data: ${err.message}`;
});
