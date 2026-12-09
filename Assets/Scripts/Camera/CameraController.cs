using Muks.Tween;
using Muks.UI;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Unity.Profiling;

[RequireComponent(typeof(Camera))]
public class CameraController : MonoBehaviour
{
    public Action OnStartMoveCameraHandler;
    public Action<ERestaurantFloorType, RestaurantType> OnEndMoveCameraHandler;
    // Before a tween or direct drag reveals another floor, allow its presentation to prepare.
    public event Action<ERestaurantFloorType> OnPreviewFloorHandler;
    public event Func<Vector2, bool> OnWorldTapHandler;
    private readonly HashSet<object> _worldInputBlocks = new HashSet<object>();
    private Vector2 _tapStartPosition;
    private bool _tapCandidate;
    private IWorldPointerGestureHandler _worldPointerGestureHandler;
    private IWorldPointerGestureHandler _activeWorldPointerGesture;
    private IWorldPointerGestureHandler _tapOnlyWorldPointerOwner;
    private int _worldPointerId;
    private bool _worldPointerWasConsumed;
    private bool _waitForAllTouchesReleased;
    private bool _cameraDragMoved;
    private bool _pendingCameraDragRestore;
    private bool _applicationPaused;
    private bool _applicationUnfocused;
    private PointerEventData _uiPointerEventData;
    private EventSystem _uiPointerEventSystem;
    private readonly List<RaycastResult> _uiPointerResults = new List<RaycastResult>(16);
#if UNITY_EDITOR
    // Read-only evidence for the last real input gesture; no per-frame logging or test initialization.
    public string EditorLastWorldTapDiagnostic { get; private set; } = "No pointer gesture observed";
#endif
    public bool IsWorldInputBlocked => Muks.BackEnd.BackendManager.IsSessionExpired || _worldInputBlocks.Count > 0;
    public bool IsWorldPointerGestureActive => _activeWorldPointerGesture != null;

    // A single world gesture consumer extends the existing camera pointer path.
    // It owns only presses it accepts; all other presses retain the normal camera/tap behavior.
    public void RegisterWorldPointerGestureHandler(IWorldPointerGestureHandler handler)
    {
        if (ReferenceEquals(_worldPointerGestureHandler, handler)) return;
        if (_activeWorldPointerGesture != null || _tapOnlyWorldPointerOwner != null) CancelWorldPointerGesture();
        _worldPointerGestureHandler = handler;
    }

    public void UnregisterWorldPointerGestureHandler(IWorldPointerGestureHandler handler)
    {
        if (!ReferenceEquals(_worldPointerGestureHandler, handler)) return;
        CancelWorldPointerGesture(handler);
        _worldPointerGestureHandler = null;
    }

    public void CancelWorldPointerGesture(IWorldPointerGestureHandler handler = null)
    {
        CancelWorldPointerGesture(handler, true);
    }

    private void CancelWorldPointerGesture(IWorldPointerGestureHandler handler, bool restoreCamera)
    {
        if (handler != null && !ReferenceEquals(_activeWorldPointerGesture, handler)
            && !ReferenceEquals(_tapOnlyWorldPointerOwner, handler)) return;
        IWorldPointerGestureHandler active = _activeWorldPointerGesture;
        bool owned = active != null || _tapOnlyWorldPointerOwner != null;
        if (restoreCamera && !owned && _cameraDragMoved) _pendingCameraDragRestore = true;
        if (!restoreCamera) _pendingCameraDragRestore = false;
        if (owned || _isDragging || _tapCandidate) _worldPointerWasConsumed = true;
        _activeWorldPointerGesture = null;
        _tapOnlyWorldPointerOwner = null;
        _tapCandidate = false;
        _isDragging = _isDraggingEnabled = false;
        _cameraDragMoved = false;
        // Detach before the callback: cleanup may itself release a camera input block.
        active?.Cancel();
        if (restoreCamera) RestoreCanceledCameraDrag();
    }

    public void SetWorldInputBlocked(object owner, bool blocked)
    {
        if (owner == null) return;
        _tapCandidate = false;
        if (blocked)
        {
            _worldInputBlocks.Add(owner);
            CancelWorldPointerGesture();
        }
        else _worldInputBlocks.Remove(owner);
    }

    [Header("Components")]
    [SerializeField] private Camera _cam;
    [SerializeField] private UICamera _uiCamera;
    [SerializeField] private MainScene _mainScene;
    [SerializeField] private UINavigationCoordinator _navigationCoordinator;

    [Space]
    [Header("Option")]
    [SerializeField] private float _duration;
    [SerializeField] private Ease _ease;

    [Space]
    [Header("Pos")]
    [SerializeField] private float _floor1Pos_Y;
    [SerializeField] private float _floor2Pos_Y;
    [SerializeField] private float _floor3Pos_Y;

    [SerializeField] private float _hallPos_X;
    [SerializeField] private float _kitchenPos_X;

    [Space]
    [Header("Drag Settings")]
    [SerializeField] private float _dragSpeed = 2;
    [SerializeField] private float _moveThreshold = 2f; // 층 이동 감지 거리
    [SerializeField] private LayerMask _draggableLayerMask; // 감지할 레이어
    [SerializeField] private LayerMask _ignoredLayer; // 무시할 레이어

