using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UIManagementLayout : MonoBehaviour
{
    [Serializable]
    public struct LayoutGroupData
    {
        [SerializeField] private string _name;
        public string Name => _name;

        [SerializeField] private UIManagementLayoutGroup _layoutGroup;
        public UIManagementLayoutGroup LayoutGroup => _layoutGroup;
    }

    [Header("Components")]
    [SerializeField] private TextMeshProUGUI _layoutTitle;
    [SerializeField] private Button _leftButton;
    [SerializeField] private Button _rightButton;
    [SerializeField] private UIManagementLayoutGroup[] _layouts;
    [SerializeField] private LayoutGroupData[] _layoutGroups;


    private int _currentIndex = 0;
    private ERestaurantFloorType _currentFloor;

    public void Init()
    {
        PandaUiPolish.Press(_leftButton);
        PandaUiPolish.Press(_rightButton);
        _leftButton.onClick.AddListener(() => OnButtonClicked(-1));
        _rightButton.onClick.AddListener(() => OnButtonClicked(1));

        for (int i = 0; i < _layoutGroups.Length; i++)
        {
            _layoutGroups[i].LayoutGroup.Init();
        }
        SelectLayout();
    }


    public void ResetLayout(ERestaurantFloorType floor)
    {
        _currentFloor = floor;
        _currentIndex = 0;
        SelectLayout();
    }

    public void UpdateLayout(ERestaurantFloorType floor)
    {
        _currentFloor = floor;
        SelectLayout();
    }


    private void OnButtonClicked(int dir)
    {
        _currentIndex = (_currentIndex + dir + _layouts.Length) % _layouts.Length;
        SelectLayout();
    }
    

    private void SelectLayout()
    {
        for (int i = 0; i < _layoutGroups.Length; i++)
        {
            if (i == _currentIndex)
            {
                _layoutGroups[i].LayoutGroup.gameObject.SetActive(true);
                _layoutGroups[i].LayoutGroup.EnableLayout(_currentFloor);
                SetTitlePresentation(i);
            }
            else
            {
                _layoutGroups[i].LayoutGroup.gameObject.SetActive(false);
            }
        }
    }



    // Shared by page selection and isolated UI verification; no layout/account initialization.
    public void SetTitlePresentation(int pageIndex)
    {
        if (_layoutTitle == null || pageIndex < 0 || pageIndex >= _layoutGroups.Length) return;
        string korean = _layoutGroups[pageIndex].Name;
        string key;
        switch (korean)
        {
            case "\uC218\uC775 \uD604\uD669": key = "income"; break;
            case "\uC774\uB2EC\uC758 \uC9C1\uC6D0": key = "management.layout.staffOfMonth"; break;
            case "\uB9CC\uC871\uB3C4": key = "ui.99c9720ab356a0642a771bea13969a05.1037778098"; break;
            default: PandaEnglish.Clear(_layoutTitle, korean); return;
        }
        PandaEnglish.Bind(_layoutTitle, "management.layout:" + pageIndex, key, korean);
    }
}
