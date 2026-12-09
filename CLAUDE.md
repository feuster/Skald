# CLAUDE.md — Skald Z-Machine Interpreter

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
- **Arthur WinFrotz-Abgleich (Stand 2026-11-08):** Titelbild, Churchyard, Church, Behind gravestone, Town square, Meldungsbalken und Zeitlimit-Ende (Prompt `UNDO, RESTORE, ...`) stimmen mit WinFrotz ueberein; bei vollem Textfenster sitzt der Prompt wie in WinFrotz auf der untersten Textzeile. **Erweitert (2026-11-08): auch Meadow-Route, Outside Merlin's cave (Merlin-Bild, blauer Rahmen) und Crystal cave (Kristallkugel-Bild, `get bag`, `look into crystal ball`) stimmen mit WinFrotz ueberein; Arthur-Durchspiel ab Merlin's cave weiter offen.** WinFrotz-Lehre: nach `hide behind stone`, `wait` kommen ZWEI Wartefragen, beide mit `yes` beantworten (`no` -> Zeitlimit-Ende), dann `get up` etc. Titelbild "2x leer" war nicht reproduzierbar (Start-Timing, `dotnet run` bis ~70 s).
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
| `C:\AI\Skald\skald-1.1.0-win-x64.msi` | WiX-Installer | Von `installer\build-msi.ps1` erzeugt |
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
`sdk/` ab. **`GAME/` ist bewusst NICHT ausgeschlossen** — die Story-/Blorb-Dateien dort sind
versioniert, da sie auch als Testdaten dienen.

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

### 0.2.2 Gemma als Berater (lokales Ollama)

Lokal laeuft Ollama (`http://localhost:11434`) mit `gemma4:e4b` (ausserdem installiert: `gemma4:31b`,
`qwen3.8:27b`). Gemma bei geeigneten Aufgaben konsultieren: unabhaengige Code-Reviews, Fehleranalyse,
Pruefung von Implementierungsvorschlaegen, alternative Loesungsansaetze, Analyse groesserer Codebereiche.

**Regeln:**
1. Claude bleibt der Haupt-Agent.
2. Gemma wird bei geeigneten Aufgaben konsultiert.
3. Gemma den notwendigen Kontext mitgeben (Code, Diff, Fehlermeldung im Prompt).
4. Antworten von Gemma kritisch bewerten.
5. Vorschlaege nicht ungeprueft uebernehmen (gegen Code, Build und Tests pruefen).
6. Claude entscheidet ueber die endgueltige Umsetzung.
7. Gemma darf keine Aenderungen am Projekt eigenstaendig durchfuehren (nur Text rein, Text raus).

**Aufruf:** `ClaudeTools\ask-gemma.ps1 -PromptFile <datei> [-Model gemma4:e4b] [-NumCtx 32768]`
(HTTP-API, `stream=false`, `temperature 0.2`; Prompt-Datei im Scratchpad). Interaktiv: `ollama run gemma4:e4b`.
Dauer ca. 20 s bei ~1,4k Token Prompt. Dem Benutzer jeweils melden, was Gemma meinte und wie Claude es bewertet.

---

### 0.3 AKTUELLER STAND — HIER ZUERST LESEN

