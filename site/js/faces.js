// NotWin's interface, redrawn from src/NotWin: every face is a pure function (state) => SVG string in the app's own pixels.
// The same drawings the intro films use.
import { ICONS, FONT } from './icons.js';

export const clamp = (x, a = 0, b = 1) => Math.min(b, Math.max(a, x));
export const lerp = (a, b, u) => a + (b - a) * u;

// ---- drawing: the Face API of Widgets/Face.cs
const n = (x) => +x.toFixed(2);
const T = 'var(--text)', D = 'var(--dim)', U = 'var(--unlit)', R = 'var(--red)';
const cols = (s) => [...s].reduce((a, c) => a + (FONT[c]?.[0].length ?? 3) + 1, -1);
export const dotsWidth = (s, dot, gap) => cols(s) * (dot + gap) - gap;
const circ = (x, y, r) => `M${n(x - r)} ${n(y)}a${n(r)} ${n(r)} 0 1 0 ${n(2 * r)} 0a${n(r)} ${n(r)} 0 1 0 ${n(-2 * r)} 0`;
export const field = (pts, dot, fill) => (pts.length ? `<path fill="${fill}" d="${pts.map((p) => circ(p[0], p[1], dot / 2)).join('')}"/>` : '');
export function dots(s, x, y, dot, gap, { fill = T, colon = R, at = 'start' } = {}) {
  const w = dotsWidth(s, dot, gap), p = dot + gap; if (at === 'end') x -= w; if (at === 'mid') x -= w / 2;
  const a = [], b = []; let c0 = 0;
  for (const ch of s) { const g = FONT[ch]; if (!g) { c0 += 4; continue; }
    g.forEach((row, r) => [...row].forEach((v, c) => { if (v === '1') (ch === ':' ? b : a).push([x + (c0 + c) * p + dot / 2, y + r * p + dot / 2]); })); c0 += g[0].length + 1; }
  return field(a, dot, fill) + field(b, dot, colon);
}
const esc = (s) => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;');
export const text = (s, x, y, size, { w = 400, fill = T, at = 'start', mono, serif, op, extra = '' } = {}) =>
  `<text x="${n(x)}" y="${n(y)}" font-size="${size}" font-weight="${w}" fill="${fill}" font-family="${mono ? 'Geist Mono' : serif ? 'Instrument Serif' : 'Geist'}" text-anchor="${at === 'mid' ? 'middle' : at}"${op != null ? ` opacity="${n(op)}"` : ''} ${extra}>${esc(s)}</text>`;
export const label = (s, x, y, { fill = D, at, size = 11 } = {}) => text(s.toUpperCase(), x, y, size, { fill, at, mono: true });
export const icon = (name, x, y, size, stroke = T, fill = 'none', sw) => { const [d, w] = ICONS[name] ?? [];
  if (!d) throw new Error('no icon ' + name);
  return `<g transform="translate(${n(x)} ${n(y)}) scale(${n(size / 24 * 1000) / 1000})"><path d="${d}" fill="${fill}" stroke="${stroke}" stroke-width="${sw ?? w}" stroke-linecap="round" stroke-linejoin="round"/></g>`; };
export const circle = (x, y, r, fill = 'none', stroke = 'none', sw = 0) => `<circle cx="${n(x)}" cy="${n(y)}" r="${n(Math.max(0, r))}" fill="${fill}" stroke="${stroke}" stroke-width="${sw}"/>`;
export const box = (x, y, w, h, r, fill, stroke = 'none', sw = 0) => `<rect x="${n(x)}" y="${n(y)}" width="${n(Math.max(0, w))}" height="${n(Math.max(0, h))}" rx="${n(r)}" fill="${fill}" stroke="${stroke}" stroke-width="${sw}"/>`;
export const line = (x1, y1, x2, y2, stroke, w) => `<line x1="${n(x1)}" y1="${n(y1)}" x2="${n(x2)}" y2="${n(y2)}" stroke="${stroke}" stroke-width="${n(w)}" stroke-linecap="round"/>`;
export const polar = (cx, cy, r, deg) => [cx + r * Math.sin(deg * Math.PI / 180), cy - r * Math.cos(deg * Math.PI / 180)];
export const g = (x, y, inner, { s = 1, op = 1, ox = 0, oy = 0, rot = 0 } = {}) => (op <= 0 ? '' :
  `<g transform="translate(${n(x)} ${n(y)})${s !== 1 || rot ? ` translate(${ox} ${oy}) rotate(${n(rot)}) scale(${s.toFixed(4)}) translate(${-ox} ${-oy})` : ''}"${op < 1 ? ` opacity="${op.toFixed(3)}"` : ''}>${inner}</g>`);
