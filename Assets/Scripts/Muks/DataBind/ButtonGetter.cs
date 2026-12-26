using System.Reflection;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Muks.DataBind
{
    [RequireComponent(typeof(Button))]
    public class ButtonGetter : MonoBehaviour
    {
        [SerializeField] private string _bindId;

        private BindData<UnityAction> _data;
        private Button _button;
        private UnityAction _action;
        private bool _inputOnlySound;

#if UNITY_EDITOR
        private object _editorSuppressionOwner;
        public bool EditorOwnedSuppressed => _editorSuppressionOwner != null;
        public void BindEditorOwnedSuppression(object owner)
        {
            if (owner == null || Application.isPlaying || gameObject.activeInHierarchy
                || _editorSuppressionOwner != null || _data != null || _button != null || _action != null)
                throw new System.InvalidOperationException("Fresh inactive button binding required before global DataBind access.");
            _editorSuppressionOwner = owner;
        }
#endif

        // Opt-in for runtime gacha UI only; other data-bound buttons keep their existing behavior.
        public void SuppressAutomaticSoundBinding()
        {
            if (_bindId != "ButtonClickSound" && _bindId != "ButtonExitSound" && _bindId != "BuySound") return;
            _inputOnlySound = true;
            var button = _button != null ? _button : GetComponent<Button>();
            if (button != null && _action != null) button.onClick.RemoveListener(_action);
        }


        private void Awake()
        {
#if UNITY_EDITOR
            if (_editorSuppressionOwner != null) return;
#endif
            if (string.IsNullOrEmpty(_bindId))
            {
                Debug.LogWarningFormat("Invalid text data ID. {0}", gameObject.name);
                enabled = false;
            }

            _button = GetComponent<Button>();
            _data = DataBind.GetUnityActionBindData(_bindId);
            _data.CallBack += UpdateAction;
        }


        private void OnEnable()
        {
#if UNITY_EDITOR
            if (_editorSuppressionOwner != null) return;
#endif
            if (_inputOnlySound) return;
            if (_data.Item == null)
                return;

            if (_action != null)
                _button.onClick.RemoveListener(_action);

            _action = _data.Item;
            _button.onClick.AddListener(_action);
        }


        private void UpdateAction(UnityAction action)
        {
#if UNITY_EDITOR
            if (_editorSuppressionOwner != null) return;
#endif
            if (_inputOnlySound) return;
            if (!enabled)
                return;

            if (action == null)
                return;

            if (_action != null)
                _button.onClick.RemoveListener(_action);

            _action = action;
            _button.onClick.AddListener(action);
        }


        private void OnDestroy()
        {
#if UNITY_EDITOR
            if (_editorSuppressionOwner != null) return;
#endif
            _data.CallBack -= UpdateAction;
            _data = null;
            _action = null;
            _button = null;
        }

/*
        private int GetListenerNum()
        {
            FieldInfo field = typeof(UnityEventBase).GetField("m_Calls", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            object invokeCallList = field.GetValue(_button.onClick);
            PropertyInfo property = invokeCallList.GetType().GetProperty("Count");
            return (int)property.GetValue(invokeCallList);
        }
*/
    }
}
