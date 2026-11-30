# SpanDraft-Hilfe – Konzept der Informationsarchitektur

Fassung 2 · Stand: 30.11.2026 · Bezug: DEV-86
Gestaltungsentwürfe: `output/help-design-drafts/` (lokal, nicht versioniert; der Pfad ist in DEV-86 dokumentiert)

## 1 Kurzfassung

- **Ergebnis:** 34 Themen und eine Startseite. Die Navigation folgt zwei ausdrücklich getrennten Achsen:
  - **Situation:** Einsteigen · Nachschlagen · Beispiele · Probleme lösen. Diese Achse spiegelt die Startseite.
  - **Fachgebiet** innerhalb von „Nachschlagen“.
- **Grundlage:**
  - ein Inventar von 205 Informationseinheiten;
  - eine Aufnahmeregel, nach der nur kritische (A) und notwendige (B) Einheiten veröffentlicht werden, also 168;
  - neun Kriterien in einer festen Hierarchie;
  - ein Szenario-Baumtest mit 25 Aufgaben, gemessen an Auffindbarkeit und **Pflichtsprüngen**.
- **Leitziel:** Wer eine Aufgabe hat, bekommt die dafür nötige Information mit möglichst wenig Such-, Lese- und Navigationsaufwand. Das ist nicht dasselbe wie möglichst kurze Seiten.
- **Änderungen gegenüber Fassung 1:**

  | Änderung | Wirkung |
  |---|---|
  | Hierarchie aus harten Regeln, Leitziel und zwei Rangfolgen (Abschnitt 4) | Konflikte zwischen den Qualitätszielen werden nachvollziehbar entschieden |
  | Klassen A/B/C mit Aufnahmeregel | Das Inventar ist eine Bestandsaufnahme, kein Veröffentlichungsauftrag; 37 Einheiten entfallen |
  | K5 präzisiert: eine maßgebende Erklärung, Kurzfassungen erlaubt | kurze Informationswege statt maximaler Redundanzfreiheit |
  | Pflichtsprünge als Messgröße | Fragmentierung wird messbar statt gefühlt |
  | Zwei Achsen, neue Gruppe „Grundlagen“ | eindeutige Zuordnung mehrdeutiger Themen |
  | Regel für Meldungen mit mehreren Ursachen | eindeutiger Ort für Meldungen, die mehrere Themen betreffen |
  | Zwei Bedingungen für F1-Anker, Hervorhebung des Aufrufziels | F1 liefert die Antwort, nicht nur die Seite |
  | „Querschnittswerte direkt eingeben“ geht in „Querschnitt“ auf | Die Wahl „parametrisch oder Werte“ bleibt auf einer Seite vergleichbar; 35 → 34 Themen |
  | Erste Berechnung und Einfeldträger bewusst verkettet | gleiches Modell, getrennte Lernziele, keine Doppelanleitung |
  | Schätzung „1,5- bis 2-facher Umfang“ zurückgezogen | Neuschätzung nach Methode in Abschnitt 13 |

- **Nicht belegt:** Der Baumtest ist eine Expertenprüfung. Wie gut die Hilfe Wissen vermittelt, zeigt sich erst an ausgearbeiteten Artikeln und an einem Test mit Nutzern (Abschnitt 14).

## 2 Anforderungen

Aus DEV-86, verbindlich:
- **Inhalt:** Bedienung, Eingaben, Funktionen, Interpretation der Ergebnisse, Problemlösung. Nur das nötige mechanische Wissen, die Theorie bleibt in der technischen Dokumentation.
- **Abdeckung:**
  - Projekt- und Fensterverwaltung,
  - Modellierung und Positionsbezüge,
  - Bibliotheken,
  - Ergebnisse und PDF-Bericht,
  - Einstellungen,
  - Fehlerbehebung.
- **F1:** zunächst 20–25 Ziele, nämlich Werkzeuge, kritische Eingaben (Lastvorzeichen, Biegeachse, Federsteifigkeit), Sicherheitsfaktor, maßgebender Abschnitt und Statusmeldungen zu Lagerung und Stabilität. Die Ziele liegen nicht in zugeklappten Bereichen.
- **Begriffe:** DE/EN-Terminologie einheitlich in App, Hilfe und technischer Dokumentation. Für Bedienbegriffe gilt die Bezeichnung in der Oberfläche. Suchbegriffe und Synonyme sind vorzusehen.
- **Beispiele:**
  - Die drei Beispiele bleiben erhalten.
  - Sie sind auf der Startseite zu finden, in passende Artikel eingebunden und lassen sich direkt öffnen.
  - Ergänzt werden sie durch Experimente, ohne ausführliche Handrechnung.
- **URLs:** Online-URLs und Anker sollen möglichst erhalten bleiben, sonst sind Weiterleitungen vorzusehen.

Aus der Abstimmung:
- Die Hilfe ist auf die Anwendung ausgerichtet und logisch aufgebaut.
- Sie ist leicht zu lesen, ohne Sammelseiten und ohne künstliche Zerstückelung.
- F1 führt ohne Scrollen zur Antwort.
- Die Fachlogik hat Vorrang vor der Werkzeugleiste.

## 3 Methodik

| Schritt | Methode und Werkzeug | Ergebnis |
|---|---|---|
| 1 Nutzungssituationen | Aufgabenanalyse: Einstieg über F1, Statusmeldung, Suche, Startseite oder Lernpfad | Szenarien (Abschnitt 9) |
| 2 Belegsammlung | Inhaltsinventar aus Primärquellen: Domänenregeln (`docs/DOMAIN.md`, `DESKTOP.md`, `ENGINEERING.md`), 13 Validierungscodes, 6 Analysezustände, 81 Meldungen der Oberfläche, F1-Themen, 11 heutige Seiten, 17 technische Artikel | Rohinventar |
| 3 Informationseinheiten | Zerlegung je Gegenstand in Begriff/Wirkung, Regel, Konvention, nicht offensichtliche Handlung, Meldung, Ergebnisdeutung | Anhang A: 205 Einheiten |
| 4 Klassifizierung | Jede Einheit bekommt eine Klasse A, B oder C. Prüffrage: Welche Entscheidung des Anwenders ermöglicht diese Information? | Anhang A: 33 A, 135 B, 37 C |
| 5 Themen schneiden | Kriterien und Rangfolge (Abschnitt 4) auf jeden Grenzfall angewandt; Themenbegriff nach *Every Page is Page One*, Themenarten nach DITA | Abschnitte 6 und 7 |
| 6 Fehlerinformation | Minimalismus nach Carroll und van der Meij: Fehlerinformation dort, wo der Fehler auftritt, und über ein Register auffindbar | Anhang B |
| 7 Auffindbarkeit und Navigationskosten | Baumtest mit Aufgaben ohne Zielbegriff: erster Klick, direkter oder indirekter Erfolg, Pflichtsprünge | Abschnitt 9 |
| 8 Kontexthilfe | Zuordnung jedes F1-Ziels zu einem Anker, der die Frage beantwortet; Prioritätsregel | Abschnitt 10 |
| 9 Terminologie | Begriffe in App, Hilfe und Website gezählt und verglichen; Synonyme | Abschnitt 11 |
| 10 Folgen | URLs, Build, Pflege, Umfang | Abschnitte 12 und 13 |

