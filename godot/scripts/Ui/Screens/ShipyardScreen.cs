using System;
using System.Linq;
using Godot;
using SpaceAdventure.Ui.Kit;
using SpaceSim.Core.Model;
using SpaceSim.Core.Services;
using SpaceSim.Core.Simulation;
using static SpaceAdventure.Ui.Kit.UiKit;

namespace SpaceAdventure.Ui.Screens;

/// <summary>
/// Dock-Bereich „Werft“ (UI.md Abschnitt 3, Phase 5c): die kaufbaren Schiffsmodelle der Station – Zeilen ausschließlich aus
/// <see cref="IStationService.Offers"/> des Dienstes „shipdealer“ („buy:&lt;Modell&gt;“), Kauf nur über
/// <see cref="IStationService.Execute"/>. Je Modell Preis, Werte (ShipStats des Werks-Fits) und Material aus
/// <see cref="ShipDealerService.Quote"/>: was im Stationslager liegt und was fehlt. Kleine Schiffe gibt es auch an der
/// Handelsstation. Nach dem Kauf fliegt der Spieler das neue Schiff, das alte bleibt im Hangar dieser Station.
/// Bauauftrag an der Werft (docs/SCHIFFE.md): fehlen Teile, heißt die Taste „In Auftrag geben“ („order:&lt;Kaufschlüssel&gt;“); die eigenen Aufträge
/// dieser Werft stehen oben als Karten (Teile n/m → Montage m:ss → abholbereit) mit „Abholen“ (Restzahlung) bzw. „Stornieren“ (zwei Tipps).
/// </summary>
public sealed partial class ShipyardScreen : DockAreaScreen, ISessionScreen
{
	public override string Id => "dock.shipyard";
	/// <summary>Gerätetest Phase 27: Auswahl und Meldung bei neuer Sitzung zurücksetzen.</summary>
	public void ResetSession() { _message = ""; _msgOk = true; _scrollV = 0; }
	public ShipyardScreen() => AreaId = DockAreas.Shipyard;
	/// <summary>Runde 25 (Gerätetest f01: die Kaufmeldung stand beim nächsten Besuch noch da): beim Öffnen gilt nur die Erklärzeile.</summary>
	protected override void OnOpen() { _message = ""; _msgOk = true; }

	/// <summary>Wird nach jedem Execute ausgelöst (true = Erfolg) – Main spielt den Ton und übernimmt das neue Schiff.</summary>
	public event Action<bool>? Executed;

	string _message = "";
	bool _msgOk = true;
	int _rows, _locked;
	ScrollContainer? _scroll;
	int _scrollV;

	IStationService? Service =>
		Ctx.Services.ForStation(Ctx.U, Ctx.Station).FirstOrDefault(s => s.Key == ShipDealerService.ServiceKey);
	/// <summary>Schiffshändler: fertige Schiffe sofort (Dienst „shipstock“; Kolonie, Hütten, Gasraffinerie, Handelsstation).</summary>
	IStationService? StockService =>
		Ctx.Services.ForStation(Ctx.U, Ctx.Station).FirstOrDefault(s => s.Key == ShipStockService.ServiceKey);

	protected override void Rebuild()
	{
		if (_scroll != null && IsInstanceValid(_scroll)) _scrollV = _scroll.ScrollVertical;
		base.Rebuild();
		if (_scroll != null) _scroll.ScrollVertical = _scrollV;
	}

