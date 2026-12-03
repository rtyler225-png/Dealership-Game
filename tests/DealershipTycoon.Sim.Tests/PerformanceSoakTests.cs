using System.Diagnostics;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Systems;
using Xunit.Abstractions;

namespace DealershipTycoon.Sim.Tests;

/// <summary>
/// A packed store at 4x, ported from the Gemini Edition's soak test: 60 cars, 15 staff and 40 customers.
/// At 4x the game runs 80 ticks a real second (about 1.3 per frame at 60 fps), so the sim must stay far
/// inside a frame's 16.6 ms.
/// </summary>
public class PerformanceSoakTests(ITestOutputHelper output)
{
    [Fact]
    public void A_packed_store_ticks_far_inside_the_frame_budget_at_4x()
    {
        var sim = TestContent.NewGame(3);
        sim.State.Rules.Sandbox = true;
        var lot = sim.World.LotBounds;
        InventoryTests.Run(sim, new PaintFloorCommand(0, lot, "asphalt"));

        // Four rows of stalls with aisles between: back-to-back pairs facing the aisles.
        foreach (var (y, rotation) in new[] { (lot.Y, GridRotation.R0), (lot.Y + 8, GridRotation.R180), (lot.Y + 14, GridRotation.R0), (lot.Y + 21, GridRotation.R180) })
        {
            for (int x = lot.X + 1; x + 3 <= lot.Right; x += 3)
            {
                InventoryTests.Run(sim, new PlaceStallCommand(0, new TileCoord(x, y), rotation));
            }
        }

        for (int i = 0; i < 60; i++)
        {
            var car = CarFactory.Create(sim.Content, sim.State.Random, sim.State.NewId(), 1985);
            sim.AcquireCar(car, sim.Guide.AuctionWholesale(car), "test");
        }

        string[] roles = ["salesperson", "porter", "recon_tech"];
        for (int i = 0; i < 15; i++)
        {
            sim.State.MutableStaff.Add(new StaffMember(sim.State.NewId(), $"Staff {i + 1}", roles[i % 3], 0.6, [], 60));
        }

        // Open the store so staff clock in, then fill it with customers.
        while (!sim.IsStoreOpen || sim.Clock.MinuteOfDay < 9 * 60 + 30)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }

        for (int i = 0; i < 40; i++)
        {
            CustomerSystem.Spawn(sim);
        }

        int onStalls = sim.Cars.Values.Count(c => c.Status == CarStatus.OnStall);
        int people = sim.People.Values.Count(p => p.OnMap);
        Assert.True(onStalls >= 55, $"only {onStalls} cars parked");
        Assert.True(people >= 50, $"only {people} people on the map");

        for (int i = 0; i < 200; i++)
        {
            sim.Tick(); // warm up the JIT
            sim.DrainEvents([]);
        }

        const int ticks = 800; // 10 real seconds at 4x
        var timer = Stopwatch.StartNew();
        for (int i = 0; i < ticks; i++)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }

        timer.Stop();
        double perTick = timer.Elapsed.TotalMilliseconds / ticks;
        output.WriteLine($"{onStalls} cars parked, {people} people: {perTick:0.000} ms per tick ({perTick * 80 / 60:0.000} ms per frame at 4x, 60 fps)");
        Assert.True(perTick < 2.0, $"{perTick:0.000} ms per tick (budget 2 ms: ~2.7 ms of a 16.6 ms frame at 4x)");
    }
}
