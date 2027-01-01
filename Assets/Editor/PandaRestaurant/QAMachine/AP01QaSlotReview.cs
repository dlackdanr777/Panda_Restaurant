#if UNITY_EDITOR || AP01_SLOT_TESTS
using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
#endif

// This UI changes QA slot data only after a user's explicit, per-proposal
// confirmation. It never touches run reservations and remains closed while
// any owned run/recovery marker is present.
#if UNITY_EDITOR
internal sealed class AP01QaSlotReview : EditorWindow
{
    private int slot = 1, buildIndex;
    private string message = "";
    [MenuItem("Tools/QA Simulator/Review QA Slot Proposals (No Play)")]
    internal static void Open() { GetWindow<AP01QaSlotReview>("QA 저장 제안 확인"); }
    private void OnGUI()
    {
        EditorGUILayout.HelpBox("QA 전용 저장 상태의 형식과 선택한 빌드의 기록 식별자를 확인합니다. 일치는 실제 복원 성공을 보장하지 않습니다. 기존 슬롯은 확인 없이 덮어쓰지 않습니다.", MessageType.Info);
        if (!AP01QaPlayerLaunchController.IsQaProject()) { EditorGUILayout.HelpBox("독립 QA 프로젝트에서만 사용할 수 있습니다.", MessageType.Warning); return; }
        slot = EditorGUILayout.IntSlider("슬롯", slot, 1, 3);
        string project = Directory.GetParent(Application.dataPath).FullName;
        string root = Path.Combine(project, "QASlots");
        try
        {
            var builds = AP01QaPlayerLaunchController.AvailableBuildIds();
            string manifest = null;
            if (builds.Length != 0)
            {
                buildIndex = Mathf.Clamp(buildIndex, 0, builds.Length - 1);
                buildIndex = EditorGUILayout.Popup("비교할 QA 빌드", buildIndex, builds);
                manifest = Path.Combine(project, "QABuilds", builds[buildIndex], "qa-build-evidence.json");
            }
            else EditorGUILayout.HelpBox("비교할 QA 빌드가 없습니다.", MessageType.Info);
            for (int i = 1; i <= 3; i++)
            {
                try
                {
                    var state = AP01QaSlotProposal.InspectSlot(root, i, manifest);
                    string detail = state.Empty ? "비어 있음" : "저장됨 · " + state.SavedUtc + " · 실행 " + state.RunId +
                        " · " + (state.BuildMatch == null ? "빌드 비교 미확인" : state.BuildMatch.Value ? "빌드 기록 일치" : "다른 빌드 저장·호환 미확인, 보존 중");
                    EditorGUILayout.LabelField("슬롯 " + i, detail, EditorStyles.wordWrappedLabel);
                }
                catch (Exception ex) { EditorGUILayout.HelpBox("슬롯 " + i + " 확인 불가: " + ex.Message, MessageType.Warning); }
            }
            EditorGUILayout.HelpBox("저장·복원 결과는 해당 회차의 보고서에서 확인하세요. 이 창에서는 슬롯 형식·빌드 기록·교체 대기 항목을 확인합니다.", MessageType.Warning);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("기존 슬롯 저장 제안", EditorStyles.boldLabel);
            string pending = Path.Combine(root, "pending");
            if (!Directory.Exists(pending)) { EditorGUILayout.LabelField("대기 중인 저장 제안이 없습니다."); if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Info); return; }
            AP01QaSlotProposal.CheckPath(pending);
            foreach (string file in Directory.GetFiles(pending, "slot-" + slot + "-*.json"))
            {
                try
                {
                    var proposal = AP01QaSlotProposal.Inspect(root, slot, Path.GetFileName(file));
                    EditorGUILayout.LabelField("실행", proposal.RunId);
                    EditorGUILayout.LabelField("기존", proposal.OldSavedUtc + " · " + proposal.OldHash.Substring(0, 12));
                    EditorGUILayout.LabelField("새 결과", proposal.NewSavedUtc + " · " + proposal.NewHash.Substring(0, 12));
                    EditorGUILayout.LabelField("기존 빌드 기록", proposal.OldManifestHash, EditorStyles.wordWrappedLabel);
                    EditorGUILayout.LabelField("새 결과 빌드 기록", proposal.NewManifestHash, EditorStyles.wordWrappedLabel);
                    if (proposal.OldManifestHash != proposal.NewManifestHash)
                        EditorGUILayout.HelpBox("서로 다른 QA 빌드 기록입니다. 기존 내용을 이력에 보존하고 새 결과로 교체하는 작업이며, 기존 데이터의 새 빌드 복원을 허용하는 것은 아닙니다.", MessageType.Warning);
                    if (GUILayout.Button("이 새 결과를 확인하고 슬롯 " + slot + "에 적용"))
                    {
                        bool agreed = EditorUtility.DisplayDialog("기존 QA 슬롯 교체 확인",
                            "슬롯 " + slot + "의 기존 내용을 새 결과로 교체합니다. 기존 내용은 QA 슬롯 보존 폴더에 남습니다.\n\n새 결과 실행: " + proposal.RunId + "\n기존 빌드 기록: " + proposal.OldManifestHash + "\n새 결과 빌드 기록: " + proposal.NewManifestHash +
                            (proposal.OldManifestHash != proposal.NewManifestHash ? "\n서로 다른 빌드 기록입니다. 교체는 기존 데이터의 새 빌드 복원 승인이 아닙니다." : "") +
                            "\n기존 해시: " + proposal.OldHash + "\n새 해시: " + proposal.NewHash,
                            "기존 내용을 보존하고 교체", "취소");
                        if (agreed)
                        {
                            string runs = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "QARuns");
                            AP01QaSlotProposal.ApplyWithRunFence(root, runs, proposal);
                            message = "교체 완료. 기존 내용은 QASlots/history에 보존됐습니다.";
                        }
                    }
                }
                catch (Exception ex) { EditorGUILayout.HelpBox("확인 불가: " + ex.Message, MessageType.Warning); }
            }
        }
        catch (Exception ex) { EditorGUILayout.HelpBox("슬롯 확인 불가: " + ex.Message, MessageType.Warning); }
        if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Info);
    }
}
#endif

