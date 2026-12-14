using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Economy;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>Trading history: what a selected car sale or payment was, and the loan behind it.</summary>
public sealed partial class DeskWindow
{
    private Label _transactionDetail = null!;
    private Button _openLoan = null!;
    private PanelContainer _transactionCard = null!;
    private CarDisposal[] _dayDisposals = [];
    private LedgerEntry[] _dayPayments = [];
    private string _transactionKey = string.Empty;
    private int _transactionLoan;
    private bool _rebuildingTransactions;

    private Control BuildTransactionCard()
    {
        _transactionDetail = Ui.Text("Pick a sale or payment to see the details.", 450, UiTheme.Muted, 14);
        _openLoan = Ui.Button("Open loan", () =>
        {
            int id = _transactionLoan;
            if (id != 0) Follow("finances", () => _session.ShowLoan(id));
        }, "Show this loan in Money, Store loans");
        _openLoan.Visible = false;
        _transactionCard = Ui.Callout(Ui.Column(6, _transactionDetail, _openLoan), UiTheme.Accent);
        _transactions.ItemSelected += () =>
        {
            if (_rebuildingTransactions || _transactions.GetSelected() is not { } row) return;
            _transactionKey = row.GetMetadata(1).AsString();
            ShowTransactionDetail(row.GetMetadata(0).AsString());
        };
        return _transactionCard;
    }

    /// <summary>After the list is rebuilt: select the same row as before, if it is still there, and refresh the card.</summary>
    private void RestoreTransactionSelection()
    {
        for (var row = _transactions.GetRoot()?.GetFirstChild(); row is not null; row = row.GetNext())
        {
            if (_transactionKey.Length == 0 || row.GetMetadata(1).AsString() != _transactionKey) continue;
            _rebuildingTransactions = true;
            row.Select(0);
            _rebuildingTransactions = false;
            ShowTransactionDetail(row.GetMetadata(0).AsString());
            return;
        }

        _transactionKey = string.Empty;
        // --select-transaction (headless checks): pick the first row so its details show.
        if (OS.GetCmdlineUserArgs().Contains("--select-transaction") && FirstTransactionRow() is { } first)
        {
            _transactionKey = first.GetMetadata(1).AsString();
            RestoreTransactionSelection();
            return;
        }

        ShowTransactionDetail(string.Empty);
    }

    private TreeItem? FirstTransactionRow()
    {
        TreeItem? any = null;
        for (var row = _transactions.GetRoot()?.GetFirstChild(); row is not null; row = row.GetNext())
        {
            any ??= row;
            if (row.GetMetadata(0).AsString().StartsWith("car:", StringComparison.Ordinal)) return row;
        }

        return any;
    }

    private void ShowTransactionDetail(string which)
    {
        var sim = _session.Sim;
        StoreLoan? loan = null;
        string text;
        if (which.StartsWith("car:", StringComparison.Ordinal) && int.TryParse(which.AsSpan(4), out int car) && car < _dayDisposals.Length)
        {
            var d = _dayDisposals[car];
            loan = LoanDetails.ForDisposal(sim, d);
            text = DescribeDisposal(sim, d, loan);
        }
        else if (which.StartsWith("payment:", StringComparison.Ordinal) && int.TryParse(which.AsSpan(8), out int pay) && pay < _dayPayments.Length)
        {
            var e = _dayPayments[pay];
            loan = LoanDetails.ForMemo(sim, e.Memo);
            text = $"{e.Memo}\n{(e.Amount >= 0 ? "Cash in" : "Cash out")} {Ui.Money(Math.Abs(e.Amount))} · {CategoryLabel(e.Category)}\n"
                + $"{LoanDetails.DayText(sim, e.DayIndex)}";
            if (loan is not null) text += "\n\nThe loan this belongs to:\n" + LoanDetails.Describe(sim, loan);
        }
        else
        {
            text = "Pick a sale or payment to see the details.";
        }

        _transactionDetail.Text = text;
        if (OS.GetCmdlineUserArgs().Contains("--select-transaction") && which.Length > 0) GD.Print("Preview transaction:\n" + text);
        _transactionDetail.Modulate = which.Length == 0 ? UiTheme.Muted : Colors.White;
        _transactionLoan = loan?.Id ?? 0;
        _openLoan.Visible = loan is not null;
    }

    private static string CategoryLabel(LedgerCategory category) => System.Text.RegularExpressions.Regex.Replace(category.ToString(), "(?<=[a-z])(?=[A-Z])", " ");

    private static string DescribeDisposal(Simulation sim, CarDisposal d, StoreLoan? loan)
    {
        string kind = d.Kind switch
        {
            DisposalKind.Retail => d.OnStoreLoan ? "Sold to a customer on a store loan" : "Sold to a customer",
            DisposalKind.WriteOff when d.IsNoteSale => "Sold the store loan note",
            DisposalKind.WriteOff => d.Price > 0 ? "Repossessed" : "Written off, the car couldn't be found",
            DisposalKind.Wholesale => "Sold to a dealer",
            DisposalKind.Auction => "Sold at auction",
            DisposalKind.Stolen => "Stolen",
            _ => "Returned",
        };
        var lines = new List<string> { d.Description, $"{kind} · {LoanDetails.DayText(sim, d.DayIndex)}" };
        switch (d.Kind)
        {
            case DisposalKind.Stolen:
                lines.Add($"Car cost {Ui.Money(d.Invested)} · on the lot {d.DaysInStock} days");
                break;
            case DisposalKind.WriteOff when d.IsNoteSale:
                lines.Add($"Balance {Ui.Money(d.Invested)} · cash received {Ui.Money(d.Price)} · discount {Ui.Money(-d.Profit)}");
                break;
            case DisposalKind.WriteOff:
                lines.Add($"Still owed {Ui.Money(d.Invested)}" + (d.Price > 0 ? $" · car taken back, worth {Ui.Money(d.Price)}" : ""));
                lines.Add($"Out {Ui.SignedMoney(d.Profit)} on this loan");
                break;
            default:
                lines.Add(d.OnStoreLoan
                    ? $"Contract {Ui.Money(d.Price)} (down payment plus payments) · car cost {Ui.Money(d.Invested)} · gross if all is paid {Ui.SignedMoney(d.Profit)}"
                    : $"Receipt {Ui.Money(d.Price)} · car cost {Ui.Money(d.Invested)} · gross {Ui.SignedMoney(d.Profit)}");
                lines.Add($"On the lot {d.DaysInStock} days");
                break;
        }

        if (loan is not null) lines.Add("\n" + LoanDetails.Describe(sim, loan));
        return string.Join("\n", lines);
    }
}
