using UnityEngine;
using UnityEngine.UI;

// Serialized once by the editor. No prefab editing, searches or instantiation in Play.
[DisallowMultipleComponent, DefaultExecutionOrder(90)]
public sealed class PandaDetailLayout17 : MonoBehaviour
{
    public int kind;
    public float restScale;
    public Canvas ownerCanvas;
    public UIFurniture furniture;
    public UIKitchen kitchen;
    public UIStaff staff;
    public RectTransform frame, preview, selected, effects, setInfo, unlock, buttons;
    public RectTransform category, left, right, skin, attribute, blocker;
    public RectTransform[] titles, backs, exits, balances;
    public ScrollRect scroll;
    public GridLayoutGroup grid;
    public ContentSizeFitter fitter;
    public PandaDetailSurface17 surface;
    public Image room, legacyBackground;
    public TMPro.TMP_Text[] headingLabels;

    private bool _bound;
    private void Awake()
    {
        _bound = ownerCanvas && frame && frame.parent == ownerCanvas.transform &&
            legacyBackground && blocker && category && left && right && grid && scroll && fitter &&
            surface && preview && selected && effects && buttons && grid.transform == scroll.content &&
            titles != null && titles.Length == 2 && exits != null && exits.Length == 2 &&
            backs != null && backs.Length == 2 && headingLabels != null && headingLabels.Length == 2 &&
            (Staff ? staff && skin : (kind == 0 ? (bool)furniture : (bool)kitchen) && setInfo && unlock && attribute && room);
        if (_bound)
            for (int i = 0; i < 2; ++i)
                _bound &= titles[i] && headingLabels[i] && exits[i] && backs[i];
        if (!_bound) Debug.LogError("R17: invalid Inspector references. Leaving detail on original layout.", this);
    }

    private PandaDetailPlan17 _plan;
    private Vector2 _origin, _rootSize;
    private Rect _safe, _screen;
    private float _unit, _scale;
    private bool _applied, _hasBar, _vip, _queued, _oldBg;
    private object _last;
    private int _lastRevision;
    private readonly Vector2[] _oldPositions = new Vector2[4];
    private static PandaDetailLayout17 _barOwner;

    private bool Staff => kind == 2;
    private object Selection => Staff ? (object)staff.SelectedStaff :
        kind == 1 ? (object)kitchen.SelectedData : furniture.SelectedData;
    private int SelectionIndex() => Staff ? staff.R17SelectionIndex() :
        kind == 1 ? kitchen.R17SelectionIndex() : furniture.R17SelectionIndex();

    private void OnEnable()
    {
        _last = null;
        _queued = true;
        _applied = false;
        _oldBg = legacyBackground && legacyBackground.enabled;
    }

    private void OnDisable()
    {
        ReturnBar();
        if (surface) surface.enabled = false;
        if (room) room.enabled = false;
        if (_applied && legacyBackground) legacyBackground.enabled = _oldBg;
        _applied = false;
    }

    private void LateUpdate()
    {
        if (!_bound || !ownerCanvas || !frame || !surface || !grid || !scroll || !scroll.content) return;
        Rect bounds = ownerCanvas.pixelRect;
        var root = (RectTransform)frame.parent;
        if (bounds.width <= 0 || bounds.height <= 0 || root.rect.width <= 0 || root.rect.height <= 0) return;
        Rect safe = Screen.safeArea;
        safe = Rect.MinMaxRect(Mathf.Max(safe.xMin, bounds.xMin), Mathf.Max(safe.yMin, bounds.yMin),
            Mathf.Min(safe.xMax, bounds.xMax), Mathf.Min(safe.yMax, bounds.yMax));
        if (safe.width <= 0 || safe.height <= 0) return;

        // Center a contained design area if a foldable or a split window goes beyond the landscape range.
        if (safe.width < safe.height)
            safe = new Rect(safe.x, safe.center.y - safe.width * .5f, safe.width, safe.width);
        if (safe.width > safe.height * 3.19f)
            safe = new Rect(safe.center.x - safe.height * 1.595f, safe.y, safe.height * 3.19f, safe.height);
        bool vip = titles[1].parent.gameObject.activeSelf;
        bool bar = HasWallet();
        float targetScale = restScale;
#if UNITY_EDITOR
        // The offline staff navigation harness uses 1.0. Never write to the animated Main scale.
        if (Mathf.Approximately(frame.localScale.x, 1f)) targetScale = 1f;
#endif
        if (!_applied || _safe != safe || _screen != bounds || _rootSize != root.rect.size ||
            _hasBar != bar || _vip != vip || !Mathf.Approximately(_scale, targetScale))
        {
            if (!(targetScale > 0) || !PandaDetailPlan17.TryPlan(safe.width, safe.height, Staff, out _plan)) return;
            _safe = safe;
            _screen = bounds;
            _rootSize = root.rect.size;
            _scale = targetScale;
            _vip = vip;
            _hasBar = bar;
            float world = root.rect.width / bounds.width / targetScale;
            _unit = world * safe.width / _plan.width;
            _origin = (safe.center - bounds.center) * world;
            float pixels = _plan.width / safe.width;
            var full = new Rect((bounds.xMin - safe.xMin) * pixels, (safe.yMax - bounds.yMax) * pixels,
                                bounds.width * pixels, bounds.height * pixels);
            if (bar)
            {
                float dockUnit = ((RectTransform)balances[0].parent).rect.width * safe.width / bounds.width / _plan.width;
                if (dockUnit > 0) _plan.FitWallet(dockUnit);
            }
            Arrange(full);
            _applied = true;
            _queued = true;
        }
        var current = Selection;
        int revision = Staff ? staff.SelectionRevision : 0;
        if (!ReferenceEquals(current, _last) || revision != _lastRevision)
        {
            _last = current;
            _lastRevision = revision;
            _queued = true;
        }
        if (_queued && scroll.isActiveAndEnabled && grid.isActiveAndEnabled)
        {
            _queued = false;
            Reveal(SelectionIndex());
        }
        if (kind == 0 && _applied)
        {
            int index = current is TableFurnitureData ? SelectionIndex() : -1;
            surface.MarkSelection(index >= 0 && index < scroll.content.childCount
                ? scroll.content.GetChild(index) as RectTransform : null);
        }
    }

