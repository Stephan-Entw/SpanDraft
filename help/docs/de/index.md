# Benutzerhandbuch

SpanDraft berechnet gerade Balken mit Lagern, Gelenken und Lasten. Die Beschriftungen im Bild führen zu den passenden Hilfethemen.

<figure class="spandraft-window single-row overview-callouts">
  <a href="assets/screenshots/fenster.png"><img src="assets/screenshots/fenster.png" alt="SpanDraft mit dem Beispiel Einfeldträger: Menüs, Werkzeugleiste, Skizze, Diagramme und Projektübersicht"></a>
  <ol class="spandraft-callouts">
    <li class="top" data-anchor="fenster#menue"><a href="projekt/oeffnen-speichern.md"><b>Menüs</b><span>Projekte öffnen<br>und speichern</span></a></li>
    <li class="top" data-anchor="fenster#werkzeugleiste"><a href="modell/skizze.md#setzen"><b>Werkzeugleiste</b><span>Lasten, Lager<br>und Gelenke</span></a></li>
    <li class="top" data-anchor="fenster#skizze"><a href="modell/skizze.md"><b>Skizze</b><span>Modell sehen<br>und bearbeiten</span></a></li>
    <li class="top" data-anchor="fenster#uebersicht"><a href="modell/skizze.md#bearbeiten"><b>Projektübersicht</b><span>Elemente direkt<br>öffnen</span></a></li>
    <li class="bottom" data-anchor="fenster#diagramme"><a href="ergebnisse/diagramme.md"><b>Diagramme</b><span>Durchbiegung, Querkraft, Biegemoment</span></a></li>
    <li class="bottom" data-anchor="fenster#kennwerte"><a href="ergebnisse/spannung-sicherheit.md"><b>Kennwerte</b><span>Spannung und Sicherheitsfaktor</span></a></li>
  </ol>
</figure>

In SpanDraft öffnet <kbd>F1</kbd> die Hilfe zum Werkzeug oder Feld unter der Maus oder im Fokus, sofern dafür ein Thema hinterlegt ist. Sonst öffnet sich diese Startseite.

## Modell aufbauen und Ergebnisse lesen

- [Ein Projekt erstellen und bearbeiten](projekt/projekt-erstellen-bearbeiten.md)

- [Balken in Abschnitte gliedern](modell/balken-abschnitte.md) und [Positionen auf Abschnitte beziehen](modell/skizze.md#gemessen-ab)
- [Diagramme und Sprungstellen mit der Probe lesen](ergebnisse/diagramme.md#probe)
- [Den maßgebenden Abschnitt und den Sicherheitsfaktor einordnen](ergebnisse/spannung-sicherheit.md)

## Beispiele

<div class="spandraft-example-cards">
  <a class="spandraft-example-card" href="beispiele/einfeldtraeger.md"><img src="assets/beispiel-belastung.png" alt="Festlager und Loslager mit mittiger Punktkraft"><strong>Einfeldträger</strong><span>Vorzeichen, Lagerreaktionen und Probe</span></a>
  <a class="spandraft-example-card" href="beispiele/kragarm.md"><img src="assets/beispiel-kragarm.png" alt="Einseitige Einspannung mit Streckenlast"><strong>Kragarm</strong><span>Streckenlast, Eigengewicht und Einspannmoment</span></a>
  <a class="spandraft-example-card" href="beispiele/abgesetzte-welle.md"><img src="assets/beispiel-welle.png" alt="Welle mit drei Abschnitten und Punktkraft"><strong>Abgesetzte Welle</strong><span>Querschnitte und maßgebender Abschnitt</span></a>
</div>

## Probleme beheben

- [Keine Ergebnisse oder Modell nicht stabil](ergebnisse/berechnung.md#stabilitaet)
- [Abschnittsänderung wird abgelehnt](modell/skizze.md#balkenlaenge)
- [Ungespeicherte Arbeit wiederherstellen](projekt/wiederherstellung.md)
- [Projekt lässt sich nicht öffnen oder speichern](projekt/oeffnen-speichern.md#meldungen)

Die technische Dokumentation erläutert das [Rechenverfahren](https://spandraft.com/de/technik/rechenmodell-und-annahmen/) und die [unabhängige Validierung](https://spandraft.com/de/technik/verifikation-des-solvers/).
