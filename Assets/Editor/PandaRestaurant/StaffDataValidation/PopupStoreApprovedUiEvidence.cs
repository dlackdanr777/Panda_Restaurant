#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Explicit original-prefab memory renders. These are Editor layout diagnostics, not GameView or user Play evidence.</summary>
public static class PopupStoreApprovedUiEvidence
{
    [Serializable] private sealed class Report
    {
        public string scope = "Original popup prefab instantiated by the existing result-test memory host; real isolated admission, sale, score and final result. RenderTexture screenshots, NOT actual GameView/Stage1 Play or user approval.";
        public string startedUtc, finishedUtc, error;
        public bool success;
        public Frame[] frames;
        public LayoutRow[] layout;
    }
    [Serializable] private sealed class Frame
    {
        public string file, state, grade, clockState;
        public int width, height, score, successfulOrders, finalizations, rewardDraws;
    }
    [Serializable] private sealed class LayoutRow
    {
        public string transformPath, labelKey, state, overflowMode;
        public int width, height, captureIndex, frame, pageCount, currentPage;
        public float fontSize, fontSizeMin, fontSizeMax, preferredWidth, preferredHeight,
            rectWidth, rectHeight, scale, contentWidth, viewportWidth, range, offset;
        public bool textOverflowing, textTruncated, masked;
    }

