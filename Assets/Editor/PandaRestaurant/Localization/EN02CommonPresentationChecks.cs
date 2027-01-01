#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Bounded checks of the production text setters on authored UI, without opening a gameplay Scene.
public static class EN02CommonPresentationChecks
{
    [Serializable] public sealed class Report
    {
        public int cases, measuredLabels, missingEnglish, koreanFallback, glyphFailures, overflow, clipping, maskClipping, backendOperationRows;
        public bool localeRefresh, inactiveRefresh, dataReuse, koreanRestore, callbacksUnchanged;
        public readonly List<Binding> bindings = new List<Binding>();
        public readonly List<Problem> problems = new List<Problem>();
        public readonly List<string> captures = new List<string>();
        public string limitation = "Actual saved passive UI plus production text setters. No Show/tween, Init, Play, account, ad, payment, inquiry submission, or server access. Does not establish integrated gameplay or Android behavior.";
    }
    [Serializable] public sealed class Binding
    {
        public string target, source, localId, modelId, key, layoutStatus = "passed";
        public float smallestFont = float.MaxValue;
        public readonly List<string> measuredAt = new List<string>();
    }
    [Serializable] public sealed class Problem
    {
        public string key, target, reason, text, resolution;
        public float fontSize, minimum, maximum;
        public Vector2 area, ink;
    }
    sealed class Entry { public string key, korean; }
    static readonly Dictionary<TMP_Text, long> TargetIds = new Dictionary<TMP_Text, long>();
    const string Stage = "Assets/Scenes/Stage1.unity";
    const string Popup = "Assets/Resources/UI/UIPopup.prefab";
    const string Toast = "Assets/Resources/UI/UITimeDisplay.prefab";
    const string Inquiry = "Assets/Prefabs/UI/UserReport UI .prefab";

