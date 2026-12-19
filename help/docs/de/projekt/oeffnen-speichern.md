# Projekte öffnen und speichern

Eine `.spandraft`-Datei enthält das Modell, die Projektangaben und die Lage der Beschriftungen. Werkstoffe und Querschnitte werden als Kopien gespeichert. Bibliotheksänderungen wirken sich erst aus, wenn Sie den gewünschten Eintrag dem Abschnitt erneut zuweisen. Ein gespeichertes Projekt lässt sich daher auch ohne die ursprünglichen Bibliotheken öffnen.

## Projektfenster und Dateizugriff { #oeffnen }

Jedes geöffnete Projekt hat ein eigenes Fenster. Ist die Datei bereits offen, holt SpanDraft deren Fenster nach vorn. Ein vorhandenes Startfenster kann ein neu geöffnetes Projekt aufnehmen. Liegt für den Pfad ein [Wiederherstellungsstand](wiederherstellung.md) vor, öffnet SpanDraft stattdessen die Wiederherstellungsliste. **Zuletzt verwendet** enthält die zuletzt geöffneten oder gespeicherten Dateien. Wurde eine Datei verschoben, öffnen Sie sie am neuen Ort über **Datei → Öffnen…**. **Aus Liste entfernen** löscht nur den Eintrag.

Unter Windows übernehmen sowohl die Store- als auch die GitHub-Installation das Öffnen per Doppelklick und die Links zu den Beispielprojekten im Handbuch. Läuft SpanDraft bereits, leitet der zweite Start die Anfrage an die laufende Instanz weiter.

## Speichern { #speichern }

Beim ersten **Speichern** (<kbd>Ctrl</kbd>+<kbd>S</kbd>) fragt SpanDraft nach dem Dateinamen. **Speichern unter…** (<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>S</kbd>) schreibt den aktuellen Stand in eine andere Datei und verbindet das Fenster anschließend mit dieser Datei. Verwendet ein anderes Fenster oder ein laufender Vorgang das Ziel, wählen Sie ein anderes Ziel oder wechseln Sie zum Fenster mit der betreffenden Datei.

## Schließen und Beenden { #schliessen }

**Projekt schließen** kehrt zur Startansicht zurück oder schließt das Fenster, wenn bereits ein anderes Startfenster vorhanden ist. Beim Schließen eines Projekts oder Fensters und beim Beenden von SpanDraft fragt das Programm für jedes betroffene Projekt mit ungespeicherten Änderungen nach. **Nicht speichern** verwirft auch die zugehörigen Wiederherstellungsdaten. **Abbrechen** lässt die Arbeit offen. Nach einem unerwarteten Ende bietet die [Wiederherstellung](wiederherstellung.md) gesicherte Arbeitsstände an.

## Wenn Öffnen oder Speichern scheitert { #meldungen }

- **Datei aus einer neueren Version:** Aktualisieren Sie SpanDraft über den [Microsoft Store](https://apps.microsoft.com/detail/9NVWB1M86PDZ) oder installieren Sie einen neueren [GitHub-Release](https://github.com/Stephan-Entw/SpanDraft/releases).
- **Dateiaktion konnte nicht abgeschlossen werden:** Prüfen Sie beim Öffnen, ob der gewählte Pfad erreichbar und die Datei lokal verfügbar ist. Prüfen Sie beim Speichern Schreibrechte und freien Speicherplatz. Während eine Dateiaktion läuft, warten Sie deren Abschluss ab.
- **Kennwerttyp fehlt:** Bei älteren Projektdateien kann ein eigener Werkstoff ohne Kennwerttyp vorliegen. Vor dem Speichern oder Erstellen eines Berichts [Re oder Rp0,2 festlegen](../bibliotheken/werkstoffkennwerte.md#kennwerttyp).
- **Die laufende Instanz antwortet nicht oder lehnt die Anfrage ab:** Wiederholen Sie den Vorgang im laufenden SpanDraft. Reagiert die Instanz auch dort nicht, beenden Sie sie bei Bedarf über den Task-Manager und starten Sie SpanDraft erneut.
- **Der eigene Datenordner kann beim Start nicht bestimmt werden:** SpanDraft bricht den Start ab, um Einstellungen, Bibliotheken und Wiederherstellung vor dem Zugriff auf Daten einer anderen Installation zu schützen. Installieren Sie SpanDraft erneut.
