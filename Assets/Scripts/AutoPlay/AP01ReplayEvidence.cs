#if PANDA_QA_PLAYER && !UNITY_EDITOR && PANDA_QA_REPLAY_DIAGNOSTICS
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PandaRestaurant.Editor.QAMachine.AutoPlay;

// An internal diagnostic boundary, not a launcher or a service-isolation guarantee.
internal static class AP01ReplayEvidence
{
    internal const string FingerprintSchema = "QA_SYNTHETIC_ROWS_JSON_V1_ORDERED";
    internal const string CommerceFingerprintSchema = "QA_SYNTHETIC_COMMERCE_JSON_V1_ORDERED";
    private const int MaxBytes = 4 * 1024 * 1024;
    internal static string Fingerprint(JObject rows)
    {
        ValidateRows(rows);
        // This existing schema binds the four game rows only. Commerce has a
        // separate fingerprint because its provenance contains this run's ID.
        var gameRows = (JObject)rows.DeepClone();
        gameRows.Remove("qaCommerce");
        byte[] bytes = new UTF8Encoding(false, true).GetBytes(gameRows.ToString(Formatting.None));
        if (bytes.Length > MaxBytes) throw new InvalidOperationException("Synthetic profile rows exceed the fingerprint bound.");
        return Hash(bytes);
    }
    internal static string CommerceFingerprint(JObject rows)
    {
        ValidateRows(rows);
        if (!(rows["qaCommerce"] is JObject commerce)) return null;
        byte[] bytes = new UTF8Encoding(false, true).GetBytes(commerce.ToString(Formatting.None));
        if (bytes.Length > MaxBytes) throw new InvalidOperationException("Synthetic commerce exceeds the fingerprint bound.");
        return Hash(bytes);
    }
    private static void ValidateRows(JObject rows)
    {
        if (rows == null || (rows.Count != 4 && (rows.Count != 5 || !(rows["qaCommerce"] is JObject)))
            || !(rows["game"] is JObject) || !(rows["stage1"] is JObject)
            || !(rows["stage2"] is JObject) || !(rows["stage3"] is JObject))
            throw new InvalidOperationException("Synthetic profile rows are incomplete.");
        if (rows["qaCommerce"] is JObject commerce) AP01PlayerSlotStore.ValidateCommerce(commerce);
    }
    private static string Hash(byte[] bytes)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }
    private static bool IsGuid(string value) => Guid.TryParseExact(value, "N", out Guid parsed)
        && parsed != Guid.Empty && parsed.ToString("N") == value;
    private static bool IsHash(string value)
    {
        if (value == null || value.Length != 64) return false;
        foreach (char c in value) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
        return true;
    }
    // The input is a fixed file in this run's own QA directory, not a supplied path.
    internal static string ReadOwnedPlan(string qaRoot, string runId, string sourceRunId, string expectedHash)
    {
        if (!IsGuid(runId) || !IsGuid(sourceRunId) || runId == sourceRunId || !IsHash(expectedHash))
            throw new ArgumentException("Replay run, source or plan hash invalid.");
        string root = Path.GetFullPath(qaRoot), runs = Path.Combine(root, "QARuns"), run = Path.Combine(runs, runId);
        string file = Path.Combine(run, "replay-plan.json");
        foreach (string path in new[] { root, runs, run, file })
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Replay input reparse point rejected.");
        byte[] bytes;
        using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (input.Length < 1 || input.Length > MaxBytes) throw new IOException("Replay plan size rejected.");
            bytes = new byte[checked((int)input.Length)]; int at = 0;
            while (at < bytes.Length) { int n = input.Read(bytes, at, bytes.Length - at); if (n == 0) throw new EndOfStreamException(); at += n; }
            if (input.ReadByte() != -1) throw new IOException("Replay plan changed during read.");
        }
        if (Hash(bytes) != expectedHash) throw new InvalidOperationException("Replay plan hash differs from reserved input.");
        return new UTF8Encoding(false, true).GetString(bytes);
    }
    internal static APReplayPolicy Create(string json, string sourceRunId, string buildId, string buildHash,
        string contentHash, string policyId, int seed, string goalId, string tutorialMode, double durationSeconds, string observedRowsHash)
    {
        JObject root;
        using (var reader = new JsonTextReader(new StringReader(json)) { MaxDepth = 32, DateParseHandling = DateParseHandling.None })
        {
            root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new ArgumentException("Replay plan trailing content.");
        }
        if (!IsHash(observedRowsHash) || (string)root["initialRowsFingerprintSchema"] != FingerprintSchema
            || (string)root["initialRowsSha256"] != observedRowsHash)
            throw new InvalidOperationException("REPLAY_INITIAL_SYNTHETIC_ROWS_MISSING_OR_DIFFERENT");
        if ((string)root["sourceRecordConsistency"] != "MATCHED" || (string)root["sourceExecutionKind"] != "POLICY" || (string)root["sourceProfileKind"] != "fresh-temporary-no-slots"
            || (string)root["goalId"] != goalId || (string)root["tutorialMode"] != tutorialMode
            || (double?)root["requestedSeconds"] != durationSeconds)
            throw new InvalidOperationException("REPLAY_REQUEST_CONDITIONS_MISSING_OR_DIFFERENT");
        return APReplayPolicy.Parse(json, sourceRunId, buildId, buildHash, contentHash, policyId,
            AP01PlayerPolicies.Version, seed, "fresh-temporary-no-slots");
    }
}
#endif
