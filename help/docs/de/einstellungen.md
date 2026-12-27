# Einheiten und Sprache

**Bearbeiten → Einstellungen…** legt fest, in welchen Einheiten und mit welcher Genauigkeit SpanDraft Werte zeigt und in welcher Sprache es erscheint. Die Einstellungen gelten für alle Fenster und für den Bericht; **OK** übernimmt sie.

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

<span id="zahlendarstellung"></span><span id="rundung"></span><span id="kennzeichnung-gerundeter-eingabewerte"></span><span id="zehnerpotenzen"></span>

[Nachkommastellen, Rundung und Zehnerpotenzen einstellen](zahlendarstellung.md)

## Sprache und Region

**Sprache der Benutzeroberfläche** bestimmt die Sprache der Menüs, Dialoge, Meldungen und der Benutzerhilfe.

**Regionales Format** bestimmt unabhängig von der Oberflächensprache das Dezimaltrennzeichen bei Eingaben und Ausgaben sowie die Datumsdarstellung. Beispielsweise wird derselbe Zahlenwert je nach regionalem Format als 12,5 oder 12.5 dargestellt.

Die Oberflächensprache und das regionale Format können unabhängig voneinander eingestellt werden. Änderungen werden nach einem Neustart von SpanDraft wirksam.

## Bibliotheken { #bibliotheken }

**Speicherort** zeigt den Ordner mit Ihrer Querschnitts- und Werkstoffbibliothek. **Ändern …** wählt einen anderen Ordner, das Ordnersymbol öffnet ihn. Auch dieser Wechsel gilt erst mit **OK**.

[Speicherort ändern und Bibliotheken sichern](modell/bibliothekswiederherstellung.md#speicherort)

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Bestätigen oder verwerfen Sie zunächst die aktive Bearbeitung, bevor Sie deren Eingabeeinheiten ändern. Ihre Änderungen in den Einstellungen bleiben erhalten.* | Den offenen Dialog in der Skizze mit **OK** oder **Abbrechen** schließen, dann **OK** in den Einstellungen wählen. |
| *Die Einstellungen konnten nicht gespeichert werden.* | Erneut versuchen. Hilft das nicht, Schreibrechte und Speicherplatz des Benutzerprofils prüfen. |