    private void Arrange(Rect full)
    {
        var p = _plan;
        legacyBackground.enabled = false;
        Position(surface.rectTransform, p.width * .5f, p.height * .5f, p.width, p.height);
        Position(blocker, full.center.x, full.center.y, full.width, full.height);
        for (int i = 0; i < 2; i++)
        {
            Position((RectTransform)titles[i].parent, 0, 0, 100, 100);
            Center(backs[i], new Vector2(64, 46));
            Center(exits[i], new Vector2(p.width - 64, 46));
            Center(titles[i], new Vector2(111 + Mathf.Min(242, p.wallet.x - 121) / 2, 46));
            titles[i].sizeDelta = new Vector2(Mathf.Min(222, p.wallet.x - 141), 64);
            headingLabels[i].color = new Color32(255, 249, 230, 255);
        }
        if (_hasBar) PositionBar();
        else ReturnBar();
        surface.Present(p, full, kind, _hasBar, _vip);
        if (Staff) ArrangeStaff(p);
        else ArrangeEquipment(p);
        ArrangeList(p);
    }

    // ButtonPressEffect caches localScale in Awake. Keep that scale under its ownership.
    private void Control(RectTransform t, float x, float y, float w, float h)
    {
        t.anchorMin = t.anchorMax = t.pivot = new Vector2(.5f, .5f);
        t.anchoredPosition = _origin + new Vector2(x - _plan.width / 2, _plan.height / 2 - y) * _unit;
        t.sizeDelta = new Vector2(w * _unit, h * _unit);
    }

    private void ArrangeStaff(PandaDetailPlan17 p)
    {
        var strip = p.selector;
        Control(left, strip.x + 48, strip.center.y, 68, 68);
        Control(right, strip.xMax - 130, strip.center.y, 68, 68);
        Control(skin, strip.xMax - 44, strip.center.y, 74, 74);
        Position(category, strip.center.x - 41, strip.center.y, strip.width - 266, 68);
        // Keep rank, effects, times, assignment, upgrade and purchase states owned by UIStaffPreview.
        float k = Mathf.Min((p.stage.width - 34) / 700f, (p.stage.height - 42) / 576f);
        Position(preview, p.stage.center.x - 45 * k, p.stage.center.y + 12 * k, 650, 600, k);
    }

    private void ArrangeEquipment(PandaDetailPlan17 p)
    {
        Rect strip = p.selector;
        Position(category, strip.center.x, strip.y + strip.height * .31f, strip.width - 18, 83);
        Control(left, strip.center.x - 40, strip.y + strip.height * .69f, 64, 64);
        Control(right, strip.center.x + 40, strip.y + strip.height * .69f, 64, 64);
        Position(preview, 0, 0, 535.671f, 551.539f);
        Rect r = p.stage;
        Center(room.rectTransform, r.center - new Vector2(p.width, p.height) * .5f);
        room.rectTransform.sizeDelta = r.size - new Vector2(26, 22);
        room.enabled = true;
        // The current catalog sprite, localized name, state shade, badge and rank remain live.
        float iconScale = Mathf.Min((r.height - 68) / 299, 1.54f);
        Center(selected, new Vector2(r.center.x, r.center.y + 22 * iconScale), iconScale);
        if (kind == 0) Center(attribute, new Vector2(r.center.x, r.center.y - 122 * iconScale), iconScale);
        Rect a = p.card;
        float infoScale = Mathf.Min((a.width - 24) / 626f, (a.height - 26) / 562f) * 1.08f;
        float cy = a.center.y, cx = a.center.x;
        Center(effects, new Vector2(cx, cy - (kind == 0 ? 119 : 151) * infoScale), infoScale);
        Center(setInfo, new Vector2(cx, cy + 69 * infoScale), infoScale);
        Center(unlock, new Vector2(cx, cy + 69 * infoScale), infoScale);
        Center(buttons, new Vector2(cx, cy + 226 * infoScale), infoScale * 1.17f);
    }

