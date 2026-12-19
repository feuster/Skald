# Plan: Glulx-/Glk-Unterstützung für Skald (Skald.Glulx)

Ausgangslage: Z-Machine, Magnetic, TADS 3, Level 9 laufen. Glulx fehlt komplett. Blorb liest Pict/Snd/Reso/APal/Rect und ZCOD.
Testspiele liegen in `GAME\Inform7`: BlueLacuna, CounterfeitMonkey-11, Superluminal_Vagrant_Twin (alle `.gblorb`).

## Quellen
- Glulx-Spec 3.1.3: `docs\specs\Glulx-Spec.md` (im Repo, nur Referenz)
- Glk-Spec und Blorb-Spec aus `iftechfoundation/ifarchive-if-specs`: vor Phase 2 als Kopie nach `docs\` legen
- Clean-Room wie bei TADS: Referenzquellen (Glulxe, Glk) nur lesen, nie kopieren; eigene Lizenz MIT

## Phase 1: Blorb und Erkennung (klein) - erledigt 2026-12-18
- `.ulx` und `.gblorb` in `GameLibrary.StoryExtensions`; GLUL-Chunk lesen, analog `ExtractStory`
- Blorb-Chunks ergänzen: `IFmd` (Titel/Autor), `Fspc` (Titelbild), `Loop`, `Plte`
- Test mit synthetischem Blorb (wie `BlorbResourceMapTests`)

## Phase 2: Glulx-VM (Kern, größter Brocken) — ERLEDIGT 2026-12-18 (nicht committet)

Stand: `src/Skald.Glulx` (`GlulxVm*.cs`, `IGlkHost`), Tests `GlulxVmTests` (30, synthetische Images per `GlulxImg`-Assembler in `GlulxTestSupport.cs`) und `GlulxRealGameTests` (3 echte Spiele aus `GAME\Inform7` laufen bis zur ersten Eingabe gegen einen Aufzeichnungs-Stub; ohne GAME uebersprungen). Fehler tragen pc/Opcode/letzte PCs im Text.

Glulxercise-Referenztest: erledigt in Phase 3 (`GlulxRealGameTests.Glulxercise_AllTestsPass`). Glk-Struktur-Argumente (`-1` = auf den Stack) muss der Host in Phase 3 selbst behandeln (z.B. `stream_close`).
- Neues Projekt `src/Skald.Glulx`: Speicherkarte (ROM/RAM/EXTSTART/ENDMEM), Header, `setmemsize`
- Stack mit Call-Frames und Call-Stubs, 32-Bit-Opcodes, Operandenmodi
- Strings: unkodiert, Unicode, komprimiert (Dekodiertabelle), Filter-IO
- Funktionen: Stack- und Local-Argumente, `call`/`tailcall`/`callf*`, Fortsetzungen
- Float und Double, Zufallszahlen (`SKALD_RANDOM_SEED` wie bei TADS), die Suchopcodes
- Heap (`malloc`/`mfree`), `gestalt`, `glk`-Opcode als Hook zur Glk-Schicht
- `save`/`restore`/`undo`/`restart`/`verify`: Quetzal-Variante für Glulx (Spec 1.8)
- Tests: synthetische Images per Builder (wie `T3ImageTests`)

## Phase 3: Glk-Schicht auf IZMachineIO -- ERLEDIGT (Kern) 2026-12-18 (nicht committet)

Stand: `Skald.Glulx/GlkHost*.cs` (`GlkHost : IGlkHost`, Objekte in `GlkObjects.cs`): Glk 0.7.6 ohne Grafik/Sound/Hyperlinks/Maus (gestalt meldet 0, `window_open` fuer Grafikfenster liefert 0). Erstes Textpuffer-Fenster = unteres Fenster des Hosts, Gitterfenster = oberes Fenster (`SplitWindow` + `DrawScreenRows`, Reihen aus dem Fenster-Baum), weitere Pufferfenster verwerfen ihre Ausgabe. Zeilen-/Zeicheneingabe (+Unicode, Sondertasten), Zeitgeber (bei Zeileneingabe nicht unterbrechend), Memory-/Datei-Streams (Dateien nur unter `fileDir`, Namen bereinigt; Speicherstand ueber Stream), Filerefs, Stile + Stylehints, Unicode-Gross-/Kleinschreibung (volle Abbildung, ss), Datum/Zeit, `-1`-Referenzen (Strukturen auf den Stack, letztes Feld oben). Tests: `GlkTests` (19), `GlulxRealGameTests` (drei Inform-7-Spiele laufen bis zur Eingabe und nehmen Befehle an; **Glulxercise: alle 62 Tests bestanden**, dabei VM-Fehler gefunden und behoben: NaN-Vorzeichen bei ftonum/dtonum, pow-Sonderfaelle, streamnum mit Moduswechsel im Filter, protect + shrink bei undo). Offen fuer spaeter: Grafikfenster/`image_draw` und Sound-Kanaele (Blorb), Hyperlinks, Zeitgeber waehrend Zeileneingabe, mehrere Pufferfenster, Layout mit Gitterfenster unten/seitlich (wird als oberer Block gezeichnet).
- Zuerst: Streams, Textpuffer-Fenster, Zeilen- und Zeicheneingabe, Stile, Statuszeile (Gitterfenster)
- Danach: Fenster-Baum (Split, Größen), Dateien (`SAVE\`), Zeitgeber, Unicode, Hyperlinks
- Grafik und Sound über Blorb (`glk_image_draw`, `glk_schannel_*`): Terminal Sixel/LayeredSoundPlayer, Web wie TADS
- Dispatch-Tabelle (Selektoren) und Glk-Objekt-IDs (Fenster, Stream, Fileref)

## Phase 4: Adapter und Oberflächen -- ERLEDIGT 2026-12-18 (nicht committet)
`GlulxMachine` (Adapter wie `TadsMachine`: Boot/Step, Slot-Dialoge `OnSavePrompt`/`OnRestorePrompt`, Spielstände `SAVE\<spiel>_<slot>.glksav` über `GlkHost.SaveSlotPath`), Terminal `PlayGlulxAsync`, Web `CreateMachine`, Restart-Knopf tippt `restart` (wie TADS), Titelbild aus `Fspc` (`BlorbResourceMap.ReadCover`; Web `/cover`, Terminal-Titelbild), `/saves` listet `.glksav`, `Error.GlulxNotSupported` entfernt. Tests `GlulxMachineTests`. Live im Web geprüft (Superluminal: Statuszeile, look, Speichern-Dialog, Cover 200 image/jpeg); Terminal nicht live geprüft.

### Ursprünglicher Plan Phase 4
- `GlulxMachine` als Adapter (wie `TadsMachine`); Terminal und Web verdrahten; Titelbild `Fspc`
- Spielstände unter `SAVE\<spiel>_<slot>.glksav`, Web-Slotdialog wie bei TADS

## Phase 5: Abnahme -- ERLEDIGT 2026-12-18 (nicht committet; Gargoyle-Abgleich stichprobenartig)
`GlulxWalkthroughTests` (Seed 1) spielt `Walkthroughs/{Superluminal,CounterfeitMonkey,BlueLacuna}_Commands.txt` (je ca. 10-20 Befehle, Pruefung auf Kernsaetze, kein VM-Fehler); README (Abschnitt Glulx), CHANGELOG, GAMES.md ergaenzt. **Gargoyle-Abgleich (2026-12-18, `ClaudeTools\Gargoyle\gargoyle.exe`, Eingabe per `WScript.Shell` AppActivate + SendKeys mit 80 ms je Zeichen, sonst gehen Zeichen verloren; Fenstertitel = Spieltitel + Autor):** Superluminal (Intro, `land`, `talk to woman`, `status`) und Counterfeit Monkey (`tutorial off`, `look`, `n`: Sigil Street) stimmen in Text und Statuszeile (Credits/Fuel bzw. Raum/Goals/Score) mit Skald ueberein. Unterschiede: Gargoyle zeigt bei Counterfeit Monkey ein Grafikfenster (Stadtkarte) und beim Start einen Dialog mit Titelbild + `IFmd`-Beschreibung, Blaettern per "more"; Skald hat weder Grafikfenster noch Beschreibungsdialog. Blue Lacuna nicht verglichen. **Nicht gemacht:** Raum-fuer-Raum-Vergleich, vollstaendige Durchspiele. Lehre: MockIO mit `EndWhenInputEmpty` beendet erst, wenn auch die Tastenschlange leer ist; ueberzaehlige Tasten lassen das Spiel mit leeren Zeilen endlos weiterlaufen (Counterfeit Monkey: Regex-Tabelle), kein VM-Fehler. VM-Tempo: ca. 5 Mio. Anweisungen/s Debug, ca. 27 Mio./s Release.

### TODO aus dem Gargoyle-Abgleich (Unterschiede zu Gargoyle)
- erledigt 2026-12-18: Grafikfenster (Glk `winType_Graphics`, `image_draw*`, `fill_rect`, `erase_rect`, `set_background_color`, Blorb-Pict, gestalt Graphics/DrawImage): `GlkGraphics.cs` (RGBA-Canvas je Fenster, virtuelle Zelle 10x20 px, bilinear skaliert, Alpha), `GlulxMachine` wandelt Canvas zu PNG und ruft `OnPicture` (Terminal Sixel, Web `PictureMessage`); das Bild kommt vor der Prompt-Zeile. Counterfeit Monkey zeigt seine Stadtkarte (Web und Terminal live geprueft; Tests `Graphics_*`, `GraphicsWindow_*`, `CounterfeitMonkey_DrawsItsMapInAGraphicsWindow`). Offen: Bild in Textpuffern fliesst nicht um (`window_flow_break` no-op), Mausereignisse
- erledigt 2026-12-18: Titel, Autor, Headline aus `IFmd` unter dem Titelbild (Terminal) und in `/gameinfo` (Web); kein eigener Dialog wie Gargoyle
- erledigt 2026-12-18: Textfarben (Glk-Stilhinweise TextColor 7/BackColor 8, `GlkHost.Colours`): Blue Lacuna zeigt "Blue Lacuna" und die Farbtest-Woerter wie Gargoyle blau (User1/User2), Statuszeile revers; Web geprueft (Test `StyleHints_TextAndBackColour_ReachTheHost`)
- erledigt 2026-12-18: Zeitgeber waehrend Zeileneingabe (der Host-Read laeuft bis zum naechsten Ereignis; Kurzfassung: bereits getippter Text geht beim Zeitgeber verloren), Test `Timer_DuringLineInput_*`
- erledigt 2026-12-18: weitere Textpuffer-Fenster (als scrollender Klartext-Block im oberen Bereich neben den Gitterfenstern), Test `SecondTextBufferWindow_*`
- erledigt 2026-12-18 (nicht an einem echten Spiel geprueft, keines der lokalen nutzt es): Sound (Glk-Kanaele, Blorb-`Snd`, `GlkSound.cs`, `GlulxMachine.OnSound`; Terminal `LayeredSoundPlayer`, Web `SoundMessage` je Kanal, Benachrichtigung nach der letzten Wiederholung aus der Laenge `LayeredSoundPlayer.Length`; Lautstaerke wirkt ab dem naechsten Ton, Pause haelt neue Toene an, MOD/Song-Formate nur, soweit der Player sie kennt; Test `SoundChannels_*`) und Hyperlinks (nur im Web klickbar: `IZMachineIO.LinksClickable`, `PrintLink` mit `glk-link:<wert>`, Klick = Hyperlink-Ereignis waehrend die Zeileneingabe bleibt, Test `Hyperlinks_*`; im Terminal meldet gestalt 0)
- erledigt 2026-12-19: Gitterfenster unten/seitlich (`SetTextMargins`: Platz neben/unter dem Haupttext, Gitter an ihrer echten Stelle; ohne Rand-Unterstuetzung des Hosts wie bisher oben gestapelt; Terminal und Web; Text vor einer spaeteren Randaenderung wird im Terminal neu geschrieben: `GlkHost` fuehrt ein Protokoll des Haupttexts (`mainLog`, ca. eine Bildschirmhoehe) und schreibt es nach `EraseWindow(0)` neu, wenn sich die Raender aendern und der Host `MarginsKeepWrittenText` meldet; Test `MarginsChangingLater_*`), Bild-Ausrichtung + `window_flow_break` (Web: Margin-Bilder schweben per CSS `float`, Flow Break = `clear`; Terminal: Sixel am Rand, der Text umbricht daneben so viele Zeilen wie das Bild hoch ist (`TerminalIO.PrintFlowPicture`/`FlowBreak`, Bild hoechstens ein Drittel Breite/Hoehe), live mit `imagetest` geprueft; ohne Sixel als Block vor der Zeile), Mausereignisse (nur Web: Textgitter im oberen Block: Klick -> `glk-mouse:zeile:spalte`; Grafikfenster (seit 2026-12-19): Klick auf das Canvas-Bild -> `glk-mouse:gfx:fenster:x:y` in Pixeln, Bild traegt `data-win` (`PictureMessage.Win`); auch waehrend einer Zeichen-Eingabe (Sentinel `\uFFFE` + `IZMachineIO.TakeClick`); Gitter in den Randfeldern (Panels): Klick -> Bildschirmzelle aus `PanelGrid.Row/Col`; Terminal (seit 2026-12-19): xterm-SGR-Maus (`ESC[?1000h ESC[?1006h`, unter Windows zusaetzlich `ENABLE_VIRTUAL_TERMINAL_INPUT`, solange ein Fenster Klicks anfordert), `ReadKeyCancellable` zerlegt `ESC [ < b;col;row M` (und die dann als VT kommenden Pfeiltasten), Linksklick = `glk-mouse:zeile:spalte`, live in Windows Terminal mit echtem Klick geprueft (Gitter oben); nicht mit Automation-Port; Grafikfenster im Terminal nicht (Bild ist ein Sixel ohne Pixelbezug); Glk-Seite per Unit-Test, Client-Klick (Gitter + Grafik) im Browser mit simuliertem Mausmodus geprueft, kein lokales Spiel fordert die Maus an; Tests `GridWindowBelowAndBeside*`, `MouseInput_*`, `MarginImages_*`)
- erledigt 2026-12-19: Blaettern gegen Gargoyle (Blue Lacuna; `[MORE]` im Terminal, `-- more --` in Gargoyle): beide halten an, wenn die Ausgabe das Fenster fuellt (Prolog-Ende, Kapitel-Titel), jede Taste blaettert; nur Aussehen der Marke und Fensterhoehe unterscheiden sich. Blue Lacuna Prolog bis Loft verglichen (Terminal 100x28, Gargoyle 1000x1050 px; `man`, `woman`, `art`, `z`, `look`, `x me`, `i`, `get up`): Text, Statuszeile "The Tumble, Night - Chapter one", blaue Stichwoerter, gruene Ausgaenge (`doorway`, `Exits`) und kursive Tutorial-Zeilen identisch. Einziger sichtbarer Unterschied: Gargoyle zeigt zwischen `>` und der Eingabe einen Abstand (das Spiel druckt nur `>`), Skald nicht
- offen: weitere Spiele/Raeume nicht Raum fuer Raum verglichen, keine vollen Durchspiele
- erledigt 2026-12-18: Blue-Lacuna-Menue (Start, `C`): nach dem Neuzeichnen brach die erste Zeile bei 43 Zeichen um (Terminal: `EraseWindow(0)` setzte die Wrap-Spalte `_column` nicht zurueck; Test `EraseWindow0_ResetsTheColumn_*`). Dass die Pfeilmarke auf den Leerzeilen zwischen den Eintraegen stehen kann, ist die Logik des Spiels: Gargoyle zeigt es genauso (N, N -> Marke auf der Leerzeile), Skald aendert das nicht

### Ursprünglicher Plan Phase 5
- Alle drei Inform-7-Spiele mit langen Befehlsfolgen headless (`Walkthroughs\*_Commands.txt`)
- Vergleich mit einem Referenzinterpreter (Gargoyle/Glulxe) Raum für Raum; README, CHANGELOG, `docs\GAMES.md` ergänzen

## Unit-Test-Spiele von eblong.com (2026-12-18)

Plotkins Glulx-Testspiele (https://www.eblong.com/zarf/glulx/, `GAME\Glulx\UnitTests` und `GAME\Glulx`, auf Benutzerwunsch trotz `.gitignore` per `git add -f` im Repo) pruefen sich selbst und laufen als Test `UnitTestGame_ChecksItself`: `unicasetest` (Gross-/Kleinschreibung nach SpecialCasing, Titelschreibung, Zerlegung/Normalisierung), `resstreamtest` + `startsavetest` (Ressourcen-Streams, Autorestore aus einer Blorb-Ressource), `externalfile` + `extbinaryfile` (Dateien), `discardundotest`, `windowtest` (Fensterbaum). Dabei behoben: Unicode-Spezialfaelle (ss, Ligaturen, griechische Iota-Formen, Digraphen, Ergebnislaenge auch bei zu kleinem Puffer), `buffer_canon_decompose/normalize` (.NET `Normalize`; Rueckfall Identitaet, wenn die Plattform keine Tabellen hat), Ressourcen-Streams (`glk_stream_open_resource(_uni)`, Gestalt 16/22; ein FORM-Chunk wird samt Kopf gelesen), Absturz bei `glk_window_get_stream` auf ein Paarfenster. Fuer die offenen TODOs noch nicht ausgewertet (vorhanden, lokal): `windowtest` (Fenster unten/seitlich: `open right buffer 20` meldet fuer das Hauptfenster "80 by 1"), `imagetest` (Bilder im Textpuffer mit Ausrichtung/Umfluss), `inputeventtest` (Maus/Zeichen/Zeitgeber), `graphwintest`, `datetimetest`, `inputfeaturetest` (Zeilen-Terminatoren), `unicodetest`, `memstreamtest`.

## Unit-Tests (je Phase, Pflicht vor Abschluss der Phase)
- Phase 1: `BlorbResourceMapTests` für GLUL/IFmd/Fspc/Loop (synthetische Blorbs), `GameLibraryTests` für `.ulx`/`.gblorb`
- Phase 2: `GlulxVmTests` mit Image-Builder: jeder Opcode-Block (Mathe, Sprünge, Stack, Arrays, Float/Double, Suche, Heap), Operandenmodi, Call-Stubs, Strings (alle drei Arten, Filter-IO), Fehlerfälle (ungültiger Opcode, Speicher außerhalb), `save`/`restore`/`undo` Rundlauf, feste Zufallszahlen
- Phase 3: `GlkTests` mit MockIO: Fenster-Baum, Streams, Zeilen-/Zeicheneingabe, Stile, Dateien in `SAVE\`, Unicode, Zeitgeber
- Phase 4: Adapter-Tests (`GlulxMachine_*`, Web-Slotdialog, Titelbild, Neustart), kein Absturz bei Spielende
- Phase 5: `GlulxWalkthroughTests` (Seed fest, Befehlsdateien in `Walkthroughs\`), ohne `GAME` still übersprungen
- Gesamtlauf `dotnet test` muss ohne Warnung und Fremdausgabe grün sein; Tests mit Spieldateien mit Timeout (wie TADS)

## Risiken
- Glk-Fenster-Layout im Terminal (Statuszeile, geteilte Fenster) ist aufwendiger als bei der Z-Machine
- Performance der VM (Blue Lacuna ist groß): Interpreterschleife früh messen
- Lizenz: Referenzquellen nur als Lesematerial verwenden

- Stilhinweise (`glk_stylehint_set`) gelten nur fuer Fenster, die DANACH geoeffnet werden (Glk-Spec, Gargoyle ebenso): `GlkWindow.Hints` ist eine Kopie beim Oeffnen. Counterfeit Monkey setzt Normal = schwarz auf weiss erst nach dem ersten Textfenster; Skald malte daher weisse Textstreifen auf schwarzem Grund, Gargoyle ignoriert es (Fenster- und Textfarbe aus dem Theme). Skald-Terminal bleibt beim eigenen Theme (schwarz/grau 170), Gargoyle-Dark ist #31363b/#e7e8e9. Die Hinweiszeile ("To get a look around, type LOOK...", Stil User1 mit TextColor #767676) ist seit 2026-12-19 wie in Gargoyle gedaempft grau: `TerminalIO.SetColor` leerte den Wortpuffer nicht, `GlkHost.FlushMain` setzte die Farbe zurueck, bevor der gepufferte Text geschrieben war (jetzt Flush bei Farbwechsel). Grafikfenster neben dem Text (Counterfeit Monkey) zaehlen nicht fuer die Textraender. Echo der Eingabe (erledigt 2026-12-19): Counterfeit Monkey schaltet es per `glk_set_echo_line_event` aus und druckt den Befehl selbst (fett); `IZMachineIO.SetInputEcho` vor jedem Zeilenlesen, Terminal nimmt den getippten Text beim Enter zurueck (Cursor bleibt, Zeilen mit Umbruch einzeln geloescht), Web-Client behaelt ihn nicht (`NoEcho` im `input-request`); Test `LineInput_TellsTheHostWhetherTheGameEchoesItself`, Terminal live geprueft (Befehl einmal). Vom Spiel geschriebene `*.glkdata`-Dateien (z.B. `Counterfeit Monkey-startup-data.glkdata`) sind per `.gitignore` ausgeschlossen.
