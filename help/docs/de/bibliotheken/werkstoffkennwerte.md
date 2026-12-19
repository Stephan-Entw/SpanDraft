# Werkstoffkennwerte

Für die Durchbiegung ist der Elastizitätsmodul entscheidend, für den [Sicherheitsfaktor](../ergebnisse/spannung-sicherheit.md) die Festigkeit. Ein höherfester Stahl mit gleichem *E* verringert bei gleicher Last und Geometrie die elastische Durchbiegung nicht.

| Feld | Bedeutung |
| --- | --- |
| **Kategorie** | Ordnet den Werkstoff einer Kategorie zu. Auf die Berechnung hat sie keinen Einfluss. |
| **Werkstoffnummer**, **Andere Normen** | Zur Identifikation. Mehrere Bezeichnungen in **Andere Normen** mit Semikolon trennen, zum Beispiel *AISI 304; UNS S30400*. |
| **Elastizitätsmodul *E*** | Muss positiv sein. Bei Eingabe in GPa entsprechen 210 000 MPa dem Wert **210**. |
| **Festigkeitskennwert** | Art und Wert in MPa aus dem Datenblatt übernehmen. Je nach Werkstoff gilt die **Streckgrenze** *R*<sub>e</sub> oder die **0,2-%-Dehngrenze** *R*<sub>p0,2</sub>. |
| **Dichte *ρ*** | Wahlweise. Nötig für das [Eigengewicht](../modell/lasten/eigengewicht.md). |
| **Poissonzahl *ν*** | Wahlweise, strikt zwischen −1 und 0,5. Sie geht nicht in die Berechnung ein. |

## Welcher Festigkeitswert passt?

Bei einer ausgeprägten Streckgrenze verwenden Sie *R*<sub>e</sub>. Gibt das Datenblatt stattdessen die Spannung bei 0,2 % bleibender Dehnung an, wählen Sie *R*<sub>p0,2</sub>. Die Zugfestigkeit *R*<sub>m</sub> ist dafür kein Ersatz. Prüfen Sie vor der Übernahme, für welchen Lieferzustand und Dickenbereich der Wert gilt.

## Kennwerttyp festlegen { #kennwerttyp }

In Dateien älterer Versionen kann bei einem eigenen Werkstoff die Art des Festigkeitskennwerts fehlen; er zeigt dann *Typ nicht festgelegt*. Vor dem Speichern und vor dem Bericht muss sie im [Werkstoffeditor des Abschnitts](../modell/werkstoff.md#eigene) auf *R*<sub>e</sub> oder *R*<sub>p0,2</sub> festgelegt werden.
