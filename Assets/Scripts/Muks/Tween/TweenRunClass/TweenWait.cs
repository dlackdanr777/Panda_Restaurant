using System;
using UnityEngine;
using System.Collections;

namespace Muks.Tween
{
    public class TweenWait : MonoBehaviour
    {
        private float _totalDuration;
        private float _elapsedDuration;
        private Action _onCompleted;
        private bool _isCompleting;
#if UNITY_EDITOR
        // AP waits are created separately and are never placed into the
        // process-wide game queue. The ownership registry is authoritative.
        private bool _apOwnedWait;
        private object _apWaitKey;
        public void EditorApBind(object key)
        {
            if (key == null || _apOwnedWait || gameObject.activeInHierarchy || enabled)
                throw new InvalidOperationException("AP wait must be inactive and unbound.");
            _apWaitKey = key;
            _apOwnedWait = true;
        }
        private void EditorApRequireKey(object key)
        {
            if (!_apOwnedWait || key == null || !ReferenceEquals(_apWaitKey, key))
                throw new InvalidOperationException("AP wait ownership key mismatch.");
        }
        public void EditorApSetData(object key, float duration, Action callback)
        {
            EditorApRequireKey(key);
            if (gameObject.activeInHierarchy || enabled || _isCompleting)
                throw new InvalidOperationException("AP wait must be inactive during setup.");
            SetData(duration, callback);
        }
        public void EditorApCancelWithoutCallback(object key)
        {
            EditorApRequireKey(key);
            StopAllCoroutines();
            enabled = false;
            Clear();
        }
        public Action EditorApTakeCallback(object key)
        {
            EditorApRequireKey(key);
            var callback = _onCompleted;
            _onCompleted = null;
            return callback;
        }
        public void EditorApFinishCompletion(object key)
        {
            EditorApRequireKey(key);
            enabled = false;
            Clear();
        }
#endif

        public void Stop()
        {
#if UNITY_EDITOR
            if (_apOwnedWait)
            {
                APTweenEditorBridge.StopOwnedWait(this);
                return;
            }
#endif
            CompleteTween();
        }

        internal void Clear()
        {
            _totalDuration = 0f;
            _elapsedDuration = 0f;
            _onCompleted = null;
            _isCompleting = false;
        }

        internal void SetData(float totalDuration, Action onCompleted)
        {
            _totalDuration = totalDuration;
            _onCompleted = onCompleted;
            _elapsedDuration = 0;
        }
        
        protected void Update()
        {
            // 부모 Update 호출하지 않고 직접 처리
            if (!enabled || !gameObject.activeInHierarchy || _isCompleting)
                return;

            _elapsedDuration += Time.deltaTime;
            if (_elapsedDuration >= _totalDuration)
            {
                _isCompleting = true;
                StartCoroutine(CompleteWithDelay());
            }


        }

        private IEnumerator CompleteWithDelay()
        {
            // 한 프레임 대기 (타이밍 문제 방지)
            yield return null;
#if UNITY_EDITOR
            if (_apOwnedWait)
            {
                APTweenEditorBridge.CompleteOwnedWait(this);
                yield break;
            }
#endif
            _onCompleted?.Invoke();
            CompleteTween();
        }
        
        private void CompleteTween()
        {
            enabled = false;
            Clear();
            Tween.DequeueTweenWait(this);
        }
    }
}

