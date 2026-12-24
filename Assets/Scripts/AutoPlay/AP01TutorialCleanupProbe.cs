#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

// QA-only guarded access to the existing tutorial pointer callbacks.
internal static class AP01TutorialCleanupProbe
{
    private const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
    private static bool Owned(AP01QaPlayerContract c) => c != null &&
        c.ReadMemory(c.Owner, c.Config.RunId, c.Profile, "stage1_bridge_owner", out var marker)
            == AP01QaPlayerContract.Decision.Allowed && marker.Length == 1 && marker[0] == 1;
    private static ObjectPoolManager Pool() =>
        typeof(ObjectPoolManager).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) as ObjectPoolManager;
    internal static int ActiveCount(bool garbage)
    {
        var manager = Pool();
        return manager == null ? -1 : (garbage ? manager.GetEnabledGarbagePool().Count : manager.GetEnabledCoinPool().Count);
    }

    internal static bool GuideMatches(UITutorial view, string name)
    {
        var hole = typeof(UITutorial).GetField("_customHole", F)?.GetValue(view) as HoleClickHandler;
        var target = hole == null ? null : typeof(HoleClickHandler).GetField("_targetName", F)?.GetValue(hole) as string;
        return view != null && hole != null && hole.gameObject.activeInHierarchy && hole.Interactable && target == name;
    }

    private static bool Invoke(AP01QaPlayerContract c, FirstTutorial owner, UITutorial view,
        PointerDownSpriteRenderer p, object expected, string method, out string reason)
    {
        reason = null;
        try
        {
            if (!Owned(c) || owner == null || view == null || p == null || !owner.isActiveAndEnabled ||
                !view.isActiveAndEnabled || !p.isActiveAndEnabled || !p.gameObject.activeInHierarchy ||
                owner.gameObject.scene != view.gameObject.scene || (expected is TableFurniture && p.gameObject.scene != owner.gameObject.scene) ||
                !UserInfo.IsTutorialStart || !GuideMatches(view, p.gameObject.name) ||
                !ReferenceEquals(typeof(FirstTutorial).GetField("_uiTutorial", F)?.GetValue(owner), view))
                throw new InvalidOperationException("Pointer, guide or owned session is unavailable.");
            var callback = typeof(PointerDown).GetField("_onPointerClickHandler", F)?.GetValue(p) as Action;
            var calls = callback?.GetInvocationList();
            if (calls == null || calls.Length != 1 || !ReferenceEquals(calls[0].Target, expected) || calls[0].Method.Name != method)
                throw new InvalidOperationException("Pointer callback is missing, ambiguous or bound to another owner.");
            if (!Owned(c)) throw new InvalidOperationException("Session ownership changed before input.");
            p.OnPointerDown(null);
            return true;
        }
        catch (Exception e) { reason = e.GetType().Name + ": " + e.Message; return false; }
    }

    internal static bool TryTable(AP01QaPlayerContract c, FirstTutorial owner, UITutorial view, TableData table, out string reason)
    {
        reason = null;
        var furniture = table?.TableFurniture;
        var target = typeof(FirstTutorial).GetField("_table1", F)?.GetValue(owner) as TableFurniture;
        var pointer = furniture == null ? null : typeof(TableFurniture).GetField("_pointerDownSpriteRenderer", F)?.GetValue(furniture) as PointerDownSpriteRenderer;
        if (furniture == null || !ReferenceEquals(furniture, target) || !furniture.CanClean || table.TableState != ETableState.NeedCleaning ||
            typeof(FirstTutorial).GetField("_tableTouchedHandler", F)?.GetValue(owner) == null)
        { reason = "The actual tutorial table or its cleaning callback is not ready."; return false; }
        if (!Invoke(c, owner, view, pointer, furniture, "OnTouchEvent", out reason)) return false;
        if (table.TableState != ETableState.Empty) { reason = "Table did not reach Empty after input; outcome uncertain."; return false; }
        return true;
    }

    internal static bool TryReadyArea(UITutorial view, MonoBehaviour area, bool garbage,
        out PointerDownSpriteRenderer pointer, out string status)
    {
        pointer = null; status = null;
        var manager = Pool();
        if (area == null || manager == null) { status = "Pool or area unavailable."; return false; }
        var list = area.GetType().GetField(garbage ? "_garbageList" : "_coinList", F)?.GetValue(area) as List<PointerDownSpriteRenderer>;
        var pool = garbage ? manager.GetEnabledGarbagePool() : manager.GetEnabledCoinPool();
        if (list == null || pool == null) { status = "Area or pool bindings unavailable."; return false; }
        if (pool.Count == 0) return false;
        if (pool[0] == null) { status = "Active pool contains a missing object."; return false; }
        if (!GuideMatches(view, pool[0].gameObject.name)) return false;
        if (list.Count != pool.Count || list.Count == 0 || list.Any(x => x == null) ||
            list.Distinct().Count() != list.Count || pool.Any(x => x == null || !list.Contains(x)))
        { status = "The global active pool is not exclusively bound to the observed table area."; return false; }
        pointer = pool[0];
        return true;
    }

    internal static bool TryArea(AP01QaPlayerContract c, FirstTutorial owner, UITutorial view,
        PointerDownSpriteRenderer pointer, MonoBehaviour area, string method, out string reason)
        => Invoke(c, owner, view, pointer, area, method, out reason);
}
#endif
