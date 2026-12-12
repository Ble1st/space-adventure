using SpaceSim.Core.Model;

namespace SpaceSim.Core.Flight;

/// <summary>
/// Fernkampf-Ansicht (AP 2, docs/UI.md „Fernkampf-Ansicht“): reine Rechnungen für Kamera, Modell-LOD, Marker, Strahl- und Raketendarstellung bei Reichweiten bis
/// 1000 m. Nur Anzeige — keine Simulationsregel, kein Zufall, kein gespeicherter Zustand.
/// </summary>
public static class LongRangeView
{
    // ───────── Kamera ─────────

    /// <summary>
    /// Gewicht (0..1), mit dem der automatische Stationszoom (Herauszoomen nahe großer Stationen) wirkt. Ab dem Standardabstand voll, darunter linear bis 0 am
    /// Mindestabstand: wer bewusst nah ans Schiff zoomt, wird von einer nahen Station nicht wieder weggedrückt. Vorher schob der Faktor (bis 2,5) auch
    /// den Mindestabstand auf 45 m und mehr — die „Kamerasperre“ an großen Stationen.
    /// </summary>
    public static float StationZoomWeight(float userDistance)
    {
        float span = OrbitCamera.DefaultDistance - OrbitCamera.MinDistance;
        if (!float.IsFinite(userDistance) || span <= 0f) return 1f;
        return Math.Clamp((userDistance - OrbitCamera.MinDistance) / span, 0f, 1f);
    }

    /// <summary>Stationszoom-Faktor <paramref name="k"/> (≥ 1) abgeschwächt auf den Nahzoom des Spielers (<see cref="StationZoomWeight"/>).</summary>
    public static float StationZoomEffective(float k, float userDistance) => 1f + MathF.Max(0f, k - 1f) * StationZoomWeight(userDistance);

    /// <summary>Rand (m) um Schiff und Ziel beim Taktikzoom.</summary>
    public const float TacticalMargin = 12f;
    /// <summary>Faktor des Taktikzooms (Bericht Teil 5.1: Gegner am Bildrand ⇒ Abstand ≥ d ÷ 1,15).</summary>
    public const float TacticalFactor = 1.15f;

    /// <summary>
    /// Taktikzoom: Kameraabstand (m, vor dem Größenfaktor des Schiffs), bei dem Schiff und Ziel ins Bild passen = 1,15 × Abstand zum Ziel + Rand, nie unter dem
    /// Standardabstand, höchstens <see cref="OrbitCamera.MaxDistance"/>.
    /// </summary>
    public static float TacticalDistance(float distanceToTarget, float targetRadius = 0f)
    {
        float d = MathF.Max(0f, float.IsFinite(distanceToTarget) ? distanceToTarget : 0f) + MathF.Max(0f, targetRadius);
        return Math.Clamp(TacticalFactor * d + TacticalMargin, OrbitCamera.DefaultDistance, OrbitCamera.MaxDistance);
    }

    /// <summary>Anteil des halben Bildes (je Achse), innerhalb dessen das Ziel nach dem Taktikzoom liegen soll (Rand für HUD-Leisten).</summary>
    public const float TacticalFill = 0.72f;

    /// <summary>
    /// Taktikzoom mit der wirklichen Kameralage: kleinster Kameraabstand ab dem Standardabstand (Schritte ×1,03), bei dem das Ziel — Vektor Schiff → Ziel
    /// (<paramref name="dx"/>, <paramref name="dz"/>) plus <paramref name="targetRadius"/> — bei Blickwinkel <paramref name="yawDeg"/>/<paramref name="pitchDeg"/> und senkrechtem
    /// Öffnungswinkel <paramref name="fovDeg"/> innerhalb von <see cref="TacticalFill"/> des halben Bildes liegt (das Schiff steht in der Bildmitte). Die Neigung der
    /// Kamera verkürzt die Tiefe auf dem Boden — ein Ziel in Blickrichtung braucht deutlich mehr Abstand als eines seitlich. Höchstens
    /// <see cref="OrbitCamera.MaxDistance"/>.
    /// </summary>
    public static float TacticalDistance(float dx, float dz, float yawDeg, float pitchDeg, float fovDeg, float aspect, float targetRadius = 0f)
    {
        float g = MathF.Sqrt(dx * dx + dz * dz);
        if (!float.IsFinite(g)) return OrbitCamera.DefaultDistance;
        if (g > 1e-3f) { float k = (g + MathF.Max(0f, targetRadius)) / g; dx *= k; dz *= k; }
        float yaw = yawDeg * MathF.PI / 180f, pitch = pitchDeg * MathF.PI / 180f;
        // Bodenachsen: f = Richtung Kamera → Schiff, l = seitlich
        float fx = -MathF.Sin(yaw), fz = -MathF.Cos(yaw);
        float tf = dx * fx + dz * fz, tl = dx * -fz + dz * fx;
        float tanHalf = MathF.Tan(fovDeg * 0.5f * MathF.PI / 180f);
        for (float a = OrbitCamera.DefaultDistance; a < OrbitCamera.MaxDistance; a *= 1.03f)
        {
            float b = a * MathF.Cos(pitch), h = a * MathF.Sin(pitch);
            float depth = ((tf + b) * b + h * h) / a, y = tf * h / a;
            if (depth <= 0.5f) continue;
            if (MathF.Abs(y / depth) / tanHalf <= TacticalFill && MathF.Abs(tl / depth) / (tanHalf * MathF.Max(0.5f, aspect)) <= TacticalFill) return a;
        }
        return OrbitCamera.MaxDistance;
    }

