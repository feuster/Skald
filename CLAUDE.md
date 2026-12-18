# CLAUDE.md — Skald Interactive Fiction Interpreter

> Vollständige Projektspezifikation, Architekturentscheidungen, Implementierungsdetails,
> Bug-Historie und Umgebungs-Erkenntnisse des Skald-Projekts.
> Ein neuer Claude-Chat kann mit dieser Datei das Projekt vollständig neu aufnehmen,
> ohne vorherigen Konversationsverlauf zu kennen.

---

## 0. Sofort lesen: Kritische Umgebungs-Erkenntnis

### 0.0 Arthur.z6 vs. WinFrotz (Okt-Nov 2026)
- Start: `ClaudeTools\launch-arthur.ps1` (Trace + Automation-Port 5199). Neu: Socket-Befehl `KEY:<zeichen>` sendet Tasten OHNE Enter (`KEY: ` = Leertaste); erstes Zeichen nach Start wird oft verschluckt, ggf. wiederholen. Ablauf: Restore-Prompt `n`, dann Titelbilder per Leertaste.
- WinFrotz-Eingabe: nur `PostMessage(hwnd, WM_CHAR=0x0102, zeichen, 1)` an `(Get-Process Frotz).MainWindowHandle` funktioniert; SendKeys/Klick nicht. Frotz.exe vorher `Unblock-File`.
- **Arthur Bugs #123-#134 gefixt (Volltext: `CLAUDE_HISTORY.md`, "Ausgelagert 2026-11-08").** Kernlehren: Fenster `-3`/0xFFFD = aktives Fenster (#123); Bilder in Fenstern 2-7 aus absoluter Pixelposition + transparentem Padding (#123); Fenster-3-Meldungsbalken ueber Scroll-Region/DECSTBM, Balken nach `EraseWindow 3` neu malen (#128/#134); `PictureGamma` false fuer Arthur (#130); Statuszeile/Meldungsbalken invertiert (#132); Bild auf Bild ohne Randfuellung (#133); ZorkZero-Regressionen #124-#127 (Banner-Repaint, Sixel-Flatten, SGR nach Sixel, print_form). Debug: `SKALD_TRACE_WIN3=1` dumpt Instruktions-Trace nach `trace-win3*.txt` (danach loeschen, nicht committen).
- **Bugs #135-#139 gefixt (2026-11-08, Commits 51ad002 + 185ae5a):** #135 Arthur nutzt WinFrotz-Farben (Textfenster weiss auf schwarz, Statuszeile/Balken invers): `TerminalGraphicIO.BlackWhiteTheme` (in `TerminalApp` fuer Story `Arthur*` gesetzt; Setter ruft `ReapplyDefaultTheme()` + OSC 11, weil die Startfarben schon im Konstruktor festgelegt werden); ZorkZero bleibt Spielgrau 181. #136 `EraseWindow -1/-2` leert `_window7History` (nach `restart` blieb das alte Banner ueber dem Titelbild). #137 Rechts ausgerichteter Statustext: Reste des Vorgaengertexts links davon (`StSSt John's Day, Terce`) -> `_rightTextStart` pro Zeile in `TerminalApp`, die Luecke wird mit Leerzeichen ueberschrieben. #138 Randstreifen rechts vom Spielbereich in Fremdfarbe (~#1E1E1E) nach fettem Text + Scroll -> `BeforeBlockingRead` fuellt den Aussenbereich per `FillOutsideGameArea()` neu (Ursache nicht gefunden, Symptom behoben). #139 `DrawPicture`: x/y sind 16-Bit mit Vorzeichen (65342 = -194 bei groesseren Fenstern); Werte >= 0x8000 -> 1, vorher `OverflowException` in `PadTopLeft` (w*h*4) und Fatal-Abbruch.
- **Arthur WinFrotz-Abgleich (Stand 2026-11-08):** Titelbild, Churchyard, Church, Behind gravestone, Town square, Meldungsbalken und Zeitlimit-Ende (Prompt `UNDO, RESTORE, ...`) stimmen mit WinFrotz ueberein; bei vollem Textfenster sitzt der Prompt wie in WinFrotz auf der untersten Textzeile. **Erweitert (2026-11-08): auch Meadow-Route, Outside Merlin's cave (Merlin-Bild, blauer Rahmen) und Crystal cave (Kristallkugel-Bild, `get bag`, `look into crystal ball`) stimmen mit WinFrotz ueberein; Arthur-Durchspiel ab Merlin's cave weiter offen.** Headless-Test `ArthurWalkthroughTests` (Seed 1) spielt `src/Skald.Tests/Walkthroughs/Arthur_Commands.txt` bis hinter den Thron (Passwort; 2026-12-10 erweitert, Taverne bis Thronraum live gegen WinFrotz: Bilder/Rahmen/Farben/Statuszeile identisch). Weiter nur mit dem Passwort-Gedicht aus der Spielverpackung (Vers/Zeile zufaellig; Loesung: ifarchive `infocom/hints/solutions/arthur.txt`). Dabei behoben: zusaetzliche Leerzeile nach Raumueberschrift/"Time passes..." bei Bildwechsel -> Sixel-Bild endete auf der letzten Zeile des Scrollbereichs (Fenster-3-Balken darunter), Bug-#107-Zuschnitt prueft jetzt auch das Scrollbereich-Ende; Diagnose per `Arthur_Dump` (Env `ARTHUR_CMDS`, `ARTHUR_OUT`). Headless reicht EIN `yes` auf die Wartefrage. WinFrotz-Lehre: nach `hide behind stone`, `wait` kommen ZWEI Wartefragen, beide mit `yes` beantworten (`no` -> Zeitlimit-Ende), dann `get up` etc. Titelbild "2x leer" war nicht reproduzierbar (Start-Timing, `dotnet run` bis ~70 s).
- **Shogun.z6 WinFrotz-Abgleich (2026-11-10/11):** (1) GetEffectiveWidth: rechter Rand (RM) gilt relativ zur Fensterkante (GetWindowTextRightEdgeCol = (X-1+Width-RM)/fpw), nicht zur Bildschirmbreite. (2) EnsureTerminalSizeForPictures (in SetPictureReference): Terminalfenster per user32 auf >= 4x Reso (128x40) vergroessern, vor dem Header-Write; SKALD_NO_RESIZE=1 schaltet ab. (3) Seitenbild (top-anchored) Spalte aus exakter Pixelposition 
ound((X-1+x-1)/fpw); Replay-Paint der ersten Textzeile (PositionCursor, !topAnchored) loeschte Textzeile 1; Fenster-0-Bild liegt im Compose unter den Fenster-7-Saeulen. (4) ZSCII 11 (Satz-Leerzeichen) -> zwei Leerzeichen. (5) quit/inventory unbekannt: Wörterbuch-Encoder suchte nicht in A1 der Custom-Alphabet-Tabelle (Header 0x34, Shogun A1 = jqvxz...) -> ZsciiEncoder.EncodeForDictionary durchsucht A1 (Shift 4). (6) Statuszeile Score:/Moves:: V6 output_stream 3 muss beim Schliessen die Pixelbreite in Header 0x30 (H_LINE_WIDTH) schreiben (Zeichen x fpw); sonst Breite 0 und Label/Wert am selben x. Debug: SKALD_TRACE_OPS=1 loggt Opcodes (+Operandentypen, Store) solange Fenster 1 aktiv ist, SKALD_WATCH_VARS=83,102 loggt Aenderungen der Variablen (dezimal) mit PC; get_wind_prop und Tokenise stehen im IO-Trace. Offen: Newline-Interrupt setzt am Fensterende RM=2 (Text unter Bild), Statuszeile Moves: Hervorhebung, schwarzer Bildrahmen, linker Randstreifen, Kursiv.
- **Savegames/Durchspiel Arthur:** `save` schreibt immer `Arthur_autosave.qzl` (kein Slot) nach `src\Skald.Terminal\bin\Debug\net10.0\win-x64\SAVE\`; Restore: Spiel starten, am Startprompt `y` (erstes Zeichen wird verschluckt, wiederholen). Befehlsfolge: n, 3-4x Enter (Leerzeile an Socket), get torque, examine torque, examine crystal, hints off, wear torque | east, pray, west, hide behind stone, wait, yes (Frage) | get up, out, south, ask idiot about invisible knight, ask idiot about himself, thank floyd | west, west, southwest, northwest, northwest | north, get bag, look into crystal ball. Save/Restore live verifiziert (Behind gravestone, 2026-11-08). **Auf dieser Maschine fehlen** `ClaudeTools\saves\` (Slots 01-05 + README) sowie `wf-send.ps1`/`enter-send.ps1` — bei Bedarf neu aufbauen (WinFrotz-Eingabe: `PostMessage WM_CHAR`, s. oben).
- **Test-Werkzeug-Lehren (2026-11-08):** Screenshot: `C:\ai\Skald\ClaudeTools\Screenshot.exe --title "powershell" --onlyfile <png>` mit vollem Pfad (relativ ohne `.\` schlaegt still fehl); `zz-send.ps1 -Shot` findet nur den Titel `pwsh`. Skald sucht `GAME\` relativ zum Build-Ordner (`bin\Debug\net10.0\win-x64\GAME`); fehlt der Ordner, endet das Spiel sofort mit "Keine Story-Dateien" -> Story/Blorb dorthin kopieren. `wt.exe` deutet `;` im Argument als Trenner -> verzoegerten Start ueber eine temporaere `.ps1` (`Start-Sleep 10` + `launch-*.ps1`). Fenstergroesse NUR VOR dem Spielstart aendern (das Spiel liest sie beim Start; Resize mitten im Lauf verschiebt das Layout, stuerzt aber nicht mehr ab): `Windows-MCP:App mode=resize` braucht den Fenstertitel (bei `-Command`-Start `&`), alternativ user32 `MoveWindow`. `Windows-MCP:Scroll` kann 4 min haengen -> meiden. `dotnet build` per `Start-Process -Wait` und Port-Wartezeiten in getrennte Tool-Aufrufe aufteilen (Tool-Timeout).

**Es existieren MEHRERE Build-Artefakte auf der Festplatte, die NICHT automatisch mit dem
Quellcode synchron sind.** Wenn der Benutzer (Tester) meldet, dass Fixes "nicht wirken",
obwohl Build und Tests grün sind, ist die wahrscheinlichste Ursache, dass ein **veraltetes
Artefakt** ausgeführt wird, nicht der frisch gebaute Code. Bekannte Fundorte (Stand zuletzt
geprüft):

| Pfad | Inhalt | Zweck |
|---|---|---|
| `C:\AI\Skald\publish\skald.exe` | Self-contained Single-File Build | Manuell via `dotnet publish` erzeugt — **war zuletzt über einen Monat veraltet** |
| `C:\AI\Skald\dist\win-x64\skald.exe` | Self-contained Build | Vermutlich von einem CI-ähnlichen lokalen Skript — ebenfalls veraltet beobachtet |
| `C:\AI\Skald\release\` | MSI + AppImage (nicht versioniert, ~50 MB je Datei; Name `skald-<Version>-<git describe>-...`) | Gesamt: `.\build.ps1` (`-SkipAppImage` fuer nur Windows; laedt appimagetool nach `.tools\`). Einzeln: `installer\build-msi.ps1` (x64, publish ohne pdb nach `publish\`); AppImage per WSL-Debian: linux-x64 nach `publish\appimage-stage` cross-publishen, dann `SKIP_PUBLISH=1 installer/build-appimage.sh` (appimagetool + `--runtime-file`, Paket `file` installiert). AppImage braucht kein `libicu` mehr (seit 2026-12-10: Linux-Publish mit `InvariantGlobalization` + `PredefinedCulturesOnly=false` in `Skald.Terminal.csproj`, Bedingung `-r linux-*`; Systemsprache dann aus `LC_ALL`/`LC_MESSAGES`/`LANG` per `LocaleDetector.FromPosixLocale`, weil `CurrentUICulture` im Invariant-Modus immer invariant ist; in WSL mit per `unshare -m` + `mount --bind /dev/null` ausgeblendetem ICU geprueft: altes Build bricht ab, neues laeuft, Deutsch per LANG) |
| `C:\Program Files\Skald\` | MSI-Installation | Zuletzt geprüft: **nicht installiert** (Test-Path False) |

**Vorgehen bei "Fix wirkt nicht"-Meldungen:**
1. Zuerst klären: Wie genau startet/testet der Benutzer? (`dotnet run --project ...`,
   `publish\skald.exe` direkt, MSI-Installation, etc.) — im Zweifel **fragen**, nicht raten.
2. Mit dem PowerShell-MCP-Werkzeug (`Windows-MCP:PowerShell`) **selbst bauen, selbst starten,
   selbst per `Invoke-WebRequest` verifizieren** — siehe Abschnitt 0.1. Erst wenn der Server
   nachweislich korrekt antwortet, an Browser-Cache oder veraltete Artefakte denken.
3. **Browser-Cache:** `/`, `/play`, `/strings`, `/about` senden `Cache-Control: no-store`.
   Das wirkt aber erst NACH der ersten frischen Anfrage — eine bereits gecachte alte Version
   bleibt bestehen, bis der Benutzer einen Hard-Reload (Strg+Shift+R) macht oder den Cache leert.
4. **Port-Kollision:** `Program.cs` nutzt `FindFreePort(5000)` — falls Port 5000 von einem alten,
   noch laufenden `dotnet`-Prozess belegt ist, bindet der Server stillschweigend an einen
   anderen Port. Ein Browser-Tab mit fest verlinktem `localhost:5000` würde dann einen
   **Zombie-Prozess** treffen statt der neuen Instanz. Mit `Get-NetTCPConnection -State Listen`
   und `Get-Process dotnet` prüfen.


### 0.1 Verifikations-Workflow (PowerShell-MCP verfügbar)

Claude hat direkten `Windows-MCP:PowerShell`-Zugriff auf der Build-Maschine. **Vor jeder
Behauptung "der Fix funktioniert" sollte tatsächlich gebaut, gestartet und per HTTP verifiziert
werden** — nicht nur der Quellcode gelesen werden:

```powershell
# Bauen, Fehler sauber einsammeln (CLIXML-Progress-Stream-Rauschen vermeiden!)
$ProgressPreference='SilentlyContinue'
cd C:\AI\Skald
dotnet build Skald.sln > build.log 2>&1 ; "EXITCODE=$LASTEXITCODE"

# Server im Hintergrund starten, Logs in Dateien umleiten (sonst blockiert/timeoutet das Tool)
$p = Start-Process -FilePath "dotnet" `
  -ArgumentList "run","--project",".\src\Skald.Terminal\Skald.Terminal.csproj","--","--web","--port","5050" `
  -PassThru -RedirectStandardOutput "web-out.log" -RedirectStandardError "web-err.log"
Start-Sleep -Seconds 18
Get-Content web-out.log

# Verifizieren
Invoke-WebRequest -Uri "http://localhost:5050/" -MaximumRedirection 0 -ErrorAction SilentlyContinue
(Invoke-WebRequest -Uri "http://localhost:5050/strings?lang=de" -UseBasicParsing).Content
(Invoke-WebRequest -Uri "http://localhost:5050/play" -UseBasicParsing).Content -match "function loadStrings"

