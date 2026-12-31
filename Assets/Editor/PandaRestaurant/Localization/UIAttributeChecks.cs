#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Bounded attribute checks sharing the existing shop readers, authored-layout loader and font isolation.
public static partial class EN02ShopChecks
{
    [Serializable] public sealed class AttributeReport
    {
        public string method = "Actual saved card/equipment/status Prefab clones and Stage1 detail subtrees; production Init, SetFoodType, disclosure and status-map methods. No gameplay Scene load, Play, full shop Init, account access, SDK or transaction.";
        public string phase = "attribute-01", pixelRule = "Source PNG alpha >=26 and >=128 projected through actual sprite drawing rectangle, parent transforms and preview camera. The validated badge material expands source alpha bounds by 16 texture texels per axis, clamped to its Sprite mesh. Source-only bounds are also recorded. Product alpha intersections are diagnostic: the user permits badge overlap, while the original product Rect and product-name glyph separation remain required. Detail containment and name centring use the authored Select Slot Background frame (the product Image parent).";
        public bool allPassed, eventSystemPreserved, memoryPreferencesPreserved;
        public int modelRows, validModelRows, absentModelRows, authoredOwners, approvedSprites, modelMappingChecks, statusMappingChecks, geometryChecks, languageChecks, reuseChecks, publicStateChecks, raycastChecks, clickCallbacks, scrollChecks, legacyNameChecks;
        public List<AttributeObservation> observations = new List<AttributeObservation>();
        public List<string> failures = new List<string>();
        public List<string> captures = new List<string>();
        public List<string> limitations = new List<string>();
        [NonSerialized, Newtonsoft.Json.JsonIgnore] public bool resizeScope, requireResize;
        [NonSerialized, Newtonsoft.Json.JsonIgnore] public object pixels;
    }
    [Serializable] public sealed class AttributeObservation
    {
        public string context, source, model, language, type, sprite, caption;
        public int width, height;
        public float iconWidth, iconHeight, screenIconWidth, screenIconHeight, captionFont;
        public float coloredWidth26, coloredHeight26, coloredWidth128, coloredHeight128, normalizedColoredWidth128, normalizedColoredHeight128, referenceWidth61, referenceHeight61, renderedScaleX, renderedScaleY, captionCentreOffset;
        public float sourceColoredWidth26, sourceColoredHeight26, sourceColoredWidth128, sourceColoredHeight128;
        public float alarmWidth128, alarmHeight128, normalizedAlarmWidth128, normalizedAlarmHeight128;
        public float strokeInnerTexels;
        public int productAlphaIntersection26, productAlphaIntersection128, activeApprovedIcons;
        public bool visible, correctSprite, textState, square, masked, overlap, captionOverArt, captionOutsideArea;
        public bool resizeTarget, sizeTarget, silhouetteAvailable, iconInsidePortrait, iconInsideCard, nameCentredAbovePortrait, productNameAvailable, productNameOverlap, productOriginalRect, outlineConfigured, alarmSizeMatch;
        public List<string> overlapWith = new List<string>();
    }
    sealed class AttributeContext
    {
        public string kind, source;
        public EN02SerializedLayout layout;
        public UIFoodType detail;
        public RectTransform content;
        public readonly List<UIRestaurantAdminFoodTypeSlot> cards = new List<UIRestaurantAdminFoodTypeSlot>();
        public readonly Dictionary<UIRestaurantAdminFoodTypeSlot, Row> bound = new Dictionary<UIRestaurantAdminFoodTypeSlot, Row>();
        public Row selected;
        public int callbacks;
    }
    sealed class AttributePixels
    {
        sealed class Raster { public int width, height; public byte[] alpha; }
        readonly Dictionary<string, Raster> sources = new Dictionary<string, Raster>(StringComparer.Ordinal);
        readonly Dictionary<string, Rect> bounds = new Dictionary<string, Rect>();
        readonly Dictionary<Material, float> outlineDistances = new Dictionary<Material, float>();
        float OutlineTexels(Image image)
        {
            var material=image?image.material:null;
            if(!material)return 0;
            if(!outlineDistances.TryGetValue(material,out float distance))
            { distance=AttributeOutlineConfigured(image)?material.GetFloat("_OutlineTexels"):0;outlineDistances[material]=distance; }
            return image.sprite&&image.sprite.texture.width==1774&&image.sprite.texture.height==887?distance:0;
        }
        Raster Source(Sprite sprite)
        {
            string path = AssetDatabase.GetAssetPath(sprite);
            if (sources.TryGetValue(path, out var existing)) return existing;
            if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Alpha inspection requires the actual source PNG: " + path);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                if (!texture.LoadImage(File.ReadAllBytes(path), false)) throw new InvalidOperationException("Could not read source PNG " + path);
                var pixels = texture.GetPixels32();
                var result = new Raster { width = texture.width, height = texture.height, alpha = new byte[pixels.Length] };
                for (int i = 0; i < pixels.Length; i++) result.alpha[i] = pixels[i].a;
                sources[path] = result; return result;
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }
        Rect SourceRect(Sprite sprite, Raster raster)
        {
            float x = (float)raster.width / sprite.texture.width, y = (float)raster.height / sprite.texture.height;
            return new Rect(sprite.rect.x * x, sprite.rect.y * y, sprite.rect.width * x, sprite.rect.height * y);
        }
        public Rect NormalizedBounds(Sprite sprite, byte threshold)
        {
            string key = sprite.GetInstanceID() + ":" + threshold;
            if (bounds.TryGetValue(key, out var found)) return found;
            var raster = Source(sprite); var rect = SourceRect(sprite, raster);
            int left = raster.width, right = -1, bottom = raster.height, top = -1;
            for (int y = Mathf.FloorToInt(rect.yMin); y < Mathf.CeilToInt(rect.yMax); y++)
                for (int x = Mathf.FloorToInt(rect.xMin); x < Mathf.CeilToInt(rect.xMax); x++)
                    if (x >= 0 && y >= 0 && x < raster.width && y < raster.height && raster.alpha[y * raster.width + x] >= threshold)
                    { left = Math.Min(left, x); right = Math.Max(right, x); bottom = Math.Min(bottom, y); top = Math.Max(top, y); }
            Rect result = right < left ? Rect.zero : Rect.MinMaxRect((left-rect.x)/rect.width, (bottom-rect.y)/rect.height, (right+1-rect.x)/rect.width, (top+1-rect.y)/rect.height);
            bounds[key] = result; return result;
        }
        public Rect ScreenBounds(Image image, Camera camera, byte threshold, bool includeOutline=true)
        {
            if (!image || !image.sprite) return Rect.zero;
            var normalized = NormalizedBounds(image.sprite, threshold);
            float distance=includeOutline?OutlineTexels(image):0;
            if(distance>0&&normalized.width>0&&normalized.height>0)
            {
                float x=distance/image.sprite.rect.width,y=distance/image.sprite.rect.height;
                normalized=Rect.MinMaxRect(Mathf.Max(0,normalized.xMin-x),Mathf.Max(0,normalized.yMin-y),Mathf.Min(1,normalized.xMax+x),Mathf.Min(1,normalized.yMax+y));
            }
            var drawing = AttributeLocalDrawingRect(image);
            var local = new Rect(drawing.x + normalized.x*drawing.width, drawing.y + normalized.y*drawing.height, normalized.width*drawing.width, normalized.height*drawing.height);
            return AttributeScreenRect(image.rectTransform, local, camera);
        }
        float Alpha(Image image, Camera camera, Vector2 screen)
        {
            if (!image || !image.sprite || !RectTransformUtility.ScreenPointToLocalPointInRectangle(image.rectTransform, screen, camera, out var local)) return 0;
            var drawing = AttributeLocalDrawingRect(image);
            float u = (local.x-drawing.x)/drawing.width, v = (local.y-drawing.y)/drawing.height;
            if (u < 0 || u > 1 || v < 0 || v > 1) return 0;
            var raster = Source(image.sprite); var source = SourceRect(image.sprite, raster);
            float sx = source.x + u*source.width-.5f, sy = source.y+v*source.height-.5f;
            float Pixel(int x, int y) => x >= 0 && y >= 0 && x < raster.width && y < raster.height ? raster.alpha[y*raster.width+x] : 0;
            float Sample(float x,float y)
            {
                x=Mathf.Clamp(x,source.xMin,source.xMax-1);y=Mathf.Clamp(y,source.yMin,source.yMax-1);
                int x0=Mathf.FloorToInt(x),y0=Mathf.FloorToInt(y);float tx=x-x0,ty=y-y0;
                return Mathf.Lerp(Mathf.Lerp(Pixel(x0,y0),Pixel(x0+1,y0),tx),Mathf.Lerp(Pixel(x0,y0+1),Pixel(x0+1,y0+1),tx),ty);
            }
            float alpha=Sample(sx,sy),distance=OutlineTexels(image);
            if(distance>0)
            {
                float dx=distance*raster.width/image.sprite.texture.width,dy=distance*raster.height/image.sprite.texture.height,outer=0;
                for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)if(x!=0||y!=0)outer=Mathf.Max(outer,Sample(sx+x*dx,sy+y*dy));
                alpha=Mathf.Max(alpha,outer);
            }
            return alpha*image.color.a;
        }
        public int Intersection(Image badge, Image product, Camera camera, byte threshold)
        {
            if (!badge || !badge.sprite || !product || !product.sprite || !badge.isActiveAndEnabled || !product.isActiveAndEnabled) return 0;
            var a = ScreenBounds(badge,camera,threshold); var b = ScreenBounds(product,camera,threshold);
            float left = Mathf.Max(a.xMin,b.xMin), right = Mathf.Min(a.xMax,b.xMax), bottom = Mathf.Max(a.yMin,b.yMin), top = Mathf.Min(a.yMax,b.yMax);
            if (left >= right || bottom >= top) return 0;
            int intersection = 0;
            for(int y=Mathf.FloorToInt(bottom);y<Mathf.CeilToInt(top);y++) for(int x=Mathf.FloorToInt(left);x<Mathf.CeilToInt(right);x++)
            {
                var sample = new Vector2(x+.5f,y+.5f);
                if(Alpha(badge,camera,sample)>=threshold && Alpha(product,camera,sample)>=threshold)intersection++;
            }
            return intersection;
        }
    }
    const string AttributeScene = "Assets/Scenes/Stage1.unity";
    const string AttributeCard = "Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurant FoodType Slot.prefab";
    const string AttributeEquip = "Assets/Prefabs/UI/UIManagement/Set Count Group.prefab";
    const string AttributeStatus = "Assets/Prefabs/UI/UIPictorialBook/UIStatusSlot.prefab";
    const string AttributePng = "Assets/Sprites/UI/FoodType/Icons/Panda_AttributeIcons_Approved_20261230.png";
    const string AttributeOutlineMaterial = "Assets/Materials/PandaAttributeBadgeOutline.mat";
    const string AttributeListOutlineMaterial = "Assets/Materials/PandaAttributeListBadgeOutline.mat";
    static bool AttributeOutlineConfigured(Image image)
    {
        var material=image?image.material:null;
        bool list=image&&image.GetComponentInParent<UIRestaurantAdminFoodTypeSlot>();
        if(!material||AssetDatabase.GetAssetPath(material)!=(list?AttributeListOutlineMaterial:AttributeOutlineMaterial)||material.name!=(list?"PandaAttributeListBadgeOutline":"PandaAttributeBadgeOutline")||!material.shader||material.shader.name!="Panda/UI/Attribute Badge Outline"
            ||!material.HasProperty("_OutlineTexels")||!material.HasProperty("_InnerOutlineTexels")||!material.HasProperty("_OutlineColor")||!material.HasProperty("_Color")
            ||image.sprite&&(image.sprite.texture.width!=1774||image.sprite.texture.height!=887))return false;
        var brown=material.GetColor("_OutlineColor");var tint=material.GetColor("_Color");
        return Mathf.Abs(material.GetFloat("_OutlineTexels")-16)<.0001f&&Mathf.Abs(material.GetFloat("_InnerOutlineTexels")-(list?28:0))<.0001f&&Mathf.Abs(brown.r-79f/255)<.0001f&&Mathf.Abs(brown.g-45f/255)<.0001f&&Mathf.Abs(brown.b-11f/255)<.0001f&&Mathf.Abs(brown.a-1)<.0001f
            &&Mathf.Abs(tint.r-1)<.0001f&&Mathf.Abs(tint.g-1)<.0001f&&Mathf.Abs(tint.b-1)<.0001f&&Mathf.Abs(tint.a-1)<.0001f&&!image.GetComponents<BaseMeshEffect>().Any(effect=>effect.isActiveAndEnabled);
    }
    static bool AttributeProductOriginalRect(UIFoodType owner,Image product,bool detail)
    {
        if(!product||!product.preserveAspect)return false;
        var rect=product.rectTransform;
        bool recipe=detail&&owner.GetComponentInParent<UIRecipePreview>();
        var position=detail?new Vector2(0,recipe?20.891f:16.332176f):new Vector2(0,17.999998f);
        var delta=detail?new Vector2(-60,recipe?-101.78f:-92.66435f):new Vector2(-40,-76);
        return Vector2.Distance(rect.anchorMin,Vector2.zero)<.0001f&&Vector2.Distance(rect.anchorMax,Vector2.one)<.0001f&&Vector2.Distance(rect.pivot,new Vector2(.5f,.5f))<.0001f
            &&Vector2.Distance(rect.anchoredPosition,position)<.0001f&&Vector2.Distance(rect.sizeDelta,delta)<.0001f&&Vector3.Distance(rect.localScale,Vector3.one)<.0001f&&Quaternion.Angle(rect.localRotation,Quaternion.identity)<.001f;
    }
    static readonly FoodType[] AttributeTypes = { FoodType.Cozy, FoodType.Vintage, FoodType.Natural, FoodType.Tropical, FoodType.Modern, FoodType.Luxury, FoodType.Traditional };
    static readonly string[] AttributeLanguages = { "ko", "en", "ja", "zh-Hans", "zh-Hant" };

    public static AttributeReport RunAttributeChecks(string outputDirectory)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("EditMode only.");
        Directory.CreateDirectory(outputDirectory);
        var report = new AttributeReport();
        string normalizedOutput = Path.GetFullPath(outputDirectory).Replace('\\', '/').TrimEnd('/');
        report.resizeScope = normalizedOutput.Contains("/UI_ATTR_02/");
        report.requireResize = report.resizeScope && normalizedOutput.EndsWith("/after", StringComparison.OrdinalIgnoreCase);
        if (report.resizeScope) { report.phase = report.requireResize ? "after" : "before"; report.pixels = new AttributePixels(); }
        var rows = ReadRows(); report.modelRows = rows.Count;
        report.validModelRows = rows.Count(r => AttributeTypes.Contains(r.food));
        report.absentModelRows = rows.Count - report.validModelRows;
        var sprites = AssetDatabase.LoadAllAssetsAtPath(AttributePng).OfType<Sprite>().ToDictionary(s => s.name, s => s);
        report.approvedSprites = sprites.Count;
        foreach (var type in AttributeTypes) AttributeRequire(report, sprites.ContainsKey("Attribute_" + type), "Missing approved Sprite " + type);
        if (sprites.Count != 7) throw new InvalidOperationException("Exactly seven approved Sprite subassets required.");
        var preview = EditorSceneManager.NewPreviewScene();
        var layouts = new List<EN02SerializedLayout>();
        var contexts = new List<AttributeContext>();
        var fonts = new Dictionary<string, TMP_FontAsset>();
        var originalEvents = EventSystem.current;
        var eventSystems = (List<EventSystem>)typeof(EventSystem).GetField("m_EventSystems", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        var originalEventSystems = eventSystems.ToArray();
        EventSystem ownedEvents = null;
        GameObject host = null, eventGo = null;
        var preferences = new PandaLocale.MemoryPreferenceStore();
        try
        {
            host = new GameObject("Attribute isolated presentation", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            host.SetActive(false); SceneManager.MoveGameObjectToScene(host, preview);
            var cameraGo = new GameObject("Attribute capture camera", typeof(Camera)); SceneManager.MoveGameObjectToScene(cameraGo, preview);
            var camera = cameraGo.GetComponent<Camera>(); camera.enabled = false; camera.scene = preview;
            camera.orthographic = true; camera.transform.position = new Vector3(0, 0, -100);
            camera.nearClipPlane = .1f; camera.farClipPlane = 2000;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.18f, .16f, .13f);
            var canvas = host.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            var scaler = host.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .2f;
            eventGo = new GameObject("Attribute isolated input", typeof(EventSystem)); SceneManager.MoveGameObjectToScene(eventGo, preview);
            var events = eventGo.GetComponent<EventSystem>(); ownedEvents = events;
            // Normal MonoBehaviours do not receive reliable EditMode registration callbacks.
            if (!eventSystems.Contains(events)) typeof(EventSystem).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(events, null);
            EventSystem.current = events;
            using (PandaLocale.BeginPreview("en", preferences, fontResolver: language => fonts.TryGetValue(language, out var font) ? font : null))
            {
                string[] kinds = { "furniture", "kitchen", "recipe" };
                long[] controllers = { 576267120, 200035608, 276378050 };
                long[] foodIds = { 1496061934, 335839690, 881167711 };
                long[] contentIds = { 1703428999, 514066394, 786272252 };
                for (int i = 0; i < kinds.Length; i++)
                {
                    var layout = EN02SerializedLayout.Build(AttributeScene, controllers[i], host.transform, typeof(ScrollRect), typeof(UIFurnitureTab), typeof(UIKitchenTab), typeof(UIRecipeTab), typeof(UIStaffTab));
                    layouts.Add(layout); layout.Root.SetActive(false);
                    var context = new AttributeContext { kind = kinds[i], source = AttributeScene + ":" + foodIds[i], layout = layout, detail = layout.Get<UIFoodType>(foodIds[i]), content = layout.Get<RectTransform>(contentIds[i]) };
                    AttributeRequire(report, context.detail && context.content, "Missing actual " + context.kind + " detail/content");
                    if (!context.detail || !context.content) throw new InvalidOperationException("Authored shop connection missing.");
                    for (int slot = 0; slot < 24; slot++)
                    {
                        var clone = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AttributeCard), context.content, false);
                        CompactClonePrefabTypography(clone, layout);
                        var card = clone.GetComponent<UIRestaurantAdminFoodTypeSlot>(); context.cards.Add(card);
                        card.Init(() => { context.callbacks++; if (context.bound.TryGetValue(card, out var bound)) { context.selected = bound; BindActualDetail(context.layout, bound); AttributeDetailPortrait(context.layout, bound); } });
                        clone.SetActive(false);
                    }
                    contexts.Add(context);
                }
                var fontOwner = layouts[0];
                fonts["ko"] = fontOwner.CloneFont(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Fonts/Dovemayo_gothic SDF.asset"));
                foreach (var pair in new[] { new[] { "ja", "JP" }, new[] { "zh-Hans", "SC" }, new[] { "zh-Hant", "TC" } })
                    fonts[pair[0]] = fontOwner.CloneFont(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Resources/Localization/Fonts/NotoSans" + pair[1] + "-Regular SDF.asset"));
                var management = EN02SerializedLayout.Build(AttributeScene, 1744223766, host.transform, typeof(ScrollRect)); layouts.Add(management); management.Root.SetActive(false);
                var equipParent = management.Get<RectTransform>(1974548731);
                var equipment = new List<UIManagementEquipSlot>();
                for (int i = 0; i < 7; i++)
                {
                    var clone = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AttributeEquip), equipParent, false);
                    CompactClonePrefabTypography(clone, management);
                    var slot = clone.GetComponent<UIManagementEquipSlot>();
                    if (!slot) throw new InvalidOperationException("Actual equipment Prefab has no UIManagementEquipSlot.");
                    equipment.Add(slot); clone.SetActive(false);
                }
                var statusList = EN02SerializedLayout.Build(AttributeScene, 285058719, host.transform, typeof(ScrollRect)); layouts.Add(statusList); statusList.Root.SetActive(false);
                var statusParent = statusList.Get<RectTransform>(440054428);
                var statusSlots = new List<UIStatusSlot>();
                int statusCallbacks = 0;
                for (int i = 0; i < 7; i++)
                {
                    var clone = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AttributeStatus), statusParent, false);
                    CompactClonePrefabTypography(clone, statusList);
                    var slot = clone.GetComponent<UIStatusSlot>(); slot.Init(_ => statusCallbacks++); statusSlots.Add(slot); clone.SetActive(false);
                }
                var statusDetail = EN02SerializedLayout.Build(AttributeScene, 664625262, host.transform, typeof(UIStatusPreview)); layouts.Add(statusDetail); statusDetail.Root.SetActive(false);
                var statusController = statusDetail.Get<UIStatusPreview>(664625262);
                // Its game OnEnable/OnDisable accesses UIItemPreview; only the pure actual mapping method is used here.
                statusController.enabled = false;
                var statusFood = statusDetail.Get<UIFoodType>(2071321858);
                var owners = new[] { AttributeFood(contexts[0].cards[0]), AttributeFood(equipment[0]), AttributeFood(statusSlots[0]), contexts[0].detail, contexts[1].detail, contexts[2].detail, statusFood };
                report.authoredOwners = owners.Length;
                for (int i = 0; i < owners.Length; i++) AttributeVerifyReferences(report, owners[i], sprites, i < 3);
                host.SetActive(true);
                foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(1024, 768) })
                {
                    var target = new RenderTexture(size.x, size.y, 24); target.Create(); camera.targetTexture = target;
                    try
                    {
                        camera.orthographicSize = size.y / 2f;
                        typeof(CanvasScaler).GetMethod("Handle", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(scaler, null);
                        foreach (var layout in layouts) layout.RefreshViewport();
                        foreach (var context in contexts)
                        {
                            AttributeShow(layouts, context.layout); AttributeSelectTab(context.layout, context.kind);
                            var eligible = rows.Where(r => r.kind == context.kind).ToArray();
                            var card = context.cards[0]; card.gameObject.SetActive(true);
                            foreach (var row in eligible)
                            {
                                context.selected = row; context.bound[card] = row; AttributeBindCard(card, row);
                                var name = (TMP_Text)new SerializedObject(card).FindProperty("_nameText").objectReferenceValue;
                                name.ForceMeshUpdate(true, true);
                                string shown = name.text; var nameFont = name.font; var wrapping = name.textWrappingMode; float minimum = name.fontSizeMin, maximum = name.fontSizeMax;
                                var food = AttributeFood(card); card.SetFoodType(row.food);
                                AttributeObserve(report, food, row.food, true, context.kind + "-card", AttributeCard, row.id, size, camera, sprites, card.gameObject);
                                report.modelMappingChecks++;
                                string keyField = PandaLocale.HasTranslation("en", PandaEnglish.DataKey(row.kind, row.id, "cardName")) ? "cardName" : row.kind == "recipe" && row.id == "FOOD32" ? "shortName" : "name";
                                AttributeRequire(report, shown == PandaEnglish.DataText(row.kind, row.id, keyField, row.name) && name.text == shown && name.font == nameFont && name.textWrappingMode == wrapping && name.fontSizeMin == minimum && name.fontSizeMax == maximum, "Legacy card name/font/wrapping changed " + row.kind + ":" + row.id);
                                report.legacyNameChecks++;
                                BindActualDetail(context.layout, row); AttributeDetailPortrait(context.layout, row); AttributeAncestors(context.detail.transform, context.layout.Root.transform);
                                AttributeObserve(report, context.detail, row.food, false, context.kind + "-detail", context.source, row.id, size, camera, sprites, context.detail.transform.parent.gameObject);
                                report.modelMappingChecks++;
                            }
                            AttributeCardStates(report, card, eligible[0], size, camera, sprites);
                            foreach (var other in context.cards) other.gameObject.SetActive(false);
                            int sampleIndex = 0;
                            foreach (var type in AttributeTypes)
                            {
                                var row = eligible.FirstOrDefault(r => r.food == type);
                                if (row == null) { AttributeRequire(report, false, "No source " + context.kind + " data for " + type); continue; }
                                int state = sampleIndex;
                                var sample = context.cards[sampleIndex++]; sample.gameObject.SetActive(true); context.bound[sample] = row; AttributeBindCard(sample, row);
                                if (state > 0 && state < 6) AttributePublicState(sample, row, state - 1);
                            }
                            LayoutRebuilder.ForceRebuildLayoutImmediate(context.content); context.layout.RefreshViewport();
                            context.selected = eligible.First(r => r.food == FoodType.Cozy); BindActualDetail(context.layout, context.selected); AttributeDetailPortrait(context.layout, context.selected);
                            AttributeCapture(report, camera, target, outputDirectory, "attributes-" + context.kind + "-" + size.x + "x" + size.y + ".png");
                            foreach (var sample in context.cards.Take(7))
                                AttributeRaycast(report, sample, events, camera, () => context.callbacks, size, () => context.selected?.id, context.bound[sample].id);
                            if (report.resizeScope && context.kind == "furniture")
                                AttributeTableReference(report, context, eligible, layouts, camera, target, scaler, outputDirectory, size, sprites);
                            AttributeScroll(report, context, eligible, events, camera);
                            report.clickCallbacks += context.callbacks; context.callbacks = 0;
                        }
                        AttributeShow(layouts, management);
                        AttributeAncestors(equipParent, management.Root.transform);
                        var equipRows = rows.Where(r => r.kind != "recipe").ToArray();
                        equipment[0].gameObject.SetActive(true);
                        foreach (var row in equipRows)
                        {
                            equipment[0].SetData(row.kind, row.id, row.name, row.food);
                            AttributeObserve(report, AttributeFood(equipment[0]), row.food, true, "management-equipped", AttributeEquip, row.id, size, camera, sprites, equipment[0].gameObject); report.modelMappingChecks++;
                        }
                        for (int i = 0; i < 7; i++)
                        {
                            var row = equipRows.First(r => r.food == AttributeTypes[i]); equipment[i].gameObject.SetActive(true); equipment[i].SetData(row.kind, row.id, row.name, row.food);
                        }
                        LayoutRebuilder.ForceRebuildLayoutImmediate(equipParent);
                        AttributeCapture(report, camera, target, outputDirectory, "attributes-management-" + size.x + "x" + size.y + ".png");
                        AttributeShow(layouts, statusList); AttributeAncestors(statusParent, statusList.Root.transform);
                        var upgrades = (UpgradeType[])Enum.GetValues(typeof(UpgradeType));
                        statusSlots[0].gameObject.SetActive(true);
                        foreach (var upgrade in upgrades)
                        {
                            AttributeInvoke(statusSlots[0], "UpdateFoodType", upgrade);
                            var expected = AttributeUpgradeType(upgrade);
                            AttributeObserve(report, AttributeFood(statusSlots[0]), expected, true, "status-list-map", AttributeStatus, upgrade.ToString(), size, camera, sprites, statusSlots[0].gameObject); report.statusMappingChecks++;
                        }
                        for (int i = 0; i < 7; i++)
                        {
                            var upgrade = upgrades.First(u => AttributeUpgradeType(u) == AttributeTypes[i]);
                            var slot = statusSlots[i]; slot.gameObject.SetActive(true); AttributeInvoke(slot, "UpdateFoodType", upgrade);
                            var fields = new SerializedObject(slot);
                            PandaStatusPresentation.BindCategory((TMP_Text)fields.FindProperty("_nameText").objectReferenceValue, (TMP_Text)fields.FindProperty("_descriptionText").objectReferenceValue, upgrade, 0);
                            ((Image)fields.FindProperty("_iconImage").objectReferenceValue).sprite = AttributeUpgradeSprite(upgrade);
                        }
                        LayoutRebuilder.ForceRebuildLayoutImmediate(statusParent);
                        AttributeCapture(report, camera, target, outputDirectory, "attributes-status-list-" + size.x + "x" + size.y + ".png");
                        if (size.x == 1024)
                        {
                            var scroll = statusParent.GetComponentInParent<ScrollRect>();
                            AttributeRequire(report, scroll && scroll.content == statusParent, "Status list actual ScrollRect connection missing.");
                            if (scroll)
                            {
                                var before = statusParent.anchoredPosition; scroll.verticalNormalizedPosition = 0; Canvas.ForceUpdateCanvases();
                                AttributeCapture(report, camera, target, outputDirectory, "attributes-status-list-bottom-1024x768.png");
                                statusParent.anchoredPosition = before; scroll.StopMovement();
                            }
                        }
                        AttributeShow(layouts, statusDetail); AttributeAncestors(statusFood.transform, statusDetail.Root.transform);
                        foreach (var upgrade in upgrades)
                        {
                            AttributeInvoke(statusController, "UpdateFoodType", upgrade);
                            AttributeObserve(report, statusFood, AttributeUpgradeType(upgrade), false, "status-detail-map", AttributeScene + ":2071321858", upgrade.ToString(), size, camera, sprites, statusFood.transform.parent.gameObject); report.statusMappingChecks++;
                        }
                        AttributeInvoke(statusController, "UpdateFoodType", UpgradeType.UPGRADE09);
                        var statusFields = new SerializedObject(statusController);
                        PandaStatusPresentation.BindCategory((TMP_Text)statusFields.FindProperty("_nameText").objectReferenceValue, (TMP_Text)statusFields.FindProperty("_descriptionText").objectReferenceValue, UpgradeType.UPGRADE09, 0);
                        ((Image)statusFields.FindProperty("_iconImage").objectReferenceValue).sprite = AttributeUpgradeSprite(UpgradeType.UPGRADE09);
                        AttributeCapture(report, camera, target, outputDirectory, "attributes-status-detail-" + size.x + "x" + size.y + ".png");
                        // Test each actual authored owner without rebinding after language changes.
                        for (int i = 0; i < owners.Length; i++)
                        {
                            var layout = i == 0 || i == 3 ? contexts[0].layout : i == 1 ? management : i == 2 ? statusList : i == 4 ? contexts[1].layout : i == 5 ? contexts[2].layout : statusDetail;
                            AttributeShow(layouts, layout); AttributeAncestors(owners[i].transform, layout.Root.transform);
                            foreach (var type in AttributeTypes)
                            {
                                owners[i].SetContentRevealed(true); owners[i].SetFoodType(type); EN02SerializedLayout.SetDisplayActive(layout.Root, true);
                                foreach (string language in AttributeLanguages)
                                {
                                    PandaLocale.SetLanguage(language, false);
                                    AttributeObserve(report, owners[i], type, i < 3, "owner-" + i + "-language", i < 3 ? new[] { AttributeCard, AttributeEquip, AttributeStatus }[i] : AttributeScene, type.ToString(), size, camera, sprites, owners[i].transform.parent.gameObject); report.languageChecks++;
                                }
                            }
                            PandaLocale.SetLanguage("en", false);
                            foreach (var type in new[] { FoodType.Cozy, FoodType.Luxury, FoodType.Cozy, FoodType.Cozy, FoodType.None, FoodType.Length, (FoodType)999, FoodType.Vintage })
                            {
                                owners[i].SetFoodType(type);
                                AttributeObserve(report, owners[i], type, i < 3, "owner-" + i + "-reuse", i < 3 ? new[] { AttributeCard, AttributeEquip, AttributeStatus }[i] : AttributeScene, type.ToString(), size, camera, sprites, owners[i].transform.parent.gameObject); report.reuseChecks++;
                            }
                            EN02SerializedLayout.SetDisplayActive(layout.Root, false); PandaLocale.SetLanguage("ja", false); EN02SerializedLayout.SetDisplayActive(layout.Root, true);
                            AttributeObserve(report, owners[i], FoodType.Vintage, i < 3, "owner-" + i + "-reopen", AttributeScene, "reopen", size, camera, sprites, owners[i].transform.parent.gameObject); report.reuseChecks++;
                            PandaLocale.SetLanguage("en", false);
                        }
                    }
                    finally { camera.targetTexture = null; target.Release(); UnityEngine.Object.DestroyImmediate(target); }
                }
                report.memoryPreferencesPreserved = preferences.SaveCount == 0;
                AttributeRequire(report, report.memoryPreferencesPreserved, "Preview preferences unexpectedly saved.");
            }
            report.limitations.Add("Independent EditMode UI verification. Normal game Play, physical touch, login, Android, ad, purchase and save flows were not run.");
            report.limitations.Add("Card Init uses its production Button listener with a display-only detail callback. Full shop navigation invokes account reads and is not executed; authored Graphic raycast geometry is retained on actual Prefab clones.");
            report.limitations.Add("Status uses the actual private UpdateFoodType mapping for every UpgradeType; full SetData/Init invokes GameManager/UserInfo and is not executed. Equipment uses actual Prefab clones and public SetData.");
            report.limitations.Add("Scene hydration intentionally clears decorative raycast targets; it is used only for layout. Input assertions use unchanged actual card Prefab raycast targets/padding, never hydrated card graphics.");
            if(report.resizeScope)report.limitations.Add("The retained UI-ATTR-02 before records its original targets without asserting them. Current after verifies the unchanged 56.1px detail badge and 35.9px list badge matching the actual card alarm's static visible alpha128 maximum side within one normalized pixel, with actual Image Rects 64.2/40.4 UI units and restored original product Rects; badge/product alpha intersections are permitted and recorded only. Product-name glyph separation and other UI isolation remain required. Management and pictorial-book layouts retain their previous regression criteria.");
        }
        finally
        {
            report.pixels = null;
            if (ownedEvents && eventSystems.Contains(ownedEvents)) typeof(EventSystem).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ownedEvents, null);
            if (eventGo) UnityEngine.Object.DestroyImmediate(eventGo);
            if (originalEvents) EventSystem.current = originalEvents;
            report.eventSystemPreserved = EventSystem.current == originalEvents && eventSystems.SequenceEqual(originalEventSystems);
            foreach (var layout in layouts) layout.Dispose();
            foreach (var row in rows) if (row.model) UnityEngine.Object.DestroyImmediate(row.model);
            if (host) UnityEngine.Object.DestroyImmediate(host);
            if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview);
        }
        AttributeRequire(report, report.eventSystemPreserved, "EventSystem.current not restored.");
        report.allPassed = report.failures.Count == 0 && report.authoredOwners == 7 && report.approvedSprites == 7;
        File.WriteAllText(Path.Combine(outputDirectory, "attribute-checks.json"), JsonUtility.ToJson(report, true));
        return report;
    }

    static UIFoodType AttributeFood(Component owner) => owner.GetComponentInChildren<UIFoodType>(true);
    static UIImageAndText AttributePair(UIFoodType food) => (UIImageAndText)new SerializedObject(food).FindProperty("_foodTypeImage").objectReferenceValue;
    static void AttributeRequire(AttributeReport report, bool pass, string message)
    {
        if (!pass && !report.failures.Contains(message)) report.failures.Add(message);
    }
    static void AttributeVerifyReferences(AttributeReport report, UIFoodType owner, Dictionary<string, Sprite> sprites, bool iconOnly)
    {
        var fields = new SerializedObject(owner);
        foreach (var type in AttributeTypes)
        {
            string field = "_" + char.ToLowerInvariant(type.ToString()[0]) + type.ToString().Substring(1) + "Sprite";
            AttributeRequire(report, fields.FindProperty(field).objectReferenceValue == sprites["Attribute_" + type], "Wrong approved reference " + owner.name + ":" + field);
        }
        AttributeRequire(report, fields.FindProperty("_displayMode").enumValueIndex == (iconOnly ? 1 : 0), "Wrong authored display mode " + owner.name);
    }
    static void AttributeBindCard(UIRestaurantAdminFoodTypeSlot card, Row row)
    {
        card.BindName(row.kind, row.id, row.name);
        card.SetOperate(FindThumbnail(row), row.name, "배치하기");
        card.SetFoodType(row.food);
    }
    static void AttributeDetailPortrait(EN02SerializedLayout layout, Row row)
    {
        if (row.kind == "furniture")
            ((UIImageAndText)new SerializedObject(layout.Get<UIFurniturePreview>(576267120)).FindProperty("_selectGroup").objectReferenceValue).SetSprite(FindThumbnail(row));
        else if (row.kind == "kitchen")
            ((UIImageAndText)new SerializedObject(layout.Get<UIKitchenPreview>(200035608)).FindProperty("_selectGroup").objectReferenceValue).SetSprite(FindThumbnail(row));
        else
            ((UIRecipeSelectSlot)new SerializedObject(layout.Get<UIRecipePreview>(276378050)).FindProperty("_selectGroup").objectReferenceValue).SetSprite(FindThumbnail(row));
    }
    static Sprite AttributeUpgradeSprite(UpgradeType upgrade)
        => AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Resources/ItemData/GachaItemData/Sprites/UpgradeSprites/" + upgrade + ".png");
    static Image AttributeDetailArt(UIFoodType food)
    {
        var furniture = food.GetComponentInParent<UIFurniturePreview>();
        if (furniture) return ((UIImageAndText)new SerializedObject(furniture).FindProperty("_selectGroup").objectReferenceValue).Image;
        var kitchen = food.GetComponentInParent<UIKitchenPreview>();
        if (kitchen) return ((UIImageAndText)new SerializedObject(kitchen).FindProperty("_selectGroup").objectReferenceValue).Image;
        var recipe = food.GetComponentInParent<UIRecipePreview>();
        if (recipe)
        {
            var select = new SerializedObject(recipe).FindProperty("_selectGroup").objectReferenceValue;
            return (Image)new SerializedObject(select).FindProperty("_image").objectReferenceValue;
        }
        var status = food.GetComponentInParent<UIStatusPreview>();
        return status ? (Image)new SerializedObject(status).FindProperty("_iconImage").objectReferenceValue : null;
    }
    static TMP_Text AttributeProductName(UIFoodType food)
    {
        var card=food.GetComponentInParent<UIRestaurantAdminFoodTypeSlot>();
        if(card)return (TMP_Text)new SerializedObject(card).FindProperty("_nameText").objectReferenceValue;
        var furniture=food.GetComponentInParent<UIFurniturePreview>();
        if(furniture)return ((UIImageAndText)new SerializedObject(furniture).FindProperty("_selectGroup").objectReferenceValue).Text;
        var kitchen=food.GetComponentInParent<UIKitchenPreview>();
        if(kitchen)return ((UIImageAndText)new SerializedObject(kitchen).FindProperty("_selectGroup").objectReferenceValue).Text;
        var recipe=food.GetComponentInParent<UIRecipePreview>();
        if(!recipe)return null;
        var select=new SerializedObject(recipe).FindProperty("_selectGroup").objectReferenceValue;
        return (TMP_Text)new SerializedObject(select).FindProperty("_nameText").objectReferenceValue;
    }
    static void AttributeShow(List<EN02SerializedLayout> layouts, EN02SerializedLayout current)
    {
        foreach (var layout in layouts) EN02SerializedLayout.SetDisplayActive(layout.Root, layout == current);
        current.RefreshViewport();
    }
    static void AttributeSelectTab(EN02SerializedLayout layout, string kind)
    {
        var setContent = typeof(UIRestaurantAdmin).GetMethod("SetTabContentActive", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (var tab in layout.Root.GetComponentsInChildren<UIRestaurantAdminTab>(true))
        {
            bool selected = kind == "furniture" ? tab is UIFurnitureTab : kind == "kitchen" ? tab is UIKitchenTab : tab is UIRecipeTab;
            setContent.Invoke(null, new object[] { tab, selected }); tab.gameObject.SetActive(true);
            if (selected) tab.transform.SetAsLastSibling();
        }
    }
    static void AttributeAncestors(Transform child, Transform boundary)
    {
        for (var current = child; current; current = current.parent)
        {
            if (current.localScale == Vector3.zero) current.localScale = Vector3.one;
            current.gameObject.SetActive(true); if (current == boundary) break;
        }
    }
    static void AttributeInvoke(Component target, string method, object argument)
        => target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, new[] { argument });
    static FoodType AttributeUpgradeType(UpgradeType type)
    {
        int number = (int)type;
        int start = (int)UpgradeType.UPGRADE03, second = (int)UpgradeType.UPGRADE11;
        FoodType[] map = { FoodType.Natural, FoodType.Modern, FoodType.Vintage, FoodType.Traditional, FoodType.Tropical, FoodType.Luxury, FoodType.Cozy };
        if (number >= start && number < start + 7) return map[number - start];
        if (number >= second && number < second + 7) return map[number - second];
        return FoodType.None;
    }
    static Rect AttributeWorldRect(RectTransform target)
    {
        var corners = new Vector3[4]; target.GetWorldCorners(corners);
        return Rect.MinMaxRect(corners.Min(p => p.x), corners.Min(p => p.y), corners.Max(p => p.x), corners.Max(p => p.y));
    }
    static void AttributeObserve(AttributeReport report, UIFoodType owner, FoodType expected, bool iconOnly, string context, string source, string model, Vector2Int size, Camera camera, Dictionary<string, Sprite> sprites, GameObject neighbors)
    {
        Canvas.ForceUpdateCanvases(); camera.Render();
        var pair = AttributePair(owner); var image = pair.Image; var text = pair.Text;
        bool valid = AttributeTypes.Contains(expected);
        bool visible = owner.gameObject.activeSelf && image && image.enabled && image.gameObject.activeInHierarchy;
        bool correctSprite = valid ? image && image.sprite == sprites["Attribute_" + expected] : image && image.sprite == null;
        bool textState = valid && !iconOnly ? text.enabled && text.gameObject.activeInHierarchy && text.text == Utility.FoodTypeStringConverter(expected)
            : !text.enabled && string.IsNullOrEmpty(text.text) && !(text.GetComponent<PandaEnglishResolver>()?.IsBound ?? false) && !(text.GetComponent<PandaLocalizedLabel>()?.enabled ?? false);
        Rect bounds = image ? AttributeWorldRect(image.rectTransform) : default;
        bool square = !valid || bounds.height > 0 && Mathf.Abs(bounds.width / bounds.height - 1) < .02f && image.preserveAspect;
        bool masked = false, overlap = false, captionOverArt = false, captionOutsideArea = false;
        var overlapWith = new List<string>();
        bool detailTarget=false;Image product=null;GameObject ownerScope=null;
        bool resizeTarget = report.resizeScope && AttributeResizeOwner(owner,out detailTarget,out product,out ownerScope);
        bool sizeTarget = !valid || !resizeTarget, silhouetteAvailable = !valid || !resizeTarget, insidePortrait = !valid || !resizeTarget, insideCard = !valid || !resizeTarget, centredName = !valid || !resizeTarget;
        bool productNameAvailable=!valid||!resizeTarget,productNameOverlap=false,productOriginalRect=!resizeTarget,outlineConfigured=!resizeTarget;
        bool alarmSizeMatch=!resizeTarget||!valid||detailTarget;
        Rect color26 = Rect.zero, color128 = Rect.zero,sourceColor26=Rect.zero,sourceColor128=Rect.zero;
        int silhouette26=0,silhouette128=0,activeIcons=0;
        float baseWidth128=0,baseHeight128=0,centreOffset=0;
        float alarmWidth128=0,alarmHeight128=0,normalizedAlarmWidth128=0,normalizedAlarmHeight128=0;
        if(resizeTarget)
        {
            productOriginalRect=AttributeProductOriginalRect(owner,product,detailTarget);
            outlineConfigured=AttributeOutlineConfigured(image);
            activeIcons=ownerScope.GetComponentsInChildren<Image>(true).Count(candidate=>candidate.isActiveAndEnabled&&candidate.color.a>0&&sprites.Values.Contains(candidate.sprite));
            if(valid&&visible)
            {
                var pixels=(AttributePixels)report.pixels;
                color26=pixels.ScreenBounds(image,camera,26);color128=pixels.ScreenBounds(image,camera,128);
                sourceColor26=pixels.ScreenBounds(image,camera,26,false);sourceColor128=pixels.ScreenBounds(image,camera,128,false);
                float canvasScale=image.canvas?image.canvas.scaleFactor:1;
                baseWidth128=color128.width/canvasScale;baseHeight128=color128.height/canvasScale;
                float wanted=detailTarget?56.1f:35.9f;
                sizeTarget=Mathf.Abs(baseWidth128-wanted)<=3&&Mathf.Abs(baseHeight128-wanted)<=3&&Mathf.Abs(image.rectTransform.rect.width-(detailTarget?64.2f:40.4f))<.0001f&&Mathf.Abs(image.rectTransform.rect.height-(detailTarget?64.2f:40.4f))<.0001f;
                if(!detailTarget)
                {
                    var alarmObject=(GameObject)new SerializedObject(ownerScope.GetComponent<UIRestaurantAdminFoodTypeSlot>()).FindProperty("_alarmImage").objectReferenceValue;
                    var alarm=alarmObject?alarmObject.GetComponent<Image>():null;
                    var alarmBounds=pixels.ScreenBounds(alarm,camera,128);
                    alarmWidth128=alarmBounds.width;alarmHeight128=alarmBounds.height;normalizedAlarmWidth128=alarmBounds.width/canvasScale;normalizedAlarmHeight128=alarmBounds.height/canvasScale;
                    alarmSizeMatch=alarm&&alarm.sprite&&alarmBounds.width>0&&alarmBounds.height>0&&Mathf.Abs(Mathf.Max(baseWidth128,baseHeight128)-Mathf.Max(normalizedAlarmWidth128,normalizedAlarmHeight128))<=1;
                    sizeTarget&=alarmSizeMatch;
                }
                silhouetteAvailable=product&&product.sprite;
                silhouette26=pixels.Intersection(image,product,camera,26);silhouette128=pixels.Intersection(image,product,camera,128);
                var productName=AttributeProductName(owner);
                productNameAvailable=product&&product.sprite&&product.isActiveAndEnabled&&productName&&productName.isActiveAndEnabled&&!string.IsNullOrWhiteSpace(productName.text);
                if(productNameAvailable)
                {
                    productName.ForceMeshUpdate(true,true);
                    var productInk=pixels.ScreenBounds(product,camera,26);
                    var nameInk=EN02SerializedLayout.VisibleGlyphBounds(productName);
                    var nameBounds=AttributeScreenRect(productName.rectTransform,Rect.MinMaxRect(nameInk.min.x,nameInk.min.y,nameInk.max.x,nameInk.max.y),camera);
                    productNameOverlap=productInk.width>0&&productInk.height>0&&productInk.xMax>nameBounds.xMin&&productInk.xMin<nameBounds.xMax&&productInk.yMax>nameBounds.yMin&&productInk.yMin<nameBounds.yMax;
                }
                if(product)
                {
                    var frame=detailTarget?product.rectTransform.parent as RectTransform:product.rectTransform;
                    Rect portrait=AttributeScreenRect(frame,frame.rect,camera);
                    insidePortrait=AttributeContains(portrait,color26,.25f);
                    text.ForceMeshUpdate(true,true);
                    Rect caption=AttributeScreenRect(text.rectTransform,text.rectTransform.rect,camera);
                    var ink=EN02SerializedLayout.VisibleGlyphBounds(text);
                    Rect captionInk=AttributeScreenRect(text.rectTransform,Rect.MinMaxRect(ink.min.x,ink.min.y,ink.max.x,ink.max.y),camera);
                    centreOffset=Mathf.Abs(caption.center.x-portrait.center.x);
                    centredName=!detailTarget||centreOffset<=Mathf.Max(1,canvasScale)&&captionInk.yMin>=portrait.yMax-.25f;
                }
                if(!detailTarget)insideCard=AttributeContains(AttributeScreenRect((RectTransform)ownerScope.transform,((RectTransform)ownerScope.transform).rect,camera),color26,.25f);
            }
            if(report.requireResize)
            {
                AttributeRequire(report,activeIcons==(valid?1:0),"Duplicate or stale approved icon "+context+":"+model+":"+size.x+" count="+activeIcons);
                AttributeRequire(report,productOriginalRect&&outlineConfigured,"Original product or badge outline settings changed "+context+":"+model+":"+size.x+" productOriginalRect="+productOriginalRect+" outlineConfigured="+outlineConfigured);
            }
        }
        if (valid && visible)
        {
            foreach (var mask in image.GetComponentsInParent<RectMask2D>()) if (mask.isActiveAndEnabled)
            {
                Rect clip = AttributeWorldRect((RectTransform)mask.transform);
                if (bounds.xMin < clip.xMin - .1f || bounds.xMax > clip.xMax + .1f || bounds.yMin < clip.yMin - .1f || bounds.yMax > clip.yMax + .1f) masked = true;
            }
            if (neighbors) foreach (var other in neighbors.GetComponentsInChildren<Graphic>(true))
            {
                if (!other || other == image || !other.isActiveAndEnabled || other.color.a <= .01f || other.transform == owner.transform || image.transform.IsChildOf(other.transform)) continue;
                if (other is Image sibling && (sibling.type == Image.Type.Sliced || other.rectTransform.rect.width > 250 || other.rectTransform.rect.height > 250)) continue;
                Rect otherBounds;
                if (other is TMP_Text label)
                {
                    if (string.IsNullOrWhiteSpace(label.text)) continue;
                    label.ForceMeshUpdate(true, true); var ink = EN02SerializedLayout.VisibleGlyphBounds(label);
                    var min = label.transform.TransformPoint(ink.min); var max = label.transform.TransformPoint(ink.max);
                    otherBounds = Rect.MinMaxRect(Mathf.Min(min.x,max.x),Mathf.Min(min.y,max.y),Mathf.Max(min.x,max.x),Mathf.Max(min.y,max.y));
                }
                else otherBounds = AttributeWorldRect(other.rectTransform);
                bool approvedProductOverlay=report.requireResize&&resizeTarget&&other==product&&silhouetteAvailable;
                bool ownFrameUnderlay=report.requireResize&&resizeTarget&&detailTarget&&other is Image&&other.transform==product.rectTransform.parent
                    &&insidePortrait&&silhouetteAvailable;
                if (!approvedProductOverlay && !ownFrameUnderlay && bounds.xMax > otherBounds.xMin + .1f && bounds.xMin < otherBounds.xMax - .1f && bounds.yMax > otherBounds.yMin + .1f && bounds.yMin < otherBounds.yMax - .1f)
                {
                    overlap = true;
                    string detail = other is Image picture ? " sprite=" + (picture.sprite ? picture.sprite.name : "null") + " preserveAspect=" + picture.preserveAspect + " drawing=" + AttributeDrawingRect(picture) : " text=" + ((TMP_Text)other).text;
                    overlapWith.Add(HierarchyPath(other.transform) + " rect=" + otherBounds + " badge=" + bounds + detail);
                }
            }
            if (!iconOnly)
            {
                text.ForceMeshUpdate(true, true);
                var ink = EN02SerializedLayout.VisibleGlyphBounds(text);
                Rect area = text.rectTransform.rect;
                captionOutsideArea = ink.min.x < area.xMin + text.margin.x - 1 || ink.max.x > area.xMax - text.margin.z + 1 || ink.min.y < area.yMin + text.margin.w - 1 || ink.max.y > area.yMax - text.margin.y + 1;
                var art = AttributeDetailArt(owner);
                AttributeRequire(report, art != null, "Actual detail portrait connection missing " + context);
                if (art && art.isActiveAndEnabled)
                {
                    Rect artBounds = AttributeWorldRect(art.rectTransform);
                    var min = text.transform.TransformPoint(ink.min); var max = text.transform.TransformPoint(ink.max);
                    captionOverArt = Mathf.Max(min.x,max.x) > artBounds.xMin + .1f && Mathf.Min(min.x,max.x) < artBounds.xMax - .1f
                        && Mathf.Max(min.y,max.y) > artBounds.yMin + .1f && Mathf.Min(min.y,max.y) < artBounds.yMax - .1f;
                }
            }
        }
        var corners = new Vector3[4]; if (image) image.rectTransform.GetWorldCorners(corners);
        var a = camera.WorldToScreenPoint(corners[0]); var b = camera.WorldToScreenPoint(corners[2]);
        var observation = new AttributeObservation { context=context,source=source,model=model,language=PandaLocale.Current,type=expected.ToString(),sprite=image&&image.sprite?image.sprite.name:"",caption=text.text,width=size.x,height=size.y,iconWidth=image?image.rectTransform.rect.width:0,iconHeight=image?image.rectTransform.rect.height:0,screenIconWidth=Mathf.Abs(b.x-a.x),screenIconHeight=Mathf.Abs(b.y-a.y),captionFont=text.fontSize,visible=visible,correctSprite=correctSprite,textState=textState,square=square,masked=masked,overlap=overlap,captionOverArt=captionOverArt,captionOutsideArea=captionOutsideArea,overlapWith=overlapWith,resizeTarget=resizeTarget,sizeTarget=sizeTarget,silhouetteAvailable=silhouetteAvailable,iconInsidePortrait=insidePortrait,iconInsideCard=insideCard,nameCentredAbovePortrait=centredName,productNameAvailable=productNameAvailable,productNameOverlap=productNameOverlap,productOriginalRect=productOriginalRect,outlineConfigured=outlineConfigured,sourceColoredWidth26=sourceColor26.width,sourceColoredHeight26=sourceColor26.height,sourceColoredWidth128=sourceColor128.width,sourceColoredHeight128=sourceColor128.height,coloredWidth26=color26.width,coloredHeight26=color26.height,coloredWidth128=color128.width,coloredHeight128=color128.height,normalizedColoredWidth128=baseWidth128,normalizedColoredHeight128=baseHeight128,referenceWidth61=color128.width*.61f,referenceHeight61=color128.height*.61f,renderedScaleX=image&&image.rectTransform.rect.width>0?Mathf.Abs(b.x-a.x)/image.rectTransform.rect.width:0,renderedScaleY=image&&image.rectTransform.rect.height>0?Mathf.Abs(b.y-a.y)/image.rectTransform.rect.height:0,captionCentreOffset=centreOffset,productAlphaIntersection26=silhouette26,productAlphaIntersection128=silhouette128,activeApprovedIcons=activeIcons };
        observation.alarmWidth128=alarmWidth128;observation.alarmHeight128=alarmHeight128;observation.normalizedAlarmWidth128=normalizedAlarmWidth128;observation.normalizedAlarmHeight128=normalizedAlarmHeight128;observation.alarmSizeMatch=alarmSizeMatch;
        observation.strokeInnerTexels=image&&image.material&&image.material.HasProperty("_InnerOutlineTexels")?image.material.GetFloat("_InnerOutlineTexels"):0;
        report.observations.Add(observation); report.geometryChecks++;
        string identity = context + ":" + model + ":" + PandaLocale.Current + ":" + size.x;
        AttributeRequire(report, owner.FoodType == expected && visible == valid && correctSprite && textState && square && !masked && !overlap && !captionOverArt && !captionOutsideArea && (!image || !image.raycastTarget), "Attribute display failure " + identity + " visible=" + visible + " sprite=" + correctSprite + " text=" + textState + " square=" + square + " masked=" + masked + " overlap=" + overlap + " captionOverArt=" + captionOverArt + " captionOutsideArea=" + captionOutsideArea);
        if(report.requireResize&&resizeTarget&&valid)
            AttributeRequire(report,sizeTarget&&silhouetteAvailable&&productNameAvailable&&!productNameOverlap&&(detailTarget?insidePortrait&&centredName:insideCard),"Resized attribute failure "+identity+" baseColor128="+baseWidth128+"x"+baseHeight128+" permittedProductIntersection="+silhouette26+"/"+silhouette128+" productNameAvailable="+productNameAvailable+" productNameOverlap="+productNameOverlap+" insidePortrait="+insidePortrait+" insideCard="+insideCard+" nameCentreOffset="+centreOffset+" nameAbove="+centredName);
    }
    static void AttributeCardStates(AttributeReport report, UIRestaurantAdminFoodTypeSlot card, Row row, Vector2Int size, Camera camera, Dictionary<string, Sprite> sprites)
    {
        var food = AttributeFood(card);
        card.BindName(row.kind, row.id, row.name);
        foreach (bool lockFirst in new[] { false, true })
        {
            card.SetOperate(FindThumbnail(row), row.name, "배치하기"); card.SetFoodType(row.food);
            if (lockFirst) { card.SetLock(null, "???"); card.SetFoodType(row.food); } else { card.SetFoodType(row.food); card.SetLowReputation(null, "???", "999"); }
            var pair = AttributePair(food);
            AttributeRequire(report, !food.gameObject.activeSelf && !pair.Image.enabled && pair.Image.sprite == null && !pair.Text.enabled && string.IsNullOrEmpty(pair.Text.text), "Locked attribute leaked " + lockFirst + ":" + size.x);
            foreach (string language in AttributeLanguages) { PandaLocale.SetLanguage(language, false); AttributeRequire(report, !pair.Text.enabled && string.IsNullOrEmpty(pair.Text.text) && !pair.Image.enabled, "Locked language leak " + language); }
            PandaLocale.SetLanguage("en", false); card.SetOperate(FindThumbnail(row), row.name, "배치하기");
            AttributeObserve(report, food, row.food, true, "card-locked-to-public", AttributeCard, row.id, size, camera, sprites, card.gameObject); report.reuseChecks++;
        }
        for (int state = 0; state < 5; state++)
        {
            AttributePublicState(card, row, state);
            AttributeObserve(report, food, row.food, true, "card-public-state-" + state, AttributeCard, row.id, size, camera, sprites, card.gameObject);
            var fields = new SerializedObject(card);
            var name = (TMP_Text)fields.FindProperty("_nameText").objectReferenceValue;
            string field = PandaLocale.HasTranslation("en", PandaEnglish.DataKey(row.kind, row.id, "cardName")) ? "cardName" : row.kind == "recipe" && row.id == "FOOD32" ? "shortName" : "name";
            AttributeRequire(report, name.text == PandaEnglish.DataText(row.kind, row.id, field, row.name), "Public state changed English product name " + state + ":" + size.x);
            if (state < 3)
            {
                string priceField = state == 0 ? "_priceImage" : state == 1 ? "_notEnoughPriceImage" : "_notEnoughDiaPriceImage";
                var pair = (UIImageAndText)fields.FindProperty(priceField).objectReferenceValue;
                AttributeRequire(report, pair.gameObject.activeInHierarchy && pair.Text.text == "999", "Public price state changed numeric price " + state + ":" + size.x);
            }
            report.publicStateChecks++;
        }
    }
    static void AttributePublicState(UIRestaurantAdminFoodTypeSlot card, Row row, int state)
    {
        var sprite = FindThumbnail(row);
        switch (state)
        {
            case 0: card.SetEnoughPrice(sprite, row.name, "999", MoneyType.Gold); break;
            case 1: card.SetNotEnoughMoneyPrice(sprite, row.name, "999"); break;
            case 2: card.SetNotEnoughDiaPrice(sprite, row.name, "999"); break;
            case 3: card.SetUse(sprite, row.name, "배치중", ERestaurantFloorType.Floor1); break;
            case 4: card.SetNone(sprite, row.name); break;
            default: throw new ArgumentOutOfRangeException(nameof(state));
        }
    }
    static void AttributeRaycast(AttributeReport report, UIRestaurantAdminFoodTypeSlot card, EventSystem events, Camera camera, Func<int> callbacks, Vector2Int size, Func<string> selected, string expectedId)
    {
        var food = AttributeFood(card); var image = AttributePair(food).Image;
        if (!image.enabled || !image.gameObject.activeInHierarchy) { AttributeRequire(report, false, "Input badge inactive"); return; }
        var canvas = card.GetComponentInParent<Canvas>(); var caster = canvas.GetComponent<GraphicRaycaster>(); if (!caster) caster = canvas.gameObject.AddComponent<GraphicRaycaster>();
        var corners = new Vector3[4]; image.rectTransform.GetWorldCorners(corners); var center = (corners[0] + corners[2]) * .5f;
        foreach (var point in new[] { center, Vector3.Lerp(corners[0],center,.12f), Vector3.Lerp(corners[1],center,.12f), Vector3.Lerp(corners[2],center,.12f), Vector3.Lerp(corners[3],center,.12f) })
        {
            var pointer = new PointerEventData(events) { button = PointerEventData.InputButton.Left, position = camera.WorldToScreenPoint(point) };
            var hits = new List<RaycastResult>(); caster.Raycast(pointer, hits); report.raycastChecks++;
            var hit = hits.FirstOrDefault(); var button = hit.gameObject ? hit.gameObject.GetComponentInParent<Button>() : null;
            var expected = (Button)new SerializedObject(card).FindProperty("_button").objectReferenceValue;
            bool correct = button == expected;
            AttributeRequire(report, correct, "Badge point misses parent card " + food.FoodType + ":" + size.x + " point=" + pointer.position + " top=" + (hit.gameObject ? hit.gameObject.name : "none"));
            if (correct)
            {
                int before = callbacks(); ExecuteEvents.ExecuteHierarchy(hit.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                AttributeRequire(report, callbacks() == before + 1 && selected() == expectedId, "Badge click did not invoke exactly one current-model card detail callback.");
            }
        }
    }
    static void AttributeScroll(AttributeReport report, AttributeContext context, Row[] rows, EventSystem events, Camera camera)
    {
        for (int i = 0; i < context.cards.Count; i++) { context.cards[i].gameObject.SetActive(true); context.bound[context.cards[i]] = rows[i % rows.Length]; AttributeBindCard(context.cards[i], rows[i % rows.Length]); }
        LayoutRebuilder.ForceRebuildLayoutImmediate(context.content); Canvas.ForceUpdateCanvases();
        var scroll = context.content.GetComponentInParent<ScrollRect>();
        AttributeRequire(report, scroll && scroll.content == context.content, "Actual scroll/content connection missing " + context.kind);
        if (scroll)
        {
            var before = context.content.anchoredPosition;
            var image = AttributePair(AttributeFood(context.cards[0])).Image;
            var point = camera.WorldToScreenPoint(image.rectTransform.position);
            var pointer = new PointerEventData(events) { position = point, scrollDelta = new Vector2(0, -10) };
            bool delivered = ExecuteEvents.ExecuteHierarchy(context.cards[0].gameObject, pointer, ExecuteEvents.scrollHandler);
            Canvas.ForceUpdateCanvases(); report.scrollChecks++;
            AttributeRequire(report, delivered && (context.content.anchoredPosition - before).sqrMagnitude > .0001f, "Card scroll did not move actual content " + context.kind);
            context.content.anchoredPosition = before; scroll.StopMovement();
        }
        foreach (var card in context.cards) card.gameObject.SetActive(false);
    }
    static void AttributeTableReference(AttributeReport report, AttributeContext context, Row[] eligible, List<EN02SerializedLayout> layouts, Camera camera, RenderTexture target, CanvasScaler scaler, string directory, Vector2Int size, Dictionary<string,Sprite> sprites)
    {
        var selected = eligible.Single(r => r.id == "TABLE14_02");
        var tableRows = eligible.Where(r => r.furnitureType == selected.furnitureType).OrderBy(r => r.id, StringComparer.Ordinal).ToArray();
        int position = Array.IndexOf(tableRows, selected), start = Mathf.Clamp(position-2,0,Math.Max(0,tableRows.Length-9));
        var shown = tableRows.Skip(start).Take(9).ToArray();
        AttributeRequire(report, shown.Length == 9, "Reference Table 2 requires nine actual source rows.");
        foreach(var card in context.cards)card.gameObject.SetActive(false);
        for(int i=0;i<shown.Length;i++)
        {
            var row=shown[i];var card=context.cards[i];context.bound[card]=row;card.gameObject.SetActive(true);AttributeBindCard(card,row);
            card.SetEnoughPrice(FindThumbnail(row),row.name,Utility.ConvertToMoney(row.price),row.money);
        }
        context.selected=selected;BindActualDetail(context.layout,selected);AttributeDetailPortrait(context.layout,selected);
        LayoutRebuilder.ForceRebuildLayoutImmediate(context.content);context.layout.RefreshViewport();
        for(int i=0;i<shown.Length;i++)AttributeObserve(report,AttributeFood(context.cards[i]),shown[i].food,true,"furniture-table2-reference-card",AttributeCard,shown[i].id,size,camera,sprites,context.cards[i].gameObject);
        AttributeObserve(report,context.detail,selected.food,false,"furniture-table2-reference-detail",context.source,selected.id,size,camera,sprites,context.detail.transform.parent.gameObject);
        AttributeCapture(report,camera,target,directory,"attributes-furniture-table2-reference-"+size.x+"x"+size.y+".png");
        if(size.x==1920)
        {
            var small=new RenderTexture(1171,659,24);small.Create();
            try
            {
                camera.targetTexture=small;camera.orthographicSize=659/2f;
                typeof(CanvasScaler).GetMethod("Handle",BindingFlags.Instance|BindingFlags.NonPublic)?.Invoke(scaler,null);
                foreach(var layout in layouts)layout.RefreshViewport();
                AttributeCapture(report,camera,small,directory,"attributes-furniture-table2-reference-1171x659.png");
            }
            finally
            {
                camera.targetTexture=target;camera.orthographicSize=size.y/2f;
                typeof(CanvasScaler).GetMethod("Handle",BindingFlags.Instance|BindingFlags.NonPublic)?.Invoke(scaler,null);
                foreach(var layout in layouts)layout.RefreshViewport();
                small.Release();UnityEngine.Object.DestroyImmediate(small);
            }
        }
    }
    static void AttributeCapture(AttributeReport report, Camera camera, RenderTexture target, string directory, string file)
    {
        Canvas.ForceUpdateCanvases(); camera.Render(); string path = Path.Combine(directory, file); Capture(target, path); report.captures.Add(Path.GetFullPath(path));
    }
    static Rect AttributeDrawingRect(Image image)
    {
        Rect rect = AttributeLocalDrawingRect(image);
        var min = image.transform.TransformPoint(new Vector3(rect.xMin, rect.yMin));
        var max = image.transform.TransformPoint(new Vector3(rect.xMax, rect.yMax));
        return Rect.MinMaxRect(Mathf.Min(min.x,max.x),Mathf.Min(min.y,max.y),Mathf.Max(min.x,max.x),Mathf.Max(min.y,max.y));
    }
    static Rect AttributeLocalDrawingRect(Image image)
    {
        Rect rect=image.GetPixelAdjustedRect();
        if (image.preserveAspect && image.sprite)
        {
            float ratio = image.sprite.rect.width / image.sprite.rect.height;
            if (ratio > rect.width / rect.height) { float old = rect.height; rect.height = rect.width / ratio; rect.y += (old - rect.height) * image.rectTransform.pivot.y; }
            else { float old = rect.width; rect.width = rect.height * ratio; rect.x += (old - rect.width) * image.rectTransform.pivot.x; }
        }
        return rect;
    }
    static Rect AttributeScreenRect(RectTransform transform, Rect local, Camera camera)
    {
        var points=new[] {new Vector3(local.xMin,local.yMin),new Vector3(local.xMin,local.yMax),new Vector3(local.xMax,local.yMax),new Vector3(local.xMax,local.yMin)}
            .Select(p=>camera.WorldToScreenPoint(transform.TransformPoint(p))).ToArray();
        return Rect.MinMaxRect(points.Min(p=>p.x),points.Min(p=>p.y),points.Max(p=>p.x),points.Max(p=>p.y));
    }
    static bool AttributeContains(Rect outside,Rect inside,float tolerance)
        => inside.xMin>=outside.xMin-tolerance&&inside.xMax<=outside.xMax+tolerance&&inside.yMin>=outside.yMin-tolerance&&inside.yMax<=outside.yMax+tolerance;
    static bool AttributeResizeOwner(UIFoodType owner,out bool detail,out Image product,out GameObject scope)
    {
        var card=owner.GetComponentInParent<UIRestaurantAdminFoodTypeSlot>();
        if(card)
        {
            detail=false;product=(Image)new SerializedObject(card).FindProperty("_image").objectReferenceValue;scope=card.gameObject;return true;
        }
        Component controller=owner.GetComponentInParent<UIFurniturePreview>();
        if(!controller)controller=owner.GetComponentInParent<UIKitchenPreview>();
        if(!controller)controller=owner.GetComponentInParent<UIRecipePreview>();
        detail=controller!=null;product=detail?AttributeDetailArt(owner):null;scope=controller?controller.gameObject:null;
        return detail;
    }
}
#endif
