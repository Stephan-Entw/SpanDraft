# SpanDraft-Hilfe – Konzept und Vorgaben

Fassung 5 · Stand: 19.12.2026
Umsetzung in `help/docs/de`, Navigation und Hilfe-IDs in `help/pages.json`.

## 1 Ziel und Zielgruppe

Das Handbuch richtet sich an Anwender mit ingenieurwissenschaftlichem Fachwissen, die SpanDraft kennenlernen oder eine konkrete Frage zur Arbeit mit ihrem Modell klären wollen. Es ist eine handlungsorientierte Benutzerhilfe: Es beschreibt, was der Anwender an welcher Stelle tut, was eine Bedienung bewirkt, welche Voraussetzungen und Folgen gelten und wie er bei Problemen weiterkommt. Die Oberfläche vermittelt die sichtbare Bedienung. Ausführliche mechanische Theorie, Herleitungen, Rechenverfahren und Verifikation gehören nicht in das Handbuch, sondern zur technischen Dokumentation auf der Website.

## 2 Redaktionelle Grundsätze

- Die Oberfläche und der Produktcode sind maßgebend für Begriffe und Verhalten. Neue und wesentlich geänderte Aussagen werden am Code geprüft.
- **Handlungsorientiert schreiben:** Der Artikel beantwortet zuerst die Aufgabe des Anwenders und beschreibt dann sichtbares Verhalten, Wirkung und Abhilfe. Mechanische Zusammenhänge werden nur so weit erklärt, wie sie für Bedienung, Ergebnisauswahl oder Einordnung einer Anzeige nötig sind. Herleitungen, Tensorrechnung und Verfahrensdetails stehen in der technischen Dokumentation und werden verlinkt.
- **Bedingungen statt scheinbarer Zwangsläufigkeiten:** Eine Drehung führt nicht zwangsläufig zu gekoppelter Biegung. Sie entsteht nur, wenn der eingebaute Querschnitt in der gewählten Lage eine Kopplung zwischen den beiden Biegerichtungen aufweist. Am Gelenk wird die vertikale Biegung freigegeben; die beidseitigen Drehwinkel können sich unterscheiden, sie müssen es aber nicht. Bei mehreren Abschnitten sind das Spannungsmaximum und der sicherheitsmaßgebende Abschnitt zu unterscheiden; spannungsfreie Mehrsegmentmodelle werden gesondert beschrieben.
- Gemeinsame Bedienprinzipien stehen an einer Stelle. *Skizze und Modellbearbeitung* erklärt Platzierung, Auswahl, Einrasten, Positionsbezüge und die Folgen einer Modelländerung. Werkzeugartikel verlinken dorthin und behalten ihre eigenen Abbildungen und spezifischen Eingabedialoge.
- Kurze Funktionsreferenzen sind eigenständige Artikel. Feldtabellen erläutern Felder, wenn ihre Wirkung aus dem Namen oder der Oberfläche allein nicht ersichtlich ist. Bestehende hilfreiche Erklärungen bleiben erhalten.
- Meldungen stehen bei der Aufgabe, um die es geht. Aufgenommen werden eine weiterführende Diagnose, eine Abhilfe oder die Folge eines schwer erkennbaren Fehlers. Für triviale Eingabeprüfungen reicht die Meldung in der Oberfläche.
- Vorhandene Originalabbildungen belegen wichtige Zustände, Eingaben oder Ergebnisse. Gestaltung und Erzeugung folgen Abschnitt 6.

## 3 Informationsarchitektur

Das *Benutzerhandbuch* eröffnet den Zugang über die beschriftete Programmabbildung, wenige Arbeitseinstiege, die drei bebilderten Beispielprojekte, häufige Problemlösungen und einen Link zur technischen Dokumentation. Beispielkarten auf der Startseite dienen dem gezielten Einstieg in konkrete Berechnungsmodelle. Die vollständige Navigation steht in `help/pages.json`.

Die Kapitel folgen den Aufgaben **Projektverwaltung**, **Modellierung**, **Lager und Gelenke**, **Lasten**, **Berechnung und Ergebnisse**, **Bericht**, **Einstellungen** und **Beispiele**. Projektfenster und Dateizugriff gehören zur Projektverwaltung. Die Modellreferenz erklärt die Arbeit am Balken. Die Ergebnisartikel erläutern Voraussetzungen, Stabilität und die Bedeutung der angezeigten Werte.

Im Kapitel Modellierung behandeln zwei eigenständige Artikel Aufgaben, die nicht in die Balken-, Querschnitts- oder Werkstoffbeschreibung gehören:

