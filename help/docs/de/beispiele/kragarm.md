# Kragarm

Ein Balken ist an einem Ende eingespannt und trägt über die ganze Länge eine Streckenlast und sein Eigengewicht. Das Beispiel zeigt, wie sich beide Streckenlasten addieren, wie die Einspannung Kraft und Moment aufnimmt und wie die Einbaulage desselben Querschnitts die Ergebnisse verändert.

[Beispieldatei herunterladen](../assets/examples/kragarm.spandraft)

| Eingabe | Wert |
| --- | --- |
| Balken | *L* = 1 500 mm, ein Abschnitt |
| Querschnitt | Rechteck 40 × 80 mm, Einbaulage 0° |
| Werkstoff | S235JR |
| Lager | Einspannung A bei 0 |
| Lasten | Streckenlast q1 = −2 000 N/m über die ganze Länge, [Eigengewicht](../modell/lasten/eigengewicht.md) *g* = −246 N/m |

Die folgende Aufnahme zeigt das unveränderte Beispiel mit der Einbaulage 0°.

<figure class="spandraft-window"><a href="../assets/screenshots/kragarm-einbaulage-0.png"><img src="../assets/screenshots/kragarm-einbaulage-0.png" alt="Kragarm bei 0° Einbaulage mit Kennwerten, Reaktionen und Diagrammen"></a></figure>

## Was das Beispiel zeigt { #was-das-beispiel-zeigt }

Die Streckenlast q1 und das Eigengewicht *g* wirken beide nach unten und überlagern sich zu einer konstanten Gesamtlast von rund 2 246 N/m. Am freien Ende ergibt sich eine Durchbiegung von etwa 3,97 mm. Die Einspannung hält den Balken mit einer vertikalen Reaktion von rund 3 370 N und einem Einspannmoment von rund 2 527 N·m.

Die Kennwerte fallen je nach Einbaulage unterschiedlich aus:

