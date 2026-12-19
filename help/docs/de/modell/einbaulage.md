# Einbaulage

Die Einbaulage dreht einen geometrischen Querschnitt um die Balkenachse *x*. Sie gehört zum einzelnen Abschnitt und ändert nicht die gespeicherte Querschnittsgeometrie. Der Einbauwinkel wird in Grad angegeben: positiv von +*y* nach +*z* um +*x*. Die Skizze zeigt weiterhin den Balken in der globalen *x*-*z*-Ebene.

Ob eine Drehung die Biegung beeinflusst und ob sie die vertikale und die seitliche Richtung koppelt, hängt vom Querschnitt und seiner Lage ab. Der Stift am Abschnitt oder **Datei › Balkenabschnitte …** öffnet die Bearbeitung; die Einbaulage steht dort auf der Abschnittskarte.

## Einbaulage ändern { #einbaulage-aendern }

<span id="help-installation-angle"></span>

Die Einbaulage lässt sich beim Anlegen eines Projekts und später für jeden Abschnitt ändern:

1. Öffnen Sie die Abschnittskarte unter **Neues Projekt** oder bearbeiten Sie einen vorhandenen Abschnitt über den Stift im Bereich **Modell** bzw. **Datei › Balkenabschnitte …**.
2. Wählen Sie in der Zeile **Einbaulage** eine angebotene Voreinstellung oder **Anderer Winkel …**.
3. Bei **Anderer Winkel …** öffnet sich der **Einbauwinkel** mit Zahlenfeld und Schieberegler von −180° bis 180°. Im freien Betrieb rastet der Regler in der Nähe von 15°-Schritten ein. Einen Zwischenwert können Sie direkt eintippen.
4. Bestätigen Sie den gesamten Entwurf mit **Erstellen** oder **Übernehmen**. Mit **Abbrechen** bleiben die Änderungen ungespeichert.

Die Änderung gehört zum Entwurf und wird erst mit dem Bestätigen wirksam. **Duplizieren** übernimmt die Einbaulage in den neuen Abschnitt. Beim Wechsel zu einem anderen Abschnitt bleibt jede Karte bei ihrer eigenen Einbaulage.

Die folgende Aufnahme zeigt die Abschnittsbearbeitung des Kragarms mit der Zeile **Einbaulage** neben den Voreinstellungen und **Anderer Winkel …**.

<figure class="spandraft-dialog"><img src="../assets/screenshots/einbaulage-auswahl.png" alt="Abschnittsbearbeitung eines Kragarms mit der Zeile Einbaulage, einer Voreinstellung und Anderer Winkel"></figure>

Nach einem Klick auf **Anderer Winkel …** stehen Zahlenfeld und Regler für den Einbauwinkel zur Verfügung.

<figure class="spandraft-dialog"><img src="../assets/screenshots/einbaulage-winkel.png" alt="Geöffnete Einbaulage mit Zahlenfeld für den Einbauwinkel und Schieberegler"></figure>

## Voreinstellungen und Rundprofile { #voreinstellungen }

Welche Voreinstellungen angeboten werden, richtet sich nach der Form des Querschnitts. Bei einem Rechteck mit ungleichen Seiten sind das 0° und 90°. Ein Quadrat bietet zusätzlich 45° an. Bei Winkelprofilen stehen auch die Hauptachsenausrichtungen *U* und *V* zur Auswahl. Weitere Formen bieten die zu ihrer Symmetrie passenden Voreinstellungen.

Rundmaterial und Rundrohr haben keine Winkelwahl. Bei Kreisen ist jede Drehung gleichwertig; die Einbaulage wird folglich nicht angeboten.

## Wann die Biegung gekoppelt ist { #kopplung }

**Eine Drehung allein führt nicht zwangsläufig zu gekoppelter Biegung.** Entscheidend ist die tatsächliche Querschnittslage:

