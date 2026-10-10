# CLAUDE.md — Skald Z-Machine Interpreter

> Vollständige Projektspezifikation, Architekturentscheidungen, Implementierungsdetails,
> Bug-Historie und Umgebungs-Erkenntnisse des Skald-Projekts.
> Ein neuer Claude-Chat kann mit dieser Datei das Projekt vollständig neu aufnehmen,
> ohne vorherigen Konversationsverlauf zu kennen.

---

## 0. Sofort lesen: Kritische Umgebungs-Erkenntnis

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

**Tests: 330/330 gruen.** `config.json` `"theme"` bleibt DAUERHAFT `"default"`. Letzter Push: siehe `git log`;
Bei Sitzungsbeginn `git status` pruefen (ggf. uncommittete Arbeit).

**Bugs #87-#110 (WinFrotz-Pixelvergleich, Referenz ClaudeTools\winfrotz-reference-banquethall.png; Details in CLAUDE_HISTORY.md):** #87 Header 0x26/0x27; #88 echte Fontgroesse+uniforme Bildskalierung; #89 Newline-Countdown; #90 Sixel-Exaktpalette; #91 Gamma; #92 Restflaeche; #93-#95 Umbruch/Seitenfluss/Newline-Interrupt; #96 Spielgrau 181; #97 scroll_window; #98 Ueberschrift fett; #99 Icon unter Ueberschrift; #100-#104 Restart-Streifen, Bannertext, bg=9, Saeule, Intro-Abstand.
- **#105 Leerzeile nach Eingabe-Echo:** Spiel r0012 gibt Echo+new_line mit output_stream -1 (nur Transkript) aus; Skald zeigte new_line/print_ret/print_table trotzdem. Fix: ExecutionLoop.NewLine() beachtet Stream 1/3; ReadLineInline-Enter setzt _column/_prevLineCol und ruft AfterLineBreak. Live gegen WinFrotz (NE/inventory/look) verifiziert.

- **#106 Saeulen fehlten bei 150x40:** Replay-Filter `startRow < top` verwarf Saeulen (Startzeile 6, Window-0-Top 7 wegen Rundung bei 4x-Skalierung) -> Toleranz 1 Zeile. **#107 Prompt/Eingabe-Drift (Scroll um 1 Zeile pro Render):** Sixel-Bild mit Hoehe 800px (nicht durch 6 teilbar) am Viewport-Boden wird vom Terminal aufgerundet -> scrollt; Bild jetzt auf Vielfaches von 6 gekuerzt. Beide bei 150x40 gegen 120x30 verifiziert (Test: `wt.exe --size 150,40 pwsh ...`; `App resize` greift nicht).

- **#108 Dunkler Fleck hinter Status-Text bei 100x25:** `SampleCanvasBg` mittelte die Zellfarbe (Banner-Kante/Schatten -> dunkler); jetzt dominante Farbe. 100x25 und 180x50 geprueft (Rest: duenne dunkle Linie unter "Moves:" = Banner-Schattenkante, kosmetisch).

