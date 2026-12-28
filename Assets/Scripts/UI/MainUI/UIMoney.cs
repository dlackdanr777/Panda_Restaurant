using Muks.Tween;
using System.Collections;
using TMPro;
using UnityEngine;

public class UIMoney : MonoBehaviour
{
    [Header("Reward feedback")]
    [SerializeField, Range(1f, 1.16f)] private float _arrivalScale = 1.075f;
    [SerializeField, Range(.08f, .4f)] private float _arrivalInterval = .16f;
    [SerializeField] private Color _gainTint = new Color32(255, 193, 90, 255);
    private bool _tinted;
    private int _pulseVersion;

    [Header("Components")]
    [SerializeField] private RectTransform _uiMoney;
    [SerializeField] private TextMeshProUGUI _moneyText;
    [SerializeField] private ParticleSystem _animeEffect;

    [Space]
    [Header("Animations")]
    [SerializeField] private RectTransform _effectSpawnPos;
    public RectTransform EffectSpawnPos => _effectSpawnPos;
    [SerializeField] private RectTransform _animeParent;
    [SerializeField] private float _moveY;
    [SerializeField] private float _moveDuration;
    [SerializeField] private Ease _moveEase;
    [SerializeField] private Color _startColor;

    [Space]
    [Header("Options")]
    [SerializeField] private bool _textAnimeEnable = true;

    private long _currentMoney;
    private Vector3 _tmpScale;
    private Coroutine _moneyAnimeRoutine;
    private readonly HudNumberDisplay _display = new HudNumberDisplay();

    private void Awake()
    {
        Init();
    }

    private void OnEnable()
    {
        _moneyAnimeRoutine = null;
        _currentMoney = ReadMoney();
        _lastArrival = double.NegativeInfinity;
        _display.Forget();
        ApplyText(_currentMoney);
    }

    private void OnDisable()
    {
        ++_pulseVersion;
        if (_tinted && _moneyText) _moneyText.CrossFadeColor(Color.white, 0f, true, false);
        _tinted = false;
        _moneyAnimeRoutine = null;
        if (_uiMoney != null && _tmpScale != Vector3.zero)
        {
            _uiMoney.TweenStop();
            _uiMoney.localScale = _tmpScale;
        }
    }

    private void ApplyText(long value)
    {
        if (_display.Show(value))
            _moneyText.SetText(Utility.ConvertToMoney(value));
    }


    private void Init()
    {

        _currentMoney = ReadMoney();
        _tmpScale = _uiMoney.localScale;

#if UNITY_EDITOR
        if (_editorMoneyOwner != null)
        {
            RequireEditorMoney();
            if (!_editorMoneyInitialized) _editorGold.Changed += OnChangeMoneyEvent;
            _editorMoneyInitialized = true;
            return;
        }
#endif
        UserInfo.OnChangeMoneyHandler += OnChangeMoneyEvent;
    }


    private double _lastArrival = double.NegativeInfinity;

    public void StartAnime()
    {
        Pulse(true);
    }

    private void Pulse(bool gain)
    {
        if (!isActiveAndEnabled || _uiMoney == null || _tmpScale == Vector3.zero) return;
        double now = Time.unscaledTimeAsDouble;
        if (gain && !CurrencyArrival.Ready(now, _lastArrival, Mathf.Clamp(_arrivalInterval, .08f, .4f))) return;
        if (gain) _lastArrival = now;
        if (_moneyText && _moneyText.isActiveAndEnabled && (gain || _tinted))
        {
            _moneyText.CrossFadeColor(gain ? _gainTint : Color.white, 0f, true, false);
            if (gain) _moneyText.CrossFadeColor(Color.white, .22f, true, false);
            _tinted = gain;
        }
        _uiMoney.TweenStop();
        _uiMoney.localScale = _tmpScale;
        if (gain && _animeEffect != null) _animeEffect.Emit(4);
        int version = ++_pulseVersion;
        float peak = gain ? Mathf.Clamp(_arrivalScale, 1f, 1.16f) : .975f;
        _uiMoney.TweenScale(_tmpScale * peak, .08f, Ease.OutQuint).OnComplete(() =>
        {
            if (this != null && version == _pulseVersion && isActiveAndEnabled && _uiMoney != null)
                _uiMoney.TweenScale(_tmpScale, .18f, Ease.OutBack);
        });
    }

