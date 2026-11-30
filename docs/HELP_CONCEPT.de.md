# SpanDraft-Hilfe – Konzept der Informationsarchitektur

Stand: 30.11.2026 · Bezug: DEV-86 · Ausgangsidee: themenbasierte Hilfe (Gespräch vom 30.11.)
Gestaltungsentwürfe: `output/help-design-drafts/` (lokal, nicht versioniert; Pfad in DEV-86 dokumentiert)

## 1 Kurzfassung

- **Ergebnis:**
  - 35 Themen in acht Gruppen, dazu die Startseite.
  - Jedes Thema behandelt einen fachlichen Gegenstand oder eine Aufgabe und ist für sich verständlich.
  - Grundlage sind ein Inventar von rund 200 Informationseinheiten aus Code, Meldungen, Domänenregeln und heutiger Hilfe sowie neun ausdrückliche Kriterien. Ein Szenario-Baumtest mit 22 Aufgaben hat die Struktur geprüft.
- **Änderungen gegenüber der Ausgangsidee, jeweils mit Begründung in Abschnitt 6:**
  - Das Gelenk bleibt ein eigenes Thema, steht aber in der Gruppe **„Lager und Gelenke“**, nicht beim Balken. Lager und Gelenke sind beide Bindungen, äußere und innere, und der Baumtest zeigt, dass man das Gelenk dort sucht. In die Lager-Tabelle wird es nicht gepresst.
  - **„So arbeitet SpanDraft“ entfällt.** Der Inhalt doppelt sich mit der Startseite und gehört sonst zu „In der Skizze arbeiten“.
  - **„Lasten im Überblick“ kommt hinzu.** Es hat eigenen Inhalt: Vergleich der Lastarten, Überlagerung und nicht vorhandene Lastarten. Im Baumtest fehlte es.
  - **Biegeachse und direkte Eingabe von A, I und W werden eigene Themen.** Eine falsche Achse ergibt ein falsches Ergebnis ohne jede Meldung. DEV-86 nennt die Biegeachse ausdrücklich als F1-Ziel.
  - **Meldungen werden dort erklärt, wo sie auftreten.** Das Thema „Meldungen“ ist nur ein Register.
- **Offen sind zwei Begriffsentscheidungen** in der App: „Punktkraft“ oder „Einzelkraft“, „Material“ oder „Werkstoff“ (Abschnitt 11). Die Struktur selbst steht.
- **Nicht belegt:** Der Baumtest ist eine Expertenprüfung, keine Messung mit echten Nutzern. Abschnitt 14 empfiehlt einen kurzen Test mit Studierenden, bevor alle Texte geschrieben werden.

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
- **F1:** zunächst 20–25 Ziele, nämlich Werkzeuge, kritische Eingaben (Lastvorzeichen, Biegeachse, Federsteifigkeit), Sicherheitsfaktor, maßgebender Abschnitt und Statusmeldungen zu Lagerung und Stabilität.
- **Begriffe:** DE/EN-Terminologie einheitlich in App, Hilfe und technischer Dokumentation. Für Bedienbegriffe gilt die Bezeichnung in der Oberfläche als Referenz. Suchbegriffe und Synonyme sind vorzusehen.
- **Beispiele:**
  - Die drei Beispiele bleiben erhalten.
  - Sie sind auf der Startseite zu finden, in passende Artikel eingebunden und lassen sich direkt öffnen.
  - Ergänzt werden sie durch Experimente, ohne ausführliche Handrechnung.
- **URLs:** Online-URLs und Anker sollen möglichst erhalten bleiben, sonst sind Weiterleitungen vorzusehen.

Aus dem Gespräch:
- Die Hilfe ist auf die Anwendung ausgerichtet und erklärt die Wirkung im Modell.
- Seiten sind kurz und logisch, ohne Sammelseiten und ohne künstliche Zerstückelung.
- F1 landet auf einer Seite, die man nicht durchscrollen muss.
- Die Ordnung folgt der Fachlogik, nicht der Werkzeugleiste.

## 3 Methodik

Ich bin so vorgegangen, wie Informationsarchitekten Benutzerhilfen aufbauen. Jeder Schritt hat ein prüfbares Ergebnis:

| Schritt | Methode und Werkzeug | Ergebnis |
|---|---|---|
| 1 Nutzungssituationen | Aufgabenanalyse: Wie kommt jemand in die Hilfe? Über F1, eine Statusmeldung, die Suche, die Startseite oder einen Lernpfad. | Szenarien für den Baumtest (Abschnitt 9) |
| 2 Belegsammlung | Inhaltsinventar aus Primärquellen: Domänenregeln (`docs/DOMAIN.md`, `DESKTOP.md`), 13 Validierungscodes, 6 Analysezustände, 81 Meldungen der Oberfläche, F1-Themen, 11 heutige Seiten, 17 technische Artikel | Rohinventar |
| 3 Informationseinheiten | Jeder Gegenstand wird in Einheiten zerlegt: Begriff/Wirkung, Regel, Konvention, nicht offensichtliche Handlung, Meldung, Ergebnisdeutung. Was Oberfläche oder Tooltip bereits selbst erklären, zählt nicht. | Anhang A, rund 200 Einheiten |
| 4 Themen schneiden | Kriterien K1–K9 (Abschnitt 4) auf jeden Grenzfall anwenden. Grundlage: Themen nach *Every Page is Page One* (eigenständig, ein Zweck, stellt den Kontext her, verlinkt) und Themenarten nach DITA | Entscheidungen (Abschnitt 6), Struktur (Abschnitt 7) |
| 5 Fehlerinformation einordnen | Minimalismus (Carroll, van der Meij): Fehlerinformation steht dort, wo der Fehler auftritt, und ist zusätzlich über ein Register auffindbar | Zuordnung der Meldungen zu Themen (Anhang B) |
| 6 Auffindbarkeit prüfen | Baumtest: 22 Aufgaben, formuliert ohne den Zielbegriff. Bewertet werden erster Klick, direkter oder indirekter Erfolg und Mehrdeutigkeiten | Befunde und Korrekturen (Abschnitt 9) |
| 7 Kontexthilfe | Zuordnung jedes Bedienelements mit F1 zu genau einem Thema, mit Prioritätsregel | Abschnitt 10 |
| 8 Terminologie | Begriffe in App, Hilfe und Website gegeneinander gezählt; Synonyme für die Suche | Abschnitt 11 |
| 9 Folgen | Folgen für URLs, Build, Pflege und Aufwand | Abschnitte 12 und 13 |