const litField = (pts, lit, dot, { on = T, off = U, head = R } = {}) => { lit = clamp(Math.round(lit), 0, pts.length);
  return field(pts.slice(lit), dot, off) + field(pts.slice(0, lit), dot, on) + (head && lit > 0 ? field([pts[lit - 1]], dot * 1.9, head) : ''); };
export const ring = (cx, cy, r, count, dot, lit, o) => litField(Array.from({ length: count }, (_, i) => polar(cx, cy, r, i * 360 / count)), lit, dot, o);
/** NotWin.Core DotTrack.Points: evenly round a rounded rectangle, clockwise from the top centre. */
export function trackPoints(count, w, h, r) {
  r = clamp(r, 0, Math.min(w, h) / 2); const arc = Math.PI * r / 2, a = w - 2 * r, b = h - 2 * r, L = 2 * a + 2 * b + 4 * arc;
  const c = (cx, cy, from, u) => { const t = from * Math.PI / 180 + u / r; return [cx + r * Math.sin(t), cy - r * Math.cos(t)]; };
  const parts = [[a / 2, (u) => [w / 2 + u, 0]], [arc, (u) => c(w - r, r, 0, u)], [b, (u) => [w, r + u]], [arc, (u) => c(w - r, h - r, 90, u)], [a, (u) => [w - r - u, h]], [arc, (u) => c(r, h - r, 180, u)], [b, (u) => [0, h - r - u]], [arc, (u) => c(r, r, 270, u)], [a / 2, (u) => [r + u, 0]]];
  return Array.from({ length: count }, (_, i) => { let s = i * L / count, k = 0; while (k < parts.length - 1 && s > parts[k][0] + 1e-6) s -= parts[k++][0]; return parts[k][1](s); });
}
export const trk = (x, y, w, h, r, count, dot, lit, o) => litField(trackPoints(count, w, h, r).map((p) => [p[0] + x, p[1] + y]), lit, dot, o);
export function play(cx, cy, r, playing, fill = T, ink = 'var(--cut)') { const s = r * .36, w = r * .17;
  return circle(cx, cy, r, fill) + (playing ? box(cx - s * .62 - w / 2, cy - s, w, 2 * s, w / 2, ink) + box(cx + s * .62 - w / 2, cy - s, w, 2 * s, w / 2, ink)
    : `<path d="M${n(cx - s * .75)} ${n(cy - s)}L${n(cx + s * 1.05)} ${n(cy)}L${n(cx - s * .75)} ${n(cy + s)}Z" fill="${ink}" stroke="${ink}" stroke-width="${n(r * .08)}" stroke-linejoin="round"/>`); }
const waveAt = (i) => Math.min(2, Math.round(Math.abs(Math.sin(i * .9) * .6 + Math.sin(i * .37 + 1) * .5) * 2));
/** DotBar with its wave. */
export function wave(x, y, w, count, dot, gap, lit, { on = T, off = U } = {}) { const p = (w - dot) / (count - 1), st = dot + gap, A = [], B = []; lit = Math.round(lit);
  for (let i = 0; i < count; i++) { const k0 = waveAt(i); for (let k = -k0; k <= k0; k++) if (!(i === lit - 1 && k === 0)) (i < lit ? A : B).push([x + dot / 2 + i * p, y + k * st]); }
  return field(B, dot, off) + field(A, dot, on) + (lit ? field([[x + dot / 2 + (lit - 1) * p, y]], dot * 2.1, R) : ''); }
/** The equaliser of a playing song (DotWave, 16 by 3), as a function of time. */
export function eq(xEnd, yMid, count, dot, gap, t, fill = T) { const p = dot + gap, x = xEnd - count * p + gap, A = [], B = [], C = [];
  for (let i = 0; i < count; i++) { const h = clamp(Math.round(1.5 + 1.5 * Math.sin(t * 7 + i * 1.1) * Math.sin(t * 3.1 + i * .7) + .6 * Math.sin(i * 2.3 + t * 11)), 1, 3);
    for (let k = 0; k < 3; k++) (k < h ? (i === count - 1 && k === 0 ? C : A) : B).push([x + i * p + dot / 2, yMid + (1 - k) * p]); }
  return field(B, dot, U) + field(A, dot, fill) + field(C, dot, R); }

