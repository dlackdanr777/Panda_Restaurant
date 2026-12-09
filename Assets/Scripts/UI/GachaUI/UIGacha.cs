using UnityEngine;
using Muks.MobileUI;
using Muks.Tween;
using System.Collections.Generic;
using UnityEngine.UI;
using System;
using System.Collections;
using UnityEngine.EventSystems;

public partial class UIGacha : MobileUIView
{
#if UNITY_EDITOR
    public const bool EnableEditorEntryUnlockForTesting = true;
#else
    public const bool EnableEditorEntryUnlockForTesting = false;
#endif

    public event Action<int> GachaStepHandler;
    public event Action HiddenHandler;

    public static bool IsEntryUnlocked()
    {
        return EnableEditorEntryUnlockForTesting
            || IsProgressionEntryUnlocked();
    }

    public static bool IsProgressionEntryUnlocked() => UserInfo.GetIsClearChallenge("MainReward12")
        || GachaTutorial.IsCurrentItemTutorialQuest();

    [Header("Components")]
    [SerializeField] private MainScene _mainScene;
    [SerializeField] private CanvasGroup _canvasGroup;
    [SerializeField] private GachaMachineParent[] _gachaMachines;
    [SerializeField] private GameObject _uiComponents;
    [SerializeField] private UIGachaSlotList _gachaItemList;
    [SerializeField] private Button _leftButton;
    [SerializeField] private Button _rightButton;
    [SerializeField] private RectTransform _machineParent;
    [SerializeField] private ScrollRect _scrollRect;

    [Space]
    [Header("Animations")]
    [SerializeField] private GameObject _animeUI;
    [SerializeField] private float _showDuration;
    [SerializeField] private Ease _showTweenMode;

    [Space]
    [Header("Audios")]
    [SerializeField] private AudioClip _backgroundAudio;

    [Space]
    [Header("Tutorial Components")]
    [SerializeField] private GachaTutorial _miniGameTutorial;

    private GachaMachineParent _currentGachaMachine;
    private GachaMachineParent _requestedInitialMachine;
    private bool _isInitialized;
    private bool _questStaffEntry;
    private UIStaffGacha _questPresentationMachine;
    private readonly Dictionary<GameObject, bool> _questHiddenObjects = new Dictionary<GameObject, bool>();
    private bool _questPresentationCaptured;
    private bool _questScrollWasEnabled;
    private float _nextItemTutorialCheck;
    private Coroutine _prewarmRoutine;
    private bool _isPrewarming;
    internal bool IsPrewarming => _isPrewarming;

    internal enum PrewarmState { NotStarted, Running, Completed, Skipped }
    private PrewarmState _prewarmState;
    internal PrewarmState FirstScreenPrewarmState => _prewarmState;
    // Completed, interrupted by a real entry, or impossible: nothing is pending for the loading fade any more.
    internal bool IsPrewarmFinished => _prewarmState == PrewarmState.Completed || _prewarmState == PrewarmState.Skipped;

    private void Update()
    {
#if UNITY_EDITOR
        if (_editorOwnedExchangePresentation) return;
#endif
        if (_isPrewarming) return;
        UpdateCollectionUI();
#if UNITY_EDITOR
        if (_editorOfflineConfigured) return;
#endif
        if (Time.unscaledTime < _nextItemTutorialCheck) return;
        _nextItemTutorialCheck = Time.unscaledTime + 0.25f;
        // A preceding normal save may still be finishing when Show completes.
        TryStartItemGachaTutorial();
    }

    /// <summary>Dedicated quest entry never relies on the Editor unlock or the paid entry gate.</summary>
    public bool PrepareQuestStaffMachine(Muks.BackEnd.BackendManager owner)
        => PrepareQuestStaffMachine(owner, null, null);

