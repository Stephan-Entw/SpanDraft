# Balken und Abschnitte

Der Balken ist eine Kette von Abschnitten. Jeder Abschnitt hat seine eigene Länge, seinen [Querschnitt](querschnitt.md) mit Biegeachse und seinen [Werkstoff](werkstoff.md). Innerhalb eines Abschnitts sind sie konstant, an der Grenze zum nächsten ändern sie sich sprunghaft. Die Balkenlänge ist die Summe der Abschnittslängen.

Abschnitte werden auf der Seite [Neues Projekt](../projekt/neues-projekt.md) und in den [Projekteigenschaften](../projekt/projekteigenschaften.md) bearbeitet. Das Bild zeigt das Beispiel [Abgesetzte Welle](../beispiele/abgesetzte-welle.md).

<figure class="spandraft-window">
  <a href="../assets/screenshots/abschnitte.png"><img src="../assets/screenshots/abschnitte.png" alt="Projekteigenschaften der abgesetzten Welle mit drei Abschnitten"></a>
  <ol class="spandraft-callouts">
    <li class="bottom start" data-anchor="abschnitte#laenge"><a href="#abschnitt"><b>Länge</b><span>des Abschnitts</span></a></li>
    <li class="bottom high" data-anchor="abschnitte#querschnitt"><a href="querschnitt.md"><b>Querschnitt</b><span>mit Biegeachse</span></a></li>
    <li class="bottom" data-anchor="abschnitte#werkstoff"><a href="werkstoff.md"><b>Werkstoff</b><span>mit E und Festigkeit</span></a></li>
    <li class="bottom high end" data-anchor="abschnitte#hinzufuegen"><a href="#abschnitt"><b>Abschnitt hinzufügen</b><span>am Balkenende</span></a></li>
  </ol>
</figure>

## Ein Abschnitt { #abschnitt }

| Feld | Bedeutung |
| --- | --- |
| **Länge** | Länge des Abschnitts, größer als null. |
| **Querschnitt** | Form, Maße und Biegeachse. **Ändern ›** öffnet die Auswahl, siehe [Querschnitt](querschnitt.md). |
| **Werkstoff** | Elastizitätsmodul und Festigkeitskennwert. **Ändern ›** öffnet die Auswahl, siehe [Werkstoff](werkstoff.md). |
| **···** | Menü mit **Abschnitt davor einfügen**, **Abschnitt danach einfügen**, **Duplizieren** und **Löschen**. Der letzte verbliebene Abschnitt lässt sich nicht löschen. |

**Abschnitt hinzufügen** hängt einen leeren Abschnitt am Balkenende an. Er braucht wie jeder Abschnitt Länge, Querschnitt und Werkstoff.

## In der Skizze

Die [Skizze](../oberflaeche/skizze.md) zeigt jede Abschnittsgrenze als Querstrich im Balken und darunter die Abschnitte mit ihren Nummern.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-abschnitte.png" alt="Balken aus drei Abschnitten mit je 100 mm in der Skizze"></figure>

Hat der Balken nur einen Abschnitt, lässt sich seine Länge auch direkt in der Skizze ändern, siehe [Balkenlänge](../oberflaeche/skizze.md#balkenlaenge). Ändert sich ein Abschnitt, bleiben Lager, Lasten und Gelenke an ihrer Stelle im Abschnitt, ab dem sie gemessen werden, siehe [Gemessen ab](lager/lager-setzen.md#gemessen-ab).

Bei mehreren Abschnitten nennt die Projektübersicht den **maßgebenden Abschnitt**, siehe [Spannung und Sicherheit](../ergebnisse/spannung-sicherheit.md).

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Eine endliche Länge größer als null eingeben.* | Eine positive Länge eingeben. |
| *Die Änderung ist nicht möglich, weil sonst diese Elemente ungültig würden: …* | Die genannten Elemente lägen außerhalb ihres Abschnitts oder des Balkens. Sie zuerst verschieben. |