/** An album cover that belongs to nobody: two discs on a dusk field. */
export const cover = (id, x, y, w, h, r) => `<defs><linearGradient id="${id}g" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#F0552B"/><stop offset=".55" stop-color="#A3123A"/><stop offset="1" stop-color="#23102E"/></linearGradient><clipPath id="${id}c"><rect x="${x}" y="${y}" width="${w}" height="${h}" rx="${r}"/></clipPath></defs><g clip-path="url(#${id}c)"><rect x="${x}" y="${y}" width="${w}" height="${h}" fill="url(#${id}g)"/><circle cx="${n(x + w * .66)}" cy="${n(y + h * .34)}" r="${n(w * .3)}" fill="#FFC46B"/><path d="M${x} ${n(y + h * .62)}C${n(x + w * .3)} ${n(y + h * .4)} ${n(x + w * .55)} ${n(y + h * .75)} ${n(x + w)} ${n(y + h * .48)}V${n(y + h)}H${x}Z" fill="#3A1030" opacity=".85"/><path d="M${x} ${n(y + h * .8)}C${n(x + w * .4)} ${n(y + h * .62)} ${n(x + w * .6)} ${n(y + h * .92)} ${n(x + w)} ${n(y + h * .7)}V${n(y + h)}H${x}Z" fill="#180A1C"/></g>`;
const scrim = (id, x, y, w, h, y0, r) => `<defs><linearGradient id="${id}s" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#000" stop-opacity="0"/><stop offset="1" stop-color="#000" stop-opacity=".82"/></linearGradient><clipPath id="${id}sc"><rect x="${x}" y="${y}" width="${w}" height="${h}" rx="${r}"/></clipPath></defs><rect clip-path="url(#${id}sc)" x="${x}" y="${y0}" width="${w}" height="${y + h - y0}" fill="url(#${id}s)"/>`;
const mmss = (s) => `${Math.floor(s / 60)}:${String(Math.floor(s % 60)).padStart(2, '0')}`;

