# Balken, Werkstoff und Querschnitt

Ein SpanDraft-Balken wird durch seine Länge `L`, den Werkstoff, den Querschnitt und die verwendete Biegeachse definiert.

## Abschnitte

Wählen Sie unter **Modell** einen Abschnitt aus. Rechts daneben bearbeiten Sie Länge, Querschnitt, Werkstoff und Einbaulage. Mit **+** fügen Sie einen Abschnitt am Balkenende hinzu. Über **…** können Sie davor oder danach einen Abschnitt einfügen, den Abschnitt duplizieren oder entfernen.

Im Balkeneditor wirken **Duplizieren** und **Entfernen** sofort und lassen sich rückgängig machen. Würden dabei Lager, Lasten oder Gelenke ungültig, bleibt der Balken zunächst unverändert: Ein Fenster neben dem Abschnitt nennt alle betroffenen Elemente, in der Zeichnung sind sie rot markiert. Sie können sie verschieben oder löschen; die Liste passt sich an. **Alle entfernen** in diesem Fenster löscht die noch betroffenen Elemente zusammen mit dem Abschnitt, **Abbrechen** oder `Esc` beendet den Vorgang.

Für einen individuellen Winkel öffnen Sie die Winkelvorschau. Der Schieber rastet in der Nähe von 15°-Schritten ein. Zwischenwerte können Sie direkt eingeben. Bei Rundprofilen entfällt die Winkelwahl.

Sie können zwischen Abschnitten wechseln. **Übernehmen** prüft und bestätigt den gesamten Balkenentwurf. **Abbrechen** verwirft alle Änderungen am Entwurf.

Eine Abschnittsgrenze darf an jeder Position liegen, auch auf einem Lager, einem Federlager oder einer Last. Eigengewicht berücksichtigt je Abschnitt dessen Dichte und Fläche und braucht deshalb die Dichte jedes Werkstoffs. Die Grenzen erscheinen als dünne Querstriche im Balken und als gestrichelte Linien in den Ergebnisdiagrammen. Die Balkenlänge muss größer als die letzte Grenze bleiben.

## Balkenlänge

Die Länge reicht von `x = 0` links bis `x = L` rechts. Lager und Lasten können an den Enden oder innerhalb des Balkens liegen; Überhänge sind möglich. Beim Verkürzen müssen alle Lager und Lasten innerhalb der neuen Länge bleiben.

## Werkstoff

| Kennwert | Bedeutung in SpanDraft |
| --- | --- |
| `E` – Elastizitätsmodul | Bestimmt die Steifigkeit und damit Verformung und Rotation |
| Festigkeitskennwert: Streckgrenze `Re` oder 0,2-%-Dehngrenze `Rp0,2` | Wird für den Sicherheitsfaktor verwendet |

Die Dichte `ρ` wird verwendet, wenn das optionale Eigengewicht aktiviert ist. SpanDraft leitet dann aus Werkstoffdichte und Querschnittsfläche eine nach unten gerichtete Streckenlast ab. Die Poissonzahl `ν` kann gespeichert werden, geht aber nicht direkt in die aktuelle Balkenberechnung ein. Werkstoffnummer, Normbezeichnungen und Kategorie dienen der Identifikation. Katalogwerte sind technische Referenzwerte und ersetzen keine passende Norm, Herstellerangabe oder Materialbescheinigung.

Der Werkstoff besitzt genau einen Festigkeitskennwert. Bei eigenen Definitionen
wählen Sie dessen Typ ausdrücklich und geben einen zugehörigen Zahlenwert ein.
Die Kategorie legt den Typ nicht fest. Bei älteren Daten kann der Typ noch fehlen;
vor dem Bearbeiten, regulären Projektspeichern oder Erstellen eines Berichts muss
er im Werkstoffeditor festgelegt werden.

### Werkstoffbibliothek

Die gemeinsame Werkstofftabelle enthält den Projektwerkstoff und verfügbare
Vorlagen. Der Projektwerkstoff trägt ein Häkchen und den Zusatz **(aktuell im
Projekt)**. Wenn er zu Suche und Filter passt, steht er an erster Stelle.
Unter **Quelle** können Sie ausschließlich den Projektwerkstoff,
**Mitgelieferte Werkstoffe** oder **Meine Werkstoffe** anzeigen. Kategorien
berücksichtigen alle drei Quellen. Ein Schloss kennzeichnet ausschließlich
mitgelieferte, schreibgeschützte Werkstoffe. **Kopie erstellen…** legt
eine bearbeitbare Variante in **Meine Werkstoffe** an. Auch **Neuer Werkstoff**
speichert nach Bestätigung einen eigenen Bibliothekseintrag.

**Anpassen…** öffnet einen kleinen Dialog. Dessen **OK** bestätigt die Bearbeitung:
bei eigenen Werkstoffen wird der Bibliothekseintrag direkt gespeichert, beim
Projektwerkstoff zunächst nur der Arbeitsstand der geöffneten Auswahl.
**Übernehmen** überträgt den markierten Werkstoff in die Projektübersicht; dort
bestätigen Sie die Projektänderungen gemeinsam. **Abbrechen** in der Auswahl
verwirft den Projekt-Arbeitsstand, erhält aber bereits bestätigte
Bibliotheksänderungen.

Das Projekt speichert sämtliche Werte einschließlich Kategorie, Werkstoffnummer
und anderer Normen als unabhängigen Snapshot. Späteres Ändern oder Löschen eines
Bibliothekseintrags verändert bestehende Projekte nicht. **In Bibliothek
speichern…** ist beim Projektwerkstoff verfügbar, solange noch kein vollständig
identischer Werkstoff existiert. Bei gleichem eigenen Namen mit anderen Daten
können Sie den vorhandenen Eintrag nach zusätzlicher Bestätigung ersetzen, die
Bezeichnung anpassen oder abbrechen.

