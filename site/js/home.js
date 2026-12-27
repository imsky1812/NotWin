// The home page: the live widgets, the notch, the films, the dock and the search. Everything the page says is in the HTML.
import * as K from './faces.js';
import { $, $$, calm, pad, make, svg, draw, glyph, isDark, clock, states, paintNotch, say, themed, setTheme, onTick, begin } from './shell.js';
import { calendar, upNext, agenda } from './days.js';
const { text, label, dots, field, circle, box, line, icon, polar, widget: W, wcard, clamp, lerp } = K;

// ---- state shared by the widgets and the notch
const state = { wifi: true, bluetooth: true, nightlight: false, mic: false, camera: false, cup: true, song: false, pos: 74, watch: null, held: 0 };
const watched = () => state.held + (state.watch == null ? 0 : (performance.now() - state.watch) / 1000);

// ---- what this page adds to the notch
const ease = (u) => 1 - Math.pow(1 - u, 3);
let demo = null;
states.push(
  { first: true, moving: true, on: () => demo, key: () => demo.kind, face: () => { const s = (performance.now() - demo.at) / 1000, k = demo.kind;
    if (k === 'open') return [...K.PILL.open, K.dashboard({ left: 598 - s, pos: 74 + s, done: s > 2.4 ? 2 : 1, pop: (i) => ease(clamp((s - .1 - i * .06) / .5)) })];
    return [...K.PILL[k].slice(0, 2), k === 'note' ? 30 : 17, K.pillFace[k](k === 'music' ? { t: s, prog: .4 + s / 200 } : k === 'timer' ? { left: 598 - s } : k === 'power' ? { p: clamp(.3 + ease(clamp(s / 1.6)) * .34), batt: 64 } : {})]; } },
  { moving: true, on: () => state.song, face: () => [...K.PILL.music.slice(0, 2), 17, K.pillFace.music({ t: performance.now() / 1000, prog: state.pos / 214 })] },
  { on: () => state.watch != null, face: () => [...K.PILL.timer.slice(0, 2), 17, K.pillFace.timer({ left: watched() % 3600, total: 60 * Math.ceil((watched() + .01) / 60), name: 'Stopwatch' })] },
);
let demoEnd = 0; const chips = $$('#faces button');
function stopDemo() { demo = null; chips.forEach((b) => b.classList.remove('on')); paintNotch(); }
chips.forEach((b) => b.addEventListener('click', () => { const again = demo?.kind === b.dataset.face; stopDemo(); if (again) return; demo = { kind: b.dataset.face, at: performance.now() }; b.classList.add('on'); clearTimeout(demoEnd); demoEnd = setTimeout(stopDemo, 6000); paintNotch(); }));

// ---- light and dark
const themePill = $('#themePill'), pillArt = svg(284, 136); themePill.append(pillArt);
themed.add(() => { draw(pillArt, W.pill({ k: +isDark() })); themePill.setAttribute('aria-checked', isDark()); }); themePill.addEventListener('click', () => setTheme(!isDark()));

// ---- faces of our own, in the same hand
const world = (city, zone) => { const now = new Date(), there = new Date(now.toLocaleString('en-US', { timeZone: zone })), diff = Math.round((there - now) / 36e5 * 2) / 2; return W.world({ city, time: clock(there), diff: `${diff < 0 ? '-' : '+'}${Math.abs(diff)} H`, at: (there.getHours() + there.getMinutes() / 60) * 2 }); };

