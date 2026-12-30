using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UISettingUserId : MonoBehaviour
{
    [SerializeField] private Button _copyButton;
    [SerializeField] private TextMeshProUGUI _idText;


    public void Init(string userId)
    {
        _idText.text = userId;
        _copyButton.onClick.AddListener(OnCopyButtonClicked);
    }


    private void OnCopyButtonClicked()
    {
        string copyStr = _idText.text;
        if(string.IsNullOrWhiteSpace(copyStr))
        {

            return;
        }

        GUIUtility.systemCopyBuffer = copyStr;
        PopupManager.Instance.ShowDisplayText("UserID \uBCF5\uC0AC\uB97C \uC644\uB8CC\uD588\uC2B5\uB2C8\uB2E4.");
    }
}
