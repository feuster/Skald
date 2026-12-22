# Hugo in Skald: Plan und Stand

## Entscheidungen (Benutzer, 2026-12-22)
- Clean-Room in C# unter MIT (`src/Skald.Hugo`, Aufbau wie `Skald.Glulx`), Ziel 1.7.0.
- Erste Version mit allem: VM, Speichern/Undo, Terminal, Multimedia, Web, Archive, Tests, Doku.
- Frei weitergebbare Spiele ins Repo (je Spiel Erlaubnis belegen), sonst nur lokal in `GAME\Hugo\`.
- Commit und Push nur auf Anweisung.

## Clean-Room-Regel
Quellen: *The Hugo Book* (CC BY-NC-SA, `programming/hugo/manuals` im IF-Archive), Hugo-Bibliothek 3.1.03,
Blackbox-Beobachtung von Compiler/Engine mit eigenen Testprogrammen.
**Nie lesen:** `programming/hugo/source`, GitHub-Spiegel, Hugor-Quelltext, Quelltext-Tarballs in Spielarchiven.

## Werkzeuge
Lokal im Session-Scratchpad `C:\Users\Anwender\AppData\Local\Temp\claude\s\716150488998\scratchpad\hugo`
(bei Verlust neu laden):
- `tools\linux\`: `hugov31_linux.tar.gz` (`hc` Compiler, `he` Engine) + Bibliothek; läuft in WSL **Ubuntu**.
- `tools\linux\run.sh game.hex [tmux-Tasten...]` gibt den Bildschirm der Referenz-Engine aus.
- `book\book.txt` (gekürztes Buch), `book\book2.txt` (Buch II), `book\kw.txt` (Schlüsselwort-Referenz),
  `games\`, `unz\` (entpackte Archive).

## Formatversionen der Spiele im IF-Archive
1 (east, squest), 22 (colossal), 24, 25, 30, 31. Buch II beschreibt 3.1.

## Schritte
1. [x] Quellen und Blackbox
2. [x] Loader
3. [x] VM und Parser (Testspiel `src/Skald.Tests/Hugo/skaldtest.hug`: Ausgabe wie die Referenz-Engine)
4. [x] Spielstände
5. [x] Terminal (Guilty Bastards live: Statuszeile, Farben, Bild)
6. [x] Bilder, WAV/MIDI/MP3, XM/S3M/MOD (`Skald.Sound/TrackerSynth`), AVI/Cinepak-Video (`CinepakAvi`)
7. [x] Web (live geprüft) und Archiv-Erkennung
8. [x] Tests, Doku, freie Spiele (`GAME/Hugo/README.md`); README-Bilder `docs/screenshots/terminal-{guiltybastards,tripkey}.png`
9. [x] Durchspiel: `memory.hex` bis „You have survived“, Text wie bei der Referenz-Engine (bis auf Uhrzeitzeile und
   Befehlsecho); Test `Memory_Walkthrough_Survives` (`src/Skald.Tests/Walkthroughs/Memory_Commands.txt`)
10. [x] Sound (Musik in `guilty` vom Benutzer angehört, 2026-12-22, damals noch mono)

## Offen
- Video nur Cinepak, ohne Ton, `repeat` und Hintergrund. Geprüft (2026-12-22): das einzige bekannte Video (`tripkey`)
  hat keine Tonspur und wird mit `video "datei"` ohne weitere Angaben aufgerufen; deshalb nicht gebaut. Im Web läuft
  die Eingabe während des Clips weiter, die Referenz wartet laut Buch.
- Stereo: Tracker-Musik mit Panorama (MOD links/rechts, S3M-Kanäle und Pan-Tabelle, XM Sample-/Effekt-/Hüllkurven-Pan
  linear; die FastTracker-Wurzelkurve nur, wenn der Songtitel mit Leerzeichen statt Nullbytes aufgefüllt ist).
  Breite wie libopenmpt (Ausnahme `cell`, etwas breiter); der zeitliche Verlauf der Balance weicht bei `mx-faith` und
  `barbare3` deutlich ab (Korrelation 0,4 bzw. 0,7). `guilty` spielt die Stereo-Musik (vom Benutzer bestätigt, 2026-12-22). MIDI bleibt mono.
- Tracker-Musik gegen libopenmpt: Länge gleich (±0,2 s), Lautstärkeverlauf bei einigen XM abweichend (Versatz bis
  0,2 s bei langen Stücken, `mx-faith`, `barbare3`, `michelle`).
- Nach `cls` mit einem tiefer liegenden Fenster schreibt die Referenz unten am Bildschirm weiter, Skald direkt unter
  dem Fenster.
- Außer `memory.hex` ist kein Spiel bis zum Ende durchgespielt; sonst sind nur einzelne Stellen mit der Referenz
  verglichen (bei Format 2.2 der Anfang von `colossal`).
- Installer (MSI/AppImage) und Linux nicht gebaut bzw. getestet.
- Format 1 (`east`, `squest`) wird abgelehnt: das Buch beschreibt es nicht, die Referenz-Engine 3.1 stürzt damit ab.
- Testabdeckung (2026-12-22, Zeilen): `Skald.Hugo` 86 %; schwächste Datei `HugoMachine.IO.cs` 67 % (ohne Test:
  Sonderzeichen-Escapes, `string`-/`dict`-Funktionen, Spieldateien `writefile`/`readfile`, Transkript, Videoaufruf).
  `TrackerSynth` 73 %, `CinepakAvi` 78 %, `WebSocketHandler` 66 %. In CI fehlt nur `OldFormat22_Plays` (braucht das
  lokale `colossal`).

## Regeln, die das Book nicht oder nur am Rand nennt (mit der Referenz-Engine ermittelt)
- Ein Zug vergeht (`Main`) nur, wenn die Aktion bzw. `SpeakTo` true liefert und kein xverb ist; nach UNDO am Spielende
  gar nicht.
- Beginnt die Eingabe mit einem Objektnamen (auch nur dem Namen), ruft die Engine `SpeakTo`. Der für die Vergleiche
  benutzte Linux-Build tut das bei „Name, Befehl“ nicht; hier gelten Book und Gargoyle.
- „all“: bei `multiheld` nur direkt Getragenes; bei `multi` alles am Ort ohne das Inventar, und was in oder auf einem
  schon gelisteten Objekt liegt, entfällt. Leere Liste: „Nothing to <Verb>.“
- Ein Wort ohne Objekt in der ersten Objektangabe: die Zeile passt nicht; in einer späteren: „not seen“.
  „all“ in einem Einzelobjekt-Platz bricht die Suche sofort ab (`object "out"` vor `multiheld "on"`).
- `locate` mit Zeile zählt ab der Unterkante des oberen Fensters.
- Daemons und Fuses haben keinen Parent, nur `in_scope = player`: Events fragen dafür `FindObject`.
- `array[i] = a, b, c` füllt fortlaufende Elemente.
- Der Textbereich beginnt unter dem tiefsten Fenster seit dem letzten `window 0`; `cls` leert nur das eigene Fenster.
- Vor jedem Prompt steht eine Leerzeile.
- Vor Version 2.3 steht in Global 11 (später `system_status`) die Breite des aktuellen Fensters.
- Format 2.2: Strings im Code haben ein Längenbyte; `window` ohne Argumente (bis 2.3) reicht bis zur Zeile, die der
  Block erreicht; bei Mehrfachobjekten nennt die Engine selbst den Namen (vor `Perform`, 2.5).