Bezugsrahmen ist ISO/IEC/IEEE 26514:2022, Gestaltung und Entwicklung von Benutzerinformation. Die Norm legt fest, dass Struktur, Inhalt und Format der Benutzerinformation gezielt gestaltet und über den Lebenszyklus gepflegt werden.

## 4 Kriterien

| Nr. | Kriterium | Anwendung |
|---|---|---|
| K1 | **Fachliche Einheit:** Was man zusammen verstehen muss, um eine Entscheidung zu treffen, steht zusammen. Was unabhängig verständlich ist, wird getrennt. | Wichtigstes Schnittkriterium |
| K2 | **Eigener Einstieg:** eigenes Werkzeug, eigenes F1-Ziel, eigene typische Suchfrage oder eigene Situation wie „nach einem Absturz“ | Nur ein Grund für ein eigenes Thema, wenn K3 erfüllt ist; sonst ein Anker oben in einem anderen Thema |
| K3 | **Tragfähigkeit:** mindestens 4 nicht offensichtliche Informationseinheiten | Darunter wird der Inhalt ein Abschnitt eines anderen Themas |
| K4 | **Fehlerkosten:** Eine Eingabe, deren Fehler ein falsches Ergebnis *ohne* Meldung erzeugt, steht prominent und bekommt F1. Beispiele: Vorzeichen, Biegeachse, Steifigkeit, Dichte. | Kann ein eigenes Thema begründen |
| K5 | **Eine Quelle:** Jede Regel steht an genau einer Stelle, andere verlinken. Erlaubt ist ein Satz Kontext, etwa „Positive Kräfte zeigen nach oben“ auf der Seite „Punktkraft“. Die Definition der Regel steht trotzdem nur einmal. | Verhindert, dass Inhalte auseinanderlaufen |
| K6 | **Obergrenze:** ab etwa 10 Einheiten, oder wenn mehrere Themenarten gemischt sind, wird nach K1 geteilt | Verhindert Sammelseiten |
| K7 | **Fachlogik vor Oberfläche:** Der Baum folgt dem Modell der Nutzer. Wo das Element in der Oberfläche liegt, steht im Thema unter „Wo in SpanDraft“. | Verhindert Kapitel nach Werkzeugleiste |
| K8 | **Pflegeaufwand:** Jedes Thema kostet DE, EN und Screenshots. Ein Thema, das nur den Tooltip wiederholt, entfällt. | Verhindert Aufblähen |
| K9 | **Benennung:** Der Titel nutzt den Begriff der Oberfläche. Ist dieser unbekannt, kommt eine Aufgabenformulierung hinzu, etwa „Werte ablesen (Probe)“. Mechanische Synonyme gehören in die Suchbegriffe. | Auffindbarkeit |

## 5 Befunde aus der Analyse

1. **Fehlerinformation ist der unterschätzte Inhalt.**
   - 38 der 81 Meldungen sind nicht selbsterklärend (Anhang B).
   - Allein zum Gelenk gibt es 7 Meldungen, zur ausreichenden Lagerung 4, zum Eigengewicht 4, zu den Abschnitten 4.
   - Heute stehen sie gesammelt auf einer Problemseite. Nach dem Minimalismus gehören sie in das Thema, in dem sie auftreten.
2. **Positionsbezüge sind unterschätzt.**
   - Es gibt drei Bezugsarten, fünf Regeln für Platzieren, Verschieben und das Ändern von Abschnitten sowie eine Sperre, die betroffene Objekte nennt.
   - Das sind 9 Einheiten. Heute stehen dazu ein bis zwei Sätze in der Hilfe.
3. **Kritische Eingaben ohne Meldung:**
   - Biegeachse (starke oder schwache Achse),
   - Vorzeichen von Kräften und Momenten,
   - Federsteifigkeit (sehr weiche oder sehr steife Federn),
   - fehlende Dichte (Eigengewicht wird nicht berücksichtigt; das hat eine Meldung).

   Diese Stellen brauchen F1 und eine prominente Position im Thema.
4. **Doppelungen:**
   - „SpanDraft kennenlernen“ wiederholt die Startseite.
   - Die Vorzeichen stehen heute in drei Seiten.
   - Die Problemseite wiederholt Regeln aus den Fachseiten.
5. **Lücken nach DEV-86:**
   - Fensterverwaltung: ein Fenster je Projekt, kein zweites Fenster für dasselbe Projekt.
   - Bibliotheken: Projektkopie gegenüber Bibliothekseintrag, gemeinsam genutzt von allen Fenstern.
   - Bericht: friert den bestätigten Stand ein.
   - Probe.
   - Schematische Skizze: nicht maßstäblich, deshalb typisch für Verwirrung.
   - Einstellungen: gerundete Anzeige, gerechnet wird mit vollen Werten.
6. **Die Oberfläche erklärt viel selbst.** Pflichtfelder, „positiven Wert eingeben“ und die Lagertooltips sind selbsterklärend. Die Hilfe muss sie nicht wiederholen (K8). Das hält die Themen kurz.

