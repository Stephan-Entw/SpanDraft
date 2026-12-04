# Gelenk

<span id="help-tool-hinge"></span>

Das Gelenk gibt das Biegemoment an einer Stelle im Balkeninneren frei. Quer- und Längskraft werden weiter übertragen, links und rechts davon kann sich der Balken unterschiedlich drehen.

Gesetzt wird es mit **Gelenk** in der Werkzeugleiste: in der Skizze an die Stelle klicken und mit **OK** bestätigen. Die Skizze zeigt es als offenen Kreis im Balken, die Bezeichnung steht an der x-Achse:

<figure class="spandraft-sketch"><img src="../../assets/screenshots/skizze-gelenk.png" alt="Gelenk G1 in der Skizze"></figure>

Ein Klick auf ein vorhandenes Gelenk öffnet seine Angaben wieder:

<figure class="spandraft-dialog"><img src="../../assets/screenshots/dialog-gelenk.png" alt="Gelenkdialog"></figure>

| Feld | Bedeutung |
| --- | --- |
| **Bezeichnung** | Name in Skizze, Projektübersicht und Bericht. SpanDraft schlägt eine Bezeichnung vor. |
| **Position *x*** | Abstand vom Balkenanfang. Das Gelenk muss im Balkeninneren liegen, an einem Balkenende ist es nicht möglich. |

**Gemessen ab** und **Am Abschnittsende halten** funktionieren wie im Lagerdialog, siehe [Lager setzen und bearbeiten](lager-setzen.md).

## Was an derselben Stelle möglich ist { #gleiche-stelle }

An der Stelle eines Gelenks dürfen ein Festlager, ein Loslager, eine Wegfeder oder eine Punktkraft stehen. Eine Einspannung, eine Drehfeder und ein Moment sind dort nicht möglich.

## Gelenkgrößen { #ergebnis }

Nach der Berechnung steht in der Projektübersicht und im Bericht die Tabelle **Gelenkgrößen**: die Drehwinkel *θ*<sub>−</sub> links und *θ*<sub>+</sub> rechts vom Gelenk und die Querkraft *V*. Greift am Gelenk eine Punktkraft an, springt die Querkraft; dann stehen dort zwei Werte, links / rechts.

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Das Gelenk muss innerhalb des Balkens liegen, nicht an einem Balkenende.* | Eine Position zwischen den Balkenenden eingeben. |
| *An dieser Stelle gibt es bereits ein Gelenk.* | Das vorhandene Gelenk bearbeiten oder eine andere Position wählen. |
| *An einer Einspannung ist kein Gelenk möglich.*<br>*An einer Drehfeder ist kein Gelenk möglich.*<br>*An einem Gelenk sind Einspannung und Drehfeder nicht möglich.* | Gelenk und Lager an verschiedene Positionen setzen oder einen anderen Lagertyp wählen. Die letzte Meldung erscheint im Lagerdialog. |
| *An einem Moment ist kein Gelenk möglich.*<br>*An einem Gelenk kann kein Moment wirken.* | Das Moment links oder rechts neben das Gelenk setzen. Die zweite Meldung erscheint im Dialog des Moments. |
| *Prüfe die Lagerung und die Gelenke. Das Modell ist nicht ausreichend gehalten.* | Lager und Gelenke lassen zusammen eine Bewegung zu. Ein Lager ergänzen oder ein Gelenk entfernen, siehe [Ausreichend gelagert](ausreichend-gelagert.md). |
