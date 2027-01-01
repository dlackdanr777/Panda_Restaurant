using Muks.MobileUI;
using Muks.Tween;
using Muks.BackEnd;
using System.Collections;
using UnityEngine;

public class FirstTutorial : MonoBehaviour
{
    [SerializeField] private MobileUINavigation _uiNav;
    [SerializeField] private GameObject _mainSceneUI;
    [SerializeField] private UITutorial _uiTutorial;
    [SerializeField] private UITutorialDescriptionNPC _uiDescriptionNPC;


    [Header("Objects")]
    [SerializeField] private CameraController _cameraController;
    [SerializeField] private Camera _camera;
    [SerializeField] private Transform _kitchenCameraPos;
    [SerializeField] private Transform _restaurantCameraPos;
    [SerializeField] private TableFurniture _table1;
    [SerializeField] private SinkKitchenUtensil _sink;
    [SerializeField] private GameObject _burner1;
    [SerializeField] private GameObject _cobWeb1;
    [SerializeField] private GameObject _cobWeb2;
    [SerializeField] private GameObject _cobWeb3;
    [SerializeField] private GameObject _cobWeb4;
    [SerializeField] private GameObject _garbage1;
    [SerializeField] private GameObject _garbage2;
    [SerializeField] private GameObject _garbage3;
    [SerializeField] private GameObject _garbage4;
    [SerializeField] private ParticleSystem[] _boomParticles;
    [SerializeField] private ParticleSystem _table1BoomParticle;
    [SerializeField] private ParticleSystem _burner1BoomParticle;
    [SerializeField] private PunchHoleAnimation _punchHole;
    [SerializeField] private AudioClip _cleaningSound;

