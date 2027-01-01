#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Authoring only. Neither menu opens, saves or closes any scene.
public static class PandaDetailInstaller17
{
    const string Stage = "Assets/Scenes/Stage1.unity";
    const string RoomPath = "Assets/Prefabs/UI/UIRestaurantAdmin/R17Room.png";
    const string SurfaceName = "R17 Detail Surface";
    const string RoomName = "R17 Room";
    const string Action = "Bind R17 detail layouts";

    [MenuItem("Tools/Panda Restaurant/R17/Validate bindings")]
    public static void Validate()
    {
        var plans = Inspect();
        Debug.Log(plans[0].installed ? "R17 VALIDATE MATCH 3/3" : "R17 VALIDATE READY 3/3 (not bound)");
    }

    [MenuItem("Tools/Panda Restaurant/R17/Bind details")]
    public static void Bind()
    {
        var plans = Inspect();
        if (plans[0].installed)
        {
            Debug.Log("R17 BIND MATCH 3/3 changed=0");
            return;
        }

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(Action);
        try
        {
            foreach (var plan in plans) plan.Install();
            Require(Inspect()[0].installed, "Post-bind verification failed");
            Undo.CollapseUndoOperations(group);
        }
        catch
        {
            Undo.RevertAllDownToGroup(group);
            throw;
        }
        finally { Undo.IncrementCurrentGroup(); }
        Debug.Log("R17 BIND MATCH 3/3 changed=3. Inspect the unsaved Stage1 changes before saving.");
    }

