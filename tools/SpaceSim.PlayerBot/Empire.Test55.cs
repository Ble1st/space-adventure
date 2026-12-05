using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.PlayerBot;

/// <summary>Test 55 (--defense N): friedliche Verteidigungsflotte — Kampfschiffe ohne Krieg kaufen, bis die Spielerstärke (Wars.Strength) N erreicht (Voraussetzung des Vertragsanschlusses: 3 × Stärke der Fraktion).</summary>
public sealed partial class Empire
{
    long _defNext; public int DefBought;
    bool DefenseStep()
    {
        if (Defense <= 0 || U.PlayerFaction is not { } me || U.Tick < _defNext) return false;
        _defNext = U.Tick + 1500;
        float s = Wars.Strength(U, me);
        if (s >= Defense || Wallet < 400_000f) return false;
        bool ok = BuyCapital();
        if (ok) { DefBought++; _defNext = U.Tick + 300; Note($"Verteidigungsflotte: Stärke {s:0} → Ziel {Defense:0}, Kauf {DefBought}"); }
        return ok;
    }
}
