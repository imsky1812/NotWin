// The setup guide: the windows to try, how far along you are in the notch, and the small desktop. All the words are in the HTML.
import * as K from './faces.js';
import { $, $$, calm, svg, draw, glyph, isDark, clock, say, themed, onTick, begin } from './shell.js';
import { go, where } from './walk.js';
const { text, box, g, widget: W } = K;

// ---- Windows' warning
const smart = $('#smart'), more = $('#moreInfo');
more.addEventListener('click', () => { const on = smart.classList.toggle('open'); more.setAttribute('aria-expanded', on); });
$('#runAnyway').addEventListener('click', () => go($('#yes')));

// ---- NotWin's setup card, with the words of Startup/SetupCard.cs and the steps of NotWin.Setup/Installer.cs
const card = $('#setup'), film = $('video', card), title = $('#setupTitle'), state = $('#setupState'), bar = $('#setupBar'), says = $('#setupSays'), press = $('#setupGo'), first = says.textContent;
const face = (kind, name, line, ic, act) => { card.className = `setup dark ${kind}`; title.textContent = name; says.textContent = line; state.textContent = ''; $('span', press).textContent = act; $('i', press).replaceChildren(glyph(ic)); };
const parts = [[0, 'Starting', 500], [.08, 'Unpacking', 1300], [.35, 'Signing for this PC', 900], [.5, 'Copying', 1000], [.65, 'Setting up notifications', 1000], [.85, 'Adding it to Start', 700], [1, 'Starting NotWin', 900]];
press.addEventListener('click', async () => {
  if (card.classList.contains('done')) { face('', 'Install NotWin', first, 'l_dl', 'Install'); go($('#around'), 'start'); return; }
  face('run', 'Installing NotWin', 'This takes about half a minute.', 'l_dl', 'Install'); if (!calm.matches) film.play().catch(() => {});
  for (const [to, name, ms] of parts) { state.textContent = name; bar.style.transform = `scaleX(${to})`; await new Promise((r) => setTimeout(r, ms)); }
  face('done', 'NotWin is installed', 'It is running now. Rest the mouse on the notch for the dashboard; Settings is the gear in its corner. If you quit NotWin, search for NotWin in Start to open it again.', 'l_check', 'Done'); bar.style.transform = ''; film.pause(); press.focus({ preventScroll: true });
});

