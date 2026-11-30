namespace SpaceSim.Core.Model;

/// <summary>
/// Welle G (drei Sonnet-Spieltests, docs/KAMPF.md und docs/FLOTTEN.md „Welle G“). Code-Vorgabe AUS = altes Verhalten, die Standardwelt schaltet alles an.
/// G1 (Sammeln vor dem Angriff) wirkt nur auf die Spielerflotte; G2 (Sitz der Banditen) nur, wenn jemand den Sitz bis Hülle 0 belagert; G3a nur nach dem
/// Verlust eines Großkampfschiffs; G3b/G3c nur auf Spielerschiffe — die NPC-Welt ohne Krieg bleibt bitgleich.
/// </summary>
public sealed partial class EconomyRules
{
    // ───────── G1: gemeinsamer Angriff ─────────

    /// <summary>
    /// Ein Angriffsbefehl auf eine Station oder ein Tor an mehrere eigene Schiffe (Verband oder „Verband greift an“) sammelt die Gruppe zuerst an einem
    /// Sammelpunkt außerhalb der Geschützreichweite im Zielsektor; der Angriff beginnt, wenn <see cref="SiegeMusterShare"/> der Gruppe dort ist oder nach
    /// <see cref="SiegeMusterTicks"/>. Aus = jedes Schiff fliegt einzeln los (alte Regel).
    /// </summary>
    public bool SiegeMuster;
    /// <summary>Anteil der Gruppe, der am Sammelpunkt sein muss, bevor alle angreifen (aufgerundet, mindestens zwei Schiffe).</summary>
    public float SiegeMusterShare = 0.75f;
    /// <summary>Frist des Sammelns ab dem Befehl (Ticks): danach greift jedes Schiff an, sobald es dort ist.</summary>
    public int SiegeMusterTicks = 2400;
    /// <summary>Abstand des Sammelpunkts über die Geschützreichweite des Ziels (und der verteidigenden Stationen im Sektor) hinaus.</summary>
    public float SiegeMusterMargin = 40f;

    // ───────── G2: Sitz der etablierten Banditen ─────────

    /// <summary>
    /// Der Sitz einer etablierten Banditenfraktion wird bei Hülle 0 zerstört statt nur ausgeschaltet. Mit ihm zerfällt die Banditenwirtschaft dieses Sektors
    /// (ihre Werke werden herrenlos, der Sektor fällt), die Schutzflotte zerstreut sich; ein Not-Sitz entsteht nur in einem herrenlosen (oder eigenen)
    /// Sektor ohne Spielereigentum, sonst bleibt die Bande sitzlos (Kaperschiffe bleiben). Aus = Sitz wird nur ausgeschaltet (alte Regel).
    /// </summary>
    public bool BanditSeatFalls;
    /// <summary>Preis eines neuen Sitzes aus der Bandenkasse als Anteil der Baukosten (nur bei voller Zahlung — keine Geldquelle).</summary>
    public float BanditSeatCostFactor = 1f;
    /// <summary>So lange nach dem Verlust bleibt der verlorene Sektor für einen neuen Sitz gesperrt (Ticks).</summary>
    public int BanditSeatRebuildTicks = 12000;

    // ───────── G3: Kleines ─────────

    /// <summary>Welle E: Die Abklingzeit des nächsten Großkampfschiff-Auftrags zählt auch ab dem Verlust des Großkampfschiffs (nicht nur ab dem Auftrag).</summary>
    public bool CapitalCooldownFromLoss;
    /// <summary>Welle D: Der Versorger holt auch kleine Mengen Raketen und Munition nach (Mindestmenge je Ware, Rangfolge nach Wert statt nach Einheiten).</summary>
    public bool SupplyAllGoods;
    /// <summary>An eigenen Stationen handelt der Spieler immer — auch gesucht oder ohne eigene Fraktion.</summary>
    public bool OwnStationsAlwaysTrade;
}
