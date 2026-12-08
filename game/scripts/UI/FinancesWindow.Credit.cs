using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Systems;
using Godot;

namespace DealershipTycoon.Game.UI;

public partial class FinancesWindow
{
    private Label _creditScoreLabel = null!;
    private ProgressBar _creditBar = null!;
    private Label _creditFactors = null!;
    private Label _bankSummary = null!;
    private OptionButton _loanPurpose = null!;
    private SpinBox _loanAmount = null!;
    private OptionButton _loanTerm = null!;
    private Label _loanQuote = null!;
    private Button _takeBankLoan = null!;
    private Tree _bankLoansTree = null!;
    private ColumnChooser _bankLoanColumns = null!;
    private Label _noBankLoans = null!;
    private Label _bankLoanDetail = null!;
    private Button _prepayBankLoan = null!;
    private int _selectedBankLoanId;
    private Action _showCreditPage = () => { };
    private string _shownCreditSig = string.Empty;

    private Control BuildCreditAndBankPage()
    {
        var page = Ui.Column(8);
        page.AddChild(Ui.Label("Credit & bank loans", UiTheme.Accent, 20));
        _creditScoreLabel = Ui.Label("", UiTheme.Positive, 18);
        _creditBar = new ProgressBar
        {
            MinValue = Ledger.MinCreditScore,
            MaxValue = Ledger.MaxCreditScore,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(280, 12),
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
        };
        _creditFactors = Ui.Text("", 650, UiTheme.Muted, 13);
        _bankSummary = Ui.Text("", 650, null, 14);
        page.AddChild(Ui.Callout(Ui.Column(4, _creditScoreLabel, _creditBar, _bankSummary, _creditFactors), UiTheme.Accent));

        page.AddChild(new HSeparator());
        page.AddChild(Ui.Label("Borrow from the bank", UiTheme.Accent, 16));
        page.AddChild(Ui.Text("Use fixed-term bank loans for lot construction, expansion, or working capital. Construction and expansion carry lower APR than working capital, and stronger business credit unlocks larger lines.", 650, UiTheme.Muted, 13));

        _loanPurpose = new OptionButton { FocusMode = FocusModeEnum.None };
        _loanPurpose.AddItem("Construction", (int)BankLoanPurpose.Construction);
        _loanPurpose.AddItem("Expansion", (int)BankLoanPurpose.Expansion);
        _loanPurpose.AddItem("Working capital", (int)BankLoanPurpose.WorkingCapital);
        _loanPurpose.ItemSelected += _ => UpdateLoanQuote(_session.Sim);

        _loanAmount = Ui.MoneyBox(BankLoans.MinLoanAmount, 500_000, 10_000, allowGreater: false);
        _loanAmount.CustomMinimumSize = new Vector2(140, 0);
        _loanAmount.ValueChanged += _ => UpdateLoanQuote(_session.Sim);

        _loanTerm = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (int term in BankLoans.AllowedTerms) _loanTerm.AddItem($"{term} months", term);
        _loanTerm.Select(1); // 12 months default
        _loanTerm.ItemSelected += _ => UpdateLoanQuote(_session.Sim);

        _loanQuote = Ui.Text("", 650, null, 13);
        _takeBankLoan = UiTheme.Primary(Ui.Button("Take bank loan", () =>
        {
            if (_loanAmount.GetLineEdit().HasFocus()) _loanAmount.Apply();
            var purpose = (BankLoanPurpose)_loanPurpose.GetSelectedId();
            int term = _loanTerm.GetSelectedId();
            _session.Issue(new TakeBankLoanCommand(purpose, (long)_loanAmount.Value, term));
            _selectedBankLoanId = 0;
            _shownCreditSig = string.Empty;
        }));
        page.AddChild(Ui.Row(8, Ui.Label("Purpose"), _loanPurpose, Ui.Label("Amount"), _loanAmount, Ui.Label("Term"), _loanTerm));
        page.AddChild(_loanQuote);
        page.AddChild(Ui.Row(8, _takeBankLoan));

        page.AddChild(new HSeparator());
        page.AddChild(Ui.Label("Your bank loans", UiTheme.Accent, 16));
        _noBankLoans = Ui.Text("No bank loans taken.", 650, UiTheme.Muted, 13);
        _bankLoansTree = Ui.DataList("bank-loans", ["Purpose", "Balance", "APR", "Monthly", "Paid", "Status"],
            [135, 95, 72, 95, 72, 110], new Vector2(650, 130),
            () => { _shownCreditSig = ""; RefreshCredit(_session.Sim); }, out _bankLoanColumns);
        _bankLoansTree.ItemSelected += () =>
        {
            if (_bankLoansTree.GetSelected() is { } picked)
            {
                _selectedBankLoanId = picked.GetMetadata(0).AsInt32();
                ShowBankLoanDetail(_session.Sim);
            }
        };
        _bankLoanDetail = Ui.Text("Pick a bank loan to view payments or pay it off early.", 620, null, 13);
        _prepayBankLoan = Ui.Button("Pay off remaining balance", () =>
        {
            var active = _session.Sim.State.BankLoans.FirstOrDefault(l => l.Id == _selectedBankLoanId && l.Status == BankLoanStatus.Active);
            if (active is null) return;
            _session.Issue(new PrepayBankLoanCommand(active.Id, active.RemainingBalance));
            _shownCreditSig = string.Empty;
        });
        _prepayBankLoan.Visible = false;
        page.AddChild(_noBankLoans);
        page.AddChild(_bankLoansTree);
        page.AddChild(Ui.Callout(Ui.Column(6, _bankLoanDetail, Ui.Row(0, _prepayBankLoan)), UiTheme.Accent));
        return page;
    }

