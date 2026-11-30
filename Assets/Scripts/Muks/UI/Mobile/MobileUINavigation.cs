using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Muks.UI;
using System;
using Muks.PcUI;

namespace Muks.MobileUI
{

    public class MobileUINavigation : UINavigation
    {


        [Header("Views")]
        [Tooltip("최상위 lootUIView")]
        [SerializeField] private MobileViewDicStruct _rootUiView;

        [Tooltip("이 클래스에서 관리할 UIViews")]
        [SerializeField] private MobileViewDicStruct[] _uiViews;

        public override UIView FirstView => Count <= 0 ? null : _activeViewList[Count - 1];
        public override int Count => _activeViewList.Count;

        private bool _isViewsInactive;
        public override bool IsViewsInactive => _isViewsInactive;

        private List<MobileUIView> _activeViewList = new List<MobileUIView>();
        private Dictionary<string, MobileUIView> _viewDic = new Dictionary<string, MobileUIView>();



        /// <summary>Read the current registration without opening or initializing any view.</summary>
        public bool TryGetRegisteredView(string key, out MobileUIView view)
        {
            view = null;
            return !string.IsNullOrEmpty(key) && _viewDic.TryGetValue(key, out view) && view != null;
        }
        private bool _replacingInactiveView;

        /// <summary>Atomically replaces one inactive registered view. Does not show, pop or publish navigation events.</summary>
        public bool TryReplaceInactiveView(string key, MobileUIView expected, MobileUIView replacement)
        {
            if (_replacingInactiveView || !CanReplaceInactiveView(key, expected, replacement, out int index))
                return false;
            _replacingInactiveView = true;
            try
            {
                // Prepare before touching either registry. A failed Init leaves the old registration intact.
                replacement.ViewInit(this);
                if (!CanReplaceInactiveView(key, expected, replacement, out int verifiedIndex) || verifiedIndex != index)
                    return false;
                _viewDic[key] = replacement;
                _uiViews[index] = new MobileViewDicStruct { Name = key, UIView = replacement };
                return true;
            }
            catch (Exception)
            {
                return false;
            }
            finally { _replacingInactiveView = false; }
        }

        private bool CanReplaceInactiveView(string key, MobileUIView expected, MobileUIView replacement, out int index)
        {
            index = -1;
            if (string.IsNullOrEmpty(key) || expected == null || replacement == null || expected == replacement
                || _uiViews == null || _isViewsInactive || !expected.gameObject.scene.IsValid() || !replacement.gameObject.scene.IsValid()
                || expected.gameObject.activeSelf || replacement.gameObject.activeSelf
                || expected.gameObject.activeInHierarchy || replacement.gameObject.activeInHierarchy
                || expected.VisibleState != VisibleState.Disappeared || replacement.VisibleState != VisibleState.Disappeared
                || expected.transform.parent != replacement.transform.parent
                || _rootUiView.UIView == expected || _rootUiView.UIView == replacement
                || _activeViewList.Contains(expected) || _activeViewList.Contains(replacement)
                || !_viewDic.TryGetValue(key, out MobileUIView current) || !ReferenceEquals(current, expected))
                return false;
            foreach (var pair in _viewDic)
                if (pair.Value == null || pair.Value == replacement || (pair.Value == expected && pair.Key != key)) return false;
            for (int i = 0; i < _uiViews.Length; i++)
            {
                var entry = _uiViews[i];
                if (entry.UIView == replacement || (entry.UIView == expected && entry.Name != key)) return false;
                if (entry.Name != key) continue;
                if (index >= 0 || !ReferenceEquals(entry.UIView, expected)) return false;
                index = i;
            }
            return index >= 0 && ViewsVisibleStateCheck();
        }

        private void Start()
        {
            Init();
        }


        private void Init()
        {
            _viewDic.Clear();
            _rootUiView.UIView?.ViewInit(this);

            for (int i = 0, count = _uiViews.Length; i < count; i++)
            {
                string name = _uiViews[i].Name;
                MobileUIView uiView = _uiViews[i].UIView;
                _viewDic.Add(name, uiView);
                uiView.ViewInit(this);
            }
        }


        /// <summary>이름을 받아 현재 이름의 view를 열어주는 함수</summary>
        public override void Push(string viewName)
        {
            DebugLog.Log(viewName + "을(를) 열었습니다.");
            //애니메이션이 진행중인 View가 있으면 Push, Pop을 막는다.
            if (!ViewsVisibleStateCheck())
                return;

            if (_viewDic.TryGetValue(viewName, out MobileUIView uiView))
            {
                if (!_activeViewList.Contains(uiView))
                {
                    _activeViewList.Add(uiView);
                    try { uiView.Show(); }
                    catch (Exception)
                    {
                        // Roll back only this failed opening, preserving other views.
                        _activeViewList.Remove(uiView);
                        uiView.VisibleState = VisibleState.Disappeared;
                        uiView.gameObject.SetActive(false);
                        SortCanvasOrderLayer();
                        throw;
                    }
                }
                else
                {
                    _activeViewList.Remove(uiView);
                    _activeViewList.Add(uiView);
                    uiView.gameObject.SetActive(true);
                }
                uiView.transform.SetAsLastSibling();
                SortCanvasOrderLayer();
                OnFocusHandler?.Invoke();
                OnShowUIHandler?.Invoke();
                return;
            }

            Debug.LogError("딕셔너리에 해당 이름을 가진 UIView클래스가 없습니다.");
        }


