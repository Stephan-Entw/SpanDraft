# Gelenk

<span id="help-tool-hinge"></span>

Das Gelenk gibt das innere Biegemoment frei. Quer- und Längskraft werden weiter übertragen, links und rechts kann sich der Balken unterschiedlich drehen. In der Skizze erscheint ein offener Kreis.

<figure class="spandraft-sketch"><img src="../../assets/screenshots/skizze-gelenk.png" alt="Gelenk G1 in der Skizze"></figure>

Die Position muss im Balkeninneren liegen. Pro Position ist ein Gelenk möglich. Wie Sie es verschieben oder den Bezug zu einem Abschnitt einstellen, steht unter [Skizze und Modellbearbeitung](../skizze.md#gemessen-ab).

<figure class="spandraft-dialog"><img src="../../assets/screenshots/dialog-gelenk.png" alt="Gelenkdialog"></figure>

## Was an derselben Stelle möglich ist { #gleiche-stelle }

Am Gelenk sind Festlager, Loslager, Wegfeder und Punktkraft zulässig. Einspannungen, Drehfedern und äußere Momente müssen an einer anderen Position liegen. Soll ein Moment in Gelenknähe wirken, setzen Sie es auf die Seite des Gelenks, auf der es angreifen soll. Erscheint nach dem Einfügen eines Gelenks **Modell nicht stabil**, prüfen Sie die [Lagerung beider Balkenteile](../../ergebnisse/berechnung.md#stabilitaet).

## Gelenkgrößen { #ergebnis }

Die Projektübersicht und der Bericht zeigen die Drehwinkel *θ*<sub>−</sub> links und *θ*<sub>+</sub> rechts vom Gelenk und die Querkraft *V*. Springt die Querkraft am Gelenk, etwa durch eine dort angreifende Punktkraft, zeigt die Tabelle für *V* beide Seiten.
