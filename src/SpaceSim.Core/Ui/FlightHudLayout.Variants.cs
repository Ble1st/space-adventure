namespace SpaceSim.Core.Ui;

/// <summary>
/// UI-Vorschläge (docs/UI-VORSCHLAEGE.md): Ansichtsvarianten des Flug-HUD zum Vergleich. <see cref="Current"/> ist die heutige Oberfläche (Vorgabe).
/// </summary>
public enum HudVariant
{
    /// <summary>Heutige Oberfläche (HUD-Neu/UI-Umbau) — unverändert.</summary>
    Current = 0,
    /// <summary>V1 „Minimal“: keine Kopfleiste, kleine Statusbalken oben links, Kampftasten nur im Gefecht, Symboltasten statt beschrifteter Zeilen.</summary>
    Minimal = 1,
    /// <summary>V2 „Kompakt-Cluster“: schmale Infoleiste oben, links ein Bewegungs-Cluster, rechts ein Kampf-/Aktions-Cluster, Zielkarte einklappbar.</summary>
    Cluster = 2,
    /// <summary>V3 „Radial/kontextuell“: eine Aktionstaste unten Mitte klappt einen Ring auf, Statusring oben links, sehr durchsichtige Flächen.</summary>
    Radial = 3,
}

/// <summary>
/// UI-Vorschläge: Zustand, nach dem die schlanken Varianten Tasten zeigen oder verbergen (die heutige Oberfläche ignoriert ihn).
/// <paramref name="Combat"/>: Gefecht, Gegner im Sektor oder Angriffsziel gewählt; <paramref name="Target"/>: Ziel gewählt; <paramref name="CardOpen"/>:
/// Zielkarte aufgeklappt (V2); <paramref name="RadialOpen"/>: Aktionsring offen (V3).
/// </summary>
/// <paramref name="Weapons"/>: ein angreifbares Ziel (Station/Tor) ist gewählt — FEUER und die Waffengruppen stehen bereit („ein Tipp auf FEUER“), die
/// übrigen Kampftasten erst mit <paramref name="Combat"/>.
public readonly record struct HudContext(bool Combat = false, bool Target = false, bool CardOpen = false, bool RadialOpen = false, bool Weapons = false)
{
    /// <summary>Ungünstigster Fall für <see cref="FlightHudLayout.FitFactor"/>: alles sichtbar.</summary>
    public static HudContext Worst => new(true, true, true, true, true);
}

public sealed partial class FlightHudLayout
{
    /// <summary>Ansichtsvariante dieser Anordnung.</summary>
    public HudVariant Variant { get; private init; }

    /// <summary>Kantenmaß der Symboltasten in den schlanken Varianten (≥ <see cref="Tap"/>).</summary>
    public const float SlimTap = 64f, SlimStep = 72f;
    /// <summary>Höhe der kleinen Statusanzeige (V1) ohne/mit Hitzezeile.</summary>
    public const float MiniStatusH = 66f, MiniHeatH = 12f;
    /// <summary>V2: Höhe der Infoleiste; V3: Kantenmaß des Statusrings.</summary>
    public const float StripH = 48f, RingSize = 104f;

    void Hide(HudItem i) { Set(i, 0, 0, 0, 0); _hidden.Add(i); }

    static readonly HudItem[] CombatIcons = { HudItem.NextEnemy, HudItem.AimAssist, HudItem.AutoFire, HudItem.Surrender, HudItem.Attack };

    void FillVariant(HudVariant v, UiRect a, int groups, int bays, bool expanded, bool fire, bool heat, bool shield, HudContext ctx)
    {
        ChipBelowStatus = false;
        foreach (var it in new[] { HudItem.Map, HudItem.Comms, HudItem.ReverseLabel }) Hide(it);
        Set(HudItem.ScanPanel, a.X + 10, a.Y + 44, MathF.Min(450f, MathF.Max(300f, a.W * 0.38f)), MathF.Max(0f, a.H - 44 - 10 - SlimTap - 8));
        switch (v)
        {
            case HudVariant.Minimal: FillMinimal(a, groups, bays, expanded, fire, heat, shield, ctx); break;
            case HudVariant.Cluster: FillCluster(a, groups, bays, expanded, fire, heat, shield, ctx); break;
            default: FillRadial(a, groups, bays, expanded, fire, heat, shield, ctx); break;
        }
        CountOverflow(a);
    }

