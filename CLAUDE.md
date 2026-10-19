# CLAUDE.md — Skald Z-Machine Interpreter

> Vollständige Projektspezifikation, Architekturentscheidungen, Implementierungsdetails,
> Bug-Historie und Umgebungs-Erkenntnisse des Skald-Projekts.
> Ein neuer Claude-Chat kann mit dieser Datei das Projekt vollständig neu aufnehmen,
> ohne vorherigen Konversationsverlauf zu kennen.

---

## 0. Sofort lesen: Kritische Umgebungs-Erkenntnis

### 0.0 Arthur.z6 vs. WinFrotz (Okt 2026)
- Start: `ClaudeTools\launch-arthur.ps1` (Trace + Automation-Port 5199). Neu: Socket-Befehl `KEY:<zeichen>` sendet Tasten OHNE Enter (`KEY: ` = Leertaste); erstes Zeichen nach Start wird oft verschluckt, ggf. wiederholen. Ablauf: Restore-Prompt `n`, dann Titelbilder per Leertaste.
- WinFrotz-Eingabe: nur `PostMessage(hwnd, WM_CHAR=0x0102, zeichen, 1)` an `(Get-Process Frotz).MainWindowHandle` funktioniert; SendKeys/Klick nicht. Frotz.exe vorher `Unblock-File`.
- **Bug #123 gefixt:** (a) `WindowManager` loest Fenster `-3`/0xFFFD auf das aktive Fenster auf (Arthur zentriert Titelbilder per `get_wind_prop -3`; vorher 0 -> negative x/y, Bild unsichtbar). (b) Bilder in Fenstern 2-7 werden aus absoluter Pixelposition (Fenster-Ursprung + x/y) auf Zelle abgerundet und mit transparentem Rest-Padding gesetzt (Banner-Loch vs. Raumbild waren je bis 1 Zelle versetzt -> grauer Spalt). Live verifiziert (Churchyard).
- **Bugs #124-#127 (ZorkZero-Regression getestet):** #124 Banner-Repaint bei Palettenwechsel (nur wenn Window-7-Historie <= 4 Teile, sonst ZZ-Saeulen weg); #125 Sixel: transparente Pixel auf Spiel-Hintergrund flatten, nur wenn Bild < 60% Konsolenhoehe (sonst verdeckt ZZ-Saeulen-Overlay den Text); #126 SGR (Spielfarben) nach Sixel-Render neu setzen (Eingabe-Echo war hellgrau); #127 print_form (Ext 0x1A) ist Tabelle [len][ZSCII]..0, KEIN Z-String; output_stream 3 mit 3 Operanden schreibt 0-Wort ans Tabellenende. Debug: SKALD_TRACE_WIN3=1 dumpt Instruktions-Trace (ExecutionLoop, TraceSize 300) nach 	race-win3*.txt.
- **Bug #128 gefixt (Fenster-3-Meldungsbalken, Arthur):** Scroll-Region endet ueber Fenster 3 (`bottomLimit` aus win3.Y); nach DECSTBM Cursor wiederherstellen/Region hochscrollen (DECSTBM homed den Cursor -> Prompt ueberschrieb Text); `SuppressLineBreak` (kein LF in Fenster 3); CUP-VT beim Positionieren in Fenster 3; `BeforeBlockingRead`-Streifenrepaint (#96) endet ueber der Leiste (uebermalte den Balken - eigentliche Ursache). Alles nur aktiv wenn Fenster 3 Hoehe hat -> ZorkZero unberuehrt. 340/340 Tests (+9 `WindowManagerTests` fuer Fenster -3/0xFFFD). **Offen Arthur:** pixel-/farbgenauer WinFrotz-Vergleich (WinFrotz: weisser Balken ganz unten, schwarzer Hintergrund), 2 Leerzeilen zwischen Prompt und Balken pruefen, Walkthrough durchspielen (Save/Restore).
- **Bug #129 gefixt (grauer Fleck Merlin-Intro):** Auf Arthurs Text-Seiten blieben nie beschriebene Zellen (Zeilenrest, Zeilen unter dem Prompt) im Terminal-Grau 204 statt Spielgrau 181. `BeforeBlockingRead` fuellt sie jetzt (Zeilenende per `DumpScreen` ermittelt, `PaintWindow0Rows`), nur wenn keine Fenster-7-Historie, keine Bilder (`_windowBuffers`/`_canvas`) -> ZorkZero und Bildseiten unberuehrt. Pixeltest: 0 Pixel mit 204. 331/331 Tests.
- **Bug #130 gefixt (Arthur-Bildfarben):** (a) WinFrotz zeigt Arthurs Palette ROH (Pixelvergleich Szene/Banner gegen Blorb), ZorkZero gamma-aufgehellt -> `TerminalGraphicIO.PictureGamma` (false fuer Story `Arthur*`, in `TerminalApp` gesetzt); Titelbild jetzt farbgleich (+-1 durch 1%-Sixel-Aufloesung). (b) `RenderSixel`: grosse Few-Colour-Bilder mit Skalierung <=1,1 per Nearest statt Bilinear (exakte Palette, Trace `RenderSixel palette=14`). Windows Terminal gibt Sixel-Farben linear exakt wieder (Test). Church-Szene pixelverglichen: Skald +-2 gegen WinFrotz (153,120,84 vs 153,119,85). **Offen:** Titelbild/Sixel war 2x leer (Start: `dotnet run` braucht bis ~70 s, zu fruehe Screenshots; pic=2 einmal leer, nicht reproduzierbar); Arthur-Gamma-Ursache in WinFrotz unklar (gAMA identisch in ZZ/Arthur) -> per-Spiel-Schalter. 331/331 Tests.
- **Bug #131 gefixt (uneinheitlicher Hintergrund, Nutzerhinweis Screenshot):** Nach Voll-Clear (`EraseWindow -1/-2`) behielten nie beschriebene Zellen (Banner-Raender, Streifen unter dem Banner, obere Leiste) das Terminal-Grau 204 statt Spielgrau 181. `TerminalGraphicIO.EraseWindow` fuellt jetzt den ganzen Schirm per `PaintWindow0Rows` mit dem Spielgrau (Cursor wiederhergestellt); Bilder (transparent) liegen darueber. Church-Screenshot: 0 Pixel mit 204; ZorkZero-Sichtcheck unveraendert, einheitlich grau. 331/331 Tests.
- **Bug #132 gefixt (Arthur: Balken invertiert, Rahmenlinien, Text ueber Rahmen):** (a) Statuszeile (Fenster 1, Reverse) in `WriteStyledOnCanvas` invertiert gezeichnet (dunkler Balken 26, Schrift 181) statt Canvas-Sampling; Meldungsbalken Fenster 3 per `PaintMessageBar` (Hook `OnTextChunkWritten`) gleich invertiert ueber volle Breite (WinFrotz: weiss auf schwarz = Inverse zum Textfenster). (b) Rahmenlinien (pic 170/171, 2x100 px) fehlten nach Scroll: Replay in `BeforeBlockingRead` ueberspringt Bilder, die oberhalb der Scroll-Region starten (#106); hohe schmale Bilder (Hoehe > Breite) werden jetzt trotzdem replayt; waehrend des Replays wird die Scroll-Region zurueckgesetzt (Sixel am Regionende scrollte sonst um eine Zeile, Eingabe-Echo eine Zeile zu tief) und danach samt Cursor wiederhergestellt. (c) `RightAlignShift` nutzt min(Breite, rechte Fensterkante): Statuszeilentext ragte unter die rechte Saeule. ZorkZero-Sichtcheck (Start, ne, look): unveraendert. 331/331 Tests.
- **Bug #133 gefixt (Arthur Intro-Bild mit Grafikfehler):** Reproduktion (Nutzer): Start, N, Schwert-Bild, Enter, Intro-Text, Enter -> Seite mit Schwert + Merlin (pic 2, danach pic 3 bei x=121 y=76). Zwei Ursachen: (a) `ClampTargetRowPastHighWaterMark` (#60) schob pic 3 hinter die Text-Obergrenze von Fenster 0, die das 30-Zeilen-Bild pic 2 selbst auf Zeile 29 gesetzt hatte -> Bild auf 18-px-Streifen in Zeile 29 abgeschnitten; (b) die Randstreifen-Fuellung links neben Bildern (#77, `PaintWindow0Rows` in `DrawPicture`) malte Spielgrau ueber das darunterliegende Bild (graues Rechteck). Fix: Feld `_textSincePicture` (nur nach Fenster-0-Text darf ein neues Bild hinter die Marke geschoben werden) und `_overlayDraw` (Bild auf Bild: keine Randfuellung); `EraseWindow -1/-2` setzt `_lastPicRows`/`_textSincePicture` zurueck. Verifiziert per Screenshot (Merlin-Seite vollstaendig), ZorkZero Start + ne unveraendert, 331/331 Tests. Hinweis: `KEY:` + CR wirkt nicht als Enter; Enter per Leerzeile an den AutomationSocket senden.
- **Bug #134 gefixt (Meldungsbalken blieb stehen):** Arthur loescht Fenster 3 (`EraseWindow 3`) vor dem naechsten Befehl; WinFrotz zeigt danach nichts mehr, Skald liess die alte Meldung (z.B. "Hints have been disallowed ...") stehen. `TerminalGraphicIO.EraseWindow` malt jetzt die Balkenzeile(n) unterhalb der Scroll-Region mit dem Seitengrau neu (Cursor wiederhergestellt). Verifiziert: nach `hints off` Meldung sichtbar, nach `look` Zeile leer. 340/340 Tests.
- **Savegames/Durchspiel (17.-18.10.2026):** `ClaudeTools\saves\` (ungetrackt) mit `README.md`: 01 graveyard_torque_worn, 02 behind_gravestone_standing, 03 town_square_floyd_thanked, 04 outside_merlins_cave, 05 crystal_cave_bag. Restore: Datei nach `src\Skald.Terminal\bin\Debug\net10.0\win-x64\SAVE\Arthur_autosave.qzl` kopieren, Spiel starten, am Startprompt `y` (funktioniert); `save` im Spiel schreibt immer `Arthur_autosave.qzl` ohne Slot-Abfrage. Befehlsfolge: n, 3-4x Enter (Leerzeile an Socket), get torque, examine torque, examine crystal, hints off, wear torque | east, pray, west, hide behind stone, wait, yes (Frage), get up | out, south, ask idiot about invisible knight, ask idiot about himself, thank floyd | west, west, southwest, northwest, northwest | north, get bag, look into crystal ball. **WinFrotz-Vergleich Skald vs WinFrotz (Churchyard, Church, Behind gravestone, Town square, Meadow, Outside Merlin's cave): Banner, Szenenbilder, Farben, Rahmenlinien und Text stimmen ueberein; Crystal cave in WinFrotz nicht auswertbar (Fenstergroesse geaendert, Bild halb gezeichnet).** Hilfsskripte: `ClaudeTools\wf-send.ps1` (WinFrotz per WM_CHAR), `enter-send.ps1`.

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

---

### 0.3 AKTUELLER STAND — HIER ZUERST LESEN

**Tests: 331/331 gruen.** `config.json` `"theme"` bleibt DAUERHAFT `"default"`. Letzter Push: siehe `git log`;
Bei Sitzungsbeginn `git status` pruefen (ggf. uncommittete Arbeit).

**Bugs #87-#122 (v6-Grafik, WinFrotz-Pixelvergleich) alle behoben; Volltext in `CLAUDE_HISTORY.md` ("Ausgelagert 2026-10-10").** Kernlehren:
- Position/Groesse: echte Fontgroesse + uniforme Skalierung (#88), Subzell-Offset fuer Fenster 1/7 (#121), Fensterursprung AUFRUNDEN, sonst ueberzeichnen breite Saeulen den Text (#122).
- Rahmen (Fenster 7/1): Teile pro Frame sammeln und gebuendelt rendern (#114/#117), History bei neuem Frame (Banner bei 1,1) leeren (#120), Union-Render braucht Seitenfluss-Sonderfall (#115).
- Bilder: Exakt-Paletten bei <=16 Farben, APal-Gemeinschaftspalette (#109/#110/#113); kleine Icons in Realgroesse + Zellrest mit Spiel-Bg malen (#118/#119); Geister-Icons in Fenster 0 verwerfen (#116).
- Sonstiges: Eingabe-Echo-Leerzeile (#105), Statuszeilen-Hintergrund (#108), UNDO fuer GraphicMachine (#111/#112).

- **Durchspiel-Automatisierung (Stand 2026-10-09):** Runner `ClaudeTools/run-cmds.ps1 -Cmds "a;;b;;c"` (wartet auf stabilen Bildschirm, ~15 s/Befehl, Log `run.log`, bricht bei Tod ab, entfernt Clownsnase automatisch); Hilfen `zz-lib.ps1`, `route-sk.ps1` (Screenshot je Richtung), `montage.ps1`. Immer erst Prompt abwarten, nie blind takten. Der Jester setzt nach dem Tuerklingeln und im Postamt erneut eine Clownsnase auf. **Verifiziert:** Automations-`save`/`restore` schreibt/liest `bin\Debug\net10.0\win-x64\SAVE\ZorkZero_autosave.qzl` (Quetzal gueltig: IFhd Release 393/Serial 890714/Checksum 0x791c = Story, CMem/Stks ok; Restore bringt Raum, Moves, Inventar zurueck). Nur EIN Slot, benannte Slots (`save <name>`) fehlen noch. **Spielstand:** bis Conductor-Pit/Secret Passage gespielt (Schritt 2, Score 50). Problem: die Kerze aus dem Secret Passage ging verloren (Jester?), Fackeln brennen nur ca. 7 Zuege, Pit ist 15 Zuege entfernt, ohne Licht keine Geige/Taube. Plan: Neustart mit Save nach Prolog/Thronraum/Jester/Postamt/HQ und `i`-Check nach jedem Jester-Auftritt.
- **OFFEN:** (a) erledigt: keine Punkt-Reste in Lower Hall; (b) Zierbuchstaben und mehrfarbige Icons nicht neu gegen WinFrotz verglichen (Highway-Referenz grau = identisch; WinFrotz-Route per `AppActivate`+`SendKeys` auf `Windows Frotz`, Intro-Tasten verlieren leicht Eingaben); (c) Textabstand: WinFrotz nutzt Proportionalschrift, daher nur naeherungsweise vergleichbar. Route zum Highway: Intro (`ne,s,w,e,w,dive under table,wait,wait,get out`), `n,w,w` (Torch Room, `take guttering torch`), `e,e,s,d,sw` (Fackel ~12 Zuege, Dunkelheit = Tod). Text-Dump: AutomationSocket `SCREENDUMP`.

**Test-Regel:** Layout IMMER auch NACH Eingaben (Scroll) pruefen: `look`/`wait` per AutomationSocket senden
(`SKALD_AUTOMATION_PORT=5199`, Zeile Text -> "OK"), dann Screenshot. Vor `dotnet build` laufenden
`Skald`-Prozess beenden (DLL-Sperre). NIE ffmpeg beenden.

**OFFEN (Abweichungen zu WinFrotz):** Raumueberschrift nicht fett; Text Monospace statt proportional
(Terminal-Limit); kleine Farbkaestchen hinter Statuszeilentext (Canvas-Sampling pro Zelle); Spielbereich
960px breit, Rest ist Fensterfarbe. Nur bei 120x30 getestet — andere Groessen pruefen.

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