	protected override void BuildContent(Control inner)
	{
		var u = Ctx.U;
		float w = inner.Size.X > 0 ? inner.Size.X : 1020f;
		_rows = 0;
		_locked = 0;
		_buy.Clear();
		_orderButtons.Clear();
		_orderStatus.Clear();
		_stockStatus.Clear();
		_scroll = null;
		var svc = Service;
		var stockSvc = StockService;
		float assembly = u.StationTypes.TryGetValue(Ctx.Station.TypeKey, out var t) && t.ShipDealer is { } sd ? sd.Assembly : 0f;
		// Tankanzeige-Runde (ui-check 2340×1080 bei 1,15: Kopfzeile gekürzt): zweizeilig umbrechen statt kürzen
		WrappedText(inner, _message.Length > 0 ? _message
			: svc is null && stockSvc is not null
				? $"Fertige Schiffe sofort: Werftpreis + {u.Rules.DealerMarkup * 100f:0}\u00A0% Händleraufschlag, Güteklasse steht schon fest. Verkauftes bestellt der Händler an einer Werft nach."
				: $"Preis = Bausatz + Module + {assembly * 100f:0}\u00A0% Montage. Güteklasse wird gewürfelt: {QualityOdds(u)}",
			0, 0, w, 14, _message.Length > 0 ? (_msgOk ? Green : Red) : new Color(Dim, 0.85f), 18);

		if (svc is null && stockSvc is null) { At(inner, Text("Diese Station verkauft keine Schiffe.", 16, new Color(Dim, 0.8f)), 0, 48, w, 26); return; }
		// Welle B (7): Kaufwarnung über der Befehlskapazität (Hinweis, kein Verbot) — aus dem Core (ShipyardWarning)
		float top = 42f;
		_warning = ShipyardWarning.For(u, Ctx.Ship) ?? "";
		// Fehlerrunde: gesucht/Krieg — die Station verkauft der Person keine Schiffe (Core TradeActions.PersonRefusal); Angebote bleiben sichtbar, Tasten erklären es
		_refusal = SpaceSim.Core.Trading.TradeActions.PersonRefusal(u, Ctx.Ship, Ctx.Station) ?? "";
		if (_refusal.Length > 0) top = WrappedText(inner, _refusal, 0, 42, w, 14, Red, 18) + 4f;
		else if (_warning.Length > 0) top = WrappedText(inner, "Hinweis: " + _warning, 0, 42, w, 14, Orange, 18) + 4f;
		_scroll = At(inner, new KitScroll { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }, 0, top, w, (inner.Size.Y > 0 ? inner.Size.Y : 520f) - top - 4);   // Runde 34: Höhe des Bereichs
		var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		box.AddThemeConstantOverride("separation", 6);
		_scroll.AddChild(box);
		// Schiffshändler: „Sofort lieferbar“ zuerst — je Vorratsmodell die fertigen Schiffe bzw. eine Ausverkauft-Karte mit dem Zustand aus dem Core
		if (stockSvc is not null)
		{
			box.AddChild(Text("Sofort lieferbar", 17, Cyan));
			var offers = stockSvc.Offers(u, Ctx.Station, Ctx.Ship);
			foreach (var model in ShipDealers.Models(u, Ctx.Station))
			{
				bool any = false;
				foreach (var item in ShipDealers.StockAt(u, Ctx.Station.Id).Where(i => i.ModelKey == model.Key))
				{
					var offer = offers.FirstOrDefault(x => x.Key == $"{ShipStockService.Prefix}{item.Id}");
					if (offer.Key is null) continue;
					box.AddChild(StockRow(offer, item, model, w - 14));
					_rows++;
					any = true;
				}
				if (!any) box.AddChild(SoldOutRow(model, w - 14));
			}
			if (svc is not null) box.AddChild(Text("Werft: auf Bestellung bauen", 17, Cyan));
		}
		if (svc is null) return;
		// Bauauftrag an der Werft: eigene Aufträge dieser Station zuerst
		foreach (var order in PlayerShipOrders.AtYard(u, Ctx.Station.Id)) box.AddChild(OrderRow(order, w - 14));
		foreach (var o in svc.Offers(u, Ctx.Station, Ctx.Ship))
		{
			// Baupläne des Spielers („blueprint:<Id>“) stehen wie Modelle in der Liste — gleiche Kaufregel, nur der Fit kommt aus dem Bauplan
			var q = ShipDealerService.BlueprintIdOf(o.Key) is int bpId and > 0 ? ShipDealerService.QuoteBlueprint(u, Ctx.Station, Ctx.Ship, bpId)
				: ShipDealerService.ModelKeyOf(o.Key) is { } key ? ShipDealerService.Quote(u, Ctx.Station, Ctx.Ship, key) : null;
			if (q is null) continue;
			box.AddChild(ModelRow(o, q, w - 14));
			_rows++;
		}
	}

