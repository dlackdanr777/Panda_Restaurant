#if PANDA_QA_PLAYER
using BackEnd;
using Muks.BackEnd;
using System;
using System.Text;
using UnityEngine;

namespace Muks.BackEnd
{
    /// <summary>뒤끝 Toolkit GoogleLogin 기반 로그인 및 연동 매니저</summary>
    public class GoogleLoginManager : MonoBehaviour
    {
        public static event Action OnGoogleLoginSuccessHandler;
        public static event Action OnGoogleAutoLoginSuccessHandler;
        public static event Action OnGoogleLoginFailedHandler;

        public enum LoginPreference { None = 0, Google = 1, Guest = 2 }

        // QA Player must not read account preferences, authenticate or alter SDK credentials.
        private static void RequireNotQaPlayerAccountAccess()
        {
#if PANDA_QA_PLAYER
            throw new InvalidOperationException("Google account services are unavailable in the offline QA Player.");
#endif
        }

        private const string LOGIN_PREF_KEY = "LoginPreference";
        private const string GOOGLE_DISPLAY_NAME_KEY = "GoogleDisplayName";

        private static BackendManager _googleDisplayOwner;
        private static GameDataAuthenticationAttempt _googleDisplayAuthentication;
        private static string _googleDisplayAccount;
        private string _pendingToken;
        private string _pendingDisplayName;
        private string _pendingAccount;
        private GameDataAuthenticationAttempt _pendingAuthentication;
        private bool _isGoogleLoginInProgress;

#if UNITY_EDITOR
        private static Func<string, string> _editorReadDisplay;
        private static Action<string, string> _editorWriteDisplay;
        private static Action<string> _editorDeleteDisplay;
        private static Func<string> _editorDisplayAccount;
        private static BackendManager _editorDisplayOwner;
        private static Func<LoginPreference> _editorLoginPreference;
        private static Action<LoginPreference> _editorSetLoginPreference;
        private static Action _editorRestartAfterAuthentication;
        private BackendManager _editorAuthenticationOwner;
        private Action<string, Action<BackendReturnObject>> _editorAuthorizeFederation;
        private Action<Action<BackendReturnObject>, Action<BackendState>> _editorTokenLogin;
#endif
        // LinkGoogleAccount 시작 시점의 현재 계정 indate를 저장합니다.
        // 연동 시도 중 세션이 바뀌더라도 원래 계정과의 비교에 사용합니다.
        // ConfirmNewLink / SwitchToLinkedAccount / SignOutGoogle 시 null로 초기화됩니다.
        private string _originalUserIndate;

        public static LoginPreference GetLoginPreference()
        {
            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.LoginPreference.Read");
            if (_editorLoginPreference != null) return _editorLoginPreference();
#endif
            return (LoginPreference)PlayerPrefs.GetInt(LOGIN_PREF_KEY, (int)LoginPreference.None);
        }

        public static void SetLoginPreference(LoginPreference preference)
        {
            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.LoginPreference.Write");
            if (_editorSetLoginPreference != null) { _editorSetLoginPreference(preference); return; }
#endif
            PlayerPrefs.SetInt(LOGIN_PREF_KEY, (int)preference);
            PlayerPrefs.Save();
        }

        private static string CurrentDisplayAccount()
        {
            RequireNotQaPlayerAccountAccess();
            var owner = BackendManager.ExistingInstance;
#if UNITY_EDITOR
            if (_editorDisplayAccount != null) return _editorDisplayAccount();
#endif
            return owner != null ? owner.CurrentDisplayAccount : null;
        }

        public static string GetLinkedGoogleDisplayName()
        {
            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.DisplayName.Read");
#endif
            string account = CurrentDisplayAccount();
            if (string.IsNullOrWhiteSpace(account)) return string.Empty;
            string key = GOOGLE_DISPLAY_NAME_KEY + "." + account;
#if UNITY_EDITOR
            if (_editorReadDisplay != null) return _editorReadDisplay(key);
#endif
            return PlayerPrefs.GetString(key, string.Empty);
        }

        public static bool IsGoogleLinkedForDisplay()
        {
            RequireNotQaPlayerAccountAccess();
            if (string.IsNullOrWhiteSpace(CurrentDisplayAccount())) return false;
            if (GetLoginPreference() == LoginPreference.Google) return true;
#if UNITY_EDITOR
            var owner = !ReferenceEquals(_editorDisplayOwner, null) ? _editorDisplayOwner : BackendManager.ExistingInstance;
#else
            var owner = BackendManager.ExistingInstance;
#endif
            return !ReferenceEquals(owner, null) && ReferenceEquals(owner, _googleDisplayOwner)
                && owner.IsCompletedDisplayAuthenticationCurrent(_googleDisplayAuthentication, _googleDisplayAccount);
        }

        private static void SaveLinkedGoogleDisplayName(string account, string displayName)
        {
            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.DisplayName.Write");
#endif
            if (string.IsNullOrWhiteSpace(account)) return;
            string key = GOOGLE_DISPLAY_NAME_KEY + "." + account;
            if (string.IsNullOrWhiteSpace(displayName) || !displayName.Contains("@"))
            {
#if UNITY_EDITOR
                if (_editorDeleteDisplay != null) { _editorDeleteDisplay(key); return; }
#endif
                PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
                return;
            }
#if UNITY_EDITOR
            if (_editorWriteDisplay != null) { _editorWriteDisplay(key, displayName); return; }
#endif
            PlayerPrefs.SetString(key, displayName);
            PlayerPrefs.Save();
        }

        public static void ClearLinkedGoogleDisplayName()
        {
            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.DisplayName.Delete");
#endif
            var owner = BackendManager.ExistingInstance;
            string account = owner != null ? owner.CurrentDisplayAccount : null;
            if (string.IsNullOrWhiteSpace(account)) return;
            PlayerPrefs.DeleteKey(GOOGLE_DISPLAY_NAME_KEY + "." + account);
            PlayerPrefs.Save();
        }

        /// <summary>JWT ID 토큰에서 email 클레임을 추출합니다.</summary>
        private static string ExtractEmailFromGoogleToken(string idToken)
        {
            try
            {
                string[] parts = idToken.Split('.');
                if (parts.Length < 2) return string.Empty;
                string payload = parts[1].Replace('-', '+').Replace('_', '/');
                int pad = payload.Length % 4;
                if (pad != 0) payload += new string('=', 4 - pad);
                string json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
                var match = System.Text.RegularExpressions.Regex.Match(json, @"""email""\s*:\s*""([^""]+)""");
                return match.Success ? match.Groups[1].Value : string.Empty;
            }
            catch { return string.Empty; }
        }

        /// <summary>현재 계정에 저장된 표시값을 반환하며 인증을 시작하지 않습니다.</summary>
        public void FetchLinkedEmail(Action<string> onComplete)
        {
            onComplete?.Invoke(GetLinkedGoogleDisplayName());
        }

