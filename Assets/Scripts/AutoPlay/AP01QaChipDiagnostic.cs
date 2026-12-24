#if PANDA_QA_PLAYER && PANDA_QA_REPLAY_DIAGNOSTICS && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine.SceneManagement;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // Small controlled compatibility inputs for this game adapter. The common
    // runner, policy, event ledger and analyzer do not implement these changes.
    internal sealed class AP01QaChipDiagnostic : IDisposable
    {
        private readonly string runId, inputName, inputSha256;
        private readonly JObject input;
        private readonly Action<JObject> emit;
        private Func<bool> current;
        private bool installed, disposed;
        private List<FurnitureData> originalAll, installedAll;
        private List<FurnitureData>[] originalTypes, installedTypes;
        private Dictionary<string, FurnitureData> originalById, installedById;
        private readonly FieldInfo allField = typeof(FurnitureDataManager).GetField("_furnitureDataList", BindingFlags.NonPublic | BindingFlags.Static);
        private readonly FieldInfo typesField = typeof(FurnitureDataManager).GetField("_furnitureDataListType", BindingFlags.NonPublic | BindingFlags.Static);
        private readonly FieldInfo byIdField = typeof(FurnitureDataManager).GetField("_furnitureDataDic", BindingFlags.NonPublic | BindingFlags.Static);
        private readonly FieldInfo priceField = typeof(FurnitureData).GetField("_buyPrice", BindingFlags.NonPublic | BindingFlags.Instance);
        private readonly MethodInfo cloneMethod = typeof(object).GetMethod("MemberwiseClone", BindingFlags.NonPublic | BindingFlags.Instance);
        private int emitted;
        internal string Kind { get; }
        internal bool ChangesCatalog => Kind == "DATA_V1" || Kind == "NEW_PRODUCT_V1";
        private FurnitureData addedProduct;
        private string addedProductState;
        private readonly FieldInfo liveFurnitureData = typeof(Furniture).GetField("_data", BindingFlags.NonPublic | BindingFlags.Instance);
        private readonly FieldInfo liveTableFurnitureData = typeof(TableFurniture).GetField("_tableFurnitureData", BindingFlags.NonPublic | BindingFlags.Instance);
        private readonly FieldInfo liveFurnitureRenderer = typeof(Furniture).GetField("_spriteRenderer", BindingFlags.NonPublic | BindingFlags.Instance);

        private AP01QaChipDiagnostic(string id, string name, string sha, JObject configuration, Action<JObject> sink)
        { runId = id; inputName = name; inputSha256 = sha; input = configuration; Kind = (string)input["changeKind"]; emit = sink; }

        internal static AP01QaChipDiagnostic Create(string runId, string requestedRunId, string fileName, string expectedSha256,
            string projectRoot, double durationSeconds, string tutorialMode, int loadSlot, int saveSlot,
            bool anotherDiagnostic, Action<JObject> sink)
        {
            if (requestedRunId == null && fileName == null && expectedSha256 == null) return null;
            if (requestedRunId != runId || !Guid.TryParseExact(runId, "N", out var id) || id == Guid.Empty || id.ToString("N") != runId ||
                fileName == null || !Regex.IsMatch(fileName, @"^[A-Za-z0-9][A-Za-z0-9._-]{0,95}\.json$", RegexOptions.CultureInvariant) ||
                expectedSha256 == null || !Regex.IsMatch(expectedSha256, @"^[a-fA-F0-9]{64}$", RegexOptions.CultureInvariant) ||
                double.IsNaN(durationSeconds) || double.IsInfinity(durationSeconds) || durationSeconds <= 0 || durationSeconds > 240 ||
                tutorialMode != "skip" || loadSlot != 0 || saveSlot != 0 || anotherDiagnostic || sink == null)
                throw new ArgumentException("Chip diagnostic requires its exact fresh run and one pinned project input.");
            string directory = Path.Combine(projectRoot, "Tools", "QA", "Inputs");
            string file = Path.Combine(directory, fileName);
            AP01QaProjectPaths.RequirePlainAncestors(file);
            var info = new FileInfo(file);
            if (info.Length <= 0 || info.Length > 65536) throw new IOException("Chip diagnostic input size is invalid.");
            byte[] bytes = File.ReadAllBytes(file);
            string hash;
            using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            if (!string.Equals(hash, expectedSha256, StringComparison.OrdinalIgnoreCase)) throw new IOException("Chip diagnostic input hash mismatch.");
            JObject configuration;
            using (var reader = new JsonTextReader(new StringReader(new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF')))
                { DateParseHandling = DateParseHandling.None, MaxDepth = 16 })
            {
                configuration = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (reader.Read()) throw new IOException("Trailing chip diagnostic input data.");
            }
            if (configuration["schemaVersion"]?.Type != JTokenType.Integer || (int?)configuration["schemaVersion"] != 1 ||
                (string)configuration["recordClass"] != "DIAGNOSTIC" ||
                !new[] { "DATA_V1", "NEW_PRODUCT_V1", "BRIDGE_V1", "UNSUPPORTED_V1" }.Contains((string)configuration["changeKind"], StringComparer.Ordinal))
                throw new ArgumentException("Unsupported chip diagnostic input schema.");
            return new AP01QaChipDiagnostic(runId, fileName, hash, configuration, sink);
        }

        internal JObject Snapshot() => new JObject {
            ["recordClass"] = "DIAGNOSTIC", ["diagnosticPurpose"] = "GAME_CHIP_COMPATIBILITY",
            ["changeKind"] = Kind, ["runId"] = runId, ["inputName"] = inputName, ["inputSha256"] = inputSha256,
            ["scope"] = "Controlled compatibility example; not a second released game version or a natural game defect." };

        internal void Install(Func<bool> isCurrent)
        {
            if (current != null || isCurrent == null || !isCurrent()) throw new InvalidOperationException("Current chip diagnostic owner is required.");
            current = isCurrent;
            if (Kind == "DATA_V1") InstallCatalog();
            if (Kind == "NEW_PRODUCT_V1") InstallNewProduct();
            if (Kind == "UNSUPPORTED_V1") RecordUnsupportedActions();
            Record("ADAPTER_INPUT_BOUND", null);
        }

        internal IAPOwnedGameBridge Connect(IAPOwnedGameBridge actual)
        {
            RequireCurrent();
            if (actual == null || !actual.IsExactOwnedSession()) throw new InvalidOperationException("Actual owned game adapter is required.");
            if (Kind != "BRIDGE_V1") return actual;
            Record("ADAPTER_REPLACED_WITH_INTERFACE_WRAPPER", new JObject {
                ["adapterVersion"] = "diagnostic-wrapper-v1", ["innerAdapter"] = actual.GetType().Name,
                ["interfaces"] = new JArray("IAPOwnedGameBridge", "IAPOwnedTransientInput", "IAPOwnedAsyncCleanup") });
            return new Adapter(this, actual);
        }

        private FurnitureDataManager ReadActualCatalog()
        {
            RequireCurrent();
            // Force the game's normal CSV parser to have initialized its memory catalog.
            var manager = FurnitureDataManager.Instance;
            if (allField?.FieldType != typeof(List<FurnitureData>) || typesField?.FieldType != typeof(List<FurnitureData>[]) ||
                byIdField?.FieldType != typeof(Dictionary<string, FurnitureData>) || priceField?.FieldType != typeof(int) || cloneMethod == null)
                throw new InvalidOperationException("The current game's catalog layout is unsupported by this diagnostic.");
            originalAll = (List<FurnitureData>)allField.GetValue(null);
            originalTypes = (List<FurnitureData>[])typesField.GetValue(null);
            originalById = (Dictionary<string, FurnitureData>)byIdField.GetValue(null);
            if (originalAll == null || originalAll.Count == 0 || originalAll.Count > 2048 || originalTypes == null ||
                originalTypes.Length != (int)FurnitureType.Length || originalById == null || originalById.Values.Any(item => item == null) ||
                originalAll.Any(item => item == null || string.IsNullOrWhiteSpace(item.Id)) ||
                originalAll.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != originalAll.Count)
                throw new InvalidOperationException("The actual catalog is incomplete or ambiguous.");
            return manager;
        }

        private void InstallCatalog()
        {
            var manager = ReadActualCatalog();
            if (!(input["furniturePrices"] is JObject prices) || prices.Count == 0 || prices.Count > 16 ||
                !(input["furnitureIds"] is JArray ids) || ids.Count == 0 || ids.Count > 64 || ids.Any(value => value.Type != JTokenType.String))
                throw new ArgumentException("DATA_V1 requires bounded existing prices and an existing-format product subset.");
            var selected = new HashSet<string>(ids.Values<string>(), StringComparer.Ordinal);
            if (selected.Count != ids.Count || selected.Any(id => !originalById.ContainsKey(id)) ||
                selected.Count >= originalAll.Count || !selected.Contains("TABLE01_01") || !selected.Contains("TABLE01_02") || !selected.Contains("WALLPAPER01"))
                throw new ArgumentException("Catalog subset must retain the declared goal and its known preparation products.");
            var replacements = new Dictionary<string, FurnitureData>(StringComparer.Ordinal);
            var changedPrices = new JArray();
            foreach (var property in prices.Properties())
            {
                if (!selected.Contains(property.Name) || !originalById.TryGetValue(property.Name, out var source) ||
                    source.MoneyType != MoneyType.Gold || property.Value.Type != JTokenType.Integer ||
                    (long)property.Value < 0 || (long)property.Value > 100000000 || (int)property.Value == source.BuyPrice)
                    throw new ArgumentException("Price diagnostic must change a selected existing Gold product.");
                var replacement = (FurnitureData)cloneMethod.Invoke(source, null);
                priceField.SetValue(replacement, (int)property.Value);
                if (replacement.GetType() != source.GetType() || replacement.Id != source.Id || replacement.BuyPrice != (int)property.Value)
                    throw new InvalidOperationException("Diagnostic catalog row clone failed.");
                replacements.Add(source.Id, replacement);
                changedPrices.Add(new JObject { ["id"] = source.Id, ["originalPrice"] = source.BuyPrice,
                    ["diagnosticPrice"] = replacement.BuyPrice, ["dataType"] = replacement.GetType().Name });
            }
            Func<FurnitureData, FurnitureData> map = item => replacements.TryGetValue(item.Id, out var clone) ? clone : item;
            installedAll = originalAll.Where(item => selected.Contains(item.Id)).Select(map).ToList();
            installedTypes = originalTypes.Select(list => list == null ? new List<FurnitureData>() :
                list.Where(item => item != null && selected.Contains(item.Id)).Select(map).ToList()).ToArray();
            // Keep lookup-only rows for already hydrated scene data, while the actual
            // shop lists and bridge candidates use the selected product subset.
            installedById = originalById.ToDictionary(pair => pair.Key, pair => map(pair.Value), StringComparer.Ordinal);
            RequireCurrent();
            allField.SetValue(null, installedAll); typesField.SetValue(null, installedTypes); byIdField.SetValue(null, installedById);
            installed = true;
            if (!ReferenceEquals(manager.GetFurnitureDataList(), installedAll)) throw new InvalidOperationException("Actual catalog publication failed.");
            Record("ACTUAL_GAME_MEMORY_CATALOG_CHANGED", new JObject {
                ["originalListCount"] = originalAll.Count, ["diagnosticListCount"] = installedAll.Count,
                ["productIds"] = new JArray(installedAll.Select(item => item.Id)), ["prices"] = changedPrices,
                ["source"] = "ACTUAL_FURNITURE_DATA_MANAGER_MEMORY_COLLECTIONS", ["assetFilesModified"] = false });
        }

        private void InstallNewProduct()
        {
            var manager = ReadActualCatalog();
            if (!(input["newFurniture"] is JArray rows) || rows.Count != 1 || !(rows[0] is JObject row) ||
                row.Count != 3 || row.Properties().Any(property => property.Name != "id" && property.Name != "name" && property.Name != "templateId") ||
                row.Properties().Any(property => property.Value.Type != JTokenType.String))
                throw new ArgumentException("NEW_PRODUCT_V1 requires one new identity and a current-format asset/economy template; overrides are not supported.");
            string id = (string)row["id"], name = (string)row["name"], templateId = (string)row["templateId"];
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name) || name.Length > 96 || name.Any(char.IsControl) ||
                string.IsNullOrWhiteSpace(templateId) || originalById.ContainsKey(id) ||
                !originalById.TryGetValue(templateId, out var source) || !(source is TableFurnitureData table) ||
                source.GetType() != typeof(TableFurnitureData) || !Regex.IsMatch(id, @"^TABLE[0-9]{2}_0[1-5]$", RegexOptions.CultureInvariant) ||
                !Regex.IsMatch(templateId, @"^TABLE[0-9]{2}_0[1-5]$", RegexOptions.CultureInvariant) ||
                id.Substring(id.Length - 2) != templateId.Substring(templateId.Length - 2) ||
                source.FloorType != ERestaurantFloorType.Floor1 || source.MoneyType != MoneyType.Gold || source.BuyPrice <= 0 ||
                source.UnlockData == null || source.Sprite == null || source.ThumbnailSprite == null || table.ChairSprite == null ||
                originalAll.Count >= 2048 || liveFurnitureData?.FieldType != typeof(FurnitureData) ||
                liveTableFurnitureData?.FieldType != typeof(TableFurnitureData) || liveFurnitureRenderer?.FieldType != typeof(UnityEngine.SpriteRenderer) ||
                originalTypes[(int)source.Type] == null ||
                originalTypes[(int)source.Type].Count(item => ReferenceEquals(item, source)) != 1)
                throw new ArgumentException("New product must be a unique supported TableData identity with matching placement type and complete existing assets.");
            // Use the game's TableFurnitureData format and constructor. Only the
            // QA row's identity/display name are new. Prices, unlocks, set and
            // visual bindings remain those of the declared real template.
            addedProduct = new TableFurnitureData(source.Sprite, source.ThumbnailSprite, source.AnimationSpriteList,
                id, source.SetId, name, source.MoneyType, source.BuyScore, source.BuyPrice, source.Type,
                source.FoodType, source.AddScore, source.EquipEffectType, source.EffectValue,
                source.UnlockData.UnlockType, source.UnlockData.UnlockId, source.UnlockData.UnlockCount,
                table.ChairSprite, table.RightChairSprite, table.LeftChairArmrestSprite, table.RightChairArmrestSprite,
                table.IsChairForward, source.FloorType);
            if (addedProduct.Id != id || addedProduct.GetType() != source.GetType() || ReferenceEquals(addedProduct, source))
                throw new InvalidOperationException("New diagnostic product identity was not created.");
            installedAll = new List<FurnitureData>(originalAll) { addedProduct };
            installedTypes = originalTypes.Select(list => list == null ? new List<FurnitureData>() : new List<FurnitureData>(list)).ToArray();
            installedTypes[(int)source.Type].Add(addedProduct);
            installedById = new Dictionary<string, FurnitureData>(originalById, StringComparer.Ordinal) { { id, addedProduct } };
            RequireCurrent();
            allField.SetValue(null, installedAll); typesField.SetValue(null, installedTypes); byIdField.SetValue(null, installedById);
            installed = true;
            if (!ReferenceEquals(manager.GetFurnitureData(id), addedProduct) || manager.GetFurnitureDataList().Count != originalAll.Count + 1 ||
                !originalAll.All(item => ReferenceEquals(manager.GetFurnitureData(item.Id), item)))
                throw new InvalidOperationException("New product publication changed an existing catalog row.");
            Record("ACTUAL_GAME_MEMORY_PRODUCT_ADDED", new JObject {
                ["id"] = id, ["name"] = name, ["templateId"] = templateId, ["dataType"] = addedProduct.GetType().Name,
                ["originalListCount"] = originalAll.Count, ["diagnosticListCount"] = installedAll.Count,
                ["price"] = addedProduct.BuyPrice, ["requiredScore"] = addedProduct.BuyScore, ["addScore"] = addedProduct.AddScore,
                ["setId"] = addedProduct.SetId, ["placementType"] = addedProduct.Type.ToString(),
                ["assetSource"] = "EXISTING_TEMPLATE_SPRITES_AND_SERIALIZED_PLACEMENT_TYPE",
                ["existingProductsChanged"] = false, ["assetFilesModified"] = false, ["newArtworkImportTested"] = false });
        }

        internal void ObserveNewProductProgress()
        {
            if (Kind != "NEW_PRODUCT_V1" || addedProduct == null) return;
            RequireCurrent();
            bool owned = UserInfo.IsGiveFurniture(UserInfo.CurrentStage, addedProduct.Id);
            var equipped = UserInfo.GetEquipFurniture(UserInfo.CurrentStage, addedProduct.FloorType, addedProduct.Type);
            bool selected = equipped != null && ReferenceEquals(equipped, addedProduct);
            var scene = SceneManager.GetSceneByPath("Assets/Scenes/Stage1.unity");
            if (!scene.IsValid() || !scene.isLoaded) throw new InvalidOperationException("New product placement scene is unavailable.");
            var placements = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Furniture>(true))
                .Where(item => item != null && item.gameObject.activeInHierarchy && item.Type == addedProduct.Type &&
                    item.GetComponentInParent<FurnitureGroup>()?.FloorType == addedProduct.FloorType &&
                    // TableFurniture overrides SetFurnitureData and keeps its
                    // actual row in _tableFurnitureData rather than base._data.
                    ReferenceEquals(item is TableFurniture ? liveTableFurnitureData.GetValue(item) : liveFurnitureData.GetValue(item), addedProduct)).ToArray();
            int rendered = placements.Count(item => liveFurnitureRenderer.GetValue(item) is UnityEngine.SpriteRenderer renderer &&
                renderer.enabled && renderer.gameObject.activeInHierarchy && renderer.sprite == addedProduct.Sprite);
            string state = owned + "/" + selected + "/" + placements.Length + "/" + rendered;
            if (state == addedProductState) return;
            addedProductState = state;
            Record("ACTUAL_NEW_PRODUCT_STATE_CHANGED", new JObject {
                ["id"] = addedProduct.Id, ["owned"] = owned, ["equipped"] = selected,
                ["equippedId"] = equipped?.Id, ["activeScenePlacementCount"] = placements.Length,
                ["activeScenePlacementInstances"] = new JArray(placements.Select(item => item.GetInstanceID())),
                ["activeMatchingSpriteRendererCount"] = rendered,
                ["placementDataField"] = "TableFurniture._tableFurnitureData",
                ["catalogReferenceMatches"] = ReferenceEquals(FurnitureDataManager.Instance.GetFurnitureData(addedProduct.Id), addedProduct),
                ["gold"] = UserInfo.Money, ["score"] = UserInfo.Score,
                ["source"] = "ACTUAL_USERINFO_AND_ACTIVE_STAGE1_FURNITURE_DATA_REFERENCES" });
        }

        internal void RecordUiPurchase(FurnitureData selected, string targetId, long beforeGold, bool after)
        {
            if (!ChangesCatalog) return;
            RequireCurrent();
            bool sameData = selected != null && selected.Id == targetId &&
                ReferenceEquals(selected, FurnitureDataManager.Instance.GetFurnitureData(targetId));
            if (!sameData || !installedAll.Contains(selected)) throw new InvalidOperationException("UI purchase is not using the actual diagnostic catalog data.");
            Record(after ? "ACTUAL_UI_PURCHASE_RETURNED" : "ACTUAL_UI_PURCHASE_BEFORE", new JObject {
                ["id"] = targetId, ["uiDataPrice"] = selected.BuyPrice, ["actualManagerDataReferenceMatches"] = sameData,
                ["goldBefore"] = beforeGold, ["goldAfter"] = after ? new JValue(UserInfo.Money) : (JToken)null,
                ["observedGoldDelta"] = after ? new JValue(UserInfo.Money - beforeGold) : (JToken)null,
                ["ownedAfter"] = after ? new JValue(UserInfo.IsGiveFurniture(UserInfo.CurrentStage, targetId)) : (JToken)null,
                ["scope"] = "Actual serialized UI Buy callback; return observation and ledger confirmation remain separate evidence." });
        }

        internal void RecordCandidateComparison(JArray before, JArray after)
        {
            RequireCurrent();
            if (!ChangesCatalog || before == null || after == null) throw new InvalidOperationException("Actual catalog candidate comparison is unavailable.");
            Record("ACTUAL_ELIGIBLE_CANDIDATE_LIST_COMPARISON", new JObject {
                ["beforeCount"] = before.Count, ["afterCount"] = after.Count,
                ["source"] = "SAME_GAME_BRIDGE_ADMISSION_BEFORE_AND_AFTER_QA_MEMORY_INPUT",
                ["changed"] = !JToken.DeepEquals(before, after) });
            foreach (var set in new[] { new { Phase = "BEFORE", Rows = before }, new { Phase = "AFTER", Rows = after } })
                for (int offset = 0; offset < set.Rows.Count; offset += 24)
                    Record("ACTUAL_ELIGIBLE_CANDIDATE_LIST_" + set.Phase, new JObject {
                        ["candidateCount"] = set.Rows.Count, ["firstIndex"] = offset,
                        ["candidates"] = new JArray(set.Rows.Skip(offset).Take(24)) });
        }

        private void RecordUnsupportedActions()
        {
            if (!(input["declaredActions"] is JArray actions) || actions.Count == 0 || actions.Count > 16 ||
                actions.Any(value => value.Type != JTokenType.String || !Regex.IsMatch((string)value, @"^[A-Za-z][A-Za-z0-9_]{0,63}$")))
                throw new ArgumentException("Invalid game-declared action list.");
            var known = new HashSet<string>(Enum.GetNames(typeof(APAction)), StringComparer.Ordinal);
            bool unsupported = false;
            foreach (string action in actions.Values<string>().Distinct(StringComparer.Ordinal))
            {
                if (known.Contains(action)) continue;
                unsupported = true;
                Record("UNSUPPORTED_GAME_ACTION", new JObject { ["declaredAction"] = action,
                    ["support"] = "UNSUPPORTED", ["status"] = "UNSUPPORTED", ["evaluated"] = false,
                    ["passed"] = (JToken)null, ["affectedScope"] = "DECLARED_NEW_ACTION_ONLY",
                    ["existingSupportedActionsContinue"] = true,
                    ["progressForDeclaredFeature"] = "BLOCKED_UNSUPPORTED_ACTION_NOT_ATTEMPTED" });
            }
            if (!unsupported) throw new ArgumentException("UNSUPPORTED_V1 requires at least one genuinely unsupported declaration.");
        }

        private void RequireCurrent()
        { if (disposed || current == null || !current()) throw new InvalidOperationException("Chip diagnostic owner is no longer current."); }

        private void Record(string phase, JObject facts)
        {
            if (emitted >= 192) return;
            emitted++;
            JObject row = Snapshot(); row["type"] = "GAME_CHIP_DIAGNOSTIC"; row["phase"] = phase;
            if (facts != null) row["facts"] = facts;
            emit(row);
        }

        public void Dispose()
        {
            if (disposed) return;
            RequireCurrent();
            if (installed)
            {
                if (!ReferenceEquals(allField.GetValue(null), installedAll) || !ReferenceEquals(typesField.GetValue(null), installedTypes) ||
                    !ReferenceEquals(byIdField.GetValue(null), installedById))
                    throw new InvalidOperationException("Diagnostic catalog ownership changed; restore was not applied.");
                allField.SetValue(null, originalAll); typesField.SetValue(null, originalTypes); byIdField.SetValue(null, originalById);
                installed = false;
                Record("ACTUAL_GAME_MEMORY_CATALOG_RESTORED", new JObject { ["originalListCount"] = originalAll.Count });
            }
            disposed = true;
        }

        private sealed class Adapter : IAPOwnedGameBridge, IAPOwnedTransientInput, IAPOwnedAsyncCleanup
        {
            private readonly AP01QaChipDiagnostic diagnostic;
            private readonly IAPOwnedGameBridge inner;
            private int observed, dispatched;
            internal Adapter(AP01QaChipDiagnostic owner, IAPOwnedGameBridge actual) { diagnostic = owner; inner = actual; }
            public bool IsExactOwnedSession() => inner.IsExactOwnedSession();
            public APObservation Observe()
            {
                diagnostic.RequireCurrent();
                APObservation result = inner.Observe();
                if (++observed <= 16) diagnostic.Record("WRAPPER_ACTUAL_STATE_READ", new JObject {
                    ["observationNumber"] = observed, ["playSeconds"] = result?.PlaySeconds,
                    ["gold"] = result?.Gold, ["availableActionCount"] = result?.Available.Count,
                    ["adapterVersion"] = "diagnostic-wrapper-v1" });
                return result;
            }
            public bool Dispatch(APDecision decision, out string detail)
            {
                diagnostic.RequireCurrent();
                bool accepted = inner.Dispatch(decision, out detail);
                if (++dispatched <= 32) diagnostic.Record("WRAPPER_ACTUAL_DISPATCH_RESULT", new JObject {
                    ["dispatchNumber"] = dispatched, ["action"] = decision.Action.ToString(), ["targetId"] = decision.TargetId,
                    ["accepted"] = accepted, ["innerDetail"] = detail, ["adapterVersion"] = "diagnostic-wrapper-v1" });
                return accepted;
            }
            public void ReleaseOwnedInput()
            {
                diagnostic.RequireCurrent();
                if (!(inner is IAPOwnedTransientInput transient)) throw new InvalidOperationException("Inner input release is unsupported.");
                transient.ReleaseOwnedInput(); diagnostic.Record("WRAPPER_INPUT_RELEASE_RETURNED", null);
            }
            public bool TryPrepareOwnedClose(out string detail)
            {
                diagnostic.RequireCurrent();
                if (!(inner is IAPOwnedAsyncCleanup cleanup)) throw new InvalidOperationException("Inner asynchronous cleanup is unsupported.");
                bool result = cleanup.TryPrepareOwnedClose(out detail);
                if (result) diagnostic.Record("WRAPPER_ASYNC_CLOSE_READY", new JObject { ["ready"] = true });
                return result;
            }
            public void CloseOwnedSession()
            {
                diagnostic.RequireCurrent();
                diagnostic.Record("WRAPPER_EXACT_OWNED_CLOSE_ENTER", null);
                inner.CloseOwnedSession();
                diagnostic.Record("WRAPPER_EXACT_OWNED_CLOSE_RETURNED", null);
            }
        }
    }
}
#endif
