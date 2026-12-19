# Biegespannung und Sicherheitsfaktor

<span id="kennwerte"></span><span id="spannungsfrei"></span>

Für jeden Abschnitt vergleicht SpanDraft die größte Biegespannung mit der Festigkeit des dort verwendeten Werkstoffs. Der [Abschnittsvergleich](kennwerte.md) zeigt, welcher Abschnitt für den gesamten Balken maßgebend ist.

## Sicherheitsfaktor verstehen { #sicherheitsfaktor }

<span id="help-safety-factor"></span>

Der **Sicherheitsfaktor** setzt den Festigkeitskennwert ins Verhältnis zum maßgebenden Betrag der elastischen Biegespannung:

*S* = *R* / *σ*<sub>m</sub>

Dabei ist *R* die Streckgrenze *R*<sub>e</sub> oder die 0,2-%-Dehngrenze *R*<sub>p0,2</sub>, je nach [Festigkeitskennwert des Werkstoffs](../bibliotheken/werkstoffkennwerte.md#kennwerttyp). *σ*<sub>m</sub> ist der größte maßgebende Spannungsbetrag im Abschnitt; Zug- und Druckspannung sind gleichrangig. Für geometrische Querschnitte verwendet SpanDraft eine konservativ nach oben abgesicherte Spannung. Der angezeigte Sicherheitsfaktor wird nach unten gerundet, damit er keinen zu günstigen Wert vermittelt. Ein kleinerer Wert bedeutet geringeren Abstand zum hinterlegten Festigkeitskennwert; er ist kein Maß für eine vollständige Bauteilsicherheit.

Ein Sicherheitsfaktor von **∞** erscheint nur, wenn im Berechnungsmodell nachweislich keine Biegespannung auftritt. Ein auf null gerundeter Wert genügt dafür nicht.

## Was bedeuten ≤ und ≥? { #schranken }

Bei geometrischen Querschnitten zeigt SpanDraft in Einzelfällen nur eine Grenze an. **≤ 120 MPa** bedeutet, dass die Biegespannung im Modell höchstens 120 MPa beträgt. **≥ 1,25** bedeutet, dass der Sicherheitsfaktor mindestens 1,25 beträgt.

Bei **≥ 0,999** bleibt offen, ob der Sicherheitsfaktor 1 erreicht. Der angezeigte Wert allein belegt keine Unterschreitung.

## Berechnungsgrenzen { #geltungsbereich }

!!! warning "Kein vollständiger Festigkeitsnachweis"
    Auch ein Sicherheitsfaktor über 1 belegt nur, dass die berechnete elastische Biegespannung unter dem hinterlegten Festigkeitskennwert liegt.

**Welche Einflüsse bleiben offen?** Schubspannungen, Kerbwirkung und örtliche Spannungsspitzen an der Lasteinleitung sind gesondert zu beurteilen. Das gilt auch für Stabilität, Ermüdung, Verschleiß und die Sicherheitsbeiwerte der jeweiligen Norm.

**Torsion.** Greift eine Last außerhalb des Schubmittelpunkts an, kann sie den Balken zusätzlich verdrehen. SpanDraft berechnet weder die Lage des Schubmittelpunkts noch die Spannungen aus dieser Verdrehung.

**Abweichungen am realen Bauteil.** Die Ergebnisse gelten für die eingegebenen Werte und die idealisierte Geometrie. Werkstoffstreuung, Eigenspannungen, Fertigungsabweichungen, Schädigungen und eine abweichende Lastverteilung können die tatsächliche Beanspruchung und Tragfähigkeit verändern.

SpanDraft berücksichtigt bei geometrischen Querschnitten beide Biegerichtungen und die definierte Profilform. Bei manuell eingegebenen Querschnittswerten bleiben die Biegerichtungen entkoppelt.

Weitere Einzelheiten finden Sie unter [Rechenmodell und Annahmen](https://spandraft.com/de/technik/rechenmodell-und-annahmen/).
