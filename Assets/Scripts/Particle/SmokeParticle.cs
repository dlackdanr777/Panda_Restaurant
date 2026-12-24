using System.Collections;
using UnityEngine;

public class SmokeParticle : MonoBehaviour
{
    [SerializeField] private ParticleSystem _particleSystem;

    private ObjectPoolManager _pool;
    private Coroutine _hideCoroutine;
    private int _playVersion;
    private bool _rented;
    private bool _emitted;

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
    internal void Init(ObjectPoolManager pool)
    {
        _pool = pool;
    }

    internal void Rent(Vector3 pos, Quaternion rot, float scale)
    {
        transform.SetPositionAndRotation(pos, rot);
        SetScale(scale);
        enabled = true;
        _rented = true;
        gameObject.SetActive(true);
        if (!isActiveAndEnabled)
            _pool.DespawnSmokeParticle(this);
    }

    public void Play()
    {
#if UNITY_EDITOR
        // The AP spawn path emits while it still holds its captured lease.
        // An unqualified old caller must not emit into a new lease.
        if (_apOwned) return;
#endif
        if (!_rented || _hideCoroutine == null || _emitted)
            return;

        _emitted = true;
        _particleSystem.Emit(1);
    }

    internal bool TryReturn(ObjectPoolManager pool)
    {
        if (!_rented || _pool != pool)
            return false;

        _rented = false;
        StopPlayback();
        return true;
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
        if (!_rented)
            return;

        _particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        _particleSystem.Play();
        _hideCoroutine = StartCoroutine(StartHide(_playVersion));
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
        if (!_rented)
            return;

        if (_pool)
            _pool.OnSmokeParticleDisabled(this);
        else
            TryReturn(_pool);
    }

    private void OnDestroy()
    {
        StopPlayback();
    }

    private void StopPlayback()
    {
        ++_playVersion;
        if (_hideCoroutine != null)
        {
            StopCoroutine(_hideCoroutine);
            _hideCoroutine = null;
        }

        _emitted = false;
        if (_particleSystem)
            _particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private IEnumerator StartHide(int playVersion)
    {
        yield return YieldCache.WaitForSeconds(_particleSystem.main.duration);
        if (!_rented || playVersion != _playVersion)
            yield break;

        _hideCoroutine = null;
        if (_pool)
            _pool.DespawnSmokeParticle(this);
    }
}
