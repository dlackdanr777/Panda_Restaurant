using Muks.Tween;
using UnityEngine;


public class LoopTweenAnchoredPosition : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private RectTransform _target;

    [Space]
    [Header("Animation Option")]
    [SerializeField] private Vector2 _movePos;
    [SerializeField] private float _duration;
    [SerializeField] private Ease _ease;

    private Vector2 _startPos;
    private TweenRectTransformAnchoredPosition _tweenData;

    public void Awake()
    {
        if(_target == null)
            _target = GetComponent<RectTransform>();

        if (_target)
            _startPos = _target.anchoredPosition;
    }

    public void OnEnable()
    {
        if (!_target)
            return;

        _target.anchoredPosition = _startPos;
        _tweenData = _target.TweenOwnedAnchoredPosition(_tweenData, _startPos + _movePos, _duration, _ease);
        _tweenData.Loop(LoopType.Yoyo);
    }

    private void OnDisable()
    {
        if (_tweenData)
            _tweenData.Clear();
    }

    private void OnDestroy()
    {
        if (_tweenData)
            Destroy(_tweenData);
    }
}
