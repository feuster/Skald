// Playwright-Live-Treiber fuer Skald-Web: Browser bleibt offen, Befehle kommen zeilenweise aus <outdir>\q.txt.
//   node pw-live.js <game> <outdir> [port=5050] [waitMs=1500]
// Token wie pw-web.js: Text = /gfx-cmd, <e> leere Zeile, <k:Enter>, <c:x,y>, <state>; <quit> beendet.
// Zeilen koennen mit ';;' mehrere Befehle enthalten. Screenshot je Schritt: <outdir>\s<N>.png, Log auf stdout.
const path = require('path'), fs = require('fs');
const { chromium } = require(path.join(process.env.APPDATA, 'npm/node_modules/@playwright/cli/node_modules/playwright'));
(async () => {
  const [game, out, port = '5050', wait = '1500'] = process.argv.slice(2);
  fs.mkdirSync(out, { recursive: true });
  const q = path.join(out, 'q.txt'); if (!fs.existsSync(q)) fs.writeFileSync(q, '');
  const b = await chromium.launch();
  const p = await b.newPage({ viewport: { width: 1812, height: 1208 } });
  p.on('pageerror', e => console.log('pageerror:', e.message));
  await p.goto(`http://localhost:${port}/play?game=${game}&shot=1`);
  await p.waitForTimeout(3000);
  await p.screenshot({ path: path.join(out, 's0.png') });
  let done = 0, n = 0;
  for (;;) {
    const lines = fs.readFileSync(q, 'utf8').split(/\r?\n/).filter(x => x !== '');
    if (done >= lines.length) { await new Promise(r => setTimeout(r, 300)); continue; }
    for (const c of lines[done++].split(';;')) {
      if (c === '<quit>') { await b.close(); return; }
      n++;
      if (c === '<state>') { console.log(JSON.stringify(await p.evaluate(() => ({ inputEnabled, charMode, gfxReq: gfxReq && gfxReq.mode })))); continue; }
      if (c.startsWith('<c:')) { const [x, y] = c.slice(3, -1).split(',').map(Number); await p.mouse.click(x, y); }
      else if (c.startsWith('<k:')) await p.keyboard.press(c.slice(3, -1));
      else await p.evaluate(async c => { await fetch('/gfx-cmd', { method: 'POST', body: c === '<e>' ? '' : c }); }, c);
      await p.waitForTimeout(+wait);
      await p.screenshot({ path: path.join(out, `s${n}.png`) });
      console.log(`s${n}: ${c}`);
    }
  }
})();
