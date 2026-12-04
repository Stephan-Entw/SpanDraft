# Einführung

SpanDraft berechnet einen geraden Balken in der Ebene. Der Balken besteht aus einem oder mehreren Abschnitten mit eigenem Werkstoff und Querschnitt. Er wird von Lagern, Federn und Gelenken gehalten und mit Punktkräften, Momenten, Streckenlasten und seinem Eigengewicht belastet. SpanDraft zeigt Durchbiegung, Querkraft und Biegemoment entlang des Balkens, die Lagerreaktionen, die maximale Biegespannung und einen Sicherheitsfaktor. Ein Bericht fasst alles zusammen.

## Arbeitsablauf

1. [Neues Projekt](../projekt/neues-projekt.md) anlegen: Länge, Querschnitt und Werkstoff jedes Abschnitts.
2. [Lager und Gelenke](../modell/lager/lager-setzen.md) in der Skizze setzen.
3. [Lasten](../modell/lasten/punktkraft.md) setzen.
4. [Ergebnisse](../ergebnisse/berechnung.md) ablesen. SpanDraft rechnet nach jeder bestätigten Änderung neu.
5. Den [Bericht](../bericht.md) als PDF speichern oder drucken.

Die [Beispiele](../beispiele/einfeldtraeger.md) zeigen fertige Projekte, die sich direkt in SpanDraft öffnen lassen.

## Was SpanDraft rechnet { #modell }

SpanDraft rechnet nach der Balkentheorie von Euler-Bernoulli, linear-elastisch und für kleine Verformungen. Werkstoff und Querschnitt sind innerhalb jedes Abschnitts konstant. Schubverformungen werden vernachlässigt. Spannung und Sicherheitsfaktor sind elastische Abschätzungen der Biegung.

Nicht enthalten sind Längslasten, räumliche Tragwerke, nichtlineares Verhalten, Knicken, Ermüdung und Nachweise nach Normen. Die mitgelieferten Werkstoffwerte sind Referenzwerte; für ein konkretes Bauteil gelten die Angaben aus Norm, Datenblatt oder Werkstoffzeugnis.

Theorie, Rechenverfahren und Verifikation beschreibt die technische Dokumentation auf [spandraft.com](https://spandraft.com).
