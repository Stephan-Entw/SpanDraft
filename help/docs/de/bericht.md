# Bericht

Der Bericht fasst das Projekt auf einer oder mehreren DIN-A4-Seiten zusammen: Modell, Diagramme, Tabellen und Kennwerte. Geöffnet wird er mit **Bericht** in der [Werkzeugleiste](oberflaeche/werkzeugleiste.md) oder mit **Datei › Bericht…** (Ctrl+P), sobald Ergebnisse vorliegen. Er erscheint im Programmfenster an Stelle des Editors.

<figure class="spandraft-window">
  <a href="assets/screenshots/bericht.png"><img src="assets/screenshots/bericht.png" alt="Berichtsvorschau des Beispiels Einfeldträger"></a>
  <ol class="spandraft-callouts">
    <li class="bottom start" data-anchor="bericht#ausgabe"><a href="#ausgeben"><b>PDF speichern, Drucken</b></a></li>
    <li class="top" data-anchor="bericht#seiten"><a href="#ansicht"><b>Seiten</b><span>blättern</span></a></li>
    <li class="top high" data-anchor="bericht#zoom"><a href="#ansicht"><b>Zoom</b><span>25 bis 400 %</span></a></li>
    <li class="top end" data-anchor="bericht#schliessen"><a href="#ansicht"><b>Bericht schließen</b><span>zurück zum Editor</span></a></li>
    <li class="bottom" data-anchor="bericht#seite"><a href="#inhalt"><b>Berichtsseite</b><span>wie sie gedruckt wird</span></a></li>
  </ol>
</figure>

## Inhalt { #inhalt }

| Teil | Inhalt |
| --- | --- |
| Kopf | **Berechnungsbericht**, der Titel und die übrigen [Projektangaben](projekt/neues-projekt.md#projektangaben). |
| Modell und Ergebnisse | Die Skizze und die drei [Diagramme](ergebnisse/diagramme.md), daneben die Tabellen der Abschnitte, Lager, Lasten, Reaktionen und Gelenkgrößen. |
| **Maßgebende Kennwerte** | Größte Durchbiegung und größtes Biegemoment mit ihrer Stelle, maximale Biegespannung und Sicherheitsfaktor mit Formel, siehe [Spannung und Sicherheit](ergebnisse/spannung-sicherheit.md). |
| Abschnitte | Je Abschnitt Querschnitt mit Zeichnung und Querschnittswerten und Werkstoff mit Kennwerten. Ein benutzerdefinierter Querschnitt hat keine Zeichnung. |
| **Berechnungsmodell** | Die Annahmen der Berechnung und die eingestellte Rundung. |
| Fußzeile | SpanDraft-Version, Seitenzahl und Datum. |

Zahlen, Einheiten und Rundung folgen den [Einstellungen](einstellungen.md). Ein ausgeblendetes [Eigengewicht](modell/lasten/eigengewicht.md) fehlt in der Skizze, steht aber in der Tabelle der Streckenlasten.

## Ansicht { #ansicht }

In der Leiste stehen die Pfeile zum Blättern, der Zoom mit **−**, **+** und einem Eingabefeld für den Prozentwert sowie **Ganze Seite anzeigen** und **An Seitenbreite anpassen**. **Bericht schließen** oder <kbd>Esc</kbd> kehrt zum Editor zurück.

## Speichern und drucken { #ausgeben }

**PDF speichern** fragt nach einem Dateinamen und speichert den Bericht als PDF. **Drucken** öffnet den Druckdialog von Windows; auf anderen Systemen ist die Schaltfläche nicht verfügbar.

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Bitte ein Exportziel mit der Dateiendung .pdf wählen.* | Einen Dateinamen mit der Endung `.pdf` wählen. |
| *Die Projektdatei darf nicht als PDF-Exportziel verwendet werden.* | Einen anderen Dateinamen wählen; die Projektdatei würde sonst überschrieben. |
| *Zoom zwischen 25 und 400 % eingeben.* | Einen Wert in diesem Bereich eingeben. |
| *Der Bericht konnte nicht erstellt oder ausgegeben werden.* | Speicherort und Schreibrechte prüfen; beim Drucken den Drucker. Erneut versuchen. |
| *Vor dem Speichern oder Erstellen eines Berichts den Kennwerttyp im Werkstoffeditor auf Re oder Rp0,2 festlegen.* | Siehe [Werkstoff](modell/werkstoff.md#kennwerttyp). |
