#if PANDA_QA_PLAYER && !UNITY_EDITOR && PANDA_QA_REPLAY_DIAGNOSTICS
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// Read-only persisted-field projection, not a Unity scene or complete memory snapshot.
internal static class AP01SlotRestoreObservation
{
    private const string Schema = "QA_HYDRATED_AVAILABLE_FIELDS_V2_OBJECT_KEYS_SORTED_ARRAY_ORDERED";
    private static readonly string[] GameFields = { "Money", "Dia", "UnlockStage", "IsFirstTutorialClear" };
    private static readonly string[] StageFields = {
        "UnlockFloor", "Score", "Tip", "Satisfaction", "FeverGauge", "WaitingCustomerIdList", "WaitingPartyQueue",
        "GiveStaffList", "EquipStaffDataDic", "GiveStaffSkinList", "GiveFurnitureList", "EquipFurnitureList",
        "GiveKitchenUtensilList", "EquipKitchenUtensilList", "DropCoinAreaDataList", "DropGarbageAreaDataList",
        "SaveTableDataList", "SaveKitchenDataList"
    };
    private static readonly string[] RequiredStaffIds = { "STAFF06", "STAFF11" };
    private static readonly string[] RequiredStaffFields = {
        "mode", "version", "STAFF06Owned", "STAFF06Level", "STAFF06Stage1Level",
        "STAFF11Owned", "STAFF11Level", "STAFF11Stage1Level", "questStaffGrantMask", "Manager", "Marketer"
    };

