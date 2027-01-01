#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class EN02ImageChecks
{
    // Explicit JP authoring reuses the existing catalog; source sprites and EN references stay intact.
    public static JObject PrepareJapaneseImages(string outputDirectory)
    {
        var jobs = JArray.Parse(File.ReadAllText("Logs/Localization/L10N_JA_01/image-jobs.json"));
        var rows = new JArray();
        var catalog = AssetDatabase.LoadAssetAtPath<PandaLocalizedSpriteCatalog>("Assets/Resources/PandaLocalizedSprites.asset");
        if (!catalog) throw new InvalidOperationException("Existing sprite catalog is missing.");
        var serialized = new SerializedObject(catalog);
        var variants = serialized.FindProperty("variants");
        foreach (JObject job in jobs)
        {
            string sourcePath = (string)job["source"], japanesePath = (string)job["japanese"], generated = (string)job["generated"];
            if (!string.IsNullOrEmpty(generated))
            {
                var sourceTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                var edit = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                Texture2D resized = null;
                try
                {
                    if (!ImageConversion.LoadImage(sourceTexture, File.ReadAllBytes(sourcePath)) || !ImageConversion.LoadImage(edit, File.ReadAllBytes(generated)))
                        throw new InvalidOperationException("Invalid localization PNG: " + generated);
                    resized = FitJapaneseArtwork(sourceTexture, edit, job);
                    Directory.CreateDirectory(Path.GetDirectoryName(japanesePath));
                    File.WriteAllBytes(japanesePath, resized.EncodeToPNG());
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(sourceTexture); UnityEngine.Object.DestroyImmediate(edit);
                    if (resized) UnityEngine.Object.DestroyImmediate(resized);
                }
                AssetDatabase.ImportAsset(japanesePath, ImportAssetOptions.ForceSynchronousImport);
                var importer = (TextureImporter)AssetImporter.GetAtPath(japanesePath);
                var original = (TextureImporter)AssetImporter.GetAtPath(sourcePath);
                var sourceSettings = new TextureImporterSettings(); original.ReadTextureSettings(sourceSettings);
                importer.SetTextureSettings(sourceSettings);
                importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true; importer.mipmapEnabled = false; importer.npotScale = TextureImporterNPOTScale.None;
                importer.spritePixelsPerUnit = original.spritePixelsPerUnit; importer.spriteBorder = original.spriteBorder;
                importer.filterMode = original.filterMode; importer.wrapMode = original.wrapMode;
                importer.maxTextureSize = original.maxTextureSize; importer.textureCompression = original.textureCompression;
                importer.SaveAndReimport();
            }
            var source = AssetDatabase.LoadAssetAtPath<Sprite>(sourcePath);
            var japanese = AssetDatabase.LoadAssetAtPath<Sprite>(japanesePath);
            if (!source || !japanese) throw new InvalidOperationException("Missing JP sprite: " + sourcePath + " -> " + japanesePath);
            int index = -1;
            for (int i = 0; i < variants.arraySize; i++)
                if (variants.GetArrayElementAtIndex(i).FindPropertyRelative("source").objectReferenceValue == source) { index = i; break; }
            if (index < 0)
            {
                index = variants.arraySize; variants.arraySize++;
                variants.GetArrayElementAtIndex(index).FindPropertyRelative("source").objectReferenceValue = source;
                variants.GetArrayElementAtIndex(index).FindPropertyRelative("english").objectReferenceValue = null;
            }
            variants.GetArrayElementAtIndex(index).FindPropertyRelative("japanese").objectReferenceValue = japanese;
            rows.Add(new JObject { ["source"] = sourcePath, ["japanese"] = japanesePath, ["sourceRect"] = source.rect.ToString(), ["japaneseRect"] = japanese.rect.ToString() });
        }
        serialized.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(catalog); AssetDatabase.SaveAssetIfDirty(catalog);
        var report = new JObject { ["variants"] = rows.Count, ["rows"] = rows, ["sourcePixelsPreserved"] = true, ["method"] = "Native image_gen text edits fit by alpha>=128 colored bounds into the original canvas. Opaque-backed art preserves source alpha and source RGB outside its top-origin normalized textRegion, with an interior feather. Text-only banners retain edited alpha. Existing EN references retained." };
        File.WriteAllText(Path.Combine(outputDirectory, "ja-images-prepare.json"), report.ToString());
        return report;
    }

    // PNG/manifest rectangles use a top-left origin; Texture2D pixel arrays use a bottom-left origin.
    private static Texture2D FitJapaneseArtwork(Texture2D source, Texture2D edit, JObject job)
    {
        var original = source.GetPixels32(); var generated = edit.GetPixels32();
        RectInt sourceBounds = ColoredBounds(original, source.width, source.height);
        RectInt editBounds = ColoredBounds(generated, edit.width, edit.height);
        float scale = Mathf.Min((float)sourceBounds.width / editBounds.width, (float)sourceBounds.height / editBounds.height);
        float left = sourceBounds.x + (sourceBounds.width - editBounds.width * scale) * .5f;
        float bottom = sourceBounds.y + (sourceBounds.height - editBounds.height * scale) * .5f;
        bool preserve = (bool?)job["preserveSourceAlpha"] == true;
        // Lettering may protrude beyond an opaque sign. Its old exterior must be removable.
        bool preserveTextAlpha = (bool?)job["preserveSourceAlphaWithinTextRegion"] != false;
        bool whiteForegroundOnly = (bool?)job["whiteForegroundOnly"] == true;
        Color32 flatBackground = default;
        if (whiteForegroundOnly)
        {
            var rgba = job["backgroundColor"] as JArray;
            if (!preserve || rgba == null || rgba.Count != 4)
                throw new InvalidOperationException("White foreground extraction needs source-alpha preservation and explicit backgroundColor RGBA.");
            flatBackground = new Color32((byte)(int)rgba[0], (byte)(int)rgba[1], (byte)(int)rgba[2], (byte)(int)rgba[3]);
        }
        var region = job["textRegion"] as JObject;
        if (preserve && region == null) throw new InvalidOperationException("Opaque-backed JP artwork needs a top-origin textRegion: " + (string)job["source"]);
        Rect text = preserve
            ? new Rect((float)region["x"] * source.width,
                (1f - (float)region["y"] - (float)region["h"]) * source.height,
                (float)region["w"] * source.width, (float)region["h"] * source.height)
            : default;
        float feather = preserve ? Mathf.Min(6f, Mathf.Min(text.width, text.height) * .04f) : 0f;
        var result = new Color32[original.Length];
        for (int y = 0; y < source.height; y++)
        for (int x = 0; x < source.width; x++)
        {
            int index = y * source.width + x;
            var center = new Vector2(x + .5f, y + .5f);
            if (preserve && !text.Contains(center)) { result[index] = original[index]; continue; }
            float u = (center.x - left) / scale + editBounds.x - .5f;
            float v = (center.y - bottom) / scale + editBounds.y - .5f;
            Color32 sample = SamplePremultiplied(generated, edit.width, edit.height, u, v);
            if (whiteForegroundOnly)
            {
                // Keep only the white lettering actually generated by image_gen. The red
                // backing is a known source flat color, not newly drawn text or geometry.
                float white = Mathf.Clamp01((Mathf.Min(sample.r, Mathf.Min(sample.g, sample.b)) - 130f) / 120f);
                sample = Color32.Lerp(flatBackground, new Color32(255, 255, 255, flatBackground.a), white);
            }
            if (preserve)
            {
                // A region touching the canvas edge has no outside pixels there to blend into.
                float edge = Mathf.Min(Mathf.Min(text.xMin > 0f ? center.x - text.xMin : float.PositiveInfinity,
                    text.xMax < source.width ? text.xMax - center.x : float.PositiveInfinity),
                    Mathf.Min(text.yMin > 0f ? center.y - text.yMin : float.PositiveInfinity,
                    text.yMax < source.height ? text.yMax - center.y : float.PositiveInfinity));
                float amount = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / Mathf.Max(.01f, feather)));
                Color32 mixed = Color32.Lerp(original[index], sample, amount);
                if (preserveTextAlpha) mixed.a = original[index].a;
                result[index] = mixed;
            }
            else result[index] = sample;
        }
        var texture = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
        texture.SetPixels32(result); texture.Apply();
        return texture;
    }

    private static RectInt ColoredBounds(Color32[] pixels, int width, int height)
    {
        int left = width, bottom = height, right = -1, top = -1;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
            if (pixels[y * width + x].a >= 128)
            { left = Mathf.Min(left, x); right = Mathf.Max(right, x); bottom = Mathf.Min(bottom, y); top = Mathf.Max(top, y); }
        if (right < left || top < bottom) throw new InvalidOperationException("Localization artwork has no visible alpha>=128 pixels.");
        return new RectInt(left, bottom, right - left + 1, top - bottom + 1);
    }

    private static Color32 SamplePremultiplied(Color32[] pixels, int width, int height, float x, float y)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float dx = x - x0, dy = y - y0, alpha = 0f, red = 0f, green = 0f, blue = 0f;
        for (int oy = 0; oy < 2; oy++)
        for (int ox = 0; ox < 2; ox++)
        {
            int px = x0 + ox, py = y0 + oy;
            if (px < 0 || px >= width || py < 0 || py >= height) continue;
            Color32 color = pixels[py * width + px];
            float weightedAlpha = color.a * (ox == 0 ? 1f - dx : dx) * (oy == 0 ? 1f - dy : dy);
            alpha += weightedAlpha; red += color.r * weightedAlpha; green += color.g * weightedAlpha; blue += color.b * weightedAlpha;
        }
        if (alpha <= .001f) return new Color32(0, 0, 0, 0);
        return new Color32((byte)Mathf.Clamp(Mathf.RoundToInt(red / alpha), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(green / alpha), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(blue / alpha), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(alpha), 0, 255));
    }

    sealed class BrandMemoryPreferences : PandaLocale.IPreferenceStore
    {
        readonly Dictionary<string,string> values=new Dictionary<string,string>(StringComparer.Ordinal);
        public int reads,writes,saves;
        public BrandMemoryPreferences(string saved){if(saved!=null)values[PandaLocale.PreferenceKey]=saved;}
        public string GetString(string key,string defaultValue){reads++;return values.TryGetValue(key,out var value)?value:defaultValue;}
        public void SetString(string key,string value){writes++;values[key]=value;}
        public void Save(){saves++;}
        public void ResetCounters(){reads=writes=saves=0;}
    }

    // Original serialized Canvas/Image hierarchy, actual production localization lifecycle and animation clip.
    // All preferences and the deliberately cold locale state belong to BeginPreview's disposable memory scope.
    public static JObject RunBrandLogos(string outputDirectory,Transform parent,Camera camera,Action<Vector2Int> setSize,
        Action<string> capture,Action<EN02SerializedLayout> register,Func<string,TMPro.TMP_FontAsset> fontResolver)
    {
        Directory.CreateDirectory(outputDirectory);
        var catalog=Resources.Load<PandaLocalizedSpriteCatalog>("PandaLocalizedSprites");
        if(!catalog)throw new InvalidOperationException("Brand sprite catalog is missing.");
        var checks=new JArray();var cases=new JArray();var animationStates=new JArray();var captures=new JArray();var errors=new JArray();
        void Require(bool value,string identity,string detail=null){checks.Add(new JObject{["identity"]=identity,["passed"]=value,["detail"]=detail});if(!value)errors.Add(identity+(detail==null?"":" :: "+detail));}
        const BindingFlags flags=BindingFlags.Static|BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var stateField=typeof(PandaLocale).GetField("state",flags);
        object originalState=stateField.GetValue(null);
        var originalPreferences=originalState.GetType().GetField("Preferences",flags).GetValue(originalState);
        var clip=AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Animation/Intro/FirstIntro.anim");
        if(!clip)throw new InvalidOperationException("Original FirstIntro clip is missing.");
        var alphaBinding=AnimationUtility.GetCurveBindings(clip).Single(binding=>binding.path=="Second/Logo"&&binding.propertyName=="m_Color.a");
        var activeBinding=AnimationUtility.GetCurveBindings(clip).Single(binding=>binding.path=="Second/Logo"&&binding.propertyName=="m_IsActive");
        var alphaCurve=AnimationUtility.GetEditorCurve(clip,alphaBinding);var activeCurve=AnimationUtility.GetEditorCurve(clip,activeBinding);
        var spriteBindings=AnimationUtility.GetObjectReferenceCurveBindings(clip);
        Require(!spriteBindings.Any(binding=>binding.path=="Second/Logo"&&binding.propertyName=="m_Sprite"),"intro-logo-animation-has-no-sprite-reset");
        var languages=new[]{"ko","en","ja","zh-Hans","zh-Hant"};
        var titles=new Dictionary<string,string>{{"ko","모두의 레스토랑"},{"en","Everyone's Restaurant"},{"ja","みんなのレストラン"},{"zh-Hans","大家的餐厅"},{"zh-Hant","大家的餐廳"}};
        var sizes=new[]{new Vector2Int(1920,1080),new Vector2Int(1280,720),new Vector2Int(1024,768)};
        var jobs=new[]{new{kind="loading",scene="Assets/Scenes/LoadingScene.unity",image=806527775L,source="Assets/Sprites/Loading/로딩_타이틀.png"},
            new{kind="intro",scene="Assets/Scenes/IntroScene.unity",image=123219921L,source="Assets/Sprites/Intro/UI_인트로_4번씬_모두의 레스토랑.png"}};
        int fixtureWrites=0,fixtureSaves=0;
        foreach(var job in jobs)
        {
            var blocks=Regex.Matches(File.ReadAllText(job.scene),@"(?ms)^--- !u!(?<type>\d+) &(?<id>\d+)[^\n]*\n.*?(?=^--- !u!|\z)").Cast<Match>().ToDictionary(m=>long.Parse(m.Groups["id"].Value),m=>m.Value);
            long imageGo=EN02SerializedLayout.Ref(blocks[job.image],"m_GameObject");
            long imageRect=blocks.First(pair=>pair.Value.StartsWith("--- !u!224",StringComparison.Ordinal)&&EN02SerializedLayout.Ref(pair.Value,"m_GameObject")==imageGo).Key;
            long canvasRect=imageRect;while(EN02SerializedLayout.Ref(blocks[canvasRect],"m_Father")!=0)canvasRect=EN02SerializedLayout.Ref(blocks[canvasRect],"m_Father");
            long firstRect=0;
            if(job.kind=="intro")
            {
                long firstGo=blocks.Single(pair=>pair.Value.StartsWith("--- !u!1 &",StringComparison.Ordinal)&&Regex.IsMatch(pair.Value,@"(?m)^  m_Name: First\r?$" )).Key;
                firstRect=blocks.First(pair=>pair.Value.StartsWith("--- !u!224",StringComparison.Ordinal)&&EN02SerializedLayout.Ref(pair.Value,"m_GameObject")==firstGo).Key;
            }
            var source=AssetDatabase.LoadAssetAtPath<Sprite>(job.source);
            Require(source,"original-source-exists:"+job.kind);
            foreach(string language in languages)
                Require(language=="ko"||catalog.ForLanguage(source,language),"brand-catalog-variant:"+job.kind+":"+language);
            foreach(string saved in languages.Concat(new string[]{null,"invalid-saved-language"}))
            foreach(var size in sizes)
            {
                string expectedLanguage=saved!=null&&languages.Contains(saved)?saved:"ko";
                string fixture=job.kind+":"+(saved??"missing")+":"+size.x+"x"+size.y;
                var store=new BrandMemoryPreferences(saved);
                using(PandaLocale.BeginPreview(null,store,fontResolver:fontResolver))
                {
                    object ownedState=stateField.GetValue(null);
                    Require(!ReferenceEquals(ownedState,originalState)&&ReferenceEquals(ownedState.GetType().GetField("Preferences",flags).GetValue(ownedState),store),"isolated-memory-state:"+fixture);
                    // BeginPreview itself loads synchronously. Reset only its owned Loaded/Active fields so the
                    // original Image lifecycle's first Current read exercises cold Ensure with the supplied store.
                    ownedState.GetType().GetField("Loaded",flags).SetValue(ownedState,false);
                    ownedState.GetType().GetField("Active",flags).SetValue(ownedState,0);
                    store.ResetCounters();
                    using(var layout=EN02SerializedLayout.BuildAtRect(job.scene,canvasRect,parent))
                    {
                        register(layout);var image=layout.Get<Image>(job.image);var binding=image?image.GetComponent<PandaLocalizedImage>():null;
                        var selected=catalog.ForLanguage(source,expectedLanguage);if(!selected)selected=source;
                        bool selectedBeforeFirstRender=image&&binding&&image.sprite==selected&&binding.SourceSprite==source;
                        bool initiallyInactive=image&&!image.gameObject.activeInHierarchy;
                        Require(image&&binding&&binding.SourceSprite==source&&(initiallyInactive||selectedBeforeFirstRender),"visible-selected-before-first-camera-render:"+fixture,AssetDatabase.GetAssetPath(image?image.sprite:null));
                        Require(PandaLocale.Current==expectedLanguage&&store.reads==1,"cold-saved-preference-read:"+fixture,"reads="+store.reads+", language="+PandaLocale.Current);
                        Require(PandaLocale.Text("brand.title","모두의 레스토랑")==titles[expectedLanguage],"brand-title-key:"+fixture);
                        var rect=image.rectTransform;var originalSize=rect.sizeDelta;var originalPosition=rect.anchoredPosition;var originalScale=rect.localScale;
                        bool preserveAspect=image.preserveAspect;bool raycast=image.raycastTarget;var material=image.material;
                        Require(preserveAspect,"brand-preserve-aspect:"+fixture);
                        GameObject first=job.kind=="intro"?layout.Get<RectTransform>(firstRect).gameObject:null;
                        if(first)
                        {
                            foreach(float time in new[]{0f,24.9f,25f,25.5f,26f})
                            {
                                clip.SampleAnimation(first,time);
                                EN02SerializedLayout.SetDisplayActive(image.gameObject,image.gameObject.activeSelf);
                                bool activeExpected=activeCurve.Evaluate(time)>.5f;float alphaExpected=alphaCurve.Evaluate(time);
                                bool pass=image.gameObject.activeSelf==activeExpected&&Mathf.Abs(image.color.a-alphaExpected)<.001f&&(!activeExpected||image.sprite==selected);
                                Require(pass,"original-animation-pose:"+fixture+":"+time,"active="+image.gameObject.activeSelf+", alpha="+image.color.a);
                                animationStates.Add(new JObject{["fixture"]=fixture,["time"]=time,["active"]=image.gameObject.activeSelf,["expectedActive"]=activeExpected,["alpha"]=image.color.a,["expectedAlpha"]=alphaExpected,["sprite"]=AssetDatabase.GetAssetPath(image.sprite),["passed"]=pass});
                            }
                        }
                        Require(image.gameObject.activeInHierarchy&&image.sprite==selected,"first-visible-logo-selected:"+fixture);
                        setSize(size);layout.RefreshViewport();Canvas.ForceUpdateCanvases();
                        foreach(var label in layout.Root.GetComponentsInChildren<PandaLocalizedLabel>(false))
                        {
                            label.Refresh();var result=label.LastResult;
                            Require(result!=null&&result.Language==expectedLanguage&&result.Text==PandaLocale.Text(result.Key,result.Text),"visible-progress-language:"+fixture+":"+result?.Key);
                        }
                        // Same open screen, same-language calls, hidden locale change, reentry, repeated loading/intro poses.
                        foreach(string language in new[]{"ko","en","ja","zh-Hans","zh-Hant","ko",expectedLanguage,expectedLanguage})
                        {
                            PandaLocale.SetLanguage(language,false);var variant=catalog.ForLanguage(source,language);var expected=variant?variant:source;
                            Require(image.sprite==expected&&binding.SourceSprite==source,"open-logo-language-cycle:"+fixture+":"+language);
                        }
                        EN02SerializedLayout.SetDisplayActive(image.gameObject,false);
                        string inactiveLanguage=expectedLanguage=="zh-Hant"?"ja":"zh-Hant";
                        PandaLocale.SetLanguage(inactiveLanguage,false);
                        EN02SerializedLayout.SetDisplayActive(image.gameObject,true);
                        Require(image.sprite==catalog.ForLanguage(source,inactiveLanguage),"inactive-language-latest-on-enable:"+fixture);
                        PandaLocale.SetLanguage(expectedLanguage,false);
                        PandaLocalizedImage.SetSprite(image,source);PandaLocalizedImage.SetSprite(image,source);
                        Require(image.sprite==selected&&binding.SourceSprite==source,"same-source-rebind:"+fixture);
                        if(first)
                        {
                            clip.SampleAnimation(first,0);EN02SerializedLayout.SetDisplayActive(image.gameObject,false);
                            clip.SampleAnimation(first,26);EN02SerializedLayout.SetDisplayActive(image.gameObject,image.gameObject.activeSelf);
                            Require(image.sprite==selected&&image.gameObject.activeInHierarchy&&Mathf.Abs(image.color.a-1)<.001f,"repeated-intro-final-pose:"+fixture);
                        }
                        Require(rect.sizeDelta==originalSize&&rect.anchoredPosition==originalPosition&&rect.localScale==originalScale&&image.preserveAspect==preserveAspect&&image.raycastTarget==raycast&&image.material==material,"original-logo-display-properties:"+fixture);
                        Require(store.writes==0&&store.saves==0,"no-preference-writes:"+fixture);
                        if(saved!=null&&languages.Contains(saved))
                        {
                            string captureName="brand-"+job.kind+"-"+saved;capture(captureName);
                            captures.Add(Path.GetFullPath(Path.Combine(outputDirectory,captureName+"-"+size.x+"x"+size.y+".png")));
                        }
                        cases.Add(new JObject{["kind"]=job.kind,["saved"]=saved,["expectedLanguage"]=expectedLanguage,["width"]=size.x,["height"]=size.y,["selectedBeforeFirstRender"]=selectedBeforeFirstRender,["initiallyInactive"]=initiallyInactive,["firstActivationSelected"]=image.sprite==selected,["source"]=job.source,["sprite"]=AssetDatabase.GetAssetPath(image.sprite),["preferenceReads"]=store.reads,["preferenceWrites"]=store.writes,["preferenceSaves"]=store.saves});
                    }
                    fixtureWrites+=store.writes;fixtureSaves+=store.saves;
                }
                Require(ReferenceEquals(stateField.GetValue(null),originalState)&&ReferenceEquals(originalState.GetType().GetField("Preferences",flags).GetValue(originalState),originalPreferences),"original-state-and-store-restored:"+fixture);
            }
        }
        var report=new JObject{["passed"]=errors.Count==0,["fixtureCases"]=cases.Count,["checksCount"]=checks.Count,["fixturePreferenceWrites"]=fixtureWrites,["fixturePreferenceSaves"]=fixtureSaves,["savedLanguageCases"]=30,["missingOrInvalidCases"]=12,["normalGameCallbacks"]=0,["cases"]=cases,["checks"]=checks,["animationStates"]=animationStates,["captures"]=captures,["errors"]=errors,
            ["method"]="Original serialized Canvas hierarchy and the same two Image IDs. BeginPreview-owned memory state only is reset cold; actual Image OnEnable/Refresh calls Ensure, reads supplied selected preference and selects the Sprite before first visible camera render. An originally inactive intro Image may retain its source Sprite until actual OnEnable; every active animation pose must already use the selected Sprite. Original FirstIntro.SampleAnimation supplies real active/alpha poses, with no Logo Sprite curve. Actual production locale listeners, hidden reentry, same-source rebind and five-language cycles run without normal controllers or account callbacks.",
            ["limitations"]="EditMode lifecycle is explicitly invoked by the existing original-layout renderer. This is not normal Play, app restart, Android or real pointer skip. SkipIntroVideo is not called because it triggers normal Scene loading; original skip/timing scripts and animation hashes are checked separately for preservation. Animation sampling reaches the final visible pose only on a disposable passive clone."};
        File.WriteAllText(Path.Combine(outputDirectory,"brand-logo-checks.json"),report.ToString());
        return report;
    }

    public static JObject RunChinese(string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        var catalog=Resources.Load<PandaLocalizedSpriteCatalog>("PandaLocalizedSprites");
        if(!catalog)throw new InvalidOperationException("Localized sprite catalog is missing.");
        var entries=new SerializedObject(catalog).FindProperty("variants");
        var jobs=new List<(Sprite source,Sprite simplified,Sprite traditional)>();
        var reserves=new JArray();var errors=new JArray();var checks=new JArray();
        for(int i=0;i<entries.arraySize;i++)
        {
            var row=entries.GetArrayElementAtIndex(i);var source=row.FindPropertyRelative("source").objectReferenceValue as Sprite;
            var simplified=row.FindPropertyRelative("simplifiedChinese").objectReferenceValue as Sprite;
            var traditional=row.FindPropertyRelative("traditionalChinese").objectReferenceValue as Sprite;
            if(!source)continue;
            if(simplified||traditional)jobs.Add((source,simplified,traditional));
            else if(row.FindPropertyRelative("japanese").objectReferenceValue)reserves.Add(AssetDatabase.GetAssetPath(source));
        }
        if(jobs.Count!=30)errors.Add("Expected30 current Chinese information-image sources; actual "+jobs.Count);
        if(reserves.Count!=5)errors.Add("Expected5 existing Japanese reserve image sources without Chinese variants; actual "+reserves.Count);
        var scene=EditorSceneManager.NewPreviewScene();
        var owner=new GameObject("Chinese image identity",typeof(RectTransform),typeof(Image));
        var rendererOwner=new GameObject("Chinese renderer identity",typeof(SpriteRenderer));
        SceneManager.MoveGameObjectToScene(owner,scene);SceneManager.MoveGameObjectToScene(rendererOwner,scene);
        try
        {
            using(PandaLocale.BeginPreview("ko",new PandaLocale.MemoryPreferenceStore(),fontResolver:_=>null))
            {
                foreach(var job in jobs)
                {
                    var image=owner.GetComponent<Image>();var renderer=rendererOwner.GetComponent<SpriteRenderer>();
                    PandaLocalizedImage.SetSprite(image,job.source);PandaLocalizedImage.SetSprite(renderer,job.source);
                    bool pass=job.simplified&&job.traditional&&catalog.HasVariant(job.source);
                    foreach(string locale in ImageLocales)
                    {
                        PandaLocale.SetLanguage(locale,false);var translated=catalog.ForLanguage(job.source,locale);var expected=translated?translated:job.source;
                        pass&=image.sprite==expected&&renderer.sprite==expected;
                        owner.SetActive(false);rendererOwner.SetActive(false);PandaLocale.SetLanguage(locale=="zh-Hans"?"zh-Hant":"zh-Hans",false);PandaLocale.SetLanguage(locale,false);
                        owner.SetActive(true);rendererOwner.SetActive(true);pass&=image.sprite==expected&&renderer.sprite==expected;
                    }
                    foreach(string locale in new[]{"zh-Hans","zh-Hant"})
                    {
                        PandaLocale.SetLanguage(locale,false);var expected=catalog.ForLanguage(job.source,locale);
                        PandaLocalizedImage.SetSprite(image,null);PandaLocalizedImage.SetSprite(renderer,null);pass&=!image.sprite&&!renderer.sprite;
                        PandaLocalizedImage.SetSprite(image,job.source);PandaLocalizedImage.SetSprite(renderer,job.source);
                        PandaLocalizedImage.SetSprite(image,job.source);PandaLocalizedImage.SetSprite(renderer,job.source);
                        pass&=image.sprite==expected&&renderer.sprite==expected&&image.GetComponent<PandaLocalizedImage>().SourceSprite==job.source&&renderer.GetComponent<PandaLocalizedImage>().SourceSprite==job.source;
                    }
                    foreach(var sprite in new[]{job.simplified,job.traditional}.Where(sprite=>sprite))
                    {
                        var importer=AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(sprite)) as TextureImporter;
                        var original=AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(job.source)) as TextureImporter;
                        pass&=sprite.rect==job.source.rect&&sprite.pivot==job.source.pivot&&Mathf.Approximately(sprite.pixelsPerUnit,job.source.pixelsPerUnit)
                            &&sprite.border==job.source.border&&importer&&original&&importer.alphaIsTransparency==original.alphaIsTransparency;
                    }
                    checks.Add(new JObject{["kind"]="actual-catalog-image-and-renderer",["source"]=AssetDatabase.GetAssetPath(job.source),["simplifiedChinese"]=AssetDatabase.GetAssetPath(job.simplified),["traditionalChinese"]=AssetDatabase.GetAssetPath(job.traditional),["shared"]=job.simplified==job.traditional,["passed"]=pass});
                    if(!pass)errors.Add(AssetDatabase.GetAssetPath(job.source)+" source/variant/lifecycle/import geometry");
                }
                foreach(string locale in new[]{"zh-Hans","zh-Hant"})
                {
                    VerifyJapaneseSerializedImages(owner.transform,catalog,checks,errors,locale);
                    VerifyJapaneseRecipeConsumer(owner.transform,catalog,checks,errors,locale);
                    var raw=EN02DialogueChecks.CheckTutorialScreenshotLocalization(Path.Combine(outputDirectory,locale),locale);
                    checks.Add(new JObject{["kind"]="actual-tutorial-raw-image-consumer",["language"]=locale,["report"]=JObject.Parse(JsonUtility.ToJson(raw)),["passed"]=raw.success});
                    if(!raw.success)errors.Add(locale+" actual tutorial RawImage/crop/active-switch/reentry regression");
                }
                if(jobs.Count>1)VerifyChineseOnlyBindings(owner.transform,catalog,jobs[0].source,jobs[1].source,checks,errors);
            }
        }
        finally{UnityEngine.Object.DestroyImmediate(owner);UnityEngine.Object.DestroyImmediate(rendererOwner);EditorSceneManager.ClosePreviewScene(scene);}
        var report=new JObject{["passed"]=errors.Count==0,["simplifiedChineseSources"]=jobs.Count(job=>job.simplified),["traditionalChineseSources"]=jobs.Count(job=>job.traditional),["sharedVariants"]=jobs.Count(job=>job.simplified&&job.simplified==job.traditional),["reserveSourcesExcluded"]=reserves,["checks"]=checks,["errors"]=errors,
            ["method"]="Existing original Image subtrees and actual GachaCard Slot InitPresentation/SetImage/ClearData; Image and SpriteRenderer identity, active SC/TC switch, five-language return, reentry, empty/same/A-B-A, geometry and overlay state. A disposable catalog clone isolates the Chinese-only binding branch without changing persistent entries. No account/SDK/normal Play, and no claim of artwork text correctness without visual review."};
        File.WriteAllText(Path.Combine(outputDirectory,"zh-images-checks.json"),report.ToString());
        if(errors.Count>0)throw new InvalidOperationException("Chinese image source/reuse regression. Inspect zh-images-checks.json.");
        return report;
    }

    static void VerifyChineseOnlyBindings(Transform parent,PandaLocalizedSpriteCatalog original,Sprite source,Sprite alternate,JArray checks,JArray errors)
    {
        var copy=UnityEngine.Object.Instantiate(original);copy.hideFlags=HideFlags.HideAndDontSave;
        var data=new SerializedObject(copy);var variants=data.FindProperty("variants");variants.arraySize=1;
        var row=variants.GetArrayElementAtIndex(0);row.FindPropertyRelative("source").objectReferenceValue=source;
        row.FindPropertyRelative("english").objectReferenceValue=null;row.FindPropertyRelative("japanese").objectReferenceValue=null;
        row.FindPropertyRelative("simplifiedChinese").objectReferenceValue=original.ForLanguage(source,"zh-Hans");
        row.FindPropertyRelative("traditionalChinese").objectReferenceValue=original.ForLanguage(source,"zh-Hant");data.ApplyModifiedPropertiesWithoutUndo();
        var field=typeof(PandaLocalizedImage).GetField("catalog",BindingFlags.Static|BindingFlags.NonPublic);var retained=field.GetValue(null);
        var owners=new List<GameObject>();bool pass=copy.HasVariant(source)&&!copy.EnglishFor(source)&&!copy.JapaneseFor(source);
        try
        {
            field.SetValue(null,copy);
            foreach(bool spriteRenderer in new[]{false,true})
            {
                var go=spriteRenderer?new GameObject("Chinese-only production binding",typeof(SpriteRenderer)):new GameObject("Chinese-only production binding",typeof(RectTransform),typeof(Image));go.transform.SetParent(parent,false);owners.Add(go);
                var image=go.GetComponent<Image>();var renderer=go.GetComponent<SpriteRenderer>();
                void Set(Sprite sprite){if(spriteRenderer)PandaLocalizedImage.SetSprite(renderer,sprite);else PandaLocalizedImage.SetSprite(image,sprite);}
                Sprite Current()=>spriteRenderer?renderer.sprite:image.sprite;
                PandaLocale.SetLanguage("zh-Hans",false);Set(source);var binding=go.GetComponent<PandaLocalizedImage>();
                pass&=binding&&Current()==copy.ForLanguage(source,"zh-Hans");
                if(!binding)continue;
                var visible=new GameObject("legacy overlay initially visible");visible.transform.SetParent(go.transform,false);
                var hidden=new GameObject("legacy overlay initially hidden");hidden.transform.SetParent(go.transform,false);hidden.SetActive(false);
                var state=new SerializedObject(binding);var overlays=state.FindProperty("englishHiddenOverlays");overlays.arraySize=2;overlays.GetArrayElementAtIndex(0).objectReferenceValue=visible;overlays.GetArrayElementAtIndex(1).objectReferenceValue=hidden;state.ApplyModifiedPropertiesWithoutUndo();binding.Refresh();
                foreach(string locale in ImageLocales)
                {
                    PandaLocale.SetLanguage(locale,false);var selected=copy.ForLanguage(source,locale);pass&=Current()==(selected?selected:source)&&binding.SourceSprite==source;
                    pass&=visible.activeSelf==!selected&&!hidden.activeSelf;
                }
                foreach(string locale in new[]{"zh-Hans","zh-Hant"})
                {
                    PandaLocale.SetLanguage(locale,false);Set(alternate);pass&=Current()==alternate&&visible.activeSelf&&!hidden.activeSelf;
                    Set(source);Set(source);pass&=Current()==copy.ForLanguage(source,locale)&&!visible.activeSelf&&!hidden.activeSelf;
                    Set(null);pass&=!Current()&&visible.activeSelf&&!hidden.activeSelf;Set(source);
                    go.SetActive(false);PandaLocale.SetLanguage("ko",false);go.SetActive(true);pass&=Current()==source&&visible.activeSelf&&!hidden.activeSelf;
                }
            }
        }
        finally{field.SetValue(null,retained);foreach(var go in owners)UnityEngine.Object.DestroyImmediate(go);UnityEngine.Object.DestroyImmediate(copy);}
        checks.Add(new JObject{["kind"]="chinese-only-image-and-renderer-binding",["passed"]=pass,["source"]=AssetDatabase.GetAssetPath(source),["persistentCatalogMutated"]=false});
        if(!pass)errors.Add("Chinese-only binding/overlay restore/reuse failure");
    }

    public static JObject RunJapanese(string outputDirectory)
    {
        // Regression checks use committed catalog data, never authoring Logs manifests.
        var catalogAsset = Resources.Load<PandaLocalizedSpriteCatalog>("PandaLocalizedSprites");
        if (!catalogAsset) throw new InvalidOperationException("Localized sprite catalog is missing.");
        var entries = new SerializedObject(catalogAsset).FindProperty("variants");
        var jobs = new List<(Sprite source, Sprite japanese)>();
        for (int i = 0; i < entries.arraySize; i++)
        {
            var row = entries.GetArrayElementAtIndex(i);
            var source = row.FindPropertyRelative("source").objectReferenceValue as Sprite;
            var japanese = row.FindPropertyRelative("japanese").objectReferenceValue as Sprite;
            if (source && japanese) jobs.Add((source, japanese));
        }
        var checks = new JArray(); var errors = new JArray();
        var scene = EditorSceneManager.NewPreviewScene();
        var owner = new GameObject("JP sprite source identity", typeof(RectTransform), typeof(Image));
        var rendererOwner = new GameObject("JP renderer source identity", typeof(SpriteRenderer));
        SceneManager.MoveGameObjectToScene(owner, scene); SceneManager.MoveGameObjectToScene(rendererOwner, scene);
        try
        {
            using (PandaLocale.BeginPreview("ko", new PandaLocale.MemoryPreferenceStore(), fontResolver: _ => null))
            {
            foreach (var job in jobs)
            {
                var source = job.source; var japanese = job.japanese;
                string sourcePath = AssetDatabase.GetAssetPath(source);
                var catalog = Resources.Load<PandaLocalizedSpriteCatalog>("PandaLocalizedSprites");
                var image = owner.GetComponent<Image>(); var renderer = rendererOwner.GetComponent<SpriteRenderer>();
                PandaLocalizedImage.SetSprite(image, source); PandaLocalizedImage.SetSprite(renderer, source);
                bool pass = true;
                foreach (string locale in new[] { "ko", "ja", "en", "ja", "ko", "zh-Hans", "zh-Hant", "ja" })
                {
                    PandaLocale.SetLanguage(locale, false);
                    var selected = catalog.ForLanguage(source,locale);var expected = selected ? selected : source;
                    pass &= image.sprite == expected && renderer.sprite == expected;
                }
                owner.SetActive(false); PandaLocale.SetLanguage("ko", false); owner.SetActive(true);
                pass &= image.sprite == source;
                PandaLocale.SetLanguage("ja", false); PandaLocalizedImage.SetSprite(image, null);
                pass &= image.sprite == null;
                PandaLocalizedImage.SetSprite(image, source); PandaLocalizedImage.SetSprite(image, source);
                pass &= image.sprite == japanese && image.GetComponent<PandaLocalizedImage>().SourceSprite == source;
                checks.Add(new JObject { ["source"] = sourcePath, ["passed"] = pass, ["japaneseOnly"] = !catalog.EnglishFor(source) });
                if (!pass) errors.Add(sourcePath);
            }
            VerifyJapaneseSerializedImages(owner.transform, catalogAsset, checks, errors);
            VerifyJapaneseRecipeConsumer(owner.transform, catalogAsset, checks, errors);
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); UnityEngine.Object.DestroyImmediate(rendererOwner); EditorSceneManager.ClosePreviewScene(scene); }
        var report = new JObject { ["passed"] = errors.Count == 0, ["catalogVariants"] = jobs.Count, ["checks"] = checks, ["errors"] = errors,
            ["limitation"] = "Actual serialized image subtrees and actual GachaCard Slot InitPresentation/SetImage/ClearData run in an isolated preview Scene. Full SetData reads account ownership and was not called. Identity/lifecycle checks do not replace full-screen visual review, normal Play or device checks." };
        File.WriteAllText(Path.Combine(outputDirectory, "ja-images-checks.json"), report.ToString());
        if (errors.Count > 0) throw new InvalidOperationException("Japanese image source/reuse regression.");
        return report;
    }

    private static readonly string[] ImageLocales = { "ko", "zh-Hans", "zh-Hant", "zh-Hans", "zh-Hant", "ja", "en", "ko" };

    private static void VerifyJapaneseSerializedImages(Transform parent, PandaLocalizedSpriteCatalog catalog, JArray checks, JArray errors, string requiredLanguage="ja")
    {
        var inputs = JObject.Parse(File.ReadAllText("Assets/Editor/PandaRestaurant/Localization/EN02VerificationInputs.json"));
        var targets = new JArray(((JArray)inputs["imageTargets"]).Select(x => x.DeepClone()));
        const string stage = "Assets/Scenes/Stage1.unity";
        var blocks = Regex.Matches(File.ReadAllText(stage), @"(?ms)^--- !u!\d+ &(\d+)\r?\n(?:(?!^--- !u!).)*")
            .Cast<Match>().ToDictionary(m => long.Parse(m.Groups[1].Value), m => m.Value);
        foreach (long imageId in new long[] { 9979211,160021667,1357186966,1876945824,1775357479,2084849215,136149592,1658695438,4521769,1736482238,154708898,727368556,2966122801191892573 })
        {
            long go = long.Parse(Regex.Match(blocks[imageId], @"m_GameObject: \{fileID: (\d+)\}").Groups[1].Value);
            var rect = blocks.First(x => x.Value.StartsWith("--- !u!224", StringComparison.Ordinal)
                && Regex.IsMatch(x.Value, @"m_GameObject: \{fileID: " + go + @"\}"));
            targets.Add(new JObject { ["source"] = stage, ["rect"] = rect.Key.ToString(), ["target"] = imageId.ToString(), ["overlays"] = new JArray() });
        }
        foreach (JObject target in targets)
        {
            string path = (string)target["source"];
            using (var layout = EN02SerializedLayout.BuildAtRect(path, long.Parse((string)target["rect"]), parent))
            {
                var image = layout.Get<Image>(long.Parse((string)target["target"]));
                var binding = image ? image.GetComponent<PandaLocalizedImage>() : null;
                PandaLocale.SetLanguage("ko", false);
                EN02SerializedLayout.SetDisplayActive(layout.Root, false); EN02SerializedLayout.SetDisplayActive(layout.Root, true);
                Sprite source = binding ? binding.SourceSprite : null;
                bool pass = image && binding && source && catalog.ForLanguage(source,requiredLanguage);
                var overlays = ((JArray)target["overlays"]).Select(v => layout.Get<GameObject>(long.Parse((string)v))).Where(v => v).ToArray();
                var states = overlays.ToDictionary(v => v, v => v.activeSelf);
                foreach (string locale in ImageLocales)
                {
                    PandaLocale.SetLanguage(locale, false);
                    Sprite translated = catalog.ForLanguage(source, locale);
                    pass &= image && image.sprite == (translated ? translated : source) && binding.SourceSprite == source;
                    foreach (var overlay in states) pass &= overlay.Key.activeSelf == (overlay.Value && !translated);
                    EN02SerializedLayout.SetDisplayActive(layout.Root, false);
                    PandaLocale.SetLanguage(locale == "ja" ? "ko" : "ja", false);
                    PandaLocale.SetLanguage(locale, false);
                    EN02SerializedLayout.SetDisplayActive(layout.Root, true);
                    pass &= image && image.sprite == (translated ? translated : source);
                }
                checks.Add(new JObject { ["kind"] = "actual-serialized-image-lifecycle", ["source"] = path, ["target"] = (string)target["target"], ["passed"] = pass, ["overlays"] = overlays.Length });
                if (!pass) errors.Add(path + ":" + (string)target["target"] + " actual image binding/reentry/overlay");
            }
        }
    }

    private static void VerifyJapaneseRecipeConsumer(Transform parent, PandaLocalizedSpriteCatalog catalog, JArray checks, JArray errors, string requiredLanguage="ja")
    {
        const string prefab = "Assets/Prefabs/UI/UIGacha/GachaCard Slot.prefab";
        var root = Regex.Matches(File.ReadAllText(prefab), @"(?ms)^--- !u!224 &(\d+)\r?\n(?:(?!^--- !u!).)*").Cast<Match>()
            .First(m => m.Value.Contains("m_Father: {fileID: 0}"));
        var sprites = Resources.LoadAll<Sprite>("ItemData/GachaItemData/Sprites").GroupBy(x => x.name.Trim().Split('_')[0]).ToDictionary(x => x.Key, x => x.First());
        var owned = new List<GachaItemData>();
        try
        {
            using (var layout = EN02SerializedLayout.BuildAtRect(prefab, long.Parse(root.Groups[1].Value), parent, typeof(UIGachaCardSlot), typeof(UIItemStar)))
            {
                EN02SerializedLayout.SetDisplayActive(layout.Root, true);
                var card = layout.Objects.Values.OfType<UIGachaCardSlot>().Single();
                card.InitPresentation();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var setImage = typeof(UIGachaCardSlot).GetMethod("SetImage", flags);
                var clear = typeof(UIGachaCardSlot).GetMethod("ClearData", flags);
                var image = (Image)typeof(UIGachaCardSlot).GetField("_skinImage", flags).GetValue(card);
                foreach (string line in Resources.Load<TextAsset>("ItemData/GachaItemData/GachaItemList").text.Split('\n').Skip(1))
                {
                    var row = line.TrimEnd('\r').Split(',');
                    if (row.Length < 12 || !Regex.IsMatch(row[0].Trim(), @"^GOTCHA(?:9[1-9]|10[0-4])$")) continue;
                    string id = row[0].Trim();
                    sprites.TryGetValue(id, out var source);
                    Enum.TryParse(row[8].Trim(), out UpgradeType upgrade);
                    Func<string, int> number = value => int.TryParse(value.Trim(), out int n) ? n : 0;
                    Func<string, float> real = value => float.TryParse(value.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float n) ? n : 0;
                    owned.Add(GachaItemData.Create(id, row[1], row[2], number(row[4]), number(row[5]), number(row[6]), upgrade, real(row[9]), real(row[10]), Mathf.Max(1, number(row[11])), source));
                }
                if (owned.Count != 14) throw new InvalidOperationException("Expected14 actual recipe-item CSV rows, got " + owned.Count);
                foreach (var data in owned)
                {
                    bool pass = data.Sprite && catalog.ForLanguage(data.Sprite,requiredLanguage);
                    foreach (string locale in ImageLocales)
                    {
                        PandaLocale.SetLanguage(locale, false);
                        setImage.Invoke(card, new object[] { data });
                        Sprite variant = catalog.ForLanguage(data.Sprite, locale);
                        pass &= image.sprite == (variant ? variant : data.Sprite);
                        var alternate = owned.First(x => x != data);
                        setImage.Invoke(card, new object[] { alternate }); setImage.Invoke(card, new object[] { data });
                        setImage.Invoke(card, new object[] { data });
                        pass &= image.sprite == (variant ? variant : data.Sprite);
                        clear.Invoke(card, null); pass &= !image.sprite;
                        setImage.Invoke(card, new object[] { data });
                        EN02SerializedLayout.SetDisplayActive(layout.Root, false);
                        PandaLocale.SetLanguage(locale == "ja" ? "ko" : "ja", false); PandaLocale.SetLanguage(locale, false);
                        EN02SerializedLayout.SetDisplayActive(layout.Root, true);
                        pass &= image.sprite == (variant ? variant : data.Sprite) && image.GetComponent<PandaLocalizedImage>().SourceSprite == data.Sprite;
                    }
                    checks.Add(new JObject { ["kind"] = "actual-recipe-card-image-consumer", ["source"] = prefab, ["model"] = data.Id, ["passed"] = pass,
                        ["method"] = "Serialized Clone -> InitPresentation -> production SetImage/ ClearData -> locale/reentry/A-B-A/same data. Full SetData ownership reads intentionally excluded." });
                    if (!pass) errors.Add(prefab + ":" + data.Id + " actual recipe image consumer");
                }
            }
        }
        finally { foreach (var data in owned) UnityEngine.Object.DestroyImmediate(data); }
    }
    [Serializable] public sealed class Report
    {
        public int variants, staticBindings, catalogEntriesBefore, catalogEntriesAfter;
        public JObject tutorialScreenshot;
        public bool openLocaleChange, inactiveRefresh, reuse, koreanRestore, missingForeignReturnsSource, originalSpriteReferencesPreserved, staticLocaleBindings = true;
        public bool japaneseCatalogPreserved = true;
        public bool chineseCatalogPreserved = true, availableForeignVariantSelected = true;
        public readonly List<string> pairs = new List<string>();
        public readonly List<string> problems = new List<string>();
        public string limitation = "Original image pixels and current-reference graph were reviewed separately. These checks cover source/variant identity, actual serialized image bindings, and pure Image/SpriteRenderer reuse; final UI captures provide layout evidence.";
    }
    public static Report Run(string outputDirectory)
    {
        var report = new Report();
        string input = "Assets/Editor/PandaRestaurant/Localization/EN02VerificationInputs.json";
        var inputs = JObject.Parse(File.ReadAllText(input));
        var pairs = (JArray)inputs["imagePairs"];
        foreach (var pair in pairs)
        {
            string source = (string)pair["source"], english = (string)pair["english"];
            AssetDatabase.ImportAsset(english, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(english);
            var original = (TextureImporter)AssetImporter.GetAtPath(source);
            bool changed = importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single || !importer.alphaIsTransparency;
            importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.spritePixelsPerUnit = original.spritePixelsPerUnit;
            importer.textureCompression = original.textureCompression;
            importer.filterMode = original.filterMode;
            if (changed) importer.SaveAndReimport();
        }
        const string catalogPath = "Assets/Resources/PandaLocalizedSprites.asset";
        var catalog = AssetDatabase.LoadAssetAtPath<PandaLocalizedSpriteCatalog>(catalogPath);
        if (!catalog) { catalog = ScriptableObject.CreateInstance<PandaLocalizedSpriteCatalog>(); AssetDatabase.CreateAsset(catalog, catalogPath); }
        var serialized = new SerializedObject(catalog);
        var variants = serialized.FindProperty("variants");
        report.catalogEntriesBefore = variants.arraySize;
        var japaneseBefore = new Dictionary<Sprite, Sprite>();
        var chineseBefore = new Dictionary<Sprite, (Sprite simplified,Sprite traditional)>();
        for (int i = 0; i < variants.arraySize; i++)
        {
            var entry = variants.GetArrayElementAtIndex(i);
            var original = entry.FindPropertyRelative("source").objectReferenceValue as Sprite;
            if (original) japaneseBefore[original] = entry.FindPropertyRelative("japanese").objectReferenceValue as Sprite;
            if (original) chineseBefore[original]=(entry.FindPropertyRelative("simplifiedChinese").objectReferenceValue as Sprite,entry.FindPropertyRelative("traditionalChinese").objectReferenceValue as Sprite);
        }
        for (int i = 0; i < pairs.Count; i++)
        {
            string sourcePath = (string)pairs[i]["source"], englishPath = (string)pairs[i]["english"];
            var source = AssetDatabase.LoadAssetAtPath<Sprite>(sourcePath); var english = AssetDatabase.LoadAssetAtPath<Sprite>(englishPath);
            if (!source || !english) throw new InvalidOperationException("Missing source or English sprite: " + sourcePath);
            int index = -1;
            for (int j = 0; j < variants.arraySize; j++)
                if (variants.GetArrayElementAtIndex(j).FindPropertyRelative("source").objectReferenceValue == source) { index = j; break; }
            if (index < 0)
            {
                index = variants.arraySize; variants.arraySize++;
                variants.GetArrayElementAtIndex(index).FindPropertyRelative("source").objectReferenceValue = source;
                variants.GetArrayElementAtIndex(index).FindPropertyRelative("japanese").objectReferenceValue = null;
                variants.GetArrayElementAtIndex(index).FindPropertyRelative("simplifiedChinese").objectReferenceValue = null;
                variants.GetArrayElementAtIndex(index).FindPropertyRelative("traditionalChinese").objectReferenceValue = null;
            }
            variants.GetArrayElementAtIndex(index).FindPropertyRelative("english").objectReferenceValue = english;
            report.pairs.Add(sourcePath + " -> " + englishPath);
        }
        serialized.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(catalog); AssetDatabase.SaveAssetIfDirty(catalog);
        report.catalogEntriesAfter = variants.arraySize;
        report.japaneseCatalogPreserved = report.catalogEntriesAfter >= report.catalogEntriesBefore;
        foreach (var original in japaneseBefore)
        {
            int index = -1;
            for (int j = 0; j < variants.arraySize; j++)
                if (variants.GetArrayElementAtIndex(j).FindPropertyRelative("source").objectReferenceValue == original.Key) { index = j; break; }
            report.japaneseCatalogPreserved &= index >= 0 && variants.GetArrayElementAtIndex(index).FindPropertyRelative("japanese").objectReferenceValue == original.Value;
            report.chineseCatalogPreserved &= index >= 0 && variants.GetArrayElementAtIndex(index).FindPropertyRelative("simplifiedChinese").objectReferenceValue == chineseBefore[original.Key].simplified
                && variants.GetArrayElementAtIndex(index).FindPropertyRelative("traditionalChinese").objectReferenceValue == chineseBefore[original.Key].traditional;
        }
        report.variants = pairs.Count;
        var previewScene = EditorSceneManager.NewPreviewScene();
        var owner = new GameObject("EN02 localized sprite identity", typeof(RectTransform), typeof(Image));
        var rendererOwner = new GameObject("EN02 localized food renderer", typeof(SpriteRenderer));
        SceneManager.MoveGameObjectToScene(owner, previewScene);
        SceneManager.MoveGameObjectToScene(rendererOwner, previewScene);
        try
        {
            using (PandaLocale.BeginPreview("ko", new PandaLocale.MemoryPreferenceStore(), fontResolver: _ => null))
            {
                var source = AssetDatabase.LoadAssetAtPath<Sprite>((string)pairs[0]["source"]);
                var english = AssetDatabase.LoadAssetAtPath<Sprite>((string)pairs[0]["english"]);
                var image = owner.GetComponent<Image>();
                PandaLocalizedImage.SetSprite(image, source);
                PandaLocale.SetLanguage("en", false); report.openLocaleChange = image.sprite == english;
                owner.SetActive(false); PandaLocale.SetLanguage("ko", false); owner.SetActive(true);
                owner.GetComponent<PandaLocalizedImage>().Refresh(); report.inactiveRefresh = image.sprite == source;
                PandaLocale.SetLanguage("en", false); PandaLocalizedImage.SetSprite(image, null);
                PandaLocale.SetLanguage("ko", false); PandaLocale.SetLanguage("en", false); report.reuse = image.sprite == null;
                PandaLocalizedImage.SetSprite(image, source); PandaLocale.SetLanguage("zh-Hans", false);
                var foreign=catalog.ForLanguage(source,"zh-Hans");
                report.missingForeignReturnsSource = foreign || image.sprite == source;
                report.availableForeignVariantSelected = image.sprite == (foreign?foreign:source);
                PandaLocale.SetLanguage("ko", false); report.koreanRestore = image.sprite == source;
                report.originalSpriteReferencesPreserved = owner.GetComponent<PandaLocalizedImage>().SourceSprite == source;
                var renderer = rendererOwner.GetComponent<SpriteRenderer>();
                var foodSource = AssetDatabase.LoadAssetAtPath<Sprite>((string)pairs[1]["source"]);
                var foodEnglish = AssetDatabase.LoadAssetAtPath<Sprite>((string)pairs[1]["english"]);
                PandaLocalizedImage.SetSprite(renderer, foodSource); PandaLocale.SetLanguage("en", false);
                report.openLocaleChange &= renderer.sprite == foodEnglish;
                PandaLocale.SetLanguage("ko", false); report.koreanRestore &= renderer.sprite == foodSource;
                foreach (var row in (JArray)inputs["imageTargets"])
                {
                    using (var layout = EN02SerializedLayout.BuildAtRect((string)row["source"], long.Parse((string)row["rect"]), owner.transform))
                    {
                        var actual = layout.Get<Image>(long.Parse((string)row["target"]));
                        var original = AssetDatabase.LoadAssetAtPath<Sprite>((string)row["original"]);
                        var variant = AssetDatabase.LoadAssetAtPath<Sprite>((string)row["english"]);
                        PandaLocale.SetLanguage("ko", false);
                        EN02SerializedLayout.SetDisplayActive(layout.Root, true);
                        report.staticLocaleBindings &= actual && actual.sprite == original;
                        PandaLocale.SetLanguage("en", false);
                        report.staticLocaleBindings &= actual && actual.sprite == variant;
                        if (!actual || actual.sprite != variant) report.problems.Add((string)row["source"] + ":" + (string)row["target"] + " English sprite did not refresh.");
                        foreach (var overlay in (JArray)row["overlays"])
                        {
                            report.staticLocaleBindings &= !layout.Get<GameObject>(long.Parse((string)overlay)).activeSelf;
                            if (layout.Get<GameObject>(long.Parse((string)overlay)).activeSelf) report.problems.Add((string)row["source"] + ":" + (string)overlay + " Legacy lettering ground remained active over the text-free English sign.");
                        }
                        EN02SerializedLayout.SetDisplayActive(layout.Root, false);
                        PandaLocale.SetLanguage("ko", false);
                        EN02SerializedLayout.SetDisplayActive(layout.Root, true);
                        report.staticLocaleBindings &= actual && actual.sprite == original;
                        foreach (var overlay in (JArray)row["overlays"])
                            report.staticLocaleBindings &= layout.Get<GameObject>(long.Parse((string)overlay)).activeSelf;
                        report.staticBindings++;
                    }
                }
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); UnityEngine.Object.DestroyImmediate(rendererOwner); EditorSceneManager.ClosePreviewScene(previewScene); }
        if (pairs.Any(pair => (string)pair["source"] == "Assets/Resources/UI/PopupStore/Account/PopupStoreTutorialGameplayV4.png"))
        {
            report.tutorialScreenshot = (JObject)EN02Json.Token(EN02DialogueChecks.CheckTutorialScreenshotLocalization(outputDirectory));
            if ((bool?)report.tutorialScreenshot["success"] != true) report.problems.Add("Actual tutorial RawImage crop/locale/reentry regression failed.");
        }
        File.WriteAllText(Path.Combine(outputDirectory, "image-checks.json"), EN02Json.Token(report).ToString());
        if (!report.openLocaleChange || !report.inactiveRefresh || !report.reuse || !report.koreanRestore || !report.missingForeignReturnsSource || !report.availableForeignVariantSelected || !report.originalSpriteReferencesPreserved || !report.staticLocaleBindings || !report.japaneseCatalogPreserved || !report.chineseCatalogPreserved || report.tutorialScreenshot != null && (bool?)report.tutorialScreenshot["success"] != true)
            throw new InvalidOperationException("Localized sprite identity regression; inspect image-checks.json.");
        return report;
    }
}
#endif
