using System;
using System.Collections.Generic;
using UnityEngine;


namespace Muks.UI
{
    /// <summary> UI Navigation.cs들을 관리하는 클래스 (없어도 UINav 독립 사용가능)</summary>
    public class UINavigationCoordinator : MonoBehaviour
    {
        public event Action OnShowUIHandler;
        public event Action OnHideUIHandler;

        [Header("Components")]
        [SerializeField] private NavigationData[] _navDatas;

        private LinkedList<NavigationData> _navList = new LinkedList<NavigationData>();
        private bool _initialized;
        private Action[] _focusHandlers;
        private Action[] _showHandlers;
        private Action[] _hideHandlers;
        private UINavigation[] _subscribedNavs;


        public int GetOpenViewCount()
        {
            int count = 0;
            foreach (NavigationData navData in _navList)
            {
                count += navData.UiNav.Count;
            }

            return count;
        }


        private void Start()
        {
            Init();
        }


        private void Init()
        {
            if (_initialized) return;
            _initialized = true;

            int length = _navDatas.Length;
            _focusHandlers = new Action[length];
            _showHandlers = new Action[length];
            _hideHandlers = new Action[length];
            _subscribedNavs = new UINavigation[length];

            for(int i = 0; i < length; i++)
            {
                int index = i;
                NavigationData navData = _navDatas[index];
                _focusHandlers[index] = () => OnFocusEvent(navData);
                _showHandlers[index] = () => OnShowUIHandler?.Invoke();
                _hideHandlers[index] = () => OnHideUIHandler?.Invoke();
                _subscribedNavs[index] = navData.UiNav;

                navData.UiNav.OnFocusHandler += _focusHandlers[index];
                _navList.AddLast(navData);
                navData.UiNav.OnShowUIHandler += _showHandlers[index];
                navData.UiNav.OnHideUIHandler += _hideHandlers[index];
            }
        }

        // Removes only the handlers this coordinator registered.
        private void OnDestroy()
        {
            if (!_initialized) return;
            _initialized = false;

            for (int i = 0; i < _subscribedNavs.Length; i++)
            {
                UINavigation nav = _subscribedNavs[i];
                if (nav == null) continue;
                nav.OnFocusHandler -= _focusHandlers[i];
                nav.OnShowUIHandler -= _showHandlers[i];
                nav.OnHideUIHandler -= _hideHandlers[i];
            }
            _subscribedNavs = null;
        }


        /// <summary>선택한 UI 관리 클래스의 우선순위를 최상위로 두는 함수 </summary>
        private void OnFocusEvent(NavigationData navData)
        {
            _navList.Remove(navData);
            _navList.AddLast(navData);

            if (!navData.FocusEnabled)
                return;

            navData.UiNav.transform.SetAsLastSibling();
        }


        /// <summary> UI Navigation의 우선순위 대로 UI를 닫는 함수 </summary>
        public bool Pop()
        {
            NavigationData navData = _navList.Last.Value;
            UINavigation uiNav = navData.UiNav;
            UIView firstView;
            //만약 최 상위 UI 관리 클래스에 UI가 열려 있지 않다면?
            if (uiNav.Count <= 0)
            {
                //자료구조를 순회
                for(int i = 0, count = _navDatas.Length - 1; i < count; i++)
                {
                    //마지막 자료를 맨 처음으로 둔다.
                    _navList.Remove(navData);
                    _navList.AddFirst(navData);

                    //마지막 자료를 받아와 UI가 열려 있는지 확인. 있으면 닫고 끝, 없으면 다음 자료를 순회
                    navData = _navList.Last.Value;
                    uiNav = navData.UiNav;

                    if (uiNav.Count <= 0)
                        continue;

                    if (!uiNav.ViewsVisibleStateCheck())
                        return false;

                    firstView = uiNav.FirstView;
                    // Only the popup store intercepts user Back before Navigation removes a view.
                    if (firstView is UIPopupStore fallbackPopupStore) return fallbackPopupStore.TryRequestExit();
                    if(!firstView.PopEnabled)
                    {
                        Debug.Log("마지막에 열려있는 UI가 Pop을 허용하지 않습니다: " + firstView.name);
                        return false;
                    }

                    uiNav.Pop();
                    return true;
                }

                return false;
            }

            if (!uiNav.ViewsVisibleStateCheck())
                return false;

            firstView = uiNav.FirstView;
                    // Only the popup store intercepts user Back before Navigation removes a view.
                    if (firstView is UIPopupStore popupStore) return popupStore.TryRequestExit();
            if (!firstView.PopEnabled)
            {
                Debug.Log("마지막에 열려있는 UI가 Pop을 허용하지 않습니다: " + firstView.name);
                return false;
            }
            uiNav.Pop();
            return true;
        }


        /// <summary> 관리중인 UI 전체를 활성화 시키는 함수 </summary>
        public void AllShow()
        {
            foreach(NavigationData navData in _navList)
            {
                navData.UiNav.AllShow();
            }
        }


        /// <summary> 관리중인 UI 전체를 비활성화 시키는 함수 </summary>
        public void AllHide()
        {
            foreach (NavigationData navData in _navList)
            {
                navData.UiNav.AllHide();
            }
        }       
    }
}