**Tests: 413/413 gruen.** `config.json` `"theme"` bleibt DAUERHAFT `"default"`. Letzter Push: siehe `git log`;
Bei Sitzungsbeginn `git status` pruefen (ggf. uncommittete Arbeit).
**Browser-Grafik fuer V6 (seit 2026-11-29, committet; Stand 2026-12-02):** `--web` zeigt V6 jetzt per Canvas (`src/Skald.Web/WebGraphicIO.cs`), ZorkZero-Startbild stimmt mit WinFrotz weitgehend ueberein.
Volldokumentation (Architektur, Op-Format, Masse, Farben, Debug-Workflow, Tests, offene Punkte): **`docs/WEB_GRAFIK.md`**. **Shogun-Web 12-06:** Szene 1-4 gegen WinFrotz identisch (WEB_GRAFIK.md Abschnitt 10, dort Aufbau und Walkthrough-Fallen); offen Szene 5-18. Kernerkenntnis: WinFrotz laeuft mit Interpreter-Nr. 4 (Amiga), Skald meldete 6;
im Web ist 4 jetzt Standard (`IGraphicIO.AmigaInterpreter`). Tests: `ZorkZeroWalkthroughTests` + `GAME/ZorkZero_Commands.txt` (Prolog bis Schritt 3, Zufall per Env `SKALD_RANDOM_SEED=1` fixiert). Erledigt 12-02: Walkthrough Schritt 2+3, Scrollen ueber 25+ Zuege, Scullery-Margin-Fix (Cursor folgt Randaenderung am Zeilenanfang), Arthur Titel/Intro/Startbild identisch zu WinFrotz. **Erledigt 12-03/12-05:** Arthur-Statuszeile (Ursache: Stream-3-Breite, V6 Header 0x30, proportionale Space-Breite); leere Eingabe in Arthur (`erase_window -3` = aktuelles Fenster bei V6, wie Frotz `winarg0`; Commit d9bfc5a); Web-Client Char-Modus (Enter sendet LF statt leerem String durch `mobile-inp`-Handler, Pfeiltasten als ZSCII 129-132; Commit c13813f) -> Shogun-Menue im Web bedienbar, Szene 1 (Erasmus) startet; ClaudeTools aufgeraeumt (Commit f8445fe). Playwright-Treiber `ClaudeTools\pw-web.js` (Tasten/Befehle/Klick/State, Screenshot je Schritt; Details `docs/WEB_GRAFIK.md` Abschnitt 9). **Naechste Schritte (Details Abschnitt 8/9/11):** (1) Shogun-Web weisser Block war schon behoben (e333dbb). Journey im Web 12-08: Wrapping-Fix (`window_style`-Bits nach Standard: 0=wrap, 1=scroll, 2=transcript, 3=buffer), Intro bis Lavos stimmt mit WinFrotz; erledigt 12-08: Rahmen im Web als GfxFont-Bitmaps wie WinFrotz (`IGraphicIO.SetGraphicsFont`), Menue in Fixed-Font (Font pro Fenster wie Frotz), Menue-Bedienung im Web geprueft (fett wie WinFrotz), WEB_GRAFIK.md Abschnitt 11; (2) erledigt 12-08: `[MORE]` im Canvas geprueft (ZorkZero `l.l.l...`, Regel wie Frotz, WEB_GRAFIK.md Abschnitt 8 Punkt 2); (3) erledigt 12-08: ZorkZero Schritt 2+3 gegen WinFrotz identisch (Score 89); Schritt 4-8 im Test und gegen WinFrotz abgeglichen (WEB_GRAFIK.md Abschnitt 8 Punkt 1); Schritt 9-25 im Test `ZorkZero_Walkthrough_Komplett` (Spielende, 1000/1000 Punkte); 12-09 gegen WinFrotz je Schritt abgeglichen, nur Jester-Zufall weicht ab (WEB_GRAFIK.md Abschnitt 8 Punkt 1). Zeilenumbruch-Abweichungen bei anderer Fensterbreite sind laut Nutzer tolerabel, solange das Spiel-Layout intakt bleibt.

