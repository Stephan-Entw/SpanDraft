# Berechnung

SpanDraft rechnet nach jeder bestätigten Änderung neu, ohne eigenen Befehl. Sobald der Balken [ausreichend gelagert](../modell/lager/ausreichend-gelagert.md) ist, erscheinen die [Diagramme](diagramme.md), die [Reaktionen](reaktionen.md) und die [Kennwerte](spannung-sicherheit.md). Werte, die noch in einem Dialog bearbeitet werden, zählen erst nach **OK**.

Kann SpanDraft nicht rechnen, steht an der Stelle der Diagramme, warum:

<figure class="spandraft-sketch"><img src="../assets/screenshots/bereich-keine-lager.png" alt="Balken ohne Lager mit der Meldung Noch keine Ergebnisse"></figure>

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| **Noch keine Ergebnisse**<br>*Ergänze eine Lagerung, damit das Modell berechnet werden kann.* | Lager setzen, siehe [Lager setzen und bearbeiten](../modell/lager/lager-setzen.md). |
| **Noch keine Ergebnisse**<br>*Prüfe, ob alle Modellangaben vollständig und gültig sind.* | Werkstoff, Querschnitt und Werte der Elemente prüfen, zum Beispiel in der [Projektübersicht](../oberflaeche/projektuebersicht.md). |
| **Modell nicht stabil**<br>*Prüfe die Lagerung. Das Modell ist nicht ausreichend gehalten.* | Siehe [Ausreichend gelagert](../modell/lager/ausreichend-gelagert.md). |
| **Berechnung nicht möglich**<br>*Für dieses Modell konnte kein numerisch verlässliches Ergebnis ermittelt werden. Prüfe Lagerabstände und Steifigkeiten.* | Meist liegen Lager extrem dicht beieinander oder Federsteifigkeiten unterscheiden sich um viele Größenordnungen. Abstände und Steifigkeiten auf technisch sinnvolle Werte setzen. |
| **Berechnung nicht möglich**<br>*Die Berechnung konnte nicht abgeschlossen werden. Prüfe das Modell und die Eingabewerte.* | Das Modell und die Eingabewerte prüfen, besonders sehr große oder sehr kleine Werte. |
