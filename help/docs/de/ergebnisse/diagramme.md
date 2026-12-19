# Diagramme und Probe

<span id="help-result-plane"></span>

Unter der Skizze zeigt SpanDraft drei Diagramme entlang des Balkens, mit derselben Achse *x* wie die Skizze:

- **Durchbiegung *w(x)***, positiv nach oben,
- **Querkraft *V(x)***,
- **Biegemoment *M(x)***.

Jedes Diagramm markiert seinen größten und kleinsten Wert mit *max =* und *min =*. Bei mehreren Abschnitten zeigen gestrichelte Linien die Abschnittsgrenzen. Die Einheiten stehen in der Überschrift und folgen den [Einstellungen](../einstellungen.md).

<figure class="spandraft-window"><a href="../assets/screenshots/diagramme.png"><img src="../assets/screenshots/diagramme.png" alt="Skizze und Diagramme der abgesetzten Welle"></a></figure>

Das Bild zeigt das Beispiel [Abgesetzte Welle](../beispiele/abgesetzte-welle.md): Die Querkraft springt an der Punktkraft, das Biegemoment hat dort seinen Knick und sein Maximum.

## Vorzeichenkonvention

- Positive Durchbiegung *w*: nach oben.
- Positiver Drehwinkel *θ*: gegen den Uhrzeigersinn.
- Positive Querkraft *V*: am linken Schnittufer nach oben, am rechten Schnittufer nach unten.
- Positives Biegemoment *M*: sagende Biegung.

Die Abbildung zeigt die positiven Schnittgrößen am freigeschnittenen Balken:

![Positive Schnittgrößen an beiden Schnittufern](../assets/schnittgroessen-positiv.svg)

Innerhalb eines last- und lagerstellenfreien Intervalls gilt d*M*/d*x* = *V*. Das Vorzeichen des inneren Biegemoments ist vom Vorzeichen eines eingegebenen äußeren Moments zu unterscheiden. Weitere Einzelheiten stehen in der [technischen Dokumentation](https://spandraft.com/de/technik/lasten-lager-schnittgroessen/).

## Probe { #probe }

<span id="help-tool-result-probe"></span>

Bei vorliegenden Ergebnissen zeigt **Probe** an der Maus im Bereich der Skizze die Werte zur ausgewählten Position. Ein Klick hält die Probe fest, ein weiterer löst sie.

<figure class="spandraft-window"><a href="../assets/screenshots/probe.png"><img src="../assets/screenshots/probe.png" alt="Probe bei x = 500 mm im Beispiel Einfeldträger"></a></figure>

Die Probe rastet an Balkenenden, Elementen und Abschnittsgrenzen ein. Dazwischen verwendet sie ein Raster, das zur Balkenlänge und zur angezeigten Längeneinheit passt. Zusätzlich zur Durchbiegung, Querkraft und zum Biegemoment zeigt sie den Drehwinkel *θ*, positiv gegen den Uhrzeigersinn.

An inneren Sprungstellen können zwei Werte stehen. Unter einer Punktkraft ist zum Beispiel *V−* die Querkraft unmittelbar links und *V+* die Querkraft unmittelbar rechts der Kraft. Unterscheiden sich die gerundeten Anzeigewerte nicht, fasst SpanDraft sie zusammen.