## Querschnitt

Bei einem **parametrischen Querschnitt** geben Sie geometrische Maße vor; SpanDraft berechnet daraus `A`, `I`, `W+` und `W−`. Die Maße beschreiben eine idealisierte Form, nicht automatisch ein genormtes Handelsprofil.

<details class="spandraft-details">
  <summary>Unterstützte parametrische Formen</summary>
  <ul>
    <li>Rechteck: Breite und Höhe</li>
    <li>Rechteckrohr: Außenbreite, Außenhöhe, Wanddicke, optional Außenradius</li>
    <li>Rundmaterial: Durchmesser</li>
    <li>Rundrohr: Außendurchmesser und Wanddicke</li>
    <li>I-/H-Profil: Höhe, Breite, Steg- und Flanschdicke, innerer Radius</li>
    <li>U-Profil: Höhe, Breite, Steg- und Flanschdicke, innerer Radius</li>
    <li>T-Profil: Höhe, Breite, Steg- und Flanschdicke, innerer Radius</li>
    <li>Winkelprofil: Breite, Höhe, Schenkeldicke, innerer Radius</li>
  </ul>
  <p>Bei Rechteckrohren folgt der Innenradius aus Außenradius und Wanddicke. Bei I-, U-, T- und Winkelprofilen bleiben die Außenkanten scharf. Ein Radius von null bedeutet eine scharfe Ecke.</p>
</details>

Bei **manuellen Kennwerten** geben Sie vorhandene Tabellen- oder Herstellerwerte für `A`, `I` und `W` direkt vor: für eine Achse oder ein Achsenpaar `y-y/z-z` beziehungsweise `u-u/v-v`. Dabei gilt `W+ = W− = W`; unterschiedliche Widerstandsmomente unsymmetrischer Profile lassen sich so nicht vollständig abbilden. Manuelle Kennwerte enthalten keine geometrische Kontur und keinen abgeleiteten Schwerpunkt.

| Größe | Bedeutung |
| --- | --- |
| `A` | Querschnittsfläche, z. B. in mm² |
| `I` | Flächenträgheitsmoment in z. B. mm⁴; bestimmt zusammen mit `E` die Biegesteifigkeit |
| `W+`, `W−` | Werden für die elastische Biegespannung verwendet, z. B. in mm³ |

`W+` und `W−` beziehen sich auf geometrische Profilseiten, nicht auf Zug oder Druck. Eigene Querschnitte können in der Bibliothek gespeichert und wiederverwendet werden. Im Projekt bleibt eine unabhängige Kopie gespeichert.

## Biegeachse

![Lokale Querschnittskoordinaten und Biegeachsen](../assets/querschnitt-achsen.png)

Standardprofile verwenden `y-y` oder `z-z`, Winkelprofile die Hauptachsen `u-u` oder `v-v`. Die gewählte Achse bestimmt, welches `I` und welche Widerstandsmomente in die zweidimensionale Berechnung eingehen. SpanDraft berechnet nicht gleichzeitig um zwei Achsen.

## Beispiel: abgesetzte Welle auf zwei Lagern

Eine Welle aus drei Abschnitten liegt auf zwei Lagern: dünne Lagersitze mit Ø 30 mm an den Enden und ein dickerer Mittelteil mit Ø 40 mm. Das Beispiel zeigt Abschnitte mit eigenem Querschnitt und wie SpanDraft den maßgebenden Abschnitt bestimmt.

![Welle aus drei Abschnitten Ø30, Ø40 und Ø30 auf Festlager und Loslager mit Einzelkraft F1](../assets/beispiel-welle.png)

| Größe | Wert |
| --- | --- |
| Abschnitte | Ø 30 mm von `x = 0` bis `0,1 m`, Ø 40 mm bis `0,3 m`, Ø 30 mm bis `0,4 m`; Biegeachse y-y |
| Werkstoff | 42CrMo4 +QT, `E = 210 000 N/mm²`, Referenzwert `Rp0,2 = 650 N/mm²` |
| Lager | Festlager `A` bei `x = 0`, Loslager `B` bei `x = 0,4 m` |
| Last | Punktkraft `F1 = −5 kN` bei `x = 0,15 m`; ohne Eigengewicht |

Erwartete Ergebnisse:

- Lagerreaktionen nach dem Hebelgesetz: `A = F · (L − a) / L = 3125 N`, `B = F · a / L = 1875 N`;
- größtes Biegemoment `M = A · a = 468,75 N·m` unter der Kraft, im Ø-40-Abschnitt: `σ = M / W = 74,6 N/mm²` mit `W = π · d³ / 32`;
- am Absatz bei `x = 0,1 m` ist das Moment mit `312,5 N·m` kleiner, der Ø-30-Abschnitt aber schwächer: `σ = 117,9 N/mm²`. Dieser linke Abschnitt ist maßgebend, Sicherheitsfaktor `Rp0,2 / σ = 5,5`.

SpanDraft gibt die **nominale Biegespannung** `σ = M / W` des Abschnitts an. Am Absatz kommt in Wirklichkeit eine örtliche **Kerbspannung** hinzu, die vom Übergangsradius und vom Durchmesserverhältnis abhängt. Sie ist nicht Teil der Berechnung und muss für einen Festigkeitsnachweis gesondert bewertet werden; siehe [Spannung und Sicherheitsfaktor](../ergebnisse/spannung-sicherheit.md).

[Beispieldatei herunterladen](../assets/examples/abgesetzte-welle.spandraft)

Weiter: [Lager und Randbedingungen](lager.md).
