using BackEnd;
using Muks.BackEnd;
using System;
using System.Collections.Generic;
using UnityEngine;

public enum InquiryRequestState
{
    Ready,
    Sending,
    Succeeded,
    Failed,
    Indeterminate
}

/// <summary>
/// 유저 신고 / 문의를 뒤끝 UserInquiry 테이블에 저장하는 싱글톤 매니저.
/// 
/// [뒤끝 콘솔 설정 필요]
/// - 테이블명: UserInquiry
/// - 필드: senderUUID, senderNickname, category, message,
///         createdAt, status, clientVersion, platform, deviceInfo
/// </summary>
public class InquiryManager : MonoBehaviour
{
    public static InquiryManager Instance
    {
        get
        {
            if (_instance == null)
            {
                GameObject obj = new GameObject("InquiryManager");
                _instance = obj.AddComponent<InquiryManager>();
                DontDestroyOnLoad(obj);
            }
            return _instance;
        }
    }

    private static InquiryManager _instance;

    // ─── 상수 ───────────────────────────────────────────
    private const string TABLE_NAME      = "UserInquiry";
    private const float  SUBMIT_COOLDOWN = 10f;   // 연속 전송 방지 (초)

    // ─── 상태 ───────────────────────────────────────────
    private sealed class Request
    {
        public InquiryRequestState State;
        public string Message;
        public float LastSuccess = -9999f;
        public long Id;
        public long AuthenticationGeneration;
        public bool SendStarted;
        public Func<bool> IsWriteSessionCurrent;
    }

    private readonly Dictionary<string, Request> _requests = new Dictionary<string, Request>();
    private long _nextRequestId;
    public event Action StateChanged;

#if UNITY_EDITOR
    private Func<string> _editorAccount;
    private Func<long> _editorAuthenticationGeneration;
    private Func<float> _editorClock;
    private Action<string, Param, Action<BackendReturnObject>, Action<BackendState>> _editorInsert;
    private Func<Func<bool>> _editorCaptureWriteSession;
#endif

    private void Update() => ReconcileSessions();

    private void NotifyStateChanged()
    {
        var observers = StateChanged;
        if (observers == null) return;
        foreach (Action observer in observers.GetInvocationList())
        {
            try { observer(); }
            catch (Exception error)
            {
                Debug.LogWarning($"[InquiryManager] 상태 변경 알림 예외: {error.GetType().Name}");
            }
        }
    }

    private void ReconcileSessions()
    {
        string account = CurrentAccount;
        bool hasAccount = !string.IsNullOrWhiteSpace(account);
        long generation = hasAccount ? CurrentAuthenticationGeneration : 0;
        bool notifyCurrent = false;
        foreach (var pair in _requests)
        {
            var request = pair.Value;
            if (request.State != InquiryRequestState.Sending) continue;
            bool current = hasAccount && string.Equals(pair.Key, account, StringComparison.Ordinal)
                && request.AuthenticationGeneration == generation;
            if (current && request.IsWriteSessionCurrent != null)
            {
                try { current = request.IsWriteSessionCurrent(); }
                catch (Exception error)
                {
                    Debug.LogWarning($"[InquiryManager] 쓰기 세션 확인 예외: {error.GetType().Name}");
                    current = false;
                }
            }
            if (current) continue;
            request.State = request.SendStarted ? InquiryRequestState.Indeterminate : InquiryRequestState.Failed;
            request.Message = request.SendStarted
                ? "접수 여부 확인 필요\n같은 문의를 다시 보내지 마세요."
                : "전송을 시작하지 못했습니다.\n다시 시도해주세요.";
            request.IsWriteSessionCurrent = null;
            if (hasAccount && string.Equals(pair.Key, account, StringComparison.Ordinal)) notifyCurrent = true;
        }
        if (notifyCurrent) NotifyStateChanged();
    }

    private float Now
    {
        get
        {
#if UNITY_EDITOR
            if (_editorClock != null) return _editorClock();
#endif
            return Time.realtimeSinceStartup;
        }
    }

    private string CurrentAccount
    {
        get
        {
#if PANDA_QA_PLAYER && !UNITY_EDITOR
            // Online inquiries are unsupported in the isolated QA Player.
            // Do not read an SDK account identifier or invent a login here.
            return null;
#else
#if UNITY_EDITOR
            if (_editorAccount != null) return _editorAccount();
#endif
            var backend = BackendManager.ExistingInstance;
            return backend != null && backend.IsLogin && !BackendManager.IsSessionExpired
                ? Backend.UserInDate : null;
#endif
        }
    }

    private long CurrentAuthenticationGeneration
    {
        get
        {
#if UNITY_EDITOR
            if (_editorAuthenticationGeneration != null) return _editorAuthenticationGeneration();
#endif
            return BackendManager.ExistingInstance.AuthenticationGeneration;
        }
    }

