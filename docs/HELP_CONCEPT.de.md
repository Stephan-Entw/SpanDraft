# SpanDraft-Hilfe – Konzept und Vorgaben

Fassung 3 · Stand: 01.12.2026 · Bezug: DEV-86
Ersetzt die Informationsarchitektur der Fassung 2 (Git: `c5b5558`).
Umsetzung: `help/docs/de`, Bilder aus `tools/SpanDraft.HelpAssets` (Abschnitt 6.5)

Dieses Dokument ist für jede Seite der Benutzerhilfe maßgeblich. Es beschreibt zuerst, was die Hilfe erreichen soll, und dann, wie das gelingt. Die Ziele haben Vorrang vor den Einzelregeln.

Wer auf eine Lage stößt, die hier nicht beschrieben ist, entscheidet nach den Zielen in Abschnitt 1. Bleibt die Entscheidung unsicher, wird sie vor der Umsetzung mit Stephan geklärt, mit Antwortmöglichkeiten. Bestätigte Entscheidungen werden hier als Grundsatz ergänzt, nicht als Einzelfall.

## 1 Ziele

Eine gute Seite erreicht vier Dinge:

1. **Der Leser findet schnell, was er braucht.**
   - Leser ist ein Ingenieur, der Mechanik kann, SpanDraft aber nicht kennt.
   - Er sucht, was ein Element tut, was ein Feld bedeutet und was er bei einer Meldung tun muss.
   - Was er als Ingenieur ohnehin weiß, steht nicht auf der Seite.
2. **Die Hilfe stimmt mit dem Programm überein.**
   - Was die Hilfe zeigt und sagt, findet der Leser genau so im Programm wieder: Begriffe, Felder, Meldungen und Bilder.
   - Eine Abweichung kostet Vertrauen, auch wenn sie klein ist.
3. **Alle Seiten wirken wie aus einem Guss.**
   - Gleicher Aufbau, gleiche Sprache, gleich gestaltete Bilder.
   - Wer eine Seite kennt, findet sich auf jeder anderen sofort zurecht.
4. **Die Hilfe bleibt mit wenig Aufwand aktuell.**
   - Jeder Inhalt hängt an einem konkreten Element des Programms.
   - Ändert sich das Programm, ist klar, welche Stelle betroffen ist.
   - Bilder lassen sich neu erzeugen, statt sie von Hand nachzubessern.

## 2 Leitgedanken

- **Das Programm gibt die Struktur vor.** Die Hilfe ist ein klassisches Handbuch, wie es Statik- und CAD-Programme haben. Was hineingehört, legen die Fenster, Dialoge und Felder des Programms fest, nicht eine eigene Ordnung. Fehlt ein Feld in der Hilfe, fällt das beim Vergleich mit der Oberfläche sofort auf.
- **Das Programm ist die Quelle der Wahrheit.**
  - Begriffe, Feldnamen und Meldungen werden wörtlich übernommen.
  - Jede Aussage über das Verhalten ist im Code belegt.
  - Was sich nicht belegen lässt, steht nicht in der Hilfe.
- **Zeigen statt beschreiben.** Ein echtes Bild aus dem Programm ersetzt viele Sätze. Es wird nie nachgezeichnet oder im Bild beschriftet, sonst sieht der Leser im Programm etwas anderes. Beschriftungen stehen außerhalb des Bildes (Abschnitt 6.4).
- **Jede Information an einer Stelle.**
  - Gemeinsame Dialoge werden einmal beschrieben, die anderen Seiten verweisen darauf.
  - Theorie steht in der technischen Dokumentation auf spandraft.com und wird verlinkt, nicht wiederholt.
- **Weniger ist mehr.** Jeder Satz muss dem Leser helfen. Füllsätze, Lehrbuchwissen und Wiederholungen verlängern die Seite und verbergen das Wichtige.

## 3 Gliederung

1. Einführung und Installation
2. Programmoberfläche: Programmfenster, Startseite, Menüs, Werkzeugleiste, Skizze, Projektübersicht
3. Projekt anlegen und verwalten: Neues Projekt, Öffnen und Speichern, Projekteigenschaften, Wiederherstellung
4. Modelleingabe
   - Balken und Abschnitte
   - Werkstoff
   - Querschnitt
   - Lager und Gelenke: Lager setzen und bearbeiten, Einspannung, Festlager, Loslager, Wegfeder, Drehfeder, Gelenk, Ausreichend gelagert
   - Lasten: Punktkraft, Moment, Streckenlast, Eigengewicht
