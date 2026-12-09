# Web-Grafik: V6 im Browser (Canvas) — Stand 2026-11-29

Ziel: ZorkZero (und andere V6-Spiele) mit Grafik im Browser (`Skald.exe --web --port 5050`, `/play?game=ZorkZero`),
Verhalten pixelgleich zu WinFrotz (Referenz, Interpreter-Nr. 4). Vorher hatte `--web` fuer V6 KEINE Grafik
(`WebSocketIO` implementierte nur `IZMachineIO`, kein Canvas).

## 1. Architektur

| Datei | Rolle |
|---|---|
| `src/Skald.Web/WebGraphicIO.cs` (neu) | `WebGraphicIO : WebSocketIO, IGraphicIO`. Pixelmodell auf dem Server (Fenster 0-7, Cursor, Margins, Wortumbruch, Scrollen), schickt Zeichen-Ops an den Client. |
| `src/Skald.Web/WebSocketIO.cs` | nicht mehr `sealed`; Print/SetColor/... `virtual`; Hooks `FlushPending()` und `MakeInputRequest()`. |
| `src/Skald.Web/WsMessages.cs`, `WsJsonContext.cs` | neu: `GfxInitMessage` (`gfx-init`), `GfxOpsMessage` (`gfx`), Client->Server `GfxMetricsMessage` (`gfx-metrics`); `InputRequestMessage` um Cursor/Farbe/Limit erweitert. |
| `src/Skald.Web/WebSocketHandler.cs` | legt `plainIo` + `gfxIo` an; bei `storyData[0]==6` wird `gfxIo` benutzt; nach Boot `SendInitAsync`; `Flush()` vor Spielende; `CurrentIo` (statisch, nur Debug). |
| `src/Skald.Web/ClientHtml.cs` | Canvas-Renderer (`#gfx`, `#gfx-live`), `gfxDispatch` (alle WS-Nachrichten seriell), Live-Eingabe-Overlay, Debug-Shots. |
| `src/Skald.Core/IO/IGraphicIO.cs` | neu: `SetColourRaw(window, fg, bg)` (Default false) und `AmigaInterpreter` (Default false). |
| `src/Skald.Core/CPU/ExecutionLoop.cs` | `Op_SetColour`: ruft zuerst `IGraphicIO.SetColourRaw` (rohe Operanden, Fensteroperand). Terminal-Pfad unveraendert. |
| `src/Skald.Graphic/GraphicMachine.cs` | Header 0x1E = 4, wenn `AmigaInterpreter` (oder Journey). |
| `src/Skald.Terminal/Program.cs` | Debug-Endpunkte (nur mit `SKALD_WEBGFX_DEBUG`). |

### Draw-Ops (`GfxOpsMessage.Ops`, TAB-getrennte Strings)
- `T x y style fg bg text` Textlauf; Client zeichnet Zeichen fuer Zeichen mit den gemessenen Breiten. `bg` leer = transparent.
- `F x y w h color` Rechteck fuellen. `S x y w h dy color` Bereich um dy px nach oben schieben (Rest mit color).
- `P key w h base64(RGBA)` Bild registrieren (Key = SHA1 der Pixel). `D key x y w h` Bild zeichnen.
- `K n x y` Pixelfarbe des Canvas an (x,y) in Slot `@n` merken (os_peek_colour). Farben `@n` werden clientseitig aufgeloest.
- Farben: `#RRGGBB` oder `@n`.

### Metrik-Handshake
Nach `gfx-init` misst der Client Breiten der Zeichen 32..126 (Roman + Bold, `13px "Segoe UI"`-Fallbackkette) und sendet `gfx-metrics`.
Der Server blockiert beim ersten proportionalen Text bis zu 3 s darauf (Fallback: 7 px). Fixed-Font (Style 8): 7 px pro Zeichen.

