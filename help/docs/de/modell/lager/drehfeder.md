# Drehfeder

<span id="help-tool-rotational-spring"></span>

Die Drehfeder hält die Drehung des Balkens elastisch mit der Drehfedersteifigkeit *k*<sub>θ</sub>. Quer bleibt der Balken frei, längs hält ihn die Drehfeder starr. Gesetzt und bearbeitet wird sie wie jedes Lager, siehe [Lager setzen und bearbeiten](lager-setzen.md).

<figure class="spandraft-sketch"><img src="../../assets/screenshots/skizze-drehfeder.png" alt="Drehfeder A in der Skizze"></figure>

<span id="help-rotation-stiffness"></span>

Im Lagerdialog kommen für die Drehfeder zwei Felder hinzu:

<figure class="spandraft-dialog"><img src="../../assets/screenshots/dialog-drehfeder.png" alt="Lagerdialog einer Drehfeder"></figure>

| Feld | Bedeutung |
| --- | --- |
| ***k*<sub>θ</sub>** | Drehfedersteifigkeit als Moment pro Winkel, größer als null. Die Einheit stellen die [Einstellungen](../../einstellungen.md) ein. |
| **Starr in w** | Hält den Balken an dieser Stelle zusätzlich quer starr. Die Drehung bleibt elastisch gehalten, wie bei einer teilweisen Einspannung. Die Option fehlt, wenn an derselben Position eine Wegfeder steht. |

Eine Drehfeder kann sich ihre Position mit einer Wegfeder teilen, siehe [Wegfeder und Drehfeder an derselben Stelle](wegfeder.md#mit-drehfeder).

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Steifigkeit größer als null eingeben.* | Einen positiven Wert für *k*<sub>θ</sub> eingeben. Soll die Drehung starr gehalten sein, eine Einspannung setzen. |
| *An einem Gelenk sind Einspannung und Drehfeder nicht möglich.* | Die Drehfeder an eine andere Position setzen oder das Gelenk verschieben, siehe [Gelenk](gelenk.md). |
