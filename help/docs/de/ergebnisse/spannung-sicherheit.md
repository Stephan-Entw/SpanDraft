# Spannung und Sicherheit

Der Bereich **Ergebnisse** zeigt zwei Arten von Kennwerten: globale Maxima für den gesamten Balken sowie Biegespannung und Sicherheitsfaktor für jeden Abschnitt. Die globalen Werte für Durchbiegung und Biegemoment gelten nicht für einen einzelnen Abschnitt und dürfen nicht mit dessen Biegespannung oder Sicherheitsfaktor verwechselt werden.

## Kennwerte lesen { #kennwerte }

Das Bild zeigt ein Vergleichsmodell aus drei Abschnitten: Abschnitt 1 ist Ø 40 mm aus S235JR, die Abschnitte 2 und 3 sind Ø 30 mm aus dem festeren 42CrMo4 +QT. Am freien Ende greift *F*1 = −1 kN an; die Gruppe **Weitere Abschnitte** ist geöffnet.

<figure class="spandraft-detail" style="--screenshot-width: 23rem"><img src="../assets/screenshots/kennwerte.png" alt="Kennwerte mit geöffneter Gruppe Weitere Abschnitte: maßgebend ist Abschnitt 1 mit 47,7 MPa und Sicherheitsfaktor 4,92; Abschnitt 2 hat 75,5 MPa und 8,61, Abschnitt 3 hat 37,7 MPa und 17,2"></figure>

Im Bild steht Abschnitt 1 oben, weil sein Sicherheitsfaktor 4,92 der kleinste ist. Abschnitt 2 hat mit 75,5 MPa die höchste Biegespannung, ist wegen des festeren Werkstoffs mit 8,61 aber weniger ausgenutzt. Die Beschriftung **Max. Biegespannung** meint im oberen Block daher nur den Höchstwert innerhalb des dort gezeigten, sicherheitsmaßgebenden Abschnitts.

| Anzeige | Bezieht sich auf | Bedeutung |
|---|---|---|
| **Max. Durchbiegung** | gesamten Balken | Größter resultierender Betrag der Verschiebung quer zum Balken. Bei gekoppelter Biegung werden vertikaler und seitlicher Anteil an derselben Stelle gemeinsam betrachtet. |
| **Max. Biegemoment** | gesamten Balken | Größter resultierender Betrag aus vertikalem und seitlichem Biegemoment an derselben Stelle. |
| **Maßgebender Abschnitt** | Abschnittsvergleich | Abschnitt mit dem kleinsten Sicherheitsfaktor. Diese Zeile fehlt, wenn alle Abschnitte nachweislich spannungsfrei sind. |
| **Max. Biegespannung** | jeweils angezeigten Abschnitt | Größter Betrag der elastischen Biegespannung innerhalb dieses Abschnitts. Oben steht der Wert des sicherheitsmaßgebenden Abschnitts, nicht automatisch der höchste Wert aller Abschnitte. |
| **Sicherheitsfaktor** | jeweils angezeigten Abschnitt | Verhältnis des Festigkeitskennwerts zum maßgebenden Spannungsbetrag dieses Abschnitts. |

Die beiden globalen Werte sind vorzeichenlose Resultierende. Die gewählte Ergebnisebene ändert sie nicht. Jeder Abschnitt wird mit seinem Querschnitt, seiner Einbaulage, seinem Werkstoff und dessen Festigkeit bewertet. Die anfangs eingeklappte Gruppe **Weitere Abschnitte** enthält die übrigen Abschnitte in Balkenreihenfolge; klappen Sie sie zum Vergleich auf.

## Sicherheitsfaktor verstehen { #sicherheitsfaktor }

<span id="help-safety-factor"></span>

Der **Sicherheitsfaktor** setzt den Festigkeitskennwert ins Verhältnis zum maßgebenden Betrag der elastischen Biegespannung:

*S* = *R* / *σ*<sub>m</sub>