    public void ShowCredit() => _showCreditPage();

    private void RefreshCredit(DealershipTycoon.Sim.Simulation sim)
    {
        var ledger = sim.Ledger;
        double prime = BankLoans.EffectivePrimeRate(sim);
        double floorApr = BankLoans.FloorplanApr(ledger.CreditScore, prime);
        long maxMore = BankLoans.MaxBorrowable(sim);
        long activeDebt = sim.State.BankLoans.Where(l => l.Status == BankLoanStatus.Active).Sum(l => l.RemainingBalance);

        string sig = $"{ledger.CreditScore},{ledger.FloorplanLimit},{ledger.FloorplanBalance},{prime:0.0000},{maxMore},{activeDebt},{sim.Today},{sim.State.BankLoans.Count},{sim.State.BankLoans.Sum(l => l.PaymentsMade + l.PaymentsMissed * 10)}";
        if (ReferenceEquals(sim, _lastSim) && sig == _shownCreditSig) return;
        _shownCreditSig = sig;

        string rating = BankLoans.CreditRating(ledger.CreditScore);
        double ratio = Math.Clamp((ledger.CreditScore - Ledger.MinCreditScore) / (double)(Ledger.MaxCreditScore - Ledger.MinCreditScore), 0, 1);
        _creditScoreLabel.Text = $"Business credit score: {ledger.CreditScore} / 850 · {rating}";
        _creditScoreLabel.AddThemeColorOverride("font_color", UiTheme.Rate(ratio));
        _creditBar.Value = ledger.CreditScore;
        _creditBar.Modulate = UiTheme.Rate(ratio);

        _bankSummary.Text =
            $"Floorplan credit line: {Ui.Money(ledger.FloorplanLimit)} ({Ui.Money(ledger.FloorplanAvailable)} available) at {floorApr:P1} APR (market prime {prime:P1})\n"
            + $"Active bank loans: {Ui.Money(activeDebt)} owed · Additional borrowing room: {Ui.Money(maxMore)}";
        _creditFactors.Text =
            "On-time bank loan payments (+2), paying off loans (+15), and profitable weeks (+1) raise your score. "
            + "Negative cash days (-4/day), missed loan payments (-20), defaults (-60), and licence suspensions (-35) hurt it.";

        if (!_loanAmount.GetLineEdit().HasFocus())
        {
            _loanAmount.MaxValue = Math.Max(BankLoans.MinLoanAmount, maxMore);
            if (_loanAmount.Value > _loanAmount.MaxValue) _loanAmount.SetValueNoSignal(_loanAmount.MaxValue);
        }

        UpdateLoanQuote(sim);

        var loans = sim.State.BankLoans;
        _noBankLoans.Visible = loans.Count == 0;
        _bankLoansTree.Visible = loans.Count > 0;
        var orderedLoans = loans.OrderBy(l => l.Status == BankLoanStatus.Active ? 0 : 1).ThenByDescending(l => l.Id).ToList();
        if (orderedLoans.All(l => l.Id != _selectedBankLoanId))
            _selectedBankLoanId = orderedLoans.FirstOrDefault()?.Id ?? 0;
        var anchor = Ui.CaptureListPosition(_bankLoansTree);
        _bankLoansTree.Clear();
        var root = _bankLoansTree.CreateItem();
        foreach (var loan in orderedLoans)
        {
            var item = _bankLoansTree.CreateItem(root);
            item.SetMetadata(0, loan.Id);
            if (loan.Id == _selectedBankLoanId) item.Select(0);
            _bankLoanColumns.Set(item, 0, BankLoans.PurposeLabel(loan.Purpose), tip: $"Loan #{loan.Id} ({BankLoans.PurposeLabel(loan.Purpose)})");
            _bankLoanColumns.Set(item, 1, Ui.Money(loan.RemainingBalance), sortValue: loan.RemainingBalance);
            _bankLoanColumns.Set(item, 2, $"{loan.Apr:P1}", sortValue: loan.Apr);
            _bankLoanColumns.Set(item, 3, Ui.Money(loan.PaymentAmount), sortValue: loan.PaymentAmount);
            _bankLoanColumns.Set(item, 4, $"{loan.PaymentsMade}/{loan.TermPayments}", sortValue: loan.PaymentsMade);
            string status = loan.Status switch
            {
                BankLoanStatus.PaidOff => "Paid off",
                BankLoanStatus.Defaulted => "Defaulted",
                _ => loan.PaymentsMissed > 0 ? $"Missed {loan.PaymentsMissed}" : "Active",
            };
            _bankLoanColumns.Set(item, 5, status);
            if (loan.Status == BankLoanStatus.Defaulted || loan.PaymentsMissed > 0 && loan.Status == BankLoanStatus.Active)
                _bankLoanColumns.Set(item, 5, status, UiTheme.Negative);
            else if (loan.Status == BankLoanStatus.PaidOff)
                for (int col = 0; col < _bankLoansTree.Columns; col++) item.SetCustomColor(col, UiTheme.Muted);
        }

        Ui.RestoreTableSelection(_bankLoansTree);
        ShowBankLoanDetail(sim);
        Ui.RestoreListPosition(_bankLoansTree, anchor);
    }

