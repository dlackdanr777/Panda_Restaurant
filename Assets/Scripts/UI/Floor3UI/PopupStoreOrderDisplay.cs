using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;

[Serializable]
public sealed class PopupStoreOrderSlot
{
    [SerializeField] private Image _customerImage;
    [SerializeField] private Image _orderFrame;
    [SerializeField] private Image[] _materialIcons = new Image[5];

    public Image CustomerImage => _customerImage;
    public Image OrderFrame => _orderFrame;
    public IReadOnlyList<Image> MaterialIcons => _materialIcons;
}

[Serializable]
public sealed class PopupStoreOrderCustomerVisual
{
    [SerializeField] private string _customerId;
    [SerializeField] private Sprite _sprite;

    public string CustomerId => _customerId;
    public Sprite Sprite => _sprite;
}

/// <summary>Displays local orders and packing completion. No spawning, delivery, inventory or account writes.</summary>
[DisallowMultipleComponent]
public sealed class PopupStoreOrderDisplay : MonoBehaviour
{
    private static readonly ProfilerMarker RefreshMarker = new ProfilerMarker("PopupStore.OrderDisplay.Refresh");
    [SerializeField] private PopupStoreMaterialCatalog _catalog;
    [SerializeField] private PopupStoreOrderSlot[] _slots = new PopupStoreOrderSlot[3];
    [SerializeField] private PopupStoreOrderCustomerVisual[] _customerVisuals = Array.Empty<PopupStoreOrderCustomerVisual>();
    [SerializeField] private PopupStoreOrder[] _sampleOrders = Array.Empty<PopupStoreOrder>();
    [SerializeField] private Vector2 _iconSize = new Vector2(64, 64);
    [SerializeField, Min(0)] private float _spacing = 8;
    [SerializeField] private Vector2 _padding = new Vector2(18, 18);

    // Capture successful bindings so malformed Inspector edits cannot leave the old order visible.
    private SlotView[] _lastViews;
    private string _lastError;
    private IReadOnlyList<PopupStoreMaterialEntry>[] _displayedMaterials = Array.Empty<IReadOnlyList<PopupStoreMaterialEntry>>();
    private string[] _displayedCustomerIds = Array.Empty<string>();
    private PopupStoreOrder[] _displayedOrders = Array.Empty<PopupStoreOrder>();
    private string[] _displayedOrderIds = Array.Empty<string>();
    private bool _packingLocked;
    private bool _packingSelectionMade;
    private PopupStoreExactOrderCandidate _packingSelection;
    private PopupStorePatienceTimer _packingSelectionTimer;
    private bool _supplyInitialized;
    // Preserve the recipient that actually belonged to the committed order, including across harmless refreshes.
    [NonSerialized] private readonly PackedDeliveryTarget[] _packedDeliveryTargets = new PackedDeliveryTarget[3];

    public bool IsReady { get; private set; }
    public int DisplayedCount { get; private set; }
    public event Action Refreshed;
    public event Action<int> SlotChanged;
    public IReadOnlyList<PopupStoreOrderSlot> Slots => _slots == null
        ? (IReadOnlyList<PopupStoreOrderSlot>)Array.Empty<PopupStoreOrderSlot>()
        : Array.AsReadOnly(_slots);

    public IReadOnlyList<PopupStoreMaterialEntry> GetDisplayedMaterials(int slotIndex)
    {
        if (!IsReady || slotIndex < 0 || slotIndex >= _displayedMaterials.Length
            || IsOrderPacked(slotIndex) || IsOrderExpired(slotIndex))
            return Array.Empty<PopupStoreMaterialEntry>();
        var entrance = GetComponent<PopupStoreCustomerEntrance>();
        return entrance != null && entrance.ControlsOrders && !entrance.IsWaiting(slotIndex)
            ? Array.Empty<PopupStoreMaterialEntry>() : _displayedMaterials[slotIndex];
    }

    public string GetDisplayedCustomerId(int slotIndex)
        => IsReady && slotIndex >= 0 && slotIndex < _displayedCustomerIds.Length
            ? _displayedCustomerIds[slotIndex] : null;

    public string GetDisplayedOrderId(int slotIndex)
        => IsReady && slotIndex >= 0 && slotIndex < _displayedOrderIds.Length
            ? _displayedOrderIds[slotIndex] : null;

    public bool IsOrderPacked(int slotIndex)
        => IsReady && slotIndex >= 0 && slotIndex < _displayedOrders.Length && _displayedOrders[slotIndex].IsPacked;

    public bool IsOrderExpired(int slotIndex)
        => IsReady && slotIndex >= 0 && slotIndex < _displayedOrders.Length && _displayedOrders[slotIndex].IsExpired;

    /// <summary>Reads the validated order/image binding without requiring an entering portrait to be visible.</summary>
    public bool TryGetEntryBinding(int slotIndex, out PopupStoreOrder order, out Image image)
    {
        order = null;
        image = null;
        if (!IsReady || slotIndex < 0 || slotIndex >= DisplayedCount
            || _sampleOrders == null || slotIndex >= _sampleOrders.Length
            || slotIndex >= _displayedOrders.Length || slotIndex >= _displayedOrderIds.Length
            || slotIndex >= _displayedCustomerIds.Length || _slots == null || slotIndex >= _slots.Length
            || _lastViews == null || slotIndex >= _lastViews.Length) return false;

        var current = _displayedOrders[slotIndex];
        var view = _lastViews[slotIndex];
        var popup = GetComponent<UIPopupStore>();
        if (current == null || !ReferenceEquals(_sampleOrders[slotIndex], current)
            || !string.Equals(current.CustomerId, _displayedCustomerIds[slotIndex], StringComparison.Ordinal)
            || !string.Equals(current.RuntimeId, _displayedOrderIds[slotIndex], StringComparison.Ordinal)
            || view == null || _slots[slotIndex] == null || view.Customer == null
            || _slots[slotIndex].CustomerImage != view.Customer || !Owned(view.Customer)
            || view.Customer.sprite == null || popup == null
            || view.Customer.GetComponentInParent<UIPopupStore>(true) != popup) return false;

        order = current;
        image = view.Customer;
        return true;
    }

