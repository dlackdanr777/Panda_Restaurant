using UnityEngine;

public class UIPaymentGold : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private UIPaymentAdSlot _coin01Slot;
    [SerializeField] private UIPaymentSlot _coin02Slot;
    [SerializeField] private UIPaymentSlot _coin03Slot;
    [SerializeField] private UIPaymentSlot _coin04Slot;
    [SerializeField] private UIPaymentSlot _coin05Slot;
    [SerializeField] private UIPaymentSlot _coin06Slot;

    public void SetActive(bool active)
    {
        gameObject.SetActive(active);
    }
    
    public void Show()
    {
        _coin01Slot.Show();
    }

    public void Init(UIPayment uIPayment)
    {
        _coin01Slot.Init(uIPayment, MoneyType.Gold);
        InitProduct(_coin02Slot, uIPayment, PaymentProductCatalog.GoldExchanges[0]);
        InitProduct(_coin03Slot, uIPayment, PaymentProductCatalog.GoldExchanges[1]);
        InitProduct(_coin04Slot, uIPayment, PaymentProductCatalog.GoldExchanges[2]);
        InitProduct(_coin05Slot, uIPayment, PaymentProductCatalog.GoldExchanges[3]);
        InitProduct(_coin06Slot, uIPayment, PaymentProductCatalog.GoldExchanges[4]);
    }
    private static void InitProduct(UIPaymentSlot slot, UIPayment ui, PaymentProductCatalog.GoldExchange product)
        => slot.Init(ui, MoneyType.Gold, product.Gold, product.DiamondCost);
}
