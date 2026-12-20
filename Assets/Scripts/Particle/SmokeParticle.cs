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
        if (!_rented)
            return;

        _particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        _particleSystem.Play();
        _hideCoroutine = StartCoroutine(StartHide(_playVersion));
    }

    private void OnDisable()
    {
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
