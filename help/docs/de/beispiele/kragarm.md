# Kragarm

Ein Kragarm ist an einem Ende eingespannt. Das Beispiel belastet ihn über die ganze Länge durch eine Streckenlast und sein Eigengewicht. Probieren Sie die Einbaulage aus: Sie verändert bei gleicher Last und gleichem Querschnitt Durchbiegung und Biegespannung.

[Beispieldatei herunterladen](../assets/examples/kragarm.spandraft)

## Ausgangsmodell bei 0° { #ausgangsmodell }

| Eingabe | Wert |
|---|---|
| Balken | *L* = 1 500 mm, ein Abschnitt |
| Querschnitt | Rechteck 40 × 80 mm, Einbaulage 0° |
| Werkstoff | S235JR |
| Lager | Einspannung A bei 0 mm |
| Lasten | Streckenlast q1 = −2 000 N/m und [Eigengewicht](../modell/lasten/eigengewicht.md) *g* = −246 N/m, jeweils über die ganze Länge |

Die Modellskizze zeigt den unveränderten Kragarm mit Einspannung, streckenförmiger Belastung und Längenmaß.

<figure class="spandraft-window"><img src="../assets/screenshots/kragarm-skizze.png" alt="Modellskizze des Kragarms mit Einspannung, Streckenlast q1 = −2000 N/m, Eigengewicht g = −246 N/m und Balkenlänge 1500 mm"></figure>

## Einbaulage verändern { #einbaulage-experiment }

Geändert wird nur die **Einbaulage** des einen Abschnitts. Länge, Querschnitt, Werkstoff, Lager und Lasten bleiben unverändert. Die mitgelieferte Beispieldatei bleibt ebenfalls unverändert; experimentieren Sie im geöffneten Projekt und speichern Sie Versuche nicht in die Beispieldatei.