    /// <summary>Applies entrance visibility only; order definitions and packing state remain unchanged.</summary>
    public void ApplyCustomerEntryState(bool notify = true)
    {
        var entrance = GetComponent<PopupStoreCustomerEntrance>();
        if (_lastViews != null)
            for (int i = 0; i < _lastViews.Length; i++)
                ApplyCustomerEntrySlotVisibility(i, entrance);
        if (notify) Refreshed?.Invoke();
    }

    public void ApplyCustomerEntrySlot(int slotIndex)
    {
        if (_lastViews == null || slotIndex < 0 || slotIndex >= _lastViews.Length) return;
        ApplyCustomerEntrySlotVisibility(slotIndex, GetComponent<PopupStoreCustomerEntrance>());
        SlotChanged?.Invoke(slotIndex);
    }

    private void ApplyCustomerEntrySlotVisibility(int slotIndex, PopupStoreCustomerEntrance entrance)
    {
        var view = _lastViews[slotIndex];
        if (view == null) return;
        bool bound = TryGetEntryBinding(slotIndex, out var order, out _);
        bool packed = bound && order.IsPacked;
        bool expired = bound && order.IsExpired;
        var state = !bound ? PopupStoreCustomerState.Empty
            : entrance != null && entrance.ControlsOrders ? entrance.GetState(slotIndex)
            : packed ? PopupStoreCustomerState.Packed
            : expired ? PopupStoreCustomerState.Expired : PopupStoreCustomerState.Waiting;
        if (Owned(view.Customer))
            view.Customer.gameObject.SetActive(state == PopupStoreCustomerState.Entering
                || state == PopupStoreCustomerState.Waiting || state == PopupStoreCustomerState.Packed
                || state == PopupStoreCustomerState.Expired || state == PopupStoreCustomerState.Leaving);
        if (Owned(view.Frame)) view.Frame.gameObject.SetActive(state == PopupStoreCustomerState.Waiting && !packed && !expired);
        if (packed || expired) HideCompletedOrder(view);
    }

    internal bool TryValidateSupplyOrder(PopupStoreOrder order, out string error)
        => TryResolveSupplyOrder(order, out _, out _, out error);

    internal bool TryInitializeSupply(IReadOnlyList<PopupStoreOrder> firstThreeFreshOrders, out string error)
    {
        if (!CanChangeSupply(out error)) return false;
        if (_supplyInitialized || firstThreeFreshOrders == null || firstThreeFreshOrders.Count != 3)
        { error = "Supply initialization requires three fresh orders and can run only once."; return false; }
        if (!CurrentOrdersMatchSnapshot())
        { error = "The original order snapshot has changed before supply initialization."; return false; }
        foreach (var current in _displayedOrders)
            if (current.IsPacked || current.IsExpired)
            { error = "Supply initialization cannot replace a terminal order."; return false; }
        foreach (var binding in _packedDeliveryTargets)
            if (binding != null)
            { error = "Supply initialization cannot discard an existing committed binding."; return false; }

        var views = CaptureViews(out error);
        if (error != null) return false;
        for (int i = 0; i < views.Length; i++)
            if (!SameView(views[i], _lastViews != null && i < _lastViews.Length ? _lastViews[i] : null))
            { error = "Supply initialization cannot replace authored image bindings."; return false; }
        var orders = new PopupStoreOrder[3];
        var materials = new IReadOnlyList<PopupStoreMaterialEntry>[3];
        var portraits = new Sprite[3];
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < orders.Length; i++)
        {
            var order = firstThreeFreshOrders[i];
            if (!IsFreshSupplyOrder(order, out error) || !ids.Add(order.RuntimeId))
            { if (error == null) error = "Supply orders require distinct runtime identities."; return false; }
            if (!TryResolveSupplyOrder(order, out var resolved, out portraits[i], out error)) return false;
            orders[i] = order;
            materials[i] = Array.AsReadOnly(resolved);
        }

