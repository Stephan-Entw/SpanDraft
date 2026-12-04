# Projekteigenschaften

Die Schaltfläche **Projekteigenschaften** rechts in der [Werkzeugleiste](../oberflaeche/werkzeugleiste.md) öffnet dieselbe Seite wie [Neues Projekt](neues-projekt.md), gefüllt mit den Angaben des Projekts. Hier werden Projektangaben, Abschnitte, Querschnitte und Werkstoffe geändert.

<figure class="spandraft-dialog"><img src="../assets/screenshots/kopf-projekteigenschaften.png" alt="Kopfzeile der Projekteigenschaften mit Abbrechen und Übernehmen"></figure>

**Übernehmen** übernimmt alle Änderungen auf einmal und rechnet neu. Die Änderung lässt sich wie jede andere mit **Rückgängig** zurücknehmen. **Abbrechen** verwirft sie.

Die Felder beschreiben [Neues Projekt](neues-projekt.md#projektangaben) und [Balken und Abschnitte](../modell/balken-abschnitte.md).

## Meldungen

| Meldung | Abhilfe |
| --- | --- |
| *Die Änderung ist nicht möglich, weil sonst diese Elemente ungültig würden: …* | Ein Lager, eine Last oder ein Gelenk läge danach außerhalb seines Abschnitts oder des Balkens. Die genannten Elemente zuerst verschieben. |
| *Die Länge muss größer als die letzte Abschnittsgrenze sein.* | Eine größere Länge eingeben. |
| *Eigengewicht kann nicht berücksichtigt werden. Für den Werkstoff von Abschnitt n ist keine Dichte angegeben.* | Für den Abschnitt einen Werkstoff mit Dichte wählen oder das Eigengewicht abschalten, siehe [Eigengewicht](../modell/lasten/eigengewicht.md). |
