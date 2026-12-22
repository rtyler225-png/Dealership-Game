using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;
using Godot;

namespace DealershipTycoon.Game.UI;

public static class CarActions
{
    public static void OpenMenu(GameSession session, Vector2 position, int clickedId, IReadOnlyList<int> ids,
        Action? closeForParking = null, bool showDetailsLink = true, string source = "car")
    {
        var options = Options(session, clickedId, ids, closeForParking, showDetailsLink, source);
        if (options.Count > 0) session.ShowContextMenu(position, options);
    }

    /// <summary>What can be done with these cars right now. Empty if the clicked car is gone.</summary>
    public static List<ContextOption> Options(GameSession session, int clickedId, IReadOnlyList<int> ids,
        Action? closeForParking = null, bool showDetailsLink = true, string source = "car")
    {
        var sim = session.Sim;
        if (sim.FindCar(clickedId) is not { } clicked) return [];

        var cars = ids.Select(sim.FindCar).OfType<Car>().ToList();
        bool group = cars.Count > 1;
        static string Count(int count) => $"{count} car{(count == 1 ? string.Empty : "s")}";
        var options = new List<ContextOption>();
        if (showDetailsLink) options.Add(new("Open in Cars", () => OpenInCars(session, clickedId)));
        if (!group || showDetailsLink) options.Add(new("Show on lot", () => session.LocateCar(clickedId)));
        if (!group)
            options.Add(new("View window sheet & Wiki", () =>
                session.FollowLink(source, "catalog", () => session.ShowWikiPage("car:" + clickedId), clickedId)));
        if ((!group || showDetailsLink) && sim.State.Catalog.FindSpec(clicked.ModelYearSpecId) is { } spec)
            options.Add(new("View factory specs in Wiki", () =>
                session.FollowLink(source, "catalog", () => session.ShowWikiPage("spec:" + spec.Id), clickedId)));

        int movable = MoveCarsCommand.CountMovable(sim, ids);
        if (movable > 0)
        {
            options.Add(new(group ? $"Move {Count(movable)}…" : "Move car…", () =>
            {
                if (MoveCarsCommand.CountMovable(session.Sim, ids) == 0) return;
                session.BeginParkingMove(ids);
                closeForParking?.Invoke();
            }));
        }

        int[] takeOff = cars.Where(sim.CanTakeOffSale).Select(c => c.Id).ToArray();
        if (takeOff.Length > 0)
            options.Add(new(group ? $"Take {Count(takeOff.Length)} off sale" : "Take off sale",
                () => session.Issue(group ? new TakeCarsOffSaleCommand(takeOff) : new TakeCarOffSaleCommand(clickedId))));
        int[] putOn = cars.Where(sim.CanPutOnSale).Select(c => c.Id).ToArray();
        if (putOn.Length > 0)
            options.Add(new(group ? $"Put {Count(putOn.Length)} on sale" : "Put back on sale",
                () => session.Issue(group ? new PutCarsOnSaleCommand(putOn) : new PutCarOnSaleCommand(clickedId))));

        string? noShop = sim.CanRecon ? null : "You need a repair shop and a mechanic first.";
        int[] fixable = cars.Where(c => CanQueueRepairs(sim, c)).Select(c => c.Id).ToArray();
        if (fixable.Length > 0)
        {
            options.Add(new(group ? $"Fix up {Count(fixable.Length)}" : "Fix it up", () =>
            {
                if (group) session.Issue(new SendCarsToReconCommand(fixable));
                else SendForRepairs(session, clickedId, full: false, source);
            }, noShop));
        }
        int[] inspectable = cars.Where(c => CanQueueRepairs(sim, c, full: true)).Select(c => c.Id).ToArray();
        if (inspectable.Length > 0)
        {
            options.Add(new(group ? $"Full inspection ({inspectable.Length})" : "Full inspection", () =>
            {
                if (group) session.Issue(new SendCarsToReconCommand(inspectable, DeepTeardown: true));
                else SendForRepairs(session, clickedId, full: true, source);
            }, noShop));
        }
        if (!group && sim.CanPlanRepairs(clicked))
        {
            options.Add(new("Choose parts to replace…", () => ChooseParts(session, clickedId, source)));
        }
        int[] inLine = cars.Where(sim.CanPullFromRepairLine).Select(c => c.Id).ToArray();
        if (inLine.Length > 0)
        {
            options.Add(new(group ? $"Take {Count(inLine.Length)} out of repair line" : "Take out of repair line", () =>
                session.Issue(new PullCarsFromRepairLineCommand(inLine))));
        }
        int[] skippable = cars.Where(sim.CanSkipRepairs).Select(c => c.Id).ToArray();
        if (skippable.Length > 0)
        {
            options.Add(new(group ? $"Skip repairs on {Count(skippable.Length)}" : "Skip repairs", () =>
                session.Issue(new SkipRepairsOnCarsCommand(skippable))));
        }
        if (!group && (clicked is { Status: CarStatus.InRecon } or { ActiveReconPlan.AwaitingApproval: true }
            || sim.State.ReconQueue.Contains(clickedId)))
        {
            options.Add(new("Open Repairs", () => OpenRepairs(session, clickedId, source)));
        }

        int[] flatIds = cars.Where(c => c.BatteryFlat && CanPark(c)).Select(c => c.Id).ToArray();
        if (flatIds.Length > 0)
        {
            options.Add(new(group ? $"Jump-start {Count(flatIds.Length)}" : "Jump-start", () =>
                session.Issue(group ? new JumpStartCarsCommand(flatIds) : new JumpStartCarCommand(clickedId))));
        }
        int[] priceable = cars.Where(c => !c.IsServiceVehicle && c.Status != CarStatus.Consigned).Select(c => c.Id).ToArray();
        if (priceable.Length > 0)
        {
            options.Add(new(group ? $"Price {Count(priceable.Length)} at guide" : "Price at guide", () =>
            {
                if (group) session.Issue(new PriceCarsAtGuideCommand(priceable, 0));
                else PriceAtGuide(session, priceable[0]);
            }));
        }

        var awaiting = cars.Where(c => c.ActiveReconPlan is { AwaitingApproval: true }).ToList();
        if (awaiting.Count > 0)
        {
            long bill = awaiting.Sum(c => c.ActiveReconPlan!.EstimatedTotalCost);
            if (awaiting.Count == 1)
                options.Add(new($"Approve repairs for 1 car · {Ui.Money(bill)}",
                    () => session.Issue(new ApproveReconPlanCommand(awaiting[0].Id))));
            else
                options.Add(new($"Review repairs for {Count(awaiting.Count)}…",
                    () => session.ReviewRepairBatch(awaiting.Select(c => c.Id).ToArray())));
        }

        int warranty = cars.Count(c => !c.IsServiceVehicle && !c.IsFactoryNew && c.BuyersGuide == BuyersGuide.AsIs);
        int asIs = cars.Count(c => !c.IsServiceVehicle && !c.IsFactoryNew && c.BuyersGuide == BuyersGuide.Warranty30);
        if (warranty > 0)
            options.Add(new(group ? $"30-day warranty ({warranty})" : "Set 30-day warranty",
                () => session.Issue(new SetBuyersGuidesCommand(ids, BuyersGuide.Warranty30))));
        if (asIs > 0)
            options.Add(new(group ? $"As Is ({asIs})" : "Set As Is",
                () => session.Issue(new SetBuyersGuidesCommand(ids, BuyersGuide.AsIs))));

        var onLot = cars.Where(c => CanPark(c) || c.Status == CarStatus.InRecon).ToList();
        if (onLot.Count > 0)
        {
            var auctionable = onLot.Where(c => !c.IsServiceVehicle).ToList();
            if (auctionable.Count > 0)
            {
                int[] auctionIds = auctionable.Select(c => c.Id).ToArray();
                options.Add(new($"Send {Count(auctionable.Count)} to auction", () => session.Issue(new ConsignCarsCommand(auctionIds))));
            }
            var sale = sim.CompareDealerSale(ids);
            if (sale.Quotes.Count > 0)
                options.Add(new($"Sell {Count(sale.Quotes.Count)} to dealers · {Ui.SignedMoney(sale.CashNow)} cash…",
                    () => session.Issue(new SellQuotedCarsCommand(sale.Quotes)), Confirmation: SaleConfirmation(sale)));
        }
        int[] consigned = cars.Where(c => c.Status == CarStatus.Consigned).Select(c => c.Id).ToArray();
        if (consigned.Length > 0)
            options.Add(new(group ? $"Take {Count(consigned.Length)} back from auction" : "Take back from auction",
                () => session.Issue(new WithdrawConsignmentsCommand(consigned))));

        return options;
    }