        // All validation completes before any source, snapshot or authored image is changed.
        _sampleOrders = orders;
        _displayedOrders = (PopupStoreOrder[])orders.Clone();
        _displayedMaterials = materials;
        _displayedCustomerIds = new string[3];
        _displayedOrderIds = new string[3];
        for (int i = 0; i < orders.Length; i++)
        {
            _displayedCustomerIds[i] = orders[i].CustomerId;
            _displayedOrderIds[i] = orders[i].RuntimeId;
            PrepareEntryView(_lastViews[i], portraits[i], materials[i]);
        }
        DisplayedCount = 3;
        _supplyInitialized = true;
        return true;
    }

    internal bool TryReplaceOrderForEntry(int slotIndex, PopupStoreOrder expectedOld,
        PopupStoreOrder freshReplacement, out string error)
    {
        if (!CanChangeSupply(out error)) return false;
        if (!TryGetEntryBinding(slotIndex, out var current, out _)
            || !ReferenceEquals(current, expectedOld))
        { error = "The released order no longer matches the source and displayed slot."; return false; }
        if (!TryCapture(_slots[slotIndex], out var view) || !SameView(view, _lastViews[slotIndex]))
        { error = "The authored image bindings changed before slot reuse."; return false; }
        if (!IsFreshSupplyOrder(freshReplacement, out error)
            || !TryResolveSupplyOrder(freshReplacement, out var materials, out var portrait, out error)) return false;
        var snapshot = Array.AsReadOnly(materials);

        // The entrance controller verifies Released/terminal cleanup and binds its new Slot before notification.
        _sampleOrders[slotIndex] = freshReplacement;
        _displayedOrders[slotIndex] = freshReplacement;
        _displayedMaterials[slotIndex] = snapshot;
        _displayedCustomerIds[slotIndex] = freshReplacement.CustomerId;
        _displayedOrderIds[slotIndex] = freshReplacement.RuntimeId;
        _packedDeliveryTargets[slotIndex] = null;
        PrepareEntryView(_lastViews[slotIndex], portrait, snapshot);
        return true;
    }

    private bool CanChangeSupply(out string error)
    {
        error = null;
        var popup = GetComponent<UIPopupStore>();
        if (_packingLocked || !IsReady || !isActiveAndEnabled || popup == null || !popup.isActiveAndEnabled)
        { error = "Order supply requires an active, ready, unlocked popup."; return false; }
        return true;
    }

    private bool IsFreshSupplyOrder(PopupStoreOrder order, out string error)
    {
        error = null;
        if (order == null || order.IsPacked || order.IsExpired || string.IsNullOrEmpty(order.RuntimeId))
        { error = "A supplied order requires a fresh runtime identity and no terminal result."; return false; }
        foreach (var current in _displayedOrders)
            if (ReferenceEquals(current, order) || string.Equals(current.RuntimeId, order.RuntimeId, StringComparison.Ordinal))
            { error = "A supplied order cannot reuse a current order instance or runtime identity."; return false; }
        return true;
    }

    private bool TryResolveSupplyOrder(PopupStoreOrder order, out PopupStoreMaterialEntry[] materials,
        out Sprite portrait, out string error)
    {
        materials = Array.Empty<PopupStoreMaterialEntry>();
        portrait = null;
        error = null;
        if (order == null) { error = "A supply order cannot be null."; return false; }
        if (!order.TryResolve(_catalog, out materials, out error)) return false;
        if (_customerVisuals == null || _customerVisuals.Length == 0)
        { error = "Authored customer visuals are required."; return false; }
        var customers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var visual in _customerVisuals)
        {
            if (visual == null || string.IsNullOrWhiteSpace(visual.CustomerId) || visual.Sprite == null
                || !customers.Add(visual.CustomerId))
            { error = "Customer visuals require distinct IDs and non-null sprites."; return false; }
            if (string.Equals(visual.CustomerId, order.CustomerId, StringComparison.Ordinal)) portrait = visual.Sprite;
        }
        if (portrait == null) { error = "Missing authored customer visual: " + order.CustomerId; return false; }
        return true;
    }

    private static bool SameView(SlotView current, SlotView previous)
    {
        if (current == null || previous == null || current.Customer != previous.Customer
            || current.Frame != previous.Frame || current.Icons.Length != previous.Icons.Length) return false;
        for (int i = 0; i < current.Icons.Length; i++)
            if (current.Icons[i] != previous.Icons[i]) return false;
        return true;
    }

    private void PrepareEntryView(SlotView view, Sprite portrait, IReadOnlyList<PopupStoreMaterialEntry> materials)
    {
        HideViews(new[] { view });
        var resolved = new PopupStoreMaterialEntry[materials.Count];
        for (int i = 0; i < resolved.Length; i++) resolved[i] = materials[i];
        ShowOrder(view, portrait, resolved);
        view.Customer.gameObject.SetActive(false);
        view.Frame.gameObject.SetActive(false);
    }

    /// <summary>Reads the committed identity even while the popup is hidden and its display snapshot is cleared.</summary>
    public bool TryGetCommittedCustomerBinding(PopupStorePackingReceipt receipt, out RectTransform target, out string reason)
    {
        target = null;
        reason = null;
        if (receipt == null || !receipt.Success || string.IsNullOrEmpty(receipt.ReceiptId)
            || string.IsNullOrEmpty(receipt.OrderId) || string.IsNullOrEmpty(receipt.CustomerId))
        { reason = "A successful receipt with its original order and customer identity is required."; return false; }
        int slot = receipt.SlotIndex;
        if (slot < 0 || slot >= _packedDeliveryTargets.Length
            || _sampleOrders == null || slot >= _sampleOrders.Length || _slots == null || slot >= _slots.Length)
        { reason = "The committed receipt slot is no longer available."; return false; }

        var binding = _packedDeliveryTargets[slot];
        var order = _sampleOrders[slot];
        if (binding == null || order == null || !ReferenceEquals(order, binding.Order)
            || !string.Equals(receipt.CustomerId, order.CustomerId, StringComparison.Ordinal)
            || !string.Equals(receipt.OrderId, order.RuntimeId, StringComparison.Ordinal)
            || !order.IsPacked || !ReferenceEquals(order.PackingReceipt, receipt)
            || !ReferenceEquals(binding.Receipt, receipt))
        { reason = "The original committed order or receipt identity has changed."; return false; }

        var image = binding.Customer;
        var popup = GetComponent<UIPopupStore>();
        if (image == null || _slots[slot] == null || _slots[slot].CustomerImage != image
            || !Owned(image) || popup == null || image.GetComponentInParent<UIPopupStore>(true) != popup)
        { reason = "The original committed customer image has changed or left this popup."; return false; }
        target = image.rectTransform;
        return true;
    }

    /// <summary>Reads the original packed recipient; never rematches, fulfils or changes an order.</summary>
    public bool TryGetPackedDeliveryTarget(PopupStorePackingReceipt receipt, out RectTransform target, out string reason)
    {
        target = null;
        reason = null;
        var popup = GetComponent<UIPopupStore>();
        if (!isActiveAndEnabled || !IsReady || popup == null || !popup.isActiveAndEnabled)
        { reason = "The order display and its popup must be active and ready."; return false; }
        if (receipt == null || !receipt.Success || string.IsNullOrEmpty(receipt.ReceiptId)
            || string.IsNullOrEmpty(receipt.OrderId) || string.IsNullOrEmpty(receipt.CustomerId))
        { reason = "A successful receipt with its original order and customer identity is required."; return false; }

        int slot = receipt.SlotIndex;
        if (slot < 0 || slot >= DisplayedCount || slot >= _packedDeliveryTargets.Length
            || _sampleOrders == null || slot >= _sampleOrders.Length
            || slot >= _displayedOrders.Length || slot >= _displayedOrderIds.Length || slot >= _displayedCustomerIds.Length
            || _slots == null || slot >= _slots.Length || _lastViews == null || slot >= _lastViews.Length)
        { reason = "The receipt slot is not a currently displayed order slot."; return false; }

        var binding = _packedDeliveryTargets[slot];
        var order = _displayedOrders[slot];
        if (binding == null || order == null || !ReferenceEquals(_sampleOrders[slot], order)
            || !ReferenceEquals(binding.Order, order))
        { reason = "The original packed order has been replaced or is no longer bound to this slot."; return false; }
        if (!string.Equals(receipt.CustomerId, order.CustomerId, StringComparison.Ordinal)
            || !string.Equals(receipt.CustomerId, _displayedCustomerIds[slot], StringComparison.Ordinal)
            || !string.Equals(receipt.OrderId, order.RuntimeId, StringComparison.Ordinal)
            || !string.Equals(receipt.OrderId, _displayedOrderIds[slot], StringComparison.Ordinal))
        { reason = "The receipt customer or order identity no longer matches the displayed slot."; return false; }
        if (!order.IsPacked || !ReferenceEquals(order.PackingReceipt, receipt) || !ReferenceEquals(binding.Receipt, receipt))
        { reason = "The receipt is not the exact successful packing result bound to this order."; return false; }

        var image = binding.Customer;
        if (image == null || _slots[slot] == null || _lastViews[slot] == null
            || _slots[slot].CustomerImage != image || _lastViews[slot].Customer != image)
        { reason = "The packed customer's original image binding has changed."; return false; }
        if (!image.isActiveAndEnabled || image.sprite == null || !Owned(image)
            || image.GetComponentInParent<UIPopupStore>(true) != popup)
        { reason = "The packed customer's image is inactive, missing its sprite or outside this popup."; return false; }

        target = image.rectTransform;
        return true;
    }

    /// <summary>Compares the displayed snapshot as material counts without selecting a recipient or changing either side.</summary>
    public PopupStoreExactMatchResult QueryExactMatches(PopupStoreSalesCounter counter)
    {
        var popup = GetComponent<UIPopupStore>();
        if (!isActiveAndEnabled || !IsReady || popup == null || !popup.isActiveAndEnabled
            || counter == null || !counter.isActiveAndEnabled || !counter.IsReady
            || counter.GetComponentInParent<UIPopupStore>(true) != popup)
            return PopupStoreExactMatchResult.Empty;

        var materials = counter.Materials;
        if (_displayedMaterials.Length == 0 || _displayedMaterials.Length > 3
            || materials.Count < 3 || materials.Count > 5 || _catalog == null
            || !_catalog.TryGetRegisteredKinds(out var registered)) return PopupStoreExactMatchResult.Empty;
        List<PopupStoreExactOrderCandidate> candidates = null;
        for (int i = 0; i < _displayedMaterials.Length; i++)
            if (PopupStoreUnorderedOrderMatch.MatchesRegisteredOrder(registered, GetDisplayedMaterials(i), materials))
            {
                if (candidates == null) candidates = new List<PopupStoreExactOrderCandidate>(3);
                candidates.Add(new PopupStoreExactOrderCandidate(i, _displayedCustomerIds[i], _displayedOrderIds[i]));
            }
        if (candidates == null) return PopupStoreExactMatchResult.Empty;
        return new PopupStoreExactMatchResult(candidates);
    }

    /// <summary>Only blocks a combination whose matching orders have expired; it does not change other packing UX.</summary>
    public bool HasExpiredExactMatch(PopupStoreSalesCounter counter)
    {
        var popup = GetComponent<UIPopupStore>();
        if (!isActiveAndEnabled || !IsReady || popup == null || !popup.isActiveAndEnabled
            || counter == null || !counter.isActiveAndEnabled || !counter.IsReady
            || counter.GetComponentInParent<UIPopupStore>(true) != popup
            || QueryExactMatches(counter).Kind != PopupStoreExactMatchKind.None) return false;

        for (int i = 0; i < _displayedOrders.Length; i++)
            if (TryGetEntryBinding(i, out var order, out _) && order.IsExpired && !order.IsPacked
                && order.TryResolve(_catalog, out var liveMaterials, out _)
                && PopupStoreExactOrderMatch.IsExact(_catalog, _displayedMaterials[i], liveMaterials)
                && PopupStoreUnorderedOrderMatch.IsExact(_catalog, liveMaterials, counter.Materials)) return true;
        return false;
    }

    internal bool BeginPackingLock()
    {
        if (_packingLocked || !isActiveAndEnabled || !IsReady) return false;
        _packingLocked = true;
        _packingSelectionMade = false;
        _packingSelectionTimer = null;
        return true;
    }

    internal void EndPackingLock()
    {
        _packingLocked = false;
        _packingSelectionMade = false;
        _packingSelectionTimer = null;
        if (isActiveAndEnabled && !IsReady) Refresh();
    }

    /// <summary>Selects once from the settled local candidates; ties use the authored left-to-right slot order.</summary>
    internal bool TrySelectPackingCandidate(PopupStoreExactMatchResult matches,
        out PopupStoreExactOrderCandidate candidate)
    {
        candidate = default;
        if (!_packingLocked || !isActiveAndEnabled || !IsReady || matches == null) return false;
        if (_packingSelectionMade)
        {
            candidate = _packingSelection;
            return ContainsCandidate(matches, candidate);
        }
        // This also protects callers of the internal commit boundary, which may not have passed
        // through Packing.CanPack. Settle once, then read every candidate at that same clock point.
        var clock = GetComponent<PopupStoreBusinessClock>();
        if (clock == null || !clock.isActiveAndEnabled || !clock.CanCommitPacking
            || !_packingLocked || !isActiveAndEnabled || !IsReady) return false;
        if (_packingSelectionMade)
        {
            candidate = _packingSelection;
            return ContainsCandidate(matches, candidate);
        }
        bool found = false;
        double shortest = double.PositiveInfinity;
        foreach (var possible in matches.Candidates)
        {
            if (!TryGetEntryBinding(possible.SlotIndex, out var order, out _)
                || order.IsPacked || order.IsExpired || order.RuntimeId != possible.OrderId
                || order.CustomerId != possible.CustomerId || GetDisplayedMaterials(possible.SlotIndex).Count == 0
                || !TryReadPackingPatience(possible.SlotIndex, order, out double remaining)) continue;
            if (!found || remaining < shortest || (remaining == shortest && possible.SlotIndex < candidate.SlotIndex))
            {
                found = true;
                shortest = remaining;
                candidate = possible;
            }
        }
        if (found)
        {
            _packingSelection = candidate;
            _packingSelectionMade = true;
            _packingSelectionTimer = GetComponent<PopupStoreCustomerPatience>()?.GetTimer(candidate.SlotIndex);
        }
        return found;
    }

    internal bool TryCommitPacking(PopupStoreSalesCounter counter, PopupStoreExactOrderCandidate candidate,
        out PopupStorePackingReceipt receipt)
    {
        receipt = null;
        if (!_packingLocked || !CurrentOrdersMatchSnapshot()) return false;
        var current = QueryExactMatches(counter);
        // The internal commit boundary applies the same priority even when invoked directly.
        // Once a recipient is selected, no retry inside this lock may select a different one.
        if (!TrySelectPackingCandidate(current, out var lockedCandidate)
            || !SameCandidate(lockedCandidate, candidate) || !ContainsCandidate(current, candidate)) return false;
        var selected = candidate;
        int slot = selected.SlotIndex;
        if (_sampleOrders == null || slot < 0 || slot >= _sampleOrders.Length
            || !ReferenceEquals(_sampleOrders[slot], _displayedOrders[slot])) return false;
        var order = _displayedOrders[slot];
        // An Inspector/data edit that has not reached the displayed snapshot must not fulfil an old order.
        if (order.IsPacked || order.IsExpired || order.RuntimeId != selected.OrderId || order.CustomerId != selected.CustomerId
            || !order.TryResolve(_catalog, out var liveMaterials, out _)
            || !PopupStoreUnorderedOrderMatch.IsExact(_catalog, liveMaterials, counter.Materials)
            || !SelectedPatienceIsCurrent(slot, order)) return false;

        // Sample the deadline again after validation, immediately before creating or consuming anything.
        var clock = GetComponent<PopupStoreBusinessClock>();
        if (clock == null || !clock.isActiveAndEnabled || !clock.CanCommitPacking) return false;

        // That clock read can synchronously expire an order or close/rebind this popup. Recheck the
        // exact transaction after settlement, before either a receipt or material consumption exists.
        if (!_packingLocked || !isActiveAndEnabled || !IsReady || !CurrentOrdersMatchSnapshot()
            || !TryGetEntryBinding(slot, out var settledOrder, out _) || !ReferenceEquals(settledOrder, order)
            || order.IsPacked || order.IsExpired || order.RuntimeId != selected.OrderId
            || order.CustomerId != selected.CustomerId || !SelectedPatienceIsCurrent(slot, order)) return false;
        var settledMatches = QueryExactMatches(counter);
        if (!ContainsCandidate(settledMatches, selected)) return false;
        var prepared = new PopupStorePackingReceipt(selected.OrderId, slot, selected.CustomerId, counter.Materials);
        // No events, layout changes or callbacks between these two state changes.
        if (!counter.ConsumePackingMaterialsSilently()) return false;
        order.CommitPacking(prepared);
        _packedDeliveryTargets[slot] = new PackedDeliveryTarget(order, prepared, _lastViews[slot].Customer);
        receipt = prepared;
        return true;
    }

    private static bool ContainsCandidate(PopupStoreExactMatchResult matches, PopupStoreExactOrderCandidate candidate)
    {
        foreach (var current in matches.Candidates)
            if (SameCandidate(current, candidate)) return true;
        return false;
    }

    private static bool SameCandidate(PopupStoreExactOrderCandidate left, PopupStoreExactOrderCandidate right)
        => left.SlotIndex == right.SlotIndex && left.OrderId == right.OrderId && left.CustomerId == right.CustomerId;

    private bool SelectedPatienceIsCurrent(int slotIndex, PopupStoreOrder order)
        => ReferenceEquals(GetComponent<PopupStoreCustomerPatience>()?.GetTimer(slotIndex), _packingSelectionTimer)
            && TryReadPackingPatience(slotIndex, order, out _);

    private bool TryReadPackingPatience(int slotIndex, PopupStoreOrder order, out double remaining)
    {
        remaining = double.PositiveInfinity;
        var patience = GetComponent<PopupStoreCustomerPatience>();
        var timer = patience != null ? patience.GetTimer(slotIndex) : null;
        // Pure EditMode fixtures predate patience. Their absent timers have an explicit slot-only
        // tie policy; actual Play always requires a current, active timer from this popup.
        if (timer == null)
        {
            if (Application.isPlaying) return false;
            // A missing timer among other active timers is broken state, not a pure model fixture.
            if (patience != null)
                for (int i = 0; i < 3; i++) if (patience.GetTimer(i) != null) return false;
            return true;
        }
        if (patience == null || !patience.isActiveAndEnabled || !patience.IsReady || !timer.IsRunning || timer.IsExpired
            || !ReferenceEquals(timer.Order, order) || timer.OrderId != order.RuntimeId
            || timer.CustomerId != order.CustomerId || timer.SlotIndex != slotIndex || !patience.IsCurrent(timer)
            || double.IsNaN(timer.RemainingPatience) || double.IsInfinity(timer.RemainingPatience)
            || timer.RemainingPatience <= 0) return false;
        remaining = timer.RemainingPatience;
        return true;
    }

    private bool CurrentOrdersMatchSnapshot()
    {
        if (_sampleOrders == null || _sampleOrders.Length != _displayedOrders.Length) return false;
        for (int i = 0; i < _sampleOrders.Length; i++)
        {
            var order = _sampleOrders[i];
            if (order == null || !ReferenceEquals(order, _displayedOrders[i])
                || order.CustomerId != _displayedCustomerIds[i] || order.RuntimeId != _displayedOrderIds[i]
                || !order.TryResolve(_catalog, out var live, out _)
                || !PopupStoreExactOrderMatch.IsExact(_catalog, _displayedMaterials[i], live)) return false;
        }
        return true;
    }

    internal void PublishPackingCompleted()
    {
        if (IsReady && isActiveAndEnabled)
            for (int i = 0; i < _displayedOrders.Length; i++)
                if (_displayedOrders[i].IsPacked || _displayedOrders[i].IsExpired) HideCompletedOrder(_lastViews[i]);
        // State is already committed. One observer failure cannot prevent the remaining UI updates.
        var handlers = Refreshed;
        if (handlers == null) return;
        foreach (Action handler in handlers.GetInvocationList())
            try { handler(); }
            catch (Exception exception) { Debug.LogException(exception, this); }
    }

    public bool Refresh()
    {
        using var marker = RefreshMarker.Auto();
        if (_packingLocked) return IsReady;
        IsReady = false;
        DisplayedCount = 0;
        _displayedMaterials = Array.Empty<IReadOnlyList<PopupStoreMaterialEntry>>();
        _displayedCustomerIds = Array.Empty<string>();
        _displayedOrders = Array.Empty<PopupStoreOrder>();
        _displayedOrderIds = Array.Empty<string>();
        var views = CaptureViews(out string error);
        if (error != null) return Reject(error, views);
        if (!TryResolveOrders(out var resolved, out var portraits, out error)) return Reject(error, views);

        HideViews(_lastViews);
        HideViews(views);
        _lastViews = views;
        for (int i = 0; i < resolved.Length; i++) ShowOrder(views[i], portraits[i], resolved[i]);
        _displayedMaterials = new IReadOnlyList<PopupStoreMaterialEntry>[resolved.Length];
        _displayedCustomerIds = new string[resolved.Length];
        _displayedOrders = new PopupStoreOrder[resolved.Length];
        _displayedOrderIds = new string[resolved.Length];
        for (int i = 0; i < resolved.Length; i++)
        {
            _displayedMaterials[i] = Array.AsReadOnly((PopupStoreMaterialEntry[])resolved[i].Clone());
            _displayedCustomerIds[i] = _sampleOrders[i].CustomerId;
            _displayedOrders[i] = _sampleOrders[i];
            _displayedOrderIds[i] = _sampleOrders[i].EnsureRuntimeId();
            if (_sampleOrders[i].IsPacked || _sampleOrders[i].IsExpired) HideCompletedOrder(views[i]);
        }
        DisplayedCount = resolved.Length;
        IsReady = true;
        _lastError = null;
        GetComponent<PopupStoreCustomerEntrance>()?.SynchronizeOrders();
        ApplyCustomerEntryState(false);
        Refreshed?.Invoke();
        return true;
    }

    [ContextMenu("Refresh Orders")]
    private void RefreshOrders() => Refresh();