	Control ModelRow(ServiceOffer o, ShipQuote q, float w)
	{
		var u = Ctx.U;
		bool can = o.Amount >= 1f;
		// Bauauftrag an der Werft: fehlen Teile (und das Modell ist erforscht), wird aus „Kaufen“ „In Auftrag geben“
		bool orderMode = !can && u.Rules.PlayerShipOrders && q.Locked is null && q.Missing.Count > 0;
		string? orderWhy = orderMode ? PlayerShipOrders.OrderIssue(u, Ctx.Station, Ctx.Ship, q) : null;
		bool canOrder = orderMode && orderWhy is null;
		var row = new Control { CustomMinimumSize = new Vector2(w, 112), MouseFilter = MouseFilterEnum.Pass };
		var bg = new Panel { MouseFilter = MouseFilterEnum.Ignore };
		bg.AddThemeStyleboxOverride("panel", Box(Card, can || canOrder ? Edge : new Color(Dim, 0.25f), 10, 1, 0));
		row.AddChild(bg);
		bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		At(row, new ShipSketch { MouseFilter = MouseFilterEnum.Ignore }, 8, 22, 64, 64);
		At(row, Text(o.Text, 18, White), 84, 4, w - 420, 26);
		var s = q.Stats;
		// Gerätetest Phase 27: „kein Laser“ meinte den Bergbaulaser — bei Kampfschiffen missverständlich; Waffen werden genannt
		int weapons = q.Fit.Count(k => k is not null && Ctx.U.Modules.TryGetValue(k, out var wm) && wm.IsWeapon);
		string caps = (s.Capabilities.HasFlag(Capability.Mining) ? "Bergbaulaser" : weapons > 0 ? "" : "kein Bergbaulaser")
			+ (weapons > 0 ? $"{(s.Capabilities.HasFlag(Capability.Mining) ? " · " : "")}{weapons} {(weapons == 1 ? "Waffe" : "Waffen")}" : "") + (s.CargoSolid > 0f || s.CargoLiquid > 0f
			? $" · fest {s.CargoSolid + s.CargoAny:0}/flüssig {s.CargoLiquid + s.CargoAny:0}" : "")
			+ (q.Model.Jobs.Count >= 2 ? " · Mehrzweck" : "");   // Phase 6: Multirole-Modell (KI wählt Handel oder Schürfen)
		At(row, Text($"Fracht {s.Cargo:0} m³ · Hülle {s.Hull:0} · Tempo {s.Speed:0.0}{(Ctx.U.Rules.FuelActive ? $" · Tank {s.FuelCapacity:0}" : "")} · {caps}", 14, Dim), 84, 32, w - 84 - 176, 22);   // Runde 34b (Handytest r34 g2: „Mehr…“): bis vor die Kauftaste (darunter), Schrift wird eingepasst
		string material = q.Missing.Count == 0
			? "Material im Lager: " + string.Join(", ", q.Materials.Select(n => $"{n.Units:0}× {u.Goods[n.Good].Name}"))
			: "Fehlt im Lager: " + string.Join(", ", q.Missing.Select(n => $"{n.Units:0}× {u.Goods[n.Good].Name}"));
		if (orderMode)
			material += canOrder
				? $" — Auftrag: Anzahlung {PlayerShipOrders.Deposit(u, o.Price):0} Cr, Montage {u.Rules.PlayerOrderAssemblyOf(q.Class.Size) / (SimClock.TicksPerSecond * 60f):0.#} min, sobald alle Teile da sind"
				: $" — Auftrag nicht möglich: {orderWhy}";
		// Phase 13: gesperrte Modelle bleiben sichtbar — statt des Materials steht, welche Forschung fehlt
		if (q.Locked is { } locked) material = $"Nicht erforscht: {Ctx.U.Research.LockOf(UnlockKind.Model, q.Model.Key)?.Name ?? locked} — die Fraktion dieser Werft muss es erst erforschen.";
		float matEnd = WrappedText(row, material, 84, 56, w - 84 - 190, 13, q.Locked is not null ? new Color(0.75f, 0.6f, 1f) : q.Missing.Count == 0 ? Green : Orange, 18);   // mehrzeilig, endet vor der Kauftaste
		// Runde 37 (Handytest r35 n44/g54: „1× Kinetisches Geschütz“ lag auf dem Kartenrand): die Karte wächst mit der Materialliste
		if (matEnd + 8f > 112f) row.CustomMinimumSize = new Vector2(w, matEnd + 8f);
		At(row, Text(q.Affordable ? $"{o.Price:0} Cr" : $"zu teuer · {o.Price:0} Cr", 20, q.Affordable ? Orange : Red, HorizontalAlignment.Right), w - 316, 6, 300, 28);
		bool refused = _refusal.Length > 0 && q.Locked is null;   // Fehlerrunde: tippbar (Warnfarbe), der Dienst nennt den Grund
		var b = At(row, new KitButton(refused ? "Verweigert" : orderMode ? "In Auftrag geben" : "Kaufen", new Vector2(150, 56)) { FontSize = orderMode && !refused ? 15 : 18, State = can || canOrder ? KitButtonState.Ready : refused ? KitButtonState.Warn : KitButtonState.Disabled }, w - 166, 44);
		if (q.Locked is not null) _locked++;
		string key = o.Key;
		if (can) b.Pressed += () => Execute(key);
		else if (canOrder) b.Pressed += () => Execute(ShipDealerService.OrderKeyFor(key));
		else if (refused) b.Pressed += () => Execute(orderMode ? ShipDealerService.OrderKeyFor(key) : key);   // der Dienst verweigert mit dem Grund (Meldungszeile)
		_buy[key] = b;
		return row;
	}

