#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PandaRestaurant.Editor.QAMachine;

// Manual authoring only. Never opens or closes scenes, never starts Play.
public static class PandaFinish20
{
    const string PathName = "Assets/Scenes/Stage1.unity";
    static void Need(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("R20 STOP: " + message);
    }

    static void CheckScene(Scene s, bool clean)
    {
        Need(!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling &&
             !EditorApplication.isUpdating && PrefabStageUtility.GetCurrentPrefabStage() == null &&
             s.IsValid() && s.isLoaded && s == SceneManager.GetActiveScene() && s.path == PathName &&
             !EditorSceneManager.IsPreviewScene(s), "Open Stage1 in Edit Mode.");
        Need(!clean || !s.isDirty, "Unresolved scene edits. Inspect them first.");
    }

    static T[] All<T>(Scene s) where T : Component =>
        s.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();

    static void CheckSaved<T>(Scene s, int expected) where T : MonoBehaviour
    {
        var objects = All<T>(s);
        Need(objects.Length == expected, typeof(T).Name + " instance count");
        var script = MonoScript.FromMonoBehaviour(objects[0]);
        string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(script));
        Need(guid.Length == 32, typeof(T).Name + " GUID missing");
        int count = File.ReadLines(PathName).Count(line => line.Contains("m_Script:") && line.Contains(guid));
        Need(count == expected, typeof(T).Name + " on disk " + count + "/" + expected +
            ". Inspect scene serialization or prefab references. Do not edit YAML.");
    }

    static void Bind(Scene s, Action bind, Action validate, string name)
    {
        CheckScene(s, true);
        Debug.Log("R20 Begin " + name);
        validate();
        bind();
        validate();
        CheckScene(s, false);
        if (s.isDirty)
        {
            Need(EditorSceneManager.SaveScene(s), name + " save failed");
            Debug.Log(name + " Stage1 saved");
        }
        CheckScene(s, true);
        validate();
        bind();
        CheckScene(s, true);
    }

    [MenuItem("Tools/Panda Restaurant/R20/Bind and save Stage1")]
    public static void Run()
    {
        var s = SceneManager.GetActiveScene();
        CheckScene(s, true);
        var slot = typeof(PandaFinish20).Assembly.GetType("PandaBookFoilInstaller");
        Need(slot != null && typeof(UIPictorialBookGachaItemSlot).GetField("_bookOneSprite",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance) != null,
            "Install the slot source patch and Book FX Editor tool first.");
        Bind(s, PandaDetailInstaller17.Bind, PandaDetailInstaller17.Validate, "R17");
        Bind(s, PandaShopInstaller18.Bind, PandaShopInstaller18.Validate, "R18");
        Bind(s, PandaPageInstaller19.Bind, PandaPageInstaller19.Inspect, "R19");
        CheckScene(s, true);
        Bind(s, ()=>Table(true), ()=>{ if(All<PandaTablePreview20>(s).Length>0)Table(false); }, "Table preview");
        Slot("Prepare");
        Slot("Apply");
        Verify();
    }

    // Invoked once per idle poll of the existing PerformanceVerification runner.
    const string Inbox = "Temp/Panda202Live/";
    static readonly string Session = Guid.NewGuid().ToString("N");
    [Serializable] sealed class Request
    {
        public string id, session, action, language;
        public long expires;
        public int width, height;
    }
    internal static string Config(string id) => Inbox + id + ".json";
    internal static bool Live(string id) => !string.IsNullOrEmpty(id) && File.Exists(Config(id));
    internal static string Poll(out string run)
    {
        run = null;
        const string path = Inbox + "request.json";
        if (!File.Exists(path) || Application.isBatchMode || EditorApplication.isUpdating ||
            EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return null;
        var q = JsonUtility.FromJson<Request>(File.ReadAllText(path));
        Need(q != null && Guid.TryParseExact(q.id,"N",out _),"Bad request ID");
        string dest = Config(q.id);
        File.Move(path, dest);
        string receipt = dest+".reply";
        try
        {
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            Need(q.expires >= now && q.expires <= now+90,"Expired request");
            if(q.action=="probe")
            {
                File.WriteAllText(receipt,Session+"|"+System.Diagnostics.Process.GetCurrentProcess().Id+"|"+Application.dataPath);
                return null;
            }
            Need(q.session==Session,"Editor session changed");
            Need(!EditorUtility.scriptCompilationFailed && !EditorApplication.isPaused &&
                !BuildPipeline.isBuildingPlayer && PrefabStageUtility.GetCurrentPrefabStage()==null &&
                !File.Exists("Temp/PopupStoreVerification/request.txt") &&
                !File.Exists("Temp/LifecycleVerification/request.txt") &&
                !File.Exists("Temp/PerformanceVerification/request.txt"),"Editor busy or conflicting queue");
            var check=typeof(UnityEditor.TestTools.TestRunner.Api.TestRunnerApi).GetMethod("IsRunActive",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            Need(check!=null && !(bool)check.Invoke(null,null),"Test Runner busy or unknown");
            Need(SceneManager.sceneCount==1 && !SceneManager.GetActiveScene().isDirty,"Keep unsaved scenes");
            var prior=SceneManager.GetActiveScene().path;
            Need(prior.StartsWith("Assets/") && File.Exists(prior),"Save or preserve untitled scene");
            Need(!CustomerPartyManualPlayBootstrap.Lifecycle && !CustomerPartyManualPlayBootstrap.Performance &&
                !SessionState.GetBool(CustomerPartyManualPlayBootstrap.SessionKey,false),"Other QA active");
            if (q.action=="bind")
            {
                try
                {
                    if(prior!=PathName) EditorSceneManager.OpenScene(PathName, OpenSceneMode.Single);
                    CheckScene(SceneManager.GetActiveScene(),true);
                    PandaDetailInstaller17.Validate();
                    PandaShopInstaller18.Validate();
                    PandaPageInstaller19.Inspect();
                    Run();
                    CheckScene(SceneManager.GetActiveScene(),true);
                    Need(SceneManager.sceneCount==1,"Scene setup changed");
                    EditorSceneManager.OpenScene(PathName,OpenSceneMode.Single);
                    Verify();
                }
                finally
                {
                    var stage=SceneManager.GetActiveScene();
                    if(prior!=PathName && stage.path==PathName && SceneManager.sceneCount==1 &&
                        !stage.isDirty && !EditorApplication.isPlayingOrWillChangePlaymode)
                        EditorSceneManager.OpenScene(prior,OpenSceneMode.Single);
                }
                Need(SceneManager.GetActiveScene().path==prior && !SceneManager.GetActiveScene().isDirty,"Check restored scene");
                File.WriteAllText(receipt,"REOPEN_VERIFIED");
                return null;
            }
            Need(q.action=="album-core-after" || q.action=="album-views-after","Unsupported mode");
            Need(q.width>0 && q.height>0 && q.width<=4096 && q.height<=4096,"Dimensions");
            Need(CustomerPartyStage1Preview.CanStart(out var reason),reason);
            run=q.id;
            File.WriteAllText(receipt,"ACCEPTED");
            return q.action;
        }
        catch(Exception e)
        {
            File.WriteAllText(receipt,"ERROR "+e);
            Debug.LogException(e);
            return null;
        }
    }

    // Observe existing active UI only at capture boundaries.
    internal static bool Drawn(string id)
    {
        bool Visible(UnityEngine.UI.Graphic g) => g && g.isActiveAndEnabled && g.canvas &&
            g.canvas.isActiveAndEnabled && !g.canvasRenderer.cull &&
            g.canvasRenderer.GetInheritedAlpha()>.01f && g.rectTransform.rect.width>1 &&
            g.rectTransform.rect.height>1;
        int kind=id=="P_UIFurniture"?0:id=="P_UIKitchen"?1:id=="P_UIStaff"?2:-1;
        if(kind>=0) return Resources.FindObjectsOfTypeAll<PandaDetailLayout17>()
            .Any(l=>l.isActiveAndEnabled && l.kind==kind && Visible(l.surface));
        if(id.StartsWith("P_Shop_",StringComparison.Ordinal))
            return Resources.FindObjectsOfTypeAll<PandaShopLayout18>()
                .Any(l=>l.isActiveAndEnabled && Visible(l.surface));
        PandaPage19.Page page;
        if(id.StartsWith("P_UIPictorialBook_",StringComparison.Ordinal)) page=PandaPage19.Page.Book;
        else if(id.StartsWith("P_UIChallenge_",StringComparison.Ordinal)) page=PandaPage19.Page.Quests;
        else if(id=="P_UIMainChallenge") page=PandaPage19.Page.MainQuest;
        else return true;
        return Resources.FindObjectsOfTypeAll<PandaPage19>()
            .Any(l=>l.isActiveAndEnabled && l.page==page && Visible(l.paper));
    }

    static void Table(bool write)
    {
        var scene=SceneManager.GetActiveScene();
        var l=All<PandaDetailLayout17>(scene).Single(a=>a.kind==0);
        var preview=l.furniture.GetComponentInChildren<UIFurniturePreview>(true);
        Need(preview && preview.transform==l.preview,"check furniture preview");
        var group=new SerializedObject(preview).FindProperty("_selectGroup").objectReferenceValue as UIImageAndText;
        Need(group && group.Image && group.Image.transform.IsChildOf(l.preview) && l.room && l.room.sprite,"check table image");
        var target=l.room.gameObject;
        var c=target.GetComponent<PandaTablePreview20>();
        if(!c && write)
        {
            Need(target.transform.childCount==0,"inspect existing room children");
            Undo.IncrementCurrentGroup();
            int undo=Undo.GetCurrentGroup();
            try
            {
                c=Undo.AddComponent<PandaTablePreview20>(target);
                Undo.RecordObject(c,"Table preview");
                c.layout=l;c.icon=group.Image;c.parts=new UnityEngine.UI.Image[5];
                string[] labels={"Table","Left chair","Right chair","Left arm","Right arm"};
                for(int i=0;i<5;i++)
                {
                    var go=new GameObject("R20 "+labels[i],typeof(RectTransform),typeof(CanvasRenderer),typeof(UnityEngine.UI.Image));
                    Undo.RegisterCreatedObjectUndo(go,"Table part");
                    Undo.SetTransformParent(go.transform,target.transform,"Table preview");
                    go.layer=target.layer;
                    var r=(RectTransform)go.transform;
                    r.localRotation=Quaternion.identity;r.localScale=Vector3.one;r.localPosition=Vector3.zero;
                    r.anchorMin=r.anchorMax=new Vector2(.5f,.5f);r.pivot=new Vector2(.5f,0);
                    var p=go.GetComponent<UnityEngine.UI.Image>();
                    p.enabled=false;p.raycastTarget=false;c.parts[i]=p;
                }
                EditorUtility.SetDirty(c);
                EditorSceneManager.MarkSceneDirty(scene);
                Table(false);
                Undo.CollapseUndoOperations(undo);
            }
            catch{Undo.RevertAllDownToGroup(undo);throw;}
            return;
        }
        Need(c && c.enabled && c.layout==l && c.icon==group.Image && c.parts!=null && c.parts.Length==5 &&
            c.parts.Distinct().Count()==5 && c.parts.All(i=>i && !i.enabled && !i.raycastTarget && i.transform.parent==target.transform),"verify table parts");
    }
    static void Slot(string action)
    {
        var type = typeof(PandaFinish20).Assembly.GetType("PandaBookFoilInstaller");
        var m = type?.GetMethod(action, System.Reflection.BindingFlags.Static |
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        Need(m != null && m.GetParameters().Length == 0, "Missing Book FX method: " + action);
        m.Invoke(null, null);
    }

    [MenuItem("Tools/Panda Restaurant/R20/Verify saved Stage1")]
    public static void Verify()
    {
        var s = SceneManager.GetActiveScene();
        CheckScene(s, true);
        PandaDetailInstaller17.Validate();
        PandaShopInstaller18.Validate();
        PandaPageInstaller19.Inspect();
        CheckSaved<PandaPage19>(s, 3);
        CheckSaved<PandaPaper19>(s, 3);
        Need(All<PandaPage19>(s).All(p => p.enabled), "R19 layout disabled");
        CheckSaved<PandaDetailLayout17>(s, 3);
        CheckSaved<PandaDetailSurface17>(s, 3);
        CheckSaved<PandaShopLayout18>(s, 1);
        CheckSaved<PandaShopSurface18>(s, 1);
        Need(All<PandaShopLayout18>(s)[0].enabled, "R18 layout disabled");
        Table(false);
        CheckSaved<PandaTablePreview20>(s,1);
        Slot("Verify");
        CheckScene(s, true);
        Debug.Log("R20 SAVED_BINDINGS_OK. Play and visual verification still required.");
    }
}
#endif