    static Plan[] Inspect()
    {
        var scene = SceneManager.GetActiveScene();
        Require(!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling &&
                !EditorApplication.isUpdating && PrefabStageUtility.GetCurrentPrefabStage() == null &&
                scene.IsValid() && scene.isLoaded && scene.path == Stage &&
                !EditorSceneManager.IsPreviewScene(scene), "Open the original Stage1 in Edit Mode");
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(RoomPath);
        Require(sprite != null, "Expected a Sprite at " + RoomPath);
        var roots = scene.GetRootGameObjects();
        var admin = Unique<UIRestaurantAdmin>(roots);
        var plans = new[] {
            new Plan(Unique<UIFurniture>(roots), 0, sprite, admin),
            new Plan(Unique<UIKitchen>(roots), 1, sprite, admin),
            new Plan(Unique<UIStaff>(roots), 2, null, admin)
        };
        int expected = plans[0].installed ? 3 : 0;
        Require(plans[0].installed == plans[1].installed && plans[1].installed == plans[2].installed,
            "Partial installation. Inspect the three details before proceeding");
        int surfaces = 0, layouts = 0;
        foreach (var root in roots)
        {
            surfaces += root.GetComponentsInChildren<PandaDetailSurface17>(true).Length;
            layouts += root.GetComponentsInChildren<PandaDetailLayout17>(true).Length;
        }
        Require(surfaces == expected && layouts == expected, "Unexpected or detached R17 components");
        return plans;
    }

    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException("R17: " + message);
    }

    static T Unique<T>(GameObject[] roots) where T : Component
    {
        T result = null;
        foreach (var root in roots)
        foreach (var candidate in root.GetComponentsInChildren<T>(true))
        {
            Require(result == null, "Multiple " + typeof(T).Name + " owners");
            result = candidate;
        }
        Require(result != null, "Missing " + typeof(T).Name);
        return result;
    }

    static T Only<T>(Transform node) where T : Component
    {
        var all = node.GetComponents<T>();
        Require(all.Length == 1, node.name + " requires one " + typeof(T).Name);
        return all[0];
    }

    // Direct descendants only. In particular, Staff Skin has its own preview and two more arrows.
    static RectTransform Child(Transform parent, string name, bool optional = false)
    {
        RectTransform result = null;
        for (int i = 0; i < parent.childCount; ++i)
        {
            var t = parent.GetChild(i);
            if (t.name.Trim() != name) continue;
            Require(result == null && t is RectTransform, "Ambiguous or non-UI " + parent.name + "/" + name);
            result = (RectTransform)t;
        }
        Require(optional || result != null, "Missing " + parent.name + "/" + name);
        return result;
    }

    static RectTransform Ref(SerializedObject host, string key, Transform parent)
    {
        var source = host.FindProperty(key)?.objectReferenceValue;
        var t = source is GameObject go ? go.transform : (source as Component)?.transform;
        Require(t is RectTransform && t.parent == parent, host.targetObject.name + " invalid " + key);
        return (RectTransform)t;
    }

    static RectTransform AddGraphic(Transform parent, string name)
    {
        var child = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
        Undo.RegisterCreatedObjectUndo(child, Action);
        Undo.SetTransformParent(child.transform, parent, Action);
        var r = (RectTransform)child.transform;
        Undo.RegisterCompleteObjectUndo(new Object[] { child, r }, Action);
        child.layer = parent.gameObject.layer;
        r.localRotation = Quaternion.identity;
        r.localScale = Vector3.one;
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.pivot = Vector2.one * .5f;
        r.sizeDelta = Vector2.zero;
        r.anchoredPosition3D = Vector3.zero;
        return r;
    }

    sealed class Plan
    {
        public readonly bool installed;
        readonly Component owner;
        readonly int kind;
        readonly Sprite sprite;
        readonly Canvas canvas;
        readonly Image legacyBackground;
        readonly RectTransform blocker;
        readonly RectTransform[] balances;
        readonly RectTransform frame, background, preview, selected, effects, setInfo, unlock, buttons;
        readonly RectTransform category, left, right, skin, attribute;
        readonly TMPro.TMP_Text[] labels = new TMPro.TMP_Text[2];
        readonly RectTransform[] titles = new RectTransform[2], backs = new RectTransform[2], exits = new RectTransform[2];
        readonly ScrollRect scroll;
        readonly GridLayoutGroup grid;
        readonly ContentSizeFitter fitter;

        public Plan(Component view, int index, Sprite roomSprite, UIRestaurantAdmin admin)
        {
            owner = view;
            kind = index;
            sprite = roomSprite;
            canvas = Only<Canvas>(owner.transform);
            using var so = new SerializedObject(owner);
            frame = Ref(so, "_animeUI", owner.transform);
            Require(frame == Child(owner.transform, "Main") && !PrefabUtility.IsPartOfPrefabInstance(frame) &&
                    frame.localScale.x > 0 && Mathf.Approximately(frame.localScale.x, frame.localScale.y),
                    owner.name + " unexpected Main or scale");
            background = Ref(so, "_backgroundImage", frame);
            Require(background == Child(frame, "Background Image"), owner.name + " background mismatch");
            legacyBackground = Only<Image>(background);
            blocker = Child(frame, "Dont Touch Area");
            Require(so.FindProperty("_uiRestaurantAdmin")?.objectReferenceValue == admin,
                owner.name + " mismatched shop owner");
            var fade = Child(admin.transform, "Fade Group");
            balances = new[] { Child(fade, "Score UI"), Child(fade, "Money UI"),
                Child(fade, "Dia UI"), Child(fade, "SkinToken UI") };
            foreach (var balance in balances)
                Require(balance.rect.width > 0 && balance.rect.height > 0 &&
                        balance.anchorMin == Vector2.one && balance.anchorMax == Vector2.one, "Invalid " + balance.name + " bounds");
            left = Ref(so, "_leftArrowButton", frame);
            right = Ref(so, "_rightArrowButton", frame);
            category = Ref(so, kind == 1 ? "_typeText1" : "_typeText", frame);
            Require(left == Child(frame, "Left Arrow Button") && right == Child(frame, "Right Arrow Button") &&
                    category == Child(frame, "Type Text") && background.GetSiblingIndex() <
                    Mathf.Min(left.GetSiblingIndex(), right.GetSiblingIndex()), owner.name + " control mismatch");

            preview = Ref(so, kind == 0 ? "_uiFurniturePreview" :
                kind == 1 ? "_uikitchenPreview" : "_uiStaffPreview", frame);
            selected = Child(preview, kind == 0 ? "Select Staff Background" : "Select Slot Background");
            effects = Child(preview, "Effect Group");
            buttons = Child(preview, "Buttons");
            if (kind == 2) skin = Ref(so, "_showSkinButton", frame);
            else
            {
                attribute = Child(kind == 0 ? preview : selected, "UI Food Type");
                setInfo = Child(preview, "Set Group");
                unlock = Child(preview, "Unlock Group");
            }
            for (int i = 0; i < 2; i++)
            {
                var group = Ref(so, i == 0 ? "_normalObject" : "_vipObject", frame);
                Require(group == Child(frame, i == 0 ? "Normal Object" : "Vip Object"), owner.name + " header mismatch");
                titles[i] = Child(group, "Title Text");
                labels[i] = Only<TMPro.TMP_Text>(titles[i]);
                backs[i] = Child(group, "Back Button");
                exits[i] = Child(group, "Exit Button");
            }

            scroll = Only<ScrollRect>(Child(frame, "Scroll View"));
            Require(scroll.viewport != null && scroll.viewport.parent == scroll.transform && scroll.content != null &&
                    scroll.content == Ref(so, "_slotParnet", scroll.viewport), owner.name + " ScrollRect mismatch");
            grid = Only<GridLayoutGroup>(scroll.content);
            fitter = Only<ContentSizeFitter>(scroll.content);
            var surface = Child(frame, SurfaceName, true);
            installed = surface != null;
            if (!installed) return;
            Require(surface.GetSiblingIndex() == background.GetSiblingIndex() + 1 &&
                    surface.childCount == (kind == 2 ? 0 : 1) && surface.gameObject.activeSelf,
                owner.name + " unexpected R17 surface order, state or children");
            Only<CanvasRenderer>(surface);
            var graphic = Only<PandaDetailSurface17>(surface);
            var layout = Only<PandaDetailLayout17>(surface);
            Require(layout.enabled && !graphic.enabled && !graphic.raycastTarget, owner.name + " invalid surface state");
            Image room = null;
            if (kind != 2)
            {
                var picture = Child(surface, RoomName);
                Only<CanvasRenderer>(picture);
                room = Only<Image>(picture);
                Require(!room.enabled && !room.raycastTarget && room.preserveAspect && room.sprite == sprite &&
                        picture.gameObject.activeSelf, owner.name + " invalid room");
            }
            Wire(layout, graphic, room, true);
        }

        public void Install()
        {
            var surface = AddGraphic(frame, SurfaceName);
            Undo.SetSiblingIndex(surface, background.GetSiblingIndex() + 1, Action);
            var graphic = Undo.AddComponent<PandaDetailSurface17>(surface.gameObject);
            Undo.RegisterCompleteObjectUndo(graphic, Action);
            graphic.enabled = graphic.raycastTarget = false;
            Image room = null;
            if (kind != 2)
            {
                var picture = AddGraphic(surface, RoomName);
                room = Undo.AddComponent<Image>(picture.gameObject);
                Undo.RegisterCompleteObjectUndo(room, Action);
                room.enabled = room.raycastTarget = false;
                room.preserveAspect = true;
                room.sprite = sprite;
            }
            var layout = Undo.AddComponent<PandaDetailLayout17>(surface.gameObject);
            Undo.RegisterCompleteObjectUndo(layout, Action);
            Wire(layout, graphic, room, false);
            EditorUtility.SetDirty(layout);
        }

        // One reference list for both the read-only comparison and writes to a newly added component.
        void Wire(PandaDetailLayout17 l, PandaDetailSurface17 surface, Image room, bool check)
        {
            void Link<T>(ref T target, T value, string field) where T : Object
            {
                if (check) Require(target == value, owner.name + " mismatched " + field);
                else target = value;
            }
            void Group(ref RectTransform[] target, RectTransform[] value, string field)
            {
                if (!check) { target = value; return; }
                Require(target != null && target.Length == value.Length, owner.name + " mismatched " + field);
                for (int i = 0; i < value.Length; i++)
                    Require(target[i] == value[i], owner.name + " mismatched " + field + "[" + i + "]");
            }

            if (check)
                Require(l.kind == kind && Mathf.Approximately(l.restScale, frame.localScale.x), owner.name + " kind or rest scale changed");
            else
            {
                l.kind = kind;
                l.restScale = frame.localScale.x;
            }
            Link(ref l.ownerCanvas, canvas, nameof(l.ownerCanvas));
            Link(ref l.furniture, owner as UIFurniture, nameof(l.furniture));
            Link(ref l.kitchen, owner as UIKitchen, nameof(l.kitchen));
            Link(ref l.staff, owner as UIStaff, nameof(l.staff));
            Link(ref l.frame, frame, nameof(l.frame));
            Link(ref l.legacyBackground, legacyBackground, nameof(l.legacyBackground));
            Link(ref l.blocker, blocker, nameof(l.blocker));
            Group(ref l.balances, balances, nameof(l.balances));
            Link(ref l.preview, preview, nameof(l.preview));
            Link(ref l.selected, selected, nameof(l.selected));
            Link(ref l.effects, effects, nameof(l.effects));
            Link(ref l.setInfo, setInfo, nameof(l.setInfo));
            Link(ref l.unlock, unlock, nameof(l.unlock));
            Link(ref l.buttons, buttons, nameof(l.buttons));
            Link(ref l.attribute, attribute, nameof(l.attribute));
            Link(ref l.category, category, nameof(l.category));
            Link(ref l.left, left, nameof(l.left));
            Link(ref l.right, right, nameof(l.right));
            Link(ref l.skin, skin, nameof(l.skin));
            if (check)
                Require(l.headingLabels != null && l.headingLabels.Length == 2 &&
                    l.headingLabels[0] == labels[0] && l.headingLabels[1] == labels[1], "Title labels changed");
            else l.headingLabels = labels;
            Group(ref l.titles, titles, nameof(l.titles));
            Group(ref l.backs, backs, nameof(l.backs));
            Group(ref l.exits, exits, nameof(l.exits));
            Link(ref l.scroll, scroll, nameof(l.scroll));
            Link(ref l.grid, grid, nameof(l.grid));
            Link(ref l.fitter, fitter, nameof(l.fitter));
            Link(ref l.surface, surface, nameof(l.surface));
            Link(ref l.room, room, nameof(l.room));
        }
    }
}
#endif