**Bugs #87-#122 (v6-Grafik, WinFrotz-Pixelvergleich) alle behoben; Volltext in `CLAUDE_HISTORY.md` ("Ausgelagert 2026-10-10").** Kernlehren:
- Position/Groesse: echte Fontgroesse + uniforme Skalierung (#88), Subzell-Offset fuer Fenster 1/7 (#121), Fensterursprung AUFRUNDEN, sonst ueberzeichnen breite Saeulen den Text (#122).
- Rahmen (Fenster 7/1): Teile pro Frame sammeln und gebuendelt rendern (#114/#117), History bei neuem Frame (Banner bei 1,1) leeren (#120), Union-Render braucht Seitenfluss-Sonderfall (#115).
- Bilder: Exakt-Paletten bei <=16 Farben, APal-Gemeinschaftspalette (#109/#110/#113); kleine Icons in Realgroesse + Zellrest mit Spiel-Bg malen (#118/#119); Geister-Icons in Fenster 0 verwerfen (#116).
- Sonstiges: Eingabe-Echo-Leerzeile (#105), Statuszeilen-Hintergrund (#108), UNDO fuer GraphicMachine (#111/#112).

- **Durchspiel-Automatisierung (Stand 2026-10-09):** Runner `ClaudeTools/run-cmds.ps1 -Cmds "a;;b;;c"` (wartet auf stabilen Bildschirm, ~15 s/Befehl, Log `run.log`, bricht bei Tod ab, entfernt Clownsnase automatisch); Hilfen `zz-lib.ps1`, `route-sk.ps1` (Screenshot je Richtung), `montage.ps1`. Immer erst Prompt abwarten, nie blind takten. Der Jester setzt nach dem Tuerklingeln und im Postamt erneut eine Clownsnase auf. **Verifiziert:** Automations-`save`/`restore` schreibt/liest `bin\Debug\net10.0\win-x64\SAVE\ZorkZero_autosave.qzl` (Quetzal gueltig: IFhd Release 393/Serial 890714/Checksum 0x791c = Story, CMem/Stks ok; Restore bringt Raum, Moves, Inventar zurueck). **Korrektur 2026-12-08:** Stks war NICHT Quetzal-konform (Flags-Nibble = Argumentzahl statt Locals, Byte 6 = Locals statt Argumentmaske, kein Dummy-Frame fuer V1-5) -> WinFrotz "Error reading save file". Behoben in `ZStack.SerialiseFrames/DeserialiseFrames` (Dummy-Frame per Parameter: Classic/Large ja, Graphic nein; Frame-Pruefung wie Frotz: Byte vor Rueckkehr-PC = Ergebnisvariable); alte Skald-Spielstaende laden per Fallback weiter. Live geprueft (ZorkZero): Skald-Save in WinFrotz und WinFrotz-Save in Skald (WinFrotz haengt `.sav` an, Skald listet nur `*.qzl`). V3-5 nur per Unit-Test, nicht live gegen Frotz. Werkzeuge: `wf-lib.ps1` `WFFileCmd <befehl> <pfad>` (Dateidialog per Win32), `wf-run.ps1 -Cmds <datei> -Prefix <name>`, Dump-Test mit `ZORK0_SAVEDIR`. Nur EIN Slot, benannte Slots (`save <name>`) fehlen noch. **Spielstand:** bis Conductor-Pit/Secret Passage gespielt (Schritt 2, Score 50). Problem: die Kerze aus dem Secret Passage ging verloren (Jester?), Fackeln brennen nur ca. 7 Zuege, Pit ist 15 Zuege entfernt, ohne Licht keine Geige/Taube. Plan: Neustart mit Save nach Prolog/Thronraum/Jester/Postamt/HQ und `i`-Check nach jedem Jester-Auftritt.
- **OFFEN:** (a) erledigt: keine Punkt-Reste in Lower Hall; (b) Zierbuchstaben und mehrfarbige Icons nicht neu gegen WinFrotz verglichen (Highway-Referenz grau = identisch; WinFrotz-Route per `AppActivate`+`SendKeys` auf `Windows Frotz`, Intro-Tasten verlieren leicht Eingaben); (c) Textabstand: WinFrotz nutzt Proportionalschrift, daher nur naeherungsweise vergleichbar. Route zum Highway: Intro (`ne,s,w,e,w,dive under table,wait,wait,get out`), `n,w,w` (Torch Room, `take guttering torch`), `e,e,s,d,sw` (Fackel ~12 Zuege, Dunkelheit = Tod). Text-Dump: AutomationSocket `SCREENDUMP`.

**Test-Regel:** Layout IMMER auch NACH Eingaben (Scroll) pruefen: `look`/`wait` per AutomationSocket senden
(`SKALD_AUTOMATION_PORT=5199`, Zeile Text -> "OK"), dann Screenshot. Vor `dotnet build` laufenden
`Skald`-Prozess beenden (DLL-Sperre). NIE ffmpeg beenden.

**OFFEN (Abweichungen zu WinFrotz):** Raumueberschrift nicht fett; Text Monospace statt proportional
(Terminal-Limit); kleine Farbkaestchen hinter Statuszeilentext (Canvas-Sampling pro Zelle); 960px breit, Rest ist Fensterfarbe. Fenstergroessen geprueft (2026-11-08): 120x30, 1700x900, 900x520, 700x420 (Arthur), 900x520 (ZorkZero) — ok; Resize mitten im Lauf verschiebt das Layout (bekannte Einschraenkung, kein Absturz). Arthur-Durchspiel ab Meadow/Merlin's cave nicht neu gegen WinFrotz verglichen.

**OFFEN Shogun (Stand 2026-11-14, Vergleich mit WinFrotz, Walkthrough `GAME\Shogun_Walktrhough.txt`; Szene 1 bis FORE/Below Decks inkl. MORE geprueft, Rest offen):**
- **ERLEDIGT (14.11., MORE):** Frotz-line_count pro Fenster (WindowManager.CountLineForMore/ResetLineCounts; Reset bei Eingabe und erase_window; -999 = aus), `[MORE]` ueber NewlineObserver (GraphicMachine) und in Op_ScrollWindow vor Vollfenster-Scroll mit ungelesenem Text (Grund: WinFrotz fuellt das Fenster per Newlines bis MORE ausloest, Skald-Monospace ist frueher voll, Spiel sieht Cursor unten). `TerminalIO.MorePrompt` (Taste per Console.ReadKey, bei Playback uebersprungen). Shogun FORE -> Below Decks zeigt jetzt `[MORE]`. Arthur und ZorkZero geprueft: kein falsches [MORE] (ZorkZero-Automation: `ClaudeTools\launch-zorkzero-auto.ps1`, Port 5199).
- **ERLEDIGT (15.11., Scale2x):** Grafik-Option `Scale2x` (Settings-Menue, Config `Graphics.Scale2x`, wirkt ab naechstem Renderer-Start) ist in Commit 8daef6d enthalten; Testskript `ClaudeTools\launch-shogun-s2x.ps1`. Offen: Scale2x-Ausgabe visuell gegen WinFrotz/Normaldarstellung vergleichen.
- **ERLEDIGT (15.11., xBRZ):** zweiter optionaler Scaler `Skald.Sound.XBrz` (C#-Port der Referenz, Faktor 2-6, Referenz in `docs/xbrz/`): Config `Graphics.XBrz` / `graphics.xbrz`, CLI `--xbrz` / `--no-xbrz`, Settings-Menue "xBRZ-Grafik"; Vorrang vor Scale2x; Hook in `TerminalGraphicIO.ApplyPictureScale` (ein Pass mit groesstem ganzzahligem Faktor <= 6); `XBrzTests` (366 Tests gruen). Offen: visueller Vergleich xBRZ vs. Scale2x vs. aus (Shogun/Arthur), Lizenz GPLv3 der Referenz beachten.
- **ERLEDIGT (07.12., SharpScaler):** Eingebaute Scaler `Scale2x.cs`/`XBrz.cs` (+Tests, `docs/xbrz/`) entfernt; stattdessen Bibliothek SharpScaler 1.0.0 (`SharpScaler.All`, Pakete in `libs/nuget/` + `nuget.config`). Neu `Skald.Sound/PictureScaler.cs` (Familien scale2x/mmpx/scalefx/depixel/hqx/xbrz, Faktorwahl), Config `graphics.scaler` (alte Keys `scale2x`/`xbrz` werden migriert), CLI `--scaler <id>`, Terminal-Settings: eine Unterliste statt Einzelpunkte, Web: serverseitig in `WebGraphicIO.EmitPicture` + Web-Settings-Select "Picture scaler" (localStorage `sk_scaler`, mit `load` gesendet, live per Command `scaler`). `--help`/`-h` ergaenzt, CLI-Optionen in README.md. Tests: `PictureScalerTests.cs`. **Web-Schrift (V6-Canvas):** Default 20 px, folgt der Settings-Schriftgroesse beim Spielstart (`fontPx` in `load`, `WebGraphicIO.SetFontPx`), Hinweis + Neuverbindung per Restart bei Aenderung, siehe `docs/WEB_GRAFIK.md`. Commit steht aus.
- **ERLEDIGT (16.11., kein Bug):** Leerzeile oben im Textfenster nach Raumwechsel: Das Spiel scrollt 720 px und setzt den Cursor per set_cursor auf y=21 (= Zeile 1, 2. Zeile); WinFrotz macht dasselbe (y=14 bei 13-px-Zeilen), die Luecke ist dort nur kleiner (Fonthoehe 13 statt 20). Spielverhalten, keine Aenderung noetig.
- **OFFEN 2 (Stand 16.11.):** Shogun-Walkthrough parallel gegen WinFrotz bis `OPEN THE DESK` (Pilot's Cabin) geprueft: Text, Score/Moves (15/15), Bilder, Statuszeile, Pillars stimmen ueberein. Beobachtungen: (a) Skald zeigt nach Satzende-Doppelleerzeichen am Zeilenumbruch ein fuehrendes Leerzeichen (` Vinck pulls...`, ` Other members...`), WinFrotz bricht proportional anders um, ob Frotz es unterdrueckt ist ungeprueft; (b) `Cockroaches swarm on the floor.` im Passageway: am 14.11. nur in Skald, am 16.11. nur in WinFrotz sichtbar, also Zufallsereignis des Spiels (erledigt, kein Bug). Weiter ab `TAKE THE QUILL AND THE KEY`; Hilfsskript `ClaudeTools\sg-lib.ps1` (SK/WF/Shot), Befehle in Ketten von max. ~4 pro Tool-Aufruf (sonst Timeout).
- **OFFEN 3:** Interpreter-Zeile im Shogun-Menue kosmetisch (Skald "IBM 6.65", WinFrotz "Amiga 6.70"), niedrige Prioritaet.
- **OFFEN 4:** Fuehrendes Leerzeichen am Zeilenanfang nach Satzende-Doppelleerzeichen beim Umbruch (Shogun, siehe OFFEN 2a): pruefen, ob Frotz es unterdrueckt; ggf. in `WriteStyledTracked` (TerminalApp.cs) am Umbruch fuehrende Leerzeichen verwerfen.
- **OFFEN 5:** Visueller Vergleich Scale2x vs. xBRZ vs. aus (Shogun/Arthur) gegen WinFrotz; GPLv3-Lizenzhinweis der xBRZ-Referenz beachten.
- **OFFEN 6:** Arthur-Durchspiel ab Merlin's cave weiter gegen WinFrotz; ZorkZero: Zierbuchstaben/mehrfarbige Icons nicht neu verglichen; benannte Save-Slots fehlen (nur ein Autosave-Slot).

**OFFEN Journey (Stand 21.11.2026; Walkthrough `GAME\Journey_Walkthrough.txt`, Teil I bis Huette/Follow Smoke geprueft, Rest offen):**
- **ERLEDIGT (19.-21.11.):** Journey (Release 83, Serial 890706) meldet Interpreter-Nr. 4 (Amiga, wie WinFrotz) -> Routine 0x4DA4 setzt Flag G9F=1 -> oberer Rahmen "JOURNEY" wird gezeichnet (Shogun/Arthur bleiben bei 6, s. OFFEN 3); V6-Font 3 -> Box-Drawing (`ExecutionLoop.MapGraphicsFont`); `erase_window 0` mit Rahmen (row0<=1); kein Wrap-Umbruch in letzter Fenster-1-Zeile (`SuppressWidthBreak`, sonst Scroll-Versatz); `erase_line <pixels>` loescht nur diese Breite (`EraseLine(int)`); Textfenster 0 scrollt per eigenem Zeilenpuffer nur im eigenen Rechteck (`IGraphicIO.ManualWindow0Scroll`, nur Journey); Textfarbe und untere Rahmenlinie einheitlich grau. Refresh (Game > Controls) gegen WinFrotz geprueft: identisch (Textfenster danach leer).
- **Menue-Tasten Journey (aus Z-Code 0x540C + live):** Hoch/Runter = Eintrag, Rechts/Links = Spalte, Leertaste = in Befehlsspalte, Enter = waehlen, Anfangsbuchstaben der 1. Spalte = Direktwahl (`r`, `p`, `f`).
- **Pruefwerkzeuge (`ClaudeTools/`):** `jtest.ps1` (Start bis Lavos), `jkeys.ps1` (Tasten + Screendump, bricht ohne Fenster-Fokus ab), `jplay.ps1` (Tasten + Menue/Text/Rahmenpruefung kompakt), `jframe.ps1` (Rahmen per SCREENDUMP), `jpix.ps1` (Rahmen per Pixel), `zdis.py` (Z-Code-Disassembler).
- **Sherlock-Abgleich (V5):** `GAME/Sherlock_Commands.txt` (Befehlsliste; `!x` = Taste, `@if rx ? a : b`, `@re rx => vorlage $1`, `@until rx : cmd` fuer Zufallsstellen) wird von `SherlockWalkthroughTests` headless gespielt (`Sherlock_Dump`: `SHERLOCK_CMDS`/`SHERLOCK_OUT`, `ClaudeTools/shrun.ps1`). Gegen WinFrotz: `ClaudeTools/wf-run.ps1` (spielt die Liste per PostMessage, Transkript per script-Dialog + UI Automation), Auswertung `ClaudeTools/sh-compare.ps1`. Bekannte Zufallsunterschiede: Herzfrequenz, Passwort, Begleiter-Saetze.
- **VERWORFEN (Linienstaerke):** Skald-Rahmenlinien sind 2 px dick (WT-Box-Zeichen, bei dieser Zellgroesse nicht duenner), WinFrotz 1 px. Duenne Glyphen (U+2015, U+258F, U+2595) sind im Testfenster 1 px und lueckenlos, im Skald-Fenster mit Sixel-Bildern aber gestrichelt (3-4 px Luecke pro Zelle) -> zurueckgenommen.
- **J1 (weitgehend erledigt, Rest siehe "J1 noch offen"):** Rahmen per Sixel zeichnen, **als generische Grafik-Loesung** (auch fuer andere Faelle nutzbar). Idee: Textchunks, die Grafikzeichen sind (V6-Font 3; Bitmaps aus WinFrotz `GfxFont.bmp`, 256x24 px, 8x8-Glyphen fuer Zeichen 32..127), nicht als Unicode ausgeben, sondern als Bitmap in die Sixel-Ebene zeichnen; Terminalzelle mit Spiel-Hintergrund freihalten. Bausteine wiederverwenden: gebuendeltes Frame-Rendering (#114/#117/#120, Fenster 7/1) und Sixel-Renderer; allgemeine API z.B. "Glyph-/Primitiv-Overlay" (Rechteck, Linie, Glyph-Bitmap in Pixelkoordinaten), damit sich auch Linienstaerke, Zierbuchstaben und mehrfarbige Icons (s. OFFEN 6) damit loesen lassen. Fallback: Box-Drawing, wenn kein Sixel. Abnahme: `jpix.ps1` (Linien 1 px, lueckenlos), WinFrotz-Screenshot-Vergleich, Tests gruen; Shogun/Arthur duerfen sich nicht aendern (Flag nur fuer Journey).
  - **J1 Stand 22.11. (committet, ab 24.11. STANDARD an, nur Journey; Schalter `config.json` `graphics.frameOverlay` (Default true) und Env `SKALD_FRAME_BG=0`; Code in `FrameOverlay.cs` + Hooks `TerminalApp.cs`/`TerminalGraphicIO.cs`, Tests `FrameOverlayTests.cs`):** Rahmenglyphen (`┌┐└┘─│` + weisse `erase_line`-Linien) werden nicht mehr als Text geschrieben (`CaptureFrameChunk`/`EraseLine` -> `CaptureFrameGlyph(row,col,c)`), sondern als Zellen gesammelt und als transparentes 1-px-Sixel-Overlay gezeichnet (`RenderFrameOverlay` in `BeforeBlockingRead`). Im Skald-Fenster geprueft: Layout identisch zur Baseline, Linien 1 px scharf und lueckenlos, Menue-Navigation und Textwechsel ok, Fallback ohne Env = alter Stand, 391 Tests gruen.
  - **J1 Erkenntnisse:** (1) Windows Terminal skaliert Sixel vertikal ~0,95 (CSI 16t meldet 20 px, echte Zelle 19 px): waagerechte 1-px-Linien nur an der Zelloberkante (Bild-y = Zeile*20) scharf, in Zellmitte 2 px grau; senkrechte unkritisch. (2) Hohes Sixel am unteren Rand scrollt das Fenster: `ESC[?80h` (DECSDM) vor dem Sixel, `ESC[?80l` danach, ein Sixel ab (1,1). (3) C#-Falle: `"\x1b8"` ist ein Zeichen (U+01B8, gibt `?` aus) -> `\u001b8` benutzen. (4) Sixel bleibt stehen, bis Zellen ueberschrieben werden: bei `EraseWindow(-1/-2/1)` und Layout-Wechsel alte Overlay-Zellen mit Leerzeichen leeren (`ResetFrameOverlay`). (5) Text ueber Sixel-Hintergrund ueberschreibt nur die geschriebenen Zellen (getestet mit `ClaudeTools/test-sixel-bg.ps1`, `test-sixel-bg2.ps1`: Text-Aenderung, ECH, Backspace-Echo, opake/transparente Grafik drueber); transparentes Sixel zeigt den Hintergrund darunter weiter. (7) Kopfzeilen mit Text ("JOURNEY", "The Party"): Linie durch die Textmitte wie im Original, als Doppelzeile (Bildzeilen 9+10; eine einzelne Zeile in Zellmitte waere wegen der 0,95-Skalierung 2 px grau); erkannt ueber Nicht-Leerzeichen-Text zwischen den Waagerechten derselben Zeile (`FrameOverlay.TextRows`). Sixel-Seitenverhaeltnis `"20;19` zur Skalierungskorrektur getestet: wirkungslos (Windows Terminal streckt dann 2x). (6) Resize zerstoert den Journey-Bildschirm auch ohne Overlay (Skald unterstuetzt Live-Resize hier nicht), Sixel ausserhalb des Fensters geht beim Verkleinern dauerhaft verloren.
  - **J1 noch offen:** Stand 24.11. erledigt und vom Nutzer abgenommen: Balken als 3-px-Flaechen im Overlay, Overlay Standard, Linienenden schliessen an Senkrechte an, Menue-Auswahl in Journey invertiert (`BoldIsBright` -> SGR 7 in `TerminalApp.cs`/`TerminalGraphicIO.cs`, nur Journey; Reverse wird im Redraw-Pfad mit `ESC[27m` zurueckgesetzt), `graphics.frameOverlay` in config.json (+ `config.default.json`, `docs/REFERENCE.md`, Test). Erledigt 24.11.: (1) Settings-Menue-Eintrag `frameOverlay` ("Journey-Rahmen-Overlay", de/en, wirkt ab naechstem Spielstart). (2) Zellgroesse jetzt aus `GetRealFontPixelSize()` (CSI 16 t) per `FrameOverlay.SetCellSize` (Standard 10x20, Test vorhanden; mit anderer Schriftgroesse im Terminal noch nicht live geprueft). Offen: (3) Glyph-Bitmaps aus `GfxFont.bmp` als allgemeine Primitive - Befund 24.11. (statischer Scan nach `set_font`-Konstanten in GAME\*): Font 3 nutzen nur Journey (V6, nur die schon gemappten Rahmenzeichen) und BeyondZork.z5 (V5, Karte/Runen, `_graphicsFont` greift nur fuer V6); ZorkZero/Arthur/Shogun setzen nur Font 1 und 4, die Zierbuchstaben kommen also nicht ueber Font 3. Vor der Umsetzung klaeren, ob BeyondZork das Ziel ist; (4) Test-Skripte `ClaudeTools/test-sixel-*.ps1` sind ungetrackt (nur Referenz). Falle: eine laufende Skald-Instanz sperrt `bin\Debug\...`, dann scheitert der Build still (alter Stand im Sichtcheck) -> vorher beenden oder mit `-o` in ein Temp-Verzeichnis bauen.
- **OFFEN J2:** Journey-Walkthrough als Unit-Test soweit umsetzbar. Stand: `src/Skald.Tests/JourneyWalkthroughTests.cs` (9 Tests, je < 50 ms, ueberspringt ohne `GAME\Journey.z6`): Intro -> Lavos, Laden/Buy Map, Taverne/Minar annehmen, Weg bis Follow Smoke, Huette (Knock, Tell Truth, Look Around), Huette verlassen -> Stream-Ankunft (`HutProceed` = `RIGHT DOWN DOWN RIGHT ENTER`), Refresh. Eingabe = read_char-Tasten (`UP/DOWN/LEFT/RIGHT` = 129-132, Enter = `\n`, Leertaste, Buchstaben); Pruefung = Text Fenster 0 + Menuetext Fenster 1. Stream ist umgesetzt (`Journey_Stream_ElevationAtTag`: `StreamExamine` + `StreamFindGoldTwice` + `StreamElevationAtTag`; danach Lake-Szene "Minar dove in"). Lake ist umgesetzt (`Journey_Lake_Proceed`: ein `ENTER` -> Szene "narrow cave"; weiteres `ENTER` = Sackgasse "never see Minar again" mit Proceed/Back/Game). **Offen:** Cave laut Walkthrough "Cast glow on staff, enter pool" - im Cast-Menue der Cave-Szene stehen nur Mud/Elevation/Tremor/Rain/Wind (kein Glow); Menue-Eintraege der Szene (Enter-Eintrag, Pool) live mit `jkeys.ps1` klaeren. **Naechster Schritt:** Cave, dann Nymphs, River, Mountain (Ende Teil I), danach Teile II-IV soweit deterministisch. **Erkenntnis Menue-Navigation (Stream):** Cursor startet in Spalte 1 (Proceed/Game, nur Zeilen mit Eintrag); Leertaste springt in die Befehlsspalte (erste Zeile = Bergon: Get Advice, sonst direkt Praxix: Cast), DOWN wechselt die Zeile (Esher: Examine/Find Gold), Enter wiederholt denselben Befehl (Find Gold x2 = `ENTER ENTER`); Cast: Enter -> Untermenue, Enter -> Elevation, Zielliste Bergon/Esher/Minar/Tag. Nach einer Aktion steht der Cursor wieder in Spalte 1. Diagnose: `JourneyIO.Hi` (hervorgehobener Eintrag je read_char; Hervorhebung = Bold, Fenster-1-Koordinaten in Pixeln, 10x20) und `Ev`. **Allgemein:** Buchstabentasten wirken nur in manchen Menues (Huette: `k` = Knock), im Stream-Menue nicht; Enter fuehrt den gewaehlten Eintrag aus (Standard Proceed), Leertaste springt/oeffnet (z.B. Cast-Untermenue mit Elevation/Tremor/Wind/[cancel]); `e e ENTER` sprang unerwartet bis zur Lake-Szene. Die Menue-Logik live im Skald-Fenster mit `ClaudeTools/jkeys.ps1` (Parameter `-Keys`, `-Wait`, `-Rows`) nachvollziehen, dann als Tastenskript in die Tests uebernehmen. Grenzen: Zufall -> Seed fixieren, Timeout-Reads, Bilder/Sound nicht pruefbar. Vorlage: `ShogunWalkthroughTests.cs`.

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

**Skald** ist ein modularer, standards-konformer Z-Machine Interpreter für Infocom-Textadventures
und moderne Interactive Fiction. Geschrieben in **C# / .NET 10**.

**Version: 1.1.0** — synchron in `VERSION`, `Skald.Terminal.csproj`, `installer\build-msi.ps1`.
Build und Tests zuletzt grün verifiziert (Exit Code 0, 329/329 Tests grün).

**Seit v1.1.0 hinzugefügt (noch ungetaggt):** Console-Sixel-Grafikunterstützung für v6-Bilder
(`Skald.Sound.SixelEncoder` + `Skald.Terminal.SixelCapability`, Config-Abschnitt `"graphics"`,
CLI-Flag `--graphics`) — Details in Abschnitt 6 (GraphicMachine) und 5.5 (InterpreterConfig).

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
VERSION                              Einzige Versionswahrheit: "1.1.0"
CHANGELOG.md                         VERALTET — beschreibt Stand v1.0.0, nicht aktualisiert
                                      seit v1.1.0 (erwähnt fehlendes v6-Rendering, fehlenden
                                      Save-Slot-Picker, die beide inzwischen existieren).
                                      Nicht blind vertrauen.
src/
  Skald.Core/       Fundamentals: Result<T>, Interfaces, Config, Localization, Memory
  Skald.Classic/    ClassicMachine — v3, v4, v5
  Skald.Large/      LargeMachine   — v8, erbt ClassicMachine (PackingFactor=8)
  Skald.Graphic/    GraphicMachine — v6 (8 Windows, Pixel-Cursor, Blorb, PNG-Rendering via Sixel/Halbblock)
  Skald.Sound/      BlorbResourceMap, SoundPlayerFactory, plattformspezifische Player, SixelEncoder
  Skald.Persistence/ QuetzalService (Spielstände), ThemeService
  Skald.Terminal/   Spectre.Console TUI, Program.cs, ConfigLoader, ResxLocalizer
  Skald.Web/        ASP.NET Core WebSocket + eingebetteter Browser-Client (kein eigener Entry-Point)
  Skald.Tests/      xUnit + MockIO, alle Unit-Tests (282)
assets/icons/
  icon-512.svg      Runenstein + Cursor-Symbol (PNG/.ico-Export noch ausstehend)
installer/
  skald.wxs         WiX 5 MSI-Definition (perMachine, C:\Program Files\Skald\)
  build-msi.ps1     Lokales Build-Script (Default-Version: 1.1.0)
.github/workflows/
  ci.yml            Build + Test auf Windows + Linux, MSI bei Release
.config/
  dotnet-tools.json WiX 5.0.0 gepinnt (kein OSMF Maintenance Fee)

Build-Artefakt-Ordner (NICHT automatisch synchron mit Quellcode — siehe Abschnitt 0):
publish/            Self-contained Publish-Output (manuell erzeugt, kann veralten)
dist/win-x64/        Weiterer Self-contained Build-Output (kann veralten)
skald-1.1.0-win-x64.msi  Erzeugter Installer im Repo-Root
GAME/ SAVE/ DATA/    Laufzeit-Verzeichnisse relativ zur jeweils ausgeführten .exe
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
| Sound-Linux | `aplay` via `Process.Start()` | Kein extra Dependency (Hinweis: versteht kein AIFF nativ) |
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

**Einzige Wahrheitsquelle:** `VERSION`-Datei im Root (aktuell `1.1.0`).

Daraus abgeleitet (müssen bei jedem Release synchron gehalten werden):
- `src/Skald.Terminal/Skald.Terminal.csproj` → `<Version>`, `<FileVersion>`, `<InformationalVersion>`
- `installer/build-msi.ps1` → `param([string]$Version = "...")`
- `CLAUDE.md` → "Version: X.Y.Z" in Abschnitt 1

Gelesen zur Laufzeit aus `AssemblyInformationalVersionAttribute` (kein hardcoded String im Code,
identisch in Terminal `TerminalApp.Version` und Web `/about`-Endpoint):
```csharp
typeof(TerminalApp).Assembly
    .GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false)
    is AssemblyInformationalVersionAttribute[] { Length: > 0 } attrs
    ? attrs[0].InformationalVersion.Split('+')[0]
    : "1.0.0";
```

**`CHANGELOG.md` ist NICHT Teil dieser Synchronisation** und seit v1.0.0 nicht mehr aktualisiert
— bei Bedarf separat pflegen.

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

- TLH Sound-Timing: Release-Erkennung (219/221) implementiert, Feinabstimmung ausstehend
- v6 Bildrendering: umfangreiche Debugging-Historie (Bugs #35-81, siehe Abschnitt 16) — **aktueller
  Stand: Abschnitt 0.3.** WinFrotz-Vergleichsrunde 3 (bisherige Fenstergroesse) abgeschlossen.
  Bei breiteren Konsolen (208 Spalten) ist Bug #82 (Statuszeile von Kompass-Redraw uebermalt) gefixt;
  der zweite Befund (Seitenfluss-Einzugssprung) wurde per WinFrotz-Vergleich als KORREKTES,
  spec-konformes Verhalten identifiziert (kein Bug), s. Abschnitt 0.3.1.
- Linux Sound: `aplay` versteht kein AIFF — `ffplay` wäre robuster (nicht kritisch, TLH läuft
  primär auf Windows)
- Icon: PNG-Exporte und `.ico` aus `icon-512.svg` noch zu erstellen
- `CHANGELOG.md` seit v1.0.0 nicht aktualisiert — bei Bedarf nachziehen
- Veraltete Build-Artefakte in `publish/` und `dist/win-x64/` sollten regelmäßig neu erzeugt
  oder gelöscht werden, um Verwechslungen beim Testen zu vermeiden (siehe Abschnitt 0)
- VERSION (`1.1.0`) noch nicht auf das Sixel-Feature hochgezogen — Release-Entscheidung liegt
  beim Benutzer
- **`ClaudeTools/` ist teilweise ungetrackt** (u.a. `launch-zz-verify.ps1`,
  `launch-zz-baseline.ps1`, `winfrotz-reference-banquethall.png`) — Benutzer hat noch nicht
  entschieden, ob committen oder per `.gitignore` ausschließen (s. Abschnitt 0.6). Nicht
  eigenständig entscheiden.

---

## 15. Testsuites / 18. Dateiliste / 19. Quellen

Siehe `docs/REFERENCE.md` (Testsuites, vollstaendige Dateiliste, Referenzquellen).

## 16. Bekannte Bugs

Vollständige Bug-Tabelle (#1–#44 + Detailhistorie): `CLAUDE_HISTORY.md` Abschnitt "Bug-Tabelle". Aktuelle Bugs (#87+) stehen in 0.3.

## 17. Umgebungshinweise

- **OS:** Windows 11 · **Build:** `dotnet build Skald.sln` aus `C:\AI\Skald\`
- **Tests:** `dotnet test Skald.sln` (328 Tests)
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
