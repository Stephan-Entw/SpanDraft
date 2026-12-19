# Skizze und Modellbearbeitung

Die Skizze ist der Arbeitsbereich für Lager, Gelenke und Lasten. Die Achse beginnt links bei *x* = 0. Ihre Zahlen geben Positionen ab Balkenanfang in der eingestellten [Längeneinheit](../einstellungen.md#einheiten) an. Bei mehreren Abschnitten markieren Querstriche die Grenzen.

## Elemente platzieren { #setzen }

Mit einem Werkzeug aus der Leiste folgt eine Vorschau der Maus am Balken. Sie zeigt die Position und meldet, wenn an der Stelle eine Kombination unzulässig ist. Der Klick öffnet den Dialog mit der vorgeschlagenen Position. Bei einer [Streckenlast](lasten/streckenlast.md) legen zwei Klicks Anfang und Ende fest.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-setzen.png" alt="Punktkraft beim Setzen mit der Position x = 150 mm"></figure>

Balkenenden, Abschnittsgrenzen und vorhandene Elemente ziehen die Vorschau an. Für [Gelenke](lager/gelenk.md) entfällt das Einrasten an den Balkenenden. Abseits dieser Stellen rundet der Mauszeiger beim Setzen und Ziehen auf ganze Millimeter, unabhängig von der Anzeigeeinheit. Zwischenwerte lassen sich im Dialog eingeben. Ein erneuter Klick auf das gewählte Werkzeug oder <kbd>Esc</kbd> beendet die Platzierung. [Eigengewicht](lasten/eigengewicht.md) wird direkt geschaltet und braucht keine Platzierung.

## Auswählen, verschieben und löschen { #bearbeiten }

Ein Klick auf das Symbol, die Beschriftung oder den Namen in der Projektübersicht öffnet das Element. Treffen mehrere Elemente dieselbe Stelle der Skizze, bietet SpanDraft je nach Treffer eine Auswahlliste an. Über die Projektübersicht lässt sich ein bestimmtes Element direkt öffnen, auch wenn seine Beschriftung verdeckt ist.

Beim Ziehen eines Lagers, Gelenks oder Lastsymbols greift dasselbe Einrasten wie beim Platzieren. Bei Streckenlasten werden die beiden Endpunkte einzeln gezogen. Nach dem Loslassen an einer zulässigen Position steht sie im Dialog zur Prüfung. Erst **OK** übernimmt die Änderung. Im Dialog eines vorhandenen Elements entfernt **Löschen** das Element.

**Bezeichnung** ist der Name in Skizze, Projektübersicht und Bericht. Er muss über Lager, Gelenke und Lasten hinweg eindeutig sein, auch bei unterschiedlicher Groß- und Kleinschreibung. *g* ist für das [Eigengewicht](lasten/eigengewicht.md) reserviert.

### Lager am selben Ort bearbeiten { #lager }

Im Lagerdialog ändert **Lagertyp** die Lagerart an derselben Stelle. Pro Position ist grundsätzlich ein Lager zulässig. Die Ausnahme ist das [Paar aus Wegfeder und Drehfeder](lager/wegfeder.md#mit-drehfeder). Welche Lager sich mit einem Gelenk kombinieren lassen, steht unter [Gelenk](lager/gelenk.md#gleiche-stelle).

Der gemeinsame Lagerdialog zeigt hier ein Loslager am Balkenende.

<figure class="spandraft-dialog"><img src="../assets/screenshots/dialog-lager.png" alt="Lagerdialog eines Loslagers am Balkenende mit der Option Am Abschnittsende halten"></figure>

## Positionsbezüge und Abschnittsänderungen { #gemessen-ab }

<span id="help-position-reference"></span>

Die Auswahl **Gemessen ab** bei mehreren Abschnitten ändert zunächst nur den Bezug, ohne das Element zu verschieben. Sie bietet den Balkenanfang und die Abschnitte an, zu denen die aktuelle Position gehört. An einer inneren Grenze sind das beide Nachbarabschnitte. Bei einer Streckenlast haben Anfang und Ende ihren eigenen Bezug.

| Bezug | Verhalten bei einer Abschnittsänderung |
| --- | --- |
| **Balkenanfang** | Die globale Position *x* bleibt fest. |
| **Abschnitt n** | Der **Abstand** zu dessen Anfang bleibt fest. Unter dem Feld steht die daraus berechnete globale Position *x*. Wird ein vorheriger Abschnitt länger, wandert das Element mit. |
| **Am Abschnittsende halten** | Das Element folgt dem Ende des gebundenen Abschnitts auch bei einer Änderung seiner Länge. Die Option erscheint an einem Abschnittsende und benennt bei mehreren Abschnitten den betreffenden Abschnitt. Einrasten an der Grenze aktiviert sie nicht. |

Im folgenden Beispiel ist Abschnitt 1 zunächst 100 mm lang und Abschnitt 2 200 mm. F1 liegt 150 mm ab Balkenanfang, F2 100 mm ab Anfang von Abschnitt 2.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-positionsbezug-vorher.png" alt="Vorher: F1 bei 150 mm und F2 bei 200 mm"></figure>

Ausschließlich die Länge des ersten Abschnitts wird auf 200 mm geändert. F1 bleibt an seiner globalen Position, während F2 mit seinem Abschnitt wandert.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-positionsbezug-nachher.png" alt="Nachher: F1 bei 150 mm und F2 bei 300 mm"></figure>

| Element | Vorher | Nachher |
|---|---:|---:|
| F1 | 150 mm | 150 mm |
| F2 | 200 mm | 300 mm |
| Balkenlänge | 300 mm | 400 mm |

!!! note "Der Positionsbezug bestimmt das Verhalten bei Änderungen"

    Zwei Elemente können zunächst dieselbe globale Position besitzen und sich bei einer Änderung der Abschnittslängen unterschiedlich verhalten. Maßgebend ist ihr jeweils gewählter Positionsbezug.

Bei einem einzigen Abschnitt setzt SpanDraft neue Elemente mit Abstand vom Balkenanfang. Bei mehreren Abschnitten gilt der Abschnitt unter dem Element, an einer inneren Grenze der rechts beginnende Abschnitt. Beim Ziehen bleibt ein Bezug zum Balkenanfang erhalten. Ein Abschnittsbezug folgt der Position, sobald sie in einen anderen Abschnitt gezogen wird. Auf der Grenze des bisherigen Abschnitts bleibt dessen Bezug erhalten. Bei numerischer Eingabe gilt der aktuell gewählte Bezug. Wird die Position eines am Ende gehaltenen Elements geändert, speichert SpanDraft dafür einen festen Abstand.

### Balken kürzen oder Abschnitte ändern { #balkenlaenge }

Bei einem Balken aus einem Abschnitt lässt sich die Länge über die Maßzahl am rechten Ende ändern. Bei mehreren Abschnitten ändern Sie die Einzellängen in den [Projekteigenschaften](../projekt/projekt-erstellen-bearbeiten.md#projekteigenschaften).

SpanDraft übernimmt eine Geometrieänderung nur, wenn die bestehenden Elemente danach zulässig bleiben. Der Dialog nennt betroffene Elemente, etwa wenn ihr Abschnitt wegfällt, ihr Abstand nicht mehr in den Abschnitt passt, zwei Lager an einer unzulässigen gemeinsamen Position landen oder sich die Endpunkte einer Streckenlast überholen. Beim Kürzen können auch Positionen mit Bezug zum Balkenanfang außerhalb des Balkens geraten. Bearbeiten oder verschieben Sie diese Elemente zuerst. Für einen Anschluss, der mit einem kürzeren Abschnittsende wandern soll, kann eine Endbindung die passende Wahl sein.

## Schematische Darstellung und Beschriftungen { #schematisch }

Wenn Positionen sehr dicht beieinanderliegen, zieht SpanDraft die Abstände in der Zeichnung auseinander. Unter der Achse steht dann **Schematische Darstellung**. Für Abstände sind die Zahlen an der Achse maßgebend.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-schematisch.png" alt="Schematische Darstellung einer Punktkraft bei 4 mm mit auseinandergezogenen Positionen"></figure>

Ziehen Sie eine störende **Beschriftung** an ihrem Text. Das ändert ihre Lage in der Zeichnung. Die Position und die Berechnung des Elements bleiben gleich. SpanDraft speichert die Lage der Beschriftungen im Projekt.

## Rückgängig und Wiederholen { #rueckgaengig }

**Bearbeiten › Rückgängig** (<kbd>Ctrl</kbd>+<kbd>Z</kbd>) nimmt die letzte übernommene Projektänderung zurück. Dazu gehören auch das Löschen eines Elements, das Verschieben einer Beschriftung und die gemeinsame Übernahme der Projekteigenschaften. **Wiederholen** (<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>Z</kbd> oder unter Windows <kbd>Ctrl</kbd>+<kbd>Y</kbd>) stellt die Änderung wieder her. In einem Eingabefeld wirken die Tasten auf dessen Text.
