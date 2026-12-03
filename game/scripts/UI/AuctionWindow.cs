using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Inventory;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// This week's wholesale auction. Pick a car from the list, then inspect it, bid on it live, or leave an absentee
/// max bid. Live bidding puts the car on the block: the price climbs, the other dealers show how they feel about
/// it (eager, thinking, hesitating, out), and the auctioneer calls "going once, going twice, sold".
/// Keys while a car is on the block: Space or Enter bids, J jumps the bid, X drops out. The game is paused while
/// you're at the auction.
/// </summary>
public partial class AuctionWindow : HudWindow
{
    private const double BeatSeconds = 0.25;
    private static readonly string[] Columns = ["Car", "Grade", "Miles", "Known problems", "Dealers pay", "Result"];

    private GameSession _session = null!;
    private Tree _tree = null!;
    private Label _info = null!;

    // Lot details (no sale running).
    private VBoxContainer _details = null!;
    private Label _lotTitle = null!;
    private Label _lotFacts = null!;
    private Button _inspectButton = null!;
    private Button _liveButton = null!;
    private SpinBox _absentee = null!;
    private Button _absenteeButton = null!;

    // The block (a sale running or just finished).
    private VBoxContainer _block = null!;
    private Label _blockTitle = null!;
    private Label _price = null!;
    private Label _leader = null!;
    private Label _calls = null!;
    private VBoxContainer _rivals = null!;
    private Label _log = null!;
    private Button _bidButton = null!;
    private Button _jumpButton = null!;
    private Button _dropButton = null!;
    private Button _doneButton = null!;
    private Label _limit = null!;

    private int _selectedLotId;
    private string _signature = string.Empty;
    private bool _suppressSelect;
    private double _beatClock;
    private GameSpeed? _speedBeforeAuction;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Auction", new Vector2(980, 0));
        Closed += OnClosed;

        _info = Ui.Label(string.Empty, UiTheme.Muted);
        Body.AddChild(_info);
        _consigned = Ui.Label(string.Empty, UiTheme.Accent, 13);
        _consigned.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _consigned.CustomMinimumSize = new Vector2(940, 0);
        Body.AddChild(_consigned);

        _tree = new Tree
        {
            Columns = Columns.Length,
            ColumnTitlesVisible = true,
            HideRoot = true,
            SelectMode = Tree.SelectModeEnum.Row,
            CustomMinimumSize = new Vector2(940, 250),
            FocusMode = FocusModeEnum.Click,
        };
        for (int i = 0; i < Columns.Length; i++)
        {
            _tree.SetColumnTitle(i, Columns[i]);
            _tree.SetColumnExpand(i, i is 0 or 3);
            _tree.SetColumnCustomMinimumWidth(i, i switch { 0 => 210, 3 => 200, 4 => 120, 5 => 190, _ => 60 });
        }

        _tree.ItemSelected += () =>
        {
            if (!_suppressSelect && _tree.GetSelected() is { } item)
            {
                SelectLot((int)item.GetMetadata(0).AsInt64());
            }
        };
        _tree.ItemActivated += StartLive; // double-click or Enter on a row
        Body.AddChild(_tree);
        Body.AddChild(new HSeparator());