    private void UpdateLoanQuote(DealershipTycoon.Sim.Simulation sim)
    {
        long max = BankLoans.MaxBorrowable(sim);
        long amount = (long)_loanAmount.Value;
        int term = _loanTerm.GetSelectedId();
        var purpose = (BankLoanPurpose)_loanPurpose.GetSelectedId();
        double apr = BankLoans.BankLoanApr(sim.Ledger.CreditScore, BankLoans.EffectivePrimeRate(sim), purpose);
        long monthly = BankLoans.AmortizedPayment(amount, apr, term);
        long totalInterest = Math.Max(0, monthly * term - amount);

        if (sim.State.Rules.Bankrupt)
        {
            _loanQuote.Text = "Dealership is bankrupt: banks have frozen new credit.";
            _loanQuote.Modulate = UiTheme.Negative;
            _takeBankLoan.Disabled = true;
            return;
        }

        if (max < BankLoans.MinLoanAmount)
        {
            _loanQuote.Text = sim.Ledger.CreditScore < BankLoans.MinCreditToBorrow
                ? $"Business credit ({sim.Ledger.CreditScore}) must reach {BankLoans.MinCreditToBorrow} to qualify for a bank loan."
                : "No additional borrowing room right now.";
            _loanQuote.Modulate = UiTheme.Negative;
            _takeBankLoan.Disabled = true;
            return;
        }

        bool validAmount = amount >= BankLoans.MinLoanAmount && amount <= max;
        _loanQuote.Text = $"Quoted rate: {apr:P1} APR · {Ui.Money(monthly)} / month ({sim.Calendar.DaysPerMonth} days) for {term} months · Est. interest {Ui.Money(totalInterest)}";
        _loanQuote.Modulate = validAmount ? UiTheme.TextPrimary : UiTheme.Negative;
        _takeBankLoan.Disabled = !validAmount;
    }

    private void ShowBankLoanDetail(DealershipTycoon.Sim.Simulation sim)
    {
        var loan = sim.State.BankLoans.FirstOrDefault(l => l.Id == _selectedBankLoanId);
        if (loan is null)
        {
            _bankLoanDetail.Text = "Pick a bank loan to view payment dates or pay it off early.";
            _prepayBankLoan.Visible = false;
            return;
        }

        int dueIn = Math.Max(0, loan.NextDueDay - sim.Today);
        _bankLoanDetail.Text =
            $"Loan #{loan.Id} ({BankLoans.PurposeLabel(loan.Purpose)}) · Original {Ui.Money(loan.Principal)} at {loan.Apr:P1} APR\n"
            + (loan.Status == BankLoanStatus.Active
                ? $"Remaining: {Ui.Money(loan.RemainingBalance)} · Payment {Ui.Money(loan.PaymentAmount)} due in {dueIn} day{(dueIn == 1 ? "" : "s")}"
                : $"Status: {loan.Status} ({loan.PaymentsMade} of {loan.TermPayments} payments made)");
        _prepayBankLoan.Visible = loan.Status == BankLoanStatus.Active;
        _prepayBankLoan.Disabled = !sim.CanAfford(loan.RemainingBalance);
    }
}
