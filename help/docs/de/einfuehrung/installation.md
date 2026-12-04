# Installation

SpanDraft läuft unter Windows (x64). Es gibt zwei Wege:

| Weg | Hinweise |
| --- | --- |
| [Microsoft Store](https://apps.microsoft.com/detail/9NVWB1M86PDZ) | Der Store hält SpanDraft aktuell. |
| Installationsprogramm von [GitHub](https://github.com/Stephan-Entw/SpanDraft/releases) | Die Datei `SpanDraft-<Version>-win-x64-setup.exe` installiert SpanDraft für den angemeldeten Benutzer, ohne Administratorrechte, nach `%LOCALAPPDATA%\Programs\SpanDraft`. Eine Verknüpfung auf dem Desktop ist wählbar. |

Beide Wege verknüpfen Projektdateien (`.spandraft`) mit SpanDraft, so dass ein Doppelklick sie öffnet. Sie richten außerdem die Links ein, mit denen dieses Handbuch [Beispiele](../beispiele/einfeldtraeger.md) direkt in SpanDraft öffnet. Weitere Programme sind nicht nötig.

Deinstalliert wird SpanDraft in den Windows-Einstellungen unter **Apps**.

## Ein Programm, mehrere Fenster

SpanDraft läuft nur einmal. Wird es erneut gestartet oder eine Projektdatei per Doppelklick geöffnet, übernimmt das laufende Programm die Anfrage und öffnet das Projekt in einem Fenster.

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Die laufende SpanDraft-Instanz antwortet nicht.* | SpanDraft beenden, gegebenenfalls im Task-Manager, und neu starten. |
| *Die Anfrage konnte von der laufenden SpanDraft-Instanz nicht verarbeitet werden.* | Die Anfrage im laufenden SpanDraft wiederholen, zum Beispiel über **Datei › Öffnen…**. |
| *SpanDraft kann seinen eigenen Datenordner nicht bestimmen und startet nicht, damit keine Daten einer anderen SpanDraft-Installation verwendet werden.* | SpanDraft neu installieren. Die Meldung schützt Einstellungen, Bibliotheken und Wiederherstellungsdaten. |