5. Berechnung und Ergebnisse: Berechnung, Diagramme und Probe, Reaktionen, Spannung und Sicherheit
6. Bericht
7. Einstellungen
8. Beispiele: Einfeldträger, Kragarm, Abgesetzte Welle
9. Meldungen

- **Neue Funktionen** bekommen ihre Seite dort, wo sie im Programm liegen.
- **Seitentitel** sind die Begriffe der Oberfläche („Punktkraft“, nicht „Einzelkraft“).
- **Nur was es gibt:** Eine Seite beschreibt einen Bereich, den das Programm hat. Ein Beispiel: SpanDraft hat keine Statusleiste, seine Statusmeldungen stehen an der Stelle der Diagramme; sie gehören deshalb zur Seite *Berechnung*.
- **Meldungen:** Jede Meldung wird auf der Seite ihres Dialogs oder Bereichs erklärt. Die Seite *Meldungen* verzeichnet alle und verweist dorthin. Nur Meldungen ohne eigene Seite, etwa zur Bezeichnung, stehen dort selbst.

## 4 Aufbau einer Seite

Jede Seite folgt derselben Reihenfolge. Was für ein Thema nicht zutrifft, entfällt.

1. **Einstieg:** ein kurzer Absatz, was das Element ist und tut, und wie man es setzt oder öffnet.
2. **Darstellung:** wie das Element im Programm erscheint (Abschnitt 6).
3. **Dialog oder Fenster:** das echte Bild, darunter eine Tabelle *Feld | Bedeutung*.
4. **Hinweise:** was beim Benutzen schiefgehen kann.
5. **Meldungen:** Tabelle *Meldung | Abhilfe*.

**Referenzseiten**, abgenommen: *Lager setzen und bearbeiten*, *Loslager*, *Eigengewicht*. Sie zeigen Sprache, Umfang und Aufbau. Im Zweifel gilt, was sie vormachen. Für Seiten mit einem Programmfenster gilt dazu Abschnitt 6.4.

## 5 Text

**Prüffragen für jeden Satz**
- Braucht der Leser das an dieser Stelle?
- Weiß ein Ingenieur das ohnehin?
- Zeigt das Programm das schon selbst, etwa in der Skizze?
- Steht es schon auf dieser Seite, zum Beispiel in der Feldtabelle?
- Ist der Satz klar und vollständig, ohne Telegrammstil?

**Schreibweise**, wie in den Referenzseiten:

| Was | Wie | Beispiel |
|---|---|---|
| Feld, Schaltfläche, Werkzeug | fett | **Position *x***, **OK**, **Punktkraft** |
| Formelzeichen | kursiv | *k*, *F*, *R*<sub>y</sub> |
| Meldung des Programms | kursiv, wörtlich | *Steifigkeit größer als null eingeben.* |
| Abhilfe | ganzer Satz im Infinitiv | „Einen positiven Wert für *k* eingeben.“ |

- **Feldtabelle:** Sie erklärt, was ein Feld bewirkt. Was sich von selbst versteht, wie **OK** oder **Abbrechen**, wird nicht erklärt.
- **Hinweis:** für Wissenswertes, sachlich und positiv formuliert. Ein Beispiel ist das Vorzeichen der Punktkraft: Dass die Skizze die Richtung sofort zeigt, ist ein Vorteil und kein Risiko.
- **Warnung:** nur für Fehler, die *ohne Meldung* zu falschen Ergebnissen führen. Ein Beispiel ist das ausgeblendete Eigengewicht, das weiter wirkt.
- Ein Kasten hat einen Titel und wenige Sätze. Er wiederholt nicht, was schon auf der Seite steht.

## 6 Bilder

### 6.1 Grundsätze für jedes Bild

Diese Grundsätze gelten für jede Art von Bild, auch für solche, die erst in späteren Kapiteln vorkommen: Programmfenster, Editoren, Diagramme, Bericht.

