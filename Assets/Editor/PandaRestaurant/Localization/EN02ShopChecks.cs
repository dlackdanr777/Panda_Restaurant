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

public static class EN02ShopChecks
{
    static readonly Dictionary<int, long> prefabTextIds = new Dictionary<int, long>();
    [Serializable] public sealed class Report
    {
        public string method = "Actual list Prefab and hydrated Stage1 passive UI subtrees; production presentation-only methods. No Scene load, Init, UserInfo mutation, Play, SDK, or transaction.";
        public int furnitureRows, kitchenRows, recipeRows, recipeUpgradeRows, recipeUpgradeMeasuredRows, measuredLabels, missingEnglish, koreanFallback, glyphFailures, overflow, overlappingLines, typographicOverflowOnly, clipped, smallText;
        public bool cardReuse, localeRestore, inactiveRefresh;
        public bool detailReuse, detailLocaleRefresh, detailInactiveRefresh, koreanFontRestore, unknownToNormal;
        public bool recipeHiddenLocale;
        public bool compactRecipeReuse, cardUnknownLocale, cardKoreanTypographyRestore, cardEnglishReadable, recipeUpgradeConnectionComplete;
        public float minimumFontSize = float.MaxValue;
        public List<Problem> problems = new List<Problem>();
        public List<string> captures = new List<string>();
        public List<string> limitations = new List<string>();
        public List<BindingCheck> checkedBindings = new List<BindingCheck>();
    }
    [Serializable] public sealed class BindingCheck
    {
        public string kind, modelId, key, target, source;
        public bool translationRequired = true;
        public bool translated = true, glyphs = true, layout = true;
        public float minimumRenderedSize = float.MaxValue;
        public List<string> resolutions = new List<string>();
    }
    [Serializable] public sealed class Problem
    {
        public string kind, id, location, source, text, reason;
        public int width, height, lines;
        public float fontSize, minimum, maximum;
        public Vector2 area, preferred;
    }
    sealed class Row
    {
        public string kind, id, name, description, setId, needItem;
        public bool needMiniGame;
        public FoodType food;
        public int score, buyScore, price;
        public float effect, cookTime;
        public EquipEffectType effectType;
        public MoneyType money;
        public FurnitureType furnitureType;
        public KitchenUtensilType kitchenType;
        public ERestaurantFloorType floor;
        public ScriptableObject model;
    }

