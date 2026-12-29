using TMPro;
using UnityEngine;

public class UImanagementManagementGroup : UIManagementLayoutGroup
{
    private GameManager _subscribedGameManager;
    [SerializeField, Range(0f, 16f)] private float _valueInset = 4f;
    private void PrepareValue(TextMeshProUGUI label)
    {
        if (!label) return;
        PandaUiPolish.Label(label, TextAlignmentOptions.MidlineRight, PandaUiPolish.Ink);
        var m = label.margin;
        m.z = Mathf.Max(m.z, _valueInset);
        label.margin = m;
        if (!label.enableAutoSizing)
        {
            float size = label.fontSize;
            label.enableAutoSizing = true;
            label.fontSizeMin = size * .78f;
            label.fontSizeMax = size;
        }
        label.textWrappingMode = TextWrappingModes.NoWrap;
    }

    [SerializeField] private TextMeshProUGUI _tipPerMinuteValue;
    [SerializeField] private TextMeshProUGUI _totalMoneyValue;
    [SerializeField] private TextMeshProUGUI _currentScoreValue;
    [SerializeField] private TextMeshProUGUI _totalCustomerValue;

    public override void EnableLayout(ERestaurantFloorType floor)
    {
        OnChangeTipPerMinuteEvent();
        OnChangeMoneyEvent();
        OnAddCustomerEvent();
        OnChangeCurrentScoreEvent();
    }

    public override void Init()
    {
        PrepareValue(_tipPerMinuteValue);
        PrepareValue(_totalMoneyValue);
        PrepareValue(_currentScoreValue);
        PrepareValue(_totalCustomerValue);
        _subscribedGameManager = GameManager.Instance;
        _subscribedGameManager.OnChangeTipPerMinuteHandler += OnChangeTipPerMinuteEvent;
        UserInfo.OnAddCustomerCountHandler += OnAddCustomerEvent;
        UserInfo.OnChangeMoneyHandler += OnChangeMoneyEvent;
        UserInfo.OnChangeScoreHandler += OnChangeCurrentScoreEvent;
        _subscribedGameManager.OnChangeScoreHandler += OnChangeCurrentScoreEvent;
    }


    private void OnChangeTipPerMinuteEvent()
    {
        if (!gameObject.activeInHierarchy)
            return;

        _tipPerMinuteValue.text = Utility.ConvertToMoney(GameManager.Instance.TipPerMinute);
    }


    private void OnAddCustomerEvent()
    {
        if (!gameObject.activeInHierarchy)
            return;

        _totalCustomerValue.text = Utility.ConvertToMoney(UserInfo.TotalCumulativeCustomerCount);
    }


    private void OnChangeMoneyEvent()
    {
        if (!gameObject.activeInHierarchy)
            return;

        _totalMoneyValue.text = Utility.ConvertToMoney(UserInfo.TotalAddMoney);
    }

    private void OnChangeCurrentScoreEvent()
    {
        if (!gameObject.activeInHierarchy)
            return;

        _currentScoreValue.text = Utility.ConvertToMoney(UserInfo.Score);
    }

    private void OnDestroy()
    {
        if (_subscribedGameManager != null)
            _subscribedGameManager.OnChangeTipPerMinuteHandler -= OnChangeTipPerMinuteEvent;
        UserInfo.OnAddCustomerCountHandler -= OnAddCustomerEvent;
        UserInfo.OnChangeMoneyHandler -= OnChangeMoneyEvent;
        UserInfo.OnChangeScoreHandler -= OnChangeCurrentScoreEvent;
        if (_subscribedGameManager != null)
            _subscribedGameManager.OnChangeScoreHandler -= OnChangeCurrentScoreEvent;
        _subscribedGameManager = null;
    }   
}
