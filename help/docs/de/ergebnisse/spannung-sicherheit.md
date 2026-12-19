# Spannung und Sicherheit

Der Bereich **Ergebnisse** fasst die Beanspruchung des Balkens in den **Kennwerten** zusammen. Bei mehreren Abschnitten zeigt er zunächst das Ergebnis des sicherheitsmaßgebenden Abschnitts; die übrigen Abschnitte lassen sich darunter aufklappen.

## Kennwerte lesen { #kennwerte }

Die folgende Aufnahme zeigt die Kennwerte der [abgesetzten Welle](../beispiele/abgesetzte-welle.md). Der dünne Abschnitt 1 ist maßgebend, obwohl das größte Biegemoment im dickeren Abschnitt 2 liegt.

<figure class="spandraft-dialog"><img src="../assets/screenshots/kennwerte.png" alt="Kennwerte der abgesetzten Welle mit dem maßgebenden Abschnitt 1"></figure>

| Kennwert | Bedeutung |
|---|---|
| **Max. Durchbiegung** | Größter resultierender Betrag der Verschiebung quer zum Balken. Bei rein vertikaler Biegung entspricht er dem Betrag von *w*<sub>z</sub>. Bei gekoppelter Biegung werden vertikale und seitliche Verschiebung an derselben Stelle gemeinsam betrachtet. |
| **Max. Biegemoment** | Größter resultierender Betrag aus vertikalem und seitlichem Biegemoment an derselben Stelle. Bei rein vertikaler Biegung entspricht er dem Betrag von *M*<sub>y</sub>. |
| **Maßgebender Abschnitt** | Bei mehreren Abschnitten der Abschnitt mit dem kleinsten Sicherheitsfaktor. Die Zeile erscheint nur, wenn mindestens ein Abschnitt eine von null verschiedene Spannung hat. |
| **Max. Biegespannung** | Größte elastische Biegespannung im angezeigten Abschnitt. Oben steht der Wert des sicherheitsmaßgebenden Abschnitts; das ist nicht automatisch die größte Spannung über alle Abschnitte. |
| **Sicherheitsfaktor** | Verhältnis des Festigkeitskennwerts zur maßgebenden elastischen Biegespannung des angezeigten Abschnitts. |