    [Space]
    [Header("Camera Bounds")]
    [SerializeField] private Vector3 _boundsOffset = Vector3.zero; // 경계 영역의 중심 오프셋
    [SerializeField] private Vector3 _boundsSize = new Vector3(20f, 15f, 1f); // 경계 영역의 크기
    [SerializeField] private bool _showBoundsGizmo = true; // 기즈모 표시 여부



    private Vector2 _startTouchPos;
    private Vector2 _currentTouchPos;
    private Vector3 _startCamPos;
    private bool _isDragging = false;
    private bool _isDraggingEnabled = false;
    private bool _isMoveAction = false;
    private bool _isStopAction = false;
    private bool _moveHorizontally; // X축 이동 여부 결정 변수
    private float _initialTouchThreshold = 0.1f; // 0.5cm 이내에서는 이동 X
    private List<GraphicRaycaster> _graphicRaycasters = new List<GraphicRaycaster>(); // UI 감지용

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private const int CameraComparisonCycles = 3;
    private Coroutine _cameraComparisonRoutine;
    private UIMarketerImage.PresentationParticleState[] _activePresentationParticleStates;
#endif


    public RestaurantType CurrentRestaurant => _mainScene.CurrentRestaurantType;
    public ERestaurantFloorType CurrentFloor => _mainScene.CurrentFloor;
    public bool IsCameraMoving => _isMoveAction || _isDraggingEnabled;

    private float _targetAspect = 2.3333f;
    private Dictionary<ERestaurantFloorType, Dictionary<RestaurantType, Vector3>> _targetPosDic = new Dictionary<ERestaurantFloorType, Dictionary<RestaurantType, Vector3>>();


    public void MoveCamera(ERestaurantFloorType floor, RestaurantType moveType)
    {
        CancelWorldPointerGesture(null, false);
        OnPreviewFloorHandler?.Invoke(floor);
        OnStartMoveCameraHandler?.Invoke();
        _isMoveAction = true;
        _mainScene.SetFloor(floor);
        _mainScene.SetRestaurantType(moveType);
        _cam.TweenStop();
        float dis = Vector3.Distance(_cam.transform.position, _targetPosDic[CurrentFloor][CurrentRestaurant]);
        float duration = Mathf.Clamp((dis / 25) * _duration, 0.12f, _duration);

        TweenData tween;
        tween = _cam.TweenMove(_targetPosDic[CurrentFloor][CurrentRestaurant], duration, _ease);
        tween.OnComplete(() =>
        {
            _isMoveAction = false;
            OnEndMoveCameraHandler?.Invoke(CurrentFloor, CurrentRestaurant);
        });
    }

    public void MoveCamera(ERestaurantFloorType floor)
    {
        CancelWorldPointerGesture(null, false);
        OnPreviewFloorHandler?.Invoke(floor);
        OnStartMoveCameraHandler?.Invoke();
        _isMoveAction = true;
        _mainScene.SetFloor(floor);

        _cam.TweenStop();
        float dis = Vector3.Distance(_cam.transform.position, _targetPosDic[CurrentFloor][CurrentRestaurant]);
        float duration = Mathf.Clamp((dis / 25) * _duration, 0.12f, _duration);
        TweenData tween;
        tween = _cam.TweenMove(_targetPosDic[CurrentFloor][CurrentRestaurant], duration, _ease);
        tween.OnComplete(() =>
        {
            _isMoveAction = false;
            OnEndMoveCameraHandler?.Invoke(CurrentFloor, CurrentRestaurant);
        });
    }

    public void MoveCamera(RestaurantType moveType)
    {
        CancelWorldPointerGesture(null, false);
        OnPreviewFloorHandler?.Invoke(CurrentFloor);
        OnStartMoveCameraHandler?.Invoke();
        _isMoveAction = true;
        _mainScene.SetRestaurantType(moveType);
        _cam.TweenStop();

        float dis = Vector3.Distance(_cam.transform.position, _targetPosDic[CurrentFloor][CurrentRestaurant]);
        float duration = Mathf.Clamp((dis / 25) * _duration, 0.12f, _duration);
        TweenData tween;
        tween = _cam.TweenMove(_targetPosDic[CurrentFloor][CurrentRestaurant], duration, _ease);
        tween.OnComplete(() =>
        {
            _isMoveAction = false;
            OnEndMoveCameraHandler?.Invoke(CurrentFloor, CurrentRestaurant);
        });
    }


    private void Awake()
    {
        AdjustCamera();
        _uiCamera.Init(this);

        for (int i = 0, cnt = (int)ERestaurantFloorType.Length; i < cnt; ++i)
        {
            _targetPosDic.Add((ERestaurantFloorType)i, new Dictionary<RestaurantType, Vector3>());
        }

        float cameraPosZ = _cam.transform.position.z;
        _targetPosDic[ERestaurantFloorType.Floor1].Add(RestaurantType.Hall, new Vector3(_hallPos_X,  _floor1Pos_Y, cameraPosZ));
        _targetPosDic[ERestaurantFloorType.Floor1].Add(RestaurantType.Kitchen, new Vector3(_kitchenPos_X, _floor1Pos_Y, cameraPosZ));

        _targetPosDic[ERestaurantFloorType.Floor2].Add(RestaurantType.Hall, new Vector3(_hallPos_X, _floor2Pos_Y, cameraPosZ));
        _targetPosDic[ERestaurantFloorType.Floor2].Add(RestaurantType.Kitchen, new Vector3(_kitchenPos_X, _floor2Pos_Y, cameraPosZ));

        _targetPosDic[ERestaurantFloorType.Floor3].Add(RestaurantType.Hall, new Vector3(_hallPos_X, _floor3Pos_Y, cameraPosZ));
        _targetPosDic[ERestaurantFloorType.Floor3].Add(RestaurantType.Kitchen, new Vector3(_kitchenPos_X, _floor3Pos_Y, cameraPosZ));

        _mainScene.SetFloor(ERestaurantFloorType.Floor1);
        _mainScene.SetRestaurantType(RestaurantType.Hall);

        MoveCamera(CurrentFloor, CurrentRestaurant);
    }