    /// <summary>Lagezeilen (Lage, Fahndung, Brand, Auftrag, Route) untereinander ab <paramref name="y"/>.</summary>
    void Lines(float x, float y, float w)
    {
        Set(HudItem.Security, x, y, w, 18);
        Set(HudItem.Wanted, x, y + 20, w, 18);
        Set(HudItem.Fire, x, y + 40, w, 18);
        Set(HudItem.Mission, x, y + 60, w, 18);
        Set(HudItem.Route, x, y + 80, w, 18);
    }

    /// <summary>Einzelschächte (aufgeklappt) in einem Raster von rechts nach links in <paramref name="r"/>; sonst alle verborgen.</summary>
    void Bays(UiRect r, int bays, bool expanded)
    {
        if (!expanded || bays <= 0) { for (int b = 0; b < MaxBays; b++) Hide(HudItem.Bay0 + b); return; }
        int rows = Math.Max(1, (int)MathF.Floor((r.H + 8f) / CellStepY));
        int cols = (int)MathF.Ceiling(bays / (float)rows);
        float cellW = MathF.Min(CellW, (r.W - (cols - 1) * 8f) / Math.Max(1, cols));
        // schmaler als 150 kürzt die Schachtzeilen („Las…“, „Turm ·…“, ui-check) — dann lieber kleinerer Faktor (FitFactor)
        if (cellW < 150f) { Overflow++; cellW = 150f; }
        for (int b = 0; b < MaxBays; b++)
        {
            if (b >= bays) { Hide(HudItem.Bay0 + b); continue; }
            int col = b / rows, row = b % rows;
            Set(HudItem.Bay0 + b, r.Right - cellW - col * (cellW + 8f), r.Y + row * CellStepY, cellW, CellH);
        }
    }

    /// <summary>Zellen <paramref name="cw"/> × <paramref name="ch"/> in Spalten von rechts nach links, je Spalte von unten nach oben (oder von oben, <paramref name="down"/>).</summary>
    sealed class Packer
    {
        readonly UiRect _r; readonly float _cw, _ch, _step; readonly bool _down; readonly int _rows;
        int _n;
        public float Left { get; private set; }
        public Packer(UiRect r, float cw, float ch, bool down)
        {
            _r = r; _cw = cw; _ch = ch; _step = ch + 8f; _down = down;
            _rows = Math.Max(1, (int)MathF.Floor((r.H + 8f) / _step));
            Left = r.Right;
        }
        public UiRect Next()
        {
            int col = _n / _rows, row = _n % _rows; _n++;
            float x = _r.Right - _cw - col * (_cw + 8f);
            float y = _down ? _r.Y + row * _step : _r.Bottom - _ch - row * _step;
            Left = MathF.Min(Left, x);
            return new UiRect(x, y, _cw, _ch);
        }
    }

