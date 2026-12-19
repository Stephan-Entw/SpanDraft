# Benutzerdefinierter Querschnitt

Mit **Neuer Querschnitt → Benutzerdefiniert** übernehmen Sie Fläche, Flächenträgheitsmoment und Widerstandsmoment direkt aus einer Profiltabelle. Eine Zeichnung des Profils steht dann weder in der Vorschau noch im Bericht zur Verfügung.

SpanDraft rechnet mit der gewählten Achse für die vertikale Biegung. Die seitliche Durchbiegung bleibt null. Wenn Sie die seitliche Auslenkung eines gedrehten Profils untersuchen möchten, benötigen Sie eine [geometrische Form](querschnitt-definieren.md).

## Werte aus einer Profiltabelle übernehmen { #eingabe }

Wählen Sie unter **Achsenkonfiguration** die Bezeichnungen Ihrer Tabelle. Für eine einzelne Achse stehen **y-y**, **z-z**, **u-u** und **v-v** zur Verfügung. Mit **y-y / z-z** oder **u-u / v-v** speichern Sie beide Achsen und können am Balken die passende wählen.

Zur Kontrolle dient ein Rechteck mit 40 mm Breite und 60 mm Höhe. Die Achse *y* verläuft parallel zur Breite. Die Profiltabelle verwendet Zentimeter, die Eingabefelder hier Millimeter.

<div class="spandraft-reference-table numeric">
<table>
  <thead><tr><th scope="col">Kennwert</th><th scope="col">Profiltabelle</th><th scope="col">Eingabe in SpanDraft</th></tr></thead>
  <tbody>
    <tr><td>Fläche <i>A</i></td><td>24 cm²</td><td>2 400 mm²</td></tr>
    <tr><td><i>I</i><sub>y</sub></td><td>72 cm⁴</td><td>720 000 mm⁴</td></tr>
    <tr><td><i>W</i><sub>y</sub></td><td>24 cm³</td><td>24 000 mm³</td></tr>
    <tr><td><i>I</i><sub>z</sub></td><td>32 cm⁴</td><td>320 000 mm⁴</td></tr>
    <tr><td><i>W</i><sub>z</sub></td><td>16 cm³</td><td>16 000 mm³</td></tr>
  </tbody>
</table>
</div>

Für diese Tabelle passt **y-y / z-z**. Die Fläche wird nur einmal eingegeben. Prüfen Sie die [Einheiten](../einstellungen.md#einheiten) direkt an den Feldern. Bei der Umrechnung von cm⁴ in mm⁴ beträgt der Faktor 10 000, bei cm³ in mm³ dagegen 1 000.

**Zwei Widerstandsmomente für dieselbe Achse?** SpanDraft übernimmt pro Achse nur ein *W* und verwendet es für beide Randseiten. Unterschiedliche [Werte für W⁺ und W⁻](querschnittswerte.md#widerstandsmomente) lassen sich so nicht getrennt abbilden.

Mit **Speichern** steht das Profil als Vorlage bereit. Die Wahl der Biegeachse gehört zum [Abschnitt](../modell/querschnitt.md).

## Warum ist eine Einbaulage gesperrt? { #kombinationen }

Sobald ein Abschnitt manuelle Werte verwendet, müssen alle anderen Abschnitte vertikale und seitliche Biegung voneinander entkoppeln. Das gilt auch dann, wenn für das manuelle Profil zwei Achsen vorliegen.

<div class="spandraft-reference-table">
<table>
  <thead><tr><th scope="col">Weiterer Abschnitt</th><th scope="col">Mögliche Kombination</th></tr></thead>
  <tbody>
    <tr><td>Ebenfalls benutzerdefiniert</td><td>Je Abschnitt eine der hinterlegten Achsen wählen.</td></tr>
    <tr><td>Rechteck mit ungleichen Seiten</td><td>0°, 90°, 180° oder −90°. Bei 45° sind die Biegerichtungen gekoppelt.</td></tr>
    <tr><td>Winkelprofil</td><td>Hauptachsenlagen <strong>U</strong> oder <strong>V</strong> und die dazu um 90° versetzten Lagen. Die Stellung 0° kann gesperrt sein.</td></tr>
    <tr><td>Kreis, Rundrohr oder Quadrat</td><td>Beide Hauptsteifigkeiten sind gleich. Die Orientierung verursacht keine Kopplung. Bei runden Profilen entfällt die Winkelwahl.</td></tr>
  </tbody>
</table>
</div>

Für andere Formen mit unterschiedlichen Hauptsteifigkeiten muss eine Hauptachse entlang der globalen *y*- oder *z*-Achse liegen. Maßgebend sind die auf der Abschnittskarte angebotenen Lagen. Gerundete Tabellenwerte können gleich aussehen, obwohl sich die Steifigkeiten unterscheiden.

**Benutzerdefiniert ist nicht verfügbar?** Prüfen Sie die [Einbaulage](../modell/einbaulage.md#einbaulage-aendern) der übrigen Abschnitte. Wenn die gekoppelte Lage erhalten bleiben soll, verwenden Sie für den neuen Abschnitt eine geometrische Form. Andernfalls richten Sie zuerst die betreffenden Profile entlang ihrer Hauptachsen aus.
