using UnityEngine;
using UnityEngine.Audio;

public class SinkKitchenUtensil : KitchenUtensil
{
    [Space]
    [Header("Sink")]
    [SerializeField] private SinkGaugeBar _sinkGaugeBar;
    [SerializeField] private SpriteTouchEvent _touchEvent;
    [SerializeField] private AudioSource _washingSound;
    [SerializeField] private GameObject _washingEffect;
    [SerializeField] private ParticleSystem _chefEffect;

    [Header("Tutorial")]
    [SerializeField] private AudioMixerGroup _tutorialAudioMixerGroup;

    private bool _isStaffWashing;
    public bool IsStaffWashing => _isStaffWashing;
    private bool _isTouchWashing;
    private float _washGauge;
    private AudioMixerGroup _originalAudioMixerGroup;

    public Staff UseStaff => _useStaff;
    public void SetUseStaff(Staff staff) => _useStaff = staff;
    private Staff _useStaff;

    public override void Init(ERestaurantFloorType floor)
    {
        base.Init(floor);
        _isStaffWashing = false;
        _isTouchWashing = false;
        _washGauge = 0;
        _sinkGaugeBar.Init(floor);
        _washingSound.Stop();
        _washingEffect.SetActive(false);
        _originalAudioMixerGroup = _washingSound.outputAudioMixerGroup;
        _touchEvent.AddDownEvent(TouchDownEvent);
        _touchEvent.AddUpEvent(TouchUpEvent);
        UpdateSink();

        UserInfo.OnChangeSinkBowlHandler += UpdateSink;
        UserInfo.OnChangeMaxSinkBowlHandler += OnChangeMaxBowlCount;
        SetChefEffect(false);
    }

    public void SetChefEffect(bool isOn)
    {
        _chefEffect.gameObject.SetActive(isOn);
    }
    
    public int GetSinkBowlCount()
    {
        return UserInfo.GetSinkBowlCount(UserInfo.CurrentStage, _floorType);
    }


    private void OnChangeMaxBowlCount()
    { 
        _sinkGaugeBar.OnChangeMaxBowlCount();
        UpdateSink();
    }


    private void UpdateSink()
    {
        int cntBowlCount = UserInfo.GetSinkBowlCount(UserInfo.CurrentStage, _floorType);
        int maxBowlCount = UserInfo.GetMaxSinkBowlCount(UserInfo.CurrentStage, _floorType);

        if (maxBowlCount <= 0)
        {
            _sinkGaugeBar.SetGauge(0, 0, 0);
            return;
        }

        float oneBowlGauge = 1f / maxBowlCount;
        float gauge = (float)cntBowlCount / maxBowlCount;
        gauge = Mathf.Clamp(gauge - (oneBowlGauge * _washGauge), 0, 1);
        _sinkGaugeBar.SetGauge(cntBowlCount, maxBowlCount, gauge);
    }


    private void FixedUpdate()
    {
        // if (UserInfo.IsTutorialStart)
        // {
        //     _isTouchWashing = false;
        //     _isStaffWashing = false;
        //     _washingEffect.gameObject.SetActive(false);
        //     _washingSound.Stop();
        // }

        if (UserInfo.GetSinkBowlCount(UserInfo.CurrentStage, _floorType) <= 0)
        {
            _washGauge = 0;

            if (_washingEffect.activeSelf)
            {
                _washingEffect.SetActive(false);
                _chefEffect.gameObject.SetActive(false);
                _washingSound.Stop();
            }
            return;
        }

        if (!_isTouchWashing && !_isStaffWashing)
        {
            _washingEffect.SetActive(false);
            _chefEffect.gameObject.SetActive(false);
            _washingSound.Stop();
            return;
        }

        if (!_washingEffect.activeSelf)
        {
            _washingEffect.SetActive(true);
            _washingSound.Play();
        }

        _chefEffect.gameObject.SetActive(_isTouchWashing || _isStaffWashing);

        if (1 <= _washGauge)
        {
            var stage = UserInfo.CurrentStage;
            bool lastDish = _isTouchWashing && UserInfo.GetSinkBowlCount(stage, _floorType) == 1;
            UserInfo.SubSinkBowlCount(stage, _floorType);
            _washGauge = 0;
            if (lastDish && UserInfo.GetSinkBowlCount(stage, _floorType) == 0)
            {
                var sound = SoundManager.TryGetExistingInstance();
                if (sound != null && sound.DishDone != null)
                    sound.PlayEffectAudio(sound.GetHallEffectType(_floorType, RestaurantType.Kitchen), sound.DishDone);
            }
        }

        _washGauge += (Time.deltaTime / (_isTouchWashing && _isStaffWashing ? 1 : 2) * GameManager.Instance.GetEquipKitchenUtensilDishWashSpeedMul(_floorType));
        UpdateSink();
    }

    public void StartStaffAction()
    {
        _washingEffect.SetActive(true);
        _washingSound.Play();
        _isStaffWashing = true;
    }

    // 이미 세션 중인 상태를 유지 - 사운드 재시작 없이 _isStaffWashing만 갱신
    public void ContinueStaffAction()
    {
        _isStaffWashing = true;
    }

    public void EndStaffAction()
    {
        _isStaffWashing = false;
    }


    public void TouchDownEvent()
    {
        _isTouchWashing = true;
        if(UserInfo.IsTutorialStart)
        {
            _washingSound.outputAudioMixerGroup = _tutorialAudioMixerGroup;
        }
        else
        {
            _washingSound.outputAudioMixerGroup = _originalAudioMixerGroup;
        }

    }


    public void TouchUpEvent()
    {
        _isTouchWashing = false;
    }

    protected override void SetRendererScale(KitchenUtensilData data)
    {
        base.SetRendererScale(data);
        if (_batchType == KitchenUtensilBatchType.Lower)
        {
            _spriteRenderer.transform.localPosition -= new Vector3(0, 0.7f, 0);
        }

    }


    private void OnDestroy()
    {
        UserInfo.OnChangeSinkBowlHandler -= UpdateSink;
        UserInfo.OnChangeMaxSinkBowlHandler -= OnChangeMaxBowlCount;
    }
}