    private static bool CanPark(Car car) => car.Status is CarStatus.OnStall or CarStatus.AwaitingStall;

    internal static string SaleConfirmation(DealerComparison sale)
    {
        int repairs = sale.Quotes.Count(q => q.InShop);
        return $"Sell {sale.Quotes.Count} to dealers for {Ui.Money(sale.Proceeds)}?\n"
            + $"Loan payoff {Ui.Money(sale.Payoff)} · Cash change {Ui.SignedMoney(sale.CashNow)} · Gross {Ui.SignedMoney(sale.Gross)}."
            + (sale.Underwater > 0 ? $"\nOffers below loan balance on {sale.Underwater}." : "")
            + (repairs > 0 ? $"\nThis cancels {repairs} repair job(s)." : "")
            + (sale.Excluded > 0 ? $"\n{sale.Excluded} excluded from this sale." : "")
            + "\nThis sale cannot be undone.";
    }

    public static void OpenInCars(GameSession session, int id, string? source = null, int? sourceRow = null)
    {
        if (session.Sim.FindCar(id) is null) return;
        void Open()
        {
            session.SelectCar(id);
            session.ShowWindow("inventory");
        }
        if (source is null) Open();
        else session.FollowLink(source, "inventory", Open, sourceRow);
    }

    public static void OpenRepairs(GameSession session, int carId, string source)
    {
        if (session.Sim.FindCar(carId) is null) return;
        session.FollowLink(source, "recon", () =>
        {
            session.SelectCar(carId);
            session.ShowRepairs(carId);
        }, carId);
    }

