# Moment

Das Moment wirkt an einer Stelle des Balkens als äußeres Moment. Gesetzt wird es mit **Moment** in der Werkzeugleiste: in der Skizze an die Stelle klicken und die Angaben mit **OK** bestätigen. Die Skizze zeigt es als gebogenen Pfeil mit Bezeichnung und Wert:

<figure class="spandraft-sketch"><img src="../../assets/screenshots/skizze-moment.png" alt="Moment M1 in der Skizze"></figure>

Ein Klick auf ein vorhandenes Moment öffnet seine Angaben wieder:

<figure class="spandraft-dialog"><img src="../../assets/screenshots/dialog-moment.png" alt="Dialog Moment"></figure>

| Feld | Bedeutung |
| --- | --- |
| **Bezeichnung** | Name in Skizze, Projektübersicht und Bericht. SpanDraft schlägt eine Bezeichnung vor. |
| **Position *x*** | Abstand vom Balkenanfang, auch an einem Balkenende. |
| **Moment M** | Wert mit Vorzeichen: positiv gegen den Uhrzeigersinn, negativ im Uhrzeigersinn. Ein neues Moment beginnt mit 100 N·m. |
| **±** | Kehrt das Vorzeichen um, wie bei der [Punktkraft](punktkraft.md). |

**Gemessen ab** und **Am Abschnittsende halten** funktionieren wie im Lagerdialog, siehe [Lager setzen und bearbeiten](../lager/lager-setzen.md).

!!! note "Drehsinn"

    Die Skizze zeigt den Drehsinn als Pfeil am Kreisbogen. So lässt sich das Vorzeichen auf einen Blick prüfen.

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Eine endliche Zahl eingeben.* | In **Moment M** eine Zahl eingeben. |
| *Die Position muss innerhalb des Balkens liegen (0 ≤ x ≤ L).* | Eine Position zwischen 0 und der Balkenlänge eingeben. |
| *An einem Gelenk kann kein Moment wirken.* | Das Moment links oder rechts neben das Gelenk setzen, siehe [Gelenk](../lager/gelenk.md). |
