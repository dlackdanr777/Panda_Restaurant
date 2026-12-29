#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// QA-only persistence of a caller-supplied, already-consistent synthetic snapshot.
// This is not an OS isolation boundary and does not authenticate the JSON or prove
// that the caller captured all game saves. No path or account is supplied by UI.
internal sealed class AP01PlayerSlotStore
{
    private const int MaxBytes = 1024 * 1024;
    private readonly AP01QaPlayerContract contract;
    private readonly string root, contentHash, mutexName, qaProjectRoot, verificationScope;
    private readonly int ownerThread;
    private static readonly string[] Rows = { "game", "stage1", "stage2", "stage3" };
    // Fields emitted by the current QA GameData and Stage checkpoint writers.
    // This is a minimum completeness check, not a claim that all future game
    // state or in-progress scene objects are represented in the snapshot.
    private static readonly string[] GameFields = { "Money", "Dia", "UnlockStage",
        "IsFirstTutorialClear", "GiveRecipeList" };
    private static readonly string[] StageFields = { "UnlockFloor", "Score", "Tip", "Satisfaction", "FeverGauge",
        "WaitingCustomerIdList", "WaitingPartyQueue", "GiveStaffList", "EquipStaffDataDic", "GiveStaffSkinList",
        "GiveFurnitureList", "EquipFurnitureList", "GiveKitchenUtensilList", "EquipKitchenUtensilList",
        "DropCoinAreaDataList", "DropGarbageAreaDataList", "SaveTableDataList", "SaveKitchenDataList" };

    private AP01PlayerSlotStore(AP01QaPlayerContract contract, string qaRoot, string scope = null)
    {
        this.contract = contract;
        qaProjectRoot = qaRoot;
        verificationScope = scope;
        contentHash = contract.Config.ContentSha256.ToLowerInvariant();
        root = scope == null ? Path.Combine(qaRoot, "QASlots") : Path.Combine(qaRoot, "QASlots", "verification", scope);
        ownerThread = Thread.CurrentThread.ManagedThreadId;
        mutexName = @"Local\PandaQaSlots-" + Hash(Encoding.UTF8.GetBytes(root.ToUpperInvariant()));
    }

