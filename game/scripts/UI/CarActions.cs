using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Inventory;
using Godot;

namespace DealershipTycoon.Game.UI;

public static class CarActions
{
    public static void OpenMenu(GameSession session, Vector2 position, int clickedId, IReadOnlyList<int> ids, Action? closeForParking = null)
    {
        var sim = session.Sim;
        if (sim.FindCar(clickedId) is not { } clicked) return;

        var cars = ids.Select(sim.FindCar).OfType<Car>().ToList();
        bool group = cars.Count > 1;
        static string Count(int count) => $"{count} car{(count == 1 ? string.Empty : "s")}";
        var options = new List<ContextOption>
        {
            new("Open in Cars", () =>
            {
                if (session.Sim.FindCar(clickedId) is null) return;
                session.SelectCar(clickedId);
                session.ShowWindow("inventory");
            }),
        };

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

        int fixable = cars.Count(c => CanQueueRepairs(sim, c));
        if (fixable > 0)
        {
            string? noShop = sim.CanRecon ? null : "You need a repair shop and a mechanic first.";
            options.Add(new(group ? $"Fix up {Count(fixable)}" : "Fix it up", () =>
            {
                if (group) session.Issue(new SendCarsToReconCommand(ids));
                else SendForRepairs(session, clickedId, full: false);
            }, noShop));
            options.Add(new(group ? $"Full inspection ({fixable})" : "Full inspection", () =>
            {
                if (group) session.Issue(new SendCarsToReconCommand(ids, DeepTeardown: true));
                else SendForRepairs(session, clickedId, full: true);
            }, noShop));
        }
        if (!group && clicked is { Status: CarStatus.InRecon } or { ActiveReconPlan.AwaitingApproval: true })
        {
            options.Add(new("Open Repair Shop", () =>
            {
                if (session.Sim.FindCar(clickedId) is null) return;
                session.SelectCar(clickedId);
                session.ShowWindow("recon");
            }));
        }

        int[] flatIds = cars.Where(c => c.BatteryFlat && CanPark(c)).Select(c => c.Id).ToArray();
        if (flatIds.Length > 0)
        {
            options.Add(new(group ? $"Jump-start {Count(flatIds.Length)}" : "Jump-start", () =>
                session.Issue(group ? new JumpStartCarsCommand(flatIds) : new JumpStartCarCommand(clickedId))));
        }
        if (group || clicked.Status != CarStatus.Consigned)
        {
            options.Add(new(group ? $"Price {cars.Count} cars at guide" : "Price at guide", () =>
            {
                if (group) session.Issue(new PriceCarsAtGuideCommand(ids, 0));
                else PriceAtGuide(session, clickedId);
            }));
        }

        session.ShowContextMenu(position, options);
    }

    private static bool CanPark(Car car) => car.Status is CarStatus.OnStall or CarStatus.AwaitingStall;

    public static bool CanQueueRepairs(Simulation sim, Car car) => CanPark(car)
        && car.ActiveReconPlan is not { AwaitingApproval: true } && car.WaitingForPartsUntilDay <= sim.Today;

    public static void SendForRepairs(GameSession session, int carId, bool full)
    {
        session.Issue(new SendToReconCommand(carId, full));
        session.Sim.ProcessCommands();
        if (session.Sim.FindCar(carId) is not { Status: CarStatus.InRecon }) return;

        session.SelectCar(carId);
        session.ShowWindow("recon");
        if (session.Runner.Speed == GameSpeed.Paused)
            session.Notify("Repair queued. Time is paused: press Play for the mechanic to work.");
    }

    public static void PriceAtGuide(GameSession session, int carId)
    {
        if (session.Sim.FindCar(carId) is { } car)
            session.Issue(new SetStickerPriceCommand(carId, MarketGuide.StickerFor(session.Sim.Guide.Retail(car), 0)));
    }
}