    private void Start()
    {
        RefreshGraphicRaycasters();
    }


    private void AdjustCamera()
    {
        float deviceAspect = (float)Screen.width / Screen.height;
        float scaleHeight = deviceAspect / _targetAspect;

        if (scaleHeight < 1.0f)
            _cam.orthographicSize = _cam.orthographicSize / scaleHeight;
    }

    private void RefreshGraphicRaycasters()
    {
        _graphicRaycasters.Clear();

        foreach (GraphicRaycaster gr in FindObjectsByType<GraphicRaycaster>(FindObjectsSortMode.None))
        {
            _graphicRaycasters.Add(gr);
        }
    }

    private void Update()
    {
        if (Muks.BackEnd.BackendManager.IsSessionExpired)
        {
            CancelWorldPointerGesture();
            return;
        }
#if !UNITY_EDITOR
        UpdateTouchInputState(Input.touchCount);
#endif
        RestoreCanceledCameraDrag();
        if (_applicationPaused || _applicationUnfocused) return;
#if UNITY_EDITOR
        LogManualPointerDiagnostic();
#endif
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (Input.GetKeyDown(KeyCode.F8) && _cameraComparisonRoutine == null)
        {
            _cameraComparisonRoutine = StartCoroutine(RunPresentationParticleComparison());
            return;
        }
#endif

        if (_isMoveAction)
        {
            CancelWorldPointerGesture();
            return;
        }


        //DOTO: GetOpenViewCount로 인해 렉이 생길 수 있으니 테스트 해봐야할듯합니다.
        if(UserInfo.IsTutorialStart || _navigationCoordinator.GetOpenViewCount() != 0 || IsWorldInputBlocked)
        {
            CancelWorldPointerGesture();
            RestoreCanceledCameraDrag();
            _tapCandidate = false;
            if (_isMoveAction) return;
            if(!_isStopAction)
            {
                _isStopAction = true;
                _isDragging = false;
                _isDraggingEnabled = false;
                Vector3 targetPos = _targetPosDic[CurrentFloor][CurrentRestaurant];
                if (_cam.transform.position != targetPos)
                {
                    MoveCamera(CurrentFloor, CurrentRestaurant);
                }
            }

            return;
        }

        _isStopAction = false;
#if UNITY_EDITOR
        HandleMouseInput();
#else
        HandleTouchInput();
#endif
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        _applicationUnfocused = !hasFocus;
        if (!hasFocus)
        {
            _waitForAllTouchesReleased = true;
            CancelWorldPointerGesture();
        }
    }

    private void OnApplicationPause(bool paused)
    {
        _applicationPaused = paused;
        if (paused)
        {
            _waitForAllTouchesReleased = true;
            CancelWorldPointerGesture();
        }
    }

    private void OnDisable()
    {
        _waitForAllTouchesReleased = true;
        CancelWorldPointerGesture();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        RestorePresentationParticleStates();
        _cameraComparisonRoutine = null;
#endif
    }

    private void RestoreCanceledCameraDrag()
    {
        if (!_pendingCameraDragRestore || !isActiveAndEnabled || _applicationPaused || _applicationUnfocused) return;
        _pendingCameraDragRestore = false;
        if (_isMoveAction) return;
        if (_cam.transform.position != _targetPosDic[CurrentFloor][CurrentRestaurant])
            MoveCamera(CurrentFloor, CurrentRestaurant);
    }

#if UNITY_EDITOR
    [SerializeField, Tooltip("수동 검수 실행 중 실제 마우스 누름/해제의 입력 상태만 기록합니다. 기본 꺼짐.")]
    private bool _logManualPointerDiagnostics = false;

