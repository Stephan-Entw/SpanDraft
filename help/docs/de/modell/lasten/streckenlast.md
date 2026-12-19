# Streckenlast

<span id="help-tool-distributed-load"></span>

Die Streckenlast wirkt quer zum Balken. Zwischen den eingegebenen Werten am Anfang und Ende interpoliert SpanDraft linear. Mehrere Streckenlasten dürfen sich überlagern und werden mit ihrem Vorzeichen addiert.

<figure class="spandraft-sketch"><img src="../../assets/screenshots/skizze-streckenlast.png" alt="Streckenlast q1 von 100 bis 200 mm in der Skizze"></figure>

In der [Skizze](../skizze.md#setzen) setzen zwei Klicks die Grenzen des Lastbereichs. Sie können von beiden Seiten beginnen. SpanDraft ordnet die linke Position dem Anfang zu. Im Dialog und beim Verschieben muss der Anfang links vom Ende bleiben. Bei mehreren Abschnitten haben beide Endpunkte [eigene Positionsbezüge](../skizze.md#gemessen-ab).

**q am Anfang** und **q am Ende** sind Lasten pro Länge, nach oben positiv. Bei einer konstanten Last folgt **q am Ende** dem Anfangswert, bis Sie den Endwert separat bearbeiten. Neue Streckenlasten beginnen mit −500 N/m, umgerechnet in die eingestellte Einheit.

<span id="help-distributed-load-values"></span>

<figure class="spandraft-dialog"><img src="../../assets/screenshots/dialog-streckenlast.png" alt="Dialog Streckenlast"></figure>
