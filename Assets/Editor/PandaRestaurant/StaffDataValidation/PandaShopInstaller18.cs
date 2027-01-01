#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using System;
using System.Linq;

public static class PandaShopInstaller18
{
    const string Menu="Tools/Panda Restaurant/R18/";
    [MenuItem(Menu+"1 Validate")]
    public static void Validate(){Run(false);}
    [MenuItem(Menu+"2 Bind")]
    public static void Bind(){Run(true);}
    static void Need(bool ok,string why){if(!ok)throw new InvalidOperationException("R18 "+why);}
    static RectTransform Child(Transform t,string key)
    {
        RectTransform found=null;
        foreach(Transform node in t)
        {
            if(node.name.Trim()!=key)continue;
            Need(!found && node is RectTransform,"duplicate or invalid "+key);
            found=(RectTransform)node;
        }
        Need(found,t.name+" missing "+key);
        return found;
    }
    static void Run(bool apply)
    {
        Scene scene=SceneManager.GetActiveScene();
        Need(!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling &&
             !EditorApplication.isUpdating && scene.path=="Assets/Scenes/Stage1.unity" &&
             !EditorSceneManager.IsPreviewScene(scene) && PrefabStageUtility.GetCurrentPrefabStage()==null,"Stage1 Edit Mode only");
        var roots=scene.GetRootGameObjects();
        var shop=roots.SelectMany(o=>o.GetComponentsInChildren<UIRestaurantAdmin>(true)).Single();
        var root=(RectTransform)shop.transform;
        var host=root.GetComponent<Canvas>();
        var main=Child(root,"Main");
        var fade=Child(root,"Fade Group");
        var pages=Child(main,"Tab");
        Need(host && pages.childCount==4 && Mathf.Abs(main.localScale.x-.9f)<.002f &&
            Mathf.Abs(main.localScale.y-.9f)<.002f,"unexpected Canvas, Main scale or tab count");
        var tabs=new[]{"Furniture Tab","Kitchen Tab","Recipe Tab","Staff Tab"}.Select(n=>Child(pages,n)).ToArray();
        var groups=new[]{"Buttons","VIP Buttons"}.Select(n=>Child(main,n)).ToArray();
        var buttons=groups.SelectMany(p=>new[]{"Furniture Button","Kichen Button","Recipe Button","Staff Button"}.Select(n=>Child(p,n))).ToArray();
        var exits=new[]{Child(main,"Exit Button"),Child(main,"Exit Button (1)")};
        var bar=new[]{"Score UI","Money UI","Dia UI","SkinToken UI"}.Select(n=>Child(fade,n)).ToArray();
        Need(bar.All(r=>r.anchorMin==Vector2.one && r.anchorMax==Vector2.one),"wallet anchor");
        var floor=Child(main,"Floor Button Group");
        var captions=tabs.Select(t=>Child(t,"Title Text")).ToArray();
        var scrolls=tabs.Select(t=>Child(t,"Scroll View")).ToArray();
        var grids=scrolls.Select(s=>Child(Child(s,"Viewport"),"Content").GetComponent<GridLayoutGroup>()).ToArray();
        Need(grids.All(g=>g && g.cellSize.x>0 && g.cellSize.y>0 && g.GetComponent<ContentSizeFitter>()),"grid or fitter mismatch");
        var old=tabs.Select(t=>t.GetComponent<Image>()).ToArray();
        var preview=Child(tabs[2],"UI Recipe Preview");
        var title=Child(tabs[2],"Title");
        var desc=Child(preview,"Description Group");
        var actions=new[]{"Score Button","Buy Button","NotEnough Money Button","Total Sell Image","Need Item Image","MiniGame Button"}.Select(n=>Child(preview,n)).ToArray();
        var layout=roots.SelectMany(o=>o.GetComponentsInChildren<PandaShopLayout18>(true)).SingleOrDefault();
        var surface=roots.SelectMany(o=>o.GetComponentsInChildren<PandaShopSurface18>(true)).SingleOrDefault();
        if(layout || surface)
        {
            Need(layout && surface && layout.transform==main && surface.transform.parent==fade &&
                !surface.raycastTarget && surface.transform.GetSiblingIndex()<bar.Min(r=>r.GetSiblingIndex()) &&
                layout.owner==host && layout.surface==surface && layout.root==root && layout.pages==pages &&
                layout.tabs.SequenceEqual(tabs) && layout.groups.SequenceEqual(groups) && layout.buttons.SequenceEqual(buttons) &&
                layout.scrolls.SequenceEqual(scrolls) && layout.grids.SequenceEqual(grids) && layout.oldPanels.SequenceEqual(old) &&
                layout.preview==preview && layout.recipeTitle==title && layout.description==desc && layout.actions.SequenceEqual(actions) &&
                layout.floor==floor && layout.exits.SequenceEqual(exits) && layout.balances.SequenceEqual(bar) &&
                layout.captions.SequenceEqual(captions),"partial or stale binding");
            Debug.Log("R18 MATCH 4/4 changed=0");
            return;
        }
        Need(!fade.Find("R18 Paper"),"name in use");
        if(!apply){Debug.Log("R18 READY 4/4");return;}
        Need(!scene.isDirty,"existing unsaved changes");
        Undo.IncrementCurrentGroup();
        int group=Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("R18 Shop");
        try
        {
            var go=new GameObject("R18 Paper",typeof(RectTransform),typeof(CanvasRenderer),typeof(PandaShopSurface18));
            Undo.RegisterCreatedObjectUndo(go,"R18 Paper");
            Undo.SetTransformParent(go.transform,fade,"R18 Paper");
            go.layer=fade.gameObject.layer;
            go.transform.localRotation=Quaternion.identity;
            go.transform.localPosition=Vector3.zero;
            go.transform.SetSiblingIndex(bar.Min(r=>r.GetSiblingIndex()));
            surface=go.GetComponent<PandaShopSurface18>();
            surface.raycastTarget=false;
            surface.enabled=false;
            layout=Undo.AddComponent<PandaShopLayout18>(main.gameObject);
            Undo.RecordObject(layout,"R18 Bind");
            layout.owner=host;layout.surface=surface;layout.root=root;layout.pages=pages;
            layout.groups=groups;layout.tabs=tabs;layout.exits=exits;layout.buttons=buttons;
            layout.scrolls=scrolls;layout.grids=grids;layout.oldPanels=old;
            layout.preview=preview;layout.recipeTitle=title;layout.description=desc;
            layout.actions=actions;layout.floor=floor;layout.balances=bar;layout.captions=captions;
            EditorUtility.SetDirty(layout);
            EditorUtility.SetDirty(surface);
            EditorSceneManager.MarkSceneDirty(scene);
            Run(false);
            Undo.CollapseUndoOperations(group);
            Debug.Log("R18 BOUND. Inspect Stage1 before saving.");
        }
        catch{Undo.RevertAllDownToGroup(group);throw;}
        finally{Undo.IncrementCurrentGroup();}
    }
}
#endif