    // ───────────────────────── V1 „Minimal“ ─────────────────────────
    void FillMinimal(UiRect a, int groups, int bays, bool expanded, bool fire, bool heat, bool shield, HudContext ctx)
    {
        float x0 = a.X, y0 = a.Y, x1 = a.Right, y1 = a.Bottom;
        Hide(HudItem.TopBar);
        // oben rechts: drei Symboltasten ohne Leiste, Kasse links davon als schlichter Text
        float ix = x1 - 6f - SlimTap;
        foreach (var it in new[] { HudItem.Hamburger, HudItem.Fast, HudItem.Command }) { Set(it, ix, y0 + 4, SlimTap, SlimTap); ix -= SlimTap + 6f; }
        Set(HudItem.Credits, ix + SlimTap + 6f - 8f - 150f, y0 + 8, 150, 28);
        Set(HudItem.Chip, x0 + 8, y0 + 4, MathF.Min(330f, _rects[HudItem.Credits].X - 16f - x0), 30);
        // oben links: kleine Statusbalken, darunter die Lagezeilen
        float sh = MiniStatusH + (heat ? MiniHeatH : 0f);
        Set(HudItem.Status, x0 + 10, y0 + 38, 196, sh);
        Lines(x0 + 10, y0 + 38 + sh + 6, MathF.Min(360f, a.W * 0.32f));
        // Zielkarte nur mit Ziel, schmal
        if (ctx.Target) Set(HudItem.Card, x1 - 10 - 290, y0 + 74, 290, 64); else Hide(HudItem.Card);
        // unten links: Menü ◀ ▶; unten rechts: RÜCK + Regler; darüber Autopilot/Auto-Mining als Symboltasten
        float by = y1 - 10 - SlimTap;
        Set(HudItem.Scan, x0 + 10, by, SlimTap, SlimTap);
        Set(HudItem.TurnLeft, x0 + 82, by, 72, SlimTap);
        Set(HudItem.TurnRight, x0 + 160, by, 72, SlimTap);
        float sliderW = MathF.Min(300f, MathF.Max(220f, a.W * 0.22f));
        Set(HudItem.Slider, x1 - 10 - sliderW, y1 - 10 - 80, sliderW, 80);
        Set(HudItem.Reverse, _rects[HudItem.Slider].X - 8 - SlimTap, by, SlimTap, SlimTap);
        float ay = _rects[HudItem.Slider].Y - 8 - SlimTap;
        Set(HudItem.AutoMine, x1 - 10 - SlimTap, ay, SlimTap, SlimTap);
        Set(HudItem.Autopilot, x1 - 10 - 2 * SlimTap - 8, ay, SlimTap, SlimTap);
        // Kontexttaste unten Mitte (nur sichtbar, wenn es etwas zu tun gibt — die Ansicht blendet sie sonst aus)
        float lo = _rects[HudItem.TurnRight].Right + 10f, hi = _rects[HudItem.Reverse].X - 10f;
        float cw = MathF.Max(0f, MathF.Min(320f, hi - lo));
        float cx = Math.Clamp((x0 + x1) / 2f - cw / 2f, lo, MathF.Max(lo, hi - cw));
        Set(HudItem.Context, cx, by, cw, SlimTap);
        Set(HudItem.HitWarning, lo, by - 62, MathF.Max(0f, MathF.Min(hi, _rects[HudItem.Autopilot].X - 8f) - lo), 26);
        Set(HudItem.Escape, lo, by - 32, _rects[HudItem.HitWarning].W, 20);
        Hide(HudItem.Radial);
        // rechte Spalten: oben ⚡ (+ Schild); Kampftasten, FEUER und Waffengruppen nur im Gefecht
        float top = (ctx.Target ? _rects[HudItem.Card].Bottom : y0 + 4 + SlimTap) + 8f;
        var rail = new UiRect(x1 - 10 - 400, top, 400, ay - 8 - top);
        var p = new Packer(rail, SlimTap, SlimTap, down: true);
        // FEUER zuerst (unten rechts in der Spalte, zwei Zellen hoch)
        bool showFire = fire && ctx.Combat;
        int rowsAvail = Math.Max(1, (int)MathF.Floor((rail.H + 8f) / SlimStep));
        float colRight = rail.Right;
        if (showFire && rowsAvail >= 2)
        {
            float fy = rail.Bottom - 2 * SlimTap - 8;
            Set(HudItem.FireBtn, colRight - SlimTap * 2 - 8, fy, SlimTap * 2 + 8, SlimTap * 2 + 8);
        }
        else Hide(HudItem.FireBtn);
        var icons = new List<HudItem> { HudItem.Power };
        if (shield) icons.Add(HudItem.ShieldFocus); else Hide(HudItem.ShieldFocus);
        if (ctx.Combat) icons.AddRange(CombatIcons); else foreach (var c in CombatIcons) Hide(c);
        // Symbole von oben nach unten in Spalten von rechts; den FEUER-Block (zwei Spalten unten) überspringen
        var fireR = Has(HudItem.FireBtn) && !Hidden(HudItem.FireBtn) ? _rects[HudItem.FireBtn] : (UiRect?)null;
        float minX = x1;
        foreach (var it in icons)
        {
            UiRect r;
            int guard = 0;
            do { r = p.Next(); } while (fireR is { } f && r.Intersects(f, 2f) && ++guard < 40);
            Set(it, r.X, r.Y, r.W, r.H); minX = MathF.Min(minX, r.X);
        }
        if (fireR is { } fr) minX = MathF.Min(minX, fr.X);
        // Waffen-/Gerätegruppen: Spalte links der Symbolspalten, von unten nach oben (ohne Gefecht nur die Geräte, d. h. bei fire = false)
        var gcol = new UiRect(minX - 8 - 128, top, 128, ay - 8 - top);
        var gp = new Packer(gcol, 128, SlimTap, down: false);
        bool showGroups = !fire || ctx.Combat;
        float gLeft = minX;
        for (int g = 0; g < MaxGroups; g++)
        {
            if (g < groups && showGroups && !(expanded && bays > 0)) { var r = gp.Next(); Set(HudItem.Group0 + g, r.X, r.Y, r.W, r.H); gLeft = MathF.Min(gLeft, r.X); }
            else Hide(HudItem.Group0 + g);
        }
        if (bays >= 2 && showGroups) { var r = gp.Next(); Set(HudItem.Expand, r.X, r.Y, r.W, r.H); gLeft = MathF.Min(gLeft, r.X); }
        else Hide(HudItem.Expand);
        float bl = _rects[HudItem.Security].Right + 8, bt = y0 + 4 + SlimTap + 8;
        float br = ctx.Target ? MathF.Min(gLeft, _rects[HudItem.Card].X) : gLeft;
        Bays(new UiRect(bl, bt, MathF.Max(0f, br - 8 - bl), ay - 8 - bt), bays, expanded);
        if (expanded && bays > 0) { _hidden.Add(HudItem.Context); _hidden.Add(HudItem.HitWarning); _hidden.Add(HudItem.Escape); }
    }

