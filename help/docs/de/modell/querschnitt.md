# Querschnitt

Jeder Abschnitt hat einen Querschnitt. Aus seiner Form und seinen Maßen berechnet SpanDraft die Querschnittswerte, also Fläche, Flächenträgheitsmomente und Widerstandsmomente. Gerechnet wird um eine gewählte Biegeachse. Ausgewählt wird der Querschnitt auf der Abschnittskarte mit **Querschnitt auswählen** oder **Ändern ›**, siehe [Balken und Abschnitte](balken-abschnitte.md).

<figure class="spandraft-window single-row">
  <a href="../assets/screenshots/querschnitt.png"><img src="../assets/screenshots/querschnitt.png" alt="Querschnitt Rechteck 40 × 80 mm mit Ansicht und berechneten Werten"></a>
  <ol class="spandraft-callouts">
    <li class="top" data-anchor="querschnitt#name"><a href="#name"><b>Name</b><span>automatisch oder eigener</span></a></li>
    <li class="top" data-anchor="querschnitt#ansicht"><a href="#eingeben"><b>Querschnittsansicht</b><span>mit Maßen und Achsen</span></a></li>
    <li class="top" data-anchor="querschnitt#werte"><a href="#biegeachse"><b>Querschnittswerte</b><span>und Wahl der Biegeachse</span></a></li>
    <li class="bottom" data-anchor="querschnitt#eingaben"><a href="#eingeben"><b>Form und Abmessungen</b><span>und eigene Bibliothek</span></a></li>
  </ol>
</figure>

## Form wählen { #form }

Ein neuer Querschnitt beginnt mit der Wahl der Form. Bei einem vorhandenen öffnet **Ändern ›** neben der Form dieselbe Auswahl.

<figure class="spandraft-window"><img src="../assets/screenshots/querschnitt-formen.png" alt="Auswahl der Querschnittsformen"></figure>

Die Formen sind idealisiert und keine Profile aus einem Normen- oder Herstellerkatalog. Ein Radius von null bedeutet eine scharfe Ecke.

## Abmessungen eingeben { #eingeben }

Links stehen die Abmessungen der Form. Die **Querschnittsansicht** in der Mitte zeichnet den Querschnitt mit seinen Maßen und den Achsen *y* und *z*. Sind Eingaben unvollständig oder ungültig, zeigt sie die letzte gültige Form und darüber *Letzte gültige Vorschau · aktuelle Eingabe unvollständig oder ungültig*.

**In Bibliothek speichern** legt den Querschnitt in **Meine Querschnitte** ab. Unter **Aus meiner Bibliothek** stehen die gespeicherten Querschnitte derselben Form; ein Klick übernimmt einen davon.

## Biegeachse { #biegeachse }

Rechts stehen die **Berechneten Querschnittswerte**: die **Querschnittsfläche** *A* und je Achse das **Flächenträgheitsmoment** *I* und die **Widerstandsmomente** *W*<sup>+</sup> und *W*<sup>−</sup> für die beiden Seiten des Querschnitts. Die Auswahl der Achse legt fest, um welche Achse der Balken biegt.

Standardprofile haben geometrische Achsen *y-y* und *z-z*, Winkelprofile die Hauptachsen *u-u* und *v-v*. Für starke und schwache Achse sind die berechneten Werte maßgebend. Beim Kreis sind beide Achsen gleichwertig. Die Abschnittskarte zeigt die gewählte Achse, zum Beispiel *Biegeachse y-y · gleichwertig*.

Die Widerstandsmomente *W*<sup>+</sup> und *W*<sup>−</sup> gehören zu den beiden geometrischen Seiten der gewählten Biegeachse. Sie sind positive Kennwerte; die hochgestellten Zeichen kennzeichnen die Seite und nicht das Vorzeichen der Spannung.

Bei der Biegung um *y-y* bezeichnet *W*<sup>+</sup> die Seite in positiver *z*-Richtung, bei der Biegung um *z-z* die Seite in positiver *y*-Richtung. Bei Hauptachsen erfolgt die Zuordnung entsprechend den dargestellten Hauptachsen. Bei symmetrischen Querschnitten sind beide Widerstandsmomente gleich; bei asymmetrischen können sie unterschiedlich sein.

Für die [maximale Biegespannung](../ergebnisse/spannung-sicherheit.md) verwendet SpanDraft den Betrag des maßgebenden Biegemoments und das kleinere Widerstandsmoment der gewählten Achse: σ<sub>max</sub> = |*M*| / min(*W*<sup>+</sup>, *W*<sup>−</sup>).

!!! note "Die Biegeachse bestimmt die Berechnung"

    SpanDraft verwendet für die Berechnung das Flächenträgheitsmoment und die Widerstandsmomente der gewählten Biegeachse. Eine Änderung der Achse kann daher die Durchbiegung, die Biegespannung und den Sicherheitsfaktor verändern, obwohl der Querschnitt geometrisch unverändert bleibt.

## Name { #name }

SpanDraft benennt den Querschnitt aus Form und Maßen, zum Beispiel *Rechteck 40 × 80 mm*. Ein Klick auf den Namen macht ihn bearbeitbar; **Automatischen Namen verwenden** stellt den berechneten Namen wieder her.

## Benutzerdefinierter Querschnitt { #benutzerdefiniert }

**Benutzerdefiniert (A/I/W)** nimmt Querschnittswerte direkt auf, etwa aus einer Profiltabelle. Unter **Achsenkonfiguration** wird gewählt, für welche Achsen Werte vorliegen: *y-y*, *z-z*, *u-u*, *v-v*, *y-y / z-z* oder *u-u / v-v*. Je Achse werden *I* und ein *W* eingegeben; *W*<sup>+</sup> und *W*<sup>−</sup> sind dann gleich. Ein solcher Querschnitt hat keine Form, darum zeigt der Bericht keine Zeichnung.

## Wenn die Geometrie ungültig bleibt { #meldungen }

Prüfen Sie die Maße zusammen. Eine positive Wanddicke kann die Öffnung eines Rohres verschließen, positive Flanschdicken können die freie Steghöhe aufbrauchen. Verringern Sie in diesem Fall die betreffenden Dicken oder vergrößern Sie die Außenmaße. Passen Sie gegebenenfalls auch den Radius an den verbleibenden Überstand oder die Öffnung an. Die letzte gültige Vorschau im Editor kann in dieser Situation noch andere Maße zeigen.
