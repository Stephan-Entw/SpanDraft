# Zahlendarstellung und Rundung

Unter **Bearbeiten → Einstellungen…** bestimmen Sie, wie genau SpanDraft Zahlen in der Oberfläche und im Bericht anzeigt. Die Berechnung verwendet weiterhin die gespeicherten Werte.

## Genauigkeit und Rundung wählen { #zahlendarstellung }

<figure class="spandraft-dialog"><img src="assets/screenshots/einstellungen.png" alt="Zahlendarstellung mit Rundungsregler, Zehnerpotenzen und Vorschau"></figure>

<span id="rundung"></span>

Der Regler bestimmt die Anzahl der signifikanten Stellen von 1 (grob) bis 5 (fein). Voreingestellt sind 3 Stellen. SpanDraft rechnet einen Wert zunächst in die gewählte Anzeigeeinheit um und rundet ihn anschließend.

In der Dezimaldarstellung wird nie gröber als auf eine ganze Anzeigeeinheit gerundet. Dadurch bleiben auch bei großen Zahlen alle Stellen vor dem Dezimaltrennzeichen erhalten. Nicht benötigte Nachkommastellen entfallen. Die folgenden Beispiele zeigen berechnete Werte:

| Ursprünglicher Wert | Stufe 2 | Stufe 3 | Stufe 5 |
|---|---:|---:|---:|
| 12,375 mm | 12 mm | 12,4 mm | 12,375 mm |
| 0,123456 mm | 0,12 mm | 0,123 mm | 0,12346 mm |
| 1 234,5 N | 1 235 N | 1 235 N | 1 234,5 N |

Der [Sicherheitsfaktor](ergebnisse/spannung-sicherheit.md#sicherheitsfaktor) wird grundsätzlich abgerundet, damit die Anzeige keinen höheren Sicherheitsfaktor als den berechneten vermittelt. Beispielsweise wird 0,9995 bei Rundungsstufe 3 als 0,999 angezeigt. Bei einer Biegespannung von null wird der Sicherheitsfaktor als ∞ dargestellt.

## Kennzeichnung gerundeter Eingabewerte

Eingegebene oder aus Bibliotheken übernommene Werte erhalten ein ≈, wenn der angezeigte Wert vom tatsächlichen Wert abweicht. Berechnete Ergebnisse werden ebenfalls gerundet, erhalten aber kein ≈. Bei einer Eingabe von 12,375 mm erscheint auf Stufe 3 also ≈ 12,4 mm. Im aktiven Eingabefeld steht wieder 12,375 mm.

Beispiele bei Rundungsstufe 3:

| Tatsächlicher Eingabewert | Anzeige |
|---|---|
| 800 mm | 800 mm |
| 800,000004 mm | ≈ 800 mm |
| 100 mm in Zoll | ≈ 3,94 in |
| 25,4 mm in Zoll | 1 in |

Bei Beschriftungen ersetzt das ≈ gegebenenfalls das Gleichheitszeichen.

## Zehnerpotenzen

Die aktivierte Option stellt sehr kleine und große Zahlen in technischer Schreibweise dar. Die Entscheidung erfolgt anhand des auf die eingestellte Stellenzahl gerundeten Betrags: bei Beträgen kleiner als 0,001 und ab 1 000 000. Die Exponenten sind Vielfache von 3.

Beispiele bei Rundungsstufe 3:

- 1 234 567 N → 1,23 · 10⁶ N
- 0,00042 mm → 420 · 10⁻⁶ mm

Bei deaktivierter Option werden die Zahlen in Dezimaldarstellung angezeigt.

[Einheiten und Dezimaltrennzeichen ändern](einstellungen.md)

[Gerundete Null im Diagramm](ergebnisse/diagramme.md#extrema) · [Warum die Probe zwei Werte zusammenfasst](ergebnisse/probe.md#sprung)
