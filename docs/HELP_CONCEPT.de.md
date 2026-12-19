# SpanDraft-Hilfe – Konzept und Vorgaben

Fassung 9 · Stand: 19.12.2026
Umsetzung in `help/docs/de`, Navigation und Hilfe-IDs in `help/pages.json`.

## 1 Ziel und Zielgruppe

Das Handbuch richtet sich an Anwender mit ingenieurwissenschaftlichem Fachwissen, die SpanDraft kennenlernen oder eine konkrete Frage zur Arbeit mit ihrem Modell klären wollen. Es ist eine handlungsorientierte Benutzerhilfe: Es beschreibt, was der Anwender an welcher Stelle tut, was eine Bedienung bewirkt, welche Voraussetzungen und Folgen gelten und wie er bei Problemen weiterkommt. Die Oberfläche vermittelt die sichtbare Bedienung. Ausführliche mechanische Theorie, Herleitungen, Rechenverfahren und Verifikation gehören nicht in das Handbuch, sondern zur technischen Dokumentation auf der Website.

## 2 Redaktionelle Grundsätze

- Die Oberfläche und der Produktcode sind maßgebend für Begriffe und Verhalten. Neue und wesentlich geänderte Aussagen werden am Code geprüft.
- **Handlungsorientiert schreiben:** Der Artikel beantwortet zuerst die Aufgabe des Anwenders und beschreibt dann sichtbares Verhalten, Wirkung und Abhilfe. Mechanische Zusammenhänge werden nur so weit erklärt, wie sie für Bedienung, Ergebnisauswahl oder Einordnung einer Anzeige nötig sind. Herleitungen, Tensorrechnung und Verfahrensdetails stehen in der technischen Dokumentation und werden verlinkt.
- **Informationshierarchie:** Wichtige Informationen stehen zuerst, ergänzende Hinweise und Sonderfälle danach. Der Einstieg nennt die konkrete Anwenderfrage und den praktischen Nutzen; Details folgen nur, wenn sie eine Entscheidung oder Handlung tragen. Es gibt keine festen Wortzahlen, Kürzungsquoten oder maximalen Absatzlängen. Komplexe Sachverhalte dürfen ausführlicher erklärt werden, wenn sie einen tatsächlichen Mehrwert bieten.
- **Nutzen jeder Texteinheit:** Jeder Absatz und jede Abbildung muss mindestens eine Aufgabe erfüllen: eine Funktion bedienen, ein Ergebnis verstehen, eine relevante Fehlinterpretation vermeiden oder ein Problem erkennen beziehungsweise lösen. Trägt eine Texteinheit keine dieser Aufgaben, wird sie gestrichen oder in eine passende Tabelle, Handlungsfolge oder Abbildung überführt.
- **Informationsdichte statt Oberflächenkürzung:** Wiederholungen innerhalb eines Artikels und zwischen Artikeln werden vermieden. Wichtige Informationen werden nicht in langen Absätzen, theoretischen Erläuterungen oder großflächigen Screenshots versteckt. Präzisere Formulierungen ersetzen zusätzliche erklärende Absätze. Tabellen, kurze Handlungsfolgen, gezielte Screenshots und vergleichende Illustrationen werden dort eingesetzt, wo sie mehr leisten als Fließtext. Die eigenständige Verständlichkeit bei direktem Einstieg über F1 bleibt gewahrt.
- **Bedingungen statt scheinbarer Zwangsläufigkeiten:** Eine Drehung führt nicht zwangsläufig zu gekoppelter Biegung. Sie entsteht nur, wenn der eingebaute Querschnitt in der gewählten Lage eine Kopplung zwischen den beiden Biegerichtungen aufweist. Entkoppelt bedeutet nicht ausschließlich einachsige Biegung. Am Gelenk wird die vertikale Biegung freigegeben; die beidseitigen Drehwinkel können sich unterscheiden, sie müssen es aber nicht. Bei mehreren Abschnitten sind das Spannungsmaximum und der sicherheitsmaßgebende Abschnitt zu unterscheiden; spannungsfreie Mehrsegmentmodelle werden gesondert beschrieben. Geometrische Querschnittskennwerte und die Biegesteifigkeit des Abschnitts werden begrifflich getrennt; Beträge werden als nichtnegativ, nicht pauschal als positiv bezeichnet.
- Gemeinsame Bedienprinzipien stehen an einer Stelle. *Skizze und Modellbearbeitung* erklärt Platzierung, Auswahl, Einrasten, Positionsbezüge und die Folgen einer Modelländerung. Werkzeugartikel verlinken dorthin und behalten ihre eigenen Abbildungen und spezifischen Eingabedialoge.
- Kurze Funktionsreferenzen sind eigenständige Artikel. Feldtabellen erläutern Felder, wenn ihre Wirkung aus dem Namen oder der Oberfläche allein nicht ersichtlich ist. Bestehende hilfreiche Erklärungen bleiben erhalten.
- Meldungen stehen bei der Aufgabe, um die es geht. Aufgenommen werden eine weiterführende Diagnose, eine Abhilfe oder die Folge eines schwer erkennbaren Fehlers. Für triviale Eingabeprüfungen reicht die Meldung in der Oberfläche.
- Originalabbildungen und erklärende Illustrationen arbeiten mit dem Text. Authentische Screenshots belegen wichtige Bedienbereiche, Zustände, Eingaben oder Ergebnisse. Vergleichende Illustrationen erklären geometrische oder mechanische Zusammenhänge, wenn sie das besser leisten als ein Screenshot. Gestaltung und Erzeugung folgen Abschnitt 6.

