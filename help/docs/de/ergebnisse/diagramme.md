# Diagramme

Unter der Skizze zeigt SpanDraft drei Diagramme: Durchbiegung, Querkraft und Biegemoment entlang des Balkens. Die *x*-Achse entspricht der Skizze; Einheiten und Zahlendarstellung folgen den [Einstellungen](../einstellungen.md). Die **Probe** liest einzelne Werte an einer gewählten Stelle. Diagramme und Probe zeigen stets dieselbe **Ergebnisebene**.

## Ergebnisebene { #ergebnisebene }

<span id="help-result-plane"></span>

**Vertikal** zeigt die Biegung in der *x-z*-Ebene. Durchbiegung nach oben und ein sagendes Biegemoment sind positiv. Positive Querkraft wirkt am linken Schnittufer nach oben und am rechten nach unten.

**Seitlich** zeigt die Biegung in der *x-y*-Ebene. Positive Durchbiegung weist in Richtung +*y*. Der [Kragarm bei 45°](../beispiele/kragarm.md#einbaulage-experiment) zeigt, wie eine vertikale Last seitliche Verformung erzeugt.

**Kombiniert** zeigt für jede Stelle den Betrag aus beiden Komponenten. Um die Richtung zu prüfen, wechseln Sie zurück in die einzelne Ebene. Die [Probe](probe.md#werte) bleibt an derselben Stelle. Kennwerte und Reaktionen ändern sich beim Umschalten nicht.

**Kein Umschalter sichtbar?** Dann sind bei vorliegenden Ergebnissen alle drei seitlichen Verläufe über die gesamte Länge null. Sehr kleine Werte können dagegen gerundet als null erscheinen und trotzdem die Ebenenauswahl ermöglichen.

<figure class="spandraft-window"><img src="../assets/screenshots/diagramme-kombiniert.png" alt="Kragarm bei 45° mit kombinierter Durchbiegung von maximal 11,6 mm"></figure>

## Sprünge und Gelenke { #sprungstellen }

**Abschnittsgrenzen** markiert SpanDraft durch gestrichelte Linien. Dort ändern sich Querschnitt, Werkstoff oder Einbaulage; ohne gleichzeitig wirkende Last oder Reaktion laufen die Verläufe stetig darüber hinweg. **Sprünge** entstehen durch diskrete Einwirkungen:

| Auslöser | Wirkung im Diagramm |
|---|---|
| **Punktkraft** | *V*<sub>z</sub> springt. *M*<sub>y</sub> erhält einen Knick, also eine geänderte Steigung, springt aber nicht. |
| **Äußeres Moment** | *M*<sub>y</sub> springt; *V*<sub>z</sub> bleibt stetig. |
| **Lagerreaktion** | Eine Querkraftreaktion lässt *V*<sub>z</sub> springen, eine Momentenreaktion *M*<sub>y</sub>. Wirkt nur eine von beiden, bleibt die andere Größe stetig. |
| **Beginn oder Ende einer Streckenlast** | Beide Verläufe bleiben stetig. Ändert sich die Last sprunghaft, ändern sich die Steigung der Querkraft und die Krümmung des Momentenverlaufs. |

Ein **Gelenk** ist eine Momentenfreigabe und keine zusätzliche Last. Es setzt das vertikale Biegemoment *M*<sub>y</sub> an dieser Stelle auf null. Die Durchbiegung bleibt stetig; der Biegedrehwinkel *ψ*<sub>z</sub> kann links und rechts verschieden sein, muss aber nicht springen. Die Verläufe von *w*, *V*<sub>z</sub> und *M*<sub>y</sub> werden allein durch das Gelenk nicht sprunghaft. Springt *V*<sub>z</sub> an einem Gelenk, liegt das an einer dort ebenfalls wirkenden Punktkraft oder Lagerreaktion.

## Minimum, Maximum und Nullverlauf { #extrema }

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