// ---- the notch: Notch/PillFaces.cs, NotchWindow.xaml
export const PILL = { rest: [196, 34, 20], music: [340, 34, 20], timer: [270, 34, 20], power: [300, 34, 20], note: [420, 64, 30], open: [770, 232, 34] };
export const pillFace = {
  rest: ({ time = '10:09', batt = 82 } = {}) => { const cy = 17, h = 7 * 2.45 - .65; let a = [], b = []; const lit = Math.round(batt / 10);
    for (let i = 0; i < 10; i++) (i < lit ? a : b).push([182 - 26 - (4 - Math.floor(i / 2)) * 5 - 4, cy - 2.5 + (i % 2) * 5]);
    return dots(time, 16, cy - h / 2, 1.8, .65) + field(b, 3.2, U) + field(a, 3.2, T) + text(String(batt), 182, 21.3, 12, { mono: true, at: 'end' }); },
  music: ({ t = 0, prog = .4, title = 'Slow Signal', artist = 'Halden Row' } = {}) => cover('pm', 7.5, 7.5, 19, 19, 9.5) + ring(17, 17, 12.8, 24, 1.6, prog * 24) +
    `<text x="38" y="21.3" font-size="12.5" font-family="Geist" font-weight="500" fill="${T}">${title}<tspan fill="${D}" font-weight="400" dx="7">${artist}</tspan></text>` + eq(324, 17, 16, 2.4, 1.5, t),
  timer: ({ left = 598, total = 600, name = 'Timer' } = {}) => trk(3.5, 3.5, 263, 27, 13.5, 96, 1.8, 96 * left / total) + label(name, 22, 20.6, { size: 10 }) + dots(mmss(left).padStart(5, '0'), 248, 17 - 6.95, 1.6, .45, { at: 'end' }),
  power: ({ p = .6, batt = 64 } = {}) => { const A = [], B = []; for (let i = 0; i < 60; i++) (i < p * 60 ? A : B).push([114 + Math.floor(i / 3) * 5.4, 11.6 + (i % 3) * 5.4]);
    return icon('bolt', 12, 8.5, 17, 'var(--green)', 'var(--green)') + text('Charging', 36, 21.3, 12.5, { w: 500 }) + field(B, 3.4, U) + field(A, 3.4, 'var(--green)') + dots(`${Math.round(batt)}%`, 284, 10, 1.6, .5, { at: 'end' }); },
  note: ({ app = 'Messages', body = 'Your ride is two minutes away' } = {}) => box(12, 12, 40, 40, 12, 'var(--disc)') + icon('chat', 21, 21, 22) + circle(50, 14, 4, R) + label(app, 66, 27) + label('now', 402, 27, { at: 'end' }) + text(body, 66, 46, 14, { w: 500 }),
};
const tileBase = (inner) => box(.5, .5, 177, 177, 22, 'var(--tile)', 'var(--tile-edge)', 1) + inner;
export const tile = {
  timer: ({ left = 598, total = 600, running = true } = {}) => tileBase(trk(10, 10, 158, 158, 16, 76, 2.9, 76 * left / total) + label('Timer', 89, 44, { at: 'mid' }) + dots(mmss(left).padStart(5, '0'), 89, 57, 3.8, 1.3, { at: 'mid' }) +
    circle(46, 127, 14, 'var(--disc)') + line(41, 127, 51, 127, T, 1.6) + circle(132, 127, 14, 'var(--disc)') + line(127, 127, 137, 127, T, 1.6) + line(132, 122, 132, 132, T, 1.6) + play(89, 127, 17, running)),
  media: ({ pos = 74, len = 214, id = 'tm', playing = true } = {}) => cover(id, 0, 0, 178, 178, 22) + scrim(id, 0, 0, 178, 178, 42, 22) + text('Slow Signal', 14, 102, 17, { w: 500, fill: '#fff' }) + text('Halden Row', 14, 116, 11, { fill: '#D0D0D0' }) +
    wave(14, 131, 150, 33, 2.1, 1.3, 33 * pos / len, { on: '#fff', off: 'rgb(255 255 255 / .35)' }) + text(mmss(pos), 14, 164, 10, { mono: true, fill: '#D0D0D0' }) + text(mmss(len), 164, 164, 10, { mono: true, fill: '#D0D0D0', at: 'end' }) +
    icon('prev', 53, 151, 15, '#fff') + play(89, 159, 12.5, playing, '#fff', '#111') + icon('next', 111, 151, 15, '#fff'),
  clip: () => tileBase(text('Clipboard', 14, 29, 15, { w: 500 }) + dots('3', 164, 15, 2.2, .8, { at: 'end' }) + [['Aa', 'Gate B22, 18:40'], ['#', '#F0552B'], ['l_link', 'github.com/imsky1812']].map(([k, s], i) => { const y = 43 + 43 * i;
    return field(Array.from({ length: 26 }, (_, j) => [14.9 + j * 6, y]), 1.8, U) + box(14, y + 9, 26, 26, 7, k === '#' ? '#F0552B' : 'var(--disc)') + (k === 'Aa' ? text('Aa', 27, y + 26.5, 12, { at: 'mid', w: 500 }) : k === '#' ? '' : icon(k, 19.5, y + 14.5, 15)) + text(s.length > 15 ? s.slice(0, 14) + '…' : s, 49, y + 26, 12.5, { w: 500 }); }).join('')),
  notes: ({ done = 1 } = {}) => tileBase(text('Notes', 14, 29, 15, { w: 500 }) + dots(String(4 - Math.floor(done)), 164, 15, 2.2, .8, { at: 'end', fill: R }) + ['Water the plants', 'Call Mira back', 'Book the train', 'Send the poster'].map((s, i) => { const y = 63.3 + 32 * i, k = 12.5 / 15, m = y - 5 * k, d = i < done;
    return (i ? field(Array.from({ length: 26 }, (_, j) => [14.8 + j * 6, y - 19.8]), 1.6, U) : '') + (d ? circle(14 + 7 * k, m, 7 * k, U) + line(14 + 4 * k, m, 14 + 6.4 * k, m + 2.6 * k, T, 1.4) + line(14 + 6.4 * k, m + 2.6 * k, 14 + 10.4 * k, m - 2.4 * k, T, 1.4) : circle(14 + 7 * k, m, 7 * k, 'none', D, 1.4)) +
      text(s, 34, y, 12.5, { w: 500, fill: d ? D : T, extra: d ? 'text-decoration="line-through"' : '' }); }).join('')),
};
/** The opened notch: page one of DashboardLayout.Default. `pop(i)` is each tile's 0..1 arrival. */
export const dashboard = ({ pop = () => 1, foot = 1, left, pos, done } = {}) => [tile.timer({ left }), tile.media({ pos }), tile.clip(), tile.notes({ done })].map((s, i) => { const p = pop(i); return g(14 + 188 * i, 14 + 8 * (1 - p), s, { s: lerp(.94, 1, p), op: clamp(p * 1.6), ox: 89, oy: 89 }); }).join('') +
  g(0, 0, icon('pencil', 18, 205, 12, D) + text('EDIT', 35, 215, 11, { mono: true, fill: D }) + icon('up', 80, 205, 12, D) + text('HIDE', 97, 215, 11, { mono: true, fill: D }) + circle(738, 211, 3.5, R) + circle(751, 211, 2.5, U), { op: foot });