- **Scullery ohne Raumicon = korrekt:** WinFrotz zeigt dort ebenfalls keins (live verglichen, Kompass nur 'S').
- **#110 Abdeckung (offline geprueft):** ALLE 2106 Pict-Bilder in ZorkZero.blb haben <=16 Farben und max. 320x200 -> Exakt-Paletten-Pfad gilt fuer jedes Spielbild; weitere Zierbuchstaben-Vergleiche sind nicht noetig.
- **#113 Adaptive Paletten (APal, Highway-Icon grau statt braun):** WinFrotz hat EINE gemeinsame 16-Farben-Bildschirmpalette (`FrotzGfx::m_screenPalette`). Blorb-Chunk `APal` listet 172 Bilder ohne eigene Palette (alle Raumicons `pic=205..`, Kompass-Ebenen 17/10/9.., `pic=440`); sie werden mit dieser Palette gemalt (Pixelindex 6 = Icon-Farbe, 7 = Kompass-Grau). Jedes andere indizierte PNG schreibt beim Zeichnen seine ersten <=16 Eintraege in die Palette (Banner `pic=497` idx6=662200 braun; Stein-Rahmen `pic=499` idx6=444444 grau). Skald: `BlorbResourceMap.AdaptivePictures`, `PngImage.Indices/Palette`, `IGraphicIO.SetAdaptivePictures`, `TerminalGraphicIO.ApplyAdaptivePalette` (ersetzt `RemapEgaKeyColours` fuer indizierte Bilder; Hack nur noch Fallback ohne APal).
- **#114 Rahmen-Flackern (Saeulen, dann Steinmuster drueber):** jedes Window-7-Teilbild loeste sofort Compose+Sixel (970x600) aus. Jetzt `_pendingWin7Wb`: Window-7-Zeichnen (auch Replay) merkt nur vor, `FlushPendingWin7()` rendert EINMAL bei SetWindow weg von 7 und am Ende von `BeforeBlockingRead`. Raumwechsel: 8 -> 5 Vollbild-Renderings (Rest = 4 Kompass-Ebenen in Fenster 1, noch einzeln gerendert).
- **#115 Seitenfluss bei Union-Render:** Icon (z.B. Highway) wird mit Window-7-Rahmenlagen zu 960x600-Union gemerged -> `cellWidth` = 96 Spalten, Seitenfluss wurde uebersprungen, Text lief unters Icon. Jetzt bei `composed` groesser als `scaled`: Breite/Hoehe/Position vom Icon selbst (`isUnion`).
- **#116 Geister-Icons (Fenster 0):** `_windowBuffers[0]` blieb nach dem Scrollen erhalten; alte Icons wurden bei jedem Window-7-Compose (`layers=7`) und von neuen Icons gleicher Position (Highway ueber Torch-Room-Icon) erneut gemalt -> doppelte Icons, Fackel-Icon ueber Text der Lower Hall. Jetzt `_win0Sealed` (gesetzt bei Text in Fenster 0 via `OnTextChunkWritten`): naechstes Fenster-0-Icon verwirft die alten Buffers, `ComposeAndRender` ignoriert versiegelte Fenster-0-Layer fuer fremde Trigger. Live verifiziert (Highway: 1 Icon, Text daneben, keine Reste).
- **#117 Kompass-Ebenen gebuendelt:** Window-1-Bilder werden wie Window-7-Rahmenteile gesammelt (`_pendingWin7Wb`/`_pendingWin`, Flush bei SetWindow-Wechsel und `BeforeBlockingRead`); Raumwechsel: 8 -> 1 Vollbild-Rendering. APal-Test (`PngDecoderTests.Decode_IndexedPng_ExposesIndicesAndPalette`) ergaenzt, 331 Tests gruen.
- **#118 Raumicon-Form/Textabstand:** kleine Few-Colour-Icons (<=400px, <=16 Farben) wurden auf ganze Zellen gestreckt (63x63 -> 70x80, Text klebte am Icon). Jetzt reale Pixelgroesse (`smallIcon` in RenderSixel); Zellrest = Luecke zum Seitenfluss-Text (~11%, WinFrotz 14%). Live Torch Room (`n,w,w,look` ab Great Hall) vs. WinFrotz geprueft. Intro: nach `get out` mehrfach Leertaste bis Great Hall (Moves 1). 331 Tests gruen.
- **#119 Zellrest-Hintergrund:** durch #118 blieb der nie beschriebene Zellrest neben/unter Icons im Terminal-Default (204) statt Spiel-Bg (181). RenderSixel malt ihn vor dem Sixel (smallIcon). Zierbuchstabe "A" + Banquet-Hall-Icon farbgleich zu WinFrotz verifiziert.
- **#120 Saeulenreste beim Rahmenwechsel (braun->gruen):** `_window7History`/`_windowBuffers[7]` behielten Teile des alten Rahmens (rechte Saeule hat anderen Key), Replay malte den braunen Fuss unter die gruene Saeule. Neuer Frame = DrawPicture win=7 bei (1,1) -> History + Buffer 7 werden geleert. Live Barbican geprueft, Rest weg. Kompass im Endzustand nach Fix vollstaendig (Nachpruefen durch Benutzer). Test-Route bis Barbican: Skripte `ClaudeTools/route-sk.ps1`, `montage.ps1`; Achtung `up` im Barbican fuehrt per Jester/Clownsnase zum Tod.
- **#121 Saeulen-/Rahmenposition:** Fenster-1/7-Teile wurden auf ganze Zellen abgerundet (Saeule y=118 -> Zeile 5 = 100px, 17px zu hoch). `PadTopLeft` ergaenzt transparenten Rest-Offset (x-1 - col*cellW, y-1 - row*cellH) oben/links; nur Fenster 1/7. Live Barbican geprueft.
- **#122 Textrand vs. Saeule:** Fenster-0-Ursprung wurde abgerundet (X=130 -> Spalte 12 = 120px), die gruene Saeule ist aber 129px breit -> Blattspitzen ueberzeichneten die ersten Textzeichen. `GetWindowOrigin`/`GetWindowRawOriginCol` runden jetzt AUF (Spalte 13). Braun: Saeulenabstand 22px (WinFrotz ~21px). Live in Braun und Gruen geprueft.
- **Durchspiel-Automatisierung (Stand 2026-10-09):** Runner `ClaudeTools/run-cmds.ps1 -Cmds "a;;b;;c"` (wartet auf stabilen Bildschirm, ~15 s/Befehl, Log `run.log`, bricht bei Tod ab, entfernt Clownsnase automatisch); Hilfen `zz-lib.ps1`, `route-sk.ps1` (Screenshot je Richtung), `montage.ps1`. Immer erst Prompt abwarten, nie blind takten. Der Jester setzt nach dem Tuerklingeln und im Postamt erneut eine Clownsnase auf. **Verifiziert:** Automations-`save`/`restore` schreibt/liest `bin\Debug\net10.0\win-x64\SAVE\ZorkZero_autosave.qzl` (Quetzal gueltig: IFhd Release 393/Serial 890714/Checksum 0x791c = Story, CMem/Stks ok; Restore bringt Raum, Moves, Inventar zurueck). Nur EIN Slot, benannte Slots (`save <name>`) fehlen noch. **Spielstand:** bis Conductor-Pit/Secret Passage gespielt (Schritt 2, Score 50). Problem: die Kerze aus dem Secret Passage ging verloren (Jester?), Fackeln brennen nur ca. 7 Zuege, Pit ist 15 Zuege entfernt, ohne Licht keine Geige/Taube. Plan: Neustart mit Save nach Prolog/Thronraum/Jester/Postamt/HQ und `i`-Check nach jedem Jester-Auftritt.
- **OFFEN:** (a) erledigt: keine Punkt-Reste in Lower Hall; (b) Zierbuchstaben und mehrfarbige Icons nicht neu gegen WinFrotz verglichen (Highway-Referenz grau = identisch; WinFrotz-Route per `AppActivate`+`SendKeys` auf `Windows Frotz`, Intro-Tasten verlieren leicht Eingaben); (c) Textabstand: WinFrotz nutzt Proportionalschrift, daher nur naeherungsweise vergleichbar. Route zum Highway: Intro (`ne,s,w,e,w,dive under table,wait,wait,get out`), `n,w,w` (Torch Room, `take guttering torch`), `e,e,s,d,sw` (Fackel ~12 Zuege, Dunkelheit = Tod). Text-Dump: AutomationSocket `SCREENDUMP`.
- **#111/#112 UNDO (Zork Zero):** GraphicMachine hatte keine OnSaveUndo/OnRestoreUndo-Verdrahtung -> UNDO meldete 'Failed.' (jetzt Undo-Stack, SetUndoSlots, Restart leert ihn). Zusaetzlich Kernfehler in ExecutionLoop: @save_undo las Store-Byte NACH dem Snapshot, @restore_undo/v5-@restore schrieben 2 in die eigene statt in die Save-Variable (PC-1) -> jetzt korrekt (Test erweitert). #112: SetWindow(0) fiel ohne gespeicherte Position auf Spalte 0 statt Fensterursprung (Text '[Undone.]' unter der Saeule); EraseWindow(-1/-2) setzt _savedWin0Row=-1. Live gegen WinFrotz verifiziert (Moves 6, '[Undone.]').
- **#110 Zierbuchstaben/Pfeile vs. WinFrotz:** Mehrfarbige Icons (z.B. Pic 3 U, 42x35) wurden per Bilinear skaliert -> >200 Farben -> Sixel-Cube-Fallback (107,64,20 statt 120,48,0). Fix: wenige-Farben-Bilder (<=16, <=400px) nutzen Nearest (HasFewColours) = exakte Palette. Hoehenpfeile (10x7, Pic 479/480): Grau -> 68,0,0 (vorher blass). Great-Hall-Icon live gegen WinFrotz verifiziert (Raw-Palette + Gamma 0,822). WinFrotz-Testlauf: Frotz.exe Unblock-File, Eingabe per SendKeys (AppActivate 'Windows Frotz'); Weg zum U-Icon: ne,s,w,e,w,dive under table,wait,wait,get out,2x Leertaste. Hilfsskript ClaudeTools\zz-send.ps1 (AutomationSocket + Screenshot).
- **#109 Raum-Icons (21x21) vs. WinFrotz:** Quellfarbe Olive (170,170,0) wurde mittelbraun (136,68,34) statt dunkelbraun (102,34,0 -> Gamma 120,49,0) gemappt (`RemapEgaKeyColours`, `isRoomIcon`); Grau in Icons transparent. Transparente Icon-Pixel in Fenster 0 werden auf den Spielhintergrund abgeflacht (`FlattenOnBackground`), sonst schien das unbemalte Terminal-Standardgrau (204) durch das Sixel (obere Iconhaelfte heller). Pixelvergleich Banquet Hall (Referenz) + Kitchen: Farbe 120,48,0 vs 120,49,0, Fuellung 181. Hinweis: aktuelle lokale WinFrotz-Instanz rendert ohne Gamma (102,34,0) - massgeblich bleibt `winfrotz-reference-banquethall.png`.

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

