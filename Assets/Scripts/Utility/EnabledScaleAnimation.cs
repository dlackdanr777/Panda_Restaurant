using Muks.Tween;
using System;
using UnityEngine;

public class EnabledScaleAnimation : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private GameObject _target;

    [Space]
    [Header("Animation Option")]
    [SerializeField] private Vector3 _startScale;
    [SerializeField] private Vector3 _targetScale;
    [SerializeField] private float _duration;
    [SerializeField] private Ease _ease;

    private TweenTransformScale _tweenData;
    private int _playVersion;

    private Action _onStarted;
    private Action _onUpdated;
    private Action _onCompleted;

    public void SetCallBack(Action onStart, Action onUpdate, Action onComple)
    {
        _onStarted = onStart;
        _onUpdated = onUpdate;
        _onCompleted = onComple;
    }

    public void OnEnable()
    {
        if (!_target)
            return;

        Transform target = _target.transform;
        target.localScale = _startScale;
        _tweenData = target.TweenOwnedScale(_tweenData, _targetScale, _duration, _ease);
        int playVersion = _playVersion;
        _tweenData.OnStart(GuardCallback(_onStarted, playVersion));
        _tweenData.OnUpdate(GuardCallback(_onUpdated, playVersion));
        _tweenData.OnComplete(GuardCallback(_onCompleted, playVersion));
    }

    private Action GuardCallback(Action callback, int playVersion)
    {
        if (callback == null)
            return null;

        return () =>
        {
            if (this && isActiveAndEnabled && _target && playVersion == _playVersion)
                callback();
        };
    }

    private void OnDisable()
    {
        ++_playVersion;
        if (_tweenData)
            _tweenData.Clear();
    }

    private void OnDestroy()
    {
        if (_tweenData)
            Destroy(_tweenData);
    }
}
