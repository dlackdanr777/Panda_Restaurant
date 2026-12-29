using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>One independent horizontal material browser. Selection only fills the local sales counter.</summary>
[DisallowMultipleComponent]
public sealed class PopupStoreMaterialList : MonoBehaviour, IBeginDragHandler, IDragHandler, IScrollHandler
{
    private static readonly ProfilerMarker SlotCreateMarker = new ProfilerMarker("PopupStore.MaterialList.SlotCreate");
    private static readonly ProfilerMarker SlotBindMarker = new ProfilerMarker("PopupStore.MaterialList.SlotBind");
    private static readonly ProfilerMarker LayoutMarker = new ProfilerMarker("PopupStore.MaterialList.Layout");
    private static readonly ProfilerMarker RefreshMarker = new ProfilerMarker("PopupStore.MaterialList.Refresh");
    [SerializeField] private PopupStoreMaterialCatalog _catalog;
    [SerializeField] private PopupStoreSalesCounter _counter;
    [SerializeField] private PopupStoreMaterialKind _kind;
    [SerializeField] private ScrollRect _scrollRect;
    [SerializeField] private RectTransform _content;
    [SerializeField] private Image _itemTemplate;
    [SerializeField] private Button _previousButton;
    [SerializeField] private Button _nextButton;
    [SerializeField] private Vector2 _iconSize = new Vector2(126, 144);
    [SerializeField, Min(0)] private float _spacing = 18;
    [SerializeField, Min(0)] private float _padding = 10;
    [SerializeField, Min(1)] private float _pageDistance = 440;
    [Header("Material Press Feedback")]
    [SerializeField, Range(.5f, 1f)] private float _pressedScale = .92f;
    [SerializeField, Min(0)] private float _pressDuration = .10f;
    [SerializeField, Min(0)] private float _releaseDuration = .12f;

    private readonly List<Image> _slots = new List<Image>();
    private readonly List<PopupStoreMaterialEntry> _desiredMaterials = new List<PopupStoreMaterialEntry>();
    private readonly List<PopupStoreMaterialEntry> _preparedMaterials = new List<PopupStoreMaterialEntry>();
    private PopupStoreMaterialCatalog _preparedCatalog;
    private IReadOnlyList<PopupStoreMaterialEntry> _preparedCatalogMaterials;
    private bool _prepared, _layoutValid;
    private Vector2 _layoutViewport, _layoutIconSize;
    private float _layoutSpacing, _layoutPadding;
    private int _layoutCount;
#if UNITY_EDITOR
    internal int SlotCreateCount { get; private set; }
    internal int SlotBindCount { get; private set; }
    internal int LayoutCount { get; private set; }
#endif
    private ScrollRect _boundScrollRect;
    private Button _boundPrevious, _boundNext;
    private PopupStoreBusinessClock _boundClock;
    private Image _builtTemplate;
    private RectTransform _builtContent;
    private float _savedPosition;
    private bool _layingOut;
    private string _lastError;
    private uint _inputVersion;
    internal PopupStoreMaterialKind Kind => _kind;
    private Component _editorFilterOwner;
    private HashSet<string> _editorAllowedPlushIds;
    private bool _editorFilterBound;