## 6 Entscheidungen zu Grenzfällen

| Fall | Optionen | Entscheidung | Begründung |
|---|---|---|---|
| D1 Gelenk | (a) in der Lager-Tabelle · (b) Gruppe Balken · (c) eigenes Thema in der Gruppe „Lager und Gelenke“ | **(c)** | Das Gelenk ist kein Lager (K1), also eigenes Thema ohne Platz in der Lager-Tabelle. Lager und Gelenke sind aber beide Bindungen, äußere und innere, und erst zusammen entscheiden sie über die ausreichende Lagerung. So ordnet es auch die Statik-Grundlehre über das Abzählkriterium. Im Baumtest (T2) führt (b) beim ersten Klick fehl. |
| D2 Weg- und Drehfeder | ein Thema „Federlager“ oder zwei Themen | **zwei** | Eigene Werkzeuge (DEV-72) und eigene F1-Ziele (K2). Jede Feder hat genug Inhalt (K3: 6 und 7 Einheiten). Wer F1 auf die Wegfeder drückt, braucht die Drehfeder nicht (K1). Gemeinsames wie die axiale Starrheit steht einmal in „Lager im Überblick“ (K5). |
| D3 Einspannung, Fest- und Loslager | je ein Thema oder ein gemeinsames | **gemeinsam in „Lager im Überblick“** | Man versteht sie im Vergleich (K1). Einzeln hätte jedes nur 2–3 Einheiten (K3). Die Federn stehen als Zeilen in der Vergleichstabelle und verlinken auf ihre Themen. |
| D4 Ausreichende Lagerung | Abschnitt von Lager oder eigenes Thema | **eigenes Thema** | Betrifft Lager und Gelenke (K5), hat drei Statusmeldungen mit F1 (K2), 9 Einheiten (K3) und die Meldung „numerisch nicht verlässlich“. |
| D5 Lasten | nur die vier Einzelthemen oder zusätzlich eine Übersicht | **Übersicht plus vier Themen** | Die Übersicht hat eigenen Inhalt (K3: Vergleich, Überlagerung, gruppierte Symbole, *nicht* vorhandene Lastarten wie Längslast, Temperatur und Lastfälle). Ohne sie scheitert T17 im Baumtest. Kraft und Moment bleiben getrennt, weil jede eigene Vorzeichen, Ergebniswirkung und F1 hat. |
| D6 Biegeachse | Abschnitt in „Querschnitt“ oder eigenes Thema | **eigenes Thema** | K4: Eine falsche Achse gibt keine Meldung, und das Ergebnis kann um ein Vielfaches abweichen. DEV-86 verlangt F1. Mit 6 Einheiten ist K3 erfüllt. Ohne die Trennung hätte „Querschnitt“ rund 14 Einheiten (K6). |
| D7 Direkte Eingabe von A, I, W | Abschnitt in „Querschnitt“ oder eigenes Thema | **eigenes Thema** (Kandidat zum Zusammenlegen) | Eigene Situation: Werte aus dem Tabellenbuch (K2). Eigene Regeln, etwa W⁺ und W⁻ beide gleich W, und keine Vorschau. Mit 5 Einheiten liegt das knapp über K3, siehe Abschnitt 14. |
| D8 Bibliotheken | je eine bei Werkstoff und Querschnitt oder ein gemeinsames Thema | **ein Thema** „Eigene Werkstoffe und Querschnitte“ | Dieselben Regeln (K1, K5): Projektkopie, Löschen ändert keine Projekte, gemeinsam genutzt von allen Fenstern, gleiche Fehlerfälle. |
| D9 „So arbeitet SpanDraft“ | behalten oder auflösen | **auflösen** | Die Bereiche des Fensters erklärt die Startseite. Die Prinzipien, etwa dass nur bestätigte Eingaben gerechnet werden und die Skizze schematisch ist, gehören zu „In der Skizze arbeiten“ (K5). Übrig blieben weniger als 4 Einheiten (K3). |
| D10 Kennwerte | eigenes Thema oder aufteilen | **aufteilen** | Maximale Durchbiegung und maßgebendes Moment sind Extremwerte der Diagramme und gehören in „Diagramme und Extremwerte“ (K1). Der maßgebende Abschnitt ist laut Code der Abschnitt mit dem kleinsten Sicherheitsfaktor und gehört zu diesem (K1). |
| D11 Gelenkgrößen | im Thema „Gelenk“ oder bei den Ergebnissen | **bei den Ergebnissen** als „Lagerreaktionen und Gelenkgrößen“, das Gelenk verlinkt | Fachlich zusammengehörig: Ergebnisse an äußeren und inneren Bindungen. Wer in der Projektübersicht nachschlägt, sucht unter Ergebnisse (T9). |
| D12 Beispiele | in Fachthemen einbetten (Wortlaut DEV-86) oder eigene Themen | **eigene Themen**, verlinkt aus den passenden Fachthemen und der Startseite | Eingebettet würden die Fachthemen lang (K6) und die Beispiele wären nur über ein Fachthema zu finden. Die Absicht von DEV-86 bleibt erfüllt: auffindbar, angebunden, ohne doppelte Beschreibung. Statt einer Handrechnung gibt es Experimente. **Das ist eine bewusste Abweichung vom Wortlaut.** |
| D13 Meldungen | gesammelt auf einer Problemseite oder im jeweiligen Thema | **im jeweiligen Thema**, „Meldungen“ als Register mit Links | Minimalismus: Fehlerinformation dort, wo der Fehler auftritt, und über ein Register mit den Wortlauten auffindbar. |
| D14 Probe | Abschnitt in „Diagramme“ oder eigenes Thema | **eigenes Thema** „Werte ablesen (Probe)“ | Eigenes Werkzeug und F1 (K2), 5 Einheiten (K3). Der Begriff „Probe“ ist nicht selbsterklärend, deshalb die Aufgabe im Titel (K9). |