	/// <summary>Schiffshändler: Karte eines fertigen Vorratsschiffs (Güteklasse, Werte des gewürfelten Fits, Preis mit Händleraufschlag, „Kaufen“).</summary>
	Control StockRow(ServiceOffer o, DealerStockItem item, ShipModel model, float w)
	{
		var u = Ctx.U;
		bool can = o.Amount >= 1f;
		var row = new Control { CustomMinimumSize = new Vector2(w, 96), MouseFilter = MouseFilterEnum.Pass };
		var bg = new Panel { MouseFilter = MouseFilterEnum.Ignore };
		bg.AddThemeStyleboxOverride("panel", Box(Card, can ? Green : new Color(Dim, 0.25f), 10, can ? 2 : 1, 0));
		row.AddChild(bg);
		bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		At(row, new ShipSketch { MouseFilter = MouseFilterEnum.Ignore }, 8, 16, 64, 64);
		float tw = w - 84 - 176;
		var title = Text($"{model.Name} · {ShipQualityNames.Name(item.Quality)}", 18, item.Quality == ShipQuality.Standard ? White : Orange);
		title.ClipText = true; title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		At(row, title, 84, 4, tw, 26);
		var s = u.ShipClasses.TryGetValue(model.ClassKey, out var cls) ? ShipDealers.StatsOf(u, cls, item) : new ShipStats();
		At(row, Text($"Fracht {s.Cargo:0} m³ · Hülle {s.Hull:0} · Tempo {s.Speed:0.0}{(u.Rules.FuelActive ? $" · Tank {s.FuelCapacity:0}" : "")}", 14, Dim), 84, 32, tw, 22);
		WrappedText(row, $"Fertig im Hangar · Werftpreis + {u.Rules.DealerMarkup * 100f:0}\u00A0% Händleraufschlag", 84, 56, tw, 13, Green, 18);
		bool affordable = u.WalletOf(Ctx.Ship).Credits >= o.Price;
		At(row, Text(affordable ? $"{o.Price:0} Cr" : $"zu teuer · {o.Price:0} Cr", 20, affordable ? Orange : Red, HorizontalAlignment.Right), w - 316, 6, 300, 28);
		var b = At(row, new KitButton(_refusal.Length > 0 ? "Verweigert" : "Kaufen", new Vector2(150, 56)) { FontSize = 18, State = can ? KitButtonState.Ready : _refusal.Length > 0 ? KitButtonState.Warn : KitButtonState.Disabled }, w - 166, 36);
		string key = o.Key;
		if (can) b.Pressed += () => Execute(key);
		else if (_refusal.Length > 0) b.Pressed += () => Execute(key);   // Fehlerrunde: der Dienst verweigert mit dem Grund
		_buy[key] = b;
		_stockStatus[model.Key] = "";
		return row;
	}

