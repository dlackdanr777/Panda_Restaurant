#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UiUxLab;
using SessionWindow = UiUxLab.Editor.AuditWindow;

namespace LocalQa.Pages
{
    // Editor-only adapter. No static dependency on the game's assembly, prefabs, or services.
    public sealed class PandaPageObserver : EditorWindow
    {
        struct Sample
        {
            public int shown, count;
            public float offset, range, step, width;
            public bool SameLayout(Sample b) => count == b.count &&
                Math.Abs(range-b.range) < .01f && Math.Abs(step-b.step) < .01f && Math.Abs(width-b.width) < .01f;
            public bool Same(Sample b) => SameLayout(b) && shown == b.shown && Math.Abs(offset-b.offset) < .01f;
        }

        UiSession owner;
        MonoBehaviour panel, indicator;
        ScrollRect scroll;
        RectTransform content, viewport;
        Button previous, next;
        Button.ButtonClickedEvent back, forward;
        SerializedObject listData, dotData;
        Type itemType;
        PropertyInfo ready, itemCount, currentPage, pageCount, material, itemOwner;
        readonly List<Component> rows = new List<Component>();
        readonly List<object> values = new List<object>();
        Sample stable, candidate;
        bool baseline, haveCandidate;
        int previousFrame, firstFrame, direction, accepted, missed;
        string message = "측정 창에서 시작한 다음 재료 목록 하나를 선택하세요.";

        [MenuItem("Tools/UI UX Lab/Panda Page Observer")]
        static void ShowWindow() => GetWindow<PandaPageObserver>("페이지 관찰");

        void OnGUI()
        {
            EditorGUILayout.LabelField("재료 목록 · 페이지 이동", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Play Mode의 PopupStoreMaterialList 오브젝트를 직접 선택하세요. " +
                "기준점 기록 후 이전·다음을 직접 한 번씩 누릅니다. 화면을 자동으로 조작하지 않습니다.", MessageType.Info);
            if (owner == null)
            {
                if (GUILayout.Button("현재 선택한 목록 관찰")) Attach();
            }
            else
            {
                if (GUILayout.Button("관찰 해제")) Detach("관찰 해제", direction != 0 || !baseline);
            }
            EditorGUILayout.HelpBox(message, MessageType.None);
            EditorGUILayout.LabelField($"안정된 이동 {accepted}건 · 미확인 구간 {missed}건");
            if (owner != null && baseline)
                EditorGUILayout.LabelField($"표시 인덱스 {stable.shown} / 점 개수 {stable.count} · 위치 {stable.offset:0.##} " +
                    $"· 범위 {stable.range:0.##} · 간격 {stable.step:0.##}", EditorStyles.wordWrappedLabel);
        }

        static Type FindType(string name)
        {
            Type result = null;
            foreach (Type t in TypeCache.GetTypesDerivedFrom<MonoBehaviour>())
                if (t.FullName == name)
                {
                    if (result != null) throw new InvalidOperationException("ambiguous type");
                    result = t;
                }
            return result ?? throw new InvalidOperationException("missing type");
        }

        static PropertyInfo Getter(Type t, string name, Type expected = null)
        {
            PropertyInfo p = t.GetProperty(name,BindingFlags.Public | BindingFlags.Instance);
            if (p == null || p.GetGetMethod() == null || p.GetIndexParameters().Length != 0 ||
                (expected != null && p.PropertyType != expected))
                throw new InvalidOperationException("missing public getter");
            return p;
        }

        static T Read<T>(SerializedObject src, string key) where T:UnityEngine.Object
        {
            using var field = src.FindProperty(key);
            if (field == null || field.propertyType != SerializedPropertyType.ObjectReference)
                throw new InvalidOperationException("missing reference");
            return field.objectReferenceValue as T;
        }

        static float Step(SerializedObject src)
        {
            using var field = src.FindProperty("_pageDistance");
            if (field == null || field.propertyType != SerializedPropertyType.Float)
                throw new InvalidOperationException("missing step");
            return field.floatValue;
        }

        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        static bool Under(Component c, Transform parent) => c && c.transform.IsChildOf(parent);

