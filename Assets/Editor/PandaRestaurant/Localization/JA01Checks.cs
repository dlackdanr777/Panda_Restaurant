#if UNITY_EDITOR
using System;
using System.Collections;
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
using Object = UnityEngine.Object;

// Japanese integration checks built on the existing authored-layout reader and production presenters.
// No Scene load/save, gameplay manager initialization, account, SDK, purchase, reward or preference persistence.
public static partial class JA01Checks
{
    const string Stage = "Assets/Scenes/Stage1.unity";
    const string Inputs = "Assets/Editor/PandaRestaurant/Localization/EN02VerificationInputs.json";
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly Dictionary<string,string> NumericFrames=new Dictionary<string,string>{ {"464423164","111245711"},{"1675843138","1461540606"},
        {"315037988","358608823"},{"674275887","715226515"},{"2063311004","134189369"},{"1943039096","2039638286"} };
    static readonly Vector2Int[] Sizes = { new Vector2Int(1920,1080), new Vector2Int(1280,720), new Vector2Int(1024,768) };
    [Serializable] public sealed class Report
    {
        public string language = "ja";
        public int registeredLanguageKeys, languageFontFailures;
        public int redundantCompactNameAliases;
        public int untrackedTranslationFailures, punctuationDiagnosticObservations;
        public int japaneseTemplateClones;
        public string method = "Original authored passive UI subtrees and Prefab clones, production pure presenters/Init, existing EN02 loaders. Requested-language catalog checks are separate from actual display connections.";
        public bool allPassed;
        public string completedStage;
        public int intentionallyEmptyLabels, numericPlateChecks, numericPlateFailures, canvasResolutionChecks, canvasResolutionFailures, slotFramePixelChecks, slotFramePixelFailures;
        public int registeredJapaneseKeys, catalogChecked, catalogMissing, catalogGlyphFailures, placeholderFailures;
        public int templateRows, staticRows, staticTargets, dynamicPlaceholders, dormantTargets, unresolvedTargets;
        public int shopModels, staffModels, skinModels, itemModels, customerModels, customerSkinModels;
        public int measuredLabels, actualUniqueTranslationUnits, actualDisplayUses, missingTranslations, sourceFallbacks, glyphFailures, japaneseFontFailures;
        public int overflow, clipping, smallText, lineCollisions, offscreenLabels, unknownDynamicLabels, checks;
        public int stressObservations, stressOverflow, stressClipping, stressSmallText, stressGlyphFailures;
        public List<string> failures = new List<string>(), captures = new List<string>(), limitations = new List<string>();
        public List<string> checkedKeys = new List<string>(), deferred = new List<string>();
        public List<Observation> observations = new List<Observation>();
        public List<CatalogObservation> catalog = new List<CatalogObservation>();
        public List<CanvasObservation> canvasResolutions = new List<CanvasObservation>();
        public List<StaffSpacingObservation> staffSpacing = new List<StaffSpacingObservation>();
        public List<CycleLayoutObservation> cycleLayouts = new List<CycleLayoutObservation>();
        public List<LineSpacingCycleObservation> lineSpacingCycles = new List<LineSpacingCycleObservation>();
        public List<ExpectedSafetyLogCheck> expectedSafetyLogChecks = new List<ExpectedSafetyLogCheck>();
        public List<FactoryFontSourceObservation> factoryFontSources=new List<FactoryFontSourceObservation>();
        public bool staffSpacingPassed;
        public int staffSpacingUnavailablePortraits;
        public string[] resolutions = { "1920x1080", "1280x720", "1024x768" };
    }
    [Serializable] public sealed class FactoryFontSourceObservation
    {
        public string language,source,target,factory,text,authoredSource,firstDisplayedSource,chosenSource,labelOriginalSource,actualSource,expectedSource;
        public bool originalMatches,actualMatches;
    }
    [Serializable] public sealed class ExpectedSafetyLogCheck
    {
        public string marker,message,reason,sessionState;
        public int expectedCount,observedCount;
        public bool playableBefore,blockedAfter,unpaidVerified,verified;
    }
    [Serializable] public sealed class CanvasObservation
    {
        public string capture,canvas,mode,renderMode,cameraName;public bool cameraMatches;public int width,height;public Vector2 reference,canvasScreenPixels;public float match,expectedScale,actualScale;public bool passed;
    }
    [Serializable] public sealed class CycleLayoutObservation
    {
        public string identity,source,target,language,drivers;
        public bool widthDriven,heightDriven,selfFitterChecked,selfFitterMatches;
        public Vector2 size,preferred;
    }
    [Serializable] public sealed class LineSpacingCycleObservation
    {
        public string identity,source,target,language,expectationSource;
        public float sourceLineSpacing,expectedLineSpacing,actualLineSpacing;
        public bool matches;
    }
    [Serializable] public sealed class CatalogObservation
    {
        public string key, text, status, renderedLanguage;
        public bool glyphs, placeholders;
        public uint[] missingCharacters;
    }
    [Serializable] public sealed class Observation
    {
        public string domain, model, source, target, key, text, requestedLanguage, renderedLanguage, status, font, fontSource;
        public string authoredSourceFont,authoredSourceFontFile,catalogRoleFontSource,actualMaterialName;
        public bool authoredDisplayRole,materialAtlasMatchesFont;
        public float autoSizeRatio;
        public int width, height, lines;
        public float fontSize, nominalScreenPixels, inkScreenHeight, normalizedFullHDFontPixels, normalizedFullHDInkPixels;
        public bool inspectorBelow14, belowAuthoredAutoMinimum, japaneseFontRequired, japaneseFontSelected;
        public bool languageFontRequired, languageFontSelected;
        public bool untrackedTranslation, closingPunctuationAtLineStart, openingPunctuationAtLineEnd, numericUnitLineBreak;
        public Vector2 authoredArea, ink, slotVisibleFrameScreenPixels, slotExpectedFrameScreenPixels;
        public bool slotFramePixelMatch;
        public string slotScaleContext;
        public bool actualProductionConnection, outsideOwnTMPArea, numericParentFrameChecked, numericParentFrameFits;
        public string numericParentFrame;
        public bool missingTranslation, sourceFallback, glyphs, outsideArea, clipped, belowMinimum, lineCollision, outsideViewport;
    }
    [Serializable] sealed class Entry { public string key, text; }
    [Serializable] sealed class Language { public string code; public Entry[] entries; }
    [Serializable] sealed class Catalog { public Language[] languages; }
    [Serializable] sealed class Input { public Template[] templates; public StaticTarget[] staticTargets; }
    [Serializable] sealed class Template { public string key, korean, source, domain; }
    [Serializable] sealed class StaticTarget
    {
        public string locationId, key, source, target, path, korean, rootRect;
        public string[] dynamicEvidence, dormantEvidence;
    }
    sealed class Context : IDisposable
    {
        public readonly Scene scene;
        public readonly GameObject host;
        public readonly Camera camera;
        public readonly CanvasScaler scaler;
        public readonly EN02SerializedLayout fontOwner = new EN02SerializedLayout();
        public readonly Dictionary<string,TMP_FontAsset> fonts = new Dictionary<string,TMP_FontAsset>();
        public readonly Dictionary<int,string> sources = new Dictionary<int,string>();
        public readonly Dictionary<int,string> targetIds = new Dictionary<int,string>();
        public readonly Dictionary<int,string> authoredIds = new Dictionary<int,string>();
        readonly Dictionary<string,Dictionary<string,TMP_FontAsset>> authoredFonts = new Dictionary<string,Dictionary<string,TMP_FontAsset>>();
        public readonly HashSet<string> keys = new HashSet<string>(), uses = new HashSet<string>();
        public readonly string output;
        public readonly Report report;
        public readonly string Language;
        public string TypographyPrefix => Language=="zh-Hans"?"simplifiedChinese":Language=="zh-Hant"?"traditionalChinese":"japanese";
        public RenderTexture texture;
        public Vector2Int size;
        public Context(string output, Report report, string language="ja",string displayFontPath=null)
        {
            if(language!="ja"&&language!="zh-Hans"&&language!="zh-Hant")throw new ArgumentException("Unsupported CJK verification language: "+language);
            Language=language;report.language=language;
            this.output=output; this.report=report;
            scene = EditorSceneManager.NewPreviewScene();
            host = new GameObject("JA01 actual UI preview",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            SceneManager.MoveGameObjectToScene(host,scene);
            var cameraObject = new GameObject("JA01 camera",typeof(Camera)); SceneManager.MoveGameObjectToScene(cameraObject,scene);
            camera=cameraObject.GetComponent<Camera>(); camera.scene=scene; camera.orthographic=true;
            camera.transform.position=new Vector3(0,0,-100); camera.nearClipPlane=.1f; camera.farClipPlane=2000;
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(.18f,.16f,.13f);
            var canvas=host.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
            scaler=host.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.2f;
            fonts["ko"]=fontOwner.CloneFont(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Fonts/Dovemayo_gothic SDF.asset"));
            foreach(var pair in new[]{new[]{"ja","JP"},new[]{"zh-Hans","SC"},new[]{"zh-Hant","TC"}})
                fonts[pair[0]]=fontOwner.CloneFont(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Resources/Localization/Fonts/NotoSans"+pair[1]+"-Regular SDF.asset"));
            var fontCatalog=Resources.Load<PandaLocalizedFontCatalog>("PandaLocalizedFonts");
            foreach(string code in new[]{"ja","zh-Hans","zh-Hant"})
            {
                var source=fontCatalog?fontCatalog.Entries.FirstOrDefault(entry=>entry!=null&&entry.sourceFont)?.sourceFont:null;
                var display=code==language&&!string.IsNullOrEmpty(displayFontPath)
                    ?AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(displayFontPath):fontCatalog?fontCatalog.SelectForLanguage(source,code):null;
                if(!display)throw new InvalidOperationException("Missing actual display font for "+code+" / "+displayFontPath);
                fonts[code+"-display"]=fontOwner.CloneFont(display);
            }
        }
        readonly HashSet<Canvas> previewCanvases=new HashSet<Canvas>();
        public readonly HashSet<RectTransform> independentSlots=new HashSet<RectTransform>();
        public void PlaceIndependentSlots()
        {
            foreach(var root in independentSlots.Where(v=>v).ToArray())
            {
                var parent=root.parent as RectTransform;if(!parent)continue;
                root.anchoredPosition=new Vector2((.5f-root.anchorMin.x)*parent.rect.width,(.5f-root.anchorMin.y)*parent.rect.height);
            }
        }
        public Canvas DisplayRootCanvas(Canvas canvas)
        {
            if(!canvas)return null;var root=canvas;
            // Canvas.rootCanvas can temporarily report an inactive nested canvas as a root. Use the unchanged transform ancestry.
            for(var parent=canvas.transform.parent;parent;parent=parent.parent){var ancestor=parent.GetComponent<Canvas>();if(ancestor)root=ancestor;}
            return root;
        }
        public float ExpectedCanvasScale(Canvas canvas)
        {
            var settings=canvas.GetComponent<CanvasScaler>();if(!settings)return 1;
            if(canvas.renderMode==RenderMode.WorldSpace)return settings.dynamicPixelsPerUnit;
            if(settings.uiScaleMode==CanvasScaler.ScaleMode.ConstantPixelSize)return settings.scaleFactor;
            if(settings.uiScaleMode==CanvasScaler.ScaleMode.ConstantPhysicalSize)
            {
                float dpi=Screen.dpi==0?settings.fallbackScreenDPI:Screen.dpi;
                float units=settings.physicalUnit==CanvasScaler.Unit.Centimeters?2.54f:settings.physicalUnit==CanvasScaler.Unit.Millimeters?25.4f:settings.physicalUnit==CanvasScaler.Unit.Points?72f:settings.physicalUnit==CanvasScaler.Unit.Picas?6f:1f;
                return dpi/units;
            }
            float x=size.x/Mathf.Max(.0001f,settings.referenceResolution.x),y=size.y/Mathf.Max(.0001f,settings.referenceResolution.y);
            if(settings.screenMatchMode==CanvasScaler.ScreenMatchMode.Expand)return Mathf.Min(x,y);
            if(settings.screenMatchMode==CanvasScaler.ScreenMatchMode.Shrink)return Mathf.Max(x,y);
            return Mathf.Pow(2,Mathf.Lerp(Mathf.Log(x,2),Mathf.Log(y,2),settings.matchWidthOrHeight));
        }
        public void SyncCanvasScale(Canvas canvas)
        {
            if(!canvas||canvas.gameObject.scene!=scene)return;canvas=DisplayRootCanvas(canvas);previewCanvases.Add(canvas);
            // A nested production overlay can temporarily switch its former parent to Overlay during construction.
            // These screen canvases are deliberately mapped to this same RenderTexture camera in the isolated renderer.
            if(canvas.renderMode!=RenderMode.WorldSpace){canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;}
            if(size.x<=0||size.y<=0)return;var settings=canvas.GetComponent<CanvasScaler>();float expected=ExpectedCanvasScale(canvas);
            // Batch display size can differ from the camera RenderTexture. Only the isolated clone's driver is disabled.
            if(settings){settings.enabled=false;canvas.referencePixelsPerUnit=settings.referencePixelsPerUnit;}
            if(!Mathf.Approximately(canvas.scaleFactor,expected))canvas.scaleFactor=expected;
        }
        public void SyncCanvasScales()
        {
            SyncCanvasScale(host.GetComponent<Canvas>());foreach(var canvas in previewCanvases.Where(v=>v).Select(DisplayRootCanvas).Distinct().ToArray())SyncCanvasScale(canvas);
        }
        void RecordCaptureCanvases(string capture)
        {
            foreach(var canvas in previewCanvases.Where(v=>v).Select(DisplayRootCanvas).Distinct().Where(v=>v&&v.isActiveAndEnabled&&v.gameObject.activeInHierarchy).ToArray())
            {
                float expected=ExpectedCanvasScale(canvas);var rt=canvas.transform as RectTransform;
                var corners=new Vector3[4];rt.GetWorldCorners(corners);Vector2 a=RectTransformUtility.WorldToScreenPoint(camera,corners[0]),b=RectTransformUtility.WorldToScreenPoint(camera,corners[2]);var pixels=new Vector2(Mathf.Abs(b.x-a.x),Mathf.Abs(b.y-a.y));
                bool cameraMatches=canvas.renderMode==RenderMode.ScreenSpaceCamera&&canvas.worldCamera==camera;
                bool fits=cameraMatches&&Mathf.Abs(canvas.scaleFactor-expected)<.0001f&&Mathf.Abs(pixels.x-size.x)<2&&Mathf.Abs(pixels.y-size.y)<2;
                var settings=canvas.GetComponent<CanvasScaler>();report.canvasResolutionChecks++;if(!fits)report.canvasResolutionFailures++;
                report.canvasResolutions.Add(new CanvasObservation{capture=capture,canvas=canvas.name,renderMode=canvas.renderMode.ToString(),cameraName=canvas.worldCamera?canvas.worldCamera.name:"none",cameraMatches=cameraMatches,width=size.x,height=size.y,mode=settings?settings.uiScaleMode.ToString():"no-scaler",reference=settings?settings.referenceResolution:Vector2.zero,match=settings?settings.matchWidthOrHeight:0,expectedScale=expected,actualScale=canvas.scaleFactor,canvasScreenPixels=pixels,passed=fits});
            }
        }
        public void SetSize(Vector2Int value)
        {
            camera.targetTexture=null;
            if(texture){texture.Release();Object.DestroyImmediate(texture);}
            size=value;texture=new RenderTexture(value.x,value.y,24);texture.Create();camera.targetTexture=texture;camera.orthographicSize=value.y/2f;
            SyncCanvasScales();Canvas.ForceUpdateCanvases();camera.Render();SyncCanvasScales();Canvas.ForceUpdateCanvases();PlaceIndependentSlots();Canvas.ForceUpdateCanvases();
        }
        public void Register(EN02SerializedLayout layout)
        {
            foreach(var pair in layout.Objects)
            {
                if(pair.Value is Canvas canvas)SyncCanvasScale(canvas);
                if(pair.Value)authoredIds[pair.Value.GetInstanceID()]=pair.Key.ToString(CultureInfo.InvariantCulture);
                if(pair.Value is TMP_Text text){sources[text.GetInstanceID()]=layout.SourcePath;targetIds[text.GetInstanceID()]=pair.Key.ToString(CultureInfo.InvariantCulture);}
            }
        }
        public TMP_FontAsset AuthoredFont(TMP_Text text,TMP_FontAsset fallback)
        {
            if(!sources.TryGetValue(text.GetInstanceID(),out var source)||!targetIds.TryGetValue(text.GetInstanceID(),out var id))return fallback;
            source=source.Split('#')[0];
            if(!authoredFonts.TryGetValue(source,out var fontsById))
            {
                fontsById=new Dictionary<string,TMP_FontAsset>();authoredFonts[source]=fontsById;
                if(File.Exists(source)&&(source.EndsWith(".unity")||source.EndsWith(".prefab")))
                    foreach(Match block in Regex.Matches(File.ReadAllText(source),@"(?ms)^--- !u!114 &(?<id>\d+)[^\n]*\n.*?(?=^--- !u!|\z)"))
                    {
                        var reference=Regex.Match(block.Value,@"(?m)^  m_fontAsset:.*guid: (?<guid>[0-9a-f]{32})");
                        if(reference.Success)fontsById[block.Groups["id"].Value]=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(reference.Groups["guid"].Value));
                    }
            }
            return fontsById.TryGetValue(id,out var font)&&font?font:fallback;
        }
        public bool TryAuthoredLineSpacing(TMP_Text text,out float spacing,out string profile)
        {
            spacing=float.NaN;profile=null;
            if(!sources.TryGetValue(text.GetInstanceID(),out var source)||!targetIds.TryGetValue(text.GetInstanceID(),out var id)||!long.TryParse(id,out long target))return false;
            source=source.Split('#')[0];
            if(!File.Exists(source)||!source.EndsWith(".unity")&&!source.EndsWith(".prefab"))return false;
            var blocks=(Dictionary<long,string>)CallStatic(typeof(EN02SerializedLayout),"ReadBlocks",source);
            if(!blocks.TryGetValue(target,out var block))return false;
            spacing=EN02SerializedLayout.Number(block,"m_lineSpacing",float.NaN);if(float.IsNaN(spacing))return false;
            long gameObject=EN02SerializedLayout.Ref(block,"m_GameObject");
            string script=AssetDatabase.AssetPathToGUID("Assets/Scripts/UI/PandaLocalizedLabel.cs");
            profile=blocks.Values.FirstOrDefault(value=>EN02SerializedLayout.Ref(value,"m_GameObject")==gameObject&&value.Contains("guid: "+script+","));
            return true;
        }
        public void Capture(string name)
        {
            SyncCanvasScales();Canvas.ForceUpdateCanvases();PlaceIndependentSlots();Canvas.ForceUpdateCanvases();camera.Render();RecordCaptureCanvases(name);var previous=RenderTexture.active;RenderTexture.active=texture;
            var image=new Texture2D(size.x,size.y,TextureFormat.RGB24,false);
            try{image.ReadPixels(new Rect(0,0,size.x,size.y),0,0);image.Apply();var path=Path.Combine(output,name+"-"+size.x+"x"+size.y+".png");File.WriteAllBytes(path,image.EncodeToPNG());report.captures.Add(Path.GetFullPath(path));}
            finally{Object.DestroyImmediate(image);RenderTexture.active=previous;}
        }
        public void Dispose()
        {
            camera.targetTexture=null;if(texture){texture.Release();Object.DestroyImmediate(texture);}
            fontOwner.Dispose();if(host)Object.DestroyImmediate(host);if(camera)Object.DestroyImmediate(camera.gameObject);
            if(scene.IsValid())EditorSceneManager.ClosePreviewScene(scene);EN02SerializedLayout.ClearSourceCache();
        }
    }
    public static Report Run(string outputDirectory, string language="ja")
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("JA01 requires Edit Mode.");
        Directory.CreateDirectory(outputDirectory);var report=new Report();var input=JsonUtility.FromJson<Input>(File.ReadAllText(Inputs));
        using(var context=new Context(outputDirectory,report,language))
        using(PandaLocale.BeginPreview(context.Language,new PandaLocale.MemoryPreferenceStore(),fontResolver:code=>context.fonts.TryGetValue(code,out var font)?font:null))
        {
            try
            {
            CheckCatalogAndTemplates(context,input);Checkpoint(context,"catalog");
            CheckStatic(context,input);Checkpoint(context,"static");
            CheckShop(context);Checkpoint(context,"shop");
            CheckStaffAndGacha(context);Checkpoint(context,"staff-gacha");
            CheckUpgradesAndItems(context);Checkpoint(context,"upgrades-items");
            CheckExchange(context);Checkpoint(context,"exchange");
            CheckDialogue(context,input);Checkpoint(context,"dialogue");
            CheckPopupStoreAndTutorial(context,input);Checkpoint(context,"popupstore-tutorial");
            CheckPublicStates(context);Checkpoint(context,"public-states");
            CheckChallenges(context);Checkpoint(context,"challenges");
            CheckFixedPresentations(context,input);Checkpoint(context,"fixed-presentations");
            CheckMailSettingsAttendance(context);Checkpoint(context,"mail-settings-attendance");
            CheckActualTutorial(context,input);Checkpoint(context,"actual-tutorial");
            CheckRecipeResultAndFloor(context);Checkpoint(context,"recipe-result-floor");
            CheckSafePrestartStoreHud(context);Checkpoint(context,"prestart-store-hud");
            CheckStirDescription(context,input);Checkpoint(context,"stir-description");
            CheckPaymentGuaranteeAndSlotBadge(context);Checkpoint(context,"payment-guarantee-slot-badge");
            CheckActualFactoryFontSource(context);Checkpoint(context,"actual-factory-font-source");
            CheckAdditionalStateDisplays(context,input);Checkpoint(context,"additional-states");
            CheckOwnedActionStates(context);Checkpoint(context,"owned-action-states");
            CheckRemainingRecipePresentations(context,input);Checkpoint(context,"remaining-recipe-presentations");
            CheckRemainingCardConsumers(context);Checkpoint(context,"remaining-card-consumers");
            CheckAdditionalConsumerDisplays(context);Checkpoint(context,"additional-consumers");
            report.actualUniqueTranslationUnits=context.keys.Count;report.actualDisplayUses=context.uses.Count;report.checkedKeys=context.keys.OrderBy(x=>x,StringComparer.Ordinal).ToList();
            }
            finally { Checkpoint(context,report.completedStage??"starting"); }
        }
        return CompleteReport(report,outputDirectory);
    }
    static Report CompleteReport(Report report,string outputDirectory)
    {
        report.limitations.Add("Independent UI rendering is separate from normal game navigation, app restart, Android/device and native-speaker approval. No SDK/login/execution restriction was bypassed.");
        report.limitations.Add("Local ink bounds and nominal pixel sizes are diagnostics. Full-screen captures must also be reviewed for "+report.language+" readability, punctuation and adjacent artwork.");
        report.limitations.Add("EditMode invokes actual localization lifecycle callbacks explicitly through the existing EN02SerializedLayout helper; this does not claim automatic Play lifecycle coverage.");
        report.allPassed=report.failures.Count==0&&report.catalogMissing==0&&report.catalogGlyphFailures==0&&report.placeholderFailures==0&&report.unresolvedTargets==0&&report.missingTranslations==0&&report.sourceFallbacks==0&&report.glyphFailures==0&&report.japaneseFontFailures==0&&report.canvasResolutionFailures==0&&report.slotFramePixelFailures==0&&report.overflow==0&&report.clipping==0&&report.smallText==0&&report.lineCollisions==0;
        report.languageFontFailures=report.japaneseFontFailures;
        File.WriteAllText(Path.Combine(outputDirectory,ReportFile(report)),JsonUtility.ToJson(report,true));return report;
    }
    static string ReportFile(Report report)=>report.language=="ja"?"ja01-checks.json":"zh01-checks.json";
    public static Report RunChangedPresentations(string outputDirectory, string language="ja")
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("JA01 requires Edit Mode.");
        Directory.CreateDirectory(outputDirectory);var report=new Report();var input=JsonUtility.FromJson<Input>(File.ReadAllText(Inputs));
        report.limitations.Add("Focused preflight reuses existing changed actual-presentation checks. It is not the complete requested-language acceptance run; catalog, full shop, upgrades and remaining-consumer exhaustive loops are reserved for Run. Focused stages retain exceptions as failures and continue so independent fixture problems can be classified together. The full Run remains strict.");
        using(var context=new Context(outputDirectory,report,language))
        using(PandaLocale.BeginPreview(context.Language,new PandaLocale.MemoryPreferenceStore(),fontResolver:code=>context.fonts.TryGetValue(code,out var font)?font:null))
        {
            FocusedStage(context,"focused-static",()=>CheckStatic(context,input));
            FocusedStage(context,"focused-staff-details",()=>
            {
                var owned=new List<Object>();var rows=((IEnumerable)CallStatic(typeof(EN02StaffChecks),"LoadRows",owned)).Cast<object>().ToArray();
                try{CheckStaffDetails(context,rows);}finally{foreach(var model in owned)if(model)Object.DestroyImmediate(model);}
            });
            FocusedStage(context,"focused-dialogue",()=>CheckDialogue(context,input));
            FocusedStage(context,"focused-public-states",()=>CheckPublicStates(context));
            FocusedStage(context,"focused-fixed-presentations",()=>CheckFixedPresentations(context,input));
            FocusedStage(context,"focused-mail-settings-attendance",()=>CheckMailSettingsAttendance(context));
            FocusedStage(context,"focused-recipe-result-floor",()=>CheckRecipeResultAndFloor(context));
            FocusedStage(context,"focused-stir-description",()=>CheckStirDescription(context,input));
            FocusedStage(context,"focused-additional-states",()=>CheckAdditionalStateDisplays(context,input));
            FocusedStage(context,"focused-owned-action-states",()=>CheckOwnedActionStates(context));
            FocusedStage(context,"focused-additional-consumers",()=>CheckAdditionalConsumerDisplays(context));
        }
        return CompleteReport(report,outputDirectory);
    }
    // Reuses the actual original shop/detail/customer/inspection presenters for equal-scale font comparisons.
    // A candidate is injected only into disposable display-font clones; catalog and source labels remain untouched.
    public static Newtonsoft.Json.Linq.JObject RunBrandLogos(string outputDirectory)
    {
        using(var context=new Context(outputDirectory,new Report(),"ja"))
            return EN02ImageChecks.RunBrandLogos(outputDirectory,context.host.transform,context.camera,context.SetSize,context.Capture,context.Register,
                code=>context.fonts.TryGetValue(code,out var font)?font:null);
    }
    public static Report RunBrandTypography(string outputDirectory,string language,string displayFontPath=null)
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Brand typography comparisons require Edit Mode.");
        Directory.CreateDirectory(outputDirectory);var report=new Report();var input=JsonUtility.FromJson<Input>(File.ReadAllText(Inputs));
        report.limitations.Add("Focused brand typography comparison reuses existing original shop, staff, customer, fairy/shared-card and management presenters at all three resolutions. This representative comparison is not the complete current-role denominator; the final full language run and independent raw-source join establish that denominator. Candidate display fonts are temporary clones only.");
        using(var context=new Context(outputDirectory,report,language,displayFontPath))
        using(PandaLocale.BeginPreview(language,new PandaLocale.MemoryPreferenceStore(),fontResolver:code=>context.fonts.TryGetValue(code,out var font)?font:null))
        {
            FocusedStage(context,"brand-shop",()=>CheckShop(context));
            FocusedStage(context,"brand-staff",()=>CheckStaffAndGacha(context));
            FocusedStage(context,"brand-customer",()=>CheckDialogue(context,input));
            FocusedStage(context,"brand-shared-fairy",()=>CheckPublicStates(context));
            FocusedStage(context,"brand-management-consumers",()=>CheckAdditionalConsumerDisplays(context));
        }
        return CompleteReport(report,outputDirectory);
    }
    public static Report RunDisplayFontConsumers(string outputDirectory, string language="ja")
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("JA01 requires Edit Mode.");
        Directory.CreateDirectory(outputDirectory);var report=new Report();
        report.limitations.Add("Focused verification of actual cloned staff/item inspection cards after source-font cache preservation. The full language font-role run is stored in the parent directory.");
        using(var context=new Context(outputDirectory,report,language))
        using(PandaLocale.BeginPreview(context.Language,new PandaLocale.MemoryPreferenceStore(),fontResolver:code=>context.fonts.TryGetValue(code,out var font)?font:null))
        {
            CheckPublicStates(context);Checkpoint(context,"display-font-clones");
        }
        return CompleteReport(report,outputDirectory);
    }
    public static Report RunGachaLayoutChecks(string outputDirectory,string language="ja")
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Gacha layout verification requires Edit Mode.");
        Directory.CreateDirectory(outputDirectory);var report=new Report();
        report.limitations.Add("Finishing regression reuses only the existing actual payment/guarantee/result-slot and remaining-card-consumer stages. The complete language catalog/UI run remains in the parent output. Line-spacing cycles compare the original TMP YAML and explicit language Inspector profile, including ko/en/ja restoration and Chinese hidden reentry. No normal game/account/SDK/payment action or source asset save.");
        using(var context=new Context(outputDirectory,report,language))
        using(PandaLocale.BeginPreview(context.Language,new PandaLocale.MemoryPreferenceStore(),fontResolver:code=>context.fonts.TryGetValue(code,out var font)?font:null))
        {
            try
            {
                CheckPaymentGuaranteeAndSlotBadge(context);Checkpoint(context,"gacha-payment-guarantee-layout");
                CheckActualFactoryFontSource(context);Checkpoint(context,"gacha-actual-factory-font-source");
                CheckRemainingCardConsumers(context);Checkpoint(context,"gacha-remaining-card-layout");
            }
            finally{Checkpoint(context,report.completedStage??"gacha-layout-starting");}
        }
        return CompleteReport(report,outputDirectory);
    }
    static void FocusedStage(Context context,string stage,Action check)
    {
        try{context.scaler.matchWidthOrHeight=.2f;PandaLocale.SetLanguage(context.Language,false);check();}
        catch(Exception error){Require(context,false,"Focused stage exception "+stage+": "+error);}
        finally{Checkpoint(context,stage);}
    }
    static void Checkpoint(Context c,string stage)
    {
        c.report.completedStage=stage;c.report.actualUniqueTranslationUnits=c.keys.Count;c.report.actualDisplayUses=c.uses.Count;c.report.checkedKeys=c.keys.OrderBy(x=>x,StringComparer.Ordinal).ToList();
        c.report.languageFontFailures=c.report.japaneseFontFailures;
        File.WriteAllText(Path.Combine(c.output,ReportFile(c.report)),JsonUtility.ToJson(c.report,true));
    }
    static object CallStatic(Type type,string method,params object[] args)=>type.GetMethod(method,Private).Invoke(null,args);
    static object Call(object target,string method,params object[] args)=>target.GetType().GetMethod(method,Private).Invoke(target,args);
    static object Read(object target,string field)
    {
        for(var type=target.GetType();type!=null;type=type.BaseType){var found=type.GetField(field,Private|BindingFlags.DeclaredOnly);if(found!=null)return found.GetValue(target);}
        throw new MissingFieldException(target.GetType().Name,field);
    }
    static T Read<T>(object target,string field)=>(T)Read(target,field);
    static string Value(object row,string field)=>Convert.ToString(Read(row,field),CultureInfo.InvariantCulture);
    static void Require(Context c,bool condition,string message){c.report.checks++;if(!condition)c.report.failures.Add(message);}
    static long RootRect(string path)=>long.Parse(Regex.Matches(File.ReadAllText(path),@"(?ms)^--- !u!224 &(\d+)\r?\n(?:(?!^--- !u!).)*").Cast<Match>().First(m=>m.Value.Contains("m_Father: {fileID: 0}")).Groups[1].Value);
    static void Open(Transform target,Transform boundary)
    {
        for(var current=target;current;current=current.parent){current.gameObject.SetActive(true);if(current.localScale==Vector3.zero)current.localScale=Vector3.one;if(current==boundary)break;}
    }
    static void Activate(EN02SerializedLayout layout){Open(layout.Root.transform,null);EN02SerializedLayout.SetDisplayActive(layout.Root,true);layout.RefreshViewport();}
    static string[] Placeholders(string text)=>Regex.Matches(text??"",@"\{(?:\d+|[A-Za-z_]\w*)(?:,[^}:]+)?(?::[^}]+)?\}").Cast<Match>().Select(m=>m.Value).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
    static void CheckCatalogAndTemplates(Context c,Input input)
    {
        var catalog=JsonUtility.FromJson<Catalog>(File.ReadAllText("Assets/Resources/PandaLocale.json"));
        var selected=catalog.languages.Single(l=>l.code==c.Language);var english=catalog.languages.Single(l=>l.code=="en");
        c.report.registeredLanguageKeys=selected.entries.Length;
        if(c.Language=="ja")c.report.registeredJapaneseKeys=selected.entries.Length;
        var selectedKeys=new HashSet<string>(selected.entries.Select(e=>e.key));
        var englishKeys=new HashSet<string>(english.entries.Select(e=>e.key));
        bool CompactAlias(Entry entry)=>!selectedKeys.Contains(entry.key)
            &&(entry.key.EndsWith(".cardName",StringComparison.Ordinal)||entry.key.EndsWith(".shortName",StringComparison.Ordinal))
            &&selectedKeys.Contains(entry.key.Substring(0,entry.key.LastIndexOf('.'))+".name");
        c.report.redundantCompactNameAliases=english.entries.Count(CompactAlias);
        foreach(var entry in english.entries.Where(entry=>!CompactAlias(entry)).Concat(selected.entries.Where(e=>!englishKeys.Contains(e.key))))
        {
            var result=PandaLocale.GetText(entry.key,"__JA01_MISSING_SOURCE__");var visible=PandaLocalizedLabel.VisibleCharacters(result.Text);
            visible=Regex.Replace(visible,@"\{[^}]*\}","");
            bool glyphs=c.fonts[c.Language].HasCharacters(visible,out uint[] missing,false,true);
            bool placeholders=englishKeys.Contains(entry.key)?Placeholders(entry.text).SequenceEqual(Placeholders(result.Text)):Placeholders(result.Text).Length==0;
            c.report.catalogChecked++;if(result.Status!=PandaLocale.TranslationStatus.Translated)c.report.catalogMissing++;
            if(!glyphs)c.report.catalogGlyphFailures++;if(!placeholders)c.report.placeholderFailures++;
            c.report.catalog.Add(new CatalogObservation{key=entry.key,text=result.Text,status=result.Status.ToString(),renderedLanguage=result.RenderedLanguage,glyphs=glyphs,missingCharacters=missing,placeholders=placeholders});
        }
        c.report.limitations.Add("Catalog checks the requested language's own entries and English base keys. Redundant compact names intentionally omitted for Chinese resolve to the same-ID canonical name through the production selector; Japanese-only key counts are not a Chinese target.");
        c.report.templateRows=input.templates.Length;
        foreach(var entry in input.templates)
        {
            var indices=Regex.Matches(entry.korean??"",@"\{(\d+)(?:,[^}:]+)?(?::[^}]+)?\}").Cast<Match>().Select(m=>int.Parse(m.Groups[1].Value)).ToArray();
            var args=Enumerable.Repeat<object>(12345,indices.Length==0?0:indices.Max()+1).ToArray();
            string selectedKey=entry.key;
            if(!PandaLocale.HasTranslation(c.Language,selectedKey)&&(selectedKey.EndsWith(".cardName",StringComparison.Ordinal)||selectedKey.EndsWith(".shortName",StringComparison.Ordinal)))selectedKey=selectedKey.Substring(0,selectedKey.LastIndexOf('.'))+".name";
            var result=args.Length==0?PandaLocale.GetText(selectedKey,entry.korean):PandaLocale.FormatResult(selectedKey,entry.korean,args);
            Require(c,result.Status==PandaLocale.TranslationStatus.Translated,"Template translation/format: "+entry.key+" "+result.Status);
        }
        Require(c,selectedKeys.Count==selected.entries.Length,"Duplicate "+c.Language+" translation keys.");
    }
    static readonly Dictionary<string,string> SlotPlacementSources=new Dictionary<string,string>{
        {"Assets/Prefabs/UI/UIMailbox/MailBox Slot.prefab","UIMailbox.CreateSlot287 -> Stage1#356146521 VerticalLayoutGroup#356146522"},
        {"Assets/Prefabs/UI/UIPictorialBook/UI Customer Slot.prefab","UICustomerPictorialBook124 -> Stage1#1673596596 GridLayoutGroup#1673596597"},
        {"Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurant FoodType Slot.prefab","UIFurniture129 -> Stage1#1703428999 GridLayoutGroup#1703429000; UIKitchen120 -> Stage1#514066394 GridLayoutGroup#514066395; UIRecipeTab108 uses its authored grid; actual shop grids are measured separately"},
        {"Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantStaffSlot.prefab","UIStaff146 -> Stage1#968720500 GridLayoutGroup#968720501"},
        {"Assets/Prefabs/UI/UIStaffSkin/UIStaffSkinSlot.prefab","UIStaffSkin51/115 -> Stage1#1383065982 GridLayoutGroup#1383065983"},
        {"Assets/Prefabs/UI/UIPictorialBook/UI Order Food Slot.prefab","UICustomerView.Init73-85 CreateFoodSlot -> saved parent RectTransforms Stage1#1179290286/#1346397470/#1466555578; actual food/visit states use SetOrderFoodSlot299-314"}
    };
    static void CenterIndependentSlot(Context c,EN02SerializedLayout layout)
    {
        if(!SlotPlacementSources.TryGetValue(layout.SourcePath,out var evidence))return;
        var root=layout.Root.transform as RectTransform;if(!root||root.parent!=c.host.transform||root.GetComponent<Canvas>()||root.anchorMin!=root.anchorMax)return;
        // Compare the same resolved language/layout state on both sides of a root translation. Active JP profiles and LayoutGroups must settle before the baseline.
        c.SyncCanvasScales();EN02SerializedLayout.SetDisplayActive(layout.Root,true);Canvas.ForceUpdateCanvases();foreach(var text in root.GetComponentsInChildren<TMP_Text>(true))text.ForceMeshUpdate(true,true);Canvas.ForceUpdateCanvases();
        Vector2 size=root.sizeDelta,pivot=root.pivot,oldAnchor=root.anchorMin,oldPosition=root.anchoredPosition;Vector3 scale=root.localScale;
        var children=root.GetComponentsInChildren<RectTransform>(true).Where(t=>t!=root).Select(t=>(rect:t,anchorMin:t.anchorMin,anchorMax:t.anchorMax,pivot:t.pivot,size:t.sizeDelta,position:t.anchoredPosition,scale:t.localScale)).ToArray();
        c.independentSlots.Add(root);c.PlaceIndependentSlots();Canvas.ForceUpdateCanvases();foreach(var text in root.GetComponentsInChildren<TMP_Text>(true))text.ForceMeshUpdate(true,true);Canvas.ForceUpdateCanvases();
        Func<Vector2,Vector2,float> delta2=(a,b)=>Mathf.Max(Mathf.Abs(a.x-b.x),Mathf.Abs(a.y-b.y));
        Func<Vector3,Vector3,float> delta3=(a,b)=>Mathf.Max(Mathf.Abs(a.x-b.x),Mathf.Abs(a.y-b.y),Mathf.Abs(a.z-b.z));
        var geometryErrors=children.Select(v=>new{v.rect.name,size=delta2(v.rect.sizeDelta,v.size),position=delta2(v.rect.anchoredPosition,v.position),anchor=Mathf.Max(delta2(v.rect.anchorMin,v.anchorMin),delta2(v.rect.anchorMax,v.anchorMax)),pivot=delta2(v.rect.pivot,v.pivot),scale=delta3(v.rect.localScale,v.scale)}).ToArray();
        float maximumUiError=geometryErrors.Length==0?0:geometryErrors.Max(v=>Mathf.Max(v.size,v.position));
        float maximumUnitlessError=geometryErrors.Length==0?0:geometryErrors.Max(v=>Mathf.Max(v.anchor,v.pivot,v.scale));
        var geometryChanges=geometryErrors.Where(v=>v.size>.001f||v.position>.001f||v.anchor>.000001f||v.pivot>.000001f||v.scale>.000001f).Select(v=>v.name+" sizeDelta="+v.size.ToString("G9",CultureInfo.InvariantCulture)+" positionDelta="+v.position.ToString("G9",CultureInfo.InvariantCulture)+" anchorDelta="+v.anchor.ToString("G9",CultureInfo.InvariantCulture)+" pivotDelta="+v.pivot.ToString("G9",CultureInfo.InvariantCulture)+" scaleDelta="+v.scale.ToString("G9",CultureInfo.InvariantCulture)).ToArray();
        if(geometryChanges.Length>0)c.report.limitations.Add("Independent placement geometry mismatch "+layout.SourcePath+": "+string.Join(";",geometryChanges));
        Require(c,delta2(root.sizeDelta,size)<=.001f&&root.anchorMin==oldAnchor&&root.anchorMax==oldAnchor&&root.pivot==pivot&&root.localScale==scale&&geometryChanges.Length==0,"Independent list-slot root placement changed authored internal geometry "+layout.SourcePath);
        c.report.limitations.Add("Independent list-slot clone translated from anchor"+oldAnchor+"/position"+oldPosition+" to viewport center without changing its anchors. Original size/scale/pivot and every child geometry asserted; maximum child UI error="+maximumUiError.ToString("G9",CultureInfo.InvariantCulture)+", unitless error="+maximumUnitlessError.ToString("G9",CultureInfo.InvariantCulture)+" (UI tolerance0.001; anchor/pivot/scale0.000001). "+layout.SourcePath+". Production placement: "+evidence+". Root translation is synchronized for each actual viewport; no account list population/navigation is claimed.");
    }
    static void CheckStatic(Context c,Input input)
    {
        var added=new[]{
            new StaticTarget{locationId="ja-added:64836753",key="unit.perMinute",source="Assets/Scenes/Stage1.unity",target="64836753",rootRect="22286331"},
            new StaticTarget{locationId="ja-added:411789972",key="unit.perMinute",source="Assets/Scenes/Stage1.unity",target="411789972",rootRect="969149919"},
            new StaticTarget{locationId="ja-added:1354390332",key="unit.perMinute",source="Assets/Scenes/Stage1.unity",target="1354390332",rootRect="969149919"},
            new StaticTarget{locationId="ja-added:1380986566",key="unit.perMinute",source="Assets/Scenes/Stage1.unity",target="1380986566",rootRect="969149919"},
            new StaticTarget{locationId="ja-added:138874975",key="gacha.skip",source="Assets/Scenes/Stage1.unity",target="138874975",rootRect="2084820566"},
            new StaticTarget{locationId="ja-added:215673908",key="gacha.skip",source="Assets/Scenes/Stage1.unity",target="215673908",rootRect="252549977"},
            new StaticTarget{locationId="ja-added:558987923",key="gacha.skip",source="Assets/Scenes/Stage1.unity",target="558987923",rootRect="252549977"},
            new StaticTarget{locationId="ja-added:1705389983",key="gacha.skip",source="Assets/Scenes/Stage1.unity",target="1705389983",rootRect="252549977"},
            new StaticTarget{locationId="ja-added:569532330",key="settings.off",source="Assets/Scenes/Stage1.unity",target="569532330",rootRect="528522776"},
            new StaticTarget{locationId="ja-added:622862381",key="settings.off",source="Assets/Scenes/Stage1.unity",target="622862381",rootRect="528522776"},
            new StaticTarget{locationId="ja-added:929387422",key="settings.off",source="Assets/Scenes/Stage1.unity",target="929387422",rootRect="528522776"},
            new StaticTarget{locationId="ja-added:866375993",key="settings.on",source="Assets/Scenes/Stage1.unity",target="866375993",rootRect="528522776"},
            new StaticTarget{locationId="ja-added:1350073874",key="settings.on",source="Assets/Scenes/Stage1.unity",target="1350073874",rootRect="528522776"},
            new StaticTarget{locationId="ja-added:1782324591",key="settings.on",source="Assets/Scenes/Stage1.unity",target="1782324591",rootRect="528522776"},
            new StaticTarget{locationId="ja-added:3693424540099941336",key="common.enterText",source="Assets/Prefabs/UI/UserReport UI .prefab",target="3693424540099941336",rootRect="4251087952376885216"},
            new StaticTarget{locationId="ja-added:7978173797249898471",key="common.enterText",source="Assets/Prefabs/UI/UserReport UI .prefab",target="7978173797249898471",rootRect="4251087952376885216"}
        };
        added=added.Concat(new[]{new StaticTarget{locationId="ja-added:9501004",key="popupstore.sign.title",source="Assets/Resources/UI/PopupStore/UIPopupStore.prefab",target="9501004",rootRect=RootRect("Assets/Resources/UI/PopupStore/UIPopupStore.prefab").ToString(CultureInfo.InvariantCulture)}}).ToArray();
        input.staticTargets=input.staticTargets.Concat(added.Where(a=>!input.staticTargets.Any(x=>x.source==a.source&&x.target==a.target))).ToArray();
        c.report.staticRows=input.staticTargets.Length;
        var active=new List<StaticTarget>();
        foreach(var row in input.staticTargets)
        {
            if(row.dormantEvidence!=null&&row.dormantEvidence.Length>0){c.report.dormantTargets++;c.report.deferred.Add(row.locationId+": dormant prototype "+row.source+"#"+row.target);}
            else if(row.dynamicEvidence!=null&&row.dynamicEvidence.Length>0){c.report.dynamicPlaceholders++;c.report.deferred.Add(row.locationId+": initial dynamic placeholder "+row.source+"#"+row.target);}
            else active.Add(row);
        }
        foreach(var group in active.GroupBy(r=>r.source+"|"+r.rootRect))
        {
            var first=group.First();c.scaler.matchWidthOrHeight=first.source=="Assets/Scenes/IntroScene.unity"?1:.2f;
            using(var layout=EN02SerializedLayout.BuildAtRect(first.source,long.Parse(first.rootRect),c.host.transform))
            {
                CenterIndependentSlot(c,layout);c.Register(layout);foreach(var issue in layout.Unsupported)c.report.limitations.Add(first.source+": "+issue);
                foreach(var row in group)
                {
                    var text=layout.Get<TMP_Text>(long.Parse(row.target));
                    if(!text||!text.GetComponent<PandaLocalizedLabel>()){c.report.unresolvedTargets++;c.report.failures.Add("Unresolved authored static target "+row.locationId);continue;}
                    Open(text.transform,layout.Root.transform);EN02SerializedLayout.SetDisplayActive(text.gameObject,true);text.GetComponent<PandaLocalizedLabel>().Refresh();c.report.staticTargets++;
                    CheckCycle(c,text,"static:"+row.locationId);
                }
                foreach(var size in Sizes)
                {
                    c.SetSize(size);Activate(layout);
                    foreach(var row in group)
                    {
                        var text=layout.Get<TMP_Text>(long.Parse(row.target));if(!text)continue;
                        // Staff is the second current machine: production UIGacha.SetMachineParentPos882-901 selects content x=-1130.
                        var machineContent=row.source==Stage&&row.target=="558987923"?layout.Get<RectTransform>(2042953315):null;
                        Vector2 oldPosition=machineContent?machineContent.anchoredPosition:Vector2.zero;
                        if(machineContent){machineContent.anchoredPosition=new Vector2(-1130,oldPosition.y);Canvas.ForceUpdateCanvases();}
                        Measure(c,text,"static",row.locationId,row.key);
                        if(machineContent){c.Capture("static-selected-staff-skip");machineContent.anchoredPosition=oldPosition;Canvas.ForceUpdateCanvases();}
                    }
                    if(size.x==1024)c.Capture("static-"+first.locationId);
                }
            }
        }
        c.report.limitations.Add("Staff Skip target558987923 is measured with its existing ScrollContent2042953315 at the production selected-staff x=-1130 (UIGacha.SetMachineParentPos882-901), then the isolated clone position is restored. A saved off-page machine position is not treated as its selected presentation. No machine Show/Init/account path is invoked.");
        c.scaler.matchWidthOrHeight=.2f;
    }
    static void CheckCycle(Context c,TMP_Text text,string identity)
    {
        var label=text.GetComponent<PandaLocalizedLabel>();var resolver=text.GetComponent<PandaEnglishResolver>();
        var originalFont=label?label.OriginalFont:text.font;var originalMaterial=label?label.OriginalMaterial:text.fontSharedMaterial;
        bool authoredSpacing=c.TryAuthoredLineSpacing(text,out float sourceSpacing,out string authoredSpacingProfile);
        if(!authoredSpacing)sourceSpacing=label&&((int)Read(label,"typographyProperties")&16)!=0?Read<float>(label,"initialLineSpacing"):text.lineSpacing;
        var spacingSettings=label?new SerializedObject(label):null;
        void CheckLineSpacing(string language)
        {
            string prefix=language=="en"?"english":language=="ja"?"japanese":language=="zh-Hans"?"simplifiedChinese":language=="zh-Hant"?"traditionalChinese":null;
            float expected=sourceSpacing;string evidence=authoredSpacing?"authored TMP YAML":"captured runtime source";
            if(prefix!=null&&authoredSpacingProfile!=null)
            {
                if(EN02SerializedLayout.Scalar(authoredSpacingProfile,prefix+"LineSpacingOverride")=="1")
                {expected=EN02SerializedLayout.Number(authoredSpacingProfile,prefix+"LineSpacing",float.NaN);evidence="authored language profile YAML";}
            }
            else if(prefix!=null&&spacingSettings!=null)
            {
                var enabled=spacingSettings.FindProperty(prefix+"LineSpacingOverride");
                if(enabled!=null&&enabled.boolValue){expected=spacingSettings.FindProperty(prefix+"LineSpacing").floatValue;evidence="explicit runtime Inspector profile";}
            }
            bool matches=!float.IsNaN(expected)&&Mathf.Abs(text.lineSpacing-expected)<.001f;
            c.report.lineSpacingCycles.Add(new LineSpacingCycleObservation{identity=identity,source=c.sources.TryGetValue(text.GetInstanceID(),out var source)?source:"unresolved",target=c.targetIds.TryGetValue(text.GetInstanceID(),out var target)?target:text.name,language=language,expectationSource=evidence,sourceLineSpacing=sourceSpacing,expectedLineSpacing=expected,actualLineSpacing=text.lineSpacing,matches=matches});
            Require(c,matches,identity+" lineSpacing matches independent source/profile "+language+" expected="+expected+" actual="+text.lineSpacing+" ("+evidence+")");
        }
        Vector2 originalSizeDelta=label&&((int)Read(label,"typographyProperties")&128)!=0?Read<Vector2>(label,"initialSizeDelta"):text.rectTransform.sizeDelta;
        var selfFitter=text.GetComponent<ContentSizeFitter>();bool fitActive=selfFitter&&selfFitter.isActiveAndEnabled;
        bool widthDriven=fitActive&&selfFitter.horizontalFit!=ContentSizeFitter.FitMode.Unconstrained;
        bool heightDriven=fitActive&&selfFitter.verticalFit!=ContentSizeFitter.FitMode.Unconstrained;
        bool ignored=text.GetComponents<Component>().OfType<ILayoutIgnorer>().Any(item=>item.ignoreLayout);
        var parentGroup=text.transform.parent?text.transform.parent.GetComponent<LayoutGroup>():null;
        if(parentGroup&&parentGroup.isActiveAndEnabled&&!ignored)
        {
            if(parentGroup is GridLayoutGroup){widthDriven=heightDriven=true;}
            else if(parentGroup is HorizontalOrVerticalLayoutGroup flow){widthDriven|=flow.childControlWidth;heightDriven|=flow.childControlHeight;}
        }
        var drivers=new List<Component>();var layoutRoot=text.rectTransform;
        for(var item=text.transform as RectTransform;item;item=item.parent as RectTransform)
        {
            foreach(var component in item.GetComponents<Behaviour>())
                if(component.isActiveAndEnabled&&(component is LayoutGroup||component is ContentSizeFitter)){drivers.Add(component);layoutRoot=item;}
            if(item.GetComponent<Canvas>())break;
        }
        void SettleLayout()
        {
            if(drivers.Count==0){Canvas.ForceUpdateCanvases();text.ForceMeshUpdate(true,true);return;}
            // TMP preferred sizes change with glyph metrics. Rebuild the actual authored
            // controller tree before sampling either side of a locale transition.
            for(int step=0;step<2;step++){text.ForceMeshUpdate(true,true);LayoutRebuilder.ForceRebuildLayoutImmediate(layoutRoot);Canvas.ForceUpdateCanvases();}
            text.ForceMeshUpdate(true,true);
        }
        void RecordLayout(string language)
        {
            if(drivers.Count==0)return;
            bool checkedSelf=fitActive&&(selfFitter.horizontalFit!=ContentSizeFitter.FitMode.Unconstrained||selfFitter.verticalFit!=ContentSizeFitter.FitMode.Unconstrained),matches=true;
            if(checkedSelf)
            {
                if(selfFitter.horizontalFit!=ContentSizeFitter.FitMode.Unconstrained){float expected=selfFitter.horizontalFit==ContentSizeFitter.FitMode.PreferredSize?LayoutUtility.GetPreferredWidth(text.rectTransform):LayoutUtility.GetMinWidth(text.rectTransform);matches&=Mathf.Abs(text.rectTransform.rect.width-expected)<.05f;}
                if(selfFitter.verticalFit!=ContentSizeFitter.FitMode.Unconstrained){float expected=selfFitter.verticalFit==ContentSizeFitter.FitMode.PreferredSize?LayoutUtility.GetPreferredHeight(text.rectTransform):LayoutUtility.GetMinHeight(text.rectTransform);matches&=Mathf.Abs(text.rectTransform.rect.height-expected)<.05f;}
                Require(c,matches,identity+" original ContentSizeFitter output matches current preferred/minimum text "+language);
            }
            c.report.cycleLayouts.Add(new CycleLayoutObservation{identity=identity,source=c.sources.TryGetValue(text.GetInstanceID(),out var source)?source:"unresolved",target=c.targetIds.TryGetValue(text.GetInstanceID(),out var target)?target:text.name,language=language,drivers=string.Join(";",drivers.Select(driver=>driver.GetType().Name+":"+driver.name)),widthDriven=widthDriven,heightDriven=heightDriven,selfFitterChecked=checkedSelf,selfFitterMatches=matches,size=text.rectTransform.sizeDelta,preferred=new Vector2(LayoutUtility.GetPreferredWidth(text.rectTransform),LayoutUtility.GetPreferredHeight(text.rectTransform))});
        }
        // Each language may have its own authorized Inspector profile. Compare stable repeated
        // presentations, rather than incorrectly demanding that Chinese use the source rectangle.
        var states=new Dictionary<string,(string text,TMP_FontAsset font,Material material,Vector2 size,Vector2 position)>();
        foreach(string language in new[]{"ko","zh-Hans","zh-Hant","ja","en"})
        {
            PandaLocale.SetLanguage(language,false);SettleLayout();RecordLayout(language);CheckLineSpacing(language);
            states[language]=(text.text,text.font,text.fontSharedMaterial,text.rectTransform.sizeDelta,text.rectTransform.anchoredPosition);
        }
        var korean=states["ko"];
        Require(c,korean.font==originalFont&&korean.material==originalMaterial,identity+" Korean font/material restore");
        Require(c,(widthDriven||Mathf.Abs(korean.size.x-originalSizeDelta.x)<.001f)&&(heightDriven||Mathf.Abs(korean.size.y-originalSizeDelta.y)<.001f),identity+" Korean RectTransform size restore on axes not owned by authored layout controllers");
        foreach(string language in new[]{"ko","zh-Hans","zh-Hant","zh-Hans","zh-Hant","ja","en","ko",c.Language})
        {
            PandaLocale.SetLanguage(language,false);SettleLayout();CheckLineSpacing(language);var expected=states[language];
            Require(c,text.text==expected.text&&text.font==expected.font&&text.fontSharedMaterial==expected.material,identity+" active language text/font/material cycle "+language);
            Require(c,text.rectTransform.sizeDelta==expected.size&&text.rectTransform.anchoredPosition==expected.position,identity+" language Inspector geometry restore "+language);
            bool missing=resolver&&resolver.IsBound&&resolver.LastResults.Length>0&&resolver.LastResults.All(r=>r.Status==PandaLocale.TranslationStatus.MissingTranslation)
                ||label&&label.enabled&&label.LastResult!=null&&label.LastResult.Status==PandaLocale.TranslationStatus.MissingTranslation;
            if(missing)Require(c,text.text==korean.text&&text.font==originalFont&&text.fontSharedMaterial==originalMaterial,identity+" "+language+" Korean source font/material fallback");
        }
        var selected=states[c.Language];
        EN02SerializedLayout.SetDisplayActive(text.gameObject,false);PandaLocale.SetLanguage("ko",false);PandaLocale.SetLanguage(c.Language,false);EN02SerializedLayout.SetDisplayActive(text.gameObject,true);
        SettleLayout();CheckLineSpacing(c.Language);
        Require(c,text.text==selected.text&&text.font==selected.font&&text.rectTransform.sizeDelta==selected.size&&text.rectTransform.anchoredPosition==selected.position,identity+" hidden/reopen current language "+c.Language);
    }
    static void CloneTypography(GameObject root,EN02SerializedLayout owner)
    {
        foreach(var text in root.GetComponentsInChildren<TMP_Text>(true)){text.font=owner.CloneFont(text.font);text.fontSharedMaterial=text.font.material;}
        foreach(var label in root.GetComponentsInChildren<PandaLocalizedLabel>(true))
        {
            var so=new SerializedObject(label);foreach(var name in new[]{"englishFontOverride","japaneseFontOverride","simplifiedChineseFontOverride","traditionalChineseFontOverride"}){var property=so.FindProperty(name);if(property!=null&&property.objectReferenceValue is TMP_FontAsset font)property.objectReferenceValue=owner.CloneFont(font);}so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
    static string IndexPath(Transform item,Transform root){var parts=new List<int>();for(var p=item;p!=root;p=p.parent)parts.Add(p.GetSiblingIndex());parts.Reverse();return string.Join("/",parts);}
    static void RegisterPrefab(Context c,GameObject source,GameObject clone,string path)
    {
        var original=source.GetComponentsInChildren<TMP_Text>(true).ToDictionary(t=>IndexPath(t.transform,source.transform));
        foreach(var text in clone.GetComponentsInChildren<TMP_Text>(true))
        {
            string index=IndexPath(text.transform,clone.transform);
            if(original.TryGetValue(index,out var target))
            {
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(target,out string _,out long id);c.sources[text.GetInstanceID()]=path;
                c.targetIds[text.GetInstanceID()]=id!=0?id.ToString(CultureInfo.InvariantCulture):c.targetIds.TryGetValue(target.GetInstanceID(),out var sourceId)?sourceId:index;
            }
            else
            {
                var generated=text.GetComponentInParent<GachaAcquisitionBadge>(true);
                if(generated){c.sources[text.GetInstanceID()]=AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(generated));c.targetIds[text.GetInstanceID()]="generated:"+IndexPath(text.transform,generated.transform)+":"+text.name;}
                else{c.report.unresolvedTargets++;c.report.failures.Add("Unmapped runtime target "+path+"#"+index+" "+text.name);c.sources[text.GetInstanceID()]="unresolved:"+path;c.targetIds[text.GetInstanceID()]=index;}
            }
        }
    }
    static IEnumerable<TMP_Text> BoundTexts(GameObject root,string model=null)
    {
        foreach(var text in root.GetComponentsInChildren<TMP_Text>(true))
        {
            if(!text.isActiveAndEnabled)continue;var resolver=text.GetComponent<PandaEnglishResolver>();var label=text.GetComponent<PandaLocalizedLabel>();
            bool owned=resolver&&resolver.IsBound||label&&label.enabled&&label.LastResult!=null;if(!owned)continue;
            string identifier=resolver&&resolver.IsBound?resolver.DataIdentifier:label.DataIdentifier;
            if(model==null||!string.IsNullOrEmpty(identifier)&&identifier.Contains(model))yield return text;
        }
    }
    static void CheckShop(Context c)
    {
        var rows=((IEnumerable)CallStatic(typeof(EN02ShopChecks),"ReadRows")).Cast<object>().ToArray();c.report.shopModels=rows.Length;
        string[] kinds={"furniture","kitchen","recipe"};long[] controllers={576267120,200035608,276378050};long[] contents={1703428999,514066394,786272252};
        for(int index=0;index<kinds.Length;index++)
        using(var layout=EN02SerializedLayout.Build(Stage,controllers[index],c.host.transform,typeof(ScrollRect),typeof(UIFurnitureTab),typeof(UIKitchenTab),typeof(UIRecipeTab),typeof(UIStaffTab)))
        {
            c.Register(layout);Activate(layout);CallStatic(typeof(EN02ShopChecks),"AttributeSelectTab",layout,kinds[index]);
            var content=layout.Get<RectTransform>(contents[index]);Require(c,content!=null,"Actual shop Content missing "+kinds[index]);
            var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurant FoodType Slot.prefab");
            var cards=new List<UIRestaurantAdminFoodTypeSlot>();int callbacks=0;
            EN02SerializedLayout.SetDisplayActive(layout.Root,false);
            for(int slot=0;slot<9;slot++)
            {
                var clone=Object.Instantiate(source,content,false);CloneTypography(clone,layout);RegisterPrefab(c,source,clone,"Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurant FoodType Slot.prefab");
                var card=clone.GetComponent<UIRestaurantAdminFoodTypeSlot>();card.Init(()=>callbacks++);cards.Add(card);clone.SetActive(false);
            }
            var eligible=rows.Where(r=>Value(r,"kind")==kinds[index]).ToArray();var activeCard=cards[0];
            foreach(var size in Sizes)
            {
                c.SetSize(size);Activate(layout);CallStatic(typeof(EN02ShopChecks),"AttributeSelectTab",layout,kinds[index]);activeCard.gameObject.SetActive(true);
                foreach(var row in eligible)
                {
                    string id=Value(row,"id");CallStatic(typeof(EN02ShopChecks),"BindActualDetail",layout,row);CallStatic(typeof(EN02ShopChecks),"AttributeDetailPortrait",layout,row);
                    CallStatic(typeof(EN02ShopChecks),"AttributeBindCard",activeCard,row);EN02SerializedLayout.SetDisplayActive(layout.Root,true);layout.RefreshViewport();Canvas.ForceUpdateCanvases();
                    foreach(var text in BoundTexts(layout.Root,id))Measure(c,text,"shop-"+kinds[index],id);
                    foreach(var text in BoundTexts(layout.Root).Where(t=>t.GetComponent<PandaEnglishResolver>() is PandaEnglishResolver r&&r.IsBound&&r.DataIdentifier.StartsWith("category.food:",StringComparison.Ordinal)))Measure(c,text,"shop-attribute-"+kinds[index],id);
                    foreach(var text in BoundTexts(activeCard.gameObject))Measure(c,text,"shop-card-"+kinds[index],id);
                }
                if(kinds[index]=="recipe")
                {
                    var recipeA=eligible.Single(row=>Value(row,"id")=="FOOD32");var recipeB=eligible.First(row=>Value(row,"id")!="FOOD32");
                    var actualName=layout.Get<TMP_Text>(1313539711);
                    foreach(var row in new[]{recipeA,recipeB,recipeA,recipeA})
                    {
                        CallStatic(typeof(EN02ShopChecks),"BindActualDetail",layout,row);
                        string id=Value(row,"id");
                        foreach(string language in new[]{"ko","zh-Hans","zh-Hant","ja","en","zh-Hans","zh-Hant",c.Language})
                        {
                            PandaLocale.SetLanguage(language,false);
                            string compactKey=PandaEnglish.DataKey("recipe",id,"shortName");
                            bool useCompact=id=="FOOD32"&&(language!="zh-Hans"&&language!="zh-Hant"||PandaLocale.HasTranslation(language,compactKey));
                            string expectedKey=PandaEnglish.DataKey("recipe",id,useCompact?"shortName":"name");
                            string expected=PandaEnglish.DataText("recipe",id,useCompact?"shortName":"name",Value(row,"name"));
                            var resolver=actualName.GetComponent<PandaEnglishResolver>();
                            var label=actualName.GetComponent<PandaLocalizedLabel>();
                            var results=resolver&&resolver.IsBound?resolver.LastResults:label&&label.LastResult!=null?new[]{label.LastResult}:Array.Empty<PandaLocale.LocalizationResult>();
                            Require(c,actualName.text==expected&&results.Any(result=>result.Key==expectedKey),"Actual recipe selector key reevaluation "+id+" "+language+": "+expectedKey);
                        }
                    }
                    EN02SerializedLayout.SetDisplayActive(actualName.gameObject,false);PandaLocale.SetLanguage("ja",false);PandaLocale.SetLanguage(c.Language,false);EN02SerializedLayout.SetDisplayActive(actualName.gameObject,true);
                    Require(c,actualName.text==PandaEnglish.DataText("recipe","FOOD32",PandaLocale.HasTranslation(c.Language,PandaEnglish.DataKey("recipe","FOOD32","shortName"))?"shortName":"name",Value(recipeA,"name")),"Actual recipe selector hidden locale/reentry");
                    Measure(c,actualName,"recipe-name-selection-reuse","FOOD32");
                }
                foreach(var row in new[]{eligible[0],eligible[eligible.Length-1],eligible[0],eligible[0]})CallStatic(typeof(EN02ShopChecks),"AttributeBindCard",activeCard,row);
                var cardName=Read<TMP_Text>(activeCard,"_nameText");string field=UIRestaurantAdminSlot.GetDisplayNameField(kinds[index],Value(eligible[0],"id"));
                Require(c,cardName.text==PandaEnglish.DataText(kinds[index],Value(eligible[0],"id"),field,Value(eligible[0],"name")),"Shop A→B→A/same-data "+kinds[index]);CheckCycle(c,cardName,"shop-card "+kinds[index]);
                activeCard.SetLock(null,"???");PandaLocale.SetLanguage("ko",false);PandaLocale.SetLanguage(c.Language,false);Require(c,cardName.text=="???","Locked card retained name "+kinds[index]);
                var categoryRows=eligible.Where(r=>kinds[index]=="furniture"?(FurnitureType)Read(r,"furnitureType")==FurnitureType.Table2
                    :kinds[index]=="kitchen"?(KitchenUtensilType)Read(r,"kitchenType")==KitchenUtensilType.Burner2
                    :(FoodType)Read(r,"food")==FoodType.Natural).ToArray();
                if(categoryRows.Length==0)throw new InvalidOperationException("No representative production shop category "+kinds[index]);
                var selected=kinds[index]=="furniture"?categoryRows.FirstOrDefault(r=>Value(r,"id")=="TABLE14_02")??categoryRows[Math.Min(4,categoryRows.Length-1)]:categoryRows[Math.Min(4,categoryRows.Length-1)];
                var sameFloor=categoryRows.Where(r=>Read(r,"floor").Equals(Read(selected,"floor"))).ToArray();
                int selectedIndex=Array.IndexOf(sameFloor,selected),start=Math.Max(0,Math.Min(selectedIndex-4,sameFloor.Length-cards.Count));
                var displayed=sameFloor.Skip(start).Take(cards.Count).ToArray();
                for(int slot=0;slot<cards.Count;slot++){cards[slot].gameObject.SetActive(slot<displayed.Length);if(slot<displayed.Length)CallStatic(typeof(EN02ShopChecks),"AttributeBindCard",cards[slot],displayed[slot]);}
                CallStatic(typeof(EN02ShopChecks),"BindActualDetail",layout,selected);CallStatic(typeof(EN02ShopChecks),"AttributeDetailPortrait",layout,selected);
                EN02SerializedLayout.SetDisplayActive(layout.Root,true);LayoutRebuilder.ForceRebuildLayoutImmediate(content);layout.RefreshViewport();
                foreach(var text in BoundTexts(layout.Root))Measure(c,text,"shop-full-"+kinds[index],Value(selected,"id"));
                c.Capture("shop-"+kinds[index]);
                foreach(var card in cards.Skip(1))card.gameObject.SetActive(false);
            }
            foreach(var text in BoundTexts(layout.Root).Where(t=>!t.GetComponentInParent<UIRestaurantAdminSlot>()).ToArray())CheckCycle(c,text,"shop-detail "+kinds[index]+" "+text.name);
            foreach(var row in eligible)if(Read(row,"model") is Object model&&model)Object.DestroyImmediate(model);
        }
    }
    static void CheckStaffAndGacha(Context c)
    {
        var owned=new List<Object>();var rows=((IEnumerable)CallStatic(typeof(EN02StaffChecks),"LoadRows",owned)).Cast<object>().ToArray();
        c.report.staffModels=rows.Count(r=>Value(r,"kind")=="staff");c.report.skinModels=rows.Count(r=>Value(r,"kind")=="staffskin");c.report.itemModels=rows.Count(r=>Value(r,"kind")=="item");
        try
        {
            using(var layout=EN02SerializedLayout.BuildAtRect(Stage,322187145,c.host.transform,typeof(UIGachaCard),typeof(UIItemStar)))
            {
                c.Register(layout);Activate(layout);var view=layout.Get<UIGachaCard>(322187146);view.Init();
                foreach(var size in Sizes)
                {
                    c.SetSize(size);layout.RefreshViewport();
                    foreach(var row in rows)
                    {
                        var data=Read<GachaData>(row,"data");Call(view,"SetName",data);Call(view,"SetDescription",data);view.SetLocalizedEffect(data,1,data is GachaItemData item&&item.MaxLevel<=1);
                        if(data is GachaItemData||data is GachaStaffData){Call(view,"SetType",data);Measure(c,Read<TMP_Text>(view,"_typeText"),"gacha-detail-type",data.Id);}
                        foreach(var text in BoundTexts(layout.Root,Value(row,"id")))Measure(c,text,"gacha-detail",Value(row,"id"),actualProductionConnection:Value(row,"kind")!="staffskin");
                    }
                    var longest=rows.Where(r=>Read<GachaData>(r,"data") is GachaStaffData).OrderByDescending(r=>PandaEnglish.DataText(Value(r,"kind"),Value(r,"id"),"description",Value(r,"description")).Length).First();var shown=Read<GachaData>(longest,"data");
                    Call(view,"SetName",shown);Call(view,"SetDescription",shown);Call(view,"SetImage",shown);Call(view,"UpdateFrame",shown);Call(view,"SetType",shown);view.SetLocalizedEffect(shown,1,shown is GachaItemData capturedItem&&capturedItem.MaxLevel<=1);c.Capture("gacha-detail");
                    view.SetCustomerTypePresentation();Measure(c,Read<TMP_Text>(view,"_typeText"),"gacha-detail-customer-type","customer");
                }
                foreach(var row in new[]{rows[0],rows[rows.Length-1],rows[0],rows[0]}){Call(view,"SetName",Read<GachaData>(row,"data"));Call(view,"SetDescription",Read<GachaData>(row,"data"));}
                foreach(var text in BoundTexts(layout.Root))CheckCycle(c,text,"gacha reuse "+text.name);
            }
            c.report.limitations.Add("Current source-flow excludes the unreferenced skin-machine common/detail consumers (60 names,60 descriptions,4 effects) and equivalent result-slot skin consumers, plus the retired result-slot canonical staff description92. These340 connections remain measured as stress only. Active staff acquisition captions/name/effect/type, all104 item consumers, owned-skin names and92 default staff-skin names remain actual.");
            CheckStaffDetails(c,rows);
        }
        finally{foreach(var model in owned)if(model)Object.DestroyImmediate(model);}
    }
    static void CheckStaffDetails(Context c,object[] rows)
    {
        var staff=rows.Where(r=>Value(r,"kind")=="staff").ToArray();
        using(var layout=EN02SerializedLayout.Build(Stage,377949160,c.host.transform,typeof(UIStaff),typeof(UIStaffPreview),typeof(UIStaffSelectSlot),typeof(UIItemStar)))
        {
            c.Register(layout);Activate(layout);
            // Allow only the ancestor UIStaff presentation component so the visible header and selected model stay in the same actual role. No Init/list/ownership path executes.
            var staffController=layout.Get<UIStaff>(377949160);Require(c,staffController,"Exact staff ancestor controller377949160 must be hydrated");if(!staffController)throw new InvalidOperationException("Missing authored staff header presenter");
            CallStatic(typeof(EN02DialogueChecks),"SetFixtureField",staffController,"_currentFloorType",ERestaurantFloorType.Floor1);Call(staffController,"UpdateFloorUI");var roleHeader=layout.Get<TMP_Text>(466233421);Require(c,roleHeader,"Exact staff role header466233421");
            var view=layout.Get<UIStaffPreview>(391691775);Call(view,"ApplyOwnedTextStyle");
            foreach(string name in new[]{"_usingButton","_buyButton","_notEnoughMoneyButton","_scoreButton","_equipButton","_equipTextGroup"}){var field=Read<Component>(view,name);if(field)field.gameObject.SetActive(false);}
            layout.Get<RectTransform>(1566447252).gameObject.SetActive(false);
            foreach(var size in Sizes)
            {
                c.SetSize(size);layout.RefreshViewport();
                foreach(var row in staff)
                {
                    var data=Read<GachaStaffData>(row,"data").StaffData;var role=(EquipStaffType)Enum.Parse(typeof(EquipStaffType),StaffDataManager.GetStaffGroupTypeFromData(data).ToString());Call(staffController,"SetRolePresentation",role);Open(roleHeader.transform,layout.Root.transform);Require(c,roleHeader.text==Utility.StaffTypeStringConverter(role),"Staff preview/header selected role "+data.Id);Measure(c,roleHeader,"staff-owned-header",data.Id);var select=Read<UIStaffSelectSlot>(view,"_selectGroup");select.SetName(data);select.SetSprite(data.ThumbnailSprite);
                    PandaEnglish.BindData(Read<TMP_Text>(view,"_descriptionText"),"staff",data.Id,"description",data.Description);
                    foreach(int level in new[]{1,data.GetRuntimeLevel(1000000)}.Distinct())
                    {
                        PandaEnglish.BindResolver(Read<UITextAndText>(view,"_staffEffectGroup").Text2,data.Id,()=>Utility.GetStaffEffectDescription(data,level));
                        PandaEnglish.BindResolver(Read<UITextAndText>(view,"_skillGroup").Text2,data.Id,()=>Utility.GetStaffSkillDescription(data));
                        foreach(var text in BoundTexts(layout.Root,data.Id))Measure(c,text,"staff-owned",data.Id);
                    }
                }
                c.Capture("staff-owned");
            }
            foreach(var text in BoundTexts(layout.Root))CheckCycle(c,text,"staff owned "+text.name);
            view.SetUnownedPresentation();PandaLocale.SetLanguage("ko",false);PandaLocale.SetLanguage(c.Language,false);Require(c,Read<TMP_Text>(view,"_descriptionText").text=="???","Unowned staff retained description.");
        }
        using(var layout=EN02SerializedLayout.Build(Stage,100977339,c.host.transform,typeof(UIStaffSkin)))
        {
            c.Register(layout);layout.Get<RectTransform>(532797016)?.gameObject.SetActive(false);Activate(layout);Open(layout.Get<UIStaffSkin>(100977339).transform,layout.Root.transform);var view=layout.Get<UIStaffSkin>(100977339);
            foreach(var size in Sizes)
            {
                c.SetSize(size);layout.RefreshViewport();
                var roleText=Read<TMP_Text>(view,"_typeText");Require(c,roleText==layout.Get<TMP_Text>(621815183),"Exact owned-skin role header target621815183");
                foreach(var staffRow in staff)
                {
                    var staffData=Read<GachaStaffData>(staffRow,"data").StaffData;var role=StaffDataManager.GetStaffGroupTypeFromData(staffData);
                    view.SetRolePresentation(role);view.SetViewData(staffData.Name,staffData.Description,Utility.GetStaffSkinEffectDescription(null),staffData.ThumbnailSprite);Call(view,"BindStaffText",staffData);EN02SerializedLayout.SetDisplayActive(layout.Root,true);
                    Require(c,roleText.text==Utility.StaffTypeStringConverter(role),"Default staff skin role/model "+staffData.Id);
                    foreach(var text in BoundTexts(layout.Root))Measure(c,text,"staff-default-skin-description",staffData.Id);
                    Call(view,"ArrowButtonClicked");EN02SerializedLayout.SetDisplayActive(layout.Root,true);foreach(var text in BoundTexts(layout.Root))Measure(c,text,"staff-default-skin-effect",staffData.Id);
                    Call(view,"ArrowButtonClicked");EN02SerializedLayout.SetDisplayActive(layout.Root,true);
                }
                foreach(var row in rows.Where(r=>Value(r,"kind")=="staffskin"))
                {
                    var data=Read<StaffSkinData>(row,"data");
                    var equippedStaff=staff.Select(r=>Read<GachaStaffData>(r,"data").StaffData).Single(r=>r.Id==data.EquipId);var role=StaffDataManager.GetStaffGroupTypeFromData(equippedStaff);view.SetRolePresentation(role);
                    view.SetViewData(data.Name,data.Description,Utility.GetStaffSkinEffectDescription(data),data.ThumbnailSprite);
                    Call(view,"BindSkinText",data);EN02SerializedLayout.SetDisplayActive(layout.Root,true);Require(c,roleText.text==Utility.StaffTypeStringConverter(role),"Owned skin role/model "+data.Id+"/"+equippedStaff.Id);Measure(c,roleText,"staff-skin-role",data.Id);
                    Require(c,Read<GameObject>(view,"_descriptionGroup").activeSelf&&!Read<GameObject>(view,"_effectGroup").activeSelf,"Skin description/effect groups overlap after SetViewData "+data.Id);
                    foreach(var text in BoundTexts(layout.Root,data.Id))Measure(c,text,"staff-skin-description",data.Id);
                    Call(view,"ArrowButtonClicked");EN02SerializedLayout.SetDisplayActive(layout.Root,true);
                    Require(c,!Read<GameObject>(view,"_descriptionGroup").activeSelf&&Read<GameObject>(view,"_effectGroup").activeSelf,"Skin description/effect groups overlap after production arrow "+data.Id);
                    foreach(var text in BoundTexts(layout.Root,data.Id))Measure(c,text,"staff-skin-effect",data.Id);
                    Call(view,"ArrowButtonClicked");EN02SerializedLayout.SetDisplayActive(layout.Root,true);
                }
                c.Capture("staff-skin-description-no-account-list");
                Call(view,"ArrowButtonClicked");EN02SerializedLayout.SetDisplayActive(layout.Root,true);c.Capture("staff-skin-effect-no-account-list");
                Call(view,"ArrowButtonClicked");EN02SerializedLayout.SetDisplayActive(layout.Root,true);
            }
        }
        c.report.limitations.Add("Owned-skin detail uses actual SetViewData and BindSkinText, its extracted pure SetRolePresentation for each EquipId staff role, and actual BindStaffText for all92 default staff models, then the production ArrowButtonClicked method to measure description and effect separately. Each state asserts mutually exclusive groups; hidden text is never force-enabled. The named no-account-list captures intentionally leave the right ownership list empty: SetSkinList/Show/Init and account-dependent skin selection are not executed. Owned/default list names are measured separately on their actual saved UIStaffSkinSlot targets.");
        using(var layout=EN02SerializedLayout.Build(Stage,22286332,c.host.transform,typeof(UIManagementStaffPreview)))
        {
            c.Register(layout);Activate(layout);Open(layout.Get<UIManagementStaffPreview>(22286332).transform,layout.Root.transform);layout.Get<RectTransform>(322736267)?.gameObject.SetActive(false);var view=layout.Get<UIManagementStaffPreview>(22286332);
            foreach(var size in Sizes){c.SetSize(size);layout.RefreshViewport();foreach(var row in staff){var data=Read<GachaStaffData>(row,"data").StaffData;foreach(int level in new[]{1,data.GetRuntimeLevel(1000000)}.Distinct()){view.SetLocalizedPresentation(data,level);foreach(var text in BoundTexts(layout.Root))Measure(c,text,"staff-management",data.Id);}}c.Capture("staff-management");}
        }
    }
    static void CheckDialogue(Context c,Input input)
    {
        var rows=((IEnumerable)CallStatic(typeof(EN02DialogueChecks),"ReadRows")).Cast<object>().ToArray();
        c.report.customerModels=rows.Count(r=>Value(r,"kind")=="customer");c.report.customerSkinModels=rows.Count(r=>Value(r,"kind")=="customerskin");
        try
        {
            foreach(string kind in new[]{"customer","customerskin"})
            using(var layout=EN02SerializedLayout.Build(Stage,kind=="customer"?374513488:1165284624,c.host.transform))
            {
                c.Register(layout);Activate(layout);CallStatic(typeof(EN02DialogueChecks),"SelectCustomerPanel",layout,kind=="customerskin");
                foreach(var size in Sizes)
                {
                    c.SetSize(size);layout.RefreshViewport();
                    foreach(var row in rows.Where(r=>Value(r,"kind")==kind))
                    {
                        string id=Value(row,"id");var name=layout.Get<TMP_Text>(kind=="customer"?1796706734:479566167);var description=layout.Get<TMP_Text>(kind=="customer"?676675745:1504961070);
                        PandaEnglish.BindData(name,kind,id,"name",Value(row,"name"));Open(name.transform,layout.Root.transform);
                        if(!string.IsNullOrEmpty(Value(row,"description"))){PandaEnglish.BindData(description,kind,id,"description",Value(row,"description"));Open(description.transform,layout.Root.transform);}else PandaEnglish.Clear(description);
                        CallStatic(typeof(EN02DialogueChecks),"BindCustomerDetails",layout,row,size,new EN02DialogueChecks.Report(),false);
                        foreach(var text in BoundTexts(layout.Root))Measure(c,text,kind,id);
                    }
                    c.Capture(kind+"-detail");
                }
                foreach(var text in BoundTexts(layout.Root))CheckCycle(c,text,kind+" "+text.name);
            }
            string path="Assets/Resources/UI/UIPopup.prefab";
            using(var layout=EN02SerializedLayout.BuildAtRect(path,RootRect(path),c.host.transform,typeof(UIPopup)))
            {
                c.Register(layout);Activate(layout);var view=layout.Objects.Values.OfType<UIPopup>().Single();view.Init();Activate(layout);
                var entries=((IEnumerable)CallStatic(typeof(EN02DialogueChecks),"ReadEntries")).Cast<object>().Where(e=>Value(e,"key").StartsWith("customer.encounter.",StringComparison.Ordinal)).ToArray();
                var customers=rows.Where(r=>Value(r,"kind")=="customer").ToArray();int encounterCallbacks=0;
                var portraitSprites=new[]{"CustomerData/Sprites/NormalCustomer/Sprite","CustomerData/Sprites/SpecialCustomer","CustomerData/Sprites/GatecrasherCustomer"}.SelectMany(p=>Resources.LoadAll<Sprite>(p)).ToArray();
                foreach(var size in Sizes)
                {
                    c.SetSize(size);layout.RefreshViewport();
                    foreach(var entry in entries)
                    {
                        var customer=customers.Single(r=>Value(entry,"key").StartsWith("customer.encounter."+Value(r,"id")+".",StringComparison.Ordinal));
                        string customerId=Value(customer,"id");
                        // Same thumbnail lookup and normal-customer body fallback as CustomerDataManager233-259/442-450; no account/manager is initialized.
                        var matchingPortraits=portraitSprites.Where(s=>Utility.CutStringUpToChar(s.name,'_').ToUpperInvariant()==customerId.ToUpperInvariant()).ToArray();
                        var portrait=matchingPortraits.FirstOrDefault(s=>s.name.Contains("썸네일"))??matchingPortraits.FirstOrDefault(s=>!s.name.Contains("썸네일")&&!s.name.Contains("터치")&&!s.name.Contains("반응"));
                        Require(c,portrait!=null,"Encounter customer resource portrait "+customerId);if(!portrait)continue;
                        // Final pure display pose of the actual encounter presenter; PopupManager/account callbacks are absent.
                        Call(view,"ShowInternal",Value(customer,"name"),Value(entry,"korean"),portrait,true,true,true);
                        view.SetEncounterLocalizedText(Value(customer,"name"),Value(entry,"korean"),Value(customer,"id"),Value(entry,"key"));view.SetButton1("확인",()=>encounterCallbacks++);EN02SerializedLayout.SetDisplayActive(layout.Root,true);
                        Require(c,!Read<UIButtonAndText>(view,"_button2").gameObject.activeSelf&&Read<Image>(view,"_encounterPortrait").gameObject.activeSelf,"Actual encounter must show one confirm and its portrait");
                        foreach(var text in BoundTexts(layout.Root))Measure(c,text,"customer-encounter",Value(customer,"id"));
                    }
                    c.Capture("customer-encounter");
                }
                Require(c,encounterCallbacks==0,"Encounter display must never invoke confirmation/account callback");
                c.report.limitations.Add("Encounter full-frame calls the existing ShowInternal with isEncounter=true and immediate=true to capture its final native0.82 pose, portrait and exact encounter text Rects, followed by SetEncounterLocalizedText and only SetButton1 as PopupManager114-115 does. No PopupManager, confirmation, seen-state write or tween progression is executed.");
            }
        }
        finally
        {
            foreach(var row in rows)foreach(string field in new[]{"skin","effectModel"})if(Read(row,field) is Object model&&model)Object.DestroyImmediate(model);
        }
    }
    static void CheckPublicStates(Context c)
    {
        // Production staff inspection uses UIStaffGacha.ResultCard; fairy inspection uses UIItemGacha's child card.
        long[] controllers={1965755068,1346693520};long[] rects={1965755067,1346693519};
        var owned=new List<Object>();var rows=((IEnumerable)CallStatic(typeof(EN02StaffChecks),"LoadRows",owned)).Cast<object>().ToArray();
        try
        {
            for(int family=0;family<controllers.Length;family++)
            using(var template=EN02SerializedLayout.Build(Stage,controllers[family],c.host.transform,typeof(UIGachaCard),typeof(UIItemStar)))
            {
                c.Register(template);template.Root.SetActive(false);var source=template.Get<UIGachaCard>(controllers[family]);
                GameObject inspectionCanvas=null;Transform popupParent=c.host.transform;
                if(family==1)
                {
                    inspectionCanvas=(GameObject)typeof(EnhancementFairyHabitat).GetMethod("CreateItemInspectionCanvas",Private).Invoke(null,new object[]{c.host.transform});
                    inspectionCanvas.transform.SetParent(null,false);var canvas=inspectionCanvas.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=c.camera;canvas.planeDistance=1;popupParent=inspectionCanvas.transform;
                }
                try
                {
                    if(c.Language!="ja")
                    {
                        // Reproduce the real risk: clone an already Japanese-rendered authored
                        // template, then use the production card clone/presenter in Chinese.
                        PandaLocale.SetLanguage("ja",false);EN02SerializedLayout.SetDisplayActive(template.Root,true);
                        var seed=Read<GachaData>(rows.First(r=>Value(r,"kind")== (family==0?"staff":"item")),"data");
                        Call(source,"SetName",seed);Call(source,"SetDescription",seed);Call(source,"SetType",seed);
                        foreach(var text in BoundTexts(template.Root)){text.ForceMeshUpdate(true,true);Require(c,!text.GetComponent<PandaLocalizedLabel>()||text.GetComponent<PandaLocalizedLabel>().OriginalFont,"Japanese template retains original font provenance");}
                        EN02SerializedLayout.SetDisplayActive(template.Root,false);
                    }
                    using(var popup=new GachaResultCardPopup(popupParent,source))
                    {
                        if(c.Language!="ja"){c.report.japaneseTemplateClones++;PandaLocale.SetLanguage(c.Language,false);}
                        var card=popup.Card;RegisterPrefab(c,source.gameObject,card.gameObject,Stage+"#"+rects[family]);
                        foreach(var size in Sizes)
                        {
                            c.SetSize(size);if(inspectionCanvas)typeof(CanvasScaler).GetMethod("Handle",Private).Invoke(inspectionCanvas.GetComponent<CanvasScaler>(),null);Canvas.ForceUpdateCanvases();c.camera.Render();Canvas.ForceUpdateCanvases();
                            if(family==0)foreach(var row in rows.Where(r=>Value(r,"kind")=="staff"))foreach(bool isNew in new[]{true,false})
                            {
                                var data=Read<GachaStaffData>(row,"data");var acquisition=(StaffGachaAcquisitionItem)CallStatic(typeof(EN02StaffChecks),"Acquisition",row,isNew);
                                Require(c,popup.ShowStaff(data,acquisition),"Shared staff popup production template rejected "+data.Id);EN02SerializedLayout.SetDisplayActive(card.gameObject,true);CheckBadgeSourceRole(c,card.gameObject,Read<TMP_Text>(card,"_nameText"));
                                foreach(var text in BoundTexts(card.gameObject))Measure(c,text,"shared-result-popup",data.Id+":"+isNew);
                            }
                            else foreach(var row in rows.Where(r=>Value(r,"kind")=="item"&&EnhancementFairyCatalog.IsEligible(Read<GachaItemData>(r,"data"))))
                            {
                                var data=Read<GachaItemData>(row,"data");Call(card,"SetName",data);Call(card,"SetDescription",data);Call(card,"SetImage",data);Call(card,"SetType",data);card.SetLocalizedEffect(data,1,data.MaxLevel<=1);Call(popup,"Show");EN02SerializedLayout.SetDisplayActive(card.gameObject,true);
                                foreach(var text in BoundTexts(card.gameObject))Measure(c,text,"fairy-inspection-pure-display",data.Id);
                            }
                            c.Capture(family==0?"shared-staff-inspection":"fairy-inspection");foreach(var text in BoundTexts(card.gameObject))CheckCycle(c,text,"inspection "+controllers[family]+" "+text.name);
                            popup.Hide();Require(c,!popup.IsOpen,"Popup close state "+controllers[family]);
                        }
                    }
                }
                finally{PandaLocale.SetLanguage(c.Language,false);if(inspectionCanvas)Object.DestroyImmediate(inspectionCanvas);}
            }
        }
        finally{foreach(var model in owned)if(model)Object.DestroyImmediate(model);}
        c.report.limitations.Add("Staff inspection uses its exact Stage1 UIStaffGacha.ResultCard1965755068/template rect1965755067; fairy inspection uses UIItemGacha child1346693520/rect1346693519 selected by EnhancementFairyHabitat578. Both retain original465.3758x617.4697 card geometry. Staff ShowStaff is presentation-only; fairy ShowItem reads UserInfo and was not called, so actual current-item pure setters are measured without account access. Fairy normal touch/navigation remains unverified.");
    }
    static void ItemPortrait(Context c,object view,GachaItemData data)
    {
        var image=Read<Image>(view,"_itemImage");image.gameObject.SetActive(true);PandaLocalizedImage.SetSprite(image,data.Sprite);Utility.ChangeImagePivot(image);
        Require(c,data.Sprite!=null&&image.sprite==PandaLocalizedImage.ForCurrentLanguage(data.Sprite)&&(!image.GetComponent<PandaLocalizedImage>()||image.GetComponent<PandaLocalizedImage>().SourceSprite==data.Sprite),"Actual item localized sprite/source "+data.Id);Call(view,"SetStar",data.Rank);
        Read<UIImageAndText>(view,"_addScoreLayout").SetText(data.AddScore.ToString(CultureInfo.InvariantCulture));
        Read<UIImageAndText>(view,"_tipPerMinuteLayout").SetText(Utility.ConvertToMoney(data.TipPerMinute));
    }
    static void CheckUpgradesAndItems(Context c)
    {
        var owned=new List<Object>();var rows=((IEnumerable)CallStatic(typeof(EN02StaffChecks),"LoadRows",owned)).Cast<object>().ToArray();
        try
        {
            using(var layout=EN02SerializedLayout.Build(Stage,1313815452,c.host.transform,typeof(UIStaffUpgrade),typeof(UIUpgradeStaffLevelArea)))
            {
                c.Register(layout);Activate(layout);CallStatic(typeof(EN02StaffChecks),"Isolate",layout,1313815451L);var view=layout.Get<UIStaffUpgrade>(1313815452);
                foreach(string name in new[]{"_upgradeButton","_notEnoughMoneyButton","_notEnoughDiaButton","_scoreButton"})Read<Component>(view,name).gameObject.SetActive(false);
                foreach(var size in Sizes)
                {
                    c.SetSize(size);layout.RefreshViewport();view.SetUnavailablePresentation();foreach(var text in BoundTexts(layout.Root))Measure(c,text,"staff-upgrade-unavailable","empty");
                    foreach(var row in rows.Where(r=>Value(r,"kind")=="staff"))
                    {
                        var data=Read<GachaStaffData>(row,"data").StaffData;
                        foreach(int level in new[]{1,data.GetRuntimeLevel(1000000)}.Distinct()){view.SetLocalizedPresentation(data,level,!data.IsMaxLevel(level)&&data.UpgradeEnable(level));foreach(var text in BoundTexts(layout.Root))Measure(c,text,"staff-upgrade",data.Id);}
                    }
                    c.Capture("staff-upgrade");
                }
            }
            long[] controllers={322736268,1921264920,2033563515,519369031};long[] roots={322736267,1921264917,2033563514,519369030};
            for(int index=0;index<controllers.Length;index++)
            using(var layout=EN02SerializedLayout.Build(Stage,controllers[index],c.host.transform,typeof(UIPictorialBookGachaItemView),typeof(UIItemPreview),typeof(UIItemStar)))
            {
                c.Register(layout);Activate(layout);CallStatic(typeof(EN02StaffChecks),"Isolate",layout,roots[index]);bool simple=index==3;
                object view=simple?(object)layout.Get<UIItemPreview>(controllers[index]):layout.Get<UIPictorialBookGachaItemView>(controllers[index]);
                foreach(var size in Sizes)
                {
                    c.SetSize(size);layout.RefreshViewport();
                    foreach(var row in rows.Where(r=>Value(r,"kind")=="item"))
                    {
                        var data=Read<GachaItemData>(row,"data");foreach(int level in new[]{1,Math.Max(1,data.MaxLevel)}.Distinct())
                        {
                            if(simple)((UIItemPreview)view).SetLocalizedPresentation(data,level,level>=data.MaxLevel);else((UIPictorialBookGachaItemView)view).SetLocalizedPresentation(data,level,level>=data.MaxLevel,true);
                            ItemPortrait(c,view,data);foreach(var text in BoundTexts(layout.Root))Measure(c,text,"item-detail-"+controllers[index],data.Id);
                        }
                        if(!simple)foreach(var count in new[]{new Vector2Int(0,99),new Vector2Int(99,99),new Vector2Int(999999,0)})
                        {((UIPictorialBookGachaItemView)view).SetUpgradeCountPresentation(data,count.y,count.x);foreach(var text in BoundTexts(layout.Root))Measure(c,text,"item-upgrade-quantity",data.Id);}
                    }
                    var representative=Read<GachaItemData>(rows.First(r=>Value(r,"kind")=="item"),"data");
                    if(simple)((UIItemPreview)view).SetLocalizedPresentation(representative,1,false);else{((UIPictorialBookGachaItemView)view).SetLocalizedPresentation(representative,1,false,true);((UIPictorialBookGachaItemView)view).SetUpgradeCountPresentation(representative,10,1);Read<GameObject>(view,"_blackImage").SetActive(false);}
                    ItemPortrait(c,view,representative);c.Capture("item-detail-"+controllers[index]);
                    if(!simple){var data=Read<GachaItemData>(rows.First(r=>Value(r,"kind")=="item"),"data");((UIPictorialBookGachaItemView)view).SetLocalizedPresentation(data,0,false,false);PandaLocale.SetLanguage("ko",false);PandaLocale.SetLanguage(c.Language,false);Require(c,Read<TMP_Text>(view,"_itemNameText").text=="???","Unowned item leaked owned text "+controllers[index]);}
                }
            }
        }
        finally{foreach(var model in owned)if(model)Object.DestroyImmediate(model);}
        var shopRows=((IEnumerable)CallStatic(typeof(EN02ShopChecks),"ReadRows")).Cast<object>().Where(r=>Value(r,"kind")=="recipe").ToArray();
        using(var layout=EN02SerializedLayout.Build(Stage,443104381,c.host.transform,typeof(UIRecipeUpgrade),typeof(UIUpgradeAreaGroup)))
        using(var detail=EN02SerializedLayout.Build(Stage,276378050,c.host.transform))
        {
            detail.Root.SetActive(false);c.Register(layout);Activate(layout);
            foreach(var size in Sizes){c.SetSize(size);layout.RefreshViewport();foreach(var row in shopRows){CallStatic(typeof(EN02ShopChecks),"BindActualDetail",detail,row);foreach(int level in new[]{1,9,10}){CallStatic(typeof(EN02ShopChecks),"BindUpgrade",layout,row,level);foreach(var text in BoundTexts(layout.Root))Measure(c,text,"recipe-upgrade",Value(row,"id"));}}c.Capture("recipe-upgrade");}
        }
        foreach(var row in shopRows)if(Read(row,"model") is Object model&&model)Object.DestroyImmediate(model);
    }
    static void CheckExchange(Context c)
    {
        var owned=new List<Object>();var rows=((IEnumerable)CallStatic(typeof(EN02StaffChecks),"LoadRows",owned)).Cast<object>().ToArray();
        var owner=new GameObject("JA01 retained exchange",typeof(RectTransform));owner.transform.SetParent(c.host.transform,false);owner.SetActive(false);
        owner.hideFlags=HideFlags.HideAndDontSave;
        var ownerRect=(RectTransform)owner.transform;ownerRect.anchorMin=Vector2.zero;ownerRect.anchorMax=Vector2.one;ownerRect.sizeDelta=Vector2.zero;
        var source=Resources.Load<TokenExchangeView>(TokenExchangeView.PrefabResourcePath);var view=Object.Instantiate(source,owner.transform,false);RegisterPrefab(c,source.gameObject,view.gameObject,AssetDatabase.GetAssetPath(source));CloneTypography(view.gameObject,c.fontOwner);
        foreach(var child in owner.GetComponentsInChildren<Transform>(true))child.gameObject.hideFlags=HideFlags.HideAndDontSave;
        var theme=Object.Instantiate(GachaCollectionUiTheme.Load());theme.Font=c.fontOwner.CloneFont(theme.Font);theme.SoldOutFont=c.fontOwner.CloneFont(theme.SoldOutFont);
        try
        {
            view.gameObject.SetActive(false);view.ConfigureEditorOwnedPresentation("JA01",owner);
            var snapshot=new TokenExchangeSnapshot{PandaTokens=999999999,DisplayVersion=1,RemainingRefreshes=3,CanRefresh=true};int purchases=0,reads=0;
            Require(c,view.Bind(theme,()=>{reads++;return snapshot;},(id,version,done)=>purchases++,null),"Exchange Bind "+view.ConfigurationError);
            owner.SetActive(true);view.SetVisible(true);EN02SerializedLayout.SetDisplayActive(owner,true);view.TickPresentation(Time.realtimeSinceStartup+100);Call(view,"OnEnable");
            var settings=Resources.Load<GachaEconomySettings>("GachaEconomySettings");var offers=rows.Where(r=>Value(r,"kind")=="item"||Value(r,"kind")=="staff"&&GachaEconomyService.CanPurchaseStaff(Read<GachaData>(r,"data").Rank)).ToArray();
            foreach(var size in Sizes)
            {
                c.SetSize(size);
                foreach(var row in offers)
                {
                    var data=Read<GachaData>(row,"data");snapshot.Products=new[]{new TokenExchangeProductView{Id=Value(row,"kind")+":"+data.Id,DataKind=Value(row,"kind"),DataId=data.Id,Name=data.Name,Description=data.Description,Sprite=data.ThumbnailSprite?data.ThumbnailSprite:data.Sprite,Quantity=1,Price=Value(row,"kind")=="staff"?GachaEconomyService.StaffPrice(data.Rank):settings.ItemPrice(data.Rank),CanPurchase=true,Availability=TokenExchangeAvailability.Available,Rank=data.Rank}};
                    view.Refresh();foreach(var text in BoundTexts(view.gameObject))Measure(c,text,"token-exchange",data.Id);
                }
                foreach(var availability in new[]{TokenExchangeAvailability.Owned,TokenExchangeAvailability.InsufficientTokens,TokenExchangeAvailability.Busy,TokenExchangeAvailability.Unavailable,TokenExchangeAvailability.SoldOut})
                {
                    var row=offers.First(r=>Value(r,"kind")=="staff");var data=Read<GachaData>(row,"data");snapshot.Busy=availability==TokenExchangeAvailability.Busy;
                    snapshot.Products=new[]{new TokenExchangeProductView{Id="state:"+data.Id,DataKind="staff",DataId=data.Id,Name=data.Name,Description=data.Description,Rank=data.Rank,Price=40,Quantity=1,Availability=availability,CanPurchase=false,SoldOut=availability==TokenExchangeAvailability.SoldOut}};
                    view.Refresh();int previousReads=reads;foreach(var text in BoundTexts(view.gameObject).ToArray())CheckCycle(c,text,"exchange-state "+availability+" "+text.name);
                    Require(c,reads==previousReads&&!Read<Button>(view,"_buy").interactable,"Exchange locale changed service reads/availability "+availability);
                    foreach(var text in BoundTexts(view.gameObject))Measure(c,text,"token-exchange-state",availability.ToString());
                }
                snapshot.Busy=false;snapshot.Products=Array.Empty<TokenExchangeProductView>();view.Refresh();foreach(var text in BoundTexts(view.gameObject))Measure(c,text,"token-exchange-empty","empty");c.Capture("token-exchange-empty");
            }
            Require(c,purchases==0,"Exchange display invoked purchase callback.");view.ReleaseEditorOwnedPresentation("JA01");
        }
        finally{Object.DestroyImmediate(owner);Object.DestroyImmediate(theme);foreach(var model in owned)if(model)Object.DestroyImmediate(model);}
    }
    static void CheckPopupStoreAndTutorial(Context c,Input input)
    {
        const string previewPath="Assets/Resources/UI/PopupStore/Account/PopupStorePhasePreviewView.prefab";
        var holder=new GameObject("JA01 actual popup tutorial",typeof(RectTransform));holder.transform.SetParent(c.host.transform,false);holder.SetActive(false);
        var holderRect=(RectTransform)holder.transform;holderRect.anchorMin=Vector2.zero;holderRect.anchorMax=Vector2.one;holderRect.sizeDelta=Vector2.zero;
        var source=AssetDatabase.LoadAssetAtPath<GameObject>(previewPath);var clone=Object.Instantiate(source,holder.transform,false);CloneTypography(clone,c.fontOwner);RegisterPrefab(c,source,clone,previewPath);
        var view=clone.GetComponent<PopupStorePhasePreviewView>();
        try
        {
            int playRequests=0,closeRequests=0;view.Bind(()=>{playRequests++;return false;},()=>{closeRequests++;return true;});
            holder.SetActive(true);EN02SerializedLayout.SetDisplayActive(clone,true);Call(view,"OnEnable");
            foreach(var size in Sizes)
            {
                c.SetSize(size);view.HideAll();Call(view,"ResetTutorialPage");view.RenderTutorial(true,true,"");view.RenderTicketCount(1,1);
                for(int page=0;page<view.PageCount;page++)
                {
                    // RenderPage can reveal the static last-page Play label.
                    // Match its real OnEnable before recording the full page.
                    EN02SerializedLayout.SetDisplayActive(clone,true);
                    foreach(var text in BoundTexts(clone))Measure(c,text,"popupstore-actual-tutorial","page:"+page);
                    c.Capture("popupstore-tutorial-page-"+page);
                    if(page<view.PageCount-1)Require(c,view.TryNext(),"Actual popup tutorial navigation "+page);
                }
                foreach(var count in new[]{new Vector2Int(0,1),new Vector2Int(1,1),new Vector2Int(200,200)}){view.RenderTicketCount(count.x,count.y);foreach(var text in BoundTexts(clone))Measure(c,text,"popupstore-actual-tickets",count.ToString());}
                foreach(var text in BoundTexts(clone))CheckCycle(c,text,"popup tutorial "+text.name);
            }
            Require(c,playRequests==0&&closeRequests==0,"Tutorial display invoked account/navigation callbacks.");
        }
        finally{Call(view,"OnDisable");Object.DestroyImmediate(holder);}
        using(var tutorial=EN02SerializedLayout.Build(Stage,888678792,c.host.transform))
        {
            c.Register(tutorial);Activate(tutorial);
            foreach(var size in Sizes)
            {
                c.SetSize(size);tutorial.RefreshViewport();
                foreach(var entry in input.templates.Where(t=>t.key.StartsWith("tutorial.",StringComparison.Ordinal)))
                {
                    var target=tutorial.Get<TMP_Text>(291909575);if(!target)continue;Open(target.transform,tutorial.Root.transform);PandaEnglish.Bind(target,"stress:"+entry.key,entry.key,entry.korean);Measure(c,target,"template-stress-tutorial",entry.key,entry.key,false);
                }
                c.Capture("tutorial-template-stress");
            }
        }
        c.report.limitations.Add("The popup-store tutorial uses its genuine Prefab Bind→RenderTutorial→TryNext→RenderTicketCount path with zero play/admission callbacks. Generic tutorial stress probes reuse an authored field but are kept in separate stress counters and excluded from actual production-connected completion.");
    }
    static void CheckChallenges(Context c)
    {
        var rows=((IEnumerable)CallStatic(typeof(EN02CommonChecks),"ReadChallenges")).Cast<ChallengeData>().ToList();
        int csv=rows.Count;rows.AddRange(((IEnumerable)CallStatic(typeof(EN02CommonChecks),"GeneratedChallenges")).Cast<ChallengeData>());
        c.report.limitations.Add("Challenge coverage: "+csv+" active CSV rows and "+(rows.Count-csv)+" actual generated repeat states, each in the real tab and main presenters; inactive REWARD_ALLTIME legacy loader remains excluded.");
        using(var card=EN02SerializedLayout.BuildAtRect("Assets/Prefabs/UI/UIChallenge/UI Challenge Tab Slot.prefab",4452923056141763725,c.host.transform,typeof(UIChallengeTabSlot)))
        using(var main=EN02SerializedLayout.BuildAtRect(Stage,1551452754,c.host.transform,typeof(UIMainChallenge)))
        {
            c.Register(card);c.Register(main);var cv=card.Get<UIChallengeTabSlot>(4552594979219463998);var mv=main.Get<UIMainChallenge>(1551452756);
            var ct=card.Get<TMP_Text>(448388796831209985);var mt=main.Get<TMP_Text>(8301133596048598573);
            card.Get<Button>(9145948251038106345).gameObject.SetActive(true);card.Get<Button>(5454877889017399533).gameObject.SetActive(false);card.Get<Button>(4543154965105340224).gameObject.SetActive(false);
            main.Get<Button>(436079488).gameObject.SetActive(true);main.Get<Button>(6717122932456740920).gameObject.SetActive(false);
            foreach(var size in Sizes)
            {
                c.SetSize(size);Activate(main);Activate(card);Open(ct.transform,card.Root.transform);Open(mt.transform,main.Root.transform);
                foreach(var data in rows)
                {
                    Call(cv,"BindFixedDisplay",data);mv.SetLocalizedDescription(data,false);
                    main.Get<TMP_Text>(4399993322849209964).text=Utility.ConvertToMoney(data.RewardMoney);
                    main.Get<Image>(5471827706574848957).gameObject.SetActive(data.MoneyType==MoneyType.Gold);main.Get<Image>(8574998697090251806).gameObject.SetActive(data.MoneyType!=MoneyType.Gold);
                    Measure(c,ct,"challenge-tab",data.Id);Measure(c,mt,"challenge-main",data.Id);
                }
                if(rows.Count>1)
                {
                    Call(cv,"BindFixedDisplay",rows[0]);mv.SetLocalizedDescription(rows[0],false);string first=ct.text,firstMain=mt.text;
                    Call(cv,"BindFixedDisplay",rows[1]);mv.SetLocalizedDescription(rows[1],false);Call(cv,"BindFixedDisplay",rows[0]);mv.SetLocalizedDescription(rows[0],false);
                    Require(c,ct.text==first&&mt.text==firstMain,"Challenge A→B→A actual presenters "+size);CheckCycle(c,ct,"challenge-tab");CheckCycle(c,mt,"challenge-main");
                    EN02SerializedLayout.SetDisplayActive(card.Root,false);c.Capture("challenge-main");EN02SerializedLayout.SetDisplayActive(card.Root,true);EN02SerializedLayout.SetDisplayActive(main.Root,false);c.Capture("challenge-tab");
                    mv.SetLocalizedDescription(null,false);EN02SerializedLayout.SetDisplayActive(main.Root,true);Measure(c,mt,"challenge-empty","none");
                }
            }
        }
    }
    static EN02SerializedLayout Presentation(Context c,string asset,string script,Type type)
    {
        var layout=(EN02SerializedLayout)CallStatic(typeof(EN02CommonPresentationChecks),"Build",asset,script,c.host.transform,type);c.Register(layout);return layout;
    }
    static void ShowOnly(IEnumerable<EN02SerializedLayout> layouts,EN02SerializedLayout active)
    {
        foreach(var layout in layouts)EN02SerializedLayout.SetDisplayActive(layout.Root,layout==active);Activate(active);
    }
    static void CheckFixedPresentations(Context c,Input input)
    {
        using(var popup=Presentation(c,"Assets/Resources/UI/UIPopup.prefab","Assets/Scripts/UI/PopupUI/UIPopup.cs",typeof(UIPopup)))
        using(var toast=Presentation(c,"Assets/Resources/UI/UITimeDisplay.prefab","Assets/Scripts/UI/UITimeDisplay.cs",typeof(UITimeDisplay)))
        using(var ad=Presentation(c,Stage,"Assets/Scripts/UI/Ad/UIAdPopup.cs",typeof(UIAdPopup)))
        using(var inquiry=Presentation(c,"Assets/Prefabs/UI/UserReport UI .prefab","Assets/Scripts/UI/UserReportUI/UIUserReport.cs",typeof(UIUserReport)))
        using(var floor=Presentation(c,Stage,"Assets/Scripts/UI/층잠금/UIFloorLock.cs",typeof(UIFloorLock)))
        {
            var layouts=new[]{popup,toast,ad,inquiry,floor};var pv=popup.Objects.Values.OfType<UIPopup>().Single();var tv=toast.Objects.Values.OfType<UITimeDisplay>().Single();
            var av=ad.Objects.Values.OfType<UIAdPopup>().Single();var iv=inquiry.Objects.Values.OfType<UIUserReport>().Single();var fv=floor.Objects.Values.OfType<UIFloorLock>().Single();
            var title=Read<TMP_Text>(pv,"_titleText");var body=Read<TMP_Text>(pv,"_descriptionText");var toastText=Read<TMP_Text>(tv,"_text");int callbacks=0;
            pv.Init();Activate(popup);Action callback=()=>callbacks++;pv.SetButton1("확인",callback);pv.SetButton2("취소",callback);
            foreach(var size in Sizes)
            {
                c.SetSize(size);ShowOnly(layouts,popup);
                foreach(var row in input.templates.Where(r=>r.key.StartsWith("source.popup.",StringComparison.Ordinal)))
                {
                    TMP_Text target;if(row.key.StartsWith("source.popup.title.")){pv.SetLocalizedText(row.korean,"다시 시도해 주세요.");target=title;}
                    else if(row.key.StartsWith("source.popup.body.")){pv.SetLocalizedText("네트워크 에러",row.korean);target=body;}
                    else{pv.SetButton1(row.korean,callback);target=Read<UIButtonAndText>(pv,"_button1").Text;}
                    Open(target.transform,popup.Root.transform);EN02SerializedLayout.SetDisplayActive(target.gameObject,true);Measure(c,target,"fixed-popup",row.key);
                }
                foreach(var row in input.templates.Where(r=>r.key.StartsWith("source.backend.operation.",StringComparison.Ordinal)))
                {
                    string operation=row.korean.Contains("{0}")?string.Format(CultureInfo.InvariantCulture,row.korean,"Stage3Data"):row.korean;
                    foreach(string kind in new[]{"indeterminate","retry","failed","exception.unknown","exception"})
                    {
                        string selected=kind;bool exception=kind.StartsWith("exception",StringComparison.Ordinal);
                        Func<string> value=()=>exception?PandaBackendPresentation.Exception(operation,"Request timeout",selected.EndsWith("unknown",StringComparison.Ordinal)):PandaBackendPresentation.Failure(operation,"429",selected=="indeterminate",selected=="retry");
                        pv.SetLocalizedText(()=>PandaEnglish.Text(exception?"backend.error.title":"backend.error.network.title",exception?"오류 발생":"네트워크 에러"),value);
                        Measure(c,title,"backend-popup",row.key+":"+kind);Measure(c,body,"backend-popup",row.key+":"+kind);
                    }
                }
                pv.SetButton1("확인",callback);Read<UIButtonAndText>(pv,"_button2").gameObject.SetActive(false);EN02SerializedLayout.SetDisplayActive(popup.Root,true);
                CheckCycle(c,title,"fixed-popup-title");CheckCycle(c,body,"fixed-popup-body");c.Capture("fixed-popup");ShowOnly(layouts,toast);
                foreach(var row in input.templates.Where(r=>r.key.StartsWith("source.toast.message.")||r.key.StartsWith("source.gacha.error.")||r.key.StartsWith("source.mail.error.")||r.key.StartsWith("source.staff.upgrade.")||r.key=="settings.userId.copied"||r.key=="item.upgrade.error"||new[]{"shop.retry","shop.lowRating","shop.lowCoins","shop.lowDiamonds","shop.invalidPrice","shop.furnitureBought","shop.kitchenBought","recipe.upgradeNeedItem","recipe.upgraded","recipe.learned"}.Contains(r.key)))
                {
                    string source=row.korean.Replace("{0}","지원하지 않는 보상입니다.");
                    if(row.key.StartsWith("source.toast.message."))tv.SetLocalizedText(source);
                    else if(row.key.StartsWith("source.gacha.error."))tv.SetLocalizedText(()=>PandaEnglish.SourceText("gacha.error",source));
                    else if(row.key.StartsWith("source.mail.error."))tv.SetLocalizedText(()=>PandaMailPresentation.Error(source));
                    else if(row.key.StartsWith("source.staff.upgrade."))tv.SetLocalizedText(()=>PandaEnglish.SourceText("staff.upgrade",source));
                    else tv.SetLocalizedText(()=>PandaEnglish.Text(row.key,source));
                    Measure(c,toastText,"fixed-toast",row.key);
                }
                foreach(var row in input.templates.Where(r=>r.key.StartsWith("source.settings.message.",StringComparison.Ordinal)))
                {
                    string source=row.korean;ShowOnly(layouts,popup);TMP_Text target;
                    if(source=="구글 연동"){pv.SetLocalizedText(()=>PandaEnglish.SourceText("settings.message",source),()=>"");target=title;}
                    else if(source=="연동하시겠습니까?"||source.StartsWith("연동된 계정이 있습니다.")){pv.SetLocalizedText(()=>"",()=>PandaEnglish.SourceText("settings.message",source));target=body;}
                    else if(source=="예"){pv.SetButton1(()=>PandaEnglish.SourceText("settings.message",source),callback);target=Read<UIButtonAndText>(pv,"_button1").Text;}
                    else if(source=="아니오"){pv.SetButton2(()=>PandaEnglish.SourceText("settings.message",source),callback);target=Read<UIButtonAndText>(pv,"_button2").Text;}
                    else{ShowOnly(layouts,toast);tv.SetLocalizedText(()=>PandaEnglish.SourceText("settings.message",source));target=toastText;}
                    Open(target.transform,target==toastText?toast.Root.transform:popup.Root.transform);EN02SerializedLayout.SetDisplayActive(target.gameObject,true);Measure(c,target,"settings-message",row.key);
                }
                ShowOnly(layouts,toast);CheckCycle(c,toastText,"fixed-toast");c.Capture("fixed-toast");ShowOnly(layouts,ad);
                foreach(var row in input.templates.Where(r=>r.key.StartsWith("ad.body.")||r.key.StartsWith("source.ad.body.")))
                {
                    object[] args=row.key=="ad.body.diamonds"?new object[]{UIPaymentAdSlot.DiamondRewardAmount,"#D3473F"}:row.key.StartsWith("ad.body.")?new object[]{"#D3473F"}:Array.Empty<object>();
                    av.SetLocalizedPresentation(row.key,row.korean,args);Measure(c,Read<TMP_Text>(av,"_text"),"ad-presentation",row.key);
                }
                av.SetAdButtonText("광고 요청");var action=Read<UIButtonAndText>(av,"_adButton").Text;Measure(c,action,"ad-action","request");CheckCycle(c,action,"ad-action");
                av.SetAdButtonText("01:09");PandaLocale.SetLanguage("ko",false);PandaLocale.SetLanguage(c.Language,false);Require(c,action.text=="01:09","Ad timer remains exact raw data");
                av.SetDiaButtonText("30");Require(c,Read<UIButtonAndText>(av,"_diaButton").Text.text=="30","Ad diamond number remains raw");c.Capture("ad-presentation");ShowOnly(layouts,inquiry);
                foreach(var row in input.templates.Where(r=>r.key.StartsWith("source.inquiry.status."))){iv.SetLocalizedStatus(true,false,0,row.korean);Measure(c,Read<TMP_Text>(iv,"_statusText"),"inquiry",row.key);}
                iv.SetLocalizedStatus(false,false,0,"");Measure(c,Read<TMP_Text>(iv,"_statusText"),"inquiry","login");iv.SetLocalizedStatus(true,true,10,"");Measure(c,Read<TMP_Text>(iv,"_statusText"),"inquiry","cooldown");
                iv.SetUserIdPresentation(false,null);Measure(c,Read<TMP_Text>(iv,"_userIdText"),"inquiry","user-status");iv.SetUserIdPresentation(true,"raw-account-id");PandaLocale.SetLanguage("ko",false);PandaLocale.SetLanguage(c.Language,false);Require(c,Read<TMP_Text>(iv,"_userIdText").text=="raw-account-id","Inquiry raw ID preserved");c.Capture("inquiry");ShowOnly(layouts,floor);
                foreach(var row in input.templates.Where(r=>r.key.StartsWith("source.floor.lock."))){fv.SetLocalizedTitle(row.korean);Measure(c,Read<TMP_Text>(fv,"_titleText"),"floor-lock",row.key);}c.Capture("floor-lock");
            }
            Require(c,callbacks==0,"Presentation language refresh never invokes popup callbacks");
            c.report.limitations.Add("Fixed-popup clones execute their actual Init to hide the encounter-only portrait; the representative backend error uses one real confirm button. Text/translation loops retain both original button targets, while captures do not retain stale unrelated button labels. No popup callback is invoked.");
        }
    }
    static void CheckMailSettingsAttendance(Context c)
    {
        using(var slot=EN02SerializedLayout.BuildAtRect("Assets/Prefabs/UI/UIMailbox/MailBox Slot.prefab",7924031916278883811,c.host.transform,typeof(UIMailSlot)))
        using(var detail=EN02SerializedLayout.BuildAtRect(Stage,1739268010,c.host.transform,typeof(UIMailDetailPopup)))
        using(var settings=EN02SerializedLayout.Build(Stage,543445881,c.host.transform,typeof(UIsetting),typeof(UISettingUserId)))
        using(var mailbox=EN02SerializedLayout.Build(Stage,197542103,c.host.transform,typeof(UIMailbox),typeof(UIMailDetailPopup)))
        using(var attendance=EN02SerializedLayout.BuildAtRect("Assets/Prefabs/UI/UIAttendance/UIAttendance Slot.prefab",2085896373387891734,c.host.transform,typeof(UIAttendanceSlot)))
        {
            CenterIndependentSlot(c,slot);var layouts=new[]{slot,detail,settings,mailbox,attendance};foreach(var layout in layouts)c.Register(layout);
            var sv=slot.Get<UIMailSlot>(9065059648933211103);var dv=detail.Get<UIMailDetailPopup>(1739268011);var setting=settings.Get<UIsetting>(543445881);var mailView=mailbox.Get<UIMailbox>(197542103);
            var av=attendance.Objects.Values.OfType<UIAttendanceSlot>().Single();var day=Read<TMP_Text>(av,"_dayText");
            var statuses=(string[])typeof(EN02CommonMailChecks).GetField("Statuses",Private).GetValue(null);
            var mail=(MailData)CallStatic(typeof(EN02CommonMailChecks),"Mail","owned-display","운영팀","Your restaurant reward is ready.",BackEnd.PostType.Admin);
            var external=(MailData)CallStatic(typeof(EN02CommonMailChecks),"Mail","external","친구@example.com","사용자가 작성한 원문 편지입니다.\n둘째 줄도 원문을 유지합니다.",BackEnd.PostType.Admin);
            var senderRows=((IEnumerable)CallStatic(typeof(EN02DialogueChecks),"ReadRows")).Cast<object>().ToArray();
            var senderSources=new[]{new[]{"운영팀","운영팀"}}.Concat(Resources.LoadAll<StaffData>("StaffData").OrderBy(s=>s.Id).Select(s=>new[]{s.Id,s.Name})).Concat(senderRows.Where(r=>Value(r,"kind")=="customer").Select(r=>new[]{Value(r,"id"),Value(r,"name")})).ToArray();
            foreach(var row in senderRows)foreach(string field in new[]{"skin","effectModel"})if(Read(row,field) is Object data&&data)Object.DestroyImmediate(data);Require(c,senderSources.Length==108,"Mail canonical senders administration1/staff92/customer15 including special/gatecrasher");
            foreach(var size in Sizes)
            {
                c.SetSize(size);
                foreach(string status in statuses)
                {
                    sv.SetLocalizedPresentation(mail,status);dv.SetLocalizedPresentation(mail,status);sv.SetReceiptPresentation(true,false,false);dv.SetReceiptPresentation(true,false,false);
                    ShowOnly(layouts,slot);foreach(var text in new[]{Read<TMP_Text>(sv,"_senderText"),Read<TMP_Text>(sv,"_contentText")}){Open(text.transform,slot.Root.transform);EN02SerializedLayout.SetDisplayActive(text.gameObject,true);Measure(c,text,"mail-list",status);}
                    ShowOnly(layouts,detail);var textBody=Read<TMP_Text>(dv,"_descriptionText");Open(textBody.transform,detail.Root.transform);EN02SerializedLayout.SetDisplayActive(textBody.gameObject,true);Measure(c,textBody,"mail-detail",status);
                }
                foreach(var sender in senderSources)
                {
                    var sent=(MailData)CallStatic(typeof(EN02CommonMailChecks),"Mail","sender-display:"+sender[0],sender[0],"Source body remains verbatim.",BackEnd.PostType.Admin);sv.SetLocalizedPresentation(sent,"",sender[1]);dv.SetLocalizedPresentation(sent,"",sender[1]);
                    ShowOnly(layouts,slot);var slotSender=Read<TMP_Text>(sv,"_senderText");Open(slotSender.transform,slot.Root.transform);EN02SerializedLayout.SetDisplayActive(slotSender.gameObject,true);Measure(c,slotSender,"mail-sender-role",sender[0]);if(sender[0]=="운영팀"||sender[0]=="STAFF01"||sender[0]=="CUSTOMER01")CheckCycle(c,slotSender,"mail slot sender "+sender[0]);
                    ShowOnly(layouts,detail);var detailSender=Read<TMP_Text>(dv,"_senderText");Open(detailSender.transform,detail.Root.transform);EN02SerializedLayout.SetDisplayActive(detailSender.gameObject,true);Measure(c,detailSender,"mail-detail-sender-role",sender[0]);if(sender[0]=="운영팀"||sender[0]=="STAFF01"||sender[0]=="CUSTOMER01")CheckCycle(c,detailSender,"mail detail sender "+sender[0]);
                }
                var lastSender=senderSources[senderSources.Length-1];var senderA=senderSources[0];var expectedSlot=Read<TMP_Text>(sv,"_senderText").text;var expectedDetail=Read<TMP_Text>(dv,"_senderText").text;
                var senderMailA=(MailData)CallStatic(typeof(EN02CommonMailChecks),"Mail","sender-reuse:A",senderA[0],"Source body remains verbatim.",BackEnd.PostType.Admin);var senderMailB=(MailData)CallStatic(typeof(EN02CommonMailChecks),"Mail","sender-reuse:B",lastSender[0],"Source body remains verbatim.",BackEnd.PostType.Admin);
                sv.SetLocalizedPresentation(senderMailA,"",senderA[1]);dv.SetLocalizedPresentation(senderMailA,"",senderA[1]);sv.SetLocalizedPresentation(senderMailB,"",lastSender[1]);dv.SetLocalizedPresentation(senderMailB,"",lastSender[1]);sv.SetLocalizedPresentation(senderMailB,"",lastSender[1]);dv.SetLocalizedPresentation(senderMailB,"",lastSender[1]);Require(c,Read<TMP_Text>(sv,"_senderText").text==expectedSlot&&Read<TMP_Text>(dv,"_senderText").text==expectedDetail,"Mail sender B/A/B/same exact source/model reuse");
                EN02SerializedLayout.SetDisplayActive(slot.Root,false);EN02SerializedLayout.SetDisplayActive(detail.Root,false);PandaLocale.SetLanguage("en",false);EN02SerializedLayout.SetDisplayActive(slot.Root,true);EN02SerializedLayout.SetDisplayActive(detail.Root,true);PandaLocale.SetLanguage(c.Language,false);Require(c,Read<TMP_Text>(sv,"_senderText").text==expectedSlot&&Read<TMP_Text>(dv,"_senderText").text==expectedDetail,"Mail sender closed locale/reentry");
                sv.SetLocalizedPresentation(mail,statuses[0]);dv.SetLocalizedPresentation(mail,statuses[0]);
                ShowOnly(layouts,slot);CheckCycle(c,Read<TMP_Text>(sv,"_contentText"),"mail-status");c.Capture("mail-list");ShowOnly(layouts,detail);c.Capture("mail-detail");
                sv.SetLocalizedPresentation(external,"");dv.SetLocalizedPresentation(external,"");sv.SetReceiptPresentation(false,true,false);dv.SetReceiptPresentation(false,true,false);
                foreach(string language in new[]{"ko","zh-Hans","zh-Hant","ja","en","ko",c.Language}){PandaLocale.SetLanguage(language,false);Require(c,Read<TMP_Text>(dv,"_descriptionText").text==external.Content&&Read<TMP_Text>(sv,"_senderText").text==external.Author,"External mail source preserved "+language);}
                sv.SetLocalizedPresentation(mail,statuses[0]);dv.SetLocalizedPresentation(mail,statuses[0]);sv.SetLocalizedPresentation(mail,"");dv.SetLocalizedPresentation(mail,"");Require(c,Read<TMP_Text>(dv,"_descriptionText").text==mail.Content,"Mail status-to-source reuse clears old status");
                ShowOnly(layouts,settings);setting.SetVersionPresentation(Application.version);var version=Read<TMP_Text>(setting,"_versionText");Open(version.transform,settings.Root.transform);EN02SerializedLayout.SetDisplayActive(version.gameObject,true);Measure(c,version,"settings","version");
                setting.SetLinkedAccountPresentation(true,null);EN02SerializedLayout.SetDisplayActive(settings.Root,true);foreach(long groupLabel in new[]{1945876655L,1104056943L})Measure(c,settings.Get<TMP_Text>(groupLabel),"settings-linked-static",groupLabel.ToString(CultureInfo.InvariantCulture));var linked=Read<UITextAndText>(setting,"_googleLinkText").Text2;Open(linked.transform,settings.Root.transform);EN02SerializedLayout.SetDisplayActive(linked.gameObject,true);Measure(c,linked,"settings","linked-no-email");CheckCycle(c,linked,"settings-linked");
                setting.SetLinkedAccountPresentation(true,"player_123456789@example.com");PandaLocale.SetLanguage("ko",false);PandaLocale.SetLanguage(c.Language,false);Require(c,linked.text=="player_123456789@example.com","Settings raw email preserved");
                setting.SetLinkedAccountPresentation(false,null);var user=Read<UISettingUserId>(setting,"_userId");user.Init("로그인안됨",true);var userText=settings.Get<TMP_Text>(706208856);Open(userText.transform,settings.Root.transform);EN02SerializedLayout.SetDisplayActive(userText.gameObject,true);Measure(c,userText,"settings","not-signed-in");CheckCycle(c,userText,"settings-user-status");
                user.Init("raw-user-id");PandaLocale.SetLanguage("ko",false);PandaLocale.SetLanguage(c.Language,false);Require(c,userText.text=="raw-user-id","Settings user ID preserved");c.Capture("settings-status");
                // UIMailbox.Show hides the embedded detail before opening the list.
                // Its authored title is a server/history placeholder, not list UI.
                var embeddedDetail=Read<UIMailDetailPopup>(mailView,"_detailPopup");
                Require(c,embeddedDetail&&embeddedDetail==mailbox.Get<UIMailDetailPopup>(1739268011),"Mailbox must retain its actual embedded detail reference");
                EN02SerializedLayout.SetDisplayActive(embeddedDetail.gameObject,false);
                ShowOnly(layouts,mailbox);Require(c,!embeddedDetail.gameObject.activeInHierarchy,"Mailbox list must hide the unselected server/history detail");foreach(bool newest in new[]{true,false}){mailView.SetSortPresentation(newest);var sort=Read<UIButtonAndText>(mailView,"_sortButton").Text;Open(sort.transform,mailbox.Root.transform);EN02SerializedLayout.SetDisplayActive(sort.gameObject,true);Measure(c,sort,"mailbox-sort",newest?"newest":"oldest");}c.Capture("mailbox-sort");
                ShowOnly(layouts,attendance);Open(day.transform,attendance.Root.transform);EN02SerializedLayout.SetDisplayActive(day.gameObject,true);
                foreach(int value in new[]{1,9,10,28,30,31}){av.SetDayPresentation(value);Measure(c,day,"attendance",value.ToString(CultureInfo.InvariantCulture));}
                av.SetSpecialDayPresentation();Measure(c,day,"attendance","perfect");CheckCycle(c,day,"attendance-perfect");av.SetDayPresentation(31);av.SetSpecialDayPresentation();Require(c,day.text==PandaEnglish.Text("attendance.perfect","개근상"),"Attendance day-to-special reuse");c.Capture("attendance-slot-only");
            }
        }
        c.report.limitations.Add("Mail sender display snapshots all92 genuine StaffData source names and15 current customer CSV source names (normal11/special2/gatecrasher2) plus administration, then invokes both actual SetLocalizedPresentation methods. Language events resolve their data keys without any data-manager lookup; external mail body/title/author remain verbatim. No receive, notification, mailbox service or account action executes.");
        CheckAttendanceWholeFrame(c);
    }
    static void CheckAttendanceWholeFrame(Context c)
    {
        const string path="Assets/Prefabs/UI/UIAttendance/UIAttendance Slot.prefab";
        using(var layout=EN02SerializedLayout.Build(Stage,1452983496,c.host.transform))
        {
            c.Register(layout);Activate(layout);var content=layout.Get<RectTransform>(1806415095);
            foreach(Transform child in content)child.gameObject.SetActive(false);
            var slots=new List<EN02SerializedLayout>();
            try
            {
                var rows=Resources.Load<TextAsset>("Attendance/AttendanceREWARD").text.Split('\n').Skip(1).Where(r=>!string.IsNullOrWhiteSpace(r)).Take(7).Select(Utility.SplitCsvLine).ToArray();
                Require(c,rows.Length==7,"Attendance passive full-frame requires the actual first7 reward rows");
                for(int i=0;i<rows.Length;i++)
                {
                    var slot=EN02SerializedLayout.BuildAtRect(path,2085896373387891734,content,typeof(UIAttendanceSlot));slots.Add(slot);c.Register(slot);Activate(slot);
                    var view=slot.Get<UIAttendanceSlot>(9065212331748097722);var reward=new AttendanceData(rows[i][1].Trim()=="코인"?MoneyType.Gold:MoneyType.Dia,int.Parse(rows[i][2],CultureInfo.InvariantCulture));
                    if(i==6)view.SetDataToSpecial(reward);else view.SetData(i+1,reward);view.SetUnchecked();
                }
                foreach(var size in Sizes)
                {
                    c.SetSize(size);Activate(layout);foreach(var slot in slots)Activate(slot);LayoutRebuilder.ForceRebuildLayoutImmediate(content);Canvas.ForceUpdateCanvases();
                    foreach(var slot in slots)foreach(var text in BoundTexts(slot.Root))Measure(c,text,"attendance-actual-grid","first-week-passive");
                    c.Capture("attendance");
                }
            }
            finally{foreach(var slot in slots)slot.Dispose();}
        }
        c.report.limitations.Add("Attendance full-frame uses the actual Stage1 attendance frame and Grid/Horizontal layout parent1806415095, seven exact UIAttendanceSlot Prefab clones as UIAttendance.Init92-96 creates, and first7 CSV reward rows. Actual SetData/SetDataToSpecial/SetUnchecked are pure display setters; no account-day lookup, UIAttendance.Init/Show, claim, ad or ReceiveItem runs. This is a passive first-week presentation, not an asserted user attendance state.");
    }
    static void CheckActualTutorial(Context c,Input input)
    {
        var routes=new Dictionary<string,int>{{"tutorial.FeverTutorial.01",4},{"tutorial.FeverTutorial.02",4},{"tutorial.FeverTutorial.03",4},{"tutorial.FirstTutorial.01",1},{"tutorial.FirstTutorial.02",1},{"tutorial.FirstTutorial.03",1},{"tutorial.FirstTutorial.04",1},{"tutorial.FirstTutorial.05",1},{"tutorial.FirstTutorial.06",2},{"tutorial.FirstTutorial.07",2},{"tutorial.FirstTutorial.08",2},{"tutorial.FirstTutorial.09",1},{"tutorial.FirstTutorial.10",1},{"tutorial.FirstTutorial.11",1},{"tutorial.FirstTutorial.12",1},{"tutorial.FirstTutorial.13",2},{"tutorial.FirstTutorial.14",3},{"tutorial.FirstTutorial.15",3},{"tutorial.FirstTutorial.16",3},{"tutorial.FirstTutorial.17",3},{"tutorial.FirstTutorial.18",1},{"tutorial.FirstTutorial.19",1},{"tutorial.FirstTutorial.20",1},{"tutorial.FirstTutorial.21",1},{"tutorial.FirstTutorial.22",1},{"tutorial.FirstTutorial.23",1},{"tutorial.FirstTutorial.24",1},{"tutorial.FirstTutorial.25",1},{"tutorial.FirstTutorial.26",1},{"tutorial.FirstTutorial.27",1},{"tutorial.FirstTutorial.28",1},{"tutorial.FirstTutorial.29",1},{"tutorial.FirstTutorial.30",1},{"tutorial.FirstTutorial.31",1},{"tutorial.FirstTutorial.32",1},{"tutorial.FirstTutorial.33",1},{"tutorial.FirstTutorial.34",1},{"tutorial.FirstTutorial.35",1},{"tutorial.FirstTutorial.36",1},{"tutorial.FirstTutorial.37",1},{"tutorial.FloorUnlockTutorial.01",1},{"tutorial.FloorUnlockTutorial.02",1},{"tutorial.FloorUnlockTutorial.03",1},{"tutorial.FloorUnlockTutorial.04",1},{"tutorial.FurnitureTutorial.01",2},{"tutorial.FurnitureTutorial.02",2},{"tutorial.FurnitureTutorial.03",2},{"tutorial.GachaTutorial.01",1},{"tutorial.GachaTutorial.02",1},{"tutorial.GachaTutorial.03",1},{"tutorial.GachaTutorial.04",1},{"tutorial.GachaTutorial.05",1},{"tutorial.GachaTutorial.06",1},{"tutorial.GachaTutorial.07",1},{"tutorial.GachaTutorial.08",1},{"tutorial.RecipeTutorial.01",2},{"tutorial.RecipeTutorial.02",2},{"tutorial.RecipeTutorial.03",2}};
        using(var layout=Presentation(c,Stage,"Assets/Scripts/Tutorial/UITutorialDescriptionNPC.cs",typeof(UITutorialDescriptionNPC)))
        {
            var view=layout.Objects.Values.OfType<UITutorialDescriptionNPC>().Single();var fields=new[]{Read<UIImageAndText>(view,"_descriptionText1"),Read<UIImageAndText>(view,"_descriptionText2"),Read<UIImageAndText>(view,"_descriptionText3"),Read<UIImageAndText>(view,"_descriptionText4")};
            foreach(var size in Sizes)
            {
                c.SetSize(size);Activate(layout);
                foreach(var row in input.templates.Where(r=>r.key.StartsWith("tutorial.",StringComparison.Ordinal)))
                {
                    int route;if(!routes.TryGetValue(row.key,out route)){if(row.key.StartsWith("tutorial.guidance.",StringComparison.Ordinal))route=2;else{c.report.unresolvedTargets++;c.report.failures.Add("Unmapped actual tutorial consumer "+row.key);continue;}}
                    for(int i=0;i<fields.Length;i++)fields[i].gameObject.SetActive(i==route-1);
                    var target=fields[route-1].Text;Open(target.transform,layout.Root.transform);EN02SerializedLayout.SetDisplayActive(target.gameObject,true);target.maxVisibleCharacters=int.MaxValue;
                    object[] args=row.korean.Contains("{0}")?new object[]{Utility.ColorToHex(Utility.GetColor(ColorType.Positive))}:Array.Empty<object>();
                    UITutorialDescriptionNPC.BindLocalizedText(target,row.korean,row.key,args);Measure(c,target,"tutorial-actual-description",row.key);
                }
                foreach(var field in fields)if(field.gameObject.activeSelf)CheckCycle(c,field.Text,"tutorial-description");c.Capture("tutorial-actual-description");
            }
        }
        c.report.limitations.Add("Ordinary tutorial coverage invokes the actual public BindLocalizedText used by the reveal routine on its exact authored description1/2/3/4 field, with source-call routing. Coroutine reveal, touch, tween and gameplay progression are not executed.");
    }
    static void CheckRecipeResultAndFloor(Context c)
    {
        var recipes=((IEnumerable)CallStatic(typeof(EN02ShopChecks),"ReadRows")).Cast<object>().Where(r=>Value(r,"kind")=="recipe").ToArray();
        using(var result=EN02SerializedLayout.Build(Stage,1085114709,c.host.transform))
        using(var floor=EN02SerializedLayout.Build(Stage,2071715009,c.host.transform,typeof(UIFloorButtonGroup)))
        {
            c.Register(result);c.Register(floor);var name=result.Get<TMP_Text>(711773853);var floorView=floor.Get<UIFloorButtonGroup>(2071715009);var destination=floor.Get<TMP_Text>(345514775);
            // MiniGame1.Show clears tutorial/fever/wrong/correct; ShowResult479-482 resets start overlays before this result widget.
            foreach(long id in new[]{1436366995L,1327128033L,1909808274L,1685853477L,471365917L,1980624199L}){var part=result.Get<GameObject>(id);if(part)EN02SerializedLayout.SetDisplayActive(part,false);}
            foreach(var size in Sizes)
            {
                c.SetSize(size);EN02SerializedLayout.SetDisplayActive(floor.Root,false);Activate(result);Open(name.transform,result.Root.transform);
                var image=result.Get<Image>(558182398);Require(c,image,"Exact minigame result portrait Image558182398");
                foreach(var row in recipes){var sprite=(Sprite)CallStatic(typeof(EN02ShopChecks),"FindThumbnail",row);Require(c,sprite,"Actual minigame recipe thumbnail "+Value(row,"id"));if(image)PandaLocalizedImage.SetSprite(image,sprite);UIMiniGameResultGroup.BindRecipeName(name,Value(row,"id"),Value(row,"name"));Measure(c,name,"minigame-match-result",Value(row,"id"));}
                CheckCycle(c,name,"minigame-match-result");c.Capture("minigame-match-result");EN02SerializedLayout.SetDisplayActive(result.Root,false);Activate(floor);
                foreach(var current in new[]{ERestaurantFloorType.Floor1,ERestaurantFloorType.Floor2,ERestaurantFloorType.Floor3})foreach(bool unlocked in new[]{false,true})
                {floorView.SetLocalizedPresentation(current,unlocked);Open(destination.transform,floor.Root.transform);Measure(c,destination,"floor-destination",current+":"+unlocked);}
                CheckCycle(c,destination,"floor-destination");c.Capture("floor-destination");
            }
        }
        using(var management=EN02SerializedLayout.Build(Stage,1598228052,c.host.transform,typeof(UIManagement)))
        {
            c.Register(management);var view=management.Get<UIManagement>(1598228052);var text=management.Get<TMP_Text>(1720882750);
            foreach(var size in Sizes){c.SetSize(size);Activate(management);Open(text.transform,management.Root.transform);foreach(var floorType in new[]{ERestaurantFloorType.Floor1,ERestaurantFloorType.Floor2,ERestaurantFloorType.Floor3}){view.SetFloorPresentation(floorType);Measure(c,text,"management-floor",floorType.ToString());}CheckCycle(c,text,"management-floor");}
        }
    }
    static void CheckSafePrestartStoreHud(Context c)
    {
        const string path="Assets/Resources/UI/PopupStore/UIPopupStore.prefab";
        using(var layout=EN02SerializedLayout.BuildAtRect(path,RootRect(path),c.host.transform,typeof(UIPopupStore),typeof(PopupStoreBusinessClock),typeof(PopupStoreScore),typeof(PopupStoreGradeSession),typeof(PopupStoreCurrentGradeHud)))
        {
            c.Register(layout);var score=layout.Get<PopupStoreScore>(1300001);var clock=layout.Get<PopupStoreBusinessClock>(1000001);var grade=layout.Get<PopupStoreGradeSession>(1400001);var hud=layout.Get<PopupStoreCurrentGradeHud>(3956467343012488940);
            foreach(var size in Sizes)
            {
                c.SetSize(size);Activate(layout);score.RefreshHud();Call(clock,"UsePhaseTimePlaceholder");grade.RefreshHud();Require(c,hud.RefreshDisplay(),"Actual default current-grade HUD: "+hud.LastError);
                foreach(var id in new long[]{200021,200025,1400013,5866809772339796279}){var text=layout.Get<TMP_Text>(id);if(text&&text.isActiveAndEnabled)Measure(c,text,"popupstore-prestart-hud","fresh-no-session");}
                c.Capture("popupstore-prestart-hud");
            }
            Require(c,score.TotalScore==0&&score.SuccessfulOrderCount==0&&clock.State==PopupStoreBusinessState.NotStarted&&grade.FinalizationCount==0,"Presentation-only HUD refresh changed session state");
            c.report.limitations.Add("Store HUD pure prestart presenters are measured in a fresh passive authored popup. No session start, receipt, account, reward or phase initialization. Higher-grade/active-clock/phase-goal/result states remain unmeasured by this probe.");
            Call(hud,"OnDisable");
        }
    }
    
    static void BindStirNormalSpriteState(Context c,EN02SerializedLayout layout)
    {
        // The existing serialized-layout helper does not hydrate nested struct arrays. Read this exact authored component into its clone, then call its unchanged pure setter.
        string block=Regex.Match(File.ReadAllText(Stage),@"(?ms)^--- !u!114 &147302540\r?\n(?:(?!^--- !u!).)*").Value;
        var spriteRows=Regex.Matches(block,@"- _image: \{fileID: (\d+)\}\r?\n    _normalSprite: \{fileID: (\d+), guid: (\w+), type: \d+\}\r?\n    _feverSprite: \{fileID: (\d+), guid: (\w+), type: \d+\}");
        var activeRows=Regex.Matches(block,@"- _gameObject: \{fileID: (\d+)\}\r?\n    _feverSetActive: ([01])");
        var view=layout.Get<UIMiniGameFeverTime>(147302540);var data=new SerializedObject(view);var sprites=data.FindProperty("_feverTimeDatas");sprites.arraySize=spriteRows.Count;
        Sprite SourceSprite(string guid,long localId)=>AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)).OfType<Sprite>().Single(s=>AssetDatabase.TryGetGUIDAndLocalFileIdentifier(s,out string _,out long id)&&id==localId);
        for(int i=0;i<spriteRows.Count;i++){var row=spriteRows[i];var at=sprites.GetArrayElementAtIndex(i);at.FindPropertyRelative("_image").objectReferenceValue=layout.Get<Image>(long.Parse(row.Groups[1].Value));at.FindPropertyRelative("_normalSprite").objectReferenceValue=SourceSprite(row.Groups[3].Value,long.Parse(row.Groups[2].Value));at.FindPropertyRelative("_feverSprite").objectReferenceValue=SourceSprite(row.Groups[5].Value,long.Parse(row.Groups[4].Value));}
        var states=data.FindProperty("_feverTimeSetActiveDatas");states.arraySize=activeRows.Count;for(int i=0;i<activeRows.Count;i++){var at=states.GetArrayElementAtIndex(i);at.FindPropertyRelative("_gameObject").objectReferenceValue=layout.Get<GameObject>(long.Parse(activeRows[i].Groups[1].Value));at.FindPropertyRelative("_feverSetActive").boolValue=activeRows[i].Groups[2].Value=="1";}
        data.ApplyModifiedPropertiesWithoutUndo();Require(c,spriteRows.Count==9&&activeRows.Count==7,"Exact stir normal-sprite state arrays must match authored component147302540");view.SetNormalSprite();
        foreach(Match row in activeRows){var go=layout.Get<GameObject>(long.Parse(row.Groups[1].Value));Require(c,go&&go.activeSelf==(row.Groups[2].Value!="1"),"Stir normal fever-art visibility "+row.Groups[1].Value);}
        c.report.limitations.Add("Stir description restores actual UIMiniGameFeverTime.SetNormalSprite using exact saved component147302540 arrays(9 sprites,7 visibility entries), plus StartDescriptionRoutine299-315 visibility. Result/time-over/fever overlays are not force-opened; no minigame Init/Show/progression/grant executes.");
    }
    static void CheckStirDescription(Context c,Input input)
    {
        var records=File.ReadAllLines("Assets/Resources/FoodData/FoodMiniGameDataList.csv").Skip(1).Select(Utility.SplitCsvLine).Where(r=>r.Length>=7&&r[0].StartsWith("FOOD",StringComparison.Ordinal)).ToArray();
        using(var layout=EN02SerializedLayout.Build(Stage,147302539,c.host.transform,typeof(UIMiniGame),typeof(UIMiniGameFeverTime)))
        {
            c.Register(layout);BindStirNormalSpriteState(c,layout);var view=layout.Get<UIMiniGame>(147302539);var description=Read<UIImageAndText>(view,"_descriptionText");
            var localData=typeof(UIMiniGame).GetField("_currentData",Private);var target=description.Text;
            foreach(var size in Sizes)
            {
                c.SetSize(size);Activate(layout);
                // Exact passive opening state from StartDescriptionRoutine299-315; its coroutine, sounds and gameplay steps are not executed.
                foreach(string field in new[]{"_1Image","_2Image","_3Image","_timeOver","_resultGroup","_itemImage","_boomEffect","_resultEffect","_resultDescription"}){var part=Read(view,field);var go=part as GameObject??(part as Component)?.gameObject;if(go)EN02SerializedLayout.SetDisplayActive(go,false);}
                layout.Get<GameObject>(316592496)?.SetActive(false);Read<GameObject>(view,"_descriptionGroup").SetActive(true);description.gameObject.SetActive(true);Open(target.transform,layout.Root.transform);EN02SerializedLayout.SetDisplayActive(target.gameObject,true);
                foreach(var row in records)
                {
                    int Number(int at)=>int.Parse(row[at],CultureInfo.InvariantCulture);
                    var data=new FoodMiniGameData(row[0].Trim(),Number(2),Number(3),Number(4),Number(5),Number(6));localData.SetValue(view,data);
                    foreach(string key in new[]{"minigame.stir.time","minigame.stir.instruction","minigame.stir.target"})
                    {
                        Read<UIImageAndText>(view,"_descriptionTimeText").gameObject.SetActive(key=="minigame.stir.time");
                        Read<Component>(view,"_descriptionLeftTouchImage").gameObject.SetActive(key=="minigame.stir.instruction");Read<Component>(view,"_descriptionRightTouchImage").gameObject.SetActive(key=="minigame.stir.instruction");
                        Read<UIImageAndText>(view,"_descriptionSuccessCountText").gameObject.SetActive(key=="minigame.stir.target");
                        Read<UIImageAndText>(view,"_descriptionTimeText").SetText(Mathf.CeilToInt(ConstValue.DEFAULT_MINIGAME_FEVER_TIME).ToString(CultureInfo.InvariantCulture));
                        Read<UIImageAndText>(view,"_descriptionSuccessCountText").SetText(data.SuccessCount.ToString(CultureInfo.InvariantCulture));
                        object[] args=key=="minigame.stir.time"?new object[]{Utility.SetStringColor(Mathf.CeilToInt(ConstValue.DEFAULT_MINIGAME_FEVER_TIME).ToString(CultureInfo.InvariantCulture),ColorType.Negative)}:key=="minigame.stir.target"?new object[]{Utility.SetStringColor(data.SuccessCount.ToString(CultureInfo.InvariantCulture),ColorType.Negative)}:Array.Empty<object>();
                        var source=input.templates.Single(r=>r.key==key);var routine=(IEnumerator)Call(view,"DescriptionRoutine",key,source.korean,args);
                        try{Require(c,routine.MoveNext(),"Actual stir description Bind must yield before any gameplay step");Measure(c,target,"minigame-stir-description",data.Id+":"+key,null,false);}
                        finally{(routine as IDisposable)?.Dispose();}
                        if(ReferenceEquals(row,records[records.Length-1]))c.Capture(key.Replace('.','-'));
                    }
                }
                CheckCycle(c,target,"minigame-stir-description");
            }
            localData.SetValue(view,null);
        }
        c.report.limitations.Add("Legacy/test-only UIMiniGame is excluded from current actual connection/key/pass counters; its3description keys and crafted result are retained as stress observations only. Current normal entry uses UIMiniGameController.StartMiniGame1, while the older StartMiniGame is referenced only by Test/UITest. Stir description executes the real private DescriptionRoutine only through its first MoveNext (local click reset, Bind, yield), then disposes it. Input FoodMiniGameData comes from the actual CSV on the owned clone. No StartMiniGame, Init, Show/Hide, StartDescriptionRoutine, EndRoutine, coroutine scheduling, sound, manager, recipe or currency activity.");
    }
    static void RegisterFactory(Context c,GameObject root,string script)
    {
        foreach(var text in root.GetComponentsInChildren<TMP_Text>(true))if(!c.sources.ContainsKey(text.GetInstanceID()))
        {c.sources[text.GetInstanceID()]=script;c.targetIds[text.GetInstanceID()]="factory:"+IndexPath(text.transform,root.transform)+":"+text.name;}
    }
    static void PrepareAccumulatingSlotContext(EN02SerializedLayout layout)
    {
        CallStatic(typeof(EN02StaffChecks),"Isolate",layout,542277586L);
        // Same display state as StaffGachaResultPresentation.HandleResultButton/TryStart. UIStaffGacha.Show477 hides the retired standalone capsule343309259; ZoomInItem_Gacha hides the nested smoke. Preserve the authored grid and hide unrevealed card/portrait/controls.
        foreach(long id in new[]{1965755067L,278841755L,787673527L,1917534619L,1148754770L,615887717L,343309259L,1330562523L})
        {var part=layout.Get<Component>(id);if(part)EN02SerializedLayout.SetDisplayActive(part.gameObject,false);}
    }
    static void CheckActualFactoryFontSource(Context c)
    {
        var theme=Object.Instantiate(GachaCollectionUiTheme.Load());theme.Font=c.fontOwner.CloneFont(theme.Font);theme.SoldOutFont=c.fontOwner.CloneFont(theme.SoldOutFont);
        int actions=0;
        try
        {
            using(var layout=EN02SerializedLayout.BuildAtRect(Stage,5873130111258447398L,c.host.transform))
            {
                c.Register(layout);Activate(layout);
                var first=layout.Root.GetComponentInChildren<TMP_Text>(true);
                Require(c,first&&c.targetIds.TryGetValue(first.GetInstanceID(),out var id)&&id=="2088002674","Actual UIGacha parent first TMP is original2088002674, not an empty-holder theme fallback.");
                var source=c.AuthoredFont(first,first.font);var sourceMaterial=first.GetComponent<PandaLocalizedLabel>().OriginalMaterial;
                var elements=typeof(GachaCollectionMachineHud).Assembly.GetType("GachaCollectionUiElements",true);
                var authoredChildren=Enumerable.Range(0,layout.Root.transform.childCount).Select(index=>layout.Root.transform.GetChild(index).gameObject).ToArray();
                var activeStates=authoredChildren.ToDictionary(go=>go,go=>go.activeSelf);
                foreach(string language in new[]{"ko","en","ja","zh-Hans","zh-Hant"})
                {
                    foreach(var state in activeStates)state.Key.SetActive(state.Value);
                    Open(first.transform,layout.Root.transform);EN02SerializedLayout.SetDisplayActive(first.gameObject,true);
                    PandaLocale.SetLanguage(language,false);
                    var displayedBefore=first.font;
                    var chosen=(TMP_FontAsset)CallStatic(elements,"FontFrom",layout.Root.transform,theme);
                    Require(c,PandaLocalizedFontCatalog.IsSameSource(chosen,source),"Actual FontFrom preserves authored Korean font source even from localized first TMP: "+language);
                    if(language=="ko"||language=="en")Require(c,PandaLocalizedFontCatalog.IsSameSource(displayedBefore,chosen),"FontFrom original KO/EN face remains unchanged: "+language);
                    var hud=GachaCollectionMachineHud.Attach((RectTransform)layout.Root.transform,theme,()=>actions++,()=>actions++,null,false);
                    var payment=GachaPaymentChoiceView.Attach(layout.Root.transform,theme);CloneTypography(payment.gameObject,c.fontOwner);
                    RegisterFactory(c,hud.gameObject,"Assets/Scripts/UI/GachaUI/GachaCollectionMachineHud.cs");
                    RegisterFactory(c,payment.gameObject,"Assets/Scripts/UI/GachaUI/GachaPaymentChoiceView.cs");
                    try
                    {
                        hud.Refresh(99,10,false);payment.Show(GachaMachineKind.Staff,true,100,10,theme.Diamond,true,_=>actions++);
                        EN02SerializedLayout.SetDisplayActive(hud.gameObject,true);EN02SerializedLayout.SetDisplayActive(payment.gameObject,true);
                        foreach(var text in hud.GetComponentsInChildren<TMP_Text>(true).Concat(payment.GetComponentsInChildren<TMP_Text>(true)))
                        {
                            var label=text.GetComponent<PandaLocalizedLabel>();if(!label)continue;label.Refresh();
                            var expected=PandaLocale.FontForSourceLanguage(language,source)??source;
                            bool originalMatches=PandaLocalizedFontCatalog.IsSameSource(label.OriginalFont,source);
                            bool actualMatches=PandaLocalizedFontCatalog.IsSameSource(text.font,expected);
                            Require(c,originalMatches&&actualMatches,"Actual parent factory source/selected face: "+language+" "+text.name);
                            c.report.factoryFontSources.Add(new FactoryFontSourceObservation{language=language,source=Stage,target="2088002674",factory=text.GetComponentInParent<GachaPaymentChoiceView>(true)?"payment":"guarantee",text=text.name,authoredSource=AssetDatabase.GetAssetPath(source.sourceFontFile),firstDisplayedSource=AssetDatabase.GetAssetPath(displayedBefore.sourceFontFile),chosenSource=AssetDatabase.GetAssetPath(chosen.sourceFontFile),labelOriginalSource=label.OriginalFont?AssetDatabase.GetAssetPath(label.OriginalFont.sourceFontFile):"",actualSource=text.font?AssetDatabase.GetAssetPath(text.font.sourceFontFile):"",expectedSource=AssetDatabase.GetAssetPath(expected.sourceFontFile),originalMatches=originalMatches,actualMatches=actualMatches});
                        }
                        if(language==c.Language)
                        {
                            // Font selection already ran on the exact authored parent and first TMP.
                            // Hide unrelated original children only on this clone to inspect the two attached native views.
                            foreach(var child in authoredChildren)EN02SerializedLayout.SetDisplayActive(child,false);
                            foreach(var size in Sizes)
                            {
                                c.SetSize(size);layout.RefreshViewport();payment.Close();hud.Refresh(99,10,false);
                                foreach(var text in BoundTexts(hud.gameObject))Measure(c,text,"gacha-actual-parent-guarantee","source-role");
                                c.Capture("gacha-actual-parent-guarantee");
                                payment.Show(GachaMachineKind.Staff,true,100,10,theme.Diamond,true,_=>actions++);EN02SerializedLayout.SetDisplayActive(payment.gameObject,true);
                                foreach(var text in BoundTexts(payment.gameObject))Measure(c,text,"gacha-actual-parent-payment","source-role");
                                c.Capture("gacha-actual-parent-payment");
                            }
                            foreach(var text in BoundTexts(hud.gameObject).Concat(BoundTexts(payment.gameObject)))CheckCycle(c,text,"actual-parent factory "+text.name);
                        }
                    }
                    finally{Object.DestroyImmediate(payment.gameObject);Object.DestroyImmediate(hud.gameObject);}
                }
                Require(c,actions==0,"Actual-parent factory font checks never invoke payment/draw/exchange callbacks.");
            }
        }
        finally{PandaLocale.SetLanguage(c.Language,false);Object.DestroyImmediate(theme);}
        c.report.limitations.Add("Additional font provenance check hydrates original UIGacha Rect5873130111258447398 and confirms actual first TMP2088002674 before calling real FontFrom/Attach in all5 languages. Korean/English first-face and source identity remain identical. Only unrelated passive original children are hidden after selection for the attached gauge/payment whole-frame captures. Actual localization, source-font and 3-resolution text metrics run on those native views; no UIGacha/economy Init, account read or callbacks.");
    }

    static void CheckPaymentGuaranteeAndSlotBadge(Context c)
    {
        var theme=Object.Instantiate(GachaCollectionUiTheme.Load());theme.Font=c.fontOwner.CloneFont(theme.Font);theme.SoldOutFont=c.fontOwner.CloneFont(theme.SoldOutFont);
        var holder=new GameObject("JA01 production payment and guarantee",typeof(RectTransform));holder.transform.SetParent(c.host.transform,false);holder.SetActive(false);
        var rect=(RectTransform)holder.transform;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.sizeDelta=Vector2.zero;int actions=0;
        var owned=new List<Object>();
        try
        {
            var hud=GachaCollectionMachineHud.Attach(rect,theme,()=>actions++,()=>actions++,null,false);
            var payment=GachaPaymentChoiceView.Attach(holder.transform,theme);CloneTypography(payment.gameObject,c.fontOwner);
            var paymentSource=Resources.Load<GachaPaymentChoiceView>(GachaPaymentChoiceView.PrefabResourcePath);
            if(paymentSource)RegisterPrefab(c,paymentSource.gameObject,payment.gameObject,AssetDatabase.GetAssetPath(paymentSource));
            RegisterFactory(c,payment.gameObject,"Assets/Scripts/UI/GachaUI/GachaPaymentChoiceView.cs");RegisterFactory(c,hud.gameObject,"Assets/Scripts/UI/GachaUI/GachaCollectionMachineHud.cs");
            holder.SetActive(true);EN02SerializedLayout.SetDisplayActive(holder,true);
            foreach(var size in Sizes)
            {
                c.SetSize(size);
                foreach(var machine in new[]{GachaMachineKind.Item,GachaMachineKind.Staff})foreach(bool eleven in new[]{false,true})
                {
                    payment.Show(machine,eleven,100,10,theme.Diamond,true,_=>actions++);EN02SerializedLayout.SetDisplayActive(payment.gameObject,true);
                    foreach(string field in new[]{"_product","_diamondText","_ticketText"}){var text=Read<TMP_Text>(payment,field);Measure(c,text,"gacha-payment",machine+":"+eleven+":"+field);CheckCycle(c,text,"gacha-payment "+machine+":"+eleven+":"+field);}
                }
                payment.Close();foreach(int progress in new[]{0,98,99}){hud.Refresh(progress,10,false);Measure(c,Read<TMP_Text>(hud,"_progress"),"gacha-guarantee",progress.ToString(CultureInfo.InvariantCulture));}
                GachaCollectionMachineHud.SetGuaranteedProgressPresentation(Read<TMP_Text>(hud,"_progress"));Measure(c,Read<TMP_Text>(hud,"_progress"),"gacha-guarantee","guaranteed");
                foreach(var text in BoundTexts(hud.gameObject))CheckCycle(c,text,"gacha-guarantee "+text.name);
                foreach(var text in BoundTexts(hud.gameObject))Measure(c,text,"gacha-guarantee","notice-and-complete");
                var gauge=Read<RectTransform>(hud,"_gauge");var progressText=Read<TMP_Text>(hud,"_progress");
                var noticeText=hud.GetComponentsInChildren<TMP_Text>(true).Single(text=>text.name=="Bonus Guarantee Notice");
                Rect GaugeInk(TMP_Text text)
                {
                    var bounds=EN02SerializedLayout.VisibleGlyphBounds(text);var min=new Vector2(float.PositiveInfinity,float.PositiveInfinity);var max=new Vector2(float.NegativeInfinity,float.NegativeInfinity);
                    foreach(var point in new[]{new Vector3(bounds.min.x,bounds.min.y),new Vector3(bounds.min.x,bounds.max.y),new Vector3(bounds.max.x,bounds.min.y),new Vector3(bounds.max.x,bounds.max.y)})
                    {var actual=(Vector2)gauge.InverseTransformPoint(text.transform.TransformPoint(point));min=Vector2.Min(min,actual);max=Vector2.Max(max,actual);}
                    return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
                }
                var progressInk=GaugeInk(progressText);var noticeInk=GaugeInk(noticeText);var gaugeArea=gauge.rect;
                bool InsideGauge(Rect ink)=>ink.xMin>=gaugeArea.xMin-.5f&&ink.xMax<=gaugeArea.xMax+.5f&&ink.yMin>=gaugeArea.yMin-.5f&&ink.yMax<=gaugeArea.yMax+.5f;
                Require(c,!progressInk.Overlaps(noticeInk),"Actual guarantee progress/notice glyphs overlap in common Gauge space: "+progressInk+" / "+noticeInk+" "+c.Language+" "+size);
                Require(c,InsideGauge(progressInk)&&InsideGauge(noticeInk),"Actual guarantee text leaves original Gauge: "+gaugeArea+" progress="+progressInk+" notice="+noticeInk+" "+c.Language+" "+size);
                c.Capture("gacha-guarantee");
                payment.Show(GachaMachineKind.Staff,true,100,10,theme.Diamond,false,_=>actions++);Require(c,!payment.TicketButton.interactable,"Actual payment unavailable-ticket state");c.Capture("gacha-payment");payment.Close();Require(c,!payment.IsOpen,"Actual payment close");
            }
            holder.SetActive(false);var rows=((IEnumerable)CallStatic(typeof(EN02StaffChecks),"LoadRows",owned)).Cast<object>().Where(r=>Value(r,"kind")=="staff").ToArray();
            const string path="Assets/Prefabs/UI/UIGacha/GachaCard Slot.prefab";
            using(var slotContext=EN02SerializedLayout.Build(Stage,542277587,c.host.transform))
            using(var slot=EN02SerializedLayout.BuildAtRect(path,RootRect(path),slotContext.Get<RectTransform>(577023664),typeof(UIGachaCardSlot),typeof(UIItemStar)))
            {
                c.Register(slotContext);c.Register(slot);var view=slot.Objects.Values.OfType<UIGachaCardSlot>().Single();
                foreach(var size in Sizes)
                {
                    c.SetSize(size);Activate(slotContext);PrepareAccumulatingSlotContext(slotContext);Activate(slot);
                    foreach(var row in rows)foreach(bool isNew in new[]{true,false})
                    {
                        var data=Read<GachaStaffData>(row,"data");var acquisition=(StaffGachaAcquisitionItem)CallStatic(typeof(EN02StaffChecks),"Acquisition",row,isNew);
                        Require(c,view.TrySetStaffAcquisitionResult(data,acquisition),"Actual slot retained acquisition "+data.Id);RegisterFactory(c,slot.Root,"Assets/Scripts/UI/GachaUI/GachaAcquisitionBadge.cs");
                        foreach(var text in BoundTexts(slot.Root))Measure(c,text,"gacha-result-slot",data.Id+":"+isNew);
                        var badge=slot.Root.GetComponentInChildren<GachaAcquisitionBadge>(true);Require(c,badge&&badge.gameObject.activeSelf==isNew,"Actual slot NEW badge reuse "+data.Id);CheckBadgeSourceRole(c,slot.Root,Read<TMP_Text>(view,"_nameText"));
                    }
                    var first=rows[0];view.TrySetStaffAcquisitionResult(Read<GachaStaffData>(first,"data"),(StaffGachaAcquisitionItem)CallStatic(typeof(EN02StaffChecks),"Acquisition",first,true));foreach(var text in BoundTexts(slot.Root))CheckCycle(c,text,"gacha-result-slot "+text.name);c.Capture("gacha-result-slot");
                }
            }
            Require(c,actions==0,"Display-only payment/HUD never invokes draw/payment/exchange callbacks");
        }
        finally{Object.DestroyImmediate(holder);Object.DestroyImmediate(theme);foreach(var data in owned)if(data)Object.DestroyImmediate(data);}
    }
    static void BindPickerAuthoredOptions(Context c,EN02SerializedLayout layout,PandaLanguagePicker view)
    {
        string source=File.ReadAllText("Assets/Resources/UI/Localization/PandaLanguagePicker.prefab");
        var rows=Regex.Matches(source,@"- code: ([^\r\n]+)\r?\n    button: \{fileID: (\d+)\}\r?\n    nativeName: \{fileID: (\d+)\}\r?\n    selected: \{fileID: (\d+)\}\r?\n    fontOverride: \{fileID: \d+, guid: (\w+), type: \d+\}");
        var options=new List<PandaLanguagePicker.Option>();
        foreach(Match row in rows)options.Add(new PandaLanguagePicker.Option{code=row.Groups[1].Value.Trim(),button=layout.Get<Button>(long.Parse(row.Groups[2].Value)),nativeName=layout.Get<TMP_Text>(long.Parse(row.Groups[3].Value)),selected=layout.Get<GameObject>(long.Parse(row.Groups[4].Value)),fontOverride=c.fontOwner.CloneFont(AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(row.Groups[5].Value)))});
        typeof(PandaLanguagePicker).GetField("options",Private).SetValue(view,options.ToArray());Require(c,options.Count==5&&options.All(o=>o.button&&o.nativeName&&o.selected&&o.fontOverride),"Actual picker must retain its five authored options and native fonts");
    }
    static void CheckOwnedActionStates(Context c)
    {
        using(var card=EN02SerializedLayout.BuildAtRect("Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurant FoodType Slot.prefab",RootRect("Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurant FoodType Slot.prefab"),c.host.transform,typeof(UIRestaurantAdminFoodTypeSlot)))
        using(var staff=EN02SerializedLayout.Build(Stage,391691775,c.host.transform,typeof(UIStaffPreview),typeof(UIStaffSelectSlot),typeof(UIItemStar)))
        using(var customer=EN02SerializedLayout.Build(Stage,374513488,c.host.transform,typeof(UICustomerView)))
        using(var visit=EN02SerializedLayout.BuildAtRect("Assets/Prefabs/UI/UIPictorialBook/UI Order Food Slot.prefab",RootRect("Assets/Prefabs/UI/UIPictorialBook/UI Order Food Slot.prefab"),c.host.transform,typeof(UIOrderFoodSlot)))
        using(var picker=EN02SerializedLayout.BuildAtRect("Assets/Resources/UI/Localization/PandaLanguagePicker.prefab",RootRect("Assets/Resources/UI/Localization/PandaLanguagePicker.prefab"),c.host.transform,typeof(PandaLanguagePicker)))
        {
            CenterIndependentSlot(c,card);CenterIndependentSlot(c,visit);var layouts=new[]{card,staff,customer,visit,picker};foreach(var layout in layouts)c.Register(layout);
            var cv=card.Get<UIRestaurantAdminFoodTypeSlot>(3957488714222488916);var sv=staff.Get<UIStaffPreview>(391691775);var customerView=customer.Get<UICustomerView>(374513488);var vv=visit.Get<UIOrderFoodSlot>(3514122908235697226);var pv=picker.Get<PandaLanguagePicker>(5876366165721643256);
            BindPickerAuthoredOptions(c,picker,pv);
            var bindState=typeof(UIRestaurantAdminSlot).GetMethod("BindState",Private);var owned=new List<Object>();var rows=((IEnumerable)CallStatic(typeof(EN02StaffChecks),"LoadRows",owned)).Cast<object>().ToArray();
            try
            {
                var item=Read<GachaItemData>(rows.First(r=>Value(r,"kind")=="item"),"data");
                foreach(var size in Sizes)
                {
                    c.SetSize(size);ShowOnly(layouts,card);cv.BindName("item",item.Id,item.Name);cv.SetUse(item.Sprite,item.Name,"배치중",ERestaurantFloorType.Floor1);foreach(var text in BoundTexts(card.Root))Measure(c,text,"shop-placed-state",item.Id);
                    var need=Read<UIImageAndText>(cv,"_needItemImage");Read<UITextAndText>(cv,"_useImage").gameObject.SetActive(false);need.gameObject.SetActive(true);need.SetSprite(item.Sprite);
                    foreach(string source in new[]{"아이템 필요","아이템 보유"}){bindState.Invoke(cv,new object[]{need.Text,source});Open(need.Text.transform,card.Root.transform);Measure(c,need.Text,"shop-item-state",source);CheckCycle(c,need.Text,"shop-item-state "+source);}
                    cv.SetEnoughPrice(item.Sprite,item.Name,"무료",MoneyType.Gold);var free=Read<UIImageAndText>(cv,"_priceImage").Text;Require(c,free==card.Get<TMP_Text>(844538414909089865),"Exact shop free price target844538414909089865");Open(free.transform,card.Root.transform);EN02SerializedLayout.SetDisplayActive(free.gameObject,true);Measure(c,free,"shop-free-price-state","zero-price");CheckCycle(c,free,"shop free price");
                    ShowOnly(layouts,staff);foreach(bool assigned in new[]{true,false})
                    {
                        var target=assigned?Read<UI3LayerButton>(sv,"_usingButton").CenterText:Read<UIButtonAndText>(sv,"_equipButton").Text;Open(target.transform,staff.Root.transform);EN02SerializedLayout.SetDisplayActive(target.gameObject,true);sv.SetAssignmentLabelPresentation(assigned);Measure(c,target,"staff-assignment-state",assigned.ToString());CheckCycle(c,target,"staff-assignment");
                    }
                    var equippedRole=Read<UITextAndText>(sv,"_equipTextGroup");Open(equippedRole.transform,staff.Root.transform);
                    foreach(EquipStaffType role in Enum.GetValues(typeof(EquipStaffType)).Cast<EquipStaffType>().Where(r=>r<EquipStaffType.Length)){sv.SetEquippedRolePresentation(role);Measure(c,equippedRole.Text1,"staff-equipped-role-state",role.ToString());}CheckCycle(c,equippedRole.Text1,"staff equipped role target1570410103");EN02SerializedLayout.SetDisplayActive(equippedRole.gameObject,false);
                    sv.SetUnownedPresentation();var draw=Read<UIButtonAndText>(sv,"_buyButton").Text;Open(draw.transform,staff.Root.transform);Measure(c,draw,"staff-unowned-draw","unowned");
                    ShowOnly(layouts,customer);var change=typeof(UICustomerView).GetMethod("ChangeEffectGroup",Private);var enumType=change.GetParameters()[0].ParameterType;
                    foreach(string state in new[]{"OrderFood1","OrderFood2","OrderFood3"}){change.Invoke(customerView,new[]{Enum.Parse(enumType,state)});var title=Read<TMP_Text>(customerView,"_effectTitle");Open(title.transform,customer.Root.transform);Measure(c,title,"customer-order-tab",state);CheckCycle(c,title,"customer-order-tab "+state);}
                    customerView.SetUnknownPresentation();foreach(string field in new[]{"_npcNameText","_tendencyTypeText","_descriptionText","_effectDescription"}){var text=Read<TMP_Text>(customerView,field);Open(text.transform,customer.Root.transform);Measure(c,text,"customer-unknown",field);CheckCycle(c,text,"customer-unknown "+field);}
                    ShowOnly(layouts,visit);foreach(int count in new[]{25,50,100,200,300,400,500}){vv.EnableLockGroup(string.Empty,count);var text=Read<UIImageAndText>(vv,"_lockGroup").Text;Open(text.transform,visit.Root.transform);Measure(c,text,"customer-visits",count.ToString(CultureInfo.InvariantCulture));}
                    ShowOnly(layouts,picker);pv.Open();EN02SerializedLayout.SetDisplayActive(picker.Root,true);
                    foreach(var option in pv.Options){Require(c,option.nativeName.isActiveAndEnabled&&option.nativeName.font==option.fontOverride&&option.nativeName.font.HasCharacters(PandaLocalizedLabel.VisibleCharacters(option.nativeName.text),out uint[] _,true,false),"Picker native name/font/glyphs "+option.code);Require(c,option.selected.activeSelf==(option.code==c.Language),"Picker current selection "+option.code);}
                    foreach(var text in BoundTexts(picker.Root))Measure(c,text,"language-picker",c.Language);c.Capture("language-picker");pv.Close();
                }
            }
            finally{pv.Close();foreach(var data in owned)if(data)Object.DestroyImmediate(data);}
        }
        c.report.limitations.Add("Shop item state invokes its genuine private BindState on the original need-item TMP and supplies a local item sprite; SetNeedItem/SetMiniGame themselves resolve ItemManager and were not executed. Staff assignment/unowned, customer ChangeEffectGroup, visit EnableLockGroup and language picker Refresh are actual display-only methods; language buttons never execute or persist preferences.");
    }
    static void CheckRemainingRecipePresentations(Context c,Input input)
    {
        using(var recipe=EN02SerializedLayout.Build(Stage,276378050,c.host.transform,typeof(UIRecipePreview)))
        using(var stir=EN02SerializedLayout.Build(Stage,147302539,c.host.transform,typeof(UIMiniGame)))
        using(var popup=Presentation(c,"Assets/Resources/UI/UIPopup.prefab","Assets/Scripts/UI/PopupUI/UIPopup.cs",typeof(UIPopup)))
        using(var toast=Presentation(c,"Assets/Resources/UI/UITimeDisplay.prefab","Assets/Scripts/UI/UITimeDisplay.cs",typeof(UITimeDisplay)))
        {
            var layouts=new[]{recipe,stir,popup,toast};foreach(var layout in layouts)c.Register(layout);var recipeView=recipe.Get<UIRecipePreview>(276378050);var stirView=stir.Get<UIMiniGame>(147302539);var pv=popup.Objects.Values.OfType<UIPopup>().Single();var tv=toast.Objects.Values.OfType<UITimeDisplay>().Single();
            var records=((IEnumerable)CallStatic(typeof(EN02ShopChecks),"ReadRows")).Cast<object>().Where(r=>Value(r,"kind")=="recipe").ToArray();var owned=new List<Object>();var items=((IEnumerable)CallStatic(typeof(EN02StaffChecks),"LoadRows",owned)).Cast<object>().Where(r=>Value(r,"kind")=="item").ToArray();
            try
            {
                foreach(var size in Sizes)
                {
                    c.SetSize(size);
                    foreach(var row in records)
                    {
                        CallStatic(typeof(EN02ShopChecks),"BindActualDetail",recipe,row);var data=Read<FoodData>(row,"model");ShowOnly(layouts,recipe);
                        var ready=Read<UIButtonImageText>(recipeView,"_minigameButton").Text;Open(ready.transform,recipe.Root.transform);EN02SerializedLayout.SetDisplayActive(ready.gameObject,true);UIRecipePreview.BindStartCookingPresentation(ready);Measure(c,ready,"recipe-start-cooking",data.Id);
                        ShowOnly(layouts,stir);var crafted=Read<UIImageAndText>(stirView,"_resultDescription").Text;Open(crafted.transform,stir.Root.transform);EN02SerializedLayout.SetDisplayActive(crafted.gameObject,true);UIMiniGame.BindCraftedResultPresentation(crafted,data);Measure(c,crafted,"stir-crafted-presentation",data.Id,null,false);
                    }
                    ShowOnly(layouts,popup);pv.SetLocalizedText(()=>PandaEnglish.Text("customer.error.title",input.templates.Single(t=>t.key=="customer.error.title").korean),()=>PandaEnglish.Text("customer.error.noData",input.templates.Single(t=>t.key=="customer.error.noData").korean));
                    foreach(string field in new[]{"_titleText","_descriptionText"}){var text=Read<TMP_Text>(pv,field);Open(text.transform,popup.Root.transform);Measure(c,text,"customer-error-popup",field);}
                    ShowOnly(layouts,toast);tv.SetLocalizedText(()=>PandaEnglish.Text("floor3.comingSoon",input.templates.Single(t=>t.key=="floor3.comingSoon").korean));Measure(c,Read<TMP_Text>(tv,"_text"),"floor3-coming-soon","fixed");
                    foreach(string id in records.Select(r=>Value(r,"needItem")).Where(s=>!string.IsNullOrWhiteSpace(s)).Distinct())
                    {
                        var item=Read<GachaItemData>(items.Single(r=>Value(r,"id")==id),"data");var source=input.templates.Single(t=>t.key=="recipe.needItem").korean.Replace("\\n","\n");
                        tv.SetLocalizedText(()=>PandaEnglish.Format("recipe.needItem",source,Utility.ColorToHex(Utility.GetColor(ColorType.Positive)),PandaEnglish.DataText("item",item.Id,"name",item.Name)));Measure(c,Read<TMP_Text>(tv,"_text"),"recipe-need-item-toast",id);
                    }
                }
            }
            finally{foreach(var row in records)if(Read(row,"model") is Object model&&model)Object.DestroyImmediate(model);foreach(var data in owned)if(data)Object.DestroyImmediate(data);}
        }
    }
    static void CheckRemainingCardConsumers(Context c)
    {
        var owned=new List<Object>();var rows=((IEnumerable)CallStatic(typeof(EN02StaffChecks),"LoadRows",owned)).Cast<object>().ToArray();
        const string slotPath="Assets/Prefabs/UI/UIGacha/GachaCard Slot.prefab";
        const string statusPath="Assets/Prefabs/UI/UIPictorialBook/UIStatusPreview Slot.prefab";
        const string staffPath="Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantStaffSlot.prefab";
        const string skinPath="Assets/Prefabs/UI/UIStaffSkin/UIStaffSkinSlot.prefab";
        try
        {
            using(var context=EN02SerializedLayout.Build(Stage,542277587,c.host.transform))
            using(var slot=EN02SerializedLayout.BuildAtRect(slotPath,RootRect(slotPath),context.Get<RectTransform>(577023664),typeof(UIGachaCardSlot),typeof(UIItemStar)))
            using(var statusContext=EN02SerializedLayout.Build(Stage,664625262,c.host.transform,typeof(UIStatusPreview)))
            using(var status=EN02SerializedLayout.BuildAtRect(statusPath,RootRect(statusPath),statusContext.Get<RectTransform>(1822431236),typeof(UIStatusPreviewSlot)))
            using(var staff=EN02SerializedLayout.BuildAtRect(staffPath,RootRect(staffPath),c.host.transform,typeof(UIRestaurantAdminStaffSlot)))
            using(var skin=EN02SerializedLayout.BuildAtRect(skinPath,RootRect(skinPath),c.host.transform,typeof(UIStaffSkinSlot)))
            {
                CenterIndependentSlot(c,staff);CenterIndependentSlot(c,skin);var layouts=new[]{context,slot,statusContext,status,staff,skin};foreach(var layout in layouts)c.Register(layout);
                var card=slot.Get<UIGachaCardSlot>(6249354119521406815);var statusView=status.Get<UIStatusPreviewSlot>(2457438498917189016);
                var staffView=staff.Get<UIRestaurantAdminStaffSlot>(7961986341052693660);var skinView=skin.Get<UIStaffSkinSlot>(4132325819965441070);
                foreach(var size in Sizes)
                {
                    c.SetSize(size);ShowOnly(layouts,context);PrepareAccumulatingSlotContext(context);Activate(slot);
                    foreach(var row in rows)
                    {
                        var data=Read<GachaData>(row,"data");Call(card,"SetImage",data);Call(card,"UpdateFrame",data);Call(card,"SetName",data);Call(card,"SetDescription",data);
                        card.SetLocalizedEffect(data,1,data is GachaItemData item&&item.MaxLevel<=1);
                        foreach(string field in new[]{"_nameText","_descriptionText","_effectText"}){var text=Read<TMP_Text>(card,field);Open(text.transform,slot.Root.transform);bool current=Value(row,"kind")!="staffskin"&&!(data is GachaStaffData&&field=="_descriptionText");Measure(c,text,"gacha-slot-model",Value(row,"kind")+":"+data.Id,actualProductionConnection:current);}
                        if(data is GachaItemData||data is GachaStaffData){Call(card,"SetType",data);Measure(c,Read<TMP_Text>(card,"_typeText"),"gacha-slot-model-type",data.Id);}
                    }
                    foreach(var text in BoundTexts(slot.Root))CheckCycle(c,text,"gacha-slot-model "+text.name);
                    ShowOnly(layouts,statusContext);CallStatic(typeof(EN02StaffChecks),"Isolate",statusContext,664625261L);Activate(status);LayoutRebuilder.ForceRebuildLayoutImmediate(statusContext.Get<RectTransform>(1822431236));Canvas.ForceUpdateCanvases();
                    foreach(var row in rows.Where(r=>Value(r,"kind")=="item"))
                    {
                        var data=Read<GachaItemData>(row,"data");var name=Read<TMP_Text>(statusView,"_nameText");var description=Read<TMP_Text>(statusView,"_descriptionText");
                        // The actual SetData callee takes the displayed raw value; do not enter its UserInfo-dependent value lookup.
                        foreach(int level in new[]{1,Math.Max(1,data.MaxLevel)}.Distinct())
                        {
                            float shownValue=Mathf.Abs(data.DefaultValue+(level>=data.MaxLevel?0:data.UpgradeValue)*(level-1));
                            PandaStatusPresentation.BindItem(name,description,data,shownValue);
                            Measure(c,name,"status-preview-item",data.Id+":"+level);Measure(c,description,"status-preview-item",data.Id+":"+level);
                        }
                    }
                    foreach(var text in BoundTexts(status.Root))CheckCycle(c,text,"status-preview-item "+text.name);c.Capture("status-preview-item-original-list");
                    ShowOnly(layouts,staff);staffView.SetOwnedVisual();
                    foreach(var row in rows.Where(r=>Value(r,"kind")=="staff"))
                    {
                        var data=Read<GachaStaffData>(row,"data").StaffData;staffView.SetUse(data.ThumbnailSprite?data.ThumbnailSprite:data.Sprite,data.Name,"배치중",ERestaurantFloorType.Floor1);staffView.BindName("staff",data.Id,data.Name);staffView.SetFrame(data.Rank);
                        Measure(c,staff.Get<TMP_Text>(6045249944111013996),"restaurant-staff-name",data.Id);
                    }
                    staffView.EquipGroupSetActive(true);foreach(EquipStaffType role in Enum.GetValues(typeof(EquipStaffType)).Cast<EquipStaffType>().Where(t=>t<EquipStaffType.Length))
                    {staffView.SetEquippedRolePresentation(role);Measure(c,staff.Get<TMP_Text>(1206591898654958714),"restaurant-staff-equipped-role",role.ToString());}
                    foreach(var text in BoundTexts(staff.Root))CheckCycle(c,text,"restaurant-staff-name "+text.name);
                    staffView.SetGacha(null);PandaLocale.SetLanguage("ko",false);PandaLocale.SetLanguage(c.Language,false);Require(c,staff.Get<TMP_Text>(6045249944111013996).text=="???","Actual reused unowned staff card clears its name");
                    ShowOnly(layouts,skin);
                    foreach(var row in rows.Where(r=>Value(r,"kind")=="staffskin"))
                    {var data=Read<StaffSkinData>(row,"data");skinView.SetLocalizedName(null,data);Measure(c,Read<TMP_Text>(skinView,"_nameText"),"staff-skin-slot-name",data.Id);}
                    foreach(var row in rows.Where(r=>Value(r,"kind")=="staff"))
                    {var data=Read<GachaStaffData>(row,"data").StaffData;skinView.SetLocalizedName(data,null);Measure(c,Read<TMP_Text>(skinView,"_nameText"),"staff-skin-slot-default-name",data.Id);}
                    foreach(var text in BoundTexts(skin.Root))CheckCycle(c,text,"staff-skin-slot-name "+text.name);
                }
            }
            c.report.limitations.Add("Additional exact saved Prefab targets use real presentation methods. Current actual connections cover staff result-slot names/effects/type/acquisition captions, all104 item result-slot models,104 status-item names,92 restaurant staff names,60 owned-skin names and92 default staff outfits on the same saved skin-slot name target. Unreferenced skin common/result consumers and retired canonical staff result descriptions are stress-only; they do not enter current actual keys/uses or pass counters. Status item slot is now parented under the actual Stage1 UIStatusPreview664625262 content1822431236, using its authored GridLayoutGroup1822431237(cell430x80,spacingY5,one column) and ContentSizeFitter1822431238, with original430x80 Prefab geometry and existing Isolate(preview664625261). It is not normalized at the host origin. Status SetData and skin ownership SetData are not invoked because they read account state; their existing pure production callees are measured on the exact saved fields.");
        }
        finally{foreach(var model in owned)if(model)Object.DestroyImmediate(model);}
    }
    static void CheckBadgeSourceRole(Context c,GameObject root,TMP_Text name)
    {
        var badge=root.GetComponentInChildren<GachaAcquisitionBadge>(true);
        var badgeText=badge?badge.GetComponentInChildren<TMP_Text>(true):null;
        var badgeLabel=badgeText?badgeText.GetComponent<PandaLocalizedLabel>():null;
        var nameLabel=name?name.GetComponent<PandaLocalizedLabel>():null;
        var nameResolver=name?name.GetComponent<PandaEnglishResolver>():null;
        var authored=c.AuthoredFont(name,nameResolver&&nameResolver.IsBound?(TMP_FontAsset)Read(nameResolver,"originalFont"):nameLabel?nameLabel.OriginalFont:name?name.font:null);
        Require(c,authored&&badgeLabel&&badgeLabel.OriginalFont&&PandaLocalizedFontCatalog.IsSameSource(authored,badgeLabel.OriginalFont),
            "Actual acquisition badge retains authored name source role, not a localized name font: "+(name?name.name:"missing")+" badge="+(badgeLabel&&badgeLabel.OriginalFont?AssetDatabase.GetAssetPath(badgeLabel.OriginalFont.sourceFontFile):"missing"));
    }
    static bool HasExpectedLanguageFont(Context c,TMP_Text text)
    {
        var label=text.GetComponent<PandaLocalizedLabel>();var resolver=text.GetComponent<PandaEnglishResolver>();
        var sourceFont=resolver&&resolver.IsBound?(TMP_FontAsset)Read(resolver,"originalFont"):label?label.OriginalFont:null;
        sourceFont=c.AuthoredFont(text,sourceFont);
        var expected=PandaLocale.FontForSourceLanguage(c.Language,sourceFont)??c.fonts[c.Language];
        if(label)
        {
            var settings=new SerializedObject(label);var explicitFont=settings.FindProperty(c.TypographyPrefix+"FontOverride")?.objectReferenceValue as TMP_FontAsset;
            if(explicitFont)expected=explicitFont;
            else if(!settings.FindProperty("applyLanguageFont").boolValue)expected=sourceFont;
        }
        return text.font&&expected&&text.font.sourceFontFile==expected.sourceFontFile;
    }
    static void Measure(Context c,TMP_Text text,string domain,string model,string explicitKey=null,bool actualProductionConnection=true,PandaLocale.LocalizationResult directTranslation=null)
    {
        if(!text||!text.isActiveAndEnabled)return;
        var measurementCanvas=text.GetComponentInParent<Canvas>();if(measurementCanvas)c.SyncCanvasScale(c.DisplayRootCanvas(measurementCanvas));
        Canvas.ForceUpdateCanvases();text.ForceMeshUpdate(true,true);
        var label=text.GetComponent<PandaLocalizedLabel>();var resolver=text.GetComponent<PandaEnglishResolver>();bool resolved=resolver&&resolver.IsBound;
        var results=directTranslation!=null?new[]{directTranslation}:resolved?resolver.LastResults:label&&label.enabled&&label.LastResult!=null?new[]{label.LastResult}:Array.Empty<PandaLocale.LocalizationResult>();
        if(string.IsNullOrEmpty(text.text)&&results.All(r=>string.IsNullOrEmpty(r.Text))){c.report.intentionallyEmptyLabels++;return;}
        string requested=directTranslation!=null?directTranslation.Language:resolved?resolver.RequestedLanguage:PandaLocale.Current;
        string rendered=directTranslation!=null?directTranslation.RenderedLanguage:resolved?resolver.RenderedLanguage:label&&label.UsedGlyphFallback?"ko":results.Length>0?results[0].RenderedLanguage:"untracked";
        string key=explicitKey??(results.Length>0?string.Join("|",results.Select(r=>r.Key).Distinct()):"");
        bool missing=results.Any(r=>r.Status!=PandaLocale.TranslationStatus.Translated)&&requested==c.Language;
        bool untrackedChinese=actualProductionConnection&&c.Language!="ja"&&requested==c.Language&&rendered=="untracked"
            &&Regex.IsMatch(PandaLocalizedLabel.VisibleCharacters(text.text),@"[\u3400-\u9fff\uf900-\ufaff]");
        if(untrackedChinese){missing=true;c.report.untrackedTranslationFailures++;}
        bool fallback=requested==c.Language&&(results.Length>0&&rendered!=c.Language||rendered=="ko"||rendered=="mixed"||Regex.IsMatch(PandaLocalizedLabel.VisibleCharacters(text.text),"[가-힣]"));
        bool japaneseFontRequired=requested==c.Language&&rendered==c.Language&&Regex.IsMatch(PandaLocalizedLabel.VisibleCharacters(text.text),@"[\u3040-\u30ff\u3400-\u9fff\uf900-\ufaff]");
        bool japaneseFontSelected=!japaneseFontRequired||HasExpectedLanguageFont(c,text);
        bool glyphs=text.font&&text.font.HasCharacters(PandaLocalizedLabel.VisibleCharacters(text.text),out uint[] _,true,false)
            &&(!resolved||resolver.GlyphStatus==PandaLocalizedLabel.GlyphCheckStatus.Complete&&!resolver.UsedGlyphFallback)
            &&(resolved||!label||label.GlyphStatus==PandaLocalizedLabel.GlyphCheckStatus.Complete&&!label.UsedGlyphFallback);
        Bounds ink=EN02SerializedLayout.VisibleGlyphBounds(text);Rect area=text.rectTransform.rect;
        bool outside=ink.size.sqrMagnitude>0&&(ink.min.x<area.xMin+text.margin.x-1||ink.max.x>area.xMax-text.margin.z+1||ink.min.y<area.yMin+text.margin.w-1||ink.max.y>area.yMax-text.margin.y+1);
        bool clipped=text.isTextOverflowing&&(text.overflowMode==TextOverflowModes.Ellipsis||text.overflowMode==TextOverflowModes.Truncate||text.overflowMode==TextOverflowModes.Masking);
        bool authoredAutoSmall=text.enableAutoSizing&&text.fontSize<text.fontSizeMin-.1f;
        bool small=false;
        bool collisions=false;
        for(int line=1;line<text.textInfo.lineCount;line++){var a=EN02SerializedLayout.VisibleLineGlyphBounds(text,line-1);var b=EN02SerializedLayout.VisibleLineGlyphBounds(text,line);if(a.size.y>0&&b.size.y>0&&a.min.y<b.max.y-.1f)collisions=true;}
        bool closingAtStart=false,openingAtEnd=false,unitBreak=false;
        if(c.Language!="ja"&&requested==c.Language&&rendered==c.Language)
        {
            const string closing="，。！？、；：）》」』】〉〕｝］!?;:,.)]}";
            const string opening="（《「『【〈〔｛［([{",units="秒分时時倍次个個位名楼樓%％金钻鑽s";
            char previousEnd='\0';
            for(int line=0;line<text.textInfo.lineCount;line++)
            {
                var visible=text.textInfo.characterInfo.Take(text.textInfo.characterCount).Where(ch=>ch.lineNumber==line&&ch.isVisible).Select(ch=>ch.character).ToArray();
                if(visible.Length==0)continue;char first=visible[0],last=visible[visible.Length-1];
                if(line>0){closingAtStart|=closing.IndexOf(first)>=0;unitBreak|=char.IsDigit(previousEnd)&&units.IndexOf(first)>=0;}
                if(line<text.textInfo.lineCount-1)openingAtEnd|=opening.IndexOf(last)>=0;
                previousEnd=last;
            }
            // Diagnostics require contextual/full-frame review, not an automatic pass or blanket suppression.
            if(closingAtStart||openingAtEnd||unitBreak)c.report.punctuationDiagnosticObservations++;
        }
        Vector2 origin=RectTransformUtility.WorldToScreenPoint(c.camera,text.transform.TransformPoint(Vector3.zero));Vector2 up=RectTransformUtility.WorldToScreenPoint(c.camera,text.transform.TransformPoint(Vector3.up));float pixels=Vector2.Distance(origin,up);
        Vector2 screenMin=RectTransformUtility.WorldToScreenPoint(c.camera,text.transform.TransformPoint(ink.min));Vector2 screenMax=RectTransformUtility.WorldToScreenPoint(c.camera,text.transform.TransformPoint(ink.max));
        var actualCanvas=text.GetComponentInParent<Canvas>();float actualCanvasScale=actualCanvas?c.DisplayRootCanvas(actualCanvas).scaleFactor:c.host.GetComponent<Canvas>().scaleFactor;
        float normalizedFont=text.fontSize*pixels/Mathf.Max(.0001f,actualCanvasScale),normalizedInk=ink.size.y*pixels/Mathf.Max(.0001f,actualCanvasScale);
        small=text is TextMeshProUGUI&&(normalizedFont<12.5f-.05f||authoredAutoSmall);
        bool offscreen=screenMax.x<0||screenMin.x>c.size.x||screenMax.y<0||screenMin.y>c.size.y;
        string source=c.sources.TryGetValue(text.GetInstanceID(),out var sourcePath)?sourcePath:"unresolved:"+domain;
        string target=c.targetIds.TryGetValue(text.GetInstanceID(),out var targetId)?targetId:text.name;
        if(source.StartsWith("unresolved:",StringComparison.Ordinal))
        {
            MonoBehaviour generator=text.GetComponentInParent<TokenExchangeView>(true);
            if(!generator)generator=text.GetComponentInParent<GachaAcquisitionBadge>(true);
            if(generator){source=AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(generator));target="generated:"+IndexPath(text.transform,generator.transform)+":"+text.name;}
        }
        Vector2 slotFramePixels=Vector2.zero,slotExpectedPixels=Vector2.zero;bool slotPixelsMatch=true;string slotContext="";var slotOwner=text.GetComponentInParent<UIGachaCardSlot>(true);
        if(slotOwner){var frame=Read<Image>(slotOwner,"_star1Frame").rectTransform;Vector2 a=RectTransformUtility.WorldToScreenPoint(c.camera,frame.TransformPoint(frame.rect.min)),b=RectTransformUtility.WorldToScreenPoint(c.camera,frame.TransformPoint(frame.rect.max));slotFramePixels=new Vector2(Mathf.Abs(b.x-a.x),Mathf.Abs(b.y-a.y));var chain=new List<string>();for(var p=text.transform;p&&p!=slotOwner.transform.parent;p=p.parent)chain.Add(p.name+":"+p.localScale.ToString("F4"));slotContext=string.Join(" <- ",chain);Vector3 relative=Vector3.one;var root=measurementCanvas?c.DisplayRootCanvas(measurementCanvas).transform:null;for(var p=frame.transform;p&&p!=root;p=p.parent)relative=Vector3.Scale(relative,p.localScale);float expectedScale=measurementCanvas?c.ExpectedCanvasScale(c.DisplayRootCanvas(measurementCanvas)):1;slotExpectedPixels=new Vector2(Mathf.Abs(frame.rect.width*relative.x*expectedScale),Mathf.Abs(frame.rect.height*relative.y*expectedScale));slotPixelsMatch=Vector2.Distance(slotExpectedPixels,slotFramePixels)<1;if(actualProductionConnection){c.report.slotFramePixelChecks++;if(!slotPixelsMatch)c.report.slotFramePixelFailures++;}}
        bool outsideOwnTMP=outside, numericPlateChecked=false, numericPlateFits=false;string numericFrame="";
        // These six saved numeric consumers intentionally use a small TMP rect inside their wider authored pale writing plate.

        if(domain=="recipe-upgrade"&&source==Stage&&NumericFrames.TryGetValue(target,out var expectedFrameId))
        {
            numericPlateChecked=true;var image=text.transform.parent.GetComponent<Image>();
            string actualId=image&&c.authoredIds.TryGetValue(image.GetInstanceID(),out var imageId)?imageId:"missing";
            numericFrame=Stage+"#"+actualId+":"+(image?image.name:"missing");
            bool exactFrame=image&&actualId==expectedFrameId&&Regex.IsMatch(text.text,@"^[0-9,.]+[A-Z]?s?$");
            numericPlateFits=exactFrame&&(bool)CallStatic(typeof(EN02ShopChecks),"CompactInsidePlate",text,ink,image);
            outside=!numericPlateFits;c.report.numericPlateChecks++;if(!numericPlateFits)c.report.numericPlateFailures++;
        }
        foreach(var result in results)
        {
            if(actualProductionConnection&&!string.IsNullOrEmpty(result.Key)){c.keys.Add(result.Key);string ownerId=resolved?resolver.DataIdentifier:label?label.DataIdentifier:null;c.uses.Add(source+"#"+target+"|"+(string.IsNullOrEmpty(ownerId)?"static":ownerId)+"|"+result.Key);}
        }
        if(actualProductionConnection)
        {
            c.report.measuredLabels++;if(missing)c.report.missingTranslations++;if(fallback)c.report.sourceFallbacks++;if(!glyphs)c.report.glyphFailures++;if(!japaneseFontSelected)c.report.japaneseFontFailures++;
            if(outside)c.report.overflow++;if(clipped)c.report.clipping++;if(small)c.report.smallText++;if(collisions)c.report.lineCollisions++;if(offscreen)c.report.offscreenLabels++;
            if(resolved&&results.Length==0)c.report.unknownDynamicLabels++;
        }
        else{c.report.stressObservations++;if(outside)c.report.stressOverflow++;if(clipped)c.report.stressClipping++;if(small)c.report.stressSmallText++;if(!glyphs)c.report.stressGlyphFailures++;}
        var originalRoleFont=c.AuthoredFont(text,resolved?(TMP_FontAsset)Read(resolver,"originalFont"):label?label.OriginalFont:null);
        var roleCatalog=Resources.Load<PandaLocalizedFontCatalog>("PandaLocalizedFonts");
        var expectedCatalogRole=roleCatalog?roleCatalog.SelectForLanguage(originalRoleFont,c.Language):null;
        bool atlasMatches=text.font&&text.fontSharedMaterial&&text.fontSharedMaterial.HasProperty(ShaderUtilities.ID_MainTex)
            &&text.fontSharedMaterial.GetTexture(ShaderUtilities.ID_MainTex)==text.font.atlasTexture;
        if(actualProductionConnection&&japaneseFontRequired&&expectedCatalogRole)Require(c,atlasMatches,"Display role must use its selected font atlas material: "+source+"#"+target);
        c.report.observations.Add(new Observation{authoredSourceFont=originalRoleFont?AssetDatabase.GetAssetPath(originalRoleFont):"",authoredSourceFontFile=originalRoleFont?AssetDatabase.GetAssetPath(originalRoleFont.sourceFontFile):"",catalogRoleFontSource=expectedCatalogRole?AssetDatabase.GetAssetPath(expectedCatalogRole.sourceFontFile):"",actualMaterialName=text.fontSharedMaterial?text.fontSharedMaterial.name:"",authoredDisplayRole=expectedCatalogRole,materialAtlasMatchesFont=atlasMatches,autoSizeRatio=text.enableAutoSizing?text.fontSize/Mathf.Max(.001f,text.fontSizeMax):1,actualProductionConnection=actualProductionConnection,outsideOwnTMPArea=outsideOwnTMP,numericParentFrameChecked=numericPlateChecked,numericParentFrameFits=numericPlateFits,numericParentFrame=numericFrame,domain=domain,model=model,source=source,target=target,key=key,text=text.text,requestedLanguage=requested,renderedLanguage=rendered,status=string.Join("|",results.Select(r=>r.Status.ToString()).Distinct()),font=text.font?text.font.name:"",fontSource=text.font?AssetDatabase.GetAssetPath(text.font.sourceFontFile):"",width=c.size.x,height=c.size.y,lines=text.textInfo.lineCount,fontSize=text.fontSize,nominalScreenPixels=text.fontSize*pixels,inkScreenHeight=ink.size.y*pixels,normalizedFullHDFontPixels=normalizedFont,normalizedFullHDInkPixels=normalizedInk,inspectorBelow14=text.fontSize<13.95f,belowAuthoredAutoMinimum=authoredAutoSmall,japaneseFontRequired=japaneseFontRequired,japaneseFontSelected=japaneseFontSelected,languageFontRequired=japaneseFontRequired,languageFontSelected=japaneseFontSelected,authoredArea=area.size,ink=ink.size,slotVisibleFrameScreenPixels=slotFramePixels,slotExpectedFrameScreenPixels=slotExpectedPixels,slotFramePixelMatch=slotPixelsMatch,slotScaleContext=slotContext,untrackedTranslation=untrackedChinese,closingPunctuationAtLineStart=closingAtStart,openingPunctuationAtLineEnd=openingAtEnd,numericUnitLineBreak=unitBreak,missingTranslation=missing,sourceFallback=fallback,glyphs=glyphs,outsideArea=outside,clipped=clipped,belowMinimum=small,lineCollision=collisions,outsideViewport=offscreen});
    }
}
#endif
