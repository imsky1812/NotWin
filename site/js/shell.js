// What every page of the site shares: the notch and its menu, light and dark, the films, and a tick once a second.
import * as K from './faces.js';
const { text, dots, field, icon } = K;

export const $ = (s, el = document) => el.querySelector(s), $$ = (s, el = document) => [...el.querySelectorAll(s)];
export const root = document.documentElement, calm = matchMedia('(prefers-reduced-motion: reduce)'), pad = (n) => String(n).padStart(2, '0');
export const make = (tag, props = {}, ...kids) => { const e = Object.assign(document.createElement(tag), props); e.append(...kids); return e; };
export const svg = (w, h, inner = '') => { const e = document.createElementNS('http://www.w3.org/2000/svg', 'svg'); e.setAttribute('viewBox', `0 0 ${w} ${h}`); e.setAttribute('aria-hidden', 'true'); if (inner) e.innerHTML = inner; return e; };
/** Writes a drawing only when it changed. */
export const draw = (e, s) => { if (e._s !== s) { e._s = s; e.innerHTML = s; } };
export const glyph = (name, stroke = 'currentColor') => svg(24, 24, icon(name, 0, 0, 24, stroke));
$$('[data-ic]').forEach((e) => e.append(glyph(e.dataset.ic)));
export const isDark = () => root.classList.contains('dark');
export const clock = (d = new Date()) => `${pad(d.getHours())}:${pad(d.getMinutes())}`;

// ---- the notch
const notch = $('#notch'), pill = $('#notchPill'), menu = $('#menu'); let face = $('#notchFace'), shown = null, said = null, film = null, timer = 0;
/** What a page lets the notch show: { on, face, key, moving, first }. The first one that is on wins; `first` goes before the notch's own words. */
export const states = [];
const rest = { on: () => true, face: () => [196, 34, 17, dots(clock(), 16, 17 - 8.25, 1.8, .65) + text('Menu', 162, 21.3, 12.5, { w: 500, at: 'end' }) + field([[172, 14], [178, 14], [172, 20]], 3.2, 'var(--text)') + field([[178, 20]], 3.2, 'var(--red)')] };
const word = { on: () => said, key: () => said.name + said.on, face: () => [said.w, 34, 17, icon(said.ic, 13, 8.5, 17) + text(said.name, 38, 21.3, 12.5, { w: 500 }) + text(said.on, said.w - 16, 21.3, 12.5, { w: 500, at: 'end', fill: said.lit ? 'var(--redtext)' : 'var(--dim)' })] };
const playing = { on: () => film, moving: true, face: () => [...K.PILL.music.slice(0, 2), 17, K.pillFace.music({ t: performance.now() / 1000, prog: film.currentTime / (film.duration || 14), title: film.dataset.name, artist: 'NotWin film' })] };
const current = () => [...states.filter((s) => s.first), word, playing, ...states.filter((s) => !s.first), rest].find((s) => s.on());
const size = (w, h, r) => { notch.style.setProperty('--nw', w + 'px'); notch.style.setProperty('--nh', h + 'px'); notch.style.setProperty('--nr', r + 'px'); };
let busy = false;
export function paintNotch() {
  if (notch.classList.contains('open')) return;
  const now = current(), key = now.key?.() ?? '', [w, h, r, inner] = now.face(), k = Math.min(1, (innerWidth - 24) / w);
  if (shown?.now !== now || shown.key !== key) { const next = svg(w, h); next.setAttribute('width', w * k); next.setAttribute('height', h * k); if (shown) next.classList.add('swap'); face.replaceWith(next); face = next; shown = { now, key }; size(w * k, h * k, r * k); }
  draw(face, inner);
  if (!busy && !calm.matches && now.moving) { busy = true; const go = () => { if (current().moving && !document.hidden && !notch.classList.contains('open')) { paintNotch(); requestAnimationFrame(go); } else { busy = false; paintNotch(); } }; requestAnimationFrame(go); }
}
/** A short word from the notch, as when a switch is moved in NotWin. */
export function say(ic, name, on, lit) { said = { ic, name, on, lit, w: Math.round(92 + name.length * 7 + on.length * 7) }; clearTimeout(timer); timer = setTimeout(() => { said = null; paintNotch(); }, 1700); paintNotch(); }

let openedAt = 0, hover = 0;
function openMenu(on, focus) { clearTimeout(hover); if (on === notch.classList.contains('open')) return; notch.classList.toggle('open', on); pill.setAttribute('aria-expanded', on); menu.inert = !on;
  if (on) { openedAt = performance.now(); const w = Math.min(720, innerWidth - 24); notch.style.setProperty('--mw', w + 'px'); size(w, menu.offsetHeight, 34); if (focus) $('a', menu).focus({ preventScroll: true }); }
  else { shown = null; paintNotch(); if (focus) pill.focus({ preventScroll: true }); } }