// noughts and crosses: you are the red X
const board = ['o', ...Array(8).fill('')], LINES = [[0, 1, 2], [3, 4, 5], [6, 7, 8], [0, 3, 6], [1, 4, 7], [2, 5, 8], [0, 4, 8], [2, 4, 6]];
const won = (b, p) => LINES.find((l) => l.every((i) => b[i] === p)), free = () => board.flatMap((v, i) => (v ? [] : [i]));
const tttFace = () => { let o = ''; const hit = won(board, 'x') ?? won(board, 'o'); const dotsAlong = (x1, y1, x2, y2) => Array.from({ length: 22 }, (_, i) => [lerp(x1, x2, i / 21), lerp(y1, y2, i / 21)]);
  for (const p of [101.3, 182.7]) o += field([...dotsAlong(p, 26, p, 258), ...dotsAlong(26, p, 258, p)], 2.6, 'var(--w-unlit)');
  board.forEach((v, i) => { const x = 60.6 + (i % 3) * 81.4, y = 60.6 + Math.floor(i / 3) * 81.4, fade = hit && !hit.includes(i) ? .3 : 1; if (v === 'x') o += `<g opacity="${fade}">${field([-2, -1, 0, 1, 2].flatMap((k) => (k ? [[x + k * 9, y + k * 9], [x + k * 9, y - k * 9]] : [[x, y]])), 7.4, 'var(--red)')}</g>`; if (v === 'o') o += `<g opacity="${fade}">${field(Array.from({ length: 12 }, (_, k) => polar(x, y, 20, k * 30)), 7.4, 'var(--text)')}</g>`; });
  return wcard(284, 284, 26, o); };
const reply = () => { const f = free(), take = (p) => f.find((i) => { const b = [...board]; b[i] = p; return won(b, p); }); return take('o') ?? take('x') ?? (f.includes(4) ? 4 : f[Math.floor(Math.random() * f.length)]); };