        private bool IsOriginalAuthenticationContext(BackendManager owner, long generation)
            => this != null && ReferenceEquals(BackendManager.ExistingInstance, owner)
                && !BackendManager.IsSessionExpired && owner.AuthenticationGeneration == generation;

        // ──────────────────────────────────────────────────────────────────
        // 자동 로그인
        // ──────────────────────────────────────────────────────────────────

        /// <summary>
        /// 앱 시작 시 뒤끝 토큰 자동 로그인을 먼저 시도합니다.
        /// 실패하면 구글 로그인(Toolkit)을 시도하고,
        /// 그마저도 실패하면 onFail 콜백을 호출합니다.
        /// </summary>
        public void TryAutoLogin(Action onFail = null)
        {
            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.AutoLogin");
#endif
            if (BackendManager.IsSessionExpired) return;
            Action<BackendReturnObject> success = bro =>
                {
                    Debug.Log("[GoogleLoginManager] 뒤끝 토큰 자동 로그인 성공");
                    OnGoogleAutoLoginSuccessHandler?.Invoke();
                };
            Action<BackendState> failure = state =>
                {
                    if (BackendManager.IsSessionExpired) return;
                    // 사용자가 명시적으로 로그아웃한 경우(LoginPreference.None) 구글 자동 로그인을 시도하지 않습니다.
                    // 이를 통해 로그아웃 후 이전 계정으로 자동 복귀되는 버그를 방지합니다.
                    if (GetLoginPreference() == LoginPreference.None)
                    {
                        Debug.Log("[GoogleLoginManager] 로그아웃 상태 — 구글 자동 로그인 건너뜀");
                        onFail?.Invoke();
                        return;
                    }

                    Debug.Log("[GoogleLoginManager] 뒤끝 토큰 자동 로그인 실패, 구글 로그인 시도");
                    TryGoogleAutoLogin(onFail);
                };
#if UNITY_EDITOR
            if (_editorTokenLogin != null) { _editorTokenLogin(success, failure); return; }
#endif
            BackendManager.Instance.TokenLoginAsync(success, failure);
        }

        private void TryGoogleAutoLogin(Action onFail)
        {
            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.AutoLogin.Native");
#endif
            if (BackendManager.IsSessionExpired) return;
#if UNITY_ANDROID
            if (_isGoogleLoginInProgress) { onFail?.Invoke(); return; }
            var owner = BackendManager.Instance;
            long generation = owner.AuthenticationGeneration;
            _isGoogleLoginInProgress = true;
            TheBackend.ToolKit.GoogleLogin.Android.GoogleLogin((isSuccess, errorMessage, token) =>
            {
                _isGoogleLoginInProgress = false;
                if (!IsOriginalAuthenticationContext(owner, generation)) return;
                if (!isSuccess)
                {
                    Debug.Log("[GoogleLoginManager] 구글 자동 로그인 실패: " + errorMessage);
                    onFail?.Invoke();
                    return;
                }
                LoginBackendWithGoogleToken(token, isAuto: true, onFail: onFail);
            });
#else
            Debug.LogWarning("[GoogleLoginManager] 구글 로그인은 Android 전용입니다.");
            onFail?.Invoke();
#endif
        }

        /// <summary>뒤끝 토큰 로그인만 시도합니다. 게스트 사용자 재로그인에 사용합니다.</summary>
        public void TryTokenLogin(Action onSuccess, Action onFail = null)
        {
            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.TokenLogin");
#endif
            if (BackendManager.IsSessionExpired) return;
            BackendManager.Instance.TokenLoginAsync(
                onSuccess: (bro) =>
                {
                    Debug.Log("[GoogleLoginManager] 뒤끝 토큰 자동 로그인 성공");
                    onSuccess?.Invoke();
                },
                onFail: (state) =>
                {
                    if (BackendManager.IsSessionExpired) return;
                    Debug.Log("[GoogleLoginManager] 뒤끝 토큰 자동 로그인 실패");
                    onFail?.Invoke();
                }
            );
        }

        // ──────────────────────────────────────────────────────────────────
        // 수동 로그인 / 로그아웃
        // ──────────────────────────────────────────────────────────────────

        /// <summary>구글 로그인 버튼 클릭 시 호출합니다.</summary>
        public void OnClickGoogleLogin()
        {
            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.Login.Native");
#endif
            if (BackendManager.IsSessionExpired) return;
#if UNITY_ANDROID
            if (_isGoogleLoginInProgress) return;
            var owner = BackendManager.Instance;
            long generation = owner.AuthenticationGeneration;
            _isGoogleLoginInProgress = true;
            TheBackend.ToolKit.GoogleLogin.Android.GoogleLogin((isSuccess, errorMessage, token) =>
            {
                _isGoogleLoginInProgress = false;
                if (!IsOriginalAuthenticationContext(owner, generation)) return;
                if (!isSuccess)
                {
                    Debug.LogError("[GoogleLoginManager] 구글 로그인 실패: " + errorMessage);
                    OnGoogleLoginFailedHandler?.Invoke();
                    return;
                }
                LoginBackendWithGoogleToken(token, isAuto: false, onFail: null);
            });
#else
            Debug.LogError("[GoogleLoginManager] 구글 로그인은 Android 전용입니다.");
            OnGoogleLoginFailedHandler?.Invoke();
#endif
        }

        private void LoginBackendWithGoogleToken(string token, bool isAuto, Action onFail)
        {
#if PANDA_QA_PLAYER
        throw new InvalidOperationException("Online service access is unavailable in the QA Player.");
#else

            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.Federation.Login");
#endif
            if (BackendManager.IsSessionExpired) return;
#if UNITY_EDITOR
            var backend = !ReferenceEquals(_editorAuthenticationOwner, null) ? _editorAuthenticationOwner : BackendManager.Instance;
#else
            var backend = BackendManager.Instance;
#endif
            var attempt = backend.BeginGameDataAuthentication(GameDataAuthenticationKind.Google);
            if (attempt == null) { onFail?.Invoke(); return; }
            string email = ExtractEmailFromGoogleToken(token);
            Action<BackendReturnObject> receive = bro =>
            {
                if (!backend.ObserveGameDataAuthenticationResponse(attempt)) return;
                if (this == null) return;
                if (bro.IsSuccess())
                {
                    if (!backend.NotifyFederationLoginSuccess(attempt, bro)) return;
                    string account = backend.CurrentDisplayAccount;
                    _googleDisplayOwner = backend;
                    _googleDisplayAuthentication = attempt;
                    _googleDisplayAccount = account;
                    SaveLinkedGoogleDisplayName(account, email);
                    Debug.Log($"[GoogleLoginManager] 뒤끝 구글 페더레이션 로그인 성공 (statusCode: {bro.GetStatusCode()})");
                    if (isAuto)
                        OnGoogleAutoLoginSuccessHandler?.Invoke();
                    else
                        OnGoogleLoginSuccessHandler?.Invoke();
                }
                else
                {
                    Debug.LogError("[GoogleLoginManager] 뒤끝 구글 페더레이션 로그인 실패: " + bro.GetMessage());
                    if (onFail != null)
                        onFail.Invoke();
                    else
                        OnGoogleLoginFailedHandler?.Invoke();
                }
            };
#if UNITY_EDITOR
            if (_editorAuthorizeFederation != null) { _editorAuthorizeFederation(token, receive); return; }
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.Federation.Send");
#endif
            Backend.BMember.AuthorizeFederation(token, FederationType.Google, bro => receive(bro));
        
#endif
}

