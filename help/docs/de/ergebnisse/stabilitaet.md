# Instabiles Modell prüfen

Bei **Modell nicht stabil** prüfen Sie zuerst, wie sich der Balken als Ganzes bewegen könnte. Bleibt er in seiner Lage, betrachten Sie die Teile links und rechts jedes Gelenks einzeln.

## Kann sich der Balken verschieben oder drehen? { #stabilitaet }

Der Balken muss in Längs- und Querrichtung sowie gegen freie Drehungen gehalten sein. Das gilt auch ohne Längslast.

Für einen Balken ohne innere Gelenke reicht eine [Einspannung](../modell/lager/einspannung.md). Auch [Festlager](../modell/lager/festlager.md) und [Loslager](../modell/lager/loslager.md) an verschiedenen Positionen halten ihn, wie beim [Einfeldträger](../beispiele/einfeldtraeger.md). Ein Festlager allein lässt eine Drehung um das Lager zu. Ausschließlich Loslager lassen eine Längsverschiebung zu.

<figure class="spandraft-sketch"><img src="../assets/screenshots/bereich-nicht-gelagert.png" alt="Zwei Loslager lassen eine Längsverschiebung zu, der Ergebnisbereich meldet Modell nicht stabil"></figure>

## Was halten Federn fest?

[Wegfedern](../modell/lager/wegfeder.md) und [Drehfedern](../modell/lager/drehfeder.md) halten in Längsrichtung starr. Für die Stabilität zählt außerdem, welche Bewegung sie elastisch halten. Eine Wegfeder und eine Drehfeder können zusammen an einem Ort Querbewegung und Drehung halten.

## Was ändert ein Gelenk?

Ein [Gelenk](../modell/lager/gelenk.md) gibt die relative Drehung der benachbarten Balkenteile frei. Beispiel: Zwischen einem Festlager und einem Loslager kommt ein Gelenk hinzu. Beide Balkenteile können nun um die äußeren Auflager drehen und am Gelenk ausweichen. Prüfen Sie, ob dort im realen System eine weitere Stütze sitzt oder ob die Verbindung tatsächlich ein Moment übertragen soll. Für einen reinen Profilwechsel genügt eine [Abschnittsgrenze](../modell/balken-abschnitte.md).

[Andere Berechnungsmeldungen](berechnung.md#meldungen)
