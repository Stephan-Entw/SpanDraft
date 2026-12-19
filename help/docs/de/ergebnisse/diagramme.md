# Diagramme

Unter der Skizze zeigt SpanDraft drei Diagramme: Durchbiegung, Querkraft und Biegemoment entlang des Balkens. Die *x*-Achse entspricht der Skizze; Einheiten und Zahlendarstellung folgen den [Einstellungen](../einstellungen.md). Die **Probe** liest einzelne Werte an einer gewählten Stelle. Diagramme und Probe zeigen stets dieselbe **Ergebnisebene**.

## Ergebnisebene { #ergebnisebene }

<span id="help-result-plane"></span>

Die Ergebnisebene bestimmt, welche Größen Diagramme und Probe anzeigen:

| Ergebnisebene | Diagramme | Werte der Probe | Bedeutung und Vorzeichen |
|---|---|---|---|
| **Vertikal (x-z)** | *w*<sub>z</sub>, *V*<sub>z</sub>, *M*<sub>y</sub> | *w*<sub>z</sub>, *ψ*<sub>z</sub>, *V*<sub>z</sub>, *M*<sub>y</sub> | *w*<sub>z</sub> nach oben positiv; *V*<sub>z</sub> am linken Schnittufer nach oben und am rechten nach unten positiv; *M*<sub>y</sub> bei sagender Biegung positiv. |
| **Seitlich (x-y)** | *w*<sub>y</sub>, *V*<sub>y</sub>, *M*<sub>z</sub> | *w*<sub>y</sub>, *ψ*<sub>y</sub>, *V*<sub>y</sub>, *M*<sub>z</sub> | *w*<sub>y</sub> in positiver globaler *y*-Richtung; *V*<sub>y</sub> und *M*<sub>z</sub> sind die seitlichen Komponenten. |
| **Kombiniert** | \|*w*\|, \|*V*\|, \|*M*\| | \|*w*\|, \|*V*\|, \|*M*\|; kein Drehwinkel | Nichtnegativer Betrag der resultierenden Größe aus vertikalem und seitlichem Anteil an derselben Stelle. |

*ψ*<sub>z</sub> und *ψ*<sub>y</sub> sind Biegedrehwinkel, also die Neigung der Biegelinie in der jeweiligen Ebene. Sie sind keine Torsion.

Der Umschalter **Ergebnisebene** erscheint, wenn mindestens einer der drei lateralen Verläufe – *w*<sub>y</sub>, *V*<sub>y</sub> oder *M*<sub>z</sub> – nicht nachweislich überall null ist. Fehlt er bei vorhandenen Ergebnissen, sind alle drei nachweislich null. Umgekehrt kann er auch erscheinen, wenn laterale Werte sehr klein oder in der Anzeige auf null gerundet sind; die bloße Anzeige entscheidet nicht über seine Sichtbarkeit.

Ein Ebenenwechsel ist eine reine Ansichtsänderung: Es wird nicht neu gerechnet, Kennwerte und Reaktionen bleiben unverändert. Das Umschalten auf **Kombiniert** zeigt statt der vorzeichenbehafteten Komponenten die Beträge. Die Aufnahme zeigt den gekoppelten Kragarm bei 45°.

<figure class="spandraft-window"><img src="../assets/screenshots/diagramme-kombiniert.png" alt="Gezielter Ausschnitt der Diagramme des Kragarms bei 45°: Ergebnisebene Kombiniert mit den Betragsverläufen für Durchbiegung, Querkraft und Biegemoment"></figure>

## Sprünge und Gelenke { #sprungstellen }

**Abschnittsgrenzen** markiert SpanDraft durch gestrichelte Linien. Dort ändern sich Querschnitt, Werkstoff oder Einbaulage; ohne gleichzeitig wirkende Last oder Reaktion laufen die Verläufe stetig darüber hinweg. **Sprünge** entstehen durch diskrete Einwirkungen:

| Auslöser | Wirkung im Diagramm |
|---|---|
| **Punktkraft** | *V*<sub>z</sub> springt. *M*<sub>y</sub> erhält einen Knick, also eine geänderte Steigung, springt aber nicht. |
| **Äußeres Moment** | *M*<sub>y</sub> springt; *V*<sub>z</sub> bleibt stetig. |
| **Lagerreaktion** | Eine Querkraftreaktion lässt *V*<sub>z</sub> springen, eine Momentenreaktion *M*<sub>y</sub>. Wirkt nur eine von beiden, bleibt die andere Größe stetig. |
| **Beginn oder Ende einer Streckenlast** | Ändert nur die Steigung von *V*<sub>z</sub> und *M*<sub>y</sub>; der Wert springt dort nicht. |

Ein **Gelenk** ist eine Momentenfreigabe und keine zusätzliche Last. Es setzt das vertikale Biegemoment *M*<sub>y</sub> an dieser Stelle auf null. Die Durchbiegung bleibt stetig; der Biegedrehwinkel *ψ*<sub>z</sub> kann links und rechts verschieden sein, muss aber nicht springen. Die Verläufe von *w*, *V*<sub>z</sub> und *M*<sub>y</sub> werden allein durch das Gelenk nicht sprunghaft. Springt *V*<sub>z</sub> an einem Gelenk, liegt das an einer dort ebenfalls wirkenden Punktkraft oder Lagerreaktion.

### Minimum, Maximum und Nullverlauf { #extrema }

| Darstellung | Extremwertmarker |
|---|---|
| **Vertikal** und **Seitlich** | Größter und kleinster Wert mit *min =* und *max =*. Bei einem konstanten Verlauf steht ein gemeinsames *min = max =*. |
| **Kombiniert** | Ausschließlich *max =*, auch bei einem konstanten Betragsverlauf. Ein mathematisches Minimum existiert, wird aber nicht markiert. |

Bei Nullen sind drei Fälle zu unterscheiden:

- Eine **einzelne Nullstelle** liegt vor, wenn der Verlauf die Nulllinie berührt oder schneidet und davor oder dahinter ungleich null ist.
- Ein **auf null gerundeter** Wert kann tatsächlich sehr klein und von null verschieden sein. Berechnete Ergebnisse tragen kein ≈-Zeichen.
- Ein **nachgewiesener Nullverlauf** bedeutet: Das Feld ist über die gesamte Balkenlänge null. Bei Querkraft und Biegemoment ersetzt dann eine Meldung das Diagramm, zum Beispiel *Keine vertikale Querkraft über die gesamte Balkenlänge*. Dieses Diagramm hat weder Kurve noch Extremwertmarker. Durchbiegungsdiagramme werden nicht durch eine solche Meldung ersetzt.

<span id="probe"></span>

[Mit der Probe Werte an einer Stelle ablesen](probe.md#probe)