// ---- the wall. [column, row, columns, rows, drawing, { press, name, wide: only on wide screens }]
const names = { wifi: 'Wi-Fi', bluetooth: 'Bluetooth', nightlight: 'Night light', mic: 'Mic access', camera: 'Camera access', cup: 'Keep awake' };
const flip = (k) => () => { state[k] = !state[k]; say(k, names[k], state[k] ? 'On' : 'Off', state[k]); };
const toggle = (k) => [() => W.toggle({ ic: k, on: +state[k] }), { press: flip(k), name: names[k], on: () => state[k], round: true }];
const sec = () => { const d = new Date(); return { h: d.getHours(), m: d.getMinutes(), s: d.getSeconds(), date: d.getDate() }; };
const wide = (o) => [o[0], { ...o[1], wide: true }];
const items = [
  [0, 0, 2, 2, () => W.analog(sec())],
  [8, 0, 2, 2, () => W.media({ pos: state.pos, playing: state.song, id: 'wm' }), { press: () => { state.song = !state.song; }, name: 'Play the sample song', on: () => state.song }],
  [2, 0, 1, 1, ...toggle('wifi')], [6, 0, 1, 1, ...toggle('bluetooth')],
  [3, 0, 2, 1, () => W.stopwatch({ s: watched(), running: state.watch != null }), { press: () => { if (state.watch == null) state.watch = performance.now(); else { state.held = watched(); state.watch = null; } }, name: 'Stopwatch', on: () => state.watch != null, fast: () => state.watch != null }],
  [5, 0, 1, 1, ...wide(toggle('nightlight'))], [7, 0, 1, 1, () => W.weather1({ temp: 21, glyph: 's' }), { wide: true }],
  [0, 2, 1, 2, () => W.stacked({ h: pad(new Date().getHours()), m: pad(new Date().getMinutes()) }), { wide: true }],
  [1, 2, 2, 2, () => W.weather({ dn: [0, 1, 2, 3, 4].map((i) => new Date(Date.now() + i * 864e5).toLocaleDateString('en', { weekday: 'short' })) })], [7, 2, 2, 2, () => W.sun({ day: .82, height: 9 })],
  [9, 2, 1, 1, ...wide(toggle('mic'))], [9, 3, 1, 1, () => world('London', 'Europe/London'), { wide: true }],
  [0, 4, 2, 1, () => { const t = performance.now() / 1000; return W.meters({ cpu: 24 + 9 * Math.sin(t / 3), ram: 48 + 2 * Math.sin(t / 7), disk: 61 }); }, { wide: true }],
  [0, 5, 1, 1, ...wide(toggle('camera'))], [1, 5, 1, 1, () => W.weather1({ temp: 14, glyph: 'r' }), { wide: true }],
  [2, 4, 2, 2, () => calendar(new Date())],
  [4, 4, 2, 1, () => W.pill({ k: +isDark() }), { press: () => setTheme(!isDark()), name: 'Dark mode', on: isDark }],
  [4, 5, 2, 1, () => upNext(new Date())],
  [6, 4, 2, 2, tttFace, { board: true }],
  [2, 1, 1, 1, () => world('Tokyo', 'Asia/Tokyo')], [7, 1, 1, 1, () => world('New York', 'America/New_York')],
  [8, 4, 2, 1, () => W.pill({ ic: 'cup', name: 'Keep awake', k: +state.cup }), { press: flip('cup'), name: 'Keep awake', on: () => state.cup }],
  [8, 5, 1, 1, () => W.weather1({ temp: 9, glyph: 'm' }), { wide: true }], [9, 5, 1, 1, () => W.world({ city: 'Battery', time: '82', diff: '3 H left', at: 39 }), { wide: true }],
];
const wall = $('#wall');
const live = items.map(([c, r, cw, ch, art, o = {}]) => {
  const e = make(o.press ? 'button' : 'div', { className: `wd${o.wide ? ' wide' : ''}${o.round ? ' round' : ''}` }), pic = svg(148 * cw - 12, 148 * ch - 12), dx = (c + cw / 2 - 5) * 148, dy = (r + ch / 2 - 3) * 148;
  Object.entries({ '--dx': dx, '--dy': dy, '--far': (Math.hypot(dx, dy) / 830).toFixed(3), '--turn': (dx < 0 ? 38 : -38) + 'deg', '--deep': (3 + (c * 7 + r * 5) % 9).toFixed(0), '--cw': cw, '--ch': ch }).forEach(([k, v]) => e.style.setProperty(k, v));
  e.style.gridArea = `${r + 1} / ${c + 1} / span ${ch} / span ${cw}`; e.append(pic); wall.append(e);
  const paint = () => { draw(pic, art()); if (o.on) e.setAttribute('aria-pressed', !!o.on()); };
  if (o.press) { e.type = 'button'; e.setAttribute('aria-label', o.name); e.addEventListener('click', () => { o.press(); paint(); paintNotch(); }); } else if (!o.board) e.setAttribute('aria-hidden', 'true');
  if (o.board) { const grid = make('div', { className: 'ttt' }); grid.setAttribute('role', 'group'); grid.setAttribute('aria-label', 'Noughts and crosses. You are X'); let wait = false;
    const refresh = () => { paint(); [...grid.children].forEach((b, i) => { b.setAttribute('aria-label', `Square ${i + 1}, ${board[i] ? board[i].toUpperCase() : 'empty'}`); }); };
    const over = () => won(board, 'x') || won(board, 'o') || !free().length, clear = () => { board.fill(''); board[[0, 2, 6, 8][Math.floor(Math.random() * 4)]] = 'o'; wait = false; refresh(); };
    const end = () => { say('l_star', 'Noughts and crosses', won(board, 'x') ? 'You win' : won(board, 'o') ? 'Nothing wins' : 'A draw', true); setTimeout(clear, 1900); };
    board.forEach((_, i) => grid.append(make('button', { type: 'button', onclick() { if (wait || board[i]) return; board[i] = 'x'; wait = true; refresh(); if (over()) return end(); setTimeout(() => { board[reply()] = 'o'; refresh(); if (over()) end(); else wait = false; }, 420); } }))); e.append(grid); refresh(); }
  themed.add(paint); paint(); return { paint, fast: o.fast };
});

// the wall leans a little towards the mouse, easing after it
if (matchMedia('(hover: hover)').matches) { let tx = 0, ty = 0, x = 0, y = 0, on = false; const step = () => { x += (tx - x) * .07; y += (ty - y) * .07; wall.style.setProperty('--px', x.toFixed(3)); wall.style.setProperty('--py', y.toFixed(3)); if (Math.abs(tx - x) + Math.abs(ty - y) > .003 && scrollY < innerHeight) requestAnimationFrame(step); else on = false; };
  $('.hero').addEventListener('pointermove', (e) => { if (calm.matches) return; tx = (e.clientX / innerWidth - .5) * -2; ty = (e.clientY / innerHeight - .5) * -2; if (!on) { on = true; requestAnimationFrame(step); } }, { passive: true }); }