    private int _touchCount;
    private BackendManager _backend;
    private FirstTutorialExecution _preparation;
    private FirstTutorialExecution _completion;
    private bool _presentationClaimed;
    private bool _routineStarted;
    private bool _completionRequested;
    private bool _viewsOpened;
    private string _lastNotice;
    private System.Action _tableTouchedHandler;
#if UNITY_EDITOR
    public sealed class EditorSkipContext
    {
        public BackendManager Backend;
        public IFirstTutorialState State;
        public IFirstTutorialStageTransport StageTransport;
        public IGameDataBackendTransport GameTransport;
        public IStageDataLoadTransport StageLoadTransport;
        public System.Collections.Generic.Dictionary<string, int> Recipes;
        public System.Func<string, FoodData> FindFood;
        public System.Func<bool> InventoryReserved, IsCurrent;
        public System.Action RecipeChanged, Release;
        public System.Action<string, FirstTutorialExecution> Observe;
    }
    private EditorSkipContext _editorSkip;
    private object _editorOwner;
    private bool _editorRequested, _awakeSeen, _editorEntryStarted, _editorEnded;
    private readonly System.Collections.Generic.List<string> _editorCleanupErrors = new System.Collections.Generic.List<string>();
    public bool EditorTutorialStarted { get; private set; }
    public System.Collections.Generic.IReadOnlyList<string> EditorCleanupErrors => _editorCleanupErrors.AsReadOnly();
    public void BindEditorSkip(object owner, EditorSkipContext c)
    {
        if (_awakeSeen || gameObject.activeInHierarchy || _editorRequested)
            throw new System.InvalidOperationException("Bind once to an inactive owned object before Awake.");
        _editorRequested = true; _editorOwner = owner; // Rejected QA binding never falls back to normal play.
        if (owner == null || c == null || c.Backend == null || c.Recipes == null || c.FindFood == null || c.InventoryReserved == null
            || c.IsCurrent == null || c.RecipeChanged == null || c.Release == null || c.Observe == null
            || !c.Backend.OwnsEditorFirstTutorialMemory(owner, c.State, c.StageTransport, c.GameTransport, c.StageLoadTransport))
            throw new System.InvalidOperationException("One owner's explicit state, transports and observations are required.");
        _editorSkip = new EditorSkipContext { Backend = c.Backend, State = c.State, StageTransport = c.StageTransport,
            GameTransport = c.GameTransport, StageLoadTransport = c.StageLoadTransport,
            Recipes = c.Recipes, FindFood = c.FindFood, InventoryReserved = c.InventoryReserved,
            IsCurrent = c.IsCurrent, RecipeChanged = c.RecipeChanged, Release = c.Release, Observe = c.Observe };
        _backend = c.Backend;
    }
    private bool EditorSkipCurrent() => !_editorEnded && _editorSkip != null && _editorSkip.IsCurrent()
        && _backend.OwnsEditorFirstTutorialMemory(_editorOwner, _editorSkip.State, _editorSkip.StageTransport,
            _editorSkip.GameTransport, _editorSkip.StageLoadTransport);
    private void ObserveEditorSkip(string point)
    {
        if (!_editorRequested) return;
        if (!EditorSkipCurrent()) throw new System.InvalidOperationException("The observation owner is no longer current.");
        _editorSkip.Observe(point, _completion ?? _preparation);
    }
    // This entry has no yield: claiming, observing and granting occur during the call itself.
    public IEnumerator RunEditorSkip(object owner)
    {
        if (!_editorRequested || !ReferenceEquals(_editorOwner, owner) || _editorEntryStarted
            || _awakeSeen || gameObject.activeInHierarchy || !EditorSkipCurrent())
            throw new System.InvalidOperationException("A fresh inactive owned Skip context before Awake is required.");
        _editorEntryStarted = true;
        try
        {
            _preparation = _backend.CurrentFirstTutorial;
            if (_preparation == null || !_preparation.IsPrepared || !_preparation.IsCurrent || _preparation.HasStartedPresentation
                || !_preparation.TryClaimPresentation(this))
                throw new System.InvalidOperationException("Confirmed preparation and a fresh presentation are required.");
            _presentationClaimed = true; // A later mark/observer/grant failure must release this partial claim.
            if (!_preparation.TryMarkPresentationStarted(this))
                throw new System.InvalidOperationException("The claimed presentation could not be marked.");
            EditorTutorialStarted = true;
            if (!BeginSkip()) throw new System.InvalidOperationException("Skip was not accepted.");
            return CompleteTutorialRoutine(true);
        }
        catch (System.Exception primary)
        {
            try { _preparation?.ReleasePresentation(this); }
            catch (System.Exception cleanup)
            {
                string detail = "Presentation: " + cleanup.GetType().Name + ": " + cleanup.Message;
                primary.Data["EditorSkipClaimCleanup"] = detail; _editorCleanupErrors.Add(detail);
            }
            _presentationClaimed = false; EditorTutorialStarted = false;
            throw; // The runner still owns iterator/context/resource cleanup and preserves this first exception.
        }
    }
    public System.Collections.Generic.IReadOnlyList<string> EndEditorSkip(object owner)
    {
        if (!_editorRequested) return System.Array.Empty<string>();
        if (!ReferenceEquals(_editorOwner, owner)) return new[] { "EditorSkip cleanup owner mismatch; nothing released." };
        if (_editorEnded) return _editorCleanupErrors.AsReadOnly();
        _editorEnded = true;
        var c = _editorSkip; _editorSkip = null; // Detach before callbacks; invalidated owners may still clean their own resources.
        try { _preparation?.ReleasePresentation(this); }
        catch (System.Exception e) { _editorCleanupErrors.Add("Presentation: " + e.GetType().Name + ": " + e.Message); }
        _presentationClaimed = false; EditorTutorialStarted = false;
        try { c?.Release(); }
        catch (System.Exception e) { _editorCleanupErrors.Add("Context: " + e.GetType().Name + ": " + e.Message); }
        return _editorCleanupErrors.AsReadOnly();
    }
#endif

    private void Awake()
    {
#if UNITY_EDITOR
        _awakeSeen = true;
        if (_editorRequested)
        {
            _editorCleanupErrors.Add("Unexpected Awake in an inactive direct-call observation.");
            EndEditorSkip(_editorOwner); enabled = false; return;
        }
#endif
        _backend = BackendManager.Instance;
        StartCoroutine(WaitForPreparationRoutine());
    }

    private IEnumerator WaitForPreparationRoutine()
    {
        while (true)
        {
            _backend.TryPrepareFirstTutorial(out FirstTutorialExecution operation,
                out FirstTutorialPreparationStatus status, out string error);
            if (status == FirstTutorialPreparationStatus.AlreadyCompleted)
            {
                gameObject.SetActive(false);
                yield break;
            }

            if (status == FirstTutorialPreparationStatus.Ready && operation != null
                && operation.IsPrepared && operation.IsCurrent && operation.TryClaimPresentation(this))
            {
                _preparation = operation;
                _presentationClaimed = true;
                _mainSceneUI.gameObject.SetActive(false);
                _punchHole.gameObject.SetActive(false);
                UserInfo.IsTutorialStart = true;
                SequentialCommandManager.Instance.EnqueueCommand(StartTutorial,
                    () => true, () => !HasCurrentPresentation() || _preparation.IsCompleted, 0, 0.3f);
                yield break;
            }

            if (status == FirstTutorialPreparationStatus.Blocked)
                ReportPreparationProblem(error);
            yield return YieldCache.WaitForSeconds(0.25f);
        }
    }