    public bool PrepareQuestStaffMachine(Muks.BackEnd.BackendManager owner, string expectedQuestId,
        Func<bool> isEntryCurrent)
    {
        if (owner == null || (isEntryCurrent != null && !isEntryCurrent())) return false;
        string questId = null;
        if (owner.TryGetCurrentQuestStaffOffer(out var offer, out _)) questId = offer.QuestId;
        else
        {
            var request = owner.CurrentQuestStaffGrant;
            if (request != null && owner.IsCurrentQuestStaffGrant(request)) questId = request.QuestId;
        }
        if (string.IsNullOrEmpty(questId) || _gachaMachines == null ||
            (expectedQuestId != null && questId != expectedQuestId)) return false;
        foreach (var machine in _gachaMachines)
        {
            if (!(machine is UIStaffGacha staff)) continue;
            _questStaffEntry = true;
            _requestedInitialMachine = staff;
            staff.PrepareQuestEntry(owner, questId, isEntryCurrent);
            // Only the four fixed quest gifts use this presentation shell. The
            // existing owner remains solely responsible for grant admission.
            _questPresentationMachine = QuestStaffTutorialPolicy.TryGetMapping(questId, out _, out _) ? staff : null;
            ApplyQuestStaffPresentation();
            return true;
        }
        return false;
    }

    private void ClearQuestStaffEntry()
    {
        _questStaffEntry = false;
        if (_gachaMachines != null)
            foreach (var machine in _gachaMachines)
                if (machine is UIStaffGacha staff) staff.ClearQuestEntry();
        RestoreQuestStaffPresentation();
    }

    private void ApplyQuestStaffPresentation()
    {
        if (!_questStaffEntry || _questPresentationMachine == null) return;
        if (!_questPresentationCaptured)
        {
            _questPresentationCaptured = true;
            _questScrollWasEnabled = _scrollRect != null && _scrollRect.enabled;
        }
        // Keep the selected machine in the native central slot, with its own
        // free button and the existing view exit. Do not mask the whole view.
        if (_gachaMachines != null)
            foreach (var machine in _gachaMachines)
                if (machine != null && machine != _questPresentationMachine)
                    HideQuestSurroundingObject(machine.gameObject);
        if (_gachaItemList != null)
        {
            // The authored catalog preview is a separate sibling and may still
            // contain editor placeholder text. It is never an acquired result
            // and must not be restored with the surrounding machine shell.
            _gachaItemList.HidePreviewCard();
            HideQuestSurroundingObject(_gachaItemList.gameObject);
        }
        if (_leftButton != null) HideQuestSurroundingObject(_leftButton.gameObject);
        if (_rightButton != null) HideQuestSurroundingObject(_rightButton.gameObject);
        if (_scrollRect != null) { _scrollRect.StopMovement(); _scrollRect.enabled = false; }
    }

    private void HideQuestSurroundingObject(GameObject target)
    {
        if (!_questHiddenObjects.ContainsKey(target)) _questHiddenObjects.Add(target, target.activeSelf);
        if (target.activeSelf) target.SetActive(false);
    }

    private void RestoreQuestStaffPresentation()
    {
        // Dispose the quest/result presentation before this method is called:
        // its own animation snapshot must not restore our hidden states later.
        foreach (var entry in _questHiddenObjects)
            if (entry.Key != null) entry.Key.SetActive(entry.Value);
        _questHiddenObjects.Clear();
        if (_questPresentationCaptured && _scrollRect != null) _scrollRect.enabled = _questScrollWasEnabled;
        _questPresentationCaptured = false;
        _questPresentationMachine = null;
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        if (_editorOwnedExchangePresentation)
        { if (_collectionExchange != null) _collectionExchange.SetVisible(false); return; }
#endif
        HideCollectionUI();
        if (!_questStaffEntry && !_questPresentationCaptured) return;
        _requestedInitialMachine = null;
        ClearQuestStaffEntry();
    }

#if UNITY_EDITOR
    private bool _editorOfflineConfigured;
    private bool _editorOfflineNavigation;
    private int _editorOfflineMachineIndex;
    private Button _editorOfflineCloseButton;
    public GachaMachineParent EditorOfflineCurrentMachine => _editorOfflineNavigation ? _currentGachaMachine : null;