        /// <summary>
        /// 구글 계정 로그아웃 후 뒤끝 세션도 초기화합니다.
        /// 이후 로그인 시 계정 선택 화면이 표시됩니다.
        /// </summary>
        public void SignOutGoogle(Action onSuccess = null, Action onFail = null)
        {
#if PANDA_QA_PLAYER
        throw new InvalidOperationException("Online service access is unavailable in the QA Player.");
#else

            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.SignOut");
#endif
#if UNITY_ANDROID
            TheBackend.ToolKit.GoogleLogin.Android.GoogleSignOut((isSuccess, errorMessage) =>
            {
                if (!isSuccess)
                {
                    Debug.LogError("[GoogleLoginManager] 구글 로그아웃 실패: " + errorMessage);
                    onFail?.Invoke();
                    return;
                }
#if UNITY_EDITOR
                CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.SignOut.Callback");
#endif
                Backend.BMember.Logout();
                BackendManager.Instance.LogOut();
                SetLoginPreference(LoginPreference.None);
                _originalUserIndate = null;
                Debug.Log("[GoogleLoginManager] 구글 로그아웃 완료");
                onSuccess?.Invoke();
            });
#else
            Backend.BMember.Logout();
            BackendManager.Instance.LogOut();
            SetLoginPreference(LoginPreference.None);
            _originalUserIndate = null;
            onSuccess?.Invoke();
#endif
        
#endif
}

        /// <summary>뒤끝 세션만 초기화합니다.</summary>
        public void SignOut()
        {
            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.SignOut.Memory");
#endif
            BackendManager.Instance.LogOut();
            Debug.Log("[GoogleLoginManager] 로그아웃 완료");
        }

        /// <summary>세션을 완전히 초기화합니다. 다른 계정으로 전환 전에 호출합니다.</summary>
        public void ClearSessionForSwitch()
        {
#if PANDA_QA_PLAYER
        throw new InvalidOperationException("Online service access is unavailable in the QA Player.");
#else

            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.Session.Clear");
#endif
            Backend.BMember.Logout();
            BackendManager.Instance.LogOut();
            Debug.Log("[GoogleLoginManager] 세션 클리어 완료");
        
#endif
}

        // ──────────────────────────────────────────────────────────────────
        // 구글 연동 (설정 화면에서 사용)
        // ──────────────────────────────────────────────────────────────────

        /// <summary>
        /// 설정 화면에서 구글 연동 버튼 클릭 시 호출합니다.
        /// 구글 로그인 → AuthorizeFederation 결과에 따라 콜백 호출.
        ///   onNewLink             : 이 구글 계정에 연동된 뒤끝 ID 없음 (201)
        ///   onExistingOtherAccount: 이 구글 계정이 다른 뒤끝 계정에 연동됨
        ///   onAlreadyLinked       : 현재 계정에 이미 연동됨 (200)
        ///   onFail                : 인증 오류 또는 네트워크 오류
        /// </summary>
        public void LinkGoogleAccount(
            Action onNewLink,
            Action onExistingOtherAccount,
            Action onAlreadyLinked,
            Action onFail)
        {
            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.Link.Native");
#endif
#if UNITY_ANDROID
            if (_isGoogleLoginInProgress)
            {
                Debug.LogWarning("[GoogleLoginManager] 구글 연동: 이미 진행 중입니다.");
                return;
            }
            var owner = BackendManager.Instance;
            long generation = owner.AuthenticationGeneration;
            _isGoogleLoginInProgress = true;
            TheBackend.ToolKit.GoogleLogin.Android.GoogleLogin((isSuccess, errorMessage, token) =>
            {
                _isGoogleLoginInProgress = false;
                if (!IsOriginalAuthenticationContext(owner, generation)) return;
                if (!isSuccess)
                {
                    Debug.LogError("[GoogleLoginManager] 구글 연동: 구글 로그인 실패 — " + errorMessage);
                    onFail?.Invoke();
                    return;
                }

                _pendingToken = token;
                _pendingDisplayName = ExtractEmailFromGoogleToken(token);

                // AuthorizeFederation 응답 의미:
                //   201 → 이 구글 계정을 현재 계정에 신규 연동
                //   200 → 이 구글 계정에 연동된 뒤끝 계정으로 로그인됨
                //          (같은 계정이면 이미 연동, 다른 계정이면 전환됨)
                //   Error → 현재 계정이 이미 다른 구글 계정에 연동되어 있음
                //
                // _originalUserIndate: 첫 연동 시도 시점의 원래 계정 indate.
                // CancelExistingAccountSwitch 후 세션이 완전히 복원되지 않은 경우에도
                // 올바른 비교가 가능하도록 null일 때만 초기화합니다.
                if (_originalUserIndate == null)
                    _originalUserIndate = Backend.UserInDate;
                string indateBefore = _originalUserIndate;
                var backend = BackendManager.Instance;
                // Linking/switch UI is never a new-account GameData bootstrap permission.
                var attempt = backend.BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                if (attempt == null) { onFail?.Invoke(); return; }
#if UNITY_EDITOR
                CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.Link.Federation.Send");
#endif
                Backend.BMember.AuthorizeFederation(token, FederationType.Google, bro =>
                {
                    if (!backend.ObserveGameDataAuthenticationResponse(attempt)) return;
                    if (bro.IsSuccess())
                    {
                        if (!backend.CompleteGameDataAuthentication(attempt, bro)) return;
                        _pendingAccount = backend.CurrentDisplayAccount;
                        _pendingAuthentication = attempt;
                        if (bro.GetStatusCode() == "201")
                        {
                            // JWT에서 이미 이메일을 추출했으므로 그대로 사용
                            Debug.Log($"[GoogleLoginManager] 구글 연동: 신규 연동 완료 (201) email={_pendingDisplayName}");
                            onNewLink?.Invoke();
                        }
                        else
                        {
                            // 200: 이 구글 계정에 연동된 계정으로 로그인됨
                            // → 연동 전후 indate 비교로 계정이 바뀌었는지 판단
                            string indateAfter = Backend.UserInDate;
                            if (indateBefore == indateAfter)
                            {
                                // 같은 계정 → 현재 계정에 이미 연동된 구글 계정
                                Debug.Log("[GoogleLoginManager] 구글 연동: 이미 현재 계정에 연동됨 (200)");
                                _pendingToken = null;
                                SaveLinkedGoogleDisplayName(_pendingAccount, _pendingDisplayName);
                                onAlreadyLinked?.Invoke();
                                RequireRestartAfterAccountAuthentication();
                            }
                            else
                            {
                                // 다른 계정으로 전환됨 → 계정 전환 여부 확인 팝업
                                Debug.Log($"[GoogleLoginManager] 구글 연동: 다른 계정으로 전환됨 (200) {indateBefore} → {indateAfter}");
                                onExistingOtherAccount?.Invoke();
                            }
                        }
                    }
                    else
                    {
                        // 에러: 현재 계정이 이미 다른 구글 계정에 연동됨
                        Debug.Log("[GoogleLoginManager] 구글 연동: 에러 — " + bro.GetMessage());
                        _pendingToken = null;
                        onFail?.Invoke();
                        RequireRestartAfterAccountAuthentication();
                    }
                });
            });
#else
            Debug.LogWarning("[GoogleLoginManager] 구글 연동은 Android 전용입니다.");
            onFail?.Invoke();
#endif
        }