    private bool HasCurrentPresentation() => this != null && _presentationClaimed
        && _preparation != null && _preparation.IsCurrent
#if UNITY_EDITOR
        && (!_editorRequested || EditorSkipCurrent())
#endif
        ;

    private void Update()
    {
        if (_presentationClaimed && !HasCurrentPresentation())
        {
            StopAllCoroutines();
            ClosePresentation(false);
            ReportPreparationProblem("The account or restored data changed during the tutorial.");
            gameObject.SetActive(false);
        }
    }

    private void ReportPreparationProblem(string error)
    {
#if UNITY_EDITOR
        if (_editorRequested) throw new System.InvalidOperationException(error ?? "Incomplete owned tutorial operation.");
#endif
        string reason = string.IsNullOrEmpty(error) ? "Tutorial preparation is not available." : error;
        if (_lastNotice == reason) return;
        _lastNotice = reason;
        Debug.LogWarning("[FirstTutorial] " + reason);
        if (_backend != null)
        {
            _backend.ShowPopup("데이터 확인 필요", "튜토리얼 준비를 완료하지 못했습니다.\n잠시 기다린 뒤 게임을 다시 시작해 주세요.");
            _backend.ShowPopupExitButton();
        }
    }


    private void StartTutorial()
    {
        if (!HasCurrentPresentation() || _routineStarted || _completionRequested) return;
        bool interruptedPresentation = _preparation.HasStartedPresentation;
        if (!interruptedPresentation && !_preparation.TryMarkPresentationStarted(this)) return;
        _routineStarted = true;
        StartCoroutine(interruptedPresentation ? ResumeInterruptedPresentationRoutine() : StartTutorialRoutine());
    }

    private IEnumerator ResumeInterruptedPresentationRoutine()
    {
        // Presentation can disappear without resetting the accepted operation. Do not repeat customer/gameplay steps.
        _uiDescriptionNPC.OnSkipOkButtonClicked(OnSkipButtonClicked);
        yield return YieldCache.WaitForSeconds(0.02f);
        _uiNav.Push("UITutorial");
        _uiNav.Push("UITutorialDescription");
        _viewsOpened = true;
        yield return _uiDescriptionNPC.ShowDescription1Text("\uc548\ub0b4\uac00 \uc911\ub2e8\ub418\uc5c8\uc2b5\ub2c8\ub2e4.\n\uac74\ub108\ub6f0\uae30\ub97c \ub20c\ub7ec \ub9c8\ubb34\ub9ac\ud560 \uc218 \uc788\uc2b5\ub2c8\ub2e4.", "tutorial.FirstTutorial.01");
        // Only the existing explicit skip confirmation requests completion; opening this view performs no grant/save.
        while (HasCurrentPresentation() && !_completionRequested)
            yield return YieldCache.WaitForSeconds(0.25f);
    }


