# Streckenlast

Die Streckenlast wirkt quer zur Balkenachse über einen Bereich. Ihr Wert ändert sich zwischen Anfang und Ende linear, so dass konstante, dreieckige und trapezförmige Lasten möglich sind.

Gesetzt wird sie mit **Streckenlast** in der Werkzeugleiste: in der Skizze an den Anfang und dann an das Ende des Bereichs klicken und die Angaben mit **OK** bestätigen. Die Skizze zeigt sie über ihrem Bereich mit Bezeichnung und Wert. Anfang und Ende lassen sich dort auch ziehen:

<figure class="spandraft-sketch"><img src="../../assets/screenshots/skizze-streckenlast.png" alt="Streckenlast q1 von 100 bis 200 mm in der Skizze"></figure>

Ein Klick auf eine vorhandene Streckenlast öffnet ihre Angaben wieder:

<figure class="spandraft-dialog"><img src="../../assets/screenshots/dialog-streckenlast.png" alt="Dialog Streckenlast"></figure>

| Feld | Bedeutung |
| --- | --- |
| **Bezeichnung** | Name in Skizze, Projektübersicht und Bericht. SpanDraft schlägt eine Bezeichnung vor. |
| **Start *x***, **Ende *x*** | Anfang und Ende des Bereichs, gemessen vom Balkenanfang. |
| **q am Anfang**, **q am Ende** | Last pro Länge mit Vorzeichen: positiv nach oben, negativ nach unten. Solange **q am Ende** nicht geändert wird, folgt es **q am Anfang**; eine konstante Last braucht also nur einen Wert. Eine neue Streckenlast beginnt mit −500 N/m. |
| **±** | Kehrt das Vorzeichen des Werts daneben um. |

Bei mehreren Abschnitten haben Start und Ende je ein eigenes **Gemessen ab**. Ab einem Abschnitt gemessen heißen die Felder **Abstand Start** und **Abstand Ende**. Die Optionen funktionieren wie im Lagerdialog, siehe [Lager setzen und bearbeiten](../lager/lager-setzen.md).

Streckenlasten dürfen sich überlagern; SpanDraft addiert sie mit ihren Vorzeichen.

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Der Bereich muss 0 ≤ Start X < Ende X ≤ Balkenlänge erfüllen.* | Einen Anfang vor dem Ende eingeben, beide innerhalb des Balkens. |
| *Eine endliche Zahl eingeben.* | In **q am Anfang** und **q am Ende** je eine Zahl eingeben. |
| *Der Abstand darf höchstens so groß sein wie der Abschnitt.* | Einen Abstand eingeben, der in den gewählten Abschnitt passt. |
