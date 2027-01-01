#if UNITY_EDITOR
using System;
using System.Reflection;
using Muks.BackEnd;
using NUnit.Framework;

public sealed class PandaSettingsIdentity15Tests
{
    private const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;

    [TestCase(4, "A", "id-a", "id-a", true)]
    [TestCase(5, "A", "id-a", "id-a", false)]
    [TestCase(4, "B", "id-a", "id-a", false)]
    [TestCase(4, "", "id-a", "id-a", false)]
    [TestCase(4, "A", "id-a", "id-b", false)]
    [TestCase(4, "A", null, null, false)]
    [TestCase(4, "A", " ", " ", false)]
    [TestCase(4, "A", "a\nb", "a\nb", false)]
    [TestCase(4, "A", "<b>A", "<b>A", false)]
    public void OnlyTheSameAuthenticatedSnapshotCanSupplyId(int generation, string owner,
        string fetched, string cached, bool allowed)
    {
        var method = typeof(BackendManager).GetMethod("SelectSettingsId", StaticPrivate);
        Assert.NotNull(method);
        var result = method.Invoke(null, new object[] { 4L, (long)generation, "A", owner, fetched, cached });
        Assert.AreEqual(allowed ? fetched : null, result);
    }

    [TestCase("id-a", "id-a", "id-a", true)]
    [TestCase(null, "QA", null, false)]
    [TestCase(null, "nickname", null, false)]
    [TestCase("id-a", "id-a", null, false)]
    [TestCase("id-a", "id-a", "id-b", false)]
    [TestCase("id-a", "nickname", "id-a", false)]
    public void CopyRejectsFallbacksAndStaleLabels(string bound, string shown, string current, bool expected)
    {
        var method = typeof(UISettingUserId).GetMethod("CanCopy", StaticPrivate);
        Assert.NotNull(method);
        Assert.AreEqual(expected, method.Invoke(null, new object[] { bound, shown, current }));
    }
}

public sealed class PandaSettingsIdentity15RaceTests
{
    private const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;
    private static MethodInfo Method => typeof(BackendManager).GetMethod("ConsumeSettingsIdToken", StaticPrivate);

    [Test]
    public void CurrentRequestConsumesCompletionOnce()
    {
        var token = new object();
        var arguments = new object[] { token, token };
        Assert.IsTrue((bool)Method.Invoke(null, arguments));
        Assert.IsNull(arguments[0]);
        var duplicate = new object[] { null, token };
        Assert.IsFalse((bool)Method.Invoke(null, duplicate));
    }

    [Test]
    public void OlderRequestCannotConsumeNewerToken()
    {
        var oldToken = new object();
        var newToken = new object();
        var arguments = new object[] { newToken, oldToken };
        Assert.IsFalse((bool)Method.Invoke(null, arguments));
        Assert.AreSame(newToken, arguments[0]);
    }

    [Test]
    public void MissingTokenCannotConsume()
    {
        var arguments = new object[] { null, new object() };
        Assert.IsFalse((bool)Method.Invoke(null, arguments));
        Assert.IsNull(arguments[0]);
    }

    [Test]
    public void CompletionRequiresCurrentApplyPolicyAndSession()
    {
        var method = typeof(BackendManager).GetMethod("CompleteSettingsIdResponse", StaticPrivate);
        Assert.NotNull(method);
        foreach (var row in new[]
        {
            new { Policy = (Func<bool>)null, Session = true, Expected = true },
            new { Policy = (Func<bool>)(() => true), Session = true, Expected = true },
            new { Policy = (Func<bool>)(() => false), Session = true, Expected = false },
            new { Policy = (Func<bool>)null, Session = false, Expected = false }
        })
        {
            var token = new object();
            var arguments = new object[] { token, token, row.Policy, row.Session };
            Assert.AreEqual(row.Expected, method.Invoke(null, arguments), row.ToString());
            Assert.IsNull(arguments[0]);
        }
    }
}
#endif
