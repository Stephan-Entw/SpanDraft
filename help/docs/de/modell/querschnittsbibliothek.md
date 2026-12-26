# Querschnitte finden und vergleichen

Die **Querschnittsbibliothek** ist Ihre persönliche Sammlung wiederverwendbarer Profile. Sie erreichen sie auf der Startseite oder über **Bearbeiten → Querschnittsbibliothek …**. Die Sammlung steht in jedem Projekt zur Verfügung.

**Noch keine Einträge?** Die Liste zeigt nur gespeicherte Vorlagen. Über [Neuer Querschnitt](../bibliotheken/querschnitte-verwalten.md#neu) stehen acht [Grundformen](../bibliotheken/querschnitt-definieren.md#form) bereit – Rechteck, Rechteckrohr, Kreis, Rundrohr, I/H-, U-, T- und Winkelprofil. Alternativ lassen sich [Profile aus CAD importieren](../bibliotheken/cad-import.md) oder [Tabellenwerte eingeben](../bibliotheken/benutzerdefiniert.md).

<figure class="spandraft-window single-row">
  <a href="../assets/screenshots/profilbestand.png"><img src="../assets/screenshots/profilbestand.png" alt="Querschnittsbibliothek mit neun Profilen. Der Rahmenholm ist unter Favoriten und Rahmenbau markiert. Rechts stehen die Maße und Werte des Rechtecks."></a>
  <ol class="spandraft-callouts">
    <li class="top" data-anchor="profilbestand#filter"><a href="#suche"><b>Suche und Filter</b><span>Liste eingrenzen</span></a></li>
    <li class="top" data-anchor="profilbestand#neu"><a href="../bibliotheken/querschnitte-verwalten.md#neu"><b>Neuer Querschnitt</b><span>Profil anlegen</span></a></li>
    <li class="top" data-anchor="profilbestand#profil"><a href="#vergleich"><b>Vorschau</b><span>Maße prüfen</span></a></li>
    <li class="bottom" data-anchor="profilbestand#gruppen"><a href="../bibliotheken/querschnitte-verwalten.md#gruppen"><b>Gruppen und Favoriten</b><span>Profile ordnen</span></a></li>
    <li class="bottom" data-anchor="profilbestand#aktionen"><a href="../bibliotheken/querschnitte-verwalten.md#vorlagen"><b>Duplizieren</b><span>Variante anlegen</span></a></li>
  </ol>
</figure>

## Ein Profil wiederfinden { #suche }

Die Suche erfasst Namen, Form, Maße und Gruppe. Mit **Rahmenbau** als Gruppenfilter und *Rechteck* als Suchbegriff finden Sie zum Beispiel auch den *Rahmenholm*, obwohl die Form im Namen fehlt.

**Warum ist der Rahmenholm zweimal markiert?** Der Stern macht ihn zusätzlich unter **Favoriten** erreichbar. Beide Zeilen gehören zum selben Eintrag. Eine Änderung gilt deshalb an beiden Stellen.

<span id="gruppen"></span><span id="vorlagen"></span>

[Gruppen und Favoriten verwalten](../bibliotheken/querschnitte-verwalten.md#gruppen) · [Vorlagen anlegen und ändern](../bibliotheken/querschnitte-verwalten.md)

## Profile vergleichen { #vergleich }

Ein Klick auf einen Spaltenkopf sortiert jede Gruppe für sich. Ein weiterer kehrt die Reihenfolge um. So finden Sie beispielsweise innerhalb von *Rahmenbau* das Profil mit dem größten *I*<sub>y</sub>.

- **Flächenträgheitsmoment I** – Bei gleichem Werkstoff ist das Profil mit dem größeren *I* um die betrachtete Hauptachse biegesteifer.
- **Widerstandsmoment W** – Unterscheiden sich die Werte der beiden Randseiten, steht in der Liste der kleinere. Die [Detailansicht](../bibliotheken/querschnittswerte.md) zeigt beide Werte.

Die Vorschau rechts zeigt die markierte Vorlage. Ein Doppelklick öffnet sie zum Bearbeiten. Die [Einbaulage](einbaulage.md) legen Sie für jeden Abschnitt separat fest.

## Wo ist mein Projektprofil? { #projekt }

Ein nur am Balken definierter Querschnitt bleibt im Projekt. Für die [Auswahl am Balken](querschnitt.md#projekt) öffnen Sie **Querschnitt → Querschnittsbibliothek …** auf der Abschnittskarte. Dort erscheint zusätzlich **Im Projekt**. Hier können Sie auch [ein Profil in die Bibliothek übernehmen](../bibliotheken/querschnitte-verwalten.md#aus-projekt).

<span id="anpassen"></span>

Für eine [Änderung an nur einem Abschnitt](querschnitt.md#anpassen) öffnen Sie die Projektkopie. Fehlt eine gespeicherte Vorlage trotz leerem Suchfeld und **Alle Gruppen**, prüfen Sie die [Bibliothekswiederherstellung](bibliothekswiederherstellung.md).

[Fehlende Einträge oder Gruppen prüfen](../bibliotheken/probleme.md) · [Bibliothek sichern](bibliothekswiederherstellung.md)
