# Bericht

<span id="help-action-create-report"></span>

Sobald Ergebnisse vorliegen, öffnet **Bericht erstellen…** unter **Ergebnisse** oder **Datei → Bericht…** (<kbd>Ctrl</kbd>+<kbd>P</kbd>) die Projektangaben. Mit **Bericht erstellen** gelangen Sie zur Vorschau. Änderungen an den Angaben übernimmt SpanDraft dabei auch ins Projekt.

Die markierten Inhaltsgruppen sind fest vorgegeben. Ob [Objektnotizen](#help-report-object-notes) erscheinen, entscheiden Sie in der Vorschau.

<figure class="spandraft-window single-row">
  <a href="assets/screenshots/bericht.png"><img src="assets/screenshots/bericht.png" alt="Berichtsvorschau des Beispiels Einfeldträger"></a>
  <ol class="spandraft-callouts">
    <li class="top report-output" data-anchor="bericht#ausgabe"><a href="#ausgeben"><b>PDF speichern, Drucken</b></a></li>
    <li class="top" data-anchor="bericht#seiten"><a href="#ansicht"><b>Seiten</b><span>blättern</span></a></li>
    <li class="top" data-anchor="bericht#zoom"><a href="#ansicht"><b>Zoom</b><span>25 bis 400 %</span></a></li>
    <li class="top inset-caption close-report" data-anchor="bericht#schliessen"><a href="#ansicht"><b>Bericht schließen</b><span>zurück zum Editor</span></a></li>
    <li class="bottom" data-anchor="bericht#seite"><a href="#inhalt"><b>Berichtsseite</b><span>wie sie gedruckt wird</span></a></li>
  </ol>
</figure>

## Inhalt { #inhalt }

Die Vorschau zeigt den bestätigten Modellstand auf DIN-A4-Seiten. Unter **Maßgebende Kennwerte** stehen zusätzlich die Positionen der größten Durchbiegung und des größten Biegemoments sowie die Formel für den [Sicherheitsfaktor](ergebnisse/spannung-sicherheit.md). Rechenannahmen, Rundung, Programmversion und Datum bleiben im Dokument nachvollziehbar.

Je Abschnitt erscheinen die Querschnittswerte und Werkstoffkennwerte. Bei einem [benutzerdefinierten Querschnitt](bibliotheken/benutzerdefiniert.md) entfällt die Zeichnung. Ein ausgeblendetes [Eigengewicht](modell/lasten/eigengewicht.md) erscheint weiterhin in der Tabelle der Streckenlasten. Einheiten und Rundung folgen den [Einstellungen](einstellungen.md).

Die drei Diagramme im Bericht zeigen die vertikale Ebene. Auch wenn Sie gerade **Seitlich** oder **Kombiniert** betrachten, bleibt diese Auswahl auf die Bildschirmansicht beschränkt.

## Notizen in den Bericht aufnehmen

<span id="help-report-object-notes"></span>

In der Vorschau gilt die Auswahl für PDF und Druck. Sobald mindestens ein Element eine [Notiz](modell/beschriftungen.md) enthält, erscheint **Objektnotizen ausgeben**. Die Option ist zunächst aktiv. Für eine Ausgabe ohne interne Anmerkungen lässt sie sich abschalten. Die Notizen bleiben im Projekt erhalten.

## Ansicht und Ausgabe { #ansicht }

Die Vorschau bietet Zoomstufen von 25 bis 400 Prozent sowie **Ganze Seite anzeigen** und **An Seitenbreite anpassen**. <kbd>Esc</kbd> schließt die Vorschau und kehrt zum Editor zurück.

### PDF speichern oder drucken { #ausgeben }

**PDF speichern** gibt den Bericht als eigene Datei aus. Verwenden Sie dafür einen anderen Pfad als den der Projektdatei. SpanDraft schützt die Projektdatei vor dem Überschreiben durch den Bericht. Unter Windows öffnet **Drucken** den Systemdruckdialog.

- **Bericht konnte nicht erstellt oder ausgegeben werden:** Prüfen Sie beim PDF Speicherort und Schreibrechte, beim Drucken den gewählten Drucker.
- **Kennwerttyp fehlt:** Legen Sie vor dem Bericht bei älteren Projektwerkstoffen [Re oder Rp0,2 fest](bibliotheken/werkstoffkennwerte.md#kennwerttyp).