    private IEnumerator StartTutorialRoutine()
    {
        _uiDescriptionNPC.OnSkipOkButtonClicked(OnSkipButtonClicked);
        yield return YieldCache.WaitForSeconds(0.02f);
        _uiNav.Push("UITutorial");
        _uiNav.Push("UITutorialDescription");
        _viewsOpened = true;
        yield return YieldCache.WaitForSeconds(3);
        yield return _uiDescriptionNPC.ShowDescription1Text("\uc548\ub155\ud558\uc138\uc694!", "tutorial.FirstTutorial.02");
        yield return _uiDescriptionNPC.ShowDescription1Text("\uc55e\uc73c\ub85c \ub808\uc2a4\ud1a0\ub791 \uc6b4\uc601\uc744 \ub3c4\uc640\ub4dc\ub9b4\n\uc81c\uc778\uc785\ub2c8\ub2e4!", "tutorial.FirstTutorial.03");
        yield return _uiDescriptionNPC.ShowDescription1Text("\ub808\uc2a4\ud1a0\ub791 \uc6b4\uc601\uc740 \ucc98\uc74c\uc774\uc2dc\uc8e0?\n\uac71\uc815 \ub9c8\uc138\uc694!", "tutorial.FirstTutorial.04");
        yield return _uiDescriptionNPC.ShowDescription1Text("\uae30\ubcf8\ubd80\ud130 \ucc28\uadfc\ucc28\uadfc \uc54c\ub824\ub4dc\ub9b4\uac8c\uc694!", "tutorial.FirstTutorial.05");
        yield return YieldCache.WaitForSeconds(1);
        yield return _uiDescriptionNPC.ShowDescription2Text("\uc6b0\uc120 \uccad\uc18c\uac00 \ud544\uc694\ud574\ubcf4\uc5ec\uc694.", "tutorial.FirstTutorial.06");
        yield return _uiDescriptionNPC.ShowDescription2Text("\uc774\ub7f0 \ub354\ub7ec\uc6b4 \uacf3\uc740 \uc544\ubb34\ub3c4\n\uc624\uc9c0 \uc54a\uc744\uac70\uc5d0\uc694.", "tutorial.FirstTutorial.07");
        _punchHole.gameObject.SetActive(true);
        _punchHole.TweenScale(1.5f, 1, 0.35f, Muks.Tween.Ease.OutBack);
        yield return YieldCache.WaitForSeconds(1f);
        yield return _uiDescriptionNPC.ShowDescription2Text("<color={0}>\ub354\ub7ec\uc6b4 \uacf3\uc744 \ud130\uce58</color>\ud574\uc11c\n\uae68\ub057\ud558\uac8c \uce58\uc6cc\ubcfc\uae4c\uc694?", "tutorial.FirstTutorial.08", new object[] { Utility.ColorToHex(Utility.GetColor(ColorType.Positive)) });
        _uiTutorial.ScreenButtonSetActive(true);
        _punchHole.gameObject.SetActive(false);
        _uiTutorial.StartTouch(Step2TouchEvent);
        _touchCount = 0;
        while (_touchCount < 3)
            yield return YieldCache.WaitForSeconds(0.02f);
        _touchCount = 0;
        _uiTutorial.StopTouch();
        _uiTutorial.ScreenButtonSetActive(false);

        _garbage1.gameObject.SetActive(false);
        _garbage2.gameObject.SetActive(false);
        _garbage3.gameObject.SetActive(false);
        _garbage4.gameObject.SetActive(false);
        _cobWeb1.gameObject.SetActive(false);
        _cobWeb2.gameObject.SetActive(false);
        _cobWeb3.gameObject.SetActive(false);
        _cobWeb4.gameObject.SetActive(false);

        yield return YieldCache.WaitForSeconds(1);
        yield return _uiDescriptionNPC.ShowDescription1Text("\uc774\uc81c \uac00\uac8c\uac00 \uae54\ub054\ud574\uc84c\uc5b4\uc694!", "tutorial.FirstTutorial.09");
        yield return _uiDescriptionNPC.ShowDescription1Text("\uadf8\ub7ec\uba74 \uc774\uc81c \uc190\ub2d8\uc744 \ubd88\ub7ec\uc57c\uaca0\uc8e0?", "tutorial.FirstTutorial.10");
        _uiTutorial.PunchHoleSetActive(true);
        _uiTutorial.AddCustomerButtonSetActive(true);
        yield return _uiDescriptionNPC.ShowDescription1Text("\uc624\ub978\ucabd \ud558\ub2e8\uc5d0 \"<color={0}>\ud638\ucd9c\ubc84\ud2bc</color>\" \uc744 \ub20c\ub7ec\ubcfc\uae4c\uc694?", "tutorial.FirstTutorial.11", new object[] { Utility.ColorToHex(Utility.GetColor(ColorType.Positive)) });
        UserInfo.GiveRecipe("FOOD01");
        _uiTutorial.AddCustomerHoleSetActive(true);
        while (!_uiTutorial.IsButtonClicked)
            yield return YieldCache.WaitForSeconds(0.02f);

        _uiTutorial.AddCustomerButtonSetActive(false);
        _uiTutorial.AddCustomerHoleSetActive(false);
        yield return YieldCache.WaitForSeconds(5);
        yield return _uiDescriptionNPC.ShowDescription1Text("\uc190\ub2d8\uc774 \ub3c4\ucc29\ud588\uc5b4\uc694!", "tutorial.FirstTutorial.12");


        _uiTutorial.CustomerGuideButtonSetActive(true);
        yield return _uiDescriptionNPC.ShowDescription2Text("\uce74\uc6b4\ud130 \uc704\uc5d0 \"<color={0}>\ubca8 \ubc84\ud2bc</color>\"\uc744 \ub20c\ub7ec\uc11c\n\uc190\ub2d8\uc744 \uc548\ub0b4\ud574\ubcfc\uae4c\uc694?", "tutorial.FirstTutorial.13", new object[] { Utility.ColorToHex(Utility.GetColor(ColorType.Positive)) });
        _uiTutorial.CustomerGuideHoleSetActive(true);
        while (!_uiTutorial.IsButtonClicked)
            yield return YieldCache.WaitForSeconds(0.02f);

        yield return YieldCache.WaitForSeconds(8);

        _uiTutorial.OrderButtonSetActive(true);
        _uiTutorial.OrderHoleSetActive(false);
        yield return YieldCache.WaitForSeconds(1);
        yield return _uiDescriptionNPC.ShowDescription3Text("\uc190\ub2d8\uc774 \uc8fc\ubb38\uc744 \ud588\uc5b4\uc694!", "tutorial.FirstTutorial.14");
        yield return _uiDescriptionNPC.ShowDescription3Text("\uc74c\uc2dd\uc744 \ub20c\ub7ec\uc11c\n\uc8fc\ubb38\uc744 \ubc1b\uc544\ubcf4\uc138\uc694!", "tutorial.FirstTutorial.15");
        _uiTutorial.OrderHoleSetActive(true);
        while (!_uiTutorial.IsButtonClicked)
            yield return YieldCache.WaitForSeconds(0.02f);

        yield return _uiDescriptionNPC.ShowDescription3Text("\uc8fc\ubb38\ub41c \uc74c\uc2dd\uc740 \uc790\ub3d9\uc73c\ub85c\n\uc8fc\ubc29\uc73c\ub85c \ubc30\uc815\ub429\ub2c8\ub2e4.", "tutorial.FirstTutorial.16");
        yield return _uiDescriptionNPC.ShowDescription3Text("\uc8fc\ubc29\uc73c\ub85c \uac00\ubcfc\uae4c\uc694?", "tutorial.FirstTutorial.17");
        _uiTutorial.CookTimerSetActive(true);
        _cameraController.MoveCamera(RestaurantType.Kitchen);
        yield return YieldCache.WaitForSeconds(3);

        yield return _uiDescriptionNPC.ShowDescription1Text("\uc870\ub9ac\ub294 \uc2dc\uac04\uc774 \uc9c0\ub098\uba74\n\uc790\ub3d9\uc73c\ub85c \uc644\ub8cc\ub3fc\uc694.", "tutorial.FirstTutorial.18");
        yield return _uiDescriptionNPC.ShowDescription1Text("\uc8fc\ubc29\uc7a5\uc774\ub098 \uc720\uc800\uac00 \uc9c1\uc811 \ud130\uce58\ud558\uba74", "tutorial.FirstTutorial.19");
        yield return _uiDescriptionNPC.ShowDescription1Text("<color={0}>\uc870\ub9ac\uc2dc\uac04\uc744 \ub2e8\ucd95</color> \uc2dc\ud0ac \uc218 \uc788\uc2b5\ub2c8\ub2e4.", "tutorial.FirstTutorial.20", new object[] { Utility.ColorToHex(Utility.GetColor(ColorType.Positive)) });
        _cameraController.MoveCamera(RestaurantType.Hall);
        yield return YieldCache.WaitForSeconds(1);
       _uiTutorial.CookTimerSetActive(false);
        _uiTutorial.ServingButtonSetActive(true);
        _uiTutorial.ServingHoleSetActive(true);
        yield return _uiDescriptionNPC.ShowDescription1Text("<color={0}>\uc11c\ube59 \ubc84\ud2bc</color>\uc744 \ub20c\ub7ec\uc11c \uc74c\uc2dd\uc744 \uc190\ub2d8\uc5d0\uac8c \uc804\ub2ec\ud574\ubcf4\uc138\uc694!", "tutorial.FirstTutorial.21", new object[] { Utility.ColorToHex(Utility.GetColor(ColorType.Positive)) });
        while (!_uiTutorial.IsButtonClicked)
            yield return YieldCache.WaitForSeconds(0.02f);
        _uiTutorial.ServingHoleSetActive(false);
        _uiTutorial.ServingButtonSetActive(false);

        yield return YieldCache.WaitForSeconds(8);
        yield return _uiDescriptionNPC.ShowDescription1Text("\uc190\ub2d8\uc774 \ub9cc\uc871\ud55c \uac83 \uac19\uc544\uc694!", "tutorial.FirstTutorial.22");
        yield return _uiDescriptionNPC.ShowDescription1Text("\uc190\ub2d8\uc774 \ub5a0\ub09c \uc790\ub9ac\uc5d0 <color={0}>\ucf54\uc778\uacfc \uc4f0\ub808\uae30</color>\ub97c \uce58\uc6cc\ubcfc\uae4c\uc694?", "tutorial.FirstTutorial.23", new object[] { Utility.ColorToHex(Utility.GetColor(ColorType.Positive)) });
        yield return _uiDescriptionNPC.ShowDescription1Text("\uba3c\uc800 \ud14c\uc774\ube14\uc744 \uce58\uc6cc\uc8fc\uc138\uc694.", "tutorial.FirstTutorial.24");
        _uiTutorial.CustomHoleSetActive(true, 400, _table1.name, _table1.transform);
        bool isTableTouched = false;
        _tableTouchedHandler = () => isTableTouched = true;
        _table1.OnTouchEventHandler += _tableTouchedHandler;
        while (!isTableTouched)
        {
            if(!_uiTutorial.GetCustomHoleActive())
                _uiTutorial.CustomHoleSetActiveImmediate(true, 400, _table1.name, _table1.transform);
             yield return YieldCache.WaitForSeconds(0.02f);
        }
        _uiTutorial.CustomHoleHide();
        _table1.OnTouchEventHandler -= _tableTouchedHandler;
        _tableTouchedHandler = null;

        yield return _uiDescriptionNPC.ShowDescription1Text("\ub2e4\uc74c\uc73c\ub85c \ubc14\ub2e5\uc758 \uc4f0\ub808\uae30\ub97c \uce58\uc6cc\ubcfc\uae4c\uc694?", "tutorial.FirstTutorial.25");
        {
            var pool = ObjectPoolManager.Instance.GetEnabledGarbagePool();
            if (pool.Count > 0)
                _uiTutorial.CustomHoleSetActive(true, 200, pool[0].gameObject.name, pool[0].gameObject.transform);
        }
        while (ObjectPoolManager.Instance.GetEnabledGarbageCount() > 0)
        {
            if (!_uiTutorial.GetCustomHoleActive())
            {
                var pool = ObjectPoolManager.Instance.GetEnabledGarbagePool();
                if (pool.Count > 0)
                    _uiTutorial.CustomHoleSetActiveImmediate(true, 200, pool[0].gameObject.name, pool[0].gameObject.transform);
            }
            yield return YieldCache.WaitForSeconds(0.02f);
        }
        _uiTutorial.CustomHoleHide();

        {
            var pool = ObjectPoolManager.Instance.GetEnabledCoinPool();
            yield return _uiDescriptionNPC.ShowDescription1Text("\ub9c8\uc9c0\ub9c9\uc73c\ub85c \ubc14\ub2e5\uc758 \ub3d9\uc804\uc744 \uce58\uc6cc\ubcfc\uae4c\uc694?", "tutorial.FirstTutorial.26");
            if (pool.Count > 0)
                _uiTutorial.CustomHoleSetActive(true, 200, pool[0].gameObject.name, pool[0].gameObject.transform);
        }
        while (ObjectPoolManager.Instance.GetEnabledCoinCount() > 0)
        {
            if (!_uiTutorial.GetCustomHoleActive())
            {
                var pool = ObjectPoolManager.Instance.GetEnabledCoinPool();
                if (pool.Count > 0)
                    _uiTutorial.CustomHoleSetActiveImmediate(true, 200, pool[0].gameObject.name, pool[0].gameObject.transform);
            }
            yield return YieldCache.WaitForSeconds(0.02f);
        }
        _uiTutorial.CustomHoleHide();
            
         
yield return YieldCache.WaitForSeconds(1);

        yield return _uiDescriptionNPC.ShowDescription1Text("\ubc14\ub2e5\uc758 \uc4f0\ub808\uae30\ub294 \"<color={0}>\uac00\uac8c \ub9cc\uc871\ub3c4</color>\"\ub97c \ub5a8\uc5b4\ud2b8\ub824\uc694.", "tutorial.FirstTutorial.27", new object[] { Utility.ColorToHex(Utility.GetColor(ColorType.Positive)) });
        yield return _uiDescriptionNPC.ShowDescription1Text("\ub9cc\uc871\ub3c4\uac00 \ub0ae\uc73c\uba74, <color={0}>\uc608\ubbfc\ud55c \uc190\ub2d8</color>\uc740 \uadf8\ub0e5\n\ub5a0\ub098\ubc84\ub9b0\ub2f5\ub2c8\ub2e4.", "tutorial.FirstTutorial.28", new object[] { Utility.ColorToHex(Utility.GetColor(ColorType.Positive)) });
        yield return _uiDescriptionNPC.ShowDescription1Text("<color={0}>\uadf8\ub987\uc744 \uce58\uc6b0\uc9c0 \uc54a\uc740 \ud14c\uc774\ube14\uc5d0\ub294\n\uc190\ub2d8\uc744 \ubc1b\uc744 \uc218\uac00 \uc5c6\uc5b4\uc694.</color>", "tutorial.FirstTutorial.29", new object[] { Utility.ColorToHex(Utility.GetColor(ColorType.Positive)) });
        yield return _uiDescriptionNPC.ShowDescription1Text("\uc815\ub9ac\ud558\uc2e0 \ud14c\uc774\ube14 \uc704\uc758 \uadf8\ub987\uc740 \uc2f1\ud06c\ub300\ub85c \ubaa8\uc785\ub2c8\ub2e4.", "tutorial.FirstTutorial.30");
        yield return _uiDescriptionNPC.ShowDescription1Text("\uc2f1\ud06c\ub300\ub85c \uac00\ubcfc\uae4c\uc694?", "tutorial.FirstTutorial.31");
        _cameraController.MoveCamera(RestaurantType.Kitchen);
        yield return YieldCache.WaitForSeconds(2);

        yield return _uiDescriptionNPC.ShowDescription1Text("\uc2dd\ub2f9\uc5d0\uc11c \uce58\uc6b4 \uadf8\ub987\uc740 \uc2f1\ud06c\ub300\uc5d0 \uc313\uc774\uac8c \ub429\ub2c8\ub2e4.", "tutorial.FirstTutorial.32");
        yield return _uiDescriptionNPC.ShowDescription1Text("\uc2f1\ud06c\ub300\uac00 \uaf49\ucc28\uba74\n\uadf8\ub987\uc744 \uce58\uc6b8 \uc218 \uc5c6\uc73c\ub2c8 \uadf8 \uc804\uc5d0 \uadf8\ub987\uc744 \uce58\uc6cc\uc8fc\uc138\uc694.", "tutorial.FirstTutorial.33");
        yield return _uiDescriptionNPC.ShowDescription1Text("\uc2f1\ud06c\ub300\ub97c \uafb9 \ub204\ub974\uba74 \uc124\uac70\uc9c0\ub97c \ud560 \uc218 \uc788\uc5b4\uc694.", "tutorial.FirstTutorial.34");

        while (0 < _sink.GetSinkBowlCount())
        {
            _sink.TouchDownEvent();
            DebugLog.Log(_sink.GetSinkBowlCount());
            yield return YieldCache.WaitForSeconds(0.01f);
        }
        _sink.TouchUpEvent();
        yield return YieldCache.WaitForSeconds(1);
        yield return _uiDescriptionNPC.ShowDescription1Text("\uc644\ubcbd\ud569\ub2c8\ub2e4!", "tutorial.FirstTutorial.35");
        _cameraController.MoveCamera(RestaurantType.Hall);
        yield return YieldCache.WaitForSeconds(2);   
        yield return _uiDescriptionNPC.ShowDescription1Text("\uc774\uac83\uc73c\ub85c \uae30\ubcf8 \ud29c\ud1a0\ub9ac\uc5bc\uc744 \ub9c8\ubb34\ub9ac \ud558\uaca0\uc2b5\ub2c8\ub2e4.", "tutorial.FirstTutorial.36");
        yield return _uiDescriptionNPC.ShowDescription1Text("\ubaa8\ub450\uc758 \ub808\uc2a4\ud1a0\ub791\uc744 \uc990\uac81\uac8c \uc6b4\uc601\ud574\ubd05\uc2dc\ub2e4!", "tutorial.FirstTutorial.37");


        yield return CompleteTutorialRoutine(false);
    }