- **Einbaulage** erklärt die Ausrichtung geometrischer Querschnitte auf der Abschnittskarte, ihre Wirkung auf Biegung und Ergebnisse sowie die Grenzen bei manuellen Querschnitten. Der Artikel ist das gemeinsame F1-Ziel für die Einbaulage-Bedienung.
- **Bibliothekswiederherstellung** behandelt Sicherung, Wiederherstellung und Schutz der Querschnitts- und Werkstoffbibliotheken. Die Wiederherstellung ungespeicherter Projektarbeit bleibt ein eigener Artikel in der Projektverwaltung. Beide Bereiche verweisen aufeinander.

## 4 Aufbau einer Seite

Der Aufbau folgt der Frage, die der Artikel beantwortet. Eine kurze Werkzeugreferenz kann mit der Besonderheit des Werkzeugs beginnen, eine Problemseite mit der beobachteten Situation. Der Einstieg nennt die Aufgabe oder den sichtbaren Ausgangszustand; die nächsten Schritte beschreiben die Bedienung und ihre beobachtbare Wirkung. Abbildungen, Tabellen und Hinweise helfen bei der Zuordnung, beim Vergleich oder bei der Diagnose. Die Artikellänge richtet sich nach dem Thema.

## 5 Text

**Prüffragen für jeden Satz**
- Braucht der Leser das an dieser Stelle?
- Weiß ein Ingenieur das ohnehin?
- Zeigt das Programm das schon selbst, etwa in der Skizze?
- Steht es schon auf dieser Seite, zum Beispiel in der Feldtabelle?
- Ist der Satz klar und vollständig, ohne Telegrammstil?
- Beschreibt der Satz eine Möglichkeit mit ihren Bedingungen, statt eine zwangsläufige Folge zu behaupten?
- Erklärt der Satz die Bedienung oder Einordnung eines Ergebnisses, statt mechanische Theorie zu wiederholen, die auf der Website steht?

**Schreibweise**

| Was | Wie | Beispiel |
|---|---|---|
| Feld, Schaltfläche, Werkzeug | fett | **Position *x***, **OK**, **Punktkraft** |
| Formelzeichen | kursiv | *k*, *F*, *R*<sub>y</sub> |
| Meldung des Programms | kursiv, wörtlich | *Steifigkeit größer als null eingeben.* |
| Abhilfe | ganzer Satz im Infinitiv | „Für eine starre Querabstützung ein Festlager oder Loslager wählen.“ |

- **Feldtabelle:** Sie erklärt, was ein Feld bewirkt. Was sich von selbst versteht, wie **OK** oder **Abbrechen**, wird nicht erklärt.
- **Hinweis:** Blaue Hinweise betonen zentrale programmspezifische Eigenschaften, sachlich und positiv formuliert. Ein Beispiel ist das Vorzeichen der Punktkraft: Dass die Skizze die Richtung sofort zeigt, ist ein Vorteil und kein Risiko.
- **Warnung:** Orangefarbene Warnungen kennzeichnen mögliche Fehlinterpretationen, insbesondere Fehler, die *ohne Meldung* zu falschen Ergebnissen führen. Ein Beispiel ist das ausgeblendete Eigengewicht, das weiter wirkt.
- Ein Kasten hat einen Titel und wenige Sätze. Er wiederholt nicht, was schon auf der Seite steht.

## 6 Bilder

### 6.1 Grundsätze für jedes Bild

Diese Grundsätze gelten für jede Art von Bild, auch für solche, die erst in späteren Kapiteln vorkommen: Programmfenster, Editoren, Diagramme, Bericht.

