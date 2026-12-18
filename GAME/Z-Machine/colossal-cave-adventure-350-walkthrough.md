# Colossal Cave Adventure – Kompletter 350-Punkte-Walkthrough

Diese Komplettlösung führt Schritt für Schritt zu den maximalen **350 Punkten** im klassischen Textadventure *Colossal Cave Adventure* (Crowther & Woods). Alle **15 Schätze** werden sicher im Brunnenhaus (*Well House*) abgelegt, alle Rätsel gelöst, der „letzte miese Punkt“ (*Last Lousy Point*) gesichert und das Lager (*Repository*) im Finale gesprengt.

---

## Übersicht der 15 Schätze

| Nr. | Schatz | Fundort | Besonderheit / Transport |
|---|---|---|---|
| 1 | **Goldnugget** | *Nugget of Gold Room* | Schwer; nicht mit dem Vogel zusammen tragen |
| 2 | **Silberbarren** | *Low N/S Passage* | Direkt nördlich der Schlangenkammer |
| 3 | **Smaragd** | *Plover Room* | Nur durch enge Nische (*Alcove*) ohne Gepäck erreichbar |
| 4 | **Ming-Vase** | *Oriental Room* | Zerbrechlich; im Brunnenhaus immer auf das Samtkissen legen |
| 5 | **Perserteppich** | *Secret Canyon* | Wird von einem Drachen bewacht (*KILL DRAGON* -> *YES*) |
| 6 | **Goldene Eier** | *Giant Room* | Werden als Bezahlung für den Troll genutzt und per *FEE FIE FOE FOO* zurückgeholt |
| 7 | **Dreizack** | *Cavern with Waterfall* | Hinter der rostigen Tür (vorher mit Öl schmieren); öffnet die Riesenmuschel |
| 8 | **Goldene Kette** | *Barren Room* | Mit den Schlüsseln aufschließen (*OPEN CHAIN*); vom Bären bewacht |
| 9 | **Seltene Gewürze** | *Chamber of Boulders* | Östlich des *Barren Room* |
| 10 | **Perle** | *Cul-de-Sac* | Fällt nach Öffnen der Riesenmuschel (*OPEN CLAM*) hinab |
| 11 | **Diamant** | *West Side of Fissure* | Erreichbar nach Schwenken des schwarzen Stabs (*WAVE ROD*) |
| 12 | **Schatztruhe** | Sackgasse des Piraten | Im Labyrinth (*All Alike*); taucht auf, sobald der Pirat stiehlt |
| 13 | **Münzen** | *Maze (All Different)* | Nicht im Verkaufsautomaten einwerfen, sondern ins Brunnenhaus bringen |
| 14 | **Schmuck** | *South Side Chamber* | Südlich der Halle der Nebel (*Hall of Mists*) |
| 15 | **Platinpyramide** | *Dark Room* | Hinter der Riesenmuschel (*Giant Clam*) |

---

## Wichtige Spielmechaniken & Hinweise

* **Zwerge & Messer:** Sobald der erste Zwerg erscheint und seine Axt wirft, sofort aufheben (`GET AXE`). Alle folgenden Zwerge konsequent mit `THROW AXE AT DWARF` besiegen und die Axt wieder aufnehmen (`GET AXE`).
* **Pirat:** Der Pirat stiehlt mitgeführte Schätze und bringt sie in sein Versteck im Labyrinth (*All Alike*). Am besten lässt man ihn einmal zuschlagen, bevor man sein Versteck ausräumt, um Truhe und Diebesgut in einem Durchgang einzusammeln.
* **Magische Teleportation:**
  * `XYZZY` verbindet den Trümmerraum (*Debris Room*) mit dem Brunnenhaus (*Well House*).
  * `PLUGH` verbindet den Raum **Y2** mit dem Brunnenhaus (*Well House*).
  * `PLOVER` teleportiert zwischen dem *Plover Room* und **Y2** (funktioniert nicht, während man den Smaragd trägt).
* **Lampe:** Die Lampe verbraucht Öl/Energie, wenn sie brennt. Bei längeren Wegen an der Oberfläche ausschalten (`EXTINGUISH LAMP`).

---

## Schritt-für-Schritt-Lösung