Die drei Diagramme und die Probe zeigen je nach gewählter [Ergebnisebene](diagramme.md#ergebnisebene) die vertikale, die seitliche oder die kombinierte Ansicht. Die Kennwerte bleiben davon unabhängig: **Max. Durchbiegung** und **Max. Biegemoment** sind stets Resultierende. Ein Vorzeichen lässt sich daraus nicht ablesen; dafür dienen die Komponenten in Diagramm und Probe.

## Spannung bei verschiedenen Querschnittsarten { #spannung }

Die Biegespannung ist eine Normalspannung an der Außenkontur des Querschnitts. Ihre Verteilung hängt vom Werkstoff, vom Momentenverlauf und von der Steifigkeit des Querschnitts in beiden Biegerichtungen ab.

- **Geometrische Querschnitte:** SpanDraft berechnet die Spannung an der tatsächlichen Außenkontur mit dem vollständigen, um die [Einbaulage](../modell/einbaulage.md#kopplung) gedrehten Querschnittstensor. Bei gekoppelter Biegung wirken vertikaler und seitlicher Anteil zusammen. Deshalb lässt sich die größte Spannung nicht allgemein mit einer einzigen Formel *M* / *W* aus dem vertikalen Moment bestimmen. Die Zug- und Druckseiten werden getrennt ausgewertet.
- **Manuelle Querschnitte:** Für [benutzerdefinierte Werte](../modell/querschnitt.md#benutzerdefiniert) gilt die entkoppelte Idealisierung. Die gewählte Achse trägt die vertikale Biegung; je Achse ist ein Widerstandsmoment *W* hinterlegt, und *W*<sup>+</sup> = *W*<sup>−</sup> = *W*. Die seitliche Durchbiegung bleibt null. Ein manuelles Segment ist nicht mit einer koppelnden geometrischen Einbaulage kombinierbar.

Die ausführliche Berechnung von Spannungen und Nachweisen steht in der technischen Dokumentation; für die Bedienung genügt: **Die Einbaulage und der Werkstoff bestimmen, welche Spannung welcher Abschnitt tatsächlich aufnimmt.**

## Sicherheitsfaktor { #sicherheitsfaktor }

<span id="help-safety-factor"></span>

Der **Sicherheitsfaktor** vergleicht den Festigkeitskennwert des Werkstoffs mit der elastischen Biegespannung:

*S* = *R* / *σ*

Dabei ist *R* die Streckgrenze *R*<sub>e</sub> oder die 0,2-%-Dehngrenze *R*<sub>p0,2</sub>, je nach [Festigkeitskennwert des Werkstoffs](../modell/werkstoff.md#kennwerttyp), und *σ* die maßgebende elastische Biegespannung. Für geometrische Querschnitte verwendet SpanDraft eine konservativ nach oben abgesicherte Spannung. Der angezeigte Sicherheitsfaktor wird nach unten gerundet, damit die Anzeige keinen zu günstigen Wert vermittelt.

Ein Sicherheitsfaktor von ∞ erscheint nur, wenn nachgewiesen ist, dass keine Biegespannung auftritt. Ein berechneter Näherungswert von null genügt dafür nicht.

## Mehrere Abschnitte { #mehrere-abschnitte }

Jeder Abschnitt wird mit seinem eigenen Querschnitt, seiner Einbaulage, seinem Werkstoff und seiner Festigkeit bewertet. Der **maßgebende Abschnitt** ist der Abschnitt mit dem kleinsten Sicherheitsfaktor. Ein Abschnitt mit höherer Spannung kann einen größeren Sicherheitsfaktor haben, wenn sein Werkstoff fester ist. Umgekehrt kann ein Abschnitt mit kleinerem Moment maßgebend sein, weil sein Widerstandsmoment geringer ist.

Oben in den Kennwerten stehen Spannung und Sicherheitsfaktor dieses maßgebenden Abschnitts. Die anfangs eingeklappte Gruppe **Weitere Abschnitte** enthält die Ergebnisse der übrigen Abschnitte in Balkenreihenfolge. Klappen Sie sie auf, um die Spannung und den Sicherheitsfaktor jedes Abschnitts zu vergleichen. Die Überschrift **Max. Biegespannung** im oberen Block meint den Höchstwert innerhalb des dort angezeigten Abschnitts – nicht ohne Weiteres den globalen Höchstwert über alle Abschnitte.

### Spannungsfreie Mehrsegmentmodelle { #spannungsfrei }

Kann in allen Abschnitten nachgewiesenermaßen keine Biegespannung auftreten, entfällt die Zeile **Maßgebender Abschnitt**. Oberhalb der Detailansicht stehen dann null und ∞. Die Gruppe heißt in diesem Fall **Abschnitte** und enthält **alle** Abschnitte, also auch den ersten. Die sonst übliche Einteilung in einen maßgebenden Abschnitt oben und die übrigen darunter gilt hier nicht.

## Schrankenzeichen ≤ und ≥ { #schranken }

Bei geometrischen Querschnitten kann die lokale Genauigkeit eines Abschnitts für die Spannungsanzeige nicht ausreichen. SpanDraft zeigt dann bewusst eine abgesicherte Grenze statt einer vorgetäuschten Präzision:

- **≤ vor der Spannung** kennzeichnet eine zertifizierte obere Spannungsgrenze. Die tatsächliche Spannung liegt nicht darüber.
- **≥ vor dem Sicherheitsfaktor** kennzeichnet eine konservative untere Grenze. Der tatsächliche Sicherheitsfaktor liegt nicht darunter. Das Zeichen erscheint auch, wenn der berechnete Faktor an die Grenzen der Zahlendarstellung stößt.

Die Schranken sind kein Eingabefehler. Ein Tooltip an der Zeile und die Annahmen im Bericht erklären die Kennzeichnung. Für die Beurteilung ist die angezeigte Grenze maßgeblich: Eine Spannung von *≤ 120 MPa* ist keine Aussage, dass genau 120 MPa vorliegen.

## Geltungsbereich { #geltungsbereich }

Der Sicherheitsfaktor vergleicht die elastische Biegespannung mit dem hinterlegten Festigkeitskennwert. Auch ein Wert über 1 ist **kein vollständiger Festigkeitsnachweis**. Schubspannungen, Kerbwirkung an Absätzen oder Bohrungen, örtliche Spannungsspitzen, Stabilität, Ermüdung, Verschleiß und die vorgeschriebenen Sicherheitsbeiwerte eines normgerechten Nachweises müssen gesondert beurteilt werden. Lasten werden idealisiert im Schubmittelpunkt angesetzt; Torsion bleibt außer Betracht.