    private Request CurrentRequest
    {
        get
        {
            ReconcileSessions();
            string account = CurrentAccount;
            return !string.IsNullOrWhiteSpace(account) && _requests.TryGetValue(account, out var request)
                ? request : null;
        }
    }

    public InquiryRequestState State => CurrentRequest?.State ?? InquiryRequestState.Ready;
    public string StatusMessage => CurrentRequest?.Message ?? string.Empty;
    public bool HasAccount => !string.IsNullOrWhiteSpace(CurrentAccount);
    public bool CanSubmit => HasAccount
        && State != InquiryRequestState.Sending && State != InquiryRequestState.Indeterminate && !IsOnCooldown;

    /// <summary>쿨타임 중인지 여부</summary>
    public bool IsOnCooldown => CooldownRemaining > 0f;

    /// <summary>쿨타임 남은 시간 (초)</summary>
    public float CooldownRemaining
    {
        get
        {
            var request = CurrentRequest;
            return request == null ? 0f : Mathf.Max(0f, SUBMIT_COOLDOWN - (Now - request.LastSuccess));
        }
    }

    // ─── category 상수 (기획서 9-4) ─────────────────────
    public const string CATEGORY_USER_REPORT    = "user_report";
    public const string CATEGORY_BUG_REPORT     = "bug_report";
    public const string CATEGORY_PAYMENT_ISSUE  = "payment_issue";
    public const string CATEGORY_REWARD_MISSING = "reward_missing";
    public const string CATEGORY_AD_ISSUE       = "ad_issue";
    public const string CATEGORY_ACCOUNT_ISSUE  = "account_issue";
    public const string CATEGORY_ETC            = "etc";