    internal bool TrySetEditorPlushFilter(Component owner, IReadOnlyList<string> ids, out string error)
    {
        error = null;
        var popup = GetComponentInParent<UIPopupStore>(true);
        if (_kind != PopupStoreMaterialKind.Plush || owner == null || popup == null
            || owner.GetComponentInParent<UIPopupStore>(true) != popup
            || (_editorFilterBound && owner != _editorFilterOwner) || ids == null || ids.Count == 0)
        { error = "An Editor plush filter requires its original local owner and a nonempty ID snapshot."; return false; }
        if (_catalog == null || !_catalog.TryGetSortedMaterials(_kind, out var approved, out error)) return false;
        var allowed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            bool found = false;
            for (int i = 0; i < approved.Count; i++) if (approved[i].Id == id) { found = true; break; }
            if (!found || !allowed.Add(id))
            { error = "The Editor plush filter contains an unknown or duplicate ID."; return false; }
        }
        _editorFilterOwner = owner;
        _editorAllowedPlushIds = allowed;
        _editorFilterBound = true;
        return Refresh();
    }

    private bool EditorMaterialAllowed(PopupStoreMaterialEntry material)
        => !_editorFilterBound || (_editorFilterOwner != null && material != null
            && material.Kind == PopupStoreMaterialKind.Plush && _editorAllowedPlushIds.Contains(material.Id));

    public bool IsReady { get; private set; }
    public int MaterialCount { get; private set; }
    internal uint InputVersion => _inputVersion;
    internal float PressedScale => float.IsNaN(_pressedScale) || float.IsInfinity(_pressedScale)
        ? .92f : Mathf.Clamp(_pressedScale, .5f, 1f);
    internal float PressDuration => NonNegative(_pressDuration) ? _pressDuration : .10f;
    internal float ReleaseDuration => NonNegative(_releaseDuration) ? _releaseDuration : .12f;

    internal bool CanShowPressFeedback(PopupStoreMaterialItem item)
        => IsReady && isActiveAndEnabled && item != null && item.Owner == this
            && item.isActiveAndEnabled && item.Material != null && item.Material.Kind == _kind
            && EditorMaterialAllowed(item.Material) && _counter != null && _counter.CanAdd(item.Material);

    public bool Refresh()
    {
        using var marker = RefreshMarker.Auto();
        CancelPendingClick(true);
        IsReady = false;
        MaterialCount = 0;
        if (!ValidateReferences(out string error)) return Reject(error);
        if (!_catalog.TryGetSortedMaterials(_kind, out var materials, out error)) return Reject(error);
        if (_editorFilterBound && _editorFilterOwner == null)
            return Reject("The Editor plush filter owner is no longer available.");
        _desiredMaterials.Clear();
        for (int i = 0; i < materials.Count; i++)
            if (EditorMaterialAllowed(materials[i])) _desiredMaterials.Add(materials[i]);

        var clock = GetComponentInParent<UIPopupStore>(true).GetComponent<PopupStoreBusinessClock>();
        if (_boundScrollRect != _scrollRect || _boundPrevious != _previousButton
            || _boundNext != _nextButton || _boundClock != clock) Unbind();
        if (_builtTemplate != _itemTemplate || _builtContent != _content)
        {
            Unbind();
            ReleaseSlots();
            _builtTemplate = _itemTemplate;
            _builtContent = _content;
            _savedPosition = 0;
        }
        bool rebuild = !_prepared || _preparedCatalog != _catalog
            || !ReferenceEquals(_preparedCatalogMaterials, materials)
            || _preparedMaterials.Count != _desiredMaterials.Count;
        for (int i = 0; i < _desiredMaterials.Count && !rebuild; i++)
        {
            var slot = i < _slots.Count ? _slots[i] : null;
            var input = slot != null ? slot.GetComponent<PopupStoreMaterialItem>() : null;
            if (!ReferenceEquals(_preparedMaterials[i], _desiredMaterials[i])
                || slot == null || slot.transform.parent != _content || !slot.gameObject.activeSelf
                || slot.name != _desiredMaterials[i].Id || slot.sprite != _desiredMaterials[i].Sprite
                || !slot.preserveAspect || !slot.raycastTarget || input == null
                || input.Owner != this || !ReferenceEquals(input.Material, _desiredMaterials[i]))
                rebuild = true;
        }
        _itemTemplate.gameObject.SetActive(false);
        if (rebuild)
        {
            for (int i = _slots.Count - 1; i >= 0; i--)
                if (_slots[i] == null || _slots[i].transform.parent != _content)
                { ReleaseSlots(); break; }
            for (int i = 0; i < _desiredMaterials.Count; i++)
            {
                if (i == _slots.Count)
                {
                    using (SlotCreateMarker.Auto())
                    {
                        _slots.Add(Instantiate(_itemTemplate, _content, false));
#if UNITY_EDITOR
                        SlotCreateCount++;
#endif
                    }
                }
                using (SlotBindMarker.Auto())
                {
                    var slot = _slots[i];
                    slot.name = _desiredMaterials[i].Id;
                    slot.sprite = _desiredMaterials[i].Sprite;
                    slot.preserveAspect = true;
                    slot.raycastTarget = true;
                    var input = slot.GetComponent<PopupStoreMaterialItem>();
                    if (input == null) input = slot.gameObject.AddComponent<PopupStoreMaterialItem>();
                    input.Bind(this, _desiredMaterials[i]);
                    slot.gameObject.SetActive(true);
#if UNITY_EDITOR
                    SlotBindCount++;
#endif
                }
            }
            for (int i = _desiredMaterials.Count; i < _slots.Count; i++) _slots[i].gameObject.SetActive(false);
            _preparedMaterials.Clear();
            _preparedMaterials.AddRange(_desiredMaterials);
            _preparedCatalog = _catalog;
            _preparedCatalogMaterials = materials;
            _prepared = true;
        }
        if (_boundScrollRect != null) _savedPosition = Mathf.Clamp01(_boundScrollRect.horizontalNormalizedPosition);
        MaterialCount = _desiredMaterials.Count;
        _scrollRect.horizontal = true;
        _scrollRect.vertical = false;
        _scrollRect.movementType = ScrollRect.MovementType.Clamped;
        _scrollRect.StopMovement();
        IsReady = true;
        _lastError = null;
        ApplyLayout();
        Bind();
        return true;
    }

    private bool ValidateReferences(out string error)
    {
        error = null;
        if (_catalog == null) error = "A material catalog is required.";
        else if (_counter == null || GetComponentInParent<UIPopupStore>(true) == null
            || _counter.GetComponentInParent<UIPopupStore>(true) != GetComponentInParent<UIPopupStore>(true))
            error = "The sales counter must belong to the same popup store.";
        else if (!Owned(_scrollRect) || _scrollRect.gameObject != gameObject
            || _scrollRect.viewport == null || !Owned(_scrollRect.viewport)
            || !Owned(_content) || _scrollRect.content != _content || _content.parent != _scrollRect.viewport
            || !_scrollRect.viewport.IsChildOf(_scrollRect.transform))
            error = "ScrollRect, viewport and content must belong to this material panel.";
        else if (!Owned(_itemTemplate) || _itemTemplate.transform.parent != _content
            || _itemTemplate.GetComponentInChildren<Selectable>(true) != null)
            error = "The item template must be an Image without Selectable components directly inside this content.";
        else if (!Owned(_previousButton) || !Owned(_nextButton) || _previousButton == _nextButton)
            error = "Two distinct navigation buttons must belong to this material panel.";
        else if (!Positive(_iconSize.x) || !Positive(_iconSize.y) || !NonNegative(_spacing)
            || !NonNegative(_padding) || !Positive(_pageDistance))
            error = "Icon size and page distance must be positive; spacing and padding must be non-negative.";
        return error == null;
    }

    private bool Owned(Component component)
        => component != null && component.GetComponentInParent<PopupStoreMaterialList>(true) == this;
    private static bool Positive(float value) => value > 0 && !float.IsNaN(value) && !float.IsInfinity(value);
    private static bool NonNegative(float value) => value >= 0 && !float.IsNaN(value) && !float.IsInfinity(value);

    private bool Reject(string error)
    {
        Unbind();
        _prepared = false;
        _layoutValid = false;
        foreach (var slot in _slots) if (slot != null) slot.gameObject.SetActive(false);
        if (Owned(_scrollRect)) { _scrollRect.StopMovement(); _scrollRect.enabled = false; }
        if (Owned(_previousButton)) _previousButton.interactable = false;
        if (Owned(_nextButton)) _nextButton.interactable = false;
        if (_lastError != error) Debug.LogError("PopupStoreMaterialList: " + error, this);
        _lastError = error;
        return false;
    }

    private void ApplyLayout()
    {
        if (!IsReady || _layingOut) return;
        var viewportSize = _scrollRect.viewport.rect.size;
        if (viewportSize.x <= 0f && _layoutValid)
        {
            _layoutViewport = viewportSize;
            _scrollRect.StopMovement();
            _previousButton.interactable = false;
            _nextButton.interactable = false;
            return;
        }
        _layingOut = true;
        try
        {
            float viewportWidth = Mathf.Max(0, viewportSize.x);
            float itemsWidth = _padding * 2 + MaterialCount * _iconSize.x + Mathf.Max(0, MaterialCount - 1) * _spacing;
            bool needsLayout = !_layoutValid || !_layoutViewport.Equals(viewportSize) || !_layoutIconSize.Equals(_iconSize)
                || _layoutSpacing != _spacing || _layoutPadding != _padding || _layoutCount != MaterialCount
                || !_content.anchorMin.Equals(new Vector2(0, .5f)) || !_content.anchorMax.Equals(new Vector2(0, .5f))
                || !_content.pivot.Equals(new Vector2(0, .5f))
                || !_content.sizeDelta.Equals(new Vector2(Mathf.Max(viewportWidth, itemsWidth), Mathf.Max(_iconSize.y, viewportSize.y)));
            for (int i = 0; i < MaterialCount && !needsLayout; i++)
            {
                var rect = _slots[i].rectTransform;
                needsLayout = !rect.anchorMin.Equals(new Vector2(0, .5f)) || !rect.anchorMax.Equals(new Vector2(0, .5f))
                    || !rect.pivot.Equals(new Vector2(.5f, .5f)) || !rect.sizeDelta.Equals(_iconSize)
                    || !rect.anchoredPosition.Equals(new Vector2(_padding + _iconSize.x * .5f + i * (_iconSize.x + _spacing), 0));
            }
            if (needsLayout)
            {
                using (LayoutMarker.Auto())
                {
#if UNITY_EDITOR
                    LayoutCount++;
#endif
                    _content.anchorMin = _content.anchorMax = new Vector2(0, .5f);
                    _content.pivot = new Vector2(0, .5f);
                    _content.sizeDelta = new Vector2(Mathf.Max(viewportWidth, itemsWidth), Mathf.Max(_iconSize.y, viewportSize.y));
                    for (int i = 0; i < MaterialCount; i++)
                    {
                        var rect = _slots[i].rectTransform;
                        rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
                        rect.pivot = new Vector2(.5f, .5f);
                        rect.sizeDelta = _iconSize;
                        rect.anchoredPosition = new Vector2(_padding + _iconSize.x * .5f + i * (_iconSize.x + _spacing), 0);
                    }
                    _layoutViewport = viewportSize;
                    _layoutIconSize = _iconSize;
                    _layoutSpacing = _spacing;
                    _layoutPadding = _padding;
                    _layoutCount = MaterialCount;
                    _layoutValid = true;
                }
            }
            bool canScroll = itemsWidth > viewportWidth + .5f && viewportWidth > 0;
            _scrollRect.enabled = canScroll;
            _savedPosition = canScroll ? Mathf.Clamp01(_savedPosition) : 0;
            _scrollRect.StopMovement();
            _content.anchoredPosition = new Vector2(-Mathf.Max(0, itemsWidth - viewportWidth) * _savedPosition, 0);
            UpdateButtons();
        }
        finally { _layingOut = false; }
    }

    // Keep the authored step. The last interval may be shorter than a full page.
    public float PageStep => _pageDistance;

    public static int LastPage(float range, float step)
    {
        if (range <= .5f || !Positive(range) || !Positive(step)) return 0;
        return Mathf.Max(1, Mathf.CeilToInt(range / step));
    }

    public static int NearestPage(float range, float step, float offset)
    {
        int last = LastPage(range, step);
        if (last == 0 || float.IsNaN(offset) || offset <= 0f) return 0;
        if (offset >= range) return last;
        int left = Mathf.Min(last - 1, Mathf.FloorToInt(offset / step));
        float right = Mathf.Min(range, (left + 1) * step);
        return offset - left * step < right - offset ? left : left + 1;
    }

    public static float AdjacentOffset(float range, float step, float offset, int direction)
    {
        int last = LastPage(range, step);
        if (last == 0) return 0f;
        int page = NearestPage(range, step, offset);
        int target = Mathf.Clamp(page + System.Math.Sign(direction), 0, last);
        // Free drags near an endpoint must still be able to reach that endpoint.
        return target == last ? range : target * step;
    }

    private void LateUpdate()
    {
        if (!IsReady || _layingOut || !_scrollRect || !_scrollRect.viewport || !_content) return;
        if (!_layoutViewport.Equals(_scrollRect.viewport.rect.size)) ApplyLayout();
    }

    private void PreviousPage() => MovePage(-1);
    private void NextPage() => MovePage(1);

    private void MovePage(int direction)
    {
        CancelPendingClick();
        if (!IsReady || !isActiveAndEnabled || !_scrollRect.enabled) return;
        float range = _content.rect.width - _scrollRect.viewport.rect.width;
        if (range <= .5f) return;
        _scrollRect.StopMovement();
        float offset = Mathf.Clamp01(_scrollRect.horizontalNormalizedPosition) * range;
        _scrollRect.horizontalNormalizedPosition = AdjacentOffset(range, _pageDistance, offset, direction) / range;
        _savedPosition = _scrollRect.horizontalNormalizedPosition;
        UpdateButtons();
    }

    private void OnScrolled(Vector2 position)
    {
        if (!IsReady || _layingOut || _scrollRect.viewport.rect.width <= 0f) return;
        CancelPendingClick();
        _savedPosition = Mathf.Clamp01(position.x);
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool scrollable = IsReady && _scrollRect.enabled && _content.rect.width > _scrollRect.viewport.rect.width + .5f;
        float position = scrollable ? Mathf.Clamp01(_scrollRect.horizontalNormalizedPosition) : 0;
        _previousButton.interactable = scrollable && position > .0001f;
        _nextButton.interactable = scrollable && position < .9999f;
    }

    private void Bind()
    {
        var clock = GetComponentInParent<UIPopupStore>(true).GetComponent<PopupStoreBusinessClock>();
        if (_boundScrollRect == _scrollRect && _boundPrevious == _previousButton
            && _boundNext == _nextButton && _boundClock == clock) return;
        Unbind();
        _boundScrollRect = _scrollRect;
        _boundPrevious = _previousButton;
        _boundNext = _nextButton;
        _boundScrollRect.onValueChanged.AddListener(OnScrolled);
        _boundPrevious.onClick.AddListener(PreviousPage);
        _boundNext.onClick.AddListener(NextPage);
        PopupStoreSound.BindButton(_boundPrevious);
        PopupStoreSound.BindButton(_boundNext);
        _boundClock = clock;
        if (_boundClock != null) { _boundClock.StateChanged += CancelPendingClick; _boundClock.ContextChanged += CancelPendingClick; }
    }

    private void Unbind()
    {
        if (_boundClock != null) { _boundClock.StateChanged -= CancelPendingClick; _boundClock.ContextChanged -= CancelPendingClick; }
        _boundClock = null;
        if (_boundScrollRect != null)
        {
            _savedPosition = Mathf.Clamp01(_boundScrollRect.horizontalNormalizedPosition);
            _boundScrollRect.StopMovement();
            _boundScrollRect.onValueChanged.RemoveListener(OnScrolled);
        }
        if (_boundPrevious != null) _boundPrevious.onClick.RemoveListener(PreviousPage);
        if (_boundNext != null) _boundNext.onClick.RemoveListener(NextPage);
        _boundScrollRect = null;
        _boundPrevious = _boundNext = null;
    }

    private void ReleaseSlots()
    {
        foreach (var slot in _slots)
        {
            if (slot == null) continue;
            slot.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(slot.gameObject);
            else DestroyImmediate(slot.gameObject);
        }
        _slots.Clear();
        _prepared = false;
        _layoutValid = false;
    }

    internal bool TrySelect(PopupStoreMaterialItem item, uint inputVersion)
    {
        if (!IsReady || !isActiveAndEnabled || inputVersion != _inputVersion
            || item == null || item.Owner != this || !item.isActiveAndEnabled
            || item.Material == null || item.Material.Kind != _kind
            || !_slots.Contains(item.GetComponent<Image>()) || _counter == null) return false;
        if (!EditorMaterialAllowed(item.Material)) return false;
        return _counter.TryAdd(item.Material);
    }

    private void CancelPendingClick() => CancelPendingClick(false);

    private void CancelPendingClick(bool resetImmediately)
    {
        unchecked { _inputVersion++; }
        foreach (var slot in _slots)
        {
            if (slot == null) continue;
            var input = slot.GetComponent<PopupStoreMaterialItem>();
            if (input == null) continue;
            if (resetImmediately) input.ResetPressFeedback();
            else input.CancelPressFeedback();
        }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        CancelPendingClick();
        if (eventData != null) eventData.eligibleForClick = false;
    }

    public void OnDrag(PointerEventData eventData)
    {
        // Keeping a parent drag handler active also cancels icon clicks when a short
        // list disables its ScrollRect. The enabled ScrollRect alone performs movement.
    }

    public void OnScroll(PointerEventData eventData)
    {
        if (eventData == null || eventData.scrollDelta.sqrMagnitude == 0) return;
        CancelPendingClick();
        eventData.eligibleForClick = false;
    }

    private void OnEnable() => Refresh();
    private void OnDisable() { CancelPendingClick(); Unbind(); IsReady = false; }
    private void OnDestroy() => Unbind();
    private void OnRectTransformDimensionsChange() => ApplyLayout();
}
