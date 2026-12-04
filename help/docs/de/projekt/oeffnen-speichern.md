# Öffnen und Speichern

Ein Projekt wird als Datei mit der Endung `.spandraft` gespeichert. Sie enthält das ganze Modell mit Werkstoffen und Querschnitten, die Projektangaben und die Lage der Beschriftungen. Werkstoff und Querschnitt sind Kopien: Spätere Änderungen in den Bibliotheken ändern gespeicherte Projekte nicht.

## Öffnen

- **Datei › Öffnen…** (Ctrl+O) oder **Projekt öffnen** auf der [Startseite](../oberflaeche/startseite.md).
- Ein Klick in der Liste **Zuletzt verwendet** auf der Startseite.
- Ein Doppelklick auf die Datei im Windows-Explorer.

Jedes Projekt öffnet in einem eigenen Fenster; ein Fenster mit der Startseite wird dafür verwendet. Ist das Projekt schon offen, holt SpanDraft dessen Fenster nach vorn.

## Speichern

**Datei › Speichern** (Ctrl+S) schreibt das Projekt in seine Datei. Beim ersten Speichern fragt SpanDraft nach dem Dateinamen, wie bei **Datei › Speichern unter…** (Ctrl+Shift+S).

## Schließen { #schliessen }

**Datei › Projekt schließen** schließt das Projekt. Das Fenster zeigt danach die Startseite; ist schon ein anderes Fenster mit der Startseite offen, schließt es sich. Hat das Projekt nicht gespeicherte Änderungen, fragt SpanDraft *Änderungen an „…“ vor dem Verlassen speichern?* mit **Speichern**, **Nicht speichern** und **Abbrechen**. Dasselbe gilt beim Schließen des Fensters und beim Beenden.

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Diese Datei wurde mit einer neueren SpanDraft-Version erstellt. Aktualisiere SpanDraft, um sie zu öffnen.* | SpanDraft aktualisieren, siehe [Installation](../einfuehrung/installation.md). |
| *Die Projektdatei ist nicht mehr vorhanden.* | Die Datei wurde gelöscht, verschoben oder umbenannt. Sie über **Datei › Öffnen…** am neuen Ort öffnen. |
| *Projektdatei nicht gefunden.* … *Soll der Eintrag aus „Zuletzt verwendet“ entfernt werden?* | Erscheint beim Klick auf einen Eintrag der Startseite. **Aus Liste entfernen** löscht nur den Eintrag. |
| *Die Projektdatei wird von einem anderen Projekt oder Vorgang verwendet.* | Das andere Fenster mit dieser Datei verwenden oder einen anderen Dateinamen wählen. |
| *Bitte eine lokale Projektdatei auswählen.* | Eine Datei auf einem lokalen Laufwerk wählen. |
| *Eine Projektdateiaktion läuft bereits.* | Warten, bis Öffnen oder Speichern abgeschlossen ist. |
| *Die Projektaktion konnte nicht abgeschlossen werden.* | Speicherort, Schreibrechte und freien Speicherplatz prüfen und erneut versuchen. |
| *Vor dem Speichern oder Erstellen eines Berichts den Kennwerttyp im Werkstoffeditor auf Re oder Rp0,2 festlegen.* | Betrifft Werkstoffe aus älteren Dateien, siehe [Werkstoff](../modell/werkstoff.md#kennwerttyp). |
