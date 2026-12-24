#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Muks.BackEnd;
using NUnit.Framework;

public sealed class ServerUtcClockTests
{
    private static readonly DateTime Start = new DateTime(2026, 12, 14, 2, 59, 0, DateTimeKind.Utc);

    private sealed class Fixture
    {
        internal double Now;
        internal readonly ServerUtcClock Clock;
        internal readonly List<DateTime> Recorded = new List<DateTime>();
        internal readonly List<Action<DateTime>> Success = new List<Action<DateTime>>();
        internal readonly List<Action<BackendState>> Failure = new List<Action<BackendState>>();

        internal Fixture()
        {
            Clock = new ServerUtcClock(() => Now, (ok, fail, current) =>
            {
                Assert.That(current(), Is.True);
                Success.Add(ok);
                Failure.Add(fail);
            }, Recorded.Add);
        }

        internal DateTime Read()
        {
            Assert.That(Clock.TryRead(out var utc), Is.True);
            return utc;
        }
    }

    [Test]
    public void ElapsedAndNoonBoundary()
    {
        var f = new Fixture();
        Assert.That(f.Clock.TryRead(out _), Is.False);
        f.Success[0](Start);
        Assert.That(f.Read(), Is.EqualTo(Start));
        var state = new AttendanceMemory("2026-12-13 12:00:00", 2, 0, 0, 0, 0, 0);
        f.Now = 59.9;
        Assert.That(f.Read(), Is.EqualTo(Start.AddSeconds(59.9)));
        var before = ServerUtcClock.KoreaTime(f.Read());
        Assert.That(before.Kind, Is.EqualTo(DateTimeKind.Unspecified));
        Assert.That(AttendanceProgress.Today(state, before, out var due), Is.EqualTo(2));
        Assert.That(due, Is.False);
        Assert.That(f.Success.Count, Is.EqualTo(1));
        f.Now = 60;
        Assert.That(AttendanceProgress.Today(state, ServerUtcClock.KoreaTime(f.Read()), out due), Is.EqualTo(3));
        Assert.That(due, Is.True);
        Assert.That(f.Success.Count, Is.EqualTo(2));
    }

    [Test]
    public void ColdFailureAndWarmFailureThrottle()
    {
        var f = new Fixture();
        Assert.That(f.Clock.TryRead(out _), Is.False);
        f.Failure[0](BackendState.Failure);
        f.Now = 9.99;
        for (int i = 0; i < 100; i++) Assert.That(f.Clock.TryRead(out _), Is.False);
        Assert.That(f.Success.Count, Is.EqualTo(1));
        Assert.That(f.Recorded, Is.Empty);
        f.Now = 10;
        Assert.That(f.Clock.TryRead(out _), Is.False);
        f.Success[1](Start);
        f.Now = 70;
        f.Read();
        f.Failure[2](BackendState.Failure);
        f.Now = 79;
        for (int i = 0; i < 100; i++) Assert.That(f.Read(), Is.EqualTo(Start.AddSeconds(69)));
        Assert.That(f.Success.Count, Is.EqualTo(3));
        Assert.That(f.Recorded.Count, Is.EqualTo(1));
    }

    [Test]
    public void ExplicitQueriesJoinLiveRequestNotCache()
    {
        var f = new Fixture();
        int completions = 0;
        bool popupCurrent = true;
        f.Clock.Query(_ => completions++, null, () => popupCurrent);
        for (int i = 0; i < 20; i++)
        {
            f.Clock.Query(_ => completions++, null, null);
            Assert.That(f.Clock.TryRead(out _), Is.False);
        }
        popupCurrent = false;
        Assert.That(f.Success.Count, Is.EqualTo(1));
        f.Success[0](Start);
        f.Success[0](Start.AddDays(2));
        Assert.That(completions, Is.EqualTo(20));
        f.Clock.Query(_ => completions++, null, null);
        Assert.That(completions, Is.EqualTo(20));
        Assert.That(f.Success.Count, Is.EqualTo(2));
        f.Success[1](Start.AddSeconds(3));
        Assert.That(f.Read(), Is.EqualTo(Start.AddSeconds(3)));
        Assert.That(completions, Is.EqualTo(21));
        Assert.That(f.Recorded.Count, Is.EqualTo(2));
    }

    [Test]
    public void ResumeTimeoutAndLateReply()
    {
        var f = new Fixture();
        int failures = 0;
        f.Clock.Query(_ => Assert.Fail(), _ => failures++, null);
        f.Now = 10;
        f.Success[0](Start.AddDays(1));
        f.Clock.Poll();
        Assert.That(failures, Is.EqualTo(1));
        Assert.That(f.Clock.TryRead(out _), Is.False);
        f.Now = 100;
        Assert.That(f.Clock.TryRead(out _), Is.False);
        f.Success[1](Start);
        f.Success[0](Start.AddDays(1));
        Assert.That(f.Read(), Is.EqualTo(Start));
        Assert.That(f.Recorded.Count, Is.EqualTo(1));
        f.Now = 3700;
        for (int i = 0; i < 10; i++) Assert.That(f.Read(), Is.EqualTo(Start.AddHours(1)));
        Assert.That(f.Success.Count, Is.EqualTo(3));
        f.Clock.Cancel();
        f.Success[2](Start.AddDays(1));
        Assert.That(f.Recorded.Count, Is.EqualTo(1));
    }

    [Test]
    public void RegressingTimerAndSampleNeverReopenPreviousDay()
    {
        var f = new Fixture();
        f.Clock.Query(null, null, null);
        f.Success[0](Start);
        f.Now = 61;
        var afterNoon = f.Read();
        f.Now = 58;
        Assert.That(f.Read(), Is.EqualTo(afterNoon));
        f.Success[1](Start);
        Assert.That(f.Read(), Is.EqualTo(afterNoon));
        f.Now = 62;
        Assert.That(f.Read(), Is.EqualTo(afterNoon.AddSeconds(1)));
    }
}
#endif
