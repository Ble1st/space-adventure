using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Services;

/// <summary>
/// Dienst „shipstock“ (Schiffshändler mit fertigen Schiffen, docs/SCHIFFE.md „Schiffshändler“): verkauft die Vorratsschiffe eines Händlers
/// (<see cref="ShipDealers"/>) sofort an den Spieler — Werftpreis des Spielers + Händleraufschlag, gewürfelte Güteklasse steht schon fest. Nicht in der
/// Dienstliste des Stationstyps: hängt an jeder Station, deren Typ <see cref="StationType.DealerStock"/> trägt (wie die Bar). Angebots-Schlüssel streng
/// „stock:&lt;Vorrats-Id&gt;“. Nur der Spieler kauft hier; die KI kauft weiter an den Werften.
/// </summary>
public sealed class ShipStockService : IStationService
{
    public const string ServiceKey = "shipstock";
    public const string Prefix = "stock:";

    public string Key => ServiceKey;

    public bool IsAvailable(Universe u, Station station) => ShipDealers.IsDealer(u, station);

    /// <summary>Vorrats-Id aus „stock:&lt;Id&gt;“ (streng: nur Ziffern, &gt; 0); 0 = keiner.</summary>
    public static int ItemIdOf(string offerKey)
    {
        if (!offerKey.StartsWith(Prefix, StringComparison.Ordinal)) return 0;
        var t = offerKey[Prefix.Length..];
        return t.Length > 0 && t.Length < 9 && t.All(c => c is >= '0' and <= '9') && int.TryParse(t, out int id) ? id : 0;
    }

    /// <summary>
    /// Je Vorratsschiff ein Angebot „stock:&lt;Id&gt;“: Text = Modellname (Güteklasse), Price = Spielerpreis, Amount = 1 wenn kaufbar (sonst 0), Good = Bausatz
    /// der Klasse, Stock = 1, Note = Güteklasse.
    /// </summary>
    public IReadOnlyList<ServiceOffer> Offers(Universe u, Station station, Ship ship)
    {
        var list = new List<ServiceOffer>();
        if (!IsAvailable(u, station)) return list;
        foreach (var item in ShipDealers.StockAt(u, station.Id))
        {
            if (!u.ShipModels.TryGetValue(item.ModelKey, out var m)) continue;
            var kit = u.FindGood(ShipPurchase.KitKeyOf(u, u.ShipClasses.GetValueOrDefault(m.ClassKey)))?.Id ?? default;
            float price = ShipDealers.PlayerPrice(u, station, item, ship.Owner);
            string? refused = Trading.TradeActions.PersonRefusal(u, ship, station);   // Fehlerrunde: gesucht/Krieg → Menge 0, Grund als Hinweis
            list.Add(new ServiceOffer($"{Prefix}{item.Id}", $"{m.Name} ({ShipQualityNames.Name(item.Quality)})", price,
                ShipDealers.BuyIssue(u, station, ship, item) is null ? 1f : 0f, kit, 1f, 0f, refused ?? ShipQualityNames.Name(item.Quality)));
        }
        return list;
    }

    /// <summary>Kauft ein Vorratsschiff (Erfolg: <see cref="ServicePerformed"/>, <see cref="ShipPurchased"/>, <see cref="DealerShipSold"/>). Fehlschlag ändert nichts.</summary>
    public ServiceResult Execute(Universe u, Station station, Ship ship, ServiceRequest request)
    {
        int id = ItemIdOf(request.Offer);
        if (id <= 0) return Fail($"Unbekanntes Angebot '{request.Offer}'.");
        var item = ShipDealers.FindItem(u, id);
        if (ShipDealers.BuyIssue(u, station, ship, item) is { } why) return Fail(why);
        string? warn = ShipyardWarning.For(u, ship);   // Welle B (7): Hinweis über der Befehlskapazität (vor dem Kauf ermittelt)
        float price = ShipDealers.PlayerPrice(u, station, item!, ship.Owner);
        string name = u.ShipModels[item!.ModelKey].Name;
        var quality = item.Quality;
        var bought = ShipDealers.Buy(u, station, ship, item);
        var kit = u.FindGood(ShipPurchase.KitKeyOf(u, u.ShipClasses.GetValueOrDefault(u.ShipModels[bought.ModelKey].ClassKey)))?.Id ?? default;
        u.Events.Publish(new ServicePerformed(ship.Id, station.Id, Key, "stock", kit, 1f, -price));
        string grade = quality == ShipQuality.Standard ? "" : $" Güteklasse {ShipQualityNames.Name(quality)}!";
        return new ServiceResult(true, 1f, -price,
            $"{name} sofort gekauft für {price:0} Cr –{grade} Schiff #{bought.Id.Value} liegt hier im Hangar." + (warn is null ? "" : $" Achtung: {warn}"));
    }

    static ServiceResult Fail(string message) => new(false, 0f, 0f, message);
}
