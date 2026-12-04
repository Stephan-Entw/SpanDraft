# Wiederherstellung

SpanDraft sichert jede bestätigte Änderung eines Projekts laufend in seinem Datenordner, auch die Eingaben auf der Seite **Neues Projekt**. Endet SpanDraft unerwartet, etwa durch einen Absturz oder Stromausfall, lässt sich die Arbeit beim nächsten Start wiederherstellen. Nach dem Speichern oder bewussten Verwerfen wird die Sicherung nicht mehr gebraucht.

Gibt es etwas wiederherzustellen, zeigt die [Startseite](../oberflaeche/startseite.md) einen Hinweis, und das Menü **Datei** enthält **Wiederherstellung…**.

<figure class="spandraft-dialog"><img src="../assets/screenshots/hinweis-wiederherstellung.png" alt="Hinweis auf der Startseite: Ein nicht gespeichertes Element kann wiederhergestellt werden"></figure>

**Ansehen…** öffnet die Seite **Wiederherstellung**:

<figure class="spandraft-window">
  <img src="../assets/screenshots/wiederherstellung.png" alt="Seite Wiederherstellung mit einem nicht gespeicherten Projekt">
</figure>

| Schaltfläche | Wirkung |
| --- | --- |
| **Wiederherstellen** | Öffnet die gesicherte Arbeit in einem Fenster. Sie ist noch nicht gespeichert. |
| **Verwerfen** | Löscht die Sicherung. Die Arbeit ist danach verloren. |
| **Alle wiederherstellen** | Stellt alle Einträge wieder her, jeden in einem eigenen Fenster. |
| **Nicht lesbare verwerfen** | Erscheint, wenn Sicherungen beschädigt sind, und löscht sie. |
| **Zurück** | Kehrt zur Startseite zurück. Die Einträge bleiben erhalten. |

Jeder Eintrag nennt den Projektnamen, die Art und den Zeitpunkt der Sicherung:

| Art | Bedeutung |
| --- | --- |
| *Nicht gespeichertes Projekt* | Änderungen, die noch nicht in der Datei stehen. |
| *Ältere Version derselben Datei* | Die Datei wurde seit der Sicherung gespeichert; die Sicherung ist ein älterer Stand. |
| *Entwurf für ein neues Projekt* | Eingaben auf der Seite Neues Projekt, die noch kein Projekt sind. |
| *Nicht lesbare Wiederherstellungsdatei* | Die Sicherung ist beschädigt und lässt sich nicht wiederherstellen. |

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Diese Arbeit ist nicht durch Wiederherstellungsdaten geschützt. Die Bearbeitung ist gesperrt, bis die Wiederherstellungsdaten erneut gesichert oder das Projekt gespeichert wurde.* | Erscheint als Leiste über dem Projekt. **Wiederherstellung erneut sichern** wählen oder das Projekt speichern. |
| *Die Wiederherstellung konnte nicht aktualisiert werden. Ihr Projekt bleibt in diesem Fenster erhalten.* | Das Projekt speichern. |
| *Der Wiederherstellungsbereich konnte nicht gelesen werden; ungespeicherte Arbeit kann deshalb nicht geprüft werden. Erneut versuchen?* | **Erneut versuchen** wählen. Hilft das nicht, Schreibrechte und Speicherplatz des Benutzerprofils prüfen. |
| *Die Wiederherstellung konnte nicht abgeschlossen werden.* | Den Eintrag erneut wiederherstellen. |