- **Echt:** Das Bild zeigt genau das, was das Programm darstellt. Nichts wird nachgezeichnet, ergänzt, im Bild beschriftet oder retuschiert.
- **Auf das Thema reduziert:** Das Bild zeigt nur, worum es auf der Seite geht. Das gilt für das Modell und für den Ausschnitt. Alles andere lenkt ab.
- **In sich abgeschlossen:** Das Bild ist für sich verständlich. Bei einer Skizze heißt das zum Beispiel, dass die ganze Achse mit Anfang, Position und Ende zu sehen ist.
- **Ausgewogen:** Der Inhalt füllt das Bild gleichmäßig. Elemente stehen möglichst mittig oder gleichmäßig verteilt. Am Rand stehen sie nur, wenn sie technisch dorthin gehören, wie die Einspannung.
- **Bewusst gewählte Werte:** glatte, plausible Zahlen in der voreingestellten Einheit. Die Werte sind so gewählt, dass das Programm keine Sonderdarstellung zeigt, etwa den Hinweis *Schematische Darstellung* oder ein *≈* vor einer Zahl. Zeigt eine Seite genau diese Darstellung, ist sie das Thema des Bildes.
- **Unabhängig von der Plattform:** Was je nach Betriebssystem anders aussieht, etwa Tastenkürzel in Menüs, steht als Text in einer Tabelle, nicht im Bild. Die Hilfe beschreibt das Programm unter Windows.
- **Einheitlich:** Bilder derselben Art haben gleichen Maßstab, gleiche Breite und gleiche Ränder. Dasselbe Element sieht auf jeder Seite gleich aus.
- **Reproduzierbar:** Jedes Bild wird aus einem gespeicherten Beispielprojekt erzeugt. Ändert sich die Oberfläche, werden alle Bilder neu erzeugt, ohne Nacharbeit von Hand.
- **Keine Platzhalter:** Eine Seite wird erst mit ihren Bildern veröffentlicht.
- **Jedes Bild hat seinen Text.** Vor jedem Bild steht ein Satz, der sagt, was es zeigt. Zwei Bilder stehen nie direkt untereinander, sonst wirken sie wie eines.

### 6.2 Skizze

- Die Skizze zeigt das ganze Beispielprojekt, so wie es der Editor darstellt.
- Grundlage ist ein eigenes kleines Projekt: ein Balken mit L = 300 mm aus einem Abschnitt, darauf nur das Element der Seite. Ein Beispiel ist die Punktkraft F1 = −1 000 N bei 150.
- Bezeichnungen vergibt das Programm wie in einem neuen Projekt.
- Zugeschnitten wird symmetrisch um den Balken. Alle Skizzen sind gleich breit, damit der Balken auf jeder Seite an derselben Stelle steht.

### 6.3 Dialog

- Der Dialog wird so geöffnet, wie es ein Klick auf ein vorhandenes Element im Programm tut. Fokus und Markierung bleiben wie im Programm.
- Er wird auf seinen Rahmen zugeschnitten.
- Er zeigt alle Felder, die die Feldtabelle beschreibt. Erscheint ein Feld nur in einer bestimmten Lage, wird der Dialog in dieser Lage aufgenommen. Ein Beispiel ist *Am Abschnittsende halten*, das nur am Balkenende erscheint.

### 6.4 Programmfenster

Ein Programmfenster wird gezeigt, wenn eine Seite die Bereiche eines Fensters erklärt, etwa die Startseite, *Neues Projekt*, die Werkstoffauswahl oder den Bericht.

- **Das Bild bleibt echt.** Beschriftungen stehen außerhalb des Bildes, darüber und darunter, und führen mit einer Bezugslinie zu ihrem Bereich. Jede Beschriftung nennt den Bereich mit seinem Namen im Programm und in wenigen Worten seinen Zweck. Sie ist ein Link auf die Stelle, die den Bereich erklärt.
- **Bezugslinien kreuzen nichts.** Eine Linie läuft durch keinen Text, kein Bedienelement und keine andere Beschriftung, und ihr Punkt verdeckt nichts. Er sitzt deshalb oft auf der Kante eines Bereichs statt in seiner Mitte, bei einem Symbol auf dessen Kante. Benachbarte Beschriftungen wechseln zwischen zwei Zeilen, damit sie sich nicht überdecken; Beschriftungen am Rand und vor einer Nachbarlinie stehen bündig zur Seite hin.
- **Wenige Beschriftungen:** nur die Bereiche, die die Seite erklärt, in der Regel vier bis sechs.
- **Gleiche Breite:** Alle Programmfenster haben die Breite des Programmfensters beim ersten Start, 1 300 Punkte. Die Höhe reicht bis unter den Inhalt, damit kein leerer Rest das Bild füllt. Angezeigt werden sie in Programmgröße, verkleinert auf die Breite des Textes.
- **Inhalt aus den Beispielen:** Fenster zeigen die mitgelieferten Beispiele aus Kapitel 8, damit die Werte auf allen Seiten zusammenpassen.
- **Schmale Bildschirme:** Dort stehen die Beschriftungen als Liste unter dem Bild.

