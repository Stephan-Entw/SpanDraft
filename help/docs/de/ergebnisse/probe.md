# Probe { #probe }

<span id="help-tool-result-probe"></span>

Die Probe zeigt Verformungen und Schnittgrößen entlang des Balkens. An einer Punktkraft sehen Sie zum Beispiel die Querkraft unmittelbar links und rechts der Last.

Sobald [Ergebnisse](berechnung.md#meldungen) vorliegen, ist die <img src="../assets/screenshots/probe-werkzeug.png" class="spandraft-tool-symbol" alt="Fadenkreuz"> **Probe** in der Werkzeugleiste verfügbar. Nach dem Aktivieren folgt sie dem Mauszeiger am Balken. **Ein Klick auf den Balken hält die Position fest**, ein weiterer löst sie wieder. Mit <kbd>Esc</kbd> oder erneutem Aufruf der Probe beenden Sie das Werkzeug.

## Zwei Werte an einer Stelle { #sprung }

<div class="spandraft-reading">
  <figure class="spandraft-window"><img src="../assets/screenshots/probe.png" alt="Probe am Einfeldträger bei x = 1 000 mm unter der Punktkraft F1 = −1 000 N."></figure>
  <div>
    <p>Das <strong>−</strong> oder <strong>+</strong> hinter der Größe kennzeichnet die Seite der Last.</p>
    <p><i>V</i><sub>z</sub>− &nbsp; links der Last &nbsp; <strong>500 N</strong><br>
    <i>V</i><sub>z</sub>+ &nbsp; rechts der Last &nbsp; <strong>−500 N</strong></p>
    <p>Das Vorzeichen der Querkraft steht vor dem Zahlenwert.</p>
  </div>
</div>

Im [Einfeldträger](../beispiele/einfeldtraeger.md) springt die Querkraft an F1 um −1 000 N. Das Biegemoment beträgt auf beiden Seiten 500 N·m und erscheint deshalb nur einmal. An einem Einzelmoment kann das Biegemoment zwei Werte haben, an einem Gelenk der Drehwinkel.

**Warum sehe ich trotz Sprung nur einen Wert?** Die Probe fasst gleiche Anzeigewerte zusammen. In **Kombiniert** ergibt sich hier auf beiden Seiten ein Betrag von 500 N. Um den Vorzeichenwechsel zu sehen, wechseln Sie zu **Vertikal**. Bei kleinen Unterschieden hilft eine höhere [Anzeigegenauigkeit](../zahlendarstellung.md).

## Werte nach Ergebnisebene { #werte }

*x* gibt den Abstand vom linken Balkenende an. Beim Wechsel der [Ergebnisebene](diagramme.md#ergebnisebene) bleibt die Probe an derselben Stelle. So können Sie die Komponenten unmittelbar miteinander vergleichen.

| Größe | Vertikal (x–z) | Seitlich (x–y) | Kombiniert |
|---|:---:|:---:|:---:|
| Durchbiegung | *w*<sub>z</sub> | *w*<sub>y</sub> | &#124;*w*&#124; |
| Drehwinkel | *ψ*<sub>z</sub> | *ψ*<sub>y</sub> | – |
| Querkraft | *V*<sub>z</sub> | *V*<sub>y</sub> | &#124;*V*&#124; |
| Biegemoment | *M*<sub>y</sub> | *M*<sub>z</sub> | &#124;*M*&#124; |

**Kombiniert** zeigt die Beträge der Resultierenden aus beiden Ebenen. Der Drehwinkel entfällt.

## Wie genau lässt sich die Probe positionieren?

An Lasten, Lagern, Gelenken, Abschnittsgrenzen und Balkenenden rastet die Probe an der exakten Modellposition ein. Am Balkenende zeigt sie nur die Werte auf der Balkeninnenseite.

Dazwischen bewegt sich die Probe auf einem Raster, das sich nach Balkenlänge und Längeneinheit richtet. Bei einem 2 000 mm langen Balken beträgt die Schrittweite 2 mm. Eine Punktkraft bei 753 mm lässt sich trotzdem genau treffen.

## Wann bleibt die Fixierung erhalten?

Ein Wechsel der Einheiten oder der Zahlendarstellung ändert nur die Anzeige. Position und Fixierung bleiben erhalten.

Eine bestätigte Modelländerung, etwa eine verschobene Last, beendet die Probe. Nach der Neuberechnung lässt sie sich wieder aktivieren. Auch der Wechsel zu einem anderen Werkzeug oder zur Berichtsvorschau beendet die Probe.
