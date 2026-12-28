using System.Globalization;
using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.State;

namespace DealershipTycoon.Sim.Save;

/// <summary>Converts between live <see cref="SimState"/> and the <see cref="SaveData"/> file format.</summary>
internal static partial class SaveMapper
{
    public static SaveData FromState(SimState state, ContentDatabase content)
    {
        var world = state.World;
        var ledger = state.Ledger;
        return new SaveData
        {
            Format = SaveData.FormatId,
            Version = SaveData.CurrentVersion,
            SavedAtUtc = DateTime.UtcNow,
            ScenarioId = state.ScenarioId,
            CareerSeed = state.CareerSeed,
            CatalogYear = state.Catalog.CurrentIndustryYear,
            Naming = state.Catalog.Naming,
            Clock = new ClockSave
            {
                StartDate = state.Clock.StartDate.ToString(ScenarioDef.DateFormat, CultureInfo.InvariantCulture),
                Tick = state.Clock.Tick,
                DaysPerMonth = state.Clock.DaysPerMonth,
            },
            Random = state.Random.GetState(),
            StoreHours = new StoreHoursSave
            {
                OpenTime = state.StoreHours.OpenTime.ToString(ScenarioDef.TimeFormat, CultureInfo.InvariantCulture),
                CloseTime = state.StoreHours.CloseTime.ToString(ScenarioDef.TimeFormat, CultureInfo.InvariantCulture),
                OpenDays = state.StoreHours.OpenDays.Order().ToList(),
            },
            World = new WorldSave
            {
                Width = world.Width,
                Height = world.Height,
                MaxFloors = world.MaxFloors,
                LotBounds = new RectSave(world.LotBounds.X, world.LotBounds.Y, world.LotBounds.Width, world.LotBounds.Height),
                VehicleEntry = new CoordSave(world.VehicleEntry.X, world.VehicleEntry.Y),
                VehicleExit = new CoordSave(world.VehicleExit.X, world.VehicleExit.Y),
                Floors = world.Floors.Select(f => EncodeFloor(f, content)).ToList(),
            },
            Ledger = new LedgerSave
            {
                Cash = ledger.Cash,
                FloorplanLimit = ledger.FloorplanLimit,
                FloorplanBalance = ledger.FloorplanBalance,
                DaysNegativeCash = ledger.DaysNegativeCash,
                CreditScore = ledger.CreditScore,
                BaseFloorplanLimit = ledger.BaseFloorplanLimit,
                Entries = ledger.Entries
                    .Select(e => new LedgerEntrySave(e.Tick, e.DayIndex, e.Category.ToString(), e.Amount, e.Memo))
                    .ToList(),
                Disposals = ledger.Disposals
                    .Select(d => new DisposalSave(d.DayIndex, d.Kind.ToString(), d.Description, d.Price, d.Invested, d.DaysInStock, d.ModelId, d.OnStoreLoan, d.LoanId, d.BuyerPersonId, d.BuyerName))
                    .ToList(),
            },
            Rules = new RulesSave(state.Rules.Sandbox, state.Rules.Bankrupt, state.Rules.EverSandbox, state.Rules.AcceptTradeIns, state.Rules.FreezeMarket,
                state.Rules.DefaultBuyersGuide.ToString(), state.Rules.AsIsGoodwillLimit,
                state.Rules.MinSaleCondition, state.Rules.HoldKnownProblems,
                state.Rules.LendingEnabled, state.Rules.WeakestCredit.ToString(), state.Rules.MinDownPercent, state.Rules.OwnsTowTruck,
                state.Rules.TradeInOfferPercent, state.Rules.TradeInMinCondition,
                state.Rules.TradeInMaxMiles, state.Rules.RefuseUpsideDownTradeIns,
                state.Rules.FranchiseMakerId, state.Rules.FranchiseEndsDay, state.Rules.StoreLoanApr, state.Rules.DefaultMarkup, state.Rules.Markdowns,
                state.Rules.AuctionBuying, state.Rules.AutoWholesale, state.Rules.PartsRestock, state.Rules.StaffDiscountPercent, state.Rules.AutoBuyPrivateCars),
            NextId = state.NextId,
            Extra = SaveExtra(state, content),
        };
    }