// ---- desktop widgets: Widgets/*.cs
export const wcard = (w, h, r, inner, fill = 'var(--w)', edge = 'var(--w-edge)') => box(.75, .75, w - 1.5, h - 1.5, r, fill, edge, 1.5) + inner;
const uo = { off: 'var(--w-unlit)' };
export const widget = {
  /** 284 round. Hands take fractional h, m, s so the second hand can sweep. */
  analog: ({ h = 10, m = 9, s = 0, date = 24, hands = 1, sec = 1, marks = 1 } = {}) => { const c = 142, r = 142, ink = '#101010', P = [];
    for (let i = 0; i < 60; i++) if (i % 5 && i / 60 < marks) P.push(polar(c, c, r * .87, i * 6));
    let o = circle(c, c, r, '#E8E8E8') + field(P, 2.6, 'rgb(16 16 16 / .4)');
    for (let i = 0; i < 12; i++) if (i / 12 < marks) { const M = i % 3 === 0, a = polar(c, c, r * .9, i * 30), b = polar(c, c, r * (M ? .74 : .82), i * 30); o += line(...a, ...b, ink, r * (M ? .042 : .024)); }
    o += box(c + 46, c - 12, 36, 24, 12, 'rgb(16 16 16 / .1)') + text(date, c + 64, c + 5, 14, { mono: true, at: 'mid', fill: ink });
    const hand = (len, w, a, col, tail = 0) => line(...polar(c, c, -tail * len, a), ...polar(c, c, len, a), col, w), H = clamp(hands, .001);
    o += hand(r * .48 * H, r * .095, (h % 12 + m / 60) * 30, ink) + hand(r * .7 * H, r * .07, (m + s / 60) * 6, ink) + (sec > 0 ? hand(r * .78 * sec, 2.27, s * 6, R, .16) : '') + circle(c, c, r * .055, R);
    return o; },
  sun: ({ day = .55, height = 41 } = {}) => { const c = 142; const P = Array.from({ length: 72 }, (_, i) => polar(c, c, 124, i * 5)), lit = P.filter((_, i) => i >= 20 && i <= 52), rest = P.filter((_, i) => i < 20 || i > 52), [sx, sy] = polar(c, c, 124, lerp(100, 260, day));
    return circle(c, c, 141.2, 'var(--w)', 'var(--w-edge)', 1.5) + field(rest, 3.6, 'var(--w-unlit)') + field(lit, 3.6, T) + label('N', c, 46, { at: 'mid', fill: 'var(--redtext)', size: 13 }) + label('E', c + 98, 147, { at: 'mid', size: 13 }) + label('W', c - 98, 147, { at: 'mid', size: 13 }) +
      circle(sx, sy, 11, 'var(--popup)') + circle(sx, sy, 7.5, R) + dots(`${Math.round(height)}°`, 146, 92, 6.4, 2.1, { at: 'mid' }) + label('Sun height', c, 172, { at: 'mid' }) + text('07:12   17:04', c, 199, 12, { mono: true, at: 'mid', fill: D }); },
  stacked: ({ h = '10', m = '09' } = {}) => wcard(136, 284, 26, dots(h, 68, 46, 7.6, 2.4, { at: 'mid' }) + circle(58, 142, 5, R) + circle(78, 142, 5, R) + dots(m, 68, 170, 7.6, 2.4, { at: 'mid' })),
  /** 1×1, k 0 off .. 1 on */
  toggle: ({ ic = 'wifi', on = 1 } = {}) => (on ? circle(68, 68, 68, R) : circle(68, 68, 67.2, 'var(--w)', 'var(--w-edge)', 1.5) + ring(68, 68, 57, 48, 2.4, 0, uo)) + icon(ic, 47, 47, 42, on ? '#fff' : T),
  /** 2×1 pill, x of the knob slides */
  pill: ({ ic = 'l_moon', name = 'Dark mode', k = 1, on = k > .5, press = 0, words = 1 } = {}) => { const x = lerp(68, 216, k), rr = 57 - 2.5 * press, st = 1 + .12 * press; const tx = on ? 38 : 144;
    return box(.75, .75, 282.5, 134.5, 67.25, 'var(--w)', 'var(--w-edge)', 1.5) + `<ellipse cx="${n(x)}" cy="68" rx="${n(rr * st)}" ry="${n(rr)}" fill="${on ? R : 'var(--hover)'}"/>` + icon(ic, x - 19, 49, 38, on ? '#fff' : T) + g(0, 0, text(name, tx, 66, 19, { w: 500 }) + label(on ? 'On' : 'Off', tx, 87, { size: 12, fill: on ? 'var(--redtext)' : D }), { op: words * clamp(Math.abs(k - .5) * 6 - .6) }); },
  meters: ({ cpu = 23, ram = 48, disk = 61 } = {}) => wcard(284, 136, 26, [['CPU', cpu, 20], ['RAM', ram, 107], ['Disk', disk, 193]].map(([l, v, x]) => label(l, x, 33) + dots(String(Math.round(v)).padStart(2, '0'), x, 50, 3.2, 1.1) + litField(Array.from({ length: 8 }, (_, i) => [x + 2.9 + i * 9.2, 106]), v / 100 * 8, 5.8, uo)).join('')),
  weather1: ({ temp = 18, glyph = 'c' } = {}) => wcard(136, 136, 26, dots(glyph, 68, 20, 4.4, 1.5, { at: 'mid' }) + dots(`${temp}°`, 70, 76, 5, 1.7, { at: 'mid' })),
  /** 2×2; `rain` lights the drops, `days` grows the range columns */
  weather: ({ temp = 14, glyph = 'r', days = 1, city = 'Lisbon', dn = ['Thu', 'Fri', 'Sat', 'Sun', 'Mon'] } = {}) => { const hi = [19, 17, 14, 16, 21], lo = [11, 10, 8, 9, 12];
    return wcard(284, 284, 26, text(city, 20, 37, 17, { w: 500 }) + label('Rain by 16:00', 20, 53, { size: 10 }) + dots(`${temp}°`, 20, 66, 8.4, 2.6) + dots(glyph, 264, 72, 5, 1.8, { at: 'end' }) + dn.map((d, i) => { const x = 40 + 51 * i, A = [], B = [], a = Math.round((22 - hi[i]) / 16 * 7), b = Math.round((22 - lo[i]) / 16 * 7);
      for (let k = 0; k < 8; k++) (k >= a && k <= lerp(a - 1, b, clamp(days * 1.6 - i * .15)) ? A : B).push([x, 189 + k * 7]);
      return label(d, x, 172, { at: 'mid', fill: i ? D : T }) + field(B, 3.8, 'var(--w-unlit)') + field(A, 3.8, T) + (i ? '' : field([[x, 189 + 3 * 7]], 6.8, R)) + text(hi[i], x, 262, 12, { mono: true, at: 'mid' }); }).join('')); },
  media: ({ pos = 74, len = 214, id = 'wm', playing = true } = {}) => cover(id, 0, 0, 284, 284, 26) + scrim(id, 0, 0, 284, 284, 96, 26) + text('Slow Signal', 20, 176, 25, { w: 500, fill: '#fff' }) + text('Halden Row', 20, 197, 14, { fill: '#D0D0D0' }) + wave(20, 220, 244, 43, 3, 2, 43 * pos / len, { on: '#fff', off: 'rgb(255 255 255 / .35)' }) +
    text(mmss(pos), 20, 264, 11, { mono: true, fill: '#D0D0D0' }) + text(mmss(len), 264, 264, 11, { mono: true, at: 'end', fill: '#D0D0D0' }) + icon('prev', 84, 243, 20, '#fff') + play(142, 253, 20, playing, '#fff', '#111') + icon('next', 180, 243, 20, '#fff'),
  world: ({ city = 'Tokyo', time = '19:09', diff = '+9 H', at = 38 } = {}) => circle(68, 68, 67.2, 'var(--w)', 'var(--w-edge)', 1.5) + ring(68, 68, 57, 48, 2.4, 0, uo) + field([polar(68, 68, 57, at * 7.5)], 6.2, R) + label(city, 68, 50, { at: 'mid' }) + dots(time, 68, 59, 2.5, 1, { at: 'mid' }) + label(diff, 68, 97, { at: 'mid', size: 10 }),
  stopwatch: ({ s = 34.2, running = true } = {}) => wcard(284, 136, 26, trk(11, 11, 262, 114, 57, 60, 3.4, 60 * (s % 60) / 60, uo)+ dots(`${mmss(s).padStart(5, '0')}`, 40, 57, 4.2, 1.5) + play(224, 68, 24, running)),
};

