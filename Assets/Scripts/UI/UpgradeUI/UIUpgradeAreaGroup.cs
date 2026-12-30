using TMPro;
using UnityEngine;

public class UIUpgradeAreaGroup : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private TextMeshProUGUI _levelText;
    [SerializeField] private TextMeshProUGUI _text1;
    [SerializeField] private TextMeshProUGUI _text2;

    public void SetData(int level, string text1, string text2, string dataId = "recipe.upgrade")
    {
        PandaEnglish.BindResolver(_levelText, dataId, () => "Lv." + level);
        PandaEnglish.BindResolver(_text1, dataId, () => text1);
        PandaEnglish.BindResolver(_text2, dataId, () => text2);
    }

}