## 3 Informationsarchitektur

Das *Benutzerhandbuch* eröffnet den Zugang über die beschriftete Programmabbildung, wenige Arbeitseinstiege, die drei bebilderten Beispielprojekte, häufige Problemlösungen und einen Link zur technischen Dokumentation. Beispielkarten auf der Startseite dienen dem gezielten Einstieg in konkrete Berechnungsmodelle. Die vollständige Navigation steht in `help/pages.json`.

Die Navigation hat zwei Ebenen. Projekte und Abschnitte, Skizze und Modell, Lager und Gelenke, Lasten sowie Berechnung und Ergebnisse führen von der Eingabe zur Auswertung. Der Bericht ist direkt erreichbar. Die beiden Bibliotheken haben eigene Kapitel, da sie ohne Projekt verwendbar sind. Dateien und Wiederherstellung, Einstellungen und Beispiele schließen die Navigation ab.

Die folgenden Artikel trennen die Arbeit am Abschnitt, die Verwaltung von Vorlagen und die Auswertung an einer Balkenstelle.

- **Einbaulage** erklärt die Ausrichtung geometrischer Querschnitte auf der Abschnittskarte, ihre Wirkung auf Biegung und Ergebnisse sowie die Grenzen bei manuellen Querschnitten. Der Artikel ist das gemeinsame F1-Ziel für die Einbaulage-Bedienung.
- **Querschnittsbibliothek** ist ein eigenständiges Kapitel für Suche und Vergleich, Verwaltung, Formeingabe, Achsen und manuelle Werte. **Querschnitt zuweisen** behandelt die Auswahl am Abschnitt und die Projektkopie.
- **Probe** ist das F1-Ziel für Einzelwerte und die Ablesung beider Seiten einer Sprungstelle. **Diagramme** bleibt das Ziel für die Ergebnisebene.
- **Werkstoffbibliothek** trennt Suche und Vergleich, eigene Einträge und Werkstoffkennwerte. Die Zuweisung und lokale Anpassung gehören zum Abschnitt.
- **Dateien und Wiederherstellung** trennt ungespeicherte Projektarbeit vom Versionsverlauf der Bibliotheken. Zugriffsprobleme und Reparaturen führen zum jeweiligen Datenbestand.

## 4 Aufbau einer Seite

Der Aufbau folgt der Frage, die der Artikel beantwortet. Eine kurze Werkzeugreferenz kann mit der Besonderheit des Werkzeugs beginnen, eine Problemseite mit der beobachteten Situation. Der Einstieg nennt die Aufgabe oder den sichtbaren Ausgangszustand; die nächsten Schritte beschreiben die Bedienung und ihre beobachtbare Wirkung. Die wichtigste Information steht vorn; seltene Fälle und vertiefende Hinweise folgen, soweit sie für Handlung oder Einordnung nötig sind. Abbildungen, Tabellen und Hinweise helfen bei der Zuordnung, beim Vergleich oder bei der Diagnose. Die Artikellänge richtet sich nach Thema und tatsächlichem Informationsbedarf, nicht nach einer Quote.

