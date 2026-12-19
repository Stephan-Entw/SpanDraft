# Eigengewicht

<span id="help-tool-self-weight"></span>

Die Schaltfläche **Eigengewicht** in der Werkzeugleiste schaltet das Eigengewicht des Balkens ein und aus. SpanDraft setzt es als Streckenlast *g* nach unten über die ganze Balkenlänge an:

*g* = −*ρ* · *A* · 9,80665 m/s²

für die positive Querrichtung nach oben, mit der Dichte *ρ* des Werkstoffs und der Querschnittsfläche *A*. Bei mehreren Abschnitten erhält jeder Abschnitt seinen eigenen Wert.

<figure class="spandraft-sketch"><img src="../../assets/screenshots/skizze-eigengewicht.png" alt="Eigengewicht g in der Skizze"></figure>

## Eigengewicht anzeigen { #anzeigen }

Ein Klick auf *g* in der Skizze oder unter **Modell** öffnet ein Fenster mit den Werten. Ändern lassen sie sich dort nicht: Dichte und Fläche kommen aus Werkstoff und Querschnitt.

<figure class="spandraft-dialog"><img src="../../assets/screenshots/dialog-eigengewicht.png" alt="Fenster Eigengewicht"></figure>

Angezeigt werden *g*, die **Querschnittsfläche** und die **Dichte**. Bei mehreren Abschnitten sind das die Werte des ersten Abschnitts; die der übrigen stehen in den [Balkenabschnitten](../balken-abschnitte.md).

**Löschen** im Dialog schaltet das Eigengewicht ab, ebenso die Schaltfläche in der Werkzeugleiste.

!!! warning "Ausgeblendetes Eigengewicht wirkt weiter"

    **Ausblenden** ändert nur die Zeichnung in der Skizze und im Bericht. Das Eigengewicht wirkt weiter: Es ist in allen Ergebnissen enthalten und steht unter **Modell** und in der Tabelle der Streckenlasten im Bericht. Der Zustand wird mit dem Projekt gespeichert, und er bleibt auch, wenn das Eigengewicht ab- und wieder eingeschaltet wird.

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Eigengewicht kann nicht berücksichtigt werden. Für den Werkstoff ist keine Dichte angegeben.* | Einen [Werkstoff mit Dichte wählen](../werkstoff.md) oder die [Dichte im eigenen Werkstoff](../../bibliotheken/werkstoffkennwerte.md) ergänzen. Bei mehreren Abschnitten nennt die Meldung den betroffenen Abschnitt. Sie erscheint auch, wenn bei eingeschaltetem Eigengewicht ein Werkstoff ohne Dichte gewählt wird. |
| *Eigengewicht kann nicht berücksichtigt werden. Benennen Sie zuerst das vorhandene Element mit der Bezeichnung g oder G um.* | Das betroffene Element öffnen und die [Bezeichnung ändern](../beschriftungen.md). Auch *g* mit einer Nummer ist reserviert. |