    public static Report Run(string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        var report = new Report();
        TargetIds.Clear();
        var entries = new Dictionary<string, Entry>();
        var input = JObject.Parse(File.ReadAllText("Assets/Editor/PandaRestaurant/Localization/EN02VerificationInputs.json"));
        foreach (var item in input["templates"] ?? new JArray())
        {
            string key = (string)item["key"], korean = (string)item["korean"];
            if (!string.IsNullOrEmpty(key) && korean != null) entries[key] = new Entry { key = key, korean = korean };
        }
        var scene = EditorSceneManager.NewPreviewScene();
        var layouts = new List<EN02SerializedLayout>();
        try
        {
            var host = new GameObject("EN02 common passive UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            SceneManager.MoveGameObjectToScene(host, scene);
            var cameraObject = new GameObject("EN02 common camera", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            var camera = cameraObject.GetComponent<Camera>(); camera.scene = scene;
            camera.orthographic = true; camera.transform.position = new Vector3(0, 0, -100);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.18f, .16f, .13f);
            camera.nearClipPlane = .1f; camera.farClipPlane = 2000;
            var canvas = host.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera; canvas.planeDistance = 1;
            var scaler = host.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .2f;
            using (PandaLocale.BeginPreview("en", new PandaLocale.MemoryPreferenceStore()))
            {
                var popup = Build(Popup, "Assets/Scripts/UI/PopupUI/UIPopup.cs", host.transform, typeof(UIPopup)); layouts.Add(popup);
                var ad = Build(Stage, "Assets/Scripts/UI/Ad/UIAdPopup.cs", host.transform, typeof(UIAdPopup)); layouts.Add(ad);
                var toast = Build(Toast, "Assets/Scripts/UI/UITimeDisplay.cs", host.transform, typeof(UITimeDisplay)); layouts.Add(toast);
                var inquiry = Build(Inquiry, "Assets/Scripts/UI/UserReportUI/UIUserReport.cs", host.transform, typeof(UIUserReport)); layouts.Add(inquiry);
                var floorLock = Build(Stage, "Assets/Scripts/UI/층잠금/UIFloorLock.cs", host.transform, typeof(UIFloorLock)); layouts.Add(floorLock);
                var popupView = popup.Objects.Values.OfType<UIPopup>().Single();
                var adView = ad.Objects.Values.OfType<UIAdPopup>().Single();
                var toastView = toast.Objects.Values.OfType<UITimeDisplay>().Single();
                var inquiryView = inquiry.Objects.Values.OfType<UIUserReport>().Single();
                var floorLockView = floorLock.Objects.Values.OfType<UIFloorLock>().Single();
                var popupTitle = Field<TMP_Text>(popupView, "_titleText");
                var popupBody = Field<TMP_Text>(popupView, "_descriptionText");
                var adBody = Field<TMP_Text>(adView, "_text");
                var toastBody = Field<TMP_Text>(toastView, "_text");
                var inquiryBody = Field<TMP_Text>(inquiryView, "_statusText");
                int callbackCount = 0;
                popupView.SetButton1("확인", () => callbackCount++);
                popupView.SetButton2("취소", () => callbackCount++);
                foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(1024, 768) })
                {
                    var texture = new RenderTexture(size.x, size.y, 24); texture.Create(); camera.targetTexture = texture;
                    camera.orthographicSize = size.y / 2f;
                    typeof(CanvasScaler).GetMethod("Handle", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(scaler, null);
                    try
                    {
                        foreach (var layout in layouts) layout.RefreshViewport();
                        ActivateOnly(layouts, popup);
                        foreach (var entry in entries.Values.Where(e => e.key.StartsWith("source.popup.", StringComparison.Ordinal)))
                        {
                            TMP_Text target;
                            if (entry.key.StartsWith("source.popup.title.")) { popupView.SetLocalizedText(entry.korean, "다시 시도해 주세요."); target = popupTitle; }
                            else if (entry.key.StartsWith("source.popup.body.")) { popupView.SetLocalizedText("네트워크 에러", entry.korean); target = popupBody; }
                            else { popupView.SetButton1(entry.korean, () => callbackCount++); target = Field<UIButtonAndText>(popupView, "_button1").Text; }
                            Measure(target, entry.key, Popup, size, report);
                        }
                        VerifyBackendFormats(popupView, popupTitle, popupBody, entries.Values, size, report);
                        popupView.SetLocalizedText(UIPopup.SessionExpiredTitle, UIPopup.SessionExpiredDescription);
                        Capture(camera, texture, outputDirectory, "common-popup", size, report);
                        ActivateOnly(layouts, ad);
                        foreach (var entry in entries.Values.Where(e => e.key.StartsWith("ad.body.") || e.key.StartsWith("source.ad.body.")))
                        {
                            object[] args = entry.key == "ad.body.diamonds" ? new object[] { UIPaymentAdSlot.DiamondRewardAmount, "#D3473F" }
                                : entry.key.StartsWith("ad.body.") ? new object[] { "#D3473F" } : Array.Empty<object>();
                            adView.SetLocalizedPresentation(entry.key, entry.korean, args);
                            Measure(adBody, entry.key, Stage, size, report);
                        }
                        adView.SetAdButtonText("광고 요청");
                        var adButton = Field<UIButtonAndText>(adView, "_adButton").Text;
                        string action = adButton.text; PandaLocale.SetLanguage("ko", false); PandaLocale.SetLanguage("en", false);
                        report.localeRefresh = adButton.text == action && !HasKorean(action);
                        adView.SetAdButtonText("01:09"); PandaLocale.SetLanguage("ko", false); PandaLocale.SetLanguage("en", false);
                        report.dataReuse = adButton.text == "01:09";
                        var diaButton = Field<UIButtonAndText>(adView, "_diaButton").Text;
                        adView.SetDiaButtonText("30"); PandaLocale.SetLanguage("ko", false); PandaLocale.SetLanguage("en", false);
                        report.dataReuse &= diaButton.text == "30" && !diaButton.GetComponent<PandaLocalizedLabel>().enabled;
                        adView.SetDiaButtonText("01:09"); PandaLocale.SetLanguage("ko", false); PandaLocale.SetLanguage("en", false);
                        report.dataReuse &= diaButton.text == "01:09";
                        adView.SetAdButtonText("광고 요청");
                        Measure(adButton, PandaEnglish.SourceKey("ad.action", "광고 요청"), Stage, size, report);
                        Capture(camera, texture, outputDirectory, "common-ad", size, report);
                        ActivateOnly(layouts, toast);
                        foreach (var entry in entries.Values.Where(e => e.key.StartsWith("source.toast.message.")))
                        {
                            toastView.SetLocalizedText(entry.korean);
                            Measure(toastBody, entry.key, Toast, size, report);
                        }
                        foreach (var entry in entries.Values.Where(e => e.key.StartsWith("source.gacha.error.", StringComparison.Ordinal)))
                        {
                            var source = entry.korean;
                            toastView.SetLocalizedText(() => PandaEnglish.SourceText("gacha.error", source));
                            Measure(toastBody, entry.key, Toast, size, report);
                        }
                        VerifyShopToasts(toastView, toastBody, entries, size, report);
                        Capture(camera, texture, outputDirectory, "common-toast", size, report);
                        ActivateOnly(layouts, inquiry);
                        foreach (var entry in entries.Values.Where(e => e.key.StartsWith("source.inquiry.status.")))
                        {
                            inquiryView.SetLocalizedStatus(true, false, 0, entry.korean);
                            Measure(inquiryBody, entry.key, Inquiry, size, report);
                        }
                        inquiryView.SetLocalizedStatus(false, false, 0, ""); Measure(inquiryBody, "inquiry.login", Inquiry, size, report);
                        inquiryView.SetLocalizedStatus(true, true, 10, ""); Measure(inquiryBody, "inquiry.cooldown", Inquiry, size, report);
                        inquiryView.SetUserIdPresentation(false, null);
                        var inquiryUser = Field<TMP_Text>(inquiryView, "_userIdText");
                        Measure(inquiryUser, PandaEnglish.SourceKey("inquiry.user", "로그인안됨"), Inquiry, size, report);
                        inquiryView.SetUserIdPresentation(true, "raw-account-id");
                        PandaLocale.SetLanguage("ko", false); PandaLocale.SetLanguage("en", false);
                        if (inquiryUser.text != "raw-account-id") throw new InvalidOperationException("Inquiry locale refresh changed a raw user ID.");
                        Capture(camera, texture, outputDirectory, "common-inquiry", size, report);
                        ActivateOnly(layouts, floorLock);
                        foreach (var entry in entries.Values.Where(e => e.key.StartsWith("source.floor.lock.", StringComparison.Ordinal)))
                        {
                            floorLockView.SetLocalizedTitle(entry.korean);
                            Measure(Field<TMP_Text>(floorLockView, "_titleText"), entry.key, Stage, size, report);
                        }
                        Capture(camera, texture, outputDirectory, "common-floor-lock", size, report);
                    }
                    finally { camera.targetTexture = null; texture.Release(); UnityEngine.Object.DestroyImmediate(texture); }
                }
                ActivateOnly(layouts, ad);
                var originalFont = adBody.font;
                adView.SetLocalizedPresentation("ad.body.fever", "<color={0}>피버 게이지</color>를\n가득 충전하시겠습니까?", "#D3473F");
                string english = adBody.text;
                ad.Root.SetActive(false); PandaLocale.SetLanguage("ko", false); ad.Root.SetActive(true);
                foreach (var label in ad.Root.GetComponentsInChildren<PandaLocalizedLabel>(true)) label.Refresh();
                report.inactiveRefresh = HasKorean(adBody.text);
                PandaLocale.SetLanguage("en", false); report.localeRefresh &= adBody.text == english;
                PandaLocale.SetLanguage("ko", false); report.koreanRestore = HasKorean(adBody.text) && adBody.font == originalFont;
                report.callbacksUnchanged = callbackCount == 0;
            }
        }
        finally { foreach (var layout in layouts) layout.Dispose(); EditorSceneManager.ClosePreviewScene(scene); }
        File.WriteAllText(Path.Combine(outputDirectory, "common-presentation-checks.json"), EN02Json.Token(report).ToString());
        return report;
    }

