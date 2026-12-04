# Wiederherstellung

SpanDraft sichert ungespeicherte Projektänderungen und bestätigte Eingaben eines neuen Projektentwurfs im eigenen Datenordner. Die Sicherung dient dazu, nach einem Absturz, Stromausfall oder anderen unerwarteten Ende weiterzuarbeiten. Beim Speichern oder bewussten Verwerfen wird der betreffende Sicherungsstand nicht mehr benötigt.

Wenn ein Eintrag vorliegt, finden Sie ihn über **Ansehen…** auf der Startseite oder über **Datei › Wiederherstellung…**.

<figure class="spandraft-dialog"><img src="../assets/screenshots/hinweis-wiederherstellung.png" alt="Hinweis auf der Startseite auf wiederherstellbare Arbeit"></figure>

## Welchen Stand öffnet SpanDraft?

Die Wiederherstellungsliste nennt Projekt, Art und Zeitpunkt der Sicherung.

<figure class="spandraft-window text-width"><img src="../assets/screenshots/wiederherstellung.png" alt="Wiederherstellungsliste mit einem nicht gespeicherten Projekt"></figure>

- Ein **nicht gespeichertes Projekt** öffnet sich mit dem gesicherten Stand und bleibt ungespeichert, bis Sie **Speichern** wählen. Hat SpanDraft den ursprünglichen Pfad für diesen Stand reserviert, bleibt die Verbindung zur Projektdatei erhalten.
- Eine **ältere Version derselben Datei** ist eine ältere der vorhandenen Wiederherstellungssicherungen zu diesem Pfad. Sie öffnet sich ohne zugeordnete Projektdatei. Beim Speichern wählen Sie ein Ziel.
- Ein **Entwurf für ein neues Projekt** öffnet **Neues Projekt** mit den gesicherten Eingaben. Er wird erst mit **Projekt erstellen** zu einem Projekt.
- Eine **nicht lesbare Wiederherstellungsdatei** lässt sich nicht öffnen. **Nicht lesbare verwerfen** entfernt diese Sicherungen.

**Alle wiederherstellen** öffnet die gesicherten Arbeitsstände in eigenen Fenstern. **Verwerfen** entfernt die betreffende Sicherung endgültig. Wenn Sie später entscheiden wollen, lassen Sie den Eintrag stehen.

## Wenn die Wiederherstellung nicht verfügbar ist { #meldungen }

| Situation | Abhilfe |
| --- | --- |
| Ein Hinweis im Projekt meldet, dass die Arbeit nicht geschützt ist und die Bearbeitung gesperrt wurde. | Wählen Sie **Wiederherstellung erneut sichern** oder speichern Sie das Projekt. |
| SpanDraft konnte die Wiederherstellung nicht aktualisieren und meldet, dass das Projekt im Fenster erhalten bleibt. | Speichern Sie das Projekt aus diesem Fenster. |
| Der Wiederherstellungsbereich lässt sich nicht lesen. | Wählen Sie **Erneut versuchen**. Prüfen Sie bei erneutem Fehlschlag Zugriff und freien Speicherplatz im Benutzerprofil. |
| Die Wiederherstellung eines Eintrags konnte nicht abgeschlossen werden. | Versuchen Sie es erneut. Bei einem Fehler vor dem Öffnen bleibt die Sicherung in der Liste. |

**Bibliotheken wiederherstellen**

<ul>
    <li>SpanDraft bewahrt jeden gespeicherten Stand Ihrer Bibliotheken im Ordner <b>Backups</b> neben der Bibliotheksdatei auf: die letzten 10 Stände und je einen pro Tag der letzten 30 Tage.</li>
    <li>Ist eine Bibliothek beschädigt oder fehlt ihre Datei, bietet ein Hinweis unter dem Seitenkopf den letzten intakten Stand zur Wiederherstellung an. Nur wenn es keinen intakten Stand gibt, können Sie mit einer leeren Bibliothek weiterarbeiten; die beschädigte Datei bleibt erhalten.</li>
    <li>Fehlen in der Querschnittsbibliothek Gruppen, auf die Querschnitte verweisen, zeigt <b>Überprüfen …</b> vor der Reparatur genau, welche Gruppen wiederhergestellt werden.</li>
    <li>Das Menü <b>…</b> im Seitenkopf bietet jederzeit <b>Neu laden</b>, <b>Versionsverlauf …</b> und <b>Bibliotheksordner öffnen</b>. Im Versionsverlauf können Sie einen früheren Stand oder eine andere Datei wiederherstellen; der bisherige Stand bleibt dabei erhalten.</li>
    <li>Bibliotheken aus einer neueren SpanDraft-Version und Dateien in einem fremden Format werden nie überschrieben.</li>
</ul>