        void Attach()
        {
            var session = SessionWindow.Current;
            var selected = Selection.activeGameObject;
            if (!EditorApplication.isPlaying || EditorApplication.isPaused || !selected ||
                !selected.scene.isLoaded || session == null || session.Closed || !session.Owns(selected.transform))
            {
                message = "실행 중인 같은 측정 루트 아래의 재료 목록을 선택하세요. 일시정지 상태에서는 시작하지 않습니다.";
                return;
            }
            try
            {
                Type listType = FindType("PopupStoreMaterialList");
                Type dotType = FindType("PopupStoreScrollPageIndicator");
                itemType = FindType("PopupStoreMaterialItem");
                var lists = selected.GetComponents(listType);
                if (lists.Length != 1) throw new InvalidOperationException();
                panel = (MonoBehaviour)lists[0];
                listData = new SerializedObject(panel);
                scroll = Read<ScrollRect>(listData,"_scrollRect");
                content = Read<RectTransform>(listData,"_content");
                previous = Read<Button>(listData,"_previousButton");
                next = Read<Button>(listData,"_nextButton");
                if (!scroll || scroll.gameObject != selected || !content || !previous || !next || previous == next)
                    throw new InvalidOperationException();
                viewport = scroll.viewport;
                foreach (var component in selected.GetComponentsInChildren(dotType,true))
                {
                    using (var info = new SerializedObject(component))
                    {
                        if (Read<ScrollRect>(info,"_scroll") != scroll) continue;
                    }
                    if (indicator) throw new InvalidOperationException("duplicate indicator");
                    indicator = (MonoBehaviour)component;
                }
                if (!indicator) throw new InvalidOperationException();
                dotData = new SerializedObject(indicator);
                ready = Getter(listType,"IsReady",typeof(bool));
                itemCount = Getter(listType,"MaterialCount",typeof(int));
                currentPage = Getter(dotType,"CurrentPage",typeof(int));
                pageCount = Getter(dotType,"PageCount",typeof(int));
                material = Getter(itemType,"Material");
                itemOwner = Getter(itemType,"Owner",listType);
                back = previous.onClick;
                forward = next.onClick;
                if (back == null || forward == null || ReferenceEquals(back,forward) ||
                    !Snapshot(true,out _)) throw new InvalidOperationException();
                owner = session;
                accepted = missed = direction = 0;
                previousFrame = firstFrame = Time.frameCount;
                baseline = haveCandidate = false;
                back.AddListener(Previous);
                forward.AddListener(Next);
                EditorApplication.update += Guard;
                EditorApplication.playModeStateChanged += StateChanged;
                AssemblyReloadEvents.beforeAssemblyReload += Reload;
                Canvas.willRenderCanvases += Rendered;
                message = "같은 상태의 두 렌더 프레임을 기다립니다.";
                owner.Mark("pandaWatch");
            }
            catch (Exception e)
            {
                Detach("연결 불가 · 목록, 표시기, 직렬화 참조, 페이지 간격과 활성 상태를 확인하세요. " + e.GetType().Name,owner != null);
            }
        }

        // The observed UI uses left anchoring, unscaled content and zero rotation. Reject other layouts.
        bool Snapshot(bool begin, out Sample s)
        {
            s = default;
            if (!panel || !indicator || !panel.isActiveAndEnabled || !indicator.isActiveAndEnabled ||
                !scroll || !previous || !next || !content || !viewport || !(bool)ready.GetValue(panel) ||
                !Under(indicator,panel.transform) || !Under(previous,panel.transform) || !Under(next,panel.transform) ||
                !Under(viewport,panel.transform) || scroll.content != content || scroll.viewport != viewport ||
                content.parent != viewport || !content.gameObject.activeInHierarchy ||
                !ReferenceEquals(previous.onClick,back) || !ReferenceEquals(next.onClick,forward) ||
                !Mathf.Approximately(content.anchorMin.x,0) || !Mathf.Approximately(content.anchorMax.x,0) ||
                !Mathf.Approximately(content.pivot.x,0) || !Mathf.Approximately(content.localScale.x,1) ||
                Quaternion.Angle(content.localRotation,Quaternion.identity) > .01f) return false;

            listData.UpdateIfRequiredOrScript();
            dotData.UpdateIfRequiredOrScript();
            if (Read<ScrollRect>(listData,"_scrollRect") != scroll || Read<RectTransform>(listData,"_content") != content ||
                Read<Button>(listData,"_previousButton") != previous || Read<Button>(listData,"_nextButton") != next ||
                Read<ScrollRect>(dotData,"_scroll") != scroll) return false;
            s.step = Step(listData);
            float dotStep = Step(dotData);
            s.width = viewport.rect.width;
            s.range = content.rect.width - s.width;
            s.offset = -content.anchoredPosition.x;
            s.shown = (int)currentPage.GetValue(indicator);
            s.count = (int)pageCount.GetValue(indicator);
            if (!Finite(s.step) || !Finite(dotStep) || s.step <= 0 || !Mathf.Approximately(s.step,dotStep) ||
                !Finite(s.width) || s.width <= 0 || !Finite(s.range) || s.range < 0 || !Finite(s.offset) ||
                s.range/s.step > 1000000 || s.count < 0 || content.childCount > 512) return false;

            // Same count does not imply the same items. Keep object references in memory only.
            int count = 0;
            for (int i = 0; i < content.childCount; i++)
            {
                var child = content.GetChild(i);
                if (!child.gameObject.activeInHierarchy) continue;
                var row = child.GetComponent(itemType);
                if (!row) continue;
                if (!ReferenceEquals(itemOwner.GetValue(row),panel)) return false;
                object data = material.GetValue(row);
                if (data == null) return false;
                if (begin) { rows.Add(row); values.Add(data); }
                else if (count >= rows.Count || rows[count] != row || !ReferenceEquals(values[count],data)) return false;
                count++;
            }
            return count == rows.Count && count == (int)itemCount.GetValue(panel);
        }

