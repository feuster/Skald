# Übersicht: Interactive-Fiction-Systeme

Eine umfassende Gesamtübersicht bietet zudem die [IFWiki Engine List](https://ifwiki.org).

## Parser-basierte Systeme (klassische Textadventures)
* **[Inform 7](https://github.io) / [Inform 6](https://inform-fiction.org):** Bekanntes System für klassische Parser-IF mit natürlichsprachlicher Syntax (Inform 7) bzw. klassischer Programmierung (Inform 6).
* **[TADS](https://tads.org):** Programmierorientiertes System für Textadventures (im deutschsprachigen Raum u. a. mit [G-TADS](https://ifwizz.de)).
* **[ADRIFT](https://adrift.co):** Visuelles Parser-Toolkit (GUI) für den Einstieg ohne tiefes Programmieren.
* **[Hugo](https://ifwiki.org):** Engine für Parser-Adventures mit Multimedia-Unterstützung.
* **[Adventuron](https://adventuron.io):** Modernes Browser-Tool für Parser- und Choice-Adventures (inkl. Retro-/8-Bit-Fokus).
* **Klassiker & Retro-Systeme:** Z-Machine / ZIL, Glulx, A-code, ADL, The Quill, PAW sowie das deutschsprachige System T.A.G. (siehe [IFWiki](https://ifwiki.org)).

## Choice- & Hyperlink-Systeme (CYOA / verzweigte Geschichten)
* **[Twine](https://twinery.org):** Verbreitetes Open-Source-Werkzeug für visuell aufgebaute, verzweigte Web-Geschichten.
* **[Ink](https://inklestudios.com) / [Inklewriter](https://inklestudios.com):** Skriptsprache bzw. Editor für auswahlbasierte Geschichten mit Web- und Game-Engine-Anbindung.
* **[Quest (Quest Viva)](https://questviva.com):** Einsteigerfreundliches System für interaktive Geschichten und Textadventures.

## Visual Novels & Dialog-Frameworks
* **[Ren’Py](https://renpy.org):** Standard-Engine für Visual Novels mit Fokus auf plattformübergreifende Veröffentlichung.
* **[Yarn Spinner](https://yarnspinner.dev):** Dialog-Framework für verzweigte Gespräche in Spiel-Engines (z. B. Unity, Godot, Unreal).


---

# Skald: Implementierungsstand und nächster Kandidat (Stand 2026-12-20)

> Nachtrag 2026-12-22: Hugo ist umgesetzt (`Skald.Hugo`, Clean-Room, siehe `docs/Hugo-Plan.md`). Die Bewertung unten ist der Stand davor.

## Bereits implementiert

| System | Dateien | Umsetzung in Skald | Hinweise |
|---|---|---|---|
| **Z-Machine** (Infocom, Inform 6/7 mit Z-Code, ZIL) | `.z3` `.z4` `.z5` `.z6` `.z8`, `.zblorb` | eigene VM (`Skald.Classic/Large/Graphic`), Standard 1.1 | V6 mit Grafik (Sixel/Canvas); nicht unterstützt: V1, V2, V7 |
| **Glulx** (Inform 7, Inform 6 mit Glulx) | `.ulx`, `.gblorb` | eigene VM + Glk 0.7.6 (`Skald.Glulx`, Clean-Room) | Grafikfenster, Bilder, Farben, Sound, Maus; Hyperlinks nur im Web |
| **TADS 3** (adv3, adv3Lite) | `.t3` | eigene T3-VM (`Skald.Tads`, Clean-Room) | Banner, HTML-Teilmenge, Sound-Warteschlange, WebUI-Spiele |
| **Magnetic Scrolls** | `.mag` (+ `.gfx/.hnt/.snd`) | C#-Port von Magnetic 2.3.1 (`Skald.Magnetic`, GPL) | Bilder, Animationen, Musik, Hints |
| **Level 9** (A-code v1-v4) | `.l9`, `.sna` | C#-Port von Level9 5.3 (`Skald.Level9`, GPL) | Strich- und Bitmapgrafik, mehrteilige Spiele |

Mit abgedeckt: Inform 6 und Inform 7 (erzeugen Z-Code oder Glulx), ZIL/Infocom (Z-Machine). Disk-Images und Archive (ZIP, ADF, D64, DSK, ATR, DFS) entpackt `ImageExtractor`, Blorb wird direkt gespielt.

## Nicht implementiert

| System | Art | Anmerkung |
|---|---|---|
| Hugo | Parser, VM | (`.hex`) |
| ADRIFT 4 / 5 | Parser | (`.taf`) |
| Alan 2 / 3 | Parser, VM | (`.acd` / `.a3c`) |
| AGT, Scott Adams, AdvSys, The Quill/PAW (Taylor), JACL | klassische Parser-Systeme | kleine Formate |
| TADS 2 | Parser, VM | bewusst ausgeschlossen (Benutzerentscheidung) |
| Quest | Parser + Choice | XML/JavaScript, Browser-Laufzeit |
| Twine, Ink, ChoiceScript | Choice/Hyperlink | HTML/JS bzw. JSON, kein klassisches Eingabemodell |
| Ren'Py, Yarn Spinner | Visual Novel / Dialog | Engines, keine Spielformate |

## Bewertung der Kandidaten

Kriterien: Zahl und Bedeutung der Spiele, Zugang zu Spezifikation/Quelltext und Lizenz, geschätzter Aufwand, Passung zur vorhandenen Schicht (`IZMachineIO`: Fenster, Stile, Bilder, Sound, Slot-Dialoge), Referenzinterpreter zum Abgleich. Die Spielzahlen stammen aus den Verzeichnissen des IFWiki (Abruf 2026-12-20); die sind unvollständig und nur Anhaltspunkte (IFWiki: Hugo 43, ADRIFT 8, Alan 1 verzeichnete Spiele, Scott Adams ca. 20 Titel). Aufwandsangaben sind Schätzungen. Meine erste Schätzung "einige Hundert Hugo-Spiele" war zu hoch.

Referenz lokal: `ClaudeTools\Gargoyle` enthält Interpreter für Hugo, Alan 2/3, AGT (Agility), AdvSys, Scott, Taylor, ADRIFT 4 (Scare), JACL und TADS 2/3. Jeder Kandidat lässt sich also gegen einen fertigen Interpreter vergleichen, wie bisher bei Glulx.

| Kandidat | Spiele (Schätzung) | Spezifikation/Quelle | Aufwand | Passung | Ergebnis |
|---|---|---|---|---|---|
| **Hugo** | 43 im IFWiki verzeichnet (u. a. Future Boy!), mit Bildern/Sound | BSD-2-Clause, Quelltext und Book II (Technical System Specification) öffentlich, siehe Prüfung unten | mittel (Stack-VM, Parser-Hilfen, Fenster, Multimedia) | sehr gut: Textfenster, Statuszeile, Bilder, Sound, Kursiv/Fett entsprechen dem vorhandenen IO | **empfohlen** |
| Scott Adams (ScottFree) | ca. 20 Originaltitel (14 Classic Games, 3 Questprobe, weitere) plus Nachbauten | Datenformat einfach und gut dokumentiert, Interpreter GPL | klein (Tage) | gut, nur Text (Bildvarianten optional) | guter Nebenläufer, historisch wichtig, wenig neuer Wert |
| Alan 3 / Alan 2 | im IFWiki nur 1 Spiel verzeichnet (wenig aussagekräftig), skandinavische Szene | Format nur über den Quelltext bekannt (Artistic License 2.0) | mittel bis hoch (Clean-Room schwerer, Port möglich) | gut (Text, Statuszeile) | später |
| ADRIFT 4 (SCARE) | im IFWiki 8 verzeichnet, tatsächlich deutlich mehr; die neueren Spiele sind ADRIFT 5 | `.taf` v3.9/v4 aus dem GPL-Interpreter Scare; v5 nicht offen | hoch (sehr großes Regelwerk, Port ca. Zehntausende Zeilen) | gut, Grafik/Sound nur teilweise | lohnt nur mit v5-Lösung, die es nicht gibt |
| AGT | viele kleine Spiele | Agility (GPL) | mittel | gut | später |
| AdvSys, Quill/PAW, JACL | wenige | unterschiedlich | klein bis mittel | Text | nur Randfälle |
| Quest, Twine, Ink | viele, aber Browser-Systeme | HTML/JS-Laufzeiten | hoch, anderes Eingabemodell | schwach: bräuchten JS-Engine oder eigenes Runtime, Terminal unpassend | nicht empfohlen |
| Z-Machine V1/V2/V7 | kaum Spiele | Spezifikation vorhanden | sehr klein | exakt | nur bei Bedarf (V1/V2: frühe Zork-Fassungen) |

## Empfehlung: Hugo als nächstes System (mit eingeschränktem Spielgut)

Gründe:
- **Passung:** Hugo bietet Textfenster mit Positionierung, Statuszeile, Stile, Farben, Bilder und Sound. Alles davon hat Skald schon für Z-Machine V6, TADS 3 und Glulx gebaut (Sixel/Canvas, `LayeredSoundPlayer`, Slot-Dialoge, Blorb-ähnliche Ressourcen). Der Adapter wäre wie `GlulxMachine`/`TadsMachine`.
- **Modernes Spielgut:** Hugo ist neben Inform, TADS und ADRIFT eines der Autorensysteme der Wettbewerbsszene und gilt als stabil (letzte Version 3.1.06, 2021). Das Spielgut ist aber klein (43 verzeichnete Spiele); der Gewinn liegt eher in Vollständigkeit und Multimedia (Future Boy!) als in der Menge.
- **Machbarkeit:** abgeschlossenes, öffentlich dokumentiertes Format (kein Rätselraten wie bei ADRIFT 5), kleine VM im Vergleich zu T3 und Glulx, Gargoyle-Referenz lokal vorhanden.
- **Risiko:** Die Semantik der Tokens steht nur teilweise im Handbuch, für Details muss der Quelltext des Interpreters gelesen werden (siehe Prüfung unten). Testspiele müssen erst beschafft werden (`GAME` enthält keine Hugo-Spiele).
- **Offene Entscheidung:** Wegen des kleinen Spielguts ist Scott Adams (ca. 20 Titel, kleinstes Format) die billigere Alternative. Wer möglichst wenig Aufwand je Spiel will, nimmt Scott Adams zuerst; wer ein modernes, multimediales System will, Hugo.

Danach sinnvoll: **Scott Adams** als schneller Zusatz (Tage, passt zur Retro-Linie mit Level 9 und Magnetic), dann **Alan 3**. ADRIFT, Quest, Twine und Ink bringen den höchsten Aufwand bei schlechter Passung zum Terminal-Modell.

## Vorschlag für das Vorgehen bei Hugo (analog `docs/Glulx-Plan.md`)
1. Spezifikation und Spiele beschaffen, Lizenz klären, Testspiele in `GAME\Hugo\` (frei verfügbare per `git add -f`).
2. Erkennung (`.hex`, `GameLibrary.StoryExtensions`), Datei-Header und Ressourcen.
3. VM (`Skald.Hugo`): Speicher, Opcodes, Objekt-/Wörterbuch-Zugriff, Parser-Hilfen, Save/Restore/Undo.
4. Adapter auf `IZMachineIO` (Fenster, Stile, Bilder, Sound), Terminal und Web, Slot-Dialoge.
5. Abnahme: Walkthrough-Tests mit festem Zufall, Abgleich gegen Gargoyle (`hugo.exe`), README/CHANGELOG/`docs/GAMES.md`.


## Prüfung Hugo: Lizenz und Dokumentation (2026-12-20)

### Lizenz
- **Engine, Compiler, Debugger und Hugo-Bibliothek stehen unter BSD-2-Clause** (Copyright Kent Tessman, laut IFWiki und dem Lizenztext im Repository tajmone/hugo-library). Die frühere, restriktivere Hugo-Lizenz von 2003 (`hugo_license.txt` im IF-Archive) ist damit abgelöst; das Handbuch sagt, die neuen Bedingungen ersetzen alle früheren Einschränkungen.
- **Folgen für Skald:** Ein Port des Referenz-Interpreters (C, BSD) wäre mit der GPL-Linie der Binaries verträglich; ein Clean-Room (MIT wie `Skald.Glulx`/`Skald.Tads`) ist ebenfalls möglich. BSD-2 verlangt nur den Copyright-Hinweis, der in `THIRD-PARTY-NOTICES.md` käme.
- **Handbuch:** "The Hugo Book" steht unter CC BY-NC-SA 4.0 (mit ausdrücklicher Erlaubnis des Autors), also wie die bisherigen Spec-Kopien in `docs/specs` nur als Referenz, nicht in Binaries oder Setups.
- **Interpreter von Dritten:** Hugor (Qt, GPL-3.0) ist ein fertiger Mehrplattform-Interpreter, aber nicht BSD; als Referenzbeobachtung nutzbar, nicht als Codequelle ohne Lizenzprüfung.
- **Spiele:** Lizenzen sind je Spiel verschieden; frei verfügbare Spiele kommen aus dem IF-Archive (`if-archive/games/hugo`), vor `git add -f` je Spiel prüfen.
- **Nicht geprüft:** der Wortlaut der Lizenzdatei im Original-Quellpaket (3.1.03 im IF-Archive, 2006) gegenüber der BSD-Fassung der GitHub-Spiegel.

### Dokumentation (ausreichend, mit Lücken)
- **Vorhanden und öffentlich:** *The Hugo Book* (HTML-Neuausgabe tajmone.github.io/hugo-book, PDF im IF-Archive `programming/hugo/manuals`). Buch II "Technical System Specification" (Kap. 13-27) beschreibt: Aufbau der `.hex`-Datei mit Speicherkarte und Segmentgrößen (Kap. 14), Token-Tabelle mit Werten `00`-`7B` und Datentypen (Kap. 15), Parsing, Grammatik, ausführbaren Code mit Byte-für-Byte-Beispielen und Ausdruckskodierung (Kap. 18), Textkodierung (19), Objekt-, Property-, Event-Tabelle (20-22), Wörterbuch (23), Ressourcendateien (24), Compiler und Engine (25/26).
- **Quelltext:** vollständiger C-Quelltext von Compiler, Debugger und Engine im IF-Archive (`programming/hugo/source`, Version 3.1.03) und in GitHub-Spiegeln (tajmone/hugo, curiousdannii/hugo, 0branch/hugo-unix); Hugor zeigt eine moderne Multimedia-Anbindung.
- **Lücken** (nach Durchsicht des Inhaltsverzeichnisses und der Kapitel 15/18/26, nicht des ganzen Buchs): die Token-Tabelle nennt nur Nummern und Namen, die Semantik (Parameter, Verhalten von `window`, `picture`, `sound`, `music`, `video` und der Engine-Funktionen) erklären nur Beispiele und Buch I; ein klarer Aufrufkonvention-/Stack-Abschnitt war im gelesenen Teil nicht zu sehen; Kap. 26.2 (nicht portable Funktionen) und Anhang H (Code Patterns) wurden nicht gelesen. Für eine vollständige VM muss deshalb zusätzlich der Quelltext (`heexpr.c`, `hemisc.c` u. a.) gelesen werden. Für eine Clean-Room-Umsetzung reicht das Buch allein vermutlich nicht, für einen Port nach BSD ist der Quelltext ausreichend.
- **Ergebnis:** Lizenz ist unkritisch, Dokumentation plus Quelltext reichen für eine Umsetzung. Der Hauptzweifel ist nicht Recht oder Dokumentation, sondern der Nutzen bei nur etwa 43 bekannten Spielen.

Quellen: IFWiki (ifwiki.org/Hugo, /Alan, /ADRIFT, /Scott_Adams), tajmone/hugo-library, tajmone.github.io/hugo-book, ifarchive.org/if-archive/programming/hugo.


## Prüfung Scott Adams (ScottFree): Lizenz und Dokumentation (2026-12-20)

### Lizenz
- **Interpreter:** ScottFree 1.14 von Alan Cox ist GPL (GPLv2, bei Fedora als GPL-2.0-or-later geführt); die Glk-Variante `cspiegel/scottfree-glk` (von Gargoyle, ScummVM und Spatterlight benutzt) ist GPL-2.0. Das passt zur GPL-Linie der Skald-Binaries (wie bei `Skald.Magnetic` und `Skald.Level9`: Port mit eigener `COPYING`). Ein MIT-Clean-Room wäre wegen der kleinen, gut dokumentierten Formatlage ebenfalls möglich. Der C#-Interpreter `TheTextAdventurer/Adventurer` ist GPL-3.0 und nur als Vergleich brauchbar.
- **Die Spiele selbst sind das Problem:** Sie sind nach der Erklärung von Scott Adams (`SA-Copyright.txt`, 1997) weiterhin urheberrechtlich geschützt und nicht gemeinfrei; sie dürfen frei heruntergeladen und gespielt werden (Shareware, Zahlung freiwillig). Von Weitergabe oder Hosting auf anderen Seiten steht dort nichts. Der Lizenztext des Interpreters gibt keine Rechte an den Spieldaten.
- **Folge:** Die Spiele dürfen nicht per `git add -f` ins Repo, sondern bleiben wie Original-Infocom, Magnetic und Level 9 nur lokal in `GAME`. Tests mit echten Spielen müssen ohne `GAME` still überspringen. Eigene synthetische Datenbanken für Unit-Tests sind unproblematisch.
- **Nicht geprüft:** die Rechte an den Fan-Spielen im selben Format (z. B. Mysterious Adventures, andere ScottFree-Spiele); die jeweiligen Autoren müssten einzeln geklärt werden, bevor etwas ins Repo kommt.

### Dokumentation (ausreichend, besser als bei Hugo)
- **Format:** TRS-80-`.dat`-Datenbank, textähnlich und klein. Beschrieben in der Datei `Definition` im ScottFree-Archiv, in der Formatbeschreibung von Alan Moluf und Bruce Hanson ("The ADVENTURE Data Base Format", 1980, als Markdown im Repository `pdxiv/LuaScott` unter `doc/` verlinkt) und in `scott.zip` im IF-Archive. Dazu mehrere freie Interpreter in verschiedenen Sprachen (C, C#, Python, Lua, BASIC) als Gegenprobe.
- **Quelltext/Beispiele:** `advland2019.zip` im IF-Archive enthält eine C-Fassung des ersten Spiels samt Disassembler für die Aktionscodes und Hinweise.
- **Spiele (IF-Archive `scott-adams/games`):** Unterordner `scottfree` (ScottFree-Format), `c64`, `ti99`, `cpm`, `zcode` (Z-Code-Umsetzungen, laufen schon heute in Skald).
- **Lücken:** Die originalen Interpreter-Details der späteren Varianten (SAGA+ mit Grafik, Questprobe, Spectrum- und C64-Snapshots) sind nur über die Quelltexte bekannt; IFWiki nennt für ScottFree "No multimedia", Grafikvarianten bräuchten zusätzliche Arbeit. Ich habe die Formatbeschreibung selbst nicht gelesen, nur ihre Existenz und die Verweise darauf geprüft.
- **Umfang:** ca. 20 Originaltitel (14 Classic Games, 3 Questprobe u. a.) plus Mysterious Adventures, Fighting Fantasy und weitere Spiele im selben Format. Aufwand: klein, grob 1000 bis 2000 Zeilen; das ist eine Schätzung.

### Vergleich Hugo gegen Scott Adams
| Kriterium | Hugo | Scott Adams |
|---|---|---|
| Interpreter-Lizenz | BSD-2 | GPL-2.0(+) |
| Spiele frei ins Repo? | je Spiel prüfen, viele frei | nein, nur lokal (Urheberrecht, Weitergabe nicht erlaubt) |
| Dokumentation | umfangreiches Buch II, aber Token-Semantik nur über Quelltext | kleines Format, mehrere Beschreibungen und Interpreter |
| Spielgut | 43 verzeichnete Spiele, modern, Multimedia | ca. 20 Originale plus Nachbauten, historisch, nur Text |
| Aufwand | mittel (VM, Fenster, Bilder, Sound) | klein |
| Passung | sehr gut, wiederverwendet viel Multimedia-Code | gut (reine Text-Engine, Statuszeile fehlt im Original) |

**Ergebnis:** Rechtlich und von der Dokumentation her ist Scott Adams unproblematisch, mit der Einschränkung, dass die Spiele nur lokal liegen dürfen. Er ist der billigste Zugewinn und eine gute Einsteigerumsetzung (Format klein, Interpreter-Quelltext GPL passt zu den Magnetic/Level-9-Ports). Hugo bringt dagegen die Multimedia-Schicht und moderne Spiele. Wenn nur ein System gebaut wird, bleibt Hugo die Empfehlung für den Funktionsumfang; wenn Aufwand je Spiel zählt und die Spiele lokal reichen, ist Scott Adams der bessere erste Schritt, und Hugo kann folgen.

Quellen: ifwiki.org/ScottFree, ifwiki.org/Scott_Adams, github.com/cspiegel/scottfree-glk, ifarchive.org/if-archive/scott-adams (inkl. `SA-Copyright.txt`), Fedora-Paketseite scottfree.

## Scott Adams: Prüfung der Umsetzung (2026-12-22)

**Ergebnis:** gut umsetzbar; inzwischen gebaut (`Skald.Scott`, Stand in `docs/Scott-Plan.md`).

### Geprüft
- **Format:** `Definition` aus `ScottFree.tar.gz` (IF-Archive) gelesen. Ein Wegwerf-Parser, nur danach geschrieben, liest alle 37 heruntergeladenen Spiele vollständig (18 aus `AdamsGames.zip`, 11 Mysterious Adventures, 8 aus `otheradv.zip`; vier der letzten haben überzählige Nullbytes am Ende). Der Kopf hat 12 Werte, nicht 14 wie im Text steht. Die Spiele nutzen zusammen alle Bedingungen 0-19 und alle Aktionen 0-89.
- **Referenz:** Gargoyle (`ClaudeTools\Gargoyle\scott.exe`). Ein Terminal-Aufruf wie bei Hugo bräuchte `gcc` in WSL (fehlt dort).
- **Rechte:** unverändert. `SA-Copyright.txt` erlaubt Herunterladen und Spielen, nicht die Weitergabe; bei `otheradv.zip` ist der Status laut eigenem Readme unbekannt; die Mysterious Adventures durften ins IF-Archive, mehr steht dort nicht. Kein Spiel gehört ins Repo.

### Was die Beschreibung offen lässt (mit eigenen Testdatenbanken an der Referenz zu ermitteln)
- Automatische Aktionen (Verb 0): wann sie laufen und was die Zahl als „Noun“ bedeutet.
- Wie Aktionen ihre Argumente aus den Bedingungen mit Wert 0 nehmen.
- Wortlaut der Standardmeldungen, Dunkelheit, Lampenwarnungen, Punkte.

### Vorschlag (umgesetzt am 2026-12-22)
- **Eigene Engine `Skald.Scott` unter MIT** (Clean-Room nach `Definition` und Blackbox; `ScottCurses.c` nicht lesen). Kein Port: die Engine ist klein, und MIT passt zu Hugo, TADS 3 und Glulx.
- **Anbindung** wie die anderen: Adapter auf `IZMachineIO`, Erkennung `.dat`/`.saga` in `GameLibrary` über den Inhalt (`.dat` ist mehrdeutig), Spielstände `SAVE/<spiel>_<slot>.scsav`, Terminal und Web. Nur Text; SAGA-Grafik bleibt außen vor.
- **Tests:** selbst geschriebene Mini-Datenbank im Repo; Durchspiele mit echten Spielen nur lokal (ohne `GAME` still überspringen).
- **Aufwand:** grob 600 bis 1000 Zeilen Engine und Adapter (Schätzung).