Bezugsrahmen ist ISO/IEC/IEEE 26514:2022, Gestaltung und Entwicklung von Benutzerinformation.

## 4 Entscheidungsregeln

### 4.1 Harte Regeln (nicht abwägbar)

1. Eine mechanische Regel hat nie unterschiedliche Definitionen.
2. Bedienbegriffe entsprechen der Oberfläche.
3. Jedes F1-Ziel landet auf einem Anker, der die Frage für sich beantwortet (Abschnitt 10).

### 4.2 Leitziel (Vorrang vor allen Kriterien)

> Der Anwender erhält die für seine aktuelle Aufgabe notwendige Information mit möglichst geringem Such-, Lese- und Navigationsaufwand.

Gemessen wird das im Baumtest über den **ersten Klick**, den **direkten Erfolg** und die **Pflichtsprünge**.
- Ein Pflichtsprung ist eine weitere Seite, die man öffnen *muss*, um die Aufgabe einer Seite zu erledigen. Links zur Vertiefung zählen nicht.
- Zielwerte: 0 für F1- und Nachschlageaufgaben, höchstens 1 für Lernpfade.

### 4.3 Aufnahmeregel: Klassen A, B, C

| Klasse | Bedeutung | Behandlung |
|---|---|---|
| **A – kritisch** | Ein Missverständnis führt zu einem falschen Ergebnis ohne Meldung, blockiert einen Arbeitsablauf oder betrifft eine Aussage zur Sicherheit | wird veröffentlicht, steht prominent oben im Thema, bekommt F1 wo möglich, darf als Kurzfassung wiederholt werden |
| **B – notwendig** | wird zum Bedienen oder zum Deuten des Ergebnisses gebraucht | wird veröffentlicht |
| **C – Komfort oder selbsterklärend** | Oberfläche, Meldung oder Tooltip erklären es bereits | wird nicht veröffentlicht, höchstens ein Halbsatz im Kontext |

Gehört eine Information zur Mechanik oder zum Solver, ohne eine Entscheidung des Anwenders zu ermöglichen, gehört sie in die technische Dokumentation. Ein Beispiel: Dass eine sehr weiche Feder große Verformungen ergibt, ist B. Wie der Solver eine schlecht konditionierte Matrix erkennt, gehört nicht in die Hilfe.

### 4.4 Kriterien

| Nr. | Kriterium |
|---|---|
| K1 | **Fachliche Einheit:** Was man zusammen verstehen muss, um eine Entscheidung zu treffen, steht zusammen. |
| K2 | **Eigener Einstieg:** eigenes Werkzeug, eigenes F1-Ziel, eigene Suchfrage oder eigene Situation. Begründet ein eigenes Thema nur zusammen mit K3; sonst ein Anker. |
| K3 | **Tragfähigkeit:** mindestens 4 Einheiten der Klassen A und B. |
| K4 | **Fehlerfolgen:** Einheiten der Klasse A bestimmen, wie prominent etwas steht und wo F1 hinführt. |
| K5 | **Maßgebende Erklärung:** Jede Regel hat genau eine maßgebende Erklärung. Kurzfassungen in anderen Themen sind erwünscht, wenn der Leser sie dort für seine Aufgabe braucht (Leitziel) oder wenn sie Klasse A haben. Eine Kurzfassung beschreibt die Folge, nicht die Definition, und ist im Kurzfassungsregister (Anhang C) erfasst. |
| K6 | **Obergrenze:** über etwa 10 Einheiten der Klassen A und B, oder bei mehreren gemischten Themenarten, wird nach K1 geteilt. |
| K7 | **Fachlogik vor Oberfläche:** Der Baum folgt dem Modell der Nutzer. „Wo in SpanDraft“ steht im Thema. |
| K8 | **Pflegeaufwand:** Jedes Thema kostet DE, EN und Screenshots. Ein Thema, das nur den Tooltip wiederholt, entfällt. |
| K9 | **Benennung:** Begriff der Oberfläche; ist er unklar, kommt eine Aufgabenformulierung hinzu. Mechanische Synonyme gehören in die Suchbegriffe. |

**Erlaubte und unerwünschte Wiederholung (zu K5)**

| Wiederholung | Bewertung |
|---|---|
| dieselbe ausführliche Erklärung an mehreren Stellen | vermeiden |
| kurze Wiederholung einer wichtigen Eigenschaft im Kontext | erwünscht |
| wiederholte Darstellung desselben Symbols | erwünscht |
| unterschiedliche Definitionen derselben Regel | unzulässig (harte Regel 1) |
| Wiederholung einer Einschränkung, die die Sicherheit betrifft | sinnvoll |

### 4.5 Rangfolgen

Je nach Entscheidung gilt eine andere Rangfolge:

| Entscheidung | Rangfolge |
|---|---|
| **Wo wird geschnitten?** (Themenbildung) | 1. fachlicher Zusammenhang (K1) · 2. konkretes Bedürfnis des Anwenders (K2) · 3. Fehlerfolgen (K4) · 4. Umfang (K3, K6) · 5. Pflege (K8) |
| **Wie prominent wird etwas dargestellt?** (Gewichtung im Thema, F1, Kurzfassungen) | 1. Fehlerfolgen (Klasse A, K4) · 2. Bedürfnis des Anwenders · 3. fachlicher Zusammenhang |

## 5 Befunde aus der Analyse

1. **Fehlerinformation ist der unterschätzte Inhalt.**
   - 38 der 81 Meldungen sind nicht selbsterklärend (Anhang B).
   - Allein 7 betreffen das Gelenk, 4 die ausreichende Lagerung, 4 das Eigengewicht und 4 die Abschnitte.
   - Drei Meldungen haben mehrere mögliche Ursachen in verschiedenen Themen (D17).
2. **Positionsbezüge sind unterschätzt.** 8 veröffentlichte Einheiten, davon 3 der Klasse A, etwa dass Positionen bei Abschnittsänderungen still mitwandern. Heute stehen dazu ein bis zwei Sätze in der Hilfe.
3. **Fehler ohne Meldung (Klasse A):**
   - Vorzeichen,
   - Biegeachse,
   - Einheit der Federsteifigkeit,
   - Werte W⁺ und W⁻ bei direkter Eingabe,
   - ausgeblendetes Eigengewicht (die Anzeige ist aus, die Last wirkt weiter),
   - Bericht und Ergebnisse gelten nur für bestätigte Eingaben,
   - Wert links oder rechts eines Sprungs beim Ablesen.
