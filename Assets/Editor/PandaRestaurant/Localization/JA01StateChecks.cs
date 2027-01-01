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
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class JA01Checks
{
    static void CheckAdditionalStateDisplays(Context c,Input input)
    {
        CheckStateGachaButtons(c);
        CheckStateManagementAndStatus(c);
        CheckStateManagementTitles(c);
        CheckStateExchange(c);
        CheckStatePopupStore(c);
    }

    static void CheckStateGachaButtons(Context c)
    {
        using(var single=EN02SerializedLayout.BuildAtRect(Stage,1917534617,c.host.transform))
        using(var multi=EN02SerializedLayout.BuildAtRect(Stage,1148754768,c.host.transform))
        {
            c.Register(single);c.Register(multi);Activate(single);Activate(multi);
            var one=single.Root.GetComponent<Button>();var many=multi.Root.GetComponent<Button>();
            Require(c,one&&many,"Actual gacha paid button roots retain Button components.");
            foreach(var size in Sizes)
            {
                c.SetSize(size);single.RefreshViewport();multi.RefreshViewport();
                CallStatic(typeof(UIStaffGacha),"ConfigurePurchaseButton",one,StaffGachaPurchaseType.Single,"1회");
                CallStatic(typeof(UIStaffGacha),"ConfigurePurchaseButton",many,StaffGachaPurchaseType.Multi,"10+1회");
                foreach(var text in BoundTexts(single.Root).Concat(BoundTexts(multi.Root)))Measure(c,text,"gacha-paid-short-state","ordinary");
                CallStatic(typeof(UIGacha),"ConfigureCollectionButton",one,false,null);
                CallStatic(typeof(UIGacha),"ConfigureCollectionButton",many,true,one);
                foreach(var text in BoundTexts(single.Root).Concat(BoundTexts(multi.Root)))Measure(c,text,"gacha-collection-draw-state","ordinary");
                CallStatic(typeof(UIStaffGacha),"SetButtonUnavailable",one);
                foreach(var text in BoundTexts(single.Root))Measure(c,text,"gacha-unavailable-state","unavailable");
                var label=single.Get<TextMeshProUGUI>(1121403758);
                UIStaffGacha.ConfigureQuestLabelPresentation(label);
                foreach(var state in new[]{new[]{true,false},new[]{false,true},new[]{false,false},new[]{true,false}})
                {
                    UIStaffGacha.SetQuestLabelPresentation(label,"JA01-display-only",state[0],state[1]);
                    Measure(c,label,"gacha-quest-state",state[0]?"free":state[1]?"claimed":"checking");
                }
                CheckCycle(c,label,"actual quest label free/claimed/checking");
            }
        }
        var owned=new List<Object>();var rows=((IEnumerable)CallStatic(typeof(EN02StaffChecks),"LoadRows",owned)).Cast<object>().ToArray();
        const string cardPath="Assets/Prefabs/UI/UIGacha/GachaCard Slot.prefab";
        try
        {
            using(var layout=EN02SerializedLayout.BuildAtRect(cardPath,RootRect(cardPath),c.host.transform,typeof(UIGachaCardSlot),typeof(UIItemStar)))
            {
                c.Register(layout);Activate(layout);var view=layout.Root.GetComponent<UIGachaCardSlot>();
                var item=Read<GachaData>(rows.First(r=>Value(r,"kind")=="item"),"data");
                foreach(var size in Sizes)
                {
                    c.SetSize(size);layout.RefreshViewport();Call(view,"SetType",item);
                    Measure(c,Read<TMP_Text>(view,"_typeText"),"gacha-card-type-state","item");
                    view.SetCustomerTypePresentation();Measure(c,Read<TMP_Text>(view,"_typeText"),"gacha-card-type-state","customer");
                    Call(view,"SetType",item);CheckCycle(c,Read<TMP_Text>(view,"_typeText"),"actual gacha item/customer type reuse");
                }
            }
        }
        finally{foreach(var model in owned)if(model)Object.DestroyImmediate(model);}
        c.report.limitations.Add("Additional gacha states invoke only the original saved button ConfigurePurchaseButton/ConfigureCollectionButton/SetButtonUnavailable and quest-label/type presenters. No listener, draw, quest claim, purchase, inventory or account read is invoked.");
    }

    static void CheckStateManagementAndStatus(Context c)
    {
        using(var layout=Presentation(c,Stage,"Assets/Scripts/UI/ManagementUI/UIManagementSetEffect.cs",typeof(UIManagementSetEffect)))
        {
            Activate(layout);var view=layout.Objects.Values.OfType<UIManagementSetEffect>().Single();
            var title=Read<TMP_Text>(view,"_setTitleText");var description=Read<TMP_Text>(view,"_setDescriptionText");
            Open(title.transform,layout.Root.transform);Open(description.transform,layout.Root.transform);
            foreach(var size in Sizes)
            {
                c.SetSize(size);layout.RefreshViewport();
                foreach(var type in new[]{SetEffectType.Furniture,SetEffectType.KitchenUntensils})
                {
                    view.SetListPresentation(type);Measure(c,title,"management-set-list-state",type.ToString());
                    foreach(FoodType food in Enum.GetValues(typeof(FoodType)))
                    {
                        if(food.ToString()=="Length")continue;
                        view.SetEffectPresentation(type,food);
                        Measure(c,title,"management-set-effect-state",type+":"+food);
                        Measure(c,description,"management-set-effect-state",type+":"+food);
                    }
                }
                view.SetEffectPresentation(SetEffectType.Furniture,FoodType.None);
                CheckCycle(c,title,"actual management set inactive");CheckCycle(c,description,"actual management no-effect");
            }
        }
        const string path="Assets/Prefabs/UI/UIPictorialBook/UIStatusSlot.prefab";
        using(var layout=EN02SerializedLayout.BuildAtRect(path,RootRect(path),c.host.transform,typeof(UIStatusSlot),typeof(UIFoodType)))
        {
            c.Register(layout);Activate(layout);var view=layout.Root.GetComponent<UIStatusSlot>();
            var name=Read<TMP_Text>(view,"_nameText");var description=Read<TMP_Text>(view,"_descriptionText");
            foreach(var size in Sizes)
            {
                c.SetSize(size);layout.RefreshViewport();
                foreach(UpgradeType type in Enum.GetValues(typeof(UpgradeType)))
                {
                    if(!type.ToString().StartsWith("UPGRADE",StringComparison.Ordinal))continue;
                    foreach(float value in type==UpgradeType.UPGRADE30?new[]{1f,2f}:new[]{0f,12.345f})
                    {
                        // Exact production pure presenter shared by UIStatusSlot.SetData and UpdateUI.
                        // Their GameManager value lookup and ItemManager artwork lookup are outside this display check.
                        PandaStatusPresentation.BindCategory(name,description,type,value);
                        Measure(c,name,"status-category-state",type+":"+value);
                        Measure(c,description,"status-category-state",type+":"+value);
                    }
                }
                CheckCycle(c,name,"actual status category name");CheckCycle(c,description,"actual status effect value");
            }
        }
        c.report.limitations.Add("Management uses its real SetListPresentation/SetEffectPresentation methods. Status uses the production PandaStatusPresentation.BindCategory on the exact UIStatusSlot serialized fields for all30 UpgradeTypes, including singular/plural guest and seconds; GameManager/ItemManager value lookup and upgrade actions are not executed.");
        using(var layout=Presentation(c,Stage,"Assets/Scripts/UI/PictorialBookUI/Status/UIStatusPreview.cs",typeof(UIStatusPreview)))
        {
            Activate(layout);var view=layout.Objects.Values.OfType<UIStatusPreview>().Single();
            var name=Read<TMP_Text>(view,"_nameText");var description=Read<TMP_Text>(view,"_descriptionText");
            Require(c,c.targetIds[name.GetInstanceID()]=="1601057907"&&c.targetIds[description.GetInstanceID()]=="505626277","Status preview must use its two saved Stage1 targets.");
            Open(name.transform,layout.Root.transform);Open(description.transform,layout.Root.transform);
            foreach(var size in Sizes)
            {
                c.SetSize(size);layout.RefreshViewport();
                foreach(UpgradeType type in Enum.GetValues(typeof(UpgradeType)))
                {
                    if(!type.ToString().StartsWith("UPGRADE",StringComparison.Ordinal))continue;
                    foreach(float value in type==UpgradeType.UPGRADE30?new[]{1f,2f}:new[]{0f,12.345f})
                    {
                        PandaStatusPresentation.BindCategory(name,description,type,value);
                        Measure(c,name,"status-preview-category-state",type+":"+value);Measure(c,description,"status-preview-category-state",type+":"+value);
                    }
                }
                CheckCycle(c,name,"saved status preview name");CheckCycle(c,description,"saved status preview description");
            }
        }
    }

    static void CheckStateManagementTitles(Context c)
    {
        // The controller's own Rect contains the title/arrows but its writing plate is
        // on the saved parent. Include that exact authored 1400x800 panel for contrast
        // and neighboring-layout review; no gameplay camera or management Init runs.
        using(var layout=EN02SerializedLayout.BuildAtRect(Stage,1921557495,c.host.transform,typeof(UIManagementLayout)))
        {
            c.Register(layout);Activate(layout);var view=layout.Objects.Values.OfType<UIManagementLayout>().Single();
            var title=Read<TMP_Text>(view,"_layoutTitle");Open(title.transform,layout.Root.transform);
            long controller=layout.Objects.Single(pair=>pair.Value==view).Key;
            string block=Regex.Match(File.ReadAllText(Stage),@"(?ms)^--- !u!114 &"+controller+@"\r?\n(?:(?!^--- !u!).)*").Value;
            // The existing authored reader does not hydrate arrays of custom structs.
            // Copy only the exact saved _name values into this disposable clone; no
            // substitute titles, layout groups, account or manager objects are created.
            var names=Regex.Matches(block,@"(?m)^  - _name: ([^\r\n]+)").Cast<Match>()
                .Select(match=>JsonUtility.FromJson<Entry>("{\"text\":"+match.Groups[1].Value+"}").text).ToArray();
            Require(c,names.Length==3,"Management title source must retain the three authored names.");
            var serialized=new SerializedObject(view);var groups=serialized.FindProperty("_layoutGroups");groups.arraySize=names.Length;
            for(int page=0;page<names.Length;page++)groups.GetArrayElementAtIndex(page).FindPropertyRelative("_name").stringValue=names[page];
            serialized.ApplyModifiedPropertiesWithoutUndo();
            string[] keys={"income","management.layout.staffOfMonth","ui.99c9720ab356a0642a771bea13969a05.1037778098"};
            foreach(var size in Sizes)
            {
                c.SetSize(size);layout.RefreshViewport();
                for(int page=0;page<names.Length;page++)
                {
                    // Match SelectLayout's actual saved page visibility only. Its
                    // EnableLayout calls read live account/manager data and stay out.
                    long[] groupsRects={997476111,800315408,231979653};
                    for(int group=0;group<groupsRects.Length;group++)EN02SerializedLayout.SetDisplayActive(layout.Get<RectTransform>(groupsRects[group]).gameObject,group==page);
                    view.SetTitlePresentation(page);
                    Require(c,title.GetComponent<PandaLocalizedLabel>().LastResult.Key==keys[page],"Management selected title/key mismatch page "+page);
                    Measure(c,title,"management-layout-title",page.ToString());
                    CheckCycle(c,title,"management selected page "+page);
                    c.Capture("management-layout-title-"+page);
                }
                view.SetTitlePresentation(0);string first=title.text;
                view.SetTitlePresentation(1);view.SetTitlePresentation(0);view.SetTitlePresentation(0);
                Require(c,title.text==first&&title.GetComponent<PandaLocalizedLabel>().LastResult.Key=="income","Management page A-B-A/same-page title reuse failed.");
            }
        }
        c.report.limitations.Add("Management layout titles use the exact SetTitlePresentation method called by production SelectLayout, with the three current Stage1 serialized names and the actual saved title target. Captures include the original parent writing plate/frame and the saved page visibility chosen by SelectLayout, with title selection, language cycling and A-B-A reuse at all three sizes. Full SelectLayout/EnableLayout and runtime staff-slot population are not invoked because those groups read UserInfo, GameManager and SatisfactionSystem; the background/context capture does not represent actual account statistics or staff assignments and no substitute account/manager is supplied.");
    }

    static void MeasureStateAssignment(Context c,TMP_Text text,PandaLocale.LocalizationResult[] results,string state)
    {
        if(!text||!text.isActiveAndEnabled||string.IsNullOrEmpty(text.text))return;
        // Direct assignment is a genuine production route: match a captured localization result
        // from the real Refresh/RebuildCards call against the actual target's resulting text.
        // Never attach a synthetic localizer or count a mere catalog registration as a display.
        var matched=results.Where(r=>r.Text==text.text&&!string.IsNullOrEmpty(r.Key)).ToArray();
        if(matched.Length==0)return;
        foreach(var result in matched)
        {
            Require(c,result.Status==PandaLocale.TranslationStatus.Translated&&result.RenderedLanguage==c.Language,"Direct actual exchange translation "+result.Key+" "+state);
            c.keys.Add(result.Key);
            string source=c.sources.TryGetValue(text.GetInstanceID(),out var p)?p:"Assets/Scripts/UI/GachaUI/TokenExchangeView.cs";
            string target=c.targetIds.TryGetValue(text.GetInstanceID(),out var id)?id:text.name;
            c.uses.Add(source+"#"+target+"|actual-refresh:"+state+"|"+result.Key);
            int before=c.report.observations.Count;
            Measure(c,text,"token-exchange-direct-state",state,result.Key,directTranslation:result);
            if(c.report.observations.Count>before)
            {
                var observation=c.report.observations[c.report.observations.Count-1];
                observation.requestedLanguage=c.Language;observation.renderedLanguage=result.RenderedLanguage;observation.status=result.Status.ToString();
            }
        }
    }

    static void CheckStateExchange(Context c)
    {
        var owned=new List<Object>();
        var productRows=((IEnumerable)CallStatic(typeof(EN02StaffChecks),"LoadRows",owned)).Cast<object>()
            .Where(row=>Value(row,"kind")=="staff"||Value(row,"kind")=="item").ToArray();
        var settings=Resources.Load<GachaEconomySettings>("GachaEconomySettings");
        var allowedRows=productRows.Where(row=>Value(row,"kind")=="item"||GachaEconomyService.CanPurchaseStaff(Read<GachaData>(row,"data").Rank)).ToArray();
        var excludedStaff=productRows.Where(row=>Value(row,"kind")=="staff"&&!GachaEconomyService.CanPurchaseStaff(Read<GachaData>(row,"data").Rank)).ToArray();
        var offers=allowedRows.Select(row=>{
            var data=Read<GachaData>(row,"data");string kind=Value(row,"kind");
            return new TokenExchangeProductView{Id=kind+":"+data.Id,DataKind=kind,DataId=data.Id,Category=kind=="staff"?TokenExchangeTab.Staff:TokenExchangeTab.Items,
                Name=data.Name,Description=data.Description,Sprite=data.ThumbnailSprite?data.ThumbnailSprite:data.Sprite,Rank=data.Rank,Quantity=1,
                Price=kind=="staff"?GachaEconomyService.StaffPrice(data.Rank):settings.ItemPrice(data.Rank),DisplayVersion=91,Availability=TokenExchangeAvailability.Available,CanPurchase=true};
        }).Concat(new[]{"item","staff"}.Select(kind=>new TokenExchangeProductView{Id="ticket:"+kind,Category=TokenExchangeTab.Tickets,
            Name=kind=="item"?"아이템 뽑기권":"직원 뽑기권",Description=kind=="item"?"1장당 아이템 추첨 1회 · 보장 횟수 포함":"1장당 직원 추첨 1회 · 보장 횟수 포함",
            Quantity=settings.TicketBundleQuantity,Price=kind=="item"?settings.ItemTicketPrice:settings.StaffTicketPrice,Sprite=kind=="item"?settings.ItemTicketSprite:settings.StaffTicketSprite,
            DisplayVersion=91,Availability=TokenExchangeAvailability.Available,CanPurchase=true})).ToArray();
        Require(c,offers.Length==155&&allowedRows.Count(row=>Value(row,"kind")=="staff")==49&&allowedRows.Count(row=>Value(row,"kind")=="item")==104&&excludedStaff.Length==43,"Exchange current policy must provide49 staff,104 items,2 tickets and43 excluded staff stress rows.");
        var owner=new GameObject("JA01 additional retained exchange states",typeof(RectTransform));owner.transform.SetParent(c.host.transform,false);owner.SetActive(false);owner.hideFlags=HideFlags.HideAndDontSave;
        var rect=(RectTransform)owner.transform;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.sizeDelta=Vector2.zero;
        var source=Resources.Load<TokenExchangeView>(TokenExchangeView.PrefabResourcePath);var view=Object.Instantiate(source,owner.transform,false);
        RegisterPrefab(c,source.gameObject,view.gameObject,AssetDatabase.GetAssetPath(source));CloneTypography(view.gameObject,c.fontOwner);
        foreach(var child in owner.GetComponentsInChildren<Transform>(true))child.gameObject.hideFlags=HideFlags.HideAndDontSave;
        var theme=Object.Instantiate(GachaCollectionUiTheme.Load());theme.Font=c.fontOwner.CloneFont(theme.Font);theme.SoldOutFont=c.fontOwner.CloneFont(theme.SoldOutFont);
        int purchases=0,refreshes=0,reads=0;var snapshot=new TokenExchangeSnapshot{PandaTokens=99999,DisplayVersion=91,RemainingRefreshes=3,RefreshLimit=3,CanRefresh=true};
        try
        {
            view.gameObject.SetActive(false);view.ConfigureEditorOwnedPresentation("JA01-state",owner);
            Require(c,view.Bind(theme,()=>{reads++;return snapshot;},(id,version,reply)=>purchases++,(tab,version,reply)=>refreshes++),"Additional exchange Bind "+view.ConfigurationError);
            owner.SetActive(true);view.SetVisible(true);EN02SerializedLayout.SetDisplayActive(owner,true);view.TickPresentation(Time.realtimeSinceStartup+100);Call(view,"OnEnable");
            foreach(var size in Sizes)
            {
                c.SetSize(size);
                foreach(var ticket in new[]{"item","staff"})
                foreach(var availability in new[]{TokenExchangeAvailability.Available,TokenExchangeAvailability.Owned,TokenExchangeAvailability.InsufficientTokens,TokenExchangeAvailability.Unavailable})
                {
                    snapshot.Products=new[]{new TokenExchangeProductView{Id="ticket:"+ticket,Category=TokenExchangeTab.Tickets,Name=ticket=="item"?"아이템 뽑기권":"직원 뽑기권",Description=ticket=="item"?"1장당 아이템 추첨 1회 · 보장 횟수 포함":"1장당 직원 추첨 1회 · 보장 횟수 포함",Quantity=1,Price=40,Availability=availability,CanPurchase=availability==TokenExchangeAvailability.Available}};
                    CheckStateExchangeRefresh(c,view,ticket+":"+availability);
                }
                // Every offer appears at every exact saved position in distinct mixed
                // lists, rather than six aliases of the same model. Only actual Refresh
                // and the production ProductCardNameKey choose the displayed text.
                var coverage=new HashSet<string>();
                var cards=((IEnumerable)Read(view,"_cards")).Cast<object>().ToArray();
                Require(c,cards.Length==6&&cards.Select(card=>c.targetIds[Read<TMP_Text>(card,"Name").GetInstanceID()]).Distinct().Count()==6,"Exchange must retain six distinct serialized Name targets.");
                for(int offset=0;offset<offers.Length;offset++)
                {
                    snapshot.Products=Enumerable.Range(0,6).Select(slot=>offers[(offset+slot)%offers.Length]).ToArray();
                    Require(c,snapshot.Products.Select(product=>product.Id).Distinct().Count()==6,"Exchange cyclic list must contain six different valid offers.");
                    view.Refresh();
                    for(int slot=0;slot<cards.Length;slot++)
                    {
                        var product=snapshot.Products[slot];var text=Read<TMP_Text>(cards[slot],"Name");var resolver=text.GetComponent<PandaEnglishResolver>();
                        string key=TokenExchangeView.ProductCardNameKey(product);string expected=PandaEnglish.Text(key,product.Name);
                        Require(c,Read<string>(cards[slot],"Id")==product.Id&&text.text==expected&&resolver&&resolver.IsBound&&resolver.DisplayedTranslation&&resolver.LastResults.Any(result=>result.Key==key)&&HasExpectedLanguageFont(c,text),"Exchange distinct offer/slot text/font/binding mismatch "+product.Id+" slot"+slot);
                        coverage.Add(c.targetIds[text.GetInstanceID()]+"|"+product.Id);
                        Measure(c,text,"token-exchange-distinct-six",product.Id+":slot"+slot);
                    }
                    foreach(string field in new[]{"_name","_description","_quantity","_refreshLabel"})Measure(c,Read<TMP_Text>(view,field),"token-exchange-distinct-detail","offset"+offset);
                }
                Require(c,coverage.Count==155*6,"Exchange distinct cyclic coverage must include155 offers at all6 exact Name positions for "+size);
                snapshot.Products=offers.Where(product=>product.Category==TokenExchangeTab.Staff).OrderByDescending(product=>PandaLocalizedLabel.VisibleCharacters(PandaEnglish.Text(TokenExchangeView.ProductCardNameKey(product),product.Name)).Length).Take(2)
                    .Concat(offers.Where(product=>product.Category==TokenExchangeTab.Items).OrderByDescending(product=>PandaLocalizedLabel.VisibleCharacters(PandaEnglish.Text(TokenExchangeView.ProductCardNameKey(product),product.Name)).Length).Take(2))
                    .Concat(offers.Where(product=>product.Category==TokenExchangeTab.Tickets)).ToArray();
                view.Refresh();foreach(var text in BoundTexts(view.gameObject))Measure(c,text,"token-exchange-mixed-long-six","long-names");c.Capture("token-exchange-mixed-long-six");
                if(snapshot.Products.Count>0)
                {
                    view.SelectProduct(snapshot.Products[0].Id);
                    var retained=snapshot.Products[0];
                    foreach(int quantity in new[]{1,3,1,1})
                    {
                        retained.Quantity=quantity;
                        // Keep the same selection/model identity to exercise the quantity cache.
                        view.Refresh();
                        Require(c,Read<TMP_Text>(view,"_quantity").text==PandaEnglish.Format("exchange.quantity","교환 수량  {0}",quantity),"Exchange same-selection quantity cache "+quantity);
                    }
                    int beforeCycle=reads;CheckCycle(c,Read<TMP_Text>(view,"_quantity"),"exchange retained selected quantity");
                    Require(c,reads==beforeCycle,"Exchange quantity locale callback re-read service.");
                    // Exercise the production cache with the identical retained snapshot,
                    // selection and display version. Refresh performs its one explicit
                    // snapshot read; neither localization nor repeated display does so.
                    string selectedId=view.SelectedProductId;int displayVersion=snapshot.DisplayVersion;
                    var refreshLabel=Read<TMP_Text>(view,"_refreshLabel");
                    foreach(var counts in new[]{new[]{3,3},new[]{2,3},new[]{3,3},new[]{3,3},new[]{3,3},new[]{3,5},new[]{3,3},new[]{3,3}})
                    {
                        snapshot.RemainingRefreshes=counts[0];snapshot.RefreshLimit=counts[1];
                        int beforeRefresh=reads;view.Refresh();
                        Require(c,reads==beforeRefresh+1,"Exchange explicit Refresh must read exactly one retained snapshot.");
                        Require(c,ReferenceEquals(Read(view,"_snapshot"),snapshot)&&view.SelectedProductId==selectedId&&snapshot.DisplayVersion==displayVersion,"Exchange refresh-count cache changed snapshot/selection/display version.");
                        string expected=PandaEnglish.Format("exchange.refresh.remaining",Read<string>(view,"_refreshPrefix")+"{0}/{1}",counts[0],counts[1]);
                        var resolver=refreshLabel.GetComponent<PandaEnglishResolver>();
                        Require(c,refreshLabel.text==expected&&resolver&&resolver.IsBound&&resolver.DisplayedTranslation&&resolver.LastResults.Any(result=>result.Key=="exchange.refresh.remaining")&&HasExpectedLanguageFont(c,refreshLabel),"Exchange retained remaining/limit cache text/font/binding "+counts[0]+"/"+counts[1]);
                        int beforeDisplay=reads;resolver.Refresh();
                        Measure(c,refreshLabel,"token-exchange-refresh-cache",counts[0]+"/"+counts[1]);
                        Require(c,reads==beforeDisplay&&refreshLabel.text==expected,"Exchange same-value refresh-label presentation re-read service or changed cached text.");
                    }
                    int beforeRefreshCycle=reads;CheckCycle(c,refreshLabel,"exchange retained refresh remaining/limit cache");
                    Require(c,reads==beforeRefreshCycle&&view.SelectedProductId==selectedId&&snapshot.DisplayVersion==displayVersion,"Exchange refresh-count locale/reopen cycle read service or changed selection/version.");
                }
                snapshot.Products=Array.Empty<TokenExchangeProductView>();CheckStateExchangeRefresh(c,view,"empty");
                typeof(TokenExchangeView).GetField("_requestError",Private).SetValue(view,Read<string>(view,"_requestFailedText"));
                CheckStateExchangeRefresh(c,view,"request-failed-existing-state");
                typeof(TokenExchangeView).GetField("_requestError",Private).SetValue(view,null);
                int before=reads;PandaLocale.SetLanguage("ko",false);PandaLocale.SetLanguage(c.Language,false);
                Require(c,reads==before,"Additional exchange language refresh re-read external snapshot.");
                foreach(string field in new[]{"_name","_description","_quantity","_refreshLabel"})
                {
                    var text=Read<TMP_Text>(view,field);if(!string.IsNullOrEmpty(text.text))CheckCycle(c,text,"exchange retained actual field "+field);
                }
                foreach(var row in excludedStaff)
                {
                    var data=Read<GachaData>(row,"data");snapshot.Products=new[]{new TokenExchangeProductView{Id="unavailable-stress:"+data.Id,DataKind="staff",DataId=data.Id,Name=data.Name,Description=data.Description,Rank=data.Rank,Quantity=1,Availability=TokenExchangeAvailability.Unavailable,CanPurchase=false}};
                    view.Refresh();foreach(var text in BoundTexts(view.gameObject))Measure(c,text,"token-exchange-excluded-staff-stress",data.Id,null,false);
                }
            }
            Require(c,purchases==0&&refreshes==0,"Additional exchange display invoked purchase/refresh action callbacks.");
            view.ReleaseEditorOwnedPresentation("JA01-state");
        }
        finally{Object.DestroyImmediate(owner);Object.DestroyImmediate(theme);foreach(var model in owned)if(model)Object.DestroyImmediate(model);}
        c.report.limitations.Add("Exchange coverage uses production Refresh/RebuildCards and its resolver-owned actual fields. Current policy49 staff+104 items+2 tickets form155 valid offers using existing settings prices/ticket sprites/quantities. Cyclic offsets0..154 each show six distinct offers, measuring all155x6 exact serialized Name positions at every resolution with actual product IDs, requested-language key/text/font and ink; empty six cards are also covered. A separate full-frame mixed list uses two long staff names,two long item names and both tickets. The43 staff ranks disallowed by CanPurchaseStaff are measured only as stress, not current sellable coverage. On the identical snapshot/selection/display version, quantity1→3→1 and remaining3→2→3→3/limit3→5→3→3 directly exercise the retained production cache without InvalidateAppliedState. Each explicit Refresh reads the diagnostic snapshot exactly once; same-value resolver display and language/reopen cycles add zero reads and preserve selection/version. No purchase or catalog-refresh callback is invoked. Error-state injection is disposable view state only.");
    }
    static void CheckStateExchangeRefresh(Context c,TokenExchangeView view,string state)
    {
        Call(view,"InvalidateAppliedState");PandaLocale.LocalizationResult[] results;
        using(var capture=PandaLocale.CaptureResults()){view.Refresh();results=capture.Results;}
        foreach(string field in new[]{"_name","_description","_quantity","_refreshLabel"})MeasureStateAssignment(c,Read<TMP_Text>(view,field),results,state);
        foreach(var card in (IEnumerable)Read(view,"_cards"))MeasureStateAssignment(c,Read<TMP_Text>(card,"Availability"),results,state);
        foreach(var text in BoundTexts(view.gameObject))Measure(c,text,"token-exchange-bound-state",state);
        var actualFields=new[]{"_name","_description","_quantity","_refreshLabel"}.Select(field=>Read<TMP_Text>(view,field))
            .Concat(((IEnumerable)Read(view,"_cards")).Cast<object>().SelectMany(card=>new[]{Read<TMP_Text>(card,"Name"),Read<TMP_Text>(card,"Availability")}));
        foreach(var text in actualFields)
        {
            var resolver=text.GetComponent<PandaEnglishResolver>();
            if(!text.isActiveAndEnabled||string.IsNullOrEmpty(text.text)||resolver==null||resolver.LastResults.Length==0)continue;
            Require(c,resolver.DisplayedTranslation&&HasExpectedLanguageFont(c,text),"Actual exchange target did not apply requested-language font/glyphs: "+text.name+" "+state);
        }
    }

    const string StatePopupPath="Assets/Resources/UI/PopupStore/UIPopupStore.prefab";
    const string StateTutorialPath="Assets/Resources/UI/PopupStore/Account/PopupStorePhasePreviewView.prefab";
    const string StateRewardPath="Assets/Resources/UI/PopupStore/Account/PopupStorePhaseRewardView.prefab";

    [Serializable] public sealed class PopupTutorialViewportObservation
    {
        public string language;public int width,height;public float canvasScale;
        public Rect panel,closeButton;public bool panelInsideViewport,closeInsideViewport,geometryMatchesKorean;
    }
    [Serializable] public sealed class PopupTutorialViewportReport
    {
        public string method="Existing original-prefab isolated StatePopupHost and actual tutorial Bind/RenderTutorial/TryNext. KO/EN/JA/SC/TC compare the same frame and close-button rectangles; no account, Play, start/close callback, reward, source layout edit or scene save.";
        public bool languageGeometryPreserved=true,hasExistingViewportClipping,noRequests;
        public List<PopupTutorialViewportObservation> observations=new List<PopupTutorialViewportObservation>();
        public List<string> captures=new List<string>(),failures=new List<string>();
    }
    public static PopupTutorialViewportReport ComparePopupTutorialViewport(string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);var evidence=new PopupTutorialViewportReport();var checks=new Report();
        using(var c=new Context(outputDirectory,checks,"ja"))
        using(PandaLocale.BeginPreview("ja",new PandaLocale.MemoryPreferenceStore(),fontResolver:code=>c.fonts.TryGetValue(code,out var font)?font:null))
        using(EN02DialogueChecks.BeginExpectedEvidenceLogs())
        using(var host=new StatePopupHost(c))
        {
            host.InitializePhase();var view=host.Tutorial;
            view.RenderTutorial(true,false,Read<string>(host.Root.GetComponent<PopupStoreStartController>(),"_unavailableTicketText"));
            while(view.CurrentPage<view.PageCount-1)if(!view.TryNext())throw new InvalidOperationException("Actual baseline tutorial navigation failed.");
            var panel=view.transform.Find("Tutorial/Recipe Tutorial Frame") as RectTransform;
            var close=Read<Button>(view,"_closeButton").transform as RectTransform;
            if(!panel||!close)throw new InvalidOperationException("Original tutorial frame/close button not found.");
            Rect ScreenRect(RectTransform rect)
            {
                var corners=new Vector3[4];rect.GetWorldCorners(corners);var min=new Vector2(float.PositiveInfinity,float.PositiveInfinity);var max=new Vector2(float.NegativeInfinity,float.NegativeInfinity);
                foreach(var corner in corners){var point=RectTransformUtility.WorldToScreenPoint(c.camera,corner);min=Vector2.Min(min,point);max=Vector2.Max(max,point);}
                return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
            }
            bool Same(Rect a,Rect b)=>Mathf.Abs(a.x-b.x)<.1f&&Mathf.Abs(a.y-b.y)<.1f&&Mathf.Abs(a.width-b.width)<.1f&&Mathf.Abs(a.height-b.height)<.1f;
            foreach(var size in Sizes)
            {
                c.SetSize(size);Rect koreanPanel=default,koreanClose=default;
                foreach(string language in new[]{"ko","en","ja","zh-Hans","zh-Hant"})
                {
                    PandaLocale.SetLanguage(language,false);EN02SerializedLayout.SetDisplayActive(host.Root,true);Canvas.ForceUpdateCanvases();
                    foreach(var text in host.Root.GetComponentsInChildren<TMP_Text>(false))text.ForceMeshUpdate(true,true);
                    Canvas.ForceUpdateCanvases();var panelPixels=ScreenRect(panel);var closePixels=ScreenRect(close);
                    if(language=="ko"){koreanPanel=panelPixels;koreanClose=closePixels;}
                    bool inside(Rect area)=>area.xMin>=-.5f&&area.xMax<=size.x+.5f&&area.yMin>=-.5f&&area.yMax<=size.y+.5f;
                    bool matches=Same(panelPixels,koreanPanel)&&Same(closePixels,koreanClose);
                    evidence.languageGeometryPreserved&=matches;
                    evidence.hasExistingViewportClipping|=language=="ko"&&(!inside(panelPixels)||!inside(closePixels));
                    evidence.observations.Add(new PopupTutorialViewportObservation{language=language,width=size.x,height=size.y,canvasScale=host.Root.GetComponent<Canvas>().scaleFactor,panel=panelPixels,closeButton=closePixels,panelInsideViewport=inside(panelPixels),closeInsideViewport=inside(closePixels),geometryMatchesKorean=matches});
                    c.Capture("popupstore-tutorial-viewport-"+language);
                }
            }
            evidence.noRequests=view.PlayRequestCount==0&&view.CloseRequestCount==0;
            PandaLocale.SetLanguage("ja",false);host.AssertUnpaid();evidence.captures.AddRange(checks.captures);evidence.failures.AddRange(checks.failures);
        }
        string path=Path.Combine(outputDirectory,"popupstore-tutorial-viewport-baseline.json");File.WriteAllText(path,JsonUtility.ToJson(evidence,true));
        if(!evidence.languageGeometryPreserved||!evidence.noRequests||evidence.failures.Count!=0)throw new InvalidOperationException("Actual tutorial language-baseline comparison failed. Inspect "+path);
        return evidence;
    }

    // Adapter over the existing transaction-tested host. Reflection accesses only that
    // Editor fixture and its font-isolation utilities, never account/claim authority.
    sealed class StatePopupHost : IDisposable
    {
        readonly Context context;
        readonly object host,fonts,guard;
        readonly MethodInfo guardCheck;
        public readonly GameObject Root;
        public readonly PopupStoreBusinessClock Clock;
        public readonly PopupStoreCustomerEntrance Entrance;
        public readonly PopupStorePackingPresentation Delivery;
        public readonly PopupStorePacking Packing;
        public readonly PopupStoreOrderDisplay Orders;
        public readonly PopupStoreSalesCounter Counter;
        public readonly PopupStoreCurrentGradeHud Hud;
        public readonly PopupStoreResultPanel Panel;
        public PopupStorePhasePreview Phase;
        public PopupStorePhasePreviewView Tutorial;
        public StatePopupHost(Context context)
        {
            this.context=context;
            var guardType=typeof(EN02DialogueChecks).GetNestedType("SourceFontMemoryGuard",BindingFlags.NonPublic);
            var fontType=typeof(EN02DialogueChecks).GetNestedType("FreshCaptureFonts",BindingFlags.NonPublic);
            guard=Activator.CreateInstance(guardType,true);
            guardCheck=guardType.GetMethod("AssertUnchanged",new[]{typeof(string)});
            Action<TMP_FontAsset> observe=font=>guardType.GetMethod("Observe").Invoke(guard,new object[]{font});
            fonts=Activator.CreateInstance(fontType,new object[]{observe});
            Action<string> check=stage=>guardCheck.Invoke(guard,new object[]{stage});
            Action<GameObject> before=root=>{
                SceneManager.MoveGameObjectToScene(root.transform.root.gameObject,context.scene);
                RegisterPrefab(context,AssetDatabase.LoadAssetAtPath<GameObject>(StatePopupPath),root,StatePopupPath);
                CloneTypography(root,context.fontOwner);
                Call(fonts,"PrepareBeforeActivation",root,check);
                var ordinary=Read<PopupStorePhasePreviewView>(root.GetComponent<PopupStoreStartController>(),"_unavailableTutorial");
                if(ordinary)RegisterPrefab(context,AssetDatabase.LoadAssetAtPath<GameObject>(StateTutorialPath),ordinary.gameObject,StateTutorialPath);
            };
            var type=typeof(PopupStoreResultTests).GetNestedType("Host",BindingFlags.NonPublic);
            try
            {
                host=Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{null,before,check},CultureInfo.InvariantCulture);
                Root=Read<GameObject>(host,"Root");Clock=Root.GetComponent<PopupStoreBusinessClock>();Entrance=Root.GetComponent<PopupStoreCustomerEntrance>();
                Delivery=Root.GetComponent<PopupStorePackingPresentation>();Packing=Root.GetComponent<PopupStorePacking>();Orders=Root.GetComponent<PopupStoreOrderDisplay>();
                Counter=Root.GetComponentInChildren<PopupStoreSalesCounter>(true);Hud=Root.GetComponentInChildren<PopupStoreCurrentGradeHud>(true);Panel=Root.GetComponent<PopupStoreResultPanel>();
                var canvas=Root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=context.camera;canvas.planeDistance=1;
                context.SyncCanvasScale(canvas);
                // EditMode does not deliver the presentation OnEnable calls that
                // the real active Prefab receives in Play. Match that lifecycle
                // without invoking the account/bootstrap Init or Show methods.
                EN02SerializedLayout.SetDisplayActive(Root,true);
                foreach(string id in new[]{"9501004"})
                {
                    var text=PopupTarget(context,Root,id);var label=text.GetComponent<PandaLocalizedLabel>();
                    Require(context,text.isActiveAndEnabled&&label&&label.LastResult!=null
                        &&label.LastResult.Status==PandaLocale.TranslationStatus.Translated&&label.LastResult.Language==context.Language
                        &&HasExpectedLanguageFont(context,text),"Popup background must use actual tracked localization/font: "+id+" "+context.Language);
                    Measure(context,text,"popupstore-state-static-background","host-ready");
                }
                check("JA-popup-host-ready");
            }
            catch{(host as IDisposable)?.Dispose();(fonts as IDisposable)?.Dispose();throw;}
        }
        public void BeginLegacyHighest()
        {
            Call(host,"Start",90d);Call(host,"SellUntil",PopupStoreGradeTier.SSS);
            if(!Hud.RefreshDisplay())throw new InvalidOperationException(Hud.LastError);
        }
        public GameObject CloneChild(string path)
        {
            var holder=new GameObject("JA actual authored popup child",typeof(RectTransform));holder.transform.SetParent(Root.transform,false);holder.SetActive(false);
            var rect=(RectTransform)holder.transform;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.sizeDelta=Vector2.zero;
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(path);var child=Object.Instantiate(source,holder.transform,false);
            RegisterPrefab(context,source,child,path);CloneTypography(child,context.fontOwner);Call(fonts,"BindBeforeActivation",child);
            holder.SetActive(true);EN02SerializedLayout.SetDisplayActive(child,true);return child;
        }
        public void InitializePhase()
        {
            PopupStoreApprovedTestSession.Attach(Root,1);
            var catalog=Resources.Load<PopupStoreMaterialCatalog>("UI/PopupStore/PopupStoreMaterials");
            var balance=AssetDatabase.LoadAssetAtPath<PopupStorePhasePreviewBalanceAsset>(PopupStorePhasePreviewSettings.BalanceAssetPath);
            if(!balance.TryFreeze(catalog,out string _,out var profile,out var scoring,out string error))throw new InvalidOperationException(error);
            Phase=Root.AddComponent<PopupStorePhasePreview>();Phase.OrderRandomOverride=max=>max==100?99:0;
            if(!Phase.Initialize(profile,scoring,out error))throw new InvalidOperationException(error);
            Tutorial=CloneChild(StateTutorialPath).GetComponent<PopupStorePhasePreviewView>();
            if(!Phase.AttachView(Tutorial,Read<Button>(Root.GetComponent<UIPopupStore>(),"_closeButton")))throw new InvalidOperationException("Actual phase tutorial attachment failed.");
            var polish=Tutorial.GetComponent<PopupStorePhasePreviewPolish>();
            if(!(bool)Call(Root.GetComponent<PopupStoreExitConfirmation>(),"BindPhasePolish",Phase,polish)||!Phase.AttachPolish(polish))throw new InvalidOperationException("Actual authored exit polish binding failed.");
            Phase.RenderHud();
            if(!Hud.RefreshDisplay())throw new InvalidOperationException(Hud.LastError);
            var actual=Read<TMP_Text>(Hud,"_phaseProgressText");
            if(Read<TMP_Text>(Hud,"_editorPhaseProgressText")!=actual||context.targetIds[actual.GetInstanceID()]!="2300513")throw new InvalidOperationException("Phase captions must retain actual saved HUD target2300513.");
        }
        public void StartPhase()
        {
            // AttachView deliberately requires the real tutorial's accepted play callback.
            // It reaches only this host's existing isolated fake admission repository.
            Tutorial.RenderTutorial(true,true,string.Empty);
            while(Tutorial.CurrentPage<Tutorial.PageCount-1)if(!Tutorial.TryNext())throw new InvalidOperationException("Diagnostic tutorial navigation rejected.");
            if(!Tutorial.TryPlay())throw new InvalidOperationException("Diagnostic tutorial start rejected: "+Root.GetComponent<PopupStoreStartController>().LastError);
            PopupStorePhasePreviewIntegrationTests.CompleteInitialPresentation(Phase,Clock);Phase.RenderHud();
        }
        public void Ready(){Entrance.TickEntrance(0);Entrance.TickEntrance(Phase.EntryInterval);Entrance.TickEntrance(Phase.EntryInterval);Entrance.TickEntrance(1.3f);}
        public string StateDescription()
            =>"phase="+Phase?.Session?.CurrentPhase.PhaseNumber+"; state="+Phase?.Session?.State+"; cue="+(Phase?.PresentationCue??"<none>")
                +"; canPlay="+Phase?.CanPlay+"; canCleanup="+Phase?.CanCleanup+"; paused="+Phase?.Session?.IsPaused
                +"; pendingEnd="+Phase?.Session?.PendingEndReason+"; clock="+Clock.State+"; remaining="+Clock.RemainingSeconds.ToString("0.###",CultureInfo.InvariantCulture)
                +"; delivery="+Delivery.CurrentPhase+"; pendingVisual="+Delivery.HasPendingVisualWork
                +"; customers="+string.Join(",",Enumerable.Range(0,3).Select(slot=>slot+":"+Entrance.GetState(slot)))+"; error="+(Phase?.LastError??"<none>");
        public void Cleanup(string step)
        {
            if(!Phase.TickCleanup())throw new InvalidOperationException("JA popup cleanup rejected at "+step+"; "+StateDescription());
        }
        public void PackAndDeliver()
        {
            if(!Enumerable.Range(0,3).Any(Entrance.IsWaiting))Ready();
            if(!Enumerable.Range(0,3).Any(Entrance.IsWaiting))throw new InvalidOperationException("JA popup has no genuine waiting customer; "+StateDescription());
            int slot=Enumerable.Range(0,3).First(Entrance.IsWaiting);
            if(!Orders.TryGetEntryBinding(slot,out var order,out var _))throw new InvalidOperationException("Actual phase waiting order missing.");
            if(!order.TryResolve(Resources.Load<PopupStoreMaterialCatalog>("UI/PopupStore/PopupStoreMaterials"),out var entries,out string error))throw new InvalidOperationException(error);
            foreach(var entry in entries)if(!Counter.TryAdd(entry))throw new InvalidOperationException("Actual phase material rejected.");
            var packed=Packing.TryPack();if(!packed.Success)throw new InvalidOperationException("Actual phase packing rejected: "+packed.Status+"; "+StateDescription());
            Delivery.TickPresentation(0);for(int i=0;i<500&&Delivery.CurrentPhase!=PopupStorePackingPresentation.Phase.Idle;i++)Delivery.TickPresentation(.02f);
            if(Delivery.CurrentPhase!=PopupStorePackingPresentation.Phase.Idle)throw new InvalidOperationException("Actual phase delivery did not settle.");
            Entrance.TickEntrance(2);
        }
        public void ShowResult()
        {
            PopupStorePhasePreviewIntegrationTests.CompleteFailurePresentation(Phase,Clock);
            Panel.TickResult(1);Panel.TickResult(1);
            if(!Panel.IsVisible)throw new InvalidOperationException("Actual phase result was not displayed; "+StateDescription());
        }
        public void AssertUnpaid()
        {
            var grade=Root.GetComponent<PopupStoreGradeSession>();var reward=Root.GetComponent<PopupStoreRewardSession>();
            Require(context,Phase!=null&&!Phase.IsAccountMode&&grade.FinalizationCount==0&&grade.FinalResult==null&&reward.Result==null&&reward.RandomDrawCount==0&&Clock.EndedCount==0,"Popup actual state coverage must remain in its unpaid diagnostic session without R1 finalization/reward draws.");
            guardCheck.Invoke(guard,new object[]{"JA-popup-state-observation"});
        }
        public void Dispose()
        {
            try{(host as IDisposable)?.Dispose();guardCheck.Invoke(guard,new object[]{"JA-popup-host-disposed"});}
            finally{(fonts as IDisposable)?.Dispose();}
        }
    }

    static TMP_Text PopupTarget(Context c,GameObject root,string id)
        =>root.GetComponentsInChildren<TMP_Text>(true).Single(text=>c.targetIds.TryGetValue(text.GetInstanceID(),out string actual)&&actual==id);
    static void MeasurePopupState(Context c,StatePopupHost host,string state,params string[] targets)
    {
        foreach(var size in Sizes)
        {
            c.SetSize(size);
            // Real presenters can reveal previously hidden children (for example
            // the last-page Play button). Deliver their actual localization
            // lifecycle in EditMode before inspecting the whole rendered state.
            EN02SerializedLayout.SetDisplayActive(host.Root,true);
            foreach(string target in targets)
            {
                var text=PopupTarget(c,host.Root,target);Require(c,text.isActiveAndEnabled,"Popup actual target hidden: "+target+" "+state);
                Measure(c,text,"popupstore-actual-state",state);
            }
            foreach(var text in host.Root.GetComponentsInChildren<TMP_Text>(false).Where(text=>text.isActiveAndEnabled
                &&c.targetIds.TryGetValue(text.GetInstanceID(),out string id)&&id=="1655010180068961937"))
                Measure(c,text,"popupstore-state-static-button",state);
            c.Capture("popupstore-state-"+state);
        }
    }
    static void CheckPopupCycle(Context c,TMP_Text text,string identity)
    {
        var label=text.GetComponent<PandaLocalizedLabel>();
        string Signature(Object value)=>value?value.name+"#"+value.GetInstanceID():"<null>";
        var states=new List<string>{"sourceFont="+Signature(label.OriginalFont),"sourceMaterial="+Signature(label.OriginalMaterial),"beforeFont="+Signature(text.font),"beforeMaterial="+Signature(text.fontSharedMaterial)};
        int before=c.report.failures.Count;CheckCycle(c,text,identity);
        if(c.report.failures.Count==before)return;
        foreach(string language in new[]{"ko","en","ja","zh-Hans","zh-Hant"})
        {
            PandaLocale.SetLanguage(language,false);
            states.Add(language+":font="+Signature(text.font)+",material="+Signature(text.fontSharedMaterial)+",status="+label.LastResult?.Status+",labelEnabled="+label.isActiveAndEnabled);
        }
        PandaLocale.SetLanguage(c.Language,false);c.report.failures.Add(identity+" localization restore diagnostic: "+string.Join("; ",states));
    }
    static void CheckStatePopupStore(Context c)
    {
        using(EN02DialogueChecks.BeginExpectedEvidenceLogs())
        {
            using(var host=new StatePopupHost(c))
            {
                host.BeginLegacyHighest();MeasurePopupState(c,host,"legacy-highest","5866809772339796279");
                CheckCycle(c,PopupTarget(c,host.Root,"5866809772339796279"),"actual legacy SSS highest caption");
            }
            using(var host=new StatePopupHost(c))
            {
                host.InitializePhase();var ticket=Read<TMP_Text>(host.Tutorial,"_ticketStatusText");
                host.Tutorial.RenderTutorial(true,false,Read<string>(host.Root.GetComponent<PopupStoreStartController>(),"_unavailableTicketText"));
                while(host.Tutorial.CurrentPage<host.Tutorial.PageCount-1)if(!host.Tutorial.TryNext())throw new InvalidOperationException("Actual tutorial page navigation failed.");
                MeasurePopupState(c,host,"ticket-unavailable","7439708505041253535");
                Call(host.Tutorial,"RenderAccountAdmission",true,false,string.Empty,false);MeasurePopupState(c,host,"admission-checking","7439708505041253535");
                Call(host.Tutorial,"RenderAccountAdmission",false,false,"display-status-only",false);MeasurePopupState(c,host,"admission-check-required","7439708505041253535");
                Require(c,host.Tutorial.PlayRequestCount==0&&host.Tutorial.CloseRequestCount==0,"Admission captions must not invoke start/close callbacks.");
                CheckCycle(c,ticket,"actual admission presentation");
                for(int stage=1;stage<=6;stage++)
                {
                    host.Tutorial.RenderCue("Stage",stage,1);MeasurePopupState(c,host,"stage-"+stage,"3466089070166606544");
                }
                host.Tutorial.HideAll();
                // These shared caption methods are called by the production guarded
                // branches. Inspect their exact saved display target without fabricating
                // account authority, recovery or confirmation state.
                host.Hud.BindPhaseProgressCaption(PopupStorePhasePreview.PhaseReadyCaption);
                MeasurePopupState(c,host,"shared-ready-caption","2300513");
                host.Hud.BindPhaseProgressCaption(PopupStorePhasePreview.PhaseTerminalCaption);
                MeasurePopupState(c,host,"shared-terminal-caption","2300513");
                host.StartPhase();MeasurePopupState(c,host,"score-goal","2300513");
                var exit=host.Root.GetComponent<PopupStoreExitConfirmation>();
                if(!exit.TryRequestExit()||!exit.IsVisible)throw new InvalidOperationException("Actual exit confirmation did not open.");
                // The real modal has now been shown by its normal exit presenter.
                // Deliver only the existing localization lifecycle explicitly in EditMode,
                // as with the other actual-layout checks; do not substitute its text.
                EN02SerializedLayout.SetDisplayActive(Read<GameObject>(exit,"_overlay"),true);
                MeasurePopupState(c,host,"exit-confirmation","2000033","2000043","2000063","2000083");
                foreach(var id in new[]{"2000033","2000043","2000063","2000083"})CheckPopupCycle(c,PopupTarget(c,host.Root,id),"actual exit modal "+id);
                if(!exit.TryContinue())throw new InvalidOperationException("Actual exit confirmation did not resume.");
                for(int i=0;host.Phase.Session.TotalScore<host.Phase.Session.CurrentPhase.TargetScore&&i<30;i++)host.PackAndDeliver();
                Require(c,host.Phase.Session.TotalScore>=host.Phase.Session.CurrentPhase.TargetScore,"Actual phase score goal not reached.");
                host.Clock.AdvanceTime(host.Clock.RemainingSeconds);host.Phase.RenderHud();
                Require(c,host.Phase.Session.State==PopupStorePhaseState.Clearing,"Actual goal deadline must enter Clearing.");
                MeasurePopupState(c,host,"clearing","2300513");
                host.Cleanup("first-stage deadline");
                host.Phase.RenderHud();MeasurePopupState(c,host,"passed","2300513");
                host.Clock.AdvanceTime(100);host.Phase.RenderHud();
                Require(c,host.Phase.Session.State==PopupStorePhaseState.Countdown,"Actual clear notice must enter Countdown.");
                MeasurePopupState(c,host,"next-countdown","2300513");
                // BeginPhase changes the model to Playing before the final GameStart
                // gate finishes. Complete every accepted cue sample before spending
                // the next phase's playing time; no state or gate is overwritten.
                for(int i=0;i<8&&!host.Phase.CanPlay;i++)host.Clock.AdvanceTime(100);
                host.Phase.RenderHud();
                if(!host.Phase.CanPlay||host.Phase.Session.State!=PopupStorePhaseState.Playing||!string.IsNullOrEmpty(host.Phase.PresentationCue))throw new InvalidOperationException("Actual next-stage introduction did not finish; "+host.StateDescription());
                host.Clock.AdvanceTime(host.Clock.RemainingSeconds);
                host.Cleanup("second-stage timeout");
                host.ShowResult();MeasurePopupState(c,host,"timed-out-result","1500033","1500043","1500083");
                foreach(string caption in new[]{"수령 확인 중","다시 확인","확인 필요"})
                {
                    host.Panel.SetAccountClaimCaption(caption);MeasurePopupState(c,host,"shared-claim-caption-"+Array.IndexOf(new[]{"수령 확인 중","다시 확인","확인 필요"},caption),"1500083");
                    CheckCycle(c,PopupTarget(c,host.Root,"1500083"),"actual claim caption only "+caption);
                }
                var reward=host.CloneChild(StateRewardPath).GetComponent<PopupStorePhaseRewardPresentation>();
                reward.SetDisclaimerCaption("보상 수령 완료");
                var disclaimer=Read<TMP_Text>(reward,"_disclaimerText");Open(disclaimer.transform,reward.transform);EN02SerializedLayout.SetDisplayActive(reward.gameObject,true);
                foreach(var group in disclaimer.GetComponentsInParent<CanvasGroup>(true))if(group.transform.IsChildOf(reward.transform))group.alpha=1;
                MeasurePopupState(c,host,"shared-reward-confirmed-caption","4180857530340513876");
                CheckCycle(c,disclaimer,"actual reward disclaimer caption only");
                Require(c,reward.BeginCount==0&&reward.OpenCount==0&&reward.ConfirmCount==0,"Caption-only reward check began, opened or confirmed a reward session.");
                host.AssertUnpaid();
            }
            using(var host=new StatePopupHost(c))
            {
                host.InitializePhase();host.StartPhase();
                if(!host.Phase.RequestAbandon())throw new InvalidOperationException("Actual unpaid phase abandonment rejected.");
                host.Entrance.TickEntrance(2);host.Cleanup("abandonment");
                host.ShowResult();MeasurePopupState(c,host,"abandoned-result","1500033","1500083");host.AssertUnpaid();
            }
            using(var host=new StatePopupHost(c))
            {
                host.InitializePhase();host.StartPhase();
                const string reason="JA01 disposable presentation safety check",message="POPUP_STORE_PHASE_PREVIEW_BLOCKED "+reason;
                bool playableBefore=host.Phase.CanPlay&&host.Phase.LastError==null;int observed=0;
                Application.LogCallback observe=(text,stack,type)=>{if(type==LogType.Error&&text==message)observed++;};
                UnityEngine.TestTools.LogAssert.Expect(LogType.Error,message);Application.logMessageReceived+=observe;
                try{host.Phase.FailClosed(reason);}finally{Application.logMessageReceived-=observe;}
                host.Phase.RenderHud();host.Hud.RefreshDisplay();
                MeasurePopupState(c,host,"progress-check-required","2300513");
                int failuresBeforeUnpaid=c.report.failures.Count;host.AssertUnpaid();
                bool unpaidVerified=c.report.failures.Count==failuresBeforeUnpaid;
                bool blocked=host.Phase.LastError==reason&&!host.Phase.CanPlay&&!host.Phase.CanEnter&&host.Phase.Session.State==PopupStorePhaseState.Faulted;
                var expectation=new ExpectedSafetyLogCheck{marker="JA01.CheckStatePopupStore.FailClosed",message=message,reason=reason,expectedCount=1,observedCount=observed,playableBefore=playableBefore,blockedAfter=blocked,unpaidVerified=unpaidVerified,sessionState=host.Phase.Session.State.ToString(),verified=playableBefore&&blocked&&observed==1&&unpaidVerified};
                c.report.expectedSafetyLogChecks.Add(expectation);Require(c,expectation.verified,"Exact disposable FailClosed log and actual packing/entry/reward guard verification");
            }
        }
        c.report.limitations.Add("PopupStore state coverage reuses the existing result memory host, actual saved popup/tutorial/reward Prefabs, before-activation font isolation, source-font guard and transaction/account snapshot guard. Legacy SSS is reached through real local packing/delivery. Unpaid phase captions use the current authored score-profile snapshot, real admission fixture, receipts, deadline, cleanup, exit/continue and terminal result presenters. No receipt/core-state/account authority fields are overwritten. No result confirmation, reward Begin/Open/Confirm, claim, SDK, purchase or persistent write is performed.");
        c.report.limitations.Add("Account-only ready/terminal, claim-checking/retry/required and reward-confirmed captions use the exact pure caption functions shared with unchanged guarded production callers on the same saved TMP targets. Their passive cloned overlays are exposed only for visual measurement. This establishes actual text/font/layout binding, not execution or success of server admission, recovery, account confirmation or reward receipt. The intentionally hidden secured-grade duplicate remains disabled by its authored profile and is not counted.");
    }
}
#endif
