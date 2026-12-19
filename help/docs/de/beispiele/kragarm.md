# Kragarm

Ein Balken ist an einem Ende eingespannt und trägt über die ganze Länge eine Streckenlast und sein Eigengewicht. Am Beispiel können Sie die Lastüberlagerung, die Lagerreaktionen und den Einfluss der Einbaulage praktisch kennenlernen.

[Beispieldatei herunterladen](../assets/examples/kragarm.spandraft)

## Ausgangsmodell bei 0° { #ausgangsmodell }

| Eingabe | Wert |
|---|---|
| Balken | *L* = 1 500 mm, ein Abschnitt |
| Querschnitt | Rechteck 40 × 80 mm, Einbaulage 0° |
| Werkstoff | S235JR |
| Lager | Einspannung A bei 0 |
| Lasten | Streckenlast q1 = −2 000 N/m über die ganze Länge, [Eigengewicht](../modell/lasten/eigengewicht.md) *g* = −246 N/m |

Die folgende Aufnahme zeigt das unveränderte Beispiel mit der Einbaulage 0°.

<figure class="spandraft-window"><a href="../assets/screenshots/kragarm-einbaulage-0.png"><img src="../assets/screenshots/kragarm-einbaulage-0.png" alt="Kragarm bei 0° Einbaulage mit Kennwerten, Reaktionen und vertikalen Diagrammen"></a></figure>

