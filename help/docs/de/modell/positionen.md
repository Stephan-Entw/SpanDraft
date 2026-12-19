# Positionen und Abschnittsänderungen

Soll ein Lager beim Verlängern des Balkens am rechten Ende bleiben? Dafür muss **Am Abschnittsende halten** aktiv sein. Das Einrasten am Ende allein legt nur die aktuelle Position fest.

## Gemessen ab { #gemessen-ab }

<span id="help-position-reference"></span>

Die Auswahl **Gemessen ab** bei mehreren Abschnitten ändert zunächst nur den Bezug, ohne das Element zu verschieben. Sie bietet den Balkenanfang und die Abschnitte an, zu denen die aktuelle Position gehört. An einer inneren Grenze sind das beide Nachbarabschnitte. Bei einer Streckenlast haben Anfang und Ende ihren eigenen Bezug.

| Bezug | Verhalten bei einer Abschnittsänderung |
| --- | --- |
| **Balkenanfang** | Die globale Position *x* bleibt fest. |
| **Abschnitt n** | Der **Abstand** zu dessen Anfang bleibt fest. Unter dem Feld steht die daraus berechnete globale Position *x*. Wird ein vorheriger Abschnitt länger, wandert das Element mit. |
| **Am Abschnittsende halten** | Das Element folgt dem Ende des gebundenen Abschnitts auch bei einer Änderung seiner Länge. Die Option erscheint an einem Abschnittsende und benennt bei mehreren Abschnitten den betreffenden Abschnitt. Einrasten an der Grenze aktiviert sie nicht. |

Im folgenden Beispiel ist Abschnitt 1 zunächst 100 mm lang und Abschnitt 2 200 mm. F1 liegt 150 mm ab Balkenanfang, F2 100 mm ab Anfang von Abschnitt 2.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-positionsbezug-vorher.png" alt="Vorher: F1 bei 150 mm und F2 bei 200 mm"></figure>

Nach der Verlängerung von Abschnitt 1 auf 200 mm bleibt F1 bei 150 mm. F2 wandert um 100 mm nach rechts auf 300 mm.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-positionsbezug-nachher.png" alt="Nachher: F1 bei 150 mm und F2 bei 300 mm"></figure>

## Welcher Bezug gilt beim Platzieren und Verschieben?

Bei einem einzigen Abschnitt setzt SpanDraft neue Elemente mit Abstand vom Balkenanfang. Bei mehreren Abschnitten gilt der Abschnitt unter dem Element, an einer inneren Grenze der rechts beginnende Abschnitt.

Beim Ziehen bleibt ein Bezug zum Balkenanfang erhalten. Ein Abschnittsbezug folgt der Position, sobald sie in einen anderen Abschnitt gezogen wird. Auf der Grenze des bisherigen Abschnitts bleibt dessen Bezug erhalten. Bei numerischer Eingabe gilt der aktuell gewählte Bezug. Wird die Position eines am Ende gehaltenen Elements geändert, speichert SpanDraft dafür einen festen Abstand.

## Balken kürzen oder Abschnitte ändern { #balkenlaenge }

Bei einem Balken aus einem Abschnitt lässt sich die Länge über die Maßzahl am rechten Ende ändern. Bei mehreren Abschnitten ändern Sie die Einzellängen in den [Balkenabschnitten](balken-abschnitte.md#abschnitt).

SpanDraft übernimmt eine Geometrieänderung nur, wenn die bestehenden Elemente danach zulässig bleiben. Der Dialog nennt betroffene Elemente, etwa wenn ihr Abschnitt wegfällt, ihr Abstand nicht mehr in den Abschnitt passt, zwei Lager an einer unzulässigen gemeinsamen Position landen oder sich die Endpunkte einer Streckenlast überholen. Beim Kürzen können auch Positionen mit Bezug zum Balkenanfang außerhalb des Balkens geraten. Bearbeiten oder verschieben Sie diese Elemente zuerst. Für einen Anschluss, der mit einem kürzeren Abschnittsende wandern soll, kann eine Endbindung die passende Wahl sein.
