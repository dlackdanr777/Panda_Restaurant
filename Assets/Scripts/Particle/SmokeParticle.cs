using System.Collections;
using UnityEngine;

public class SmokeParticle : MonoBehaviour
{
    [SerializeField] private ParticleSystem _particleSystem;

    private IEnumerator _ienumerator;

#if UNITY_EDITOR
    private bool _apOwned, _apLeaseBound;
    private ObjectPoolManager.ApLeaseToken _apLease;
    private Coroutine _apRoutine;
    internal void ApBindOwnership()
    {
        if (_particleSystem == null) throw new System.InvalidOperationException("AP smoke particle system is missing.");
        _apOwned = true;
    }
    internal void ApBindLease(ObjectPoolManager.ApLeaseToken lease)
    {
        if (!_apOwned || _apLeaseBound || !ObjectPoolManager.IsApLeaseCurrent(this, lease))
            throw new System.InvalidOperationException("AP smoke lease is unavailable.");
        _apLease = lease; _apLeaseBound = true;
    }
    internal void ApSuspend()
    {
        _apLeaseBound = false;
        if (_apRoutine != null) { StopCoroutine(_apRoutine); _apRoutine = null; }
        if (_particleSystem != null) _particleSystem.Stop();
    }
    internal void ApCancelCallbacks() { ApSuspend(); }
    internal void ApEmit(ObjectPoolManager.ApLeaseToken lease)
    {
        if (!_apOwned || !_apLeaseBound || !ObjectPoolManager.IsApLeaseCurrent(this, lease) || _particleSystem == null)
            throw new System.InvalidOperationException("AP smoke emission has no current lease.");
        _particleSystem.Emit(1);
    }
    private IEnumerator ApHide(ObjectPoolManager.ApLeaseToken lease)
    {
        if (_particleSystem == null || !ObjectPoolManager.IsApLeaseCurrent(this, lease)) yield break;
        _particleSystem.Play();
        yield return YieldCache.WaitForSeconds(_particleSystem.duration);
        ObjectPoolManager.TryReturnApEffect(this, lease);
    }
#endif

    public void Init()
    {
        _ienumerator = StartHide(_particleSystem.duration);
    }

    public void Play()
    {
#if UNITY_EDITOR
        // The AP spawn path emits while it still holds its captured lease.
        // An unqualified old caller must not emit into a new lease.
        if (_apOwned) return;
#endif
        _particleSystem.Emit(1);
    }

    public void Stop()
    {
        _particleSystem.Stop();
    }


    public void SetScale(float size = 1)
    {
        size = Mathf.Clamp(size, 0.1f, 10f);
        transform.localScale = Vector3.one * size;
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
        if (_ienumerator != null)
            StopCoroutine(_ienumerator);
    }

    private IEnumerator StartHide(float duration)
    {
        _particleSystem.Play();
        yield return YieldCache.WaitForSeconds(duration);
        ObjectPoolManager.Instance.DespawnSmokeParticle(this);
    }
}
