using UnityEngine;
using System.Collections;

public class UIParticleEffect : MonoBehaviour
{
    [SerializeField] private ParticleSystem _particleSystem;
    [SerializeField] private UIEffectType _type;
    public UIEffectType Type => _type;

    private ObjectPoolManager _pool;
    private Coroutine _hideCoroutine;
    private int _playVersion;
    private bool _rented;

#if UNITY_EDITOR
    private bool _apOwned, _apLeaseBound;
    private ObjectPoolManager.ApLeaseToken _apLease;
    private Coroutine _apRoutine;
    internal void ApBindOwnership()
    {
        if (_particleSystem == null) throw new System.InvalidOperationException("AP UI effect particle system is missing.");
        _apOwned = true;
    }
    internal void ApBindLease(ObjectPoolManager.ApLeaseToken lease)
    {
        if (!_apOwned || _apLeaseBound || !ObjectPoolManager.IsApLeaseCurrent(this, lease))
            throw new System.InvalidOperationException("AP UI effect lease is unavailable.");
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

    internal void Init(ObjectPoolManager pool)
    {
        _pool = pool;
        foreach (ParticleSystem particle in _particleSystem.GetComponentsInChildren<ParticleSystem>(true))
        {
            ParticleSystem.MainModule main = particle.main;
            main.playOnAwake = false;
        }
    }

    internal void Rent(Vector3 pos, Quaternion rot)
    {
        transform.SetPositionAndRotation(pos, rot);
        enabled = true;
        _rented = true;
        gameObject.SetActive(true);
        if (!isActiveAndEnabled)
            _pool.DespawnUIEffect(_type, this);
    }

    internal bool TryReturn(ObjectPoolManager pool)
    {
        if (!_rented || _pool != pool)
            return false;

        _rented = false;
        StopPlayback();
        return true;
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
        _particleSystem.Play(true);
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
            _pool.OnUIEffectDisabled(this);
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

        if (_particleSystem)
            _particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private IEnumerator StartHide(int playVersion)
    {
        do
        {
            yield return null;
            if (!_rented || playVersion != _playVersion)
                yield break;
        }
        while (_particleSystem.IsAlive(true));

        _hideCoroutine = null;
        if (_pool)
            _pool.DespawnUIEffect(_type, this);
    }
}
