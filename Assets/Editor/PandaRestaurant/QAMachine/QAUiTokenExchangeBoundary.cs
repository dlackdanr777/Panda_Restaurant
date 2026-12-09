#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable]
    public sealed class QAUiTokenExchangeEvidence
    {
        public string Schema = "06A.token-exchange.v1", SessionId, ProfileId;
        public string Execution = "Editor non-Play / original production prefab, service and projection";
        public string InputKind = "SetVisible direct API; original close Button.onClick handler";
        public string InitialState = "Explicit UI memory state: PandaTokens=5000, Diamonds=0, no staff/items; not completed new-player state";
        public string VisualReview = "NotVerified", MemoryBeforeDisplayHash, MemoryAfterDisplayHash, MemoryFinalHash;
        public string FixedClockUtc = "2026-12-08T00:00:00.0000000Z", SourceAssetsFingerprint, CatalogInputFingerprint, FixedInputFingerprint;
        public int DisplayRandomSeed = 60601, CatalogCount;
        public List<string> InitialDisplayedProducts = new List<string>();
        public bool Prepared, CleanupConfirmed, StatePreserved, SharedAssetsPreserved;
        public int ProfileAttempts, OpenRequests, EntranceObservations, CloseRequests, CloseCallbacks;
        public int ClosedObservations, InitializeDisplaySaveAttempts, InitializeDisplayCommits, PurchaseRequests;
        public int OwnedObjectsRemaining, SubscriptionsRemaining, CallbacksRemaining, LeasesRemaining;
        public int DuplicateViews, ListenerCountAtFirstOpen, ListenerCountAtReentry;
        public string[] SourceAssets = Array.Empty<string>();
        public List<string> Observations = new List<string>();
    }

    // Inert until the foundation's typed factory admits this sealed implementation.
    // It never opens a user scene, creates an EventSystem, swaps a singleton, or calls Play/Init/Show.
    public sealed class QAUiTokenExchangeBoundary : IQAUiVerifiedProductionBoundary
    {
        const string PrefabPath = "Assets/Resources/UI/GachaCollection/TokenExchangeView.prefab";
        readonly QAIterationContext context;
        readonly QAUiTokenExchangeEvidence evidence = new QAUiTokenExchangeEvidence();
        readonly HashSet<Object> ownedObjects = new HashSet<Object>();
        readonly Dictionary<string, string> assetHashes = new Dictionary<string, string>(StringComparer.Ordinal);
        static QAUiTokenExchangeBoundary lease;
        Scene scene;
        GameObject root;
        UIGacha host;
        TokenExchangeView view;
        Camera camera;
        RenderTexture target;
        StaffGachaOfflineFonts fonts;
        GachaCollectionPreviewCatalog catalog;
        GachaEconomyMemoryStore memory;
        Action<QAUiSignal> pendingEntrance, pendingClose;
        bool prepared, releasing, callbackRegistered, fontsReleased, catalogReleased, memoryReleased;
        string stableMemory;
        float nextRender;
        public RenderTexture PreviewTexture => target;

        sealed class FixedUiClock : IGachaExchangeClock
        {
            public bool TryGetUtcNow(out DateTime utc)
            { utc = new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc); return true; }
        }

        public QAUiTokenExchangeBoundary(QAIterationContext iteration)
        { context = iteration ?? throw new ArgumentNullException(nameof(iteration)); }

        public static QAUiScenarioPlan CreatePlan()
        {
            return new QAUiScenarioPlan("UI.TOKEN_EXCHANGE.OWNED.OPEN_CLOSE_REENTER", true, 60,
                "User 06A observation deadline; completion requires production state and callback", new[]
                {
                    Owned("owned_ui", "New inactive PreviewScene root, original prefab, one projection host"),
                    Owned("owned_profile", "Exactly one typed GachaEconomyMemoryStore, explicit UI-only initial state"),
                    Owned("owned_fonts", "Existing StaffGachaOfflineFonts clones before first activation"),
                    Owned("owned_catalog", "Existing GachaCollectionPreviewCatalog owned wrappers, source assets read-only"),
                    Owned("owned_render", "Owned preview camera/canvas/render texture; no EventSystem"),
                    Owned("session_callbacks", "Generation-scoped observation callbacks and owned view listeners"),
                    new QAUiDependency("source_assets", QAUiDependencyOwnership.VerifiedReadOnly, true,
                        "Original prefab/theme/settings/catalog/fonts are read only; source hashes checked during cleanup")
                });
        }
        static QAUiDependency Owned(string id, string basis)
            => new QAUiDependency(id, QAUiDependencyOwnership.SessionOwned, true, basis);

        public bool ValidatePreparedReadiness(out string reason)
        {
            reason = null;
            if (prepared || releasing) reason = "This one-shot boundary has already been prepared or released.";
            else if (lease != null) reason = "Another owned token exchange observation has an active lease.";
            else if (EditorApplication.isPlayingOrWillChangePlaymode) reason = "Only non-Play observation is admitted.";
            else if (EditorApplication.isCompiling || EditorApplication.isUpdating) reason = "Wait for the current Editor import/compile.";
            if (reason != null) return false;
            var prefab = AssetDatabase.LoadAssetAtPath<TokenExchangeView>(PrefabPath);
            if (prefab == null || !prefab.ValidateLayout(out reason))
            { reason = reason ?? "The original token exchange prefab is missing."; return false; }
            if (!AuditPrefab(prefab, out reason)) return false;
            if (Resources.Load<GachaEconomySettings>("GachaEconomySettings") == null)
            { reason = "Original GachaEconomySettings resource is missing."; return false; }
            if (Resources.Load<TextAsset>("ItemData/GachaItemData/GachaItemList") == null)
            { reason = "Original gacha item CSV resource is missing."; return false; }
            reason = "Original prefab/components verified; owned memory, silent hooks, fonts and non-Play path available.";
            return true;
        }

        static bool AuditPrefab(TokenExchangeView prefab, out string reason)
        {
            foreach (var component in prefab.GetComponentsInChildren<Component>(true))
            {
                if (component == null) { reason = "Prefab has a missing script."; return false; }
                Type type = component.GetType();
                bool safe = component is RectTransform || component is CanvasRenderer ||
                    type == typeof(TokenExchangeView) || type == typeof(TokenExchangeViewportFitter) ||
                    type == typeof(GachaRoundedPanel) || type == typeof(GachaButtonInputSound) ||
                    type == typeof(TextMeshProUGUI) || type == typeof(TMP_SubMeshUI) ||
                    type == typeof(Image) || type == typeof(Button) || type == typeof(CanvasGroup) ||
                    type == typeof(HorizontalLayoutGroup) || type == typeof(VerticalLayoutGroup) ||
                    type == typeof(GridLayoutGroup) || type == typeof(ContentSizeFitter) || type == typeof(LayoutElement);
                if (!safe) { reason = "Unaudited prefab component: " + type.FullName; return false; }
                if (component is Button button && button.onClick.GetPersistentEventCount() != 0)
                { reason = "Prefab contains an external persistent button listener."; return false; }
            }
            reason = null; return true;
        }

        public void Prepare(QAUiSessionServices services)
        {
            if (services == null) throw new ArgumentNullException(nameof(services));
            if (!ValidatePreparedReadiness(out string error)) throw new InvalidOperationException(error);
            evidence.SessionId = services.SessionId;
            lease = this;
            services.Own(QAUiOwnedKind.Resource, "owned_ui", "Exclusive owned UI lease", ReleaseLease);
            scene = EditorSceneManager.NewPreviewScene();
            services.Own(QAUiOwnedKind.Resource, "owned_ui", "Owned preview scene", () =>
            { if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene); });
            CaptureAssets();
            fonts = new StaffGachaOfflineFonts();
            services.Own(QAUiOwnedKind.Resource, "owned_fonts", "Owned TMP font/material/atlas/fallback clones", () =>
            { fonts.Dispose(); fontsReleased = true; fonts = null; });
            catalog = new GachaCollectionPreviewCatalog();
            foreach (var item in catalog.Items) Track(item);
            evidence.CatalogCount = catalog.Items.Count;
            evidence.CatalogInputFingerprint = Hash(string.Join("\n", catalog.Items.Select(item =>
                item.GetType().FullName + "|" + item.Id + "|" + item.Rank + "|" + item.Name + "|" + item.Description)) +
                "\nsource-assets=" + evidence.SourceAssetsFingerprint);
            services.Own(QAUiOwnedKind.Resource, "owned_catalog", "Owned original catalog wrappers", () =>
            { catalog.Dispose(); catalogReleased = true; catalog = null; });

            evidence.ProfileAttempts++;
            evidence.ProfileId = "06a-ui-memory-" + services.SessionId;
            var account = new StaffAccountSaveData(StaffAccountSaveConverter.CurrentVersion,
                Array.Empty<StaffAccountStaffRecord>(), 5000, new GachaEconomySaveData());
            memory = new GachaEconomyMemoryStore(new GachaEconomySnapshot(evidence.ProfileId, account, 0));
            evidence.MemoryBeforeDisplayHash = Hash(memory.SavedJson);
            // AccountId is a run identity, not an economic input; the explicit fixed state is stable across runs.
            evidence.FixedInputFingerprint = Hash("06A.ui-input.v1|Tokens=5000|Diamonds=0|Staff=[]|Items=[]|" +
                "Clock=" + evidence.FixedClockUtc + "|DisplayRandomSeed=" + evidence.DisplayRandomSeed +
                "|Catalog=" + evidence.CatalogInputFingerprint + "|Assets=" + evidence.SourceAssetsFingerprint);
            services.Own(QAUiOwnedKind.Resource, "owned_profile", "One UI memory profile", () =>
            {
                evidence.MemoryFinalHash = Hash(memory.SavedJson);
                evidence.StatePreserved = stableMemory != null && stableMemory == memory.SavedJson;
                memory = null; memoryReleased = true;
                if (prepared && !evidence.StatePreserved) throw new InvalidOperationException("UI lifecycle changed its fixed memory profile.");
            });

            root = new GameObject("QA owned token exchange " + services.SessionId, typeof(RectTransform));
            root.SetActive(false); root.hideFlags = HideFlags.HideAndDontSave;
            SceneManager.MoveGameObjectToScene(root, scene); Track(root);
            services.Own(QAUiOwnedKind.Resource, "owned_ui", "Owned original UI hierarchy", () =>
            {
                releasing = true; pendingEntrance = pendingClose = null;
                try
                {
                    if (view != null && fonts != null) TrackFontClones();
                    if (host != null) { evidence.PurchaseRequests = host.EditorOwnedRejectedPurchases; host.ReleaseEditorOwnedExchangePresentation(evidence.SessionId); }
                    else if (view != null && view.IsEditorOwnedPresentation) view.ReleaseEditorOwnedPresentation(evidence.SessionId);
                    if (view != null && view.EditorOwnedListenerCount != 0)
                        throw new InvalidOperationException("Owned production listeners remain after release.");
                    callbackRegistered = false;
                }
                finally
                {
                    if (root != null) Object.DestroyImmediate(root);
                    root = null; host = null; view = null; camera = null;
                }
            });
            var hostObject = new GameObject("Owned production projection host", typeof(RectTransform));
            hostObject.SetActive(false); hostObject.hideFlags = HideFlags.HideAndDontSave;
            hostObject.transform.SetParent(root.transform, false); Track(hostObject);
            host = hostObject.AddComponent<UIGacha>();
            host.ConfigureEditorOwnedExchangeHost(services.SessionId, root);
            var hostRect = (RectTransform)hostObject.transform;
            hostRect.anchorMin = Vector2.zero; hostRect.anchorMax = Vector2.one;
            hostRect.offsetMin = hostRect.offsetMax = Vector2.zero;
            view = Object.Instantiate(AssetDatabase.LoadAssetAtPath<TokenExchangeView>(PrefabPath), hostObject.transform, false);
            foreach (var transform in view.GetComponentsInChildren<Transform>(true))
            { transform.gameObject.hideFlags = HideFlags.HideAndDontSave; Track(transform.gameObject); }
            view.ConfigureEditorOwnedPresentation(services.SessionId, root);
            view.gameObject.SetActive(false);
            fonts.BindBeforeActivation(view.gameObject);
            TrackFontClones();
            services.Own(QAUiOwnedKind.Callback, "session_callbacks", "Owned view close/entrance callback references", () =>
            { pendingEntrance = pendingClose = null; });
            callbackRegistered = true;
            if (!host.BindEditorOwnedExchangePresentation(services.SessionId, view, memory, catalog.Items,
                Resources.Load<GachaEconomySettings>("GachaEconomySettings"), new FixedUiClock(),
                new System.Random(60601), ClosedFromProduction))
                throw new InvalidOperationException(view.ConfigurationError ?? "Owned production Bind failed.");
            if (!host.Economy.TryEnsureExchangeCatalog(null, out error) || !host.Economy.ExchangeCatalogReady || host.Economy.IsBusy)
                throw new InvalidOperationException(error ?? "Owned display initialization did not commit.");
            evidence.InitializeDisplaySaveAttempts = memory.SaveAttempts;
            evidence.InitializeDisplayCommits = memory.CommitCount;
            evidence.InitialDisplayedProducts = host.Economy.GetDisplayedProducts(GachaExchangeCategory.Mixed)
                .Select(product => product.Id + "|price=" + product.Price.ToString(CultureInfo.InvariantCulture) +
                    "|quantity=" + product.Quantity.ToString(CultureInfo.InvariantCulture)).ToList();
            stableMemory = memory.SavedJson;
            evidence.MemoryAfterDisplayHash = Hash(stableMemory);
            CreateRenderer(services);
            hostObject.SetActive(true); root.SetActive(true);
            prepared = evidence.Prepared = true;
            Observe("prepared", "Inactive owned configuration/fonts before activation; memory InitializeDisplay=" + memory.CommitCount);
        }

        public void RequestOpen(Action<QAUiSignal> observe)
        {
            RequirePrepared();
            if (observe == null || pendingEntrance != null || pendingClose != null || view.IsOpen)
                throw new InvalidOperationException("A clean owned closed state is required before entry.");
            evidence.OpenRequests++;
            if (evidence.OpenRequests > 2) throw new InvalidOperationException("Only entry and one reentry are admitted.");
            pendingEntrance = observe;
            if (!view.SetVisible(true)) throw new InvalidOperationException(view.ConfigurationError ?? "Production open failed.");
            Observe("open", "SetVisible(true); original TickPresentation pending completion");
        }

        public void Tick(float deltaSeconds)
        {
            if (!prepared || releasing) return;
            RequirePrepared();
            view.TickPresentation(Time.realtimeSinceStartup);
            if (pendingEntrance != null && view.IsOpen && view.gameObject.activeInHierarchy && !view.IsEntering)
            {
                evidence.DuplicateViews = root.GetComponentsInChildren<TokenExchangeView>(true).Length - 1;
                int listeners = view.EditorOwnedListenerCount;
                if (!view.EditorOwnedAuthoredPoseSettled || !view.EditorOwnedCloseInputReady || evidence.DuplicateViews != 0 || listeners != 9)
                    throw new InvalidOperationException("Production entrance completed with an invalid pose/input/instance/listener state.");
                if (evidence.EntranceObservations == 0) evidence.ListenerCountAtFirstOpen = listeners;
                else evidence.ListenerCountAtReentry = listeners;
                evidence.EntranceObservations++;
                Observe("entrance", "IsEntering=false; original authored pose; close input ready; one view; listeners=" + listeners);
                Action<QAUiSignal> callback = pendingEntrance; pendingEntrance = null;
                callback(QAUiSignal.EntranceObserved);
            }
            if (camera != null && Time.realtimeSinceStartup >= nextRender)
            { nextRender = Time.realtimeSinceStartup + .05f; camera.Render(); }
        }

        public void RequestClose(Action<QAUiSignal> observe)
        {
            RequirePrepared();
            if (observe == null || pendingEntrance != null || pendingClose != null || !view.IsOpen || view.IsEntering)
                throw new InvalidOperationException("A completed production entrance is required before close input.");
            evidence.CloseRequests++; pendingClose = observe;
            view.InvokeEditorOwnedCloseInput(evidence.SessionId);
            if (pendingClose != null) throw new InvalidOperationException("Original close input returned without the closed callback.");
        }

        void ClosedFromProduction()
        {
            if (releasing) return;
            evidence.CloseCallbacks++;
            if (pendingClose == null) throw new InvalidOperationException("Unexpected production close callback.");
            if (view.IsOpen || view.gameObject.activeInHierarchy || view.IsEntering || view.EditorOwnedCloseInputReady)
                throw new InvalidOperationException("Production close callback preceded inactive/input-blocked state.");
            evidence.ClosedObservations++;
            Observe("closed", "Original close button handler/callback; activeSelf=false, activeInHierarchy=false, input inactive");
            Action<QAUiSignal> callback = pendingClose; pendingClose = null;
            callback(QAUiSignal.ClosedObserved);
        }

        void CreateRenderer(QAUiSessionServices services)
        {
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.planeDistance = 10;
            var cameraObject = new GameObject("Owned UI preview camera");
            cameraObject.SetActive(false); cameraObject.hideFlags = HideFlags.HideAndDontSave;
            cameraObject.transform.SetParent(root.transform, false); Track(cameraObject);
            camera = cameraObject.AddComponent<Camera>(); camera.enabled = false; camera.scene = scene;
            camera.orthographic = true; camera.orthographicSize = 540;
            camera.transform.localPosition = new Vector3(0, 0, -100);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(55, 32, 27, 255);
            camera.cullingMask = 1 << 31;
            target = new RenderTexture(1920, 1080, 24) { hideFlags = HideFlags.HideAndDontSave, name = "QA owned token exchange render" };
            Track(target);
            services.Own(QAUiOwnedKind.Resource, "owned_render", "Owned preview render target", () =>
            { if (camera != null) camera.targetTexture = null; if (target != null) { target.Release(); Object.DestroyImmediate(target); } target = null; });
            target.Create(); camera.targetTexture = target; canvas.worldCamera = camera;
            foreach (var transform in root.GetComponentsInChildren<Transform>(true)) transform.gameObject.layer = 31;
            cameraObject.SetActive(true);
        }

        void RequirePrepared()
        {
            if (!prepared || releasing || lease != this || root == null || view == null || host == null || memory == null)
                throw new InvalidOperationException("The exact owned UI session is no longer active.");
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Owned non-Play observation cannot continue during a Play transition.");
        }

        void ReleaseLease()
        {
            releasing = true;
            bool assetsSame = assetHashes.All(pair => File.Exists(pair.Key) && FileHash(pair.Key) == pair.Value);
            evidence.SharedAssetsPreserved = assetsSame;
            if (ReferenceEquals(lease, this)) lease = null;
            if (!assetsSame) throw new InvalidOperationException("A protected shared asset changed during observation; no restore attempted.");
        }

        public QAUiTokenExchangeEvidence Snapshot()
        {
            evidence.OwnedObjectsRemaining = ownedObjects.Count(item => item != null) + (scene.IsValid() ? 1 : 0);
            evidence.SubscriptionsRemaining = view != null ? Math.Max(0, view.EditorOwnedListenerCount) : 0;
            evidence.CallbacksRemaining = (pendingEntrance == null ? 0 : 1) + (pendingClose == null ? 0 : 1) + (callbackRegistered ? 1 : 0);
            evidence.LeasesRemaining = ReferenceEquals(lease, this) ? 1 : 0;
            evidence.PurchaseRequests = host != null ? host.EditorOwnedRejectedPurchases : evidence.PurchaseRequests;
            evidence.CleanupConfirmed = releasing && evidence.OwnedObjectsRemaining == 0 &&
                evidence.SubscriptionsRemaining == 0 && evidence.CallbacksRemaining == 0 && evidence.LeasesRemaining == 0 &&
                fontsReleased && catalogReleased && memoryReleased && evidence.SharedAssetsPreserved;
            return evidence;
        }

        void Observe(string stage, string actual)
        {
            string detail = stage + ": " + actual;
            evidence.Observations.Add(detail);
            context.Record("ui.production." + stage, evidence.SessionId, "Original production state; owned resources only", actual);
        }

        void Track(Object item) { if (item != null) ownedObjects.Add(item); }
        void TrackFontClones()
        {
            var visited = new HashSet<TMP_FontAsset>();
            Action<TMP_FontAsset> collect = null;
            collect = font =>
            {
                if (font == null || !visited.Add(font)) return;
                if (EditorUtility.IsPersistent(font)) throw new InvalidOperationException("Shared font survived preactivation cloning.");
                Track(font); Track(font.material);
                foreach (var texture in font.atlasTextures ?? Array.Empty<Texture2D>()) Track(texture);
                foreach (var fallback in font.fallbackFontAssetTable ?? new List<TMP_FontAsset>()) collect(fallback);
                foreach (var weight in font.fontWeightTable ?? Array.Empty<TMP_FontWeightPair>())
                { collect(weight.regularTypeface); collect(weight.italicTypeface); }
            };
            foreach (var text in view.GetComponentsInChildren<TMP_Text>(true))
            { collect(text.font); if (text.fontSharedMaterial != null && !EditorUtility.IsPersistent(text.fontSharedMaterial)) Track(text.fontSharedMaterial); }
        }

        void CaptureAssets()
        {
            var roots = new List<string> { PrefabPath, "Assets/Resources/GachaEconomySettings.asset" };
            roots.AddRange(AssetDatabase.FindAssets("", new[] { "Assets/Resources/StaffData", "Assets/Resources/ItemData/GachaItemData" })
                .Select(AssetDatabase.GUIDToAssetPath).Where(path => !AssetDatabase.IsValidFolder(path)));
            foreach (var path in AssetDatabase.GetDependencies(roots.Where(File.Exists).ToArray(), true).Distinct())
                if (path.StartsWith("Assets/", StringComparison.Ordinal) && File.Exists(path)) assetHashes[path] = FileHash(path);
            evidence.SourceAssets = assetHashes.Select(pair => pair.Key + " | SHA256=" + pair.Value).OrderBy(value => value, StringComparer.Ordinal).ToArray();
            evidence.SourceAssetsFingerprint = Hash(string.Join("\n", evidence.SourceAssets));
        }
        static string Hash(string text)
        { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text ?? ""))).Replace("-", ""); }
        static string FileHash(string path)
        { using (var sha = SHA256.Create()) using (var stream = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""); }
    }
}
#endif
