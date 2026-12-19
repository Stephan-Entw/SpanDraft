# Diagramme und Probe

Unter der Skizze zeigt SpanDraft den Verlauf von Durchbiegung, Querkraft und Biegemoment entlang des Balkens. Die Diagramme verwenden dieselbe *x*-Achse wie die Skizze. Die Einheiten stehen in der Überschrift und folgen den [Einstellungen](../einstellungen.md).

Die **Probe** liest einzelne Werte an einer Stelle ab. Welche Größen erscheinen, richtet sich nach der gewählten **Ergebnisebene**.

## Ergebnisebene { #ergebnisebene }

<span id="help-result-plane"></span>

Bei gerader, rein vertikaler Biegung zeigt der Editor die drei Diagramme der *x*-*z*-Ebene. Entstehen laterale Anteile – etwa durch eine gekoppelte [Einbaulage](../modell/einbaulage.md#kopplung) –, erscheint über den Diagrammen der Umschalter **Ergebnisebene**.

| Ergebnisebene | Diagramme | Inhalt |
|---|---|---|
| **Vertikal (x-z)** | Durchbiegung *w*<sub>z</sub>, Querkraft *V*<sub>z</sub>, Biegemoment *M*<sub>y</sub> | Komponenten der vertikalen Biegung; Standardansicht |
| **Seitlich (x-y)** | Durchbiegung *w*<sub>y</sub>, Querkraft *V*<sub>y</sub>, Biegemoment *M*<sub>z</sub> | Komponenten der seitlichen Biegung |
| **Kombiniert** | \|*w*\|, \|*V*\|, \|*M*\| | Beträge aus vertikalem und seitlichem Anteil an derselben Stelle |

Der Umschalter erscheint nur, wenn laterale Verschiebung, laterale Querkraft oder seitliches Moment nicht nachweislich verschwinden. Fehlt er – wie bei rein vertikaler Biegung –, bleiben die Diagramme in der vertikalen Ebene; die Überschriften nennen weiterhin die Komponenten *w*<sub>z</sub>, *V*<sub>z</sub> und *M*<sub>y</sub>.

Die Ergebnisebene ist eine reine Ansicht. Ein Wechsel löst keine neue Berechnung aus, ändert nicht die Kennwerte und lässt die Reaktionen unverändert. Diagramme und Probe wechseln gemeinsam in die gewählte Ansicht.

Die Abbildung zeigt die abgesetzte Welle. Ihre Kreisquerschnitte sind gleichwertig, und die Last wirkt rein vertikal; deshalb erscheint hier kein Umschalter.

<figure class="spandraft-window"><a href="../assets/screenshots/diagramme.png"><img src="../assets/screenshots/diagramme.png" alt="Skizze und die drei vertikalen Diagramme der abgesetzten Welle"></a></figure>

Beim gekoppelten [Kragarm bei 45°](../beispiele/kragarm.md#einbaulage-experiment) zeigt **Kombiniert** dagegen die resultierende Durchbiegung aus vertikalem und seitlichem Anteil. Die kombinierte Darstellung verwendet nur einen Maximummarker.

<figure class="spandraft-window"><a href="../assets/screenshots/diagramme-kombiniert.png"><img src="../assets/screenshots/diagramme-kombiniert.png" alt="Kombinierte Diagramme des Kragarms bei 45° mit den Beträgen von Durchbiegung, Querkraft und Biegemoment"></a></figure>

## Diagramme lesen { #lesen }

- **Durchbiegung:** In der vertikalen Ebene ist *w*<sub>z</sub> nach oben positiv. Die seitliche Komponente *w*<sub>y</sub> bezieht sich auf die positive globale *y*-Richtung. In der kombinierten Ebene wird der Betrag der Verschiebung dargestellt.
- **Querkraft:** *V*<sub>z</sub> gehört zur vertikalen, *V*<sub>y</sub> zur seitlichen Biegung. In der vertikalen Ebene ist die Querkraft am linken Schnittufer nach oben und am rechten nach unten positiv. An einer Punktkraft springt sie; an einem Moment oder einem Gelenk bleibt sie – außer bei einem dort ebenfalls angreifenden Last- oder Lageranteil – stetig.
- **Biegemoment:** *M*<sub>y</sub> ist das vertikale Biegemoment und bei sagender Biegung positiv. *M*<sub>z</sub> ist das seitliche Biegemoment. Das innere Biegemoment ist nicht mit dem Vorzeichen eines eingegebenen äußeren Moments zu verwechseln. Bei einer Punktkraft knickt der Momentenverlauf, bei einem äußeren Moment springt er; an einem Gelenk ist das freigegebene *M*<sub>y</sub> null.

In der vertikalen Ebene lautet die Gleichgewichtsbeziehung zwischen den Verläufen d*M*<sub>y</sub>/d*x* = *V*<sub>z</sub>. Für die kombinierten Beträge gilt diese einfache Ableitung nicht. Die Vorzeichen der vertikalen Schnittgrößen zeigt die folgende Abbildung.

![Positive Schnittgrößen am freigeschnittenen Balken](../assets/schnittgroessen-positiv.svg)

Bei mehreren Abschnitten kennzeichnen gestrichelte Linien die Abschnittsgrenzen. Der Verlauf wird dort nicht unterbrochen; erst ein Sprung durch eine Last, ein Lager oder eine Momentenfreigabe verändert den Wert.

### Minimum, Maximum und Nullverlauf { #extrema }

In den Komponentenebenen markiert SpanDraft den größten und den kleinsten Wert mit *min =* und *max =*. Bei einem konstanten Verlauf steht ein gemeinsames *min = max =*. Die kombinierte Darstellung zeigt nur das Maximum; ein Minimum des Betrags gibt es dort nicht.

Ist ein Verlauf über die gesamte Balkenlänge nachweislich null, ersetzt eine kurze Meldung das jeweilige Diagramm, zum Beispiel **Keine vertikale Querkraft über die gesamte Balkenlänge**. Dieses Diagramm hat dann keine Extremwertmarker. Ein berechneter Wert von null wird weiterhin als Null angezeigt; die Meldung erscheint nur für den nachgewiesenen Nullverlauf.

## Probe verwenden { #probe }

<span id="help-tool-result-probe"></span>

Mit der **Probe** lesen Sie Ergebnisse an einer einzelnen Stelle ab:

1. Aktivieren Sie das Werkzeug **Probe** in der Werkzeugleiste, sobald Ergebnisse vorliegen.
2. Fahren Sie über die Skizze. Die Probe folgt der Maus und zeigt die Werte an der nächstgelegenen Raster- oder Einrastposition.
3. Ein Klick an der gewünschten Stelle hält die Probe fest. Ein weiterer Klick löst die Fixierung wieder.

Die Probe rastet an Balkenenden, Elementen und Abschnittsgrenzen ein. Dazwischen verwendet sie ein Raster, das zur Balkenlänge und zur angezeigten Längeneinheit passt. Welche Werte sie zeigt, hängt von der Ergebnisebene ab:

| Ergebnisebene | Werte der Probe |
|---|---|
| **Vertikal (x-z)** | Durchbiegung *w*<sub>z</sub>, Drehwinkel *ψ*<sub>z</sub>, Querkraft *V*<sub>z</sub>, Biegemoment *M*<sub>y</sub> |
| **Seitlich (x-y)** | Durchbiegung *w*<sub>y</sub>, Drehwinkel *ψ*<sub>y</sub>, Querkraft *V*<sub>y</sub>, Biegemoment *M*<sub>z</sub> |
| **Kombiniert** | Beträge \|*w*\|, \|*V*\| und \|*M*\|; kein Drehwinkel |

An einer Sprungstelle kann die Probe zwei Werte anzeigen. Unter einer Punktkraft ist zum Beispiel *V*<sub>z</sub>− der Wert unmittelbar links und *V*<sub>z</sub>+ der Wert unmittelbar rechts der Kraft. Unterscheiden sich die gerundeten Anzeigewerte nicht, fasst SpanDraft sie zu einem Wert zusammen. Die zugrunde liegenden Vorzeichen und Gleichgewichte erläutert die technische Dokumentation zu [Lasten, Lagern und Schnittgrößen](https://spandraft.com/de/technik/lasten-lager-schnittgroessen/).

Die folgende Aufnahme zeigt die festgehaltene Probe im Beispiel [Einfeldträger](../beispiele/einfeldtraeger.md) bei *x* = 500 mm in der vertikalen Ebene.

<figure class="spandraft-window"><a href="../assets/screenshots/probe.png"><img src="../assets/screenshots/probe.png" alt="Probe bei x = 500 mm im Beispiel Einfeldträger mit vertikalen Ergebniswerten"></a></figure>
