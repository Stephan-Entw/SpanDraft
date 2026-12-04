# Querschnitt

Jeder Abschnitt hat einen Querschnitt. Aus seiner Form und seinen Maßen berechnet SpanDraft die Querschnittswerte, also Fläche, Flächenträgheitsmomente und Widerstandsmomente. Gerechnet wird um eine gewählte Biegeachse. Ausgewählt wird der Querschnitt auf der Abschnittskarte mit **Querschnitt auswählen** oder **Ändern ›**, siehe [Balken und Abschnitte](balken-abschnitte.md).

<figure class="spandraft-window">
  <a href="../assets/screenshots/querschnitt.png"><img src="../assets/screenshots/querschnitt.png" alt="Querschnitt Rechteck 40 × 80 mm mit Ansicht und berechneten Werten"></a>
  <ol class="spandraft-callouts">
    <li class="top high start" data-anchor="querschnitt#name"><a href="#name"><b>Name</b><span>automatisch oder eigener</span></a></li>
    <li class="top" data-anchor="querschnitt#ansicht"><a href="#eingeben"><b>Querschnittsansicht</b><span>mit Maßen und Achsen</span></a></li>
    <li class="top high end" data-anchor="querschnitt#werte"><a href="#biegeachse"><b>Querschnittswerte</b><span>und Wahl der Biegeachse</span></a></li>
    <li class="bottom start" data-anchor="querschnitt#eingaben"><a href="#eingeben"><b>Form und Abmessungen</b><span>und eigene Bibliothek</span></a></li>
  </ol>
</figure>

## Form wählen { #form }

Ein neuer Querschnitt beginnt mit der Wahl der Form. Bei einem vorhandenen öffnet **Ändern ›** neben der Form dieselbe Auswahl.

<figure class="spandraft-window"><img src="../assets/screenshots/querschnitt-formen.png" alt="Auswahl der Querschnittsformen"></figure>

| Form | Abmessungen |
| --- | --- |
| **Rechteck** | Höhe, Breite |
| **Rechteckrohr** | Höhe, Breite, Wanddicke, Außenradius |
| **Kreis** | Durchmesser |
| **Rundrohr** | Außendurchmesser, Wanddicke |
| **I/H-Profil**, **U-Profil**, **T-Profil** | Höhe, Breite, Stegdicke, Flanschdicke, Radius zwischen Steg und Flansch |
| **Winkelprofil** | Höhe, Breite, Dicke, Innenradius |
| **Benutzerdefiniert (A/I/W)** | Querschnittswerte direkt, siehe [unten](#benutzerdefiniert) |

Die Formen sind idealisiert und keine Profile aus einem Normen- oder Herstellerkatalog. Ein Radius von null bedeutet eine scharfe Ecke.

## Abmessungen eingeben { #eingeben }

Links stehen die Abmessungen der Form. Die **Querschnittsansicht** in der Mitte zeichnet den Querschnitt mit seinen Maßen und den Achsen *y* und *z*. Sind Eingaben unvollständig oder ungültig, zeigt sie die letzte gültige Form und darüber *Letzte gültige Vorschau · aktuelle Eingabe unvollständig oder ungültig*.

**In Bibliothek speichern** legt den Querschnitt in **Meine Querschnitte** ab. Unter **Aus meiner Bibliothek** stehen die gespeicherten Querschnitte derselben Form; ein Klick übernimmt einen davon.

## Biegeachse { #biegeachse }

Rechts stehen die **Berechneten Querschnittswerte**: die **Querschnittsfläche** *A* und je Achse das **Flächenträgheitsmoment** *I* und die **Widerstandsmomente** *W*<sup>+</sup> und *W*<sup>−</sup> für die beiden Seiten des Querschnitts. Die Auswahl der Achse legt fest, um welche Achse der Balken biegt. Die Werte dieser Achse gehen in die Berechnung ein.

Standardprofile haben die Achsen *y-y* (starke Achse) und *z-z* (schwache Achse), Winkelprofile die Hauptachsen *u-u* und *v-v*. Sind beide Achsen gleich, wie beim Kreis, heißen sie *gleichwertig*. Die Abschnittskarte zeigt die gewählte Achse, zum Beispiel *Biegeachse y-y · gleichwertig*.

## Name { #name }

SpanDraft benennt den Querschnitt aus Form und Maßen, zum Beispiel *Rechteck 40 × 80 mm*. Ein Klick auf den Namen macht ihn bearbeitbar; **Automatischen Namen verwenden** stellt den berechneten Namen wieder her.

## Benutzerdefinierter Querschnitt { #benutzerdefiniert }

**Benutzerdefiniert (A/I/W)** nimmt Querschnittswerte direkt auf, etwa aus einer Profiltabelle. Unter **Achsenkonfiguration** wird gewählt, für welche Achsen Werte vorliegen: *y-y*, *z-z*, *u-u*, *v-v*, *y-y / z-z* oder *u-u / v-v*. Je Achse werden *I* und ein *W* eingegeben; *W*<sup>+</sup> und *W*<sup>−</sup> sind dann gleich. Ein solcher Querschnitt hat keine Form, darum zeigt der Bericht keine Zeichnung.

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Eine endliche Zahl größer als null eingeben.* | Einen positiven Wert eingeben. |
| *Eine endliche Zahl größer oder gleich null eingeben.* | Einen Radius ab null eingeben. |
| *Diese Parameter ergeben keinen gültigen, darstellbaren Querschnitt. Abmessungen und Radien prüfen.* | Die Maße so wählen, dass eine Form entsteht. |
| *Die Dicke muss eine positive Öffnung bzw. einen Schenkelüberstand lassen.* | Eine kleinere Wanddicke oder Dicke eingeben. |
| *Der Steg muss dünner als die Profilbreite sein.* | Eine kleinere Stegdicke eingeben. |
| *Die Flansche müssen eine positive freie Steghöhe lassen.* | Kleinere Flanschdicken oder eine größere Höhe eingeben. |
| *Der Radius muss in die verfügbare Öffnung bzw. den Überstand passen.* | Einen kleineren Radius eingeben. |
| *Wählen Sie bitte die Achse für die Berechnung.* | Eine Biegeachse wählen. |
| *Einen Querschnittnamen eingeben.* | Einen Namen eingeben oder **Automatischen Namen verwenden**. |
| *Dieser Name existiert bereits in Ihrer Bibliothek. Einen anderen Namen wählen.* | Beim Speichern in die Bibliothek einen anderen Namen wählen. |
