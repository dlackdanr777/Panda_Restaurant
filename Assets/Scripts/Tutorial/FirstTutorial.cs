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
        yield return _uiDescriptionNPC.ShowDescription1Text("안내가 중단되었습니다.\n건너뛰기를 눌러 마무리할 수 있습니다.");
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
        yield return _uiDescriptionNPC.ShowDescription1Text("안녕하세요!");
        yield return _uiDescriptionNPC.ShowDescription1Text("앞으로 레스토랑 운영을 도와드릴\n제인입니다!");
        yield return _uiDescriptionNPC.ShowDescription1Text("레스토랑 운영은 처음이시죠?\n걱정 마세요!");
        yield return _uiDescriptionNPC.ShowDescription1Text("기본부터 차근차근 알려드릴게요!");
        yield return YieldCache.WaitForSeconds(1);
        yield return _uiDescriptionNPC.ShowDescription2Text("우선 청소가 필요해보여요.");
        yield return _uiDescriptionNPC.ShowDescription2Text("이런 더러운 곳은 아무도\n오지 않을거에요.");
        _punchHole.gameObject.SetActive(true);
        _punchHole.TweenScale(1.5f, 1, 0.35f, Muks.Tween.Ease.OutBack);
        yield return YieldCache.WaitForSeconds(1f);
        yield return _uiDescriptionNPC.ShowDescription2Text($"{Utility.SetStringColor("더러운 곳을 터치", ColorType.Positive)}해서\n깨끗하게 치워볼까요?");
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
        yield return _uiDescriptionNPC.ShowDescription1Text("이제 가게가 깔끔해졌어요!");
        yield return _uiDescriptionNPC.ShowDescription1Text("그러면 이제 손님을 불러야겠죠?");
        _uiTutorial.PunchHoleSetActive(true);
        _uiTutorial.AddCustomerButtonSetActive(true);
        yield return _uiDescriptionNPC.ShowDescription1Text($"오른쪽 하단에 \"{Utility.SetStringColor("호출버튼", ColorType.Positive)}\" 을 눌러볼까요?");
        UserInfo.GiveRecipe("FOOD01");
        _uiTutorial.AddCustomerHoleSetActive(true);
        while (!_uiTutorial.IsButtonClicked)
            yield return YieldCache.WaitForSeconds(0.02f);

        _uiTutorial.AddCustomerButtonSetActive(false);
        _uiTutorial.AddCustomerHoleSetActive(false);
        yield return YieldCache.WaitForSeconds(5);
        yield return _uiDescriptionNPC.ShowDescription1Text("손님이 도착했어요!");


        _uiTutorial.CustomerGuideButtonSetActive(true);
        yield return _uiDescriptionNPC.ShowDescription2Text($"카운터 위에 \"{Utility.SetStringColor("벨 버튼", ColorType.Positive)}\"을 눌러서\n손님을 안내해볼까요?");
        _uiTutorial.CustomerGuideHoleSetActive(true);
        while (!_uiTutorial.IsButtonClicked)
            yield return YieldCache.WaitForSeconds(0.02f);

        yield return YieldCache.WaitForSeconds(8);

        _uiTutorial.OrderButtonSetActive(true);
        _uiTutorial.OrderHoleSetActive(false);
        yield return YieldCache.WaitForSeconds(1);
        yield return _uiDescriptionNPC.ShowDescription3Text("손님이 주문을 했어요!");
        yield return _uiDescriptionNPC.ShowDescription3Text("음식을 눌러서\n주문을 받아보세요!");
        _uiTutorial.OrderHoleSetActive(true);
        while (!_uiTutorial.IsButtonClicked)
            yield return YieldCache.WaitForSeconds(0.02f);

        yield return _uiDescriptionNPC.ShowDescription3Text("주문된 음식은 자동으로\n주방으로 배정됩니다.");
        yield return _uiDescriptionNPC.ShowDescription3Text("주방으로 가볼까요?");
        _uiTutorial.CookTimerSetActive(true);
        _cameraController.MoveCamera(RestaurantType.Kitchen);
        yield return YieldCache.WaitForSeconds(3);

        yield return _uiDescriptionNPC.ShowDescription1Text("조리는 시간이 지나면\n자동으로 완료돼요.");
        yield return _uiDescriptionNPC.ShowDescription1Text($"주방장이나 유저가 직접 터치하면");
        yield return _uiDescriptionNPC.ShowDescription1Text($"{Utility.SetStringColor("조리시간을 단축", ColorType.Positive)} 시킬 수 있습니다.");
        _cameraController.MoveCamera(RestaurantType.Hall);
        yield return YieldCache.WaitForSeconds(1);
       _uiTutorial.CookTimerSetActive(false);
        _uiTutorial.ServingButtonSetActive(true);
        _uiTutorial.ServingHoleSetActive(true);
        yield return _uiDescriptionNPC.ShowDescription1Text($"{Utility.SetStringColor("서빙 버튼", ColorType.Positive)}을 눌러서 음식을 손님에게 전달해보세요!");
        while (!_uiTutorial.IsButtonClicked)
            yield return YieldCache.WaitForSeconds(0.02f);
        _uiTutorial.ServingHoleSetActive(false);
        _uiTutorial.ServingButtonSetActive(false);

        yield return YieldCache.WaitForSeconds(8);
        yield return _uiDescriptionNPC.ShowDescription1Text("손님이 만족한 것 같아요!");
        yield return _uiDescriptionNPC.ShowDescription1Text($"손님이 떠난 자리에 {Utility.SetStringColor("코인과 쓰레기", ColorType.Positive)}를 치워볼까요?");
        yield return _uiDescriptionNPC.ShowDescription1Text($"먼저 테이블을 치워주세요.");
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

        yield return _uiDescriptionNPC.ShowDescription1Text($"다음으로 바닥의 쓰레기를 치워볼까요?");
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
            yield return _uiDescriptionNPC.ShowDescription1Text($"마지막으로 바닥의 동전을 치워볼까요?");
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

        yield return _uiDescriptionNPC.ShowDescription1Text($"바닥의 쓰레기는 \"{Utility.SetStringColor("가게 만족도", ColorType.Positive)}\"를 떨어트려요.");
        yield return _uiDescriptionNPC.ShowDescription1Text($"만족도가 낮으면, {Utility.SetStringColor("예민한 손님", ColorType.Positive)}은 그냥\n떠나버린답니다.");
        yield return _uiDescriptionNPC.ShowDescription1Text($"{Utility.SetStringColor("그릇을 치우지 않은 테이블에는\n손님을 받을 수가 없어요.", ColorType.Positive)}");
        yield return _uiDescriptionNPC.ShowDescription1Text("정리하신 테이블 위의 그릇은 싱크대로 모입니다.");
        yield return _uiDescriptionNPC.ShowDescription1Text("싱크대로 가볼까요?");
        _cameraController.MoveCamera(RestaurantType.Kitchen);
        yield return YieldCache.WaitForSeconds(2);

        yield return _uiDescriptionNPC.ShowDescription1Text($"식당에서 치운 그릇은 싱크대에 쌓이게 됩니다.");
        yield return _uiDescriptionNPC.ShowDescription1Text($"싱크대가 꽉차면\n그릇을 치울 수 없으니 그 전에 그릇을 치워주세요.");
        yield return _uiDescriptionNPC.ShowDescription1Text($"싱크대를 꾹 누르면 설거지를 할 수 있어요.");

        while (0 < _sink.GetSinkBowlCount())
        {
            _sink.TouchDownEvent();
            DebugLog.Log(_sink.GetSinkBowlCount());
            yield return YieldCache.WaitForSeconds(0.01f);
        }
        _sink.TouchUpEvent();
        yield return YieldCache.WaitForSeconds(1);
        yield return _uiDescriptionNPC.ShowDescription1Text($"완벽합니다!");
        _cameraController.MoveCamera(RestaurantType.Hall);
        yield return YieldCache.WaitForSeconds(2);   
        yield return _uiDescriptionNPC.ShowDescription1Text("이것으로 기본 튜토리얼을 마무리 하겠습니다.");
        yield return _uiDescriptionNPC.ShowDescription1Text("모두의 레스토랑을 즐겁게 운영해봅시다!");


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