    // ───────── Modell-LOD und Marker ─────────

    /// <summary>Modell-LOD nach Schiffsgröße: bis zu diesem Kameraabstand das Vollmodell (S 220, M 400, L 700, XL 1000 m).</summary>
    public static float ModelLodDistance(SlotSize size) => size switch { SlotSize.S => 220f, SlotSize.M => 400f, SlotSize.L => 700f, _ => 1000f };

    /// <summary>Mindestgröße der Marker/LOD-Körper in Bildpunkten.</summary>
    public const float MarkerMinPixels = 14f;

    /// <summary>
    /// Weltgröße (Durchmesser, m), die in <paramref name="viewHeightPx"/> hohem Bild bei Kameraabstand <paramref name="cameraDistance"/> und senkrechtem Öffnungswinkel
    /// <paramref name="fovDeg"/> genau <paramref name="pixels"/> Bildpunkte misst (die kleinste darstellbare Marker-Größe).
    /// </summary>
    public static float MinWorldSize(float pixels, float cameraDistance, float fovDeg, float viewHeightPx)
    {
        if (viewHeightPx <= 1f || cameraDistance <= 0f) return 0f;
        float visible = 2f * cameraDistance * MathF.Tan(fovDeg * 0.5f * MathF.PI / 180f);
        return pixels / viewHeightPx * visible;
    }

    /// <summary>Obergrenze von <see cref="EffectScale"/>.</summary>
    public const float MaxEffectScale = 6f;

    /// <summary>Maßstab für Strahlbreite, Raketen und Treffereffekte: Kameraabstand ÷ Standardabstand 45, mindestens 1, höchstens <see cref="MaxEffectScale"/>.</summary>
    public static float EffectScale(float cameraDistance) =>
        Math.Clamp((float.IsFinite(cameraDistance) ? cameraDistance : 0f) / OrbitCamera.DefaultDistance, 1f, MaxEffectScale);

    // ───────── Strahl, Leuchtspur, Raketenwarnung ─────────

    /// <summary>Wachstumsgeschwindigkeit der Laserstrahlen (m/s, nur Anzeige).</summary>
    public const float BeamSpeed = 1200f;
    /// <summary>Geschwindigkeit der Leuchtspur kinetischer Geschosse (m/s, nur Anzeige).</summary>
    public const float TracerSpeed = 450f;

    /// <summary>Flugzeit der Spitze über <paramref name="length"/> m mit <paramref name="speed"/> m/s (Sekunden).</summary>
    public static float TravelSeconds(float length, float speed) => speed <= 0f ? 0f : MathF.Max(0f, length) / speed;

    /// <summary>Anteil (0..1) der Strecke, den die Spitze nach <paramref name="elapsed"/> Sekunden erreicht hat.</summary>
    public static float TipFraction(float elapsed, float length, float speed)
    {
        float t = TravelSeconds(length, speed);
        return t <= 1e-4f ? 1f : Math.Clamp(elapsed / t, 0f, 1f);
    }

    /// <summary>Warntext zur Rakete: „Rakete in n s“ (aufgerundet, mindestens 1).</summary>
    public static string MissileWarning(float secondsLeft) => $"Rakete in {Math.Max(1, (int)MathF.Ceiling(secondsLeft))} s";
}
