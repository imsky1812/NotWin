# NotWin website (design approved 2026-12-28)

**Why:** people who have never heard of NotWin should find it on Google, understand it, and get it installed.

## Approaches considered
- **Plain static pages in this repo, on GitHub Pages (chosen):** free, no second service, nothing to build. Longer address.
- `notwin.vercel.app`: shorter, but one more service to look after.
- An own domain: best in the long run, costs money, and can be put in front of GitHub Pages later.

## Pages (`site/`)
1. **Home:** the page is a NotWin desktop. The menu is a working notch; the first screen is a wall of live widgets
   round the headline and the download; the five films, each with something to try; what replaces Windows' own parts;
   install; Google Calendar; what goes online; questions; download.
2. **Setup guide** (`setup.html`): four steps from the download to the dock, where everything is, updates and fixes.
3. **Google Calendar guide** (`calendar.html`): five steps through Google's Personal mode, the older way, and fixes.

## Rules
- Look and timing come from `src/NotWin/Theme` (Tokens.xaml, ShellTheme.cs): Geist, Geist Mono and Instrument Serif;
  black, white and one red, which means "on"; 170 ms in, 110 ms out, cubic-bezier(.2,.8,.2,1).
- The widgets are the ones the films use (`promo/kit-src`), as SVG. What they show is the visitor's own time and date,
  or a plain sample; nothing is presented as the visitor's weather or files.
- Films are silent until asked, play only while on screen, and never start by themselves with reduced motion.
- All words are in the HTML, so search engines and visitors without JavaScript get everything.
- No trackers, no cookies, no outside requests. The chosen theme is kept in the browser.
- "Nothing-style", never "by Nothing", with the independence note in the footer. No invented ratings or numbers.
- `.github/workflows/site.yml` publishes `site/` on every push to main that changes it. A new page also goes in
  `site/sitemap.xml`.