    public static SimState ToState(ContentDatabase content, SaveData save)
    {
        try
        {
            if (!content.Scenarios.Contains(save.ScenarioId))
            {
                throw new SaveLoadException($"The save uses scenario '{save.ScenarioId}', which this game doesn't have.");
            }

            if (!ScenarioDef.TryParseDate(save.Clock.StartDate, out var startDate))
            {
                throw new SaveLoadException($"The save has an invalid start date '{save.Clock.StartDate}'.");
            }

            var clock = new GameClock(startDate, save.Clock.Tick, save.Clock.DaysPerMonth);
            var random = SimRandom.FromState(save.Random);

            if (!ScenarioDef.TryParseTime(save.StoreHours.OpenTime, out var open)
                || !ScenarioDef.TryParseTime(save.StoreHours.CloseTime, out var close))
            {
                throw new SaveLoadException("The save has invalid store hours.");
            }

            var hours = new StoreHours(open, close, save.StoreHours.OpenDays);

            var ws = save.World;
            var lot = new TileRect(ws.LotBounds.X, ws.LotBounds.Y, ws.LotBounds.Width, ws.LotBounds.Height);
            TileCoord? entry = ws.VehicleEntry is { } ve ? new TileCoord(ve.X, ve.Y) : null;
            TileCoord? exit = ws.VehicleExit is { } vx ? new TileCoord(vx.X, vx.Y) : null;
            var world = new World(ws.Width, ws.Height, ws.MaxFloors, lot, entry, exit);
            if (ws.Floors.Count == 0 || ws.Floors.Count > ws.MaxFloors)
            {
                throw new SaveLoadException($"The save has {ws.Floors.Count} floors; expected 1 to {ws.MaxFloors}.");
            }

            for (int i = 0; i < ws.Floors.Count; i++)
            {
                var floorSave = ws.Floors[i];
                if (floorSave.Level != i)
                {
                    throw new SaveLoadException($"Floor {i} in the save is labelled level {floorSave.Level}.");
                }

                var grid = i == 0 ? world.Ground : world.AddFloor();
                DecodeFloor(floorSave, grid, content);
            }

            var ls = save.Ledger;
            long baseLimit = ls.BaseFloorplanLimit > 0 ? ls.BaseFloorplanLimit : ls.FloorplanLimit;
            int creditScore = ls.CreditScore >= Ledger.MinCreditScore
                ? Math.Clamp(ls.CreditScore, Ledger.MinCreditScore, Ledger.MaxCreditScore)
                : Systems.BankLoans.StartingCreditScore(save.ScenarioId);
            var ledger = new Ledger(0, ls.FloorplanLimit)
            {
                BaseFloorplanLimit = baseLimit,
                CreditScore = creditScore,
                FloorplanBalance = ls.FloorplanBalance,
                DaysNegativeCash = ls.DaysNegativeCash,
            };
            ledger.Restore(ls.Cash, ls.Entries.Select(e =>
            {
                if (!Enum.TryParse<LedgerCategory>(e.Category, out var category)) category = LedgerCategory.Other;
                if (category == LedgerCategory.AuctionFees && e.Memo.StartsWith("Factory delivery: ", StringComparison.Ordinal))
                    category = LedgerCategory.FactoryDelivery;
                return new LedgerEntry(e.Tick, e.Day, category, e.Amount, e.Memo);
            }));
            ledger.MutableDisposals.AddRange(ls.Disposals.Select(d => new CarDisposal(
                d.Day,
                Enum.TryParse<DisposalKind>(d.Kind, out var kind) ? kind : DisposalKind.Retail,
                d.Description,
                d.Price,
                d.Invested,
                d.DaysInStock, d.ModelId, d.OnStoreLoan, d.LoanId, d.BuyerPersonId, d.BuyerName)));

            int catalogYear = save.CatalogYear > 0 ? save.CatalogYear : content.Scenarios.Get(save.ScenarioId).Year;
            var catalog = WorldCatalogGenerator.Generate(content, save.CareerSeed, catalogYear, save.Naming);
            Market.MarketState? market = save.Extra.Market is { } mSave
                ? new Market.MarketState(SimRandom.FromState(mSave.Random))
                : null;
            Parts.PartsMarketState? partsMarket = save.Extra.PartsMarket is { } pmSave
                ? new Parts.PartsMarketState(SimRandom.FromState(pmSave.Random))
                : null;
            City.CityState? city = save.Extra.City is { Random.Count: 4 } citySave
                ? new City.CityState(SimRandom.FromState(citySave.Random))
                : null;

            var state = new SimState(content, save.ScenarioId, save.CareerSeed, catalog, clock, random, hours, world, ledger, market, partsMarket, city)
            {
                NextId = save.NextId,
            };
            state.Rules.Sandbox = save.Rules.Sandbox;
            state.Rules.FranchiseMakerId = save.Rules.FranchiseMakerId;
            state.Rules.FranchiseEndsDay = save.Rules.FranchiseEndsDay;
            state.Rules.Bankrupt = save.Rules.Bankrupt;
            state.Rules.EverSandbox = save.Rules.EverSandbox;
            state.Rules.AutoBuyPrivateCars = save.Rules.AutoBuyPrivateCars;
            state.Rules.AcceptTradeIns = save.Rules.AcceptTradeIns;
            state.Rules.FreezeMarket = save.Rules.FreezeMarket;
            state.Rules.DefaultBuyersGuide = Enum.TryParse<BuyersGuide>(save.Rules.DefaultBuyersGuide, out var guide) ? guide : BuyersGuide.AsIs;
            state.Rules.Markdowns = save.Rules.Markdowns is { Valid: true } policy ? policy : new();
            state.Rules.AutoWholesale = save.Rules.AutoWholesale is { Valid: true } autoSale ? autoSale : new();
            if (save.Rules.PartsRestock is { } restock && restock.Valid(content))
                state.Rules.PartsRestock = restock.Snapshot();
            state.Rules.AuctionBuying = save.Rules.AuctionBuying is { Valid: true } buying ? buying : new();
            state.Rules.DefaultMarkup = save.Rules.DefaultMarkup is { } m && double.IsFinite(m) ? Math.Clamp(m, -0.99, 100.0) : null;
            state.Rules.StaffDiscountPercent = save.Rules.StaffDiscountPercent is >= 0 and <= 50 ? save.Rules.StaffDiscountPercent : null;
            state.Rules.AsIsGoodwillLimit = Math.Max(0, save.Rules.AsIsGoodwillLimit);
            state.Rules.MinSaleCondition = Math.Clamp(save.Rules.MinSaleCondition, 0, 100);
            state.Rules.HoldKnownProblems = save.Rules.HoldKnownProblems;
            state.Rules.LendingEnabled = save.Rules.LendingEnabled;
            state.Rules.WeakestCredit = Enum.TryParse<CreditGrade>(save.Rules.WeakestCredit, out var weakest) ? weakest : CreditGrade.Fair;
            state.Rules.MinDownPercent = Math.Clamp(save.Rules.MinDownPercent, Systems.StoreLoans.MinDownPercent, Systems.StoreLoans.MaxDownPercent);
            state.Rules.StoreLoanApr = save.Rules.StoreLoanApr is { } apr && Systems.StoreLoans.ValidApr(apr) ? apr : null;
            state.Rules.OwnsTowTruck = save.Rules.OwnsTowTruck;
            state.Rules.TradeInOfferPercent = Math.Clamp(save.Rules.TradeInOfferPercent, Simulation.MinTradeInOfferPercent, Simulation.MaxTradeInOfferPercent);
            state.Rules.TradeInMinCondition = Math.Clamp(save.Rules.TradeInMinCondition, 0, 100);
            state.Rules.TradeInMaxMiles = Math.Max(0, save.Rules.TradeInMaxMiles);
            state.Rules.RefuseUpsideDownTradeIns = save.Rules.RefuseUpsideDownTradeIns;
            LoadExtra(state, content, save.Extra);
            if (save.Version < 34)
            {
                Systems.PeopleDirectory.BackfillLegacy(state, content);
            }
            if (save.Version < 36 && state.DailyHistory.Count == 0)
            {
                Economy.DealershipAnalytics.BackfillLegacy(state);
            }
            if (save.Version < 37)
            {
                Systems.PeopleDirectory.BackfillLegacyHistory(state, content);
            }
            if (save.Version < 38 || save.Extra.City is null)
            {
                City.CitySystem.BackfillLegacy(state, content);
            }

            return state;
        }
        catch (ArgumentException ex)
        {
            throw new SaveLoadException($"The save contains an invalid value: {ex.Message}", ex);
        }
        catch (InvalidOperationException ex)
        {
            throw new SaveLoadException($"The save is inconsistent: {ex.Message}", ex);
        }
        catch (KeyNotFoundException ex)
        {
            throw new SaveLoadException($"The save refers to something this game doesn't have: {ex.Message}", ex);
        }
    }

