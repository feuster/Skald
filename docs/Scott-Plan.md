# Scott Adams (ScottFree) in Skald: Plan und Stand

## Entscheidungen (Benutzer, 2026-12-22)
- Eigene Engine unter MIT (`src/Skald.Scott`), Ziel 1.8.0. Nur Text, keine SAGA-Grafik.
- Kein Spiel ins Repo (Rechte); Testspiele lokal in `GAME\ScottAdams\`.
- Commit und Push nur auf Anweisung.

## Clean-Room-Regel
Quellen: die Formatbeschreibung `Definition` und das `README` aus `ScottFree.tar.gz` (IF-Archive) und
Blackbox-Beobachtung des Programms mit eigenen Testdatenbanken. **Nie lesen:** `ScottCurses.c`.
Gesehen wurden davon nur einzelne Zeilen: Compilermeldungen zum Bildschirmaufbau (`newwin`, `scrollok`) und
drei `fopen`-Zeilen bei einer Sicherheitsprüfung vor dem Übersetzen.

## Werkzeuge (Session-Scratchpad, bei Verlust neu bauen)
- `ScottCurses.c` 1.14 mit `zig cc` (`pip install --target ... ziglang`) gegen einen eigenen curses-Ersatz übersetzt,
  läuft in WSL per Pipe: `-target x86_64-linux-musl -std=gnu89 -fno-sanitize=undefined -O1`.
  Der Ersatz gibt das obere Fenster als `+--`-Block aus. Für Vergleiche sind `random`, `rand` und `sleep` darin auf
  0 gesetzt, damit alle Zufallszeilen feuern.
- Vergleich: `SCOTT_DIR` (Ordner mit `*.cmds`, erste Zeile Spieldatei) + `SCOTT_ROLL=0`, Test `ScottTests.Dump`.

## Beobachtetes Verhalten (nicht oder anders in `Definition`)
- Kopf: 12 Zahlen. Nachrichten: Aktion 1-51 druckt Nachricht 1-51, ab 102 Nachricht n-50; danach Zeilenumbruch.
- Verb 0: die „Noun“-Zahl ist die Chance in Prozent; alle passenden Zeilen laufen vor der ersten Eingabe und nach
  jeder Runde. Zeilen `0 0` setzen nur eine Zeile mit Aktion 73 fort (eigene Bedingungen und Argumente).
- Befehl: erste Zeile mit passendem Verb und Nomen (oder Nomen 0) und erfüllten Bedingungen. Sonst „I can't do that
  yet.“, ohne Zeile „I don't understand your command.“, unbekanntes Verb „You use word(s) I don't know!“ (keine Runde).
- Argumente: die Werte der Bedingungen mit Code 0, der Reihe nach über alle Aktionen der Zeile.
- Wörter: auf die Wortlänge gekürzt, `*` = Synonym des Wortes davor. Ein fehlendes Wort trifft einen leeren Platz der
  Liste, ohne leeren Platz ist es unbekannt. Ein Richtungswort vorn bewegt; `n s e w u d i` nur allein.
- GO hat Vorrang vor den Aktionen; ohne Richtung „Give me a direction too.“
- GET/DROP: Aktionszeilen gehen vor. Sonst zählt das Wort `/XXX/` des Gegenstands, verglichen als Text (Listen
  enthalten Wörter doppelt). Die Traglast wird vor dem Gegenstand geprüft.
- GET/DROP ALL (ganzes Wort `ALL`): je Gegenstand laufen die Aktionszeilen **und** er wird genommen; im Dunkeln kein
  GET ALL.
- Bedingung 15 ist `<=`, 16 ist `>`. Aktion 77 geht bis -1, ebenso 83.
- Licht: nach jeder Runde minus 1, solange Gegenstand 9 im Spiel ist; unter 25 alle 5 Runden „growing dim“, ab 0
  Flag 16 und „run out“ (zweimal). Aktion 69 füllt auf und gibt dem Spieler die Lampe. Dunkel = Flag 15 ohne Lampe.
- Bewegung im Dunkeln warnt; ohne Ausgang tödlich.

## Abweichungen von der Referenz
- RESTORE mitten im Spiel (die Referenz lädt nur beim Start); SAVE und LOAD auch ohne Wort im Spiel.
- Ein einzelnes `save` öffnet immer Skalds Dialog (sonst wirkt der Web-Knopf z. B. in „The Count“ nicht).
- Eine leere Eingabe fragt nur neu (die Referenz reagiert je nach Spiel unterschiedlich).
- Speichern fragt über Skalds Slotdialog statt „Filename:“.
- Aktion 89 (SAGA-Bild) wird ignoriert. Nur die „I'm“-Meldungen (Option `-y`, `-s`, `-t` der Referenz fehlen).

## Stand (2026-12-22)
1. [x] Referenz, Regeln
2. [x] Loader (alle 37 lokalen Spiele), Engine, Speichern
3. [x] Terminal (Adventureland live: Raumfenster, Speichern, Laden) und Web (ebenso)
4. [x] Vergleich mit zufälligen Befehlen in allen 37 Spielen (Umfang und Grenzen unter „Offen“)
5. [x] Abnahme: The Golden Baton bis „WELL DONE! You have succeeded!“, alle 189 Schritte gleich (lokal `1_baton_Walkthrough.txt` neben dem Spiel, nach der
   Lösung von R. Rainbird aus dem IF-Archive, mit einem ergänzten `d`)

## Offen
- Nur The Golden Baton ist durchgespielt. Der Zufallsvergleich erreicht nur den Anfang der Spiele.
- Vergleich (2026-12-22): 3 × 400 Befehle je Spiel, einmal mit allen Zufallszeilen (`SCOTT_ROLL=0`), einmal nur mit
  den sicheren (`SCOTT_ROLL=96`, in der Referenz `random`/`rand` = 14): ohne Unterschied, rund 53 000 Schritte.
  Verglichen wird nur bis Spielende, je nach Spiel 1 bis 400 Schritte (z. B. `adv11` 1, `A_tenlittleindians` 9).
  Speicherbefehle fehlen, weil die Referenz dabei die nächste Eingabe als Dateinamen liest.
- Gesucht in allen 37 Dateien nach Werten außerhalb der Listen: `adv14b` Gegenstand 50 liegt in Raum 50 (gibt es
  nicht; bleibt „im Spiel“), `MAROONED` Zeile 146 nennt Gegenstand 66 von 66 (wird ignoriert).
- Die `*`-Regel bei GET ALL ist an der Referenz geprüft; kein vorhandenes Spiel nutzt sie.
- Linux und Installer nicht geprüft.