// ---- the small desktop: 960 by 600
const scene = $('#scene'), desk = svg(960, 600); scene.append(desk);
const S = 1.2, dockX = (960 - K.DOCK_W(5) * S) / 2, popup = (w, rows, lit) => box(0, 0, w, rows.length * 36 + 16, 18, 'var(--popup)', 'var(--line)', 1) + rows.map((r, i) => (i === lit ? box(8, 8 + i * 36, w - 16, 36, 11, 'var(--active)') : '') + text(r, 22, 31.5 + i * 36, 15)).join('');
const found = (y, app, name, lit) => box(12, y, 396, 58, 18, lit ? 'var(--text)' : 'none') + K.appIcon(app, 28, y + 15, 28) + text(name, 72, y + 27, 16, { w: 500, fill: lit ? 'var(--page)' : 'var(--text)' }) + text('App', 72, y + 45, 13, { fill: lit ? 'var(--page)' : 'var(--dim)' }) + (lit ? text('Open', 390, y + 35, 13.5, { at: 'end', fill: 'var(--page)' }) : '');
const layers = [ // [name, when it is there, x, y, scale, drawing]
  ['still', null, 40, 112, .62, () => { const d = new Date(); return W.analog({ h: d.getHours(), m: d.getMinutes(), s: d.getSeconds(), date: d.getDate() }) + g(296, 0, W.weather({ dn: [0, 1, 2, 3, 4].map((i) => new Date(Date.now() + i * 864e5).toLocaleDateString('en', { weekday: 'short' })) })) + g(0, 296, W.pill({ k: +isDark() })) + g(296, 296, W.toggle({ ic: 'wifi', on: 1 })) + g(444, 296, W.toggle({ ic: 'bluetooth', on: 1 })); }],
  ['rest', ['dock', 'win', 'widget', 'start'], (960 - 196 * S) / 2, 12, S, () => box(0, 0, 196, 34, 17, 'var(--pill)', 'var(--pill-edge)', 1) + K.pillFace.rest({ time: clock() })],
  ['open', ['notch'], (960 - 770 * 1.1) / 2, 12, 1.1, () => box(0, 0, 770, 232, 34, 'var(--pill)', 'var(--pill-edge)', 1) + K.dashboard({ left: 598, pos: 74, done: 1 })],
  ['dock', ['dock', 'win', 'start'], dockX, 600 - 48 * S - 14, S, () => { const d = new Date(); return K.dock({ focus: -1, running: [1, 2], time: clock(d), day: `${d.toLocaleDateString('en', { weekday: 'short' })} ${d.getDate()}` }); }],
  ['win', ['win'], 270, 302, 1, () => box(0, 0, 420, 212, 28, 'var(--glass)', 'var(--line)', 1) + found(12, 0, 'NotWin') + found(74, 1, 'Notepad', true) + box(12, 144, 396, 56, 17, 'var(--card)', 'var(--line)', 1) + text('not', 32, 178, 18) + `<text x="32" y="178" font-size="18" font-family="Geist" fill="none">not<tspan fill="var(--holder)">epad</tspan></text>`],
  ['key', ['win'], 790, 408, 1, () => box(0, 8, 96, 92, 24, 'var(--dim)') + box(0, 0, 96, 92, 24, 'var(--text)') + text('Win', 48, 55, 26, { at: 'mid', w: 500, fill: 'var(--page)' })],
  ['menu', ['widget'], 150, 214, 1, () => popup(250, ['Edit widgets', 'Remove analogue clock'], 0)],
  ['start', ['start'], dockX, 600 - 48 * S - 26 - 196, 1, () => popup(230, ['Settings…', 'Add a program…', 'Keep taskbar visible', 'Start with Windows', 'Quit NotWin'], 0)],
];
desk.innerHTML = layers.map(([n, , x, y, s]) => `<g transform="translate(${x} ${y}) scale(${s})"><g class="${n === 'still' ? '' : 'lay '}l-${n}"></g></g>`).join('') + `<g class="arrow"><path d="M0 0V25L6.5 19L11 29L15.5 27L11 17.5H20Z" fill="#fff" stroke="#000" stroke-width="1.6" stroke-linejoin="round"/></g>`;
const drawn = layers.map(([n, , , , , art]) => [$(`.l-${n}`, desk), art]), arrow = $('.arrow', desk), paint = () => drawn.forEach(([e, art]) => draw(e, art()));
const spots = { dock: [560, 572], win: [735, 330], notch: [476, 26], widget: [140, 204], start: [dockX + 28 * S, 560] }, places = $$('#places button');
function show(name) { if (scene.dataset.at === name && places.some((b) => b.ariaPressed === 'true')) return; scene.dataset.at = name; layers.forEach(([n, on]) => { if (on) $(`.l-${n}`, desk).classList.toggle('on', on.includes(name)); }); arrow.style.transform = `translate(${spots[name][0]}px, ${spots[name][1]}px)`; places.forEach((b) => b.setAttribute('aria-pressed', b.dataset.at === name)); }
places.forEach((b) => { b.addEventListener('click', () => show(b.dataset.at)); b.addEventListener('pointerenter', (e) => { if (e.pointerType === 'mouse') show(b.dataset.at); }); });
themed.add(paint); show('dock'); let near = false; new IntersectionObserver(([e]) => { near = e.isIntersecting; }).observe(scene); onTick.add(() => { if (near) paint(); });

// ---- the line that brings the taskbar back
$('#copyFix').addEventListener('click', () => navigator.clipboard?.writeText($('#fix').textContent).then(() => say('l_copy', 'Copied', 'Paste it', false)).catch(() => {}));

begin(); where();
