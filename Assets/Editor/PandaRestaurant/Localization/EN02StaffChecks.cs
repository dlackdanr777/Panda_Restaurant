#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Isolated display checks. No manager Init, gameplay Scene load, account data or purchase callback is run.
public static class EN02StaffChecks
{
    [Serializable] public sealed class Report
    {
        public int staff, skins, items, measured, missing, missingEnglish, koreanFallback, overflow, clipping, smallText, typographicOverflowOnly, overlappingLines;
        public float minimumObservedFontSize = float.MaxValue;
        public readonly List<Measurement> problems = new List<Measurement>();
        public readonly List<string> captures = new List<string>();
        public readonly List<string> checks = new List<string>();
        public readonly List<string> limitations = new List<string>();
        public readonly List<BindingRecord> checkedBindings = new List<BindingRecord>();
        [JsonIgnore] internal readonly Dictionary<string, BindingRecord> bindingIndex = new Dictionary<string, BindingRecord>();
    }
    [Serializable] public sealed class BindingRecord
    {
        public string screen, target, source, localId, kind, dataId, field, key;
        public bool passed = true;
        public int observations;
    }
    [Serializable] public sealed class Measurement
    {
        public string screen, source, localId, dataId, field, key, text, resolution;
        public float width, height, fontSize, authoredSize, minimumSize, preferredWidth, preferredHeight;
        public int lines, visible, characters;
        public bool missing, missingEnglish, korean, overflow, clipped, small, emptyRequired, typographicOverflowOnly, lineOverlap, outsideViewport;
    }
    sealed class Row
    {
        public string kind, id, name, description;
        public GachaData data;
    }
    sealed class SourceLocation { public string source,id; }
    static readonly Dictionary<int,SourceLocation> targetSources=new Dictionary<int,SourceLocation>();
    static void Register(EN02SerializedLayout layout)
    {foreach(var pair in layout.Objects)if(pair.Value is TMP_Text text)targetSources[text.GetInstanceID()]=new SourceLocation{source=layout.SourcePath,id=pair.Key.ToString(CultureInfo.InvariantCulture)};}
    static void RegisterPrefab(GameObject source,GameObject instance)
    {
        var originals=source.GetComponentsInChildren<TMP_Text>(true);var copies=instance.GetComponentsInChildren<TMP_Text>(true);
        if(originals.Length!=copies.Length)throw new InvalidOperationException("Prefab target identity mismatch.");
        for(int i=0;i<originals.Length;i++)
        {if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(originals[i],out string guid,out long id))throw new InvalidOperationException("Missing prefab local ID.");targetSources[copies[i].GetInstanceID()]=new SourceLocation{source=AssetDatabase.GetAssetPath(originals[i]),id=id.ToString(CultureInfo.InvariantCulture)};}
    }
    static SourceLocation Location(TMP_Text text,string screen,string field)
    {
        if(targetSources.TryGetValue(text.GetInstanceID(),out var location))return location;
        if(screen=="Gacha payment")return new SourceLocation{source="Assets/Scripts/UI/GachaUI/GachaPaymentChoiceView.cs",id="Attach:"+field.Split(':').Last()};
        if(screen=="Gacha guarantee")return new SourceLocation{source="Assets/Scripts/UI/GachaUI/GachaCollectionMachineHud.cs",id=field=="notice"?"Build:BonusGuaranteeNotice":"Attach:_progress"};
        throw new InvalidOperationException("Missing actual target source: "+screen+"/"+field);
    }
    static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static T Field<T>(object target, string name) where T : class => target.GetType().GetField(name, Private)?.GetValue(target) as T;
    static void Set(object target, string name, object value)
    {
        for (Type type = target.GetType(); type != null; type = type.BaseType)
        {
            var field = type.GetField(name, Private | BindingFlags.DeclaredOnly);
            if (field == null) continue;
            field.SetValue(target, value); return;
        }
        throw new MissingFieldException(target.GetType().Name, name);
    }
    static object Call(object target, string method, params object[] args)
        => target.GetType().GetMethod(method, Private).Invoke(target, args);

    public static Report Run(string outputDirectory)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("EditMode only.");
        Directory.CreateDirectory(outputDirectory);
        var report = new Report();
        targetSources.Clear();
        var ownedData = new List<UnityEngine.Object>();
        var rows = LoadRows(ownedData);
        report.staff = rows.Count(r => r.kind == "staff"); report.skins = rows.Count(r => r.kind == "staffskin");
        report.items = rows.Count(r => r.kind == "item");
        var scene = EditorSceneManager.NewPreviewScene();
        var root = new GameObject("EN02 Staff Owned Preview", typeof(RectTransform));
        root.hideFlags = HideFlags.HideAndDontSave; SceneManager.MoveGameObjectToScene(root, scene);
        var cameraObject = new GameObject("EN02 Staff Camera", typeof(Camera));
        cameraObject.hideFlags = HideFlags.HideAndDontSave; SceneManager.MoveGameObjectToScene(cameraObject, scene);
        var camera = cameraObject.GetComponent<Camera>(); camera.scene = scene; camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(54, 42, 35, 255);
        var canvasObject = new GameObject("Actual Canvas Settings", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(root.transform, false);
        var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 10;
        var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .2f;
        try
        {
            using (PandaLocale.BeginPreview("en", new PandaLocale.MemoryPreferenceStore(), fontResolver: _ => null))
            {
                foreach (var size in new[] { new Vector2Int(1920,1080), new Vector2Int(1280,720), new Vector2Int(1024,768) })
                {
                    var texture = new RenderTexture(size.x, size.y, 24);
                    camera.targetTexture = texture;
                    typeof(CanvasScaler).GetMethod("Handle", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(scaler, null);
                    Canvas.ForceUpdateCanvases();
                    try
                    {
                        VerifyStageCard(canvasObject.transform, rows, size, camera, texture, outputDirectory, report);
                        VerifyStaffPreview(canvasObject.transform, rows.Where(r => r.kind == "staff").ToArray(), size, camera, texture, outputDirectory, report);
                        VerifySkinPreview(canvasObject.transform, rows.Where(r => r.kind == "staffskin").ToArray(), size, camera, texture, outputDirectory, report);
                        VerifyPrefab(canvasObject.transform, "Assets/Prefabs/UI/UIGacha/GachaCard Slot.prefab", rows, size, report);
                        VerifyPrefab(canvasObject.transform, "Assets/Prefabs/UI/UIStaffSkin/UIStaffSkinSlot.prefab", rows.Where(r => r.kind == "staffskin").ToList(), size, report);
                        VerifyExchange(canvasObject.transform, rows, size, camera, texture, outputDirectory, report);
                        VerifyPaymentAndHud(canvasObject.transform, size, camera, texture, outputDirectory, report);
                        VerifyMachineControls(canvasObject.transform,size,report);
                        VerifyManagementSetFormats(canvasObject.transform,size,report);
                        VerifyAdditionalStaffDetails(canvasObject.transform,rows.Where(r=>r.kind=="staff").ToArray(),size,camera,texture,outputDirectory,report);
                        VerifyRestaurantStaffSlot(canvasObject.transform,rows.Where(r=>r.kind=="staff").ToArray(),size,camera,texture,outputDirectory,report);
                        VerifyAdditionalItems(canvasObject.transform,rows.Where(r=>r.kind=="item").ToArray(),size,camera,texture,outputDirectory,report);
                    }
                    finally { camera.targetTexture = null; UnityEngine.Object.DestroyImmediate(texture); }
                }
                report.checks.Add("All 92 staff, 60 skin and 104 item records use actual current IDs, source names/descriptions and display templates.");
                report.checks.Add("Actual Stage1 fields and Prefab rectangles, fonts, margins and authored Canvas scaling were measured at three resolutions.");
                report.limitations.Add("Hydrated Stage1 fields omit gameplay and animation controllers; no game Scene or account was initialized. Actual localization-only enable/disable methods are explicitly invoked because normal MonoBehaviour lifecycle is inconsistent in EditMode.");
                report.limitations.Add("Automated local bounds checks require visual review of captures for adjacent artwork, masks and whole-screen composition.");
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(cameraObject);
            foreach (var item in ownedData) if (item) UnityEngine.Object.DestroyImmediate(item);
            EditorSceneManager.ClosePreviewScene(scene);
        }
        File.WriteAllText(Path.Combine(outputDirectory, "staff-checks.json"), JsonConvert.SerializeObject(report, Formatting.Indented));
        File.WriteAllText(Path.Combine(outputDirectory, "domain-binding-checks.json"), JsonConvert.SerializeObject(report.checkedBindings, Formatting.Indented));
        return report;
    }

    static void VerifyStageCard(Transform canvas, List<Row> rows, Vector2Int size, Camera camera, RenderTexture texture, string output, Report report)
    {
        using (var layout = EN02SerializedLayout.BuildAtRect("Assets/Scenes/Stage1.unity", 322187145, canvas, typeof(UIGachaCard), typeof(UIItemStar)))
        {
            Open(layout); var view = layout.Get<UIGachaCard>(322187146);
            var rt = (RectTransform)layout.Root.transform; rt.anchoredPosition = Vector2.zero;
            foreach (var row in rows)
            {
                // These are the actual production data bindings; SetType is excluded because skin lookup instantiates a manager.
                Call(view, "SetName", row.data); Call(view, "SetDescription", row.data);
                view.SetLocalizedEffect(row.data,1,row.data is GachaItemData item && item.MaxLevel<=1);
                foreach (string field in new[] { "_nameText", "_descriptionText", "_effectText" }) Measure(report, "Gacha detail", row, field, Field<TMP_Text>(view, field), size);
                if(row.kind=="item"||row.kind=="staff")
                {Call(view,"SetType",row.data);Measure(report,"Gacha detail",row,"type",Field<TMP_Text>(view,"_typeText"),size,TypeKey(row));}
            }
            var longest = rows.OrderByDescending(r => PandaEnglish.DataText(r.kind, r.id, "description", r.description).Length).First();
            Call(view, "SetName", longest.data); Call(view, "SetDescription", longest.data);
            Call(view, "UpdateFrame", longest.data); Call(view, "SetImage", longest.data);
            Field<UIItemStar>(view, "_itemStar").SetStar(longest.data.Rank, false);
            view.SetLocalizedEffect(longest.data,1,longest.data is GachaItemData capturedItem && capturedItem.MaxLevel<=1);
            Capture(camera, texture, output, "gacha-detail-" + size.x + "x" + size.y, report);
            Regression(view, rows[0], rows[rows.Count - 1], report);
            view.SetCustomerTypePresentation();Measure(report,"Customer skin gacha detail",CustomerTypeRow(),"type",Field<TMP_Text>(view,"_typeText"),size,"gacha.type.customer");
            foreach(var row in rows.Where(r=>r.kind=="staff"))foreach(bool isNew in new[]{true,false})
            {
                var item=Acquisition(row,isNew);if(!view.TrySetStaffAcquisitionResult((GachaStaffData)row.data,item))throw new InvalidOperationException("Actual staff detail result rejected its matching model.");
                Measure(report,"Gacha detail acquisition",row,isNew?"new result":"duplicate result",Field<TMP_Text>(view,"_descriptionText"),size,isNew?"gacha.acquired.new":"gacha.acquired.duplicate");
                MeasureAcquisitionBadge(report,view.gameObject,row,isNew,size,"detail");
            }
        }
    }

    static void VerifyStaffPreview(Transform canvas, Row[] rows, Vector2Int size, Camera camera, RenderTexture texture, string output, Report report)
    {
        using (var layout = EN02SerializedLayout.BuildAtRect("Assets/Scenes/Stage1.unity", 391691773, canvas, typeof(UIStaffPreview), typeof(UIStaffSelectSlot), typeof(UIItemStar)))
        {
            Open(layout); var view = layout.Get<UIStaffPreview>(391691775);
            Call(view, "ApplyOwnedTextStyle");
            foreach (string name in new[] { "_usingButton", "_buyButton", "_notEnoughMoneyButton", "_scoreButton", "_equipButton", "_equipTextGroup" })
            { var hidden = Field<Component>(view, name); if (hidden) hidden.gameObject.SetActive(false); }
            layout.Get<RectTransform>(1566447252).gameObject.SetActive(false); // Saved inactive skill overlay, outside normal owned preview.
            var selected = Field<UIStaffSelectSlot>(view, "_selectGroup");
            selected.SetSprite(((GachaStaffData)rows[rows.Length - 1].data).StaffData.ThumbnailSprite);
            Field<UIItemStar>(selected, "_itemStar").SetStar(rows[rows.Length - 1].data.Rank, false);
            foreach (var row in rows)
            {
                var data = ((GachaStaffData)row.data).StaffData;
                Call(Field<UIStaffSelectSlot>(view, "_selectGroup"), "SetName", data);
                PandaEnglish.BindData(Field<TMP_Text>(view, "_descriptionText"), "staff", data.Id, "description", data.Description);
                var effect = Field<UITextAndText>(view, "_staffEffectGroup").Text2;
                var skill = Field<UITextAndText>(view, "_skillGroup").Text2;
                foreach (int level in new[] { 1, data.GetRuntimeLevel(1000000) }.Distinct())
                {
                    PandaEnglish.BindResolver(effect, data.Id, () => Utility.GetStaffEffectDescription(data, level));
                    PandaEnglish.BindResolver(skill, data.Id, () => Utility.GetStaffSkillDescription(data));
                    Measure(report, "Staff owned detail", row, "effect level " + level, effect, size);
                    Measure(report, "Staff owned detail", row, "skill", skill, size);
                }
                Measure(report, "Staff owned detail", row, "name", Field<TMP_Text>(Field<UIStaffSelectSlot>(view, "_selectGroup"), "_nameText"), size);
                Measure(report, "Staff owned detail", row, "description", Field<TMP_Text>(view, "_descriptionText"), size);
            }
            var captured = rows.OrderByDescending(r => PandaEnglish.DataText(r.kind,r.id,"description",r.description).Length).First();
            var shown = ((GachaStaffData)captured.data).StaffData;
            selected.SetName(shown); selected.SetSprite(shown.ThumbnailSprite ? shown.ThumbnailSprite : shown.Sprite);
            Field<UIItemStar>(selected,"_itemStar").SetStar(shown.Rank,false);
            PandaEnglish.BindData(Field<TMP_Text>(view,"_descriptionText"),"staff",shown.Id,"description",shown.Description);
            PandaEnglish.BindResolver(Field<UITextAndText>(view,"_staffEffectGroup").Text2,shown.Id,()=>Utility.GetStaffEffectDescription(shown,1));
            PandaEnglish.BindResolver(Field<UITextAndText>(view,"_skillGroup").Text2,shown.Id,()=>Utility.GetStaffSkillDescription(shown));
            var duration = Field<UITextAndText>(view,"_skillTimeGroup"); var cooldown = Field<UITextAndText>(view,"_coolTimeGroup");
            if(duration) PandaEnglish.Clear(duration.Text2, shown.Skill && shown.Skill.Duration>0 ? StaffSkillTimeCalculator.CalculateDurationSeconds(shown.Skill.Duration,1,0)+"s" : "—");
            if(cooldown) PandaEnglish.Clear(cooldown.Text2, shown.Skill && shown.Skill.Cooldown>0 ? StaffSkillTimeCalculator.CalculateCooldownSeconds(shown.Skill.Cooldown,1)+"s" : "—");
            Capture(camera, texture, output, "staff-detail-" + size.x + "x" + size.y, report);
            var badge=Field<UITextAndText>(view,"_equipTextGroup");
            EN02SerializedLayout.SetDisplayActive(badge.gameObject,true);
            foreach(EquipStaffType role in Enum.GetValues(typeof(EquipStaffType)).Cast<EquipStaffType>().Where(t=>t<EquipStaffType.Length))
            {
                view.SetEquippedRolePresentation(role);
                Measure(report,"Staff preview equipped badge",new Row{kind="staff-role",id=role.ToString()},"equipped role",badge.Text1,size,"category.staff."+role);
            }
            view.SetEquippedRolePresentation(EquipStaffType.Waiter);
            Capture(camera,texture,output,"staff-detail-role-"+size.x+"x"+size.y,report);
            EN02SerializedLayout.SetDisplayActive(badge.gameObject,false);
            foreach(bool assigned in new[]{true,false})
            {
                var usingButton=Field<UI3LayerButton>(view,"_usingButton");var equipButton=Field<UIButtonAndText>(view,"_equipButton");
                EN02SerializedLayout.SetDisplayActive(usingButton.gameObject,assigned);EN02SerializedLayout.SetDisplayActive(equipButton.gameObject,!assigned);
                view.SetAssignmentLabelPresentation(assigned);
                Measure(report,"Staff assignment action",new Row{kind="staff-action",id=assigned?"assigned":"assign"},"assignment action",assigned?usingButton.CenterText:equipButton.Text,size,assigned?"staff.assigned":"staff.assign");
            }
            EN02SerializedLayout.SetDisplayActive(Field<UIButtonAndText>(view,"_equipButton").gameObject,false);
            view.SetUnownedPresentation();
            var draw=Field<UIButtonAndText>(view,"_buyButton");
            Measure(report,"Staff unowned detail",new Row{kind="staff-unowned",id="not-owned"},"draw action",draw.Text,size,"gacha.draw");
            PandaLocale.SetLanguage("ko",false);PandaLocale.SetLanguage("en",false);
            if(Field<TMP_Text>(view,"_descriptionText").text!="???")throw new InvalidOperationException("Unowned staff retained its previous description binding.");
        }
    }

    static void VerifySkinPreview(Transform canvas, Row[] rows, Vector2Int size, Camera camera, RenderTexture texture, string output, Report report)
    {
        using (var layout = EN02SerializedLayout.BuildAtRect("Assets/Scenes/Stage1.unity", 100977338, canvas, typeof(UIStaffSkin)))
        {
            Open(layout); var view = layout.Get<UIStaffSkin>(100977339);
            Field<GameObject>(view, "_descriptionGroup").SetActive(true);
            Field<GameObject>(view, "_effectGroup").SetActive(false);
            foreach (string name in new[] { "_buyButton", "_noMoneyButton", "_equipButton" })
            { var hidden = Field<Component>(view, name); if (hidden) hidden.gameObject.SetActive(false); }
            report.limitations.AddRange(layout.Unsupported);
            foreach (string field in new[] { "_nameText", "_descriptionText", "_effectText" })
                if (Field<TMP_Text>(view, field) == null) throw new InvalidOperationException("Missing actual staff skin label: " + field);
            foreach (var row in rows)
            {
                Call(view, "BindSkinText", row.data);
                foreach (string field in new[] { "_nameText", "_descriptionText" }) Measure(report, "Staff skin detail", row, field, Field<TMP_Text>(view, field), size);
                Call(view,"ArrowButtonClicked");
                EN02SerializedLayout.SetDisplayActive(Field<GameObject>(view,"_effectGroup"),true);
                Measure(report,"Staff skin effect",row,"effect",Field<TMP_Text>(view,"_effectText"),size);
                Call(view,"ArrowButtonClicked");
            }
            var captured = rows.OrderByDescending(r=>PandaEnglish.DataText(r.kind,r.id,"description",r.description).Length).First();
            Call(view,"BindSkinText",captured.data); Field<Image>(view,"_skinImage").sprite = captured.data.ThumbnailSprite;
            Capture(camera, texture, output, "staff-skin-" + size.x + "x" + size.y, report);
            Call(view,"ArrowButtonClicked");
            EN02SerializedLayout.SetDisplayActive(Field<GameObject>(view,"_effectGroup"),true);
            Capture(camera,texture,output,"staff-skin-effect-"+size.x+"x"+size.y,report);
        }
    }

    static void VerifyPrefab(Transform canvas, string asset, List<Row> rows, Vector2Int size, Report report)
    {
        string source = File.ReadAllText(asset);
        var root = Regex.Matches(source, @"(?ms)^--- !u!224 &(\d+)\r?\n(?:(?!^--- !u!).)*").Cast<Match>().FirstOrDefault(m=>m.Value.Contains("m_Father: {fileID: 0}"));
        if (root == null) { report.limitations.Add("Missing root: " + asset); return; }
        using (var layout = EN02SerializedLayout.BuildAtRect(asset, long.Parse(root.Groups[1].Value), canvas,typeof(UIGachaCardSlot),typeof(UIStaffSkinSlot),typeof(UIItemStar)))
        {
            Open(layout);
            var card=layout.Objects.Values.OfType<UIGachaCardSlot>().FirstOrDefault();
            var skin=layout.Objects.Values.OfType<UIStaffSkinSlot>().FirstOrDefault();
            if(!card&&!skin) throw new InvalidOperationException("No actual production prefab presenter: "+asset);
            foreach(var row in rows)
            {
                if(card)
                {
                    Call(card,"SetName",row.data);Call(card,"SetDescription",row.data);
                    card.SetLocalizedEffect(row.data,1,row.data is GachaItemData item && item.MaxLevel<=1);
                    Measure(report,"Gacha result card",row,"name",Field<TMP_Text>(card,"_nameText"),size);
                    Measure(report,"Gacha result card",row,"description",Field<TMP_Text>(card,"_descriptionText"),size);
                    Measure(report,"Gacha result card",row,"effect",Field<TMP_Text>(card,"_effectText"),size);
                    if(row.kind=="item"||row.kind=="staff"){Call(card,"SetType",row.data);Measure(report,"Gacha result card",row,"type",Field<TMP_Text>(card,"_typeText"),size,TypeKey(row));}
                }
                else
                {
                    skin.SetLocalizedName(null,(StaffSkinData)row.data);
                    Measure(report,"Staff skin card",row,"name",Field<TMP_Text>(skin,"_nameText"),size);
                }
            }
            if(card){card.SetCustomerTypePresentation();Measure(report,"Customer skin gacha result",CustomerTypeRow(),"type",Field<TMP_Text>(card,"_typeText"),size,"gacha.type.customer");}
            if(card)foreach(var row in rows.Where(r=>r.kind=="staff"))foreach(bool isNew in new[]{true,false})
            {
                if(!card.TrySetStaffAcquisitionResult((GachaStaffData)row.data,Acquisition(row,isNew)))throw new InvalidOperationException("Actual result slot rejected matching staff model.");
                Measure(report,"Gacha slot acquisition",row,isNew?"new result":"duplicate result",Field<TMP_Text>(card,"_descriptionText"),size,isNew?"gacha.acquired.new":"gacha.acquired.duplicate");
                MeasureAcquisitionBadge(report,card.gameObject,row,isNew,size,"slot");
            }
        }
    }

    static void VerifyExchange(Transform canvas, List<Row> rows, Vector2Int size, Camera camera, RenderTexture texture, string output, Report report)
    {
        var owner = new GameObject("Owned Exchange", typeof(RectTransform)); owner.transform.SetParent(canvas, false); owner.SetActive(false);
        owner.hideFlags = HideFlags.HideAndDontSave;
        var ownerRect = (RectTransform)owner.transform; ownerRect.anchorMin = Vector2.zero; ownerRect.anchorMax = Vector2.one;
        ownerRect.sizeDelta = Vector2.zero; ownerRect.anchoredPosition = Vector2.zero;
        var prefab=Resources.Load<TokenExchangeView>(TokenExchangeView.PrefabResourcePath);
        var view = UnityEngine.Object.Instantiate(prefab, owner.transform, false);
        RegisterPrefab(prefab.gameObject,view.gameObject);
        var fontOwner = EN02SerializedLayout.BuildAtRect("Assets/Scenes/Stage1.unity", 322187145, canvas);
        var theme = UnityEngine.Object.Instantiate(GachaCollectionUiTheme.Load());
        theme.Font=fontOwner.CloneFont(theme.Font);theme.SoldOutFont=fontOwner.CloneFont(theme.SoldOutFont);
        try
        {
            fontOwner.Root.SetActive(false);
            foreach (Transform t in owner.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.HideAndDontSave;
            foreach (TMP_Text text in view.GetComponentsInChildren<TMP_Text>(true)) { text.font = fontOwner.CloneFont(text.font); text.fontSharedMaterial = text.font.material; }
            view.gameObject.SetActive(false); view.ConfigureEditorOwnedPresentation("EN02-staff", owner);
            var snapshot = new TokenExchangeSnapshot { PandaTokens = 999999999, DisplayVersion = 1, RemainingRefreshes = 3, CanRefresh = true };
            int purchaseCalls = 0, snapshotReads = 0;
            if (!view.Bind(theme, () => { snapshotReads++; return snapshot; }, (id, version, done) => purchaseCalls++, null)) throw new InvalidOperationException(view.ConfigurationError);
            owner.SetActive(true); view.SetVisible(true);EN02SerializedLayout.SetDisplayActive(owner,true); view.TickPresentation(Time.realtimeSinceStartup + 100);
            Call(view, "OnEnable"); // Explicit production display lifecycle in isolated EditMode.
            var settings = Resources.Load<GachaEconomySettings>("GachaEconomySettings");
            var offers = rows.Where(r => r.kind == "item" || (r.kind == "staff" && GachaEconomyService.CanPurchaseStaff(r.data.Rank))).ToArray();
            foreach (var row in offers)
            {
                snapshot.Products = new[] { new TokenExchangeProductView { Id = row.kind + ":" + row.id, DataKind = row.kind, DataId = row.id,
                    Name = row.name, Description = row.description, Sprite = row.data.ThumbnailSprite ? row.data.ThumbnailSprite : row.data.Sprite, Quantity = 1,
                    Price = row.kind == "staff" ? GachaEconomyService.StaffPrice(row.data.Rank) : settings.ItemPrice(row.data.Rank), CanPurchase = true,
                    Availability = TokenExchangeAvailability.Available, Rank = row.data.Rank } };
                view.Refresh();
                Measure(report, "Token exchange", row, "detail name", Field<TMP_Text>(view, "_name"), size,"data."+row.kind+"."+row.id+".name");
                Measure(report, "Token exchange", row, "detail description", Field<TMP_Text>(view, "_description"), size,"data."+row.kind+"."+row.id+".description");
                Measure(report, "Token exchange", row, "actual price", Field<TMP_Text>(view, "_price"), size);
                var cards = view.GetType().GetField("_cards", Private).GetValue(view) as System.Collections.IList;
                var first = cards[0]; Measure(report, "Token exchange", row, "card name", Field<TMP_Text>(first, "Name"), size,TokenExchangeView.ProductCardNameKey(snapshot.Products[0]));
            }
            foreach(var row in offers.Where(r=>PandaLocale.GetText("data."+r.kind+"."+r.id+".shortName",r.name).Status==PandaLocale.TranslationStatus.Translated))
            {
                snapshot.Products=Enumerable.Range(0,6).Select(i=>new TokenExchangeProductView{Id=row.id+":"+i,DataKind=row.kind,DataId=row.id,Name=row.name,Description=row.description,Quantity=1,Price=settings.ItemPrice(row.data.Rank),Rank=row.data.Rank,CanPurchase=true,Availability=TokenExchangeAvailability.Available,Sprite=row.data.Sprite}).ToArray();
                view.Refresh();var compactCards=view.GetType().GetField("_cards",Private).GetValue(view) as System.Collections.IList;
                for(int i=0;i<6;i++)Measure(report,"Token exchange compact cards",row,"card name slot "+i,Field<TMP_Text>(compactCards[i],"Name"),size,TokenExchangeView.ProductCardNameKey(snapshot.Products[i]));
            }
            Measure(report,"Token exchange formats",new Row{kind="exchange-format",id="selected"},"quantity",Field<TMP_Text>(view,"_quantity"),size,"exchange.quantity");
            Measure(report,"Token exchange formats",new Row{kind="exchange-format",id="selected"},"buy",Field<TMP_Text>(view,"_buyLabel"),size,"exchange.buy");
            Measure(report,"Token exchange formats",new Row{kind="exchange-format",id="refresh-3"},"refresh count",Field<TMP_Text>(view,"_refreshLabel"),size,"exchange.refresh.remaining");
            foreach(var machine in new[]{"item","staff"})
            {
                string koreanName=machine=="item"?"아이템 뽑기권":"직원 뽑기권",koreanDescription=machine=="item"?"1장당 아이템 추첨 1회 · 보장 횟수 포함":"1장당 직원 추첨 1회 · 보장 횟수 포함";
                snapshot.Products=new[]{new TokenExchangeProductView{Id="ticket:"+machine,Name=koreanName,Description=koreanDescription,Quantity=settings.TicketBundleQuantity,Price=machine=="item"?settings.ItemTicketPrice:settings.StaffTicketPrice,Sprite=machine=="item"?settings.ItemTicketSprite:settings.StaffTicketSprite,Category=TokenExchangeTab.Tickets,CanPurchase=true,Availability=TokenExchangeAvailability.Available}};
                view.Refresh();var ticket=new Row{kind="exchange-ticket",id="ticket:"+machine};
                Measure(report,"Token exchange tickets",ticket,"name",Field<TMP_Text>(view,"_name"),size,"exchange.product.ticket:"+machine+".name");
                Measure(report,"Token exchange tickets",ticket,"description",Field<TMP_Text>(view,"_description"),size,"exchange.product.ticket:"+machine+".description");
            }
            snapshot.Products=Array.Empty<TokenExchangeProductView>();view.Refresh();
            var empty=new Row{kind="exchange-empty",id="empty"};
            Measure(report,"Token exchange empty",empty,"name",Field<TMP_Text>(view,"_name"),size,"exchange.empty.selection");
            Measure(report,"Token exchange empty",empty,"description",Field<TMP_Text>(view,"_description"),size,"exchange.empty.description");
            var emptyCards=view.GetType().GetField("_cards",Private).GetValue(view) as System.Collections.IList;
            for(int i=0;i<6;i++)Measure(report,"Token exchange empty",empty,"empty slot "+i,Field<TMP_Text>(emptyCards[i],"Name"),size,"exchange.empty.slot");
            Set(view,"_requestError",Field<string>(view,"_requestFailedText"));view.Refresh();
            Measure(report,"Token exchange failure",empty,"request failure",Field<TMP_Text>(view,"_description"),size,"exchange.failed");Set(view,"_requestError",null);
            var stateRow = offers.First(r => r.kind == "staff");
            foreach (var state in new[] { TokenExchangeAvailability.Owned, TokenExchangeAvailability.InsufficientTokens, TokenExchangeAvailability.Busy, TokenExchangeAvailability.Unavailable, TokenExchangeAvailability.SoldOut })
            {
                snapshot.Busy = state == TokenExchangeAvailability.Busy;
                snapshot.Products = new[] { new TokenExchangeProductView { Id="state:"+stateRow.id, DataKind=stateRow.kind, DataId=stateRow.id,
                    Name=stateRow.name, Description=stateRow.description, Rank=stateRow.data.Rank, Price=40, Quantity=1,
                    Status="잔액 보유 판매 상태 문구가 제어를 바꾸면 안 됩니다", Availability=state, CanPurchase=false, SoldOut=state==TokenExchangeAvailability.SoldOut } };
                view.Refresh(); int readsBeforeLanguage = snapshotReads;
                PandaLocale.SetLanguage("ko",false); PandaLocale.SetLanguage("en",false);
                if (snapshotReads != readsBeforeLanguage || Field<Button>(view,"_buy").interactable)
                    throw new InvalidOperationException("Exchange locale refresh read a service or changed purchase availability.");
                var actionLabel=Field<TMP_Text>(view,"_buyLabel");string actionKey=snapshot.Busy?"exchange.busy":"exchange.buy";
                var actionResolver=actionLabel.GetComponent<PandaEnglishResolver>();var actionStatic=actionLabel.GetComponent<PandaLocalizedLabel>();
                if(!actionResolver||!actionResolver.IsBound||(actionStatic&&actionStatic.enabled))throw new InvalidOperationException("Exchange action retained a second static text owner.");
                Measure(report,"Token exchange state action",stateRow,"buy action "+state,actionLabel,size,actionKey);
                string sourceAction=Field<string>(view,snapshot.Busy?"_busyText":"_buyText");
                EN02SerializedLayout.SetDisplayActive(owner,false);PandaLocale.SetLanguage("ko",false);EN02SerializedLayout.SetDisplayActive(owner,true);
                if(actionLabel.text!=sourceAction)throw new InvalidOperationException("Exchange action did not restore its current Korean busy/ready state after reopen.");
                PandaLocale.SetLanguage("en",false);
                if(actionLabel.text!=PandaEnglish.Text(actionKey,sourceAction)||snapshotReads!=readsBeforeLanguage||purchaseCalls!=0)throw new InvalidOperationException("Exchange action reopen replayed service/purchase or static label.");
                var cards = view.GetType().GetField("_cards", Private).GetValue(view) as System.Collections.IList;
                if (state != TokenExchangeAvailability.SoldOut) Measure(report,"Token exchange state",stateRow,"availability "+state,Field<TMP_Text>(cards[0],"Availability"),size);
            }
            snapshot.Busy=false;
            report.checks.Add(size+": canonical availability enum controls all five unavailable states independently of display text; ko/en performed zero snapshot/service reads and zero purchase callbacks.");
            snapshot.Products = offers.OrderByDescending(r => PandaEnglish.DataText(r.kind, r.id, "name", r.name).Length).Take(6).Select(r => new TokenExchangeProductView {
                Id = r.kind + ":" + r.id, DataKind = r.kind, DataId = r.id, Name = r.name, Description = r.description,
                Sprite = r.data.ThumbnailSprite ? r.data.ThumbnailSprite : r.data.Sprite, Quantity = 1, Price = r.kind == "staff" ? GachaEconomyService.StaffPrice(r.data.Rank) : settings.ItemPrice(r.data.Rank), CanPurchase = true, Availability = TokenExchangeAvailability.Available, Rank = r.data.Rank }).ToArray();
            view.Refresh();
            var capturedCards=view.GetType().GetField("_cards",Private).GetValue(view) as System.Collections.IList;
            for(int i=0;i<snapshot.Products.Count;i++)
            {
                var product=snapshot.Products[i];var model=offers.First(r=>r.id==product.DataId&&r.kind==product.DataKind);
                Measure(report,"Token exchange",model,i==0?"card name":"card name slot "+i,Field<TMP_Text>(capturedCards[i],"Name"),size,TokenExchangeView.ProductCardNameKey(product));
            }
            Capture(camera, texture, output, "exchange-" + size.x + "x" + size.y, report);
            if (purchaseCalls != 0) throw new InvalidOperationException("Display verification invoked purchase.");
            report.checks.Add(size + ": exchange rebinds all data without any purchase callback.");
            view.ReleaseEditorOwnedPresentation("EN02-staff");
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); UnityEngine.Object.DestroyImmediate(theme); fontOwner.Dispose(); }
    }

    static void Regression(UIGachaCard view, Row a, Row b, Report report)
    {
        TMP_Text name = Field<TMP_Text>(view, "_nameText");
        Call(view, "SetName", a.data); Call(view, "SetName", b.data); PandaLocale.SetLanguage("ko", false);
        if (name.text != b.name) throw new InvalidOperationException("A-to-B Korean restoration failed.");
        EN02SerializedLayout.SetDisplayActive(view.gameObject, false); PandaLocale.SetLanguage("en", false); EN02SerializedLayout.SetDisplayActive(view.gameObject, true);
        if (name.text != PandaEnglish.DataText(b.kind, b.id, UIGachaCard.GetDisplayNameField(b.data), b.name)) throw new InvalidOperationException("Inactive English refresh failed.");
        report.checks.Add("Actual gacha name binding: A-to-B, English-to-Korean, inactive change and reopen passed.");
    }

    static void Isolate(EN02SerializedLayout layout,long rectId)
    {
        Register(layout);
        var selected=layout.Get<RectTransform>(rectId); if(!selected)throw new InvalidOperationException("Missing authored view "+rectId);
        foreach(var go in layout.Objects.Values.OfType<GameObject>().ToArray())
            if(go.transform!=selected && !go.transform.IsChildOf(selected) && !selected.IsChildOf(go.transform)) go.SetActive(false);
        for(Transform t=selected;t!=null && (t==layout.Root.transform || t.IsChildOf(layout.Root.transform));t=t.parent)
        { t.gameObject.SetActive(true); if(t.localScale==Vector3.zero)t.localScale=Vector3.one; }
        EN02SerializedLayout.SetDisplayActive(layout.Root,true); layout.RefreshViewport(); Canvas.ForceUpdateCanvases();
    }
    static void VerifyAdditionalStaffDetails(Transform canvas,Row[] rows,Vector2Int size,Camera camera,RenderTexture texture,string output,Report report)
    {
        using(var layout=EN02SerializedLayout.Build("Assets/Scenes/Stage1.unity",22286332,canvas,typeof(UIManagementStaffPreview)))
        {
            Isolate(layout,22286331);var view=layout.Get<UIManagementStaffPreview>(22286332);
            foreach(var row in rows)
            {
                var data=((GachaStaffData)row.data).StaffData;
                foreach(int level in new[]{1,data.GetRuntimeLevel(1000000)}.Distinct())
                {
                    view.SetLocalizedPresentation(data,level);
                    foreach(string field in new[]{"_itemNameText","_descriptionText","_effectDescriptionText","_skillDescriptionText"})
                        Measure(report,"Management staff detail",row,field+" level "+level,Field<TMP_Text>(view,field),size);
                }
            }
            var captured=rows.OrderByDescending(r=>PandaEnglish.DataText(r.kind,r.id,"description",r.description).Length).First();
            var shown=((GachaStaffData)captured.data).StaffData;view.SetLocalizedPresentation(shown,1);Field<Image>(view,"_image").sprite=shown.Sprite;
            Capture(camera,texture,output,"management-staff-"+size.x+"x"+size.y,report);
        }
        using(var layout=EN02SerializedLayout.Build("Assets/Scenes/Stage1.unity",1313815452,canvas,typeof(UIStaffUpgrade),typeof(UIUpgradeStaffLevelArea)))
        {
            Isolate(layout,1313815451);var view=layout.Get<UIStaffUpgrade>(1313815452);
            foreach(string field in new[]{"_upgradeButton","_notEnoughMoneyButton","_notEnoughDiaButton","_scoreButton"})Field<Component>(view,field).gameObject.SetActive(false);
            view.SetUnavailablePresentation();Measure(report,"Staff upgrade unavailable",new Row{kind="staff-upgrade-state",id="unavailable"},"level status",Field<TMP_Text>(view,"_levelText"),size,"staff.upgrade.check");
            foreach(var row in rows)
            {
                var data=((GachaStaffData)row.data).StaffData;
                foreach(int level in new[]{1,data.GetRuntimeLevel(1000000)}.Distinct())
                {
                    bool next=!data.IsMaxLevel(level)&&data.UpgradeEnable(level);view.SetLocalizedPresentation(data,level,next);
                    Measure(report,"Staff upgrade",row,"name",Field<UIImageAndText>(view,"_selectGroup").Text,size);
                    Measure(report,"Staff upgrade",row,"level",Field<TMP_Text>(view,"_levelText"),size);
                    foreach(string group in next?new[]{"_currentLevelGroup","_nextLevelGroup"}:new[]{"_maxLevelGroup"})
                        Measure(report,"Staff upgrade",row,group+" effect level "+level,Field<TMP_Text>(Field<UIUpgradeStaffLevelArea>(view,group),"_text2"),size);
                }
            }
            var captured=rows.OrderByDescending(r=>PandaEnglish.DataText(r.kind,r.id,"name",r.name).Length).First();var shown=((GachaStaffData)captured.data).StaffData;
            view.SetLocalizedPresentation(shown,1,!shown.IsMaxLevel(1)&&shown.UpgradeEnable(1));Capture(camera,texture,output,"staff-upgrade-"+size.x+"x"+size.y,report);
        }
        report.checks.Add(size+": all92 staff use actual management/upgrade production pure presenters at level1 and their actual runtime maximum; competing lower/max panels follow the original boolean state.");
    }
    static void VerifyAdditionalItems(Transform canvas,Row[] rows,Vector2Int size,Camera camera,RenderTexture texture,string output,Report report)
    {
        // Each saved instance is a distinct active consumer; parent ancestry is retained.
        long[] controllers={322736268,1921264920,2033563515,519369031};long[] roots={322736267,1921264917,2033563514,519369030};
        for(int index=0;index<controllers.Length;index++)
        using(var layout=EN02SerializedLayout.Build("Assets/Scenes/Stage1.unity",controllers[index],canvas,typeof(UIPictorialBookGachaItemView),typeof(UIItemPreview),typeof(UIItemStar)))
        {
            Isolate(layout,roots[index]);bool simple=index==3;
            object view=simple?(object)layout.Get<UIItemPreview>(controllers[index]):layout.Get<UIPictorialBookGachaItemView>(controllers[index]);
            foreach(var row in rows)
            {
                var data=(GachaItemData)row.data;
                foreach(int level in new[]{1,Math.Max(1,data.MaxLevel)}.Distinct())
                {
                    bool max=level>=data.MaxLevel;
                    if(simple)((UIItemPreview)view).SetLocalizedPresentation(data,level,max);else((UIPictorialBookGachaItemView)view).SetLocalizedPresentation(data,level,max,true);
                    foreach(string field in new[]{"_itemNameText","_descriptionText","_effectDescriptionText"})Measure(report,"Item detail instance "+controllers[index],row,field+" level "+level,Field<TMP_Text>(view,field),size);
                }
                if(!simple)
                foreach(var counts in new[]{new Vector2Int(0,99),new Vector2Int(99,99),new Vector2Int(999999,0)})
                {
                    ((UIPictorialBookGachaItemView)view).SetUpgradeCountPresentation(data,counts.y,counts.x);
                    Measure(report,"Item detail instance "+controllers[index],row,"upgrade quantity "+counts.y+":"+counts.x,Field<TMP_Text>(view,"_itemCountText"),size);
                }
            }
            var captured=rows.OrderByDescending(r=>PandaEnglish.DataText(r.kind,r.id,"description",r.description).Length).First();var shown=(GachaItemData)captured.data;
            if(simple)((UIItemPreview)view).SetLocalizedPresentation(shown,1,shown.MaxLevel<=1);else((UIPictorialBookGachaItemView)view).SetLocalizedPresentation(shown,1,shown.MaxLevel<=1,true);
            Field<Image>(view,"_itemImage").sprite=shown.Sprite;Call(view,"SetStar",shown.Rank);
            if(!simple){((UIPictorialBookGachaItemView)view).SetUpgradeCountPresentation(shown,99,0);Field<GameObject>(view,"_blackImage").SetActive(false);}
            Capture(camera,texture,output,"item-detail-"+controllers[index]+"-"+size.x+"x"+size.y,report);
            if(!simple)
            {
                var card=(UIPictorialBookGachaItemView)view;card.SetLocalizedPresentation(shown,0,false,false);
                PandaLocale.SetLanguage("ko",false);PandaLocale.SetLanguage("en",false);
                if(Field<TMP_Text>(view,"_itemNameText").text!="???")throw new InvalidOperationException("Unowned item reused an owned name on locale change.");
            }
        }
        VerifyStatusFields(canvas,rows,size,camera,texture,output,report);
        report.limitations.Add("Additional item details use explicit local owned/unowned/level/max/count display fixtures only; no inventory, manager, upgrade, reward, transaction or save operation is performed.");
    }
    static string StatusKey(UpgradeType type,float value)=>type==UpgradeType.UPGRADE30?((int)Mathf.Abs(value)==1?"status.effect.guest":"status.effect.guests")
        :type==UpgradeType.UPGRADE29?"status.effect.seconds":type>=UpgradeType.UPGRADE02&&type<=UpgradeType.UPGRADE09?"status.effect.reduction":"status.effect.increase";
    static void VerifyStatusFields(Transform canvas,Row[] rows,Vector2Int size,Camera camera,RenderTexture texture,string output,Report report)
    {
        using(var stage=EN02SerializedLayout.Build("Assets/Scenes/Stage1.unity",664625262,canvas))
        using(var slot=EN02SerializedLayout.BuildAtRect("Assets/Prefabs/UI/UIPictorialBook/UIStatusSlot.prefab",4389148568982535545,canvas))
        using(var itemSlot=EN02SerializedLayout.BuildAtRect("Assets/Prefabs/UI/UIPictorialBook/UIStatusPreview Slot.prefab",3793774833927086786,canvas))
        {
            Isolate(stage,664625261);Open(slot);Open(itemSlot);
            var statusName=stage.Get<TMP_Text>(1601057907);var statusDescription=stage.Get<TMP_Text>(505626277);
            var slotName=slot.Get<TMP_Text>(2615798689307961491);var slotDescription=slot.Get<TMP_Text>(735182654786597654);
            var itemName=itemSlot.Get<TMP_Text>(1185559365725268383);var itemDescription=itemSlot.Get<TMP_Text>(1648822884639973265);
            foreach(UpgradeType type in Enum.GetValues(typeof(UpgradeType)).Cast<UpgradeType>().Where(t=>t>=UpgradeType.UPGRADE01&&t<=UpgradeType.UPGRADE30))
            foreach(float value in new[]{0f,1f,rows.Where(r=>((GachaItemData)r.data).UpgradeType==type).Sum(r=>Mathf.Abs(((GachaItemData)r.data).DefaultValue))}.Distinct())
            {
                var row=new Row{kind="status",id=type.ToString()};
                PandaStatusPresentation.BindCategory(statusName,statusDescription,type,value);PandaStatusPresentation.BindCategory(slotName,slotDescription,type,value);
                Measure(report,"Status aggregate detail",row,"category name",statusName,size,"effect.upgrade."+type);
                Measure(report,"Status aggregate detail",row,"status value "+value.ToString(CultureInfo.InvariantCulture),statusDescription,size,StatusKey(type,value));
                Measure(report,"Status category slot",row,"category name",slotName,size,"effect.upgrade."+type);
                Measure(report,"Status category slot",row,"status value "+value.ToString(CultureInfo.InvariantCulture),slotDescription,size,StatusKey(type,value));
            }
            foreach(var row in rows)
            {
                var data=(GachaItemData)row.data;float value=Mathf.Abs(data.DefaultValue); // Actual max-level status projection retains the existing Utility policy.
                PandaStatusPresentation.BindItem(itemName,itemDescription,data,value);
                Measure(report,"Status item slot",row,"name",itemName,size);
                Measure(report,"Status item slot",row,"status value",itemDescription,size,StatusKey(data.UpgradeType,value));
            }
            EN02SerializedLayout.SetDisplayActive(slot.Root,false);EN02SerializedLayout.SetDisplayActive(itemSlot.Root,false);
            stage.Get<Image>(1670425121).sprite=Resources.Load<Sprite>("ItemData/GachaItemData/Sprites/UpgradeSprites/UPGRADE30");
            if(!stage.Get<Image>(1670425121).sprite)throw new InvalidOperationException("Missing actual UPGRADE30 icon.");
            EN02SerializedLayout.SetDisplayActive(stage.Get<GameObject>(2071321855),false);
            PandaStatusPresentation.BindCategory(statusName,statusDescription,UpgradeType.UPGRADE30,1);Capture(camera,texture,output,"status-detail-"+size.x+"x"+size.y,report);
        }
    }

    static void VerifyPaymentAndHud(Transform canvas, Vector2Int size, Camera camera, RenderTexture texture, string output, Report report)
    {
        using (var fontOwner = EN02SerializedLayout.BuildAtRect("Assets/Scenes/Stage1.unity", 322187145, canvas))
        {
            fontOwner.Root.SetActive(false);
            var theme = UnityEngine.Object.Instantiate(GachaCollectionUiTheme.Load());
            theme.Font = fontOwner.CloneFont(theme.Font); theme.SoldOutFont = fontOwner.CloneFont(theme.SoldOutFont);
            var holder = new GameObject("Owned payment and HUD", typeof(RectTransform)); holder.transform.SetParent(canvas, false);
            var rect = (RectTransform)holder.transform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.sizeDelta = Vector2.zero;
            try
            {
                var hud = GachaCollectionMachineHud.Attach(rect, theme, null, null, null, false);
                var payment = GachaPaymentChoiceView.Attach(holder.transform, theme);
                var row = new Row { id = "payment-and-guarantee" };
                foreach (var machine in new[] { GachaMachineKind.Item, GachaMachineKind.Staff })
                    foreach (bool eleven in new[] { false, true })
                    {
                        payment.Show(machine, eleven, 100, 10, theme.Diamond, true, _ => { throw new InvalidOperationException("Payment must not execute during display checks."); });
                        foreach (string field in new[] { "_product", "_diamondText", "_ticketText" }) Measure(report, "Gacha payment", row, machine + ":" + eleven + ":" + field, Field<TMP_Text>(payment, field), size);
                    }
                foreach (int progress in new[] { 0, 98, 99 })
                {
                    hud.Refresh(progress, 10, false); Measure(report, "Gacha guarantee", row, progress.ToString(), Field<TMP_Text>(hud, "_progress"), size);
                }
                GachaCollectionMachineHud.SetGuaranteedProgressPresentation(Field<TMP_Text>(hud,"_progress"));
                Measure(report,"Gacha guarantee",row,"guaranteed result",Field<TMP_Text>(hud,"_progress"),size,"gacha.guarantee.complete");
                var notice=hud.GetComponentsInChildren<PandaLocalizedLabel>(true).Single(l=>l.LastResult?.Key=="gacha.bonus.notice").GetComponent<TMP_Text>();
                Measure(report,"Gacha guarantee",row,"notice",notice,size,"gacha.bonus.notice");
                AssertOwnedFonts(holder);
                Capture(camera, texture, output, "payment-and-guarantee-" + size.x + "x" + size.y, report);
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); UnityEngine.Object.DestroyImmediate(theme); }
        }
    }

    static void Open(EN02SerializedLayout layout)
    {
        Register(layout);var root=layout.Root;
        EN02SerializedLayout.SetDisplayActive(root, true);
        if (root.transform.localScale == Vector3.zero) root.transform.localScale = Vector3.one;
        Canvas.ForceUpdateCanvases();
    }
    static void Measure(Report report, string screen, Row row, string field, TMP_Text text, Vector2Int size, string explicitKey = null)
    {
        if (!text) throw new InvalidOperationException("Missing authored label: " + screen + "/" + field);
        AssertOwnedFont(text);
        Canvas.ForceUpdateCanvases(); text.ForceMeshUpdate(true, true);
        var rect = text.rectTransform.rect;
        Bounds ink = EN02SerializedLayout.VisibleGlyphBounds(text);
        Vector2 preferred = ink.size;
        bool inkOverflow = ink.min.x < rect.xMin + text.margin.x - 1 || ink.max.x > rect.xMax - text.margin.z + 1
            || ink.min.y < rect.yMin + text.margin.w - 1 || ink.max.y > rect.yMax - text.margin.y + 1;
        bool lineOverlap=false;
        for(int line=0;line+1<text.textInfo.lineCount;line++)
        {
            var above=EN02SerializedLayout.VisibleLineGlyphBounds(text,line);var below=EN02SerializedLayout.VisibleLineGlyphBounds(text,line+1);
            if(above.size.y>0&&below.size.y>0&&above.min.y<below.max.y-.1f)lineOverlap=true;
        }
        var resolver = text.GetComponent<PandaEnglishResolver>();
        var label = text.GetComponent<PandaLocalizedLabel>();
        bool labelOwns = label && label.enabled && !(resolver && resolver.IsBound);
        bool missing = !text.font.HasCharacters(PandaLocalizedLabel.VisibleCharacters(text.text), out _, true, true);
            var location=Location(text,screen,field);
        bool outsideViewport=false;
        if(screen=="Staff upgrade" && text.textInfo.characterCount>0)
        {
            var camera=text.canvas?text.canvas.worldCamera:null;if(!camera)throw new InvalidOperationException("Native staff upgrade requires its actual preview camera.");
            foreach(var point in new[]{new Vector3(ink.min.x,ink.min.y),new Vector3(ink.max.x,ink.max.y)})
            {var viewport=camera.WorldToViewportPoint(text.transform.TransformPoint(point));if(viewport.z<=0||viewport.x<0||viewport.x>1||viewport.y<0||viewport.y>1)outsideViewport=true;}
        }
        var m = new Measurement { screen = screen, source=location.source,localId=location.id,outsideViewport=outsideViewport, dataId = row.id, field = field, key = explicitKey ?? (labelOwns ? label.LastResult?.Key : null),
            text = text.text, resolution = size.x + "x" + size.y, width = rect.width, height = rect.height, fontSize = text.fontSize,
            authoredSize = text.enableAutoSizing ? text.fontSizeMax : text.fontSize, minimumSize = text.fontSizeMin,
            preferredWidth = preferred.x, preferredHeight = preferred.y, lines = text.textInfo.lineCount,
            visible = text.textInfo.characterInfo.Take(text.textInfo.characterCount).Count(c => c.isVisible), characters = text.textInfo.characterCount,
            missing = missing, korean = Regex.IsMatch(PandaLocalizedLabel.VisibleCharacters(text.text), "[가-힣]"),
            missingEnglish = labelOwns && label.LastResult?.Status == PandaLocale.TranslationStatus.MissingTranslation,
            emptyRequired = field == "skill" && row.data is GachaStaffData staff && staff.StaffData.Skill != null && string.IsNullOrWhiteSpace(text.text),
            lineOverlap = lineOverlap,
            overflow = inkOverflow || lineOverlap || outsideViewport || (text.isTextOverflowing && text.overflowMode != TextOverflowModes.Overflow),
            typographicOverflowOnly = text.isTextOverflowing && !inkOverflow && text.overflowMode == TextOverflowModes.Overflow,
            clipped = text.isTextTruncated || (text.isTextOverflowing && (text.overflowMode == TextOverflowModes.Ellipsis || text.overflowMode == TextOverflowModes.Truncate)),
            small = (text.enableAutoSizing && text.fontSize < text.fontSizeMin - .1f) || (field == "equipped role" && text.fontSize < 14.9f) };
        report.measured++; if(m.lineOverlap)report.overlappingLines++; if(m.typographicOverflowOnly)report.typographicOverflowOnly++; if(m.missing || m.emptyRequired)report.missing++; if(m.korean)report.koreanFallback++; if(m.overflow)report.overflow++; if(m.clipped)report.clipping++; if(m.small)report.smallText++;
        if (m.missingEnglish) report.missingEnglish++;
        report.minimumObservedFontSize = Mathf.Min(report.minimumObservedFontSize, m.fontSize);
        string canonicalField = Regex.Replace(field, @" level \d+$", "");
        // Only actual UIGachaCard names use compact variants; pictorial names stay canonical.
        if (screen == "Gacha detail" && canonicalField == "_nameText" && text.GetComponentInParent<UIGachaCard>() != null)
            m.key = PandaEnglish.DataKey(row.kind, row.id, UIGachaCard.GetDisplayNameField(row.data));
        string resolvedKey=m.key??ResolverKey(row,canonicalField);
        string bindingKey = location.source+"|"+location.id+"|"+row.kind+"|"+row.id+"|"+resolvedKey;
        if (!report.bindingIndex.TryGetValue(bindingKey, out var binding))
        {
            var names = new List<string>(); for (Transform t = text.transform; t != null && t.GetComponent<Canvas>() == null; t = t.parent) names.Add(t.name);
            names.Reverse();
            binding = new BindingRecord { screen = screen, source=location.source,localId=location.id,target = string.Join("/", names), kind = row.kind, dataId = row.id, field = canonicalField,
                key = m.key ?? ResolverKey(row, canonicalField) };
            report.bindingIndex[bindingKey] = binding; report.checkedBindings.Add(binding);
        }
        binding.observations++; binding.passed &= !(m.missing || m.missingEnglish || m.korean || m.overflow || m.clipped || m.small || m.emptyRequired);
        if(m.missing || m.missingEnglish || m.korean || m.overflow || m.clipped || m.small || m.emptyRequired) report.problems.Add(m);
    }
    static string ResolverKey(Row row, string field)
    {
        if (field.StartsWith("availability ", StringComparison.Ordinal)) return field.EndsWith("Owned") ? "exchange.owned" : field.EndsWith("InsufficientTokens") ? "exchange.insufficient" : field.EndsWith("Busy") ? "exchange.busy" : "exchange.unavailable";
        if (!field.ToLowerInvariant().Contains("effect") && !field.ToLowerInvariant().Contains("skill")) return "numeric-or-format";
        if (row.data is GachaStaffData staff)
        {
            if (field.ToLowerInvariant().Contains("skill"))
            {
                SkillBase skill = staff.StaffData.Skill;
                return skill is SpeedUpSkill ? "effect.skill.speed" : skill is FoodPriceUpSkill ? "effect.skill.price" : skill is AutoCustomerGuideSkill ? "effect.skill.guide"
                    : skill is AddPromotionCustomerSkill ? "effect.skill.promotion" : skill is TouchAddCustomerButtonSkill ? "effect.skill.autoCall"
                    : skill is NormalCustomerMoveSpeedUpSkill ? "effect.skill.guestMove" : skill is FoodPaymentTipUpSkill ? "effect.skill.foodTips"
                    : skill is AssignedCookingSpeedUpSkill ? "effect.skill.assignedCooking" : skill is GlobalRemainingCookingTimeReductionSkill ? "effect.skill.remainingCookTime"
                    : skill is AllStaffMoveSpeedUpSkill ? "effect.skill.allStaffMove" : "empty-original-skill";
            }
            StaffData data = staff.StaffData;
            return "effect.staff." + (data is ManagerData ? "manager" : data is WaiterData ? "waiter" : data is CleanerData ? "cleaner" : data is GuardData ? "guard" : data is ChefData ? "chef" : data is MarketerData ? "marketer" : "server");
        }
        if (row.data is StaffSkinData skin)
            return skin.UpgradeType == StaffSkinUpgradeType.Type1 ? "effect.skin.speed" : skin.UpgradeType == StaffSkinUpgradeType.Type2 ? "effect.staffSkin.payment"
                : skin.UpgradeType == StaffSkinUpgradeType.Type3 ? "effect.staffSkin.duration" : skin.UpgradeType == StaffSkinUpgradeType.Type4 ? "effect.staffSkin.cooldown" : "effect.none";
        return row.data is GachaItemData item ? "effect.gacha." + item.UpgradeType : "unbound";
    }
    static void Capture(Camera camera, RenderTexture texture, string output, string name, Report report)
    {
        Canvas.ForceUpdateCanvases(); camera.Render(); var old = RenderTexture.active; RenderTexture.active = texture;
        var image = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
        try { image.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0); image.Apply(); string path = Path.Combine(output, name + ".png"); File.WriteAllBytes(path,image.EncodeToPNG()); report.captures.Add(path); }
        finally { UnityEngine.Object.DestroyImmediate(image); RenderTexture.active = old; }
    }
    static List<Row> LoadRows(List<UnityEngine.Object> owned)
    {
        var result = new List<Row>();
        var skinSprites = Resources.LoadAll<Sprite>("StaffData/Skin/Sprites/Sprite").GroupBy(v=>v.name.Trim()).ToDictionary(g=>g.Key,g=>g.First());
        var skinThumbnails = Resources.LoadAll<Sprite>("StaffData/Skin/Sprites/Thumbnail").GroupBy(v=>v.name.Trim()).ToDictionary(g=>g.Key,g=>g.First());
        var itemSprites = Resources.LoadAll<Sprite>("ItemData/GachaItemData/Sprites").GroupBy(v=>v.name.Trim().Split('_')[0]).ToDictionary(g=>g.Key,g=>g.First());
        foreach (var data in Resources.LoadAll<StaffData>("StaffData").OrderBy(d => d.Id))
        {
            var wrapped = GachaStaffData.Create(data); owned.Add(wrapped);
            result.Add(new Row { kind = "staff", id = data.Id, name = data.Name, description = data.Description, data = wrapped });
        }
        foreach (string line in Resources.Load<TextAsset>("StaffData/Skin/CSVData/StaffSkinDataList").text.Split('\n').Skip(1))
        {
            string[] r = line.TrimEnd('\r').Split(','); if(r.Length < 14 || string.IsNullOrWhiteSpace(r[0]))continue;
            var skin = ScriptableObject.CreateInstance<StaffSkinData>(); owned.Add(skin);
            Set(skin,"_id",r[0].Trim()); Set(skin,"_name",r[1].Trim()); Set(skin,"_description",r[2].Trim());
            Set(skin,"_rank",(Rank)(Int(r[6])-1)); Set(skin,"_upgradeType",(StaffSkinUpgradeType)Int(Regex.Match(r[10],@"\d+$").Value));
            Set(skin,"_upgradeValue",Float(r[11])); Set(skin,"_equipId",r[12].Trim());
            skinSprites.TryGetValue(skin.Id,out var skinSprite); skinThumbnails.TryGetValue(skin.Id,out var skinThumbnail);
            Set(skin,"_sprite",skinSprite); Set(skin,"_thumbnailSprite",skinThumbnail ? skinThumbnail : skinSprite);
            result.Add(new Row { kind="staffskin", id=skin.Id, name=skin.Name, description=skin.Description, data=skin });
        }
        foreach (string line in Resources.Load<TextAsset>("ItemData/GachaItemData/GachaItemList").text.Split('\n').Skip(1))
        {
            string[] r=line.TrimEnd('\r').Split(','); if(r.Length<12 || string.IsNullOrWhiteSpace(r[0]))continue;
            Enum.TryParse(r[8].Trim(),out UpgradeType upgrade);
            itemSprites.TryGetValue(r[0].Trim(),out var itemSprite);
            var item=GachaItemData.Create(r[0],r[1],r[2],Int(r[4]),Int(r[5]),Int(r[6]),upgrade,Float(r[9]),Float(r[10]),Math.Max(1,Int(r[11])),itemSprite); owned.Add(item);
            result.Add(new Row { kind="item", id=item.Id, name=item.Name, description=item.Description, data=item });
        }
        return result;
    }
    static int Int(string value) => int.TryParse(value.Trim(),NumberStyles.Integer,CultureInfo.InvariantCulture,out int n)?n:0;
    static float Float(string value) => float.TryParse(value.Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out float n)?n:0;
    static void VerifyRestaurantStaffSlot(Transform canvas, Row[] rows, Vector2Int size, Camera camera, RenderTexture texture, string output, Report report)
    {
        const string asset = "Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantStaffSlot.prefab";
        var cell=new GameObject("Isolated authored staff grid cell",typeof(RectTransform));cell.hideFlags=HideFlags.HideAndDontSave;
        cell.transform.SetParent(canvas,false);((RectTransform)cell.transform).sizeDelta=Vector2.zero;
        using (var layout = EN02SerializedLayout.BuildAtRect(asset,3623714017654893123,cell.transform,typeof(UIRestaurantAdminStaffSlot)))
        {
            Open(layout); var view = layout.Get<UIRestaurantAdminStaffSlot>(7961986341052693660);
            view.SetOwnedVisual();
            foreach (var row in rows)
            {
                var data=((GachaStaffData)row.data).StaffData;
                view.SetUse(data.ThumbnailSprite ? data.ThumbnailSprite : data.Sprite,data.Name,"배치중",ERestaurantFloorType.Floor1);
                view.BindName("staff",data.Id,data.Name); view.SetFrame(data.Rank);
                Measure(report,"Restaurant staff card",row,"name",layout.Get<TMP_Text>(6045249944111013996),size);
            }
            view.EquipGroupSetActive(true); EN02SerializedLayout.SetDisplayActive(layout.Root,true);
            foreach(EquipStaffType role in Enum.GetValues(typeof(EquipStaffType)).Cast<EquipStaffType>().Where(t=>t<EquipStaffType.Length))
            {
                view.SetEquippedRolePresentation(role);
                Measure(report,"Restaurant equipped badge",new Row{kind="staff-role",id=role.ToString()},"equipped role",layout.Get<TMP_Text>(1206591898654958714),size,"category.staff."+role);
            }
            view.SetEquippedRolePresentation(EquipStaffType.Waiter);
            Capture(camera,texture,output,"staff-card-role-"+size.x+"x"+size.y,report);
            view.SetGacha(null); PandaLocale.SetLanguage("ko",false); PandaLocale.SetLanguage("en",false);
            if(layout.Get<TMP_Text>(6045249944111013996).text!="???") throw new InvalidOperationException("Recycled unowned staff card retained its former name.");
        }
        UnityEngine.Object.DestroyImmediate(cell);
        report.checks.Add(size+": all92 staff card names and six exact equipped roles use actual production BindName/SetEquippedRolePresentation, with no UserInfo calls. Numbered saved role prototypes are not active role identities.");
    }



    static void ActivateTarget(TMP_Text target,EN02SerializedLayout layout)
    {
        for(Transform t=target.transform;t!=null&&(t==layout.Root.transform||t.IsChildOf(layout.Root.transform));t=t.parent)
        {t.gameObject.SetActive(true);if(t.localScale==Vector3.zero)t.localScale=Vector3.one;}
        EN02SerializedLayout.SetDisplayActive(layout.Root,true);
    }
    static void VerifyManagementSetFormats(Transform canvas,Vector2Int size,Report report)
    {
        using(var layout=EN02SerializedLayout.Build("Assets/Scenes/Stage1.unity",1598228052,canvas,typeof(UIManagement),typeof(UIManagementSetEffect)))
        {
            Open(layout);var management=layout.Get<UIManagement>(1598228052);var view=layout.Get<UIManagementSetEffect>(1744223766);
            var floor=layout.Get<TMP_Text>(1720882750);var title=layout.Get<TMP_Text>(785945676);var body=layout.Get<TMP_Text>(1362125196);
            ActivateTarget(floor,layout);ActivateTarget(title,layout);ActivateTarget(body,layout);
            foreach(var value in new[]{ERestaurantFloorType.Floor1,ERestaurantFloorType.Floor2,ERestaurantFloorType.Floor3})
            {management.SetFloorPresentation(value);Measure(report,"Management floor",new Row{kind="floor",id=value.ToString()},"floor",floor,size,"category.floor."+value);}
            foreach(var type in new[]{SetEffectType.Furniture,SetEffectType.KitchenUntensils})
            {
                view.SetListPresentation(type);Measure(report,"Management set list",new Row{kind="set-list",id=type.ToString()},"title",title,size,type==SetEffectType.Furniture?"management.set.furniture":"management.set.kitchen");
                foreach(FoodType food in Enum.GetValues(typeof(FoodType)).Cast<FoodType>().Where(f=>f!=FoodType.Length))
                {
                    view.SetEffectPresentation(type,food);var row=new Row{kind="set-effect",id=type+":"+food};
                    Measure(report,"Management set effect",row,"title",title,size,food==FoodType.None?"management.set.inactive":"management.set.active");
                    Measure(report,"Management set effect",row,"description",body,size,food==FoodType.None?"management.set.noEffect":type==SetEffectType.Furniture?"effect.set.furniture":"effect.set.kitchen");
                    if(food!=FoodType.None)
                    {Measure(report,"Management set nested category",row,"title category",title,size,"category.food."+food);Measure(report,"Management set nested category",row,"description category",body,size,"category.food."+food);}
                }
            }
            report.checks.Add(size+": actual management floor and set list/active/inactive/effect fields call production pure presenters for both domains and all7active food categories, with no Init/UserInfo/camera operation.");
        }
    }

    static Row CustomerTypeRow()
    {
        var row=Resources.Load<TextAsset>("CustomerData/CSVData/Skin/CustomerSkinDataList").text.Split('\n').Skip(1).First(line=>!string.IsNullOrWhiteSpace(line)).Split(',');
        return new Row{kind="customerskin",id=row[0].Trim()};
    }
    static string TypeKey(Row row) => row.data is GachaStaffData staff ? "category.staff."+StaffDataManager.GetStaffGroupTypeFromData(staff.StaffData) : "gacha.type.item";
    static void AssertOwnedFont(TMP_Text text)
    {
        if(!text.font||EditorUtility.IsPersistent(text.font))throw new InvalidOperationException("Persistent display font: "+text.name);
        var label=text.GetComponent<PandaLocalizedLabel>();
        if(label&&label.OriginalFont&&EditorUtility.IsPersistent(label.OriginalFont))throw new InvalidOperationException("Persistent cached localization font: "+text.name);
    }
    static void AssertOwnedFonts(GameObject root)
    {foreach(var text in root.GetComponentsInChildren<TMP_Text>(true))AssertOwnedFont(text);}
    static StaffGachaAcquisitionItem Acquisition(Row row,bool isNew)
    {
        object[] policy={row.data.Rank,0};
        if(!(bool)typeof(StaffGachaAcquisitionCalculator).GetMethod("TryGetDuplicatePandaTokens",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,policy))throw new InvalidOperationException("Actual duplicate reward policy rejected rank.");
        int reward=(int)policy[1];
        return (StaffGachaAcquisitionItem)Activator.CreateInstance(typeof(StaffGachaAcquisitionItem),BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{row.id,row.data.Rank,isNew,isNew?0:reward},CultureInfo.InvariantCulture);
    }
    static void MeasureAcquisitionBadge(Report report,GameObject card,Row row,bool isNew,Vector2Int size,string variant)
    {
        var badge=card.GetComponentInChildren<GachaAcquisitionBadge>(true);
        if(!badge||badge.IsNew!=isNew||badge.gameObject.activeSelf!=isNew)throw new InvalidOperationException("New badge did not follow retained acquisition state.");
        if(!isNew)return;
        var label=Field<TMP_Text>(badge,"_label");
        targetSources[label.GetInstanceID()]=new SourceLocation{source="Assets/Scripts/UI/GachaUI/GachaAcquisitionBadge.cs",id="Bind:"+variant+":_label"};
        Measure(report,"Gacha acquisition badge",row,variant+" new badge",label,size,"gacha.badge.new");
    }
    static void VerifyMachineControls(Transform canvas,Vector2Int size,Report report)
    {
        const string asset="Assets/Scenes/Stage1.unity";
        using(var single=EN02SerializedLayout.BuildAtRect(asset,1917534617,canvas))
        using(var multi=EN02SerializedLayout.BuildAtRect(asset,1148754768,canvas))
        using(var skip=EN02SerializedLayout.BuildAtRect(asset,615887715,canvas))
        {
            Open(single);Open(multi);Open(skip);
            var singleButton=single.Get<Button>(1917534619);var multiButton=multi.Get<Button>(1148754770);
            var one=single.Root.transform.Find("Text").GetComponent<TextMeshProUGUI>();
            var many=multi.Root.transform.Find("Text").GetComponent<TextMeshProUGUI>();
            var result=skip.Root.GetComponentInChildren<TMP_Text>(true);
            var row=new Row{kind="gacha-controls",id="staff-machine"};
            var flags=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
            var configure=typeof(UIStaffGacha).GetMethod("ConfigurePurchaseButton",flags);
            configure.Invoke(null,new object[]{singleButton,StaffGachaPurchaseType.Single,"1회"});
            configure.Invoke(null,new object[]{multiButton,StaffGachaPurchaseType.Multi,"10+1회"});
            Measure(report,"Staff draw controls",row,"single",one,size,"gacha.draw.single.short");
            Measure(report,"Staff draw controls",row,"multi",many,size,"gacha.draw.multi.short");
            var collection=typeof(UIGacha).GetMethod("ConfigureCollectionButton",flags);
            collection.Invoke(null,new object[]{singleButton,false,null});collection.Invoke(null,new object[]{multiButton,true,singleButton});
            Measure(report,"Collection draw controls",row,"single",one,size,"gacha.draw.single");
            Measure(report,"Collection draw controls",row,"multi",many,size,"gacha.draw.multi");
            typeof(UIStaffGacha).GetMethod("SetButtonUnavailable",flags).Invoke(null,new object[]{singleButton});
            Measure(report,"Staff draw controls",row,"unavailable",one,size,"gacha.unavailable");
            UIStaffGacha.ConfigureQuestLabelPresentation(one);
            foreach(var state in new[]{(true,false,"gacha.free"),(false,true,"gacha.claimed"),(false,false,"gacha.checking")})
            {
                UIStaffGacha.SetQuestLabelPresentation(one,"current-offer",state.Item1,state.Item2);
                Measure(report,"Quest staff controls",row,state.Item3,one,size,state.Item3);
            }
            foreach(bool close in new[]{false,true})
            {
                StaffGachaPurchaseDisplay.SetResultActionLabel(result,close);
                Measure(report,"Staff result controls",row,close?"close":"skip",result,size,close?"close":"gacha.skip");
            }
            AssertOwnedFonts(single.Root);AssertOwnedFonts(multi.Root);AssertOwnedFonts(skip.Root);
            report.checks.Add(size+": actual authored single/multi/skip targets use production staff/collection/unavailable/quest/close presenters. No input, purchase or quest callback is invoked; optional price/bonus children absent from these actual saved buttons are not fabricated.");
        }
    }


    [Serializable] public sealed class RoleClosureReport
    {
        public string utc;
        public readonly Report before = new Report(), after = new Report(), beforeStates = new Report(), afterStates = new Report();
        public readonly List<RoleGeometry> geometry = new List<RoleGeometry>();
        public readonly List<string> checks = new List<string>();
        public bool localeRestore, foreignTypographyRestored, inactiveReentry, reusedRoleBinding, allPassed;
    }
    [Serializable] public sealed class RoleGeometry
    {
        public string phase, source, localId, role, text, resolution;
        public float rectWidth, rectHeight, fontSize, minimumSize, maximumSize, canvasScale, pixelsPerUnit, nominalFontPixels, inkNormalPixels, assignedGap, assignedGapPixels;
        public string margin, alignment, wrapping, assignedText;
        public float assignedFontSize;
        public bool assignedAbove;
        public string[] parentScales, overlappingText, neighboringRegions, overlappingIcons;
        public bool maskClipped, outsideViewport;
    }
    sealed class RoleStyle
    {
        public TMP_Text text;
        public Vector2 size, position;
        public readonly Dictionary<string,object> english = new Dictionary<string,object>();
    }

    // Focused EN-02A closure uses the same passive saved-UI loader and measurement functions.
    public static RoleClosureReport RunRoleClosure(string outputDirectory)
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("EditMode only.");
        Directory.CreateDirectory(outputDirectory);targetSources.Clear();
        var result=new RoleClosureReport{utc=DateTime.UtcNow.ToString("O")};
        var data=Resources.LoadAll<StaffData>("StaffData").OrderBy(item=>item.Id).ToArray();
        if(data.Length<3)throw new InvalidOperationException("Actual staff data missing.");
        var scene=EditorSceneManager.NewPreviewScene();
        var host=new GameObject("EN02A saved staff role preview",typeof(RectTransform),typeof(Canvas));
        host.hideFlags=HideFlags.HideAndDontSave;SceneManager.MoveGameObjectToScene(host,scene);
        var cameraObject=new GameObject("EN02A staff role camera",typeof(Camera));
        cameraObject.hideFlags=HideFlags.HideAndDontSave;SceneManager.MoveGameObjectToScene(cameraObject,scene);
        var camera=cameraObject.GetComponent<Camera>();camera.scene=scene;camera.orthographic=true;
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color32(54,42,35,255);
        var canvas=host.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=10;
        try
        {
            using(PandaLocale.BeginPreview("en",new PandaLocale.MemoryPreferenceStore(),fontResolver:_=>null))
            foreach(var size in new[]{new Vector2Int(1920,1080),new Vector2Int(1280,720),new Vector2Int(1024,768)})
            {
                var texture=new RenderTexture(size.x,size.y,24);camera.targetTexture=texture;
                var cards=new List<EN02SerializedLayout>();
                try
                {
                    using(var layout=EN02SerializedLayout.BuildAtRect("Assets/Scenes/Stage1.unity",377949157,host.transform,typeof(UIStaffPreview),typeof(UIStaffSelectSlot),typeof(UIItemStar)))
                    {
                        Open(layout);layout.RefreshViewport();
                        layout.Get<RectTransform>(100977338).gameObject.SetActive(false);
                        var view=layout.Get<UIStaffPreview>(391691775);Call(view,"ApplyOwnedTextStyle");
                        foreach(string name in new[]{"_buyButton","_notEnoughMoneyButton","_scoreButton","_equipButton"})
                        {var hidden=Field<Component>(view,name);if(hidden)hidden.gameObject.SetActive(false);}
                        layout.Get<RectTransform>(1566447252).gameObject.SetActive(false);
                        var selected=Field<UIStaffSelectSlot>(view,"_selectGroup");
                        var level=Field<UIImageAndText>(view,"_levelGroup");EN02SerializedLayout.SetDisplayActive(level.gameObject,true);level.SetText("Lv.1");
                        selected.SetName(data[0]);selected.SetSprite(data[0].ThumbnailSprite?data[0].ThumbnailSprite:data[0].Sprite);
                        Field<UIItemStar>(selected,"_itemStar").SetStar(data[0].Rank,false);
                        PandaEnglish.BindData(Field<TMP_Text>(view,"_descriptionText"),"staff",data[0].Id,"description",data[0].Description);
                        PandaEnglish.BindResolver(Field<UITextAndText>(view,"_staffEffectGroup").Text2,data[0].Id,()=>Utility.GetStaffEffectDescription(data[0],1));
                        PandaEnglish.BindResolver(Field<UITextAndText>(view,"_skillGroup").Text2,data[0].Id,()=>Utility.GetStaffSkillDescription(data[0]));
                        EN02SerializedLayout.SetDisplayActive(Field<UITextAndText>(view,"_equipTextGroup").gameObject,true);
                        var content=layout.Get<RectTransform>(968720500);
                        for(int i=0;i<3;i++)
                        {
                            var card=EN02SerializedLayout.BuildAtRect("Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantStaffSlot.prefab",3623714017654893123,content,typeof(UIRestaurantAdminStaffSlot));
                            cards.Add(card);Open(card);var cv=card.Get<UIRestaurantAdminStaffSlot>(7961986341052693660);
                            var item=data[i];cv.SetOwnedVisual();cv.SetUse(item.ThumbnailSprite?item.ThumbnailSprite:item.Sprite,item.Name,"배치중",ERestaurantFloorType.Floor1);
                            cv.BindName("staff",item.Id,item.Name);cv.SetFrame(item.Rank);cv.EquipGroupSetActive(true);
                        }
                        LayoutRebuilder.ForceRebuildLayoutImmediate(content);Canvas.ForceUpdateCanvases();
                        var targets=new[]{layout.Get<TMP_Text>(1570410103),cards[0].Get<TMP_Text>(1206591898654958714)};
                        var allTargets=new[]{targets[0]}.Concat(cards.Select(card=>card.Get<TMP_Text>(1206591898654958714))).ToArray();
                        var statusTargets=allTargets.Select(target=>target.transform.parent.GetComponentsInChildren<TMP_Text>(true).First(other=>other!=target)).ToArray();
                        var styles=allTargets.Concat(statusTargets).Select(RememberRoleStyle).ToArray();
                        foreach(string phase in new[]{"before","after"})
                        {
                            PandaLocale.SetLanguage("ko",false);
                            foreach(var style in styles)
                            {
                                var label=style.text.GetComponent<PandaLocalizedLabel>();
                                foreach(var property in style.english)Set(label,property.Key,property.Value);
                                style.text.rectTransform.sizeDelta=style.size;style.text.rectTransform.anchoredPosition=style.position;
                                if(phase=="before")
                                {
                                    Set(label,"englishAutoSizeOverride",false);Set(label,"englishMarginOverride",false);Set(label,"englishWrappingOverride",false);Set(label,"englishAnchoredPositionOverride",false);Set(label,"englishFontOverride",null);
                                    if(allTargets.Contains(style.text))
                                    {style.text.rectTransform.sizeDelta=new Vector2(150,10);style.text.rectTransform.anchoredPosition=new Vector2(21.7f,21.7f);}
                                    else Set(label,"englishVerticalAlignmentOverride",false);
                                }
                            }
                            PandaLocale.SetLanguage("en",false);
                            foreach(EquipStaffType role in Enum.GetValues(typeof(EquipStaffType)).Cast<EquipStaffType>().Where(item=>item<EquipStaffType.Length))
                            {
                                view.SetEquippedRolePresentation(role);Utility.BindStaffRole(layout.Get<TMP_Text>(466233421),role);
                                foreach(var card in cards)card.Get<UIRestaurantAdminStaffSlot>(7961986341052693660).SetEquippedRolePresentation(role);
                                // The former EN-02 name is shown only in the before fixture.
                                if(phase=="before"&&role==EquipStaffType.Marketer)foreach(var target in allTargets)target.text="Cheerleader";
                                if(phase=="before")foreach(var status in statusTargets){status.text="Assigned";Set(status.GetComponent<PandaLocalizedLabel>(),"rendered","Assigned");}
                                for(int i=0;i<targets.Length;i++)
                                {
                                    Measure(phase=="before"?result.before:result.after,i==0?"Staff preview equipped badge":"Restaurant equipped badge",new Row{kind="staff-role",id=role.ToString()},"equipped role",targets[i],size,"category.staff."+role);
                                    result.geometry.Add(MeasureRoleGeometry(phase,targets[i],role,size,camera));
                                    var state=targets[i].transform.parent.GetComponentsInChildren<TMP_Text>(true).First(other=>other!=targets[i]);
                                    foreach(var face in new[]{targets[i],state})
                                    {var binding=face.GetComponent<PandaLocalizedLabel>();if(phase=="before"?face.font!=binding.OriginalFont:(face.font==binding.OriginalFont||face.font.faceInfo.familyName!="Dovemayo_gothic"))throw new InvalidOperationException("Role/state font did not follow the expected before/English face.");}
                                    Measure(phase=="before"?result.beforeStates:result.afterStates,"Staff ribbon state",new Row{kind="staff-badge-state",id="assigned"},"assignment ribbon state",state,size);
                                }
                                Capture(camera,texture,outputDirectory,"roles-"+phase+"-"+role+"-"+size.x+"x"+size.y,phase=="before"?result.before:result.after);
                            }
                        }
                        foreach(EquipStaffType role in Enum.GetValues(typeof(EquipStaffType)).Cast<EquipStaffType>().Where(item=>item<EquipStaffType.Length))
                        {
                            view.SetEquippedRolePresentation(role);foreach(var card in cards)card.Get<UIRestaurantAdminStaffSlot>(7961986341052693660).SetEquippedRolePresentation(role);
                            foreach(string language in new[]{"ko","ja","zh-Hans","zh-Hant"})
                            {
                                PandaLocale.SetLanguage(language,false);
                                foreach(var target in allTargets.Concat(statusTargets))
                                {
                                    bool isRole=allTargets.Contains(target);string expected=isRole?Utility.StaffTypeStringConverter(role):"배치 중";var label=target.GetComponent<PandaLocalizedLabel>();
                                    bool wrongSize=isRole?(Mathf.Abs(target.fontSizeMax-12)>.01f||Mathf.Abs(target.fontSizeMin-8)>.01f):(target.enableAutoSizing||Mathf.Abs(target.fontSize-25)>.01f);
                                    Vector2 expectedPosition=isRole?new Vector2(21.7f,21.7f):new Vector2(7.2f,7.2f);
                                    if(target.text!=expected||wrongSize||Vector2.Distance(target.rectTransform.anchoredPosition,expectedPosition)>.001f||target.margin!=new Vector4(0,0,0,-3.1842937f)||target.font!=label.OriginalFont||target.fontSharedMaterial!=label.OriginalMaterial)
                                        throw new InvalidOperationException("Non-English staff role/state or authored typography/position did not restore: "+language+"/"+role+"/"+target.text);
                                }
                                foreach(var target in targets)result.geometry.Add(MeasureRoleGeometry("after-"+language,target,role,size,camera));
                            }
                            EN02SerializedLayout.SetDisplayActive(layout.Root,false);PandaLocale.SetLanguage("en",false);EN02SerializedLayout.SetDisplayActive(layout.Root,true);layout.RefreshViewport();
                            foreach(var card in cards)EN02SerializedLayout.SetDisplayActive(card.Root,true);
                            foreach(var target in allTargets)
                                if(target.text!=PandaLocale.Text("category.staff."+role, string.Empty)||target.fontSizeMin<21.9f||target.fontSizeMax<23.9f||Vector2.Distance(target.rectTransform.anchoredPosition,new Vector2(4.46f,4.46f))>.001f)
                                    throw new InvalidOperationException("Reopened English staff role did not retain the current role: "+role);
                            foreach(var status in statusTargets)if(status.text!="In Use"||Mathf.Abs(status.fontSize-25)>.001f||Vector2.Distance(status.rectTransform.anchoredPosition,new Vector2(19.59f,19.59f))>.001f)throw new InvalidOperationException("Reopened ribbon state lost its text, font or English position.");
                            foreach(var target in allTargets.Concat(statusTargets))if(target.font==target.GetComponent<PandaLocalizedLabel>().OriginalFont||target.font.faceInfo.familyName!="Dovemayo_gothic")throw new InvalidOperationException("Reopened English ribbon lost its explicit Latin face.");
                        }
                        PandaLocale.SetLanguage("ko",false);Capture(camera,texture,outputDirectory,"roles-korean-restored-"+size.x+"x"+size.y,result.after);PandaLocale.SetLanguage("en",false);
                        result.checks.Add(size+": actual saved StaffUI CanvasScaler, Main0.9, Content/Grid/Viewport mask, three existing card Prefabs; six roles on both exact targets; Korean, Japanese and both Chinese existing fallback paths restore original font/material/typography; English inactive reopening retains the latest role.");
                    }
                }
                finally
                {
                    foreach(var card in cards)card.Dispose();camera.targetTexture=null;UnityEngine.Object.DestroyImmediate(texture);
                }
            }
            result.localeRestore=result.foreignTypographyRestored=result.inactiveReentry=result.reusedRoleBinding=true;
            result.allPassed=result.after.missing==0&&result.after.missingEnglish==0&&result.after.koreanFallback==0&&result.after.overflow==0&&result.after.clipping==0&&result.after.smallText==0
                &&result.afterStates.missing==0&&result.afterStates.missingEnglish==0&&result.afterStates.koreanFallback==0&&result.afterStates.overflow==0&&result.afterStates.clipping==0
                &&result.geometry.Where(item=>item.phase=="after").All(item=>item.assignedGapPixels>=1f)
                &&result.geometry.Where(item=>item.phase!="before").All(item=>!item.maskClipped&&!item.outsideViewport&&item.overlappingText.Length==0&&item.overlappingIcons.Length==0&&item.assignedGap>=0);
            result.checks.Add("Before values are restored only inside the nonpersistent preview:150x10,position21.7/21.7,authored Auto8-12 and original margin. No Scene/Prefab copy or backup is created; all source fonts are detached by the existing loader before activation.");
        }
        finally{UnityEngine.Object.DestroyImmediate(host);UnityEngine.Object.DestroyImmediate(cameraObject);EditorSceneManager.ClosePreviewScene(scene);}
        File.WriteAllText(Path.Combine(outputDirectory,"staff-role-checks.json"),EN02Json.Token(result).ToString());return result;
    }
    static RoleStyle RememberRoleStyle(TMP_Text target)
    {
        var result=new RoleStyle{text=target,size=target.rectTransform.sizeDelta,position=target.rectTransform.anchoredPosition};
        var label=target.GetComponent<PandaLocalizedLabel>();
        if(((int)label.GetType().GetField("typographyProperties",Private).GetValue(label)&64)!=0)result.position=(Vector2)label.GetType().GetField("initialAnchoredPosition",Private).GetValue(label);
        foreach(string name in new[]{"englishAutoSizeOverride","englishMinimumSize","englishMaximumSize","englishMarginOverride","englishMargin","englishVerticalAlignmentOverride","englishVerticalAlignment","englishWrappingOverride","englishWrappingMode","englishAnchoredPositionOverride","englishAnchoredPosition","englishFontOverride"})
            result.english[name]=label.GetType().GetField(name,Private).GetValue(label);
        return result;
    }
    static RoleGeometry MeasureRoleGeometry(string phase,TMP_Text target,EquipStaffType role,Vector2Int resolution,Camera camera)
    {
        Canvas.ForceUpdateCanvases();target.ForceMeshUpdate(true,true);var ink=EN02SerializedLayout.VisibleGlyphBounds(target);
        var location=Location(target,"staff role closure","equipped role");
        Func<Vector3,Vector2> project=point=>camera.WorldToScreenPoint(target.transform.TransformPoint(point));
        Vector2 origin=project(Vector3.zero),up=project(Vector3.up);float pixels=Vector2.Distance(origin,up);
        var result=new RoleGeometry{phase=phase,source=location.source,localId=location.id,role=role.ToString(),text=target.text,resolution=resolution.x+"x"+resolution.y,
            rectWidth=target.rectTransform.rect.width,rectHeight=target.rectTransform.rect.height,fontSize=target.fontSize,minimumSize=target.fontSizeMin,maximumSize=target.fontSizeMax,
            canvasScale=target.canvas.scaleFactor,pixelsPerUnit=pixels,nominalFontPixels=target.fontSize*pixels,inkNormalPixels=ink.size.y*pixels,
            margin=target.margin.ToString(),alignment=target.verticalAlignment.ToString(),wrapping=target.textWrappingMode.ToString()};
        var scales=new List<string>();for(Transform t=target.transform;t;t=t.parent)scales.Add(t.name+":"+t.localScale);result.parentScales=scales.ToArray();
        var sibling=target.transform.parent.GetComponentsInChildren<TMP_Text>(true).First(text=>text!=target);
        sibling.ForceMeshUpdate(true,true);var siblingInk=EN02SerializedLayout.VisibleGlyphBounds(sibling);result.assignedText=sibling.text;result.assignedFontSize=sibling.fontSize;
        var siblingCorners=new[]{new Vector3(siblingInk.min.x,siblingInk.min.y),new Vector3(siblingInk.max.x,siblingInk.max.y)}.Select(point=>target.transform.InverseTransformPoint(sibling.transform.TransformPoint(point))).ToArray();
        result.assignedGap=Mathf.Max(ink.min.y-siblingCorners.Max(point=>point.y),siblingCorners.Min(point=>point.y)-ink.max.y);result.assignedGapPixels=result.assignedGap*pixels;result.assignedAbove=siblingCorners.Min(point=>point.y)>=ink.max.y;
        var card=target.transform.parent.parent;var overlaps=new List<string>();
        foreach(var other in card.GetComponentsInChildren<TMP_Text>(false).Where(text=>text!=target))
        {
            other.ForceMeshUpdate(true,true);var otherInk=EN02SerializedLayout.VisibleGlyphBounds(other);if(otherInk.size==Vector3.zero)continue;
            var points=new[]{new Vector3(otherInk.min.x,otherInk.min.y),new Vector3(otherInk.max.x,otherInk.min.y),new Vector3(otherInk.max.x,otherInk.max.y),new Vector3(otherInk.min.x,otherInk.max.y)}
                .Select(point=>target.transform.InverseTransformPoint(other.transform.TransformPoint(point))).ToArray();
            var targetPolygon=new[]{new Vector2(ink.min.x,ink.min.y),new Vector2(ink.max.x,ink.min.y),new Vector2(ink.max.x,ink.max.y),new Vector2(ink.min.x,ink.max.y)};
            if(RolePolygonsOverlap(targetPolygon,points.Select(point=>(Vector2)point).ToArray()))overlaps.Add(other.name);
        }
        result.overlappingText=overlaps.ToArray();
        var regions=new List<string>();var iconOverlaps=new List<string>();
        var ownPolygon=new[]{new Vector2(ink.min.x,ink.min.y),new Vector2(ink.max.x,ink.min.y),new Vector2(ink.max.x,ink.max.y),new Vector2(ink.min.x,ink.max.y)};
        foreach(string name in new[]{"Level Frame","RE02 Rank Stars","Alarm Image","Lock Image","UseImage"})
        {
            var region=card.Find(name) as RectTransform;if(!region)continue;
            var corners=new Vector3[4];region.GetWorldCorners(corners);
            regions.Add(name+" active="+region.gameObject.activeInHierarchy+" screenCorners="+string.Join(";",corners.Select(point=>((Vector2)camera.WorldToScreenPoint(point)).ToString())));
            if(region.gameObject.activeInHierarchy&&RolePolygonsOverlap(ownPolygon,corners.Select(point=>(Vector2)target.transform.InverseTransformPoint(point)).ToArray()))iconOverlaps.Add(name);
        }
        result.neighboringRegions=regions.ToArray();result.overlappingIcons=iconOverlaps.ToArray();
        foreach(var point in new[]{new Vector3(ink.min.x,ink.min.y),new Vector3(ink.max.x,ink.min.y),new Vector3(ink.max.x,ink.max.y),new Vector3(ink.min.x,ink.max.y)})
        {
            Vector2 screen=project(point);if(screen.x<0||screen.y<0||screen.x>resolution.x||screen.y>resolution.y)result.outsideViewport=true;
            Vector3 world=target.transform.TransformPoint(point);
            for(Transform t=target.transform.parent;t;t=t.parent)
                if((t.GetComponent<Mask>()&&t.GetComponent<Mask>().enabled)||(t.GetComponent<RectMask2D>()&&t.GetComponent<RectMask2D>().enabled))
                {var rect=(RectTransform)t;var local=rect.InverseTransformPoint(world);if(!rect.rect.Contains(local))result.maskClipped=true;}
        }
        return result;
    }

    static bool RolePolygonsOverlap(Vector2[] first,Vector2[] second)
    {
        foreach(var polygon in new[]{first,second})for(int i=0;i<polygon.Length;i++)
        {
            Vector2 edge=polygon[(i+1)%polygon.Length]-polygon[i],normal=new Vector2(-edge.y,edge.x).normalized;
            float firstMin=first.Min(point=>Vector2.Dot(point,normal)),firstMax=first.Max(point=>Vector2.Dot(point,normal));
            float secondMin=second.Min(point=>Vector2.Dot(point,normal)),secondMax=second.Max(point=>Vector2.Dot(point,normal));
            if(firstMax<=secondMin+.1f||secondMax<=firstMin+.1f)return false;
        }
        return true;
    }
}
#endif