4. **Doppelungen in der heutigen Hilfe:**
   - „SpanDraft kennenlernen“ wiederholt die Startseite.
   - Die Vorzeichen sind auf drei Seiten unterschiedlich ausführlich definiert.
   - Die Problemseite wiederholt Regeln aus den Fachseiten.
5. **Lücken nach DEV-86:** Fensterverwaltung, Bibliotheken, Bericht, Probe, schematische Skizze, Rundung der Anzeige.
6. **Die Oberfläche erklärt viel selbst:** 37 Einheiten sind Klasse C und entfallen.

## 6 Entscheidungen zu Grenzfällen

| Fall | Entscheidung | Begründung |
|---|---|---|
| D1 Gelenk | eigenes Thema in der Gruppe „Lager und Gelenke“, **nicht** in der Lager-Tabelle | Ein Gelenk ist kein Lager (K1). Lager und Gelenke sind aber beide Bindungen, äußere und innere, und entscheiden zusammen über die ausreichende Lagerung. Im Baumtest wird das Gelenk dort gesucht. |
| D2 Weg- und Drehfeder | zwei Themen | eigene Werkzeuge und F1-Ziele (K2), 6 und 7 Einheiten (K3). Gemeinsames steht maßgebend in „Lager im Überblick“ und als Kurzfassung in beiden Federn, also 0 Pflichtsprünge. |
| D3 Einspannung, Fest- und Loslager | gemeinsam in „Lager im Überblick“ | Man versteht sie im Vergleich (K1). F1 auf jedes der drei Werkzeuge hebt die jeweilige Zeile hervor (Abschnitt 10). |
| D4 Ausreichend gelagert | eigenes Thema | betrifft Lager und Gelenke, 5 Einheiten der Klasse A, drei Statusmeldungen |
| D5 Lasten | Übersicht plus vier Themen | Die Übersicht hat eigenen Inhalt, etwa Lastarten, die es nicht gibt. Kraft und Moment haben eigene Vorzeichen, Ergebniswirkung und F1. |
| D6 Biegeachse | eigenes Thema | 3 Einheiten der Klasse A, F1 nach DEV-86, eigene Fehlerproblematik |
| **D7 Direkte Eingabe von A, I, W** | **geht in „Querschnitt“ auf** (geändert) | Die Wahl „parametrisch oder Werte“ fällt im selben Dialog. „Benutzerdefiniert (A/I/W)“ ist dort ein Eintrag in der Formenliste (K1, Bedürfnis an zweiter Stelle). Nach der Klassifizierung bleiben 4 Einheiten, davon eine der Klasse A (W⁺ = W⁻ = W). Das Thema beginnt mit dem Vergleich beider Wege. |
| D8 Bibliotheken | ein Thema für Werkstoffe und Querschnitte, getrennt von „Werkstoff“ | dieselben Regeln (K1). Einen Werkstoff zu definieren und eine Bibliothek zu verwalten sind verschiedene Aufgaben. |
| D9 „So arbeitet SpanDraft“ | entfällt | Die Startseite und „In der Skizze arbeiten“ decken den Inhalt ab (K5, K3) |
| D10 Kennwerte | auf Diagramme und Sicherheitsfaktor verteilt | Maximalwerte sind Extremwerte der Diagramme. Der maßgebende Abschnitt ist der mit dem kleinsten Sicherheitsfaktor. |
| D11 Gelenkgrößen | bei „Lagerreaktionen und Gelenkgrößen“ | Ergebnisse an äußeren und inneren Bindungen; dort wird gesucht |
| D12 Beispiele | eigene Themen, verlinkt aus den Fachthemen und von der Startseite | Eingebettet würden die Fachthemen lang. Die Absicht von DEV-86 bleibt erfüllt. **Bewusste Abweichung vom Wortlaut.** |
| D13 Meldungen | maßgebend im Thema, „Meldungen“ als Register | Minimalismus |
| D14 Probe | eigenes Thema „Werte ablesen (Probe)“ | Werkzeug und F1, 4 Einheiten, davon eine der Klasse A (Seite am Sprung) |
| **D15 Grundlagen** (neu) | „Koordinaten und Vorzeichen“ und „Modellgrenzen“ bilden die Gruppe **Grundlagen** unter „Nachschlagen“ | Beide beschreiben, *was das Modell ist*, und gelten für alle Fachgebiete. Modellgrenzen sind keine Problemsituation, Vorzeichen nicht nur Einstiegsstoff. Das löst zwei mehrdeutige Zuordnungen. |
| **D16 Zwei Achsen** (neu) | Ebene 1: Situation (Einsteigen · Nachschlagen · Beispiele · Probleme lösen). Ebene 2, nur unter „Nachschlagen“: Fachgebiet. | **Zuordnungsregel:** Ein Thema steht dort, wo seine maßgebende Erklärung fachlich hingehört. Situationsgruppen enthalten nur Inhalte, die es nur für diese Situation gibt: Tutorial, Beispiele, Register der Meldungen, Prüfliste, Probleme melden. Weitere Zugänge entstehen über Suche, F1, Querverweise und das Register, nicht über Doppeleinträge im Baum. |
| **D17 Meldungen mit mehreren Ursachen** (neu) | Die maßgebende Erklärung steht im Thema dessen, *was der Anwender ändern muss*. Bei mehreren Ursachen gibt es dort eine Tabelle „Ursache → wo ändern“; die übrigen Themen haben eine Kurzfassung mit Link. | Betrifft drei Meldungen (Anhang B) |
| **D18 Erste Berechnung und Einfeldträger** (neu) | getrennt, aber verkettet | Die Lernziele unterscheiden sich: *Bedienung lernen*, also ein Projekt selbst aufbauen, gegenüber *Modellverhalten verstehen*, also das fertige Modell öffnen, Parameter ändern und beobachten. Das Tutorial endet mit dem Modell des Beispiels und leitet zu dessen Experimenten über. Keine Schrittfolge kommt doppelt vor. |

Zuordnung der mehrdeutigen Fälle nach D15 und D16:

| Thema | maßgebender Ort | weitere Zugänge |
|---|---|---|
| Koordinaten und Vorzeichen | Grundlagen | Kurzfassungen in den Lasten und Reaktionen, Tutorial |
| Modellgrenzen | Grundlagen | Lasten im Überblick, Wegfeder, Sicherheitsfaktor, Prüfliste |
| Positionen an Abschnitten | Balken | Lager im Überblick, Lasten im Überblick, Skizze, F1 |
| Eigene Werkstoffe und Querschnitte | Balken | Werkstoff, Querschnitt |
| Berechnungsbericht | Ergebnisse und Bericht | Startseite |
| Wiederherstellung | Arbeiten mit SpanDraft | Register der Meldungen |
| Ausreichend gelagert | Lager und Gelenke | Register der Meldungen, Gelenk, F1 |

