# Werkstoff

Jeder Abschnitt hat einen Werkstoff. SpanDraft braucht den Elastizitätsmodul *E* für die Verformung, den Festigkeitskennwert für den [Sicherheitsfaktor](../ergebnisse/spannung-sicherheit.md) und, bei eingeschaltetem [Eigengewicht](lasten/eigengewicht.md), die Dichte *ρ*. Ausgewählt wird er auf der Abschnittskarte mit **Werkstoff auswählen** oder **Ändern ›**, siehe [Balken und Abschnitte](balken-abschnitte.md).

<figure class="spandraft-window">
  <a href="../assets/screenshots/werkstoff.png"><img src="../assets/screenshots/werkstoff.png" alt="Seite Werkstoff auswählen mit den mitgelieferten Werkstoffen"></a>
  <ol class="spandraft-callouts">
    <li class="top" data-anchor="werkstoff#suche"><a href="#auswaehlen"><b>Suche</b><span>nach Bezeichnung und Nummer</span></a></li>
    <li class="top high" data-anchor="werkstoff#neu"><a href="#eigene"><b>Neuer Werkstoff</b><span>eigenen Werkstoff anlegen</span></a></li>
    <li class="top end" data-anchor="werkstoff#uebernehmen"><a href="#auswaehlen"><b>Übernehmen</b><span>für den Abschnitt</span></a></li>
    <li class="bottom start" data-anchor="werkstoff#filter"><a href="#auswaehlen"><b>Kategorien und Quelle</b><span>Liste eingrenzen</span></a></li>
    <li class="bottom" data-anchor="werkstoff#liste"><a href="#auswaehlen"><b>Werkstoffe</b><span>mit E und Festigkeitskennwert</span></a></li>
    <li class="bottom end" data-anchor="werkstoff#eigenschaften"><a href="#auswaehlen"><b>Eigenschaften</b><span>des markierten Werkstoffs</span></a></li>
  </ol>
</figure>

## Werkstoff auswählen { #auswaehlen }

Die Liste zeigt die Werkstoffe mit Bezeichnung, Werkstoffnummer, *E* und Festigkeitskennwert. Ein Klick markiert einen Werkstoff, rechts stehen seine Eigenschaften. **Übernehmen** gibt ihn dem Abschnitt, **Abbrechen** lässt den bisherigen.

| Zeichen und Filter | Bedeutung |
| --- | --- |
| Häkchen, *(aktuell im Projekt)* | Der Werkstoff, den der Abschnitt jetzt hat. |
| Schloss | Mitgelieferter Werkstoff, schreibgeschützt. |
| **Kategorien** | Konstruktionsstahl, Edelstahl, Legierter Stahl, Aluminium oder Sonstige. |
| **Quelle** | **Aktuell im Projekt**, **Mitgelieferte Werkstoffe** oder **Meine Werkstoffe**. |

Die mitgelieferten Werte sind Referenzwerte. Ein **Hinweis** unter den Eigenschaften nennt ihre Grenzen, etwa die Dicke, für die sie gelten. Für ein konkretes Bauteil gelten die Angaben aus Norm, Datenblatt oder Werkstoffzeugnis.

## Eigene Werkstoffe { #eigene }

Unter den Eigenschaften stehen die Schaltflächen für den markierten Werkstoff:

| Schaltfläche | Wirkung |
| --- | --- |
| **Kopie erstellen…** | Bei mitgelieferten Werkstoffen: legt eine bearbeitbare Kopie in **Meine Werkstoffe** an. |
| **Anpassen…** | Beim Werkstoff des Projekts: ändert ihn nur für dieses Projekt. Bei eigenen Werkstoffen: bearbeitet den Eintrag der Bibliothek. |
| **In Bibliothek speichern…** | Beim Werkstoff des Projekts: übernimmt ihn in **Meine Werkstoffe**. |
| **Löschen** | Bei eigenen Werkstoffen: entfernt den Eintrag aus der Bibliothek. Projekte, die ihn verwenden, bleiben unverändert. |

**Neuer Werkstoff** öffnet ein leeres Fenster für einen eigenen Werkstoff:

<figure class="spandraft-dialog"><img src="../assets/screenshots/werkstoffeditor.png" alt="Fenster für einen neuen Werkstoff"></figure>

| Feld | Bedeutung |
| --- | --- |
| **Bezeichnung** | Pflichtfeld. Muss in **Meine Werkstoffe** eindeutig sein. |
| **Kategorie** | Ordnet den Werkstoff einer Kategorie zu. Auf die Berechnung hat sie keinen Einfluss. |
| **Werkstoffnummer**, **Andere Normen** | Zur Identifikation. Mehrere Bezeichnungen in **Andere Normen** mit Semikolon trennen, zum Beispiel *AISI 304; UNS S30400*. |
| **Elastizitätsmodul *E*** | Pflichtfeld, größer als null. |
| **Festigkeitskennwert** | Pflichtfeld: zuerst die Art wählen, **Streckgrenze** *R*<sub>e</sub> oder **0,2-%-Dehngrenze** *R*<sub>p0,2</sub>, dann den Wert. |
| **Dichte *ρ*** | Wahlweise. Nötig für das [Eigengewicht](lasten/eigengewicht.md). |
| **Poissonzahl *ν*** | Wahlweise, zwischen −1 und 0,5. Sie geht nicht in die Berechnung ein. |
| **Hinweis** | Freier Text, der unter den Eigenschaften erscheint. |

Das Projekt speichert alle Werte des Werkstoffs mit. Ändert sich der Eintrag in der Bibliothek später, bleiben bestehende Projekte unverändert.

## Kennwerttyp festlegen { #kennwerttyp }

In Dateien älterer Versionen kann bei einem eigenen Werkstoff die Art des Festigkeitskennwerts fehlen; er zeigt dann *Typ nicht festgelegt*. Vor dem Speichern und vor dem Bericht muss sie mit **Anpassen…** auf *R*<sub>e</sub> oder *R*<sub>p0,2</sub> festgelegt werden.

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Eine Werkstoffbezeichnung eingeben.* | Eine Bezeichnung eingeben. |
| *Dieser Name existiert bereits in Ihrer Bibliothek. Einen anderen Namen wählen.* | Eine andere Bezeichnung eingeben. |
| *Re oder Rp0,2 auswählen.* | Die Art des Festigkeitskennwerts wählen. |
| *Werkstoffwerte und Hinweise unter den Eingaben prüfen.* | Die markierten Felder korrigieren: *E* und Festigkeitskennwert größer als null, Dichte leer oder größer als null. |
| *Die Poissonzahl muss strikt zwischen −1 und 0,5 liegen.* | Einen Wert zwischen −1 und 0,5 eingeben oder das Feld leeren. |
| *Ein eigener Werkstoff mit der Bezeichnung „…“ und anderen Daten ist bereits vorhanden.* | Beim Speichern in die Bibliothek: **Vorhandenen ersetzen** oder **Bezeichnung anpassen** wählen. |
| *Die Bibliothek konnte nicht gespeichert werden. …* | Erneut versuchen. Die Eingaben bleiben erhalten. |
| *Ihre Materialbibliothek konnte nicht geladen werden und ist nicht verfügbar. …* | Mitgelieferte Werkstoffe und Werkstoffe des Projekts bleiben nutzbar. SpanDraft neu starten. |