	/// <summary>Schiffshändler: Karte eines ausverkauften Vorratsmodells — Zustand der Nachbestellung aus dem Core (<see cref="ShipDealers.Status"/>).</summary>
	Control SoldOutRow(ShipModel model, float w)
	{
		var u = Ctx.U;
		string status = ShipDealers.Status(u, Ctx.Station, model) ?? "";
		_stockStatus[model.Key] = status;
		var row = new Control { CustomMinimumSize = new Vector2(w, 72), MouseFilter = MouseFilterEnum.Pass };
		var bg = new Panel { MouseFilter = MouseFilterEnum.Ignore };
		bg.AddThemeStyleboxOverride("panel", Box(Card, new Color(Dim, 0.25f), 10, 1, 0));
		row.AddChild(bg);
		bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		float tw = w - 28f;
		var title = Text(model.Name, 18, new Color(White, 0.7f)); title.ClipText = true; title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		At(row, title, 14, 4, tw, 26);
		float end = WrappedText(row, status, 14, 34, tw, 14, Orange, 18);
		if (end + 8f > 72f) row.CustomMinimumSize = new Vector2(w, end + 8f);
		return row;
	}

	/// <summary>Bauauftrag an der Werft: Karte eines eigenen Auftrags (Zustand aus dem Core, Abholen/Stornieren über den Dienst).</summary>
	Control OrderRow(CapitalOrder order, float w)
	{
		var u = Ctx.U;
		bool ready = order.ReadyTick >= 0;
		var row = new Control { CustomMinimumSize = new Vector2(w, 96), MouseFilter = MouseFilterEnum.Pass };
		var bg = new Panel { MouseFilter = MouseFilterEnum.Ignore };
		bg.AddThemeStyleboxOverride("panel", Box(new Color(0.10f, 0.18f, 0.30f, 0.95f), ready ? Green : Cyan, 10, 2, 0));
		row.AddChild(bg);
		bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		float tw = w - 28f - 166f;
		var title = Text($"Bauauftrag: {order.Label}", 17, White); title.ClipText = true; title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		At(row, title, 14, 6, tw, 24);
		string status = PlayerShipOrders.Status(u, order);
		_orderStatus[order.Id] = status;
		var ls = Text(status, 15, ready ? Green : Orange); ls.ClipText = true; ls.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		At(row, ls, 14, 34, tw, 22);
		string miss = PlayerShipOrders.MissingText(u, order);
		string l3 = miss.Length > 0 ? "Fehlt noch: " + miss : $"Preis {order.Price:0} Cr · Anzahlung {order.Escrow:0} Cr gezahlt";
		float end = WrappedText(row, l3, 14, 60, tw, 13, Dim, 18);
		if (end + 8f > 96f) row.CustomMinimumSize = new Vector2(w, end + 8f);
		int id = order.Id;
		if (ready)
		{
			var b = At(row, new KitButton("Abholen", new Vector2(150, 56)) { FontSize = 18, Sub = $"{PlayerShipOrders.Rest(order):0} Cr" }, w - 166, 20);
			if (PlayerShipOrders.PickupIssue(u, order, inPerson: true) is null) { b.State = KitButtonState.Ready; b.Pressed += () => Execute($"{ShipDealerService.PickupPrefix}{id}"); }
			else b.State = KitButtonState.Disabled;
			_orderButtons[$"pickup:{id}"] = b;
		}
		else if (PlayerShipOrders.CancelIssue(u, order) is null)
		{
			var b = At(row, new KitButton("Stornieren", new Vector2(150, 56)) { FontSize = 16 }, w - 166, 20);
			_confirm.Wire(b, $"cancelorder:{id}", "Stornieren", () => Execute($"{ShipDealerService.CancelPrefix}{id}"), PlayerShipOrders.CancelClawback(order) > 0f ? $"−{PlayerShipOrders.CancelFee(u, order) + PlayerShipOrders.CancelClawback(order):0} Cr Abzug" : $"−{PlayerShipOrders.CancelFee(u, order):0} Cr Gebühr");
			_orderButtons[$"cancel:{id}"] = b;
		}
		return row;
	}