    internal static FloorSave EncodeFloor(FloorGrid grid, ContentDatabase content)
    {
        var palette = new List<string>();
        var paletteIndex = new Dictionary<ushort, int>();
        var runs = new List<int>();

        int currentIndex = -1;
        int runLength = 0;
        foreach (var handle in grid.Tiles)
        {
            if (!paletteIndex.TryGetValue(handle.Value, out int index))
            {
                index = palette.Count;
                paletteIndex[handle.Value] = index;
                palette.Add(content.FloorType(handle)?.Id ?? string.Empty);
            }

            if (index == currentIndex)
            {
                runLength++;
                continue;
            }

            if (runLength > 0)
            {
                runs.Add(currentIndex);
                runs.Add(runLength);
            }

            currentIndex = index;
            runLength = 1;
        }

        if (runLength > 0)
        {
            runs.Add(currentIndex);
            runs.Add(runLength);
        }

        var edges = new List<int>();
        foreach (var (edge, kind) in grid.BuiltEdges())
        {
            edges.Add(edge.X);
            edges.Add(edge.Y);
            edges.Add(edge.Axis == EdgeAxis.Horizontal ? 0 : 1);
            edges.Add((int)kind);
        }

        return new FloorSave
        {
            Level = grid.Level,
            Palette = palette,
            Runs = runs,
            Edges = edges,
            Objects = grid.Objects
                .OrderBy(o => o.Id)
                .Select(o => new PlacedObjectSave(o.Id, o.DefId, o.Footprint.X, o.Footprint.Y, (int)o.Rotation))
                .ToList(),
            Stalls = grid.Stalls
                .OrderBy(s => s.Id)
                .Select(s => new StallSave(s.Id, s.Rect.X, s.Rect.Y, (int)s.Rotation, s.CarId, s.Role.ToString()))
                .ToList(),
        };
    }