## 7 Struktur

Themenarten: **O** Objekt (was es in SpanDraft ist, Eingaben, Regeln, Ergebnis, Meldungen) · **A** Aufgabe · **R** Referenz · **T** Tutorial · **B** Beispiel · **F** Fehlersuche. Die Zahl in Klammern ist die Anzahl der Informationseinheiten aus Anhang A.

**Startseite** – Programmfenster mit Beschriftungen, Einstieg, Funktionsregister, Beispiele (Entwurf C)

**Erste Schritte**
1. Erste Berechnung – T
2. Koordinaten und Vorzeichen – R (6)

**Balken**
3. Länge und Abschnitte – O (8)
4. Positionen an Abschnitten – O (9)
5. Werkstoff – O (9)
6. Querschnitt – O (8)
7. Querschnittswerte direkt eingeben – A (5)
8. Biegeachse – O (6)
9. Eigene Werkstoffe und Querschnitte – A (10)

**Lager und Gelenke**
10. Lager im Überblick – O (9): Freiheitsgrade, Vergleichstabelle mit Symbolen, Einspannung, Fest- und Loslager
11. Wegfeder – O (6)
12. Drehfeder – O (7)
13. Gelenk – O (8)
14. Ausreichend gelagert – O (9)

**Lasten**
15. Lasten im Überblick – O (6)
16. Punktkraft – O (5)
17. Moment – O (5)
18. Streckenlast – O (8)
19. Eigengewicht – O (7)

**Ergebnisse und Bericht**
20. Diagramme und Extremwerte – O (7)
21. Werte ablesen (Probe) – A (5)
22. Lagerreaktionen und Gelenkgrößen – O (6)
23. Biegespannung und Sicherheitsfaktor – O (7)
24. Berechnungsbericht – A (7)

**Arbeiten mit SpanDraft**
25. In der Skizze arbeiten – A (10)
26. Projekte, Dateien und Fenster – A (9)
27. Wiederherstellung – A (6)
28. Einstellungen – A (6)

**Berechnungsbeispiele**
29. Einfeldträger – B
30. Kragarm – B
31. Abgesetzte Welle – B

**Hilfe bei Problemen**
32. Meldungen – R: Register aller nicht selbsterklärenden Meldungen
33. Ergebnis unplausibel? – F: Prüfliste mit Einheiten, Vorzeichen, Achse, Abschnitt, Steifigkeit, Gleichgewicht, Modellgrenzen
34. Modellgrenzen – O (6)
35. Probleme melden – A (5): Diagnose, Version, Store- und klassische Version

**Technische Dokumentation ↗** – externer Link

Die Startseite und ihr Funktionsregister bleiben wie in Entwurf C. Das Register springt jetzt direkt auf Themen statt auf Anker in langen Seiten.

## 8 Vorlagen nach Themenart

- **Objekt (O)**
  1. ein Satz Zweck
  2. Wo in SpanDraft
  3. nur die nicht offensichtlichen Eingaben
  4. Wirkung im Modell, also Regeln, erlaubt und nicht erlaubt
  5. Im Ergebnis erkennen
  6. Meldungen, die hier auftreten, jeweils mit Ursache und Lösung
  7. Siehe auch und Hintergrund mit dem technischen Artikel

  Kritische Eingaben (K4) stehen direkt nach dem Zweck.
- **Aufgabe (A):** Zweck, Voraussetzung, Schritte (höchstens 5), Ergebnis, Meldungen, Siehe auch.
- **Referenz (R):** eine Tabelle, die man scannen kann, keine Erzählung.
- **Beispiel (B):**
  1. was das Beispiel zeigt
  2. „In SpanDraft öffnen“
  3. Modell im Bild
  4. Ergebnis lesen
  5. zwei bis drei Experimente nach dem Muster „ändere X, beobachte Y“
  6. Links auf die Fachthemen
- **Tutorial (T):** ein durchgehender Ablauf in höchstens fünf Schritten. Er verweist auf die Themen und erklärt nichts doppelt.

Jede Seite beginnt so, dass sie ohne Vorwissen aus anderen Seiten verständlich ist. Das ist der Grundsatz „Every Page is Page One“.

## 9 Baumtest (Expertenprüfung)

Die Aufgaben sind ohne den Zielbegriff formuliert. Bewertet wird gegen die Struktur in Abschnitt 7. Vor den Korrekturen D1, D5, D11 und D14 schlugen T2, T9, T11 und T17 fehl oder waren mehrdeutig.