        BuildDetails();
        BuildBlock();
        _autoStart = OS.GetCmdlineUserArgs().Contains("--live-auction");
    }

    /// <summary>Developer flag <c>--live-auction</c>: put the first lot on the block when the window opens.</summary>
    private bool _autoStart;

    /// <summary>The store's own cars waiting to run in the next sale.</summary>
    private Label _consigned = null!;

    private void BuildDetails()
    {
        _lotTitle = Ui.Label("Pick a car from the list.", UiTheme.Accent, 17);
        _lotFacts = Ui.Label(string.Empty, UiTheme.Muted);
        _lotFacts.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _lotFacts.CustomMinimumSize = new Vector2(920, 0);

        _inspectButton = Ui.Button("Inspect", () => _session.Issue(new InspectLotCommand(_selectedLotId)),
            "A mechanic looks it over before the sale. Finds most problems the auction didn't announce. The other dealers don't get the report.");
        _liveButton = UiTheme.Primary(Ui.Button("Bid live  (Enter)", StartLive, "Put the car on the block and bid against the room"));
        _absentee = Ui.MoneyBox(100, 50_000, 25, 1000);
        _absenteeButton = Ui.Button("Leave max bid", () => _session.Issue(new PlaceBidCommand(_selectedLotId, (long)_absentee.Value)),
            "Skip the sale: the auctioneer bids for you up to this amount. You pay one step over the best other dealer, if your max beats them all.");

        _details = Ui.Column(6, _lotTitle, _lotFacts,
            Ui.Row(10, _inspectButton, _liveButton, new VSeparator(), Ui.Label("or", UiTheme.Muted), _absentee, _absenteeButton));
        Body.AddChild(_details);
    }

    private void BuildBlock()
    {
        _blockTitle = Ui.Label(string.Empty, UiTheme.Accent, 17);
        _price = Ui.Label(string.Empty, Colors.White, 30);
        _leader = Ui.Label(string.Empty, null, 17);
        _calls = Ui.Label(string.Empty, UiTheme.Accent, 17);
        var left = Ui.Column(4, _blockTitle, _price, _leader, _calls);
        left.CustomMinimumSize = new Vector2(330, 0);

        _rivals = Ui.Column(3);
        var middle = Ui.Column(4, Ui.Label("In the room", UiTheme.Muted), _rivals);
        middle.CustomMinimumSize = new Vector2(260, 0);

        _log = Ui.Label(string.Empty, UiTheme.Muted);
        _log.CustomMinimumSize = new Vector2(320, 120);
        _log.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var right = Ui.Column(4, Ui.Label("Auctioneer", UiTheme.Muted), _log);

        _bidButton = UiTheme.Primary(Ui.Button("Bid", () => Bid(1), "Raise one step (Space or Enter)"));
        _jumpButton = Ui.Button("Jump", () => Bid(AuctionBidCommand.JumpSteps), "Raise three steps at once (J). Nervous dealers may fold.");
        _dropButton = Ui.Button("Drop out  (X)", Drop, "Stop bidding on this car; the room settles it");
        _doneButton = Ui.Button("Back to the list", () =>
        {
            _shownResultFor = _session.Sim.LiveAuction?.LotId ?? 0;
            Refresh();
        }, "Pick another car");
        _limit = Ui.Label(string.Empty, UiTheme.Muted);
        foreach (var button in new[] { _bidButton, _jumpButton, _dropButton, _doneButton })
        {
            button.CustomMinimumSize = new Vector2(0, 38);
        }

        _block = Ui.Column(8,
            Ui.Row(18, left, new VSeparator(), middle, new VSeparator(), right),
            Ui.Row(10, _bidButton, _jumpButton, _dropButton, _doneButton, _limit));
        _block.Visible = false;
        Body.AddChild(_block);
    }

    private readonly List<(Label Name, Label Mood)> _rivalRows = [];
    private AuctionRun? _rivalRowsFor;

    /// <summary>The lot whose finished sale the player already dismissed.</summary>
    private int _shownResultFor;

    private AuctionLot? FindLot(int id) => _session.Sim.FindLot(id);

    private void SelectLot(int lotId)
    {
        _selectedLotId = lotId;

        // Picking another car after a sale has finished means "back to the list": otherwise the finished sale stays
        // on screen and hides the new car's details (and its Inspect button).
        if (_session.Sim.LiveAuction is { Finished: true } finished)
        {
            _shownResultFor = finished.LotId;
        }

        if (FindLot(lotId) is { } lot && _session.Sim.FindAnyCar(lot.CarId) is { } car)
        {
            _absentee.Value = _session.Sim.Guide.AuctionWholesale(car);
        }

        Refresh();
    }

    private void StartLive()
    {
        if (FindLot(_selectedLotId) is not { Status: LotStatus.Open })
        {
            return;
        }

        _session.Issue(new StartAuctionCommand(_selectedLotId));
        _session.Sim.ProcessCommands();
        if (_session.Sim.LiveAuction is { Finished: false })
        {
            _speedBeforeAuction ??= _session.Runner.Speed;
            _session.SetSpeed(GameSpeed.Paused);
            _beatClock = 0;
        }

        Refresh();
    }

    private void Bid(int steps)
    {
        _session.Issue(new AuctionBidCommand(steps));
        _session.Sim.ProcessCommands();
        Refresh();
    }

    private void Drop()
    {
        _session.Issue(new AuctionPassCommand());
        _session.Sim.ProcessCommands();
        Refresh();
    }

    private void OnClosed()
    {
        // Walking out of the sale is dropping out of it.
        if (_session.Sim.LiveAuction is { Finished: false })
        {
            _session.Issue(new AuctionPassCommand());
        }

        if (_session.Sim.LiveAuction is { } last)
        {
            _shownResultFor = last.LotId; // don't greet the player with an old result next time
        }

        if (_speedBeforeAuction is { } speed)
        {
            _session.SetSpeed(speed);
            _speedBeforeAuction = null;
        }
    }

    public override void _Process(double delta)
    {
        // Rolled up, the sale waits for you.
        if (Visible && !Minimized && _session.Sim.LiveAuction is { Finished: false })
        {
            _beatClock += delta;
            while (_beatClock >= BeatSeconds)
            {
                _beatClock -= BeatSeconds;
                _session.Issue(new AuctionBeatCommand());
            }
        }

        base._Process(delta);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // Rolled up, or Ctrl held (Ctrl+X closes every window): the auction's keys stand down.
        if (!Visible || Minimized || @event is not InputEventKey { Pressed: true, Echo: false, CtrlPressed: false } key)
        {
            return;
        }

        var run = _session.Sim.LiveAuction;
        bool running = run is { Finished: false };
        switch (key.PhysicalKeycode)
        {
            case Key.Space or Key.Enter or Key.KpEnter when running:
                Bid(1);
                break;
            case Key.J when running:
                Bid(AuctionBidCommand.JumpSteps);
                break;
            case Key.X when running:
                Drop();
                break;
            case Key.Enter or Key.KpEnter when !running:
                StartLive();
                break;
            case Key.Space when !running:
                break; // don't unpause the game from behind the auction
            case Key.Key1 or Key.Key2 or Key.Key3 when running:
                break; // the clock stays stopped while a car is on the block
            default:
                return;
        }

        GetViewport().SetInputAsHandled();
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        if (_autoStart && sim.State.Auction.Lots.FirstOrDefault(l => l.Status == LotStatus.Open) is { } first)
        {
            _autoStart = false;
            _selectedLotId = first.Id;
            StartLive();
            return;
        }

        var house = sim.State.Auction;
        var balance = _session.Content.Balance.Auction;
        int daysToAuction = sim.DaysUntilNextAuction();
        _info.Text = $"You can spend {Ui.Money(sim.Ledger.FloorplanAvailable)} (car loan)  ·  cash {Ui.Money(sim.Ledger.Cash)}  ·  "
                     + $"auction fee {Ui.Money(sim.BuyerFeeFor(500))}-{Ui.Money(sim.BuyerFeeFor(50_000))} per car you win  ·  inspection {Ui.Money(balance.InspectionCost)}  ·  "
                     + $"new list in {daysToAuction} day{(daysToAuction == 1 ? string.Empty : "s")}  ·  "
                     + $"a serious problem they didn't mention? You can return it within {balance.ArbitrationDays} days";

        var mine = sim.Cars.Values.Where(c => c.Status == CarStatus.Consigned).OrderBy(c => c.Id).ToList();
        _consigned.Visible = mine.Count > 0;
        _consigned.Text = "Your cars in the next sale: " + string.Join("  ·  ", mine.Select(c =>
            $"{sim.Describe(c)} ({(c.AuctionReserve > 0 ? $"minimum {Ui.Money(c.AuctionReserve)}" : "no minimum")})"))
            + "  (send cars from their car card; withdraw there too)";

        string signature = $"{house.ListDay}|{_selectedLotId}|" + string.Join(';', house.Lots.Select(l => $"{l.Id}{l.Status}{l.Inspected}"));
        if (signature != _signature)
        {
            _signature = signature;
            RebuildList(sim, house);
        }

        var run = sim.LiveAuction;
        bool showBlock = run is not null && (!run.Finished || _shownResultFor != run.LotId) && house.Lots.Any(l => l.Id == run.LotId);
        _block.Visible = showBlock;
        _details.Visible = !showBlock;
        _tree.MouseFilter = run is { Finished: false } ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;
        if (showBlock)
        {
            RefreshBlock(run!);
        }
        else
        {
            RefreshDetails();
        }
    }

    private void RefreshDetails()
    {
        var sim = _session.Sim;
        if (FindLot(_selectedLotId) is not { } lot)
        {
            _lotTitle.Text = "Pick a car from the list.";
            _lotFacts.Text = "Bid live to read the room and outplay the other dealers, or leave a max bid and let the auctioneer handle it. Inspect first to find problems they don't know about.";
            _inspectButton.Disabled = _liveButton.Disabled = _absenteeButton.Disabled = true;
            return;
        }

        var car = sim.FindAnyCar(lot.CarId);
        if (car is null)
        {
            _lotTitle.Text = "Pick a car from the list.";
            _lotFacts.Text = string.Empty;
            _inspectButton.Disabled = _liveButton.Disabled = _absenteeButton.Disabled = true;
            return;
        }

        var content = _session.Content;
        var known = car.KnownDefects.Select(d => content.Defects.TryGet(d.DefectId, out var def) ? $"{def.Name} (~{Ui.Money(def.RepairCost)})" : d.DefectId).ToList();
        var symptoms = car.ObservedSymptoms.Select(s => content.Symptoms.TryGet(s, out var sym) ? sym.Name : s).ToList();
        _lotTitle.Text = $"{sim.Describe(car)}  ·  grade {lot.Grade.ToString("0.0", Ui.Culture)} of 5  ·  {Ui.Miles(car.DisplayedMileage)}";
        string inspection = lot.Inspected ? "Inspected." : "Not inspected: there may be problems nobody has announced.";
        string symNote = symptoms.Count == 0 ? string.Empty : $"  Noticed: {string.Join(", ", symptoms)}.";
        _lotFacts.Text = $"Known problems: {(known.Count == 0 ? "none" : string.Join(", ", known))}.{symNote}  {inspection}\n"
                         + $"Dealers usually pay about {Ui.Money(sim.Guide.AuctionWholesale(car))}; customers pay about {Ui.Money(sim.Guide.Retail(car))} (guide price).  "
                         + $"{lot.Rivals.Count} other dealers are interested. Bidding opens at {Ui.Money(lot.OpeningBid)}.";

        bool open = lot.Status == LotStatus.Open;
        _inspectButton.Text = lot.Inspected ? "Inspected" : $"Inspect ({Ui.Money(_session.Content.Balance.Auction.InspectionCost)})";
        _inspectButton.Disabled = !open || lot.Inspected;
        _liveButton.Disabled = !open;
        _absenteeButton.Disabled = !open;
        if (!open)
        {
            _lotFacts.Text += lot.Status == LotStatus.Won
                ? $"\nYou bought it for {Ui.Money(lot.SoldFor)}."
                : lot.SoldFor > 0 ? $"\nSold to {lot.SoldTo ?? "another dealer"} for {Ui.Money(lot.SoldFor)}." : "\nPulled from the sale: no bids.";
        }
    }

    private void RefreshBlock(AuctionRun run)
    {
        var sim = _session.Sim;
        var lot = sim.FindLot(run.LotId);
        var car = lot is not null ? sim.FindAnyCar(lot.CarId) : null;
        string carTitle = car is not null ? sim.Describe(car) : "Car";
        _blockTitle.Text = carTitle + (lot is { Inspected: true } ? "  (inspected)" : string.Empty);
        _price.Text = Ui.Money(run.Price);
        (_leader.Text, _leader.Modulate) = run switch
        {
            { Finished: true, PlayerLeads: true } => ("You bought it!", UiTheme.Positive),
            { Finished: true, HasBid: true } => ($"Sold to {run.LeaderName}", UiTheme.Muted),
            { Finished: true } => ("No sale", UiTheme.Muted),
            { PlayerLeads: true } => ("You have the high bid", UiTheme.Positive),
            { HasBid: true } => ($"{run.LeaderName} has it", UiTheme.Negative),
            _ => ("Asking price: nobody has bid yet", UiTheme.Muted),
        };
        _calls.Text = run.Finished ? "SOLD" : run.Calls switch
        {
            1 => "Going once...",
            2 => "Going twice...",
            _ => run.HasBid ? "Bidding" : "Opening",
        };

        if (_rivalRowsFor != run)
        {
            foreach (var child in _rivals.GetChildren())
            {
                child.QueueFree();
            }

            _rivalRows.Clear();
            foreach (var bidder in run.Bidders)
            {
                var nameLabel = Ui.Label(bidder.Rival.Name);
                nameLabel.CustomMinimumSize = new Vector2(170, 0);
                var moodLabel = Ui.Label();
                _rivals.AddChild(Ui.Row(8, nameLabel, moodLabel));
                _rivalRows.Add((nameLabel, moodLabel));
            }

            _rivalRowsFor = run;
        }

        for (int i = 0; i < run.Bidders.Count; i++)
        {
            var bidder = run.Bidders[i];
            var (word, color) = bidder.Mood switch
            {
                RivalMood.Leading => ("high bid", UiTheme.Accent),
                RivalMood.Eager => ("eager", UiTheme.Positive),
                RivalMood.Thinking => ("thinking...", new Color(0.95f, 0.85f, 0.45f)),
                RivalMood.Hesitating => ("hesitating", new Color(1f, 0.6f, 0.3f)),
                _ => ("out", UiTheme.Muted with { A = 0.6f }),
            };
            var (nameLabel, moodLabel) = _rivalRows[i];
            nameLabel.Modulate = bidder.Mood == RivalMood.Out ? UiTheme.Muted with { A = 0.6f } : Colors.White;
            moodLabel.Text = word;
            moodLabel.Modulate = color;
        }

        _log.Text = string.Join('\n', run.Log.TakeLast(6));

        bool canBid = !run.Finished && !run.PlayerOut && !run.PlayerLeads;
        long next = run.NextBid;
        long jump = next;
        for (int i = 1; i < AuctionBidCommand.JumpSteps; i++)
        {
            jump += AuctionHouse.Step(jump);
        }

        _bidButton.Text = $"Bid {Ui.Money(next)}  (Space)";
        _jumpButton.Text = $"Jump to {Ui.Money(jump)}  (J)";
        _bidButton.Disabled = !canBid;
        _jumpButton.Disabled = !canBid;
        _dropButton.Disabled = run.Finished || run.PlayerOut;
        _dropButton.Visible = !run.Finished;
        _doneButton.Visible = run.Finished;
        _limit.Text = run.Finished || car is null
            ? string.Empty
            : $"Dealers usually pay about {Ui.Money(sim.Guide.AuctionWholesale(car))}  ·  you can spend {Ui.Money(sim.Ledger.FloorplanAvailable)}";
    }

    private void RebuildList(DealershipTycoon.Sim.Simulation sim, AuctionHouse house)
    {
        var content = _session.Content;
        _suppressSelect = true;
        _tree.Clear();
        var root = _tree.CreateItem();
        foreach (var lot in house.Lots)
        {
            var car = sim.FindAnyCar(lot.CarId);
            if (car is null)
            {
                continue;
            }

            var item = _tree.CreateItem(root);
            item.SetText(0, sim.Describe(car));
            item.SetMetadata(0, lot.Id);
            item.SetText(1, lot.Grade.ToString("0.0", Ui.Culture));
            item.SetText(2, car.DisplayedMileage.ToString("N0", Ui.Culture));
            var known = car.KnownDefects.Select(d => content.Defects.TryGet(d.DefectId, out var def) ? def.Name : d.DefectId).ToList();
            item.SetText(3, (known.Count == 0 ? "-" : string.Join(", ", known)) + (lot.Inspected ? "  (inspected)" : string.Empty));
            item.SetText(4, Ui.Money(sim.Guide.AuctionWholesale(car)));
            switch (lot.Status)
            {
                case LotStatus.Won:
                    item.SetText(5, $"Yours: {Ui.Money(lot.SoldFor)}");
                    item.SetCustomColor(5, UiTheme.Positive);
                    break;
                case LotStatus.Lost:
                    item.SetText(5, lot.SoldFor > 0 ? $"Sold {Ui.Money(lot.SoldFor)}" : "No sale");
                    item.SetCustomColor(5, UiTheme.Muted);
                    break;
                default:
                    item.SetText(5, "Up for sale");
                    break;
            }

            if (lot.Id == _selectedLotId)
            {
                item.Select(0);
            }
        }

        _suppressSelect = false;
    }
}