    static void VerifyShopToasts(UITimeDisplay toast, TMP_Text body, Dictionary<string, Entry> entries, Vector2Int size, Report report)
    {
        foreach (string key in new[] { "shop.retry", "shop.lowRating", "shop.lowCoins", "shop.lowDiamonds", "shop.invalidPrice", "shop.furnitureBought", "shop.kitchenBought", "recipe.upgradeNeedItem", "recipe.upgraded", "recipe.learned" })
        {
            var entry = entries[key];
            toast.SetLocalizedText(() => PandaEnglish.Text(entry.key, entry.korean));
            Measure(body, key, Toast, size, report);
        }
        var names = Resources.Load<TextAsset>("ItemData/GachaItemData/GachaItemList").text.Split('\n').Skip(1)
            .Select(line => line.TrimEnd('\r').Split(',')).Where(row => row.Length >= 12 && !string.IsNullOrWhiteSpace(row[0]))
            .ToDictionary(row => row[0].Trim(), row => row[1].Trim());
        var needed = Resources.Load<TextAsset>("FoodData/FoodDataList").text.Split('\n').Skip(1).Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(Utility.SplitCsvLine).Where(row => row.Length >= 13 && !string.IsNullOrWhiteSpace(row[7])).Select(row => row[7].Trim()).Distinct().ToArray();
        var required = entries["recipe.needItem"];
        foreach (string id in needed)
        {
            if (!names.TryGetValue(id, out string name)) throw new InvalidOperationException("Missing actual recipe item " + id);
            toast.SetLocalizedText(() => PandaEnglish.Format(required.key, required.korean.Replace("\\n", "\n"), Utility.ColorToHex(Utility.GetColor(ColorType.Positive)), PandaEnglish.DataText("item", id, "name", name)));
            Measure(body, required.key, Toast, size, report);
        }
    }