        /// <summary>신규 연동 확인 — 연동 상태 유지 및 선호도 저장.</summary>
        public void ConfirmNewLink()
        {
            RequireNotQaPlayerAccountAccess();
            SetLoginPreference(LoginPreference.Google);
#if UNITY_EDITOR
            var backend = !ReferenceEquals(_editorAuthenticationOwner, null) ? _editorAuthenticationOwner : BackendManager.ExistingInstance;
#else
            var backend = BackendManager.ExistingInstance;
#endif
            if (!ReferenceEquals(backend, null) && backend.IsCompletedDisplayAuthenticationCurrent(_pendingAuthentication, _pendingAccount))
                SaveLinkedGoogleDisplayName(_pendingAccount, _pendingDisplayName);
            _pendingToken = null;
            _pendingDisplayName = null;
            _pendingAccount = null;
            _pendingAuthentication = null;
            _originalUserIndate = null;
            Debug.Log("[GoogleLoginManager] 구글 연동 확정");
            RequireRestartAfterAccountAuthentication();
        }

        /// <summary>신규 연동 취소.</summary>
        public void CancelNewLink()
        {
            RequireNotQaPlayerAccountAccess();
            _pendingToken = null;
            _pendingDisplayName = null;
            _pendingAccount = null;
            _pendingAuthentication = null;
            _originalUserIndate = null;
            Debug.Log("[GoogleLoginManager] 구글 연동 취소");
            RequireRestartAfterAccountAuthentication();
        }

        /// <summary>
        /// 다른 계정으로의 전환을 취소하고 원래 세션을 복구합니다.
        /// AuthorizeFederation(200) 후 아니오를 선택했을 때 호출합니다.
        /// Backend.BMember.Logout()을 호출하지 않아 디스크 토큰(원래 계정)을 보존한 뒤
        /// TokenLogin으로 원래 계정 세션을 복구합니다.
        /// </summary>
        public void CancelExistingAccountSwitch(Action onSuccess = null, Action onFail = null)
        {
            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.Switch.Cancel");
#endif
            _pendingToken = null;
            _pendingDisplayName = null;
            _pendingAccount = null;
            _pendingAuthentication = null;
            // Backend.BMember.Logout()을 호출하지 않아 디스크 토큰(원래 계정 A)을 보존합니다.
            BackendManager.Instance.LogOut(); // in-memory 상태만 리셋
            BackendManager.Instance.TokenLoginAsync(
                onSuccess: (bro) =>
                {
                    Debug.Log("[GoogleLoginManager] 계정 전환 취소, 원래 계정 복구 성공");
                    onSuccess?.Invoke();
                    RequireRestartAfterAccountAuthentication();
                },
                onFail: (state) =>
                {
                    Debug.LogError("[GoogleLoginManager] 계정 전환 취소, 원래 계정 복구 실패: " + state);
                    onFail?.Invoke();
                    RequireRestartAfterAccountAuthentication();
                }
            );
        }

        // Reapplying GameData in a running restaurant would overwrite unsaved progress/timers while Stage stays live.
        // Keep the invalidated save permission closed; use the normal startup restore on the next application run.
        private static void RequireRestartAfterAccountAuthentication()
        {
            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            if (_editorRestartAfterAuthentication != null) { _editorRestartAfterAuthentication(); return; }
#endif
            var backend = BackendManager.Instance;
            backend.LogOut(); // Memory only; do not erase the SDK login token or coordinator locks.
            backend.ShowPopup("게임 재시작 필요", "계정 인증이 변경되어 저장을 중단했습니다.\n게임을 다시 실행하여 데이터를 복원해 주세요.");
            backend.ShowPopupExitButton();
        }

        /// <summary>연동된 다른 구글 계정으로 전환합니다.</summary>
        public void SwitchToLinkedAccount(Action onSuccess, Action onFail)
        {
#if PANDA_QA_PLAYER
        throw new InvalidOperationException("Online service access is unavailable in the QA Player.");
#else

            RequireNotQaPlayerAccountAccess();
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.Switch.Confirm");
#endif
            string token = _pendingToken;
            string displayName = _pendingDisplayName;
            string targetAccount = _pendingAccount;
            _pendingToken = null;
            _pendingDisplayName = null;
            _pendingAccount = null;
            _pendingAuthentication = null;
            _originalUserIndate = null; // 계정 전환 확정 — 스냅샷 초기화

            if (string.IsNullOrEmpty(token))
            {
                Debug.LogError("[GoogleLoginManager] SwitchToLinkedAccount: pendingToken이 없습니다.");
                onFail?.Invoke();
                return;
            }

            // Backend.BMember.Logout()으로 backend.dat 토큰 파일을 초기화합니다.
            // 이 과정 없이는 재시작 시 기존 A계정 토큰으로 로그인됩니다.
            Backend.BMember.Logout();
            BackendManager.Instance.LogOut();

            BackendManager.Instance.FederationLoginWithAccessTokenAsync(
                token,
                FederationType.Google,
                onSuccess: (bro) =>
                {
                    SetLoginPreference(LoginPreference.Google);
                    var owner = BackendManager.ExistingInstance;
                    if (owner != null && string.Equals(owner.CurrentDisplayAccount, targetAccount, StringComparison.Ordinal))
                        SaveLinkedGoogleDisplayName(targetAccount, displayName);
                    // B계정 로그인 성공 후 즉시 저장을 비활성화합니다.
                    // Application.Quit() 시 OnApplicationQuit이 A계정 데이터를 B계정에 덮어쓰는 것을 방지합니다.
                    BackendManager.Instance.LogOut();
                    Debug.Log("[GoogleLoginManager] 구글 연동 계정 전환 성공");
                    onSuccess?.Invoke();
                },
                onFail: (state) =>
                {
                    Debug.LogError("[GoogleLoginManager] 구글 연동 계정 전환 실패: " + state);
                    onFail?.Invoke();
                }
            );
        
#endif
}
    }
}