    public static bool CanQueueRepairs(Simulation sim, Car car, bool full = false) => CanPark(car)
        && sim.ShopCouldHelp(car, full) && !sim.State.ReconQueue.Contains(car.Id)
        && car.ActiveReconPlan is not { AwaitingApproval: true } && car.WaitingForPartsUntilDay <= sim.Today;

    /// <summary>Lists what the shop already found on a car and opens Repairs so the owner can pick.</summary>
    public static void ChooseParts(GameSession session, int carId, string source)
    {
        session.Issue(new PlanRepairsCommand(carId));
        session.Sim.ProcessCommands();
        if (session.Sim.FindCar(carId) is { ActiveReconPlan: not null }) OpenRepairs(session, carId, source);
    }

    public static void SendForRepairs(GameSession session, int carId, bool full, string source)
    {
        session.Issue(new SendToReconCommand(carId, full));
        session.Sim.ProcessCommands();
        if (!session.Sim.State.ReconQueue.Contains(carId)) return;

        OpenRepairs(session, carId, source);
        if (session.Runner.Speed == GameSpeed.Paused)
            session.Notify("Repair queued. Time is paused: press Play for the mechanic to work.");
    }

    /// <summary>Whether a car's year, maker, model, trim, body style, buyers, VIN or title status has every search word.</summary>
    public static bool Matches(GameSession session, Car car, string[] terms)
    {
        if (terms.Length == 0) return true;
        string body = session.Sim.GetModelInfo(car.ModelId).BodyType;
        string bodyName = session.Content.BodyTypes.TryGet(body, out var type) ? type.Name : body;
        string buyers = session.Content.Segments.TryGet(session.Sim.Guide.SegmentIdFor(car), out var demographic)
            ? $"{demographic.Name} {demographic.Car}" : "";
        string name = $"{session.Sim.Describe(car)} {bodyName} {buyers} {car.Vin} {car.TitleBrand}";
        return terms.All(term => name.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    public static void PriceAtGuide(GameSession session, int carId)
    {
        var sim = session.Sim;
        if (sim.FindCar(carId) is not { } car) return;

        // The button changes nothing on screen when the price already matches, so say what happened either way.
        long price = MarketGuide.StickerFor(sim.Guide.Retail(car), 0);
        string name = Ui.ShortCarName(sim.Describe(car), car.Year);
        string told = price == car.StickerPrice
            ? $"{name} is already at the guide price, {Ui.Money(price)}."
            : $"{name} now asks {Ui.Money(price)}, the guide price.";
        session.Notify(sim.IsForSale(car) ? told : told + " It isn't on sale yet.");
        session.Issue(new SetStickerPriceCommand(carId, price));
    }

    public static void PriceEveryCar(GameSession session, double markup)
    {
        var sim = session.Sim;
        var priceable = sim.Cars.Values.Where(c => c.Status != CarStatus.Consigned).ToList();
        int changed = priceable.Count(car => MarketGuide.StickerFor(sim.Guide.Retail(car), markup) != car.StickerPrice);
        double percent = Math.Round(markup * 100);
        string at = percent == 0 ? "the guide price" : $"guide {(percent > 0 ? "+" : "−")}{Math.Abs(percent):0}%";
        session.Notify(sim.Cars.Count == 0 ? "You have no cars to price."
            : priceable.Count == 0 ? "No cars on the lot to price."
            : changed == 0 ? $"Every car is already priced at {at}."
            : $"Repriced {changed} car{(changed == 1 ? string.Empty : "s")} to {at}.");
        session.Issue(new PriceAllAtGuideCommand(markup));
    }
}