### Phase 1: Vorbereitung & Erste Schätze (Brunnenhaus bis Y2)
1. Starte am Ende der Straße vor dem Gebäude (*End of Road*). Gehe hinein: `E`
2. Nimm alle Startgegenstände mit: `GET ALL` (Schlüssel, Lampe, Essen, Flasche)
3. Verlasse das Brunnenhaus und gehe zum Gitter im Süden: `W`, `S`, `S`, `S`
4. Schließe das Gitter auf und steige hinab: `UNLOCK GRATE`, `OPEN GRATE`, `D`
5. Gehe nach Westen, nimm den Weidenkäfig auf: `W`, `GET CAGE`
6. Gehe weiter nach Westen in den Trümmerraum (*Debris Room*) und schalte die Lampe ein (lasse den schwarzen Stab zunächst liegen): `W`, `LIGHT LAMP`
7. Gehe weiter nach Westen bis zur Vogelkammer: `W`, `W`
8. Fange den Vogel mit dem Käfig: `GET BIRD`
9. Gehe nach Westen und steige in die Halle der Nebel (*Hall of Mists*) hinab: `W`, `D`
10. Gehe nach Süden in die Schatzkammer und nimm den **Goldnugget** (beachte: der Vogel darf nicht zusammen mit dem Nugget getragen werden – falls nötig, Käfig kurz abstellen, Nugget via `XYZZY` ins Brunnenhaus bringen und zurückkehren): `S`, `GET NUGGET`
11. Gehe in die *Hall of Mists* und weiter nach Norden zur Riesenschlange: `N`, `N`
12. Lasse den Vogel frei, um die Schlange zu vertreiben, und fange ihn wieder ein: `DROP BIRD`, `GET BIRD` (Käfig und Vogel können danach hier abgelegt werden: `DROP CAGE`)
13. Gehe nach Norden und nimm die **Silberbarren**: `N`, `GET SILVER`
14. Gehe weiter nach Norden zum Raum **Y2**: `N`
15. Teleportiere dich ins Brunnenhaus und lege deine bisherigen Schätze ab: `PLUGH`, `DROP NUGGET`, `DROP SILVER`

---

### Phase 2: Zwerge, Schmucksachen, Smaragd, Ming-Vase & Perserteppich
1. Kehre über `PLUGH` zu **Y2** zurück und gehe nach Süden in die *Hall of Mists*: `PLUGH`, `S`, `S`
2. Gehe nach Westen über die Hall of Mists und die Südliche Seitenkammer, um den **Schmuck** (*Precious Jewelry*) einzusammeln: `W`, `S`, `GET JEWELRY`, `N`
3. Gehe von der *Hall of Mists* aus in den westlichen Bereich (*Bedquilt* / *Oriental Room*) und betritt die enge Nische (*Alcove*).
4. Lege dort alle Gegenstände (insbesondere Lampe und Axt) ab, um durch den schmalen Spalt zu passen: `DROP ALL`
5. Schlüpfe nach Osten in den *Plover Room*, nimm den **Smaragd**, kehre zurück und nimm deine Ausrüstung wieder auf: `E`, `GET EMERALD`, `W`, `GET ALL`
6. Gehe von der Nische aus nach Nordwesten in den *Oriental Room* und nach Süden zur **Ming-Vase**: `NW`, `S`, `GET VASE`
7. Gehe nach Südosten und Osten, um das **Samtkissen** mitzunehmen: `SE`, `E`, `GET PILLOW`
8. Bringe Kissen, Vase, Smaragd und Schmuck ins Brunnenhaus (lege zuerst das Kissen ab, dann die Vase darauf!): `DROP PILLOW`, `DROP VASE`, `DROP EMERALD`, `DROP JEWELRY`
9. Kehre in die Höhle zurück und suche den *Secret Canyon* auf, in dem der grüne Drache auf dem **Perserteppich** liegt.
10. Greife den Drachen an und bestätige die Rückfrage, ob du ihn mit bloßen Händen töten willst: `KILL DRAGON` -> `YES`
11. Nimm den **Perserteppich** auf und bringe ihn ins Brunnenhaus: `GET RUG` -> ins Brunnenhaus -> `DROP RUG`

---