## 7 Struktur

Themenarten: **O** Objekt · **A** Aufgabe · **R** Referenz · **T** Tutorial · **B** Beispiel · **F** Fehlersuche. In Klammern steht die Zahl veröffentlichter Einheiten (A+B), davon Klasse A.

**Startseite**: Programmfenster mit Beschriftungen, Einstieg, Funktionsregister, Beispiele, „Wichtig zu wissen“ (Entwurf C)

**Einsteigen**
1. Erste Berechnung – T

**Nachschlagen**

*Grundlagen*
2. Koordinaten und Vorzeichen – R (5, A 2)
3. Modellgrenzen – O (6, A 1)

*Balken*
4. Länge und Abschnitte – O (6, A 1)
5. Positionen an Abschnitten – O (8, A 3)
6. Werkstoff – O (5)
7. Querschnitt – O (9, A 1): parametrisch oder Werte direkt (A, I, W)
8. Biegeachse – O (5, A 3)
9. Eigene Werkstoffe und Querschnitte – A (8, A 1)

*Lager und Gelenke*
10. Lager im Überblick – O (8, A 1)
11. Wegfeder – O (6, A 1)
12. Drehfeder – O (7, A 1)
13. Gelenk – O (6, A 1)
14. Ausreichend gelagert – O (9, A 5)

*Lasten*
15. Lasten im Überblick – O (5)
16. Punktkraft – O (5, A 1)
17. Moment – O (5, A 1)
18. Streckenlast – O (6, A 1)
19. Eigengewicht – O (7, A 2)

*Ergebnisse und Bericht*
20. Diagramme und Extremwerte – O (5)
21. Werte ablesen (Probe) – A (4, A 1)
22. Lagerreaktionen und Gelenkgrößen – O (5, A 1)
23. Biegespannung und Sicherheitsfaktor – O (7, A 3)
24. Berechnungsbericht – A (4, A 1)

*Arbeiten mit SpanDraft*
25. In der Skizze arbeiten – A (9, A 1)
26. Projekte, Dateien und Fenster – A (5)
27. Wiederherstellung – A (5)
28. Einstellungen – A (4)

**Beispiele**
29. Einfeldträger – B
30. Kragarm – B
31. Abgesetzte Welle – B

**Probleme lösen**
32. Meldungen – R: Register aller nicht selbsterklärenden Meldungen mit Link auf die maßgebende Erklärung
33. Ergebnis unplausibel? – F: Prüfliste mit bestätigter Eingabe, Einheiten, Vorzeichen, Achse, Abschnitt, Steifigkeit, Gleichgewicht, Modellgrenzen
34. Probleme melden – A (4)

**Technische Dokumentation ↗** – externer Link

**Umfang:** Alle Themen liegen zwischen 4 und 9 veröffentlichten Einheiten. K3 und K6 sind damit überall erfüllt.

Die Startseite und ihr Funktionsregister bleiben wie in Entwurf C. Die Abschnitte der Startseite entsprechen der Situationsachse des Baums.

## 8 Vorlagen nach Themenart

- **Objekt (O)**
  1. ein Satz Zweck
  2. **Einheiten der Klasse A direkt danach**
  3. Wo in SpanDraft
  4. nicht offensichtliche Eingaben
  5. Wirkung im Modell
  6. Im Ergebnis erkennen
  7. Meldungen mit Ursache und Lösung
  8. Siehe auch und Hintergrund
- **Aufgabe (A):** Zweck, Voraussetzung, höchstens 5 Schritte, Ergebnis, Meldungen, Siehe auch.
- **Referenz (R):** eine Tabelle zum Überfliegen.
- **Beispiel (B):** was es zeigt · „In SpanDraft öffnen“ · Modell im Bild · Ergebnis lesen · zwei bis drei Experimente nach dem Muster „ändere X, beobachte Y“ · Links auf die Fachthemen.
- **Tutorial (T):** höchstens fünf Schritte. Es verweist auf die Themen und endet mit dem Übergang zum Beispiel (D18).

Für alle Arten gilt:
- **Kurzfassungen** (K5) bestehen aus einem Satz, der die Folge nennt, und einem Link auf die maßgebende Erklärung. Ein Beispiel: „Die Wegfeder hält den Balken längs starr (siehe Lager im Überblick).“
- **Das Ziel jeder Seite: 0 Pflichtsprünge.** Was man für die Aufgabe braucht, steht auf der Seite, als Erklärung oder als Kurzfassung.

## 9 Baumtest (Expertenprüfung, zweiter Durchlauf)

Die Aufgaben sind ohne den Zielbegriff formuliert. „Sprünge“ bezeichnet die Zahl der Pflichtsprünge, bis die Aufgabe erledigt ist.

| Nr. | Aufgabe | Ziel | Erfolg | Sprünge |
|---|---|---|---|---|
| T1 | Ein Lager soll am Ende des zweiten Abschnitts bleiben, auch wenn sich Abschnitte ändern. | Positionen an Abschnitten | indirekt über den Baum (erster Klick „Lager“, Kurzfassung mit Link); direkt über F1 `hold-at-segment-end` | 1 über den Baum · 0 über F1 |
| T2 | Ein Zweifeldträger soll ein Gelenk bekommen. | Gelenk | direkt | 0 |
| T3 | Die Meldung „nicht ausreichend gehalten“ erscheint. | Ausreichend gelagert | direkt über F1 oder das Register | 0 |
| T4 | Das Eigengewicht wird nicht berücksichtigt. | Eigengewicht (Kurzfassung „Dichte im Werkstoff ergänzen“) | direkt | 0 |
| T5 | Welches Vorzeichen hat eine nach unten wirkende Kraft? | Punktkraft | direkt | 0 |
| T6 | Profil mit I und W aus dem Tabellenbuch | Querschnitt | direkt | 0 |
| T7 | I-Profil hochkant oder flach | Biegeachse | direkt über Suchbegriffe | 0 |
| T8 | Ein Lager federnd abbilden | Lager im Überblick → Wegfeder oder Drehfeder | direkt | 0 |
| T9 | Was bedeuten θ⁻ und θ⁺? | Lagerreaktionen und Gelenkgrößen | direkt | 0 |
| T10 | Warum ist ein anderer Abschnitt maßgebend? | Biegespannung und Sicherheitsfaktor | direkt | 0 |
| T11 | Durchbiegung bei x = 1,2 m ablesen | Werte ablesen (Probe) | direkt | 0 |
| T12 | PDF für eine Abgabe erstellen | Berechnungsbericht | direkt | 0 |
| T13 | Nach einem Absturz die Arbeit zurückholen | Wiederherstellung | direkt | 0 |
| T14 | Längen in mm anzeigen | Einstellungen | direkt | 0 |
| T15 | Denselben Werkstoff in mehreren Projekten nutzen | Eigene Werkstoffe und Querschnitte | direkt | 0 |
| T16 | Zwei Projekte nebeneinander vergleichen | Projekte, Dateien und Fenster | direkt | 0 |
| T17 | Ist eine Längskraft oder Temperaturlast möglich? | Lasten im Überblick (Kurzfassung) | direkt | 0 |
| T18 | Elastische Bettung über die ganze Länge | Wegfeder (Kurzfassung „keine Bettung“) · Modellgrenzen | direkt | 0 |
| T19 | Eine Beschriftung verdeckt ein Symbol. | In der Skizze arbeiten | direkt | 0 |
| T20 | Ein Lager rastet nicht an der gewünschten Stelle ein. | In der Skizze arbeiten | direkt | 0 |
| T21 | Der Balken wirkt nicht maßstäblich. | In der Skizze arbeiten | indirekt, über Suchbegriffe | 0 |
| T22 | Das Kragarm-Beispiel öffnen | Startseite · Beispiele | direkt | 0 |
| T23 | Ein Abschnitt lässt sich nicht verkürzen; die Meldung nennt Objekte. | Länge und Abschnitte (Ursachentabelle) | direkt | 1 (Bezug lösen unter „Positionen“) |
| T24 | Im Bericht fehlt die letzte Änderung. | Berechnungsbericht (Klasse A) | indirekt, erster Klick vermutlich „Probleme lösen“; die Prüfliste führt hin | 0 |
| T25 | Nach der ersten Berechnung verstehen, wie das Modell reagiert | Einfeldträger | direkt über den Abschluss des Tutorials | 0 |

