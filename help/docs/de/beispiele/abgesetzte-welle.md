# Abgesetzte Welle

Eine Welle aus drei Abschnitten liegt auf zwei Lagern: dünne Lagersitze mit Ø 30 mm an den Enden und ein dickerer Mittelteil mit Ø 40 mm. Das Beispiel zeigt Abschnitte mit eigenem Querschnitt und wie SpanDraft den maßgebenden Abschnitt bestimmt.

[Beispieldatei herunterladen](../assets/examples/abgesetzte-welle.spandraft)

<figure class="spandraft-window"><a href="../assets/screenshots/beispiel-welle.png"><img src="../assets/screenshots/beispiel-welle.png" alt="Beispiel Abgesetzte Welle in SpanDraft"></a></figure>

| Eingabe | Wert |
| --- | --- |
| Abschnitte | Ø 30 mm, 100 mm lang · Ø 40 mm, 200 mm lang · Ø 30 mm, 100 mm lang |
| Werkstoff | 42CrMo4 +QT in allen Abschnitten |
| Lager | Festlager A bei 0, Loslager B bei 400 mm |
| Last | Punktkraft F1 = −5 000 N bei 150 mm, ohne Eigengewicht |

## Was das Beispiel zeigt

Das größte Biegemoment liegt unter der Kraft im dicken Abschnitt 2. Maßgebend ist trotzdem der dünne Abschnitt 1: Am Absatz bei 100 mm hat der dünne Abschnitt das kleinere Widerstandsmoment. Dort ergibt sich trotz des kleineren Moments die höchste Nennspannung. Siehe [Spannung und Sicherheit](../ergebnisse/spannung-sicherheit.md).

!!! warning "Kerbwirkung am Absatz"

    SpanDraft rechnet die Nennspannung *σ* = *M* / *W* des Abschnitts. Am Absatz kommt im realen Bauteil eine Kerbspannung hinzu, die vom Übergangsradius abhängt. Sie ist nicht Teil der Berechnung.

## Zum Ausprobieren

- In den [Projekteigenschaften](../projekt/projekt-erstellen-bearbeiten.md#projekteigenschaften) den Durchmesser von Abschnitt 1 auf 35 mm erhöhen: Der maßgebende Abschnitt wechselt.