// ---- the dock: Dock/DockWindow.xaml
export const APPS = ['', '.Notepad', '.Calculator', '.Photos', '.Tasks'];
export const appIcon = (i, x, y, s) => `<image href="img/ico-notwin${APPS[i]}.png" x="${n(x)}" y="${n(y)}" width="${s}" height="${s}"/>`;
const startDots = (cx, cy, k = 1) => { const A = []; for (let r = 0; r < 3; r++) for (let c = 0; c < 3; c++) if (r * c < 4) A.push([cx + (c - 1) * 6 * k, cy + (r - 1) * 6 * k]); return field(A, 4 * k, T) + field([[cx + 6 * k, cy + 6 * k]], 4 * k, R); };
export const DOCK_W = (count) => 16 + 40 + 40 + 11 + 40 * count + 11 + 150;
export const dockSlot = (i) => 8 + 40 + 40 + 11 + 40 * i + 20; // centre x of app i
/** `slot(i)` gives an app's { op, s, y }; focus and hover are app indexes. */
export function dock({ apps = [0, 1, 2, 3, 4], focus = 1, running = [1, 2], hover = -1, start = 0, time = '10:09', day = 'Thu 24', width, slot = () => ({}), tray = 1, bg = 1, badge = -1 } = {}) {
  const w = width ?? DOCK_W(apps.length), x0 = 8; let o = bg ? box(.5, .5, w - 1, 47, 23.5, 'var(--dock)', 'var(--line)', 1) : '';
  o += (start ? box(x0 + 2, 6, 36, 36, 12, `var(--active)`) : '') + startDots(x0 + 20, 24) + g(x0 + 40 + 10.5, 14.5, `<path transform="scale(.7917)" d="M18,11 A7,7 0 1 1 4,11 A7,7 0 1 1 18,11 M20,20 L16,16" fill="none" stroke="${T}" stroke-width="1.9" stroke-linecap="round"/>`) + box(x0 + 85, 13, 1, 22, 0, 'var(--line)');
  apps.forEach((a, i) => { const s = slot(i), cx = x0 + 111 - 20 + 40 * i; if (s.op === 0) return;
    o += g(cx + 2, 6 + (s.y ?? 0), (focus === i ? box(0, 0, 36, 36, 12, 'var(--active)') : hover === i ? box(0, 0, 36, 36, 12, 'var(--hover)') : '') + appIcon(a, 7, 6.5, 22) + (running.includes(i) || focus === i ? circle(18, 33, 2, focus === i ? R : 'var(--run)') : '') + (badge === i ? box(22, 1, 15, 15, 7.5, R) + text('2', 29.5, 12, 10, { mono: true, w: 500, at: 'mid', fill: '#fff' }) : ''), { s: s.s ?? 1, op: s.op ?? 1, ox: 18, oy: 18 }); });
  const X = w - 8 - 150, gi = (d, x, sw = 1.6) => `<g transform="translate(${n(X + x)} 16) scale(.6667)"><path d="${d}" fill="none" stroke="${T}" stroke-width="${sw / .8}" stroke-linecap="round" stroke-linejoin="round"/></g>`;
  o += g(0, 0, box(X - 6, 13, 1, 22, 0, 'var(--line)') + gi('M6,15 L12,9 L18,15', 2) + gi('M2,9 A15,15 0 0 1 22,9 M5,12.5 A10,10 0 0 1 19,12.5 M8.5,16 A5,5 0 0 1 15.5,16 M12,19 L12,19.01', 25) + gi('M4,9 H8 L13,5 V19 L8,15 H4 Z M16,9 A4,4 0 0 1 16,15 M18.5,6.5 A8,8 0 0 1 18.5,17.5', 49) +
    box(X + 73.5, 19.5, 14, 9, 2.5, 'none', T, 1.1) + box(X + 75.5, 21.5, 8, 5, 1, T) + box(X + 88.6, 22.3, 1.4, 3.4, .7, T) + text(time, X + 144, 21.5, 12, { mono: true, w: 500, at: 'end' }) + text(day, X + 144, 34.5, 10.5, { mono: true, at: 'end', fill: D }), { op: tray });
  return o;
}