**Ergebnis:**
- 22 Aufgaben werden direkt gelöst, 3 indirekt (T1, T21, T24), keine endet in einer Sackgasse.
- Pflichtsprünge: höchstens 1 (T1 über den Baum, T23). Die Zielwerte aus 4.2 sind erfüllt.
- Gegenüber Fassung 1 sind die Pflichtsprünge bei der Wegfeder, bei der Längslast (T17) und bei der Bettung (T18) durch Kurzfassungen auf 0 gesunken.

## 10 F1 und Tooltips

- **Arbeitsteilung:** Der Tooltip sagt in ein bis zwei Sätzen, *was* das Element ist. Das Thema erklärt die Wirkung und die Regeln.
- **Zahl der Ziele und Zahl der Themen sind unabhängig.** Mehrere F1-Ziele dürfen auf dasselbe Thema führen, wenn jedes auf einem eigenen Anker landet.
- **Bedingung 1:** Ein F1-Anker beantwortet die Frage für sich, zum Beispiel mit einer Tabellenzeile und einem Satz, ohne Weiterlesen. Er liegt nie in einem zugeklappten Bereich.
- **Bedingung 2, Hervorhebung:** Das aufgerufene Ziel wird dezent hervorgehoben, über HTML-Anker und CSS `:target`, ohne JavaScript-Architektur.
  - Beispiel: F1 auf „Loslager“ hebt die Zeile „Loslager“ in der Vergleichstabelle von „Lager im Überblick“ hervor.
  - Voraussetzung ist, dass der Anker in der Offline-Hilfe ankommt. DEV-86 Schritt 3 verlangt, das mit dem Store-Paket in Edge und Chrome zu prüfen. Bis dahin ist es eine Annahme.
- **Prioritätsregel:**
  1. Eingabefeld unter der Maus oder mit Fokus
  2. dessen Eingabefenster
  3. Werkzeug
  4. Statusmeldung
  5. sonst die Startseite

24 Ziele, davon 12 bestehende (IDs bleiben) und 12 neue (fett):

| Thema | F1-Ziele |
|---|---|
| Lager im Überblick | `tool-fixed`, `tool-pinned`, `tool-roller` (jeweils die Tabellenzeile) |
| Wegfeder | `tool-translational-spring`, `spring-stiffness` |
| Drehfeder | `tool-rotational-spring`, `rotation-stiffness` |
| Gelenk | `tool-hinge` |
| Ausreichend gelagert | `status-missing-supports`, **`status-insufficient-supports`**, **`status-ill-conditioned`** |
| Punktkraft | `tool-point-force`, `force-sign` |
| Moment | **`tool-moment`** |
| Streckenlast | **`tool-distributed-load`** |
| Eigengewicht | **`tool-self-weight`** |
| Positionen an Abschnitten | **`hold-at-segment-end`** |
| Länge und Abschnitte | **`project-setup`** |
| Biegeachse | **`bending-axis`** |
| Querschnitt | **`section-definition`** |
| Werte ablesen (Probe) | **`tool-result-probe`** |
| Biegespannung und Sicherheitsfaktor | `safety-factor`, **`governing-segment`** |
| Berechnungsbericht | **`report`** |

## 11 Terminologie und Suchbegriffe

Gezählt in Hilfe DE, Oberfläche DE und technischer Dokumentation DE:

| Begriff | Hilfe | App | Website | Befund |
|---|---|---|---|---|
| Punktkraft / Einzelkraft | 11 / 6 | 2 / 0 | 0 / 45 | **Konflikt** |
| Moment / Einzelmoment | – / 9 | Moment, Punktmoment / 0 | 0 / 32 | **Konflikt** |
| Werkstoff / Material | 49 / 1 | 32 / 43 | 104 / 36 | **Konflikt in der App selbst:** „Materialbibliothek“, „Aktuelles Projektmaterial“, im Bericht „Material“ |
| Durchbiegung / Biegelinie | 14 / 1 | 4 / 0 | 41 / 15 | Biegelinie als Suchbegriff |
| Abschnitt / Querschnitt | – | – | – | Verwechslungsgefahr; Titel eindeutig formulieren |
| Probe | – | Werkzeugname | – | nicht selbsterklärend; Aufgabenformulierung im Titel |

**Offene Entscheidungen** (betreffen die App):
1. **„Einzelkraft“ und „Einzelmoment“ in der deutschen Oberfläche.** Das ist der Begriff der Statik und steht bereits auf der Website und in der Hilfe (DEV-61). Englisch bleibt „point force“ und „point moment“. Die Alternative, die technische Dokumentation umzuschreiben, betrifft 77 Stellen.
2. **Durchgängig „Werkstoff“ in der deutschen Oberfläche.**

**Suchbegriffe** stehen je Thema im Seitenkopf. Beispiele:
- Gelenk: Gerberträger, Momentengelenk
- Wegfeder: elastisches Lager, Federsteifigkeit, Bettung
- Biegeachse: starke Achse, schwache Achse, hochkant
- Ausreichend gelagert: statisch bestimmt, verschieblich, instabil
- Eigengewicht: Dichte, Eigenlast
- Streckenlast: Linienlast, Trapezlast

