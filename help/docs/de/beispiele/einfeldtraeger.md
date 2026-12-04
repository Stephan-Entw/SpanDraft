# Einfeldträger

Ein Balken liegt auf einem Festlager und einem Loslager und trägt in der Mitte eine Punktkraft. Am symmetrischen Modell lassen sich die Vorzeichen der Ergebnisse und die beiden Seiten des Querkraftsprungs mit der Probe vergleichen.

[Beispieldatei herunterladen](../assets/examples/einfeldtraeger.spandraft)

<figure class="spandraft-window"><a href="../assets/screenshots/fenster.png"><img src="../assets/screenshots/fenster.png" alt="Beispiel Einfeldträger in SpanDraft"></a></figure>

| Eingabe | Wert |
| --- | --- |
| Balken | *L* = 2 000 mm, ein Abschnitt |
| Querschnitt | Rechteck 40 × 80 mm, Biegeachse y-y |
| Werkstoff | S235JR |
| Lager | Festlager A bei 0, Loslager B bei 2 000 mm |
| Last | Punktkraft F1 = −1 000 N bei 1 000 mm |

## Zum Ausprobieren

- Das Vorzeichen von F1 mit **±** umkehren: Durchbiegung, Querkraft und Biegemoment wechseln ihr Vorzeichen, die Reaktionen auch. Siehe [Punktkraft](../modell/lasten/punktkraft.md).
- Das Loslager B auf 1 500 mm ziehen und die Position bestätigen: Der Balken kragt rechts aus, die Reaktion in A wird kleiner.
- Mit der [Probe](../ergebnisse/diagramme.md#probe) die Werte unter der Kraft ablesen.
