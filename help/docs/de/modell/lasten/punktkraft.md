# Punktkraft

<span id="help-tool-point-force"></span>

Die Punktkraft wirkt an einer Stelle quer zur Balkenachse. Gesetzt wird sie mit **Punktkraft** in der Werkzeugleiste: in der Skizze an die Stelle klicken und die Angaben mit **OK** bestätigen. Die Skizze zeigt sie als Pfeil mit Bezeichnung und Wert:

<figure class="spandraft-sketch"><img src="../../assets/screenshots/skizze-punktkraft.png" alt="Punktkraft F1 in der Skizze"></figure>

Ein Klick auf eine vorhandene Punktkraft öffnet ihre Angaben wieder:

<figure class="spandraft-dialog"><img src="../../assets/screenshots/dialog-punktkraft.png" alt="Dialog Punktkraft"></figure>

| Feld | Bedeutung |
| --- | --- |
| **Bezeichnung** | Name in Skizze, Projektübersicht und Bericht. SpanDraft schlägt eine Bezeichnung vor. |
| **Position *x*** | Abstand vom Balkenanfang, auch an einem Balkenende. |
| **Kraft F** | Wert mit Vorzeichen: positiv nach oben, negativ nach unten. Eine neue Punktkraft beginnt mit −1 000 N. |
| **±** | Kehrt das Vorzeichen um. Mit der Tastatur: die Schaltfläche fokussieren und Eingabe drücken. |

**Gemessen ab** und **Am Abschnittsende halten** funktionieren wie im Lagerdialog, siehe [Lager setzen und bearbeiten](../lager/lager-setzen.md).

<span id="help-force-sign"></span>

!!! note "Richtung und Vorzeichen"

    Das Vorzeichen von *F* legt die Wirkrichtung fest: Positive Kräfte wirken nach oben, negative nach unten. Die Skizze stellt die Kraft als Pfeil in dieser Richtung dar, sodass sich die Eingabe unmittelbar prüfen lässt.

Mehrere Punktkräfte dürfen an derselben Position stehen.

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Eine endliche Zahl eingeben.* | In **Kraft F** eine Zahl eingeben. |
| *Die Position muss innerhalb des Balkens liegen (0 ≤ x ≤ L).* | Eine Position zwischen 0 und der Balkenlänge eingeben. |