## 12 URL-Kompatibilität

| Heutige Seite | Neues Ziel | Vorgehen |
|---|---|---|
| `erste-schritte/erste-berechnung` | Erste Berechnung | Pfad bleibt |
| `erste-schritte/ueberblick` | Startseite | Weiterleitung auf der Website |
| `modell/koordinaten-einheiten` | Koordinaten und Vorzeichen | Pfad bleibt; der Teil zu den Einheiten wandert nach „Einstellungen“ |
| `modell/werkstoff-querschnitt` | Querschnitt (Anker zum Werkstoff → Werkstoff) | Weiterleitung |
| `modell/lager` | Lager im Überblick | Pfad bleibt |
| `modell/lasten` | Lasten im Überblick | Pfad bleibt |
| `ergebnisse/diagramme-reaktionen` | Diagramme und Extremwerte (Anker zu den Reaktionen → Lagerreaktionen) | Weiterleitung |
| `ergebnisse/spannung-sicherheit` | Biegespannung und Sicherheitsfaktor | Pfad bleibt |
| `hintergrund/modellannahmen` | Modellgrenzen | Pfad bleibt |
| `hintergrund/probleme` | Meldungen | Pfad bleibt |

Offline braucht es keine Weiterleitungen, weil F1 über `pages.json` aufgelöst wird. Auf der Website sind die Weiterleitungen in Astro einzurichten.

## 13 Folgen für Umsetzung und Pflege

- **Navigation:** Die Situationsachse (D16) kann auf zwei Wegen umgesetzt werden:
  - (a) **Nur über Reihenfolge und Zuordnungsregel.** Dabei bleibt `pages.json` flach, und die Startseite zeigt die Situationen. Das braucht keine Änderung am Build.
  - (b) **Mit echter Verschachtelung oder Zwischenüberschriften im Baum.** `pages.json` und `scripts/build-help.cs` kennen heute nur Gruppen mit flachen Seitenlisten, deshalb wären der Build und die Website (`src/help/config.mjs`) zu erweitern.
  - **Empfehlung:** (a) im Prototyp. Auf (b) erst umstellen, wenn der Nutzertest Orientierungsprobleme zeigt.
  - Die Website ist laut DEV-86 in jedem Fall von der festen Zahl von 11 Seiten zu lösen.
- **Beispiel-Regel im Build:** passt zu eigenen Beispielthemen; zusätzlich sind die Links von der Startseite zu erlauben.
- **Kurzfassungen:** Sie werden im Register (Anhang C) gepflegt. Textbausteine zum Einbinden kommen nur in Frage, wenn Zensical *und* die Website-Synchronisation sie beide auflösen. Das wird nicht vorausgesetzt.
- **Umfang, Neuschätzung:**
  - Veröffentlicht werden 168 Einheiten zu je ein bis drei Sätzen, dazu das Tutorial und drei Beispiele.
  - Die Schätzung „1,5- bis 2-fach“ aus Fassung 1 ist zurückgezogen.
  - Eine belastbare Zahl entsteht, wenn die Prototypseiten ausgearbeitet sind (Startseite, Lager im Überblick, Gelenk, Erste Berechnung): Sätze je Einheit gemessen und auf alle Themen hochgerechnet.
  - Der Umfang wird ab dann beobachtet. Das Ziel bleibt eine kompakte Hilfe.
- **Pflegeregel, als Vorschlag für AGENTS.md:** Wenn sich eine Funktion oder Meldung ändert, werden geprüft:
  - die Einheit im Inventar (Anhang A) und ihre Klasse,
  - die maßgebende Erklärung,
  - die Kurzfassungen (Anhang C),
  - der Eintrag im Register der Meldungen,
  - das F1-Ziel und der Screenshot.

## 14 Prüfung mit Nutzern, Risiken, offene Punkte

- **Baumtest mit Nutzern:**
  - Vor dem Schreiben aller Texte sollten 5–8 Studierende oder Ingenieure den Baum ohne Inhalte mit den 25 Aufgaben testen, zum Beispiel in Lyssna, Optimal Workshop oder als Papiertest.
  - Zielwert: mindestens 70 % direkter Erfolg bei kritischen Aufgaben.
  - Laut NN/g liegt der Median veröffentlichter Baumtests bei 62 %, und die fertige Seite erreicht meist mehr als der Baumtest.
- **Prüfung der Vermittlung:** Nach den Prototypseiten werden die Pflichtsprünge und die Zeit bis zur Antwort an echten Texten geprüft, nicht nur am Baum.
- **Beobachtungskandidaten:**
  - „In der Skizze arbeiten“ (9 Einheiten) kann teilen, wenn das Thema wächst.
  - „Probleme melden“ und „Einstellungen“ (je 4) können zusammengelegt werden, wenn die Texte dünn ausfallen.
- **Offene Entscheidungen:** die Begriffe in der App (Abschnitt 11) und die Abweichung D12.
- **Annahmen:**
  - Die Anker funktionieren offline mit `file://` (siehe DEV-86 Schritt 3).
  - „Am Abschnittsende halten“ erscheint nur an einer Abschnittsgrenze. Das ist aus Screenshots abgeleitet, noch nicht im Code geprüft.
  - Die Klassen sind eine Expertenbewertung. Sie werden beim Schreiben der Texte überprüft.
  - Die Namen der F1-IDs und Pfade sind Vorschläge.

## Anhang A – Informationseinheiten mit Klasse

Typen: B Begriff/Wirkung · R Regel · V Konvention · H Handlung · M Meldung · E Ergebnisdeutung. Die Klasse steht in Klammern. Nicht gezählt sind selbsterklärende Feldprüfungen.

