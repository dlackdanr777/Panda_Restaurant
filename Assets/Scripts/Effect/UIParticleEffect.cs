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
        if (!_rented)
            return;

        _particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        _particleSystem.Play(true);
        _hideCoroutine = StartCoroutine(StartHide(_playVersion));
    }

    private void OnDisable()
    {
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
