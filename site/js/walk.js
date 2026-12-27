// The guides' steps, and the notch that says which one you are at.
import * as K from './faces.js';
import { $, calm, states, paintNotch } from './shell.js';
const { text, label, trk, clamp } = K;
export const go = (e, block = 'center') => e.scrollIntoView({ behavior: calm.matches ? 'auto' : 'smooth', block });

// ---- the notch follows you through the steps
const walk = $('#walk');
export const steps = [...walk.children];
let at = 0, share = 0, asked = false;
states.push({ on: () => at > 0, key: () => String(at), face: () => [270, 34, 17, trk(3.5, 3.5, 263, 27, 13.5, 96, 1.8, 96 * share) + label(`Step ${at} of ${steps.length}`, 22, 20.6, { size: 10 }) + text(steps[at - 1].dataset.step, 248, 21.3, 12.5, { w: 500, at: 'end' })] });
export function where() { asked = false; const mid = innerHeight * .55, r = walk.getBoundingClientRect(), was = at; share = clamp((mid - r.top) / r.height); at = r.top < mid && r.bottom > mid ? steps.filter((s) => s.getBoundingClientRect().top < mid).length : 0; if (at || was) paintNotch(); }
addEventListener('scroll', () => { if (!asked) { asked = true; requestAnimationFrame(where); } }, { passive: true });
