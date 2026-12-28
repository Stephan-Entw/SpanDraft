# Einheiten, Sprache und Bibliotheksordner

Unter **Bearbeiten → Einstellungen…** legen Sie fest, wie SpanDraft Zahlen und Einheiten anzeigt, welche Sprache es verwendet und wo es Ihre Bibliotheken speichert. Mit **OK** übernehmen Sie die Einstellungen für alle Fenster.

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

## Einen eigenen Bibliotheksordner wählen { #bibliotheken }

Unter **Bibliotheken → Speicherort** sehen Sie den gemeinsamen Ordner für Ihre Querschnitte, Ihre eigenen Werkstoffe und die früheren Stände beider Bibliotheken. Das Ordnersymbol neben dem Pfad öffnet ihn. Ihre Projektdateien bleiben beim Ordnerwechsel an ihrem bisherigen Ort.

<figure class="spandraft-dialog"><img src="assets/screenshots/bibliotheksordner.png" alt="Einstellungen für die Bibliotheken mit Speicherort, Ändern und Ordnersymbol"></figure>

Unter Windows ist der Standardordner `%USERPROFILE%\SpanDraft\Libraries`. Sie können diesen Pfad direkt in die Adressleiste des Datei-Explorers kopieren. `%USERPROFILE%` steht für Ihren persönlichen Benutzerordner. Im Beispiel heißt das Windows-Konto „User“.

<ol class="spandraft-steps">
  <li><strong>Ziel wählen</strong><br>Klicken Sie auf <b>Ändern …</b>. Wählen Sie einen leeren Ordner, um Ihre Bibliotheken dorthin zu kopieren. Haben Sie den Ordner bereits verschoben, wählen Sie den Ordner mit den Bibliotheksdateien.</li>
  <li><strong>Vorschau lesen</strong><br>SpanDraft prüft den Ordner und zeigt an, welche Bibliotheken es kopiert, aktualisiert oder aus dem Zielordner verwendet. Prüfen Sie beide Bibliotheken, auch wenn Sie nur eine davon wechseln möchten.</li>
  <li><strong>Wechsel bestätigen</strong><br>Erst mit <b>OK</b> wechseln Sie den Speicherort. Der bisherige Ordner bleibt unverändert. Mit <b>Abbrechen</b> verwerfen Sie die Auswahl.</li>
</ol>

**Im Zielordner liegt bereits eine andere Bibliothek.** Vergleichen Sie die Angaben unter **Bisher** und **Dort**. Mit **Vorhandene verwenden** arbeiten Sie mit der Bibliothek im Zielordner weiter. SpanDraft führt die Einträge beider Bibliotheken nicht zusammen. Möchten Sie nur einige Einträge ergänzen, bleiben Sie im bisherigen Ordner und [importieren Sie die Einträge](bibliotheken/austausch.md#import).

**Sie kehren zu einem früheren Ordner zurück.** Erkennt SpanDraft dort einen älteren Stand derselben Bibliothek, aktualisiert es ihn. Um stattdessen den älteren Stand zurückzuholen, öffnen Sie den [Versionsverlauf](modell/bibliothekswiederherstellung.md#verlauf).

**Der bisherige Ordner ist nicht erreichbar.** Prüfen Sie die Vorschau besonders sorgfältig. Kündigt SpanDraft leere Bibliotheken an, kann es Ihre bisherigen Einträge nicht kopieren. [Stellen Sie zuerst den Zugriff wieder her](bibliotheken/probleme.md#ordner).

Verwenden Sie einen Ordner auf einem Netzlaufwerk oder im Cloudspeicher immer nur an einem Rechner gleichzeitig. Warten Sie bei einem synchronisierten Ordner den Abschluss der Synchronisierung ab, bevor Sie den Rechner wechseln.

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Bestätigen oder verwerfen Sie zunächst die aktive Bearbeitung, bevor Sie deren Eingabeeinheiten ändern. Ihre Änderungen in den Einstellungen bleiben erhalten.* | Den offenen Dialog in der Skizze mit **OK** oder **Abbrechen** schließen, dann **OK** in den Einstellungen wählen. |
| *Die Einstellungen konnten nicht gespeichert werden.* | Erneut versuchen. Hilft das nicht, Schreibrechte und Speicherplatz des Benutzerprofils prüfen. |