        public override void PushNoAnime(string viewName)
        {
            if (_viewDic.TryGetValue(viewName, out MobileUIView uiView))
            {
                if (_activeViewList.Contains(uiView))
                    return;

                _activeViewList.Add(uiView);
                uiView.transform.SetAsLastSibling();
                uiView.gameObject.SetActive(true);
                uiView.VisibleState = VisibleState.Appeared;
                SortCanvasOrderLayer();
                OnFocusHandler?.Invoke();
                OnShowUIHandler?.Invoke();
            }
        }



        /// <summary>현재 ui 전에 열렸던 ui를 불러오는 함수</summary> 
        public override void Pop()
        {
            //애니메이션이 진행중인 View가 있으면 Push, Pop을 막는다.
            if (!ViewsVisibleStateCheck())
                return;

            if (_activeViewList.Count <= 0)
            {
                Debug.LogError("열려 있는 UI가 없습니다.");
                return;
            }

            MobileUIView selectView = _activeViewList[Count - 1];

            if (!selectView.PopEnabled)
            {
                Debug.Log("해당 UI가 Pop이 가능한 상태가 아닙니다: " + selectView.name);
                return;
            }

            selectView.Hide();
            _activeViewList.RemoveAt(Count - 1);
            SortCanvasOrderLayer();
            OnFocusHandler?.Invoke();
            OnHideUIHandler?.Invoke();

            if (1 <= _activeViewList.Count)
                _activeViewList.Last().transform.SetAsLastSibling();
        }


        /// <summary> viewName을 확인해 해당 UI 를 감추는 함수</summary>
        public override void Pop(string viewName)
        {
            //애니메이션이 진행중인 View가 있으면 Push, Pop을 막는다.
            if (!ViewsVisibleStateCheck())
                return;

            if (_activeViewList.Count <= 0)
                return;



            MobileUIView view = _activeViewList.Find(x => x == _viewDic[viewName]);
            if (view == null)
            {
                Debug.LogError("해당 uiView가 열려있지 않습니다: " + viewName);
                return;
            }

            if (!view.PopEnabled)
            {
                Debug.Log("해당 UI가 Pop이 가능한 상태가 아닙니다: " + view.name);
                return;
            }

            view.Hide();
            _activeViewList.Remove(view);
            SortCanvasOrderLayer();
            OnFocusHandler?.Invoke();
            OnHideUIHandler?.Invoke();
        }

        public override void AllPop()
        {
            if (_activeViewList.Count == 0)
                return;

            for (int i = _activeViewList.Count - 1; 0 <= i; --i)
            {
                MobileUIView view = _activeViewList[i];
                view.Hide();
                view.VisibleState = VisibleState.Disappeared;
            }

            _activeViewList.Clear();
        }

        public override void PopNoAnime(string viewName)
        {
            if (_viewDic.TryGetValue(viewName, out MobileUIView uiView))
            {
                if (!_activeViewList.Contains(uiView))
                    return;

                _activeViewList.Remove(uiView);
                uiView.gameObject.SetActive(false);
                uiView.VisibleState = VisibleState.Disappeared;
                SortCanvasOrderLayer();
                OnFocusHandler?.Invoke();
                OnHideUIHandler?.Invoke();
            }
        }



        /// <summary> 꺼놨던 모든 UIView를 SetActive(true)한다. </summary>
        public override void AllShow()
        {
            _rootUiView.UIView?.gameObject.SetActive(true);

            foreach (MobileUIView view in _activeViewList)
            {
                view.gameObject.SetActive(true);
            }

            _isViewsInactive = false;
            SortCanvasOrderLayer();
            OnFocusHandler?.Invoke();
            OnShowUIHandler?.Invoke();
        }


        public override void AllHide()
        {
            _rootUiView.UIView.gameObject.SetActive(false);

            foreach (MobileUIView view in _activeViewList)
            {
                view.gameObject.SetActive(false);
            }

            _isViewsInactive = true;
            OnFocusHandler?.Invoke();
            OnHideUIHandler?.Invoke();
        }



        /// <summary>매개 변수에 해당하는 UIView Class가 활성화된 상태면 참, 아니면 거짓을 반환하는 함수</summary>
        public override bool CheckActiveView(string viewName)
        {
            if (_viewDic.TryGetValue(viewName, out MobileUIView uiView))
            {
                if (_activeViewList.Contains(uiView))
                    return true;
            }

            else
            {
                Debug.LogErrorFormat("{0}에 해당하는 UIView가 존재하지 않습니다.");
                return false;
            }

            return false;
        }


        public override VisibleState GetVisibleState(string viewName)
        {
            if (_viewDic.TryGetValue(viewName, out MobileUIView view))
            {
                return view.VisibleState;
            }

            Debug.LogErrorFormat("{0}에 대응되는 UIView가 존재하지 않습니다.", viewName);
            return default;
        }


        /// <summary>열려있는 UI의 VisibleState를 확인 후 bool값을 리턴하는 함수</summary>
        public override bool ViewsVisibleStateCheck()
        {
            foreach (MobileUIView view in _viewDic.Values)
            {
                if (view.VisibleState == VisibleState.Disappearing || view.VisibleState == VisibleState.Appearing)
                {
                    Debug.Log("UI가 열리거나 닫히는 중 입니다.");
                    return false;
                }
            }

            return true;
        }


        private void SortCanvasOrderLayer()
        {
            if (_activeViewList.Count <= 0)
                return;

            for (int i = 0, count = _activeViewList.Count; i < count; i++)
            {
                if(_activeViewList[i].Canvas == null)
                    continue;

                _activeViewList[i].Canvas.sortingOrder = i + 1;
            }
        }
    }

}
