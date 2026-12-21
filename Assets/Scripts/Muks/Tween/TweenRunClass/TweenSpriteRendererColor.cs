using UnityEngine;

namespace Muks.Tween
{
    public class TweenSpriteRendererColor : TweenData
    {
        [SerializeField] private Color _startColor;
        [SerializeField] private Color _targetColor;
        private SpriteRenderer _spriteRenderer;


        protected override void SetData(TweenDataSequence dataSequence)
        {
            base.SetData(dataSequence);

            if (_spriteRenderer == null)
                _spriteRenderer = (SpriteRenderer)dataSequence.Component;

            _startColor = _spriteRenderer.color;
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

            _spriteRenderer.color = Color.LerpUnclamped(_startColor, _targetColor, percent);
        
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
                _spriteRenderer.color = _targetColor;
        }
    }
}

