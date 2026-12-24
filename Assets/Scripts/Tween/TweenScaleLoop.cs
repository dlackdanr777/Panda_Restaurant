using Muks.Tween;
using UnityEngine;

public class TweenScaleLoop : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private GameObject _target;

    [Space]
    [Header("Animation Option")]
    [SerializeField] private float _startDelay;
    [SerializeField] private Vector3 _firstStartScale;
    [SerializeField] private Vector3 _firstTargetScale;
    [SerializeField] private float _firstDuration;
    [SerializeField] private Ease _firstEase;

    [Space]
    [SerializeField] private float _middleDuration;

    [Space]
    [SerializeField] private Vector3 _lastStartScale;
    [SerializeField] private Vector3 _lastTargetScale;
    [SerializeField] private float _lastDuration;
    [SerializeField] private Ease _lastEase;
    [SerializeField] private float _loopDelay;

    private TweenTransformScale _tweenData;
    private int _playVersion;

    public void OnEnable()
    {
        if (!_target)
            return;

        _target.transform.localScale = _firstTargetScale;
        Invoke(nameof(TweenStart), _startDelay);
    }

    private void TweenStart()
    {
        QueueCycle(_playVersion);
    }

    private bool IsCurrent(int playVersion)
    {
        return this && isActiveAndEnabled && playVersion == _playVersion &&
            _target && _target.activeInHierarchy;
    }

    private void QueueCycle(int playVersion)
    {
        if (!IsCurrent(playVersion))
            return;

        Transform target = _target.transform;
        _tweenData = target.TweenOwnedScale(_tweenData, _firstTargetScale, _firstDuration, _firstEase);
        _tweenData.OnStart(() => SetStartScale(playVersion, _firstStartScale));
        target.TweenOwnedScale(_tweenData, _firstTargetScale, _middleDuration, _firstEase);
        target.TweenOwnedScale(_tweenData, _lastTargetScale, _lastDuration, _lastEase)
            .OnStart(() => SetStartScale(playVersion, _lastStartScale));
        target.TweenOwnedScale(_tweenData, _lastTargetScale, _loopDelay, _lastEase)
            .OnComplete(() => QueueCycle(playVersion));
    }

    private void SetStartScale(int playVersion, Vector3 scale)
    {
        if (IsCurrent(playVersion))
            _target.transform.localScale = scale;
    }

    private void OnDisable()
    {
        ++_playVersion;
        CancelInvoke(nameof(TweenStart));
        if (_tweenData)
            _tweenData.Clear();
    }

    private void OnDestroy()
    {
        if (_tweenData)
            Destroy(_tweenData);
    }
}
