# Einbaulage

Die **Einbaulage** dreht einen Querschnitt um die Balkenachse. Sie legt fest, wie seine Flächenträgheitsmomente zu den globalen Biegerichtungen liegen und wie steif der Abschnitt bei gegebenem Werkstoff vertikal und seitlich wirkt; außerdem entscheidet sie, ob sich beide Biegerichtungen beeinflussen. Ein hochkant eingebautes Rechteck biegt sich unter derselben vertikalen Last deutlich weniger durch als ein flaches; bei 45° kann eine rein vertikale Last zusätzlich seitliche Biegung erzeugen. Die gespeicherte Querschnittsgeometrie bleibt unverändert.

## Einbaulage ändern { #einbaulage-aendern }

<span id="help-installation-angle"></span>

Die Einbaulage gehört zum einzelnen Abschnitt. Sie lässt sich beim Anlegen und später für jeden Abschnitt ändern:

1. Öffnen Sie die Abschnittsbearbeitung: unter **Neues Projekt** die Abschnittskarte oder im geöffneten Projekt den Stift am Abschnitt in **Modell** beziehungsweise **Datei › Balkenabschnitte …**.
2. Wählen Sie in der Zeile **Einbaulage** eine Voreinstellung oder **Anderer Winkel …**.
3. Bei **Anderer Winkel …** öffnet sich der **Einbauwinkel** mit Zahlenfeld und Regler von −180° bis 180°. Ohne manuelle Querschnitte ist jeder Winkel in diesem Bereich zulässig. Der Regler rastet beim Ziehen in der Nähe von 15°-Schritten ein; das ist eine Zieh-Hilfe. Exakte Zwischenwerte geben Sie im Zahlenfeld ein.
4. **Erstellen** oder **Übernehmen** bestätigt den Entwurf, **Abbrechen** verwirft die Änderungen. **Duplizieren** kopiert die komplette Einbaulage in den neuen Abschnitt.

Die Zeile **Einbaulage** zeigt die Voreinstellungen des Querschnitts und für freie Werte das Symbol mit dem eingestellten Winkel.

<figure class="spandraft-detail" style="--screenshot-width: 34rem"><img src="../assets/screenshots/einbaulage-auswahl.png" alt="Zeile Einbaulage der Abschnittsbearbeitung mit den Voreinstellungen 0° und 90° sowie Anderer Winkel"></figure>

Die Aufnahme zeigt die freie Eingabe von 30°: Der Querschnitt ist in der Vorschau tatsächlich gedreht, der Regler steht bei 30 und das Symbol neben **Anderer Winkel …** zeigt die gewählte Lage.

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

Welche Voreinstellungen angeboten werden, folgt der Querschnittsform:

- **Rechteck mit ungleichen Seiten:** 0° und 90°.
- **Quadrat:** zusätzlich 45°; bei zwei gleich großen Hauptsteifigkeiten bleibt die Biegung auch in schrägen Lagen entkoppelt.
- **Winkelprofil:** Die gespeicherten *y*- und *z*-Achsen sind nicht seine Hauptachsen. **U** und **V** richten jeweils eine Hauptachse vertikal aus, die andere liegt seitlich. Die Biegung ist in beiden Lagen entkoppelt, die vertikale Biegesteifigkeit unterscheidet sich. Den Hauptachsenwinkel müssen Sie nicht selbst berechnen.
- **Rundmaterial und Rundrohr:** keine Winkelwahl, weil jede Drehung gleichwertig ist.

## Wann die Biegung gekoppelt ist { #kopplung }

**Eine Drehung allein koppelt die Biegung nicht.** Maßgebend sind die Querschnittsform und die tatsächliche Lage. Gekoppelt bedeutet: Die Krümmung in einer Biegerichtung hängt auch vom Biegemoment in der anderen Richtung ab.

Entkoppelt heißt nicht, dass nur eine Biegerichtung möglich wäre – die beiden Richtungen beeinflussen sich lediglich nicht. Bei dem Rechteck oben sind 0° und 90° entkoppelt, haben aber unterschiedliche Biegesteifigkeiten; 45° koppelt beide Richtungen. Querschnitte mit annähernd gleichen Hauptsteifigkeiten bleiben auch schräg entkoppelt.