## 5 Text

**Prüffragen für jeden Satz**
- Braucht der Leser das an dieser Stelle?
- Weiß ein Ingenieur das ohnehin?
- Zeigt das Programm das schon selbst, etwa in der Skizze?
- Steht es schon auf dieser Seite, zum Beispiel in der Feldtabelle?
- Ist der Satz klar und vollständig, ohne Telegrammstil?
- Beschreibt der Satz eine Möglichkeit mit ihren Bedingungen, statt eine zwangsläufige Folge zu behaupten?
- Erklärt der Satz die Bedienung oder Einordnung eines Ergebnisses, statt mechanische Theorie zu wiederholen, die auf der Website steht?
- Welche der vier Aufgaben – bedienen, Ergebnis verstehen, Fehlinterpretation vermeiden, Problem erkennen oder lösen – erfüllt der Absatz?
- Steht dieselbe Information schon in einer Tabelle, einer Abbildung oder einem anderen Abschnitt?

Große Informationsdichte entsteht durch Struktur und Auswahl, nicht durch pauschales Kürzen. Ein Screenshot ersetzt eine lange Bedienbeschreibung nur, wenn das Wesentliche in der tatsächlichen Anzeigegröße erkennbar bleibt. Eine Tabelle ersetzt Fließtext nur, wenn ihre Spalten die Entscheidung unmittelbar unterstützen. Wo ein Satz eine Handlung oder einen Zusammenhang präziser fasst, wird er einem zusätzlichen Erklärabbaustein vorgezogen. Erforderliche Einschränkungen bleiben auch bei kompakter Darstellung vollständig und auffindbar.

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

Diese Grundsätze gelten für jede Art von Bild: authentische Programmabbildungen und erklärende Illustrationen, auch in späteren Kapiteln. Text und Bild werden als gemeinsame redaktionelle Einheit beurteilt.

