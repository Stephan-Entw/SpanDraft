# Einbaulage

Mit der **Einbaulage** legen Sie fest, wie ein Querschnitt im Balken ausgerichtet ist. Davon hängt ab, wie steif der Abschnitt in vertikaler und in seitlicher Richtung wirkt und ob sich die beiden Biegerichtungen gegenseitig beeinflussen. Ein Rechteck können Sie beispielsweise hochkant oder flach einbauen; ein Winkelprofil lässt sich an seinen Hauptachsen ausrichten. Die Einbaulage gehört zum einzelnen Abschnitt und verändert nicht die gespeicherte Querschnittsgeometrie.

## Einbaulage ändern { #einbaulage-aendern }

<span id="help-installation-angle"></span>

Die Einbaulage lässt sich beim Anlegen eines Projekts und später für jeden Abschnitt ändern:

1. Öffnen Sie die Abschnittskarte unter **Neues Projekt** oder bearbeiten Sie einen vorhandenen Abschnitt über den Stift im Bereich **Modell** beziehungsweise **Datei › Balkenabschnitte …**.
2. Wählen Sie in der Zeile **Einbaulage** eine angebotene Voreinstellung oder **Anderer Winkel …**.
3. Bei **Anderer Winkel …** öffnet sich der **Einbauwinkel** mit Zahlenfeld und Schieberegler von −180° bis 180°. Ohne manuelle Querschnitte können Sie jeden Winkel in diesem Bereich verwenden. Der Regler rastet beim Ziehen in der Nähe von 15°-Schritten ein; das ist eine Eingabehilfe. Einen Zwischenwert können Sie im Zahlenfeld genau eingeben.
4. Bestätigen Sie den Entwurf mit **Erstellen** oder **Übernehmen**. **Abbrechen** verwirft die Änderungen am Entwurf.

Die Änderung gehört zum Entwurf und wird erst mit dem Bestätigen in den Projektstand übernommen. **Duplizieren** übernimmt die Einbaulage in den neuen Abschnitt. Beim Wechsel zu einem anderen Abschnitt behält jede Karte ihre eigene Einbaulage.

### Winkel, Bezugsachsen und Vorschau { #winkelvorschau }

Der Einbauwinkel wird um die Balkenachse *x* gemessen. Die Bezugsachsen sind global: *x* verläuft längs des Balkens, *z* nach oben und *y* seitlich. Ein positiver Winkel dreht von +*y* nach +*z* um +*x*. Blicken Sie vom positiven *x*-Ende her auf die Querschnittsfläche, sodass +*y* nach rechts und +*z* nach oben zeigen, erscheint diese Drehung gegen den Uhrzeigersinn. Bei 0° behält der Querschnitt seine gespeicherte Ausrichtung.

Die Vorschau auf der Abschnittskarte und im geöffneten **Einbauwinkel** dreht die Querschnittsform entsprechend. Die eingezeichneten Achsen *y* und *z* bleiben die festen Bezugsachsen; gedreht wird der Querschnitt, nicht das Koordinatensystem.

Die folgende Aufnahme zeigt die Abschnittsbearbeitung des Kragarms mit der Zeile **Einbaulage** neben den Voreinstellungen und **Anderer Winkel …**.

<figure class="spandraft-dialog"><img src="../assets/screenshots/einbaulage-auswahl.png" alt="Abschnittsbearbeitung des Kragarms mit der Zeile Einbaulage, einer Voreinstellung und Anderer Winkel"></figure>

Nach einem Klick auf **Anderer Winkel …** stehen Zahlenfeld und Regler für den Einbauwinkel zur Verfügung.

<figure class="spandraft-dialog"><img src="../assets/screenshots/einbaulage-winkel.png" alt="Geöffneter Einbauwinkel mit Zahlenfeld und Schieberegler"></figure>

## Voreinstellungen, Hauptachsen und Rundprofile { #voreinstellungen }

Welche Voreinstellungen angeboten werden, richtet sich nach der Form des Querschnitts. Bei einem Rechteck mit ungleichen Seiten sind das 0° und 90°. Ein Quadrat bietet zusätzlich 45° an. Weitere Formen bieten die zu ihrer Symmetrie passenden Vierteldrehungen.

