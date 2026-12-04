# Spannung und Sicherheit

Unter **Kennwerte** in der [Projektübersicht](../oberflaeche/projektuebersicht.md) fasst SpanDraft die Beanspruchung des Balkens zusammen.

<span id="help-safety-factor"></span>

<figure class="spandraft-dialog"><img src="../assets/screenshots/kennwerte.png" alt="Kennwerte der abgesetzten Welle mit maßgebendem Abschnitt 1"></figure>

| Kennwert | Bedeutung |
| --- | --- |
| **Maximale Durchbiegung** | Größter Betrag der Durchbiegung *w*. |
| **Maßgebendes Moment** | Größter Betrag des Biegemoments. |
| **Maximale Biegespannung** | *σ* = \|*M*\| / *W*, mit dem Widerstandsmoment der ungünstigeren Seite des Querschnitts. Bei mehreren Abschnitten die Spannung im maßgebenden Abschnitt. |
| **Maßgebender Abschnitt** | Nur bei mehreren Abschnitten: der Abschnitt mit dem kleinsten Sicherheitsfaktor. |
| **Sicherheitsfaktor** | *S* = *R*<sub>e</sub> / *σ* oder *R*<sub>p0,2</sub> / *σ*, je nach Festigkeitskennwert des [Werkstoffs](../modell/werkstoff.md). |

Bei mehreren Abschnitten bewertet SpanDraft jeden Abschnitt mit seinem eigenen Moment, Widerstandsmoment und Festigkeitskennwert. Maßgebend ist der Abschnitt mit dem kleinsten Sicherheitsfaktor, nicht unbedingt der mit dem größten Moment. Im Beispiel [Abgesetzte Welle](../beispiele/abgesetzte-welle.md) ist das der dünne Abschnitt 1, obwohl das größte Moment im dicken Abschnitt 2 liegt. Spannung und Sicherheitsfaktor gehören zu diesem Abschnitt.

!!! warning "Der Sicherheitsfaktor ist kein Festigkeitsnachweis"

    *S* vergleicht nur die elastische Biegespannung mit dem Festigkeitskennwert. Schub, Kerbwirkung an Absätzen, Stabilität, Ermüdung und die Sicherheitsbeiwerte einer Norm sind nicht enthalten. Ein *S* über 1 bedeutet deshalb nicht, dass das Bauteil hält.

Ist die Biegespannung null, zeigt SpanDraft *S* = ∞. Ein Sicherheitsfaktor wird nie aufgerundet.
