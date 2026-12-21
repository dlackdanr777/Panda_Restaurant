using UnityEngine;

namespace Muks.Tween
{
    public class TweenRectTransformAnchoredPosition : TweenData
    {
        private Vector2 _startAnchoredPosition;
        private Vector2 _targetAnchoredPosition;
        private RectTransform _rectTransform;


        protected override void SetData(TweenDataSequence dataSequence)
        {
            base.SetData(dataSequence);

            if (_rectTransform == null)
                _rectTransform = (RectTransform)dataSequence.Component;

            _startAnchoredPosition = _rectTransform.anchoredPosition;
            _targetAnchoredPosition = (Vector2)dataSequence.TargetValue;
        }


        protected override void Update()
        {
#if UNITY_EDITOR
            int apTweenScope = 0;
            if (EditorApBound && !APTweenEditorBridge.TryEnterUpdate(this, out apTweenScope)) return;
            try
            {
#endif

            base.Update();

            float percent = _percentHandler[_tweenMode](ElapsedDuration, TotalDuration);

            _rectTransform.anchoredPosition = Vector2.LerpUnclamped(_startAnchoredPosition, _targetAnchoredPosition, percent);
        
#if UNITY_EDITOR
            }
            catch
            {
                if (apTweenScope != 0) APTweenEditorBridge.FailUpdate(apTweenScope);
                throw;
            }
            finally { if (apTweenScope != 0) APTweenEditorBridge.ExitUpdate(apTweenScope); }
#endif
        }


        protected override void TweenCompleted()
        {
            if (_tweenMode != Ease.Spike)
                _rectTransform.anchoredPosition = _targetAnchoredPosition;
        }
    }
}
