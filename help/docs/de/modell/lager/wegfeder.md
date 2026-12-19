# Wegfeder

<span id="help-tool-translational-spring"></span>

Die Wegfeder hält die Querverschiebung elastisch und die Längsverschiebung starr. Die Drehung bleibt frei. Für Position und Lagertyp gilt der [gemeinsame Lagerdialog](../skizze.md#lager).

<figure class="spandraft-sketch"><img src="../../assets/screenshots/skizze-wegfeder.png" alt="Wegfeder A in der Skizze"></figure>

<span id="help-spring-stiffness"></span>

Für *k* erwartet der Dialog eine positive Federsteifigkeit als Kraft pro Länge. Die Eingabeeinheit steht am Feld und folgt den [Einstellungen](../../einstellungen.md#einheiten). Für eine starre Querabstützung wählen Sie je nach gewünschter Längsbindung ein Festlager oder Loslager.

<figure class="spandraft-dialog"><img src="../../assets/screenshots/dialog-wegfeder.png" alt="Lagerdialog einer Wegfeder"></figure>

## Wegfeder und Drehfeder an derselben Stelle { #mit-drehfeder }

Eine Wegfeder und eine [Drehfeder](drehfeder.md) ohne **Starr in w** dürfen sich eine Position teilen. SpanDraft rechnet beide als ein Lager mit elastischer Quer- und Drehabstützung. Unter **Modell** lassen sich die beiden Federn einzeln öffnen und ändern. In der Reaktionstabelle teilen sie sich eine Zeile, zum Beispiel *A + B*.

Ist **Starr in w** an der Drehfeder eingeschaltet, müssen Sie es vor dem Ergänzen einer Wegfeder an dieser Stelle ausschalten. Wenn bereits eine Wegfeder vorhanden ist, bietet der Drehfederdialog die Option nicht an.

[Federreaktionen im Ergebnis ablesen](../../ergebnisse/reaktionen.md)
