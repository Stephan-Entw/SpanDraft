# Elemente platzieren und bearbeiten

Die Skizze ist der Arbeitsbereich für Lager, Gelenke und Lasten. Die Achse beginnt links bei *x* = 0. Ihre Zahlen geben Positionen ab Balkenanfang in der eingestellten [Längeneinheit](../einstellungen.md#einheiten) an. Bei mehreren Abschnitten markieren Querstriche die Grenzen.

## Elemente platzieren { #setzen }

Mit einem Werkzeug aus der Leiste folgt eine Vorschau der Maus am Balken. Sie zeigt die Position und meldet, wenn an der Stelle eine Kombination unzulässig ist. Der Klick öffnet den Dialog mit der vorgeschlagenen Position. Bei einer [Streckenlast](lasten/streckenlast.md) legen zwei Klicks Anfang und Ende fest.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-setzen.png" alt="Punktkraft beim Setzen mit der Position x = 150 mm"></figure>

Balkenenden, Abschnittsgrenzen und vorhandene Elemente ziehen die Vorschau an. Für [Gelenke](lager/gelenk.md) entfällt das Einrasten an den Balkenenden. Abseits dieser Stellen rundet der Mauszeiger beim Setzen und Ziehen auf ganze Millimeter, unabhängig von der Anzeigeeinheit. Zwischenwerte lassen sich im Dialog eingeben. Ein erneuter Klick auf das gewählte Werkzeug oder <kbd>Esc</kbd> beendet die Platzierung. [Eigengewicht](lasten/eigengewicht.md) wird direkt geschaltet und braucht keine Platzierung.

## Auswählen, verschieben und löschen { #bearbeiten }

Über **Ansicht** lassen sich **Modell** und **Ergebnisse** unabhängig einblenden. Für Längen und Profile führt **Modell** direkt zu den [Balkenabschnitten](balken-abschnitte.md).

Ein Klick auf das Symbol, die Beschriftung oder den Namen unter **Modell** öffnet das Element. Treffen mehrere Elemente dieselbe Stelle der Skizze, bietet SpanDraft je nach Treffer eine Auswahlliste an. Unter **Modell** lässt sich ein bestimmtes Element direkt öffnen, auch wenn seine Beschriftung verdeckt ist.

Beim Ziehen eines Lagers, Gelenks oder Lastsymbols greift dasselbe Einrasten wie beim Platzieren. Bei Streckenlasten werden die beiden Endpunkte einzeln gezogen. Nach dem Loslassen an einer zulässigen Position steht sie im Dialog zur Prüfung. Erst **OK** übernimmt die Änderung. Im Dialog eines vorhandenen Elements entfernt **Löschen** das Element.

### Lager am selben Ort bearbeiten { #lager }

Im Lagerdialog ändert **Lagertyp** die Lagerart an derselben Stelle. Pro Position ist grundsätzlich ein Lager zulässig. Die Ausnahme ist das [Paar aus Wegfeder und Drehfeder](lager/wegfeder.md#mit-drehfeder). Welche Lager sich mit einem Gelenk kombinieren lassen, steht unter [Gelenk](lager/gelenk.md#gleiche-stelle).

<span id="gemessen-ab"></span><span id="balkenlaenge"></span>

Soll das Loslager auch nach einer Längenänderung am Balkenende bleiben? Dafür gibt es die [Bindung ans Abschnittsende](positionen.md#gemessen-ab).

<figure class="spandraft-dialog"><img src="../assets/screenshots/dialog-lager.png" alt="Lagerdialog eines Loslagers am Balkenende mit der Option Am Abschnittsende halten"></figure>

## Schematische Darstellung und Beschriftungen { #schematisch }

Wenn Positionen sehr dicht beieinanderliegen, zieht SpanDraft die Abstände in der Zeichnung auseinander. Unter der Achse steht dann **Schematische Darstellung**. Für Abstände sind die Zahlen an der Achse maßgebend.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-schematisch.png" alt="Schematische Darstellung einer Punktkraft bei 4 mm mit auseinandergezogenen Positionen"></figure>

[Beschriftungen verschieben, Namen und Notizen ändern](beschriftungen.md)

## Rückgängig und Wiederholen { #rueckgaengig }

**Bearbeiten › Rückgängig** (<kbd>Ctrl</kbd>+<kbd>Z</kbd>) nimmt die letzte übernommene Projektänderung zurück. Dazu gehören auch das Löschen eines Elements, das Verschieben einer Beschriftung und die Übernahme des Balkenentwurfs. **Wiederholen** (<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>Z</kbd> oder unter Windows <kbd>Ctrl</kbd>+<kbd>Y</kbd>) stellt die Änderung wieder her. In einem Eingabefeld wirken die Tasten auf dessen Text.
