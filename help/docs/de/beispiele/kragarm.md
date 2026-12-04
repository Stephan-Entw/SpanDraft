# Kragarm

Ein Balken ist an einem Ende eingespannt und trägt über die ganze Länge eine Streckenlast und sein Eigengewicht. Das Beispiel zeigt, wie sich die beiden Streckenlasten addieren und wie die Einspannung Kraft und Moment aufnimmt.

[Beispieldatei herunterladen](../assets/examples/kragarm.spandraft)

<figure class="spandraft-window"><a href="../assets/screenshots/beispiel-kragarm.png"><img src="../assets/screenshots/beispiel-kragarm.png" alt="Beispiel Kragarm in SpanDraft"></a></figure>

| Eingabe | Wert |
| --- | --- |
| Balken | *L* = 1 500 mm, ein Abschnitt |
| Querschnitt | Rechteck 40 × 80 mm, Biegeachse y-y |
| Werkstoff | S235JR |
| Lager | Einspannung A bei 0 |
| Lasten | Streckenlast q1 = −2 000 N/m über die ganze Länge, [Eigengewicht](../modell/lasten/eigengewicht.md) *g* = −246 N/m |

## Zum Ausprobieren

- **Eigengewicht** in der Werkzeugleiste ausschalten: Einspannmoment und Durchbiegung werden um gut zehn Prozent kleiner.
- Das Eigengewicht über *g* ausblenden: Die Ergebnisse bleiben gleich, siehe [Eigengewicht](../modell/lasten/eigengewicht.md#anzeigen).
- Die Einspannung durch ein Festlager ersetzen: Der Balken ist nicht mehr [ausreichend gelagert](../ergebnisse/berechnung.md#stabilitaet).