1. Öffnen Sie die Abschnittsbearbeitung über den Stift im Bereich **Modell** oder **Datei › Balkenabschnitte …**.
2. Wählen Sie in der Zeile **Einbaulage** die Voreinstellung **0°** oder **90°**. Für **45°** wählen Sie **Anderer Winkel …** und geben im Feld **Einbauwinkel** den Wert `45` ein. Die Bedienung erklärt [Einbaulage](../modell/einbaulage.md#einbaulage-aendern).
3. Bestätigen Sie mit **Übernehmen**. Die Ergebnisse werden für die neue Lage berechnet. Für die nächste Lage öffnen Sie die Abschnittsbearbeitung erneut.

### Vergleich der drei Lagen { #ergebnistabelle }

Die Einbaulagen stellen das Rechteck unterschiedlich zur vertikalen Last:

<figure class="spandraft-orientation" aria-label="Einbaulagen des Rechtecks 40 mal 80 Millimeter im Vergleich">
  <div class="orientation-grid">
    <div class="orientation-item">
      <svg class="orientation-art" viewBox="0 0 180 138" role="img" aria-label="Rechteck bei 0 Grad: hochkant."><rect class="orientation-shape" x="70" y="30" width="40" height="80" rx="1.5"/></svg>
      <div class="orientation-heading"><strong>0°</strong></div><span class="orientation-note">hochkant</span>
    </div>
    <div class="orientation-item">
      <svg class="orientation-art" viewBox="0 0 180 138" role="img" aria-label="Rechteck bei 45 Grad: schräg gestellt."><rect class="orientation-shape" x="70" y="30" width="40" height="80" rx="1.5" transform="rotate(-45 90 70)"/></svg>
      <div class="orientation-heading"><strong>45°</strong></div><span class="orientation-note">schräg</span>
    </div>
    <div class="orientation-item">
      <svg class="orientation-art" viewBox="0 0 180 138" role="img" aria-label="Rechteck bei 90 Grad: flach liegend."><rect class="orientation-shape" x="50" y="50" width="80" height="40" rx="1.5"/></svg>
      <div class="orientation-heading"><strong>90°</strong></div><span class="orientation-note">flach</span>
    </div>
  </div>
</figure>

Die Tabelle stellt die angezeigten Ergebnisse bei sonst gleichen Bedingungen zusammen. Durchbiegungen gelten für das freie Ende; negative Werte zeigen nach unten (−*z*) beziehungsweise in negative *y*-Richtung. Der resultierende Betrag \|*w*\| ist nichtnegativ.

| Größe | 0° | 45° | 90° |
|---|---:|---:|---:|
| Biegung | entkoppelt | gekoppelt | entkoppelt |
| Umschalter **Ergebnisebene** | fehlt | vorhanden | fehlt |
| Vertikale Durchbiegung *w*<sub>z</sub> | −3,97 mm | −9,92 mm | −15,9 mm |
| Seitliche Durchbiegung *w*<sub>y</sub> | 0 mm | −5,95 mm | 0 mm |
| Resultierende Durchbiegung \|*w*\| | 3,97 mm | 11,6 mm | 15,9 mm |
| **Max. Biegespannung** | 59,2 MPa | 126 MPa | 118 MPa |
| **Sicherheitsfaktor** | 3,96 | 1,87 | 1,98 |

Bei **45°** ist die Biegung gekoppelt. Das folgende Bild zeigt die gewählte Ebene **Seitlich (x-y)** mit dem Verlauf der seitlichen Durchbiegung *w*<sub>y</sub>; der kleinste Wert liegt am freien Ende.

<figure class="spandraft-window"><img src="../assets/screenshots/kragarm-seitlich.png" alt="Kragarm bei 45°: Ergebnisebene Seitlich (x-y) ist gewählt; das Durchbiegungsdiagramm wy fällt zum freien Ende auf −5,95 mm"></figure>

### Was der Vergleich zeigt { #vergleich }

- Die größte Durchbiegung tritt bei **90°** auf, die höchste Biegespannung bei **45°** – nicht bei demselben Winkel. Eine größere Durchbiegung bedeutet nicht automatisch eine höhere Spannung.
- Laterale Ergebnisse erscheinen nur bei **45°**. Bei 0° und 90° bleibt die Biegung trotz unterschiedlicher Biegesteifigkeit entkoppelt; eine Drehung allein koppelt nicht.
- Die Aussage zur höchsten Biegespannung gilt nur für die drei untersuchten Lagen, nicht als Maximum über alle Winkel.

Wie Sie Ebenen wechseln und Werte mit der **Probe** prüfen, steht unter [Diagramme und Probe](../ergebnisse/diagramme.md#ergebnisebene). Die Einordnung von Spannung und Sicherheitsfaktor erklärt [Spannung und Sicherheit](../ergebnisse/spannung-sicherheit.md#sicherheitsfaktor).

## Weitere Experimente { #weitere-experimente }

- **Eigengewicht ausschalten:** Ausgangszustand ist das Ausgangsmodell bei 0° mit Einspannung und eingeschaltetem, sichtbarem Eigengewicht. Klicken Sie in der Werkzeugleiste auf **Eigengewicht**. Jetzt wirkt nur q1 = −2 000 N/m: Das Einspannmoment sinkt von rund 2 527 auf 2 250 N·m, die Durchbiegung von 3,97 auf 3,53 mm – jeweils etwa 11 % weniger. Erneut einschalten stellt die Ausgangswerte wieder her.
- **Eigengewicht nur ausblenden:** Beginnen Sie wieder bei 0° mit eingeschaltetem und sichtbarem Eigengewicht. Wählen Sie *g* in der Skizze oder im Bereich **Modell** und blenden Sie es aus. Es ändert sich nur die Darstellung in Skizze und Bericht; die Ergebnisse bleiben gleich, denn ausgeblendetes Eigengewicht wirkt weiter. Blenden Sie es wieder ein, um die Ausgangsdarstellung herzustellen.
- **Einspannung durch ein Festlager ersetzen:** Beginnen Sie bei 0° mit eingeschaltetem, sichtbarem Eigengewicht und unveränderter Einspannung A. Ändern Sie in **Modell** den Lagertyp von A auf **Festlager**. Der Balken kann sich dann um das Lager drehen; SpanDraft meldet **Modell nicht stabil**, weil die [Lagerung](../ergebnisse/berechnung.md#stabilitaet) nicht ausreichend gehalten ist.
