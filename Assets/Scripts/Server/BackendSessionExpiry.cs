using System;
using System.Threading;
using BackEnd;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Muks.BackEnd
{
    public partial class BackendManager
    {
        private static int _sessionExpiredForProcess;
        private int _otherDeviceLoginPending;
        private bool _expiryPopupShown;
        private bool _expiryPresenting;
        private bool _expiryUiWaitLogged;
        private ErrorHandlerManager _expiryErrorHandler;
        private ErrorHandlerManager.BackendBaseErrorHandler _otherDeviceLoginHandler;
        private EventSystem _expiryDisabledEventSystem;

#if UNITY_EDITOR
        private Func<Action, bool> _editorExpiryPresenter;
        private Action _editorExpiryPause;
        private Action _editorExpiryQuit;
        private Func<BackendReturnObject> _editorRefreshToken;
#endif

        public static bool IsSessionExpired
        {
            get
            {
                if (Volatile.Read(ref _sessionExpiredForProcess) != 0) return true;
                var owner = _instance;
                return !ReferenceEquals(owner, null) && !owner._destroyCleanupDone
                    && Volatile.Read(ref owner._otherDeviceLoginPending) != 0;
            }
        }

        private bool IsSessionExpiryBlocked => Volatile.Read(ref _sessionExpiredForProcess) != 0
            || Volatile.Read(ref _otherDeviceLoginPending) != 0;

        private void RegisterSessionExpiryHandler(ErrorHandlerManager handler)
        {
            if (ReferenceEquals(_expiryErrorHandler, handler) && _otherDeviceLoginHandler != null) return;
            UnregisterSessionExpiryHandler();
            if (handler == null) throw new InvalidOperationException("뒤끝 오류 핸들러를 사용할 수 없습니다.");
            _otherDeviceLoginHandler = OnOtherDeviceLoginDetected;
            _expiryErrorHandler = handler;
            handler.OnOtherDeviceLoginDetectedError += _otherDeviceLoginHandler;
        }

        private void UnregisterSessionExpiryHandler()
        {
            if (_expiryErrorHandler != null && _otherDeviceLoginHandler != null)
                _expiryErrorHandler.OnOtherDeviceLoginDetectedError -= _otherDeviceLoginHandler;
            _expiryErrorHandler = null;
            _otherDeviceLoginHandler = null;
        }

        private void OnOtherDeviceLoginDetected()
        {
            if (_destroyCleanupDone || !Volatile.Read(ref _isLogin)) return;
            Interlocked.Exchange(ref _otherDeviceLoginPending, 1);
        }

        private void PollSessionExpiry()
        {
            if (Volatile.Read(ref _otherDeviceLoginPending) != 0)
            {
                if (!_destroyCleanupDone && _isLogin) ExpireCurrentSession();
                Interlocked.Exchange(ref _otherDeviceLoginPending, 0);
                return;
            }
            if (Volatile.Read(ref _sessionExpiredForProcess) == 0 || _destroyCleanupDone || _expiryPopupShown) return;
            PresentSessionExpiry();
        }

        private void ExpireCurrentSession()
        {
            if (!_isLogin || Interlocked.Exchange(ref _sessionExpiredForProcess, 1) != 0) return;
            _isSaveEnabled = false;
            _isLogin = false;
            InvalidateGameDataRestore();
            Debug.LogWarning("[BackendManager] 로그인 정보가 만료되어 현재 세션을 중단했습니다.");
#if UNITY_EDITOR
            if (_editorExpiryPause != null) _editorExpiryPause();
            else
#endif
                Time.timeScale = 0;
            PresentSessionExpiry();
        }

        private void PresentSessionExpiry()
        {
            if (_expiryPopupShown || _expiryPresenting || _destroyCleanupDone) return;
            _expiryPresenting = true;
            try
            {
#if UNITY_EDITOR
                if (_editorExpiryPresenter != null)
                {
                    _expiryPopupShown = _editorExpiryPresenter(ExitExpiredSession);
                    return;
                }
#endif
                if (PopupManager.TryGetSessionExpiryPresenter(out var popup)
                    && popup.TryShowSessionExpired(ExitExpiredSession))
                {
                    _expiryPopupShown = true;
                    if (_expiryDisabledEventSystem != null)
                    {
                        _expiryDisabledEventSystem.enabled = true;
                        _expiryDisabledEventSystem = null;
                    }
                }
                else
                {
                    if (!_expiryUiWaitLogged)
                    {
                        _expiryUiWaitLogged = true;
                        Debug.LogWarning("[BackendManager] 로그인 만료 UI 준비를 기다립니다.");
                    }
                    if (EventSystem.current != null && EventSystem.current.enabled)
                    {
                        _expiryDisabledEventSystem = EventSystem.current;
                        _expiryDisabledEventSystem.enabled = false;
                    }
                }
            }
            finally { _expiryPresenting = false; }
        }

        private void ExitExpiredSession()
        {
#if UNITY_EDITOR
            if (_editorExpiryQuit != null) { _editorExpiryQuit(); return; }
#endif
            Application.Quit();
        }

        private static bool IsExpiredRefreshResponse(BackendReturnObject response)
        {
            if (response == null) return false;
            string status = response.GetStatusCode();
            string error = response.GetErrorCode();
            string message = response.GetMessage() ?? string.Empty;
            return (status == "401" && error == "BadUnauthorizedException"
                    && (message == "bad refreshToken" || message.StartsWith("bad refreshToken,", StringComparison.Ordinal)))
                || (status == "410" && error == "GoneResourceException"
                    && (message == "Gone expired refreshToken" || message.StartsWith("Gone expired refreshToken,", StringComparison.Ordinal)));
        }
    }
}
