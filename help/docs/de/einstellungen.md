# Einstellungen

**Bearbeiten › Einstellungen…** legt fest, in welchen Einheiten und mit welcher Genauigkeit SpanDraft Werte zeigt und in welcher Sprache es erscheint. Die Einstellungen gelten für alle Fenster und für den Bericht; **OK** übernimmt sie.

<figure class="spandraft-dialog"><img src="assets/screenshots/einstellungen.png" alt="Fenster Einstellungen mit Einheiten, Zahlendarstellung, Sprache und Region"></figure>

## Einheiten

Einheiten ändern nur die Anzeige und die Eingabe. Gerechnet und gespeichert wird in SI-Einheiten; ein Projekt bleibt beim Wechsel unverändert. Die drei Profile stellen alle Einheiten auf einmal ein:

| Größe | Maschinenbau | Bauwesen | US-amerikanisch |
| --- | --- | --- | --- |
| Balkenlänge / Position | mm | m | ft |
| Querschnittsabmessungen, Durchbiegung | mm | mm | in |
| Querschnittsfläche *A* | mm² | cm² | in² |
| Flächenträgheitsmoment *I* | mm⁴ | cm⁴ | in⁴ |
| Widerstandsmoment *W* | mm³ | cm³ | in³ |
| Kraft, Normalkraft | N | kN | kip |
| Moment | N·m | kN·m | kip·ft |
| Streckenlast | N/m | kN/m | kip/ft |
| Elastizitätsmodul | GPa | GPa | ksi |
| Spannung, Festigkeitskennwert | MPa | MPa | ksi |
| Wegfedersteifigkeit | N/mm | kN/m | kip/in |
| Drehfedersteifigkeit | N·m/rad | kN·m/rad | kip·ft/rad |

Rotation (rad) und Dichte (kg/m³) sind fest. Wird eine einzelne Einheit geändert, wird daraus das Profil **Benutzerdefiniert**.

## Zahlendarstellung

| Feld | Bedeutung |
| --- | --- |
| **Rundung** | Stellen von 1 (grob) bis 5 (fein), voreingestellt 3. Ziffern vor dem Komma gehen nie verloren, ein Sicherheitsfaktor wird nie aufgerundet. |
| **Zehnerpotenzen bei sehr kleinen und großen Werten** | Zeigt Beträge unter 0,001 und ab 1 000 000 mit Zehnerpotenzen, zum Beispiel 1,23 · 10⁶ N. |
| **Vorschau** | Zeigt eine Eingabe, ein Ergebnis und einen kleinen Wert mit den gewählten Einstellungen. |

Ein *≈* vor einer Eingabe bedeutet, dass die Anzeige gerundet ist. Gespeichert und gerechnet wird mit dem vollen Wert; im Eingabefeld steht er vollständig.

## Sprache und Region

| Feld | Bedeutung |
| --- | --- |
| **Sprache der Benutzeroberfläche** | **Systemsprache**, **Deutsch** oder **English**. Bestimmt auch die Sprache dieses Handbuchs. |
| **Regionales Format** | **Systemeinstellung**, **Deutsch (Deutschland)** oder **Englisch (USA)**: Dezimalzeichen und Datumsformat. |

Änderungen an Sprache und Format wirken nach einem Neustart von SpanDraft.

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Bestätigen oder verwerfen Sie zunächst die aktive Bearbeitung, bevor Sie deren Eingabeeinheiten ändern. Ihre Änderungen in den Einstellungen bleiben erhalten.* | Den offenen Dialog in der Skizze mit **OK** oder **Abbrechen** schließen, dann **OK** in den Einstellungen wählen. |
| *Die Einstellungen konnten nicht gespeichert werden.* | Erneut versuchen. Hilft das nicht, Schreibrechte und Speicherplatz des Benutzerprofils prüfen. |