    internal static void DecodeFloor(FloorSave save, FloorGrid grid, ContentDatabase content)
    {
        var handles = new FloorTypeHandle[save.Palette.Count];
        for (int i = 0; i < save.Palette.Count; i++)
        {
            string id = save.Palette[i];
            if (id.Length == 0)
            {
                handles[i] = FloorTypeHandle.None;
            }
            else if (content.FloorTypes.Contains(id))
            {
                handles[i] = content.FloorHandle(id);
            }
            else
            {
                throw new SaveLoadException($"The save uses floor type '{id}', which this game doesn't have.");
            }
        }

        if (save.Runs.Count % 2 != 0)
        {
            throw new SaveLoadException($"Floor {save.Level} tile data is damaged (odd run list).");
        }

        long total = 0;
        for (int i = 0; i < save.Runs.Count; i += 2)
        {
            total += save.Runs[i + 1];
        }

        long expected = (long)grid.Width * grid.Height;
        if (total != expected)
        {
            throw new SaveLoadException($"Floor {save.Level} has {total} tiles in the save; expected {expected}.");
        }

        int tile = 0;
        for (int i = 0; i < save.Runs.Count; i += 2)
        {
            int paletteIndex = save.Runs[i];
            int length = save.Runs[i + 1];
            if (paletteIndex < 0 || paletteIndex >= handles.Length || length <= 0)
            {
                throw new SaveLoadException($"Floor {save.Level} tile data is damaged (bad run at {i / 2}).");
            }

            for (int n = 0; n < length; n++, tile++)
            {
                grid.SetFloor(new TileCoord(tile % grid.Width, tile / grid.Width), handles[paletteIndex]);
            }
        }

        if (save.Edges.Count % 4 != 0)
        {
            throw new SaveLoadException($"Floor {save.Level} wall data is damaged.");
        }

        for (int i = 0; i < save.Edges.Count; i += 4)
        {
            var axis = save.Edges[i + 2] == 0 ? EdgeAxis.Horizontal : EdgeAxis.Vertical;
            var kind = (EdgeKind)save.Edges[i + 3];
            if (!Enum.IsDefined(kind))
            {
                throw new SaveLoadException($"Floor {save.Level} has an unknown wall kind {save.Edges[i + 3]}.");
            }

            grid.SetEdge(new EdgeCoord(save.Edges[i], save.Edges[i + 1], axis), kind);
        }

        foreach (var o in save.Objects)
        {
            var def = content.Objects.Get(o.DefId);
            var rotation = (GridRotation)(o.Rotation & 3);
            var (w, h) = rotation.RotateSize(def.Width, def.Height);
            grid.AddObject(new PlacedObject(o.Id, o.DefId, grid.Level, new TileRect(o.X, o.Y, w, h), rotation));
        }

        foreach (var s in save.Stalls)
        {
            var rotation = (GridRotation)(s.Rotation & 3);
            var (w, h) = rotation.RotateSize(Building.BuildRules.StallWidth, Building.BuildRules.StallLength);
            var role = Enum.TryParse<StallRole>(s.Role, out var parsedRole) ? parsedRole : StallRole.Display;
            grid.AddStall(new ParkingStall(s.Id, grid.Level, new TileRect(s.X, s.Y, w, h), rotation, role) { CarId = s.CarId });
        }
    }
}
