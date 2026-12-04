# Diagramme und Probe

Unter der Skizze zeigt SpanDraft drei Diagramme entlang des Balkens, mit derselben Achse *x* wie die Skizze:

- **Durchbiegung *w(x)***, positiv nach oben,
- **Querkraft *V(x)***,
- **Biegemoment *M(x)***.

Jedes Diagramm markiert seinen größten und kleinsten Wert mit *max =* und *min =*. Bei mehreren Abschnitten zeigen gestrichelte Linien die Abschnittsgrenzen. Die Einheiten stehen in der Überschrift und folgen den [Einstellungen](../einstellungen.md).

<figure class="spandraft-window"><a href="../assets/screenshots/diagramme.png"><img src="../assets/screenshots/diagramme.png" alt="Skizze und Diagramme der abgesetzten Welle"></a></figure>

Das Bild zeigt das Beispiel [Abgesetzte Welle](../beispiele/abgesetzte-welle.md): Die Querkraft springt an der Punktkraft, das Biegemoment hat dort seinen Knick und sein Maximum.

## Probe { #probe }

Mit **Probe** in der [Werkzeugleiste](../oberflaeche/werkzeugleiste.md) lassen sich die Ergebnisse an jeder Stelle ablesen. Beim Zeigen auf den Balken erscheint ein Feld mit den Werten an dieser Stelle; ein Klick hält die Probe fest, ein zweiter löst sie wieder.

<figure class="spandraft-window"><a href="../assets/screenshots/probe.png"><img src="../assets/screenshots/probe.png" alt="Probe bei x = 500 mm im Beispiel Einfeldträger"></a></figure>

| Wert | Bedeutung |
| --- | --- |
| *x* | Position der Probe |
| *w* | Durchbiegung |
| *θ* | Drehwinkel, positiv gegen den Uhrzeigersinn |
| *V* | Querkraft |
| *M* | Biegemoment |

In der Nähe von Elementen und Abschnittsgrenzen rastet die Probe dort ein, sonst auf runden Positionen. Springt ein Wert an der Stelle, etwa die Querkraft unter einer Punktkraft, zeigt die Probe beide Seiten, zum Beispiel *V−* links und *V+* rechts. Die Probe ist nur wählbar, wenn Ergebnisse vorliegen.
