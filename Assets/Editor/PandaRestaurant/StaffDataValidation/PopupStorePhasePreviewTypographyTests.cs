#if UNITY_EDITOR
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using Host = PopupStorePhasePreviewIntegrationTests.Host;

/// <summary>Approved-font geometry checks at both reference pixel scales; not a GameView screenshot assertion.</summary>
public sealed class PopupStorePhasePreviewTypographyTests
{
    [TestCase(0)] [TestCase(50)] [TestCase(100)] [TestCase(150)] [TestCase(199)] [TestCase(200)]
    public void CumulativeScoreUsesTheWholeAuthoredTrackFromLeftToRight(int points)
    {
        var catalog = Resources.Load<PopupStoreMaterialCatalog>("UI/PopupStore/PopupStoreMaterials");
        Assert.That(PopupStorePhasePreviewSettings.CreateProposalV1().TryCreateSnapshot(catalog,
            out var profile, out var scoring, out var error), Is.True, error);
        using (var h = new PopupStorePhasePreviewNavigationTests.Harness(true, true, profile, scoring))
        {
            var session = h.Preview.Session;
            // Intermediate scores unavailable through normal packing are isolated model inputs only.
            if (points > 0) Assert.That(session.TryRecordPacking(new PopupStorePhasePackingEvidence(
                session.BusinessSessionId, session.PhaseRunId, "qa-order", "qa-receipt", points)), Is.True);
            h.Preview.RenderHud();
            var fill = h.Root.GetComponentsInChildren<UnityEngine.UI.Image>(true).Single(x => x.name == "Grade Progress Fill");
            var track = (RectTransform)fill.transform.parent;
            Assert.That(fill.fillAmount, Is.EqualTo(points / 200f).Within(.00001f));
            Assert.That(fill.type, Is.EqualTo(UnityEngine.UI.Image.Type.Filled));
            Assert.That(fill.fillMethod, Is.EqualTo(UnityEngine.UI.Image.FillMethod.Horizontal));
            Assert.That(fill.fillOrigin, Is.EqualTo((int)UnityEngine.UI.Image.OriginHorizontal.Left));
            foreach (float width in new[] { 455.68f, 565f, 650f })
            {
                track.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                Assert.That(track.rect.width - fill.rectTransform.rect.width, Is.EqualTo(17.26f).Within(.05f));
                using (var mesh = new UnityEngine.UI.VertexHelper())
                {
                    fill.GetComponent<PopupStorePaddedFillVisual>().ModifyMesh(mesh);
                    if (points == 0) { Assert.That(mesh.currentVertCount, Is.Zero); continue; }
                    var vertex = new UIVertex();
                    float left = float.PositiveInfinity, right = float.NegativeInfinity;
                    for (int i = 0; i < mesh.currentVertCount; i++)
                    { mesh.PopulateUIVertex(ref vertex, i); left = Mathf.Min(left, vertex.position.x); right = Mathf.Max(right, vertex.position.x); }
                    float padding = 6 * fill.rectTransform.rect.height / fill.sprite.rect.height;
                    var rect = fill.GetPixelAdjustedRect();
                    Assert.That(left, Is.EqualTo(rect.xMin + padding).Within(.01f));
                    Assert.That(right - left, Is.EqualTo((rect.width - padding * 2) * points / 200f).Within(.01f));
                }
            }
        }
    }

