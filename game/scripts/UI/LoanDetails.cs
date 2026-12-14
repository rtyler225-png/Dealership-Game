using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Game.UI;

/// <summary>Words about one store loan, shared by the Money window and the Desk. Never says whether a buyer has quit for good.</summary>
internal static class LoanDetails
{
    public static StoreLoan? ForDisposal(Simulation sim, CarDisposal disposal)
    {
        if (disposal.LoanId != 0) return sim.Loans.FirstOrDefault(l => l.Id == disposal.LoanId);
        // Older saves didn't note which loan a sale belonged to.
        if (!disposal.OnStoreLoan && disposal.Kind != DisposalKind.WriteOff) return null;
        return sim.Loans.FirstOrDefault(l => l.CarDescription == disposal.Description
            && (disposal.Kind == DisposalKind.WriteOff || l.SoldDay == disposal.DayIndex));
    }

    /// <summary>The loan behind a cash entry such as a loan payment or a repossession fee.</summary>
    public static StoreLoan? ForMemo(Simulation sim, string memo)
    {
        const string payment = "Loan payment from ", fee = "Repossession: ", sale = "Sold store loan note: ";
        foreach (var loan in sim.Loans.OrderByDescending(l => l.Id))
        {
            if (memo == $"{payment}{loan.BuyerName}: {loan.CarDescription}" || memo == $"{fee}{loan.CarDescription}"
                || memo == $"{sale}{loan.BuyerName} ({loan.CarDescription})") return loan;
        }

        return null;
    }

    public static string DayText(Simulation sim, int day)
    {
        var date = sim.Calendar.DateOf(day);
        return $"{date.ShortMonthName} {date.DayOfMonth}, {date.Year}";
    }

    public static string StatusText(StoreLoan loan) => loan.Status switch
    {
        LoanStatus.PaidOff => "Paid off",
        LoanStatus.Sold => "Sold note",
        LoanStatus.Repossessed => "Repossessed",
        LoanStatus.Lost => "Written off",
        LoanStatus.Towing => "Being towed",
        _ => loan.PaymentsMissed > 0 ? $"Missed {loan.PaymentsMissed}" : "Paying",
    };

    public static string Describe(Simulation sim, StoreLoan loan)
    {
        long contract = loan.DownPayment + loan.Financed;
        long each = loan.Financed / Math.Max(1, loan.PaymentsDue);
        string districtTag = sim.City.FindCitizenByProfile(loan.BuyerPersonId) is { } citizen
            && sim.City.FindDistrict(citizen.DistrictId) is { } dist
            ? $" · {dist.Name}" : string.Empty;
        var lines = new List<string>
        {
            $"{loan.BuyerName}{districtTag} · {loan.Credit} credit ({loan.BuyerCreditScore})",
            loan.CarDescription,
            $"Sold {DayText(sim, loan.SoldDay)}. Contract total {Ui.Money(contract)}: {Ui.Money(loan.DownPayment)} down, then {loan.PaymentsDue} payments of about {Ui.Money(each)}",
            $"Paid so far: {loan.PaymentsMade} of {loan.PaymentsDue} payments, {Ui.Money(loan.Collected)} collected",
        };
        if (loan.SalePrice is long price && loan.Apr is double apr)
        {
            long principal = price - loan.DownPayment;
            lines.Insert(3, $"Sale price {Ui.Money(price)} · Borrowed {Ui.Money(principal)} at {apr:P1} APR · Interest {Ui.Money(loan.Financed - principal)}");
        }
        switch (loan.Status)
        {
            case LoanStatus.Open:
                int days = loan.NextDueDay - sim.Today;
                lines.Add($"Still owed: {Ui.Money(loan.Owed)}");
                lines.Add(days <= 0 ? $"Next payment of {Ui.Money(loan.NextPayment)} is due today"
                    : $"Next payment of {Ui.Money(loan.NextPayment)} is due in {days} day{(days == 1 ? "" : "s")}");
                if (loan.PaymentsMissed > 0)
                {
                    int left = StoreLoans.MissesBeforeRepossession - loan.PaymentsMissed;
                    lines.Add($"Missed {loan.PaymentsMissed} payment{(loan.PaymentsMissed == 1 ? "" : "s")}. "
                        + (left <= 1 ? "Miss the next one and the car is repossessed." : $"{left} more missed and the car is repossessed."));
                }
                else
                {
                    lines.Add($"Miss {StoreLoans.MissesBeforeRepossession} payments and the car is repossessed.");
                }
                long buyout = StoreLoans.BuyoutValue(loan);
                if (buyout > 0)
                {
                    lines.Add($"Outside finance buyout offer: {Ui.Money(buyout)} cash right now.");
                }

                break;
            case LoanStatus.Sold:
                lines.Add($"Note sold to an outside lender. Total collected: {Ui.Money(loan.DownPayment + loan.Collected)} vs car cost {Ui.Money(loan.Invested)}.");
                break;
            case LoanStatus.Towing:
                int arrives = loan.PickupDay - sim.Today;
                lines.Add($"Still owed: {Ui.Money(loan.Owed)}");
                lines.Add($"Repossession ordered after {loan.PaymentsMissed} missed payments. The tow company reaches the car "
                    + (arrives <= 0 ? "today." : $"in {arrives} day{(arrives == 1 ? "" : "s")}."));
                break;
            case LoanStatus.PaidOff:
                lines.Add($"Paid in full. The store took in {Ui.Money(loan.DownPayment + loan.Collected)} and the car cost {Ui.Money(loan.Invested)}.");
                break;
            case LoanStatus.Repossessed:
                lines.Add($"Repossessed after {loan.PaymentsMissed} missed payments. {Ui.Money(loan.Collected + loan.DownPayment)} was paid in all; the car cost {Ui.Money(loan.Invested)}.");
                lines.Add("The car came back into stock.");
                break;
            default:
                lines.Add($"The car couldn't be found. {Ui.Money(loan.DownPayment + loan.Collected)} was paid in all; the car cost {Ui.Money(loan.Invested)}.");
                break;
        }

        return string.Join("\n", lines);
    }
}