// ---- the calendar widgets further down
const cal = $('#cal'), calArt = [svg(284, 284), svg(136, 284), svg(136, 136)].slice(0, 2); cal.append(...calArt);
themed.add(() => { draw(calArt[0], calendar(new Date())); draw(calArt[1], agenda()); });

// ---- numbers and the logo
$('#mark').innerHTML = box(0, 0, 256, 256, 56, '#0A0A0C') + [[46, 46], [138, 46], [46, 138]].map(([x, y]) => box(x, y, 72, 72, 22, '#F4F4F6')).join('') + '<rect x="143" y="143" width="62" height="62" rx="18" fill="none" stroke="#D71921" stroke-width="10" stroke-dasharray="15 12" stroke-linecap="round"/>';


// ---- the dock
const dockTry = $('#dockTry'), dockArt = svg(K.DOCK_W(5), 48), peek = svg(244, 196); peek.classList.add('peek'); dockTry.append(dockArt, peek); let focus = 1, over = -1;
const appNames = ['NotWin', 'Notepad', 'Calculator', 'Photos', 'Tasks'], photo = `${box(0, 0, 440, 280, 0, '#111')}${K.cover('pk', 0, 0, 440, 280, 0)}`;
const bars = () => K.windowFrame(440, 280, 'Tasks', ['CPU', 'Memory', 'Network'].map((n, i) => text(n, 24, 92 + i * 62, 15, { w: 500 }) + field(Array.from({ length: 24 }, (_, k) => [150 + k * 11.4, 87 + i * 62]), 7, 'var(--unlit)') + field(Array.from({ length: [7, 12, 4][i] }, (_, k) => [150 + k * 11.4, 87 + i * 62]), 7, 'var(--text)')).join(''));
const windows = [() => ({ w: 284, h: 180, inner: W.pill({ k: +isDark() }) }), () => ({ w: 760, h: 475, inner: K.notepad() }), () => ({ w: 336, h: 475, inner: K.calculator() }), () => ({ w: 440, h: 280, inner: photo }), () => ({ w: 440, h: 280, inner: bars() })];
const paintDock = () => { const d = new Date(); draw(dockArt, K.dock({ focus, hover: over, running: [1, 2, 4], time: clock(d), day: `${d.toLocaleDateString('en', { weekday: 'short' })} ${d.getDate()}` })); };
const rest = (i) => { over = i; paintDock(); peek.classList.toggle('on', i >= 0); if (i < 0) return; draw(peek, K.previewCard([{ title: appNames[i], ...windows[i]() }]).svg); const k = dockTry.clientWidth / 468, w = 244 * Math.max(.8, Math.min(1.2, k)), x = K.dockSlot(i) * k - w / 2; peek.style.width = w + 'px'; peek.style.left = clamp(x, 0, dockTry.clientWidth - w) + 'px'; };
appNames.forEach((n, i) => { const b = make('button', { type: 'button', onpointerenter: () => rest(i), onfocus: () => rest(i), onpointerleave: (e) => { if (e.pointerType === 'mouse') rest(-1); }, onblur: () => rest(-1), onclick: () => { focus = i; rest(i); } }); b.setAttribute('aria-label', `${n} in the sample dock`); b.style.left = `${K.dockSlot(i) / 468 * 100}%`; dockTry.append(b); });
[[28, 'Search this page', 'start'], [68, 'Search this page', 'search']].forEach(([x, n]) => { const b = make('button', { type: 'button', onclick: () => { $('#q').focus({ preventScroll: true }); go('#search'); } }); b.setAttribute('aria-label', n); b.style.left = `${x / 468 * 100}%`; dockTry.append(b); });
themed.add(() => { paintDock(); if (over >= 0) rest(over); });

