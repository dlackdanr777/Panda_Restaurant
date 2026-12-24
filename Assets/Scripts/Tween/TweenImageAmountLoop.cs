using Muks.Tween;
using UnityEngine;
using UnityEngine.UI;

public class TweenImageAmountLoop : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private Image _target;

    [Space]
    [Header("Animation Option")]
    [SerializeField] private float _startDelay;
    [SerializeField] private float _startValue;
    [SerializeField] private float _targetValue;
    [SerializeField] private float _duration;
    [SerializeField] private Ease _ease;

    [Space]
    [SerializeField] private float _loopDuration;
    private TweenImageFillAmount _tweenData;
    private int _playVersion;

    public void OnEnable()
    {
        if (!_target)
            return;

        _target.fillAmount = _startValue;
        Invoke(nameof(TweenStart), _startDelay);
    }

    private void TweenStart()
    {
        QueueCycle(_playVersion);
    }

    private bool IsCurrent(int playVersion)
    {
        return this && isActiveAndEnabled && playVersion == _playVersion &&
            _target && _target.gameObject.activeInHierarchy;
    }

    private void QueueCycle(int playVersion)
    {
        if (!IsCurrent(playVersion))
            return;

        _tweenData = _target.TweenOwnedFillAmount(_tweenData, _targetValue, _duration, _ease);
        _tweenData.OnStart(() =>
        {
            if (IsCurrent(playVersion))
                _target.fillAmount = _startValue;
        });
        _target.TweenOwnedFillAmount(_tweenData, _targetValue, _loopDuration, _ease)
            .OnComplete(() => QueueCycle(playVersion));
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
