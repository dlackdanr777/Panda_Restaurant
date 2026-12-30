using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UIStatusPreviewSlot : MonoBehaviour
{
    [SerializeField] private UIPictorialBookGachaItemSlot _gachaItemSlot;
    [SerializeField] private TextMeshProUGUI _nameText;
    [SerializeField] private TextMeshProUGUI _descriptionText;
    [SerializeField] private Button _button;

    private Action<GachaItemData> _onClick;
    private GachaItemData _data;
    public void Init(Action<GachaItemData> onClick = null)
    {
        _onClick = onClick;
        _button.onClick.AddListener(OnButtonClicked);
    }

    public void SetData(GachaItemData data)
    {
        if (data == null)
        {
            _data = null;
            gameObject.SetActive(false);
            return;
        }
        _data = data;
        gameObject.SetActive(true);
        _gachaItemSlot.SetData(data);
        UpgradeType upgradeType = data.UpgradeType;

        UpgradeType shownType = data.UpgradeType;
        float shownValue = Utility.GetGachaItemEffectValue(data);
        PandaStatusPresentation.BindItem(_nameText,_descriptionText,data,shownValue);
    }

    private void OnButtonClicked()
    {
        if (_data == null)
            return;

        _onClick?.Invoke(_data);    
    }
}