// ---- windows: NotWin.Apps (Notepad and Calculator), and the live preview card (Dock/WindowPreviewCard.cs)
export const windowFrame = (w, h, title, inner) => box(.5, .5, w - 1, h - 1, 9, 'var(--win)', 'var(--line)', 1) + text(title, 22, 33, 14, { w: 500 }) + circle(w - 27, 27, 7, R) + icon('l_max', w - 68, 20, 14, D) + icon('l_min', w - 102, 19.5, 15, D) + inner;
export const notepad = ({ w = 760, h = 475, lines = ['Packing list', 'Passport, chargers, the small umbrella', 'Print the tickets before Friday'], caret = true, typed = 1e9, title = 'Trip.txt' } = {}) => { let left = typed; const y0 = 122; let last = [0, 0, 15];
  const row = lines.reduce((r, l, i) => { const at = lines.slice(0, i).reduce((a, x) => a + x.length, 0); return typed > at ? i : r; }, 0), bar = (svg, i) => (caret && i === row ? svg.replace('</text>', `<tspan fill="${R}" dx="1">|</tspan></text>`) : svg);
  const out = lines.map((l, i) => { const s = l.slice(0, Math.max(0, left)); left -= l.length; const big = i === 0; if (s.length || !i) last = [s, i, big]; return bar(big ? text(s, 58, y0, 40, { serif: true }) : text(s, 58, y0 + 16 + 34 * i, 17, { fill: 'var(--soft)' }), i); }).join('');
  return windowFrame(w, h, title, box(8, 54, w - 16, h - 62, 14, 'var(--sheet)') + out + ''); };