    [TestCase(1920, 1080)]
    [TestCase(1280, 720)]
    public void EveryStageAndTransitionFitsTheExistingHudAtBothReferencePixelScales(int width, int height)
    {
        using (var h = new Host())
        {
            var hud = h.Root.GetComponentInChildren<PopupStoreCurrentGradeHud>(true);
            var authoredRect = hud.NextGradeText.rectTransform;
            var before = new RectState(authoredRect);
            var font = hud.NextGradeText.font;
            foreach (var phase in h.Profile.Phases)
            {
                Assert.That(hud.RefreshDisplay(), Is.True);
                Assert.That(hud.EditorPhaseProgressText.text, Does.Contain("도전 " + phase.Grade));
                Assert.That(hud.EditorPhaseProgressText.text, Does.Contain("목표 0/" + phase.TargetSuccessfulOrders));
                Assert.That(hud.NextGradeText.text, Does.StartWith("확보 "));
                Fits(hud.NextGradeText, width, height);
                Fits(hud.EditorPhaseProgressText, width, height);
                before.AssertUnchanged(authoredRect);
                Assert.That(hud.EditorPhaseProgressText.font, Is.SameAs(font));
                h.ClearPhase(); hud.RefreshDisplay(); Fits(hud.EditorPhaseProgressText, width, height);
                if (phase.Grade == PopupStoreGradeTier.SSS) break;
                foreach (var cue in new[] { "Stage", "3", "2", "1", "GameStart", "" })
                {
                    Assert.That(h.Preview.CanPlay, Is.False);
                    h.Clock.AdvanceTime(100); hud.RefreshDisplay();
                    Assert.That(h.Preview.PresentationCue, Is.EqualTo(cue));
                    if (cue == "3" || cue == "2" || cue == "1")
                        Assert.That(hud.EditorPhaseProgressText.text, Is.EqualTo("다음 단계 · " + cue));
                    Fits(hud.EditorPhaseProgressText, width, height);
                }
                Assert.That(h.Preview.CanPlay, Is.True);
            }
        }
    }

    [TestCase(1920, 1080)]
    [TestCase(1280, 720)]
    public void LongestLocalResultFitsOriginalGradeAndCountRectanglesWithoutChangingTheirFonts(int width, int height)
    {
        using (var h = new Host())
        {
            var grade = Text(h, "Result Grade"); var count = Text(h, "Result Completed Orders");
            var gradeRect = new RectState(grade.rectTransform); var countRect = new RectState(count.rectTransform);
            var gradeFont = grade.font; var countFont = count.font;
            float gradeSize = grade.fontSize, countSize = count.fontSize;
            foreach (var phase in h.Profile.Phases)
            { h.ClearPhase(); if (phase.Grade != PopupStoreGradeTier.SSS) h.NextPhase(); }
            h.Clock.AdvanceTime(1); h.ShowResult();
            // DEV-GAME-02B-3: progress facts stay in FinalResult; the summary only shows actual score.
            Assert.That(grade.gameObject.activeSelf, Is.False);
            Assert.That(count.gameObject.activeSelf, Is.False);
            Assert.That(h.Preview.Session.FinalResult.HighestClearedGrade, Is.EqualTo(PopupStoreGradeTier.SSS));
            Assert.That(h.Preview.Session.FinalResult.SuccessfulOrders, Is.EqualTo(15));
            Assert.That(Text(h, "Result Title").text, Is.EqualTo("게임 종료"));
            Assert.That(Text(h, "Result Score").alignment, Is.EqualTo(TextAlignmentOptions.Center));
            Fits(Text(h, "Result Score"), width, height);
            gradeRect.AssertUnchanged(grade.rectTransform); countRect.AssertUnchanged(count.rectTransform);
            Assert.That(grade.font, Is.SameAs(gradeFont)); Assert.That(count.font, Is.SameAs(countFont));
            h.Panel.enabled = false;
            DispatchLifecycle(h.Panel, "OnDisable");
            Assert.That(grade.fontSize, Is.EqualTo(gradeSize)); Assert.That(count.fontSize, Is.EqualTo(countSize));
            Assert.That(grade.enableAutoSizing, Is.False); Assert.That(count.enableAutoSizing, Is.False);
        }
    }

