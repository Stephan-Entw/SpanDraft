# Einfeldträger

Ein Balken liegt auf einem Festlager und einem Loslager und trägt in der Mitte eine Punktkraft. Am symmetrischen Modell lassen sich die Vorzeichen der Ergebnisse und die beiden Seiten des Querkraftsprungs mit der Probe vergleichen.

[Beispieldatei herunterladen](../assets/examples/einfeldtraeger.spandraft)

<figure class="spandraft-sketch"><a href="../assets/screenshots/einfeld-skizze.png"><img src="../assets/screenshots/einfeld-skizze.png" alt="Beispiel Einfeldträger in SpanDraft"></a></figure>

| Eingabe | Wert |
| --- | --- |
| Balken | *L* = 2 000 mm, ein Abschnitt |
| Querschnitt | Rechteck 40 × 80 mm, Einbaulage 0° |
| Werkstoff | S235JR |
| Lager | Festlager A bei 0, Loslager B bei 2 000 mm |
| Last | Punktkraft F1 = −1 000 N bei 1 000 mm |

## Die Rechnung kontrollieren

Beim [Nachbauen](../projekt/projekt-erstellen-bearbeiten.md) bleibt das Eigengewicht ausgeschaltet. Beide Lager tragen je 500 N nach oben. Unter der Kraft erreicht das Biegemoment 500 N·m.

Fixieren Sie die [Probe](../ergebnisse/probe.md#sprung) bei *x* = 1 000 mm. Die Querkraft beträgt links +500 N und rechts −500 N. Die Differenz von −1 000 N entspricht der Punktkraft. Das Moment hat an dieser Stelle nur einen Wert.

## Zum Ausprobieren

- Das Vorzeichen von F1 mit **±** umkehren: Durchbiegung, Querkraft und Biegemoment wechseln ihr Vorzeichen, die Reaktionen auch. Siehe [Punktkraft](../modell/lasten/punktkraft.md).
- Das Loslager B auf 1 500 mm ziehen und die Position bestätigen: Der Balken kragt rechts aus, die Reaktion in A wird kleiner.
