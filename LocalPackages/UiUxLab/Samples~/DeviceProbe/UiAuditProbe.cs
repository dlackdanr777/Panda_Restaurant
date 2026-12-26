#if UNITY_EDITOR || (DEVELOPMENT_BUILD && UIUX_LAB)
using UnityEngine;

namespace UiUxLab.Samples
{
    // Attach to a dedicated QA object outside the subtree that will be hidden or recycled.
    [DefaultExecutionOrder(30000)]
    public sealed class UiAuditProbe : MonoBehaviour
    {
        [Header("Components")]
        [SerializeField] private RectTransform _scope;
        [SerializeField] private Camera _view;
        [Header("Options")]
        [SerializeField] private bool _xr;
        [SerializeField, Range(1,30)] private int _hz=5;
        [SerializeField] private bool _beginOnEnable;
        public UiSession Session { get; private set; }
        private void OnEnable() { if (_beginOnEnable) Begin(); }
        public void Begin()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || (Session!=null && !Session.Closed)) return;
            try { Session=new UiSession(_scope,_view,_xr,_hz); }
            catch (System.Exception e) { Debug.LogWarning("UI audit start: "+e.GetType().Name); }
        }
        private void LateUpdate()
        {
            if (Session==null || Session.Closed) return;
            try { Session.Tick(); }
            catch (System.Exception e)
            {
                Debug.LogWarning("UI audit stopped: "+e.GetType().Name);
                Close(true);
            }
        }
        public void End() => Close(false);
        private void OnApplicationPause(bool pause) { if (pause) Close(true); }
        private void OnDisable() => Close(true);
        private void Close(bool interrupted)
        {
            var old=Session;
            Session=null;
            if (old==null) return;
            try { old.Stop(interrupted); }
            catch (System.Exception e) { Debug.LogWarning("UI audit save: "+e.GetType().Name); }
        }
    }
}
#endif
