# Bibliotheken exportieren und importieren

Sie möchten einer Kollegin drei Profile schicken oder eigene Werkstoffe auf einen zweiten Rechner übernehmen? Exportieren Sie die gewünschten Einträge als Bibliotheksdatei (`.json`). Auf dem anderen Rechner wählen Sie beim Import aus, welche Einträge Sie übernehmen.

Für Querschnitte und eigene Werkstoffe brauchen Sie je eine Datei. Die Datei enthält weder Ihre Favoritenmarkierungen noch den Versionsverlauf. Für eine [vollständige Sicherung](../modell/bibliothekswiederherstellung.md) kopieren Sie den Bibliotheksordner.

<figure class="spandraft-dialog"><img src="../assets/screenshots/bibliotheksmenue.png" alt="Geöffnetes Menü der Querschnittsbibliothek mit Import, Export, Neu laden und Versionsverlauf"></figure>

Das Menü **…** finden Sie oben rechts neben **Schließen**. In der Querschnittsbibliothek können Sie hier auch [mehrere Zeichnungen importieren](cad-import.md#importieren).

## Einträge exportieren

<ol class="spandraft-steps">
  <li><strong>Bibliothek öffnen</strong><br>Wählen Sie in der Querschnitts- oder Werkstoffbibliothek <b>… → Als Bibliotheksdatei exportieren …</b>. Haben Sie einen eigenen Eintrag ausgewählt, ist zunächst nur dieser angehakt. Andernfalls sind alle eigenen Einträge ausgewählt.</li>
  <li><strong>Auswahl prüfen</strong><br>Setzen Sie Häkchen bei einzelnen Einträgen oder ganzen Gruppen. Prüfen Sie die angezeigte Anzahl. Die mitgelieferten Werkstoffe gehören nicht zum Export.</li>
  <li><strong>Datei speichern</strong><br>Wählen Sie <b>Exportieren …</b> und geben Sie der Datei einen eigenen Namen, etwa <b>Hallenprofile.json</b>. SpanDraft schützt die aktiven Bibliotheksdateien und ihre Sicherungen vor dem Überschreiben.</li>
</ol>

**Nur Suchtreffer exportieren:** Heben Sie vor der Suche die Auswahl aller Einträge auf. Suchen Sie dann nach den gewünschten Profilen oder Werkstoffen und wählen Sie **Alle Treffer auswählen**. Die Suche blendet andere Einträge nur aus. Bereits gesetzte Häkchen bleiben auch bei ausgeblendeten Einträgen erhalten.

## Einträge importieren { #import }

Wählen Sie in der passenden Bibliothek **… → Bibliotheksdatei importieren …** und öffnen Sie die JSON-Datei. In der Vorschau sehen Sie für jeden Eintrag, wie er sich von Ihrer Bibliothek unterscheidet. Bis Sie **Importieren** wählen, bleibt Ihre Bibliothek unverändert.

| Anzeige | Was Sie tun können |
| --- | --- |
| **Neu** | SpanDraft schlägt **Hinzufügen** vor. Wählen Sie **Überspringen**, wenn Sie den Eintrag nicht benötigen. |
| **Bereits vorhanden** | Name und Inhalt stimmen überein. SpanDraft überspringt den Eintrag. |
| **Name vorhanden, Inhalt anders** | **Umbenennen** erhält beide Varianten. **Vorhandenen ersetzen** übernimmt die neue Definition unter dem bisherigen Namen. **Überspringen** behält nur Ihre bisherige Definition. |
| **Gleicher Inhalt wie …** | Prüfen Sie, ob Sie denselben Inhalt unter einem zweiten Namen benötigen. |
| **Name kommt im Import mehrfach vor** | Geben Sie der weiteren Variante einen freien Namen oder überspringen Sie sie. |
| **Ungültig, kann nicht importiert werden** | Diesen Eintrag können Sie nur überspringen. Die übrigen Einträge lassen sich weiterhin übernehmen. |

**Beispiel:** Die Wanddicke des Profils „Rahmen“ beträgt in Ihrer Bibliothek 3 mm und in der Datei 4 mm. Wählen Sie **Umbenennen** und geben Sie unter **Neuer Name** etwa „Rahmen 4 mm“ ein. So können Sie später beide Profile auswählen.

Bei mehreren Konflikten können Sie über **Alle Konflikte** eine gemeinsame Aktion wählen. Prüfen Sie danach die einzelnen Zeilen. Enthält die Datei eigene Querschnittsgruppen, entscheiden Sie mit **Gruppen übernehmen**, ob die Profile dort einsortiert werden.

Prüfen Sie, wie viele Einträge ersetzt werden, und wählen Sie für jede offene Zeile eine Aktion. Wählen Sie dann **Importieren**. Bereits in Projekten verwendete Querschnitte und Werkstoffe behalten ihre bisherigen Werte.

## Import oder Export ist ausgegraut

Schließen Sie vor dem Import die Bearbeitung des aktuellen Eintrags ab. Für den Import muss SpanDraft die Bibliothek speichern können. Für den Export muss die Bibliothek lesbar sein und mindestens einen eigenen Eintrag enthalten.

[Mehrere DXF- oder DWG-Zeichnungen importieren](cad-import.md#importieren) · [Bibliothek fehlt oder ist gesperrt](probleme.md)
