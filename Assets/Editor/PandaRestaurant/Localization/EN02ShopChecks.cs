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

public static partial class EN02ShopChecks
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


    [Serializable] public sealed class CompactShopReport
    {
        public string method = "Authored Stage1 floor button and UIKitchenTab with actual UITabSlot Prefab cloning/Init; normal UpdateUIOptimized and isolated preview share RefreshSlots -> UITabSlot.UpdateUI -> BindResolver. No UserInfo replacement, gameplay Init, Play, SDK or transaction.";
        public bool allPassed, destinationStates, clickDestinations, dataRefresh, otherCategories, inactiveReentry, localeRestore, cardNameFallback, cardReuse, typographyRestore;
        public int cardModels, observations, overflow, clipped, overlap, tooSmall, missingGlyphs, staleNames;
        public int cardAdjacentOverlap, cardMultiline;
        public bool clickSoundRegistryPreserved;
        public bool originalOswaldPreserved, cardFontLocaleRestore = true;
        public CompactFontSnapshot originalOswaldBefore, originalOswaldAfter;
        public int detailModels;
        public bool detailReuse, detailLocaleRestore, detailTypographyRestore;
        public int assignmentFloorObservations, cardFloorObservations;
        public int restoredKoreanObservations, restoredKoreanOverflow;
        public bool assignmentFloorRestore = true, cardFloorRestore = true;
        public List<CompactObservation> measurements = new List<CompactObservation>();
        public List<string> captures = new List<string>();
        public List<string> limitations = new List<string>();
    }
    [Serializable] public sealed class CompactObservation
    {
        public string phase, context, source, modelId, key, text, fontAsset, sourceFont;
        public int width, height, lines;
        public float fontSize, nominalScreenPixels, visibleScreenHeight;
        public Vector2 authoredArea, visibleInk;
        public bool outsideArea, outsideVisibleInterior, masked, overlap, adjacentOverlap, tooSmall, glyphs;
    }

    sealed class ScopedCompactClickSound : IDisposable
    {
        readonly Dictionary<string, Muks.DataBind.BindData<UnityEngine.Events.UnityAction>> entries;
        readonly Muks.DataBind.BindData<UnityEngine.Events.UnityAction> previous, owned;
        readonly UnityEngine.Events.UnityAction previousAction, noOp;
        public bool Preserved { get; private set; }
        public ScopedCompactClickSound()
        {
            var container = typeof(Muks.DataBind.DataBind).GetField("_unityActionBindDic", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            entries = (Dictionary<string, Muks.DataBind.BindData<UnityEngine.Events.UnityAction>>)container.GetType().GetField("_dataContainerDic", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(container);
            if (entries.TryGetValue("ButtonClickSound", out previous)) previousAction = previous.Item;
            else
            {
                noOp = () => { };
                Muks.DataBind.DataBind.SetUnityActionValue("ButtonClickSound", noOp);
                owned = entries["ButtonClickSound"];
            }
        }
        public void Dispose()
        {
            if (owned != null && entries.TryGetValue("ButtonClickSound", out var current) && ReferenceEquals(current, owned) && current.Item == noOp)
                entries.Remove("ButtonClickSound");
            Preserved = previous != null ? entries.TryGetValue("ButtonClickSound", out var original) && ReferenceEquals(original, previous) && original.Item == previousAction : !entries.ContainsKey("ButtonClickSound");
        }
    }

    public static CompactShopReport RunConciseChecks(string outputDirectory)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("EditMode only.");
        Directory.CreateDirectory(outputDirectory);
        var report = new CompactShopReport();
        report.originalOswaldBefore = CompactOswaldSnapshot();
        var rows = ReadRows();
        report.cardModels = rows.Count;
        var preview = EditorSceneManager.NewPreviewScene();
        GameObject host = null, template = null, cardGo = null;
        var layouts = new List<EN02SerializedLayout>();
        ScopedCompactClickSound clickSound = null;
        try
        {
            clickSound = new ScopedCompactClickSound();
            host = new GameObject("EN03 compact shop isolated display", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            SceneManager.MoveGameObjectToScene(host, preview);
            var cameraGo = new GameObject("EN03 compact shop camera", typeof(Camera));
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
                var kitchenLayout = EN02SerializedLayout.Build("Assets/Scenes/Stage1.unity", 1241250336, host.transform, typeof(UIKitchenTab), typeof(UIFurnitureTab), typeof(UIStaffTab), typeof(UIRecipeTab)); layouts.Add(kitchenLayout);
                var floorLayout = EN02SerializedLayout.Build("Assets/Scenes/Stage1.unity", 2071715009, host.transform, typeof(UIFloorButtonGroup), typeof(UIKitchenTab), typeof(UIFurnitureTab), typeof(UIStaffTab), typeof(UIRecipeTab)); layouts.Add(floorLayout);
                var cardLayout = EN02SerializedLayout.Build("Assets/Scenes/Stage1.unity", 200035608, host.transform); layouts.Add(cardLayout);
                var furnitureFloorLayout = EN02SerializedLayout.Build("Assets/Scenes/Stage1.unity", 576267120, host.transform); layouts.Add(furnitureFloorLayout);
                var staffFloorLayout = EN02SerializedLayout.Build("Assets/Scenes/Stage1.unity", 391691775, host.transform, typeof(UIStaffPreview)); layouts.Add(staffFloorLayout);
                var kitchen = kitchenLayout.Get<UIKitchenTab>(1241250336);
                var floor = floorLayout.Get<UIFloorButtonGroup>(2071715009);
                var floorText = floorLayout.Get<TMP_Text>(345514775);
                // Hydrate the authored one-element image array explicitly; the generic reader does not map arrays.
                var floorSerialized = new SerializedObject(floor);
                var floorImages = floorSerialized.FindProperty("_buttonGroupImages"); floorImages.arraySize = 1;
                floorImages.GetArrayElementAtIndex(0).objectReferenceValue = floorLayout.Get<Image>(1330630197);
                floorSerialized.ApplyModifiedPropertiesWithoutUndo();
                // Keep actual Prefab geometry and passive components, with isolated font atlases.
                var holder = new GameObject("Runtime templates", typeof(RectTransform)); holder.transform.SetParent(host.transform, false); holder.SetActive(false);
                var floorPresenterGo = new GameObject("Floor visibility presentation fixture"); floorPresenterGo.transform.SetParent(holder.transform,false);
                var floorPresenter = floorPresenterGo.AddComponent<UIRestaurantAdmin>();
                var floorPresenterFields = new SerializedObject(floorPresenter);
                floorPresenterFields.FindProperty("_floor1Object").objectReferenceValue = floorLayout.Get<GameObject>(1550990069);
                floorPresenterFields.FindProperty("_vipFloorObject").objectReferenceValue = floorLayout.Get<GameObject>(1050787246);
                floorPresenterFields.FindProperty("_floor1ButtonGroup").objectReferenceValue = floorLayout.Get<GameObject>(1255328288);
                var vipGroups = floorPresenterFields.FindProperty("_vipRoomButtonGroups");
                long[] vipGroupIds = {1601054147,1367993165,953635475,1613718912,2016003943}; vipGroups.arraySize = vipGroupIds.Length;
                for(int i=0;i<vipGroupIds.Length;i++)vipGroups.GetArrayElementAtIndex(i).objectReferenceValue = floorLayout.Get<GameObject>(vipGroupIds[i]);
                floorPresenterFields.ApplyModifiedPropertiesWithoutUndo();
                var updateFloorVisibility = typeof(UIRestaurantAdmin).GetMethod("UpdateFloorButtonGroups",BindingFlags.Instance|BindingFlags.NonPublic);
                var tabAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantAdminTabSlot.prefab");
                template = UnityEngine.Object.Instantiate(tabAsset, holder.transform, false);
                CompactClonePrefabTypography(template, kitchenLayout);
                var kitchenSerialized = new SerializedObject(kitchen);
                kitchenSerialized.FindProperty("_slotPrefab").objectReferenceValue = template.GetComponent<UITabSlot>(); kitchenSerialized.ApplyModifiedPropertiesWithoutUndo();
                kitchen.Init();
                CompactSelectKitchen(kitchenLayout);
                CompactSelectKitchen(floorLayout);
                var slots = (UITabSlot[])typeof(UIKitchenTab).GetField("_slots", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(kitchen);
                var originalTabFont = slots[0].TypeText.font;
                var originalTabMinimum = slots[0].TypeText.fontSizeMin;
                var originalTabMaximum = slots[0].TypeText.fontSizeMax;
                var originalTabWrapping = slots[0].TypeText.textWrappingMode;
                var cardAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurant FoodType Slot.prefab");
                // Disable the authored parent before Instantiate so OnEnable never touches the original English override atlas.
                cardLayout.Root.SetActive(false);
                cardGo = UnityEngine.Object.Instantiate(cardAsset, cardLayout.Get<RectTransform>(514066394), false);
                var card = cardGo.GetComponent<UIRestaurantAdminFoodTypeSlot>();
                var detailName = cardLayout.Get<TMP_Text>(625418525);
                var detailRows = rows.Where(r => r.kind == "kitchen" && new[] { "COOKTOOL09", "KITCHENRACK01", "KITCHENRACK03", "KITCHENRACK04", "KITCHENRACK08", "KITCHENRACK10", "KITCHENRACK11", "KITCHENRACK12", "KITCHENRACK14" }.Contains(r.id)).ToArray();
                report.detailModels = detailRows.Length;
                report.detailReuse = report.detailLocaleRestore = report.detailTypographyRestore = detailRows.Length == 9;
                var oldDetailNames = new Dictionary<string,string> { { "COOKTOOL09", "Hanging Kitchen Tools" }, { "KITCHENRACK01", "Basic Kitchen Shelf" }, { "KITCHENRACK03", "Cabin Kitchen Shelf" }, { "KITCHENRACK04", "Red Kitchen Shelf" }, { "KITCHENRACK08", "Single Kitchen Shelf" }, { "KITCHENRACK11", "Chic Kitchen Basket" }, { "KITCHENRACK12", "Home Kitchen Shelf" }, { "KITCHENRACK14", "Safari Kitchen Shelf" } };
                var cardText = (TMP_Text)new SerializedObject(card).FindProperty("_nameText").objectReferenceValue;
                CompactClonePrefabTypography(cardGo, cardLayout);
                var cardAdjacent = CompactCardAdjacentGraphics(card);
                var cardRect = (RectTransform)cardGo.transform;
                // Actual Kitchen UI/Main (0.9), list Content, GridLayoutGroup and Viewport masks are retained.
                LayoutRebuilder.ForceRebuildLayoutImmediate(cardRect.parent as RectTransform);
                var fixtureA = ScriptableObject.CreateInstance<KitchenUtensilData>();
                var fixtureB = ScriptableObject.CreateInstance<KitchenUtensilData>();
                fixtureA.hideFlags = fixtureB.hideFlags = HideFlags.HideAndDontSave;
                try
                {
                    var shelfA = rows.First(r => r.kind == "kitchen" && r.id == "KITCHENRACK01");
                    var shelfB = rows.First(r => r.kind == "kitchen" && r.id == "KITCHENRACK02");
                    SetModelField(fixtureA, "_id", shelfA.id); SetModelField(fixtureA, "_name", shelfA.name); SetModelField(fixtureA, "_thumbnailSprite", FindThumbnail(shelfA));
                    SetModelField(fixtureB, "_id", shelfB.id); SetModelField(fixtureB, "_name", shelfB.name); SetModelField(fixtureB, "_thumbnailSprite", FindThumbnail(shelfB));
                    int clicks1 = 0, clicks2 = 0;
                    typeof(UIFloorButtonGroup).GetField("_floor1ButtonClicked", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(floor, new UnityEngine.Events.UnityAction(() => clicks1++));
                    typeof(UIFloorButtonGroup).GetField("_floor2ButtonClicked", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(floor, new UnityEngine.Events.UnityAction(() => clicks2++));
                    var click = typeof(UIFloorButtonGroup).GetMethod("OnToggleButtonClicked", BindingFlags.Instance | BindingFlags.NonPublic);
                    report.destinationStates = report.clickDestinations = report.dataRefresh = report.otherCategories = report.inactiveReentry = report.localeRestore = report.cardNameFallback = report.cardReuse = report.typographyRestore = true;
                    foreach (var size in new[] { new Vector2Int(1920,1080), new Vector2Int(1280,720), new Vector2Int(1024,768) })
                    {
                        var target = new RenderTexture(size.x, size.y, 24); target.Create(); camera.targetTexture = target;
                        try
                        {
                            camera.orthographicSize = size.y / 2f;
                            typeof(CanvasScaler).GetMethod("Handle", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(scaler, null);
                            foreach (var layout in layouts) layout.RefreshViewport();
                            foreach(var layout in layouts)layout.Root.SetActive(false);
                            floorLayout.Root.SetActive(true); cardGo.SetActive(false);
                            var toggle = (Button)new SerializedObject(floor).FindProperty("_toggleButton").objectReferenceValue;
                            for (int state = 0; state < 3; state++)
                            {
                                var current = state == 2 ? ERestaurantFloorType.Floor2 : ERestaurantFloorType.Floor1;
                                updateFloorVisibility.Invoke(floorPresenter,new object[] { current });
                                foreach(var tab in floorLayout.Root.GetComponentsInChildren<UIRestaurantAdminTab>(true))
                                    typeof(UIRestaurantAdminTab).GetMethod("UpdateTabBackground",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(tab,new object[] { current });
                                floor.SetLocalizedPresentation(current, state != 0);
                                string expected = state == 1 ? "VIP" : "1F";
                                report.destinationStates &= floorText.text == expected;
                                int old1 = clicks1, old2 = clicks2;
                                click.Invoke(floor, null);
                                report.clickDestinations &= state == 0 ? clicks1 == old1 && clicks2 == old2 : state == 1 ? clicks2 == old2 + 1 && clicks1 == old1 : clicks1 == old1 + 1 && clicks2 == old2;
                                string key = "category.floor." + (state == 1 ? "Floor2" : "Floor1");
                                if (state > 0)
                                {
                                    floorText.text = state == 1 ? "VIP Room" : "Floor 1";
                                    CompactMeasure(report, floorText, "before", "floor.destination." + state, "Assets/Scenes/Stage1.unity:345514775", "", key, size, camera, toggle.transform as RectTransform, 18);
                                    CompactCapture(report, camera, target, outputDirectory, "shop-floor-before-" + state + "-" + size.x + "x" + size.y + ".png");
                                    floor.SetLocalizedPresentation(current, true);
                                }
                                CompactMeasure(report, floorText, "after", "floor.destination." + state, "Assets/Scenes/Stage1.unity:345514775", "", key, size, camera, toggle.transform as RectTransform, 18);
                                CompactCapture(report, camera, target, outputDirectory, "shop-floor-after-" + state + "-" + size.x + "x" + size.y + ".png");
                            }
                            PandaLocale.SetLanguage("ko", false); report.localeRestore &= floorText.text == "1층";
                            PandaLocale.SetLanguage("en", false); report.localeRestore &= floorText.text == "1F";
                            floorLayout.Root.SetActive(false); kitchenLayout.Root.SetActive(true); kitchen.gameObject.SetActive(true);
                            kitchen.SetLocalizedPresentation(ERestaurantFloorType.Floor1, t => t == KitchenUtensilType.Kitchenrack ? fixtureA : null);
                            var shelf = slots[(int)KitchenUtensilType.Kitchenrack];
                            shelf.TypeText.text = "Kitchen Shelves";
                            CompactMeasure(report, shelf.TypeText, "before", "kitchen.tab", "Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantAdminTabSlot.prefab:5735400611099909931", "Kitchenrack", "category.kitchen.Kitchenrack", size, camera, null, 15);
                            CompactCapture(report, camera, target, outputDirectory, "shop-kitchen-before-" + size.x + "x" + size.y + ".png");
                            kitchen.SetLocalizedPresentation(ERestaurantFloorType.Floor2, t => t == KitchenUtensilType.Kitchenrack ? fixtureB : null);
                            var actualShelfImage = (Image)new SerializedObject(shelf).FindProperty("_image").objectReferenceValue;
                            report.dataRefresh &= actualShelfImage.sprite == fixtureB.ThumbnailSprite && shelf.TypeText.text == "Shelf";
                            for (int i = 0; i < slots.Length; i++)
                            {
                                string expected = Utility.KitchenUtensilTypeStringConverter((KitchenUtensilType)i);
                                report.otherCategories &= slots[i].TypeText.text == expected;
                                CompactMeasure(report, slots[i].TypeText, "after", "kitchen.tab", "Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantAdminTabSlot.prefab:5735400611099909931", ((KitchenUtensilType)i).ToString(), "category.kitchen." + ((KitchenUtensilType)i), size, camera, null, 15);
                            }
                            CompactCapture(report, camera, target, outputDirectory, "shop-kitchen-after-" + size.x + "x" + size.y + ".png");
                            PandaLocale.SetLanguage("ko", false);
                            report.localeRestore &= shelf.TypeText.text == "주방 선반";
                            report.typographyRestore &= slots[0].TypeText.font == originalTabFont && Mathf.Approximately(slots[0].TypeText.fontSizeMin, originalTabMinimum) && Mathf.Approximately(slots[0].TypeText.fontSizeMax, originalTabMaximum) && slots[0].TypeText.textWrappingMode == originalTabWrapping;
                            EN02SerializedLayout.SetDisplayActive(kitchenLayout.Root, false); PandaLocale.SetLanguage("en", false); EN02SerializedLayout.SetDisplayActive(kitchenLayout.Root, true);
                            kitchen.SetLocalizedPresentation(ERestaurantFloorType.Floor1, t => t == KitchenUtensilType.Kitchenrack ? fixtureA : null);
                            report.inactiveReentry &= shelf.TypeText.text == "Shelf";
                            kitchenLayout.Root.SetActive(false); cardLayout.Root.SetActive(true); cardGo.SetActive(true);
                            LayoutRebuilder.ForceRebuildLayoutImmediate(cardRect.parent as RectTransform);
                            cardGo.SetActive(false);
                            foreach (var row in detailRows)
                            {
                                BindActualDetail(cardLayout,row);
                                string expected = PandaEnglish.DataText("kitchen",row.id,"name",row.name);
                                report.detailReuse &= detailName.text == expected;
                                if(detailName.text != expected)report.staleNames++;
                                if(oldDetailNames.TryGetValue(row.id,out var oldEnglish))
                                {
                                    detailName.text = oldEnglish;
                                    CompactMeasure(report,detailName,"before","kitchen.detailName","Assets/Scenes/Stage1.unity:625418525",row.id,PandaEnglish.DataKey("kitchen",row.id,"name"),size,camera,null,15);
                                    CompactCapture(report,camera,target,outputDirectory,"shop-detail-before-"+row.id+"-"+size.x+"x"+size.y+".png");
                                    BindActualDetail(cardLayout,row);
                                }
                                CompactMeasure(report,detailName,"after","kitchen.detailName","Assets/Scenes/Stage1.unity:625418525",row.id,PandaEnglish.DataKey("kitchen",row.id,"name"),size,camera,null,15);
                                CompactCapture(report,camera,target,outputDirectory,"shop-detail-after-"+row.id+"-"+size.x+"x"+size.y+".png");
                                var localized = detailName.GetComponent<PandaLocalizedLabel>();
                                var originalFont = localized.OriginalFont; var originalMaterial = localized.OriginalMaterial;
                                PandaLocale.SetLanguage("ko",false);
                                report.detailLocaleRestore &= detailName.text == row.name;
                                report.detailTypographyRestore &= detailName.font == originalFont && detailName.fontSharedMaterial == originalMaterial;
                                PandaLocale.SetLanguage("en",false);
                                report.detailLocaleRestore &= detailName.text == expected;
                            }
                            cardGo.SetActive(true);
                            foreach (var row in rows)
                            {
                                card.BindName(row.kind, row.id, row.name);
                                card.SetEnoughPrice(null, PandaEnglish.DataText(row.kind, row.id, "name", row.name), "1", MoneyType.Gold);
                                string field = PandaLocale.HasTranslation("en", PandaEnglish.DataKey(row.kind, row.id, "cardName")) ? "cardName" : row.kind == "recipe" && row.id == "FOOD32" ? "shortName" : "name";
                                string expected = PandaEnglish.DataText(row.kind, row.id, field, row.name);
                                report.cardNameFallback &= cardText.text == expected && !Regex.IsMatch(cardText.text, "[가-힣]");
                                if (cardText.text != expected) { report.staleNames++; report.cardReuse = false; }
                                CompactMeasure(report, cardText, "after", "shop.smallName", "Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurant FoodType Slot.prefab:6045249944111013996", row.id, PandaEnglish.DataKey(row.kind,row.id,field), size, camera, null, 20);
                                var measuredCard = report.measurements[report.measurements.Count-1];
                                measuredCard.adjacentOverlap = CompactAdjacentIntersects(cardText, cardAdjacent);
                                if(measuredCard.adjacentOverlap)report.cardAdjacentOverlap++;
                                if(measuredCard.lines!=1)report.cardMultiline++;
                                if(new[] {"RACK08","TABLE14_01","FRIDGE06"}.Contains(row.id)) CompactCapture(report,camera,target,outputDirectory,"shop-small-worst-"+row.id+"-"+size.x+"x"+size.y+".png");
                            }
                            foreach (var shelfRow in new[] { shelfA, shelfB })
                            {
                                BindActualDetail(cardLayout,shelfRow);
                                card.BindName("kitchen", shelfRow.id, shelfRow.name); card.SetEnoughPrice(null, PandaEnglish.DataText("kitchen",shelfRow.id,"name",shelfRow.name), "1", MoneyType.Gold);
                                CompactCapture(report, camera, target, outputDirectory, "shop-small-name-" + shelfRow.id + "-" + size.x + "x" + size.y + ".png");
                            }
                            PandaLocale.SetLanguage("ko", false); report.cardReuse &= cardText.text == shelfB.name;
                            var cardLocalized = cardText.GetComponent<PandaLocalizedLabel>();
                            report.cardFontLocaleRestore &= cardText.font == cardLocalized.OriginalFont && cardText.fontSharedMaterial == cardLocalized.OriginalMaterial;
                            PandaLocale.SetLanguage("en", false); report.cardReuse &= cardText.text == PandaEnglish.DataText("kitchen",shelfB.id,"name",shelfB.name);
                            // Measure the actual three Preview LeftText consumers, with each floor and EN -> KO -> EN restoration.
                            foreach(var targetView in new[] {
                                new { kind="kitchen", layout=cardLayout, controller=(Component)cardLayout.Get<UIKitchenPreview>(200035608), textId=1512272302L },
                                new { kind="furniture", layout=furnitureFloorLayout, controller=(Component)furnitureFloorLayout.Get<UIFurniturePreview>(576267120), textId=1576815770L },
                                new { kind="staff", layout=staffFloorLayout, controller=(Component)staffFloorLayout.Get<UIStaffPreview>(391691775), textId=2135924392L } })
                            {
                                foreach(var layout in layouts)layout.Root.SetActive(false);
                                targetView.layout.Root.SetActive(true); cardGo.SetActive(false);
                                var viewFields = new SerializedObject(targetView.controller);
                                foreach(string field in new[] {"_buyButton","_notEnoughMoneyButton","_scoreButton","_equipButton"})
                                    ((Component)viewFields.FindProperty(field).objectReferenceValue).gameObject.SetActive(false);
                                var usingButton=(UI3LayerButton)viewFields.FindProperty("_usingButton").objectReferenceValue;
                                usingButton.gameObject.SetActive(true);
                                var left = targetView.layout.Get<TMP_Text>(targetView.textId);
                                foreach(var current in new[] {ERestaurantFloorType.Floor1,ERestaurantFloorType.Floor2,ERestaurantFloorType.Floor3})
                                {
                                    usingButton.SetBackgroundColor(Utility.GetFloorColor(current)); usingButton.SetLeftImageColor(Utility.GetFloorBoldColor(current));
                                    Utility.BindFloorDisplay(left,current);
                                    var originalFont=left.GetComponent<PandaLocalizedLabel>().OriginalFont;
                                    var originalMaterial=left.GetComponent<PandaLocalizedLabel>().OriginalMaterial;
                                    string upper=current==ERestaurantFloorType.Floor1?"1F":current==ERestaurantFloorType.Floor2?"VIP":"3F";
                                    for(int languageStep=0;languageStep<3;languageStep++)
                                    {
                                        PandaLocale.SetLanguage(languageStep==1?"ko":"en",false);
                                        report.assignmentFloorRestore &= left.text==(languageStep==1?upper.ToLowerInvariant():upper);
                                        if(languageStep==1)report.assignmentFloorRestore &= left.font==originalFont && left.fontSharedMaterial==originalMaterial;
                                        CompactMeasure(report,left,languageStep==1?"restored-ko":"after","floor.assignment."+targetView.kind+"."+languageStep,"Assets/Scenes/Stage1.unity:"+targetView.textId,current.ToString(),"",size,camera,null,15);
                                        report.assignmentFloorObservations++;
                                    }
                                    CompactCapture(report,camera,target,outputDirectory,"shop-floor-status-"+targetView.kind+"-"+current+"-"+size.x+"x"+size.y+".png");
                                }
                            }
                            foreach(var layout in layouts)layout.Root.SetActive(false);
                            cardLayout.Root.SetActive(true); cardGo.SetActive(true);
                            var usePair=(UITextAndText)new SerializedObject(card).FindProperty("_useImage").objectReferenceValue;
                            foreach(var current in new[] {ERestaurantFloorType.Floor1,ERestaurantFloorType.Floor2,ERestaurantFloorType.Floor3})
                            {
                                card.SetUse(null,shelfB.name,"배치중",current);
                                string upper=current==ERestaurantFloorType.Floor1?"1F":current==ERestaurantFloorType.Floor2?"VIP":"3F";
                                for(int languageStep=0;languageStep<3;languageStep++)
                                {
                                    PandaLocale.SetLanguage(languageStep==1?"ko":"en",false);
                                    report.cardFloorRestore &= usePair.Text2.text==(languageStep==1?upper.ToLowerInvariant():upper);
                                    CompactMeasure(report,usePair.Text2,languageStep==1?"restored-ko":"after","floor.assignment.list."+languageStep,"Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurant FoodType Slot.prefab:_useImage.Text2",current.ToString(),"",size,camera,null,10);
                                    report.cardFloorObservations++;
                                }
                            }

                        }
                        finally { camera.targetTexture = null; target.Release(); UnityEngine.Object.DestroyImmediate(target); }
                    }
                    // Each current floor binding refreshes and restores without changing non-English labels.
                    var status = new GameObject("Floor status language fixture", typeof(RectTransform), typeof(TextMeshProUGUI));
                    status.transform.SetParent(host.transform, false);
                    var statusText = status.GetComponent<TextMeshProUGUI>(); statusText.font = originalTabFont;
                    foreach (var current in new[] { ERestaurantFloorType.Floor1, ERestaurantFloorType.Floor2, ERestaurantFloorType.Floor3 })
                    {
                        Utility.BindFloorDisplay(statusText, current);
                        string expected = current == ERestaurantFloorType.Floor1 ? "1F" : current == ERestaurantFloorType.Floor2 ? "VIP" : "3F";
                        report.localeRestore &= statusText.text == expected;
                        PandaLocale.SetLanguage("ko",false); report.localeRestore &= statusText.text == expected.ToLowerInvariant();
                        PandaLocale.SetLanguage("en",false); report.localeRestore &= statusText.text == expected;
                    }
                    UnityEngine.Object.DestroyImmediate(status);
                }
                finally { UnityEngine.Object.DestroyImmediate(fixtureA); UnityEngine.Object.DestroyImmediate(fixtureB); }
            }
            clickSound.Dispose();
            report.clickSoundRegistryPreserved = clickSound.Preserved;
            report.originalOswaldAfter = CompactOswaldSnapshot();
            report.originalOswaldPreserved = JsonUtility.ToJson(report.originalOswaldBefore) == JsonUtility.ToJson(report.originalOswaldAfter);
            report.allPassed = report.originalOswaldPreserved && report.cardFontLocaleRestore && report.cardAdjacentOverlap==0 && report.cardMultiline==0 && report.assignmentFloorRestore && report.cardFloorRestore && report.detailReuse && report.detailLocaleRestore && report.detailTypographyRestore && report.clickSoundRegistryPreserved && report.destinationStates && report.clickDestinations && report.dataRefresh && report.otherCategories && report.inactiveReentry && report.localeRestore && report.cardNameFallback && report.cardReuse && report.typographyRestore && report.overflow == 0 && report.clipped == 0 && report.overlap == 0 && report.tooSmall == 0 && report.missingGlyphs == 0 && report.staleNames == 0;
            report.limitations.Add("Display-only preview input supplies existing model IDs to the same production refresh loop; no UserInfo array is replaced. Normal gameplay event delivery, account unlock persistence and full Play were not executed.");
            report.limitations.Add("Before captures reuse the actual generated controls and original task-start English literals; no Scene/Prefab backup or wider replacement control was made.");
            File.WriteAllText(Path.Combine(outputDirectory,"compact-shop-checks.json"),JsonUtility.ToJson(report,true));
            return report;
        }
        finally
        {
            clickSound?.Dispose();
            foreach (var layout in layouts) layout.Dispose();
            foreach (var row in rows) if (row.model) UnityEngine.Object.DestroyImmediate(row.model);
            if (host) UnityEngine.Object.DestroyImmediate(host);
            if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview);
            var finalFont = CompactOswaldSnapshot();
            File.WriteAllText(Path.Combine(outputDirectory,"shop-oswald-protection.json"), JsonUtility.ToJson(new CompactFontProtection { before=report.originalOswaldBefore, after=finalFont, preserved=JsonUtility.ToJson(report.originalOswaldBefore)==JsonUtility.ToJson(finalFont) },true));
        }
    }
    [Serializable] public sealed class CompactFontSnapshot
    {
        public string path, fileHash, characterHash;
        public bool dirty;
        public int glyphs, characters, atlasPages;
    }
    [Serializable] public sealed class CompactFontProtection
    {
        public CompactFontSnapshot before, after;
        public bool preserved;
    }
    static CompactFontSnapshot CompactOswaldSnapshot()
    {
        const string path = "Assets/TextMesh Pro/Examples & Extras/Resources/Fonts & Materials/Oswald Bold SDF.asset";
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (!font) throw new InvalidOperationException("The existing Oswald font asset is missing.");
        using (var sha = System.Security.Cryptography.SHA256.Create())
        {
            return new CompactFontSnapshot { path=path, dirty=EditorUtility.IsDirty(font), glyphs=font.glyphTable.Count,
                characters=font.characterTable.Count, atlasPages=font.atlasTextures.Length,
                fileHash=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(),
                characterHash=BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(string.Join(",",font.characterTable.Select(c=>c.unicode))))).Replace("-", "").ToLowerInvariant() };
        }
    }
    static void CompactClonePrefabTypography(GameObject root, EN02SerializedLayout layout)
    {
        if (root.activeInHierarchy) throw new InvalidOperationException("Clone Prefab typography before any OnEnable.");
        foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
        {
            text.font=layout.CloneFont(text.font); text.fontSharedMaterial=text.font.material;
        }
        foreach (var label in root.GetComponentsInChildren<PandaLocalizedLabel>(true))
        {
            var fields=new SerializedObject(label); var english=fields.FindProperty("englishFontOverride");
            if (english.objectReferenceValue is TMP_FontAsset original)
            {
                english.objectReferenceValue=layout.CloneFont(original); fields.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }

    static List<Graphic> CompactCardAdjacentGraphics(UIRestaurantAdminFoodTypeSlot card)
    {
        var result=new List<Graphic>(); var fields=new SerializedObject(card);
        result.Add((Graphic)fields.FindProperty("_image").objectReferenceValue);
        foreach(string field in new[] {"_alarmImage","_priceImage"})
        {
            var value=fields.FindProperty(field).objectReferenceValue;
            var go=value is GameObject gameObject?gameObject:((Component)value).gameObject;
            result.AddRange(go.GetComponentsInChildren<Graphic>(true));
        }
        return result.Distinct().ToList();
    }
    static bool CompactAdjacentIntersects(TMP_Text name, List<Graphic> adjacent)
    {
        var ink=EN02SerializedLayout.VisibleGlyphBounds(name);
        foreach(var graphic in adjacent)
        {
            if(!graphic || !graphic.isActiveAndEnabled || graphic.color.a<=0)continue;
            var rect=graphic.rectTransform; var corners=new Vector3[4]; rect.GetWorldCorners(corners);
            var local=corners.Select(c=>name.transform.InverseTransformPoint(c)).ToArray();
            float left=local.Min(c=>c.x),right=local.Max(c=>c.x),bottom=local.Min(c=>c.y),top=local.Max(c=>c.y);
            if(ink.max.x>left+.05f && ink.min.x<right-.05f && ink.max.y>bottom+.05f && ink.min.y<top-.05f)return true;
        }
        return false;
    }

    static void CompactCapture(CompactShopReport report, Camera camera, RenderTexture target, string directory, string file)
    {
        Canvas.ForceUpdateCanvases(); camera.Render(); string path = Path.Combine(directory,file); Capture(target,path); report.captures.Add(Path.GetFullPath(path));
    }
    static void CompactMeasure(CompactShopReport report, TMP_Text text, string phase, string context, string source, string id, string key, Vector2Int size, Camera camera, RectTransform visibleControl, float minimum)
    {
        Canvas.ForceUpdateCanvases(); camera.Render(); Canvas.ForceUpdateCanvases(); text.ForceMeshUpdate(true,true);
        Bounds ink = EN02SerializedLayout.VisibleGlyphBounds(text); Rect area = text.rectTransform.rect;
        bool outside = ink.min.x < area.xMin + text.margin.x - 1 || ink.max.x > area.xMax - text.margin.z + 1 || ink.min.y < area.yMin + text.margin.w - 1 || ink.max.y > area.yMax - text.margin.y + 1;
        var corners = new[] { new Vector3(ink.min.x,ink.min.y), new Vector3(ink.min.x,ink.max.y), new Vector3(ink.max.x,ink.min.y), new Vector3(ink.max.x,ink.max.y) };
        bool masked = false;
        foreach (var corner in corners)
        {
            Vector3 world = text.transform.TransformPoint(corner);
            if (visibleControl) { Vector3 local = visibleControl.InverseTransformPoint(world); masked |= !visibleControl.rect.Contains(new Vector2(local.x,local.y)); }
            foreach (var mask in text.GetComponentsInParent<RectMask2D>()) { Vector3 local = mask.transform.InverseTransformPoint(world); masked |= !((RectTransform)mask.transform).rect.Contains(new Vector2(local.x,local.y)); }
            foreach (var mask in text.GetComponentsInParent<Mask>()) { Vector3 local = mask.transform.InverseTransformPoint(world); masked |= !((RectTransform)mask.transform).rect.Contains(new Vector2(local.x,local.y)); }
        }
        bool outsideInterior = visibleControl && !CompactInsidePlate(text, ink, visibleControl.GetComponent<Image>());
        bool overlap = false;
        for (int i=1; i<text.textInfo.lineCount; i++) { var a=EN02SerializedLayout.VisibleLineGlyphBounds(text,i-1); var b=EN02SerializedLayout.VisibleLineGlyphBounds(text,i); if(a.size.y>0&&b.size.y>0&&a.min.y < b.max.y-.1f)overlap=true; }
        bool small = text.fontSize < minimum-.05f;
        bool glyphs = !Regex.IsMatch(PandaLocalizedLabel.VisibleCharacters(text.text),"[가-힣]") && text.font.HasCharacters(PandaLocalizedLabel.VisibleCharacters(text.text),out uint[] _,true,true);
        Vector2 screenA = RectTransformUtility.WorldToScreenPoint(camera,text.transform.TransformPoint(Vector3.zero));
        Vector2 screenB = RectTransformUtility.WorldToScreenPoint(camera,text.transform.TransformPoint(Vector3.up));
        float pixels = Vector2.Distance(screenA,screenB);
        report.measurements.Add(new CompactObservation { phase=phase,context=context,source=source,modelId=id,key=key,text=text.text,fontAsset=text.font.name,sourceFont=AssetDatabase.GetAssetPath(text.font.sourceFontFile),width=size.x,height=size.y,lines=text.textInfo.lineCount,fontSize=text.fontSize,nominalScreenPixels=text.fontSize*pixels,visibleScreenHeight=ink.size.y*pixels,authoredArea=area.size,visibleInk=ink.size,outsideArea=outside,outsideVisibleInterior=outsideInterior,masked=masked,overlap=overlap,tooSmall=small,glyphs=glyphs });
        if(phase=="restored-ko") { report.restoredKoreanObservations++; if(outside||outsideInterior)report.restoredKoreanOverflow++; }
        if(phase!="after")return;
        report.observations++; if(outside||outsideInterior)report.overflow++; if(masked||text.overflowMode==TextOverflowModes.Truncate||text.overflowMode==TextOverflowModes.Ellipsis)report.clipped++; if(overlap)report.overlap++; if(small)report.tooSmall++; if(!glyphs)report.missingGlyphs++;
    }

    static void CompactSelectKitchen(EN02SerializedLayout layout)
    {
        // Execute the same content visibility operation as normal SetTabActive, without gameplay SetAttention/Init.
        var setContent = typeof(UIRestaurantAdmin).GetMethod("SetTabContentActive", BindingFlags.Static | BindingFlags.NonPublic);
        var tabs = layout.Root.GetComponentsInChildren<UIRestaurantAdminTab>(true);
        foreach (var tab in tabs)
        {
            bool selected = tab is UIKitchenTab;
            setContent.Invoke(null,new object[] { tab, selected });
            tab.gameObject.SetActive(true);
        }
        foreach (var tab in tabs) if (tab is UIKitchenTab) tab.transform.SetAsLastSibling();
    }

    static bool CompactInsidePlate(TMP_Text text, Bounds ink, Image image)
    {
        if (!image || !image.sprite) return false;
        var sprite = image.sprite;
        Rect drawing = image.GetPixelAdjustedRect();
        if (image.preserveAspect)
        {
            float spriteRatio = sprite.rect.width / sprite.rect.height;
            float rectRatio = drawing.width / drawing.height;
            if (spriteRatio > rectRatio) { float height = drawing.width / spriteRatio; drawing.y += (drawing.height - height) * image.rectTransform.pivot.y; drawing.height = height; }
            else { float width = drawing.height * spriteRatio; drawing.x += (drawing.width - width) * image.rectTransform.pivot.x; drawing.width = width; }
        }
        var texture = sprite.texture;
        var target = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
        var previous = RenderTexture.active;
        var pixels = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
        try
        {
            Graphics.Blit(texture,target); RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0); pixels.Apply();
            Rect source = sprite.textureRect;
            // Test the whole ink box against the actual pale writing plate, excluding gems and gold/brown borders.
            for (int x=0; x<=12; x++) for (int y=0; y<=4; y++)
            {
                Vector3 world = text.transform.TransformPoint(new Vector3(Mathf.Lerp(ink.min.x,ink.max.x,x/12f),Mathf.Lerp(ink.min.y,ink.max.y,y/4f),0));
                Vector3 local = image.transform.InverseTransformPoint(world);
                float u = (local.x-drawing.xMin)/drawing.width, v = (local.y-drawing.yMin)/drawing.height;
                if(u<0||u>1||v<0||v>1)return false;
                var color = pixels.GetPixel(Mathf.Clamp(Mathf.FloorToInt(source.x+u*source.width),0,pixels.width-1),Mathf.Clamp(Mathf.FloorToInt(source.y+v*source.height),0,pixels.height-1));
                if(color.a<.95f||color.r<.85f||color.g<.85f||color.b<.8f)return false;
            }
            return true;
        }
        finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target); UnityEngine.Object.DestroyImmediate(pixels); }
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
                CompactClonePrefabTypography(cardGo, furniture);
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
