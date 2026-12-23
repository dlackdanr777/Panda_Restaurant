using BackEnd;
using Muks.BackEnd;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GetHashScene : MonoBehaviour
{
    [SerializeField] private Button _button;
    [SerializeField] private TMP_InputField _inputField;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        Init();
    }

    private void Init()
    {
        BackendManager.Instance.GuestLoginAsync();

        _button.onClick.RemoveAllListeners();
        _button.onClick.AddListener(OnButtonClicked);
    }



    private void OnButtonClicked()
    {
#if PANDA_QA_PLAYER
        throw new System.InvalidOperationException("Account diagnostics are unavailable in a QA Player.");
#else
        _inputField.text = Backend.Utils.GetGoogleHash();
#endif
    }
}
