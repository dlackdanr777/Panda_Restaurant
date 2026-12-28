#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TMPro;
using UiUxLab;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Clock = System.Diagnostics.Stopwatch;

// Passive, bounded observation of the owned QA Player render tree. It never
// fixes fonts/layout, changes policies, dispatches input or uses user storage.
internal sealed class AP01PlayerUiObservation
{
    internal const int MaxSamples = 3600, MaxNodes = 512, MaxFindings = 160, MaxCaptures = 8, MaxMissingGlyphs = 256;
    private readonly string directory, runId, purpose;
    private readonly bool enabled;
    private readonly UiSampler sampler = new UiSampler();
    private readonly UiHistory history = new UiHistory();
    private readonly Dictionary<int, Transform> identities = new Dictionary<int, Transform>();
    private readonly Dictionary<string, JObject> findings = new Dictionary<string, JObject>(StringComparer.Ordinal);
    private readonly Dictionary<string, JObject> screens = new Dictionary<string, JObject>(StringComparer.Ordinal);
    private readonly Dictionary<string, JObject> controlledCases = new Dictionary<string, JObject>(StringComparer.Ordinal);
    private readonly JArray captures = new JArray();
    private readonly HashSet<string> capturedScreens = new HashSet<string>(StringComparer.Ordinal);
    private readonly Dictionary<int, string> expectedText = new Dictionary<int, string>();
    private readonly HashSet<int> diagnosticExpected = new HashSet<int>();
    private readonly HashSet<int> expectedOcclusion = new HashSet<int>();
    private readonly Dictionary<string, MissingGlyph> missingGlyphs = new Dictionary<string, MissingGlyph>(StringComparer.Ordinal);
    private sealed class MissingGlyph
    {
        internal TMP_Text target;
        internal string source, utc;
        internal int frame;
    }
    private bool missingGlyphSubscribed;
    private int missingGlyphEvents;
    private double missingGlyphCallbackCost;
    private RectTransform diagnosticMotion;
    private TMP_FontAsset diagnosticFallback;
    private int fallbackResolvedCharacters;
    private bool stopped, partial;
    private string lastFailure;
    private int samples, textSamples, totalFrames, frameGaps, textUnsettled;
    private long imageBytes;
    private double started, elapsed, lastFrameAt, sampleCost, maximumCost, captureCost, nextSample, nextCapture, nextFlush;
    private float maxFrame, frameTotal;
    private long memoryStart, memoryEnd;
    private GameObject diagnosticRoot;
    internal AP01PlayerUiObservation(string directory, string runId, string purpose, bool enabled)
    {
        this.directory = Path.GetFullPath(directory); this.runId = runId; this.purpose = purpose; this.enabled = enabled;
        if (!Directory.Exists(directory) || (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) throw new IOException("Owned UI output directory unavailable.");
        started = lastFrameAt = Time.realtimeSinceStartupAsDouble; memoryStart = GC.GetTotalMemory(false);
        Flush();
        if (enabled) { TMP_Text.OnMissingCharacter += OnMissingCharacter; missingGlyphSubscribed = true; }
    }

    private static string MissingGlyphKey(int instance, int index, int unicode) => instance + ":" + index + ":" + unicode;
    private static bool IntentionalNonGlyph(int unicode, string source, int index) =>
        char.IsWhiteSpace(source, index) || char.IsControl(source, index) || unicode == 0xAD ||
        unicode == 0x200B || unicode == 0x200C || unicode == 0x200D || unicode == 0x2060 || unicode == 0xFEFF ||
        (unicode >= 0xFE00 && unicode <= 0xFE0F) || (unicode >= 0xE0100 && unicode <= 0xE01EF);

    // TMP emits this only after its character/fallback search failed, before
    // substituting square, space or end-of-text. Never change text/fonts here.
    // A callback cannot escape into the game's text-generation operation.
    private void OnMissingCharacter(int unicode, int index, string source, TMP_FontAsset font, TMP_Text target)
    {
        long stamp = Clock.GetTimestamp();
        try
        {
            if (stopped || !enabled || !Visible(target) || source == null || index < 0 || index >= source.Length) return;
            missingGlyphEvents++;
            if (source.Length > 4096) { partial = true; lastFailure = "MISSING_GLYPH_SOURCE_LIMIT"; return; }
            if (char.IsLowSurrogate(source[index]) || char.ConvertToUtf32(source, index) != unicode || IntentionalNonGlyph(unicode, source, index)) return;
            string key = MissingGlyphKey(target.GetInstanceID(), index, unicode);
            if (!missingGlyphs.ContainsKey(key) && missingGlyphs.Count >= MaxMissingGlyphs)
            { partial = true; lastFailure = "MISSING_GLYPH_EVENT_LIMIT"; return; }
            if (missingGlyphs.TryGetValue(key, out var existing) && existing.target == target && existing.source == source) return;
            missingGlyphs[key] = new MissingGlyph { target = target, source = source, utc = DateTime.UtcNow.ToString("O"), frame = Time.frameCount };
        }
        catch (Exception error) { partial = true; lastFailure = "MISSING_GLYPH_CALLBACK_" + error.GetType().Name; }
        finally { missingGlyphCallbackCost += (Clock.GetTimestamp() - stamp) * 1000d / Clock.Frequency; }
    }
    internal IEnumerator Observe(Func<bool> owned)
    {
        while (!stopped)
        {
            if (diagnosticMotion) diagnosticMotion.anchoredPosition = new Vector2(450 + 20 * Mathf.Sin(Time.realtimeSinceStartup * 1.7f), -365);
            yield return new WaitForEndOfFrame();
            if (stopped) yield break;
            bool current = false;
            try { current = owned(); } catch (Exception error) { lastFailure = "OWNERSHIP_PROBE_" + error.GetType().Name; }
            if (!current) { partial = true; lastFailure = lastFailure ?? "OWNERSHIP_NO_LONGER_CURRENT"; Stop(); yield break; }
            // The first Unity delta may include loading before this observer
            // existed. Measure only this observer's real interval instead.
            double now = Time.realtimeSinceStartupAsDouble;
            float frameDelta = (float)Math.Max(0, now - lastFrameAt); lastFrameAt = now;
            totalFrames++; frameTotal += frameDelta; maxFrame = Mathf.Max(maxFrame, frameDelta);
            if (frameDelta > .1f) frameGaps++;
            elapsed = now - started;
            if (!enabled) { if (Time.realtimeSinceStartupAsDouble >= nextFlush) { nextFlush = Time.realtimeSinceStartupAsDouble + 10; Flush(); } continue; }
            if (Time.realtimeSinceStartupAsDouble < nextSample) continue;
            nextSample = Time.realtimeSinceStartupAsDouble + 1;
            if (samples >= MaxSamples) { partial = true; lastFailure = "SAMPLE_LIMIT"; Flush(); continue; }
            long stamp = Clock.GetTimestamp();
            try { Sample(); }
            catch (Exception error) { partial = true; lastFailure = "SAMPLER_" + error.GetType().Name; }
            double cost = (Clock.GetTimestamp() - stamp) * 1000d / Clock.Frequency;
            sampleCost += cost; maximumCost = Math.Max(maximumCost, cost);
            if (Time.realtimeSinceStartupAsDouble >= nextFlush) { nextFlush = Time.realtimeSinceStartupAsDouble + 5; Flush(); }
        }
    }
    private void Sample()
    {
        samples++; identities.Clear();
        var safe = Screen.safeArea;
        var frame = new UiFrame { frame = Time.frameCount, t = Time.realtimeSinceStartupAsDouble - started,
            w = Screen.width, h = Screen.height, safe = new[] { safe.x, safe.y, safe.width, safe.height } };
        var canvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .Where(c => c.isRootCanvas && c.isActiveAndEnabled && c.gameObject.scene.IsValid()).OrderByDescending(c => c.sortingOrder).ToArray();
        if (canvases.Length > 8) { partial = true; frame.issues.Add("canvas_limit"); }
        foreach (var canvas in canvases.Take(8))
        {
            if (frame.nodes.Count >= MaxNodes) { frame.partial = true; break; }
            var part = new UiFrame { frame = frame.frame, t = frame.t, w = frame.w, h = frame.h, safe = frame.safe };
            sampler.Sample(canvas.transform as RectTransform, canvas.worldCamera, false, MaxNodes - frame.nodes.Count, 24,
                t => { int id = t.GetInstanceID(); identities[id] = t; return id; }, part);
            frame.nodes.AddRange(part.nodes); frame.issues.AddRange(part.issues); frame.partial |= part.partial;
        }
        history.Inspect(frame, false, Screen.dpi, 1, 7, 1.5f);
        partial |= frame.partial || frame.issues.Contains("ray_budget") || frame.issues.Contains("canvas_limit");
        var screenNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in frame.nodes)
        {
            if (!identities.TryGetValue(node.id, out var target) || !target) continue;
            RecordControlledTarget(target, "UI_NODE", node.visible);
            if (node.visible) screenNames.Add(ScreenName(target));
            foreach (string code in node.issues)
            {
                if (code == "scroll" || code == "ray_skipped" || code == "dpi_unknown" || code == "small" || code == "no_targets" || code == "no_controls") continue;
                if (!node.visible && code != "safe" && code != "clipped") continue;
                string status = code == "tmp_unknown" || code.EndsWith("unknown", StringComparison.Ordinal) ? "INCOMPLETE" : "CANDIDATE";
                if ((code == "blocked" || code == "overlap") && expectedOcclusion.Contains(node.id)) status = "EXPECTED";
                if (code == "overflow")
                {
                    var label = target.GetComponent<TMP_Text>();
                    if (label && (label.havePropertiesChanged || label.textInfo == null || label.maxVisibleCharacters < label.textInfo.characterCount)) status = "INCOMPLETE";
                    else if (label && (label.overflowMode == TextOverflowModes.Ellipsis || label.overflowMode == TextOverflowModes.ScrollRect || label.GetComponentInParent<ScrollRect>() != null)) status = "EXPECTED";
                }
                if ((code == "overlap" || code == "drift" || code == "flicker") && (Animated(target) || diagnosticExpected.Contains(node.id))) status = "EXPECTED";
                Add(code == "safe" ? "UI_OUTSIDE_DISPLAY" : code == "clipped" ? "UI_CLIPPED" : code == "blocked" ? "UI_INPUT_OCCLUDED_CENTER" : "UI_" + code.ToUpperInvariant(),
                    status, target, "UiUxLab 구조 관측. 중심점 입력 경로·겹침은 실제 버튼 동작 성공을 확정하지 않습니다.", node.rect);
            }
        }
        int textsThisSample = 0;
        foreach (var text in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(Visible).Take(257))
        { if (++textsThisSample > 256) { partial = true; break; } textSamples++; CheckText(text); screenNames.Add(ScreenName(text.transform)); }
        foreach (string screen in screenNames)
        {
            if (!screens.TryGetValue(screen, out var entry)) { entry = new JObject { ["id"] = screen, ["name"] = screen, ["samples"] = 0 }; screens.Add(screen, entry); }
            entry["samples"] = (int)entry["samples"] + 1;
        }
        string captureScreen = screenNames.OrderBy(x => x == "DontDestroyOnLoad" ? 1 : 0).ThenBy(x => x, StringComparer.Ordinal).FirstOrDefault(x => !capturedScreens.Contains(x));
        JObject issue = findings.Values.Where(f => (string)f["status"] != "EXPECTED" && f["screenshotId"] == null && (int)f["lastFrame"] == Time.frameCount)
            .OrderBy(f => (string)f["screen"] == "DontDestroyOnLoad" ? 1 : 0).FirstOrDefault();
        if ((captureScreen != null || issue != null) && Time.realtimeSinceStartupAsDouble >= nextCapture)
        {
            if (captures.Count < MaxCaptures) { Capture(issue, captureScreen, screenNames); if (captureScreen != null) capturedScreens.Add(captureScreen); }
            else { partial = true; lastFailure = "CAPTURE_LIMIT"; }
        }
    }
    private static bool Visible(TMP_Text text)
    {
        if (!text || !text.isActiveAndEnabled || text.color.a <= .001f || !text.gameObject.scene.IsValid()) return false;
        var renderer = text.GetComponent<CanvasRenderer>();
        return !renderer || renderer.GetInheritedAlpha() > .001f;
    }
    private void CheckText(TMP_Text text)
    {
        string source = text.text ?? "";
        if (source.Length > 4096) { Add("TEXT_LENGTH_LIMIT", "INCOMPLETE", text.transform, "4096자를 넘는 문자열은 전체 검사하지 않습니다."); return; }
        if (text.havePropertiesChanged || text.textInfo == null || !text.canvas || CanvasUpdateRegistry.IsRebuildingLayout() || CanvasUpdateRegistry.IsRebuildingGraphics())
        { textUnsettled++; Add("TEXT_NOT_SETTLED", "INCOMPLETE", text.transform, "실제 생성·레이아웃 갱신이 완료되지 않아 판정 보류."); return; }
        RecordControlledTarget(text.transform, "TEXT_GENERATED", true);
        if (text.maxVisibleCharacters < text.textInfo.characterCount)
        { Add("TEXT_TYPING_OR_VISIBILITY_LIMIT", "INCOMPLETE", text.transform, "타이핑·표시 글자 수 제한 중이며 전체 문자열 표시를 판정하지 않습니다."); return; }
        if (text.isTextOverflowing || text.isTextTruncated)
        {
            bool expected = text.overflowMode == TextOverflowModes.Ellipsis || text.overflowMode == TextOverflowModes.ScrollRect || text.GetComponentInParent<ScrollRect>() != null;
            Add("TEXT_OVERFLOW", expected ? "EXPECTED" : "CANDIDATE", text.transform, expected ? "말줄임/스크롤 설정에 따른 표시 제한." : "생성된 텍스트가 표시 영역을 초과합니다. 의도된 레이아웃인지 확인이 필요합니다.");
        }
        if (expectedText.TryGetValue(text.GetInstanceID(), out string expectedSource) && source != expectedSource)
            Add("TEXT_SOURCE_MISMATCH", "CONFIRMED", text.transform, "QA 진단 원문과 실제 문자열 불일치. 운영 문자열의 의미를 자동 확정하는 검사가 아닙니다.");
        int checkedCharacters = 0;
        for (int i = 0; i < text.textInfo.characterCount && checkedCharacters < 1024; i++)
        {
            var character = text.textInfo.characterInfo[i];
            if (character.elementType != TMP_TextElementType.Character || character.index < 0 || character.index >= source.Length) continue;
            if (char.IsLowSurrogate(source[character.index])) continue;
            int original;
            try { original = char.ConvertToUtf32(source, character.index); }
            catch (ArgumentException) { Add("TEXT_INVALID_UTF16", "CANDIDATE", text.transform, "문자열의 UTF-16 surrogate 구성이 완전하지 않습니다."); continue; }
            if (IntentionalNonGlyph(original, source, character.index)) continue;
            if (source[character.index] == '&' && character.stringLength > 1) continue;
            string missingKey = MissingGlyphKey(text.GetInstanceID(), character.index, original);
            bool lookupMissing = missingGlyphs.TryGetValue(missingKey, out var missing) && missing.target == text && missing.source == source;
            if (!character.isVisible && !lookupMissing) continue;
            checkedCharacters++;
            uint final = character.textElement?.unicode ?? 0;
            if (text.isTextTruncated && !lookupMissing && (final == 0x2026 || final == 0x03)) continue;
            if (final == (uint)original) missingGlyphs.Remove(missingKey);
            if (character.fontAsset && character.fontAsset != text.font && final == (uint)original)
            {
                fallbackResolvedCharacters++;
                if (purpose == "DIAGNOSTIC" && diagnosticRoot && text.transform.IsChildOf(diagnosticRoot.transform) && controlledCases.TryGetValue(ObjectPath(text.transform), out var observedCase))
                    observedCase["fallbackResolvedCharacters"] = ((int?)observedCase["fallbackResolvedCharacters"] ?? 0) + 1;
            }
            bool caseTransform = original <= char.MaxValue && character.character <= char.MaxValue && char.ToUpperInvariant((char)original) == char.ToUpperInvariant(character.character);
            bool replacement = final != (uint)original && (final == 0x25A1 || final == 0xFFFD || (TMP_Settings.missingGlyphCharacter != 0 && final == TMP_Settings.missingGlyphCharacter));
            bool invisibleReplacement = lookupMissing && final != (uint)original && (final == 0x20 || final == 0x03);
            if (invisibleReplacement && text.isTextTruncated)
            {
                Add("TEXT_MISSING_LOOKUP_TRUNCATED", "INCOMPLETE", text.transform, "fallback 탐색 실패가 있었지만 현재 표시가 잘린 상태여서 공백·종료 문자 대체의 실제 표시 영향을 확정하지 않습니다.");
                continue;
            }
            if (character.textElement == null || replacement || invisibleReplacement)
            {
                var finding = Add("TEXT_FINAL_GLYPH_MISSING", "CONFIRMED", text.transform,
                    "실제 생성 결과의 최종 글리프가 요청 문자와 다릅니다. 최초 폰트 표가 아니라 fallback을 적용한 생성 결과를 검사합니다.");
                if (finding != null) { finding["requestedUnicode"] = "U+" + original.ToString("X"); finding["finalUnicode"] = "U+" + final.ToString("X"); finding["font"] = character.fontAsset ? character.fontAsset.name : text.font ? text.font.name : null; }
                if (finding != null && lookupMissing) { finding["missingLookupObserved"] = true; finding["missingLookupUtc"] = missing.utc; finding["missingLookupFrame"] = missing.frame; finding["generatedCharacterVisible"] = character.isVisible; }
                break;
            }
            if (final != (uint)original && !caseTransform)
                Add("TEXT_GLYPH_SUBSTITUTION_CONTEXT", "INCOMPLETE", text.transform, "요청 문자와 생성 글리프 코드가 다릅니다. 합자·문자 모양 변환 가능성이 있어 누락으로 확정하지 않습니다.");
        }
        if (checkedCharacters >= 1024) { partial = true; Add("TEXT_CHARACTER_LIMIT", "INCOMPLETE", text.transform, "한 문자열의 최종 글리프 검사는 1024개에서 제한됩니다."); }
        if (source.IndexOf('\uFFFD') >= 0) Add("TEXT_REPLACEMENT_CHARACTER", "CANDIDATE", text.transform, "대체 문자가 포함되어 있습니다. 대조 가능한 원문 없이 인코딩 오류 원인을 확정하지 않습니다.");
    }
    // Diagnostic fixtures only: a generated/inspected target is evidence of
    // an observation opportunity, never a forced normal result.
    private void RecordControlledTarget(Transform target, string kind, bool visible)
    {
        if (purpose != "DIAGNOSTIC" || !diagnosticRoot || !target.IsChildOf(diagnosticRoot.transform) || !target.name.StartsWith("QA ", StringComparison.Ordinal)) return;
        string path = ObjectPath(target);
        if (!controlledCases.TryGetValue(path, out var item))
        {
            if (controlledCases.Count >= 32) { partial = true; lastFailure = "CONTROLLED_CASE_LIMIT"; return; }
            item = new JObject { ["target"] = path, ["instanceId"] = target.GetInstanceID(), ["firstUtc"] = DateTime.UtcNow.ToString("O"),
                ["firstFrame"] = Time.frameCount, ["sampleCount"] = 0, ["lastSample"] = -1, ["observedAs"] = new JArray() };
            controlledCases.Add(path, item);
        }
        if ((int)item["lastSample"] != samples) { item["sampleCount"] = (int)item["sampleCount"] + 1; item["lastSample"] = samples; }
        item["lastUtc"] = DateTime.UtcNow.ToString("O"); item["lastFrame"] = Time.frameCount; item["lastObservedVisible"] = visible;
        var kinds = (JArray)item["observedAs"];
        if (!kinds.Any(value => (string)value == kind)) kinds.Add(kind);
        var text = target.GetComponent<TMP_Text>();
        if (text && kind == "TEXT_GENERATED")
        {
            item["generatedCharacterCount"] = text.textInfo.characterCount;
            item["visibleCharacterCount"] = text.textInfo.characterInfo.Take(text.textInfo.characterCount).Count(character => character.isVisible);
            item["overflowMode"] = text.overflowMode.ToString(); item["isTextTruncated"] = text.isTextTruncated;
            item["typingOrVisibilityLimited"] = text.maxVisibleCharacters < text.textInfo.characterCount;
        }
    }
    private JObject Add(string rule, string status, Transform target, string detail, float[] rect = null)
    {
        string key = target.GetInstanceID() + "|" + rule;
        if (findings.TryGetValue(key, out var item)) { item["lastUtc"] = DateTime.UtcNow.ToString("O"); item["lastFrame"] = Time.frameCount; item["count"] = (int)item["count"] + 1; return item; }
        if (findings.Count >= MaxFindings) { partial = true; lastFailure = "FINDING_LIMIT"; return null; }
        string now = DateTime.UtcNow.ToString("O"); var label = target.GetComponent<TMP_Text>();
        item = new JObject { ["id"] = "ui-" + (findings.Count + 1), ["rule"] = rule, ["status"] = status,
            ["scene"] = target.gameObject.scene.name, ["screen"] = ScreenName(target), ["target"] = ObjectPath(target), ["instanceId"] = target.GetInstanceID(),
            ["firstUtc"] = now, ["lastUtc"] = now, ["observationUtc"] = now, ["firstFrame"] = Time.frameCount, ["lastFrame"] = Time.frameCount, ["observationFrame"] = Time.frameCount,
            ["count"] = 1, ["detail"] = detail, ["text"] = label ? (label.text ?? "").Substring(0, Math.Min(160, (label.text ?? "").Length)) : null,
            ["font"] = label && label.font ? label.font.name : null, ["language"] = Application.systemLanguage.ToString(), ["languageSource"] = "APPLICATION_SYSTEM_LANGUAGE_NOT_ACTIVE_UI_LOCALE",
            ["resolution"] = new JArray(Screen.width, Screen.height), ["rect"] = rect == null ? null : new JArray(rect),
            ["controlledDiagnostic"] = purpose == "DIAGNOSTIC" && diagnosticRoot && target.IsChildOf(diagnosticRoot.transform) };
        findings.Add(key, item); return item;
    }
    private void Capture(JObject finding, string screen, IEnumerable<string> observedScreens)
    {
        string id = "capture-" + (captures.Count + 1), file = id + ".png";
        var entry = new JObject { ["id"] = id, ["path"] = "ui-evidence/" + file, ["status"] = "FAILED",
            ["observationUtc"] = finding?["lastUtc"] ?? DateTime.UtcNow.ToString("O"), ["observationFrame"] = finding?["lastFrame"] ?? Time.frameCount,
            ["captureUtc"] = DateTime.UtcNow.ToString("O"), ["captureFrame"] = Time.frameCount, ["screen"] = finding?["screen"] ?? screen,
            ["captureScene"] = SceneManager.GetActiveScene().name, ["currentObservedScreens"] = new JArray(observedScreens.OrderBy(value => value, StringComparer.Ordinal)) };
        Texture2D texture = null; long stamp = Clock.GetTimestamp();
        try
        {
            texture = ScreenCapture.CaptureScreenshotAsTexture();
            entry["captureUtc"] = DateTime.UtcNow.ToString("O"); entry["captureFrame"] = Time.frameCount;
            if (!texture) throw new IOException("Screen capture returned no image.");
            byte[] bytes = texture.EncodeToPNG();
            if (bytes.Length > 4 * 1024 * 1024 || imageBytes + bytes.Length > 24 * 1024 * 1024) throw new IOException("CAPTURE_BYTE_LIMIT");
            string folder = Path.Combine(directory, "ui-evidence"); Directory.CreateDirectory(folder);
            if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) throw new IOException("Capture directory link rejected.");
            using (var output = new FileStream(Path.Combine(folder, file), FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { output.Write(bytes, 0, bytes.Length); output.Flush(true); }
            imageBytes += bytes.Length; entry["bytes"] = bytes.Length; entry["status"] = "CAPTURED";
        }
        catch (Exception error) { entry["failureReason"] = error.GetType().Name + ":" + error.Message; partial = true; }
        finally { if (texture) UnityEngine.Object.Destroy(texture); captureCost += (Clock.GetTimestamp() - stamp) * 1000d / Clock.Frequency; }
        captures.Add(entry); if (finding != null) finding["screenshotId"] = id;
        // Other candidates in this sample may share this representative frame,
        // but their earlier observation time remains explicit.
        foreach (var item in findings.Values.Where(f => f["screenshotId"] == null && (int)f["lastFrame"] == Time.frameCount)) item["screenshotId"] = id;
        nextCapture = Time.realtimeSinceStartupAsDouble + 3;
    }
    private static string ObjectPath(Transform value) { var parts = new List<string>(); for (var t = value; t && parts.Count < 32; t = t.parent) parts.Add(t.name); parts.Reverse(); return string.Join("/", parts); }
    private static string ScreenName(Transform value)
    {
        for (var t = value; t; t = t.parent)
        {
            var type = t.GetComponents<MonoBehaviour>().FirstOrDefault(c => c && (c is UIFurniture || c is UIRestaurantAdmin || c is UIStaffTab || c is UIStaff || c is UIRecipeTab || c is FirstTutorial));
            if (type) return type.GetType().Name;
            if (t.name.StartsWith("QA UI diagnostic", StringComparison.Ordinal)) return "QA_CONTROLLED_UI";
        }
        return value.gameObject.scene.name == "Stage1" ? "STAGE1_MAIN" : value.gameObject.scene.name;
    }
    private static bool Animated(Transform value) => value.GetComponentInParent<Animator>() != null;
    internal void CreateDiagnostic()
    {
        if (purpose != "DIAGNOSTIC" || diagnosticRoot) return;
        diagnosticRoot = new GameObject("QA UI diagnostic (CONTROLLED)", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = diagnosticRoot.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 30000;
        var scaler = diagnosticRoot.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        TextMeshProUGUI Label(string name, string text, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)); go.transform.SetParent(diagnosticRoot.transform, false);
            var rt = go.GetComponent<RectTransform>(); rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1); rt.anchoredPosition = position; rt.sizeDelta = size;
            var label = go.GetComponent<TextMeshProUGUI>(); label.font = TMP_Settings.defaultFontAsset; label.fontSize = 24; label.text = text; label.color = Color.white; label.raycastTarget = false; return label;
        }
        Label("QA glyph missing", "Missing glyph: " + char.ConvertFromUtf32(0x10FFFF), new Vector2(24, -30), new Vector2(500, 42));
        var overflow = Label("QA overflow", "This controlled diagnostic text deliberately exceeds its bounded display area.", new Vector2(24, -82), new Vector2(90, 20)); overflow.overflowMode = TextOverflowModes.Truncate;
        var ellipsis = Label("QA expected ellipsis", "Expected ellipsis is not a defect", new Vector2(24, -120), new Vector2(100, 30)); ellipsis.overflowMode = TextOverflowModes.Ellipsis; diagnosticExpected.Add(ellipsis.transform.GetInstanceID());
        var fallback = Label("QA fallback normal", "Normal fallback: ABC", new Vector2(24, -160), new Vector2(500, 40));
        if (TMP_Settings.defaultFontAsset)
        {
            diagnosticFallback = UnityEngine.Object.Instantiate(TMP_Settings.defaultFontAsset);
            diagnosticFallback.name = "QA_EMPTY_PRIMARY_WITH_NORMAL_FALLBACK";
            diagnosticFallback.atlasPopulationMode = AtlasPopulationMode.Static;
            diagnosticFallback.characterTable.Clear();
            diagnosticFallback.fallbackFontAssetTable = new List<TMP_FontAsset> { TMP_Settings.defaultFontAsset };
            diagnosticFallback.ReadFontAssetDefinition(); fallback.font = diagnosticFallback;
        }
        RectTransform Button(string name, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(UnityEngine.UI.Button)); go.transform.SetParent(diagnosticRoot.transform, false);
            var rt = go.GetComponent<RectTransform>(); rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1); rt.anchoredPosition = position; rt.sizeDelta = size;
            go.GetComponent<Image>().color = Color.gray; return rt;
        }
        Button("QA offscreen button", new Vector2(Screen.width + 40, -60), new Vector2(100, 50));
        Button("QA covered button", new Vector2(24, -220), new Vector2(180, 44));
        var cover = new GameObject("QA blocking cover", typeof(RectTransform), typeof(Image)); cover.transform.SetParent(diagnosticRoot.transform, false); var coverRt = cover.GetComponent<RectTransform>(); coverRt.anchorMin = coverRt.anchorMax = new Vector2(0, 1); coverRt.pivot = new Vector2(0, 1); coverRt.anchoredPosition = new Vector2(24, -220); coverRt.sizeDelta = new Vector2(180, 44); cover.GetComponent<Image>().color = new Color(.8f, .1f, .1f, .9f);
        var expected = Label("QA source mismatch", "Observed diagnostic text", new Vector2(24, -280), new Vector2(500, 40)); expectedText[expected.GetInstanceID()] = "Expected diagnostic text";
        var background = Button("QA intended modal background", new Vector2(250, -220), new Vector2(150, 44)); expectedOcclusion.Add(background.GetInstanceID());
        var modal = new GameObject("QA intended modal overlay", typeof(RectTransform), typeof(Image)); modal.transform.SetParent(diagnosticRoot.transform, false);
        var modalRt = modal.GetComponent<RectTransform>(); modalRt.anchorMin = modalRt.anchorMax = new Vector2(0, 1); modalRt.pivot = new Vector2(0, 1); modalRt.anchoredPosition = new Vector2(250, -220); modalRt.sizeDelta = new Vector2(150, 44); modal.GetComponent<Image>().color = Color.blue;
        var viewport = new GameObject("QA expected scroll", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect)); viewport.transform.SetParent(diagnosticRoot.transform, false);
        var vr = viewport.GetComponent<RectTransform>(); vr.anchorMin = vr.anchorMax = new Vector2(0, 1); vr.pivot = new Vector2(0, 1); vr.anchoredPosition = new Vector2(450, -320); vr.sizeDelta = new Vector2(180, 35);
        var content = new GameObject("Content", typeof(RectTransform)); content.transform.SetParent(viewport.transform, false); var cr = content.GetComponent<RectTransform>(); cr.sizeDelta = new Vector2(180, 200); viewport.GetComponent<ScrollRect>().content = cr; viewport.GetComponent<ScrollRect>().viewport = vr;
        var scrollText = Label("QA expected scroll text", "Scrolling content outside the viewport is expected", Vector2.zero, new Vector2(180, 200)); scrollText.transform.SetParent(cr, false);
        diagnosticMotion = Button("QA expected animation", new Vector2(450, -365), new Vector2(100, 35)); diagnosticExpected.Add(diagnosticMotion.GetInstanceID());
    }
    internal JObject Summary() => new JObject { ["schemaVersion"] = 1, ["fileName"] = "ui-observations.json", ["purpose"] = purpose, ["status"] = !enabled ? "DISABLED" : samples == 0 ? "NOT_REACHED" : partial ? "PARTIAL" : "OBSERVED", ["samples"] = samples, ["findingCount"] = findings.Count, ["captureCount"] = captures.Count };
    private void Flush()
    {
        try { WriteReport(); }
        catch (Exception error) { partial = true; lastFailure = "OBSERVATION_OUTPUT_" + error.GetType().Name; }
    }
    private void WriteReport()
    {
        memoryEnd = GC.GetTotalMemory(false);
        var record = Summary(); record["runId"] = runId;
        record["observerVersion"] = "qa-ui-observation-v1"; record["lastFailure"] = lastFailure;
        record["limits"] = new JObject { ["sampleIntervalSeconds"] = 1, ["maxSamples"] = MaxSamples, ["maxNodesPerSample"] = MaxNodes, ["maxTextPerSample"] = 256, ["maxFindings"] = MaxFindings, ["maxCaptures"] = MaxCaptures, ["maxCaptureBytes"] = 24 * 1024 * 1024, ["maxMissingGlyphEventsRetained"] = MaxMissingGlyphs, ["maxControlledCases"] = 32 };
        record["observations"] = new JArray(findings.Values.Select(f => f.DeepClone())); record["screenshots"] = captures.DeepClone(); record["visitedScreens"] = new JArray(screens.Values.Select(s => s.DeepClone()));
        record["controlledCaseObservations"] = new JArray(controlledCases.Values.Select(value => value.DeepClone()));
        record["supportedScreens"] = new JArray("STAGE1_MAIN", "UIFurniture", "UIRestaurantAdmin", "UIStaffTab", "UIStaff", "UIRecipeTab", "FirstTutorial", "IntroScene", "QA_CONTROLLED_UI");
        record["performance"] = new JObject { ["samples"] = samples, ["totalCostMs"] = sampleCost, ["maxCostMs"] = maximumCost, ["meanCostMs"] = samples == 0 ? (JToken)JValue.CreateNull() : new JValue(sampleCost / samples), ["captureCostMs"] = captureCost,
            ["frames"] = totalFrames, ["actualElapsedSeconds"] = elapsed, ["frameObservedSeconds"] = frameTotal, ["frameClockBasis"] = "OBSERVER_OWN_REALTIME_INTERVAL_EXCLUDES_PRESTART_FRAME", ["meanFrameMs"] = totalFrames == 0 ? (JToken)JValue.CreateNull() : new JValue(frameTotal * 1000 / totalFrames), ["maxFrameMs"] = maxFrame * 1000, ["framesOver100ms"] = frameGaps, ["managedMemoryStartBytes"] = memoryStart, ["managedMemoryEndBytes"] = memoryEnd, ["imageBytes"] = imageBytes, ["textSamples"] = textSamples, ["textUnsettled"] = textUnsettled, ["fallbackResolvedCharacters"] = fallbackResolvedCharacters, ["missingGlyphEvents"] = missingGlyphEvents, ["missingGlyphEventsRetained"] = missingGlyphs.Count, ["missingGlyphCallbackCostMs"] = missingGlyphCallbackCost };
        record["scope"] = "Bounded QA Player observation only. UI candidates need review; center raycast is not full-button or gameplay success. Normal play dispatch is unchanged. No comprehensive semantic text, invisible source, mobile/device, or all-screen certification.";
        try { File.WriteAllText(Path.Combine(directory, "ui-observations.json"), record.ToString(Formatting.Indented), new System.Text.UTF8Encoding(false)); }
        catch (Exception error) { partial = true; lastFailure = "WRITE_" + error.GetType().Name; }
    }
    internal void Stop() { if (stopped) return; stopped = true; if (missingGlyphSubscribed) { TMP_Text.OnMissingCharacter -= OnMissingCharacter; missingGlyphSubscribed = false; } elapsed = Time.realtimeSinceStartupAsDouble - started; Flush(); missingGlyphs.Clear(); if (diagnosticRoot) UnityEngine.Object.Destroy(diagnosticRoot); if (diagnosticFallback) UnityEngine.Object.Destroy(diagnosticFallback); }
}
#endif
