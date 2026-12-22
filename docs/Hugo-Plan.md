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
7. [x] Web (live geprüft) und Archiv-Erkennung (nicht mit einem echten Disk-Image geprüft)
8. [x] Tests, Doku, freie Spiele (`GAME/Hugo/README.md`)

## Offen
- Musik und Video ohne Stereo-Panorama bzw. Ton; Video nur Cinepak (einziger bekannter Fall: `tripkey`), dort ohne
  Schleife/Hintergrund-Parameter. Die Videostelle von `tripkey` läuft in Terminal und Web (2026-12-22, erreicht über
  eine Testkopie mit umgebogenem Ausgang ins Kaufhaus).
- Tracker-Musik gegen libopenmpt verglichen: Länge gleich (±0,2 s), Lautstärkeverlauf bei einigen XM abweichend
  (Versatz bis 0,2 s bei langen Stücken, `mx-faith`, `barbare3`, `michelle`; `crystal` ohne Versatz).
- Musik in `guilty` vom Benutzer angehört (2026-12-22), übriger Sound nicht; kein Spiel bis zum Ende durchgespielt. Mit der Referenz verglichen sind nur die Anfänge von
  `guilty` und `memory` und die eigenen Testspiele. Installer (MSI/AppImage) und Linux nicht gebaut bzw. getestet.
- Format 1 (`east`, `squest`) wird abgelehnt: das Buch beschreibt es nicht, die Referenz-Engine 3.1 stürzt damit ab.
- Format 2.2 nur mit `colossal` geprüft (Anfang gegen die Referenz, Terminal und Web).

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
