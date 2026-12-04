# Ausreichend gelagert

<span id="help-status-missing-supports"></span>

SpanDraft rechnet, sobald Lager und Gelenke den Balken so halten, dass er sich nicht als Ganzes bewegen kann: weder längs noch quer noch durch Drehen. Fehlt das, erscheint an der Stelle der Diagramme eine Meldung.

<figure class="spandraft-sketch"><img src="../../assets/screenshots/bereich-nicht-gelagert.png" alt="Balken auf zwei Loslagern mit der Meldung Modell nicht stabil"></figure>

Typische Lagerungen:

- **Eine Einspannung** hält den Balken allein.
- **Ein Festlager und ein Loslager** an verschiedenen Positionen halten ihn, wie beim Einfeldträger.
- **Ein Festlager allein** lässt die Drehung um das Lager frei.
- **Nur Loslager** lassen den Balken längs frei. SpanDraft rechnet dann nicht, auch ohne Längslast.

Federn zählen mit: Wegfeder und Drehfeder halten den Balken längs starr und quer beziehungsweise in der Drehung elastisch. Jedes [Gelenk](gelenk.md) gibt eine Drehung frei, die ein weiteres Lager halten muss.

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| **Noch keine Ergebnisse**<br>*Ergänze eine Lagerung, damit das Modell berechnet werden kann.* | Der Balken hat noch kein Lager. Lager setzen, siehe [Lager setzen und bearbeiten](lager-setzen.md). |
| **Modell nicht stabil**<br>*Prüfe die Lagerung. Das Modell ist nicht ausreichend gehalten.* | Ein Lager ergänzen oder den Lagertyp ändern, bis eine der Lagerungen oben erreicht ist. |
| **Modell nicht stabil**<br>*Prüfe die Lagerung und die Gelenke. Das Modell ist nicht ausreichend gehalten.* | Wie oben; zusätzlich prüfen, ob ein Gelenk den Balken beweglich macht. |
