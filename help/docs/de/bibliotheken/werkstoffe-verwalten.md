# Eigene Werkstoffe verwalten

Für eine andere Wärmebehandlung oder Materialdicke lohnt sich eine eigene Variante. Sie steht anschließend in allen Projekten zur Auswahl. Für einen einzelnen Lastfall genügt oft die [Anpassung am Abschnitt](../modell/werkstoff.md#eigene).

## Mit einer Vorlage beginnen

Bei einem Werkstoff mit Schloss legt **Kopie erstellen…** eine eigene Variante an. Einen eigenen Eintrag können Sie mit **Duplizieren** als Ausgangspunkt verwenden. Geben Sie der Variante eine eindeutige Bezeichnung, etwa mit Lieferzustand, und prüfen Sie die übernommenen Kennwerte vor dem Speichern.

## Einen Werkstoff neu anlegen

**Neuer Werkstoff** öffnet den leeren Editor. Neben der Bezeichnung brauchen Sie den Elastizitätsmodul und einen Festigkeitskennwert samt Art. Für die Berechnung mit Eigengewicht ist auch die Dichte erforderlich.

<figure class="spandraft-detail" style="--screenshot-width: 18rem"><img src="../assets/screenshots/werkstoffeditor.png" alt="Werkstoffeditor mit getrennten Eingaben für Art und Wert der Festigkeit"></figure>

Unter **Hinweis** lässt sich festhalten, für welche Dicken oder Lieferzustände die [Kennwerte](werkstoffkennwerte.md) gelten. **Speichern** fügt den Eintrag zu **Meine Werkstoffe** hinzu.

## Aus einem Projekt übernehmen { #projekt }

Unter **Im Projekt** kopiert **In Bibliothek speichern…** den Werkstoff in Ihre Sammlung. Die Aktion erscheint nur, wenn der Werkstoff in dieser Form weder im mitgelieferten Bestand noch unter den eigenen Werkstoffen vorkommt.

**Gleicher Name, andere Kennwerte?** Mit einer neuen Bezeichnung behalten Sie beide Varianten. Wenn Sie das Ersetzen bestätigen, ändern Sie den vorhandenen Bibliothekseintrag. Bereits geöffnete und gespeicherte Projekte behalten ihre eigenen Werte.

## Eigene Einträge ändern oder löschen

Unter **Meine Werkstoffe** öffnet **Bearbeiten…** den gespeicherten Eintrag. **Löschen** entfernt ihn nach Bestätigung. Beide Aktionen lassen die Werkstoffe in bestehenden Projekten unverändert.

[Früheren Bibliotheksstand wiederherstellen](../modell/bibliothekswiederherstellung.md)

[Werkstoffe exportieren und importieren](austausch.md)