### Phase 3: Wasser, Öl, Bohnenranke, Troll & Bär
1. Fülle die Flasche im Brunnenhaus mit Wasser: `GET WATER`
2. Gehe in die Höhle zum Westschacht (*West Pit*, westlich des *East/West Twopit Room*) und gieße die kleine Bohnenranke: `POUR WATER`
3. Hole am unterirdischen Reservoir (nördlich von *Mirror Canyon*) erneut Wasser in die Flasche: `GET WATER`
4. Kehre zum Westschacht zurück und gieße die Bohnenranke ein zweites Mal, damit sie bis zur Decke wächst: `POUR WATER`
5. Gehe in den Ostschacht (*East Pit*) und fülle die Flasche dort mit Öl: `GET OIL`
6. Kehre in den Westschacht zurück und klettere an der riesigen Bohnenranke empor: `CLIMB`
7. Gehe nach Westen in den Riesenraum (*Giant Room*) und nimm die **Goldenen Eier**: `W`, `GET EGGS`
8. Gehe nach Norden zur rostigen Eisentür, öle sie und öffne sie: `N`, `OIL DOOR`, `OPEN DOOR`, `N`
9. Nimm in der Wasserfall-Kaverne den **Dreizack** auf: `GET TRIDENT`
10. Kehre zurück zur Spalte (*Chasm*) mit dem **Troll** (stelle sicher, dass du das Essen aus dem Brunnenhaus und die Schlüssel dabei hast).
11. Wirf dem Troll die Goldenen Eier als Wegzoll zu und überquere die Brücke: `TOSS EGGS`, `CROSS`
12. Gehe nach Nordosten zur Höhle des angeketteten **Bären**, füttere ihn und schließe die **Goldene Kette** auf: `NE`, `FEED BEAR`, `OPEN CHAIN`, `GET CHAIN`
13. Nimm den zahmen Bären mit und hole dir im Osten die **Seltenen Gewürze**: `GET BEAR`, `E`, `GET SPICE`
14. Gehe zurück zur Trollbrücke; sobald der Troll erneut Wegzoll verlangt, lasse den Bären frei, um den Troll dauerhaft zu vertreiben: `W`, `SW`, `FREE BEAR`, `CROSS`
15. Gehe zurück in den Riesenraum (*Giant Room*) und sprich das Zauberwort, um die Goldenen Eier zurückzuholen: `FEE`, `FIE`, `FOE`, `FOO`, `GET EGGS`
16. Gehe über *Bedquilt* zur Riesenmuschel (*Giant Clam*), öffne sie mit dem Dreizack und steige hinab, um die **Perle** einzusammeln: `OPEN CLAM`, `D`, `D`, `GET PEARL`
17. Gehe von der Muschelkammer aus weiter in den dunklen Raum (*Dark Room*) und hole die **Platinpyramide**: `GET PYRAMID`
18. Bringe Eier, Dreizack, Kette, Gewürze, Perle und Pyramide ins Brunnenhaus und lege sie dort ab.

---

### Phase 4: Schwarzer Stab, Diamant, Labyrinthe & Piratenschatz
1. Hole den **Schwarzen Stab** aus dem Trümmerraum (*Debris Room*): `GET ROD`
2. Gehe zur Westseite der Spalte in der *Hall of Mists* (*West Side of Fissure*) und schwenke den Stab, um die Kristallbrücke zu erschaffen: `WAVE ROD`
3. Überquere die Brücke nach Osten und nimm den **Diamanten**: `E`, `GET DIAMOND`
4. Gehe zurück zum westlichen Ende der *Hall of Mists* und betritt nach Süden das Labyrinth (*Maze of Twisty Little Passages, All Alike*): `S`
5. Folge dem exakten Weg zur Sackgasse des **Piraten**: `E`, `S`, `S`, `S`, `N`, `E`, `N`, `E`, `NW`
6. Nimm die **Schatztruhe** sowie alle Schätze auf, die der Pirat dir zuvor abgenommen hat: `GET CHEST` (und ggf. `GET ALL`)
7. Verlasse das Labyrinth zurück Richtung Trümmerraum: `SE`, `N`, `D`
8. Durchquere außerdem das zweite Labyrinth (*All Different*, erreichbar über den Bereich südlich von *Bedquilt* / *Swiss Cheese Room*), um die **Münzen** einzusammeln (`GET COINS`) – **wirf sie niemals in den Verkaufsautomaten!**
9. Bringe Diamant, Schatztruhe und Münzen ins Brunnenhaus und lege sie dort ab.

---

### Phase 5: Der 350. Punkt & Das Finale (Endgame)
1. **Der letzte Punkt (349 -> 350 Punkte):**
   * Gehe in den Vorraum von *Witt's End* (*Anteroom*, südöstlich von *Bedquilt*) und nimm die **Magazine** auf: `GET MAGAZINES`
   * Gehe nach Osten in den Raum *Witt's End*: `E`
   * Lege die Magazine dort ab (dies bringt den entscheidenden Zusatzpunkt): `DROP MAGAZINES`
   * Verlasse *Witt's End* wieder: Gehe **niemals nach Westen** (`W` führt zum Tod/Zurückwerfen), sondern gib wiederholt eine andere Richtung ein (z. B. `N`), bis du zufällig im Vorraum landest.
2. **Schließung der Höhle:**
   * Sobald alle **15 Schätze** im Brunnenhaus liegen und du dich unter Tage bewegst, erscheint nach einigen Zügen die Meldung, dass die Höhle schließt.
   * Kurz darauf wirst du automatisch in das geheime **Lager** (*Repository*) teleportiert.
3. **Das Lager sprengen (350/350 Punkte):**
   * Du stehst am südwestlichen Ende des Lagers, umgeben von gestapelten Schätzen und einer Zwergenarmee im Nordosten.
   * Gehe nach Nordosten: `NE`
   * Lege den **Schwarzen Stab** (mit dem roten Stern) dort ab: `DROP ROD`
   * Gehe zurück nach Südwesten: `SW`
   * Sprich das Zauberwort, um den Stab zu zünden und die Wand zu sprengen: `BLAST`
4. **Herzlichen Glückwunsch!** Du hast das Spiel mit der maximalen Punktzahl von **350 von 350 Punkten** abgeschlossen.