| Nr. | Aufgabe | Ziel | Ergebnis |
|---|---|---|---|
| T1 | Ein Lager soll am Ende des zweiten Abschnitts bleiben, auch wenn sich Abschnitte ändern. | Balken › Positionen an Abschnitten | **indirekt**, erster Klick vermutlich bei „Lager“. Korrektur: Link in „Lager im Überblick“ und F1 `hold-at-segment-end` |
| T2 | Ein Zweifeldträger soll ein Gelenk bekommen (Gerberträger). | Lager und Gelenke › Gelenk | direkt (vorher bei „Balken“: Fehlklick) |
| T3 | Die Meldung „nicht ausreichend gehalten“ erscheint. | Ausreichend gelagert | direkt über F1 oder das Register „Meldungen“ |
| T4 | Das Eigengewicht wird nicht berücksichtigt. | Lasten › Eigengewicht | direkt |
| T5 | Welches Vorzeichen hat eine nach unten wirkende Kraft? | Punktkraft · Koordinaten und Vorzeichen | direkt |
| T6 | Profil mit I und W aus dem Tabellenbuch | Querschnittswerte direkt eingeben | direkt, der Titel muss „A, I, W“ sichtbar machen |
| T7 | I-Profil hochkant oder flach | Biegeachse | direkt; Suchbegriffe „starke Achse, schwache Achse, hochkant“ nötig |
| T8 | Ein Lager federnd abbilden | Wegfeder · Drehfeder | direkt |
| T9 | Was bedeuten θ⁻ und θ⁺ in der Übersicht? | Lagerreaktionen und Gelenkgrößen | direkt (vorher nur über „Gelenk“) |
| T10 | Warum ist ein anderer Abschnitt maßgebend? | Biegespannung und Sicherheitsfaktor | direkt |
| T11 | Durchbiegung bei x = 1,2 m ablesen | Werte ablesen (Probe) | direkt (mit dem Titel „Probe“ allein mehrdeutig) |
| T12 | PDF für eine Abgabe erstellen | Berechnungsbericht | direkt, der Gruppentitel nennt „Bericht“ |
| T13 | Nach einem Absturz die Arbeit zurückholen | Wiederherstellung | direkt |
| T14 | Längen in mm statt m anzeigen | Einstellungen | direkt |
| T15 | Denselben Werkstoff in mehreren Projekten nutzen | Eigene Werkstoffe und Querschnitte | direkt |
| T16 | Zwei Projekte nebeneinander vergleichen | Projekte, Dateien und Fenster | direkt |
| T17 | Ist eine Längskraft oder Temperaturlast möglich? | Lasten im Überblick → Modellgrenzen | direkt (vorher Sackgasse unter „Lasten“) |
| T18 | Elastische Bettung über die ganze Länge | Modellgrenzen | **Risiko:** Man sucht „Bettung“ bei den Federn. Korrektur: Satz plus Suchbegriff in „Wegfeder“ und „Modellgrenzen“ |
| T19 | Eine Beschriftung verdeckt ein Symbol. | In der Skizze arbeiten | direkt |
| T20 | Ein Lager rastet nicht an der gewünschten Stelle ein. | In der Skizze arbeiten | direkt |
| T21 | Der Balken wirkt in der Skizze nicht maßstäblich. | In der Skizze arbeiten | **indirekt**. Korrektur: Suchbegriffe „maßstäblich, Maßstab“ |
| T22 | Das Kragarm-Beispiel öffnen | Startseite · Berechnungsbeispiele | direkt |

Ergebnis nach den Korrekturen: 19 direkt, 3 indirekt, keine Sackgasse. Die indirekten Fälle sind über Querverweise und Suchbegriffe abgefangen.

## 10 F1 und Tooltips

Arbeitsteilung: Der Tooltip sagt, *was* das Element ist, in ein bis zwei Sätzen. Das Thema sagt, *wie es im Modell wirkt* und welche Regeln gelten. Der erste Satz des Themas darf dem Tooltip entsprechen, mehr Wiederholung nicht.

**Prioritätsregel**, damit F1 eindeutig ist:
1. Eingabefeld unter der Maus oder mit Fokus
2. dessen Eingabefenster
3. Werkzeug
4. Statusmeldung
5. sonst die Startseite

24 Ziele, davon 12 bestehende (IDs bleiben) und 12 neue:

| Thema | F1-Ziele |
|---|---|
| Lager im Überblick | `tool-fixed`, `tool-pinned`, `tool-roller` |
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
| Punktkraft / Einzelkraft | 11 / 6 | 2 / 0 | 0 / 45 | **Konflikt.** Die App sagt „Punktkraft“, die Website „Einzelkraft“, die Hilfe mischt beides. |
| Moment / Einzelmoment | – / 9 | Moment, Punktmoment / 0 | 0 / 32 | **Konflikt**, wie oben |
| Werkstoff / Material | 49 / 1 | 32 / 43 | 104 / 36 | **Konflikt in der App selbst:** Werkzeug „Werkstoff“, aber „Materialbibliothek“, „Aktuelles Projektmaterial“, im Bericht „Material“ |
| Durchbiegung / Biegelinie | 14 / 1 | 4 / 0 | 41 / 15 | kein Konflikt; „Biegelinie“ als Suchbegriff |
| Abschnitt / Querschnitt | – | – | – | **Verwechslungsgefahr** im Deutschen. In Titeln immer eindeutig formulieren; EN: segment / cross-section |
| Probe | – | Werkzeugname | – | Als Begriff für das Ablesen von Werten nicht selbsterklärend; Titel mit Aufgabenformulierung (K9) |

**Zwei Entscheidungen** sind nötig, beide betreffen die App. DEV-86 verlangt dieselben Begriffe in allen drei Bereichen:
1. **Kraft und Moment:** Empfehlung: die deutsche Oberfläche auf „Einzelkraft“ und „Einzelmoment“ umstellen. Begründung: Das ist der Begriff der Statik, und Website und Hilfe (DEV-61) verwenden ihn bereits. Englisch bleibt „point force“ und „point moment“. Die Alternative wäre, die technische Dokumentation umzuschreiben, was 77 Stellen betrifft.
2. **Werkstoff:** Empfehlung: In der deutschen Oberfläche durchgängig „Werkstoff“ verwenden, auch im Bericht und bei der Bibliothek.

**Suchbegriffe** stehen je Thema im Seitenkopf. Beispiele:
- Gelenk: Gerberträger, Momentengelenk, Biegemomentfreigabe
- Wegfeder: elastisches Lager, Federsteifigkeit, Bettung (Hinweis auf die Grenze)
- Biegeachse: starke Achse, schwache Achse, hochkant, Trägheitsmoment
- Ausreichend gelagert: statisch bestimmt, kinematisch, verschieblich, instabil
- Eigengewicht: Dichte, g, Eigenlast
- Streckenlast: Linienlast, Trapezlast, Dreieckslast

