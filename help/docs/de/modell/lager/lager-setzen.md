# Lager setzen und bearbeiten

Alle Lager werden gleich gesetzt und bearbeitet: Lager in der Werkzeugleiste wählen, in der Skizze an die Lagerstelle klicken und die Angaben im Lagerdialog mit **OK** bestätigen. Ein Klick auf ein vorhandenes Lager öffnet es wieder. Wie die Position beim Klicken einrastet und wie man ein Lager verschiebt, steht unter [Skizze](../../oberflaeche/skizze.md).

<figure class="spandraft-dialog"><img src="../../assets/screenshots/dialog-lager.png" alt="Lagerdialog eines Loslagers am Balkenende"></figure>

| Feld | Bedeutung |
| --- | --- |
| **Bezeichnung** | Name in Skizze, Projektübersicht und Bericht. SpanDraft schlägt eine Bezeichnung vor. Jede Bezeichnung darf im Projekt nur einmal vorkommen. |
| **Lagertyp** | Wechselt die Lagerart an derselben Stelle, ohne das Lager neu zu setzen. |
| **Position *x*** | Abstand vom Balkenanfang. |
| **Am Abschnittsende halten** | Erscheint nur, wenn das Lager am Ende eines Abschnitts steht, bei einem Balken aus einem Abschnitt also am rechten Balkenende. Eingeschaltet bleibt das Lager am Ende dieses Abschnitts, auch wenn sich Abschnittslängen ändern. Bei mehreren Abschnitten heißt die Option *Am Ende von Abschnitt n halten*. |

Wegfeder und Drehfeder haben zusätzlich ein Feld für ihre Steifigkeit, siehe [Wegfeder](wegfeder.md) und [Drehfeder](drehfeder.md).

## Mehrere Abschnitte { #gemessen-ab }

Hat der Balken mehrere Abschnitte, kommt **Gemessen ab** hinzu: *Balkenanfang* oder ein Abschnitt. Wird ab einem Abschnitt gemessen, heißt das Positionsfeld **Abstand**, und darunter steht die Position *x* auf dem Balken. Ändert sich ein Abschnitt davor, bleibt das Lager an seiner Stelle im Abschnitt. Ein neu gesetztes Lager wird ab dem Abschnitt gemessen, in dem es steht.

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *An dieser Position ist bereits ein Lager vorhanden.* | Eine andere Position wählen oder das vorhandene Lager bearbeiten. Nur eine Wegfeder und eine Drehfeder dürfen sich eine Position teilen. |
| *Die Position muss innerhalb des Balkens liegen (0 ≤ x ≤ L).* | Eine Position zwischen 0 und der Balkenlänge eingeben. |
| *Der Abstand darf höchstens so groß sein wie der Abschnitt.* | Einen Abstand eingeben, der in den gewählten Abschnitt passt. |

Meldungen zur Bezeichnung stehen unter [Meldungen](../../meldungen.md#bezeichnung).