        bool Current() => owner != null && !owner.Closed && ReferenceEquals(SessionWindow.Current,owner) &&
            EditorApplication.isPlaying && !EditorApplication.isPaused && panel && panel.isActiveAndEnabled &&
            indicator && indicator.isActiveAndEnabled && owner.Owns(panel.transform);
        void Guard()
        {
            if (!Current()) Detach("측정 세션 종료, 패널 이탈 또는 일시정지로 관찰을 해제했습니다.",true);
        }
        void Previous() => Click(-1);
        void Next() => Click(1);
        void Click(int sign)
        {
            // Button's existing listeners may already have moved the view. Never use this callback as the baseline.
            try
            {
                if (!Current() || !baseline || direction != 0 || Time.frameCount - previousFrame > 1 ||
                    !Snapshot(false,out var s) || !s.SameLayout(stable))
                {
                    Detach("연속 입력, 관찰 공백 또는 목록 변경. 이동 판정을 보류합니다.",true);
                    return;
                }
                direction = sign;
                haveCandidate = false;
                firstFrame = Time.frameCount;
                message = "관찰 중 · 다음 이동을 기다려 주세요.";
                Repaint();
            }
            catch (Exception e) { Detach("입력 관찰 중단 · " + e.GetType().Name,true); }
        }

        void Rendered()
        {
            if (owner == null || Time.frameCount == previousFrame) return;
            try
            {
                int frame = Time.frameCount;
                if (!Current() || frame != previousFrame+1 || !Snapshot(false,out var s) ||
                    (direction != 0 && !s.SameLayout(stable)))
                {
                    Detach("관찰 공백, 목록 재연결 또는 이동 중 크기 변경. 다시 연결해 주세요.",true);
                    return;
                }
                previousFrame = frame;
                if (direction == 0 && baseline && stable.Same(s)) return;
                if (direction == 0 && baseline)
                {
                    baseline = false;
                    haveCandidate = false;
                    firstFrame = frame;
                    owner.Mark("pageRebase");
                    message = "드래그 또는 배치 변경 · 새 기준을 기다립니다.";
                    Repaint();
                }
                if (frame-firstFrame > 120)
                {
                    Detach("120프레임 동안 안정되지 않아 결과를 보류합니다.",true);
                    return;
                }
                if (frame == firstFrame) return;
                if (!haveCandidate || !candidate.Same(s))
                {
                    candidate = s;
                    haveCandidate = true;
                    return;
                }
                owner.Mark(direction == 0 ? "pageBase" : direction > 0 ? "pageNext" : "pagePrev");
                owner.Page(direction,s.shown,s.count,s.offset,s.range,s.step);
                if (owner.Closed) { Detach("측정이 종료돼 기록을 확인할 수 없습니다.",true); return; }
                if (direction != 0) accepted++;
                message = direction == 0 ? "기준점 관찰됨 · 한 번 이동하세요." : "이동 기록됨 · 다음 이동이 가능합니다.";
                stable = s;
                baseline = true;
                direction = 0;
                haveCandidate = false;
                Repaint();
            }
            catch (Exception e) { Detach("읽기 중단 · " + e.GetType().Name,true); }
        }

        void StateChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode) Detach("실행 모드가 변경됐습니다.",true);
        }
        void Reload() => Detach("코드 다시 불러오기",true);
        void OnDisable() => Detach("창 닫힘",direction != 0 || !baseline);

        void Detach(string why,bool gap)
        {
            Canvas.willRenderCanvases -= Rendered;
            EditorApplication.update -= Guard;
            EditorApplication.playModeStateChanged -= StateChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= Reload;
            back?.RemoveListener(Previous);
            forward?.RemoveListener(Next);
            back = forward = null;
            var session = owner;
            owner = null;
            if (session != null && gap) missed++;
            message = why;
            try
            {
                if (session != null && !session.Closed && ReferenceEquals(SessionWindow.Current,session))
                    session.Mark(gap ? "pageGap" : "pandaEnd");
            }
            catch (Exception e) { message = "측정 기록을 확인하세요. " + e.GetType().Name; }
            listData?.Dispose();
            dotData?.Dispose();
            listData = dotData = null;
            rows.Clear();
            values.Clear();
            panel = indicator = null;
            scroll = null;
            viewport = content = null;
            previous = next = null;
            baseline = haveCandidate = false;
            direction = 0;
            Repaint();
        }
    }
}
#endif