Das vollständige Verzeichnis entsteht mit den Texten.

## 12 URL-Kompatibilität

| Heutige Seite | Neues Ziel | Vorgehen |
|---|---|---|
| `erste-schritte/erste-berechnung` | Erste Berechnung | Pfad bleibt |
| `erste-schritte/ueberblick` | Startseite | Weiterleitung auf der Website |
| `modell/koordinaten-einheiten` | Koordinaten und Vorzeichen | Pfad bleibt; der Teil zu den Einheiten wandert nach „Einstellungen“ |
| `modell/werkstoff-querschnitt` | Querschnitt (Anker zum Werkstoff → Werkstoff) | Weiterleitung |
| `modell/lager` | Lager im Überblick | Pfad bleibt |
| `modell/lasten` | Lasten im Überblick | Pfad bleibt |
| `ergebnisse/diagramme-reaktionen` | Diagramme und Extremwerte | Weiterleitung, Anker zu den Reaktionen → Lagerreaktionen |
| `ergebnisse/spannung-sicherheit` | Biegespannung und Sicherheitsfaktor | Pfad bleibt |
| `hintergrund/modellannahmen` | Modellgrenzen | Pfad bleibt |
| `hintergrund/probleme` | Meldungen | Pfad bleibt |

Offline braucht es keine Weiterleitungen, weil F1 über `targets` und `pages.json` aufgelöst wird. Auf der Website sind die Weiterleitungen in Astro zu konfigurieren.

## 13 Folgen für Umsetzung und Pflege

- **Navigation:** Zwei Ebenen, Gruppe und Thema. `pages.json` und `build-help.cs` können das heute schon, nötig sind nur mehr Einträge. Die Website (`src/help/config.mjs`) ist laut DEV-86 fest auf 11 Seiten eingestellt und muss allgemein werden.
- **Beispiel-Regel im Build:** Die Regel „genau einmal auf seiner Seite“ passt zu eigenen Beispielthemen. Neu zu erlauben sind die Links von der Startseite.
- **Aufwand:**
  - 35 Themen mal 2 Sprachen. Bei durchschnittlich 5 bis 9 Einheiten je Thema sind das kurze Seiten, im Schnitt etwa ein Drittel einer heutigen Seite.
  - Gesamtumfang DE geschätzt das 1,5- bis 2-Fache von heute, weil Lücken geschlossen werden: Positionen, Bibliotheken, Fenster, Bericht, Probe, Meldungen.
  - Etwa 20 neue Screenshots.
- **Pflegeregel, als Vorschlag für AGENTS.md nach DEV-86:** Wenn sich eine Funktion oder Meldung ändert, wird das Thema aus dem Funktionsinventar (Anhang A) geprüft, ebenso der Eintrag im Register „Meldungen“, die F1-Zuordnung und der Screenshot.

## 14 Prüfung mit echten Nutzern, Risiken, offene Punkte

- **Echter Baumtest:**
  - Vor dem Schreiben aller Texte sollten 5–8 Studierende oder Ingenieure den Baum ohne Inhalte mit den 22 Aufgaben testen. Das geht mit einem Werkzeug wie Lyssna oder Optimal Workshop, oder als Papiertest.
  - Zielwert: mindestens 70 % direkter Erfolg bei kritischen Aufgaben. Laut NN/g liegt der Median veröffentlichter Baumtests bei 62 %, und auf der fertigen Seite liegt der Erfolg meist höher als im Baumtest.
  - Bis dahin ist die Struktur nur durch die Expertenprüfung belegt.
- **Kandidaten zum Zusammenlegen**, falls die Texte dünn ausfallen, also weniger als 4 Einheiten nach dem Schreiben:
  - „Querschnittswerte direkt eingeben“ in „Querschnitt“,
  - „Probleme melden“ in „Meldungen“.
- **Kandidat zum Teilen**, falls er wächst: „In der Skizze arbeiten“ (10 Einheiten, an der Obergrenze), aufgeteilt in Bearbeiten und Darstellung.
- **Offene Entscheidungen:** Begriffe in der App (Abschnitt 11) und die Abweichung D12 bei den Beispielen.
- **Annahmen:**
  - „Am Abschnittsende halten“ erscheint nur an einer Abschnittsgrenze. Das ist aus Screenshots abgeleitet und noch nicht im Code geprüft.
  - Die Namen der F1-IDs und Pfade sind Vorschläge.

## Anhang A – Informationseinheiten je Thema

Typen: **B** Begriff/Wirkung · **R** Regel · **V** Konvention · **H** nicht offensichtliche Handlung · **M** nicht selbsterklärende Meldung · **E** Ergebnisdeutung. Selbsterklärende Feldprüfungen sind nicht gezählt.

