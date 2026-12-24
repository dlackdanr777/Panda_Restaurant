using Muks.PathFinding.AStar;
using Muks.Tween;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;


public enum CustomerState
{
    Idle,
    Run,
    Sit,
    Eat,
    Action,
    Length
}


public class Customer : MonoBehaviour
{
    [SerializeField] private bool _drawPath;

    [Space]
    [Header("Components")]
    [SerializeField] protected GameObject _moveObj;
    [SerializeField] protected Animator _animator;
    [SerializeField] protected Transform _spriteParent;
    [SerializeField] protected SpriteRenderer _spriteRenderer;

    protected CustomerData _customerData;
    public CustomerData CustomerData => _customerData;

    protected ERestaurantFloorType _visitFloor;
    public ERestaurantFloorType VisitFloor => _visitFloor;

    protected CustomerState _currentState;
    protected Coroutine _moveCoroutine;
    protected Coroutine _teleportCoroutine;
    protected Action _moveCompleted;
    protected Vector2 _targetPos;
    protected int _targetFloor;
    protected int _moveEndDir;
    protected float _moveSpeed;
    protected bool _isStairsMove;
    protected List<Vector2> _path;
    private Action _movePathFailed;

    protected CustomerController _customerController;
    protected TableManager _tableManager;

    // AStar 경로 탐색 race condition 방지용 시퀀스 ID
    // Move()가 여러 번 빠르게 호출될 때 오래된 콜백을 무시하기 위함
    private int _moveSequenceId = 0;
    private bool _hasMoved;
    private int _moveRoutineId;
    private sealed class MoveRoutineState { internal bool Finished; }
    protected int CurrentMovementRoutineId => _moveRoutineId;
    protected bool IsCurrentMoveRoutine(int sequence, int routineId)
        => sequence == _moveSequenceId && routineId == _moveRoutineId;

    /// <summary>Move()가 한 번이라도 호출됐는지 여부(대기열 등에서 중복 이동 요청 판단용)</summary>
    public bool HasMoved => _hasMoved;
    /// <summary>마지막으로 Move() 요청한 목표 위치</summary>
    public Vector2 TargetPos => _targetPos;



    // A delayed callback is bound to its AP lease at scheduling time. Outside
    // AP this leaves the existing game callback unchanged.
    protected Action GuardApScheduledCallback(Action callback)
    {
#if UNITY_EDITOR
        return ObjectPoolManager.CaptureApActorCallback(this, callback);
#else
        return callback;
#endif
    }

    protected TweenWait ScheduleCustomerWait(float duration, Action callback)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            return ObjectPoolManager.ScheduleApCustomerWait(this, duration, callback);
#endif
        return Tween.Wait(duration, GuardApScheduledCallback(callback));
    }

    protected void ReturnExceptionalCustomer()
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
        { ObjectPoolManager.ReturnApExceptionalCustomerAtValidatedBoundary(this); return; }