    internal static AP01PlayerSlotStore OpenForCurrentBuild(AP01QaPlayerContract contract, string buildId, string verificationScope = null)
    {
        if (contract == null || !Guid.TryParseExact(buildId, "N", out var id)
            || id == Guid.Empty || id.ToString("N") != buildId)
            throw new InvalidOperationException("Invalid QA slot context.");
        if (verificationScope != null && (!Guid.TryParseExact(verificationScope, "N", out var scopeId) ||
            scopeId == Guid.Empty || scopeId.ToString("N") != verificationScope))
            throw new InvalidOperationException("Invalid QA verification slot scope.");
#if !PANDA_QA_REPLAY_DIAGNOSTICS
        if (verificationScope != null) throw new InvalidOperationException("Verification slots require the diagnostic build scope.");
#endif
        string executable;
        using (var process = System.Diagnostics.Process.GetCurrentProcess())
            executable = Path.GetFullPath(process.MainModule.FileName);
        if (!String.Equals(Path.GetFileName(executable), "PandaRestaurant-Autoplay-QA.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Invalid QA executable.");
        var buildDir = Path.GetDirectoryName(executable);
        var dir = new DirectoryInfo(buildDir);
        string projectRoot = AP01QaProjectPaths.ResolveForPlayer(UnityEngine.Application.dataPath, executable);
        if (!String.Equals(dir.Name, buildId, StringComparison.Ordinal)
            || dir.Parent == null || !String.Equals(dir.Parent.Name, "QABuilds", StringComparison.Ordinal)
            || dir.Parent.Parent == null || !String.Equals(dir.Parent.Parent.FullName, projectRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Invalid QA build location.");
        var store = new AP01PlayerSlotStore(contract, projectRoot, verificationScope);
        store.CheckOwner();
        CheckPath(dir.FullName, false);
        string manifest = Path.Combine(buildDir, "qa-build-evidence.json");
        if (Hash(store.ReadChecked(manifest)) != store.contentHash)
            throw new InvalidOperationException("QA build content identity mismatch.");
        store.EnsureRoot();
        return store;
    }

#if AP01_SLOT_TESTS
    // Compiled only into the offline test executable, never a QA Player build.
    internal static AP01PlayerSlotStore OpenForTest(AP01QaPlayerContract contract, string testRoot)
    {
        var store = new AP01PlayerSlotStore(contract, Path.GetFullPath(testRoot));
        store.CheckOwner();
        store.EnsureRoot();
        return store;
    }
#endif

    internal string Save(int slot, JObject payload)
    {
        CheckOwner();
        var clean = ValidatePayload(payload, true);
        var payloadText = clean.ToString(Formatting.None);
        var sourceRunId = contract.Config.RunId;
        if (!ValidRunId(sourceRunId)) throw new InvalidOperationException("Invalid QA snapshot source.");
        var savedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        var envelope = new JObject {
            ["schema"] = 2, ["contentSha256"] = contentHash,
            ["sourceRunId"] = sourceRunId, ["savedUtc"] = savedUtc,
            ["snapshotSha256"] = SnapshotHash(contentHash, sourceRunId, savedUtc, payloadText),
            ["payload"] = clean
        };
        var bytes = Encoding.UTF8.GetBytes(envelope.ToString(Formatting.None));
        if (bytes.Length > MaxBytes) throw new InvalidOperationException("QA slot exceeds size limit.");
        string result = null;
        WithLock(() => {
            EnsureRoot();
            var path = SlotPath(slot);
            // Preserve an occupied slot and publish a separately named proposal.
            // The destination argument itself is never overwrite consent.
            bool occupied = File.Exists(path);
            if (Directory.Exists(path)) throw new InvalidOperationException("QA slot path is not a file.");
            string target = path;
            if (occupied) {
                // Validate the old bytes for preservation, not for restoration
                // by this Player. Only the explicit review can replace them.
                ReadEnvelope(path, requireCurrentContent: false);
                string pending = Path.Combine(root, "pending");
                if (!Directory.Exists(pending)) Directory.CreateDirectory(pending);
                CheckPath(pending, false);
                target = Path.Combine(pending, "slot-" + slot + "-" + sourceRunId + ".json");
            }
            string temp = Path.Combine(root, ".qa-slot-" + Guid.NewGuid().ToString("N") + ".tmp");
            bool created = false;
            try {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                    created = true;
                    CheckHandle(file);
                    file.Write(bytes, 0, bytes.Length);
                    file.Flush(true);
                }
                CheckOwner();
                CheckPath(root, false);
                // No overwrite: another proposal or a concurrently-created
                // slot is preserved rather than silently replaced.
                File.Move(temp, target);
                created = false;
                result = occupied ? "AWAITING_USER_CONFIRMATION" : "PUBLISHED";
            } finally {
                if (created && File.Exists(temp)) {
                    try { CheckPath(root, false); CheckSingleLink(temp); File.Delete(temp); }
                    catch { /* preserve an unverified path instead of deleting */ }
                }
            }
        });
        return result;
    }

    internal JObject Load(int slot)
    {
        CheckOwner();
        JObject result = null;
        WithLock(() => { EnsureRoot(); result = ReadEnvelope(SlotPath(slot)); });
        return result;
    }

    private JObject ReadEnvelope(string path, bool requireCurrentContent = true)
    {
        byte[] bytes = ReadChecked(path);
        JObject env = ParseObject(Encoding.UTF8.GetString(bytes));
        var sourceRunId = (string)env["sourceRunId"];
        var savedUtc = (string)env["savedUtc"];
        var storedContent = (string)env["contentSha256"];
        if (env.Count != 6 || (int?)env["schema"] != 2
            || env["contentSha256"]?.Type != JTokenType.String || !ValidContentHash(storedContent)
            || (requireCurrentContent && storedContent != contentHash) || !ValidRunId(sourceRunId)
            || !ValidUtc(savedUtc) || !(env["payload"] is JObject body))
            throw new InvalidOperationException("Invalid QA slot schema or content identity.");
        var clean = ValidatePayload(body, false);
        if ((string)env["snapshotSha256"] != SnapshotHash(storedContent, sourceRunId, savedUtc, clean.ToString(Formatting.None)))
            throw new InvalidOperationException("QA slot payload integrity mismatch.");
        return clean;
    }

    private static bool ValidContentHash(string value)
    {
        if (value == null || value.Length != 64) return false;
        foreach (char c in value)
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
        return true;
    }
    private static bool ValidRunId(string value)
    {
        return Guid.TryParseExact(value, "N", out var id) && id != Guid.Empty
            && String.Equals(id.ToString("N"), value, StringComparison.Ordinal);
    }
    private static bool ValidUtc(string value)
    {
        return value != null && value.EndsWith("Z", StringComparison.Ordinal)
            && DateTime.TryParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time)
            && time.Kind == DateTimeKind.Utc
            && String.Equals(time.ToString("O", CultureInfo.InvariantCulture), value, StringComparison.Ordinal);
    }
    private static string SnapshotHash(string content, string runId, string utc, string payload)
        => Hash(Encoding.UTF8.GetBytes(content + "\n" + runId + "\n" + utc + "\n" + payload));

    private JObject ValidatePayload(JObject input, bool saving)
    {
        if (input == null || (input.Count != Rows.Length &&
            (input.Count != Rows.Length + 1 || !(input["qaCommerce"] is JObject))))
            throw new InvalidOperationException("Invalid QA snapshot.");
        var copy = ParseObject(input.ToString(Formatting.None));
        foreach (var row in Rows)
            if (!(copy[row] is JObject)) throw new InvalidOperationException("Invalid QA snapshot rows.");
        if (copy["qaCommerce"] is JObject commerce) ValidateCommerce(commerce);
        RequireFields((JObject)copy["game"], GameFields);
        RequireType((JObject)copy["game"], JTokenType.Integer, "Money", "Dia", "UnlockStage");
        RequireType((JObject)copy["game"], JTokenType.Boolean, "IsFirstTutorialClear");
        RequireType((JObject)copy["game"], JTokenType.Array, "GiveRecipeList");
        foreach (var row in new[] { "stage1", "stage2", "stage3" }) {
            RequireFields((JObject)copy[row], StageFields);
            var stage = (JObject)copy[row];
            RequireType(stage, JTokenType.Integer, "UnlockFloor", "Score", "Tip");
            RequireNumber(stage, "Satisfaction", "FeverGauge");
            RequireType(stage, JTokenType.String, "WaitingPartyQueue");
            RequireType(stage, JTokenType.Object, "EquipStaffDataDic");
            RequireType(stage, JTokenType.Array, "WaitingCustomerIdList", "GiveStaffList", "GiveStaffSkinList",
                "GiveFurnitureList", "EquipFurnitureList", "GiveKitchenUtensilList", "EquipKitchenUtensilList",
                "DropCoinAreaDataList", "DropGarbageAreaDataList", "SaveTableDataList", "SaveKitchenDataList");
        }
        ValidateTokens(copy, saving);
        if (Encoding.UTF8.GetByteCount(copy.ToString(Formatting.None)) > MaxBytes / 2)
            throw new InvalidOperationException("QA snapshot exceeds size limit.");
        return copy;
    }

    internal static void ValidateCommerce(JObject commerce)
    {
        if ((commerce.Count != 5 && (commerce.Count != 6 || commerce["historicalSpendUnknown"]?.Type != JTokenType.Boolean)) ||
            (commerce["historicalSpendUnknown"] != null && commerce["historicalSpendUnknown"].Type != JTokenType.Boolean) || commerce["schemaVersion"]?.Type != JTokenType.Integer ||
            commerce["schemaVersion"].Value<long>() != 1 || commerce["cumulativeSpentKrw"]?.Type != JTokenType.Integer ||
            commerce["cumulativeSpentKrw"].Value<long>() < 0 || !(commerce["processedPurchaseIds"] is JObject ids) || ids.Count > 4096 ||
            commerce["sourceRunId"]?.Type != JTokenType.String || commerce["priceCatalogVersion"]?.Type != JTokenType.String)
            throw new InvalidOperationException("Invalid saved QA commerce contract.");
        string source = (string)commerce["sourceRunId"], version = (string)commerce["priceCatalogVersion"];
        if (!Guid.TryParseExact(source, "N", out var id) || id == Guid.Empty || id.ToString("N") != source ||
            !BoundedCommerceText(version, 128)) throw new InvalidOperationException("Invalid QA commerce source or catalog version.");
        foreach (var item in ids.Properties())
            if (!BoundedCommerceText(item.Name, 200) || item.Value.Type != JTokenType.String ||
                !BoundedCommerceText((string)item.Value, 100)) throw new InvalidOperationException("Invalid saved QA purchase identity.");
    }

    private static bool BoundedCommerceText(string value, int maximum)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximum) return false;
        foreach (char c in value) if (char.IsControl(c)) return false;
        return true;
    }

    private static void RequireFields(JObject row, string[] fields)
    {
        foreach (var name in fields)
            if (!row.TryGetValue(name, StringComparison.Ordinal, out var value)
                || value.Type == JTokenType.Null || value.Type == JTokenType.Undefined)
                throw new InvalidOperationException("QA snapshot is missing a required game or stage field: " + name);
    }

    private static void RequireType(JObject row, JTokenType expected, params string[] fields)
    {
        foreach (var name in fields)
            if (row[name].Type != expected)
                throw new InvalidOperationException("QA snapshot has an invalid field type: " + name);
    }

    private static void RequireNumber(JObject row, params string[] fields)
    {
        foreach (var name in fields)
            if (row[name].Type != JTokenType.Integer && row[name].Type != JTokenType.Float)
                throw new InvalidOperationException("QA snapshot has an invalid numeric field: " + name);
    }

    private void ValidateTokens(JToken token, bool saving)
    {
        if (token is JObject obj) {
            foreach (var property in obj.Properties()) {
                string n = property.Name.Replace("_", "").Replace("-", "").ToLowerInvariant();
                if (n == "userid") {
                    var s = property.Value.Type == JTokenType.Null ? "" : (string)property.Value;
                    if (!String.IsNullOrEmpty(s) && (!saving || s != "qa-" + contract.Profile.ProfileId))
                        throw new InvalidOperationException("QA snapshot identity rejected.");
                    property.Value = "";
                } else if (n == "password" || n == "credential" || n == "credentials" || n == "email"
                    || n == "accesstoken" || n == "refreshtoken" || n == "authtoken"
                    || n == "deviceid" || n == "backenduserid" || n == "gamerid"
                    || n == "indate" || n == "ownerindate")
                    throw new InvalidOperationException("QA snapshot identity field rejected.");
                else ValidateTokens(property.Value, saving);
            }
        } else if (token is JArray arr) {
            foreach (var item in arr) ValidateTokens(item, saving);
        }
    }

    private static JObject ParseObject(string text)
    {
        using (var reader = new JsonTextReader(new StringReader(text))) {
            reader.DateParseHandling = DateParseHandling.None;
            reader.MaxDepth = 64;
            var value = JToken.ReadFrom(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read() || !(value is JObject obj))
                throw new InvalidOperationException("Invalid QA slot JSON.");
            return obj;
        }
    }

    private void CheckOwner()
    {
        if (Thread.CurrentThread.ManagedThreadId != ownerThread
            || !contract.IsCurrentOwner(contract.Owner, contract.Config.RunId, contract.Profile)
            || contract.BuildPreconditionsDecision() != AP01QaPlayerContract.Decision.Allowed)
            throw new InvalidOperationException("QA slot owner is unavailable.");
    }

    private void EnsureRoot()
    {
        if (verificationScope != null)
        {
            string parent = qaProjectRoot;
            foreach (string name in new[] { "QASlots", "verification", verificationScope })
            {
                CheckPath(parent, false);
                string child = Path.Combine(parent, name);
                if (!Directory.Exists(child)) Directory.CreateDirectory(child);
                CheckPath(child, false);
                parent = child;
            }
            return;
        }
        CheckPath(Path.GetDirectoryName(root), false);
        if (!Directory.Exists(root)) Directory.CreateDirectory(root);
        CheckPath(root, false);
    }
    private string SlotPath(int slot)
    {
        if (slot < 1 || slot > 3) throw new ArgumentOutOfRangeException(nameof(slot));
        return Path.Combine(root, "slot-" + slot + ".json");
    }
    private void WithLock(Action action)
    {
        using (var mutex = new Mutex(false, mutexName)) {
            bool held = false;
            try {
                try { held = mutex.WaitOne(0); } catch (AbandonedMutexException) { held = true; }
                if (!held) throw new InvalidOperationException("QA slot store is busy.");
                CheckOwner();
                action();
            } finally { if (held) mutex.ReleaseMutex(); }
        }
    }
    private byte[] ReadChecked(string path)
    {
        CheckPath(Path.GetDirectoryName(path), false);
        CheckPath(path, false);
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) {
            CheckHandle(file);
            if (file.Length <= 0 || file.Length > MaxBytes) throw new InvalidOperationException("Invalid QA file size.");
            var bytes = new byte[(int)file.Length];
            int read = 0, n;
            while (read < bytes.Length && (n = file.Read(bytes, read, bytes.Length - read)) > 0) read += n;
            if (read != bytes.Length || file.ReadByte() != -1) throw new InvalidOperationException("QA file changed during read.");
            return bytes;
        }
    }
    private static void CheckPath(string path, bool allowMissing)
    {
        string full = Path.GetFullPath(path);
        string current = Path.GetPathRoot(full);
        foreach (string part in full.Substring(current.Length).Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries)) {
            current = Path.Combine(current, part);
            if (!Directory.Exists(current) && !File.Exists(current)) {
                if (allowMissing) return;
                throw new InvalidOperationException("QA path is unavailable.");
            }
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("QA reparse path rejected.");
        }
    }
    private static void CheckSingleLink(string path)
    {
        CheckPath(path, false);
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) CheckHandle(file);
    }
    private static void CheckHandle(FileStream file)
    {
        if (Environment.OSVersion.Platform != PlatformID.Win32NT
            || !GetFileInformationByHandle(file.SafeFileHandle, out var info) || info.NumberOfLinks != 1
            || (info.FileAttributes & (uint)FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("QA file link check failed.");
    }
    private static string Hash(byte[] bytes)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation {
        internal uint FileAttributes, CreationTimeLow, CreationTimeHigh, LastAccessTimeLow, LastAccessTimeHigh;
        internal uint LastWriteTimeLow, LastWriteTimeHigh, VolumeSerialNumber, FileSizeHigh, FileSizeLow;
        internal uint NumberOfLinks, FileIndexHigh, FileIndexLow;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation info);
}
#endif
