# Drehfeder

<span id="help-tool-rotational-spring"></span>

Die Drehfeder hält die Drehung elastisch und die Längsverschiebung starr. Für Position und Lagertyp gilt der [gemeinsame Lagerdialog](../skizze.md#lager).

<figure class="spandraft-sketch"><img src="../../assets/screenshots/skizze-drehfeder.png" alt="Drehfeder A in der Skizze"></figure>

<span id="help-rotation-stiffness"></span>

Im Drehfederdialog geben Sie *k*<sub>θ</sub> als positives Moment pro Winkel ein, beispielsweise in N·m/rad. Das Reaktionsmoment wirkt der Drehung entgegen. **Starr in w** hält zusätzlich die Querverschiebung starr. Ohne diese Option bleibt die Querverschiebung frei, sofern kein anderes Lager sie hält.

<figure class="spandraft-dialog"><img src="../../assets/screenshots/dialog-drehfeder.png" alt="Lagerdialog einer Drehfeder"></figure>

Die Option steht zur Verfügung, solange keine [Wegfeder an derselben Stelle](wegfeder.md#mit-drehfeder) liegt. Am Ort eines [Gelenks](gelenk.md#gleiche-stelle) ist die Drehfeder unzulässig. Soll die Drehung und auch die Querverschiebung starr gehalten werden, verwenden Sie eine Einspannung.

[Federreaktionen im Ergebnis ablesen](../../ergebnisse/reaktionen.md)