Bei einem **Winkelprofil** sind die gespeicherten Achsen *y* und *z* nicht seine Hauptachsen. Dann kann schon in der ungedrehten Lage ein Biegemoment in beiden Richtungen auftreten. Die Voreinstellungen **U** und **V** richten das Profil jeweils an einer seiner Hauptachsen aus: Eine Hauptachse fällt in die vertikale Biegerichtung, die andere in die seitliche. Die Biegung ist in diesen Lagen entkoppelt, und Sie müssen den Hauptachsenwinkel nicht selbst berechnen. Die Ausrichtungen entlang *U* oder *V* ergeben unterschiedliche vertikale Steifigkeiten.

Rundmaterial und Rundrohr haben keine Winkelwahl. Bei kreisförmigen Querschnitten ist jede Drehung gleichwertig; die Einbaulage wird deshalb nicht angeboten.

## Wann die Biegung gekoppelt ist { #kopplung }

**Eine Drehung allein führt nicht zwangsläufig zu gekoppelter Biegung.** Ob ein Abschnitt gekoppelt ist, hängt von seiner Querschnittsform und der tatsächlichen Lage ab. Bei einem gekoppelten Querschnitt hängt die Krümmung in einer Biegerichtung auch vom Biegemoment in der anderen Richtung ab.

- Ein Rechteck 40 × 80 mm ist bei **0° und 90° entkoppelt**. Die Biegung verläuft dann jeweils nur in einer Richtung. Die beiden Lagen sind aber unterschiedlich steif: Bei 0° wirkt die größere Querschnittshöhe vertikal, bei 90° die kleinere.
- Bei **45°** ist dieses Rechteck gekoppelt. Die beiden Biegerichtungen beeinflussen sich.
- Hat ein Querschnitt zwei gleich große Hauptsteifigkeiten, bleibt die Biegung auch in schrägen Lagen entkoppelt. Das Quadrat bietet deshalb bei 45° weiterhin eine entkoppelte Ausrichtung an.

