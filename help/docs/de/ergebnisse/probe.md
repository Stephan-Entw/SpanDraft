# Probe { #probe }

<span id="help-tool-result-probe"></span>

1. Liegen [Ergebnisse](berechnung.md#meldungen) vor, wählen Sie in der Werkzeugleiste <img src="../assets/screenshots/probe-werkzeug.png" class="spandraft-tool-symbol" alt="Fadenkreuz"> **Probe**.
2. Fahren Sie in der Skizze über den Balken. Die Probe rastet an Balkenenden, Abschnittsgrenzen und Modellelementen ein. Dazwischen folgt sie einem Raster, dessen Schrittweite von Balkenlänge und Längeneinheit abhängt.
3. Klicken Sie auf den Balken, um die Probe zu **fixieren**. Klicken Sie erneut auf den Balken, um die Fixierung zu **lösen**.

Zum **Beenden** drücken Sie <kbd>Esc</kbd> oder klicken erneut auf **Probe**. Auch der Wechsel zu einem anderen Werkzeug oder zur Berichtsvorschau beendet die Probe.

## Werte an der Messstelle

*x* ist der Abstand vom linken Balkenende. An dieser Stelle lesen Sie die Durchbiegung *w*, den Drehwinkel *ψ*, die Querkraft *V* und das Biegemoment *M* ab. Die [Ergebnisebene](diagramme.md#ergebnisebene) legt die Richtung fest.

**Vertikal** zeigt *wz*, *ψz*, *Vz* und *My*, **Seitlich** zeigt *wy*, *ψy*, *Vy* und *Mz*. **Kombiniert** zeigt die Beträge der resultierenden Durchbiegung, Querkraft und des Biegemoments. Der Drehwinkel entfällt.

## Warum stehen an einer Stelle zwei Werte?

Fixieren Sie die Probe im [Einfeldträger](../beispiele/einfeldtraeger.md) direkt an der Punktkraft F1. Das Zeichen **hinter** der Größe bezeichnet die Seite des Schnitts. Das Vorzeichen **vor** der Zahl gehört zum Wert.

<figure class="spandraft-window"><img src="../assets/screenshots/probe.png" alt="Fixierte Probe bei x = 1 000 mm unter F1 = −1 000 N. Vz− zeigt 500 N, Vz+ zeigt −500 N."></figure>

Unmittelbar **links** der Kraft beträgt die Querkraft *Vz−* = 500 N, unmittelbar **rechts** *Vz+* = −500 N. Der Sprung um −1 000 N entspricht der Punktkraft. Das Biegemoment bleibt beidseits bei 500 N·m.

An einem Einzelmoment kann das Biegemoment springen, an einem Gelenk der Drehwinkel. Die Probe trennt die Seiten für jede Größe einzeln.

**Nur ein Wert trotz Sprung?** Stimmen die gerundeten Werte überein, zeigt die Probe nur eine Zeile. Das gilt auch für gleiche Beträge in **Kombiniert**. Im Beispiel ergeben beide Seiten 500 N. Am Balkenende gibt es nur den Wert auf der Innenseite.

## Was bleibt beim Wechsel erhalten?

- **Ergebnisebene, Einheiten oder Zahlendarstellung ändern** – Position und Fixierung bleiben erhalten. Die Werte passen sich der neuen Anzeige an.
- **Modelländerung bestätigen** – Wenn Sie etwa eine Last, ein Lager oder die Einbaulage ändern, verschwindet die Markierung. Aktivieren Sie die Probe nach der Neuberechnung erneut.
