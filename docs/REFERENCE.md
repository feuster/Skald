# Skald Referenz (aus CLAUDE.md ausgelagert)

> Detailreferenz: Kern-Typen, Plugins, Web, i18n, Sound, Themes, Spec, Testsuites, Dateiliste. Bei Bedarf lesen.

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
  "sound": { "enabled": true, "volume": 255 },   // volume 0-255 skaliert Sound-Effekte (NAudio/afplay/Browser), nicht den System-Piepton; aplay (Linux) ignoriert ihn
  "graphics": { "mode": "auto", "sixelColorLevels": 6, "scaler": "off", "frameOverlay": true }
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
    Bild-Scaler (Bibliothek SharpScaler, `Skald.Sound.PictureScaler`; Lizenz siehe `THIRD-PARTY-NOTICES.md`): `graphics.scaler` = `off` (Default) / `scale2x` / `mmpx` / `scalefx` / `depixel` / `hqx` / `xbrz`, CLI `--scaler <id>`, Settings-Menü "Bild-Scaler" (Unterliste mit allen Scalern). Ein Pass mit dem größten ganzzahligen Faktor <= Zielverhältnis (Familie ohne so kleinen Faktor, z. B. ScaleFX: kleinster Faktor bis zum nächsten Integer; Depixel max. 4x; unter Verhältnis 1,5 kein Pass), Rest per Resize. Greift im Terminal in `RenderSixel` vor dem Stretch und im Web (nur V6-Canvas) serverseitig in `WebGraphicIO.EmitPicture` (Cache je Bild+Zielgröße); Web-Einstellung "Picture scaler" im Settings-Dialog (localStorage `sk_scaler`, wird mit `load` gesendet und per Command `scaler` live gewechselt; wirkt nur auf danach gezeichnete Bilder). Alte Config-Keys `scale2x`/`xbrz` werden beim Laden nach `scaler` migriert. Pakete liegen in `libs/nuget/` (`nuget.config`), da SharpScaler nicht auf nuget.org ist.
   Frame-Overlay (nur Journey, Sixel): `graphics.frameOverlay` (Default true) zeichnet Rahmenlinien (1 px), Spaltenbalken (3 px) und die Menue-Auswahl (invertiert) als Sixel-Overlay statt Textglyphen; `false` oder Env `SKALD_FRAME_BG=0` = alter Glyph-Stand; Code `FrameOverlay.cs`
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
// Windows: AiffToWav + NAudio WaveFileReader (LoopStream fuer Wiederholungen) + WaveOutEvent; Lautstaerke logarithmisch wie Windows Frotz (-10 dB je Halbierung, Amplitude = x^(log2(10)/2)): Spiel 1-8 (x = v/8) mal config sound.volume (x = m/255), SoundVolume.Of(v, master)
// Linux:   aplay via Process.Start() — aplay kann kein AIFF, daher vorher BlorbResourceMap.AiffToWav (WAV-Tempdatei)
// macOS:   afplay -v {volume} "{path}" via Process.Start()
// Web:     WebSoundPlayer (Skald.Web) statt Factory: Nachricht "sound" (SoundMessage: number, src = WAV-Data-URL nur beim
//          ersten Abspielen je Nummer, volume 0..1 inkl. sound.volume/255 -> audio.volume, repeats, stop) -> Browser spielt per HTML5 Audio, Wiederholungen per 'ended'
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
| GET | `/play` | Eingebetteter Browser-Client (`ClientHtml.Page`, HTML/CSS/JS in einer Datei) |
| GET | `/about` | JSON `{name, version, standard, description}` (Version aus `Skald.Terminal`, lokalisiert) |
| GET | `/strings?lang=xx` | JSON: alle UI-Strings (`StringsResponse`), optional Sprache per Query |
| GET | `/games` | JSON-Array der Spiel-Ids: Pfad unter `GAME` ohne Endung, `/` als Trenner, auch Unterordner (`GameLibrary.FindGameIds`; `.mag`, `.z1`–`.z8`) |
| GET | `/cover?game=<id>` | Titelbild `<id>.png` neben der Story-Datei (nur PNG), 404 ohne Bild oder bei Pfad ausserhalb `GAME` |
| GET | `/gameinfo?game=<id>` | JSON `{title, details}`: Magnetic aus der Header-Tabelle, Z-Machine Titel aus `InfocomTitles` (Release/Serial) bzw. Dateiname; 404 bei unbekannter Id |
| GET | `/saves` | JSON-Array aller Spielstaende (`.qzl` und Magnetic-`.msav`): `{game, slot, file, saved}`, neueste zuerst |
| GET | `/saves/{gameId}` | JSON-Array der Slot-Namen eines Spiels (`.qzl` und `.msav`); Id darf Unterordner enthalten (`MagneticScrolls/pawnall/pawn`), massgeblich ist der Dateiname |
| GET | `/banner.png`, `/favicon.png`, `/icon.png` | Eingebettete Bilder (`WebAssets`); `/icon.png` = Ersatzbild der Karussell-Karten ohne Titelbild |
| GET | `/ws` | WebSocket-Upgrade für die Spielsitzung (Nachrichten siehe unten) |
| POST | `/gfx-shot?name=<n>` | Nur mit `SKALD_WEBGFX_DEBUG=<ordner>`: Canvas-Screenshot (PNG im Body) nach `<ordner>\<n>.png` |
| POST | `/gfx-cmd` | Nur mit `SKALD_WEBGFX_DEBUG`: Body = Eingabezeile, wird der laufenden Sitzung zugeführt (Playwright `pw-web.js`) |

**WebSocket-Nachrichten** (`WsMessages.cs`, JSON mit `type`):
- Client → Server: `command` (`action` = `load` mit `argument`=Id, `scaler`, `fontPx` | `restart` | `scaler` | `inject` | `quit`), `input` (`value`), `dialog-response` (`path`), `gfx-metrics` (Glyphenbreiten fuer V6).
- Server → Client: `game-output`, `status-line` (`left`, `right`), `input-request` (`mode` line/char), `dialog-request` (Save/Restore), `theme-update`, `gfx-init` und `gfx` (V6-Canvas-Operationen), `picture` (`src` = Data-URL, Magnetic-Bilder), `error`, `game-ended`.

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