    public static Report Run(string outputDirectory)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("EditMode only.");
        Directory.CreateDirectory(outputDirectory);
        prefabTextIds.Clear();
        var report = new Report();
        var rows = ReadRows();
        report.furnitureRows = rows.Count(r => r.kind == "furniture");
        report.kitchenRows = rows.Count(r => r.kind == "kitchen");
        report.recipeRows = rows.Count(r => r.kind == "recipe");
        report.recipeUpgradeRows = report.recipeRows;
        var preview = EditorSceneManager.NewPreviewScene();
        GameObject host = null;
        var layouts = new List<EN02SerializedLayout>();
        try
        {
            host = new GameObject("EN02 shop isolated display", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            SceneManager.MoveGameObjectToScene(host, preview);
            var cameraGo = new GameObject("EN02 shop camera", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraGo, preview);
            var camera = cameraGo.GetComponent<Camera>();
            camera.scene = preview; camera.orthographic = true; camera.transform.position = new Vector3(0, 0, -100);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.18f, .16f, .13f);
            camera.nearClipPlane = .1f; camera.farClipPlane = 2000;
            var canvas = host.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            var scaler = host.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .2f;
            using (PandaLocale.BeginPreview("en", new PandaLocale.MemoryPreferenceStore(), fontResolver: _ => null))
            {
                var furniture = EN02SerializedLayout.Build("Assets/Scenes/Stage1.unity", 576267120, host.transform); layouts.Add(furniture);
                var kitchen = EN02SerializedLayout.Build("Assets/Scenes/Stage1.unity", 200035608, host.transform); layouts.Add(kitchen);
                var recipe = EN02SerializedLayout.Build("Assets/Scenes/Stage1.unity", 276378050, host.transform); layouts.Add(recipe);
                var upgrade = EN02SerializedLayout.Build("Assets/Scenes/Stage1.unity", 443104381, host.transform, typeof(UIRecipeUpgrade), typeof(UIUpgradeAreaGroup)); layouts.Add(upgrade);
                var cardHolder = new GameObject("Actual list Prefab holder", typeof(RectTransform));
                cardHolder.SetActive(false); cardHolder.transform.SetParent(host.transform, false);
                var cardAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurant FoodType Slot.prefab");
                var cardGo = UnityEngine.Object.Instantiate(cardAsset, cardHolder.transform, false);
                var card = cardGo.GetComponent<UIRestaurantAdminFoodTypeSlot>();
                var sourceTexts = cardAsset.GetComponentsInChildren<TMP_Text>(true).ToDictionary(t => IndexPath(t.transform, cardAsset.transform), t =>
                {
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(t, out string _, out long id); return id;
                });
                foreach (var text in cardGo.GetComponentsInChildren<TMP_Text>(true)) prefabTextIds[text.GetInstanceID()] = sourceTexts[IndexPath(text.transform, cardGo.transform)];
                var cardPrice = (new SerializedObject(card).FindProperty("_priceImage").objectReferenceValue as UIImageAndText).Text;
                var cardOriginalName = (TMP_Text)new SerializedObject(card).FindProperty("_nameText").objectReferenceValue;
                bool authoredCardAuto = cardOriginalName.enableAutoSizing;
                float authoredCardMinimum = cardOriginalName.fontSizeMin, authoredCardMaximum = cardOriginalName.fontSizeMax, authoredCardLineSpacing = cardOriginalName.lineSpacing;
                TextWrappingModes authoredCardWrapping = cardOriginalName.textWrappingMode;
                VerticalAlignmentOptions authoredCardVertical = cardOriginalName.verticalAlignment;
                foreach (var text in cardGo.GetComponentsInChildren<TMP_Text>(true))
                {
                    text.font = furniture.CloneFont(text.font); text.fontSharedMaterial = text.font.material;
                }
                var cardRect = (RectTransform)cardGo.transform;
                cardRect.anchoredPosition = new Vector2(450, -50);
                foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(1024, 768) })
                {
                    var target = new RenderTexture(size.x, size.y, 24); target.Create(); camera.targetTexture = target;
                    try
                    {
                        camera.orthographicSize = size.y / 2f;
                        typeof(CanvasScaler).GetMethod("Handle", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(scaler, null);
                        Canvas.ForceUpdateCanvases();
                        foreach (var row in rows)
                        {
                            foreach (var hiddenLayout in layouts) hiddenLayout.Root.SetActive(false);
                            EN02SerializedLayout layout = row.kind == "furniture" ? furniture : row.kind == "kitchen" ? kitchen : recipe;
                            layout.Root.SetActive(true);
                            BindActualDetail(layout, row);
                            cardHolder.SetActive(true); cardGo.SetActive(true);
                            card.SetEnoughPrice(null, PandaEnglish.DataText(row.kind, row.id, "name", row.name), row.price <= 0 ? "무료" : Utility.ConvertToMoney(row.price), row.money);
                            card.BindName(row.kind, row.id, row.name);
                            Canvas.ForceUpdateCanvases();
                            var labels = layout.Root.GetComponentsInChildren<TMP_Text>(true).Where(t => IsCurrentBinding(t, row)).Concat(cardGo.GetComponentsInChildren<TMP_Text>(true).Where(t => IsCurrentBinding(t, row))).Concat(new[] { cardPrice }).Distinct().ToArray();
                            foreach (var label in labels) Measure(label, row, size, report, layout);
                            if (row.kind == "recipe")
                            {
                                layout.Get<UIRecipePreview>(276378050).SetLocalizedPresentation((FoodData)row.model, 10);
                                foreach (var label in layout.Root.GetComponentsInChildren<TMP_Text>(true).Where(t => IsCurrentBinding(t, row))) Measure(label, row, size, report, layout);
                                layout.Root.SetActive(false); cardHolder.SetActive(false); upgrade.Root.SetActive(true);
                                foreach (int level in new[] { 1, 9, 10 })
                                {
                                    BindUpgrade(upgrade, row, level);
                                    foreach (var label in UpgradeLabels(upgrade).Where(t => t.gameObject.activeInHierarchy)) Measure(label, row, size, report, upgrade);
                                }
                            }
                        }
                        cardHolder.SetActive(true);
                        CheckCardStates(card, size, report, furniture, rows.OrderByDescending(r => r.price).First());
                        foreach (string kind in new[] { "furniture", "kitchen", "recipe" })
                        {
                            Row longest = rows.Where(r => r.kind == kind).OrderByDescending(r => PandaEnglish.DataText(kind, r.id, "name", r.name).Length + (kind == "recipe" ? PandaEnglish.DataText(kind, r.id, "description", r.description).Length : 0)).First();
                            foreach (var layout in layouts) layout.Root.SetActive(false);
                            EN02SerializedLayout active = kind == "furniture" ? furniture : kind == "kitchen" ? kitchen : recipe;
                            active.Root.SetActive(true); cardHolder.SetActive(true); BindActualDetail(active, longest);
                            Sprite portrait = FindThumbnail(longest);
                            if (kind == "furniture") active.Get<UIImageAndText>(668844584).SetSprite(portrait);
                            else if (kind == "kitchen") active.Get<UIImageAndText>(340410851).SetSprite(portrait);
                            else active.Get<UIRecipeSelectSlot>(1358840897).SetSprite(portrait);
                            card.SetEnoughPrice(portrait, PandaEnglish.DataText(kind, longest.id, "name", longest.name), Utility.ConvertToMoney(longest.price), longest.money);
                            card.BindName(kind, longest.id, longest.name);
                            Canvas.ForceUpdateCanvases(); camera.Render();
                            string path = Path.Combine(outputDirectory, "shop-" + kind + "-" + size.x + "x" + size.y + ".png");
                            Capture(target, path); report.captures.Add(Path.GetFullPath(path));
                        }
                        {
                            var longest = rows.Where(r => r.kind == "recipe").OrderByDescending(r => PandaEnglish.DataText("recipe", r.id, "name", r.name).Length).First();
                            foreach (var hidden in layouts) hidden.Root.SetActive(false);
                            cardHolder.SetActive(false); upgrade.Root.SetActive(true); BindUpgrade(upgrade, longest, 9);
                            Canvas.ForceUpdateCanvases(); camera.Render();
                            string path = Path.Combine(outputDirectory, "shop-recipe-upgrade-" + size.x + "x" + size.y + ".png");
                            Capture(target, path); report.captures.Add(Path.GetFullPath(path));
                        }
                        if (size.x == 1280)
                        {
                            foreach (string recipeId in new[] { "FOOD02", "FOOD32", "FOOD03" })
                            {
                                Row worst = rows.First(r => r.kind == "recipe" && r.id == recipeId);
                                foreach (var hidden in layouts) hidden.Root.SetActive(false);
                                recipe.Root.SetActive(true); BindActualDetail(recipe, worst);
                                cardHolder.SetActive(true);
                                recipe.Get<UIRecipePreview>(276378050).SetLocalizedPresentation((FoodData)worst.model, recipeId == "FOOD03" ? 10 : 1);
                                Sprite portrait = FindThumbnail(worst); recipe.Get<UIRecipeSelectSlot>(1358840897).SetSprite(portrait);
                                card.SetEnoughPrice(portrait, PandaEnglish.DataText("recipe", worst.id, "name", worst.name), Utility.ConvertToMoney(worst.price), worst.money);
                                card.BindName("recipe", worst.id, worst.name);
                                Canvas.ForceUpdateCanvases(); camera.Render();
                                string path = Path.Combine(outputDirectory, "shop-recipe-worst-" + recipeId + "-1280x720.png");
                                Capture(target, path); report.captures.Add(Path.GetFullPath(path));
                            }
                        }
                    }
                    finally { camera.targetTexture = null; target.Release(); UnityEngine.Object.DestroyImmediate(target); }
                }
                var a = rows.First(r => r.kind == "furniture"); var b = rows.Last(r => r.kind == "furniture");
                EN02SerializedLayout.SetDisplayActive(cardHolder, true);
                furniture.Root.SetActive(true);
                BindActualDetail(furniture, a); BindActualDetail(furniture, b);
                var detailName = furniture.Get<UIImageAndText>(668844584).Text;
                var originalFont = detailName.GetComponent<PandaLocalizedLabel>().OriginalFont;
                var originalMaterial = detailName.GetComponent<PandaLocalizedLabel>().OriginalMaterial;
                report.detailReuse = detailName.text == PandaEnglish.DataText(b.kind, b.id, "name", b.name);
                PandaLocale.SetLanguage("ko", false);
                report.detailLocaleRefresh = detailName.text == b.name;
                report.koreanFontRestore = detailName.font == originalFont && detailName.fontSharedMaterial == originalMaterial;
                PandaEnglish.Bind(detailName, "shop.hidden", "", "???");
                BindActualDetail(furniture, b);
                report.unknownToNormal = detailName.text == b.name;
                EN02SerializedLayout.SetDisplayActive(furniture.Root, false); PandaLocale.SetLanguage("en", false); EN02SerializedLayout.SetDisplayActive(furniture.Root, true);
                report.detailInactiveRefresh = detailName.text == PandaEnglish.DataText(b.kind, b.id, "name", b.name);
                card.BindName(a.kind, a.id, a.name); card.BindName(b.kind, b.id, b.name);
                PandaLocale.SetLanguage("ko", false);
                var nameLabel = cardGo.GetComponentsInChildren<PandaLocalizedLabel>(true).First(l => l.DataIdentifier == b.kind + ":" + b.id);
                var tmp = nameLabel.GetComponent<TMP_Text>();
                report.cardReuse = tmp.text == b.name;
                report.cardKoreanTypographyRestore = tmp.enableAutoSizing == authoredCardAuto && Mathf.Approximately(tmp.fontSizeMin, authoredCardMinimum)
                    && Mathf.Approximately(tmp.fontSizeMax, authoredCardMaximum) && Mathf.Approximately(tmp.lineSpacing, authoredCardLineSpacing)
                    && tmp.textWrappingMode == authoredCardWrapping && tmp.verticalAlignment == authoredCardVertical;
                PandaLocale.SetLanguage("en", false);
                report.localeRestore = tmp.text == PandaEnglish.DataText(b.kind, b.id, PandaLocale.HasTranslation("en", PandaEnglish.DataKey(b.kind, b.id, "cardName")) ? "cardName" : "name", b.name);
                EN02SerializedLayout.SetDisplayActive(cardHolder, false); PandaLocale.SetLanguage("ko", false); EN02SerializedLayout.SetDisplayActive(cardHolder, true);
                report.inactiveRefresh = tmp.text == b.name;
                recipe.Root.SetActive(true);
                var recipeController = recipe.Get<UIRecipePreview>(276378050);
                recipeController.SetHiddenStats(); PandaLocale.SetLanguage("en", false);
                PandaLocale.SetLanguage("ko", false); PandaLocale.SetLanguage("en", false);
                report.recipeHiddenLocale = recipe.Get<UIImageAndText>(2135094405).Text.text == "???"
                    && recipe.Get<UIImageAndText>(333292153).Text.text == "???";
                var compact = rows.First(r => r.id == "FOOD32");
                card.BindName("recipe", compact.id, compact.name);
                card.SetEnoughPrice(null, PandaEnglish.DataText("recipe", compact.id, "name", compact.name), Utility.ConvertToMoney(compact.price), compact.money);
                var cardName = cardGo.GetComponentsInChildren<TMP_Text>(true).First(t => t.name == "Name Text");
                report.compactRecipeReuse = cardName.text == PandaEnglish.DataText("recipe", compact.id, PandaLocale.HasTranslation("en", PandaEnglish.DataKey("recipe", compact.id, "cardName")) ? "cardName" : "shortName", compact.name);
                PandaLocale.SetLanguage("ko", false); report.compactRecipeReuse &= cardName.text == compact.name;
                PandaLocale.SetLanguage("en", false); report.compactRecipeReuse &= cardName.text == PandaEnglish.DataText("recipe", compact.id, PandaLocale.HasTranslation("en", PandaEnglish.DataKey("recipe", compact.id, "cardName")) ? "cardName" : "shortName", compact.name);
                card.SetLock(null, "???"); PandaLocale.SetLanguage("ko", false); PandaLocale.SetLanguage("en", false);
                report.cardUnknownLocale = cardName.text == "???";
                report.cardEnglishReadable = report.checkedBindings.Where(c => c.target.Contains("Actual list Prefab") && c.key.StartsWith("data.")).All(c => c.minimumRenderedSize >= 13.95f && c.layout);
                report.recipeUpgradeMeasuredRows = report.checkedBindings.Where(c => c.target.StartsWith("UI Recipe Upgrade/") && c.key.StartsWith("data.recipe.")).Select(c => c.modelId).Distinct().Count();
                report.recipeUpgradeConnectionComplete = report.recipeUpgradeMeasuredRows == report.recipeUpgradeRows;
            }
            report.limitations.Add("Details are the saved Stage1 UI serialized subtrees with passive components and production presentation bindings, not full gameplay/controller integration. Runtime open animation root scale restored to one.");
            report.limitations.Add("Measurements flag text geometry against actual authored rectangles; independent render does not prove every dynamic neighbor/mask state or Android rendering.");
            report.limitations.Add("Inactive re-entry explicitly invokes production display-only enable/disable callbacks for EditMode objects; automatic gameplay lifecycle remains an in-game review item.");
            report.limitations.Add("Saved native root Canvases use their authored CanvasScaler in an independent preview-camera viewport. The source navigation container is not substituted for that driven Canvas viewport.");
            if (!report.recipeUpgradeConnectionComplete) report.limitations.Add("Recipe upgrade target connection/rendering incomplete; do not count the declared rows as checked.");
            File.WriteAllText(Path.Combine(outputDirectory, "shop-checks.json"), JsonUtility.ToJson(report, true));
            return report;
        }
        finally
        {
            prefabTextIds.Clear();
            foreach (var layout in layouts) layout.Dispose();
            foreach (var row in rows) if (row.model) UnityEngine.Object.DestroyImmediate(row.model);
            if (host) UnityEngine.Object.DestroyImmediate(host);
            if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview);
        }
    }

    static void BindActualDetail(EN02SerializedLayout layout, Row row)
    {
        if (!row.model)
        {
            row.model = row.kind == "furniture" ? (ScriptableObject)ScriptableObject.CreateInstance<FurnitureData>()
                : row.kind == "kitchen" ? ScriptableObject.CreateInstance<KitchenUtensilData>() : ScriptableObject.CreateInstance<FoodData>();
            row.model.hideFlags = HideFlags.HideAndDontSave;
            SetModelField(row.model, "_id", row.id); SetModelField(row.model, "_name", row.name);
            SetModelField(row.model, "_description", row.description); SetModelField(row.model, "_foodType", row.food);
            SetModelField(row.model, "_moneyType", row.money); SetModelField(row.model, "_buyScore", row.buyScore);
            SetModelField(row.model, "_buyPrice", row.price); SetModelField(row.model, "_salesLocationType", SalesLocationType.Shop);
            if (row.kind == "recipe")
            {
                SetModelField(row.model, "_sellPrice", row.score); SetModelField(row.model, "_cookingTime", row.cookTime);
                SetModelField(row.model, "_needItem", row.needItem);
                SetModelField(row.model, "_needMiniGame", row.needMiniGame);
                SetModelField(row.model, "_thumbnailSprite", FindThumbnail(row));
            }
            else
            {
                SetModelField(row.model, "_setId", row.setId); SetModelField(row.model, "_addScore", row.score);
                SetModelField(row.model, "_equipEffectType", row.effectType);
                SetModelField(row.model, "_effectValue", row.kind == "furniture" ? (object)(int)row.effect : row.effect);
                SetModelField(row.model, "_type", row.kind == "furniture" ? (object)row.furnitureType : row.kitchenType);
                SetModelField(row.model, "_floorType", row.floor);
                SetModelField(row.model, "_unlockData", new UnlockConditionData(UnlockConditionType.None, "", 0));
            }
        }
        if (row.kind == "furniture")
        {
            var model = (FurnitureData)row.model;
            layout.Get<UIFurniturePreview>(576267120).SetLocalizedPresentation(model);
            PandaEnglish.BindResolver(layout.Get<TMP_Text>(735680319), "category.furniture:" + row.id, () => Utility.FurnitureTypeStringConverter(row.furnitureType));
            layout.Get<GameObject>(126099400)?.SetActive(row.floor == ERestaurantFloorType.Floor1);
            layout.Get<GameObject>(709489687)?.SetActive(row.floor != ERestaurantFloorType.Floor1);
            layout.Get<UI3LayerButton>(1130346251)?.gameObject.SetActive(false);
            layout.Get<UIButtonAndText>(264270198)?.gameObject.SetActive(false);
            layout.Get<UIButtonAndText>(864585652)?.gameObject.SetActive(false);
            layout.Get<UIButtonAndText>(1571951815)?.gameObject.SetActive(false);
            layout.Get<UIButtonAndText>(622980611)?.gameObject.SetActive(true);
        }
        else if (row.kind == "kitchen")
        {
            var model = (KitchenUtensilData)row.model;
            layout.Get<UIKitchenPreview>(200035608).SetLocalizedPresentation(model);
            PandaEnglish.BindResolver(layout.Get<TMP_Text>(398457483), "category.kitchen:" + row.id, () => Utility.KitchenUtensilTypeStringConverter(row.kitchenType));
            layout.Get<GameObject>(372517155)?.SetActive(row.floor == ERestaurantFloorType.Floor1);
            layout.Get<GameObject>(1494864473)?.SetActive(row.floor != ERestaurantFloorType.Floor1);
            layout.Get<UI3LayerButton>(170893374)?.gameObject.SetActive(false);
            layout.Get<UIButtonAndText>(778700662)?.gameObject.SetActive(false);
            layout.Get<UIButtonAndText>(792775404)?.gameObject.SetActive(false);
            layout.Get<UIButtonAndText>(2050721477)?.gameObject.SetActive(false);
            layout.Get<UIButtonAndText>(80842155)?.gameObject.SetActive(true);
        }
        else
        {
            var model = (FoodData)row.model;
            layout.Get<UIRecipePreview>(276378050).SetLocalizedPresentation(model);
            layout.Get<UIButtonAndText>(1289392413)?.gameObject.SetActive(false);
            layout.Get<UIButtonAndText>(1934878559)?.gameObject.SetActive(false);
            layout.Get<UIButtonImageText>(1227041683)?.gameObject.SetActive(false);
            layout.Get<UIImageAndText>(2119067840)?.gameObject.SetActive(false);
            layout.Get<UIButtonAndText>(1620465250)?.gameObject.SetActive(true);
        }
    }

    static void SetModelField(ScriptableObject model, string field, object value)
    {
        for (Type type = model.GetType(); type != null; type = type.BaseType)
        {
            var found = type.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
            if (found != null) { found.SetValue(model, value); return; }
        }
        throw new MissingFieldException(model.GetType().Name, field);
    }

    static void CheckCardStates(UIRestaurantAdminSlot card, Vector2Int size, Report report, EN02SerializedLayout layout, Row numericRow)
    {
        var serialized = new SerializedObject(card);
        var bind = typeof(UIRestaurantAdminSlot).GetMethod("BindState", BindingFlags.Instance | BindingFlags.NonPublic);
        TMP_Text Field(string field)
        {
            var component = serialized.FindProperty(field).objectReferenceValue as Component;
            return component is UITextAndText pair ? pair.Text1 : component is UIImageAndText image ? image.Text : null;
        }
        foreach (var state in new[] { ("_needItemImage", "아이템 필요"), ("_needItemImage", "아이템 보유"), ("_operateImage", "배치하기"), ("_useImage", "배치중"), ("_priceImage", "무료") })
        {
            foreach (string field in new[] { "_needItemImage", "_operateImage", "_useImage", "_priceImage", "_notEnoughPriceImage", "_notEnoughDiaPriceImage", "_scoreImage", "_unlockImage" })
                ((Component)serialized.FindProperty(field).objectReferenceValue).gameObject.SetActive(field == state.Item1);
            TMP_Text text = Field(state.Item1);
            bind.Invoke(card, new object[] { text, state.Item2 });
            Measure(text, new Row { kind = "shopState", id = state.Item2 }, size, report, layout);
        }
        string price = Utility.ConvertToMoney(numericRow.price);
        card.SetNotEnoughMoneyPrice(null, numericRow.name, price); Measure(Field("_notEnoughPriceImage"), numericRow, size, report, layout);
        card.SetNotEnoughDiaPrice(null, numericRow.name, price); Measure(Field("_notEnoughDiaPriceImage"), numericRow, size, report, layout);
        card.SetLowReputation(null, "???", numericRow.buyScore.ToString(CultureInfo.InvariantCulture)); Measure(Field("_scoreImage"), numericRow, size, report, layout);
    }

    static void BindUpgrade(EN02SerializedLayout layout, Row row, int level)
    {
        var controller = layout.Get<UIRecipeUpgrade>(443104381);
        layout.RefreshViewport();
        var serialized = new SerializedObject(controller);
        foreach (string field in new[] { "_upgradeButton", "_notEnoughMoneyButton", "_scoreButton", "_needItemButton" })
            ((Component)serialized.FindProperty(field).objectReferenceValue).gameObject.SetActive(false);
        controller.SetLocalizedPresentation((FoodData)row.model, level);
        Canvas.ForceUpdateCanvases();
    }

    static IEnumerable<TMP_Text> UpgradeLabels(EN02SerializedLayout layout)
    {
        var serialized = new SerializedObject(layout.Get<UIRecipeUpgrade>(443104381));
        yield return ((UIImageAndText)serialized.FindProperty("_selectGroup").objectReferenceValue).Text;
        yield return (TMP_Text)serialized.FindProperty("_levelText").objectReferenceValue;
        foreach (string field in new[] { "_currentLevelGroup", "_nextLevelGroup", "_maxLevelGroup" })
        {
            var group = new SerializedObject(serialized.FindProperty(field).objectReferenceValue);
            foreach (string textField in new[] { "_levelText", "_text1", "_text2" })
                yield return (TMP_Text)group.FindProperty(textField).objectReferenceValue;
        }
    }

    static void Measure(TMP_Text text, Row row, Vector2Int size, Report report, EN02SerializedLayout layout)
    {
        layout.RefreshViewport();
        text.ForceMeshUpdate(true, true); report.measuredLabels++;
        report.minimumFontSize = Mathf.Min(report.minimumFontSize, text.fontSize);
        string reason = "";
        if (Regex.IsMatch(PandaLocalizedLabel.VisibleCharacters(text.text), "[가-힣]")) { report.koreanFallback++; reason += "Korean fallback; "; }
        var label = text.GetComponent<PandaLocalizedLabel>();
        if (label && label.LastResult != null && label.LastResult.Status == PandaLocale.TranslationStatus.MissingTranslation && label.DataIdentifier == row.kind + ":" + row.id) { report.missingEnglish++; reason += "Missing translation; "; }
        if (text.font && !text.font.HasCharacters(PandaLocalizedLabel.VisibleCharacters(text.text), out uint[] _, true, true)) { report.glyphFailures++; reason += "Missing glyph; "; }
        float availableWidth = text.rectTransform.rect.width - text.margin.x - text.margin.z;
        float availableHeight = text.rectTransform.rect.height - text.margin.y - text.margin.w;
        // GetPreferredValues evaluates at the base/max size and also alters TMP auto-size state.
        // Inspect the mesh actually produced at its resolved size instead.
        Bounds ink = EN02SerializedLayout.VisibleGlyphBounds(text);
        Vector2 preferred = ink.size;
        Rect rect = text.rectTransform.rect;
        bool exceeds = ink.min.x < rect.xMin + text.margin.x - 1 || ink.max.x > rect.xMax - text.margin.z + 1
            || ink.min.y < rect.yMin + text.margin.w - 1 || ink.max.y > rect.yMax - text.margin.y + 1
            || (text.overflowMode != TextOverflowModes.Overflow && text.isTextOverflowing);
        if (!exceeds && text.isTextOverflowing) report.typographicOverflowOnly++;
        if (exceeds) { report.overflow++; reason += "Text exceeds authored area; "; }
        bool lineOverlap = false;
        for (int line = 1; line < text.textInfo.lineCount; line++)
        {
            Bounds previous = EN02SerializedLayout.VisibleLineGlyphBounds(text, line - 1);
            Bounds next = EN02SerializedLayout.VisibleLineGlyphBounds(text, line);
            if (previous.size.y > 0 && next.size.y > 0 && previous.min.y < next.max.y - .1f) lineOverlap = true;
        }
        if (lineOverlap) { report.overlappingLines++; reason += "Visible lines overlap; "; }
        if (text.overflowMode == TextOverflowModes.Ellipsis || text.overflowMode == TextOverflowModes.Truncate) { report.clipped++; reason += "Ellipsis/truncate mode; "; }
        // Compact card names alone use their reviewed 14px minimum; other product labels retain 15px.
        bool compactCard = prefabTextIds.TryGetValue(text.GetInstanceID(), out long prefabId) && prefabId == 6045249944111013996L;
        float readableMinimum = compactCard ? 14 : 15;
        if ((text.enableAutoSizing && text.fontSize < text.fontSizeMin - .1f) || text.fontSize < readableMinimum - .05f) { report.smallText++; reason += "Below English reference minimum " + readableMinimum + "; "; }
        long sourceId = layout.Objects.FirstOrDefault(p => p.Value == text).Key;
        if (sourceId == 0) prefabTextIds.TryGetValue(text.GetInstanceID(), out sourceId);
        string source = (layout.Objects.Values.Contains(text) ? "Assets/Scenes/Stage1.unity" : "Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurant FoodType Slot.prefab") + ":" + sourceId;
        string path = HierarchyPath(text.transform);
        if (reason.Length > 0 && !report.problems.Any(p => p.kind == row.kind && p.id == row.id && p.source == source && p.text == text.text && p.reason == reason && p.width == size.x))
            report.problems.Add(new Problem { kind = row.kind, id = row.id, location = path, source = source, text = text.text, reason = reason, width = size.x, height = size.y, fontSize = text.fontSize, minimum = text.fontSizeMin, maximum = text.fontSizeMax, lines = text.textInfo.lineCount, area = text.rectTransform.rect.size, preferred = preferred });
        string key = TranslationKey(text, row);
        var binding = report.checkedBindings.FirstOrDefault(b => b.kind == row.kind && b.modelId == row.id && b.target == path && b.key == key);
        if (binding == null)
        {
            binding = new BindingCheck { kind = row.kind, modelId = row.id, key = key, target = path, source = source, translationRequired = !string.IsNullOrEmpty(key) };
            report.checkedBindings.Add(binding);
        }
        binding.translated &= !Regex.IsMatch(PandaLocalizedLabel.VisibleCharacters(text.text), "[가-힣]") && (label == null || label.LastResult == null || label.LastResult.Status != PandaLocale.TranslationStatus.MissingTranslation || string.IsNullOrEmpty(key));
        binding.glyphs &= !reason.Contains("Missing glyph"); binding.layout &= !exceeds && !lineOverlap;
        binding.minimumRenderedSize = Math.Min(binding.minimumRenderedSize, text.fontSize);
        string resolution = size.x + "x" + size.y;
        if (!binding.resolutions.Contains(resolution)) binding.resolutions.Add(resolution);
    }

    static string HierarchyPath(Transform transform)
    {
        string path = transform.name;
        for (var p = transform.parent; p && p.name != "EN02 shop isolated display"; p = p.parent) path = p.name + "/" + path;
        return path;
    }

    static string IndexPath(Transform target, Transform root)
    {
        string path = "";
        for (var current = target; current != root; current = current.parent) path = current.GetSiblingIndex() + "/" + path;
        return path;
    }

    static string TranslationKey(TMP_Text text, Row row)
    {
        var label = text.GetComponent<PandaLocalizedLabel>();
        if (label && label.enabled)
            return new SerializedObject(label).FindProperty("key").stringValue;
        string resolverId = text.GetComponent<PandaEnglishResolver>()?.DataIdentifier ?? "";
        if (resolverId.StartsWith("category.food:")) return "category.food." + row.food;
        if (resolverId.StartsWith("category.furniture:")) return "category.furniture." + row.furnitureType;
        if (resolverId.StartsWith("category.kitchen:")) return "category.kitchen." + row.kitchenType;
        if (text.name == "Set Effect Text") return "effect.set." + row.kind;
        if (text.name == "Set Text") return "category.food." + row.food;
        if (text.name == "Effect Text" && row.kind != "recipe")
        {
            return row.effectType == EquipEffectType.AddMaxTip ? "effect.equip.capacity" : row.effectType == EquipEffectType.AddCookSpeed ? "effect.equip.cooking" : row.effectType == EquipEffectType.AddDishWashSpeedMul ? "effect.equip.washing" : "effect.equip.tips";
        }
        // Unkeyed numeric presentation (price, time, level or required rating)
        // is measured but does not count as an English translation connection.
        return row.price <= 0 && text.transform.parent.name.Contains("Buy") ? "shop.free" : string.Empty;
    }

    static bool IsCurrentBinding(TMP_Text text, Row row)
    {
        if (!text.gameObject.activeInHierarchy) return false;
        var label = text.GetComponent<PandaLocalizedLabel>();
        var resolver = text.GetComponent<PandaEnglishResolver>();
        string id = row.kind + ":" + row.id;
        string resolverId = resolver ? resolver.DataIdentifier ?? "" : "";
        return (label && label.enabled && (label.DataIdentifier == id || (label.DataIdentifier ?? "").StartsWith("category.food:") || (text.gameObject.activeInHierarchy && (label.DataIdentifier ?? "").StartsWith("shop.state:"))))
            || (resolver && resolver.IsBound && (resolverId == id || resolverId == "category." + row.kind + ":" + row.id || resolverId.StartsWith("category.food:")));
    }

    static List<Row> ReadRows()
    {
        var rows = new List<Row>();
        foreach (string file in Directory.GetFiles("Assets/Resources/FurnitureData/CSVData", "*.csv").Concat(Directory.GetFiles("Assets/Resources/KitchenUtensilData/CSVData", "*.csv")))
        {
            foreach (string line in File.ReadAllLines(file).Skip(1))
            {
                string[] c = Utility.SplitCsvLine(line); if (c.Length < 9 || string.IsNullOrWhiteSpace(c[0])) continue;
                bool furniture = file.Contains("FurnitureData"); string prefix = Regex.Match(c[0], @"^[A-Z]+").Value;
                int index = c[0].Contains("_") ? int.Parse(c[0].Substring(c[0].IndexOf('_') + 1)) - 1 : 0;
                int floorColumn = prefix == "SINK" ? 10 : 9;
                var row = new Row { kind = furniture ? "furniture" : "kitchen", id = c[0].Trim(), name = c[1].Trim(), food = Utility.GetFoodType(c[2].Trim()), setId = c[3].Trim(), score = int.Parse(c[4]), effect = float.Parse(c[5], CultureInfo.InvariantCulture), buyScore = int.Parse(c[6]), price = int.Parse(c[8]), money = c[7].Trim() == "게임 머니" || c[7].Trim() == "코인" ? MoneyType.Gold : MoneyType.Dia, floor = c.Length > floorColumn && c[floorColumn].Contains("2") ? ERestaurantFloorType.Floor2 : ERestaurantFloorType.Floor1 };
                row.effectType = prefix == "COUNTER" ? EquipEffectType.AddMaxTip : prefix == "COOKER" ? EquipEffectType.AddCookSpeed : prefix == "SINK" ? EquipEffectType.AddDishWashSpeedMul : EquipEffectType.AddTipPerMinute;
                if (furniture) row.furnitureType = prefix == "TABLE" ? (FurnitureType)index : prefix == "ACC" ? FurnitureType.Acc : (FurnitureType)Enum.Parse(typeof(FurnitureType), char.ToUpper(prefix[0]) + prefix.Substring(1).ToLower());
                else row.kitchenType = prefix == "COOKER" ? (KitchenUtensilType)index : prefix == "COOKTOOL" ? KitchenUtensilType.CookingTools : prefix == "KITCHENRACK" ? KitchenUtensilType.Kitchenrack : (KitchenUtensilType)Enum.Parse(typeof(KitchenUtensilType), char.ToUpper(prefix[0]) + prefix.Substring(1).ToLower());
                rows.Add(row);
            }
        }
        foreach (string line in File.ReadAllLines("Assets/Resources/FoodData/FoodDataList.csv").Skip(1))
        {
            string[] c = line.Split(','); if (c.Length < 13 || string.IsNullOrWhiteSpace(c[0])) continue;
            int.TryParse(c[8], out int buyScore); int.TryParse(c[10], out int price); int.TryParse(c[11], out int sell);
            float.TryParse(c[12], NumberStyles.Float, CultureInfo.InvariantCulture, out float cook);
            rows.Add(new Row { kind = "recipe", id = c[0].Replace(" ", ""), name = c[1], description = c[3], food = Utility.GetFoodType(c[2].Replace(" ", "")), score = sell, buyScore = buyScore, price = price, cookTime = cook, needItem = c[7].Replace(" ", ""), needMiniGame = c[4].Replace(" ", "") == "o" });
        }
        return rows;
    }

    static void Capture(RenderTexture target, string path)
    {
        var previous = RenderTexture.active; RenderTexture.active = target;
        var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        try { image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); image.Apply(); File.WriteAllBytes(path, image.EncodeToPNG()); }
        finally { RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(image); }
    }

    static Sprite FindThumbnail(Row row)
    {
        string id = row.id.Split('_')[0];
        string folder = row.kind == "furniture" ? "Assets/Resources/FurnitureData/Sprites" : row.kind == "kitchen" ? "Assets/Resources/KitchenUtensilData/Sprites" : "Assets/Resources/FoodData/ThumbnailSprites";
        var candidates = AssetDatabase.FindAssets(id + " t:Sprite", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
            .SelectMany(AssetDatabase.LoadAllAssetsAtPath).OfType<Sprite>().Where(sprite => sprite.name.StartsWith(id + "_", StringComparison.OrdinalIgnoreCase)).ToArray();
        return candidates.FirstOrDefault(sprite => sprite.name.Contains("썸네일"))
            ?? candidates.FirstOrDefault(sprite => !sprite.name.Contains("의자") && !sprite.name.Contains("체어"));
    }
}
#endif
