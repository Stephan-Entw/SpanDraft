# Kennwerte und Abschnittsvergleich

Welcher Abschnitt am stärksten ausgenutzt ist, erkennen Sie am **kleinsten Sicherheitsfaktor**. Öffnen Sie in **Ergebnisse** die Gruppe **Weitere Abschnitte**, um die Werte entlang des Balkens zu vergleichen.

## Kennwerte lesen { #kennwerte }

Im Beispiel besteht Abschnitt 1 aus S235JR (Ø 40 mm, Streckgrenze 235 MPa). Die beiden dünneren Abschnitte bestehen aus 42CrMo4 +QT (Ø 30 mm, Festigkeitskennwert 650 MPa).

<figure class="spandraft-detail" style="--screenshot-width: 16rem"><img src="../assets/screenshots/kennwerte.png" alt="Kennwerte mit geöffneter Gruppe Weitere Abschnitte: maßgebend ist Abschnitt 1 mit 47,7 MPa und Sicherheitsfaktor 4,92; Abschnitt 2 hat 75,5 MPa und 8,61, Abschnitt 3 hat 37,7 MPa und 17,2"></figure>

Abschnitt 2 erreicht mit 75,5 MPa die höchste Biegespannung. Sein Werkstoff hält aber mehr aus. Deshalb liegt sein Sicherheitsfaktor bei 8,61. Bei Abschnitt 1 reichen bereits 47,7 MPa für den kleinsten Faktor von **4,92**. Genau diese Spannung steht oben in der Übersicht.

| Anzeige | Bedeutung |
|---|---|
| **Max. Durchbiegung** | Größte resultierende Durchbiegung am gesamten Balken. |
| **Max. Biegemoment** | Größtes resultierendes Biegemoment am gesamten Balken. |
| **Maßgebender Abschnitt** | Abschnitt mit dem kleinsten Sicherheitsfaktor. |
| **Max. Biegespannung** | Größter Spannungsbetrag im angezeigten Abschnitt. |
| **Sicherheitsfaktor** | Festigkeitskennwert des Abschnitts geteilt durch seinen größten Spannungsbetrag. |

Für die beiden globalen Maxima kombiniert SpanDraft die vertikalen und seitlichen Anteile jeweils an derselben Stelle. Die globalen Beträge bleiben beim Wechsel der [Ergebnisebene](diagramme.md) gleich. Die Positionen der beiden Maxima stehen im [Bericht](../bericht.md).

## Warum fehlt der maßgebende Abschnitt? { #spannungsfrei }

Sind alle Abschnitte nachweislich spannungsfrei, zeigt SpanDraft die Spannung 0 und den Sicherheitsfaktor ∞. In diesem Fall stehen alle Abschnitte gemeinsam unter **Abschnitte**.

[Was bedeuten ≤ und ≥ beim Sicherheitsfaktor und bei der Spannung?](spannung-sicherheit.md#schranken)

[Beispiel Abgesetzte Welle – warum Momentenmaximum und Spannungsmaximum an verschiedenen Stellen liegen](../beispiele/abgesetzte-welle.md)
