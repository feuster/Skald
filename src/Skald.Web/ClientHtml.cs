namespace Skald.Web;

public static class ClientHtml
{
    public static readonly string Page = """
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="UTF-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Skald</title>
<link rel="icon" type="image/png" href="/favicon.png">
<style>
  :root {
    --bg:      #0d1117;
    --fg:      #c9d1d9;
    --hdr-bg:  #161b22;
    --border:  #30363d;
    --accent:  #58a6ff;
    --dim:     #8b949e;
    --err:     #f85149;
    --green:   #238636;
    --green-h: #2ea043;
    --fs: 15px;
    --ff: 'Courier New', Courier, monospace;
    --lh: 1.5;
  }
  * { box-sizing: border-box; margin: 0; padding: 0; }
  body {
    background: var(--bg); color: var(--fg);
    font-family: var(--ff); font-size: var(--fs);
    height: 100dvh; display: flex; flex-direction: column;
  }

  /* ── Header ── */
  #hdr {
    background: var(--hdr-bg); border-bottom: 1px solid var(--border);
    padding: 5px 14px; display: flex; align-items: center; gap: 8px; flex-shrink: 0;
  }
  #hdr h1 { color: var(--accent); font-size: 16px; font-weight: bold; white-space: nowrap; }
  #hdr small { color: var(--dim); font-size: 11px; white-space: nowrap; }
  .hdr-gap { flex: 1; }
  .hbtn {
    background: transparent; color: var(--fg); border: 1px solid var(--border);
    padding: 3px 9px; border-radius: 4px; cursor: pointer;
    font-size: 12px; white-space: nowrap; line-height: 1.4;
  }
  .hbtn:hover:not(:disabled) { background: var(--border); }
  .hbtn:disabled { opacity: 0.35; cursor: default; }
  .hbtn-accent { background: var(--green); border-color: var(--green); color: #fff; }
  .hbtn-accent:hover:not(:disabled) { background: var(--green-h); }
  #game-sel {
    background: var(--bg); color: var(--fg); border: 1px solid var(--border);
    padding: 3px 8px; border-radius: 4px; font-size: 12px; max-width: 160px;
  }
  .game-only { display: none; }
  .game-only.on { display: flex; gap: 6px; align-items: center; }

  /* ── Status bar ── */
  #sbar {
    background: var(--hdr-bg); border-bottom: 1px solid var(--border);
    padding: 3px 14px; font-size: 12px; color: var(--dim);
    min-height: 22px; flex-shrink: 0;
    display: flex; justify-content: space-between; align-items: center;
  }

  /* ── Output — the ONLY visible text area ── */
  #out img.inline-pic { display:block; width:min(100%, 640px); image-rendering:pixelated; margin:.4em 0; }
  #out img.inline-pic.natural { width:auto; max-width:100%; max-height:50vh; image-rendering:auto; }   /* like the terminal: at most half the page, text still fits below */
  #out img.inline-pic.fl-left, #out img.inline-pic.fl-right { max-width:50%; max-height:50vh; margin:.2em 0; }   /* Glk margin images: text flows around them until a flow break */
  #out img.inline-pic.fl-left { float:left; margin-right:.8em; }
  #out img.inline-pic.fl-right { float:right; margin-left:.8em; }
  #out img.inline-pic.center, #out.pic-center img.inline-pic { margin-left:auto; margin-right:auto; }   /* <center> of the game, or the "centre pictures" setting */
  #upper { margin: 0; padding: 6px 14px; font-family: monospace; line-height: var(--lh); white-space: pre;
    overflow-x: auto; border-bottom: 1px solid var(--border); flex: 0 0 auto; }
  #upper .rv { background: var(--fg); color: var(--bg); }
  #upper { position: relative; }
  #upper img.uimg { position: absolute; object-fit: none; object-position: left top; }
  #upper img.uimg.fit { object-fit: contain; object-position: center top; }
  #upper span[style], .bpanel span[style] { display: inline-block; }   /* cell colours fill the whole line height, no gaps between rows */
  /* TADS banners beside/below the main text */
  #mid { display: contents; }
  #mid.side { display: flex; flex: 1; min-height: 0; }
  .bpanel { display: none; margin: 0; padding: 6px 4px; font-family: monospace; line-height: var(--lh); white-space: pre; overflow: hidden; flex: 0 0 auto; }
  .bpanel img.bimg { display: block; width: 100%; height: 100%; object-fit: cover; object-position: left top; }
  #out a.tlink { color: inherit; text-decoration: underline; cursor: pointer; }
  #upper .ur.menu { cursor: pointer; }
  #upper.clickable .ur { cursor: pointer; }
  #out {
    flex: 1; overflow-y: auto; padding: 10px 14px;
    white-space: pre-wrap; word-break: break-word;
    line-height: var(--lh); scroll-behavior: smooth;
    cursor: text;
  }
  /* ── V6 canvas renderer ── */
  #gfxwrap { flex: 1; display: none; position: relative; overflow: hidden; background: #000; justify-content: center; align-items: center; min-height: 0; }
  #gfxwrap.on { display: flex; }
  #gfxbox { position: relative; }
  #gfx, #gfx-live { display: block; position: absolute; left: 0; top: 0; }
  #gfx-live { pointer-events: none; }
  .err { color: var(--err); }
  .sys { color: var(--dim); font-style: italic; }

  /* Inline live-input cursor */
  .live-input { color: var(--fg); }
  .live-input::after {
    content: '\25AE';       /* ▮ block cursor */
    color: var(--accent);
    animation: blink 1s step-end infinite;
  }
  @keyframes blink {
    0%, 100% { opacity: 1; }
    50%       { opacity: 0; }
  }

  /* ── Modals ── */
  .backdrop {
    position: fixed; inset: 0; background: rgba(0,0,0,.6);
    display: flex; align-items: center; justify-content: center; z-index: 30;
  }
  .mbox {
    background: var(--hdr-bg); border: 1px solid var(--border); border-radius: 8px;
    min-width: 320px; max-width: 460px; width: 100%;
    box-shadow: 0 8px 32px rgba(0,0,0,.5); display: flex; flex-direction: column;
  }
  .mhdr {
    display: flex; align-items: center; justify-content: space-between;
    padding: 11px 16px; border-bottom: 1px solid var(--border);
  }
  .mhdr h3 { color: var(--accent); font-size: 14px; }
  .mclose {
    background: none; border: none; color: var(--dim); cursor: pointer;
    font-size: 15px; padding: 0 2px; line-height: 1;
  }
  .mclose:hover { color: var(--fg); }
  .mbody { padding: 14px 16px; }
  .mftr {
    padding: 10px 16px; border-top: 1px solid var(--border);
    display: flex; justify-content: flex-end; gap: 8px;
  }
  .btn-p {
    background: var(--green); color: #fff; border: none;
    padding: 6px 18px; border-radius: 4px; cursor: pointer; font-size: 13px;
  }
  .btn-p:hover:not(:disabled) { background: var(--green-h); }
  .btn-p:disabled { opacity: 0.4; cursor: default; }
  .btn-s {
    background: transparent; color: var(--fg); border: 1px solid var(--border);
    padding: 6px 14px; border-radius: 4px; cursor: pointer; font-size: 13px;
  }
  .btn-s:hover { background: var(--border); }
  label.flabel { display: block; color: var(--dim); font-size: 11px; margin-bottom: 4px; }
  .minput {
    width: 100%; background: var(--bg); color: var(--fg);
    border: 1px solid var(--border); border-radius: 4px;
    padding: 6px 10px; font-family: var(--ff); font-size: 14px; outline: none;
  }
  .minput:focus { border-color: var(--accent); }
  .slot-list {
    max-height: 200px; overflow-y: auto;
    border: 1px solid var(--border); border-radius: 4px;
  }
  .slot-item {
    padding: 7px 12px; cursor: pointer;
    border-bottom: 1px solid var(--border); font-size: 13px;
  }
  .slot-item:last-child { border-bottom: none; }
  .slot-item:hover { background: rgba(88,166,255,.08); }
  .slot-item.sel { color: var(--accent); background: rgba(88,166,255,.12); }
  .slot-empty { padding: 12px; color: var(--dim); font-style: italic; font-size: 13px; text-align: center; }
  .srow {
    display: flex; align-items: center; gap: 10px;
    padding: 9px 0; border-bottom: 1px solid var(--border);
  }
  .srow:last-child { border-bottom: none; }
  .slbl { color: var(--dim); font-size: 12px; flex: 0 0 88px; }
  .srow input[type=range] { flex: 1; accent-color: var(--accent); cursor: pointer; }
  .srow select {
    flex: 1; background: var(--bg); color: var(--fg);
    border: 1px solid var(--border); border-radius: 4px;
    padding: 4px 8px; font-size: 12px; outline: none;
  }
  .srow select:focus { border-color: var(--accent); }
  .sval { color: var(--accent); font-size: 12px; flex: 0 0 44px; text-align: right; }

  /* ── Game-select overlay ── */
  #overlay {
    position: fixed; inset: 0; background: var(--bg);
    display: flex; flex-direction: column; align-items: center;
    justify-content: center; gap: 14px; z-index: 20;
  }
  .banner { display: block; width: min(600px, 90vw); height: auto; }
  #ov-tools { position: absolute; top: 10px; right: 12px; display: flex; gap: 6px; }
  #ov-tools .hbtn { border-color: transparent; color: var(--dim); font-size: 16px; }
  #ov-tools .hbtn:hover { color: var(--fg); }
  #overlay p  { color: var(--dim); font-size: 13px; }
  #ov-sel { display: none !important; }   /* state holder for the carousel */
  .car { display: flex; align-items: center; gap: 8px; width: min(1100px, 96vw); }
  .car-nav { flex: 0 0 auto; width: 40px; height: 40px; border-radius: 50%; border: 1px solid var(--border);
    background: var(--hdr-bg); color: var(--fg); font-size: 20px; cursor: pointer; }
  .car-nav:hover { border-color: var(--accent); color: var(--accent); }
  .car-track { flex: 1; display: flex; gap: 18px; overflow-x: auto; scroll-snap-type: x mandatory; scroll-behavior: smooth;
    padding: 14px 40%; scrollbar-width: none; }
  .car-track::-webkit-scrollbar { display: none; }
  .card { flex: 0 0 200px; scroll-snap-align: center; cursor: pointer; text-align: center; border-radius: 10px;
    background: var(--hdr-bg); border: 2px solid transparent; padding: 10px; opacity: .55; transform: scale(.88);
    transition: transform .25s, opacity .25s, border-color .25s, box-shadow .25s; }
  .card.sel { opacity: 1; transform: scale(1); border-color: var(--accent); box-shadow: 0 6px 24px #000c; }
  .card img { width: 100%; height: 240px; object-fit: contain; display: block; margin-bottom: 8px; }
  .card b { display: block; color: var(--fg); font-size: 14px; }
  .card small { display: block; color: var(--dim); font-size: 11px; margin-top: 4px; min-height: 2.4em; }
  .ov-sel {
    background: var(--hdr-bg); color: var(--fg); border: 1px solid var(--border);
    padding: 8px 14px; border-radius: 6px; font-size: 14px; min-width: 260px; outline: none;
  }
  .ov-btn {
    background: var(--green); color: #fff; border: none;
    padding: 8px 28px; border-radius: 6px; cursor: pointer; font-size: 14px;
  }
  .ov-btn:hover { background: var(--green-h); }
  .spinner {
    border: 3px solid var(--border); border-top-color: var(--accent);
    border-radius: 50%; width: 30px; height: 30px;
    animation: spin .8s linear infinite;
  }
  @keyframes spin { to { transform: rotate(360deg); } }
</style>
</head>
<body>

<!-- ── Header ── -->
<div id="hdr">
  <h1>&#9876; Skald</h1>
  <small>Interactive Fiction</small>

  <div class="game-only" id="game-ctrls">
    <button class="hbtn" id="save-btn"    disabled title="Save game">&#128190; Save</button>
    <button class="hbtn" id="restore-btn" disabled title="Load saved game">&#128194; Load</button>
    <button class="hbtn" id="restart-btn"           title="Restart">&#x21BA; Restart</button>
    <button class="hbtn" id="library-btn"           title="Games">&#x25A6; Games</button>
  </div>

  <div class="hdr-gap"></div>
  <select id="game-sel"><option value="">Loading&#x2026;</option></select>
  <button class="hbtn hbtn-accent" id="play-btn">Play</button>
  <button class="hbtn" id="settings-btn" title="Settings">&#9881;</button>
  <button class="hbtn" id="about-btn"    title="About Skald">&#9432;</button>
</div>

<!-- ── Status bar ── -->
<div id="sbar">
  <span id="sl">Ready</span>
  <span id="sr"></span>
  <span id="snote" style="color:#e3b341;margin-left:14px"></span>
</div>

<!-- ── Output + inline input ── -->
<pre id="upper" style="display:none"></pre>
<div id="mid"><pre id="bleft" class="bpanel"></pre><div id="out"></div><pre id="bright" class="bpanel"></pre></div>
<pre id="bbottom" class="bpanel"></pre>
<div id="gfxwrap"><div id="gfxbox"><canvas id="gfx"></canvas><canvas id="gfx-live"></canvas></div></div>

<!--
  Hidden input: off-screen but focusable.
  Keeps the mobile soft-keyboard available while we show typing inline in #out.
-->
<input id="mobile-inp" type="text"
       style="position:absolute;left:-9999px;width:1px;height:1px;opacity:0"
       autocomplete="off" autocorrect="off" autocapitalize="off" spellcheck="false">

<!-- ── Game-select overlay ── -->
<div id="overlay">
  <div id="ov-tools">
    <button class="hbtn" id="ov-settings-btn" title="Settings" onclick="$('settings-btn').click()">&#9881;</button>
    <button class="hbtn" id="ov-about-btn"    title="About Skald" onclick="$('about-btn').click()">&#9432;</button>
    <button class="hbtn" id="ov-folder-btn"   title="Open GAME folder">&#128193;</button>
    <button class="hbtn" id="ov-extract-btn"  title="Unpack disk images and archives in the GAME folder">&#128230;</button>
  </div>
  <img class="banner" src="/banner_animated.png" alt="Skald">
  <small id="ov-ver" style="color:var(--dim)"></small>
  <p id="ov-msg">Select a game to play</p>
  <pre id="ov-report" style="display:none;max-height:30vh;overflow:auto;text-align:left;font-size:.8em;white-space:pre-wrap"></pre>
  <select id="ov-sel" class="ov-sel"><option value="">Loading&#x2026;</option></select>
  <div class="car" id="ov-car"><button class="car-nav" id="car-prev" aria-label="Previous">&#x2039;</button>
    <div class="car-track" id="car-track" role="listbox"></div>
    <button class="car-nav" id="car-next" aria-label="Next">&#x203A;</button></div>
  <button id="ov-btn" class="ov-btn">Start Game</button>
  <div class="spinner" id="spinner" style="display:none"></div>
</div>

<!-- ── Save modal ── -->
<div class="backdrop" id="save-modal" style="display:none">
  <div class="mbox">
    <div class="mhdr"><h3 id="modal-h-save">&#128190; Save Game</h3><button class="mclose" data-close="save-modal">&#x2715;</button></div>
    <div class="mbody">
      <label class="flabel" id="lbl-slot-name" for="save-name">Slot name</label>
      <input class="minput" type="text" id="save-name" maxlength="64" autocomplete="off">
      <div id="save-existing" style="margin-top:10px"></div>
    </div>
    <div class="mftr">
      <button id="modal-cancel-save" class="btn-s" data-close="save-modal" data-cancel>Cancel</button>
      <button class="btn-p" id="save-ok">Save</button>
    </div>
  </div>
</div>

<!-- ── Load modal ── -->
<div class="backdrop" id="load-modal" style="display:none">
  <div class="mbox">
    <div class="mhdr"><h3 id="modal-h-load">&#128194; Load Game</h3><button class="mclose" data-close="load-modal">&#x2715;</button></div>
    <div class="mbody">
      <div id="load-list" class="slot-list"></div>
    </div>
    <div class="mftr">
      <button id="modal-cancel-load" class="btn-s" data-close="load-modal" data-cancel>Cancel</button>
      <button class="btn-p" id="load-ok" disabled>Load</button>
    </div>
  </div>
</div>

<!-- ── Settings modal ── -->
<div class="backdrop" id="settings-modal" style="display:none">
  <div class="mbox">
    <div class="mhdr"><h3 id="modal-h-settings">&#9881; Settings</h3><button class="mclose" data-close="settings-modal">&#x2715;</button></div>
    <div class="mbody">
      <div class="srow">
        <span class="slbl" id="lbl-font-size">Font size</span>
        <input type="range" id="s-sz" min="12" max="28" value="20">
        <span class="sval" id="s-sz-v">20px</span>
      </div>
      <div class="srow">
        <span class="slbl" id="lbl-font">Font</span>
        <select id="s-ff">
          <option value="'Courier New',Courier,monospace">Courier New</option>
          <option value="Consolas,Menlo,monospace">Consolas</option>
          <option value="'Source Code Pro',monospace">Source Code Pro</option>
          <option value="'IBM Plex Mono',monospace">IBM Plex Mono</option>
          <option value="monospace">System mono</option>
        </select>
      </div>
      <div class="srow">
        <span class="slbl" id="lbl-language">Language</span>
        <select id="s-lang">
          <option value="">(system)</option>
          <option value="en">English</option>
          <option value="de">Deutsch</option>
        </select>
      </div>
      <div class="srow">
        <span class="slbl" id="lbl-theme">Theme</span>
        <select id="s-theme">
          <option value="dark">Dark</option>
          <option value="amber">Amber</option>
          <option value="green">Green phosphor</option>
          <option value="paper">Paper</option>
          <option value="solarized">Solarized</option>
        </select>
      </div>
      <div class="srow">
        <span class="slbl" id="lbl-line-height">Line height</span>
        <input type="range" id="s-lh" min="12" max="22" step="1" value="15">
        <span class="sval" id="s-lh-v">1.5</span>
      </div>
      <div class="srow">
        <span class="slbl" id="lbl-center">Center pictures</span>
        <input type="checkbox" id="s-center">
      </div>
      <div class="srow">
        <span class="slbl" id="lbl-scaler">Picture scaler</span>
        <select id="s-scaler">
          <option value="">(server default)</option>
          <option value="off">off</option>
          <option value="scale2x">Scale2x</option>
          <option value="mmpx">MMPX</option>
          <option value="scalefx">ScaleFX</option>
          <option value="depixel">Depixelizing</option>
          <option value="hqx">hqx</option>
          <option value="xbrz">xBRZ</option>
        </select>
      </div>
    </div>
    <div class="mftr"><button id="modal-close-settings" class="btn-s" data-close="settings-modal">Close</button></div>
  </div>
</div>

<!-- ── About modal ── -->
<div class="backdrop" id="about-modal" style="display:none">
  <div class="mbox" style="max-width:520px">
    <div class="mhdr">
      <h3 id="modal-h-about">&#9432; About Skald</h3>
      <button class="mclose" data-close="about-modal">&#x2715;</button>
    </div>
    <img class="banner" src="/banner_animated.png" alt="Skald" style="width:100%;margin-top:10px">
    <div class="mbody" id="about-body" style="line-height:1.6;font-size:13px">
      <div class="spinner" style="margin:18px auto"></div>
    </div>
    <div class="mftr"><button id="modal-close-about" class="btn-s" data-close="about-modal">Close</button></div>
  </div>
</div>

<script>
// ── DOM refs ──────────────────────────────────────────────────────────────
const $ = id => document.getElementById(id);
const out = $('out');
const sl = $('sl'), sr = $('sr');
const overlay = $('overlay'), ovMsg = $('ov-msg'), spinner = $('spinner');
const ovSel = $('ov-sel'), ovBtn = $('ov-btn');
let S = {};   // translated UI strings from /strings (applyStrings)
const gameSel = $('game-sel'), playBtn = $('play-btn');
const saveBtn = $('save-btn'), restoreBtn = $('restore-btn'), restartBtn = $('restart-btn');
const settingsBtn = $('settings-btn'), gameCtrls = $('game-ctrls');
const mobileInp = $('mobile-inp');

// ── State ─────────────────────────────────────────────────────────────────
let ws = null, curGame = null, hist = [], histIdx = -1;
let inputEnabled = false, charMode = false, gameEnded = false, selectedSlot = null;
let liveSpan = null;      // <span> showing in-progress keystrokes in #out
let inputBuf  = '';       // current typed text

// ── Themes ────────────────────────────────────────────────────────────────
const THEMES = {
  dark:      { bg:'#0d1117', fg:'#c9d1d9', hdrBg:'#161b22', border:'#30363d', accent:'#58a6ff', dim:'#8b949e' },
  amber:     { bg:'#120e00', fg:'#ffb300', hdrBg:'#1a1300', border:'#3d3000', accent:'#ffcc44', dim:'#997a00' },
  green:     { bg:'#001200', fg:'#00cc44', hdrBg:'#001a00', border:'#003300', accent:'#44ff77', dim:'#008822' },
  paper:     { bg:'#f8f4e8', fg:'#2c2515', hdrBg:'#ede9dc', border:'#c8c0a8', accent:'#8b4513', dim:'#786040' },
  solarized: { bg:'#002b36', fg:'#839496', hdrBg:'#073642', border:'#0d4050', accent:'#268bd2', dim:'#586e75' },
};
function applyTheme(n) {
  const t = THEMES[n] || THEMES.dark, r = document.documentElement.style;
  r.setProperty('--bg',t.bg); r.setProperty('--fg',t.fg); r.setProperty('--hdr-bg',t.hdrBg);
  r.setProperty('--border',t.border); r.setProperty('--accent',t.accent); r.setProperty('--dim',t.dim);
}

// ── Settings (localStorage) ───────────────────────────────────────────────
function applySetting(k, v) {
  if (k==='sz')    document.documentElement.style.setProperty('--fs', v+'px');
  if (k==='ff')    document.documentElement.style.setProperty('--ff', v);
  if (k==='lh')    document.documentElement.style.setProperty('--lh', (v/10).toFixed(1));
  if (k==='theme') applyTheme(v);
}
function loadSettings() {
  const S = { sz:20, ff:"'Courier New',Courier,monospace", lh:15, theme:'dark', lang:'', scaler:'' };
  for (const k of Object.keys(S)) {
    const v = localStorage.getItem('sk_'+k);
    if (v !== null) S[k] = (k==='sz'||k==='lh') ? +v : v;
  }
  applySetting('sz',S.sz); $('s-sz').value=S.sz; $('s-sz-v').textContent=S.sz+'px';
  applySetting('ff',S.ff); $('s-ff').value=S.ff;
  applySetting('lh',S.lh); $('s-lh').value=S.lh; $('s-lh-v').textContent=(S.lh/10).toFixed(1);
  applySetting('theme',S.theme); $('s-theme').value=S.theme;
  $('s-lang').value=S.lang;
  $('s-scaler').value=S.scaler;
  $('s-center').checked = localStorage.getItem('sk_center') === '1'; out.classList.toggle('pic-center', $('s-center').checked);
}
$('s-center').addEventListener('change', e => { localStorage.setItem('sk_center', e.target.checked ? '1' : '0'); out.classList.toggle('pic-center', e.target.checked); });   // pictures already shown move too
$('s-sz').addEventListener('input', e => { applySetting('sz',e.target.value); $('s-sz-v').textContent=e.target.value+'px'; localStorage.setItem('sk_sz',e.target.value); updateFontNote(); });
$('s-ff').addEventListener('change', e => { applySetting('ff',e.target.value); localStorage.setItem('sk_ff',e.target.value); });
$('s-theme').addEventListener('change', e => { applySetting('theme',e.target.value); localStorage.setItem('sk_theme',e.target.value); });
$('s-lh').addEventListener('input', e => { applySetting('lh',e.target.value); $('s-lh-v').textContent=(e.target.value/10).toFixed(1); localStorage.setItem('sk_lh',e.target.value); });
// Picture scaler: sent with 'load' and applied live to every picture drawn afterwards (pictures already on screen are not redrawn).
$('s-scaler').addEventListener('change', e => { localStorage.setItem('sk_scaler', e.target.value); send({type:'command',action:'scaler',argument:e.target.value}); });
$('s-lang').addEventListener('change', e => {
  localStorage.setItem('sk_lang', e.target.value);
  loadStrings(e.target.value || null);
});

// ── Modal helpers ─────────────────────────────────────────────────────────
function showModal(id) { $(id).style.display='flex'; }
function closeModal(id){ $(id).style.display='none'; }
document.addEventListener('click', e => {
  const el = e.target.closest('[data-close]');
  if (!el) return;
  closeModal(el.dataset.close);
  if ('cancel' in el.dataset) cancelDialog();
});
document.querySelectorAll('.backdrop').forEach(m => {
  m.addEventListener('click', e => {
    if (e.target !== m) return;
    const hasCancel = m.querySelector('[data-cancel]') !== null;
    closeModal(m.id);
    if (hasCancel) cancelDialog();
  });
});

// ── Game list ─────────────────────────────────────────────────────────────
// spinner + hint while disk images are unpacked, so a long run does not look like a hang
function extractBusy(on) { spinner.style.display = on ? '' : 'none'; if (on) ovMsg.textContent = S.extractBusy || 'Searching the GAME folder for disk images and archives and unpacking them, please wait...'; }
async function loadGames() {
  let shown = false;
  const t = setTimeout(() => { shown = true; extractBusy(true); }, 300);   // only slow when new images are unpacked (setting)
  try {
    const games = await fetch('/games').then(r=>r.json());
    const opts = games.length ? games.map(g=>`<option value="${esc(g)}">${esc(g)}</option>`).join('') : `<option value="">${esc(S.noGamesFound||'No games found')}</option>`;
    ovSel.innerHTML=opts; gameSel.innerHTML=opts; ovBtn.disabled=!games.length;
    clearTimeout(t); if (shown) extractBusy(false);
    buildCarousel(games);
  } catch { clearTimeout(t); if (shown) extractBusy(false); ovSel.innerHTML=`<option value="">${esc(S.gamesLoadError||'Error loading games')}</option>`; }
}

// Game carousel: one card per game with title picture (<game>.png, else the Skald icon), title and details like the terminal title screen
const carTrack = $('car-track');
function buildCarousel(games) {
  $('ov-car').style.display = games.length ? '' : 'none';   // no games: only the hint in ov-msg
  // strings may have arrived before the list (empty carousel -> "no games" hint): always set the hint from the list
  ovMsg.textContent = games.length ? (S.selectGame || 'Select a game to play') : (S.noGamesFound || 'No games found'); ovBtn.style.display = games.length ? '' : 'none';
  carTrack.innerHTML = games.map(id =>
    `<div class="card" role="option" data-id="${esc(id)}"><img alt="" src="/cover?game=${encodeURIComponent(id)}" onerror="this.onerror=null;this.src='/icon.png'">` +
    `<b>${esc(id.split('/').pop())}</b><small>${esc(id.includes('/') ? id : '')}</small></div>`).join('');
  for (const card of carTrack.children) {
    const id = card.dataset.id;
    card.addEventListener('click', () => card.classList.contains('sel') ? startGame(id) : selectCard(id));
    fetch('/gameinfo?game=' + encodeURIComponent(id)).then(r => r.ok ? r.json() : null).then(g => {
      if (!g) return;
      card.querySelector('b').textContent = g.title; card.querySelector('small').textContent = g.details;
    }).catch(() => {});
  }
  const last = localStorage.getItem('skald.lastGame');   // last selected game, first game when it is gone
  selectCard(games.includes(last) ? last : games[0]);
}
function selectCard(id) {
  if (!id) return;
  ovSel.value = id; gameSel.value = id;
  localStorage.setItem('skald.lastGame', id);
  for (const c of carTrack.children) c.classList.toggle('sel', c.dataset.id === id);
  const sel = [...carTrack.children].find(c => c.dataset.id === id);
  sel?.scrollIntoView({ inline: 'center', block: 'nearest', behavior: 'smooth' });
}
function stepCard(d) {
  const ids = [...carTrack.children].map(c => c.dataset.id), i = ids.indexOf(ovSel.value);
  if (ids.length) selectCard(ids[(i + d + ids.length) % ids.length]);
}
$('car-prev').addEventListener('click', () => stepCard(-1));
$('car-next').addEventListener('click', () => stepCard(1));

// ── Overlay ───────────────────────────────────────────────────────────────
function showOverlay(msg) {
  ovMsg.textContent = msg||(carTrack.children.length ? S.selectGame||'Select a game to play' : S.noGamesFound||'No games found');
  ovSel.style.display=''; ovBtn.style.display=carTrack.children.length?'':'none'; spinner.style.display='none'; $('ov-car').style.display=carTrack.children.length?'':'none'; selectCard(ovSel.value);
  overlay.style.display='flex';
}

// ── Connect & play ────────────────────────────────────────────────────────
// V6 canvas: the font size is fixed when the game starts (server lays out the text), so a changed setting needs a restart.
let gameFontPx = 0, fontRestartText = 'Font size applies to the picture view after restarting the game.';
function curFontPx() { return Number($('s-sz').value) || 20; }
function updateFontNote() {
  const n = $('snote'), pending = gfxOn && gameFontPx && curFontPx() !== gameFontPx;
  n.textContent = pending ? fontRestartText : '';
}
function startGame(id) {
  if (!id) return;
  curGame=id; gameEnded=false; stopAllSounds(); clearLiveInput(); selectCard(id); renderUpper([], []); renderPanels({}); $('upper').style.backgroundColor='';   // carousel shows the running game when the player returns
  ovSel.style.display='none'; ovBtn.style.display='none'; spinner.style.display=''; $('ov-car').style.display='none';
  clearOut(); sl.textContent=S.loading ? S.loading.replace('{0}',id) : `Loading ${id}\u2026`;
  const proto = location.protocol==='https:' ? 'wss' : 'ws';
  const sock = ws = new WebSocket(`${proto}://${location.host}/ws`);
  // A replaced socket (reload / font-size restart) must not touch the page: its late onclose would show "Disconnected".
  ws.onopen = () => {
    gameFontPx = curFontPx(); updateFontNote();
    send({type:'command',action:'load',argument:id,scaler:localStorage.getItem('sk_scaler')||'',fontPx:gameFontPx});
    overlay.style.display='none'; gameCtrls.classList.add('on');
    gameSel.value=id; sl.textContent=id;
  };
  ws.onmessage = e => { if (ws === sock) gfxDispatch(JSON.parse(e.data)); };
  ws.onerror   = () => { if (ws === sock) appendLine(S.wsError||'[WebSocket error]','err'); };
  ws.onclose   = () => {
    if (ws !== sock) return;
    setInput(false); gameCtrls.classList.remove('on');
    closeModal('save-modal'); closeModal('load-modal');
    if (gameEnded) {
      gameEnded=false; appendLine('\n'+(S.gameOver||'[Game over]'),'sys');
      sl.textContent=S.ready||'Ready'; sr.textContent='';
      setTimeout(()=>showOverlay(S.gameOverSelect||'Game over \u2014 select a new game'),1200);
    } else { appendLine('\n'+(S.connectionClosed||'[Connection closed]'),'sys'); sl.textContent=S.disconnected||'Disconnected'; }
  };
}
function send(o) { if (ws&&ws.readyState===WebSocket.OPEN) ws.send(JSON.stringify(o)); }

// ── Message handling ──────────────────────────────────────────────────────
// Sound effects (Blorb AIFF as WAV data URL, sent once per number): HTML5 Audio; repeats via 'ended'; 1/2 = beeps (WebAudio)
const sounds = {}; let audioCtx = null;
function beep(n) {
  try {
    audioCtx = audioCtx || new AudioContext();
    const o = audioCtx.createOscillator(), g = audioCtx.createGain();
    o.frequency.value = n === 1 ? 440 : 880; g.gain.value = 0.2;
    o.connect(g); g.connect(audioCtx.destination); o.start(); o.stop(audioCtx.currentTime + 0.12);
  } catch (e) { }
}
// TADS fades: a timer sets each fading sound's volume from its envelope (fade in, fade out before the end, fade out when stopped)
function fadeGain(a, now) {
  let g = a.fin > 0 ? Math.min(1, (now - a.t0) / 1000 / a.fin) : 1;
  if (a.fout > 0 && a.left === 1 && a.duration) g = Math.min(g, Math.max(0, (a.duration - a.currentTime) / a.fout));
  if (a.stopAt) g = Math.min(g, Math.max(0, 1 - (now - a.stopAt) / 1000 / a.stopLen));
  return g;
}
setInterval(() => {
  const now = performance.now();
  for (const k in sounds) {
    const a = sounds[k];
    if (a.paused || !(a.fin || a.fout || a.stopAt)) continue;
    a.volume = Math.min(1, Math.max(0, a.base * fadeGain(a, now)));
    if (a.stopAt && now - a.stopAt >= a.stopLen * 1000) { a.left = 0; a.pause(); a.stopAt = 0; }
  }
}, 50);
function stopAllSounds() { for (const k in sounds) { sounds[k].left = 0; sounds[k].pause(); } }   // game left or another one started
let animTimer = 0;   // Magnetic Windows animation of the last picture
function playSound(m) {
  let a = sounds[m.number];
  if (m.stop) {
    if (a && m.fadeOut > 0 && !a.paused) { a.stopAt = performance.now(); a.stopLen = m.fadeOut; }
    else if (a) { a.left = 0; a.pause(); }
    return;
  }
  if (!a && !m.src) { if (m.number <= 2) beep(m.number); return; }
  if (m.src) {   // first play in this session (a new game sends its sounds again)
    if (a) { a.left = 0; a.pause(); }
    a = sounds[m.number] = new Audio(m.src);
    a.addEventListener('ended', () => { if (a.left !== 0 && --a.left !== 0) { a.currentTime = 0; a.play().catch(() => {}); } });
  }
  a.layer = m.layer || '';
  for (const k in sounds) if (sounds[k] !== a && sounds[k].layer === a.layer && !sounds[k].stopAt) { sounds[k].left = 0; sounds[k].pause(); }   // one sample at a time per layer (Z-machine: one in all); a fading one overlaps
  a.base = Math.min(1, Math.max(0, m.volume)); a.fin = m.fadeIn || 0; a.fout = m.fadeOut || 0; a.stopAt = 0; a.t0 = performance.now();
  a.volume = a.fin > 0 ? 0 : a.base;
  a.left = m.repeats === 255 ? -1 : Math.max(1, m.repeats);   // -1 = forever
  a.currentTime = 0; a.play().catch(() => {});
}

function handleMsg(m) {
  switch(m.type) {
    case 'game-output':  appendGameOutput(m); break;
    case 'status-line':  sl.textContent=m.left||''; sr.textContent=m.right||''; break;
    case 'input-request': if ((m.mode||'line') === 'line') mainCursor = null; noEcho = !!m.noEcho; gfxReq = m; setInput(m.mode||'line'); gfxDrawLive(); gfxAutoShot(); break;
    case 'gfx-init':     gfxInit(m); break;
    case 'gfx':          return gfxOps(m.ops||[]);
    case 'animation':    { const im=out.querySelector('img.inline-pic:last-of-type'); clearInterval(animTimer); if (!im) break; let k=0; animTimer=setInterval(()=>{ if (k>=m.frames.length) { clearInterval(animTimer); return; } im.src=m.frames[k++]; },100); break; }
    case 'picture':      { clearInterval(animTimer); const im=document.createElement('img'); im.src=m.src; if (m.win != null) im.dataset.win = m.win; im.className='inline-pic'+(m.natural?' natural':'')+(m.center?' center':'')+(m.float?' fl-'+m.float:''); im.onload=()=>{out.scrollTop=out.scrollHeight;}; if (liveSpan) out.insertBefore(im,liveSpan); else out.appendChild(im); break; }
    case 'upper-window': renderUpper(m.lines||[], m.reverse||[], m.attrs||[], m.palette||[], m.pictures||[]); break;
    case 'error':        appendLine(m.text||'','err'); break;
    case 'game-ended':   gameEnded=true; break;
    case 'dialog-request': handleDialog(m.kind,m.defaultName||'',m.slots||[]); break;
    case 'theme-update': applyExternalTheme(m.css||''); break;
    case 'sound':        playSound(m); break;
    case 'banner-panels': renderPanels(m); break;
    case 'flow-break':   { const b=document.createElement('div'); b.style.clear='both'; if (liveSpan) out.insertBefore(b,liveSpan); else out.appendChild(b); break; }
    case 'main-cursor':  mainCursor = { row: m.row, col: m.col }; break;
    case 'mouse-mode': mouseMode = !!m.on; $('upper').classList.toggle('clickable', mouseMode); break;
    case 'webui':        { /* own tab: the game's scripts need a top-level window; this page must stay open or the game ends */
                           const url=location.protocol+'//'+location.hostname+':'+m.port+m.path; const a=document.createElement('a'); a.href=url; a.target='_blank'; a.className='tlink'; a.textContent=url;
                           const d=document.createElement('div'); d.className='webui'; d.append((S.webUiOpened||'This game runs in its own browser tab (keep this page open):')+' ', a); out.replaceChildren(d); window.open(url,'_blank'); break; }
  }
}

// ── Inline live input ─────────────────────────────────────────────────────

function setInput(mode) {
  if (!mode) { disableInput(); return; }   // setInput(false) still works
  if (liveSpan) liveSpan.remove();          // guard against duplicate spans
  inputEnabled = true;
  charMode     = (mode === 'char');
  saveBtn.disabled = restoreBtn.disabled = false;
  liveSpan = document.createElement('span');
  liveSpan.className = 'live-input';
  out.appendChild(liveSpan);
  updateLiveSpan();
  out.scrollTop = out.scrollHeight;
  mobileInp.value = '';
  mobileInp.focus();
  if (charMode && clickKeys.length) setTimeout(() => { if (charMode) { charMode = false; submitInput(clickKeys.shift(), true); } }, 0);
}
function disableInput() {
  inputEnabled = false; charMode = false;
  saveBtn.disabled = restoreBtn.disabled = true;
  clearLiveInput();
}

function clearLiveInput() {
  if (liveSpan) { liveSpan.remove(); liveSpan = null; }
  inputBuf = '';
  histIdx  = -1;
}

function updateLiveSpan() {
  if (liveSpan) liveSpan.textContent = inputBuf; gfxDrawLive();
}

let noEcho = false;   // Glk game that prints the typed command itself: the typed text is not kept
function submitInput(v, isChar = false) {
  if (gfxOn) { gfxReq = null; gfxClearLive(); }
  // Finalise the live span (keep typed text, remove cursor ::after)
  if (liveSpan) { if (noEcho && !isChar) liveSpan.remove(); else liveSpan.className = ''; liveSpan = null; }
  // Append newline after the submitted text (pre-wrap renders \n correctly)
  if (!isChar && !noEcho) { const nl = document.createElement('span'); nl.textContent = '\n'; out.appendChild(nl); }   // read_char: a key press is not a line
  inputBuf = ''; histIdx = -1;
  if (v.trim()) { hist.unshift(v); if (hist.length>100) hist.pop(); }
  send({type:'input', value:v});
  disableInput();
}

// Ctrl/Alt/Meta shortcut, but not AltGr: on Windows AltGr reports ctrlKey+altKey (German ] \\ @ { } come from AltGr)
const isShortcut = e => e.metaKey || ((e.ctrlKey || e.altKey) && !(e.getModifierState && e.getModifierState('AltGraph')) && !(e.ctrlKey && e.altKey));
// Desktop keyboard handler — captures all typing when input is active
document.addEventListener('keydown', e => {
  if (!inputEnabled) return;
  // Don't capture when focus is inside a modal text input
  if (e.target !== mobileInp && e.target.closest && e.target.closest('.mbox')) return;

  // Char-mode (@read_char): any printable key or special keys submit immediately
  if (charMode) {
    if (e.ctrlKey && e.altKey) return;   // AltGr (Windows: Ctrl+Alt): browsers differ in e.key, the typed text arrives as 'input' on mobileInp
    let ch = null;
    if (e.key.length === 1 && !isShortcut(e)) ch = e.key;
    else if (e.key === 'Enter')     ch = '\n';   // CharToZscii: '\n' -> 13 ('\r' has no mapping)
    else if (e.key === ' ')         ch = ' ';
    else if (e.key === 'Escape')    ch = '\x1b';
    else if (e.key === 'Backspace') ch = '\x08';
    else if (e.key === 'Delete')    ch = '\x7f';
    else if (e.key === 'ArrowUp')   ch = '\u0081';   // ZSCII cursor keys 129-132 (wie TerminalApp.KeyToReadChar)
    else if (e.key === 'ArrowLeft')  ch = '\u0083';
    else if (e.key === 'ArrowRight') ch = '\u0084';
    else if (e.key === 'ArrowDown') ch = '\u0082';
    if (ch !== null) { e.preventDefault(); charMode = false; submitInput(ch, true); }
    return;
  }

  switch (e.key) {
    case 'Enter':
      submitInput(inputBuf);
      e.preventDefault();
      break;
    case 'Backspace':
      if (inputBuf.length > 0) { inputBuf = inputBuf.slice(0,-1); updateLiveSpan(); }
      e.preventDefault();
      break;
    case 'ArrowUp':
      if (histIdx+1 < hist.length) { inputBuf = hist[++histIdx]; updateLiveSpan(); }
      e.preventDefault();
      break;
    case 'ArrowDown':
      if (histIdx > 0) inputBuf = hist[--histIdx];
      else { histIdx=-1; inputBuf=''; }
      updateLiveSpan();
      e.preventDefault();
      break;
    default:
      if (e.key.length===1 && !isShortcut(e)) {
        inputBuf += e.key;
        updateLiveSpan();
        e.preventDefault();
      }
  }
});

// Mobile: sync hidden input value → inputBuf
mobileInp.addEventListener('input', () => {
  if (!inputEnabled) return;
  if (charMode) {   // read_char: characters the keydown handler left alone (AltGr, IME) are sent from the text field
    const v = mobileInp.value; mobileInp.value = '';
    if (v) { charMode = false; submitInput(v[v.length - 1], true); }
    return;
  }
  inputBuf = mobileInp.value;
  updateLiveSpan();
});
mobileInp.addEventListener('keydown', e => {
  if (!inputEnabled) return;
  if (charMode) return;   // Char-Modus: der document-Handler sendet die Taste (sonst ging bei Enter inputBuf='' raus)
  if (e.key === 'Enter') { submitInput(inputBuf); e.preventDefault(); }
});

// Click #out to refocus mobile keyboard
out.addEventListener('click', () => { if (inputEnabled) mobileInp.focus(); });

// ── Dialog handling ───────────────────────────────────────────────────────
function handleDialog(kind, def, slots) {
  if (kind==='save') openSaveModal(def,slots);
  else if (kind==='restore') openLoadModal(slots);
}
function respondDialog(path) { send({type:'dialog-response',path}); }
function cancelDialog()      { send({type:'dialog-response',path:null}); }

// ── Save modal ────────────────────────────────────────────────────────────
function openSaveModal(def, existing) {
  const n=$('save-name'); n.value=def;
  const e=$('save-existing');
  if (existing.length) {
    e.innerHTML='<div style="color:var(--dim);font-size:11px;margin-bottom:5px">Existing — click to overwrite</div>'
      +'<div class="slot-list">'+existing.map(s=>`<div class="slot-item" data-slot="${esc(s)}">${esc(s)}</div>`).join('')+'</div>';
    e.querySelectorAll('.slot-item').forEach(el=>el.addEventListener('click',()=>{n.value=el.dataset.slot;n.focus();}));
  } else e.innerHTML='';
  showModal('save-modal');
  setTimeout(()=>{n.focus();n.select();},40);
}
$('save-ok').addEventListener('click',()=>{
  const name=$('save-name').value.trim(); if(!name)return;
  closeModal('save-modal'); respondDialog(name);
});
$('save-name').addEventListener('keydown',e=>{
  if(e.key==='Enter') $('save-ok').click();
  if(e.key==='Escape'){closeModal('save-modal');cancelDialog();}
});

// ── Load modal ────────────────────────────────────────────────────────────
function openLoadModal(slots) {
  selectedSlot=null; $('load-ok').disabled=true;
  const l=$('load-list');
  if (!slots.length) { l.innerHTML=`<div class="slot-empty">${esc(S.noSavesFound||'No saved games found.')}</div>`; }
  else {
    l.innerHTML=slots.map(s=>`<div class="slot-item" data-slot="${esc(s)}">${esc(s)}</div>`).join('');
    l.querySelectorAll('.slot-item').forEach(el=>{
      el.addEventListener('click',()=>{
        l.querySelectorAll('.slot-item').forEach(x=>x.classList.remove('sel'));
        el.classList.add('sel'); selectedSlot=el.dataset.slot; $('load-ok').disabled=false;
      });
      el.addEventListener('dblclick',()=>{ $('load-ok').disabled=false; $('load-ok').click(); });
    });
    l.querySelector('.slot-item').click();   // preselect the first slot so Load is usable right away
  }
  showModal('load-modal');
}
$('load-ok').addEventListener('click',()=>{
  if(!selectedSlot)return; closeModal('load-modal'); respondDialog(selectedSlot);
});

// ── Output helpers ────────────────────────────────────────────────────────
function appendGameOutput(m) {
  if (m.clear) { clearOut(); out.style.backgroundColor = $('upper').style.backgroundColor = m.bgColor || ''; return; }   // game background after erase_window
  const text = m.text || '';
  if (!text) return;
  const s = document.createElement(m.link ? 'a' : 'span');
  s.textContent = text;
  if (m.link) { s.className = 'tlink'; s.title = m.link; s.onclick = e => { e.preventDefault(); followLink(m.link); }; }
  // Apply Z-Machine text style (bitmask: 1=Reverse, 2=Bold, 4=Italic, 8=Fixed)
  const st = m.style || 0;
  if (st & 2) s.style.fontWeight = 'bold';
  if (st & 4) s.style.fontStyle  = 'italic';
  if (st & 8) s.style.fontFamily = 'monospace';
  if (st & 1) { s.style.color = 'var(--bg)'; s.style.backgroundColor = 'var(--fg)'; }
  else {
    if (m.fgColor) s.style.color           = m.fgColor;
    if (m.bgColor) s.style.backgroundColor = m.bgColor;
  }
  if (mainCursor) overwrite(s, text);
  else if (liveSpan) out.insertBefore(s, liveSpan);
  else out.appendChild(s);
  out.scrollTop = out.scrollHeight;
}
// Hugo menus: replaces text at a line/column of what stands since the last clear, like a screen; at the end it appends again
let mainCursor = null;
// the place of line/column in the output: a text node and offset, or what is missing behind the end
function textPoint(row, col) {
  const walk = document.createTreeWalker(out, NodeFilter.SHOW_TEXT);
  let r = 0, c = 0;
  for (let n; (n = walk.nextNode()) && !(liveSpan && liveSpan.contains(n)); )
    for (let i = 0; i < n.data.length; i++) {
      if (r === row && (c === col || n.data[i] === '\n')) return { n, i, pad: ' '.repeat(col - c) };
      if (n.data[i] === '\n') { r++; c = 0; } else c++;
    }
  return { pad: '\n'.repeat(row - r) + ' '.repeat(row > r ? col : col - c) };
}
function overwrite(s, text) {
  let { row, col } = mainCursor;
  if (text === '\n') { mainCursor = { row: row + 1, col: 0 }; return; }
  const a = textPoint(row, col);
  if (a.n) {
    const r = document.createRange(), b = textPoint(row, col + text.length);
    r.setStart(a.n, a.i);
    if (b.n) r.setEnd(b.n, b.i); else r.setEndAfter(out.lastChild);
    r.deleteContents();
    r.insertNode(s);
    if (a.pad) s.before(a.pad);
  } else {
    if (a.pad) out.insertBefore(document.createTextNode(a.pad), liveSpan);
    out.insertBefore(s, liveSpan);
  }
  mainCursor = { row, col: col + text.length };
}
// TADS link: web addresses open in a new tab, anything else is a command typed for the player
function followLink(href) {
  if (/^(https?|mailto):/i.test(href)) { window.open(href, '_blank', 'noopener'); return; }
  if (!inputEnabled || charMode) return;
  if (href.startsWith('glk-link:')) { if (liveSpan) { liveSpan.remove(); liveSpan = null; } inputBuf = ''; send({type:'input', value:href}); disableInput(); return; }   // Glk hyperlink event: not a typed line
  inputBuf = href; if (liveSpan) liveSpan.textContent = href;
  submitInput(href);
}
function appendLine(text,cls) {
  const d=document.createElement('div'); d.textContent=text; if(cls)d.className=cls;
  if (liveSpan) out.insertBefore(d,liveSpan);
  else out.appendChild(d);
  out.scrollTop=out.scrollHeight;
}
// Upper window of V4+ text games (status lines drawn by the game, e.g. Jigsaw): rows of fixed-pitch text, reverse cells marked '1'
// Menus drawn in the upper window (Beyond Zork character setup): a click on an entry moves the highlight there
// with cursor keys; a click on the highlighted entry chooses it (Enter). The highlight is the one entry whose
// colour differs from the other entries in the same column.
let upperKeys = [], clickKeys = [];
// Row of the highlighted entry in the menu that contains row r, or -1 when r is not part of such a menu
function menuHighlight(r) {
  const me = upperKeys[r]; if (!me) return -1;
  const menu = upperKeys.map((k, i) => k && k.col === me.col ? i : -1).filter(i => i >= 0);
  const count = k => menu.filter(i => upperKeys[i].key === k).length;
  const hi = menu.filter(i => count(upperKeys[i].key) === 1);
  return menu.length > 2 && hi.length === 1 ? hi[0] : -1;
}
$('upper').addEventListener('click', e => {
  const row = e.target.closest && e.target.closest('.ur'); if (!row || !charMode || mouseMode) return;
  const r = +row.dataset.r, hi = menuHighlight(r);
  if (hi < 0) return;                                // no recognisable highlight: not a menu
  const d = r - hi;
  clickKeys = d === 0 ? ['\n'] : Array(Math.abs(d)).fill(d > 0 ? '\u0082' : '\u0081');
  charMode = false; submitInput(clickKeys.shift(), true);
});
// Glk mouse input: while the game asks for it, a click on a cell of the upper window is sent as glk-mouse:row:column (1-based)
let mouseMode = false;
// a click on a graphics window's picture: glk-mouse:gfx:<window>:<x>:<y> in canvas pixels
out.addEventListener('click', e => {
  const im = e.target; if (!mouseMode || !inputEnabled || !im.dataset || im.dataset.win == null) return;
  const r = im.getBoundingClientRect();
  const msg = 'glk-mouse:gfx:' + im.dataset.win + ':' + Math.floor((e.clientX - r.left) * im.naturalWidth / r.width) + ':' + Math.floor((e.clientY - r.top) * im.naturalHeight / r.height);
  if (liveSpan) { liveSpan.remove(); liveSpan = null; }
  inputBuf = ''; send({type:'input', value:msg}); disableInput();
});
$('upper').addEventListener('click', e => {
  if (!mouseMode || !inputEnabled) return;
  const rowEl = e.target.closest && e.target.closest('.ur'); if (!rowEl) return;
  const up = $('upper'), probe = document.createElement('span');
  probe.textContent = '0'.repeat(20); probe.style.cssText = 'visibility:hidden;position:absolute;white-space:pre';
  up.appendChild(probe); const cw = probe.getBoundingClientRect().width / 20; probe.remove();
  const left = up.getBoundingClientRect().left + parseFloat(getComputedStyle(up).paddingLeft);
  if (liveSpan) { liveSpan.remove(); liveSpan = null; }
  inputBuf = ''; send({type:'input', value:'glk-mouse:' + (+rowEl.dataset.r + 1) + ':' + (Math.floor((e.clientX - left) / cw) + 1)}); disableInput();
});
// Rows of a cell grid as HTML: runs of equal key (reverse flag + palette index) become one span
function gridRows(lines, rev, attrs, pal) {
  const w = Math.max(0, ...lines.map(l => l.length), ...rev.map(r => r.length), ...attrs.map(a => a.length));
  const span = (k, t) => {
    if (k === '00') return esc(t);
    const [fg, bg] = (pal[k.charCodeAt(1) - 48] || '|').split('|'), inv = k[0] === '1';
    const f = inv ? (bg || 'var(--bg)') : fg, b = inv ? (fg || 'var(--fg)') : bg;
    return `<span style="${f ? 'color:' + f + ';' : ''}${b ? 'background:' + b : ''}">${esc(t)}</span>`;
  };
  return lines.map((l, i) => {
    const r = rev[i] || '', a = attrs[i] || '', line = l.padEnd(w); let html = '', run = '', cur = '00';
    for (let c = 0; c < w; c++) {
      const k = (r[c] === '1' ? '1' : '0') + (a[c] || '0');
      if (k !== cur && run) { html += span(cur, run); run = ''; }
      cur = k; run += line[c];
    }
    return run ? html + span(cur, run) : html;
  });
}
// TADS banners beside and below the main text
let panelImgs = {};   // banner picture name -> data URL (the server sends each picture once per connection)
function renderPanels(m) {
  let side = false;
  if (!m.palette) panelImgs = {};   // reset at game load
  for (const [id, g] of [['bleft', m.left], ['bright', m.right], ['bbottom', m.bottom]]) {
    const el = $(id);
    if (!g) { el.style.display = 'none'; el.innerHTML = ''; continue; }
    if (g.image) panelImgs[g.imageName] = g.image;
    const img = g.imageName && panelImgs[g.imageName] ? `<img class="bimg" src="${panelImgs[g.imageName]}" alt="">` : '';
    el.dataset.row = g.row || 0; el.dataset.col = g.col || 1;
    el.innerHTML = img + gridRows(g.lines || [], g.reverse || [], g.attrs || [], m.palette || []).join('\n');
    el.style.display = 'block';
    if (id !== 'bbottom') side = true;
  }
  $('mid').classList.toggle('side', side);
}
// Glk mouse input in a grid window shown in a banner panel (beside/below the main text): the cell in screen coordinates
for (const id of ['bleft', 'bright', 'bbottom']) $(id).addEventListener('click', e => {
  if (!mouseMode || !inputEnabled) return;
  const el = $(id), cs = getComputedStyle(el), probe = document.createElement('span');
  probe.textContent = '0'.repeat(20); probe.style.cssText = 'visibility:hidden;position:absolute;white-space:pre'; el.appendChild(probe);
  const cw = probe.getBoundingClientRect().width / 20; probe.remove();
  const lh = parseFloat(cs.lineHeight) || parseFloat(cs.fontSize) * 1.5, b = el.getBoundingClientRect();
  const row = +el.dataset.row + Math.floor((e.clientY - b.top - parseFloat(cs.paddingTop)) / lh);
  const col = +el.dataset.col + Math.floor((e.clientX - b.left - parseFloat(cs.paddingLeft)) / cw);
  if (liveSpan) { liveSpan.remove(); liveSpan = null; }
  inputBuf = ''; send({type:'input', value:'glk-mouse:' + row + ':' + col}); disableInput();
});
function renderUpper(lines, rev, attrs = [], pal = [], pics = []) {
  const up = $('upper');
  const coloured = attrs.some(a => /[^0]/.test(a));
  if (!lines.some(l => l.trim()) && !rev.some(r => r.includes('1')) && !coloured && !pics.length) { up.style.display = 'none'; up.innerHTML = ''; return; }
  upperKeys = lines.map((l, i) => { const c = l.search(/\S/); return c < 0 ? null : { col: c, key: (rev[i]?.[c] === '1' ? '1' : '0') + (attrs[i]?.[c] || '0') }; });
  // TADS banner pictures above the main text: over their cells (padding 6px 14px, one row = --lh em)
  const imgs = pics.map(p => {
    if (p.image) panelImgs[p.name] = p.image;
    return panelImgs[p.name] ? `<img class="uimg${p.fit ? ' fit' : ''}" src="${panelImgs[p.name]}" alt="" style="left:calc(14px + ${p.col}ch);top:calc(6px + ${p.row} * var(--lh) * 1em);width:${p.cols}ch;height:calc(${p.rows} * var(--lh) * 1em)">` : '';
  }).join('');
  up.innerHTML = imgs + gridRows(lines, rev, attrs, pal).map((h, i) => `<span class="ur" data-r="${i}">${h}</span>`).join('\n');
  up.querySelectorAll('.ur').forEach(el => el.classList.toggle('menu', menuHighlight(+el.dataset.r) >= 0));   // pointer cursor only over menu entries
  up.style.display = '';
}
function clearOut() { mainCursor=null; out.innerHTML=''; out.style.backgroundColor=''; liveSpan=null; inputBuf=''; gfxReset(); }
// Applies a server-pushed theme as inline CSS variables (overrides local theme).
function applyExternalTheme(css) {
  const r = document.documentElement.style;
  css.split(';').forEach(rule => {
    const [prop, val] = rule.split(':').map(s => s.trim());
    if (prop && val) r.setProperty(prop, val);
  });
}

// ── Controls ──────────────────────────────────────────────────────────────
saveBtn.addEventListener('click',()=>{
  if(!inputEnabled)return;
  // Show inject text in live span, then submit
  inputBuf='save'; updateLiveSpan(); setTimeout(()=>submitInput('save'),50);
});
restoreBtn.addEventListener('click',()=>{
  if(!inputEnabled)return;
  inputBuf='restore'; updateLiveSpan(); setTimeout(()=>submitInput('restore'),50);
});
// Back to the game carousel: ends the running game (unsaved progress is lost, like choosing another game)
$('library-btn').addEventListener('click',()=>{
  if(ws){ const s=ws; ws=null; s.close(); }   // ws=null first: the old socket's onclose then leaves the page alone
  curGame=null; stopAllSounds(); setInput(false); gameCtrls.classList.remove('on'); sl.textContent=S.ready||'Ready'; sr.textContent='';
  showOverlay();
});
restartBtn.addEventListener('click',()=>{
  // Canvas games: a changed font size needs a fresh connection (new layout); otherwise a normal in-place restart.
  if (gfxOn && gameFontPx && curFontPx() !== gameFontPx && curGame) { if (ws) { ws.close(); ws = null; } startGame(curGame); return; }
  // Canvas games keep canvas + picture cache: the server sends no new gfx-init and redraws cached pictures by hash only.
  if (gfxOn) { gctx.fillStyle = gfxBg; gctx.fillRect(0, 0, gfx.width, gfx.height); gfxClearLive(); } else clearOut();
  send({type:'command',action:'restart'});
});
settingsBtn.addEventListener('click',()=>showModal('settings-modal'));
// GAME folder in the file manager of the server machine (refused for other machines); new games show up
// when this window gets the focus back from the file manager
let gameFolderOpened = false;
$('ov-folder-btn').addEventListener('click', async () => {
  const r = await fetch('/open-game-folder', {method:'POST'}).catch(() => null);
  if (r && r.ok) gameFolderOpened = true;
  else $('ov-msg').textContent = S.openGameFolderLocalOnly || 'The GAME folder can only be opened on the computer Skald runs on.';
});
window.addEventListener('focus', () => { if (gameFolderOpened && !curGame) loadGames(); });
// unpack disk images and archives in GAME (server machine only): show the report, then read the game list again
$('ov-extract-btn').addEventListener('click', async () => {
  const rep = $('ov-report'), btn = $('ov-extract-btn');
  rep.style.display = 'none'; btn.disabled = true; extractBusy(true);
  const r = await fetch('/extract-images', {method:'POST'}).catch(() => null);
  extractBusy(false); btn.disabled = false; rep.style.display = '';
  if (r && r.ok) { rep.textContent = await r.text(); loadGames(); }
  else { rep.textContent = S.openGameFolderLocalOnly || 'Only possible from a browser on the computer Skald runs on.'; loadGames(); }
});
ovBtn.addEventListener('click',()=>startGame(ovSel.value));
ovSel.addEventListener('change',()=>selectCard(ovSel.value));

// About
$('about-btn').addEventListener('click', async () => {
  const body = $('about-body');
  body.innerHTML = '<div class="spinner" style="margin:18px auto"></div>';
  showModal('about-modal');
  try {
    const a = await fetch('/about').then(r => r.json());
    body.innerHTML =
      `<p style="margin-bottom:10px"><strong style="color:var(--accent);font-size:15px">${esc(a.name)}</strong></p>`+
      `<p style="margin-bottom:6px;color:var(--dim)">${esc(a.version)} &nbsp;&middot;&nbsp; ${esc(a.standard)}</p>`+
      `<hr style="border-color:var(--border);margin:10px 0">`+
      `<p style="color:var(--fg)">${esc(a.description)}</p>`;
  } catch {
    body.innerHTML = '<p style="color:var(--err)">Could not load about info.</p>';
  }
});
ovSel.addEventListener('keydown',e=>{if(e.key==='Enter')startGame(ovSel.value);});
playBtn.addEventListener('click',()=>{ if(ws){ws.close();ws=null;} startGame(gameSel.value); });
document.addEventListener('keydown',e=>{
  const modalOpen = [...document.querySelectorAll('.backdrop')].some(b => b.style.display!=='none');
  if (!modalOpen && overlay.style.display!=='none' && $('ov-car').style.display!=='none') {   // carousel keys (not while settings/about are open over it)
    if (e.key==='ArrowLeft')  { stepCard(-1); e.preventDefault(); return; }
    if (e.key==='ArrowRight') { stepCard(1);  e.preventDefault(); return; }
    if (e.key==='Enter' && ovSel.value) { startGame(ovSel.value); e.preventDefault(); return; }
  }
  if (e.key!=='Escape') return;
  if ($('save-modal').style.display!=='none')    {closeModal('save-modal');cancelDialog();return;}
  if ($('load-modal').style.display!=='none')    {closeModal('load-modal');cancelDialog();return;}
  if ($('settings-modal').style.display!=='none'){closeModal('settings-modal');return;}
  if ($('about-modal').style.display!=='none')   {closeModal('about-modal');return;}
  if (overlay.style.display==='none') showOverlay();
});

// ── Helpers ───────────────────────────────────────────────────────────────
function esc(s){ return s.replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/"/g,'&quot;').replace(/'/g,'&#39;'); }

// ── Boot ──────────────────────────────────────────────────────────────────
// Localisation: fetch /strings (optionally with ?lang=xx) and patch all
// hardcoded English labels so the UI matches the server/user language.
async function loadStrings(lang) {
  try {
    const url = lang ? `/strings?lang=${encodeURIComponent(lang)}` : '/strings';
    const s   = await fetch(url).then(r => r.json());
    applyStrings(s);
  } catch { /* keep defaults */ }
}
function applyStrings(s) {
  S = s;
  if (!ovSel.value && ovSel.options.length === 1) loadGames();   // list may have loaded before the translations
  // Header
  if (s.play)     $('play-btn').textContent      = '\u25B6 ' + s.play;
  if (s.settings) $('settings-btn').title = $('ov-settings-btn').title = s.settings;
  if (s.about)    $('about-btn').title    = $('ov-about-btn').title    = s.about;
  if (s.openGameFolder) $('ov-folder-btn').title = s.openGameFolder;
  if (s.extractImages) $('ov-extract-btn').title = s.extractImages;
  if (s.save)     { $('save-btn').title = s.save;     $('save-btn').innerHTML = '&#128190; ' + s.save; }
  if (s.load)     { $('restore-btn').title = s.load;  $('restore-btn').innerHTML = '&#128194; ' + s.load; }
  if (s.restart)  $('restart-btn').title           = s.restart;
  if (s.gameLibrary) { $('library-btn').title = s.gameLibrary; $('library-btn').innerHTML = '&#x25A6; ' + s.gameLibrary; }
  // Overlay
  if (s.selectGame) ovMsg.textContent              = carTrack.children.length ? s.selectGame : (s.noGamesFound || s.selectGame);
  if (s.startGame)  $('ov-btn').textContent         = s.startGame;
  // Modal titles
  const mhs = $('modal-h-settings'); if (mhs && s.settingsTitle) mhs.textContent = '\u2699\uFE0F ' + s.settingsTitle;
  const mha = $('modal-h-about');    if (mha && s.aboutTitle)    mha.textContent = '\u2139\uFE0F ' + s.aboutTitle;
  const mhsv = $('modal-h-save');    if (mhsv && s.saveTitle)   mhsv.textContent = '\uD83D\uDCBE ' + s.saveTitle;
  const mhl = $('modal-h-load');     if (mhl && s.loadTitle)    mhl.textContent = '\uD83D\uDCC2 ' + s.loadTitle;
  // Modal buttons
  const mcs = $('modal-close-settings'); if (mcs && s.closeBtn) mcs.textContent = s.closeBtn;
  const mca = $('modal-close-about');    if (mca && s.closeBtn) mca.textContent = s.closeBtn;
  const mccs = $('modal-cancel-save');   if (mccs && s.cancelBtn) mccs.textContent = s.cancelBtn;
  const mccl = $('modal-cancel-load');   if (mccl && s.cancelBtn) mccl.textContent = s.cancelBtn;
  const mok = $('save-ok');              if (mok  && s.saveBtn)   mok.textContent  = s.saveBtn;
  const mlok = $('load-ok');             if (mlok && s.loadBtn)   mlok.textContent = s.loadBtn;
  // Settings labels
  const lfs = $('lbl-font-size');  if (lfs && s.fontSize)   lfs.textContent = s.fontSize;
  const lf  = $('lbl-font');       if (lf  && s.font)       lf.textContent  = s.font;
  const lt  = $('lbl-theme');      if (lt  && s.theme)      lt.textContent  = s.theme;
  const ll  = $('lbl-language');   if (ll  && s.language)   ll.textContent  = s.language;
  const llh = $('lbl-line-height'); if (llh && s.lineHeight) llh.textContent = s.lineHeight;
  if (s.fontRestart) fontRestartText = s.fontRestart;
  const lsc = $('lbl-scaler');      if (lsc && s.scaler)     lsc.textContent = s.scaler;
  const lce = $('lbl-center');      if (lce && s.centerPictures) lce.textContent = s.centerPictures;
  const scDef = $('s-scaler').querySelector('option[value=""]'); if (scDef && s.scalerDefault) scDef.textContent = s.scalerDefault;
  const lsn = $('lbl-slot-name');  if (lsn && s.slotName)   lsn.textContent = s.slotName.replace(':','');
  // Status bar default text
  if (s.ready && sl.textContent === 'Ready') sl.textContent = s.ready;
  // System option in language selector
  const sysOpt = $('s-lang').querySelector('option[value=""]');
  if (sysOpt && s.langSystem) sysOpt.textContent = s.langSystem;
}
loadSettings();
loadGames().then(()=>{ if(ovSel.options.length===1&&ovSel.value) startGame(ovSel.value); });
fetch('/about').then(r=>r.json()).then(a=>{ $('ov-ver').textContent=a.version; }).catch(()=>{});   // Skald version under the carousel banner
const storedLang = localStorage.getItem('sk_lang') || '';
// ── V6 canvas renderer (gfx-init / gfx ops) ───────────────────────────────
const gfxWrap = $('gfxwrap'), gfxBox = $('gfxbox'), gfx = $('gfx'), gfxLive = $('gfx-live');
const gctx = gfx.getContext('2d', { willReadFrequently: true }), lctx = gfxLive.getContext('2d');
let gfxOn = false, gfxBg = '#000000', gfxCell = { w: 7, h: 17 }, gfxReq = null, gfxChain = Promise.resolve();
const gfxPics = {}, gfxPeek = {};   // gfxPeek: '@n' colour slots sampled from the canvas (os_peek_colour)
function gfxCol(c) { return c && c[0] === '@' ? (gfxPeek[c.slice(1)] || '#000000') : c; }
const GFX_PROP = '"Segoe UI", "Helvetica Neue", Arial, sans-serif', GFX_FIXED = 'Consolas, "Courier New", monospace', GFX_PX_DEFAULT = 13; let GFX_PX = 13, GFX_BASE = 13;
const gfxMet = { roman: [], bold: [], other: 7 };
function gfxDispatch(m) { gfxChain = gfxChain.then(() => handleMsg(m)).catch(e => console.error(e)); }
function gfxFit() {
  if (!gfxOn) return;
  const s = Math.min(gfxWrap.clientWidth / gfx.width, gfxWrap.clientHeight / gfx.height) || 1;
  gfxBox.style.width  = Math.floor(gfx.width  * s) + 'px';
  gfxBox.style.height = Math.floor(gfx.height * s) + 'px';
  gfx.style.width = gfxLive.style.width = '100%';
  gfx.style.height = gfxLive.style.height = '100%';
}
window.addEventListener('resize', gfxFit);
function gfxMeasure() {
  const c = document.createElement('canvas').getContext('2d');
  const mk = bold => { c.font = (bold ? 'bold ' : '') + GFX_PX + 'px ' + GFX_PROP; const a = []; for (let i = 32; i < 127; i++) a.push(Math.round(c.measureText(String.fromCharCode(i)).width)); return a; };
  gfxMet.roman = mk(false); gfxMet.bold = mk(true);
  c.font = GFX_PX + 'px ' + GFX_PROP; gfxMet.other = Math.max(1, Math.round(c.measureText('e').width));
}
function gfxInit(m) {
  gfx.width = gfxLive.width = m.width; gfx.height = gfxLive.height = m.height;
  gfxCell = { w: m.cellWidth, h: m.cellHeight };
  GFX_PX = GFX_BASE = Math.max(8, Math.round(GFX_PX_DEFAULT * m.cellHeight / 17));   // font follows the server's cell height (17 = 13px)
  gfxBg = m.bgColor; gctx.fillStyle = gfxBg; gctx.fillRect(0, 0, gfx.width, gfx.height);
  gfxOn = true; out.style.display = 'none'; gfxWrap.classList.add('on'); gfxFit();
  gfxMeasure(); send({ type: 'gfx-metrics', roman: gfxMet.roman, bold: gfxMet.bold, other: gfxMet.other });
}
function gfxReset() {
  gfxOn = false; gfxReq = null; gfxWrap.classList.remove('on'); out.style.display = ''; updateFontNote();
  for (const k in gfxPics) delete gfxPics[k];
  for (const k in gfxPeek) delete gfxPeek[k];
}
function gfxFont(style) {
  return (style & 4 ? 'italic ' : '') + (style & 2 ? 'bold ' : '') + GFX_PX + 'px ' + (style & 8 ? GFX_FIXED : GFX_PROP);
}
function gfxAdv(ch, style) {
  if (style & 24) return gfxCell.w;
  const c = ch.charCodeAt(0), t = style & 2 ? gfxMet.bold : gfxMet.roman;
  return c >= 32 && c <= 126 && t.length === 95 ? t[c - 32] : gfxMet.other;
}
// V6 font 3 (character graphics): WinFrotz GfxFont.bmp, chars 32..127, 8 bytes per glyph (bit 7 = left pixel, 1 = foreground).
const GFX_GLYPHS = '0000000000000000003070ff70300000000c0eff0e0c000001020408102040808040201008040201000000000000000000000000ff000000000000ff0000000008080808080808081010101010101010080808ff0000000000000000ff080808080808080f08080810101010f0101010101010101f0000000000001f10101010000000f80808080808080808f8000000101010101f2040808040201f10101010010204f80808080808080808f8040201ffffffffffffffffffffffffff000000000000fffffffffff8f8f8f8f8f8f8f81f1f1f1f1f1f1f1f080808ffffffffffffffffffff080808f8f8f8f8fff8f8f81f1f1f1fff1f1f1f1f1f1f1f1f0000000000001f1f1f1f1f000000f8f8f8f8f8f8f8f8f8f80000001f1f1f1f1f2040808040201f1f1f1f1f010204f8f8f8f8f8f8f8f8f8f80402010100000000000000000000000000000100000000000000808000000000000000ff0000000000000000000000000000ff8080808080808080010101010101010100ff00000000ff0000ff80808080ff0000ffc0c0c0c0ff0000ffe0e0e0e0ff0000fff0f0f0f0ff0000fff8f8f8f8ff0000fffcfcfcfcff0000fffefefefeff0000ffffffffffff0000010101010101000080808080808000814224181824428108080808ff080808183c7e181818180000181818187e3c18183c7e18187e3c18ff818181818181ff003c66061800180063765c6078666000786e637c636e7800001e1b1818d87800636377497763630063776b6b6363630049526468706060000063361c1c36630063534f6379656300303030303030300018187e997e1818006060786c67636300383c363030303000776b77636363630018d8783c1e1b1800716a64716a646000606063676f7b7300181818183c5adb007c63637c666363006063676f7b730300183c5a991818180070786c66636363007e037e0303037c00706c636c78606000db5a3c1818181800786452494f4949006063666c78606000e7c381e7e7e7e7ffffe7e7e7e781c3e7e7c381e7e781c3e7ffc399f9e7ffe7ff0000000000000000';
// Like WinFrotz WriteGfxSymbol: the 8x8 bitmap stretched to one cell (StretchBlt, BLACKONWHITE keeps foreground pixels when shrinking).
function gfxGlyph(c, x, y, w, h, code) {
  if (code < 32 || code > 127) return;
  const o = (code - 32) * 16, span = (d, n) => [Math.floor(d * 8 / n), Math.max(Math.floor(d * 8 / n) + 1, Math.floor((d + 1) * 8 / n))];
  for (let dy = 0; dy < h; dy++) {
    const [r0, r1] = span(dy, h);
    let bits = 0;
    for (let r = r0; r < r1; r++) bits |= parseInt(GFX_GLYPHS.substr(o + r * 2, 2), 16);
    if (!bits) continue;
    for (let dx = 0; dx < w; dx++) {
      const [s0, s1] = span(dx, w);
      let on = false;
      for (let s = s0; s < s1; s++) if (bits & (0x80 >> s)) on = true;
      if (!on) continue;
      let ex = dx + 1;   // extend the run
      while (ex < w) { const [t0, t1] = span(ex, w); let o2 = false; for (let s = t0; s < t1; s++) if (bits & (0x80 >> s)) o2 = true; if (!o2) break; ex++; }
      c.fillRect(x + dx, y + dy, ex - dx, 1); dx = ex;
    }
  }
}
function gfxText(c, x, y, style, fg, bg, text) {
  c.font = gfxFont(style); c.textBaseline = 'alphabetic'; fg = gfxCol(fg); bg = gfxCol(bg);
  for (let i = 0; i < text.length; i++) {
    const a = gfxAdv(text[i], style);
    if (bg) { c.fillStyle = bg; c.fillRect(x, y, a, gfxCell.h); }
    if (style & 16) { c.fillStyle = fg; gfxGlyph(c, x, y, a, gfxCell.h, text.charCodeAt(i)); }
    else if (text[i] !== ' ') { c.fillStyle = fg; c.fillText(text[i], x, y + GFX_BASE); }
    x += a;
  }
}
function gfxScroll(x, y, w, h, dy, color) {
  gctx.fillStyle = color;
  if (Math.abs(dy) >= h) { gctx.fillRect(x, y, w, h); return; }
  if (dy > 0) { gctx.putImageData(gctx.getImageData(x, y + dy, w, h - dy), x, y); gctx.fillRect(x, y + h - dy, w, dy); }
  else { const d = -dy; gctx.putImageData(gctx.getImageData(x, y, w, h - d), x, y + d); gctx.fillRect(x, y, w, d); }
}
let gfxShotN = 0, gfxShotTimer = 0;
const gfxShotOn = new URLSearchParams(location.search).has('shot');
function gfxShot(name) { if (!gfxOn) return; gfx.toBlob(b => fetch('/gfx-shot?name=' + (name || 'latest'), { method: 'POST', body: b })); }
function gfxAutoShot() { if (!gfxShotOn || !gfxOn) return; clearTimeout(gfxShotTimer); gfxShotTimer = setTimeout(() => { gfxShot('latest'); gfxShot('shot-' + (++gfxShotN)); }, 500); }
window.addEventListener('keydown', e => { if (e.key === 'F9') gfxShot('latest'); });function gfxMakePic(w, h, b64) {
  const bin = atob(b64), data = new Uint8ClampedArray(w * h * 4);
  for (let i = 0; i < data.length; i++) data[i] = bin.charCodeAt(i);
  const cv = document.createElement('canvas'); cv.width = w; cv.height = h;
  cv.getContext('2d').putImageData(new ImageData(data, w, h), 0, 0);
  return cv;
}
// WinFrotz keeps the pixelated look: integer scale = nearest; otherwise magnify by 2*ceil(scale) (nearest), then smooth down.
function gfxDrawPic(src, x, y, w, h) {
  if (!src) return;
  const sf = w / src.width, k = Number.isInteger(sf) ? 0 : 2 * Math.ceil(sf);
  if (!k) { gctx.imageSmoothingEnabled = false; gctx.drawImage(src, x, y, w, h); return; }
  const big = document.createElement('canvas'); big.width = src.width * k; big.height = src.height * k;
  const bc = big.getContext('2d'); bc.imageSmoothingEnabled = false; bc.drawImage(src, 0, 0, big.width, big.height);
  gctx.imageSmoothingEnabled = true; gctx.imageSmoothingQuality = 'high'; gctx.drawImage(big, x, y, w, h);
}async function gfxOps(ops) {
  for (const op of ops) {
    const p = op.split('\t');
    switch (p[0]) {
      case 'T': gfxText(gctx, +p[1], +p[2], +p[3], p[4], p[5], p.slice(6).join('\t')); break;
      case 'F': gctx.fillStyle = gfxCol(p[5]); gctx.fillRect(+p[1], +p[2], +p[3], +p[4]); break;
      case 'K': { const d = gctx.getImageData(+p[2], +p[3], 1, 1).data; gfxPeek[p[1]] = 'rgb(' + d[0] + ',' + d[1] + ',' + d[2] + ')'; break; }
      case 'S': gfxScroll(+p[1], +p[2], +p[3], +p[4], +p[5], gfxCol(p[6])); break;
      case 'P': gfxPics[p[1]] = gfxMakePic(+p[2], +p[3], p[4]); break;
      case 'D': gfxDrawPic(gfxPics[p[1]], +p[2], +p[3], +p[4], +p[5]); break;
    }
  }
}
function gfxClearLive() { lctx.clearRect(0, 0, gfxLive.width, gfxLive.height); }
function gfxDrawLive() {
  if (!gfxOn) return;
  gfxClearLive();
  if (!gfxReq || charMode) return;
  const r = gfxReq;
  let w = 0; for (const ch of inputBuf) w += gfxAdv(ch, r.style);
  if (inputBuf.length) gfxText(lctx, r.cursorX, r.cursorY, r.style, r.fgColor, r.bgColor, inputBuf);
  lctx.fillStyle = r.fgColor; lctx.fillRect(r.cursorX + w, r.cursorY + 1, 1, gfxCell.h - 2);
}
{ const g = new URLSearchParams(location.search).get('game'); if (g) setTimeout(() => startGame(g), 400); }
loadStrings(storedLang || null);
</script>
</body>
</html>
""";
}