#else
using BackEnd;
using Muks.BackEnd;
using System;
using System.Text;
using UnityEngine;

namespace Muks.BackEnd
{
    /// <summary>뒤끝 Toolkit GoogleLogin 기반 로그인 및 연동 매니저</summary>
    public class GoogleLoginManager : MonoBehaviour
    {
        public static event Action OnGoogleLoginSuccessHandler;
        public static event Action OnGoogleAutoLoginSuccessHandler;
        public static event Action OnGoogleLoginFailedHandler;

        public enum LoginPreference { None = 0, Google = 1, Guest = 2 }

        private const string LOGIN_PREF_KEY = "LoginPreference";
        private const string GOOGLE_DISPLAY_NAME_KEY = "GoogleDisplayName";

        private static BackendManager _googleDisplayOwner;
        private static GameDataAuthenticationAttempt _googleDisplayAuthentication;
        private static string _googleDisplayAccount;
        private string _pendingToken;
        private string _pendingDisplayName;
        private string _pendingAccount;
        private GameDataAuthenticationAttempt _pendingAuthentication;
        private bool _isGoogleLoginInProgress;

#if UNITY_EDITOR
        private static Func<string, string> _editorReadDisplay;
        private static Action<string, string> _editorWriteDisplay;
        private static Action<string> _editorDeleteDisplay;
        private static Func<string> _editorDisplayAccount;
        private static BackendManager _editorDisplayOwner;
        private static Func<LoginPreference> _editorLoginPreference;
        private static Action<LoginPreference> _editorSetLoginPreference;
        private static Action _editorRestartAfterAuthentication;
        private BackendManager _editorAuthenticationOwner;
        private Action<string, Action<BackendReturnObject>> _editorAuthorizeFederation;
        private Action<Action<BackendReturnObject>, Action<BackendState>> _editorTokenLogin;
#endif
        // LinkGoogleAccount 시작 시점의 현재 계정 indate를 저장합니다.
        // 연동 시도 중 세션이 바뀌더라도 원래 계정과의 비교에 사용합니다.
        // ConfirmNewLink / SwitchToLinkedAccount / SignOutGoogle 시 null로 초기화됩니다.
        private string _originalUserIndate;

        public static LoginPreference GetLoginPreference()
        {
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.LoginPreference.Read");
            if (_editorLoginPreference != null) return _editorLoginPreference();
#endif
            return (LoginPreference)PlayerPrefs.GetInt(LOGIN_PREF_KEY, (int)LoginPreference.None);
        }

        public static void SetLoginPreference(LoginPreference preference)
        {
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.LoginPreference.Write");
            if (_editorSetLoginPreference != null) { _editorSetLoginPreference(preference); return; }
#endif
            PlayerPrefs.SetInt(LOGIN_PREF_KEY, (int)preference);
            PlayerPrefs.Save();
        }

        private static string CurrentDisplayAccount()
        {
            var owner = BackendManager.ExistingInstance;
#if UNITY_EDITOR
            if (_editorDisplayAccount != null) return _editorDisplayAccount();
#endif
            return owner != null ? owner.CurrentDisplayAccount : null;
        }

        public static string GetLinkedGoogleDisplayName()
        {
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.DisplayName.Read");
#endif
            string account = CurrentDisplayAccount();
            if (string.IsNullOrWhiteSpace(account)) return string.Empty;
            string key = GOOGLE_DISPLAY_NAME_KEY + "." + account;
#if UNITY_EDITOR
            if (_editorReadDisplay != null) return _editorReadDisplay(key);
#endif
            return PlayerPrefs.GetString(key, string.Empty);
        }

        public static bool IsGoogleLinkedForDisplay()
        {
            if (string.IsNullOrWhiteSpace(CurrentDisplayAccount())) return false;
            if (GetLoginPreference() == LoginPreference.Google) return true;
#if UNITY_EDITOR
            var owner = !ReferenceEquals(_editorDisplayOwner, null) ? _editorDisplayOwner : BackendManager.ExistingInstance;
#else
            var owner = BackendManager.ExistingInstance;
#endif
            return !ReferenceEquals(owner, null) && ReferenceEquals(owner, _googleDisplayOwner)
                && owner.IsCompletedDisplayAuthenticationCurrent(_googleDisplayAuthentication, _googleDisplayAccount);
        }

        private static void SaveLinkedGoogleDisplayName(string account, string displayName)
        {
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.DisplayName.Write");
#endif
            if (string.IsNullOrWhiteSpace(account)) return;
            string key = GOOGLE_DISPLAY_NAME_KEY + "." + account;
            if (string.IsNullOrWhiteSpace(displayName) || !displayName.Contains("@"))
            {
#if UNITY_EDITOR
                if (_editorDeleteDisplay != null) { _editorDeleteDisplay(key); return; }
#endif
                PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
                return;
            }
#if UNITY_EDITOR
            if (_editorWriteDisplay != null) { _editorWriteDisplay(key, displayName); return; }
#endif
            PlayerPrefs.SetString(key, displayName);
            PlayerPrefs.Save();
        }

        public static void ClearLinkedGoogleDisplayName()
        {
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.DisplayName.Delete");
#endif
            var owner = BackendManager.ExistingInstance;
            string account = owner != null ? owner.CurrentDisplayAccount : null;
            if (string.IsNullOrWhiteSpace(account)) return;
            PlayerPrefs.DeleteKey(GOOGLE_DISPLAY_NAME_KEY + "." + account);
            PlayerPrefs.Save();
        }

        /// <summary>JWT ID 토큰에서 email 클레임을 추출합니다.</summary>
        private static string ExtractEmailFromGoogleToken(string idToken)
        {
            try
            {
                string[] parts = idToken.Split('.');
                if (parts.Length < 2) return string.Empty;
                string payload = parts[1].Replace('-', '+').Replace('_', '/');
                int pad = payload.Length % 4;
                if (pad != 0) payload += new string('=', 4 - pad);
                string json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
                var match = System.Text.RegularExpressions.Regex.Match(json, @"""email""\s*:\s*""([^""]+)""");
                return match.Success ? match.Groups[1].Value : string.Empty;
            }
            catch { return string.Empty; }
        }

