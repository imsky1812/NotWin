// The Google Calendar guide: the windows to try and the steps you ticked off. All the words are in the HTML; nothing here talks to Google.
import { $, $$, svg, draw, say, themed, begin } from './shell.js';
import { calendar, agenda } from './days.js';
import { go, steps, where } from './walk.js';
const after = (ms) => new Promise((r) => setTimeout(r, ms));

// ---- ticks, kept in this browser so that you can come back
const KEY = 'notwin-calendar-steps', ticks = steps.map((s) => $('.tick', s)); let done = [];
try { const saved = JSON.parse(localStorage.getItem(KEY)); if (Array.isArray(saved)) done = saved.filter((i) => Number.isInteger(i) && ticks[i]); } catch { /* private window, or not ours */ }
const show = () => ticks.forEach((t, i) => { const on = done.includes(i); t.setAttribute('aria-pressed', on); $('span', t).textContent = on ? 'Done' : 'Mark as done'; });
ticks.forEach((t, i) => t.addEventListener('click', () => { const on = !done.includes(i); done = on ? [...done, i] : done.filter((k) => k !== i); show(); try { localStorage.setItem(KEY, JSON.stringify(done)); } catch { /* private window */ }
  if (on) { say('l_check', done.length === steps.length ? 'All done' : 'Done', `${done.length} of ${steps.length}`, true); if (steps[i + 1] && !done.includes(i + 1)) go(steps[i + 1]); } }));
show();

// ---- 1: the kind of app, the terms, Continue
const picks = $$('.picks button'), agree = $('#agree'), make = $('#makeGo'), ready = () => { make.disabled = !(picks.some((b) => b.dataset.right != null && b.ariaPressed === 'true') && agree.ariaChecked === 'true'); };
picks.forEach((b) => { b.setAttribute('aria-pressed', 'false'); b.addEventListener('click', () => { picks.forEach((o) => o.setAttribute('aria-pressed', o === b)); ready(); }); });
agree.addEventListener('click', () => { agree.setAttribute('aria-checked', agree.ariaChecked !== 'true'); ready(); }); make.addEventListener('click', () => go($('#codes')));

// ---- 2: what goes where. Only the drawing is filled in; the clipboard is left alone
$$('[data-to]').forEach((b) => b.addEventListener('click', async () => { $('#' + b.dataset.to).classList.add('on'); b.textContent = 'Copied'; await after(1600); b.textContent = 'Copy'; }));

// ---- 3 and 4
const api = $('#apiGo'); api.addEventListener('click', () => { api.disabled = true; api.textContent = 'Enabled'; $('#apiSays').textContent = 'On for personal-mode-app'; });
const connect = $('#connectGo'), says = $('#connectSays'); // the words of GoogleCalendarService.cs
connect.addEventListener('click', async () => { if (connect.textContent === 'Disconnect') { connect.textContent = 'Connect'; says.classList.remove('lit'); says.textContent = 'READY WHEN YOU ARE'; return; }
  connect.disabled = true; says.textContent = 'FINISH SIGNING IN IN YOUR BROWSER…'; await after(2200); says.textContent = 'CONNECTED'; says.classList.add('lit'); await after(900); says.textContent = 'CONNECTED · 3 CALENDARS'; connect.textContent = 'Disconnect'; connect.disabled = false; });

// ---- 5: the widgets
const art = [svg(284, 284), svg(136, 284)]; $('#cal').append(...art);
themed.add(() => { draw(art[0], calendar(new Date())); draw(art[1], agenda()); });

begin(); where();