## 5. Kern-Typen (Skald.Core)

### 5.1 Result\<T> / Result

Exception-freie Fehlerbehandlung. `Result.Ok()`, `Result<T>.Ok(value)`, `Result.Fail("msg")`.
Immer `IsOk` prüfen vor `.Value!`.

Datei: `src/Skald.Core/Result.cs`

### 5.2 IZMachineIO

Vollständige IO-Abstraktion. Alle Terminal- und Web-Implementierungen müssen dieses Interface
erfüllen.

```csharp
void Print(string text);
void PrintLine();
void SetTextStyle(TextStyle style);
void SetColor(ZColor foreground, ZColor background);
void ShowStatusLine(string left, string right);
void SplitWindow(int lines);
void SetWindow(int window);
void EraseWindow(int window);
void SetCursor(int row, int column);
void EraseLine();
Task<Result<string>> ReadLineAsync(int maxChars, int timeoutMs=0, CancellationToken ct=default);
Task<Result<char>>   ReadCharAsync(int timeoutMs=0, CancellationToken ct=default);
void SetTranscript(TextWriter? writer);
void SetCommandRecording(TextWriter? writer);
void SetCommandPlayback(TextReader? reader);
void SetBuffering(bool buffered);
int  ScreenWidth  { get; }
int  ScreenHeight { get; }
bool SupportsColor { get; }
bool GameOwnsColors { get; set; }
```

`TextStyle`: `Roman=0, Reverse=1, Bold=2, Italic=4, Fixed=8` (kombinierbar)
`ZColor`: Index 1–9 + `FromHex(string)`. Index 1 = Default (Terminal-/Theme-Standardfarbe).

Datei: `src/Skald.Core/IO/IZMachineIO.cs`

### 5.3 ISoundPlayer / NullSoundPlayer

```csharp
bool IsAvailable { get; }
bool IsTlhMode   { get; set; }   // TLH-Timing-Modus für Release 219/221
Result Play(int number, int volume, int repeats);
Result Stop(int number);     // 0=alle stoppen
Result Prepare(int number);
```

### 5.4 MachinePluginBase

```csharp
abstract byte    Version { get; }
abstract Result  Boot(byte[] storyData);
abstract Result<bool> Step();
abstract Result<MachineSnapshot> CaptureSnapshot();
abstract Result  RestoreSnapshot(MachineSnapshot snapshot);
abstract Result  Restart();
virtual  Result<bool> Verify() => Result<bool>.Ok(true);
virtual  Result  HandleUnknownOpcode(byte opcode) => Result.Fail(...);
```

`MachineSnapshot`: `DynamicMemory, StackData, ProgramCounter, Timestamp`

**Wichtig: `Restart()` darf NIE von einem anderen Thread aufgerufen werden, während `Step()`
gerade läuft** — siehe Race-Condition-Bug in Abschnitt 16 (Web-Restart).

### 5.5 InterpreterConfig

