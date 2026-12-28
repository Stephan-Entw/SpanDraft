# Querschnitt aus CAD importieren

<span id="help-cad-import"></span>

Für Strangpress- und Sonderprofile, die keine der [Grundformen](querschnitt-definieren.md#form) abbildet, übernimmt SpanDraft die Kontur aus einer DXF- oder DWG-Zeichnung. Querschnittswerte, Einbaulage, Berechnung und Bericht funktionieren danach wie bei jeder anderen geometrischen Form.

<figure class="spandraft-window">
  <a href="../assets/screenshots/cad-import.png"><img src="../assets/screenshots/cad-import.png" alt="Import eines Hohlprofils 60 × 40 mm. Die ausgewählte Profilfläche ist farblich hervorgehoben. Rechts stehen Vorschau und Querschnittswerte."></a>
  <ol class="spandraft-callouts">
    <li class="top" data-anchor="cad-import#groesse"><a href="#groesse"><b>Größe</b><span>Einheit und Maßstab prüfen</span></a></li>
    <li class="top" data-anchor="cad-import#zeichnung"><a href="#auswahl"><b>Zeichnung</b><span>Profilfläche auswählen</span></a></li>
    <li class="top end" data-anchor="cad-import#uebernehmen"><a href="#importieren"><b>Übernehmen</b><span>Querschnitt weitergeben</span></a></li>
    <li class="bottom" data-anchor="cad-import#werkzeuge"><a href="#auswahl"><b>Werkzeuge</b><span>Auswählen, ergänzen, messen</span></a></li>
    <li class="bottom" data-anchor="cad-import#werte"><a href="querschnittswerte.md"><b>Querschnittswerte</b><span>Ergebnis kontrollieren</span></a></li>
  </ol>
</figure>

## Ein Profil importieren { #importieren }

<ol class="spandraft-steps">
  <li><strong>Datei öffnen</strong><br>In der Bibliothek <b>Neuer Querschnitt → DXF/DWG importieren …</b> wählen, am Balken dieselbe Aktion in der Schnellauswahl des Feldes <b>Querschnitt</b>.</li>
  <li><strong>Profil auswählen</strong><br>Enthält die Zeichnung nur ein geschlossenes Profil, ist es bereits ausgewählt. Andernfalls klicken Sie in die gewünschte Profilfläche.</li>
  <li><strong>Außenmaße prüfen</strong><br>Links unter <b>Größe</b> müssen die tatsächlichen Abmessungen des Profils stehen.</li>
  <li><strong>Übernehmen</strong><br>In der Bibliothek entsteht ein Entwurf mit dem Dateinamen als Namensvorschlag. Am Balken öffnet sich der Querschnittseditor, und <b>Für … verwenden</b> bringt das Profil auf die Abschnittskarte.</li>
</ol>

Die Lage in der Zeichnung wird zur Einbaulage 0°. **Drehen** und **Spiegeln** richten das Profil vor dem Übernehmen aus. Mit **Kante horizontal** oder **Kante vertikal** genügt dafür der Klick auf eine gerade Kante.

Viele Zeichnungen auf einmal übernehmen Sie in der Querschnittsbibliothek über **… → Mehrere DXF/DWG importieren …**. Eine [Vorschau](austausch.md#import) zeigt vorher alle Profile. Zeichnungen ohne eindeutiges Profil werden dort genannt und einzeln importiert.

## Außenmaße, Einheit und Maßstab { #groesse }

!!! warning "Eine falsche Einheit fällt nur an den Außenmaßen auf"
    Eine Zeichnung in Zoll ergibt als Millimeter gelesen ein gültiges, aber viel zu kleines Profil. Vergleichen Sie die **Außenmaße** mit der Zeichnung, bevor Sie übernehmen.

Nennt die Datei keine Einheit, nimmt SpanDraft Millimeter an und weist darauf hin. Bei einer Zeichnung im Maßstab 2:1 tragen Sie dieses Verhältnis unter **Maßstab** ein.

## Abstände und Radien nachmessen { #messen }

Mit **Messen** in der Werkzeugleiste prüfen Sie eine Wanddicke, eine Nutbreite oder einen Radius, zum Beispiel um Einheit und Maßstab zu bestätigen.

<figure class="spandraft-detail" style="--screenshot-width: 34rem"><img src="../assets/screenshots/cad-messen.png" alt="Gemessene Breite der linken Kammer: Die Maßlinie steht senkrecht auf dem Steg, daneben 25,5 mm."></figure>

- **Punkt zu Punkt** – zwei beliebige Stellen auf der Kontur anklicken. An Enden und Schnittpunkten rastet der Zeiger ein.
- **Punkt zu Linie** – eine Stelle auf der Kontur anklicken, dann die gerade Linie, auf der die Maßlinie senkrecht stehen soll. Reicht die Linie nicht so weit, zeigt eine gestrichelte Verlängerung, wo gemessen wird.
- **Radius** – einen Bogen oder Kreis anklicken.

Das Maß bleibt bis zum nächsten Klick auf die Kontur oder bis Esc stehen und wird nicht gespeichert. Besteht eine Rundung aus vielen kurzen Linien, enthält die Zeichnung keinen Radius. SpanDraft weist darauf hin.

## Flächen und Aussparungen auswählen { #auswahl }

Mit dem Werkzeug **Fläche** wählen Sie die Bereiche aus, die zum Querschnitt gehören. Ein erneuter Klick auf einen Bereich hebt dessen Auswahl auf. Lassen Sie Aussparungen frei.

Teilen Mittellinien das Profil, klicken Sie die angrenzenden Teilflächen nacheinander an. Eine getrennt liegende Fläche ersetzt die bisherige Auswahl, denn der Querschnitt muss zusammenhängend sein.

Mit **Element** lassen sich einzelne Linien aus- und abwählen. Ein aufgezogener Rahmen erfasst alle Elemente, die er umschließt oder berührt.

Maßlinien, Texte und Schriftfelder dürfen in der Datei bleiben, solange sie nicht ausgewählt sind. Eine Kontur kann aus Linien, Bögen, Kreisen, Polylinien, Ellipsen und Splines bestehen.

## Offene Verbindungen schließen { #offen }

Treffen zwei Enden nicht aufeinander, ist die Kontur offen, und **Übernehmen** bleibt gesperrt. Kleinste Abweichungen verbindet SpanDraft selbst und zählt sie links unter **Automatische Korrekturen**. Bei allen anderen Stellen entscheiden Sie. Im Beispiel fehlen 0,4 mm zwischen Rundung und Oberkante.

<figure class="spandraft-detail" style="--screenshot-width: 30rem"><img src="../assets/screenshots/cad-luecke.png" alt="Rot markierte Lücke von 0,4 mm an der oberen linken Ecke mit den Antworten Linie und Bogen."></figure>

<div class="spandraft-reference-table">
<table>
  <thead><tr><th scope="col">Antwort</th><th scope="col">Wirkung</th></tr></thead>
  <tbody>
    <tr><td><strong>Vereinen</strong></td><td>Verlängert oder kürzt die vorhandenen Elemente, bis sie sich treffen. Erscheint nur, wenn die Lücke innerhalb von <b>Lücken schließen bis</b> liegt.</td></tr>
    <tr><td><strong>Linie</strong></td><td>Ergänzt ein gerades Stück zwischen beiden Enden.</td></tr>
    <tr><td><strong>Ecke</strong></td><td>Setzt beide Seiten gerade fort, bis sie sich schneiden.</td></tr>
    <tr><td><strong>Bogen</strong></td><td>Verbindet die Enden ohne Knick. Bei <b>Bogen …</b> bestimmt ein Klick in die Zeichnung die Wölbung.</td></tr>
    <tr><td><strong>Abwählen</strong></td><td>Nimmt eine lose oder überstehende Linie aus der Auswahl.</td></tr>
  </tbody>
</table>
</div>

Fehlt ein längeres Stück, zeichnen Sie es mit **Linie** oder **Kreisbogen** aus der Werkzeugleiste nach. Die CAD-Datei bleibt dabei unverändert. **Bearbeiten → Bearbeitung zurücksetzen** nimmt alle Ergänzungen, Entscheidungen und Drehungen zurück.

## Wie genau ist die übernommene Kontur? { #genauigkeit }

Geraden und Kreisbögen bleiben erhalten. Ellipsen, Splines und in viele kurze Linien zerlegte Rundungen ersetzt SpanDraft durch wenige Linien und Bögen. Alle Abweichungen zusammen bleiben unter dem Wert **Abweichung der Kontur bis**, voreingestellt sind 0,01 mm. Sie finden ihn links unter **Genauigkeit**.

## Warum lässt sich das Profil nicht übernehmen? { #meldungen }

- ***1 offene Verbindung*** – **Anzeigen** in der Statusleiste führt zur Stelle in der Zeichnung.
- ***2 getrennte Querschnitte ausgewählt*** – Mit **Fläche** alle bis auf einen abwählen.
- ***Konturen überschneiden oder berühren sich*** – Die Kontur schneidet sich in der Zeichnung selbst, oder eine Aussparung reicht bis an den Rand.
- ***1 nicht verwendbares Element*** – Das Element abwählen und durch Linien oder Bögen ersetzen.
- ***Die Datei enthält keine lesbare Zeichnung.*** – Die Zeichnung im CAD-Programm erneut als DXF speichern.

Hilft das nicht weiter, legt **Hilfe → Importdiagnose kopieren** alle Befunde für eine Anfrage in die Zwischenablage.

## Eine geänderte Zeichnung erneut einlesen { #neu-importieren }

Im Editor eines importierten Profils tauscht **Geometrie neu importieren …** nur die Kontur aus. Name, Gruppe und Favorit bleiben erhalten, die Einbaulage ebenfalls, sofern sie zulässig ist. Bereits gespeicherte Projekte behalten ihre [eigene Kopie](../modell/querschnitt.md#projekt).