        /// <summary>현재 계정에 저장된 표시값을 반환하며 인증을 시작하지 않습니다.</summary>
        public void FetchLinkedEmail(Action<string> onComplete)
        {
            onComplete?.Invoke(GetLinkedGoogleDisplayName());
        }

        private bool IsOriginalAuthenticationContext(BackendManager owner, long generation)
            => this != null && ReferenceEquals(BackendManager.ExistingInstance, owner)
                && !BackendManager.IsSessionExpired && owner.AuthenticationGeneration == generation;

        // ──────────────────────────────────────────────────────────────────
        // 자동 로그인
        // ──────────────────────────────────────────────────────────────────

        /// <summary>
        /// 앱 시작 시 뒤끝 토큰 자동 로그인을 먼저 시도합니다.
        /// 실패하면 구글 로그인(Toolkit)을 시도하고,
        /// 그마저도 실패하면 onFail 콜백을 호출합니다.
        /// </summary>
        public void TryAutoLogin(Action onFail = null)
        {
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.AutoLogin");
#endif
            if (BackendManager.IsSessionExpired) return;
            Action<BackendReturnObject> success = bro =>
                {
                    Debug.Log("[GoogleLoginManager] 뒤끝 토큰 자동 로그인 성공");
                    OnGoogleAutoLoginSuccessHandler?.Invoke();
                };
            Action<BackendState> failure = state =>
                {
                    if (BackendManager.IsSessionExpired) return;
                    // 사용자가 명시적으로 로그아웃한 경우(LoginPreference.None) 구글 자동 로그인을 시도하지 않습니다.
                    // 이를 통해 로그아웃 후 이전 계정으로 자동 복귀되는 버그를 방지합니다.
                    if (GetLoginPreference() == LoginPreference.None)
                    {
                        Debug.Log("[GoogleLoginManager] 로그아웃 상태 — 구글 자동 로그인 건너뜀");
                        onFail?.Invoke();
                        return;
                    }

                    Debug.Log("[GoogleLoginManager] 뒤끝 토큰 자동 로그인 실패, 구글 로그인 시도");
                    TryGoogleAutoLogin(onFail);
                };
#if UNITY_EDITOR
            if (_editorTokenLogin != null) { _editorTokenLogin(success, failure); return; }
#endif
            BackendManager.Instance.TokenLoginAsync(success, failure);
        }

        private void TryGoogleAutoLogin(Action onFail)
        {
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.AutoLogin.Native");
#endif
            if (BackendManager.IsSessionExpired) return;
#if UNITY_ANDROID
            if (_isGoogleLoginInProgress) { onFail?.Invoke(); return; }
            var owner = BackendManager.Instance;
            long generation = owner.AuthenticationGeneration;
            _isGoogleLoginInProgress = true;
            TheBackend.ToolKit.GoogleLogin.Android.GoogleLogin((isSuccess, errorMessage, token) =>
            {
                _isGoogleLoginInProgress = false;
                if (!IsOriginalAuthenticationContext(owner, generation)) return;
                if (!isSuccess)
                {
                    Debug.Log("[GoogleLoginManager] 구글 자동 로그인 실패: " + errorMessage);
                    onFail?.Invoke();
                    return;
                }
                LoginBackendWithGoogleToken(token, isAuto: true, onFail: onFail);
            });
#else
            Debug.LogWarning("[GoogleLoginManager] 구글 로그인은 Android 전용입니다.");
            onFail?.Invoke();
#endif
        }

        /// <summary>뒤끝 토큰 로그인만 시도합니다. 게스트 사용자 재로그인에 사용합니다.</summary>
        public void TryTokenLogin(Action onSuccess, Action onFail = null)
        {
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.TokenLogin");
#endif
            if (BackendManager.IsSessionExpired) return;
            BackendManager.Instance.TokenLoginAsync(
                onSuccess: (bro) =>
                {
                    Debug.Log("[GoogleLoginManager] 뒤끝 토큰 자동 로그인 성공");
                    onSuccess?.Invoke();
                },
                onFail: (state) =>
                {
                    if (BackendManager.IsSessionExpired) return;
                    Debug.Log("[GoogleLoginManager] 뒤끝 토큰 자동 로그인 실패");
                    onFail?.Invoke();
                }
            );
        }

        // ──────────────────────────────────────────────────────────────────
        // 수동 로그인 / 로그아웃
        // ──────────────────────────────────────────────────────────────────

        /// <summary>구글 로그인 버튼 클릭 시 호출합니다.</summary>
        public void OnClickGoogleLogin()
        {
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.Login.Native");
#endif
            if (BackendManager.IsSessionExpired) return;
#if UNITY_ANDROID
            if (_isGoogleLoginInProgress) return;
            var owner = BackendManager.Instance;
            long generation = owner.AuthenticationGeneration;
            _isGoogleLoginInProgress = true;
            TheBackend.ToolKit.GoogleLogin.Android.GoogleLogin((isSuccess, errorMessage, token) =>
            {
                _isGoogleLoginInProgress = false;
                if (!IsOriginalAuthenticationContext(owner, generation)) return;
                if (!isSuccess)
                {
                    Debug.LogError("[GoogleLoginManager] 구글 로그인 실패: " + errorMessage);
                    OnGoogleLoginFailedHandler?.Invoke();
                    return;
                }
                LoginBackendWithGoogleToken(token, isAuto: false, onFail: null);
            });
#else
            Debug.LogError("[GoogleLoginManager] 구글 로그인은 Android 전용입니다.");
            OnGoogleLoginFailedHandler?.Invoke();
#endif
        }

        private void LoginBackendWithGoogleToken(string token, bool isAuto, Action onFail)
        {
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.Federation.Login");
#endif
            if (BackendManager.IsSessionExpired) return;
#if UNITY_EDITOR
            var backend = !ReferenceEquals(_editorAuthenticationOwner, null) ? _editorAuthenticationOwner : BackendManager.Instance;
#else
            var backend = BackendManager.Instance;
#endif
            var attempt = backend.BeginGameDataAuthentication(GameDataAuthenticationKind.Google);
            if (attempt == null) { onFail?.Invoke(); return; }
            string email = ExtractEmailFromGoogleToken(token);
            Action<BackendReturnObject> receive = bro =>
            {
                if (!backend.ObserveGameDataAuthenticationResponse(attempt)) return;
                if (this == null) return;
                if (bro.IsSuccess())
                {
                    if (!backend.NotifyFederationLoginSuccess(attempt, bro)) return;
                    string account = backend.CurrentDisplayAccount;
                    _googleDisplayOwner = backend;
                    _googleDisplayAuthentication = attempt;
                    _googleDisplayAccount = account;
                    SaveLinkedGoogleDisplayName(account, email);
                    Debug.Log($"[GoogleLoginManager] 뒤끝 구글 페더레이션 로그인 성공 (statusCode: {bro.GetStatusCode()})");
                    if (isAuto)
                        OnGoogleAutoLoginSuccessHandler?.Invoke();
                    else
                        OnGoogleLoginSuccessHandler?.Invoke();
                }
                else
                {
                    Debug.LogError("[GoogleLoginManager] 뒤끝 구글 페더레이션 로그인 실패: " + bro.GetMessage());
                    if (onFail != null)
                        onFail.Invoke();
                    else
                        OnGoogleLoginFailedHandler?.Invoke();
                }
            };
#if UNITY_EDITOR
            if (_editorAuthorizeFederation != null) { _editorAuthorizeFederation(token, receive); return; }
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.Federation.Send");
#endif
            Backend.BMember.AuthorizeFederation(token, FederationType.Google, bro => receive(bro));
        }