	readonly KitConfirm _confirm = new();

	/// <summary>Phase 7: Chancen der Güteklassen aus den Regeln, z. B. „Standard 70 % · Verbessert 20 % · Elite 8 % · Meisterwerk 2 %“.</summary>
	static string QualityOdds(Universe u) => string.Join(" · ", u.Rules.QualityChances.Take(4)
		.Select((c, i) => $"{ShipQualityNames.Name((ShipQuality)i)}\u00A0{c * 100f:0}\u00A0%"));   // Runde 37: „%“ nie allein in einer Zeile

	/// <summary>Führt ein Angebot über den Dienst aus, zeigt dessen Meldung und übernimmt bei Erfolg das neue aktive Schiff in den Kontext.</summary>
	public ServiceResult Execute(string offer)
	{
		var svc = offer.StartsWith(ShipStockService.Prefix, StringComparison.Ordinal) ? StockService : Service;
		var r = svc is null
			? new ServiceResult(false, 0f, 0f, "Dienst ist an dieser Station nicht verfügbar.")
			: svc.Execute(Ctx.U, Ctx.Station, Ctx.Ship, new ServiceRequest(offer, default, 0f));
		if (r.Success) Ctx.Ship = Ctx.U.Ships[Ctx.U.PlayerShip];   // das gekaufte Schiff ist jetzt aktiv
		_message = r.Message;
		_msgOk = r.Success;
		Executed?.Invoke(r.Success);
		Invalidate();
		return r;
	}

	// ── Zugriff für Selbsttest/Bildschirmfotos ──
	public int TestRowCount => _rows;
	readonly System.Collections.Generic.Dictionary<string, KitButton> _buy = new();
	/// <summary>Selbsttest: „Kaufen“-Taste eines Angebots (Modell oder Bauplan).</summary>
	public KitButton? TestBuyButton(string offerKey) => _buy.TryGetValue(offerKey, out var b) && IsInstanceValid(b) ? b : null;
	/// <summary>Bildschirmfotos: zu den gesperrten Modellen rollen (Excavator steht in der Schlüsselreihenfolge weit oben, sonst ans Ende).</summary>
	public void TestScrollToEnd() { if (_scroll != null) { _scrollV = 112 * 2; _scroll.ScrollVertical = _scrollV; } }
	/// <summary>Phase 13: Zeilen mit gesperrtem (nicht erforschtem) Modell.</summary>
	public int TestLockedRows => _locked;
	public string TestMessage => _message;
	readonly System.Collections.Generic.Dictionary<string, KitButton> _orderButtons = new();
	readonly System.Collections.Generic.Dictionary<int, string> _orderStatus = new();
	/// <summary>Selbsttest Bauauftrag: Knopf „Abholen“ („pickup:&lt;Id&gt;“) bzw. „Stornieren“ („cancel:&lt;Id&gt;“) einer Auftragskarte.</summary>
	public KitButton? TestOrderButton(string key) => _orderButtons.TryGetValue(key, out var b) && IsInstanceValid(b) ? b : null;
	/// <summary>Selbsttest Bauauftrag: angezeigter Zustand einer Auftragskarte („“ = keine Karte).</summary>
	public string TestOrderStatus(int id) => _orderStatus.TryGetValue(id, out var s) ? s : "";
	readonly System.Collections.Generic.Dictionary<string, string> _stockStatus = new();
	/// <summary>Selbsttest Schiffshändler: Zustand der Karte eines Vorratsmodells („“ = vorrätig, sonst „Ausverkauft – …“; null = keine Karte).</summary>
	public string? TestStockStatus(string modelKey) => _stockStatus.TryGetValue(modelKey, out var s) ? s : null;
	string _warning = "";
	string _refusal = "";
	/// <summary>Selbsttest Fehlerrunde: angezeigte Verweigerung (gesucht/Krieg; „“ = keine).</summary>
	public string TestRefusal => _refusal;
	/// <summary>Selbsttest Welle B: angezeigte Kaufwarnung („“ = keine).</summary>
	public string TestWarning => _warning;
}
