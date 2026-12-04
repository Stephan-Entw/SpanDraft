# Spannung und Sicherheit

Unter **Kennwerte** in der Projektübersicht fasst SpanDraft die Beanspruchung des Balkens zusammen.

<span id="help-safety-factor"></span>

<figure class="spandraft-dialog"><img src="../assets/screenshots/kennwerte.png" alt="Kennwerte der abgesetzten Welle mit maßgebendem Abschnitt 1"></figure>

| Kennwert | Bedeutung |
| --- | --- |
| **Maximale Durchbiegung** | Größter Betrag der Durchbiegung *w* über den gesamten Balken. Das Vorzeichen lesen Sie im Diagramm oder mit der Probe ab. |
| **Maßgebendes Moment** | Größter Betrag des Biegemoments über den gesamten Balken. |
| **Maximale Biegespannung** | *σ* = \|*M*\| / *W*, mit dem kleineren der beiden Widerstandsmomente der gewählten Biegeachse. Bei mehreren Abschnitten die Spannung im maßgebenden Abschnitt. |
| **Maßgebender Abschnitt** | Nur bei mehreren Abschnitten: der Abschnitt mit dem kleinsten Sicherheitsfaktor. |
| **Sicherheitsfaktor** | *S* = *R*<sub>e</sub> / *σ* oder *R*<sub>p0,2</sub> / *σ*, je nach Festigkeitskennwert des [Werkstoffs](../modell/werkstoff.md). |

Bei mehreren Abschnitten bewertet SpanDraft jeden Abschnitt mit seinem eigenen Moment, Widerstandsmoment und Festigkeitskennwert. Maßgebend ist der Abschnitt mit dem kleinsten Sicherheitsfaktor. Bei Gleichstand erscheint der weiter links liegende Abschnitt. Im Beispiel [Abgesetzte Welle](../beispiele/abgesetzte-welle.md) ist das der dünne Abschnitt 1, obwohl das größte Moment im dicken Abschnitt 2 liegt. Spannung und Sicherheitsfaktor gehören zu diesem Abschnitt.

!!! warning "Geltungsbereich des Sicherheitsfaktors"

    *S* vergleicht die elastische Biegespannung mit dem Festigkeitskennwert. Auch bei *S* über 1 bleiben Schub, Kerbwirkung an Absätzen, Stabilität, Ermüdung und die Sicherheitsbeiwerte eines normgerechten Nachweises gesondert zu beurteilen.

Ist die Biegespannung null, zeigt SpanDraft *S* = ∞. Ein Sicherheitsfaktor wird nie aufgerundet.