- **Durchbiegung** beschreibt, wie weit sich der freie Endquerschnitt verschiebt. Bei gekoppelter Biegung kommen vertikaler und seitlicher Anteil zusammen.
- **Biegespannung** entsteht an der Außenkontur des Querschnitts. Ihre Verteilung hängt davon ab, welche Querschnittsseite in der Biegebene liegt.
- Der **Sicherheitsfaktor** vergleicht die maßgebende Biegespannung mit der Festigkeit von S235JR. Wie SpanDraft dabei rundet und bei welchen Anzeigen Schranken erscheinen, steht unter [Spannung und Sicherheit](../ergebnisse/spannung-sicherheit.md#sicherheitsfaktor).

## Einbaulage ausprobieren: 0°, 45° und 90° { #einbaulage-experiment }

Bei diesem Experiment bleiben Länge, Querschnitt, Werkstoff, Lager und Lasten unverändert. Geändert wird ausschließlich die **Einbaulage** des einen Abschnitts. Die gebündelte Beispieldatei bleibt dabei unverändert; experimentiert wird im geöffneten Projekt.

So gehen Sie vor:

1. Öffnen Sie das Beispiel und wechseln Sie mit dem Stift im Bereich **Modell** oder mit **Datei › Balkenabschnitte …** in die Abschnittsbearbeitung.
2. Stellen Sie in der Zeile **Einbaulage** mit einer Voreinstellung **0°** oder **90°** ein. Für **45°** wählen Sie **Anderer Winkel …** und tragen im Feld **Einbauwinkel** den Wert `45` ein. Wie die Eingabe funktioniert, steht unter [Einbaulage ändern](../modell/einbaulage.md#einbaulage-aendern).
3. Bestätigen Sie mit **Übernehmen**. Die Ergebnisse werden sofort für die neue Lage berechnet.
4. Vergleichen Sie die Kennwerte und Diagramme. Für die nächste Variante öffnen Sie die Abschnittsbearbeitung erneut und stellen die nächste Einbaulage ein. Speichern Sie das geänderte Projekt nicht in die mitgelieferte Beispieldatei.

### 0° und 90°: entkoppelt, aber unterschiedlich steif { #entkoppelt }

Das Ausgangsbild oben zeigt **0°**: Die längere Querschnittsseite von 80 mm steht vertikal. Die Biegung bleibt rein vertikal; ein Umschalter **Ergebnisebene** erscheint nicht. Die Durchbiegung beträgt etwa **3,97 mm**, die maximale Biegespannung **59,2 MPa** und der Sicherheitsfaktor **3,96**.

Bei **90°** steht die längere Seite horizontal und die kürzere Seite von 40 mm vertikal. Auch diese Lage ist entkoppelt: Es entsteht keine seitliche Durchbiegung, und der Umschalter **Ergebnisebene** fehlt weiterhin. Der Querschnitt ist in vertikaler Richtung nun aber wesentlich weicher. Sie lesen eine Durchbiegung von etwa **15,9 mm** und eine maximale Biegespannung von **118 MPa**; der Sicherheitsfaktor beträgt **1,98**.

<figure class="spandraft-window"><a href="../assets/screenshots/kragarm-einbaulage-90.png"><img src="../assets/screenshots/kragarm-einbaulage-90.png" alt="Kragarm bei 90° Einbaulage: rein vertikale, wesentlich größere Durchbiegung"></a></figure>

**Merke:** Eine Drehung von 0° auf 90° verändert die Steifigkeit deutlich, koppelt die Biegung aber nicht. Bei beiden Lagen wirkt die Last nur in einer Biegerichtung.

### 45°: gekoppelt mit seitlicher Auslenkung { #gekoppelt }

Stellen Sie nun **45°** ein. Jetzt liegt der Querschnitt schräg zu den globalen Biegerichtungen. Eine vertikale Last erzeugt zusätzlich eine seitliche Durchbiegung. Deshalb erscheint der Umschalter **Ergebnisebene** mit **Vertikal (x-z)**, **Seitlich (x-y)** und **Kombiniert**.

<figure class="spandraft-window"><a href="../assets/screenshots/kragarm-einbaulage-45.png"><img src="../assets/screenshots/kragarm-einbaulage-45.png" alt="Kragarm bei 45° Einbaulage mit Ergebnisebene, gekoppelter Biegung und höherer Biegespannung"></a></figure>

In der vertikalen Ansicht beträgt die Durchbiegung *w*<sub>z</sub> am freien Ende etwa −9,92 mm. Die **kombinierte** Durchbiegung ist mit etwa **11,6 mm** größer, weil der seitliche Anteil hinzukommt. Die maximale Biegespannung steigt auf **126 MPa**, der Sicherheitsfaktor sinkt auf **1,87**.

Damit zeigt das Experiment zwei verschiedene Wirkungen:

- Die größte Durchbiegung tritt bei **90°** auf. Die höchste Biegespannung entsteht dagegen bei **45°**, obwohl diese Lage steifer ist als 90°. Eine größere Durchbiegung bedeutet also nicht automatisch eine höhere Spannung.
- Seitliche Ergebnisse erscheinen nur bei **45°**. Dort ist die Biegung gekoppelt; 0° und 90° bleiben entkoppelt. Eine Drehung allein ist kein ausreichender Grund für die Erwartung gekoppelter Biegung.

Wie Sie die Ergebnisebene und die **Probe** zum Vergleich nutzen, steht unter [Diagramme und Probe](../ergebnisse/diagramme.md#ergebnisebene). Die Bewertung der angezeigten Spannung und des Sicherheitsfaktors erläutert [Spannung und Sicherheit](../ergebnisse/spannung-sicherheit.md#kennwerte).

## Weitere Experimente { #weitere-experimente }

- **Eigengewicht** in der Werkzeugleiste aus- und wieder einschalten: Einspannmoment und Durchbiegung werden um gut zehn Prozent kleiner. Die genaue Wirkung des Schalters steht bei [Eigengewicht](../modell/lasten/eigengewicht.md).
- Das Eigengewicht über *g* in der Skizze oder im Bereich **Modell** ausblenden: Die Ergebnisse bleiben gleich, nur die Darstellung ändert sich.
- Die Einspannung durch ein Festlager ersetzen: Der Balken kann sich dann um das Lager drehen. SpanDraft meldet **Modell nicht stabil**; die [Lagerung](../ergebnisse/berechnung.md#stabilitaet) ist nicht ausreichend gehalten.