export const calculator = ({ w = 336, h = 475, show = '1240', asked = '31 × 40' } = {}) => windowFrame(w, h, 'Calculator', box(12, 58, w - 24, 112, 22, 'var(--wcard)') + text(asked, w - 34, 96, 13, { mono: true, fill: D, at: 'end' }) + dots(show, w - 34, 112, 5.2, 1.7, { at: 'end' }) +
  'C ± % ÷ 7 8 9 × 4 5 6 − 1 2 3 + 0 . ‹ ='.split(' ').map((k, i) => { const x = 12 + (i % 4) * 79, y = 180 + Math.floor(i / 4) * 57.5, op = '÷×−+'.includes(k), eqk = k === '='; return box(x, y, 73, 51, 18, eqk ? R : op ? 'var(--shtile)' : 'var(--wcard)') + text(k, x + 36.5, y + 32, 19, { at: 'mid', w: 500, fill: eqk ? '#fff' : 'CD±%'.includes(k) ? D : T }); }).join(''));
/** items: [{title, inner (svg string), w, h}] */
export function previewCard(items) { const W = 24 + items.length * 220 + (items.length - 1) * 12, H = 196;
  return { W, H, svg: box(.75, .75, W - 1.5, H - 1.5, 20, 'var(--glass)', 'var(--line)', 1.5) + items.map((it, i) => { const x = 12 + 232 * i, k = Math.max(220 / it.w, 140 / it.h); return g(x, 12, `<defs><clipPath id="pv${i}"><rect width="220" height="140" rx="10"/></clipPath></defs><g clip-path="url(#pv${i})"><rect width="220" height="140" fill="var(--shtile)"/><g transform="translate(${n((220 - it.w * k) / 2)} 0) scale(${k.toFixed(4)})">${it.inner}</g></g>` + text(it.title, 2, 162, 12) + circle(210, 158, 10, R) + icon('l_x', 204, 152, 12, '#fff')); }).join('') }; }