#endif
        if (this is SpecialCustomer special) ObjectPoolManager.Instance.DespawnSpecialCustomer(special);
        else if (this is GatecrasherCustomer gatecrasher) ObjectPoolManager.Instance.DespawnGatecrasherCustomer(gatecrasher);
    }

    public virtual void Init()
    {

    }


    public virtual void SetData(CustomerData data, CustomerController customerController, TableManager tableManager)
    {
        _customerData = data;
        _customerController = customerController;
        _tableManager = tableManager;
        _moveSpeed = data.MoveSpeed;

        _spriteParent.localScale = Vector3.one;
        _spriteParent.transform.localPosition = new Vector3(0, -AStar.Instance.NodeSize * 2, 0);
        _spriteRenderer.transform.localPosition = Vector3.zero;
        _spriteRenderer.sprite = data.Sprite;
        _spriteRenderer.color = Color.white;
    }


    public void FixSpritePosition(bool isFloor)
    {
        if (isFloor)
        {
            _spriteParent.localPosition = new Vector3(0, -AStar.Instance.NodeSize * 2, 0);
            _spriteRenderer.transform.localPosition = Vector3.zero;
        }
        else
        {
            _spriteParent.localPosition = new Vector3(0, -0.2f, 0);
            _spriteRenderer.transform.localPosition = Vector3.zero;
        }
    }

    public void SetVisitFloor(ERestaurantFloorType floor)
    {
        _visitFloor = floor;
    }


    public virtual void SetSpriteDir(float dir)
    {
        if (dir < 0) _spriteRenderer.flipX = false;
        else if (0 < dir) _spriteRenderer.flipX = true;
    }

    public void SetLayer(string sortingLayerName, int orderInLayer)
    {
        _spriteRenderer.sortingLayerName = sortingLayerName;
        _spriteRenderer.sortingOrder = orderInLayer;
    }

    public void SetOrderLayer(int orderInLayer)
    {
        _spriteRenderer.sortingOrder = orderInLayer;
    }

    public bool HasPathFailure { get; private set; }
    internal int MovementSequenceId => _moveSequenceId;

    public bool ConfirmReachedMoveTarget()
    {
        float tolerance = AStar.Instance.NodeSize * 1.5f;
        bool sameRegion = Mathf.Abs(_tableManager.GetDoorPos(RestaurantType.Hall, transform.position).y
            - _tableManager.GetDoorPos(RestaurantType.Hall, _targetPos).y) < tolerance;
        if (sameRegion && Vector2.Distance(transform.position, _targetPos) <= tolerance) return true;
        HasPathFailure = true; return false;
    }

    public void Move(Vector2 targetPos, int moveEndDir = 0, Action onCompleted = null, Action onPathFailed = null)
    {
        if (_moveCoroutine != null)
            StopCoroutine(_moveCoroutine);
        _moveCoroutine = null;

        if (_teleportCoroutine != null)
            StopCoroutine(_teleportCoroutine);

        HasPathFailure = false;
#if UNITY_EDITOR
        // Bind both completion and failure at request time, not callback time.
        _moveCompleted = ObjectPoolManager.CaptureApActorCallback(this, onCompleted);
        _movePathFailed = ObjectPoolManager.CaptureApActorCallback(this, onPathFailed);
#else
        _moveCompleted = onCompleted;
        _movePathFailed = onPathFailed;
#endif
        _hasMoved = true;

        Vector3 customerDoorPos = _tableManager.GetDoorPos(RestaurantType.Hall, transform.position);
        Vector3 targetDoorPos = _tableManager.GetDoorPos(RestaurantType.Hall, targetPos);
        _targetPos = targetPos;
        _moveEndDir = moveEndDir;

        bool isEqualPos = customerDoorPos.y == targetDoorPos.y;
        Vector3 pathPos = isEqualPos ? targetPos : customerDoorPos;

        // 시퀀스 ID를 캡처해두고, 콜백 실행 시점에 현재 ID와 비교
        // 다르면 이미 새로운 Move()가 호출된 것이므로 오래된 경로 무시
        int seqId = ++_moveSequenceId;
        StopTeleportRoutine();
        bool pathResponseHandled = false;
        AStar.Instance.RequestPath(_moveObj.transform.position, pathPos, nodeList =>
        {
            if (_moveSequenceId != seqId)
            {
                DebugLog.Log($"[Customer] 오래된 경로 탐색 결과 무시 (seqId={seqId}, current={_moveSequenceId})");
                return;
            }
            if (pathResponseHandled) return;
            pathResponseHandled = true;
            if (nodeList == null || nodeList.Count == 0) { ReportPathFailure(seqId); return; }
            if (isEqualPos) TargetMove(nodeList);
            else StairsMove(nodeList, seqId);
        });
    }


    // Invalidates queued path results as well as the active movement when pooled/reassigned.
    protected void InvalidateMovement(bool resetVisit = false)
    {
        ++_moveSequenceId;
        if (resetVisit) _hasMoved = false;
        _moveCompleted = null;
        _movePathFailed = null;
        if (_moveCoroutine != null) StopCoroutine(_moveCoroutine);
        _moveCoroutine = null;
        StopTeleportRoutine();
    }

    protected virtual void OnDisable()
    {
        InvalidateMovement(true);
    }

    internal bool RetargetCurrentMove(Vector2 target)
    {
        if (_moveCompleted == null || !isActiveAndEnabled) return false;
        Move(target, _moveEndDir, _moveCompleted, _movePathFailed);
        return true;
    }

    private void ReportPathFailure(int sequence)
    {
        if (sequence != _moveSequenceId) return;
        HasPathFailure = true;
        Action callback = _movePathFailed;
        _movePathFailed = null;
        callback?.Invoke();
    }

    public void StopMove()
    {
        InvalidateMovement();
        if (_moveCoroutine != null)
            StopCoroutine(_moveCoroutine);

        StopTeleportRoutine();
        ChangeState(CustomerState.Idle);
    }

    // 텔레포트 코루틴 중단 시 TweenAlpha도 반드시 함께 중단하고 알파 복원
    // TweenAlpha는 코루틴과 독립적으로 실행되므로 코루틴만 Stop하면 알파 0 고착 버그 발생
    private void StopTeleportRoutine()
    {
        if (_teleportCoroutine == null)
            return;
        StopCoroutine(_teleportCoroutine);
        _teleportCoroutine = null;
        _spriteRenderer.TweenStop();
        _spriteRenderer.color = Color.white;
    }


    public virtual void ChangeState(CustomerState state)
    {
        if (_currentState == state)
            return;

        _currentState = state;
        _animator.SetInteger("State", (int)_currentState);

    }


    private void StartMoveRoutine(List<Vector2> nodes, int sequence, Action onCompleted = null)
    {
        int routineId = ++_moveRoutineId;
        var state = new MoveRoutineState();
        var routine = TrackMoveRoutine(MoveRoutine(nodes, onCompleted), sequence, routineId, state);
        Coroutine handle = StartCoroutine(routine);
        if (!state.Finished && IsCurrentMoveRoutine(sequence, routineId)) _moveCoroutine = handle;
    }

    private IEnumerator TrackMoveRoutine(IEnumerator routine, int sequence, int routineId, MoveRoutineState state)
    {
        try
        {
            while (routine.MoveNext()) yield return routine.Current;
        }
        finally
        {
            state.Finished = true;
            (routine as IDisposable)?.Dispose();
            if (IsCurrentMoveRoutine(sequence, routineId)) _moveCoroutine = null;
        }
    }

    protected void FinishMoveRoutine(int sequence, int routineId, bool stairs, Action onCompleted)
    {
        if (!IsCurrentMoveRoutine(sequence, routineId)) return;
        _moveCoroutine = null;
        ChangeState(CustomerState.Idle);
        if (!IsCurrentMoveRoutine(sequence, routineId)) return;
        SetSpriteDir(_moveEndDir);
        if (!IsCurrentMoveRoutine(sequence, routineId)) return;
        onCompleted?.Invoke();
        if (stairs || !IsCurrentMoveRoutine(sequence, routineId)) return;
        Action completed = _moveCompleted;
        _moveCompleted = null;
        completed?.Invoke();
    }

    private void TargetMove(List<Vector2> nodeList)
    {
        if (_moveCoroutine != null)
            StopCoroutine(_moveCoroutine);
        _moveCoroutine = null;

        StopTeleportRoutine();

        _isStairsMove = false;
        StartMoveRoutine(nodeList, _moveSequenceId);
    }


    private void StairsMove(List<Vector2> nodeList, int sequence)
    {
        if (_moveCoroutine != null)
            StopCoroutine(_moveCoroutine);
        _moveCoroutine = null;

        StopTeleportRoutine();

        _isStairsMove = true;
        StartMoveRoutine(nodeList, sequence, () =>
        {
            if (sequence != _moveSequenceId) return;
            _teleportCoroutine = StartCoroutine(TeleportFloorRoutine(() =>
            {
                if (sequence != _moveSequenceId) return;
                bool finalPathHandled = false;
                AStar.Instance.RequestPath(_tableManager.GetDoorPos(RestaurantType.Hall, _targetPos), _targetPos,
                    path => { if (sequence != _moveSequenceId || finalPathHandled) return; finalPathHandled = true; if (path == null || path.Count == 0) { ReportPathFailure(sequence); return; } TargetMove(path); });
            }));
        });
    }


    protected virtual IEnumerator MoveRoutine(List<Vector2> nodeList, Action onCompleted = null)
    {
        int sequence = MovementSequenceId;
        int routineId = CurrentMovementRoutineId;
        bool stairs = _isStairsMove;
        if (!IsCurrentMoveRoutine(sequence, routineId)) yield break;
        _path = nodeList;
        transform.position = nodeList[0];
        // 현재 위치에서 너무 가까운 첫 노드들을 모두 제거 (순간이동 방지)
        Vector3 currentPos = _moveObj.transform.position;
        while (nodeList.Count > 1)
        {
            float dx = nodeList[0].x - currentPos.x;
            float dy = nodeList[0].y - currentPos.y;
            float distSqr = dx * dx + dy * dy;
            
            // 0.5 유닛 이내면 스킵
            if (distSqr < 0.25f)
                nodeList.RemoveAt(0);
            else
                break;
        }

        // nodeList가 비어있거나 모두 가까운 노드였을 경우 즉시 완료 처리
        if (nodeList.Count == 0)
        {
            FinishMoveRoutine(sequence, routineId, stairs, onCompleted);
            yield break;
        }

        _spriteRenderer.color = Color.white;
        
        Vector2 targetVec;
        Vector2 direction;
        float distanceSqr;
        float step;
        
        foreach (Vector2 vec in nodeList)
        {
            targetVec = vec;
            
            while (true)
            {
                if (!IsCurrentMoveRoutine(sequence, routineId)) yield break;
                currentPos = transform.position;
                
                // 거리 제곱 계산 (GC 없음)
                float dx = targetVec.x - currentPos.x;
                float dy = targetVec.y - currentPos.y;
                distanceSqr = dx * dx + dy * dy;
                
                if (distanceSqr <= 0.01f)
                    break;
                
                // 방향 계산 및 정규화 (재사용)
                float distance = Mathf.Sqrt(distanceSqr);
                direction.x = dx / distance;
                direction.y = dy / distance;
                
                SetSpriteDir(direction.x);
                
                step = Time.deltaTime * _moveSpeed * 0.7f;
                
                // MoveTowards 직접 구현 (GC 없음)
                if (distance > step)
                {
                    currentPos.x += direction.x * step;
                    currentPos.y += direction.y * step;
                }
                else
                {
                    currentPos.x = targetVec.x;
                    currentPos.y = targetVec.y;
                }
                
                _moveObj.transform.position = currentPos;
                ChangeState(CustomerState.Run);
                yield return null;
            }
        }

        FinishMoveRoutine(sequence, routineId, stairs, onCompleted);
    }


    private IEnumerator TeleportFloorRoutine(Action onCompleted)
    {
        yield return YieldCache.WaitForSeconds(0.6f);
        _spriteRenderer.color = Color.white;
#if UNITY_EDITOR
        Action teleportCompleted = () => _moveObj.transform.position = _tableManager.GetDoorPos(RestaurantType.Hall, _targetPos);
        teleportCompleted = ObjectPoolManager.CaptureApActorCallback(this, teleportCompleted);
        _spriteRenderer.TweenAlpha(0, 0.4f, Ease.Constant).OnComplete(teleportCompleted);
#else
        _spriteRenderer.TweenAlpha(0, 0.4f, Ease.Constant).OnComplete(() => _moveObj.transform.position = _tableManager.GetDoorPos(RestaurantType.Hall, _targetPos));
#endif
        //SetSpriteDir(-1);
        yield return YieldCache.WaitForSeconds(1f);
        _spriteRenderer.TweenAlpha(1, 0.4f, Ease.Constant);
        yield return YieldCache.WaitForSeconds(1f);
        _spriteRenderer.color = Color.white;
        onCompleted?.Invoke();
    }

    private void OnDrawGizmos()
    {
        if (!_drawPath)
            return;

        // 경로를 그리는 코드
        if (_path != null && _path.Count > 0)
        {
            Gizmos.color = Color.blue;

            for (int i = 0; i < _path.Count - 1; i++)
            {
                Gizmos.DrawLine(_path[i], _path[i + 1]);
            }
        }
    }
}
