# Diagramme und Probe

Unter der Skizze zeigt SpanDraft den Verlauf von Durchbiegung, Querkraft und Biegemoment entlang des Balkens. Die Diagramme verwenden dieselbe *x*-Achse wie die Skizze. Die Einheiten stehen in der Überschrift und folgen den [Einstellungen](../einstellungen.md).

Die **Probe** liest einzelne Werte an einer gewählten Stelle ab. Diagramme und Probe zeigen stets dieselbe **Ergebnisebene**.

## Ergebnisebene { #ergebnisebene }

<span id="help-result-plane"></span>

Bei rein vertikaler Biegung zeigt der Editor die drei Diagramme der *x*-*z*-Ebene. Zusätzlich kann er die seitlichen Komponenten und die kombinierten Beträge darstellen:

| Ergebnisebene | Diagramme | Inhalt |
|---|---|---|
| **Vertikal (x-z)** | Durchbiegung *w*<sub>z</sub>, Querkraft *V*<sub>z</sub>, Biegemoment *M*<sub>y</sub> | Komponenten der vertikalen Biegung; Standardansicht |
| **Seitlich (x-y)** | Durchbiegung *w*<sub>y</sub>, Querkraft *V*<sub>y</sub>, Biegemoment *M*<sub>z</sub> | Komponenten der seitlichen Biegung |
| **Kombiniert** | \|*w*\|, \|*V*\|, \|*M*\| | Beträge aus vertikalem und seitlichem Anteil an derselben Stelle |

Der Umschalter **Ergebnisebene** erscheint, wenn mindestens einer der drei lateralen Verläufe – seitliche Durchbiegung, seitliche Querkraft oder seitliches Biegemoment – nicht nachweislich überall null ist. Sobald Ergebnisse vorliegen und der Umschalter fehlt, hat SpanDraft für alle drei Verläufe nachgewiesen, dass sie null sind. Das Fehlen bedeutet dann eine abgeschlossene Nullaussage. Umgekehrt kann der Umschalter auch erscheinen, wenn laterale Werte sehr klein sind oder in der Anzeige auf null gerundet werden; die bloße Anzeige entscheidet nicht über seine Sichtbarkeit.

Die Ergebnisebene ist eine reine Ansicht. Ein Wechsel löst keine neue Berechnung aus, ändert nicht die Kennwerte und lässt die Reaktionen unverändert. Eine aktive oder festgehaltene Probe bleibt an ihrer Balkenstelle und zeigt fortan die Werte der gewählten Ebene.

Die Abbildung zeigt die [abgesetzte Welle](../beispiele/abgesetzte-welle.md). Ihre Kreisquerschnitte sind in jeder Lage gleichwertig, und die Last wirkt rein vertikal. Für alle lateralen Verläufe ist damit null nachgewiesen; der Umschalter fehlt.

<figure class="spandraft-window"><a href="../assets/screenshots/diagramme.png"><img src="../assets/screenshots/diagramme.png" alt="Skizze und die drei vertikalen Diagramme der abgesetzten Welle"></a></figure>

