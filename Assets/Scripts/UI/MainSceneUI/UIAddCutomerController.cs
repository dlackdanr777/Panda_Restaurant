using Muks.Tween;
using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class UIAddCutomerController : MonoBehaviour
{
    public event Action OnAddCustomerHandelr;

    public Image MarketerSkillEffect => _marketerImage.MarketerSkillEffect;

    [Header("Components")]
    [SerializeField] private TableManager _tableManager;
    [SerializeField] private CustomerController _customerController;

    [Space]
    [Header("Buttons")]
    [SerializeField] private FillAmountButton _addCustomerButton;
    [SerializeField] private UIMarketerImage _marketerImage;

    [Space]
    [Header("Audios")]
    [SerializeField] private AudioSource _audioSource;
    [SerializeField] private AudioClip _callSound;

    private Vector3 _addCustomerButtonTmpPos;
    private Vector3 _addCustomerButtonTmpScale;

    private TweenData _tweenData;
    private int _shakeVersion;
    private bool _subscribed;
    private CustomerController _subscribedController;
    private UnityAction _addCustomerClickAction;

    private static readonly float[] ShakeOffsets = { 10f, -8f, 7f, -3f, 0f };
    private static readonly float[] ShakeDurations = { 0.05f, 0.03f, 0.02f, 0.02f, 0.1f };

    private void Awake()
    {
        if (_subscribed) return;
        _subscribed = true;

        _marketerImage.Init();
        _addCustomerButtonTmpPos = _addCustomerButton.transform.position;
        _addCustomerButtonTmpScale = _addCustomerButton.transform.localScale;
        _addCustomerClickAction = () => OnAddCustomerButtonClicked(true);
        _addCustomerButton.AddListener(_addCustomerClickAction);

        _subscribedController = _customerController;
        _subscribedController.OnAddCustomerHandler += OnAddCustomerEvent;
        _subscribedController.OnMaxCustomerHandler += OnMaxCustomerEvent;
        _subscribedController.OnAddTabCountHandler += OnAddTabCountEvent;
    }

    private void OnDisable()
    {
        bool wasShaking = _tweenData != null;
        StopShake();
        if (_subscribed && wasShaking)
        {
            _addCustomerButton.transform.position = _addCustomerButtonTmpPos;
            _addCustomerButton.transform.localScale = _addCustomerButtonTmpScale;
        }
    }

    private void OnDestroy()
    {
        StopShake();
        if (!_subscribed) return;
        _subscribed = false;

        if (_subscribedController != null)
        {
            _subscribedController.OnAddCustomerHandler -= OnAddCustomerEvent;
            _subscribedController.OnMaxCustomerHandler -= OnMaxCustomerEvent;
            _subscribedController.OnAddTabCountHandler -= OnAddTabCountEvent;
        }
        _subscribedController = null;

        // Only the listener registered here is removed; other owners of the button keep theirs.
        if (_addCustomerButton != null && _addCustomerClickAction != null)
            _addCustomerButton.RemoveListener(_addCustomerClickAction);
        _addCustomerClickAction = null;
    }


    public void OnAddCustomerButtonClicked(bool isSoundPlay)
    {
        _customerController.AddTabCount();

        if (isSoundPlay)
            _audioSource.PlayOneShot(_callSound);
    }

    // A new shake invalidates callbacks of the previous one, so an old completion can not overwrite the new motion.
    private void StopShake()
    {
        _shakeVersion++;
        _tweenData?.Clear();
        _tweenData = null;
    }

    private void OnMaxCustomerEvent()
    {
        StopShake();
        _addCustomerButton.transform.position = _addCustomerButtonTmpPos;
        _addCustomerButton.transform.localScale = _addCustomerButtonTmpScale;
        PlayShakeStep(_shakeVersion, 0);
    }

    private void PlayShakeStep(int version, int step)
    {
        if (version != _shakeVersion || step >= ShakeOffsets.Length)
            return;

        TweenData tween = _addCustomerButton.TweenMoveX(_addCustomerButtonTmpPos.x + ShakeOffsets[step], ShakeDurations[step]);
        _tweenData = tween;
        if (step < ShakeOffsets.Length - 1)
            tween.OnComplete(() => PlayShakeStep(version, step + 1));
    }

    private void OnAddCustomerEvent()
    {
        _addCustomerButton.SetFillAmonut(0);
        _marketerImage.StartAnime();
        OnAddCustomerHandelr?.Invoke();
    }

    private void OnAddTabCountEvent()
    {
        int tabCount = _customerController.TabCount;
        int totalTabCount = GameManager.Instance.TotalTabCount;
        _addCustomerButton.SetFillAmountNoAnime(CustomerCallFill.Compute(tabCount - 1, totalTabCount));
        _addCustomerButton.SetFillAmonut(CustomerCallFill.Compute(tabCount, totalTabCount));
        _marketerImage.StartAnime();
    }
}