    [Test]
    public void RepeatedRefreshUsesOneAuthoredLabelAndDisablingRestoresTheAuthoredHudStyle()
    {
        using (var h = new Host())
        {
            var hud = h.Root.GetComponentInChildren<PopupStoreCurrentGradeHud>(true);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Host.Prefab).GetComponentInChildren<PopupStoreCurrentGradeHud>(true);
            for (int i = 0; i < 20; i++) Assert.That(hud.RefreshDisplay(), Is.True);
            var label = hud.EditorPhaseProgressText;
            Assert.That(h.Root.GetComponentsInChildren<TMP_Text>(true).Count(x => x.name == "Phase Goal Label"), Is.EqualTo(1));
            Assert.That(h.Root.GetComponentsInChildren<TMP_Text>(true).Count(x => x.name == "Editor Phase Progress Label"), Is.Zero);
            Assert.That(label.raycastTarget, Is.False);
            Assert.That(label.gameObject.hideFlags, Is.EqualTo(HideFlags.None));
            hud.enabled = false;
            DispatchLifecycle(hud, "OnDisable");
            Assert.That(label.enabled, Is.False);
            Assert.That(hud.NextGradeText.fontSize, Is.EqualTo(prefab.NextGradeText.fontSize));
            Assert.That(hud.NextGradeText.enableAutoSizing, Is.EqualTo(prefab.NextGradeText.enableAutoSizing));
            hud.enabled = true; DispatchLifecycle(hud, "OnEnable");
            Assert.That(hud.EditorPhaseProgressText, Is.SameAs(label));
            Assert.That(label.enabled, Is.True);
        }
    }

    [Test]
    public void NoClearedGradeResultExplicitlyShowsNoBoxAndFitsWithoutARewardDecision()
    {
        using (var h = new Host())
        {
            h.Clock.AdvanceTime(22); Assert.That(h.Preview.TickCleanup(), Is.True); h.ShowResult();
            var grade = Text(h, "Result Grade");
            Assert.That(grade.gameObject.activeSelf, Is.False);
            Assert.That(Text(h, "Result Completed Orders").gameObject.activeSelf, Is.False);
            Assert.That(h.Preview.Session.FinalResult.HighestClearedGrade, Is.EqualTo(PopupStoreGradeTier.None));
            Fits(Text(h, "Result Score"), 1280, 720);
            h.AssertNoR1();
        }
    }

    private static TMP_Text Text(Host h, string name) => h.Root.GetComponentsInChildren<TMP_Text>(true).Single(x => x.name == name);

    private static void DispatchLifecycle(MonoBehaviour component, string method)
    {
        // These production MonoBehaviours intentionally do not ExecuteAlways. The EditMode
        // fixture dispatches their real Unity lifecycle method rather than assuming a Play callback.
        var callback = component.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(callback, Is.Not.Null, method);
        callback.Invoke(component, null);
    }

    private static void Fits(TMP_Text text, int width, int height)
    {
        Assert.That((float)width / height, Is.EqualTo(16f / 9f).Within(.001));
        text.ForceMeshUpdate(true, true);
        var preferred = text.GetPreferredValues(text.text, float.PositiveInfinity, float.PositiveInfinity);
        var rect = text.rectTransform.rect;
        float pixelScale = width / 1920f;
        Assert.That(preferred.x * pixelScale, Is.LessThanOrEqualTo(rect.width * pixelScale + 1f), text.name + ": " + text.text);
        Assert.That(preferred.y * pixelScale, Is.LessThanOrEqualTo(rect.height * pixelScale + 1f), text.name + ": " + text.text);
        Assert.That(text.isTextOverflowing, Is.False, text.name + ": " + text.text);
    }

    private readonly struct RectState
    {
        private readonly Vector2 _anchorMin, _anchorMax, _position, _size, _pivot;
        internal RectState(RectTransform rect)
        { _anchorMin = rect.anchorMin; _anchorMax = rect.anchorMax; _position = rect.anchoredPosition; _size = rect.sizeDelta; _pivot = rect.pivot; }
        internal void AssertUnchanged(RectTransform rect)
        {
            Assert.That(rect.anchorMin, Is.EqualTo(_anchorMin)); Assert.That(rect.anchorMax, Is.EqualTo(_anchorMax));
            Assert.That(rect.anchoredPosition, Is.EqualTo(_position)); Assert.That(rect.sizeDelta, Is.EqualTo(_size)); Assert.That(rect.pivot, Is.EqualTo(_pivot));
        }
    }
}
#endif
