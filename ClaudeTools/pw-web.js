// Playwright-Treiber fuer Skald-Web (V6-Canvas). Aufruf:
//   node pw-web.js <game> <outdir> "cmd1;;cmd2;;..." [port=5050] [waitMs=1500]
// Leerer Befehl = " " (Taste). Screenshot je Schritt: <outdir>/s0.png (Start), s1.png ...
// Server muss laufen (Skald.exe --web --port <port>).
const path = require('path');
const root = path.join(process.env.APPDATA, 'npm/node_modules/@playwright/cli/node_modules/playwright');
const { chromium } = require(root);
(async () => {
  const [game, out, cmds = '', port = '5050', wait = '1500'] = process.argv.slice(2);
  require('fs').mkdirSync(out, { recursive: true });
  const b = await chromium.launch();
  const p = await b.newPage({ viewport: { width: 1812, height: 1208 } });
  p.on('console', m => { if (m.type() === 'error') console.log('console.error:', m.text()); });
  p.on('pageerror', e => console.log('pageerror:', e.message));
  await p.goto(`http://localhost:${port}/play?game=${game}&shot=1`);
  await p.waitForTimeout(3000);
  await p.screenshot({ path: path.join(out, 's0.png') });
  let i = 0;
  for (const c of cmds.split(';;').filter(x => x !== undefined && cmds !== '')) {
    i++;
    if (c === '<state>') { console.log(JSON.stringify(await p.evaluate(() => ({ inputEnabled, charMode, gfxReq: gfxReq && gfxReq.mode })))); continue; }
    if (c.startsWith('<c:')) { const [x, y] = c.slice(3, -1).split(',').map(Number); await p.mouse.click(x, y); await p.waitForTimeout(+wait); await p.screenshot({ path: path.join(out, `s${i}.png`) }); console.log(`s${i}: click `+c); continue; }
    if (c.startsWith('<k:')) { await p.keyboard.press(c.slice(3, -1)); await p.waitForTimeout(+wait); await p.screenshot({ path: path.join(out, `s${i}.png`) }); console.log(`s${i}: key ${c}`); continue; }
    await p.evaluate(async ([c, port]) => {
      await fetch('/gfx-cmd', { method: 'POST', body: c === '<e>' ? '' : (c === '' ? ' ' : c) });
    }, [c, port]);
    await p.waitForTimeout(+wait);
    await p.screenshot({ path: path.join(out, `s${i}.png`) });
    console.log(`s${i}: ${JSON.stringify(c)}`);
  }
  await b.close();
})();