    // Opt-in original-project diagnosis: read only, once per real mouse edge.
    private void LogManualPointerDiagnostic()
    {
        if (!_logManualPointerDiagnostics || !CustomerPartyManualPlayBootstrap.Active) return;
        bool down = Input.GetMouseButtonDown(0), held = Input.GetMouseButton(0), up = Input.GetMouseButtonUp(0);
        if (!down && !up) return;
        Vector2 pixel = Input.mousePosition;
        Vector3 world = _cam.ScreenToWorldPoint(pixel);
        Vector3 currentOrigin = _cam.ScreenToWorldPoint(new Vector3(world.x, world.y, _cam.nearClipPlane));
        var currentRay = new Ray(currentOrigin, _cam.transform.forward);
        var screenRay = _cam.ScreenPointToRay(pixel);
        int mask = _draggableLayerMask.value & ~_ignoredLayer.value;
        var owners = new List<string>();
        foreach (object owner in _worldInputBlocks)
        {
            var unityOwner = owner as UnityEngine.Object;
            owners.Add(owner.GetType().Name + (unityOwner == null ? "" : "/" + unityOwner.name));
        }
        var hits = new List<string>();
        if (EventSystem.current != null)
        {
            var results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = pixel }, results);
            foreach (var hit in results)
                hits.Add((hit.module == null ? "none" : hit.module.GetType().Name) + "/" + hit.gameObject.name
                    + "/layer=" + hit.gameObject.layer + "/ignored=" + (((1 << hit.gameObject.layer) & _ignoredLayer.value) != 0));
        }
        Debug.Log("PARTY_CAMERA_POINTER: edge=" + (down ? "down" : "up") + "; down=" + down + "; held=" + held + "; up=" + up + "; frame=" + Time.frameCount
            + "; pixel=" + pixel + "; world=" + world + "; screen=" + Screen.width + "x" + Screen.height
            + "; touches=" + Input.touchCount + "; camera=" + _cam.transform.position
            + "; floor=" + CurrentFloor + "; restaurant=" + CurrentRestaurant
            + "; moving=" + _isMoveAction + "; stopped=" + _isStopAction
            + "; dragging=" + _isDragging + "; dragEnabled=" + _isDraggingEnabled
            + "; tutorial=" + UserInfo.IsTutorialStart + "; nav=" + (_navigationCoordinator == null ? -1 : _navigationCoordinator.GetOpenViewCount())
            + "; owners=" + string.Join("|", owners) + "; UI=" + IsPointerOverUI(pixel)
            + "; eventHits=" + string.Join("|", hits) + "; mask=" + mask
            + "; currentRay=" + currentOrigin + "/" + DescribeManualCameraRay(currentRay, mask)
            + "; screenRay=" + screenRay.origin + "/" + DescribeManualCameraRay(screenRay, mask));
    }

    private static string DescribeManualCameraRay(Ray ray, int mask)
    {
        if (!Physics.Raycast(ray, out RaycastHit hit, 30f, mask)) return "none";
        return hit.collider.name + "/layer=" + hit.collider.gameObject.layer + "/point=" + hit.point;
    }
