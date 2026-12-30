using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UISettingUserId : MonoBehaviour
{
    [SerializeField] private Button _copyButton;
    [SerializeField] private TextMeshProUGUI _idText;


    public void Init(string userId, bool isStatus = false)
    {
        if (isStatus) PandaEnglish.Bind(_idText, "settings.userId", "settings.notSignedIn", userId);
        else PandaEnglish.Clear(_idText, userId);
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
        PopupManager.Instance.ShowDisplayText(() => PandaEnglish.Text("settings.userId.copied", "UserID \ubcf5\uc0ac\uac00 \uc644\ub8cc\ub418\uc5c8\uc2b5\ub2c8\ub2e4."));
    }
}