Dabei ist *R* die Streckgrenze *R*<sub>e</sub> oder die 0,2-%-Dehngrenze *R*<sub>p0,2</sub>, je nach [Festigkeitskennwert des Werkstoffs](../modell/werkstoff.md#kennwerttyp). *σ*<sub>m</sub> ist der größte maßgebende Spannungsbetrag im Abschnitt; Zug- und Druckspannung sind gleichrangig. Für geometrische Querschnitte verwendet SpanDraft eine konservativ nach oben abgesicherte Spannung. Der angezeigte Sicherheitsfaktor wird nach unten gerundet, damit er keinen zu günstigen Wert vermittelt. Ein kleinerer Wert bedeutet geringeren Abstand zum hinterlegten Festigkeitskennwert; er ist kein Maß für eine vollständige Bauteilsicherheit.

Ein Sicherheitsfaktor von **∞** erscheint nur, wenn im Berechnungsmodell nachweislich keine Biegespannung auftritt. Ein auf null gerundeter Wert genügt dafür nicht.

## Spannungsfreie Mehrsegmentmodelle { #spannungsfrei }

Sind in **allen** Abschnitten eines Mehrsegmentmodells nachweislich keine Biegespannungen vorhanden, gibt es keinen maßgebenden Abschnitt. Die Zeile **Maßgebender Abschnitt** fehlt; die Kennwerte zeigen Biegespannung 0 und Sicherheitsfaktor ∞. Die Detailgruppe heißt in diesem Fall **Abschnitte** und enthält **alle** Abschnitte, auch den ersten. Die sonst übliche Einteilung in einen maßgebenden Abschnitt oben und die übrigen darunter gilt dann nicht.

## Schranken interpretieren { #schranken }

Für geometrische Querschnitte prüft SpanDraft, ob der Spannungswert jedes Abschnitts innerhalb der vorgesehenen Toleranz bestätigt werden kann. Reicht das für einen Abschnitt nicht aus, zeigt die App dort eine abgesicherte Grenze statt einer ungesicherten Genauigkeit. Das kann einzelne Abschnitte betreffen, während andere normal angezeigt werden. Die Zeichen **≤** und **≥** sind kein Eingabefehler; Tooltip und Annahmen im Bericht erklären sie.

| Anzeigebeispiel | Bedeutung |
|---|---|
| **≤ 120 MPa** | Obere Grenze für den Betrag der Biegespannung im Berechnungsmodell. Der Modellwert kann darunterliegen; die Anzeige bedeutet nicht, dass genau 120 MPa vorliegen. |
| **≥ 1,25** | Untere Grenze für den Sicherheitsfaktor im Berechnungsmodell. Der Wert kann darüberliegen und ist kein exakter Messwert. |
| **≥ 0,999** | Untere Grenze unter 1: Der Sicherheitsfaktor kann 0,999, aber auch 1 oder größer sein. Die Anzeige belegt **keine tatsächliche Unterschreitung von 1**. |
| **∞** | Nur bei nachweislich verschwindender Biegespannung im Modell, nicht bei einem auf null gerundeten Wert. |

Eine untere Sicherheitsgrenze erscheint, wenn die Spannung des Abschnitts nicht innerhalb der vorgesehenen Toleranz bestätigt werden kann oder der Sicherheitsfaktor an die Grenzen der Zahlendarstellung stößt. Für die Beurteilung ist die angezeigte Grenze maßgeblich: Ein oberer Spannungswert kann überschätzt, eine untere Sicherheitsgrenze unterschätzt sein. Auch ein normal gerundeter Sicherheitsfaktor ohne ≥-Zeichen ist konservativ nach unten gerundet und kein Messwert.

## Berechnungsgrenzen { #geltungsbereich }

!!! warning "Grenzen des Modells und des Sicherheitsfaktors"
    Alle Spannungs- und Sicherheitsaussagen gelten für das **mathematische Berechnungsmodell** mit den gespeicherten Eingaben und der idealisierten Querschnittsgeometrie. Sie garantieren weder messbare Spannungen in einem realen Bauteil noch dessen tatsächliche Sicherheit. Werkstoffstreuung, Eigenspannungen, Fertigungsabweichungen, reale Lastverteilung und Schädigungen sind nicht erfasst.

    Der **Sicherheitsfaktor** vergleicht die elastische Biegespannung mit dem hinterlegten Festigkeitskennwert. Auch ein Wert über 1 ist **kein vollständiger Festigkeitsnachweis**. Schubspannungen, Kerbwirkung, örtliche Spannungsspitzen an Last- und Lasteinleitungsstellen, Stabilität, Ermüdung, Verschleiß und die vorgeschriebenen Sicherheitsbeiwerte eines normgerechten Nachweises sind gesondert zu beurteilen.

    Das Modell erfasst ausschließlich Biegung. Torsion um die Balkenachse und der Schubmittelpunkt werden nicht berechnet. Ein realer Lastangriff außerhalb des Schubmittelpunkts kann das Bauteil zusätzlich verdrillen; diese Torsionsbeanspruchung ist in den angezeigten Biegeergebnissen nicht enthalten.

Bei geometrischen Querschnitten werden die tatsächliche Querschnittsform und beide Biegerichtungen berücksichtigt; bei manuellen Werten gilt die entkoppelte Idealisierung. Spannungsverteilung, Einfluss des Elastizitätsmoduls, Widerstandsmomente und gekoppelte Berechnung erläutert die Website unter [Rechenmodell und Annahmen](https://spandraft.com/de/technik/rechenmodell-und-annahmen/).
