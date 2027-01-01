#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Muks.UI;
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
    // Rebuilt each sample: avoid repeated ancestor/component searches in the
    // same settled frame without retaining a stale UI after pooling/navigation.
    private readonly Dictionary<int, string> screenIdentities = new Dictionary<int, string>();
    private readonly Dictionary<int, string> stableIdentities = new Dictionary<int, string>();
    private readonly Dictionary<int, TextContext> textContexts = new Dictionary<int, TextContext>();
    private readonly Dictionary<string, HashSet<string>> retainedTextContexts = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
    private sealed class TextContext
    {
        internal string key, sha, example, font, overflow, hashScope;
        internal int sourceLength;
        internal bool counter;
    }
    private readonly Dictionary<string, CostPart> costs = new Dictionary<string, CostPart>(StringComparer.Ordinal);
    private UINavigation[] navigations = Array.Empty<UINavigation>();
    private const int MaxRawCaptureBytes = 64 * 1024 * 1024, CaptureStopDrainMilliseconds = 2000;
    private Func<bool> ownershipProbe;
    private PendingCapture pendingCapture;
    private int deferredCaptureRequests, queuedCaptureEncodes, completedCaptureEncodes, discardedCaptureEncodes;
    private double captureRequestCost, captureCompletionCost, captureDrainCost;
    private sealed class PendingCapture
    {
        internal Task<EncodedCapture> task;
        internal JObject entry;
        internal double capturedAt;
    }
    private sealed class EncodedCapture
    {
        internal byte[] png;
        internal double encodingMs;
        internal int threadId;
        internal string startedUtc, completedUtc, failure;
    }
    private sealed class CostPart
    {
        internal double total, maximum;
        internal int calls;
        internal void Record(long stamp)
        { RecordMilliseconds((Clock.GetTimestamp() - stamp) * 1000d / Clock.Frequency); }
        internal void RecordMilliseconds(double ms) { total += ms; maximum = Math.Max(maximum, ms); calls++; }
        internal JObject ToJson() => new JObject { ["totalMs"] = total, ["maximumMs"] = maximum, ["calls"] = calls };
    }
    private void RecordCost(string name, long stamp)
    { if (!costs.TryGetValue(name, out var part)) { part = new CostPart(); costs.Add(name, part); } part.Record(stamp); }
    private void RecordCostMilliseconds(string name, double ms)
    { if (!costs.TryGetValue(name, out var part)) { part = new CostPart(); costs.Add(name, part); } part.RecordMilliseconds(ms); }
    private readonly Dictionary<string, JObject> findings = new Dictionary<string, JObject>(StringComparer.Ordinal);
    private readonly Dictionary<string, JObject> screens = new Dictionary<string, JObject>(StringComparer.Ordinal);
    private readonly Dictionary<string, JObject> controlledCases = new Dictionary<string, JObject>(StringComparer.Ordinal);
    private readonly Dictionary<string, JObject> partialReasons = new Dictionary<string, JObject>(StringComparer.Ordinal);
    private readonly Dictionary<string, JObject> occlusionPhases = new Dictionary<string, JObject>(StringComparer.Ordinal);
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
    private int duplicateTmpOverflowHits;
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
        ownershipProbe = owned;
        while (!stopped)
        {
            if (diagnosticMotion) diagnosticMotion.anchoredPosition = new Vector2(450 + 20 * Mathf.Sin(Time.realtimeSinceStartup * 1.7f), -365);
            yield return new WaitForEndOfFrame();
            if (stopped) yield break;
            bool current = false;
            try { current = owned(); } catch (Exception error) { lastFailure = "OWNERSHIP_PROBE_" + error.GetType().Name; }
            if (!current) { partial = true; lastFailure = lastFailure ?? "OWNERSHIP_NO_LONGER_CURRENT"; Stop(); yield break; }
            PumpCapture(false);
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
        samples++; identities.Clear(); screenIdentities.Clear(); stableIdentities.Clear(); textContexts.Clear();
        long stage = Clock.GetTimestamp();
        var safe = Screen.safeArea;
        var frame = new UiFrame { frame = Time.frameCount, t = Time.realtimeSinceStartupAsDouble - started,
            w = Screen.width, h = Screen.height, safe = new[] { safe.x, safe.y, safe.width, safe.height } };
        var canvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .Where(c => c.isRootCanvas && c.isActiveAndEnabled && c.gameObject.scene.IsValid()).OrderByDescending(c => c.sortingOrder).ToArray();
        var texts = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(Visible).Take(257).ToArray();
        var typedTextIds = new HashSet<int>(texts.Take(256).Select(text => text.transform.GetInstanceID()));
        navigations = UnityEngine.Object.FindObjectsByType<UINavigation>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .Where(value => value.isActiveAndEnabled && value.gameObject.scene.IsValid()).Take(16).ToArray();
        RecordCost("targetDiscovery", stage); stage = Clock.GetTimestamp();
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
        RecordCost("layoutAndOcclusion", stage); stage = Clock.GetTimestamp();
        partial |= frame.partial || frame.issues.Contains("ray_budget") || frame.issues.Contains("canvas_limit");
        if (frame.issues.Contains("ray_budget")) RecordPartialReason("CENTER_RAYCAST_BUDGET");
        if (frame.issues.Contains("canvas_limit")) RecordPartialReason("ROOT_CANVAS_LIMIT");
        if (frame.partial)
        {
            bool known = false;
            foreach (string code in new[] { "truncated", "gap", "missing_root", "missing_view" })
                if (frame.issues.Contains(code)) { RecordPartialReason("FRAME_" + code.ToUpperInvariant()); known = true; }
            if (!known) RecordPartialReason("FRAME_PARTIAL_DETAIL_NOT_RETAINED");
        }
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
                // The typed TMP pass below inspects this exact generated text
                // in this same sample and records the more specific result.
                // Keep generic overflow for legacy Text and unvisited TMP.
                if (code == "overflow" && typedTextIds.Contains(node.id) && target.GetComponent<TMP_Text>())
                { duplicateTmpOverflowHits++; continue; }
                string status = code == "tmp_unknown" || code.EndsWith("unknown", StringComparison.Ordinal) ? "INCOMPLETE" : "CANDIDATE";
                string context = "STRUCTURAL_CENTER_OR_GEOMETRY_REVIEW";
                string detail = "UiUxLab 구조 관측. 중심점 입력 경로·겹침은 실제 버튼 동작 성공을 확정하지 않습니다.";
                if ((code == "blocked" || code == "overlap") && expectedOcclusion.Contains(node.id))
                { status = "EXPECTED"; context = "CONTROLLED_INTENTIONAL_MODAL"; detail = "통제 진단에서 의도한 모달 입력 차단입니다."; }
                JObject navigationEvidence = null;
                if (status != "EXPECTED" && code == "blocked" && TryClassifyNavigationOcclusion(target, node, out string modalStatus, out string modalContext, out string modalDetail, out navigationEvidence))
                { status = modalStatus; context = modalContext; detail = modalDetail; }
                if (code == "overflow")
                {
                    var label = target.GetComponent<TMP_Text>();
                    if (label && (label.havePropertiesChanged || label.textInfo == null || label.maxVisibleCharacters < label.textInfo.characterCount))
                    { status = "INCOMPLETE"; context = "TEXT_GENERATION_OR_VISIBILITY_UNSETTLED"; detail = "텍스트 생성 또는 표시 글자 수 제한 중이어서 영역 초과를 확정하지 않습니다."; }
                    else if (label && (label.overflowMode == TextOverflowModes.Ellipsis || label.overflowMode == TextOverflowModes.ScrollRect || label.GetComponentInParent<ScrollRect>() != null))
                    { status = "EXPECTED"; context = "INTENTIONAL_ELLIPSIS_OR_SCROLL"; detail = "말줄임 또는 실제 스크롤 영역의 표시 제한입니다."; }
                }
                if ((code == "overlap" || code == "drift" || code == "flicker") && diagnosticExpected.Contains(node.id))
                { status = "EXPECTED"; context = "CONTROLLED_EXPECTED_ANIMATION"; detail = "정상 이동으로 명시한 통제 진단 사례입니다."; }
                var view = target.GetComponentInParent<UIView>();
                if (view && (view.VisibleState == VisibleState.Appearing || view.VisibleState == VisibleState.Disappearing))
                { status = "INCOMPLETE"; context = "NAVIGATION_TRANSITION_" + view.VisibleState; detail = "기존 게임 화면이 등장·퇴장 중이므로 정착 레이아웃 판정을 보류합니다."; }
                var item = Add(code == "safe" ? "UI_OUTSIDE_DISPLAY" : code == "clipped" ? "UI_CLIPPED" : code == "blocked" ? "UI_INPUT_OCCLUDED_CENTER" : "UI_" + code.ToUpperInvariant(),
                    status, target, detail, node.rect, context);
                if (item != null && node.rayHitId != 0 && identities.TryGetValue(node.rayHitId, out var hit) && hit)
                { item["inputHitTarget"] = ObjectPath(hit); item["inputHitStableTarget"] = StableTarget(hit); item["inputHitInstanceId"] = node.rayHitId; item["inputReceiverInstanceId"] = node.rayReceiverId; }
                if (item != null && navigationEvidence != null) item["navigationOcclusionEvidence"] = navigationEvidence;
                if (item != null && code == "safe") item["displayBoundaryEvidence"] = new JObject {
                    ["basis"] = "RECT_EXCEEDS_SAFE_DISPLAY_BOUNDARY", ["inputResult"] = node.rayHitId != 0 && node.rayReceiverId == node.id ? "CENTER_RECEIVER_IS_TARGET" : "NOT_PROVEN",
                    ["scope"] = "Bounds outside the display are observable; edge design intent and whole-button click success are not inferred." };
                if (item != null) { var animator = target.GetComponentInParent<Animator>(); item["activeAnimatorObserved"] = animator && animator.isActiveAndEnabled; }
            }
        }
        RecordCost("findingComposition", stage); stage = Clock.GetTimestamp();
        int textsThisSample = 0;
        foreach (var text in texts)
        { if (++textsThisSample > 256) { partial = true; break; } textSamples++; CheckText(text); screenNames.Add(ScreenName(text.transform)); }
        RecordCost("textInspectionAndFindingComposition", stage); stage = Clock.GetTimestamp();
        foreach (string screen in screenNames)
        {
            if (!screens.TryGetValue(screen, out var entry)) { entry = new JObject { ["id"] = screen, ["name"] = screen, ["samples"] = 0 }; screens.Add(screen, entry); }
            entry["samples"] = (int)entry["samples"] + 1;
        }
        string captureScreen = screenNames.OrderBy(x => x == "DontDestroyOnLoad" ? 1 : 0).ThenBy(x => x, StringComparer.Ordinal).FirstOrDefault(x => !capturedScreens.Contains(x));
        JObject issue = findings.Values.Where(f => (string)f["status"] != "EXPECTED" && f["screenshotId"] == null && (int)f["lastFrame"] == Time.frameCount)
            .OrderBy(f => (string)f["screen"] == "DontDestroyOnLoad" ? 1 : 0).FirstOrDefault();
        RecordCost("screenAndCaptureSelection", stage);
        if ((captureScreen != null || issue != null) && Time.realtimeSinceStartupAsDouble >= nextCapture)
        {
            if (captures.Count < MaxCaptures) { if (Capture(issue, captureScreen, screenNames) && captureScreen != null) capturedScreens.Add(captureScreen); }
            else { partial = true; lastFailure = "CAPTURE_LIMIT"; }
        }
    }
    private static bool Visible(TMP_Text text)
    {
        if (!text || !text.isActiveAndEnabled || text.color.a <= .001f || !text.gameObject.scene.IsValid()) return false;
        var renderer = text.GetComponent<CanvasRenderer>();
        return !renderer || renderer.GetInheritedAlpha() > .001f;
    }
    private void RecordPartialReason(string code)
    {
        if (!partialReasons.TryGetValue(code, out var reason))
        {
            if (partialReasons.Count >= 16) code = "ADDITIONAL_REASON_LIMIT";
            if (!partialReasons.TryGetValue(code, out reason))
            { reason = new JObject { ["code"] = code, ["sampleCount"] = 0, ["firstSample"] = samples, ["firstFrame"] = Time.frameCount }; partialReasons.Add(code, reason); }
        }
        reason["sampleCount"] = (int)reason["sampleCount"] + 1; reason["lastSample"] = samples; reason["lastFrame"] = Time.frameCount;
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
            var display = TextDisplayEvidence(text);
            string basis = (string)display["basis"];
            var finding = Add("TEXT_OVERFLOW", expected ? "EXPECTED" : "CANDIDATE", text.transform,
                expected ? "말줄임/스크롤 설정에 따른 표시 제한." : basis == "STRUCTURAL_OVERFLOW_ONLY_NO_CLIP_PROOF"
                    ? "텍스트 상자 구조상 초과입니다. 생성 글리프의 실제 잘림 근거가 없어 표시 문제는 미확정입니다."
                    : "생성된 문자의 생략 또는 활성 표시 경계 초과 근거가 있습니다. 의도된 표시인지 확인이 필요합니다.", context: expected ? "INTENTIONAL_ELLIPSIS_OR_SCROLL" : basis);
            if (finding != null) { finding["textDisplayEvidence"] = display; if (!expected && basis == "STRUCTURAL_OVERFLOW_ONLY_NO_CLIP_PROOF") finding["severity"] = "LOW"; }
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
                    "실제 생성 결과의 최종 글리프가 요청 문자와 다릅니다. 최초 폰트 표가 아니라 fallback을 적용한 생성 결과를 검사합니다.",
                    context: "FINAL_GLYPH_" + original.ToString("X") + "_TO_" + final.ToString("X"));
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
    private JObject Add(string rule, string status, Transform target, string detail, float[] rect = null, string context = null)
    {
        context = context ?? rule + "_" + status;
        var label = target.GetComponent<TMP_Text>();
        TextContext textContext = null;
        if (label && (rule.StartsWith("TEXT_", StringComparison.Ordinal) || rule == "UI_OVERFLOW"))
        {
            textContext = GetTextContext(label);
            string family = target.GetInstanceID() + "|" + rule + "|" + context;
            if (!retainedTextContexts.TryGetValue(family, out var contexts) && retainedTextContexts.Count < MaxFindings)
            { contexts = new HashSet<string>(StringComparer.Ordinal); retainedTextContexts.Add(family, contexts); }
            if (contexts == null || (!contexts.Contains(textContext.key) && contexts.Count >= 4))
            {
                partial = true; lastFailure = "TEXT_CONTEXT_LIMIT"; status = "INCOMPLETE";
                context += "|TEXT_CONTEXT_LIMIT"; detail = "같은 대상·규칙의 서로 다른 문자열 상황 4개를 넘어서 추가 상황의 판정을 보존하지 못했습니다.";
            }
            else { contexts.Add(textContext.key); context += "|" + textContext.key; }
        }
        // A generation-in-progress, intentional display and a settled anomaly
        // are distinct situations. Do not freeze later samples to the first
        // status seen for an instance/rule.
        string key = target.GetInstanceID() + "|" + rule + "|" + status + "|" + context;
        if (findings.TryGetValue(key, out var item))
        {
            item["lastUtc"] = DateTime.UtcNow.ToString("O"); item["lastFrame"] = Time.frameCount; item["count"] = (int)item["count"] + 1;
            if (textContext != null) { item["lastText"] = textContext.example; item["lastTextSourceSha256"] = textContext.sha; }
            return item;
        }
        if (findings.Count >= MaxFindings) { partial = true; lastFailure = "FINDING_LIMIT"; return null; }
        string now = DateTime.UtcNow.ToString("O");
        item = new JObject { ["id"] = "ui-" + (findings.Count + 1), ["rule"] = rule, ["status"] = status,
            ["scene"] = target.gameObject.scene.name, ["screen"] = ScreenName(target), ["target"] = ObjectPath(target), ["instanceId"] = target.GetInstanceID(),
            ["stableTarget"] = StableTarget(target), ["targetComponent"] = TargetComponent(target), ["contextKey"] = context,
            ["stableTargetSource"] = "HIERARCHY_NAME_SAME_NAME_SIBLING_ORDINAL",
            ["instanceGroupingRequired"] = StableTarget(target).IndexOf("(Clone)", StringComparison.Ordinal) >= 0,
            ["severity"] = status == "CONFIRMED" ? "HIGH" : status == "CANDIDATE" ? "REVIEW" : status == "EXPECTED" ? "INFO" : "UNKNOWN",
            ["classificationReason"] = detail,
            ["firstUtc"] = now, ["lastUtc"] = now, ["observationUtc"] = now, ["firstFrame"] = Time.frameCount, ["lastFrame"] = Time.frameCount, ["observationFrame"] = Time.frameCount,
            ["count"] = 1, ["detail"] = detail, ["text"] = label ? (label.text ?? "").Substring(0, Math.Min(160, (label.text ?? "").Length)) : null,
            ["font"] = label && label.font ? label.font.name : null, ["language"] = Application.systemLanguage.ToString(), ["languageSource"] = "APPLICATION_SYSTEM_LANGUAGE_NOT_ACTIVE_UI_LOCALE",
            ["resolution"] = new JArray(Screen.width, Screen.height), ["rect"] = rect == null ? null : new JArray(rect),
            ["controlledDiagnostic"] = purpose == "DIAGNOSTIC" && diagnosticRoot && target.IsChildOf(diagnosticRoot.transform) };
        if (textContext != null)
        {
            item["textSourceSha256"] = textContext.sha; item["lastTextSourceSha256"] = textContext.sha; item["lastText"] = textContext.example;
            item["textSourceHashScope"] = textContext.hashScope; item["textSourceLength"] = textContext.sourceLength;
            item["textContextMode"] = textContext.counter ? "NUMERIC_COUNTER_SHAPE_WITH_EXACT_FIRST_AND_LAST_SOURCE" : "EXACT_SOURCE_SHA256";
            item["overflowMode"] = textContext.overflow; item["textContextFont"] = textContext.font;
        }
        findings.Add(key, item); return item;
    }
    private TextContext GetTextContext(TMP_Text label)
    {
        int id = label.GetInstanceID(); if (textContexts.TryGetValue(id, out var known)) return known;
        string source = label.text ?? ""; int sourceLength = source.Length;
        if (source.Length > 4096) source = source.Substring(0, 4096);
        string sha;
        using (var digest = SHA256.Create()) sha = BitConverter.ToString(digest.ComputeHash(Encoding.UTF8.GetBytes(source))).Replace("-", "").ToLowerInvariant();
        bool digits = false, counter = source.Length > 0 && sourceLength <= 4096 && StableTarget(label.transform).IndexOf("(Clone)", StringComparison.Ordinal) < 0;
        var shape = new StringBuilder(); bool lastDigit = false;
        foreach (char c in source)
        {
            if (char.IsDigit(c)) { digits = true; if (!lastDigit) shape.Append('#'); lastDigit = true; }
            else { if (!char.IsWhiteSpace(c) && ".,:%+-/$₩¥€".IndexOf(c) < 0) counter = false; shape.Append(c); lastDigit = false; }
        }
        counter &= digits;
        known = new TextContext { sha = sha, example = source.Substring(0, Math.Min(160, source.Length)), counter = counter,
            font = label.font ? label.font.name : "NO_FONT", overflow = label.overflowMode.ToString(), sourceLength = sourceLength,
            hashScope = sourceLength > 4096 ? "PREFIX_4096_WITH_SOURCE_LENGTH" : "FULL_SOURCE" };
        known.key = "FONT=" + known.font + "|MODE=" + known.overflow + "|" + (counter ? "COUNTER=" + shape : "SOURCE=" + sha + "|LEN=" + sourceLength);
        textContexts[id] = known; return known;
    }
    private static JObject TextDisplayEvidence(TMP_Text text)
    {
        var evidence = new JObject { ["basis"] = "STRUCTURAL_OVERFLOW_ONLY_NO_CLIP_PROOF", ["isTextOverflowing"] = text.isTextOverflowing,
            ["isTextTruncated"] = text.isTextTruncated, ["overflowMode"] = text.overflowMode.ToString(),
            ["pixelVisibility"] = "NOT_OCR_OR_PIXEL_VERIFIED", ["scope"] = "Already-generated glyph geometry and active masks only; no forced layout, OCR or pixel classification." };
        if (text.isTextTruncated) evidence["basis"] = "GENERATED_TEXT_TRUNCATED";
        var canvas = text.canvas ? text.canvas.rootCanvas : null;
        Camera camera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        if (!canvas || (canvas.renderMode != RenderMode.ScreenSpaceOverlay && !camera)) { evidence["geometryStatus"] = "PROJECTION_UNCONFIRMED"; return evidence; }
        Rect clip = camera ? camera.pixelRect : new Rect(0, 0, Screen.width, Screen.height);
        int masks = 0, depth = 0;
        var corners = new Vector3[4];
        Func<RectTransform, Vector4, Rect> projected = (rt, padding) => {
            if (padding == Vector4.zero) rt.GetWorldCorners(corners);
            else { var local = rt.rect; float leftEdge = local.xMin + padding.x, bottomEdge = local.yMin + padding.y, rightEdge = Mathf.Max(leftEdge, local.xMax - padding.z), topEdge = Mathf.Max(bottomEdge, local.yMax - padding.w);
                corners[0] = rt.TransformPoint(leftEdge, bottomEdge, 0); corners[1] = rt.TransformPoint(leftEdge, topEdge, 0); corners[2] = rt.TransformPoint(rightEdge, topEdge, 0); corners[3] = rt.TransformPoint(rightEdge, bottomEdge, 0); }
            float left = float.PositiveInfinity, bottom = float.PositiveInfinity, right = float.NegativeInfinity, top = float.NegativeInfinity;
            foreach (var corner in corners) { Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, corner); left = Mathf.Min(left, point.x); bottom = Mathf.Min(bottom, point.y); right = Mathf.Max(right, point.x); top = Mathf.Max(top, point.y); }
            return Rect.MinMaxRect(left, bottom, right, top); };
        Rect textRect = projected(text.rectTransform, Vector4.zero);
        evidence["textRectScreen"] = new JArray(textRect.x, textRect.y, textRect.width, textRect.height);
        bool readMasks = !(text is MaskableGraphic maskable) || maskable.maskable;
        for (var ancestor = text.transform.parent; ancestor && ++depth <= 32; ancestor = ancestor.parent)
        {
            var sorting = ancestor.GetComponent<Canvas>(); if (sorting && sorting.overrideSorting) readMasks = false;
            if (!readMasks) continue;
            var rect = ancestor as RectTransform; if (!rect) continue;
            var rectMask = ancestor.GetComponent<RectMask2D>(); var mask = ancestor.GetComponent<Mask>();
            if (!(rectMask && rectMask.isActiveAndEnabled) && !(mask && mask.isActiveAndEnabled && mask.graphic && mask.graphic.isActiveAndEnabled)) continue;
            Rect area = projected(rect, rectMask && rectMask.isActiveAndEnabled ? rectMask.padding : Vector4.zero); masks++;
            clip = Rect.MinMaxRect(Mathf.Max(clip.xMin, area.xMin), Mathf.Max(clip.yMin, area.yMin), Mathf.Min(clip.xMax, area.xMax), Mathf.Min(clip.yMax, area.yMax));
        }
        if (text.overflowMode == TextOverflowModes.Masking) { masks++; clip = Rect.MinMaxRect(Mathf.Max(clip.xMin, textRect.xMin), Mathf.Max(clip.yMin, textRect.yMin), Mathf.Min(clip.xMax, textRect.xMax), Mathf.Min(clip.yMax, textRect.yMax)); }
        float x = float.PositiveInfinity, y = float.PositiveInfinity, xmax = float.NegativeInfinity, ymax = float.NegativeInfinity;
        int count = 0, total = Math.Min(text.textInfo.characterCount, text.textInfo.characterInfo.Length);
        for (int i = 0; i < total && i < 1024; i++)
        {
            var character = text.textInfo.characterInfo[i]; if (!character.isVisible) continue;
            for (int vertexIndex = 0; vertexIndex < 2; vertexIndex++)
            { Vector3 vertex = vertexIndex == 0 ? character.bottomLeft : character.topRight; Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, text.transform.TransformPoint(vertex)); x = Mathf.Min(x, point.x); y = Mathf.Min(y, point.y); xmax = Mathf.Max(xmax, point.x); ymax = Mathf.Max(ymax, point.y); }
            count++;
        }
        evidence["activeMaskCount"] = masks; evidence["visibleClipRectScreen"] = new JArray(clip.x, clip.y, clip.width, clip.height);
        evidence["generatedVisibleGlyphsChecked"] = count; evidence["geometryStatus"] = total > 1024 || depth > 32 ? "BOUNDED_INCOMPLETE" : "OBSERVED";
        if (count > 0)
        {
            var bounds = Rect.MinMaxRect(x, y, xmax, ymax); evidence["generatedGlyphBoundsScreen"] = new JArray(bounds.x, bounds.y, bounds.width, bounds.height);
            bool cut = bounds.xMin < clip.xMin - .5f || bounds.yMin < clip.yMin - .5f || bounds.xMax > clip.xMax + .5f || bounds.yMax > clip.yMax + .5f;
            evidence["generatedGlyphOutsideActiveClip"] = cut;
            if (cut) evidence["basis"] = "GENERATED_GLYPH_EXCEEDS_ACTIVE_CLIP";
        }
        return evidence;
    }
    private bool TryClassifyNavigationOcclusion(Transform target, UiNode node, out string status, out string context, out string detail, out JObject evidence)
    {
        status = null; context = null; detail = null; evidence = null;
        if (node.rayHitId == 0 || !identities.TryGetValue(node.rayHitId, out var hit) || !hit) return false;
        var owner = hit.GetComponentInParent<UIView>();
        if (!owner || !owner.isActiveAndEnabled) return false;
        evidence = new JObject { ["hitOwnerType"] = owner.GetType().FullName, ["hitOwnerInstanceId"] = owner.GetInstanceID(),
            ["hitOwnerState"] = owner.VisibleState.ToString(), ["hitInstanceId"] = node.rayHitId, ["receiverInstanceId"] = node.rayReceiverId,
            ["hitInsideOwner"] = hit.IsChildOf(owner.transform), ["targetInsideOwner"] = target.IsChildOf(owner.transform) };
        foreach (var navigation in navigations)
            if (navigation && !navigation.IsViewsInactive && ReferenceEquals(navigation.FirstView, owner))
            {
                evidence["navigationType"] = navigation.GetType().FullName; evidence["navigationInstanceId"] = navigation.GetInstanceID();
                evidence["topViewType"] = owner.GetType().FullName; evidence["topViewInstanceId"] = owner.GetInstanceID(); evidence["topViewStableTarget"] = StableTarget(owner.transform);
                evidence["topViewState"] = owner.VisibleState.ToString(); evidence["hitInsideTopView"] = hit.IsChildOf(owner.transform); evidence["targetInsideTopView"] = target.IsChildOf(owner.transform);
                if (target.IsChildOf(owner.transform)) return false;
                // Read the real shop readiness contract; never match the name of a blocker.
                bool? ready = owner is UIRestaurantAdmin admin ? admin.IsReadyForDetail : (bool?)null;
                evidence["topViewDetailReady"] = ready.HasValue ? (JToken)new JValue(ready.Value) : JValue.CreateNull();
                bool transition = owner.VisibleState == VisibleState.Appearing || owner.VisibleState == VisibleState.Disappearing || ready == false;
                if (transition)
                {
                    string key = owner.GetInstanceID() + "|" + node.rayHitId;
                    if (!occlusionPhases.TryGetValue(key, out var phase) && occlusionPhases.Count < 64)
                    { phase = new JObject { ["firstSample"] = samples, ["lastSample"] = -1, ["samples"] = 0 }; occlusionPhases.Add(key, phase); }
                    if (phase != null)
                    {
                        if ((int)phase["lastSample"] < samples - 1) { phase["samples"] = 0; phase["firstSample"] = samples; }
                        if ((int)phase["lastSample"] != samples) phase["samples"] = (int)phase["samples"] + 1;
                        phase["lastSample"] = samples; evidence["transitionObservation"] = phase.DeepClone();
                    }
                    bool persists = owner.VisibleState == VisibleState.Appeared && ready == false && ((int?)phase?["samples"] ?? 0) >= 3;
                    status = persists ? "CANDIDATE" : "INCOMPLETE";
                    context = (persists ? "PERSISTING_TOP_VIEW_NOT_READY" : "TOP_NAVIGATION_TRANSITION") + "|" + StableTarget(owner.transform) + "|HIT=" + node.rayHitId;
                    detail = persists ? "최상위 화면은 등장 완료지만 실제 조작 준비 조건이 여러 샘플에서 충족되지 않았습니다. 지속 차단 검토 후보입니다."
                        : "실제 최상위 화면의 전환·조작 준비 중 배경 입력 차단입니다. 정착 후 결함 판정을 보류합니다.";
                }
                else if (owner.VisibleState == VisibleState.Appeared)
                {
                    occlusionPhases.Remove(owner.GetInstanceID() + "|" + node.rayHitId);
                    status = "EXPECTED"; context = "TOP_NAVIGATION_VIEW_OCCLUSION|" + StableTarget(owner.transform);
                    detail = "실제 최상위 탐색 화면의 입력 그래픽이 다른 화면의 중심점을 가렸습니다. 배경 입력 차단 자체를 결함으로 세지 않습니다.";
                }
                else return false;
                return true;
            }
        return false;
    }
    private static string TargetComponent(Transform target)
    {
        var label = target.GetComponent<TMP_Text>(); if (label) return label.GetType().FullName;
        var control = target.GetComponent<Selectable>(); if (control) return control.GetType().FullName;
        var click = target.GetComponent(typeof(UnityEngine.EventSystems.IPointerClickHandler));
        return click ? click.GetType().FullName : target.GetType().FullName;
    }
    private string StableTarget(Transform value)
    {
        int id = value.GetInstanceID(); if (stableIdentities.TryGetValue(id, out var known)) return known;
        var parts = new List<string>();
        for (var t = value; t && parts.Count < 32; t = t.parent)
        {
            int ordinal = 0;
            if (t.parent) for (int i = 0; i < t.GetSiblingIndex(); i++) if (t.parent.GetChild(i).name == t.name) ordinal++;
            parts.Add(t.name.Replace("/", "∕") + "[" + ordinal + "]");
        }
        parts.Reverse(); known = value.gameObject.scene.name + ":" + string.Join("/", parts); stableIdentities[id] = known; return known;
    }
    private bool Capture(JObject finding, string screen, IEnumerable<string> observedScreens)
    {
        if (stopped) return false;
        if (pendingCapture != null)
        { deferredCaptureRequests++; partial = true; lastFailure = "CAPTURE_QUEUE_BUSY"; return false; }
        string id = "capture-" + (captures.Count + 1), file = id + ".png";
        var entry = new JObject { ["id"] = id, ["path"] = "ui-evidence/" + file, ["status"] = "PENDING_ENCODING",
            ["observationUtc"] = finding?["lastUtc"] ?? DateTime.UtcNow.ToString("O"), ["observationFrame"] = finding?["lastFrame"] ?? Time.frameCount,
            ["captureUtc"] = DateTime.UtcNow.ToString("O"), ["captureFrame"] = Time.frameCount, ["screen"] = finding?["screen"] ?? screen,
            ["captureScene"] = SceneManager.GetActiveScene().name, ["currentObservedScreens"] = new JArray(observedScreens.OrderBy(value => value, StringComparer.Ordinal)) };
        Texture2D texture = null; long stamp = Clock.GetTimestamp(), stage = stamp;
        try
        {
            texture = ScreenCapture.CaptureScreenshotAsTexture();
            double readback = (Clock.GetTimestamp() - stage) * 1000d / Clock.Frequency;
            RecordCost("captureReadback", stage); entry["readbackMs"] = readback;
            entry["captureUtc"] = DateTime.UtcNow.ToString("O"); entry["captureFrame"] = Time.frameCount;
            double capturedAt = Time.realtimeSinceStartupAsDouble;
            if (!texture) throw new IOException("Screen capture returned no image.");
            stage = Clock.GetTimestamp();
            // This overload returns an owned byte[] copy, not a NativeArray
            // pointing to Texture memory. Freeze all Unity-derived values on
            // the main thread before the Texture is destroyed below.
            if ((long)texture.width * texture.height > MaxRawCaptureBytes / 4L) throw new IOException("CAPTURE_RAW_PIXEL_LIMIT");
            byte[] pixels = texture.GetRawTextureData();
            if (pixels == null || pixels.Length == 0 || pixels.Length > MaxRawCaptureBytes) throw new IOException("CAPTURE_RAW_BYTE_LIMIT");
            var format = texture.graphicsFormat; uint width = (uint)texture.width, height = (uint)texture.height;
            entry["rawCopyMs"] = (Clock.GetTimestamp() - stage) * 1000d / Clock.Frequency; RecordCost("captureRawCopy", stage);
            entry["rawBytes"] = pixels.Length; entry["width"] = width; entry["height"] = height; entry["graphicsFormat"] = format.ToString();
            entry["workerQueuedUtc"] = DateTime.UtcNow.ToString("O");
            // EncodeArrayToPNG is documented thread-safe in Unity 6000.0.
            // The static worker receives no Texture, Unity Object, JObject,
            // game state, observer reference or file path, and never writes.
            pendingCapture = new PendingCapture { entry = entry, capturedAt = capturedAt,
                task = Task.Run(() => EncodeCapture(pixels, format, width, height)) };
            queuedCaptureEncodes++;
        }
        catch (Exception error) { entry["status"] = "FAILED"; entry["failureReason"] = error.GetType().Name + ":" + error.Message; partial = true; }
        finally
        {
            if (texture) UnityEngine.Object.Destroy(texture);
            double cost = (Clock.GetTimestamp() - stamp) * 1000d / Clock.Frequency; captureRequestCost += cost; captureCost += cost;
            entry["requestMainThreadMs"] = cost; entry["totalSynchronousMs"] = cost;
            entry["measurementScope"] = "SUM_OF_MAIN_THREAD_REQUEST_AND_COMPLETION_COST_IN_DIFFERENT_FRAMES";
        }
        captures.Add(entry); if (finding != null) finding["screenshotId"] = id;
        // Other candidates in this sample may share this representative frame,
        // but their earlier observation time remains explicit.
        foreach (var item in findings.Values.Where(f => f["screenshotId"] == null && (int)f["lastFrame"] == Time.frameCount)) item["screenshotId"] = id;
        nextCapture = Time.realtimeSinceStartupAsDouble + 3;
        return true;
    }
    private static EncodedCapture EncodeCapture(byte[] pixels, UnityEngine.Experimental.Rendering.GraphicsFormat format, uint width, uint height)
    {
        var result = new EncodedCapture { startedUtc = DateTime.UtcNow.ToString("O"), threadId = System.Threading.Thread.CurrentThread.ManagedThreadId };
        long stamp = Clock.GetTimestamp();
        try { result.png = ImageConversion.EncodeArrayToPNG(pixels, format, width, height); }
        catch (Exception error) { result.failure = error.GetType().Name + ":" + error.Message; }
        finally { result.encodingMs = (Clock.GetTimestamp() - stamp) * 1000d / Clock.Frequency; result.completedUtc = DateTime.UtcNow.ToString("O"); }
        return result;
    }
    private void PumpCapture(bool drain)
    {
        var work = pendingCapture; if (work == null) return;
        if (!work.task.IsCompleted)
        {
            if (!drain) return;
            long wait = Clock.GetTimestamp(); bool complete;
            try { complete = work.task.Wait(CaptureStopDrainMilliseconds); }
            catch (Exception) { complete = work.task.IsCompleted; }
            double waitMs = (Clock.GetTimestamp() - wait) * 1000d / Clock.Frequency;
            captureDrainCost += waitMs; RecordCostMilliseconds("captureStopDrainWait", waitMs); work.entry["stopDrainWaitMs"] = waitMs;
            if (!complete)
            {
                // Pure encoding may finish later, but has no route to files or
                // observer state. Discarding the only main-thread work item
                // prevents any deferred write after this bounded Stop.
                work.entry["status"] = "INCOMPLETE_ENCODING_DRAIN_TIMEOUT";
                work.entry["failureReason"] = "No image file was written; pure worker result discarded after bounded Stop drain.";
                partial = true; lastFailure = "CAPTURE_DRAIN_LIMIT"; discardedCaptureEncodes++; pendingCapture = null; return;
            }
        }
        long stamp = Clock.GetTimestamp();
        completedCaptureEncodes++;
        try
        {
            EncodedCapture result = work.task.GetAwaiter().GetResult();
            work.entry["workerStartedUtc"] = result.startedUtc; work.entry["encodingCompletedUtc"] = result.completedUtc;
            work.entry["workerThreadId"] = result.threadId; work.entry["encodingMs"] = result.encodingMs;
            RecordCostMilliseconds("workerImageEncoding", result.encodingMs);
            if (result.failure != null) throw new IOException("PNG_ENCODING_FAILED:" + result.failure);
            if (result.png == null || result.png.Length == 0 || result.png.Length > 4 * 1024 * 1024 || imageBytes + result.png.Length > 24 * 1024 * 1024) throw new IOException("CAPTURE_BYTE_LIMIT");
            bool current = false; try { current = ownershipProbe != null && ownershipProbe(); } catch (Exception) { }
            if (!current) throw new IOException("CAPTURE_OWNERSHIP_NO_LONGER_CURRENT");
            long write = Clock.GetTimestamp();
            string folder = Path.Combine(directory, "ui-evidence"); Directory.CreateDirectory(folder);
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0 || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) throw new IOException("Capture directory link rejected.");
            string file = (string)work.entry["id"] + ".png";
            using (var output = new FileStream(Path.Combine(folder, file), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            { output.Write(result.png, 0, result.png.Length); output.Flush(true); }
            work.entry["writeMs"] = (Clock.GetTimestamp() - write) * 1000d / Clock.Frequency; RecordCost("imageWriteAndDurableFlush", write);
            imageBytes += result.png.Length; work.entry["bytes"] = result.png.Length; work.entry["status"] = "CAPTURED";
            work.entry["fileWrittenUtc"] = DateTime.UtcNow.ToString("O");
        }
        catch (Exception error) { work.entry["status"] = "FAILED"; work.entry["failureReason"] = error.GetType().Name + ":" + error.Message; partial = true; }
        finally
        {
            double cost = (Clock.GetTimestamp() - stamp) * 1000d / Clock.Frequency; captureCompletionCost += cost; captureCost += cost;
            RecordCostMilliseconds("captureCompletionPump", cost); work.entry["completionMainThreadMs"] = cost;
            work.entry["totalSynchronousMs"] = ((double?)work.entry["requestMainThreadMs"] ?? 0) + cost;
            work.entry["resultAppliedUtc"] = DateTime.UtcNow.ToString("O"); work.entry["resultAppliedFrame"] = Time.frameCount;
            work.entry["captureToResultAppliedSeconds"] = Time.realtimeSinceStartupAsDouble - work.capturedAt;
            work.entry["captureToResultAppliedBasis"] = "READBACK_RETURN_TO_MAIN_THREAD_RESULT_APPLICATION";
            work.task.Dispose();
            pendingCapture = null;
        }
    }
    private static string ObjectPath(Transform value) { var parts = new List<string>(); for (var t = value; t && parts.Count < 32; t = t.parent) parts.Add(t.name); parts.Reverse(); return string.Join("/", parts); }
    private string ScreenName(Transform value)
    {
        var visited = new List<int>(); string name = null;
        for (var t = value; t; t = t.parent)
        {
            int id = t.GetInstanceID();
            if (screenIdentities.TryGetValue(id, out name)) break;
            visited.Add(id);
            var type = t.GetComponents<MonoBehaviour>().FirstOrDefault(c => c && (c is UIFurniture || c is UIRestaurantAdmin || c is UIStaffTab || c is UIStaff || c is UIRecipeTab || c is FirstTutorial));
            if (type) { name = type.GetType().Name; break; }
            if (t.name.StartsWith("QA UI diagnostic", StringComparison.Ordinal)) { name = "QA_CONTROLLED_UI"; break; }
        }
        if (name == null) name = value.gameObject.scene.name == "Stage1" ? "STAGE1_MAIN" : value.gameObject.scene.name;
        foreach (int id in visited) screenIdentities[id] = name;
        return name;
    }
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
        long stamp = Clock.GetTimestamp();
        try { WriteReport(); }
        catch (Exception error) { partial = true; lastFailure = "OBSERVATION_OUTPUT_" + error.GetType().Name; }
        finally { RecordCost("reportOutput", stamp); }
    }
    private void WriteReport()
    {
        memoryEnd = GC.GetTotalMemory(false);
        var record = Summary(); record["runId"] = runId;
        record["observerVersion"] = "qa-ui-observation-v4"; record["lastFailure"] = lastFailure;
        record["partialReasons"] = new JArray(partialReasons.Values.Select(value => value.DeepClone()));
        record["partialReasonsScope"] = "Compact per-sample frame/budget reasons only, not a full UI dump. Other exceptions/capture/context limits remain in lastFailure, capture entries and contextLimits. Empty legacy reasons do not prove complete observation.";
        record["deduplication"] = new JObject { ["skippedDuplicateTmpOverflowHits"] = duplicateTmpOverflowHits,
            ["basis"] = "Only generic TMP overflow whose same visible target is scheduled for the typed generated-text check in that sample. Typed results remain; sampling frequency and caps are unchanged." };
        record["contextLimits"] = new JObject { ["maxDistinctTextContextsPerTargetRuleSituation"] = 4,
            ["numericCounters"] = "Only non-cloned strings containing digits and numeric punctuation/whitespace/currency symbols use a counter shape; exact first/last source hashes and examples are retained. Other text uses source SHA-256 (prefix and length explicitly marked above 4096 characters).",
            ["clonedTargets"] = "instanceGroupingRequired keeps cloned rows separate because hierarchy alone does not prove bound-product identity." };
        record["limits"] = new JObject { ["sampleIntervalSeconds"] = 1, ["maxSamples"] = MaxSamples, ["maxNodesPerSample"] = MaxNodes, ["maxTextPerSample"] = 256, ["maxFindings"] = MaxFindings, ["maxCaptures"] = MaxCaptures, ["maxCaptureBytes"] = 24 * 1024 * 1024, ["maxMissingGlyphEventsRetained"] = MaxMissingGlyphs, ["maxControlledCases"] = 32 };
        record["limits"]["maxPendingCaptureEncodes"] = 1; record["limits"]["maxRawCaptureBytes"] = MaxRawCaptureBytes; record["limits"]["captureStopDrainMilliseconds"] = CaptureStopDrainMilliseconds;
        record["captureQueue"] = new JObject { ["pending"] = pendingCapture != null, ["admissionClosed"] = stopped, ["deferredRequests"] = deferredCaptureRequests,
            ["queuedEncodes"] = queuedCaptureEncodes, ["completedEncodes"] = completedCaptureEncodes, ["discardedOnStop"] = discardedCaptureEncodes,
            ["workerScope"] = "Thread-safe ImageConversion.EncodeArrayToPNG on a copied byte array only. No Texture/Unity Object/JObject/game/file access. Image writes and result publication occur only in the main-thread pump.",
            ["stopScope"] = "Stop closes capture admission, waits at most the stated drain limit for one pure encoder, then publishes or discards it. A discarded worker cannot write later." };
        record["observations"] = new JArray(findings.Values.Select(f => f.DeepClone())); record["screenshots"] = captures.DeepClone(); record["visitedScreens"] = new JArray(screens.Values.Select(s => s.DeepClone()));
        record["controlledCaseObservations"] = new JArray(controlledCases.Values.Select(value => value.DeepClone()));
        record["supportedScreens"] = new JArray("STAGE1_MAIN", "UIFurniture", "UIRestaurantAdmin", "UIStaffTab", "UIStaff", "UIRecipeTab", "FirstTutorial", "IntroScene", "QA_CONTROLLED_UI");
        record["performance"] = new JObject { ["samples"] = samples, ["totalCostMs"] = sampleCost, ["maxCostMs"] = maximumCost, ["meanCostMs"] = samples == 0 ? (JToken)JValue.CreateNull() : new JValue(sampleCost / samples), ["captureCostMs"] = captureCost,
            ["frames"] = totalFrames, ["actualElapsedSeconds"] = elapsed, ["frameObservedSeconds"] = frameTotal, ["frameClockBasis"] = "OBSERVER_OWN_REALTIME_INTERVAL_EXCLUDES_PRESTART_FRAME", ["meanFrameMs"] = totalFrames == 0 ? (JToken)JValue.CreateNull() : new JValue(frameTotal * 1000 / totalFrames), ["maxFrameMs"] = maxFrame * 1000, ["framesOver100ms"] = frameGaps, ["managedMemoryStartBytes"] = memoryStart, ["managedMemoryEndBytes"] = memoryEnd, ["imageBytes"] = imageBytes, ["textSamples"] = textSamples, ["textUnsettled"] = textUnsettled, ["fallbackResolvedCharacters"] = fallbackResolvedCharacters, ["missingGlyphEvents"] = missingGlyphEvents, ["missingGlyphEventsRetained"] = missingGlyphs.Count, ["missingGlyphCallbackCostMs"] = missingGlyphCallbackCost };
        var performance = (JObject)record["performance"];
        performance["measurementScope"] = "MAIN_THREAD_SYNCHRONOUS_SAMPLE_WALL_CLOCK";
        performance["measurementDetail"] = "Stopwatch around Sample after WaitForEndOfFrame; includes synchronous readback, owned raw byte copy and one encoder task admission. Excludes worker encoding, completion-pump writes, Stop drain wait, reportOutput, yielding wait and TMP callback. GPU/OS scheduling waits inside synchronous calls are wall time, not separately measured CPU busy time. Not the same accounting boundary as observer v1/v2 totalCostMs.";
        performance["captureRequestMainThreadMs"] = captureRequestCost;
        performance["captureCompletionMainThreadMs"] = captureCompletionCost;
        performance["captureStopDrainWaitMs"] = captureDrainCost;
        performance["captureCostScope"] = "captureCostMs is request-main-thread plus completion-main-thread cost across different frames. Request cost is inside totalCostMs; completion cost is outside totalCostMs. Worker encoding and Stop wait are separate; do not sum overlapping stages.";
        performance["stages"] = new JObject(costs.Select(pair => new JProperty(pair.Key, pair.Value.ToJson())));
        performance["stageScope"] = new JObject {
            ["targetDiscovery"] = "Active root canvases, visible TMP labels and existing navigation lookup; original sampling caps unchanged.",
            ["layoutAndOcclusion"] = "Read-only UiSampler geometry/center raycasts plus UiHistory inspection.",
            ["findingComposition"] = "Structural classification, controlled-case evidence and finding records.",
            ["textInspectionAndFindingComposition"] = "Already-generated TMP inspection, controlled-case evidence and text finding records.",
            ["screenAndCaptureSelection"] = "Visited-screen records and representative capture choice.",
            ["captureReadback"] = "Synchronous ScreenCapture.CaptureScreenshotAsTexture including any internal GPU wait; subset of captureCostMs and totalCostMs.",
            ["captureRawCopy"] = "Main-thread owned GetRawTextureData byte copy and frozen format/dimensions; subset of captureCostMs and totalCostMs.",
            ["workerImageEncoding"] = "Thread-safe EncodeArrayToPNG worker wall time. May overlap gameplay; outside main-thread totalCostMs and captureCostMs.",
            ["captureCompletionPump"] = "Main-thread completed-result checks, file write and metadata application; outside totalCostMs, inside captureCostMs.",
            ["imageWriteAndDurableFlush"] = "Owned directory checks, CreateNew write and Flush(true); subset of captureCompletionPump and captureCostMs, outside totalCostMs.",
            ["captureStopDrainWait"] = "At most one bounded Stop wait for the pure encoder; outside totalCostMs and captureCostMs. A wait duration is not CPU busy time.",
            ["reportOutput"] = "Completed earlier JSON construction/serialization/write calls, separate from totalCostMs; this currently serializing output is not included in its own cost." };
        performance["asynchronousWork"] = queuedCaptureEncodes == 0 ? "NONE_STARTED" : "ONE_BOUNDED_PURE_PNG_ENCODER_NO_FILE_WRITES";
        record["scope"] = "Bounded QA Player observation only. UI candidates need review; center raycast is not full-button or gameplay success. Normal play dispatch is unchanged. No comprehensive semantic text, invisible source, mobile/device, or all-screen certification.";
        try { File.WriteAllText(Path.Combine(directory, "ui-observations.json"), record.ToString(Formatting.Indented), new System.Text.UTF8Encoding(false)); }
        catch (Exception error) { partial = true; lastFailure = "WRITE_" + error.GetType().Name; }
    }
    internal void Stop()
    {
        if (stopped) return; stopped = true;
        if (missingGlyphSubscribed) { TMP_Text.OnMissingCharacter -= OnMissingCharacter; missingGlyphSubscribed = false; }
        PumpCapture(true);
        elapsed = Time.realtimeSinceStartupAsDouble - started; Flush(); missingGlyphs.Clear();
        if (diagnosticRoot) UnityEngine.Object.Destroy(diagnosticRoot); if (diagnosticFallback) UnityEngine.Object.Destroy(diagnosticFallback);
    }
}
#endif
