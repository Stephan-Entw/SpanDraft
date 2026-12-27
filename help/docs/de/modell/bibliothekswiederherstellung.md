# Bibliotheken sichern, weitergeben und wiederherstellen

Über das Menü **…** in der jeweiligen Bibliothek erreichen Sie Import, Export und Versionsverlauf. Den Speicherort legen Sie in den [Einstellungen](../einstellungen.md#bibliotheken) fest. Die Querschnittsbibliothek und Ihre eigenen Werkstoffe haben getrennte Dateien. Eine Projektdatei enthält nur die im Projekt verwendeten Definitionen.

## Eine unabhängige Kopie sichern

Speichern Sie offene Änderungen. Öffnen Sie den Bibliotheksordner unter **Bearbeiten → Einstellungen… → Bibliotheken** über das Ordnersymbol neben dem Pfad. Kopieren Sie den gesamten Ordner an einen separaten Speicherort. Er enthält beide Bibliotheken und alle früheren Stände.

Im Ordner **Backups** neben der Bibliotheksdatei bewahrt SpanDraft automatisch die letzten zehn gesicherten Stände und zusätzlich je einen Stand pro Tag für die letzten 30 Tage auf. Eine lokale Sicherung schützt nicht vor dem Verlust des Datenträgers.

## Einträge weitergeben { #weitergeben }

**Als Bibliotheksdatei exportieren …** schreibt die ausgewählten Einträge oder ganze Gruppen in eine eigene Datei. Haben Sie in der Bibliothek einen eigenen Eintrag gewählt, ist zuerst nur dieser angehakt, sonst alle. Favoriten und frühere Stände bleiben bei Ihnen.

**Bibliotheksdatei importieren …** ergänzt Ihre Bibliothek um die Einträge einer solchen Datei. Die Vorschau zeigt vorher, was neu ist und was sich mit Ihren Einträgen überschneidet. Ist ein Name mit anderem Inhalt schon vergeben, entscheiden Sie: überspringen, umbenennen oder den vorhandenen Eintrag ersetzen. Ohne Ihre Entscheidung wird nichts überschrieben.

## Den Speicherort ändern { #speicherort }

Unter **Bearbeiten → Einstellungen… → Bibliotheken** steht der Ordner für beide Bibliotheken. Mit **Ändern …** wählen Sie einen anderen. SpanDraft prüft ihn sofort und nennt den Grund, wenn er sich nicht eignet. Der Wechsel erfolgt mit **OK**: SpanDraft kopiert die Bibliotheken mit allen früheren Ständen dorthin. Der bisherige Ordner bleibt unverändert.

Enthält der gewählte Ordner bereits andere Bibliotheken, zeigt SpanDraft beide im Vergleich. Mit **Vorhandene verwenden** arbeiten Sie mit denen aus diesem Ordner weiter. Zusammengeführt oder überschrieben wird nichts. So binden Sie auch einen verschobenen Ordner oder den Ordner einer früheren Installation wieder ein. Kehren Sie zu einem früheren Ordner zurück, bringt SpanDraft den älteren Stand dort auf den aktuellen. Der ältere Stand bleibt im Versionsverlauf.

Einen Ordner auf einem Netzlaufwerk oder in einem Cloudspeicher sollten Sie nur an einem Rechner gleichzeitig verwenden. Für die gemeinsame Nutzung durch mehrere Personen ist er nicht vorgesehen.

## Einen früheren Stand zurückholen

**Die Wiederherstellung ersetzt die gesamte gewählte Bibliothek**, einschließlich der seitdem bearbeiteten Einträge. Die Änderung gilt auch in anderen Fenstern. Bereits zugewiesene Werkstoffe und Profile in Projekten bleiben erhalten.

<ol class="spandraft-steps">
  <li><strong>Änderungen abschließen</strong><br>Offene Entwürfe speichern oder verwerfen. In der betroffenen Bibliothek den <b>Versionsverlauf …</b> öffnen.</li>
  <li><strong>Quelle wählen</strong><br>Den Stand anhand des Zeitpunkts auswählen. Für eine separat gesicherte Bibliotheksdatei dient <b>Andere Datei …</b>.</li>
  <li><strong>Bibliothek ersetzen</strong><br>Vor dem Bestätigen Quelle und Ziel prüfen. Der bisherige intakte Stand bleibt im Verlauf verfügbar.</li>
</ol>

Wenn Sie nur ein Profil benötigen, prüfen Sie zuerst, ob es noch [in einem Projekt](../bibliotheken/querschnitte-verwalten.md#aus-projekt) vorhanden ist. Von dort lässt es sich wieder in die Sammlung übernehmen.

[Datei fehlt oder lässt sich nicht laden](../bibliotheken/probleme.md) · [Ungespeichertes Projekt wiederherstellen](../projekt/wiederherstellung.md)