### 6.5 Erzeugung

- Gerendert wird die echte Programmoberfläche ohne Fenster auf dem Bildschirm (Avalonia Headless mit Skia), im hellen Design und in der Sprache der Seite. Das Werkzeug ist `tools/SpanDraft.HelpAssets` (`--screenshots`); jedes Bild ist dort eine Szene. Eine Szene öffnet ein Projekt und bedient das Programm wie ein Benutzer, zum Beispiel per Klick auf ein Element.
- Alle Bilder werden zweifach gerendert und so groß wie im Programm angezeigt; große Programmfenster werden auf die Textbreite verkleinert.
- Die Bildgröße auf der Seite und die Punkte der Bezugslinien setzt der Hilfe-Build aus dem Bild und den Steuerelementen des Programms. Ändert sich die Oberfläche, wandern sie mit.
- Dateinamen und Alternativtexte nennen Seite und Element, zum Beispiel `skizze-punktkraft.png` mit dem Text „Punktkraft F1 in der Skizze“.

## 7 Zukunft und Pflege

- **Englische Fassung:** gleicher Aufbau, gleiche Beispielprojekte. Texte und Bilder werden aus der englischen Oberfläche übernommen. Weil die Bilder erzeugt werden, kostet die zweite Sprache keine zweite Aufnahme von Hand. Sie folgt, wenn die deutsche Fassung abgenommen ist; bis dahin führt der Sprachumschalter zur passenden Seite der bisherigen englischen Hilfe.
- **F1:** Jeder Dialog und jedes Feld hat einen eigenen Abschnitt. Diese Abschnitte sind die Sprungziele, ohne eigene Struktur für die Kontexthilfe.
- **Programmänderungen:** Eine Änderung an Feldern, Meldungen oder Darstellung zieht die betroffene Seite und ihre Bilder nach. Der Bezug ist eindeutig, weil jede Seite an einem Element hängt.
- **Website:** Die Hilfe entsteht so, dass sie ohne Umbau auf die Website übernommen werden kann.

## 8 Arbeitsweise

**Vorgehen pro Seite**
1. Funktion im Code nachlesen.
2. Seite schreiben.
3. Aussagen gegen den Code prüfen.
4. Bilder erzeugen.
5. Gerenderte Seite ansehen.
6. Erst dann vorlegen.

- **Reihenfolge:** ein Kapitel pro Durchgang, in der Reihenfolge der Gliederung. Nach jedem Kapitel anhalten.
- **Rückmeldungen** betreffen die genannte Stelle. Ob sie auch für andere Seiten gilt, wird nachgefragt. Was als allgemeine Vorgabe bestätigt wird, kommt in dieses Dokument.

**Vor dem Vorlegen** wird jede Seite gegen die Ziele aus Abschnitt 1 geprüft:
- Stimmen Bild, Feldtabelle und Meldungen mit dem Programm überein, in beiden Richtungen?
- Fügt sich die Seite in Aufbau, Sprache und Bildern zu den anderen?
- Hat jeder Satz einen Nutzen für den Leser?

## 9 Offene Punkte

- **Englische Fassung** nach Abnahme der deutschen, siehe Abschnitt 7.
- **Plattform beim Erzeugen:** Die Bilder zeigen das Programm so, wie es auf dem erzeugenden Rechner läuft. Unter macOS ist etwa **Drucken** im Bericht nicht verfügbar, und Pfade erscheinen ohne Laufwerksbuchstaben. Die veröffentlichten Bilder sollten unter Windows erzeugt werden.
- **Datum im Bild:** Bericht und Wiederherstellung zeigen das Datum der Erzeugung, weil das Programm dafür keine feste Zeit kennt.