        /// <summary>
        /// 구글 계정 로그아웃 후 뒤끝 세션도 초기화합니다.
        /// 이후 로그인 시 계정 선택 화면이 표시됩니다.
        /// </summary>
        public void SignOutGoogle(Action onSuccess = null, Action onFail = null)
        {
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.SignOut");
#endif
#if UNITY_ANDROID
            TheBackend.ToolKit.GoogleLogin.Android.GoogleSignOut((isSuccess, errorMessage) =>
            {
                if (!isSuccess)
                {
                    Debug.LogError("[GoogleLoginManager] 구글 로그아웃 실패: " + errorMessage);
                    onFail?.Invoke();
                    return;
                }
#if UNITY_EDITOR
                CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.SignOut.Callback");
#endif
                Backend.BMember.Logout();
                BackendManager.Instance.LogOut();
                SetLoginPreference(LoginPreference.None);
                _originalUserIndate = null;
                Debug.Log("[GoogleLoginManager] 구글 로그아웃 완료");
                onSuccess?.Invoke();
            });
#else
            Backend.BMember.Logout();
            BackendManager.Instance.LogOut();
            SetLoginPreference(LoginPreference.None);
            _originalUserIndate = null;
            onSuccess?.Invoke();
#endif
        }

        /// <summary>뒤끝 세션만 초기화합니다.</summary>
        public void SignOut()
        {
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.SignOut.Memory");
#endif
            BackendManager.Instance.LogOut();
            Debug.Log("[GoogleLoginManager] 로그아웃 완료");
        }

        /// <summary>세션을 완전히 초기화합니다. 다른 계정으로 전환 전에 호출합니다.</summary>
        public void ClearSessionForSwitch()
        {
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.Session.Clear");
#endif
            Backend.BMember.Logout();
            BackendManager.Instance.LogOut();
            Debug.Log("[GoogleLoginManager] 세션 클리어 완료");
        }

        // ──────────────────────────────────────────────────────────────────
        // 구글 연동 (설정 화면에서 사용)
        // ──────────────────────────────────────────────────────────────────

        /// <summary>
        /// 설정 화면에서 구글 연동 버튼 클릭 시 호출합니다.
        /// 구글 로그인 → AuthorizeFederation 결과에 따라 콜백 호출.
        ///   onNewLink             : 이 구글 계정에 연동된 뒤끝 ID 없음 (201)
        ///   onExistingOtherAccount: 이 구글 계정이 다른 뒤끝 계정에 연동됨
        ///   onAlreadyLinked       : 현재 계정에 이미 연동됨 (200)
        ///   onFail                : 인증 오류 또는 네트워크 오류
        /// </summary>
        public void LinkGoogleAccount(
            Action onNewLink,
            Action onExistingOtherAccount,
            Action onAlreadyLinked,
            Action onFail)
        {
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.Link.Native");
#endif
#if UNITY_ANDROID
            if (_isGoogleLoginInProgress)
            {
                Debug.LogWarning("[GoogleLoginManager] 구글 연동: 이미 진행 중입니다.");
                return;
            }
            var owner = BackendManager.Instance;
            long generation = owner.AuthenticationGeneration;
            _isGoogleLoginInProgress = true;
            TheBackend.ToolKit.GoogleLogin.Android.GoogleLogin((isSuccess, errorMessage, token) =>
            {
                _isGoogleLoginInProgress = false;
                if (!IsOriginalAuthenticationContext(owner, generation)) return;
                if (!isSuccess)
                {
                    Debug.LogError("[GoogleLoginManager] 구글 연동: 구글 로그인 실패 — " + errorMessage);
                    onFail?.Invoke();
                    return;
                }

                _pendingToken = token;
                _pendingDisplayName = ExtractEmailFromGoogleToken(token);

                // AuthorizeFederation 응답 의미:
                //   201 → 이 구글 계정을 현재 계정에 신규 연동
                //   200 → 이 구글 계정에 연동된 뒤끝 계정으로 로그인됨
                //          (같은 계정이면 이미 연동, 다른 계정이면 전환됨)
                //   Error → 현재 계정이 이미 다른 구글 계정에 연동되어 있음
                //
                // _originalUserIndate: 첫 연동 시도 시점의 원래 계정 indate.
                // CancelExistingAccountSwitch 후 세션이 완전히 복원되지 않은 경우에도
                // 올바른 비교가 가능하도록 null일 때만 초기화합니다.
                if (_originalUserIndate == null)
                    _originalUserIndate = Backend.UserInDate;
                string indateBefore = _originalUserIndate;
                var backend = BackendManager.Instance;
                // Linking/switch UI is never a new-account GameData bootstrap permission.
                var attempt = backend.BeginGameDataAuthentication(GameDataAuthenticationKind.Other);
                if (attempt == null) { onFail?.Invoke(); return; }
#if UNITY_EDITOR
                CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.Link.Federation.Send");
#endif
                Backend.BMember.AuthorizeFederation(token, FederationType.Google, bro =>
                {
                    if (!backend.ObserveGameDataAuthenticationResponse(attempt)) return;
                    if (bro.IsSuccess())
                    {
                        if (!backend.CompleteGameDataAuthentication(attempt, bro)) return;
                        _pendingAccount = backend.CurrentDisplayAccount;
                        _pendingAuthentication = attempt;
                        if (bro.GetStatusCode() == "201")
                        {
                            // JWT에서 이미 이메일을 추출했으므로 그대로 사용
                            Debug.Log($"[GoogleLoginManager] 구글 연동: 신규 연동 완료 (201) email={_pendingDisplayName}");
                            onNewLink?.Invoke();
                        }
                        else
                        {
                            // 200: 이 구글 계정에 연동된 계정으로 로그인됨
                            // → 연동 전후 indate 비교로 계정이 바뀌었는지 판단
                            string indateAfter = Backend.UserInDate;
                            if (indateBefore == indateAfter)
                            {
                                // 같은 계정 → 현재 계정에 이미 연동된 구글 계정
                                Debug.Log("[GoogleLoginManager] 구글 연동: 이미 현재 계정에 연동됨 (200)");
                                _pendingToken = null;
                                SaveLinkedGoogleDisplayName(_pendingAccount, _pendingDisplayName);
                                onAlreadyLinked?.Invoke();
                                RequireRestartAfterAccountAuthentication();
                            }
                            else
                            {
                                // 다른 계정으로 전환됨 → 계정 전환 여부 확인 팝업
                                Debug.Log($"[GoogleLoginManager] 구글 연동: 다른 계정으로 전환됨 (200) {indateBefore} → {indateAfter}");
                                onExistingOtherAccount?.Invoke();
                            }
                        }
                    }
                    else
                    {
                        // 에러: 현재 계정이 이미 다른 구글 계정에 연동됨
                        Debug.Log("[GoogleLoginManager] 구글 연동: 에러 — " + bro.GetMessage());
                        _pendingToken = null;
                        onFail?.Invoke();
                        RequireRestartAfterAccountAuthentication();
                    }
                });
            });
#else
            Debug.LogWarning("[GoogleLoginManager] 구글 연동은 Android 전용입니다.");
            onFail?.Invoke();
#endif
        }

