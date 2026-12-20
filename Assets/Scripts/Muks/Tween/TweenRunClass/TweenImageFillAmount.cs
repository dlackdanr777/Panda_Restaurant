using UnityEngine;
using UnityEngine.UI;

namespace Muks.Tween
{
    public class TweenImageFillAmount : TweenData
    {
        private float _startAmount;
        private float _targetAmount;
        private Image _image;

        public override void Clear()
        {
            base.Clear();
            _image = null;
        }


        protected override void SetData(TweenDataSequence dataSequence)
        {
            _image = (Image)dataSequence.Component;
            if (!_image)
            {
                Clear();
                return;
            }

            int clearVersion = ClearVersion;
            base.SetData(dataSequence);
            if (!this || !_image || clearVersion != ClearVersion)
                return;

            _startAmount = _image.fillAmount;
            _targetAmount = (float)dataSequence.TargetValue;
        }


        protected override void Update()
        {
            if (!_image && !ReferenceEquals(_image, null))
            {
                Clear();
                return;
            }

            int clearVersion = ClearVersion;
            base.Update();
            if (!this || !_image || clearVersion != ClearVersion)
                return;

            float percent = _percentHandler[_tweenMode](ElapsedDuration, TotalDuration);
            _image.fillAmount = Mathf.LerpUnclamped(_startAmount, _targetAmount, percent);
        }


        protected override void TweenCompleted()
        {
            if (_image && _tweenMode != Ease.Spike)
                _image.fillAmount = _targetAmount;
        }
    }
}