## 2. Masse (aus dem WinFrotz-Quelltext `ClaudeTools/WindowsFrotz/src` abgeleitet)
- WinFrotz: Segoe UI + Consolas, Font Size 10 pt @ 96 DPI = 13 px; Zeilenhoehe 17, Fixed-Zeichenbreite 7 (`FrotzWnd::CreateFonts`).
- **Schriftgroesse (Skald-Abweichung von WinFrotz):** Default 20 px (`WebGraphicIO.DefaultFontPx`), statt 13 px. Der Client sendet die Einstellung "Schriftgroesse" mit `load` (`fontPx`, 8-40); der Server skaliert Zellgroesse (13 px = 7 x 17) proportional und haelt die Canvas-Groesse bei ca. 1764 x 1105 (weniger Spalten/Zeilen statt groesserem Canvas), der Client leitet die Canvas-Schrift aus der Zellhoehe ab. Aenderung waehrend des Spiels: Hinweis in der Statuszeile (`snote`), Restart-Button baut dann die Verbindung neu auf (neues Layout); Textspiele wirken live per CSS.
- Canvas: 252 x 65 Zellen = **1764 x 1105 px** (Reso 320x200 -> erf = min(1764/320, 1105/200) = 5.5125). Bildgroesse `(int)(native*erf)`, uniform.
- WinFrotz-Fenster hat 1776x1113 px Client (bildschirmabhaengig, 80 % Arbeitsbereich); deshalb brechen Zeilen minimal anders um.
- Client skaliert den Canvas per CSS auf das Browserfenster (`gfxFit`).

