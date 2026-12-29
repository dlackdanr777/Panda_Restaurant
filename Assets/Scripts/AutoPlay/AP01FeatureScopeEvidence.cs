#if UNITY_EDITOR || PANDA_QA_PLAYER
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;

// Small manually maintained inventories, not automatic discovery of the game.
// The two original JSON definitions are captured with this run's input evidence.
internal static class AP01FeatureScopeEvidence
{
    internal const string InventoryResource = "QAFeatureScope/game-feature-inventory";
    internal const string SupportResource = "QAFeatureScope/qa-support-definitions";

    internal static JObject Capture(string outputDirectory, string buildId)
    {
        return new JObject { ["schemaVersion"] = 1, ["inventory"] = Read(InventoryResource, "GAME_FEATURE_INVENTORY"),
            ["support"] = Read(SupportResource, "QA_SUPPORT_DEFINITIONS"),
            ["buildSourceValidation"] = ReadBuildValidation(outputDirectory, buildId),
            ["sourceVerification"] = "BOUND_BUILD_INPUT_SOURCE_REFERENCE_CHECK",
            ["scope"] = "This run's packaged definitions only. Source references are checked by the build-input collector; runtime does not open project source or discover every game feature. Missing historical definitions remain missing." };
    }
    private static JObject ReadBuildValidation(string outputDirectory, string buildId)
    {
        try
        {
            if (string.IsNullOrEmpty(buildId) || !System.Text.RegularExpressions.Regex.IsMatch(buildId, "^[a-f0-9]{32}$")) throw new InvalidOperationException("Build ID invalid.");
            var run = new DirectoryInfo(Path.GetFullPath(outputDirectory));
            if (run.Parent == null || run.Parent.Name != "QARuns" || run.Parent.Parent == null) throw new InvalidOperationException("Owned run path invalid.");
            string directory = Path.Combine(run.Parent.Parent.FullName, "QABuilds", buildId);
            foreach (string path in new[] { Path.Combine(run.Parent.Parent.FullName, "QABuilds"), directory })
                if (!Directory.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new InvalidOperationException("Build path invalid.");
            string proofPath = Path.Combine(directory, "qa-build-evidence.json"), inputsPath = Path.Combine(directory, "game-inputs.json");
            foreach (string path in new[] { proofPath, inputsPath })
                if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 || new FileInfo(path).Length > 4 * 1024 * 1024) throw new InvalidOperationException("Build receipt unavailable or unbounded.");
            var settings = new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error };
            var proof = JObject.Parse(File.ReadAllText(proofPath), settings); byte[] bytes = File.ReadAllBytes(inputsPath);
            string digest; using (var sha = SHA256.Create()) digest = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            if ((string)proof["buildId"] != buildId || (string)proof["gameInputsSha256"] != digest) throw new InvalidOperationException("Build input binding mismatch.");
            var inputs = JObject.Parse(Encoding.UTF8.GetString(bytes), settings);
            if ((string)inputs["buildId"] != buildId || !(inputs["featureScopeValidation"] is JObject validation)) throw new InvalidOperationException("Source-reference receipt not collected.");
            return new JObject { ["status"] = "CAPTURED", ["buildId"] = buildId, ["gameInputsSha256"] = digest, ["validation"] = validation.DeepClone() };
        }
        catch (Exception error) { return new JObject { ["status"] = "SOURCE_UNCONFIRMED", ["reason"] = error.GetType().Name + ": " + error.Message }; }
    }
    private static JObject Read(string resource, string kind)
    {
        var asset = Resources.Load<TextAsset>(resource);
        if (!asset) return new JObject { ["status"] = "MISSING", ["resource"] = resource };
        string raw = asset.text;
        var result = Validate(raw, kind);
        result["resource"] = resource;
        using (var hash = SHA256.Create()) result["sha256"] = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(raw))).Replace("-", "").ToLowerInvariant();
        // Preserve even invalid bounded input; never replace it with the current definition during reanalysis.
        if (Encoding.UTF8.GetByteCount(raw) <= 256 * 1024) result["rawJson"] = raw;
        return result;
    }
    internal static JObject Validate(string raw, string kind)
    {
        var result = new JObject { ["status"] = "INVALID", ["issues"] = new JArray() };
        var issues = (JArray)result["issues"];
        if (raw == null) { result["status"] = "MISSING"; return result; }
        if (Encoding.UTF8.GetByteCount(raw) > 256 * 1024) { issues.Add("SIZE_LIMIT"); return result; }
        JObject definition;
        try { definition = JObject.Parse(raw, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error }); }
        catch (Exception error) { result["status"] = "PARSE_FAILED"; issues.Add(error.GetType().Name); return result; }
        result["definition"] = definition;
        if (definition["schemaVersion"]?.Type != JTokenType.Integer || definition["schemaVersion"].ToString() != "1" || Text(definition["kind"]) != kind || string.IsNullOrWhiteSpace(Text(definition["listVersion"])) || string.IsNullOrWhiteSpace(Text(definition["scope"]))) issues.Add("HEADER_INVALID");
        if (!(definition["features"] is JArray features) || features.Count == 0 || features.Count > 128) { issues.Add("FEATURES_MISSING_OR_LIMIT"); return result; }
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in features)
        {
            if (!(row is JObject)) { issues.Add("ROW_INVALID"); continue; }
            string id = Text(row["id"]);
            if (string.IsNullOrEmpty(id) || !System.Text.RegularExpressions.Regex.IsMatch(id, "^[a-z][a-z0-9-]{0,63}$")) issues.Add("ID_INVALID");
            else if (!ids.Add(id)) issues.Add("DUPLICATE_ID:" + id);
            if (string.IsNullOrWhiteSpace(Text(row["name"])) || row["active"]?.Type != JTokenType.Boolean) issues.Add("ROW_INVALID:" + id);
            if (!(row["sourceRefs"] is JArray refs) || refs.Count == 0 || refs.Count > 8) { issues.Add("SOURCE_UNCONFIRMED:" + id); continue; }
            foreach (var source in refs)
            {
                if (!(source is JObject)) { issues.Add("SOURCE_UNCONFIRMED:" + id); continue; }
                string path = Text(source["path"]), symbol = Text(source["symbol"]);
                if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/Scripts/", StringComparison.Ordinal) || path.Contains("\\") || path.Split('/').Any(part => part == "." || part == "..") || !path.EndsWith(".cs", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(symbol)) issues.Add("SOURCE_UNCONFIRMED:" + id);
            }
            if (kind == "QA_SUPPORT_DEFINITIONS" && !new[] { "SUPPORTED_LIMITED", "UNSUPPORTED" }.Contains(Text(row["support"]))) issues.Add("SUPPORT_INVALID:" + id);
        }
        result["status"] = issues.Count == 0 ? "VALID" : issues.Any(x => ((string)x).StartsWith("DUPLICATE_ID:", StringComparison.Ordinal)) ? "DUPLICATE_ID" : issues.Any(x => ((string)x).StartsWith("SOURCE_UNCONFIRMED:", StringComparison.Ordinal)) ? "SOURCE_UNCONFIRMED" : "INVALID";
        return result;
    }
    private static string Text(JToken value) => value?.Type == JTokenType.String ? (string)value : null;
}
#endif
