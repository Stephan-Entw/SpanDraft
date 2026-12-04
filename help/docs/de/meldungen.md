# Meldungen

Diese Seite führt alle Meldungen von SpanDraft auf, geordnet nach den Seiten des Handbuchs. Die Abhilfe steht jeweils auf der verlinkten Seite.

## Bezeichnung { #bezeichnung }

Diese Meldungen erscheinen in jedem Dialog mit dem Feld **Bezeichnung**.

| Meldung | Abhilfe |
| --- | --- |
| *Eine nicht leere Bezeichnung eingeben.* | Eine Bezeichnung eingeben. |
| *Diese Bezeichnung wird im Projekt bereits verwendet.* | Eine Bezeichnung wählen, die noch kein anderes Element trägt. Groß- und Kleinschreibung zählen dabei nicht. |
| *Die Bezeichnung g ist für Eigengewicht reserviert.* | Eine andere Bezeichnung wählen, siehe [Eigengewicht](modell/lasten/eigengewicht.md). |

## Installation

- *Die laufende SpanDraft-Instanz antwortet nicht.*
- *Die Anfrage konnte von der laufenden SpanDraft-Instanz nicht verarbeitet werden.*
- *SpanDraft kann seinen eigenen Datenordner nicht bestimmen und startet nicht, damit keine Daten einer anderen SpanDraft-Installation verwendet werden.*