Beim [Kragarm bei 45°](../beispiele/kragarm.md#einbaulage-experiment) ist die Biegung dagegen gekoppelt. Die kombinierte Durchbiegung enthält dort zusätzlich den seitlichen Anteil.

<figure class="spandraft-window"><a href="../assets/screenshots/diagramme-kombiniert.png"><img src="../assets/screenshots/diagramme-kombiniert.png" alt="Kombinierte Diagramme des Kragarms bei 45° mit den Beträgen von Durchbiegung, Querkraft und Biegemoment"></a></figure>

## Diagramme lesen { #lesen }

- **Durchbiegung:** In der vertikalen Ebene ist *w*<sub>z</sub> nach oben positiv. Die seitliche Komponente *w*<sub>y</sub> bezieht sich auf die positive globale *y*-Richtung. **Kombiniert** zeigt an jeder Stelle den Betrag der resultierenden Verschiebung.
- **Querkraft:** *V*<sub>z</sub> gehört zur vertikalen, *V*<sub>y</sub> zur seitlichen Biegung. In der vertikalen Ebene ist die Querkraft am linken Schnittufer nach oben und am rechten Schnittufer nach unten positiv. **Kombiniert** zeigt den Betrag der resultierenden Querkraft.
- **Biegemoment:** *M*<sub>y</sub> ist das vertikale Biegemoment und bei sagender Biegung positiv. *M*<sub>z</sub> ist das seitliche Biegemoment. Das innere Biegemoment ist nicht mit dem Vorzeichen eines eingegebenen äußeren Moments zu verwechseln. **Kombiniert** zeigt den Betrag des resultierenden Biegemoments.

Die Vorzeichen der vertikalen Schnittgrößen fasst die folgende Abbildung am freigeschnittenen Balken zusammen.

![Positive Schnittgrößen am freigeschnittenen Balken](../assets/schnittgroessen-positiv.svg)

### Abschnittsgrenzen, Sprünge und Gelenke { #sprungstellen }

**Abschnittsgrenzen** werden durch gestrichelte Linien markiert. Dort ändern sich Querschnitt, Werkstoff oder Einbaulage. Ohne eine gleichzeitig angreifende Last oder Reaktion laufen die Verläufe von Durchbiegung, Querkraft und Biegemoment über die Grenze hinweg stetig weiter.

**Sprünge** in den Diagrammen entstehen durch diskrete Einwirkungen:

- Eine **Punktkraft** verändert die Querkraft *V*<sub>z</sub> sprunghaft. Im Biegemoment *M*<sub>y</sub> ändert sich an dieser Stelle die Steigung; die Kurve erhält einen Knick, springt aber nicht.
- Ein **äußeres Moment** verursacht einen Sprung im Biegemoment *M*<sub>y</sub>. Die Querkraft bleibt dort stetig.
- Ein **Lager** kann eine Querkraft- oder eine Momentenreaktion auf den Balken ausüben. Innerhalb des Balkens springt *V*<sub>z</sub> an einer Querkraftreaktion und *M*<sub>y</sub> an einer Momentenreaktion. Wirkt nur eine der beiden Reaktionen, bleibt die andere Größe stetig.
- Anfang und Ende einer **Streckenlast** verändern den Verlauf von Querkraft und Moment allmählich über die Steigung. Der Wert selbst springt dort nicht.

Ein **Gelenk** ist eine Momentenfreigabe und keine zusätzliche Last. Es setzt das vertikale Biegemoment *M*<sub>y</sub> an dieser Stelle auf null. Die Durchbiegung bleibt stetig; der Biegedrehwinkel *ψ*<sub>z</sub> kann links und rechts verschieden sein. Die dargestellten Verläufe von *w*, *V*<sub>z</sub> und *M*<sub>y</sub> werden allein durch das Gelenk nicht sprunghaft. Springt die Querkraft an einem Gelenk, liegt das an einer dort ebenfalls angreifenden Punktkraft oder Lagerreaktion.

### Minimum, Maximum und Nullverlauf { #extrema }

In den **Komponentenebenen** markiert SpanDraft den größten und den kleinsten Wert mit *min =* und *max =*. Bei einem konstanten Verlauf steht ein gemeinsames *min = max =*.

**Kombiniert** stellt nichtnegative Beträge dar. Für jeden solchen Verlauf existiert auch ein Minimum; die kombinierte Darstellung markiert jedoch ausschließlich das Maximum. Das gilt auch bei einem konstanten Betragsverlauf: Dort steht nur *max =*.

Bei der Beurteilung von Nullen sind drei Fälle zu unterscheiden:

- Ein **einzelner Wert** kann null sein, während der Verlauf davor oder dahinter von null verschieden ist. Die Kurve berührt oder schneidet dann die Nulllinie.
- Ein berechneter Wert kann **auf null gerundet** angezeigt werden, obwohl er tatsächlich sehr klein und von null verschieden ist. Berechnete Ergebnisse tragen kein ≈-Zeichen.
- Ein **nachgewiesener Nullverlauf** liegt nur vor, wenn ein Feld über die gesamte Balkenlänge null ist. Bei Querkraft und Biegemoment ersetzt dann eine Meldung das Diagramm, zum Beispiel **Keine vertikale Querkraft über die gesamte Balkenlänge**. Dieses Diagramm hat keine Kurve und keine Extremwertmarker. Für Durchbiegungsdiagramme gibt es diese Ersetzung nicht.

## Probe verwenden { #probe }

<span id="help-tool-result-probe"></span>

Mit der **Probe** lesen Sie Ergebnisse an einer einzelnen Stelle ab:

1. Aktivieren Sie das Werkzeug **Probe** in der Werkzeugleiste, sobald Ergebnisse vorliegen.
2. Fahren Sie über den Balken in der Skizze. Die Probe folgt dem Mauszeiger und zeigt die Werte an der nächstgelegenen Einrast- oder Rasterposition.
3. Ein Klick auf den Balken hält die Probe an dieser Stelle fest. Sie bleibt stehen, auch wenn Sie den Mauszeiger bewegen.
4. Ein weiterer Klick auf den Balken löst die Fixierung wieder; die Probe folgt dann erneut dem Mauszeiger.
5. Um das Werkzeug vollständig zu verlassen, klicken Sie erneut auf **Probe** oder drücken <kbd>Esc</kbd>. Auch der Wechsel zu einem anderen Werkzeug oder in die Berichtsvorschau beendet die Probe.

Die Probe rastet an Balkenenden, Elementen und Abschnittsgrenzen ein. Dazwischen verwendet sie ein Raster, das zur Balkenlänge und zur angezeigten Längeneinheit passt. Welche Werte sie zeigt, hängt von der Ergebnisebene ab:

| Ergebnisebene | Werte der Probe |
|---|---|
| **Vertikal (x-z)** | Durchbiegung *w*<sub>z</sub>, Biegedrehwinkel *ψ*<sub>z</sub>, Querkraft *V*<sub>z</sub>, Biegemoment *M*<sub>y</sub> |
| **Seitlich (x-y)** | Durchbiegung *w*<sub>y</sub>, Biegedrehwinkel *ψ*<sub>y</sub>, Querkraft *V*<sub>y</sub>, Biegemoment *M*<sub>z</sub> |
| **Kombiniert** | Beträge \|*w*\|, \|*V*\| und \|*M*\|; kein Drehwinkel |

*ψ*<sub>z</sub> und *ψ*<sub>y</sub> sind die Biegedrehwinkel in der jeweiligen Biegebene. Sie beschreiben die Neigung der Biegelinie und sind keine Torsion um die Balkenachse.

An einer Sprungstelle kann die Probe für jede betroffene Größe zwei Werte anzeigen. Ist *x* die untersuchte Stelle, bezeichnet *V*<sub>z</sub>− den Grenzwert unmittelbar links und *V*<sub>z</sub>+ den unmittelbar rechts. Typische Beispiele sind *V*<sub>z</sub> unter einer Punktkraft, *M*<sub>y</sub> an einem äußeren Moment und *ψ*<sub>z</sub> an einem Gelenk, wenn die Biegedrehwinkel beiderseits verschieden sind. Unterscheiden sich die gerundeten Anzeigewerte nicht, fasst SpanDraft sie zu einem Wert zusammen. In der kombinierten Darstellung können ebenso Beträge links und rechts erscheinen, etwa \|*V*\|− und \|*V*\|+.

Bleibt die Probe bei Wechsel der Ergebnisebene aktiv oder festgehalten, behält sie ihre Balkenstelle. Eine bestätigte Änderung am mechanischen Modell – etwa an Lagern, Lasten, Abschnitten oder Einbaulagen – beendet die Probe und entfernt ihre Markierung; aktivieren Sie sie nach der Neuberechnung erneut. Reine Anzeigeänderungen wie Einheiten oder Zahlendarstellung behalten Position und Fixierung bei.

Die folgende Aufnahme zeigt die festgehaltene Probe im Beispiel [Einfeldträger](../beispiele/einfeldtraeger.md) bei *x* = 500 mm in der vertikalen Ebene.

<figure class="spandraft-window"><a href="../assets/screenshots/probe.png"><img src="../assets/screenshots/probe.png" alt="Festgehaltene Probe bei x = 500 mm im Beispiel Einfeldträger mit vertikalen Ergebniswerten"></a></figure>

Die fachlichen Grundlagen der Schnittgrößen erläutert die technische Dokumentation zu [Lasten, Lagern und Schnittgrößen](https://spandraft.com/de/technik/lasten-lager-schnittgroessen/).
