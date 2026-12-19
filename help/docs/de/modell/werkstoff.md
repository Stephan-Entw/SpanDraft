# Werkstoff zuweisen

Im Feld **Werkstoff** der Abschnittskarte können Sie nach der Bezeichnung oder Werkstoffnummer suchen. Im geöffneten Projekt erreichen Sie die Karten über **Datei → Balkenabschnitte …**.

<figure class="spandraft-detail" style="--screenshot-width: 27rem"><img src="../assets/screenshots/auswahl-werkstoff.png" alt="Schnellauswahl für Abschnitt 1. S235JR ist unter Im Projekt ausgewählt und steht auch unter Mitgelieferte Werkstoffe. Beide Einträge zeigen 210 GPa und 235 MPa."></figure>

## Warum steht S235JR zweimal in der Liste? { #auswaehlen }

**Im Projekt** enthält die bereits verwendeten Werkstoffe. Für einen weiteren Abschnitt mit denselben Kennwerten wählen Sie den Projekteintrag. Der Haken zeigt, welcher Werkstoff dem aktuellen Abschnitt zugewiesen ist.

**Mitgelieferte Werkstoffe** enthält die Katalogwerte. Im Beispiel stimmen Elastizitätsmodul und Streckgrenze beider Einträge überein. Wurde die Streckgrenze im Projekt angepasst, sehen Sie den Unterschied rechts in der Liste.

Ein Klick auf den Treffer übernimmt den Werkstoff in den Entwurf. **Übernehmen** bestätigt die Änderung am bestehenden Balken, **Erstellen** das neue Projekt. Spätere Änderungen in der Bibliothek lassen die gespeicherten Projektwerte unverändert.

Für Angaben zu Lieferzustand und Materialdicke führt [Werkstoffbibliothek …](../bibliotheken/werkstoffbibliothek.md#vergleich) zur Detailansicht. Mit **Am Balken verwenden** oder **Für … verwenden** gelangen Sie zurück zum Abschnitt.

## Nur diesen Abschnitt anpassen { #eigene }

Der Stift neben **Werkstoff** öffnet die Daten für den Abschnitt. So lässt sich zum Beispiel die Streckgrenze an eine andere Materialdicke anpassen. Andere Abschnitte und die Bibliotheksvorlage behalten ihre Kennwerte. Eine höhere Streckgrenze erhöht bei gleicher Spannung den Sicherheitsfaktor. Die Durchbiegung bleibt bei unverändertem Elastizitätsmodul und gleicher Last gleich. Für eine eigene Definition steht in der Auswahl **Neuen Werkstoff erstellen…** bereit.

Soll der Werkstoff auch in künftigen Projekten verfügbar sein? [Projektwerkstoff in der Bibliothek speichern](../bibliotheken/werkstoffe-verwalten.md#projekt).

<span id="kennwerttyp"></span><span id="meldungen"></span>

Bei **Typ nicht festgelegt** fehlt die [Art des Festigkeitskennwerts](../bibliotheken/werkstoffkennwerte.md#kennwerttyp). Fehlen eigene Werkstoffe in der Liste, prüfen Sie [Filter und Dateizugriff](../bibliotheken/probleme.md).