    internal static JObject Capture(AP01QaPlayerContract contract, AP01PlayerMemorySession memory, JObject savedRows)
    {
        RequireOwner(contract, memory);
        JObject transport = memory.SnapshotForSlot();
        JObject expectedSource = savedRows ?? transport;
        var actual = new JObject();
        var expected = new JObject();
        JObject expectedGame = RequiredObject(expectedSource, "game");
        var game = new JObject {
            ["Money"] = UserInfo.Money, ["Dia"] = UserInfo.Dia, ["UnlockStage"] = (int)UserInfo.UnlockStage,
            ["IsFirstTutorialClear"] = UserInfo.IsFirstTutorialClear
        };
        JObject expectedCore = Select(expectedGame, GameFields);
        var recipes = new JObject();
        foreach (string id in UserInfo.GetGiveRecipeList().OrderBy(x => x, StringComparer.Ordinal))
        {
            if (string.IsNullOrEmpty(id) || recipes.Property(id) != null)
                throw new InvalidOperationException("Invalid hydrated recipe identity.");
            recipes.Add(id, UserInfo.GetRecipeLevel(id)); // Each ID came from the existing dictionary.
        }
        game["RecipeLevelsById"] = recipes;
        expectedCore["RecipeLevelsById"] = RecipeLevels(expectedGame);
        actual["game"] = game;
        expected["game"] = expectedCore;
        var stageAvailability = new JObject();
        for (int i = 0; i < 3; i++)
        {
            string row = "stage" + (i + 1);
            try
            {
                string waitingStatus;
                JObject observed = UserInfo.QaStageValuesForObservation((EStage)i, out waitingStatus);
                JObject available = Select(observed, StageFields, allowMissing: true);
                actual[row] = available;
                expected[row] = Select(RequiredObject(expectedSource, row), available.Properties().Select(p => p.Name).ToArray());
                stageAvailability[row] = new JObject { ["status"] = available.Count == StageFields.Length ? "AVAILABLE" : "PARTIAL_UNKNOWN",
                    ["waitingStatus"] = waitingStatus };
            }
            catch (Exception error)
            {
                // Diagnostic failure must not prevent loading the actual Stage or change save guards.
                actual[row] = new JObject(); expected[row] = new JObject();
                stageAvailability[row] = new JObject { ["status"] = "UNKNOWN", ["errorType"] = error.GetType().Name };
            }
        }

        var comparisons = new JObject();
        var rowHashes = new JObject();
        var fieldNames = new JObject();
        int comparedCount = 0, unknownCount = 0;
        bool allMatch = true;
        foreach (JProperty row in actual.Properties())
        {
            var fields = new JObject();
            string[] names = row.Name == "game" ? ((JObject)row.Value).Properties().Select(p => p.Name).ToArray() : StageFields;
            foreach (string name in names)
            {
                JToken observed = row.Value[name], wanted = expected[row.Name][name];
                if (observed == null || wanted == null)
                {
                    fields[name] = "UNKNOWN"; unknownCount++; continue;
                }
                bool match = JToken.DeepEquals(Canonical(observed), Canonical(wanted));
                fields[name] = match; comparedCount++;
                allMatch &= match;
            }
            comparisons[row.Name] = fields;
            fieldNames[row.Name] = new JArray(((JObject)row.Value).Properties().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
            rowHashes[row.Name] = new JObject { ["expected"] = Hash(expected[row.Name]), ["hydrated"] = Hash(row.Value) };
        }
        JObject requiredStaff;
        try { requiredStaff = RequiredStaffSemantic(contract, memory, savedRows, actual["stage1"] as JObject); }
        catch (Exception error)
        {
            requiredStaff = new JObject { ["schema"] = "QA_REQUIRED_STAFF_SEMANTIC_V1",
                ["comparisonStatus"] = savedRows == null ? "NOT_APPLICABLE" : "UNKNOWN",
                ["actualStatus"] = "UNKNOWN", ["errorType"] = error.GetType().Name };
        }
        RequireOwner(contract, memory);
        if (!JToken.DeepEquals(transport, memory.SnapshotForSlot()))
            throw new InvalidOperationException("Memory transport changed during read-only observation.");
        var record = new JObject {
            ["type"] = "SLOT_RESTORE_OBSERVATION", ["projectionSchema"] = Schema,
            ["expectedSource"] = savedRows == null ? "FRESH_TRANSPORT_BASELINE" : "LOADED_VALIDATED_SLOT_PAYLOAD",
            ["transportFingerprintSchema"] = AP01ReplayEvidence.FingerprintSchema,
            ["transportRowsSha256"] = AP01ReplayEvidence.Fingerprint(transport),
            ["savedRowsSha256"] = savedRows == null ? null : AP01ReplayEvidence.Fingerprint(savedRows),
            ["expectedProjectionSha256"] = Hash(expected), ["hydratedProjectionSha256"] = Hash(actual),
            ["comparedFieldNamesSha256"] = Hash(fieldNames),
            ["fieldMatches"] = comparisons, ["rowProjectionSha256"] = rowHashes,
            ["stageAvailability"] = stageAvailability, ["comparedFieldCount"] = comparedCount, ["unknownFieldCount"] = unknownCount,
            ["allComparedFieldsMatch"] = allMatch, ["allRequiredFieldsObserved"] = unknownCount == 0,
            ["observationStatus"] = unknownCount != 0 ? "PARTIAL_UNKNOWN" : allMatch ? "MATCH" : "MISMATCH",
            ["gold"] = UserInfo.Money, ["dia"] = UserInfo.Dia, ["unlockStage"] = (int)UserInfo.UnlockStage,
            ["firstTutorialClear"] = UserInfo.IsFirstTutorialClear, ["recipeCount"] = recipes.Count,
            ["scope"] = "Public Game core+recipe ID/level map and available persisted Stage1-3 fields. Missing fields are UNKNOWN; projection hashes cover compared fields only. Compare field-name hash before cross-run hashes. No full rows or save/validation.",
            ["notCompared"] = new JArray("Other GameData fields", "Game base Score/derived total Score equality", "Other StaffAccount staff/economy; required staff subset is supplementary", "Unity scene objects/animations", "Volatile clocks/account identifiers"),
            ["requiredStaffSemantic"] = requiredStaff
        };
        if (Encoding.UTF8.GetByteCount(record.ToString(Formatting.None)) > 7168)
            throw new InvalidOperationException("Hydration observation exceeds its bounded record size.");
        return record;
    }

    // Independent of the 59-field projection. Zero level with Owned=false denotes confirmed absence,
    // whereas a missing property is UNKNOWN. No account/economy JSON or save correction is emitted.
    private static JObject RequiredStaffSemantic(AP01QaPlayerContract contract, AP01PlayerMemorySession memory,
        JObject savedRows, JObject observedStage)
    {
        RequireOwner(contract, memory);
        var observed = new JObject();
        var expected = new JObject();
        var result = new JObject {
            ["schema"] = "QA_REQUIRED_STAFF_SEMANTIC_V1",
            ["expectedSource"] = savedRows == null ? "FRESH_NO_SLOT" : "LOADED_VALIDATED_SLOT_PAYLOAD"
        };
        try
        {
            StaffAccountRuntime runtime = memory.Backend.StaffRuntime;
            StaffAccountRuntimeMode mode = runtime.Mode;
            StaffAccountSaveData snapshot = runtime.Snapshot;
            var values = new JObject { ["mode"] = mode.ToString() };
            if (mode == StaffAccountRuntimeMode.Common && snapshot != null)
            {
                values["version"] = snapshot.Version;
                foreach (string id in RequiredStaffIds)
                {
                    StaffAccountStaffRecord[] rows = snapshot.Staff.Where(row => row.Id == id).ToArray();
                    if (rows.Length > 1 || (rows.Length == 1 && rows[0].Level < 1))
                        throw new InvalidOperationException("Invalid required staff observation.");
                    values[id + "Owned"] = rows.Length == 1;
                    values[id + "Level"] = rows.Length == 0 ? 0 : rows[0].Level;
                    values[id + "Stage1Level"] = UserInfo.GetStaffLevel(EStage.Stage1, id);
                }
            }
            if (runtime.Mode != mode || !ReferenceEquals(snapshot, runtime.Snapshot))
                throw new InvalidOperationException("Staff authority changed during observation.");
            foreach (JProperty value in values.Properties()) observed.Add(value.Name, value.Value.DeepClone());
        }
        catch (Exception error) { result["actualStaffErrorType"] = error.GetType().Name; }
        if (UserInfo.QuestStaffGrantMask.HasValue) observed["questStaffGrantMask"] = UserInfo.QuestStaffGrantMask.Value;
        AddRequiredRoles(observed, observedStage?["EquipStaffDataDic"]?["Floor1"] as JObject);

        if (savedRows != null)
        {
            JObject game = savedRows["game"] as JObject;
            JToken staff = game?["StaffAccount"];
            if (staff?.Type == JTokenType.String)
            {
                StaffAccountSaveReadResult read = StaffAccountSaveConverter.Read((string)staff);
                result["expectedStaffReadStatus"] = read.Status.ToString();
                if (read.Status == StaffAccountSaveReadStatus.Success && read.Data != null)
                {
                    expected["mode"] = StaffAccountRuntimeMode.Common.ToString();
                    expected["version"] = read.Data.Version;
                    foreach (string id in RequiredStaffIds)
                    {
                        StaffAccountStaffRecord row = read.Data.Staff.FirstOrDefault(value => value.Id == id);
                        expected[id + "Owned"] = row != null;
                        expected[id + "Level"] = row == null ? 0 : row.Level;
                        expected[id + "Stage1Level"] = row == null ? 0 : row.Level;
                    }
                }
            }
            else result["expectedStaffReadStatus"] = "UNKNOWN_MISSING_OR_NOT_STRING";
            JToken mask = game?["QuestStaffGrantMask"];
            if (mask?.Type == JTokenType.Integer) expected["questStaffGrantMask"] = mask.DeepClone();
            AddRequiredRoles(expected, savedRows["stage1"]?["EquipStaffDataDic"]?["Floor1"] as JObject);
        }

        var matches = new JObject();
        int compared = 0, unknown = 0;
        bool allMatch = true;
        foreach (string field in RequiredStaffFields)
        {
            if (savedRows == null) { matches[field] = "NOT_APPLICABLE"; continue; }
            if (expected[field] == null || observed[field] == null) { matches[field] = "UNKNOWN"; unknown++; continue; }
            bool match = JToken.DeepEquals(expected[field], observed[field]);
            matches[field] = match; compared++; allMatch &= match;
        }
        result["expected"] = expected; result["actual"] = observed; result["fieldMatches"] = matches;
        result["comparedFieldCount"] = compared; result["unknownFieldCount"] = unknown;
        result["actualStatus"] = RequiredStaffFields.All(field => observed[field] != null) ? "AVAILABLE" : "PARTIAL_UNKNOWN";
        result["comparisonStatus"] = savedRows == null ? "NOT_APPLICABLE" : unknown != 0 ? "PARTIAL_UNKNOWN" : allMatch ? "MATCH" : "MISMATCH";
        RequireOwner(contract, memory);
        return result;
    }

    private static void AddRequiredRoles(JObject target, JObject floor)
    {
        foreach (string role in new[] { "Manager", "Marketer" })
            if (floor?[role]?.Type == JTokenType.String) target[role] = floor[role].DeepClone();
    }

    private static void RequireOwner(AP01QaPlayerContract contract, AP01PlayerMemorySession memory)
    {
        if (contract == null || memory == null || !memory.IsPreparedFor(contract)
            || contract.GameInitializationDecision() != AP01QaPlayerContract.Decision.Allowed)
            throw new InvalidOperationException("Hydration observation requires the current prepared QA memory owner.");
    }

    private static JObject RequiredObject(JObject source, string key)
    {
        return source[key] as JObject ?? throw new InvalidOperationException("Missing observation row: " + key);
    }

    private static JObject Select(JObject source, string[] names, bool allowMissing = false)
    {
        var result = new JObject();
        foreach (string name in names)
        {
            JToken value = source[name];
            if (value == null)
            {
                if (allowMissing) continue;
                throw new InvalidOperationException("Missing observation field: " + name);
            }
            result[name] = value.DeepClone();
        }
        return result;
    }

    private static JObject RecipeLevels(JObject game)
    {
        var result = new JObject();
        var rows = game["GiveRecipeList"] as JArray ?? throw new InvalidOperationException("Missing saved recipe list.");
        foreach (JToken row in rows)
        {
            if (!(row is JObject recipe) || recipe["Id"]?.Type != JTokenType.String || recipe["Level"]?.Type != JTokenType.Integer)
                throw new InvalidOperationException("Invalid saved recipe row.");
            string id = (string)recipe["Id"];
            if (string.IsNullOrEmpty(id) || result.Property(id) != null)
                throw new InvalidOperationException("Invalid saved recipe identity.");
            result.Add(id, recipe["Level"].DeepClone());
        }
        return result;
    }

    private static JToken Canonical(JToken token)
    {
        if (token is JObject obj)
            return new JObject(obj.Properties().OrderBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => new JProperty(p.Name, Canonical(p.Value))));
        if (token is JArray array) return new JArray(array.Select(Canonical));
        return token.DeepClone();
    }

    private static string Hash(JToken token)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Canonical(token).ToString(Formatting.None))))
                .Replace("-", "").ToLowerInvariant();
    }
}
#endif
