using TMPro;
using UnityEngine;

namespace Muks.Tween
{
    public class TweenTMPColor : TweenData
    {
        private Color _startColor;
        private Color _targetColor;
        private TextMeshProUGUI _text;


        protected override void SetData(TweenDataSequence dataSequence)
        {
            base.SetData(dataSequence);

            if (_text == null)
                _text = (TextMeshProUGUI)dataSequence.Component;

            _startColor = _text.color;
            _targetColor = (Color)dataSequence.TargetValue;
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
            
            _text.color = Color.LerpUnclamped(_startColor, _targetColor, percent);
        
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
                _text.color = _targetColor;
        }
    }
}

