# Werkstoff

Jeder Abschnitt hat einen Werkstoff. SpanDraft braucht den Elastizitätsmodul *E* für die Verformung, den Festigkeitskennwert für den [Sicherheitsfaktor](../ergebnisse/spannung-sicherheit.md) und, bei eingeschaltetem [Eigengewicht](lasten/eigengewicht.md), die Dichte *ρ*. Ausgewählt wird er auf der Abschnittskarte mit **Werkstoff auswählen** oder **Ändern ›**, siehe [Balken und Abschnitte](balken-abschnitte.md).

<figure class="spandraft-window single-row material-callouts">
  <a href="../assets/screenshots/werkstoff.png"><img src="../assets/screenshots/werkstoff.png" alt="Seite Werkstoff auswählen mit den mitgelieferten Werkstoffen"></a>
  <ol class="spandraft-callouts">
    <li class="top" data-anchor="werkstoff#suche"><a href="#auswaehlen"><b>Suche</b><span>nach Bezeichnung und Nummer</span></a></li>
    <li class="top new-material" data-anchor="werkstoff#neu"><a href="#eigene"><b>Neuer Werkstoff</b><span>eigenen Werkstoff anlegen</span></a></li>
    <li class="top inset-caption apply-material" data-anchor="werkstoff#uebernehmen"><a href="#auswaehlen"><b>Übernehmen</b><span>für den Abschnitt</span></a></li>
    <li class="bottom inset-caption material-filter" data-anchor="werkstoff#filter"><a href="#auswaehlen"><b>Kategorien und Quelle</b><span>Liste eingrenzen</span></a></li>
    <li class="bottom material-list" data-anchor="werkstoff#liste"><a href="#auswaehlen"><b>Werkstoffe</b><span>mit E und Festigkeitskennwert</span></a></li>
    <li class="bottom inset-caption material-details" data-anchor="werkstoff#eigenschaften"><a href="#auswaehlen"><b>Eigenschaften</b><span>des markierten Werkstoffs</span></a></li>
  </ol>
</figure>

## Werkstoff auswählen { #auswaehlen }

Die Quelle **Aktuell im Projekt** enthält den im Abschnitt hinterlegten Werkstoff. Mitgelieferte Werkstoffe sind am Schloss erkennbar. Sie können sie als Vorlage für einen eigenen Werkstoff verwenden.

Die mitgelieferten Werte sind Referenzwerte. Ein **Hinweis** unter den Eigenschaften nennt ihre Grenzen, etwa die Dicke, für die sie gelten. Für ein konkretes Bauteil gelten die Angaben aus Norm, Datenblatt oder Werkstoffzeugnis.

## Eigene Werkstoffe { #eigene }

Unter den Eigenschaften stehen die Schaltflächen für den markierten Werkstoff:

| Schaltfläche | Wirkung |
| --- | --- |
| **Kopie erstellen…** | Bei mitgelieferten Werkstoffen: legt eine bearbeitbare Kopie in **Meine Werkstoffe** an. |
| **Anpassen…** | Beim Werkstoff des Projekts: ändert ihn nur für dieses Projekt. Bei eigenen Werkstoffen: bearbeitet den Eintrag der Bibliothek. |
| **In Bibliothek speichern…** | Beim Werkstoff des Projekts: übernimmt ihn in **Meine Werkstoffe**. |
| **Löschen** | Bei eigenen Werkstoffen: entfernt den Eintrag aus der Bibliothek. Projekte, die ihn verwenden, bleiben unverändert. |

!!! note "Werkstoffe bleiben im Projekt erhalten"

    SpanDraft speichert die Werkstoffwerte als Kopie im Projekt. Änderungen oder das Löschen eines Werkstoffs in der Bibliothek wirken sich daher nicht auf bestehende Projekte aus.

Im Werkstoffeditor bestimmen Festigkeitskennwert, Elastizitätsmodul und gegebenenfalls Dichte, wie SpanDraft den Werkstoff verwendet.

<figure class="spandraft-dialog"><img src="../assets/screenshots/werkstoffeditor.png" alt="Fenster für einen neuen Werkstoff"></figure>

| Feld | Bedeutung |
| --- | --- |
| **Kategorie** | Ordnet den Werkstoff einer Kategorie zu. Auf die Berechnung hat sie keinen Einfluss. |
| **Werkstoffnummer**, **Andere Normen** | Zur Identifikation. Mehrere Bezeichnungen in **Andere Normen** mit Semikolon trennen, zum Beispiel *AISI 304; UNS S30400*. |
| **Elastizitätsmodul *E*** | Pflichtfeld, größer als null. |
| **Festigkeitskennwert** | Pflichtfeld: zuerst die Art wählen, **Streckgrenze** *R*<sub>e</sub> oder **0,2-%-Dehngrenze** *R*<sub>p0,2</sub>, dann den Wert. |
| **Dichte *ρ*** | Wahlweise. Nötig für das [Eigengewicht](lasten/eigengewicht.md). |
| **Poissonzahl *ν*** | Wahlweise, strikt zwischen −1 und 0,5. Sie geht nicht in die Berechnung ein. |

## Kennwerttyp festlegen { #kennwerttyp }

In Dateien älterer Versionen kann bei einem eigenen Werkstoff die Art des Festigkeitskennwerts fehlen; er zeigt dann *Typ nicht festgelegt*. Vor dem Speichern und vor dem Bericht muss sie mit **Anpassen…** auf *R*<sub>e</sub> oder *R*<sub>p0,2</sub> festgelegt werden.

## Probleme mit der Bibliothek { #meldungen }

- **Gleicher Name, andere Daten:** Beim Speichern eines Projektwerkstoffs in die Bibliothek können Sie den vorhandenen Eintrag ersetzen oder die Bezeichnung ändern.
- **Speichern in der Bibliothek fehlgeschlagen:** Die Eingaben bleiben im Editor erhalten. Prüfen Sie den Zugriff auf den Datenordner und versuchen Sie es erneut.
- **Materialbibliothek nicht verfügbar:** Mitgelieferte Werkstoffe und die Kopien im Projekt bleiben nutzbar. Starten Sie SpanDraft neu, um die Bibliothek erneut zu laden.