#endif

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private IEnumerator RunPresentationParticleComparison()
    {
        if (_isMoveAction || UserInfo.IsTutorialStart || _navigationCoordinator.GetOpenViewCount() != 0)
        {
            Debug.LogWarning("[PERF-CAMERA-01A] 카메라 이동 중, 튜토리얼 중 또는 UI가 열린 상태라 비교를 시작하지 않습니다.");
            _cameraComparisonRoutine = null;
            yield break;
        }

        UIMarketerImage[] owners = FindObjectsByType<UIMarketerImage>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        UIMarketerImage.PresentationParticleState[] states =
            new UIMarketerImage.PresentationParticleState[owners.Length];
        _activePresentationParticleStates = states;

        int particleSystemCount = 0;
        for (int i = 0; i < owners.Length; i++)
        {
            states[i] = owners[i].CapturePresentationParticleState();
            particleSystemCount += states[i].ParticleSystemCount;
            Debug.Log("[PERF-CAMERA-01A] Baseline particle state: " + states[i].Describe());
        }

        if (particleSystemCount == 0)
        {
            Debug.LogWarning("[PERF-CAMERA-01A] UIMarketerImage 연출 그룹에서 ParticleSystem을 찾지 못했습니다.");
            _cameraComparisonRoutine = null;
            yield break;
        }

        RestaurantType initialRestaurant = CurrentRestaurant;
        CameraComparisonMetrics baselineMetrics = new CameraComparisonMetrics();
        yield return RunComparisonPhase("BASELINE", initialRestaurant, baselineMetrics);

        for (int i = 0; i < states.Length; i++)
        {
            states[i].Exclude();
            Debug.Log(
                "[PERF-CAMERA-01A] Presentation particle excluded: activeSelf=false, previous="
                + states[i].Describe());
        }

        yield return null;
        CameraComparisonMetrics excludedMetrics = new CameraComparisonMetrics();
        yield return RunComparisonPhase(
            "PRESENTATION_PARTICLE_EXCLUDED",
            initialRestaurant,
            excludedMetrics);

        RestorePresentationParticleStates();

        Debug.Log(
            "[PERF-CAMERA-01A] DELTA excluded vs baseline"
            + FormatDelta("frameAvg", baselineMetrics.FrameAverageMilliseconds, excludedMetrics.FrameAverageMilliseconds)
            + FormatDelta("frameMax", baselineMetrics.FrameMaxMilliseconds, excludedMetrics.FrameMaxMilliseconds)
            + FormatDelta("ParticleSystem.UpdateAvg", baselineMetrics.ParticleUpdate.AverageMilliseconds, excludedMetrics.ParticleUpdate.AverageMilliseconds)
            + FormatDelta("TransparentRenderAvg", baselineMetrics.TransparentRender.AverageMilliseconds, excludedMetrics.TransparentRender.AverageMilliseconds)
            + FormatDelta("RendererBoundsAvg", baselineMetrics.RendererBounds.AverageMilliseconds, excludedMetrics.RendererBounds.AverageMilliseconds));

        if (CurrentRestaurant != initialRestaurant)
        {
            MoveCamera(initialRestaurant);
            while (_isMoveAction)
                yield return null;
        }

        _cameraComparisonRoutine = null;
        Debug.Log("[PERF-CAMERA-01A] A/B comparison completed.");
    }

    private void RestorePresentationParticleStates()
    {
        if (_activePresentationParticleStates == null)
            return;

        for (int i = 0; i < _activePresentationParticleStates.Length; i++)
        {
            UIMarketerImage.PresentationParticleState state =
                _activePresentationParticleStates[i];
            if (state == null)
                continue;

            state.Restore();
            Debug.Log("[PERF-CAMERA-01A] Restored particle state: " + state.Describe());
        }

        _activePresentationParticleStates = null;
    }

    private IEnumerator RunComparisonPhase(
        string phaseName,
        RestaurantType initialRestaurant,
        CameraComparisonMetrics metrics)
    {
        using (ProfilerRecorder particleUpdate =
               ProfilerRecorder.StartNew(ProfilerCategory.Particles, "ParticleSystem.Update"))
        using (ProfilerRecorder transparentRender =
               ProfilerRecorder.StartNew(ProfilerCategory.Render, "Render.TransparentGeometry"))
        using (ProfilerRecorder rendererBounds =
               ProfilerRecorder.StartNew(ProfilerCategory.Render, "UpdateRendererBoundingVolumes"))
        {
            RestaurantType otherRestaurant = initialRestaurant == RestaurantType.Hall
                ? RestaurantType.Kitchen
                : RestaurantType.Hall;

            for (int cycle = 0; cycle < CameraComparisonCycles; cycle++)
            {
                yield return MeasureMove(otherRestaurant, particleUpdate, transparentRender, rendererBounds, metrics);
                yield return MeasureMove(initialRestaurant, particleUpdate, transparentRender, rendererBounds, metrics);
            }

            Debug.Log(
                "[PERF-CAMERA-01A] " + phaseName
                + ": moves=" + CameraComparisonCycles * 2
                + ", frames=" + metrics.FrameCount
                + ", frameAvg=" + metrics.FrameAverageMilliseconds.ToString("F3") + "ms"
                + ", frameMax=" + metrics.FrameMaxMilliseconds.ToString("F3") + "ms"
                + FormatRecorderMetric("ParticleSystem.Update", particleUpdate.Valid, metrics.ParticleUpdate)
                + FormatRecorderMetric("Render.TransparentGeometry", transparentRender.Valid, metrics.TransparentRender)
                + FormatRecorderMetric("UpdateRendererBoundingVolumes", rendererBounds.Valid, metrics.RendererBounds));
        }
    }

    private static string FormatDelta(string metricName, double baseline, double excluded)
    {
        double difference = excluded - baseline;
        if (baseline <= 0d)
        {
            return ", " + metricName
                + "=" + difference.ToString("+0.000;-0.000;0.000") + "ms (percent unavailable)";
        }

        double percent = difference / baseline * 100d;
        return ", " + metricName
            + "=" + difference.ToString("+0.000;-0.000;0.000") + "ms"
            + " (" + percent.ToString("+0.0;-0.0;0.0") + "%)";
    }

    private IEnumerator MeasureMove(
        RestaurantType target,
        ProfilerRecorder particleUpdate,
        ProfilerRecorder transparentRender,
        ProfilerRecorder rendererBounds,
        CameraComparisonMetrics metrics)
    {
        MoveCamera(target);
        while (_isMoveAction)
        {
            yield return null;
            metrics.RecordFrame(
                Time.unscaledDeltaTime * 1000d,
                particleUpdate.Valid ? particleUpdate.LastValue : 0,
                transparentRender.Valid ? transparentRender.LastValue : 0,
                rendererBounds.Valid ? rendererBounds.LastValue : 0);
        }
    }

    private static string FormatRecorderMetric(
        string markerName,
        bool recorderValid,
        CameraMarkerMetrics metrics)
    {
        if (!recorderValid)
            return ", " + markerName + "=unavailable";

        return ", " + markerName
            + "Avg=" + metrics.AverageMilliseconds.ToString("F3") + "ms"
            + ", " + markerName
            + "Max=" + metrics.MaxMilliseconds.ToString("F3") + "ms";
    }

    private sealed class CameraComparisonMetrics
    {
        internal readonly CameraMarkerMetrics ParticleUpdate = new CameraMarkerMetrics();
        internal readonly CameraMarkerMetrics TransparentRender = new CameraMarkerMetrics();
        internal readonly CameraMarkerMetrics RendererBounds = new CameraMarkerMetrics();

        internal int FrameCount { get; private set; }
        internal double FrameAverageMilliseconds =>
            FrameCount == 0 ? 0d : _frameTotalMilliseconds / FrameCount;
        internal double FrameMaxMilliseconds { get; private set; }

        private double _frameTotalMilliseconds;

        internal void RecordFrame(
            double frameMilliseconds,
            long particleUpdateNanoseconds,
            long transparentRenderNanoseconds,
            long rendererBoundsNanoseconds)
        {
            FrameCount++;
            _frameTotalMilliseconds += frameMilliseconds;
            FrameMaxMilliseconds = Math.Max(FrameMaxMilliseconds, frameMilliseconds);
            ParticleUpdate.Record(particleUpdateNanoseconds);
            TransparentRender.Record(transparentRenderNanoseconds);
            RendererBounds.Record(rendererBoundsNanoseconds);
        }
    }

    private sealed class CameraMarkerMetrics
    {
        internal double AverageMilliseconds =>
            _sampleCount == 0 ? 0d : _totalNanoseconds / _sampleCount / 1000000d;
        internal double MaxMilliseconds => _maxNanoseconds / 1000000d;

        private int _sampleCount;
        private double _totalNanoseconds;
        private long _maxNanoseconds;

        internal void Record(long nanoseconds)
        {
            _sampleCount++;
            _totalNanoseconds += nanoseconds;
            _maxNanoseconds = Math.Max(_maxNanoseconds, nanoseconds);
        }
    }