    private void ArrangeList(PandaDetailPlan17 p)
    {
        var v = p.list;
        var c = scroll.content;
        float s = p.gridScale;
        Position((RectTransform)scroll.transform, v.center.x, v.center.y, v.width / s, v.height / s, s);
        scroll.StopMovement();
        scroll.horizontal = !Staff;
        scroll.vertical = Staff;
        grid.constraint = Staff ? GridLayoutGroup.Constraint.FixedColumnCount : GridLayoutGroup.Constraint.FixedRowCount;
        grid.constraintCount = Staff ? p.columns : 1;
        grid.startAxis = GridLayoutGroup.Axis.Horizontal;
        grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
        grid.childAlignment = Staff ? TextAnchor.UpperCenter : TextAnchor.MiddleLeft;
        grid.padding = new RectOffset(22, 22, 22, 22);
        grid.cellSize = new Vector2(PandaDetailPlan17.CellWidth, PandaDetailPlan17.CellHeight);
        grid.spacing = new Vector2(Staff ? (v.width / s - 2 * p.inset - p.columns * grid.cellSize.x) /
            (p.columns - 1) : p.stride - grid.cellSize.x, PandaDetailPlan17.Gap);
        fitter.horizontalFit = Staff ? ContentSizeFitter.FitMode.Unconstrained : ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = Staff ? ContentSizeFitter.FitMode.PreferredSize : ContentSizeFitter.FitMode.Unconstrained;
        Vector2 anchor = Staff ? Vector2.up : new Vector2(0, .5f);
        c.anchorMin = c.anchorMax = c.pivot = anchor;
        c.sizeDelta = new Vector2(v.width / s, v.height / s);
        c.anchoredPosition = Vector2.zero;
    }

    private void Reveal(int index)
    {
        RectTransform c = scroll.content;
        LayoutRebuilder.ForceRebuildLayoutImmediate(c);
        float extent = Staff ? c.rect.height : c.rect.width;
        if (extent <= 0) return;
        var pos = c.anchoredPosition;
        float before = Staff ? pos.y : -pos.x;
        float target = _plan.Reveal(index, before, extent, Staff);
        if (Mathf.Abs(before - target) < .01f) return;
        scroll.StopMovement();
        c.anchoredPosition = Staff ? new Vector2(0, target) : new Vector2(-target, 0);
    }

    // All direct children of Main use its center as anchor. Descendants keep their own dimensions.
    private void Position(RectTransform target, float x, float y, float w, float h, float factor = 1)
    {
        var pos = _origin + new Vector2(x - _plan.width / 2, _plan.height / 2 - y) * _unit;
        target.anchorMin = target.anchorMax = target.pivot = new Vector2(.5f, .5f);
        target.sizeDelta = new Vector2(w,h);
        target.anchoredPosition = pos;
        target.localScale = new Vector3(_unit * factor, _unit * factor, 1);
    }

    private static void Center(RectTransform rt, Vector2 point, float scale = 1)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(.5f, .5f);
        rt.anchoredPosition = new Vector2(point.x, -point.y);
        rt.localScale = new Vector3(scale, scale, 1);
    }

    // The live currency views animate their own scale and text. Borrow only their anchored positions.
    private bool HasWallet()
    {
        if (balances == null || balances.Length != 4 || !balances[0]) return false;
        var parent = balances[0].parent as RectTransform;
        if (!parent || !parent.gameObject.activeInHierarchy || parent.rect.width <= 0) return false;
        bool original = parent.parent && parent.parent.parent == ownerCanvas.transform.parent;
        if (!original && (kind != 0 || parent.root != ownerCanvas.transform.root)) return false;
        for (int i = 0; i < balances.Length; ++i)
        {
            var item = balances[i];
            if (!item || item.parent != parent || item.gameObject.scene != gameObject.scene) return false;
            if (!original && (item.anchorMin != Vector2.one || item.anchorMax != Vector2.one)) return false;
        }
        return true;
    }

    private void PositionBar()
    {
        if (_barOwner && _barOwner != this)
        {
            _barOwner.ReturnBar();
        }
        bool acquire = _barOwner != this;
        var parent = (RectTransform)balances[0].parent;
        var wallet = _plan.wallet;
        float k = parent.rect.width / _screen.width;
        float u = _safe.width * k / _plan.width;
        float cell = wallet.width / 4;
        for (int i = 0; i < 4; ++i)
        {
            var item = balances[i];
            if (acquire) _oldPositions[i] = item.anchoredPosition;
            float x = wallet.x + cell * (i + .5f);
            item.anchoredPosition = new Vector2((_safe.xMin - _screen.xMax) * k + x * u,
                (_safe.yMax - _screen.yMax) * k - wallet.center.y * u);
        }
        _barOwner = this;
    }

    private void ReturnBar()
    {
        if (_barOwner != this) return;
        for (int i = 0; i < 4; ++i)
        {
            if (!balances[i]) continue;
            balances[i].anchoredPosition = _oldPositions[i];
        }
        _barOwner = null;
    }
}
