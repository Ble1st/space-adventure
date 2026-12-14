namespace SpaceSim.Core.Model;

/// <summary>
/// Tankerrettung (Ersatz für den sofortigen „Notruf“, docs/FLOTTEN.md Abschnitt 21): ein Schiff ohne Treibstoff ruft einen eigenen Tanker oder die
/// Minizisterne einer Raffinerie; Tanken dauert und geht nur, solange beide Schiffe stillstehen. Code-Vorgabe AUS = altes Verhalten
/// (Notruf kauft sofort zum doppelten Preis, der Versorger gibt sofort ab), die Standardwelt schaltet alles an.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Hauptschalter. An: Notruf = Tanker rufen (eigener Tanker, sonst Minizisterne, sonst alter Sofort-Notruf als letzte Rettung), Tanken dauert und braucht Stillstand.</summary>
    public bool TankerRescue;
    /// <summary>Modell der Minizisterne (Schiffsmodell der Welt).</summary>
    public string TankerRescueModel = "mini_cistern";
    /// <summary>Stationstypen, deren Fertigstellung eine Minizisterne bringt (Treibstoff- und Gasraffinerie, nicht die Anreicherungsanlage).</summary>
    public List<string> TankerStationTypes = new();
    /// <summary>Wartezeit (Ticks), bis eine verlorene Minizisterne ersetzt wird.</summary>
    public int TankerRespawnTicks = 6000;
    /// <summary>Tankrate in Einheiten je Sekunde nach Größe des Spenders (S, M, L, XL; 4 Ticks = 1 s).</summary>
    public float TankerRateS = 4f, TankerRateM = 8f, TankerRateL = 16f, TankerRateXl = 24f;
    /// <summary>Höchstabstand der beiden Schiffe beim Tanken (Einheiten).</summary>
    public float TankerTransferRange = 30f;
    /// <summary>Höchsttempo (Einheiten/s), unter dem ein Schiff als „stillstehend“ gilt.</summary>
    public float TankerStillSpeed = 0.5f;
    /// <summary>Wie lange der Tanker auf ein Schiff wartet, das nicht stillsteht oder zu weit weg ist (Ticks), bevor er aufgibt.</summary>
    public int TankerWaitTicks = 1200;
    /// <summary>Fehlerrunde 2 (6): Obergrenze für den Anflug (Ticks ab Befehl); wer so lange nicht ankommt (Ziel unerreichbar, kein Weg), gibt auf statt ewig zu hängen. 0 = keine Grenze.</summary>
    public int TankerApproachTicks = 16000;
    /// <summary>Minizisterne: Treibstoffpreis = Marktpreis der Heimatstation × dieser Faktor (der alte Notruf kostete 2 × Basispreis).</summary>
    public float TankerPriceFactor = 1.5f;
    /// <summary>Minizisterne: der Preis je Einheit übersteigt nie dieses Vielfache des Basispreises (der alte Notruf kostete 2×) — knappe Lager treiben die Rettung nicht über den Notruf.</summary>
    public float TankerPriceCap = 1.8f;
    /// <summary>Minizisterne: Einsatzpauschale in Credits je Anforderung (fließt an die Raffinerie).</summary>
    public float TankerCallFee = 60f;
    /// <summary>Ist kein Tanker erreichbar, bleibt der alte Sofort-Notruf (2 × Basispreis) als letzte Rettung.</summary>
    public bool TankerNotrufFallback = true;
    /// <summary>Eigene gestrandete Flottenschiffe (nicht das aktive) rufen selbsttätig einen eigenen Tanker mit passendem Treibstoff; sonst Funkmeldung mit „Tanker schicken“.</summary>
    public bool TankerFleetAutoCall = true;
}
