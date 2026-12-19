# Reaktionen und Gelenkgrößen

Unter **Ergebnisse** stehen die Kräfte und Momente, mit denen die Lager auf den Balken wirken. Die Spaltenüberschriften zeigen, welches Achsensystem gilt.

## Kräfte und Momente zuordnen

In der gemeinsamen Tabelle **Reaktionen** zeigt *R*<sub>x</sub> nach rechts, *R*<sub>y</sub> nach oben. Ein positives *M* wirkt gegen den Uhrzeigersinn.

Bei **Reaktionskräfte** ist *R*<sub>z</sub> die vertikale Reaktion. Die zusätzliche Tabelle **Reaktionsmomente** erscheint nur, wenn mindestens ein Lager ein Moment aufnehmen kann.

<figure class="spandraft-detail" style="--screenshot-width: 16rem"><img src="../assets/screenshots/reaktionen.png" alt="Einspannung A mit vertikaler Reaktionskraft und Moment um y"></figure>

| Richtung | Reaktionskraft | Reaktionsmoment zur Biegung |
| --- | --- | --- |
| Längs | *R*<sub>x</sub> | – |
| Vertikal | *R*<sub>z</sub> | *M*<sub>y</sub> |
| Seitlich | *R*<sub>y</sub> | *M*<sub>z</sub> |

!!! note "Ein leeres Feld ist keine Null"

    Ein leeres Feld oder ein Strich bedeutet, dass das Lager die betreffende Reaktionskomponente nicht aufnehmen kann. Kann das Lager diese Reaktion aufnehmen, wird auch ein berechneter Wert von null angezeigt.

Für ein [Federpaar an derselben Position](../modell/lager/wegfeder.md#mit-drehfeder) steht eine gemeinsame Zeile in der Tabelle.

## Gelenkgrößen { #ergebnis }

Unter **Ergebnisse** und im [Bericht](../bericht.md) stehen die Drehwinkel links (−) und rechts (+) vom Gelenk. Je nach Achsenbezeichnung heißen sie *θ* oder *ψ*<sub>z</sub>. Für die Querkraft steht entsprechend *V* oder *V*<sub>z</sub>. Greift am Gelenk eine Punktkraft an, kann die Tabelle zwei Querkräfte zeigen. Sie gelten unmittelbar links und rechts der Kraft.

[Gelenk platzieren und mit Lagern kombinieren](../modell/lager/gelenk.md#gleiche-stelle)
