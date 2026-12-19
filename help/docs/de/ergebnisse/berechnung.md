# Wann liegen Ergebnisse vor?

SpanDraft berechnet das Modell automatisch nach Änderungen, die sich auf die Mechanik auswirken. Solange eine Änderung im Dialog noch nicht übernommen ist, gehören angezeigte Ergebnisse zum bestätigten Modell. Die [Diagramme](diagramme.md), [Reaktionen](reaktionen.md) und [Kennwerte](kennwerte.md) erscheinen, sobald ein gültiges, stabiles Modell numerisch gelöst werden kann.

## Modellannahmen { #modell }

SpanDraft berechnet gerade Balken mit Biegung in zwei Richtungen nach Euler-Bernoulli. Das Modell ist linear-elastisch, setzt kleine Verformungen voraus und vernachlässigt Schubverformungen. Werkstoff und Querschnitt sind innerhalb jedes Abschnitts konstant. Die Eingabewerkzeuge unterstützen Querlasten und Biegemomente. Längslasten, räumliche Modelle, nichtlineares Verhalten und Knicken liegen außerhalb des Rechenmodells. Welche Aussage der Sicherheitsfaktor erlaubt, steht unter [Spannung und Sicherheit](spannung-sicherheit.md).

<span id="help-status-missing-supports"></span>

## Noch keine Lager? { #stabilitaet }

Für einen durchgehenden Balken genügt beispielsweise eine [Einspannung](../modell/lager/einspannung.md) am linken Ende. Für zwei Auflager zeigt der [Einfeldträger](../beispiele/einfeldtraeger.md) eine passende Kombination. Sind schon Lager vorhanden, hilft die [Prüfung auf freie Bewegungen](stabilitaet.md).

## Wenn die Berechnung ausbleibt { #meldungen }

| Meldung | Wo Sie ansetzen können |
| --- | --- |
| *Prüfe, ob alle Modellangaben vollständig und gültig sind.* | Prüfen Sie im [Balkenentwurf](../modell/balken-abschnitte.md) Werkstoff, Querschnitt und Einbaulage jedes Abschnitts. Vergleichen Sie die Positionen und Werte der Elemente unter **Modell** mit den erwarteten Eingaben. |
| *Für dieses Modell konnte kein numerisch verlässliches Ergebnis ermittelt werden. Prüfe Lagerabstände und Steifigkeiten.* | Die Rechnung kann auch bei mechanisch stabiler Lagerung an der numerischen Auflösung scheitern. Prüfen Sie sehr kleine Lagerabstände, Einheiten und stark unterschiedliche Steifigkeiten. Für eine beabsichtigte starre Lagerung verwenden Sie den passenden Lagertyp. |
| *Die Berechnung konnte nicht abgeschlossen werden. Prüfe das Modell und die Eingabewerte.* | Prüfen Sie besonders extreme Werte und die zugehörigen Eingabeeinheiten. |

Bei Fragen zur Laufzeit zeigt **Hilfe › Diagnose**, wie lange Berechnung und Darstellung bei den letzten Änderungen gedauert haben. Über **In Zwischenablage kopieren** lassen sich die Messwerte für eine Rückmeldung übernehmen.

[Rechenmodell und Annahmen in der technischen Dokumentation](https://spandraft.com/de/technik/rechenmodell-und-annahmen/)