    public void ConfigureEditorOfflineView(UIStaffGacha staff)
    {
        if (gameObject.activeInHierarchy || staff == null || !staff.transform.IsChildOf(transform))
            throw new InvalidOperationException("오프라인 가챠 표시는 비활성 복사본에 연결해야 합니다.");
        if (!_editorOfflineConfigured)
            _editorOfflineMachineIndex = _gachaMachines == null ? 0 : Math.Max(0, Array.IndexOf(_gachaMachines, staff));
        _editorOfflineConfigured = true;
        _isInitialized = true; // Do not initialize other machines, gameplay lists, tutorials or navigation.
        _currentGachaMachine = staff;
        _requestedInitialMachine = null;
        _gachaMachines = new GachaMachineParent[] { staff };
        _mainScene = null;
        _miniGameTutorial = null;
        if (_leftButton != null) _leftButton.gameObject.SetActive(false);
        if (_rightButton != null) _rightButton.gameObject.SetActive(false);
        if (_gachaItemList != null) _gachaItemList.gameObject.SetActive(false);
        if (_scrollRect != null) _scrollRect.enabled = false;
        // This is the existing view X, not the result card's own close button.
        _editorOfflineCloseButton = transform.Find("Anime UI/UI Components/Exit Button")?.GetComponent<Button>();
        if (_editorOfflineCloseButton != null)
        {
            _editorOfflineCloseButton.onClick.RemoveListener(CloseEditorOfflineView);
            _editorOfflineCloseButton.onClick.AddListener(CloseEditorOfflineView);
        }
        VisibleState = VisibleState.Disappeared;
    }

    private void CloseEditorOfflineView() => SetEditorOfflineVisible(false);

    // Keeps the production Show/Hide, machine tween and navigation stack paths. Only
    // account-dependent catalog/tutorial/audio services are absent in the disposable copy.
    public void ConfigureEditorOfflineNavigation(UIStaffGacha staff, UIItemGacha item)
    {
        if (gameObject.activeInHierarchy || staff == null || item == null ||
            !staff.transform.IsChildOf(transform) || !item.transform.IsChildOf(transform))
            throw new InvalidOperationException("Inactive copied machines are required.");
        _editorOfflineConfigured = _editorOfflineNavigation = true;
        _isInitialized = true;
        _mainScene = null;
        _miniGameTutorial = null;
        _gachaMachines = new GachaMachineParent[] { item, staff };
        _currentGachaMachine = staff;
        _requestedInitialMachine = staff;
        _leftButton.onClick.RemoveAllListeners();
        _rightButton.onClick.RemoveAllListeners();
        _leftButton.onClick.AddListener(() => SetMachine(-1));
        _rightButton.onClick.AddListener(() => SetMachine(1));
        _leftButton.interactable = _rightButton.interactable = true;
        if (_gachaItemList != null) _gachaItemList.gameObject.SetActive(false);
        if (_scrollRect != null) _scrollRect.enabled = false;
        VisibleState = VisibleState.Disappeared;
    }

    public void SetEditorOfflineVisible(bool visible)
    {
        if (!_editorOfflineConfigured) throw new InvalidOperationException("오프라인 가챠 표시가 연결되지 않았습니다.");
        if (visible && VisibleState == VisibleState.Appeared && gameObject.activeInHierarchy) return;
        if (!visible && VisibleState == VisibleState.Disappeared && !gameObject.activeSelf) return;
        if (visible)
        {
            gameObject.SetActive(true);
            VisibleState = VisibleState.Appeared;
            _canvasGroup.interactable = _canvasGroup.blocksRaycasts = true;
            _animeUI.TweenStop();
            _animeUI.transform.localScale = Vector3.one;
            SetStartGacha(false);
            if (_scrollRect != null) _scrollRect.StopMovement();
            // Keep the existing selected-machine coordinates; no new layout or tween is introduced.
            _machineParent.TweenStop();
            Vector2 position = _machineParent.anchoredPosition;
            position.x = _editorOfflineMachineIndex == 1 ? -1130f : -440f;
            _machineParent.anchoredPosition = position;
            _currentGachaMachine.transform.localScale = Vector3.one;
            _currentGachaMachine.Show();
        }
        else
        {
            VisibleState = VisibleState.Disappeared;
            _currentGachaMachine.Hide();
            SetStartGacha(false);
            _canvasGroup.interactable = _canvasGroup.blocksRaycasts = false;
            gameObject.SetActive(false);
        }
    }
#endif