- **Echt:** Das Bild zeigt genau das, was das Programm darstellt. Nichts wird nachgezeichnet, ergänzt, im Bild beschriftet oder retuschiert.
- **Auf das Thema reduziert:** Screenshots zeigen nur den für die Erklärung notwendigen Ausschnitt; ein vollständiger Dialog ist ohne zusätzlichen Informationswert überflüssig. Das Bild zeigt nur, worum es auf der Seite geht. Das gilt für das Modell und für den Ausschnitt. Alles andere lenkt ab.
- **In sich abgeschlossen:** Das Bild ist für sich verständlich. Bei einer Skizze heißt das zum Beispiel, dass die ganze Achse mit Anfang, Position und Ende zu sehen ist.
- **Ausgewogen:** Der Inhalt füllt das Bild gleichmäßig. Elemente stehen möglichst mittig oder gleichmäßig verteilt. Am Rand stehen sie nur, wenn sie technisch dorthin gehören, wie die Einspannung.
- **Bewusst gewählte Werte:** glatte, plausible Zahlen in der voreingestellten Einheit. Die Werte sind so gewählt, dass das Programm keine Sonderdarstellung zeigt, etwa den Hinweis *Schematische Darstellung* oder ein *≈* vor einer Zahl. Zeigt eine Seite genau diese Darstellung, ist sie das Thema des Bildes.
- **Unabhängig von der Plattform:** Was je nach Betriebssystem anders aussieht, etwa Tastenkürzel in Menüs, steht als Text in einer Tabelle, nicht im Bild. Die Hilfe beschreibt das Programm unter Windows.
- **Einheitlich:** Bilder derselben Art haben gleichen Maßstab, gleiche Breite und gleiche Ränder. Dasselbe Element sieht auf jeder Seite gleich aus.
- **Reproduzierbar:** Jedes Bild wird aus einem gespeicherten Beispielprojekt erzeugt. Ändert sich die Oberfläche, werden alle Bilder neu erzeugt, ohne Nacharbeit von Hand.
- **Varianten eines Experiments:** Vergleichsbilder werden beim Erzeugen nachvollziehbar aus dem unveränderten gebündelten Beispiel abgeleitet. Die abweichende Einbaulage wird nur im Speicher der Szene gesetzt; die Beispieldatei bleibt unverändert. In der Szene werden ausschließlich die Einstellungen geändert, die das Experiment erläutert.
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
- Er zeigt alle Felder, die die Feldtabelle beschreibt. Erscheint ein Feld nur in einer bestimmten Lage, wird der Dialog in dieser Lage aufgenommen. Ein Beispiel ist *Am Abschnittsende halten*, das an einem Abschnittsende erscheint.

### 6.4 Programmfenster

Ein Programmfenster wird gezeigt, wenn eine Seite die Bereiche eines Fensters erklärt, etwa die Startseite, *Neues Projekt*, die Werkstoffauswahl oder den Bericht.

- **Das Bild bleibt echt.** Beschriftungen stehen außerhalb des Bildes, darüber und darunter, und führen mit einer Bezugslinie zu ihrem Bereich. Jede Beschriftung nennt den Bereich mit seinem Namen im Programm und in wenigen Worten seinen Zweck. Sie ist ein Link auf die Stelle, die den Bereich erklärt.
- **Bezugslinien kreuzen nichts.** Eine Linie läuft durch keinen Text, kein Bedienelement und keine andere Beschriftung, und ihr Punkt verdeckt nichts. Er sitzt deshalb oft auf der Kante eines Bereichs statt in seiner Mitte, bei einem Symbol auf dessen Kante. Bei ausreichend Platz stehen Beschriftungen in einer Zeile. Wo sie sich überdecken würden, wechseln sie zwischen zwei Zeilen. Beschriftungen am Rand und vor einer Nachbarlinie stehen bündig zur Seite hin.
- **Wenige Beschriftungen:** nur die Bereiche, die die Seite erklärt, in der Regel vier bis sechs.
- **Fensterausschnitt:** Die Aufnahme verwendet in der Regel die Startbreite von 1 300 Punkten. Leere Bereiche unter und neben dem gezeigten Inhalt können beim Erzeugen entfallen. Die Anzeige passt sich an die verfügbare Breite an.
- **Inhalt aus den Beispielen:** Fenster zeigen die mitgelieferten Beispiele aus dem Kapitel *Beispiele*, damit die Werte auf allen Seiten zusammenpassen.
- **Schmale Bildschirme:** Dort stehen die Beschriftungen als Liste unter dem Bild.

### 6.5 Erzeugung

- Gerendert wird die echte Programmoberfläche ohne Fenster auf dem Bildschirm (Avalonia Headless mit Skia), im hellen Design und in der Sprache der Seite. Das Werkzeug ist `tools/SpanDraft.HelpAssets` (`--screenshots`); jedes Bild ist dort eine Szene. Eine Szene öffnet ein Projekt und bedient das Programm wie ein Benutzer, zum Beispiel per Klick auf ein Element.
- Alle Bilder werden zweifach gerendert und so groß wie im Programm angezeigt; große Programmfenster werden auf die Textbreite verkleinert.
- Die Bildgröße auf der Seite und die Punkte der Bezugslinien setzt der Hilfe-Build aus dem Bild und den Steuerelementen des Programms. Ändert sich die Oberfläche, wandern sie mit.
- Dateinamen und Alternativtexte nennen Seite und Element, zum Beispiel `skizze-punktkraft.png` mit dem Text „Punktkraft F1 in der Skizze“.