| Thema | Anzahl | Einheiten |
|---|---|---|
| Koordinaten und Vorzeichen | 6 | V x von links · V w, Kraft und Streckenlast positiv nach oben · V θ und Moment positiv gegen den Uhrzeigersinn · V Vorzeichen von V und M · V Vorzeichen der Reaktionen · B Koordinatenachse in der Skizze |
| Länge und Abschnitte | 8 | B Länge = Summe der Abschnittslängen · B je Abschnitt Werkstoff, Querschnitt und Achse · H Abschnitte einfügen und duplizieren · R mindestens ein Abschnitt, lückenlose Kette · M Länge schließt Lager oder Lasten aus · M Länge kleiner als letzte Grenze · M Länge folgt aus den Abschnitten · M Änderung gesperrt (nennt Objekte) |
| Positionen an Abschnitten | 9 | B drei Bezugsarten · H „Am Abschnittsende halten“ · R Platzieren auf dem Abschnitt unter dem Zeiger, Grenzfall Abschnittsgrenze und Balkenende · R Verschieben innerhalb des Abschnitts behält den Bezug · R gebundener Punkt wird beim Ziehen zu festem Abstand · R Abschnittsänderung erhält Bezüge · R Änderung scheitert vollständig, nennt Objekte · M Abstand größer als der Abschnitt · M Änderung gesperrt (gemeinsam mit „Länge und Abschnitte“, dort definiert) |
| Werkstoff | 9 | B E und Festigkeit sind Pflicht · B Re oder Rp0,2 · B Dichte nur für das Eigengewicht · B Poissonzahl ohne Wirkung · B Kategorie ohne Werte · H suchen und filtern · H definieren und anpassen · M Festigkeitsart fehlt · M Poissonzahl außerhalb von −1 bis 0,5 |
| Querschnitt | 8 | B 8 parametrische Formen · B berechnete Kennwerte · B Bedeutung der Radien · B Vorschau mit Achsen y/z · H Form ändern · H Name automatisch oder eigen · M Geometrie ungültig (Steg, Flansch, Radius) · B Projektquerschnitt, kein Normkatalog |
| Querschnittswerte direkt eingeben | 5 | B A, I, W je Achse · B W⁺ = W⁻ = W · R keine Vorschau · B wann sinnvoll · H Achsen festlegen |
| Biegeachse | 6 | B starke, schwache oder gleichwertige Achse · R Auswahl ist Pflicht · B Wirkung auf I und W · B je Abschnitt · V Achsen y/z · E falsche Achse ohne Meldung |
| Eigene Werkstoffe und Querschnitte | 10 | B Mitgelieferte sind schreibgeschützt · B Projekt hält eine Kopie · H speichern, ersetzen, umbenennen · H Kopie erstellen · H löschen, Projekte bleiben unverändert · R Name eindeutig · B gemeinsam für alle Fenster · M Speichern fehlgeschlagen, Eingaben bleiben · M Bibliothek oder Katalog nicht verfügbar · M Eintrag nicht mehr vorhanden |
| Lager im Überblick | 9 | B Freiheitsgrade u, w, θ · B Einspannung, Fest- und Loslager · B Vergleich mit den Federn · R ein Lager je Position · B Federlager axial starr · H setzen, Typ und Position ändern · R Einspannung an beiden Enden möglich · M Lager vorhanden · E Reaktionen in der Übersicht |
| Wegfeder | 6 | B w elastisch, u starr · V k in N/m · E R = −k·w · R Rx = 0 · R Paar mit Drehfeder · B sehr weich oder sehr steif, Grenze zur Bettung |
| Drehfeder | 7 | B θ elastisch · V kθ in N·m/rad · H „Starr in w“ · R Paar mit Wegfeder · R kein Gelenk an der Drehfeder · E Reaktionsmoment · B Grenzfälle |
| Gelenk | 8 | B M = 0, θ springt, w stetig · R streng im Inneren · R nicht an Einspannung, Drehfeder, Moment oder zweitem Gelenk · R erlaubt an Fest-/Loslager, Wegfeder, Grenze, Kraft, Streckenlast · R braucht eine weitere Bindung · E Knick in w, M = 0 · M Lager oder Moment am Gelenk · E Link auf Gelenkgrößen |
| Ausreichend gelagert | 9 | B Bedingungen längs, quer und Drehung · B typische Kombinationen · R Gelenk braucht eine weitere Bindung · R Querbindungen an verschiedenen Positionen · M Lagerung fehlt · M nicht ausreichend gehalten · M mit Gelenken · M numerisch nicht verlässlich · B Muster Kragarm, Einfeld- und Gerberträger |
| Lasten im Überblick | 6 | B vier Lastarten im Vergleich · V Vorzeichen kurz, mit Link · R Überlagerung und Lasten auf Lagern zulässig · B nicht vorhanden: Längslast, Temperatur, Lastfälle · B gruppierte Symbole · H Bezug auf Abschnitte, mit Link |
| Punktkraft | 5 | B Querkraft an x · V positiv nach oben · H Richtungsknopf · E Sprung in V, Knick in M · R an Lager und Gelenk erlaubt |
| Moment | 5 | B Einzelmoment · V positiv gegen den Uhrzeigersinn · H Richtung · R nicht am Gelenk · E Sprung in M |
| Streckenlast | 8 | B linear zwischen zwei Werten · V Vorzeichen · R 0 ≤ Anfang < Ende ≤ L · R Null und Vorzeichenwechsel zulässig · H Endwert folgt dem Anfangswert · H Endpunkte ziehen · R Endpunkte mit Abschnittsbezug · E V linear, M quadratisch |
| Eigengewicht | 7 | B q = −ρ·A·g je Abschnitt · R Dichte in jedem Abschnitt · R Bezeichnung g reserviert · H Anzeige aus, Last bleibt · H deaktivieren · M Dichte fehlt · M Namenskonflikt g |
| Diagramme und Extremwerte | 7 | B w, V, M · E Sprung mit Wert links und rechts · E Knicke · E Markierung der Extremwerte · E Kennwerte maximale Durchbiegung und maßgebendes Moment · B Skalierung · B gilt nur für bestätigte Eingaben |
| Werte ablesen (Probe) | 5 | H aktivieren · H fixieren · E Werte an x · E an Sprüngen beide Seiten · R nur mit Ergebnis |
| Lagerreaktionen und Gelenkgrößen | 6 | B Reaktionstabelle · V Vorzeichen · R freie Richtung ohne Eintrag · R Federn Rx = 0 · E θ⁻, θ⁺, V am Gelenk · B Gleichgewichtskontrolle |
| Biegespannung und Sicherheitsfaktor | 7 | B σ = M/W · B Randfasern · B S aus Festigkeit und σ · B Re oder Rp0,2 · R maßgebender Abschnitt hat kleinstes S · B je Abschnitt · R nicht bewertet: Schub, Stabilität, Ermüdung, Kerben, Norm |
| Berechnungsbericht | 7 | B friert den bestätigten Stand ein · B Inhalt · H Vorschau, Seiten, Zoom · H PDF · H Drucken · R Ziel .pdf, nicht die Projektdatei · B Werkstoffnotizen nicht im Bericht |
| In der Skizze arbeiten | 10 | H Werkzeug wählen und setzen · H auswählen, Eingabefenster · H ziehen und fangen · H löschen · H Rückgängig, auch für Metadaten · H Beschriftungen verschieben · B schematisch, nicht maßstäblich · B Entwurf gegenüber bestätigter Eingabe · B ≈ bei gerundeten Eingaben · B Konflikte in der Skizze |
| Projekte, Dateien und Fenster | 9 | H neu, öffnen, zuletzt verwendet · B ein Fenster je Projekt, keine Duplikate · H speichern, speichern unter · H schließen mit ungesicherten Änderungen · B Projektangaben · M neuere Version · M Datei in Verwendung · M nur lokale Dateien · M Datei fehlt |
| Wiederherstellung | 6 | B wann gesichert wird · B vier Arten · H ansehen, alle wiederherstellen · H nicht lesbare verwerfen · M Hinweis beim Start · M Fehler, erneut sichern |
| Einstellungen | 6 | B Einheiten je Größe · B metrisch oder US-amerikanisch · B Rundung 1–5, gerechnet wird voll · R Sprache erst nach Neustart · B gilt für alle Fenster · M Speichern fehlgeschlagen |
| Modellgrenzen | 6 | B Euler-Bernoulli, eben, linear, statisch · B keine Längslasten · B keine Temperatur · B keine Bettung · B kein Schub, keine Stabilität · B keine Dynamik |
| Probleme melden | 5 | H Diagnose kopieren · B Version und Über · B Store- und klassische Version · M Datenordner nicht bestimmbar · M laufende Instanz antwortet nicht |