#if UNITY_EDITOR
    [ContextMenu("Diagnostics/Log Exact Order Matches (Play Mode)")]
    private void LogExactOrderMatches()
    {
        var popup = GetComponent<UIPopupStore>();
        var counters = popup != null ? popup.GetComponentsInChildren<PopupStoreSalesCounter>(true) : null;
        if (!Application.isPlaying || !isActiveAndEnabled || !IsReady || popup == null
            || !popup.isActiveAndEnabled || counters == null || counters.Length != 1
            || !counters[0].isActiveAndEnabled || !counters[0].IsReady)
        {
            Debug.Log("POPUP_STORE_EXACT_MATCH: unavailable; use the active, ready popup in Play Mode.", this);
            return;
        }

        var counter = counters[0];
        var result = QueryExactMatches(counter);
        var text = new System.Text.StringBuilder("POPUP_STORE_EXACT_MATCH: popup=")
            .Append(popup.GetInstanceID()).Append("; counter=[");
        for (int i = 0; i < counter.Materials.Count; i++)
        {
            if (i != 0) text.Append(", ");
            text.Append(counter.Materials[i].Kind).Append(':').Append(counter.Materials[i].Id);
        }
        text.Append("]; displayed=").Append(DisplayedCount).Append("; result=").Append(result.Kind)
            .Append("; count=").Append(result.Candidates.Count).Append("; candidates=[");
        for (int i = 0; i < result.Candidates.Count; i++)
        {
            if (i != 0) text.Append(", ");
            text.Append("slot=").Append(result.Candidates[i].SlotIndex)
                .Append('/').Append(result.Candidates[i].CustomerId);
        }
        Debug.Log(text.Append(']').ToString(), this);
    }