    private bool _isStartGacha;
    public bool IsStartGacha => _isStartGacha;
    internal bool IsCurrentMachine(GachaMachineParent machine) => ReferenceEquals(_currentGachaMachine, machine);
    internal bool AreUIComponentsActive => _uiComponents != null && _uiComponents.activeSelf;
    internal Action IsolateMachineArt(GachaMachineParent selected)
    {
        var restore = new List<Action>();
        foreach (var machine in _gachaMachines)
        {
            if (machine == null || machine.MachineObjects == null) continue;
            foreach (var part in machine.MachineObjects)
            {
                if (part == null) continue;
                bool active = part.activeSelf;
                restore.Add(() => { if (part != null) part.SetActive(active); });
            }
            machine.SetActiveGachaMachine(machine == selected);
        }
        return () => { foreach (var action in restore) action(); };
    }
    public void SetStartGacha(bool isStart)
    {
        _isStartGacha = isStart;
        _collectionHud?.SetResultPresentation(isStart);
        if (!isStart && Economy != null && _collectionHud != null)
        {
            var state = Economy.Snapshot?.Account?.GachaEconomy;
            _collectionHud.Refresh(state?.Counter(CollectionMachine) ?? 0, state?.Tickets(CollectionMachine) ?? 0, Economy.IsBusy);
            _collectionHud.SnapToCommitted();
        }
        // While appearing/hidden, the open tween's completion is the single place that enables navigation.
        bool canNavigate = !isStart && VisibleState == VisibleState.Appeared;
        if (_scrollRect != null)
        {
            _scrollRect.enabled = canNavigate && !_questStaffEntry;
#if UNITY_EDITOR
            if (_editorOfflineConfigured) _scrollRect.enabled = false;
#endif
        }

        SetNavigationButtonsActive(canNavigate);

    }
    public override void Init()
    {
        if (_isInitialized)
            return;

        _isInitialized = true;
        RemoveInvalidAndDuplicateMachines();

        if (_gachaMachines.Length == 0)
        {
            DebugLog.LogError("가챠 머신이 연결되어 있지 않습니다.");
            gameObject.SetActive(false);
            return;
        }

        for (int i = 0; i < _gachaMachines.Length; i++)
        {
            _gachaMachines[i].Init(this);
            _gachaMachines[i].Hide();
        }
        BindCollectionEconomy(Muks.BackEnd.BackendManager.Instance.GachaEconomy);
        _gachaItemList.Init(_gachaMachines[0].ItemDataList);
        SetOpeningMachine(_gachaMachines[0]);
        _leftButton.onClick.AddListener(() => SetMachine(-1));
        _rightButton.onClick.AddListener(() => SetMachine(1));
        gameObject.SetActive(false);

        // ScrollRect에 EventTrigger 추가
        EventTrigger trigger = _scrollRect.gameObject.GetComponent<EventTrigger>();
        if (trigger == null)
        {
            trigger = _scrollRect.gameObject.AddComponent<EventTrigger>();
        }

        if (trigger.triggers == null)
            trigger.triggers = new List<EventTrigger.Entry>();

        // BeginDrag 이벤트
        EventTrigger.Entry beginDragEntry = new EventTrigger.Entry();
        beginDragEntry.eventID = EventTriggerType.BeginDrag;
        beginDragEntry.callback.AddListener((data) => { OnScrollBeginDrag((PointerEventData)data); });
        trigger.triggers.Add(beginDragEntry);

        // Drag 이벤트
        EventTrigger.Entry dragEntry = new EventTrigger.Entry();
        dragEntry.eventID = EventTriggerType.Drag;
        dragEntry.callback.AddListener((data) => { OnScrollDrag((PointerEventData)data); });
        trigger.triggers.Add(dragEntry);

        // EndDrag 이벤트
        EventTrigger.Entry endDragEntry = new EventTrigger.Entry();
        endDragEntry.eventID = EventTriggerType.EndDrag;
        endDragEntry.callback.AddListener((data) => { OnScrollEndDrag((PointerEventData)data); });
        trigger.triggers.Add(endDragEntry);

        // MainScene hosts the routine because this view is inactive after Init.
        if (_mainScene != null && _mainScene.isActiveAndEnabled)
        {
            _prewarmState = PrewarmState.Running;
            // Keep the loading fade (which blocks input) up until the first screen is warm; FadeManager bounds the wait.
            FadeManager.HoldFadeOut(this);
            _prewarmRoutine = _mainScene.StartCoroutine(PrewarmFirstScreen());
        }
        else _prewarmState = PrewarmState.Skipped;
    }

