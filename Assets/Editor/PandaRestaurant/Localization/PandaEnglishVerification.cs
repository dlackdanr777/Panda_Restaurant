#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicit, bounded EN-02 authoring checks. No normal Scene load, Play, global save or game action.
[InitializeOnLoad]
public static class PandaEnglishVerification
{
    const string RequestPath = "Temp/L10NEN02/request.txt";
    const string OutputPath = "Logs/Localization/L10N_EN_02";
    static double nextPoll;
    static PandaEnglishVerification() { EditorApplication.update += Poll; }
    static void Poll()
    {
        if (EditorApplication.timeSinceStartup < nextPoll) return;
        nextPoll = EditorApplication.timeSinceStartup + .5;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || !File.Exists(RequestPath)) return;
        var command = File.ReadAllText(RequestPath).Trim();
        File.Delete(RequestPath);
        Run(command);
    }
    [MenuItem("Tools/Panda Restaurant/Localization/EN-02 Verify")]
    public static void Verify() { Run("all"); }
    public static void BatchShop() { Run("shop"); }
    public static void BatchStaff() { Run("staff"); }
    public static void BatchDialogue() { Run("dialogue"); }
    public static void BatchCommon() { Run("common"); }
    public static void BatchBaseline() { Run("baseline"); }
    public static void BatchImages() { Run("images"); }
    public static void BatchScreenshot() { Run("screenshot"); }
    public static void BatchAttributeImport() { Run("attr01-import"); }
    public static void BatchAttributeChecks() { Run("attr01-check"); }
    public static void BatchAttributeResizeBefore() { Run("attr02-before"); }
    public static void BatchAttributeResizeAfter() { Run("attr02-after"); }
    public static void BatchAttributeRefineAfter() { Run("attr02-refine"); }
    public static void BatchBrandFonts(){RunInOutput("brand-fonts","Logs/Localization/L10N_FINAL_01/Fonts");}
    public static void BatchBrandLogos(){RunInOutput("brand-logos","Logs/Localization/L10N_FINAL_01/Logos");}
    public static void BatchBrandFactoryChecks(){foreach(string code in new[]{"ja","zh-Hans","zh-Hant"})RunInOutput("brand-factory-"+code,"Logs/Localization/L10N_FINAL_01/Factory/"+code);}
    public static void BatchBrandBefore()
    {
        foreach(string code in new[]{"ja","zh-Hans","zh-Hant"})
        {
            RunInOutput("brand-"+code,"Logs/Localization/L10N_FINAL_01/Before/"+code);
            RunInOutput("brand-spacing-"+code,"Logs/Localization/L10N_FINAL_01/Before/"+code+"/StaffSpacing");
        }
    }
    public static void BatchBrandCandidateComparisons()
    {
        var jobs=(JArray)JObject.Parse(File.ReadAllText("Logs/Localization/L10N_FINAL_01/font-comparison-request.json"))["targets"];
        foreach(JObject job in jobs)
            RunInOutput("brand-candidate-"+(string)job["language"],"Logs/Localization/L10N_FINAL_01/Candidates/"+(string)job["stem"]);
    }
    public static void BatchBrandGameplays(){foreach(string code in new[]{"ja","zh-Hans","zh-Hant"})RunInOutput("brand-gameplay-"+code,"Logs/Localization/L10N_FINAL_01/After/"+code+"/Gameplay");}
    public static void BatchBrandAfter()
    {
        foreach(string code in new[]{"ja","zh-Hans","zh-Hant"})
        {
            RunInOutput("brand-full-"+code,"Logs/Localization/L10N_FINAL_01/After/"+code);
            RunInOutput("brand-spacing-"+code,"Logs/Localization/L10N_FINAL_01/After/"+code+"/StaffSpacing");
        }
    }
    public static void BatchJapaneseAuthoring()
    {
        BatchJapanesePrepare();
        if ((bool?)JObject.Parse(File.ReadAllText("Logs/Localization/L10N_JA_01/ja-prepare-result.json"))["commandSucceeded"] == true) BatchJapaneseGameplay();
    }
    public static void BatchJapaneseValidation()
    {
        const string output = "Logs/Localization/L10N_JA_01";
        foreach (string command in new[] { "ja-prepare", "ja-images", "ja" })
        {
            RunInOutput(command, output);
            if ((bool?)JObject.Parse(File.ReadAllText(Path.Combine(output, command + "-result.json")))["commandSucceeded"] != true) return;
        }
    }
    public static void BatchJapanesePrepare() { RunInOutput("ja-prepare", "Logs/Localization/L10N_JA_01"); }
    public static void BatchJapaneseDisplayPrepare() { RunInOutput("ja-display-prepare", "Logs/Localization/L10N_JA_01/FontWeight"); }
    public static void BatchJapaneseDisplayChecks() { RunInOutput("ja", "Logs/Localization/L10N_JA_01/FontWeight"); }
    public static void BatchJapaneseDisplayClones() { RunInOutput("ja-display-clones", "Logs/Localization/L10N_JA_01/FontWeight/Clones"); }
    public static void BatchJapaneseDisplayGameplay() { RunInOutput("ja-gameplay", "Logs/Localization/L10N_JA_01/FontWeight/Gameplay"); }
    public static void BatchStaffListSpacing() { RunInOutput("staff-list-spacing", "Logs/Localization/L10N_JA_01/StaffListSpacing"); }
    public static void BatchChinesePrepare() { RunInOutput("zh-prepare", "Logs/Localization/L10N_ZH_01/Prepare"); }
    public static void BatchChineseImages() { RunInOutput("zh-images", "Logs/Localization/L10N_ZH_01/Images"); }
    public static void BatchChineseHansChecks() { RunInOutput("zh-hans", "Logs/Localization/L10N_ZH_01/Hans"); }
    public static void BatchChineseHantChecks() { RunInOutput("zh-hant", "Logs/Localization/L10N_ZH_01/Hant"); }
    public static void BatchChineseHansFocused() { RunInOutput("zh-hans-focused", "Logs/Localization/L10N_ZH_01/Hans/Focused"); }
    public static void BatchChineseHantFocused() { RunInOutput("zh-hant-focused", "Logs/Localization/L10N_ZH_01/Hant/Focused"); }
    public static void BatchChineseHansClones() { RunInOutput("zh-hans-clones", "Logs/Localization/L10N_ZH_01/Hans/Clones"); }
    public static void BatchChineseHantClones() { RunInOutput("zh-hant-clones", "Logs/Localization/L10N_ZH_01/Hant/Clones"); }
    public static void BatchChineseHansStaffSpacing() { RunInOutput("zh-hans-spacing", "Logs/Localization/L10N_ZH_01/Hans/StaffSpacing"); }
    public static void BatchChineseHantStaffSpacing() { RunInOutput("zh-hant-spacing", "Logs/Localization/L10N_ZH_01/Hant/StaffSpacing"); }
    public static void BatchChineseHansGachaLayouts() { RunInOutput("zh-hans-gacha-layout", "Logs/Localization/L10N_ZH_01/Hans/GachaLayout"); }
    public static void BatchChineseHantGachaLayouts() { RunInOutput("zh-hant-gacha-layout", "Logs/Localization/L10N_ZH_01/Hant/GachaLayout"); }
    public static void BatchChineseHansGameplay() { RunInOutput("zh-hans-gameplay", "Logs/Localization/L10N_ZH_01/Hans/Gameplay"); }
    public static void BatchChineseHantGameplay() { RunInOutput("zh-hant-gameplay", "Logs/Localization/L10N_ZH_01/Hant/Gameplay"); }
    public static void BatchChineseGameplays() { BatchChineseHansGameplay(); BatchChineseHantGameplay(); }
    public static void BatchChineseChecks() { BatchChineseHansChecks(); BatchChineseHantChecks(); }
    public static void BatchChineseTutorialViewportBaseline() { RunInOutput("zh-tutorial-viewport", "Logs/Localization/L10N_ZH_01/ViewportBaseline"); }
    public static void BatchChineseFinishingChecks()
    {
        bool Passed(string folder,string command,string finding)
        {
            var record=JObject.Parse(File.ReadAllText(Path.Combine(folder,command+"-result.json")));
            return (bool?)record["executionCompletedWithOnlyExpectedSafetyLogs"]==true
                &&(finding==null||(bool?)record[command]?[finding]==true)
                &&(!command.EndsWith("-gacha-layout",StringComparison.Ordinal)||(int?)record[command]?["punctuationDiagnosticObservations"]==0);
        }
        BatchChineseImages();if(!Passed("Logs/Localization/L10N_ZH_01/Images","zh-images","passed"))return;
        BatchChineseHansGachaLayouts();if(!Passed("Logs/Localization/L10N_ZH_01/Hans/GachaLayout","zh-hans-gacha-layout","allPassed"))return;
        BatchChineseHantGachaLayouts();if(!Passed("Logs/Localization/L10N_ZH_01/Hant/GachaLayout","zh-hant-gacha-layout","allPassed"))return;
        BatchChineseHansStaffSpacing();if(!Passed("Logs/Localization/L10N_ZH_01/Hans/StaffSpacing","zh-hans-spacing","staffSpacingPassed"))return;
        BatchChineseHantStaffSpacing();if(!Passed("Logs/Localization/L10N_ZH_01/Hant/StaffSpacing","zh-hant-spacing","staffSpacingPassed"))return;
        BatchChineseTutorialViewportBaseline();if(!Passed("Logs/Localization/L10N_ZH_01/ViewportBaseline","zh-tutorial-viewport","languageGeometryPreserved"))return;
        BatchChinesePrepare();
    }
    [MenuItem("Tools/Panda Restaurant/Localization/JA-01 Verify Independent UI")]
    public static void BatchJapaneseChecks() { RunInOutput("ja", "Logs/Localization/L10N_JA_01"); }
    public static void BatchJapaneseChangedPresentations() { RunInOutput("ja-changed", "Logs/Localization/L10N_JA_01/Focused"); }
    public static void BatchJapaneseImages() { RunInOutput("ja-images", "Logs/Localization/L10N_JA_01"); }
    public static void BatchJapaneseRegression()
    {
        const string output = "Logs/Localization/L10N_JA_01/Regression";
        foreach (string command in new[] { "shop", "staff", "dialogue", "common", "images", "baseline" })
        {
            RunInOutput(command, output);
            if ((bool?)JObject.Parse(File.ReadAllText(Path.Combine(output, command + "-result.json")))["commandSucceeded"] != true) return;
        }
    }
    public static void BatchJapaneseGameplay() { RunInOutput("ja-gameplay", "Logs/Localization/L10N_JA_01"); }
    public static void BatchFinish()
    {
        Run("all");
        if (!LastCommandSucceeded("all")) return;
        Run("images");
        if (!LastCommandSucceeded("images")) return;
        Run("screenshot");
        if (!LastCommandSucceeded("screenshot")) return;
        Run("baseline");
    }

    public static void BatchClosure()
    {
        foreach (string command in new[] { "shop", "dialogue", "common", "screenshot", "baseline" })
        {
            Run(command);
            if (!LastCommandSucceeded(command)) return;
        }
    }

    public static void BatchFinalFormats()
    {
        foreach (string command in new[] { "staff", "dialogue", "common", "images", "baseline" })
        {
            Run(command);
            if (!LastCommandSucceeded(command)) return;
        }
    }

    [MenuItem("Tools/Panda Restaurant/Localization/EN-02A Role Closure")]
    public static void BatchRoleClosure()
    {
        const string closureOutput = "Logs/Localization/L10N_EN_02A";
        foreach (string command in new[] { "roles", "baseline", "image-residuals" })
        {
            RunInOutput(command, closureOutput);
            if ((bool?)JObject.Parse(File.ReadAllText(Path.Combine(closureOutput, command + "-result.json")))["commandSucceeded"] != true) return;
        }
    }

    static bool LastCommandSucceeded(string command)
        => (bool?)JObject.Parse(File.ReadAllText(Path.Combine(OutputPath, command + "-result.json")))["commandSucceeded"] == true;

    public static void Run(string command)
    {
        if (command == "attr02-refine")
            RunInOutput("attribute-check", "Logs/UIAttributes/UI_ATTR_02/border-match/after");
        else if (command == "attr02-before" || command == "attr02-after")
            RunInOutput("attribute-check", "Logs/UIAttributes/UI_ATTR_02/" + command.Substring(7));
        else if (command.StartsWith("attr01-", StringComparison.Ordinal))
            RunInOutput("attribute-" + command.Substring(7), "Logs/UIAttributes/UI_ATTR_01");
        else if (command.StartsWith("en03-", StringComparison.Ordinal))
            RunInOutput(command.Substring(5), "Logs/Localization/L10N_EN_03");
        else RunInOutput(command, OutputPath);
    }

    static void RunInOutput(string command, string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        string authorizedFontAuthoring=command=="brand-fonts"?"brand":command=="zh-prepare"?"zh":command=="ja-prepare"?"ja":command=="ja-display-prepare"?"ja-display":null;
        var before = Snapshot(authorizedFontAuthoring);
        var result = new JObject { ["command"] = command, ["runnerVersion"] = outputDirectory.Contains("L10N_ZH_01") ? "L10N-ZH-01" : outputDirectory.Contains("L10N_JA_01") ? "L10N-JA-01" : outputDirectory.Contains("UI_ATTR_02") ? "UI-ATTR-02" : command.StartsWith("attribute-", StringComparison.Ordinal) ? "UI-ATTR-01" : "EN03", ["utc"] = DateTime.UtcNow.ToString("O"), ["before"] = before };
        var errors = new List<string>();
        Application.LogCallback capture = (message, stack, type) => {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                errors.Add(type + ": " + message + "\n" + stack);
        };
        Application.logMessageReceived += capture;
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Use Edit Mode outside Prefab Mode. No scene was changed.");
            string[] domains = command == "all" ? new[] { "shop", "staff", "dialogue", "common" } : new[] { command };
            foreach (string domain in domains)
            {
                if(domain=="brand-logos")
                {result[domain]=JA01Checks.RunBrandLogos(Path.GetFullPath(outputDirectory));continue;}
                if(domain=="brand-fonts")
                {result[domain]=JToken.FromObject(PandaLocalizationFontBuilder.BuildBrandFonts());continue;}
                if(domain.StartsWith("brand-",StringComparison.Ordinal))
                {
                    string language=domain.Substring(domain.LastIndexOf("zh-",StringComparison.Ordinal)>=0?domain.LastIndexOf("zh-",StringComparison.Ordinal):domain.LastIndexOf('-')+1);
                    if(domain.StartsWith("brand-gameplay-",StringComparison.Ordinal)){result[domain]=EN02DialogueChecks.CaptureLocalizedPopupStoreGameplay(Path.GetFullPath(outputDirectory),language);continue;}
                    string candidate=null;
                    if(domain.StartsWith("brand-candidate-",StringComparison.Ordinal))
                    {
                        var requests=(JArray)JObject.Parse(File.ReadAllText("Logs/Localization/L10N_FINAL_01/font-comparison-request.json"))["targets"];
                        string stem=Path.GetFileName(outputDirectory);
                        candidate=(string)requests.OfType<JObject>().Single(job=>(string)job["stem"]==stem&&(string)job["language"]==language)["generatedAssetPath"];
                    }
                    var brandReport=domain.StartsWith("brand-factory-",StringComparison.Ordinal)?JA01Checks.RunGachaLayoutChecks(Path.GetFullPath(outputDirectory),language)
                        :domain.StartsWith("brand-full-",StringComparison.Ordinal)?JA01Checks.Run(Path.GetFullPath(outputDirectory),language)
                        :domain.StartsWith("brand-spacing-",StringComparison.Ordinal)?JA01Checks.RunStaffListSpacing(Path.GetFullPath(outputDirectory),language)
                        :JA01Checks.RunBrandTypography(Path.GetFullPath(outputDirectory),language,candidate);
                    var observations=brandReport.observations;var catalog=brandReport.catalog;
                    try{brandReport.observations=null;brandReport.catalog=null;result[domain]=JObject.Parse(JsonUtility.ToJson(brandReport));}
                    finally{brandReport.observations=observations;brandReport.catalog=catalog;}
                    continue;
                }
                if(domain=="zh-images")
                {result[domain]=EN02ImageChecks.RunChinese(Path.GetFullPath(outputDirectory));continue;}
                if(domain=="zh-tutorial-viewport")
                {result[domain]=JObject.Parse(JsonUtility.ToJson(JA01Checks.ComparePopupTutorialViewport(Path.GetFullPath(outputDirectory))));continue;}
                if (domain=="zh-prepare")
                {
                    result[domain]=JToken.FromObject(PandaLocalizationFontBuilder.BuildChinese());
                    result["authorizedFontScope"]="Only SC/TC body and display SDF assets. Existing JP/KO/EN fonts and user Scene state are protected.";
                    continue;
                }
                if(domain.StartsWith("zh-hans",StringComparison.Ordinal)||domain.StartsWith("zh-hant",StringComparison.Ordinal))
                {
                    string language=domain.StartsWith("zh-hans",StringComparison.Ordinal)?"zh-Hans":"zh-Hant";
                    if(domain.EndsWith("-gameplay",StringComparison.Ordinal))
                    {
                        result[domain]=EN02DialogueChecks.CaptureLocalizedPopupStoreGameplay(Path.GetFullPath(outputDirectory),language);
                        continue;
                    }
                    var chineseReport=domain.EndsWith("-focused",StringComparison.Ordinal)?JA01Checks.RunChangedPresentations(Path.GetFullPath(outputDirectory),language)
                        :domain.EndsWith("-gacha-layout",StringComparison.Ordinal)?JA01Checks.RunGachaLayoutChecks(Path.GetFullPath(outputDirectory),language)
                        :domain.EndsWith("-clones",StringComparison.Ordinal)?JA01Checks.RunDisplayFontConsumers(Path.GetFullPath(outputDirectory),language)
                        :domain.EndsWith("-spacing",StringComparison.Ordinal)?JA01Checks.RunStaffListSpacing(Path.GetFullPath(outputDirectory),language)
                        :JA01Checks.Run(Path.GetFullPath(outputDirectory),language);
                    var observations=chineseReport.observations;var catalog=chineseReport.catalog;
                    try{chineseReport.observations=null;chineseReport.catalog=null;var summary=JObject.Parse(JsonUtility.ToJson(chineseReport));summary["detailedReport"]=Path.GetFullPath(Path.Combine(outputDirectory,"zh01-checks.json"));result[domain]=summary;}
                    finally{chineseReport.observations=observations;chineseReport.catalog=catalog;}
                    continue;
                }
                if (domain == "staff-list-spacing")
                {
                    result[domain] = JObject.Parse(JsonUtility.ToJson(JA01Checks.RunStaffListSpacing(Path.GetFullPath(outputDirectory))));
                    continue;
                }
                if (domain == "ja-display-prepare")
                {
                    result[domain] = JToken.FromObject(PandaLocalizationFontBuilder.BuildJapaneseDisplay());
                    continue;
                }
                if (domain == "ja-display-clones")
                {
                    result[domain] = JObject.Parse(JsonUtility.ToJson(JA01Checks.RunDisplayFontConsumers(Path.GetFullPath(outputDirectory))));
                    continue;
                }
                if (domain == "ja-prepare")
                {
                    result[domain] = EN02ImageChecks.PrepareJapaneseImages(outputDirectory);
                    result["japaneseFont"] = JToken.FromObject(PandaLocalizationFontBuilder.ExtendJapanese("0123456789+-×%/.,:()[]{}!?…—・\u00a0"));
                    continue;
                }
                if (domain == "ja" || domain == "ja-changed")
                {
                    var japaneseReport = domain == "ja" ? JA01Checks.Run(Path.GetFullPath(outputDirectory)) : JA01Checks.RunChangedPresentations(Path.GetFullPath(outputDirectory));
                    // Full observations are already saved by Run. Keep this command result compact.
                    var observations = japaneseReport.observations;
                    var catalog = japaneseReport.catalog;
                    try
                    {
                        japaneseReport.observations = null; japaneseReport.catalog = null;
                        var summary = JObject.Parse(JsonUtility.ToJson(japaneseReport));
                        summary["detailedReport"] = Path.GetFullPath(Path.Combine(outputDirectory, "ja01-checks.json"));
                        result[domain] = summary;
                    }
                    finally { japaneseReport.observations = observations; japaneseReport.catalog = catalog; }
                    continue;
                }
                if (domain == "ja-images")
                {
                    result[domain] = EN02ImageChecks.RunJapanese(outputDirectory);
                    continue;
                }
                if (domain == "ja-gameplay")
                {
                    result[domain] = EN02DialogueChecks.CaptureLocalizedPopupStoreGameplay(Path.GetFullPath(outputDirectory), "ja");
                    continue;
                }
                if (domain == "status") continue;
                if (domain == "attribute-import")
                {
                    result[domain] = ImportApprovedAttributeIcons();
                    continue;
                }
                if (domain == "baseline")
                {
                    result[domain] = JToken.FromObject(PandaLocalizationPreviewWindow.RunCoreChecks());
                    result["fiveLanguageUi"] = EN02Json.Token(PandaLocalizationPreviewWindow.RunVerification(Path.Combine(outputDirectory, "FiveLanguageRegression")));
                    continue;
                }
                if (domain == "screenshot")
                {
                    result[domain] = EN02DialogueChecks.CaptureEnglishPopupStoreGameplay(Path.GetFullPath(outputDirectory));
                    continue;
                }
                if (domain == "image-residuals")
                {
                    result[domain] = ReadResidualImageDependencies();
                    continue;
                }
                string className = domain == "attribute-check" ? "EN02ShopChecks" : domain == "popup" ? "StaffGachaOfflineSessionTests"
                    : domain == "concise-shop" ? "EN02ShopChecks" : domain == "concise-common" ? "EN02DialogueChecks"
                    : domain == "roles" ? "EN02StaffChecks" : domain == "shop" ? "EN02ShopChecks" : domain == "staff" ? "EN02StaffChecks"
                    : domain == "dialogue" ? "EN02DialogueChecks" : domain == "common" ? "EN02CommonChecks"
                    : domain == "images" ? "EN02ImageChecks" : null;
                if (className == null) throw new ArgumentException("Unknown EN-02 domain.");
                var type = typeof(PandaEnglishVerification).Assembly.GetType(className, true);
                string methodName = domain == "attribute-check" ? "RunAttributeChecks" : domain == "popup" ? "RunEnglishChecks"
                    : domain == "concise-shop" || domain == "concise-common" ? "RunConciseChecks"
                    : domain == "roles" ? "RunRoleClosure" : "Run";
                var method = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
                if (method == null) throw new MissingMethodException(className, "Run(string)");
                var report = method.Invoke(null, new object[] { Path.GetFullPath(outputDirectory) });
                result[domain] = report == null ? JValue.CreateNull() : EN02Json.Token(report);
                var domainFonts = Snapshot()["protectedFontMemory"];
                result["protectedFontMemoryAfter_" + domain] = domainFonts;
                if (!JToken.DeepEquals(before["protectedFontMemory"], domainFonts))
                    throw new InvalidOperationException("Authored protected font memory changed in " + domain + "; inspect per-domain snapshots before further verification.");
                File.WriteAllText(Path.Combine(outputDirectory, command + "-result.json"), result.ToString());
            }
            result["completed"] = true;
        }
        catch (Exception exception)
        {
            if (exception is TargetInvocationException && exception.InnerException != null) exception = exception.InnerException;
            result["error"] = exception.ToString();
            Debug.LogException(exception);
        }
        finally
        {
            Application.logMessageReceived -= capture;
            result["errorLogs"] = new JArray(errors);
            var after = Snapshot(authorizedFontAuthoring); result["after"] = after;
            result["protectedFontsPreserved"] = JToken.DeepEquals(before["protectedFonts"], after["protectedFonts"]);
            result["protectedFontMemoryPreserved"] = JToken.DeepEquals(before["protectedFontMemory"], after["protectedFontMemory"]);
            result["userScenePreserved"] = JToken.DeepEquals(before, after);
            // Keep every raw error and the original command-success decision.
            // Only the exact, actually verified disposable guard exercise may
            // additionally be classified as an expected safety log.
            var expectedSafety=new JArray();var unexpectedErrors=new JArray();var allowances=new Dictionary<string,int>(StringComparer.Ordinal);bool expectationsValid=true;
            foreach(var domain in result.Properties().ToArray())
            {
                if(!(domain.Value is JObject details)||!(details["expectedSafetyLogChecks"] is JArray markers))continue;
                foreach(var marker in markers.OfType<JObject>())
                {
                    string message=(string)marker["message"];
                    bool verified=(string)marker["marker"]=="JA01.CheckStatePopupStore.FailClosed"
                        &&message=="POPUP_STORE_PHASE_PREVIEW_BLOCKED JA01 disposable presentation safety check"
                        &&(string)marker["reason"]=="JA01 disposable presentation safety check"
                        &&(int?)marker["expectedCount"]==1&&(int?)marker["observedCount"]==1
                        &&(bool?)marker["playableBefore"]==true&&(bool?)marker["blockedAfter"]==true
                        &&(bool?)marker["unpaidVerified"]==true&&(string)marker["sessionState"]=="Faulted"&&(bool?)marker["verified"]==true;
                    if(!verified){expectationsValid=false;continue;}
                    allowances[message]=allowances.TryGetValue(message,out int count)?count+1:1;
                }
            }
            int expectedSafetyCount=allowances.Values.Sum();
            foreach(string raw in errors)
            {
                string matched=allowances.Keys.FirstOrDefault(message=>allowances[message]>0
                    &&raw.StartsWith("Error: "+message+"\n",StringComparison.Ordinal)
                    &&raw.Contains("PopupStorePhasePreview")&&raw.Contains("FailClosed")&&raw.Contains("JA01Checks")&&raw.Contains("CheckStatePopupStore"));
                if(matched==null)unexpectedErrors.Add(raw);else{expectedSafety.Add(raw);allowances[matched]--;}
            }
            bool exactSafetyMatch=expectationsValid&&allowances.Values.All(count=>count==0)&&expectedSafety.Count==expectedSafetyCount;
            result["expectedSafetyLogs"]=expectedSafety;result["unexpectedErrorLogs"]=unexpectedErrors;
            result["expectedSafetyLogClassificationPassed"]=exactSafetyMatch;
            result["executionCompletedWithOnlyExpectedSafetyLogs"]=(bool?)result["completed"]==true&&unexpectedErrors.Count==0&&exactSafetyMatch&&JToken.DeepEquals(before,after);
            result["commandSucceeded"] = (bool?)result["completed"] == true && errors.Count == 0 && JToken.DeepEquals(before, after);
            File.WriteAllText(Path.Combine(outputDirectory, command + "-result.json"), result.ToString());
            Debug.Log("L10N EN-02 " + command + ": " + ((bool)result["commandSucceeded"] ? "completed; inspect domain findings" : "REVIEW"));
        }
    }
    static JObject ImportApprovedAttributeIcons()
    {
        const string fileName = "Panda_AttributeIcons_Approved_20261230.png";
        const string expectedHash = "2a865d81f69f935ea44606545dee3a31f755cd1f2332a5bd03d432807cee9b1e";
        const string assetPath = "Assets/Sprites/UI/FoodType/Icons/" + fileName;
        string source = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), fileName);
        if (!File.Exists(source)) throw new FileNotFoundException("Approved attribute source PNG is missing.", source);
        byte[] bytes = File.ReadAllBytes(source);
        string sourceHash = Sha256(bytes);
        if (sourceHash != expectedHash) throw new InvalidOperationException("Approved attribute PNG hash mismatch: " + sourceHash);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        texture.hideFlags = HideFlags.HideAndDontSave;
        var names = new[] { "Attribute_Cozy", "Attribute_Vintage", "Attribute_Natural", "Attribute_Tropical", "Attribute_Modern", "Attribute_Luxury", "Attribute_Traditional" };
        var origins = new[] { new Vector2Int(26, 445), new Vector2Int(461, 445), new Vector2Int(894, 445), new Vector2Int(1333, 445),
            new Vector2Int(26, 19), new Vector2Int(458, 19), new Vector2Int(893, 19) };
        var borders = new JArray();
        try
        {
            if (!ImageConversion.LoadImage(texture, bytes, false) || texture.width != 1774 || texture.height != 887 || bytes.Length < 26 || bytes[25] != 6)
                throw new InvalidOperationException("Approved attribute source must be the exact 1774 x 887 RGBA PNG.");
            Color32[] pixels = texture.GetPixels32();
            for (int index = 0; index < names.Length; index++)
            {
                int x = origins[index].x, y = origins[index].y, maximumAlpha = 0, sampled = 0;
                for (int offset = 0; offset < 416; offset++)
                {
                    maximumAlpha = Math.Max(maximumAlpha, pixels[y * texture.width + x + offset].a);
                    maximumAlpha = Math.Max(maximumAlpha, pixels[(y + 415) * texture.width + x + offset].a);
                    sampled += 2;
                    if (offset == 0 || offset == 415) continue;
                    maximumAlpha = Math.Max(maximumAlpha, pixels[(y + offset) * texture.width + x].a);
                    maximumAlpha = Math.Max(maximumAlpha, pixels[(y + offset) * texture.width + x + 415].a);
                    sampled += 2;
                }
                borders.Add(new JObject { ["name"] = names[index], ["pixels"] = sampled, ["maximumAlpha"] = maximumAlpha });
                if (maximumAlpha != 0) throw new InvalidOperationException("Approved slice has a nontransparent outer border: " + names[index]);
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(texture); }

        string folder = "Assets";
        foreach (string segment in new[] { "Sprites", "UI", "FoodType", "Icons" })
        {
            string child = folder + "/" + segment;
            if (!AssetDatabase.IsValidFolder(child))
            {
                if (Directory.Exists(child)) AssetDatabase.ImportAsset(child, ImportAssetOptions.ForceSynchronousImport);
                else AssetDatabase.CreateFolder(folder, segment);
                if (!AssetDatabase.IsValidFolder(child)) throw new InvalidOperationException("Unity asset folder unavailable: " + child);
            }
            folder = child;
        }
        bool existed = File.Exists(assetPath);
        if (existed && Sha256(File.ReadAllBytes(assetPath)) != expectedHash)
            throw new InvalidOperationException("A different destination asset exists; its bytes were preserved: " + assetPath);
        if (!existed) File.WriteAllBytes(assetPath, bytes);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
        var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (!importer) throw new InvalidOperationException("Unity TextureImporter unavailable for approved PNG.");
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = false;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.maxTextureSize = 2048;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.filterMode = FilterMode.Bilinear;
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        importer.SetTextureSettings(settings);
        var platform = importer.GetDefaultPlatformTextureSettings();
        platform.maxTextureSize = 2048;
        platform.textureCompression = TextureImporterCompression.Uncompressed;
        platform.format = TextureImporterFormat.RGBA32;
        importer.SetPlatformTextureSettings(platform);
        importer.SaveAndReimport();

        var factories = new SpriteDataProviderFactories();
        factories.Init();
        var provider = factories.GetSpriteEditorDataProviderFromObject(importer);
        if (provider == null) throw new InvalidOperationException("Unity Sprite Editor data provider unavailable.");
        provider.InitSpriteEditorDataProvider();
        var existing = provider.GetSpriteRects().ToDictionary(rect => rect.name, rect => rect.spriteID, StringComparer.Ordinal);
        var slices = new SpriteRect[names.Length];
        var pairs = new List<SpriteNameFileIdPair>();
        for (int index = 0; index < names.Length; index++)
        {
            GUID id;
            if (!existing.TryGetValue(names[index], out id) || id.Empty()) id = GUID.Generate();
            slices[index] = new SpriteRect { name = names[index], rect = new Rect(origins[index].x, origins[index].y, 416, 416),
                alignment = SpriteAlignment.Center, pivot = new Vector2(.5f, .5f), border = Vector4.zero, spriteID = id };
            pairs.Add(new SpriteNameFileIdPair(names[index], id));
        }
        provider.SetSpriteRects(slices);
        var nameProvider = provider.GetDataProvider<ISpriteNameFileIdDataProvider>();
        if (nameProvider == null) throw new InvalidOperationException("Unity stable sprite name/file-ID provider unavailable.");
        nameProvider.SetNameFileIdPairs(pairs);
        provider.Apply();
        importer.SaveAndReimport();
        var sprites = AssetDatabase.LoadAllAssetsAtPath(assetPath).OfType<Sprite>().ToDictionary(sprite => sprite.name, StringComparer.Ordinal);
        if (sprites.Count != 7) throw new InvalidOperationException("Approved PNG must contain exactly seven imported Sprites.");
        var rows = new JArray();
        for (int index = 0; index < names.Length; index++)
        {
            Sprite sprite;
            if (!sprites.TryGetValue(names[index], out sprite) || sprite.rect != slices[index].rect || sprite.pivot != new Vector2(208, 208))
                throw new InvalidOperationException("Imported approved Sprite rect/pivot mismatch: " + names[index]);
            string guid;
            long localId;
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out guid, out localId))
                throw new InvalidOperationException("Missing Unity-generated Sprite identifier: " + names[index]);
            rows.Add(new JObject { ["foodType"] = names[index].Substring("Attribute_".Length), ["name"] = names[index],
                ["guid"] = guid, ["localId"] = localId, ["spriteId"] = slices[index].spriteID.ToString(),
                ["rect"] = new JArray(sprite.rect.x, sprite.rect.y, sprite.rect.width, sprite.rect.height), ["pivot"] = new JArray(.5f, .5f) });
        }
        var importedTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        if (!importedTexture || importedTexture.width != 1774 || importedTexture.height != 887 || Sha256(File.ReadAllBytes(assetPath)) != expectedHash)
            throw new InvalidOperationException("Imported PNG was resized or source bytes changed.");
        return new JObject { ["allPassed"] = true, ["source"] = source, ["asset"] = assetPath, ["sourceSha256"] = sourceHash,
            ["assetSha256"] = Sha256(File.ReadAllBytes(assetPath)), ["rawBytes"] = bytes.Length, ["width"] = 1774, ["height"] = 887,
            ["channels"] = "RGBA", ["sourceBytesPreserved"] = true, ["alreadyPresent"] = existed, ["alphaOuterBorders"] = borders,
            ["textureType"] = importer.textureType.ToString(), ["spriteMode"] = importer.spriteImportMode.ToString(),
            ["alphaIsTransparency"] = importer.alphaIsTransparency, ["wrap"] = importer.wrapMode.ToString(), ["mipMaps"] = importer.mipmapEnabled,
            ["npot"] = importer.npotScale.ToString(), ["maxSize"] = importer.maxTextureSize, ["compression"] = importer.textureCompression.ToString(),
            ["filter"] = importer.filterMode.ToString(), ["mesh"] = settings.spriteMeshType.ToString(), ["sprites"] = rows };
    }

    static string Sha256(byte[] bytes)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    static JObject ReadResidualImageDependencies()
    {
        string[] targets = { "Assets/Sprites/배경/입간판.png", "Assets/Sprites/Intro/UI_인트로_3번씬_팝업.png", "Assets/Sprites/UI/UIAttendance/출석부_상위 타이틀.png" };
        var paths = AssetDatabase.GetAllAssetPaths().Where(path => path.StartsWith("Assets/", StringComparison.Ordinal) &&
            new[] { ".unity", ".prefab", ".asset", ".mat", ".spriteatlas", ".spriteatlasv2", ".controller", ".overrideController", ".playable", ".fbx" }.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))).ToArray();
        var rows = new JArray();
        foreach (string target in targets)
        {
            var direct = paths.Where(path => AssetDatabase.GetDependencies(path, false).Contains(target)).ToArray();
            rows.Add(new JObject { ["source"] = target, ["guid"] = AssetDatabase.AssetPathToGUID(target), ["directReferrers"] = new JArray(direct) });
        }
        return new JObject { ["scope"] = "Read-only AssetDatabase reverse dependencies for three residual images; atlas membership is not proof of a displayed consumer.", ["queriedSerializedAssets"] = paths.Length, ["images"] = rows };
    }

    static JObject Snapshot(string authorizedFontAuthoring=null)
    {
        var scenes = new JArray();
        for (int index = 0; index < SceneManager.sceneCount; index++)
        {
            var scene = SceneManager.GetSceneAt(index);
            scenes.Add(new JObject { ["handle"] = scene.handle, ["path"] = scene.path, ["dirty"] = scene.isDirty,
                ["roots"] = new JArray(scene.GetRootGameObjects().Select(root => root.GetInstanceID())) });
        }
        var protectedFonts = new JObject();
        var protectedFontMemory = new JObject();
        var protectedPaths=new List<string> { "Assets/TextMesh Pro/Fonts/Dovemayo_gothic SDF.asset", "Assets/TextMesh Pro/Fonts/영덕대게체(상점 타이틀).asset",
            "Assets/TextMesh Pro/Fonts/영덕대게체.asset", "Assets/TextMesh Pro/Fonts/영덕대게체(손님 소개).asset",
            "Assets/TextMesh Pro/Examples & Extras/Resources/Fonts & Materials/Oswald Bold SDF.asset" };
        foreach(string path in Directory.GetFiles("Assets/Resources/Localization/Fonts","*.asset").Select(path=>path.Replace('\\','/')))
        {
            string name=Path.GetFileName(path);
            bool allowed=authorizedFontAuthoring=="brand"&&File.Exists("Logs/Localization/L10N_FINAL_01/font-build-request.json")
                    &&((JArray)JObject.Parse(File.ReadAllText("Logs/Localization/L10N_FINAL_01/font-build-request.json"))["targets"]).OfType<JObject>().Any(job=>(string)job["generatedAssetPath"]==path)
                ||authorizedFontAuthoring=="zh"&&(name.StartsWith("NotoSansSC-",StringComparison.Ordinal)||name.StartsWith("NotoSansTC-",StringComparison.Ordinal))
                ||authorizedFontAuthoring=="ja"&&name.StartsWith("NotoSansJP-",StringComparison.Ordinal)
                ||authorizedFontAuthoring=="ja-display"&&name.StartsWith("MPLUSRounded1c-",StringComparison.Ordinal);
            if(!allowed)protectedPaths.Add(path);
        }
        foreach (string path in protectedPaths.Distinct(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(path);
            using (var sha = SHA256.Create())
                protectedFonts[name] = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
            var font = UnityEditor.AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(path);
            if (!font) throw new InvalidOperationException("Missing protected authored font: " + name);
            string characters = string.Join(",", font.characterTable.Select(character => character.unicode));
            using (var sha = SHA256.Create())
                protectedFontMemory[name] = new JObject { ["dirty"] = EditorUtility.IsDirty(font), ["glyphs"] = font.glyphTable.Count,
                    ["characters"] = font.characterTable.Count, ["atlasPages"] = font.atlasTextures.Length,
                    ["characterHash"] = BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(characters))).Replace("-", "").ToLowerInvariant() };
        }
        return new JObject { ["scenes"] = scenes, ["active"] = SceneManager.GetActiveScene().handle, ["protectedFonts"] = protectedFonts, ["protectedFontMemory"] = protectedFontMemory,
            ["selection"] = Selection.activeInstanceID, ["playing"] = EditorApplication.isPlayingOrWillChangePlaymode,
            ["playModeStartScene"] = EditorSceneManager.playModeStartScene ? AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) : "" };
    }
}
#endif
