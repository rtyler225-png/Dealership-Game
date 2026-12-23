using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Economy;
using Godot;

namespace DealershipTycoon.Game.UI;

public partial class InventoryWindow
{
    private Control _stockSplit = null!, _dealerPage = null!;
    private Tree _offers = null!;
    private ColumnChooser _offerColumns = null!;
    private Button _confirmOffers = null!;
    private Label _offerTotals = null!;
    private int[] _reviewIds = [];
    private int _originalCount;
    private (DealerQuote Quote, long Interest, long Principal)[] _offerRows = [];
    private long _cashIfHeld;
    private DealerComparison? _selectedOffers;

    private Control BuildDealerBreakdown()
    {
        _offers = Ui.DataList("dealer-breakdown",
            ["Car", "Offer", "Loan payoff", "Cash now", "Gross", "7d interest", "7d principal", "Invested", "VIN"],
            [205, 85, 109, 95, 85, 105, 114, 90, 155], new Vector2(760, 270),
            () => RefreshDealerBreakdown(force: true), out _offerColumns, defaultColumns: 7);
        Ui.TableSelection(_offers).Changed += UpdateOfferTotals;
        _confirmOffers = Ui.Button("Confirm selection…", ConfirmOffers);
        _offerTotals = Ui.Text("", 620, null, 14);
        _dealerPage = Ui.Column(8,
            Ui.Row(6, Ui.Button("Back to cars", () => { HideDealerBreakdown(); Refresh(); }),
                Ui.Label("Pick", UiTheme.Muted),
                Ui.Button("All offers", () => PickOffers(_ => true)),
                Ui.Button("No gross loss", () => PickOffers(q => q.Gross >= 0)),
                Ui.Button("Positive cash", () => PickOffers(q => q.CashNow > 0)),
                Ui.Button("None", () => PickOffers(_ => false))),
            Ui.Text("Cash now subtracts the loan payoff. Gross subtracts your total investment. Selling cancels repairs on marked cars.", 760, UiTheme.Muted),
            _offers, _offerTotals, _confirmOffers);
        _dealerPage.SizeFlagsVertical = SizeFlags.ExpandFill;
        _dealerPage.Visible = false;
        return _dealerPage;
    }

    private void OpenDealerBreakdown()
    {
        if (_shownSale is not { } sale) return;
        _reviewIds = sale.Quotes.Select(q => q.CarId).ToArray();
        _originalCount = _reviewIds.Length + sale.Excluded;
        _stockSplit.Visible = false;
        _dealerPage.Visible = true;
        RefreshDealerBreakdown(force: true);
        PickOffers(_ => true);
        _offers.GrabFocus();
        FitVisibleTableColumns();
    }

    private void HideDealerBreakdown()
    {
        _dealerPage.Visible = false;
        _stockSplit.Visible = true;
        _reviewIds = [];
        _offerRows = [];
        _selectedOffers = null;
    }

    private void PickOffers(Func<DealerQuote, bool> match) =>
        Ui.TableSelection(_offers).Set(_offerRows.Where(r => match(r.Quote)).Select(r => r.Quote.CarId.ToString()));

    private void RefreshDealerBreakdown(bool force = false)
    {
        if (!_dealerPage.Visible) return;
        var sim = _session.Sim;
        var sale = sim.CompareDealerSale(_reviewIds);
        var rows = sale.Quotes.Where(q => !q.ServiceVehicle).Select(q =>
        {
            var bill = sim.State.Rules.Sandbox ? default : sim.NextWeekCarLoan(sim.Cars[q.CarId]);
            return (Quote: q, bill.Interest, Principal: bill.Paydown);
        }).ToArray();
        if (!force && rows.SequenceEqual(_offerRows) && _cashIfHeld == sale.CashIfHeld) return;
        _cashIfHeld = sale.CashIfHeld;
        if (force || !rows.SequenceEqual(_offerRows))
        {
            _offerRows = rows;
            var position = Ui.CaptureListPosition(_offers);
            _offers.Clear();
            var root = _offers.CreateItem();
            foreach (var (quote, interest, principal) in rows)
            {
                var car = sim.Cars[quote.CarId];
                var item = _offers.CreateItem(root);
                item.SetMetadata(0, car.Id.ToString());
                var name = Ui.ShortCarName(sim.Describe(car), car.Year, car.IsFactoryNew);
                _offerColumns.Set(item, 0, (quote.InShop ? "Repair · " : "") + name, tip: $"{name} · {car.Vin}");
                _offerColumns.Set(item, 1, Ui.Money(quote.Offer), sortValue: quote.Offer);
                _offerColumns.Set(item, 2, Ui.Money(quote.Payoff), sortValue: quote.Payoff);
                _offerColumns.Set(item, 3, Ui.SignedMoney(quote.CashNow), quote.CashNow < 0 ? UiTheme.Negative : UiTheme.Positive, sortValue: quote.CashNow);
                _offerColumns.Set(item, 4, Ui.SignedMoney(quote.Gross), quote.Gross < 0 ? UiTheme.Negative : UiTheme.Positive, sortValue: quote.Gross);
                _offerColumns.Set(item, 5, Ui.Money(interest), sortValue: interest);
                _offerColumns.Set(item, 6, Ui.Money(principal), sortValue: principal);
                _offerColumns.Set(item, 7, Ui.Money(quote.Invested), sortValue: quote.Invested);
                _offerColumns.Set(item, 8, car.Vin);
            }
            Ui.RestoreTableSelection(_offers);
            Ui.RestoreListPosition(_offers, position);
        }
        UpdateOfferTotals();
    }

    private void UpdateOfferTotals()
    {
        if (!_dealerPage.Visible) return;
        var picks = Ui.TableSelection(_offers).Picked;
        var rows = _offerRows.Where(r => picks.Contains(r.Quote.CarId.ToString())).ToArray();
        var sale = new DealerComparison(rows.Select(r => r.Quote).ToArray(), _originalCount - _offerRows.Length,
            rows.Sum(r => r.Interest), rows.Sum(r => r.Principal), _cashIfHeld);
        _selectedOffers = sale;
        _confirmOffers.Disabled = rows.Length == 0;
        _summary.Text = $"Dealer sale · {rows.Length} of {_offerRows.Length} offers picked · {sale.Excluded} unavailable or service vehicles";
        _offerTotals.Text = $"Cash now {Ui.SignedMoney(sale.CashNow)} · Gross {Ui.SignedMoney(sale.Gross)} · {rows.Count(r => r.Quote.Gross < 0)} at a loss · {sale.Underwater} below payoff\n"
            + $"Store cash after 7 days of bills · Hold {Ui.Money(sale.CashIfHeld)} · Sell picked {Ui.Money(sale.CashIfSold)}";
    }

    private void ConfirmOffers()
    {
        if (_selectedOffers is not { Quotes.Count: > 0 } sale) return;
        var sim = _session.Sim;
        _session.RequestConfirm(CarActions.SaleConfirmation(sale), () =>
        {
            if (_session.Sim != sim) return;
            _session.Issue(new SellQuotedCarsCommand(sale.Quotes));
            HideDealerBreakdown();
            Refresh();
        });
    }
}