    private void OnChangeMoneyEvent()
    {
        if (!gameObject.activeInHierarchy)
            return;

        long addMoney = ReadMoney() - _currentMoney;

        if (addMoney == 0)
            return;

        _currentMoney = ReadMoney();
       
        if(_moneyAnimeRoutine != null)
            StopCoroutine( _moneyAnimeRoutine );

#if UNITY_EDITOR
        if (_editorMoneyOwner != null)
        {
            RequireEditorMoney();
            _editorMoneyNotifications++;
            _editorMoneyRoutine = AddMoneyAnime(addMoney);
            return; // Selected numeric animation is pumped by the owner; unrelated pool/particle/tween effects are outside this UI check.
        }
#endif
        _moneyAnimeRoutine = StartCoroutine(AddMoneyAnime(addMoney));

        Pulse(addMoney > 0);


        if (!_textAnimeEnable)
            return;
            
        string sign = addMoney < 0 ? "" : "+";
        Vector3 spawnPos = _animeParent.transform.position;
        TextMeshProUGUI tmp = ObjectPoolManager.Instance.SpawnTMP(spawnPos, Quaternion.identity, _animeParent);
#if UNITY_EDITOR
        bool apTmp = CustomerPartyManualPlayBootstrap.ApProtectionRequired;
        ObjectPoolManager.ApLeaseToken apTmpLease = default;
        if (apTmp && !ObjectPoolManager.TryCaptureApLease(tmp, out apTmpLease))
            throw new System.InvalidOperationException("AP TMP callback requires the original lease.");
#endif

        tmp.SetText(sign + Utility.ConvertToMoney(addMoney));
        tmp.fontSize = _moneyText.fontSize;
        tmp.rectTransform.sizeDelta = _moneyText.rectTransform.sizeDelta;
        tmp.rectTransform.localScale = _moneyText.rectTransform.localScale;
        tmp.alignment = TextAlignmentOptions.Midline;
        tmp.color = _startColor;

#if UNITY_EDITOR
        if (apTmp && !ObjectPoolManager.TryPrepareApTween<TweenTMPColor>(tmp, tmp, apTmpLease))
            throw new System.InvalidOperationException("AP TMP color tween ownership was not established.");
#endif
        tmp.TweenAlpha(0, _moveDuration, _moveEase);
#if UNITY_EDITOR
        if (apTmp && !ObjectPoolManager.TryPrepareApTween<TweenTransformMoveY>(tmp, tmp, apTmpLease))
            throw new System.InvalidOperationException("AP TMP movement tween ownership was not established.");
#endif
#if UNITY_EDITOR
        if (apTmp)
            tmp.TweenMoveY(spawnPos.y + _moveY, _moveDuration, _moveEase).OnComplete(() => { ObjectPoolManager.TryReturnApTmp(tmp, apTmpLease); });
        else
#endif
        tmp.TweenMoveY(spawnPos.y + _moveY, _moveDuration, _moveEase).OnComplete(() => ObjectPoolManager.Instance.DespawnTmp(tmp));
        tmp.rectTransform.SetAsLastSibling();
    }


    private IEnumerator AddMoneyAnime(long addMoney)
    {
        long startMoney = _display.StartFor(ReadMoney() - addMoney);
        long targetMoney = ReadMoney();
        float time = 0; 

        while(time < 1)
        {
            ApplyText(HudNumberDisplay.Lerp(startMoney, targetMoney, time));
            time += 0.02f * 2.5f;
            yield return YieldCache.WaitForSeconds(0.02f);
        }
        ApplyText(ReadMoney());
        _moneyAnimeRoutine = null;
    }

