# Bibliotheken sichern und wiederherstellen

Fehlt ein einzelner Eintrag, prüfen Sie zuerst, ob Sie den [Querschnitt](../bibliotheken/querschnitte-verwalten.md#aus-projekt) oder [Werkstoff](../bibliotheken/werkstoffe-verwalten.md#projekt) aus einem Projekt zurückholen können. Projekte behalten ihre eigenen Kopien.

## Beide Bibliotheken sichern { #speicherort }

Die Querschnittsbibliothek und Ihre eigenen Werkstoffe liegen in getrennten Dateien im selben Ordner. Eine Projektdatei enthält nur die im Projekt verwendeten Definitionen.

1. Speichern Sie offene Änderungen an beiden Bibliotheken. Achten Sie darauf, dass während der Sicherung niemand weitere Änderungen speichert.
2. Öffnen Sie **Bearbeiten → Einstellungen… → Bibliotheken**. Klicken Sie neben **Speicherort** auf das Ordnersymbol.
3. Kopieren Sie den gesamten Ordner einschließlich **Backups** auf einen anderen Datenträger. Geben Sie der Kopie einen eindeutigen Namen mit Datum.

SpanDraft bewahrt für jede Bibliothek die letzten zehn gesicherten Stände und zusätzlich je einen Stand pro Tag für die letzten 30 Tage auf. Diese Kopien liegen auf demselben Laufwerk wie die Bibliotheken. Fällt das Laufwerk aus, brauchen Sie die separate Sicherung.

## Einzelne Einträge zurückholen { #weitergeben }

Öffnen Sie in der betroffenen Bibliothek **… → Bibliotheksdatei importieren …** und wählen Sie die passende Datei aus Ihrer Sicherung. Wählen Sie in der Vorschau für die fehlenden Einträge **Hinzufügen** und für alle übrigen **Überspringen**. So bleiben auch die Änderungen erhalten, die Sie seit der Sicherung vorgenommen haben.

[Einträge exportieren und Konflikte beim Import lösen](../bibliotheken/austausch.md)

## Eine Bibliothek zurücksetzen { #verlauf }

**Die Wiederherstellung ersetzt die gesamte ausgewählte Bibliothek in allen Fenstern.** Die andere Bibliothek und die in Projekten gespeicherten Definitionen bleiben unverändert.

<figure class="spandraft-dialog"><img src="../assets/screenshots/versionsverlauf.png" alt="Versionsverlauf der Querschnittsbibliothek mit vier Ständen. Der zweite ist ausgewählt."></figure>

Im Beispiel enthält der ausgewählte Stand von 09:15 Uhr neun Querschnitte, der aktuelle nur noch acht. **Zeitpunkt** und **Vorgang** zeigen, wann und wie der Stand entstanden ist. Unter **Inhalt** sehen Sie die Anzahl der Einträge. **Status** kennzeichnet den aktuellen Stand und weist auf mögliche Probleme hin.

<ol class="spandraft-steps">
  <li><strong>Versionsverlauf öffnen</strong><br>Speichern oder verwerfen Sie offene Entwürfe. Wählen Sie in der betroffenen Bibliothek <b>… → Versionsverlauf …</b>.</li>
  <li><strong>Stand auswählen</strong><br>Vergleichen Sie Zeitpunkt, Vorgang, Anzahl der Einträge und Status. Für eine separate Sicherung wählen Sie <b>Andere Datei …</b> und öffnen die Datei der passenden Bibliothek.</li>
  <li><strong>Wiederherstellung bestätigen</strong><br>Prüfen Sie vor dem Bestätigen, welche Bibliothek Sie durch welchen Stand ersetzen. Kontrollieren Sie danach die zuletzt bearbeiteten Einträge. Den vorherigen intakten Stand finden Sie weiterhin im Versionsverlauf.</li>
</ol>

## Beide Bibliotheken auf einen anderen Rechner übertragen

Kopieren Sie den gesicherten Ordner auf den neuen Rechner. Wählen Sie diese Kopie in den [Einstellungen als Bibliotheksordner](../einstellungen.md#bibliotheken). Prüfen Sie vor dem Bestätigen, welche Dateien SpanDraft verwenden oder aktualisieren wird. Bewahren Sie die ursprüngliche Sicherung getrennt auf.

[Bibliothek fehlt oder ist gesperrt](../bibliotheken/probleme.md) · [Ungespeichertes Projekt wiederherstellen](../projekt/wiederherstellung.md)
