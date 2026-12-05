using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Grid;
using Godot;

namespace DealershipTycoon.Game.Building;

/// <summary>
/// Build mode input and preview. Turns mouse drags into build commands and draws a ghost of what would
/// be built, green if it can be and red if not. The cost or reason goes to <see cref="GameSession.BuildPreviewText"/>.
/// Floors: drag a rectangle. Walls: drag between grid corners (a line, or a room outline).
/// Doors and windows: click a wall. Objects and stalls: click; R rotates. Demolish: click, or drag a box.
/// With no tool, clicking an object or stall picks it up to move it (The Sims / Software Inc style). Holding Ctrl
/// turns any tool into Demolish. Right-click cancels an active tool or shows options for a placed item.
/// </summary>
public partial class BuildController : Node2D, ISessionView
{
    private static readonly Color OkColor = new(0.35f, 0.9f, 0.45f, 0.35f);
    private static readonly Color OkLine = new(0.35f, 0.95f, 0.45f, 0.95f);
    private static readonly Color BadColor = new(0.95f, 0.3f, 0.25f, 0.35f);
    private static readonly Color BadLine = new(1f, 0.35f, 0.3f, 0.95f);

    private static readonly BuildTool DemolishTool = new(BuildToolKind.Demolish);

    private GameSession? _session;
    private WorldPos? _dragStart;
    private BuildTool? _dragTool;
    private WorldPos _mouse;

    // Preview, rebuilt every frame.
    private readonly List<Rect2> _previewRects = [];
    private readonly List<(Vector2 A, Vector2 B)> _previewLines = [];
    private (Vector2 A, Vector2 B)? _previewDoor;
    private readonly List<(Vector2 A, Vector2 B)> _removedLines = [];
    private bool _previewOk;
    private readonly List<(Rect2 Rect, string Label, bool Ok, bool Hovered)> _landStrips = [];
    private static readonly Color LandLine = new(1f, 0.85f, 0.35f, 0.95f);
    private static readonly Color DoorPreview = new(0.95f, 0.7f, 0.35f);

    public void Bind(GameSession session)
    {
        _session = session;
        session.ToolChanged += () => _dragStart = null;
        session.ModeChanged += () => _dragStart = null;
    }

    public override void _Process(double delta)
    {
        if (_session is null)
        {
            return;
        }

        _mouse = _session.Projection.ToWorld(GetGlobalMousePosition());
        BuildPreview();
        QueueRedraw();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_session is not { } session)
        {
            return;
        }