# Aufräumen
Stop-Process -Id $p.Id -Force
```

**Trace-/Log-Dateien (`*trace*.log`, `trace-*.txt`, `*-err.log`, Screenshots `q*.png` u.ä.) sofort löschen, sobald sie nicht mehr benötigt werden** — nicht im Repo liegen lassen.

**Nur eigene Skald-Prozesse beenden** (`Skald.exe` bzw. das dafür gestartete Testfenster, gezielt per PID/Fenstertitel). NIEMALS andere PowerShell-, pwsh- oder Terminal-Prozesse (z.B. alle `WindowsTerminal`) mit `Stop-Process` beenden — dort laufen fremde Sitzungen.

**Bekannte Tool-Eigenheiten:**
- **NIEMALS `&&` zum Verketten von PowerShell-Befehlen verwenden — das ist Bash-Syntax und in
  PowerShell ein Syntaxfehler.** Befehle IMMER mit `;` verketten (oder einfach mehrzeilig ohne
  Trenner). Falsch: `git add CLAUDE.md && git commit -m "..."`. Richtig:
  `git add CLAUDE.md ; git commit -m "..."` oder zwei separate Zeilen. Dieser Fehler ist bereits
  mehrfach passiert (auch in reinem Vorschlagstext ohne Tool-Ausführung) — vor jedem
  PowerShell-Befehl kurz auf `&&` prüfen, bevor er ausgegeben/ausgeführt wird.
- `Windows-MCP:PowerShell` kann gelegentlich mit "No result received... lokaler MCP-Server
  unresponsive" timeouten — meist transient, einfacher Befehl (`Get-Date`) zur Diagnose erneut
  versuchen. **Retry-Strategie: bis zu 3 Versuche mit je 3–5 Sekunden Pause zwischen den
  Versuchen** (`Start-Sleep -Seconds 3` oder einfach erneut aufrufen). Erst nach 3 erfolglosen
  Versuchen ist der MCP-Server als ausgefallen zu betrachten und dem Benutzer ein Neustart
  vorzuschlagen. "Tool not found"-Fehler statt Timeout bedeuten, der gesamte MCP-Server ist
  nicht registriert — dann sofort Neustart vorschlagen. Wenn es wiederholt hängt, dem Benutzer
  einen Neustart des lokalen MCP-Servers vorschlagen.
- Direktes Piping von `dotnet build` durch `Select-String` kann CLIXML-Progress-Stream-Müll statt
  echtem Output liefern. Workaround: `$ProgressPreference='SilentlyContinue'` setzen UND Output in
  eine Datei umleiten (`> build.log 2>&1`), danach die Datei lesen.
- Lang laufende Hintergrundprozesse (Web-Server) IMMER mit `-RedirectStandardOutput`/`-RedirectStandardError`
  in Dateien starten, nie direkt synchron im selben Aufruf laufen lassen — sonst blockiert/timeoutet
  das Tool, weil es auf das Prozessende wartet, das nie kommt.
- Bekannter API-Fallstrick: `IHostBuilder.ConfigureHostOptions` erwartet
  `Action<HostBuilderContext, HostOptions>` (zwei Parameter!), nicht `Action<HostOptions>`. Eine
  Lambda mit nur einem Parameter (`o => o.X = ...`) ist ein CS-Compile-Fehler, der den gesamten
  Build von `Skald.Terminal` zum Scheitern bringt — bereits einmal passiert, siehe Bug-Liste.
- `IHeaderDictionary` hat keine zuverlässig dokumentierten typisierten Properties wie `.CacheControl`
  in allen .NET-Versionen — den garantiert kompilierenden String-Indexer `Headers["Cache-Control"]`
  verwenden statt spekulativer typisierter Properties.
- **`git push` kann (besonders direkt nach Einrichtung/Änderung der Authentifizierung,
  z.B. Credential-Helper) im `Windows-MCP:PowerShell`-Tool timeouten, OHNE dass der Push
  fehlschlägt** — der Push lief server-seitig trotzdem durch, nur die Tool-Antwort kam nicht
  rechtzeitig zurück. NICHT den Push wiederholt blind erneut versuchen (Gefahr von Duplikat-
  Verwirrung), sondern erst mit `git fetch origin; git log origin/main --oneline -5` bzw.
  `git status` verifizieren, ob `origin/main` bereits den erwarteten Commit-Hash hat, bevor man
  `git push` erneut ausführt.


### 0.2 Git

`git` ist ueber die Kommandozeile verfuegbar (Version 2.54.0). Remote `origin` zeigt auf
`https://github.com/feuster/Skald.git`, Branch `main`. Fuer Diagnose bevorzugt gegenueber reinen
Dateizeitstempel-Vergleichen:

```powershell
cd C:\AI\Skald
git status              # unkommittierte Aenderungen
git log --oneline -10   # Commit-Historie
git diff HEAD -- src/   # exakte Aenderungen seit letztem Commit
```

**`.gitignore` existiert** (seit Commit `6507075`): deckt Standard-.NET/VS/Rider-Muell, `SAVE/`,
`DATA/`, `*.qzl`-Spielstaende, `testfiles/`, MSI-/WiX-Artefakte, `dist/win-x64/`+`publish/` und
`sdk/` ab. **`GAME/` ist seit 2026-12-09 nur lokal** (Benutzerwunsch, in `.gitignore`; frueher
versioniert, in der alten Git-Historie noch enthalten). Story-/Blorb-Dateien (und fremde `*_Walkthrough.txt`)
liegen nur auf dieser Maschine unter `C:\AI\Skald\GAME\` — NICHT loeschen. Die eigenen Befehlsdateien `*_Commands.txt` sind versioniert in `src/Skald.Tests/Walkthroughs/`. Spielabhaengige Tests
(Walkthroughs, RealStoryTests) ueberspringen still, wenn `GAME/` fehlt (frischer Klon/CI).

**Repo-Bereinigung (Commit `97ce655`) einmalig durchgefuehrt:** `git rm -r --cached .` +
Neuaufbau entfernte 8341 zuvor faelschlich getrackte Dateien (Build-Output, ein unbemerkter
kompletter vendorter .NET-SDK-Ordner `sdk/` mit 5738 Dateien). Volle Details, inkl. der genauen
Vorgehensweise und Verifikationsschritte: **CLAUDE_HISTORY.md, Abschnitt "Git-Repo-Bereinigung"**.
Die fruehere Git-Historie selbst enthaelt die Alt-Artefakte weiterhin, nur der aktuelle Stand
(HEAD) ist bereinigt.

**GitHub CLI verfuegbar:** `gh` 2.106 unter `C:\Program Files\GitHub CLI\gh.exe`, angemeldet als
`feuster` (Keyring, HTTPS). In manchen Shells nicht im PATH -> vollen Pfad nutzen
(`& 'C:\Program Files\GitHub CLI\gh.exe' ...`). Fuer Issues, PRs, CI-Status.

**PUSH-REGEL: NIEMALS ohne vorherige Nachfrage pushen** (`git push`, `gh pr create`, alles was
`origin` veraendert). Der Benutzer pusht in der Regel selbst. Committen nur auf Anweisung; danach
melden, wie viele Commits `origin/main` voraus sind, und den Push dem Benutzer ueberlassen.

### 0.2.1 Arbeiten mit Claude Code (statt Claude Desktop)

Das Projekt wurde bis 2026-12-08 in Claude Desktop mit Windows-MCP entwickelt. In Claude Code
(CLI) sind alle Workflows verfuegbar (am 2026-12-08 praktisch verifiziert: Terminal-Skald,
WinFrotz, Web-Client, je Start + Eingabe + Screenshot). Ersetzungen fuer die `Windows-MCP:*`-
Verweise in diesem Dokument:

| Claude Desktop | Claude Code |
|---|---|
| `Windows-MCP:PowerShell` | eingebautes PowerShell-Tool (Bash-Tool fuer POSIX) |
| `Windows-MCP:FileSystem` / `Filesystem:*` | Read / Edit / Write / Grep / Glob |
| `Windows-MCP:App mode=resize` | Groesse beim Start: `wt.exe -w new --size 140,40 ...`; spaeter user32 `MoveWindow` |
| Screenshot ansehen | `ClaudeTools\Screenshot.exe --title "<Titel>" --onlyfile <voller Pfad>.png`, PNG dann mit Read oeffnen |

- **Terminal-Skald:** temporaere `.ps1` (Fenstertitel `pwsh` setzen, `$env:SKALD_AUTOMATION_PORT="5199"`,
  `Set-Location bin\Debug\net10.0\win-x64`, `.\Skald.exe --story <Datei>`), Start per
  `Start-Process wt.exe -ArgumentList '-w','new','--size','140,40','pwsh','-NoProfile','-File',<ps1>`.
  Direkt `Skald.exe` statt `dotnet run` startet in Sekunden. Steuerung per TCP 5199 (Zeile ->
  `OK ...`, `SCREENDUMP` -> Bildschirmtext). PID merken und gezielt beenden.
- **WinFrotz:** `Start-Process ClaudeTools\WindowsFrotz\Frotz.exe <Story> -PassThru`, Eingabe per
  `PostMessage WM_CHAR` (`wf-lib.ps1`), Screenshot mit Titel `Windows Frotz`.
- **Web-Client:** Server mit `SKALD_WEBGFX_DEBUG=<Ordner>` starten (sonst kein `/gfx-cmd`, Eingaben
  aus `pw-web.js` gehen ins Leere und es kommen 404-Fehler), dann `node ClaudeTools\pw-web.js <Spiel> <outdir> "cmd;;cmd"`.
  Playwright liegt global unter `%APPDATA%\npm\node_modules\@playwright\cli`.
- **Python/PIL:** Default-`python` (3.15) hat kein Pillow -> `py -3.13` (Pillow 12.2) fuer Bildvergleiche.
- **Temporaere Dateien** (Startskripte, PIDs, Screenshots) in den Session-Scratchpad legen, nicht ins Repo.
- `ClaudeTools\wf-live.ps1`: Default-Pfade zeigen auf das geloeschte `webshots\sg5` -> `-Q`/`-Out` angeben.

### 0.2.2 Qwen als Berater (lokales Ollama)

Lokal laeuft Ollama (`http://localhost:11434`). **Ausschliesslich das Modell `qwen3-dotnet10` verwenden**
(Benutzervorgabe 2026-12-11; die anderen installierten Modelle gemma4, qwen3-coder, qwen3.8 NICHT nutzen).
Qwen bei geeigneten Aufgaben konsultieren: unabhaengige Code-Reviews, Fehleranalyse,
Pruefung von Implementierungsvorschlaegen, alternative Loesungsansaetze, Analyse groesserer Codebereiche.

**Regeln:**
1. Claude bleibt der Haupt-Agent.
2. Qwen wird bei geeigneten Aufgaben konsultiert.
3. Qwen den notwendigen Kontext mitgeben (Code, Diff, Fehlermeldung im Prompt).
4. Antworten von Qwen kritisch bewerten.
5. Vorschlaege nicht ungeprueft uebernehmen (gegen Code, Build und Tests pruefen).
6. Claude entscheidet ueber die endgueltige Umsetzung.
7. Qwen darf keine Aenderungen am Projekt eigenstaendig durchfuehren (nur Text rein, Text raus).

**Aufruf:** `ClaudeTools\ask-qwen.ps1 -PromptFile <datei> [-NumCtx 32768]` (Modell fest `qwen3-dotnet10`;
HTTP-API, `stream=false`, `temperature 0.2`; Prompt-Datei im Scratchpad). Interaktiv: `ollama run qwen3-dotnet10`.
Dem Benutzer jeweils melden, was Qwen meinte und wie Claude es bewertet.

**Ollama selbst starten (erlaubt, ohne Rueckfrage):** Vor dem Aufruf pruefen, ob Ollama laeuft
(`Invoke-WebRequest http://localhost:11434/api/tags -UseBasicParsing -TimeoutSec 3`). Antwortet es nicht,
Claude startet es selbstaendig mit `ollama run qwen3-dotnet10`, und zwar im Hintergrund, damit das Tool nicht
blockiert: `Start-Process ollama -ArgumentList 'run','qwen3-dotnet10' -WindowStyle Hidden`. Danach bis ca. 30 s
warten, bis `/api/tags` antwortet, dann `ask-qwen.ps1` aufrufen.

---

### 0.3 AKTUELLER STAND — HIER ZUERST LESEN

**Level 9 (seit 2026-12-16, committet):** `src/Skald.Level9` = C#-Port von Kinders `level9.c` 5.3 (GPL-2.0-or-later, eigene `COPYING`; Quellen github.com/DavidKinder/Level9, Spezifikation v1 github.com/ajgbarnes/level9 nur Recherche, ohne Lizenz). `Level9Interpreter` (Load/Run/Gfx-Teile, Speicher = ein Byte-Array: Listenbereich vorn, Spieldatei ab FileBase) + `ILevel9Host`; `Level9Machine` = Adapter auf `IZMachineIO` (Endungen `.l9`/`.sna`, Slots `SAVE\<spiel>_<slot>.l9sav`, Terminal `PlayLevel9Async`, Web `CreateMachine`, `/saves`). Tests `Level9TestSuiteTests` = l9test.c nachgebaut (76 Spalten, `#play`), vergleicht mit `Walkthroughs/Level9/ref`; Spiele lokal `GAME\Level9\BBC\*.l9` (aus ajgbarnes `roms`; Dungeon = `Dungeo1[0x80..0x380)` + `Dungeo2`, weil der Lader 3 Seiten vor das Spiel kopiert), weitere Testsuite-Spiele als `GAME\Level9\TestSuite\<skript>.dat`. Vor `#seed` nutzt die Referenz die Uhr -> Test setzt Seed 42 (Seed 1: Wolfsrudel sofort in Adventure Quest). Lehre: Lade-Thread mit 256 MB Stack liess den Testhost in der vollen Suite abstuerzen (0xC0000005) -> 16 MB. Live geprueft: Terminal (Colossal Adventure, save/restore/quit) und Web (Snowball, Speichern-Dialog). Strichgrafik (2026-12-16): `LineCanvas` (4 Farben, Linie nur auf colour2, Flood-Fill, Palette wirkt nachtraeglich, PNG 640 px breit) -> `Level9Machine.OnPicture` beim Warten auf Eingabe, Bild vor der Prompt-Zeile (Terminal Sixel + MakeRoom, Web `picture`); getestet mit `GAME\Level9\Jewels of Darkness (Amiga)\*.l9/.pic` (aus ADF: gamedata.dat/picture.dat) und `Silicon Dreams (CPC)` (aus DSK: COMPLE6x/PIC4x), Test `LineGraphicsGames_DrawPictures` (Dump `LEVEL9_PICDIR`). Extraktoren nur im Scratchpad (`tools\adf.py`, `cpcdsk.py`, `d64.py`, `msxcas.py`). Red Moon: C64-Fassung (gecrackt/gepackt) vom Benutzer entfernt (2026-12-16); dafuer Spectrum GAME\Level9\Red Moon\redmoon.sna (V3, Strichgrafik in der Spieldatei) + edmoon.png (Titelbild) + RedMoon.tzx (Band, nicht gelesen): Text gleich der Referenz Level9.exe, Strichgrafik im Web geprueft (Level9_Dump braucht in LEVEL9_GAME einen absoluten Pfad), Worm MSX-Band: Chunks zusammengesetzt, aber nicht erkannt. Behoben: `x += f(ref x)` wertet in C# das alte x aus (C: erst f) -> findmsgequiv/V2-Meldungen falsch, V3-Eingabe brach ab bzw. hing. `SKALD_L9_DEBUG=1` haengt den Stacktrace an "access outside the game data". **Bitmaps (2026-12-16):** `Level9Bitmap.cs` = Port von `bitmap.c` (alle Formate: PC1/PC2/Amiga/ST1/ST2/Mac/C64/BBC/CPC; Dateien im Spielordner, Namen ohne Gross-/Kleinschreibung), `Level9Machine.ShowBitmap` -> PNG per `LineCanvas.Png` beim Warten auf Eingabe, unveraendert neu gezeichnetes Bild wird nicht erneut gesendet (V4 zeichnet jeden Zug). `gamedat1.dat` gilt als Spieldatei (GameLibrary + `IsLevel9File`), Spielname = Ordnername (`Level9Machine.GameName`, auch fuer Spielstaende). Getestet: Knight Orc DOS + Gnome Ranger DOS (PC1) und Time and Magik DOS (PC2, Titel 318x173) per Theorie `BitmapGame_PcDos_ShowsPictures` (Gnome Ranger zeigt wie die Referenz kein Titelbild, nach `n` bleibt dasselbe Bild); README-Screenshots `terminal-{gnomeranger,timeandmagik,redmoon}.png` (Windows Terminal 140x40, Titel `skaldshot`, auf 1000 px verkleinert per `py -3.13` ohne `-I`); frueher nur Knight Orc DOS (PC1; Test `BitmapGame_KnightOrcDos_ShowsPictures`, Dump `LEVEL9_PICDIR`/`LEVEL9_CMDS`) + synthetischer PC1-Test; live Terminal + Web ok (Titel, Raumbild mit Rahmen). Bild VOR dem Prompt: der Interpreter ruft `Flush` vor der Eingabe -> `Level9Machine.Flush` zeigt zuerst das Bild (`ShowPicture`), Zeilenende/200-Zeichen-Puffer nur `FlushText` (Web zeigte das Bild sonst nach "What now?"). **GAME-Ordner oeffnen (2026-12-16):** Terminal-Spielauswahl hat `[GAME-Ordner oeffnen]` (liest Liste neu) und `<- Zurueck`, Liste auch bei nur einem Spiel; Web: Knopf `ov-folder-btn` im Overlay -> `POST /open-game-folder` (nur Loopback, sonst 403 + Hinweis), Liste neu bei Fensterfokus; `TerminalApp.OpenFolder` jetzt internal. Live geprueft (Web-Knopf oeffnet Explorer; Terminal-Liste beginnt mit `[GAME-Ordner oeffnen]`, letzter Eintrag `<- Zurueck`). **Referenz:** `ClaudeTools\Level9\Level9.exe` (Windows-Level9 von Kinder, GPL, COPYING + Level9.chm daneben; Start mit Spieldatei als Argument, Eingabe per `WScript.Shell` AppActivate(pid)+SendKeys, Screenshot-Titel `Level9`). Knight Orc DOS dagegen verglichen (2026-12-16): Titel- und Raumbild (Rahmen + Ritter) farb- und inhaltsgleich, Text gleich; die Referenz schneidet das 320x200-Titelbild auf ihr festes Bildfeld zu (ohne Schriftzug), Skald zeigt es ganz. Mehrteilige Spiele (2026-12-16): Time and Magik laedt nach Wahl 2/3 GAMEDAT2/3.DAT, Text und Bilder gleich der Referenz (Standuhr schon beim Auswahl-Prompt, Teil 3 zeigt dort wie die Referenz ein Sumpfbild), Test `MultiPartGame_TimeAndMagik_LoadsLaterParts`. Offen: andere Bitmap-Formate ohne Dateien ungetestet, Spectrum-`.sna`/v2-v4-Spiele mangels Dateien ungetestet.

