using System;
using System.Linq;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Pool;

public partial class CustomerController
{
    private static void StartPartyWaitingClock(WaitingEntry entry)
    {
        if (entry.ClockStarted || !entry.IsReady || entry.Party.Members.Count != 2) return;
        entry.WaitLimit = entry.Party.Members.Max(m => m.Customer.NormalCustomerData.WaitTime);
        entry.WaitStartedAt = Time.timeAsDouble;
        entry.ClockStarted = true;
    }

    private static readonly ProfilerMarker PartyClockMarker = new ProfilerMarker("CustomerController.TickPartyClocks");

    internal void TickPartyClocks(double scaledNow) => TickPartyClocksCore(scaledNow, false);

    // Only reuse the immediately preceding refresh until the first possible callback.
    private void TickPartyClocksCore(double scaledNow, bool visitsCurrent)
    {
        using var marker = PartyClockMarker.Auto();
        using var waitingLease = ListPool<WaitingEntry>.Get(out var waiting);
        waiting.AddRange(_waitingTeams);
        foreach (var entry in waiting)
            if (entry.ClockStarted && scaledNow - entry.WaitStartedAt >= entry.WaitLimit)
            {
                visitsCurrent = false;
                ExpireWaitingParty(entry);
            }

        // Capture visits after expirations, not before: their callbacks can seat or add parties.
        using var visitLease = ListPool<CustomerVisitParty>.Get(out var visits);
        visits.AddRange(_visitParties);
        foreach (var party in visits)
        {
            if (!visitsCurrent && !party.IsActive) continue;
            var use = party.CurrentUse;
            if (use == null || use.IsSingle) continue;
            visitsCurrent = false;
            _tableManager.TickPartyFoodClocks(use, scaledNow);
        }
    }

    internal bool TryGetPartyWaitingClock(CustomerVisitParty party, out double started, out float limit)
    {
        var entry = FindWaitingEntry(party);
        started = entry == null ? 0 : entry.WaitStartedAt;
        limit = entry == null ? 0 : entry.WaitLimit;
        return entry != null && entry.ClockStarted;
    }

    private void ExpireWaitingParty(WaitingEntry entry)
    {
        var party = entry.Party;
        if (!_waitingTeams.Contains(entry) || party == null || !party.TryBeginWaitingDeparture()) return;
        // Claim the slot before notifications or movement can reenter guide/cancel.
        RemoveWaitingEntry(entry);
        foreach (var member in party.Members)
        {
            var customer = member.Customer;
            customer.StopWaiting(); customer.StopMove();
            customer.SetLayer("Customer", 0);
            try { customer.StartAnger(); }
            catch (Exception error) { LastVisitDiagnostic = error.ToString(); }
            int movementSequence = customer.MovementSequenceId + 1;
            try { customer.Move(GameManager.Instance.OutDoorPos, 0,
                () => ResolveExpiredPartyMemberExit(party, member, customer, movementSequence, false),
                () => ResolveExpiredPartyMemberExit(party, member, customer, movementSequence, true)); }
            catch (Exception error) { LastVisitDiagnostic = error.ToString(); }
        }
        SortCustomerLine(); NotifyWaitingChanged(); _tableManager.UpdateTable();
    }

    private void ResolveExpiredPartyMemberExit(CustomerVisitParty party, CustomerVisitMember member,
        NormalCustomer customer, int movementSequence, bool pathFailed)
    {
        if (party == null || member == null || customer == null
            || customer.MovementSequenceId != movementSequence
            || !party.IsActive || !party.WaitingDeparture || party.HasDeparted(member)
            || member.DepartureResolution != CustomerVisitDepartureResolution.None
            || !member.IsVisitCurrent || !ReferenceEquals(member.Party, party)
            || !ReferenceEquals(customer.VisitMember, member)) return;

        bool reachedExit = false;
        string failureReason = pathFailed ? "AStarPathUnavailable" : "DestinationNotReached";
        if (pathFailed)
        {
            if (!customer.HasPathFailure) return;
        }
        else
        {
            reachedExit = customer.ConfirmReachedMoveTarget();
            if (!reachedExit && !customer.HasPathFailure) return;
        }

        var resolution = reachedExit
            ? CustomerVisitDepartureResolution.ReachedExit
            : CustomerVisitDepartureResolution.TechnicalCleanup;
        if (!party.CompleteDeparture(member, resolution)) return;

        if (!reachedExit)
        {
            try { customer.StopMove(); }
            catch (Exception error) { LastVisitDiagnostic = error.ToString(); }
            LastVisitDiagnostic = "WaitingPartyExitTechnicalCleanup; reason=" + failureReason
                + "; member=" + customer.CustomerData.Id;
        }
        try { customer.StopAnger(); }
        catch (Exception error) { LastVisitDiagnostic = error.ToString(); }
        try {
#if UNITY_EDITOR
            if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
                ObjectPoolManager.ReturnApCustomerAtValidatedBoundary(customer);
            else
#endif
            ObjectPoolManager.Instance.DespawnNormalCustomer(customer);
        }
        catch (Exception error) { LastVisitDiagnostic = error.ToString(); }
        if (party.Members.All(party.HasDeparted)) party.End();
    }
}
