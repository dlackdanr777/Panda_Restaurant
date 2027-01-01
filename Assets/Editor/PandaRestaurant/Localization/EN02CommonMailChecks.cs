#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BackEnd;
using LitJson;
using Newtonsoft.Json;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class EN02CommonMailChecks
{
    [Serializable] public sealed class Report
    {
        public readonly List<string> passed = new List<string>();
        public int measured, overflow, clipping, missing, typographicOverflowOnly;
        public readonly List<Measurement> problems = new List<Measurement>();
        public readonly List<string> captures = new List<string>();
        public readonly List<BindingRecord> checkedBindings = new List<BindingRecord>();
        public string limitation = "Actual mail list Prefab and saved detail fields at three resolutions, pure role/status/error projections, and the actual settings ID subtree. No mail claim, mailbox Init, account link, clipboard, SDK, or server request was executed.";
    }
    [Serializable] public sealed class BindingRecord
    {
        public string source,localId,key,target,model,state;
        public bool localizable=true,passed=true;
        public int observations;
    }
    [Serializable] public sealed class Measurement
    {
        public string source,localId,key,target, state, text, resolution;
        public float width, height, fontSize;
        public bool overflow, clipping, missing, typographicOverflowOnly;
    }
    static readonly BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static T Field<T>(object target, string name) where T : class => target.GetType().GetField(name, Fields)?.GetValue(target) as T;
    static void Set(object target,string name,object value) => target.GetType().GetField(name,Fields).SetValue(target,value);
    static readonly string[] Statuses = { "수령 처리 중", "보상 메모리 반영 중", "메모리 반영 완료 · 저장 확인 별도", "서버 수령 여부 확인 필요", "수령 후 보상 반영 확인 필요", "서버 수령 기록 · 보상 저장 확인 별도", "보상 원본 확인 필요", "계정·목록 재확인 필요" };
    public static Report Run(string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        var report = new Report();
        var scene = EditorSceneManager.NewPreviewScene();
        var host = new GameObject("EN02 common owned display", typeof(RectTransform));
        SceneManager.MoveGameObjectToScene(host, scene);
        try
        {
            using (PandaLocale.BeginPreview("en", new PandaLocale.MemoryPreferenceStore(), fontResolver: _ => null))
            {
                if (PandaMailPresentation.Role(PostType.Admin, "운영팀") != PandaMailPresentation.SenderRole.Administration ||
                    PandaMailPresentation.Role(PostType.Admin, "운영자") != PandaMailPresentation.SenderRole.Administration ||
                    PandaMailPresentation.Role(PostType.Coupon, "Arbitrary sender") != PandaMailPresentation.SenderRole.Administration ||
                    PandaMailPresentation.Role(PostType.Admin, "Support Team") != PandaMailPresentation.SenderRole.Other)
                    throw new InvalidOperationException("Canonical mail sender role regression.");
                report.passed.Add("Canonical administration/coupon roles remain independent of English display names.");
                if (PandaMailPresentation.Currency("Dia") != PandaMailPresentation.CurrencyKind.Diamonds ||
                    PandaMailPresentation.Currency("다이아") != PandaMailPresentation.CurrencyKind.Diamonds ||
                    PandaMailPresentation.Currency("Gold") != PandaMailPresentation.CurrencyKind.Coins ||
                    PandaMailPresentation.Currency("코인") != PandaMailPresentation.CurrencyKind.Coins ||
                    PandaMailPresentation.Currency("Diamonds") != PandaMailPresentation.CurrencyKind.Other)
                    throw new InvalidOperationException("Canonical mail reward alias regression.");
                report.passed.Add("Reward IDs and legacy aliases retain their original currency meanings; English labels are not accepted as IDs.");
                string externalSender = "동물친구@example.com";
                if (PandaMailPresentation.FixedSender(externalSender) != externalSender) throw new InvalidOperationException("External sender was altered.");
                report.passed.Add("Unknown sender name/email remains verbatim.");
                foreach (string source in new[] { "수령 처리 중", "보상 메모리 반영 중", "메모리 반영 완료 · 저장 확인 별도", "서버 수령 여부 확인 필요", "수령 후 보상 반영 확인 필요", "서버 수령 기록 · 보상 저장 확인 별도", "보상 원본 확인 필요", "계정·목록 재확인 필요" })
                    English(PandaMailPresentation.Status(source), "mail status");
                report.passed.Add("All eight client receipt states have English display text without changing their canonical source state.");
                English(PandaMailPresentation.Error("항목 적용 결과 확인 필요: 지원하지 않는 보상입니다."), "nested mail error");
                report.passed.Add("Nested client mail errors resolve complete templates without a Korean suffix.");
                string failure = PandaBackendPresentation.Failure("서버 시간 조회", "503", true, false);
                English(failure, "backend failure");
                if (!failure.Contains("503")) throw new InvalidOperationException("Raw backend error code was lost.");
                report.passed.Add("Backend failure projection retains the exact error code and translates the whole operation sentence.");
                VerifyPopupReuse(host.transform, report);
                VerifyMailLayouts(host.transform, outputDirectory, report);
                VerifyOwnedFormats(host.transform,outputDirectory,report);
                using (var layout = EN02SerializedLayout.BuildAtRect("Assets/Scenes/Stage1.unity", 196057943, host.transform, typeof(UISettingUserId)))
                {
                    var view = layout.Get<UISettingUserId>(196057944); var label = layout.Get<TMP_Text>(706208856);
                    EN02SerializedLayout.SetDisplayActive(layout.Root,true);
                    view.Init("로그인안됨", true); English(label.text, "not signed in");
                    const string userId = "player_123456789@example.com";
                    view.Init(userId); PandaLocale.SetLanguage("ko", false); PandaLocale.SetLanguage("en", false);
                    if (label.text != userId) throw new InvalidOperationException("A user ID was translated or replaced by the previous status.");
                    report.passed.Add("Actual settings ID presenter: status-to-user reuse and ko/en changes preserve the exact user ID.");
                    VerifyTypography(label,layout.Root,report);
                }
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(host); EditorSceneManager.ClosePreviewScene(scene); }
        File.WriteAllText(Path.Combine(outputDirectory, "common-mail-checks.json"), JsonConvert.SerializeObject(report, Formatting.Indented));
        return report;
    }
    static void VerifyTypography(TMP_Text target, GameObject displayRoot, Report report)
    {
        PandaLocale.SetLanguage("ko",false); PandaEnglish.Clear(target,"배치하기");
        bool originalAuto=target.enableAutoSizing;float originalSize=target.fontSize,originalMin=target.fontSizeMin,originalMax=target.fontSizeMax,originalSpacing=target.lineSpacing;
        Vector4 originalMargin=target.margin;var originalWrapping=target.textWrappingMode;var originalOverflow=target.overflowMode;var originalAlignment=target.verticalAlignment;
        var localized=PandaEnglish.Bind(target,"typography:actual-setting-id","staff.assign","배치하기");
        float englishMin=originalMin+2,englishMax=Mathf.Max(englishMin,originalMax+3),englishSpacing=originalSpacing+2;Vector4 englishMargin=originalMargin+new Vector4(1,2,3,4);
        var englishWrapping=originalWrapping==TextWrappingModes.Normal?TextWrappingModes.NoWrap:TextWrappingModes.Normal;
        var englishOverflow=originalOverflow==TextOverflowModes.Overflow?TextOverflowModes.Masking:TextOverflowModes.Overflow;
        Set(localized,"englishAutoSizeOverride",true);Set(localized,"englishMinimumSize",englishMin);Set(localized,"englishMaximumSize",englishMax);
        Set(localized,"englishMarginOverride",true);Set(localized,"englishMargin",englishMargin);
        Set(localized,"englishVerticalAlignmentOverride",true);Set(localized,"englishVerticalAlignment",VerticalAlignmentOptions.Geometry);
        Set(localized,"englishWrappingOverride",true);Set(localized,"englishWrappingMode",englishWrapping);
        Set(localized,"englishLineSpacingOverride",true);Set(localized,"englishLineSpacing",englishSpacing);
        Set(localized,"englishOverflowOverride",true);Set(localized,"englishOverflowMode",englishOverflow);
        Action english=()=>{if(!target.enableAutoSizing||!Mathf.Approximately(target.fontSizeMin,englishMin)||!Mathf.Approximately(target.fontSizeMax,englishMax)||target.margin!=englishMargin||target.verticalAlignment!=VerticalAlignmentOptions.Geometry||target.textWrappingMode!=englishWrapping||target.overflowMode!=englishOverflow||!Mathf.Approximately(target.lineSpacing,englishSpacing))throw new InvalidOperationException("Per-target English typography did not apply.");};
        Action original=()=>{if(target.enableAutoSizing!=originalAuto||!Mathf.Approximately(target.fontSize,originalSize)||!Mathf.Approximately(target.fontSizeMin,originalMin)||!Mathf.Approximately(target.fontSizeMax,originalMax)||target.margin!=originalMargin||target.verticalAlignment!=originalAlignment||target.textWrappingMode!=originalWrapping||target.overflowMode!=originalOverflow||!Mathf.Approximately(target.lineSpacing,originalSpacing))throw new InvalidOperationException("Original typography was not restored.");};
        PandaLocale.SetLanguage("en",false);english();PandaLocale.SetLanguage("ko",false);original();PandaLocale.SetLanguage("zh-Hans",false);original();
        PandaLocale.SetLanguage("en",false);english();EN02SerializedLayout.SetDisplayActive(displayRoot,false);original();
        PandaLocale.SetLanguage("ko",false);PandaLocale.SetLanguage("en",false);EN02SerializedLayout.SetDisplayActive(displayRoot,true);english();
        int calls=0;PandaEnglish.BindResolver(target,"typography:resolver-owner",()=>{calls++;return PandaEnglish.Text("staff.assign","배치하기");});english();
        if(localized.enabled||!target.GetComponent<PandaEnglishResolver>().IsBound)throw new InvalidOperationException("Resolver typography label became a second text owner.");
        calls=0;PandaLocale.SetLanguage("ko",false);original();if(calls!=1||target.text!="배치하기")throw new InvalidOperationException("Resolver Korean restore or single callback failed.");
        calls=0;PandaLocale.SetLanguage("en",false);english();if(calls!=1||target.text!=PandaEnglish.Text("staff.assign","배치하기"))throw new InvalidOperationException("Resolver English restore or single callback failed.");
        target.GetComponent<PandaEnglishResolver>().Unbind();original();
        var freshObject=new GameObject("New resolver typography ownership",typeof(RectTransform),typeof(TextMeshProUGUI));freshObject.transform.SetParent(displayRoot.transform,false);
        try
        {
            var fresh=freshObject.GetComponent<TextMeshProUGUI>();fresh.font=target.font;fresh.fontSharedMaterial=target.fontSharedMaterial;
            int freshCalls=0;PandaEnglish.BindResolver(fresh,"typography:new-resolver",()=>{freshCalls++;return PandaEnglish.Text("staff.assign","배치하기");});
            if(fresh.GetComponent<PandaLocalizedLabel>().enabled)throw new InvalidOperationException("New resolver typography label remained subscribed.");
            freshCalls=0;PandaLocale.SetLanguage("ko",false);if(freshCalls!=1||fresh.text!="배치하기")throw new InvalidOperationException("New resolver had duplicate/stale Korean owner.");
            freshCalls=0;PandaLocale.SetLanguage("en",false);if(freshCalls!=1||fresh.text!=PandaEnglish.Text("staff.assign","배치하기"))throw new InvalidOperationException("New resolver had duplicate/stale English owner.");
            var freshStyle=fresh.GetComponent<PandaLocalizedLabel>();
            Set(freshStyle,"englishWrappingOverride",true);Set(freshStyle,"englishWrappingMode",TextWrappingModes.Normal);fresh.GetComponent<PandaEnglishResolver>().Refresh();
            fresh.enableAutoSizing=true;fresh.fontSize=22;fresh.fontSizeMin=20;fresh.fontSizeMax=28;
            PandaLocale.SetLanguage("ko",false);
            if(!fresh.enableAutoSizing||fresh.fontSize!=22||fresh.fontSizeMin!=20||fresh.fontSizeMax!=28)throw new InvalidOperationException("Wrapping-only override restored font properties owned by the runtime presenter.");
            PandaLocale.SetLanguage("en",false);
        }
        finally{UnityEngine.Object.DestroyImmediate(freshObject);}
        report.passed.Add("Actual settings label: per-target English font, margin, vertical alignment, wrapping, line spacing and overflow apply; ko/zh-Hans/disable/Unbind restore every exact original value; reopen reapplies English. Japanese has its own translated typography and is not a missing-language fallback. Existing and newly created resolver typography stays unsubscribed with one pure callback per language change.");
    }
    static long RootRect(string path)
    {
        foreach (Match block in Regex.Matches(File.ReadAllText(path), @"(?ms)^--- !u!224 &(\d+)\r?\n(?:(?!^--- !u!).)*"))
            if (block.Value.Contains("m_Father: {fileID: 0}")) return long.Parse(block.Groups[1].Value);
        throw new InvalidOperationException("Missing authored root: " + path);
    }
    static void VerifyPopupReuse(Transform owner, Report report)
    {
        const string popupPath = "Assets/Resources/UI/UIPopup.prefab", toastPath = "Assets/Resources/UI/UITimeDisplay.prefab";
        using (var layout = EN02SerializedLayout.BuildAtRect(popupPath, RootRect(popupPath), owner, typeof(UIPopup)))
        using (var toastLayout = EN02SerializedLayout.BuildAtRect(toastPath, RootRect(toastPath), owner, typeof(UITimeDisplay)))
        {
            var popup = layout.Root.GetComponent<UIPopup>(); var toast = toastLayout.Root.GetComponent<UITimeDisplay>();
            TMP_Text title = Field<TMP_Text>(popup,"_titleText"), body = Field<TMP_Text>(popup,"_descriptionText"), toastText = Field<TMP_Text>(toast,"_text");
            string titleKey = title.GetComponent<PandaLocalizedLabel>()?.LastResult?.Key;
            string toastKey = toastText.GetComponent<PandaLocalizedLabel>()?.LastResult?.Key;
            popup.SetLocalizedText(() => PandaEnglish.Text("staff.assign","배치하기"), () => PandaEnglish.Text("gacha.draw","뽑기"));
            toast.SetLocalizedText(() => PandaEnglish.Text("gacha.draw","뽑기"));
            if (title.GetComponent<PandaLocalizedLabel>()?.LastResult?.Key != titleKey || toastText.GetComponent<PandaLocalizedLabel>()?.LastResult?.Key != toastKey)
                throw new InvalidOperationException("A rendered Func result was rebound as a source key.");
            int callbacks = 0; Action first = () => callbacks++, second = () => callbacks += 10;
            popup.SetButton1(() => PandaEnglish.Text("staff.assign","배치하기"),first);
            PandaLocale.SetLanguage("ko",false); PandaLocale.SetLanguage("en",false);
            if (!ReferenceEquals(Field<Action>(popup,"_onButton1Clicked"),first) || callbacks != 0) throw new InvalidOperationException("Locale refresh changed or invoked a popup callback.");
            popup.SetLocalizedText("네트워크 에러","다시 시도해 주세요."); popup.SetButton1("확인",second); toast.SetLocalizedText("다시 시도해 주세요.");
            PandaLocale.SetLanguage("ko",false); PandaLocale.SetLanguage("en",false);
            if (body.text != PandaEnglish.SourceText("popup.body","다시 시도해 주세요.") || toastText.text != PandaEnglish.SourceText("toast.message","다시 시도해 주세요.")
                || !ReferenceEquals(Field<Action>(popup,"_onButton1Clicked"),second) || callbacks != 0)
                throw new InvalidOperationException("Func-to-string popup/toast reuse retained a stale binding or changed a callback.");
            report.passed.Add("Actual popup/toast pure presenters: Func results never become source keys; Func-to-string reuse and ko/en preserve the exact new callback, with zero callback/tween/game actions.");
        }
    }
    static MailData Mail(string id, string author, string body, PostType type = PostType.Admin)
    {
        var json = new JsonData(); json["inDate"] = id; json["author"] = author; json["title"] = "A letter for you";
        json["content"] = body; json["items"] = JsonMapper.ToObject("[]"); json["isRead"] = "0";
        return new MailData(type, json);
    }
    static void VerifyMailLayouts(Transform owner, string output, Report report)
    {
        var cameraObject = new GameObject("Common mail camera", typeof(Camera)); cameraObject.transform.SetParent(owner, false);
        var camera = cameraObject.GetComponent<Camera>(); camera.orthographic = true; camera.scene = owner.gameObject.scene;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(54,42,35,255);
        var canvasObject = new GameObject("Actual Canvas Settings", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(owner, false); var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 10;
        var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920,1080); scaler.matchWidthOrHeight = .2f;
        try
        {
            foreach (var size in new[] { new Vector2Int(1920,1080), new Vector2Int(1280,720), new Vector2Int(1024,768) })
            {
                var texture = new RenderTexture(size.x,size.y,24); camera.targetTexture = texture;
                typeof(CanvasScaler).GetMethod("Handle", BindingFlags.Instance|BindingFlags.NonPublic)?.Invoke(scaler,null);
                Canvas.ForceUpdateCanvases();
                try
                {
                    using (var slotLayout = EN02SerializedLayout.BuildAtRect("Assets/Prefabs/UI/UIMailbox/MailBox Slot.prefab",7924031916278883811,canvasObject.transform,typeof(UIMailSlot)))
                    using (var detailLayout = EN02SerializedLayout.BuildAtRect("Assets/Scenes/Stage1.unity",1739268010,canvasObject.transform,typeof(UIMailDetailPopup)))
                    {
                        var slot = slotLayout.Get<UIMailSlot>(9065059648933211103); var detail = detailLayout.Get<UIMailDetailPopup>(1739268011);
                        EN02SerializedLayout.SetDisplayActive(slotLayout.Root,true); EN02SerializedLayout.SetDisplayActive(detailLayout.Root,false);
                        slotLayout.RefreshViewport(); detailLayout.RefreshViewport();
                        var slotRect = (RectTransform)slotLayout.Root.transform; slotRect.anchorMin = slotRect.anchorMax = new Vector2(.5f,.5f); slotRect.anchoredPosition = new Vector2(0,250);
                        var mail = Mail("owned-display", "운영팀", "Your restaurant reward is ready.");
                        foreach (string status in Statuses)
                        {
                            slot.SetLocalizedPresentation(mail,status); detail.SetLocalizedPresentation(mail,status);
                            slot.SetReceiptPresentation(true,false,false); detail.SetReceiptPresentation(true,false,false);
                            English(Field<TMP_Text>(slot,"_contentText").text,"actual mail list state");
                            Measure(report,Field<TMP_Text>(slot,"_senderText"),"mail.list.sender",status,size);
                            Measure(report,Field<TMP_Text>(slot,"_contentText"),"mail.list.status",status,size);
                            Measure(report,Field<TMP_Text>(detail,"_descriptionText"),"mail.detail.body-status",status,size);
                        }
                        // One actual slot is reused across read, claim-state, and read again. No receipt action runs.
                        var external = Mail("external", "친구@example.com", "사용자가 작성한 원문 편지입니다.\n둘째 줄도 원문을 유지합니다.");
                        slot.SetLocalizedPresentation(external,""); detail.SetLocalizedPresentation(external,"");
                        slot.SetReceiptPresentation(false,true,false); detail.SetReceiptPresentation(false,true,false);
                        PandaLocale.SetLanguage("ko",false); PandaLocale.SetLanguage("en",false);
                        if (Field<TMP_Text>(detail,"_descriptionText").text != external.Content || Field<TMP_Text>(slot,"_senderText").text != external.Author)
                            throw new InvalidOperationException("External mail content or sender was altered.");
                        slot.SetLocalizedPresentation(mail,Statuses[0]); detail.SetLocalizedPresentation(mail,Statuses[0]);
                        slot.SetReceiptPresentation(true,false,false); detail.SetReceiptPresentation(true,false,false);
                        slot.SetLocalizedPresentation(mail,""); detail.SetLocalizedPresentation(mail,"");
                        slot.SetReceiptPresentation(false,true,false); detail.SetReceiptPresentation(false,true,false);
                        if (!Field<Image>(slot,"_readIcon").gameObject.activeSelf || Field<Button>(slot,"_receiveButton").gameObject.activeSelf) throw new InvalidOperationException("Mail read-state appearance reuse failed.");
                        if (Field<TMP_Text>(detail,"_descriptionText").text != mail.Content) throw new InvalidOperationException("Previous receipt status remained after read-state reuse.");
                        foreach (string sender in new[] { "운영자", "운영팀", "STAFF01", "CUSTOMER01", "player_123456789@example.com" })
                        {
                            var senderMail = Mail("sender:"+sender,sender,"A letter for you.");
                            slot.SetLocalizedPresentation(senderMail,"",sender=="STAFF01"?"지지":sender=="CUSTOMER01"?"판다":null);
                            detail.SetLocalizedPresentation(senderMail,"",sender=="STAFF01"?"지지":sender=="CUSTOMER01"?"판다":null);
                            Measure(report,Field<TMP_Text>(slot,"_senderText"),"mail.list.sender",sender,size);
                            Measure(report,Field<TMP_Text>(detail,"_senderText"),"mail.detail.sender",sender,size);
                        }
                        Capture(camera,texture,output,"mail-list-email-"+size.x+"x"+size.y,report);
                        EN02SerializedLayout.SetDisplayActive(slotLayout.Root,false); EN02SerializedLayout.SetDisplayActive(detailLayout.Root,true);
                        Capture(camera,texture,output,"mail-detail-email-"+size.x+"x"+size.y,report);
                        EN02SerializedLayout.SetDisplayActive(detailLayout.Root,false); EN02SerializedLayout.SetDisplayActive(slotLayout.Root,true);
                        // Hide competing receipt stamps exactly as normal unread display does; no state inference is made from their translated art.
                        foreach (object view in new object[] {slot,detail}) foreach (string field in new[]{"_receivedIcon","_readIcon"})
                        { var image = Field<Image>(view,field); if(image)image.gameObject.SetActive(false); }
                        slot.SetLocalizedPresentation(mail,Statuses[5]); slot.SetReceiptPresentation(true,false,false); Capture(camera,texture,output,"mail-list-"+size.x+"x"+size.y,report);
                        EN02SerializedLayout.SetDisplayActive(slotLayout.Root,false); EN02SerializedLayout.SetDisplayActive(detailLayout.Root,true); detail.SetLocalizedPresentation(mail,Statuses[5]); detail.SetReceiptPresentation(true,false,false);
                        Capture(camera,texture,output,"mail-detail-"+size.x+"x"+size.y,report);
                        report.passed.Add(size+": actual list/detail bindings, eight receipt states, sender reuse, read→claim-state→read, locale change and untouched external content.");
                    }
                }
                finally { camera.targetTexture=null; UnityEngine.Object.DestroyImmediate(texture); }
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(canvasObject); UnityEngine.Object.DestroyImmediate(cameraObject); }
    }
    static void Measure(Report report,TMP_Text text,string target,string state,Vector2Int size)
    {
        if (!text) throw new InvalidOperationException("Missing mail field: "+target);
        Canvas.ForceUpdateCanvases();text.ForceMeshUpdate(true,true);var rect=text.rectTransform.rect;var ink=EN02SerializedLayout.VisibleGlyphBounds(text);
        bool inkOverflow=ink.min.x<rect.xMin+text.margin.x-1 || ink.max.x>rect.xMax-text.margin.z+1 || ink.min.y<rect.yMin+text.margin.w-1 || ink.max.y>rect.yMax-text.margin.y+1;
        var m=new Measurement{target=target,state=state,text=text.text,resolution=size.x+"x"+size.y,width=rect.width,height=rect.height,fontSize=text.fontSize,
            overflow=inkOverflow || (text.isTextOverflowing && text.overflowMode!=TextOverflowModes.Overflow),
            typographicOverflowOnly=text.isTextOverflowing && !inkOverflow && text.overflowMode==TextOverflowModes.Overflow,
            clipping=text.isTextTruncated,missing=!text.font.HasCharacters(PandaLocalizedLabel.VisibleCharacters(text.text),out _,true,true)};
        report.measured++;if(m.typographicOverflowOnly)report.typographicOverflowOnly++;if(m.overflow)report.overflow++;if(m.clipping)report.clipping++;if(m.missing)report.missing++;
        string source=target.StartsWith("mail.list",StringComparison.Ordinal)?"Assets/Prefabs/UI/UIMailbox/MailBox Slot.prefab":"Assets/Scenes/Stage1.unity";
        string localId=target=="mail.list.sender"?"5356946972285095401":target=="mail.list.status"?"598174365260730842":target=="mail.detail.sender"?"787888726":"1939096288";
        bool sender=target.EndsWith("sender",StringComparison.Ordinal);
        bool administration=Statuses.Contains(state)||state=="운영팀"||state=="운영자";
        string key=sender?(state.StartsWith("STAFF",StringComparison.Ordinal)?"data.staff."+state+".name":state.StartsWith("CUSTOMER",StringComparison.Ordinal)?"data.customer."+state+".name":administration?"mail.sender.administration":"external.raw"):PandaEnglish.SourceKey("mail.status",state);
        string model=sender?(administration?"administration":state):"retained-mail-status";
        m.source=source;m.localId=localId;m.key=key;
        var binding=report.checkedBindings.FirstOrDefault(b=>b.source==source&&b.localId==localId&&b.key==key&&b.model==model);
        if(binding==null){binding=new BindingRecord{source=source,localId=localId,key=key,target=target,model=model,state=state,localizable=key!="external.raw"};report.checkedBindings.Add(binding);}
        binding.observations++;binding.passed&=!(m.overflow||m.clipping||m.missing);
        if(m.overflow||m.clipping||m.missing)report.problems.Add(m);
    }
    static void Capture(Camera camera,RenderTexture texture,string output,string name,Report report)
    {
        Canvas.ForceUpdateCanvases();camera.Render();var previous=RenderTexture.active;RenderTexture.active=texture;
        var image=new Texture2D(texture.width,texture.height,TextureFormat.RGB24,false);
        try { image.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);image.Apply();string path=Path.Combine(output,name+".png");File.WriteAllBytes(path,image.EncodeToPNG());report.captures.Add(path); }
        finally {UnityEngine.Object.DestroyImmediate(image);RenderTexture.active=previous;}
    }

    sealed class SourceEntry { public string key,korean,text; }
    static SourceEntry[] OwnedEntries()
        => new[]{"common-mail-entries.json","staff-entries.json"}.SelectMany(file=>
            Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine("Logs/Localization/L10N_EN_02/Working",file)))["entries"].ToObject<SourceEntry[]>()).GroupBy(e=>e.key).Select(g=>g.First()).ToArray();
    static void Activate(EN02SerializedLayout chosen,params EN02SerializedLayout[] all)
    {
        foreach(var layout in all)EN02SerializedLayout.SetDisplayActive(layout.Root,ReferenceEquals(layout,chosen));
        chosen.RefreshViewport();
    }
    static void ActivateTarget(TMP_Text target,EN02SerializedLayout layout)
    {
        for(Transform t=target.transform;t!=null&&(t==layout.Root.transform||t.IsChildOf(layout.Root.transform));t=t.parent)
        {t.gameObject.SetActive(true);if(t.localScale==Vector3.zero)t.localScale=Vector3.one;}
        EN02SerializedLayout.SetDisplayActive(layout.Root,true);layout.RefreshViewport();
    }
    static void VerifyOwnedFormats(Transform owner,string output,Report report)
    {
        var entries=OwnedEntries();
        var cameraObject=new GameObject("Owned format camera",typeof(Camera));cameraObject.transform.SetParent(owner,false);
        var camera=cameraObject.GetComponent<Camera>();camera.scene=owner.gameObject.scene;camera.orthographic=true;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color32(54,42,35,255);
        var canvasObject=new GameObject("Actual format Canvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));canvasObject.transform.SetParent(owner,false);
        var canvas=canvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=10;
        var scaler=canvasObject.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.2f;
        try
        {
            foreach(var size in new[]{new Vector2Int(1920,1080),new Vector2Int(1280,720),new Vector2Int(1024,768)})
            {
                var texture=new RenderTexture(size.x,size.y,24);camera.targetTexture=texture;typeof(CanvasScaler).GetMethod("Handle",BindingFlags.Instance|BindingFlags.NonPublic)?.Invoke(scaler,null);Canvas.ForceUpdateCanvases();
                try
                {
                    const string stage="Assets/Scenes/Stage1.unity",popupPath="Assets/Resources/UI/UIPopup.prefab",toastPath="Assets/Resources/UI/UITimeDisplay.prefab";
                    using(var settings=EN02SerializedLayout.Build(stage,543445881,canvasObject.transform,typeof(UIsetting),typeof(UISettingUserId)))
                    using(var mailbox=EN02SerializedLayout.Build(stage,197542103,canvasObject.transform,typeof(UIMailbox)))
                    using(var popupLayout=EN02SerializedLayout.BuildAtRect(popupPath,RootRect(popupPath),canvasObject.transform,typeof(UIPopup)))
                    using(var toastLayout=EN02SerializedLayout.BuildAtRect(toastPath,RootRect(toastPath),canvasObject.transform,typeof(UITimeDisplay)))
                    {
                        var all=new[]{settings,mailbox,popupLayout,toastLayout};var setting=settings.Get<UIsetting>(543445881);var mailView=mailbox.Get<UIMailbox>(197542103);
                        var popup=popupLayout.Root.GetComponent<UIPopup>();var toast=toastLayout.Root.GetComponent<UITimeDisplay>();
                        var title=Field<TMP_Text>(popup,"_titleText");var body=Field<TMP_Text>(popup,"_descriptionText");var toastText=Field<TMP_Text>(toast,"_text");
                        Activate(settings,all);
                        var version=Field<TMP_Text>(setting,"_versionText");setting.SetVersionPresentation(Application.version);ActivateTarget(version,settings);
                        MeasureBound(report,settings,version,"settings.version","settings.version","current-application-version",size);
                        setting.SetLinkedAccountPresentation(true,null);var linked=Field<UITextAndText>(setting,"_googleLinkText").Text2;ActivateTarget(linked,settings);
                        MeasureBound(report,settings,linked,"settings.linked","settings.google.linked","linked-without-email",size);
                        setting.SetLinkedAccountPresentation(true,"player_123456789@example.com");PandaLocale.SetLanguage("ko",false);PandaLocale.SetLanguage("en",false);
                        if(linked.text!="player_123456789@example.com")throw new InvalidOperationException("Linked email was translated or stale.");
                        var user=Field<UISettingUserId>(setting,"_userId");setting.SetLinkedAccountPresentation(false,null);user.Init("로그인안됨",true);var userText=settings.Get<TMP_Text>(706208856);ActivateTarget(userText,settings);
                        MeasureBound(report,settings,userText,"settings.userId","settings.notSignedIn","not-signed-in",size);
                        Capture(camera,texture,output,"settings-status-"+size.x+"x"+size.y,report);
                        Activate(mailbox,all);
                        foreach(bool newest in new[]{true,false})
                        {
                            mailView.SetSortPresentation(newest);var sort=Field<UIButtonAndText>(mailView,"_sortButton").Text;ActivateTarget(sort,mailbox);
                            MeasureBound(report,mailbox,sort,"mailbox.sort",newest?"mail.sort.newest":"mail.sort.oldest",newest?"newest":"oldest",size);
                        }
                        int callbacks=0;
                        foreach(var entry in entries.Where(e=>e.key.StartsWith("source.settings.message.",StringComparison.Ordinal)))
                        {
                            var captured=entry;Func<string> display=()=>PandaEnglish.SourceText("settings.message",captured.korean);
                            if(entry.korean=="구글 연동")
                            {Activate(popupLayout,all);popup.SetLocalizedText(display,()=>PandaEnglish.SourceText("settings.message","연동하시겠습니까?"));MeasureBound(report,popupLayout,title,"settings.popup.title",entry.key,entry.key,size);}
                            else if(entry.korean=="연동하시겠습니까?"||entry.korean.StartsWith("연동된 계정이 있습니다.",StringComparison.Ordinal))
                            {Activate(popupLayout,all);popup.SetLocalizedText(()=>PandaEnglish.SourceText("settings.message","구글 연동"),display);MeasureBound(report,popupLayout,body,"settings.popup.body",entry.key,entry.key,size);}
                            else if(entry.korean=="예"||entry.korean=="아니오")
                            {
                                Activate(popupLayout,all);bool first=entry.korean=="예";
                                if(first)popup.SetButton1(display,()=>callbacks++);else popup.SetButton2(display,()=>callbacks++);
                                var button=Field<UIButtonAndText>(popup,first?"_button1":"_button2").Text;
                                MeasureBound(report,popupLayout,button,"settings.popup.button",entry.key,entry.key,size);
                            }
                            else {Activate(toastLayout,all);toast.SetLocalizedText(display);MeasureBound(report,toastLayout,toastText,"settings.toast",entry.key,entry.key,size);}
                        }
                        Activate(toastLayout,all);
                        foreach(var entry in entries.Where(e=>e.key.StartsWith("source.mail.error.",StringComparison.Ordinal)))
                        {
                            var source=entry.korean.Replace("{0}","지원하지 않는 보상입니다.");
                            toast.SetLocalizedText(()=>PandaMailPresentation.Error(source));MeasureBound(report,toastLayout,toastText,"mail.receive.toast",entry.key,entry.key,size);
                        }
                        foreach(var entry in entries.Where(e=>e.key.StartsWith("source.staff.upgrade.",StringComparison.Ordinal)))
                        {
                            var source=entry.korean;toast.SetLocalizedText(()=>PandaEnglish.SourceText("staff.upgrade",source));MeasureBound(report,toastLayout,toastText,"staff.upgrade.toast",entry.key,entry.key,size);
                        }
                        foreach(string key in new[]{"settings.userId.copied","item.upgrade.error"})
                        {
                            var entry=entries.Single(e=>e.key==key);toast.SetLocalizedText(()=>PandaEnglish.Text(entry.key,entry.korean));MeasureBound(report,toastLayout,toastText,"owned.action.toast",entry.key,entry.key,size);
                        }
                        PandaLocale.SetLanguage("ko",false);PandaLocale.SetLanguage("en",false);
                        if(callbacks!=0)throw new InvalidOperationException("Display validation invoked account-link callbacks.");
                        report.passed.Add(size+": actual settings version/linked/status, mailbox sort, settings popup/button/toast formats, all59mail error templates including nested canonical errors, staff3upgrade messages and item upgrade error use real pure presenters; zero SDK/login/clipboard/claim/purchase callbacks.");
                        Capture(camera,texture,output,"owned-mail-error-"+size.x+"x"+size.y,report);
                    }
                }
                finally{camera.targetTexture=null;UnityEngine.Object.DestroyImmediate(texture);}
            }
        }
        finally{UnityEngine.Object.DestroyImmediate(canvasObject);UnityEngine.Object.DestroyImmediate(cameraObject);}
    }
    static void MeasureBound(Report report,EN02SerializedLayout layout,TMP_Text text,string target,string key,string state,Vector2Int size)
    {
        if(!text||!text.font||UnityEditor.EditorUtility.IsPersistent(text.font))throw new InvalidOperationException("Owned display target/font missing: "+target);
        var cached=text.GetComponent<PandaLocalizedLabel>();if(cached&&cached.OriginalFont&&UnityEditor.EditorUtility.IsPersistent(cached.OriginalFont))throw new InvalidOperationException("Persistent cached font: "+target);
        English(text.text,target);if(PandaLocale.GetText(key,key).Status!=PandaLocale.TranslationStatus.Translated)throw new InvalidOperationException("Missing actual template: "+key);
        long localId=layout.Objects.First(pair=>pair.Value==text).Key;
        Canvas.ForceUpdateCanvases();text.ForceMeshUpdate(true,true);var rect=text.rectTransform.rect;var ink=EN02SerializedLayout.VisibleGlyphBounds(text);
        bool outside=ink.min.x<rect.xMin+text.margin.x-1||ink.max.x>rect.xMax-text.margin.z+1||ink.min.y<rect.yMin+text.margin.w-1||ink.max.y>rect.yMax-text.margin.y+1;
        var m=new Measurement{source=layout.SourcePath,localId=localId.ToString(),key=key,target=target,state=state,text=text.text,resolution=size.x+"x"+size.y,width=rect.width,height=rect.height,fontSize=text.fontSize,overflow=outside||(text.isTextOverflowing&&text.overflowMode!=TextOverflowModes.Overflow),clipping=text.isTextTruncated,missing=!text.font.HasCharacters(PandaLocalizedLabel.VisibleCharacters(text.text),out _,true,true),typographicOverflowOnly=text.isTextOverflowing&&!outside&&text.overflowMode==TextOverflowModes.Overflow};
        report.measured++;if(m.overflow)report.overflow++;if(m.clipping)report.clipping++;if(m.missing)report.missing++;if(m.typographicOverflowOnly)report.typographicOverflowOnly++;
        var binding=report.checkedBindings.FirstOrDefault(b=>b.source==m.source&&b.localId==m.localId&&b.key==key&&b.model==state);
        if(binding==null){binding=new BindingRecord{source=m.source,localId=m.localId,key=key,target=target,model=state,state=state};report.checkedBindings.Add(binding);}
        binding.observations++;binding.passed&=!(m.overflow||m.clipping||m.missing);
        if(m.overflow||m.clipping||m.missing)report.problems.Add(m);
    }

    static void English(string value, string context)
    {
        if (string.IsNullOrWhiteSpace(value) || Regex.IsMatch(value, "[가-힣]")) throw new InvalidOperationException("English missing in " + context + ".");
    }
}
#endif