    // ─── 생명주기 ────────────────────────────────────────
    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
        DontDestroyOnLoad(gameObject);
    }

    // ─────────────────────────────────────────────────────
    #region 문의 / 신고 전송

    /// <summary>
    /// 일반 문의를 비동기로 뒤끝 UserInquiry 테이블에 저장합니다.
    /// </summary>
    /// <param name="category">기획서 9-4 카테고리 값 (CATEGORY_* 상수 사용 권장)</param>
    /// <param name="message">문의 본문</param>
    /// <param name="onSuccess">성공 콜백</param>
    /// <param name="onFail">실패 콜백</param>
    /// <param name="onIndeterminate">서버 접수 여부를 확인하지 못한 경우의 콜백</param>
    public void SubmitInquiryAsync(string category, string message,
        Action onSuccess = null, Action onFail = null, Action onIndeterminate = null)
    {
        SubmitInternalAsync(
            category:        category,
            message:         message,
            targetUUID:      null,
            targetNickname:  null,
            onSuccess:       onSuccess,
            onFail:          onFail,
            onIndeterminate: onIndeterminate
        );
    }

    /// <summary>
    /// 특정 유저에 대한 신고를 비동기로 저장합니다.
    /// targetUUID / targetNickname은 클라이언트에서 고정값으로 전달해야 합니다.
    /// </summary>
    public void SubmitUserReportAsync(string message,
        string targetUUID, string targetNickname,
        Action onSuccess = null, Action onFail = null, Action onIndeterminate = null)
    {
        SubmitInternalAsync(
            category:       CATEGORY_USER_REPORT,
            message:        message,
            targetUUID:     targetUUID,
            targetNickname: targetNickname,
            onSuccess:      onSuccess,
            onFail:         onFail,
            onIndeterminate: onIndeterminate
        );
    }

    // ─── 내부 공통 로직 ──────────────────────────────────

    private void SubmitInternalAsync(string category, string message,
        string targetUUID, string targetNickname,
        Action onSuccess, Action onFail, Action onIndeterminate)
    {
#if PANDA_QA_PLAYER
        throw new System.InvalidOperationException("Online inquiries are unavailable in a QA Player.");
#endif
        ReconcileSessions();
        string account = CurrentAccount;
        if (string.IsNullOrWhiteSpace(account))
        {
            Debug.LogWarning("[InquiryManager] 로그인 상태가 아닙니다.");
            onFail?.Invoke();
            return;
        }

        if (!_requests.TryGetValue(account, out var request))
        {
            request = new Request { State = InquiryRequestState.Ready };
            _requests.Add(account, request);
        }
        if (request.State == InquiryRequestState.Sending || request.State == InquiryRequestState.Indeterminate)
        {
            Debug.LogWarning("[InquiryManager] 진행 중이거나 접수 여부가 미확정인 문의가 있습니다.");
            onFail?.Invoke();
            return;
        }

        if (IsOnCooldown)
        {
            onFail?.Invoke();
            return;
        }

        if (string.IsNullOrWhiteSpace(message))
        {
            request.Id = ++_nextRequestId;
            long rejectedId = request.Id;
            long rejectedGeneration = CurrentAuthenticationGeneration;
            request.State = InquiryRequestState.Failed;
            request.Message = "문의 내용을 입력해주세요.";
            NotifyStateChanged();
            if (string.Equals(CurrentAccount, account, StringComparison.Ordinal)
                && CurrentAuthenticationGeneration == rejectedGeneration && request.Id == rejectedId
                && request.State == InquiryRequestState.Failed)
                onFail?.Invoke();
            return;
        }

        Param param = new Param();

        // 발신자 정보 (자동)
#if UNITY_EDITOR
        if (_editorAccount != null)
        {
            param.Add("senderUUID", account);
            param.Add("senderNickname", string.Empty);
        }
        else
#endif
        {
            param.Add("senderUUID", string.IsNullOrEmpty(UserInfo.GamerId) ? Backend.UserInDate : UserInfo.GamerId);
            param.Add("senderNickname", Backend.UserNickName ?? string.Empty);
        }

        // 신고 대상 (없으면 빈 문자열)
        param.Add("targetUUID",     targetUUID     ?? string.Empty);
        param.Add("targetNickname", targetNickname ?? string.Empty);

        // 문의 내용
        param.Add("category", string.IsNullOrWhiteSpace(category) ? CATEGORY_ETC : category.Trim());
        param.Add("message",  message.Trim());

        // 처리 상태 (기획서 9-3)
        param.Add("status", "waiting");

        // 자동 저장 정보 (기획서 10-1)
        param.Add("createdAt",     DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        param.Add("clientVersion", Application.version);
        param.Add("platform",      Application.platform.ToString());
        param.Add("deviceInfo",    SystemInfo.deviceModel);

        Func<bool> writeSession;
#if UNITY_EDITOR
        if (_editorCaptureWriteSession != null) writeSession = _editorCaptureWriteSession();
        else if (_editorInsert != null) writeSession = null;
        else
#endif
            writeSession = BackendManager.ExistingInstance.CaptureWriteSession();

        request.Id = ++_nextRequestId;
        request.AuthenticationGeneration = CurrentAuthenticationGeneration;
        request.SendStarted = false;
        request.IsWriteSessionCurrent = writeSession;
        request.State = InquiryRequestState.Sending;
        request.Message = "문의 전송 중";
        long requestId = request.Id;
        long generation = request.AuthenticationGeneration;
        NotifyStateChanged();

        bool IsCurrent()
        {
            ReconcileSessions();
            return string.Equals(CurrentAccount, account, StringComparison.Ordinal)
                && CurrentAuthenticationGeneration == generation
                && _requests.TryGetValue(account, out var current) && ReferenceEquals(current, request)
                && request.Id == requestId && request.State == InquiryRequestState.Sending;
        }

        bool IsCurrentOutcome(InquiryRequestState state)
            => string.Equals(CurrentAccount, account, StringComparison.Ordinal)
                && CurrentAuthenticationGeneration == generation
                && _requests.TryGetValue(account, out var current) && ReferenceEquals(current, request)
                && request.Id == requestId && request.State == state;

        void Success(BackendReturnObject bro)
        {
            if (!IsCurrent()) return;
            request.LastSuccess = Now;
            request.State = InquiryRequestState.Succeeded;
            request.Message = "문의가 접수되었습니다.";
            request.IsWriteSessionCurrent = null;
            Debug.Log($"[InquiryManager] 문의 접수 완료 (category: {category})");
            NotifyStateChanged();
            if (IsCurrentOutcome(InquiryRequestState.Succeeded))
                onSuccess?.Invoke();
        }

        void Failure(BackendState state)
        {
            if (!IsCurrent()) return;
            if (state == BackendState.Indeterminate)
            {
                request.State = InquiryRequestState.Indeterminate;
                request.Message = "접수 여부 확인 필요\n같은 문의를 다시 보내지 마세요.";
                request.IsWriteSessionCurrent = null;
                Debug.LogWarning("[InquiryManager] 문의 접수 여부 미확정");
                NotifyStateChanged();
                if (IsCurrentOutcome(InquiryRequestState.Indeterminate))
                    onIndeterminate?.Invoke();
            }
            else
            {
                request.State = InquiryRequestState.Failed;
                request.Message = "전송에 실패했습니다.\n다시 시도해주세요.";
                request.IsWriteSessionCurrent = null;
                Debug.LogError($"[InquiryManager] 문의 접수 실패: {state}");
                NotifyStateChanged();
                if (IsCurrentOutcome(InquiryRequestState.Failed))
                    onFail?.Invoke();
            }
        }

        if (!IsCurrent())
            return;
        request.SendStarted = true;
#if UNITY_EDITOR
        if (_editorInsert != null) { _editorInsert(TABLE_NAME, param, Success, Failure); return; }
#endif
        BackendManager.Instance.InsertGameDataAsync(TABLE_NAME, param, Success, Failure, false);
    }

    #endregion
}
