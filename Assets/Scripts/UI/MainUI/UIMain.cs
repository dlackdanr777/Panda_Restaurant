using System.Collections;
using Muks.Tween;
using TMPro;
using UnityEngine;

public class UIMain : MonoBehaviour
{

    private const int AdCustomerTime = 180; // 3분

    [Header("Components")]
    [SerializeField] private CustomerController _customerController;
    [SerializeField] private UIImageAndText _customerCountImage;
    [SerializeField] private GameObject _customerMaxCountImage;
    [SerializeField] private WatchAdButton _watchAdButton;
    [SerializeField] private TextMeshProUGUI _customerCountText;
    private TimeManager _subscribedTimeManager;
    private GameManager _subscribedGameManager;
    private int _shownCustomerCount = -1;
    private int _shownMaxCustomerCount = -1;
    private int _shownRemainCustomerCount = -1;

    private void Awake()
    {
        _customerController.OnChangeCustomerHandler += OnChangeCustomerCountEvent;
        _customerController.OnGuideCustomerHandler += OnChangeCustomerCountEvent;
        _subscribedGameManager = GameManager.Instance;
        _subscribedGameManager.OnChangeMaxWaitCustomerCountHandler += OnChangeCustomerCountEvent;

        _customerController.OnAddCustomerHandler += OnUpdateAdButtonEvent;
        _customerController.OnGuideCustomerHandler += OnUpdateAdButtonEvent;
        _subscribedGameManager.OnChangeMaxWaitCustomerCountHandler += OnUpdateAdButtonEvent;
        _subscribedTimeManager = TimeManager.Instance;
        _subscribedTimeManager.OnRemoveTimeHandler += OnRemoveTimeEvent;

        _watchAdButton.OnAdRewarded += OnAdButtonClicked;
        _watchAdButton.OnDiaRewarded += OnDiaButtonClicked;
        RefreshCustomerCount(true);
        RefreshAdButton(true);
    }

    private void OnAdButtonClicked()
    {
        UserInfo.AddAddCustomerAdCount();
        TimeManager.Instance.SetTime(ConstValue.AD_TIME_CUSTOMER, AdCustomerTime);
        StopAllCoroutines();
        StartCoroutine(AddCustomerRoutine());
    }

    private void OnDiaButtonClicked()
    {
        UserInfo.AddAddCustomerDiaCount();
        DebugLog.Log("UIMain Dia Clicked");
        TimeManager.Instance.SetTime(ConstValue.AD_TIME_CUSTOMER, AdCustomerTime);
        StopAllCoroutines();
        StartCoroutine(AddCustomerRoutine());
    }


    private void OnEnable()
    {
        RefreshCustomerCount(true);
    }

    private void OnRemoveTimeEvent(string key)
    {
        if (key != ConstValue.AD_TIME_CUSTOMER) return;

        OnUpdateAdButtonEvent();
    }


    private void OnUpdateAdButtonEvent()
    {
        RefreshAdButton(false);
    }

    private void RefreshAdButton(bool force)
    {
        // if(!TimeManager.Instance.IsAddTime(AdCustomerTimeKey) ||  _customerController.IsMaxCount || 10 <= UserInfo.AddCustomerAdCount)
        // {
        //     _watchAdButton.gameObject.SetActive(false);
        //     return;
        // }

        if (!_watchAdButton.gameObject.activeSelf)
            _watchAdButton.gameObject.SetActive(true);

        int remain = GameManager.Instance.MaxWaitCustomerCount - _customerController.Count;
        if (!force && remain == _shownRemainCustomerCount)
            return;

        _shownRemainCustomerCount = remain;
        _customerCountText.SetText("X " + remain.ToString());
    }


    private void OnChangeCustomerCountEvent()
    {
        RefreshCustomerCount(false);
    }

    private void RefreshCustomerCount(bool force)
    {
        int count = _customerController.Count;
        int maxCount = GameManager.Instance.MaxWaitCustomerCount;
        if (!force && count == _shownCustomerCount && maxCount == _shownMaxCustomerCount)
            return;

        _shownCustomerCount = count;
        _shownMaxCustomerCount = maxCount;

        if (count <= 9)
        {
            _customerCountImage.gameObject.SetActive(false);
            _customerMaxCountImage.gameObject.SetActive(false);
            return;
        }

        else if (count < maxCount)
        {
            _customerCountImage.gameObject.SetActive(true);
            _customerMaxCountImage.SetActive(false);
            _customerCountImage.SetText(Mathf.Clamp(count - 9, 0, 30).ToString());
        }

        else if (maxCount <= count)
        {
            _customerMaxCountImage.SetActive(true);
            _customerCountImage.gameObject.SetActive(false);
        }
    }

    private IEnumerator AddCustomerRoutine()
    {
        while (!CustomerController.IsMaxCount)
        {
            if (!_customerController.TryAddCustomer()) break;
            yield return YieldCache.WaitForSeconds(0.3f);
        }

        OnUpdateAdButtonEvent();
    }

    private void OnDestroy()
    {
        if (_watchAdButton != null)
        {
            _watchAdButton.OnAdRewarded -= OnAdButtonClicked;
            _watchAdButton.OnDiaRewarded -= OnDiaButtonClicked;
        }

        if (_customerController != null)
        {
            _customerController.OnChangeCustomerHandler -= OnChangeCustomerCountEvent;
            _customerController.OnGuideCustomerHandler -= OnChangeCustomerCountEvent;
            _customerController.OnAddCustomerHandler -= OnUpdateAdButtonEvent;
            _customerController.OnGuideCustomerHandler -= OnUpdateAdButtonEvent;
        }

        if (_subscribedGameManager != null)
        {
            _subscribedGameManager.OnChangeMaxWaitCustomerCountHandler -= OnChangeCustomerCountEvent;
            _subscribedGameManager.OnChangeMaxWaitCustomerCountHandler -= OnUpdateAdButtonEvent;
        }
        _subscribedGameManager = null;

        if (_subscribedTimeManager != null)
            _subscribedTimeManager.OnRemoveTimeHandler -= OnRemoveTimeEvent;
        _subscribedTimeManager = null;

        StopAllCoroutines();
    }

}