        if (session.Mode != InteractionMode.Build)
        {
            if (session.ParkingMoveCars.Count == 0 && @event is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } liveClick
                && OpenMapMenu(liveClick, buildMode: false)) GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(InputActions.Rotate) && !@event.IsEcho())
        {
            _session.RotateBuild();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(InputActions.Cancel) && !@event.IsEcho())
        {
            Cancel();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is not InputEventMouseButton button)
        {
            return;
        }

        if (button.ButtonIndex == MouseButton.Right && button.Pressed)
        {
            if (_dragStart is not null || ActiveTool is not null || !OpenMapMenu(button, buildMode: true)) Cancel();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (button.ButtonIndex != MouseButton.Left)
        {
            return;
        }

        var pos = _session.Projection.ToWorld(GetCanvasTransform().AffineInverse() * button.Position);
        if (button.Pressed)
        {
            if (ActiveTool is not { } tool)
            {
                // No tool: pick up whatever is under the mouse.
                if (TryPickUp(pos))
                {
                    GetViewport().SetInputAsHandled();
                }

                return;
            }

            if (tool.Kind == BuildToolKind.Land)
            {
                if (LandSideAt(pos) is { } side) AskToBuyLand(session, side);
            }
            else if (IsDragTool(tool.Kind))
            {
                _dragStart = pos;
                _dragTool = tool; // keep the tool the drag began with, even if Ctrl is let go
            }
            else
            {
                Apply(tool, pos, pos);
            }
        }
        else if (_dragStart is { } start && _dragTool is { } dragged)
        {
            Apply(dragged, start, pos);
            _dragStart = null;
            _dragTool = null;
        }

        GetViewport().SetInputAsHandled();
    }

    private bool OpenMapMenu(InputEventMouseButton click, bool buildMode)
    {
        var session = _session!;
        var sim = session.Sim;
        var grid = session.CurrentFloorGrid;
        var pos = session.Projection.ToWorld(GetCanvasTransform().AffineInverse() * click.Position);
        var tile = TileCoord.FromWorld(pos);
        if (!grid.InBounds(tile)) return false;

        if (buildMode && DemolishEdgeTarget(pos) is { } edge)
        {
            var kind = grid.GetEdge(edge);
            var check = BuildRules.DemolishEdges(sim, grid.Level, [edge]);
            session.ShowContextMenu(click.Position,
            [new($"Remove {kind.ToString().ToLowerInvariant()}…", () =>
            {
                if (grid.GetEdge(edge) == kind) session.Issue(new DemolishEdgesCommand(grid.Level, [edge]));
            }, check.Reason, $"Remove this {kind.ToString().ToLowerInvariant()}?")]);
            return true;
        }

        var placed = grid.ObjectAt(tile);
        var stall = grid.StallAt(tile);
        if (placed is null && (stall is null || (!buildMode && stall.CarId != 0))) return false;

        string name = placed is null ? "parking space" : session.Content.Objects.Get(placed.DefId).Name;
        string? moveBlocked = stall is { ReservedForCarId: not 0 } ? "A car is on its way to this space."
            : stall is not null && sim.FindCar(stall.CarId) is { Status: not DealershipTycoon.Sim.Inventory.CarStatus.OnStall }
                ? "Wait for the car to park." : null;
        var demolition = BuildRules.DemolishAt(sim, grid.Level, tile);
        bool StillThere() => placed is not null ? grid.ObjectAt(tile)?.Id == placed.Id : grid.StallAt(tile)?.Id == stall!.Id;
        var options = new List<ContextOption>
        {
            new(buildMode ? $"Move {name}" : $"Move {name} in Build", () =>
            {
                if (session.CurrentFloor == grid.Level && StillThere()) TryPickUp(pos);
            }, moveBlocked),
            new($"Remove {name}…", () =>
            {
                if (StillThere()) session.Issue(new DemolishAtCommand(grid.Level, tile));
            }, demolition.Reason, $"Remove this {name}?"),
        };
        if (stall is not null && placed is null)
        {
            foreach (var (role, use) in UI.SpaceUse.All.Where(u => u.Role != stall.Role))
                options.Add(new($"Mark space \"{use}\"", () => session.Issue(new SetStallRoleCommand([stall.Id], role))));
        }
        if (!buildMode && stall is { IsFree: true }
            && sim.FindCar(session.SelectedCarId) is { Status: DealershipTycoon.Sim.Inventory.CarStatus.OnStall or DealershipTycoon.Sim.Inventory.CarStatus.AwaitingStall } car)
            options.Insert(0, new("Move selected car here", () => session.Issue(new MoveCarCommand(car.Id, stall.Id))));
        session.ShowContextMenu(click.Position, options);
        return true;
    }

    /// <summary>The tool in use right now: Demolish while Ctrl is held (unless carrying something), else the selected one.</summary>
    private BuildTool? ActiveTool =>
        Input.IsKeyPressed(Key.Ctrl) && _session!.Tool?.Kind != BuildToolKind.Move ? DemolishTool : _session!.Tool;

    /// <summary>Picks up the object or stall under the mouse to move it. False if there's nothing there.</summary>
    private bool TryPickUp(WorldPos pos)
    {
        var session = _session!;
        var tile = TileCoord.FromWorld(pos);
        var grid = session.CurrentFloorGrid;
        if (!grid.InBounds(tile))
        {
            return false;
        }

        if (grid.ObjectAt(tile) is { } placed)
        {
            session.SetBuildRotation(placed.Rotation);
            session.SetTool(new BuildTool(BuildToolKind.Move) { Target = new MoveTarget(false, placed.Id, placed.DefId) });
            return true;
        }

        if (grid.StallAt(tile) is { } stall)
        {
            session.SetBuildRotation(stall.Rotation);
            session.SetTool(new BuildTool(BuildToolKind.Move) { Target = new MoveTarget(true, stall.Id, null) });
            return true;
        }

        return false;
    }

    private void Cancel()
    {
        if (_dragStart is not null)
        {
            _dragStart = null;
            _dragTool = null;
        }
        else if (_session!.Tool is not null)
        {
            _session.SetTool(null);
        }
        else
        {
            _session.SetMode(InteractionMode.Play);
        }
    }

    private static bool IsDragTool(BuildToolKind kind) =>
        kind is BuildToolKind.Floor or BuildToolKind.Walls or BuildToolKind.Room or BuildToolKind.Demolish or BuildToolKind.SpaceUse
            or BuildToolKind.Stall;

    /// <summary>The parking spaces a box from one corner to the other touches.</summary>
    private List<ParkingStall> StallsIn(WorldPos a, WorldPos b)
    {
        var box = TileSpan(a, b);
        return _session!.CurrentFloorGrid.Stalls
            .Where(s => s.Rect.X < box.Right && box.X < s.Rect.Right && s.Rect.Y < box.Bottom && box.Y < s.Rect.Bottom)
            .ToList();
    }

    /// <summary>A demolish drag that covers more than one tile clears the whole box.</summary>
    private static bool IsAreaDrag(WorldPos from, WorldPos to) => TileCoord.FromWorld(from) != TileCoord.FromWorld(to);

    /// <summary>R turns the room tool's door around the room: south (toward the road), west, north, east.</summary>
    public static Direction DoorSide(GridRotation rotation) => rotation switch
    {
        GridRotation.R90 => Direction.West,
        GridRotation.R180 => Direction.North,
        GridRotation.R270 => Direction.East,
        _ => Direction.South,
    };

    private void Apply(BuildTool tool, WorldPos from, WorldPos to)
    {
        var session = _session!;
        int level = session.CurrentFloor;
        switch (tool.Kind)
        {
            case BuildToolKind.Floor:
                session.Issue(new PaintFloorCommand(level, TileSpan(from, to), tool.Id!));
                break;
            case BuildToolKind.Room:
                session.Issue(new BuildRoomCommand(level, TileSpan(from, to), tool.Id!, DoorSide(session.BuildRotation)));
                break;
            case BuildToolKind.Walls:
                session.Issue(new BuildEdgesCommand(level, EdgeCoord.Between(EdgeCoord.NearestCorner(from), EdgeCoord.NearestCorner(to)), EdgeKind.Wall));
                break;
            case BuildToolKind.Door:
                session.Issue(new BuildEdgesCommand(level, [EdgeCoord.Nearest(to).Edge], EdgeKind.Door));
                break;
            case BuildToolKind.Window:
                session.Issue(new BuildEdgesCommand(level, [EdgeCoord.Nearest(to).Edge], EdgeKind.Window));
                break;
            case BuildToolKind.Object:
                session.Issue(new PlaceObjectCommand(level, tool.Id!, ObjectOrigin(tool.Id!, to), session.BuildRotation));
                break;
            case BuildToolKind.Stall:
                var row = BuildRules.StallRow(StallOrigin(from), StallOrigin(to), session.BuildRotation);
                session.Issue(row.Count == 1
                    ? new PlaceStallCommand(level, row[0], session.BuildRotation)
                    : new PlaceStallsCommand(level, row, session.BuildRotation));
                break;
            case BuildToolKind.SpaceUse:
                session.Issue(new SetStallRoleCommand(StallsIn(from, to).Select(s => s.Id).ToList(), Enum.Parse<StallRole>(tool.Id!)));
                break;
            case BuildToolKind.Move when tool.Target is { } target:
            {
                session.Issue(target.IsStall
                    ? new MoveStallCommand(level, target.Id, StallOrigin(to), session.BuildRotation)
                    : new MoveObjectCommand(level, target.Id, ObjectOrigin(target.ObjectDefId!, to), session.BuildRotation));

                // Put down: back to empty hands. Refused (the reason shows as an alert): still carrying it.
                int revision = session.CurrentFloorGrid.Revision;
                session.Sim.ProcessCommands();
                if (session.CurrentFloorGrid.Revision != revision)
                {
                    session.SetTool(null);
                }

                break;
            }

            case BuildToolKind.Demolish when IsAreaDrag(from, to):
                DemolishAreaAsking(session, level, TileSpan(from, to));
                break;
            case BuildToolKind.Demolish:
                if (DemolishEdgeTarget(to) is { } edge)
                {
                    session.Issue(new DemolishEdgesCommand(level, [edge]));
                }
                else
                {
                    session.Issue(new DemolishAtCommand(level, TileCoord.FromWorld(to)));
                }

                break;
        }
    }

    /// <summary>The most things one drag takes down without asking first.</summary>
    private const int DemolishWithoutAsking = 20;

    /// <summary>There's no undo, so a drag that would take down a lot asks first.</summary>
    private static void DemolishAreaAsking(GameSession session, int level, TileRect rect)
    {
        var command = new DemolishAreaCommand(level, rect);
        var (check, plan) = BuildRules.DemolishArea(session.Sim, level, rect);
        if (!check.Ok || plan is null || plan.Edges.Count + plan.ObjectIds.Count + plan.StallIds.Count <= DemolishWithoutAsking)
        {
            session.Issue(command);
            return;
        }

        var parts = new[]
        {
            plan.Edges.Count > 0 ? $"{plan.Edges.Count} m of walls, doors and windows" : null,
            plan.ObjectIds.Count > 0 ? $"{plan.ObjectIds.Count} item{(plan.ObjectIds.Count == 1 ? string.Empty : "s")}" : null,
            plan.StallIds.Count > 0 ? $"{plan.StallIds.Count} parking space{(plan.StallIds.Count == 1 ? string.Empty : "s")}" : null,
        }.OfType<string>().ToList();
        string list = parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}";
        session.RequestConfirm(
            $"Remove {list}?\nYou get ${-check.Cost:N0} back, half of what it cost. There's no undo.",
            () => session.Issue(command));
    }

    private static TileRect TileSpan(WorldPos a, WorldPos b)
    {
        var ta = TileCoord.FromWorld(a);
        var tb = TileCoord.FromWorld(b);
        int x0 = Math.Min(ta.X, tb.X), y0 = Math.Min(ta.Y, tb.Y);
        return new TileRect(x0, y0, Math.Abs(ta.X - tb.X) + 1, Math.Abs(ta.Y - tb.Y) + 1);
    }

    /// <summary>Objects are placed centered on the cursor.</summary>
    private TileCoord ObjectOrigin(string objectId, WorldPos pos)
    {
        var def = _session!.Content.Objects.Get(objectId);
        var (w, h) = _session.BuildRotation.RotateSize(def.Width, def.Height);
        return CenteredOrigin(pos, w, h);
    }

    private TileCoord StallOrigin(WorldPos pos)
    {
        var (w, h) = _session!.BuildRotation.RotateSize(BuildRules.StallWidth, BuildRules.StallLength);
        return CenteredOrigin(pos, w, h);
    }

    private static TileCoord CenteredOrigin(WorldPos pos, int w, int h) =>
        new((int)Math.Floor(pos.X - w / 2.0 + 0.5), (int)Math.Floor(pos.Y - h / 2.0 + 0.5));

    /// <summary>The demolish tool removes a wall piece when the cursor is close to one, otherwise what's on the tile.</summary>
    private EdgeCoord? DemolishEdgeTarget(WorldPos pos)
    {
        var (edge, distance) = EdgeCoord.Nearest(pos);
        var grid = _session!.CurrentFloorGrid;
        return distance < 0.22 && grid.InBounds(edge) && grid.GetEdge(edge) != EdgeKind.None ? edge : null;
    }

    // ------------------------------------------------------------------ preview

    private void BuildPreview()
    {
        var session = _session!;
        _previewRects.Clear();
        _previewLines.Clear();
        _removedLines.Clear();
        _previewDoor = null;
        _landStrips.Clear();
        session.BuildPreviewText = null;

        if (session.Mode == InteractionMode.Build && ActiveTool?.Kind == BuildToolKind.Land)
        {
            PreviewLand();
            return;
        }

        if (session.Mode != InteractionMode.Build || session.HoveredTile is null)
        {
            return;
        }

        var sim = session.Sim;
        var projection = session.Projection;
        int level = session.CurrentFloor;
        var from = _dragStart ?? _mouse;
        BuildCheck check;
        string? hint = null;

        if ((_dragTool ?? ActiveTool) is not { } tool)
        {
            // Empty hands: show what a click would pick up.
            var tile = TileCoord.FromWorld(_mouse);
            var grid = session.CurrentFloorGrid;
            var target = grid.InBounds(tile) ? grid.ObjectAt(tile)?.Footprint ?? grid.StallAt(tile)?.Rect : null;
            if (target is { } rect)
            {
                _previewRects.Add(projection.RectToCanvas(rect));
                _previewOk = true;
                session.BuildPreviewOk = true;
                session.BuildPreviewText = "Click to move it  ·  Ctrl+click to remove it";
            }

            return;
        }

        switch (tool.Kind)
        {
            case BuildToolKind.Move when tool.Target is { } target:
            {
                TileRect footprint;
                if (target.IsStall)
                {
                    var origin = StallOrigin(_mouse);
                    check = BuildRules.PlaceStall(sim, level, origin, session.BuildRotation, free: true, ignoreStallId: target.Id);
                    footprint = BuildRules.StallFootprint(origin, session.BuildRotation);
                }
                else
                {
                    var def = session.Content.Objects.Get(target.ObjectDefId!);
                    var origin = ObjectOrigin(target.ObjectDefId!, _mouse);
                    check = BuildRules.PlaceObject(sim, level, target.ObjectDefId!, origin, session.BuildRotation, free: true, ignoreObjectId: target.Id);
                    footprint = BuildRules.ObjectFootprint(def, origin, session.BuildRotation);
                }

                _previewRects.Add(projection.RectToCanvas(footprint));
                AddFacingLine(footprint, session.BuildRotation);
                if (check.Ok)
                {
                    hint = "Put it here  ·  R rotates  ·  right-click puts it back";
                }

                break;
            }

            case BuildToolKind.Floor:
            {
                var rect = TileSpan(from, _mouse);
                check = BuildRules.PaintFloor(sim, level, rect, tool.Id!);
                _previewRects.Add(projection.RectToCanvas(rect));
                break;
            }

            case BuildToolKind.Room:
            {
                var rect = TileSpan(from, _mouse);
                var side = DoorSide(session.BuildRotation);
                (check, var room) = BuildRules.BuildRoom(sim, level, rect, tool.Id!, side);
                _previewRects.Add(projection.RectToCanvas(rect));
                if (_dragStart is null)
                {
                    check = new BuildCheck(true, 0, null);
                    hint = $"Drag a box. Door on the {side.ToString().ToLowerInvariant()} side (R to turn). Overlap a room to make it bigger";
                }
                else if (room is { Extends: { } name })
                {
                    // Show what gets built and, in red, what comes down.
                    AddEdgeLines(room.NewWalls);
                    foreach (var edge in room.RemovedEdges) _removedLines.Add(EdgeLine(edge));
                    if (room.NewDoor) _previewDoor = EdgeLine(room.Door);
                    if (check.Ok) hint = $"Make the {name.ToLowerInvariant()} bigger  ·  {(check.Cost < 0 ? $"refund ${-check.Cost:N0}" : $"${check.Cost:N0}")}";
                    break;
                }

                AddEdgeLines(EdgeCoord.Between(new TileCoord(rect.X, rect.Y), new TileCoord(rect.Right, rect.Bottom)));
                _previewDoor = EdgeLine(BuildRules.RoomDoorEdge(rect, side));
                break;
            }

            case BuildToolKind.Walls:
            {
                var edges = EdgeCoord.Between(EdgeCoord.NearestCorner(from), EdgeCoord.NearestCorner(_mouse));
                check = edges.Count == 0 ? BuildCheck.Fail("Drag along the grid lines to build walls.") : BuildRules.BuildEdges(sim, level, edges, EdgeKind.Wall);
                if (edges.Count == 0)
                {
                    var corner = projection.ToCanvas(new WorldPos(EdgeCoord.NearestCorner(_mouse).X, EdgeCoord.NearestCorner(_mouse).Y));
                    _previewRects.Add(new Rect2(corner - new Vector2(4, 4), new Vector2(8, 8)));
                }

                AddEdgeLines(edges);
                break;
            }

            case BuildToolKind.Door or BuildToolKind.Window:
            {
                var edge = EdgeCoord.Nearest(_mouse).Edge;
                check = BuildRules.BuildEdges(sim, level, [edge], tool.Kind == BuildToolKind.Door ? EdgeKind.Door : EdgeKind.Window);
                AddEdgeLines([edge]);
                break;
            }

            case BuildToolKind.Object:
            {
                var def = session.Content.Objects.Get(tool.Id!);
                var origin = ObjectOrigin(tool.Id!, _mouse);
                check = BuildRules.PlaceObject(sim, level, tool.Id!, origin, session.BuildRotation);
                var footprint = BuildRules.ObjectFootprint(def, origin, session.BuildRotation);
                _previewRects.Add(projection.RectToCanvas(footprint));
                AddFacingLine(footprint, session.BuildRotation);
                break;
            }

            case BuildToolKind.Stall:
            {
                var row = BuildRules.StallRow(StallOrigin(from), StallOrigin(_mouse), session.BuildRotation);
                var checks = row.Select(origin => (Footprint: BuildRules.StallFootprint(origin, session.BuildRotation),
                    Check: BuildRules.PlaceStall(sim, level, origin, session.BuildRotation))).ToList();
                var fits = checks.Where(c => c.Check.Ok).ToList();
                if (row.Count == 1 || fits.Count == 0)
                {
                    check = checks[0].Check;
                    foreach (var space in checks)
                    {
                        _previewRects.Add(projection.RectToCanvas(space.Footprint));
                        AddFacingLine(space.Footprint, session.BuildRotation);
                    }

                    if (check.Ok && _dragStart is null) hint = $"${check.Cost:N0}  ·  drag for a row  ·  R rotates";
                    break;
                }

                // Green for what will be built, red outlines for what is in the way.
                foreach (var space in fits)
                {
                    _previewRects.Add(projection.RectToCanvas(space.Footprint));
                    AddFacingLine(space.Footprint, session.BuildRotation);
                }

                foreach (var space in checks.Where(c => !c.Check.Ok)) AddOutline(space.Footprint);

                // The same cash has to cover all of them, so count only what it reaches.
                long each = fits[0].Check.Cost;
                int paid = fits.Count;
                while (paid > 1 && !sim.CanAfford(paid * each)) paid--;
                check = new BuildCheck(true, paid * each, null);
                int left = row.Count - paid;
                hint = $"{paid} space{(paid == 1 ? string.Empty : "s")}  ·  ${paid * each:N0}"
                    + (left == 0 ? string.Empty : paid < fits.Count ? $"  ·  cash covers only {paid}" : $"  ·  {left} won't fit");
                break;
            }

            case BuildToolKind.SpaceUse:
            {
                var spaces = StallsIn(from, _mouse);
                foreach (var space in spaces) _previewRects.Add(projection.RectToCanvas(space.Rect));
                string use = UI.SpaceUse.Name(Enum.Parse<StallRole>(tool.Id!));
                check = spaces.Count > 0 ? new BuildCheck(true, 0, null) : BuildCheck.Fail("Click a parking space, or drag a box over several.");
                if (spaces.Count > 0) hint = $"{use}: {spaces.Count} space{(spaces.Count == 1 ? string.Empty : "s")}  ·  free";
                if (_dragStart is not null || spaces.Count == 0) _previewRects.Add(projection.RectToCanvas(TileSpan(from, _mouse)));
                break;
            }

            case BuildToolKind.Demolish when _dragStart is { } start && IsAreaDrag(start, _mouse):
            {
                var rect = TileSpan(start, _mouse);
                (check, var plan) = BuildRules.DemolishArea(sim, level, rect);
                _previewRects.Add(projection.RectToCanvas(rect));
                if (plan is not null)
                {
                    AddEdgeLines(plan.Edges);
                    if (check.Ok && plan.StallsKeptForCars > 0)
                    {
                        hint = $"Refund ${-check.Cost:N0}  ·  {plan.StallsKeptForCars} space(s) with cars stay";
                    }
                }

                break;
            }

            case BuildToolKind.Demolish:
            {
                if (DemolishEdgeTarget(_mouse) is { } edge)
                {
                    check = BuildRules.DemolishEdges(sim, level, [edge]);
                    AddEdgeLines([edge]);
                }
                else
                {
                    var tile = TileCoord.FromWorld(_mouse);
                    check = BuildRules.DemolishAt(sim, level, tile);
                    var grid = session.CurrentFloorGrid;
                    var rect = grid.ObjectAt(tile)?.Footprint ?? grid.StallAt(tile)?.Rect ?? new TileRect(tile.X, tile.Y, 1, 1);
                    _previewRects.Add(projection.RectToCanvas(rect));
                }

                break;
            }

            default:
                return;
        }

        _previewOk = check.Ok;
        session.BuildPreviewOk = check.Ok;
        session.BuildPreviewText = hint ?? (!check.Ok
            ? check.Reason
            : check.Cost < 0
                ? $"Refund ${-check.Cost:N0}"
                : check.Cost == 0 ? "Free" : $"${check.Cost:N0}");
    }

    /// <summary>Which buyable strip of ground a spot on the map falls in, if any.</summary>
    private LandSide? LandSideAt(WorldPos pos)
    {
        var tile = TileCoord.FromWorld(pos);
        foreach (var side in Enum.GetValues<LandSide>())
        {
            if (BuildRules.BuyLand(_session!.Sim, side).Strip is { } strip && strip.Contains(tile)) return side;
        }

        return null;
    }

    /// <summary>Every strip that can still be bought, with its price; the one under the mouse is filled in.</summary>
    private void PreviewLand()
    {
        var session = _session!;
        var hovered = session.HoveredTile is null ? null : LandSideAt(_mouse);
        foreach (var side in Enum.GetValues<LandSide>())
        {
            var (check, strip) = BuildRules.BuyLand(session.Sim, side);
            if (strip is not { } land) continue;
            _landStrips.Add((session.Projection.RectToCanvas(land), $"${check.Cost:N0}", check.Ok, side == hovered));
            if (side != hovered) continue;
            session.BuildPreviewOk = check.Ok;
            session.BuildPreviewText = check.Ok
                ? $"Land to the {side.ToString().ToLowerInvariant()}: ${check.Cost:N0}  ·  click to buy"
                : check.Reason;
        }
    }

    /// <summary>Land can't be sold back, so buying it asks first.</summary>
    public static void AskToBuyLand(GameSession session, LandSide side)
    {
        var (check, strip) = BuildRules.BuyLand(session.Sim, side);
        if (!check.Ok || strip is not { } land)
        {
            session.Issue(new BuyLandCommand(side)); // refused: the reason shows as an alert
            return;
        }

        int depth = Math.Min(land.Width, land.Height);
        session.RequestConfirm(
            $"Buy {depth} m more land to the {side.ToString().ToLowerInvariant()} for ${check.Cost:N0}?\n"
            + "It comes as grass: pave it before you park on it. Land can't be sold back.",
            () => session.Issue(new BuyLandCommand(side)));
    }

    private void AddOutline(TileRect rect)
    {
        var box = _session!.Projection.RectToCanvas(rect);
        var topRight = new Vector2(box.End.X, box.Position.Y);
        var bottomLeft = new Vector2(box.Position.X, box.End.Y);
        _removedLines.AddRange([(box.Position, topRight), (topRight, box.End), (box.End, bottomLeft), (bottomLeft, box.Position)]);
    }

    private (Vector2 A, Vector2 B) EdgeLine(EdgeCoord edge)
    {
        var a = new WorldPos(edge.X, edge.Y);
        var b = edge.Axis == EdgeAxis.Horizontal ? new WorldPos(edge.X + 1, edge.Y) : new WorldPos(edge.X, edge.Y + 1);
        return (_session!.Projection.ToCanvas(a), _session.Projection.ToCanvas(b));
    }

    private void AddEdgeLines(IEnumerable<EdgeCoord> edges)
    {
        foreach (var edge in edges)
        {
            var a = new WorldPos(edge.X, edge.Y);
            var b = edge.Axis == EdgeAxis.Horizontal ? new WorldPos(edge.X + 1, edge.Y) : new WorldPos(edge.X, edge.Y + 1);
            _previewLines.Add((_session!.Projection.ToCanvas(a), _session.Projection.ToCanvas(b)));
        }
    }

    /// <summary>A short line on the side the object or car faces, so rotation is visible.</summary>
    private void AddFacingLine(TileRect footprint, GridRotation rotation)
    {
        var r = _session!.Projection.RectToCanvas(footprint);
        var (a, b) = rotation switch
        {
            GridRotation.R0 => (r.Position, new Vector2(r.End.X, r.Position.Y)),
            GridRotation.R90 => (new Vector2(r.End.X, r.Position.Y), r.End),
            GridRotation.R180 => (new Vector2(r.Position.X, r.End.Y), r.End),
            _ => (r.Position, new Vector2(r.Position.X, r.End.Y)),
        };
        _previewLines.Add((a, b));
    }

    public override void _Draw()
    {
        // The labels stay readable however far out the camera is.
        float zoom = Math.Max(0.1f, GetCanvasTransform().Scale.X);
        foreach (var (rect, label, ok, hovered) in _landStrips)
        {
            var color = ok ? LandLine : BadLine;
            DrawRect(rect, new Color(color, hovered ? 0.35f : 0.12f));
            DrawRect(rect, color, filled: false, width: 2f / zoom);
            Rendering.WorldView.DrawPill(this, ThemeDB.FallbackFont, rect.GetCenter(), label, (int)(14 / zoom),
                new Color(0.08f, 0.10f, 0.14f, 0.85f), ok ? Colors.White : BadLine);
        }

        if (_previewRects.Count == 0 && _previewLines.Count == 0)
        {
            return;
        }

        var fill = _previewOk ? OkColor : BadColor;
        var line = _previewOk ? OkLine : BadLine;
        foreach (var rect in _previewRects)
        {
            DrawRect(rect, fill);
            DrawRect(rect, line, filled: false, width: 1.5f);
        }

        foreach (var (a, b) in _previewLines)
        {
            DrawLine(a, b, line, 4f);
        }

        foreach (var (a, b) in _removedLines)
        {
            DrawLine(a, b, BadLine, 4f);
        }

        if (_previewDoor is { } door)
        {
            DrawLine(door.A, door.B, DoorPreview, 6f);
        }
    }
}