Abhilfe: [Installation](einfuehrung/installation.md#meldungen)

## Skizze

- *Eine endliche Länge größer als null eingeben.*
- *Die gewünschte Länge schließt vorhandene Lager oder Lasten aus.*<br>*Balkenlänge darf vorhandene Lager nicht ausschließen.*
- *Die Änderung ist nicht möglich, weil sonst diese Elemente ungültig würden: …*

Abhilfe: [Skizze](oberflaeche/skizze.md#balkenlaenge)

## Neues Projekt

- *Titel fehlt noch.*
- *Eine endliche Länge größer als null eingeben.*

Abhilfe: [Neues Projekt](projekt/neues-projekt.md#meldungen)

## Öffnen und Speichern

- *Diese Datei wurde mit einer neueren SpanDraft-Version erstellt. Aktualisiere SpanDraft, um sie zu öffnen.*
- *Die Projektdatei ist nicht mehr vorhanden.*
- *Projektdatei nicht gefunden.* … *Soll der Eintrag aus „Zuletzt verwendet“ entfernt werden?*
- *Die Projektdatei wird von einem anderen Projekt oder Vorgang verwendet.*
- *Bitte eine lokale Projektdatei auswählen.*
- *Eine Projektdateiaktion läuft bereits.*
- *Die Projektaktion konnte nicht abgeschlossen werden.*
- *Vor dem Speichern oder Erstellen eines Berichts den Kennwerttyp im Werkstoffeditor auf Re oder Rp0,2 festlegen.*

Abhilfe: [Öffnen und Speichern](projekt/oeffnen-speichern.md#meldungen)

## Projekteigenschaften

- *Die Änderung ist nicht möglich, weil sonst diese Elemente ungültig würden: …*
- *Die Länge muss größer als die letzte Abschnittsgrenze sein.*
- *Eigengewicht kann nicht berücksichtigt werden. Für den Werkstoff von Abschnitt n ist keine Dichte angegeben.*

Abhilfe: [Projekteigenschaften](projekt/projekteigenschaften.md#meldungen)

## Wiederherstellung

- *Diese Arbeit ist nicht durch Wiederherstellungsdaten geschützt. Die Bearbeitung ist gesperrt, bis die Wiederherstellungsdaten erneut gesichert oder das Projekt gespeichert wurde.*
- *Die Wiederherstellung konnte nicht aktualisiert werden. Ihr Projekt bleibt in diesem Fenster erhalten.*
- *Der Wiederherstellungsbereich konnte nicht gelesen werden; ungespeicherte Arbeit kann deshalb nicht geprüft werden. Erneut versuchen?*
- *Die Wiederherstellung konnte nicht abgeschlossen werden.*

Abhilfe: [Wiederherstellung](projekt/wiederherstellung.md#meldungen)

## Balken und Abschnitte

- *Eine endliche Länge größer als null eingeben.*
- *Die Änderung ist nicht möglich, weil sonst diese Elemente ungültig würden: …*

Abhilfe: [Balken und Abschnitte](modell/balken-abschnitte.md#meldungen)

## Werkstoff

- *Eine Werkstoffbezeichnung eingeben.*
- *Dieser Name existiert bereits in Ihrer Bibliothek. Einen anderen Namen wählen.*
- *Re oder Rp0,2 auswählen.*
- *Werkstoffwerte und Hinweise unter den Eingaben prüfen.*
- *Die Poissonzahl muss strikt zwischen −1 und 0,5 liegen.*
- *Ein eigener Werkstoff mit der Bezeichnung „…“ und anderen Daten ist bereits vorhanden.*
- *Die Bibliothek konnte nicht gespeichert werden. …*
- *Ihre Materialbibliothek konnte nicht geladen werden und ist nicht verfügbar. …*

Abhilfe: [Werkstoff](modell/werkstoff.md#meldungen)

## Querschnitt

- *Eine endliche Zahl größer als null eingeben.*
- *Eine endliche Zahl größer oder gleich null eingeben.*
- *Diese Parameter ergeben keinen gültigen, darstellbaren Querschnitt. Abmessungen und Radien prüfen.*
- *Die Dicke muss eine positive Öffnung bzw. einen Schenkelüberstand lassen.*
- *Der Steg muss dünner als die Profilbreite sein.*
- *Die Flansche müssen eine positive freie Steghöhe lassen.*
- *Der Radius muss in die verfügbare Öffnung bzw. den Überstand passen.*
- *Wählen Sie bitte die Achse für die Berechnung.*
- *Einen Querschnittnamen eingeben.*
- *Dieser Name existiert bereits in Ihrer Bibliothek. Einen anderen Namen wählen.*

Abhilfe: [Querschnitt](modell/querschnitt.md#meldungen)

## Lager setzen und bearbeiten

- *An dieser Position ist bereits ein Lager vorhanden.*
- *Die Position muss innerhalb des Balkens liegen (0 ≤ x ≤ L).*
- *Der Abstand darf höchstens so groß sein wie der Abschnitt.*

Abhilfe: [Lager setzen und bearbeiten](modell/lager/lager-setzen.md#meldungen)

## Einspannung

- *An einem Gelenk sind Einspannung und Drehfeder nicht möglich.*

Abhilfe: [Einspannung](modell/lager/einspannung.md#meldungen)

## Wegfeder

- *Steifigkeit größer als null eingeben.*
- *An dieser Position ist bereits ein Lager vorhanden.*

Abhilfe: [Wegfeder](modell/lager/wegfeder.md#meldungen)

## Drehfeder

- *Steifigkeit größer als null eingeben.*
- *An einem Gelenk sind Einspannung und Drehfeder nicht möglich.*

Abhilfe: [Drehfeder](modell/lager/drehfeder.md#meldungen)

## Gelenk

- *Das Gelenk muss innerhalb des Balkens liegen, nicht an einem Balkenende.*
- *An dieser Stelle gibt es bereits ein Gelenk.*
- *An einer Einspannung ist kein Gelenk möglich.*<br>*An einer Drehfeder ist kein Gelenk möglich.*<br>*An einem Gelenk sind Einspannung und Drehfeder nicht möglich.*
- *An einem Moment ist kein Gelenk möglich.*<br>*An einem Gelenk kann kein Moment wirken.*
- *Prüfe die Lagerung und die Gelenke. Das Modell ist nicht ausreichend gehalten.*

Abhilfe: [Gelenk](modell/lager/gelenk.md#meldungen)

## Ausreichend gelagert

- **Noch keine Ergebnisse**<br>*Ergänze eine Lagerung, damit das Modell berechnet werden kann.*
- **Modell nicht stabil**<br>*Prüfe die Lagerung. Das Modell ist nicht ausreichend gehalten.*
- **Modell nicht stabil**<br>*Prüfe die Lagerung und die Gelenke. Das Modell ist nicht ausreichend gehalten.*

Abhilfe: [Ausreichend gelagert](modell/lager/ausreichend-gelagert.md#meldungen)

## Punktkraft

- *Eine endliche Zahl eingeben.*
- *Die Position muss innerhalb des Balkens liegen (0 ≤ x ≤ L).*

Abhilfe: [Punktkraft](modell/lasten/punktkraft.md#meldungen)

## Moment

- *Eine endliche Zahl eingeben.*
- *Die Position muss innerhalb des Balkens liegen (0 ≤ x ≤ L).*
- *An einem Gelenk kann kein Moment wirken.*

Abhilfe: [Moment](modell/lasten/moment.md#meldungen)

## Streckenlast

- *Der Bereich muss 0 ≤ Start X < Ende X ≤ Balkenlänge erfüllen.*
- *Eine endliche Zahl eingeben.*
- *Der Abstand darf höchstens so groß sein wie der Abschnitt.*

Abhilfe: [Streckenlast](modell/lasten/streckenlast.md#meldungen)

## Eigengewicht

- *Eigengewicht kann nicht berücksichtigt werden. Für den Werkstoff ist keine Dichte angegeben.*
- *Eigengewicht kann nicht berücksichtigt werden. Benennen Sie zuerst die vorhandene Entity mit der Bezeichnung g oder G um.*

Abhilfe: [Eigengewicht](modell/lasten/eigengewicht.md#meldungen)

## Berechnung

- **Noch keine Ergebnisse**<br>*Ergänze eine Lagerung, damit das Modell berechnet werden kann.*
- **Noch keine Ergebnisse**<br>*Prüfe, ob alle Modellangaben vollständig und gültig sind.*
- **Modell nicht stabil**<br>*Prüfe die Lagerung. Das Modell ist nicht ausreichend gehalten.*
- **Berechnung nicht möglich**<br>*Für dieses Modell konnte kein numerisch verlässliches Ergebnis ermittelt werden. Prüfe Lagerabstände und Steifigkeiten.*
- **Berechnung nicht möglich**<br>*Die Berechnung konnte nicht abgeschlossen werden. Prüfe das Modell und die Eingabewerte.*

Abhilfe: [Berechnung](ergebnisse/berechnung.md#meldungen)

## Bericht

- *Bitte ein Exportziel mit der Dateiendung .pdf wählen.*
- *Die Projektdatei darf nicht als PDF-Exportziel verwendet werden.*
- *Zoom zwischen 25 und 400 % eingeben.*
- *Der Bericht konnte nicht erstellt oder ausgegeben werden.*
- *Vor dem Speichern oder Erstellen eines Berichts den Kennwerttyp im Werkstoffeditor auf Re oder Rp0,2 festlegen.*

Abhilfe: [Bericht](bericht.md#meldungen)

## Einstellungen

- *Bestätigen oder verwerfen Sie zunächst die aktive Bearbeitung, bevor Sie deren Eingabeeinheiten ändern. Ihre Änderungen in den Einstellungen bleiben erhalten.*
- *Die Einstellungen konnten nicht gespeichert werden.*

Abhilfe: [Einstellungen](einstellungen.md#meldungen)