- Ein Rechteck 40 × 80 mm ist bei **0° und 90° entkoppelt**. Die Biegung verläuft dann jeweils in einer Richtung. Die beiden Lagen sind aber unterschiedlich steif: Bei 0° wirkt die größere Querschnittshöhe in der vertikalen Ebene, bei 90° die kleinere.
- Bei **45°** ist dieses Rechteck gekoppelt. Eine vertikale Last ruft dann auch eine seitliche Verschiebung und Verdrehung hervor.
- Bei Querschnitten mit gleichen Hauptsteifigkeiten kann die Biegung auch in einer schrägen Lage entkoppelt bleiben.

Die Einbaulage bestimmt den installierten Querschnittstensor, also die Steifigkeit in beiden Biegerichtungen und deren Kopplung. Deshalb können sich mit demselben Balken und denselben Lasten Durchbiegung, Schnittgrößen, Lagerreaktionen, Biegespannung und Sicherheitsfaktor ändern. Der Zusammenhang ist am [Kragarmexperiment mit 0°, 45° und 90°](../beispiele/kragarm.md#einbaulage-experiment) nachvollziehbar. Die ausführliche Mechanik steht auf der Website unter [Rechenmodell und Annahmen](https://spandraft.com/de/technik/rechenmodell-und-annahmen/).

## Manuelle Querschnitte und Kompatibilität { #manuell }

Ein [benutzerdefinierter Querschnitt](querschnitt.md#benutzerdefiniert) verwendet manuelle Werte für Fläche, Trägheits- und Widerstandsmomente. SpanDraft behandelt diese Werte als entkoppelt: Die gewählte Achse trägt die vertikale Biegung, und die seitliche Durchbiegung bleibt null. Ein manuelles Segment lässt sich daher nicht mit einem geometrischen Segment verbinden, dessen Einbaulage die Biegung koppelt.

Sobald ein manuelles Segment im Balken liegt, sind bei geometrischen Abschnitten mit unterschiedlichen Hauptsteifigkeiten nur noch **entkoppelte Einbaulagen** zulässig. Das betrifft auch Voreinstellungen wie 0° und 90°. Die Abschnittskarte weist darauf hin; Regler und Eingabe führen dann nur zu zulässigen Lagen, Zwischenwerte werden nicht angeboten. Bei Formen mit praktisch gleichen Hauptsteifigkeiten bleibt die freie Drehung möglich.

Querschnittspresets in der Bibliothek speichern die ungedrehte Geometrie und keine Einbaulage. Übernehmen Sie einen anderen Querschnitt, kann SpanDraft die Einbaulage des Abschnitts anpassen, damit der Balken zulässig bleibt. Die App weist vor dem Übernehmen darauf hin; anschließend lässt sich die Lage auf der Abschnittskarte ändern.

## Ergebnisse und Bericht { #ergebnisse }

Die Einbaulage wird bei jeder Berechnung berücksichtigt:

- Die Diagramme und die **Probe** zeigen zunächst die vertikale *x*-*z*-Ebene. Entstehen laterale Anteile, kann die [Ergebnisebene](../ergebnisse/diagramme.md#ergebnisebene) auf **Seitlich (x-y)** oder **Kombiniert** umgeschaltet werden.
- Die [Kennwerte für Spannung und Sicherheit](../ergebnisse/spannung-sicherheit.md#sicherheitsfaktor) werden für jeden Abschnitt aus seiner tatsächlichen Einbaulage gebildet. Größere Steifigkeit bedeutet nicht automatisch eine günstigere Spannung; maßgeblich ist die Spannung an der Außenkontur des installierten Querschnitts.
- Der Bericht zeigt weiterhin die drei vertikalen Diagramme. Für geometrische Abschnitte nennt er den Einbauwinkel sowie die installierten Werte *I*<sub>y</sub>, *I*<sub>z</sub> und *I*<sub>yz</sub>.