        /// <summary>신규 연동 확인 — 연동 상태 유지 및 선호도 저장.</summary>
        public void ConfirmNewLink()
        {
            SetLoginPreference(LoginPreference.Google);
#if UNITY_EDITOR
            var backend = !ReferenceEquals(_editorAuthenticationOwner, null) ? _editorAuthenticationOwner : BackendManager.ExistingInstance;
#else
            var backend = BackendManager.ExistingInstance;
#endif
            if (!ReferenceEquals(backend, null) && backend.IsCompletedDisplayAuthenticationCurrent(_pendingAuthentication, _pendingAccount))
                SaveLinkedGoogleDisplayName(_pendingAccount, _pendingDisplayName);
            _pendingToken = null;
            _pendingDisplayName = null;
            _pendingAccount = null;
            _pendingAuthentication = null;
            _originalUserIndate = null;
            Debug.Log("[GoogleLoginManager] 구글 연동 확정");
            RequireRestartAfterAccountAuthentication();
        }

        /// <summary>신규 연동 취소.</summary>
        public void CancelNewLink()
        {
            _pendingToken = null;
            _pendingDisplayName = null;
            _pendingAccount = null;
            _pendingAuthentication = null;
            _originalUserIndate = null;
            Debug.Log("[GoogleLoginManager] 구글 연동 취소");
            RequireRestartAfterAccountAuthentication();
        }

        /// <summary>
        /// 다른 계정으로의 전환을 취소하고 원래 세션을 복구합니다.
        /// AuthorizeFederation(200) 후 아니오를 선택했을 때 호출합니다.
        /// Backend.BMember.Logout()을 호출하지 않아 디스크 토큰(원래 계정)을 보존한 뒤
        /// TokenLogin으로 원래 계정 세션을 복구합니다.
        /// </summary>
        public void CancelExistingAccountSwitch(Action onSuccess = null, Action onFail = null)
        {
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.Switch.Cancel");
#endif
            _pendingToken = null;
            _pendingDisplayName = null;
            _pendingAccount = null;
            _pendingAuthentication = null;
            // Backend.BMember.Logout()을 호출하지 않아 디스크 토큰(원래 계정 A)을 보존합니다.
            BackendManager.Instance.LogOut(); // in-memory 상태만 리셋
            BackendManager.Instance.TokenLoginAsync(
                onSuccess: (bro) =>
                {
                    Debug.Log("[GoogleLoginManager] 계정 전환 취소, 원래 계정 복구 성공");
                    onSuccess?.Invoke();
                    RequireRestartAfterAccountAuthentication();
                },
                onFail: (state) =>
                {
                    Debug.LogError("[GoogleLoginManager] 계정 전환 취소, 원래 계정 복구 실패: " + state);
                    onFail?.Invoke();
                    RequireRestartAfterAccountAuthentication();
                }
            );
        }

        // Reapplying GameData in a running restaurant would overwrite unsaved progress/timers while Stage stays live.
        // Keep the invalidated save permission closed; use the normal startup restore on the next application run.
        private static void RequireRestartAfterAccountAuthentication()
        {
#if UNITY_EDITOR
            if (_editorRestartAfterAuthentication != null) { _editorRestartAfterAuthentication(); return; }
#endif
            var backend = BackendManager.Instance;
            backend.LogOut(); // Memory only; do not erase the SDK login token or coordinator locks.
            backend.ShowPopup("게임 재시작 필요", "계정 인증이 변경되어 저장을 중단했습니다.\n게임을 다시 실행하여 데이터를 복원해 주세요.");
            backend.ShowPopupExitButton();
        }

        /// <summary>연동된 다른 구글 계정으로 전환합니다.</summary>
        public void SwitchToLinkedAccount(Action onSuccess, Action onFail)
        {
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Google.Switch.Confirm");
#endif
            string token = _pendingToken;
            string displayName = _pendingDisplayName;
            string targetAccount = _pendingAccount;
            _pendingToken = null;
            _pendingDisplayName = null;
            _pendingAccount = null;
            _pendingAuthentication = null;
            _originalUserIndate = null; // 계정 전환 확정 — 스냅샷 초기화

            if (string.IsNullOrEmpty(token))
            {
                Debug.LogError("[GoogleLoginManager] SwitchToLinkedAccount: pendingToken이 없습니다.");
                onFail?.Invoke();
                return;
            }

            // Backend.BMember.Logout()으로 backend.dat 토큰 파일을 초기화합니다.
            // 이 과정 없이는 재시작 시 기존 A계정 토큰으로 로그인됩니다.
            Backend.BMember.Logout();
            BackendManager.Instance.LogOut();

            BackendManager.Instance.FederationLoginWithAccessTokenAsync(
                token,
                FederationType.Google,
                onSuccess: (bro) =>
                {
                    SetLoginPreference(LoginPreference.Google);
                    var owner = BackendManager.ExistingInstance;
                    if (owner != null && string.Equals(owner.CurrentDisplayAccount, targetAccount, StringComparison.Ordinal))
                        SaveLinkedGoogleDisplayName(targetAccount, displayName);
                    // B계정 로그인 성공 후 즉시 저장을 비활성화합니다.
                    // Application.Quit() 시 OnApplicationQuit이 A계정 데이터를 B계정에 덮어쓰는 것을 방지합니다.
                    BackendManager.Instance.LogOut();
                    Debug.Log("[GoogleLoginManager] 구글 연동 계정 전환 성공");
                    onSuccess?.Invoke();
                },
                onFail: (state) =>
                {
                    Debug.LogError("[GoogleLoginManager] 구글 연동 계정 전환 실패: " + state);
                    onFail?.Invoke();
                }
            );
        }
    }
}


#endif