    private void Step2TouchEvent()
    {
        if (3 < _touchCount)
            return;

        _touchCount += 1;
        for(int i = 0, cnt = _boomParticles.Length; i < cnt; ++i)
        {
            _boomParticles[i].Emit(1);
            SoundManager.Instance.PlayEffectAudio(EffectType.UI, _cleaningSound);
        }
    }


    private void OnSkipButtonClicked()
    {
        if (BeginSkip()) StartCoroutine(CompleteTutorialRoutine(true));
    }

    private bool BeginSkip()
    {
#if UNITY_EDITOR
        if (_editorRequested && !EditorSkipCurrent()) throw new System.InvalidOperationException("Missing owned Skip context.");
#endif
        if (!HasCurrentPresentation() || _completionRequested) return false;
#if UNITY_EDITOR
        if (_editorRequested)
        {
            ObserveEditorSkip("BeforeSkip");
            if (!EditorSkipCurrent()) throw new System.InvalidOperationException("Observation ended before recipe grant.");
            FirstTutorialRecipeGrant.Apply("FOOD01", _editorSkip.Recipes, _editorSkip.InventoryReserved,
                _editorSkip.FindFood, _editorSkip.RecipeChanged);
            ObserveEditorSkip("AfterRecipeGrant");
            return true; // Direct-call scope has no UI, touch or running presentation coroutine.
        }
#endif
        UserInfo.GiveRecipe("FOOD01");
        StopAllCoroutines();
        StopTouchObservation();
        _uiDescriptionNPC.HideGuidanceCard();
        return true;
    }

