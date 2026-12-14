#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Muks.BackEnd;
using NUnit.Framework;
using Result = Muks.BackEnd.ResumeTokenCheck.Result;

public sealed class ResumeTokenCheckTests
{
    private sealed class Fixture
    {
        internal double Now;
        internal string Account = "TEST_ONLY_A";
        internal long Generation = 1;
        internal int Expirations;
        internal readonly List<Action<Result>> Reads = new List<Action<Result>>();
        internal readonly List<Action<Result>> Refreshes = new List<Action<Result>>();
        internal readonly ResumeTokenCheck Check;

        internal Fixture()
        {
            Check = new ResumeTokenCheck(() => Now, () => (Account, Generation),
                (refresh, reply) => (refresh ? Refreshes : Reads).Add(reply), () => Expirations++);
        }

        internal Action<Result> StartRefresh()
        {
            Check.Start(false);
            Reads[Reads.Count - 1](ResumeTokenCheck.Classify("401", "BadUnauthorizedException", "bad accessToken", false));
            Check.Poll();
            return Refreshes[Refreshes.Count - 1];
        }
    }

    [Test]
    public void ConsecutiveResumesSkipAdsAndShareReadAndRefresh()
    {
        var f = new Fixture();
        f.Check.Start(true);
        Assert.That(f.Reads, Is.Empty);
        for (int i = 0; i < 10; i++) f.Check.Start(false);
        Assert.That(f.Reads.Count, Is.EqualTo(1));
        var reply = f.StartRefresh();
        f.Reads[0](Result.NeedsRefresh);
        f.Check.Start(false);
        f.Check.Poll();
        Assert.That(f.Reads.Count, Is.EqualTo(1));
        Assert.That(f.Refreshes.Count, Is.EqualTo(1));
        reply(Result.Done);
        reply(Result.RefreshExpired);
        f.Check.Poll();
        Assert.That(f.Expirations, Is.Zero);
        f.Check.Start(false);
        Assert.That(f.Reads.Count, Is.EqualTo(2));
    }

    [Test]
    public void NetworkFailuresNeverExpireOrRetry()
    {
        var f = new Fixture();
        foreach (var status in new[] { null, "408", "429", "500", "502", "503" })
        {
            var failure = ResumeTokenCheck.Classify(status, "BadUnauthorizedException", "bad refreshToken", false);
            f.Check.Start(false);
            f.Reads[f.Reads.Count - 1](failure);
            f.Check.Poll();
            Assert.That(f.Refreshes.Count, Is.EqualTo(0));
            f.StartRefresh()(failure);
            f.Check.Poll();
            Assert.That(f.Refreshes.Count, Is.EqualTo(1));
            Assert.That(f.Expirations, Is.Zero);
            f.Refreshes.Clear();
        }
    }

    [Test]
    public void DocumentedExpiryOnlyTerminatesOnRefreshAndOnlyOnce()
    {
        foreach (var expired in new[]
        {
            ResumeTokenCheck.Classify("401", "BadUnauthorizedException", "bad refreshToken", false),
            ResumeTokenCheck.Classify("410", "GoneResourceException", "Gone expired refreshToken, expired", false)
        })
        {
            var f = new Fixture();
            f.Check.Start(false);
            f.Reads[0](expired);
            f.Check.Poll();
            Assert.That(f.Expirations, Is.Zero);
            var reply = f.StartRefresh();
            reply(expired);
            reply(expired);
            Assert.That(f.Expirations, Is.Zero);
            f.Check.Poll();
            f.Check.Poll();
            Assert.That(f.Expirations, Is.EqualTo(1));
        }
    }

    [Test]
    public void TimeoutDiscardsLateReadAndRefreshWithoutAffectingNewRequest()
    {
        var f = new Fixture();
        f.Check.Start(false);
        f.Now = 10;
        f.Check.Start(false);
        f.Reads[0](Result.NeedsRefresh);
        f.Check.Poll();
        Assert.That(f.Refreshes, Is.Empty);
        Assert.That(f.Reads.Count, Is.EqualTo(2));
        var late = f.StartRefresh();
        f.Now = 20;
        f.Check.Poll();
        var current = f.StartRefresh();
        late(Result.RefreshExpired);
        f.Check.Poll();
        Assert.That(f.Expirations, Is.Zero);
        current(Result.RefreshExpired);
        f.Check.Poll();
        Assert.That(f.Expirations, Is.EqualTo(1));
    }

    [Test]
    public void AccountSwitchReloginAndDestructionInvalidateCallbacks()
    {
        var f = new Fixture();
        f.Check.Start(false);
        f.Account = "TEST_ONLY_B";
        f.Reads[0](Result.NeedsRefresh);
        f.Check.Poll();
        Assert.That(f.Refreshes, Is.Empty);
        var stale = f.StartRefresh();
        f.Generation++;
        stale(Result.RefreshExpired);
        f.Check.Poll();
        var destroyed = f.StartRefresh();
        f.Check.Dispose();
        destroyed(Result.RefreshExpired);
        f.Check.Poll();
        f.Check.Start(false);
        Assert.That(f.Expirations, Is.Zero);
        Assert.That(f.Reads.Count, Is.EqualTo(3));
        Assert.That(f.Refreshes.Count, Is.EqualTo(2));
    }
}
#endif
