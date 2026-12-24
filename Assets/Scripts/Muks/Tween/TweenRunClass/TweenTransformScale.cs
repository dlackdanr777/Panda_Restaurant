using UnityEngine;

namespace Muks.Tween
{
    public class TweenTransformScale : TweenData
    {
        private Vector3 _startScale;
        private Vector3 _targetScale;


        protected override void SetData(TweenDataSequence dataSequence)
        {
            int clearVersion = ClearVersion;
            base.SetData(dataSequence);
            if (!this || clearVersion != ClearVersion)
                return;
            _startScale = transform.localScale;
            _targetScale = (Vector3)dataSequence.TargetValue;
        }


        protected override void Update()
        {
            int clearVersion = ClearVersion;
            base.Update();
            if (!this || clearVersion != ClearVersion)
                return;

            float percent = _percentHandler[_tweenMode](ElapsedDuration, TotalDuration);

            transform.localScale = Vector3.LerpUnclamped(_startScale, _targetScale, percent);
        }


        protected override void TweenCompleted()
        {
            if (_tweenMode != Ease.Spike)
                transform.localScale = _targetScale;
        }
    }
}
