namespace SpaceSim.Core.Model;

/// <summary>
/// Schiffshändler mit fertigen Schiffen (docs/SCHIFFE.md „Schiffshändler“): Stationen mit <see cref="StationType.DealerStock"/> (Handelsstation, Kolonien,
/// Erzhütten, Gasraffinerie) halten je gelistetem Modell ein fertiges Schiff vorrätig, das der Spieler sofort kauft (Werftpreis + Händleraufschlag). Fehlt
/// eines, bestellt der Händler es an der nächsten erreichbaren Werft seiner oder einer befreundeten Fraktion (gleiche Auftragsmechanik wie Bauauftrag und
/// Welle E) und lässt es nach der Montage überführen. Code-Vorgabe AUS (kein Vorrat, keine Bestellung), die Standardwelt schaltet es an.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Hauptschalter: Händler mit Vorrat fertiger Schiffe (Dienst „shipstock“), Nachbestellung an Werften, Überführungsflug.</summary>
    public bool ShipDealers;
    /// <summary>Händleraufschlag auf den Werftpreis des Spielers (0,15 = +15 %).</summary>
    public float DealerMarkup = 0.15f;
    /// <summary>Anzahlung des Händlers bei der Bestellung als Anteil am Werftpreis (Rest bei Fertigstellung).</summary>
    public float DealerDepositShare = 0.25f;
    /// <summary>
    /// Geldregel der Nachbestellung: nach der Anzahlung muss die Kasse über Betriebskapital + <see cref="DealerCashReserveShare"/> × vollem Schiffspreis liegen,
    /// sonst bestellt der Händler nicht („wartet auf Geld“).
    /// </summary>
    public float DealerCashReserveShare = 1f;
    /// <summary>Überfall: ein Überführungsschiff zählt für die Opferwahl der Kaperer mit diesem Anteil seines Einkaufspreises als Beutewert.</summary>
    public float DealerFerryLootShare = 0.5f;
    /// <summary>
    /// Regalschutz der Werft: eine Händlerbestellung nimmt nur, was über diesem Anteil des Grundziels im Regal liegt (die KI-Flotte kauft weiter an der Werft;
    /// gemessen: ohne Schutz stand der Fusionsreaktor Mk1 bei vielen Händlerkäufen 75 % der Zeit leer). 0 = alles nehmen wie ein Spielerauftrag.
    /// </summary>
    public float DealerShelfKeepShare;
}
