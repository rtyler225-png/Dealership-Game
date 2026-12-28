using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Commands;

/// <summary>Interviews a job applicant, uncovering their exact 0-100 skills and any hidden trait.</summary>
public sealed record InterviewCandidateCommand(int CandidateId) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var candidate = sim.State.Candidates.FirstOrDefault(c => c.Id == CandidateId);
        if (candidate is null)
        {
            return CommandResult.Fail("That candidate isn't available anymore.");
        }

        if (candidate.Interviewed)
        {
            return CommandResult.Ok;
        }

        candidate.Interviewed = true;
        sim.Publish(new CandidateInterviewed(sim.Clock.Tick, candidate.Id, candidate.Name));
        return CommandResult.Ok;
    }
}

/// <summary>Hires one of this week's candidates. If the store is open they start right away.</summary>
public sealed record HireCommand(int CandidateId) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var candidate = sim.State.Candidates.FirstOrDefault(c => c.Id == CandidateId);
        if (candidate is null)
        {
            return CommandResult.Fail("That candidate isn't available anymore.");
        }

        sim.State.MutableCandidates.Remove(candidate);
        candidate.Interviewed = true;
        candidate.HiredDay = sim.Today;
        sim.State.MutableStaff.Add(candidate);
        PeopleDirectory.EnsureStaffProfile(sim, candidate, isCandidate: false);
        sim.Publish(new StaffHired(sim.Clock.Tick, candidate.Id, candidate.Name, candidate.Role));
        if (sim.IsStoreOpen)
        {
            StaffSystem.ClockIn(sim, candidate);
        }

        return CommandResult.Ok;
    }
}

/// <summary>Lets a staff member go. Whatever they were doing is dropped and they walk out.</summary>
public sealed record FireCommand(int StaffId) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var staff = sim.FindStaff(StaffId);
        if (staff is null)
        {
            return CommandResult.Fail("They don't work here.");
        }

        if (sim.FindPerson(staff.PersonId) is { Staff: { } mind } person)
        {
            if (mind.Task is StaffTask.TestDrive or StaffTask.Driving)
            {
                return CommandResult.Fail($"{staff.Name} is out driving. Try again in a minute.");
            }

            if (mind.Task == StaffTask.MeetingSeller && sim.FindPerson(mind.CustomerId)?.PrivateSeller is { } seller &&
                sim.FindPrivateOffer(seller.OfferId) is { } offer && offer.SalespersonId == staff.Id)
                offer.SalespersonId = 0;

            // A negotiation in progress ends with them; otherwise it stays open with nobody to sign it.
            if (sim.FindDeal(mind.DealId) is { } deal)
            {
                sim.CloseDeal(deal);
                sim.Publish(new DealFellThrough(sim.Clock.Tick, deal.CarId, $"{staff.Name} was let go mid-deal"));
            }

            // Hand the customer back to the queue.
            if (sim.FindPerson(mind.CustomerId) is { Customer: { } customer } buyer)
            {
                Systems.CustomerSystem.ReleaseFromSalesperson(sim, buyer, customer, retryPurchase: true);
            }

            if (mind.LiftObjectId != 0)
            {
                sim.FreeLift(mind.LiftObjectId);
            }

            if (mind.Role == "porter" && mind.Task == StaffTask.GoingToCar && mind.TargetStallId != 0)
            {
                sim.RequeuePorterMove(mind.CarId, mind.TargetStallId);
            }

            sim.RemovePerson(person);
        }

        sim.RemoveEmployee(staff);
        sim.Publish(new StaffLeft(sim.Clock.Tick, staff.Id, staff.Name, false, "Let go"));
        return CommandResult.Ok;
    }
}