// ---- the search: this page's parts, a few actions, and sums
const go = (id) => $(id)?.scrollIntoView({ behavior: calm.matches ? 'auto' : 'smooth', block: 'start' });
const jump = (id) => () => { const e = $(id); e.scrollIntoView({ behavior: calm.matches ? 'auto' : 'smooth', block: 'center' }); e.classList.add('found'); setTimeout(() => e.classList.remove('found'), 1800); };
const page = (n, ic, id, about, words = '') => ({ n, ic, about, words, do: 'Go there', run: () => go(id) }), app = (n, ic, id, words = '', img) => ({ n, ic, img, about: 'Part of NotWin', words, do: 'Show it', run: jump(id) });
const known = [
  { n: 'Dark mode', ic: 'l_moon', about: () => (isDark() ? 'On, for this page' : 'Off, for this page'), words: 'light theme night', do: 'Switch', run: () => { setTheme(!isDark()); find(); } },
  { n: 'Download NotWin', ic: 'l_dl', about: 'The installer, about 120 MB', words: 'install get setup exe', do: 'Download', run: () => { location.href = $('.btn').href; } },
  app('Notepad', '', '#p-notepad', 'text editor', '.Notepad'), app('Calculator', '', '#p-calc', 'sums maths', '.Calculator'), app('Photos', '', '#p-photos', 'pictures video', '.Photos'), app('Tasks', '', '#p-tasks', 'task manager cpu', '.Tasks'),
  app('Files', 'l_folder', '#p-files', 'explorer folder'), app('Clipboard', 'clip', '#p-clip', 'copy paste'), app('Screenshots', 'l_crop', '#p-shot', 'snip capture'), app('Quick settings', 'l_half', '#p-quick', 'wifi bluetooth notifications'), app('Volume and brightness', 'l_vol', '#p-vol', 'sound'), app('Window switcher', 'l_winw', '#p-tab', 'alt tab'),
  { n: 'Google Calendar', ic: 'l_grid', about: 'The guide, about five minutes', words: 'events meetings connect', do: 'Open', run: () => { location.href = 'calendar.html'; } }, page('Set it up', 'l_box', '#install', 'Three steps, about a minute', 'install'),
  { n: 'Setup guide', ic: 'l_doc', about: 'Every step, updates and fixes', words: 'install help stuck uninstall update smartscreen', do: 'Open', run: () => { location.href = 'setup.html'; } }, page('Widgets', 'l_app', '#widgets', 'On this page', 'clock weather'), page('Notch', 'l_min', '#the-notch', 'On this page', 'island pill'), page('Dock', 'l_desk', '#dock', 'On this page', 'taskbar'), page('Questions', 'chat', '#questions', 'On this page', 'faq help taskbar back windows 10'), page('Privacy', 'l_shield', '#private', 'On this page', 'data tracking'),
  { n: 'GitHub', ic: 'l_open', about: 'The code and every release', words: 'source open', do: 'Open', run: () => { location.href = 'https://github.com/imsky1812/NotWin'; } },
];
/** A sum typed in the field: + - * / and brackets. Anything else gives undefined. */
export function sum(s) { s = s.replace(/[×x]/gi, '*').replace(/÷/g, '/').replace(/−/g, '-').replace(/\s+/g, ''); if (!/^[\d.()+*/-]+$/.test(s) || !/[\d)][+*/-]/.test(s)) return; let i = 0;
  const unit = () => { if (s[i] === '-') { i++; return -unit(); } if (s[i] === '(') { i++; const v = add(); if (s[i++] !== ')') throw 0; return v; } const m = /^(\d+\.?\d*|\.\d+)/.exec(s.slice(i)); if (!m) throw 0; i += m[0].length; return +m[0]; };
  const times = () => { let v = unit(); while (s[i] === '*' || s[i] === '/') v = s[i++] === '*' ? v * unit() : v / unit(); return v; }, add = () => { let v = times(); while (s[i] === '+' || s[i] === '-') v = s[i++] === '+' ? v + times() : v - times(); return v; };
  try { const v = add(); return i === s.length && Number.isFinite(v) ? +v.toPrecision(10) : undefined; } catch { return undefined; } }
