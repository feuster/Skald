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

**Zuletzt gepusht:** Commit `044ec0f` (s.u.), davor `cb54ebf` (Bug #83). **329/329 Tests gruen.**
`config.json` `"theme"` bleibt DAUERHAFT auf `"default"` (Wunsch Alexander, nicht zuruecksetzen).

**Diese Sitzung (WinFrotz-Pixelvergleich, Schwerpunkt Schrift/Umbruch) — drei Bugs gefixt (#84-86):**
- **#84:** `GetCurrentConsoleFontEx` liefert unter Windows Terminal/ConPTY nichts Brauchbares (Fallback
  9x19 war falsch — echte Zelle 10x20px). Neue `QueryCellSizeViaXtwinops()` fragt per `CSI 16 t`
  ab (WT antwortet `ESC[6;20;10t`), gecacht in `GetRealFontPixelSize()`. Banner/Saeulen fuellen
  jetzt exakt die Fensterbreite, Text laeuft nicht mehr unter die rechte Saeule.
- **#85:** Fenster-1-Statuszeilentext ("Moves:"/"Score:"/Raumname) hatte grauen Kasten-Hintergrund
  statt Bannerfarbe, da `WriteStyledAt` immer die feste Theme-/Spielfarbe nutzte. Neuer Pixel-Canvas
  (`_canvas`, gefuellt in `CanvasPaint` bei jedem `RenderSixel`) + `WriteStyledOnCanvas` sampelt die
  Bannerfarbe pro Zelle und schreibt sie roh per ANSI (Spectre-Markup unzuverlaessig im FASTPATH).
- **#86:** `get_cursor` lieferte immer `(1,1)`; `get_wind_prop` Prop 4/5 (CursorY/X) gaben nur
  gespeicherte, nie aktualisierte Werte zurueck. Neu: `IGraphicIO.GetCursorPixels()` (Implementierung
  in `TerminalGraphicIO`), von `Op_GetCursor` und `Op_GetWindProp` (nur fuer das AKTIVE Fenster)
  live abgefragt.
- Alle drei live gegen `winfrotz-reference-banquethall.png` verifiziert, keine Regression (329/329,
  identischer Screenshot vor/nach Cleanup).

**OFFEN — jetzt mit exakter Ursache aus dem WinFrotz-Quellcode belegt, noch nicht implementiert:**
Nach dem Icon-Absatz (`pic=2`) zeigt Skald 6 Leerzeilen bis "Banquet Hall", WinFrotz nur ca. 2-3.
Seit dieser Sitzung liegt der Original-Quellcode unter `C:\AI\Skald\WindowsFrotz\Source\` vor
(WinFrotz 1.29, s. Abschnitt 0.6) — per direktem Quellstudium (nicht mehr spekulativ) zwei
konkrete Abweichungen von Skald gefunden:

1. **`h_font_width`/`h_font_height` (Header 0x26/0x27) sind bei WinFrotz die ECHTEN Win32-Font-
   Pixelmasse** (`FrotzCore.cpp:401-402`: `h_font_width = theWnd->GetCharWidth('0')`,
   `h_font_height = theWnd->GetFontHeight()`), NICHT ein fixer Wert. Skald setzt dagegen
   `FontPixelWidth`/`FontPixelHeight` in `TerminalGraphicIO.cs` konstant auf `8`/`8` (siehe
   `IGraphicIO.FontPixelWidth => 8` bzw. `=> 8`) — unabhaengig von der seit Bug #84 bekannten
   ECHTEN Zellgroesse (`GetRealFontPixelSize()`, per `CSI 16 t`, aktuell 10x20px). Diese `8` wird
   in `PicPixelScale`/`ScalePictureSize`/`SetCursor`/`PositionCursor`/`GetWindowOrigin` UND im
   Header ALS Divisor fuer Zeilenzahl-Berechnungen des Spiels verwendet.
2. **WinFrotz skaliert Bilder UNIFORM (seitenverhaeltnistreu), nicht pro Achse unabhaengig:**
   `FrotzWnd.cpp:972` `CalcScalingERF()`: `erfx = m_wndSize.cx / res->px; erfy = m_wndSize.cy /
   res->py; return min(erfx, erfy);` — EIN Faktor `erf`, angewandt auf Breite UND Hoehe gleich
   (`GetGraphicSize` = `gfx->GetSize(erf)`, `FrotzWnd.cpp:663-668`). Skald berechnet in
   `PicPixelScale()` (`TerminalGraphicIO.cs`) STATTDESSEN zwei UNABHAENGIGE Faktoren
   `sx = WindowWidth*FontPixelWidth/_resoW`, `sy = WindowHeight*FontPixelHeight/_resoH` (aktuell
   3,0 vs. 1,2 fuer die Testkonsole 120x30 — Bilder werden dadurch ca. 2,5x zu breit relativ zur
   Hoehe verzerrt UND das gemeldete `picture_data`-Hoehen/Breiten-Verhaeltnis stimmt nicht mit dem
   von WinFrotz ueberein).

**Empfohlener Fix fuer die naechste Sitzung (zusammenhaengend, nicht einzeln, um Bug #35-83-
Regressionen zu vermeiden — s. vorherige R2-3/R2-5-Warnung):**
   a) `FontPixelWidth`/`FontPixelHeight` in `TerminalGraphicIO.cs` auf `GetRealFontPixelSize()`
      umstellen (gerundet), inkl. `WriteInterpreterHeader` in `GraphicMachine.cs` (0x26/0x27).
   b) `PicPixelScale()` auf `erf = Math.Min(sx, sy)` (WinFrotz-Formel) umstellen, fuer Breite UND
      Hoehe gleichermassen anwenden.
   c) Nach JEDER Teilaenderung erneut per `Windows-MCP:PowerShell` bauen, starten, Screenshot gegen
      `ClaudeTools\winfrotz-reference-banquethall.png` vergleichen UND `dotnet test` (329 Tests)
      pruefen — nicht beide Aenderungen ungetestet kombinieren.
   d) Pruefen, ob (a) allein bereits genuegt (da Ratio picture_height/font_height bei (a)-only
      RECHNERISCH GLEICH bleibt, s. Analyse dieser Sitzung — vermutlich ist (b) der eigentlich
      wirksame Teil; (a) ist trotzdem fuer Konsistenz mit dem echten Header sinnvoll).

### 0.5.1 Zuverlaessiges Vorgehen fuer breite/grosse Testfenster (NEU, kostete diese Sitzung viel Zeit)

**`ShowWindow`/`MoveWindow` per P/Invoke, `wt.exe --maximized`, `win+up` sind auf dieser Maschine
ALLE UNZUVERLAESSIG** fuer ein per `Start-Process wt.exe` gestartetes Fenster — melden oft
faelschlich Erfolg, ohne die sichtbare Fenstergroesse tatsaechlich zu aendern (verifiziert:
mehrfach `True` zurueckbekommen, Fenster blieb bei ca. 1129x635px). **Einzig zuverlaessig:**
```
Windows-MCP:App mode=resize name="<Fenstertitel>" window_loc=[0,0] window_size=[<B>,<H>]
```
IMMER per `Windows-MCP:Snapshot` verifizieren (Status "Maximized"/Groesse in der Fensterliste),
nicht auf den Rueckgabewert von `ShowWindow` vertrauen.

**Nach dem Resize NICHT nachtraeglich Befehle in die bereits offene Shell tippen** (SendKeys/Type
an ein bereits laufendes `pwsh`-Fenster senden) — das schlug in dieser Sitzung wiederholt still
fehl (Fenstertitel aendert sich dynamisch je nach laufendem Befehl/Verzeichnis, wodurch
`AppActivate("alter Titel")` ins Leere greift; das Fenster zeigte dann ein eingefrorenes altes
Bild weiter an — erkennbar an einer NICHT live aktualisierenden Uhrzeit im Prompt, ein guter
schneller Check: `Get-Date` gegen die im Screenshot sichtbare Uhrzeit vergleichen). **Zuverlaessiges
Muster:** ein `.ps1`-Skript schreiben, das cd + Env-Vars + `dotnet run` bereits enthaelt, DANN
per `Start-Process wt.exe -ArgumentList '-w','-1','-p','Windows PowerShell','powershell','-NoExit','-File',<pfad>`
frisch starten (das "pwsh in admin"-Titel-Problem betraf offenbar nur die Titel-Anzeige, nicht
das Skript selbst) UND SOFORT (bevor irgendein weiterer Befehl reingetippt wird) per
`Windows-MCP:App resize` auf Zielgroesse bringen, dann per `Test-NetConnection
-Port 5199` (Automation-Socket) auf Bereitschaft warten — NICHT auf einen Screenshot warten,
der faelschlich ein eingefrorenes altes Bild zeigen kann.

**Windows Frotz** (`C:\AI\Skald\WindowsFrotz\Frotz.exe`) hat KEIN CLI/Automation-Socket —
navigiert wird per `Windows-MCP:Type`/`Click` direkt ins GUI-Fenster, IMMER mit
`Windows-MCP:Snapshot` vor jedem Tippen verifizieren, dass "Focused Window" tatsaechlich Frotz
ist (nicht z.B. das Claude-Desktop-Fenster — das ist in dieser Sitzung einmal passiert, s.
unten). Fuer einen Fenstergroessen-Vergleich mit Skald dieselbe `Windows-MCP:App resize`-Technik
anwenden.

**Vorsicht bei parallelem Zugriff:** Alexander nutzt diese Maschine teils PARALLEL (u.a.
JDownloader/Firefox/Captcha-Dialoge beobachtet) — Bildschirmaufloesung und Fensterliste koennen
sich dadurch MITTEN in einer Sitzung aendern, ohne dass Claude etwas getan hat. Bei
unerwarteten Fokus-/Groessenproblemen zuerst `Windows-MCP:Snapshot`s "Opened Windows"-Liste
komplett neu pruefen, nicht auf zuvor gemerkte Handles/Koordinaten verlassen.

**Sehr wichtiger Fallstrick, bereits einmal passiert:** Ein Klick zum "Maximieren" eines
falsch anvisierten Fensters kann versehentlich das CLAUDE-DESKTOP-FENSTER (diese Unterhaltung
selbst!) in den Vordergrund holen; ein nachfolgender `Type`-Aufruf landet dann als QUEUED
MESSAGE im eigenen Chat-Eingabefeld (erkennbar an einem "Jetzt senden"/"Warteschlange
verwerfen"-Button in einem `Windows-MCP:Snapshot`). Sofort per Klick auf "Nachricht in der
Warteschlange verwerfen" beheben (Koordinaten NEU per Snapshot holen, nicht die alten
verwenden — der Inhalt verschiebt sich durch die eigene, gerade laufende Antwort).

**Praktischer Hinweis von Alexander:** Bei einem Navigations-Lock (Tod + wiederholtes "Would you
like to start over..."-Prompt, da Folgeeingaben nicht RESTART/RESTORE/UNDO/QUIT/HINT matchen)
mit `restart` neu anfangen statt zu versuchen, das Prompt anders zu umschiffen.

---

### 0.4 Diagnose-Technik: "Ground-Truth-Komposit aus dem rohen Blorb" (etabliert in vorvoriger Sitzung)

Um zu prüfen, ob ein mehrschichtiges Bild (mehrere `draw_picture`-Aufrufe an derselben Position)
überhaupt KORREKT aussehen WÜRDE, bevor man im gerenderten Terminal-Output nach dem Fehler
sucht, lohnt sich dieser Workflow (Linux-Container, `bash_tool`):

```python
# 1. ZorkZero.blb von der Windows-Maschine nach /mnt/user-data/uploads/ kopieren
#    (Filesystem:copy_file_user_to_claude auf C:\AI\Skald\GAME\ZorkZero.blb)
# 2. Blorb-IFF-Index von Hand parsen (FORM/IFRS -> RIdx-Chunk -> (rtype,number)->offset):
import struct
with open('zz.blb','rb') as f: data = f.read()
def be32(o): return struct.unpack_from('>I', data, o)[0]
pos = 12; index = {}
while pos + 8 <= len(data):
    cid = data[pos:pos+4].decode(); size = be32(pos+4); body = pos+8
    if cid == 'RIdx':
        count = be32(body); entry = body+4
        for i in range(count):
            index[(data[entry:entry+4].decode(), be32(entry+4))] = be32(entry+8)
            entry += 12
        break
    pos += 8 + size + (size % 2)

# 3. Einzelnes Bild extrahieren (8-Byte IFF-Chunk-Header ueberspringen: 'PNG '+size):
off = index[('Pict', 17)]; size = be32(off+4)
png_bytes = data[off+8:off+8+size]
open('pic_17.png','wb').write(png_bytes)

# 4. Mit PIL alpha-kompositieren, EXAKT in der Reihenfolge aus dem SKALD_IO_TRACE:
from PIL import Image
canvas = Image.new('RGBA', (45,40), (0,0,0,255))
for num in [17,10,11,20,13,22,15,24,481]:
    img = Image.open(f'pic_{num}.png').convert('RGBA')
    canvas.alpha_composite(img, (0,0))
canvas.convert('RGB').resize((45*8,40*8), Image.NEAREST).save('composite_soll.png')
```

**Warum das wichtig ist:** PIL respektiert den PNG-`tRNS`-Chunk korrekt von Haus aus — das
so erzeugte Komposit ist die zuverlässige "Soll"-Referenz, OHNE auf unseren (zum
Untersuchungszeitpunkt eventuell noch fehlerhaften) `PngDecoder`/`SixelEncoder` angewiesen zu
sein. Genau dieser Vergleich deckte auf, dass das Fenster-1-Icon eigentlich ein BUNTER KOMPASS
mit "E"/"S"-Buchstaben ist (rot/grau/magenta/cyan), nicht die gelbe Silhouette, die im Terminal
zu sehen war — ein entscheidender Fortschritt, der rein aus dem gerenderten Output heraus nicht
ersichtlich gewesen wäre (man hätte die gelbe Form leicht für "halb richtig" halten können).

**Ergänzend:** Um zu prüfen, ob der C#-Code (nicht nur die Theorie) korrekt dekodiert,
`PngDecoder`/`SixelEncoder`/`BlorbResourceMap` OHNE die App zu starten direkt per PowerShell
testen (`Windows-MCP:PowerShell`, NICHT über eine separate `Start-Process`-Shell — dort schlägt
`Add-Type` für net10.0-Assemblies in Windows PowerShell 5.1 fehl, siehe 0.5):

```powershell
Add-Type -Path "C:\AI\Skald\src\Skald.Sound\bin\Debug\net10.0\Skald.Sound.dll"
$bm  = ([Skald.Sound.BlorbResourceMap]::Load("C:\AI\Skald\GAME\ZorkZero.blb")).Value
$png = $bm.TryGetPicture(17).Value[8..($bm.TryGetPicture(17).Value.Length-1)]  # 8-Byte-Header weg
$img = [Skald.Sound.PngDecoder]::Decode($png)
$img.GetPixel(22,0)   # (r,g,b,a) pruefen, z.B. gegen die PIL-Referenz
```

Damit lässt sich präzise trennen: "Dekodiert unser Code das PNG korrekt?" (ja, isoliert
verifiziert) vs. "Rendert die Live-App es korrekt?" (nein, trotzdem — das war der Hinweis,
dass der Fehler NICHT im Decoder/Encoder selbst lag, sondern in der Positionierungslogik
rund um Fenster 0 vs. Fenster 1, siehe Bug #44 und den offenen Befund in 0.3).


### 0.5 GUI-Automatisierungs-Fallstricke auf dieser Maschine (kostete mehrere Sitzungen viel Zeit)

**Wichtigste Lektion dieser Sitzung: Spectre.Console-SelectionPrompts (Hauptmenü, Story-Datei-
Auswahl) lassen sich NIE zuverlässig per `AppActivate`/`SendKeys` navigieren** — blinde
Pfeiltasten-Zählung ist fehleranfällig, und selbst mit exaktem Code-Wissen über die Menü-
Reihenfolge kostet die Verifikation pro Schritt einen Screenshot-Zyklus. **Lösung: das neue
`--story <Datei>`-CLI-Argument** (s. Abschnitt 0.6) umgeht das Menü komplett — für JEDE
künftige Diagnose-Sitzung IMMER zuerst `--story ZorkZero.z6` nutzen, NIEMALS mehr versuchen,
die Menüs blind zu navigieren.

**`wt.exe new-tab` mit einem `-Command`-Inline-String scheitert zuverlässig bei
verschachtelten Anführungszeichen** (drei Prozessebenen: `Start-Process` → `wt.exe` →
`powershell.exe`) — der Prozess startet gar nicht erst bzw. bricht sofort ab, OHNE klare
Fehlermeldung (kein Trace-File wird erzeugt, `Get-Process` zeigt nichts Neues). **Lösung:
IMMER eine `.ps1`-Skriptdatei schreiben** (`Filesystem:write_file`) und `wt.exe new-tab
'powershell' -NoExit '-File' 'C:\Pfad\zum\skript.ps1'` aufrufen — keine verschachtelten
Anführungszeichen mehr nötig, funktioniert zuverlässig:
```powershell
# Skriptdatei einmalig schreiben (z.B. via Filesystem:write_file):
# cd C:\AI\Skald
# $env:SKALD_IO_TRACE = "C:\AI\Skald\io-trace.log"
# dotnet run --project .\src\Skald.Terminal\Skald.Terminal.csproj -- --story ZorkZero.z6
Start-Process wt.exe -ArgumentList '-w','0','new-tab','--title','Debug','powershell','-NoExit','-File','C:\AI\Skald\ClaudeTools\launch-banner-debug.ps1'
```

**Kritische Erkenntnis (Bug #46): `Console.SetCursorPosition` (Win32) und stdout-Pipe-Bytes sind in Windows Terminal NICHT synchron.** In Windows Terminals ConPTY-Modell laufen Win32-API-Calls und VT-Parser-Eingaben über ZWEI getrennte Kanäle / Threads ohne Reihenfolge-Garantie. Das bedeutet: `Console.Out.Flush()` (sendet Bytes durch die Pipe) + sofortiger `Console.SetCursorPosition`-Win32-Call können am Terminal in beliebiger Reihenfolge ankommen. Für Sixel-Rendering gilt daher: **NIE Win32 für die Cursor-Positionierung vor einem Sixel-DCS nutzen.** Stattdessen ANSI-CUP-Sequenz in denselben `Console.Out`-Buffer schreiben wie die Sixel-Daten und EINMALIG flushen — so ist garantierte Reihenfolge.

**`Windows-MCP:App`/`Click`/`Shortcut` können Tastendrücke an ein per `Start-Process` geöffnetes
Konsolenfenster NICHT zuverlässig zustellen** (Fokus-Wechsel meldet oft fälschlich Erfolg, ohne
dass die Eingabe ankommt — vermutlich Session-/Thread-Input-Isolation). **Zuverlässiger Workaround:**
```powershell
$wshell = New-Object -ComObject wscript.shell
$wshell.AppActivate("FensterTitelSubstring") | Out-Null
Start-Sleep -Milliseconds 500
$wshell.SendKeys("{ENTER}")
```
Auch DAS schlägt gelegentlich (nicht reproduzierbar erklärbar) fehl — die Eingabe kommt
einfach nicht an, obwohl `AppActivate` `True` zurückgibt. **Wirksamster Rettungsanker: einmal
`Windows-MCP:Shortcut` mit `esc` senden, dann erneut `AppActivate`+`SendKeys` versuchen** — hat
in dieser Sitzung jedes Mal den "eingefrorenen" Zustand gelöst. Ursache vermutlich eine
hängende Mausauswahl/Markierung im Windows-Terminal-Pane, die Tastatureingaben verschluckt.

**Mehrere per `Start-Process powershell -ArgumentList '-NoExit',...` geöffnete Fenster landen
als TABS in DERSELBEN Windows-Terminal-Fensterinstanz**, nicht als eigene Top-Level-Fenster —
`Screenshot.exe --list-windows` zeigt sie zwar mit unterschiedlichen Titeln, aber `AppActivate`/
`Windows-MCP:App:switch` können dadurch den FALSCHEN Tab aktivieren oder "Invalid window
handle" werfen. **Workaround:** Alte Test-Prozesse VOR jedem neuen Testlauf konsequent killen
(`Get-CimInstance Win32_Process -Filter "Name='dotnet.exe' or Name='powershell.exe'" | Where
 CommandLine -match '...' | Stop-Process`), damit nur ein eindeutiges Fenster zur Auswahl steht.

**`Start-Process`-gestartete Prozesse haben KEIN `WT_SESSION`-Env-Var gesetzt**, selbst wenn sie
sichtbar in Windows Terminal laufen — dieses Var wird nur von `wt.exe` selbst beim Erzeugen
eines NEUEN Tabs injiziert, nicht vom generischen Windows-11-"Default Terminal
Application"-Hosting-Mechanismus. Folge: `SixelCapability.Detect()` liefert in JEDER per
`Start-Process` gestarteten automatisierten Testsitzung `false` (kein Sixel erkannt), selbst
wenn das Terminal es unterstützt — der HalfBlock-Fallback-Pfad wird dadurch UNGEWOLLT zum
faktischen Testpfad. **Wenn der Benutzer selbst `dotnet run` in einem normal geöffneten
Windows-Terminal-Tab startet, hat ER `WT_SESSION` gesetzt und nutzt den Sixel-Pfad** — bei
Widersprüchen zwischen Claudes Testergebnis und Benutzerbeobachtung immer zuerst prüfen,
über welchen Pfad (`RenderSixel` vs. `RenderHalfBlock`) der jeweilige Lauf tatsächlich ging
(`SKALD_IO_TRACE` nach `RenderSixel`/`RenderHalfBlock`-Treffern durchsuchen — KEINE der beiden
Methoden loggt aktuell ihren eigenen Namen standardmäßig außer `RenderSixel`; ggf. temporär
Logging in `RenderHalfBlock` ergänzen, falls erneut unklar).

**`ClaudeTools\Screenshot.exe` ist EXTERN vom Benutzer gepflegt und kann jederzeit abstürzen**
(in dieser Sitzung beobachtet: `STATUS_FAIL_FAST_EXCEPTION` direkt in `coreclr.dll` beim reinen
`--list-windows`-Aufruf, Exit-Code `-1073740286` — kein Skald-Bug, lag am externen Tool selbst).
**Fallback bereitgestellt:** `C:\AI\Skald\ClaudeTools\fallback-screenshot.ps1` — nutzt
`PrintWindow`(Win32, `PW_RENDERFULLCONTENT`) statt `Screenshot.exe`, funktioniert auch wenn das
Zielfenster verdeckt ist (reines `Graphics.CopyFromScreen` reicht NICHT, da es nur sichtbare/
im Vordergrund liegende Pixel erfasst):
```powershell
. C:\AI\Skald\ClaudeTools\fallback-screenshot.ps1
Save-WindowScreenshot "FensterTitelSubstring" "C:\AI\Skald\shot.png"
```
Falls `Screenshot.exe` zwischenzeitlich wieder funktioniert (vom Benutzer reparatur-bestätigt),
hat es Vorrang (einfacher, kein COM-Overhead) — das Fallback-Skript als Notnagel im Hinterkopf
behalten, nicht löschen.

**NEU (Bug-#54-Sitzung): `wt.exe new-tab --title X` setzt nur den ANFANGS-Titel — sobald
`dotnet run` den Prozess uebernimmt, benennt Windows Terminal den Tab automatisch um** (z.B. zu
"pwsh in Skald.Terminal", basierend auf Shell-Name + aktuellem Arbeitsverzeichnis). Ein
`AppActivate("MeinTitel")` mit dem URSPRUENGLICH gesetzten `--title`-Wert kann dadurch NACH
Sitzungsbeginn ploetzlich `False` zurueckgeben, obwohl das Fenster existiert — IMMER kurz vor
jedem `AppActivate`-Versuch `Screenshot.exe --list-windows` aufrufen und den AKTUELLEN Titel
verwenden, nicht blind den urspruenglich gesetzten.

**Wichtige Korrektur (ebenfalls Bug-#54-Sitzung): Ein scheinbar "fehlgeschlagener"
Eingabe-Zustellungsversuch (Trace-Datei waechst nach `AppActivate`+`SendKeys` nicht weiter) kann
auch bedeuten, dass die Eingabe SEHR WOHL ankam, aber einen ECHTEN Interpreter-Absturz ausgeloest
hat** — nach einem Absturz kehrt `TerminalApp` zum "Spiel beendet, beliebige Taste..."-Bildschirm
zurueck, der NICHT durch die getracte `IZMachineIO` laeuft, wodurch die Trace-Datei fuer immer
stillsteht, obwohl die App normal reagiert. **Bevor man auf ein Eingabe-Zustellungsproblem
schliesst: IMMER zuerst per Screenshot pruefen, ob eine Fehlermeldung/"Spiel beendet"-Bildschirm
sichtbar ist**, statt mehrere Zustellungs-Workarounds (Click, `Windows-MCP:Type`, erneutes
`SendKeys`) blind durchzuprobieren — in dieser Sitzung fuehrte genau diese Fehlannahme dazu,
dass ein echter, kritischer Bug (#54) zunaechst als Tooling-Problem missgedeutet wurde, bis
Alexander den Bildschirminhalt direkt mitteilte.


### 0.6 Bestehende Diagnose-Werkzeuge (aus vorigen Sitzungen, weiterhin gültig)

**`--story <Datei>` CLI-Argument (NEU, löst Abschnitt 0.5s GUI-Automatisierungsproblem dauerhaft):**
Startet direkt ins angegebene Spiel, komplett ohne Hauptmenü und Story-Datei-Auswahl — Claude
kann damit SELBST testen (via `wt.exe new-tab` + `.ps1`-Skriptdatei, s. Abschnitt 0.5), ohne
fragile Spectre.Console-SelectionPrompt-Navigation und ohne Alexander um jeden Testlauf bitten
zu müssen. Akzeptiert einen bloßen Dateinamen (wird gegen `GAME/` aufgelöst) oder einen vollen
Pfad. Nach Sitzungsende (Spielende) beendet sich das Programm, statt ins Menü zurückzukehren —
gedacht für Diagnose-/Automatisierungsläufe, nicht für normales interaktives Spielen.

**`SKALD_IO_TRACE`-Umgebungsvariable** (siehe `src/Skald.Terminal/IoTrace.cs`): Auf einen
Dateipfad gesetzt, protokolliert sie jeden `SetCursor`/`Print`/`PrintLine`/`WriteStyled`/
`WriteStyledTracked`/`SetWindow`/`DrawPicture`/`ApplyWindowLayout`/`PositionCursor`/`RenderSixel`-
Aufruf inkl. berechneter Zielposition (Roh- UND Zellen-Werte) in eine separate Datei, OHNE die
Spiel-Konsolenausgabe zu beeinflussen. Empfohlene Kombination mit `--story` für reproduzierbare,
selbst durchführbare Diagnose-Läufe:
```powershell
$env:SKALD_IO_TRACE = "C:\AI\Skald\io-trace.log"
dotnet run --project .\src\Skald.Terminal\Skald.Terminal.csproj -- --story ZorkZero.z6
```
**Wichtig:** Bei JEDEM neuen PowerShell-Tab muss die Variable neu gesetzt werden. Vor dem Lesen
immer prüfen, ob die Datei seit dem letzten Build/Lauf neu geschrieben wurde
(`(Get-Item .\io-trace.log).LastWriteTime` gegen `Get-Date`).

**`C:\AI\Skald\ClaudeTools\Screenshot.exe`** (vom Benutzer bereitgestelltes CLI-Tool, NICHT die
MCP-eigene `Windows-MCP:Screenshot`-Funktion — die schlägt auf dieser Maschine zuverlässig fehl):
```powershell
cd C:\AI\Skald\ClaudeTools
.\Screenshot.exe --list-windows
.\Screenshot.exe --title "pwsh in Skald" C:\AI\Skald\shot.png
```
Danach IMMER `Filesystem:copy_file_user_to_claude` + `view`-Tool nutzen. Bei Absturz: siehe 0.5
für den Fallback. Temporäre Screenshot-Dateien nach Gebrauch wieder löschen.

**Offene Frage (vom Benutzer noch nicht entschieden):** Soll `ClaudeTools/` (aktuell
ungetrackt) ins Git-Repo committet werden? Nicht eigenständig entscheiden.

**Erkenntnis zur Fehlersuche bei interaktiven Konsolen-Apps:** `dotnet run`/`Skald.exe` per
`Start-Process` mit umgeleitetem Ein-/Ausgabe-Handle zu starten FUNKTIONIERT NICHT —
Spectre.Console braucht ein echtes Konsolen-Handle. Echte interaktive Verifikation erfordert
den Benutzer ODER ein eigenes, sichtbares Konsolenfenster + Screenshot-Tool (s. 0.5/0.6) +
GUI-Automatisierung (s. 0.5).


### 0.7 Diagnose-Technik: Isoliertes Compositing-Testprogramm (`ClaudeTools/SixelLayerTest`, NEU)

Um bei Bug #47 zweifelsfrei zwischen "Fehler in `TerminalGraphicIO`s Positionierung/Timing"
und "Fehler im Sixel-Compositing selbst (Encoder oder Terminal)" zu unterscheiden, wurde ein
eigenständiges Wegwerf-Testprojekt angelegt: `C:\AI\Skald\ClaudeTools\SixelLayerTest\`
(referenziert nur `Skald.Sound.csproj`, keine Abhängigkeit zu `Skald.Terminal`). Es lädt
dieselben 9 echten ZorkZero-Blorb-Ebenen (`pic=17,10,11,20,13,22,15,24,481`), dekodiert sie
mit dem echten `PngDecoder` und schreibt sie NACHEINANDER, mit `Thread.Sleep(300)` dazwischen,
per `SixelEncoder.Encode()` an dieselbe feste Terminalposition (ANSI-CUP `\x1b[6;6H`) —
komplett unabhängig von `EffectiveScreenTopRow`, `PositionCursor`, Compositing-Puffer oder
irgendeinem anderen `TerminalGraphicIO`-Code. Start IMMER über `wt.exe new-tab` (nicht
`Start-Process powershell`), damit `WT_SESSION` gesetzt ist und der Sixel-Pfad garantiert aktiv
ist (s. 0.5). Ergebnis: identischer einfarbiger Fleck wie im echten Spiel — das isoliert den
Fehler zweifelsfrei auf das Sixel-Compositing selbst.

**Ebenfalls in dieser Sitzung etabliert: direkte PNG-Decoder-Verifikation ohne App-Start**
(Ergänzung zu Abschnitt 0.4s PowerShell-Snippet, das nur EINEN einzelnen Pixel prüft) —
Zählt opake vs. transparente Pixel UND sammelt Beispiel-Farben pro Ebene, um "decodiert jede
Ebene die erwartete, unterschiedliche Farbe" systematisch statt punktuell zu prüfen:

```powershell
Add-Type -Path "C:\AI\Skald\src\Skald.Sound\bin\Debug\net10.0\Skald.Sound.dll"
$bm = ([Skald.Sound.BlorbResourceMap]::Load("C:\AI\Skald\GAME\ZorkZero.blb")).Value
foreach ($n in 17,10,11,20,13,22,15,24,481) {
  $raw = $bm.TryGetPicture($n).Value
  $img = [Skald.Sound.PngDecoder]::Decode($raw[8..($raw.Length-1)])
  $opaque=0; $sample=@()
  for ($y=0; $y -lt $img.Height; $y++) { for ($x=0; $x -lt $img.Width; $x++) {
    $px = $img.GetPixel($x,$y)   # ValueTuple<byte,byte,byte,byte> — .Item1..Item4, NICHT .R/.A!
    if ($px.Item4 -ge 128) { $opaque++; if ($sample.Count -lt 4) { $sample += "($($px.Item1),$($px.Item2),$($px.Item3))" } }
  }}
  Write-Host "pic=$n opaque=$opaque sample=$($sample -join ' ')"
}
```

**Wichtiger Stolperstein dabei:** `PngDecoder.Decode()` gibt die `PngImage` DIREKT zurück, KEIN
`Result<T>` (anders als die meisten Skald-APIs) — ein `.IsOk`-Check darauf liefert in PowerShell
stillschweigend `$null`/`$false` statt eines Fehlers und täuscht einen Decode-Fehlschlag vor.
Und `GetPixel(x,y)` liefert ein `ValueTuple<byte,byte,byte,byte>` (`.Item1`..`.Item4`), NICHT ein
Objekt mit `.R`/`.G`/`.B`/`.A`-Properties — PowerShell akzeptiert `$px.A` klaglos, gibt aber
immer `$null` zurück, was `$null -ge 128` zu `$false` auswertet und so JEDEN Pixel als
"transparent" zählt, selbst wenn der Decoder korrekt arbeitet. Beide Fallen kosteten in dieser
Sitzung mehrere fehlgeschlagene Testläufe, bevor der eigentliche (korrekte) Decoder-Output
sichtbar wurde.

**WinFrotz-Referenz-Quellcode:** Seit dieser Sitzung liegt der Original-Quellcode von WinFrotz
1.29 (die Referenz-Implementierung, gegen die Skald per Screenshot verglichen wird) lokal unter
`C:\AI\Skald\WindowsFrotz\Source\` vor (`Generic/` = plattformunabhaengiger Frotz-Kern inkl.
`screen.c` mit allen `z_*`-Opcode-Handlern; `Win/` = Win32/MFC-Anzeigeschicht, u.a. `FrotzCore.cpp`
`os_picture_data`/`os_draw_picture`, `FrotzWnd.cpp` `CalcScalingERF`/`ResizeDisplay`). Bei JEDEM
offenen Rendering-/Layout-Befund zuerst hier nach der tatsaechlichen Referenzformel suchen, statt
visuell zu raten oder den Skalierungsfaktor zu schaetzen — s. Abschnitt 0.3 fuer ein Beispiel
(exakte Ursache des Leerzeilen-Befunds per `Select-String`/`Get-Content` auf diesen Quellcode
gefunden). Noch NICHT systematisch durchsucht: `Generic/text.c` (Wortumbruch-Feinheiten),
`Win/FrotzGfx.cpp` (Bild-Compositing-Details).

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

## 16. Bekannte Bugs (gefixt, zur Dokumentation — chronologisch)

**Bugs #30-58 hier als Kurzindex — volle Fassung jeweils in `CLAUDE_HISTORY.md`.**

| # | Problem | Fix |
|---|---|---|
| 1 | `ClassicMachine` war `sealed` → LargeMachine CS0509 | `sealed` entfernt |
| 2 | PowerShell-Curly-Quotes (`"`/`"`) in `build-msi.ps1` → ParseException | Datei mit ASCII-Quotes neu geschrieben |
| 3 | XML-Kommentar `wix -- build` in `skald.wxs` → WIX0104 (`--` in XML-Kommentaren verboten, XML 1.0 §2.5) | `--` aus dem Kommentar entfernt |
| 4 | `GET /` gab JSON-Info statt Redirect auf `/play` | `Results.Redirect("/play")`; verwaister `ServerInfoResponse`-Record entfernt |
| 5 | `WebSocketHandler.CreateMachine`: v6-Spiele (GraphicMachine) nicht behandelt → "Unsupported version: 6" | `MachinePluginBase?` Return-Typ; `ConfigurePostBoot()` für post-Boot Quetzal-Setup |
| 6 | `WebSocketIO.EraseWindow/EraseLine` sandten ANSI-Escapes — JS-Client strippt sie → Screen-Clear no-op | `GameOutputMessage(Clear:true)` statt ANSI; `EraseLine` → no-op |
| 7 | `GameOutputMessage.Style/FgColor/BgColor` vom JS ignoriert → Textformatierung unsichtbar | `appendGameOutput(m)` wertet alle Felder aus |
| 8 | `theme-update`-Servernachricht im JS nicht behandelt | `applyExternalTheme(css)` hinzugefügt |
| 9 | `TerminalIO.SetCursor`: row-1 absolut — Window 1 muss `Console.WindowTop` addieren | `windowBase = _activeWindow == 1 ? Console.WindowTop : 0` |
| 10 | `TerminalIO.WriteStyled`: `TextStyle.Fixed` erzeugte Spectre-Token `"default"` — resettet Farben statt Festbreitenschrift | Token entfernt |
| 11 | `Op_ReadChar` ignorierte `ops[1]` (Timeout) — TLH/Sherlock Sound-Timing defekt | `timeoutMs = ops[1] * 100` an `ReadCharAsync` |
| 12 | `Op_Read` v5: `buf[1]` nach Lesen nicht aktualisiert (Spec §7.1.1) | `WriteByte(textBuf+1, preFilled + input.Length)` |
| 13 | `WriteInterpreterHeader`: Flags1 Bit 7 (Timed Keyboard) nicht gesetzt | `0x80` für v3/v4/v5 hinzugefügt |
| 14 | `QuetzalService.Save`: kein `Directory.CreateDirectory` → Exception bei fehlendem SAVE-Ordner | Vor `File.WriteAllBytes` eingefügt |
| 15 | IL2104/IL2026 Trim-Warnungsflut (100+) beim Installer-Build | `PublishTrimmed=false` gesetzt; komplexe `JsonTypeInfo<T>`-Workarounds wieder zurückgerollt |
| 16 | Terminal-Menü-Sprache erst nach Neustart aktiv | `_loc` nicht `readonly`; nach Sprachwechsel sofort `ResxLocalizer.Create(...)` |
| 17 | `Program.cs` verwendete `?? "en"` statt `LocaleDetector` — Systemsprache ignoriert | `new LocaleDetector().Detect(lang ?? config.Language)` |
| 18 | Theme-Änderung ohne sichtbaren Effekt — `Console.BackgroundColor` von Spectre.Console ignoriert | ANSI SGR-Codes direkt schreiben (`ApplyThemeAnsi`) |
| 19 | Web ohne About-Menü, keine Versionsangabe sichtbar | `/about`-Endpoint + About-Modal im Web; Versionsanzeige im Terminal-Hauptmenü und About-Screen ergänzt |
| 20 | Web keine Übersetzung, kein Sprachselektor | `/strings`-Endpoint + `applyStrings()` im JS; Sprachselektor im Settings-Modal |
| 21 | `.de.resx` mit ASCII-Ersatzschreibweisen ("ue", "ae") statt echten Umlauten | Komplett neu mit XML-Entities (`&#228;` etc.) |
| 22 | Web Modal-Titel und Footer-Buttons (Settings/About/Save/Load) blieben hardcoded englisch | IDs an allen Titeln/Buttons; `StringsResponse` um `*Title`/`*Btn`-Felder erweitert; `Dialog.Close` + `Settings.LineHeight` als neue Keys |
| 23 | `submitInput` rief nicht mehr existierende Funktion `appendText('\n')` auf → ReferenceError blockierte jede Eingabe | Direktes `<span>\n</span>`-Element statt Funktionsaufruf |
| 24 | `backdrop`-Click-Handler unleserlich (`!==null` am Zeilenende) | In lesbaren `const hasCancel`-Block umgeschrieben |
| 25 | Web: Curses.z5-Intro ließ sich nicht mit Leertaste verlassen | `InputRequestMessage.Mode` ("line"/"char") wird jetzt im JS gelesen; `charMode`-Zweig im Keydown-Handler sendet sofort bei erstem Tastendruck |
| 26 | Web: Restart führte zu `Unknown opcode`-Exception (Race Condition: `Restart()` parallel zu laufendem `Step()`) | `_restartPending`-Flag; `ReceiveLoop` setzt Flag statt direktem `Restart()`-Aufruf; `RunLoop` führt Restart sicher nach `Step()` aus |
| 27 | `ReceiveLoop` war `static` markiert, griff aber auf Instanzfeld `_restartPending` zu → Compile-Fehler, der den GESAMTEN Build scheitern ließ, ohne dass es als "Fehler" auffiel | `static` entfernt |
| 28 | `ConfigureHostOptions(o => ...)` mit falscher Lambda-Arität (`Action<HostOptions>` statt `Action<HostBuilderContext,HostOptions>`) → Compile-Fehler | `(_, o) => o.ShutdownTimeout = ...` |
| 29 | `Headers.CacheControl`-Property unsicher bzgl. Kompatibilität | String-Indexer `Headers["Cache-Control"]` verwendet |
| 30 | Wiederholte "Fix wirkt nicht"-Meldungen trotz gruenem Build | Ursache waren veraltete Build-Artefakte (`publish/`, `dist/win-x64/`), kein Code-Fix — siehe Abschnitt 0 |
| 31 | `GraphicMachine.Boot()`/`Restart()` sprangen auf die Routinen-HEADER-Adresse statt die erste Instruktion | `+1` ergaenzt; jedes v6-Spiel crashte vorher sofort beim Boot |
| 32 | `WriteInterpreterHeader` liess Screen-/Font-Size-Header-Felder ungesetzt | Felder ergaenzt; v6-Spiele crashten vorher mit Division-by-zero vor jeder Ausgabe |
| 33 | `RealStoryTests.FindStory()` ging eine Verzeichnisebene zu hoch | Robuste Aufwaertssuche; alle Story-Tests liefen zuvor jahrelang unbemerkt als No-Op |
| 34 | `Op_SetColour` verstuemmelte den True-Colour-Sonderwert 0xFFFF zu Index 255 | `ResolveSetColourValue`/`DecodeTrueColour` aufgeteilt + `WriteStyled`-Fallback; behob Spectre-Markup-Crash |
| 35 | `DrawPicture`/`ErasePictureArea` ignorierten x/y-Parameter komplett | Neue `PositionCursor`-Methode; behob gestapelte Banner-Fragmente in Spalte 0 |
| 36 | `ApplyWindowLayout` war No-Op, `Op_SplitWindow` aktualisierte den `WindowManager` nie | `WindowManager.TileSplit()` + echte Layout-Uebernahme; behob falsch positionierten Status-/Bildtext |
| 37 | Fenster-1-Anker fragte `Console.WindowTop` bei jedem Aufruf frisch ab statt einmalig zu cachen | `_screenTopRow`-Cache; Banner driftete vorher beim Scrollen auseinander |
| 38 | `_column`-Wortumbruch-Tracker war fensterunabhaengig und wurde von `SetCursor` nie aktualisiert | `_column` protected + von beiden `SetCursor`-Implementierungen gepflegt; behob Text an falscher Zeile |
| 39 | `Op_SetCursor` gab den Spalten-Operanden unsigned weiter | `(short)`-Cast + `GetWindowWidth()` fuer negative (rechtsbuendige) v6-Spalten |
| 40 | `Op_DrawPicture`/`Op_ErasePicture` defaulteten fehlende y/x auf `1` statt `0` | Spec-konforme Korrektur — behob aber NICHT das gemeldete Symptom, siehe Korrektur-Eintrag direkt danach und Bug #41 |
| — | Korrektur zu Bug #40 | Frischer Trace zeigte: ZorkZero sendet bei den betroffenen Icons `(1,1)` explizit, nicht weggelassen — Fix war trotzdem korrekt, echte Ursache war Bug #41 |
| 41 | `RenderSixel` rueckte nach jedem Bild immer nur exakt 1 Terminalzeile vor, unabhaengig von echter Bildhoehe | `rowsOccupied`-Berechnung + `ClampToBuffer`; behob "Text ueberschreibt Sixel-Grafik" |
| 42 | Bild-Koordinaten/-Groessen wurden 1:1 als Zeichenzellen behandelt statt durchs Blorb-Reso-System skaliert | `SetPictureReference` + `PicCellScale`/`PicPixelScale`; behob "Grafiken zu klein" und Positionsfehler |
| 43 | Transparenz fehlte in drei Schichten (PngDecoder-`tRNS`, SixelEncoder-P2, RenderHalfBlock-Alpha) | Alle drei gefixt; Kompass zeigte vorher nur einen flachen, einfarbigen Fleck statt Komposition |
| 44 | Fenster-0-Bilder nutzten den nur fuer Fenster 1 gedachten gepinnten Bildschirm-Anker | `EffectiveScreenTopRow()`; Inline-Raumicons waren vorher spurlos unsichtbar |
| 45 | Halbblock-Fallback konnte mehrschichtige Bilder architektonisch nicht darstellen (kein In-Memory-Compositing) | Grundstein fuer den spaeteren `ImageCompositor` (Bug #52) |
| 46 | ConPTY Win32/VT-Cursorkanaele liefen auseinander | Direkte ANSI-CUP-Schreibvorgaenge in denselben Stream wie die Sixel-Daten; behob ~20 Spalten Versatz in Fenster 1 |
| 47 | Sixel-Pfad hatte kein In-Memory-Compositing — jede der 9 Kompass-Ebenen eigene, unabhaengige DCS-Sequenz | Isoliertes Testtool `ClaudeTools/SixelLayerTest` (Abschnitt 0.7) grenzte den Fehler auf das Sixel-Compositing selbst ein |
| 48 | Bildschirmgroesse wurde in Zeichen-Einheiten statt echten Pixeln ans Spiel gemeldet | Korrekte Pixel-Meldung; Spiel berechnete vorher falsche Fenster-Layouts |
| 49 | `SetCursor` addierte row/col weiterhin als Zellen statt (seit Bug #48) als echte Pixel | Nachgezogen; Positionen lagen vorher weit daneben |
| 50 | Kein Bug — `PrintLine` hatte nur kein Tracing | Trace-Logging ergaenzt, Verhalten war bereits korrekt |
| 51 | `SetWindow(0)` kollabierte bei jedem Fensterwechsel auf Zeile 1 statt die letzte Fenster-0-Position beizubehalten | Position wird jetzt korrekt beibehalten |
| 52 | Kein Bug (Fenster 0/1/7 bewusst am selben Ursprung verankert) — `DrawPicture` sandte aber jede Fensterebene separat statt zu komponieren | Grundlage des heutigen `ImageCompositor`/`_windowBuffers`-Systems (siehe Bug #78 fuer die aktuelle Weiterentwicklung) |
| 53 | Kein eigener Bug — Nebeneffekt von Bug #59 (Parser lehnte vorher fast jedes Wort ab) | Echte Raumwechsel wurden nie erreicht; loeste sich mit #59 von selbst |
| 54 | v6-Opcode `pull` faelschlich nach v1-5-Semantik behandelt (fehlendes Store-Byte) | v6-Sonderfall ergaenzt |
| 55 | `GraphicMachine.Step()` fing `ZMachineRestartException` nicht ab (anders als `ClassicMachine`) | Abgefangen; `@restart` crashte vorher in v6 |
| 56/57 | Zwei weitere Store-Byte-Opcode-Bugs derselben Klasse wie #54 (`pop`/`catch`, optionaler `pull`-Operand) | Beide nach demselben Muster gefixt |
| 58 | v6 `push_stack`/`pull stack` nahmen ein falsches Zwei-Wort-Tabellenkopf-Layout an statt des Standard-Ein-Wort-Layouts | Layout korrigiert |
| 59 | Folgefehler zu #58: `Op_PushStack`/`Op_PopStack` hatten Branch-/Vorzeichenfehler (Vergleich mit Frotz-Quellcode) — Nutzer-Stack lief bei jedem Parser-Aufruf voll | Beide korrigiert; 314/314 Tests gruen; Prolog-Uebergang erstmals erreicht. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 60 | Text stapelte sich immer UNTER Bildern statt daneben zu fliessen (Seitenfluss) | `GetEffectiveWidth()`/`AfterLineBreak()`-Hooks in `TerminalIO`/`TerminalGraphicIO`; 3 Nachtraege (Absatzumbrueche, Bild-ueberschreibt-Bild). Volle Herleitung: `CLAUDE_HISTORY.md` |
| 61 | `FontPixelHeight` war 16 statt der vom Spiel erwarteten 8 (MCGA-Konvention) — zwei Kopfzeilen kollabierten auf dieselbe Zelle | Auf 8 korrigiert. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 62 | `SetCursor` prüfte `column < 0` nach statt vor der Division durch `FontPixelWidth` — Vorzeichen ging bei kleinen Werten verloren | Vorzeichen jetzt am Rohwert entschieden. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 63 | `picture_data` lieferte unskalierte Blorb/Reso-Masse statt Device-Pixel-Groesse (Spec-Verstoss) | `IGraphicIO.ScalePictureSize`. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 64 | Folgefehler zu #63: dynamisch berechnete Bild-Positionen kamen jetzt ebenfalls in Device-Pixeln, `PositionCursor` erwartete aber Reso-Einheiten | Positions-Umrechnung wie `SetCursor` vereinheitlicht. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 65 | Rechtsbuendig-Formel fuer negative `set_cursor`-Spalten hatte ein ueberzaehliges `+1` | Entfernt. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 66 | `GetWindowLeftMarginCells`/`RightMarginCells` skalierten `set_margins` faelschlich ueber das Reso-Verhaeltnis (3x zu gross) | Auf `FontPixelWidth`-Division umgestellt. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 67 | Default-Theme faerbte v6-Sitzungen fast schwarz, WinFrotz-Referenz zeigt helles Grau | `GetEffectiveThemeColors()`-Hook nur fuer Theme `"default"`. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 68 | `TryGetPictureDimensions` erkannte nur `PNG `-Chunks, nicht den Blorb-`Rect`-Platzhaltertyp — Kompass-Position kollabierte auf (0,0) | `Rect`-Chunk-Erkennung ergaenzt; 326/326 Tests gruen. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 69 | `-2`-Sicherheitsmarge vor dem Downscale-Budget halbierte das exakt bildschirmfuellende Banner ungewollt | Marge entfernt. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 70 | Zeilen-Belegungszaehler in `RenderSixel` teilte durch hartcodierte 16 statt `FontPixelHeight` | Korrigiert. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 71/72 | Bilder wurden nur gegen die logische 8px-Konvention skaliert, nicht die reale Terminal-Glyphengroesse — hohe Bilder kamen zu kurz heraus | `renderImg` separat auf `GetRealFontPixelSize()` (`GetCurrentConsoleFontEx`, Fallback 9x19) gestreckt, Cursor-Vorruecken blieb unabhaengig. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 73 | Sixel-Banner/-Saeulen/-Kompass verschwanden nach dem ersten Spielzug (kein Redraw nach Scroll) | DECSTBM-Scrollregion + `BeforeBlockingRead()`-Replay aus `_window7History`. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 74 | `GetEffectiveWidth()` ignorierte die vom Spiel deklarierte engere Fenster-0-Breite — Text lief in die rechte Saeule | `GetWindowDeclaredRightEdgeCol(0)` ergaenzt. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 75 | `AfterLineBreak`s Fallback-Spalte liess den Fenster-Ursprungs-Offset (16 Zellen) weg — erste 2-3 Zeichen umgebrochener Zeilen verschwanden hinter der linken Saeule | Auf `GetWindowOrigin(0).col` umgestellt. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 76 | Frisch vom Scrollen freigelegte Zellen behielten Windows Terminals Default-Hintergrund statt der aktiven SGR-Farbe | `PaintRestOfRow()`-Helper in `AfterLineBreak`. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 77 | Bug #76 unvollstaendig — drei weitere Cursor-Sprungstellen (`SetCursor`/`SetWindow`/`PositionCursor`) blieben ungestrichen, zudem fehlte der Streifen zwischen Saeule und Absatz-Einzug | `GetWindowRawOriginCol` + Paint-Pattern auf alle drei Stellen ausgeweitet. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 78 | `_windowBuffers` erlaubte nur EINEN Bildbereich pro Fenster — Fenster 7s drei nicht ueberlappende Bilder (Banner+2 Saeulen) loeschten sich gegenseitig, Kompass-Farben fielen auf reine EGA-Palette zurueck (kein Banner-Grundton) | `Dictionary<int, List<WindowPictureBuffer>>`; Trigger jetzt ueber (Fenster,Col,Row); 329/329 Tests gruen, 2 neue Regressionstests. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 79 | `BeforeBlockingRead`-Replay sicherte nur GETRACKTE Cursor-Felder, nie die echte physische Konsolenposition — Spielerbefehl-Echo/Raumtitel landeten an falscher Stelle nach mehreren Zuegen | Echte `Console.CursorLeft/Top`-Position zusaetzlich gesichert/wiederhergestellt. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 80 | JEDER `WriteStyled`-Aufruf nahm wegen `TextStyle.Fixed` den Markup-Pfad; fehlende Hintergrundfarbe im Markup liess Spectre eigene Default-Farbe einsetzen statt den ANSI-Zustand zu erben — drei sichtbar unterschiedliche Grautoene | Beide Farben immer explizit im Markup, Fallback auf `GetEffectiveThemeColors()`. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 81 | Nearest-Neighbour-Streckung verzerrte MCGA-Ordered-Row-Dithering (Saeulen-Artwork) periodisch zu dicken Baendern ("Bump"-Artefakte) | `ResizeBilinear` nur fuer `RenderSixel`s finale Streckung. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 82 | Bei breiten Konsolen (208 Spalten) uebermalte jeder Kompass-Redraw die kurz zuvor geschriebene Statuszeile | `OnTextChunkWritten`-Hook + `_window1TextHistory` + `RedrawWindow1Text()`. Volle Herleitung: `CLAUDE_HISTORY.md` |
| 83 | Kompass wich farblich von WinFrotz ab (einheitlich orange, kein N/W/E/S lesbar, roter `pic=481`-Fleck) | `ComposeOverlapping` transitive Huelle + `RemapEgaKeyColours`. Volle Herleitung: `CLAUDE_HISTORY.md` |
| - | Kein Bug: Seitenfluss-Einzugssprung bei breiten Konsolen | Live-Vergleich mit WinFrotz zeigt identisches Verhalten — spec-konform |
| 84 | `GetCurrentConsoleFontEx` liefert unter ConPTY/Windows Terminal nichts — Fallback 9x19 war falsch (echte Zelle 10x20px), Banner/Text liefen unter die rechte Saeule | Neue `QueryCellSizeViaXtwinops()` (`CSI 16 t`), gecacht in `GetRealFontPixelSize()`. 329/329 Tests gruen, live verifiziert |
| 85 | Fenster-1-Statuszeilentext hatte grauen Kasten-Hintergrund statt Bannerfarbe | Pixel-Canvas (`_canvas`/`CanvasPaint`) + `WriteStyledOnCanvas` sampelt Bannerfarbe pro Zelle, roh per ANSI geschrieben. 329/329 Tests gruen, live verifiziert |
| 86 | `get_cursor` lieferte immer (1,1), `get_wind_prop` Prop 4/5 nie aktualisierte Werte | `IGraphicIO.GetCursorPixels()` (live in `TerminalGraphicIO`), von beiden Opcodes fuer das aktive Fenster genutzt. 329/329 Tests gruen, live verifiziert. Behebt NICHT den offenen Leerzeilen-Befund (0.3) — dort nur 1 Abfragepunkt pro Bild, kein Polling |

---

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
## 18. Vollständige Dateiliste (v1.1.0)

```
Skald.sln
VERSION                              ✅ "1.1.0"
CHANGELOG.md                         ⚠️ veraltet (Stand v1.0.0)
global.json                          (net10.0 SDK-Pin)
README.md
.gitignore / .gitattributes        ✅ `.gitignore` existiert (Commit `6507075`) — `GAME/`
                                     bewusst versioniert (Testdaten), `SAVE/`/`DATA/` und
                                     Build-Artefakte ausgeschlossen; `.gitattributes` existiert.
.github/workflows/ci.yml             ✅ Build + Test + Publish + MSI + AppImage

src/Skald.Core/
  Skald.Core.csproj
  Result.cs                          ✅
  CPU/
    MachinePluginBase.cs             ✅
    ExecutionLoop.cs                 ✅ (ReadChar-Timeout, buf[1]-Fix; Instruktions-Trace-Ringpuffer
                                        für "Unknown opcode"/Div-durch-Null-Diagnose, s. unten;
                                        `TraceLog`-Hook (Bug #51) auf split_window/set_window/
                                        move_window/window_size; `Op_Pull` versions-verzweigt +
                                        `PopUserStack`-Helper fuer v6 (Bug #54); `Op_Pop`
                                        versions-verzweigt zu `catch` in v5+ (Bug #56); `Op_Throw`
                                        (2OP:28) neu implementiert (Bug #56); `Op_Pull`
                                        Null-Operanden-Absicherung (Bug #57))
    OpcodeDispatcher.cs              ✅
    ZStack.cs                        ✅
  Config/
    AppDirectoryService.cs           ✅
    InterpreterConfig.cs             ✅ (JsonStringEnumConverter, nicht generisch; GraphicsConfig/GraphicsMode)
    RuntimeErrorPolicy.cs            ✅
    config.default.json              ✅ inkl. "graphics":{"mode":"auto","sixelColorLevels":6}
  IO/
    IZMachineIO.cs                   ✅
    ISoundPlayer.cs                  ✅
    IGraphicIO.cs                    ✅ `SetPictureReference(resoW,resoH)` (Bug #42); `FontPixelWidth`/`FontPixelHeight` (Bug #48)
  Localization/
    ILocalizer.cs                    ✅
    NullLocalizer.cs                 ✅
    LocaleDetector.cs                ✅
    Resources/
      Strings.resx                   ✅ alle Keys (EN)
      Strings.de.resx                ✅ alle Keys (DE, XML-Entities)
  Memory/
    ZHeader.cs                       ✅ (InitialPC-Kommentar korrigiert)
    MemoryManager.cs                 ✅
  Objects/
    ObjectTree.cs                    ✅
  Text/
    ZsciiEncoder.cs                  ✅
    DictionaryParser.cs              ✅
  WindowManager.cs                   ✅ v6 8-Fenster-Modell; `TileSplit()` neu (Bug #36)

src/Skald.Classic/
  Skald.Classic.csproj
  ClassicMachine.cs                  ✅ (Flags1 Bit 7 gesetzt)

src/Skald.Large/
  Skald.Large.csproj
  LargeMachine.cs                    ✅

src/Skald.Graphic/
  Skald.Graphic.csproj
  GraphicMachine.cs                  ✅ (PC+1 nach Routinen-Resolve, Screen-/Font-Size-Header,
                                        s. Bug #31/#32); echte Pixel-Header-Werte statt 1x1 (Bug #48);
                                        `TraceLog`-Property, durchgereicht an `_loop` (Bug #51);
                                        `Step()` faengt `ZMachineRestartException` ab und ruft
                                        `Restart()` auf, analog zu `ClassicMachine` (Bug #55)

src/Skald.Sound/
  Skald.Sound.csproj
  BlorbResourceMap.cs                ✅ `TryGetPictureDimensions` erkennt Blorb-`Rect`-Platzhalter-Chunks (deklarierte Groesse, keine Pixel) statt sie als PNG zu fehlinterpretieren (Bug #68)
  SoundPlayerFactory.cs              ✅
  SoundPlayers.cs                    ✅
  PngDecoder.cs                      ✅ IHDR/PLTE/tRNS/IDAT-Parser, 1/2/4/8/16-Bit-Tiefen,
                                        Colour-Types 0/2/3/4/6; tRNS-Transparenz (Bug #43)
  SixelEncoder.cs                    ✅ 6x6x6-Farbwuerfel-Quantisierung, RLE, Alpha-Schwelle,
                                        DCS-Einleitung mit P2=1 (Bug #43) (siehe Abschnitt 6)
  ImageCompositor.cs                  ✅ Alpha-Compositing ("src over dst") + `OverAt` (beliebiger
                                        Offset) + `ComposeOverlapping` (fensteruebergreifende
                                        Ueberlappung mit Z-Order-Vereinigung), console-frei &
                                        testbar (Bug #45/#52); Trigger jetzt per Fenster+Col+Row
                                        statt nur Fensternummer identifiziert (Bug #78)

src/Skald.Persistence/
  Skald.Persistence.csproj
  QuetzalService.cs                  ✅ (Directory.CreateDirectory-Fix)
  ThemeService.cs                    ✅

src/Skald.Terminal/
  Skald.Terminal.csproj              ✅ Version 1.1.0, kein Trimming, SingleFile+SelfContained
  Program.cs                         ✅ LocaleDetector, Theme-Init, /about, /strings, --graphics-Flag,
                                         Cache-Control-Middleware, ShutdownTimeout-Fix; `--story <Datei>`-Flag (Direktstart, umgeht Hauptmenü)
  TerminalApp.cs                     ✅ Theme-System, i18n, Version-Anzeige, ApplyThemeAnsi; SetCursor virtual (Bug #36); `--story`-Direktstart-Pfad in RunAsync/LoadAndPlayAsync; PrintLine/Print/WriteStyledTracked/WriteStyled voll instrumentiert (Bug #49/#50); `TerminalIO.SetWindow` virtual gemacht (Bug #51); `gm.TraceLog = IoTrace.Log` Verdrahtung; `GetEffectiveThemeColors()` virtual-Hook fuer Theme-Aufloesung (Bug #67); `BeforeBlockingRead()` virtual-Hook vor ReadLineAsync/ReadCharAsync (Bug #73); `OnTextChunkWritten()`-Hook + `WriteStyledAt()`-Helper fuer Text-nach-Bild-Redraw (Bug #82)
  TerminalGraphicIO.cs               ✅ erbt TerminalIO inkl. Theme-Init; Sixel/Halbblock-Auswahl; ApplyWindowLayout/GetWindowOrigin (Bug #36); Reso-Skalierung (Bug #42); EffectiveScreenTopRow (Bug #44); `_windowBuffers` Pro-Fenster-Bildpuffer + `ComposeAndRender` fensteruebergreifendes Compositing (Bug #45/#47/#52, ersetzt frueheren globalen `_compositeBuffer`); `FontPixelWidth/Height`, Pixel→Zellen in GetWindowOrigin/GetWindowWidth (Bug #48); SetCursor Pixel→Zellen-Umrechnung (Bug #49); `SetWindow`-Override mit Save/Restore + ANSI-CUP-Wiederherstellung fuer Fenster 0 (Bug #51); `RenderSixel`/`RenderHalfBlock` mit expliziter (col,row)-Zielposition (Bug #52); SetCursor negative-Spalte ohne ueberzaehliges `+1` (Bug #65); GetWindowLeftMarginCells/GetWindowRightMarginCells ueber `/FontPixelWidth` statt `PicCellScale()` (Bug #66); `GetEffectiveThemeColors()`-Override fuer hellen v6-Default (Bug #67); RenderSixel ohne `-2`-Sicherheitsspanne (Bug #69); rowsOccupied ueber FontPixelHeight statt hartcodierter 16 (Bug #70); `GetRealFontPixelSize()` (GetCurrentConsoleFontEx P/Invoke + Fallback) + renderImg-Streckung getrennt von rowsOccupied (Bug #71/#72); DECSTBM-Scroll-Region + `_window7History`/`BeforeBlockingRead()`-Override fuer persistente Fenster-7-Grafiken (Bug #73); `GetWindowDeclaredRightEdgeCol()` in GetEffectiveWidth (Bug #74); `_windowBuffers` haelt jetzt pro Fenster (ausser Fenster 0) mehrere gleichzeitige Bildbereiche statt nur einen (Bug #78); `ResizeBilinear()` fuer RenderSixel's finale Streckung statt Nearest-Neighbour, behebt Ditherbanding (Bug #81); `_window1TextHistory` + `RedrawWindow1Text()` zeichnet Fenster-1-Statustext nach jedem Bild-Composite neu (Bug #82)
  SixelCapability.cs                 ✅ TERM/TERM_PROGRAM-Heuristik, SKALD_SIXEL-Override
  IoTrace.cs                          ✅ Opt-in `SKALD_IO_TRACE`-Diagnoseprotokoll (s. Abschnitt 0.6)
  AutomationSocket.cs                ✅ Opt-in `SKALD_AUTOMATION_PORT`-TCP-Automatisierung (s. Abschnitt 0.3, Bug #58)
  ConfigLoader.cs                    ✅ einfache JsonSerializerOptions (kein Trim-Workaround mehr)
  ResxLocalizer.cs                   ✅

src/Skald.Web/
  Skald.Web.csproj
  AppJsonContext.cs                  ✅ AboutResponse, StringsResponse (erweitert um *Title/*Btn)
  ClientHtml.cs                      ✅ About-Modal, Settings-Modal mit i18n-IDs, loadStrings,
                                         appendGameOutput (kein appendText mehr), charMode-Handling
  WebSocketHandler.cs                ✅ MachinePluginBase, v6, ConfigurePostBoot, ILocalizer,
                                         _restartPending-Flag (Instanzmethode RunLoop/ReceiveLoop)
  WebSocketIO.cs                     ✅ GameOutputMessage.Clear statt ANSI, Mode "line"/"char"
  WebSocketHandlerOptions.cs         ✅ ILocalizer-Property
  WsMessages.cs                      ✅ GameOutputMessage.Clear, InputRequestMessage.Mode
  WsJsonContext.cs                   ✅
  Program.cs                         (kein eigenständiger Entry-Point; Library)

src/Skald.Tests/
  Skald.Tests.csproj
  MockIO.cs                          ✅ (LastFg/LastBg-Tracking für SetColour-Tests; `FontPixelWidth/Height` settable + `LastWindowLayout`-Tracking, Bug #48)
  ResultTests.cs                     ✅
  LocaleDetectorTests.cs             ✅
  RuntimeErrorPolicyTests.cs         ✅
  NullSoundPlayerTests.cs            ✅
  QuetzalServiceTests.cs             ✅
  ZHeaderTests.cs                    ✅
  ExecutionLoopTests.cs              ✅ `MakeLoopVersioned`-Helper (Bug #54, bewusst KEINE
                                        Ueberladung von `MakeLoop` — haette bestehende
                                        `MakeLoop(0xNN,...)`-Aufrufe stillschweigend korrumpiert);
                                        2 neue Tests: v6-Default-Stack-`pull`, v6-benannter-
                                        Stack-`pull`; 3 weitere Tests (Bug #56/#57): v5+ `catch`
                                        konsumiert Store-Byte, v1-4-`pop`-Regressionsschutz,
                                        verschachtelter `call_2s`→`call_2s`→`throw`-Test,
                                        `pull`-Null-Operanden-Form
  ClassicMachineIntegrationTests.cs  ✅
  TerminalIOTests.cs                 ✅
  RealStoryTests.cs                   ✅ `FindStory()` robuste Aufwärtssuche (Bug #33);
                                        ZorkZero_V6_BootsAndProducesOutput neu
  SixelEncoderTests.cs                ✅ 17 Tests (Palette, Transparenz, RLE, Quantisierung, P2-Einleitung)
  SixelCapabilityTests.cs             ✅ 10 Tests (Env-Var-Heuristik, WT_SESSION, Override)
  WindowManagerTests.cs                ✅ 9 Tests (TileSplit, Snapshot, Clamping)
  PngDecoderTests.cs                   ✅ 4 Tests (tRNS-Transparenz Color-Type 3, 4-Bit-Packing, kurzer tRNS-Chunk) — gegen echte ZorkZero.blb-Bytes verifiziert
  GraphicMachineHeaderTests.cs          ✅ 3 Tests (Bug #48: pixeläquivalente Header-Werte bei realem Font-Pixel-Host vs. 1x1-Default-Fallback, WindowManager-Initialise mit echten Pixel-Dimensionen)
  GraphicMachineRestartTests.cs         ✅ 1 Test (Bug #55: `@restart` in v6 wird jetzt via
                                        `ZMachineRestartException` korrekt gefangen, `Restart()`
                                        aufgerufen, Speicher zurueckgesetzt, PC neu ausgerichtet)
  ImageCompositorTests.cs              ✅ 16 Tests: `Over` (opak, voll transparent, beide
                                        transparent, 9-Ebenen-Regression, Size-Mismatch-Throw,
                                        Bug #45); `OverAt`/`ComposeOverlapping` (4+5 Tests,
                                        Offset-Compositing, Clipping, Ueberlappungs-Erkennung,
                                        Z-Order nach Seq, Fast-Path ohne Ueberlappung, Bug #52);
                                        Mehrfach-Regionen-pro-Fenster + Banner+Saeule+Kompass-
                                        Szenario (2 Tests, Bug #78)
  ... (weitere Testdateien, 328 Tests gesamt)
  testfiles/README.md

installer/
  skald.wxs                          ✅ kein -- in XML-Kommentaren
  build-msi.ps1                      ✅ Default: 1.1.0, ASCII-Quotes
  skald.desktop                      (Linux AppImage)
  skald-web.url                      (Start-Menu URL-Shortcut)

assets/icons/
  icon-512.svg                       ✅ Runenstein + Cursor
  README.md                          (PNG-Export-Anleitung, noch ausstehend)

.config/
  dotnet-tools.json                  WiX 5.0.0 gepinnt (kein OSMF)

⚠️ Build-Artefakte (siehe Abschnitt 0 — Synchronität mit Quellcode nicht garantiert):
publish/                             Self-contained Publish-Output
dist/win-x64/                        Weiterer Self-contained Build-Output
skald-1.1.0-win-x64.msi              Erzeugter Installer im Root

⚠️ Ungetrackt, Entscheidung ausstehend (siehe Abschnitt 0.6):
ClaudeTools/Screenshot.exe           Vom Benutzer bereitgestelltes Screenshot-CLI-Tool (kann abstuerzen, s. 0.5)
ClaudeTools/Screenshot_README.md     Anleitung dazu
ClaudeTools/fallback-screenshot.ps1  Von Claude erstellt: PrintWindow-basierter Notnagel falls Screenshot.exe abstuerzt (s. 0.5)
ClaudeTools/SixelLayerTest/          Von Claude erstelltes Wegwerf-Testprojekt (Bug #47, s. 0.7): isoliert Sixel-Compositing-Test der 9 echten ZorkZero-Kompass-Ebenen
ClaudeTools/launch-banner-debug.ps1  Von Claude erstelltes Startskript für `--story ZorkZero.z6` (umgeht verschachtelte-Anführungszeichen-Fallstrick bei wt.exe, s. Abschnitt 0.5)
ClaudeTools/launch-banner-debug-halfblock.ps1  Dasselbe mit `--graphics halfBlock` für Sixel-vs-Halbblock-Vergleich (Bug #50)
```

**Legende:** ✅ vollständig · ⚠️ veraltet/unsicher · 🔄 ausstehend

---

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
