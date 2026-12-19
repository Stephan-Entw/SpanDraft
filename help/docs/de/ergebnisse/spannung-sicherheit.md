# Spannung und Sicherheit

Der Bereich **Ergebnisse** zeigt beim Balken zwei Arten von Kennwerten: globale Maximalwerte für den gesamten Balken und Spannungs- sowie Sicherheitswerte für jeden Abschnitt. Die globale Durchbiegung und das globale Biegemoment dürfen nicht mit der Biegespannung oder dem Sicherheitsfaktor eines einzelnen Abschnitts verwechselt werden.

Bei mehreren Abschnitten zeigt der obere Block zunächst das Spannungs-Sicherheits-Paar des **maßgebenden Abschnitts**; die übrigen Abschnitte lassen sich aufklappen. Das gilt, solange mindestens ein Abschnitt eine von null verschiedene Biegespannung hat. Sind alle Abschnitte nachweislich spannungsfrei, entfällt die Kennzeichnung als maßgebend; die Anzeige folgt dann der Regel für [spannungsfreie Mehrsegmentmodelle](#spannungsfrei).

## Kennwerte lesen { #kennwerte }

Die folgende Aufnahme zeigt die Kennwerte der [abgesetzten Welle](../beispiele/abgesetzte-welle.md). Der dünne Abschnitt 1 ist maßgebend, obwohl das größte Biegemoment im dickeren Abschnitt 2 liegt.

<figure class="spandraft-dialog"><img src="../assets/screenshots/kennwerte.png" alt="Kennwerte der abgesetzten Welle mit dem maßgebenden Abschnitt 1"></figure>

### Globale Balkenkennwerte { #globale-kennwerte }

Diese beiden Werte beziehen sich auf den gesamten Balken:

| Kennwert | Bedeutung |
|---|---|
| **Max. Durchbiegung** | Größter resultierender Betrag der Verschiebung quer zum Balken. Bei rein vertikaler Biegung entspricht er dem Betrag von *w*<sub>z</sub>. Bei gekoppelter Biegung werden vertikale und seitliche Verschiebung an derselben Stelle gemeinsam betrachtet. |
| **Max. Biegemoment** | Größter resultierender Betrag aus vertikalem und seitlichem Biegemoment an derselben Stelle. Bei rein vertikaler Biegung entspricht er dem Betrag von *M*<sub>y</sub>. |

Beide sind Beträge ohne Vorzeichen. Welche Richtung dominiert, zeigen die Komponenten in [Diagrammen und Probe](diagramme.md#ergebnisebene). Die gewählte Ergebnisebene ändert die Kennwerte nicht: Beide bleiben stets Resultierende.

### Abschnittsbezogene Kennwerte { #abschnittsbezogene-kennwerte }

Spannung und Sicherheitsfaktor werden für jeden Abschnitt mit seinem Querschnitt, seiner Einbaulage und seinem Werkstoff gebildet:

| Kennwert | Bedeutung |
|---|---|
| **Maßgebender Abschnitt** | Bei mehreren Abschnitten der Abschnitt mit dem kleinsten Sicherheitsfaktor. Diese Zeile erscheint nur, wenn nicht alle Abschnitte spannungsfrei sind. |
| **Max. Biegespannung** | Größter Betrag der elastischen Biegespannung innerhalb des jeweils angezeigten Abschnitts. Oben steht der Wert des sicherheitsmaßgebenden Abschnitts. Das ist nicht automatisch die höchste Biegespannung über alle Abschnitte. |
| **Sicherheitsfaktor** | Verhältnis des Festigkeitskennwerts zum maßgebenden Spannungsbetrag des jeweils angezeigten Abschnitts. |

Der obere Block ist also nach dem **kleinsten Sicherheitsfaktor** ausgewählt, nicht nach der höchsten Spannung. Ein anderer Abschnitt kann eine höhere Biegespannung haben, ohne oben zu stehen, weil sein Werkstoff fester ist. Die Beschriftung **Max. Biegespannung** meint dort das Maximum innerhalb des angezeigten Abschnitts. Um Abschnitte zu vergleichen, klappen Sie **Weitere Abschnitte** auf.

## Spannung verstehen { #spannung }

Die Biegespannung ist eine Normalspannung längs der Balkenachse. Sie ist über den Querschnitt verteilt und ändert sich mit der Lage der betrachteten Faser. Die Außenkontur ist nicht der Ort, an dem die Spannung „entsteht“: Sie ist der Rand, an dem SpanDraft bei einem geometrischen Querschnitt die extremalen Zug- und Druckspannungen ermittelt.

- **Geometrische Querschnitte:** Die Spannungsverteilung wird mit der tatsächlichen Querschnittsfläche und der Steifigkeit in beiden Biegerichtungen berechnet. Bei einer [gekoppelten Einbaulage](../modell/einbaulage.md#kopplung) wirken vertikaler und seitlicher Momentenanteil zusammen. Deshalb lässt sich der größte Betrag nicht allgemein aus dem vertikalen Moment allein mit einer Formel *M* / *W* bestimmen.
- **Manuelle Querschnitte:** Für [benutzerdefinierte Werte](../modell/querschnitt.md#benutzerdefiniert) gilt die entkoppelte Idealisierung. Die gewählte Achse trägt die vertikale Biegung; je Achse ist ein Widerstandsmoment *W* hinterlegt, und *W*<sup>+</sup> = *W*<sup>−</sup> = *W*. Die seitliche Durchbiegung bleibt null. Ein manuelles Segment lässt sich nicht mit einer koppelnden geometrischen Einbaulage kombinieren.

**Welche Rolle spielt der Werkstoff?** Sind die Schnittgrößen bekannt und ist der Querschnitt homogen sowie linear-elastisch, hängt die Biegespannung nicht unmittelbar vom Elastizitätsmodul *E* ab. Bei gleichem Biegemoment führt ein größeres *E* zu geringerer Krümmung, nicht zu einer unmittelbar kleineren Spannung. Die Spannung folgt aus dem Moment und der Querschnittssteifigkeit. *E* beeinflusst jedoch die Verformung und kann die Schnittgrößen mittelbar verändern – etwa bei statisch unbestimmten Systemen mit zusätzlichen Lagern, Federn oder Abschnitten unterschiedlicher Steifigkeit. Der Festigkeitskennwert des Werkstoffs bestimmt dagegen unmittelbar den [Sicherheitsfaktor](#sicherheitsfaktor).

## Sicherheitsfaktor verstehen { #sicherheitsfaktor }

<span id="help-safety-factor"></span>

Der **Sicherheitsfaktor** setzt den Festigkeitskennwert ins Verhältnis zum maßgebenden Betrag der elastischen Biegespannung:

*S* = *R* / *σ*<sub>m</sub>

Dabei ist *R* die Streckgrenze *R*<sub>e</sub> oder die 0,2-%-Dehngrenze *R*<sub>p0,2</sub>, je nach [Festigkeitskennwert des Werkstoffs](../modell/werkstoff.md#kennwerttyp). *σ*<sub>m</sub> ist der größte maßgebende Spannungsbetrag im Abschnitt – gleichgültig, ob Zug- oder Druckspannung den größeren Betrag hat. Für geometrische Querschnitte verwendet SpanDraft eine konservativ nach oben abgesicherte Spannung. Der angezeigte Sicherheitsfaktor wird nach unten gerundet, damit die Anzeige keinen zu günstigen Wert vermittelt.

Ein Sicherheitsfaktor von ∞ erscheint nur, wenn im Berechnungsmodell nachweislich keine Biegespannung auftritt. Ein Näherungswert von null oder eine auf null gerundete Anzeige genügt dafür nicht.

## Abschnitte vergleichen { #mehrere-abschnitte }

Jeder Abschnitt wird mit seinem eigenen Querschnitt, seiner Einbaulage, seinem Werkstoff und seiner Festigkeit bewertet. Der **maßgebende Abschnitt** hat den kleinsten Sicherheitsfaktor. Ein Abschnitt mit höherer Spannung kann einen größeren Sicherheitsfaktor haben, wenn sein Werkstoff fester ist. Umgekehrt kann ein Abschnitt mit kleinerem Moment maßgebend sein, weil sein Widerstandsmoment geringer ist.

Oben in den Kennwerten stehen Spannung und Sicherheitsfaktor dieses maßgebenden Abschnitts. Die anfangs eingeklappte Gruppe **Weitere Abschnitte** enthält die Ergebnisse der übrigen Abschnitte in Balkenreihenfolge. Klappen Sie sie auf, um Spannung und Sicherheitsfaktor aller Abschnitte zu vergleichen. Die dort angezeigten Spannungswerte sind jeweils der größte Betrag innerhalb des betreffenden Abschnitts.

### Spannungsfreie Mehrsegmentmodelle { #spannungsfrei }

Ist in **allen** Abschnitten nachgewiesenermaßen keine Biegespannung vorhanden, gibt es keinen maßgebenden Abschnitt. Die Zeile **Maßgebender Abschnitt** fehlt dann. Die Spannungs- und Sicherheitsanzeige oberhalb der Detailgruppe zeigt null und ∞.

Die Detailgruppe heißt in diesem Fall **Abschnitte** und enthält **alle** Abschnitte, auch den ersten. Die sonst übliche Einteilung in einen maßgebenden Abschnitt oben und die übrigen darunter gilt für spannungsfreie Mehrsegmentmodelle nicht.

## Schranken interpretieren { #schranken }

Für geometrische Querschnitte prüft SpanDraft, ob der Spannungswert jedes Abschnitts innerhalb der vorgesehenen Toleranz bestätigt werden kann. Reicht das für einen Abschnitt nicht aus, zeigt die App dort keine ungesicherte Genauigkeit vor, sondern eine abgesicherte Grenze. Das kann einzelne Abschnitte betreffen, während andere normal angezeigt werden.

- **≤ vor der Spannung** kennzeichnet eine obere Grenze für den Betrag der Biegespannung im Berechnungsmodell. Der Wert im Berechnungsmodell liegt nicht darüber, kann aber darunterliegen. Eine Anzeige *≤ 120 MPa* besagt daher nicht, dass genau 120 MPa vorliegen.
- **≥ vor dem Sicherheitsfaktor** kennzeichnet eine untere Grenze: Der maßgebende Sicherheitsfaktor des Berechnungsmodells liegt nicht darunter. Das Zeichen erscheint, wenn die Spannung des Abschnitts nicht innerhalb der vorgesehenen Toleranz bestätigt werden kann oder der Sicherheitsfaktor an die Grenzen der Zahlendarstellung stößt.

Eine angezeigte untere Grenze **unter 1** bedeutet nicht, dass der Sicherheitsfaktor tatsächlich unter 1 liegt. **≥ 0,999** sagt beispielsweise nur, dass mindestens 0,999 abgesichert sind; der Wert kann auch 1 oder größer sein. Umgekehrt ist ein normal gerundeter Sicherheitsfaktor ohne ≥-Zeichen ebenfalls eine konservative, nach unten gerundete Angabe und kein exakter Messwert.

Die Schrankenzeichen sind kein Eingabefehler. Der Tooltip an der Zeile und die Annahmen im Bericht erklären sie. Für die Beurteilung ist die angezeigte Grenze maßgeblich: Ein oberer Spannungswert kann überschätzt sein, eine untere Sicherheitsgrenze unterschätzt.

## Berechnungsgrenzen kennen { #geltungsbereich }

Alle Grenzen und Spannungsaussagen gelten für das **mathematische Berechnungsmodell** mit den gespeicherten Eingaben und der idealisierten Querschnittsgeometrie. Sie sind keine Garantie für messbare Spannungen in einem realen Bauteil und keine Zusage einer tatsächlichen Bauteilsicherheit. Werkstoffstreuung, Eigenspannungen, Fertigungsabweichungen, reale Lastverteilung und Schädigungen sind nicht erfasst.

Der Sicherheitsfaktor vergleicht die elastische Biegespannung mit dem hinterlegten Festigkeitskennwert. Auch ein Wert über 1 ist **kein vollständiger Festigkeitsnachweis**. Schubspannungen, Kerbwirkung an Absätzen oder Bohrungen, örtliche Spannungsspitzen an Last- und Lasteinleitungsstellen, Stabilität, Ermüdung, Verschleiß und die vorgeschriebenen Sicherheitsbeiwerte eines normgerechten Nachweises müssen gesondert beurteilt werden.

Das Modell erfasst ausschließlich Biegung. Torsion um die Balkenachse und der Schubmittelpunkt werden nicht berechnet. Ein realer Lastangriff außerhalb des Schubmittelpunkts kann das Bauteil zusätzlich verdrillen; diese Torsionsbeanspruchung ist in den angezeigten Biegeergebnissen nicht enthalten. Die Annahmen im Einzelnen erläutert die Website unter [Rechenmodell und Annahmen](https://spandraft.com/de/technik/rechenmodell-und-annahmen/).