    private IEnumerator CompleteTutorialRoutine(bool skipped)
    {
        if (!HasCurrentPresentation() || _completionRequested) yield break;
        _completionRequested = true;
        StopTouchObservation();
        string error = null;
        while (HasCurrentPresentation())
        {
            _backend.TryCompleteFirstTutorial(_preparation, skipped, out _completion, out error);
            // Null operation + null error means no request was accepted: wait for an ordinary save to finish.
            // Once an operation or error exists, never resend from presentation code.
            if (_completion != null || error != null) break;
            yield return CompletionPollDelay();
        }
        if (!HasCurrentPresentation()) yield break;
        if (_completion == null) ReportPreparationProblem(error);
        while (HasCurrentPresentation())
        {
            if (_completion != null && _completion.IsCompleted)
            {
#if UNITY_EDITOR
                ObserveEditorSkip("Completed");
#endif
                ClosePresentation(skipped);
#if UNITY_EDITOR
                ObserveEditorSkip("PresentationClosed");
                if (_editorRequested) yield break;
#endif
                gameObject.SetActive(false);
                yield break;
            }
            if (_completion != null && _completion.IsFailed)
                ReportPreparationProblem(_completion.Error);
            yield return CompletionPollDelay();
        }
    }

    private object CompletionPollDelay()
    {
#if UNITY_EDITOR
        if (_editorRequested) return null; // The owned driver advances once per tick; no shared YieldCache mutation.
#endif
        return YieldCache.WaitForSeconds(0.25f);
    }

