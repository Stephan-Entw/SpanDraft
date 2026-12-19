# Balkenabschnitte bearbeiten

Ein Abschnitt beschreibt einen Bereich mit konstantem Querschnitt, Werkstoff und gleicher Einbaulage. Bei einem Absatz in einer Welle beginnt am Durchmesserwechsel ein neuer Abschnitt.

## Länge oder Profil ändern { #abschnitt }

Im Bereich **Modell** öffnet der gewünschte Abschnitt seine Eingaben neben der Liste. Über **Datei → Balkenabschnitte …** lässt sich auch der gesamte Balken bearbeiten.

<figure class="spandraft-detail" style="--screenshot-width: 36rem"><img src="../assets/screenshots/abschnitte.png" alt="Abschnitt 1 mit 100 mm Länge und Kreisprofil Ø 30 mm im 400 mm langen Balken"></figure>

Die Länge gilt ab dem Beginn des Abschnitts. Eine Verlängerung verschiebt alle folgenden Abschnitte nach rechts. Ob Lager und Lasten mitwandern, hängt von ihrem [Positionsbezug](positionen.md) ab.

[Querschnitt](querschnitt.md), [Einbaulage](einbaulage.md) und [Werkstoff](werkstoff.md) gelten jeweils für den ausgewählten Abschnitt. **Übernehmen** prüft den gesamten Entwurf, auch wenn Sie zwischendurch den Abschnitt gewechselt haben. **Abbrechen** verwirft die offenen Änderungen.

## Einen Absatz einfügen

Mit **+** am Balkenmodell kommt rechts ein Abschnitt hinzu. Für einen Abschnitt mitten im Balken bietet das Menü **…** am Nachbarabschnitt das Einfügen davor oder danach an. **Duplizieren** kopiert Länge, Profil, Einbaulage und Werkstoff. Lager und Lasten werden dabei nicht verdoppelt.

Soll die Gesamtlänge gleich bleiben, kürzen Sie den bisherigen Abschnitt um die Länge des neuen. Prüfen Sie vor dem Entfernen, ob etwa ein Lager [an das Abschnittsende gebunden](positionen.md#balkenlaenge) ist.

Direkt im Bereich **Modell** ausgeführte Änderungen wie Duplizieren oder Entfernen lassen sich über [Rückgängig](skizze.md#rueckgaengig) zurücknehmen.

[Ergebnisse der Abschnitte vergleichen](../ergebnisse/kennwerte.md)
