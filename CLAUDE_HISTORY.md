# CLAUDE_HISTORY.md — Skald Archiv (ausgelagerte Details)

> Dieses Dokument enthaelt vollstaendige historische Arbeitsnotizen, Session-Zwischenstaende und
> Bug-Details, die aus CLAUDE.md ausgelagert wurden, um dieses schlank und fuer den schnellen
> Sitzungseinstieg brauchbar zu halten (Komprimierung durchgefuehrt am 24./25.08.2026 auf
> Alexanders Wunsch). **Nichts wurde geloescht** -- alles hier war vorher wortgleich in CLAUDE.md.
>
> **Wann hier nachschlagen:** wenn CLAUDE.md auf diese Datei verweist (z.B. "volle Details in
> CLAUDE_HISTORY.md"), oder wenn eine tiefere forensische Recherche zu einem laengst gefixten,
> hier nur noch als Kurzeintrag in CLAUDE.md Abschnitt 16 gelisteten Bug (#30-58) noetig ist.
> Fuer den normalen Sitzungseinstieg reicht CLAUDE.md allein.

---
## Git-Repo-Bereinigung (vollstaendige Fassung von Abschnitt 0.2)

### 0.2 Git ist jetzt verfügbar — bessere Diagnose möglich

**Seit Kurzem ist `git` über die Kommandozeile verfügbar** (Version 2.54.0, verifiziert via
`Windows-MCP:PowerShell`). Das eröffnet einen deutlich zuverlässigeren Diagnoseweg als reine
Dateizeitstempel-Vergleiche:

```powershell
cd C:\AI\Skald
git status              # zeigt unkommittierte Änderungen seit letztem Commit
git log --oneline -10   # zeigt Commit-Historie
git diff HEAD -- src/   # zeigt exakt, was sich im Quellcode seit letztem Commit geändert hat
git show --stat HEAD    # zeigt, was im letzten Commit enthalten war
```

**Repo-Fakten (zuletzt geprüft):**
- Remote: `https://github.com/feuster/Skald.git` (origin)
- Branch: `main`, up to date with `origin/main`
- Sechs Commits: `"First commit"` → `6507075` (`.gitignore` hinzugefügt) → `2040399`
  (CLAUDE.md aktualisiert) → `a7b7815` → `e4f3bf1` (CLAUDE.md-Korrekturen) → `97ce655`
  (Alt-Artefakte/`sdk/` aus Tracking entfernt)

**`.gitignore` existiert jetzt (Commit `6507075`, gepusht):** Deckt Standard-.NET/VS/Rider-
Müll, `SAVE/`, `DATA/`, `*.qzl`-Spielstände, `testfiles/`, MSI-/WiX-Artefakte und
`dist/win-x64/`+`publish/` ab. **`GAME/` ist bewusst NICHT ausgeschlossen** — auf expliziten
Wunsch des Benutzers werden die Story-/Blorb-Dateien dort versioniert, da sie auch als
Testdaten dienen. Ein Folge-Commit (`2040399`) hat CLAUDE.md entsprechend aktualisiert.
Beide Commits sind nach `origin/main` gepusht (verifiziert: `git status` → "up to date").

**Cleanup completed (Commit `97ce655`, pushed):** `git rm -r --cached .` + re-`git add .` wurde
ausgeführt, um den Tracking-Stand retroaktiv an die `.gitignore` anzupassen. Dabei wurden
**8341 Dateien aus dem Tracking entfernt** (1.84 Mio. Zeilen Diff), u.a.:
- `bin/`/`obj/` aller Projekte, `publish/`, `dist/win-x64/`
- `SAVE/`, `DATA/config.json`, `src/Skald.Tests/testfiles/*` (Test-Storyfiles, wie in Abschnitt 13
  dokumentiert nicht im Repo vorgesehen)
- **`sdk/`** — ein bisher unbemerkter, lokal vendorter kompletter .NET-SDK-Ordner (ursprünglich
  5738 Dateien!). Die generischen `*.dll`/`*.exe`/`*.pdb`-Patterns fingen davon nur 3912 ab; die
  restlichen 1826 (`.json`, `.props`, `.targets`, `.xml`, `.globalconfig`, `.nupkg` etc.) wurden
  erst nach explizitem `sdk/`-Eintrag in der `.gitignore` + gezieltem `git rm -r --cached sdk`
  entfernt. Dieser Fund war vorher nicht dokumentiert.

Verifiziert vor dem Commit: `GAME/` (Root-Ebene, 10 Story-Dateien), alle `*.cs`/`*.csproj`,
`CLAUDE.md`, `README.md`, `.gitignore`, `Skald.sln`, `global.json` etc. blieben unangetastet
getrackt (102 Dateien final). Working Tree unverändert (nur Index-Operation, keine Dateien
von der Platte gelöscht).

**Hinweis:** Die Historie selbst (frühere Commits) enthält die Alt-Artefakte weiterhin — nur
der aktuelle Tracking-Stand (HEAD) ist bereinigt. Eine vollständige History-Bereinigung
(`git filter-repo`/BFG) wäre ein deutlich invasiverer Eingriff und wurde nicht angefragt.


---

## Fruehere WinFrotz-Vergleichsrunde 1: Offene TODO-Liste (vollstaendige Fassung von Abschnitt 0.2b, laengst ueberholt/abgearbeitet)

### 0.2b OFFENE TODO-LISTE (Alexander, per Screenshot-Vergleich mit WinFrotz)

Alexander hat zwei Screenshots mit insgesamt vier konkreten Abweichungen von der WinFrotz-
Referenz markiert. **Stand nach der Kompass-Untersuchungs-Sitzung (Bugs #65/#66/#67, committed
`7e2943f`, gepusht; Bug #68, committed `db88607`, gepusht):** Alle vier Punkte sind jetzt
adressiert und geklaert. Punkte 2 und 4 sind vollstaendig geloest. Punkt 3 hat einen neuen,
eigenstaendigen Fund (Bug #66, Marge-Skalierung) UND eine harte Bestaetigung, dass der
verbleibende Rest-Fall KEIN verpasster Aufruf ist. **Punkt 1 (Kompass) -- die Kernursache wurde
per ZIL-Disassemblierung gefunden und behoben (Bug #68): der Kompass zeichnet jetzt zentriert
statt bei Spalte 0.** Eine anfangs vermutete separate Komposit-Frage (verstreut wirkender roter
Fleck) wurde noch in derselben Sitzung geklaert: kein Bug, sondern ein bewusst separat
positioniertes 9. Element (Bild 481) -- siehe Punkt 1s letzter Absatz.

1. **[VOLLSTAENDIG GELOEST -- Bug #68]** Header oben
   zu schmal, Kompass nicht zentriert.
   **Bug #61 gefixt:** `TerminalGraphicIO.FontPixelHeight` war `16`, sollte aber `8` sein --
   ZorkZeros Statuszeile positioniert ihre zwei Kopfzeilen (Raum-/Koenigreichsname vs.
   Moves:/Score:) nachweislich exakt 8 Roh-Einheiten auseinander (`rawRow=1` dann `rawRow=9`,
   per temporaerem `[RAWCURSOR]`-Trace bestaetigt) -- passend zum klassischen MCGA-320x200-
   Raster (200/25 Zeilen = 8px), fuer das dieses Spiel gebaut wurde. Mit `8` trennen sich beide
   Zeilen korrekt. **Live verifiziert** (SCREENDUMP): "Moves:"/"Score:" liegen jetzt auf einer
   eigenen zweiten Zeile statt von Raum-/Koenigreichsname ueberschrieben zu werden.

   **Bug #63 gefunden und gefixt (grosser Fortschritt):** `GraphicMachine.GetPictureDims`
   (Quelle fuer den `picture_data`-Opcode) lieferte dem Spiel die ROHEN, unskalierten Blorb/
   Reso-Bildmasse (z.B. 45x40 fuer den Kompass) statt der tatsaechlich gerenderten Device-
   Pixel-Groesse -- ein Spec-Verstoss unabhaengig von der Kompass-Frage (`picture_data` muss
   per Standard in denselben "Units" wie Fenstergeometrie/`set_cursor` antworten). **Beweis:**
   Nach dem Fix sprang die RECHTE SAEULE (`pic=498`) von `x=284` auf `x=850`. Beides erklaert
   sich exakt durch dieselbe Spielformel "Banner-Breite(via `picture_data`) minus Saeulen-
   Breite(via `picture_data`)": vorher `320-36=284` (native, unskalierte Werte), nachher
   `960-111=850` (jetzt korrekt geraetepixel-skalierte Werte). Das beweist zweifelsfrei: DAS
   SPIEL BERECHNET SEINE GRAFIK-LAYOUTS DYNAMISCH AUS `picture_data`. Fix: neue
   `IGraphicIO.ScalePictureSize(nativeW, nativeH)`-Methode (Default-Implementierung: no-op,
   fuer Hosts ohne echtes Pixelkonzept), in `TerminalGraphicIO` ueber dieselbe `PicPixelScale()`
   umgesetzt, die auch die tatsaechliche Bildgroesse beim Rendern skaliert (Bug #42); von
   `GraphicMachine.GetPictureDims` jetzt auf die aus dem Blorb gelesenen nativen Masse
   angewendet, bevor sie an den Opcode zurueckgehen.

   **Bug #64 (Folge-Fix, architektonisch, gruendlich mit vollem Testlauf verifiziert):** Weil
   `picture_data` jetzt Device-Pixel-Werte liefert, sendet das Spiel fuer DYNAMISCH berechnete
   Positionen (wie die rechte Saeule) jetzt auch Device-Pixel-Koordinaten. Die bisherige
   Positions-Umrechnung in `PositionCursor`/`ErasePictureArea` (`PicCellScale()`, ein separates
   Reso-Bildschirmbreiten-Verhaeltnis, seit Bug #42) haette `x=850` auf Spalte ~319 geschickt --
   weit ausserhalb des 120-Spalten-Terminals. Erkenntnis: Position (x/y bei `draw_picture`/
   `erase_picture`) teilt sich laut Standard 8.4.2 dieselbe "Units"-Raumeinheit wie `set_cursor`
   und Fenstergeometrie (beide NIE Reso-skaliert, nur ueber `FontPixelWidth`/`FontPixelHeight`
   umgerechnet) -- NUR die tatsaechliche BILDGROESSE (die PNG-Bytes selbst) ist Reso-bezogen.
   `PositionCursor`/`ErasePictureArea` rechnen Position jetzt genau wie `SetCursor` um (durch
   `FontPixelWidth`/`FontPixelHeight` teilen), nicht mehr ueber das separate Reso-Verhaeltnis.
   **323/323 Tests weiterhin gruen. Live verifiziert:** Der farbige Header-Bereich (Saeulen)
   erstreckt sich jetzt bis ca. 98% der Fensterbreite (vorher nur bis ~88%) -- die rechte Saeule
   sitzt jetzt deutlich naeher am tatsaechlichen rechten Rand, wie in der WinFrotz-Referenz.

   **Kompass selbst BLEIBT offen:** Trotz #63+#64 bewegte sich der Kompass nur von `(1,1)` auf
   `(2,2)` (ein winziger, wahrscheinlich zufaelliger Rundungs-Nebeneffekt, KEINE Zentrierung).
   Er zeichnet weiterhin bei Fenster-1-Spalte ~0, exakt wo "Banquet Hall"/"Moves:" stehen, und
   uebermalt diesen Text (bestaetigt per Sixel-vs-HalfBlock-A/B-Vergleich). Ausfuehrlich
   recherchiert (Z-Machine-Standard 8.7.3, Marnix Kloosters ausfuehrlichere Standard-Neufassung
   `zmach06e.pdf`, Frotz-Quellen, Windows-Frotz-Release-Notes, GitLab-Issue #216) sowie mehrere
   konkrete Experimente durchgefuehrt (Interpreter-Nummer 3 vs. 6 variiert -- Position
   unveraendert, aber Spielverhalten nachweislich zeitlich anders/laenger; deklarierte
   Bildschirmbreite auf 320 statt 960 gesetzt -- veraendert TEXT-Spalten dramatisch, aber NICHT
   die Kompass-Position). Ergebnis: Die Kompass-Position `x=1,y=1` scheint ein weitgehend
   HARDCODIERTER ZIL-Konstantwert zu sein, unabhaengig von Header-Feldern oder `picture_data`.
   **Bewusst NICHT weiter spekulativ gepatcht** (Projektprinzip: kein Fix ohne Trace-/
   Quellenbeleg). **Naechste Schritte fuer eine kuenftige Sitzung:**
   - ~~Pruefen, ob `Op_GetWindProp`/`get_wind_prop` ... falsche/unskalierte Werte liefert~~ --
     **ERLEDIGT, ausgeschlossen:** Per temporaerem `[WINDPROP]`-Trace bestaetigt, dass
     `get_wind_prop` fuer Fenster 1 oder 7 (Kompass/Saeulen) IN DIESER SZENE NIE aufgerufen
     wird -- nur Fenster 0 fragt (mehrfach) Properties ab. Scheidet als Ursache fuer die
     Kompass-Position damit aus.
   - **Nebenfund dabei:** Fenster 0 wird seit Bug #63/#64 jetzt ZUSAETZLICH dynamisch verschoben
     und verkleinert (`move_window win=0 y=2 x=2`, gefolgt von zwei `window_size`-Aufrufen auf
     `h=239 w=958` dann `h=232 w=958`) -- vermutlich eine Rahmen-/Randdicke-Berechnung, die durch
     die jetzt korrekten `picture_data`-Werte anders ausfaellt als vorher. **Das erklaert den
     Kompass-Sprung von `(1,1)` auf `(2,2)` plausibel als NEBENEFFEKT derselben (Fenster-0-
     bezogenen) Berechnung, NICHT als eigene Zentrierungsformel** -- das Wappen (`pic=2`, Fenster
     0) erbt dieselbe Verschiebung und zeichnet jetzt explizit bei `x=2,y=2` statt `x=1,y=1`,
     landet nach Umrechnung aber weiterhin rechnerisch bei Spalte 0 (Differenz 1->2 ist bei
     `FontPixelWidth=8` zu klein fuer einen Zellensprung) -- **d.h. TODO-Punkt 3 unten (Wappen-
     Einzug) bleibt trotzdem vermutlich ungeloest**, obwohl derselbe Mechanismus jetzt genauer
     verstanden ist. Nicht weiter verfolgt in dieser Sitzung.
   - Empfehlung fuer den naechsten Versuch (dieser Sitzung erfolgreich befolgt, s.u.): eher
     ZorkZeros ZIL-Bytecode um die `draw_picture pic=17`-Aufrufstelle herum disassemblieren, als
     weitere Header-Felder/Opcodes blind durchzuprobieren -- Interpreter-Nummer, deklarierte
     Bildschirmbreite UND `get_wind_prop` waren bereits konkret ausgeschlossen.

   **GELOEST (Bug #68, diese Sitzung) -- volle Befundkette:**
   1. `txd` aus `github.com/ecliptik/ztools` im Linux-Sandbox-Container geklont und gebaut
      (`gcc -O2 -o txd txd.c txio.c showverb.c infinfo.c symbols.c showobj.c getopt.c`),
      `ZorkZero.z6` mit `-n` (Adressen statt Labels) disassembliert.
   2. Reine Text-Suche nach den Kompass-Bildnummern (`17,10,11,20,13,22,15,24,481`) im
      Disassemblat blieb erfolglos -- keine dieser Zahlen taucht als Opcode-Literal auf.
   3. `ExecutionLoop.Op_DrawPicture` TEMPORAER instrumentiert (hinter `SKALD_DEBUG_TOKENISE`),
      um den PC beim `pic=17`-Aufruf zu loggen (ueber den bestehenden Instruktions-Trace-
      Ringpuffer, `_trace[(_traceIdx-1+TraceSize)%TraceSize].pc`). Live-Lauf ergab: alle 9
      Ebenen laufen ueber NUR DREI Adressen (`0x1be38`, `0x1be83`, `0x1be98` -- je 3-4 Ebenen
      pro Adresse, also Schleifen, keine 9 Einzel-Aufrufe).
   4. Mit `txd -n` an diesen Adressen nachgesehen: `1be83: DRAW_PICTURE L01,L06,L05` und
      `1be98: DRAW_PICTURE L02,L06,L05` -- L06 (y) und L05 (x) stammen aus
      `LOADW #6e3b,#00 -> L06` / `LOADW #6e3b,#01 -> L05` (bzw. `#70a5` Wort 4/5 im anderen
      Zweig) -- einer TABELLE in dynamischem Speicher, NICHT einem Opcode-Literal (deshalb war
      Schritt 2 erfolglos).
   5. Wo wird Tabelle `0x6e3b` beschrieben? Routine `1b890` (Fenster-1-Setup: `SET_WINDOW #01`,
      `SET_COLOUR`, dann genau das): `CALL_2N ec24 (#0183)` -- ruft eine kleine Hilfsroutine mit
      Bildnummer **#0183 = 387 (dezimal)** auf. Routine `ec24` macht `PICTURE_DATA L00,#6e3b`
      (schreibt Hoehe/Breite von Bild 387 in die Tabelle), dann `+1` auf beide Werte, zurueck-
      gespeichert in dieselbe Tabelle. **Bild 387 wird selbst NIE gezeichnet** -- es dient nur
      als Groessen-Lieferant fuer `picture_data`.
   6. Bild 387 direkt aus `ZorkZero.blb` gelesen (Python, IFF-Index von Hand geparst wie in
      Abschnitt 0.4): Chunk-ID ist **`Rect`**, NICHT `PNG `, mit 8-Byte-Body = deklarierte
      Breite 43, Hoehe 39. `Rect` ist ein regulaerer Blorb-Ressourcentyp: ein Platzhalter OHNE
      Bilddaten, nur eine deklarierte Groesse -- fuer genau diesen Anwendungsfall gedacht
      (ein Spiel will per `picture_data` eine Layout-Groesse abfragen, ohne dass der Blorb-
      Autor echte Pixel liefern muss).
   7. **Der eigentliche Bug:** `BlorbResourceMap.TryGetPictureDimensions` kannte nur `PNG `-
      Chunks -- sie versuchte IMMER `ReadPngDimensions` auf die Nutzlast anzuwenden. Deren
      eigene Laengenpruefung (braucht >=24 Bytes fuer einen echten IHDR-Chunk) verwarf den
      8-Byte-`Rect`-Body korrekterweise und lieferte `(0,0)` zurueck -- `ScalePictureSize`s
      `Math.Max(1, ...)`-Sicherheits-Clamp machte daraus danach ein entartetes `(1,1)`. Per
      TEMPORAERER Instrumentierung von `Op_PictureData` live bestaetigt:
      `[DBG picture_data] pic=387 dims=h=1 w=1`. Damit ist die komplette Kette lueckenlos vom
      Symptom (Kompass bei Spalte 0) bis zur Ursache (falsches `(1,1)` statt `(43,39)`) belegt.
   8. **Fix:** `TryGetPictureDimensions` erkennt jetzt `Rect`-Chunks (erste 4 Bytes == "Rect")
      und liest Breite/Hoehe direkt aus dem Chunk-Body, statt `ReadPngDimensions` aufzurufen.
      Damit fliesst die korrekte native Groesse (43,39) durch dieselbe `ScalePictureSize`-
      Pipeline wie jedes echte Bild. 3 neue Tests (`BlorbResourceMapTests`): `Rect`-Bild liefert
      deklarierte Groesse, kollabiert nie zu `(0,0)`/`(1,1)`, echte PNGs dekodieren weiterhin
      normal (Guard gegen falsch-positive `Rect`-Erkennung). **326/326 Tests gruen.**
   9. **Live verifiziert:** Der Kompass zeichnet nach dem Fix bei `target=(51,0)` fuer ALLE 8
      rotierenden Ebenen (vorher `(0,0)` bzw. `(1,1)`-abgeleitet) -- Screenshot zeigt ihn jetzt
      im Zentrum des Headers statt "Banquet Hall" zu ueberlagern. Deutliche, klar sichtbare
      Verbesserung.
   10. TEMPORAERE Instrumentierung (`Op_DrawPicture`-PC-Log, `Op_PictureData`-Werte-Log) nach
       Abschluss der Diagnose wieder ENTFERNT (war nur fuer diese eine Frage gedacht, nicht
       Teil des Fixes).

   **Nachtrag zur Komposit-Frage (dieselbe Sitzung, direkt im Anschluss geklaert -- deutlich
   entspannter als zunaechst vermutet):** Der im Screenshot sichtbare "verstreute rote Fleck"
   neben der Rosette ist KEIN Kompositions-Bug. Per Ground-Truth-Komposit (Technik aus Abschnitt
   0.4) auf die 9 extrahierten PNGs isoliert nachgestellt: Bild `481` (10x7px, opakes dunkelrotes
   Rechteck) fuegt sich NICHT in die Rosette ein, wenn man es an Position (0,0) mitkomponiert --
   es gehoert gar nicht dorthin. Frischer Trace bestaetigt: `481` zeichnet bei `x=574,y=17`,
   waehrend die anderen 8 Ebenen bei `x=415,y=2` liegen (voellig andere Aufrufstelle im ZIL-Code,
   `1be38: DRAW_PICTURE L00,L01,(SP)+` statt `L01/L02,L06,L05` -- eigene Berechnung, kein Bezug
   zur Rosetten-Tabelle). `481` ist also ein bewusst SEPARATES, kleines Element, das die
   Zeichenkette an einer anderen Stelle des Headers platziert (vermutlich eine Art Marker/
   Anzeige, Zweck nicht weiter untersucht) -- keine 9. Rosetten-Ebene im eigentlichen Sinn. Die
   Rosette selbst (die anderen 8 Ebenen, alle korrekt bei identischem `target=(51,0)`) zeigt im
   Screenshot das erwartete Cyan/Magenta/Grau-Farbmuster -- bei dieser kleinen Sixel-Aufloesung
   und 6-Stufen-Farbquantisierung naturgemaess nicht scharf/lesbar (die "W"/"E"/"S"-Buchstaben
   sind nicht erkennbar), aber strukturell korrekt zusammengesetzt. **Einschaetzung: kein weiterer
   Bug hier, sondern erwartbare Qualitaetsgrenze der Sixel-Kompression bei einem derart kleinen
   Zielbereich** -- nicht weiter verfolgt. Falls Alexander beim naechsten Live-Test findet, dass
   die Rosette störender unscharf ist als hier eingeschaetzt, waere `sixelColorLevels` (aktuell 6,
   `config.json`) oder eine hoehere Zielaufloesung fuer kleine Icons ein moeglicher Ansatzpunkt --
   aber nur mit frischem Bild-Vergleich, nicht spekulativ.
2. **[VOLLSTAENDIG GELOEST]** Header fehlt links Ort/Moves, rechts Flatheadia/Score. War
   teilweise Folge von Punkt 1 (#61-Fix behoben) UND eines separaten, unabhaengigen Bugs:
   **Bug #62** -- `TerminalGraphicIO.SetCursor` pruefte `column < 0` ERST NACH der Division
   durch `FontPixelWidth`. Trunkierende Ganzzahldivision rundet kleine negative Rohwerte
   (Betrag < `FontPixelWidth`, z.B. `-7` bei `FontPixelWidth=8`) auf exakt `0` -- das Vorzeichen,
   das die Bug-#39-Rechtsbuendig-Konvention ausloest, ging dabei verloren. Die einstellige
   Score-Ziffer landete dadurch bei Spalte 0 (ueberschrieb "Moves:"), statt rechtsbuendig neben
   "Score:" zu erscheinen. **Fix:** Vorzeichen wird jetzt am Rohwert VOR der Division prueft
   (`columnWasNegative`-Flag), nicht am bereits konvertierten Wert. **Live verifiziert:**
   "Score:  0" erscheint jetzt korrekt rechtsbuendig.

   **Bug #65 gefunden und gefixt (schliesst diesen Punkt vollstaendig ab):** Der verbleibende
   Rest-Defekt war NICHT der Kompass-Ueberdruck (wie hier zuvor vermutet), sondern ein
   eigenstaendiger Off-by-One in genau derselben Rechtsbuendig-Formel: `column = Math.Max(1,
   width + column + 1)` -- das ueberzaehlige `+ 1` schickte JEDE rechtsbuendige Zielspalte eine
   Spalte zu weit rechts. Bei einem einzelnen Zeichen (Score-Ziffer) rettete `ClampToBuffer` das
   Ergebnis zufaellig (klemmt auf die letzte gueltige Spalte zurueck) -- bei "Flatheadia" (10
   Zeichen, Fenster-1-Breite 120 Spalten) reichte das nicht mehr: per `SKALD_IO_TRACE`
   nachgewiesen loeste die Formel Spalte 111 (0-basiert) auf, `111+10=121` > `119` (letzte
   gueltige Spalte) -- die "WriteStyledTracked WRAP"-Logik schickte die kompletten 10 Zeichen
   auf Fenster 1s ZWEITE Zeile (Spalte 0-9), wo sie kurz darauf durch die "Moves:"-Ziffer-
   Auffrisch-Logik (Leerzeichen-Padding + neue Ziffer) teilweise ueberschrieben wurden --
   Ergebnis: das beobachtete "Flathead0" statt "Moves:  0". Fix: das `+ 1` entfernt (passt jetzt
   exakt zur eigenen Kommentar-Beschreibung "N Einheiten vom rechten Rand" = Spalte
   `width - N`, nicht `width - N + 1`). **Live verifiziert per frischem SCREENDUMP:** beide
   Header-Zeilen jetzt vollstaendig korrekt ("Banquet Hall" .. "Flatheadia" auf Zeile 1,
   "Moves:  0" .. "Score:   0" auf Zeile 2, keine Ueberlappung/kein Wrap mehr). Committed/
   gepusht als Teil von `7e2943f`. Der Kompass selbst (Punkt 1) bleibt unabhaengig davon offen
   -- er ueberzeichnet den jetzt korrekten Header weiterhin visuell per Sixel (siehe Punkt 1).
3. **[MARGE-SKALIERUNG JETZT KORREKT (Bug #66); Wappen-Rest-Fall bestaetigt architektonisch,
   NICHT durch einen verpassten Aufruf]** Grafiken (Wappen, Mini-Icon) nicht neben der linken
   Saeule; Text nicht zwischen beiden Saeulen eingefasst. **Ursache gefunden und gefixt (Commits
   `d3db6f6`):** `WindowManager.SetMargins`/`LeftMargin`/`RightMargin` wurden im Core getrackt,
   aber NIRGENDS in `TerminalGraphicIO.cs` gelesen/angewendet. Per Debug-Log bestaetigt: das
   Spiel ruft `set_margins` (EXT 0x08) fuer Fenster 0 auf (`left=64`, spaeter `left=48`, jeweils
   in Reso-relativen Pixeln wie bei `draw_picture`s x/y, NICHT bereits in echten Terminal-Pixeln
   -- zweiter Fix-Durchgang noetig, erster Versuch hatte die Reso-Skalierung vergessen). Jetzt
   werden `GetWindowOrigin`/`GetEffectiveWidth`/`AfterLineBreak` fuer Fenster 0 margin-bewusst.
   Live verifiziert: Raumicon (`pic=216`) UND der gesamte nachfolgende Text landen jetzt korrekt
   bei Spalte ~24 (vorher 0).

   **Bug #66 gefunden und gefixt (diese Sitzung -- die "Reso-relative Pixel"-Annahme direkt
   oben war selbst der naechste Bug):** Nach Bug #64 steht fest, dass Fenstergeometrie-Werte
   (Fenster-Ursprung/-Groesse, `set_cursor`) NIE Reso-skaliert sind, nur ueber
   `FontPixelWidth`/`FontPixelHeight` umgerechnet werden -- NUR die tatsaechliche Bildgroesse
   ist Reso-bezogen (siehe Punkt 1s Bug-#64-Eintrag). `GetWindowLeftMarginCells`/
   `GetWindowRightMarginCells` (oben beschrieben, aus der Zeit VOR dieser Erkenntnis) nutzten
   aber weiterhin `PicCellScale()` (Reso-Verhaeltnis, Faktor 0.375 in dieser Sitzung) statt
   `/FontPixelWidth` (Faktor 0.125) -- jede Marge kam dadurch exakt 3x zu gross heraus. Per
   frischem `SKALD_IO_TRACE` nachgewiesen: `left=136` (Geraetepixel-Einheiten) loeste ueber
   `PicCellScale` faelschlich 51 Zellen auf (`136*0.375=51`), korrekt waeren `136/8=17`
   gewesen; `left=72` ergab 27 statt korrekt 9. Das erklaert auch die vorherige Beobachtung
   "Spalte ~24" nur ungefaehr -- der tatsaechliche (damals falsche) Wert war naeher an 51 als
   an 24, die alte Doku-Zahl war selbst nur eine grobe Schaetzung. **Fix:** beide Methoden auf
   `/(double)FontPixelWidth` umgestellt, exakt wie `GetWindowOrigin`/`GetWindowWidth`. **Live
   verifiziert per Trace:** `origin=(0,17)` fuer `pic=216` (vorher `(0,51)`), exakt passend zu
   `136/8`. Per Screenshot-Vergleich sitzt das Raumicon jetzt sichtbar naeher am Rand, deutlich
   naeher an der WinFrotz-Referenz als vorher.

   **Bekannter Rest-Fall (Wappen-Einzug) -- Ursache jetzt eingegrenzt, Fix bewusst
   zurückgestellt:** Das ALLERERSTE Bild (Wappen `pic=2`) zeichnet weiterhin BEVOR das Spiel
   den ersten `set_margins`-Aufruf macht (`PositionCursor` zeigt `origin=(0,0)` fuer das Wappen,
   `origin=(0,17)` -- nach Bug-#66-Fix -- fuer `pic=216` kurz danach). **Per
   `SKALD_DEBUG_TOKENISE=1` diese Sitzung zweifelsfrei geklaert:** es gibt in diesem ganzen Lauf
   GENAU ZWEI `set_margins`-Aufrufe fuer Fenster 0 (`left=136` dann `left=72`), und BEIDE liegen
   NACH `draw_picture(pic=2)` im Opcode-Strom -- es gibt KEINEN fruheren, von Skald verpassten
   Aufruf (Hypothese (a) aus fruheheren Sitzungen damit definitiv ausgeschlossen). Das Spiel
   selbst zeichnet das Wappen also VOR dem Festlegen der Marge -- eine echte Opcode-Reihenfolge,
   kein Skald-Bug im Sinne einer verpassten Verarbeitung. Ein Fix braeuchte entweder einen
   GERATENEN Default-Wert fuer die Marge vor dem ersten `set_margins` (widerspraeche dem
   Projektprinzip "kein Fix ohne Beleg", da kein Trace-Wert diesen Default vorgibt) oder eine
   architektonische Aenderung zu einem gepufferten/verzoegerten Rendering-Modell fuer Fenster 0
   (aktuell zeichnet Skald jeden Opcode sofort inkrementell, waehrend WinFrotz das Wappen
   vermutlich erst zeichnet, nachdem die Marge fuer das ganze "Update" bereits feststeht) --
   letzteres ist ein deutlich groesserer Eingriff mit Regressionsrisiko fuer die inzwischen gut
   funktionierende inkrementelle Darstellung. **Bewusst nicht gefixt in dieser Sitzung**, aber
   die Groesse der Abweichung ist jetzt durch Bug #66 stark reduziert (Wappen bei Spalte 0,
   Rest bei Spalte 17 statt vorher 51 -- ein viel kleinerer, wenn auch weiterhin sichtbarer
   Sprung).
4. **[GELOEST -- Bug #67]** Hintergrund dunkel statt hell wie Referenz.
   Per Pixel-Analyse der WinFrotz-Referenz bestaetigt: dortiger Hintergrund ist helles Grau
   (per Sub-Pixel-Sampling dieser Sitzung praezisiert: ~182,182,182), Skalds Hintergrund kam
   aus dem Theme `"default"` (`config.default.json`, `#1A1A1A`, fast schwarz). **Geklaert:**
   Dies ist eine REINE Skald-Theme-Wahl, NICHT vom Spiel vorgegeben -- Header-Bytes 0x2C/0x2D
   (Default-Hinter-/Vordergrundfarbe) werden laut Z-Machine-Standard 11.1.3.2 VOM INTERPRETER
   GESCHRIEBEN (um dem Spiel seine Standardfarben mitzuteilen), nicht vom Spiel gelesen/
   vorgegeben -- es gibt also keine "ZorkZero-eigene Farbvorgabe", die Skald ignorieren
   koennte.

   **Fix (Bug #67, diese Sitzung):** Neue `protected virtual (string fg, string bg)
   GetEffectiveThemeColors()`-Hook-Methode in `TerminalIO` (v3-5-Verhalten unveraendert --
   liefert weiterhin nur `TerminalApp.GetThemeColors(_config.Theme)`), aufgerufen aus dem
   `TerminalIO`-Konstruktor statt des direkten `TerminalApp.GetThemeColors`-Aufrufs (sicher
   trotz virtuellem Aufruf aus dem Konstruktor: liest nur `_config`, das eine Zeile davor
   bereits zugewiesen wird, kein Subklassen-Feld). `TerminalGraphicIO` ueberschreibt sie:
   liefert `("#1A1A1A", "#B6B6B6")` NUR wenn `config.Theme=="default"` (unveraendert), sonst
   `base.GetEffectiveThemeColors()` -- eine explizite Theme-Wahl des Nutzers (z.B. "amber",
   "green", "solarized") bleibt also unangetastet, auch fuer v6-Sitzungen. `#1A1A1A` als neuer
   Vordergrund ist bewusst das alte Standard-Hintergrund-Hex wiederverwendet -- dunkel und gut
   lesbar auf dem neuen hellen Hintergrund. **Live verifiziert:** Mit `config.Theme` temporaer
   auf `"default"` gesetzt (danach exakt zurueckgesetzt auf den vorgefundenen Wert `"green"`)
   zeigt ein frischer Screenshot jetzt den hellgrauen Hintergrund passend zur WinFrotz-Referenz;
   Saeulen und Text klar lesbar, deutlich naeher an der Referenz als vorher. Committed/gepusht
   als Teil von `7e2943f`.

**Diagnose-Technik dieser Sitzung (neu etabliert):** Live-Vergleich von Sixel- vs. HalfBlock-
Rendering (`--graphics halfBlock`) fuer dasselbe Bild/dieselbe Szene deckt Positionierungs-
Ueberlappungen viel klarer auf als Sixel allein, weil HalfBlock-Zellen (`▄`) im
`SCREENDUMP`-Text-Dump SICHTBAR sind (Sixel-Bytes dagegen nicht, da sie am Zeichenpuffer
vorbei direkt Pixel zeichnen) -- so liess sich zweifelsfrei zeigen, dass der Kompass exakt
denselben Zellbereich wie "Banquet Hall"/"Moves:" beansprucht.

---


---

## Fruehere WinFrotz-Vergleichsrunde 2 (vollstaendige Fassung von Abschnitt 0.2c, laengst ueberholt/abgearbeitet)

### 0.2c ZWEITE WinFrotz-Vergleichsrunde (7 Punkte) -- VERBINDLICHE ARBEITSMETHODE

**0.2d NACHTRAG -- DRITTE Rueckmeldung von Alexander (eigener interaktiver Test, NACH Bug
#69/#70/#71), aendert die Untersuchungsrichtung grundlegend:**

1. Bereits bekannte Punkte erneut bestaetigt (Top-Banner-Breite, Kompass) -- **KRITISCHE
   ERKENNTNIS, warum:** Alexander testet interaktiv (tippt Befehle ein). Meine gesamte
   bisherige Verifikation lief ausschliesslich auf dem STATISCHEN Anfangsbildschirm (Moves: 0,
   VOR jeder Eingabe) -- ich habe NIE geprueft, was nach einer Eingabe passiert. Punkt 5 unten
   erklaert vermutlich genau das: Banner/Saeulen scrollen bei Eingabe weg und werden nicht neu
   gezeichnet, sodass "bekannte, bereits gefixte" Symptome nach der ersten Eingabe wieder
   auftreten (oder nie weg waren, weil die Redraw-Logik einen ANDEREN, ungefixten Codepfad
   nimmt als der initiale Draw).
2. **NEU:** Saeulen setzen nicht direkt unterhalb des Top-Banners an, sondern im UNTEREN
   Bereich INNERHALB des Banners (Y-Positionierung falsch, nicht nur Hoehe).
3. **NEU:** Banquet-Hall-Icon jetzt gestreckt in die ANDERE Richtung (hoeher als breit) --
   vermutlich eine UEBERKORREKTUR durch Bug #71s hartcodierten Faktor `19.0/8`. Diese Zahl war
   eine Messung aus MEINEM EIGENEN automatisierten Testfenster (`wt.exe new-tab`), NICHT eine
   Eigenschaft des Terminals generell -- Alexanders echtes Terminal ("pwsh in Skald" oder
   wie auch immer aktuell benannt) kann eine ANDERE Schriftgroesse konfiguriert haben. Ein
   hartcodierter Schaetzwert ist damit grundsaetzlich fragil und umgebungsabhaengig -- **muss
   durch eine ECHTE Abfrage der Font-Pixelgroesse ersetzt werden** (Windows Console API
   `GetCurrentConsoleFontEx` liefert `dwFontSize.X`/`.Y` direkt), statt eine Konstante zu raten.
4. **NEU:** Textfarbe (dunkel/schwarz) und Hintergrundfarbe der Textausgabe (weiss/hell) passen
   nicht zum allgemeinen Konsolen-Hintergrund (schwarz) -- klingt nach demselben "fleckigen"
   Erscheinungsbild, das schon im allerersten Alexander-Screenshot dieser Baustelle auffiel
   (helle Bloecke nur hinter tatsaechlich geschriebenem Text, Rest der Konsole schwarz). Noch
   nicht untersucht, ob das mit Bug #67s Theme-Logik zusammenhaengt oder ein eigenstaendiges,
   davon unabhaengiges Problem in `WriteStyled`/`ApplyThemeAnsi` ist.
5. **NEU, potenziell am wichtigsten:** Bei Texteingabe wandert die Grafikdarstellung von
   Top-Banner UND Saeulen nach oben aus der sichtbaren Konsole heraus und wird NICHT an
   derselben Position neu gezeichnet. Das ist ein INTERAKTIVES Verhalten (Scroll-Verhalten bei
   neuem Text/Spielerinput), das durch KEINEN meiner bisherigen statischen Screenshots (immer
   Moves: 0, vor jeder Eingabe) je haette auffallen koennen. Zusammenhang mit Bug #37s
   `_screenTopRow`-Pinning-Mechanismus fuer Fenster 1 wahrscheinlich, aber Fenster 7
   (Banner/Saeulen) ist davon eventuell nicht abgedeckt.

**Konsequenz fuer die Arbeitsmethode:** Ab sofort IMMER auch NACH mindestens einer Test-Eingabe
(z.B. "look" oder eine Richtung ueber den Automation-Socket) pruefen, nicht nur den
Anfangsbildschirm -- der initiale Zustand ist nur die HALBE Verifikation.

**Bug #72 (R2-5-Ueberkorrektur) -- gefixt:** Bug #71s hartcodierte `19.0` fuer die reale
Zeilenhoehe war eine Messung aus MEINEM EIGENEN `wt.exe`-Testfenster, keine allgemeine
Terminal-Eigenschaft. Versucht, dies durch eine ECHTE Abfrage zu ersetzen:
`GetRealFontPixelSize()` ruft `GetCurrentConsoleFontEx` (Win32) per P/Invoke auf. **Ergebnis:**
Die API liefert unter Windows Terminal/ConPTY KEINEN brauchbaren Wert (bekannte Einschraenkung --
ConPTY hat keinen "echten" Konsolen-Font im klassischen Sinne, das Rendering macht das Terminal
selbst). Fallback (fest 9x19px) greift dadurch praktisch immer. **Trotzdem eine Verbesserung:**
Jetzt wird auch die BREITE mit gestreckt (vorher nur Hoehe) -- das gleicht die vorherige
Ueberkorrektur (Icons zu hoch statt zu breit) aus, da beide Dimensionen jetzt proportional
behandelt werden statt nur einer. **326/326 Tests gruen. Live verifiziert:** Wappen-/Raumicon-
Seitenverhaeltnis sichtbar ausgeglichener. **Bekannte Einschraenkung, die bestehen bleibt:** Der
Fallback-Wert (9x19) ist IMMER NOCH ein Schaetzwert, keine Messung von Alexanders tatsaechlichem
Terminal -- falls das Seitenverhaeltnis fuer Alexander noch spuerbar daneben liegt, braucht es
einen konfigurierbaren Override (z.B. `SKALD_REAL_FONT_WIDTH_PX`/`_HEIGHT_PX` Env-Vars oder ein
neues `config.json`-Feld), NOCH NICHT implementiert -- erst mit konkretem Beleg vom tatsaechlich
benutzten Terminal, nicht spekulativ.

**NEU UND WICHTIG -- Bug #73 (Punkt 5, Grafiken verschwinden bei Eingabe) -- GEFIXT nach
mehreren Iterationen, live ueber drei aufeinanderfolgende Eingaben verifiziert:**

Zweiteilige Loesung, beide Teile noetig:

1. **DECSTBM-Scroll-Region** (`ApplyWindowLayout`): `\x1b[{top};{bottom}r` beschraenkt, welche
   Zeilen ueberhaupt auf "Scroll bei Ueberlauf" reagieren -- Textueberlauf in Fenster 0 scrollt
   dadurch NUR innerhalb Fenster 0s eigener Zeilen, alles darueber ist strukturell dagegen
   immun. Funktioniert PERFEKT fuer den Banner + Kompass (volle Zeilenbreite, komplett oberhalb
   von Fenster 0). **Reicht ABER NICHT fuer die Saeulen** -- die sind zwar links/rechts
   "neben" dem Text, liegen aber in DENSELBEN Zeilen wie der scrollende Fliesstext (nur andere
   Spalten). VT100-Scroll-Regionen sind IMMER zeilenweise (volle Breite), es gibt keine
   spaltenweise Ausnahme -- die Saeulen scrollten dadurch trotzdem weg, obwohl sie "nur am Rand"
   stehen.
2. **`BeforeBlockingRead()`-Hook** (neue `protected virtual` Methode in `TerminalIO`, aufgerufen
   aus `ReadLineAsync`/`ReadCharAsync` direkt vor dem Blockieren auf Spielereingabe -- also genau
   dann, wenn der Mensch den Prompt anschaut und gleich tippt): `TerminalGraphicIO` ueberschreibt
   sie und zeichnet Fenster 7s Inhalte neu. **Wichtige Erkenntnis unterwegs:** `_windowBuffers`
   (das bestehende Compositing-System) ist fuer UEBERLAPPENDE Ebenen an DERSELBEN Position
   gedacht (z.B. die 9 Kompass-Layer) und merkt sich pro Fenster nur das ZULETZT gezeichnete
   Bild -- fuer Fenster 7 (Banner + zwei RAEUMLICH GETRENNTE Saeulen) reicht das nicht, es haette
   beim Neuzeichnen nur die zuletzt gezeichnete Saeule zurueckgeliefert (genau das erste
   Testergebnis dieser Iteration: nur die rechte Saeule kam zurueck). Fix: neue, EIGENSTAENDIGE
   `_window7History`-Liste, die JEDEN `DrawPicture`-Aufruf fuer Fenster 7 sammelt (nicht nur den
   letzten), per `_isReplayingWindow7`-Flag gegen rekursives Selbst-Anhaengen waehrend der
   Wiedergabe abgesichert. **Zweite Erkenntnis unterwegs:** Nicht die GESAMTE Historie sollte
   wiedergegeben werden -- der Banner (`pic=5`) beginnt bei Zeile 0 und ist bereits vollstaendig
   von DECSTBM geschuetzt; ihn TROTZDEM neu zu zeichnen uebermalt Fenster 1s Statustext
   ("Banquet Hall"/"Moves:"/etc.), der NACH dem Banner gezeichnet wird und optisch darauf liegt
   -- das Neuzeichnen des Banners allein bringt den Text nicht zurueck. Fix: nur Eintraege
   wiedergeben, deren START-Zeile bei oder unterhalb der Scroll-Grenze liegt (`startRow < top`
   -> ueberspringen) -- die Saeulen (Start Zeile 5) werden erfasst, der Banner (Start Zeile 0)
   nicht.

**326/326 Tests gruen. Live verifiziert ueber DREI aufeinanderfolgende Eingaben** ("look",
"wait", "inventory" per Automation-Socket): Banner, "Banquet Hall"/"Moves: 3"/"Flatheadia"/
"Score: 0" UND beide Saeulen bleiben durchgehend sichtbar, keine der drei Eingaben liess
irgendetwas verschwinden.

**Bekannter Rest-Befund nach diesem Fix (verbindet sich mit dem bereits dokumentierten R2-4):**
Jetzt, da beide Saeulen durchgehend ueber viele Zeilen bestehen bleiben, ist deutlicher sichtbar,
dass Fliesstext teilweise BIS AN bzw. LEICHT IN die Saeulen hineinreicht (abgeschnittene
Zeilenenden an beiden Raendern erkennbar). Das ist dasselbe, bereits unter R2-4 dokumentierte
Fehlen eines rechten (und jetzt sichtbar auch linken) Randabstands -- durch diesen Fix nicht neu
entstanden, aber jetzt durchgaengiger sichtbar, weil die Saeulen vorher gar nicht bis in diese
Zeilen bestanden. Naechster Schritt: R2-4 wie bereits dokumentiert angehen (Fenster-0-Breite vs.
volle Konsolenbreite pruefen, oder symmetrischer Rand -- mit Beleg, nicht spekulativ).

**Noch nicht untersucht (Punkt 2 und 4 aus 0.2d):** Saeulen-Y-Position (setzen innerhalb des
Banners an statt direkt darunter -- per Crop bestaetigt: Fenster-7-Bild `pic=497`/`498` startet
bei Row 5, waehrend Banner (`pic=5`, `rowsOccupied=6`) bis Row 5 reicht -- ein Zeilen-Ueberlapp,
vermutlich zu klein, um den beobachteten SUBSTANZIELLEN visuellen Ueberlapp allein zu erklaeren,
braucht weitere Untersuchung); Textfarben-Diskrepanz (dunkler Text/heller Hintergrund der
Textausgabe vs. schwarzer allgemeiner Konsolenhintergrund -- noch nicht untersucht, ob mit Bug
#67 zusammenhaengend oder eigenstaendig).

---

**Alexander hat nach Abschluss von 0.2b einen frischen Skald-Screenshot (eigene interaktive
Sitzung, Fenstertitel "pwsh in Skald" -- NICHT einer meiner automatisierten `wt.exe`-Testlaeufe)
gegen dieselbe WinFrotz-Referenz gehalten und sieben konkrete, harte Abweichungen benannt. Der
Skald-Screenshot dieser Runde sieht DEUTLICH schlechter aus als die eigenen Verifikations-
Screenshots der 0.2b-Sitzung (dunkler/schwarzer statt hellgrauer Hintergrund, fleckige graue
Bloecke nur hinter tatsaechlich geschriebenem Text, Saeulen zu kurz, Banner luecknehaft) --
**erste Arbeitshypothese, NICHT bestaetigt:** `config.json`s `theme` stand zum Zeitpunkt dieses
Screenshots vermutlich wieder auf `"green"` (nicht `"default"`) und/oder es lief ein anderer
Build/Startweg als in meinen eigenen Tests -- muss zuerst per frischem, kontrolliertem
Screenshot-Vergleich bestaetigt oder verworfen werden, NICHT einfach angenommen.

**VERBINDLICHE ARBEITSMETHODE fuer diese Liste (von Alexander explizit vorgegeben -- gilt fuer
alle 7 Punkte unten UND fuer jede kuenftige Runde dieser Art, damit wir nicht in endlosen
Einzel-Korrekturrunden landen, die nie zusammen funktionieren):**
1. Die Punkte werden EINZELN, der Reihe nach abgearbeitet.
2. Nach JEDEM einzelnen Fix: ECHTER Screenshot (kein Text-/Trace-Ersatz) gegen die WinFrotz-
   Referenz visuell vergleichen.
3. Wenn ein EINZELNER Punkt visuell bestaetigt ist: **NICHT als geloest/erledigt markieren.**
   Weiterhin als offen fuehren (Checkbox/Status bleibt "offen"), aber mit dem naechsten Punkt
   fortfahren.
4. Diesen Zyklus (fixen -> visuell pruefen -> offen lassen -> naechster Punkt) fuer alle 7
   Punkte wiederholen.
5. **Erst wenn ALLE 7 Punkte GEMEINSAM in ein und demselben finalen Screenshot gegen die
   Referenz bestaetigt werden koennen, gilt die gesamte Liste als abgeschlossen** -- dann erst
   duerfen einzelne Punkte als geloest markiert/geschlossen werden.
6. Grund: einzelne Fixes koennen sich gegenseitig ins Gehege kommen (z.B. Marge-Fix vs.
   Hintergrund-Fix vs. Fenstergroessen-Fix) -- nur eine GEMEINSAME Abschlussverifikation
   verhindert, dass Punkt 5 durch den Fix von Punkt 2 wieder kaputtgeht, ohne dass es auffaellt.

**Die 7 Punkte (Alexander, Screenshot-Vergleich Runde 2, Status: alle offen):**

| # | Punkt | Status |
|---|---|---|
| R2-1 | Top-Banner wird falsch dargestellt, nicht ueber die volle Breite | **visuell bestaetigt gefixt** (Bug #69), bleibt offen bis Gesamtabnahme |
| R2-2 | Kompass in falschen Farben | diagnostiziert (Ausrichtungsproblem, nicht reine Farbfrage), NICHT gefixt |
| R2-3 | Saeulen links/rechts erstrecken sich nicht ueber die volle Hoehe | **visuell bestaetigt gefixt** (Bug #71), bleibt offen bis Gesamtabnahme |
| R2-4 | Textausgabe/Eingabe wird nicht zwischen die Saeulen eingepasst, sondern ueberschreibt sie | **rechte Seite gefixt (Bug #74), bestaetigt.** Linke Seite zeigt einen NEUEN, separaten Befund (s.u.) -- Punkt bleibt insgesamt offen |
| R2-5 | Die zwei Inline-Grafiken (grosses "A", Banquet-Hall-Icon) sind gestreckt, falsches Seitenverhaeltnis | **visuell bestaetigt gefixt** (Bug #71, selbe Ursache/selber Fix wie R2-3), bleibt offen bis Gesamtabnahme |
| R2-6 | Linke Kopfzeilen-Angaben (Raum/Moves) fehlen | sichtbar korrekt, NICHT durch Bug #71 zerstoert -- vermutlich reiner Folgeeffekt von R2-1, noch NICHT eigenstaendig als geloest zu werten |
| R2-7 | Rechte Kopfzeilen-Angaben (Flatheadia/Score) fehlen | dito R2-6 |

**Bug #71 (R2-3/R2-5) -- gefixt, KEINE Regression bei R2-6/R2-7 (anders als der erste,
verworfene Versuch):** Root cause wie zuvor vermutet -- Bilder werden nur gegen die LOGISCHE
`FontPixelHeight=8`-Konvention skaliert, nicht gegen die REALE Zeilenhoehe des Terminals
(gemessen ~19px/Zeile). Der ENTSCHEIDENDE Unterschied zum verworfenen ersten Versuch: diesmal
wird `rowsOccupied` (Cursor-Vorschub) weiterhin aus der UNGESTRECKTEN, logischen Bildhoehe
berechnet (`src.Height`) -- NUR eine separate Kopie (`renderImg`), die ausschliesslich fuer die
tatsaechlichen Sixel-Bytes verwendet wird, wird auf `rowsOccupied * 19px` hochskaliert. Cursor-
Vorschub und sichtbare Bildgroesse teilen sich damit `rowsOccupied` als gemeinsame Zellen-Zahl,
statt dass die Bild-Streckung versehentlich in die Vorschub-Berechnung mit einfliesst (das war
der Fehler im ersten Versuch: dort wurde `rowsOccupied` aus der BEREITS gestreckten Hoehe
berechnet, was den Vorschub um denselben Faktor ~2,4x zu weit trieb und den Header aus dem
sichtbaren Bereich schob). Breite bleibt unveraendert (naeher an korrekt, ~9,3px/Spalte
gemessen vs. angenommene 8, und Spalten-Vorschub haengt ohnehin nicht von dieser Methode ab).
**326/326 Tests gruen. Live verifiziert per Trace + Screenshot:** Saeulen jetzt `rowsOccupied=25`
(vorher 13), reale Bildhoehe 475px (25*19), beginnend bei Zeile 5 -> endet exakt bei Zeile 30 --
erreicht den unteren Bildschirmrand. Wappen-Icon jetzt sichtbar quadratisch (~1,07:1 statt
vorher ~1,78:1 gemessen). "Banquet Hall"/"Flatheadia" weiterhin oben sichtbar, keine
Verschiebung.

**R2-2 -- weiterhin nur diagnostiziert, nicht gefixt:** siehe vorherige Notiz -- `pic=5`s
eingebautes Medaillon und das 9-Ebenen-Overlay sitzen sichtbar nebeneinander statt uebereinander.
Durch den Bug-#71-Fix jetzt BEIDE groesser/deutlicher sichtbar, aber der Versatz selbst
unveraendert. Braucht weitere ZIL-Analyse.

**Bug #74 (R2-4) -- rechte Seite gefixt, bestaetigt; NEUER Befund auf der linken Seite:**
Nach Bug #73 (Saeulen bestehen jetzt dauerhaft) klar sichtbar per Pixel-Crop: Fliesstext stiess
in mehreren Zeilen direkt an die rechte Saeule, ohne sichtbaren Randabstand. Per
`SKALD_DEBUG_TOKENISE` bereits frueher bestaetigt: das Spiel ruft `set_margins` immer mit
`right=0` auf -- `GetWindowRightMarginCells` gibt also korrekterweise 0 zurueck, kein Bug dort.
**Ursache gefunden:** `GetEffectiveWidth()` berechnete die verfuegbare Breite als
`ScreenWidth`(120 Spalten, volle Konsole) minus Rand -- IGNORIERTE dabei komplett, dass das
Spiel Fenster 0 selbst ueber `window_size`/`move_window` auf eine SCHMALERE, die Saeulen
beruecksichtigende Breite deklariert (Trace: `X=130 W=702` Geraetepixel = Spalten ~16 bis ~103,
passt fast exakt zwischen beide Saeulen). Da der rechte Rand IMMER 0 ist, durfte Text bis Spalte
120 laufen -- mitten in die rechte Saeule hinein. **Fix:** neue `GetWindowDeclaredRightEdgeCol(0)`
liest Fenster 0s eigene deklarierte rechte Kante direkt aus `_layout` (`(X-1)/FontPixelWidth +
Width/FontPixelWidth`); `GetEffectiveWidth` nimmt jetzt das ENGERE der beiden Werte (Rand-basiert
vs. Fenster-eigene Deklaration). **326/326 Tests gruen. Live verifiziert ueber drei Eingaben:**
rechter Randabstand jetzt durchgehend sauber, Text endet klar vor der rechten Saeule.

**NEUER Befund (noch NICHT untersucht):** Nach diesem Fix faellt auf der LINKEN Seite ein
separates Problem auf -- mehrere umgebrochene Zeilen fehlen ihre ersten 2-3 Buchstaben (z.B.
"e kingdom..." statt "the kingdom...", "rap of parchment" statt "scrap of parchment", "u are
carrying" statt "You are carrying"), als wuerden sie teilweise hinter der linken Saeule
verschwinden. Nicht eindeutig, ob dies durch den Bug-#74-Fix neu sichtbar wurde oder schon
vorher bestand (nicht gezielt genug geprueft) -- wirkt nach einem `AfterLineBreak`/
Wortumbruch-Problem, bei dem manche (aber nicht alle) umgebrochenen Zeilen den linken Rand
nicht korrekt bekommen. Braucht eigene Trace-Untersuchung (SetCursor/Print-Zeilen fuer die
betroffenen umgebrochenen Zeilen vergleichen mit denen, die korrekt eingerueckt sind) -- NICHT
spekulativ gefixt.

**Bug #69 (R2-1) -- gefixt (bleibt bestehen, nicht zurueckgerollt):** `RenderSixel`/
`RenderHalfBlock` reservierten `Console.WindowWidth - 2` bzw. `-2` Zeilen als Sicherheitsspanne,
BEVOR das Downscale-Budget berechnet wird. ZorkZeros Fenster-7-Banner (`pic=5`, nativ 320x34
Reso-Einheiten) ist ABSICHTLICH exakt bildschirmbreit -- nach Reso-Skalierung genau
`Console.WindowWidth * FontPixelWidth` Geraetepixel breit. Mit der "-2"-Reserve war
`maxPxWidth` 16px KLEINER als das (Trace bei WindowWidth=120: `maxPxWidth=944` vs.
Banner-Breite `960`) -- knapp genug, um den "zu breit, 2x runterskalieren"-Zweig auszuloesen
(bestaetigt: `RenderSixel 480x21px` statt der erwarteten `960x41px`). **Fix:** die "-2"-Reserve
in `RenderSixel` entfernt (`RenderHalfBlock` ist strukturell anders (spaltenbasiert) und noch
nicht angepasst -- nicht der aktive Pfad in dieser Sixel-Testsitzung, fuer eine kuenftige
Sitzung vorgemerkt). **326/326 Tests gruen. Live verifiziert:** Banner jetzt durchgehend ueber
die volle Breite; "Banquet Hall"/"Moves:" links und "Flatheadia"/"Score:" rechts jetzt sichtbar
AUF dem Banner-Hintergrund.

**R2-2 -- Befund (nicht gefixt):** `pic=5` enthaelt selbst bereits ein vollstaendiges,
gedecktes Kompass-Medaillon (braun/beige, N/S/E/W sichtbar) im Stil der WinFrotz-Referenz. Das
separate 9-Ebenen-Overlay (Fenster 1, seit Bug #68 bei Spalte ~51 zentriert) sitzt NICHT
darauf, sondern sichtbar DANEBEN (Pixel-Vermessung: Medaillon-Zentrum ca. Screenshot-x=460,
Overlay-Zentrum ca. x=535, ~75px Versatz). Bug #68s Positionsformel (`picture_data(387)+1`)
behebt die grobe Fehlplatzierung (Spalte 0), trifft aber nicht exakt `pic=5`s Medaillon-
Position. Braucht weitere ZIL-Analyse (z.B. pruefen, ob der L03-Bedingungszweig/`#70a5`-Tabelle
fuer DIESEN Fall die richtige waere, oder ob ein fester Offset fehlt) -- nicht spekulativ
gepatcht.

**R2-3/R2-5 -- gemeinsame Ursache gefunden, Fix versucht UND WIEDER VERWORFEN:** Bilder, die
diese Methode erreichen, sind in "Geraetepixel-aequivalenten" Einheiten skaliert, die gegen die
LOGISCHE `FontPixelWidth/Height`(8/8)-Konvention fuer Zell-Positionierung kalibriert sind --
nicht gegen die REALE gerenderte Font-Groesse des Terminals. Direkt gemessen (bekannte
Trace-Zeilennummer gegen ihre Bildschirm-Pixel-Position abgeglichen, sowie Zeilenabstand im
Fliesstext): dieses Terminal rendert real ca. 19px pro logischer Zeile, nicht 8 -- reale
Zeichenzellen sind naeher an einem typischen 9x19px-Font als an einem quadratischen 8x8. Ein
Bild, das nur gegen die 8px-Konvention skaliert wird, kommt dadurch sichtbar zu KURZ heraus
(Saeulen erreichen nur ~40% der Bildschirmhoehe statt fast 100%) und, bei kleineren Bildern,
sichtbar geflacht/gestreckt gegenueber dem echten Seitenverhaeltnis. **Versuch:** Bildhoehe vor
dem Sixel-Encoding um den gemessenen Faktor (~19/8) hochskaliert. **Ergebnis:** Saeulen wurden
sichtbar hoeher, Wappen-/Raumicon-Seitenverhaeltnis sichtbar naeher an quadratisch -- ABER:
Regression bei R2-6/R2-7, da Fenster-1-Text ("Banquet Hall"/"Flatheadia") weiterhin ueber
`SetCursor` nach der ALTEN 8px-Konvention positioniert wird, unabhaengig von dieser
Bild-Streckung -- das jetzt hoehere Banner schob/ueberlappte diesen Text aus dem sichtbaren
Bereich. **Fix deshalb VERWORFEN**, Code zurueckgerollt auf den Bug-#69-Stand. **Fuer die naechste
Sitzung:** eine echte Loesung braucht eine KONSISTENTE Korrektur -- entweder die
Text-Cursor-Positionierung UND die Bild-Skalierung gemeinsam auf ein reales-Pixel-bewusstes
Modell umstellen, oder einen Weg finden, Bilder OHNE Verschiebung nachfolgender Text-Zeilen
sichtbar groesser darzustellen (z.B. pruefen, ob ein Sixel-natives Skalierungsattribut das ohne
Auswirkung auf die Cursor-Nachverfolgung koennte). Nicht mit einer weiteren Vermutung
weitermachen, ohne diese Kopplung explizit zu loesen.

**R2-4 -- erster Befund (noch nicht abschliessend geprueft):** Bei frischem Build/Screenshot
(nach Bug #69) keine offensichtliche Text-ueber-Saeule-Ueberschreibung mehr gefunden. Muss noch
gezielt mit Pixel-Vermessung bestaetigt werden, bevor dieser Punkt als erledigt gelten darf.

**R2-6/R2-7 -- erster Befund:** Nach Bug #69 sind "Banquet Hall"/"Moves:" (links) und
"Flatheadia"/"Score:" (rechts) klar sichtbar auf dem jetzt durchgehenden Banner. Vermutlich
vollstaendig durch R2-1 mit-geloest. **Noch nicht als eigenstaendig geloest zu werten**, da
noch nicht klar ist, ob ein kuenftiger Fix fuer R2-2/R2-3/R2-5 dies wieder beeintraechtigen
koennte (siehe die R2-3/R2-5-Regression oben als Warnung).

**Referenzmaterial:** derselbe WinFrotz-Screenshot wie in 0.2b (Banquet Hall, Moves: 0,
Flatheadia, Score: 0). Der begleitende Skald-Screenshot dieser Runde zeigt insbesondere: das
Top-Banner als zwei kurze, nicht verbundene Segmente statt einem durchgehenden Band; den
Kompass in sehr gesaettigten Cyan/Magenta/Weiss-Toenen statt der gedeckten Braun-/Grautoene der
Referenz; beide Saeulen enden deutlich vor dem unteren Bildschirmrand; Textzeilen, die bis an
den linken/rechten Fensterrand reichen (ueber die Saeulen-Position hinaus); fleckige graue
Hintergrund-Bloecke NUR hinter tatsaechlich geschriebenem Text (nicht durchgehend hellgrau).

**Wichtig -- Widerspruch zur 0.2b-Schlussfolgerung ernst nehmen, nicht wegerklaeren:** 0.2b
wurde als "alle vier Punkte geloest, gemeinsam verifiziert" abgeschlossen, basierend auf
automatisierten Screenshots (eigene `wt.exe new-tab`-Testlaeufe). Dass Alexanders eigene
interaktive Sitzung so viel schlechter aussieht, ist ENTWEDER ein Environment-/Config-
Unterschied (siehe Arbeitshypothese oben) ODER es bedeutet, dass meine eigene
Verifikationsmethode selbst einen blinden Fleck hat (z.B. andere Fenstergroesse, andere
WT_SESSION-Bedingungen, oder mein automatisierter Testpfad nimmt einen anderen Code-Pfad als
Alexanders echte interaktive Nutzung). Beides muss aufgeklaert werden, bevor einzelne Punkte
unten als "fertig" gelten.

---


---

## Session-Archiv: Stand nach Bug #60 (vollstaendige Fassung der frueheren Abschnitt-0.3-Archiv-2)

### 0.3-Archiv-2 Bug #60 gefixt: Text fliesst jetzt neben Inline-Bildern (wie WinFrotz) statt nur darunter gestapelt

**Zuletzt gepuscht: Commit `b5a22b3` (Bug #60 + Regressionstests).**

**Bug #60 — Auf expliziten Wunsch von Alexander (Vergleich mit einem WinFrotz-Screenshot der
Banquet-Hall-Szene): Skald STAPELTE Text immer unter einem inline gezeichneten Bild in Fenster 0
(z.B. das Flathead-Wappen-Icon, das Raumicon `pic=216`), obwohl WinFrotz und jeder andere echte
v6-Interpreter Text NEBEN das Bild fliessen lassen, solange die aktuelle Zeile noch im
Bild-Zeilenbereich liegt.**

Per frischem `SKALD_IO_TRACE` bestaetigt: nach `RenderSixel ... rowsOccupied=6` positionierte
Skald den Cursor unconditional auf `(col=0, row=startRow+rowsOccupied)` — sichtbar als Text, der
IMMER erst unterhalb des Bildes beginnt, nie daneben.

**Fix (nur fuer Fenster 0, die scrollende Haupt-Textflaeche — Fenster 1/7-Statusleisten-
Kompositing bleibt unangetastet):**
- `TerminalIO.WriteStyledTracked` (`TerminalApp.cs`) nutzt jetzt zwei neue `protected virtual`
  Hook-Methoden statt fest codierter `ScreenWidth`/Spalte-0-Logik: `GetEffectiveWidth()`
  (Wrap-Breite fuer die aktuelle Zeile) und `AfterLineBreak()` (Cursor-Nachkorrektur direkt nach
  jedem Zeilenumbruch).
- `TerminalGraphicIO` ueberschreibt beide: solange die aktuelle Cursor-Zeile innerhalb der
  Zeilenspanne eines aktiven Fenster-0-Bildes liegt, wird die Breite auf den Platz RECHTS vom
  Bild reduziert und jede neue Zeile auf diese Spalte gesetzt statt auf Spalte 0.
- `DrawPicture` setzt nach dem Rendern (nur `_activeWindow == 0`) die Cursor-Position auf
  `(Bildbreite in Zellen, Bild-Startzeile)` statt darunter — mit Sicherheitsschwelle (mind. 20
  Spalten Restbreite muessen uebrig bleiben), damit ein fast bildschirmfuellendes Banner/Titelbild
  (z.B. das "ZORK ZERO"-Titelbild) weiterhin wie bisher gestapelt wird statt in einen
  1-Spalten-Textstreifen gequetscht zu werden.
- `EraseWindow`-Vollbild-Clear setzt den neuen Side-Flow-Zustand mit zurueck (analog zu
  `_screenTopRow` bei Bug #37).
- Kernlogik (`ComputeEffectiveWidth`/`ShouldReindentForSideFlow`/`ShouldClearSideFlow`) als reine,
  konsolenfreie `internal static` Methoden ausgelagert und direkt unit-getestet (6 neue Tests) —
  neues `AssemblyInfo.cs` mit `[assembly: InternalsVisibleTo("Skald.Tests")]` dafuer ergaenzt, da
  Skald.Terminal vorher keine internals fuer Tests freigab.

**Live verifiziert:** Frisches `SKALD_IO_TRACE` zeigt Text jetzt bei `real=(16,0)` (Flathead-
Wappen, 128x96px -> 16 Zellen breit) bzw. `real=(8,0)` (Raumicon `pic=216`, 64x64px -> 8 Zellen
breit) statt vorher `real=(0,6)`/`real=(0,4)` — Text beginnt jetzt exakt neben statt unter dem
Bild, mit korrektem Zeilenumbruch auf die reduzierte Breite. **320/320 Tests gruen** (314+6 neue).

**Nachtrag (selbe Sitzung, Alexander bat um weitere Pruefung gegen den WinFrotz-Screenshot):**
`PrintLine()` (fuer das `@new_line`-Opcode, u.a. genutzt fuer den ueblichen "   "-Absatzeinzug
zwischen NPC-Dialogzeilen) schrieb `Console.Write('\n'); _column = 0;` OHNE `AfterLineBreak()`
aufzurufen -- dadurch sprang der Cursor bei einem Absatzwechsel INNERHALB der Zeilenspanne eines
aktiven Bildes auf Spalte 0 zurueck statt auf die Bild-Einrueckspalte, sichtbar als der
"   "-Einzug vor "Dimwit is seated..." bei `real=(0,2)` statt korrekt `real=(8,2)`. Fix:
`AfterLineBreak()`-Aufruf in `PrintLine()` ergaenzt. Live erneut verifiziert: komplette Sequenz
(Wappen-Absatz Zeilen 0/3/4/5 bei Spalte 16, Zeilen 6/7 zurueck auf Spalte 0; Raumicon-Absatz
Zeilen 0-3 bei Spalte 8 inkl. Absatzumbruch vor "Dimwit is seated...", Zeile 5+ zurueck auf Spalte
0) verhaelt sich jetzt exakt wie im WinFrotz-Referenzscreenshot. **320/320 Tests weiterhin gruen**,
Commit `97e7c14`.

**Zweiter, wichtigerer Nachtrag (Alexander meldete: Statusleiste fehlt, Text zwischen den Saeulen
zerrissen, Cursorpositionierung falsch):** Per zeilengenauer OCR-Analyse (kein Resize, direkte
Row-Crops) zweifelsfrei nachgewiesen: der Wappen-Absatz UND der Raumbeschreibungs-Absatz landeten
auf DERSELBEN physischen Bildschirmzeile, Saetze ineinander verschachtelt (z.B. "...lead east and
northeast. for the occasion, and the kitchen is" -- zwei voellig unterschiedliche Saetze auf einer
Zeile). **Ursache:** `PositionCursor`s bestehende (nicht von Bug #60 stammende) Logik fuer Fenster
0 bei y!=0 zielt IMMER auf `EffectiveScreenTopRow()` ("aktuelle Bildschirm-Oberkante"), die erst
fortschreitet, wenn das Terminal tatsaechlich scrollt. Side-Flow verbraucht ABSICHTLICH WENIGER
vertikalen Platz pro Bild+Absatz (das ist ja der Sinn des Fixes) -- dadurch scrollt das Terminal
seltener/spaeter, und ein ZWEITES Bild im selben Fenster (Raumicon `pic=216`) trifft mit seinem
eigenen `y=1`-Ziel auf DIESELBE, noch nicht weggescrollte Zeile wie das ERSTE Bild (Wappen), und
ueberschreibt dessen noch sichtbaren Side-Flow-Text. Mit der ALTEN Stapel-Logik blieb das
unbemerkt, weil dort nur Bild-PIXEL (nicht Text) in der oberen Zeile lagen, wenn ein Folgebild sie
erneut traf. Per `SKALD_IO_TRACE` zweifelsfrei bestaetigt: beide Bilder zeigten `target=(0,0)`.

**Fix:** Neues `_maxWin0Row`-Feld (High-Water-Mark: hoechste je in Fenster 0 beschriebene Zeile
seit dem letzten Vollbild-Clear), gepflegt in `AfterLineBreak()` (jede Zeile) und `DrawPicture`
(nach jedem Bild). `PositionCursor` zwingt jetzt ueber die neue reine Methode
`ClampTargetRowPastHighWaterMark(targetRow, maxUsedRow)` jedes Fenster-0-Bild dazu, NIE eine
bereits beschriebene Zeile erneut zu treffen -- es rueckt stattdessen auf `maxUsedRow + 1` vor.
Zusaetzlich wurde die anfaengliche `DrawPicture`-Cursor-Nachkorrektur von einer unabhaengig
berechneten ABSOLUTEN Position auf eine RELATIVE Bewegung ab der von `RenderSixel`/
`RenderHalfBlock` bereits korrekt gesetzten Position umgestellt (vermeidet Drift durch
abweichende Downscale-Annahmen). 3 neue Tests fuer die reine `ClampTargetRowPastHighWaterMark`-
Logik. **323/323 Tests gruen.** Live per zeilengenauer OCR erneut verifiziert: keine Ueberlappung
mehr, Statusleiste sichtbar, "Banquet Hall"-Ueberschrift und Raumbeschreibung auf sauber getrennten
Zeilen. Commits `0186598` (Fix) und `ed43a42` (Testbarkeit).

---


---

## Session-Archiv: Stand nach Bug #59, vorherige Sitzung (vollstaendige Fassung)

### 0.3-vorherige-Sitzung: Bug #59 (v6 push_stack/pop_stack-Semantik) — Prolog-Uebergang erstmals erreicht, Bug #53 mitbehoben

**Zuletzt gepuscht (vor Bug #60): Commit `5703fc6`.**

**Bug #59 — v6 `push_stack` (EXT 0x18) und `pop_stack` (EXT 0x15) hatten JEWEILS eine
falsche Semantik, gefunden durch direkten Zeilen-fuer-Zeilen-Vergleich mit dem echten
Frotz-Quellcode (`src/common/variable.c`, `git clone https://github.com/DavidGriffith/frotz.git`):**

1. **`Op_PushStack` verzweigte IMMER `true`, sobald ein Schreibvorgang stattfand.** Frotz's
   `z_push_stack` verzweigt aber auf den Wert von `spare` NACH dem Dekrement:
   ```c
   if (size != 0) { storew(addr+2*size, value); size--; storew(addr, size); }
   branch(size);   // <-- NACH dem Dekrement!
   ```
   Beim Belegen des LETZTEN freien Slots wird der Wert zwar korrekt geschrieben, aber
   `branch(false)` gemeldet (Standard-Signal "Stack jetzt voll") — nicht `branch(true)`
   wie zuvor in Skald.
2. **`Op_PopStack` (Verwerfen von N Elementen) SUBTRAHIERTE von `spare` statt zu ADDIEREN.**
   Frotz: `size += zargs[0]` (mehr freie Plätze beim Verwerfen). Skald machte
   `cur - count` — exakt das Gegenteil! Jeder "Kandidat verworfen"-Aufruf des Parsers
   VERBRAUCHTE dadurch Kapazität statt sie freizugeben.

**Effekt:** ZorkZeros "Generalized Parser" nutzt v6-User-Stacks (kleine, vom Compiler exakt
dimensionierte Tabellen mit fester Kapazität, z.B. 20 Slots) während des Satzverstehens, um
Kandidaten-Wortmuster durchzuprobieren. Mit dem Pop-Vorzeichenfehler wuchs der Verbrauch
pro verworfenem Kandidaten NETTO doppelt so schnell wie vom Original-Compiler vorgesehen;
kombiniert mit der falschen Push-Branch-Semantik lief der Stack beim Verarbeiten EINES
einzigen Wortes wie "look" vorzeitig voll (spare=0), was `push_stack` fehlschlagen ließ —
genau der Fehlerpfad, der ZorkZeros eigene Fehlermeldung "[Sorry, but that sentence is too
complicated.]" für JEDES gewöhnliche Verb (nicht nur Richtungswörter) auslöste.

**Diagnoseweg (zur Nachvollziehbarkeit für künftige ähnliche Fälle):**
1. Isolierter `Add-Type`-Test bewies: `DictionaryParser.Tokenise`/`LookupWord` sind korrekt.
2. **Externer Referenzvergleich via `apt-get install frotz`** (im Linux-Sandbox-Container,
   `archive.ubuntu.com` ist in der Netzwerk-Allowlist) + `dfrotz -m -h 200 -w 120 -Z 0
   ZorkZero.z6` bewies zweifelsfrei: "look" funktioniert in einem echten Interpreter
   einwandfrei — das ist ein GENUINER Skald-Bug, keine Eigenheit des Originalspiels.
3. **Eigener Mini-Disassembler (Python)** lieferte erste Hinweise, hatte aber Dekodierfehler
   bei komplexeren VAR/EXT-Opcodes (z.B. fehlendes Store-Byte bei `pop_stack`/v6-`pull`).
4. **Echter Disassembler (`txd` aus `github.com/ecliptik/ztools`, selbst mit `gcc` kompiliert)**
   lieferte eine zuverlässige Vollständig-Disassemblierung (`txd -n -w 0 ZorkZero.z6`),
   die die genauen Zieladressen/Parameter der beteiligten ZIL-Routinen offenlegte.
5. **Gezielte Laufzeit-Sonden** (`SKALD_DEBUG_TOKENISE=1`, temporär in `EnterRoutine`/`DoReturn`/
   `Op_Loadw`/`Op_Storew` eingebaut, nach Diagnose wieder entfernt) bestimmten exakt, dass ein
   User-Stack (Adresse 26988) mit `spareBefore=0` fehlschlug, nachdem er während des Zugs
   360 Pushes gegen nur 222 Pulls verzeichnet hatte (Netto +138 auf Kapazität 20).
6. **Direkter Quellcode-Vergleich mit Frotz** (`git clone .../DavidGriffith/frotz.git`,
   `src/common/variable.c`) deckte die beiden exakten Vorzeichen-/Branch-Bugs auf.

**Fix:** `Op_PushStack` verzweigt jetzt auf `spare != 0` NACH dem Dekrement (schreibt den
Wert aber immer, wenn vorher noch >0 Plätze frei waren). `Op_PopStack` addiert jetzt
`count` zu `spare` statt zu subtrahieren. 3 neue Tests (`Op_PushStack_V6_WithRoomRemaining_*`,
`Op_PushStack_V6_UsingLastFreeSlot_*`, `Op_PopStack_V6_DiscardingItems_*`). **314/314 Tests
grün.**

**LIVE VERIFIZIERT — größter Fortschritt seit Projektbeginn für ZorkZero:**
- `look`, `wait`, `hide under table`, `stand up`, `take parchment` funktionieren jetzt alle
  einwandfrei (vorher: "too complicated" für praktisch jedes Nicht-Richtungswort).
- Die komplette Megaboz-Feuerball-Sequenz der Prolog-Szene läuft fehlerfrei durch.
- **Der Prolog-Übergang wurde ERSTMALS ERREICHT** ("Hit any key to continue" → ZORK ZERO
  Titelbild → echte Spielwelt: "Great Hall", "Entrance Hall"). Vorherige Sitzungen kamen
  wegen des Parser-Bugs nie über die Banquet-Hall-Szene hinaus.
- **Bug #53 (Kompass-9.-Ebene-Reset) gilt jetzt als BEHOBEN (Nebeneffekt von #59) —
  bestätigt durch ausgedehnte Erkundungssitzung.** Nach dieser Sitzung wurden über 6
  Raumwechsel hinweg getestet (Great Hall → Balcony → Gallery → Balcony → Great Hall →
  Courtyard → Banquet Hall → Entrance Hall), dazu ein gelöstes Rätsel (Jester-Riddle,
  Antwort "time", Score +20) und diverse Objekt-Interaktionen (Kalender lesen, Kessel/
  Pergament/Proklamation untersuchen, Türklingel). Kompass-Bereich zeigte durchgehend
  113–285 einzigartige Farbtöne (nie die flache Gelb/Schwarz-Silhouette). **Der komplette
  `SKALD_IO_TRACE` dieser Sitzung enthielt null `EXCEPTION`/`ERROR`/`Unknown opcode`/
  `Division by zero`-Treffer** — keine einzige Instabilität über die gesamte Erkundung.
  Bug #53 in Abschnitt 16 als gefixt markieren, wenn die Bug-Tabelle das nächste Mal
  gepflegt wird.

**NEU — `AutomationSocket` (`src/Skald.Terminal/AutomationSocket.cs`): löst das
GUI-Automatisierungsproblem aus Abschnitt 0.5 GRUNDSÄTZLICH und war entscheidend, um
überhaupt zuverlässig bis hierher zu kommen.**
Opt-in über die Env-Var `SKALD_AUTOMATION_PORT=<port>` (z.B. `5199`) — startet einen lokalen
TCP-Listener im Terminal-Prozess selbst. Zeilenbasiertes Protokoll:
- Client sendet eine Zeile Text → wird per Win32 `WriteConsoleInput` DIREKT in den
  eigenen Konsolen-Eingabepuffer des Prozesses injiziert (Tastendruck + Enter), Server
  antwortet `OK`. Das umgeht `SendKeys`/`Click`-basierte GUI-Automatisierung komplett, da
  der Eingabepuffer ein vom Desktop-Fokus UNABHÄNGIGES Kernel-Objekt ist — funktioniert
  auch wenn das Konsolenfenster keinen echten Fokus hat (das eigentliche Problem aus
  Abschnitt 0.5, das in dieser Sitzung selbst mit dem Escape-Rettungsanker NICHT lösbar war).
- Client sendet `SCREENDUMP` → Server liest den sichtbaren Bildschirmpuffer per
  `ReadConsoleOutputCharacterW` aus und sendet ihn zeilenweise zurück, abgeschlossen mit
  einem `\u0004`-Byte (EOT) + Zeilenumbruch.
- Nutzung aus `Windows-MCP:PowerShell` heraus (funktioniert zuverlässig, da localhost-TCP,
  keine GUI-Interaktion nötig):
  ```powershell
  $client = New-Object System.Net.Sockets.TcpClient("127.0.0.1", 5199)
  $stream = $client.GetStream()
  $writer = New-Object System.IO.StreamWriter($stream); $writer.AutoFlush = $true
  $reader = New-Object System.IO.StreamReader($stream)
  $writer.WriteLine("northeast")
  $reader.ReadLine()   # "OK ..."
  $client.Close()
  ```
- **Wichtiger Implementierungs-Fallstrick (bereits gefixt, für künftige Änderungen an dieser
  Datei zu beachten):** `WriteConsoleInput`s P/Invoke-Deklaration MUSS `CharSet = CharSet.Unicode`
  setzen — ohne das marshalt das eingebettete `char UnicodeChar`-Feld in `KEY_EVENT_RECORD`
  als 1-Byte-ANSI-Zeichen (Default-Charset), was den Struct-Layout lautlos korrumpiert
  (`WriteConsoleInput` meldet trotzdem Erfolg!). Symptom war: jedes injizierte Zeichen kam als
  Null/Steuerzeichen an, `ReadLineInline`s `!char.IsControl(...)`-Filter verwarf dadurch JEDES
  Zeichen lautlos — sichtbar als Eingabe, die scheinbar erfolgreich injiziert wird (`written=2`
  pro Zeichen), aber im Spiel absolut nichts bewirkt. Zusätzlich muss `wVirtualKeyCode` für
  Enter (`\r`) explizit auf `VK_RETURN=0x0D` gesetzt werden, sonst erkennt `ReadLineInline`s
  Switch auf `key.Key` niemals `ConsoleKey.Enter`.
- **Fallstrick beim Testen selbst:** `Add-Type`-Direkttests von `Skald.Core`-Klassen aus
  PowerShell (Technik aus Abschnitt 0.4) brauchen bei `New-Object Typ(args)` IMMER alle
  Konstruktor-Pflichtparameter — `New-Object Skald.Text.ZsciiEncoder` OHNE das erforderliche
  `MemoryManager`-Argument liefert in PowerShell KEINEN Fehler beim Zuweisen, sondern still
  `$null`, was downstream zu einer irreführenden `NullReferenceException` an einer scheinbar
  unverdächtigen Stelle führte. Immer `try/catch` + Typ-Check um solche Direktkonstruktionen legen.
- Der `dotnet run`-Launch-Befehl in `ClaudeTools\launch-bug53-auto.ps1` setzt sowohl
  `SKALD_IO_TRACE` als auch `SKALD_AUTOMATION_PORT` und leitet NUR `stderr` in eine Datei um
  (`2> tokenise-debug.log`), damit `stdout` am echten Konsolen-Handle bleibt (Spectre.Console
  funktioniert sonst nicht, s. Abschnitt 0.6) UND parallel Diagnose-Ausgaben lesbar sind.

**GUI-Automatisierung auf dieser Maschine — neuer, schwererer Befund als bisher dokumentiert:**
In dieser Sitzung lieferten selbst ALLE bisher dokumentierten Workarounds aus Abschnitt 0.5
(`AppActivate`+`SendKeys`, `Windows-MCP:Click`+`Type`, `Windows-MCP:App:switch`, jeweils mit
Escape-Rettungsanker) zeitweise GAR KEINE Zustellung — Screenshots vor/nach waren pixelidentisch
bis auf Cursor-Blinken, `SKALD_IO_TRACE` blieb minutenlang eingefroren. `GetForegroundWindow()`
aus der `Windows-MCP:PowerShell`-Session lieferte durchgehend `Handle=0`, auch nach Klicks via
`Windows-MCP:Click` direkt auf die Titelleiste — bestätigt, dass diese Automatisierungs-Session
keinerlei Sicht auf den echten Fokus des interaktiven Desktops hat. **Das `AutomationSocket`-
Werkzeug oben macht dieses gesamte Problemfeld für Spieltest-Zwecke obsolet** — für alle
künftigen interaktiven ZorkZero-Testsitzungen IMMER zuerst `SKALD_AUTOMATION_PORT` setzen und
über den Socket automatisieren, GUI-Automatisierung (`Click`/`Type`/`SendKeys`) nur noch als
letzten Ausweg für Nicht-Terminal-Fälle (z.B. Browser-Tests) einsetzen.

**#58 — v6 `push_stack`/`pull`-Benutzer-Stack-Tabellenformat war komplett falsch — ließ JEDEN
gewöhnlichen Verb-Befehl (nicht nur Richtungswörter) mit "[Sorry, but that sentence is too
complicated.]" scheitern.**

Per Live-Test bestätigt (Alexander tippte `look` von Hand am allerersten Prompt): schon das
einfachste Verb der Welt scheiterte, während `northeast`/`south`/`west` (Richtungswörter,
umgehen offenbar diesen Mechanismus) korrekt verarbeitet wurden. Isolierte Verifikation via
`Add-Type`-Direkttest (Technik aus 0.4) bewies: `DictionaryParser.Tokenise`/`LookupWord`
produzieren für "look" byte-genau korrekte Parse-Buffer-Daten (Dictionary-Adresse, Länge,
Startposition) — der Fehler lag NICHT im Tokenizer. Ein temporärer, env-var-geschützter
Instruktions-Trace (`SKALD_DEBUG_TOKENISE=1`, hängt an `Output()` und dumpt den bestehenden
12-Instruktionen-Ringpuffer sobald Text "complicated" enthält) zeigte den entscheidenden Call:
`Ext/0x18(39316,27072)` — `push_stack(value=39316 [Dictionary-Adresse von "look"], stack=27072)`.

**Wurzelursache:** `Op_PushStack` (EXT 0x18) und der zugehörige `PopUserStack`-Helper (für v6s
`pull stack`) nahmen ein ZWEI-Wort-Tabellenkopf-Layout an (`word0`=aktuelle Anzahl, `word1`=
Kapazität, Werte ab `word2`). Die echte Z-Machine-Spezifikation (Standard 1.1 §6.9.3, per
Web-Suche verifiziert) hat aber nur EIN Kopfwort: die Anzahl der NOCH FREIEN Plätze, die bei
der Kapazität startet und mit jedem Push DEKREMENTIERT wird; der zuletzt gepushte Wert liegt
immer direkt nach dem aktuellen Kopfwort. Für eine frisch vom Spiel angelegte (genullte)
Tabelle bedeutete das alte Layout: `word1` (fälschlich als "Kapazität" gelesen) war 0, `word0`
("Anzahl") war ebenfalls 0 → `count(0) >= cap(0)` war sofort wahr → JEDER erste Push in JEDE
frische Stack-Tabelle schlug fehl, noch bevor überhaupt ein Wert geschrieben wurde. ZorkZeros
Parser nutzt diesen Mechanismus offenbar für die Verb-/Objekt-Zwischenspeicherung während der
Satzanalyse — ein fehlschlagender Push führte direkt in den Spiel-eigenen "zu kompliziert"-
Fehlerpfad (Routine 1140, reines Text-Print, keine weitere Bedingung).

**Fix:** Beide Methoden komplett neu geschrieben nach dem korrekten Ein-Wort-Layout (`spare`
statt `count`+`cap`; Push schreibt bei `word[spare]` und dekrementiert, Pop liest bei
`word[spare+1]` und inkrementiert). Bestehender Unit-Test
`Op_Pull_V6_UserStack_PopsMostRecentAndDecrementsCount` nutzte das ALTE (falsche) Layout und
wurde entsprechend korrigiert. **311/311 Tests grün.**

**WICHTIG — Fix ist spezifikationskonform verifiziert, LÖST ABER "look"/"wait" NOCH NICHT
VOLLSTÄNDIG:** Nach dem Fix wurde `push_stack` mit dem korrekten Dictionary-Wert (39316) beim
ERSTEN Versuch nicht mehr sofort abgewiesen — ein erneuter Live-Test mit `look` zeigte aber
IMMER NOCH "too complicated", diesmal jedoch an einer ANDEREN Stelle im Trace
(`push_stack(0, 26988)`, gefolgt von derselben Routine 1140). Der Trace-Ringpuffer wurde
temporär auf 200 Einträge vergrößert (`TraceSize`, danach auf 12 zurückgesetzt — NICHT dauerhaft
ändern ohne Grund) und zeigte eine Schleifenstruktur mit `dec_chk`-Zählern, mehreren
`loadw`/`loadb`-Zugriffen auf Speicheradressen im Dictionary-Bereich (~31936–39316) und einem
Unterprogrammaufruf `call_vs(817, 64, 10)`, bevor die finale Bedingung `jz` auf ein per `loadb`
gelesenes Byte (Wert 0) in den Fehlerpfad verzweigt. **Das ist an dieser Stelle sehr
wahrscheinlich ZorkZeros EIGENE ZIL-Grammatik-/Vokabular-Logik** (liest vermutlich
verb-spezifische "Extra-Bytes" eines Dictionary-Eintrags, die Skalds Dictionary-Code selbst gar
nicht interpretiert, sondern nur die rohe Adresse zurückgibt — das Spiel liest diese Bytes
selbst per `@loadb`), NICHT mehr eindeutig als weiterer Skald-Bug identifizierbar ohne die
konkrete ZIL-Routine zu dekompilieren. **Nicht spekulativ weiterpatchen** — nächster Schritt:
entweder die ZIL-Routine bei Adresse `call_1n(1140)`/die aufrufende Routine `817` gezielt
dekompilieren (z.B. über einen Disassembler oder durch Nachbau der Trace-Technik mit noch
größerem Ringpuffer UND Tracing INNERHALB von Unterprogrammaufrufen), oder Alexander fragen, ob
Bug #53 (Kompass) auch OHNE funktionierenden allgemeinen Verb-Parser erreichbar ist (z.B. über
einen bereits weiter fortgeschrittenen Spielstand/Savegame, falls vorhanden).

**Debug-Hooks bleiben im Code (opt-in, folgen dem `SKALD_IO_TRACE`-Vorbild):**
`SKALD_DEBUG_TOKENISE=1` aktiviert Diagnose-Ausgaben in `Op_Read`/`Op_Tokenise`
(`ExecutionLoop.cs`) und einen automatischen Trace-Dump an `Output()`, sobald der ausgegebene
Text "complicated" enthält — nullwertig für den Normalbetrieb, nützlich für die Fortsetzung
dieser Diagnose.

**Bug #53 (Kompass-9. Ebene) bleibt weiterhin offen** — der Weg dorthin führt weiterhin über
den noch nicht vollständig funktionierenden allgemeinen Verb-Parser (Megaboz-Szene erfordert
`wait`/`hide under table` o.ä., nicht nur Richtungswörter). Voller Befund unten (unverändert).

---

**Vorherige Sitzung (Bugs #56/#57, weiterhin gültig): v6 catch/throw + pull-Operand.**

**Zuletzt gepuscht (vor dieser Sitzung): Commit `244c2c4` (Bug #56/#57).**

**#56/#57 — DRITTER und VIERTER Absturz-Bug, beide beim Versuch entdeckt, Bug #53 endlich zu
verifizieren (Alexander lieferte erneut den entscheidenden Bildschirminhalt statt eines
vermuteten Tooling-Problems).**

**Bug #56 — 0OP:9 `pop`/`catch`, dieselbe Fallen-Klasse wie Bug #54, anderer Opcode.**
Standard 1.1 §15: 0OP:9 bedeutet in v1-4 `pop` (Stack-Top verwerfen, KEIN Store-Byte), in v5+
aber `catch -> (result)` (erfasst einen opaken Call-Frame-Tiefenwert für ein späteres `throw`,
MIT Store-Byte, wie jeder andere Store-Opcode). `Op_Pop` lief immer den v1-4-Zweig — exakt
dasselbe PC-Alignment-Problem wie Bug #54, nur bei einem anderen Opcode, auftauchend als
unabhängiger "Unknown opcode"-Absturz beim `dive`-Befehl. Gefixt durch Versionsverzweigung auf
`_mem.Header.Version >= 5`, speichert `_stack.FrameDepth` als opaken `catch`-Wert. Zusätzlich
`@throw` (2OP:28) komplett neu implementiert (war unmapped — sonst hätte man nur einen
"Unknown opcode"-Absturz gegen einen anderen getauscht, sobald ein Spiel `catch`/`throw`
zusammen nutzt): entwindet Call-Frames bis zur von `catch` erfassten Tiefe, dann normales
Return aus diesem Frame.

**Bug #57 — v6-`pull`s Stack-Operand ist OPTIONAL, nicht nur potenziell 0.** Nach dem Bug-#54-
Fix indexierte `Op_Pull` blind `ops[0]` — crashte mit unbehandeltem `IndexOutOfRangeException`
("Index was outside the bounds of the array"), sobald ein echtes Spiel die NULL-Operanden-Form
nutzte (Standard: "otherwise it is the game's stack" deckt SOWOHL `stack==0` ALS AUCH
weggelassenen Operanden ab, genau wie bei `push_stack`s eigenem optionalen Stack-Operanden).
Live reproduziert beim `dive`-Befehl in ZorkZeros Banquet Hall. **Ursache unabhängig bestätigt**
über eine komplett neu geschriebene Python-Disassemblierung UND eine Byte-genaue Neusimulation
der echten Story-Datei rund um die Absturzstelle: die beiden `dec_chk`-Branches unmittelbar
davor wurden Instruktion für Instruktion verifiziert, tatsächlich korrekt zu diesem
Null-Operanden-`pull` durchzufallen, gegeben die realen Lokalvariablen-Werte — das ist
erreichbarer, beabsichtigter Spielcode, keine Dekoder-Drift durch einen früheren Fehler. Gefixt
mit einer Ein-Zeilen-Absicherung (`ops.Length > 0 ? ops[0] : 0`) vor dem v6-Zweig.

**Test-Korrektur:** `UnknownOpcode_WithRuntimeErrorDelegate_Continues` und 3 `FullPipelineTests`
nutzten Opcode `0x1C` als "garantiert nicht implementiert" — seit `@throw` jetzt implementiert
ist, ist das nicht mehr wahr; umgestellt auf `0x1D` (2OP-Opcodes sind nur 1-28 definiert, 0x1D
bleibt echt unmapped).

**Live-Verifikation:** ZorkZero übersteht den `dive`-Befehl jetzt in mehreren Formulierungen
(`dive`, `dive under table`, `get under table`, `hide`) OHNE Absturz — der Parser meldet
jeweils sauber "[Sorry, but that sentence is too complicated.]" und kehrt zu einem frischen
Prompt zurück, statt (wie vorher zuverlässig) abzustürzen. Die exakte Parser-Syntax für
"unter den Tisch tauchen" ist damit noch nicht gefunden, aber das ist ein Vokabular-/
Gameplay-Detail, kein Skald-Bug mehr.

Build: 0 Fehler, **311/311 Tests grün** (307 + 4 neue: v5+ `catch` konsumiert Store-Byte,
v1-4-`pop`-Regressionsschutz, verschachtelter `call_2s`→`call_2s`→`throw`-Test, `pull`
Null-Operanden-Form). Commit `244c2c4`, gepusht.

**Bug #53 (Kompass-9.-Ebene) bleibt weiterhin offen** — noch kein Raumwechsel erreicht (die
richtige Parser-Syntax für "unter den Tisch" fehlt noch), aber der Weg ist jetzt frei von
Abstürzen. Voller Befund unten (unverändert).

---

**Vorletzte Sitzung (Bug #55, weiterhin gültig): v6-`@restart`-Absturz.**

**Wichtiger Kontext von Alexander zur Spielstory (fuer kuenftige Bug-#53-Verifikation):**
ZorkZero beginnt als Diener am Hof von Lord Dimwit Flathead. Bewegung ist anfangs NICHT frei
moeglich — man muss den vom Spieltext vorgegebenen Richtungen folgen, bis der Zauberer Megaboz
auftaucht ("gaunt, bearded man"). `examine` ihn. Wenn alle unter die Tische tauchen, dasselbe tun.
Nach dem Feuerball aufstehen und das Pergament nehmen. Nach wenigen weiteren Zuegen wechselt die
Szene zum eigentlichen Spiel, 94 Jahre spaeter, als Nachfahre dieses Dieners. **Das erklaert,
warum "south"/"west" in der Banquet Hall bisher "You can't go that way" ergaben** — kein Bug,
sondern das Spiel-Skript selbst. Fuer den naechsten Bug-#53-Verifikationsversuch: dem Skript
folgen (examine Megaboz, unter Tische tauchen, Pergament nehmen), NICHT beliebige Richtungen
probieren.

**#55 — ZWEITER kritischer Absturz-Bug: `@restart` in v6-Spielen endete IMMER mit "Fatal:
@restart" statt neu zu starten** (von Alexander gemeldet: Tod in ZorkZero → RESTART am
Game-Over-Prompt gewaehlt → Absturz statt Neustart).

`Op_Restart()` (ExecutionLoop.cs) wirft absichtlich eine `ZMachineRestartException` —
`ExecutionLoop.Step()` faengt diese bewusst NICHT selbst ab, sondern wirft sie explizit weiter
(`catch (ZMachineRestartException) { throw; }`), DAMIT jedes Maschinen-Plugin sie selbst in
einen echten `Restart()`-Aufruf umwandeln kann. `ClassicMachine.Step()` macht das bereits korrekt
(faengt die Exception, ruft `Restart()`, gibt `Ok` zurueck) — **`GraphicMachine.Step()` leitete
nur unveraendert an `_loop.Step()` weiter, OHNE jeden try/catch.** Die Exception lief dadurch bis
zu `TerminalApp.RunGameLoopAsync`s generischem `catch (Exception ex)` durch, der
`"Fatal: {ex.Message}"` druckt (Message ist woertlich `"@restart"`) und die Sitzung beendet —
exakt das gemeldete Symptom. Betraf JEDE `@restart`-Verwendung in JEDEM v6-Spiel, nicht nur nach
dem Tod.

**Fix:** `GraphicMachine.Step()` faengt `ZMachineRestartException` jetzt genauso wie
`ClassicMachine.Step()` ab, ruft `Restart()` auf und wandelt das Ergebnis in `Result<bool>.Ok(true)`
(bzw. `Fail`, falls `Restart()` selbst fehlschlaegt) um.

**Neuer Test (`GraphicMachineRestartTests.cs`):** Bootet eine minimale, TATSAECHLICH ausfuehrbare
v6-Story, deren erste Instruktion der Restart-Opcode ist; verunreinigt vorher ein
Dynamic-Memory-Canary-Byte; verifiziert, dass `Step()` erfolgreich zurueckkehrt (nicht wirft/
fehlschlaegt), das Canary-Byte auf den ORIGINALWERT zurueckgesetzt wird (Beweis fuer einen ECHTEN
`Restart()`-Lauf, kein No-Op) und der PC korrekt zum Einstiegspunkt zurueckkehrt.

**Live-Verifikation: von Alexander bestaetigt — Restart funktioniert.** Die automatisierte
Test-Konsole hatte waehrend der Entwicklung Zustellungsprobleme (s. Abschnitt 0.5 fuer Details),
aber Alexander hat den Fix in seiner eigenen interaktiven Sitzung getestet (Tod → RESTART) und
bestaetigt, dass der Neustart jetzt korrekt funktioniert. Der Unit-Test deckt den kompletten
Mechanismus (Exception geworfen → gefangen → `Restart()` → Speicher zurueckgesetzt → PC neu
ausgerichtet) zusaetzlich ab.

Build: 0 Fehler, **307/307 Tests gruen** (306 + 1 neuer). Commit `687f4b6`, gepusht.

**Bug #53 (Kompass-9.-Ebene) bleibt weiterhin offen und ungeprueft** — jetzt mit klarem Weg zur
Verifikation dank des Story-Kontexts oben. Voller Befund unten (unveraendert).

---

**Vorletzte Sitzung (Bug #54, weiterhin gueltig): v6-`pull`-Absturz.**

**#54 — v6-`pull`-Opcode wurde IMMER nach v1-5-Semantik behandelt — zerstoerte den PC-Alignment
fuer den Rest der Routine, Absturz oft erst VIELE Opcodes spaeter** (höchste Priorität dieser
Sitzung, ENTDECKT beim Versuch, Bug #53 mit einem echten Spielzug zu verifizieren; Alexander
lieferte den entscheidenden Hinweis, dass es sich um einen ECHTEN Absturz handelte, NICHT um
ein fehlgeschlagenes Eingabe-Zustellungsproblem, wie zunaechst vermutet).

Standard 1.1 §15 "pull" hat GRUNDVERSCHIEDENE Semantik je nach Version:
- v1–5: `pull (variable)` — der EINE Operand IST direkt die Zielvariable. KEIN Store-Byte danach.
- v6: `pull stack -> (result)` — der Operand ist eine STACK-TABELLEN-ADRESSE (0 = interpretereigener
  Stack); der Wert wird in eine Variable geschrieben, die durch ein NACHFOLGENDES STORE-BYTE
  angegeben wird — genau wie bei jedem anderen Store-Opcode (`add`, `loadw`, ...).

`Op_Pull` lief immer den v1-5-Zweig, unabhaengig von der Version. Bei v6-Spielen bedeutete das:
(1) die Stack-Tabellen-Adresse wurde faelschlich als rohe Variablennummer interpretiert, UND
(2) das nachfolgende Store-Byte wurde nie gelesen — der PC blieb ein Byte zu kurz hinter der
wahren naechsten Instruktion zurueck. JEDE weitere Dekodierung in dieser Routine las ab da
stillschweigend Muell als vermeintlich neue Instruktion, bis der Fehler viele Opcodes spaeter
als voellig unzusammenhaengender "Unknown opcode"-Absturz auftauchte — live reproduziert beim
`south`-Befehl in ZorkZeros Banquet Hall:
```
Error: Unknown opcode: class=Op2 op=0x00 at PC=0xF1D4 | trace: ... -> 0xF1D1:Op2/0x00(80,0)
```
`0xF1D1 + 3 Bytes = 0xF1D4` passt exakt zu einer 3-Byte-Langform-2OP-Instruktion, die aus dem
STORE-BYTE der vorherigen (faelschlich verkuerzten) `pull`-Instruktion missdekodiert wurde.

**Fix:** `Op_Pull` verzweigt jetzt auf `_mem.Header.Version >= 6`; neuer `PopUserStack`-Helper
fuer benannte (ungleich 0) Stack-Operanden, mit DEMSELBEN Tabellen-Layout (Count, Kapazitaet,
Werte...), das der bereits bestehende `Op_PushStack` (EXT 0x18) fuer denselben Push/Pull-
Stack-Mechanismus voraussetzt. v1-5-Verhalten komplett unveraendert (identischer Codepfad wie
vorher).

**Test-Fallstrick (fuer kuenftige Sitzungen dokumentiert):** Ein `MakeLoop(byte version, params
byte[] code)`-UEBERLADUNG haette stillschweigend das ERSTE Opcode-Byte JEDES bestehenden
`MakeLoop(0xNN, ...)`-Aufrufs als "version" statt als Code interpretiert (C# bevorzugt
Normalform-Parametermatch gegenueber Params-Expansion) — fiel bei der Entwicklung als
32-Test-Regression auf, behoben durch eigenen Methodennamen `MakeLoopVersioned` statt Ueberladung.

**Trace-Verifikation:** Nach dem Fix uebersteht ZorkZero MEHRERE vollstaendige Spielzuege
("south", "west", jeweils mit "You can't go that way"-Antwort + Ambiente-Text) ohne Absturz —
vorher stuerzte es beim ALLERERSTEN Bewegungsversuch zuverlaessig ab. Build: 0 Fehler,
**306/306 Tests gruen** (304 + 2 neue: v6-Default-Stack-`pull`, v6-benannter-Stack-`pull`).
Commit `debbff1`, gepusht.

**Einordnung:** Dieser Bug betraf vermutlich NICHT nur "south" in der Banquet Hall, sondern
JEDE Verwendung von `pull` in JEDEM v6-Spiel — die Routine, die abstuerzte, hat vermutlich mit
der Bewegungs-/Raumwechsel-Logik gar nichts direkt zu tun; `pull` wird vermutlich an vielen
Stellen im Spielcode verwendet (z.B. fuer Timer-Queues, Statuszeilen-Buchhaltung). Ein
spielbeendender Fehler dieser Art haette JEDEN weiteren Fortschritt in ZorkZero blockiert,
unabhaengig von Bug #53 — daher hoechste Prioritaet, vor Bug #53 gefixt.

**Bug #53 (Kompass-9.-Ebene) bleibt offen** — durch Bug #54 konnte noch kein Raumwechsel live
verifiziert werden ("south"/"west" beide "You can't go that way" in der Banquet Hall, keine
neue Raumbeschreibung erreicht); die Turn-Grenzen-Hypothese aus der letzten Sitzung ist damit
WEITERHIN ungeprueft. Voller Befund unten (unveraendert seit letzter Sitzung).

---

**Vorherige Sitzung (Bug #52, weiterhin gueltig): Fensteruebergreifendes Compositing.**
Bugs #43–#51 abgeschlossen (Bug #51: `SetWindow(0)` sprang faelschlich immer auf Zeile 1 statt zur
zuletzt aktiven Fenster-0-Position zurueck — gefixt via `virtual SetWindow` + Save/Restore per ANSI CUP,
siehe Abschnitt 16 fuer Details). In dieser Sitzung wurde die in 0.3 zuvor als offene
Architekturfrage dokumentierte Fenster-1/0/7-Bildkollision gefixt:

**#52 — Fensteruebergreifendes Bild-Compositing (Architekturentscheidung von Alexander getroffen)**
Wurzelursache (bereits vor dieser Sitzung per Trace bestaetigt, s. Bug-Tabelle #52 unten):
ZorkZero verankert Fenster 0, 1 UND 7 bewusst alle am selben Ursprung `Y=1 X=1` (Layer-Modell,
genau wie die 9 Kompass-Ebenen es INNERHALB von Fenster 1 bereits vormachen) — kein Bug in
unserer Origin-Berechnung. Der EIGENTLICHE Fehler: `DrawPicture` schickte pro Aufruf sofort eine
eigenstaendige Sixel-/Halbblock-Sequenz an den Terminal; ein spaeter gezeichnetes Fenster
ueberschrieb dadurch ein frueher gezeichnetes an derselben Bildschirmzeile, statt sich damit zu
einem Bild zu vermischen.

**Alexanders Entscheidung:** "Waehle die technisch flexiblere Loesung, die zukunftssicher ist.
Beruecksichtige auch, dass ggfs. das Konsolenfenster sich in der Groesse aendern koennte." →
Richtung 2 aus der vorherigen Auswahl gewaehlt: **persistente Pro-Fenster-Bildpuffer +
expliziter Z-Order-Compositing-Schritt**, NICHT ein einzelner global-geteilter Puffer.

Implementierung:
- `Skald.Sound.ImageCompositor` (Console-frei, wie bisher) bekommt `OverAt(src,dst,offsetX,offsetY)`
  — Compositing an einem BELIEBIGEN Pixel-Offset (im Gegensatz zu `Over`, das identische Groessen
  verlangt) — und `ComposeOverlapping(layers, triggerWindow, cellPixelWidth, cellPixelHeight)`:
  findet alle Fenster, deren aktuelles Bild den Trigger ueberlappt (AABB in Zellen-Koordinaten),
  und komponiert sie in Seq-Reihenfolge (Z-Order, spaeter gezeichnet = oben) zu EINEM Bild.
  Beides vollstaendig unit-getestet (9 neue Tests), keine Terminal-Abhaengigkeit.
- `TerminalGraphicIO`: `_compositeKey`/`_compositeBuffer` (EIN globaler Puffer) ersetzt durch
  `_windowBuffers` (`Dictionary<int, WindowPictureBuffer>`, EINER pro v6-Fenster). Dieselbe
  Pro-Fenster-Reset-Heuristik wie vorher (Positions- oder Groessenwechsel → neuer Puffer) bleibt
  UNVERAENDERT — bewahrt das gesamte bestehende, getestete Verhalten (Kompass-Akkumulation
  INNERHALB eines Fensters, Raum-Icon-Ersetzung zwischen Raeumen). `DrawPicture` aktualisiert
  jetzt erst den EIGENEN Fensterpuffer, dann fragt `ComposeAndRender`, ob ein ANDERES Fenster
  gerade ueberlappt — falls ja, werden BEIDE vor dem Sixel-/Halbblock-Senden vereint.
  `RenderSixel`/`RenderHalfBlock` nehmen jetzt eine EXPLIZITE `(col,row)`-Zielposition entgegen
  (statt sich auf `PositionCursor`s Ziel zu verlassen), da die Union-Position bei einer
  Fenster-Ueberlappung von der Position des einzelnen Bildes abweichen kann.
- **Zukunftssicherheit / Konsolengroessen-Aenderung:** Jeder Fensterpuffer haelt zusaetzlich
  seine `NativeLayers` (die dekodierten PNGs VOR `PicPixelScale`), damit eine kuenftige
  Live-Resize-Repaint-Funktion jedes Fenster bei neuer Konsolengroesse aus den Rohdaten neu
  aufbauen koennte, statt einen bereits skalierten Puffer zurueckskalieren zu muessen — noch
  NICHT implementiert (kein Resize-Event-Hook vorhanden), aber genau das macht das Nachruesten
  spaeter einfach.
- `EraseWindow` verallgemeinert: `-1`/`-2` leert ALLE Fensterpuffer, `EraseWindow(n)` fuer
  beliebiges `n >= 0` leert nur den Puffer dieses einen Fensters (vorher hartcodiert nur
  Fenster 1).

**Trace-Verifikation (ohne Spekulation, direkt nachgerechnet):** Fenster-1-Puffer zu diesem
Zeitpunkt 30x17px bei Zelle (0,0) (colSpan=4,rowSpan=2 bei 8x16px/Zelle), Fenster-0-Puffer
(`pic=2`) 126x84px bei Zelle (0,0) (colSpan=16,rowSpan=6). Berechnete Union: 16x6 Zellen =
**128x96px**. Trace zeigt exakt `RenderSixel 128x96px` an dieser Stelle — kein Zufall, sondern
der rechnerisch korrekte Beweis, dass beide Fenster tatsaechlich zu EINEM Bild vereint wurden,
statt dass eines das andere ueberschrieben haette.

Build: 0 Fehler. **304/304 Tests gruen** (295 + 9 neue: 4 `OverAt`, 5 `ComposeOverlapping`).
Commit `e3b7751`, gepusht.

**#53 — NEU ENTDECKT, NOCH NICHT GEFIXT: Kompass-9.-Ebene (`pic=481`) setzt die anderen 8
Ebenen INNERHALB von Fenster 1 zurueck, BEVOR Bug #52 ueberhaupt greift**

Waehrend der Verifikation von Bug #52 fiel auf: `pic=481` (die letzte der 9 Kompass-Ebenen) hat
eine ABWEICHENDE native Groesse (10x7px) gegenueber den anderen 8 (jeweils 45x40px) — vermutlich,
weil dieser Layer nur ein kleines Teilelement (einen einzelnen Stern-Zacken) enthaelt und im
Blorb auf die kleinstmoegliche Bounding-Box zugeschnitten wurde (uebliche Sprite-Optimierung).
Das triggert die (unveraenderte, bereits vor Bug #52 bestehende) Pro-Fenster-Reset-Heuristik
"Positions- ODER Groessenwechsel → neuer, leerer Puffer" — der Fenster-1-Puffer wird dadurch auf
NUR die 9. Ebene zurueckgesetzt, die anderen 8 (den eigentlichen bunten Kompass) verwirft er
vollstaendig, BEVOR Bug #52s fensteruebergreifendes Compositing ueberhaupt zum Zug kommt. Per
Trace bestaetigt: `WindowBuffer win=1 NEW key=(0,0) 30x17px` (30x17 = 10x7 skaliert) direkt NACH
den 8 vorherigen `merged`-Eintraegen bei 135x96px.

**Warum das nicht einfach durch Entfernen der Groessen-Bedingung gefixt werden kann:** Dieselbe
Groessen-Pruefung ist auch das, was Bug #44s Raum-Icon-Ersetzung funktionieren laesst (Fenster 0:
neues Zimmer, neues Icon in ANDERER Groesse → muss den ALTEN Raum-Icon ERSETZEN, nicht damit
vermischen — sonst Geister-Artefakte des alten Raums). Nur nach POSITION zu gehen (ohne
Groesse) wuerde Bug #44 wieder aufreissen. Die 9 Kompass-Ebenen (sollen sich mischen, trotz
Groessenunterschied) und aufeinanderfolgende Raum-Icons (sollen sich ERSETZEN, bei
Groessenunterschied) sehen aus Puffer-Sicht identisch aus — nur der zeitliche Kontext
unterscheidet sie: die 9 Kompass-Ebenen zeichnen innerhalb von ~2 Sekunden VOR dem ersten
Spieler-Zug, waehrend Raum-Icons durch SEPARATE Spielzuege (vermutlich `@read`/`@read_char`-
Zuggrenzen) getrennt sind. **Hypothese fuer den naechsten Chat (NICHT umgesetzt, nur diagnostisch
zu pruefen):** ein Turn-Grenzen-basiertes statt Groessen-basiertes Reset-Signal (z.B. "reset nur
nach einem `@read`/`@read_char`-Aufruf seit dem letzten Draw in diesem Fenster", statt bei jedem
Groessenwechsel) koennte beide Faelle richtig unterscheiden — birgt aber das Risiko, Bug #44
versehentlich zu regressieren, falls die Hypothese falsch ist. **Nicht spekulativ patchen** —
erst pruefen: liegt zwischen den 9 Kompass-Draws und dem naechsten Raum-Icon-Draw tatsaechlich
IMMER ein `@read`/`@read_char` (Trace nach `ReadLineAsync`/`ReadCharAsync`-Aufrufen absuchen),
bevor irgendetwas an der Reset-Heuristik geaendert wird.

**OFFEN — Text-Umfließen von Bildern (Bug #50, niedrigere Priorität laut Alexander):**
ZorkZero sendet sechs `@new_line`-Aufrufe nach dem Einleitungsabsatz, um bei einem ECHTEN
v6-Interpreter (Text neben Bild statt darunter, wie WinFrotz) Platz für die Wappen-Grafik zu
reservieren. Skald stapelt Bild und Text stattdessen — Bug #50 in Abschnitt 16 hat das
aufgeklärt (kein Cursor-Fehler, kein Bug #48/#49/#51-Zusammenhang), aber der eigentliche
Rendering-Strategie-Unterschied ist noch nicht behoben. Größerer Umbau (Fenster 0 müsste Text
mit reduzierter Breite neben aktiven Bild-Spans laufen lassen) — nach Bug #53 angehen.

**Empfohlener Diagnose-Workflow für den nächsten Chat (Bug #53, aus dieser Sitzung etabliert):**

```powershell
# Direktstart ohne Menü-Navigation (löst das GUI-Automatisierungsproblem aus Abschnitt 0.5
# dauerhaft):
cd C:\AI\Skald
$env:SKALD_IO_TRACE = "C:\AI\Skald\io-trace.log"
dotnet run --project .\src\Skald.Terminal\Skald.Terminal.csproj -- --story ZorkZero.z6
```

Für Bug #53: nach dem Kompass-Aufbau mindestens EINEN Spielzug ausführen (z.B. `look` + Enter),
dann Trace nach `ReadLineAsync`/`ReadCharAsync` UND `WindowBuffer win=0 NEW` (ein neues
Raum-Icon) absuchen — liegt zwischen dem letzten Kompass-`merged`-Eintrag und dem nächsten
Raum-Icon-`NEW`-Eintrag mindestens ein `ReadLineAsync`/`ReadCharAsync`-Aufruf? Falls JA bei
mehreren verschiedenen Räumen konsistent: Turn-Grenzen-Hypothese bestätigt, Reset-Heuristik
kann darauf umgestellt werden. Falls NEIN: Hypothese verworfen, neue Diagnose nötig.

Danach `ClaudeTools\Screenshot.exe` (s. 0.6) + `Filesystem:copy_file_user_to_claude` + `view`,
sowie `Select-String` gegen das Trace-Log. `ApplyWindowLayout`, `Print`, `WriteStyledTracked`,
`PrintLine`, `WriteStyled`, `PositionCursor`, `SetCursor`, `WindowBuffer`, `ComposeAndRender`
loggen inzwischen alle ausführlich (Roh- UND Zellen-Werte, Länge, Zeilenumbrüche,
Fastpath/Markup-Pfad). Bei GUI-Navigation IMMER `wt.exe new-tab --title X 'powershell' -NoExit
'-File' 'C:\...\script.ps1'` verwenden (ein `.ps1`-Skript-FILE, NICHT ein `-Command`-Inline-String
mit verschachtelten Anführungszeichen über mehrere Prozessebenen — das schlägt zuverlässig fehl,
siehe Abschnitt 0.5).


---

## Bug-Historie #30-58, volle Fassung (Kurzindex dazu: CLAUDE.md Abschnitt 16)

| # | Problem | Fix |
|---|---|---|
| 30 | Mehrfache "Fix wirkt nicht"-Meldungen trotz grünem Build — Ursache: veraltete Build-Artefakte (`publish\skald.exe` >1 Monat alt, `dist\win-x64\skald.exe` ebenfalls veraltet) wurden möglicherweise statt frisch gebautem Code ausgeführt | Kein Code-Fix — als Umgebungs-Fallstrick in Abschnitt 0 dokumentiert; PowerShell-MCP-Zugriff etabliert um Server-Verhalten direkt zu verifizieren statt zu spekulieren |
| 31 | **`GraphicMachine.Boot()`/`Restart()` setzten `_loop.PC` direkt auf `ResolveRoutineAddress(InitialPC)`** — das ist die Routinen-HEADER-Adresse (1-Byte Locals-Zähler), nicht die erste Instruktion. Jedes v6-Spiel crashte sofort bei der ALLERERSTEN Instruktion mit `Unknown opcode: class=Op2 op=0x00` (das Locals-Byte wurde als Opcode dekodiert) | `+ 1` ergänzt (analog zu `ExecutionLoop.EnterRoutine`s `_mem.ReadByte(addr++)`); v6 hat wie v5 keine Default-Value-Wörter nach dem Zähler-Byte |
| 32 | **`GraphicMachine.WriteInterpreterHeader` schrieb NUR Interpreter-Nummer/-Version/Std-Revision** — die Screen-/Font-Size-Header-Felder (`0x20`–`0x27`) und Flags1 blieben auf den Story-Datei-Defaults (meist 0). v6-Spiele berechnen Fenster-Layouts direkt aus diesen Feldern → erste Division durch die ungesetzte Font-Breite crasht mit `Division by zero (@div)`, bevor irgendein Spieltext ausgegeben wird | Felder analog zu `ClassicMachine`s v≥5-Zweig ergänzt (Screen-Breite/Höhe in Zeichen UND Pixel-Einheiten, Font-Breite/-Höhe=1, Flags1 Farbe/Sound/Stil/Timed-Input-Bits) — Modell "1 Pixel-Einheit = 1 Zeichenzelle" passend zur zeichenbasierten `IZMachineIO` |
| 33 | **`RealStoryTests.FindStory()` ging exakt 6 Verzeichnisebenen vom Test-Output-Ordner hoch** (`bin/Debug/net10.0/..×6/GAME/`) — landete dadurch EINE Ebene zu hoch (`C:\AI\GAME` statt `C:\AI\Skald\GAME`). Alle `RealStoryTests` (Zork1, Praxix, Trinity, Jigsaw, Czech, ZorkZero) liefen seitdem unbemerkt als No-Op-Skip durch (Test "bestand", weil er nie wirklich lief) — keine dieser Story-Dateien wurde je tatsächlich gegen den Interpreter getestet | Robuste Verzeichnis-Aufwärtssuche (`DirectoryInfo.Parent`-Schleife bis `GAME/{name}` gefunden) statt fixer `..`-Anzahl; deckte beim ersten echten Lauf sofort Bug #31 und #32 auf |
| 34 | **`Op_SetColour` warf `(byte)ops[1]` auf 16-Bit-Werte ohne Bereichsprüfung** — der True-Colour-Sonderwert `0xFFFF`/-1 ("die Farbe, die geerbt worden wäre", von ZorkZero beim Menü-Rendering verwendet) wurde zu Index 255 verstümmelt. `ZColor.ToCss()` liefert für unbekannte Indizes den bloßen String `"inherit"` (gedacht für Web/CSS) zurück, der dann in `TerminalIO.WriteStyled` zu Spectre-Markup `[... on #inherit]` zusammengesetzt wurde — Spectre.Console wirft beim Parsen `Invalid hex color '#inherit'`, was den kompletten Step()-Aufruf crashte (`Execution error at PC=...`). Sichtbar erst NACH dem Fix von Bug #31/#32, da ZorkZero vorher gar nicht so weit kam | `Op_SetColour` aufgeteilt in `ResolveSetColourValue`/`DecodeTrueColour`: Werte 0/1/0xFFFF/10–15 → `ZColor.Default` (sicherer Fallback), 16–65534 → echte 15-Bit-RGB-Dekodierung (5 Bit/Kanal) zu Hex-`ZColor`. Zusätzlich `WriteStyled` mit `try/catch`-Fallback auf Klartext abgesichert, damit ein zukünftiger unerwarteter Markup-Fehler nie wieder den ganzen Spiel-Loop crasht. 4 neue Tests (`Op_SetColour_*`) |
| 35 | **`TerminalGraphicIO.DrawPicture`/`ErasePictureArea` ignorierten ihre `x`/`y`-Parameter komplett** — jedes Bild wurde einfach an der aktuellen Cursor-Position gezeichnet, gefolgt von einem Zeilenumbruch. ZorkZeros Banner/Rahmengrafik besteht aus mehreren `draw_picture`-Aufrufen an UNTERSCHIEDLICHEN Pixel-Positionen (Eckstücke, Bordertexturen etc.), die dadurch alle einfach untereinander in Spalte 0 gestapelt wurden, statt das komponierte Bild zu ergeben — sichtbar als Stapel kleiner Bildfragmente links statt eines zusammenhängenden Rahmens (Vergleich mit WinFrotz bestätigte den visuellen Unterschied) | Neue private `PositionCursor(x,y)`-Methode (gleiche 1-Pixel-Einheit=1-Zeichenzelle-Konvention und Window-Offset-Logik wie `TerminalIO.SetCursor`) wird jetzt vor jedem Render-Aufruf in `DrawPicture` und vor jeder Zeile in `ErasePictureArea` aufgerufen; `_activeWindow` und `FlushWordBuffer()` in `TerminalIO` von `private` auf `protected` angehoben, damit die Subklasse darauf zugreifen kann |
| 36 | **`ApplyWindowLayout` (IGraphicIO) war in `TerminalGraphicIO` eine reine No-Op-Methode**, obwohl `ExecutionLoop.NotifyLayout()` sie bei jeder Fenster-Änderung korrekt mit `Windows.Snapshot()` aufruft — die echten v6-Fensterpositionen (8 unabhängige Fenster mit eigenem Y/X/Height/Width) erreichten die Terminal-Ausgabe also nie. Zusätzlich aktualisierte `Op_SplitWindow` (klassisches v3-5-Opcode, von ZorkZero/Journey für die Banner-Fläche statt `window_size` genutzt, siehe Standard 1.1 §8.6.2-Kommentar) NIE den `WindowManager`-Zustand — Fenster 1 blieb dort dauerhaft auf Höhe 0, selbst nachdem `_io.SplitWindow(n)` (das alte Zwei-Fenster-Modell) korrekt reagiert hatte. Ergebnis: Status-/Banner-Text und Bilder landeten an falschen Bildschirmpositionen, teils überlappend mit dem Haupttext (sichtbar als verstümmelter Text "he hall…illed" statt "The hall…filled") | Drei Teile: (1) `WindowManager.TileSplit(upperLines)` neu — bildet das v6-Tiling-Verhalten von `split_window` nach (Fenster 1 oben mit gegebener Höhe, Fenster 0 direkt darunter mit gekürzter Höhe), `Op_SplitWindow` ruft das jetzt zusammen mit `NotifyLayout()` auf. (2) `TerminalGraphicIO.ApplyWindowLayout` speichert die Snapshot-Daten jetzt tatsächlich; neue `GetWindowOrigin(window)`-Hilfsmethode liefert den echten Fenster-Ursprung. (3) `TerminalIO.SetCursor` zu `virtual` gemacht und in `TerminalGraphicIO` überschrieben, um `GetWindowOrigin` statt des alten hartcodierten Zwei-Fenster-Modells zu nutzen; `PositionCursor`/`ErasePictureArea` ebenfalls umgestellt. `GraphicMachine.Boot()`/`Restart()` pushen jetzt zusätzlich einen initialen Snapshot, damit auch vor dem ersten `split_window`/`window_size`-Aufruf korrekte Daten vorliegen. 9 neue Tests (`WindowManagerTests`) |
| 37 | **Window-1-Positionierung nutzte `Console.WindowTop` direkt als Anker, bei JEDEM `SetCursor`/`DrawPicture`-Aufruf frisch neu abgefragt** — `WindowTop` ist aber kein fester Wert, sondern der aktuelle Scroll-Versatz des sichtbaren Viewports im Scrollback-Puffer und wächst, sobald Fenster-0-Text den Bildschirm weiterscrollt. Sichtbarer Effekt: Ein früh gezeichnetes Banner blieb oben korrekt, aber eine ZWEITE Fenster-1-Beschriftung ("Banquet Hall"-Raumüberschrift), die NACH mehreren Zeilen Raumbeschreibungstext folgte, landete dutzende Zeilen tiefer auf einer zweiten "Seite" — völlig getrennt vom zugehörigen Icon, obwohl beide eigentlich nebeneinander stehen sollten (bestätigt durch Vergleichsscreenshots über den Bildschirm-Scroll-Verlauf hinweg) | Neues `_screenTopRow`-Feld in `TerminalGraphicIO`: `Console.WindowTop` wird nur EINMAL gecacht (`ScreenTopRow()`-Helper) und danach für `SetCursor`/`PositionCursor`/`ErasePictureArea` konsistent wiederverwendet, statt bei jedem Aufruf neu abgefragt zu werden — Fenster 1 bleibt damit für die gesamte Sitzung an der gleichen physischen Bildschirmzeile fixiert, wie es ein echter v6-Interpreter rendert. `TerminalIO.EraseWindow` zu `virtual` gemacht; Override in `TerminalGraphicIO` setzt den Anker bei einem Vollbild-Clear (`-1`/`-2`) zurück, damit ein neuer "Bildschirm-Frame" korrekt neu verankert wird |
| 38 | **`_column` (Wortumbruch-Tracker für `Print()`/`WriteStyledTracked`) ist ein EINZIGES, fensterUNabhängiges Feld, das von `SetCursor` nie aktualisiert wurde.** Nach Fenster-0-Text blieb `_column` z.B. bei 70 stehen; ein anschließendes `@set_cursor` nach Fenster 1 (z.B. für "Banquet Hall") änderte nur die ECHTE Cursor-Position, nicht `_column` — der nächste `Print()`-Aufruf hielt die Zeile dadurch fälschlich für "fast voll" und schrieb VOR dem eigentlichen Text noch einen Zeilenumbruch (`Console.Write('\n')`), der die echte Cursor-Position wieder von der gerade gesetzten Stelle wegschob — sichtbar als Text, der an einer völlig falschen Stelle (meist eine Zeile zu tief) auftaucht | `_column` von `private` auf `protected` angehoben; sowohl die Basisimplementierung `TerminalIO.SetCursor` als auch der `TerminalGraphicIO`-Override setzen `_column` jetzt direkt nach `Console.SetCursorPosition` auf die neue Spalte, damit der Wortumbruch-Tracker nie mit einer fenster-fremden, veralteten Position rechnet |
| 39 | **`Op_SetCursor` gab den Spalten-Operanden unsigned weiter** — ZorkZeros Statuszeile nutzt eine in der schriftlichen Standard-Doku nicht dokumentierte, aber real existierende v6-Konvention: eine NEGATIVE Spalte bedeutet "N Einheiten vom RECHTEN Fensterrand", zum Rechtsausrichten von Text (z.B. "Score: 0"). Per Diagnose-Trace (`SKALD_IO_TRACE`) zweifelsfrei nachgewiesen: `SetCursor(v6) ... col=65527` gefolgt von `EXCEPTION The value must be greater than or equal to zero...` — 65527 ist -9 als signed 16-Bit-Wert. Die Exception wurde verschluckt, der Cursor blieb an der alten Position stehen, der nächste `Print()`-Aufruf landete dadurch direkt neben dem vorherigen Text statt rechtsbündig (erklärt "Sc0" direkt nach "Moves:0" und "Flatheadia" zu nah am Banner). Windows-Frotz-Changelog bestätigt unabhängig, dass ZorkZero bekannte Sonderfälle bei Fenster-Opcodes braucht | `Op_SetCursor` konvertiert Zeile UND Spalte jetzt korrekt zu `(short)` vor der Weitergabe; `TerminalGraphicIO.SetCursor` löst negative Spalten über eine neue `GetWindowWidth()`-Hilfsmethode zum rechten Fensterrand auf. Zusätzlich die im Standard explizit dokumentierte Zeilen-Sonderbedeutung ergänzt: `row=-1`/`row=-2` schalten den Cursor aus/ein statt als Position interpretiert zu werden. Defensive Prüfung gegen zu wenige Operanden (1-Operand-Toggle-Form) ergänzt. 2 neue Tests (`Op_SetCursor_*`); `MockIO` um `LastCursorRow`/`LastCursorCol`-Tracking erweitert |
| 40 | **`Op_DrawPicture`/`Op_ErasePicture` defaulteten WEGGELASSENE y/x-Operanden auf `1` statt `0`.** Per Spec bedeutet `0` für y ODER x "aktuelle Cursor-Position auf dieser Achse verwenden" — ZorkZero lässt y/x bei JEDEM Inline-Icon, das in die scrollende Fenster-0-Textausgabe gezeichnet wird, bewusst weg ("zeichne hier, wo ich gerade bin"). Durch den falschen Default wurde das stattdessen als "absolute Fenster-0-Ursprungsposition (1,1)" interpretiert — die zu diesem Zeitpunkt längst weggescrollt war. Der Picture-Block wurde dadurch oben ins Leere/auf alten Inhalt gezeichnet, während der nachfolgende Text ("The hall is filled...") an der ECHTEN aktuellen Position weiterlief — erklärt das seit Bug #35 verfolgte "Text überschreibt Sixel-Grafik"-Symptom (per `SKALD_IO_TRACE` zweifelsfrei: alle Fenster-0-Icons zeigten `x=1 y=1`, während Fenster-7/1-Bannerstücke mit EXPLIZITEN, variierenden Koordinaten wie `x=284 y=35` korrekt funktionierten) | Default in beiden Opcodes von `1` auf `0` korrigiert. `TerminalGraphicIO.PositionCursor`/`ErasePictureArea` behandeln `x==0`/`y==0` jetzt pro Achse unabhängig als "aktuelle Cursor-Koordinate beibehalten" (über neue `IoTrace.SafeCursorLeft()`/`SafeCursorTop()`-Hilfsmethoden) statt es als Fensterursprung zu behandeln. `MockIO` implementiert jetzt `IGraphicIO` (mit `LastPicX`/`LastPicY`/`LastEraseX`/`LastEraseY`-Tracking) statt nur `IZMachineIO`. 3 neue Tests |
| — | **Korrektur zu Bug #40:** Ein frischer `SKALD_IO_TRACE`-Lauf NACH diesem Fix zeigte weiterhin `DrawPicture pic=216 x=1 y=1 win=0` — ZorkZero sendet bei diesen Inline-Icons also tatsächlich EXPLIZIT `(1,1)`, nicht weggelassen. Der Fix war trotzdem korrekt und spec-konform, behob aber NICHT das gemeldete Symptom. Echte Ursache: Bug #41 |
| 41 | **`RenderSixel` rückte nach jedem Bild IMMER nur exakt eine Terminalzeile vor** (ein einzelnes `Console.WriteLine()`), unabhängig von der tatsächlichen Bildhöhe. Sixel-Bilddaten werden vom Terminal in ECHTEN Pixeln anhand der REALEN Font-Pixelhöhe positioniert, nicht nach unserer "1 Einheit = 1 Zeichenzelle"-Konvention. Ein 21px hohes Icon (z.B. `pic=216`) kann bei realer Fonthöhe durchaus 2 Terminalzeilen einnehmen — wir rückten aber nur 1 vor, wodurch die zweite visuelle Bildzeile in die direkt folgende Textzeile hineinragte und deren erste Zeichen verdeckte ("The hall is f" → "he hall...illed"). Das war seit Bug #35 die eigentliche Ursache des "Text überschreibt Sixel-Grafik"-Symptoms; Bug #40 war eine echte, aber unabhängige Spec-Korrektur. Zusätzlich entdeckt: zu hohe Bannerstücke (166px) berechneten Zielzeilen außerhalb des tatsächlichen Konsolenpuffers — `Console.SetCursorPosition` warf, wurde verschluckt, das Stück blieb ungezeichnet | `RenderSixel` berechnet jetzt `rowsOccupied = ceil(bildhöhe/16)` (gleiche 16px/Zeile-Annahme wie beim Downscale-Budget) und positioniert den Cursor explizit dorthin statt blind eine Zeile vorzurücken. Neue `ClampToBuffer(col,row)`-Hilfsmethode begrenzt JEDE Zielposition (`SetCursor`, `PositionCursor`, `ErasePictureArea`, Sixel-Nachpositionierung) auf die echten `Console.BufferWidth/Height`-Grenzen, damit zu große Werte nicht mehr lautlos eine Exception auslösen und das Zeichnen komplett ausfallen lassen |
| 42 | **Bild-Koordinaten/-Größen (`draw_picture` x/y, native PNG-Pixelmaße) wurden 1:1 als Zeichenzellen behandelt, sind aber im Blorb-"Reso"-Referenzauflösungssystem gemeint** (für ZorkZero per direktem Byte-Parsing bestätigt: `ResoWidth=320 ResoHeight=200`, klassische Mac/Apple-II-Referenzauflösung). Ein Banner-Stück mit `y=35, height=166px` ergibt auf einem ~30-zeiligen Terminal voll unskaliert Unsinn (35 ist schon fast der ganze Bildschirm, 166 fünfmal mehr als der Bildschirm hoch ist) — erklärt sowohl die frühere Nutzerbeobachtung "Grafiken wirken zu klein" (Bilder wurden in nativer Blorb-Pixelgröße gesendet, ohne Hochskalierung auf die tatsächliche Terminal-Pixelfläche) als auch die Positionsfehler bei den Bannerstücken. Zusätzlich entdeckt: `WindowManager.Initialise()` setzte `P_Y`/`P_X`/`P_WIDTH` NUR für Fenster 0/1 — Fenster 2–7 blieben beim Array-Default 0, was `GetWindowOrigin(7)` einen falschen Ursprung `(-1,-1)` lieferte, sobald ein Spiel (wie ZorkZeros Banner-Kompositing in Fenster 7) eines dieser Fenster nutzte, bevor `move_window`/`window_size` je dafür aufgerufen wurde | Neue `IGraphicIO.SetPictureReference(resoW,resoH)`-Methode (von `GraphicMachine.Boot()`/`Restart()` aufgerufen, wenn der Blorb einen Reso-Chunk hat) informiert den Terminal-Host über die Referenzauflösung. `TerminalGraphicIO` skaliert ab jetzt AUSSCHLIESSLICH bild-bezogene Werte (Position via `PicCellScale()`, Bildgröße via `PicPixelScale()` + neue Nearest-Neighbour-`Resize()`-Methode) proportional zur tatsächlichen Terminal-Pixelfläche — die Text-Cursor-Logik (`SetCursor`, bereits erfolgreich funktionierend) bleibt bewusst UNVERÄNDERT, um nichts Funktionierendes zu riskieren. `WindowManager.Initialise()` setzt jetzt auch für Fenster 2–7 einen gültigen Y=1/X=1/Width-Ursprung. 3 neue Tests |
| 43 | **Transparenz beim Bild-Kompositing fehlte in DREI unabhängigen Schichten** (Details und Verifikationsnachweise in Abschnitt 0.3). (1) `PngDecoder.cs` parste den PNG-`tRNS`-Chunk nie — bei indizierten (Color-Type 3) PNGs, wie sie ALLE Blorb-Bilder verwenden, wurde die als transparent markierte Palette-Farbe (Index 0, das Layering-Farbschlüssel für mehrschichtige Bilder) immer als deckendes Schwarz dekodiert. (2) `SixelEncoder.cs`s DCS-Einleitung (`ESC P q`) ließ den P2-Parameter weg — Terminal-Default (P2=0) füllt nicht gesetzte Pixel mit der Hintergrundfarbe (deckend), nicht transparent. (3) `RenderHalfBlock` (ANSI-Fallback ohne Sixel-Unterstützung) verwarf den Alpha-Kanal komplett, jede Zelle wurde immer deckend gemalt. Zusammen führte das dazu, dass JEDE nachfolgende Bildebene eines mehrschichtigen Blorb-Bildes die vorherige komplett überschrieb, statt sich transparent zu überlagern — sichtbar als flacher, einfarbiger Fleck statt des komponierten Bildes (per Ground-Truth-Komposit aus den rohen Blorb-Bytes zweifelsfrei nachgewiesen, Technik in Abschnitt 0.4) | `PngDecoder`: `tRNS`-Chunk wird geparst und pro Index (Color-Type 3) bzw. per Einzelwert (Color-Type 0/2) als Alpha angewendet. `SixelEncoder`: Einleitung auf `ESC P0;1;0q` (P2=1, "aktuellen Bildschirminhalt bei ungesetzten Pixeln beibehalten") geändert. `RenderHalfBlock`: vollständig transparente Zellen werden per Cursor-Vorwärtsbewegung (`CSI n C`) übersprungen statt überschrieben; halbtransparente Zellen nutzen das passende obere/untere Halbblock-Zeichen ohne Hintergrund-Escape. 4 neue Tests (`PngDecoderTests.cs`), `SixelEncoderTests.cs` erweitert. Isoliert verifiziert: Byte-genauer Match gegen PIL-Referenzdekodierung (Decoder) und eigenständiger Sixel-Transparenztest (Encoder) |
| 44 | **Fenster-0-Bilder nutzten denselben gepinnten Bildschirm-Anker wie Fenster 1**, obwohl der nur für Fenster 1 gedacht war (Bug #37: `Console.WindowTop` einmalig cachen, damit Fenster 1 visuell fixiert bleibt, während Fenster 0 darunter scrollt). `PositionCursor`s `y!=0`-Zweig (genutzt von ALLEN Fenstern, nicht nur Fenster 1) griff bei JEDEM nicht-Null-y auf diesen gepinnten, EINMALIG zu Sitzungsbeginn gecachten Wert zurück. ZorkZero zeichnet seine gewöhnlichen Inline-Raumicons (`pic=2`, `pic=216`) in FENSTER 0 mit explizitem `y=1` (nicht der `y=0`-"aktuelle Cursorposition"-Konvention, die Bug #40 für alle Inline-Icons annahm) — dadurch zielten diese Bilder auf die Bildschirmzeile, an der die Konsole BEI SESSION-START stand, nicht auf die nach mehreren Zeilen Raumbeschreibungstext längst aktuell sichtbare Position. Die Bilder wurden zwar fehlerfrei gezeichnet, landeten aber in längst weggescrolltem Scrollback-Puffer-Bereich — ohne jede Fehlermeldung spurlos unsichtbar | Neue `EffectiveScreenTopRow()`-Methode: liefert für Fenster 0 die LIVE `Console.WindowTop`-Position (neu abgefragt bei jedem Aufruf, folgt dem tatsächlichen Scroll-Stand), für alle anderen Fenster weiterhin den gepinnten Bug-#37-Anker. Ersetzt an den drei Aufrufstellen `SetCursor`, `PositionCursor`, `ErasePictureArea`. **Live verifiziert:** `pic=2` (Lord-Dimwit-Wappen-Icon) ist nach dem Fix korrekt positioniert UND vollständig farbig sichtbar (vorher: komplett unsichtbar). **Bekanntes Folgeproblem (gefixt als Bug #45, s.u.):** Fenster 1 selbst hat ein ähnliches, aber komplizierteres Problem — es wird sowohl als dauerhaft gepinnte Statuszeile ("Moves:"/"Score:") als auch für raumgebundene dynamische Icons wiederverwendet, und ein einfaches "Fenster≠0 → live" reicht dort nicht |
| 45 | **Halbblock-Fallback (`RenderHalfBlock`) konnte mehrschichtige Bilder architektonisch nicht korrekt darstellen** (Details in Abschnitt 0.3; **live verifiziert** — Kompass zeigt korrekt N/E/S/W in mehrfarbiger Komposition statt einheitlichem Gelb/Schwarz, Halbblock-Pfad). Die Positionierung (Bug #44) und Transparenz-Dekodierung/-Kodierung (Bug #43) waren beide nachweislich korrekt — der eigentliche Fehler lag eine Ebene tiefer: `RenderHalfBlock` rief für JEDE der 9 PNG-Ebenen des ZorkZero-Kompass-Icons einen EIGENSTÄNDIGEN `Console.Write()`-Aufruf an derselben Bildschirmposition auf. Eine Terminal-Zeichenzelle kann aber nur EIN Glyph + EIN Vordergrund-/Hintergrundfarbpaar gleichzeitig halten — anders als beim Sixel-Pfad, wo das TERMINAL SELBST pixelgenau kompositiert (DCS P2=1, Bug #43). Jede neue Ebene überschrieb die vorherige Zelle daher VOLLSTÄNDIG statt sich transparent darüberzulegen, die zuletzt gezeichnete Ebene "gewinnt" jede Zelle komplett — erklärt exakt das beobachtete Symptom (nur Gelb/Schwarz statt bunter Kompass) | Neue Console-freie, eigenständig testbare Klasse `Skald.Sound.ImageCompositor` (`ImageCompositor.cs`) mit statischer Methode `Over(src,dst)` — Standard-"src over dst"-Alpha-Blending (identisch zu PILs `Image.alpha_composite`). `TerminalGraphicIO` hält jetzt einen persistenten In-Memory-Composite-Puffer (`_compositeBuffer`/`_compositeKey`) für den Halbblock-Pfad: jede neue Bildebene wird VOR dem Rendern auf den bisherigen Puffer-Stand alpha-kompositiert (`CompositeForHalfBlock`-Methode), Puffer-Reset bei Positionswechsel oder `EraseWindow`(Fenster 1/Vollbild). Sixel-Pfad bewusst UNVERÄNDERT gelassen. `RenderHalfBlock` hat jetzt `IoTrace`-Logging (vorher unlogged). 5 neue Tests (`ImageCompositorTests.cs`), darunter 9-Ebenen-Regressionstest. 292/292 Tests grün, Commit `f69728d` |
| 46 | **Sixel-Bilder in Fenster 1 erschienen systematisch ~20 Spalten zu weit rechts**, trotz `PositionCursor target=(0,0)` im Trace. Root Cause: `Console.SetCursorPosition` (Win32 `SetConsoleCursorPosition`) und stdout-Pipe-Bytes laufen in Windows Terminals ConPTY-Modell über ZWEI GETRENNTE KANÄLE/Threads ohne Reihenfolge-Garantie — gepufferter Vortext (z.B. Score-"0") konnte den VT-Cursor nach dem Win32-Cursor-Move noch weiterbewegen, sodass der nachfolgende Sixel-DCS am falschen (Post-Text-)Ort startete. Fenster 0/7 unbetroffen, da dort kein Text unmittelbar vor dem Bild gepuffert war | `PositionCursor` ruft für Sixel-Bilder kein Win32 `SetCursorPosition` mehr auf. Stattdessen: ANSI-CUP (`ESC[r;cH`) in denselben `Console.Out`-Buffer wie die nachfolgenden Sixel-Bytes schreiben, EINMALIGER Flush — garantierte Reihenfolge durch dieselbe Pipe. `_pictureTargetRow`/`_pictureTargetCol` als Instanzfelder für `RenderSixel`s `startRow`/`startCol` (statt `Console.CursorTop`, das ohne Win32-Call veraltet wäre). Post-Sixel-Repositionierung ebenfalls via CUP; abschließender Win32-Sync NACH dem Flush für nachfolgende Textausgaben. Commit `e040322`. **Live verifiziert in dieser Sitzung:** frischer `SKALD_IO_TRACE`-Lauf zeigt für alle 9 Kompass-Ebenen konsistent `target=(0,0)` ohne Drift; Screenshot bestätigt korrekte Position |
| 47 | **Sixel-Pfad hatte — anders als der Halbblock-Pfad seit Bug #45 — KEIN In-Memory-Compositing.** Jede der 9 ZorkZero-Kompass-Ebenen wurde als eigenständige Sixel-DCS-Sequenz an dieselbe Position gesendet, in der Annahme, das Terminal würde Transparenz (P2=1) zuverlässig PIXEL-BY-PIXEL über mehrere SEPARATE Bilder hinweg kompositieren — ein isolierter 2-Bilder-Test während Bug #43 hatte das bestätigt, aber bei NEUN separaten Bildern an derselben Position innerhalb von ~40ms (reale ZorkZero-Sequenz) versagt das reproduzierbar: nur eine Farbe (Gelb/Schwarz) sichtbar statt der vollen Komposition, obwohl Position (Bug #46) UND einzelne PNG-Dekodierung (Bug #43) beide nachweislich korrekt waren. Verifiziert mit eigenständigem Testprogramm `ClaudeTools/SixelLayerTest`, das die 9 echten Blorb-Ebenen direkt per `SixelEncoder` an dieselbe Terminalposition schreibt, komplett unabhängig von `TerminalGraphicIO`s Positionierungs-/Timing-Code — zeigt IDENTISCHES falsches Ergebnis, was Terminal-seitiges Cross-Image-Sixel-Compositing als Ursache eingrenzt (nicht unser Decoder/Encoder) | Sixel-Pfad nutzt jetzt denselben persistenten Composite-Puffer wie der Halbblock-Pfad (Methode umbenannt: `CompositeForHalfBlock` → generisches `CompositeLayer`, von BEIDEN Renderpfaden aufgerufen). Jede Bildebene wird VOR dem Sixel-Rendern auf den bisherigen In-Memory-Puffer alpha-kompositiert (`Skald.Sound.ImageCompositor.Over`, bereits unit-getestet seit Bug #45); `RenderSixel` bekommt dadurch bei jedem Aufruf bereits das VOLLSTÄNDIGE, korrekt komponierte Bild bis zu diesem Zeitpunkt — kein Verlass mehr auf zuverlässiges Terminal-seitiges Compositing über viele Ebenen nötig. Build: 0 Fehler, 292/292 Tests grün (unverändert, da reine Pfad-Umleitung ohne neue Testfälle). **Live bestätigt:** Kompass zeigt jetzt tatsächlich einen bunten Kompass (nicht mehr nur Gelb/Schwarz). **Anschließend neuer Befund (Bug #48):** Position/Größe von Kompass UND allen anderen Text-/Grafikelementen stimmen weiterhin nicht mit der WinFrotz-Referenz überein |
| 48 | **`GraphicMachine.WriteInterpreterHeader` meldete dem Spiel eine "Bildschirmgröße" in reinen Zeichen-Einheiten (z.B. 120x30 bei Alexanders Terminal) mit Font-Größe 1x1 ("1 Pixel-Einheit = 1 Zeichenzelle", ursprünglich Bug #32).** Per Z-Machine Standard §8.4.2 ist das zwar technisch erlaubt ("anything from character sizes down to individual pixels"), aber §8.8 erwartet, dass das SPIEL selbst seine Fenster-/Banner-Layout-Entscheidungen (Größe/Position von window_size/split_window, in DENSELBEN "units" wie Bildschirm-/Font-Größe) proportional aus diesen Header-Feldern berechnet. Ein winziges "120x30-Pixel"-Spielfeld liefert dieser Proportionalrechnung keine sinnvolle Auflösung. Bug #42 führte bereits eine Reso-basierte (320x200 -> echte Terminal-Pixelfläche) Skalierung NUR für das Bild-Blitting ein, bewusst ohne die Text-Fenstergeometrie anzufassen — mit dem Ergebnis, dass Bilder (Bug #42/#47) proportional zur ECHTEN Terminalgröße erscheinen, während Fenstergrenzen (die bestimmen, wo Text umbricht, wie hoch Fenster 1/7 sind) weiterhin an der winzigen Zeichen-Einheit hängen — zwei inkonsistente Maßstäbe für denselben visuellen Raum, exakt passend zum gemeldeten Symptom "ALLE Text- und Grafikelemente falsch proportioniert". **Live getestet, EIN Folgebug gefunden und gefixt (Bug #49), EIN separater Befund bleibt offen** (Details Bug #49 und Abschnitt 0.3) | Neue `IGraphicIO.FontPixelWidth`/`FontPixelHeight`-Properties (Default 1x1 für Rückwärtskompatibilität nicht-terminalbasierter Hosts; `TerminalGraphicIO` meldet 8x16, denselben Wert, den `PicPixelScale()` bereits seit Bug #42 für Bilder verwendet — jetzt aus EINER gemeinsamen Quelle statt zweier unabhängiger Magic Numbers). `WriteInterpreterHeader` meldet jetzt echte pixeläquivalente Bildschirm-/Font-Größe (0x22/0x24/0x26/0x27); 0x20/0x21 (Zeichen-basierte Felder) bleiben unverändert. `GraphicMachine.Boot()`/`Restart()` initialisieren `WindowManager` jetzt ebenfalls mit den ECHTEN Pixel-Dimensionen statt Zeichen-Anzahl. `TerminalGraphicIO.GetWindowOrigin`/`GetWindowWidth` konvertieren die daraus resultierenden Pixel-Werte aus `WindowManager` beim Lesen zurück in Zeichenzellen (÷ FontPixelWidth/Height) — alle Aufrufer (`SetCursor`, `PositionCursor`, `ErasePictureArea`) bleiben unverändert, da sie bereits zellenbasierte Ursprungswerte erwarteten. `Op_SplitWindow`/`Op_WindowSize`/`Op_MoveWindow` bleiben unverändert (reine Passthrough-Aufrufe an `WindowManager`, keine Einheiten-Annahme dort). Per Standard §8.8.4.1/§8.8.3.2 verifiziert: `split_window`s Parameter ist in v6 in DENSELBEN "units" wie alle Fenstereigenschaften, NICHT hartkodiert "Zeilen" wie in v3-5 — die Umstellung ist damit spec-konform, keine Sonderbehandlung für `TileSplit` nötig. 3 neue Tests (`GraphicMachineHeaderTests.cs`), `MockIO` um `FontPixelWidth`/`FontPixelHeight` (settable, Default 1x1) und `LastWindowLayout`-Tracking erweitert. Build: 0 Fehler, 295/295 Tests grün |
| 49 | **`TerminalGraphicIO.SetCursor` addierte `@set_cursor`s row/column-Operanden weiterhin direkt als Zeichenzellen zum (nach Bug #48 jetzt korrekt in Zellen umgerechneten) Fenster-Ursprung** — aber seit Bug #48 sendet das Spiel diese Operanden in ECHTEN PIXELN (dieselben "units" wie Fensterursprung/-größe, Standard §8.8), nicht mehr in Zellen. Per frischem `SKALD_IO_TRACE` zweifelsfrei nachgewiesen: `SetCursor(v6) win=1 row=9 col=129 ... -> target=(119,8)` — Spalte 119 von 120 (fast am rechten Rand) UND Zeile 8 (acht Zeilen TIEF im Haupttext von Fenster 0) statt der beabsichtigten Statuszeile. Sichtbar als schwarze Textblock-Artefakte, ein verrutschter `>`-Eingabeprompt mitten im Ausgabetext, und generell verwürfelte Cursor-Positionen — PositionCursor (für Bilder) war NICHT betroffen, da es über `PicCellScale()` einen komplett separaten, von Bug #48 unberührten Reso-basierten Umrechnungsweg nutzt | `SetCursor` konvertiert `row`/`column` jetzt direkt nach den `-1`/`-2`-Sonderfällen (Cursor aus/an) von Pixeln zu Zellen (`(row-1)/FontPixelHeight+1`, analog für column über `FontPixelWidth`), BEVOR die unveränderte, bereits zellenbasierte Logik darunter (negative Spalte = rechtsbündig, Fenster-Ursprung-Addition) läuft. Negative Spalten (Bug #39s Rechtsbündig-Konvention) werden als Pixel-Delta skaliert (`column/FontPixelWidth`), nicht als 1-basierte Position. Rechnung gegen den Trace verifiziert: row=9,col=129 ergibt jetzt Zelle row=1,col=17 statt der kaputten (8,119). Kein dedizierter Unit-Test (Console-Interaktion, wie bei `TerminalGraphicIO`s anderen Rendering-Methoden üblich nur per Live-Trace/Screenshot verifizierbar, nicht per Mock) — Build: 0 Fehler, 295/295 Tests grün (unverändert). **Live getestet: Statuszeile zeigt jetzt "Flatheadia"/Score korrekt oben rechts (vorher leer)** — klarer Fortschritt. **Separater, davon UNABHÄNGIGER Befund (noch offen, nicht gefixt):** Kompass (Fenster 1) und Wappen-Icon `pic=2` (Fenster 0) landen laut Trace BEIDE bei Ursprung (0,0) und überschreiben sich direkt zu Sitzungsbeginn — NICHT neu durch Bug #48 verursacht (dasselbe Muster findet sich identisch in JEDER früheren Trace-Sitzung dieses Projekts, auch lange vor Bug #48). Ursache: Fenster 1 bekommt über `split_window`/`window_size`/`move_window` NIE eine Höhe/Position ungleich dem Default (`Y=1 X=1 Height=0`) — bestätigt durch `ApplyWindowLayout`-Logübereinstimmung über ALLE bisherigen Testsitzungen hinweg. Fenster 0 wird dadurch nie nach unten verschoben, um Platz für Fenster 1 zu reservieren. Warum ZorkZero Fenster 1 nie explizit positioniert/dimensioniert, ist ungeklärt. **DRITTER, ebenfalls unabhängiger Befund (noch offen, NEU entdeckt beim selben Live-Test):** Die "Banquet Hall"-Überschrift in Fenster 0 landet bei `real=(0,14)` statt der erwarteten ~Zeile 9 (direkt nach dem 3-zeiligen Einleitungsabsatz) — sichtbar als große Lücke im Screenshot. Anders als beim Statuszeilen-Text (Fenster 1) gibt es hier KEINEN expliziten `SetCursor`-Aufruf im Trace zwischen dem letzten `WriteStyledTracked WRAP` (Zeile 7) und dem `Print`-Aufruf für "Banquet Hall" — die Zeile wird also rein durch NATÜRLICHEN Textfluss (vermutlich eingebettete Zeilenumbrüche im gedruckten String, oder Zeilen-Vorschub durch ein vorangehendes Bild) erreicht, NICHT durch Bug #49s Mechanismus. Zum Vergleich: VOR Bug #48/#49 lag dieselbe Stelle bei `real=(0,29)` (ganz unten im 30-Zeilen-Fenster) — der Wert hat sich also durch die Änderungen verschoben (nicht identisch geblieben), ist aber weiterhin falsch. Verdächtige Stellen für die nächste Untersuchung: `RenderSixel`s `rowsOccupied`-Berechnung (hängt an `FontPixelHeight`) oder `WriteStyledTracked`s Wortumbruch-Tracking (nutzt `GetWindowWidth`, seit Bug #48 pixel-konvertiert). **NICHT spekulativ patchen** — nächster Schritt: vollständigen (nicht auf "…" gekürzten) Print-Text zwischen Absatz und Überschrift einsehen bzw. gezielt zählen, wie viele Zeilenvorschübe zwischen `real=(115,7)` und `real=(0,14)` tatsächlich verarbeitet werden, um den Mechanismus zu isolieren |
| 50 | **AUFGEKLÄRT (kein Bug):** `PrintLine()` (das `@new_line`-Opcode, Z-Machine-Standard §15) hatte als EINZIGE der Text-Ausgabe-Methoden KEIN `IoTrace`-Logging — anders als `Print()`/`WriteStyledTracked()`. Nach Ergänzung des Loggings zeigt ein `--story`-Direktstart (s. rechte Spalte) zweifelsfrei: der Einleitungsabsatz endet exakt bei `real=(15,8)` — GENAU wo die eigene Spalten-Rechnung es vorhersagt (2 Umbrüche, beide korrekt nachvollzogen) — und das Spiel ruft DANACH sechsmal `@new_line` auf (`PrintLine real=(0,9)` bis `real=(0,13)`), bevor "Banquet Hall" bei Zeile 14 gedruckt wird. Kein Cursor-Rechenfehler, keine Bug-#48/#49-Regression, keine ConPTY-Eigenheit (identischer 8-Zeilen-Sprung sowohl mit Sixel ALS AUCH mit `--graphics halfBlock` reproduziert, schließt Sixel-spezifische Ursachen aus). Das Spiel sendet ABSICHTLICH 6 Leerzeilen — mutmaßlich, damit bei einem ECHTEN v6-Interpreter (der Bild und Text NEBENEINANDER fließt, wie WinFrotz) der Text unterhalb der links stehenden Wappen-Grafik fortgesetzt wird. Skald STAPELT Bild und Text stattdessen (Bild zuerst, dann Text darunter) — dieselbe Leerraum-Reservierung wird dadurch zu sichtbar verschenktem Platz. **Das ist ein Rendering-Strategie-Unterschied (Bild-neben-Text vs. Bild-vor-Text), keine schnelle Korrektur** — ein echter Fix bedeutet, dass Fenster 0 während ein Bild in einer bestimmten Zeilen-Spanne aktiv ist, Text mit reduzierter Breite neben das Bild fließen lassen müsste statt es abzuwarten; nicht eigenständig umgesetzt, da deutlich größer im Umfang als ein Bugfix — Priorisierung liegt bei Alexander | `PrintLine()` loggt jetzt `win=`/`col=`/`real=` (vorher gar nicht instrumentiert). Zusätzlich NEU: CLI-Argument `--story <Datei>` (`Program.cs`/`TerminalApp.cs`) startet ein Spiel DIREKT ohne Hauptmenü und Story-Datei-Auswahl — löst das GUI-Automatisierungsproblem aus Abschnitt 0.5 dauerhaft (Spectre.Console-SelectionPrompts ließen sich nie zuverlässig per `AppActivate`/`SendKeys` navigieren; `--story ZorkZero.z6` macht das komplett überflüssig). `WriteStyled()` loggt jetzt FASTPATH/MARKUPPATH (bestätigt: Intro-Text nutzt durchgängig den Plain-`Console.Write`-Fastpath, kein Spectre-Markup beteiligt). Build: 0 Fehler, 295/295 Tests grün, Commit `54cfc06` |
| 51 | **`TerminalIO.SetWindow(0)` verwendete `Console.SetCursorPosition(0, Math.Max(_upperLines+1, Console.CursorTop))`** — in v6 ist `_upperLines` (aus dem alten v3-5 Zwei-Fenster-Modell) praktisch immer 0, sodass der Ausdruck bei JEDEM Wechsel zurueck zu Fenster 0 auf Zeile 1 kollabierte, unabhaengig davon, wo Fenster-0-Text zuletzt tatsaechlich stand. Sichtbar als Text/Prompt, der nach jedem `set_window(1)`->`set_window(0)`-Wechsel (z.B. fuer die Statuszeilen-Aktualisierung nach jedem Zug) faelschlich in die Banner-/Statuszeile statt an die zuletzt aktive Fenster-0-Position sprang. Per `SKALD_IO_TRACE` zweifelsfrei bestaetigt: `SetWindow 1->0 done real=(0,1)` statt des erwarteten `real=(0,12)`. Trace-Instrumentierung (neuer `Action<string>? TraceLog`-Hook auf `ExecutionLoop`, durchgereicht ueber `GraphicMachine`, verdrahtet mit `IoTrace.Log` in `TerminalApp`) fuer `split_window`/`set_window`/`move_window`/`window_size` in dieser Sitzung ergaenzt, um die noch offene Fenster-1-Layout-Frage (s. Abschnitt 0.3) im naechsten Chat direkt untersuchen zu koennen | `TerminalIO.SetWindow` zu `virtual` gemacht. Override in `TerminalGraphicIO`: beim Verlassen von Fenster 0 wird die Cursor-Position gespeichert (`SafeCursorLeft()/SafeCursorTop()`); beim Betreten von Fenster 0 wird sie wiederhergestellt, geclampt auf mindestens den Fenster-0-Y-Ursprung (verhindert Landung in der Statuszeile beim allerersten Eintritt). Wiederherstellung ueber ANSI CUP (`Console.Write("\x1b[r;cH")` + expliziter `Flush()`), NICHT `Console.SetCursorPosition` — derselbe ConPTY Win32/VT-Desync wie Bug #46 verhinderte sonst, dass die Win32-Cursor-Bewegung beim VT-Kanal (und damit beim naechsten Text-Write) ankam. Build: 0 Fehler, **295/295 Tests gruen**, Commit `836f0da` |
| 52 | **Fenster 0, 1 UND 7 werden von ZorkZero bewusst alle am selben Ursprung `Y=1 X=1` verankert** (per Trace bestaetigt: `Op_MoveWindow`/`Op_WindowSize` fuer alle drei Fenster, nur Breite/Hoehe unterscheiden sich) — ein legitimes v6-Layer-Modell, kein Origin-Bug. Der eigentliche Fehler: `DrawPicture` sandte pro Aufruf sofort eine EIGENSTAENDIGE Sixel-/Halbblock-Sequenz an den Terminal; der (bereits vor dieser Sitzung bestehende) EINZELNE global-geteilte Composite-Puffer (`_compositeKey`/`_compositeBuffer`, Bug #45/#47) trennte Bilder aus VERSCHIEDENEN Fenstern korrekt intern (unterschiedliche Groesse -> neuer Puffer), aber GENAU DESHALB wurden sie NIE zu einem gemeinsamen Bild vereint — das Fenster, das zuletzt zeichnete (z.B. Wappen-Icon `pic=2` in Fenster 0), ueberschrieb auf dem echten Terminal einfach die bereits gezeichneten Pixel eines FRUEHER gezeichneten Fensters (z.B. Kompass in Fenster 1) an derselben Bildschirmzeile. Alexanders Entscheidung bei der Architekturfrage: "Waehle die technisch flexiblere Loesung, die zukunftssicher ist, beruecksichtige moegliche Konsolengroessen-Aenderung" | `Skald.Sound.ImageCompositor` bekommt `OverAt(src,dst,offsetX,offsetY)` (Compositing an beliebigem Pixel-Offset, im Gegensatz zu `Over`s Gleichgroessen-Pflicht) und `ComposeOverlapping(layers,triggerWindow,cellW,cellH)` (findet ueberlappende Fenster in Zellen-AABB, vereint sie in Seq-Z-Order zu einem Bild) — beides console-frei, 9 neue Tests. `TerminalGraphicIO`: `_compositeKey`/`_compositeBuffer` (EIN globaler Puffer) ersetzt durch `_windowBuffers` (`Dictionary<int,WindowPictureBuffer>`, EINER pro Fenster, inkl. `NativeLayers` fuer kuenftige Resize-Repaints); dieselbe Pro-Fenster-Reset-Heuristik wie vorher bleibt unveraendert (kein Risiko fuer bestehendes Kompass-/Raum-Icon-Verhalten). `DrawPicture` aktualisiert den eigenen Fensterpuffer, `ComposeAndRender` fragt danach `ImageCompositor.ComposeOverlapping`, ob ein ANDERES Fenster ueberlappt, und rendert im Ueberlappungsfall die vereinte Union statt nur des eigenen Bildes. `RenderSixel`/`RenderHalfBlock` nehmen jetzt eine explizite `(col,row)`-Zielposition (statt sich auf `PositionCursor`s Ziel zu verlassen) und schreiben ihre eigene ANSI-CUP-Positionierung. `EraseWindow` verallgemeinert (`-1`/`-2` leert alle Fensterpuffer, `EraseWindow(n)` nur den von Fenster `n`, vorher hartcodiert nur Fenster 1). **Trace-verifiziert:** Fenster-1-Puffer 30x17px + Fenster-0-Puffer (`pic=2`) 126x84px, beide bei Zelle (0,0) -> berechnete Union 16x6 Zellen = 128x96px; Trace zeigt exakt `RenderSixel 128x96px` an dieser Stelle. Build: 0 Fehler, **304/304 Tests gruen** (295+9 neue), Commit `e3b7751`. **Neuer, unabhaengiger Folgebefund (Bug #53, noch offen):** Kompass-9.-Ebene setzt die anderen 8 innerhalb von Fenster 1 selbst zurueck, bevor dieser Fix ueberhaupt greift — s. Abschnitt 0.3 |
| 53 | **AUFGEKLAERT als Nebeneffekt von Bug #59 (kein eigener Fix noetig):** Der urspruengliche Verdacht (Kompass-9.-Ebene resettet die anderen 8 Ebenen innerhalb von Fenster 1 nach Raumwechseln) liess sich nie eigenstaendig reproduzieren, weil vorherige Sitzungen wegen Bug #58/#59 (Parser lehnte praktisch jedes Nicht-Richtungswort ab) nie weit genug ins echte Spiel kamen, um einen echten Raumwechsel MIT vollstaendig geladenem Kompass zu testen. Nach dem Bug-#59-Fix: ausgedehnte Erkundungssitzung ueber 6+ Raumwechsel (Great Hall/Balcony/Gallery/Courtyard/Banquet Hall/Entrance Hall) zeigte den Kompass durchgehend mit 113-285 einzigartigen Farbtoenen (nie die urspruenglich befuerchtete flache Gelb/Schwarz-Silhouette); kompletter `SKALD_IO_TRACE` dieser Sitzung enthielt null EXCEPTION/ERROR/Unknown-opcode/Division-by-zero-Treffer | Kein Code-Fix noetig -- als geklaert dokumentiert. Falls der Effekt je wieder auftritt, zuerst pruefen ob es sich um ein neues, eigenstaendiges Problem handelt statt die alte Hypothese zu reaktivieren |
| 54 | **v6-`pull`-Opcode (Standard 1.1 §15) wurde IMMER nach v1-5-Semantik behandelt.** v1-5: `pull (variable)` -- der EINE Operand ist direkt die Zielvariable, kein Store-Byte. v6: `pull stack -> (result)` -- der Operand ist eine STACK-TABELLEN-ADRESSE (0 = interpretereigener Stack), der Wert wird via NACHFOLGENDEM STORE-BYTE gespeichert, genau wie bei jedem anderen Store-Opcode. `Op_Pull` lief immer den v1-5-Zweig: die Stack-Adresse wurde faelschlich als rohe Variablennummer interpretiert UND das Store-Byte nie gelesen -- der PC blieb ein Byte zu kurz, jede weitere Dekodierung in der Routine las ab da Muell, bis viele Opcodes spaeter ein voellig unzusammenhaengender `Unknown opcode`-Absturz auftauchte. Live reproduziert beim `south`-Befehl in ZorkZeros Banquet Hall (`Unknown opcode: class=Op2 op=0x00 at PC=0xF1D4`, wobei `0xF1D1+3=0xF1D4` exakt zu einer aus dem fehlenden Store-Byte missdekodierten 2OP-Instruktion passt). Entdeckt beim Versuch, Bug #53 mit einem echten Spielzug zu verifizieren -- zunaechst faelschlich als Eingabe-Zustellungsproblem missgedeutet (Trace wuchs nach dem Absturz nicht weiter, da die `Spiel beendet`-Bildschirmanzeige nicht durch die getracte `IZMachineIO` laeuft), bis Alexander den tatsaechlichen Bildschirminhalt mitteilte | `Op_Pull` verzweigt jetzt auf `_mem.Header.Version >= 6`; neuer `PopUserStack`-Helper fuer benannte (ungleich 0) Stack-Operanden, mit DEMSELBEN Tabellen-Layout (Count, Kapazitaet, Werte...), das der bereits bestehende `Op_PushStack` (EXT 0x18) fuer denselben Push/Pull-Stack-Mechanismus voraussetzt. v1-5-Verhalten komplett unveraendert. Testfallstrick dokumentiert: eine `MakeLoop(byte version, params byte[] code)`-Ueberladung haette stillschweigend das erste Opcode-Byte JEDES bestehenden `MakeLoop(0xNN,...)`-Aufrufs als 'version' interpretiert (C# bevorzugt Normalform-Match ueber Params-Expansion) -- als 32-Test-Regression aufgefallen, behoben durch eigenen Methodennamen `MakeLoopVersioned`. **Live-verifiziert:** ZorkZero uebersteht nach dem Fix mehrere vollstaendige Spielzuege (""south"", ""west"") ohne Absturz. 2 neue Tests. Build: 0 Fehler, **306/306 Tests gruen**, Commit `debbff1` |
| 55 | **`Op_Restart()` (ExecutionLoop.cs) wirft absichtlich eine `ZMachineRestartException` -- `ExecutionLoop.Step()` faengt diese bewusst NICHT selbst ab, sondern wirft sie explizit weiter (`catch (ZMachineRestartException) { throw; }`), DAMIT jedes Maschinen-Plugin sie selbst in einen echten `Restart()`-Aufruf umwandeln kann.** `ClassicMachine.Step()` macht das bereits korrekt (faengt die Exception, ruft `Restart()`, gibt `Ok` zurueck) -- `GraphicMachine.Step()` leitete nur unveraendert an `_loop.Step()` weiter, OHNE jeden try/catch. Die Exception lief dadurch bis zu `TerminalApp.RunGameLoopAsync`s generischem `catch (Exception ex)` durch, der `'Fatal: {ex.Message}'` druckt (Message ist woertlich `'@restart'`) und die Sitzung beendet. Von Alexander gemeldet: Tod in ZorkZero -> RESTART am Game-Over-Prompt gewaehlt -> Absturz statt Neustart. Betraf JEDE `@restart`-Verwendung in JEDEM v6-Spiel, nicht nur nach dem Tod | `GraphicMachine.Step()` faengt `ZMachineRestartException` jetzt genauso wie `ClassicMachine.Step()` ab, ruft `Restart()` auf und wandelt das Ergebnis in `Result<bool>.Ok(true)` (bzw. `Fail`, falls `Restart()` selbst fehlschlaegt) um. Neuer Test (`GraphicMachineRestartTests.cs`): bootet eine minimale, TATSAECHLICH ausfuehrbare v6-Story, deren erste Instruktion der Restart-Opcode ist, verunreinigt vorher ein Dynamic-Memory-Canary-Byte, verifiziert dass `Step()` erfolgreich zurueckkehrt, das Canary-Byte auf den Originalwert zurueckgesetzt wird (Beweis fuer einen ECHTEN `Restart()`-Lauf) und der PC korrekt zum Einstiegspunkt zurueckkehrt. Live-Verifikation versucht, aber diese Sitzung nicht abschliessend (Eingabe-Zustellung in der automatisierten Test-Konsole hakte unabhaengig vom Fix, s. Abschnitt 0.5) -- der Unit-Test deckt den kompletten Mechanismus ab UND Alexander hat den Fix live bestaetigt (Tod -> RESTART funktioniert korrekt). Build: 0 Fehler, **307/307 Tests gruen** (306 + 1 neuer), Commit `687f4b6` |
| 56/57 | **Zwei weitere Abstuerze derselben Klasse, gefunden beim `dive`-Befehl waehrend der Bug-#53-Verifikation.** Bug #56: 0OP:9 `pop`/`catch` -- Standard 1.1 Sec.15: v1-4 `pop` (kein Store-Byte), v5+ `catch -> (result)` (MIT Store-Byte, wie jeder andere Store-Opcode). `Op_Pop` lief immer den v1-4-Zweig, dasselbe PC-Alignment-Problem wie Bug #54. Bug #57: v6-`pull`s Operand ist OPTIONAL (Standard: 'otherwise it is the game's stack' deckt SOWOHL `stack==0` als auch weggelassenen Operanden ab) -- der Bug-#54-Fix indexierte blind `ops[0]` und crashte mit `IndexOutOfRangeException` bei der Null-Operanden-Form. Ursache unabhaengig bestaetigt ueber eine komplett neu geschriebene Python-Disassemblierung + Byte-genaue Neusimulation der echten Story-Datei: die zwei `dec_chk`-Branches vor der Absturzstelle wurden verifiziert, tatsaechlich zu diesem Null-Operanden-`pull` durchzufallen -- erreichbarer, beabsichtigter Spielcode, keine Dekoder-Drift | `Op_Pop` verzweigt auf `_mem.Header.Version >= 5`, speichert `_stack.FrameDepth` als opaken `catch`-Wert. `@throw` (2OP:28) komplett neu implementiert (war unmapped), entwindet Call-Frames bis zur `catch`-Tiefe, dann normales Return. `Op_Pull`: Ein-Zeilen-Absicherung `ops.Length > 0 ? ops[0] : 0` vor dem v6-Zweig. Testkorrektur: `UnknownOpcode_WithRuntimeErrorDelegate_Continues` + 3 `FullPipelineTests` nutzten Opcode `0x1C` als 'garantiert unmapped' -- seit `@throw` implementiert ist, umgestellt auf `0x1D` (2OP nur 1-28 definiert). 4 neue Tests (v5+ catch, v1-4-pop-Regression, verschachtelter call_2s-call_2s-throw, pull-Null-Operanden). **Live-verifiziert:** ZorkZero uebersteht `dive` (mehrere Formulierungen) ohne Absturz -- Parser meldet sauber 'zu kompliziert' statt abzustuerzen. Build: 0 Fehler, **311/311 Tests gruen** (307+4 neue), Commit `244c2c4` |
| 58 | **v6 `push_stack` (EXT 0x18) und `pull stack` (v6-Form) nahmen ein ZWEI-Wort-Tabellenkopf-Layout an (word0=Anzahl, word1=Kapazitaet, Werte ab word2) -- die echte Z-Machine Standard 1.1 Sec.6.9.3 hat aber nur EIN Kopfwort (Anzahl NOCH FREIER Plaetze, startet bei Kapazitaet, dekrementiert pro Push; zuletzt gepushter Wert liegt direkt nach dem Kopfwort). Fuer eine frisch vom Spiel angelegte (genullte) Tabelle machte das alte Layout `word1` (faelschlich 'Kapazitaet') und `word0` ('Anzahl') beide 0 -- `count(0) >= cap(0)` war sofort wahr, JEDER erste Push in JEDE frische Stack-Tabelle schlug fehl. ZorkZeros Parser nutzt diesen Mechanismus fuer Verb-/Objekt-Zwischenspeicherung waehrend der Satzanalyse -- ein fehlschlagender Push fuehrte direkt in den spieleigenen 'zu kompliziert'-Fehlerpfad, sichtbar als JEDES gewoehnliche Verb (`look`, `wait`, ...) scheitert, waehrend Richtungswoerter (umgehen den Mechanismus) funktionieren. Per Live-Test bestaetigt (Alexander tippte `look` von Hand). Isoliert verifiziert: `DictionaryParser.Tokenise`/`LookupWord` produzieren fuer 'look' byte-genau korrekte Daten (Add-Type-Direkttest gegen die echte ZorkZero.z6) -- Fehler lag nachweislich NICHT im Tokenizer, sondern im Stack-Tabellen-Layout, bestaetigt per Web-Suche gegen die Original-Spezifikation | `Op_PushStack`/`PopUserStack` komplett neu geschrieben nach dem korrekten Ein-Wort-Layout (`spare` statt `count`+`cap`). Bestehender Test `Op_Pull_V6_UserStack_PopsMostRecentAndDecrementsCount` nutzte das alte Layout, korrigiert. **311/311 Tests gruen.** WICHTIG: Fix ist spec-konform verifiziert, loest aber 'look'/'wait' noch NICHT vollstaendig -- ein Folge-Trace zeigt, dass ZorkZeros eigene ZIL-Grammatik-Logik (vermutlich verbspezifische Dictionary-Extra-Bytes) an einer ANDEREN Stelle ebenfalls in den Fehlerpfad fuehrt; das ist mit hoher Wahrscheinlichkeit kein Skald-Bug mehr, sondern erfordert Dekompilierung der ZIL-Routine zur weiteren Eingrenzung. Siehe Abschnitt 0.3 fuer den vollen Befund. Neues `AutomationSocket`-Diagnosewerkzeug (`SKALD_AUTOMATION_PORT`) im Zuge dieser Untersuchung eingefuehrt, s. Abschnitt 0.3 |

---

## Archiv: Abschnitt 0.3/0.3.1 (Stand vor dieser Sitzung, 2026-09-29)

### 0.3 AKTUELLER STAND (nach Bug #80) — HIER ZUERST LESEN

**Dieser Abschnitt ist der einzige verlaessliche aktuelle Stand.** Die vollstaendige,
chronologische Bug-Historie inkl. #1-80 steht in Abschnitt 16 (Bugs #59-80 dort in voller
Detailtiefe, #1-29 kompakt, #30-58 als Kurzindex mit Verweis auf `CLAUDE_HISTORY.md` fuer die
volle Fassung). Aeltere Arbeitsnotizen aus fruaheren WinFrotz-Vergleichsrunden sowie
Session-Zwischenstaende sind nach `CLAUDE_HISTORY.md` ausgelagert — **dieses CLAUDE.md ist ab
jetzt bewusst kompakt gehalten; bei Bedarf fuer tiefere Forensik/Kontext dort nachschlagen.**

**Zuletzt gepusht:** Commit `fef04c8` (Bug #82, Code-Fix + Doku), davor `b3fb9bf`
(Bug #81), `8461143` (CLAUDE.md komprimiert), alle auf `origin/main`
(verifiziert via `git fetch` + `git log origin/main`). **329/329 Tests gruen.**

**config.json `"theme"` steht auf `"default"` — DAUERHAFT, nicht `"green"`.** Explizite Anweisung
von Alexander. NICHT zurueckstellen, auch nicht am Ende einer Sitzung, auch nicht "testweise".

**WinFrotz-Vergleichsrunde 3 (Banquet-Hall-Szene) — Ergebnis: alle vier urspruenglichen Punkte
erledigt.** Kompass-Farben und der rote `pic=481`-Fleck gefixt (Bug #78), Saeulen-Y-Position
gegen die echte Referenz (`ClaudeTools\winfrotz-reference-banquethall.png`, von Alexander dort
dauerhaft abgelegt) gegengeprueft ohne Befund, Bug #73 nach echter Spielereingabe erneut
bestaetigt. Details je Punkt: Bug-Tabelle #78. Im Anschluss von Alexander per Screenshot zwei
WEITERE, unabhaengige Befunde gemeldet und beide geklaert: Cursor-Desync nach Fenster-7-Replay
(Bug #79) und ein Spectre.Console-Markup-Bug, der bei JEDEM Textaufruf mit `TextStyle.Fixed`
(= praktisch immer bei Zork Zero) die Fensterhintergrundfarbe undefiniert liess (Bug #80, drei
sichtbar unterschiedliche Grautoene + schwarze Balken). Beide live verifiziert.

**Saeulenschaft-"Bump"-Befund GELOEST (Bug #81, s. Abschnitt 16 fuer die volle Fassung):**
Root Cause per direkter Python-Nachbildung von Skalds exaktem Resize-Pfad gegen die echten
`pic=497`-Bytes gefunden (kein Terminal-seitiger Sixel-Effekt, wie zuvor vermutet) —
ordered-row-dithering im Original-Artwork (MCGA-Aera) wird durch `RenderSixel`s
Nearest-Neighbour-Streckung (~2.3-2.4x) periodisch zu Zeilen-Duplikaten verzerrt.
`ResizeBilinear` (nur an dieser einen Stelle, `ApplyPictureScale` bleibt Nearest-Neighbour)
behebt es — live verifiziert (Screenshot deckungsgleich mit `winfrotz-reference-banquethall.png`,
auch nach Raumwechsel/Scroll-Redraw stabil). Commit-Referenz und volle Herleitung: Bug #81.

**WinFrotz ist jetzt selbst auf der Maschine nutzbar:** `C:\AI\Skald\WindowsFrotz\Frotz.exe`
(GUI, kein CLI-Automatisierungspfad — Datei ueber "Datei > Neu"-Dialog oeffnen, dann normale
Tastatureingaben; siehe 0.5 fuer GUI-Automatisierungs-Fallstricke, insbesondere: vor jedem
`Type`-Aufruf per `Windows-MCP:Snapshot`/`App:switch` das Zielfenster VERIFIZIEREN, ein
Fehlklick kann sonst Text in ein voellig anderes Fenster tippen). Fuer weiteren WinFrotz-Vergleich
nutzbar, falls neue Befunde auftauchen.

**Bereits geprueft, KEIN Bug:** Saeulen (`pic=497`/`pic=498`) bleiben beim Raumwechsel
(Banquet Hall → Scullery) in BEIDEN Interpretern sichtbar — das Spiel zeichnet sie laut
`SKALD_IO_TRACE` bei JEDEM Raumwechsel aktiv neu (kein Erase-Aufruf, kein Replay-Artefakt
unsererseits). Erster Eindruck eines WinFrotz-Screenshots ohne Saeulen war ein Lesefehler
(Saeule stand am linken Bildrand, in einem breiten Screenshot leicht uebersehen) — nochmal
genau hinschauen, bevor deswegen erneut an `_window7History`/`EraseWindow` herumgefixt wird.

### 0.3.1 Breites Konsolenfenster (208 statt 120 Spalten): ein Befund gefixt, einer offen

Zwei bei 208-Spalten-Tests (1920x1040px) entdeckte Befunde - vermutlich beide Auswirkungen
einer ungewoehnlich breiten Konsole, nicht bei jeder Fenstergroesse sichtbar.

**Befund A - GEFIXT als Bug #82** (volle Herleitung in der Bug-Tabelle, Abschnitt 16): Jede der
9 Kompass-`DrawPicture`-Aufrufe in Fenster 1 loeste ueber `ComposeAndRender` (Bug #78) einen
vollstaendigen Sixel-Re-Render der Kompass+Banner-Vereinigung aus, dessen blickdichte Pixel die
kurz zuvor als ZEICHEN geschriebene Statuszeile ("Moves:"/"Score:"/Raumname/Koenigreich)
uebermalten. Fix: `TerminalIO` bekommt einen `OnTextChunkWritten`-Hook + `WriteStyledAt`-Helper;
`TerminalGraphicIO` merkt sich Fenster-1-Textchunks und zeichnet sie nach JEDEM Bild-Composite
erneut. 329/329 Tests gruen. **Live verifiziert bei 208 Spalten ueber mehrere Raumwechsel**
(Banquet Hall -> Kitchen): Statuszeile bleibt nach jedem Kompass-Redraw intakt. Commit `fef04c8`,
gepusht.

**Befund B - GEKLAERT, KEIN BUG:** Seitenfluss-Einzug (Fenster 0) springt am Ende eines Absatzes
zurueck (z.B. Spalte 71 -> Spalte 43 bei "insistent finger points northeast."). Direkter Vergleich
mit WinFrotz (`C:\AI\Skald\WindowsFrotz\Frotz.exe`, auf 1920x1040px vergroessert, Story per
`restart` frisch mit der neuen Fenstergroesse layoutet) zeigt exakt dasselbe Muster: Text bleibt
eingerueckt, solange er neben einem Icon steht (Icon-Hoehe), und springt zum vollen linken Rand
zurueck, sobald er die Icon-Hoehe ueberschreitet -- z.B. WinFrotz' "The hall is filled to
capacity..." (eingerueckt neben dem Raum-Icon) gefolgt von "Dimwit is seated at the dais..."
(volle Breite, kein Icon mehr daneben). Das ist korrektes, spec-konformes Seitenfluss-Verhalten,
kein Skald-Bug. Exakte Spaltenwerte unterscheiden sich zwischen Skald und WinFrotz nur wegen
unterschiedlicher Font-Metriken, nicht wegen unterschiedlicher Logik. Geklaert per Live-Vergleich,
nicht weiter verfolgen.


## Archiv: Bug-Tabelle #59-83 (volle Fassung, komprimiert in CLAUDE.md am 2026-09-29)

| 59 | **Folgefehler zu #58, gefunden per direktem Quellcode-Vergleich mit Frotz (`src/common/variable.c`):** (1) `Op_PushStack` verzweigte IMMER `true` bei erfolgreichem Schreiben; Frotz verzweigt auf `spare` NACH dem Dekrement -- beim Belegen des letzten freien Slots wird der Wert geschrieben, aber `branch(false)` gemeldet. (2) `Op_PopStack` (Verwerfen von N Elementen) SUBTRAHIERTE `count` von `spare` statt zu ADDIEREN (Frotz: `size += zargs[0]`) -- exakt umgekehrt. ZorkZeros Generalized-Parser-Schleife verbrauchte dadurch Stack-Kapazitaet nur, aber gab sie beim Verwerfen gescheiterter Kandidaten nie zurueck, wodurch ein fest dimensionierter User-Stack (Kapazitaet 20) beim Verarbeiten eines EINZIGEN Wortes wie 'look' volllief (360 Pushes vs. 222 Pulls beobachtet) und `push_stack` fehlschlug -- direkte Ursache von Bug #58s Restproblem. Diagnoseweg: `apt-get install frotz` + `dfrotz` als externer Referenzinterpreter bewies zweifelsfrei einen echten Skald-Bug; selbst kompilierter `txd`-Disassembler (aus `github.com/ecliptik/ztools`) legte die ZIL-Routinen offen; gezielte Laufzeit-Sonden lokalisierten den erschoepften Stack; direkter Vergleich mit `github.com/DavidGriffith/frotz`s Quellcode deckte die beiden exakten Vorzeichen-/Branch-Fehler auf | `Op_PushStack` verzweigt jetzt auf `spare != 0` NACH dem Dekrement. `Op_PopStack` addiert `count` zu `spare`. 3 neue Tests. **314/314 Tests gruen.** LIVE VERIFIZIERT: `look`/`wait`/`hide under table`/`stand up`/`take parchment` funktionieren jetzt fehlerfrei; komplette Megaboz-Szene laeuft durch; **Prolog-Uebergang erstmals erreicht** (Titelbild + echte Spielwelt "Great Hall"/"Entrance Hall"). Bug #53 (Kompass) zeigt nach mehreren Raumwechseln keine Gelb/Schwarz-Kollaps mehr (170-445 einzigartige Farben) -- vermutlich als Nebeneffekt mitbehoben, aber noch nicht mit frischem `SKALD_IO_TRACE` re-verifiziert, siehe Abschnitt 0.3 |
| 60 | **Auf Wunsch von Alexander (Vergleich mit WinFrotz-Screenshot):** Skald stapelte Text in Fenster 0 IMMER unter einem inline gezeichneten Bild (`RenderSixel` positionierte den Cursor unconditional auf col=0, row=startRow+rowsOccupied), waehrend WinFrotz/jeder echte v6-Interpreter Text NEBEN das Bild fliessen laesst, solange die Zeile noch im Bild-Bereich liegt. Per SKALD_IO_TRACE bestaetigt: Text begann immer erst unterhalb, nie daneben | `TerminalIO.WriteStyledTracked` nutzt neue `GetEffectiveWidth()`/`AfterLineBreak()`-Hooks statt fest codierter Breite/Spalte-0-Logik; `TerminalGraphicIO` ueberschreibt beide, um Wrap-Breite und Zeilenstart auf den Platz rechts vom Bild zu setzen (nur Fenster 0, mit 20-Spalten-Sicherheitsschwelle fuer breite Banner). Kernlogik als reine `internal static` Methoden ausgelagert + unit-getestet (neues `AssemblyInfo.cs` mit InternalsVisibleTo). Live verifiziert: Text jetzt bei real=(16,0)/(8,0) statt (0,6)/(0,4). **320/320 Tests gruen**. Nachtrag: `PrintLine()` (@new_line, Absatzumbrueche) rief `AfterLineBreak()` nicht auf, wodurch Absatzwechsel INNERHALB eines Bild-Bereichs faelschlich auf Spalte 0 zurueckfielen -- gefixt, live erneut verifiziert, Commit `97e7c14` Nachtrag 1: `PrintLine()` (@new_line) rief `AfterLineBreak()` nicht auf, Absatzumbrueche innerhalb eines Bildes fielen auf Spalte 0 zurueck -- gefixt. Nachtrag 2 (Alexander meldete Statusleiste fehlt/Text zerrissen/Cursor falsch): zwei Fenster-0-Bilder mit y=1 zielten beide auf dieselbe noch nicht weggescrollte Zeile (EffectiveScreenTopRow), da Side-Flow weniger vertikalen Platz verbraucht -- zweites Bild ueberschrieb noch sichtbaren Side-Flow-Text des ersten. Fix: neues `_maxWin0Row`-High-Water-Mark-Feld + `ClampTargetRowPastHighWaterMark()`, zwingt jedes Fenster-0-Bild dazu nie eine bereits beschriebene Zeile zu treffen. **323/323 Tests gruen**, Commits `97e7c14`/`0186598`/`ed43a42` |
| 61 | **`TerminalGraphicIO.FontPixelHeight` war `16` (generische PC-Textmode-Annahme 8x16), ZorkZeros Statuszeile rechnet aber nachweislich mit einem 8x8-Einheiten-Raster** (passend zum klassischen MCGA-320x200-Modus, fuer den dieses Spiel gebaut wurde: 200/25 Zeilen = 8px). Per temporaerem `[RAWCURSOR]`-Trace bestaetigt: die zwei Kopfzeilen-Zeilen (Raum-/Koenigreichsname vs. Moves:/Score:) liegen bei rohen Y-Werten `1` und `9` -- 8 Einheiten auseinander. Mit `FontPixelHeight=16` kollabierten `(1-1)/16+1` und `(9-1)/16+1` beide auf Zelle 1, wodurch die zweite Kopfzeile die erste ueberschrieb ("Banquet Hall" wurde von "Moves:" verdraengt und umgekehrt) | `FontPixelHeight` von `16` auf `8` geaendert (jetzt symmetrisch zu `FontPixelWidth=8`). **323/323 Tests gruen.** Live verifiziert (SCREENDUMP): beide Kopfzeilen liegen jetzt auf getrennten Bildschirmzeilen. **Bekannter Rest-Fall (siehe Abschnitt 0.2b Punkt 1):** das Kompass-Icon selbst zeichnet weiterhin bei Spalte 0 statt zentriert -- eigenstaendiges, noch ungeloestes Positionierungsproblem, unabhaengig von diesem Fix |
| 62 | **`TerminalGraphicIO.SetCursor` pruefte `column < 0` ERST NACH der Division durch `FontPixelWidth`** -- trunkierende Ganzzahldivision rundet kleine negative Rohwerte (Betrag < `FontPixelWidth`, z.B. `-7` bei `FontPixelWidth=8`) auf exakt `0`, wodurch das Vorzeichen verloren geht, das die Bug-#39-Rechtsbuendig-Konvention ausloest. ZorkZeros einstellige Score-Ziffer (`set_cursor` mit kleinem negativem Spaltenwert) landete dadurch bei absoluter Spalte 0 statt rechtsbuendig neben "Score:" -- ueberschrieb dort "Moves:". Per direkter Roh-vs-konvertiert-Korrelation (temporaerer `[RAWCURSOR]`-Trace) zweifelsfrei nachgewiesen | Vorzeichen wird jetzt via `columnWasNegative`-Flag AM ROHWERT vor der Division entschieden, nicht am bereits (verlustbehaftet) konvertierten Wert. **323/323 Tests gruen.** Live verifiziert: "Score:  0" erscheint jetzt korrekt rechtsbuendig statt bei Spalte 0 |
| 63 | **`GraphicMachine.GetPictureDims` (Quelle fuer `picture_data`) lieferte rohe, unskalierte Blorb/Reso-Bildmasse** (z.B. 45x40 fuer den Kompass) statt der tatsaechlich gerenderten Device-Pixel-Groesse -- ein Spec-Verstoss (Standard verlangt dieselben "Units" wie Fenstergeometrie). Beweis per Seiteneffekt: rechte Saeule (`pic=498`) sprang nach dem Fix von `x=284` auf `x=850`, exakt erklaerbar durch die Spielformel "Banner-Breite(`picture_data`) minus Saeulen-Breite(`picture_data`)" mit vorher unskalierten (320-36=284) und nachher skalierten (960-111=850) Werten -- beweist, dass das Spiel seine Grafik-Layouts dynamisch aus `picture_data` berechnet | Neue `IGraphicIO.ScalePictureSize(nativeW,nativeH)`-Methode (Default: no-op), in `TerminalGraphicIO` ueber dieselbe `PicPixelScale()` wie beim tatsaechlichen Rendern (Bug #42) umgesetzt; `GraphicMachine.GetPictureDims` wendet sie jetzt auf die Blorb-nativen Masse an, bevor sie an den Opcode zurueckgehen. **323/323 Tests gruen** |
| 64 | **Folgeproblem von Bug #63:** Da `picture_data` jetzt Device-Pixel-Werte liefert, sendet das Spiel fuer dynamisch berechnete Positionen (z.B. die rechte Saeule) jetzt ebenfalls Device-Pixel-Koordinaten (`x=850`). Die bisherige Positions-Umrechnung in `PositionCursor`/`ErasePictureArea` (`PicCellScale()`, ein separates Reso-Bildschirmbreiten-Verhaeltnis seit Bug #42) haette das auf Spalte ~319 geschickt -- weit ausserhalb des 120-Spalten-Terminals | Erkenntnis: Position (x/y bei `draw_picture`/`erase_picture`) teilt sich laut Standard 8.4.2 dieselbe "Units"-Raumeinheit wie `set_cursor` und Fenstergeometrie (nie Reso-skaliert, nur ueber `FontPixelWidth`/`FontPixelHeight` umgerechnet) -- nur die tatsaechliche Bildgroesse (PNG-Bytes) ist Reso-bezogen. `PositionCursor`/`ErasePictureArea` rechnen Position jetzt wie `SetCursor` um. **323/323 Tests gruen.** Live verifiziert: farbiger Header-Bereich erstreckt sich jetzt bis ~98% der Fensterbreite (vorher ~88%) |
| 65 | **`TerminalGraphicIO.SetCursor`s Rechtsbuendig-Formel fuer negative Spalten hatte ein ueberzaehliges `+ 1`** (`column = Math.Max(1, width + column + 1)`), das jede rechtsbuendige Zielspalte eine Spalte zu weit rechts schickte -- widersprach dem eigenen Code-Kommentar ("N Einheiten vom rechten Rand" = Spalte `width - N`). Bei einem einzelnen Zeichen (Score-Ziffer) rettete `ClampToBuffer` das Ergebnis zufaellig; bei ZorkZeros 10-zeichigem Ortsnamen "Flatheadia" (Fenster-1-Breite 120 Spalten) ueberlief die Zielspalte 111 um genau eine Spalte (`111+10=121>119`), die Konsole wrappte den kompletten String auf Fenster 1s zweite Zeile, wo die nachfolgende "Moves:"-Ziffer-Auffrisch-Logik ihn teilweise ueberschrieb -- sichtbar als "Flathead0" statt "Moves:  0". Gefunden per frischem `SKALD_IO_TRACE` waehrend der Kompass-/WinFrotz-Vergleichs-Untersuchung (Abschnitt 0.2b Punkt 2) | Das ueberzaehlige `+ 1` entfernt. **323/323 Tests gruen.** Live verifiziert per SCREENDUMP: beide Header-Zeilen ("Banquet Hall"/"Flatheadia" und "Moves:  0"/"Score:   0") vollstaendig korrekt, keine Ueberlappung mehr |
| 66 | **`GetWindowLeftMarginCells`/`GetWindowRightMarginCells` skalierten `set_margins`' Operanden ueber `PicCellScale()` (Reso-Verhaeltnis)**, obwohl Bug #64 bereits feststellte, dass Fenstergeometrie-Werte NIE Reso-skaliert sind, nur ueber `FontPixelWidth`/`FontPixelHeight` umgerechnet werden -- diese beiden Margin-Methoden (aus der Zeit vor Bug #64) wurden dabei uebersehen. Jede Marge kam dadurch exakt `PicCellScale().x / (1/FontPixelWidth)` = 3x zu gross heraus. Per frischem `SKALD_IO_TRACE` nachgewiesen: `left=136` (Geraetepixel) loeste 51 Zellen statt korrekt 17 auf (`136/8`); `left=72` ergab 27 statt 9 | Beide Methoden auf `/(double)FontPixelWidth` umgestellt, exakt wie `GetWindowOrigin`/`GetWindowWidth`. **323/323 Tests gruen.** Live verifiziert per Trace: `origin=(0,17)` fuer `pic=216` (vorher `(0,51)`); Raumicon sitzt jetzt sichtbar naeher am Rand, passend zur WinFrotz-Referenz |
| 67 | **Skalds "default"-Theme faerbte auch v6/`GraphicMachine`-Sitzungen fast schwarz (`#1A1A1A`)** -- Alexander verglich mit einem WinFrotz-Referenz-Screenshot (per Pixel-Sampling: ~182,182,182 helles Grau) und bemaengelte den dunklen Hintergrund. Geklaert: Header-Bytes 0x2C/0x2D (Standard-Hinter-/Vordergrundfarbe) werden vom INTERPRETER geschrieben, nicht vom Spiel vorgegeben -- reine Skald-Theme-Entscheidung, kein Bug im engeren Sinne, aber explizit vom Benutzer als Abweichung markiert | Neue `protected virtual GetEffectiveThemeColors()`-Hook-Methode in `TerminalIO` (v3-5 unveraendert), von `TerminalGraphicIO` ueberschrieben: liefert `("#1A1A1A","#B6B6B6")` nur wenn `config.Theme=="default"`, sonst die normale Theme-Farbe -- eine explizite Nutzer-Theme-Wahl bleibt unangetastet. **323/323 Tests gruen.** Live verifiziert (Theme temporaer auf "default" gesetzt, danach exakt zurueckgesetzt): hellgrauer Hintergrund passend zur Referenz |
| 68 | **`BlorbResourceMap.TryGetPictureDimensions` only recognized `PNG ` chunks.** Zork Zero's window-1 compass icon gets its y/x draw position from a scratch table filled with `picture_data(387)+1` (confirmed via ZIL disassembly of the exact `draw_picture pic=17/etc.` call sites, reached by temporarily PC-logging `Op_DrawPicture`/`Op_PictureData`) -- but picture #387 is a valid Blorb **`Rect`** placeholder (8-byte declared-size-only chunk, no pixel data, per spec), not a PNG. `ReadPngDimensions`'s own length guard correctly refused the 8-byte body and returned `(0,0)`, which `ScalePictureSize`'s safety clamp then turned into a degenerate `(1,1)` -- collapsing the compass's computed position to the window's top-left corner (overlapping "Banquet Hall") instead of the Rect's real declared 43x39 | `TryGetPictureDimensions` now detects a `Rect`-tagged chunk and reads its declared width/height directly, bypassing PNG parsing for that case. 3 new tests (`BlorbResourceMapTests`). **326/326 tests green.** Live verified: compass now renders centered in the header instead of overlapping the location name -- nine-layer composite fidelity at the new position is a separate, not-yet-investigated follow-up (see 0.2b point 1) |
| 69 | `RenderSixel`/`RenderHalfBlock` reserved an extra `-2` columns/rows of "safety margin" before computing the downscale budget. Zork Zero's window-7 banner (`pic=5`) is deliberately sized to exactly fill the screen width; the `-2` margin made `maxPxWidth` 16px smaller than that, just barely tripping an unwanted 2x downscale that halved the banner, leaving its right half (and the header text sitting on it) as bare background | Removed the `-2` margin in `RenderSixel` (`RenderHalfBlock`, a structurally different column-based path, not yet updated -- not the active path in Sixel testing). **326/326 tests green.** Live verified: banner spans the full width continuously |
| 70 | `RenderSixel`'s row-occupancy count divided by a hardcoded 16 (both for the downscale budget and cursor advancement) -- a holdover from before Bug #61 corrected `FontPixelHeight` from 16 to 8 elsewhere. A tall image's occupied-row count came out half of what it needed | Switched to `FontPixelHeight`. **326/326 tests green** |
| 71/72 | Pictures reaching `RenderSixel` were scaled only against the LOGICAL `FontPixelHeight`=8 convention (cell-position math), not the terminal's REAL rendered glyph size -- tall images like the near-full-height window-7 pillars came out visibly short (~40% of screen height), and smaller icons looked flattened relative to their real aspect ratio | `renderImg` (a copy used only for the actual Sixel bytes) is stretched to `rowsOccupied`/`colsOccupied` times the real font pixel size, while `rowsOccupied`/`colsOccupied` themselves stay computed from the UNSTRETCHED logical dimensions -- keeping cursor advancement (Bug #70) and visual size independent avoided a first attempt's regression (stretching before computing rowsOccupied inflated the cursor jump ~2.4x and scrolled the header out of view). Real font size queried via `GetCurrentConsoleFontEx` (Bug #72) with a 9x19 fallback since the API returns nothing usable under Windows Terminal/ConPTY. **326/326 tests green** |
| 73 | Sixel-drawn window-7 banner/pillars and the window-1 compass are baked into the terminal's scrollback at their draw position -- unlike text (Bug #37's pinning), nothing redrew them after window 0's content scrolled the viewport, so they vanished completely after the player's first turn. Found only because this was the first time in the whole investigation that post-input state was tested (everything prior only verified the static Moves:-0 screen) | Two parts: (1) DECSTBM scroll region (`ApplyWindowLayout`) confines auto-scroll to window 0's own rows -- fully fixes the banner/compass (full-width, entirely above window 0) on its own. (2) New `BeforeBlockingRead()` hook (called from `ReadLineAsync`/`ReadCharAsync`) plus a dedicated `_window7History` list (the existing `_windowBuffers` cache only remembers one image per window, not the banner + two separate pillars) redraws just the entries whose start row reaches the scrollable region -- the pillars, not the already-protected banner. **326/326 tests green.** Live verified over 3 consecutive automation-socket commands |
| 74 | `GetEffectiveWidth()` capped text width using `ScreenWidth` (full console) minus `set_margins`' right value -- but Zork Zero always sends `right=0`, so nothing stopped window 0's text from running into the right pillar. The game separately declares window 0's own narrower extent via `window_size`/`move_window` (X=130 W=702 device px), which was never consulted | New `GetWindowDeclaredRightEdgeCol(0)` reads that declared boundary directly; `GetEffectiveWidth` takes the tighter of the margin-based and window-declared right edges. **326/326 tests green.** Live verified over 3 turns: right-side text margin now clean. New, separate left-side finding (some wrapped lines missing their first 2-3 characters) recorded in 0.2d, not yet fixed |
| 75 | `AfterLineBreak()`'s no-side-flow fallback repositioned wrapped lines to `GetWindowLeftMarginCells(0)` alone (the set_margins indent relative to the window's own left edge) instead of the window's absolute screen column -- missing the window's own raw origin offset (16 cells, from window_size/move_window's X). Confirmed via temporary trace instrumentation: for the "Dimwit is seated..." paragraph (origin col=16, margin=9), the real cursor landed at column 9 instead of the correct 25 (=16+9). Wherever the wrong column still fell inside the left pillar's opaque region, the first 2-3 characters of the wrapped line silently vanished -- confirmed directly against a fresh WinFrotz reference screenshot (round 3 of the comparison): "carries across" -> next line missing "th" from "the crowded hall", "A" -> missing "de" from "dedication", "the scullery," -> missing "ser" from "servant". Elsewhere (e.g. the pic=2 paragraph, margin=17/origin=33) the identical 16-cell deficit just silently under-indented text with no visible clipping, since the pillar's opaque region didn't reach that far -- same root cause, different visual impact depending on how close the wrong column landed to the pillar's edge | `AfterLineBreak`'s fallback and `GetEffectiveWidth`'s matching fallback both switched from `GetWindowLeftMarginCells(0)` to `GetWindowOrigin(0).col` (which already folds the margin into the window's own absolute origin column, exactly like the pre-existing side-flow branch using `_sideFlowColStart` already did) -- keeping the repositioned column and the width calculation consistent with each other, otherwise text would run 16 columns past the true right pillar again. No dedicated unit test (pure console/cursor interaction, same as other `TerminalGraphicIO` positioning bugs -- verified live instead). Build: 0 errors, **326/326 tests green** (unchanged). **Live verified against the WinFrotz reference screenshot: all three previously-clipped lines now render in full, correctly left-aligned with the paragraph's other wrapped lines** |
| 76 | Cells a scroll newly exposes at the bottom of window 0's DECSTBM scroll region (Bug #73) came back from Windows Terminal painted with its own default background, not Skald's active True-Colour SGR background -- only cells an actual character later got written to picked up the correct colour. Confirmed by pixel-sampling a screenshot: text cells measured (182,182,182) = the configured #B6B6B6 v6 default bg, untouched cells measured (204,204,204) regardless of how early or late in the session they were written -- visible as patchy grey rectangles trailing exactly the shape of printed text against an otherwise uniform light background, matching Alexander's WinFrotz-comparison finding | New `PaintRestOfRow(startCol)` helper, called from `AfterLineBreak` AFTER the cursor is repositioned past the left pillar/picture, paints from there to window 0's own declared right edge (`GetWindowDeclaredRightEdgeCol`, never the screen's right edge) with plain spaces under the correct background SGR, then snaps the cursor back via CHA (`\x1b[{n}G`, no Win32 call, stays on the current row -- can't race per Bug #46). First attempt (a bare `\x1b[K` unconditionally at the very top of `AfterLineBreak`, before repositioning) was wrong on two counts, both caught by screenshot before committing: it erased from column 0 -- still under the still-undrawn inline picture at that point in the call -- visibly wiping part of pic=2/pic=216's artwork; and `\x1b[K` erases to the *screen's* right edge, which would have painted over the right pillar too. Build: 0 errors, **326/326 tests green**. **Live verified: background now uniformly (182,182,182) across the entire window 0 content area -- both paragraphs and previously-blank rows alike -- both inline pictures fully intact** |
| 77 | Bug #76's fix was necessary but NOT sufficient -- Alexander directly flagged "background colour and text background are still two different greys" after it shipped. A full-screenshot grey-value map (not point samples -- an earlier point-sample check gave a false all-clear because it happened to land in an already-correct patch) showed the fix only ever painted rows AfterLineBreak actually ran for (word-wrap newlines and blank-line PrintLines). Three more places jump the window-0 cursor to a new row WITHOUT going through AfterLineBreak, each left unpainted: (1) `SetCursor` (explicit @set_cursor, e.g. the "Banquet Hall" room-name heading printed after a gap of several blank rows following the first paragraph); (2) `SetWindow` re-entering window 0 (e.g. after the player's input prompt); (3) `PositionCursor` (draw_picture's own positioning, e.g. the pic=216 room icon jumping several rows past where pic=2's paragraph left off). Separately, even the already-fixed AfterLineBreak path had its OWN gap: it painted from the current MARGIN-adjusted column (GetWindowOrigin, which folds in set_margins -- 17 cells beside pic=2, 9 beside pic=216, confirmed Bug #75), never from the window's bare pillar-edge column -- leaving a permanently-unpainted strip between the pillar and wherever that paragraph's margin happened to start, most visible as the block below/beside an inline picture where no text ever lands | Two changes: (a) new `GetWindowRawOriginCol` (GetWindowOrigin without folding in the margin) used as PaintWindow0Rows's start column everywhere except the side-flow branch (where painting starts right of the picture, which is correct as-is); (b) the same "read the row before jumping, paint every row skipped on a forward jump" pattern already used for SetCursor extended to SetWindow (re-entering window 0) and PositionCursor (only when y!=0, i.e. an actual absolute jump, not the "use current cursor row" convention). PositionCursor's paint happens BEFORE the picture itself renders (later in the same DrawPicture call) -- safe, since the picture's own pixels simply draw over the flat background colour painted first. Build: 0 errors, **326/326 tests green** (unchanged -- same reasoning as #75/#76 for why no new unit test: pure console/cursor interaction). **Live verified via a full-screenshot grey-value diff map (green=correct #B6B6B6, red=wrong): the entire window-0 content area between the pillars is now uniformly green, including the strip beside/below both inline pictures that stayed red through the #76-only fix** |
| 78 | **WinFrotz-Vergleich Runde 3, R2-2 (Kompass-Farben) endlich geloest -- `TerminalGraphicIO._windowBuffers` (`Dictionary<int, WindowPictureBuffer>`) erlaubte nur EINEN Bildbereich pro Fensternummer.** Fenster 7 zeichnet drei dauerhaft koexistierende, nicht ueberlappende Bilder nacheinander (Banner `pic=5` bei Zelle (0,0), linke Saeule `pic=497` bei (0,5), rechte Saeule `pic=498` bei (106,5)) -- jede neue Position ersetzte den vorherigen Fensterinhalt komplett, sodass `_windowBuffers[7]` zum Zeitpunkt von Fenster 1s Kompass-Zeichnung (8 Sternebenen `pic=17/10/11/20/13/22/15/24` + `pic=481`) nur noch die rechte Saeule enthielt. Frischer `SKALD_IO_TRACE` zeigte fuer ALLE 8 Sternebenen konstant `ComposeAndRender trigger=win1 layers=2 -> union=(51,0) 135x48px` -- exakt Fenster 1s eigene Groesse: `layers=2` bestaetigte nur, dass BEIDE Fenster einen Puffer-Eintrag hatten, sagte aber nichts darueber aus, ob sie sich ueberlappen. Handrechnung der Zell-Bounds (Kompass (51,0)-(68,6) vs. rechte Saeule (106,5)-(120,30)) bestaetigte: keine Ueberlappung, `ComposeOverlapping`s Fast-Path gab den Kompass unveraendert zurueck, ohne je das Banner (mit dem eingebauten korrekten Braun-Kompass, per Ground-Truth-Komposit aus 0.4 bereits als "sieht exakt wie WinFrotz aus" bestaetigt) einzubeziehen. Zusaetzlich per PowerShell (`Add-Type` auf `Skald.Sound.dll`, echter `PngDecoder` + echter `ImageCompositor.Over()` in korrekter Zeichenreihenfolge) direkt verifiziert: die 8 Ebenen allein ergeben satte EGA-Palettenfarben (Cyan `(0,170,170)`x231, Grau `(170,170,170)`x226, Oliv `(170,170,0)`x132, Magenta `(170,0,170)`x77 von 666 opaken der 1800 Pixel) -- ohne Banner-Basis blieb genau das sichtbar, zusammen mit Darstellungsfehlern durch die fehlende Kreisflaeche (doppeltes "S", freischwebendes "W"). `pic=481` (der "rote Fleck" aus Punkt 2 derselben Vergleichsrunde) liegt bei Zell-Bounds (71,2)-(75,3) und ueberlappt das Banner ebenso wie der Kompass -- litt also am selben Root Cause, ohne separat untersucht worden zu sein | `_windowBuffers` ist jetzt `Dictionary<int, List<WindowPictureBuffer>>`: `UpdateWindowBuffer` sucht per (Col,Row) einen passenden Bereich INNERHALB der Liste des Fensters; findet es keinen (oder Groessenmismatch), wird ein neuer Eintrag HINZUGEFUEGT statt die Liste zu ersetzen -- fuer jedes Fenster AUSSER Fenster 0. Fenster 0 (der scrollende Fliesstext) behaelt das ALTE Ersetzungsverhalten bewusst bei (dieselbe Begruendung wie bei `_window7History`: unbegrenztes Wachstum durch fortlaufend neue Bildpositionen beim Scrollen waere sonst die Folge, und ein neues Raum-Icon soll ein altes an derselben Stelle weiterhin ERSETZEN, nicht ueberlagern). `ComposeAndRender`/`ComposeOverlapping` identifizieren den Trigger jetzt ueber (Fenster, Col, Row) statt nur ueber die Fensternummer, da eine Fensternummer keinen einzelnen Bildbereich mehr eindeutig meint -- `UpdateWindowBuffer`s Rueckgabewert (der konkret beruehrte Bereich) wird dafuer bis zum `ComposeAndRender`-Aufruf durchgereicht. Build: 0 Fehler, **329/329 Tests gruen** (326 + 2 neue Regressionstests in `ImageCompositorTests.cs`: `ComposeOverlapping_SameWindowTwoRegions_TriggerIdentifiedByPositionNotWindowAlone` und `ComposeOverlapping_BanquetHallCompassScenario_MergesOverlappingBannerButNotDistantPillar`, letzterer bildet exakt das Banner+Saeule+Kompass-Szenario nach). **Live verifiziert per Vorher/Nachher-Screenshot:** Kompass zeigt jetzt einen korrekt zusammengesetzten, gedeckten Kastanie-/Orange-/Cremeton-Kompass mit klar lesbarem N/W/E/S (vorher: sattes Cyan/Magenta/Weiss, dazu ein wegen fehlender Kreisflaeche freischwebendes zweites "W" und dupliziertes "S"); der zuvor auffaellige dunkelrote `pic=481`-Fleck neben dem Kompass ist ebenfalls verschwunden (jetzt normale Bannerfarbe, passend zur WinFrotz-Referenz) -- Punkt 2 der Vergleichsrunde damit ohne eigene Codeaenderung mit geloest. Commit `5a73ab5`, gepusht (verifiziert via `git fetch` + `git log origin/main`) |
| 79 | **Von Alexander per annotiertem Screenshot gemeldet: verstreute Textfragmente ausserhalb von Fenster 0s Rand, sichtbare Naehte/Luecken in den Saeulengrafiken — beides erst nach mehreren echten Spieler-Eingaben sichtbar.** `BeforeBlockingRead` (Bug #73, spielt Banner+Saeulen aus `_window7History` vor jedem Eingabe-Prompt erneut ein) sicherte und restaurierte die GETRACKTEN Felder `_activeWindow`/`_column`, nie aber die ECHTE physische Konsolen-Cursorposition. Frischer `SKALD_IO_TRACE` zeigte den Split direkt: `PrintLine win=0 col=26 real=(0,29)` — der getrackte Wert sagt korrekt 26 (direkt nach dem ">"-Prompt), der ECHTE Cursor steht bei Spalte 0, wo immer ihn die Saeulen-Replay-eigenen `RenderSixel`-Aufrufe zuletzt hinterlassen haben. Was als naechstes geschrieben wird — der Raumtitel, oder schlimmer: das ECHTE Tastatur-Echo der Terminal-eigenen Eingabezeile fuer den naechsten Spielerbefehl, das komplett an Skalds `Print()`/`IZMachineIO`-Tracking vorbeigeht — landet an dieser falschen physischen Position statt bei Spalte 26. Erklaert beide gemeldeten Symptome: verstreuter Text weit ausserhalb des Fensterrands, UND (wenn die fehlgeleitete Schreibposition zufaellig in eine Saeulen-Bildschirmzeile faellt) sichtbare Ueberschreibung/Luecke in den Saeulen-Pixeln. Bug #78 machte ein Landen INNERHALB der Saeulen deutlich wahrscheinlicher: `ComposeAndRender` fuehrt jetzt jeden Saeulen-Redraw korrekt mit dem Banner zusammen (echte Ueberlappung um eine Zeile, s. Abschnitt 0.3), wodurch die an `RenderSixel` gesendete Vereinigung von vormals nur der eigenen ~108x199px einer Saeule auf die volle 960x240px Banner+Saeule-Spanne wuchs (per Trace bestaetigt) — ein deutlich groesseres Sixel-Transfervolumen ueber mehr Bildschirmzeilen bei JEDER Runde, also ein deutlich groesseres Ziel fuer eine versehentlich hineinfallende Schreibposition. Der eigentliche Cursor-Restaurierungsfehler bestand schon VOR Bug #78 (diese Methode wurde von jenem Fix nicht beruehrt) und haette auch vorher an irgendeiner falschen Stelle gelandet — Bug #78 machte nur eine falsch gelandete Stelle sichtbar wahrscheinlicher. Vor jeder Code-Aenderung eine Wiederholungs-Kompositing-Erklaerung ausgeschlossen (nachvollziehbare Sorge, da Bug #78 Fenster 7s Regionen jetzt dauerhaft macht): `pic=497`/`pic=498` dekodieren mit rein binaerem Alpha (0 oder 255, keine Zwischenwerte), und die Simulation von 5 wiederholten `Over()`-Durchlaeufen auf denselben akkumulierten Puffer (passend zu 5 `BeforeBlockingRead`-Replays) ergab BYTE-IDENTISCHES Ergebnis zu einem einzelnen Durchlauf, 0 von 5976 Pixeln unterschiedlich — ausgeschlossen, bevor irgendein Compositing-Code angefasst wurde | Echte `(Console.CursorLeft, Console.CursorTop)`-Position vor der Replay-Schleife gesichert, im `finally`-Block explizit wiederhergestellt (`Console.SetCursorPosition`, try/catch nach etabliertem Muster), zusaetzlich zur bereits bestehenden Wiederherstellung der getrackten Felder. Build: 0 Fehler, **329/329 Tests gruen** (keine testrelevante Logik geaendert). **Live verifiziert:** derselbe Walkthrough (`northeast, south, west, east` nach frischem Restart), der zuvor die gemeldeten Fehler zeigte, rendert beide Saeulen jetzt als durchgehend saubere Spalten von Kapitell bis Basis, und das Spieler-Kommando-Echo erscheint korrekt direkt nach dem Prompt, keine verstreuten Textfragmente mehr. Commit `ebb4b73`, gepusht (verifiziert via `git fetch` + `git log origin/main`) |
| 80 | **Von Alexander per zwei annotierten Screenshots gemeldet: drei sichtbar unterschiedliche Hintergrundfarben gleichzeitig (weiss/hell hinter bestimmtem Text, dunkles Grau als eigentlicher Fensterhintergrund, mittleres Grau als Terminalhintergrund), zusaetzlich schwarze Baender nach Texteingaben.** Frischer `SKALD_IO_TRACE` zeigte: JEDER einzelne `WriteStyled`-Aufruf waehrend normalen Zork-Zero-Spieltexts nimmt den Markup-(Slow-)Pfad — 292 von 292 Treffern, 0 Fastpath-Treffer — weil das Spiel durchgehend `TextStyle.Fixed` gesetzt haelt, was allein schon die Fastpath-Bedingung (`_currentStyle == TextStyle.Roman`) scheitern laesst. Der Markup-Aufbau liess das Hintergrund-Tag komplett weg, wann immer `_currentBg` Default (Index 1) war, in der Annahme, ein nicht angegebener Wert wuerde einfach den bereits aktiven ANSI-Zustand durchscheinen lassen. Tut es nicht: Spectre.Console rendert jede vom Markup-Aufruf nicht genannte Farbe mit SEINER EIGENEN Vorstellung von "keine Farbe", nicht durch Vererbung des rohen ANSI-Zustands eines vorherigen Schreibvorgangs — sichtbar ueberall dort, wo nichts anderes den Bereich unmittelbar danach neu bemalt, am deutlichsten an Zeilenumbruch-Punkten (das letzte Wort vor einem Umbruch ist das Letzte, was in diese Zeile geschrieben wird) | `WriteStyled` gibt jetzt IMMER beide Farben explizit im Markup an, mit Fallback auf `GetEffectiveThemeColors()` genau dann, wenn das Spiel eine Farbe nicht selbst ueberschrieben hat — Spectre bleibt dadurch nie mehr etwas zum eigenstaendigen Auffuellen ueberlassen. 329/329 Tests gruen. Live verifiziert: exakt dieselbe Szene wie in Alexanders Screenshots (Banquet Hall → east → Kitchen) plus ein 9-Befehle-Stresstest mit vielen Scroll-/Redraw-Zyklen (inkl. eines wiederholten Todes-Prompt-Loops) rendern durchgehend einheitlich — keine weissen Flecken, keine schwarzen Balken mehr. Die in denselben Screenshots gemeldete Saeulen-"Geisterbildung"/off-margin-Text erwies sich separat als Bug #79 (bereits gefixt), nicht Teil dieses Fixes. Commit `aa0066b`, gepusht |
| 81 | **WinFrotz-Vergleich, letzter offener Punkt (Abschnitt 0.3): kleine, regelmaessig wiederkehrende "Bump"-Artefakte an den Seiten beider Saeulenschaefte (`pic=497`/`pic=498`), wie ein zusaetzliches Kragen-/Ring-Element.** Ausgeschlossen VOR dem eigentlichen Fund: nicht im Original-Artwork (roh dekodiert + PIL: Schaft komplett glatt), kein `BeforeBlockingRead`-Akkumulationseffekt (identisch ueber mehrere Replays). Root Cause per direkter Python-Nachbildung von Skalds EXAKTEM Resize-Pfad gegen die echten `pic=497`-Bytes gefunden (keine Terminal-Live-Session noetig): die Saeulen-Artworks nutzen klassisches MCGA-Aera ORDERED ROW DITHERING (zwei abwechselnde Volltonfarben, eine pro Quellzeile) zur Schattierungssimulation — bestaetigt per direktem Pixel-Sample (`(170,102,68)`/`(204,136,102)` im striktem Zeilenwechsel). `RenderSixel`s zweite Skalierungsstufe (logische 8px/Zelle → reale Terminal-Pixelgroesse, Faktor ~2,3-2,4x, deutlich dominanter als die milde erste Stufe `ApplyPictureScale`) nutzte reines Nearest-Neighbour, das bei einem streng alternierenden 2-Zeilen-Muster und nicht-ganzzahligem Skalierungsfaktor Quellzeilen ungleichmaessig dupliziert/verwirft — eine Python-Nachbildung der Pipeline ergab 83 anomale Laeufe von 3+ IDENTISCHEN aufeinanderfolgenden Ausgabezeilen (periodisch, Beat-Frequenz ca. alle 14 Zeilen) statt des feinen Ditherings — exakt das gemeldete "Kragen"-Erscheinungsbild. Bilinear-Interpolation derselben Pipeline ergab NULL solcher Laeufe | Neue `ResizeBilinear`-Methode (bilineare Interpolation, alpha-mitgemittelt) NUR fuer `RenderSixel`s finale Streckung — `ApplyPictureScale` bleibt bewusst Nearest-Neighbour (zeigte fuer sich allein kaum Anomalie; mehrere andere Fixes, u.a. Bug #63/#64, haengen an dessen exakter Ausgabegroesse). Kein dedizierter Unit-Test (reine Bildpipeline-Feinheit, wie bei den meisten `TerminalGraphicIO`-Rendering-Fixes nur live verifizierbar) — Build: 0 Fehler, **329/329 Tests gruen** (unveraendert). **Live verifiziert:** Screenshot der Banquet-Hall-Szene nach dem Fix zeigt beide Saeulen mit glattem, durchgehendem Farbverlauf ueber die volle Hoehe, deckungsgleich mit `ClaudeTools/winfrotz-reference-banquethall.png` — keine Ring-Artefakte mehr, auch nach Raumwechsel (`northeast` → Scullery) und dem zugehoerigen Bug-#73/#79-Scroll-Redraw stabil |
| 82 | Bei breiteren Konsolen (getestet: 208 statt 120 Spalten) uebermalte jede der 9 Kompass-`DrawPicture`-Aufrufe in Fenster 1 -- ueber `ComposeAndRender` (Bug #78) ein voller Sixel-Re-Render der Kompass+Banner-Vereinigung, dessen blickdichte Pixel immer visuell gegen zuvor geschriebene Zeichen gewinnen -- die kurz zuvor als Zeichen geschriebene Statuszeile (`Moves:`/`Score:`/Raumname/Koenigreich). In den bisher ueblichen schmaleren Testfenstern fiel das offenbar nicht auf (vermutlich weil die Statuszeile dort nicht mit der Kompass-Banner-Vereinigung ueberlappt) | `TerminalIO` bekommt einen virtuellen `OnTextChunkWritten(row,col,chunk,style,fg,bg)`-Hook (aufgerufen nach jedem `WriteStyled`-Chunk) sowie einen `WriteStyledAt`-Helper, der exakt dieselbe Markup-Logik wie `WriteStyled` an einer expliziten Position anwendet. `TerminalGraphicIO` merkt sich Fenster-1-Textchunks in `_window1TextHistory` (neue Chunks auf derselben Zeile ersetzen ueberlappende alte, damit die Liste nicht unbegrenzt waechst) und ruft nach JEDEM Bild-Composite-Render (unabhaengig vom ausloesenden Fenster, kein Aufwand wenn nichts getrackt ist) `RedrawWindow1Text()` auf, das jeden Eintrag an seiner gemerkten Position neu schreibt und die echte Cursorposition davor/danach sichert. Liste wird bei `EraseWindow(1)`/`(-1)`/`(-2)` geleert. Build: 0 Fehler, **329/329 Tests gruen** (keine testrelevante Logik geaendert, wie bei den meisten `TerminalGraphicIO`-Positionierungsfixes). **Live verifiziert bei 208 Spalten ueber mehrere Raumwechsel** (Banquet Hall -> Kitchen, per Screenshot): Statuszeile bleibt nach jedem Kompass-Redraw vollstaendig lesbar. Commit `fef04c8`, gepusht |
| 83 | **Kompass (Fenster 1) wich von WinFrotz ab (alle Zacken einheitlich orange, Buchstaben/Highlight fehlten, roter pic=481-Fleck):** (a) `ComposeOverlapping` pruefte nur direkte Ueberlappung mit dem Trigger -- der letzte Draw (pic=481, ueberlappt nur das Banner) zog den Kompass nicht in die Union, der opake Banner wurde per Sixel ueber den fertigen Kompass gemalt (transitive Huelle jetzt implementiert, Test `ComposeOverlapping_IncludesTransitivelyOverlappingLayers`). (b) Overlay-/Icon-PNGs nutzen rohe EGA-Schluesselfarben, die WinFrotz nicht woertlich zeichnet: `RemapEgaKeyColours` in `TerminalGraphicIO` (Kompass 45x40: Grau->(68,0,0); Olive/Magenta->(136,68,34); Cyan->(204,136,102); 10x7-Marker pic=481 transparent; Icons behalten Grau). Live gegen `winfrotz-reference-banquethall.png` verifiziert (Kompass + Raum-Icon). Diagnose-Technik: temporaerer Rohbytes-Dump direkt vor `SixelEncoder.Encode` + PIL -- trennt Compositing- von Quantisierungsfehlern. |
| - | **Kein Bug (Klaerung):** Seitenfluss-Einzugssprung in Fenster 0 (Befund B, Abschnitt 0.3.1) bei breiten Konsolen, vermutet als moeglicher Bug | Live-Vergleich mit WinFrotz bei identischer Fensterbreite (1920x1040px) zeigt dasselbe "eingerueckt neben Icon, Ruecksprung zu voller Breite sobald Icon-Hoehe ueberschritten" -- korrektes Seitenfluss-Verhalten, kein Code geaendert |

## Archiv aus CLAUDE.md (Sitzung 2026-09-30)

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
## Ausgelagert aus CLAUDE.md (Abschnitte 0.4-0.7: Ground-Truth-Komposit, GUI-Automatisierung, Diagnose-Tools, Sixel-Compositing-Test)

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

## Ausgelagert: Bugs #87-#104 (Detailtexte)
**Bugs #87-#98 (WinFrotz-Pixelvergleich, Referenz `ClaudeTools\winfrotz-reference-banquethall.png`):**
- **#87 Header 0x26/0x27 vertauscht:** v6: 0x26 = Font-HOEHE, 0x27 = Font-BREITE (Frotz `H_FONT_HEIGHT=38`).
  Fiel nicht auf, solange beide 8 waren. Behebt rechtsbuendige Statuszeile ("Score:", "Flatheadia").
- **#88 Echte Fontgroesse + uniforme Bildskalierung:** `FontPixelWidth/Height` = `GetRealFontPixelSize()`
  (10x20). `PicPixelScale` = `min(erfx,erfy)` wie WinFrotz `CalcScalingERF`. `ScreenWidth` (TerminalGraphicIO)
  auf `resoW*erf/FontW` begrenzt (96 statt 120 Spalten); `SetPictureReference` wird VOR
  `WriteInterpreterHeader` aufgerufen (Boot/Restart), sonst falsche Header-Breite.
- **#89 Newline-Countdown (Frotz `countdown()`):** Fensterprop 9 (`P_INTERRUPT`) wird bei JEDEM Zeilenumbruch
  (explizit + Wortumbruch) dekrementiert (`IGraphicIO.NewlineObserver` -> `WindowManager.CountNewline`, Hook
  in `AfterLineBreak`). Spiel-Routine r0552 gibt Leerzeilen = Prop 9 aus; vorher 6-11 Leerzeilen nach dem
  Icon-Absatz, jetzt 1 (WinFrotz 1-2). Interrupt-Routine (Prop 8) wird NICHT ausgefuehrt.
- **#90 Sixel-Exaktpalette:** `SixelEncoder.Encode(..., exactPalette=true)`: Bilder mit <=200 Farben behalten
  echte Farben (Quantisierung machte Grau 181 -> 204).
- **#91 Gamma 0,822 auf Bilder** (`ApplyWinFrotzGamma`): WinFrotz hellt Blorb-Palette auf ((102,34,0) ->
  (120,49,0)); Banner-Farben jetzt +-1 zur Referenz.
- **#92 Restflaeche rechts der Spielbreite** (`FillOutsideGameArea`): mit Fenster-0-Hintergrund gefuellt
  (182,182,182), keine hellere Flaeche mehr.
- **#93 Zeilenumbruch-Breite aus echter Zeilenstart-Spalte:** `GetEffectiveWidth` (TerminalGraphicIO) nutzt `SafeCursorLeft()-_column` als Basis statt der Row-Span-Pruefung (veraltet nach Scroll) -> erste Zeile neben dem Seitenfluss-Icon laeuft nicht mehr unter die rechte Saeule. Commit `b3263a4`-Nachfolger.
- **#94 Seitenfluss nach Terminal-Scroll:** `RenderSixel` merkt echte Icon-Oberkante (`_lastPicTopRow/_lastPicRows`); Einrueckung endet per Zeilenzaehler `_sideFlowLinesLeft` statt veralteter Zeilenindizes.
- **#95 Newline-Interrupt:** `ExecutionLoop.CallInterrupt` (Frotz direct_call) fuehrt P_NL_ROUTINE aus, wenn `WindowManager.CountNewline` 0 erreicht -> Spiel setzt `set_margins 0 0` zurueck (linker Rand wie WinFrotz).
- **#96 Flaechenfarbe:** Spielgrau `#B5B5B5` (=181 wie WinFrotz); OSC 11 setzt Terminal-Default-bg (Ende: OSC 111); Streifen neben Fenster 0 werden vor Pillar-Replay (`BeforeBlockingRead`) neu gefuellt.
- **#97 scroll_window:** `ScrollWindowPixels` nutzt `ESC[nS` (Zeilen = Pixel/FontPixelHeight), fuehrt `_maxWin0Row` nach. **OFFEN:** nach `>look` bleibt eine Leerzeile hellgrau (204 = 255*0.8) zwischen Echo und Raumueberschrift, 1 Leerzeile zu viel vor dem Icon, Ueberschrift nicht fett (WinFrotz). Trace: Vollbild-Sixel (960x600) wird nach `>` neu gerendert; Verdacht Sixel-Hintergrund/Zeilenhoehe dort.

- **#98 Stil/Flaeche/Leerzeile:** (a) `ExecutionLoop.ApplyTextStyle` = set_text_style OR Fensterprop 10 (Frotz `refresh_text_style`) bei set_window/put_wind_prop -> Raumueberschrift Bold. (b) `TerminalIO.SetTextStyle` leert Wortpuffer vor Stilwechsel; FASTPATH (SupportsColor=false im wt-Testlauf) schreibt Bold per `ESC[1m..ESC[22m`. (c) `BeforeBlockingRead` fuellt Zeilen unter dem Prompt mit Spielgrau (kein 204-Streifen mehr). (d) `_maxWin0Row` in `AfterLineBreak` = Cursorzeile-1 wenn die beendete Zeile Text hatte (`_prevLineCol`) -> Icon direkt unter Ueberschrift (vorher 1 Leerzeile zu viel).
- **#99 Icon direkt unter Ueberschrift:** `_maxWin0Row` (High-Water-Mark Fenster 0) wurde nicht um 1 verringert, wenn ein Zeilenumbruch am unteren Konsolenrand das Terminal scrollt -> `ClampTargetRowPastHighWaterMark` schob das Icon eine Zeile zu tief (Leerzeile zwischen Ueberschrift und Icon). Fix: `TerminalIO._rowBeforeBreak` (vor jedem `Console.Write('\n')` gesetzt); `AfterLineBreak` dekrementiert `_maxWin0Row`, wenn der Cursor nicht weitergerueckt ist. Live gegen WinFrotz-Referenz verifiziert (330/330).
- **#100 Grauer Streifen rechts neben dem Banner nach Restart:** `_outsideFilledHex`-Cache verhinderte das erneute Fuellen der Restflaeche nach `EraseWindow(-1/-2)`. Fix: Cache zuruecksetzen + `FillOutsideGameArea()` im Clear-Zweig. Live verifiziert (Restart ueber AutomationSocket: `restart`, `y`).
- **#101 Banner-Text (Moves/Score/Raumname) zu hoch:** Spiel sendet Fenster-1-Pixelzeilen y=15/36 (Font 20px); Integer-Division schnitt auf Zeile 0/1 ab. Fix: fuer Fenster 1 `Math.Round` -> Zeile 1/2. Gemessen gegen WinFrotz-Referenz (Oberkante Versalien rel. Banner: Ref 19/~43 px, Skald 22/42). X: Rechtskante identisch, Linkskante ca. 5px links (Zellraster). `SetCursor RAW`-Trace-Zeile ergaenzt.
- **#102 Weisser Texthintergrund (WT/pwsh mit Farben):** Spiel setzt fuer Fenster 0 `set_colour bg=9`; WinFrotz zeigt dort den Fensterhintergrund (Grau #B5B5B5), nicht Weiss. Fix: `TerminalApp.IsDefaultBackground(ZColor)` (virtual), in `TerminalGraphicIO` Index 9 -> Theme-Default. Test-Falle: `NO_COLOR=1` in der Claude-Shell -> Spectre ohne Farben, Bug unsichtbar; `launch-zz-verify.ps1` entfernt NO_COLOR, startet per `wt.exe pwsh`.
- **#103 Rechte Saeule nicht buendig:** Bild-X (`draw_picture` x=850) wurde per Ganzzahldivision abgeschnitten (Spalte 84 statt 85). Fix: `Math.Round` in `PositionCursor` (nur X). Gemessen: Saeulenkante 880 = Bannerkante.
- **#104 Abstand unter Intro-Icon:** WinFrotz meldet Schrifthoehe 23 (Banner-Zeilenabstand 24 = fontH+1; Skald 20/21), daher landet der Folgetext eine Zeile tiefer. Quelle: Windows-Frotz 1.25 (`Win/FrotzCore.cpp` `os_font_data`, ifarchive `WindowsFrotzSrc125.zip`); Spiel selbst sendet nur 2 Newlines. Heuristik: endet der Side-Flow auf der Leerzeile (`_prevLineCol==0`), eine zusaetzliche Leerzeile (inkl. `PaintWindow0Rows`). Raumicons unveraendert.
- **Geprueft ohne Befund (Spiel-Schritte NE/S/look/inventory/restart):** Scrollen unter dem Banner, Raumicon-Wechsel, Kompass/Pfeil, Statuszeile links/rechts (Score rechtsbuendig). Offen: Extra-Abstand unter dem Intro-Icon (WinFrotz ca. 0,5 Zeile mehr), Regel unbekannt. (2) Proportionalschrift (WinFrotz): nur im Terminal ein Problem (nur Monospace, nicht behebbar), im Web-Client kein Problem (proportionale Schrift moeglich). (3) #97-Leerzeile nach `>look`: live geprueft 2026-10-03, NICHT mehr vorhanden (Flaeche durchgehend 181).


---

# Bug-Tabelle (aus CLAUDE.md ausgelagert)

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


---

# Dateiliste (aus CLAUDE.md ausgelagert)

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


## Ausgelagert 2026-10-10: Bugs #87-#122 (v6-Grafik, WinFrotz-Pixelvergleich), vollstaendige Fassung der frueheren Abschnitt-0.3-Eintraege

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
- **#111/#112 UNDO (Zork Zero):** GraphicMachine hatte keine OnSaveUndo/OnRestoreUndo-Verdrahtung -> UNDO meldete 'Failed.' (jetzt Undo-Stack, SetUndoSlots, Restart leert ihn). Zusaetzlich Kernfehler in ExecutionLoop: @save_undo las Store-Byte NACH dem Snapshot, @restore_undo/v5-@restore schrieben 2 in die eigene statt in die Save-Variable (PC-1) -> jetzt korrekt (Test erweitert). #112: SetWindow(0) fiel ohne gespeicherte Position auf Spalte 0 statt Fensterursprung (Text '[Undone.]' unter der Saeule); EraseWindow(-1/-2) setzt _savedWin0Row=-1. Live gegen WinFrotz verifiziert (Moves 6, '[Undone.]').
- **#110 Zierbuchstaben/Pfeile vs. WinFrotz:** Mehrfarbige Icons (z.B. Pic 3 U, 42x35) wurden per Bilinear skaliert -> >200 Farben -> Sixel-Cube-Fallback (107,64,20 statt 120,48,0). Fix: wenige-Farben-Bilder (<=16, <=400px) nutzen Nearest (HasFewColours) = exakte Palette. Hoehenpfeile (10x7, Pic 479/480): Grau -> 68,0,0 (vorher blass). Great-Hall-Icon live gegen WinFrotz verifiziert (Raw-Palette + Gamma 0,822). WinFrotz-Testlauf: Frotz.exe Unblock-File, Eingabe per SendKeys (AppActivate 'Windows Frotz'); Weg zum U-Icon: ne,s,w,e,w,dive under table,wait,wait,get out,2x Leertaste. Hilfsskript ClaudeTools\zz-send.ps1 (AutomationSocket + Screenshot).
- **#109 Raum-Icons (21x21) vs. WinFrotz:** Quellfarbe Olive (170,170,0) wurde mittelbraun (136,68,34) statt dunkelbraun (102,34,0 -> Gamma 120,49,0) gemappt (`RemapEgaKeyColours`, `isRoomIcon`); Grau in Icons transparent. Transparente Icon-Pixel in Fenster 0 werden auf den Spielhintergrund abgeflacht (`FlattenOnBackground`), sonst schien das unbemalte Terminal-Standardgrau (204) durch das Sixel (obere Iconhaelfte heller). Pixelvergleich Banquet Hall (Referenz) + Kitchen: Farbe 120,48,0 vs 120,49,0, Fuellung 181. Hinweis: aktuelle lokale WinFrotz-Instanz rendert ohne Gamma (102,34,0) - massgeblich bleibt `winfrotz-reference-banquethall.png`.


## Ausgelagert 2026-11-08: Arthur Bugs #123-#134 und Savegames/Durchspiel (vollstaendige Fassung der frueheren Abschnitt-0.0-Eintraege)

- **Bug #123 gefixt:** (a) `WindowManager` loest Fenster `-3`/0xFFFD auf das aktive Fenster auf (Arthur zentriert Titelbilder per `get_wind_prop -3`; vorher 0 -> negative x/y, Bild unsichtbar). (b) Bilder in Fenstern 2-7 werden aus absoluter Pixelposition (Fenster-Ursprung + x/y) auf Zelle abgerundet und mit transparentem Rest-Padding gesetzt (Banner-Loch vs. Raumbild waren je bis 1 Zelle versetzt -> grauer Spalt). Live verifiziert (Churchyard).
- **Bugs #124-#127 (ZorkZero-Regression getestet):** #124 Banner-Repaint bei Palettenwechsel (nur wenn Window-7-Historie <= 4 Teile, sonst ZZ-Saeulen weg); #125 Sixel: transparente Pixel auf Spiel-Hintergrund flatten, nur wenn Bild < 60% Konsolenhoehe (sonst verdeckt ZZ-Saeulen-Overlay den Text); #126 SGR (Spielfarben) nach Sixel-Render neu setzen (Eingabe-Echo war hellgrau); #127 print_form (Ext 0x1A) ist Tabelle [len][ZSCII]..0, KEIN Z-String; output_stream 3 mit 3 Operanden schreibt 0-Wort ans Tabellenende. Debug: SKALD_TRACE_WIN3=1 dumpt Instruktions-Trace (ExecutionLoop, TraceSize 300) nach 	race-win3*.txt.
- **Bug #128 gefixt (Fenster-3-Meldungsbalken, Arthur):** Scroll-Region endet ueber Fenster 3 (`bottomLimit` aus win3.Y); nach DECSTBM Cursor wiederherstellen/Region hochscrollen (DECSTBM homed den Cursor -> Prompt ueberschrieb Text); `SuppressLineBreak` (kein LF in Fenster 3); CUP-VT beim Positionieren in Fenster 3; `BeforeBlockingRead`-Streifenrepaint (#96) endet ueber der Leiste (uebermalte den Balken - eigentliche Ursache). Alles nur aktiv wenn Fenster 3 Hoehe hat -> ZorkZero unberuehrt. 340/340 Tests (+9 `WindowManagerTests` fuer Fenster -3/0xFFFD). **Offen Arthur:** pixel-/farbgenauer WinFrotz-Vergleich (WinFrotz: weisser Balken ganz unten, schwarzer Hintergrund), 2 Leerzeilen zwischen Prompt und Balken pruefen, Walkthrough durchspielen (Save/Restore).
- **Bug #129 gefixt (grauer Fleck Merlin-Intro):** Auf Arthurs Text-Seiten blieben nie beschriebene Zellen (Zeilenrest, Zeilen unter dem Prompt) im Terminal-Grau 204 statt Spielgrau 181. `BeforeBlockingRead` fuellt sie jetzt (Zeilenende per `DumpScreen` ermittelt, `PaintWindow0Rows`), nur wenn keine Fenster-7-Historie, keine Bilder (`_windowBuffers`/`_canvas`) -> ZorkZero und Bildseiten unberuehrt. Pixeltest: 0 Pixel mit 204. 331/331 Tests.
- **Bug #130 gefixt (Arthur-Bildfarben):** (a) WinFrotz zeigt Arthurs Palette ROH (Pixelvergleich Szene/Banner gegen Blorb), ZorkZero gamma-aufgehellt -> `TerminalGraphicIO.PictureGamma` (false fuer Story `Arthur*`, in `TerminalApp` gesetzt); Titelbild jetzt farbgleich (+-1 durch 1%-Sixel-Aufloesung). (b) `RenderSixel`: grosse Few-Colour-Bilder mit Skalierung <=1,1 per Nearest statt Bilinear (exakte Palette, Trace `RenderSixel palette=14`). Windows Terminal gibt Sixel-Farben linear exakt wieder (Test). Church-Szene pixelverglichen: Skald +-2 gegen WinFrotz (153,120,84 vs 153,119,85). **Offen:** Titelbild/Sixel war 2x leer (Start: `dotnet run` braucht bis ~70 s, zu fruehe Screenshots; pic=2 einmal leer, nicht reproduzierbar); Arthur-Gamma-Ursache in WinFrotz unklar (gAMA identisch in ZZ/Arthur) -> per-Spiel-Schalter. 331/331 Tests.
- **Bug #131 gefixt (uneinheitlicher Hintergrund, Nutzerhinweis Screenshot):** Nach Voll-Clear (`EraseWindow -1/-2`) behielten nie beschriebene Zellen (Banner-Raender, Streifen unter dem Banner, obere Leiste) das Terminal-Grau 204 statt Spielgrau 181. `TerminalGraphicIO.EraseWindow` fuellt jetzt den ganzen Schirm per `PaintWindow0Rows` mit dem Spielgrau (Cursor wiederhergestellt); Bilder (transparent) liegen darueber. Church-Screenshot: 0 Pixel mit 204; ZorkZero-Sichtcheck unveraendert, einheitlich grau. 331/331 Tests.
- **Bug #132 gefixt (Arthur: Balken invertiert, Rahmenlinien, Text ueber Rahmen):** (a) Statuszeile (Fenster 1, Reverse) in `WriteStyledOnCanvas` invertiert gezeichnet (dunkler Balken 26, Schrift 181) statt Canvas-Sampling; Meldungsbalken Fenster 3 per `PaintMessageBar` (Hook `OnTextChunkWritten`) gleich invertiert ueber volle Breite (WinFrotz: weiss auf schwarz = Inverse zum Textfenster). (b) Rahmenlinien (pic 170/171, 2x100 px) fehlten nach Scroll: Replay in `BeforeBlockingRead` ueberspringt Bilder, die oberhalb der Scroll-Region starten (#106); hohe schmale Bilder (Hoehe > Breite) werden jetzt trotzdem replayt; waehrend des Replays wird die Scroll-Region zurueckgesetzt (Sixel am Regionende scrollte sonst um eine Zeile, Eingabe-Echo eine Zeile zu tief) und danach samt Cursor wiederhergestellt. (c) `RightAlignShift` nutzt min(Breite, rechte Fensterkante): Statuszeilentext ragte unter die rechte Saeule. ZorkZero-Sichtcheck (Start, ne, look): unveraendert. 331/331 Tests.
- **Bug #133 gefixt (Arthur Intro-Bild mit Grafikfehler):** Reproduktion (Nutzer): Start, N, Schwert-Bild, Enter, Intro-Text, Enter -> Seite mit Schwert + Merlin (pic 2, danach pic 3 bei x=121 y=76). Zwei Ursachen: (a) `ClampTargetRowPastHighWaterMark` (#60) schob pic 3 hinter die Text-Obergrenze von Fenster 0, die das 30-Zeilen-Bild pic 2 selbst auf Zeile 29 gesetzt hatte -> Bild auf 18-px-Streifen in Zeile 29 abgeschnitten; (b) die Randstreifen-Fuellung links neben Bildern (#77, `PaintWindow0Rows` in `DrawPicture`) malte Spielgrau ueber das darunterliegende Bild (graues Rechteck). Fix: Feld `_textSincePicture` (nur nach Fenster-0-Text darf ein neues Bild hinter die Marke geschoben werden) und `_overlayDraw` (Bild auf Bild: keine Randfuellung); `EraseWindow -1/-2` setzt `_lastPicRows`/`_textSincePicture` zurueck. Verifiziert per Screenshot (Merlin-Seite vollstaendig), ZorkZero Start + ne unveraendert, 331/331 Tests. Hinweis: `KEY:` + CR wirkt nicht als Enter; Enter per Leerzeile an den AutomationSocket senden.
- **Bug #134 gefixt (Meldungsbalken blieb stehen):** Arthur loescht Fenster 3 (`EraseWindow 3`) vor dem naechsten Befehl; WinFrotz zeigt danach nichts mehr, Skald liess die alte Meldung (z.B. "Hints have been disallowed ...") stehen. `TerminalGraphicIO.EraseWindow` malt jetzt die Balkenzeile(n) unterhalb der Scroll-Region mit dem Seitengrau neu (Cursor wiederhergestellt). Verifiziert: nach `hints off` Meldung sichtbar, nach `look` Zeile leer. 340/340 Tests.
- **Savegames/Durchspiel (17.-18.10.2026):** `ClaudeTools\saves\` (ungetrackt) mit `README.md`: 01 graveyard_torque_worn, 02 behind_gravestone_standing, 03 town_square_floyd_thanked, 04 outside_merlins_cave, 05 crystal_cave_bag. Restore: Datei nach `src\Skald.Terminal\bin\Debug\net10.0\win-x64\SAVE\Arthur_autosave.qzl` kopieren, Spiel starten, am Startprompt `y` (funktioniert); `save` im Spiel schreibt immer `Arthur_autosave.qzl` ohne Slot-Abfrage. Befehlsfolge: n, 3-4x Enter (Leerzeile an Socket), get torque, examine torque, examine crystal, hints off, wear torque | east, pray, west, hide behind stone, wait, yes (Frage), get up | out, south, ask idiot about invisible knight, ask idiot about himself, thank floyd | west, west, southwest, northwest, northwest | north, get bag, look into crystal ball. **WinFrotz-Vergleich Skald vs WinFrotz (Churchyard, Church, Behind gravestone, Town square, Meadow, Outside Merlin's cave): Banner, Szenenbilder, Farben, Rahmenlinien und Text stimmen ueberein; Crystal cave in WinFrotz nicht auswertbar (Fenstergroesse geaendert, Bild halb gezeichnet).** Hilfsskripte: `ClaudeTools\wf-send.ps1` (WinFrotz per WM_CHAR), `enter-send.ps1`.

---

## Ausgelagert 2026-12-09: OFFEN Shogun und OFFEN Journey (vollstaendige Fassung der frueheren Abschnitt-0.3-Eintraege, Stand 2026-11-14 bis 2026-11-24)

**OFFEN Shogun (Stand 2026-11-14, Vergleich mit WinFrotz, Walkthrough `GAME\Shogun_Walktrhough.txt`; Szene 1 bis FORE/Below Decks inkl. MORE geprueft, Rest offen):**
- **ERLEDIGT (14.11., MORE):** Frotz-line_count pro Fenster (WindowManager.CountLineForMore/ResetLineCounts; Reset bei Eingabe und erase_window; -999 = aus), `[MORE]` ueber NewlineObserver (GraphicMachine) und in Op_ScrollWindow vor Vollfenster-Scroll mit ungelesenem Text (Grund: WinFrotz fuellt das Fenster per Newlines bis MORE ausloest, Skald-Monospace ist frueher voll, Spiel sieht Cursor unten). `TerminalIO.MorePrompt` (Taste per Console.ReadKey, bei Playback uebersprungen). Shogun FORE -> Below Decks zeigt jetzt `[MORE]`. Arthur und ZorkZero geprueft: kein falsches [MORE] (ZorkZero-Automation: `ClaudeTools\launch-zorkzero-auto.ps1`, Port 5199).
- **ERLEDIGT (15.11., Scale2x):** Grafik-Option `Scale2x` (Settings-Menue, Config `Graphics.Scale2x`, wirkt ab naechstem Renderer-Start) ist in Commit 8daef6d enthalten; Testskript `ClaudeTools\launch-shogun-s2x.ps1`. Offen: Scale2x-Ausgabe visuell gegen WinFrotz/Normaldarstellung vergleichen.
- **ERLEDIGT (15.11., xBRZ):** zweiter optionaler Scaler `Skald.Sound.XBrz` (C#-Port der Referenz, Faktor 2-6, Referenz in `docs/xbrz/`): Config `Graphics.XBrz` / `graphics.xbrz`, CLI `--xbrz` / `--no-xbrz`, Settings-Menue "xBRZ-Grafik"; Vorrang vor Scale2x; Hook in `TerminalGraphicIO.ApplyPictureScale` (ein Pass mit groesstem ganzzahligem Faktor <= 6); `XBrzTests` (366 Tests gruen). Offen: visueller Vergleich xBRZ vs. Scale2x vs. aus (Shogun/Arthur), Lizenz GPLv3 der Referenz beachten.
- **ERLEDIGT (07.12., SharpScaler):** Eingebaute Scaler `Scale2x.cs`/`XBrz.cs` (+Tests, `docs/xbrz/`) entfernt; stattdessen Bibliothek SharpScaler 1.0.0 (`SharpScaler.All`, Pakete in `libs/nuget/` + `nuget.config`). Neu `Skald.Sound/PictureScaler.cs` (Familien scale2x/mmpx/scalefx/depixel/hqx/xbrz, Faktorwahl), Config `graphics.scaler` (alte Keys `scale2x`/`xbrz` werden migriert), CLI `--scaler <id>`, Terminal-Settings: eine Unterliste statt Einzelpunkte, Web: serverseitig in `WebGraphicIO.EmitPicture` + Web-Settings-Select "Picture scaler" (localStorage `sk_scaler`, mit `load` gesendet, live per Command `scaler`). `--help`/`-h` ergaenzt, CLI-Optionen in README.md. Tests: `PictureScalerTests.cs`. **Web-Schrift (V6-Canvas):** Default 20 px, folgt der Settings-Schriftgroesse beim Spielstart (`fontPx` in `load`, `WebGraphicIO.SetFontPx`), Hinweis + Neuverbindung per Restart bei Aenderung, siehe `docs/WEB_GRAFIK.md`. Commit steht aus.
- **ERLEDIGT (16.11., kein Bug):** Leerzeile oben im Textfenster nach Raumwechsel: Das Spiel scrollt 720 px und setzt den Cursor per set_cursor auf y=21 (= Zeile 1, 2. Zeile); WinFrotz macht dasselbe (y=14 bei 13-px-Zeilen), die Luecke ist dort nur kleiner (Fonthoehe 13 statt 20). Spielverhalten, keine Aenderung noetig.
- **OFFEN 2 (Stand 16.11.):** Shogun-Walkthrough parallel gegen WinFrotz bis `OPEN THE DESK` (Pilot's Cabin) geprueft: Text, Score/Moves (15/15), Bilder, Statuszeile, Pillars stimmen ueberein. Beobachtungen: (a) Skald zeigt nach Satzende-Doppelleerzeichen am Zeilenumbruch ein fuehrendes Leerzeichen (` Vinck pulls...`, ` Other members...`), WinFrotz bricht proportional anders um, ob Frotz es unterdrueckt ist ungeprueft; (b) `Cockroaches swarm on the floor.` im Passageway: am 14.11. nur in Skald, am 16.11. nur in WinFrotz sichtbar, also Zufallsereignis des Spiels (erledigt, kein Bug). Weiter ab `TAKE THE QUILL AND THE KEY`; Hilfsskript `ClaudeTools\sg-lib.ps1` (SK/WF/Shot), Befehle in Ketten von max. ~4 pro Tool-Aufruf (sonst Timeout).
- **OFFEN 3:** Interpreter-Zeile im Shogun-Menue kosmetisch (Skald "IBM 6.65", WinFrotz "Amiga 6.70"), niedrige Prioritaet.
- **OFFEN 4:** Fuehrendes Leerzeichen am Zeilenanfang nach Satzende-Doppelleerzeichen beim Umbruch (Shogun, siehe OFFEN 2a): pruefen, ob Frotz es unterdrueckt; ggf. in `WriteStyledTracked` (TerminalApp.cs) am Umbruch fuehrende Leerzeichen verwerfen.
- **OFFEN 5:** Visueller Vergleich Scale2x vs. xBRZ vs. aus (Shogun/Arthur) gegen WinFrotz; GPLv3-Lizenzhinweis der xBRZ-Referenz beachten.
- **OFFEN 6:** Arthur-Durchspiel ab Merlin's cave weiter gegen WinFrotz; ZorkZero: Zierbuchstaben/mehrfarbige Icons nicht neu verglichen; benannte Save-Slots fehlen (nur ein Autosave-Slot).

**OFFEN Journey (Stand 21.11.2026; Walkthrough `GAME\Journey_Walkthrough.txt`, Teil I bis Huette/Follow Smoke geprueft, Rest offen):**
- **ERLEDIGT (19.-21.11.):** Journey (Release 83, Serial 890706) meldet Interpreter-Nr. 4 (Amiga, wie WinFrotz) -> Routine 0x4DA4 setzt Flag G9F=1 -> oberer Rahmen "JOURNEY" wird gezeichnet (Shogun/Arthur bleiben bei 6, s. OFFEN 3); V6-Font 3 -> Box-Drawing (`ExecutionLoop.MapGraphicsFont`); `erase_window 0` mit Rahmen (row0<=1); kein Wrap-Umbruch in letzter Fenster-1-Zeile (`SuppressWidthBreak`, sonst Scroll-Versatz); `erase_line <pixels>` loescht nur diese Breite (`EraseLine(int)`); Textfenster 0 scrollt per eigenem Zeilenpuffer nur im eigenen Rechteck (`IGraphicIO.ManualWindow0Scroll`, nur Journey); Textfarbe und untere Rahmenlinie einheitlich grau. Refresh (Game > Controls) gegen WinFrotz geprueft: identisch (Textfenster danach leer).
- **Menue-Tasten Journey (aus Z-Code 0x540C + live):** Hoch/Runter = Eintrag, Rechts/Links = Spalte, Leertaste = in Befehlsspalte, Enter = waehlen, Anfangsbuchstaben der 1. Spalte = Direktwahl (`r`, `p`, `f`).
- **Pruefwerkzeuge (`ClaudeTools/`):** `jtest.ps1` (Start bis Lavos), `jkeys.ps1` (Tasten + Screendump, bricht ohne Fenster-Fokus ab), `jplay.ps1` (Tasten + Menue/Text/Rahmenpruefung kompakt), `jframe.ps1` (Rahmen per SCREENDUMP), `jpix.ps1` (Rahmen per Pixel), `zdis.py` (Z-Code-Disassembler).
- **Sherlock-Abgleich (V5):** `GAME/Sherlock_Commands.txt` (Befehlsliste; `!x` = Taste, `@if rx ? a : b`, `@re rx => vorlage $1`, `@until rx : cmd` fuer Zufallsstellen) wird von `SherlockWalkthroughTests` headless gespielt (`Sherlock_Dump`: `SHERLOCK_CMDS`/`SHERLOCK_OUT`, `ClaudeTools/shrun.ps1`). Gegen WinFrotz: `ClaudeTools/wf-run.ps1` (spielt die Liste per PostMessage, Transkript per script-Dialog + UI Automation), Auswertung `ClaudeTools/sh-compare.ps1`. Bekannte Zufallsunterschiede: Herzfrequenz, Passwort, Begleiter-Saetze.
- **VERWORFEN (Linienstaerke):** Skald-Rahmenlinien sind 2 px dick (WT-Box-Zeichen, bei dieser Zellgroesse nicht duenner), WinFrotz 1 px. Duenne Glyphen (U+2015, U+258F, U+2595) sind im Testfenster 1 px und lueckenlos, im Skald-Fenster mit Sixel-Bildern aber gestrichelt (3-4 px Luecke pro Zelle) -> zurueckgenommen.
- **J1 (weitgehend erledigt, Rest siehe "J1 noch offen"):** Rahmen per Sixel zeichnen, **als generische Grafik-Loesung** (auch fuer andere Faelle nutzbar). Idee: Textchunks, die Grafikzeichen sind (V6-Font 3; Bitmaps aus WinFrotz `GfxFont.bmp`, 256x24 px, 8x8-Glyphen fuer Zeichen 32..127), nicht als Unicode ausgeben, sondern als Bitmap in die Sixel-Ebene zeichnen; Terminalzelle mit Spiel-Hintergrund freihalten. Bausteine wiederverwenden: gebuendeltes Frame-Rendering (#114/#117/#120, Fenster 7/1) und Sixel-Renderer; allgemeine API z.B. "Glyph-/Primitiv-Overlay" (Rechteck, Linie, Glyph-Bitmap in Pixelkoordinaten), damit sich auch Linienstaerke, Zierbuchstaben und mehrfarbige Icons (s. OFFEN 6) damit loesen lassen. Fallback: Box-Drawing, wenn kein Sixel. Abnahme: `jpix.ps1` (Linien 1 px, lueckenlos), WinFrotz-Screenshot-Vergleich, Tests gruen; Shogun/Arthur duerfen sich nicht aendern (Flag nur fuer Journey).
  - **J1 Stand 22.11. (committet, ab 24.11. STANDARD an, nur Journey; Schalter `config.json` `graphics.frameOverlay` (Default true) und Env `SKALD_FRAME_BG=0`; Code in `FrameOverlay.cs` + Hooks `TerminalApp.cs`/`TerminalGraphicIO.cs`, Tests `FrameOverlayTests.cs`):** Rahmenglyphen (`┌┐└┘─│` + weisse `erase_line`-Linien) werden nicht mehr als Text geschrieben (`CaptureFrameChunk`/`EraseLine` -> `CaptureFrameGlyph(row,col,c)`), sondern als Zellen gesammelt und als transparentes 1-px-Sixel-Overlay gezeichnet (`RenderFrameOverlay` in `BeforeBlockingRead`). Im Skald-Fenster geprueft: Layout identisch zur Baseline, Linien 1 px scharf und lueckenlos, Menue-Navigation und Textwechsel ok, Fallback ohne Env = alter Stand, 391 Tests gruen.
  - **J1 Erkenntnisse:** (1) Windows Terminal skaliert Sixel vertikal ~0,95 (CSI 16t meldet 20 px, echte Zelle 19 px): waagerechte 1-px-Linien nur an der Zelloberkante (Bild-y = Zeile*20) scharf, in Zellmitte 2 px grau; senkrechte unkritisch. (2) Hohes Sixel am unteren Rand scrollt das Fenster: `ESC[?80h` (DECSDM) vor dem Sixel, `ESC[?80l` danach, ein Sixel ab (1,1). (3) C#-Falle: `"\x1b8"` ist ein Zeichen (U+01B8, gibt `?` aus) -> `\u001b8` benutzen. (4) Sixel bleibt stehen, bis Zellen ueberschrieben werden: bei `EraseWindow(-1/-2/1)` und Layout-Wechsel alte Overlay-Zellen mit Leerzeichen leeren (`ResetFrameOverlay`). (5) Text ueber Sixel-Hintergrund ueberschreibt nur die geschriebenen Zellen (getestet mit `ClaudeTools/test-sixel-bg.ps1`, `test-sixel-bg2.ps1`: Text-Aenderung, ECH, Backspace-Echo, opake/transparente Grafik drueber); transparentes Sixel zeigt den Hintergrund darunter weiter. (7) Kopfzeilen mit Text ("JOURNEY", "The Party"): Linie durch die Textmitte wie im Original, als Doppelzeile (Bildzeilen 9+10; eine einzelne Zeile in Zellmitte waere wegen der 0,95-Skalierung 2 px grau); erkannt ueber Nicht-Leerzeichen-Text zwischen den Waagerechten derselben Zeile (`FrameOverlay.TextRows`). Sixel-Seitenverhaeltnis `"20;19` zur Skalierungskorrektur getestet: wirkungslos (Windows Terminal streckt dann 2x). (6) Resize zerstoert den Journey-Bildschirm auch ohne Overlay (Skald unterstuetzt Live-Resize hier nicht), Sixel ausserhalb des Fensters geht beim Verkleinern dauerhaft verloren.
  - **J1 noch offen:** Stand 24.11. erledigt und vom Nutzer abgenommen: Balken als 3-px-Flaechen im Overlay, Overlay Standard, Linienenden schliessen an Senkrechte an, Menue-Auswahl in Journey invertiert (`BoldIsBright` -> SGR 7 in `TerminalApp.cs`/`TerminalGraphicIO.cs`, nur Journey; Reverse wird im Redraw-Pfad mit `ESC[27m` zurueckgesetzt), `graphics.frameOverlay` in config.json (+ `config.default.json`, `docs/REFERENCE.md`, Test). Erledigt 24.11.: (1) Settings-Menue-Eintrag `frameOverlay` ("Journey-Rahmen-Overlay", de/en, wirkt ab naechstem Spielstart). (2) Zellgroesse jetzt aus `GetRealFontPixelSize()` (CSI 16 t) per `FrameOverlay.SetCellSize` (Standard 10x20, Test vorhanden; mit anderer Schriftgroesse im Terminal noch nicht live geprueft). Offen: (3) Glyph-Bitmaps aus `GfxFont.bmp` als allgemeine Primitive - Befund 24.11. (statischer Scan nach `set_font`-Konstanten in GAME\*): Font 3 nutzen nur Journey (V6, nur die schon gemappten Rahmenzeichen) und BeyondZork.z5 (V5, Karte/Runen, `_graphicsFont` greift nur fuer V6); ZorkZero/Arthur/Shogun setzen nur Font 1 und 4, die Zierbuchstaben kommen also nicht ueber Font 3. Vor der Umsetzung klaeren, ob BeyondZork das Ziel ist; (4) Test-Skripte `ClaudeTools/test-sixel-*.ps1` sind ungetrackt (nur Referenz). Falle: eine laufende Skald-Instanz sperrt `bin\Debug\...`, dann scheitert der Build still (alter Stand im Sichtcheck) -> vorher beenden oder mit `-o` in ein Temp-Verzeichnis bauen.
- **OFFEN J2:** Journey-Walkthrough als Unit-Test soweit umsetzbar. Stand: `src/Skald.Tests/JourneyWalkthroughTests.cs` (9 Tests, je < 50 ms, ueberspringt ohne `GAME\Journey.z6`): Intro -> Lavos, Laden/Buy Map, Taverne/Minar annehmen, Weg bis Follow Smoke, Huette (Knock, Tell Truth, Look Around), Huette verlassen -> Stream-Ankunft (`HutProceed` = `RIGHT DOWN DOWN RIGHT ENTER`), Refresh. Eingabe = read_char-Tasten (`UP/DOWN/LEFT/RIGHT` = 129-132, Enter = `\n`, Leertaste, Buchstaben); Pruefung = Text Fenster 0 + Menuetext Fenster 1. Stream ist umgesetzt (`Journey_Stream_ElevationAtTag`: `StreamExamine` + `StreamFindGoldTwice` + `StreamElevationAtTag`; danach Lake-Szene "Minar dove in"). Lake ist umgesetzt (`Journey_Lake_Proceed`: ein `ENTER` -> Szene "narrow cave"; weiteres `ENTER` = Sackgasse "never see Minar again" mit Proceed/Back/Game). **Offen:** Cave laut Walkthrough "Cast glow on staff, enter pool" - im Cast-Menue der Cave-Szene stehen nur Mud/Elevation/Tremor/Rain/Wind (kein Glow); Menue-Eintraege der Szene (Enter-Eintrag, Pool) live mit `jkeys.ps1` klaeren. **Naechster Schritt:** Cave, dann Nymphs, River, Mountain (Ende Teil I), danach Teile II-IV soweit deterministisch. **Erkenntnis Menue-Navigation (Stream):** Cursor startet in Spalte 1 (Proceed/Game, nur Zeilen mit Eintrag); Leertaste springt in die Befehlsspalte (erste Zeile = Bergon: Get Advice, sonst direkt Praxix: Cast), DOWN wechselt die Zeile (Esher: Examine/Find Gold), Enter wiederholt denselben Befehl (Find Gold x2 = `ENTER ENTER`); Cast: Enter -> Untermenue, Enter -> Elevation, Zielliste Bergon/Esher/Minar/Tag. Nach einer Aktion steht der Cursor wieder in Spalte 1. Diagnose: `JourneyIO.Hi` (hervorgehobener Eintrag je read_char; Hervorhebung = Bold, Fenster-1-Koordinaten in Pixeln, 10x20) und `Ev`. **Allgemein:** Buchstabentasten wirken nur in manchen Menues (Huette: `k` = Knock), im Stream-Menue nicht; Enter fuehrt den gewaehlten Eintrag aus (Standard Proceed), Leertaste springt/oeffnet (z.B. Cast-Untermenue mit Elevation/Tremor/Wind/[cancel]); `e e ENTER` sprang unerwartet bis zur Lake-Szene. Die Menue-Logik live im Skald-Fenster mit `ClaudeTools/jkeys.ps1` (Parameter `-Keys`, `-Wait`, `-Rows`) nachvollziehen, dann als Tastenskript in die Tests uebernehmen. Grenzen: Zufall -> Seed fixieren, Timeout-Reads, Bilder/Sound nicht pruefbar. Vorlage: `ShogunWalkthroughTests.cs`.


## Ausgelagert 2026-12-20: Abschnitt 0.0 (Arthur/Shogun-Detailpunkte) und 0.3 (Stand je Engine) aus CLAUDE.md, vollstaendige Fassung

### Aus 0.0 (Arthur, Shogun, Savegames, Test-Werkzeug-Lehren)

- **Arthur Bugs #123-#134 gefixt (Volltext: `CLAUDE_HISTORY.md`, "Ausgelagert 2026-11-08").** Kernlehren: Fenster `-3`/0xFFFD = aktives Fenster (#123); Bilder in Fenstern 2-7 aus absoluter Pixelposition + transparentem Padding (#123); Fenster-3-Meldungsbalken ueber Scroll-Region/DECSTBM, Balken nach `EraseWindow 3` neu malen (#128/#134); `PictureGamma` false fuer Arthur (#130); Statuszeile/Meldungsbalken invertiert (#132); Bild auf Bild ohne Randfuellung (#133); ZorkZero-Regressionen #124-#127 (Banner-Repaint, Sixel-Flatten, SGR nach Sixel, print_form). Debug: `SKALD_TRACE_WIN3=1` dumpt Instruktions-Trace nach `trace-win3*.txt` (danach loeschen, nicht committen).
- **Bugs #135-#139 gefixt (2026-11-08, Commits 51ad002 + 185ae5a):** #135 Arthur nutzt WinFrotz-Farben (Textfenster weiss auf schwarz, Statuszeile/Balken invers): `TerminalGraphicIO.BlackWhiteTheme` (in `TerminalApp` fuer Story `Arthur*` gesetzt; Setter ruft `ReapplyDefaultTheme()` + OSC 11, weil die Startfarben schon im Konstruktor festgelegt werden); ZorkZero bleibt Spielgrau 181. #136 `EraseWindow -1/-2` leert `_window7History` (nach `restart` blieb das alte Banner ueber dem Titelbild). #137 Rechts ausgerichteter Statustext: Reste des Vorgaengertexts links davon (`StSSt John's Day, Terce`) -> `_rightTextStart` pro Zeile in `TerminalApp`, die Luecke wird mit Leerzeichen ueberschrieben. #138 Randstreifen rechts vom Spielbereich in Fremdfarbe (~#1E1E1E) nach fettem Text + Scroll -> `BeforeBlockingRead` fuellt den Aussenbereich per `FillOutsideGameArea()` neu (Ursache nicht gefunden, Symptom behoben). #139 `DrawPicture`: x/y sind 16-Bit mit Vorzeichen (65342 = -194 bei groesseren Fenstern); Werte >= 0x8000 -> 1, vorher `OverflowException` in `PadTopLeft` (w*h*4) und Fatal-Abbruch.
- **Arthur WinFrotz-Abgleich (Stand 2026-11-08):** Titelbild, Churchyard, Church, Behind gravestone, Town square, Meldungsbalken und Zeitlimit-Ende (Prompt `UNDO, RESTORE, ...`) stimmen mit WinFrotz ueberein; bei vollem Textfenster sitzt der Prompt wie in WinFrotz auf der untersten Textzeile. **Erweitert (2026-11-08): auch Meadow-Route, Outside Merlin's cave (Merlin-Bild, blauer Rahmen) und Crystal cave (Kristallkugel-Bild, `get bag`, `look into crystal ball`) stimmen mit WinFrotz ueberein; Arthur-Durchspiel ab Merlin's cave weiter offen.** Headless-Test `ArthurWalkthroughTests` (Seed 1) spielt `src/Skald.Tests/Walkthroughs/Arthur_Commands.txt` bis hinter den Thron (Passwort; 2026-12-10 erweitert, Taverne bis Thronraum live gegen WinFrotz: Bilder/Rahmen/Farben/Statuszeile identisch). Weiter nur mit dem Passwort-Gedicht aus der Spielverpackung (Vers/Zeile zufaellig; Loesung: ifarchive `infocom/hints/solutions/arthur.txt`). Dabei behoben: zusaetzliche Leerzeile nach Raumueberschrift/"Time passes..." bei Bildwechsel -> Sixel-Bild endete auf der letzten Zeile des Scrollbereichs (Fenster-3-Balken darunter), Bug-#107-Zuschnitt prueft jetzt auch das Scrollbereich-Ende; Diagnose per `Arthur_Dump` (Env `ARTHUR_CMDS`, `ARTHUR_OUT`). Headless reicht EIN `yes` auf die Wartefrage. WinFrotz-Lehre: nach `hide behind stone`, `wait` kommen ZWEI Wartefragen, beide mit `yes` beantworten (`no` -> Zeitlimit-Ende), dann `get up` etc. Titelbild "2x leer" war nicht reproduzierbar (Start-Timing, `dotnet run` bis ~70 s).
- **Shogun.z6 WinFrotz-Abgleich (2026-11-10/11):** (1) GetEffectiveWidth: rechter Rand (RM) gilt relativ zur Fensterkante (GetWindowTextRightEdgeCol = (X-1+Width-RM)/fpw), nicht zur Bildschirmbreite. (2) EnsureTerminalSizeForPictures (in SetPictureReference): Terminalfenster per user32 auf >= 4x Reso (128x40) vergroessern, vor dem Header-Write; SKALD_NO_RESIZE=1 schaltet ab. (3) Seitenbild (top-anchored) Spalte aus exakter Pixelposition 
ound((X-1+x-1)/fpw); Replay-Paint der ersten Textzeile (PositionCursor, !topAnchored) loeschte Textzeile 1; Fenster-0-Bild liegt im Compose unter den Fenster-7-Saeulen. (4) ZSCII 11 (Satz-Leerzeichen) -> zwei Leerzeichen. (5) quit/inventory unbekannt: Wörterbuch-Encoder suchte nicht in A1 der Custom-Alphabet-Tabelle (Header 0x34, Shogun A1 = jqvxz...) -> ZsciiEncoder.EncodeForDictionary durchsucht A1 (Shift 4). (6) Statuszeile Score:/Moves:: V6 output_stream 3 muss beim Schliessen die Pixelbreite in Header 0x30 (H_LINE_WIDTH) schreiben (Zeichen x fpw); sonst Breite 0 und Label/Wert am selben x. Debug: SKALD_TRACE_OPS=1 loggt Opcodes (+Operandentypen, Store) solange Fenster 1 aktiv ist, SKALD_WATCH_VARS=83,102 loggt Aenderungen der Variablen (dezimal) mit PC; get_wind_prop und Tokenise stehen im IO-Trace. Offen: Newline-Interrupt setzt am Fensterende RM=2 (Text unter Bild), Statuszeile Moves: Hervorhebung, schwarzer Bildrahmen, linker Randstreifen, Kursiv.
- **Savegames/Durchspiel Arthur:** `save` schreibt immer `Arthur_autosave.qzl` (kein Slot) nach `src\Skald.Terminal\bin\Debug\net10.0\win-x64\SAVE\`; Restore: Spiel starten, am Startprompt `y` (erstes Zeichen wird verschluckt, wiederholen). Befehlsfolge: n, 3-4x Enter (Leerzeile an Socket), get torque, examine torque, examine crystal, hints off, wear torque | east, pray, west, hide behind stone, wait, yes (Frage) | get up, out, south, ask idiot about invisible knight, ask idiot about himself, thank floyd | west, west, southwest, northwest, northwest | north, get bag, look into crystal ball. Save/Restore live verifiziert (Behind gravestone, 2026-11-08). **Auf dieser Maschine fehlen** `ClaudeTools\saves\` (Slots 01-05 + README) sowie `wf-send.ps1`/`enter-send.ps1` — bei Bedarf neu aufbauen (WinFrotz-Eingabe: `PostMessage WM_CHAR`, s. oben).
- **Test-Werkzeug-Lehren (2026-11-08):** Screenshot: `C:\ai\Skald\ClaudeTools\Screenshot.exe --title "powershell" --onlyfile <png>` mit vollem Pfad (relativ ohne `.\` schlaegt still fehl); `zz-send.ps1 -Shot` findet nur den Titel `pwsh`. Skald sucht `GAME\` relativ zum Build-Ordner (`bin\Debug\net10.0\win-x64\GAME`); fehlt der Ordner, endet das Spiel sofort mit "Keine Story-Dateien" -> Story/Blorb dorthin kopieren. `wt.exe` deutet `;` im Argument als Trenner -> verzoegerten Start ueber eine temporaere `.ps1` (`Start-Sleep 10` + `launch-*.ps1`). Fenstergroesse NUR VOR dem Spielstart aendern (das Spiel liest sie beim Start; Resize mitten im Lauf verschiebt das Layout, stuerzt aber nicht mehr ab): `Windows-MCP:App mode=resize` braucht den Fenstertitel (bei `-Command`-Start `&`), alternativ user32 `MoveWindow`. `Windows-MCP:Scroll` kann 4 min haengen -> meiden. `dotnet build` per `Start-Process -Wait` und Port-Wartezeiten in getrennte Tool-Aufrufe aufteilen (Tool-Timeout).

### Aus 0.3 (Level 9, Blorb, Glulx, Images, TADS 3, Z-Machine-Teststories, Tests, Shogun/Journey/Web-Textmodus/Magnetic)


**Level 9 (seit 2026-12-16, committet):** `src/Skald.Level9` = C#-Port von Kinders `level9.c` 5.3 (GPL-2.0-or-later, eigene `COPYING`; Quellen github.com/DavidKinder/Level9, Spezifikation v1 github.com/ajgbarnes/level9 nur Recherche, ohne Lizenz). `Level9Interpreter` (Load/Run/Gfx-Teile, Speicher = ein Byte-Array: Listenbereich vorn, Spieldatei ab FileBase) + `ILevel9Host`; `Level9Machine` = Adapter auf `IZMachineIO` (Endungen `.l9`/`.sna`, Slots `SAVE\<spiel>_<slot>.l9sav`, Terminal `PlayLevel9Async`, Web `CreateMachine`, `/saves`). Tests `Level9TestSuiteTests` = l9test.c nachgebaut (76 Spalten, `#play`), vergleicht mit `Walkthroughs/Level9/ref`; Spiele lokal `GAME\Level9\BBC\*.l9` (aus ajgbarnes `roms`; Dungeon = `Dungeo1[0x80..0x380)` + `Dungeo2`, weil der Lader 3 Seiten vor das Spiel kopiert), weitere Testsuite-Spiele als `GAME\Level9\TestSuite\<skript>.dat`. Vor `#seed` nutzt die Referenz die Uhr -> Test setzt Seed 42 (Seed 1: Wolfsrudel sofort in Adventure Quest). Lehre: Lade-Thread mit 256 MB Stack liess den Testhost in der vollen Suite abstuerzen (0xC0000005) -> 16 MB. Live geprueft: Terminal (Colossal Adventure, save/restore/quit) und Web (Snowball, Speichern-Dialog). Strichgrafik (2026-12-16): `LineCanvas` (4 Farben, Linie nur auf colour2, Flood-Fill, Palette wirkt nachtraeglich, PNG 640 px breit) -> `Level9Machine.OnPicture` beim Warten auf Eingabe, Bild vor der Prompt-Zeile (Terminal Sixel + MakeRoom, Web `picture`); getestet mit `GAME\Level9\Jewels of Darkness (Amiga)\*.l9/.pic` (aus ADF: gamedata.dat/picture.dat) und `Silicon Dreams (CPC)` (aus DSK: COMPLE6x/PIC4x), Test `LineGraphicsGames_DrawPictures` (Dump `LEVEL9_PICDIR`). Extraktoren nur im Scratchpad (`tools\adf.py`, `cpcdsk.py`, `d64.py`, `msxcas.py`). Red Moon: C64-Fassung (gecrackt/gepackt) vom Benutzer entfernt (2026-12-16); dafuer Spectrum GAME\Level9\Red Moon\redmoon.sna (V3, Strichgrafik in der Spieldatei) + edmoon.png (Titelbild) + RedMoon.tzx (Band, nicht gelesen): Text gleich der Referenz Level9.exe, Strichgrafik im Web geprueft (Level9_Dump braucht in LEVEL9_GAME einen absoluten Pfad), Worm MSX-Band: Chunks zusammengesetzt, aber nicht erkannt. Behoben: `x += f(ref x)` wertet in C# das alte x aus (C: erst f) -> findmsgequiv/V2-Meldungen falsch, V3-Eingabe brach ab bzw. hing. `SKALD_L9_DEBUG=1` haengt den Stacktrace an "access outside the game data". **Bitmaps (2026-12-16):** `Level9Bitmap.cs` = Port von `bitmap.c` (alle Formate: PC1/PC2/Amiga/ST1/ST2/Mac/C64/BBC/CPC; Dateien im Spielordner, Namen ohne Gross-/Kleinschreibung), `Level9Machine.ShowBitmap` -> PNG per `LineCanvas.Png` beim Warten auf Eingabe, unveraendert neu gezeichnetes Bild wird nicht erneut gesendet (V4 zeichnet jeden Zug). `gamedat1.dat` gilt als Spieldatei (GameLibrary + `IsLevel9File`), Spielname = Ordnername (`Level9Machine.GameName`, auch fuer Spielstaende). Getestet: Knight Orc DOS + Gnome Ranger DOS (PC1) und Time and Magik DOS (PC2, Titel 318x173) per Theorie `BitmapGame_PcDos_ShowsPictures` (Gnome Ranger zeigt wie die Referenz kein Titelbild, nach `n` bleibt dasselbe Bild); README-Screenshots `terminal-{gnomeranger,timeandmagik,redmoon}.png` (Windows Terminal 140x40, Titel `skaldshot`, auf 1000 px verkleinert per `py -3.13` ohne `-I`); frueher nur Knight Orc DOS (PC1; Test `BitmapGame_KnightOrcDos_ShowsPictures`, Dump `LEVEL9_PICDIR`/`LEVEL9_CMDS`) + synthetischer PC1-Test; live Terminal + Web ok (Titel, Raumbild mit Rahmen). Bild VOR dem Prompt: der Interpreter ruft `Flush` vor der Eingabe -> `Level9Machine.Flush` zeigt zuerst das Bild (`ShowPicture`), Zeilenende/200-Zeichen-Puffer nur `FlushText` (Web zeigte das Bild sonst nach "What now?"). **GAME-Ordner oeffnen (2026-12-16):** Terminal-Spielauswahl hat `[GAME-Ordner oeffnen]` (liest Liste neu) und `<- Zurueck`, Liste auch bei nur einem Spiel; Web: Knopf `ov-folder-btn` im Overlay -> `POST /open-game-folder` (nur Loopback, sonst 403 + Hinweis), Liste neu bei Fensterfokus; `TerminalApp.OpenFolder` jetzt internal. Live geprueft (Web-Knopf oeffnet Explorer; Terminal-Liste beginnt mit `[GAME-Ordner oeffnen]`, letzter Eintrag `<- Zurueck`). **Referenz:** `ClaudeTools\Level9\Level9.exe` (Windows-Level9 von Kinder, GPL, COPYING + Level9.chm daneben; Start mit Spieldatei als Argument, Eingabe per `WScript.Shell` AppActivate(pid)+SendKeys, Screenshot-Titel `Level9`). Knight Orc DOS dagegen verglichen (2026-12-16): Titel- und Raumbild (Rahmen + Ritter) farb- und inhaltsgleich, Text gleich; die Referenz schneidet das 320x200-Titelbild auf ihr festes Bildfeld zu (ohne Schriftzug), Skald zeigt es ganz. Mehrteilige Spiele (2026-12-16): Time and Magik laedt nach Wahl 2/3 GAMEDAT2/3.DAT, Text und Bilder gleich der Referenz (Standuhr schon beim Auswahl-Prompt, Teil 3 zeigt dort wie die Referenz ein Sumpfbild), Test `MultiPartGame_TimeAndMagik_LoadsLaterParts`. Offen: andere Bitmap-Formate ohne Dateien ungetestet, Spectrum-`.sna`/v2-v4-Spiele mangels Dateien ungetestet.

**Blorb direkt + set_true_colour (2026-12-18, nicht committet):** `.zblorb` ist Story-Endung (`GameLibrary.StoryExtensions`, `BlorbPath` = die Datei selbst als Ressourcen-Blorb, `BlorbResourceMap.ExtractStory/ReadStoryFile` liest den ZCOD-Chunk; liegt daneben ein entpacktes `.zN`, erscheint nur dieses). Lose `.zblorb` meldet `ImageExtractor` nicht mehr (nur noch in Archiven). `set_true_colour` (Ext 0x0D) dekodiert 15-Bit-RGB (`Op_SetTrueColour`; 0 = Schwarz, negativ = Standard; kein Fenster-Tracking). Inform-7-Testspiele jetzt in `GAME\Inform7` (BlueLacuna, CounterfeitMonkey-11, Superluminal_Vagrant_Twin, alle `.gblorb`).

**Glulx Phase 3 erledigt (2026-12-18, committet 1152445):** `GlkHost` (Glk 0.7.6 auf `IZMachineIO`, ohne Grafik/Sound), Tests `GlkTests` (19) + `GlulxRealGameTests`; **Glulxercise (`GAME\\Glulx\\UnitTests\\glulxercise.ulx`, von eblong.com, nur lokal) laeuft komplett: alle 62 Tests bestanden** (Test `Glulxercise_AllTestsPass`). **Phase 4 erledigt (2026-12-18, committet fbd7ade):** `GlulxMachine`-Adapter, Terminal (`PlayGlulxAsync`) + Web, Slotdialoge, `SAVE\\<spiel>_<slot>.glksav`, Titelbild aus Blorb-`Fspc` (`BlorbResourceMap.ReadCover`); Web live geprueft, Terminal nicht. **Phase 5 erledigt (2026-12-18):** `GlulxWalkthroughTests` (Superluminal, Counterfeit Monkey, Blue Lacuna, je kurze Befehlsdatei), README/CHANGELOG/GAMES.md; Gargoyle (`ClaudeTools\\Gargoyle`) stichprobenartig verglichen (Superluminal, Counterfeit Monkey: Text und Statuszeile gleich; Gargoyle hat zusaetzlich Grafikfenster/Karte + Beschreibungsdialog); **TODO (Unterschiede zu Gargoyle, Liste in `docs/Glulx-Plan.md`; erledigt 2026-12-18, nicht committet: Grafikfenster + Bilder per `GlkGraphics.cs`/`GlkImage`/`GlulxMachine.OnPicture` (Karte von Counterfeit Monkey in Terminal und Web live ok, virtuelle Zelle 10x20 px, Bild vor der Prompt-Zeile), `IFmd`-Titel/Autor unter dem Titelbild (`BlorbResourceMap.ReadMeta`); Farben (Stilhinweise TextColor/BackColor, Blue Lacuna; gelten wie in der Glk-Spec und in Gargoyle nur fuer danach geoeffnete Fenster: `GlkWindow.Hints` = Kopie beim Oeffnen, sonst malte Counterfeit Monkey weisse Textstreifen auf schwarzem Grund; Terminal-Theme bleibt Skalds eigenes, Gargoyle-Dark ist #31363b/#e7e8e9; offen: Hinweiszeile "You can find out more..." ist in Gargoyle gedaempft grau, in Skald nicht, Ursache unklar; vom Spiel geschriebene `*.glkdata` sind per `.gitignore` ausgeschlossen), Zeitgeber waehrend Zeileneingabe, weitere Textpuffer, Sound (`GlkSound.cs`) und Hyperlinks (nur Web) ebenfalls 2026-12-18 (Sound/Links nur per Unit-Test, kein lokales Spiel nutzt sie); Blue-Lacuna-Menue: Terminal-Wrap nach `EraseWindow(0)` behoben (`_column` zurueckgesetzt); Marke auf Leerzeilen = Spiellogik, in Gargoyle identisch; offen:** "more"-Blaettern pruefen (Gargoyle blaettert das Menue ebenfalls), Gitterfenster unten/seitlich, Mausereignisse, Blue Lacuna/Raum-fuer-Raum-Vergleich, volle Durchspiele, Grafik-/Sound-Fenster und Hyperlinks (Glk). Unit-Test-Spiele von eblong.com (`GAME\\Glulx\\UnitTests`, Ordner `GAME\\Glulx`, `GAME\\TADS` und `GAME\\Inform7` seit 2026-12-18 auf Benutzerwunsch per `git add -f` im Repo (frei verfuegbare moderne IF-Spiele; nicht frei und nur lokal bleiben Original-Infocom, Magnetic Scrolls und Level 9), Test `UnitTestGame_ChecksItself`: unicasetest, resstreamtest, startsavetest, externalfile, extbinaryfile, discardundotest, windowtest) pruefen sich selbst; noch nicht ausgewertet fuer die offenen TODOs: windowtest (Fenster seitlich/unten), imagetest (Bild-Umfluss), inputeventtest (Maus), siehe `docs/Glulx-Plan.md`. Test-Falle: ueberzaehlige Tasten in MockIO (`EndWhenInputEmpty`) lassen Spiele mit leeren Zeilen endlos laufen. Dump: Env `GLULX_GAME`/`GLULX_CMDS`/`GLULX_KEYS`/`GLULX_OUT`. **Glulx Phase 2 erledigt (2026-12-18, committet a301d9d):** `src/Skald.Glulx` = VM (Clean-Room nach `docs\Glulx-Spec.md`, alle Opcodes inkl. Float/Double, Strings E0/E1/E2 + Filter-IO, Heap, Undo, Quetzal-Save, `IGlkHost` fuer Glk-Aufrufe); Tests `GlulxVmTests` (30) + `GlulxRealGameTests` (BlueLacuna, CounterfeitMonkey, Superluminal laufen bis zur ersten Eingabe). (Phase 3 siehe oben.) Tests: 864 gruen.

**TODO Inform 7 / Glulx (Plan zuerst, Benutzerauftrag 2026-12-18):** Skald kann nur Z-Machine; Glulx (`.ulx`/`.gblorb`, seit ca. 2010 Inform-7-Standard) fehlt: keine VM, keine Glk-Schicht, Blorb ohne `GLUL`/`IFmd`/`Fspc`/`Loop`. Plan (Phasen: 1 Blorb/Erkennung, 2 Glulx-VM als `Skald.Glulx` Clean-Room wie `Skald.Tads`, 3 Glk auf `IZMachineIO`, 4 Adapter + Terminal/Web, 5 Abnahme mit den 3 Spielen; je Phase Pflicht-Unit-Tests) steht in `docs\Glulx-Plan.md` (vom Benutzer freigegeben 2026-12-18, Phase 1 erledigt 2026-12-18, nicht committet: `.ulx`/`.gblorb` in `StoryExtensions` (`GameLibrary.IsBlorbStory`), `BlorbResourceMap` liest GLUL (`ExtractStory`), `IFmd` (`Metadata`), `Fspc` (`Frontispiece`), `Loop` (`Loops`), `IsGlulx`; Terminal/Web melden "Glulx noch nicht unterstuetzt" (`Error.GlulxNotSupported`) statt Abbruch; `Plte` bewusst nicht gelesen (Skald rendert Truecolor). Die 3 echten gblorb haben GLUL/IFmd/Fspc/RIdx, Bilder JPEG bzw. PNG. Phase 2 offen). Spec-Kopien im Repo: `docs\specs\{Glulx-Spec,Glk-Spec,Blorb-Spec,Glulx-Inform-Tech}.md` (Quelle iftechfoundation/ifarchive-if-specs, CC BY-NC-SA, nur Referenz, nicht in Binaries/Setups). Weiter offen: Inform-7-Z8-Spiele (Bureaucrocy, Lunar Base 1) nur bis zum ersten Raum gespielt, nicht gegen WinFrotz verglichen.

**TODO Images durchsuchen und entpacken (Plan 2026-12-16, Benutzerauftrag):** generische Funktion, die unbekannte Dateien in GAME untersucht: Schritt 1 Container erkennen (Magic Bytes/Groesse, nicht Endung) und Dateien herausholen, verschachtelt (ZIP in ZIP usw.); Schritt 2 Spielformat erkennen (Level 9 per Lader-Scan, Z-Machine-Header inkl. Rohdaten auf Infocom-Disks, Magnetic `MaSc`, TADS `T3-image`, Blorb). Originale nie aendern, Ziel `GAME/_extracted/<Image>/` (Begleitdateien unter Originalnamen), Pfade saeubern (Zip-Slip), Groessen begrenzen. **Phase 1 erledigt (2026-12-16, Commit 161ce93):** `src/Skald.Terminal/ImageExtractor.cs` (`Run(gameDir)` -> Bericht je Image; Container per Magic/Groesse: ZIP, ADF 901120/1802240+`DOS`, CPC-DSK `MV - CPC`/`EXTENDED`, D64 nach Groesse, BBC-DFS nur `.ssd` (keine Magic; `.dsd` nicht); verschachtelt bis Tiefe 4, max. 64 MB je Datei/256 MB je Image; Spiel: Magnetic/T3/Z-Machine (Laenge+Pruefsumme, V3-6/8)/Level 9 per `Level9Interpreter.FindGame` (neu, gleiche Suche wie der Lader); Spiel ohne listbare Endung bekommt eine Kopie `<image>.<ext>` (einziges Spiel) bzw. `<datei>.<ext>`; `gamedat2-9.dat` zaehlen nicht als eigenes Spiel). Terminal: zweiter Eintrag der Spielauswahl `[Disk-Images und Archive entpacken]` (`TerminalApp.ExtractImages`). Tests `ImageExtractorTests` (verschachteltes ZIP, Zip-Slip, Pruefsumme; echte Images in Temp-Ordner kopiert, Level-9-Spiele werden geladen und zeigen ihren Begruessungstext): Jewels ADF (3 Spiele), Silicon Dreams DSK (3), Lords of Time SSD (V1, bisher nicht spielbar), mythall.zip (Magnetic), Red Moon D64 ohne Spiel (Image inzwischen entfernt, Testfall ueberspringt), Worm CAS "nicht unterstuetzt". **Phase 2 erledigt (2026-12-16, Commit 161ce93):** Dubletten: Z-Machine-Schluessel = Version + Release + Serial + Pruefsumme (Benutzervorgabe: andere Serial = andere Spielversion, Padding egal), sonst SHA-256; bekannt = alle Story-Dateien in GAME (auch `_extracted`) + was im selben Lauf entpackt wurde; Image nur mit bekannten Spielen -> nichts geschrieben, Bericht "schon vorhanden: <pfad>". Infocom-Rohdaten (`RawStory`, Header an 128-Byte-Schritten mit Serial aus Ziffern, Laenge + Pruefsumme): C64 = 17 Sektoren/Spur ab Spur 1, Spur 17 ausgelassen, Spur 18 ab Sektor 2 (an Infidel + LGOP per Seitenvergleich mit der Referenz-Story ermittelt); Apple II `.dsk` 140 KB = physische Reihenfolge (physischer Sektor p = DOS-Sektor dos[p]); CPC = Sektoren nach ID; Atari `.atr` = 16-Byte-Kopf weg, Seite A + Seite B (`SiblingName`: side A->B, disk 1->2), Teilungspunkt per Pruefsumme (LGOP: 144 Seiten auf A); `.st`/Mac `.dsk`/`.img` linear. GZIP-Container. Level 9: Strichgrafik `picture.dat` bzw. Datei mit "pic" und gleichem Endbuchstaben (COMPLE6A <-> PIC4A) -> `<spiel>.pic`; Name `gamedata`/`story` -> Ordnername. Web: Knopf `ov-extract-btn` -> `POST /extract-images` (nur Loopback, Bericht als Text in `#ov-report`, danach Spieleliste neu); Bericht-Zeilen gemeinsam per `ImageExtractor.ReportLines`. Probelauf auf KOPIE von GAME (188 MB, 8,5 s): 6 neue Spiele (Infidel r22, Witness r22, Deadline r27, AMFV r79 von der Amiga-Sammeldisk, LGOP Apple r50/860711, Lords of Time BBC), alle Magnetic/Level-9-Archive als vorhanden erkannt; LGOP Apple + AMFV im Web gespielt. Kein Fund (korrekt): gecrackte Apple-LGOP `[cr Coast to Coast]`, Lords of Time `[B.TIME]`-Varianten, Red Moon, Magnetic `*_hq`/`_alt`-ZIPs (nur Grafik), Atari-ZIPs mit nur einer Seite. Im echten GAME NICHT ausgefuehrt. Ordner `__MACOSX` und Ordner mit `.` am Anfang werden immer ignoriert (Benutzervorgabe 2026-12-16; `GameLibrary.InIgnoredFolder`, gilt fuer Spieleliste, Image-Suche und ZIP-Eintraege; vorher stand `TADS/Prince Quisborne/__MACOSX/PQ/._PrinceQuisborne` als Spiel in der Liste). **Phase 3 erledigt (2026-12-16, committet):** Einstellung `autoExtractImages` (config.json, Standard aus; Terminal-Einstellungen vorletzter Eintrag "Images autom. entpacken"); `ImageExtractor.Run(gameDir, onlyNew: true)` beim Oeffnen der Terminal-Spielauswahl (Bericht nur wenn etwas neu war, dann Taste) und bei `GET /games` im Web (ohne Bericht). Merker `_extracted/.done` = je gelesenem Image (auch ohne Spiel, auch zweite Seiten) Zeile `pfad<TAB>groesse<TAB>aenderungszeit` statt Hash (Hash wuerde bei jedem Start alle Images lesen); manueller Lauf liest immer alles und schreibt den Merker ebenfalls; nichts Neues -> nur Verzeichnis-Scan + 16 Byte je Nicht-Story-Datei, die Spiele werden dann nicht gelesen. Automatik entpackt dieselben Faelle wie der manuelle Lauf (jeder Fund ist per Pruefsumme bzw. Lader-Scan bestaetigt, Dubletten werden uebersprungen); im Automatikmodus kein Bericht fuer nicht unterstuetzte Formate. `lock` gegen gleichzeitige Laeufe (Web-Anfragen). Test `Automatic_OnlyNewOrChangedImages_NoReportForUnsupported`. Wartehinweis: Terminal Spectre-Spinner (`TerminalApp.RunExtractor`, manuell + automatisch), Web Overlay-Spinner + Text `Extract.Busy` (Knopf sofort, Spieleliste erst nach 300 ms, damit es nicht flackert; Knopf waehrenddessen gesperrt; Web live geprueft). Blorb (2026-12-16): `FORM`+`IFRS` mit `ZCOD`-Chunk -> `<stem>.z<v>` + Blorb als `<stem>.blb` daneben (lose `.zblorb` in GAME und in Archiven; Inhalt nie erneut entpackt); Blorb ohne Story (Arthur.blb usw., V6-Begleitdateien) bleibt unveraendert und erscheint nicht im Bericht; GLUL (Glulx) uebersprungen. Test `Blorb_StoryUnpackedWithBlbNextToIt_ResourceBlorbLeftAlone`; echte Spiele in GAME (lose): `Bureaucrocy.zblorb` (Z8 r4), `Eden.zblorb` (Z5 r1), `Lunar Base 1.zblorb` (Z8 r1) auf Kopie entpackt; WinFrotz zeigt mit der `.blb` daneben den Cover-Dialog. Dabei behoben: `pull` lief fuer V8 in der V6-Form (mit Speicher-Byte, Bedingung `Version >= 6` statt `== 6`) -> Inform-7-.z8-Spiele brachen mit "Unknown opcode"/"Local variable out of range" ab (Test `Op_Pull_V8_IsTheV5Form_NoStoreByte`); danach alle drei bis zum ersten Raum gespielt (headless per `Opening_Dump`, Eden im Web). Baender (CAS/TAP) weiter nur bei Bedarf. Grenzen: Kopierschutz/Packer, Magnetic-Originaldisks (verschluesselt) nicht generisch loesbar. Vorlagen: Skripte `adf.py`, `cpcdsk.py`, `d64.py`, `msxcas.py` (alter Scratchpad, werden nach C# portiert).

**TADS 3 (seit 2026-12-11, NICHT committet):** `src/Skald.Tads` = eigene T3-VM in C# (MIT, Clean-Room: TADS-Referenzquelltext (frobtads) und Header nur als Recherche lesen, nie Code kopieren; TADS 2 ausgeschlossen). Dateien: `T3Image.cs` (Image-Loader), `T3Vm.cs` (Kern, Opcodes, Loader, `New`, Operator-Overloading per Symbol `operator x`), `T3Vm.Builtins.cs` (Funktionssets t3vm/tads-gen/tads-io, Named Args, `t3GetStackTrace`), `T3Vm.Methods.cs` (String/List/Vector/TadsObject/...), `T3Vm.Files.cs` (File-Klasse, nur in `FileDir`=SAVE), `T3Vm.Regex.cs` (TADS-Regex -> .NET, Shortcut: leftmost-first statt longest match), `T3Vm.Parser.cs` (GrammarProd.parseTokens, Dictionary2, StringComparator), `T3Vm.State.cs` (Undo = Objekt-Snapshots je savepoint, max 30; restartGame = Startzustand; saveGame/restoreGame = EIGENES Format `SAVE\<spiel>_<slot>.t3sav`, nicht kompatibel zur Referenz; transiente Objekte bleiben unberuehrt), `TadsMachine.cs` (Adapter auf `IZMachineIO` wie MagneticMachine: HTML-Teilmenge -> Text/Stile, Statuszeile, Slot-Dialoge `OnSavePrompt/OnRestorePrompt` in Terminal und Web). `.t3` in `GameLibrary.StoryExtensions`, `/saves` listet `.t3sav`. Testspiele lokal: `GAME\TADS\Get-Corn.t3`, `GAME\TADS\According to Cain\cain.t3` (beide spielbar bis quit), `space.t3` (braucht Banner), `GAME\TADS\Return to Ditch Day\ditch3.t3` (seit 2026-12-14; brauchte Spezialdatei `LibraryDefaultsFile`=1 -> `SAVE\tads-settings.txt`, `WebUIPrefsFile`=2 -> `tads-webui-prefs.txt`, und `propInherited`; headless look/i/undo/quit ok, Quelltext liegt im Spielordner). Tests in `T3ImageTests` (synthetische Images per Builder + echte Spiele, `TadsMachine_*` mit 60-s-Timeout, weil MockIO nach den Zeilen endlos "" liefert). Referenz/Header zum Nachlesen liegen nur im Session-Scratchpad (`t3ref/`, `t3hdr/`), bei Bedarf neu von github.com/realnc/frobtads laden. **Erledigt 2026-12-14 (Tests `TadsGen_*`, `BigNumber_Methods`, `GrammarProd_AddDeleteClearAlts`):** GrammarProd getGrammarInfo/addAlt/deleteAlt/clearAlts (addAlt-Score = Tokenzahl, Abkuerzung), BigNumber-Methoden (`T3Vm.Numbers.cs`, Basis `decimal`, Trig/Log ueber double ~15 Stellen; formatString: Fuellzeichen vor dem Vorzeichen wie Referenz, Fuellstring nur 1. Zeichen, Kommas im Fuellbereich nicht mitgezaehlt), makeString/toNumber/toInteger(radix)/sprintf. **Erledigt 2026-12-14 (2):** t3GetGlobalSymbols (GSYM/MACR, nur Debug-Builds, sonst nil; Tabelle je Aufruf neu), inputDialog (Textmodus: Prompt "(Yes/No)", Antwort per Label, &-Kuerzel, Nummer oder Enter = Default), Ressourcen: `T3Image.Resources` = Name -> Bytes, externe Buendel `<spiel>.3r0-.3r9`, Rueckfall auf Dateien im Spielordner (`T3Vm.ResourceDir`, nie ausserhalb), `File.openTextResource/openRawResource` (nur lesend; Schreiben -> FileModeException). **Erledigt 2026-12-14 (3):** ByteArray (`T3Vm.Bytes.cs`: new aus Laenge/ByteArray/String+Zeichensatz, [] und []=, length/subarray/copyFrom/fillValue/mapToString/readInt/writeInt, Undo+Spielstand) und File.readBytes/writeBytes (nur Raw-Modus; Quelle ByteArray oder offene Datei). **Erledigt 2026-12-14 (4):** packBytes/unpackBytes (`T3Vm.Pack.cs`: ByteArray-Methode + statisch `ByteArray.packBytes`, File nur Raw-Modus; alle Typcodes, Gruppen ( ) [ ] [ ]!, Praefixzaehler, Listen-Argumente, x/X/@, Literale; Test `PackBytes_UnpackBytes_ByteArrayAndFile`). **Erledigt 2026-12-14 (5):** CharacterSet (`T3CharsetObj`, Namen latin1/us-ascii/utf-8/utf-16le/-be + .NET-Codepages, unbekannt -> `CharacterSet.UnknownCharSetException`; isMappable = exakt wie isRoundTripMappable) und String.mapToByteArray; VM-Fehler als fangbare `RuntimeError` (Fehlernummer per `ErrNo(meldung)` nach vmerrnum.h, `exceptionMessage` gesetzt; "not supported"/interne Fehler und Spiele ohne exportierte RuntimeError bleiben fatal); Banner (`T3Vm.Banners.cs`: Baum + Layout wie Textmodus-Referenz, Text-Banner mit HTML-Teilmenge body/font/b/i/br/`<tab align=right>`, Textgitter mit GoTo/Farben; `TadsMachine.RenderBanners` zeichnet alles oberhalb des Hauptfensters zeilenweise ins obere Fenster, VM sieht eine Zeile weniger als der Bildschirm; links/rechts neben bzw. unter dem Hauptfenster unsichtbar, keine Rahmen), `inputEvent` mit Timeout als Tasten ([up]/[down]/[left]/[right], "" = Timeout), `timeDelay`. adv3 nutzt damit die Banner-Statuszeile (Raum + Exits, invers). Live im Terminal: Cain (Statuszeile nach Scrollen ok), `space.t3` spielbar in Farbe. Tests `Banners_StatusLineGridAndLayout`, `Vm_SpaceShooter_DrawsInBanners` (Dump per Env `TADS_KEYS`, `TADS_OUT`), `Vm_RuntimeError_DivisionByZeroIsCatchable`, `CharacterSet_MethodsAndUseInByteArrayAndString`. Lehre: Claude-Code-Umgebung setzt `NO_COLOR=1` -> Testfenster ohne Farben (`supportsColor=False` im IO-Trace), im Startskript `Remove-Item Env:NO_COLOR`. Banner-Ausgabe beschleunigt: `IZMachineIO.DrawUpperRows` (Standard = SetCursor/Print je Lauf, Terminal = ein `Console.Write` je Frame mit ANSI-Positionierung + 24-Bit-SGR); Terminal blendet den Cursor bei `ReadCharAsync` aus, bei `ReadLineAsync`/Spielende wieder ein (gilt auch fuer Z-Machine read_char). **Erledigt 2026-12-14 (6):** Interpreter meldet HTML-Klasse (SysInfo 34 = 3, Bilder/Sound/Links = 1) -> adv3 schickt HTML (Cain fragt dann Musik/Grafik y/n). Banner links/rechts/unten: `IZMachineIO.SetTextMargins` (Terminal: Rand + Scrollbereich, Web: Panels `#bleft/#bright/#bbottom` per `banner-panels`), AUTO_VSCROLL; Rahmen/Scrollbalken wie die Textmodus-Referenz nicht gezeichnet. Banner-`<img>` fuellt das Banner (`BannerFrame.Pictures` -> `IZMachineIO.DrawCellPicture`; Terminal Sixel 10x20 px/Zelle, Web Bild im Panel, nur 1x je Name gesendet) = Cains `leftGutter`. Hauptfenster-HTML: `<a href>` (`PrintLink`, Web klickbar), `<font color/bgcolor>`, `<img>` (`TadsMachine.OnPicture`, Terminal Sixel, Web `picture`), `<sound>` je Layer (`OnSound`/`TadsSound`; Terminal `LayeredSoundPlayer` mit Ogg per NVorbis, Web HTML5 je Layer; keine Fades/MIDI/Queue), Tabellen (Layout-Tabellen mit br/img/p im Fliesstext, Datentabellen als Spalten). Neue Pakete StbImageSharp + NVorbis (THIRD-PARTY-NOTICES). Live: Cain Terminal+Web (Intro-Bilder, Epigraph-Tabelle, Gutter, Link ABOUT), Space Shooter Web. C#-Falle: `"\x1b7"` = U+01B7, `\u001b` nehmen. Tests `HtmlText_LinksColoursAndTables`, `Banners_SideBannerLayoutAndAutoVScroll`, `Media_OggToWavAndJpegDecode`, `TadsMachine_Cain_SendsPicturesAndMusic`.
**Erledigt 2026-12-14 (7):** Bilder in Bannern oberhalb des Hauptfensters (`TadsMachine.RenderBanners` gibt sie bei jedem Zeichnen per `DrawCellPicture` weiter und laesst ihre Zellen aus; Terminal Sixel, Web `UpperWindowMessage.Pictures` = Bild ueber den Zellen von `#upper`; Tests `TadsMachine_TopBannerPicture_DrawnAndRowsLeftOut`, `WebBannerTests`; kein vorhandenes Spiel nutzt das, daher nicht live geprueft).
**Erledigt 2026-12-14 (8):** Sound-Fades: `<sound fadein/fadeout="[crossfade,]s">` -> `TadsSound.FadeIn/FadeOut`, Huellkurve `Skald.Sound.FadeEnvelope` (Einblenden, Ausblenden vor Ende der letzten Wiederholung, Ausblenden bei Stopp); Terminal nur Windows/NAudio (`Fader`-SampleProvider), Web per 50-ms-Timer auf `audio.volume`; ersetzter/abgebrochener Sound blendet mit eigener (bzw. cancel-)Fadeout-Zeit aus, waehrend der neue startet (wie crossfade). Cain nutzt es (EasternMorning.ogg). `sequence=` (Warteschlange je Ebene) weiter nicht umgesetzt. Tests `FadeEnvelope_FadesInBeforeEndAndOnStop`, Cain-Test prueft 0,5/2,5 s.
Fades in Cain live im Terminal vom Benutzer angehoert: ok (2026-12-14).
**Erledigt 2026-12-14 (9):** Sound-Warteschlange je Ebene wie HTML TADS (tads.org/t3doc/doc/htmltads/sound.htm): `Skald.Tads/TadsSoundQueue.cs` reiht Sounds je Ebene ein, `interrupt`/`cancel` brechen ab (Fadeout des NEUEN Tags, nicht des alten), `sequence=cycle` haengt den fertigen Sound wieder an (Cain-Musik endlos), `random` = Pool fuer Wiederholung, `replace` (Standard) entfernt beim Start aeltere Eintraege; `crossfade` startet den naechsten frueher. Ende per Laenge (`TadsMachine.SoundLength` = `LayeredSoundPlayer.Length`, Ogg/WAV/MP3) und 100-ms-Takt in `Step`; Hosts bekommen nur Play/Stop (Stop-FadeOut exakt, 0 = sofort). Unbekannte Laenge (MIDI) -> naechster Sound ersetzt sofort. Tests `TadsSoundQueueTests` (Fake-Uhr). Nicht umgesetzt: RANDOM=Prozent, Rest-REPEAT-Zaehler, Ende vom Host gemeldet (Dekodierzeit verschiebt leicht).
**Nur bei Bedarf (kein lokales Spiel nutzt es, Stand 2026-12-14):** `<body>`-Farben im Hauptfenster; Stile/Links in Datentabellen (Layout-Tabellen behalten sie); MIDI (keine .mid-Ressourcen in den 4 Spielen; Browser spielen MIDI nicht selbst).
**Erledigt 2026-12-14 (10):** Web-Neustart-Knopf bei TADS: `Step` laeuft das ganze Spiel, `Restart()` kam nie zum Zug -> Knopf tippt den spielinternen Befehl `restart` (wie Speichern/Laden `save`/`restore`; `WebSocketHandler._restartInGame`), Test `Web_Tads_RestartButtonUsesTheGamesRestart` (Ditch Day). `CaptureSnapshot/RestoreSnapshot` ruft kein Host von aussen auf (Magnetic lehnt sie ebenso ab) -> kein Handlungsbedarf. Eingabe-Timeouts: keines der 4 Spiele uebergibt `inputLineTimeout` ein Zeitlimit (2026-12-14 gemessen) -> nur bei Bedarf.
**Erledigt 2026-12-14 (11):** Woerterbuch-Suche mit StringComparator ueber Index nach erstem Zeichen (`T3DictObj.Candidates`, Faltung wie der Comparator, Woerter mit zugeordnetem Anfangszeichen immer geprueft; neu aufgebaut bei neuen Woertern/anderem Comparator); spieleigene Comparator-Objekte weiter voll durchsucht. Test `Dictionary_IndexFindsTheSameAsAFullScan`. Gemessen: Ditch Day 30 Befehle ~1 s vorher wie nachher (war kein Engpass). Stack-Trace: alle 4 Spiele sind Release-Builds ohne Debug-Bloecke (nur CPDF/CPPG/ENTP/FNSD/MCLD/MRES/OBJS/SYMD) -> auch die Referenz hat dann weder Quellort noch Locals; Skald liefert nil -> nur fuer Debug-Builds relevant, nur bei Bedarf.
Warteschlange live im Terminal vom Benutzer angehoert (2026-12-14): Cain-Anfangsmusik laeuft per `cycle` endlos, Kapitel II (nach Brueckensturz) blendet sie per `cancel fadeout=crossfade,4` aus und die Trommeln (`sequence=random repeat=loop`) ein: ok. Weg dorthin: y, y, 3 Tasten, dann `e`/`take all` x4 (Crossing), `e`, Taste. Diagnose: `TADS_RAW_LOG=<datei>` beim Test `Vm_RealGame_RunsUntilUnsupported` schreibt die Roh-HTML-Ausgabe mit Eingabemarken `[> befehl]`; Komplettloesung Cain liegt als PDF im Spielordner. CHANGELOG (1.4.0), README (Abschnitt TADS 3) und `docs/GAMES.md` beschreiben den TADS-Stand.
**Cain gegen QTads verglichen (2026-12-14, `ClaudeTools\QTads\QTads.exe`, Eingabe per `WScript.Shell` AppActivate+SendKeys, Titel `According to Cain`):** Titel, Epigraph, Provost, East of Eden, A tree, Brueckensturz, Kapitel II stimmen in Bildern und Absaetzen ueberein. Behoben: (1) `clearScreen` war ein No-op -> Epigraph-Seite blieb stehen und der danach erscheinende Rand-Banner uebermalte ihre ersten Spalten; jetzt `T3Vm.OnClearScreen` -> `io.EraseWindow(0)`. (2) Banner-Bilder auf die Bannerhoehe eingepasst und in der Breite abgeschnitten (`ImageDecoder.Fit` + `Crop`, Web `object-fit:cover`); Originalgroesse schnitt im niedrigen Terminal die untere Haelfte von Cains Rand-Krähe ab. Titelbild `<story>.png` im Terminal auf Fenstergroesse verkleinert (Cain 960x960); Bilder im Spieltext im Web hoechstens halbe Fensterhoehe (`max-height:50vh`, wie Terminal), damit Text darunter auf die Seite passt (Ditch-Day-Cover). (3) Sixel-Palette fuer Fotos: nur die 256 haeufigsten Farben machten Cains Kapitelbilder dunkel/flau -> Farben ab 0,5 % der Pixel exakt, Rest per Median-Cut (`SixelEncoder.MedianCut`). (4) `\n` am Zeilenanfang wirkt nicht (Referenz: `<BR HEIGHT=0>`, Folgen von Zeilenenden zusammengefasst) -> keine Leerzeile mehr nach Raumueberschrift. (5) `<center>` um `<img>` zentriert (OnPicture 3. Parameter; Terminal Cursor-Einzug, Web Klasse `center`; Web zeigt TADS-Bilder in Originalgroesse, Klasse `natural`). Bewusst nicht uebernommen: QTads setzt zwei Leerzeichen nach Satzende (Renderer, nicht VM), schmale Textspalte und Proportionalschrift von QTads, Links im Terminal nicht hervorgehoben, `<h1>` nur fett. Testhost-Absturz 0xC0000005 in `WinHttpGetProxyForUrl` (WebEndpointTests) -> `UseProxy = false`.
**Erledigt 2026-12-15 (TADS):** Koustrea's Contentment (`GAME\TADS\Koustrea's Contenment\`) und The Elysium Enigma (30/30) headless bis zum Sieg gespielt (Befehlslisten nur im Scratchpad, Loesung liegt im Spielordner). Behoben: parseTokens nach Referenz-Algorithmus (LIFO-Stapel, Badness-Warteschlange, Lesarten-Reihenfolge = Referenz; zusammen mit Referenz-Quicksort in `sort` entscheidet das Gleichstaende in adv3 `sortByRanking`), `String.specialsToText` (#14), Regex mit unbalancierten Klammern (offene Gruppen am Ende schliessen, ueberzaehlige `)` ignorieren), Mark-and-Sweep-GC bei jeder Eingabe (`T3Vm.Gc.cs`, Woerterbuch/Weak-Tabellen zaehlen als stark), `SKALD_RANDOM_SEED` gilt auch nach `randomize()` (`T3Vm.FixedSeed`). Diagnose: Test `TadsMachine_Dump` (Env `TADS_GAME` relativ zu `GAME\TADS`, `TADS_CMDS` Datei, `TADS_KEYS`, `TADS_OUT`, `TADS_TIMEOUT`), `TADS_ERROR_LOG`, `TADS_STEP_LIMIT`, `TADS_WATCHDOG`. **ElysiumWebUI.t3 laeuft NICHT:** braucht Funktionsset tads-net (HTTP-Server + Browser-UI), nicht umgesetzt.
**Erledigt 2026-12-15 (TADS WebUI):** Funktionsset `tads-net` + Klassen HTTPServer/HTTPRequest (`T3Vm.Net.cs`, eigener kleiner HTTP/1.1-Server per TcpListener, je Verbindung eine Anfrage, danach `Connection: close`; getNetEvent in 500-ms-Scheiben, `IZMachineIO.InputEnded` -> NetEvUIClose = Spiel endet; Server-Ports bei Programmende per `StopNet()` frei), `rand(Vorlage)` (Sitzungsschluessel; ohne `SKALD_RANDOM_SEED` aus dem OS-Zufall, weil Web-Modus im LAN lauscht), `String.specialsToHtml` + Zustandsobjekt (flags_/tag_) fuer beide specialsTo-Methoden. Terminal: `TerminalIO.OpenWebUi` zeigt die Adresse und oeffnet den Standardbrowser (nicht mit Automation-Port), Spiel lauscht nur auf Loopback. Web (`--web`): Nachricht `webui` -> Client oeffnet das Spiel in eigenem Tab (iframe geht nicht: WebUI-Skripte greifen auf `window.parent` zu, anderer Port = anderer Ursprung) und zeigt den Link; Spiel lauscht wie der Webserver (`SKALD_WEB_BIND`, sonst alle Schnittstellen); Schliessen der Skald-Seite beendet das Spiel. Speichern/Laden: `inputFile` zeigt den Skald-Slotdialog im Terminal (wie die lokale Referenz einen lokalen Dateidialog), im Web-Modus den Slotdialog auf der Skald-Seite (live geprueft: save, out, restore -> wieder im Shuttle). Nach `quit` wartet die adv3-Bibliothek selbst bis 5 min auf das Abmelden des Browsers (wie Referenz). Live geprueft: ElysiumWebUI im Terminal (Browser per Playwright: Start, look, enter xyzzy, inventory, save, quit) und im Web-Modus (eigener Tab, look/x pilot, Port nach Schliessen frei). Test `TadsMachine_ElysiumWebUI_ServesItsPagesOverHttp` (Startseite text/html, CSS-Ressource, UI-Schliessen beendet das Spiel, Port frei), `String_SpecialsToHtml`, `String_SpecialsTo_StateCarriesAcrossCalls`. Nicht umgesetzt (kein Spiel braucht es): sendNetRequest (wirft NetSafetyException), Storage-Server, FileUpload-Objekte (Uploads als Strings), NetReplyDoneEvent, Mehrspieler ueber LAN nur ungetestet.
**Erledigt 2026-12-15 (TADS, weitere Spiele):** heruntergeladen nach `GAME\TADS\` (nur lokal): Gun Mute (adv3, Loesung plover.net `gunmu08.html` -> 20/20 gewonnen; der Trank braucht ein zweites `drink liquid`), Under the Cognomen of Edgar Allan Poe (adv3Lite, 24 MB mit Musik, `Walkthrough.md` im Ordner -> Ende erreicht), The Devil in the Details (adv3Lite), Blighted Isle (adv3), Prince Quisborne (adv3; brauchte `String.splice`) je Schnelltest ohne Fehler. Bibliothek erkennen: Konstantenpool per `T3Image.Load` nach "adv3Lite" durchsuchen (die .t3-Datei ist XOR-maskiert, Textsuche im Rohfile findet nichts); adv3Lite-Spiele unter den Testspielen: Get-Corn, Cain, Poe, Devil. Neu: String-Methoden splice/urlEncode/urlDecode/sha256/digestMD5/findAll (Test `String_SpliceUrlHashAndFindAll`; findAll uebergibt dem Callback nur Treffer+Index, keine Gruppen). Gegen QTads geprueft, KEIN Fehler: Poe `show crutch to dennings` ohne Dennings -> "You see no to dennings here." (identisch). Bewusst so: `inputFile` fuer andere Dateitypen als Spielstaende wird abgebrochen (PQ "walkthrough > Save as a file" kehrt still zurueck). Headless-Falle: Einzeltasten-Abfragen (y/n, "Press any key") nehmen Zeichen aus `TADS_KEYS` in Reihenfolge; bei Poe `TADS_KEYS` = `nn` + viele `y`.
**TADS 3 nicht mehr "experimental"** (Benutzerentscheidung 2026-12-15; README, CHANGELOG, `docs/GAMES.md` angepasst). README hat unter "Supported game formats" jetzt die Unterabschnitte Z-Machine / Magnetic Scrolls / TADS 3 und ein Inhaltsverzeichnis "Contents" (Anker nach GitHub-Regel: klein, Leerzeichen -> `-`, Klammern/Kommas weg).
**Offen TADS (TODO):** (1) erledigt 2026-12-16: `TadsWalkthroughTests` (Seed 1, Collection der Walkthroughs) spielt `Walkthroughs/{Elysium,Contentment,GunMute,Poe}_Commands.txt` bis zum Ende (Elysium 30/30, Gun Mute 20/20, Contentment "Marble Road", Poe Schluss); ohne GAME uebersprungen. Dauer zusammen ca. 90 s (Elysium allein ~50 s, ~115 ms je Befehl) -> ganze Suite mit GAME ca. 1:40 min. Contentment-Lehren: Topf unter dem Tropfstein braucht ~260 `z`; Luftfisch per Dial-a-Down vertreiben (Dart-Wurf zufaellig), danach Dial-a-Down ablegen (sonst "carrying too much" an der Stange; Keller ueber den Garten betreten, nicht vom Tempel); gelbes Signal erst ~40 Zuege nach Ausrichten der Kuppel; `w` aus dem unfertigen Raum druckt "You pull yourself up the north wall" = Spielfehler (QTads identisch). Elysium: Befehle NICHT kleinschreiben (Konsolen-Passwoerter). Synthetischer Parser-Test `GrammarProd_ParseTokens_ReadingOrderLikeTheReference` (ohne GAME). (2) Ton unter Linux/macOS ungetestet (dort ohne Fades); Cain nach Kapitel II nicht weiter gegen QTads verglichen (zaehlt nicht fuer die Einstufung "experimentell", Benutzerentscheidung 2026-12-15). (3) VM-Abkuerzungen und HTML-Luecken (Regex leftmost-first statt longest, BigNumber 28 Stellen/Trig ~15, rand-Vorlagen ohne Bereiche, setMethod nur Funktionen/Strings, keine Banner-Rahmen/Scrollbalken, `<body>`-Farben, Stile in Datentabellen, MIDI, Eingabe-Zeitlimits) bleiben TODO, zaehlen aber nicht fuer "experimentell". (4) Optional/spaeter: Stack-Trace mit Quellort fuer Debug-Builds von Spielen. (5) erledigt 2026-12-15: Text vor dem ersten Seiten-Banner lag unter dem Banner (Prince Quisborne) -> `TadsMachine.HtmlText` protokolliert die Hauptfenster-Ausgabe (Text, Zeilenenden, Stil, Farbe, Bilder, Eingabe-Echo; ca. 2 Bildschirmhoehen, geleert bei clearScreen); aendert sich der Rand und meldet der Host `IZMachineIO.MarginsKeepWrittenText` (nur Terminal), wird Fenster 0 geloescht und neu ausgegeben (umbricht im neuen Rand, wie HTML-TADS). Nebeneffekt: nach Menues (Banner weg/wieder da) steht der Text wieder da. Test `HtmlText_ReplayWritesTheMainWindowAgainAfterErasing`; live PQ + Cain geprueft. Gestrichen (Benutzerentscheidung 2026-12-15): Spielstand-Kompatibilitaet zu anderen Interpretern (kein gemeinsamer TADS-Standard); WebUI-Storage-Server und Datei-Uploads (IFDB-Dienst bzw. nur fuer Browser-Betrieb ohne lokales Dateisystem, nicht Kern des TADS-Standards). sendNetRequest ist Standard, haengt aber von der Netz-Sicherheitsstufe ab (Standard der Referenz: nur lokal); Skald verhaelt sich wie Stufe 2 (kein Netz) -> nur bei Bedarf. Mehrspieler im LAN ueber WebUI: ungetestet.

**Z-Machine-Teststories (2026-12-18, `GAME\\Z-Machine`: abent, curses, czech, etude, praxix; Test-Suche `FindStory`/`StarcrossWalkthroughTests.Find` schaut in `GAME` und `GAME\\Z-Machine`):** `Curses_FullSolution_WinsWith554Points` spielt `Walkthroughs/Curses_Commands.txt` (aus `curses__R16_walkthrough.txt`, Seed 1, Punktestand nach jedem Abschnitt wie im Walkthrough, Ende "You have won", 1114 Zuege; Statuenraetsel und Schrittzahl auf dem Croquetrasen sind je Spiel zufaellig und fuer Seed 1 fest eingetragen; `@if`/`@until`-Zeilen fuer "If you're in..." und "z until..."), `Etude_ArithmeticUndoAccentsAndHeader` (TerpEtude: Arithmetik, Mehrfach-Undo, Akzentzeichen, Header-Flags; Farbe/Zeitlimit/Stile nicht automatisierbar), `Abent_Opening_GrateBirdAndGold` (deutsche Befehle bis Gitter/Vogel/Gold; vollstaendige 350 Punkte aus `colossal-cave-adventure-350-walkthrough.md` noch nicht uebersetzt: Wege nur skizziert, Zwerge/Pirat zufaellig). Abent-Befehle: `o`, `nimm alles`, `schliesse gitter mit schluessel auf`, `oeffne gitter`, `schalte lampe an`, `lass vogel fallen`, `punkte`; `hilfe` wartet auf eine Taste.
**Tests: 725/725 gruen** (Stand 2026-12-15, inkl. TADS WebUI und weiterer String-Methoden; tads-net ohne GAME per `Net_HttpServer_RequestMethodsRepliesAndEvents` (synthetische VM, echter HTTP-Server) ~93 % abgedeckt; createInstanceOf/getMethod/setMethod seit 2026-12-12, setMethod nur Funktionszeiger und konstante Strings). Aeltere Notiz: **Tests: 609/609 gruen.** (2026-12-10 Coverage-Runde 2: `WebGraphicOpsTests` (Canvas-Ops: Fill/Scroll/Bilder/Scaler/Palette, WebGraphicIO 70->93 %), `TerminalTextIOTests` (echte TerminalIO: Playback/Aufnahme/Transkript/Tastenzuordnung, 24->37 %). Dabei behoben: Transkript enthielt Text des oberen Fensters (V4/V5-Statuszeile; Frotz transkribiert nur Fenster 0, `wp[0].attribute = 15`) -> TerminalIO und WebGraphicIO schreiben nur Fenster 0 ins Transkript, Web-Textmodus war schon richtig.) (2026-12-10 Coverage-Runde: `dotnet test --collect "Code Coverage;Format=cobertura"`, Luecken in ExecutionLoop/PngDecoder/GraphicMachine/ClassicMachine per Test geschlossen; dabei behoben: `encode_text` schrieb fuer V4+ nur 2 statt 3 Woerter (6 statt 9 Z-Zeichen). TerminalGraphicIO/AutomationSocket bleiben ungetestet (Konsole/Win32), dafuer Live-Abgleich.) (2026-12-10: `sound.volume` 0-255 wirkt jetzt als Gesamtlautstaerke: `SoundPlayerFactory.Create(res, master)` -> `SoundVolume.Of(spiel, master)` fuer NAudio/afplay, im Web per `WebSocketHandlerOptions.SoundVolume` -> HTML5 `audio.volume` (0.0-1.0); Systempiepton und aplay unveraendert; Standard 255, aeltere config.json haben 80 (ca. -17 dB).) (2026-12-10 Terminal-Menues: Einstellungen stuerzten bei Lautstaerke/Undo ab ("[0-255]" im Prompt = Spectre-Markup) -> alle lokalisierten Texte, Datei- und Slotnamen in Prompts/Auswahllisten per `Markup.Escape`/`UseConverter(Markup.Escape)`. `TerminalMenuTests` bedienen die Menues per `Spectre.Console.Testing` TestConsole (Collection ohne Parallelitaet, `AnsiConsole.Console` global); Tastenwartezeiten in Menues daher ueber `TerminalApp.MenuKey()` (Spectre-Input) statt `Console.ReadKey`. GAME-Ordner oeffnen per Test (`TerminalApp.StartProcess` ersetzt, Pfad mit Leerzeichen gequotet, Taste O/0; Explorer-Fenster vom Benutzer am 2026-12-10 live geprueft), ASCII-Logo-Rueckfall per Test; Sixel-Logo und Titelbild (`--story ...pawn.mag`) am 2026-12-10 live im Windows Terminal geprueft (Unit-Test unmoeglich: Testhost-Ausgabe ist immer umgeleitet). Testhost-Absturz unter Coverage (frueher 2 von 4 Laeufen) war am 2026-12-10 nicht mehr reproduzierbar: 17 Coverage-Laeufe gruen, auch auf dem alten Stand 7341512 -> vermutlich Umgebung (z.B. parallel laufende Skald-Instanz). Absicherung seitdem: `src/Skald.Tests/test.runsettings` (per `RunSettingsFilePath` automatisch aktiv: Lauf max. 20 min, seit 2026-12-15 ohne Blame-Collector, weil der bei jedem gruenen Lauf warnt; haengenden/abstuerzenden Test finden: `dotnet test -blame-hang-timeout 5m -blame-hang-dump-type none`; sauberer Lauf = keine Warnung, keine Fremdausgabe: Tests, die Console/AnsiConsole oder stderr beruehren, leiten beides um und pruefen erwartete Meldungen per Assert), `SKALD_WEB_TIMEOUT=<s>` beendet `--web` von selbst (WebEndpointTests setzt 180 s, keine Server-Leichen mehr), `SKALD_WEB_BIND=127.0.0.1` lauscht nur auf Loopback (WebEndpointTests: keine Windows-Firewall-Abfrage nach neuen Builds; Standard weiter 0.0.0.0/LAN), Timeouts fuer HttpClient/Test/`node --check`.) (2026-12-10: Testluecken geschlossen: `WebSocketHandlerTests` = Web-Protokoll ueber echtes WebSocket (Loopback-TCP, `WebSocket.CreateFromStream`) inkl. Save/Restore-Dialog, Restart, Verbindungsabbruch; `WebEndpointTests` startet die Skald.Terminal-Build-Ausgabe mit `--web` und prueft alle Endpunkte; `ConfigThemePictureTests`; `OpeningWalkthroughTests` mit `Walkthroughs/{Zork1,Lurking,BeyondZork,Jigsaw}_Commands.txt`, Dump per `OPENING_GAME`/`OPENING_CMDS`/`OPENING_OUT`. Dabei gefunden+behoben: geschlossener Browser-Tab liess den Spiel-Thread ewig auf Eingabe warten -> `WebSocketIO.EndInput()`. Coverage messen: `dotnet test --collect "Code Coverage;Format=cobertura"` (Collector steckt in Microsoft.NET.Test.Sdk).) (inkl. `LocalizationTests` en/de-Schluesselgleichheit, `WebClientScriptTests` = `node --check` auf das Client-Skript) `config.json` `"theme"` bleibt DAUERHAFT `"default"`. Letzter Push: siehe `git log`;
- **Durchspiel-Automatisierung (Stand 2026-10-09):** Runner `ClaudeTools/run-cmds.ps1 -Cmds "a;;b;;c"` (wartet auf stabilen Bildschirm, ~15 s/Befehl, Log `run.log`, bricht bei Tod ab, entfernt Clownsnase automatisch); Hilfen `zz-lib.ps1`, `route-sk.ps1` (Screenshot je Richtung), `montage.ps1`. Immer erst Prompt abwarten, nie blind takten. Der Jester setzt nach dem Tuerklingeln und im Postamt erneut eine Clownsnase auf. **Verifiziert:** Automations-`save`/`restore` schreibt/liest `bin\Debug\net10.0\win-x64\SAVE\ZorkZero_autosave.qzl` (Quetzal gueltig: IFhd Release 393/Serial 890714/Checksum 0x791c = Story, CMem/Stks ok; Restore bringt Raum, Moves, Inventar zurueck). **Korrektur 2026-12-08:** Stks war NICHT Quetzal-konform (Flags-Nibble = Argumentzahl statt Locals, Byte 6 = Locals statt Argumentmaske, kein Dummy-Frame fuer V1-5) -> WinFrotz "Error reading save file". Behoben in `ZStack.SerialiseFrames/DeserialiseFrames` (Dummy-Frame per Parameter: Classic/Large ja, Graphic nein; Frame-Pruefung wie Frotz: Byte vor Rueckkehr-PC = Ergebnisvariable); alte Skald-Spielstaende laden per Fallback weiter. Live geprueft (ZorkZero): Skald-Save in WinFrotz und WinFrotz-Save in Skald (WinFrotz haengt `.sav` an, Skald listet nur `*.qzl`). V3-5 nur per Unit-Test, nicht live gegen Frotz. Werkzeuge: `wf-lib.ps1` `WFFileCmd <befehl> <pfad>` (Dateidialog per Win32), `wf-run.ps1 -Cmds <datei> -Prefix <name>`, Dump-Test mit `ZORK0_SAVEDIR`. Mit Automations-Port nur EIN Slot (`autosave`, ohne Abfrage); interaktiv fragt V6 im Terminal seit 2026-12-09 nach dem Slot-Namen (Textzeile, Enter = Vorgabe). **Spielstand:** bis Conductor-Pit/Secret Passage gespielt (Schritt 2, Score 50). Problem: die Kerze aus dem Secret Passage ging verloren (Jester?), Fackeln brennen nur ca. 7 Zuege, Pit ist 15 Zuege entfernt, ohne Licht keine Geige/Taube. Plan: Neustart mit Save nach Prolog/Thronraum/Jester/Postamt/HQ und `i`-Check nach jedem Jester-Auftritt.
- **OFFEN:** (a) erledigt: keine Punkt-Reste in Lower Hall; (b) erledigt 2026-12-10: Zierbuchstabe "A", Raum-Icons (Banquet Hall, Scullery, Kitchen) und Kompass gegen WinFrotz verglichen; dabei behoben: Kompass zeigte alle Richtungen hell (Skalds Window-7-Replay vor `Op_Read` legte das Banner mit neuer Seq ueber die Kompass-Teile von Fenster 1 -> Replay behaelt die Seq) und Banner in der Kitchen rosa (Gesamtbild >200 Farben -> SixelEncoder fiel auf 6x6x6-Wuerfel mit 11 Farben -> jetzt die 256 haeufigsten Farben, Test `Encode_ManyColours_KeepsMostFrequentColoursExact`). Ebenfalls behoben: Leerzeile vor "A baker gives you..." in der Kitchen (Zeile fuellte die Breite exakt -> automatischer Umbruch plus `new_line` des Spiels = Leerzeile; `TerminalIO` verwirft jetzt ein Zeilenende direkt nach so einem Umbruch wie Frotz und behaelt den Absatz-Einzug, Test `Print_LineFillingWidthExactly_ThenNewLine_GivesNoBlankLine`). Gegenprobe 2026-12-10: neue Sixel-Palette greift auch bei Arthur (Titel/Churchyard 256 Farben), Shogun (Titel 210) und Journey (Titel 256), alle farbgleich zu WinFrotz; Zeilenumbruch-Fix live in BeyondZork, Sherlock, Starcross unauffaellig. Dabei behoben: Arthur verlor den letzten Buchstaben einer randvollen Zeile ("second an"), weil `GetWindowDeclaredRightEdgeCol` X und Breite einzeln abrundete (121 statt 122) und der Randstreifen-Repaint die letzte Textspalte uebermalte -> erst addieren, dann teilen (Highway-Referenz grau = identisch; WinFrotz-Route per `AppActivate`+`SendKeys` auf `Windows Frotz`, Intro-Tasten verlieren leicht Eingaben); (c) Textabstand: WinFrotz nutzt Proportionalschrift, daher nur naeherungsweise vergleichbar. Route zum Highway: Intro (`ne,s,w,e,w,dive under table,wait,wait,get out`), `n,w,w` (Torch Room, `take guttering torch`), `e,e,s,d,sw` (Fackel ~12 Zuege, Dunkelheit = Tod). Text-Dump: AutomationSocket `SCREENDUMP`.
**OFFEN (Abweichungen zu WinFrotz):** Raumueberschrift nicht fett; Text Monospace statt proportional
(Terminal-Limit); kleine Farbkaestchen hinter Statuszeilentext (Canvas-Sampling pro Zelle); 960px breit, Rest ist Fensterfarbe. Fenstergroessen geprueft (2026-11-08): 120x30, 1700x900, 900x520, 700x420 (Arthur), 900x520 (ZorkZero) — ok; Resize mitten im Lauf verschiebt das Layout (bekannte Einschraenkung, kein Absturz). Arthur-Durchspiel ab Meadow/Merlin's cave nicht neu gegen WinFrotz verglichen.

**OFFEN Shogun / Arthur / Journey (kompakt; Volltext inkl. Erledigtem, J1-Sixel-Erkenntnissen und Journey-Menue-Navigation: `CLAUDE_HISTORY.md`, Abschnitt "Ausgelagert 2026-12-09"):**
- **Shogun (Terminal):** Szene 1-3 komplett gegen WinFrotz identisch (55/55, 20/20, 10/10 = 85, 2026-12-10; Anjiro-Hafenbild auch nach [MORE] mit vollem Bildschirm identisch), weiter ab Szene 4. Szene 2: `draw_picture` mit y=0 in Fenster 0 = Cursorzeile wie Frotz (`z_draw_picture`), nicht Fensteranfang (Anjiro-Hafenbild). Skald-Spielstand im Garten vor Anjiro: `SAVE\Shogun_autosave.qzl` (Automation `restore`). Dabei behoben: Seitenbild (Fenster 0, oben verankert) scrollt wie WinFrotz mit dem Text weg (`_marginPicTop/_marginPicBottom` in `AfterLineBreak` nachgefuehrt, schmaler Umbruch nur auf Zeilen neben dem Bild, Hintergrund-Repaints sparen das Bild aus, kein Neuzeichnen oben mehr); Statuszeile verlor `Moves:` (Historie wurde bei Text am Zeilenanfang komplett verworfen -> jetzt nur der per `erase_line` geloeschte Bereich, Hook `OnEraseLine`) (`ClaudeTools\sg-lib.ps1`, max. ~4 Befehle pro Tool-Aufruf). Erledigt 2026-12-10: Satzende-Leerzeichen (ZSCII 11) am Umbruch wird wie bei Frotz (ZC_GAP) ganz verworfen (Terminal `_wrapSpace`, Web `Win.WrapSpace`, Test `WebGraphicWrapTests`). Interpreter-Zeile im Menue "IBM 6.65" statt "Amiga 6.70": bewusst so (Terminal meldet Plattform 6, das Layout ist darauf abgeglichen; Web meldet 4 = Amiga), kein Fix geplant.
- **Sonstiges:** SharpScaler ist vom Benutzer selbst (MIT; nur der xBRZ-Teil ist GPLv3), kein WinFrotz-Vergleich noetig (Benutzerentscheidung 2026-12-10); Arthur ab Merlin's cave gegen WinFrotz.
- **Journey:** erledigt: Interpreter-Nr. 4, Rahmen als 1-px-Sixel-Overlay (`FrameOverlay.cs`, `graphics.frameOverlay`, Env `SKALD_FRAME_BG=0`), Menue-Auswahl invertiert. Menue-Tasten: Hoch/Runter = Eintrag, Rechts/Links = Spalte, Leertaste = Befehlsspalte, Enter = waehlen. Werkzeuge: `jtest.ps1`, `jkeys.ps1` (`-Keys`, `-Wait`, `-Rows`), `jplay.ps1`, `jframe.ps1`, `jpix.ps1`, `zdis.py`. **J1(3) erledigt (2026-12-10):** Font 3 wird auch fuer V5 auf Unicode abgebildet (`ExecutionLoop.MapGraphicsFont`: BeyondZork-Pfeile `\ ] ! "` -> ↑↓←→, Balken O..W/X/Y -> Achtelbloecke). Spielhinweise fuer Benutzer: `docs/GAMES.md` (englisch; im MSI installiert + Startmenue "Skald Spielhinweise" per notepad.exe, im AppImage unter usr/share/doc/skald; enthaelt Hinweis zu Terminal-Transparenz/Schrift/Fenstergroesse). **J2 Teil I erledigt (2026-12-09):** `JourneyWalkthroughTests` (Seed 1, seriell) spielt Teil I bis Astrix/Nymph Stone. Glow braucht die Feuer-Essenz aus "Praxix: Examine bodies" am Steinhuegel (fehlte vorher, daher kein Glow); Spruchliste dann zweispaltig (RIGHT = Elevation). Bergroute ist zufaellig (Walkthrough-Folge falsch), fuer Seed 1 `l l l r r r`. Navigation: nach einer Aktion bleibt der Cursor auf dem Befehl, Leertaste wechselt Spalte 1 <-> Befehle, Buchstaben waehlen in Spalte 1. Diagnose headless: Test `Journey_Dump` (Env `JOURNEY_KEYS`, `JOURNEY_FROM`=tavern/stream/nymphs/river/sonst Cave, `JOURNEY_SEARCH=forks` fuer l/r-Tiefensuche) gibt je Taste "alt,neu"-Hervorhebung und neuen Text aus. **Offen J2:** Teil II-IV.
- **Web-Textmodus (2026-12-10):** oberes Fenster (Fenster 1) als eigener Bereich `#upper` mit Spielfarben je Zelle (`UpperWindowMessage`), Menue-Eintraege dort anklickbar (Zeiger-Cursor, Erkennung: genau ein Eintrag einer Spalte anders gefaerbt); AltGr-Zeichen im Zeichenmodus ueber das `input`-Ereignis; read_char haengt keine Leerzeile mehr an. `/saves` listet alle Spielstaende (`.qzl`+`.msav`). Magnetic SAVE/RESTORE nutzt die Slot-Dialoge (auch bei Pawn/Guild/Jinxter, die selbst nach dem Dateinamen fragen; Erkennung "filename" in der Ausgabe). Zugzaehler nach Restore gegen Magnetic.exe geprueft (Pawn 0/3, Fish 10/5 identisch; der Restore-Zug zaehlt mit). **Erledigt 2026-12-10:** BeyondZork-Attributbildschirm ("Endurance" verschoben, Web UND Terminal): `print_table` setzte Zeile 2.. per new_line in Spalte 1 statt in die Startspalte (Standard §15) -> `IZMachineIO.GetCursor()` (Zeichenposition, nur oberes Fenster; V6-IOs liefern null = altes Verhalten), Test `Web_BeyondZork_AttributeLabelsRightAligned`. Terminal zeigte Font-3-Zeichen (▕▏, ↑↓←→) als `?`: Konsole lief mit OEM-Codepage -> `Console.OutputEncoding = UTF8` in Program.cs (kein BOM bei Umleitung, geprueft). `get_cursor` liefert fuer V4/V5 jetzt ebenfalls die Zeichenposition (oberes Fenster; sonst weiter (1,1)). Wartefragen "(y/n)" der Magnetic-Spiele nach dem Slot-Dialog beantwortet jetzt der Dialog (`MagneticMachine._confirm`: y, bei Abbruch n; 2026-12-10, Skald-Knopf Speichern/Laden im Web live geprueft).
- **Sherlock-Abgleich (V5):** `src/Skald.Tests/Walkthroughs/Sherlock_Commands.txt` (`!x` = Taste, `@if rx ? a : b`, `@re rx => vorlage $1`, `@until rx : cmd`) headless per `SherlockWalkthroughTests` (`ClaudeTools/shrun.ps1`), gegen WinFrotz per `ClaudeTools/wf-run.ps1`, Auswertung `sh-compare.ps1`.
- **Magnetic Scrolls (seit 2026-12-09):** `src/Skald.Magnetic` = C#-Port von Magnetic 2.3.1 `emu.c` (GPL-2.0-or-later, eigene `COPYING`); `MagneticEmulator` (68000-Teilmenge, LINE-A-Dienste, MaPi/MaP2-Bilder, Hints-Textmodus, Undo) + `MagneticMachine` (Adapter auf `IZMachineIO`, Statuszeile per `SplitWindow(1)`, Bilder ueber `OnPicture`: Terminal Sixel 2x inline, Web `picture`-Nachricht mit BMP-Data-URL). `.mag` (+ `.gfx/.hnt/.snd`) auch in Unterordnern von `GAME` (lokal: `GAME\MagneticScrolls\<spiel>all\`), Web-Id = Pfad ohne Endung. Speichern = spieleigenes SAVE -> `SAVE\<spiel>_<name>.msav`. Tests: `MagneticWalkthroughTests` spielt die `.rec`-Loesungsskripte aus Magnetic (`src/Skald.Tests/Walkthroughs/Magnetic/`, Seed 12345, `#seed` setzt neu) fuer Pawn, Guild, Jinxter, Corruption, Fish!, Myth, Wonderland (+ MW-Fassungen); Dump per `MAGNETIC_GAME`/`MAGNETIC_REC`/`MAGNETIC_OUT`. Referenz: `ClaudeTools\MagneticWindows\Magnetic.exe` (versioniert per `git add -f` wie WinFrotz, GPL, Quellcode: github.com/DavidKinder/Magnetic); Skript abspielen + Transkript: `ClaudeTools\mag-ref.ps1 -Mag <.mag> -Rec <.rec> -Out <txt>` (File > Playback = Menue-ID 32773, File > Script = 32774, Startbild-Dialog wird vorher geschlossen); Jinxter-Transkript wortgleich zur Referenz (Skript endet absichtlich mit Bus-Tod). Spiele (Infocom wie Magnetic) werden in allen Unterordnern von `GAME` gesucht (Terminal-Auswahl und Web-Id = relativer Pfad, Spielstaende nur Dateiname, `.blb` neben der Story-Datei). Titelbild `<story>.png` (NUR PNG, andere Formate werden ignoriert) neben der Story-Datei: Terminal zeigt es vor dem Start als Sixel (Taste, ohne Warten bei `SKALD_AUTOMATION_PORT`), Web bei Auswahl im Overlay (`/cover?game=<id>`); bei Magnetic zusaetzlich Titel/Version/System aus dem Header (`MagneticGameInfo`, Undo-PC 0x26 gegen Tabelle aus Magnetic games.txt; Web `/gameinfo?game=<id>`). Z-Machine: Titel aus `Skald.Terminal/InfocomTitles.cs` (Release/Serial, Daten eblong.com/infocom), sonst Dateiname. Dateihandling GAME zentral in `Skald.Core/Config/GameLibrary.cs` (Tests `GameLibraryTests`). Animationen und Musik seit 2026-12-15 (s. Abschnitt 14); Jinxter13/Fish103-Skripte gehoeren zu Jinxter 1.30 (Archimedes) / Fish! 1.03 (Spectrum +3); vorhanden sind nur Jinxter 1.05 / Fish! 1.07 (C64, Undo-PC 0x488C/0x3F72) -> gegen diese laufen sie ohne Fehler, weichen aber inhaltlich ab (Fish-Passwort Television statt Eggs, Jinxter: 2 Zuege mehr -> Klaue verpasst); ohne passende Spieldateien nicht pruefbar, nicht im Repo. **Geprueft 2026-12-11 (kein Bug):** Bilder gibt es nur fuer bestimmte Raeume, Grafik ist am Start AUS (erst `graphics`), beides wie `Magnetic.exe`. Guild MW: `graphics` im Boot -> `griver`, auf Jetty/Scrub kein Bild (Referenz identisch); Wonderland: `graphics` -> bank, `e` -> grove, zurueck `w` kein neues Bild, `sw` -> lane, `w` -> plough, live in Referenz und Skald-Terminal gleich; Wonder.rec headless 103 Bilder, GuildColl.rec 34. **Seit 2026-12-11 Grafik standardmaessig an** (Benutzerwunsch): `MagneticMachine` schickt bei Version 4 + `.gfx` vor der ersten Eingabe und nach jedem Restart (`MagneticEmulator.Restarted`) ein verstecktes `graphics` (Ausgabe verworfen, Prompt bis nach dem Startbild zurueckgehalten); V1-3 starten ohnehin mit Grafik (dort wuerde `graphics` ausschalten). Test `Magnetic_Windows_GraphicsOnByDefault_AlsoAfterRestart`. Weiterer Live-Abgleich Magnetic gegen Magnetic.exe (ueber die ersten Zuege hinaus, Web mit Grafik-Standard) ist kein offener Punkt mehr (Benutzerentscheidung 2026-12-11). Unterschied nur in der Darstellung: Magnetic.exe hat ein festes Bildfeld oben (letztes Bild bleibt stehen), Skald zeigt Bilder inline im Text. Diagnose: `MAGNETIC_PICLOG=1` zum `Magnetic_Dump` schreibt `[PIC <name> <modus>]` in die Ausgabe. Referenz-Eingabe: `WScript.Shell` `AppActivate(<pid>)` + `SendKeys` (PostMessage WM_CHAR an das Hauptfenster wirkt nicht). README-Screenshots `docs/screenshots/terminal-{pawn,jinxter,wonderland}.png` + `web-carousel.png` (Karussell-Hinweis zeigte "No story files found", wenn die Sprachtexte vor der Spieleliste ankamen -> `buildCarousel` setzt den Hinweis jetzt immer aus der Liste).
