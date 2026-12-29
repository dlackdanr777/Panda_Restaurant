using UnityEngine;

public class UIPaymentDia : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private UIPaymentAdSlot _dia01Slot;
    [SerializeField] private UIPaymentSlot _dia02Slot;
    [SerializeField] private UIPaymentSlot _dia03Slot;
    [SerializeField] private UIPaymentSlot _dia04Slot;
    [SerializeField] private UIPaymentSlot _dia05Slot;
    [SerializeField] private UIPaymentSlot _dia06Slot;
    public void SetActive(bool active)
    {
        gameObject.SetActive(active);
    }
    
    public void Show()
    {
        _dia01Slot.Show();
    }

    public void Init(UIPayment uIPayment)
    {
        _dia01Slot.Init(uIPayment, MoneyType.Dia);
        InitProduct(_dia02Slot, uIPayment, PaymentProductCatalog.DiamondProducts[0]);
        InitProduct(_dia03Slot, uIPayment, PaymentProductCatalog.DiamondProducts[1]);
        InitProduct(_dia04Slot, uIPayment, PaymentProductCatalog.DiamondProducts[2]);
        InitProduct(_dia05Slot, uIPayment, PaymentProductCatalog.DiamondProducts[3]);
        InitProduct(_dia06Slot, uIPayment, PaymentProductCatalog.DiamondProducts[4]);
    }
    private static void InitProduct(UIPaymentSlot slot, UIPayment ui, PaymentProductCatalog.DiamondProduct product)
        => slot.Init(ui, MoneyType.Dia, product.Diamonds, product.PriceKrw, product.Id);
}