Summe: 205 Einheiten in den Fachthemen, dazu das Tutorial, die Beispiele und die Register.

## Anhang B – Meldungen und ihr Thema

| Meldung (gekürzt) | Thema |
|---|---|
| Ergänze eine Lagerung … · nicht ausreichend gehalten · … Lagerung und die Gelenke … | Ausreichend gelagert |
| kein numerisch verlässliches Ergebnis … Lagerabstände und Steifigkeiten | Ausreichend gelagert |
| Berechnung konnte nicht abgeschlossen werden | Ergebnis unplausibel? |
| An dieser Position ist bereits ein Lager | Lager im Überblick |
| Gelenk: bereits vorhanden · innerhalb des Balkens · an Einspannung · an Drehfeder · an Moment | Gelenk |
| An einem Gelenk sind Einspannung und Drehfeder nicht möglich | Gelenk |
| An einem Gelenk kann kein Moment wirken | Moment (Link auf Gelenk) |
| Eigengewicht: keine Dichte (Abschnitt n) · Bezeichnung g | Eigengewicht |
| Länge schließt Lager oder Lasten aus · größer als letzte Abschnittsgrenze · Summe der Abschnittslängen | Länge und Abschnitte |
| Änderung nicht möglich, weil sonst … ungültig | Länge und Abschnitte (Link auf Positionen) |
| Abstand höchstens so groß wie der Abschnitt | Positionen an Abschnitten |
| Bereich 0 ≤ Start X < Ende X ≤ L | Streckenlast |
| Datei neuere Version · in Verwendung · nur lokal · nicht mehr vorhanden | Projekte, Dateien und Fenster |
| Bibliothek speichern oder laden fehlgeschlagen · Eintrag nicht verfügbar · Katalog nicht geladen | Eigene Werkstoffe und Querschnitte |
| Querschnitt ungültig · Radius passt nicht · Steg, Flansch | Querschnitt |
| Achse für die Berechnung wählen | Biegeachse |
| Sprache/Format erst nach Neustart · Einstellungen nicht gespeichert | Einstellungen |
| Wiederherstellung nicht abgeschlossen · erneut sichern | Wiederherstellung |
| Datenordner nicht bestimmbar · Instanz antwortet nicht | Probleme melden |

## Quellen

- Mark Baker: *Every Page is Page One*, XML Press 2013 – [Verlag](https://xmlpress.net/publications/eppo/) · [Merkmale eines EPPO-Themas](https://everypageispageone.com/2011/09/17/characteristics-of-eppo-topics-establish-context/)
- [ISO/IEC/IEEE 26514:2022 – Design and development of information for users](https://www.iso.org/standard/77451.html)
- Minimalismus: [Übersicht](https://en.wikipedia.org/wiki/Minimalism_(technical_communication)) · [Williams/Farkas: Minimalism Reconsidered](https://faculty.washington.edu/farkas/dfpubs/Williams-Farkas-MinimalismReconsidered.pdf)
- Baumtest: [NN/g – Tree Testing](https://www.nngroup.com/articles/tree-testing/) · [NN/g – Interpreting Tree Test Results](https://www.nngroup.com/articles/interpreting-tree-test-results/)
- [Diátaxis](https://www.diataxis.fr/start-here/), als Vergleich der Textarten
- Projekt: DEV-86; `docs/DOMAIN.md`, `docs/DESKTOP.md`, `docs/ENGINEERING.md`; `src/SpanDraft.Core/Validation/ValidationError.cs`; `src/SpanDraft.Desktop/State/AnalysisPresentationState.cs`; `Resources/Strings.de.resx`; `Controls/ContextHelp.cs`; `help/pages.json`; `help/docs/de`; Website `src/content/technical/de`