## 3. Farben (Frotz `z_set_colour`, in `WebGraphicIO.SetColourRaw`)
- Pro Fenster gespeichert. 0 = behalten, 1 = Default (fg weiss=9, bg schwarz=2), 15 als fg = behalten, 15 als bg = transparent (TRANSPARENT_FLAG angenommen), -1 (0xFFFF) = Pixelfarbe am Cursor (-> `K`-Op).
- Palette 2..12 = Frotz-`m_colours` (RGB5): schwarz, rot, gruen, gelb, blau, magenta, cyan, weiss, hellgrau (#B5B5B5), mittelgrau, dunkelgrau.
- Mit Interpreter-Nr. 4 sendet ZorkZero fuer das Textfenster Farbe **10** (= #B5B5B5). Die alte Terminal-Sonderregel "9 als Hintergrund = Grau" gilt nur noch ueber `WhiteIsGrey` (Web: nur noch Fallback).

## 4. Bilder
`PngDecoder` (Skald.Sound) -> `ApplyAdaptivePalette` (APal-Gemeinschaftspalette, aus Terminal portiert) -> sonst `RemapEgaKeyColours` -> RGBA an den Client.
Skalierung wie WinFrotz `FrotzGfx::Paint`: ganzzahliger Faktor = Nearest, sonst 2*ceil(Faktor) vergroessern (Nearest) und glatt herunterskalieren (`gfxDrawPic`).
**Kein Gamma** im Web (`PictureGamma=false`): WinFrotz (Amiga) zeigt die Roh-Palette (Pixelvergleich: Banner 102,34,0 / 170,102,68 / 68,0,0). Das Terminal nutzt weiter Gamma 0.822 (andere Bedingungen, nicht angefasst).
Nicht portiert: Neuzeichnen adaptiver Bilder bei Palettenwechsel (Terminal Bug #124 / Fenster-7-Replay); im Canvas sind Fenster unabhaengig, evtl. unnoetig, aber ungetestet.

## 5. Zentrale Erkenntnis: Interpreter-Nummer 4
WinFrotz-Registry `HKCU\Software\David Kinder\Frotz\Interpreter\Number = 4` (Amiga). Skald meldete 6 (MS-DOS) ausser bei Journey.
Mit 6 weicht ZorkZero ab (eine Zeile mehr/weniger vor "Banquet Hall", Farbe 9 statt 10, dunkler Schatten am Zierbuchstaben fehlt).
`WebGraphicIO.AmigaInterpreter` ist standardmaessig **true** (Env `SKALD_WEBGFX_INTERP=6` schaltet ab). Terminal-Host unveraendert (meldet weiter 6 fuer Nicht-Journey).
Bei Amiga zaehlt Frotz den Newline-Countdown am Zeilenanfang (ausser MS-DOS + ZorkZero Release 393 am Ende); `NewlineObserver` wird bei uns nach dem Cursorvorschub gerufen — falls Newline-Interrupts (Text neben Bildern) abweichen, hier suchen.

## 6. Debug- und Vergleichs-Workflow
Env-Variablen vor dem Start des Servers:
- `SKALD_WEBGFX_TRACE=<datei>` Trace (SetColourRaw, SetWindow, SetCursor, Layout, DrawPicture).
- `SKALD_WEBGFX_DEBUG=<ordner>` aktiviert `POST /gfx-cmd` (Body = Befehl, wird als Eingabe eingespeist) und `POST /gfx-shot?name=x` (Canvas-PNG in Originalgroesse).
- `SKALD_WEBGFX_INTERP=6` Interpreter-Nr. 6 erzwingen.

Ablauf (jeder Aufruf < 30 s, sonst Tool-Timeout; Server mit `Start-Process -PassThru` starten, PID in Datei, nur diese PID beenden):
1. `dotnet build src\Skald.Terminal\Skald.Terminal.csproj -c Debug` (vorher eigenen Server stoppen, sonst gesperrte Exe).
2. Server: `Skald.exe --web --port 5050` (WorkingDirectory `C:\ai\Skald`), Edge: `http://localhost:5050/play?game=ZorkZero&shot=1` (`shot=1` speichert nach jeder Eingabe `latest.png` + `shot-N.png`; F9 = manueller Shot).
3. Befehle: `Invoke-WebRequest -Uri http://localhost:5050/gfx-cmd -Method Post -Body ne -UseBasicParsing`, dazwischen ~1,2 s warten.
4. WinFrotz: `ClaudeTools\WindowsFrotz\Frotz.exe "C:\ai\Skald\GAME\ZorkZero.z6"` (Blorb daneben), `ClaudeTools\Screenshot.exe --title "Windows Frotz" --onlyfile <png>`.
5. Dateien in die Claude-Sandbox holen (`copy_file_user_to_claude`), Vergleich mit Python/PIL:
   WinFrotz-Screenshot 1786x1192 -> Client-Ausschnitt x0=10, y0=57, Breite 1776, Hoehe 1113 -> auf 1764x1105 skalieren (Faktor 0.9932) und mit dem Shot nebeneinander legen / Pixelfarben vergleichen.
Hinweis: Die Bildansicht (`view`) skaliert gross herunter; Positionen immer numerisch in der Sandbox messen. `create_file` schreibt nur in die Sandbox, Dateien auf der Windows-Platte mit dem Windows-MCP `FileSystem write` schreiben.

## 7. Tests
- `src/Skald.Tests/ZorkZeroWalkthroughTests.cs` (`ZorkZero_Walkthrough_Prolog_bis_Schritt3`): headless `GraphicMachine` + `SherlockWalkthroughTests.ScriptIO`, Befehle aus `GAME/ZorkZero_Commands.txt` (aus `GAME/ZorkZero_Walkthrough.txt`). Prolog, Schritt 1-3 (Thron/Jester-Raetsel, T-Square, Violine); Zufall (Jester, Taube) per Env `SKALD_RANDOM_SEED=1` fixiert (`ExecutionLoop` liest sie bei Konstruktion; der Test setzt sie), `@until FrobozzCo HQ : get pigeon` fuer den Taubenzufall; Tasten-Eintraege `!x` = "[Hit any key to continue.]" (nach `take parchment` ZWEIMAL). Asserts: Megaboz-Text, "94 YEARS LATER", Zepter +12, Kessel +5, Portcullis, Bedbug, T-Square und Violine je +12. Ende mit `err == "line"` (alle Befehle verbraucht).
- Dump-Test: `ZORK0_CMDS=<Befehlsdatei>` `ZORK0_OUT=<Transkript>` -> `dotnet test --filter ZorkZero_Dump`.
- Stand: 408/408 gruen.

## 8. Offene Punkte (Stand 2026-12-05)
Entscheidung Nutzer: Zeilenumbruch darf bei anderer Fensterbreite/Webdarstellung abweichen, solange das Layout-Konzept des Spiels intakt bleibt. Skald-Canvas ist fest 1764x1105, der WinFrotz-Client 1776x1113 (Abgleich skaliert).
1. ERLEDIGT: Walkthrough Schritt 2+3 im Test (`GAME/ZorkZero_Commands.txt`, Seed fixiert). ERLEDIGT 12-08: Schritt 2+3 gegen WinFrotz abgeglichen (Route, Raeume, Punkte identisch, Endstand 89; Vergleich mit headless-Lauf, nicht pixelweise im Web). ERLEDIGT 12-08: Schritt 4-6 (Metronom, Schraubenzieher, Hantel) in `GAME/ZorkZero_Commands.txt` + Test `ZorkZero_Walkthrough_Prolog_bis_Schritt8`; gegen WinFrotz ab einem Skald-Spielstand nach Schritt 3 abgeglichen (WinFrotz-Zufall laesst sich nicht seeden, ein Volllauf scheiterte am Jester): 56 von 58 Befehlen identisch, Rest Zufall (welches Folterinstrument das Metronom ausloest, Taube springt weg). Dabei gefunden und behoben: Quetzal-Stks-Format (siehe CLAUDE.md 0.3). ERLEDIGT 12-08: Schritt 7 (Aktienzertifikat: Handschuh, Tresor `turn dial to 1`) und Schritt 8 (Lanze: Jester-Raetsel im Solar mit `y`, Ruestung 3x beruehren) im Test; gegen WinFrotz ab Skald-Spielstand nach Schritt 6 identisch bis auf Zufall (Drehknopfzahl, Jester-Streich nach dem Raetsel: Seed 1 = Alligator, alles faellt hin -> `@until ... : wait`, `get all but pigeon`; WinFrotz = Zeitung). ERLEDIGT 12-08: Schritt 9 (Manuskript: Bettwanze nach Schritt 8 per `yawn`, Tuerme von Bozbar als 63 Tastenzuege `!1`/`!l`) und Schritt 10 (Zorkmid-Schein: Peggleboz 19 Tastenzuege, Versteck per `@re` -> `point at hat`, Clownsnase ablegen) sowie Schritt 11 (Krone: Tuerraetsel = Logikraetsel mit zufaelligen Inschriften, fuer Seed 1 rechte Tuer; Tafel-Richtungen haengen vom Zugzaehler ab -> `@re`) und Schritt 12 (Flasche: Double Fanucci per Tasten, Menue in Fenster 1, Auswahl startet auf DRAW, UNDERTRUMP = `r d d` Enter + Kartennummer; Sieg = 3 erfolgreiche Undertrumps in Folge nach Trebled-Fromps-Ablage, ein Fehlversuch unterbricht die Serie) sowie Schritt 13 (Diplom: Raetsel `triplet`/`music`, Comicseite am Suedufer mitnehmen), 14 (Sattel; Rueckweg `s`, `w`, der Walkthrough nennt die Richtungen falsch) und 15 (Faecher: Walnuss, Luftschiff, Snarfem = Nim per Tasten; die Haufen sind nur Bilder 74+n, Start 3,2,5,6, die Hinweisblumen oben links/rechts = Bild 91+Haufen / 84+Anzahl, werden aber nicht jeden Zug neu gezeichnet -> Zuege per Nim-XOR berechnet) sowie Schritt 16 (Modell: Inquisition per `@until ugly grin`, Wachen bringen einen selbst hinaus; Bathysphaere; Platte und Traumkugel per `@re`; Orakel fuehrt bei Seed 1 direkt zum Gletscher) sowie Schritt 17-18 (Landschaft und Staffelei: das Orakelziel wechselt alle 2 Zuege reihum Mine/Crag/Glacier/Delta; 6 Wartezuege vor dem Weg Zoo -> Seil -> Taube, damit es bei der Rueckkehr auf Crag steht) sowie Schritt 19-25 (Baustelle/Soldat, Krawatte, Keule mit Hexen/Gumboz/Brogmoid, Laterne, Fernrohr mit Amulett-Orakel, Muetze, Zauberwort) im Test `ZorkZero_Walkthrough_Komplett` bis Spielende (1000/1000, "Dungeon Master"). Fallen: Orakelziel per Wartezuege (Zyklus Statue/Mine/Crag/Glacier/Delta, je 2 Zuege) bzw. ab Schritt 23 per Amulett-Augen (`@until ... open\.(?![\s\S]*blink)`, sonst springt das Ziel im selben Zug); Jester-Mittelname steht in Fenster 1 (Dump zeigt `[UPPER: ...]`), bei Seed 1 fest `urgwitz`; Taube hinter `@until You blink` (dunkle Grotte). ERLEDIGT 12-09: Schritt 9-25 gegen WinFrotz abgeglichen, je Schritt ab einem Skald-Spielstand (WinFrotz pro Segment neu gestartet, `wf-run.ps1`, Vergleich Befehl fuer Befehl): identisch 9-12 (bis Fanucci-Start), 12 nach Fanucci, 14, 17, 18, 20, 22, 24, 25; alle Abweichungen in 13, 15, 16, 19, 21, 23 beginnen bei einem Jester-Zufallsstreich nur in WinFrotz (Fledermaus, Alligator, Bettwanze, Clownsnase) oder der weghuepfenden Taube, danach laeuft das Seed-1-Skript dort ins Leere; Fanucci/Snarfem-Tastenfolgen passen nur zum Skald-Seed. Kein Skald-Fehler gefunden. Unterschiede ohne Fehler: Hilfetexte "mouse/joystick" (Headless/Terminal Interpreter 6) vs. "mouse" (Interpreter 4); Lexikon-Eintrag steht in WinFrotz im Transkript (Fenster mit Transcript-Attribut), im Headless-Test nur in Fenster 1. Werkzeugfixes `wf-run.ps1`: Zeilenumbrueche im script-Log vor `@re`/`@if`/`@until` zu Leerzeichen, Befehlsdatei mit nur einem Befehl.
2. ERLEDIGT: Fenster-0-Scrollen ueber 25+ Zuege (Text, Raumbilder, Statuszeile) korrekt; Eingabe wird vom Spiel bei 60 Zeichen abgeschnitten, kein Umbruch bei Canvas-Breite. `[MORE]` geprueft 12-08 (ZorkZero-Start, Eingabe `l.l.l...` 25x): MORE erscheint nach Fensterzeilen-1 Umbruechen (H 858 / 26 = 33 Zeilen -> 32), an der aktuellen Textposition (neben dem Raum-Icon am linken Rand, wie WinFrotz `os_more_prompt`), Taste entfernt es, Rest der Ausgabe identisch zu WinFrotz (Tod nach 3 Zuegen). Gegenprobe WinFrotz (Fenster verkleinert, sonst passt alles ohne MORE): gleiche Regel (Frotz `screen_new_line`: `above + below - 1`). Dass in Skald beim MORE oben schon Text fehlt, kommt von ZorkZeros eigenem `scroll_window` + `set_cursor` vor jedem Raum-Icon (zaehlt auch in Frotz nicht als Zeile); bei 20-px-Schrift faellt MORE zufaellig direkt hinter so einen Icon-Scroll. Unterschied nur kosmetisch: Skald `[MORE]`, WinFrotz `[More]`/`[Weiter]`. Der Web-Trace (`SKALD_WEBGFX_TRACE`) enthaelt dafuer jetzt `NL win= CurY=` und `Scroll win= dy=`.
3. ERLEDIGT (Arthur): Titelbild, Restore-Abfrage, Intro-Bilder, Spielstartbild und Statuszeile (durchgehender Balken, Fix 12-03) stimmen mit WinFrotz ueberein; leere Eingabe ("I beg your pardon?") behoben 12-05 (`erase_window -3`), der Meldungsbalken unten ist Spielverhalten (kein direkter WinFrotz-Abgleich). Shogun im Web (12-05/12-06): weisser Block und Seitenornamente behoben (e333dbb, 76cc575); Walkthrough Szene 1-4 gegen WinFrotz verglichen (Text, Score/Moves, Bilder, Ornamentfarben je Szene identisch, s. Abschnitt 10). **OFFEN:** Shogun Szene 5-18 im Web (Szene 4 mit WAIT-Variante, wegen Zufall besser aus Savegame je Szene); Journey im Web (Interpreter-Nr. 4) noch gar nicht geprueft (Terminal-Sonderbehandlung: BlackWhiteTheme, Fenster-7-Replay, Journey-Rahmen).
4. ~4 px Linksrand bei WinFrotz (Registry `Left Margin = 4`, Frotz setzt `wp[0].left = option_left_margin` beim Restart) nicht uebernommen (auch bei Arthur sichtbar).
5. Text-Rendering: Baseline `y+13` und Zeichen-Advance sind geschaetzt; Feinabgleich der Glyph-Position mit WinFrotz fehlt (Zeilenhoehe 17 px vs. ~16,5 px nach Skalierung). Kein Fett-/Kursiv-Vergleich ausser "Banquet Hall" (fett).
6. Eingabe-Cursor: duenner Strich statt WinFrotz-Block (bei Arthur fehlt er im Screenshot ganz).
7. `TRANSPARENT_FLAG` wird immer angenommen (nicht aus dem Header gelesen).
8. Debug-Endpunkte nur mit Env-Variable aktiv; vor Release pruefen, dass sie ohne Env nicht existieren (so implementiert).

## 9. Erkenntnisse 2026-12-02
- **Margin-Reset (behoben, Commit 1e37c50):** Das Spiel druckt Ueberschrift + Newline noch mit linkem Rand 126 (Seitenfluss neben Raumbild) und setzt die Raender erst danach auf 0 (Scullery). Skald liess den Cursor am alten Zeilenanfang; jetzt folgt der Cursor in `ApplyWindowLayout` dem neuen Rand, wenn er genau am Zeilenanfang steht (`w.CurX == oldLM`). WinFrotz: Zeile 1 buendig links.
- **Debug-Workflow Web (Env `SKALD_WEBGFX_DEBUG=<Ordner>` + `SKALD_WEBGFX_TRACE=<Datei>`):** Server `src\Skald.Terminal\bin\Debug\net10.0\win-x64\Skald.exe --web --port 5050` und Edge `--user-data-dir=<Ordner>\edge --window-size=1812,1208 http://localhost:5050/play?game=<Name>&shot=1` (Shot je Zug `shot-N.png`); Eingabe per `POST /gfx-cmd` (Body = Zeile, auch ` ` fuer "Taste"). Der Trace enthaelt `Layout`, `SetCursor`, `DrawPicture` und `T x= y= win= len= st= fg= bg= LM= CurX= [Text]` (Textruns). Eigene PIDs in `*.pid` merken und gezielt beenden. `ClaudeTools/webshots/` ist in `.gitignore`.
- **Tool-Falle:** PowerShell-MCP bricht nach ~28 s ab und beendet dabei gestartete Prozesse; Befehlsketten auf max. ~5 pro Aufruf (je ~1,7 s Wartezeit) aufteilen, Server/Edge in einem eigenen Aufruf starten.
- **WinFrotz per SendKeys:** Der erste Befehl nach dem Start geht oft verloren (Fokus); danach `AppActivate` + 1 s warten, nach jedem Befehl Statuszeile/Moves pruefen, sonst ist der Abgleich verschoben (z. B. `s` aus der Banquet Hall = Courtyard = Tod).

- **Arthur-Statuszeile (behoben 2026-12-03):** Ursache war nicht set_font, sondern die Stream-3-Breite (V6, Header 0x30): ExecutionLoop zaehlte feste Zellbreite (7 px) je Zeichen, WinFrotz misst proportional (Space ~4 px). Arthur teilt die Fensterbreite durch die gemessene Leerzeichenbreite, daher 230 statt 402 Spaces und eine Luecke im Balken. Neu: `IGraphicIO.TextPixelWidth` (Default Zellbreite, `WebGraphicIO` nutzt `Adv`), Stream 3 nutzt es. Zusaetzlich: Op-Trace im Web (`SKALD_TRACE_OPS=1` + `SKALD_WEBGFX_TRACE` -> Zeilen `OP ...` in der Trace-Datei).

## 10. Erkenntnisse 2026-12-05
- **`erase_window -3` (behoben, d9bfc5a):** Bei V6 heisst -3 "aktuelles Fenster" (Frotz `winarg0`). Skald behandelte jeden negativen Wert wie -1 und loeschte den ganzen Canvas (Arthur, leere Eingabe). Fix in `ExecutionLoop.Op_EraseWindow`; kein eigener Unit-Test (keine passende V6-Fenster-Harness), nur per Browser-Lauf abgedeckt.
- **Web-Client Char-Modus (behoben, c13813f):** Der versteckte `mobile-inp` hat Fokus und sein keydown-Handler sendete bei Enter `inputBuf` (leer) auch im Char-Modus; jetzt `if (charMode) return;`. Enter im Char-Modus = `'\n'` (CharToZscii: `'\r'` hat kein Mapping), Pfeiltasten als ZSCII 129-132 (vorher Escape-Sequenzen). Folge: Shogun-Menue vorher nicht bedienbar.
- **Playwright statt Edge/SendKeys fuer Skald-Web:** `ClaudeTools\pw-web.js` (nutzt `@playwright/cli\node_modules\playwright`). Aufruf `node pw-web.js <game> <outdir> "cmd;;cmd" [port] [waitMs]`; Tokens: Text = `/gfx-cmd`-Eingabe, `<e>` = leere Zeile, `<k:Enter>`/`<k:ArrowDown>` = echte Taste, `<c:x,y>` = Mausklick (Viewport 1812x1208), `<state>` = `inputEnabled/charMode/gfxReq`. Screenshot je Schritt `s0..sN.png` im Ausgabeordner. Lange Laeufe per `Start-Process node ... -RedirectStandardOutput` starten und pollen (Tool-Limit ~28 s); Server nur mit der eigenen PID beenden.
- **Arthur-Eingabe:** erst eine Taste fuer das Titelbild, dann Restore-Prompt (`n`), dann Intro-Seiten (mehrere Tasten), erst danach Zeileneingabe.

## 10. Shogun-Web-Abgleich 2026-12-06 (Szene 1-4)
- Aufbau: Skald-Server mit Env `SKALD_WEBGFX_DEBUG=<Ordner>` (sonst liefert `/gfx-cmd` 404, alle Schritt-Shots identisch), Port 5051; `ClaudeTools\pw-web.js Shogun <out> <Befehle> 5051 1500`; WinFrotz parallel per PostMessage WM_CHAR (`sg-lib.ps1`-Muster, Enter = Zeichen 13), Screenshot je Schritt, Schritt N in beiden Laeufen gleich.
- Befehlsliste aus `GAME\Shogun_Walkthrough.txt` bauen: einzelne `Z` NICHT verwerfen (Regex `[A-Z][A-Z ,'']*?`), nach jedem `TOTAL POINTS` ein `<k:Enter>` (Szenenende wartet auf Taste, Menue CONTINUE/RESTORE), vor dem ersten `HIT THE JAPANESE` ein zusaetzliches `Z` (ein `Z` wird als Taste verbraucht, sonst Tod in Szene 2 mit `[I beg your pardon?]`).
- Ergebnis: Szene 1-4 stimmen ueberein (Statuszeile, Text, Bilder, Ornamente: Szene 1 rot/beige, Anjiro gruen); Tod in Szene 4 in beiden identisch (Zufall Strohhalm). Szene 5 ff. offen. Skald-Dialog `Spielstand auswaehlen` nach Tod = Enter auf RESTORE, kein Fehler.

## 11. Journey im Web 2026-12-08 (erster Abgleich)
- Start: `pw-web.js Journey <out> "<k:n>;;<k:Enter>;;<k:Enter>;;<k:Enter>;;<k:Enter>;;<k:Enter>"` fuehrt bis Lavos (Startmenue); WinFrotz gleiche Tasten per PostMessage (`n`, 5x 13).
- **Behoben: Text in Fenster 0 wurde am rechten Rand abgeschnitten statt umgebrochen.** Ursache: `WindowManager` hatte eine falsche Bitbelegung fuer `window_style` (Bit 0 = Scrolling, Bit 1 = "forced newline"). Standard 8.8.3.2 bzw. Frotz `update_attributes`: Bit 0 = Wrapping, 1 = Scrolling, 2 = Transcript, 3 = Buffering. Journey ruft `window_style 0 15` auf, das schaltete bei Skald das Wrapping ab. Ausserdem neu: Standardwerte wie Frotz (Fenster 0 = 15, sonst 8), `op 2` loescht die Bits (`attr & ~flags`, vorher `attr & flags`), Fenster `-3` = aktuelles Fenster. Nur der Web-Client wertet `Wrapping` aus, das Terminal nur das Scrolling-Bit (MORE). Gegenprobe: Arthur (setzt `window_style 2 1 2` = Wrapping in Fenster 2 aus), ZorkZero und Shogun im Web unveraendert.
- Behoben: Leerzeichen am Umbruch landete am neuen Zeilenanfang (` tavern`); `Put` verwirft es jetzt wie Frotz `screen_word`.
- **Behoben: Journey-Rahmen im Web (V6 Font 3).** WinFrotz zeichnet Font 3 als 8x8-Bitmap (`res/GfxFont.bmp`, Zeichen 32..127) per StretchBlt auf eine Fixed-Zelle (`FrotzWnd::WriteGfxSymbol`); gemessen bei 7x17: senkrecht 1 px, waagerecht 2 px, Menue-Balken 4 px. Skald-Web genauso: `IGraphicIO.SetGraphicsFont(bool)` (Default false = Unicode-Box-Mapping wie bisher, Terminal unveraendert); `WebGraphicIO` gibt true zurueck, bekommt die rohen Codes und markiert Textlaeufe mit Style-Bit 16 (Vorschub = Zellbreite); der Client (`gfxGlyph`, Tabelle `GFX_GLYPHS`) skaliert die Bitmap nearest auf die Zelle (beim Verkleinern bleiben Vordergrundpixel erhalten, wie BLACKONWHITE). Bei 20 px Schrift (Zelle 11x26): senkrecht 1 px, waagerecht 3 px, Balken 7 px; Linien lueckenlos, Abstand zwischen Linie und Text wie WinFrotz.
- **Behoben: Menuetext proportional statt Consolas.** `set_font 4` setzte nur einmal `TextStyle.Fixed`, das naechste `set_text_style` (Bold fuer den Menuecursor) loeschte es. Jetzt wie Frotz: Font pro Fenster (`ExecutionLoop._font`), `ApplyTextStyle` ODER-t Fixed bei Font 4 und setzt Font 3 auch beim Fensterwechsel; `set_font 1` setzt den Stil nicht mehr auf Roman zurueck.
- Menue-Bedienung im Web geprueft (Leertaste -> Cast, Pfeil runter -> Drop): Hervorhebung fett wie WinFrotz (keine Invertierung; die Invertierung gibt es nur im Terminal, `BoldIsBright`).