| Thema | A+B (A) | Einheiten |
|---|---|---|
| Koordinaten und Vorzeichen | 5 (2) | V x von links (B) · V w, Kraft und Streckenlast positiv nach oben (A) · V θ und Moment positiv gegen den Uhrzeigersinn (A) · V Vorzeichen von V und M (B) · V Reaktionen (B) · B Koordinatenachse in der Skizze (C) |
| Modellgrenzen | 6 (1) | B eben, linear, statisch, in Nutzerbegriffen (B) · B keine Längslasten (B) · B keine Temperatur (B) · B keine Bettung (B) · B kein Schub, keine Stabilität (A) · B keine Dynamik (B) |
| Länge und Abschnitte | 6 (1) | B Länge = Summe der Abschnitte (B) · B je Abschnitt Werkstoff, Querschnitt, Achse (B) · H einfügen, duplizieren (C) · R mindestens ein Abschnitt, lückenlos (C) · M Länge schließt Objekte aus (B) · M kleiner als letzte Grenze (B) · M Länge folgt aus den Abschnitten (B) · M Änderung gesperrt, mit Ursachentabelle (A) |
| Positionen an Abschnitten | 8 (3) | B drei Bezugsarten (A) · H „Am Abschnittsende halten“ (B) · R Platzieren auf dem Abschnitt unter dem Zeiger (B) · R Verschieben behält den Bezug (B) · R gebundener Punkt wird beim Ziehen zu festem Abstand (A) · R Abschnittsänderung erhält Bezüge, Positionen wandern (A) · R Änderung scheitert vollständig (B) · M Abstand größer als Abschnitt (C) · M Änderung gesperrt, Kurzfassung (B) |
| Werkstoff | 5 (0) | B E und Festigkeit Pflicht (C) · B Re oder Rp0,2 (B) · B Dichte nur für Eigengewicht (B) · B Poissonzahl ohne Wirkung (B) · B Kategorie ohne Werte (B) · H suchen, filtern (C) · H definieren, anpassen (B) · M Festigkeitsart fehlt (C) · M Poissonzahl außerhalb des Bereichs (C) |
| Querschnitt | 9 (1) | B parametrisch oder Werte direkt (B) · B 8 Formen (B) · B berechnete Kennwerte (B) · B Radien (C) · B Vorschau y/z (C) · H Form ändern (C) · H Name automatisch (C) · M Geometrie ungültig (B) · B kein Norm- oder Herstellerkatalog (B) · B A, I, W je Achse (B) · B W⁺ = W⁻ = W (A) · B wann Werte direkt sinnvoll sind (B) · H Achsen festlegen (B) |
| Biegeachse | 5 (3) | B stark, schwach, gleichwertig (A) · R Auswahl Pflicht (C) · B Wirkung auf I und W (A) · B je Abschnitt (B) · V Achsen y/z (B) · E falsche Achse ohne Meldung (A) |
| Eigene Werkstoffe und Querschnitte | 8 (1) | B mitgelieferte schreibgeschützt (B) · B Projekt hält Kopie (A) · H speichern, ersetzen, umbenennen (B) · H Kopie (C) · H löschen, Projekte bleiben (B) · R Name eindeutig (C) · B gemeinsam für alle Fenster (B) · M Speichern fehlgeschlagen (B) · M nicht verfügbar (B) · M Eintrag fehlt (B) |
| Lager im Überblick | 8 (1) | B Freiheitsgrade (B) · B Einspannung, Fest- und Loslager (A) · B Vergleich mit Federn (B) · R ein Lager je Position (B) · B Federn axial starr (B) · H setzen, ändern (C) · R Einspannung an beiden Enden (B) · M Lager vorhanden (B) · E Reaktionen (B) |
| Wegfeder | 6 (1) | B w elastisch, u starr (B) · V k in N/m (A) · E R = −k·w (B) · R Rx = 0 (B) · R Paar mit Drehfeder (B) · B weich oder steif, keine Bettung (B) |
| Drehfeder | 7 (1) | B θ elastisch (B) · V kθ in N·m/rad (A) · H „Starr in w“ (B) · R Paar mit Wegfeder (B) · R kein Gelenk (B) · E Reaktionsmoment (B) · B Grenzfälle (B) |
| Gelenk | 6 (1) | B M = 0, θ springt, w stetig (B) · R streng im Inneren (C) · R nicht an Einspannung, Drehfeder, Moment, zweitem Gelenk (B) · R erlaubte Orte (B) · R braucht weitere Bindung, Kurzfassung (A) · E Knick in w, M = 0 (B) · M Lager oder Moment am Gelenk (B) · E Link Gelenkgrößen (C) |
| Ausreichend gelagert | 9 (5) | B Bedingungen (A) · B typische Kombinationen (B) · R Gelenk braucht weitere Bindung (A) · R Querbindungen an verschiedenen Positionen (B) · M Lagerung fehlt (B) · M nicht ausreichend gehalten, mit Ursachentabelle (A) · M mit Gelenken (A) · M numerisch nicht verlässlich, mit Ursachentabelle (A) · B Muster (B) |
| Lasten im Überblick | 5 (0) | B Vergleich (B) · V Vorzeichen, Kurzfassung (B) · R Überlagerung zulässig (B) · B nicht vorhandene Lastarten (B) · B gruppierte Symbole (B) · H Abschnittsbezug, Link (C) |
| Punktkraft | 5 (1) | B Querkraft an x (B) · V positiv nach oben (A) · H Richtungsknopf (B) · E Sprung in V (B) · R an Lager und Gelenk erlaubt (B) |
| Moment | 5 (1) | B Einzelmoment (B) · V positiv gegen den Uhrzeigersinn (A) · H Richtung (B) · R nicht am Gelenk (B) · E Sprung in M (B) |
| Streckenlast | 6 (1) | B linear (B) · V Vorzeichen (A) · R Bereich (C) · R Null und Vorzeichenwechsel (B) · H Endwert folgt Anfang (B) · H Endpunkte ziehen (C) · R Abschnittsbezug der Endpunkte (B) · E V linear, M quadratisch (B) |
| Eigengewicht | 7 (2) | B q = −ρ·A·g je Abschnitt (B) · R Dichte in jedem Abschnitt (A) · R g reserviert (B) · H Anzeige aus, Last bleibt (A) · H deaktivieren (B) · M Dichte fehlt (B) · M Namenskonflikt (B) |
| Diagramme und Extremwerte | 5 (0) | B w, V, M (B) · E Sprung links/rechts (B) · E Knicke (C) · E Extremwertmarken (B) · E maximale Werte als Kennwerte (B) · B Skalierung (C) · B nur bestätigte Eingaben, Kurzfassung (B) |
| Werte ablesen (Probe) | 4 (1) | H aktivieren (B) · H fixieren (B) · E Werte an x (B) · E Seite am Sprung (A) · R nur mit Ergebnis (C) |
| Lagerreaktionen und Gelenkgrößen | 5 (1) | B Tabelle (C) · V Vorzeichen (A) · R freie Richtung ohne Eintrag (B) · R Federn Rx = 0 (B) · E θ⁻, θ⁺, V (B) · B Gleichgewichtskontrolle (B) |
| Biegespannung und Sicherheitsfaktor | 7 (3) | B σ = M/W (B) · B Randfasern (B) · B S aus Festigkeit und σ (A) · B Re oder Rp0,2 (B) · R maßgebender Abschnitt = kleinstes S (A) · B je Abschnitt (B) · R was nicht bewertet wird (A) |
| Berechnungsbericht | 4 (1) | B bestätigter Stand wird eingefroren (A) · B Inhalt (B) · H Vorschau, Zoom (C) · H PDF (B) · H Drucken (C) · R Ziel .pdf (C) · B Werkstoffnotizen nicht enthalten (B) |
| In der Skizze arbeiten | 9 (1) | H setzen (B) · H auswählen, Eingabefenster (B) · H ziehen und fangen (B) · H löschen (C) · H Rückgängig, auch Metadaten (B) · H Beschriftungen (B) · B schematisch (B) · B Entwurf gegenüber bestätigter Eingabe, maßgebend (A) · B ≈ gerundet (B) · B Konflikte (B) |
| Projekte, Dateien und Fenster | 5 (0) | H neu, öffnen, zuletzt (C) · B ein Fenster je Projekt (B) · H speichern (C) · H schließen (C) · B Projektangaben (B) · M neuere Version (B) · M in Verwendung (B) · M nur lokal (B) · M Datei fehlt (C) |
| Wiederherstellung | 5 (0) | B wann gesichert (B) · B vier Arten (B) · H ansehen, alle wiederherstellen (B) · H nicht lesbare verwerfen (B) · M Hinweis beim Start (C) · M erneut sichern (B) |
| Einstellungen | 4 (0) | B Einheiten je Größe (B) · B metrisch oder US (B) · B Rundung, gerechnet voll (B) · R Neustart für Sprache (C) · B gilt für alle Fenster (B) · M Speichern fehlgeschlagen (C) |
| Probleme melden | 4 (0) | H Diagnose kopieren (B) · B Version, Über (C) · B Store- und klassische Version (B) · M Datenordner (B) · M Instanz antwortet nicht (B) |

