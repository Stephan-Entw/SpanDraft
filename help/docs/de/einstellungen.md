# Einstellungen

**Bearbeiten › Einstellungen…** legt fest, in welchen Einheiten und mit welcher Genauigkeit SpanDraft Werte zeigt und in welcher Sprache es erscheint. Die Einstellungen gelten für alle Fenster und für den Bericht; **OK** übernimmt sie.

## Einheiten

Die drei Profile **Maschinenbau**, **Bauwesen** und **US-amerikanisch** stellen alle Einheiten auf einmal ein. Einzelne Einheiten lassen sich anschließend individuell anpassen:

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

!!! note "Einheiten und Rundung verändern das Modell nicht"

    SpanDraft rechnet und speichert intern in SI-Einheiten. Änderungen der Einheiten und der Zahlendarstellung beeinflussen die Eingabe und Anzeige, nicht das physikalische Modell oder die berechneten Ergebnisse.

## Zahlendarstellung

Die Zahlendarstellung legt fest, wie genau und in welcher Schreibweise Werte angezeigt werden.

<figure class="spandraft-dialog"><img src="assets/screenshots/einstellungen.png" alt="Zahlendarstellung mit Rundungsregler, Zehnerpotenzen und Vorschau"></figure>

### Rundung

Der Regler bestimmt die Anzahl der signifikanten Stellen von 1 (grob) bis 5 (fein). Voreingestellt sind 3 Stellen. SpanDraft rechnet einen Wert zunächst in die gewählte Anzeigeeinheit um und rundet ihn anschließend.

In der Dezimaldarstellung wird nie gröber als auf eine ganze Anzeigeeinheit gerundet. Dadurch bleiben auch bei großen Zahlen alle Stellen vor dem Dezimaltrennzeichen erhalten. Nicht benötigte Nachkommastellen entfallen. Die folgenden Beispiele zeigen berechnete Werte:

| Ursprünglicher Wert | Stufe 2 | Stufe 3 | Stufe 5 |
|---|---:|---:|---:|
| 12,375 mm | 12 mm | 12,4 mm | 12,375 mm |
| 0,123456 mm | 0,12 mm | 0,123 mm | 0,12346 mm |
| 1 234,5 N | 1 235 N | 1 235 N | 1 234,5 N |

Der Sicherheitsfaktor wird grundsätzlich abgerundet, damit die Anzeige keinen höheren Sicherheitsfaktor als den berechneten vermittelt. Beispielsweise wird 0,9995 bei Rundungsstufe 3 als 0,999 angezeigt. Bei einer Biegespannung von null wird der Sicherheitsfaktor als ∞ dargestellt.

### Kennzeichnung gerundeter Eingabewerte

Eingegebene oder aus Bibliotheken übernommene Werte erhalten ein ≈, wenn der angezeigte Wert vom tatsächlichen Wert abweicht. Berechnete Ergebnisse werden ebenfalls gerundet, erhalten aber kein ≈. Im aktiven Eingabefeld steht der vollständige, für die verlustfreie Übernahme benötigte Wert.

Beispiele bei Rundungsstufe 3:

| Tatsächlicher Eingabewert | Anzeige |
|---|---|
| 800 mm | 800 mm |
| 800,000004 mm | ≈ 800 mm |
| 100 mm in Zoll | ≈ 3,94 in |
| 25,4 mm in Zoll | 1 in |

Bei Beschriftungen ersetzt das ≈ gegebenenfalls das Gleichheitszeichen.

### Zehnerpotenzen

Die aktivierte Option stellt sehr kleine und große Zahlen in technischer Schreibweise dar. Die Entscheidung erfolgt anhand des auf die eingestellte Stellenzahl gerundeten Betrags: bei Beträgen kleiner als 0,001 und ab 1 000 000. Die Exponenten sind Vielfache von 3.

Beispiele bei Rundungsstufe 3:

- 1 234 567 N → 1,23 · 10⁶ N
- 0,00042 mm → 420 · 10⁻⁶ mm

Bei deaktivierter Option werden die Zahlen in Dezimaldarstellung angezeigt.

## Sprache und Region

**Sprache der Benutzeroberfläche** bestimmt die Sprache der Menüs, Dialoge, Meldungen und der Benutzerhilfe.

**Regionales Format** bestimmt unabhängig von der Oberflächensprache das Dezimaltrennzeichen bei Eingaben und Ausgaben sowie die Datumsdarstellung. Beispielsweise wird derselbe Zahlenwert je nach regionalem Format als 12,5 oder 12.5 dargestellt.

Die Oberflächensprache und das regionale Format können unabhängig voneinander eingestellt werden. Änderungen werden nach einem Neustart von SpanDraft wirksam.

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Bestätigen oder verwerfen Sie zunächst die aktive Bearbeitung, bevor Sie deren Eingabeeinheiten ändern. Ihre Änderungen in den Einstellungen bleiben erhalten.* | Den offenen Dialog in der Skizze mit **OK** oder **Abbrechen** schließen, dann **OK** in den Einstellungen wählen. |
| *Die Einstellungen konnten nicht gespeichert werden.* | Erneut versuchen. Hilft das nicht, Schreibrechte und Speicherplatz des Benutzerprofils prüfen. |
