# Bibliothek fehlt oder ist gesperrt

**Fehlen nur einzelne Einträge?** Leeren Sie das Suchfeld und setzen Sie die Filter zurück. Prüfen Sie auch die Quelle. Einträge unter **Im Projekt** können ausschließlich in der Projektdatei gespeichert sein. Sie können [Querschnitte](querschnitte-verwalten.md#aus-projekt) und [Werkstoffe](werkstoffe-verwalten.md#projekt) von dort in die Bibliothek übernehmen.

**Sind beide Bibliotheken plötzlich leer?** Prüfen Sie unter **Bearbeiten → Einstellungen… → Bibliotheken** den angezeigten Speicherort, bevor Sie neue Einträge anlegen. Nach einem Ordnerwechsel liegen Ihre bisherigen Dateien weiterhin im alten Ordner.

## Der Bibliotheksordner ist nicht erreichbar { #ordner }

1. Vergleichen Sie den Pfad in der Meldung mit dem tatsächlichen Speicherort. Verbinden Sie das Laufwerk wieder oder stellen Sie die Netzwerkverbindung her. Warten Sie bei einem Cloudordner, bis die Dateien lokal verfügbar sind.
2. Wählen Sie **Erneut versuchen**. Solange der gewählte Ordner unerreichbar ist, legt SpanDraft dort keine Ersatzbibliotheken an. Sie können an Ihren Projekten weiterarbeiten.
3. Haben Sie den Ordner verschoben, wählen Sie **Ordner auswählen …** und öffnen Sie den Ordner mit den Bibliotheksdateien. Prüfen Sie die Vorschau. Wenn SpanDraft dort mit leeren Bibliotheken beginnen würde, brechen Sie ab und prüfen Sie den Pfad.

Lehnt SpanDraft den [neuen Speicherort](../einstellungen.md#bibliotheken) ab, wählen Sie einen vorhandenen, beschreibbaren Ordner außerhalb des bisherigen Bibliotheksordners. Prüfen Sie den freien Speicherplatz. Unterstützt das Laufwerk keine sicheren Dateisperren, verwenden Sie einen lokalen Ordner.

## Eine Bibliotheksdatei fehlt oder ist beschädigt

Wenn SpanDraft einen früheren Stand anbietet, prüfen Sie das Datum und die Anzahl der Einträge im Hinweis. Vorrang hat der letzte bestätigte intakte Stand. **Wiederherstellen** ersetzt die betroffene Bibliothek. Mit **Weitere Versionen …** vergleichen Sie vorab andere Stände.

- **Nur ein unbestätigter Stand ist verfügbar.** Seine Vollständigkeit ist ungewiss. Vergleichen Sie ihn mit Ihrer separaten Sicherung. Wenn Sie **Diesen Stand wiederherstellen** wählen, prüfen Sie danach besonders die letzten Änderungen.
- **Gesicherte Versionen sind nicht lesbar.** Prüfen Sie die Zugriffsrechte für den Unterordner **Backups** und wählen Sie **Erneut versuchen**. Eine unvollständige Liste bedeutet nicht, dass die Sicherungen verloren sind.
- **Es gibt keinen intakten Stand.** Prüfen Sie zuerst, ob Sie eine [separate Sicherung wiederherstellen](../modell/bibliothekswiederherstellung.md#verlauf) können. Fehlt die Datei ganz, kann die Bibliothek ohne Hinweis leer erscheinen. Bei einer beschädigten Datei erscheint **Mit leerer Bibliothek weiterarbeiten …** erst, wenn SpanDraft alle Sicherungen prüfen konnte und keine davon intakt ist. Diese Aktion beginnt eine neue Sammlung. Die beschädigte Datei bleibt im Verlauf erhalten.

## Änderungen lassen sich nicht speichern

| Meldung oder Beobachtung | Nächster Schritt |
| --- | --- |
| Die Datei wurde außerhalb dieses Fensters geändert. | Wählen Sie **Neu laden**. Ihr Entwurf bleibt offen. Vergleichen Sie ihn mit dem neu geladenen Eintrag, bevor Sie speichern. |
| Der Zugriff oder die Sicherung schlägt fehl. | Lassen Sie den Entwurf offen. Prüfen Sie Schreibrechte und freien Platz im Bibliotheksordner und in **Backups**. Warten Sie, bis ein laufender Speichervorgang abgeschlossen ist, und versuchen Sie es erneut. |
| Die Datei ist fremd oder stammt aus einer neueren Version. | Prüfen Sie Bibliothekstyp und Speicherort. Öffnen Sie neuere Dateien mit einer passenden SpanDraft-Version. Der Versionsverlauf lässt sich einsehen, die geschützte Datei aber nicht ersetzen. |
| Die Bibliothek hat sich während des Imports geändert. | SpanDraft hat nichts importiert. Prüfen Sie die [Importvorschau](austausch.md#import) erneut, insbesondere die Ersetzungen. |

## Querschnittsgruppen fehlen

Wählen Sie **Überprüfen …**. SpanDraft zeigt, welche Profile zu den fehlenden Gruppen gehören. Die Reparatur ergänzt diese Gruppen am Ende der Liste und erhält die Zuordnungen. Der vorherige Stand bleibt im Versionsverlauf erhalten.