const q = $('#q'), hits = $('#hits'), ghost = $('#ghost'); let found = [], at = 0, last = '';
const score = (k, s) => { const n = k.n.toLowerCase(); return n.startsWith(s) ? 0 : n.split(' ').some((w) => w.startsWith(s)) ? 1 : k.words?.split(' ').some((w) => w.startsWith(s)) || k.words?.includes(s) ? 2 : 9; };
function find() { const s = q.value.trim().toLowerCase(), v = sum(s); at = 0; ghost.replaceChildren();
  if (v !== undefined) found = [{ n: String(v), sum: s, do: 'Copy', run: () => { navigator.clipboard?.writeText(String(v)).then(() => say('l_copy', 'Copied', String(v), false)).catch(() => {}); } }];
  else if (!s) found = [known[0], known[12], { n: '31 × 40', ic: 'l_calc', about: 'Do a sum', do: 'Try it', run: () => { q.value = '31 × 40'; find(); q.focus({ preventScroll: true }); } }, known[1]];
  else { found = known.map((k) => [score(k, s), k]).filter(([n]) => n < 9).sort((a, b) => a[0] - b[0]).slice(0, 4).map(([, k]) => k); const n = found[0]?.n; if (n?.toLowerCase().startsWith(q.value.toLowerCase())) ghost.append(make('span', { textContent: q.value }), n.slice(q.value.length)); }
  hits.replaceChildren(...found.map((k, i) => { const b = make('div', { className: 'hit' + (k.sum ? ' sum' : ''), id: 'hit' + i, onclick: () => k.run(), onpointermove: () => pick(i) }); b.setAttribute('role', 'option'); b.style.setProperty('--i', found.length - 1 - i); b.style.cursor = 'pointer';
    if (k.sum) { const w = Math.max(200, K.dotsWidth(k.n, 5, 1.7)), big = svg(w, 46, dots(k.n, 0, 0, 5, 1.7)); big.classList.add('big'); big.setAttribute('preserveAspectRatio', 'xMinYMid meet'); b.append(make('div', {}, make('span', { textContent: k.sum.replace(/\*/g, '×') + ' =' }), big), make('em', { textContent: k.do })); b.setAttribute('aria-label', `${k.sum} is ${k.n}`); }
    else b.append(make('i', {}, k.img ? make('img', { src: `img/ico-notwin${k.img}.png`, alt: '' }) : glyph(k.ic, 'var(--text)')), make('div', {}, make('b', { textContent: k.n }), make('span', { textContent: typeof k.about === 'function' ? k.about() : k.about })), make('em', { textContent: k.do })); return b; }));
  if (!found.length) hits.append(make('p', { className: 'none', textContent: 'Nothing on this page. Try "dock", "calendar" or a sum.' })); pick(0); last = s; }
const pick = (i) => { at = i; [...hits.children].forEach((e, k) => e.setAttribute('aria-selected', k === i)); if (found[i]) q.setAttribute('aria-activedescendant', 'hit' + i); else q.removeAttribute('aria-activedescendant'); };
q.addEventListener('input', () => { if (q.value.trim().toLowerCase() !== last || !q.value.trim()) find(); else { ghost.replaceChildren(); } });
q.addEventListener('keydown', (e) => { const n = found.length; if (e.key === 'ArrowDown' && n) { e.preventDefault(); pick((at + 1) % n); } else if (e.key === 'ArrowUp' && n) { e.preventDefault(); pick((at + n - 1) % n); } else if (e.key === 'Enter' && n) { e.preventDefault(); found[at].run(); } else if (e.key === 'ArrowRight' && ghost.textContent && q.selectionStart === q.value.length) { e.preventDefault(); q.value = found[0].n; find(); } else if (e.key === 'Escape') { q.value = ''; find(); } });
find();

onTick.add(() => { if (state.song) state.pos = (state.pos + 1) % 214; if (scrollY < innerHeight * 1.6) live.forEach((w) => w.paint()); paintDock(); });
begin();
