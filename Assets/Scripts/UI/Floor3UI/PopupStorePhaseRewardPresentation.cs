using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;

public enum PopupStorePhaseRewardVisualState { Hidden, Rising, AwaitingTap, Opening, Revealed, Confirming, Confirmed }

/// <summary>A local presentation receipt. It does not calculate, draw, grant or persist any reward.</summary>
public sealed class PopupStorePhaseRewardVisualSession
{
    public object ResultIdentity { get; private set; }
    public int Amount { get; private set; }
    public PopupStorePhaseRewardVisualState State { get; private set; }
    public double Elapsed { get; private set; }
    public int BeginCount { get; private set; }
    public int OpenCount { get; private set; }
    public int ConfirmCount { get; private set; }

    public bool TryBegin(object resultIdentity, int amount)
    {
        if (resultIdentity == null || amount < 0) return false;
        if (ResultIdentity != null)
            return ReferenceEquals(ResultIdentity, resultIdentity) && Amount == amount
                && State != PopupStorePhaseRewardVisualState.Confirmed;
        ResultIdentity = resultIdentity; Amount = amount; BeginCount++;
        State = PopupStorePhaseRewardVisualState.Rising; Elapsed = 0;
        return true;
    }

    public bool Advance(double delta, double riseDuration, double openingDuration)
    {
        if (!Finite(delta) || delta < 0 || !Finite(riseDuration) || riseDuration <= 0
            || !Finite(openingDuration) || openingDuration <= 0) return false;
        if (State == PopupStorePhaseRewardVisualState.Rising)
        {
            Elapsed = Math.Min(riseDuration, Elapsed + delta);
            if (Elapsed >= riseDuration) { State = PopupStorePhaseRewardVisualState.AwaitingTap; Elapsed = 0; }
        }
        else if (State == PopupStorePhaseRewardVisualState.AwaitingTap)
            Elapsed = (Elapsed + delta) % 1024d;
        else if (State == PopupStorePhaseRewardVisualState.Opening)
        {
            Elapsed = Math.Min(openingDuration, Elapsed + delta);
            if (Elapsed >= openingDuration) { State = PopupStorePhaseRewardVisualState.Revealed; Elapsed = openingDuration; }
        }
        return true;
    }

    public bool TryOpen()
    {
        if (State != PopupStorePhaseRewardVisualState.AwaitingTap) return false;
        State = PopupStorePhaseRewardVisualState.Opening; Elapsed = 0; OpenCount++;
        return true;
    }

    public bool TryReserveConfirmation()
    {
        if (State != PopupStorePhaseRewardVisualState.Revealed) return false;
        State = PopupStorePhaseRewardVisualState.Confirming;
        return true;
    }

    public void CompleteConfirmation(bool accepted)
    {
        if (State != PopupStorePhaseRewardVisualState.Confirming) return;
        State = accepted ? PopupStorePhaseRewardVisualState.Confirmed : PopupStorePhaseRewardVisualState.Revealed;
        if (accepted) ConfirmCount++;
    }

    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}

/// <summary>Editor-only authored overlay. Its owner supplies a fixed local amount and the shared visual delta.</summary>
[DisallowMultipleComponent]
public sealed class PopupStorePhaseRewardPresentation : MonoBehaviour
{
    private static readonly ProfilerMarker RenderMarker = new ProfilerMarker("PopupStore.PhaseReward.Render");
    private const int MaxDiamonds = 24;
    private static readonly Vector2[] DiamondDirections = BuildDirections();
    private readonly HashSet<Image> _images = new HashSet<Image>();
#if UNITY_EDITOR
    internal int RenderCount { get; private set; }
#endif

