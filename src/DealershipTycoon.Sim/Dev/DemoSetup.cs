using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.Dev;

/// <summary>
/// A ready-made dealership for testing and screenshots, built through the same commands the player uses.
/// Start the game with <c>-- --demo</c> to get it. Not part of normal play.
/// </summary>
public static class DemoSetup
{
    public static void Build(Simulation sim)
    {
        sim.MarkEstablished(); // the demo is an established store
        void Do(ISimCommand command) => sim.Commands.Enqueue(command);

        // Asphalt lot with a driveway to the road.
        Do(new PaintFloorCommand(0, new TileRect(8, 18, 40, 17), "asphalt"));

        // Showroom with a sales office, break room and restroom along its back.
        Do(new PaintFloorCommand(0, new TileRect(10, 9, 18, 8), "showroom_tile"));
        Do(new BuildEdgesCommand(0, EdgeCoord.Between(new TileCoord(10, 9), new TileCoord(28, 17)), EdgeKind.Wall));
        Do(new BuildEdgesCommand(0, EdgeCoord.Between(new TileCoord(20, 9), new TileCoord(20, 17)), EdgeKind.Wall));
        Do(new BuildEdgesCommand(0, EdgeCoord.Between(new TileCoord(20, 13), new TileCoord(28, 13)), EdgeKind.Wall));
        Do(new BuildEdgesCommand(0, EdgeCoord.Between(new TileCoord(24, 9), new TileCoord(24, 13)), EdgeKind.Wall));
        Do(new PaintFloorCommand(0, new TileRect(20, 13, 8, 4), "carpet"));
        Do(new PaintFloorCommand(0, new TileRect(24, 9, 4, 4), "linoleum"));

        // Doors: front of showroom (two), showroom to office, showroom to break room, break room to restroom.
        Do(new BuildEdgesCommand(0, [EdgeCoord.Of(new TileCoord(14, 16), Direction.South), EdgeCoord.Of(new TileCoord(15, 16), Direction.South)], EdgeKind.Door));
        Do(new BuildEdgesCommand(0, [EdgeCoord.Of(new TileCoord(19, 15), Direction.East)], EdgeKind.Door));
        Do(new BuildEdgesCommand(0, [EdgeCoord.Of(new TileCoord(19, 11), Direction.East)], EdgeKind.Door));
        Do(new BuildEdgesCommand(0, [EdgeCoord.Of(new TileCoord(23, 11), Direction.East)], EdgeKind.Door));
        Do(new BuildEdgesCommand(0, EdgeCoord.Between(new TileCoord(11, 17), new TileCoord(14, 17)), EdgeKind.Window));
        Do(new BuildEdgesCommand(0, EdgeCoord.Between(new TileCoord(16, 17), new TileCoord(20, 17)), EdgeKind.Window));

        Do(new PlaceObjectCommand(0, "reception_desk", new TileCoord(11, 10), GridRotation.R0));
        Do(new PlaceObjectCommand(0, "waiting_sofa", new TileCoord(17, 10), GridRotation.R0));
        Do(new PlaceObjectCommand(0, "potted_plant", new TileCoord(19, 10), GridRotation.R0));

        Do(new PlaceObjectCommand(0, "desk", new TileCoord(22, 14), GridRotation.R0));
        Do(new PlaceObjectCommand(0, "chair", new TileCoord(22, 15), GridRotation.R0));
        Do(new PlaceObjectCommand(0, "chair", new TileCoord(23, 15), GridRotation.R0));
        Do(new PlaceObjectCommand(0, "filing_cabinet", new TileCoord(27, 14), GridRotation.R0));

        Do(new PlaceObjectCommand(0, "break_table", new TileCoord(21, 10), GridRotation.R0));
        Do(new PlaceObjectCommand(0, "coffee_machine", new TileCoord(23, 9), GridRotation.R0));
        Do(new PlaceObjectCommand(0, "toilet", new TileCoord(27, 9), GridRotation.R0));
        Do(new PlaceObjectCommand(0, "sink", new TileCoord(25, 9), GridRotation.R0));

        // A row of stalls facing the road and a second row behind an aisle.
        for (int i = 0; i < 10; i++)
        {
            Do(new PlaceStallCommand(0, new TileCoord(9 + i * 3, 28), GridRotation.R180));
        }

        for (int i = 0; i < 6; i++)
        {
            Do(new PlaceStallCommand(0, new TileCoord(30 + i * 3, 18), GridRotation.R0));
        }

        // Recon bay with a lift and a toolbox.
        Do(new PaintFloorCommand(0, new TileRect(30, 9, 8, 8), "shop_floor"));
        Do(new BuildEdgesCommand(0, EdgeCoord.Between(new TileCoord(30, 9), new TileCoord(38, 17)), EdgeKind.Wall));
        Do(new BuildEdgesCommand(0, [EdgeCoord.Of(new TileCoord(33, 16), Direction.South), EdgeCoord.Of(new TileCoord(34, 16), Direction.South)], EdgeKind.Door));
        Do(new PlaceObjectCommand(0, "vehicle_lift", new TileCoord(31, 10), GridRotation.R0));
        Do(new PlaceObjectCommand(0, "toolbox", new TileCoord(36, 10), GridRotation.R0));
        Do(new PlaceObjectCommand(0, "parts_shelf", new TileCoord(35, 15), GridRotation.R0));

        // One of each role.
        foreach (string role in new[] { "salesperson", "porter", "recon_tech" })
        {
            if (sim.State.Candidates.FirstOrDefault(c => c.Role == role) is { } candidate)
            {
                Do(new HireCommand(candidate.Id));
            }
        }

        // Stock: win the first eight auction lots.
        foreach (var lot in sim.State.Auction.Lots.Take(8))
        {
            Do(new PlaceBidCommand(lot.Id, lot.RivalTopBid + 200));
        }

        Do(new PlaceObjectCommand(0, "lot_sign", new TileCoord(48, 33), GridRotation.R0));
        Do(new PlaceObjectCommand(0, "light_pole", new TileCoord(8, 27), GridRotation.R0));
        Do(new PlaceObjectCommand(0, "light_pole", new TileCoord(39, 27), GridRotation.R0));
        Do(new PlaceObjectCommand(0, "light_pole", new TileCoord(29, 20), GridRotation.R0));
    }
}
