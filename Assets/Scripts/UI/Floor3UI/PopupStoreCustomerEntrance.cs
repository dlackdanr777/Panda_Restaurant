using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;

public enum PopupStoreCustomerState { Empty, Entering, Waiting, Packed, Leaving, Expired }
public enum PopupStoreDepartureReason { None, Packed, PatienceExpired }

/// <summary>Three reusable customer slots, local to this popup instance. No restaurant AI or account storage.</summary>
[DisallowMultipleComponent]
public sealed class PopupStoreCustomerEntrance : MonoBehaviour
{
    private static readonly ProfilerMarker ValidateMarker = new ProfilerMarker("PopupStore.CustomerEntrance.Validate");
    private UIPopupStore _popup;
    private PopupStoreBusinessClock _clock;
    private PopupStoreCustomerPatience _patience;
    private UIPopupStore Popup => _popup != null ? _popup : (_popup = GetComponent<UIPopupStore>());
    private PopupStoreBusinessClock Clock => _clock != null ? _clock : (_clock = GetComponent<PopupStoreBusinessClock>());
    private PopupStoreCustomerPatience Patience => _patience != null ? _patience : (_patience = GetComponent<PopupStoreCustomerPatience>());
    [Tooltip("Disable before Play to inspect the original static sample orders.")]
    [SerializeField] private bool _automaticEntry = true;
    [SerializeField] private PopupStoreOrderDisplay _orders;
    [Tooltip("The visible popup boundary. Customers begin beyond its right edge.")]
    [SerializeField] private RectTransform _entryBoundary;
    [Tooltip("Right-edge clearance and vertical starting offset, in boundary-local UI units.")]
    [SerializeField] private Vector2 _startOffset = new Vector2(64, 0);
    [SerializeField, Min(0)] private float _entryDuration = 1.2f;
    [Tooltip("Interval between slot starts. Four seconds is a review default, not a business-session rule.")]
    [SerializeField, Min(0)] private float _entryInterval = 4;
    [SerializeField] private AnimationCurve _moveCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);
    [Header("Departure after delivery visuals end")]
    [SerializeField] private PopupStorePackingPresentation _presentation;
    [SerializeField] private RectTransform _exitBoundary;
    [Tooltip("Left-edge clearance and vertical exit offset, in boundary-local UI units.")]
    [SerializeField] private Vector2 _exitOffset = new Vector2(64, 0);
    [SerializeField, Min(0)] private float _exitDuration = 1.2f;
    [SerializeField] private AnimationCurve _exitCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);
    [Header("Complaint before departure")]
    [Tooltip("Original anger icons, each parented to its own customer portrait. Position and size are authored on their RectTransforms.")]
    [SerializeField] private Image[] _complaintIcons = new Image[3];
    [SerializeField] private bool _showComplaintIcon = true;
    [SerializeField, Min(0)] private float _complaintDuration = .6f;
    [SerializeField, Min(0)] private float _complaintPulseDuration = .15f;
    [SerializeField, Min(1)] private float _complaintPulseScale = 1.08f;
    [Header("Fixed review orders, including the first three")]
    [Tooltip("Choose before the session. Supplies the authored twenty orders without changing completed orders.")]
    [SerializeField] private bool _fixedTestSupply;
    [SerializeField] private PopupStoreOrder[] _testOrders = Array.Empty<PopupStoreOrder>();

    private readonly Slot[] _slots = new Slot[3];
    private readonly Vector3[] _corners = new Vector3[4];
    private bool _started, _initialized, _running, _appliedAutomatic;
    private float _visibleElapsed;
    private uint _visualResumeVersion;
    private string _lastError;
    private PopupStorePackingPresentation _boundPresentation;
    private readonly HashSet<string> _handledVisuals = new HashSet<string>(StringComparer.Ordinal);
    private bool _modeLatched, _supplyMode;
    private PopupStoreOrder[] _runtimeTestOrders;
    private readonly List<PopupStoreOrder> _suppliedOrders = new List<PopupStoreOrder>();
    private IReadOnlyList<PopupStoreOrder> _suppliedView;
    private float _lastEntryStartedAt = -1;
    private IPopupStorePhasePreviewSupply _editorPhaseSupply;
    private bool _editorPhasePrepared, _editorPhaseClean, _editorPhaseFaulted;
    private int _editorSuppliedInPhase;
    private readonly List<PopupStorePackingReceipt> _editorReleasedReceipts = new List<PopupStorePackingReceipt>();
    private IReadOnlyList<PopupStorePackingReceipt> _editorReleasedView;
    internal IReadOnlyList<PopupStorePackingReceipt> EditorReleasedReceipts
        => _editorReleasedView ?? (_editorReleasedView = _editorReleasedReceipts.AsReadOnly());
    internal bool EditorPhaseSupplyBound => _editorPhaseSupply != null;
    internal bool EditorPhaseSupplyFaulted => _editorPhaseFaulted;

    internal bool BindEditorPhaseSupply(IPopupStorePhasePreviewSupply supply, out string error)
    {
        error = null;
        if (supply == null || supply.Popup != Popup || _editorPhaseSupply != null
            || !isActiveAndEnabled || !IsReady || !_running || StartedEntranceCount != 0
            || _suppliedOrders.Count != 0 || _presentation == null || _presentation.HasPendingVisualWork)
        { error = "Preview supply must bind once to an untouched, ready local popup."; return false; }
        for (int i = 0; i < _slots.Length; i++)
        {
            var slot = _slots[i];
            if (!BindingMatches(i, slot) || slot.State != PopupStoreCustomerState.Empty || slot.Released
                || slot.Order.IsPacked || slot.Order.IsExpired)
            { error = "Preview supply cannot replace an entered, terminal or changed original slot."; return false; }
        }
        _editorPhaseSupply = supply;
        // Latch a distinct dynamic path. The authored twenty-order array and its runtime copy stay intact.
        _supplyMode = true;
        _editorPhaseClean = true;
        if (TryBeginEditorPhase(supply, out error)) return true;
        _editorPhaseFaulted = true;
        return false;
    }

    internal bool TryBeginEditorPhase(IPopupStorePhasePreviewSupply supply, out string error)
    {
        error = null;
        if (!EditorSupplyOwner(supply) || !_editorPhaseClean || _editorPhasePrepared || _editorPhaseFaulted
            || !isActiveAndEnabled || !IsReady || !_running || _orders == null || !_orders.IsReady
            || !Finite(supply.EntryInterval) || supply.EntryInterval < 0)
        { error = "A preview phase requires the original owner and completed local cleanup."; return false; }
        var fresh = new PopupStoreOrder[3];
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < fresh.Length; i++)
        {
            if (!BindingMatches(i, _slots[i]) || !supply.TryCreateOrder(i, out fresh[i])
                || fresh[i] == null || !supply.OwnsOrder(fresh[i]) || fresh[i].IsPacked || fresh[i].IsExpired
                || string.IsNullOrEmpty(fresh[i].RuntimeId) || !ids.Add(fresh[i].RuntimeId)
                || !_orders.TryValidateSupplyOrder(fresh[i], out error))
            { error = error ?? "A preview phase requires three valid, distinct fresh order identities."; return false; }
            foreach (var previous in _suppliedOrders)
                if (ReferenceEquals(previous, fresh[i]) || previous.RuntimeId == fresh[i].RuntimeId)
                { error = "A previous preview order identity cannot enter another phase."; return false; }
        }
        // Validate all three definitions first. No event or time advancement occurs between replacements.
        for (int i = 0; i < fresh.Length; i++)
        {
            var old = _slots[i];
            RestoreHome(old);
            if (!_orders.TryReplaceOrderForEntry(i, old.Order, fresh[i], out error)
                || !_orders.TryGetEntryBinding(i, out var bound, out var image)
                || !ReferenceEquals(bound, fresh[i]) || image != old.Image)
            {
                _editorPhaseFaulted = true;
                _running = false;
                error = error ?? "Preview replacement failed; the partial phase remains unavailable.";
                return false;
            }
            PopupStoreCustomerVisualClip.Prepare(image);
            _slots[i] = new Slot(fresh[i], image);
            HideComplaintIcon(i, _slots[i]);
        }
        _visibleElapsed = 0;
        _lastEntryStartedAt = -1;
        _editorSuppliedInPhase = 0;
        _editorPhaseClean = false;
        _editorPhasePrepared = true;
        _orders.ApplyCustomerEntryState();
        return true;
    }

    internal bool TryCleanupEditorPhase(IPopupStorePhasePreviewSupply supply, out string error)
    {
        error = null;
        if (!EditorSupplyOwner(supply) || !supply.CanCleanup || _editorPhaseFaulted
            || !isActiveAndEnabled || !IsReady || !_running || _orders == null || !_orders.IsReady)
        { error = "Preview cleanup requires its active owner in the cleanup state."; return false; }
        if (_editorPhaseClean) return true;
        if (!_editorPhasePrepared || _presentation == null || _presentation.HasPendingVisualWork)
        { error = "Preview cleanup is waiting for committed presentation work."; return false; }
        foreach (var order in _suppliedOrders)
            if (order.IsPacked && !EditorHasReleasedReceipt(order.PackingReceipt))
            { error = "Preview cleanup is waiting for exact delivered, completed and released receipt evidence."; return false; }
        for (int i = 0; i < _slots.Length; i++)
        {
            var slot = _slots[i];
            if (!BindingMatches(i, slot) || !supply.OwnsOrder(slot.Order))
            { _editorPhaseFaulted = true; error = "Preview cleanup found an order or customer identity outside the current phase."; return false; }
            if (slot.State == PopupStoreCustomerState.Leaving || slot.State == PopupStoreCustomerState.Expired)
            { error = "Preview cleanup is waiting for an existing customer departure."; return false; }
            if (slot.Order.IsPacked && (!slot.Released || !EditorHasReleasedReceipt(slot.Order.PackingReceipt)))
            { error = "A packed customer cannot be cleared before its actual release."; return false; }
        }
        // Unfinished orders are only hidden and detached from eligibility. No expiration, receipt or penalty is created.
        for (int i = 0; i < _slots.Length; i++)
        {
            var slot = _slots[i];
            HideComplaintIcon(i, slot);
            slot.State = PopupStoreCustomerState.Empty;
            slot.Released = true;
            slot.Image.gameObject.SetActive(false);
            RestoreHome(slot);
        }
        _editorPhasePrepared = false;
        _editorPhaseClean = true;
        _orders.ApplyCustomerEntryState();
        return true;
    }

    private bool EditorSupplyOwner(IPopupStorePhasePreviewSupply supply)
        => supply != null && ReferenceEquals(supply, _editorPhaseSupply)
            && supply.Popup != null && supply.Popup == Popup;

    private bool EditorHasReleasedReceipt(PopupStorePackingReceipt receipt)
    {
        foreach (var released in _editorReleasedReceipts) if (ReferenceEquals(released, receipt)) return true;
        return false;
    }

    private void RecordEditorRelease(int index, Slot slot)
    {
        if (_editorPhaseSupply == null || slot.DepartureReason != PopupStoreDepartureReason.Packed) return;
        var receipt = slot.Order.PackingReceipt;
        var packing = GetComponent<PopupStorePacking>();
        bool completed = false;
        if (receipt != null && _presentation != null)
            foreach (var outcome in _presentation.VisualOutcomes)
                if (ReferenceEquals(outcome.Receipt, receipt) && outcome.Kind == PopupStoreVisualOutcomeKind.VisualCompleted
                    && outcome.Target == slot.Image.rectTransform) { completed = true; break; }
        if (!slot.Released || slot.State != PopupStoreCustomerState.Empty || !BindingMatches(index, slot)
            || receipt == null || packing == null || !packing.IsCommittedReceipt(receipt)
            || receipt.SlotIndex != index || receipt.OrderId != slot.OrderId || receipt.CustomerId != slot.CustomerId
            || receipt.ReceiptId != slot.DepartureReceiptId || !completed
            || !_presentation.IsDeliveryCompleted(receipt.ReceiptId))
        { _editorPhaseFaulted = true; return; }
        if (!EditorHasReleasedReceipt(receipt)) _editorReleasedReceipts.Add(receipt);
    }

    private void TryStartEditorSupply()
    {
        var supply = _editorPhaseSupply;
        if (!EditorSupplyOwner(supply) || _editorPhaseFaulted || !_editorPhasePrepared || !supply.CanSupply
            || !isActiveAndEnabled || !_running || !IsReady || _orders == null || !_orders.IsReady
            || !CanStartEntry() || !Finite(supply.EntryInterval) || supply.EntryInterval < 0
            || (_editorSuppliedInPhase > 0 && _visibleElapsed - _lastEntryStartedAt < supply.EntryInterval)) return;
        int index = -1;
        if (_editorSuppliedInPhase < _slots.Length)
        {
            index = _editorSuppliedInPhase;
            var reserved = _slots[index];
            if (!BindingMatches(index, reserved) || reserved.Released || reserved.State != PopupStoreCustomerState.Empty
                || !supply.OwnsOrder(reserved.Order)) { _editorPhaseFaulted = true; return; }
        }
        else
        {
            for (int i = 0; i < _slots.Length; i++)
                if (CanReuse(i, _slots[i])) { index = i; break; }
            if (index < 0) return;
            var previous = _slots[index];
            if (!supply.TryCreateOrder(index, out var replacement) || replacement == null
                || !supply.OwnsOrder(replacement) || !_orders.TryValidateSupplyOrder(replacement, out _))
            { _editorPhaseFaulted = true; return; }
            foreach (var order in _suppliedOrders)
                if (ReferenceEquals(order, replacement) || order.RuntimeId == replacement.RuntimeId)
                { _editorPhaseFaulted = true; return; }
            if (!_orders.TryReplaceOrderForEntry(index, previous.Order, replacement, out _)
                || !_orders.TryGetEntryBinding(index, out var bound, out var image)
                || !ReferenceEquals(bound, replacement) || image != previous.Image)
            { _editorPhaseFaulted = true; return; }
            PopupStoreCustomerVisualClip.Prepare(image);
            _slots[index] = new Slot(replacement, image);
        }
        var slot = _slots[index];
        HideComplaintIcon(index, slot);
        slot.State = PopupStoreCustomerState.Entering;
        slot.Progress = 0;
        slot.StartTime = _visibleElapsed;
        if (!Position(slot, out _)) { _editorPhaseFaulted = true; return; }
        _lastEntryStartedAt = _visibleElapsed;
        _suppliedOrders.Add(slot.Order);
        _editorSuppliedInPhase++;
        StartedEntranceCount++;
        _orders.ApplyCustomerEntrySlot(index);
    }

    // The inspection mode is chosen before the session; changing it cannot resurrect released orders.
    public bool ControlsOrders => _modeLatched || _initialized || (_automaticEntry && (Application.isPlaying || _started));
    public bool IsReady { get; private set; }
    public bool IsRunning => _running;
    public int StartedEntranceCount { get; private set; }
    public int ArrivedCount { get; private set; }
    public int StartedDepartureCount { get; private set; }
    public int StartedComplaintCount { get; private set; }
    public int ReleasedCount { get; private set; }
    public int TotalTestOrderCount => (_modeLatched ? _supplyMode : _fixedTestSupply)
        ? (_runtimeTestOrders != null ? _runtimeTestOrders.Length : _testOrders?.Length ?? 0) : 0;
    public int SuppliedOrderCount => _suppliedOrders.Count;
    public int RemainingOrderCount => Mathf.Max(0, TotalTestOrderCount - SuppliedOrderCount);
    public int OccupiedSlotCount
    {
        get
        {
            int count = 0;
            foreach (var slot in _slots)
                if (slot != null && !slot.Released && !slot.Blocked
                    && (slot.State != PopupStoreCustomerState.Empty || slot.Order.IsPacked)) count++;
            return count;
        }
    }
    public int CompletedOrderCount
    {
        get
        {
            int count = 0;
            foreach (var order in _suppliedOrders) if (order.IsPacked) count++;
            return count;
        }
    }
    public bool SupplyEnded => _supplyMode && _runtimeTestOrders != null && RemainingOrderCount == 0;
    public float LastEntryStartedAt => _lastEntryStartedAt;
    public IReadOnlyList<PopupStoreOrder> SuppliedOrders
        => _suppliedView ?? (_suppliedView = _suppliedOrders.AsReadOnly());

    public PopupStoreCustomerState GetState(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= _slots.Length) return PopupStoreCustomerState.Empty;
        if (!ControlsOrders)
            return _orders != null && _orders.TryGetEntryBinding(slotIndex, out var legacy, out _)
                ? legacy.IsPacked ? PopupStoreCustomerState.Packed : PopupStoreCustomerState.Waiting
                : PopupStoreCustomerState.Empty;
        var slot = _slots[slotIndex];
        if (!IsReady || !isActiveAndEnabled || !BindingMatches(slotIndex, slot)) return PopupStoreCustomerState.Empty;
        if (slot.Released) return PopupStoreCustomerState.Empty;
        if (slot.State == PopupStoreCustomerState.Leaving) return slot.State;
        return slot.Order.IsPacked ? PopupStoreCustomerState.Packed : slot.State;
    }

    public bool IsWaiting(int slotIndex)
        => _running && GetState(slotIndex) == PopupStoreCustomerState.Waiting;

    public PopupStoreDepartureReason GetDepartureReason(int slotIndex)
        => slotIndex >= 0 && slotIndex < _slots.Length && BindingMatches(slotIndex, _slots[slotIndex])
            ? _slots[slotIndex].DepartureReason : PopupStoreDepartureReason.None;

    /// <summary>Starts only the visual departure of an already committed expiration; never creates a receipt or applies a penalty.</summary>
    public bool TryStartComplaint(PopupStorePatienceTimer timer, bool notify = true)
    {
        if (!ControlsOrders || !IsReady || !_running || !isActiveAndEnabled || timer == null
            || !timer.IsExpired || !timer.IdentityMatches || timer.Owner == null
            || timer.Owner != Patience || !timer.Owner.IsCurrent(timer)
            || timer.Clock != Clock) return false;
        int index = timer.SlotIndex;
        var slot = index >= 0 && index < _slots.Length ? _slots[index] : null;
        if (!BindingMatches(index, slot) || slot.Released || slot.State != PopupStoreCustomerState.Waiting
            || slot.DepartureReason != PopupStoreDepartureReason.None || !slot.Order.IsExpired || slot.Order.IsPacked
            || !ReferenceEquals(slot.Order, timer.Order) || slot.OrderId != timer.OrderId
            || slot.CustomerId != timer.CustomerId) return false;
        slot.ComplaintTimer = timer;
        slot.DepartureReason = PopupStoreDepartureReason.PatienceExpired;
        slot.State = PopupStoreCustomerState.Expired;
        slot.ComplaintElapsed = 0;
        slot.ExitElapsed = slot.ExitProgress = 0;
        StartedComplaintCount++;
        PopupStoreSound.Play(this, PopupStoreSoundCue.CustomerExpired, slot.Order);
        UpdateComplaintIcon(index, slot);
        if (notify) _orders.ApplyCustomerEntrySlot(index);
#if UNITY_EDITOR
        if (Application.isPlaying)
            Debug.Log("POPUP_STORE_CUSTOMER_COMPLAINT order=" + slot.OrderId + "; slot=" + index
                + "; customer=" + slot.CustomerId, this);
#endif
        return true;
    }

    public bool BeginVisibleSession()
    {
        if (!isActiveAndEnabled) return false;
        _started = true;
        SynchronizeOrders();
        if (_orders != null && _orders.IsReady) _orders.ApplyCustomerEntryState();
        return IsReady;
    }

    public void PauseVisibleSession()
    {
        _running = false;
        IsReady = false;
        UnbindPresentation();
        HideComplaintIcons();
        // Keep elapsed time, original destinations, identities and Packed data on this instance.
        if (_orders != null && _orders.IsReady) _orders.ApplyCustomerEntryState();
    }

    /// <summary>Called after OrderDisplay has resolved its snapshot, before it publishes visibility.</summary>
    public void SynchronizeOrders()
    {
        if (!ControlsOrders)
        {
            UnbindPresentation();
            RestoreHomes();
            _running = false;
            IsReady = false;
            _appliedAutomatic = false;
            HideComplaintIcons();
            return;
        }
        _started = true;
        _appliedAutomatic = true;
        IsReady = false;
        _running = false;
        if (!isActiveAndEnabled || _orders == null || !_orders.IsReady) return;
        if (!Validate(out string error)) { Report(error); return; }
        if (!_modeLatched) { _supplyMode = _fixedTestSupply; _modeLatched = true; }
        if (_supplyMode && _runtimeTestOrders == null && !InitializeSupply(out error))
        { Report(error); return; }
        BindPresentation();
        if (!_initialized)
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_orders.TryGetEntryBinding(i, out var order, out var image)) continue;
                PopupStoreCustomerVisualClip.Prepare(image);
                var slot = new Slot(order, image);
                _slots[i] = slot;
                for (int j = 0; j < i; j++)
                    if (_slots[j] != null && (ReferenceEquals(_slots[j].Order, order) || _slots[j].OrderId == slot.OrderId))
                    { Cancel(i, slot, "One order identity cannot occupy two entrance slots."); break; }
            }
            _initialized = true;
        }
        IsReady = true;
        _running = true;
        _lastError = null;
        for (int i = 0; i < _slots.Length; i++)
        {
            var slot = _slots[i];
            if (slot == null || slot.Blocked) continue;
            if (!BindingMatches(i, slot)) { Cancel(i, slot, "The original customer/order/image binding changed."); continue; }
            if (!Position(slot, out error)) Cancel(i, slot, error);
            UpdateComplaintIcon(i, slot);
        }
        // Includes closed/cancelled receipts. This is a visual cleanup, never a second delivery or sale.
        foreach (var outcome in _presentation.VisualOutcomes) TryStartDeparture(outcome);
    }

    public void TickEntrance(float unscaledDelta)
    {
        if (!ControlsOrders)
        {
            if (_appliedAutomatic)
            {
                SynchronizeOrders();
                if (_orders != null && _orders.IsReady) _orders.ApplyCustomerEntryState();
            }
            return;
        }
        if (!isActiveAndEnabled || !_running || _orders == null || !_orders.IsReady) return;
        if (!Finite(unscaledDelta) || unscaledDelta < 0 || !Validate(out string error))
        {
            Report("Entrance delta and settings must be finite and non-negative.");
            PauseVisibleSession();
            return;
        }
        var clock = Clock;
        // Preserve the whole movement timeline while the popup context is paused. Ended is
        // deliberately allowed: previously committed deliveries and departures must finish.
        if (clock == null || !clock.CanAdvanceVisuals) return;
        _visibleElapsed += unscaledDelta;
        if (!Finite(_visibleElapsed))
        { Report("Entrance elapsed time must remain finite."); PauseVisibleSession(); return; }
        bool changed = false;
        for (int i = 0; i < _slots.Length; i++)
        {
            if (!clock.CanAdvanceVisuals) break;
            if (_supplyMode && (!isActiveAndEnabled || !_running || !IsReady || !_orders.IsReady)) break;
            var slot = _slots[i];
            if (slot == null || slot.Blocked) continue;
            if (!BindingMatches(i, slot))
            { Cancel(i, slot, "The original customer/order/image binding changed."); NotifySlotChanged(i, ref changed); continue; }
            if (slot.Released) continue;
            float departureDelta = unscaledDelta;
            if (slot.DepartureReason == PopupStoreDepartureReason.PatienceExpired)
            {
                if (!ComplaintIdentityMatches(i, slot))
                { Cancel(i, slot, "The expired order identity changed before complaint departure completed."); NotifySlotChanged(i, ref changed); continue; }
                // Closing/background pause freezes this animation. A committed complaint still finishes after closing time.
                if (!CanAdvanceComplaint()) { UpdateComplaintIcon(i, slot); continue; }
                float previous = slot.ComplaintElapsed;
                slot.ComplaintElapsed += unscaledDelta;
                if (slot.State == PopupStoreCustomerState.Expired)
                {
                    if (slot.ComplaintElapsed < _complaintDuration) { UpdateComplaintIcon(i, slot); continue; }
                    departureDelta = Mathf.Max(0, unscaledDelta - Mathf.Max(0, _complaintDuration - previous));
                    slot.State = PopupStoreCustomerState.Leaving;
                    StartedDepartureCount++;
                    NotifySlotChanged(i, ref changed);
#if UNITY_EDITOR
                    if (Application.isPlaying)
                        Debug.Log("POPUP_STORE_CUSTOMER_LEAVING reason=PatienceExpired; order=" + slot.OrderId
                            + "; slot=" + i + "; customer=" + slot.CustomerId, this);
#endif
                    if (!isActiveAndEnabled || !_running || !IsReady || !_orders.IsReady) break;
                }
                UpdateComplaintIcon(i, slot);
            }
            if (slot.State == PopupStoreCustomerState.Leaving)
            {
                slot.ExitElapsed += departureDelta;
                slot.ExitProgress = _exitDuration > 0 ? Mathf.Clamp01(slot.ExitElapsed / _exitDuration) : 1;
                if (!PositionDeparture(slot, out error))
                { Cancel(i, slot, error); NotifySlotChanged(i, ref changed); continue; }
                if (slot.ExitProgress >= 1)
                {
                    slot.Released = true;
                    slot.State = PopupStoreCustomerState.Empty;
                    ReleasedCount++;
                    RecordEditorRelease(i, slot);
                    HideComplaintIcon(i, slot);
                    // Hide before resetting the reusable transform. Completed order history remains intact.
                    slot.Image.gameObject.SetActive(false);
                    RestoreHome(slot);
                    NotifySlotChanged(i, ref changed);
#if UNITY_EDITOR
                    if (Application.isPlaying)
                        Debug.Log("POPUP_STORE_CUSTOMER_RELEASED receipt=" + slot.DepartureReceiptId
                            + "; slot=" + i + "; customer=" + slot.CustomerId + "; order=" + slot.OrderId
                            + "; reason=" + slot.DepartureReason, this);
#endif
                }
                continue;
            }
            if (slot.Order.IsPacked) continue;
            if (!_supplyMode && slot.State == PopupStoreCustomerState.Empty && _visibleElapsed >= i * _entryInterval
                && CanStartEntry())
            {
                slot.State = PopupStoreCustomerState.Entering;
                slot.StartTime = i * _entryInterval;
                StartedEntranceCount++;
                changed = true;
            }
            if (slot.State == PopupStoreCustomerState.Entering)
            {
                slot.Progress = _entryDuration > 0 ? Mathf.Clamp01((_visibleElapsed - slot.StartTime) / _entryDuration) : 1;
                if (!Position(slot, out error))
                { Cancel(i, slot, error); NotifySlotChanged(i, ref changed); continue; }
                if (slot.Progress >= 1)
                {
                    slot.State = PopupStoreCustomerState.Waiting;
                    ArrivedCount++;
                    PopupStoreSound.Play(this, PopupStoreSoundCue.OrderShown, slot.Order);
                    NotifySlotChanged(i, ref changed);
#if UNITY_EDITOR
                    if (Application.isPlaying)
                        Debug.Log("POPUP_STORE_CUSTOMER_ARRIVED slot=" + i + "; customer=" + slot.CustomerId + "; order=" + slot.OrderId, this);
#endif
                }
            }
        }
        if (_supplyMode) TryStartNextSupply();
        // Existing progress refreshes without feedback. Arrival never calls TryPack or mutates the counter.
        if (changed) _orders.ApplyCustomerEntryState();
    }

    private void NotifySlotChanged(int index, ref bool anyChanged)
    {
        if (_supplyMode) _orders.ApplyCustomerEntrySlot(index);
        else anyChanged = true;
    }

    private bool InitializeSupply(out string error)
    {
        error = null;
        if (_testOrders == null || _testOrders.Length != 20)
        { error = "Fixed test supply requires exactly twenty authored orders, including the first three."; return false; }
        var counts = new int[3];
        for (int i = 0; i < _testOrders.Length; i++)
        {
            var order = _testOrders[i];
            if (!_orders.TryValidateSupplyOrder(order, out error)) return false;
            counts[order.PlushIds.Count - 1]++;
            for (int j = 0; j < i; j++)
                if (SameMaterials(order, _testOrders[j]))
                { error = "Fixed test orders require distinct exact material sequences to avoid simultaneous matches."; return false; }
        }
        if (counts[0] != 8 || counts[1] != 8 || counts[2] != 4)
        { error = "Fixed test supply requires eight one-plush, eight two-plush and four three-plush orders."; return false; }
        var runtime = new PopupStoreOrder[_testOrders.Length];
        for (int i = 0; i < runtime.Length; i++) runtime[i] = _testOrders[i].CreateRuntimeCopy();
        if (!_orders.TryInitializeSupply(new[] { runtime[0], runtime[1], runtime[2] }, out error)) return false;
        _runtimeTestOrders = runtime;
        return true;
    }

    private static bool SameMaterials(PopupStoreOrder left, PopupStoreOrder right)
    {
        if (left.PlushIds.Count != right.PlushIds.Count || left.BoxId != right.BoxId || left.RibbonId != right.RibbonId) return false;
        for (int i = 0; i < left.PlushIds.Count; i++)
            if (!string.Equals(left.PlushIds[i], right.PlushIds[i], StringComparison.Ordinal)) return false;
        return true;
    }

    private void TryStartNextSupply()
    {
        if (_editorPhaseSupply != null) { TryStartEditorSupply(); return; }
        if (!isActiveAndEnabled || !_running || !IsReady || _orders == null || !_orders.IsReady
            || !CanStartEntry() || _runtimeTestOrders == null || SupplyEnded
            || (_suppliedOrders.Count > 0 && _visibleElapsed - _lastEntryStartedAt < _entryInterval)) return;
        int next = _suppliedOrders.Count;
        int index = -1;
        if (next < _slots.Length)
        {
            var reserved = _slots[next];
            if (reserved == null || reserved.Blocked || reserved.Released
                || reserved.State != PopupStoreCustomerState.Empty || !BindingMatches(next, reserved)
                || !ReferenceEquals(reserved.Order, _runtimeTestOrders[next])) return;
            index = next;
        }
        else
        {
            for (int i = 0; i < _slots.Length; i++)
                if (CanReuse(i, _slots[i])) { index = i; break; }
            if (index < 0) return;
            var previous = _slots[index];
            var replacement = _runtimeTestOrders[next];
            if (!_orders.TryReplaceOrderForEntry(index, previous.Order, replacement, out string error))
            { Report(error); return; }
            if (!_orders.TryGetEntryBinding(index, out var bound, out var image)
                || !ReferenceEquals(bound, replacement) || image != previous.Image)
            { Report("A supplied order must retain its original customer image slot."); PauseVisibleSession(); return; }
            PopupStoreCustomerVisualClip.Prepare(image);
            _slots[index] = new Slot(replacement, image);
        }
        var slot = _slots[index];
        HideComplaintIcon(index, slot);
        slot.State = PopupStoreCustomerState.Entering;
        slot.Progress = 0;
        slot.StartTime = _visibleElapsed;
        if (!Position(slot, out string positionError))
        {
            Cancel(index, slot, positionError);
            _orders.ApplyCustomerEntrySlot(index);
            return;
        }
        _lastEntryStartedAt = _visibleElapsed;
        _suppliedOrders.Add(slot.Order);
        StartedEntranceCount++;
        _orders.ApplyCustomerEntrySlot(index);
#if UNITY_EDITOR
        if (Application.isPlaying)
            Debug.Log("POPUP_STORE_CUSTOMER_SUPPLIED number=" + SuppliedOrderCount + "; total=" + TotalTestOrderCount + "; slot=" + index
                + "; customer=" + slot.CustomerId + "; order=" + slot.OrderId, this);
#endif
    }

    private bool CanStartEntry()
    {
        if (_editorPhaseSupply != null && (_editorPhaseFaulted || !_editorPhasePrepared
            || !EditorSupplyOwner(_editorPhaseSupply) || !_editorPhaseSupply.CanSupply)) return false;
        var clock = Clock;
        return clock != null && clock.isActiveAndEnabled && clock.CanStartCustomerEntry;
    }

    private bool CanReuse(int index, Slot slot)
    {
        if (slot == null || !slot.Released || slot.Blocked || slot.State != PopupStoreCustomerState.Empty
            || !BindingMatches(index, slot) || slot.Image.gameObject.activeSelf
            || (slot.Image.rectTransform.anchoredPosition3D - slot.Home).sqrMagnitude > .0001f) return false;
        if (slot.DepartureReason == PopupStoreDepartureReason.PatienceExpired)
            // Empty notification intentionally clears Patience's live slot. This retained timer was
            // authenticated when the complaint began and must still identify this released order.
            return ComplaintIdentityMatches(index, slot, false) && string.IsNullOrEmpty(slot.DepartureReceiptId);
        if (slot.DepartureReason != PopupStoreDepartureReason.Packed || !slot.Order.IsPacked
            || string.IsNullOrEmpty(slot.DepartureReceiptId) || !_handledVisuals.Contains(slot.DepartureReceiptId)) return false;
        foreach (var outcome in _presentation.VisualOutcomes)
            if (ReferenceEquals(outcome.Receipt, slot.Order.PackingReceipt)
                && outcome.Receipt.ReceiptId == slot.DepartureReceiptId && outcome.Target == slot.Image.rectTransform) return true;
        return false;
    }

    private bool BindingMatches(int index, Slot slot)
    {
        if (slot == null || slot.Blocked || _orders == null
            || !_orders.TryGetEntryBinding(index, out var order, out var image)) return false;
        return ReferenceEquals(order, slot.Order) && image == slot.Image
            && order.RuntimeId == slot.OrderId && order.CustomerId == slot.CustomerId
            && image.enabled && image.sprite == slot.Sprite && image.transform.parent == slot.Parent;
    }

    private bool ComplaintIdentityMatches(int index, Slot slot, bool requireCurrentTimer = true)
    {
        var timer = slot?.ComplaintTimer;
        return timer != null && slot.DepartureReason == PopupStoreDepartureReason.PatienceExpired
            && slot.Order.IsExpired && !slot.Order.IsPacked && timer.IsExpired && timer.IdentityMatches
            && timer.SlotIndex == index && ReferenceEquals(timer.Order, slot.Order)
            && timer.OrderId == slot.OrderId && timer.CustomerId == slot.CustomerId
            && timer.Owner != null && timer.Owner == Patience
            && (requireCurrentTimer ? timer.Owner.IsCurrent(timer) : slot.Released && slot.State == PopupStoreCustomerState.Empty)
            && timer.Clock == Clock;
    }

    private bool CanAdvanceComplaint()
    {
        var clock = Clock;
        return clock != null && clock.isActiveAndEnabled && clock.CanAdvanceVisuals
            && (clock.State == PopupStoreBusinessState.Running || clock.State == PopupStoreBusinessState.Ended);
    }

    private Image OwnedComplaintIcon(int index, Slot slot)
    {
        if (_complaintIcons == null || index < 0 || index >= _complaintIcons.Length) return null;
        var icon = _complaintIcons[index];
        var portrait = slot?.Image;
        if (portrait == null && _orders != null && index < _orders.Slots.Count)
            portrait = _orders.Slots[index]?.CustomerImage;
        return icon != null && portrait != null && icon != portrait
            && icon.transform.parent == portrait.transform
            && icon.GetComponentInParent<UIPopupStore>(true) == Popup ? icon : null;
    }

    private void UpdateComplaintIcon(int index, Slot slot)
    {
        var icon = OwnedComplaintIcon(index, slot);
        if (icon == null) return;
        bool visible = _showComplaintIcon && isActiveAndEnabled && _running && IsReady
            && slot != null && !slot.Blocked && !slot.Released && ComplaintIdentityMatches(index, slot)
            && (slot.State == PopupStoreCustomerState.Expired || slot.State == PopupStoreCustomerState.Leaving);
        if (!visible) { HideComplaintIcon(index, slot); return; }
        if (slot.ComplaintIcon != icon)
        {
            slot.ComplaintIcon = icon;
            slot.ComplaintIconScale = icon.rectTransform.localScale;
        }
        float phase = _complaintPulseDuration > 0 ? Mathf.Clamp01(slot.ComplaintElapsed / _complaintPulseDuration) : 1;
        float scale = Mathf.Lerp(1, _complaintPulseScale, Mathf.Sin(phase * Mathf.PI));
        icon.rectTransform.localScale = slot.ComplaintIconScale * scale;
        if (!icon.gameObject.activeSelf) icon.gameObject.SetActive(true);
    }

    private void HideComplaintIcon(int index, Slot slot)
    {
        var icon = OwnedComplaintIcon(index, slot);
        if (icon == null) return;
        if (icon.gameObject.activeSelf) icon.gameObject.SetActive(false);
        if (slot != null && slot.ComplaintIcon == icon) icon.rectTransform.localScale = slot.ComplaintIconScale;
    }

    private void HideComplaintIcons()
    {
        for (int i = 0; i < _slots.Length; i++) HideComplaintIcon(i, _slots[i]);
    }

    private bool Position(Slot slot, out string error)
    {
        error = null;
        var rect = slot.Image.rectTransform;
        if (slot.Released) { RestoreHome(slot); return true; }
        if (slot.State == PopupStoreCustomerState.Leaving) return PositionDeparture(slot, out error);
        if (slot.Order.IsPacked || slot.State == PopupStoreCustomerState.Waiting || slot.State == PopupStoreCustomerState.Expired)
        { rect.anchoredPosition3D = slot.Home; return true; }
        // Resolve the authored anchored destination again after layout/CanvasScaler changes.
        rect.anchoredPosition3D = slot.Home;
        Vector3 destination = rect.localPosition;
        rect.GetWorldCorners(_corners);
        float leftEdge = float.PositiveInfinity;
        foreach (var corner in _corners) leftEdge = Mathf.Min(leftEdge, _entryBoundary.InverseTransformPoint(corner).x);
        float distance = Mathf.Max(0, _entryBoundary.rect.xMax + _startOffset.x - leftEdge);
        Vector3 offset = slot.Parent.InverseTransformVector(_entryBoundary.TransformVector(new Vector3(distance, _startOffset.y, 0)));
        float travel = slot.Progress <= 0 ? 0 : slot.Progress >= 1 ? 1 : _moveCurve.Evaluate(slot.Progress);
        if (!Finite(distance) || !Finite(travel) || !Finite(offset.x) || !Finite(offset.y) || !Finite(offset.z))
        { error = "Entrance positions and curve output must be finite."; return false; }
        rect.localPosition = Vector3.Lerp(destination + offset, destination, Mathf.Clamp01(travel));
        return true;
    }

    private bool PositionDeparture(Slot slot, out string error)
    {
        error = null;
        var rect = slot.Image.rectTransform;
        rect.anchoredPosition3D = slot.Home;
        Vector3 origin = rect.localPosition;
        rect.GetWorldCorners(_corners);
        float rightEdge = float.NegativeInfinity;
        foreach (var corner in _corners) rightEdge = Mathf.Max(rightEdge, _exitBoundary.InverseTransformPoint(corner).x);
        float distance = Mathf.Min(0, _exitBoundary.rect.xMin - _exitOffset.x - rightEdge);
        Vector3 offset = slot.Parent.InverseTransformVector(_exitBoundary.TransformVector(new Vector3(distance, _exitOffset.y, 0)));
        float travel = slot.ExitProgress <= 0 ? 0 : slot.ExitProgress >= 1 ? 1 : _exitCurve.Evaluate(slot.ExitProgress);
        if (!Finite(distance) || !Finite(travel) || !Finite(offset.x) || !Finite(offset.y) || !Finite(offset.z))
        { error = "Departure positions and curve output must be finite."; return false; }
        rect.localPosition = Vector3.Lerp(origin, origin + offset, Mathf.Clamp01(travel));
        return true;
    }

    private void BindPresentation()
    {
        if (_boundPresentation == _presentation) return;
        UnbindPresentation();
        _boundPresentation = _presentation;
        _boundPresentation.VisualEnded += HandleVisualEnded;
    }

    private void UnbindPresentation()
    {
        if (_boundPresentation != null) _boundPresentation.VisualEnded -= HandleVisualEnded;
        _boundPresentation = null;
    }

    private void HandleVisualEnded(PopupStoreVisualOutcome outcome)
    {
        // Closing can run after other components' OnDisable. Recover cancellations only on rebind.
        if (outcome == null || outcome.Kind != PopupStoreVisualOutcomeKind.VisualCompleted) return;
        if (TryStartDeparture(outcome))
        {
            if (_supplyMode) _orders.ApplyCustomerEntrySlot(outcome.Receipt.SlotIndex);
            else _orders.ApplyCustomerEntryState();
        }
    }

    private bool TryStartDeparture(PopupStoreVisualOutcome outcome)
    {
        if (!ControlsOrders || !IsReady || !_running || !isActiveAndEnabled || outcome == null
            || outcome.Receipt == null || _presentation == null) return false;
        bool recorded = false;
        foreach (var terminal in _presentation.VisualOutcomes)
            if (ReferenceEquals(terminal, outcome)) { recorded = true; break; }
        var receipt = outcome.Receipt;
        if (!recorded || string.IsNullOrEmpty(receipt.ReceiptId) || !_handledVisuals.Add(receipt.ReceiptId)) return false;
        int index = receipt.SlotIndex;
        var slot = index >= 0 && index < _slots.Length ? _slots[index] : null;
        string reason = null;
        if (!BindingMatches(index, slot) || slot.Released || slot.State != PopupStoreCustomerState.Waiting
            || !slot.Order.IsPacked || !ReferenceEquals(slot.Order.PackingReceipt, receipt)
            || slot.OrderId != receipt.OrderId || slot.CustomerId != receipt.CustomerId)
            reason = "Receipt no longer identifies the original packed customer/order/slot.";
        else if (!_orders.TryGetCommittedCustomerBinding(receipt, out var current, out reason))
            reason = reason ?? "The original committed customer binding is unavailable.";
        else if (outcome.Target == null || current != outcome.Target || current != slot.Image.rectTransform)
            reason = "The delivered customer rectangle is not the original slot image.";
        if (reason != null)
        {
            // Only a current owned transaction can fault this preview. Old outcomes remain harmless.
            if (_editorPhaseSupply != null && slot != null
                && _editorPhaseSupply.OwnsOrder(slot.Order)
                && ReferenceEquals(slot.Order.PackingReceipt, receipt)
                && GetComponent<PopupStorePacking>()?.IsCommittedReceipt(receipt) == true)
                _editorPhaseFaulted = true;
            Debug.LogWarning("POPUP_STORE_DEPARTURE_REJECTED receipt=" + receipt.ReceiptId
                + "; slot=" + index + "; reason=" + reason, this);
            return false;
        }
        slot.DepartureReceiptId = receipt.ReceiptId;
        slot.DepartureReason = PopupStoreDepartureReason.Packed;
        HideComplaintIcon(index, slot);
        slot.State = PopupStoreCustomerState.Leaving;
        slot.ExitElapsed = 0;
        slot.ExitProgress = 0;
        StartedDepartureCount++;
        if (outcome.Kind == PopupStoreVisualOutcomeKind.VisualCompleted)
            PopupStoreSound.Play(this, PopupStoreSoundCue.CustomerSatisfied, receipt);
#if UNITY_EDITOR
        if (Application.isPlaying)
            Debug.Log("POPUP_STORE_CUSTOMER_LEAVING receipt=" + receipt.ReceiptId + "; slot=" + index
                + "; customer=" + slot.CustomerId + "; outcome=" + outcome.Kind, this);
#endif
        return true;
    }

    private bool Validate(out string error)
    {
        error = null;
        using var marker = ValidateMarker.Auto();
        var popup = Popup;
        if (popup == null || _orders == null || _orders.gameObject != gameObject || _entryBoundary == null
            || _entryBoundary.GetComponentInParent<UIPopupStore>(true) != popup
            || _presentation == null || _presentation.gameObject != gameObject || _exitBoundary == null
            || (_exitBoundary != _entryBoundary && _exitBoundary.GetComponentInParent<UIPopupStore>(true) != popup))
            error = "Entrance orders and visible boundary must belong to this popup.";
        else if (!Finite(_entryDuration) || _entryDuration < 0 || !Finite(_entryInterval) || _entryInterval < 0
            || !Finite(_startOffset.x) || _startOffset.x < 0 || !Finite(_startOffset.y)
            || !Finite(_entryBoundary.rect.width) || _entryBoundary.rect.width <= 0
            || _moveCurve == null || _moveCurve.length == 0
            || !Finite(_exitDuration) || _exitDuration < 0 || !Finite(_exitOffset.x) || _exitOffset.x < 0
            || !Finite(_exitOffset.y) || !Finite(_exitBoundary.rect.width) || _exitBoundary.rect.width <= 0
            || _exitCurve == null || _exitCurve.length == 0
            || !Finite(_complaintDuration) || _complaintDuration < 0
            || !Finite(_complaintPulseDuration) || _complaintPulseDuration < 0
            || !Finite(_complaintPulseScale) || _complaintPulseScale < 1)
            error = "Entrance requires a positive boundary width and finite duration, interval, offset and curve.";
        else if (!PopupStoreCurve.HasFiniteKeys(_moveCurve)) error = "Entrance curve keys must be finite.";
        else if (!PopupStoreCurve.HasFiniteKeys(_exitCurve)) error = "Departure curve keys must be finite.";
        return error == null;
    }

    private void Cancel(int index, Slot slot, string reason)
    {
        // A rejected active preview binding is a fault, not an empty reusable slot or unfinished cleanup.
        if (_editorPhaseSupply != null) _editorPhaseFaulted = true;
        if (slot.Blocked) return;
        slot.Blocked = true;
        slot.State = PopupStoreCustomerState.Empty;
        HideComplaintIcon(index, slot);
        RestoreHome(slot);
        Debug.LogWarning("POPUP_STORE_ENTRY_CANCELLED slot=" + index + "; reason=" + reason, this);
    }

    private void RestoreHomes() { foreach (var slot in _slots) RestoreHome(slot); }
    private void RestoreHome(Slot slot)
    {
        if (slot != null && slot.Image != null && slot.Image.transform.parent == slot.Parent
            && slot.Image.GetComponentInParent<UIPopupStore>(true) == Popup)
            slot.Image.rectTransform.anchoredPosition3D = slot.Home;
    }
    private void Report(string error)
    {
        if (_lastError == error) return;
        _lastError = error;
        Debug.LogError("PopupStoreCustomerEntrance: " + error, this);
    }
    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
