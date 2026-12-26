# Benutzerhandbuch

SpanDraft berechnet gerade Balken mit Lagern, Gelenken und Lasten. Die Beschriftungen im Bild führen zu den passenden Hilfethemen.

<figure class="spandraft-window single-row overview-callouts">
  <a href="assets/screenshots/fenster.png"><img src="assets/screenshots/fenster.png" alt="SpanDraft mit dem Beispiel Einfeldträger: Menüs, Werkzeugleiste, Skizze, Diagramme und Modell"></a>
  <ol class="spandraft-callouts">
    <li class="top" data-anchor="fenster#menue"><a href="projekt/oeffnen-speichern.md"><b>Menüs</b><span>Datei und<br>Bearbeiten</span></a></li>
    <li class="top start" data-anchor="fenster#werkzeugleiste"><a href="modell/skizze.md#setzen"><b>Werkzeuge</b><span>Lasten, Lager<br>und Gelenke</span></a></li>
    <li class="top" data-anchor="fenster#skizze"><a href="modell/skizze.md"><b>Skizze</b><span>Modell sehen<br>und bearbeiten</span></a></li>
    <li class="bottom" data-anchor="fenster#uebersicht"><a href="modell/skizze.md#bearbeiten"><b>Modell</b><span>Elemente direkt<br>öffnen</span></a></li>
    <li class="bottom" data-anchor="fenster#diagramme"><a href="ergebnisse/diagramme.md"><b>Diagramme</b><span>Durchbiegung, Querkraft, Biegemoment</span></a></li>
    <li class="top" data-anchor="fenster#kennwerte"><a href="ergebnisse/kennwerte.md"><b>Kennwerte</b><span>Abschnitte<br>vergleichen</span></a></li>
  </ol>
</figure>

In SpanDraft öffnet <kbd>F1</kbd> die Hilfe zum Werkzeug oder Feld unter der Maus oder im Fokus, sofern dafür ein Thema hinterlegt ist. Sonst öffnet sich diese Startseite.

## Häufige Aufgaben

- [Projekt erstellen](projekt/projekt-erstellen-bearbeiten.md) und [Balkenabschnitte ändern](modell/balken-abschnitte.md)
- [Querschnitt](modell/querschnitt.md) und [Werkstoff](modell/werkstoff.md) zuweisen
- [Lager und Lasten in der Skizze platzieren](modell/skizze.md#setzen)
- [Werte mit der Probe ablesen](ergebnisse/probe.md#probe) oder [Abschnitte vergleichen](ergebnisse/kennwerte.md)
- [Bericht als PDF speichern](bericht.md#ausgeben)

Auch ohne Projekt können Sie [Querschnitte anlegen](modell/querschnittsbibliothek.md), [Profile aus CAD importieren](bibliotheken/cad-import.md) und [Werkstoffe vergleichen](bibliotheken/werkstoffbibliothek.md).

## Beispiele

<div class="spandraft-example-cards">
  <a class="spandraft-example-card" href="beispiele/einfeldtraeger.md"><img src="assets/beispiel-belastung.png" alt="Festlager und Loslager mit mittiger Punktkraft"><strong>Einfeldträger</strong><span>Warum zeigt die Probe zwei Querkräfte?</span></a>
  <a class="spandraft-example-card" href="beispiele/kragarm.md"><img src="assets/beispiel-kragarm.png" alt="Einseitige Einspannung mit Streckenlast"><strong>Kragarm</strong><span>Wann biegt sich der Balken seitlich?</span></a>
  <a class="spandraft-example-card" href="beispiele/abgesetzte-welle.md"><img src="assets/beispiel-welle.png" alt="Welle mit drei Abschnitten und Punktkraft"><strong>Abgesetzte Welle</strong><span>Wo ist die Biegespannung am größten?</span></a>
</div>

## Probleme beheben

- [Noch keine Ergebnisse](ergebnisse/berechnung.md#meldungen)
- [Modell nicht stabil](ergebnisse/stabilitaet.md#stabilitaet)
- [Abschnittsänderung wird abgelehnt](modell/positionen.md#balkenlaenge)
- [Ungespeicherte Arbeit wiederherstellen](projekt/wiederherstellung.md)
- [Einbauwinkel gesperrt](modell/einbaulage.md#manuell)
- [Projekt lässt sich nicht öffnen oder speichern](projekt/oeffnen-speichern.md#meldungen)
- [Bibliothek fehlt oder ist gesperrt](bibliotheken/probleme.md)

Die technische Dokumentation erläutert das [Rechenverfahren](https://spandraft.com/de/technik/rechenmodell-und-annahmen/) und die [unabhängige Validierung](https://spandraft.com/de/technik/verifikation-des-solvers/).