- **Zwei klar getrennte Bildarten:** **Authentische Programmabbildungen** zeigen unverändert die echte Oberfläche des laufenden Programms. **Erklärende Illustrationen** werden für einen geometrischen oder mechanischen Zusammenhang gezeichnet, wenn ein Screenshot diesen nicht oder nur schlechter vermittelt. Sie sind sichtbar als eigene, schlichte Grafik gestaltet, verwenden die Gestaltungsfarben der Hilfe und geben sich nicht als Programmausschnitt aus.
- **Echt bei Programmabbildungen:** Nichts wird nachgezeichnet, ergänzt, im Bild beschriftet oder retuschiert. Zulässig ist allein der Zuschnitt auf den erklärten Bereich. Beschriftungen und Bezugslinien stehen außerhalb des Bildes. Erklärende Illustrationen sind konsistent mit den Werten und der Geometrie des Artikels; sie werden nicht als Screenshot bezeichnet.
- **Auf das Thema reduziert:** Eine Abbildung zeigt gezielt den relevanten Bedienbereich oder Sachverhalt, nicht möglichst viel der Programmoberfläche. Ein vollständiges Programmfenster erscheint nur, wenn die räumliche Orientierung es verlangt, etwa bei der Vorstellung der Bereiche oder eines Berichts. Nahezu identische Screenshots mit überwiegend unveränderten Inhalten werden durch eine vergleichende Darstellung ersetzt. Was nicht zur Aussage beiträgt, wird weggelassen.
- **Text und Bild ergänzen sich:** Jede Abbildung liefert einen konkreten Erkenntnisgewinn und ersetzt nach Möglichkeit beschreibenden Text. Sie steht unmittelbar beim zugehörigen Inhalt. Tabellen, Handlungsfolgen und Illustrationen tragen die Hauptinformation, wo sie schneller erfassbar sind als Fließtext.
- **In sich abgeschlossen und nicht abgeschnitten:** Das Bild ist für sich verständlich. Bei einer Skizze heißt das zum Beispiel, dass die ganze Achse mit Anfang, Position und Ende zu sehen ist. Bei einem Ergebnisausschnitt sind alle gezeigten Diagramme, Achsen und Extremwertangaben vollständig; kein Inhalt wird vom Fensterrand, einem Scrollbalken oder einem Zuschnitt angeschnitten. Benötigte Werkzeugsymbole, Fokus- und Auswahlzustände sind sichtbar. Unnötiger Eingabefokus und irrelevante Bedienelemente werden vermieden.
- **Ausgewogen:** Der Inhalt füllt das Bild gleichmäßig. Elemente stehen möglichst mittig oder gleichmäßig verteilt. Am Rand stehen sie nur, wenn sie technisch dorthin gehören, wie die Einspannung. Der Zuschnitt lässt an allen Seiten einen ruhigen Rand.
- **Bewusst gewählte Werte:** glatte, plausible Zahlen in der voreingestellten Einheit. Die Werte werden so gewählt, dass das Programm keine Sonderdarstellung zeigt, etwa den Hinweis *Schematische Darstellung* oder ein *≈* vor einer Zahl. Zeigt eine Seite genau diese Darstellung, ist sie das Thema des Bildes. Ein ausdrücklich beschriebenes Vergleichsmodell für einen Erklärzusammenhang ist zulässig, wenn es im Text von den mitgelieferten Beispielen unterschieden wird.
- **Unabhängig von der Plattform:** Was je nach Betriebssystem anders aussieht, etwa Tastenkürzel in Menüs, steht als Text in einer Tabelle, nicht im Bild. Die Hilfe beschreibt das Programm unter Windows.
- **Einheitlich:** Bilder derselben Art und Funktion haben gleichen Maßstab, gleiche Breite und gleiche Ränder; dasselbe Element sieht auf jeder Seite gleich aus. Eine gezielte Detailaufnahme darf zur Lesbarkeit größer als in der Programmansicht dargestellt werden.
- **Lesbarkeit in tatsächlicher Darstellungsgröße:** Maßgeblich ist die gerenderte Seite im Hilfefenster, nicht die Ansicht der PNG-Datei. Kleine, aber wichtige Bedienelemente oder Kennwerte dürfen als hochauflösender Detailausschnitt vergrößert erscheinen. Die Schrift und die relevanten Symbole müssen dort ohne Zoom-Pflicht erkennbar sein. Bei Tabellen gilt dasselbe für Spaltenzuordnung und Zeilenbezug.
- **Reproduzierbar:** Authentische Screenshots werden aus gespeicherten Beispiel- oder dokumentierten Vergleichsmodellen erzeugt. Ändert sich die Oberfläche, werden sie aus ihr neu erzeugt, ohne Nacharbeit von Hand. Erklärende Illustrationen liegen als versionierte Quelle bei und werden nicht aus Screenshots abgepixelt.
- **Varianten eines Experiments:** Vergleichsbilder werden beim Erzeugen nachvollziehbar aus dem unveränderten gebündelten Beispiel abgeleitet. Die abweichende Einbaulage wird nur im Speicher der Szene gesetzt; die Beispieldatei bleibt unverändert. In der Szene werden ausschließlich die Einstellungen geändert, die das Experiment erläutert.
- **Keine Platzhalter:** Eine Seite wird erst mit ihren Bildern veröffentlicht.
- **Jedes Bild hat seinen Text:** Vor jedem Bild steht ein Satz, der sagt, was es zeigt. Er beschreibt bei Erklärgrafiken auch, was die Darstellung bedeuten soll. Zwei Bilder stehen nie direkt untereinander, sonst wirken sie wie eines. Jede Abbildung hat einen treffenden Alternativtext; reiner Schmuck ohne Informationswert entfällt.

### 6.2 Skizze

