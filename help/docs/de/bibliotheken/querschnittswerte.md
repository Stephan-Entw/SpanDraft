# Querschnittswerte und Achsen

Beim Vergleich zweier Profile kommt es auf die Achse an. Beim Winkelprofil stehen deshalb zwei Werteblöcke unter der Zeichnung. Die Buchstaben über den Spalten entsprechen den Achsen in der Vorschau.

<div class="spandraft-reading">
  <figure class="spandraft-window"><a href="../assets/screenshots/profilachsen.png"><img src="../assets/screenshots/profilachsen.png" alt="Winkel 60 × 100 × 8 mm mit Bezugsachsen y und z und um 19,9° gedrehten Hauptachsen u und v. Die Tabelle darunter zeigt die zugehörigen Querschnittswerte."></a></figure>
  <div>
    <p><strong>Bezugsachsen y und z</strong></p>
    <p>Beim abgebildeten Winkel verläuft <i>y</i> parallel zum kurzen Schenkel und <i>z</i> parallel zum langen. Diese beiden Spalten finden Sie auch in der Bibliotheksliste.</p>
    <p><strong>Hauptachsen u und v</strong></p>
    <p>Um <i>u</i> ist das Profil mit <i>I</i> = 1,39 · 10⁶ mm⁴ am steifsten, um <i>v</i> mit 207 260 mm⁴ am nachgiebigsten.</p>
    <p><strong>Winkel α (y → u)</strong></p>
    <p>Die starke Hauptachse liegt hier um 19,9° gegen <i>y</i> gedreht. Dieser Winkel ergibt sich aus der Form. Wie der Winkelstahl im Balken liegt, bestimmt die Einbaulage.</p>
  </div>
</div>

## Welche Größe brauche ich? { #werte }

<div class="spandraft-reference-table">
<table>
  <thead><tr><th scope="col">Größe</th><th scope="col">Bedeutung für den Vergleich</th></tr></thead>
  <tbody>
    <tr><td>Fläche <i>A</i></td><td>Bestimmt zusammen mit der Dichte die Masse je Länge. Die Fläche bleibt beim Drehen gleich.</td></tr>
    <tr><td>Flächen&shy;trägheits&shy;moment <i>I</i></td><td>Maß für den geometrischen Anteil der Biegesteifigkeit um die angegebene Achse.</td></tr>
    <tr><td>Deviationsmoment <i>I</i><sub>yz</sub></td><td>Beim Winkelprofil zeigt der Wert ungleich null, dass <i>y</i> und <i>z</i> keine Hauptachsen sind. In den Hauptachsen verschwindet das Deviationsmoment.</td></tr>
    <tr><td>Widerstands&shy;moment <i>W</i></td><td>Je kleiner das Widerstandsmoment, desto höher die Randspannung bei gleichem Biegemoment um eine einzelne Hauptachse.</td></tr>
  </tbody>
</table>
</div>

## Warum zeigt die Liste nur ein W? { #widerstandsmomente }

Die Zeichen **+** und **−** bezeichnen die beiden Seiten des Querschnitts. Bei Biegung um *y* liegt die Plusseite in positiver *z*-Richtung, bei Biegung um *z* in positiver *y*-Richtung. Beide Widerstandsmomente sind positive Größen.

Beim Winkelprofil steht in der Spalte *y* für *W*⁺ der Wert **18 985 mm³**, für *W*⁻ dagegen **36 424 mm³**. Die [Bibliotheksliste](../modell/querschnittsbibliothek.md#vergleich) zeigt je Achse den kleineren Wert, hier also 18 985 mm³. Bei einem Rechteck sind beide Seiten gleich.

Für die [Biegespannung](../ergebnisse/spannung-sicherheit.md) im eingebauten Profil sind auch die [Einbaulage](../modell/einbaulage.md) und die auftretenden Momentenkomponenten maßgebend.