Geladen aus `DATA/config.json`.

```json
{
  "language": null,            // null = Systemsprache (via LocaleDetector)
  "theme": "default",          // 7 vordefinierte Themes
  "font": { "family": "monospace", "sizePt": 14, "lineHeight": 1.5 },
  "interpreterNumber": 6,
  "tandyBit": false,
  "errorLevel": "Once",        // None/Once/All/Fatal
  "randomSeed": null,
  "undoSlots": 50,
  "expandAbbreviations": false,
  "allowGameColors": true,
  "sound": { "enabled": true, "volume": 80 },
  "graphics": { "mode": "auto", "sixelColorLevels": 6 }
}
```

`Graphics.Mode` (Enum `Auto`/`Sixel`/`HalfBlock`) steuert, wie `TerminalGraphicIO.DrawPicture`
v6-Bilder rendert — siehe Abschnitt 6 (GraphicMachine) für Details und `SixelCapability` für
die Auto-Erkennung.

`ErrorLevel`-Enum nutzt `[JsonConverter(typeof(JsonStringEnumConverter))]` (NICHT die generische
`JsonStringEnumConverter<T>`-Variante — wurde zwischenzeitlich wegen AOT/Trim-Versuchen umgestellt,
dann zurückgerollt, nachdem Trimming komplett deaktiviert wurde).

Datei: `src/Skald.Core/Config/InterpreterConfig.cs`

`ConfigLoader` (`Skald.Terminal/ConfigLoader.cs`) nutzt einfache reflection-basierte
`JsonSerializerOptions` (kein Source-Generated Context mehr nötig, da Trimming deaktiviert ist).

### 5.6 AppDirectoryService

Erstellt beim ersten Start drei Verzeichnisse relativ zur Executable:

```
./GAME/   Story-Dateien (.z3-.z8) + Blorb (.blb)
./SAVE/   Quetzal-Spielstände ({GameId}_{Slot}.qzl)
./DATA/   config.json + themes/*.json
```

**Im Test-Setup vorhanden:** `curses.z5`, `czech.z5`, `etude.z5`, `Jigsaw.z8`, `praxix.z5`,
`strictz.z5`, `trinity.z4`, `unicode.z5`, `zork1.z1`, `zork1.z3` (z1 absichtlich vorhanden, um
das korrekte Auswahlverhalten von `FindStoryFile`/`/games` zu testen — `.z1` wird NICHT in die
Web-Spieleliste aufgenommen, `zork1.z3` wird korrekt bevorzugt geladen, siehe Abschnitt 11).

### 5.7 ILocalizer / LocaleDetector / NullLocalizer

```csharp
string T(string key);
string T(string key, params object[] args);
string ActiveLocale { get; }
```

**Priorität:** `--lang` CLI > `config.json "language"` > `LocaleDetector` (OS
`CultureInfo.CurrentUICulture`) > `"en"` Fallback.

`NullLocalizer.Instance` gibt den Key-String zurück (sicherer Default für `Skald.Web` ohne
Terminal-Dependency, wird aber praktisch nicht mehr genutzt seit `Program.cs` den echten
Localizer an `WebSocketHandlerOptions.Localizer` durchreicht).

**Wichtig — bereits einmal als Bug aufgetreten:** Immer
`new LocaleDetector().Detect(lang ?? config.Language)` verwenden, NICHT `?? "en"` direkt
schreiben — sonst wird die Systemsprache komplett ignoriert und "Systemsprache" als Option
funktioniert nicht.

Unterstützt: `"de"`, `"en"` — erweiterbar via neue `.resx`-Datei + Eintrag in
`LocaleDetector.Supported`.

Ressourcen: `src/Skald.Core/Localization/Resources/Strings.resx` (EN) +
`Strings.de.resx` (DE).

**Kritisch für .resx-Dateien:** Umlaute und Sonderzeichen IMMER als XML-Entities schreiben,
NIE als Rohzeichen:
`&#228;`=ä, `&#246;`=ö, `&#252;`=ü, `&#223;`=ß, `&#220;`=Ü, `&#214;`=Ö, `&#196;`=Ä,
`&#8211;`=–, `&#8222;`=„, `&#8220;`=". Grund: der MCP-Filesystem-Transport kann UTF-8-Bytes
beim Schreiben/Lesen transformieren; XML-Entities sind encoding-neutral und überleben das
zuverlässig. Bereits einmal als Bug aufgetreten (Umlaute zeigten ASCII-Ersatzschreibweisen
wie "ue", "ae" statt echter Umlaute).

### 5.8 ZHeader

Parst die ersten 64 Bytes des Story-Files.

Wichtige Felder:
- `Version` (0x00): Z-Machine-Version 3–8
- `InitialPC` (0x06): direkte Byte-Adresse für v1–v5/v8; gepackte Routine-Adresse für v6/v7
  (→ `ResolveRoutineAddress` aufrufen)
- `StaticMemBase` (0x0E): Grenze Dynamic/Static
- `IsTimeGame`: Flags1 Bit 1 (v3): Zeitformat-Statusleiste
- `GameWantsSampledSound`: Flags2 Bit 7

### 5.9 MemoryManager

```csharp
MemoryManager.Load(byte[] storyData) → Result<MemoryManager>
ReadByte(int addr) / WriteByte(int addr, byte value)
ReadWord(int addr) / WriteWord(int addr, ushort value)
ResolveRoutineAddress(ushort packed) → int
ResolveStringAddress(ushort packed)  → int
SnapshotDynamic() → byte[]
DynamicDelta()    → byte[]
RestoreDynamic(byte[] snapshot) → Result
Reset()           // @restart
```

---

## 6. Plugin-Implementierungen

### ClassicMachine (Skald.Classic)

