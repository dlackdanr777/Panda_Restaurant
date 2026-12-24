using System;
using System.Collections;
using UnityEngine;

public class TouchEffect : MonoBehaviour
{
    private const float HIDE_TIME = 1f;

    [SerializeField] private Animator _animator;
    [SerializeField] private RectTransform _effectTransform;

    private Action<TouchEffect> _onEndHandler;
    private Coroutine _hideCoroutine;
    private bool _subscribed;

#if UNITY_EDITOR
    private bool _apOwned, _apLeaseBound;
    private ObjectPoolManager.ApLeaseToken _apLease;
    private Action _apSceneHandler;
    internal void ApBindOwnership()
    {
        if (_animator == null || _effectTransform == null)
            throw new InvalidOperationException("AP touch effect dependencies are missing.");
        _apOwned = true;
    }
    internal void ApBindLease(ObjectPoolManager.ApLeaseToken lease)
    {
        if (!_apOwned || _apLeaseBound || _apSceneHandler != null || !ObjectPoolManager.IsApLeaseCurrent(this, lease))
            throw new InvalidOperationException("AP touch effect lease is unavailable.");
        _apLease = lease; _apLeaseBound = true;
        // Capture this exact lease: an already-copied event invocation cannot
        // acquire the next generation's token after return and re-borrow.
        _apSceneHandler = () => ObjectPoolManager.TryReturnApEffect(this, lease);
        LoadingSceneManager.OnLoadSceneHandler += _apSceneHandler;
    }
    internal void ApSuspend()
    {
        _apLeaseBound = false;
        if (_apSceneHandler != null) { LoadingSceneManager.OnLoadSceneHandler -= _apSceneHandler; _apSceneHandler = null; }
        if (_hideCoroutine != null) { StopCoroutine(_hideCoroutine); _hideCoroutine = null; }
    }
    internal void ApCancelCallbacks() { ApSuspend(); }
    private IEnumerator ApHideRoutine(ObjectPoolManager.ApLeaseToken lease)
    {
        yield return new WaitForSeconds(HIDE_TIME);
        ObjectPoolManager.TryReturnApEffect(this, lease);
    }
#endif

    public void Init(Action<TouchEffect> onHideHandler)
    {
        if (!_subscribed)
        {
            LoadingSceneManager.OnLoadSceneHandler += OnLoadingScene;
            _subscribed = true;
        }
        _onEndHandler = onHideHandler;
    }

    public void StartEffect(Vector2 pos)
    {
#if UNITY_EDITOR
        if (_apOwned)
        {
            if (!_apLeaseBound || !ObjectPoolManager.IsApLeaseCurrent(this, _apLease)
                || _effectTransform == null || _animator == null)
                throw new InvalidOperationException("AP touch effect state is unavailable.");
            _effectTransform.SetAsFirstSibling();
            _effectTransform.transform.position = pos;
            if (_hideCoroutine != null) StopCoroutine(_hideCoroutine);
            _hideCoroutine = StartCoroutine(ApHideRoutine(_apLease));
            return;
        }
#endif
        if (_effectTransform == null || _animator == null)
        {
            Debug.LogWarning("Effect Transform or Animator is not set.");
            return;
        }
        if (!isActiveAndEnabled)
        {
            EndEffect();
            return;
        }
        _effectTransform.SetAsFirstSibling();
        _effectTransform.transform.position = pos;

        if (_hideCoroutine != null)
        {
            StopCoroutine(_hideCoroutine);
            _hideCoroutine = null;
        }
        _hideCoroutine = StartCoroutine(HideRoutine());
    }

    public void EndEffect()
    {
#if UNITY_EDITOR
        if (_apOwned)
        {
            // AP delayed completion uses its captured token, never this
            // unqualified ordinary-game endpoint.
            return;
        }
#endif
        gameObject.SetActive(false);
        _onEndHandler?.Invoke(this);
    }


    private void OnLoadingScene()
    {
        if (this && gameObject.activeSelf)
            EndEffect();
    }

    private void OnDestroy()
    {
        LoadingSceneManager.OnLoadSceneHandler -= OnLoadingScene;
        _onEndHandler = null;
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        if (_apOwned)
        {
            if (_apLeaseBound) ObjectPoolManager.TryReturnApEffect(this, _apLease);
            return;
        }
#endif
        if(_hideCoroutine != null)
        {
            StopCoroutine(_hideCoroutine);
            _hideCoroutine = null;
        }
    }

    private IEnumerator HideRoutine()
    {
        yield return new WaitForSeconds(HIDE_TIME);
        EndEffect();
        _hideCoroutine = null;
    }
}