    private void OnDestroy()
    {
#if UNITY_EDITOR
        if (_editorMoneyOwner != null) { CloseEditorOwnedMoney(_editorMoneyOwner); return; }
#endif
        UserInfo.OnChangeMoneyHandler -= OnChangeMoneyEvent;
        if (_moneyAnimeRoutine != null)
            StopCoroutine(_moneyAnimeRoutine);
        
        _moneyAnimeRoutine = null;        
    }

    private long ReadMoney()
    {
#if UNITY_EDITOR
        if (_editorMoneyOwner != null) { RequireEditorMoney(); return _editorGold.Money; }
#endif
        return UserInfo.Money;
    }

#if UNITY_EDITOR
    private object _editorMoneyOwner;
    private System.Func<bool> _editorMoneyCurrent;
    private UserInfo.EditorOwnedGoldState _editorGold;
    private bool _editorMoneyInitialized, _editorMoneyClosed;
    private IEnumerator _editorMoneyRoutine;
    private int _editorMoneyNotifications;
    public TextMeshProUGUI EditorOwnedMoneyText => _editorMoneyOwner != null ? _moneyText : null;
    public bool EditorOwnedMoneyPending => _editorMoneyRoutine != null;
    public int EditorOwnedMoneyNotifications => _editorMoneyNotifications;
    public void BindEditorOwnedMoney(object owner, System.Func<bool> current, UserInfo.EditorOwnedGoldState gold)
    {
        if (owner == null || current == null || !current() || gold == null || !gold.IsCurrent
            || _editorMoneyOwner != null || gameObject.activeInHierarchy || _moneyAnimeRoutine != null)
            throw new System.InvalidOperationException("Fresh inactive owned Gold UI required before initialization.");
        _editorMoneyOwner = owner; _editorMoneyCurrent = current; _editorGold = gold;
    }
    private void RequireEditorMoney()
    {
        if (_editorMoneyOwner == null || _editorMoneyClosed || _editorMoneyCurrent == null || !_editorMoneyCurrent()
            || _editorGold == null || !_editorGold.IsCurrent)
            throw new System.InvalidOperationException("Gold UI owner ended; no live account fallback.");
    }
    public void InitializeEditorOwnedMoney(object owner)
    {
        RequireEditorMoney();
        if (!ReferenceEquals(owner, _editorMoneyOwner) || gameObject.activeInHierarchy)
            throw new System.InvalidOperationException("Only the inactive owner can initialize Gold UI.");
        Init();
    }
    public void ObserveEditorOwnedEnable(object owner)
    {
        RequireEditorMoney();
        if (!ReferenceEquals(owner, _editorMoneyOwner) || !_editorMoneyInitialized || !gameObject.activeInHierarchy)
            throw new System.InvalidOperationException("Active initialized owned Gold UI required.");
        OnEnable(); // Actual production binding, explicit because non-ExecuteAlways EditMode does not dispatch this lifecycle.
    }
    public bool TickEditorOwnedMoney(object owner)
    {
        RequireEditorMoney();
        if (!ReferenceEquals(owner, _editorMoneyOwner)) throw new System.InvalidOperationException("Different Gold UI owner.");
        if (_editorMoneyRoutine != null && !_editorMoneyRoutine.MoveNext()) _editorMoneyRoutine = null;
        return _editorMoneyRoutine == null;
    }
    public void CloseEditorOwnedMoney(object owner)
    {
        if (!ReferenceEquals(owner, _editorMoneyOwner)) throw new System.InvalidOperationException("Different Gold UI owner.");
        if (_editorMoneyClosed) return;
        _editorMoneyClosed = true;
        if (_editorGold != null && _editorMoneyInitialized) _editorGold.Changed -= OnChangeMoneyEvent;
        (_editorMoneyRoutine as System.IDisposable)?.Dispose();
        _editorMoneyRoutine = null; _editorMoneyInitialized = false;
        _editorGold = null; _editorMoneyCurrent = () => false;
    }
#endif
}