menu.inert = true;
pill.addEventListener('click', (e) => openMenu(true, e.detail === 0));
notch.addEventListener('pointerenter', (e) => { if (e.pointerType === 'mouse' && !states.some((s) => s.first && s.on())) hover = setTimeout(() => openMenu(true), 160); });
notch.addEventListener('pointerleave', (e) => { clearTimeout(hover); if (e.pointerType === 'mouse') hover = setTimeout(() => openMenu(false), 280); });
menu.addEventListener('click', (e) => { if (e.target.closest('a')) openMenu(false); });
document.addEventListener('pointerdown', (e) => { if (!notch.contains(e.target)) openMenu(false); });
document.addEventListener('keydown', (e) => { if (e.key === 'Escape' && notch.classList.contains('open')) openMenu(false, true); });
notch.addEventListener('focusout', (e) => { if (e.relatedTarget && !notch.contains(e.relatedTarget)) openMenu(false); });
addEventListener('resize', () => { if (notch.classList.contains('open')) openMenu(false); shown = null; paintNotch(); });

// ---- light and dark
/** Drawings to do again when the theme changes. */
export const themed = new Set();
export function setTheme(dark, tell = true) { if (dark === isDark()) return; const go = () => { root.classList.replace(dark ? 'light' : 'dark', dark ? 'dark' : 'light'); $('meta[name=theme-color]').content = dark ? '#141212' : '#E4E2E2'; themed.forEach((f) => f()); };
  try { localStorage.setItem('notwin-theme', dark ? 'dark' : 'light'); } catch { /* private window */ }
  if (tell) say('l_moon', 'Dark mode', dark ? 'On' : 'Off', dark);
  if (document.startViewTransition && !calm.matches) document.startViewTransition(go); else go(); }
if (!isDark()) $('meta[name=theme-color]').content = '#E4E2E2';

// ---- numbers in dots
$$('.num').forEach((e) => { const d = 8, g = 3, w = K.dotsWidth(e.dataset.num, d, g); e.append(svg(w, 7 * (d + g) - g, dots(e.dataset.num, 0, 0, d, g))); });

// ---- films: silent, and only while you can see them
const films = $$('.film').map((f) => { const v = $('video', f), name = f.dataset.film, bar = make('div', { className: 'film-bar' }), play = make('button', { type: 'button' }), sound = make('button', { type: 'button' }); v.dataset.name = name; v.removeAttribute('controls');
  const one = { v, seen: false, held: calm.matches }; const show = () => { play.replaceChildren(glyph(v.paused ? 'l_play' : 'l_pause')); play.setAttribute('aria-label', `${v.paused ? 'Play' : 'Pause'} the ${name.toLowerCase()} film`); sound.replaceChildren(glyph(v.muted ? 'l_mute' : 'l_vol')); sound.setAttribute('aria-pressed', !v.muted); sound.setAttribute('aria-label', `Sound for the ${name.toLowerCase()} film`); film = films.find((o) => !o.v.muted && !o.v.paused)?.v ?? null; paintNotch(); };
  one.sync = () => { if (one.seen && !one.held) v.play().catch(() => {}); else v.pause(); };
  play.onclick = () => { one.held = !v.paused; one.seen = true; one.sync(); }; sound.onclick = () => { const on = v.muted; films.forEach((o) => { o.v.muted = true; }); v.muted = !on; if (on) { v.currentTime = 0; one.held = false; one.seen = true; one.sync(); } };
  ['play', 'pause', 'volumechange'].forEach((n) => v.addEventListener(n, () => films && show())); one.show = show; bar.append(play, sound); f.append(bar); return one; });
films.forEach((f) => f.show());
const watch = new IntersectionObserver((es) => es.forEach((e) => { const f = films.find((o) => o.v === e.target); f.seen = e.isIntersecting; if (!f.seen) f.v.muted = true; f.sync(); }), { threshold: .35 }); films.forEach((f) => watch.observe(f.v));
// each film is fetched and its first picture decoded a screen and a half early, so nothing stutters as it arrives
const soon = new IntersectionObserver((es) => es.forEach((e) => { if (!e.isIntersecting) return; soon.unobserve(e.target); e.target.preload = 'auto'; const i = new Image(); i.src = e.target.poster; i.decode().catch(() => {}); }), { rootMargin: '150% 0px' }); films.forEach((f) => soon.observe(f.v));

// ---- once a second, on the second
export const onTick = new Set(); let beat = 0;
function tick() { clearTimeout(beat); if (document.hidden) return; onTick.forEach((f) => f()); if (!busy) paintNotch(); beat = setTimeout(tick, 1000 - Date.now() % 1000 + 4); }
document.addEventListener('visibilitychange', () => { if (document.hidden) films.forEach((f) => f.v.pause()); else { films.forEach((f) => f.sync()); tick(); } });
/** Draws everything and starts the clock; a page calls it last. */
export function begin() { themed.forEach((f) => f()); tick(); }