#if UNITY_EDITOR
    [ContextMenu("Inspect Fixed Test Supply")]
    private void InspectFixedTestSupply()
    {
        var assigned = new List<string>();
        for (int i = 0; i < _slots.Length; i++)
            if (_slots[i] != null) assigned.Add(i + ":" + _slots[i].OrderId + ":" + GetState(i));
        Debug.Log("POPUP_STORE_SUPPLY total=" + TotalTestOrderCount + "; supplied=" + SuppliedOrderCount
            + "; remaining=" + RemainingOrderCount + "; occupied=" + OccupiedSlotCount
            + "; completed=" + CompletedOrderCount + "; ended=" + SupplyEnded
            + "; assigned=[" + string.Join(",", assigned) + "]", this);
    }
#endif
    private void OnEnable() { if (Application.isPlaying) BeginVisibleSession(); }
    private void OnDisable() => PauseVisibleSession();
    private void OnDestroy() => UnbindPresentation();
    private void Update()
    {
        if (!Application.isPlaying) return;
        var clock = Clock;
        if (clock != null)
            TickEntrance(clock.FilterAutomaticVisualDelta(Time.unscaledDeltaTime, ref _visualResumeVersion));
    }

    private sealed class Slot
    {
        internal readonly PopupStoreOrder Order;
        internal readonly string OrderId, CustomerId;
        internal readonly Image Image;
        internal readonly Sprite Sprite;
        internal readonly Transform Parent;
        internal readonly Vector3 Home;
        internal PopupStoreCustomerState State;
        internal float Progress, StartTime;
        internal bool Blocked;
        internal bool Released;
        internal float ExitElapsed, ExitProgress;
        internal string DepartureReceiptId;
        internal PopupStoreDepartureReason DepartureReason;
        internal PopupStorePatienceTimer ComplaintTimer;
        internal float ComplaintElapsed;
        internal Image ComplaintIcon;
        internal Vector3 ComplaintIconScale;
        internal Slot(PopupStoreOrder order, Image image)
        {
            Order = order; OrderId = order.RuntimeId; CustomerId = order.CustomerId;
            Image = image; Sprite = image.sprite; Parent = image.transform.parent;
            Home = image.rectTransform.anchoredPosition3D;
        }
    }
}