    // Builds each machine's first screen invisibly, one machine per frame, so Awake/layout/TMP work happens during loading.
    // Uses the machines' own Show(): it only resets visuals/buttons (no music, purchase, reward or tutorial), and
    // UIGacha/machine Update() bail out while _isPrewarming so no HUD, purchase polling or tutorial check runs.
    private IEnumerator PrewarmFirstScreen()
    {
        yield return null;

        bool interrupted = false;
        for (int i = 0; i < _gachaMachines.Length; i++)
        {
            if (VisibleState != VisibleState.Disappeared || _questStaffEntry || _requestedInitialMachine != null)
            {
                interrupted = true;
                break;
            }

            if (!_isPrewarming)
            {
                _isPrewarming = true;
                _prewarmState = PrewarmState.Running;
                _canvasGroup.alpha = 0f;
                _canvasGroup.interactable = false;
                _canvasGroup.blocksRaycasts = false;
            }

            SetOpeningMachine(_gachaMachines[i]);
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
            _gachaMachines[i].Show();

            // Let this frame's LateUpdate and canvas rebuild (layout, TMP meshes) run before moving on.
            yield return null;
        }

        _prewarmRoutine = null;
        bool completed = _isPrewarming && !interrupted;
        StopPrewarm(true);
        if (completed) _prewarmState = PrewarmState.Completed;
    }

    private void StopPrewarm(bool deactivate)
    {
        if (_prewarmRoutine != null && _mainScene != null)
            _mainScene.StopCoroutine(_prewarmRoutine);
        _prewarmRoutine = null;
        if (_prewarmState == PrewarmState.Running) _prewarmState = PrewarmState.Skipped;
        FadeManager.ReleaseFadeOut(this);

        if (!_isPrewarming)
            return;

        _isPrewarming = false;
        if (deactivate)
        {
            gameObject.SetActive(false);
            for (int i = 0; i < _gachaMachines.Length; i++)
                _gachaMachines[i].Hide();
        }
        _canvasGroup.alpha = 1f;
    }

    private void OnDestroy()
    {
#if UNITY_EDITOR
        if (_editorOwnedExchangePresentation)
        {
            if (_collectionExchange != null) _collectionExchange.ResetSession();
            Economy = null;
            return; // Owned host never acquires a FadeManager hold or scene coroutine.
        }
#endif
        // Scene teardown: the host coroutine dies with MainScene; never touch possibly destroyed UI here.
        if (_prewarmRoutine != null && _mainScene != null) _mainScene.StopCoroutine(_prewarmRoutine);
        _prewarmRoutine = null;
        _isPrewarming = false;
        if (_prewarmState == PrewarmState.Running) _prewarmState = PrewarmState.Skipped;
        FadeManager.ReleaseFadeOut(this);
    }

    private void RemoveInvalidAndDuplicateMachines()
    {
        if (_gachaMachines == null)
        {
            _gachaMachines = Array.Empty<GachaMachineParent>();
            return;
        }

        List<GachaMachineParent> validMachines = new List<GachaMachineParent>(_gachaMachines.Length);
        HashSet<GachaMachineParent> seenMachines = new HashSet<GachaMachineParent>();

        for (int i = 0; i < _gachaMachines.Length; i++)
        {
            GachaMachineParent machine = _gachaMachines[i];
            if (machine == null)
            {
                DebugLog.LogError($"가챠 머신 배열의 {i}번 참조가 비어 있습니다.");
                continue;
            }

            if (!seenMachines.Add(machine))
            {
                DebugLog.LogError($"동일한 가챠 머신이 중복 연결되어 제외했습니다: {machine.name}");
                continue;
            }

            validMachines.Add(machine);
        }

        _gachaMachines = validMachines.ToArray();
    }

    public bool PrepareItemMachine()
    {
        ClearQuestStaffEntry();
        return PrepareMachine<UIItemGacha>();
    }

    public bool PrepareStaffMachine()
    {
        ClearQuestStaffEntry();
        return PrepareMachine<UIStaffGacha>();
    }

    private bool PrepareMachine<T>() where T : GachaMachineParent
    {
        if (_gachaMachines == null)
            return false;

        for (int i = 0; i < _gachaMachines.Length; i++)
        {
            if (_gachaMachines[i] is T)
            {
                _requestedInitialMachine = _gachaMachines[i];
                return true;
            }
        }

        DebugLog.LogError($"요청한 가챠 머신을 찾을 수 없습니다: {typeof(T).Name}");
        return false;
    }