    private void StopTouchObservation()
    {
#if UNITY_EDITOR
        if (_editorRequested) return;
#endif
        if (_table1 != null && _tableTouchedHandler != null)
            _table1.OnTouchEventHandler -= _tableTouchedHandler;
        _tableTouchedHandler = null;
        if (_uiTutorial != null) _uiTutorial.StopTouch();
    }

    private void ClosePresentation(bool skipped)
    {
        if (!_presentationClaimed) return;
#if UNITY_EDITOR
        if (_editorRequested)
        {
            _presentationClaimed = false; EditorTutorialStarted = false;
            _preparation?.ReleasePresentation(this); return;
        }
#endif
        _presentationClaimed = false;
        try
        {
            StopTouchObservation();
            if (_uiTutorial != null) _uiTutorial.PunchHoleSetActive(false);
            CloseTutorialViews();
            if (_mainSceneUI != null) _mainSceneUI.gameObject.SetActive(true);
            if (skipped)
            {
                if (_table1 != null) _table1.gameObject.SetActive(true);
                if (_burner1 != null) _burner1.SetActive(true);
            }
        }
        finally
        {
            _viewsOpened = false;
            UserInfo.IsTutorialStart = false;
            _preparation?.ReleasePresentation(this);
        }
    }

    private void CloseTutorialViews()
    {
        if (!_viewsOpened) return;
        // Only this tutorial's registered views are removed. Animated Pop can
        // reject cleanup while the Skip confirmation is still disappearing.
        if (_uiDescriptionNPC != null) _uiDescriptionNPC.Hide();
        if (_uiTutorial != null) _uiTutorial.Hide();
        if (_uiNav != null)
        {
            _uiNav.PopNoAnime("UITutorialDescription");
            _uiNav.PopNoAnime("UITutorial");
        }
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        if (_editorRequested) { EndEditorSkip(_editorOwner); return; }
#endif
        StopAllCoroutines();
        ClosePresentation(false);
    }

    private void OnDestroy()
    {
#if UNITY_EDITOR
        if (_editorRequested) { EndEditorSkip(_editorOwner); return; }
#endif
        ClosePresentation(false);
    }

}