Die Streckenlast q1 und das Eigengewicht *g* wirken beide nach unten. Zusammen ergeben sie eine konstante Streckenlast von rund 2 246 N/m. Damit trägt die Einspannung eine vertikale Reaktion von rund 3 370 N; das Einspannmoment beträgt rund 2 527 N·m. Der freie Endquerschnitt biegt sich betragsmäßig um etwa 3,97 mm nach unten durch. Die größte Biegespannung im Abschnitt beträgt 59,2 MPa, der Sicherheitsfaktor 3,96. Wie die angezeigten Werte zu beurteilen sind, steht unter [Spannung und Sicherheit](../ergebnisse/spannung-sicherheit.md#kennwerte).

## Experiment: Einbaulage verändern { #einbaulage-experiment }

Jetzt wird nur die **Einbaulage** des einen Abschnitts geändert. Länge, Querschnittsgeometrie, Werkstoff, Lager und Lasten bleiben unverändert. Die gebündelte Beispieldatei bleibt ebenfalls unverändert; experimentiert wird im geöffneten Projekt.

So gehen Sie vor:

1. Öffnen Sie das Beispiel und wechseln Sie mit dem Stift im Bereich **Modell** oder mit **Datei › Balkenabschnitte …** in die Abschnittsbearbeitung.
2. Stellen Sie in der Zeile **Einbaulage** die Voreinstellung **0°** oder **90°** ein. Für **45°** wählen Sie **Anderer Winkel …** und tragen im Feld **Einbauwinkel** den Wert `45` ein. Die Winkelkonvention und die Bedienung erklärt [Einbaulage](../modell/einbaulage.md) im Abschnitt [Einbaulage ändern](../modell/einbaulage.md#einbaulage-aendern).
3. Bestätigen Sie mit **Übernehmen**. Die Ergebnisse werden sofort für die neue Lage berechnet.
4. Vergleichen Sie Kennwerte, Diagramme und bei Bedarf die **Probe**. Für die nächste Lage öffnen Sie die Abschnittsbearbeitung erneut. Speichern Sie experimentelle Änderungen nicht in die mitgelieferte Beispieldatei.

### Ergebnisse der drei Lagen { #ergebnistabelle }

Die folgende Übersicht stellt die angezeigten Werte bei sonst gleichen Bedingungen gegenüber. Durchbiegungen sind am freien Ende mit Vorzeichen angegeben; negative Werte zeigen nach unten. Der Betrag \|*w*\| ist stets positiv.

| Größe | 0° | 45° | 90° |
|---|---:|---:|---:|
| Biegung | entkoppelt | gekoppelt | entkoppelt |
| Umschalter **Ergebnisebene** | fehlt | vorhanden | fehlt |
| Vertikale Durchbiegung *w*<sub>z</sub> | −3,97 mm | −9,92 mm | −15,9 mm |
| Resultierender Betrag \|*w*\| | 3,97 mm | 11,6 mm | 15,9 mm |
| **Max. Biegespannung** | 59,2 MPa | 126 MPa | 118 MPa |
| **Sicherheitsfaktor** | 3,96 | 1,87 | 1,98 |

### 0° und 90°: entkoppelt, aber unterschiedlich steif { #entkoppelt }

Bei **0°** steht die längere Querschnittsseite von 80 mm vertikal. Die Last biegt den Balken nur in der vertikalen Ebene; laterale Werte sind null, und der Umschalter **Ergebnisebene** fehlt.

Bei **90°** steht die längere Seite horizontal und die kürzere Seite von 40 mm vertikal. Auch diese Lage ist entkoppelt: Es entsteht keine seitliche Durchbiegung, und der Umschalter fehlt weiterhin. Der Querschnitt ist in vertikaler Richtung jetzt jedoch wesentlich weicher. Die Durchbiegung steigt auf etwa das Vierfache. Die Biegespannung verdoppelt sich etwa, weil nur noch die kleinere Querschnittshöhe zur Verfügung steht.

<figure class="spandraft-window"><a href="../assets/screenshots/kragarm-einbaulage-90.png"><img src="../assets/screenshots/kragarm-einbaulage-90.png" alt="Kragarm bei 90° Einbaulage mit rein vertikaler, deutlich größerer Durchbiegung"></a></figure>

**Merke:** Die Drehung von 0° auf 90° verändert die Steifigkeit deutlich, koppelt die Biegung aber nicht. Bei beiden Lagen bleibt die Last rein vertikal.

### 45°: gekoppelt mit seitlicher Auslenkung { #gekoppelt }

Bei **45°** liegt das Rechteck schräg zu den beiden Biegerichtungen. Die vertikale Last erzeugt deshalb zusätzlich eine seitliche Verschiebung. Der Umschalter **Ergebnisebene** erscheint mit **Vertikal (x-z)**, **Seitlich (x-y)** und **Kombiniert**.

<figure class="spandraft-window"><a href="../assets/screenshots/kragarm-einbaulage-45.png"><img src="../assets/screenshots/kragarm-einbaulage-45.png" alt="Kragarm bei 45° Einbaulage mit Ergebnisebene und gekoppelter Biegung"></a></figure>

In der vertikalen Ansicht beträgt die Durchbiegung *w*<sub>z</sub> am freien Ende etwa −9,92 mm. Die kombinierte Durchbiegung ist mit etwa **11,6 mm** größer als der vertikale Anteil allein, weil der seitliche Anteil hinzukommt. Die größte Biegespannung im Abschnitt liegt bei **126 MPa**, der Sicherheitsfaktor bei **1,87**.

### Was der Vergleich zeigt { #vergleich }

- Innerhalb der drei untersuchten Lagen tritt die größte Durchbiegung bei **90°** auf. Die höchste Biegespannung entsteht bei **45°** – obwohl die kombinierte Durchbiegung dort mit 11,6 mm kleiner ist als bei 90° mit 15,9 mm. Eine größere Durchbiegung bedeutet also nicht automatisch eine höhere Spannung.
- Laterale Ergebnisse erscheinen in diesem Experiment nur bei **45°**. Dort ist die Biegung gekoppelt; bei 0° und 90° bleibt sie entkoppelt. Eine Drehung allein ist kein Grund für gekoppelte Biegung.
- Die Aussage zur höchsten Biegespannung gilt **nur für die drei untersuchten Einbaulagen**. Sie ist kein Maximum über alle Winkel. Bei gleicher Belastung und linear-elastischer Rechnung liegt der maximale Spannungsbetrag dieses Rechtecks theoretisch bei etwa 63,4° und rund 132,4 MPa.

Wie Sie die Ansichten wechseln und einzelne Werte mit der **Probe** prüfen, steht unter [Diagramme und Probe](../ergebnisse/diagramme.md#ergebnisebene). Die Einordnung von Spannung, Sicherheitsfaktor und Schranken erklärt [Spannung und Sicherheit](../ergebnisse/spannung-sicherheit.md#sicherheitsfaktor).

## Weitere Experimente { #weitere-experimente }

- **Eigengewicht ausschalten:** Klicken Sie in der Werkzeugleiste auf **Eigengewicht**. Dann wirkt nur noch q1 = −2 000 N/m. Das Einspannmoment sinkt von rund 2 527 auf 2 250 N·m, die Durchbiegung von 3,97 auf 3,53 mm – jeweils etwa 11 % weniger. Schalten Sie **Eigengewicht** wieder ein, kehren die Ergebnisse zum Ausgangsmodell zurück.
- **Eigengewicht nur ausblenden:** Wählen Sie *g* in der Skizze oder im Bereich **Modell** und blenden Sie es aus. Die Ergebnisse bleiben gleich; nur die Darstellung in Skizze und Bericht ändert sich.
- **Einspannung durch ein Festlager ersetzen:** Der Balken kann sich dann um das Lager drehen. SpanDraft meldet **Modell nicht stabil**; die [Lagerung](../ergebnisse/berechnung.md#stabilitaet) ist nicht ausreichend gehalten.