**Summe:** 205 Einheiten, davon 168 veröffentlicht (33 A, 135 B) und 37 Klasse C.

## Anhang B – Meldungen und ihre maßgebende Erklärung

| Meldung (gekürzt) | maßgebend in |
|---|---|
| Ergänze eine Lagerung … | Ausreichend gelagert |
| nicht ausreichend gehalten · … Lagerung und die Gelenke … | Ausreichend gelagert, **Ursachentabelle** (Lager fehlt oder liegt falsch → Lager im Überblick; zu viele Gelenke → Gelenk) |
| kein numerisch verlässliches Ergebnis … | Ausreichend gelagert, **Ursachentabelle** (sehr weiche oder steife Feder → Wegfeder oder Drehfeder; Lager sehr dicht beieinander → Lager im Überblick) |
| Berechnung konnte nicht abgeschlossen werden | Ergebnis unplausibel? |
| An dieser Position ist bereits ein Lager | Lager im Überblick |
| Gelenk: bereits vorhanden · im Inneren · an Einspannung · an Drehfeder · an Moment · Lager am Gelenk | Gelenk |
| An einem Gelenk kann kein Moment wirken | Moment (Kurzfassung) → maßgebend Gelenk |
| Eigengewicht: keine Dichte · Bezeichnung g | Eigengewicht |
| Länge schließt Objekte aus · größer als letzte Grenze · Summe der Abschnittslängen | Länge und Abschnitte |
| Änderung nicht möglich, weil sonst … ungültig | Länge und Abschnitte, **Ursachentabelle** (gebundene Position → Positionen an Abschnitten; Streckenlast ohne positive Länge → Streckenlast) |
| Abstand höchstens so groß wie der Abschnitt | Positionen an Abschnitten |
| Bereich 0 ≤ Start X < Ende X ≤ L | Streckenlast |
| Datei neuere Version · in Verwendung · nur lokal | Projekte, Dateien und Fenster |
| Bibliothek speichern oder laden fehlgeschlagen · Eintrag fehlt · Katalog nicht geladen | Eigene Werkstoffe und Querschnitte |
| Querschnitt ungültig · Radius · Steg, Flansch | Querschnitt |
| Achse für die Berechnung wählen | Biegeachse |
| Einstellungen nicht gespeichert | Einstellungen |
| Wiederherstellung nicht abgeschlossen · erneut sichern | Wiederherstellung |
| Datenordner nicht bestimmbar · Instanz antwortet nicht | Probleme melden |

## Anhang C – Register der Kurzfassungen

| Regel | maßgebend in | Kurzfassung in |
|---|---|---|
| Vorzeichen von Kräften, Lasten, Momenten | Koordinaten und Vorzeichen | Punktkraft, Moment, Streckenlast, Lasten im Überblick, Lagerreaktionen |
| Federn sind axial starr | Lager im Überblick | Wegfeder, Drehfeder, Lagerreaktionen |
| Jedes Gelenk braucht eine weitere Bindung | Ausreichend gelagert | Gelenk |
| Ergebnisse und Bericht gelten nur für bestätigte Eingaben | In der Skizze arbeiten | Diagramme und Extremwerte, Berechnungsbericht, Ergebnis unplausibel? |
| Dichte nur für das Eigengewicht | Eigengewicht | Werkstoff |
| Positionen folgen Abschnittsänderungen | Positionen an Abschnitten | Länge und Abschnitte, Lager im Überblick, Lasten im Überblick |
| Keine Längslasten, keine Temperatur, keine Bettung | Modellgrenzen | Lasten im Überblick, Wegfeder |
| Sicherheitsfaktor bewertet nicht Schub, Stabilität, Ermüdung, Norm | Biegespannung und Sicherheitsfaktor | Modellgrenzen |
| Projekt hält eine Kopie des Bibliothekseintrags | Eigene Werkstoffe und Querschnitte | Werkstoff, Querschnitt |
| Anzeige gerundet, gerechnet wird voll | Einstellungen | In der Skizze arbeiten (≈) |

## Quellen

- Mark Baker: *Every Page is Page One*, XML Press 2013 – [Verlag](https://xmlpress.net/publications/eppo/) · [Merkmale eines EPPO-Themas](https://everypageispageone.com/2011/09/17/characteristics-of-eppo-topics-establish-context/)
- [ISO/IEC/IEEE 26514:2022 – Design and development of information for users](https://www.iso.org/standard/77451.html)
- Minimalismus: [Übersicht](https://en.wikipedia.org/wiki/Minimalism_(technical_communication)) · [Williams/Farkas: Minimalism Reconsidered](https://faculty.washington.edu/farkas/dfpubs/Williams-Farkas-MinimalismReconsidered.pdf)
- Baumtest: [NN/g – Tree Testing](https://www.nngroup.com/articles/tree-testing/) · [NN/g – Interpreting Tree Test Results](https://www.nngroup.com/articles/interpreting-tree-test-results/)
- [Diátaxis](https://www.diataxis.fr/start-here/), als Vergleich der Textarten
- Projekt: DEV-86; `docs/DOMAIN.md`, `docs/DESKTOP.md`, `docs/ENGINEERING.md`; `src/SpanDraft.Core/Validation/ValidationError.cs`; `src/SpanDraft.Desktop/State/AnalysisPresentationState.cs`; `Resources/Strings.de.resx`; `Controls/ContextHelp.cs`; `help/pages.json`; `help/docs/de`; Website `src/content/technical/de`
