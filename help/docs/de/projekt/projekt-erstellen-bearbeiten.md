# Projekt erstellen und bearbeiten

**Datei › Neues Projekt** (<kbd>Ctrl</kbd>+<kbd>N</kbd>) verwendet ein freies Startfenster oder öffnet eines für den Entwurf. Bereits geöffnete Projekte bleiben dabei in ihren Fenstern. Schon vor dem Erstellen sichert SpanDraft die bestätigten Eingaben im [Wiederherstellungsbereich](wiederherstellung.md).

<figure class="spandraft-window single-row setup-callouts">
  <a href="../assets/screenshots/neues-projekt.png"><img src="../assets/screenshots/neues-projekt.png" alt="Seite Neues Projekt mit leeren Projektangaben und einem Abschnitt"></a>
  <ol class="spandraft-callouts">
    <li class="top" data-anchor="neues-projekt#angaben"><a href="#projektangaben"><b>Projektangaben</b><span>Titel, Ersteller, Projekt, Referenz</span></a></li>
    <li class="top inset-caption create-project" data-anchor="neues-projekt#erstellen"><a href="#erstellen"><b>Projekt erstellen</b><span>wählbar, sobald alles vollständig ist</span></a></li>
    <li class="bottom" data-anchor="neues-projekt#laenge"><a href="../modell/balken-abschnitte.md"><b>Länge</b><span>des Abschnitts</span></a></li>
    <li class="bottom section" data-anchor="neues-projekt#querschnitt"><a href="../modell/querschnitt.md"><b>Querschnitt auswählen</b></a></li>
    <li class="bottom material" data-anchor="neues-projekt#werkstoff"><a href="../modell/werkstoff.md"><b>Werkstoff auswählen</b></a></li>
    <li class="bottom add-segment" data-anchor="neues-projekt#hinzufuegen"><a href="../modell/balken-abschnitte.md"><b>Abschnitt hinzufügen</b><span>weitere Abschnitte</span></a></li>
  </ol>
</figure>

## Projektangaben { #projektangaben }

Unter **Datei → Projektangaben** können Sie freiwillig einen Berechnungstitel, einen Ersteller, ein Projekt und eine Referenz ergänzen. **Projekt** und **Referenz** eignen sich für Angaben wie Auftrag und Zeichnungsnummer. Für **Erstellt von** schlägt SpanDraft den zuletzt verwendeten Namen vor, unter Windows beim ersten Projekt den Benutzernamen.

## Projekt erstellen { #erstellen }

Für **Projekt erstellen** braucht jeder [Abschnitt](../modell/balken-abschnitte.md) eine gültige Länge, einen Querschnitt mit Biegeachse und einen Werkstoff. Danach bearbeiten Sie Lager, Gelenke und Lasten in der [Skizze](../modell/skizze.md). Das erstellte Projekt erhält mit dem ersten [Speichern](oeffnen-speichern.md#speichern) eine Projektdatei.

## Projekteigenschaften ändern { #projekteigenschaften }

Unter **Datei → Projektangaben** ändern Sie die Angaben zum Projekt. Die Abschnitte bearbeiten Sie unter **Modell**.

<figure class="spandraft-dialog"><img src="../assets/screenshots/kopf-projekteigenschaften.png" alt="Kopfzeile der Projekteigenschaften mit Abbrechen und Übernehmen"></figure>

**Übernehmen** schreibt die Änderungen gemeinsam in den Projektstand. Sie lassen sich als ein Schritt [rückgängig machen](../modell/skizze.md#rueckgaengig). Änderungen an der Geometrie können die Positionen von Lagern und Lasten verschieben. Wie SpanDraft die Positionen neu bestimmt und welche Änderungen es ablehnt, steht unter [Positionsbezüge und Abschnittsänderungen](../modell/skizze.md#gemessen-ab). Bei aktivem [Eigengewicht](../modell/lasten/eigengewicht.md) muss jeder Abschnitt auch nach der Änderung eine Werkstoffdichte haben.