    public static void Run(string label)
    {
        if (label != "before" && label != "after") throw new ArgumentException("Evidence label must be before or after.", nameof(label));
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("UI memory evidence requires a settled EditMode Editor.");
        if (BackEnd.Backend.IsInitialized || BackEnd.Backend.IsLogin)
            throw new InvalidOperationException("UI evidence will not run while the live SDK/account is active.");
        string folder = "Temp/PopupStoreVerification/UIEvidence/" + label;
        Directory.CreateDirectory(folder);
        var report = new Report { startedUtc = DateTime.UtcNow.ToString("O") };
        var frames = new List<Frame>();
        var layout = new List<LayoutRow>();
        try
        {
            foreach (var resolution in new[] {
                new Vector2Int(2000, 1000), new Vector2Int(1280, 720), new Vector2Int(1920, 1080),
                new Vector2Int(2400, 1080), new Vector2Int(2160, 1620)
            })
            {
                object host = null;
                StaffGachaOfflineFonts fonts = null;
                GameObject cameraObject = null;
                RenderTexture target = null;
                var previousTarget = RenderTexture.active;
                try
                {
                    var type = typeof(PopupStoreResultTests).GetNestedType("Host", BindingFlags.NonPublic);
                    host = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null,
                        new object[] { null }, CultureInfo.InvariantCulture);
                    var root = Read<GameObject>(host, "Root");
                    // The synchronous constructor has not yielded a render frame. Isolate every font/atlas before forcing any mesh.
                    root.SetActive(false);
                    fonts = new StaffGachaOfflineFonts();
                    fonts.BindBeforeActivation(root);
                    foreach (var child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 31;
                    var scaler = root.GetComponent<CanvasScaler>();
                    float scale = Mathf.Pow(2, Mathf.Lerp(Mathf.Log(resolution.x / scaler.referenceResolution.x, 2),
                        Mathf.Log(resolution.y / scaler.referenceResolution.y, 2), scaler.matchWidthOrHeight));
                    scaler.enabled = false;
                    var rect = root.GetComponent<RectTransform>();
                    rect.sizeDelta = new Vector2(resolution.x / scale, resolution.y / scale);
                    root.transform.position = Vector3.zero;
                    root.transform.rotation = Quaternion.identity;
                    root.transform.localScale = Vector3.one;
                    cameraObject = new GameObject("popup-ui-evidence-memory-camera") { hideFlags = HideFlags.HideAndDontSave };
                    var camera = cameraObject.AddComponent<Camera>();
                    camera.enabled = false;
                    camera.transform.position = new Vector3(0, 0, -1000);
                    camera.transform.rotation = Quaternion.identity;
                    camera.orthographic = true;
                    camera.orthographicSize = rect.sizeDelta.y / 2f;
                    camera.nearClipPlane = .3f; camera.farClipPlane = 2000f;
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = new Color(.12f, .12f, .12f, 1);
                    camera.cullingMask = 1 << 31;
                    camera.allowHDR = false; camera.allowMSAA = false;
                    target = new RenderTexture(resolution.x, resolution.y, 24, RenderTextureFormat.ARGB32) { hideFlags = HideFlags.HideAndDontSave };
                    target.Create(); camera.targetTexture = target;
                    foreach (var canvas in root.GetComponentsInChildren<Canvas>(true))
                    { canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera; }
                    root.SetActive(true);
                    Call(host, "RefreshServices");
                    PopupStoreApprovedTestSession.Attach(root, 1);
                    Capture(root, camera, target, folder, "start", frames, layout);
                    var plush = root.GetComponentsInChildren<PopupStoreMaterialList>(true)
                        .Single(list => list.Kind == PopupStoreMaterialKind.Plush);
                    var previous = Read<Button>(plush, "_previousButton");
                    var next = Read<Button>(plush, "_nextButton");
                    int moves = 0;
                    while (next.interactable && moves++ < 20) next.onClick.Invoke();
                    if (next.interactable) throw new InvalidOperationException("Plush list did not reach its final page.");
                    Capture(root, camera, target, folder, "material-last", frames, layout);
                    if (!previous.interactable) throw new InvalidOperationException("The final plush page has no previous page.");
                    previous.onClick.Invoke();
                    Capture(root, camera, target, folder, "material-previous", frames, layout);
                    moves = 0;
                    while (previous.interactable && moves++ < 20) previous.onClick.Invoke();
                    if (previous.interactable) throw new InvalidOperationException("Plush list did not return to its first page.");

                    // Advance only the explicitly isolated diagnostic instance with existing runtime APIs.
                    Call(host, "StartCustomers", 3, 90d);
                    Capture(root, camera, target, folder, "play-ready-max-order", frames, layout);
                    Call(host, "Pack", 0);
                    Call(host, "CompleteVisual", true);
                    Call(host, "FinishDepartures");
                    Capture(root, camera, target, folder, "play-100-C-max-order", frames, layout);

                    Call(host, "End");
                    Call(host, "ShowResult");
                    Capture(root, camera, target, folder, "result-100-C", frames, layout);
                }
                finally
                {
                    RenderTexture.active = previousTarget;
                    if (cameraObject != null) Object.DestroyImmediate(cameraObject);
                    if (target != null) { target.Release(); Object.DestroyImmediate(target); }
                    try { (host as IDisposable)?.Dispose(); }
                    finally { fonts?.Dispose(); }
                }
            }
            report.success = true;
        }
        catch (Exception exception)
        {
            report.error = (exception is TargetInvocationException invocation && invocation.InnerException != null ? invocation.InnerException : exception).ToString();
            Debug.LogError("POPUP_STORE_UI_EVIDENCE_FAILED " + report.error);
        }
        finally
        {
            report.finishedUtc = DateTime.UtcNow.ToString("O"); report.frames = frames.ToArray();
            report.layout = layout.ToArray();
            File.WriteAllText(folder + "/report.json", JsonUtility.ToJson(report, true));
            Debug.Log("POPUP_STORE_UI_EVIDENCE label=" + label + "; success=" + report.success + "; frames=" + frames.Count
                + "; scope=memory-render-not-GameView; report=" + folder + "/report.json");
        }
    }

    private static void Capture(GameObject root, Camera camera, RenderTexture target, string folder, string state,
        List<Frame> frames, List<LayoutRow> layout)
    {
        // This synchronous memory renderer has no player LateUpdate; flush only the display snapshot.
        root.GetComponent<PopupStoreCurrentGradeHud>()?.RefreshDisplay();
        Canvas.ForceUpdateCanvases();
        foreach (var list in root.GetComponentsInChildren<PopupStoreMaterialList>(true))
        {
            list.Refresh();
            Read<ScrollRect>(list, "_scrollRect").Rebuild(CanvasUpdate.PostLayout);
        }
        foreach (var indicator in root.GetComponentsInChildren<PopupStoreScrollPageIndicator>(true)) indicator.Refresh();
        foreach (var text in root.GetComponentsInChildren<TMP_Text>(true)) text.ForceMeshUpdate(true, true);
        Canvas.ForceUpdateCanvases();
        CaptureLayout(root, state, target, frames.Count, layout);
        camera.Render();
        Texture2D screenshot = null;
        var previous = RenderTexture.active;
        string path = folder + "/" + target.width + "x" + target.height + "-" + state + ".png";
        try
        {
            RenderTexture.active = target;
            screenshot = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            screenshot.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            screenshot.Apply(false, false);
            File.WriteAllBytes(path, screenshot.EncodeToPNG());
            PandaUiClearance13.Scan(root, camera, Path.ChangeExtension(path, ".tsv"), true);
        }
        finally { RenderTexture.active = previous; if (screenshot != null) Object.DestroyImmediate(screenshot); }
        var score = root.GetComponent<PopupStoreScore>();
        var grade = root.GetComponent<PopupStoreGradeSession>();
        frames.Add(new Frame { file = Path.GetFullPath(path), state = state, width = target.width, height = target.height,
            score = score.TotalScore, successfulOrders = score.SuccessfulOrderCount, grade = grade.Current.Grade.ToString(),
            finalizations = grade.FinalizationCount, rewardDraws = root.GetComponent<PopupStoreRewardSession>().RandomDrawCount,
            clockState = root.GetComponent<PopupStoreBusinessClock>().State.ToString() });
    }

