using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class UIRestaurantAdminTabButton : MonoBehaviour
{
    [SerializeField] private Button _button;
    [SerializeField] private TextMeshProUGUI _text;
    private Color _normalBackground;
    private Color _normalText;

    private void Awake()
    {
        if (_button && _button.targetGraphic)
            _normalBackground = _button.targetGraphic.color;
        if (_text) _normalText = _text.color;
    }


    public void OnClickEvent(UnityAction action)
    {
        _button.onClick.RemoveAllListeners();
        _button.onClick.AddListener(action);
    }

    public void SelectButton()
    {
        _text.color = new Color32(88, 54, 37, 255);
        if (_button && _button.targetGraphic)
            _button.targetGraphic.color = new Color32(198, 235, 133, 255);
    }

    public void UnselectedButton()
    {
        _text.color = _normalText.a > 0 ? _normalText : new Color(0.0f, 0.0f, 0.0f, 0.7f);
        if (_button && _button.targetGraphic)
            _button.targetGraphic.color = _normalBackground.a > 0 ? _normalBackground : Color.white;
    }
}