#endif

    private SlotView[] CaptureViews(out string error)
    {
        error = null;
        var views = new SlotView[_slots != null ? _slots.Length : 0];
        if (_slots == null || _slots.Length != 3)
            error = "Exactly three authored order slots are required.";
        if (_slots == null) return views;
        var uniqueImages = new HashSet<Image>();
        var uniquePlaces = new HashSet<Transform>();
        for (int i = 0; i < _slots.Length; i++)
        {
            var slot = _slots[i];
            if (!TryCapture(slot, out views[i]))
            { if (error == null) error = "Each order slot requires its own customer, frame and five child material icons."; continue; }
            var view = views[i];
            if (!uniquePlaces.Add(view.Frame.transform.parent) || !uniqueImages.Add(view.Customer)
                || !uniqueImages.Add(view.Frame))
                if (error == null) error = "Order slots cannot share a customer place or image references.";
            foreach (var icon in view.Icons)
                if (!uniqueImages.Add(icon) && error == null) error = "Material icons must be distinct across all order slots.";
            if (view.Frame.sprite == null && error == null) error = "Every order frame needs its authored sprite.";
        }
        if (!Positive(_iconSize.x) || !Positive(_iconSize.y) || !NonNegative(_spacing)
            || !NonNegative(_padding.x) || !NonNegative(_padding.y))
        { if (error == null) error = "Icon size must be positive; spacing and padding must be non-negative."; }
        if (error == null)
            foreach (var view in views)
                if (!Positive(view.Frame.rectTransform.rect.width - _padding.x * 2 - _spacing * 4)
                    || !Positive(view.Frame.rectTransform.rect.height - _padding.y * 2))
                { error = "Each order frame must have positive inner space for five material icons."; break; }
        return views;
    }

    private bool TryCapture(PopupStoreOrderSlot slot, out SlotView view)
    {
        view = null;
        if (slot == null || !Owned(slot.CustomerImage) || !Owned(slot.OrderFrame)
            || slot.CustomerImage == slot.OrderFrame || slot.CustomerImage.transform.parent == null
            || !CustomerBelongsToPlace(slot.CustomerImage, slot.OrderFrame.transform.parent)
            || slot.OrderFrame.transform.parent.parent != transform
            || slot.MaterialIcons == null || slot.MaterialIcons.Count != 5) return false;
        var icons = new Image[5];
        for (int i = 0; i < icons.Length; i++)
        {
            var icon = slot.MaterialIcons[i];
            if (!Owned(icon) || icon.transform.parent != slot.OrderFrame.transform) return false;
            icons[i] = icon;
        }
        view = new SlotView { Customer = slot.CustomerImage, Frame = slot.OrderFrame, Icons = icons };
        return true;
    }

    private static bool CustomerBelongsToPlace(Image portrait, Transform place)
    {
        if (portrait == null || place == null || portrait.transform.parent == null) return false;
        if (portrait.transform.parent == place) return true;
        var clip = portrait.transform.parent.GetComponent<PopupStoreCustomerVisualClip>();
        return clip != null && clip.Owns(portrait, place);
    }

    private bool TryResolveOrders(out PopupStoreMaterialEntry[][] resolved, out Sprite[] portraits, out string error)
    {
        resolved = Array.Empty<PopupStoreMaterialEntry[]>();
        portraits = Array.Empty<Sprite>();
        error = null;
        if (_catalog == null)
        { error = "The approved material catalog is required."; return false; }
        if (!_catalog.TryValidate(out error)) return false;
        if (_sampleOrders == null || _sampleOrders.Length > 3)
        { error = "Sample orders must be a non-null array containing zero to three orders."; return false; }
        if (_customerVisuals == null || _customerVisuals.Length == 0)
        { error = "Authored customer visuals are required."; return false; }
        var customers = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        foreach (var visual in _customerVisuals)
        {
            if (visual == null || string.IsNullOrWhiteSpace(visual.CustomerId) || visual.Sprite == null
                || customers.ContainsKey(visual.CustomerId))
            { error = "Customer visuals require distinct IDs and non-null sprites."; return false; }
            customers.Add(visual.CustomerId, visual.Sprite);
        }
        var entries = new PopupStoreMaterialEntry[_sampleOrders.Length][];
        var sprites = new Sprite[_sampleOrders.Length];
        for (int i = 0; i < _sampleOrders.Length; i++)
        {
            var order = _sampleOrders[i];
            if (order == null)
            { error = "Sample orders cannot contain a null order."; return false; }
            if (!order.TryResolve(_catalog, out entries[i], out error)) return false;
            if (!customers.TryGetValue(order.CustomerId, out sprites[i]))
            { error = "Missing authored customer visual: " + order.CustomerId; return false; }
        }
        resolved = entries;
        portraits = sprites;
        return true;
    }

    private void ShowOrder(SlotView view, Sprite portrait, PopupStoreMaterialEntry[] materials)
    {
        view.Customer.sprite = portrait;
        view.Customer.preserveAspect = true;
        view.Customer.raycastTarget = false;
        view.Customer.gameObject.SetActive(true);
        var entrance = GetComponent<PopupStoreCustomerEntrance>();
        if (entrance == null || !entrance.ControlsOrders) PopupStoreCustomerVisualClip.Prepare(view.Customer);
        view.Frame.raycastTarget = false;
        view.Frame.gameObject.SetActive(true);

        Vector2 inner = view.Frame.rectTransform.rect.size - _padding * 2;
        float scale = Mathf.Min(1, (inner.x - _spacing * (materials.Length - 1)) / (_iconSize.x * materials.Length), inner.y / _iconSize.y);
        Vector2 size = _iconSize * scale;
        float width = size.x * materials.Length + _spacing * (materials.Length - 1);
        for (int i = 0; i < materials.Length; i++)
        {
            var icon = view.Icons[i];
            var rect = icon.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.pivot = new Vector2(.5f, .5f);
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            rect.sizeDelta = size;
            rect.anchoredPosition = new Vector2(-width * .5f + size.x * .5f + i * (size.x + _spacing), 0);
            icon.sprite = materials[i].Sprite;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            icon.gameObject.SetActive(true);
        }
        view.Frame.GetComponent<PopupStoreOrderVisualLayout>()?.Apply(view.Icons, _padding);
    }

    private bool Reject(string error, SlotView[] views)
    {
        _displayedMaterials = Array.Empty<IReadOnlyList<PopupStoreMaterialEntry>>();
        _displayedCustomerIds = Array.Empty<string>();
        _displayedOrders = Array.Empty<PopupStoreOrder>();
        _displayedOrderIds = Array.Empty<string>();
        HideViews(_lastViews);
        HideViews(views);
        if (_lastError != error) Debug.LogError("PopupStoreOrderDisplay: " + error, this);
        _lastError = error;
        Refreshed?.Invoke();
        return false;
    }

    private void HideViews(SlotView[] views)
    {
        if (views == null) return;
        foreach (var view in views)
        {
            if (view == null) continue;
            if (Owned(view.Customer)) { view.Customer.sprite = null; view.Customer.gameObject.SetActive(false); }
            if (Owned(view.Frame)) view.Frame.gameObject.SetActive(false);
            foreach (var icon in view.Icons)
                if (Owned(icon)) { icon.sprite = null; icon.gameObject.SetActive(false); }
        }
    }

    private void HideCompletedOrder(SlotView view)
    {
        if (view == null) return;
        if (Owned(view.Frame)) view.Frame.gameObject.SetActive(false);
        foreach (var icon in view.Icons)
            if (Owned(icon)) { icon.sprite = null; icon.gameObject.SetActive(false); }
        // The original customer portrait remains in place; no departure or delivery is performed.
    }

    private bool Owned(Component component)
        => component != null && component.GetComponentInParent<PopupStoreOrderDisplay>(true) == this;
    private static bool Positive(float value) => value > 0 && !float.IsNaN(value) && !float.IsInfinity(value);
    private static bool NonNegative(float value) => value >= 0 && !float.IsNaN(value) && !float.IsInfinity(value);
    private void OnEnable() => Refresh();
    private void OnDisable()
    {
        HideViews(_lastViews);
        IsReady = false;
        DisplayedCount = 0;
        _displayedMaterials = Array.Empty<IReadOnlyList<PopupStoreMaterialEntry>>();
        _displayedCustomerIds = Array.Empty<string>();
        _displayedOrders = Array.Empty<PopupStoreOrder>();
        _displayedOrderIds = Array.Empty<string>();
        Refreshed?.Invoke();
    }

    private sealed class PackedDeliveryTarget
    {
        internal readonly PopupStoreOrder Order;
        internal readonly PopupStorePackingReceipt Receipt;
        internal readonly Image Customer;

        internal PackedDeliveryTarget(PopupStoreOrder order, PopupStorePackingReceipt receipt, Image customer)
        {
            Order = order;
            Receipt = receipt;
            Customer = customer;
        }
    }

    private sealed class SlotView
    {
        internal Image Customer, Frame;
        internal Image[] Icons;
    }
}