- v3, v4, v5; **nicht `sealed`** (LargeMachine erbt)
- `SetIO(IZMachineIO)`, `SetSoundPlayer(ISoundPlayer)`, `SetQuetzal(QuetzalService, gameId)`
- `SetUndoSlots(int)`, `SetErrorLevel(ErrorLevel)`, `SetErrorCallback(Action<string>?)`
- `OnSavePrompt`: `Func<IEnumerable<SaveSlotInfo>, string?>?`
- `OnRestorePrompt`: `Func<IEnumerable<SaveSlotInfo>, string?>?`

### LargeMachine (Skald.Large)

Erbt `ClassicMachine(version: 5)`, überschreibt `Version` → 8, PackingFactor=8.

### GraphicMachine (Skald.Graphic)

- Erbt von `MachinePluginBase` (NICHT von ClassicMachine)
- `SetIO(IZMachineIO)`, `SetSoundPlayer(ISoundPlayer)`, `SetBlorbResources(BlorbResourceMap)`
- `SetQuetzal(QuetzalService, gameId)` muss **nach** `Boot()` aufgerufen werden (benötigt
  `_loop`, das erst während `Boot()` initialisiert wird)
- `OnSavePrompt`: `Func<string?>?` (ohne SaveSlotInfo-Parameter — v6-spezifisch)
- `OnRestorePrompt`: `Func<IEnumerable<SaveSlotInfo>, string?>?`

#### Bildrendering (Terminal): Sixel vs. Halbblock

`draw_picture` ruft `IGraphicIO.DrawPicture(picNum, pngData, x, y)` auf. `TerminalGraphicIO`
(Skald.Terminal) entscheidet pro Aufruf zwischen zwei Renderpfaden:

| Modus | Wie | Qualität |
|---|---|---|
| **Sixel** (`Skald.Sound.SixelEncoder`) | Echte Pixelgrafik via DEC-Sixel-Escape-Sequenzen | Hoch — aber nur auf Sixel-fähigen Terminals sichtbar (sonst Zeichensalat) |
| **Halbblock** (bestehend, `RenderHalfBlock`) | Unicode `▄` + 24-Bit-ANSI-Farbe, zwei Pixelreihen pro Zeichenzelle | Niedriger, aber auf jedem ANSI-fähigen Terminal sichtbar |

