using UnityEngine;
using UnityEngine.UI;

public class UIOpenURLButton : MonoBehaviour
{
    [SerializeField] private Button _button;
    [SerializeField] private string _url;

    void Awake()
    {
        _button.onClick.AddListener(OnButtonClicked);
    }


    private void OnButtonClicked()
    {
#if !PANDA_QA_PLAYER
        Application.OpenURL(_url);
#else
        Debug.LogWarning("External URL opening is disabled in the QA Player.");
#endif
    }
}
