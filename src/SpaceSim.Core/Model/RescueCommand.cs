namespace SpaceSim.Core.Model;

public static partial class CommandKinds
{
    /// <summary>Tankerrettung: zu einem Schiff ohne Treibstoff fliegen, es tanken (Stillstand nötig), danach den früheren Befehl wieder aufnehmen bzw. nach Hause fliegen.</summary>
    public const string Rescue = "rescue";
}

/// <summary>
/// Tankerrettung (docs/FLOTTEN.md Abschnitt 21): Rettungseinsatz eines Tankers (eigenes Schiff mit Treibstoff an Bord oder die Minizisterne einer Raffinerie).
/// <paramref name="Target"/> = das gestrandete Schiff, <paramref name="Previous"/> = der unterbrochene Befehl eines eigenen Tankers (null = keiner; die
/// Minizisterne fliegt nach Hause), <paramref name="Phase"/> 0 = Anflug, 1 = tankt/wartet am Ziel, 2 = Rückflug (nur Minizisterne),
/// <paramref name="Since"/> = Tick, seit dem der Tanker am Ziel wartet (0 = noch nicht angekommen), <paramref name="Price"/> = beim Abflug festgelegter Preis je Einheit (Minizisterne; 0 = gratis). Gespeichert und gehasht (nur Spielerschiffe und Minizisternen tragen ihn).
/// </summary>
public sealed record RescueCommand(ShipId Target, ShipCommand? Previous = null, int Phase = 0, int Since = 0, float Price = 0f) : ShipCommand
{
    public override string Kind => CommandKinds.Rescue;
}
