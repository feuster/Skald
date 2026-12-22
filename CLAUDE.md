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
- **Stand Arthur/Shogun (V6 im Terminal, Volltext der Einzelpunkte: `CLAUDE_HISTORY.md`, "Ausgelagert 2026-12-20"):** Arthur Bugs #123-#139 gefixt; Titelbild bis Thronraum, Meldungsbalken, Zeitlimit-Ende und Farben (WinFrotz-Farben per `TerminalGraphicIO.BlackWhiteTheme`) stimmen mit WinFrotz ueberein. Headless-Test `ArthurWalkthroughTests` (Seed 1, `Walkthroughs/Arthur_Commands.txt`) spielt bis hinter den Thron; weiter nur mit dem Passwort-Gedicht der Packung (Loesung: ifarchive `infocom/hints/solutions/arthur.txt`; nach `hide behind stone`, `wait` kommen ZWEI Wartefragen, beide mit `yes`). Shogun: sechs Layout-Punkte gefixt (Randbreite, Terminal-Vergroesserung `EnsureTerminalSizeForPictures` / `SKALD_NO_RESIZE=1`, Seitenbild, ZSCII 11, Woerterbuch-Alphabet A1, Statuszeile Header 0x30); offen: Newline-Interrupt RM=2, Hervorhebung `Moves:`, schwarzer Bildrahmen, linker Randstreifen, Kursiv. Debug: `SKALD_TRACE_WIN3=1`, `SKALD_TRACE_OPS=1`, `SKALD_WATCH_VARS=83,102` (Trace-Dateien danach loeschen).
- **Arthur-Spielstaende:** `save` schreibt `Arthur_autosave.qzl` (kein Slot) nach `SAVE\` neben der Exe; Restore am Startprompt `y` (erstes Zeichen wird verschluckt). `ClaudeTools\saves\` sowie `wf-send.ps1`/`enter-send.ps1` fehlen auf dieser Maschine (WinFrotz-Eingabe per `PostMessage WM_CHAR`).
- **Test-Werkzeug-Lehren:** Screenshot nur mit vollem Pfad (`Screenshot.exe --title "powershell" --onlyfile <voller Pfad>.png`); Skald sucht `GAME\` relativ zum Build-Ordner (fehlt er: "Keine Story-Dateien"); `wt.exe` deutet `;` als Trenner -> Start ueber `.ps1`; Fenstergroesse NUR VOR dem Spielstart aendern; `Windows-MCP:Scroll` meiden; `dotnet build` und Port-Wartezeiten in getrennten Tool-Aufrufen.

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

### 0.2.3 Verfuegbare Agents (Agent-Tool, Stand 2026-12-20)

- **Eigene** (`~\.claude\agents\`, Regeln in der globalen CLAUDE.md): `scout` (schnelle Suche, Dateifindung, Log-Parsing, grosse Dateien zusammenfassen; Haiku) und `advisor` (Zweitmeinung bei Architektur/kritischer Logik/festgefahrenem Debugging; Opus, nur lesend, nicht fuer Trivialitaeten).
- **Eingebaut:** `general-purpose`/`claude` (Allzweck), `Explore` (lesende Faechersuche), `Plan` (Implementierungsplaene), `claude-code-guide` (Fragen zu Claude Code/API), `statusline-setup`, `web-fetch`.
- **Plugin `ecc` (fuer Skald relevant):** `csharp-reviewer`, `code-reviewer`, `security-reviewer`, `silent-failure-hunter`, `build-error-resolver`, `tdd-guide`, `e2e-runner`, `performance-optimizer`, `refactor-cleaner`, `code-simplifier`, `doc-updater`, `planner`, `architect`, `code-explorer`, `commit-reviewer`; dazu Reviewer/Resolver fuer weitere Sprachen (C++, Go, Rust, Java, Kotlin, Python, TS usw.).
- **Plugin `egm`:** Dokument-Reviews (`egm-structural`, `egm-style`, `egm-design`, `egm-comprehension`, `egm-zoom-out`, `egm-synthesizer` u.a.).
- Agents nur starten, wenn der Benutzer es wuenscht oder die Delegationsregeln der globalen CLAUDE.md greifen.

---

### 0.3 AKTUELLER STAND — HIER ZUERST LESEN

**Stand 2026-12-22: alle sieben Engines laufen (Terminal + Web; neu: Scott Adams (ScottFree), `docs/Scott-Plan.md`), Version 1.8.0 (in Arbeit, ohne Tag; letztes Release 1.7.0 = Tag `V1.7.0`, 2026-12-22). Tests: 927 gruen (2026-12-22, mit `GAME\` ca. 4 min). Details je Engine und Chronik: `CLAUDE_HISTORY.md`, "Ausgelagert 2026-12-20"; Plaene/Stand Glulx: `docs/Glulx-Plan.md`.**

| Engine | Projekt | Stand | Lizenz |
|---|---|---|---|
| Z-Machine V3-6, V8 (+ `.zblorb` direkt, `set_true_colour`) | Classic/Large/Graphic | fertig; V6 mit Sixel/Canvas gegen WinFrotz abgeglichen; offene Layout-Punkte unten | MIT |
| Magnetic Scrolls | `Skald.Magnetic` (Port emu.c) | alle Spiele inkl. Bilder, Animationen, Musik, Hints; Tests gegen die `.rec`-Skripte | GPL-2.0+ |
| TADS 3 | `Skald.Tads` (eigene T3-VM, Clean-Room) | nicht mehr "experimental"; 4 Spiele bis Ende gespielt, WebUI, Banner, Sound mit Warteschlange/Fades | MIT |
| Level 9 | `Skald.Level9` (Port level9.c 5.3) | A-code v1-v4, Strich- und Bitmapgrafik, mehrteilige Spiele, `.l9`/`.sna`; Rest siehe TODO | GPL-2.0+ |
| Glulx / Inform 7 | `Skald.Glulx` (eigene VM + Glk 0.7.6, Clean-Room nach `docs/specs`) | Phasen 1-5 fertig; Grafikfenster, Bilder (auch Umfluss), Farben, Sound, Hyperlinks (nur Web), Zeitgeber, Randfenster, Maus (Terminal + Web), Eingabe-Echo; Glulxercise 62/62, Superluminal/Counterfeit Monkey/Blue Lacuna gegen Gargoyle verglichen; Terminal-Speichern/Laden live durchgespielt (2026-12-20) | MIT |

| Hugo (`.hex` 2.2-3.1) | `Skald.Hugo` (eigene Engine, Clean-Room: Engine-Quelltext NIE lesen) | Terminal + Web, Bilder, WAV/MIDI/MP3, XM/S3M/MOD (stereo), Cinepak-Video; `memory.hex` durchgespielt; offen: Format 1, Rest in `docs/Hugo-Plan.md` "Offen" | MIT |
| Scott Adams / ScottFree (`.dat`) | `Skald.Scott` (eigene Engine, Clean-Room: `ScottCurses.c` NIE lesen) | Terminal + Web, Speichern; The Golden Baton bis zum Ende (Test, gleich der Referenz); Spiele und fremde Loesung (`1_baton_Walkthrough.txt`) nur lokal in `GAME\ScottAdams` | MIT |

**Gemeinsame Bausteine:** Adapter auf `IZMachineIO` je Engine (`MagneticMachine`, `TadsMachine`, `Level9Machine`, `GlulxMachine`, `HugoMachine`, `ScottMachine`), Spielstaende `SAVE\<spiel>_<slot>.{msav,t3sav,l9sav,glksav,hugosav,scsav}` ueber Slotdialoge (Terminal `PickSaveSlot`/`PickRestoreSlot`, Web-Dialog), Titelbild `<story>.png`, Blorb-Titelbild (`Fspc`), `ImageExtractor` (Disk-Images/Archive/Blorb nach `GAME/_extracted/`, Merker `.done`, Einstellung `autoExtractImages`), `GameLibrary` (Spielsuche in allen Unterordnern, `__MACOSX` und `.`-Ordner ignoriert). `GAME\Glulx`, `GAME\TADS`, `GAME\Inform7` (inkl. Bureaucrocy/Eden/Lunar Base 1 + Walkthrough) und `GAME\Z-Machine` (Teststories) und `GAME\Hugo` (`memory.hex`, Dragon Hunt) sind per `git add -f` im Repo; Original-Infocom, Magnetic Scrolls und Level 9 bleiben nur lokal.

**Referenzinterpreter (alle unter `ClaudeTools\`, lokal):** WinFrotz (Z-Machine, V6), `MagneticWindows\Magnetic.exe`, `QTads\QTads.exe`, `Level9\Level9.exe`, `Gargoyle\gargoyle.exe` (Glulx). Eingabe in Fremdfenster per `WScript.Shell` `AppActivate`+`SendKeys` (bei Gargoyle 80 ms je Zeichen), WinFrotz nur per `PostMessage WM_CHAR`.

**Tests und Diagnose-Dumps (ohne `GAME\` ueberspringen spielabhaengige Tests still):** `MagneticWalkthroughTests`, `TadsWalkthroughTests` (~90 s), `GlulxWalkthroughTests`, `Level9TestSuiteTests`, `Curses_FullSolution_WinsWith554Points`, `ArthurWalkthroughTests`, `JourneyWalkthroughTests`, `ZorkZeroWalkthroughTests`, `OpeningWalkthroughTests`, `HugoTests.Memory_Walkthrough_Survives`, `ScottTests.Baton_Walkthrough_Wins`. Dumps per Env: `MAGNETIC_GAME/REC/OUT`, `TADS_GAME/CMDS/KEYS/OUT` (+ `TADS_RAW_LOG`), `LEVEL9_GAME/CMDS/PICDIR`, `GLULX_GAME/CMDS/KEYS/OUT`, `JOURNEY_KEYS`, `OPENING_GAME/CMDS/OUT`, `ARTHUR_CMDS/OUT`, `HUGO_GAME/CMDS/KEYS/OUT` (`HUGO_KEYS` = Zahl der Tastendruecke; Spiele mit "Press any key" wie `memory` brauchen 1, sonst haengt der Test), `SCOTT_DIR` (+ `SCOTT_ROLL`, Vergleich mit der Referenz, `docs/Scott-Plan.md`), `SKALD_RANDOM_SEED=1`. Fallen: MockIO mit `EndWhenInputEmpty` laesst ueberzaehlige Tasten leere Zeilen spielen; Testhost-Absturz 0xC0000005 bei zu grossem Thread-Stack (Level 9: 16 MB) und `WinHttpGetProxyForUrl` (HttpClient mit `UseProxy=false`); die Claude-Code-Umgebung setzt `NO_COLOR=1` -> im Startskript `Remove-Item Env:NO_COLOR`.

**TODO (offen, nach Prioritaet egal):**
- Glulx: Mausklicks auf Grafikfenster im Terminal (Sixel ohne Pixelbezug); weitere Textpuffer-Fenster nur als Klartext-Block; Sound und Hyperlinks nur per Unit-Test geprueft (kein lokales Spiel nutzt sie); keine Raum-fuer-Raum-Vergleiche/vollen Durchspiele ausser den Kurz-Walkthroughs; `windowtest`/`imagetest`/`inputeventtest` aus `GAME\Glulx\UnitTests` nicht maschinell ausgewertet (nur die selbstpruefenden Spiele laufen als Test `UnitTestGame_ChecksItself`).
- Level 9: andere Bitmap-Formate (ausser PC1/PC2) und Spectrum-`.sna`/v2-v4-Spiele mangels Dateien nur teilweise getestet; Baender (`.cas`/`.tap`) nicht gelesen (MSX-Worm nicht erkannt).
- TADS 3: Ton unter Linux/macOS ungetestet (dort ohne Fades); Stack-Trace mit Quellort nur fuer Debug-Builds relevant; VM-Abkuerzungen (Regex leftmost-first, BigNumber 28 Stellen, `rand`-Vorlagen) und HTML-Luecken (`<body>`-Farben, Stile in Datentabellen, MIDI im Browser, Eingabe-Zeitlimits, Banner-Rahmen/Scrollbalken) nur bei Bedarf; `sendNetRequest`/Storage-Server/Uploads bewusst nicht.
- Images/Archive: Baender (CAS/TAP) nur bei Bedarf; Kopierschutz/Packer und verschluesselte Magnetic-Originaldisks nicht generisch loesbar.
- Magnetic: Jinxter 1.30/Fish! 1.03-Skripte passen nicht zu den vorhandenen Spieldateien (nicht im Repo); Titelmusik/Wonderland-Musik nicht live angehoert (Titelmusik im Terminal ja).
- Z-Machine: Inform-7-Z8-Spiele (Bureaucrocy, Lunar Base 1, Eden) nur bis zum ersten Raum bzw. kurz gespielt, nicht gegen WinFrotz verglichen; Abent (350 Punkte) nur der Anfang als Test; Sound-Timing (TLH, Sherlock) und Linux/macOS-Ton nicht automatisierbar.
- V6: offene Layout-Punkte Shogun (s.o.), Journey Teil II-IV (Walkthrough-Test), Arthur ab Passwort-Gedicht; Raumueberschrift nicht fett, Monospace statt Proportionalschrift (Terminal-Limit).
- README-Screenshots (`docs/screenshots/`, 1000 px breit): Fensterinhalt ohne Tab-Leiste, aufgenommen mit `wt.exe --size 120,36` und `ClaudeTools\Screenshot.exe`.
- Hugo: offene Punkte stehen in `docs/Hugo-Plan.md` "Offen" (Format 1, nur `memory` durchgespielt, Installer/Linux ungeprueft).
- Scott Adams (ScottFree): offene Punkte stehen in `docs/Scott-Plan.md` "Offen".
- Release: 1.7.0 ist veroeffentlicht (2026-12-22). Fuer weitere Releases: `VERSION` + CHANGELOG, Tag `V<x.y.z>`; Push/Release nur auf Anweisung des Benutzers.
Bei Sitzungsbeginn `git status` pruefen (ggf. uncommittete Arbeit).
**Browser-Grafik fuer V6 (seit 2026-11-29, committet; Stand 2026-12-02):** `--web` zeigt V6 jetzt per Canvas (`src/Skald.Web/WebGraphicIO.cs`), ZorkZero-Startbild stimmt mit WinFrotz weitgehend ueberein.
Volldokumentation (Architektur, Op-Format, Masse, Farben, Debug-Workflow, Tests, offene Punkte): **`docs/WEB_GRAFIK.md`**. **Shogun-Web 12-06:** Szene 1-4 gegen WinFrotz identisch (WEB_GRAFIK.md Abschnitt 10, dort Aufbau und Walkthrough-Fallen); offen Szene 5-18. Kernerkenntnis: WinFrotz laeuft mit Interpreter-Nr. 4 (Amiga), Skald meldete 6;
im Web ist 4 jetzt Standard (`IGraphicIO.AmigaInterpreter`). Tests: `ZorkZeroWalkthroughTests` + `src/Skald.Tests/Walkthroughs/ZorkZero_Commands.txt` (Prolog bis Schritt 3, Zufall per Env `SKALD_RANDOM_SEED=1` fixiert). Erledigt 12-02: Walkthrough Schritt 2+3, Scrollen ueber 25+ Zuege, Scullery-Margin-Fix (Cursor folgt Randaenderung am Zeilenanfang), Arthur Titel/Intro/Startbild identisch zu WinFrotz. **Erledigt 12-03/12-05:** Arthur-Statuszeile (Ursache: Stream-3-Breite, V6 Header 0x30, proportionale Space-Breite); leere Eingabe in Arthur (`erase_window -3` = aktuelles Fenster bei V6, wie Frotz `winarg0`; Commit d9bfc5a); Web-Client Char-Modus (Enter sendet LF statt leerem String durch `mobile-inp`-Handler, Pfeiltasten als ZSCII 129-132; Commit c13813f) -> Shogun-Menue im Web bedienbar, Szene 1 (Erasmus) startet; ClaudeTools aufgeraeumt (Commit f8445fe). Playwright-Treiber `ClaudeTools\pw-web.js` (Tasten/Befehle/Klick/State, Screenshot je Schritt; Details `docs/WEB_GRAFIK.md` Abschnitt 9). **Naechste Schritte (Details Abschnitt 8/9/11):** (1) Shogun-Web weisser Block war schon behoben (e333dbb). Journey im Web 12-08: Wrapping-Fix (`window_style`-Bits nach Standard: 0=wrap, 1=scroll, 2=transcript, 3=buffer), Intro bis Lavos stimmt mit WinFrotz; erledigt 12-08: Rahmen im Web als GfxFont-Bitmaps wie WinFrotz (`IGraphicIO.SetGraphicsFont`), Menue in Fixed-Font (Font pro Fenster wie Frotz), Menue-Bedienung im Web geprueft (fett wie WinFrotz), WEB_GRAFIK.md Abschnitt 11; (2) erledigt 12-08: `[MORE]` im Canvas geprueft (ZorkZero `l.l.l...`, Regel wie Frotz, WEB_GRAFIK.md Abschnitt 8 Punkt 2); (3) erledigt 12-08: ZorkZero Schritt 2+3 gegen WinFrotz identisch (Score 89); Schritt 4-8 im Test und gegen WinFrotz abgeglichen (WEB_GRAFIK.md Abschnitt 8 Punkt 1); Schritt 9-25 im Test `ZorkZero_Walkthrough_Komplett` (Spielende, 1000/1000 Punkte); 12-09 gegen WinFrotz je Schritt abgeglichen, nur Jester-Zufall weicht ab (WEB_GRAFIK.md Abschnitt 8 Punkt 1). Zeilenumbruch-Abweichungen bei anderer Fensterbreite sind laut Nutzer tolerabel, solange das Spiel-Layout intakt bleibt.

**Bugs #87-#122 (v6-Grafik, WinFrotz-Pixelvergleich) alle behoben; Volltext in `CLAUDE_HISTORY.md` ("Ausgelagert 2026-10-10").** Kernlehren:
- Position/Groesse: echte Fontgroesse + uniforme Skalierung (#88), Subzell-Offset fuer Fenster 1/7 (#121), Fensterursprung AUFRUNDEN, sonst ueberzeichnen breite Saeulen den Text (#122).
- Rahmen (Fenster 7/1): Teile pro Frame sammeln und gebuendelt rendern (#114/#117), History bei neuem Frame (Banner bei 1,1) leeren (#120), Union-Render braucht Seitenfluss-Sonderfall (#115).
- Bilder: Exakt-Paletten bei <=16 Farben, APal-Gemeinschaftspalette (#109/#110/#113); kleine Icons in Realgroesse + Zellrest mit Spiel-Bg malen (#118/#119); Geister-Icons in Fenster 0 verwerfen (#116).
- Sonstiges: Eingabe-Echo-Leerzeile (#105), Statuszeilen-Hintergrund (#108), UNDO fuer GraphicMachine (#111/#112).


**Test-Regel:** Layout IMMER auch NACH Eingaben (Scroll) pruefen: `look`/`wait` per AutomationSocket senden
(`SKALD_AUTOMATION_PORT=5199`, Zeile Text -> "OK"), dann Screenshot. Vor `dotnet build` laufenden
`Skald`-Prozess beenden (DLL-Sperre). NIE ffmpeg beenden.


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

**Skald** ist ein modularer Interactive-Fiction-Interpreter (standards-konforme Z-Machine plus Magnetic Scrolls, TADS 3, Level 9, Glulx/Inform 7, Hugo und Scott Adams (ScottFree); Kopfzeile `App.Standard` in Terminal und Web) für Infocom-Textadventures
und moderne Interactive Fiction. Geschrieben in **C# / .NET 10**.

**Version: 1.8.0** (angehoben 2026-12-22, noch ohne Tag; davor 1.7.0: Tag `V1.7.0`, 2026-12-22; davor 1.6.0: Tag `V1.6.0` = Release 1.6.0, 2026-12-20; davor `V1.5.0`, 2026-12-16) — steht nur in `VERSION`, siehe Abschnitt 4.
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
CHANGELOG.md                         Aenderungen je Version (bis 1.8.0; 1.1.0 dort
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
  Skald.Glulx/      Glulx (.ulx/.gblorb) — eigene VM + Glk-Schicht (GlkHost) + GlulxMachine-Adapter (MIT, Clean-Room), docs/Glulx-Plan.md
  Skald.Hugo/       Hugo (.hex) — eigene Engine (MIT, Clean-Room), docs/Hugo-Plan.md
  Skald.Scott/      Scott Adams / ScottFree (.dat) — eigene Engine (MIT, Clean-Room), docs/Scott-Plan.md
  Skald.Web/        ASP.NET Core WebSocket + eingebetteter Browser-Client (kein eigener Entry-Point)
  Skald.Tests/      xUnit + MockIO, alle Unit-Tests (Anzahl siehe Abschnitt 17)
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

**`CHANGELOG.md`** bei jeder Versionsanhebung um einen Abschnitt ergaenzen (zuletzt 1.8.0).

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
| **7** | Magnetic Scrolls (v1.3.0), TADS 3 (v1.4.0), Level 9 (v1.5.0) | ✅ |
| **8** | Glulx/Inform 7: VM, Glk, Adapter, Abnahme (Phasen 1-5, `docs/Glulx-Plan.md`) | ✅ (v1.6.0) |
| **9** | Hugo: eigene Engine, Terminal + Web (`docs/Hugo-Plan.md`) | ✅ (v1.7.0) |
| **10** | Scott Adams (ScottFree): eigene Engine, Terminal + Web (`docs/Scott-Plan.md`) | ✅ (1.8.0, unreleased) |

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
- **Tests** (Stand 2026-12-22: 927, Dauer ca. 6-10 s ohne `GAME\`, mit `GAME\` ca. 4 min wegen der Durchspiele (TADS, Curses, Glulx); `src/Skald.Tests/test.runsettings` gilt immer: ganzer Lauf max. 20 min):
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