#endif

    // 📌 터치 입력 처리
    private void HandleTouchInput()
    {
        if (!UpdateTouchInputState(Input.touchCount)) return;
        Touch touch = Input.GetTouch(0);
        ProcessPointerInputFrame(touch.fingerId, touch.position, touch.phase, Time.unscaledTime);
    }

    private bool UpdateTouchInputState(int touchCount)
    {
        if (touchCount != 1)
        {
            if (touchCount > 1) _waitForAllTouchesReleased = true;
            else _waitForAllTouchesReleased = false;
            CancelWorldPointerGesture();
            return false;
        }
        // After a second finger joins, neither remaining finger may resume the gesture.
        return !_waitForAllTouchesReleased;
    }

    // Platform polling and input processing share this path with isolated frame replay.
    private void ProcessTouchInputFrame(Vector2 position, TouchPhase phase)
    {
        ProcessPointerInputFrame(0, position, phase, Time.unscaledTime);
    }

    public void ProcessPointerInputFrame(int pointerId, Vector2 position, TouchPhase phase, float unscaledTime)
    {
        bool blocked = _isMoveAction || UserInfo.IsTutorialStart || IsWorldInputBlocked
            || (_navigationCoordinator != null && _navigationCoordinator.GetOpenViewCount() != 0);
        if (blocked)
        {
            CancelWorldPointerGesture();
            return;
        }

        if ((_activeWorldPointerGesture != null || _tapOnlyWorldPointerOwner != null)
            && pointerId != _worldPointerId)
        {
            CancelWorldPointerGesture();
            return;
        }

        switch (phase)
        {
            case TouchPhase.Began:
                CancelWorldPointerGesture();
                if (_isMoveAction) return;
                _worldPointerWasConsumed = false;
                _worldPointerId = pointerId;
                if (IsPointerOverUI(position)) return;

                IWorldPointerGestureHandler candidate = _worldPointerGestureHandler;
                if (candidate != null && candidate.TryBegin(pointerId, position, unscaledTime))
                {
                    _worldPointerWasConsumed = true;
                    _activeWorldPointerGesture = candidate;
#if UNITY_EDITOR
                    EditorLastWorldTapDiagnostic = "world gesture accepted; pointer=" + pointerId;
#endif
                    return;
                }
                BeginWorldTap(position);
                // Cooldown/protected fairies and authored props are still interactive
                // targets. Keep their ordinary completed-tap route, but never reinterpret
                // a failed pickup or a prop swipe as dragging the background camera.
                if (candidate != null && candidate.BlocksCameraDrag(position))
                {
                    _tapOnlyWorldPointerOwner = candidate;
#if UNITY_EDITOR
                    EditorLastWorldTapDiagnostic = "world target reserved for tap; camera drag excluded; pointer=" + pointerId;
#endif
                    return;
                }
                Vector2 worldPosition = _cam.ScreenToWorldPoint(position);
                if (!IsTouchingDraggableSprite(worldPosition))
                {
                    _isDragging = false;
                    return;
                }
                _startTouchPos = position;
                _startCamPos = _cam.transform.position;
                _isDragging = true;
                break;

            case TouchPhase.Moved:
            case TouchPhase.Stationary:
                if (_worldPointerWasConsumed)
                {
                    if (IsPointerOverUI(position)) CancelWorldPointerGesture();
                    else _activeWorldPointerGesture?.Move(pointerId, position, unscaledTime);
                    return;
                }
                if (phase == TouchPhase.Stationary) break;
                TrackWorldTap(position);
                if (_isDragging) ProcessDrag(position);
                break;

            case TouchPhase.Ended:
            case TouchPhase.Canceled:
                if (_worldPointerWasConsumed)
                {
                    IWorldPointerGestureHandler active = _activeWorldPointerGesture;
                    _activeWorldPointerGesture = null;
                    _tapCandidate = false;
                    _isDragging = _isDraggingEnabled = false;
                    // Keep the consumed latch until a new Began so a late release can never become a tap.
                    if (phase == TouchPhase.Ended && !IsPointerOverUI(position))
                        active?.End(pointerId, position, unscaledTime);
                    else active?.Cancel();
                    return;
                }
                // Release tap-only ownership before dispatch: a valid tap may open
                // UI and cancel input without recursively cancelling this completed press.
                if (phase == TouchPhase.Canceled)
                {
                    CancelWorldPointerGesture();
                    return;
                }
                _tapOnlyWorldPointerOwner = null;
                CompletePointerInput(position, true);
                break;
        }
    }

    // 📌 마우스 입력 처리 (Unity 에디터 전용)
    private void HandleMouseInput()
    {
        ProcessMouseInputFrame(Input.mousePosition, Input.GetMouseButtonDown(0), Input.GetMouseButton(0), Input.GetMouseButtonUp(0));
    }

    private void ProcessMouseInputFrame(Vector2 position, bool down, bool held, bool up)
    {
        if (down) ProcessPointerInputFrame(-1, position, TouchPhase.Began, Time.unscaledTime);
        if (held) ProcessPointerInputFrame(-1, position, TouchPhase.Moved, Time.unscaledTime);
        if (up) ProcessPointerInputFrame(-1, position, TouchPhase.Ended, Time.unscaledTime);
    }

    private void CompletePointerInput(Vector2 position, bool allowTap)
    {
        // A background press only arms dragging. An unhandled tap is still a tap,
        // so retain the actual drag state before clearing the pointer flags.
        bool dragged = _isDragging && _isDraggingEnabled;
        bool tapped = allowTap && CompleteWorldTap(position);
        _tapCandidate = false;
        _isDragging = _isDraggingEnabled = false;
        _cameraDragMoved = false;
        if (dragged && !tapped) HandleCameraSnapBackOrMove();
    }

    private void ProcessDrag(Vector2 currentPos)
    {
        _currentTouchPos = currentPos;
        Vector2 delta = _currentTouchPos - _startTouchPos;
        float distance = delta.magnitude;

        // 🔹 초기 일정 거리 이내에서는 이동 금지 & 이동 방향 결정
        if (!_isDraggingEnabled)
        {
            if (distance < _initialTouchThreshold * (Screen.dpi > 0f ? Screen.dpi : 96f) / 2.54f) // cm -> pixels, including displays without DPI
            {
                return;
            }

            // 🔹 처음 드래그 시 X축 또는 Y축 이동 방향 결정
            _moveHorizontally = Mathf.Abs(delta.x) > Mathf.Abs(delta.y);
            _isDraggingEnabled = true; // 이동 가능 상태 활성화
        }

        // 🔹 X축 또는 Y축 이동만 허용 (초기 결정된 방향 유지)
        Vector2 moveDelta = delta;
        if (_moveHorizontally)
        {
            moveDelta.y = 0; // X축 이동만 허용 (Y축 무시)
        }
        else
        {
            moveDelta.x = 0; // Y축 이동만 허용 (X축 무시)
        }

        // 🔹 이동 거리 기반으로 속도 조절 (주석처리 - 스무스한 이동을 위해)
        float speedFactor = 1.0f;
        /*
        float camDistance = (_cam.transform.position - _startCamPos).magnitude;
        if (camDistance > _moveThreshold)
        {
            float normalizedDistance = Mathf.Clamp01((camDistance - _moveThreshold) / (_moveThreshold * 0.9f));
            speedFactor = Mathf.Lerp(1.0f, 0.05f, normalizedDistance); // 점진적 속도 감소
        }
        */

        // 🔹 최종 이동 적용 (현재 위치에서 이동값 추가)
        Vector3 moveAmount = new Vector3(-moveDelta.x, -moveDelta.y, 0) * Time.fixedDeltaTime * _dragSpeed * speedFactor;
        Vector3 newPosition = _cam.transform.position + moveAmount;
        
        // 🔹 카메라 위치를 경계 내로 제한
        newPosition = ClampCameraPosition(newPosition);
        OnPreviewFloorHandler?.Invoke(CurrentFloor == ERestaurantFloorType.Floor2 && newPosition.y > _floor2Pos_Y
            ? ERestaurantFloorType.Floor3 : CurrentFloor);
        if (newPosition != _cam.transform.position) _cameraDragMoved = true;
        _cam.transform.position = newPosition;

        // 🔹 새로운 기준점 설정 (이전 터치 위치 업데이트)
        _startTouchPos = currentPos;  // ✅ 터치 이동량을 누적하지 않고 갱신
    }



    // 📌 터치/마우스가 특정 레이어에서 감지되었는지 확인
    private bool IsTouchingDraggableSprite(Vector2 touchWorldPosition)
    {
        Vector3 rayOrigin = _cam.ScreenToWorldPoint(new Vector3(touchWorldPosition.x, touchWorldPosition.y, _cam.nearClipPlane));
        Vector3 rayDirection = _cam.transform.forward;

        int ignoredLayers = _ignoredLayer.value; // 무시할 레이어
        int detectionMask = _draggableLayerMask & ~ignoredLayers; // 무시할 레이어 제외

        if (Physics.Raycast(rayOrigin, rayDirection, out RaycastHit hit, 30f, detectionMask))
        {
            return true;
        }
        return false;
    }

    // 📌 UI 위에서 터치 감지 방지
    private bool IsPointerOverUI()
    {
        return IsPointerOverUI(Input.mousePosition);
    }

    private bool IsPointerOverUI(Vector2 screenPosition)
    {
        if (EventSystem.current == null) return false;
        if (_uiPointerEventData == null || _uiPointerEventSystem != EventSystem.current)
        {
            _uiPointerEventSystem = EventSystem.current;
            _uiPointerEventData = new PointerEventData(_uiPointerEventSystem);
        }
        _uiPointerEventData.Reset();
        _uiPointerEventData.position = screenPosition;
        _uiPointerResults.Clear();
        EventSystem.current.RaycastAll(_uiPointerEventData, _uiPointerResults);

        foreach (var result in _uiPointerResults)
        {
            if (((1 << result.gameObject.layer) & _ignoredLayer) != 0)
            {
                continue;
            }

            return true;
        }

        return IsPointerOverNonInteractableUI(_uiPointerEventData);
    }

    private void BeginWorldTap(Vector2 position)
    {
        _tapStartPosition = position;
        _tapCandidate = !_isMoveAction && !IsWorldInputBlocked && !IsPointerOverUI(position);
#if UNITY_EDITOR
        EditorLastWorldTapDiagnostic = "began: candidate=" + _tapCandidate + "; moving=" + _isMoveAction
            + "; blocked=" + IsWorldInputBlocked + "; pixel=" + position;
#endif
    }

    private void TrackWorldTap(Vector2 position)
    {
        float tolerance = Mathf.Max(12f, Screen.dpi * 0.15f / 2.54f);
        if ((position - _tapStartPosition).sqrMagnitude > tolerance * tolerance) _tapCandidate = false;
    }

    private bool CompleteWorldTap(Vector2 position)
    {
        TrackWorldTap(position);
        bool eligible = _tapCandidate && !_isDraggingEnabled && !_isMoveAction
            && !IsWorldInputBlocked && !IsPointerOverUI(position);
        _tapCandidate = false;
#if UNITY_EDITOR
        EditorLastWorldTapDiagnostic = "completed: eligible=" + eligible + "; dragging=" + _isDraggingEnabled
            + "; moving=" + _isMoveAction + "; blocked=" + IsWorldInputBlocked
            + "; handlers=" + (OnWorldTapHandler?.GetInvocationList().Length ?? 0) + "; pixel=" + position;
#endif
        if (!eligible || OnWorldTapHandler == null) return false;
        foreach (Func<Vector2, bool> handler in OnWorldTapHandler.GetInvocationList())
            if (handler(position))
            {
#if UNITY_EDITOR
                EditorLastWorldTapDiagnostic += "; consumed=" + handler.Method.DeclaringType?.Name + "." + handler.Method.Name;
#endif
                return true;
            }
#if UNITY_EDITOR
        EditorLastWorldTapDiagnostic += "; unhandled";
#endif
        return false;
    }

    private bool IsPointerOverNonInteractableUI(PointerEventData eventData)
    {
        foreach (GraphicRaycaster gr in _graphicRaycasters)
        {
            if (gr == null || !gr.isActiveAndEnabled) continue;
            _uiPointerResults.Clear();
            gr.Raycast(eventData, _uiPointerResults);

            foreach (var result in _uiPointerResults)
            {
                if (((1 << result.gameObject.layer) & _ignoredLayer) != 0)
                {
                    continue;
                }
                return true;
            }
        }
        return false;
    }


    private void HandleCameraSnapBackOrMove()
    {
        Vector3 currentPos = _cam.transform.position;
        Vector3 targetPos = _targetPosDic[CurrentFloor][CurrentRestaurant];

        // An out-and-back/clamped drag may already be at rest. Keep the public
        // MoveCamera lifecycle intact for initialization and explicit navigation.
        if (currentPos == targetPos) return;

        float xDiff = currentPos.x - targetPos.x; // X축 이동 거리
        float yDiff = currentPos.y - targetPos.y; // Y축 이동 거리

        ERestaurantFloorType nextFloor = CurrentFloor;
        RestaurantType nextRestaurant = CurrentRestaurant;

        // 🔹 Hall ↔ Kitchen 전환
        if (Mathf.Abs(xDiff) >= _moveThreshold)
        {
            nextRestaurant = (xDiff > 0) ? RestaurantType.Hall : RestaurantType.Kitchen;
        }

        // 🔹 층 이동 (Floor 증가 & 감소)
        if (Mathf.Abs(yDiff) >= _moveThreshold) // 변수화된 거리 사용
        {
            int nextFloorIndex = (int)CurrentFloor + (yDiff > 0 ? 1 : -1);


            //TODO:층수 3층제한에서 길이로 변경필요
            // 범위를 벗어나면 원래 위치로 복귀
            if (nextFloorIndex >= (int)ERestaurantFloorType.Length|| nextFloorIndex < (int)ERestaurantFloorType.Floor1)
            {
                MoveCamera(CurrentFloor, CurrentRestaurant);
                return;
            }

            nextFloor = (ERestaurantFloorType)nextFloorIndex;
        }

        // 🔹 최종 이동 결정
        if (nextFloor != CurrentFloor || nextRestaurant != CurrentRestaurant)
        {
            MoveCamera(nextFloor, nextRestaurant);
        }
        else
        {
            MoveCamera(CurrentFloor, CurrentRestaurant);
        }
    }

    // 📌 카메라 위치를 경계 내로 제한하는 메서드
    private Vector3 ClampCameraPosition(Vector3 position)
    {
        Vector3 boundsCenter = _boundsOffset;
        Vector3 halfSize = _boundsSize * 0.5f;
        
        float clampedX = Mathf.Clamp(position.x, boundsCenter.x - halfSize.x, boundsCenter.x + halfSize.x);
        float clampedY = Mathf.Clamp(position.y, boundsCenter.y - halfSize.y, boundsCenter.y + halfSize.y);
        return new Vector3(clampedX, clampedY, position.z);
    }

    // 📌 기즈모로 카메라 경계 영역 표시
    private void OnDrawGizmos()
    {
        if (!_showBoundsGizmo) return;
        
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireCube(_boundsOffset, _boundsSize);
        
        // 반투명한 영역도 표시
        Gizmos.color = new Color(1f, 1f, 0f, 0.1f);
        Gizmos.DrawCube(_boundsOffset, _boundsSize);
    }
}