Ob der gesamte Balken seitlich ausweicht, hängt zusätzlich von Lasten, Lagerung und weiteren Abschnitten ab. Beim [Kragarm bei 45°](../beispiele/kragarm.md#einbaulage-experiment) erzeugt die rein vertikale Last sowohl eine vertikale als auch eine seitliche Durchbiegung. Die ausführliche Mechanik erläutert die Website unter [Rechenmodell und Annahmen](https://spandraft.com/de/technik/rechenmodell-und-annahmen/).

## Manuelle Querschnitte und Kompatibilität { #manuell }

Ein [benutzerdefinierter Querschnitt](querschnitt.md#benutzerdefiniert) verwendet manuelle Werte für Fläche, Trägheits- und Widerstandsmomente. SpanDraft behandelt diese Werte als entkoppelt: Die gewählte Achse trägt die vertikale Biegung, die seitliche Durchbiegung bleibt null. Ein manuelles Segment lässt sich deshalb nicht mit einer geometrischen Einbaulage kombinieren, die koppelt.

### Zulässige Einbaulagen neben manuellen Segmenten { #manuelle-einbaulagen }

Liegt ein manuelles Segment im Balken, sind bei einem geometrischen Abschnitt mit unterschiedlichen Hauptsteifigkeiten nur Lagen zulässig, in denen eine Hauptachse global in Richtung *y* oder *z* zeigt:

| Querschnitt | Zulässig neben manuellen Segmenten |
|---|---|
| **Rechteck** mit ungleichen Seiten | 0°, 90°, 180° und −90°; Zwischenwinkel wie 45° sind gesperrt. |
| **Winkelprofil** | Die Hauptachsenlagen **U** und **V** sowie die um 90° gedrehten Lagen. Eine Lage nahe 0° kann gesperrt sein. |
| **Quadrat** oder nur rundungsbedingt gleiche Hauptsteifigkeiten | Jeder Winkel, weil der Querschnitt in jeder Lage entkoppelt bleibt. |

Die Karte weist auf die Einschränkung hin: **Aufgrund eines manuell definierten Querschnitts sind nur entkoppelte Einbaulagen verfügbar.** Nicht zulässige Voreinstellungen sind deaktiviert. Regler und Zahlenfeld führen ausschließlich zu den angebotenen Lagen; Zwischenwerte werden nicht übernommen.

### Querschnitt wechseln { #querschnitt-wechseln }

Beim Wechsel kann die bisherige Lage unzulässig werden. SpanDraft passt dann nur die Lage des bearbeiteten Abschnitts an. **Erkennen und korrigieren:** Die Abschnittskarte zeigt den neuen Querschnitt samt übernommener Lage sofort im Entwurf; **Erstellen** oder **Übernehmen** bestätigt sie, **Abbrechen** verwirft sie. Den Winkel können Sie anschließend auf der Karte korrigieren.

Im Querschnittseditor erscheint vor dem Übernehmen der Hinweis *Die Einbaulage wird beim Übernehmen angepasst. Sie können sie anschließend auf der Abschnittskarte ändern.*, wenn Sie dieselbe geöffnete Form weiterbearbeiten und sich ihre erforderliche Lage ändert. Erst **Am Balken verwenden** beziehungsweise **Für Abschnitt … verwenden** macht die neue Lage wirksam. Bei einem Formwechsel beginnt die neue Form ohne diesen Hinweis in ihrer üblichen Ausgangslage – neben manuellen Segmenten in einer zulässigen entkoppelten Lage.

Findet SpanDraft keine zulässige Lage, ist die Auswahl blockiert und nennt den Grund: Wählen Sie einen anderen Querschnitt oder entfernen Sie das manuelle Segment. Bibliothekspresets speichern nur die Geometrie, keine Einbaulage.

## Ergebnisse und Bericht { #ergebnisse }

Die Einbaulage ist keine Darstellungsoption: Sie kann Durchbiegung, Schnittgrößen, Lagerreaktionen, Biegespannung und Sicherheitsfaktor verändern. Welche [Ergebnisebene](../ergebnisse/diagramme.md#ergebnisebene) verfügbar ist, erklärt *Diagramme und Probe*. Wie [Spannung und Sicherheit](../ergebnisse/spannung-sicherheit.md#kennwerte) die Abschnitte bewerten, steht dort. Der [Bericht](../bericht.md) zeigt stets die drei vertikalen Diagramme; bei geometrischen Abschnitten erscheinen die installierten Werte *I*<sub>y</sub>, *I*<sub>z</sub> und *I*<sub>yz</sub>, außer bei Kreis oder Rundrohr zusätzlich Einbauwinkel und Ausrichtung.