    public void StartGachaStepEvent(int step)
    {
        GachaStepHandler?.Invoke(step);
    }


    private void OnScrollBeginDrag(PointerEventData eventData)
    {
        if (VisibleState != VisibleState.Appeared || _isStartGacha || _questStaffEntry || _gachaMachines.Length < 2)
            return;

        DebugLog.Log("스크롤 시작");
        _machineParent.TweenStop();
        _rightButton.gameObject.SetActive(false);
        _leftButton.gameObject.SetActive(false);

        for (int i = 0; i < _gachaMachines.Length; i++)
        {
            _gachaMachines[i].Hide();
            _gachaMachines[i].TweenStop();
        }
    }

    private void OnScrollDrag(PointerEventData eventData)
    {
        if (VisibleState != VisibleState.Appeared || _isStartGacha || _questStaffEntry || _gachaMachines.Length < 2)
            return;

        float currentX = _machineParent.anchoredPosition.x;

        // 각 인덱스 위치까지의 거리 계산
        float distanceTo0 = Mathf.Abs(currentX - (-440f));
        float distanceTo1 = Mathf.Abs(currentX - (-1130f));

        // 최대 거리 (두 위치 사이의 거리)
        float maxDistance = 690f; // |-440 - (-1130)| = 690

        // 0번 머신 크기 계산 (가까울수록 1.0, 멀수록 0.9)
        float scale0 = Mathf.Lerp(1.0f, 0.8f, Mathf.Clamp01(distanceTo0 / maxDistance));
        _gachaMachines[0].transform.localScale = Vector3.one * scale0;

        // 1번 머신 크기 계산 (가까울수록 1.0, 멀수록 0.9)
        float scale1 = Mathf.Lerp(1.0f, 0.8f, Mathf.Clamp01(distanceTo1 / maxDistance));
        _gachaMachines[1].transform.localScale = Vector3.one * scale1;
    }

    private void OnScrollEndDrag(PointerEventData eventData)
    {
        if (VisibleState != VisibleState.Appeared || _isStartGacha || _questStaffEntry || _gachaMachines.Length < 2)
            return;
            
        DebugLog.Log("스크롤 종료");

        float currentX = _machineParent.anchoredPosition.x;
        int targetIndex = 0;
        float targetX = -440f;

        // 현재 X 위치에 따라 가장 가까운 인덱스 결정
        float distanceTo0 = Mathf.Abs(currentX - (-440f));
        float distanceTo1 = Mathf.Abs(currentX - (-1130f));

        if (distanceTo1 < distanceTo0)
        {
            targetIndex = 1;
            targetX = -1130f;
        }

        // 목표 위치로 Tween 이동
        float duration = 0.1f;
        Vector2 targetPos = new Vector2(targetX, _machineParent.anchoredPosition.y);
        
        // 모든 머신 스케일 0.8로
        for (int i = 0; i < _gachaMachines.Length; i++)
        {
            _gachaMachines[i].TweenStop();
            _gachaMachines[i].TweenScale(Vector3.one * 0.8f, duration, Ease.Constant);
        }

        // 타겟 머신만 1.0으로
        _gachaMachines[targetIndex].TweenStop();
        _gachaMachines[targetIndex].TweenScale(Vector3.one, duration, Ease.Constant);

        _machineParent.TweenStop();
        _machineParent.TweenAnchoredPosition(targetPos, duration, Ease.Constant).OnComplete(() =>
        {
            // 이동 완료 후 해당 머신 설정
            SetMachineNoAnime(_gachaMachines[targetIndex]);
            SetNavigationButtonsActive(true);
        });
    }


