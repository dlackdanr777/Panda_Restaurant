using Unity.VisualScripting;
using UnityEngine;
using System;
using System.Collections;

public class UIParticleEffect : MonoBehaviour
{
    [SerializeField] private ParticleSystem _particleSystem;
    [SerializeField] private UIEffectType _type;
    public UIEffectType Type => _type;

    private IEnumerator _ienumerator;
    private Coroutine _coroutine;

#if UNITY_EDITOR
    private bool _apOwned, _apLeaseBound;
    private ObjectPoolManager.ApLeaseToken _apLease;
    private Coroutine _apRoutine;
    internal void ApBindOwnership()
    {
        if (_particleSystem == null) throw new InvalidOperationException("AP UI effect particle system is missing.");
        _apOwned = true;
    }
    internal void ApBindLease(ObjectPoolManager.ApLeaseToken lease)
    {
        if (!_apOwned || _apLeaseBound || !ObjectPoolManager.IsApLeaseCurrent(this, lease))
            throw new InvalidOperationException("AP UI effect lease is unavailable.");
        _apLease = lease; _apLeaseBound = true;
    }
    internal void ApSuspend()
    {
        _apLeaseBound = false;
        if (_apRoutine != null) { StopCoroutine(_apRoutine); _apRoutine = null; }
        if (_particleSystem != null) _particleSystem.Stop();
    }
    internal void ApCancelCallbacks() { ApSuspend(); }
    private IEnumerator ApHide(ObjectPoolManager.ApLeaseToken lease)
    {
        if (_particleSystem == null || !ObjectPoolManager.IsApLeaseCurrent(this, lease)) yield break;
        _particleSystem.Play();
        yield return YieldCache.WaitForSeconds(_particleSystem.duration);
        ObjectPoolManager.TryReturnApEffect(this, lease);
    }
#endif

    [Obsolete]
    public void Init(UIEffectType type)
    {
        _ienumerator = StartHide(_particleSystem.duration);
        _type = type;
    }

    private void OnEnable()
    {
#if UNITY_EDITOR
        if (_apOwned)
        {
            if (_apLeaseBound && ObjectPoolManager.IsApLeaseCurrent(this, _apLease))
                _apRoutine = StartCoroutine(ApHide(_apLease));
            return;
        }
#endif
        if (_coroutine != null)
            StopCoroutine(_coroutine);

        if (_ienumerator != null)
            StartCoroutine(_ienumerator);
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
        if(_coroutine != null)
            StopCoroutine(_coroutine);

        ObjectPoolManager.Instance.DespawnUIEffect(_type, this);
    }

    private IEnumerator StartHide(float duration)
    {
        _particleSystem.Play();
        yield return YieldCache.WaitForSeconds(duration);
        gameObject.SetActive(false);
        ObjectPoolManager.Instance.DespawnUIEffect(_type, this);
    }


    
}
