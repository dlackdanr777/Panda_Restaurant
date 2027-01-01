#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Additional consumers found by the reverse source-field audit. Uses the same JA01 renderer and assertions.
public static partial class JA01Checks
{
    [Serializable] public sealed class StaffSpacingObservation
    {
        public string id, language; public int width,height,column,row;
        public float portraitTopGapPixels,portraitNameGapPixels,nameButtonGapPixels;
        public float baselineTopGapPixels,baselinePortraitNameGapPixels,baselineNameButtonGapPixels;
        public float baselineFontSize,nextRowFrameGapPixels;public bool fontSizeUnchanged,portraitAvailable,nextRowGapChecked;public string portraitSource,nextFrameSource,nextFrameModel;
        public int nextRowColoredOverlapPixels;
        public Vector2 portraitPosition,namePosition; public Rect portraitInk,nameInk,frameRect;
    }

    // Reuses the existing authored renderer, source-alpha reader and actual slot presenters.
    public static Report RunStaffListSpacing(string outputDirectory, string selectedLanguage="ja")
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Staff spacing requires Edit Mode.");
        Directory.CreateDirectory(outputDirectory);var report=new Report();var owned=new List<Object>();
        var staff=((IEnumerable)CallStatic(typeof(EN02StaffChecks),"LoadRows",owned)).Cast<object>()
            .Where(r=>Value(r,"kind")=="staff").Select(r=>Read<GachaStaffData>(r,"data").StaffData).ToArray();
        try
        {
            using(var c=new Context(outputDirectory,report,selectedLanguage))
            using(PandaLocale.BeginPreview(c.Language,new PandaLocale.MemoryPreferenceStore(),fontResolver:code=>c.fonts.TryGetValue(code,out var font)?font:null))
            using(var panel=EN02SerializedLayout.Build(Stage,377949160,c.host.transform,typeof(UIStaff),typeof(UIStaffPreview),typeof(UIStaffSelectSlot),typeof(UIItemStar),typeof(ScrollRect)))
            {
                c.Register(panel);Activate(panel);Require(c,staff.Length==92,"Actual current staff source models92");
                var header=panel.Get<UIStaff>(377949160);ConsumerField(header,"_currentFloorType",ERestaurantFloorType.Floor1);Call(header,"UpdateFloorUI");
                var detail=panel.Get<UIStaffPreview>(391691775);Call(detail,"ApplyOwnedTextStyle");
                foreach(string field in new[]{"_usingButton","_buyButton","_notEnoughMoneyButton","_scoreButton","_equipButton","_equipTextGroup"})
                {var value=Read<Component>(detail,field);if(value)value.gameObject.SetActive(false);}
                panel.Get<RectTransform>(1566447252).gameObject.SetActive(false);
                var parent=panel.Get<RectTransform>(968720500);Open(parent,panel.Root.transform);
                var scroll=parent.GetComponentInParent<ScrollRect>(true);Require(c,scroll&&scroll.content==parent,"Original staff ScrollRect/content retained");
                var slots=new List<EN02SerializedLayout>();int clicks=0;
                var spriteBounds=new Dictionary<Sprite,StaffSpacingRaster>();var boundModels=new Dictionary<EN02SerializedLayout,StaffData>();
                Rect Screen(RectTransform transform,Rect local)=>(Rect)CallStatic(typeof(EN02ShopChecks),"AttributeScreenRect",transform,local,c.camera);
                Rect ImageInk(Image image)=>StaffSpacingImageInk(image,c.camera,spriteBounds);
                void Bind(EN02SerializedLayout slot,StaffData data,bool assigned=false)
                {
                    boundModels[slot]=data;
                    var view=slot.Get<UIRestaurantAdminStaffSlot>(7961986341052693660);var sprite=data.ThumbnailSprite?data.ThumbnailSprite:data.Sprite;
                    view.SetFrame(data.Rank);view.SetOwnedVisual();
                    if(assigned)view.SetUse(sprite,data.Name,"배치중",ERestaurantFloorType.Floor1);else view.SetOperate(sprite,data.Name,"배치하기");
                    view.BindName("staff",data.Id,data.Name);view.EquipGroupSetActive(assigned);
                    if(assigned)view.SetEquippedRolePresentation((EquipStaffType)Enum.Parse(typeof(EquipStaffType),StaffDataManager.GetStaffGroupTypeFromData(data).ToString()));
                }
                void Rebuild(){LayoutRebuilder.ForceRebuildLayoutImmediate(parent);Canvas.ForceUpdateCanvases();if(scroll)scroll.verticalNormalizedPosition=1;Canvas.ForceUpdateCanvases();}
                try
                {
                    for(int i=0;i<9;i++)
                    {
                        const string path="Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantStaffSlot.prefab";
                        var slot=EN02SerializedLayout.BuildAtRect(path,3623714017654893123,parent,typeof(UIRestaurantAdminStaffSlot));
                        slots.Add(slot);c.Register(slot);Activate(slot);var slotView=slot.Get<UIRestaurantAdminStaffSlot>(7961986341052693660);
                        // The existing YAML reader hydrates scalar/object fields, so retain this exact authored array explicitly.
                        ConsumerField(slotView,"_specialFrames",new[]{slot.Get<GameObject>(4580052119128938027),slot.Get<GameObject>(3477549074877635782)});
                        slotView.Init(()=>clicks++);Bind(slot,staff[i]);Require(c,Read<GameObject[]>(slotView,"_specialFrames").All(v=>v&&!v.activeSelf),"Actual SetFrame hides legacy special overlays");
                    }
                    foreach(var size in Sizes)
                    {
                        c.SetSize(size);panel.RefreshViewport();Rebuild();
                        foreach(string language in selectedLanguage=="ja"?new[]{"ko","en","ja"}:new[]{selectedLanguage})
                        {
                            PandaLocale.SetLanguage(language,false);
                            for(int i=0;i<staff.Length;i++)
                            {
                                var slot=slots[i%slots.Count];Bind(slot,staff[i],i%7==0);Canvas.ForceUpdateCanvases();
                                var view=slot.Get<UIRestaurantAdminStaffSlot>(7961986341052693660);var image=Read<Image>(view,"_image");var name=Read<TMP_Text>(view,"_nameText");var frame=Read<Image>(view,"_rankFrameImage");
                                Measure(c,name,"staff-list-spacing",staff[i].Id);var ink=EN02SerializedLayout.VisibleGlyphBounds(name);
                                var art=ImageInk(image);var text=Screen(name.rectTransform,Rect.MinMaxRect(ink.min.x,ink.min.y,ink.max.x,ink.max.y));
                                var frameRect=ImageInk(frame);
                                var button=i%7==0?Read<Image>(view,"_useImageSprite"):Read<UIImageAndText>(view,"_operateImage").Image;
                                var buttonRect=ImageInk(button);float topGap=frameRect.yMax-art.yMax,artNameGap=art.yMin-text.yMax,buttonGap=text.yMin-buttonRect.yMax;
                                var portraitPosition=image.rectTransform.anchoredPosition;var namePosition=name.rectTransform.anchoredPosition;var buttonPosition=button.rectTransform.anchoredPosition;float fontSize=name.fontSize;var font=name.font;
                                image.rectTransform.anchoredPosition=new Vector2(portraitPosition.x,15.357f);name.rectTransform.anchoredPosition=new Vector2(namePosition.x,-44.9f);button.rectTransform.anchoredPosition=buttonPosition+new Vector2(0,4);name.ForceMeshUpdate(true,true);
                                var baselineArt=ImageInk(image);var baselineGlyph=EN02SerializedLayout.VisibleGlyphBounds(name);var baselineText=Screen(name.rectTransform,Rect.MinMaxRect(baselineGlyph.min.x,baselineGlyph.min.y,baselineGlyph.max.x,baselineGlyph.max.y));float baselineSize=name.fontSize;
                                var baselineButton=ImageInk(button);image.rectTransform.anchoredPosition=portraitPosition;name.rectTransform.anchoredPosition=namePosition;button.rectTransform.anchoredPosition=buttonPosition;name.ForceMeshUpdate(true,true);
                                bool available=art.width>0&&art.height>0;bool sameFont=name.font==font&&Mathf.Abs(name.fontSize-baselineSize)<.001f&&Mathf.Abs(fontSize-baselineSize)<.001f;
                                bool nextRow=i%9+3<slots.Count;float rowGap=0;int coloredOverlap=0;string nextSource="",nextModel="";
                                if(nextRow)
                                {
                                    var nextSlot=slots[i%9+3];var nextFrame=Read<Image>(nextSlot.Get<UIRestaurantAdminStaffSlot>(7961986341052693660),"_rankFrameImage");var nextInk=ImageInk(nextFrame);rowGap=buttonRect.yMin-nextInk.yMax;
                                    nextSource=nextFrame.sprite?AssetDatabase.GetAssetPath(nextFrame.sprite)+"#"+nextFrame.sprite.name:"none";nextModel=boundModels[nextSlot].Id;
                                    coloredOverlap=StaffSpacingColoredOverlap(button,nextFrame,buttonRect,nextInk,c.camera,spriteBounds);
                                    Require(c,coloredOverlap==0,"Staff footer/next-row actual colored-alpha separation "+language+" "+staff[i].Id+" "+size+" coloredPixels="+coloredOverlap);
                                }
                                if(!available)report.staffSpacingUnavailablePortraits++;
                                report.staffSpacing.Add(new StaffSpacingObservation{id=staff[i].Id,language=language,width=size.x,height=size.y,column=i%9%3,row=i%9/3,portraitTopGapPixels=topGap,portraitNameGapPixels=artNameGap,nameButtonGapPixels=buttonGap,baselineTopGapPixels=frameRect.yMax-baselineArt.yMax,baselinePortraitNameGapPixels=baselineArt.yMin-baselineText.yMax,baselineNameButtonGapPixels=baselineText.yMin-baselineButton.yMax,baselineFontSize=baselineSize,fontSizeUnchanged=sameFont,portraitAvailable=available,nextRowGapChecked=nextRow,nextRowFrameGapPixels=rowGap,nextRowColoredOverlapPixels=coloredOverlap,nextFrameSource=nextSource,nextFrameModel=nextModel,portraitSource=image.sprite?AssetDatabase.GetAssetPath(image.sprite):"none",portraitPosition=portraitPosition,namePosition=namePosition,portraitInk=art,nameInk=text,frameRect=frameRect});
                                Require(c,available,"Actual staff portrait alpha available "+staff[i].Id);
                                if(available){Require(c,topGap>2,"Staff art clear of top frame "+language+" "+staff[i].Id+" "+size);Require(c,artNameGap>=-.3f,"Staff portrait/name separation "+language+" "+staff[i].Id+" "+size+" gap="+artNameGap);}
                                Require(c,buttonGap>=-.3f,"Staff name/visible-button separation "+language+" "+staff[i].Id+" "+size+" gap="+buttonGap);
                                Require(c,Mathf.Abs(buttonGap-(baselineText.yMin-baselineButton.yMax))<.01f,"Staff original name/footer gap preserved "+language+" "+staff[i].Id);
                                Require(c,sameFont,"Staff baseline/after typography unchanged "+language+" "+staff[i].Id);
                                Require(c,Mathf.Abs(image.rectTransform.anchoredPosition.y-9.357f)<.01f,"Owned portrait Inspector placement applied "+staff[i].Id);
                                Require(c,Mathf.Abs(name.rectTransform.anchoredPosition.y+48.9f)<.01f,"Name placement survives locale "+language+" "+staff[i].Id);
                                Require(c,Mathf.Abs(buttonPosition.y+85.83175f)<.01f,"Footer follows name shift without size change "+staff[i].Id);
                            }
                            foreach(var role in new[]{EquipStaffType.Waiter,EquipStaffType.Marketer})
                            {
                                var selected=((IEnumerable)CallStatic(typeof(UIStaff),"CreateDisplayDataList",staff.Where(v=>StaffDataManager.GetStaffGroupTypeFromData(v).ToString()==role.ToString()))).Cast<StaffData>().ToArray();
                                if(selected.Length==0)continue;Call(header,"SetRolePresentation",role);
                                for(int i=0;i<slots.Count;i++)Bind(slots[i],selected[i%selected.Length],i==1);
                                var data=selected[Math.Min(1,selected.Length-1)];var select=Read<UIStaffSelectSlot>(detail,"_selectGroup");select.SetName(data);select.SetSprite(data.ThumbnailSprite);select.SetRank(data.Rank);Read<UIItemStar>(select,"_itemStar").SetStar(data.Rank,false);
                                PandaEnglish.BindData(Read<TMP_Text>(detail,"_descriptionText"),"staff",data.Id,"description",data.Description);
                                PandaEnglish.BindResolver(Read<UITextAndText>(detail,"_staffEffectGroup").Text2,data.Id,()=>Utility.GetStaffEffectDescription(data,1));
                                PandaEnglish.BindResolver(Read<UITextAndText>(detail,"_skillGroup").Text2,data.Id,()=>Utility.GetStaffSkillDescription(data));
                                var skill=data.Skill;Read<UITextAndText>(detail,"_skillTimeGroup").SetText2(skill!=null&&skill.Duration>0?StaffSkillTimeCalculator.CalculateDurationSeconds(skill.Duration,1,0)+"s":"—");
                                Read<UITextAndText>(detail,"_coolTimeGroup").SetText2(skill!=null&&skill.Cooldown>0?StaffSkillTimeCalculator.CalculateCooldownSeconds(skill.Cooldown,1)+"s":"—");
                                Rebuild();c.Capture("staff-list-"+language+"-"+role.ToString().ToLowerInvariant());
                            }
                        }
                    }
                    var first=slots[0];var firstView=first.Get<UIRestaurantAdminStaffSlot>(7961986341052693660);var nameText=Read<TMP_Text>(firstView,"_nameText");
                    PandaLocale.SetLanguage(c.Language,false);Bind(first,staff[0]);string expected=nameText.text;
                    Bind(first,staff[1]);Bind(first,staff[0]);Bind(first,staff[0]);Require(c,nameText.text==expected,"Staff list A/B/A/same-data name reuse");
                    foreach(string language in new[]{"en","zh-Hans","zh-Hant","ko","ja"})
                    {
                        EN02SerializedLayout.SetDisplayActive(first.Root,false);PandaLocale.SetLanguage(language,false);EN02SerializedLayout.SetDisplayActive(first.Root,true);
                        Require(c,Mathf.Abs(Read<Image>(firstView,"_image").rectTransform.anchoredPosition.y-9.357f)<.01f&&Mathf.Abs(nameText.rectTransform.anchoredPosition.y+48.9f)<.01f,"Staff list position survives hide/reentry "+language);
                    }
                    PandaLocale.SetLanguage(c.Language,false);
                    Require(c,nameText.text==expected,"Staff list requested language restored after five-language reentry");firstView.SetGacha(null);Require(c,!nameText.gameObject.activeSelf,"Unowned slot hides old name");Bind(first,staff[0]);Require(c,nameText.isActiveAndEnabled&&nameText.text==expected,"Unowned/owned reuse restores current name");
                    foreach(var slot in slots)Read<Button>(slot.Get<UIRestaurantAdminStaffSlot>(7961986341052693660),"_button").onClick.Invoke();Require(c,clicks==9,"Actual slot Init/click callbacks once per visible card");
                    if(scroll){Rebuild();float top=parent.anchoredPosition.y;scroll.verticalNormalizedPosition=0;Canvas.ForceUpdateCanvases();Require(c,Mathf.Abs(parent.anchoredPosition.y-top)>1,"Actual staff ScrollRect moves original grid");scroll.verticalNormalizedPosition=1;}
                    report.staffSpacingPassed=report.failures.Count==0&&report.overflow==0&&report.clipping==0&&report.glyphFailures==0&&report.japaneseFontFailures==0&&report.lineCollisions==0&&report.canvasResolutionFailures==0;
                    report.limitations.Add("Original Stage1 Staff Canvas377949160/ScrollRect/content968720500/Grid and nine current slot Prefab subtrees; actual pure presentation, name binding, ownership, rank and equipped-role paths. All92 staff x "+(selectedLanguage=="ja"?"ko/en/ja":selectedLanguage)+" x3 resolutions; five-language restoration, A/B/A/same, hidden reentry, unowned/owned, isolated Init callbacks and ScrollRect normalized movement. Source-alpha>=26 (actual source Texture2D dimensions, independent of packed atlas) and actual TMP glyph bounds, including visible button sprite and following-row frame clearance. Baseline portrait/name positions15.357/-44.9 and footer+4UI are reconstructed only on isolated clones for the same text/portrait; font identity/size and original name/footer gap remain unchanged. Level1 durations use the production calculator with local permanent bonus0. The raw CompleteReport smallText counter is retained for pre-existing English label sizes and is separate from staffSpacingPassed. Normal UIStaff.Init/Show/RefreshStaff/account reads, live pointer/raycast dispatch, player data, SDK and normal Play were not run. Captured ownership/assignment is a local presentation fixture, not an account claim.");
                    Checkpoint(c,"staff-list-spacing");
                }
                finally{foreach(var slot in slots)slot.Dispose();}
            }
        }
        finally{foreach(var data in owned)if(data)Object.DestroyImmediate(data);}
        return CompleteReport(report,outputDirectory);
    }

    sealed class StaffSpacingRaster { public int width,height;public Color32[] pixels;public Rect sourceRect,normalized; }
    static Rect StaffSpacingImageInk(Image image,Camera camera,Dictionary<Sprite,StaffSpacingRaster> cache)
    {
        if(!image||!image.sprite)return Rect.zero;var sprite=image.sprite;
        if(!cache.TryGetValue(sprite,out var raster))
        {
            string path=AssetDatabase.GetAssetPath(sprite);var source=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            var decoded=new Texture2D(2,2,TextureFormat.RGBA32,false){hideFlags=HideFlags.HideAndDontSave};
            try
            {
                if(!decoded.LoadImage(File.ReadAllBytes(path),false)||!source)throw new InvalidOperationException("Staff source PNG unavailable "+path);
                var pixels=decoded.GetPixels32();float sx=(float)decoded.width/source.width,sy=(float)decoded.height/source.height;
                var rect=new Rect(sprite.rect.x*sx,sprite.rect.y*sy,sprite.rect.width*sx,sprite.rect.height*sy);int left=decoded.width,right=-1,bottom=decoded.height,top=-1;
                for(int y=Mathf.Max(0,Mathf.FloorToInt(rect.yMin));y<Mathf.Min(decoded.height,Mathf.CeilToInt(rect.yMax));y++)
                    for(int x=Mathf.Max(0,Mathf.FloorToInt(rect.xMin));x<Mathf.Min(decoded.width,Mathf.CeilToInt(rect.xMax));x++)
                        if(pixels[y*decoded.width+x].a>=26){left=Math.Min(left,x);right=Math.Max(right,x);bottom=Math.Min(bottom,y);top=Math.Max(top,y);}
                raster=new StaffSpacingRaster{width=decoded.width,height=decoded.height,pixels=pixels,sourceRect=rect,normalized=right<left?Rect.zero:Rect.MinMaxRect((left-rect.x)/rect.width,(bottom-rect.y)/rect.height,(right+1-rect.x)/rect.width,(top+1-rect.y)/rect.height)};cache[sprite]=raster;
            }
            finally{Object.DestroyImmediate(decoded);}
        }
        var normalized=raster.normalized;
        var drawing=(Rect)CallStatic(typeof(EN02ShopChecks),"AttributeLocalDrawingRect",image);
        var local=new Rect(drawing.x+normalized.x*drawing.width,drawing.y+normalized.y*drawing.height,normalized.width*drawing.width,normalized.height*drawing.height);
        return (Rect)CallStatic(typeof(EN02ShopChecks),"AttributeScreenRect",image.rectTransform,local,camera);
    }
    static int StaffSpacingColoredOverlap(Image a,Image b,Rect boundsA,Rect boundsB,Camera camera,Dictionary<Sprite,StaffSpacingRaster> cache)
    {
        var overlap=Rect.MinMaxRect(Mathf.Max(boundsA.xMin,boundsB.xMin),Mathf.Max(boundsA.yMin,boundsB.yMin),Mathf.Min(boundsA.xMax,boundsB.xMax),Mathf.Min(boundsA.yMax,boundsB.yMax));
        if(overlap.width<=0||overlap.height<=0)return 0;
        float Alpha(Image image,Vector2 point)
        {
            if(!image.sprite||!cache.TryGetValue(image.sprite,out var raster)||!RectTransformUtility.ScreenPointToLocalPointInRectangle(image.rectTransform,point,camera,out var local))return 0;
            var draw=(Rect)CallStatic(typeof(EN02ShopChecks),"AttributeLocalDrawingRect",image);if(!draw.Contains(local))return 0;
            float sx=raster.sourceRect.x+(local.x-draw.x)/draw.width*raster.sourceRect.width-.5f,sy=raster.sourceRect.y+(local.y-draw.y)/draw.height*raster.sourceRect.height-.5f;
            int x=Mathf.FloorToInt(sx),y=Mathf.FloorToInt(sy);float dx=sx-x,dy=sy-y;
            float Pixel(int px,int py)=>px>=0&&py>=0&&px<raster.width&&py<raster.height?raster.pixels[py*raster.width+px].a:0;
            return Mathf.Lerp(Mathf.Lerp(Pixel(x,y),Pixel(x+1,y),dx),Mathf.Lerp(Pixel(x,y+1),Pixel(x+1,y+1),dx),dy)*image.color.a;
        }
        int count=0;for(int y=Mathf.FloorToInt(overlap.yMin);y<Mathf.CeilToInt(overlap.yMax);y++)for(int x=Mathf.FloorToInt(overlap.xMin);x<Mathf.CeilToInt(overlap.xMax);x++)
        {var point=new Vector2(x+.5f,y+.5f);if(Alpha(a,point)>=26&&Alpha(b,point)>=26)count++;}return count;
    }

    static void CheckAdditionalConsumerDisplays(Context c)
    {
        CheckManagementConsumerNames(c);
        CheckConsumerRoles(c);
        CheckCustomerBaseAndSlotNames(c);
    }

    static void ConsumerField(object target,string field,object value)
        => CallStatic(typeof(EN02DialogueChecks),"SetFixtureField",target,field,value);

    static EN02SerializedLayout ConsumerManagementPanel(Context c,int page,params Type[] types)
    {
        var panel=EN02SerializedLayout.BuildAtRect(Stage,1921557495,c.host.transform,types.Concat(new[]{typeof(UIManagementLayout)}).Distinct().ToArray());
        c.Register(panel);Activate(panel);var view=panel.Objects.Values.OfType<UIManagementLayout>().Single();
        long controller=panel.Objects.Single(pair=>pair.Value==view).Key;
        string source=Regex.Match(File.ReadAllText(Stage),@"(?ms)^--- !u!114 &"+controller+@"\r?\n(?:(?!^--- !u!).)*").Value;
        var names=Regex.Matches(source,@"(?m)^  - _name: ([^\r\n]+)").Cast<Match>().Select(m=>JsonUtility.FromJson<Entry>("{\"text\":"+m.Groups[1].Value+"}").text).ToArray();
        Require(c,names.Length==3,"Management consumer capture retains three original page names");
        var serialized=new SerializedObject(view);var groups=serialized.FindProperty("_layoutGroups");groups.arraySize=names.Length;
        for(int i=0;i<names.Length;i++)groups.GetArrayElementAtIndex(i).FindPropertyRelative("_name").stringValue=names[i];
        serialized.ApplyModifiedPropertiesWithoutUndo();view.SetTitlePresentation(page);
        long[] pages={997476111,800315408,231979653};
        for(int i=0;i<pages.Length;i++){var rect=panel.Get<RectTransform>(pages[i]);if(rect)EN02SerializedLayout.SetDisplayActive(rect.gameObject,i==page);}
        return panel;
    }

    static void CheckManagementConsumerNames(Context c)
    {
        var rows=((IEnumerable)CallStatic(typeof(EN02ShopChecks),"ReadRows")).Cast<object>()
            .Where(r=>Value(r,"kind")=="furniture"||Value(r,"kind")=="kitchen").ToArray();
        const string path="Assets/Prefabs/UI/UIManagement/Set Count Group.prefab";
        using(var panel=ConsumerManagementPanel(c,2,typeof(UIManagementSetEffect)))
        {
            var view=panel.Objects.Values.OfType<UIManagementSetEffect>().Single();
            Open(view.transform,panel.Root.transform);
            var parent=Read<RectTransform>(view,"_slotParent1");Open(parent,panel.Root.transform);
            var slots=new List<EN02SerializedLayout>();
            try
            {
                for(int i=0;i<8;i++)
                {
                    var slot=EN02SerializedLayout.BuildAtRect(path,RootRect(path),parent,typeof(UIManagementEquipSlot));
                    c.Register(slot);Activate(slot);slots.Add(slot);
                }
                Require(c,rows.Length==634,"Management equipment source model count634");
                foreach(var size in Sizes)
                {
                    c.SetSize(size);panel.RefreshViewport();
                    for(int i=0;i<rows.Length;i++)
                    {
                        var row=rows[i];var slot=slots[i%slots.Count];
                        slot.Root.GetComponent<UIManagementEquipSlot>().SetData(Value(row,"kind"),Value(row,"id"),Value(row,"name"),Read<FoodType>(row,"food"));
                        Measure(c,slot.Get<TMP_Text>(9196837379829358872),"management-equipment-name",Value(row,"id"));
                    }
                    view.SetListPresentation(SetEffectType.KitchenUntensils);
                    c.Capture("management-equipment-names");
                }
                var first=rows.FirstOrDefault(r=>PandaLocale.HasTranslation(c.Language,PandaEnglish.DataKey(Value(r,"kind"),Value(r,"id"),"cardName")))??rows[0];var second=rows.First(r=>!ReferenceEquals(r,first));var card=slots[0].Root.GetComponent<UIManagementEquipSlot>();var text=slots[0].Get<TMP_Text>(9196837379829358872);
                Action<object> bind=r=>card.SetData(Value(r,"kind"),Value(r,"id"),Value(r,"name"),Read<FoodType>(r,"food"));
                bind(first);string expected=text.text;bind(second);bind(first);bind(first);Require(c,text.text==expected,"Management equipment A/B/A/same reuse");
                EN02SerializedLayout.SetDisplayActive(slots[0].Root,false);PandaLocale.SetLanguage("en",false);EN02SerializedLayout.SetDisplayActive(slots[0].Root,true);PandaLocale.SetLanguage(c.Language,false);
                Require(c,text.text==expected,"Management equipment inactive locale reentry");CheckCycle(c,text,"management equipment name");
                PandaLocale.SetLanguage("en",false);Require(c,text.text==PandaEnglish.DataText(Value(first,"kind"),Value(first,"id"),"name",Value(first,"name")),"Management English retains original canonical name");
                PandaLocale.SetLanguage(c.Language,false);string displayField=UIManagementEquipSlot.GetDisplayNameField(Value(first,"kind"),Value(first,"id"));Require(c,text.text==PandaEnglish.DataText(Value(first,"kind"),Value(first,"id"),displayField,Value(first,"name")),"Management current language reselects actual compact/canonical name");
            }
            finally{foreach(var slot in slots)slot.Dispose();}
        }
        c.report.limitations.Add("Management equipment names: actual UIManagementSetEffect saved slot parent, eight original Set Count Group prefab subtrees, and UIManagementEquipSlot.SetData for all634 furniture/kitchen models. The production current-language selector uses an explicit compact name only when present, otherwise the same-ID canonical name. Equipment selection/UserInfo, manager Init, render cameras and item ownership are not executed.");
    }

    static void CheckConsumerRoles(Context c)
    {
        var roles=Enum.GetValues(typeof(EquipStaffType)).Cast<EquipStaffType>().Where(v=>v.ToString()!="Length").ToArray();
        const string path="Assets/Prefabs/UI/UIManagement/UI Management Layout Staff Slot.prefab";
        using(var panel=ConsumerManagementPanel(c,1))
        {
            var parent=panel.Get<RectTransform>(1258227822);Open(parent,panel.Root.transform);var slots=new List<EN02SerializedLayout>();int callbacks=0;
            var owned=new List<Object>();var staff=((IEnumerable)CallStatic(typeof(EN02StaffChecks),"LoadRows",owned)).Cast<object>().Where(r=>Value(r,"kind")=="staff").Select(r=>Read<GachaStaffData>(r,"data").StaffData).ToArray();
            try
            {
                foreach(var role in roles)
                {
                    var slot=EN02SerializedLayout.BuildAtRect(path,RootRect(path),parent,typeof(UIManagementLayoutStaffSlot));c.Register(slot);Activate(slot);slots.Add(slot);
                    var view=slot.Root.GetComponent<UIManagementLayoutStaffSlot>();view.Init(_=>callbacks++);Call(view,"SetRolePresentation",role);
                    var model=staff.First(v=>StaffDataManager.GetStaffGroupTypeFromData(v).ToString()==role.ToString());Read<Image>(view,"_staffImage").sprite=model.ThumbnailSprite;
                }
                foreach(var size in Sizes){c.SetSize(size);panel.RefreshViewport();for(int i=0;i<slots.Count;i++)Measure(c,slots[i].Get<TMP_Text>(3112092477714685379),"management-staff-role",roles[i].ToString());c.Capture("management-staff-role");}
                var first=slots[0];var viewFirst=first.Root.GetComponent<UIManagementLayoutStaffSlot>();var text=first.Get<TMP_Text>(3112092477714685379);
                CheckCycle(c,text,"management staff role");viewFirst.SetData(null,roles[0]);Require(c,string.IsNullOrEmpty(text.text)&&!viewFirst.gameObject.activeSelf,"Management staff empty hides/clears");
                EN02SerializedLayout.SetDisplayActive(first.Root,true);Call(viewFirst,"SetRolePresentation",roles[0]);Require(c,text.text==Utility.StaffTypeStringConverter(roles[0]),"Management role empty/valid reuse");Require(c,callbacks==0,"Management role callback isolation");
            }
            finally{foreach(var slot in slots)slot.Dispose();foreach(var model in owned)if(model)Object.DestroyImmediate(model);}
        }
        using(var layout=Presentation(c,Stage,"Assets/Scripts/UI/StaffUI/UIStaff.cs",typeof(UIStaff)))
        {
            Activate(layout);var view=layout.Objects.Values.OfType<UIStaff>().Single();var text=layout.Get<TMP_Text>(466233421);Open(text.transform,layout.Root.transform);
            ConsumerField(view,"_currentFloorType",ERestaurantFloorType.Floor1);Call(view,"UpdateFloorUI");
            foreach(var size in Sizes){c.SetSize(size);layout.RefreshViewport();foreach(var role in roles){Call(view,"SetRolePresentation",role);Measure(c,text,"staff-header-role",role.ToString());}c.Capture("staff-header-role");}
            CheckCycle(c,text,"staff header role");
        }
        Require(c,roles.Length==6,"Six current staff roles");
        c.report.limitations.Add("Staff header/management roles use the original six-role binding extracted byte-for-byte into pure presenters. The six management slots retain actual Stage1 parent1258227822/Grid1258227823 (120x125 cells), original white1400x800 frame and source base staff portraits; no manual slot translation. Account-dependent assigned-skin/color selection, staff list/ownership reads, navigation and management EnableLayout/Init are not called.");
    }

    static NormalCustomerData[] ConsumerCustomerModels()
    {
        var sprites=Resources.LoadAll<Sprite>("CustomerData/Sprites/NormalCustomer/Sprite");
        var thumbnails=sprites.Where(s=>s.name.Contains("\uC378\uB124\uC77C")).ToArray();
        return File.ReadAllLines("Assets/Resources/CustomerData/CSVData/NormalCustomerData.csv").Skip(1).Select(Utility.SplitCsvLine)
            .Where(v=>v.Length>=18&&Regex.IsMatch(v[0].Trim(),@"^CUSTOMER\d+$")).Select(v=>
            {
                string id=v[0].Trim();var sprite=sprites.FirstOrDefault(s=>!s.name.Contains("\uC378\uB124\uC77C")&&Utility.CutStringUpToChar(s.name,'_').ToUpperInvariant()==id);var thumbnail=thumbnails.FirstOrDefault(s=>Utility.CutStringUpToChar(s.name,'_').ToUpperInvariant()==id)??sprite;
                var data=new NormalCustomerData(sprite,thumbnail,id,v[1].Trim(),v[3].Trim().Replace("\\n","\n"),Utility.StrToFloat(v[4]),0,v[8].Trim(),v[17].Trim(),v[9].Trim(),v[10].Trim(),v[11].Trim(),v[12].Trim(),v[13].Trim(),v[14].Trim(),v[15].Trim(),(CustomerTendencyType)CallStatic(typeof(CustomerDataManager),"GetTendencyType",v[7].Trim()),Utility.StrToInt(v[6]),Utility.StrToInt(v[5]));
                data.hideFlags=HideFlags.HideAndDontSave;return data;
            }).ToArray();
    }

    static void CheckCustomerBaseAndSlotNames(Context c)
    {
        var customers=ConsumerCustomerModels();var rows=((IEnumerable)CallStatic(typeof(EN02DialogueChecks),"ReadRows")).Cast<object>().ToArray();
        var skins=rows.Where(r=>Value(r,"kind")=="customerskin").Select(r=>Read<CustomerSkinData>(r,"skin")).ToArray();
        var skinSprites=Resources.LoadAll<Sprite>("CustomerData/Sprites/NormalCustomer/Skin");
        const string path="Assets/Prefabs/UI/UIPictorialBook/UI Customer Skin Slot.prefab";
        try
        {
            Require(c,customers.Length==11&&skins.Length==33,"Customer base11 and skin33 source model counts");
            using(var detail=EN02SerializedLayout.Build(Stage,1165284624,c.host.transform,typeof(UIPictorialBookCustomerSkin)))
            {
                c.Register(detail);var view=detail.Objects.Values.OfType<UIPictorialBookCustomerSkin>().Single();view.Init(null);Activate(detail);
                CallStatic(typeof(EN02DialogueChecks),"SelectCustomerPanel",detail,true);
                var name=detail.Get<TMP_Text>(479566167);var description=detail.Get<TMP_Text>(1504961070);
                Open(name.transform,detail.Root.transform);Open(description.transform,detail.Root.transform);
                foreach(var size in Sizes)
                {
                    c.SetSize(size);detail.RefreshViewport();
                    foreach(var customer in customers)
                    {
                        Require(c,customer.Sprite,"Customer base actual portrait "+customer.Id);ConsumerField(view,"_customerData",customer);ConsumerField(view,"_currentSkinData",null);
                        view.SetViewData(customer.Name,customer.Description,Utility.GetCustomerSkinEffectDescription(null),customer.TendencyType,customer.Sprite);
                        Measure(c,name,"customer-base-skin-detail",customer.Id);Measure(c,description,"customer-base-skin-detail",customer.Id);
                    }
                    c.Capture("customer-base-skin-detail");
                }
                CheckCycle(c,name,"customer base skin detail name");CheckCycle(c,description,"customer base skin detail description");
                var source=AssetDatabase.LoadAssetAtPath<GameObject>(path);var clone=Object.Instantiate(source,Read<RectTransform>(view,"_slotParent"),false);
                try
                {
                    CloneTypography(clone,detail);RegisterPrefab(c,source,clone,path);EN02SerializedLayout.SetDisplayActive(clone,true);Open(clone.transform,detail.Root.transform);
                    var slot=clone.GetComponent<UIPictorialBookCustomerSkinSlot>();int callbacks=0;slot.Init((_,__)=>callbacks++);var text=Read<TMP_Text>(slot,"_nameText");
                    foreach(var size in Sizes)
                    {
                        c.SetSize(size);detail.RefreshViewport();
                        foreach(var customer in customers){slot.SetData(customer,null);Measure(c,text,"customer-base-skin-slot",customer.Id);}
                        foreach(var skin in skins)
                        {
                            var customer=customers.Single(v=>v.Id==skin.EquipId);Call(slot,"SetLocalizedName",customer,skin);
                            Read<Image>(slot,"_skinImage").sprite=skinSprites.FirstOrDefault(v=>v.name.Trim()==skin.Id);Measure(c,text,"customer-skin-slot-name",skin.Id);
                        }
                        c.Capture("customer-skin-slot-names");
                    }
                    slot.SetData(customers[0],null);string expected=text.text;slot.SetData(customers[1],null);slot.SetData(customers[0],null);slot.SetData(customers[0],null);Require(c,text.text==expected,"Customer slot A/B/A/same");
                    Call(slot,"SetLocalizedName",null,null);Require(c,string.IsNullOrEmpty(text.text),"Customer slot empty name clear");slot.SetData(customers[0],null);
                    EN02SerializedLayout.SetDisplayActive(clone,false);PandaLocale.SetLanguage("en",false);EN02SerializedLayout.SetDisplayActive(clone,true);PandaLocale.SetLanguage(c.Language,false);Require(c,text.text==expected,"Customer slot inactive locale reentry");CheckCycle(c,text,"customer skin slot name");Require(c,callbacks==0,"Customer skin slot callback isolation");
                }
                finally{Object.DestroyImmediate(clone);}
            }
        }
        finally{foreach(var customer in customers)if(customer)Object.DestroyImmediate(customer);foreach(var row in rows){var model=Read<CustomerData>(row,"effectModel");if(model)Object.DestroyImmediate(model);}foreach(var skin in skins)if(skin)Object.DestroyImmediate(skin);}
        c.report.limitations.Add("Customer base branch uses all11 original CSV/portrait models and actual Init/SetViewData. CustomerSkinSlot clones its real prefab, Init, and normal SetData11;33 skin names use the same extracted pure binding with real skin model/portrait. Owned/unowned color, account reads, equip actions and rewards are intentionally not executed.");
    }
}
#endif
