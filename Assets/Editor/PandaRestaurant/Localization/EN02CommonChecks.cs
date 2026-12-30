#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class EN02CommonChecks
{
    [Serializable] public sealed class Report
    {
        public string method = "Saved passive UI neighborhoods with original RectTransforms, TMP settings, layout and masks; production localized labels and challenge presentation methods. No Play, Init, challenge manager, account, SDK, reward or save calls.";
        public int staticManifestRows, staticMeasuredTargets, verifiedDynamicPlaceholders, verifiedDormantTargets, unresolvedTargets, worldLayoutUnverifiedTargets, worldProjectionFailures;
        public int challengeCsvRows, inactiveLegacyChallengeCsvRows, generatedChallengeStates, measuredLabels, missingEnglish, koreanFallback, glyphFailures, overflow, typographicOverflowOnly, clippingModes, maskClips, unresolvedArguments;
        public float minimumFontSize = float.MaxValue;
        public bool challengeReuse, challengeLocaleRefresh, challengeInactiveRefresh;
        public bool challengeEmptyLocaleRefresh = true, challengeEmptyInactiveRefresh = true;
        public List<BindingCheck> checkedBindings = new List<BindingCheck>();
        public List<Deferred> deferred = new List<Deferred>();
        public List<Problem> problems = new List<Problem>();
        public List<string> captures = new List<string>();
        public List<string> limitations = new List<string>();
        public EN02CommonPresentationChecks.Report presentation;
        public EN02CommonMailChecks.Report mail;
        public EN02WorldSignChecks.Report world;
    }
    [Serializable] public sealed class BindingCheck
    {
        public string modelId, key, source, target;
        public string englishDisplay, koreanDisplay, inactiveKoreanDisplay;
        public Vector2 inkMinimum, inkMaximum, rectMinimum, rectMaximum;
        public Vector4 margin;
        public bool tmpTypographicOverflow;
        public bool hasButtonControl, fitsButtonControl;
        public bool layoutVerified = true;
        public string fontSizeUnit = "UI font units", layoutStatus = "Measured in authored UI rectangle";
        public Vector2 buttonInkMinimum, buttonInkMaximum, buttonRectMinimum, buttonRectMaximum;
        public bool translated = true, glyphs = true, layout = true, localeRefresh = true, inactiveRefresh = true, originalFontRestore = true, koreanTypographyRestore = true;
        public float minimumRenderedSize = float.MaxValue;
        public List<string> resolutions = new List<string>();
    }
    [Serializable] public sealed class Deferred { public string locationId, key, source, target, reason; public string[] evidence; }
    [Serializable] public sealed class Problem
    {
        public string modelId, key, source, target, text, reason;
        public int width, height, lines;
        public float fontSize, authoredMinimum, authoredMaximum;
        public Vector2 area, inkSize;
        public Vector2 inkMinimum, inkMaximum, rectMinimum, rectMaximum;
        public Vector4 margin;
    }
    [Serializable] sealed class StaticInput { public StaticRow[] staticTargets; }
    [Serializable] sealed class StaticRow
    {
        public string locationId, key, source, target, go, rect, path, korean, rootRect;
        public bool existing;
        public string[] dynamicEvidence;
        public string[] dormantEvidence;
    }
    sealed class DisplayChallengeData : ChallengeData
    {
        public DisplayChallengeData(Challenges group, ChallengeType type, string id, string description, MoneyType money, long reward, long score)
        { _challenges = group; _type = type; _id = id; _description = description; _moneyType = money; _rewardMoney = reward; _rewardScore = score; }
    }
    static readonly Vector2Int[] Sizes = { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(1024, 768) };
    const string Stage = "Assets/Scenes/Stage1.unity";
    const string ChallengePrefab = "Assets/Prefabs/UI/UIChallenge/UI Challenge Tab Slot.prefab";

    public static Report Run(string outputDirectory)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("EditMode only.");
        Directory.CreateDirectory(outputDirectory);
        var report = new Report();
        var scene = EditorSceneManager.NewPreviewScene();
        GameObject host = null;
        try
        {
            host = new GameObject("EN02 common isolated display", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            SceneManager.MoveGameObjectToScene(host, scene);
            var cameraGo = new GameObject("EN02 common camera", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraGo, scene);
            var camera = cameraGo.GetComponent<Camera>();
            camera.scene = scene; camera.orthographic = true; camera.transform.position = new Vector3(0, 0, -100);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.18f, .16f, .13f);
            camera.nearClipPlane = .1f; camera.farClipPlane = 2000;
            var canvas = host.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            var scaler = host.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .2f;
            using (PandaLocale.BeginPreview("en", new PandaLocale.MemoryPreferenceStore(), fontResolver: _ => null))
            {
                CheckStatic(outputDirectory, host.transform, camera, scaler, report);
                CheckChallenges(outputDirectory, host.transform, camera, scaler, report);
            }
            report.limitations.Add("Static neighborhoods retain saved nearby controls and masks but omit gameplay controllers; open/closed and mutually exclusive runtime states need normal in-game review. Verified dynamic initial placeholders are deferred with production binding evidence, not counted as completed static labels.");
            report.limitations.Add("Glyph metric bounds exclude transparent SDF padding; captures remain necessary for outlines, decorative overlap and screen readability. Scroll positions are saved positions, so mask clipping is reported separately from local text overflow.");
            report.limitations.Add("Inactive re-entry checks explicitly invoke the three production display-only OnEnable/OnDisable methods: non-ExecuteAlways MonoBehaviour lifecycle is not reliably delivered for these EditMode hydrated objects. This verifies the callbacks, not an automatic Play lifecycle.");
        }
        finally
        {
            if (host) UnityEngine.Object.DestroyImmediate(host);
            if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
            EN02SerializedLayout.ClearSourceCache();
        }
        report.presentation = EN02CommonPresentationChecks.Run(outputDirectory);
        report.mail = EN02CommonMailChecks.Run(outputDirectory);
        report.world = EN02WorldSignChecks.Run(outputDirectory);
        foreach (var projected in report.world.checkedBindings.Where(b => b.measured))
        {
            foreach (var binding in report.checkedBindings.Where(b => b.source == projected.source))
            {
                binding.layoutVerified = true; binding.layout = projected.fitsSprite && projected.fitsViewport;
                binding.fontSizeUnit = "World units; separate actual screen-pixel projection report";
                binding.layoutStatus = "Measured against saved sprite sign and floor camera in isolated locked display";
            }
            report.deferred.RemoveAll(d => d.source == projected.source && d.reason.StartsWith("World TextMeshPro"));
        }
        report.worldProjectionFailures = report.world.outsideSign + report.world.outsideViewport;
        report.overflow += report.worldProjectionFailures;
        report.worldLayoutUnverifiedTargets = report.checkedBindings.Count(b => !b.layoutVerified);
        report.captures.AddRange(report.world.captures);
        report.limitations.AddRange(report.world.limitations);
        File.WriteAllText(Path.Combine(outputDirectory, "common-checks.json"), JsonUtility.ToJson(report, true));
        return report;
    }

    static void CheckStatic(string outputDirectory, Transform host, Camera camera, CanvasScaler scaler, Report report)
    {
        string inputPath = "Assets/Editor/PandaRestaurant/Localization/EN02VerificationInputs.json";
        var rows = JsonUtility.FromJson<StaticInput>(File.ReadAllText(inputPath)).staticTargets;
        report.staticManifestRows = rows.Length;
        foreach (var row in rows.Where(r => r.dormantEvidence != null && r.dormantEvidence.Length > 0))
        {
            report.verifiedDormantTargets++;
            report.deferred.Add(new Deferred { locationId = row.locationId, key = row.key, source = row.source, target = row.path, reason = "Saved dormant prototype: current production presentation never exposes this target. Excluded from active static completion with exact source evidence.", evidence = row.dormantEvidence });
        }
        foreach (var row in rows.Where(r => (r.dormantEvidence == null || r.dormantEvidence.Length == 0) && r.dynamicEvidence != null && r.dynamicEvidence.Length > 0))
        {
            report.verifiedDynamicPlaceholders++;
            report.deferred.Add(new Deferred { locationId = row.locationId, key = row.key, source = row.source, target = row.path, reason = "Initial placeholder is replaced by a verified production data binding; its model-specific check belongs to that display family.", evidence = row.dynamicEvidence });
        }
        var measured = rows.Where(r => (r.dynamicEvidence == null || r.dynamicEvidence.Length == 0) && (r.dormantEvidence == null || r.dormantEvidence.Length == 0)).ToArray();
        foreach (var group in measured.GroupBy(r => r.source + "|" + r.rootRect))
        {
            var first = group.First();
            // Intro's authored CanvasScaler matches height; Loading and Stage1
            // (including these UI Prefab hosts) use the authored 0.2 setting.
            scaler.matchWidthOrHeight = first.source == "Assets/Scenes/IntroScene.unity" ? 1 : .2f;
            using (var layout = EN02SerializedLayout.BuildAtRect(first.source, long.Parse(first.rootRect), host))
            {
                foreach (string unsupported in layout.Unsupported) report.limitations.Add(first.source + ": " + unsupported);
                foreach (var row in group)
                {
                    var text = layout.Get<TMP_Text>(long.Parse(row.target));
                    if (!text)
                    {
                        report.unresolvedTargets++;
                        report.deferred.Add(new Deferred { locationId = row.locationId, key = row.key, source = row.source, target = row.path, reason = "Saved target was not hydrated; no substitute label was created." });
                        continue;
                    }
                    Open(text.transform, host);
                    var localized = text.GetComponent<PandaLocalizedLabel>();
                    if (!localized)
                    {
                        report.unresolvedTargets++;
                        report.deferred.Add(new Deferred { locationId = row.locationId, key = row.key, source = row.source, target = row.path, reason = "Saved TMP has no actual PandaLocalizedLabel component." });
                        continue;
                    }
                    localized.enabled = true; EN02SerializedLayout.SetDisplayActive(text.gameObject, true);
                    report.staticMeasuredTargets++;
                    var binding = GetBinding(report, row.locationId, row.key, row.source + ":" + row.target, row.path);
                    string english = text.text; binding.englishDisplay = english;
                    var originalFont = localized.OriginalFont; var originalMaterial = localized.OriginalMaterial;
                    PandaLocale.SetLanguage("ko", false);
                    binding.koreanDisplay = text.text;
                    binding.originalFontRestore &= text.font == originalFont && text.fontSharedMaterial == originalMaterial;
                    binding.koreanTypographyRestore &= TypographyRestored(localized, text);
                    PandaLocale.SetLanguage("en", false); binding.localeRefresh &= text.text == english;
                    EN02SerializedLayout.SetDisplayActive(text.gameObject, false); PandaLocale.SetLanguage("ko", false); EN02SerializedLayout.SetDisplayActive(text.gameObject, true);
                    binding.inactiveKoreanDisplay = text.text;
                    bool koreanOnEnable = text.text == binding.koreanDisplay;
                    PandaLocale.SetLanguage("en", false); binding.inactiveRefresh &= koreanOnEnable && text.text == english;
                    foreach (var size in Sizes)
                    {
                        WithTarget(camera, scaler, size, target =>
                        {
                            layout.RefreshViewport();
                            Measure(text, row.locationId, row.key, row.source + ":" + row.target, row.path, size, report, binding);
                            // One actual target capture per neighborhood at the restrictive aspect;
                            // every failing target also has its complete metadata in problems.
                            if (size.x == 1024 && ReferenceEquals(row, first))
                            {
                                Canvas.ForceUpdateCanvases(); camera.Render();
                                string path = Path.Combine(outputDirectory, "common-static-" + row.locationId + "-1024x768.png");
                                Capture(target, path); report.captures.Add(Path.GetFullPath(path));
                            }
                        });
                    }
                }
            }
        }
    }

    static void CheckChallenges(string outputDirectory, Transform host, Camera camera, CanvasScaler scaler, Report report)
    {
        scaler.matchWidthOrHeight = .2f;
        var rows = ReadChallenges(); report.challengeCsvRows = rows.Count;
        report.inactiveLegacyChallengeCsvRows = File.ReadAllLines("Assets/Resources/Challenge/REWARD_ALLTIME.csv").Skip(1).Count(line =>
        {
            string[] c = Utility.SplitCsvLine(line);
            return c.Length >= 8 && !string.IsNullOrWhiteSpace(c[0]) && Enum.TryParse(c[1].Trim(), out ChallengeType _);
        });
        report.limitations.Add("REWARD_ALLTIME.csv has " + report.inactiveLegacyChallengeCsvRows + " inactive legacy rows: its loader is commented out in ChallengeManager.SetChallengeDatas. These are excluded from active translation coverage; the four actual generated repeat families are measured separately.");
        rows.AddRange(GeneratedChallenges()); report.generatedChallengeStates = rows.Count - report.challengeCsvRows;
        using (var card = EN02SerializedLayout.BuildAtRect(ChallengePrefab, 4452923056141763725, host, typeof(UIChallengeTabSlot)))
        using (var main = EN02SerializedLayout.BuildAtRect(Stage, 1551452754, host, typeof(UIMainChallenge)))
        {
            var cardController = card.Get<UIChallengeTabSlot>(4552594979219463998);
            var mainController = main.Get<UIMainChallenge>(1551452756);
            var cardText = card.Get<TMP_Text>(448388796831209985);
            var mainText = main.Get<TMP_Text>(8301133596048598573);
            Open(cardText.transform, host); Open(mainText.transform, host);
            card.Get<Button>(9145948251038106345).gameObject.SetActive(true);
            card.Get<Button>(5454877889017399533).gameObject.SetActive(false);
            card.Get<Button>(4543154965105340224).gameObject.SetActive(false);
            main.Get<Button>(436079488).gameObject.SetActive(true);
            main.Get<Button>(6717122932456740920).gameObject.SetActive(false);
            var fixedDisplay = typeof(UIChallengeTabSlot).GetMethod("BindFixedDisplay", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (var size in Sizes)
            {
                WithTarget(camera, scaler, size, target =>
                {
                    card.RefreshViewport(); main.RefreshViewport();
                    foreach (ChallengeData data in rows)
                    {
                        fixedDisplay.Invoke(cardController, new object[] { data });
                        mainController.SetLocalizedDescription(data, false);
                        main.Get<TMP_Text>(4399993322849209964).text = Utility.ConvertToMoney(data.RewardMoney);
                        main.Get<Image>(5471827706574848957).gameObject.SetActive(data.MoneyType == MoneyType.Gold);
                        main.Get<Image>(8574998697090251806).gameObject.SetActive(data.MoneyType != MoneyType.Gold);
                        string key = ChallengeKey(data);
                        Measure(cardText, data.Id, key, ChallengePrefab + ":448388796831209985", "Challenge tab/Description", size, report, GetBinding(report, data.Id, key, ChallengePrefab + ":448388796831209985", "Challenge tab/Description"));
                        Measure(mainText, data.Id, key, Stage + ":8301133596048598573", "Main challenge/Description", size, report, GetBinding(report, data.Id, key, Stage + ":8301133596048598573", "Main challenge/Description"));
                    }
                    mainController.SetLocalizedDescription(null, false);
                    foreach (long id in new long[] { 4399993322849209964, 5471827706574848957, 8574998697090251806, 436079488, 6717122932456740920 })
                        ((Component)main.Objects[id]).gameObject.SetActive(false);
                    EN02SerializedLayout.SetDisplayActive(card.Root, false);
                    string emptyEnglish = mainText.text; PandaLocale.SetLanguage("ko", false);
                    string emptyKorean = mainText.text; PandaLocale.SetLanguage("en", false);
                    report.challengeEmptyLocaleRefresh &= !Regex.IsMatch(emptyEnglish, "[가-힣]") && emptyKorean != emptyEnglish && mainText.text == emptyEnglish;
                    EN02SerializedLayout.SetDisplayActive(main.Root, false); PandaLocale.SetLanguage("ko", false);
                    EN02SerializedLayout.SetDisplayActive(main.Root, true);
                    report.challengeEmptyInactiveRefresh &= mainText.text == emptyKorean;
                    PandaLocale.SetLanguage("en", false); report.challengeEmptyInactiveRefresh &= mainText.text == emptyEnglish;
                    Measure(mainText, "challenge:none", "challenge.none", Stage + ":8301133596048598573", "Main challenge/Description", size, report, GetBinding(report, "challenge:none", "challenge.none", Stage + ":8301133596048598573", "Main challenge/Description"));
                    Canvas.ForceUpdateCanvases(); camera.Render();
                    string emptyPath = Path.Combine(outputDirectory, "common-main-challenge-empty-" + size.x + "x" + size.y + ".png");
                    Capture(target, emptyPath); report.captures.Add(Path.GetFullPath(emptyPath));
                    EN02SerializedLayout.SetDisplayActive(card.Root, true);
                    main.Get<TMP_Text>(4399993322849209964).gameObject.SetActive(true);
                    main.Get<Button>(436079488).gameObject.SetActive(true);
                    ChallengeData longest = rows.OrderByDescending(d => PandaEnglish.ChallengeText(d).Length).First();
                    fixedDisplay.Invoke(cardController, new object[] { longest }); mainController.SetLocalizedDescription(longest, false);
                    main.Get<TMP_Text>(4399993322849209964).text = Utility.ConvertToMoney(longest.RewardMoney);
                    main.Get<Image>(5471827706574848957).gameObject.SetActive(longest.MoneyType == MoneyType.Gold);
                    main.Get<Image>(8574998697090251806).gameObject.SetActive(longest.MoneyType != MoneyType.Gold);
                    Canvas.ForceUpdateCanvases(); camera.Render();
                    string path = Path.Combine(outputDirectory, "common-challenges-" + size.x + "x" + size.y + ".png");
                    Capture(target, path); report.captures.Add(Path.GetFullPath(path));
                });
            }
            var a = rows.First(); var b = rows.Last();
            cardController.SetLocalizedDescription(a); cardController.SetLocalizedDescription(b);
            mainController.SetLocalizedDescription(a, false); mainController.SetLocalizedDescription(b, false);
            report.challengeReuse = cardText.text == PandaEnglish.ChallengeText(b) && mainText.text == PandaEnglish.ChallengeText(b);
            PandaLocale.SetLanguage("ko", false);
            report.challengeLocaleRefresh = cardText.text == PandaEnglish.ChallengeText(b) && mainText.text == PandaEnglish.ChallengeText(b);
            EN02SerializedLayout.SetDisplayActive(card.Root, false); EN02SerializedLayout.SetDisplayActive(main.Root, false); PandaLocale.SetLanguage("en", false);
            EN02SerializedLayout.SetDisplayActive(card.Root, true); EN02SerializedLayout.SetDisplayActive(main.Root, true);
            report.challengeInactiveRefresh = cardText.text == PandaEnglish.ChallengeText(b) && mainText.text == PandaEnglish.ChallengeText(b);
        }
    }

    static List<ChallengeData> ReadChallenges()
    {
        var result = new List<ChallengeData>();
        foreach (var pair in new[] { ("MAIN", Challenges.Main), ("DAILY", Challenges.Daily), ("WEEKLY", Challenges.Weekly) })
        {
            foreach (string line in File.ReadAllLines("Assets/Resources/Challenge/REWARD_" + pair.Item1 + ".csv").Skip(1))
            {
                string[] c = Utility.SplitCsvLine(line);
                if (c.Length < 8 || string.IsNullOrWhiteSpace(c[0]) || !Enum.TryParse(c[1].Trim(), out ChallengeType type)) continue;
                bool allTime = pair.Item2 == Challenges.AllTime;
                string moneySource = c[allTime ? 8 : 6].Trim();
                long.TryParse(c[allTime ? 9 : 7], out long reward);
                long score = 0; if (allTime) long.TryParse(c[7], out score);
                result.Add(new DisplayChallengeData(pair.Item2, type, c[0].Trim(), c[3], moneySource == "다이아" ? MoneyType.Dia : MoneyType.Gold, reward, score));
            }
        }
        return result;
    }

    // The four existing ChallengeManager repeat formulas, for all possible levels
    // 1..100, evaluated as display metadata without querying or writing progress.
    static IEnumerable<ChallengeData> GeneratedChallenges()
    {
        for (int n = 1; n <= 100; n++)
        {
            long goal = (long)(Mathf.Round(10000 * Mathf.Pow(1.2f, n - 1) / 1000f) * 1000);
            long next = (long)(Mathf.Round(10000 * Mathf.Pow(1.2f, n) / 1000f) * 1000);
            long difference = next - goal;
            long scoreOption = (long)(difference * .01f); long scoreUnit = n <= 29 ? 50 : n <= 49 ? 100 : 1000;
            scoreOption = scoreOption / scoreUnit * scoreUnit;
            int score = Mathf.Max(1, (int)Mathf.Min((long)(goal * .1f), scoreOption));
            long coinOption = (long)(difference * .20f); long coinUnit = n <= 29 ? 100 : 1000;
            coinOption = coinOption / coinUnit * coinUnit;
            int coins = Mathf.Max(100, (int)Mathf.Min((long)(goal * .5f), coinOption));
            yield return new Type11ChallengeData(Challenges.AllTime, ChallengeType.TYPE11, "AllTimeRepeatCoin" + n, "누적 코인 수익 " + Utility.ConvertToMoney(goal) + " 달성", goal, MoneyType.Gold, coins, score, null);
            int visits = n * 100; int nextVisits = (n + 1) * 100;
            int visitScore = Mathf.Max(1, Mathf.RoundToInt(nextVisits * .15f));
            int visitCoins = Mathf.Max(100, Mathf.RoundToInt((nextVisits * .3f) / 100) * 100);
            yield return new Type09ChallengeData(Challenges.AllTime, ChallengeType.TYPE09, "AllTimeRepeatVisit" + n, "누적 방문 손님 " + Utility.ConvertToMoney(visits) + "명 달성", visits, MoneyType.Gold, visitCoins, visitScore, null);
            int rating = (int)(Mathf.Round(100 * Mathf.Pow(1.2f, n - 1) / 100f) * 100);
            int nextRating = (int)(Mathf.Round(100 * Mathf.Pow(1.2f, n) / 100f) * 100);
            int ratingOption = (int)((nextRating - rating) * .5f); int ratingUnit = n <= 29 ? 100 : 1000;
            ratingOption = ratingOption / ratingUnit * ratingUnit;
            int ratingCoins = Mathf.Max(100, Mathf.Min((int)(rating * .5f), ratingOption));
            yield return new Type08ChallengeData(Challenges.AllTime, ChallengeType.TYPE08, "AllTimeRepeatScore" + n, "누적 평점 " + Utility.ConvertToMoney(rating) + " 달성", rating, MoneyType.Gold, ratingCoins, 0, null);
            int draws = 100 + 100 * n;
            yield return new Type25ChallengeData(Challenges.AllTime, ChallengeType.TYPE25, "AllTimeRepeatGatcha" + n, "누적 캡슐 머신 사용 " + Utility.ConvertToMoney(draws) + "회 달성", draws, MoneyType.Dia, 10, 0, null);
        }
    }

    static string ChallengeKey(ChallengeData data)
    {
        if (data.Id.StartsWith("AllTimeRepeatCoin")) return "challenge.repeat.coins";
        if (data.Id.StartsWith("AllTimeRepeatVisit")) return "challenge.repeat.visits";
        if (data.Id.StartsWith("AllTimeRepeatScore")) return "challenge.repeat.rating";
        if (data.Id.StartsWith("AllTimeRepeatGatcha")) return "challenge.repeat.draws";
        return PandaEnglish.DataKey("challenge", data.Id, "description");
    }

    static BindingCheck GetBinding(Report report, string model, string key, string source, string target)
    {
        var found = report.checkedBindings.FirstOrDefault(b => b.modelId == model && b.key == key && b.source == source && b.target == target);
        if (found != null) return found;
        found = new BindingCheck { modelId = model, key = key, source = source, target = target };
        report.checkedBindings.Add(found); return found;
    }

    static bool TypographyRestored(PandaLocalizedLabel label, TMP_Text text)
    {
        object Field(string name) => typeof(PandaLocalizedLabel).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(label);
        return Field("initialAutoSize") is bool auto && text.enableAutoSizing == auto
            && Field("initialSize") is float size && (auto || Mathf.Approximately(text.fontSize, size))
            && Field("initialMinimumSize") is float minimum && Mathf.Approximately(text.fontSizeMin, minimum)
            && Field("initialMaximumSize") is float maximum && Mathf.Approximately(text.fontSizeMax, maximum)
            && Field("initialMargin") is Vector4 margin && text.margin == margin
            && Field("initialVerticalAlignment") is VerticalAlignmentOptions vertical && text.verticalAlignment == vertical;
    }

    static void Measure(TMP_Text text, string model, string key, string source, string path, Vector2Int size, Report report, BindingCheck binding)
    {
        Canvas.ForceUpdateCanvases(); text.ForceMeshUpdate(true, true);
        report.measuredLabels++;
        bool worldText = text is TextMeshPro;
        if (!worldText) report.minimumFontSize = Math.Min(report.minimumFontSize, text.fontSize);
        string visible = PandaLocalizedLabel.VisibleCharacters(text.text);
        string reason = "";
        var label = text.GetComponent<PandaLocalizedLabel>();
        bool missing = label && label.enabled && label.LastResult != null && label.LastResult.Status == PandaLocale.TranslationStatus.MissingTranslation;
        if (missing) { report.missingEnglish++; reason += "Missing English; "; }
        bool korean = Regex.IsMatch(visible, "[가-힣]"); if (korean) { report.koreanFallback++; reason += "Korean display; "; }
        bool glyphs = text.font && text.font.HasCharacters(visible, out uint[] _, true, true);
        if (!glyphs) { report.glyphFailures++; reason += "Missing glyph; "; }
        bool arguments = Regex.IsMatch(visible, @"\{\d+(?:[^}]*)\}"); if (arguments) { report.unresolvedArguments++; reason += "Unformatted template arguments; "; }
        Bounds ink = EN02SerializedLayout.VisibleGlyphBounds(text); Rect rect = text.rectTransform.rect;
        bool exceeds = !worldText && (ink.min.x < rect.xMin + text.margin.x - 1 || ink.max.x > rect.xMax - text.margin.z + 1
            || ink.min.y < rect.yMin + text.margin.w - 1 || ink.max.y > rect.yMax - text.margin.y + 1
            || (text.overflowMode != TextOverflowModes.Overflow && text.isTextOverflowing));
        if (!worldText && !exceeds && text.isTextOverflowing) report.typographicOverflowOnly++;
        if (worldText)
        {
            if (binding.layoutVerified)
            {
                report.worldLayoutUnverifiedTargets++;
                report.deferred.Add(new Deferred { locationId = model, key = key, source = source, target = path, reason = "World TextMeshPro glyph/translation checked only. Its world-unit rectangle is not a screen-space UI area; actual camera/sign projection and layout remain unverified." });
            }
            binding.layoutVerified = false; binding.layout = false;
            binding.fontSizeUnit = "World TMP units, not screen pixels"; binding.layoutStatus = "World camera/sign layout unverified";
        }
        if (exceeds) { report.overflow++; reason += "Text exceeds authored area; "; }
        bool clipped = text.overflowMode == TextOverflowModes.Ellipsis || text.overflowMode == TextOverflowModes.Truncate;
        if (clipped) { report.clippingModes++; reason += "Ellipsis/truncate mode; "; }
        if (!worldText && MaskClips(text, ink)) { report.maskClips++; reason += "Saved ancestor mask clips glyph bounds; "; }
        binding.translated &= !missing && !korean && !arguments; binding.glyphs &= glyphs; binding.layout &= !exceeds && !clipped;
        binding.minimumRenderedSize = Math.Min(binding.minimumRenderedSize, text.fontSize);
        binding.inkMinimum = ink.min; binding.inkMaximum = ink.max; binding.rectMinimum = rect.min; binding.rectMaximum = rect.max; binding.margin = text.margin;
        binding.tmpTypographicOverflow |= text.isTextOverflowing;
        var button = text.GetComponentInParent<Button>();
        if (button && button.transform is RectTransform control)
        {
            Vector3 a = control.InverseTransformPoint(text.transform.TransformPoint(ink.min));
            Vector3 b = control.InverseTransformPoint(text.transform.TransformPoint(ink.max));
            binding.hasButtonControl = true; binding.buttonInkMinimum = Vector2.Min(a, b); binding.buttonInkMaximum = Vector2.Max(a, b);
            binding.buttonRectMinimum = control.rect.min; binding.buttonRectMaximum = control.rect.max;
            binding.fitsButtonControl = binding.buttonInkMinimum.x >= control.rect.xMin - 1 && binding.buttonInkMaximum.x <= control.rect.xMax + 1
                && binding.buttonInkMinimum.y >= control.rect.yMin - 1 && binding.buttonInkMaximum.y <= control.rect.yMax + 1;
        }
        string resolution = size.x + "x" + size.y; if (!binding.resolutions.Contains(resolution)) binding.resolutions.Add(resolution);
        if (reason.Length > 0) report.problems.Add(new Problem { modelId = model, key = key, source = source, target = path, text = text.text, reason = reason, width = size.x, height = size.y, fontSize = text.fontSize, authoredMinimum = text.fontSizeMin, authoredMaximum = text.fontSizeMax, area = rect.size, inkSize = ink.size, inkMinimum = ink.min, inkMaximum = ink.max, rectMinimum = rect.min, rectMaximum = rect.max, margin = text.margin, lines = text.textInfo.lineCount });
    }

    static bool MaskClips(TMP_Text text, Bounds ink)
    {
        foreach (var parent in text.GetComponentsInParent<RectTransform>())
        {
            if (parent == text.rectTransform) continue;
            var mask = parent.GetComponent<Mask>(); var rectMask = parent.GetComponent<RectMask2D>();
            if (!(mask && mask.enabled) && !(rectMask && rectMask.enabled)) continue;
            Rect area = parent.rect;
            foreach (var point in new[] { ink.min, ink.max, new Vector3(ink.min.x, ink.max.y), new Vector3(ink.max.x, ink.min.y) })
            {
                Vector3 local = parent.InverseTransformPoint(text.transform.TransformPoint(point));
                if (local.x < area.xMin - 1 || local.x > area.xMax + 1 || local.y < area.yMin - 1 || local.y > area.yMax + 1) return true;
            }
        }
        return false;
    }

    static void Open(Transform target, Transform host)
    {
        for (var current = target; current && current != host; current = current.parent)
        { current.gameObject.SetActive(true); if (current.localScale == Vector3.zero) current.localScale = Vector3.one; }
        if (target.GetComponent<TMP_Text>() is TMP_Text text) text.enabled = true;
    }
    static void WithTarget(Camera camera, CanvasScaler scaler, Vector2Int size, Action<RenderTexture> action)
    {
        var target = new RenderTexture(size.x, size.y, 24); target.Create(); camera.targetTexture = target; camera.orthographicSize = size.y / 2f;
        try { typeof(CanvasScaler).GetMethod("Handle", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(scaler, null); Canvas.ForceUpdateCanvases(); action(target); }
        finally { camera.targetTexture = null; target.Release(); UnityEngine.Object.DestroyImmediate(target); }
    }
    static void Capture(RenderTexture target, string path)
    {
        var previous = RenderTexture.active; RenderTexture.active = target;
        var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        try { image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); image.Apply(); File.WriteAllBytes(path, image.EncodeToPNG()); }
        finally { RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(image); }
    }
}
#endif
