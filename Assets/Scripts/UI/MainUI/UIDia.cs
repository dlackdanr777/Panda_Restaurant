using Muks.Tween;
using System.Collections;
using TMPro;
using UnityEngine;

public class UIDia : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private RectTransform _uiDia;
    [SerializeField] private TextMeshProUGUI _diaText;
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

    private int _currentDia;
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
        _lastArrival = double.NegativeInfinity;
        _display.Forget();
        _currentDia = UserInfo.Dia;
        ApplyText(_currentDia);
    }

    private void OnDisable()
    {
        _moneyAnimeRoutine = null;
        if (_uiDia != null && _tmpScale != Vector3.zero)
        {
            _uiDia.TweenStop();
            _uiDia.localScale = _tmpScale;
        }
    }

    private void ApplyText(long value)
    {
        if (_display.Show(value))
            _diaText.SetText(Utility.ConvertToMoney(value));
    }


    private void Init()
    {
        _diaText.text = Utility.ConvertToMoney(UserInfo.Dia);
        _display.Show(UserInfo.Dia);
        _currentDia = UserInfo.Dia;
        _tmpScale = _uiDia.localScale;

        UserInfo.OnChangeDiaHandler += OnChangeDiaEvent;
    }


    private double _lastArrival = double.NegativeInfinity;

    public void StartAnime()
    {
        Pulse(true);
    }

    private void Pulse(bool gain)
    {
        if (!isActiveAndEnabled || _uiDia == null || _tmpScale == Vector3.zero) return;
        double now = Time.unscaledTimeAsDouble;
        if (gain && !CurrencyArrival.Ready(now, _lastArrival, .12)) return;
        if (gain) _lastArrival = now;
        _uiDia.TweenStop();
        _uiDia.localScale = _tmpScale;
        if (gain && _animeEffect != null) _animeEffect.Emit(5);
        float peak = gain ? 1.135f : .956f;
        _uiDia.TweenScale(_tmpScale * peak, .065f, Ease.InQuad).OnComplete(() =>
        {
            if (this != null && isActiveAndEnabled && _uiDia != null)
                _uiDia.TweenScale(_tmpScale, .155f, Ease.OutBack);
        });
    }

    private void OnChangeDiaEvent()
    {
        if (!gameObject.activeInHierarchy)
            return;

        int addDia = UserInfo.Dia - _currentDia;

        if (addDia == 0)
            return;

        _currentDia = UserInfo.Dia;

        if (_moneyAnimeRoutine != null)
            StopCoroutine(_moneyAnimeRoutine);

        _moneyAnimeRoutine = StartCoroutine(AddDiaAnime(addDia));

        Pulse(addDia > 0);

        if (!_textAnimeEnable)
            return;

        string sign = addDia < 0 ? "" : "+";
        Vector3 spawnPos = _animeParent.transform.position;
        TextMeshProUGUI tmp = ObjectPoolManager.Instance.SpawnTMP(spawnPos, Quaternion.identity, _animeParent);
#if UNITY_EDITOR
        bool apTmp = CustomerPartyManualPlayBootstrap.ApProtectionRequired;
        ObjectPoolManager.ApLeaseToken apTmpLease = default;
        if (apTmp && !ObjectPoolManager.TryCaptureApLease(tmp, out apTmpLease))
            throw new System.InvalidOperationException("AP TMP callback requires the original lease.");
#endif

        tmp.text = sign + Utility.ConvertToMoney(addDia);
        tmp.fontSize = _diaText.fontSize;
        tmp.rectTransform.sizeDelta = _diaText.rectTransform.sizeDelta;
        tmp.rectTransform.localScale = _diaText.rectTransform.localScale;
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


    private IEnumerator AddDiaAnime(int addDia)
    {
        int startDia = (int)_display.StartFor(UserInfo.Dia - addDia);
        int targetDia = UserInfo.Dia;
        float time = 0;

        while (time < 1)
        {
            ApplyText(HudNumberDisplay.Lerp(startDia, targetDia, time));
            time += 0.02f * 2.5f;
            yield return YieldCache.WaitForSeconds(0.02f);
        }

        ApplyText(UserInfo.Dia);
        _moneyAnimeRoutine = null;
    }

    private void OnDestroy()
    {
        UserInfo.OnChangeDiaHandler -= OnChangeDiaEvent;
        if (_moneyAnimeRoutine != null)
            StopCoroutine(_moneyAnimeRoutine);
        
        _moneyAnimeRoutine = null;
    }

}