    // ───────────────────────── V2 „Kompakt-Cluster“ ─────────────────────────
    void FillCluster(UiRect a, int groups, int bays, bool expanded, bool fire, bool heat, bool shield, HudContext ctx)
    {
        float x0 = a.X, y0 = a.Y, x1 = a.Right, y1 = a.Bottom;
        // Nutzerentscheidung (V2 mit V1): FEUER und Kampftasten nur im Gefecht bzw. mit feindlichem Ziel/Warnung (Gruppen filtert die Ansicht);
        // ⚡, Schild und Angriff (Ziel gewählt) bleiben
        fire = fire && (ctx.Combat || ctx.Weapons);
        // oben: schmale Infoleiste (Sektor · Status · Kasse), rechts davon die drei Symboltasten
        float ix = x1 - 4f - SlimTap;
        foreach (var it in new[] { HudItem.Hamburger, HudItem.Fast, HudItem.Command }) { Set(it, ix, y0 + 2, SlimTap, SlimTap); ix -= SlimTap + 4f; }
        float barR = ix + SlimTap + 4f - 6f;
        Set(HudItem.TopBar, x0, y0, barR - x0, StripH);
        float chipW = MathF.Min(240f, (barR - x0) * 0.28f);
        Set(HudItem.Chip, x0 + 8, y0 + 3, chipW, StripH - 6);
        Set(HudItem.Credits, barR - 8 - 140, y0, 140, SlimTap);   // Geldverlauf: Tipp-Fläche in voller Tastenhöhe (die Zahl steht in den oberen StripH)
        float stX = x0 + 8 + chipW + 8, stW = MathF.Max(0f, _rects[HudItem.Credits].X - 8 - stX);
        // Tippfläche (Inventar) 64 hoch — die Balken stehen in den oberen 42 (der Leiste), darunter ist die Fläche durchsichtig
        Set(HudItem.Status, stX, y0, stW, SlimTap);
        Lines(x0 + 10, y0 + SlimTap + 6, MathF.Min(380f, a.W * 0.34f));
        // Zielkarte rechts unter den Symboltasten — eingeklappt nur eine Zeile, angetippt voll
        float cardTop = y0 + 2 + SlimTap + 6;
        if (ctx.Target) Set(HudItem.Card, x1 - 10 - 330, cardTop, 330, ctx.CardOpen ? 118 : SlimTap); else Hide(HudItem.Card);   // aufgeklappt so breit wie die alte Zielkarte (Zeilen 246, Radar)
        // ── linker Daumen-Cluster: unten Menü ◀ ▶ RÜCK, darüber der Regler, darüber Autopilot | Auto-Mining ──
        float by = y1 - 10 - 68;
        Set(HudItem.Scan, x0 + 10, by, SlimTap, 68);
        Set(HudItem.TurnLeft, x0 + 82, by, 76, 68);
        Set(HudItem.TurnRight, x0 + 166, by, 76, 68);
        Set(HudItem.Reverse, x0 + 250, by, SlimTap, 68);
        float cl = 304f;
        Set(HudItem.Slider, x0 + 10, by - 8 - 80, cl, 80);
        float half = (cl - 8f) / 2f;
        float ay = _rects[HudItem.Slider].Y - 8 - SlimTap;
        Set(HudItem.Autopilot, x0 + 10, ay, half, SlimTap);
        Set(HudItem.AutoMine, x0 + 10 + half + 8, ay, half, SlimTap);
        // Scanliste/Funk (offen) zwischen Lagezeilen-Beginn und der linken Insel — nie über Autopilot/Regler (die lägen darüber und schluckten die Tipps)
        var sp = _rects[HudItem.ScanPanel];
        Set(HudItem.ScanPanel, sp.X, y0 + SlimTap + 6, sp.W, MathF.Max(0f, ay - 8 - (y0 + SlimTap + 6)));
        // ── rechter Daumen-Cluster: FEUER in der Ecke, Gruppen links daneben, Symboltasten darüber ──
        float fs = 128f;
        if (fire) Set(HudItem.FireBtn, x1 - 10 - fs, y1 - 10 - fs, fs, fs); else Hide(HudItem.FireBtn);
        float gRight = fire ? x1 - 10 - fs - 8 : x1 - 10;
        var gp = new Packer(new UiRect(gRight - 120, y0, 120, y1 - 10 - y0), 120, SlimTap, down: false);
        float gLeft = gRight;
        int gn = 0;
        for (int g = 0; g < MaxGroups; g++)
        {
            if (g < groups) { var r = gp.Next(); Set(HudItem.Group0 + g, r.X, r.Y, r.W, r.H); gLeft = MathF.Min(gLeft, r.X); gn++; }
            else Hide(HudItem.Group0 + g);
        }
        if (bays >= 2) { var r = gp.Next(); Set(HudItem.Expand, r.X, r.Y, r.W, r.H); gLeft = MathF.Min(gLeft, r.X); gn++; }
        else Hide(HudItem.Expand);
        // Symboltasten über FEUER und den Gruppen: Spalten von rechts, je von unten nach oben
        float iconsTop = (ctx.Target ? cardTop + (ctx.CardOpen ? 118 : SlimTap) : cardTop) + 8f;
        var icons = new List<HudItem> { HudItem.Power };
        if (shield) icons.Add(HudItem.ShieldFocus); else Hide(HudItem.ShieldFocus);
        if (ctx.Combat) icons.AddRange(CombatIcons);
        else { foreach (var ci in CombatIcons) if (ci != HudItem.Attack) Hide(ci); icons.Add(HudItem.Attack); }
        float groupsTop = gn > 0 ? y1 - 10 - gn * SlimStep + 8f : y1 - 10;
        float fireTop = fire ? y1 - 10 - fs : y1 - 10;
        float iconsBottom = MathF.Min(groupsTop, fireTop) - 8f;
        // erst über FEUER und Gruppen (so breit wie beide), was dort keinen Platz hat, in Spalten links der Gruppen
        float upW = MathF.Max(SlimTap, x1 - 10 - gLeft);
        int upCols = Math.Max(1, (int)MathF.Floor((upW + 8f) / SlimStep)), upRows = (int)MathF.Floor((iconsBottom - iconsTop + 8f) / SlimStep);
        int upCap = Math.Max(0, upRows) * upCols;
        var ip = new Packer(new UiRect(x1 - 10 - upW, iconsTop, upW, MathF.Max(0f, iconsBottom - iconsTop)), SlimTap, SlimTap, down: false);
        var lp = new Packer(new UiRect(x1 - 10 - upW - 8 - 3 * SlimStep + 8, iconsTop, 3 * SlimStep - 8, y1 - 10 - iconsTop), SlimTap, SlimTap, down: false);
        float iLeft = x1;
        for (int i = 0; i < icons.Count; i++) { var r = i < upCap ? ip.Next() : lp.Next(); Set(icons[i], r.X, r.Y, r.W, r.H); iLeft = MathF.Min(iLeft, r.X); }
        // Mitte unten: Kontexttaste zwischen den Clustern; darüber Beschuss-/Fluchtzeile
        float lo = x0 + 10 + cl + 12, hi = gLeft - 12;
        foreach (var it in icons) if (_rects[it].Bottom > y1 - 10 - SlimTap - 8f) hi = MathF.Min(hi, _rects[it].X - 12);
        float cw = MathF.Max(0f, MathF.Min(330f, hi - lo));
        float cx = Math.Clamp((x0 + x1) / 2f - cw / 2f, lo, MathF.Max(lo, hi - cw));
        Set(HudItem.Context, cx, y1 - 10 - SlimTap, cw, SlimTap);
        float wr = MathF.Min(gLeft, iLeft) - 12;
        Set(HudItem.HitWarning, lo, y1 - 10 - SlimTap - 62, MathF.Max(0f, wr - lo), 26);
        Set(HudItem.Escape, lo, y1 - 10 - SlimTap - 32, MathF.Max(0f, wr - lo), 20);
        Hide(HudItem.Radial);
        float bl = _rects[HudItem.Security].Right + 8, bt = y0 + 2 + SlimTap + 8;
        float br = MathF.Min(gLeft, iLeft);
        if (ctx.Target) br = MathF.Min(br, _rects[HudItem.Card].X);
        Bays(new UiRect(bl, bt, MathF.Max(0f, br - 8 - bl), y1 - 10 - SlimTap - 8 - bt), bays, expanded);
        if (expanded && bays > 0) { _hidden.Add(HudItem.Context); _hidden.Add(HudItem.HitWarning); _hidden.Add(HudItem.Escape); }
    }

