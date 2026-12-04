# Skizze

Die Skizze zeigt den Balken mit Lagern, Gelenken und Lasten und darunter die Achse *x*. In der Skizze werden Elemente gesetzt, geöffnet und verschoben. Die Achse nennt den Balkenanfang 0, die Positionen der Elemente und die Balkenlänge, alles in der Längeneinheit der [Einstellungen](../einstellungen.md). Bei mehreren Abschnitten zeigt ein Querstrich im Balken jede Abschnittsgrenze.

## Elemente setzen { #setzen }

Nach der Wahl eines Werkzeugs in der [Werkzeugleiste](werkzeugleiste.md) zeigt die Skizze das Element an der Maus, mit seiner Position *x*. Ein Klick auf den Balken setzt es und öffnet seinen Dialog. Die Streckenlast braucht zwei Klicks, für Anfang und Ende.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-setzen.png" alt="Punktkraft beim Setzen mit der Position x = 150 mm"></figure>

- **Einrasten:** In der Nähe der Balkenenden, der Abschnittsgrenzen und der Positionen anderer Elemente rastet die Position dort ein. Sonst wird sie auf ganze Millimeter gerundet.
- **Nicht möglich:** Ist an einer Stelle kein Element dieser Art erlaubt, nennt die Skizze den Grund, zum Beispiel *An dieser Position ist bereits ein Lager vorhanden.*

Die genaue Position wird im Dialog eingegeben. Bestätigt wird mit **OK** oder Eingabe, <kbd>Esc</kbd> bricht ab.

## Elemente öffnen und verschieben { #bearbeiten }

- **Öffnen:** Ein Klick auf ein Element oder seine Beschriftung öffnet seinen Dialog. Dasselbe tut ein Klick auf den Namen in der [Projektübersicht](projektuebersicht.md). Liegen Beschriftungen übereinander, fragt SpanDraft mit einer Liste, welches Element gemeint ist.
- **Verschieben:** Lager, Punktkräfte, Momente und Gelenke lassen sich mit der Maus entlang des Balkens ziehen, bei Streckenlasten Anfang und Ende. Dabei rastet die Position ein wie beim Setzen.
- **Beschriftungen verschieben:** Eine Beschriftung lässt sich ziehen, wenn sie etwas verdeckt. Ihre Lage wird mit dem Projekt gespeichert.

Jede bestätigte Änderung lässt sich mit **Rückgängig** zurücknehmen, siehe [Menüs](menues.md#bearbeiten).

## Balkenlänge { #balkenlaenge }

Ein Klick auf die Balkenlänge am Ende der Achse öffnet ein Eingabefeld. Hat der Balken mehrere Abschnitte, ist seine Länge die Summe der Abschnittslängen und wird in den [Projekteigenschaften](../projekt/projekteigenschaften.md) geändert.

| Meldung | Abhilfe |
| --- | --- |
| *Eine endliche Länge größer als null eingeben.* | Eine positive Länge eingeben. |
| *Die gewünschte Länge schließt vorhandene Lager oder Lasten aus.*<br>*Balkenlänge darf vorhandene Lager nicht ausschließen.* | Eine Länge eingeben, die alle Elemente einschließt, oder die Elemente zuerst verschieben. |
| *Die Änderung ist nicht möglich, weil sonst diese Elemente ungültig würden: …* | Die genannten Elemente sind an einen Abschnitt gebunden. Sie zuerst verschieben oder anders binden, siehe [Lager setzen und bearbeiten](../modell/lager/lager-setzen.md#gemessen-ab). |

## Schematische Darstellung { #schematisch }

Stehen Elemente so dicht, dass sie sich in der Skizze überdecken würden, zieht SpanDraft die Abstände auseinander. Unter der Achse steht dann **Schematische Darstellung**. Die Zahlen an der Achse bleiben die echten Positionen.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-schematisch.png" alt="Punktkraft bei 4 mm, auseinandergezogen, mit dem Hinweis Schematische Darstellung"></figure>