- Schematische Werkzeugskizzen zeigen das ganze kleine Projekt, so wie es der Editor darstellt. Eine gezielte Modellskizze eines mitgelieferten Beispiels zeigt dessen gesamten Balken mit Lager, Lasten und Längenbezug.
- Grundlage einer Werkzeugskizze ist ein eigenes kleines Projekt: ein Balken mit L = 300 mm aus einem Abschnitt, darauf nur das Element der Seite. Ein Beispiel ist die Punktkraft F1 = −1 000 N bei 150.
- Bezeichnungen vergibt das Programm wie in einem neuen Projekt.
- Zugeschnitten wird auf den tatsächlich gezeichneten Inhalt mit einheitlichem Rand; die Achse ist vollständig sichtbar. Leere Flächen und fremde Fensterränder gehören nicht in die Aufnahme.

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
- Screenshots werden zweifach gerendert. Große Programmfenster werden auf die Textbreite verkleinert; kleine Detailausschnitte können auf der Seite zur Lesbarkeit vergrößert werden. Die dargestellte Breite steht bei Detailbildern als `--screenshot-width` an der Abbildung, das Seitenverhältnis bleibt unverändert.
- Ergebnisdetails werden in einem ausreichend hohen Fenster aufgenommen, sodass die benötigten Diagramme vollständig in den Ausschnitt passen, ohne Scrollbalken oder Anschneiden am Fensterrand. Der Zuschnitt lässt die Rahmen der umgebenden Bereiche außerhalb des Bildes.
- Ein Bedienelement, das der Headless-Renderer beim Gesamtfenster nicht in den Frame übernimmt, obwohl es im laufenden Fenster sichtbar ist, wird für die gezielte Detailaufnahme als lebendes Steuerelement direkt gerendert. Das betrifft derzeit die Werkzeuge der vertikalen Werkzeugleiste; das aktivierte Probesymbol wird so vollständig mit Hintergrund, Rahmen und Symbol aufgenommen.
- Die Bildgröße auf der Seite und die Punkte der Bezugslinien setzt der Hilfe-Build aus dem Bild und den Steuerelementen des Programms. Ändert sich die Oberfläche, wandern sie mit.
- Dateinamen und Alternativtexte nennen Seite und Element, zum Beispiel `skizze-punktkraft.png` mit dem Text „Punktkraft F1 in der Skizze“.

### 6.6 Vergleichsdarstellung zum Kragarm

Das Beispiel *Kragarm* untersucht den Einfluss der Einbaulage bei gleicher Last und gleichem Querschnitt. Die gebündelte Beispieldatei bleibt unverändert. Abweichende Einbaulagen werden ausschließlich im Speicher einer Szene gesetzt; sie dürfen die Beispieldatei weder verändern noch als geänderte neue Beispieldatei ausgeben. Alle übrigen Eingaben – Länge, Querschnitt, Werkstoff, Lager, Streckenlast und Eigengewicht – bleiben wie im Beispiel.

Die Hilfeseite verwendet bewusst keine drei nahezu identischen vollständigen Programmfenster. Die drei Lagen werden stattdessen gemeinsam dargestellt:

- Eine gezielte Modellskizze zeigt den Ausgangszustand mit Einspannung, Streckenlast, Eigengewicht und Längenmaß. Die notwendigen Eingabedaten stehen kompakt daneben.
- Eine erklärende Illustration stellt die Rechtecklagen 0°, 45° und 90° gegenüber. Die zentrale Vergleichstabelle nennt vertikale, seitliche und resultierende Durchbiegung sowie Biegespannung und Sicherheitsfaktor jeweils einmal. Zahlen werden nicht in zusätzlichen Absätzen wiederholt.
- Bei 45° zeigt ein gezielter Originalausschnitt die gewählte Ergebnisebene **Seitlich (x-y)** mit dem Verlauf der seitlichen Durchbiegung. In *Diagramme* zeigt ein weiterer Ausschnitt desselben gekoppelten Modells die kombinierte Ansicht. Die Erläuterung nennt die praktischen Folgen: Die größte Durchbiegung und die höchste Biegespannung treten unter den drei Lagen bei verschiedenen Winkeln auf; 0° und 90° bleiben bei diesem Rechteck entkoppelt, haben aber unterschiedliche Biegesteifigkeiten, während 45° koppelt. Aussagen zur höchsten Spannung werden auf die drei untersuchten Lagen begrenzt.

## 7 Zukunft und Pflege

- **Abnahme und englische Fassung:** Die deutsche Fassung wird einschließlich Struktur, F1-Zielen und Windows-Bildern zuerst abgenommen. Bis dahin bleiben die englischen Inhalte unverändert; nur die für die technische F1-Zuordnung nötigen unsichtbaren Anker dürfen ergänzt werden. Der Sprachumschalter führt zur jeweils passenden Seite der anderen Fassung, mehrere deutsche Seiten dürfen vorübergehend auf denselben vorhandenen englischen Partner zeigen. Erst nach dokumentierter Abnahme des Deutschen beginnt die Überarbeitung der englischen Fassung.
- **F1:** Die Kontexthilfe deckt die Hauptwerkzeuge der Werkzeugleiste, die zentralen nicht selbsterklärenden Eingabefelder und die neuen Bereiche Einbaulage, Ergebnisebene und Probe sowie die Berichtserstellung ab. Das vollständige Inventar steht in `help/pages.json`. Bestehende Hilfe-IDs und ihre Anker bleiben erhalten. Bei einer Zusammenführung zeigt die Zuordnung auf die neue Fundstelle. Jedes neue Ziel hat je Sprachfassung genau einen expliziten Anker neben dem zuständigen sichtbaren Abschnitt. Fehlt ein Thema, öffnet F1 weiterhin die Startseite.
- **Programmänderungen:** Bei geändertem Verhalten, geänderten Begriffen oder geänderter Darstellung die betroffenen Artikel und Abbildungen prüfen.
- **Website:** Die Hilfe bleibt mit der Website-Pipeline kompatibel.

