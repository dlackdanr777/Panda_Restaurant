using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UIPaymentSlot : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private Button _button;
    [SerializeField] private TextMeshProUGUI _valueText;
    [SerializeField] private TextMeshProUGUI _priceText;

    private UIPayment _uIPayment;
    private MoneyType _moneyType;
    private int _value;
    private int _price;
    private string _productId; // Google Play 상품 ID (Dia 구매 시 사용)

    /// <summary>골드 구매 슬롯 초기화 (다이아로 골드 구매)</summary>
    public void Init(UIPayment uIPayment, MoneyType moneyType, int value, int price)
    {
        _uIPayment = uIPayment;
        _moneyType = moneyType;
        _value = value;
        _price = price;
        _productId = null;

        _valueText.SetText(Utility.ConvertToMoney(value));
        string symbol = moneyType == MoneyType.Dia ? "₩ " : string.Empty;
        _priceText.SetText($"{symbol}{Utility.ConvertToMoney(price)}");

        _button.onClick.RemoveListener(OnButtonClicked);
        _button.onClick.AddListener(OnButtonClicked);
    }

    /// <summary>다이아 구매 슬롯 초기화 (실제 결제 IAP)</summary>
    public void Init(UIPayment uIPayment, MoneyType moneyType, int value, int price, string productId)
    {
        Init(uIPayment, moneyType, value, price);
        _productId = productId;
    }

    private void OnButtonClicked()
    {
        DebugLog.Log($"[UIPaymentSlot] OnButtonClicked : {_moneyType}, {_value}, {_price}, productId={_productId}");

        // 실제 결제 (Google Play IAP)
        if (_moneyType == MoneyType.Dia && !string.IsNullOrEmpty(_productId))
        {
            if (IAPManager.Instance == null)
            {
                Debug.LogError("[UIPaymentSlot] IAPManager.Instance가 null입니다. 씬에 IAPManager가 있는지 확인하세요.");
                PopupManager.Instance?.ShowDisplayText("결제 서비스를 불러오는 중입니다. 잠시 후 다시 시도해주세요.");
                return;
            }

            var payment = _uIPayment;
            IAPManager.Instance.BuyProduct(_productId, diaAmount =>
            {
                if (payment != null) payment.PresentDiaPurchase(diaAmount);
            });
            return;
        }

        // 다이아로 골드 구매
        _uIPayment.OnSlotButtonClicked(_moneyType, _value, _price);
    }
}
