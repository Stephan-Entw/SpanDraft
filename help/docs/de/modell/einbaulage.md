# Einbaulage festlegen

Ein hochkant eingebautes Rechteck biegt sich unter derselben vertikalen Last weniger durch als ein flach eingebautes. Bei 45° kann es zusätzlich seitlich ausweichen. Die Einbaulage dreht das Profil im Abschnitt und lässt die Bibliotheksvorlage unverändert.

## Einbaulage ändern { #einbaulage-aendern }

<span id="help-installation-angle"></span>

Die Zeile **Einbaulage** erscheint nach der Profilwahl im Abschnitt. Im geöffneten Projekt erreichen Sie sie über **Datei → Balkenabschnitte …**.

Für einen freien Winkel öffnet **Anderer Winkel …** die Vorschau. Der Regler bietet ganze Grad an und dazu die Hauptachsenlagen **U** und **V**, falls das Profil sie hat. Jeder andere Winkel von −180° bis 180° lässt sich direkt eingeben, auch mit Nachkommastellen. Bei [manuellen Querschnitten](#manuell) ist die Auswahl eingeschränkt.

**Erstellen** oder **Übernehmen** bestätigt den Entwurf. Beim Duplizieren eines Abschnitts bleibt seine Einbaulage erhalten.

<figure class="spandraft-detail" style="--screenshot-width: 34rem"><img src="../assets/screenshots/einbaulage-auswahl.png" alt="Zeile Einbaulage der Abschnittsbearbeitung mit den Voreinstellungen 0° und 90° sowie Anderer Winkel"></figure>

<figure class="spandraft-detail" style="--screenshot-width: 34rem"><img src="../assets/screenshots/einbaulage-winkel.png" alt="Geöffneter Einbauwinkel mit gedrehter Vorschau für 30°, Zahlenfeld mit 30 und Schieberegler von −180° bis 180°"></figure>

## Winkel und Bezugsachsen { #winkelvorschau }

Der Einbauwinkel wird um die Balkenachse *x* gemessen. **0°** ist die gespeicherte Ausrichtung des Querschnitts. Die Bezugsachsen sind global: *x* verläuft längs des Balkens, *y* seitlich und *z* vertikal nach oben. Positive Winkel drehen von +*y* nach +*z* um +*x*. Die Vorschau dreht die Querschnittsform; die festen Bezugsachsen bleiben stehen.

<figure class="spandraft-orientation" aria-labelledby="einbaulage-vergleich-titel">
  <figcaption id="einbaulage-vergleich-titel">Rechteck 40 × 80 mm, Blick vom positiven x-Ende: Die festen Achsen bleiben, nur der Querschnitt dreht sich.</figcaption>
  <div class="orientation-convention">
    <svg viewBox="0 0 28 28" aria-hidden="true"><path d="M25 14 A11 11 0 0 0 14 3" fill="none" stroke="#5E6878" stroke-width="1.6" stroke-linecap="round"/><polygon points="6,3 14,0 14,6" fill="#5E6878"/></svg>
    <span>+α dreht von +y nach +z: gegen den Uhrzeigersinn</span>
  </div>
  <div class="orientation-grid">
    <div class="orientation-item">
      <svg class="orientation-art" viewBox="0 0 180 138" role="img" aria-label="Rechteck 40 mal 80 Millimeter bei 0 Grad: hochkant mit 80 Millimetern in vertikaler Richtung.">
        <line class="orientation-axes" x1="14" y1="70" x2="157" y2="70"/><polygon class="orientation-arrow" points="156,65 170,70 156,75"/>
        <line class="orientation-axes" x1="90" y1="131" x2="90" y2="23"/><polygon class="orientation-arrow" points="85,22 90,8 95,22"/>
        <rect class="orientation-shape" x="70" y="30" width="40" height="80" rx="1.5"/>
        <text class="orientation-axis-label" x="172" y="74">y</text><text class="orientation-axis-label" x="101" y="22">z</text>
      </svg>
      <div class="orientation-heading"><strong>0°</strong><span class="orientation-badge">entkoppelt</span></div>
      <span class="orientation-note">hochkant<br>80 mm vertikal</span>
    </div>
    <div class="orientation-item">
      <svg class="orientation-art" viewBox="0 0 180 138" role="img" aria-label="Rechteck 40 mal 80 Millimeter bei 45 Grad: schräg gestellt, um 45 Grad gegen den Uhrzeigersinn gedreht.">
        <line class="orientation-axes" x1="14" y1="70" x2="157" y2="70"/><polygon class="orientation-arrow" points="156,65 170,70 156,75"/>
        <line class="orientation-axes" x1="90" y1="131" x2="90" y2="23"/><polygon class="orientation-arrow" points="85,22 90,8 95,22"/>
        <rect class="orientation-shape" x="70" y="30" width="40" height="80" rx="1.5" transform="rotate(-45 90 70)"/>
        <text class="orientation-axis-label" x="172" y="74">y</text><text class="orientation-axis-label" x="101" y="22">z</text>
      </svg>
      <div class="orientation-heading"><strong>45°</strong><span class="orientation-badge is-coupled">gekoppelt</span></div>
      <span class="orientation-note">schräg<br>Biegung in beiden Richtungen</span>
    </div>
    <div class="orientation-item">
      <svg class="orientation-art" viewBox="0 0 180 138" role="img" aria-label="Rechteck 40 mal 80 Millimeter bei 90 Grad: flach liegend mit 40 Millimetern in vertikaler Richtung.">
        <line class="orientation-axes" x1="14" y1="70" x2="157" y2="70"/><polygon class="orientation-arrow" points="156,65 170,70 156,75"/>
        <line class="orientation-axes" x1="90" y1="131" x2="90" y2="23"/><polygon class="orientation-arrow" points="85,22 90,8 95,22"/>
        <rect class="orientation-shape" x="50" y="50" width="80" height="40" rx="1.5"/>
        <text class="orientation-axis-label" x="172" y="74">y</text><text class="orientation-axis-label" x="101" y="22">z</text>
      </svg>
      <div class="orientation-heading"><strong>90°</strong><span class="orientation-badge">entkoppelt</span></div>
      <span class="orientation-note">flach<br>40 mm vertikal</span>
    </div>
  </div>
</figure>

## Voreinstellungen und Hauptachsen { #voreinstellungen }

Angeboten werden nur Lagen, die sich sichtbar unterscheiden. Sieht ein Profil nach einer Drehung wieder gleich aus, erscheint diese Lage nicht noch einmal:

- **Rechteck mit ungleichen Seiten:** 0° und 90°.
- **Quadrat:** zusätzlich 45°; die Hauptsteifigkeiten sind gleich, die Biegung bleibt auch in schrägen Lagen entkoppelt.
- **Winkelprofil:** Die gespeicherten *y*- und *z*-Achsen sind nicht seine Hauptachsen. **U** und **V** richten jeweils eine Hauptachse vertikal aus, die andere liegt seitlich. Die Biegung ist in beiden Lagen entkoppelt, die vertikale Biegesteifigkeit unterscheidet sich. Den Hauptachsenwinkel müssen Sie nicht selbst berechnen.
- **Rundmaterial und Rundrohr:** keine Winkelwahl, weil jede Drehung gleichwertig ist.
- **Importiertes Profil:** dieselbe Auswahl wie bei einer Grundform mit gleicher Symmetrie. Ein quadratisches Nutprofil zeigt zum Beispiel 0° und 45°, ein Profil ohne Symmetrie alle vier Vierteldrehungen.

## Wann die Biegung gekoppelt ist { #kopplung }

**Eine Drehung allein koppelt die Biegung nicht.** Maßgebend sind die Querschnittsform und die tatsächliche Lage. Gekoppelt bedeutet: Die Krümmung in einer Biegerichtung hängt auch vom Biegemoment in der anderen Richtung ab.

Entkoppelt heißt nicht, dass nur eine Biegerichtung möglich wäre – die beiden Richtungen beeinflussen sich lediglich nicht. Bei dem Rechteck oben sind 0° und 90° entkoppelt, haben aber unterschiedliche Biegesteifigkeiten; 45° koppelt beide Richtungen. Bei gleichen Hauptsteifigkeiten, etwa bei einem Quadrat, bleibt die Biegung unabhängig von der Einbaulage entkoppelt.

Ob der gesamte Balken seitlich ausweicht, hängt zusätzlich von Lasten, Lagerung und weiteren Abschnitten ab. Beim [Kragarm bei 45°](../beispiele/kragarm.md#einbaulage-experiment) erzeugt die rein vertikale Last sowohl eine vertikale als auch eine seitliche Durchbiegung. Die ausführliche Mechanik erläutert die Website unter [Rechenmodell und Annahmen](https://spandraft.com/de/technik/rechenmodell-und-annahmen/).

## Warum sind manche Winkel gesperrt? { #manuell }

<span id="manuelle-einbaulagen"></span>

Sobald ein Abschnitt manuelle Querschnittswerte verwendet, müssen alle Abschnitte entkoppelt bleiben. Für ein Rechteck mit ungleichen Seiten eignen sich beispielsweise 0° oder 90°, für ein Winkelprofil die Hauptachsenlagen **U** oder **V**. Welche Lagen zur Verfügung stehen, zeigt die [Übersicht für benutzerdefinierte Querschnitte](../bibliotheken/benutzerdefiniert.md#kombinationen).

### Querschnitt wechseln { #querschnitt-wechseln }

Beim Wechsel des Querschnitts kann sich die Einbaulage ändern, wenn die bisherige Lage nicht mehr zulässig ist. SpanDraft passt nur die Lage des bearbeiteten Abschnitts an. Schnellauswahl, Bibliothek und Editor nennen den bisherigen und den neuen Winkel schon vor der Übernahme. Danach steht der Hinweis auf der Abschnittskarte, bis Sie den Abschnitt drehen oder den Querschnitt wechseln. Prüfen und korrigieren Sie sie dort, bevor Sie mit **Erstellen** oder **Übernehmen** bestätigen; **Abbrechen** verwirft den Entwurf.

Im Querschnittseditor macht erst **Am Balken verwenden** beziehungsweise **Für Abschnitt … verwenden** die neue Lage wirksam. Eine andere Form beginnt dort in ihrer üblichen Ausgangslage. Neben manuellen Abschnitten ist das eine zulässige entkoppelte Lage, und auch diese Anpassung wird angezeigt.

Gibt es keine zulässige Lage, ist die Auswahl blockiert und nennt den Grund. Wählen Sie dann einen anderen Querschnitt oder entfernen Sie den manuellen Abschnitt. Bibliotheksvorlagen speichern nur die Geometrie, keine Einbaulage.

## Ergebnisse und Bericht { #ergebnisse }

Die Einbaulage ist keine Darstellungsoption: Sie kann Durchbiegung, Schnittgrößen, Lagerreaktionen, Biegespannung und Sicherheitsfaktor verändern. Welche [Ergebnisebene](../ergebnisse/diagramme.md#ergebnisebene) verfügbar ist, erklärt *Diagramme*. Im [Abschnittsvergleich](../ergebnisse/kennwerte.md) sehen Sie, ob nach der Drehung ein anderer Abschnitt maßgebend ist. Der [Bericht](../bericht.md) zeigt stets die drei vertikalen Diagramme; bei geometrischen Abschnitten erscheinen die installierten Werte *I*<sub>y</sub>, *I*<sub>z</sub> und *I*<sub>yz</sub>, außer bei Kreis oder Rundrohr zusätzlich Einbauwinkel und Ausrichtung.
