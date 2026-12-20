# Glulx / Inform 7 in Skald (Skald.Glulx)

**Stand 2026-12-20: Phasen 1-5 abgeschlossen und committet.** Glulx-Spiele (`.ulx`, `.gblorb`) laufen in Terminal und Web.
Testspiele: `GAME\Inform7` (BlueLacuna, CounterfeitMonkey-11, Superluminal_Vagrant_Twin, alle `.gblorb`), `GAME\Glulx` (Advent, `UnitTests\*`).

## Quellen und Lizenz
- Spezifikationen als Referenzkopie in `docs\specs\` (Glulx 3.1.3, Glk 0.7.6, Blorb, Glulx-Inform-Tech; Quelle iftechfoundation/ifarchive-if-specs, CC BY-NC-SA, nicht in Binaries/Setups).
- Clean-Room wie bei TADS: Referenzquellen (Glulxe, Glk) nur lesen, nie kopieren; Skald.Glulx ist MIT.

## Was umgesetzt ist
| Phase | Inhalt | Tests |
|---|---|---|
| 1 Blorb/Erkennung | `.ulx`/`.gblorb` in `GameLibrary.StoryExtensions`; `BlorbResourceMap` liest `GLUL`, `IFmd` (Titel/Autor), `Fspc` (Titelbild), `Loop`; `Plte` bewusst nicht (Skald rendert Truecolor) | `BlorbResourceMapTests`, `GameLibraryTests` |
| 2 VM | Speicherkarte, Stack/Call-Stubs, alle Opcodes inkl. Float/Double, Strings (E0/E1/E2 + Filter-IO), Heap, Undo, Quetzal-Save, Zufall (`SKALD_RANDOM_SEED`), `IGlkHost`; Tempo ca. 5 Mio. Anweisungen/s Debug, 27 Mio./s Release | `GlulxVmTests` (synthetische Images per `GlulxImg`), `GlulxRealGameTests` |
| 3 Glk | `GlkHost` (Glk 0.7.6 auf `IZMachineIO`): Fenster-Baum, Streams, Zeilen-/Zeicheneingabe, Stile + Stilhinweise, Dateien nur unter `SAVE`, Unicode, Zeitgeber | `GlkTests`; Glulxercise 62/62 (`Glulxercise_AllTestsPass`) |
| 4 Adapter/UI | `GlulxMachine` (Boot/Step, Slotdialoge, `SAVE\<spiel>_<slot>.glksav`), Terminal `PlayGlulxAsync`, Web `CreateMachine`, Restart-Knopf tippt `restart`, Titelbild aus `Fspc` | `GlulxMachineTests`; Web live, Terminal live inkl. Speichern/Laden (2026-12-20) |
| 5 Abnahme | Kurz-Walkthroughs `Walkthroughs/{Superluminal,CounterfeitMonkey,BlueLacuna}_Commands.txt`; Gargoyle-Abgleich (Text, Statuszeile, Farben, Blaettern) | `GlulxWalkthroughTests` (Seed 1) |

Danach ergaenzt (aus dem Gargoyle-Abgleich): Grafikfenster und Bilder (`GlkGraphics.cs`, virtuelle Zelle 10x20 px; Bild vor der Prompt-Zeile; Terminal Sixel, Web `picture`), Bild-Ausrichtung und `window_flow_break` (Web CSS-`float`, Terminal Umbruch neben dem Sixel), Textfarben, `IFmd` unter dem Titelbild, Zeitgeber waehrend Zeileneingabe, weitere Textpuffer (Klartext-Block), Sound (`GlkSound.cs`), Hyperlinks (nur Web), Gitterfenster unten/seitlich (`SetTextMargins`, Terminal: Text vor einer Randaenderung wird neu geschrieben), Mausereignisse (Terminal xterm-SGR-Maus; Web Gitter, Grafikfenster, Randfelder), Eingabe-Echo (`IZMachineIO.SetInputEcho`, Counterfeit Monkey druckt den Befehl selbst), Unicode-Spezialfaelle/Normalisierung und Ressourcen-Streams (aus Plotkins Unit-Test-Spielen).

## Selbstpruefende Unit-Test-Spiele (eblong.com, `GAME\Glulx\UnitTests`, per `git add -f` im Repo)
Test `UnitTestGame_ChecksItself`: `unicasetest`, `resstreamtest`, `startsavetest`, `externalfile`, `extbinaryfile`, `discardundotest`, `windowtest`. Vorhanden, aber nicht maschinell ausgewertet: `imagetest`, `inputeventtest`, `graphwintest`, `datetimetest`, `inputfeaturetest`, `unicodetest`, `memstreamtest`.

## Bekannte Eigenheiten
- Stilhinweise (`glk_stylehint_set`) gelten nur fuer danach geoeffnete Fenster (Glk-Spec, Gargoyle ebenso): `GlkWindow.Hints` ist eine Kopie beim Oeffnen. Das Terminal behaelt Skalds eigenes Theme.
- Die Hinweiszeile "To get a look around, type LOOK..." (Counterfeit Monkey, Stil User1, Farbe #767676) ist wie in Gargoyle gedaempft grau (Flush bei Farbwechsel in `GlkHost.FlushMain`).
- Grafikfenster neben dem Text zaehlen nicht fuer die Textraender. Vom Spiel geschriebene `*.glkdata` sind per `.gitignore` ausgeschlossen.
- Blue-Lacuna-Menue: Die Pfeilmarke kann auf Leerzeilen stehen (Spiellogik, Gargoyle identisch). Gargoyle zeigt zwischen `>` und der Eingabe einen Abstand, Skald nicht.
- Glk-Strukturargumente (`-1` = auf den Stack) behandelt der Host selbst; MockIO mit `EndWhenInputEmpty` laesst ueberzaehlige Tasten leere Zeilen spielen (Counterfeit Monkey endlos, kein VM-Fehler).
- Diagnose-Dump: Env `GLULX_GAME`/`GLULX_CMDS`/`GLULX_KEYS`/`GLULX_OUT`.

## Offen
- Mausklicks auf Grafikfenster im Terminal (das Bild ist ein Sixel ohne Pixelbezug).
- Weitere Textpuffer-Fenster erscheinen nur als scrollender Klartext-Block.
- Sound und Hyperlinks nur per Unit-Test geprueft (kein lokales Spiel nutzt sie); MOD/Song-Formate nur soweit der Player sie kennt.
- Keine Raum-fuer-Raum-Vergleiche und keine vollen Durchspiele ausser den Kurz-Walkthroughs; Gargoyle-Abgleich nur stichprobenartig (Superluminal, Counterfeit Monkey, Blue Lacuna bis zum Loft).
- `imagetest`, `inputeventtest`, `windowtest`-Details gegen Erwartung auswerten.
