#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class PandaChallengeDisplay14Tests
{
    private const BindingFlags StaticPrivate = BindingFlags.NonPublic | BindingFlags.Static;

    [Test]
    public void Type01ReaderUsesFurnitureWithoutCallingLiveAccount()
    {
        var field = typeof(ChallengeManager).GetField("OwnsFurniture", StaticPrivate);
        Assert.NotNull(field);
        var actual = (Func<EStage, string, bool>)field.GetValue(null);
        Func<EStage, string, bool> expected = UserInfo.IsGiveFurniture;
        Assert.AreEqual(expected.Method, actual.Method);
    }

    [TestCase(0, 0)]
    [TestCase(1, 1)]
    [TestCase(2, 2)]
    [TestCase(4, 0)]
    public void Type01CountsOnlyMatchingIds(int mask, int expected)
    {
        var method = typeof(ChallengeManager).GetMethod("CountRequiredFurniture", StaticPrivate);
        Assert.NotNull(method);
        EStage stage = (EStage)0;
        Func<EStage, string, bool> owns = (s, id) => s == stage &&
            ((mask >= 1 && mask <= 2 && id == "TABLE01_01") ||
             (mask == 2 && id == "TABLE02_01") || (mask == 4 && id == "BURNER01_01"));
        var ids = new[] { "TABLE01_01", "TABLE02_01" };
        Assert.AreEqual(expected, method.Invoke(null, new object[] { ids, stage, owns }));
    }

    [TestCase(0, 1000, "0 / 1,000")]
    [TestCase(9999, 10000, "9,999 / 10,000")]
    [TestCase(99999, 100000, "99,999 / 100,000")]
    [TestCase(100000, 100000, "100,000 / 100,000")]
    [TestCase(100001, 100000, "100,001 / 100,000")]
    public void ProgressMatchesDisplayedGoal(int current, int goal, string expected)
    {
        var method = typeof(ChallengeManager).GetMethod("FormatPeriodicProgress", StaticPrivate);
        Assert.NotNull(method);
        Assert.AreEqual(expected, method.Invoke(null, new object[] { (long)current, (long)goal }));
    }

    [TestCase("REWARD_DAILY", "DailyReward02", "TYPE32", "10,000", "10000")]
    [TestCase("REWARD_WEEKLY", "WeeklyReward02", "TYPE38", "100,000", "100000")]
    public void DescriptionMatchesParsedGoal(string name, string id, string type, string label, string goal)
    {
        var path = Path.Combine(Application.dataPath, "Resources", "Challenge", name + ".csv");
        foreach (var line in File.ReadLines(path))
        {
            var fields = Utility.SplitCsvLine(line);
            if (fields.Length == 0 || fields[0] != id) continue;
            Assert.GreaterOrEqual(fields.Length, 8);
            Assert.AreEqual(type, fields[1]);
            Assert.AreEqual("\uB204\uC801 \uCF54\uC778 " + label + "\uAC1C \uD68D\uB4DD", fields[3]);
            Assert.AreEqual(goal, fields[5]);
            return;
        }
        Assert.Fail("Missing challenge " + id);
    }
}
#endif
