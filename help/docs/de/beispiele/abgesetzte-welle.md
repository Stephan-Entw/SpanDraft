# Abgesetzte Welle

Eine Welle aus drei Abschnitten liegt auf zwei Lagern: dünne Lagersitze mit Ø 30 mm an den Enden und ein dickerer Mittelteil mit Ø 40 mm. Das Beispiel zeigt Abschnitte mit eigenem Querschnitt und wie SpanDraft den maßgebenden Abschnitt bestimmt.

[Beispieldatei herunterladen](../assets/examples/abgesetzte-welle.spandraft)

<figure class="spandraft-sketch"><a href="../assets/screenshots/beispiel-welle.png"><img src="../assets/screenshots/beispiel-welle.png" alt="Welle mit Absätzen bei 100 und 300 mm und Punktkraft bei 150 mm"></a></figure>

| Eingabe | Wert |
| --- | --- |
| Abschnitte | Ø 30 mm, 100 mm lang · Ø 40 mm, 200 mm lang · Ø 30 mm, 100 mm lang |
| Werkstoff | 42CrMo4 +QT in allen Abschnitten |
| Lager | Festlager A bei 0, Loslager B bei 400 mm |
| Last | Punktkraft F1 = −5 000 N bei 150 mm, ohne Eigengewicht |

## Was das Beispiel zeigt

Das größte Biegemoment liegt unter der Kraft im dicken Abschnitt 2. Maßgebend ist trotzdem der dünne Abschnitt 1: Am Absatz bei 100 mm hat der dünne Abschnitt das kleinere Widerstandsmoment. Dort ergibt sich trotz des kleineren Moments die höchste Nennspannung. Siehe [Abschnittsvergleich](../ergebnisse/kennwerte.md).

!!! warning "Kerbwirkung am Absatz"

    SpanDraft rechnet die Nennspannung *σ* = *M* / *W* des Abschnitts. Am Absatz kommt im realen Bauteil eine Kerbspannung hinzu, die vom Übergangsradius abhängt. Sie ist nicht Teil der Berechnung.

## Zum Ausprobieren

- In den [Balkenabschnitten](../modell/balken-abschnitte.md) den Durchmesser von Abschnitt 1 auf 36 mm erhöhen: Der maßgebende Abschnitt wechselt zu Abschnitt 2 unter der Kraft. Dessen Spannung beträgt rund 74,6 MPa, in Abschnitt 1 sind es nur noch 68,2 MPa.
- Im Ausgangsmodell F1 auf Abschnitt 2 beziehen. Der Abstand zum Absatz beträgt 50 mm. Verlängern Sie Abschnitt 1 um 20 mm. Die Kraft wandert auf 170 mm. Prüfen Sie vor der Änderung auch die [Endbindung](../modell/positionen.md) des rechten Lagers.