**Blorb direkt + set_true_colour (2026-12-18, nicht committet):** `.zblorb` ist Story-Endung (`GameLibrary.StoryExtensions`, `BlorbPath` = die Datei selbst als Ressourcen-Blorb, `BlorbResourceMap.ExtractStory/ReadStoryFile` liest den ZCOD-Chunk; liegt daneben ein entpacktes `.zN`, erscheint nur dieses). Lose `.zblorb` meldet `ImageExtractor` nicht mehr (nur noch in Archiven). `set_true_colour` (Ext 0x0D) dekodiert 15-Bit-RGB (`Op_SetTrueColour`; 0 = Schwarz, negativ = Standard; kein Fenster-Tracking). Inform-7-Testspiele jetzt in `GAME\Inform7` (BlueLacuna, CounterfeitMonkey-11, Superluminal_Vagrant_Twin, alle `.gblorb`).

**Glulx Phase 3 erledigt (2026-12-18, committet 1152445):** `GlkHost` (Glk 0.7.6 auf `IZMachineIO`, ohne Grafik/Sound), Tests `GlkTests` (19) + `GlulxRealGameTests`; **Glulxercise (`GAME\\Glulx\\UnitTests\\glulxercise.ulx`, von eblong.com, nur lokal) laeuft komplett: alle 62 Tests bestanden** (Test `Glulxercise_AllTestsPass`). **Phase 4 erledigt (2026-12-18, committet fbd7ade):** `GlulxMachine`-Adapter, Terminal (`PlayGlulxAsync`) + Web, Slotdialoge, `SAVE\\<spiel>_<slot>.glksav`, Titelbild aus Blorb-`Fspc` (`BlorbResourceMap.ReadCover`); Web live geprueft, Terminal nicht. **Phase 5 erledigt (2026-12-18):** `GlulxWalkthroughTests` (Superluminal, Counterfeit Monkey, Blue Lacuna, je kurze Befehlsdatei), README/CHANGELOG/GAMES.md; Gargoyle (`ClaudeTools\\Gargoyle`) stichprobenartig verglichen (Superluminal, Counterfeit Monkey: Text und Statuszeile gleich; Gargoyle hat zusaetzlich Grafikfenster/Karte + Beschreibungsdialog); **TODO (Unterschiede zu Gargoyle, Liste in `docs/Glulx-Plan.md`; erledigt 2026-12-18, nicht committet: Grafikfenster + Bilder per `GlkGraphics.cs`/`GlkImage`/`GlulxMachine.OnPicture` (Karte von Counterfeit Monkey in Terminal und Web live ok, virtuelle Zelle 10x20 px, Bild vor der Prompt-Zeile), `IFmd`-Titel/Autor unter dem Titelbild (`BlorbResourceMap.ReadMeta`); Farben (Stilhinweise TextColor/BackColor, Blue Lacuna; gelten wie in der Glk-Spec und in Gargoyle nur fuer danach geoeffnete Fenster: `GlkWindow.Hints` = Kopie beim Oeffnen, sonst malte Counterfeit Monkey weisse Textstreifen auf schwarzem Grund; Terminal-Theme bleibt Skalds eigenes, Gargoyle-Dark ist #31363b/#e7e8e9; offen: Hinweiszeile "You can find out more..." ist in Gargoyle gedaempft grau, in Skald nicht, Ursache unklar; vom Spiel geschriebene `*.glkdata` sind per `.gitignore` ausgeschlossen), Zeitgeber waehrend Zeileneingabe, weitere Textpuffer, Sound (`GlkSound.cs`) und Hyperlinks (nur Web) ebenfalls 2026-12-18 (Sound/Links nur per Unit-Test, kein lokales Spiel nutzt sie); Blue-Lacuna-Menue: Terminal-Wrap nach `EraseWindow(0)` behoben (`_column` zurueckgesetzt); Marke auf Leerzeilen = Spiellogik, in Gargoyle identisch; offen:** "more"-Blaettern pruefen (Gargoyle blaettert das Menue ebenfalls), Gitterfenster unten/seitlich, Mausereignisse, Blue Lacuna/Raum-fuer-Raum-Vergleich, volle Durchspiele, Grafik-/Sound-Fenster und Hyperlinks (Glk). Unit-Test-Spiele von eblong.com (`GAME\\Glulx\\UnitTests`, Ordner `GAME\\Glulx`, `GAME\\TADS` und `GAME\\Inform7` seit 2026-12-18 auf Benutzerwunsch per `git add -f` im Repo (frei verfuegbare moderne IF-Spiele; nicht frei und nur lokal bleiben Original-Infocom, Magnetic Scrolls und Level 9), Test `UnitTestGame_ChecksItself`: unicasetest, resstreamtest, startsavetest, externalfile, extbinaryfile, discardundotest, windowtest) pruefen sich selbst; noch nicht ausgewertet fuer die offenen TODOs: windowtest (Fenster seitlich/unten), imagetest (Bild-Umfluss), inputeventtest (Maus), siehe `docs/Glulx-Plan.md`. Test-Falle: ueberzaehlige Tasten in MockIO (`EndWhenInputEmpty`) lassen Spiele mit leeren Zeilen endlos laufen. Dump: Env `GLULX_GAME`/`GLULX_CMDS`/`GLULX_KEYS`/`GLULX_OUT`. **Glulx Phase 2 erledigt (2026-12-18, committet a301d9d):** `src/Skald.Glulx` = VM (Clean-Room nach `docs\Glulx-Spec.md`, alle Opcodes inkl. Float/Double, Strings E0/E1/E2 + Filter-IO, Heap, Undo, Quetzal-Save, `IGlkHost` fuer Glk-Aufrufe); Tests `GlulxVmTests` (30) + `GlulxRealGameTests` (BlueLacuna, CounterfeitMonkey, Superluminal laufen bis zur ersten Eingabe). (Phase 3 siehe oben.) Tests: 864 gruen.

**TODO Inform 7 / Glulx (Plan zuerst, Benutzerauftrag 2026-12-18):** Skald kann nur Z-Machine; Glulx (`.ulx`/`.gblorb`, seit ca. 2010 Inform-7-Standard) fehlt: keine VM, keine Glk-Schicht, Blorb ohne `GLUL`/`IFmd`/`Fspc`/`Loop`. Plan (Phasen: 1 Blorb/Erkennung, 2 Glulx-VM als `Skald.Glulx` Clean-Room wie `Skald.Tads`, 3 Glk auf `IZMachineIO`, 4 Adapter + Terminal/Web, 5 Abnahme mit den 3 Spielen; je Phase Pflicht-Unit-Tests) steht in `docs\Glulx-Plan.md` (vom Benutzer freigegeben 2026-12-18, Phase 1 erledigt 2026-12-18, nicht committet: `.ulx`/`.gblorb` in `StoryExtensions` (`GameLibrary.IsBlorbStory`), `BlorbResourceMap` liest GLUL (`ExtractStory`), `IFmd` (`Metadata`), `Fspc` (`Frontispiece`), `Loop` (`Loops`), `IsGlulx`; Terminal/Web melden "Glulx noch nicht unterstuetzt" (`Error.GlulxNotSupported`) statt Abbruch; `Plte` bewusst nicht gelesen (Skald rendert Truecolor). Die 3 echten gblorb haben GLUL/IFmd/Fspc/RIdx, Bilder JPEG bzw. PNG. Phase 2 offen). Spec-Kopien im Repo: `docs\specs\{Glulx-Spec,Glk-Spec,Blorb-Spec,Glulx-Inform-Tech}.md` (Quelle iftechfoundation/ifarchive-if-specs, CC BY-NC-SA, nur Referenz, nicht in Binaries/Setups). Weiter offen: Inform-7-Z8-Spiele (Bureaucrocy, Lunar Base 1) nur bis zum ersten Raum gespielt, nicht gegen WinFrotz verglichen.

**TODO Images durchsuchen und entpacken (Plan 2026-12-16, Benutzerauftrag):** generische Funktion, die unbekannte Dateien in GAME untersucht: Schritt 1 Container erkennen (Magic Bytes/Groesse, nicht Endung) und Dateien herausholen, verschachtelt (ZIP in ZIP usw.); Schritt 2 Spielformat erkennen (Level 9 per Lader-Scan, Z-Machine-Header inkl. Rohdaten auf Infocom-Disks, Magnetic `MaSc`, TADS `T3-image`, Blorb). Originale nie aendern, Ziel `GAME/_extracted/<Image>/` (Begleitdateien unter Originalnamen), Pfade saeubern (Zip-Slip), Groessen begrenzen. **Phase 1 erledigt (2026-12-16, Commit 161ce93):** `src/Skald.Terminal/ImageExtractor.cs` (`Run(gameDir)` -> Bericht je Image; Container per Magic/Groesse: ZIP, ADF 901120/1802240+`DOS`, CPC-DSK `MV - CPC`/`EXTENDED`, D64 nach Groesse, BBC-DFS nur `.ssd` (keine Magic; `.dsd` nicht); verschachtelt bis Tiefe 4, max. 64 MB je Datei/256 MB je Image; Spiel: Magnetic/T3/Z-Machine (Laenge+Pruefsumme, V3-6/8)/Level 9 per `Level9Interpreter.FindGame` (neu, gleiche Suche wie der Lader); Spiel ohne listbare Endung bekommt eine Kopie `<image>.<ext>` (einziges Spiel) bzw. `<datei>.<ext>`; `gamedat2-9.dat` zaehlen nicht als eigenes Spiel). Terminal: zweiter Eintrag der Spielauswahl `[Disk-Images und Archive entpacken]` (`TerminalApp.ExtractImages`). Tests `ImageExtractorTests` (verschachteltes ZIP, Zip-Slip, Pruefsumme; echte Images in Temp-Ordner kopiert, Level-9-Spiele werden geladen und zeigen ihren Begruessungstext): Jewels ADF (3 Spiele), Silicon Dreams DSK (3), Lords of Time SSD (V1, bisher nicht spielbar), mythall.zip (Magnetic), Red Moon D64 ohne Spiel (Image inzwischen entfernt, Testfall ueberspringt), Worm CAS "nicht unterstuetzt". **Phase 2 erledigt (2026-12-16, Commit 161ce93):** Dubletten: Z-Machine-Schluessel = Version + Release + Serial + Pruefsumme (Benutzervorgabe: andere Serial = andere Spielversion, Padding egal), sonst SHA-256; bekannt = alle Story-Dateien in GAME (auch `_extracted`) + was im selben Lauf entpackt wurde; Image nur mit bekannten Spielen -> nichts geschrieben, Bericht "schon vorhanden: <pfad>". Infocom-Rohdaten (`RawStory`, Header an 128-Byte-Schritten mit Serial aus Ziffern, Laenge + Pruefsumme): C64 = 17 Sektoren/Spur ab Spur 1, Spur 17 ausgelassen, Spur 18 ab Sektor 2 (an Infidel + LGOP per Seitenvergleich mit der Referenz-Story ermittelt); Apple II `.dsk` 140 KB = physische Reihenfolge (physischer Sektor p = DOS-Sektor dos[p]); CPC = Sektoren nach ID; Atari `.atr` = 16-Byte-Kopf weg, Seite A + Seite B (`SiblingName`: side A->B, disk 1->2), Teilungspunkt per Pruefsumme (LGOP: 144 Seiten auf A); `.st`/Mac `.dsk`/`.img` linear. GZIP-Container. Level 9: Strichgrafik `picture.dat` bzw. Datei mit "pic" und gleichem Endbuchstaben (COMPLE6A <-> PIC4A) -> `<spiel>.pic`; Name `gamedata`/`story` -> Ordnername. Web: Knopf `ov-extract-btn` -> `POST /extract-images` (nur Loopback, Bericht als Text in `#ov-report`, danach Spieleliste neu); Bericht-Zeilen gemeinsam per `ImageExtractor.ReportLines`. Probelauf auf KOPIE von GAME (188 MB, 8,5 s): 6 neue Spiele (Infidel r22, Witness r22, Deadline r27, AMFV r79 von der Amiga-Sammeldisk, LGOP Apple r50/860711, Lords of Time BBC), alle Magnetic/Level-9-Archive als vorhanden erkannt; LGOP Apple + AMFV im Web gespielt. Kein Fund (korrekt): gecrackte Apple-LGOP `[cr Coast to Coast]`, Lords of Time `[B.TIME]`-Varianten, Red Moon, Magnetic `*_hq`/`_alt`-ZIPs (nur Grafik), Atari-ZIPs mit nur einer Seite. Im echten GAME NICHT ausgefuehrt. Ordner `__MACOSX` und Ordner mit `.` am Anfang werden immer ignoriert (Benutzervorgabe 2026-12-16; `GameLibrary.InIgnoredFolder`, gilt fuer Spieleliste, Image-Suche und ZIP-Eintraege; vorher stand `TADS/Prince Quisborne/__MACOSX/PQ/._PrinceQuisborne` als Spiel in der Liste). **Phase 3 erledigt (2026-12-16, committet):** Einstellung `autoExtractImages` (config.json, Standard aus; Terminal-Einstellungen vorletzter Eintrag "Images autom. entpacken"); `ImageExtractor.Run(gameDir, onlyNew: true)` beim Oeffnen der Terminal-Spielauswahl (Bericht nur wenn etwas neu war, dann Taste) und bei `GET /games` im Web (ohne Bericht). Merker `_extracted/.done` = je gelesenem Image (auch ohne Spiel, auch zweite Seiten) Zeile `pfad<TAB>groesse<TAB>aenderungszeit` statt Hash (Hash wuerde bei jedem Start alle Images lesen); manueller Lauf liest immer alles und schreibt den Merker ebenfalls; nichts Neues -> nur Verzeichnis-Scan + 16 Byte je Nicht-Story-Datei, die Spiele werden dann nicht gelesen. Automatik entpackt dieselben Faelle wie der manuelle Lauf (jeder Fund ist per Pruefsumme bzw. Lader-Scan bestaetigt, Dubletten werden uebersprungen); im Automatikmodus kein Bericht fuer nicht unterstuetzte Formate. `lock` gegen gleichzeitige Laeufe (Web-Anfragen). Test `Automatic_OnlyNewOrChangedImages_NoReportForUnsupported`. Wartehinweis: Terminal Spectre-Spinner (`TerminalApp.RunExtractor`, manuell + automatisch), Web Overlay-Spinner + Text `Extract.Busy` (Knopf sofort, Spieleliste erst nach 300 ms, damit es nicht flackert; Knopf waehrenddessen gesperrt; Web live geprueft). Blorb (2026-12-16): `FORM`+`IFRS` mit `ZCOD`-Chunk -> `<stem>.z<v>` + Blorb als `<stem>.blb` daneben (lose `.zblorb` in GAME und in Archiven; Inhalt nie erneut entpackt); Blorb ohne Story (Arthur.blb usw., V6-Begleitdateien) bleibt unveraendert und erscheint nicht im Bericht; GLUL (Glulx) uebersprungen. Test `Blorb_StoryUnpackedWithBlbNextToIt_ResourceBlorbLeftAlone`; echte Spiele in GAME (lose): `Bureaucrocy.zblorb` (Z8 r4), `Eden.zblorb` (Z5 r1), `Lunar Base 1.zblorb` (Z8 r1) auf Kopie entpackt; WinFrotz zeigt mit der `.blb` daneben den Cover-Dialog. Dabei behoben: `pull` lief fuer V8 in der V6-Form (mit Speicher-Byte, Bedingung `Version >= 6` statt `== 6`) -> Inform-7-.z8-Spiele brachen mit "Unknown opcode"/"Local variable out of range" ab (Test `Op_Pull_V8_IsTheV5Form_NoStoreByte`); danach alle drei bis zum ersten Raum gespielt (headless per `Opening_Dump`, Eden im Web). Baender (CAS/TAP) weiter nur bei Bedarf. Grenzen: Kopierschutz/Packer, Magnetic-Originaldisks (verschluesselt) nicht generisch loesbar. Vorlagen: Skripte `adf.py`, `cpcdsk.py`, `d64.py`, `msxcas.py` (alter Scratchpad, werden nach C# portiert).

**TADS 3 (seit 2026-12-11, NICHT committet):** `src/Skald.Tads` = eigene T3-VM in C# (MIT, Clean-Room: TADS-Referenzquelltext (frobtads) und Header nur als Recherche lesen, nie Code kopieren; TADS 2 ausgeschlossen). Dateien: `T3Image.cs` (Image-Loader), `T3Vm.cs` (Kern, Opcodes, Loader, `New`, Operator-Overloading per Symbol `operator x`), `T3Vm.Builtins.cs` (Funktionssets t3vm/tads-gen/tads-io, Named Args, `t3GetStackTrace`), `T3Vm.Methods.cs` (String/List/Vector/TadsObject/...), `T3Vm.Files.cs` (File-Klasse, nur in `FileDir`=SAVE), `T3Vm.Regex.cs` (TADS-Regex -> .NET, Shortcut: leftmost-first statt longest match), `T3Vm.Parser.cs` (GrammarProd.parseTokens, Dictionary2, StringComparator), `T3Vm.State.cs` (Undo = Objekt-Snapshots je savepoint, max 30; restartGame = Startzustand; saveGame/restoreGame = EIGENES Format `SAVE\<spiel>_<slot>.t3sav`, nicht kompatibel zur Referenz; transiente Objekte bleiben unberuehrt), `TadsMachine.cs` (Adapter auf `IZMachineIO` wie MagneticMachine: HTML-Teilmenge -> Text/Stile, Statuszeile, Slot-Dialoge `OnSavePrompt/OnRestorePrompt` in Terminal und Web). `.t3` in `GameLibrary.StoryExtensions`, `/saves` listet `.t3sav`. Testspiele lokal: `GAME\TADS\Get-Corn.t3`, `GAME\TADS\According to Cain\cain.t3` (beide spielbar bis quit), `space.t3` (braucht Banner), `GAME\TADS\Return to Ditch Day\ditch3.t3` (seit 2026-12-14; brauchte Spezialdatei `LibraryDefaultsFile`=1 -> `SAVE\tads-settings.txt`, `WebUIPrefsFile`=2 -> `tads-webui-prefs.txt`, und `propInherited`; headless look/i/undo/quit ok, Quelltext liegt im Spielordner). Tests in `T3ImageTests` (synthetische Images per Builder + echte Spiele, `TadsMachine_*` mit 60-s-Timeout, weil MockIO nach den Zeilen endlos "" liefert). Referenz/Header zum Nachlesen liegen nur im Session-Scratchpad (`t3ref/`, `t3hdr/`), bei Bedarf neu von github.com/realnc/frobtads laden. **Erledigt 2026-12-14 (Tests `TadsGen_*`, `BigNumber_Methods`, `GrammarProd_AddDeleteClearAlts`):** GrammarProd getGrammarInfo/addAlt/deleteAlt/clearAlts (addAlt-Score = Tokenzahl, Abkuerzung), BigNumber-Methoden (`T3Vm.Numbers.cs`, Basis `decimal`, Trig/Log ueber double ~15 Stellen; formatString: Fuellzeichen vor dem Vorzeichen wie Referenz, Fuellstring nur 1. Zeichen, Kommas im Fuellbereich nicht mitgezaehlt), makeString/toNumber/toInteger(radix)/sprintf. **Erledigt 2026-12-14 (2):** t3GetGlobalSymbols (GSYM/MACR, nur Debug-Builds, sonst nil; Tabelle je Aufruf neu), inputDialog (Textmodus: Prompt "(Yes/No)", Antwort per Label, &-Kuerzel, Nummer oder Enter = Default), Ressourcen: `T3Image.Resources` = Name -> Bytes, externe Buendel `<spiel>.3r0-.3r9`, Rueckfall auf Dateien im Spielordner (`T3Vm.ResourceDir`, nie ausserhalb), `File.openTextResource/openRawResource` (nur lesend; Schreiben -> FileModeException). **Erledigt 2026-12-14 (3):** ByteArray (`T3Vm.Bytes.cs`: new aus Laenge/ByteArray/String+Zeichensatz, [] und []=, length/subarray/copyFrom/fillValue/mapToString/readInt/writeInt, Undo+Spielstand) und File.readBytes/writeBytes (nur Raw-Modus; Quelle ByteArray oder offene Datei). **Erledigt 2026-12-14 (4):** packBytes/unpackBytes (`T3Vm.Pack.cs`: ByteArray-Methode + statisch `ByteArray.packBytes`, File nur Raw-Modus; alle Typcodes, Gruppen ( ) [ ] [ ]!, Praefixzaehler, Listen-Argumente, x/X/@, Literale; Test `PackBytes_UnpackBytes_ByteArrayAndFile`). **Erledigt 2026-12-14 (5):** CharacterSet (`T3CharsetObj`, Namen latin1/us-ascii/utf-8/utf-16le/-be + .NET-Codepages, unbekannt -> `CharacterSet.UnknownCharSetException`; isMappable = exakt wie isRoundTripMappable) und String.mapToByteArray; VM-Fehler als fangbare `RuntimeError` (Fehlernummer per `ErrNo(meldung)` nach vmerrnum.h, `exceptionMessage` gesetzt; "not supported"/interne Fehler und Spiele ohne exportierte RuntimeError bleiben fatal); Banner (`T3Vm.Banners.cs`: Baum + Layout wie Textmodus-Referenz, Text-Banner mit HTML-Teilmenge body/font/b/i/br/`<tab align=right>`, Textgitter mit GoTo/Farben; `TadsMachine.RenderBanners` zeichnet alles oberhalb des Hauptfensters zeilenweise ins obere Fenster, VM sieht eine Zeile weniger als der Bildschirm; links/rechts neben bzw. unter dem Hauptfenster unsichtbar, keine Rahmen), `inputEvent` mit Timeout als Tasten ([up]/[down]/[left]/[right], "" = Timeout), `timeDelay`. adv3 nutzt damit die Banner-Statuszeile (Raum + Exits, invers). Live im Terminal: Cain (Statuszeile nach Scrollen ok), `space.t3` spielbar in Farbe. Tests `Banners_StatusLineGridAndLayout`, `Vm_SpaceShooter_DrawsInBanners` (Dump per Env `TADS_KEYS`, `TADS_OUT`), `Vm_RuntimeError_DivisionByZeroIsCatchable`, `CharacterSet_MethodsAndUseInByteArrayAndString`. Lehre: Claude-Code-Umgebung setzt `NO_COLOR=1` -> Testfenster ohne Farben (`supportsColor=False` im IO-Trace), im Startskript `Remove-Item Env:NO_COLOR`. Banner-Ausgabe beschleunigt: `IZMachineIO.DrawUpperRows` (Standard = SetCursor/Print je Lauf, Terminal = ein `Console.Write` je Frame mit ANSI-Positionierung + 24-Bit-SGR); Terminal blendet den Cursor bei `ReadCharAsync` aus, bei `ReadLineAsync`/Spielende wieder ein (gilt auch fuer Z-Machine read_char). **Erledigt 2026-12-14 (6):** Interpreter meldet HTML-Klasse (SysInfo 34 = 3, Bilder/Sound/Links = 1) -> adv3 schickt HTML (Cain fragt dann Musik/Grafik y/n). Banner links/rechts/unten: `IZMachineIO.SetTextMargins` (Terminal: Rand + Scrollbereich, Web: Panels `#bleft/#bright/#bbottom` per `banner-panels`), AUTO_VSCROLL; Rahmen/Scrollbalken wie die Textmodus-Referenz nicht gezeichnet. Banner-`<img>` fuellt das Banner (`BannerFrame.Pictures` -> `IZMachineIO.DrawCellPicture`; Terminal Sixel 10x20 px/Zelle, Web Bild im Panel, nur 1x je Name gesendet) = Cains `leftGutter`. Hauptfenster-HTML: `<a href>` (`PrintLink`, Web klickbar), `<font color/bgcolor>`, `<img>` (`TadsMachine.OnPicture`, Terminal Sixel, Web `picture`), `<sound>` je Layer (`OnSound`/`TadsSound`; Terminal `LayeredSoundPlayer` mit Ogg per NVorbis, Web HTML5 je Layer; keine Fades/MIDI/Queue), Tabellen (Layout-Tabellen mit br/img/p im Fliesstext, Datentabellen als Spalten). Neue Pakete StbImageSharp + NVorbis (THIRD-PARTY-NOTICES). Live: Cain Terminal+Web (Intro-Bilder, Epigraph-Tabelle, Gutter, Link ABOUT), Space Shooter Web. C#-Falle: `"\x1b7"` = U+01B7, `\u001b` nehmen. Tests `HtmlText_LinksColoursAndTables`, `Banners_SideBannerLayoutAndAutoVScroll`, `Media_OggToWavAndJpegDecode`, `TadsMachine_Cain_SendsPicturesAndMusic`.
**Erledigt 2026-12-14 (7):** Bilder in Bannern oberhalb des Hauptfensters (`TadsMachine.RenderBanners` gibt sie bei jedem Zeichnen per `DrawCellPicture` weiter und laesst ihre Zellen aus; Terminal Sixel, Web `UpperWindowMessage.Pictures` = Bild ueber den Zellen von `#upper`; Tests `TadsMachine_TopBannerPicture_DrawnAndRowsLeftOut`, `WebBannerTests`; kein vorhandenes Spiel nutzt das, daher nicht live geprueft).
**Erledigt 2026-12-14 (8):** Sound-Fades: `<sound fadein/fadeout="[crossfade,]s">` -> `TadsSound.FadeIn/FadeOut`, Huellkurve `Skald.Sound.FadeEnvelope` (Einblenden, Ausblenden vor Ende der letzten Wiederholung, Ausblenden bei Stopp); Terminal nur Windows/NAudio (`Fader`-SampleProvider), Web per 50-ms-Timer auf `audio.volume`; ersetzter/abgebrochener Sound blendet mit eigener (bzw. cancel-)Fadeout-Zeit aus, waehrend der neue startet (wie crossfade). Cain nutzt es (EasternMorning.ogg). `sequence=` (Warteschlange je Ebene) weiter nicht umgesetzt. Tests `FadeEnvelope_FadesInBeforeEndAndOnStop`, Cain-Test prueft 0,5/2,5 s.
Fades in Cain live im Terminal vom Benutzer angehoert: ok (2026-12-14).
**Erledigt 2026-12-14 (9):** Sound-Warteschlange je Ebene wie HTML TADS (tads.org/t3doc/doc/htmltads/sound.htm): `Skald.Tads/TadsSoundQueue.cs` reiht Sounds je Ebene ein, `interrupt`/`cancel` brechen ab (Fadeout des NEUEN Tags, nicht des alten), `sequence=cycle` haengt den fertigen Sound wieder an (Cain-Musik endlos), `random` = Pool fuer Wiederholung, `replace` (Standard) entfernt beim Start aeltere Eintraege; `crossfade` startet den naechsten frueher. Ende per Laenge (`TadsMachine.SoundLength` = `LayeredSoundPlayer.Length`, Ogg/WAV/MP3) und 100-ms-Takt in `Step`; Hosts bekommen nur Play/Stop (Stop-FadeOut exakt, 0 = sofort). Unbekannte Laenge (MIDI) -> naechster Sound ersetzt sofort. Tests `TadsSoundQueueTests` (Fake-Uhr). Nicht umgesetzt: RANDOM=Prozent, Rest-REPEAT-Zaehler, Ende vom Host gemeldet (Dekodierzeit verschiebt leicht).
**Nur bei Bedarf (kein lokales Spiel nutzt es, Stand 2026-12-14):** `<body>`-Farben im Hauptfenster; Stile/Links in Datentabellen (Layout-Tabellen behalten sie); MIDI (keine .mid-Ressourcen in den 4 Spielen; Browser spielen MIDI nicht selbst).
**Erledigt 2026-12-14 (10):** Web-Neustart-Knopf bei TADS: `Step` laeuft das ganze Spiel, `Restart()` kam nie zum Zug -> Knopf tippt den spielinternen Befehl `restart` (wie Speichern/Laden `save`/`restore`; `WebSocketHandler._restartInGame`), Test `Web_Tads_RestartButtonUsesTheGamesRestart` (Ditch Day). `CaptureSnapshot/RestoreSnapshot` ruft kein Host von aussen auf (Magnetic lehnt sie ebenso ab) -> kein Handlungsbedarf. Eingabe-Timeouts: keines der 4 Spiele uebergibt `inputLineTimeout` ein Zeitlimit (2026-12-14 gemessen) -> nur bei Bedarf.
**Erledigt 2026-12-14 (11):** Woerterbuch-Suche mit StringComparator ueber Index nach erstem Zeichen (`T3DictObj.Candidates`, Faltung wie der Comparator, Woerter mit zugeordnetem Anfangszeichen immer geprueft; neu aufgebaut bei neuen Woertern/anderem Comparator); spieleigene Comparator-Objekte weiter voll durchsucht. Test `Dictionary_IndexFindsTheSameAsAFullScan`. Gemessen: Ditch Day 30 Befehle ~1 s vorher wie nachher (war kein Engpass). Stack-Trace: alle 4 Spiele sind Release-Builds ohne Debug-Bloecke (nur CPDF/CPPG/ENTP/FNSD/MCLD/MRES/OBJS/SYMD) -> auch die Referenz hat dann weder Quellort noch Locals; Skald liefert nil -> nur fuer Debug-Builds relevant, nur bei Bedarf.
Warteschlange live im Terminal vom Benutzer angehoert (2026-12-14): Cain-Anfangsmusik laeuft per `cycle` endlos, Kapitel II (nach Brueckensturz) blendet sie per `cancel fadeout=crossfade,4` aus und die Trommeln (`sequence=random repeat=loop`) ein: ok. Weg dorthin: y, y, 3 Tasten, dann `e`/`take all` x4 (Crossing), `e`, Taste. Diagnose: `TADS_RAW_LOG=<datei>` beim Test `Vm_RealGame_RunsUntilUnsupported` schreibt die Roh-HTML-Ausgabe mit Eingabemarken `[> befehl]`; Komplettloesung Cain liegt als PDF im Spielordner. CHANGELOG (1.4.0), README (Abschnitt TADS 3) und `docs/GAMES.md` beschreiben den TADS-Stand.
**Cain gegen QTads verglichen (2026-12-14, `ClaudeTools\QTads\QTads.exe`, Eingabe per `WScript.Shell` AppActivate+SendKeys, Titel `According to Cain`):** Titel, Epigraph, Provost, East of Eden, A tree, Brueckensturz, Kapitel II stimmen in Bildern und Absaetzen ueberein. Behoben: (1) `clearScreen` war ein No-op -> Epigraph-Seite blieb stehen und der danach erscheinende Rand-Banner uebermalte ihre ersten Spalten; jetzt `T3Vm.OnClearScreen` -> `io.EraseWindow(0)`. (2) Banner-Bilder auf die Bannerhoehe eingepasst und in der Breite abgeschnitten (`ImageDecoder.Fit` + `Crop`, Web `object-fit:cover`); Originalgroesse schnitt im niedrigen Terminal die untere Haelfte von Cains Rand-Krähe ab. Titelbild `<story>.png` im Terminal auf Fenstergroesse verkleinert (Cain 960x960); Bilder im Spieltext im Web hoechstens halbe Fensterhoehe (`max-height:50vh`, wie Terminal), damit Text darunter auf die Seite passt (Ditch-Day-Cover). (3) Sixel-Palette fuer Fotos: nur die 256 haeufigsten Farben machten Cains Kapitelbilder dunkel/flau -> Farben ab 0,5 % der Pixel exakt, Rest per Median-Cut (`SixelEncoder.MedianCut`). (4) `\n` am Zeilenanfang wirkt nicht (Referenz: `<BR HEIGHT=0>`, Folgen von Zeilenenden zusammengefasst) -> keine Leerzeile mehr nach Raumueberschrift. (5) `<center>` um `<img>` zentriert (OnPicture 3. Parameter; Terminal Cursor-Einzug, Web Klasse `center`; Web zeigt TADS-Bilder in Originalgroesse, Klasse `natural`). Bewusst nicht uebernommen: QTads setzt zwei Leerzeichen nach Satzende (Renderer, nicht VM), schmale Textspalte und Proportionalschrift von QTads, Links im Terminal nicht hervorgehoben, `<h1>` nur fett. Testhost-Absturz 0xC0000005 in `WinHttpGetProxyForUrl` (WebEndpointTests) -> `UseProxy = false`; ein weiterer Absturz ohne Stacktrace trat danach in 1 von 7 Laeufen auf (Ursache offen).
**Erledigt 2026-12-15 (TADS):** Koustrea's Contentment (`GAME\TADS\Koustrea's Contenment\`) und The Elysium Enigma (30/30) headless bis zum Sieg gespielt (Befehlslisten nur im Scratchpad, Loesung liegt im Spielordner). Behoben: parseTokens nach Referenz-Algorithmus (LIFO-Stapel, Badness-Warteschlange, Lesarten-Reihenfolge = Referenz; zusammen mit Referenz-Quicksort in `sort` entscheidet das Gleichstaende in adv3 `sortByRanking`), `String.specialsToText` (#14), Regex mit unbalancierten Klammern (offene Gruppen am Ende schliessen, ueberzaehlige `)` ignorieren), Mark-and-Sweep-GC bei jeder Eingabe (`T3Vm.Gc.cs`, Woerterbuch/Weak-Tabellen zaehlen als stark), `SKALD_RANDOM_SEED` gilt auch nach `randomize()` (`T3Vm.FixedSeed`). Diagnose: Test `TadsMachine_Dump` (Env `TADS_GAME` relativ zu `GAME\TADS`, `TADS_CMDS` Datei, `TADS_KEYS`, `TADS_OUT`, `TADS_TIMEOUT`), `TADS_ERROR_LOG`, `TADS_STEP_LIMIT`, `TADS_WATCHDOG`. **ElysiumWebUI.t3 laeuft NICHT:** braucht Funktionsset tads-net (HTTP-Server + Browser-UI), nicht umgesetzt.
**Erledigt 2026-12-15 (TADS WebUI):** Funktionsset `tads-net` + Klassen HTTPServer/HTTPRequest (`T3Vm.Net.cs`, eigener kleiner HTTP/1.1-Server per TcpListener, je Verbindung eine Anfrage, danach `Connection: close`; getNetEvent in 500-ms-Scheiben, `IZMachineIO.InputEnded` -> NetEvUIClose = Spiel endet; Server-Ports bei Programmende per `StopNet()` frei), `rand(Vorlage)` (Sitzungsschluessel; ohne `SKALD_RANDOM_SEED` aus dem OS-Zufall, weil Web-Modus im LAN lauscht), `String.specialsToHtml` + Zustandsobjekt (flags_/tag_) fuer beide specialsTo-Methoden. Terminal: `TerminalIO.OpenWebUi` zeigt die Adresse und oeffnet den Standardbrowser (nicht mit Automation-Port), Spiel lauscht nur auf Loopback. Web (`--web`): Nachricht `webui` -> Client oeffnet das Spiel in eigenem Tab (iframe geht nicht: WebUI-Skripte greifen auf `window.parent` zu, anderer Port = anderer Ursprung) und zeigt den Link; Spiel lauscht wie der Webserver (`SKALD_WEB_BIND`, sonst alle Schnittstellen); Schliessen der Skald-Seite beendet das Spiel. Speichern/Laden: `inputFile` zeigt den Skald-Slotdialog im Terminal (wie die lokale Referenz einen lokalen Dateidialog), im Web-Modus den Slotdialog auf der Skald-Seite (live geprueft: save, out, restore -> wieder im Shuttle). Nach `quit` wartet die adv3-Bibliothek selbst bis 5 min auf das Abmelden des Browsers (wie Referenz). Live geprueft: ElysiumWebUI im Terminal (Browser per Playwright: Start, look, enter xyzzy, inventory, save, quit) und im Web-Modus (eigener Tab, look/x pilot, Port nach Schliessen frei). Test `TadsMachine_ElysiumWebUI_ServesItsPagesOverHttp` (Startseite text/html, CSS-Ressource, UI-Schliessen beendet das Spiel, Port frei), `String_SpecialsToHtml`, `String_SpecialsTo_StateCarriesAcrossCalls`. Nicht umgesetzt (kein Spiel braucht es): sendNetRequest (wirft NetSafetyException), Storage-Server, FileUpload-Objekte (Uploads als Strings), NetReplyDoneEvent, Mehrspieler ueber LAN nur ungetestet.
**Erledigt 2026-12-15 (TADS, weitere Spiele):** heruntergeladen nach `GAME\TADS\` (nur lokal): Gun Mute (adv3, Loesung plover.net `gunmu08.html` -> 20/20 gewonnen; der Trank braucht ein zweites `drink liquid`), Under the Cognomen of Edgar Allan Poe (adv3Lite, 24 MB mit Musik, `Walkthrough.md` im Ordner -> Ende erreicht), The Devil in the Details (adv3Lite), Blighted Isle (adv3), Prince Quisborne (adv3; brauchte `String.splice`) je Schnelltest ohne Fehler. Bibliothek erkennen: Konstantenpool per `T3Image.Load` nach "adv3Lite" durchsuchen (die .t3-Datei ist XOR-maskiert, Textsuche im Rohfile findet nichts); adv3Lite-Spiele unter den Testspielen: Get-Corn, Cain, Poe, Devil. Neu: String-Methoden splice/urlEncode/urlDecode/sha256/digestMD5/findAll (Test `String_SpliceUrlHashAndFindAll`; findAll uebergibt dem Callback nur Treffer+Index, keine Gruppen). Gegen QTads geprueft, KEIN Fehler: Poe `show crutch to dennings` ohne Dennings -> "You see no to dennings here." (identisch). Bewusst so: `inputFile` fuer andere Dateitypen als Spielstaende wird abgebrochen (PQ "walkthrough > Save as a file" kehrt still zurueck). Headless-Falle: Einzeltasten-Abfragen (y/n, "Press any key") nehmen Zeichen aus `TADS_KEYS` in Reihenfolge; bei Poe `TADS_KEYS` = `nn` + viele `y`.
**TADS 3 nicht mehr "experimental"** (Benutzerentscheidung 2026-12-15; README, CHANGELOG, `docs/GAMES.md` angepasst). README hat unter "Supported game formats" jetzt die Unterabschnitte Z-Machine / Magnetic Scrolls / TADS 3 und ein Inhaltsverzeichnis "Contents" (Anker nach GitHub-Regel: klein, Leerzeichen -> `-`, Klammern/Kommas weg).
**Offen TADS (TODO):** (1) erledigt 2026-12-16: `TadsWalkthroughTests` (Seed 1, Collection der Walkthroughs) spielt `Walkthroughs/{Elysium,Contentment,GunMute,Poe}_Commands.txt` bis zum Ende (Elysium 30/30, Gun Mute 20/20, Contentment "Marble Road", Poe Schluss); ohne GAME uebersprungen. Dauer zusammen ca. 90 s (Elysium allein ~50 s, ~115 ms je Befehl) -> ganze Suite mit GAME ca. 1:40 min. Contentment-Lehren: Topf unter dem Tropfstein braucht ~260 `z`; Luftfisch per Dial-a-Down vertreiben (Dart-Wurf zufaellig), danach Dial-a-Down ablegen (sonst "carrying too much" an der Stange; Keller ueber den Garten betreten, nicht vom Tempel); gelbes Signal erst ~40 Zuege nach Ausrichten der Kuppel; `w` aus dem unfertigen Raum druckt "You pull yourself up the north wall" = Spielfehler (QTads identisch). Elysium: Befehle NICHT kleinschreiben (Konsolen-Passwoerter). Synthetischer Parser-Test `GrammarProd_ParseTokens_ReadingOrderLikeTheReference` (ohne GAME). (2) Ton unter Linux/macOS ungetestet (dort ohne Fades); Cain nach Kapitel II nicht weiter gegen QTads verglichen (zaehlt nicht fuer die Einstufung "experimentell", Benutzerentscheidung 2026-12-15). (3) VM-Abkuerzungen und HTML-Luecken (Regex leftmost-first statt longest, BigNumber 28 Stellen/Trig ~15, rand-Vorlagen ohne Bereiche, setMethod nur Funktionen/Strings, keine Banner-Rahmen/Scrollbalken, `<body>`-Farben, Stile in Datentabellen, MIDI, Eingabe-Zeitlimits) bleiben TODO, zaehlen aber nicht fuer "experimentell". (4) Optional/spaeter: Stack-Trace mit Quellort fuer Debug-Builds von Spielen. (5) erledigt 2026-12-15: Text vor dem ersten Seiten-Banner lag unter dem Banner (Prince Quisborne) -> `TadsMachine.HtmlText` protokolliert die Hauptfenster-Ausgabe (Text, Zeilenenden, Stil, Farbe, Bilder, Eingabe-Echo; ca. 2 Bildschirmhoehen, geleert bei clearScreen); aendert sich der Rand und meldet der Host `IZMachineIO.MarginsKeepWrittenText` (nur Terminal), wird Fenster 0 geloescht und neu ausgegeben (umbricht im neuen Rand, wie HTML-TADS). Nebeneffekt: nach Menues (Banner weg/wieder da) steht der Text wieder da. Test `HtmlText_ReplayWritesTheMainWindowAgainAfterErasing`; live PQ + Cain geprueft. Gestrichen (Benutzerentscheidung 2026-12-15): Spielstand-Kompatibilitaet zu anderen Interpretern (kein gemeinsamer TADS-Standard); WebUI-Storage-Server und Datei-Uploads (IFDB-Dienst bzw. nur fuer Browser-Betrieb ohne lokales Dateisystem, nicht Kern des TADS-Standards). sendNetRequest ist Standard, haengt aber von der Netz-Sicherheitsstufe ab (Standard der Referenz: nur lokal); Skald verhaelt sich wie Stufe 2 (kein Netz) -> nur bei Bedarf. Mehrspieler im LAN ueber WebUI: ungetestet.

**Z-Machine-Teststories (2026-12-18, `GAME\\Z-Machine`: abent, curses, czech, etude, praxix; Test-Suche `FindStory`/`StarcrossWalkthroughTests.Find` schaut in `GAME` und `GAME\\Z-Machine`):** `Curses_FullSolution_WinsWith554Points` spielt `Walkthroughs/Curses_Commands.txt` (aus `curses__R16_walkthrough.txt`, Seed 1, Punktestand nach jedem Abschnitt wie im Walkthrough, Ende "You have won", 1114 Zuege; Statuenraetsel und Schrittzahl auf dem Croquetrasen sind je Spiel zufaellig und fuer Seed 1 fest eingetragen; `@if`/`@until`-Zeilen fuer "If you're in..." und "z until..."), `Etude_ArithmeticUndoAccentsAndHeader` (TerpEtude: Arithmetik, Mehrfach-Undo, Akzentzeichen, Header-Flags; Farbe/Zeitlimit/Stile nicht automatisierbar), `Abent_Opening_GrateBirdAndGold` (deutsche Befehle bis Gitter/Vogel/Gold; vollstaendige 350 Punkte aus `colossal-cave-adventure-350-walkthrough.md` noch nicht uebersetzt: Wege nur skizziert, Zwerge/Pirat zufaellig). Abent-Befehle: `o`, `nimm alles`, `schliesse gitter mit schluessel auf`, `oeffne gitter`, `schalte lampe an`, `lass vogel fallen`, `punkte`; `hilfe` wartet auf eine Taste.
**Tests: 725/725 gruen** (Stand 2026-12-15, inkl. TADS WebUI und weiterer String-Methoden; tads-net ohne GAME per `Net_HttpServer_RequestMethodsRepliesAndEvents` (synthetische VM, echter HTTP-Server) ~93 % abgedeckt; createInstanceOf/getMethod/setMethod seit 2026-12-12, setMethod nur Funktionszeiger und konstante Strings). Aeltere Notiz: **Tests: 609/609 gruen.** (2026-12-10 Coverage-Runde 2: `WebGraphicOpsTests` (Canvas-Ops: Fill/Scroll/Bilder/Scaler/Palette, WebGraphicIO 70->93 %), `TerminalTextIOTests` (echte TerminalIO: Playback/Aufnahme/Transkript/Tastenzuordnung, 24->37 %). Dabei behoben: Transkript enthielt Text des oberen Fensters (V4/V5-Statuszeile; Frotz transkribiert nur Fenster 0, `wp[0].attribute = 15`) -> TerminalIO und WebGraphicIO schreiben nur Fenster 0 ins Transkript, Web-Textmodus war schon richtig.) (2026-12-10 Coverage-Runde: `dotnet test --collect "Code Coverage;Format=cobertura"`, Luecken in ExecutionLoop/PngDecoder/GraphicMachine/ClassicMachine per Test geschlossen; dabei behoben: `encode_text` schrieb fuer V4+ nur 2 statt 3 Woerter (6 statt 9 Z-Zeichen). TerminalGraphicIO/AutomationSocket bleiben ungetestet (Konsole/Win32), dafuer Live-Abgleich.) (2026-12-10: `sound.volume` 0-255 wirkt jetzt als Gesamtlautstaerke: `SoundPlayerFactory.Create(res, master)` -> `SoundVolume.Of(spiel, master)` fuer NAudio/afplay, im Web per `WebSocketHandlerOptions.SoundVolume` -> HTML5 `audio.volume` (0.0-1.0); Systempiepton und aplay unveraendert; Standard 255, aeltere config.json haben 80 (ca. -17 dB).) (2026-12-10 Terminal-Menues: Einstellungen stuerzten bei Lautstaerke/Undo ab ("[0-255]" im Prompt = Spectre-Markup) -> alle lokalisierten Texte, Datei- und Slotnamen in Prompts/Auswahllisten per `Markup.Escape`/`UseConverter(Markup.Escape)`. `TerminalMenuTests` bedienen die Menues per `Spectre.Console.Testing` TestConsole (Collection ohne Parallelitaet, `AnsiConsole.Console` global); Tastenwartezeiten in Menues daher ueber `TerminalApp.MenuKey()` (Spectre-Input) statt `Console.ReadKey`. GAME-Ordner oeffnen per Test (`TerminalApp.StartProcess` ersetzt, Pfad mit Leerzeichen gequotet, Taste O/0; Explorer-Fenster vom Benutzer am 2026-12-10 live geprueft), ASCII-Logo-Rueckfall per Test; Sixel-Logo und Titelbild (`--story ...pawn.mag`) am 2026-12-10 live im Windows Terminal geprueft (Unit-Test unmoeglich: Testhost-Ausgabe ist immer umgeleitet). Testhost-Absturz unter Coverage (frueher 2 von 4 Laeufen) war am 2026-12-10 nicht mehr reproduzierbar: 17 Coverage-Laeufe gruen, auch auf dem alten Stand 7341512 -> vermutlich Umgebung (z.B. parallel laufende Skald-Instanz). Absicherung seitdem: `src/Skald.Tests/test.runsettings` (per `RunSettingsFilePath` automatisch aktiv: Lauf max. 20 min, seit 2026-12-15 ohne Blame-Collector, weil der bei jedem gruenen Lauf warnt; haengenden/abstuerzenden Test finden: `dotnet test -blame-hang-timeout 5m -blame-hang-dump-type none`; sauberer Lauf = keine Warnung, keine Fremdausgabe: Tests, die Console/AnsiConsole oder stderr beruehren, leiten beides um und pruefen erwartete Meldungen per Assert), `SKALD_WEB_TIMEOUT=<s>` beendet `--web` von selbst (WebEndpointTests setzt 180 s, keine Server-Leichen mehr), `SKALD_WEB_BIND=127.0.0.1` lauscht nur auf Loopback (WebEndpointTests: keine Windows-Firewall-Abfrage nach neuen Builds; Standard weiter 0.0.0.0/LAN), Timeouts fuer HttpClient/Test/`node --check`.) (2026-12-10: Testluecken geschlossen: `WebSocketHandlerTests` = Web-Protokoll ueber echtes WebSocket (Loopback-TCP, `WebSocket.CreateFromStream`) inkl. Save/Restore-Dialog, Restart, Verbindungsabbruch; `WebEndpointTests` startet die Skald.Terminal-Build-Ausgabe mit `--web` und prueft alle Endpunkte; `ConfigThemePictureTests`; `OpeningWalkthroughTests` mit `Walkthroughs/{Zork1,Lurking,BeyondZork,Jigsaw}_Commands.txt`, Dump per `OPENING_GAME`/`OPENING_CMDS`/`OPENING_OUT`. Dabei gefunden+behoben: geschlossener Browser-Tab liess den Spiel-Thread ewig auf Eingabe warten -> `WebSocketIO.EndInput()`. Coverage messen: `dotnet test --collect "Code Coverage;Format=cobertura"` (Collector steckt in Microsoft.NET.Test.Sdk).) (inkl. `LocalizationTests` en/de-Schluesselgleichheit, `WebClientScriptTests` = `node --check` auf das Client-Skript) `config.json` `"theme"` bleibt DAUERHAFT `"default"`. Letzter Push: siehe `git log`;
Bei Sitzungsbeginn `git status` pruefen (ggf. uncommittete Arbeit).
**Browser-Grafik fuer V6 (seit 2026-11-29, committet; Stand 2026-12-02):** `--web` zeigt V6 jetzt per Canvas (`src/Skald.Web/WebGraphicIO.cs`), ZorkZero-Startbild stimmt mit WinFrotz weitgehend ueberein.
Volldokumentation (Architektur, Op-Format, Masse, Farben, Debug-Workflow, Tests, offene Punkte): **`docs/WEB_GRAFIK.md`**. **Shogun-Web 12-06:** Szene 1-4 gegen WinFrotz identisch (WEB_GRAFIK.md Abschnitt 10, dort Aufbau und Walkthrough-Fallen); offen Szene 5-18. Kernerkenntnis: WinFrotz laeuft mit Interpreter-Nr. 4 (Amiga), Skald meldete 6;
im Web ist 4 jetzt Standard (`IGraphicIO.AmigaInterpreter`). Tests: `ZorkZeroWalkthroughTests` + `src/Skald.Tests/Walkthroughs/ZorkZero_Commands.txt` (Prolog bis Schritt 3, Zufall per Env `SKALD_RANDOM_SEED=1` fixiert). Erledigt 12-02: Walkthrough Schritt 2+3, Scrollen ueber 25+ Zuege, Scullery-Margin-Fix (Cursor folgt Randaenderung am Zeilenanfang), Arthur Titel/Intro/Startbild identisch zu WinFrotz. **Erledigt 12-03/12-05:** Arthur-Statuszeile (Ursache: Stream-3-Breite, V6 Header 0x30, proportionale Space-Breite); leere Eingabe in Arthur (`erase_window -3` = aktuelles Fenster bei V6, wie Frotz `winarg0`; Commit d9bfc5a); Web-Client Char-Modus (Enter sendet LF statt leerem String durch `mobile-inp`-Handler, Pfeiltasten als ZSCII 129-132; Commit c13813f) -> Shogun-Menue im Web bedienbar, Szene 1 (Erasmus) startet; ClaudeTools aufgeraeumt (Commit f8445fe). Playwright-Treiber `ClaudeTools\pw-web.js` (Tasten/Befehle/Klick/State, Screenshot je Schritt; Details `docs/WEB_GRAFIK.md` Abschnitt 9). **Naechste Schritte (Details Abschnitt 8/9/11):** (1) Shogun-Web weisser Block war schon behoben (e333dbb). Journey im Web 12-08: Wrapping-Fix (`window_style`-Bits nach Standard: 0=wrap, 1=scroll, 2=transcript, 3=buffer), Intro bis Lavos stimmt mit WinFrotz; erledigt 12-08: Rahmen im Web als GfxFont-Bitmaps wie WinFrotz (`IGraphicIO.SetGraphicsFont`), Menue in Fixed-Font (Font pro Fenster wie Frotz), Menue-Bedienung im Web geprueft (fett wie WinFrotz), WEB_GRAFIK.md Abschnitt 11; (2) erledigt 12-08: `[MORE]` im Canvas geprueft (ZorkZero `l.l.l...`, Regel wie Frotz, WEB_GRAFIK.md Abschnitt 8 Punkt 2); (3) erledigt 12-08: ZorkZero Schritt 2+3 gegen WinFrotz identisch (Score 89); Schritt 4-8 im Test und gegen WinFrotz abgeglichen (WEB_GRAFIK.md Abschnitt 8 Punkt 1); Schritt 9-25 im Test `ZorkZero_Walkthrough_Komplett` (Spielende, 1000/1000 Punkte); 12-09 gegen WinFrotz je Schritt abgeglichen, nur Jester-Zufall weicht ab (WEB_GRAFIK.md Abschnitt 8 Punkt 1). Zeilenumbruch-Abweichungen bei anderer Fensterbreite sind laut Nutzer tolerabel, solange das Spiel-Layout intakt bleibt.

**Bugs #87-#122 (v6-Grafik, WinFrotz-Pixelvergleich) alle behoben; Volltext in `CLAUDE_HISTORY.md` ("Ausgelagert 2026-10-10").** Kernlehren:
- Position/Groesse: echte Fontgroesse + uniforme Skalierung (#88), Subzell-Offset fuer Fenster 1/7 (#121), Fensterursprung AUFRUNDEN, sonst ueberzeichnen breite Saeulen den Text (#122).
- Rahmen (Fenster 7/1): Teile pro Frame sammeln und gebuendelt rendern (#114/#117), History bei neuem Frame (Banner bei 1,1) leeren (#120), Union-Render braucht Seitenfluss-Sonderfall (#115).
- Bilder: Exakt-Paletten bei <=16 Farben, APal-Gemeinschaftspalette (#109/#110/#113); kleine Icons in Realgroesse + Zellrest mit Spiel-Bg malen (#118/#119); Geister-Icons in Fenster 0 verwerfen (#116).
- Sonstiges: Eingabe-Echo-Leerzeile (#105), Statuszeilen-Hintergrund (#108), UNDO fuer GraphicMachine (#111/#112).

- **Durchspiel-Automatisierung (Stand 2026-10-09):** Runner `ClaudeTools/run-cmds.ps1 -Cmds "a;;b;;c"` (wartet auf stabilen Bildschirm, ~15 s/Befehl, Log `run.log`, bricht bei Tod ab, entfernt Clownsnase automatisch); Hilfen `zz-lib.ps1`, `route-sk.ps1` (Screenshot je Richtung), `montage.ps1`. Immer erst Prompt abwarten, nie blind takten. Der Jester setzt nach dem Tuerklingeln und im Postamt erneut eine Clownsnase auf. **Verifiziert:** Automations-`save`/`restore` schreibt/liest `bin\Debug\net10.0\win-x64\SAVE\ZorkZero_autosave.qzl` (Quetzal gueltig: IFhd Release 393/Serial 890714/Checksum 0x791c = Story, CMem/Stks ok; Restore bringt Raum, Moves, Inventar zurueck). **Korrektur 2026-12-08:** Stks war NICHT Quetzal-konform (Flags-Nibble = Argumentzahl statt Locals, Byte 6 = Locals statt Argumentmaske, kein Dummy-Frame fuer V1-5) -> WinFrotz "Error reading save file". Behoben in `ZStack.SerialiseFrames/DeserialiseFrames` (Dummy-Frame per Parameter: Classic/Large ja, Graphic nein; Frame-Pruefung wie Frotz: Byte vor Rueckkehr-PC = Ergebnisvariable); alte Skald-Spielstaende laden per Fallback weiter. Live geprueft (ZorkZero): Skald-Save in WinFrotz und WinFrotz-Save in Skald (WinFrotz haengt `.sav` an, Skald listet nur `*.qzl`). V3-5 nur per Unit-Test, nicht live gegen Frotz. Werkzeuge: `wf-lib.ps1` `WFFileCmd <befehl> <pfad>` (Dateidialog per Win32), `wf-run.ps1 -Cmds <datei> -Prefix <name>`, Dump-Test mit `ZORK0_SAVEDIR`. Mit Automations-Port nur EIN Slot (`autosave`, ohne Abfrage); interaktiv fragt V6 im Terminal seit 2026-12-09 nach dem Slot-Namen (Textzeile, Enter = Vorgabe). **Spielstand:** bis Conductor-Pit/Secret Passage gespielt (Schritt 2, Score 50). Problem: die Kerze aus dem Secret Passage ging verloren (Jester?), Fackeln brennen nur ca. 7 Zuege, Pit ist 15 Zuege entfernt, ohne Licht keine Geige/Taube. Plan: Neustart mit Save nach Prolog/Thronraum/Jester/Postamt/HQ und `i`-Check nach jedem Jester-Auftritt.
- **OFFEN:** (a) erledigt: keine Punkt-Reste in Lower Hall; (b) erledigt 2026-12-10: Zierbuchstabe "A", Raum-Icons (Banquet Hall, Scullery, Kitchen) und Kompass gegen WinFrotz verglichen; dabei behoben: Kompass zeigte alle Richtungen hell (Skalds Window-7-Replay vor `Op_Read` legte das Banner mit neuer Seq ueber die Kompass-Teile von Fenster 1 -> Replay behaelt die Seq) und Banner in der Kitchen rosa (Gesamtbild >200 Farben -> SixelEncoder fiel auf 6x6x6-Wuerfel mit 11 Farben -> jetzt die 256 haeufigsten Farben, Test `Encode_ManyColours_KeepsMostFrequentColoursExact`). Ebenfalls behoben: Leerzeile vor "A baker gives you..." in der Kitchen (Zeile fuellte die Breite exakt -> automatischer Umbruch plus `new_line` des Spiels = Leerzeile; `TerminalIO` verwirft jetzt ein Zeilenende direkt nach so einem Umbruch wie Frotz und behaelt den Absatz-Einzug, Test `Print_LineFillingWidthExactly_ThenNewLine_GivesNoBlankLine`). Gegenprobe 2026-12-10: neue Sixel-Palette greift auch bei Arthur (Titel/Churchyard 256 Farben), Shogun (Titel 210) und Journey (Titel 256), alle farbgleich zu WinFrotz; Zeilenumbruch-Fix live in BeyondZork, Sherlock, Starcross unauffaellig. Dabei behoben: Arthur verlor den letzten Buchstaben einer randvollen Zeile ("second an"), weil `GetWindowDeclaredRightEdgeCol` X und Breite einzeln abrundete (121 statt 122) und der Randstreifen-Repaint die letzte Textspalte uebermalte -> erst addieren, dann teilen (Highway-Referenz grau = identisch; WinFrotz-Route per `AppActivate`+`SendKeys` auf `Windows Frotz`, Intro-Tasten verlieren leicht Eingaben); (c) Textabstand: WinFrotz nutzt Proportionalschrift, daher nur naeherungsweise vergleichbar. Route zum Highway: Intro (`ne,s,w,e,w,dive under table,wait,wait,get out`), `n,w,w` (Torch Room, `take guttering torch`), `e,e,s,d,sw` (Fackel ~12 Zuege, Dunkelheit = Tod). Text-Dump: AutomationSocket `SCREENDUMP`.

**Test-Regel:** Layout IMMER auch NACH Eingaben (Scroll) pruefen: `look`/`wait` per AutomationSocket senden
(`SKALD_AUTOMATION_PORT=5199`, Zeile Text -> "OK"), dann Screenshot. Vor `dotnet build` laufenden
`Skald`-Prozess beenden (DLL-Sperre). NIE ffmpeg beenden.

**OFFEN (Abweichungen zu WinFrotz):** Raumueberschrift nicht fett; Text Monospace statt proportional
(Terminal-Limit); kleine Farbkaestchen hinter Statuszeilentext (Canvas-Sampling pro Zelle); 960px breit, Rest ist Fensterfarbe. Fenstergroessen geprueft (2026-11-08): 120x30, 1700x900, 900x520, 700x420 (Arthur), 900x520 (ZorkZero) — ok; Resize mitten im Lauf verschiebt das Layout (bekannte Einschraenkung, kein Absturz). Arthur-Durchspiel ab Meadow/Merlin's cave nicht neu gegen WinFrotz verglichen.

**OFFEN Shogun / Arthur / Journey (kompakt; Volltext inkl. Erledigtem, J1-Sixel-Erkenntnissen und Journey-Menue-Navigation: `CLAUDE_HISTORY.md`, Abschnitt "Ausgelagert 2026-12-09"):**
- **Shogun (Terminal):** Szene 1-3 komplett gegen WinFrotz identisch (55/55, 20/20, 10/10 = 85, 2026-12-10; Anjiro-Hafenbild auch nach [MORE] mit vollem Bildschirm identisch), weiter ab Szene 4. Szene 2: `draw_picture` mit y=0 in Fenster 0 = Cursorzeile wie Frotz (`z_draw_picture`), nicht Fensteranfang (Anjiro-Hafenbild). Skald-Spielstand im Garten vor Anjiro: `SAVE\Shogun_autosave.qzl` (Automation `restore`). Dabei behoben: Seitenbild (Fenster 0, oben verankert) scrollt wie WinFrotz mit dem Text weg (`_marginPicTop/_marginPicBottom` in `AfterLineBreak` nachgefuehrt, schmaler Umbruch nur auf Zeilen neben dem Bild, Hintergrund-Repaints sparen das Bild aus, kein Neuzeichnen oben mehr); Statuszeile verlor `Moves:` (Historie wurde bei Text am Zeilenanfang komplett verworfen -> jetzt nur der per `erase_line` geloeschte Bereich, Hook `OnEraseLine`) (`ClaudeTools\sg-lib.ps1`, max. ~4 Befehle pro Tool-Aufruf). Erledigt 2026-12-10: Satzende-Leerzeichen (ZSCII 11) am Umbruch wird wie bei Frotz (ZC_GAP) ganz verworfen (Terminal `_wrapSpace`, Web `Win.WrapSpace`, Test `WebGraphicWrapTests`). Interpreter-Zeile im Menue "IBM 6.65" statt "Amiga 6.70": bewusst so (Terminal meldet Plattform 6, das Layout ist darauf abgeglichen; Web meldet 4 = Amiga), kein Fix geplant.
- **Sonstiges:** SharpScaler ist vom Benutzer selbst (MIT; nur der xBRZ-Teil ist GPLv3), kein WinFrotz-Vergleich noetig (Benutzerentscheidung 2026-12-10); Arthur ab Merlin's cave gegen WinFrotz.
- **Journey:** erledigt: Interpreter-Nr. 4, Rahmen als 1-px-Sixel-Overlay (`FrameOverlay.cs`, `graphics.frameOverlay`, Env `SKALD_FRAME_BG=0`), Menue-Auswahl invertiert. Menue-Tasten: Hoch/Runter = Eintrag, Rechts/Links = Spalte, Leertaste = Befehlsspalte, Enter = waehlen. Werkzeuge: `jtest.ps1`, `jkeys.ps1` (`-Keys`, `-Wait`, `-Rows`), `jplay.ps1`, `jframe.ps1`, `jpix.ps1`, `zdis.py`. **J1(3) erledigt (2026-12-10):** Font 3 wird auch fuer V5 auf Unicode abgebildet (`ExecutionLoop.MapGraphicsFont`: BeyondZork-Pfeile `\ ] ! "` -> ↑↓←→, Balken O..W/X/Y -> Achtelbloecke). Spielhinweise fuer Benutzer: `docs/GAMES.md` (englisch; im MSI installiert + Startmenue "Skald Spielhinweise" per notepad.exe, im AppImage unter usr/share/doc/skald; enthaelt Hinweis zu Terminal-Transparenz/Schrift/Fenstergroesse). **J2 Teil I erledigt (2026-12-09):** `JourneyWalkthroughTests` (Seed 1, seriell) spielt Teil I bis Astrix/Nymph Stone. Glow braucht die Feuer-Essenz aus "Praxix: Examine bodies" am Steinhuegel (fehlte vorher, daher kein Glow); Spruchliste dann zweispaltig (RIGHT = Elevation). Bergroute ist zufaellig (Walkthrough-Folge falsch), fuer Seed 1 `l l l r r r`. Navigation: nach einer Aktion bleibt der Cursor auf dem Befehl, Leertaste wechselt Spalte 1 <-> Befehle, Buchstaben waehlen in Spalte 1. Diagnose headless: Test `Journey_Dump` (Env `JOURNEY_KEYS`, `JOURNEY_FROM`=tavern/stream/nymphs/river/sonst Cave, `JOURNEY_SEARCH=forks` fuer l/r-Tiefensuche) gibt je Taste "alt,neu"-Hervorhebung und neuen Text aus. **Offen J2:** Teil II-IV.
- **Web-Textmodus (2026-12-10):** oberes Fenster (Fenster 1) als eigener Bereich `#upper` mit Spielfarben je Zelle (`UpperWindowMessage`), Menue-Eintraege dort anklickbar (Zeiger-Cursor, Erkennung: genau ein Eintrag einer Spalte anders gefaerbt); AltGr-Zeichen im Zeichenmodus ueber das `input`-Ereignis; read_char haengt keine Leerzeile mehr an. `/saves` listet alle Spielstaende (`.qzl`+`.msav`). Magnetic SAVE/RESTORE nutzt die Slot-Dialoge (auch bei Pawn/Guild/Jinxter, die selbst nach dem Dateinamen fragen; Erkennung "filename" in der Ausgabe). Zugzaehler nach Restore gegen Magnetic.exe geprueft (Pawn 0/3, Fish 10/5 identisch; der Restore-Zug zaehlt mit). **Erledigt 2026-12-10:** BeyondZork-Attributbildschirm ("Endurance" verschoben, Web UND Terminal): `print_table` setzte Zeile 2.. per new_line in Spalte 1 statt in die Startspalte (Standard §15) -> `IZMachineIO.GetCursor()` (Zeichenposition, nur oberes Fenster; V6-IOs liefern null = altes Verhalten), Test `Web_BeyondZork_AttributeLabelsRightAligned`. Terminal zeigte Font-3-Zeichen (▕▏, ↑↓←→) als `?`: Konsole lief mit OEM-Codepage -> `Console.OutputEncoding = UTF8` in Program.cs (kein BOM bei Umleitung, geprueft). `get_cursor` liefert fuer V4/V5 jetzt ebenfalls die Zeichenposition (oberes Fenster; sonst weiter (1,1)). Wartefragen "(y/n)" der Magnetic-Spiele nach dem Slot-Dialog beantwortet jetzt der Dialog (`MagneticMachine._confirm`: y, bei Abbruch n; 2026-12-10, Skald-Knopf Speichern/Laden im Web live geprueft).
- **Sherlock-Abgleich (V5):** `src/Skald.Tests/Walkthroughs/Sherlock_Commands.txt` (`!x` = Taste, `@if rx ? a : b`, `@re rx => vorlage $1`, `@until rx : cmd`) headless per `SherlockWalkthroughTests` (`ClaudeTools/shrun.ps1`), gegen WinFrotz per `ClaudeTools/wf-run.ps1`, Auswertung `sh-compare.ps1`.
- **Magnetic Scrolls (seit 2026-12-09):** `src/Skald.Magnetic` = C#-Port von Magnetic 2.3.1 `emu.c` (GPL-2.0-or-later, eigene `COPYING`); `MagneticEmulator` (68000-Teilmenge, LINE-A-Dienste, MaPi/MaP2-Bilder, Hints-Textmodus, Undo) + `MagneticMachine` (Adapter auf `IZMachineIO`, Statuszeile per `SplitWindow(1)`, Bilder ueber `OnPicture`: Terminal Sixel 2x inline, Web `picture`-Nachricht mit BMP-Data-URL). `.mag` (+ `.gfx/.hnt/.snd`) auch in Unterordnern von `GAME` (lokal: `GAME\MagneticScrolls\<spiel>all\`), Web-Id = Pfad ohne Endung. Speichern = spieleigenes SAVE -> `SAVE\<spiel>_<name>.msav`. Tests: `MagneticWalkthroughTests` spielt die `.rec`-Loesungsskripte aus Magnetic (`src/Skald.Tests/Walkthroughs/Magnetic/`, Seed 12345, `#seed` setzt neu) fuer Pawn, Guild, Jinxter, Corruption, Fish!, Myth, Wonderland (+ MW-Fassungen); Dump per `MAGNETIC_GAME`/`MAGNETIC_REC`/`MAGNETIC_OUT`. Referenz: `ClaudeTools\MagneticWindows\Magnetic.exe` (versioniert per `git add -f` wie WinFrotz, GPL, Quellcode: github.com/DavidKinder/Magnetic); Skript abspielen + Transkript: `ClaudeTools\mag-ref.ps1 -Mag <.mag> -Rec <.rec> -Out <txt>` (File > Playback = Menue-ID 32773, File > Script = 32774, Startbild-Dialog wird vorher geschlossen); Jinxter-Transkript wortgleich zur Referenz (Skript endet absichtlich mit Bus-Tod). Spiele (Infocom wie Magnetic) werden in allen Unterordnern von `GAME` gesucht (Terminal-Auswahl und Web-Id = relativer Pfad, Spielstaende nur Dateiname, `.blb` neben der Story-Datei). Titelbild `<story>.png` (NUR PNG, andere Formate werden ignoriert) neben der Story-Datei: Terminal zeigt es vor dem Start als Sixel (Taste, ohne Warten bei `SKALD_AUTOMATION_PORT`), Web bei Auswahl im Overlay (`/cover?game=<id>`); bei Magnetic zusaetzlich Titel/Version/System aus dem Header (`MagneticGameInfo`, Undo-PC 0x26 gegen Tabelle aus Magnetic games.txt; Web `/gameinfo?game=<id>`). Z-Machine: Titel aus `Skald.Terminal/InfocomTitles.cs` (Release/Serial, Daten eblong.com/infocom), sonst Dateiname. Dateihandling GAME zentral in `Skald.Core/Config/GameLibrary.cs` (Tests `GameLibraryTests`). Animationen und Musik seit 2026-12-15 (s. Abschnitt 14); Jinxter13/Fish103-Skripte gehoeren zu Jinxter 1.30 (Archimedes) / Fish! 1.03 (Spectrum +3); vorhanden sind nur Jinxter 1.05 / Fish! 1.07 (C64, Undo-PC 0x488C/0x3F72) -> gegen diese laufen sie ohne Fehler, weichen aber inhaltlich ab (Fish-Passwort Television statt Eggs, Jinxter: 2 Zuege mehr -> Klaue verpasst); ohne passende Spieldateien nicht pruefbar, nicht im Repo. **Geprueft 2026-12-11 (kein Bug):** Bilder gibt es nur fuer bestimmte Raeume, Grafik ist am Start AUS (erst `graphics`), beides wie `Magnetic.exe`. Guild MW: `graphics` im Boot -> `griver`, auf Jetty/Scrub kein Bild (Referenz identisch); Wonderland: `graphics` -> bank, `e` -> grove, zurueck `w` kein neues Bild, `sw` -> lane, `w` -> plough, live in Referenz und Skald-Terminal gleich; Wonder.rec headless 103 Bilder, GuildColl.rec 34. **Seit 2026-12-11 Grafik standardmaessig an** (Benutzerwunsch): `MagneticMachine` schickt bei Version 4 + `.gfx` vor der ersten Eingabe und nach jedem Restart (`MagneticEmulator.Restarted`) ein verstecktes `graphics` (Ausgabe verworfen, Prompt bis nach dem Startbild zurueckgehalten); V1-3 starten ohnehin mit Grafik (dort wuerde `graphics` ausschalten). Test `Magnetic_Windows_GraphicsOnByDefault_AlsoAfterRestart`. Weiterer Live-Abgleich Magnetic gegen Magnetic.exe (ueber die ersten Zuege hinaus, Web mit Grafik-Standard) ist kein offener Punkt mehr (Benutzerentscheidung 2026-12-11). Unterschied nur in der Darstellung: Magnetic.exe hat ein festes Bildfeld oben (letztes Bild bleibt stehen), Skald zeigt Bilder inline im Text. Diagnose: `MAGNETIC_PICLOG=1` zum `Magnetic_Dump` schreibt `[PIC <name> <modus>]` in die Ausgabe. Referenz-Eingabe: `WScript.Shell` `AppActivate(<pid>)` + `SendKeys` (PostMessage WM_CHAR an das Hauptfenster wirkt nicht). README-Screenshots `docs/screenshots/terminal-{pawn,jinxter,wonderland}.png` + `web-carousel.png` (Karussell-Hinweis zeigte "No story files found", wenn die Sprachtexte vor der Spieleliste ankamen -> `buildCarousel` setzt den Hinweis jetzt immer aus der Liste).

### 0.5.1 Test-Fenster (Kurzfassung; Details in `CLAUDE_HISTORY.md`)
Fenster-Resize NUR per `Windows-MCP:App mode=resize` (ShowWindow/wt --maximized unzuverlaessig). Kein Tippen in
bereits offene Shells: `.ps1` (cd+Env+`dotnet run`) per `Start-Process wt.exe` frisch starten, auf Port 5199
warten. Windows Frotz hat keinen Automation-Socket. Bei Navigations-Lock `restart`.

---

### 0.4-0.7 Diagnose-/Automatisierungs-Details (ausgelagert nach `CLAUDE_HISTORY.md`, Abschnitt "Ausgelagert aus CLAUDE.md")
Kurz: Ground-Truth-Komposit per Python/PIL aus rohen Blorb-Bytes; GUI-Eingabe NUR per AutomationSocket (Port 5199);
`Screenshot.exe --title ...` (Fallback `ClaudeTools\fallback-screenshot.ps1`); `SKALD_IO_TRACE=<datei>` fuer IO-Trace;
Start-Process-Konsolen haben kein `WT_SESSION` (Sixel-Erkennung -> HalfBlock) -> `wt.exe` + `.ps1` nutzen. Nie ffmpeg beenden.

---

## 1. Projektübersicht

**Skald** ist ein modularer Interactive-Fiction-Interpreter (standards-konforme Z-Machine plus Magnetic Scrolls, TADS 3 und Level 9; Kopfzeile `App.Standard` in Terminal und Web) für Infocom-Textadventures
und moderne Interactive Fiction. Geschrieben in **C# / .NET 10**.

**Version: 1.6.0** (angehoben 2026-12-18, noch kein Git-Tag; letzter Tag `V1.5.0` = Release 1.5.0, 2026-12-16) — steht nur in `VERSION`, siehe Abschnitt 4.
Inhalt seit v1.1.0 (Sixel-Grafik, V6 im Web, Bild-Scaler, Quetzal-Stks-Fix u.a.): siehe `CHANGELOG.md`.

### Name & About-Text

> *In der Wikingerzeit war ein Skald ein Hofdichter und Geschichtenerzähler, der Sagen,
> Heldentaten und Geschichte mündlich überlieferte — lange bevor irgendetwas davon aufgeschrieben
> wurde. Wie sein namensgebender Vorgänger liest Skald Geschichten aus, die andere verfasst haben,
> und erweckt sie auf dem Bildschirm zum Leben. Der Name ehrt zugleich die Tradition der
> interaktiven Textadventures von Infocom, deren Spiele selbst ein Stück Literaturgeschichte sind.*

Englische Version analog. Beide Texte liegen in `Strings.resx` / `Strings.de.resx` unter
`About.NameExplain` — Terminal und Web teilen sich denselben `ILocalizer`, daher identischer
Text in beiden Oberflächen. **Niemals im C#-Code hardcoden.**

### Lokales Repo

```
C:\AI\Skald\
```

Einzige vorhandene Kopie auf der Maschine (verifiziert via Volltextsuche nach `Skald.sln`).
Der in einer früheren Doku-Version erwähnte Pfad `C:\Git\Skald\` existiert NICHT auf diesem
System — falls in alten Notizen erwähnt, ignorieren.

`git` ist jetzt über die Kommandozeile verfügbar (Version 2.54.0) — Remote `origin` zeigt auf
`https://github.com/feuster/Skald.git`, Branch `main`. Details und ein kritischer Befund zu
ungetrackten Build-Artefakten in Abschnitt 0.2.

---

## 2. Solution-Struktur

```
Skald.sln
VERSION                              Einzige Versionswahrheit (Build/Skripte lesen sie)
CHANGELOG.md                         Aenderungen je Version (bis 1.6.0; 1.1.0 dort
                                      nicht einzeln beschrieben)
src/
  Skald.Core/       Fundamentals: Result<T>, Interfaces, Config, Localization, Memory
  Skald.Classic/    ClassicMachine — v3, v4, v5
  Skald.Large/      LargeMachine   — v8, erbt ClassicMachine (PackingFactor=8)
  Skald.Graphic/    GraphicMachine — v6 (8 Windows, Pixel-Cursor, Blorb, PNG-Rendering via Sixel/Halbblock)
  Skald.Sound/      BlorbResourceMap, SoundPlayerFactory, plattformspezifische Player, SixelEncoder
  Skald.Persistence/ QuetzalService (Spielstände), ThemeService
  Skald.Terminal/   Spectre.Console TUI, Program.cs, ConfigLoader, ResxLocalizer
  Skald.Magnetic/   Magnetic Scrolls (.mag) — Port von Magnetic emu.c, GPL-2.0-or-later (COPYING im Ordner)
  Skald.Level9/     Level 9 (.l9/.sna) — Port von Level9 level9.c 5.3, GPL-2.0-or-later (COPYING im Ordner)
  Skald.Tads/       TADS 3 (.t3) — eigene T3-VM + TadsMachine-Adapter (MIT, Clean-Room), Details Abschnitt 0.3
  Skald.Web/        ASP.NET Core WebSocket + eingebetteter Browser-Client (kein eigener Entry-Point)
  Skald.Tests/      xUnit + MockIO, alle Unit-Tests (282)
assets/
  Banner_512x512.png, Icon_512x512.png, Icon_64x64.png, Pictogram_64x64.png   Vorlagen (Original, 1536x512 Banner)
  make-assets.py    Erzeugt daraus (py -3.13): icons/icon.ico (16-32 px Piktogramm, 48-256 px Wappen),
                    icons/skald-256.png (AppImage), banner.png (768x256), favicon.png
                    icon.ico = Exe-ApplicationIcon + MSI (ARPPRODUCTICON); banner.png/favicon.png in Skald.Web
                    eingebettet (WebAssets): Web /banner.png (Overlay + About), /favicon.png; Terminal zeigt das
                    Banner als Sixel (TerminalApp.WriteLogo: Startausgabe, Hauptmenue, About), sonst/unter 90
                    Spalten FigletText
installer/
  skald.wxs         WiX 5 MSI-Definition (perMachine, C:\Program Files\Skald\)
  build-msi.ps1     Lokales Build-Script (Default-Version: aus VERSION)
.github/workflows/
  ci.yml            GitHub Actions (seit 2026-12-10): Build+Test Windows/Linux je Push/PR, MSI+AppImage bei jedem Push/Tag v*/V*/"Run workflow", s. Abschnitt 14
.config/
  dotnet-tools.json WiX 5.0.0 gepinnt (kein OSMF Maintenance Fee)

Build-Artefakt-Ordner (NICHT automatisch synchron mit Quellcode — siehe Abschnitt 0):
publish/            Self-contained Publish-Output (manuell erzeugt, kann veralten)
dist/win-x64/        Weiterer Self-contained Build-Output (kann veralten)
release/             Erzeugte Setups (MSI, AppImage), ignoriert
GAME/ SAVE/ DATA/    Laufzeit-Verzeichnisse relativ zur jeweils ausgeführten .exe; nicht beschreibbar
                     (Program Files) -> %APPDATA%\Skald\<Ordner> (AppDirectoryService). MSI gibt Benutzern
                     Schreibrecht auf GAME und legt Desktop-Symbole Skald / Skald Web an. MSI (WiX 5):
                     WixUI_Minimal + Bilder aus assets\installer-*.bmp (make-assets.py), Deutsch per
                     eingebetteter Transformation 1031 (build-msi.ps1 baut en+de, COM-API), MajorUpgrade
                     entfernt jede installierte Version vorab (AllowDowngrades), Deinstallation ruft
                     `Skald.exe --uninstall-cleanup` (UninstallCleanup.cs, Ja/Nein, Standard Nein)
                     (bei `dotnet run` unter src\Skald.Terminal\bin\Debug\net10.0\win-x64\)
sdk/                 Lokaler SDK-Ordner (Zweck/Ursprung nicht im Detail geklärt)
```

---

## 3. Technologie-Entscheidungen (unveränderlich)

| Entscheidung | Wahl | Begründung |
|---|---|---|
| Framework | .NET 10 | Aktuelle LTS-Version |
| Fehlerbehandlung | `Result<T>` / `Result` | Keine unbehandelten Exceptions im Engine-Code |
| Plugin-Basisklasse | `abstract class MachinePluginBase` | Neue Methoden ohne Breaking Change |
| TUI | Spectre.Console 0.49.1 | MIT, cross-platform |
| i18n | .NET .resx + `IStringLocalizer` | Kein externer Dependency |
| Sound-Windows | NAudio 2.2.1 (MIT) | Native AIFF-Unterstützung |
| Sound-Linux | `aplay` via `Process.Start()` | Kein extra Dependency; aplay kann kein AIFF -> `BlorbResourceMap.AiffToWav` wandelt vorher in WAV |
| Sound-macOS | `afplay` via `Process.Start()` | Kein extra Dependency |
| Tests | xUnit + Moq | Standard im .NET-Ökosystem |
| CI | GitHub Actions | Windows + Linux Matrix |

### Wichtige Nicht-Entscheidungen

- **NAudio ist NICHT cross-platform für Playback.** `WaveOutEvent` und `WasapiOut` sind Windows-only.
- **v7 wird nicht unterstützt.** Fast nie verwendet, kaum Spiele.
- **`ClassicMachine` ist NICHT `sealed`** — `LargeMachine` muss davon erben.
- **Kein Trimming** (`PublishTrimmed=false`): Spectre.Console, ASP.NET Core und NAudio sind nicht
  trim-annotiert, generieren 100+ IL2026/IL2104-Warnungen. Self-contained SingleFile ohne Trimming
  ist ausreichend.
- **`PublishSingleFile=true` + `SelfContained=true` stehen unconditional im `.csproj`** (nicht
  unter einer Publish-Profile-Bedingung). Das bedeutet: bereits `dotnet build`/`dotnet run`
  erzeugt einen RID-spezifischen, self-contained-artigen Output unter
  `bin\Debug\net10.0\win-x64\` — spürbar langsamere Builds (~100s+ je Projekt beobachtet), aber
  funktional kein Bug.

---

## 4. Versionsverwaltung

**Einzige Wahrheitsquelle:** `VERSION`-Datei im Root. Eine Versionsanhebung = NUR `VERSION` aendern (+ CHANGELOG-Abschnitt); seit 2026-12-16 liest alles andere sie selbst:
- `src/Skald.Terminal/Skald.Terminal.csproj` → `<Version>` per MSBuild `$([System.IO.File]::ReadAllText(...VERSION))`, `<FileVersion>` = `$(Version).0`, `<InformationalVersion>` = `$(Version)`
- `installer/build-msi.ps1` (Vorgabe von `-Version`), `build.ps1`, `.github/workflows/ci.yml` (MSI + AppImage) lesen `VERSION`
- `installer/build-appimage.sh` bekommt die Version als Argument (Vorgabe `dev`) von `build.ps1`/CI

Gelesen zur Laufzeit aus `AssemblyInformationalVersionAttribute` (kein hardcoded String im Code,
identisch in Terminal `TerminalApp.Version` und Web `/about`-Endpoint):
```csharp
typeof(TerminalApp).Assembly
    .GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false)
    is AssemblyInformationalVersionAttribute[] { Length: > 0 } attrs
    ? attrs[0].InformationalVersion.Split('+')[0]
    : "1.0.0";
