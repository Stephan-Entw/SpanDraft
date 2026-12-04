# Neues Projekt

Ein Projekt beginnt mit der Seite **Neues Projekt**: Projektangaben und mindestens ein Abschnitt mit Länge, Querschnitt und Werkstoff. Geöffnet wird sie mit **Datei › Neues Projekt** (Ctrl+N) oder auf der [Startseite](../oberflaeche/startseite.md). Ist im Fenster schon ein Projekt offen, öffnet SpanDraft dafür ein neues Fenster.

<figure class="spandraft-window">
  <a href="../assets/screenshots/neues-projekt.png"><img src="../assets/screenshots/neues-projekt.png" alt="Seite Neues Projekt mit leeren Projektangaben und einem Abschnitt"></a>
  <ol class="spandraft-callouts">
    <li class="top start" data-anchor="neues-projekt#angaben"><a href="#projektangaben"><b>Projektangaben</b><span>Titel, Ersteller, Projekt, Referenz</span></a></li>
    <li class="top end" data-anchor="neues-projekt#erstellen"><a href="#erstellen"><b>Projekt erstellen</b><span>wählbar, sobald alles vollständig ist</span></a></li>
    <li class="bottom start" data-anchor="neues-projekt#laenge"><a href="../modell/balken-abschnitte.md"><b>Länge</b><span>des Abschnitts</span></a></li>
    <li class="bottom high" data-anchor="neues-projekt#querschnitt"><a href="../modell/querschnitt.md"><b>Querschnitt auswählen</b></a></li>
    <li class="bottom" data-anchor="neues-projekt#werkstoff"><a href="../modell/werkstoff.md"><b>Werkstoff auswählen</b></a></li>
    <li class="bottom high end" data-anchor="neues-projekt#hinzufuegen"><a href="../modell/balken-abschnitte.md"><b>Abschnitt hinzufügen</b><span>weitere Abschnitte</span></a></li>
  </ol>
</figure>

## Projektangaben { #projektangaben }

| Feld | Bedeutung |
| --- | --- |
| **Titel** | Pflichtfeld. Überschrift des [Berichts](../bericht.md). |
| **Erstellt von** | Erscheint im Bericht. SpanDraft trägt den zuletzt eingegebenen Namen ein, beim ersten Projekt unter Windows den Benutzernamen. |
| **Projekt**, **Referenz** | Erscheinen im Bericht, zum Beispiel Auftrag und Zeichnungsnummer. |

## Abschnitte

Jeder Abschnitt braucht eine **Länge**, einen [Querschnitt](../modell/querschnitt.md) und einen [Werkstoff](../modell/werkstoff.md). Ein Klick auf **Querschnitt auswählen** oder **Werkstoff auswählen** öffnet die Auswahl. Weitere Abschnitte, ihr Menü **···** und was sie bewirken, beschreibt [Balken und Abschnitte](../modell/balken-abschnitte.md).

## Projekt erstellen { #erstellen }

**Projekt erstellen** wird wählbar, sobald der Titel eingetragen ist und jeder Abschnitt eine gültige Länge, einen Querschnitt und einen Werkstoff hat. Danach zeigt das Fenster die [Skizze](../oberflaeche/skizze.md); als Nächstes kommen [Lager](../modell/lager/lager-setzen.md) und [Lasten](../modell/lasten/punktkraft.md). Die Angaben lassen sich später in den [Projekteigenschaften](projekteigenschaften.md) ändern.

**Abbrechen** verwirft die Eingaben. Bis zum Erstellen sichert SpanDraft die Eingaben als Entwurf, siehe [Wiederherstellung](wiederherstellung.md).

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Titel fehlt noch.* | Einen Titel eingeben. |
| *Eine endliche Länge größer als null eingeben.* | Für den Abschnitt eine positive Länge eingeben. |
