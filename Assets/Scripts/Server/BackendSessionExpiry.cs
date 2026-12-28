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

        private ResumeTokenCheck _resumeTokenCheck;

        private void PollResumeTokenCheck() => _resumeTokenCheck?.Poll();
        private void CancelResumeTokenCheck() => _resumeTokenCheck?.Dispose();

        private (string Account, long Generation) ResumeSession()
        {
            if (_destroyCleanupDone || !ReferenceEquals(this, _instance) || !_isLogin || IsSessionExpiryBlocked
                || _authenticationInFlight != null || !GameDataTransport.LoggedIn) return default;
            return (GameDataTransport.AccountInDate, AuthenticationGeneration);
        }

        private static void SendResumeRequest(bool refresh, Action<ResumeTokenCheck.Result> receive)
        {
#if PANDA_QA_PLAYER && !UNITY_EDITOR
            // A local QA profile has no remote authentication to resume.
            // Clear this bounded check without claiming authentication success
            // or expiring the independently owned virtual account.
            receive?.Invoke(ResumeTokenCheck.Result.UnavailableInQa);
#else
            void Complete(BackendReturnObject response)
            {
                if (response == null || response.IsSuccess()) receive(ResumeTokenCheck.Result.Done);
                else receive(ResumeTokenCheck.Classify(response.GetStatusCode(), response.GetErrorCode(),
                    response.GetMessage(), response.IsBadAccessTokenError()));
            }

            // HandleError can perform a synchronous refresh; resume never goes through it.
            if (refresh) Backend.BMember.RefreshTheBackendToken(bro => Complete(bro));
            else Backend.BMember.GetUserInfo(bro => Complete(bro));
#endif
        }

        private static bool IsExpiredRefreshResponse(BackendReturnObject response)
            => response != null && ResumeTokenCheck.Classify(response.GetStatusCode(), response.GetErrorCode(),
                response.GetMessage(), false) == ResumeTokenCheck.Result.RefreshExpired;
    }

    internal sealed class ResumeTokenCheck : IDisposable
    {
        internal enum Result
        {
            Waiting, Done, NeedsRefresh, RefreshExpired
#if PANDA_QA_PLAYER && !UNITY_EDITOR
            , UnavailableInQa
#endif
        }

        internal static Result Classify(string status, string error, string message, bool badAccessToken)
        {
            message ??= string.Empty;
            if ((status == "401" && error == "BadUnauthorizedException"
                    && (message == "bad refreshToken" || message.StartsWith("bad refreshToken,", StringComparison.Ordinal)))
                || (status == "410" && error == "GoneResourceException"
                    && (message == "Gone expired refreshToken" || message.StartsWith("Gone expired refreshToken,", StringComparison.Ordinal))))
                return Result.RefreshExpired;
            if (status == "401" && !message.Contains("GPGS2")
                && (error == "BadUnauthorizedException" || error == "UnauthorizedSessionException" || badAccessToken))
                return Result.NeedsRefresh;
            return Result.Done;
        }

        // Each dispatch gets a unique mailbox. A worker callback never touches Unity or another generation.
        private sealed class Request
        {
            internal (string Account, long Generation) Session;
            internal bool Refresh;
            internal double Deadline;
            private int _result;
            internal Result Response => (Result)Volatile.Read(ref _result);
            internal void Receive(Result result) => Interlocked.CompareExchange(ref _result, (int)result, 0);
        }

        private readonly Func<double> _clock;
        private readonly Func<(string Account, long Generation)> _session;
        private readonly Action<bool, Action<Result>> _send;
        private readonly Action _expire;
        private Request _pending;
        private bool _disposed;

        internal ResumeTokenCheck(Func<double> clock, Func<(string Account, long Generation)> session,
            Action<bool, Action<Result>> send, Action expire)
        {
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _send = send ?? throw new ArgumentNullException(nameof(send));
            _expire = expire ?? throw new ArgumentNullException(nameof(expire));
        }

        internal void Start(bool adPlaying)
        {
            if (_disposed || adPlaying) return;
            var session = _session();
            if (_pending != null && _pending.Session == session && _clock() < _pending.Deadline) return;
            _pending = null;
            if (!string.IsNullOrEmpty(session.Account)) Dispatch(session, false);
        }

        private void Dispatch((string Account, long Generation) session, bool refresh)
        {
            var request = new Request { Session = session, Refresh = refresh, Deadline = _clock() + 10d };
            _pending = request;
            try { _send(refresh, request.Receive); }
            catch (Exception ex)
            {
                Debug.LogWarning("[BackendManager] 복귀 인증 요청 시작 실패: " + ex.GetType().Name);
                request.Receive(Result.Done);
            }
        }

        internal void Poll()
        {
            var request = _pending;
            if (request == null) return;
            if (_clock() >= request.Deadline)
            {
                _pending = null;
                return;
            }
            var response = request.Response;
            if (response == Result.Waiting) return;
            _pending = null;
            if (request.Session != _session()) return;
            if (!request.Refresh && response == Result.NeedsRefresh) Dispatch(request.Session, true);
            else if (request.Refresh && response == Result.RefreshExpired) _expire();
        }

        public void Dispose()
        {
            _disposed = true;
            _pending = null;
        }
    }
}