    private static readonly Dictionary<string, string> LabelKeys = new Dictionary<string, string>
    {
        ["Next Grade"] = "popup.grade.next",
        ["Phase Goal Label"] = "popup.grade.phase",
        ["Panel Title"] = "popup.material.category",
        ["Daily Business Tickets HUD"] = "popup.hud.tickets",
        ["Daily Business Tickets"] = "popup.business.tickets",
        ["Daily Business Tickets Help"] = "popup.business.help",
        ["Daily Business Reset Time"] = "popup.business.reset",
        ["Daily Business Start Warning"] = "popup.business.warning",
        ["Business Start Status"] = "popup.business.status"
    };

    private static void CaptureLayout(GameObject root, string state, RenderTexture target, int captureIndex, List<LayoutRow> rows)
    {
        foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
        {
            if (!LabelKeys.TryGetValue(text.gameObject.name, out string key)) continue;
            var preferred = text.GetPreferredValues(text.text, float.PositiveInfinity, float.PositiveInfinity);
            var rect = text.rectTransform.rect;
            rows.Add(new LayoutRow
            {
                transformPath = TransformPath(text.transform, root.transform), labelKey = key, state = state,
                width = target.width, height = target.height, captureIndex = captureIndex, frame = Time.frameCount,
                fontSize = text.fontSize, fontSizeMin = text.fontSizeMin, fontSizeMax = text.fontSizeMax,
                preferredWidth = preferred.x, preferredHeight = preferred.y, rectWidth = rect.width, rectHeight = rect.height,
                scale = text.rectTransform.lossyScale.x, overflowMode = text.overflowMode.ToString(),
                textOverflowing = text.isTextOverflowing, textTruncated = text.isTextTruncated,
                masked = text.GetComponentInParent<Mask>(true) != null || text.GetComponentInParent<RectMask2D>(true) != null
            });
        }
        foreach (var list in root.GetComponentsInChildren<PopupStoreMaterialList>(true))
        {
            if (list.Kind != PopupStoreMaterialKind.Plush) continue;
            var scroll = Read<ScrollRect>(list, "_scrollRect");
            var indicator = list.GetComponentInChildren<PopupStoreScrollPageIndicator>(true);
            float range = scroll.content.rect.width - scroll.viewport.rect.width;
            rows.Add(new LayoutRow
            {
                transformPath = TransformPath(list.transform, root.transform), labelKey = "popup.material.plush", state = state,
                width = target.width, height = target.height, captureIndex = captureIndex, frame = Time.frameCount,
                rectWidth = scroll.viewport.rect.width, rectHeight = scroll.viewport.rect.height,
                scale = list.transform.lossyScale.x, contentWidth = scroll.content.rect.width, viewportWidth = scroll.viewport.rect.width,
                range = range, offset = -scroll.content.anchoredPosition.x,
                pageCount = indicator != null ? indicator.PageCount : 0,
                currentPage = indicator != null ? indicator.CurrentPage : -1,
                masked = scroll.viewport.GetComponent<RectMask2D>() != null
            });
        }
    }

    private static string TransformPath(Transform transform, Transform root)
    {
        var parts = new List<string>();
        for (var current = transform; current != null; current = current.parent)
        {
            parts.Add(current.name);
            if (current == root) break;
        }
        parts.Reverse();
        return string.Join("/", parts);
    }

    private static T Read<T>(object target, string field)
        => (T)target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(target);
    private static object Call(object target, string method, params object[] args)
        => target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Invoke(target, args);
}
#endif
