#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

// Compare uses detached identities only; no source/data/manifest is edited.
public sealed class AP01QaGameInputTests
{
    const string Runtime = "Assets/Scripts/Restaurant/GameLoop.cs";
    const string Prices = "Assets/Resources/FurnitureData/CSVData/TableData.csv";
    const string NewRuntime = "Assets/Scripts/Restaurant/NewSupportedFeature.cs";
    static string Digest(char ch) => new string(ch, 64);

    static JObject Manifest(params string[] pairs)
    {
        var rows = pairs.Select(pair => pair.Split('|')).OrderBy(x => x[0], StringComparer.Ordinal)
            .Select(pair => new JObject { ["path"] = pair[0], ["sha256"] = pair[1] }).ToArray();
        string fingerprint = AP01QaGameInputs.Hash(Encoding.UTF8.GetBytes(String.Join("\n", rows.Select(row => (string)row["path"] + "|" + (string)row["sha256"])) + "\n"));
        return new JObject { ["schemaVersion"] = 1, ["scope"] = AP01QaGameInputs.Scope, ["fingerprint"] = fingerprint, ["files"] = new JArray(rows) };
    }
    static JObject Basis() => Manifest(Runtime + "|" + Digest('a'), Prices + "|" + Digest('b'));

    [Test]
    public void SameRuntimeAndDataIdentity_IsCurrent()
    {
        var before = Basis(); var after = (JObject)before.DeepClone();
        Assert.That((string)AP01QaGameInputs.Compare(before, after)["state"], Is.EqualTo("CURRENT"));
        Assert.That(JToken.DeepEquals(before, Basis()), Is.True, "Comparison must not mutate the saved input identity.");
    }

    [Test]
    public void AddedModifiedAndDeletedRuntimeInputs_AreDistinctStaleReasons()
    {
        var before = Basis();
        var added = AP01QaGameInputs.Compare(before, Manifest(Runtime + "|" + Digest('a'), Prices + "|" + Digest('b'), NewRuntime + "|" + Digest('c')));
        Assert.That((string)added["state"], Is.EqualTo("STALE"));
        Assert.That(((JArray)added["added"]).Values<string>(), Is.EquivalentTo(new[] { NewRuntime }));
        var changed = AP01QaGameInputs.Compare(before, Manifest(Runtime + "|" + Digest('a'), Prices + "|" + Digest('d')));
        Assert.That((string)changed["state"], Is.EqualTo("STALE"));
        Assert.That(((JArray)changed["changed"]).Values<string>(), Is.EquivalentTo(new[] { Prices }));
        var deleted = AP01QaGameInputs.Compare(before, Manifest(Runtime + "|" + Digest('a')));
        Assert.That((string)deleted["state"], Is.EqualTo("STALE"));
        Assert.That(((JArray)deleted["deleted"]).Values<string>(), Is.EquivalentTo(new[] { Prices }));
        Assert.That((string)before["files"][1]["sha256"], Is.EqualTo(Digest('a')), "Past identity remains unchanged.");
    }

    [Test]
    public void OldBuildWithoutGameInputs_RemainsUnknown()
    {
        Assert.That((string)AP01QaGameInputs.Compare(null, Basis())["state"], Is.EqualTo("UNKNOWN"));
        Assert.That((string)AP01QaGameInputs.Compare(new JObject { ["schemaVersion"] = 0 }, Basis())["state"], Is.EqualTo("UNKNOWN"));
    }

    [TestCase("schemaVersion", false)]
    [TestCase("scope", false)]
    [TestCase("files", false)]
    [TestCase("fingerprint", false)]
    [TestCase("schemaVersion", true)]
    [TestCase("scope", true)]
    [TestCase("files", true)]
    [TestCase("fingerprint", true)]
    public void HidingRequiredIdentityField_DoesNotBecomeCurrent(string field, bool hideCurrent)
    {
        var before = Basis(); var after = Basis();
        (hideCurrent ? after : before).Remove(field);
        Assert.That((string)AP01QaGameInputs.Compare(before, after)["state"], Is.EqualTo("UNKNOWN"), field);
    }

    [TestCase("empty")]
    [TestCase("duplicate")]
    [TestCase("hash")]
    [TestCase("fingerprint")]
    public void MalformedManifest_DoesNotBecomeCurrent(string defect)
    {
        var before = Basis();
        if (defect == "empty") before = Manifest();
        if (defect == "duplicate") ((JArray)before["files"]).Add(before["files"][0].DeepClone());
        if (defect == "hash") before["files"][0]["sha256"] = "not-a-sha256";
        if (defect == "fingerprint") before["fingerprint"] = Digest('c');
        Assert.That((string)AP01QaGameInputs.Compare(before, (JObject)before.DeepClone())["state"], Is.EqualTo("UNKNOWN"), defect);
    }

    [Test]
    public void ActualCapture_ExcludesAnalyzerReportsLogsAndEditorSources()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        var captured = AP01QaGameInputs.Capture(root);
        var paths = ((JArray)captured["files"]).Select(row => (string)row["path"]).ToArray();
        Assert.That(paths, Does.Contain("Assets/Resources/FurnitureData/CSVData/TableData.csv"));
        Assert.That(paths, Does.Contain("Assets/Scripts/UI/FurnitureUI/UIFurniture.cs"));
        foreach (string input in new[] { "Assets/Animation/Touch/Touch_Idle.anim", "Assets/Animation/Touch/TouchAnimator.controller",
            "Assets/TextMesh Pro/Shaders/TMPro.cginc", "Assets/TextMesh Pro/Shaders/SDFFunctions.hlsl" })
        {
            Assert.That(paths, Does.Contain(input), "Animation and shader helper inputs affect the Player.");
            Assert.That(paths, Does.Contain(input + ".meta"), "Their Unity identity is part of the build input.");
        }
        foreach (string excluded in new[] { "Tools/QA/analysis/", "Logs/", "QARuns/", "QAExports/", "QABuilds/", "Assets/Editor/", "Assets/QAGenerated/" })
            Assert.That(paths.Any(path => path.StartsWith(excluded, StringComparison.Ordinal)), Is.False, excluded);
        foreach (string generated in new[] { "Assets/Resources/PerformanceTestRunInfo.json", "Assets/Resources/PerformanceTestRunSettings.json" })
        {
            Assert.That(paths, Does.Not.Contain(generated), "PerformanceTesting creates then removes this build-only input.");
            Assert.That(paths, Does.Not.Contain(generated + ".meta"), "Generated PerformanceTesting metadata is not persistent game input.");
        }
        Assert.That((string)AP01QaGameInputs.Compare(captured, (JObject)captured.DeepClone())["state"], Is.EqualTo("CURRENT"));
    }
}
#endif