    static void VerifyBackendFormats(UIPopup popup, TMP_Text title, TMP_Text body, IEnumerable<Entry> entries, Vector2Int size, Report report)
    {
        var operations = entries.Where(e => e.key.StartsWith("source.backend.operation.", StringComparison.Ordinal)).ToArray();
        report.backendOperationRows = operations.Length;
        foreach (var entry in operations)
        {
            // Stage3Data is a real BackendManager table ID, retained as a contract identifier.
            string operation = entry.korean.Contains("{0}") ? string.Format(System.Globalization.CultureInfo.InvariantCulture, entry.korean, "Stage3Data") : entry.korean;
            foreach (string kind in new[] { "indeterminate", "retry", "failed", "exception.unknown", "exception" })
            {
                string capturedKind = kind;
                Func<string> value = () => capturedKind.StartsWith("exception", StringComparison.Ordinal)
                    ? PandaBackendPresentation.Exception(operation, "Request timeout", capturedKind.EndsWith("unknown", StringComparison.Ordinal))
                    : PandaBackendPresentation.Failure(operation, "429", capturedKind == "indeterminate", capturedKind == "retry");
                bool exception = kind.StartsWith("exception", StringComparison.Ordinal);
                string titleKey = exception ? "backend.error.title" : "backend.error.network.title";
                popup.SetLocalizedText(() => PandaEnglish.Text(titleKey, exception ? "오류 발생" : "네트워크 에러"), value);
                Measure(title, titleKey, Popup, size, report);
                Measure(body, "backend.error." + kind, Popup, size, report);
                // This nested operation template is rendered in the same actual popup body.
                var parent = report.bindings.Single(b => b.target == Popup + "#" + Hierarchy(body.transform) && b.key == "backend.error." + kind);
                var nested = report.bindings.FirstOrDefault(b => b.target == parent.target && b.key == entry.key);
                if (nested == null) { nested = new Binding { target = parent.target, source = parent.source, localId = parent.localId, modelId = entry.key, key = entry.key }; report.bindings.Add(nested); }
                nested.smallestFont = Math.Min(nested.smallestFont, body.fontSize);
                string resolution = size.x + "x" + size.y; if (!nested.measuredAt.Contains(resolution)) nested.measuredAt.Add(resolution);
                if (parent.layoutStatus != "passed") nested.layoutStatus = "review";
            }
        }
    }
    static void Measure(TMP_Text target, string key, string asset, Vector2Int size, Report report)
    {
        if (!target) throw new InvalidOperationException("Missing authored target for " + key);
        ActivateParents(target.transform);
        Canvas.ForceUpdateCanvases(); target.ForceMeshUpdate(true, true); Canvas.ForceUpdateCanvases(); target.ForceMeshUpdate(true, true);
        report.cases++; report.measuredLabels++;
        string id = asset + "#" + Hierarchy(target.transform);
        var binding = report.bindings.FirstOrDefault(b => b.target == id && b.key == key);
        if (binding == null) { binding = new Binding { target = id, source = asset, localId = TargetIds.TryGetValue(target, out long targetId) ? targetId.ToString(System.Globalization.CultureInfo.InvariantCulture) : "unresolved", modelId = key, key = key }; report.bindings.Add(binding); }
        binding.smallestFont = Math.Min(binding.smallestFont, target.fontSize);
        string resolution = size.x + "x" + size.y; if (!binding.measuredAt.Contains(resolution)) binding.measuredAt.Add(resolution);
        string reason = "";
        var label = target.GetComponent<PandaLocalizedLabel>();
        if (label && label.enabled && label.LastResult != null && label.LastResult.Status != PandaLocale.TranslationStatus.Translated) { report.missingEnglish++; reason += "Missing translation; "; }
        if (HasKorean(target.text)) { report.koreanFallback++; reason += "Korean fallback; "; }
        if (!target.font || !target.font.HasCharacters(PandaLocalizedLabel.VisibleCharacters(target.text, target.richText), out uint[] _, true, false)) { report.glyphFailures++; reason += "Missing glyph; "; }
        var bounds = EN02SerializedLayout.VisibleGlyphBounds(target); Rect area = target.rectTransform.rect;
        bool outside = bounds.min.x < area.xMin + target.margin.x - 1 || bounds.max.x > area.xMax - target.margin.z + 1
            || bounds.min.y < area.yMin + target.margin.w - 1 || bounds.max.y > area.yMax - target.margin.y + 1 || target.isTextOverflowing;
        if (outside) { report.overflow++; reason += "Outside authored text area; "; }
        if (target.overflowMode == TextOverflowModes.Ellipsis || target.overflowMode == TextOverflowModes.Truncate) { report.clipping++; reason += "Ellipsis/truncate; "; }
        foreach (var mask in target.GetComponentsInParent<RectMask2D>())
        {
            var maskRect = (RectTransform)mask.transform;
            Vector3 min = maskRect.InverseTransformPoint(target.transform.TransformPoint(bounds.min));
            Vector3 max = maskRect.InverseTransformPoint(target.transform.TransformPoint(bounds.max));
            if (!maskRect.rect.Contains(new Vector2(min.x, min.y)) || !maskRect.rect.Contains(new Vector2(max.x, max.y))) { report.maskClipping++; reason += "Ancestor RectMask2D clips text; "; break; }
        }
        if (reason.Length > 0)
        {
            binding.layoutStatus = "review";
            report.problems.Add(new Problem { key = key, target = id, reason = reason, text = target.text, resolution = resolution,
                fontSize = target.fontSize, minimum = target.fontSizeMin, maximum = target.fontSizeMax, area = area.size, ink = bounds.size });
        }
    }
    static EN02SerializedLayout Build(string asset, string script, Transform parent, Type type)
    {
        var blocks = Regex.Split(File.ReadAllText(asset), @"(?m)(?=^--- !u!)");
        string guid = Regex.Match(File.ReadAllText(script + ".meta"), @"guid: (\w+)").Groups[1].Value;
        string controller = blocks.Single(b => b.Contains("guid: " + guid));
        long go = EN02SerializedLayout.Ref(controller, "m_GameObject");
        string rect = blocks.Single(b => b.StartsWith("--- !u!224") && EN02SerializedLayout.Ref(b, "m_GameObject") == go);
        long id = long.Parse(Regex.Match(rect, @"&([0-9]+)").Groups[1].Value);
        var layout = EN02SerializedLayout.BuildAtRect(asset, id, parent, type);
        foreach (var pair in layout.Objects) if (pair.Value is TMP_Text text) TargetIds[text] = pair.Key;
        return layout;
    }
    static T Field<T>(object value, string name) where T : class => value.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(value) as T;
    static bool HasKorean(string value) => Regex.IsMatch(value ?? "", @"[가-힣]");
    static string Hierarchy(Transform target) => target.parent ? Hierarchy(target.parent) + "/" + target.name : target.name;
    static void ActivateParents(Transform target) { while (target && !(target.GetComponent<Canvas>())) { target.gameObject.SetActive(true); if (target.localScale == Vector3.zero) target.localScale = Vector3.one; target = target.parent; } }
    static void ActivateOnly(IEnumerable<EN02SerializedLayout> layouts, EN02SerializedLayout active) { foreach (var layout in layouts) layout.Root.SetActive(layout == active); if (active.Root.transform.localScale == Vector3.zero) active.Root.transform.localScale = Vector3.one; }
    static void Capture(Camera camera, RenderTexture texture, string output, string name, Vector2Int size, Report report)
    {
        Canvas.ForceUpdateCanvases(); camera.Render(); var previous = RenderTexture.active; RenderTexture.active = texture;
        var image = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
        try { image.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0); image.Apply(); string file = Path.Combine(output, name + "-" + size.x + "x" + size.y + ".png"); File.WriteAllBytes(file, image.EncodeToPNG()); report.captures.Add(file); }
        finally { RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(image); }
    }
}
#endif
