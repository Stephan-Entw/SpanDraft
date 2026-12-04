# Reaktionen

Die Tabelle **Reaktionen** in der Projektübersicht nennt für jedes Lager die Kräfte und Momente, mit denen es den Balken hält.

<figure class="spandraft-dialog"><img src="../assets/screenshots/reaktionen.png" alt="Reaktionen der Einspannung A im Beispiel Kragarm"></figure>

| Spalte | Bedeutung |
| --- | --- |
| ***R*<sub>x</sub>** | Kraft längs der Balkenachse, positiv nach rechts. |
| ***R*<sub>y</sub>** | Kraft quer zur Balkenachse, positiv nach oben. |
| ***M*** | Moment, positiv gegen den Uhrzeigersinn. |

!!! note "Ein leeres Feld ist keine Null"

    Ein leeres Feld bedeutet, dass das Lager die betreffende Reaktionskomponente nicht aufnehmen kann. Kann das Lager diese Reaktion aufnehmen, wird auch ein berechneter Wert von null angezeigt.

Für ein [Federpaar an derselben Position](../modell/lager/wegfeder.md#mit-drehfeder) steht eine gemeinsame Zeile in der Tabelle. Drehwinkel und Querkraft an einer inneren Momentenfreigabe finden Sie unter [Gelenkgrößen](../modell/lager/gelenk.md#ergebnis).