    // ───────────────────────── V3 „Radial/kontextuell“ ─────────────────────────
    /// <summary>Tasten im Aktionsring (V3), innen nach außen.</summary>
    public static readonly HudItem[] RadialItems =
    {
        HudItem.Autopilot, HudItem.AutoMine, HudItem.Power, HudItem.ShieldFocus, HudItem.Command,
        HudItem.NextEnemy, HudItem.AimAssist, HudItem.AutoFire, HudItem.Surrender, HudItem.Attack, HudItem.Fast, HudItem.Hamburger, HudItem.Expand,
    };

    void FillRadial(UiRect a, int groups, int bays, bool expanded, bool fire, bool heat, bool shield, HudContext ctx)
    {
        float x0 = a.X, y0 = a.Y, x1 = a.Right, y1 = a.Bottom;
        Hide(HudItem.TopBar);
        Set(HudItem.Chip, x0 + 8, y0 + 4, MathF.Min(320f, a.W * 0.3f), 30);
        Set(HudItem.Credits, x1 - 10 - 170, y0 + 6, 170, 28);
        // Statusring oben links, Lagezeilen rechts daneben
        Set(HudItem.Status, x0 + 10, y0 + 38, RingSize, RingSize);
        float cw0 = MathF.Min(330f, a.W - 2 * 360f);
        float lx = x0 + 10 + RingSize + 8;
        Lines(lx, y0 + 40, MathF.Max(160f, MathF.Min(340f, (x0 + x1) / 2f - cw0 / 2f - 8f - lx)));
        // Zielkarte schwebend oben Mitte, nur mit Ziel
        if (ctx.Target) Set(HudItem.Card, (x0 + x1) / 2f - cw0 / 2f, y0 + 36, cw0, 62); else Hide(HudItem.Card);
        // links: senkrechter Regler; unten links ☰ ◀ ▶ RÜCK
        float by = y1 - 10 - SlimTap;
        Set(HudItem.Scan, x0 + 10, by, SlimTap, SlimTap);
        Set(HudItem.TurnLeft, x0 + 82, by, 72, SlimTap);
        Set(HudItem.TurnRight, x0 + 160, by, 72, SlimTap);
        Set(HudItem.Reverse, x0 + 240, by, SlimTap, SlimTap);
        float sTop = y0 + 38 + RingSize + 8 + 104;   // unter Ring und Lagezeilen
        Set(HudItem.Slider, x0 + 10, sTop, SlimTap, MathF.Max(120f, by - 8 - sTop));
        // unten rechts FEUER, Gruppen darüber
        float fs = 120f;
        if (fire) Set(HudItem.FireBtn, x1 - 10 - fs, y1 - 10 - fs, fs, fs); else Hide(HudItem.FireBtn);
        var gp = new Packer(new UiRect(x1 - 10 - fs, y0 + 40, fs, (fire ? y1 - 10 - fs - 8 : y1 - 10) - (y0 + 40)), fs, SlimTap, down: false);
        float gLeft = x1 - 10 - fs;
        for (int g = 0; g < MaxGroups; g++)
        {
            if (g < groups) { var r = gp.Next(); Set(HudItem.Group0 + g, r.X, r.Y, r.W, r.H); gLeft = MathF.Min(gLeft, r.X); }
            else Hide(HudItem.Group0 + g);
        }
        // Aktionstaste unten Mitte; der Ring öffnet nach oben (200° … 340°)
        float hub = 88f;
        float hx = (x0 + x1) / 2f, hy = y1 - 10 - hub / 2f;
        Set(HudItem.Radial, hx - hub / 2f, y1 - 10 - hub, hub, hub);
        var items = RadialItems.Where(i => (i != HudItem.ShieldFocus || shield) && (i != HudItem.Expand || bays >= 2)).ToList();
        if (!shield) Hide(HudItem.ShieldFocus);
        if (bays < 2) Hide(HudItem.Expand);
        float[] radii = { 116f, 196f, 276f };
        int[] counts = { 4, 7, 9 };
        int k = 0;
        for (int ring = 0; ring < radii.Length && k < items.Count; ring++)
        {
            int n = Math.Min(counts[ring], items.Count - k);
            for (int j = 0; j < n; j++, k++)
            {
                float ang = n == 1 ? 270f : 200f + 140f * j / (n - 1);
                float rad = ang * MathF.PI / 180f;
                float cx = hx + MathF.Cos(rad) * radii[ring], cy = hy + MathF.Sin(rad) * radii[ring];
                Set(items[k], cx - SlimTap / 2f, cy - SlimTap / 2f, SlimTap, SlimTap);
                if (!ctx.RadialOpen) _hidden.Add(items[k]);
            }
        }
        for (; k < items.Count; k++) { Overflow++; Hide(items[k]); }
        // Kontexttaste mittig über der Aktionstaste (geschlossen); offen verdeckt der Ring sie
        float ctxW = MathF.Min(330f, a.W - 2 * (240f + SlimTap + 20f));
        Set(HudItem.Context, hx - ctxW / 2f, y1 - 10 - hub - 8 - SlimTap, ctxW, SlimTap);
        if (ctx.RadialOpen) _hidden.Add(HudItem.Context);
        float lo = x0 + 240 + SlimTap + 10, wr = gLeft - 10;
        Set(HudItem.HitWarning, lo, _rects[HudItem.Context].Y - 58, MathF.Max(0f, wr - lo), 26);
        Set(HudItem.Escape, lo, _rects[HudItem.Context].Y - 28, MathF.Max(0f, wr - lo), 20);
        if (ctx.RadialOpen) { _hidden.Add(HudItem.HitWarning); _hidden.Add(HudItem.Escape); }
        float bl = x0 + 90, bt = y0 + 150, bb = _rects[HudItem.Context].Y - 8;
        Bays(new UiRect(bl, bt, MathF.Max(0f, gLeft - 8 - bl), MathF.Max(0f, bb - bt)), bays, expanded && !ctx.RadialOpen);
        if (expanded && bays > 0 && !ctx.RadialOpen) { _hidden.Add(HudItem.Context); _hidden.Add(HudItem.HitWarning); _hidden.Add(HudItem.Escape); }
    }

    static float FitFactorVariant(float w1, float h1, UiInsets safe1, int groups, int bays, float wanted, bool heat, bool shield, HudVariant v)
    {
        if (wanted <= 1f) return MathF.Max(1f, wanted <= 0f ? 1f : wanted);
        for (int k = (int)MathF.Round(wanted * 100f); k > 100; k--)
        {
            float f = k / 100f;
            var s = new UiInsets(safe1.Left / f, safe1.Top / f, safe1.Right / f, safe1.Bottom / f);
            bool ok = true;
            foreach (var ctx in new[] { HudContext.Worst, default, new HudContext(Combat: true, Target: true) })
                foreach (bool ex in new[] { false, true })
                    if (Compute(w1 / f, h1 / f, s, groups, bays, ex, true, heat, shield, v, ctx).Overflow != 0) ok = false;
            if (ok) return f;
        }
        return 1f;
    }
}