Die Kopplung ist zunächst eine Eigenschaft des Querschnitts. Ob und wie stark der **gesamte Balken** seitlich ausweicht oder sich in der seitlichen Biegeebene dreht, ergibt sich erst aus Lasten, Lagerung und weiteren Abschnitten. Im [Kragarmexperiment mit 0°, 45° und 90°](../beispiele/kragarm.md#einbaulage-experiment) erzeugt die vertikale Last bei 45° sowohl eine vertikale als auch eine seitliche Durchbiegung. Die ausführliche Mechanik erläutert die Website unter [Rechenmodell und Annahmen](https://spandraft.com/de/technik/rechenmodell-und-annahmen/).

## Manuelle Querschnitte und Kompatibilität { #manuell }

Ein [benutzerdefinierter Querschnitt](querschnitt.md#benutzerdefiniert) verwendet manuelle Werte für Fläche, Trägheits- und Widerstandsmomente. SpanDraft behandelt diese Werte als entkoppelt: Die gewählte Achse trägt die vertikale Biegung, und die seitliche Durchbiegung bleibt null. Ein manuelles Segment lässt sich deshalb nicht mit einem geometrischen Abschnitt verbinden, dessen Einbaulage die Biegung koppelt.

### Zulässige Einbaulagen neben manuellen Segmenten { #manuelle-einbaulagen }

Liegt ein manuelles Segment im Balken, sind bei einem geometrischen Abschnitt mit unterschiedlichen Hauptsteifigkeiten nur noch **entkoppelte Einbaulagen** zulässig. Das sind die Lagen, in denen eine Hauptachse des Querschnitts in Richtung der globalen *y*- oder *z*-Achse zeigt:

- Bei einem **Rechteck** mit den Hauptachsen in der ungedrehten Lage bleiben 0°, 90°, 180° und −90° zulässig. Ausgeschlossen sind Zwischenwinkel wie 45°.
- Bei einem **Winkelprofil** sind die zu seinen Hauptachsen *U* und *V* gehörenden Ausrichtungen sowie die um 90° gedrehten Lagen zulässig. Eine Lage nahe 0° kann dagegen gekoppelt und damit gesperrt sein.
- Unterscheiden sich die beiden Hauptsteifigkeiten nicht – wie beim Quadrat – oder nur innerhalb der numerischen Rundungstoleranz, ist der Querschnitt in jeder Lage entkoppelt. Dann bleibt die freie Winkeleingabe auch neben manuellen Segmenten verfügbar.

Die Abschnittskarte weist auf die Einschränkung hin: **Aufgrund eines manuell definierten Querschnitts sind nur entkoppelte Einbaulagen verfügbar.** Nicht zulässige Voreinstellungen sind deaktiviert. Regler und Zahlenfeld führen ausschließlich zu den angebotenen entkoppelten Lagen; Zwischenwerte werden nicht übernommen.

### Querschnitt wechseln { #querschnitt-wechseln }

Beim Wechsel des Querschnitts kann die bisherige Einbaulage mit dem neuen Querschnitt oder mit manuellen Segmenten unvereinbar sein. SpanDraft passt dann nur die Lage des bearbeiteten Abschnitts an; die übrigen Abschnitte werden nicht gedreht. Eine bereits geöffnete Form behält ihre genaue Lage, solange sie zulässig ist. Eine andere Form beginnt mit ihrer üblichen Ausgangsausrichtung; neben manuellen Segmenten wird stattdessen eine zulässige entkoppelte Lage gewählt.

Wie Sie die Anpassung erkennen:

- **Direkt auf der Abschnittskarte** wird ein aus der Bibliothek gewählter Querschnitt zusammen mit der übernommenen Einbaulage im Entwurf angezeigt. Mit **Erstellen** oder **Übernehmen** wird der gesamte Entwurf bestätigt; **Abbrechen** verwirft ihn.
- **Im Querschnittseditor** erscheint vor der Bestätigung der Hinweis **Die Einbaulage wird beim Übernehmen angepasst. Sie können sie anschließend auf der Abschnittskarte ändern.**, wenn Sie die geöffnete Form weiterbearbeiten und sich ihre erforderliche Einbaulage durch die Änderung ändert. Wechseln Sie zu einer anderen Form, beginnt diese ohne diesen Hinweis mit ihrer Ausgangsausrichtung – neben manuellen Segmenten mit einer zulässigen entkoppelten Lage. Die neue Lage wird erst mit **Am Balken verwenden** beziehungsweise **Für Abschnitt … verwenden** wirksam und ist danach auf der Abschnittskarte sichtbar. **Abbrechen** übernimmt sie nicht. Anschließend können Sie den Winkel auf der Abschnittskarte ändern.

Findet SpanDraft keine zulässige Lage, blockiert es die Auswahl und nennt den Grund. Wählen Sie dann einen anderen Querschnitt oder entfernen Sie das manuelle Segment.

Querschnittspresets in der Bibliothek speichern nur die ungedrehte Geometrie und keine Einbaulage. Die Einbaulage wird beim Projekt gespeichert und dort je Abschnitt geführt.

## Ergebnisse und Bericht { #ergebnisse }

Die Einbaulage wird bei jeder Berechnung berücksichtigt und kann Durchbiegung, Schnittgrößen, Lagerreaktionen, Biegespannung und Sicherheitsfaktor verändern. Sie ist keine reine Darstellungsoption.

- **Diagramme und Probe:** Zunächst erscheint die vertikale *x*-*z*-Ebene. Die seitliche oder kombinierte [Ergebnisebene](../ergebnisse/diagramme.md#ergebnisebene) wird angeboten, wenn mindestens ein lateraler Verlauf nicht nachweislich null ist.
- **Spannung und Sicherheit:** Beurteilt werden die [angezeigten Spannungs- und Sicherheitswerte](../ergebnisse/spannung-sicherheit.md#kennwerte) jedes Abschnitts unter Berücksichtigung seiner tatsächlichen Einbaulage. Eine höhere Steifigkeit führt nicht zwangsläufig zu einer niedrigeren Spannung.
- **Bericht:** Er zeigt stets die drei vertikalen Diagramme. Bei geometrischen Abschnitten erscheinen die installierten Werte *I*<sub>y</sub>, *I*<sub>z</sub> und *I*<sub>yz</sub>; bei allen anderen Formen als Kreis oder Rundrohr werden zusätzlich der Einbauwinkel und die Ausrichtung dargestellt.
