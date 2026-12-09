#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Muks.MobileUI;
using Muks.DataBind;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace PandaRestaurant.Editor.QAMachine
{
    // One fixed three-case UI check, reusing the center/session and the 06C memory purchase fixture.
    // No PlayerLoop, pointer simulation, singleton replacement, asset writes, or server transport.
    public sealed class QAUiShopBoundary : IQAUiVerifiedProductionBoundary
    {
        const string Source = "Assets/Scenes/Stage1.unity";
        const string ShopPath = "Canvas Group/Main Canvas/Furniture UI";
        const string GoldPath = "Canvas Group/Main Canvas/RestaurantAdmin UI/Fade Group/Money UI";
        const string ButtonPath = ShopPath + "/Main/UI Preview/Buttons/Buy Button";
        const int Width = 1920, Height = 1080;
        readonly QAIterationContext context;
        readonly string output;
        readonly bool buttonOnly;
        readonly bool manualStopCheckpoint;
        readonly List<Case> cases = new List<Case>();
        readonly HashSet<Object> tracked = new HashSet<Object>();
        readonly Dictionary<string, string> assets = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly JArray results = new JArray(), lifecycle = new JArray(), removed = new JArray();
        static QAUiShopBoundary lease;
        Scene scene;
        Camera camera;
        GameObject cameraObject;
        RenderTexture target;
        StaffGachaOfflineFonts fonts;
        Action<QAUiSignal> opened;
        string sessionId;
        int index, phase, profilesCreated, profilesDisposed, injections, captures;
        bool prepared, releasing, assetsPreserved, fontsReleased, cleanupCompleted;
        double nextMoneyTick;
        JObject checkpoint, manualStopCheckpointEntryState;
        bool manualStopCheckpointReached, manualStopCheckpointWaiting, manualStopCheckpointContinueRequested,
            manualStopCheckpointReleasedToContinue, manualStopCheckpointCleanupWhileWaiting;
        string manualStopCheckpointEntryUtc, manualStopCheckpointExitUtc;
        public RenderTexture PreviewTexture => target;
        public bool IsManualStopCheckpointWaiting => manualStopCheckpointWaiting && !releasing;

        sealed class Case
        {
            public readonly object Owner = new object();
            public string Id;
            public GameObject Root;
            public UIFurniture View;
            public UIMoney Money;
            public Button Button;
            public UserInfo.EditorOwnedGoldState Gold;
            public QACore06PurchaseFixture Fixture;
            public bool Current = true, Released, MoneyBound, Opened, Closed;
            public JObject Evidence, FinalState;
            public readonly JArray Observations = new JArray(), Screenshots = new JArray();
        }

        public QAUiShopBoundary(QAIterationContext iteration, string outputDirectory, bool buttonOnlyCorrection = false,
            bool manualStopCheckpoint = false)
        {
            context = iteration ?? throw new ArgumentNullException(nameof(iteration));
            if (buttonOnlyCorrection && manualStopCheckpoint)
                throw new ArgumentException("The manual Stop checkpoint requires the normal purchase path.", nameof(manualStopCheckpoint));
            output = outputDirectory == null ? null : Path.GetFullPath(outputDirectory);
            buttonOnly = buttonOnlyCorrection;
            this.manualStopCheckpoint = manualStopCheckpoint;
        }
        public static QAUiScenarioPlan CreatePlan() => new QAUiScenarioPlan("UI.BASIC_SHOP.GOLD_TABLE01_01", true, 120,
            "06D-R1: fixed normal purchase + two independent display faults; explicit completion, never time alone", new[] {
                new QAUiDependency("owned_shop", QAUiDependencyOwnership.SessionOwned, true,
                    "Explicit fixed batch of fresh inactive authored Stage1 UI states (three normal batch, one button-only correction); exact 06C owned memory; isolated render resources"),
                new QAUiDependency("session_callbacks", QAUiDependencyOwnership.SessionOwned, true,
                    "Generation-scoped foundation callback; only the current owned batch can deliver completion"),
                new QAUiDependency("source_assets", QAUiDependencyOwnership.VerifiedReadOnly, true,
                    "Scene and direct rendering/catalog dependencies hashed; never save source or user scene") });

        public bool ValidatePreparedReadiness(out string reason)
        {
            reason = null;
            if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode)
                reason = "Existing interactive non-Play Editor required.";
            else if (lease != null) reason = "Another owned shop lifetime exists.";
            else if (!File.Exists(Source)) reason = "Authored Stage1 UI source is missing.";
            else if (output != null && !Directory.Exists(output)) reason = "Existing common report directory required.";
            return reason == null;
        }

        public void Prepare(QAUiSessionServices services)
        {
            if (!ValidatePreparedReadiness(out string reason)) throw new InvalidOperationException(reason);
            if (output == null) throw new InvalidOperationException("Common report directory required for actual preparation.");
            sessionId = services.SessionId; lease = this;
            services.Own(QAUiOwnedKind.Resource, "owned_shop", "Selected owned shop states, views, events, memory, fonts and render resources", ReleaseAll);
            services.Own(QAUiOwnedKind.Callback, "session_callbacks", "Owned batch completion callback", () => opened = null);
            Protect(Source); Protect(Source + ".meta");
            scene = EditorSceneManager.NewPreviewScene();
            fonts = new StaffGachaOfflineFonts();
            MakeRenderer();
            Scene source = default;
            try
            {
                source = EditorSceneManager.OpenPreviewScene(Source);
                Transform group = source.GetRootGameObjects().Single(item => item.name == "Canvas Group").transform;
                UIFurniture original = group.Find("Main Canvas/Furniture UI")?.GetComponent<UIFurniture>();
                Transform admin = group.Find("Main Canvas/RestaurantAdmin UI");
                if (original == null || admin?.Find("Fade Group/Money UI")?.GetComponent<UIMoney>() == null)
                    throw new InvalidOperationException("Exact serialized shop/Gold hierarchy is missing.");
                foreach (string id in buttonOnly ? new[] { "fault-button" } : new[] { "normal", "fault-gold", "fault-button" })
                    CopyCase(id, original, admin);
            }
            finally { if (source.IsValid()) EditorSceneManager.ClosePreviewScene(source); }
            // The whole source scene is closed before the first owned view can become active.
            prepared = true;
            Record("prepared", cases.Count + " independent post-settlement Gold=5100 states; source preview closed; no Skip/settlement rerun");
        }

        void CopyCase(string id, UIFurniture source, Transform admin)
        {
            var item = new Case { Id = id };
            cases.Add(item); // Register even partial construction for exception cleanup.
            item.Root = new GameObject("QA owned basic shop " + id, typeof(RectTransform));
            item.Root.SetActive(false); item.Root.hideFlags = HideFlags.HideAndDontSave;
            SceneManager.MoveGameObjectToScene(item.Root, scene); Track(item.Root);
            var canvas = item.Root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 10;
            var originalCanvas = source.GetComponent<Canvas>();
            canvas.additionalShaderChannels = originalCanvas.additionalShaderChannels;
            var scaler = item.Root.AddComponent<CanvasScaler>();
            EditorUtility.CopySerialized(source.GetComponent<CanvasScaler>(), scaler);
            if (scaler.referenceResolution != new Vector2(Width, Height))
                throw new InvalidOperationException("The authored 1920x1080 reference changed; do not silently choose another resolution.");
            GameObject shop = Object.Instantiate(source.gameObject, item.Root.transform, false);
            shop.name = source.name; shop.SetActive(false); Normalize((RectTransform)shop.transform);
            item.View = shop.GetComponent<UIFurniture>();
            GameObject moneyContainer = Object.Instantiate(admin.gameObject, item.Root.transform, false);
            moneyContainer.name = admin.name; moneyContainer.SetActive(false);
            Normalize((RectTransform)moneyContainer.transform);
            item.Money = moneyContainer.transform.Find("Fade Group/Money UI").GetComponent<UIMoney>();
            foreach (ButtonGetter getter in item.Root.GetComponentsInChildren<ButtonGetter>(true))
            { getter.BindEditorOwnedSuppression(item.Owner); getter.enabled = false; }
            KeepOnlyBranch(moneyContainer.transform, item.Money.transform);
            var effect = item.Money.transform.Find("Effect");
            if (effect != null) effect.gameObject.SetActive(false);
            // Only the authored Gold branch is mounted; administrative navigation/gameplay is outside this slice.
            foreach (Transform transform in item.Root.GetComponentsInChildren<Transform>(true))
            { transform.gameObject.layer = 31; transform.gameObject.hideFlags = HideFlags.HideAndDontSave; Track(transform.gameObject); }
            foreach (Canvas nested in item.Root.GetComponentsInChildren<Canvas>(true))
            { nested.renderMode = RenderMode.ScreenSpaceCamera; nested.worldCamera = camera; }
            SanitizeAndCapture(item.Root);
            fonts.BindBeforeActivation(item.Root);
            item.Gold = new UserInfo.EditorOwnedGoldState(5100, 5100);
            item.Fixture = new QACore06PurchaseFixture(item.Gold, item.View); profilesCreated++;
            if (item.Fixture.Product.BuyPrice != 500 || item.Fixture.Product.BuyScore != 0 || item.Fixture.Score != 0)
                throw new InvalidOperationException("06C post-settlement source/eligibility no longer matches; no data adjusted.");
            item.Money.BindEditorOwnedMoney(item.Owner, () => item.Current, item.Gold); item.MoneyBound = true;
            item.Money.InitializeEditorOwnedMoney(item.Owner);
            item.Fixture.PrepareShopUi(); // Original Init -> Preview.Init -> Button.AddListener, owned getters before access.
            // Production Init creates the one selected slot from its real prefab while this root is inactive.
            SanitizeAndCapture(item.Root, true);
            fonts.BindBeforeActivation(item.Root);
            TrackFonts(item.Root);
            item.Button = item.View.BuyButtonRect.GetComponent<Button>();
            if (item.Button == null || item.Button.onClick.GetPersistentEventCount() != 0)
                throw new InvalidOperationException("Expected original local buy button without persistent/external handlers.");
            for (Transform t = item.Money.transform; t != item.Root.transform; t = t.parent) t.gameObject.SetActive(true);
            item.Evidence = new JObject {
                ["Id"] = id, ["Injected"] = id != "normal", ["ScreenStatus"] = "NOT_RUN", ["ToolVerification"] = "NOT_RUN",
                ["InitialProductionState"] = item.Fixture.Capture(), ["Observations"] = item.Observations, ["Screenshots"] = item.Screenshots,
                ["GoldSource"] = GoldPath, ["ButtonSource"] = ButtonPath, ["TargetId"] = "TABLE01_01" };
            results.Add(item.Evidence);
        }

        static void KeepOnlyBranch(Transform root, Transform keep)
        {
            if (root == keep) return;
            foreach (Transform child in root.Cast<Transform>().ToArray())
                if (keep.IsChildOf(child)) KeepOnlyBranch(child, keep);
                else Object.DestroyImmediate(child.gameObject);
        }

        void SanitizeAndCapture(GameObject root, bool preparedClone = false)
        {
            foreach (MonoBehaviour component in root.GetComponentsInChildren<MonoBehaviour>(true).Reverse())
            {
                if (component == null) throw new InvalidOperationException("Source UI contains missing script.");
                Type type = component.GetType();
                bool safe = component is UIFurniture || component is UIFurniturePreview || component is UIMoney ||
                    component is UIButtonAndText || component is UI3LayerButton || component is ButtonPressEffect ||
                    component is ButtonGetter || component is UIFoodType || component is UIImageAndImage ||
                    component is UIImageAndText || component is UITextAndText ||
                    component is UIRestaurantAdminFoodTypeSlot ||
                    (type.Assembly == typeof(TextMeshProUGUI).Assembly && (component is TMP_Text || component is TMP_SubMeshUI)) ||
                    (type.Assembly == typeof(Image).Assembly && (component is Graphic || component is Mask || component is RectMask2D ||
                     component is CanvasScaler || component is GraphicRaycaster || component is Button || component is ScrollRect ||
                     component is Scrollbar || component is LayoutGroup || component is LayoutElement || component is ContentSizeFitter || component is AspectRatioFitter));
                if (!safe) { removed.Add(type.FullName + " @ " + Relative(component.transform, root.transform)); Object.DestroyImmediate(component); }
                else if (component is ButtonGetter getter && !getter.EditorOwnedSuppressed)
                    throw new InvalidOperationException("Unbound copied global DataBind component.");
            }
            foreach (Button button in root.GetComponentsInChildren<Button>(true))
                if (button.onClick.GetPersistentEventCount() != 0)
                    throw new InvalidOperationException("Unexpected persistent callback: " + button.name);
            foreach (ScrollRect scroll in root.GetComponentsInChildren<ScrollRect>(true))
            { scroll.onValueChanged = new ScrollRect.ScrollRectEvent(); scroll.enabled = false; }
            foreach (Scrollbar scrollbar in root.GetComponentsInChildren<Scrollbar>(true)) scrollbar.onValueChanged = new Scrollbar.ScrollEvent();
            foreach (Animator animator in root.GetComponentsInChildren<Animator>(true)) { animator.fireEvents = false; animator.enabled = false; }
            foreach (ParticleSystem particle in root.GetComponentsInChildren<ParticleSystem>(true))
            { var main = particle.main; main.playOnAwake = false; particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); }
            foreach (AudioSource sound in root.GetComponentsInChildren<AudioSource>(true)) { sound.playOnAwake = false; sound.enabled = false; }
            foreach (Component component in root.GetComponentsInChildren<Component>(true))
            {
                if (component == null) throw new InvalidOperationException("Missing copied component.");
                Track(component.gameObject); component.gameObject.layer = 31;
                using (var serialized = new SerializedObject(component))
                {
                    var property = serialized.GetIterator(); bool changed = false;
                    while (property.Next(true))
                    {
                        if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
                        Object reference = property.objectReferenceValue;
                        if (reference == null) continue;
                        if (reference == camera && camera != null && camera.gameObject.scene == scene) continue;
                        if (EditorUtility.IsPersistent(reference))
                        {
                            string path = AssetDatabase.GetAssetPath(reference); Protect(path);
                            // The production slot prefab is the only instantiated asset in Init; include its direct dependencies.
                            if (!preparedClone && reference is UIRestaurantAdminFoodTypeSlot)
                                foreach (string dependency in AssetDatabase.GetDependencies(path, true)) Protect(dependency);
                            continue;
                        }
                        Transform t = reference is GameObject go ? go.transform : (reference as Component)?.transform;
                        if (t == null || t == root.transform || t.IsChildOf(root.transform)) continue;
                        property.objectReferenceValue = null; changed = true;
                    }
                    if (changed) serialized.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        public void RequestOpen(Action<QAUiSignal> observe)
        {
            RequireCurrent();
            if (observe == null || opened != null || phase != 0) throw new InvalidOperationException("Only one fixed batch is allowed.");
            opened = observe; Open(cases[0]); phase = 1;
        }
        void Open(Case item)
        {
            item.Root.SetActive(true);
            item.Money.ObserveEditorOwnedEnable(item.Owner); // Actual OnEnable binding; no QA text assignment.
            item.View.Show(); item.Opened = true;
            if (item.View.VisibleState != VisibleState.Appeared || !item.View.gameObject.activeInHierarchy)
                throw new InvalidOperationException("Production entrance completion was not observed.");
            Record(item.Id + ".open", "Original Show and completion, selected TABLE01_01; owned synchronous scale scheduler");
        }

        public void Tick(float deltaSeconds)
        {
            if (!prepared || releasing || opened == null) return;
            RequireCurrent();
            Case item = cases[index];
            // The foundation checks cancellation and the unchanged deadline before this pump.
            // A GUI continuation request cannot advance production before those checks.
            if (manualStopCheckpointWaiting)
            {
                if (!manualStopCheckpointContinueRequested) return;
                manualStopCheckpointContinueRequested = false;
                manualStopCheckpointWaiting = false;
                manualStopCheckpointReleasedToContinue = true;
                manualStopCheckpointExitUtc = DateTime.UtcNow.ToString("O");
                Record("manual-stop-checkpoint.released", "Explicit QA continuation through the original CompleteCase path after the session deadline check; no deadline reset.");
                CompleteCase(item);
                return;
            }
            if (phase == 1)
            {
                Layout(item);
                var before = Observe(item, "before", true); item.Observations.Add(before);
                if (item.Id == "normal")
                {
                    Capture(item, "normal-before");
                    if ((string)before["Status"] != "PASS")
                    { item.Evidence["ScreenStatus"] = "FAIL"; item.Evidence["ToolVerification"] = "INCONCLUSIVE"; CompleteCase(item); return; }
                    if (!item.Button.IsActive() || !item.Button.IsInteractable()) throw new InvalidOperationException("Actual buy input is not ready.");
                    item.Button.onClick.Invoke(); // Actual serialized Button's runtime listeners, not fixture.Buy or private handler call.
                    item.Evidence["AfterButtonState"] = item.Fixture.Capture();
                    checkpoint = item.Fixture.SaveCheckpoint(); item.Evidence["SaveCheckpoint"] = checkpoint;
                    nextMoneyTick = EditorApplication.timeSinceStartup; phase = 2;
                    Record("normal.button", "Button.onClick.Invoke -> Preview.OnBuyButtonClicked -> UIFurniture.OnBuyButtonClicked -> BuyFurniture; explicit two-row checkpoint");
                }
                else
                {
                    if ((string)before["Status"] != "PASS")
                    { item.Evidence["ScreenStatus"] = "FAIL"; item.Evidence["ToolVerification"] = "INCONCLUSIVE"; Capture(item, item.Id); CompleteCase(item); return; }
                    var stable = item.Fixture.Capture();
                    if (item.Id == "fault-gold") item.Money.EditorOwnedMoneyText.text = "0";
                    else
                    {
                        // Unity missing-component wrappers compare equal to null but are not CLR null.
                        var group = item.Button.GetComponent<CanvasGroup>();
                        if (group == null) group = item.Button.gameObject.AddComponent<CanvasGroup>();
                        group.alpha = 0;
                    }
                    injections++;
                    Layout(item);
                    var fault = Observe(item, "injected", true); item.Observations.Add(fault);
                    Capture(item, item.Id);
                    bool unchanged = JToken.DeepEquals(stable, item.Fixture.Capture());
                    bool detected = item.Id == "fault-gold" ? (string)fault["GoldRule"] == "FAIL" && (string)fault["ButtonRule"] == "PASS"
                        : (string)fault["GoldRule"] == "PASS" && (string)fault["ButtonRule"] == "FAIL";
                    item.Evidence["ScreenStatus"] = fault["Status"].DeepClone();
                    item.Evidence["ToolVerification"] = detected && unchanged ? "PASS" : "FAIL";
                    item.Evidence["ProductionStateUnchangedByInjection"] = unchanged;
                    item.Evidence["Injection"] = item.Id == "fault-gold" ? "Owned Gold TMP text=0 only" : "Owned actual Buy Button CanvasGroup.alpha=0 only";
                    CompleteCase(item);
                }
            }
            else if (phase == 2 && EditorApplication.timeSinceStartup >= nextMoneyTick)
            {
                nextMoneyTick = EditorApplication.timeSinceStartup + .02;
                bool finished = item.Money.TickEditorOwnedMoney(item.Owner);
                if (!finished) return;
                Layout(item); var after = Observe(item, "after-purchase", false); item.Observations.Add(after);
                Capture(item, "normal-after");
                var state = item.Fixture.Capture();
                bool production = (long)state["gold"] == 4600 && (int)state["acceptedPurchases"] == 1 &&
                    (int)state["uiButtonRequests"] == 1 && (string)checkpoint["status"] == "CONFIRMED" &&
                    item.Money.EditorOwnedMoneyNotifications == 1;
                item.Evidence["ProductionPurchaseAndCheckpoint"] = production;
                item.Evidence["GoldAnimationCompleted"] = !item.Money.EditorOwnedMoneyPending;
                item.Evidence["GoldChangeNotifications"] = item.Money.EditorOwnedMoneyNotifications;
                item.Evidence["ScreenStatus"] = after["Status"].DeepClone();
                item.Evidence["ToolVerification"] = production && (string)after["Status"] == "PASS" ? "PASS" : "FAIL";
                if (manualStopCheckpoint && production && (string)after["Status"] == "PASS")
                {
                    manualStopCheckpointReached = manualStopCheckpointWaiting = true;
                    manualStopCheckpointEntryUtc = DateTime.UtcNow.ToString("O");
                    manualStopCheckpointEntryState = (JObject)state.DeepClone();
                    phase = 5;
                    Record("manual-stop-checkpoint.entered", "Explicit QA checkpoint after normal production purchase, confirmed checkpoint and display verification; next fault case has not opened. Existing session timeout is unchanged.");
                    return;
                }
                CompleteCase(item);
            }
        }

        public bool ReleaseManualStopCheckpoint()
        {
            RequireCurrent();
            if (!manualStopCheckpointWaiting) return false;
            if (phase != 5 || index != 0 || cases[index].Id != "normal" || opened == null)
                throw new InvalidOperationException("The owned manual Stop checkpoint is not at its admitted boundary.");
            if (manualStopCheckpointContinueRequested) return false;
            manualStopCheckpointContinueRequested = true;
            return true;
        }

        void CompleteCase(Case item)
        {
            if (index < cases.Count - 1) { Close(item); ReleaseCase(item); index++; Open(cases[index]); phase = 1; }
            else { phase = 3; var callback = opened; opened = null; callback(QAUiSignal.EntranceObserved); }
        }
        public void RequestClose(Action<QAUiSignal> observe)
        {
            RequireCurrent();
            if (phase != 3 || opened != null || observe == null) throw new InvalidOperationException("Fixed three-case completion required.");
            Close(cases[cases.Count - 1]); phase = 4; observe(QAUiSignal.ClosedObserved);
        }
        void Close(Case item)
        {
            if (!item.Opened || item.Closed || item.View == null) return;
            item.View.Hide();
            if (item.View.VisibleState != VisibleState.Disappeared || item.View.gameObject.activeInHierarchy)
                throw new InvalidOperationException("Original Hide did not finish inactive.");
            item.Closed = true; item.Root.SetActive(false);
            Record(item.Id + ".closed", "Original Hide/CompleteHide; inactive view; administrative return deliberately outside owned slice");
        }

        JObject Observe(Case item, string stage, bool requireButton)
        {
            // Independent oracle: confirmed owned amount and the existing <100000 N0 format contract.
            long amount = item.Gold.Money;
            if (amount < 0 || amount >= 100000) throw new InvalidOperationException("This selected display contract does not cover abbreviated amounts.");
            string expected = amount.ToString("N0", CultureInfo.CurrentCulture);
            string actual = item.Money.EditorOwnedMoneyText.text;
            JObject goldVisible = Visibility(item.Money.EditorOwnedMoneyText.rectTransform, item.Money.EditorOwnedMoneyText);
            JObject buttonVisible = Visibility(item.View.BuyButtonRect, item.Button.targetGraphic);
            bool gold = expected == actual && (bool)goldVisible["Visible"];
            bool button = !requireButton || ((bool)buttonVisible["Visible"] && item.Button.IsInteractable());
            return new JObject {
                ["Stage"] = stage, ["Utc"] = DateTime.UtcNow.ToString("O"), ["ConfirmedGold"] = amount,
                ["ExpectedGoldText"] = expected, ["ActualGoldText"] = actual, ["Format"] = "N0 below 100000", ["Culture"] = CultureInfo.CurrentCulture.Name,
                ["GoldRule"] = gold ? "PASS" : "FAIL", ["GoldVisibility"] = goldVisible,
                ["ButtonRequired"] = requireButton, ["ButtonRule"] = !requireButton ? "NOT_REQUIRED_AFTER_PURCHASE" : button ? "PASS" : "FAIL",
                ["ButtonVisibility"] = buttonVisible, ["ButtonInteractable"] = item.Button.IsInteractable(),
                ["Status"] = gold && button ? "PASS" : "FAIL" };
        }

        JObject Visibility(RectTransform rect, Graphic graphic)
        {
            var reasons = new JArray(); var groups = new JArray(); var clipping = new JArray();
            if (!rect.gameObject.activeInHierarchy) reasons.Add("inactive hierarchy");
            if (graphic == null || !graphic.isActiveAndEnabled) reasons.Add("graphic disabled/missing");
            Canvas canvas = graphic?.canvas;
            if (canvas == null || !canvas.isActiveAndEnabled || canvas.rootCanvas.worldCamera != camera || camera.targetTexture != target)
                reasons.Add("canvas/camera/target mismatch");
            if ((camera.cullingMask & (1 << rect.gameObject.layer)) == 0) reasons.Add("camera layer excluded");
            float alpha = graphic == null ? 0 : graphic.color.a * graphic.canvasRenderer.GetAlpha();
            bool ignore = false;
            for (Transform t = rect; t != null && !ignore; t = t.parent)
            {
                foreach (CanvasGroup group in t.GetComponents<CanvasGroup>())
                {
                    if (!group.isActiveAndEnabled) continue;
                    alpha *= group.alpha; groups.Add(new JObject { ["Name"] = t.name, ["Alpha"] = group.alpha, ["IgnoreParentGroups"] = group.ignoreParentGroups });
                    if (group.ignoreParentGroups) ignore = true;
                }
            }
            if (alpha <= .01f) reasons.Add("effective alpha <= 0.01");
            Rect bounds = ScreenRect(rect, out bool positiveDepth);
            var viewport = new Rect(0, 0, Width, Height);
            if (!positiveDepth || bounds.width < 1 || bounds.height < 1 || !Contains(viewport, bounds)) reasons.Add("outside viewport/zero size/behind camera");
            for (Transform t = rect.parent; t != null; t = t.parent)
            {
                var mask2D = t.GetComponent<RectMask2D>(); var mask = t.GetComponent<Mask>();
                if ((mask2D != null && mask2D.isActiveAndEnabled) || (mask != null && mask.isActiveAndEnabled))
                {
                    Rect clip = ScreenRect((RectTransform)t, out bool front);
                    bool contained = front && Contains(clip, bounds);
                    clipping.Add(new JObject { ["Name"] = t.name, ["Type"] = mask2D != null ? "RectMask2D" : "Mask rectangle only", ["FullyInside"] = contained, ["Bounds"] = RectJson(clip) });
                    if (!contained) reasons.Add("clipped by " + t.name);
                }
            }
            if (graphic != null && graphic.canvasRenderer.cull) reasons.Add("CanvasRenderer culled");
            return new JObject { ["Visible"] = reasons.Count == 0, ["Active"] = rect.gameObject.activeInHierarchy,
                ["Bounds"] = RectJson(bounds), ["Viewport"] = RectJson(viewport), ["EffectiveAlpha"] = alpha,
                ["Canvas"] = canvas?.name, ["Camera"] = camera.name, ["CanvasGroups"] = groups, ["Clipping"] = clipping, ["Reasons"] = reasons,
                ["Scope"] = "Actual graphic/ancestor alpha, enabled canvas, owned camera/layer/viewport and rectangular clip; no arbitrary pixel occlusion or pointer hit claim" };
        }
        Rect ScreenRect(RectTransform rect, out bool positiveDepth)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            var points = corners.Select(camera.WorldToScreenPoint).ToArray(); positiveDepth = points.All(p => p.z > 0);
            return Rect.MinMaxRect(points.Min(p => p.x), points.Min(p => p.y), points.Max(p => p.x), points.Max(p => p.y));
        }
        static bool Contains(Rect outer, Rect inner) => inner.xMin >= outer.xMin - .5f && inner.yMin >= outer.yMin - .5f && inner.xMax <= outer.xMax + .5f && inner.yMax <= outer.yMax + .5f;
        static JObject RectJson(Rect r) => new JObject { ["X"] = r.x, ["Y"] = r.y, ["Width"] = r.width, ["Height"] = r.height };

        void MakeRenderer()
        {
            cameraObject = new GameObject("QA owned basic shop camera"); cameraObject.hideFlags = HideFlags.HideAndDontSave;
            SceneManager.MoveGameObjectToScene(cameraObject, scene); Track(cameraObject);
            camera = cameraObject.AddComponent<Camera>(); camera.enabled = false; camera.scene = scene;
            camera.orthographic = true; camera.orthographicSize = Height / 2f; camera.transform.position = new Vector3(0, 0, -100);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(55, 32, 27, 255); camera.cullingMask = 1 << 31;
            target = new RenderTexture(Width, Height, 24) { hideFlags = HideFlags.HideAndDontSave, name = "Owned actual basic shop render" };
            Track(target); target.Create(); camera.targetTexture = target;
        }
        void Layout(Case item)
        {
            Canvas.ForceUpdateCanvases();
            foreach (RectTransform rect in item.Root.GetComponentsInChildren<RectTransform>(false).Reverse())
                if (rect.GetComponent<LayoutGroup>() != null) LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
            foreach (TMP_Text text in item.Root.GetComponentsInChildren<TMP_Text>(false)) text.ForceMeshUpdate();
            Canvas.ForceUpdateCanvases(); camera.Render();
        }
        void Capture(Case item, string name)
        {
            if (item.Screenshots.Any(s => (string)s["Stage"] == name)) throw new InvalidOperationException("Duplicate stage capture disallowed.");
            string relative = "ui-screens/" + name + ".png";
            string path = Path.Combine(output, relative); Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (File.Exists(path)) throw new InvalidOperationException("Never overwrite existing capture.");
            camera.Render(); var previous = RenderTexture.active; Texture2D pixels = null;
            try
            {
                RenderTexture.active = target; pixels = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0); pixels.Apply(); File.WriteAllBytes(path, pixels.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; if (pixels != null) Object.DestroyImmediate(pixels); }
            captures++; item.Screenshots.Add(new JObject { ["Stage"] = name, ["Path"] = relative, ["Sha256"] = FileHash(path), ["Width"] = Width, ["Height"] = Height, ["Utc"] = DateTime.UtcNow.ToString("O"), ["Method"] = "Actual Unity Camera.Render/RenderTexture.ReadPixels; no synthesized image" });
        }

        void ReleaseCase(Case item)
        {
            if (item.Released) return;
            var errors = new List<string>();
            try { Close(item); } catch (Exception ex) { errors.Add("hide: " + ex.Message); }
            item.Current = false;
            try { if (item.MoneyBound && item.Money != null) item.Money.CloseEditorOwnedMoney(item.Owner); } catch (Exception ex) { errors.Add("money: " + ex.Message); }
            try
            {
                if (item.Fixture != null) { item.Fixture.Dispose(); item.FinalState = item.Fixture.Capture(); profilesDisposed++; }
            }
            catch (Exception ex) { errors.Add("fixture: " + ex.Message); }
            item.Gold?.Close();
            if (item.Root != null) Object.DestroyImmediate(item.Root);
            item.Released = true;
            if (item.Evidence != null) { item.Evidence["FinalProductionState"] = item.FinalState; item.Evidence["Closed"] = item.Closed; item.Evidence["CleanupErrors"] = new JArray(errors); }
            if (errors.Count != 0) throw new InvalidOperationException(string.Join("; ", errors));
        }
        void ReleaseAll()
        {
            releasing = true;
            manualStopCheckpointContinueRequested = false;
            if (manualStopCheckpointWaiting)
            {
                manualStopCheckpointCleanupWhileWaiting = true;
                manualStopCheckpointWaiting = false;
                manualStopCheckpointExitUtc = DateTime.UtcNow.ToString("O");
            }
            opened = null; var errors = new List<string>();
            foreach (Case item in cases) try { ReleaseCase(item); } catch (Exception ex) { errors.Add(ex.Message); }
            try { fonts?.Dispose(); fontsReleased = true; } catch (Exception ex) { errors.Add(ex.Message); }
            if (camera != null) camera.targetTexture = null;
            if (target != null) { target.Release(); Object.DestroyImmediate(target); }
            if (cameraObject != null) Object.DestroyImmediate(cameraObject);
            if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
            assetsPreserved = assets.All(pair => File.Exists(pair.Key) && FileHash(pair.Key) == pair.Value);
            if (!assetsPreserved) errors.Add("Shared source asset changed; no automatic restoration attempted.");
            if (ReferenceEquals(lease, this)) lease = null;
            cleanupCompleted = errors.Count == 0;
            if (errors.Count != 0) throw new InvalidOperationException(string.Join("; ", errors));
        }
        void RequireCurrent()
        {
            if (!prepared || releasing || lease != this || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Owned non-Play shop session is not current.");
        }
        public JObject Snapshot()
        {
            var states = cases.Select(c => c.FinalState ?? c.Fixture?.Capture()).Where(x => x != null).ToArray();
            int remaining = tracked.Count(x => x != null) + (scene.IsValid() ? 1 : 0);
            bool cleaned = releasing && cleanupCompleted && remaining == 0 && profilesCreated == profilesDisposed && fontsReleased && lease != this;
            string checks = results.Count == (buttonOnly ? 1 : 3) && results.All(x => (string)x["ToolVerification"] == "PASS") && captures == (buttonOnly ? 1 : 4) ? "PASS"
                : results.Any(x => (string)x["ToolVerification"] == "FAIL" || ((bool?)x["Injected"] == false && (string)x["ScreenStatus"] == "FAIL")) ? "FAIL" : "INCONCLUSIVE";
            return new JObject {
                ["Schema"] = "06D.basic-shop.v1", ["Purpose"] = buttonOnly ? "Affected button fault selfcheck only; one state, zero purchases; earlier normal and Gold results stay in their original report" : "Two actual production display rules, one normal purchase, two owned fault selfchecks",
                ["SelectedCases"] = new JArray(buttonOnly ? new[] { "fault-button" } : new[] { "normal", "fault-gold", "fault-button" }),
                ["CorrectionOnly"] = buttonOnly,
                ["ManualStopCheckpoint"] = new JObject {
                    ["Enabled"] = manualStopCheckpoint, ["Reached"] = manualStopCheckpointReached,
                    ["Waiting"] = IsManualStopCheckpointWaiting,
                    ["ContinueRequested"] = manualStopCheckpointContinueRequested,
                    ["ReleasedToContinue"] = manualStopCheckpointReleasedToContinue,
                    ["CleanupWhileWaiting"] = manualStopCheckpointCleanupWhileWaiting,
                    ["EntryUtc"] = manualStopCheckpointEntryUtc, ["ExitUtc"] = manualStopCheckpointExitUtc,
                    ["Boundary"] = "After normal purchase/checkpoint/display completion; before next fault case opens",
                    ["EntryProductionState"] = manualStopCheckpointEntryState?.DeepClone() ?? JValue.CreateNull(),
                    ["CheckpointStatus"] = checkpoint?["status"]?.DeepClone() ?? JValue.CreateNull(),
                    ["ConfirmedSaveRows"] = checkpoint == null ? 0 : (int)checkpoint["confirmed"],
                    ["NextFaultCaseStarted"] = cases.Any(c => c.Id != "normal" && c.Opened),
                    ["FaultInjections"] = injections,
                    ["OutcomeAuthority"] = "SessionSnapshot distinguishes cancellation, completion and timeout; cleanup while held is not by itself a successful Stop." },
                ["SessionId"] = sessionId, ["Checks"] = checks, ["CleanupConfirmed"] = cleaned,
                ["InitialState"] = (buttonOnly ? "One correction" : "Three independent") + " 06C post-settlement states: Gold=5100, positive counters=5100, empty owned furniture; no Skip/settlement execution",
                ["InputMethod"] = buttonOnly ? "Non-Play original Show and required pre-purchase button observation; no button event or purchase in this correction" : "Non-Play original Button.onClick.Invoke -> Preview -> UIFurniture purchase; not physical pointer, not fixture.Buy/private handler direct call",
                ["SaveContent"] = checkpoint == null ? (buttonOnly ? "NOT_APPLICABLE_CORRECTION_NO_PURCHASE" : "NOT_RUN") : (string)checkpoint["status"],
                ["ScreenVerification"] = captures == (buttonOnly ? 1 : 4) ? "ACTUAL_RENDER_CAPTURED; human visual review recorded separately" : "INCOMPLETE",
                ["Resolution"] = "1920x1080, authored CanvasScaler reference; one viewport",
                ["SourceScene"] = Source, ["GoldPath"] = GoldPath, ["ButtonPath"] = ButtonPath,
                ["ProductionScheduling"] = buttonOnly ? "Original show/hide completion with owned synchronous scale scheduler; actual UIMoney.OnEnable; no purchase/numeric animation in button-only correction"
                    : "Original show/hide completion with owned synchronous scale scheduler; original UIMoney.AddMoneyAnime IEnumerator manually pumped at >=0.02s to exhaustion; no PlayerLoop/tween/particle coverage",
                ["Cases"] = results.DeepClone(), ["Lifecycle"] = lifecycle.DeepClone(), ["SharedAssetsPreserved"] = assetsPreserved,
                ["SourceAssets"] = new JArray(assets.Select(p => new JObject { ["Path"] = p.Key, ["Sha256"] = p.Value })),
                ["RemovedFromDisposableCopies"] = removed.DeepClone(),
                ["Counts"] = new JObject { ["ProfilesCreated"] = profilesCreated, ["ProfilesDisposed"] = profilesDisposed,
                    ["PurchaseRequests"] = states.Sum(s => (int)s["purchaseAttempts"]), ["Acquisitions"] = states.Sum(s => (int)s["acceptedPurchases"]),
                    ["SaveRequests"] = states.Sum(s => (int)s["saveRequests"]), ["ConfirmedWrites"] = checkpoint == null ? 0 : (int)checkpoint["confirmed"],
                    ["FaultInjections"] = injections, ["RenderCaptures"] = captures, ["PlaySessions"] = 0, ["EditorLaunches"] = 0,
                    ["OwnedObjectsRemaining"] = remaining, ["SubscriptionsRemaining"] = cleaned ? 0 : cases.Count(c => !c.Released),
                    ["CallbacksRemaining"] = opened == null ? 0 : 1, ["LeasesRemaining"] = lease == this ? 1 : 0 },
                ["Limitations"] = "Only Gold and required pre-purchase TABLE01_01 button; selected slot/admin Gold branch; no pointer hits, arbitrary occlusion, full shop navigation, rating/ownership/next-product UI, PlayerLoop timing or browser review. Intentional screen FAIL is not a game defect."
            };
        }
        void Record(string step, string detail) { lifecycle.Add(new JObject { ["Step"] = step, ["Detail"] = detail, ["Utc"] = DateTime.UtcNow.ToString("O") }); context.Record("ui.shop." + step, sessionId, "Owned actual production UI", detail); }
        static void Normalize(RectTransform rect) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.pivot = new Vector2(.5f, .5f); rect.offsetMin = rect.offsetMax = Vector2.zero; rect.localScale = Vector3.one; }
        static string Relative(Transform t, Transform root) { var parts = new List<string>(); while (t != null && t != root) { parts.Add(t.name); t = t.parent; } parts.Reverse(); return string.Join("/", parts); }
        void Protect(string path) { if (!string.IsNullOrEmpty(path) && path.StartsWith("Assets/", StringComparison.Ordinal) && File.Exists(path) && !assets.ContainsKey(path)) assets[path] = FileHash(path); }
        static string FileHash(string path) { using (var sha = SHA256.Create()) using (var stream = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", ""); }
        void Track(Object obj) { if (obj != null) tracked.Add(obj); }
        void TrackFonts(GameObject root)
        {
            var seen = new HashSet<TMP_FontAsset>(); Action<TMP_FontAsset> collect = null;
            collect = font => { if (font == null || !seen.Add(font)) return; if (EditorUtility.IsPersistent(font)) throw new InvalidOperationException("Shared font survived cloning."); Track(font); Track(font.material); foreach (var texture in font.atlasTextures ?? Array.Empty<Texture2D>()) Track(texture); foreach (var f in font.fallbackFontAssetTable ?? new List<TMP_FontAsset>()) collect(f); foreach (var w in font.fontWeightTable ?? Array.Empty<TMP_FontWeightPair>()) { collect(w.regularTypeface); collect(w.italicTypeface); } };
            foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true)) { collect(text.font); if (text.fontSharedMaterial != null && !EditorUtility.IsPersistent(text.fontSharedMaterial)) Track(text.fontSharedMaterial); }
        }
    }
}
#endif
