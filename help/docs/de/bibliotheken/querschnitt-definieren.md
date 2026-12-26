# Form und Maße festlegen

Für ein Profil mit bekannter Geometrie berechnet SpanDraft die Querschnittswerte aus den Maßen. Die Formen sind idealisiert. Andere Profile lassen sich [aus einer CAD-Zeichnung importieren](cad-import.md). Wenn die Werte einer Profiltabelle maßgebend sind, können Sie diese [direkt eingeben](benutzerdefiniert.md).

## Die passende Form wählen { #form }

In der Bibliothek beginnt die Eingabe mit **Neuer Querschnitt**, am Balken mit **Neuen Querschnitt erstellen…**. Im Editor lässt sich die Form über die Auswahlliste oberhalb der Maße wechseln.

<div class="spandraft-reference-table">
<table>
  <thead><tr><th scope="col">Form</th><th scope="col">Benötigte Maße</th></tr></thead>
  <tbody>
    <tr><td><img src="../assets/forms/section_rectangle.svg" width="24" height="24" alt="">Rechteck</td><td>Breite <i>b</i> und Höhe <i>h</i></td></tr>
    <tr><td><img src="../assets/forms/section_rectangular_tube.svg" width="24" height="24" alt="">Rechteckrohr</td><td>Außenbreite <i>b</i>, Außenhöhe <i>h</i>, Wanddicke <i>t</i> und Außenradius <i>r</i></td></tr>
    <tr><td><img src="../assets/forms/section_circle.svg" width="24" height="24" alt="">Kreis</td><td>Durchmesser <i>d</i></td></tr>
    <tr><td><img src="../assets/forms/section_round_tube.svg" width="24" height="24" alt="">Rundrohr</td><td>Außendurchmesser <i>D</i> und Wanddicke <i>t</i></td></tr>
    <tr><td><img src="../assets/forms/section_i_profile.svg" width="24" height="24" alt="">I/H-Profil</td><td rowspan="3">Gesamthöhe <i>h</i>, Breite <i>b</i>, Stegdicke, Flanschdicke und Ausrundungsradius <i>r</i></td></tr>
    <tr><td><img src="../assets/forms/section_u_profile.svg" width="24" height="24" alt="">U-Profil</td></tr>
    <tr><td><img src="../assets/forms/section_t_profile.svg" width="24" height="24" alt="">T-Profil</td></tr>
    <tr><td><img src="../assets/forms/section_angle_profile.svg" width="24" height="24" alt="">Winkelprofil</td><td>Breite <i>b</i>, Höhe <i>h</i>, gemeinsame Schenkeldicke <i>t</i> und Innenradius <i>r</i></td></tr>
  </tbody>
</table>
</div>

## Maße in der Vorschau prüfen { #eingeben }

Beim Winkelprofil reichen beide Schenkelmaße bis zur Außenkante. Im Beispiel ist der waagerechte Schenkel 60 mm breit und der senkrechte 100 mm hoch. Die Dicke von 8 mm ist in beiden Maßen enthalten.

<figure class="spandraft-window"><a href="../assets/screenshots/profilmasse.png"><img src="../assets/screenshots/profilmasse.png" alt="Winkelprofil mit den Eingaben b = 60 mm, h = 100 mm, t = 8 mm und r = 0 mm neben der bemaßten Vorschau."></a></figure>

Mit *r* = 0 bleiben die Ecken scharf. Beim Rechteckrohr geben Sie den **Außenradius** an. SpanDraft zieht für den Innenradius die Wanddicke ab. Ist der Außenradius kleiner als die Wanddicke, bleibt die Innenecke scharf.

Die Achsen in der Vorschau gehören zum [Querschnitt](querschnittswerte.md). Soll das Profil im Balken gedreht liegen, bleibt die Geometrie unverändert. Dafür gibt es die [Einbaulage](../modell/einbaulage.md).

## Warum passt die Vorschau nicht zur Eingabe? { #meldungen }

Bei unvollständigen oder unzulässigen Maßen bleibt die letzte gültige Vorschau sichtbar. Prüfen Sie die markierte Eingabe zusammen mit den angrenzenden Maßen.

- **Rohr ohne Öffnung.** Bei 40 mm Außendurchmesser müssen beide Wände zusammen dünner als 40 mm sein. Eine Wanddicke von 20 mm schließt die Öffnung vollständig.
- **Kein Platz für den Steg.** Beim I/H-Profil muss zwischen beiden Flanschen Höhe für den Steg bleiben.
- **Radius zu groß.** Die Rundung muss in die Öffnung oder den Überstand passen. Mit *r* = 0 lässt sich zunächst die übrige Geometrie prüfen.

## Name und Übernahme { #name }

Der automatische Name folgt Form und Maßen. Der Stift neben dem Namen erlaubt eine eigene Bezeichnung. **Automatischen Namen verwenden** stellt die Benennung nach Maßen wieder her.

In der Bibliothek sichert **Speichern** die Vorlage. Am Balken bringt **Am Balken verwenden** oder **Für … verwenden** den Entwurf auf die Abschnittskarte. Dort bleibt [das Speichern in der Bibliothek](querschnitte-verwalten.md#aus-projekt) eine eigene Entscheidung.
