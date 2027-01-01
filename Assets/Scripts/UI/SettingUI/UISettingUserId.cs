using Muks.BackEnd;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UISettingUserId : MonoBehaviour
{
    [SerializeField] private Button _copyButton;
    [SerializeField] private TextMeshProUGUI _idText;
    private string _boundId;
    private bool _initialized;
    private float _refreshAt;


    // Retain the existing entry point. Display-only strings must never become copy credentials.
    public void Init(string userId)
    {
        if (!_copyButton || !_idText)
        {
            if (_copyButton) _copyButton.interactable = false;
            if (_idText) _idText.text = string.Empty;
            return;
        }
        _copyButton.onClick.RemoveListener(OnCopyButtonClicked);
        _copyButton.onClick.AddListener(OnCopyButtonClicked);
        _initialized = true;
        RefreshId();
    }

    private void OnEnable()
    {
        if (_initialized) RefreshId();
    }

    private void OnDisable()
    {
        if (!_initialized) return;
        _boundId = null;
        if (_copyButton) _copyButton.interactable = false;
        if (_idText) _idText.text = string.Empty;
    }

    private void OnDestroy()
    {
        if (_copyButton) _copyButton.onClick.RemoveListener(OnCopyButtonClicked);
    }

    private void Update()
    {
        if (_initialized && Time.unscaledTime >= _refreshAt) RefreshId();
    }

    private void RefreshId()
    {
        _refreshAt = Time.unscaledTime + .5f;
        if (!_copyButton || !_idText) return;
        _boundId = BackendManager.ReadSettingsGamerId();
#if PANDA_QA_PLAYER
        string shown = "QA";
#else
        string shown = _boundId ?? PandaEnglish.Text("settings.userId.unavailable", "ID \uD655\uC778 \uBD88\uAC00");
#endif
        if (_idText.text != shown) _idText.text = shown;
        if (_copyButton.interactable != (_boundId != null))
            _copyButton.interactable = _boundId != null;
    }

    private static bool CanCopy(string bound, string shown, string current)
    {
        return !string.IsNullOrWhiteSpace(bound) && bound == shown && bound == current;
    }

    private void OnCopyButtonClicked()
    {
        if (!_initialized || !isActiveAndEnabled || !_copyButton || !_idText ||
            !_copyButton.isActiveAndEnabled || !_copyButton.IsInteractable() || !_idText.isActiveAndEnabled) return;
        string current = BackendManager.ReadSettingsGamerId();
        if (!CanCopy(_boundId, _idText.text, current))
        {
            RefreshId();
            return;
        }

        GUIUtility.systemCopyBuffer = current;
        PopupManager.Instance.ShowDisplayText(() => PandaEnglish.Text("settings.userId.copied", "UserID \ubcf5\uc0ac\uac00 \uc644\ub8cc\ub418\uc5c8\uc2b5\ub2c8\ub2e4."));
    }
}