**Modus-Auswahl** (`TerminalGraphicIO.ShouldUseSixel()`), Priorität:
1. `config.json` `"graphics":{"mode":...}` bzw. CLI `--graphics auto|sixel|halfBlock`
2. Bei `"auto"` (Default): `SixelCapability.Detect()` — Heuristik über Env-Variablen:
   - **`WT_SESSION` gesetzt → Sixel.** Windows Terminal hat Sixel-Support in Preview 1.22
     (Aug. 2024) erhalten und in Stable 1.22 übernommen (~Anfang 2025, Quelle:
     [Preview-1.22-Blogpost](https://devblogs.microsoft.com/commandline/windows-terminal-preview-1-22-release/),
     Bestätigung des Stable-Rollouts im [1.23-Preview-Blogpost](https://devblogs.microsoft.com/commandline/windows-terminal-preview-1-23-release/)).
     Stand Mitte 2026 also seit weit über einem Jahr stabil, mit weiterhin laufender
     Sixel-Pflege (z.B. Fixes in v1.24.x). `WT_SESSION` wird in JEDER Windows-Terminal-Sitzung
     gesetzt, daher als positives Signal gewertet — Nutzer mit uralten, nie aktualisierten
     Installationen (Store-Auto-Update ist Standard) können via `SKALD_SIXEL=0` abwählen.
   - Weitere bekannte Sixel-Terminals: `TERM` enthält `sixel` oder `mlterm`; `TERM_PROGRAM`
     ist `WezTerm`, `mintty`, `foot`, `contour` oder `MobaXterm`
   - Alles andere/Unbekannte → `false` (Fallback Halbblock)
3. **Override jederzeit möglich** via Env-Var `SKALD_SIXEL=1` (zwingt Sixel) bzw. `=0` (zwingt
   Halbblock) — nützlich wenn die Auto-Erkennung beim Tester falsch liegt.

**`SixelEncoder.Encode(PngImage, levelsPerChannel=6)`** (Skald.Sound, konsolenfrei & vollständig
unit-testbar — siehe `SixelEncoderTests.cs`):
- Quantisiert Pixel auf einen `levels³`-RGB-Farbwürfel (Default 6³=216 Farben); nur tatsächlich
  genutzte Register werden in der Palette ausgegeben (hält die Escape-Sequenz klein)
- Pixel mit Alpha < `AlphaThreshold` (128) werden in JEDEM Farbdurchlauf übersprungen
  (transparent — Terminal-Hintergrund bleibt sichtbar)
- RLE-Komprimierung pro 6-Pixel-Band (`!{count}{char}` ab Lauflänge 4)
- `TerminalGraphicIO.RenderSixel()` skaliert das Bild vorher runter (Box-Downscale via
  `AveragePixels`, wiederverwendet vom Halbblock-Pfad), damit die Escape-Sequenz auf die
  sichtbare Terminalgröße passt (Schätzung: ~8×16px pro Zeichenzelle)

**Status (s. Abschnitt 0.3 für Details):** Encoder-Algorithmus unit-getestet; Positionierungs-
und Skalierungsbugs #35–#42 sowie Transparenz-Bug #43, Fenster-0-Positionierung #44,
Halbblock-Multi-Layer-Kompositing #45, VT/Win32-Race-Condition-Positionierung #46,
Header-/Fenster-Maßstab #48, SetCursor-Pixelumrechnung #49, SetWindow(0)-Cursor #51,
fensteruebergreifendes Compositing #52 sowie #59–#80 (siehe Abschnitt 16) alle gefixt und live
verifiziert. **Bug #81 (Nearest-Neighbour zerstoert ordered-row-dithering in `RenderSixel`s
finaler Streckung, sichtbar als "Ring"-Artefakte auf den Banquet-Hall-Saeulen) per `ResizeBilinear`
gefixt.** WinFrotz-Vergleich bei der bisher ueblichen (schmaleren) Fenstergroesse damit
abgeschlossen. Bei deutlich breiteren Konsolen (getestet: 208 statt 120 Spalten) wurde
Bug #82 (Statuszeile von Kompass-Redraw uebermalt) gefixt und live verifiziert; ein zweiter
vermuteter Befund (Seitenfluss-Einzugssprung) wurde per WinFrotz-Vergleich als kein Bug geklaert.

---

## 7. WebSocketHandler — Architektur

### 7.1 Maschinen-Erstellung

`WebSocketHandler.CreateMachine()` gibt `MachinePluginBase?` zurück und konfiguriert:
- **Pre-Boot:** IO + Sound für alle Maschinentypen
- **Pre-Boot (nur ClassicMachine):** Quetzal, UndoSlots, OnSavePrompt, OnRestorePrompt
- **Post-Boot via `ConfigurePostBoot()`:** Quetzal für GraphicMachine (nach `Boot()`)

Fehlermeldungen werden über `_opts.Localizer.T(...)` lokalisiert ausgegeben (z.B.
`Error.LoadFailed`, `Error.FileNotFound`, `Error.CorruptStoryFile`, `Error.InvalidVersion`).

### 7.2 Restart-Koordination (Race-Condition-Fix)

**Kritisches Architekturmuster:** `ReceiveLoop` darf `machine.Restart()` NIEMALS direkt aufrufen,
während `RunLoop` möglicherweise mitten in `Step()` steckt (typischerweise blockiert in
`ReadLineAsync`/`ReadCharAsync`). Das hat früher zu korruptem PC und
`Unknown opcode`-Exceptions geführt.

**Korrektes Muster:**
```csharp
private volatile bool _restartPending;   // Instanzfeld auf WebSocketHandler

// In ReceiveLoop (Client schickt {action:"restart"}):
case CommandMessage { Action: "restart" }:
    _restartPending = true;
    io.FeedInput(string.Empty);   // entsperrt den wartenden @read/@read_char
    break;

// In RunLoop (Instanzmethode, NICHT static, da sie auf _restartPending zugreift):
private bool RunLoop(MachinePluginBase m, WebSocketIO io, CancellationToken ct)
{
    while (!ct.IsCancellationRequested)
    {
        var step = m.Step();
        if (!step.IsOk) { ...; return false; }
        if (!step.Value) return true;
        if (_restartPending)
        {
            _restartPending = false;
            var rr = m.Restart();   // sicher: läuft auf dem Game-Loop-Thread NACH Step()
            if (!rr.IsOk) { ...; return false; }
        }
    }
    return false;
}
```

**Wichtig:** `RunLoop` muss eine **Instanzmethode** sein, kein `private static` — sie greift auf
`_restartPending` zu. Bereits einmal als Compile-Fehler aufgetreten (siehe Bug-Liste), der den
gesamten Build unbemerkt zum Scheitern brachte.

### 7.3 Eingabemodus (line vs. char)

`InputRequestMessage(Mode)` mit `"line"` (Standard, `@read`) oder `"char"` (`@read_char`).
`WebSocketIO.ReadCharAsync` sendet `Mode: "char"`. Der Web-Client unterscheidet im JS:
- `mode === "line"`: wartet auf Enter (Standard-Texteingabe)
- `mode === "char"`: sendet den ERSTEN Tastendruck sofort ab, ohne Enter zu erwarten
  (Leertaste, Enter, Escape, Backspace, Pfeiltasten werden als ZSCII-Zeichen weitergeleitet)

War als Bug aufgetreten: Curses.z5 konnte das Intro nicht mit Leertaste verlassen, weil der
Client `mode` ignorierte und immer auf Enter wartete.

---

## 8. Sound-Architektur

Nur zwei Infocom-Spiele haben Sampled-Sound: **TLH** (`.z3`, Release 219/221) und **Sherlock**
(`.z5`, Release 26).

```csharp
SoundPlayerFactory.Create(BlorbResourceMap) → ISoundPlayer
// Windows: NAudio AiffFileReader + WaveOutEvent
// Linux:   aplay via Process.Start() — HINWEIS: aplay versteht kein AIFF-Format nativ
// macOS:   afplay -v {volume} "{path}" via Process.Start()
```

**TLH IsTlhMode:** Release 219 oder 221 → `player.IsTlhMode = true`.

Flags1 Bit 7 (Timed Keyboard Input) muss in `WriteInterpreterHeader` gesetzt werden damit
`@read_char` mit Timeout funktioniert — ist für v3/v4/v5 implementiert.

`@read_char`-Timeout-Parameter (`ops[1]`, Zehntelsekunden) wird korrekt an `ReadCharAsync`
übergeben (`timeoutMs = ops[1] * 100`).

---

## 9. Themes & Farben

7 vordefinierte Themes: `default`, `dark`, `infocom`, `amber`, `green`, `paper`, `solarized`.

### Terminal

`TerminalApp.GetThemeColors(themeName)` → `(fgHex, bgHex)`.
`TerminalApp.ApplyThemeAnsi(fgHex, bgHex)` schreibt ANSI SGR-Codes DIREKT
(`\x1b[38;2;R;G;Bm` / `\x1b[48;2;R;G;Bm`) gefolgt von `\x1b[2J\x1b[H`.

**Kritischer Fakt: `Console.BackgroundColor`/`Console.ForegroundColor` werden von
Spectre.Console komplett ignoriert.** Spectre schreibt seine eigenen ANSI-Sequenzen und
überschreibt jede über die .NET-Console-API gesetzte Farbe. Themes funktionieren NUR über
direkte ANSI-Schreibvorgänge. War bereits zweimal Bug-Ursache (Theme-Auswahl ohne sichtbaren
Effekt).

`TerminalIO`-Konstruktor setzt `_currentFg`/`_currentBg` aus dem konfigurierten Theme und ruft
`ApplyThemeAnsi` auf. `Program.cs` ruft dasselbe vor der allerersten Konsolen-Ausgabe auf, damit
auch Banner und Hauptmenü (nicht nur die Spielsitzung) das Theme zeigen.

**Guard:** `Console.IsOutputRedirected` IMMER vor ANSI-Ausgabe prüfen — sonst landen
ANSI-Escape-Codes als Garbage in Unit-Test-/CI-Logs.

### Web

Theme per CSS-Variablen (`--bg`, `--fg`, `--accent` etc.) in `applyTheme(name)` im JS-Client.
Wird per `localStorage` persistiert, unabhängig von der Terminal-Konfiguration.

---

## 10. Internationalisierung (i18n)

### Schlüssel-Schema

`Kontext.Beschreibung` — vollständige Liste in `Strings.resx`. Terminal UND Web teilen sich
exakt dieselben Keys über denselben `ILocalizer` (`Program.cs` reicht den Terminal-Localizer
an `WebSocketHandlerOptions.Localizer` weiter).

Wichtige Gruppen: `App.*`, `About.*`, `Menu.*`, `Dialog.*`, `Error.*`, `Status.*`, `Game.*`,
`Settings.*`

Zuletzt hinzugefügte Keys: `Dialog.Close`, `Settings.LineHeight`.

### Terminal-Verhalten

`_loc` in `TerminalApp` ist NICHT `readonly` — nach Sprachwechsel im Settings-Menü wird sofort
`_loc = ResxLocalizer.Create(new LocaleDetector().Detect(_config.Language))` ausgeführt, damit
der nächste Menü-Render sofort die neue Sprache zeigt (kein Neustart nötig). War Bug:
Sprachwechsel griff erst nach Neustart.

### Web-Verhalten

Browser holt `/strings` (optional `?lang=xx`) beim Boot und patcht via `applyStrings(s)` ALLE
Labels: Header-Buttons, Overlay-Texte, Modal-Titel (`modal-h-settings`, `modal-h-about`,
`modal-h-save`, `modal-h-load`), Modal-Footer-Buttons (`modal-close-settings`,
`modal-close-about`, `modal-cancel-save`, `modal-cancel-load`, `save-ok`, `load-ok`),
Settings-Labels (`lbl-font-size`, `lbl-font`, `lbl-theme`, `lbl-language`, `lbl-line-height`,
`lbl-slot-name`), Statusbar-Default-Text, "(System)"-Option im Sprachselektor.

Sprachselektor (`#s-lang`: `(system)` / `English` / `Deutsch`) im Settings-Modal. Auswahl wird
in `localStorage` (`sk_lang`) gespeichert und ruft erneut `loadStrings(lang)` auf — der
`/strings`-Endpoint erstellt dafür einen temporären `ResxLocalizer` ohne die Server-Config zu
verändern.

War mehrfach Bug: Web ohne Übersetzung, ohne Sprachauswahl, Modal-Titel/Buttons blieben englisch
hardcodiert auch nachdem die Body-Texte schon übersetzt waren (zwei getrennte Fix-Runden nötig:
erst Haupttexte, dann separat Modal-Titel + Footer-Buttons).

### Was NICHT übersetzt wird

Spieltexte (Z-Machine Story-Content), technische Schlüssel, CLI-Flags.

---

## 11. Web-Interface (Skald.Web)

### Endpoints

| Method | Path | Beschreibung |
|---|---|---|
| GET | `/` | Redirect → `/play` (302) |
| GET | `/play` | Eingebetteter Browser-Client (SPA, ~32 KB HTML/CSS/JS) |
| GET | `/about` | JSON: Name, Version, Standard, Description (lokalisiert über `ILocalizer`) |
| GET | `/strings?lang=xx` | JSON: alle UI-Strings (optional Sprache via Query-Param) |
| GET | `/games` | JSON: Array von Story-Dateinamen ohne Extension (gefiltert auf `.z3/.z4/.z5/.z6/.z8`, KEIN `.z1/.z2`) |
| GET | `/saves/{gameId}` | JSON: Array von Slot-Namen |
| GET | `/ws` | WebSocket-Upgrade für Spielsitzung |

Alle Endpoints senden `Cache-Control: no-store, no-cache, must-revalidate`,
`Pragma: no-cache`, `Expires: 0` via globale Middleware in `Program.cs` (String-Indexer
`Headers["Cache-Control"]`, NICHT typisierte Properties verwenden — Kompatibilitätsrisiko).

### Story-Datei-Auswahl

`FindStoryFile` prüft Extensions in der Reihenfolge `.z8, .z6, .z5, .z4, .z3, .z2, .z1` — `.z3`
wird also IMMER vor `.z1` gefunden, falls beide mit demselben Basisnamen existieren (z.B.
`zork1.z1` und `zork1.z3` im Testset). Verifiziert als korrekt funktionierend.

### WebSocket-Protokoll

**Server → Client:** `game-output` (Text, Style, FgColor, BgColor, Clear), `status-line`,
`dialog-request`, `theme-update`, `input-request` (mit `Mode: "line"|"char"`), `error`,
`game-ended`

**Client → Server:** `input`, `dialog-response`, `command` (load, restart, inject, quit)

**Wichtig:** `GameOutputMessage.Clear=true` signalisiert Screen-Clear — KEIN ANSI `\x1b[2J`
senden, da der JS-Client ANSI-Codes nicht interpretiert (frühere Bug-Quelle für nicht
funktionierende Screen-Clears).

### Server-Lifecycle

`builder.Host.ConfigureHostOptions((_, o) => o.ShutdownTimeout = TimeSpan.FromSeconds(2));`
reduziert den Kestrel-Default-Shutdown-Timeout (30s) auf 2s, damit Strg+C mit offenen
WebSocket-Spielsitzungen zügig durchgreift.

**ACHTUNG bei `ConfigureHostOptions`:** Erwartet `Action<HostBuilderContext, HostOptions>`
(zwei Parameter). Eine Lambda mit nur einem Parameter ist ein Compile-Fehler, der den gesamten
Build unbemerkt zum Scheitern bringen kann (bereits einmal passiert).

---

## 12. Quetzal Save/Restore (Skald.Persistence)

Standard: Quetzal 1.4 (IFF FORM/IFZS)

- `IFhd`: Story-Identität (Release, Serial[6], Checksum, PC 3 Bytes an Offset 10–12)
- `CMem`: XOR-Delta + RLE komprimiert (schreiben)
- `UMem`: unkomprimiert (lesen)
- `Stks`: Call-Stack-Frames

`QuetzalService.Save()` ruft `Directory.CreateDirectory(_savePath)` auf (no-op wenn vorhanden) —
verhindert Exception wenn `SAVE/`-Verzeichnis fehlt.
Dateiname: `{GameId}_{SlotName}.qzl` in `SAVE/`.

---

## 13. Z-Machine Spec-Kernanforderungen

### Flags1 (WriteInterpreterHeader)

Für v3: Bits 5 (Screen-Splitting) + 7 (Timed Keyboard Input) setzen.
Für v4/v5: Bits 0 (Color), 2–4 (Bold/Italic/Fixed), 5 (Sound), 7 (Timed Keyboard Input) setzen.
**Bit 7 ist kritisch für TLH/Sherlock Sound-Timing und für `@read_char`-Timeouts generell.**

### @read_char Timeout

`@read_char 1 timeout routine` — `ops[1]` ist Timeout in Zehntelsekunden.
`timeoutMs = ops[1] * 100` an `ReadCharAsync` übergeben. KEIN `0`-Default ignorieren.

### @read v5 buf[1]

Nach erfolgreichem Lesen muss `buf[1]` mit der Gesamtanzahl Zeichen (preFilled + input.Length)
aktualisiert werden (Spec §7.1.1).

### @set_cursor

row/column sind 1-basiert. Oberes Fenster (Window 1):
`windowBase = Console.WindowTop` addieren. Nicht `0` hardcoden.

### Transcript-Bit

`Flags2 Bit 0` überlebt `@restore` — nach Restore wiederherstellen.

### InitialPC v6/v7

Packed Routine Address → `ResolveRoutineAddress(InitialPC)` aufrufen. Für v3–v5/v8 direkte
Byte-Adresse.

---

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

## 15. Testsuites

| Datei | Testet |
|---|---|
| `czech.z5` | Allgemeine Compliance (Spec 1.0 + 1.1) |
| `praxix.z5` | Standard 1.1 + 1.2 (gestalt) |
| `etude.z5` | IO-Compliance |
| `strictz.z5` | Fehlerbehandlung mit korrupten Daten |
| `unicode.z5` | Unicode-Input/Output |
| `curses.z5` | Real-World-Test für `@read_char`-Modus (Intro-Skip mit Leertaste) |
| `zork1.z1` + `zork1.z3` | Testet korrekte Story-Datei-Priorisierung (z3 vor z1) |
| `ZorkZero.z6` (+ `.blb`) | v6 `GraphicMachine` Boot-Test — deckte Bugs #31/#32 auf; manuelles interaktives Testen deckte zusätzlich #35–#42 auf (s. Abschnitt 0.3) |

Ablage: `src/Skald.Tests/testfiles/` sowie direkt nutzbar im `GAME/`-Ordner der Build-Ausgabe.

---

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
## 18. Dateiliste

Vollständige Dateiliste mit Status: `CLAUDE_HISTORY.md` Abschnitt "Dateiliste". Struktur-Überblick: Abschnitt 2.

## 19. Referenzquellen

- [Z-Machine Standard 1.1](https://inform-fiction.org/zmachine/standards/z1point1/index.html)
- [Quetzal 1.4](https://ifarchive.org/if-archive/infocom/interpreters/specification/)
- [Blorb 2.0.4](https://eblong.com/zarf/blorb/)
- [Infocom Game Files](https://eblong.com/infocom/)
- [Sound-Dateien IF Archive](https://ifarchive.org/indexes/if-archive/infocom/media/sound/)
- [Frotz Sourcecode](https://gitlab.com/DavidGriffith/frotz) — Referenzimplementierung

---


---

*Diese Datei wurde am 24./25.08.2026 komprimiert: ausfuehrliche Arbeitsnotizen frueherer
WinFrotz-Vergleichsrunden, zwei alte Session-Zwischenstaende und die vollen Fassungen der Bugs
#30-58 wurden nach `CLAUDE_HISTORY.md` (selbes Verzeichnis) ausgelagert, ohne Informationsverlust
-- nur die Organisation aendert sich. Fuer den vollstaendigen aktuellen Stand: **Abschnitt 0.3**
(ganz oben). Fuer die volle chronologische Bug-Historie inkl. #1-80: **Abschnitt 16**.*