### 6.6 Vergleichszenen zum Kragarm

Das Beispiel *Kragarm* untersucht den Einfluss der Einbaulage bei gleicher Last und gleichem Querschnitt. Die gebündelte Beispieldatei bleibt unverändert. Für das Experiment werden daraus drei Szenen mit den Einbaulagen 0°, 45° und 90° gebildet:

- Die Szenen zeigen jeweils das vollständige Programmfenster mit Skizze, Ergebnisbereich und Diagrammen, damit die unterschiedliche Biegung vergleichbar ist.
- Alle übrigen Eingaben – Länge, Querschnitt, Werkstoff, Lager, Streckenlast und Eigengewicht – bleiben wie im Beispiel.
- Die abweichende Einbaulage wird ausschließlich im Speicher der Szene gesetzt. Die Szenen dürfen die Beispieldatei weder verändern noch als geänderte neue Beispieldatei ausgeben.
- Die Erläuterung stellt klar, dass 0° und 90° bei diesem Rechteck entkoppelt bleiben, aber unterschiedlich steif sind, während 45° die beiden Biegerichtungen koppelt.

## 7 Zukunft und Pflege

- **Abnahme und englische Fassung:** Die deutsche Fassung wird einschließlich Struktur, F1-Zielen und Windows-Bildern zuerst abgenommen. Bis dahin bleiben die englischen Inhalte unverändert; nur die für die technische F1-Zuordnung nötigen unsichtbaren Anker dürfen ergänzt werden. Der Sprachumschalter führt zur jeweils passenden Seite der anderen Fassung, mehrere deutsche Seiten dürfen vorübergehend auf denselben vorhandenen englischen Partner zeigen. Erst nach dokumentierter Abnahme des Deutschen beginnt die Überarbeitung der englischen Fassung.
- **F1:** Die Kontexthilfe deckt die Hauptwerkzeuge der Werkzeugleiste, die zentralen nicht selbsterklärenden Eingabefelder und die neuen Bereiche Einbaulage, Ergebnisebene und Probe sowie die Berichtserstellung ab. Das vollständige Inventar steht in `help/pages.json`. Bestehende Hilfe-IDs und ihre Anker bleiben erhalten. Bei einer Zusammenführung zeigt die Zuordnung auf die neue Fundstelle. Jedes neue Ziel hat je Sprachfassung genau einen expliziten Anker neben dem zuständigen sichtbaren Abschnitt. Fehlt ein Thema, öffnet F1 weiterhin die Startseite.
- **Programmänderungen:** Bei geändertem Verhalten, geänderten Begriffen oder geänderter Darstellung die betroffenen Artikel und Abbildungen prüfen.
- **Website:** Die Hilfe bleibt mit der Website-Pipeline kompatibel.

## 8 Redaktionelle und technische Prüfung

Vor der Abnahme Aussagen mit dem Produktcode abgleichen. Beim Kürzen prüfen, ob Diagnose und Abhilfe für seltene Fälle weiterhin auffindbar sind. Jeden Artikel auf handlungsorientierten Aufbau, eigenständigen Nutzen und die Querverweise prüfen; ausführliche mechanische Theorie gehört auf die Website. Geprüfte Sonderaussagen sind insbesondere: Kopplung nur bei entsprechender Querschnittslage, möglicher aber nicht zwingender Drehwinkelsprung am Gelenk sowie die gesonderte Anzeige spannungsfreier Mehrsegmentmodelle. Die gebaute Offline-Fassung auf Navigation, Sprachwechsel, F1-Ziele und Bilddarstellung prüfen. Die Abnahme des Deutschen erfolgt vor jeder englischen Überarbeitung. Die Build-Anleitung steht in [help/README.md](../help/README.md).

## 9 Offene Punkte

- **Englische Fassung** erst nach dokumentierter Abnahme der deutschen, siehe Abschnitt 7.
- **Plattform beim Erzeugen:** Die Bilder zeigen das Programm so, wie es auf dem erzeugenden Rechner läuft. Unter macOS ist etwa **Drucken** im Bericht nicht verfügbar, und Pfade erscheinen ohne Laufwerksbuchstaben. Die veröffentlichten Bilder werden unter Windows erzeugt und dort visuell geprüft. Szenen verwenden denselben globalen Modellzustand wie die Anwendung beim Öffnen der gebündelten Dateien; der historische planare Zustand ist keine zulässige Screenshotgrundlage.
- **Datum im Bild:** Bericht und Wiederherstellung zeigen das Datum der Erzeugung, weil das Programm dafür keine feste Zeit kennt.
