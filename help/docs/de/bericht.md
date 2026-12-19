# Bericht

<span id="help-action-create-report"></span>

Der Bericht fasst das Projekt auf einer oder mehreren DIN-A4-Seiten zusammen: Modell, Diagramme, Tabellen und Kennwerte. Geöffnet wird er mit **Bericht** in der Werkzeugleiste oder mit **Datei › Bericht…** (Ctrl+P), sobald Ergebnisse vorliegen. Er erscheint im Programmfenster an Stelle des Editors.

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

Die Vorschau übernimmt den aktuellen Modellstand auf DIN-A4-Seiten. Unter **Maßgebende Kennwerte** stehen zusätzlich die Positionen der größten Durchbiegung und des größten Biegemoments sowie die Formel für den [Sicherheitsfaktor](ergebnisse/spannung-sicherheit.md). Rechenannahmen, Rundung, Programmversion und Datum bleiben im Dokument nachvollziehbar.

Je Abschnitt erscheinen die Querschnittswerte und Werkstoffkennwerte. Bei einem [benutzerdefinierten Querschnitt](modell/querschnitt.md#benutzerdefiniert) entfällt die Zeichnung. Ein ausgeblendetes [Eigengewicht](modell/lasten/eigengewicht.md) erscheint weiterhin in der Tabelle der Streckenlasten. Einheiten und Rundung folgen den [Einstellungen](einstellungen.md).

## Ansicht und Ausgabe { #ansicht }

<span id="help-report-object-notes"></span>

Die Vorschau bietet Zoomstufen von 25 bis 400 Prozent sowie **Ganze Seite anzeigen** und **An Seitenbreite anpassen**. <kbd>Esc</kbd> schließt die Vorschau und kehrt zum Editor zurück.

### PDF speichern oder drucken { #ausgeben }

**PDF speichern** gibt den Bericht als eigene Datei aus. Verwenden Sie dafür einen anderen Pfad als den der Projektdatei. SpanDraft schützt die Projektdatei vor dem Überschreiben durch den Bericht. Unter Windows öffnet **Drucken** den Systemdruckdialog.

- **Bericht konnte nicht erstellt oder ausgegeben werden:** Prüfen Sie beim PDF Speicherort und Schreibrechte, beim Drucken den gewählten Drucker.
- **Kennwerttyp fehlt:** Legen Sie vor dem Bericht bei älteren Projektwerkstoffen [Re oder Rp0,2 fest](modell/werkstoff.md#kennwerttyp).