    private static Vector2[] BuildDirections()
    {
        var directions = new Vector2[MaxDiamonds];
        for (int i = 0; i < directions.Length; i++)
        {
            float angle = (i * 137.50776f + 12f) * Mathf.Deg2Rad;
            directions[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
        return directions;
    }

    [Header("Dedicated reward controls")]
    [SerializeField] private CanvasGroup _overlay;
    [SerializeField] private Image _boxImage;
    [SerializeField] private Button _boxButton;
    [SerializeField] private Image _boomImage;
    [SerializeField] private AnimationClip _boomClip;
    [SerializeField] private Sprite[] _boomFrames = Array.Empty<Sprite>();
    [SerializeField] private float[] _boomFrameTimes = Array.Empty<float>();
    [SerializeField] private AnimationCurve _boomAlphaCurve;
    [SerializeField] private Image[] _diamondImages = Array.Empty<Image>();
    [SerializeField] private Image _centralDiamond;
    [SerializeField] private TMP_Text _tapText;
    [SerializeField] private TMP_Text _amountText;
    [SerializeField] private TMP_Text _disclaimerText;
    [SerializeField] private Button _confirmButton;
    [Header("Authored layout and timing")]
    [SerializeField] private Vector2 _riseFrom = new Vector2(0, -780);
    [SerializeField] private Vector2 _restPosition = new Vector2(0, 45);
    [SerializeField, Min(.01f)] private float _riseDuration = .7f;
    [SerializeField, Min(.01f)] private float _openingDuration = .85f;
    [SerializeField, Min(.01f)] private float _pulsePeriod = 1.3f;
    [SerializeField, Range(0, .15f)] private float _pulseScale = .045f;
    [SerializeField, Range(0, 10)] private float _idleTilt = 2.5f;
    [SerializeField, Min(1)] private float _burstRadius = 300;
    [SerializeField] private AnimationCurve _riseCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);

    private readonly PopupStorePhaseRewardVisualSession _session = new PopupStorePhaseRewardVisualSession();
    private PopupStoreBusinessClock _clock;
    private Func<bool> _close;
    private Sprite _shownSprite;
    private string _disclaimer;
    private bool _visible;
    private bool _listenersBound;
    private bool _suppressAcquisitionSounds;
    private uint _resumeVersion;
    public PopupStorePhaseRewardVisualSession Session => _session;
    public PopupStorePhaseRewardVisualState State => _session.State;
    public int BeginCount => _session.BeginCount;
    public int OpenCount => _session.OpenCount;
    public int ConfirmCount => _session.ConfirmCount;
    public bool IsVisible => _visible && isActiveAndEnabled && _overlay != null && _overlay.alpha > 0;
    public Sprite DisplayedSprite => _shownSprite;
    public int Amount => _session.Amount;
    public string LastError { get; private set; }
    public float RiseDuration => _riseDuration;
    public float OpeningDuration => _openingDuration;

    public bool BindClock(PopupStoreBusinessClock clock)
    {
        if (clock == null || !transform.IsChildOf(clock.transform) || (_clock != null && _clock != clock))
            return Reject("Reward presentation needs its original popup-local clock.");
        _clock = clock; _resumeVersion = clock.VisualResumeVersion;
        return true;
    }

    public bool Begin(object resultIdentity, Sprite gradeSprite, int amount, string disclaimer, Func<bool> closeCallback)
        => BeginCore(resultIdentity, gradeSprite, amount, disclaimer, closeCallback, false);

    internal bool BeginAccountConfirmed(PopupStorePhasePreview owner, PopupStorePhaseResult result,
        Sprite gradeSprite, int amount, Func<bool> closeCallback)
    {
        if (owner == null || !transform.IsChildOf(owner.transform) || !owner.AccountClaimConfirmed
            || !ReferenceEquals(owner.Session?.FinalResult, result) || owner.AccountConfirmedDiamonds != amount)
            return Reject("Account reward visuals require this owner's confirmed saved result.");
        return BeginCore(result, gradeSprite, amount, "보상 수령 완료", closeCallback, true);
    }

    internal bool BeginAccountRecovery(PopupStoreAccountRecoveryPresentation owner, Sprite gradeSprite, Func<bool> closeCallback)
    {
        if (owner == null || !transform.IsChildOf(owner.transform) || !owner.IsConfirmed
            || !owner.Snapshot.EligibleReward || owner.Reward != this) return Reject("Saved reward confirmation is required.");
        // Recovery may describe a reward already claimed in an earlier view or login.
        // Its confirmation contract does not prove a new grant, so it stays acquisition-silent.
        return BeginCore(owner.Snapshot, gradeSprite, owner.Snapshot.Diamonds, "보상 수령 완료", closeCallback, true, true);
    }

    // Presentation only; reward confirmation, amount, visibility and session identity remain in BeginCore.
    public void SetDisclaimerCaption(string disclaimer)
    {
        PopupStoreEnglishPresentation.Bind(_disclaimerText, disclaimer);
    }

    private bool BeginCore(object resultIdentity, Sprite gradeSprite, int amount, string disclaimer,
        Func<bool> closeCallback, bool accountConfirmed, bool suppressAcquisitionSounds = false)
    {
        if (!ValidateConfiguration(out string error)) return Reject(error);
        if (_clock == null || !isActiveAndEnabled || resultIdentity == null || gradeSprite == null
            || amount < 0 || string.IsNullOrWhiteSpace(disclaimer) || (!accountConfirmed && !disclaimer.Contains("미지급")) || closeCallback == null
            || !IsApprovedBox(gradeSprite)) return Reject("An owned final result, approved box and explicit unpaid amount are required.");
        if (_session.ResultIdentity != null && (!ReferenceEquals(_session.ResultIdentity, resultIdentity)
            || _shownSprite != gradeSprite || _session.Amount != amount || _disclaimer != disclaimer))
            return Reject("An observed reward presentation cannot be rebound to another result or payload.");
        int previousBeginCount = _session.BeginCount;
        if (!_session.TryBegin(resultIdentity, amount)) return false;
        bool firstPresentation = _session.BeginCount > previousBeginCount;
        if (firstPresentation) _suppressAcquisitionSounds = suppressAcquisitionSounds;
        if (_shownSprite == null)
        {
            _shownSprite = gradeSprite; _disclaimer = disclaimer; _close = closeCallback;
            _amountText.text = "+" + amount.ToString(CultureInfo.InvariantCulture) + "D";
            SetDisclaimerCaption(disclaimer);
        }
        BindListeners(); _visible = true; LastError = null; Render();
        if (firstPresentation && !_suppressAcquisitionSounds)
            PopupStoreSound.Play(this, PopupStoreSoundCue.RewardAppeared, resultIdentity);
        return true;
    }

    public void Tick(float delta, bool contextAlreadyFiltered = false)
        => TickCore(delta, contextAlreadyFiltered, false);

    internal void TickFromPanel(float delta) => TickCore(delta, true, true);

    private void TickCore(float delta, bool contextAlreadyFiltered, bool allowResume)
    {
        if (!Finite(delta) || delta < 0) { Reject("Reward presentation delta must be finite and non-negative."); return; }
        if (!isActiveAndEnabled || _clock == null || !_clock.CanAdvanceVisuals) return;
        if (!_visible && (!allowResume || !CanResume)) return;
        if (!ValidateConfiguration(out string error)) { Reject(error); HidePresentation(); return; }
        _visible = true;
        if (!contextAlreadyFiltered && Application.isPlaying)
            delta = _clock.FilterAutomaticVisualDelta(delta, ref _resumeVersion);
        var previousState = State;
        _session.Advance(delta, _riseDuration, _openingDuration);
        Render();
        if (previousState == PopupStorePhaseRewardVisualState.Opening
            && State == PopupStorePhaseRewardVisualState.Revealed && !_suppressAcquisitionSounds && _session.Amount > 0)
            PopupStoreSound.Play(this, PopupStoreSoundCue.DiamondsShown, _session.ResultIdentity);
    }

    public bool TryOpen()
    {
        if (!CanReceiveInput() || !_session.TryOpen()) return false;
        if (!_suppressAcquisitionSounds)
            PopupStoreSound.Play(this, PopupStoreSoundCue.RewardOpen, _session.ResultIdentity);
        Render(); Log("OPEN"); return true;
    }

    public bool TryConfirm()
    {
        if (!CanReceiveInput() || _close == null || !_session.TryReserveConfirmation()) return false;
        Render();
        bool accepted = false;
        try { accepted = _close(); }
        catch (Exception exception) { LastError = "Reward confirmation failed: " + exception.Message; }
        _session.CompleteConfirmation(accepted);
        if (accepted) { Log("CONFIRMED"); HidePresentation(); }
        else Render();
        return accepted;
    }

    public void HidePresentation()
    {
        _visible = false;
        if (Own(_overlay)) { _overlay.alpha = 0; _overlay.interactable = false; _overlay.blocksRaycasts = false; }
        if (Own(_boxButton)) _boxButton.interactable = false;
        if (Own(_confirmButton)) _confirmButton.interactable = false;
    }

    public bool ResumePresentation()
    {
        if (!CanResume || !isActiveAndEnabled || !ValidateConfiguration(out _)) return false;
        _visible = true; Render(); return true;
    }

    private bool CanResume => _session.ResultIdentity != null && State != PopupStorePhaseRewardVisualState.Confirmed;

    public bool ValidateConfiguration(out string error)
    {
        error = null;
        if ((_clock != null && GetComponentInParent<PopupStoreBusinessClock>(true) != _clock)
            || !Own(_overlay) || _overlay.gameObject != gameObject || !Own(_boxImage) || !Own(_boxButton) || !Own(_boomImage)
            || !Own(_centralDiamond) || !Own(_tapText) || !Own(_amountText) || !Own(_disclaimerText)
            || !Own(_confirmButton) || _boxButton.gameObject != _boxImage.gameObject
            || _boxButton.targetGraphic != _boxImage || _boxButton == _confirmButton
            || _boxButton.onClick.GetPersistentEventCount() != 0 || _confirmButton.onClick.GetPersistentEventCount() != 0
            || _amountText == _disclaimerText || _amountText == _tapText || _tapText == _disclaimerText
            || _boxImage == _boomImage || _boxImage == _centralDiamond || _boomImage == _centralDiamond)
            error = "Reward controls must be separate local authored references without persistent callbacks.";
        // AddEvent can change the same clip in place; reference and length cannot prove it stayed event-free.
        else if (_boomClip == null || _boomClip.length <= 0 || _boomClip.events.Length != 0 || _centralDiamond.sprite == null
            || _diamondImages == null || _diamondImages.Length < 6 || _diamondImages.Length > MaxDiamonds)
            error = "Original boom and bounded authored diamond visuals are required.";
        else if (!ValidateBoomFrames())
            error = "Original boom sprite keys, times and alpha curve are required.";
        else if (!Finite(_riseDuration) || _riseDuration <= 0 || !Finite(_openingDuration) || _openingDuration <= 0
            || !Finite(_pulsePeriod) || _pulsePeriod <= 0 || !Finite(_pulseScale) || _pulseScale < 0 || _pulseScale > .15f
            || !Finite(_idleTilt) || _idleTilt < 0 || _idleTilt > 10 || !Finite(_burstRadius) || _burstRadius <= 0
            || !Finite(_riseFrom.x) || !Finite(_riseFrom.y) || !Finite(_restPosition.x) || !Finite(_restPosition.y)
            || _riseCurve == null || _riseCurve.length < 2)
            error = "Reward visual settings must be finite with positive durations.";
        else
        {
            _images.Clear();
            _images.Add(_boxImage); _images.Add(_boomImage); _images.Add(_centralDiamond);
            foreach (Image image in _diamondImages)
                if (!Own(image) || image.sprite == null || !_images.Add(image))
                { error = "Each authored diamond needs a distinct local image and original sprite."; break; }
            if (!PopupStoreCurve.HasFiniteKeys(_riseCurve)) error = "Reward rise curve contains a non-finite key.";
        }
        return error == null;
    }

    private void Render()
    {
        if (!_visible || _overlay == null) return;
        using var marker = RenderMarker.Auto();
#if UNITY_EDITOR
        RenderCount++;
#endif
        if (_overlay.alpha != 1) _overlay.alpha = 1;
        if (!_overlay.ignoreParentGroups) _overlay.ignoreParentGroups = true;
        if (!_overlay.interactable) _overlay.interactable = true;
        if (!_overlay.blocksRaycasts) _overlay.blocksRaycasts = true;
        var parent = transform.parent;
        if (parent != null && transform.GetSiblingIndex() != parent.childCount - 1) transform.SetAsLastSibling();
        bool awaiting = State == PopupStorePhaseRewardVisualState.AwaitingTap;
        bool opening = State == PopupStorePhaseRewardVisualState.Opening;
        bool revealed = State == PopupStorePhaseRewardVisualState.Revealed || State == PopupStorePhaseRewardVisualState.Confirming;
        float t = Mathf.Clamp01((float)(_session.Elapsed / _openingDuration));
        var boxRect = _boxImage.rectTransform;
        if (_boxImage.sprite != _shownSprite) _boxImage.sprite = _shownSprite;
        if (!_boxImage.preserveAspect) _boxImage.preserveAspect = true;
        bool showBox = !revealed && (!opening || t < .23f);
        if (_boxImage.enabled != showBox) _boxImage.enabled = showBox;
        if (_boxImage.raycastTarget != awaiting) _boxImage.raycastTarget = awaiting;
        bool canOpen = awaiting && _clock != null && _clock.CanAdvanceVisuals;
        if (_boxButton.interactable != canOpen) _boxButton.interactable = canOpen;
        var position = _restPosition;
        var scale = Vector3.one;
        var rotation = Quaternion.identity;
        if (State == PopupStorePhaseRewardVisualState.Rising)
        {
            float progress = Mathf.Clamp01((float)(_session.Elapsed / _riseDuration));
            float eased = _riseCurve.Evaluate(progress);
            if (!Finite(eased)) { Reject("Reward rise curve returned a non-finite value."); HidePresentation(); return; }
            position = Vector2.LerpUnclamped(_riseFrom, _restPosition, Mathf.Clamp01(eased));
            scale = Vector3.one * Mathf.Lerp(.72f, 1, Mathf.Clamp01(eased));
        }
        else if (awaiting)
        {
            float wave = Mathf.Sin((float)_session.Elapsed * Mathf.PI * 2 / _pulsePeriod);
            scale = Vector3.one * (1 + _pulseScale * wave);
            rotation = Quaternion.Euler(0, 0, _idleTilt * wave);
        }
        else if (opening) scale = Vector3.one * Mathf.Lerp(1, 1.15f, Mathf.Min(1, t * 5));
        if (!boxRect.anchoredPosition.Equals(position)) boxRect.anchoredPosition = position;
        if (!boxRect.localScale.Equals(scale)) boxRect.localScale = scale;
        if (!boxRect.localRotation.Equals(rotation)) boxRect.localRotation = rotation;
        SetActive(_tapText.gameObject, awaiting);
        SetActive(_amountText.gameObject, revealed);
        SetActive(_disclaimerText.gameObject, revealed);
        SetActive(_confirmButton.gameObject, revealed);
        bool canConfirm = State == PopupStorePhaseRewardVisualState.Revealed && _clock != null && _clock.CanAdvanceVisuals;
        if (_confirmButton.interactable != canConfirm) _confirmButton.interactable = canConfirm;
        SetActive(_centralDiamond.gameObject, revealed || (opening && t >= .23f));
        if (_centralDiamond.gameObject.activeSelf)
        {
            var centralScale = Vector3.one * (revealed ? 1 : Mathf.Lerp(.3f, 1, t));
            if (!_centralDiamond.rectTransform.localScale.Equals(centralScale)) _centralDiamond.rectTransform.localScale = centralScale;
        }
        SetActive(_boomImage.gameObject, opening && _session.Elapsed <= _boomClip.length);
        if (_boomImage.gameObject.activeSelf) RenderOriginalBoom((float)_session.Elapsed);
        float travel = revealed ? 1 : opening ? Mathf.Sin(t * Mathf.PI * .5f) : 0;
        float burstScale = Mathf.Lerp(.3f, 1, travel);
        for (int i = 0; i < _diamondImages.Length; i++)
        {
            Image diamond = _diamondImages[i];
            SetActive(diamond.gameObject, opening || revealed);
            if (!opening && !revealed) continue;
            var direction = DiamondDirections[i];
            float radius = _burstRadius * (.63f + (i % 4) * .12f) * travel;
            var rect = diamond.rectTransform;
            position = _restPosition + new Vector2(direction.x * radius, direction.y * radius * .70f + 40 * travel);
            scale = Vector3.one * (.58f + (i % 3) * .14f) * burstScale;
            rotation = Quaternion.Euler(0, 0, (i % 2 == 0 ? 1 : -1) * travel * (12 + i * 2));
            if (!rect.anchoredPosition.Equals(position)) rect.anchoredPosition = position;
            if (!rect.localScale.Equals(scale)) rect.localScale = scale;
            if (!rect.localRotation.Equals(rotation)) rect.localRotation = rotation;
        }
    }

    private static void SetActive(GameObject target, bool active)
    {
        if (target.activeSelf != active) target.SetActive(active);
    }

    // The original clip's Image keys are serialized by the Editor authoring tool.
    // SampleAnimation does not reliably bind its object-reference track to a detached
    // UI Image. Assign through Image.sprite so its texture and vertices are dirtied,
    // while retaining the original frame timestamps and alpha curve exactly.
    private void RenderOriginalBoom(float elapsed)
    {
        int index = 0;
        for (int i = 1; i < _boomFrameTimes.Length && _boomFrameTimes[i] <= elapsed; i++) index = i;
        if (_boomImage.sprite != _boomFrames[index]) _boomImage.sprite = _boomFrames[index];
        if (!_boomImage.preserveAspect) _boomImage.preserveAspect = true;
        var color = new Color(1, 1, 1, Mathf.Clamp01(_boomAlphaCurve.Evaluate(elapsed)));
        if (!_boomImage.color.Equals(color)) _boomImage.color = color;
    }

    private bool ValidateBoomFrames()
    {
        if (_boomFrames == null || _boomFrameTimes == null || _boomFrames.Length == 0
            || _boomFrames.Length != _boomFrameTimes.Length || _boomFrameTimes[0] != 0
            || _boomAlphaCurve == null || _boomAlphaCurve.length < 2) return false;
        float duration = _boomClip.length;
        for (int i = 0; i < _boomFrames.Length; i++)
            if (_boomFrames[i] == null || !Finite(_boomFrameTimes[i]) || _boomFrameTimes[i] < 0
                || _boomFrameTimes[i] > duration || (i > 0 && _boomFrameTimes[i] <= _boomFrameTimes[i - 1]))
                return false;
        return PopupStoreCurve.HasFiniteKeys(_boomAlphaCurve);
    }

    private bool CanReceiveInput() => _visible && isActiveAndEnabled && _clock != null
        && _clock.CanAdvanceVisuals && ValidateConfiguration(out _);
    private void BindListeners()
    {
        if (_listenersBound) return;
        _boxButton.onClick.AddListener(OnBoxClicked); _confirmButton.onClick.AddListener(OnConfirmClicked);
        PopupStoreSound.BindButton(_boxButton);
        PopupStoreSound.BindButton(_confirmButton);
        _listenersBound = true;
    }
    private void OnBoxClicked() => TryOpen();
    private void OnConfirmClicked() => TryConfirm();
    private bool Own(Component value) => value != null && (value.transform == transform || value.transform.IsChildOf(transform));
    private bool Reject(string error) { LastError = error; return false; }
    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static bool IsApprovedBox(Sprite value)
    {
        foreach (var grade in new[] { "C", "B", "A", "S", "SS", "SSS" })
            if (value.name == "PopupRewardBox_" + grade + "_APPROVED") return true;
        return false;
    }
    [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void Log(string action)
    {
        var result = _session.ResultIdentity as PopupStorePhaseResult;
        if (Application.isPlaying) Debug.Log("POPUP_STORE_PHASE_REWARD_" + action
            + " session=" + (result != null ? result.BusinessSessionId : "local-visual")
            + "; sprite=" + (_shownSprite != null ? _shownSprite.name : "")
            + "; amount=" + Amount + "; begin=" + BeginCount + "; open=" + OpenCount
            + "; confirmed=" + ConfirmCount + "; unpaid=True", this);
    }
    private void Awake() => HidePresentation();
    private void OnDisable() => HidePresentation();
    private void OnDestroy()
    {
        if (!_listenersBound) return;
        if (_boxButton != null) _boxButton.onClick.RemoveListener(OnBoxClicked);
        if (_confirmButton != null) _confirmButton.onClick.RemoveListener(OnConfirmClicked);
        _listenersBound = false;
    }
}
