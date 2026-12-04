# Balken und Abschnitte

Der Balken ist eine Kette von Abschnitten. Jeder Abschnitt hat seine eigene Länge, seinen [Querschnitt](querschnitt.md) mit Biegeachse und seinen [Werkstoff](werkstoff.md). Innerhalb eines Abschnitts sind sie konstant, an der Grenze zum nächsten ändern sie sich sprunghaft. Die Balkenlänge ist die Summe der Abschnittslängen.

Sie legen Abschnitte beim [Erstellen des Projekts](../projekt/projekt-erstellen-bearbeiten.md) an und ändern sie später in den Projekteigenschaften. Das Bild zeigt das Beispiel [Abgesetzte Welle](../beispiele/abgesetzte-welle.md).

<figure class="spandraft-window single-row">
  <a href="../assets/screenshots/abschnitte.png"><img src="../assets/screenshots/abschnitte.png" alt="Projekteigenschaften der abgesetzten Welle mit drei Abschnitten"></a>
  <ol class="spandraft-callouts">
    <li class="bottom" data-anchor="abschnitte#laenge"><a href="#abschnitt"><b>Länge</b><span>des Abschnitts</span></a></li>
    <li class="bottom" data-anchor="abschnitte#querschnitt"><a href="querschnitt.md"><b>Querschnitt</b><span>mit Biegeachse</span></a></li>
    <li class="bottom material" data-anchor="abschnitte#werkstoff"><a href="werkstoff.md"><b>Werkstoff</b><span>mit E und Festigkeit</span></a></li>
    <li class="bottom add-segment" data-anchor="abschnitte#hinzufuegen"><a href="#abschnitt"><b>Abschnitt hinzufügen</b><span>am Balkenende</span></a></li>
  </ol>
</figure>

## Abschnitte ändern { #abschnitt }

**Abschnitt hinzufügen** hängt am Balkenende einen leeren Abschnitt an. Über **···** lässt sich ein Abschnitt auch davor oder danach einfügen. **Duplizieren** setzt unmittelbar hinter dem gewählten Abschnitt eine Kopie mit derselben Länge, demselben Querschnitt und Werkstoff ein. Lager, Lasten und Gelenke werden dabei nicht kopiert. Der letzte verbliebene Abschnitt lässt sich nicht löschen.

Die Skizze zeigt Abschnittsgrenzen und Abschnittsnummern für die Zuordnung der Eingaben und Ergebnisse.

<figure class="spandraft-sketch"><img src="../assets/screenshots/skizze-abschnitte.png" alt="Balken aus drei Abschnitten mit je 100 mm in der Skizze"></figure>

Bevor Sie Abschnitte kürzen oder entfernen, prüfen Sie, welche Elemente [daran gebunden sind](skizze.md#gemessen-ab). Für die Bewertung jedes Abschnitts verwendet SpanDraft dessen eigene [Biegeachse und Festigkeit](../ergebnisse/spannung-sicherheit.md).