internal static class AP01QaSlotProposal
{
    internal sealed class Proposal { internal int Slot; internal string Name, RunId, OldHash, NewHash, OldSavedUtc, NewSavedUtc, OldManifestHash, NewManifestHash; }
    internal sealed class SlotStatus { internal bool Empty; internal bool? BuildMatch; internal string RunId, SavedUtc; }
    private static readonly string[] RowNames = { "game", "stage1", "stage2", "stage3" };
    // Read-only status. A matching manifest fingerprint indicates the same
    // declared content only; it does not validate a build or a game restore.
    internal static SlotStatus InspectSlot(string root, int slot, string manifest)
    {
        if (slot < 1 || slot > 3) throw new ArgumentOutOfRangeException(nameof(slot));
        string path = Path.Combine(root, "slot-" + slot + ".json");
        CheckPath(Path.GetDirectoryName(Path.GetFullPath(root)));
        FileAttributes rootAttributes;
        try { rootAttributes = File.GetAttributes(root); }
        catch (FileNotFoundException) { return new SlotStatus { Empty = true }; }
        catch (DirectoryNotFoundException) { return new SlotStatus { Empty = true }; }
        if ((rootAttributes & FileAttributes.Directory) == 0) throw new IOException("슬롯 저장소가 폴더가 아닙니다.");
        CheckPath(root);
        FileAttributes attributes;
        try { attributes = File.GetAttributes(path); }
        catch (FileNotFoundException) { return new SlotStatus { Empty = true }; }
        if ((attributes & FileAttributes.Directory) != 0) throw new IOException("슬롯 경로가 파일이 아닙니다.");
        JObject env = Validate(Read(path));
        bool? match = manifest == null ? (bool?)null : Hash(Read(manifest)) == (string)env["contentSha256"];
        return new SlotStatus { RunId = (string)env["sourceRunId"], SavedUtc = (string)env["savedUtc"], BuildMatch = match };
    }
    internal static Proposal Inspect(string root, int slot, string name)
    {
        if (slot < 1 || slot > 3 || name == null || Path.GetFileName(name) != name) throw new InvalidOperationException("잘못된 슬롯 또는 제안 이름입니다.");
        string prefix = "slot-" + slot + "-";
        if (!name.StartsWith(prefix, StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.Ordinal)) throw new InvalidOperationException("잘못된 제안 이름입니다.");
        string run = name.Substring(prefix.Length, name.Length - prefix.Length - 5);
        if (!Guid.TryParseExact(run, "N", out var id) || id == Guid.Empty || id.ToString("N") != run) throw new InvalidOperationException("잘못된 실행 식별자입니다.");
        byte[] before = Read(Path.Combine(root, "slot-" + slot + ".json"));
        byte[] after = Read(Path.Combine(root, "pending", name));
        JObject oldEnv = Validate(before), newEnv = Validate(after);
        if ((string)newEnv["sourceRunId"] != run)
            throw new InvalidOperationException("제안 실행 식별자가 일치하지 않습니다.");
        return new Proposal { Slot = slot, Name = name, RunId = run, OldHash = Hash(before), NewHash = Hash(after), OldSavedUtc = (string)oldEnv["savedUtc"], NewSavedUtc = (string)newEnv["savedUtc"],
            OldManifestHash = (string)oldEnv["contentSha256"], NewManifestHash = (string)newEnv["contentSha256"] };
    }
    internal static void ApplyWithRunFence(string root, string runs, Proposal expected)
    {
        CheckPath(runs);
        string gate = Path.Combine(runs, "launch.lock");
        CheckPath(gate); // Existing shared lock only; never create or change a reservation.
        using (var lease = new FileStream(gate, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            CheckHandle(lease);
            foreach (string marker in new[] { "active-run.json", "active-batch.json", "recovery-in-progress.json", "supervised-recovery-in-progress.json", "release-in-progress.json", "batch-release-in-progress.json" })
                if (File.Exists(Path.Combine(runs, marker)) || Directory.Exists(Path.Combine(runs, marker))) throw new InvalidOperationException("실행 또는 복구 예약이 남아 있어 슬롯 교체가 차단되었습니다.");
            Apply(root, expected);
        }
    }
    internal static void Apply(string root, Proposal expected)
    {
        if (expected == null) throw new ArgumentNullException(nameof(expected));
        CheckPath(root);
        string mutexName = @"Local\PandaQaSlots-" + Hash(Encoding.UTF8.GetBytes(Path.GetFullPath(root).ToUpperInvariant()));
        using (var mutex = new Mutex(false, mutexName))
        {
            bool held = false;
            try
            {
                try { held = mutex.WaitOne(0); } catch (AbandonedMutexException) { held = true; }
                if (!held) throw new IOException("다른 QA 슬롯 작업이 진행 중입니다.");
                var current = Inspect(root, expected.Slot, expected.Name);
                if (current.OldHash != expected.OldHash || current.NewHash != expected.NewHash ||
                    current.OldManifestHash != expected.OldManifestHash || current.NewManifestHash != expected.NewManifestHash)
                    throw new IOException("확인 후 내용이 바뀌었습니다. 다시 확인해 주세요.");
                string history = Path.Combine(root, "history");
                if (!Directory.Exists(history)) Directory.CreateDirectory(history);
                CheckPath(history);
                string backup = Path.Combine(history, expected.Name);
                if (File.Exists(backup) || Directory.Exists(backup)) throw new IOException("이 제안의 보존 기록이 이미 있습니다.");
                string temp = Path.Combine(root, ".review-" + Guid.NewGuid().ToString("N") + ".tmp");
                bool made = false;
                try
                {
                    byte[] bytes = Read(Path.Combine(root, "pending", expected.Name));
                    if (Hash(bytes) != expected.NewHash) throw new IOException("제안 내용이 변경됐습니다.");
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { made = true; CheckHandle(output); output.Write(bytes, 0, bytes.Length); output.Flush(true); }
                    // File.Replace atomically publishes the reviewed bytes and keeps
                    // the previous slot at the unique backup path.
                    File.Replace(temp, Path.Combine(root, "slot-" + expected.Slot + ".json"), backup);
                    made = false;
                }
                finally { if (made && File.Exists(temp)) { try { Read(temp); File.Delete(temp); } catch { } } }
            }
            finally { if (held) mutex.ReleaseMutex(); }
        }
    }
    private static JObject Validate(byte[] bytes)
    {
        JObject env;
        using (var reader = new JsonTextReader(new StringReader(Encoding.UTF8.GetString(bytes))) { DateParseHandling = DateParseHandling.None, MaxDepth = 64 })
        { env = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error }); if (reader.Read()) throw new IOException("JSON 끝에 추가 자료가 있습니다."); }
        string content = (string)env["contentSha256"], run = (string)env["sourceRunId"], utc = (string)env["savedUtc"];
        if (env.Count != 6 || (int?)env["schema"] != 2 || !IsHash(content) || !Guid.TryParseExact(run, "N", out var id) || id == Guid.Empty || id.ToString("N") != run ||
            utc == null || !DateTime.TryParseExact(utc, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt) || dt.Kind != DateTimeKind.Utc || dt.ToString("O", CultureInfo.InvariantCulture) != utc || !(env["payload"] is JObject payload) ||
            (payload.Count != 4 && (payload.Count != 5 || !(payload["qaCommerce"] is JObject))))
            throw new IOException("QA 슬롯 형식이 올바르지 않습니다.");
        foreach (string row in RowNames) if (!(payload[row] is JObject)) throw new IOException("QA 저장 행이 누락됐습니다.");
        if (payload["qaCommerce"] is JObject commerce) ValidateCommerce(commerce);
        if (Encoding.UTF8.GetByteCount(payload.ToString(Formatting.None)) > 524288) throw new IOException("QA 저장 내용이 크기 제한을 넘었습니다.");
        RequireTypes((JObject)payload["game"], JTokenType.Integer, "Money", "Dia", "UnlockStage");
        RequireTypes((JObject)payload["game"], JTokenType.Boolean, "IsFirstTutorialClear");
        RequireTypes((JObject)payload["game"], JTokenType.Array, "GiveRecipeList");
        foreach (string row in new[] { "stage1", "stage2", "stage3" }) {
            var stage = (JObject)payload[row];
            RequireTypes(stage, JTokenType.Integer, "UnlockFloor", "Score", "Tip");
            RequireTypes(stage, JTokenType.String, "WaitingPartyQueue");
            RequireTypes(stage, JTokenType.Object, "EquipStaffDataDic");
            RequireTypes(stage, JTokenType.Array, "WaitingCustomerIdList", "GiveStaffList", "GiveStaffSkinList", "GiveFurnitureList", "EquipFurnitureList", "GiveKitchenUtensilList", "EquipKitchenUtensilList", "DropCoinAreaDataList", "DropGarbageAreaDataList", "SaveTableDataList", "SaveKitchenDataList");
            foreach (string number in new[] { "Satisfaction", "FeverGauge" })
                if (stage[number]?.Type != JTokenType.Integer && stage[number]?.Type != JTokenType.Float) throw new IOException("QA 저장 숫자 항목이 잘못됐습니다: " + number);
        }
        RejectIdentifiers(payload);
        string expected = Hash(Encoding.UTF8.GetBytes(content + "\n" + run + "\n" + utc + "\n" + payload.ToString(Formatting.None)));
        if ((string)env["snapshotSha256"] != expected) throw new IOException("QA 슬롯 무결성이 일치하지 않습니다.");
        return env;
    }
    private static void ValidateCommerce(JObject commerce)
    {
        if ((commerce.Count != 5 && (commerce.Count != 6 || commerce["historicalSpendUnknown"]?.Type != JTokenType.Boolean)) ||
            (commerce["historicalSpendUnknown"] != null && commerce["historicalSpendUnknown"].Type != JTokenType.Boolean) || commerce["schemaVersion"]?.Type != JTokenType.Integer ||
            commerce["schemaVersion"].Value<long>() != 1 || commerce["cumulativeSpentKrw"]?.Type != JTokenType.Integer ||
            commerce["cumulativeSpentKrw"].Value<long>() < 0 || !(commerce["processedPurchaseIds"] is JObject ids) || ids.Count > 4096 ||
            commerce["sourceRunId"]?.Type != JTokenType.String || commerce["priceCatalogVersion"]?.Type != JTokenType.String)
            throw new IOException("QA 가상 거래 저장 형식이 올바르지 않습니다.");
        string source = (string)commerce["sourceRunId"], version = (string)commerce["priceCatalogVersion"];
        if (!Guid.TryParseExact(source, "N", out var id) || id == Guid.Empty || id.ToString("N") != source ||
            !BoundedCommerceText(version, 128)) throw new IOException("QA 가상 거래의 출처 또는 상품표 버전이 잘못됐습니다.");
        foreach (var item in ids.Properties())
            if (!BoundedCommerceText(item.Name, 200) || item.Value.Type != JTokenType.String ||
                !BoundedCommerceText((string)item.Value, 100)) throw new IOException("QA 가상 구매 식별자가 잘못됐습니다.");
    }
    private static bool BoundedCommerceText(string value, int maximum)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximum) return false;
        foreach (char c in value) if (char.IsControl(c)) return false;
        return true;
    }
    private static void RequireTypes(JObject row, JTokenType type, params string[] names) { foreach (string name in names) if (row[name]?.Type != type) throw new IOException("QA 저장 항목이 없거나 형식이 잘못됐습니다: " + name); }
    private static void RejectIdentifiers(JToken node)
    {
        if (node is JObject obj) foreach (var p in obj.Properties()) { string n = p.Name.Replace("_", "").Replace("-", "").ToLowerInvariant();
            if (n == "userid") { if (p.Value.Type != JTokenType.String || (string)p.Value != "") throw new IOException("저장에 사용자 식별자가 있습니다."); }
            else if (n == "password" || n == "credential" || n == "credentials" || n == "email" || n == "accesstoken" || n == "refreshtoken" || n == "authtoken" || n == "deviceid" || n == "backenduserid" || n == "gamerid" || n == "indate" || n == "ownerindate") throw new IOException("저장에 허용되지 않은 식별 항목이 있습니다.");
            else RejectIdentifiers(p.Value); }
        else if (node is JArray a) foreach (var item in a) RejectIdentifiers(item);
    }
    private static bool IsHash(string s) { if (s == null || s.Length != 64) return false; foreach (char c in s) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false; return true; }
    private static byte[] Read(string path) { CheckPath(path); using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) { CheckHandle(f); if (f.Length <= 0 || f.Length > 1048576) throw new IOException("잘못된 크기입니다."); var b = new byte[(int)f.Length]; int n = 0, k; while (n < b.Length && (k = f.Read(b, n, b.Length - n)) > 0) n += k; if (n != b.Length || f.ReadByte() != -1) throw new IOException("읽는 중 파일이 바뀌었습니다."); return b; } }
    internal static void CheckPath(string path) { string full = Path.GetFullPath(path), p = Path.GetPathRoot(full); foreach (string segment in full.Substring(p.Length).Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries)) { p = Path.Combine(p, segment); if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) throw new IOException("연결 경로는 사용할 수 없습니다."); } }
    private static string Hash(byte[] bytes) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
    private static void CheckHandle(FileStream f) { if (Environment.OSVersion.Platform != PlatformID.Win32NT || !GetFileInformationByHandle(f.SafeFileHandle, out var i) || i.NumberOfLinks != 1 || (i.FileAttributes & (uint)FileAttributes.ReparsePoint) != 0) throw new IOException("파일 소유 경로를 확인할 수 없습니다."); }
    [StructLayout(LayoutKind.Sequential)] private struct FileInformation { internal uint FileAttributes, CreationTimeLow, CreationTimeHigh, LastAccessTimeLow, LastAccessTimeHigh, LastWriteTimeLow, LastWriteTimeHigh, VolumeSerialNumber, FileSizeHigh, FileSizeLow, NumberOfLinks, FileIndexHigh, FileIndexLow; }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation info);
}
#endif
