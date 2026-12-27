// The month and the coming meetings, in the hand of Widgets/CalendarWidget.cs and AgendaWidget.cs.
import * as K from './faces.js';
import { clock } from './shell.js';
const { text, label, dots, field, circle, wcard } = K;

export const calendar = (d) => { const y = d.getFullYear(), m = d.getMonth(), first = (new Date(y, m, 1).getDay() + 6) % 7, days = new Date(y, m + 1, 0).getDate(), today = d.getDate(); let o = text(d.toLocaleDateString('en', { month: 'long' }), 20, 46, 34, { serif: true }) + text(y, 264, 44, 12, { mono: true, at: 'end', fill: 'var(--dim)' });
  [...'MTWTFSS'].forEach((c, i) => { o += text(c, 32 + i * 36.6, 76, 11, { mono: true, at: 'mid', fill: 'var(--dim)' }); });
  const six = first + days > 35, step = six ? 29.5 : 35; for (let i = 1; i <= days; i++) { const k = first + i - 1, x = 32 + (k % 7) * 36.6, Y = 104 + Math.floor(k / 7) * step, now = i === today; o += (now ? circle(x, Y - 4.5, 13, 'var(--red)') : '') + text(i, x, Y, 13, { at: 'mid', w: now ? 500 : 400, fill: now ? '#fff' : 'var(--text)' }) + ([2, 5, 0].includes((i * 3 + m) % 7) && !now ? circle(x, Y + 7, 1.7, 'var(--dim)') : ''); }
  return wcard(284, 284, 26, o); };
export const upNext = (d) => { const a = new Date(d.getTime() + 25 * 6e4), b = new Date(a.getTime() + 30 * 6e4); return wcard(284, 136, 26, dots('25', 22, 28, 5.4, 1.8) + label('min', 104, 72, { size: 12 }) + text('Design review', 22, 101, 17, { w: 500 }) + text(`${clock(a)} to ${clock(b)}`, 22, 119, 11.5, { mono: true, fill: 'var(--dim)' }) + circle(258, 28, 5, 'var(--red)')); };
export const agenda = (d) => { const rows = [['25', 'min', 'Design', 'review'], ['3', 'h', 'Train to', 'the coast']]; return wcard(136, 284, 26, rows.map(([n, u, a, b], i) => { const y = i * 142; return dots(n, 18, y + 24, 5, 1.6, { fill: i ? 'var(--dim)' : 'var(--text)' }) + label(u, 18 + K.dotsWidth(n, 5, 1.6) + 8, y + 68, { size: 11 }) + text(a, 18, y + 95, 15, { w: 500 }) + text(b, 18, y + 113, 15, { w: 500 }); }).join('') + field(Array.from({ length: 17 }, (_, j) => [19 + j * 6.1, 142]), 1.8, 'var(--w-unlit)') + circle(115, 27, 4, 'var(--red)')); };