## 8 Redaktionelle und technische Prüfung

Vor der Abnahme Aussagen mit dem Produktcode und der tatsächlichen Anwendung abgleichen; Vorschläge werden nicht ungeprüft übernommen. Beim Straffen prüfen, ob Diagnose und Abhilfe für seltene Fälle weiterhin auffindbar sind. Jeden Artikel auf handlungsorientierten Aufbau, eigenständigen Nutzen und die Querverweise prüfen; ausführliche mechanische Theorie gehört auf die Website. Geprüfte Sonderaussagen sind insbesondere: Kopplung nur bei entsprechender Querschnittslage, Entkopplung ohne Ausschluss zweiachsiger Biegung, möglicher aber nicht zwingender Drehwinkelsprung am Gelenk, Beträge als nichtnegativ sowie die gesonderte Anzeige spannungsfreier Mehrsegmentmodelle. Beispielwerte werden mit der tatsächlichen Programmausgabe abgeglichen.

**Gestaltungsprüfung:** Jeder überarbeitete Artikel wird vollständig gerendert und im integrierten Hilfefenster beziehungsweise in einer Darstellung mit dessen tatsächlicher Breite und Schriftgröße beurteilt. Eine Prüfung der Markdown-Quelle und der PNG-Dateien allein genügt nicht. Zu prüfen sind aus Anwendersicht: Finde ich die benötigte Information schnell? Kann ich die beschriebene Handlung unmittelbar ausführen? Muss ich unnötige Theorie oder Wiederholungen lesen? Zeigt jede Abbildung das Wesentliche und ist es in tatsächlicher Größe lesbar? Sind Text und Abbildung gemeinsam verständlicher als jeweils allein? Bleiben fachlich notwendige Einschränkungen auffindbar und korrekt? Dazu werden Informationshierarchie, Lesefluss, Bildgrößen, Seitenlänge und das Verhältnis von Text zu Abbildungen beurteilt. Die Behebung generatorbedingter Fehlstellen – etwa fehlende Werkzeugsymbole, abgeschnittene Diagramme oder unruhige Ränder – gehört zur Abbildungsqualität und nicht in den Artikeltext.

Die gebaute Offline-Fassung wird auf Navigation, Sprachwechsel, F1-Ziele, Querverweise, Ressourcen und Bilddarstellung geprüft; die relevanten automatisierten Prüfungen werden ausgeführt. Die Abnahme des Deutschen erfolgt vor jeder englischen Überarbeitung. Die Pilotartikel müssen als gemeinsamer fachlicher, redaktioneller und visueller Qualitätsmaßstab abgenommen sein, bevor die übrigen Artikel oder die englische Fassung überarbeitet werden. Die Build-Anleitung steht in [help/README.md](../help/README.md).

## 9 Offene Punkte

- **Englische Fassung** erst nach dokumentierter Abnahme der deutschen, siehe Abschnitt 7.
- **Plattform beim Erzeugen:** Die Bilder zeigen das Programm so, wie es auf dem erzeugenden Rechner läuft. Unter macOS ist etwa **Drucken** im Bericht nicht verfügbar, und Pfade erscheinen ohne Laufwerksbuchstaben. Die veröffentlichten Bilder werden unter Windows erzeugt und dort visuell geprüft. Szenen verwenden denselben globalen Modellzustand wie die Anwendung beim Öffnen der gebündelten Dateien; der historische planare Zustand ist keine zulässige Screenshotgrundlage.
- **Datum im Bild:** Bericht und Wiederherstellung zeigen das Datum der Erzeugung, weil das Programm dafür keine feste Zeit kennt.
