# Wegfeder

<span id="help-tool-translational-spring"></span>

Die Wegfeder stützt den Balken quer zur Achse elastisch mit der Federsteifigkeit *k*. Die Drehung bleibt frei, längs hält die Wegfeder den Balken starr. Gesetzt und bearbeitet wird sie wie jedes Lager, siehe [Lager setzen und bearbeiten](lager-setzen.md).

<figure class="spandraft-sketch"><img src="../../assets/screenshots/skizze-wegfeder.png" alt="Wegfeder A in der Skizze"></figure>

<span id="help-spring-stiffness"></span>

Im Lagerdialog kommt für die Wegfeder ein Feld hinzu:

<figure class="spandraft-dialog"><img src="../../assets/screenshots/dialog-wegfeder.png" alt="Lagerdialog einer Wegfeder"></figure>

| Feld | Bedeutung |
| --- | --- |
| ***k*** | Federsteifigkeit als Kraft pro Länge, größer als null. Die Einheit stellen die [Einstellungen](../../einstellungen.md) ein. |

## Wegfeder und Drehfeder an derselben Stelle { #mit-drehfeder }

An einer Position steht sonst nur ein Lager. Eine Wegfeder und eine Drehfeder dürfen sich aber eine Position teilen. SpanDraft rechnet beide als ein Lager, das quer und in der Drehung nachgibt. In der Tabelle der Reaktionen stehen sie in einer Zeile, zum Beispiel *A + B*.

Ist bei der Drehfeder **Starr in w** eingeschaltet, ist an ihrer Stelle keine Wegfeder möglich. Steht dort schon eine Wegfeder, bietet der Dialog der Drehfeder die Option nicht an.

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Steifigkeit größer als null eingeben.* | Einen positiven Wert für *k* eingeben. Soll das Lager quer starr sein, ein Festlager oder Loslager setzen. |
| *An dieser Position ist bereits ein Lager vorhanden.* | Die Wegfeder an eine andere Position setzen. An derselben Position ist nur eine Drehfeder ohne **Starr in w** möglich. |
