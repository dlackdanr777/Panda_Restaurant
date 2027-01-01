#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using TMPro;
using System;
using System.Linq;
using System.Collections.Generic;

public static class PandaPageInstaller19
{
    const string Path="Tools/Panda Restaurant/R19/";
    const string Art="Assets/Prefabs/UI/UIChallenge/R19Board.png";
    [MenuItem(Path+"1 Inspect")]
    public static void Inspect(){Run(false);}
    [MenuItem(Path+"2 Bind")]
    public static void Bind(){Run(true);}
    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("R19 "+reason);
    }
    static T Only<T>(GameObject[] roots) where T:Component
    {
        var set=roots.SelectMany(o=>o.GetComponentsInChildren<T>(true)).ToArray();
        Check(set.Length==1,typeof(T).Name+" count "+set.Length);
        return set[0];
    }
    static Component Get(Component o,string key)
    {
        var field=new SerializedObject(o).FindProperty(key);
        var value=field?.objectReferenceValue;
        Component result=value is GameObject go?go.transform:value as Component;
        Check(result,o.name+" missing "+key);
        return result;
    }
    static RectTransform R(Component o,string key)=>(RectTransform)Get(o,key).transform;
    static RectTransform Scroll(Component o,string key)
    {
        var c=R(o,key);
        var s=c.GetComponentInParent<ScrollRect>(true);
        Check(s && s.content==c && s.viewport && s.vertical,"verify vertical ScrollRect for "+o.name+"."+key);
        return (RectTransform)s.transform;
    }
    static RectTransform Add(string name,Transform parent,Type type)
    {
        var o=new GameObject(name,typeof(RectTransform),typeof(CanvasRenderer),type);
        Undo.RegisterCreatedObjectUndo(o,name);
        Undo.SetTransformParent(o.transform,parent,name);
        o.layer=parent.gameObject.layer;
        var r=(RectTransform)o.transform;
        r.localScale=Vector3.one;r.localRotation=Quaternion.identity;r.localPosition=Vector3.zero;
        r.anchorMin=r.anchorMax=r.pivot=Vector2.one*.5f;
        r.sizeDelta=new Vector2(160,80);
        return r;
    }
    static void Run(bool write)
    {
        var scene=SceneManager.GetActiveScene();
        Check(scene.path=="Assets/Scenes/Stage1.unity" && !EditorApplication.isPlayingOrWillChangePlaymode &&
            !EditorApplication.isCompiling && !EditorApplication.isUpdating && !EditorSceneManager.IsPreviewScene(scene) &&
            PrefabStageUtility.GetCurrentPrefabStage()==null,"use original Stage1 Edit Mode");
        var art=AssetDatabase.LoadAssetAtPath<Sprite>(Art);
        Check(art,"missing board Sprite");
        var roots=scene.GetRootGameObjects();
        Component[] owners={Only<UIPictorialBook>(roots),Only<UIChallenge>(roots),Only<UIMainChallenge>(roots)};
        int installed=owners.Count(o=>o.GetComponent<PandaPage19>());
        Check(installed==0 || installed==3,"partial layout");
        Check(roots.Sum(o=>o.GetComponentsInChildren<PandaPaper19>(true).Length)==installed,"partial paper");
        bool bind=write && installed==0;
        if(bind)Check(!scene.isDirty,"preserve unsaved changes");
        int group=-1;
        if(bind){Undo.IncrementCurrentGroup();group=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("R19 Pages");}
        try
        {
            for(int i=0;i<3;i++)Configure(owners[i],(PandaPage19.Page)i,art,bind);
            if(bind)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                for(int i=0;i<3;i++)Configure(owners[i],(PandaPage19.Page)i,art,false);
                Undo.CollapseUndoOperations(group);
            }
        }
        catch{if(bind)Undo.RevertAllDownToGroup(group);throw;}
        finally{if(bind)Undo.IncrementCurrentGroup();}
        Debug.Log(bind?"R19 BOUND 3/3, inspect before saving":installed==3?"R19 MATCH 3/3 changed=0":"R19 READY 3/3");
    }
    static void Configure(Component o,PandaPage19.Page kind,Sprite art,bool write)
    {
        var motion=R(o,"_animeUI");
        var canvas=o.GetComponentInParent<Canvas>(true);
        Check(canvas && motion.parent is RectTransform,o.name+" canvas/motion");
        bool book=kind==PandaPage19.Page.Book, quests=kind==PandaPage19.Page.Quests;
        RectTransform[] buttons={},flags={},details={},lists={},wallets={},actions={},reward={};
        UIChallengeTab[] sources={};
        RectTransform skin=null,description=null;
        if(book)
        {
            var c=Get(o,"_uiCustomer");var g=Get(o,"_uiGachaItem");var v=Get(o,"_uiStatus");
            buttons=new[]{R(o,"_customerButton"),R(o,"_gachaItemButton"),R(o,"_statusButton")};
            flags=new[]{(RectTransform)c.transform,(RectTransform)g.transform,(RectTransform)v.transform};
            details=new[]{R(c,"_view"),R(g,"_view"),R(v,"_statusPreview")};
            lists=new[]{R(c,"_customerScrollView"),Scroll(g,"_slotParent"),Scroll(v,"_slotParent")};
            skin=R(c,"_skinView");
        }
        else
        {
            var money=new[]{R(o,"_uiMoney"),R(o,"_uiDia")};
            wallets=money.Where(t=>t.IsChildOf(motion)).ToArray();
            if(quests)
            {
                string[] keys={"_uiDaily","_uiWeekly","_uiAllTime"};
                buttons=keys.Select(k=>R(o,k+"Button")).ToArray();
                sources=keys.Select(k=>(UIChallengeTab)Get(o,k)).ToArray();
                lists=sources.Select(t=>Scroll(t,"_contentRect")).ToArray();
                flags=sources.Select(t=>R(t,"_contentRect")).ToArray();
            }
            else
            {
                description=R(o,"_description");
                actions=new[]{R(o,"_shortCutButton"),R(o,"_rewardButton")};
                reward=new[]{R(o,"_rewardValue"),R(o,"_moneyImage"),R(o,"_diaImage")};
            }
        }
        var existing=o.GetComponent<PandaPage19>();
        if(existing)
        {
            Check(existing.motion==motion && existing.page==kind && existing.paper && existing.sheet &&
                existing.sheet.parent==motion && existing.paper.rectTransform==existing.sheet && !existing.paper.raycastTarget &&
                existing.buttons.SequenceEqual(buttons) && existing.indicators.SequenceEqual(flags) &&
                existing.lists.SequenceEqual(lists) && existing.sources.SequenceEqual(sources) &&
                existing.actions.SequenceEqual(actions) && existing.reward.SequenceEqual(reward) &&
                existing.details.SequenceEqual(details) && existing.skin==skin && existing.description==description &&
                existing.close && existing.calibrated.All(c=>c.node) &&
                (book || existing.illustration) && (!quests || existing.summaryLabel),o.name+" incomplete or stale references");
            return;
        }
        var closes=motion.GetComponentsInChildren<Button>(true).Where(t=>{
            string n=t.name.ToLowerInvariant();
            return (n.Contains("exit") || n.Contains("close") || n=="back button") &&
                !(skin && t.transform.IsChildOf(skin)) && !details.Any(d=>t.transform.IsChildOf(d));
        }).ToArray();
        Check(closes.Length==1,o.name+" inspect close control, candidates "+closes.Length);
        var close=(RectTransform)closes[0].transform;
        var titles=motion.GetComponentsInChildren<RectTransform>(true).Where(t=>
            (t.name=="Title" || t.name=="Title Image" || t.name=="Title Group") &&
            !buttons.Concat(flags).Concat(details).Concat(lists).Any(d=>t.IsChildOf(d)) &&
            !t.GetComponentInParent<Button>(true) && !close.IsChildOf(t) && !buttons.Any(d=>d.IsChildOf(t))).ToArray();
        var title=titles.Length==1?titles[0]:null;
        if(!title)Debug.LogWarning("R19 "+o.name+" check title manually; keep native position");
        var nodes=buttons.Concat(details).Concat(lists).Concat(wallets).Concat(actions).Concat(reward)
            .Concat(new[]{skin,description,title,close}).Where(t=>t).Distinct().ToList();
        foreach(var n in nodes)
        {
            Check(n!=motion && n.IsChildOf(motion),o.name+" unexpected parent "+n.name);
            Check(n.rect.width>0 && n.rect.height>0 && n.localScale.x>0 && n.localScale.y>0,
                o.name+" measure authoring bounds "+n.name);
            Check(!nodes.Any(other=>other!=n && n.IsChildOf(other)),o.name+" nested roles "+n.name);
            var driver=n.parent.GetComponent<LayoutGroup>();
            Check(!driver || !driver.enabled || (n.TryGetComponent<LayoutElement>(out var el) && el.ignoreLayout),
                  o.name+" driven node "+n.name);
        }
        TMP_Text sample=quests?motion.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(t=>t.font):null;
        if(quests)Check(sample,"missing existing font");
        if(!write)return;
        var p=Undo.AddComponent<PandaPage19>(o.gameObject);
        Undo.RecordObject(p,"R19 References");
        p.canvas=canvas;p.motion=motion;p.page=kind;p.title=title;p.close=close;
        p.buttons=buttons;p.indicators=flags;p.details=details;p.lists=lists;p.skin=skin;
        p.reward=reward;p.description=description;p.actions=actions;p.wallets=wallets;p.sources=sources;
        p.authoredScale=book?(Vector2)motion.localScale:Vector2.one;
        p.restingOffset=book?R(o,"_showTargetPos").anchoredPosition:motion.anchoredPosition;
        p.sheet=Add("R19 Paper",motion,typeof(PandaPaper19));
        p.sheet.SetAsFirstSibling();
        p.paper=p.sheet.GetComponent<PandaPaper19>();
        p.paper.raycastTarget=false;p.paper.enabled=false;
        p.legacy=motion.GetComponentsInChildren<Image>(true).Where(img=>
            (img.transform==motion || img.transform.parent==motion || (quests && sources.Any(t=>R(t,"_rectTransform")==img.rectTransform))) &&
            !nodes.Any(n=>n==img.transform) && !img.GetComponent<Selectable>() && !img.GetComponent<Mask>() &&
            img.rectTransform.rect.width>480 && img.rectTransform.rect.height>310).ToArray();
        if(!book)
        {
            p.illustration=Add("R19 Mascot",p.sheet,typeof(Image));
            var image=p.illustration.GetComponent<Image>();
            image.sprite=art;image.raycastTarget=false;image.preserveAspect=true;
            p.illustration.sizeDelta=new Vector2(368,280);
            nodes.Add(p.illustration);
        }
        if(quests)
        {
            p.summary=Add("R19 Visible progress",p.sheet,typeof(TextMeshProUGUI));
            var label=p.summary.GetComponent<TextMeshProUGUI>();
            label.font=sample.font;label.fontSize=37;label.alignment=TextAlignmentOptions.Center;
            label.color=new Color32(80,47,25,255);label.raycastTarget=false;label.text="";
            p.summaryLabel=label;nodes.Add(p.summary);
        }
        p.calibrated=nodes.Select(t=>new PandaPage19.Shape{node=t,natural=t.rect.size,scale=t.localScale}).ToArray();
        EditorUtility.SetDirty(p);
        EditorUtility.SetDirty(p.paper);
    }
}
#endif
