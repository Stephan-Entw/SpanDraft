# Berechnung und Stabilität

SpanDraft berechnet das Modell automatisch nach Änderungen, die sich auf die Mechanik auswirken. Solange eine Änderung im Dialog noch nicht übernommen ist, gehören angezeigte Ergebnisse zum bestätigten Modell. Die [Diagramme](diagramme.md), [Reaktionen](reaktionen.md) und [Kennwerte](spannung-sicherheit.md) erscheinen, sobald ein gültiges, stabiles Modell numerisch gelöst werden kann.

## Modellannahmen { #modell }

SpanDraft berechnet gerade Balken in der Ebene nach Euler-Bernoulli. Das Modell ist linear-elastisch, setzt kleine Verformungen voraus und vernachlässigt Schubverformungen. Werkstoff und Querschnitt sind innerhalb jedes Abschnitts konstant. Die Eingabewerkzeuge unterstützen Querlasten und Biegemomente. Längslasten, räumliche Modelle, nichtlineares Verhalten und Knicken liegen außerhalb des Rechenmodells. Welche Aussage der Sicherheitsfaktor erlaubt, steht unter [Spannung und Sicherheit](spannung-sicherheit.md).

<span id="help-status-missing-supports"></span>

## Lagerung und Gelenke prüfen { #stabilitaet }

Der Balken muss in Längs- und Querrichtung sowie gegen freie Drehungen gehalten sein. Das gilt auch ohne Längslast. Ohne Lager fordert SpanDraft an der Stelle der Diagramme dazu auf, eine Lagerung zu ergänzen.

<figure class="spandraft-sketch"><img src="../assets/screenshots/bereich-keine-lager.png" alt="Balken ohne Lager, mit dem Hinweis unter Noch keine Ergebnisse"></figure>

Für einen Balken ohne innere Gelenke reicht eine [Einspannung](../modell/lager/einspannung.md). Auch [Festlager](../modell/lager/festlager.md) und [Loslager](../modell/lager/loslager.md) an verschiedenen Positionen halten ihn, wie beim [Einfeldträger](../beispiele/einfeldtraeger.md). Ein Festlager allein lässt eine Drehung um das Lager zu. Ausschließlich Loslager lassen eine Längsverschiebung zu.

<figure class="spandraft-sketch"><img src="../assets/screenshots/bereich-nicht-gelagert.png" alt="Zwei Loslager lassen eine Längsverschiebung zu, der Ergebnisbereich meldet Modell nicht stabil"></figure>

[Wegfedern](../modell/lager/wegfeder.md) und [Drehfedern](../modell/lager/drehfeder.md) halten in Längsrichtung starr. Für die Stabilität zählt außerdem, welche Bewegung sie elastisch halten. Eine Wegfeder und eine Drehfeder können zusammen an einem Ort Querbewegung und Drehung halten. Ein [Gelenk](../modell/lager/gelenk.md) gibt die relative Drehung der benachbarten Balkenteile frei. Meldet SpanDraft bei vorhandenen Lagern ein instabiles Modell, prüfen Sie daher auch, ob sich einzelne Balkenteile an den Gelenken bewegen können. Ergänzen oder ändern Sie die Lagerung so, dass diese Bewegungsmöglichkeit entfällt.

## Wenn die Berechnung ausbleibt { #meldungen }

| Meldung | Wo Sie ansetzen können |
| --- | --- |
| *Prüfe, ob alle Modellangaben vollständig und gültig sind.* | Prüfen Sie in den Projekteigenschaften Werkstoff, Querschnitt und Biegeachse jedes Abschnitts. Vergleichen Sie die Positionen und Werte der Elemente in der Projektübersicht mit den erwarteten Eingaben. |
| *Für dieses Modell konnte kein numerisch verlässliches Ergebnis ermittelt werden. Prüfe Lagerabstände und Steifigkeiten.* | Die Rechnung kann auch bei mechanisch stabiler Lagerung an der numerischen Auflösung scheitern. Prüfen Sie sehr kleine Lagerabstände, Einheiten und stark unterschiedliche Steifigkeiten. Für eine beabsichtigte starre Lagerung verwenden Sie den passenden Lagertyp. |
| *Die Berechnung konnte nicht abgeschlossen werden. Prüfe das Modell und die Eingabewerte.* | Prüfen Sie besonders extreme Werte und die zugehörigen Eingabeeinheiten. |

Bei Fragen zur Laufzeit zeigt **Hilfe › Diagnose**, wie lange Berechnung und Darstellung bei den letzten Änderungen gedauert haben. Über **In Zwischenablage kopieren** lassen sich die Messwerte für eine Rückmeldung übernehmen.