    public override void Show()
    {
#if UNITY_EDITOR
        if (_editorOfflineConfigured && !_editorOfflineNavigation) { SetEditorOfflineVisible(true); return; }
#endif
        if (VisibleState == VisibleState.Appearing || VisibleState == VisibleState.Appeared)
            return;
        if (_gachaMachines == null || _gachaMachines.Length == 0)
        {
            DebugLog.LogError("표시할 가챠 머신이 없습니다.");
            return;
        }

        StopPrewarm(false);

        // if(!UserInfo.GetIsClearChallenge("MainReward12"))
        // {
        //     PopupManager.Instance.ShowDisplayText("할일 목록 미달성");
        //     return;
        // }

        VisibleState = VisibleState.Appearing;
#if UNITY_EDITOR
        if (!_editorOfflineConfigured)
#endif
            SoundManager.Instance.PlayBackgroundAudio(_backgroundAudio, 0.5f);

        // Settle every child's state while the root is still inactive; buttons stay off until the open tween completes.
        _canvasGroup.interactable = false;
        _canvasGroup.blocksRaycasts = true;
        _animeUI.TweenStop();
        _animeUI.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);
        _isStartGacha = false;
        if (_scrollRect != null)
        {
            _scrollRect.StopMovement();
            _scrollRect.enabled = false;
        }
        SetNavigationButtonsActive(false);
        GachaMachineParent initialMachine = _requestedInitialMachine ?? GetDefaultMachine();
        _requestedInitialMachine = null;
        SetOpeningMachine(initialMachine);

        gameObject.SetActive(true);