```

**`CHANGELOG.md`** bei jeder Versionsanhebung um einen Abschnitt ergaenzen (zuletzt 1.6.0).

---

## 5-13. Detailreferenz ausgelagert

Kern-Typen (Result, IZMachineIO, MachinePluginBase, InterpreterConfig, ZHeader, MemoryManager), Plugins (Classic/Large/Graphic inkl. Sixel-Rendering), WebSocketHandler, Sound, Themes, i18n, Web-Endpoints, Quetzal, Z-Machine-Spec-Anforderungen: siehe `docs/REFERENCE.md`. Kritische Fallen daraus: Spectre ignoriert `Console.*Color` (nur ANSI SGR); .resx-Umlaute als XML-Entities; `Restart()` nie parallel zu `Step()`; `Console.IsOutputRedirected` vor ANSI pruefen.

## 14. Phasenplan

| Phase | Ziel | Status |
|---|---|---|
| **1a** | v3 Core — Zork I spielbar | ✅ |
| **1b** | v3 vollständig — Czech.z3=100%, Quetzal stabil | ✅ |
| **2** | v4/v5 + Sound — Hitchhiker's, Praxix.z5=100% | ✅ |
| **3** | v8 + Web — Jigsaw (v8) im Browser | ✅ |
| **4** | v6 Grafik — GraphicMachine, Blorb-Callbacks | ✅ |
| **5** | Setup — Windows .msi + Linux .AppImage | ✅ |
| **6** | i18n + Themes + Web-Features (About, Sprachauswahl, Modal-Übersetzung) | ✅ (v1.1.0) |

### Offene Punkte

- Sound-Lautstaerke: logarithmisch wie WinFrotz (`FrotzSound::GetDecibelVolume`: -10 dB je Halbierung; `SoundVolume.Loudness` = x^(log2(10)/2)), gilt fuer Spiel-Lautstaerke 1-8 und Einstellung. `sound.volume` (0-255, Standard 255; im Terminal-Menue per Slider `TerminalApp.VolumeSlider`: Links/Rechts +-5, Hoch/Runter +-25, Pos1/Ende, Enter, Esc; Cursor dabei per `AnsiConsole.Cursor.Hide/Show` ausgeblendet, Test prueft `ESC[?25l`/`ESC[?25h` mit `EmitAnsiSequences`) skaliert Terminal (NAudio/afplay) und Web (HTML5 `audio.volume`); aplay und Systempiepton unveraendert. Lokale `config.json` mit 80 = Amplitude 0,15 (ca. -17 dB).
- Sound (2026-12-10 behoben, Ursachen): Symbol `WINDOWS` war nie definiert -> NAudio-Code nie kompiliert, Windows stumm (jetzt `DefineConstants` in Skald.Sound.csproj); Lautstaerke 1-8 wurde als /255 gerechnet; Wiederholungen ignoriert (`LoopStream`); Player schnitten 8 Bytes vom AIFF ab; NAudio `AiffFileReader` scheitert an Sherlocks AIFFs -> Windows spielt per `AiffToWav` + `WaveFileReader`. Sherlock `wait until 6` = Sound 17, Lautstaerke 3, 6 Wiederholungen (Test `SherlockSoundTests`). Offen: TLH-Timing und Sherlock-Sound anhoeren (nicht automatisierbar); Linux/macOS nicht live getestet. Web spielt Sound im Browser (`WebSoundPlayer` -> Nachricht `sound`, HTML5 Audio; Test `Web_Sherlock_SoundPlaysInBrowser`, in Chromium live geprueft: 6 x 1,52 s, Lautstaerke 0,375).
- v6 Bildrendering: umfangreiche Debugging-Historie (Bugs #35-81, siehe Abschnitt 16) — **aktueller
  Stand: Abschnitt 0.3.** WinFrotz-Vergleichsrunde 3 (bisherige Fenstergroesse) abgeschlossen.
  Bei breiteren Konsolen (208 Spalten) ist Bug #82 (Statuszeile von Kompass-Redraw uebermalt) gefixt;
  der zweite Befund (Seitenfluss-Einzugssprung) wurde per WinFrotz-Vergleich als KORREKTES,
  spec-konformes Verhalten identifiziert (kein Bug), s. Abschnitt 0.3.1.
- Veraltete Build-Artefakte in `publish/` und `dist/win-x64/` sollten regelmäßig neu erzeugt
  oder gelöscht werden, um Verwechslungen beim Testen zu vermeiden (siehe Abschnitt 0)
- **Lizenz:** Skald-Quellcode MIT (`LICENSE`); Binaries/Setups GPL-3.0-or-later (`LICENSING.md`, `COPYING` = GPLv3), weil xBRZ (GPLv3) und `Skald.Magnetic` (GPLv2+) enthalten sind. `build-msi.ps1` erzeugt per `installer\make-license-rtf.ps1` `installer\License.rtf` aus `LICENSING.md` + `COPYING` (Markdown entfernt, Tabelle als Liste, Absaetze neu umbrochen, nur ASCII); MSI installiert `LICENSING.md`, `COPYING.txt`, `LICENSE-MIT.txt`, `THIRD-PARTY-NOTICES.md`, AppImage nach `usr/share/doc/skald/`.
- **CI-Workflow** `.github/workflows/ci.yml` (seit 2026-12-10, laeuft auf GitHub): Job `test` = `dotnet build/test Skald.sln -c Release` auf windows-latest + ubuntu-latest (.NET 10.0.x, spielabhaengige Tests ueberspringen ohne `GAME/`, node vorinstalliert, TRX bei Fehler als Artefakt); Jobs `msi` (`installer\build-msi.ps1`) und `appimage` (`installer/build-appimage.sh` mit appimagetool/type2-runtime, `APPIMAGE_EXTRACT_AND_RUN=1`) bei jedem Push (main, Tags `v*`/`V*` wie `V1.2.0`) und "Run workflow", nicht bei PRs (damit das Badge auch die Setups abdeckt; das Badge zaehlt nur Push-Laeufe von main), Ergebnis als Artefakt (14 Tage) ohne ZIP (`archive: false`, Name = Dateiname wie lokal `skald-<Version>-<git describe>-<rid>.<ext>`; dauerhafte Downloads per Job `publish`: Tag `v*`/`V*` -> Release-ENTWURF mit MSI+AppImage (Benutzer veroeffentlicht von Hand), Push auf main -> Vorab-Release `latest` (Tag `latest` wird jedes Mal geloescht und auf den neuen Commit gesetzt, nur der neueste main-Build bleibt; `/releases/latest` zeigt dagegen weiter die letzte echte Version; lokal `git fetch --tags --force` wegen des wandernden Tags)). Job-Timeouts 30 min, Concurrency je Ereignis+Ref (manueller Lauf bricht Push-Lauf nicht ab). AppStream-Metadaten `installer/skald.appdata.xml`. README traegt Badges (CI, Release, Lizenzen, .NET, Plattform). Erster echter Lauf 2026-12-10 gruen (alle 4 Jobs). Linux-Tests vorab in WSL geprueft: 540/540 (WSL-Debian hat kein curl/git/CA-Zertifikate/libicu -> SDK-Tarball von Windows, Restore aus Windows-NuGet-Cache, Invariant-Globalisierung). Keine Coverage-Messung im CI (bei Bedarf `--collect "Code Coverage"` ergaenzen).
- **Magnetic Scrolls Animationen + Musik (2026-12-15, Benutzerentscheidung):** Animationen per `MagneticEmulator.AnimationSteps` (ms_animate, ganze Bilder je 100-ms-Schritt) -> `MagneticMachine.OnAnimation`; Terminal zeichnet per Sixel an Ort und Stelle, solange auf Eingabe gewartet wird (`TerminalIO.KeyWait`, Bildzeile aus `LineBreaks` zurueckgerechnet, Taste = letzter Schritt, weggescrollt = Abbruch), Web `animation`-Nachricht (PNG je Schritt, `ToPng`). Grove-Endbild pixelgleich zu Magnetic.exe. Musik: nur Wonderland hat `.snd` (6 SMF, Tempo im File = Tabelle) -> `Skald.Sound/MidiSynth` (eigener Synth -> WAV, ein Klang, Kanal 10 Rauschen), Terminal `LayeredSoundPlayer` Ebene `music` (ToWav erkennt MThd), Web Sound-Nr. 3000. Tests `Magnetic_Windows_AnimatedPicture_*`, `MidiSynthTests`. Musik noch nicht live angehoert (Raum mit Musik nicht gesucht). Titelmusik `<story>.mp3` (Pawn, Jinxter, Corruption, Fish!, Wonderland; Magnetic.exe spielt sie im Titeldialog): Terminal solange das Titelbild steht (vom Benutzer am 2026-12-15 angehoert: ok), Web Sound-Nr. 3001 auf Ebene `music` ab Spielstart; Web-Client stoppt alle Sounds bei Spielwechsel/Karussell. Terminal-[MORE] seit 2026-12-15 auch fuer V3-5/V8 und Magnetic (`TerminalIO.PageOutput`, nicht mit Automation-Port); Bildplatz per `TerminalIO.MakeRoom` im Spielhintergrund geloescht (freigeschobene Zeilen waren in Windows Terminal durchscheinend).
- `build.ps1` 2026-12-11 geprueft: MSI + AppImage entstehen, Windows-Setup vom Benutzer installiert und ok. Dabei behoben: unter Windows PowerShell 5.1 brach `make-license-rtf.ps1` ab (LICENSING.md ohne BOM als ANSI gelesen, Â vor ©) -> `Get-Content -Encoding UTF8`.
- v1.2.0 ist auf GitHub released; Git-Tag `V1.3.0` gesetzt (2026-12-11, lokal); nach dem Push erzeugt CI daraus einen Release-ENTWURF (MSI+AppImage), Veroeffentlichen macht der Benutzer
- `ClaudeTools/` ist komplett versioniert, inkl. `Screenshot.exe` und WinFrotz (`WindowsFrotz/Frotz.exe` + Sprach-DLLs, GPL, Quellcode liegt daneben; per `git add -f`, da `*.exe`/`*.dll` sonst ignoriert). Laufzeitdateien (`wf.pid`, `webshots/`) sind ignoriert und werden bei Bedarf neu erzeugt.

---

## 15. Testsuites / 18. Dateiliste / 19. Quellen

Siehe `docs/REFERENCE.md` (Testsuites, vollstaendige Dateiliste, Referenzquellen).

## 16. Bekannte Bugs

Vollständige Bug-Tabelle (#1–#44 + Detailhistorie): `CLAUDE_HISTORY.md` Abschnitt "Bug-Tabelle". Aktuelle Bugs (#87+) stehen in 0.3.

## 17. Umgebungshinweise

- **OS:** Windows 11 · **Build:** `dotnet build Skald.sln` aus `C:\AI\Skald\`
- **Tests** (Stand 2026-12-18: 864, Dauer ca. 6-10 s ohne `GAME\`, mit `GAME\` ca. 1:40 min wegen der TADS-Durchspiele; `src/Skald.Tests/test.runsettings` gilt immer: ganzer Lauf max. 20 min):
  - `dotnet test Skald.sln` = Standard. Ein gruener Lauf endet mit `Bestanden! ... Fehler: 0` bzw. `Testzusammenfassung: ... fehlgeschlagen: 0` und zeigt KEINE Warnung und keine Spielausgabe. Jede Warnung oder Fremdausgabe ist eine Abweichung und wird behoben, nicht hingenommen.
  - `dotnet build Skald.sln --no-incremental` und danach `dotnet test Skald.sln --no-build` = auch die Compiler-Warnungen sehen (ein inkrementeller Build ueberspringt unveraenderte Projekte und zeigt deren Warnungen nicht).
  - `dotnet test Skald.sln --filter "FullyQualifiedName~MidiSynth"` = nur passende Tests (Klasse/Methode). Mit `--logger "console;verbosity=detailed"` erscheint auch die `ITestOutputHelper`-Ausgabe (`_out.WriteLine`).
  - `dotnet test Skald.sln -blame-hang-timeout 5m -blame-hang-dump-type none` = nur wenn ein Lauf haengt oder der Testhost abstuerzt: nennt den haengenden Test (Sequence-Datei unter `TestResults`). Ein gruener Lauf meldet damit immer die Warnung "Datensammler Blame ... Sequence wird nicht generiert", das ist hier normal.
  - `dotnet test Skald.sln --collect "Code Coverage;Format=cobertura"` = Coverage (Datei unter `TestResults`, danach loeschen).
  - Ohne `GAME\` (frischer Klon, CI) ueberspringen spielabhaengige Tests still; Diagnose-Dumps per Umgebungsvariablen (z.B. `MAGNETIC_GAME`, `JOURNEY_KEYS`, `TADS_RAW_LOG`), siehe Abschnitt 0.3.
- **Shell: PowerShell** — Befehlsverkettung mit `;` statt `&&`
- **Claude hat direkten `Windows-MCP:PowerShell`-Zugriff** auf dieser Maschine — Build, Server-Start
  und HTTP-Verifikation sollten tatsächlich ausgeführt werden statt nur aus dem Quellcode geschlossen
  zu werden (siehe Abschnitt 0.1 für den vollständigen Workflow inkl. bekannter Fallstricke).
- **MCP-Filesystem-Roots:** `C:\AI\` und `C:\AI\Skald\` (NICHT `C:\Git\` — dieser Pfad existiert
  auf dem System nicht, frühere Notiz war falsch)
- **`git` verfügbar** (Version 2.54.0) — siehe Abschnitt 0.2 für Repo-Fakten und Diagnosebefehle.
- **Container:** Isolierter Linux-Docker für `bash_tool`/bash-artige Operationen — kein
  Windows-Build-Zugriff darüber; Windows-Build/Run läuft ausschließlich über
  `Windows-MCP:PowerShell` und `Windows-MCP:FileSystem`
- **`edit_file` (Filesystem-MCP)** scheitert bei Box-Drawing-Zeichen (U+2500) in `oldText`-Ankern
  → `Windows-MCP:FileSystem` mit `mode=write` und vollständigem Dateiinhalt nutzen
- **XML-Kommentare dürfen `--` nirgends enthalten** (XML 1.0 §2.5) — auch nicht in `.wxs`,
  `.csproj` etc.
- **XML-Entities in .resx:** Umlaute IMMER als XML-Entities (`&#228;` etc.) — MCP-Transport kann
  UTF-8 transformieren
- **Spectre.Console ignoriert `Console.BackgroundColor`/`Console.ForegroundColor`** — Theme-Farben
  nur via direkte ANSI SGR-Codes setzen, und siehe Bug #80: auch `AnsiConsole.Markup()` selbst
  braucht IMMER beide Farben explizit, sonst rendert Spectre eine eigene Standardfarbe
- **`Console.IsOutputRedirected` prüfen** vor ANSI-Ausgabe (Tests/CI würden ANSI-Codes im Log
  erhalten)
- **`Filesystem:create_directory` kann timeouten** — Workaround: `write_file` mit vollem Pfad
  legt Verzeichnis implizit an
- **`IHostBuilder.ConfigureHostOptions` erwartet zwei Lambda-Parameter**
  (`(context, options) => ...`), nicht einen — leicht zu übersehender Compile-Fehler
- **Mehrere veraltete Build-Artefakte auf der Platte** (`publish/`, `dist/win-x64/`,
  Root-MSI) — vor Diagnose von "Fix wirkt nicht"-Meldungen klären, welches Artefakt der
  Benutzer tatsächlich ausführt (siehe Abschnitt 0)
- **`Windows-MCP:PowerShell` kann transient timeouten** ("lokaler MCP-Server unresponsive" oder
  stiller Command-Timeout ohne Output) — einfachen Befehl (`Get-Date`) zur Diagnose erneut
  versuchen; meist danach sofort wieder normal
- **Lang laufende Prozesse (Web-Server, `dotnet run`/Spielsitzungen) immer mit Output-Redirect in
  Dateien starten** (`-RedirectStandardOutput`/`-RedirectStandardError`), nie synchron blockierend
  — sonst Tool-Timeout
- **Werkzeug-Verwechslung vermeiden:** Das generische `str_replace`-Werkzeug (ohne `Filesystem:`-
  oder `Windows-MCP:`-Präfix) operiert auf Claudes EIGENEM Linux-Sandbox-Container
  (`/home/claude`, `/mnt/...`), NICHT auf der Windows-Maschine. Für Dateien unter `C:\AI\Skald\`
  IMMER `Filesystem:edit_file` (MCP-Filesystem) oder `Windows-MCP:FileSystem` mit `mode=write`
  verwenden — sonst `File not found`-Fehler trotz existierender Datei.
- **CLAUDE_HISTORY.md existiert** (seit 24./25.08.2026) neben dieser Datei, im selben
  Repo-Root — vollständige Fassungen ausgelagerter Arbeitsnotizen und Bugs #30-58. Bei Bedarf
  fuer tiefere Forensik dort nachschlagen, siehe Hinweise in Abschnitt 0.2/0.3/16.
- **SKALD Testinstanzen** immer beenden, wenn nicht mehr benötigt

# CLAUDE.md

Behavioral guidelines to reduce common LLM coding mistakes. Merge with project-specific instructions as needed.

**Tradeoff:** These guidelines bias toward caution over speed. For trivial tasks, use judgment.

## 1. Think Before Coding

**Don't assume. Don't hide confusion. Surface tradeoffs.**

Before implementing:
- State your assumptions explicitly. If uncertain, ask.
- If multiple interpretations exist, present them - don't pick silently.
- If a simpler approach exists, say so. Push back when warranted.
- If something is unclear, stop. Name what's confusing. Ask.

## 2. Simplicity First

**Minimum code that solves the problem. Nothing speculative.**

- No features beyond what was asked.
- No abstractions for single-use code.
- No "flexibility" or "configurability" that wasn't requested.
- No error handling for impossible scenarios.
- If you write 200 lines and it could be 50, rewrite it.

Ask yourself: "Would a senior engineer say this is overcomplicated?" If yes, simplify.

## 3. Surgical Changes

**Touch only what you must. Clean up only your own mess.**

When editing existing code:
- Don't "improve" adjacent code, comments, or formatting.
- Don't refactor things that aren't broken.
- Match existing style, even if you'd do it differently.
- If you notice unrelated dead code, mention it - don't delete it.

When your changes create orphans:
- Remove imports/variables/functions that YOUR changes made unused.
- Don't remove pre-existing dead code unless asked.

The test: Every changed line should trace directly to the user's request.

## 4. Goal-Driven Execution

**Define success criteria. Loop until verified.**

Transform tasks into verifiable goals:
- "Add validation" → "Write tests for invalid inputs, then make them pass"
- "Fix the bug" → "Write a test that reproduces it, then make it pass"
- "Refactor X" → "Ensure tests pass before and after"

For multi-step tasks, state a brief plan:
```
1. [Step] → verify: [check]
2. [Step] → verify: [check]
3. [Step] → verify: [check]
```

Strong success criteria let you loop independently. Weak criteria ("make it work") require constant clarification.

---

**These guidelines are working if:** fewer unnecessary changes in diffs, fewer rewrites due to overcomplication, and clarifying questions come before implementation rather than after mistakes.
