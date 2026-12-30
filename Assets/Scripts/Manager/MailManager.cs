#if PANDA_QA_PLAYER
using BackEnd;
using LitJson;
using Muks.BackEnd;
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>?ㅻ걹 ?고렪(硫붿씪?? ?쒖뒪?쒖쓣 愿由ы븯???깃???留ㅻ땲?</summary>
public class MailManager : MonoBehaviour
{
    public static MailManager Instance
    {
        get
        {
            if (_instance == null)
            {
                GameObject obj = new GameObject("MailManager");
                _instance = obj.AddComponent<MailManager>();
                DontDestroyOnLoad(obj);
            }
            return _instance;
        }
    }

    private static MailManager _instance;

    /// <summary>硫붿씪 紐⑸줉??媛깆떊?????몄텧?⑸땲??/summary>
    public event Action OnMailListRefreshed;
    public event Action OnMailListLoadCompleted;
    public bool IsMailListLoading { get; private set; }

    /// <summary>誘몄닔??硫붿씪 議댁옱 ?щ?媛 諛붾????몄텧?⑸땲??(true = ?뚮엺 ?덉쓬)</summary>
    public event Action<bool> OnAlarmChanged;

    /// <summary>硫붿씪 ??嫄??섎졊 ?꾨즺 ???몄텧?⑸땲??/summary>
    public event Action<MailData> OnMailReceived;

    /// <summary>?꾩껜 硫붿씪 ?섎졊 ?꾨즺 ???몄텧?⑸땲??/summary>
    public event Action OnAllMailReceived;

    private const string HISTORY_TABLE = "MailHistory";

    private List<MailData> _mailList = new List<MailData>();
    public IReadOnlyList<MailData> MailList => _mailList;
    private MailReceiveOperation _receiveOperation;
    private IMailReceiveEnvironment _receiveEnvironment;
    private IMailReceiveTransport _receiveTransport;
    private Func<GameDataRestoreQuery> _readReceiveQuery;
    private Func<GameDataRestoreQuery, bool> _isReceiveQueryCurrent;
    private Func<MailData, bool> _isReceiveExpired;
    private Action<MailData> _recordMemoryApplied;
    private IReadOnlyList<MailData> _receivingMails;
    private Action _receiveSucceeded;
    private Action _receiveFailed;
    private bool _receiveNotificationSent;
    private bool _destroyed;
    private Func<double> _receiveMonotonicSeconds, _receiveWallSeconds;
    private int _mailListLoadSerial;
    public MailReceiveOperation CurrentReceiveOperation => _receiveOperation;
    public GameDataSaveRequest CurrentReceiveSaveRequest { get; private set; }
    public string LastReceiveError { get; private set; }

    // The operation outlives all mailbox windows. This boundary also permits account-free EditMode fakes.
    public void ConfigureReceiveBoundary(IMailReceiveEnvironment environment, IMailReceiveTransport transport,
        Func<GameDataRestoreQuery> readQuery, Func<GameDataRestoreQuery, bool> isCurrent,
        Func<MailData, bool> isExpired, Action<MailData> recordMemoryApplied,
        Func<double> monotonicSeconds = null, Func<double> wallSeconds = null)
    {
        if (_receiveOperation != null) throw new InvalidOperationException("An existing mail operation cannot be reset.");
        _receiveEnvironment = environment ?? throw new ArgumentNullException(nameof(environment));
        _receiveTransport = transport ?? throw new ArgumentNullException(nameof(transport));
        _readReceiveQuery = readQuery ?? throw new ArgumentNullException(nameof(readQuery));
        _isReceiveQueryCurrent = isCurrent ?? throw new ArgumentNullException(nameof(isCurrent));
        _isReceiveExpired = isExpired ?? throw new ArgumentNullException(nameof(isExpired));
        _recordMemoryApplied = recordMemoryApplied ?? throw new ArgumentNullException(nameof(recordMemoryApplied));
        if ((monotonicSeconds == null) != (wallSeconds == null)) throw new ArgumentException("Both response clocks are required.");
        _receiveMonotonicSeconds = monotonicSeconds;
        _receiveWallSeconds = wallSeconds;
    }

    // Same 30-second SDK response threshold as ordinary GameData/Stage writes; this is not failure proof.
    private const double MailResponseTimeoutSeconds = 30;

    // DontDestroyOnLoad owner, independent of the mailbox UI and Time.timeScale.
    // No Update runs while suspended; on resume either elapsed monotonic or UTC time can expire the watch.
    private void Update() => PollReceiveResponseTimeout();

    private bool PollReceiveResponseTimeout()
        => !_destroyed && _receiveOperation != null && _receiveOperation.PollResponseTimeout(MailResponseTimeoutSeconds);

    private void OnDestroy()
    {
        _destroyed = true;
        _receiveOperation?.Detach();
    }

    private GameDataRestoreQuery ReadReceiveQuery() => _readReceiveQuery != null
        ? _readReceiveQuery() : BackendManager.Instance.CurrentMailReceiveQuery;
    private bool IsReceiveCurrent(GameDataRestoreQuery query) => query != null &&
        !_destroyed && (_isReceiveQueryCurrent != null ? _isReceiveQueryCurrent(query) : BackendManager.Instance.IsCurrentGameDataQuery(query));
    private bool IsReceiveExpired(MailData mail) => _isReceiveExpired != null ? _isReceiveExpired(mail) : mail.IsExpired;

    public bool CanReceive(MailData mail)
    {
        if (mail == null || mail.IsReceived || !mail.HasValidRewardManifest || IsReceiveExpired(mail)
            || (_receiveOperation != null && _receiveOperation.IsBusy) || !IsReceiveCurrent(mail.SourceQuery)) return false;
        return _receiveOperation?.GetKnownEntry(mail.PostType, mail.InDate, mail.SourceQuery.AccountInDate) == null;
    }

    public string GetReceiveStatusText(MailData mail)
        => PandaMailPresentation.Status(GetReceiveStatusSourceText(mail));

    public string GetReceiveStatusSourceText(MailData mail)
    {
        if (mail == null) return string.Empty;
        var entry = mail.SourceQuery == null ? null :
            _receiveOperation?.GetKnownEntry(mail.PostType, mail.InDate, mail.SourceQuery.AccountInDate);
        if (entry != null)
        {
            switch (entry.Status)
            {
                case MailReceiveEntryStatus.Receiving: return "수령 처리 중";
                case MailReceiveEntryStatus.Applying: return "보상 메모리 반영 중";
                case MailReceiveEntryStatus.AppliedInMemory: return "메모리 반영 완료 · 저장 확인 별도";
                case MailReceiveEntryStatus.Indeterminate: return "서버 수령 여부 확인 필요";
                case MailReceiveEntryStatus.ConsumedPendingApplication: return "수령 후 보상 반영 확인 필요";
            }
        }
        if (mail.IsReceived) return "서버 수령 기록 · 보상 저장 확인 별도";
        if (!mail.HasValidRewardManifest) return "보상 원본 확인 필요";
        if (!IsReceiveCurrent(mail.SourceQuery)) return "계정·목록 재확인 필요";
        return string.Empty;
    }

    public bool IsReceiveDisplayComplete(MailData mail)
    {
        if (mail == null) return false;
        var entry = mail.SourceQuery == null ? null :
            _receiveOperation?.GetKnownEntry(mail.PostType, mail.InDate, mail.SourceQuery.AccountInDate);
        return entry == null ? mail.IsReceived : entry.Status == MailReceiveEntryStatus.AppliedInMemory;
    }

    /// <summary>이미 MailHistory에 저장된 우편의 originalInDate 모음</summary>
    private HashSet<string> _historyOrigInDates = new HashSet<string>();
    private HashSet<Tuple<string, PostType, string>> _historyInsertAttempts = new HashSet<Tuple<string, PostType, string>>();

#if UNITY_EDITOR
    private BackendManager _editorWriteOwner;
    private Action<Param, Action<BackendReturnObject>> _editorHistoryInsert;
    private Action<string, PostItem, Action<BackendReturnObject>> _editorRewardSend;
    private Action<PostType, Action<BackendReturnObject>> _editorPostList;
    private Action<Where, Action<BackendReturnObject>> _editorHistoryGet;
    private Action<string, string, Param, Action<BackendReturnObject>> _editorHistoryUpdate;
    private Func<DateTime> _editorHistoryTime;
#endif
    private BackendManager WriteOwner
    {
        get
        {
#if UNITY_EDITOR
            if (!ReferenceEquals(_editorWriteOwner, null)) return _editorWriteOwner;
#endif
            return BackendManager.Instance;
        }
    }

    // No mailbox backend or account identity access is valid in the offline QA Player.
    private static void RequireNotQaPlayerMailbox()
    {
#if PANDA_QA_PLAYER
        throw new InvalidOperationException("Mailbox services are unavailable in the offline QA Player.");
#endif
    }

    private void SendHistoryInsert(Param param, Action<BackendReturnObject> callback)
    {
#if PANDA_QA_PLAYER
        throw new InvalidOperationException("Online service access is unavailable in the QA Player.");
#else

        RequireNotQaPlayerMailbox();
#if UNITY_EDITOR
        if (_editorHistoryInsert != null) { _editorHistoryInsert(param, callback); return; }
        CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Mail.History.Insert");
#endif
        Backend.GameData.Insert(HISTORY_TABLE, param, bro => callback(bro));
    
#endif
}

    private Param CreateHistoryParam(MailData mail)
    {
#if UNITY_EDITOR
        if (_editorHistoryTime != null) return mail.ToHistoryParam(_editorHistoryTime);
#endif
        return mail.ToHistoryParam();
    }

    private void SendHistoryUpdate(string row, string account, Param param, Action<BackendReturnObject> callback)
    {
#if PANDA_QA_PLAYER
        throw new InvalidOperationException("Online service access is unavailable in the QA Player.");
#else

        RequireNotQaPlayerMailbox();
#if UNITY_EDITOR
        if (_editorHistoryUpdate != null) { _editorHistoryUpdate(row, account, param, callback); return; }
        CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Mail.History.Update");
#endif
        Backend.GameData.UpdateV2(HISTORY_TABLE, row, account, param, bro => callback(bro));
    
#endif
}

    private void SendHistoryGet(Where where, Action<BackendReturnObject> callback)
    {
#if PANDA_QA_PLAYER
        throw new InvalidOperationException("Online service access is unavailable in the QA Player.");
#else

        RequireNotQaPlayerMailbox();
#if UNITY_EDITOR
        if (_editorHistoryGet != null) { _editorHistoryGet(where, callback); return; }
        CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Mail.History.Get");
#endif
        Backend.GameData.Get(HISTORY_TABLE, where, bro => callback(bro));
    
#endif
}

    private void SendPostList(PostType type, Action<BackendReturnObject> callback)
    {
#if PANDA_QA_PLAYER
        throw new InvalidOperationException("Online service access is unavailable in the QA Player.");
#else

        RequireNotQaPlayerMailbox();
#if UNITY_EDITOR
        if (_editorPostList != null) { _editorPostList(type, callback); return; }
        CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Mail.Post.List");
#endif
        Backend.UPost.GetPostList(type, 100, bro => callback(bro));
    
#endif
}

    private void SendRewardPost(string receiver, PostItem item, Action<BackendReturnObject> callback)
    {
#if PANDA_QA_PLAYER
        throw new InvalidOperationException("Online service access is unavailable in the QA Player.");
#else

        RequireNotQaPlayerMailbox();
#if UNITY_EDITOR
        if (_editorRewardSend != null) { _editorRewardSend(receiver, item, callback); return; }
        CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Mail.Post.Send");
#endif
        Backend.UPost.SendUserPost(receiver, item, bro => callback(bro));
    
#endif
}

    private bool TryBeginHistoryInsert(MailData mail, GameDataRestoreQuery query)
    {
        if (!IsReceiveCurrent(query) || string.IsNullOrEmpty(mail.InDate)) return false;
        if (_historyInsertAttempts == null) _historyInsertAttempts = new HashSet<Tuple<string, PostType, string>>();
        return _historyInsertAttempts.Add(Tuple.Create(query.AccountInDate, mail.PostType, mail.InDate));
    }

    /// <summary>사용자가 삭제(숨김) 처리한 우편의 originalInDate 모음</summary>
    private HashSet<string> _hiddenOrigInDates = new HashSet<string>();

    /// <summary>愿由ъ옄 ?고렪 以??섎졊 媛?ν븳(誘몄닔?뮤룸?留뚮즺) 媛쒖닔</summary>
    public int UnreceivedCount
    {
        get
        {
            int count = 0;
            foreach (var mail in _mailList)
                if (CanReceive(mail)) count++;
            return count;
        }
    }

    private void Awake()
    {
        if (_instance != null)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
    }

    /// <summary>硫붿씪 紐⑸줉 媛깆떊 + ?뚮엺 ?대깽?몃? ?④퍡 諛쒖깮?쒗궢?덈떎</summary>
    private void InvokeRefreshed()
    {
        OnMailListRefreshed?.Invoke();
        OnAlarmChanged?.Invoke(UnreceivedCount > 0);
    }

    // ?????????????????????????????????????????
    #region 硫붿씪 紐⑸줉 議고쉶 (愿由ъ옄 + 荑좏룿 ?숈떆 濡쒕뱶)

    /// <summary>愿由ъ옄 ?고렪怨?荑좏룿 ?고렪??紐⑤몢 鍮꾨룞湲곕줈 媛?몄샃?덈떎</summary>
    public void LoadMailListAsync(Action onSuccess = null, Action onFail = null)
    {
        GameDataRestoreQuery query = ReadReceiveQuery();
        int serial = ++_mailListLoadSerial;
        Func<bool> current = () => serial == _mailListLoadSerial && IsReceiveCurrent(query);
        if (!current()) { CompleteMailListLoad(serial); onFail?.Invoke(); return; }
        IsMailListLoading = true;
        _mailList.Clear();
        _historyOrigInDates.Clear();
        _hiddenOrigInDates.Clear();

        // Admin ??Coupon ???섎졊 ?대젰 ?쒖쑝濡?濡쒕뱶
        LoadByTypeAsync(PostType.Admin, query, current, () =>
        {
            LoadByTypeAsync(PostType.Coupon, query, current, () =>
            {
                LoadReceivedHistoryAsync(query, current, () =>
                {                    SaveNewMailsToHistory();                    RemoveHiddenMailsFromList();
                    CompleteMailListLoad(serial);
                    if (!current()) return;
                    onSuccess?.Invoke();
                    if (!current()) return;
                    InvokeRefreshed();
                    Debug.Log($"[MailManager] ?꾩껜 硫붿씪 {_mailList.Count}嫄?濡쒕뱶 ?꾨즺 (誘몄닔?? {UnreceivedCount}嫄?");
                });
            },
            // 荑좏룿 ?ㅽ뙣?대룄 Admin + ?대젰 濡쒕뱶
            () =>
            {
                LoadReceivedHistoryAsync(query, current, () =>
                {
                    SaveNewMailsToHistory();
                    RemoveHiddenMailsFromList();
                    CompleteMailListLoad(serial);
                    if (!current()) return;
                    onSuccess?.Invoke();
                    if (!current()) return;
                    InvokeRefreshed();
                });
            });
        }, () =>
        {
            CompleteMailListLoad(serial);
            if (current()) onFail?.Invoke();
        });
    }

    private void CompleteMailListLoad(int serial)
    {
        if (serial != _mailListLoadSerial) return;
        IsMailListLoading = false;
        OnMailListLoadCompleted?.Invoke();
    }

    private void LoadReceivedHistoryAsync(GameDataRestoreQuery query, Func<bool> current, Action onDone)
    {
        Where where = new Where();
        where.Equal("owner_inDate", query.AccountInDate);

        WriteOwner.ProcessBackendAPI(
            $"{HISTORY_TABLE} 議고쉶",
            callback => {
                bool replied = false;
                SendHistoryGet(where, bro => {
                    if (replied) return;
                    replied = true;
                    callback(bro);
                });
            },
            bro =>
            {
                try
                {
                    JsonData rows = bro.FlattenRows();
                    for (int i = 0; i < rows.Count; i++)
                    {
                        JsonData row = rows[i];
                        string histInDate = row.ContainsKey("inDate") ? row["inDate"].ToString() : string.Empty;
                        string origInDate = row.ContainsKey("originalInDate") ? row["originalInDate"].ToString() : string.Empty;

                        // 서버 만료일 초과 → 서버에서 삭제
                        string expStr = row.ContainsKey("expirationDate") ? row["expirationDate"].ToString() : string.Empty;
                        bool isServerExpired = !string.IsNullOrEmpty(expStr) &&
                                               DateTime.TryParse(expStr, out DateTime expDate) &&
                                               expDate < UserInfo.GetKoreanTime();

                        if (isServerExpired)
                        {
                            if (!string.IsNullOrEmpty(histInDate))
                                DeleteHistoryRecord(histInDate);
                            continue;
                        }

                        // 도착일+30일 초과 → UI에서만 숨김, 서버 데이터 유지
                        bool isUiExpired = DateTime.TryParse(origInDate, out DateTime arrivedDate) &&
                                           UserInfo.GetKoreanTime() > arrivedDate.AddDays(30);

                        if (isUiExpired) continue;

                        // 사용자가 삭제(숨김) 처리한 이력은 UI에 표시하지 않음
                        bool isHidden = row.ContainsKey("isHidden") && row["isHidden"].ToString() == "1";
                        if (isHidden)
                        {
                            _hiddenOrigInDates.Add(origInDate);
                            continue;
                        }

                        // UPost 목록에 이미 있는 메일은 중복 추가 방지, HistoryInDate 연결
                        bool exists = false;
                        for (int j = 0; j < _mailList.Count; j++)
                        {
                            if (_mailList[j].InDate == origInDate)
                            {
                                exists = true;
                                _mailList[j].LinkHistoryRecord(histInDate);
                                break;
                            }
                        }
                        _historyOrigInDates.Add(origInDate);

                        if (!exists)
                        {
                            MailData histMail = MailData.CreateFromHistory(histInDate, row, query);
                            RestoreAppliedReceipt(histMail);
                            _mailList.Add(histMail);
                        }
                    }
                    Debug.Log($"[MailManager] ?섎졊 ?대젰 濡쒕뱶 ?꾨즺 ({rows.Count}嫄?");
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[MailManager] ?섎졊 ?대젰 ?뚯떛 ?ㅻ쪟: {ex.Message}");
                }
                onDone?.Invoke();
            },
            state =>
            {
                // NotFoundException = ?뚯씠釉?誘몄깮???????앹뾽 ?놁씠 臾댁떆
                Debug.LogWarning($"[MailManager] ?섎졊 ?대젰 濡쒕뱶 ?ㅽ뙣(?뚯씠釉??놁쓣 ???덉쓬): {state}");
                onDone?.Invoke();
            },
            maxRetries: 0,
            usePopup: false,
            isCurrent: current
        );
    }

    private void SaveMailToHistory(MailData mail, GameDataRestoreQuery expectedQuery = null)
    {
        var query = expectedQuery ?? mail.SourceQuery;
        if (!TryBeginHistoryInsert(mail, query)) return;
        Param param = CreateHistoryParam(mail);
        WriteOwner.ProcessBackendAPI(
            "수령 이력 저장",
            callback => SendHistoryInsert(param, callback),
            bro =>
            {
                string histInDate = bro.GetInDate();
                mail.SetHistoryInDate(histInDate);
                Debug.Log($"[MailManager] ?섎졊 ?대젰 ????꾨즺: {mail.Title}");
            },
            state => Debug.LogWarning($"[MailManager] 메일 이력 저장 결과: {state}"),
            maxRetries: 1,
            usePopup: false,
            isCurrent: () => IsReceiveCurrent(query),
            retryPolicy: BackendRetryPolicy.SingleWrite
        );
    }
    /// <summary>이미 저장된 이력 레코드를 수령 완료로 갱신합니다.</summary>
    private void UpdateMailHistory(MailData mail, GameDataRestoreQuery expectedQuery = null)
    {
#if PANDA_QA_PLAYER
        throw new InvalidOperationException("Online service access is unavailable in the QA Player.");
#else

        RequireNotQaPlayerMailbox();
        if (string.IsNullOrEmpty(mail.HistoryInDate)) return;
        Param param = CreateHistoryParam(mail);
        WriteOwner.ProcessBackendAPI(
            "우편 이력 갱신",
            callback => SendHistoryUpdate(mail.HistoryInDate,
                expectedQuery == null ? Backend.UserInDate : expectedQuery.AccountInDate, param, callback),
            bro =>
            {
                mail.SetHistoryInDate(mail.HistoryInDate); // IsFromHistory = true 갱신
                Debug.Log($"[MailManager] 우편 이력 갱신 완료: {mail.Title}");
            },
            state => Debug.LogWarning($"[MailManager] 우편 이력 갱신 실패: {state}"),
            maxRetries: 1,
            usePopup: false,
            isCurrent: expectedQuery == null ? (Func<bool>)null : () => IsReceiveCurrent(expectedQuery)
        );
    
#endif
}

    /// <summary>UPost 메일을 수령 전에 이력에 미리 등록합니다 (수령 없이 만료 시에도 내역 보존).</summary>
    private void SaveMailRecordToHistory(MailData mail)
    {
        if (!IsReceiveCurrent(mail.SourceQuery)) return;
        if (!string.IsNullOrEmpty(mail.HistoryInDate)) return; // 이미 저장됨
        if (!TryBeginHistoryInsert(mail, mail.SourceQuery)) return;
        bool alreadyReceived = mail.IsReceived;
        Param param = CreateHistoryParam(mail);
        WriteOwner.ProcessBackendAPI(
            "우편 이력 사전 저장",
            callback => SendHistoryInsert(param, callback),
            bro =>
            {
                string histInDate = bro.GetInDate();
                if (string.IsNullOrEmpty(histInDate))
                {
                    Debug.LogWarning("[MailManager] 우편 이력 삽입 응답에 이력 ID가 없습니다. 서버 상태를 확인해야 합니다.");
                    return;
                }
                mail.LinkHistoryRecord(histInDate); // IsFromHistory는 변경하지 않음
                var matching = MatchingCurrentMails(mail).ToArray();
                bool received = mail.IsReceived || matching.Any(item => item.IsReceived);
                var entry = _receiveOperation?.GetKnownEntry(mail.PostType, mail.InDate, mail.SourceQuery.AccountInDate);
                if (entry != null && IsReceiveCurrent(entry.Target.SourceQuery)
                    && entry.Status == MailReceiveEntryStatus.AppliedInMemory) received = true;
                foreach (var item in matching)
                {
                    item.LinkHistoryRecord(histInDate);
                    if (received) item.SetReceived();
                }
                if (received) mail.SetReceived();
                if (!alreadyReceived && received)
                    UpdateMailHistory(matching.FirstOrDefault() ?? mail, mail.SourceQuery);
                Debug.Log($"[MailManager] 우편 이력 사전 저장 완료: {mail.Title}");
            },
            state => Debug.LogWarning($"[MailManager] 우편 이력 사전 저장 결과: {state}"),
            maxRetries: 1,
            usePopup: false,
            isCurrent: () => IsReceiveCurrent(mail.SourceQuery),
            retryPolicy: BackendRetryPolicy.SingleWrite
        );
    }

    /// <summary>MailHistory에 없는 UPost 메일을 일괄 저장합니다.</summary>
    private void SaveNewMailsToHistory()
    {
        foreach (var mail in _mailList)
        {
            if (!mail.IsFromHistory && !_historyOrigInDates.Contains(mail.InDate))
                SaveMailRecordToHistory(mail);
        }
    }

    /// <summary>isHidden으로 마킹된 UPost 메일을 _mailList에서 제거합니다.</summary>
    private void RemoveHiddenMailsFromList()
    {
        _mailList.RemoveAll(m => !m.IsFromHistory && _hiddenOrigInDates.Contains(m.InDate));
    }
    private void LoadByTypeAsync(PostType postType, GameDataRestoreQuery query, Func<bool> current, Action onSuccess, Action onFail)
    {
        WriteOwner.ProcessBackendAPI(
            $"{postType} ?고렪 紐⑸줉 議고쉶",
            callback => {
                bool replied = false;
                SendPostList(postType, bro => {
                    if (replied) return;
                    replied = true;
                    callback(bro);
                });
            },
            bro =>
            {
                ParseMailList(postType, bro, query);
                onSuccess?.Invoke();
            },
            state =>
            {
                Debug.LogError($"[MailManager] {postType} ?고렪 紐⑸줉 議고쉶 ?ㅽ뙣: {state}");
                onFail?.Invoke();
            },
            maxRetries: 2,
            usePopup: false,
            isCurrent: current
        );
    }

    private void ParseMailList(PostType postType, BackendReturnObject bro, GameDataRestoreQuery query)
    {
        try
        {
            JObject raw;
            using (var text = new StringReader(bro.GetReturnValue()))
            using (var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None })
                raw = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (!(raw["postList"] is JArray rows)) throw new FormatException("postList is not an array.");
            JsonData json = JsonMapper.ToObject(rows.ToString(Formatting.None));
            for (int i = 0; i < json.Count; i++)
            {
                MailData mail = new MailData(postType, json[i], query);
                if (!string.IsNullOrEmpty(mail.InDate))
                {
                    RestoreAppliedReceipt(mail);
                    _mailList.Add(mail);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[MailManager] {postType} ?고렪 ?뚯떛 ?ㅻ쪟: {ex.Message}");
        }
    }

    #endregion

    // ?????????????????????????????????????????
    #region 硫붿씪 ?섎졊 (?④굔)

    /// <summary>?뱀젙 硫붿씪??蹂댁긽??鍮꾨룞湲곕줈 ?섎졊?⑸땲??/summary>
    public void ReceiveMailAsync(MailData mail, Action<MailData> onSuccess = null, Action onFail = null)
    {
        StartReceive(new[] { mail }, () => onSuccess?.Invoke(mail), onFail);
    }

    #endregion

    // ?????????????????????????????????????????
    #region 硫붿씪 ?꾩껜 ?섎졊

    /// <summary>愿由ъ옄 ?고렪 ?꾩껜瑜?鍮꾨룞湲곕줈 ?섎졊?⑸땲??/summary>
    public void ReceiveAllMailAsync(Action onSuccess = null, Action onFail = null)
    {
        ReceiveAllByTypeAsync(PostType.Admin, onSuccess, onFail);
    }

    /// <summary>荑좏룿 ?고렪 ?꾩껜瑜?鍮꾨룞湲곕줈 ?섎졊?⑸땲??/summary>
    public void ReceiveAllCouponMailAsync(Action onSuccess = null, Action onFail = null)
    {
        ReceiveAllByTypeAsync(PostType.Coupon, onSuccess, onFail);
    }

    private void ReceiveAllByTypeAsync(PostType postType, Action onSuccess, Action onFail)
    {
        var query = ReadReceiveQuery();
        StartReceive(_mailList.Where(mail => mail.PostType == postType && !mail.IsReceived && !IsReceiveExpired(mail)).ToArray(),
            () => { InvokeReceiveCallbacks(query, onSuccess); InvokeReceiveCallbacks(query, OnAllMailReceived); }, onFail);
    }

    public void ReceiveAllAvailableMailAsync(Action onSuccess = null, Action onFail = null)
    {
        // Freeze both post types now; one operation consumes each ID through the single-post endpoint.
        var query = ReadReceiveQuery();
        StartReceive(_mailList.Where(mail => !mail.IsReceived && !IsReceiveExpired(mail)).ToArray(),
            () => { InvokeReceiveCallbacks(query, onSuccess); InvokeReceiveCallbacks(query, OnAllMailReceived); }, onFail);
    }

    private void StartReceive(IReadOnlyList<MailData> mails, Action onSuccess, Action onFail)
    {
        if (_receiveOperation != null && !_receiveOperation.CanStart)
        { LastReceiveError = "진행 중이거나 결과 확인이 필요한 수령이 있습니다."; onFail?.Invoke(); return; }
        if (mails == null || mails.Count == 0 || mails.Any(mail => !CanReceive(mail)))
        { LastReceiveError = "우편의 계정·원본 보상·수령 상태를 확인해 주세요."; onFail?.Invoke(); return; }
        _receivingMails = Array.AsReadOnly(mails.ToArray());
        CurrentReceiveSaveRequest = null;
        _receiveSucceeded = onSuccess;
        _receiveFailed = onFail;
        _receiveNotificationSent = false;
        LastReceiveError = null;
        if (_receiveOperation == null)
            _receiveOperation = new MailReceiveOperation(_receiveEnvironment ?? new RuntimeMailEnvironment(),
                _receiveTransport ?? new RuntimeMailTransport(), OnMemoryApplied, OnReceiveChanged,
                _receiveMonotonicSeconds, _receiveWallSeconds);
        var targets = mails.Select(mail => new MailReceiveTarget(mail.PostType, mail.InDate,
            mail.RewardManifest, mail.SourceQuery)).ToArray();
        if (!_receiveOperation.TryStart(targets, out string error))
        {
            LastReceiveError = error;
            CompleteReceiveNotification(false);
        }
        else if (_receiveOperation.Status == MailReceiveStatus.Receiving) OnReceiveChanged(_receiveOperation);
    }

    private void OnMemoryApplied(MailReceiveEntry entry)
    {
        if (!IsReceiveCurrent(entry.Target.SourceQuery)) throw new InvalidOperationException("Stale mail completion.");
        MailData mail = _receivingMails.First(item => item.PostType == entry.Target.PostType && item.InDate == entry.Target.InDate);
        mail.SetReceived();
        foreach (var item in MatchingCurrentMails(mail))
        {
            if (string.IsNullOrEmpty(mail.HistoryInDate) && !string.IsNullOrEmpty(item.HistoryInDate))
                mail.LinkHistoryRecord(item.HistoryInDate);
            if (!string.IsNullOrEmpty(mail.HistoryInDate)) item.LinkHistoryRecord(mail.HistoryInDate);
            item.SetReceived();
        }
        if (_recordMemoryApplied != null) _recordMemoryApplied(mail);
        else
        {
            // Only the memory-applied state is recorded here. Neither request proves that rewards were saved.
            RecordReceivedMailHistory(mail, entry.Target.SourceQuery);
            if (!IsReceiveCurrent(entry.Target.SourceQuery)) throw new InvalidOperationException("Account changed during mail history request.");
            CurrentReceiveSaveRequest = BackendManager.Instance.RequestGameDataAutosave(); // queued behind the mail lease, never a success claim
        }
        if (!IsReceiveCurrent(entry.Target.SourceQuery)) throw new InvalidOperationException("Account changed during mail completion.");
        if (OnMailReceived != null)
            foreach (Action<MailData> handler in OnMailReceived.GetInvocationList())
                InvokeReceiveCallbacks(entry.Target.SourceQuery, () => handler(mail));
    }

    private void RecordReceivedMailHistory(MailData mail, GameDataRestoreQuery query)
    {
        var currentMail = _mailList.FirstOrDefault(item => IsSameCurrentMail(mail, item));
        if (!string.IsNullOrEmpty(mail.HistoryInDate)) UpdateMailHistory(currentMail ?? mail, query);
        else SaveMailToHistory(mail, query);
    }

    private void RestoreAppliedReceipt(MailData mail)
    {
        var entry = _receiveOperation?.GetKnownEntry(mail.PostType, mail.InDate, mail.SourceQuery.AccountInDate);
        if (entry != null && IsReceiveCurrent(entry.Target.SourceQuery)
            && entry.Status == MailReceiveEntryStatus.AppliedInMemory)
            mail.SetReceived();
    }

    private bool IsSameCurrentMail(MailData source, MailData candidate) => candidate != null
        && candidate.PostType == source.PostType && candidate.InDate == source.InDate
        && IsReceiveCurrent(source.SourceQuery) && IsReceiveCurrent(candidate.SourceQuery);

    private IEnumerable<MailData> MatchingCurrentMails(MailData source)
    {
        foreach (var item in _mailList)
            if (IsSameCurrentMail(source, item)) yield return item;
        if (_receivingMails == null) yield break;
        foreach (var item in _receivingMails)
            if (IsSameCurrentMail(source, item)) yield return item;
    }

    private void OnReceiveChanged(MailReceiveOperation operation)
    {
        var query = _receivingMails != null && _receivingMails.Count > 0 ? _receivingMails[0].SourceQuery : null;
        if (!IsReceiveCurrent(query)) return; // old replies must not drive a new account's UI or persistence
        LastReceiveError = operation.Error;
        InvokeReceiveCallbacks(query, OnMailListRefreshed);
        if (OnAlarmChanged != null)
            foreach (Action<bool> handler in OnAlarmChanged.GetInvocationList())
                InvokeReceiveCallbacks(query, () => handler(UnreceivedCount > 0));
        if (!IsReceiveCurrent(query)) return;
        if (operation.Status == MailReceiveStatus.MemoryApplied) CompleteReceiveNotification(true);
        else if (operation.Status == MailReceiveStatus.RejectedBeforeSend || operation.Status == MailReceiveStatus.Indeterminate
            || operation.Status == MailReceiveStatus.ConsumedPendingApplication) CompleteReceiveNotification(false);
    }

    private void CompleteReceiveNotification(bool success)
    {
        if (_receiveNotificationSent) return;
        _receiveNotificationSent = true;
        Action callback = success ? _receiveSucceeded : _receiveFailed;
        _receiveSucceeded = null;
        _receiveFailed = null;
        var query = _receivingMails != null && _receivingMails.Count > 0 ? _receivingMails[0].SourceQuery : null;
        InvokeReceiveCallbacks(query, callback);
    }

    private void InvokeReceiveCallbacks(GameDataRestoreQuery query, Action callbacks)
    {
        if (callbacks == null) return;
        foreach (Action callback in callbacks.GetInvocationList())
        {
            if (!IsReceiveCurrent(query)) return;
            // UI observers cannot undo an applied reward or strand the remaining completion callbacks.
            try { callback(); }
            catch (Exception ex) { Debug.LogWarning("[MailManager] Receipt observer failed: " + ex.GetType().Name); }
        }
    }

    #endregion

    // ?????????????????????????????????????????
    #region 硫붿씪 ??젣
    /// <summary>메일을 UI 목록에서 제거하고 서버 이력에 isHidden=1로 저장합니다.</summary>
    public void DeleteMailAsync(MailData mail, Action onSuccess = null, Action onFail = null)
    {
        if (mail == null)
        {
            onFail?.Invoke();
            return;
        }

        mail.SetHidden();
        _mailList.Remove(mail);
        onSuccess?.Invoke();
        InvokeRefreshed();
        Debug.Log($"[MailManager] 메일 UI 목록에서 제거 (서버 보존): {mail.Title}");

        // MailHistory에 isHidden=1 저장 (재로드 시에도 표시 안 되도록)
        if (!string.IsNullOrEmpty(mail.HistoryInDate))
            UpdateMailHistory(mail);
        else
            Debug.LogWarning($"[MailManager] HistoryInDate 없음 - 재로드 시 재등장 가능: {mail.Title}");
    }


    /// <summary>만료일이 지난 MailHistory 레코드를 서버에서 삭제합니다.</summary>
    private void DeleteHistoryRecord(string histInDate)
    {
#if PANDA_QA_PLAYER
        throw new InvalidOperationException("Online service access is unavailable in the QA Player.");
#else

        RequireNotQaPlayerMailbox();
        BackendManager.Instance.ProcessBackendAPI(
            "만료 이력 서버 삭제",
            callback =>
            {
#if UNITY_EDITOR
                CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Mail.History.Delete");
#endif
                Backend.GameData.DeleteV2(HISTORY_TABLE, histInDate, Backend.UserInDate, bro => callback(bro));
            },
            bro => Debug.Log($"[MailManager] 만료 이력 삭제 완료: {histInDate}"),
            state => Debug.LogWarning($"[MailManager] 만료 이력 삭제 실패: {state}"),
            maxRetries: 1,
            usePopup: false
        );
    
#endif
}

    public void DeleteAllReadMailAsync(Action onSuccess = null)
    {
        List<MailData> readMails = new List<MailData>();
        foreach (var mail in _mailList)
            if (mail.IsReceived) readMails.Add(mail);

        if (readMails.Count == 0)
        {
            onSuccess?.Invoke();
            return;
        }

        int remaining = readMails.Count;
        foreach (var mail in readMails)
        {
            DeleteMailAsync(mail, onSuccess: () =>
            {
                remaining--;
                if (remaining <= 0) onSuccess?.Invoke();
            });
        }
    }

    #endregion

    // ?????????????????????????????????????????
    #region 蹂댁긽 ?고렪 諛쒖넚 (?먯떊?먭쾶)

    /// <summary>
    /// MailRewardConfig 湲곕컲?쇰줈 ?먯떊?먭쾶 蹂댁긽 ?고렪??諛쒖넚?⑸땲??
    /// ?? ?쒗넗由ъ뼹 ?대━?? ?낆쟻 ?ъ꽦, ?대깽??蹂댁긽 ??
    /// </summary>
    /// <param name="onIndeterminate">서버 발송 여부를 확인하지 못한 경우의 콜백</param>
    public void SendRewardMailToSelfAsync(MailRewardConfig config, Action onSuccess = null, Action onFail = null,
        Action onIndeterminate = null)
    {
        if (config == null)
        {
            Debug.LogError("[MailManager] SendRewardMailToSelfAsync: config媛 null?낅땲??");
            onFail?.Invoke();
            return;
        }

        if (string.IsNullOrEmpty(config.TableName) ||
            string.IsNullOrEmpty(config.Column) ||
            string.IsNullOrEmpty(config.RowInDate))
        {
            Debug.LogError($"[MailManager] SendRewardMailToSelfAsync: config({config.name}) ?꾨뱶媛 鍮꾩뼱?덉뒿?덈떎.");
            onFail?.Invoke();
            return;
        }

        PostItem postItem = new PostItem
        {
            TableName  = config.TableName,
            Column     = config.Column,
            RowInDate  = config.RowInDate
        };

        var query = ReadReceiveQuery();
        if (!IsReceiveCurrent(query))
        {
            Debug.LogWarning("[MailManager] 보상 우편 발송 전 계정 세션을 확인할 수 없습니다.");
            onFail?.Invoke();
            return;
        }
        string receiverInDate = query.AccountInDate;
        bool outcomeNotified = false;

        WriteOwner.ProcessBackendAPI(
            $"蹂댁긽 ?고렪 諛쒖넚: {config.Description}",
            callback => SendRewardPost(receiverInDate, postItem, callback),
            bro =>
            {
                if (outcomeNotified) return;
                outcomeNotified = true;
                onSuccess?.Invoke();
                Debug.Log($"[MailManager] 蹂댁긽 ?고렪 諛쒖넚 ?꾨즺: {config.Description}");
            },
            state =>
            {
                if (outcomeNotified) return;
                outcomeNotified = true;
                if (state == BackendState.Indeterminate)
                {
                    Debug.LogWarning($"[MailManager] 보상 우편 발송 결과 미확정: {config.Description}");
                    onIndeterminate?.Invoke();
                }
                else
                {
                    Debug.LogError($"[MailManager] 보상 우편 발송 실패: {config.Description} / {state}");
                    onFail?.Invoke();
                }
            },
            maxRetries: 2,
            usePopup: false,
            isCurrent: () => IsReceiveCurrent(query),
            retryPolicy: BackendRetryPolicy.SingleWrite
        );
    }

    /// <summary>
    /// ?щ윭 蹂댁긽???쒖감?곸쑝濡??먯떊?먭쾶 諛쒖넚?⑸땲??
    /// 紐⑤몢 ?깃났?댁빞 onSuccess媛 ?몄텧?⑸땲??
    /// </summary>
    /// <param name="onIndeterminate">한 건 이상 서버 발송 여부가 미확정인 경우의 콜백</param>
    public void SendRewardMailsToSelfAsync(MailRewardConfig[] configs, Action onSuccess = null, Action onFail = null,
        Action onIndeterminate = null)
    {
        if (configs == null || configs.Length == 0)
        {
            onFail?.Invoke();
            return;
        }

        int remaining = configs.Length;
        bool anyFailed = false;
        bool anyIndeterminate = false;

        foreach (var config in configs)
        {
            SendRewardMailToSelfAsync(
                config,
                onSuccess: () =>
                {
                    remaining--;
                    if (remaining <= 0)
                    {
                        if (anyIndeterminate) onIndeterminate?.Invoke();
                        else if (anyFailed) onFail?.Invoke();
                        else onSuccess?.Invoke();
                    }
                },
                onFail: () =>
                {
                    anyFailed = true;
                    remaining--;
                    if (remaining <= 0)
                    {
                        if (anyIndeterminate) onIndeterminate?.Invoke();
                        else onFail?.Invoke();
                    }
                },
                onIndeterminate: () =>
                {
                    anyIndeterminate = true;
                    remaining--;
                    if (remaining <= 0) onIndeterminate?.Invoke();
                }
            );
        }
    }

    #endregion

    // ?????????????????????????????????????????
    #region 蹂댁긽 吏湲?

    private sealed class RuntimeMailTransport : IMailReceiveTransport
    {
        public void ReceiveOnce(MailReceiveTarget target, Action<MailReceiveResponse> onResponse)
        {
#if PANDA_QA_PLAYER
        throw new InvalidOperationException("Online service access is unavailable in the QA Player.");
#else

            RequireNotQaPlayerMailbox();
            // No ProcessBackendAPI, popup or application retry around a consuming request.
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Mail.Post.Receive");
#endif
            Backend.UPost.ReceivePostItem(target.PostType, target.InDate, response =>
            {
                MailReceiveResponse copied;
                try { copied = new MailReceiveResponse(response != null && response.IsSuccess(), response?.GetReturnValue(),
                    response == null ? "우편 응답 없음" : null); }
                catch (Exception ex) { copied = new MailReceiveResponse(false, null, ex.GetType().Name); }
                onResponse(copied);
            });
        
#endif
}
    }

    private enum RewardKind { Gold, Dia, GachaItem, CustomerSkin, StaffSkin, Staff, Furniture, Kitchen, Recipe }
    private sealed class ResolvedReward
    {
        public RewardKind Kind;
        public object Data;
    }

    private static bool HasStageApplicationEvidence(StaffStageMigrationCollection source,
        StaffStageApplicationResult application, StaffStageMigrationCollection current,
        GameDataRestoreQuery query, EStage stage, object stageOwner, StaffStageRuntimeSnapshot now)
    {
        return source != null && ReferenceEquals(current, source)
            && ReferenceEquals(current.Query, query) && current.RefreshValidity()
            && application != null && application.Stage == stage
            && application.Status == StaffStageApplicationStatus.Succeeded
            && application.Snapshot != null && !application.Snapshot.IsApplying
            && ReferenceEquals(application.Snapshot.OwnerToken, stageOwner)
            && current.Applications.Any(item => ReferenceEquals(item, application))
            && now != null && !now.IsApplying && ReferenceEquals(now.OwnerToken, stageOwner);
    }

    private sealed class RuntimeMailEnvironment : IMailReceiveEnvironment
    {
        private GameDataMailSaveLease _lease;
        private EStage _stage;
        private object _stageOwner;
        private StaffStageMigrationCollection _sourceStageCollection;
        private StaffStageApplicationResult _sourceStageApplication;
        private bool _requiresStageApplication;
        private readonly Dictionary<string, ResolvedReward> _resolved = new Dictionary<string, ResolvedReward>(StringComparer.Ordinal);

        public bool TryAcquire(out IMailReceiveProtection protection, out string error)
        {
            protection = null;
            if (!BackendManager.Instance.TryAcquireMailSaveLease(out _lease, out error)) return false;
            bool accepted = false;
            try
            {
                _stage = UserInfo.CurrentStage;
                _requiresStageApplication = false;
                _sourceStageCollection = BackendManager.Instance.StageMigrationCollection;
                _sourceStageApplication = _sourceStageCollection?.Applications.FirstOrDefault(item => item.Stage == _stage);
                StaffStageRuntimeSnapshot snapshot = UserInfo.CaptureStageStaffRuntimeSnapshot(_stage);
                if (snapshot == null || snapshot.IsApplying)
                { error = "원래 Stage 직원 상태가 준비되지 않았습니다."; return false; }
                _stageOwner = snapshot.OwnerToken;
                if (!IsCurrent()) { error = "보호 확보 중 계정 또는 Stage가 변경되었습니다."; return false; }
                protection = _lease;
                accepted = true;
                return true;
            }
            catch (Exception ex) { error = "원래 Stage 확인 실패: " + ex.GetType().Name; return false; }
            finally { if (!accepted) _lease.TryCancelBeforeRequest(); }
        }

        private bool IsCurrent()
        {
            try
            {
                if (_lease == null || !_lease.IsCurrent) return false;
                StaffStageRuntimeSnapshot snapshot = UserInfo.CaptureStageStaffRuntimeSnapshot(_stage);
                if (snapshot == null || snapshot.IsApplying || !ReferenceEquals(_stageOwner, snapshot.OwnerToken)) return false;
                return !_requiresStageApplication || HasCurrentStageApplication();
            }
            catch { return false; }
        }

        private bool HasCurrentStageApplication()
        {
            StaffStageMigrationCollection current = BackendManager.Instance.StageMigrationCollection;
            // A new collection in the same GameData query must not inherit the old round's application proof.
            StaffStageRuntimeSnapshot now = UserInfo.CaptureStageStaffRuntimeSnapshot(_stage);
            return HasStageApplicationEvidence(_sourceStageCollection, _sourceStageApplication, current,
                    _lease.Query, _stage, _stageOwner, now)
                && _lease.IsCurrent && ReferenceEquals(BackendManager.Instance.StageMigrationCollection, current);
        }

        public bool TryValidate(IReadOnlyList<MailRewardItem> rewards, out string error)
        {
            error = null;
            try
            {
                if (!IsCurrent() || rewards == null) { error = "계정 또는 원래 Stage가 변경되었습니다."; return false; }
                long gold = 0, dia = 0, pandaTokens = 0;
                var itemCounts = new Dictionary<string, long>(StringComparer.Ordinal);
                var staffSkins = new HashSet<string>(StringComparer.Ordinal);
                IReadOnlyList<StaffData> staffCatalog = null;
                foreach (MailRewardItem reward in rewards)
                {
                    if (reward == null || string.IsNullOrWhiteSpace(reward.Id) || reward.Count <= 0 ||
                        !TryResolve(reward.Id, out ResolvedReward resolved))
                    { error = "확인할 수 없는 우편 보상입니다."; return false; }
                    _resolved[reward.Id] = resolved;
                    if (resolved.Kind == RewardKind.Furniture || resolved.Kind == RewardKind.Kitchen
                        || (resolved.Kind == RewardKind.Staff && BackendManager.Instance.StaffRuntime.Mode == StaffAccountRuntimeMode.Legacy))
                    {
                        _requiresStageApplication = true;
                        if (!HasCurrentStageApplication())
                        { error = "원래 Stage의 해당 조회 세대에서 성공한 복원 기록이 없습니다."; return false; }
                    }
                    switch (resolved.Kind)
                    {
                        case RewardKind.Gold: gold = checked(gold + reward.Count); break;
                        case RewardKind.Dia: dia = checked(dia + reward.Count); break;
                        case RewardKind.GachaItem:
                            itemCounts.TryGetValue(reward.Id, out long count);
                            itemCounts[reward.Id] = checked(count + reward.Count);
                            break;
                        case RewardKind.StaffSkin:
                            if (UserInfo.IsGiveStaffSkin(reward.Id) || !staffSkins.Add(reward.Id))
                                pandaTokens = checked(pandaTokens + ((StaffSkinData)resolved.Data).DuplicationToken);
                            break;
                        case RewardKind.Staff:
                            if (!BackendManager.Instance.StaffRuntime.CanMutate)
                            { error = "직원 보상을 반영할 현재 계정 상태가 아닙니다."; return false; }
                            if (staffCatalog == null)
                            {
                                staffCatalog = Resources.LoadAll<StaffData>("StaffData");
                                if (GameDataRestoreContext.TryBuildStaffMaximums(() => staffCatalog, out _, out _) != GameDataRestoreStatus.Ready)
                                { error = "현재 직원 등록 목록을 검증할 수 없습니다."; return false; }
                            }
                            if (!ReferenceEquals(staffCatalog.FirstOrDefault(staff => staff.Id == reward.Id), resolved.Data))
                            { error = "직원 표시 자료와 실제 등록 자료가 일치하지 않습니다."; return false; }
                            break;
                    }
                }
                checked
                {
                    long afterGold = UserInfo.Money + gold;
                    long afterTotal = UserInfo.TotalAddMoney + gold;
                    long afterDaily = UserInfo.DailyAddMoney + gold;
                    long afterWeekly = UserInfo.WeeklyAddMoney + gold;
                    if (UserInfo.Money < 0 || UserInfo.Dia < 0 ||
                        UserInfo.Dia + dia > int.MaxValue || pandaTokens < 0)
                    { error = "재화 범위를 초과하거나 현재 잔액이 잘못되었습니다."; return false; }
                    if (pandaTokens > 0 && !UserInfo.CanChangePandaTokens(pandaTokens, out error)) return false;
                    foreach (var item in itemCounts)
                    {
                        int before = UserInfo.GetGiveItemCount((GachaItemData)_resolved[item.Key].Data);
                        if (before < 0 || before + item.Value > int.MaxValue)
                        { error = "가챠 아이템 보유 수량 범위를 초과합니다."; return false; }
                    }
                }
                return IsCurrent();
            }
            catch (Exception ex) { error = "우편 전체 보상 사전 확인 실패: " + ex.GetType().Name; return false; }
        }

        private static bool TryResolve(string id, out ResolvedReward result)
        {
            result = null;
            if (id == "골드" || id == "Gold") result = new ResolvedReward { Kind = RewardKind.Gold };
            else if (id == "다이아" || id == "Dia") result = new ResolvedReward { Kind = RewardKind.Dia };
            else if (ItemManager.Instance.IsGachaItem(id))
                result = new ResolvedReward { Kind = RewardKind.GachaItem, Data = ItemManager.Instance.GetGachaItemData(id) };
            else if (id.StartsWith("SKIN_CUSTOMER", StringComparison.OrdinalIgnoreCase))
                result = new ResolvedReward { Kind = RewardKind.CustomerSkin, Data = SkinDataManager.Instance.GetCustomerSkinData(id) };
            else if (id.StartsWith("SKIN_STAFF", StringComparison.OrdinalIgnoreCase))
                result = new ResolvedReward { Kind = RewardKind.StaffSkin, Data = SkinDataManager.Instance.GetStaffSkinData(id) };
            else if (id.StartsWith("STAFF", StringComparison.OrdinalIgnoreCase))
                result = new ResolvedReward { Kind = RewardKind.Staff, Data = StaffDataManager.Instance.GetStaffData(id) };
            else
            {
                try { result = new ResolvedReward { Kind = RewardKind.Furniture, Data = FurnitureDataManager.Instance.GetFurnitureData(id) }; } catch { }
                if (result?.Data == null)
                    try { result = new ResolvedReward { Kind = RewardKind.Kitchen, Data = KitchenUtensilDataManager.Instance.GetKitchenUtensilData(id) }; } catch { }
                if (result?.Data == null)
                    try { result = new ResolvedReward { Kind = RewardKind.Recipe, Data = FoodDataManager.Instance.GetFoodData(id) }; } catch { }
            }
            return result != null && (result.Kind == RewardKind.Gold || result.Kind == RewardKind.Dia || result.Data != null);
        }

        public MailRewardApplyResult Apply(MailRewardItem reward)
        {
            if (!TryValidate(new[] { reward }, out string error) || !_resolved.TryGetValue(reward.Id, out ResolvedReward resolved))
                return MailRewardApplyResult.Rejected(error ?? "지급 전 원래 계정·Stage·보상 확인에 실패했습니다.");
            switch (resolved.Kind)
            {
                case RewardKind.Gold:
                    long gold = UserInfo.Money;
                    return ApplyOnce(reward, () => UserInfo.AddMoney(reward.Count),
                        () => UserInfo.Money == checked(gold + reward.Count));
                case RewardKind.Dia:
                    int dia = UserInfo.Dia;
                    return ApplyOnce(reward, () => UserInfo.AddDia(reward.Count),
                        () => UserInfo.Dia == checked(dia + reward.Count));
                case RewardKind.Staff:
                    bool accepted = false;
                    bool ownedBefore = UserInfo.IsGiveStaff(_stage, reward.Id);
                    return ApplyOnce(reward, () => accepted = UserInfo.GiveStaff(_stage, (StaffData)resolved.Data),
                        () => UserInfo.IsGiveStaff(_stage, reward.Id) && (accepted || !ownedBefore), () => !accepted);
                case RewardKind.CustomerSkin:
                    return ApplyOnce(reward, () => UserInfo.GiveCustomerSkin((CustomerSkinData)resolved.Data),
                        () => UserInfo.IsGiveCustomerSkin(reward.Id));
                case RewardKind.StaffSkin:
                    bool duplicate = UserInfo.IsGiveStaffSkin(reward.Id);
                    long? tokens = UserInfo.PandaTokens;
                    var skin = (StaffSkinData)resolved.Data;
                    return ApplyOnce(reward, () => UserInfo.GiveStaffSkin(skin),
                        () => duplicate ? tokens.HasValue && UserInfo.PandaTokens == checked(tokens.Value + skin.DuplicationToken) : UserInfo.IsGiveStaffSkin(reward.Id));
                case RewardKind.Furniture:
                    return ApplyOnce(reward, () => UserInfo.GiveFurniture(_stage, (FurnitureData)resolved.Data),
                        () => UserInfo.IsGiveFurniture(_stage, reward.Id));
                case RewardKind.Kitchen:
                    return ApplyOnce(reward, () => UserInfo.GiveKitchenUtensil(_stage, (KitchenUtensilData)resolved.Data),
                        () => UserInfo.IsGiveKitchenUtensil(_stage, reward.Id));
                case RewardKind.GachaItem:
                case RewardKind.Recipe:
                    return ApplyRepeated(reward, resolved);
                default: return MailRewardApplyResult.Rejected("지원하지 않는 보상입니다.");
            }
        }

        private MailRewardApplyResult ApplyOnce(MailRewardItem reward, Action apply, Func<bool> observed, Func<bool> rejected = null)
        {
            bool threw = false;
            try { apply(); } catch { threw = true; }
            if (!IsCurrent()) return MailRewardApplyResult.Unknown(0, "항목 처리 중 원래 계정·Stage가 변경되었습니다.");
            try
            {
                if (observed()) return threw ? MailRewardApplyResult.Partial(reward.Count, "보상은 반영되었으나 알림 예외가 발생했습니다.")
                    : MailRewardApplyResult.Applied(reward.Count);
                if (!threw && rejected != null && rejected()) return MailRewardApplyResult.Rejected("직원 지급이 거절되었습니다.");
            }
            catch { }
            return MailRewardApplyResult.Unknown(0, "보상 변경 결과를 확정할 수 없습니다. 전체 보상을 다시 지급하지 않습니다.");
        }

        private MailRewardApplyResult ApplyRepeated(MailRewardItem reward, ResolvedReward resolved)
        {
            int done = 0;
            for (; done < reward.Count; done++)
            {
                if (!IsCurrent()) return MailRewardApplyResult.Partial(done, "반복 지급 중 원래 계정·Stage가 변경되었습니다.");
                bool accepted = true;
                int before = resolved.Kind == RewardKind.GachaItem ? UserInfo.GetGiveItemCount((GachaItemData)resolved.Data) : 0;
                bool threw = false;
                try
                {
                    if (resolved.Kind == RewardKind.GachaItem) accepted = UserInfo.GiveGachaItem((GachaItemData)resolved.Data);
                    else UserInfo.GiveRecipe((FoodData)resolved.Data);
                }
                catch { threw = true; }
                if (!IsCurrent()) return MailRewardApplyResult.Unknown(done, "반복 지급 결과의 계정이 변경되었습니다.");
                bool applied;
                try { applied = resolved.Kind == RewardKind.GachaItem
                    ? UserInfo.GetGiveItemCount((GachaItemData)resolved.Data) == checked(before + 1)
                    : UserInfo.IsGiveRecipe(reward.Id); }
                catch { return MailRewardApplyResult.Unknown(done, "반복 보상 적용 후 상태를 읽을 수 없습니다."); }
                if (applied)
                {
                    if (threw) return MailRewardApplyResult.Partial(done + 1, "반복 보상 반영 후 알림 예외가 발생했습니다.");
                    continue;
                }
                return !threw && !accepted ? MailRewardApplyResult.Partial(done, "반복 보상 지급이 거절되었습니다.")
                    : MailRewardApplyResult.Unknown(done, "반복 보상 일부 결과를 확인할 수 없습니다.");
            }
            return MailRewardApplyResult.Applied(done);
        }
    }

    #endregion
}

#else
using BackEnd;
using LitJson;
using Muks.BackEnd;
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>?ㅻ걹 ?고렪(硫붿씪?? ?쒖뒪?쒖쓣 愿由ы븯???깃???留ㅻ땲?</summary>
public class MailManager : MonoBehaviour
{
    public static MailManager Instance
    {
        get
        {
            if (_instance == null)
            {
                GameObject obj = new GameObject("MailManager");
                _instance = obj.AddComponent<MailManager>();
                DontDestroyOnLoad(obj);
            }
            return _instance;
        }
    }

    private static MailManager _instance;

    /// <summary>硫붿씪 紐⑸줉??媛깆떊?????몄텧?⑸땲??/summary>
    public event Action OnMailListRefreshed;
    public event Action OnMailListLoadCompleted;
    public bool IsMailListLoading { get; private set; }

    /// <summary>誘몄닔??硫붿씪 議댁옱 ?щ?媛 諛붾????몄텧?⑸땲??(true = ?뚮엺 ?덉쓬)</summary>
    public event Action<bool> OnAlarmChanged;

    /// <summary>硫붿씪 ??嫄??섎졊 ?꾨즺 ???몄텧?⑸땲??/summary>
    public event Action<MailData> OnMailReceived;

    /// <summary>?꾩껜 硫붿씪 ?섎졊 ?꾨즺 ???몄텧?⑸땲??/summary>
    public event Action OnAllMailReceived;

    private const string HISTORY_TABLE = "MailHistory";

    private List<MailData> _mailList = new List<MailData>();
    public IReadOnlyList<MailData> MailList => _mailList;
    private MailReceiveOperation _receiveOperation;
    private IMailReceiveEnvironment _receiveEnvironment;
    private IMailReceiveTransport _receiveTransport;
    private Func<GameDataRestoreQuery> _readReceiveQuery;
    private Func<GameDataRestoreQuery, bool> _isReceiveQueryCurrent;
    private Func<MailData, bool> _isReceiveExpired;
    private Action<MailData> _recordMemoryApplied;
    private IReadOnlyList<MailData> _receivingMails;
    private Action _receiveSucceeded;
    private Action _receiveFailed;
    private bool _receiveNotificationSent;
    private bool _destroyed;
    private Func<double> _receiveMonotonicSeconds, _receiveWallSeconds;
    private int _mailListLoadSerial;
    public MailReceiveOperation CurrentReceiveOperation => _receiveOperation;
    public GameDataSaveRequest CurrentReceiveSaveRequest { get; private set; }
    public string LastReceiveError { get; private set; }

    // The operation outlives all mailbox windows. This boundary also permits account-free EditMode fakes.
    public void ConfigureReceiveBoundary(IMailReceiveEnvironment environment, IMailReceiveTransport transport,
        Func<GameDataRestoreQuery> readQuery, Func<GameDataRestoreQuery, bool> isCurrent,
        Func<MailData, bool> isExpired, Action<MailData> recordMemoryApplied,
        Func<double> monotonicSeconds = null, Func<double> wallSeconds = null)
    {
        if (_receiveOperation != null) throw new InvalidOperationException("An existing mail operation cannot be reset.");
        _receiveEnvironment = environment ?? throw new ArgumentNullException(nameof(environment));
        _receiveTransport = transport ?? throw new ArgumentNullException(nameof(transport));
        _readReceiveQuery = readQuery ?? throw new ArgumentNullException(nameof(readQuery));
        _isReceiveQueryCurrent = isCurrent ?? throw new ArgumentNullException(nameof(isCurrent));
        _isReceiveExpired = isExpired ?? throw new ArgumentNullException(nameof(isExpired));
        _recordMemoryApplied = recordMemoryApplied ?? throw new ArgumentNullException(nameof(recordMemoryApplied));
        if ((monotonicSeconds == null) != (wallSeconds == null)) throw new ArgumentException("Both response clocks are required.");
        _receiveMonotonicSeconds = monotonicSeconds;
        _receiveWallSeconds = wallSeconds;
    }

    // Same 30-second SDK response threshold as ordinary GameData/Stage writes; this is not failure proof.
    private const double MailResponseTimeoutSeconds = 30;

    // DontDestroyOnLoad owner, independent of the mailbox UI and Time.timeScale.
    // No Update runs while suspended; on resume either elapsed monotonic or UTC time can expire the watch.
    private void Update() => PollReceiveResponseTimeout();

    private bool PollReceiveResponseTimeout()
        => !_destroyed && _receiveOperation != null && _receiveOperation.PollResponseTimeout(MailResponseTimeoutSeconds);

    private void OnDestroy()
    {
        _destroyed = true;
        _receiveOperation?.Detach();
    }

    private GameDataRestoreQuery ReadReceiveQuery() => _readReceiveQuery != null
        ? _readReceiveQuery() : WriteOwner.CurrentMailReceiveQuery;
    private bool IsReceiveCurrent(GameDataRestoreQuery query) => query != null &&
        !_destroyed && (_isReceiveQueryCurrent != null ? _isReceiveQueryCurrent(query) : WriteOwner.IsCurrentGameDataQuery(query));
    private bool IsReceiveExpired(MailData mail) => _isReceiveExpired != null ? _isReceiveExpired(mail) : mail.IsExpired;

    public bool CanReceive(MailData mail)
    {
        if (mail == null || mail.IsReceived || !mail.HasValidRewardManifest || IsReceiveExpired(mail)
            || (_receiveOperation != null && _receiveOperation.IsBusy) || !IsReceiveCurrent(mail.SourceQuery)) return false;
        return _receiveOperation?.GetKnownEntry(mail.PostType, mail.InDate, mail.SourceQuery.AccountInDate) == null;
    }

    public string GetReceiveStatusText(MailData mail)
        => PandaMailPresentation.Status(GetReceiveStatusSourceText(mail));

    public string GetReceiveStatusSourceText(MailData mail)
    {
        if (mail == null) return string.Empty;
        var entry = mail.SourceQuery == null ? null :
            _receiveOperation?.GetKnownEntry(mail.PostType, mail.InDate, mail.SourceQuery.AccountInDate);
        if (entry != null)
        {
            switch (entry.Status)
            {
                case MailReceiveEntryStatus.Receiving: return "수령 처리 중";
                case MailReceiveEntryStatus.Applying: return "보상 메모리 반영 중";
                case MailReceiveEntryStatus.AppliedInMemory: return "메모리 반영 완료 · 저장 확인 별도";
                case MailReceiveEntryStatus.Indeterminate: return "서버 수령 여부 확인 필요";
                case MailReceiveEntryStatus.ConsumedPendingApplication: return "수령 후 보상 반영 확인 필요";
            }
        }
        if (mail.IsReceived) return "서버 수령 기록 · 보상 저장 확인 별도";
        if (!mail.HasValidRewardManifest) return "보상 원본 확인 필요";
        if (!IsReceiveCurrent(mail.SourceQuery)) return "계정·목록 재확인 필요";
        return string.Empty;
    }

    public bool IsReceiveDisplayComplete(MailData mail)
    {
        if (mail == null) return false;
        var entry = mail.SourceQuery == null ? null :
            _receiveOperation?.GetKnownEntry(mail.PostType, mail.InDate, mail.SourceQuery.AccountInDate);
        return entry == null ? mail.IsReceived : entry.Status == MailReceiveEntryStatus.AppliedInMemory;
    }

    /// <summary>이미 MailHistory에 저장된 우편의 originalInDate 모음</summary>
    private HashSet<Tuple<PostType, string>> _historyOrigInDates = new HashSet<Tuple<PostType, string>>();
    private static readonly HashSet<Tuple<string, PostType, string>> HistoryInsertAttempts = new HashSet<Tuple<string, PostType, string>>();
    private Dictionary<Tuple<string, PostType, string, string>, HistoryUpdateState> _historyUpdates;
    private Dictionary<Tuple<string, PostType, string>, MailData> _pendingHistoryReceipts;
    private GameDataRestoreQuery _historyQuery;
    private HistoryLoadResult _historyLoadResult;

    private enum HistoryLoadResult { Pending, Success, Empty, QueryFailed, ParseFailed }

    private sealed class HistoryRow
    {
        public MailData Mail;
        public bool ServerExpired, UiExpired, ServerReceived;
    }

    private sealed class HistoryUpdateState
    {
        public bool Received, Hidden, Blocked;
        public string Confirmed;
        public HistoryUpdate Active, Pending;
    }

    private sealed class HistoryUpdate
    {
        public GameDataRestoreQuery Query;
        public string Account, Row, Fingerprint;
        public Param Values;
        public MailData Mail;
        public bool AmbiguousAttempt, Rejected, Received;
    }

#if UNITY_EDITOR
    private BackendManager _editorWriteOwner;
    private Action<Param, Action<BackendReturnObject>> _editorHistoryInsert;
    private Action<string, PostItem, Action<BackendReturnObject>> _editorRewardSend;
    private Action<PostType, Action<BackendReturnObject>> _editorPostList;
    private Action<Where, int, string, Action<BackendReturnObject>> _editorHistoryGet;
    private Action<string> _editorHistoryDelete;
    private Action<string, string, Param, Action<BackendReturnObject>> _editorHistoryUpdate;
    private Func<DateTime> _editorHistoryTime;
    private void RequireHistoryFake(string name)
    {
        if (!ReferenceEquals(_editorWriteOwner, null) || _readReceiveQuery != null)
            throw new BackendManager.MissingTransportException(name);
    }
#endif
    private BackendManager WriteOwner
    {
        get
        {
#if UNITY_EDITOR
            if (!ReferenceEquals(_editorWriteOwner, null)) return _editorWriteOwner;
            RequireHistoryFake(nameof(_editorWriteOwner));
#endif
            return BackendManager.Instance;
        }
    }

    private void SendHistoryInsert(Param param, Action<BackendReturnObject> callback)
    {
#if UNITY_EDITOR
        if (_editorHistoryInsert != null) { _editorHistoryInsert(param, callback); return; }
        RequireHistoryFake(nameof(_editorHistoryInsert));
        CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Mail.History.Insert");
#endif
        Backend.GameData.Insert(HISTORY_TABLE, param, bro => callback(bro));
    }

    private Param CreateHistoryParam(MailData mail)
    {
#if UNITY_EDITOR
        if (_editorHistoryTime != null) return mail.ToHistoryParam(_editorHistoryTime);
        RequireHistoryFake(nameof(_editorHistoryTime));
#endif
        return mail.ToHistoryParam();
    }

    private DateTime HistoryTime()
    {
#if UNITY_EDITOR
        if (_editorHistoryTime != null) return _editorHistoryTime();
        RequireHistoryFake(nameof(_editorHistoryTime));
#endif
        return UserInfo.GetKoreanTime();
    }

    private void SendHistoryUpdate(string row, string account, Param param, Action<BackendReturnObject> callback)
    {
#if UNITY_EDITOR
        if (_editorHistoryUpdate != null) { _editorHistoryUpdate(row, account, param, callback); return; }
        RequireHistoryFake(nameof(_editorHistoryUpdate));
        CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Mail.History.Update");
#endif
        Backend.GameData.UpdateV2(HISTORY_TABLE, row, account, param, bro => callback(bro));
    }

    private void SendHistoryGet(Where where, string firstKey, Action<BackendReturnObject> callback)
    {
#if UNITY_EDITOR
        if (_editorHistoryGet != null) { _editorHistoryGet(where, 100, firstKey, callback); return; }
        RequireHistoryFake(nameof(_editorHistoryGet));
        CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Mail.History.Get");
#endif
        Backend.GameData.Get(HISTORY_TABLE, where, 100, firstKey, bro => callback(bro));
    }

    private void SendPostList(PostType type, Action<BackendReturnObject> callback)
    {
#if UNITY_EDITOR
        if (_editorPostList != null) { _editorPostList(type, callback); return; }
        RequireHistoryFake(nameof(_editorPostList));
        CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Mail.Post.List");
#endif
        Backend.UPost.GetPostList(type, 100, bro => callback(bro));
    }

    private void SendRewardPost(string receiver, PostItem item, Action<BackendReturnObject> callback)
    {
#if UNITY_EDITOR
        if (_editorRewardSend != null) { _editorRewardSend(receiver, item, callback); return; }
        RequireHistoryFake(nameof(_editorRewardSend));
        CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Mail.Post.Send");
#endif
        Backend.UPost.SendUserPost(receiver, item, bro => callback(bro));
    }

    private bool CanInsertHistory(MailData mail, GameDataRestoreQuery query)
    {
        if (!IsReceiveCurrent(query) || !ReferenceEquals(_historyQuery, query)
            || (_historyLoadResult != HistoryLoadResult.Success && _historyLoadResult != HistoryLoadResult.Empty)
            || string.IsNullOrEmpty(mail.InDate)
            || _historyOrigInDates.Contains(Tuple.Create(mail.PostType, mail.InDate))) return false;
        return !HistoryInsertAttempts.Contains(Tuple.Create(query.AccountInDate, mail.PostType, mail.InDate));
    }

    private void BeginHistoryInsert(MailData mail, GameDataRestoreQuery query, Param values, Action<BackendReturnObject> callback)
    {
        // Claim only inside the transport delegate, after login/save/session admission.
        if (!HistoryInsertAttempts.Add(Tuple.Create(query.AccountInDate, mail.PostType, mail.InDate)))
        {
            Debug.LogWarning("[MailManager] 이전 이력 삽입 결과 확인 필요");
            callback(null);
            return;
        }
        SendHistoryInsert(values, callback);
    }

    /// <summary>사용자가 삭제(숨김) 처리한 우편의 originalInDate 모음</summary>
    private HashSet<Tuple<PostType, string>> _hiddenOrigInDates = new HashSet<Tuple<PostType, string>>();

    /// <summary>愿由ъ옄 ?고렪 以??섎졊 媛?ν븳(誘몄닔?뮤룸?留뚮즺) 媛쒖닔</summary>
    public int UnreceivedCount
    {
        get
        {
            int count = 0;
            foreach (var mail in _mailList)
                if (CanReceive(mail)) count++;
            return count;
        }
    }

    private void Awake()
    {
        if (_instance != null)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
    }

    /// <summary>硫붿씪 紐⑸줉 媛깆떊 + ?뚮엺 ?대깽?몃? ?④퍡 諛쒖깮?쒗궢?덈떎</summary>
    private void InvokeRefreshed()
    {
        OnMailListRefreshed?.Invoke();
        OnAlarmChanged?.Invoke(UnreceivedCount > 0);
    }

    // ?????????????????????????????????????????
    #region 硫붿씪 紐⑸줉 議고쉶 (愿由ъ옄 + 荑좏룿 ?숈떆 濡쒕뱶)

    /// <summary>愿由ъ옄 ?고렪怨?荑좏룿 ?고렪??紐⑤몢 鍮꾨룞湲곕줈 媛?몄샃?덈떎</summary>
    public void LoadMailListAsync(Action onSuccess = null, Action onFail = null)
    {
        GameDataRestoreQuery query = ReadReceiveQuery();
        int serial = ++_mailListLoadSerial;
        Func<bool> current = () => serial == _mailListLoadSerial && IsReceiveCurrent(query);
        if (!current()) { CompleteMailListLoad(serial); onFail?.Invoke(); return; }
        IsMailListLoading = true;
        _historyQuery = query;
        _historyLoadResult = HistoryLoadResult.Pending;
        _mailList.Clear();
        _historyOrigInDates.Clear();
        _hiddenOrigInDates.Clear();

        // Admin ??Coupon ???섎졊 ?대젰 ?쒖쑝濡?濡쒕뱶
        LoadByTypeAsync(PostType.Admin, query, current, () =>
        {
            LoadByTypeAsync(PostType.Coupon, query, current, () =>
            {
                LoadReceivedHistoryAsync(query, current, () =>
                {                    SaveNewMailsToHistory();                    RemoveHiddenMailsFromList();
                    CompleteMailListLoad(serial);
                    if (!current()) return;
                    onSuccess?.Invoke();
                    if (!current()) return;
                    InvokeRefreshed();
                    Debug.Log($"[MailManager] ?꾩껜 硫붿씪 {_mailList.Count}嫄?濡쒕뱶 ?꾨즺 (誘몄닔?? {UnreceivedCount}嫄?");
                });
            },
            // 荑좏룿 ?ㅽ뙣?대룄 Admin + ?대젰 濡쒕뱶
            () =>
            {
                LoadReceivedHistoryAsync(query, current, () =>
                {
                    SaveNewMailsToHistory();
                    RemoveHiddenMailsFromList();
                    CompleteMailListLoad(serial);
                    if (!current()) return;
                    onSuccess?.Invoke();
                    if (!current()) return;
                    InvokeRefreshed();
                });
            });
        }, () =>
        {
            CompleteMailListLoad(serial);
            if (current()) onFail?.Invoke();
        });
    }

    private void CompleteMailListLoad(int serial)
    {
        if (serial != _mailListLoadSerial) return;
        IsMailListLoading = false;
        OnMailListLoadCompleted?.Invoke();
    }

    private void LoadReceivedHistoryAsync(GameDataRestoreQuery query, Func<bool> current, Action onDone)
    {
        Where where = new Where();
        where.Equal("owner_inDate", query.AccountInDate);
        var rows = new List<HistoryRow>();
        var identities = new HashSet<Tuple<PostType, string>>();
        var rowIds = new HashSet<string>(StringComparer.Ordinal);
        var cursors = new HashSet<string>(StringComparer.Ordinal);
        const int maxPages = 1000;
        int pageCount = 0;

        void RequestPage(string firstKey)
        {
            if (!current()) return;
            pageCount++;
            WriteOwner.ProcessBackendAPI(
                $"{HISTORY_TABLE} 議고쉶",
                callback => {
                    bool replied = false;
                    SendHistoryGet(where, firstKey, bro => {
                        if (replied) return;
                        replied = true;
                        callback(bro);
                    });
                },
                bro =>
                {
                    string nextKey;
                    try
                    {
                        rows.AddRange(ParseHistoryRows(bro, query, identities, rowIds, out nextKey, out string canonicalKey));
                        if (nextKey != null && (!cursors.Add(canonicalKey) || pageCount >= maxPages))
                            throw new FormatException("Repeated or excessive history page cursor.");
                    }
                    catch (Exception ex)
                    {
#if UNITY_EDITOR
                        if (ex is BackendManager.MissingTransportException) throw;
#endif
                        _historyLoadResult = HistoryLoadResult.ParseFailed;
                        Debug.LogError($"[MailManager] ?섎졊 ?대젰 ?뚯떛 ?ㅻ쪟: {ex.Message}");
                        onDone?.Invoke();
                        return;
                    }
                    if (!current()) return;
                    if (nextKey != null)
                    {
                        RequestPage(nextKey);
                        return;
                    }
                    ApplyHistoryRows(query, current, onDone, rows);
                },
                state =>
                {
                    _historyLoadResult = HistoryLoadResult.QueryFailed;
                    Debug.LogWarning($"[MailManager] MailHistory 조회 실패: {state}");
                    onDone?.Invoke();
                },
                maxRetries: 0,
                usePopup: false,
                isCurrent: current
            );
        }

        RequestPage(null);
    }

    private void ApplyHistoryRows(GameDataRestoreQuery query, Func<bool> current, Action onDone, List<HistoryRow> rows)
    {
        var matchesByKey = new Dictionary<Tuple<PostType, string>, List<MailData>>();
        var visibleKeys = new HashSet<Tuple<PostType, string>>();
        foreach (var mail in _mailList)
        {
            var key = Tuple.Create(mail.PostType, mail.InDate);
            visibleKeys.Add(key);
            if (!matchesByKey.TryGetValue(key, out var matches))
                matchesByKey.Add(key, matches = new List<MailData>());
            matches.Add(mail);
        }
        if (_receivingMails != null)
        {
            foreach (var mail in _receivingMails)
            {
                if (!IsReceiveCurrent(mail.SourceQuery)) continue;
                var key = Tuple.Create(mail.PostType, mail.InDate);
                if (!matchesByKey.TryGetValue(key, out var matches))
                    matchesByKey.Add(key, matches = new List<MailData>());
                matches.Add(mail);
            }
        }
        var rowsByKey = new Dictionary<Tuple<PostType, string>, HistoryRow>();
        foreach (var row in rows)
        {
            if (!current()) return;
            var historyMail = row.Mail;
            var key = Tuple.Create(historyMail.PostType, historyMail.InDate);
            rowsByKey.Add(key, row);
            HistoryInsertAttempts.Remove(Tuple.Create(query.AccountInDate, historyMail.PostType, historyMail.InDate));
            _historyOrigInDates.Add(key);
            if (historyMail.IsHidden) _hiddenOrigInDates.Add(key);
            if (matchesByKey.TryGetValue(key, out var matches))
            {
                foreach (var mail in matches)
                {
                    mail.LinkHistoryRecord(historyMail.HistoryInDate);
                    if (historyMail.IsReceived) mail.SetReceived();
                    if (historyMail.IsHidden) mail.SetHidden();
                }
            }
            if (row.ServerExpired)
            {
                DeleteHistoryRecord(historyMail.HistoryInDate);
                continue;
            }
            if (!row.UiExpired && !historyMail.IsHidden && visibleKeys.Add(key))
            {
                RestoreAppliedReceipt(historyMail);
                _mailList.Add(historyMail);
            }
        }
        if (!current()) return;
        _historyLoadResult = rows.Count == 0 ? HistoryLoadResult.Empty : HistoryLoadResult.Success;
        ReconcilePendingHistoryReceipts(query, rowsByKey, current);
        if (!current()) return;
        onDone?.Invoke();
    }

    private List<HistoryRow> ParseHistoryRows(BackendReturnObject bro, GameDataRestoreQuery query,
        HashSet<Tuple<PostType, string>> keys, HashSet<string> rowIds, out string nextKey, out string canonicalKey)
    {
        JObject root;
        using (var text = new StringReader(bro.GetReturnValue()))
        using (var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None })
        {
            root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new FormatException("Unexpected history response content.");
        }
        if (!(root["rows"] is JArray rows) || rows.Count > 100)
            throw new FormatException("Invalid history response rows.");
        nextKey = null;
        canonicalKey = null;
        var rawKey = root["firstKey"];
        bool hasKey = rawKey != null && rawKey.Type != JTokenType.Null;
        if (bro.HasFirstKey() != hasKey) throw new FormatException("Inconsistent history page cursor.");
        if (hasKey)
        {
            nextKey = bro.FirstKeystring();
            if (!(rawKey is JObject keyObject) || keyObject.Count == 0 || string.IsNullOrWhiteSpace(nextKey))
                throw new FormatException("Invalid history page cursor.");
            foreach (var property in keyObject.Properties())
            {
                if (string.IsNullOrWhiteSpace(property.Name) || !IsHistoryCursorAttribute(property.Value))
                    throw new FormatException("Invalid history page cursor attribute.");
            }
            if (!JToken.DeepEquals(rawKey, JToken.Parse(nextKey)))
                throw new FormatException("Inconsistent history page cursor value.");
            canonicalKey = new JObject(keyObject.Properties().OrderBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => new JProperty(p.Name, p.Value.DeepClone()))).ToString(Formatting.None);
        }
        var result = new List<HistoryRow>();
        foreach (var token in rows)
        {
            if (!(token is JObject row)) throw new FormatException("Invalid history row.");
            string id = HistoryString(row, "inDate", true);
            if (!rowIds.Add(id)) throw new FormatException("Duplicate history row.");
            string original = HistoryString(row, "originalInDate", true);
            string type = HistoryString(row, "postType", true);
            string owner = HistoryString(row, "owner_inDate", false);
            if (owner != null && owner != query.AccountInDate) throw new FormatException("History account mismatch.");
            if (type != "Admin" && type != "Coupon") throw new FormatException("Invalid history post type.");
            PostType postType = type == "Coupon" ? PostType.Coupon : PostType.Admin;
            if (!keys.Add(Tuple.Create(postType, original))) throw new FormatException("Duplicate history identity.");
            foreach (string field in new[] { "title", "content", "author", "expirationDate", "receivedAt", "items" })
                HistoryString(row, field, false);
            foreach (string field in new[] { "isReceived", "isHidden" })
            {
                if (row[field] == null) continue;
                if (!(row[field] is JObject number) || number.Count != 1 || number["N"]?.Type != JTokenType.String
                    || ((string)number["N"] != "0" && (string)number["N"] != "1"))
                    throw new FormatException("Invalid history flag: " + field);
            }
            string items = HistoryString(row, "items", false);
            if (!string.IsNullOrEmpty(items))
            {
                JArray itemList;
                using (var text = new StringReader(items))
                using (var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None })
                {
                    itemList = JArray.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                    if (reader.Read()) throw new FormatException("Unexpected history items content.");
                }
                if (itemList.Any(item => !(item is JObject itemObject)
                        || itemObject["name"]?.Type != JTokenType.String
                        || itemObject["count"]?.Type != JTokenType.Integer
                        || !int.TryParse(itemObject["count"].ToString(), out _)))
                    throw new FormatException("Invalid history items.");
                JsonMapper.ToObject(items);
            }
            string expiry = HistoryString(row, "expirationDate", false);
            if (!string.IsNullOrEmpty(expiry) && !DateTime.TryParse(expiry, out _))
                throw new FormatException("Invalid history expiration.");
            JsonData flat = BackendReturnObject.Flatten(JsonMapper.ToObject(new JArray(row.DeepClone()).ToString(Formatting.None)));
            var mail = MailData.CreateFromHistory(id, flat[0], query);
            result.Add(new HistoryRow
            {
                Mail = mail,
                ServerReceived = mail.IsReceived,
                ServerExpired = !string.IsNullOrEmpty(expiry) && DateTime.Parse(expiry) < HistoryTime(),
                UiExpired = DateTime.TryParse(original, out DateTime arrived) && HistoryTime() > arrived.AddDays(30)
            });
        }
        return result;
    }

    private static bool IsHistoryCursorAttribute(JToken token)
    {
        if (!(token is JObject attribute) || attribute.Count != 1) return false;
        var property = attribute.Properties().First();
        if (property.Value.Type != JTokenType.String) return false;
        string value = (string)property.Value;
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (property.Name == "S") return true;
        if (property.Name == "N")
            return System.Text.RegularExpressions.Regex.IsMatch(value, @"^-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[eE][+-]?\d+)?$");
        if (property.Name != "B") return false;
        try { return Convert.FromBase64String(value).Length != 0; }
        catch (FormatException) { return false; }
    }

    private static string HistoryString(JObject row, string field, bool required)
    {
        var token = row[field];
        if (token == null && !required) return null;
        if (!(token is JObject wrapper) || wrapper.Count != 1 || wrapper["S"]?.Type != JTokenType.String
            || (required && string.IsNullOrWhiteSpace((string)wrapper["S"])))
            throw new FormatException("Invalid history field: " + field);
        return (string)wrapper["S"];
    }

    private void ReconcilePendingHistoryReceipts(GameDataRestoreQuery query,
        Dictionary<Tuple<PostType, string>, HistoryRow> rows, Func<bool> current)
    {
        if (_pendingHistoryReceipts == null) return;
        foreach (var pair in _pendingHistoryReceipts.ToArray())
        {
            if (!current()) return;
            var mail = pair.Value;
            if (!IsReceiveCurrent(mail.SourceQuery)) continue;
            if (rows.TryGetValue(Tuple.Create(mail.PostType, mail.InDate), out var row))
            {
                mail.LinkHistoryRecord(row.Mail.HistoryInDate);
                if (row.Mail.IsHidden) mail.SetHidden();
                if (!row.ServerReceived && !row.ServerExpired) UpdateMailHistory(mail, query);
                if (row.ServerReceived) _pendingHistoryReceipts.Remove(pair.Key);
            }
            else SaveMailToHistory(mail, query);
        }
    }

    private void SaveMailToHistory(MailData mail, GameDataRestoreQuery expectedQuery = null)
    {
        var query = expectedQuery ?? mail.SourceQuery;
        if (!CanInsertHistory(mail, query)) return;
        Param param = CreateHistoryParam(mail);
        WriteOwner.ProcessBackendAPI(
            "수령 이력 저장",
            callback => BeginHistoryInsert(mail, query, param, callback),
            bro =>
            {
                string histInDate = bro.GetInDate();
                if (string.IsNullOrEmpty(histInDate))
                {
                    Debug.LogWarning("[MailManager] 우편 이력 삽입 응답에 이력 ID가 없습니다. 서버 상태를 확인해야 합니다.");
                    return;
                }
                mail.SetHistoryInDate(histInDate);
                _pendingHistoryReceipts?.Remove(Tuple.Create(query.AccountInDate, mail.PostType, mail.InDate));
                foreach (var item in MatchingCurrentMails(mail))
                    item.LinkHistoryRecord(histInDate);
                Debug.Log($"[MailManager] ?섎졊 ?대젰 ????꾨즺: {mail.Title}");
            },
            state => Debug.LogWarning($"[MailManager] 메일 이력 저장 결과: {state}"),
            maxRetries: 1,
            usePopup: false,
            isCurrent: () => IsReceiveCurrent(query),
            retryPolicy: BackendRetryPolicy.SingleWrite
        );
    }
    /// <summary>이미 저장된 이력 레코드를 수령 완료로 갱신합니다.</summary>
    private void UpdateMailHistory(MailData mail, GameDataRestoreQuery expectedQuery = null)
    {
        var query = expectedQuery ?? mail.SourceQuery;
        if (!IsReceiveCurrent(query) || string.IsNullOrEmpty(mail.HistoryInDate)
            || string.IsNullOrEmpty(mail.InDate)) return;
        string row = mail.HistoryInDate;
        string account = query.AccountInDate;
        if (_historyUpdates == null)
            _historyUpdates = new Dictionary<Tuple<string, PostType, string, string>, HistoryUpdateState>();
        var key = Tuple.Create(account, mail.PostType, mail.InDate, row);
        if (!_historyUpdates.TryGetValue(key, out HistoryUpdateState state))
            _historyUpdates.Add(key, state = new HistoryUpdateState());

        state.Received |= mail.IsReceived;
        state.Hidden |= mail.IsHidden;
        if (state.Received) mail.SetReceived();
        if (state.Hidden) mail.SetHidden();
        Param values = CreateHistoryParam(mail);
        var comparable = JObject.Parse(values.GetJson());
        comparable.Remove("receivedAt");
        string fingerprint = comparable.ToString(Formatting.None);
        if (state.Active != null && state.Active.Fingerprint == fingerprint) return;
        if (state.Active == null && state.Confirmed == fingerprint) return;
        state.Pending = new HistoryUpdate
        {
            Query = query, Account = account, Row = row, Values = values,
            Fingerprint = fingerprint, Mail = mail, Received = mail.IsReceived
        };
        SendNextHistoryUpdate(state);
    }

    private void SendNextHistoryUpdate(HistoryUpdateState state)
    {
        if (state.Blocked || state.Active != null || state.Pending == null) return;
        var update = state.Pending;
        if (!IsReceiveCurrent(update.Query)) return;
        state.Pending = null;
        state.Active = update;
        WriteOwner.ProcessBackendAPI(
            "우편 이력 갱신",
            callback =>
            {
                bool replied = false;
                SendHistoryUpdate(update.Row, update.Account, update.Values, bro =>
                {
                    if (replied) return;
                    replied = true;
                    if (bro == null || !bro.IsSuccess())
                    {
                        update.Rejected = bro != null && bro.GetStatusCode() == "400" && !bro.IsClientRequestFailError();
                        if (!update.Rejected) update.AmbiguousAttempt = true;
                    }
                    callback(bro);
                });
            },
            bro =>
            {
                state.Active = null;
                state.Confirmed = update.Fingerprint;
                update.Mail.SetHistoryInDate(update.Row);
                if (update.Received)
                    _pendingHistoryReceipts?.Remove(Tuple.Create(update.Account, update.Mail.PostType, update.Mail.InDate));
                Debug.Log($"[MailManager] 우편 이력 갱신 완료: {update.Mail.Title}");
                state.Blocked = update.AmbiguousAttempt;
                if (state.Blocked)
                    Debug.LogWarning("[MailManager] 이전 이력 갱신 시도의 결과가 불명확하여 후속 갱신을 보류합니다.");
                else SendNextHistoryUpdate(state);
            },
            result =>
            {
                state.Active = null;
                // A transport/server error may still have changed the row.
                state.Blocked = !update.Rejected || update.AmbiguousAttempt;
                Debug.LogWarning($"[MailManager] 우편 이력 갱신 결과 확인 필요: {result}");
                if (!state.Blocked) SendNextHistoryUpdate(state);
            },
            maxRetries: 1,
            usePopup: false,
            isCurrent: () => ReferenceEquals(state.Active, update) && IsReceiveCurrent(update.Query)
        );
    }

    /// <summary>UPost 메일을 수령 전에 이력에 미리 등록합니다 (수령 없이 만료 시에도 내역 보존).</summary>
    private void SaveMailRecordToHistory(MailData mail)
    {
        if (!IsReceiveCurrent(mail.SourceQuery)) return;
        if (!string.IsNullOrEmpty(mail.HistoryInDate)) return; // 이미 저장됨
        if (!CanInsertHistory(mail, mail.SourceQuery)) return;
        bool alreadyReceived = mail.IsReceived;
        Param param = CreateHistoryParam(mail);
        WriteOwner.ProcessBackendAPI(
            "우편 이력 사전 저장",
            callback => BeginHistoryInsert(mail, mail.SourceQuery, param, callback),
            bro =>
            {
                string histInDate = bro.GetInDate();
                if (string.IsNullOrEmpty(histInDate))
                {
                    Debug.LogWarning("[MailManager] 우편 이력 삽입 응답에 이력 ID가 없습니다. 서버 상태를 확인해야 합니다.");
                    return;
                }
                mail.LinkHistoryRecord(histInDate); // IsFromHistory는 변경하지 않음
                var matching = MatchingCurrentMails(mail).ToArray();
                bool received = mail.IsReceived || matching.Any(item => item.IsReceived);
                var entry = _receiveOperation?.GetKnownEntry(mail.PostType, mail.InDate, mail.SourceQuery.AccountInDate);
                if (entry != null && IsReceiveCurrent(entry.Target.SourceQuery)
                    && entry.Status == MailReceiveEntryStatus.AppliedInMemory) received = true;
                foreach (var item in matching)
                {
                    item.LinkHistoryRecord(histInDate);
                    if (received) item.SetReceived();
                }
                if (received) mail.SetReceived();
                if (alreadyReceived)
                    _pendingHistoryReceipts?.Remove(Tuple.Create(mail.SourceQuery.AccountInDate, mail.PostType, mail.InDate));
                if (!alreadyReceived && received)
                    UpdateMailHistory(matching.FirstOrDefault() ?? mail, mail.SourceQuery);
                Debug.Log($"[MailManager] 우편 이력 사전 저장 완료: {mail.Title}");
            },
            state => Debug.LogWarning($"[MailManager] 우편 이력 사전 저장 결과: {state}"),
            maxRetries: 1,
            usePopup: false,
            isCurrent: () => IsReceiveCurrent(mail.SourceQuery),
            retryPolicy: BackendRetryPolicy.SingleWrite
        );
    }

    /// <summary>MailHistory에 없는 UPost 메일을 일괄 저장합니다.</summary>
    private void SaveNewMailsToHistory()
    {
        foreach (var mail in _mailList)
        {
            if (!mail.IsFromHistory && !_historyOrigInDates.Contains(Tuple.Create(mail.PostType, mail.InDate)))
                SaveMailRecordToHistory(mail);
        }
    }

    /// <summary>isHidden으로 마킹된 UPost 메일을 _mailList에서 제거합니다.</summary>
    private void RemoveHiddenMailsFromList()
    {
        _mailList.RemoveAll(m => !m.IsFromHistory && _hiddenOrigInDates.Contains(Tuple.Create(m.PostType, m.InDate)));
    }
    private void LoadByTypeAsync(PostType postType, GameDataRestoreQuery query, Func<bool> current, Action onSuccess, Action onFail)
    {
        WriteOwner.ProcessBackendAPI(
            $"{postType} ?고렪 紐⑸줉 議고쉶",
            callback => {
                bool replied = false;
                SendPostList(postType, bro => {
                    if (replied) return;
                    replied = true;
                    callback(bro);
                });
            },
            bro =>
            {
                ParseMailList(postType, bro, query);
                onSuccess?.Invoke();
            },
            state =>
            {
                Debug.LogError($"[MailManager] {postType} ?고렪 紐⑸줉 議고쉶 ?ㅽ뙣: {state}");
                onFail?.Invoke();
            },
            maxRetries: 2,
            usePopup: false,
            isCurrent: current
        );
    }

    private void ParseMailList(PostType postType, BackendReturnObject bro, GameDataRestoreQuery query)
    {
        try
        {
            JObject raw;
            using (var text = new StringReader(bro.GetReturnValue()))
            using (var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None })
                raw = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (!(raw["postList"] is JArray rows)) throw new FormatException("postList is not an array.");
            JsonData json = JsonMapper.ToObject(rows.ToString(Formatting.None));
            for (int i = 0; i < json.Count; i++)
            {
                MailData mail = new MailData(postType, json[i], query);
                if (!string.IsNullOrEmpty(mail.InDate))
                {
                    RestoreAppliedReceipt(mail);
                    _mailList.Add(mail);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[MailManager] {postType} ?고렪 ?뚯떛 ?ㅻ쪟: {ex.Message}");
        }
    }

    #endregion

    // ?????????????????????????????????????????
    #region 硫붿씪 ?섎졊 (?④굔)

    /// <summary>?뱀젙 硫붿씪??蹂댁긽??鍮꾨룞湲곕줈 ?섎졊?⑸땲??/summary>
    public void ReceiveMailAsync(MailData mail, Action<MailData> onSuccess = null, Action onFail = null)
    {
        StartReceive(new[] { mail }, () => onSuccess?.Invoke(mail), onFail);
    }

    #endregion

    // ?????????????????????????????????????????
    #region 硫붿씪 ?꾩껜 ?섎졊

    /// <summary>愿由ъ옄 ?고렪 ?꾩껜瑜?鍮꾨룞湲곕줈 ?섎졊?⑸땲??/summary>
    public void ReceiveAllMailAsync(Action onSuccess = null, Action onFail = null)
    {
        ReceiveAllByTypeAsync(PostType.Admin, onSuccess, onFail);
    }

    /// <summary>荑좏룿 ?고렪 ?꾩껜瑜?鍮꾨룞湲곕줈 ?섎졊?⑸땲??/summary>
    public void ReceiveAllCouponMailAsync(Action onSuccess = null, Action onFail = null)
    {
        ReceiveAllByTypeAsync(PostType.Coupon, onSuccess, onFail);
    }

    private void ReceiveAllByTypeAsync(PostType postType, Action onSuccess, Action onFail)
    {
        var query = ReadReceiveQuery();
        StartReceive(_mailList.Where(mail => mail.PostType == postType && !mail.IsReceived && !IsReceiveExpired(mail)).ToArray(),
            () => { InvokeReceiveCallbacks(query, onSuccess); InvokeReceiveCallbacks(query, OnAllMailReceived); }, onFail);
    }

    public void ReceiveAllAvailableMailAsync(Action onSuccess = null, Action onFail = null)
    {
        // Freeze both post types now; one operation consumes each ID through the single-post endpoint.
        var query = ReadReceiveQuery();
        StartReceive(_mailList.Where(mail => !mail.IsReceived && !IsReceiveExpired(mail)).ToArray(),
            () => { InvokeReceiveCallbacks(query, onSuccess); InvokeReceiveCallbacks(query, OnAllMailReceived); }, onFail);
    }

    private void StartReceive(IReadOnlyList<MailData> mails, Action onSuccess, Action onFail)
    {
        if (_receiveOperation != null && !_receiveOperation.CanStart)
        { LastReceiveError = "진행 중이거나 결과 확인이 필요한 수령이 있습니다."; onFail?.Invoke(); return; }
        if (mails == null || mails.Count == 0 || mails.Any(mail => !CanReceive(mail)))
        { LastReceiveError = "우편의 계정·원본 보상·수령 상태를 확인해 주세요."; onFail?.Invoke(); return; }
        _receivingMails = Array.AsReadOnly(mails.ToArray());
        CurrentReceiveSaveRequest = null;
        _receiveSucceeded = onSuccess;
        _receiveFailed = onFail;
        _receiveNotificationSent = false;
        LastReceiveError = null;
        if (_receiveOperation == null)
            _receiveOperation = new MailReceiveOperation(_receiveEnvironment ?? new RuntimeMailEnvironment(),
                _receiveTransport ?? new RuntimeMailTransport(), OnMemoryApplied, OnReceiveChanged,
                _receiveMonotonicSeconds, _receiveWallSeconds);
        var targets = mails.Select(mail => new MailReceiveTarget(mail.PostType, mail.InDate,
            mail.RewardManifest, mail.SourceQuery)).ToArray();
        if (!_receiveOperation.TryStart(targets, out string error))
        {
            LastReceiveError = error;
            CompleteReceiveNotification(false);
        }
        else if (_receiveOperation.Status == MailReceiveStatus.Receiving) OnReceiveChanged(_receiveOperation);
    }

    private void OnMemoryApplied(MailReceiveEntry entry)
    {
        if (!IsReceiveCurrent(entry.Target.SourceQuery)) throw new InvalidOperationException("Stale mail completion.");
        MailData mail = _receivingMails.First(item => item.PostType == entry.Target.PostType && item.InDate == entry.Target.InDate);
        mail.SetReceived();
        foreach (var item in MatchingCurrentMails(mail))
        {
            if (string.IsNullOrEmpty(mail.HistoryInDate) && !string.IsNullOrEmpty(item.HistoryInDate))
                mail.LinkHistoryRecord(item.HistoryInDate);
            if (!string.IsNullOrEmpty(mail.HistoryInDate)) item.LinkHistoryRecord(mail.HistoryInDate);
            item.SetReceived();
        }
        if (_recordMemoryApplied != null) _recordMemoryApplied(mail);
        else
        {
            // Only the memory-applied state is recorded here. Neither request proves that rewards were saved.
            RecordReceivedMailHistory(mail, entry.Target.SourceQuery);
            if (!IsReceiveCurrent(entry.Target.SourceQuery)) throw new InvalidOperationException("Account changed during mail history request.");
            CurrentReceiveSaveRequest = WriteOwner.RequestGameDataAutosave(); // queued behind the mail lease, never a success claim
        }
        if (!IsReceiveCurrent(entry.Target.SourceQuery)) throw new InvalidOperationException("Account changed during mail completion.");
        if (OnMailReceived != null)
            foreach (Action<MailData> handler in OnMailReceived.GetInvocationList())
                InvokeReceiveCallbacks(entry.Target.SourceQuery, () => handler(mail));
    }

    private void RecordReceivedMailHistory(MailData mail, GameDataRestoreQuery query)
    {
        var currentMail = _mailList.FirstOrDefault(item => IsSameCurrentMail(mail, item));
        if (!IsReceiveCurrent(query)) return;
        if (_pendingHistoryReceipts == null)
            _pendingHistoryReceipts = new Dictionary<Tuple<string, PostType, string>, MailData>();
        _pendingHistoryReceipts[Tuple.Create(query.AccountInDate, mail.PostType, mail.InDate)] = mail;
        if (!ReferenceEquals(_historyQuery, query)
            || (_historyLoadResult != HistoryLoadResult.Success && _historyLoadResult != HistoryLoadResult.Empty)) return;
        if (!string.IsNullOrEmpty(mail.HistoryInDate)) UpdateMailHistory(currentMail ?? mail, query);
        else SaveMailToHistory(mail, query);
    }

    private void RestoreAppliedReceipt(MailData mail)
    {
        var entry = _receiveOperation?.GetKnownEntry(mail.PostType, mail.InDate, mail.SourceQuery.AccountInDate);
        if (entry != null && IsReceiveCurrent(entry.Target.SourceQuery)
            && entry.Status == MailReceiveEntryStatus.AppliedInMemory)
            mail.SetReceived();
    }

    private bool IsSameCurrentMail(MailData source, MailData candidate) => candidate != null
        && candidate.PostType == source.PostType && candidate.InDate == source.InDate
        && IsReceiveCurrent(source.SourceQuery) && IsReceiveCurrent(candidate.SourceQuery);

    private IEnumerable<MailData> MatchingCurrentMails(MailData source)
    {
        foreach (var item in _mailList)
            if (IsSameCurrentMail(source, item)) yield return item;
        if (_receivingMails == null) yield break;
        foreach (var item in _receivingMails)
            if (IsSameCurrentMail(source, item)) yield return item;
    }

    private void OnReceiveChanged(MailReceiveOperation operation)
    {
        var query = _receivingMails != null && _receivingMails.Count > 0 ? _receivingMails[0].SourceQuery : null;
        if (!IsReceiveCurrent(query)) return; // old replies must not drive a new account's UI or persistence
        LastReceiveError = operation.Error;
        InvokeReceiveCallbacks(query, OnMailListRefreshed);
        if (OnAlarmChanged != null)
            foreach (Action<bool> handler in OnAlarmChanged.GetInvocationList())
                InvokeReceiveCallbacks(query, () => handler(UnreceivedCount > 0));
        if (!IsReceiveCurrent(query)) return;
        if (operation.Status == MailReceiveStatus.MemoryApplied) CompleteReceiveNotification(true);
        else if (operation.Status == MailReceiveStatus.RejectedBeforeSend || operation.Status == MailReceiveStatus.Indeterminate
            || operation.Status == MailReceiveStatus.ConsumedPendingApplication) CompleteReceiveNotification(false);
    }

    private void CompleteReceiveNotification(bool success)
    {
        if (_receiveNotificationSent) return;
        _receiveNotificationSent = true;
        Action callback = success ? _receiveSucceeded : _receiveFailed;
        _receiveSucceeded = null;
        _receiveFailed = null;
        var query = _receivingMails != null && _receivingMails.Count > 0 ? _receivingMails[0].SourceQuery : null;
        InvokeReceiveCallbacks(query, callback);
    }

    private void InvokeReceiveCallbacks(GameDataRestoreQuery query, Action callbacks)
    {
        if (callbacks == null) return;
        foreach (Action callback in callbacks.GetInvocationList())
        {
            if (!IsReceiveCurrent(query)) return;
            // UI observers cannot undo an applied reward or strand the remaining completion callbacks.
            try { callback(); }
            catch (Exception ex) { Debug.LogWarning("[MailManager] Receipt observer failed: " + ex.GetType().Name); }
        }
    }

    #endregion

    // ?????????????????????????????????????????
    #region 硫붿씪 ??젣
    /// <summary>메일을 UI 목록에서 제거하고 서버 이력에 isHidden=1로 저장합니다.</summary>
    public void DeleteMailAsync(MailData mail, Action onSuccess = null, Action onFail = null)
    {
        if (mail == null)
        {
            onFail?.Invoke();
            return;
        }

        mail.SetHidden();
        _mailList.Remove(mail);
        onSuccess?.Invoke();
        InvokeRefreshed();
        Debug.Log($"[MailManager] 메일 UI 목록에서 제거 (서버 보존): {mail.Title}");

        // MailHistory에 isHidden=1 저장 (재로드 시에도 표시 안 되도록)
        if (!string.IsNullOrEmpty(mail.HistoryInDate))
            UpdateMailHistory(mail);
        else
            Debug.LogWarning($"[MailManager] HistoryInDate 없음 - 재로드 시 재등장 가능: {mail.Title}");
    }


    /// <summary>만료일이 지난 MailHistory 레코드를 서버에서 삭제합니다.</summary>
    private void DeleteHistoryRecord(string histInDate)
    {
#if UNITY_EDITOR
        if (_editorHistoryDelete != null) { _editorHistoryDelete(histInDate); return; }
        RequireHistoryFake(nameof(_editorHistoryDelete));
#endif
        BackendManager.Instance.ProcessBackendAPI(
            "만료 이력 서버 삭제",
            callback =>
            {
#if UNITY_EDITOR
                CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Mail.History.Delete");
#endif
                Backend.GameData.DeleteV2(HISTORY_TABLE, histInDate, Backend.UserInDate, bro => callback(bro));
            },
            bro => Debug.Log($"[MailManager] 만료 이력 삭제 완료: {histInDate}"),
            state => Debug.LogWarning($"[MailManager] 만료 이력 삭제 실패: {state}"),
            maxRetries: 1,
            usePopup: false
        );
    }

    public void DeleteAllReadMailAsync(Action onSuccess = null)
    {
        List<MailData> readMails = new List<MailData>();
        foreach (var mail in _mailList)
            if (mail.IsReceived) readMails.Add(mail);

        if (readMails.Count == 0)
        {
            onSuccess?.Invoke();
            return;
        }

        int remaining = readMails.Count;
        foreach (var mail in readMails)
        {
            DeleteMailAsync(mail, onSuccess: () =>
            {
                remaining--;
                if (remaining <= 0) onSuccess?.Invoke();
            });
        }
    }

    #endregion

    // ?????????????????????????????????????????
    #region 蹂댁긽 ?고렪 諛쒖넚 (?먯떊?먭쾶)

    /// <summary>
    /// MailRewardConfig 湲곕컲?쇰줈 ?먯떊?먭쾶 蹂댁긽 ?고렪??諛쒖넚?⑸땲??
    /// ?? ?쒗넗由ъ뼹 ?대━?? ?낆쟻 ?ъ꽦, ?대깽??蹂댁긽 ??
    /// </summary>
    /// <param name="onIndeterminate">서버 발송 여부를 확인하지 못한 경우의 콜백</param>
    public void SendRewardMailToSelfAsync(MailRewardConfig config, Action onSuccess = null, Action onFail = null,
        Action onIndeterminate = null)
    {
        if (config == null)
        {
            Debug.LogError("[MailManager] SendRewardMailToSelfAsync: config媛 null?낅땲??");
            onFail?.Invoke();
            return;
        }

        if (string.IsNullOrEmpty(config.TableName) ||
            string.IsNullOrEmpty(config.Column) ||
            string.IsNullOrEmpty(config.RowInDate))
        {
            Debug.LogError($"[MailManager] SendRewardMailToSelfAsync: config({config.name}) ?꾨뱶媛 鍮꾩뼱?덉뒿?덈떎.");
            onFail?.Invoke();
            return;
        }

        PostItem postItem = new PostItem
        {
            TableName  = config.TableName,
            Column     = config.Column,
            RowInDate  = config.RowInDate
        };

        var query = ReadReceiveQuery();
        if (!IsReceiveCurrent(query))
        {
            Debug.LogWarning("[MailManager] 보상 우편 발송 전 계정 세션을 확인할 수 없습니다.");
            onFail?.Invoke();
            return;
        }
        string receiverInDate = query.AccountInDate;
        bool outcomeNotified = false;

        WriteOwner.ProcessBackendAPI(
            $"蹂댁긽 ?고렪 諛쒖넚: {config.Description}",
            callback => SendRewardPost(receiverInDate, postItem, callback),
            bro =>
            {
                if (outcomeNotified) return;
                outcomeNotified = true;
                onSuccess?.Invoke();
                Debug.Log($"[MailManager] 蹂댁긽 ?고렪 諛쒖넚 ?꾨즺: {config.Description}");
            },
            state =>
            {
                if (outcomeNotified) return;
                outcomeNotified = true;
                if (state == BackendState.Indeterminate)
                {
                    Debug.LogWarning($"[MailManager] 보상 우편 발송 결과 미확정: {config.Description}");
                    onIndeterminate?.Invoke();
                }
                else
                {
                    Debug.LogError($"[MailManager] 보상 우편 발송 실패: {config.Description} / {state}");
                    onFail?.Invoke();
                }
            },
            maxRetries: 2,
            usePopup: false,
            isCurrent: () => IsReceiveCurrent(query),
            retryPolicy: BackendRetryPolicy.SingleWrite
        );
    }

    /// <summary>
    /// ?щ윭 蹂댁긽???쒖감?곸쑝濡??먯떊?먭쾶 諛쒖넚?⑸땲??
    /// 紐⑤몢 ?깃났?댁빞 onSuccess媛 ?몄텧?⑸땲??
    /// </summary>
    /// <param name="onIndeterminate">한 건 이상 서버 발송 여부가 미확정인 경우의 콜백</param>
    public void SendRewardMailsToSelfAsync(MailRewardConfig[] configs, Action onSuccess = null, Action onFail = null,
        Action onIndeterminate = null)
    {
        if (configs == null || configs.Length == 0)
        {
            onFail?.Invoke();
            return;
        }

        int remaining = configs.Length;
        bool anyFailed = false;
        bool anyIndeterminate = false;

        foreach (var config in configs)
        {
            SendRewardMailToSelfAsync(
                config,
                onSuccess: () =>
                {
                    remaining--;
                    if (remaining <= 0)
                    {
                        if (anyIndeterminate) onIndeterminate?.Invoke();
                        else if (anyFailed) onFail?.Invoke();
                        else onSuccess?.Invoke();
                    }
                },
                onFail: () =>
                {
                    anyFailed = true;
                    remaining--;
                    if (remaining <= 0)
                    {
                        if (anyIndeterminate) onIndeterminate?.Invoke();
                        else onFail?.Invoke();
                    }
                },
                onIndeterminate: () =>
                {
                    anyIndeterminate = true;
                    remaining--;
                    if (remaining <= 0) onIndeterminate?.Invoke();
                }
            );
        }
    }

    #endregion

    // ?????????????????????????????????????????
    #region 蹂댁긽 吏湲?

    private sealed class RuntimeMailTransport : IMailReceiveTransport
    {
        public void ReceiveOnce(MailReceiveTarget target, Action<MailReceiveResponse> onResponse)
        {
            // No ProcessBackendAPI, popup or application retry around a consuming request.
#if UNITY_EDITOR
            CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("Mail.Post.Receive");
#endif
            Backend.UPost.ReceivePostItem(target.PostType, target.InDate, response =>
            {
                MailReceiveResponse copied;
                try { copied = new MailReceiveResponse(response != null && response.IsSuccess(), response?.GetReturnValue(),
                    response == null ? "우편 응답 없음" : null); }
                catch (Exception ex) { copied = new MailReceiveResponse(false, null, ex.GetType().Name); }
                onResponse(copied);
            });
        }
    }

    private enum RewardKind { Gold, Dia, GachaItem, CustomerSkin, StaffSkin, Staff, Furniture, Kitchen, Recipe }
    private sealed class ResolvedReward
    {
        public RewardKind Kind;
        public object Data;
    }

    private static bool HasStageApplicationEvidence(StaffStageMigrationCollection source,
        StaffStageApplicationResult application, StaffStageMigrationCollection current,
        GameDataRestoreQuery query, EStage stage, object stageOwner, StaffStageRuntimeSnapshot now)
    {
        return source != null && ReferenceEquals(current, source)
            && ReferenceEquals(current.Query, query) && current.RefreshValidity()
            && application != null && application.Stage == stage
            && application.Status == StaffStageApplicationStatus.Succeeded
            && application.Snapshot != null && !application.Snapshot.IsApplying
            && ReferenceEquals(application.Snapshot.OwnerToken, stageOwner)
            && current.Applications.Any(item => ReferenceEquals(item, application))
            && now != null && !now.IsApplying && ReferenceEquals(now.OwnerToken, stageOwner);
    }

    private sealed class RuntimeMailEnvironment : IMailReceiveEnvironment
    {
        private GameDataMailSaveLease _lease;
        private EStage _stage;
        private object _stageOwner;
        private StaffStageMigrationCollection _sourceStageCollection;
        private StaffStageApplicationResult _sourceStageApplication;
        private bool _requiresStageApplication;
        private readonly Dictionary<string, ResolvedReward> _resolved = new Dictionary<string, ResolvedReward>(StringComparer.Ordinal);

        public bool TryAcquire(out IMailReceiveProtection protection, out string error)
        {
            protection = null;
            if (!BackendManager.Instance.TryAcquireMailSaveLease(out _lease, out error)) return false;
            bool accepted = false;
            try
            {
                _stage = UserInfo.CurrentStage;
                _requiresStageApplication = false;
                _sourceStageCollection = BackendManager.Instance.StageMigrationCollection;
                _sourceStageApplication = _sourceStageCollection?.Applications.FirstOrDefault(item => item.Stage == _stage);
                StaffStageRuntimeSnapshot snapshot = UserInfo.CaptureStageStaffRuntimeSnapshot(_stage);
                if (snapshot == null || snapshot.IsApplying)
                { error = "원래 Stage 직원 상태가 준비되지 않았습니다."; return false; }
                _stageOwner = snapshot.OwnerToken;
                if (!IsCurrent()) { error = "보호 확보 중 계정 또는 Stage가 변경되었습니다."; return false; }
                protection = _lease;
                accepted = true;
                return true;
            }
            catch (Exception ex) { error = "원래 Stage 확인 실패: " + ex.GetType().Name; return false; }
            finally { if (!accepted) _lease.TryCancelBeforeRequest(); }
        }

        private bool IsCurrent()
        {
            try
            {
                if (_lease == null || !_lease.IsCurrent) return false;
                StaffStageRuntimeSnapshot snapshot = UserInfo.CaptureStageStaffRuntimeSnapshot(_stage);
                if (snapshot == null || snapshot.IsApplying || !ReferenceEquals(_stageOwner, snapshot.OwnerToken)) return false;
                return !_requiresStageApplication || HasCurrentStageApplication();
            }
            catch { return false; }
        }

        private bool HasCurrentStageApplication()
        {
            StaffStageMigrationCollection current = BackendManager.Instance.StageMigrationCollection;
            // A new collection in the same GameData query must not inherit the old round's application proof.
            StaffStageRuntimeSnapshot now = UserInfo.CaptureStageStaffRuntimeSnapshot(_stage);
            return HasStageApplicationEvidence(_sourceStageCollection, _sourceStageApplication, current,
                    _lease.Query, _stage, _stageOwner, now)
                && _lease.IsCurrent && ReferenceEquals(BackendManager.Instance.StageMigrationCollection, current);
        }

        public bool TryValidate(IReadOnlyList<MailRewardItem> rewards, out string error)
        {
            error = null;
            try
            {
                if (!IsCurrent() || rewards == null) { error = "계정 또는 원래 Stage가 변경되었습니다."; return false; }
                long gold = 0, dia = 0, pandaTokens = 0;
                var itemCounts = new Dictionary<string, long>(StringComparer.Ordinal);
                var staffSkins = new HashSet<string>(StringComparer.Ordinal);
                IReadOnlyList<StaffData> staffCatalog = null;
                foreach (MailRewardItem reward in rewards)
                {
                    if (reward == null || string.IsNullOrWhiteSpace(reward.Id) || reward.Count <= 0 ||
                        !TryResolve(reward.Id, out ResolvedReward resolved))
                    { error = "확인할 수 없는 우편 보상입니다."; return false; }
                    _resolved[reward.Id] = resolved;
                    if (resolved.Kind == RewardKind.Furniture || resolved.Kind == RewardKind.Kitchen
                        || (resolved.Kind == RewardKind.Staff && BackendManager.Instance.StaffRuntime.Mode == StaffAccountRuntimeMode.Legacy))
                    {
                        _requiresStageApplication = true;
                        if (!HasCurrentStageApplication())
                        { error = "원래 Stage의 해당 조회 세대에서 성공한 복원 기록이 없습니다."; return false; }
                    }
                    switch (resolved.Kind)
                    {
                        case RewardKind.Gold: gold = checked(gold + reward.Count); break;
                        case RewardKind.Dia: dia = checked(dia + reward.Count); break;
                        case RewardKind.GachaItem:
                            itemCounts.TryGetValue(reward.Id, out long count);
                            itemCounts[reward.Id] = checked(count + reward.Count);
                            break;
                        case RewardKind.StaffSkin:
                            if (UserInfo.IsGiveStaffSkin(reward.Id) || !staffSkins.Add(reward.Id))
                                pandaTokens = checked(pandaTokens + ((StaffSkinData)resolved.Data).DuplicationToken);
                            break;
                        case RewardKind.Staff:
                            if (!BackendManager.Instance.StaffRuntime.CanMutate)
                            { error = "직원 보상을 반영할 현재 계정 상태가 아닙니다."; return false; }
                            if (staffCatalog == null)
                            {
                                staffCatalog = Resources.LoadAll<StaffData>("StaffData");
                                if (GameDataRestoreContext.TryBuildStaffMaximums(() => staffCatalog, out _, out _) != GameDataRestoreStatus.Ready)
                                { error = "현재 직원 등록 목록을 검증할 수 없습니다."; return false; }
                            }
                            if (!ReferenceEquals(staffCatalog.FirstOrDefault(staff => staff.Id == reward.Id), resolved.Data))
                            { error = "직원 표시 자료와 실제 등록 자료가 일치하지 않습니다."; return false; }
                            break;
                    }
                }
                checked
                {
                    long afterGold = UserInfo.Money + gold;
                    long afterTotal = UserInfo.TotalAddMoney + gold;
                    long afterDaily = UserInfo.DailyAddMoney + gold;
                    long afterWeekly = UserInfo.WeeklyAddMoney + gold;
                    if (UserInfo.Money < 0 || UserInfo.Dia < 0 ||
                        UserInfo.Dia + dia > int.MaxValue || pandaTokens < 0)
                    { error = "재화 범위를 초과하거나 현재 잔액이 잘못되었습니다."; return false; }
                    if (pandaTokens > 0 && !UserInfo.CanChangePandaTokens(pandaTokens, out error)) return false;
                    foreach (var item in itemCounts)
                    {
                        int before = UserInfo.GetGiveItemCount((GachaItemData)_resolved[item.Key].Data);
                        if (before < 0 || before + item.Value > int.MaxValue)
                        { error = "가챠 아이템 보유 수량 범위를 초과합니다."; return false; }
                    }
                }
                return IsCurrent();
            }
            catch (Exception ex) { error = "우편 전체 보상 사전 확인 실패: " + ex.GetType().Name; return false; }
        }

        private static bool TryResolve(string id, out ResolvedReward result)
        {
            result = null;
            if (id == "골드" || id == "Gold") result = new ResolvedReward { Kind = RewardKind.Gold };
            else if (id == "다이아" || id == "Dia") result = new ResolvedReward { Kind = RewardKind.Dia };
            else if (ItemManager.Instance.IsGachaItem(id))
                result = new ResolvedReward { Kind = RewardKind.GachaItem, Data = ItemManager.Instance.GetGachaItemData(id) };
            else if (id.StartsWith("SKIN_CUSTOMER", StringComparison.OrdinalIgnoreCase))
                result = new ResolvedReward { Kind = RewardKind.CustomerSkin, Data = SkinDataManager.Instance.GetCustomerSkinData(id) };
            else if (id.StartsWith("SKIN_STAFF", StringComparison.OrdinalIgnoreCase))
                result = new ResolvedReward { Kind = RewardKind.StaffSkin, Data = SkinDataManager.Instance.GetStaffSkinData(id) };
            else if (id.StartsWith("STAFF", StringComparison.OrdinalIgnoreCase))
                result = new ResolvedReward { Kind = RewardKind.Staff, Data = StaffDataManager.Instance.GetStaffData(id) };
            else
            {
                try { result = new ResolvedReward { Kind = RewardKind.Furniture, Data = FurnitureDataManager.Instance.GetFurnitureData(id) }; } catch { }
                if (result?.Data == null)
                    try { result = new ResolvedReward { Kind = RewardKind.Kitchen, Data = KitchenUtensilDataManager.Instance.GetKitchenUtensilData(id) }; } catch { }
                if (result?.Data == null)
                    try { result = new ResolvedReward { Kind = RewardKind.Recipe, Data = FoodDataManager.Instance.GetFoodData(id) }; } catch { }
            }
            return result != null && (result.Kind == RewardKind.Gold || result.Kind == RewardKind.Dia || result.Data != null);
        }

        public MailRewardApplyResult Apply(MailRewardItem reward)
        {
            if (!TryValidate(new[] { reward }, out string error) || !_resolved.TryGetValue(reward.Id, out ResolvedReward resolved))
                return MailRewardApplyResult.Rejected(error ?? "지급 전 원래 계정·Stage·보상 확인에 실패했습니다.");
            switch (resolved.Kind)
            {
                case RewardKind.Gold:
                    long gold = UserInfo.Money;
                    return ApplyOnce(reward, () => UserInfo.AddMoney(reward.Count),
                        () => UserInfo.Money == checked(gold + reward.Count));
                case RewardKind.Dia:
                    int dia = UserInfo.Dia;
                    return ApplyOnce(reward, () => UserInfo.AddDia(reward.Count),
                        () => UserInfo.Dia == checked(dia + reward.Count));
                case RewardKind.Staff:
                    bool accepted = false;
                    bool ownedBefore = UserInfo.IsGiveStaff(_stage, reward.Id);
                    return ApplyOnce(reward, () => accepted = UserInfo.GiveStaff(_stage, (StaffData)resolved.Data),
                        () => UserInfo.IsGiveStaff(_stage, reward.Id) && (accepted || !ownedBefore), () => !accepted);
                case RewardKind.CustomerSkin:
                    return ApplyOnce(reward, () => UserInfo.GiveCustomerSkin((CustomerSkinData)resolved.Data),
                        () => UserInfo.IsGiveCustomerSkin(reward.Id));
                case RewardKind.StaffSkin:
                    bool duplicate = UserInfo.IsGiveStaffSkin(reward.Id);
                    long? tokens = UserInfo.PandaTokens;
                    var skin = (StaffSkinData)resolved.Data;
                    return ApplyOnce(reward, () => UserInfo.GiveStaffSkin(skin),
                        () => duplicate ? tokens.HasValue && UserInfo.PandaTokens == checked(tokens.Value + skin.DuplicationToken) : UserInfo.IsGiveStaffSkin(reward.Id));
                case RewardKind.Furniture:
                    return ApplyOnce(reward, () => UserInfo.GiveFurniture(_stage, (FurnitureData)resolved.Data),
                        () => UserInfo.IsGiveFurniture(_stage, reward.Id));
                case RewardKind.Kitchen:
                    return ApplyOnce(reward, () => UserInfo.GiveKitchenUtensil(_stage, (KitchenUtensilData)resolved.Data),
                        () => UserInfo.IsGiveKitchenUtensil(_stage, reward.Id));
                case RewardKind.GachaItem:
                case RewardKind.Recipe:
                    return ApplyRepeated(reward, resolved);
                default: return MailRewardApplyResult.Rejected("지원하지 않는 보상입니다.");
            }
        }

        private MailRewardApplyResult ApplyOnce(MailRewardItem reward, Action apply, Func<bool> observed, Func<bool> rejected = null)
        {
            bool threw = false;
            try { apply(); } catch { threw = true; }
            if (!IsCurrent()) return MailRewardApplyResult.Unknown(0, "항목 처리 중 원래 계정·Stage가 변경되었습니다.");
            try
            {
                if (observed()) return threw ? MailRewardApplyResult.Partial(reward.Count, "보상은 반영되었으나 알림 예외가 발생했습니다.")
                    : MailRewardApplyResult.Applied(reward.Count);
                if (!threw && rejected != null && rejected()) return MailRewardApplyResult.Rejected("직원 지급이 거절되었습니다.");
            }
            catch { }
            return MailRewardApplyResult.Unknown(0, "보상 변경 결과를 확정할 수 없습니다. 전체 보상을 다시 지급하지 않습니다.");
        }

        private MailRewardApplyResult ApplyRepeated(MailRewardItem reward, ResolvedReward resolved)
        {
            int done = 0;
            for (; done < reward.Count; done++)
            {
                if (!IsCurrent()) return MailRewardApplyResult.Partial(done, "반복 지급 중 원래 계정·Stage가 변경되었습니다.");
                bool accepted = true;
                int before = resolved.Kind == RewardKind.GachaItem ? UserInfo.GetGiveItemCount((GachaItemData)resolved.Data) : 0;
                bool threw = false;
                try
                {
                    if (resolved.Kind == RewardKind.GachaItem) accepted = UserInfo.GiveGachaItem((GachaItemData)resolved.Data);
                    else UserInfo.GiveRecipe((FoodData)resolved.Data);
                }
                catch { threw = true; }
                if (!IsCurrent()) return MailRewardApplyResult.Unknown(done, "반복 지급 결과의 계정이 변경되었습니다.");
                bool applied;
                try { applied = resolved.Kind == RewardKind.GachaItem
                    ? UserInfo.GetGiveItemCount((GachaItemData)resolved.Data) == checked(before + 1)
                    : UserInfo.IsGiveRecipe(reward.Id); }
                catch { return MailRewardApplyResult.Unknown(done, "반복 보상 적용 후 상태를 읽을 수 없습니다."); }
                if (applied)
                {
                    if (threw) return MailRewardApplyResult.Partial(done + 1, "반복 보상 반영 후 알림 예외가 발생했습니다.");
                    continue;
                }
                return !threw && !accepted ? MailRewardApplyResult.Partial(done, "반복 보상 지급이 거절되었습니다.")
                    : MailRewardApplyResult.Unknown(done, "반복 보상 일부 결과를 확인할 수 없습니다.");
            }
            return MailRewardApplyResult.Applied(done);
        }
    }

    #endregion
}

#endif