        // Machine Show() needs an active hierarchy (Animator.Update, coroutines).
        _currentGachaMachine.Show();
        ApplyQuestStaffPresentation();
        TweenData tween = _animeUI.TweenScale(new Vector3(1, 1, 1), _showDuration, _showTweenMode);
        tween.OnComplete(() =>
        {
            VisibleState = VisibleState.Appeared;
            // Staff.Show runs while Appearing, with paid input deliberately disabled.
            // Complete that handoff here as well as on an ordinary sideways entry;
            // do not depend on a later Update or a second machine Show to restore it.
            if (_currentGachaMachine is UIStaffGacha staff) staff.CompleteOpening();
            _canvasGroup.interactable = true;
            _canvasGroup.blocksRaycasts = true;
            if (_scrollRect != null)
                _scrollRect.enabled = !_isStartGacha && !_questStaffEntry;
            SetNavigationButtonsActive(!_isStartGacha);
            SetActiveUIComponents(true);
            TryStartItemGachaTutorial();
        });
    }

    private void TryStartItemGachaTutorial()
    {
#if UNITY_EDITOR
        if (_editorOfflineConfigured) return;
#endif
        if (_questStaffEntry
            || VisibleState != VisibleState.Appeared
            || !(_currentGachaMachine is UIItemGacha)
            || UserInfo.IsTutorialStart
            || UserInfo.IsMiniGameTutorialClear
            || !GachaTutorial.IsCurrentItemTutorialQuest()
            || _miniGameTutorial == null)
        {
            return;
        }

        _miniGameTutorial.StartTutorial();
    }

    private GachaMachineParent GetDefaultMachine()
    {
        for (int i = 0; i < _gachaMachines.Length; i++)
        {
            if (_gachaMachines[i] is UIItemGacha)
                return _gachaMachines[i];
        }

        return _gachaMachines[0];
    }


    public override void Hide()
    {
#if UNITY_EDITOR
        if (_editorOfflineConfigured && !_editorOfflineNavigation) { SetEditorOfflineVisible(false); return; }
#endif
        if (_isPrewarming)
        {
            StopPrewarm(true);
            return;
        }

        if (VisibleState == VisibleState.Disappeared && !gameObject.activeSelf)
            return;

        if (_currentGachaMachine is UIStaffGacha staff) staff.AcknowledgeVisibleResultBeforeExit();
        VisibleState = VisibleState.Disappeared;
        _canvasGroup.interactable = false;
        _canvasGroup.blocksRaycasts = false;
        _animeUI.TweenStop();
        SetStartGacha(false);
        _requestedInitialMachine = null;
#if UNITY_EDITOR
        if (!_editorOfflineConfigured)
#endif
            _mainScene.PlayMainMusic();
        gameObject.SetActive(false);
        ClearQuestStaffEntry();
        HiddenHandler?.Invoke();
    }

    private void SetNavigationButtonsActive(bool isActive)
    {
        bool showButtons = isActive && !_questStaffEntry && _gachaMachines != null && 1 < _gachaMachines.Length;

        if (_leftButton != null)
            _leftButton.gameObject.SetActive(showButtons);

        if (_rightButton != null)
            _rightButton.gameObject.SetActive(showButtons);
    }

    public void SetActiveUIComponents(bool isActive)
    {
        _uiComponents.SetActive(isActive);
        ApplyQuestStaffPresentation();
    }

    public void SetActiveGachaMachine(bool isActive)
    {
        for(int i = 0; i < _gachaMachines.Length; i++)
        {
            _gachaMachines[i].SetActiveGachaMachine(isActive);
        }
        ApplyQuestStaffPresentation();
    }

    private void SetMachine(int dir)
    {
        if (_gachaMachines == null || _gachaMachines.Length == 0)
            return;

        int currentIndex = Array.IndexOf(_gachaMachines, _currentGachaMachine);
        if (currentIndex < 0)
            currentIndex = 0;

        int nextIndex = currentIndex + dir;

        if (nextIndex < 0)
            nextIndex = _gachaMachines.Length - 1;
        else if (nextIndex >= _gachaMachines.Length)
            nextIndex = 0;

        SetMachine(_gachaMachines[nextIndex]);


    }

    private void SetMachine(GachaMachineParent gachaMachine)
    {
        if (gachaMachine == null)
            return;

        for (int i = 0; i < _gachaMachines.Length; i++)
        {
            _gachaMachines[i].Hide();
        }
        _currentGachaMachine = gachaMachine;
        UpdateMachineItemList(gachaMachine);

        SetMachineParentPosAnime();
        ApplyQuestStaffPresentation();
    }

    private void SetMachineNoAnime(GachaMachineParent gachaMachine)
    {
        if (gachaMachine == null)
            return;

        for (int i = 0; i < _gachaMachines.Length; i++)
        {
            _gachaMachines[i].Hide();
        }
        _currentGachaMachine = gachaMachine;
        UpdateMachineItemList(gachaMachine);
        _currentGachaMachine.Show();
        ApplyQuestStaffPresentation();
        TryStartItemGachaTutorial();
    }

    // 창을 여는 경로 전용: 머신 전환 Tween을 시작했다 바로 취소하지 않고 즉시 상태를 지정한다
    private void SetOpeningMachine(GachaMachineParent machine)
    {
        for (int i = 0; i < _gachaMachines.Length; i++)
        {
            _gachaMachines[i].Hide();
        }

        _currentGachaMachine = machine;
        UpdateMachineItemList(machine);

        // 위치·크기만 즉시 지정한다 (실제 Show() 호출은 루트 활성화 이후로 미룸)
        SetMachineParentPos();
        ApplyQuestStaffPresentation();
    }

    private void SetMachineParentPosAnime()
    {
        float duration = 0.5f;
        for(int i = 0; i < _gachaMachines.Length; i++)
        {
            _gachaMachines[i].TweenStop();
            _gachaMachines[i].TweenScale(Vector3.one * 0.8f, duration, Ease.Smoothstep);
        }

        int currentIndex = Array.IndexOf(_gachaMachines, _currentGachaMachine);
        Vector3 pos = _machineParent.anchoredPosition;
        
        // 인덱스에 따른 X 위치 설정
        if (currentIndex == 0)
            pos.x = -440f;
        else if (currentIndex == 1)
            pos.x = -1130f;

        _currentGachaMachine.TweenStop();
        _machineParent.TweenStop();
        _currentGachaMachine.TweenScale(Vector3.one, duration, Ease.Smoothstep);
        _machineParent.TweenAnchoredPosition(pos, duration, Ease.Smoothstep).OnComplete(() =>
        {
            _currentGachaMachine.Show();
            ApplyQuestStaffPresentation();
            TryStartItemGachaTutorial();
        });
    }

    private void UpdateMachineItemList(GachaMachineParent machine)
    {
#if UNITY_EDITOR
        if (_editorOfflineConfigured) return;
#endif
        _gachaItemList.UpdateMachineData(machine.ItemDataList);
    }

    private void SetMachineParentPos()
    {
        for (int i = 0; i < _gachaMachines.Length; i++)
        {
            _gachaMachines[i].TweenStop();
            _gachaMachines[i].transform.localScale = Vector3.one * 0.8f;
        }
        int currentIndex = Array.IndexOf(_gachaMachines, _currentGachaMachine);
        Vector3 pos = _machineParent.anchoredPosition;

        // 인덱스에 따른 X 위치 설정
        if (currentIndex == 0)
            pos.x = -440f;
        else if (currentIndex == 1)
            pos.x = -1130f;

        _currentGachaMachine.TweenStop();
        _machineParent.TweenStop();
        _machineParent.anchoredPosition = pos;
        _currentGachaMachine.transform.localScale = Vector3.one;
    }

}
