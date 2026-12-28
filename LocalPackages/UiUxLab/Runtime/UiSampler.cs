#if UNITY_EDITOR || (DEVELOPMENT_BUILD && UIUX_LAB) || (PANDA_QA_PLAYER && !UNITY_EDITOR)
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using Graphic = UnityEngine.UI.Graphic;
using Label = UnityEngine.UI.Text;
using Maskable = UnityEngine.UI.MaskableGraphic;
using Scroll = UnityEngine.UI.ScrollRect;
using Selectable = UnityEngine.UI.Selectable;

namespace UiUxLab
{
    /// <summary>레이아웃이 끝나면 메인 스레드에서 uGUI 하위 트리 하나를 읽는다. 호출별로 새 프레임을 전달한다.</summary>
    public sealed class UiSampler
    {
        private struct Cursor
        {
            public Transform item;
            public int parent, next;
        }

        private struct Probe
        {
            public UiNode node;
            public RectTransform target;
            public Vector2 point;
            public bool transparent;
        }

        private readonly List<Cursor> _stack = new List<Cursor>(32);
        private readonly List<Probe> _probes = new List<Probe>(32);
        private readonly List<RaycastResult> _hits = new List<RaycastResult>(16);
        private readonly Vector3[] _corners = new Vector3[4];
        private int _offset;

        /// <summary>그래픽이 없는 풀링 행처럼 추가로 관찰할 RectTransform을 지정한다.</summary>
        public Func<Transform, bool> Include { get; set; }

        /// <summary>화면 좌표는 왼쪽 아래 기준이다. XR은 중심 시점 투영이며 실제 입력을 보내지 않는다.</summary>
        public void Sample(RectTransform root, Camera view, bool xr, int limit, int rayLimit,
            Func<Transform, int> identify, UiFrame output)
        {
            if (!root)
            {
                output.partial = true;
                output.issues.Add("missing_root");
                return;
            }
            if (xr && (!view || !view.isActiveAndEnabled || view.orthographic))
            {
                output.partial = true;
                output.issues.Add("missing_view");
                return;
            }
            bool stereo = xr && view.stereoEnabled && view.stereoTargetEye == StereoTargetEyeMask.Both;
            if (xr && !stereo) output.issues.Add("stereo_unknown");
            limit = Mathf.Clamp(limit, 1, 1024);
            int work = 8 * limit + 96;
            int targets = 0;
            try
            {
                _stack.Add(new Cursor { item = root, next = -1 });
                while (_stack.Count > 0)
                {
                    var index = _stack.Count - 1;
                    var cursor = _stack[index];
                    _stack.RemoveAt(index);
                    Transform item = cursor.item;
                    if (cursor.next < 0)
                    {
                        if (--work < 0 || index >= 128) { Truncate(output); break; }
                        if (!item || !item.gameObject.activeInHierarchy) continue;
                        cursor.next = 0;
                        var rt = item as RectTransform;
                        if (rt)
                        {
                            var graphic = rt.GetComponent<Graphic>();
                            var control = rt.GetComponent<Selectable>();
                            var click = rt.GetComponent(typeof(IPointerClickHandler)) as Behaviour;
                            var label = graphic as Label;
                            bool tmp = IsTmp(graphic);
                            if (rt == root || control || click || label || tmp || (graphic && graphic.raycastTarget) ||
                                (Include != null && Include(rt)))
                            {
                                if (output.nodes.Count >= limit) { Truncate(output); break; }
                                var node = new UiNode
                                {
                                    id = identify(rt),
                                    parent = cursor.parent,
                                    active = control ? control.isActiveAndEnabled && control.IsInteractable()
                                                     : click && click.isActiveAndEnabled,
                                    text = label != null || tmp
                                };
                                cursor.parent = node.id;
                                output.nodes.Add(node);
                                Inspect(rt, node, graphic, view, xr, stereo, output);
                                if (node.active) targets++;
                                if (tmp) CheckTmp(graphic,node);
                                if (node.visible && label && Overflows(label)) node.issues.Add("overflow");
                            }
                        }
                    }
                    if (item && cursor.next < item.childCount)
                    {
                        var child = item.GetChild(cursor.next++);
                        _stack.Add(cursor);
                        _stack.Add(new Cursor { item = child, parent = cursor.parent, next = -1 });
                    }
                }
                if (output.nodes.Count == 0) output.issues.Add("no_controls");
                else if (targets == 0) output.issues.Add("no_targets");
                if (_probes.Count != 0) Raycast(Mathf.Clamp(rayLimit, 0, 32), output, identify);
            }
            finally
            {
                _stack.Clear();
                _probes.Clear();
                _hits.Clear();
            }
        }

        private static void Truncate(UiFrame frame)
        {
            frame.partial = true;
            frame.issues.Add("truncated");
        }

        private static bool IsTmp(Graphic graphic)
        {
            if (!graphic) return false;
            for (var type = graphic.GetType(); type != null && type != typeof(Graphic); type = type.BaseType)
                if (type.FullName == "TMPro.TMP_Text") return true;
            return false;
        }

        // Read already-generated TMP state. Do not request a layout pass or include the label text.
        private static void CheckTmp(Graphic graphic, UiNode node)
        {
            if (!node.visible || !graphic.isActiveAndEnabled) return;
            try
            {
                Type type=graphic.GetType();
                while (type!=null && type.FullName!="TMPro.TMP_Text") type=type.BaseType;
                if (type!=null &&
                    type.GetProperty("havePropertiesChanged")?.GetValue(graphic) is bool dirty && !dirty &&
                    type.GetProperty("isTextTruncated")?.GetValue(graphic) is bool truncated &&
                    type.GetProperty("isTextOverflowing")?.GetValue(graphic) is bool overflow)
                {
                    if (truncated || overflow) node.issues.Add("overflow");
                    return;
                }
            }
            catch (Exception)
            {
                // Some builds strip the optional TMP getters.
            }
            node.issues.Add("tmp_unknown");
        }

        // 기존 Text의 단순 문구에서 보이는 글자 수만 확인한다. 문자열 내보내기와 강제 재배치는 하지 않는다.
        private static bool Overflows(Label text)
        {
            if (!text.font || !text.isActiveAndEnabled || text.resizeTextForBestFit ||
                text.verticalOverflow != VerticalWrapMode.Truncate) return false;
            string s = text.text;
            if (string.IsNullOrEmpty(s) || s.Length > 2048) return false;
            int generated = text.cachedTextGenerator.characterCountVisible;
            if (generated <= 0 || generated >= s.Length) return false;
            for (int i = 0; i < s.Length; i++)
                if (s[i] == '<' || char.IsControl(s[i]) || char.IsSurrogate(s[i])) return false;
            for (int i = generated; i < s.Length; i++)
                if (!char.IsWhiteSpace(s[i])) return true;
            return false;
        }

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        private static bool Finite(Vector3 p) => Finite(p.x) && Finite(p.y) && Finite(p.z);

        private static bool Outside(Rect box, Rect scope) =>
            box.xMin < scope.xMin - .5f || box.xMax > scope.xMax + .5f ||
            box.yMin < scope.yMin - .5f || box.yMax > scope.yMax + .5f;

        private bool Project(RectTransform rt, Camera camera, UiFrame frame, bool xr, Vector4 inset,
            out Rect box, out bool behind)
        {
            behind = false;
            box = default;
            if (inset == Vector4.zero) rt.GetWorldCorners(_corners);
            else
            {
                var r = rt.rect;
                float l = r.xMin + inset.x, b = r.yMin + inset.y;
                float h = Mathf.Max(b, r.yMax - inset.w), w = Mathf.Max(l, r.xMax - inset.z);
                _corners[0] = rt.TransformPoint(l, b, 0);
                _corners[1] = rt.TransformPoint(l, h, 0);
                _corners[2] = rt.TransformPoint(w, h, 0);
                _corners[3] = rt.TransformPoint(w, b, 0);
            }
            float x = float.MaxValue, y = float.MaxValue, right = float.MinValue, top = float.MinValue;
            for (int i = 0; i < _corners.Length; i++)
            {
                Vector3 p = _corners[i];
                if (!Finite(p)) return false;
                if (camera)
                {
                    // XR 중심 시점의 투영을 기록 화면 크기로 환산한다.
                    p = xr ? camera.WorldToViewportPoint(p) : camera.WorldToScreenPoint(p);
                    if (p.z <= camera.nearClipPlane) { behind = true; return false; }
                    if (p.z > camera.farClipPlane) return false;
                    if (xr) { p.x *= frame.w; p.y *= frame.h; }
                }
                if (!Finite(p) || Mathf.Abs(p.x) > 1e7f || Mathf.Abs(p.y) > 1e7f) return false;
                x = Mathf.Min(x, p.x);
                y = Mathf.Min(y, p.y);
                right = Mathf.Max(right, p.x);
                top = Mathf.Max(top, p.y);
            }
            box = Rect.MinMaxRect(x, y, right, top);
            return true;
        }

        private void Inspect(RectTransform rt, UiNode node, Graphic graphic, Camera view,
            bool xr, bool stereo, UiFrame frame)
        {
            var canvas = rt.GetComponentInParent<Canvas>();
            if (!canvas || !canvas.isActiveAndEnabled || !canvas.rootCanvas || !canvas.rootCanvas.isActiveAndEnabled)
            {
                node.active = false;
                node.issues.Add("projection_unknown");
                return;
            }
            var rootCanvas = canvas.rootCanvas;
            var mode = rootCanvas.renderMode;
            Camera camera = mode == RenderMode.ScreenSpaceOverlay ? null :
                mode == RenderMode.WorldSpace && view ? view : rootCanvas.worldCamera;
            if ((xr && mode != RenderMode.WorldSpace) || frame.w <= 0 || frame.h <= 0 ||
                (!xr && rootCanvas.targetDisplay != 0) ||
                (mode != RenderMode.ScreenSpaceOverlay && (!camera || !camera.isActiveAndEnabled ||
                 camera.targetDisplay != 0 || camera.targetTexture || (camera.cullingMask & (1 << rt.gameObject.layer)) == 0)))
            {
                node.issues.Add("projection_unknown");
                return;
            }
            if (!Project(rt, camera, frame, xr, Vector4.zero, out Rect box, out bool behind))
            {
                node.issues.Add(behind ? "behind" : "projection_unknown");
                return;
            }
            node.rect[0] = box.x;
            node.rect[1] = box.y;
            node.rect[2] = box.width;
            node.rect[3] = box.height;
            if (xr) CheckEyes(camera, node, stereo);

            bool masked = !(graphic is Maskable maskable) || maskable.maskable;
            var screen = !xr && camera ? camera.pixelRect : new Rect(0, 0, frame.w, frame.h);
            Rect clip = screen;
            bool scroll = false, moving = false, hidden = false, readGroups = true, readMasks = masked;
            int depth = 0;
            for (Transform t = rt; t; t = t.parent)
            {
                if (++depth > 128) { node.issues.Add("projection_unknown"); return; }
                if (readGroups)
                {
                    var group = t.GetComponent<CanvasGroup>();
                    if (group && group.isActiveAndEnabled)
                    {
                        hidden |= group.alpha <= 0.001f;
                        readGroups = !group.ignoreParentGroups;
                    }
                }
                if (t != rt)
                {
                    var list = t.GetComponent<Scroll>();
                    if (list && list.isActiveAndEnabled && list.content && rt.IsChildOf(list.content))
                    {
                        scroll = true;
                        moving |= list.velocity.sqrMagnitude > 1f;
                    }
                    if (readMasks && t is RectTransform maskRect)
                    {
                        var rectMask = t.GetComponent<UnityEngine.UI.RectMask2D>();
                        var mask = t.GetComponent<UnityEngine.UI.Mask>();
                        bool useRect = rectMask && rectMask.isActiveAndEnabled;
                        if (useRect || (mask && mask.isActiveAndEnabled && mask.graphic && mask.graphic.isActiveAndEnabled))
                        {
                            if (!Project(maskRect, camera, frame, xr, useRect ? rectMask.padding : Vector4.zero,
                                out Rect area, out _))
                            {
                                node.issues.Add("projection_unknown");
                                return;
                            }
                            clip = Rect.MinMaxRect(Mathf.Max(clip.xMin, area.xMin), Mathf.Max(clip.yMin, area.yMin),
                                Mathf.Min(clip.xMax, area.xMax), Mathf.Min(clip.yMax, area.yMax));
                        }
                    }
                }
                var layer = t.GetComponent<Canvas>();
                if (layer && layer.overrideSorting) readMasks = false;
            }
            // Graphic.canvasRenderer의 일부 버전은 렌더러가 없으면 추가하므로 직접 조회한다.
            var renderer = rt.GetComponent<CanvasRenderer>();
            if (renderer) hidden |= renderer.GetInheritedAlpha() <= .001f;

            bool maskCut = Outside(box, clip) &&
                (clip.xMin > screen.xMin || clip.yMin > screen.yMin || clip.xMax < screen.xMax || clip.yMax < screen.yMax);
            bool areaVisible = clip.width > 0 && clip.height > 0 && box.width > 0 && box.height > 0 &&
                clip.Overlaps(box);
            node.visible = areaVisible && !hidden && (node.active || !graphic ||
                (graphic.isActiveAndEnabled && graphic.color.a > .001f && renderer && renderer.GetAlpha() > .001f));
            bool viewportCut = !xr && camera && Outside(box, screen);
            bool scrollingCut = scroll && (moving || maskCut || Outside(box, screen));
            if (scrollingCut) node.issues.Add("scroll");
            else if ((maskCut || viewportCut) && !hidden) node.issues.Add("clipped");

            if (xr)
            {
                if (node.active) node.issues.Add("ray_unknown");
                return;
            }
            if (node.active && !hidden && !scrollingCut && frame.safe != null && frame.safe.Length == 4)
            {
                var safe = new Rect(frame.safe[0], frame.safe[1], frame.safe[2], frame.safe[3]);
                if (safe.width > 0 && safe.height > 0 && Outside(box, safe)) node.issues.Add("safe");
            }
            if (!node.active) return;
            if (!areaVisible || !clip.Contains(box.center) || scrollingCut)
            {
                node.issues.Add("ray_skipped");
                return;
            }
            _probes.Add(new Probe { node = node, target = rt, point = box.center, transparent = hidden });
        }

        private void CheckEyes(Camera view, UiNode node, bool stereo)
        {
            var pos = view.transform.position;
            var w = Vector3.Angle((_corners[0] + _corners[1]) * .5f - pos, (_corners[2] + _corners[3]) * .5f - pos);
            var h = Vector3.Angle((_corners[0] + _corners[3]) * .5f - pos, (_corners[1] + _corners[2]) * .5f - pos);
            if (Finite(w) && Finite(h)) node.angle = Mathf.Min(w, h);
            if (!stereo) { node.issues.Add("eye_unknown"); return; }
            var left = Eye(view, Camera.MonoOrStereoscopicEye.Left);
            var right = Eye(view, Camera.MonoOrStereoscopicEye.Right);
            if (left < 0 || right < 0) node.issues.Add("eye_unknown");
            if (left > 0) node.issues.Add("eye_left");
            if (right > 0) node.issues.Add("eye_right");
        }

        private int Eye(Camera view, Camera.MonoOrStereoscopicEye eye)
        {
            bool outside = false;
            for (int i = 0; i < _corners.Length; i++)
            {
                var p = view.WorldToViewportPoint(_corners[i], eye);
                if (!Finite(p)) return -1;
                outside |= p.x < 0 || p.x > 1 || p.y < 0 || p.y > 1 ||
                           p.z <= view.nearClipPlane || p.z > view.farClipPlane;
            }
            return outside ? 1 : 0;
        }

        // 중앙점의 입력 경로만 조사한다. 클릭, 이벤트 전달, 초점 변경은 수행하지 않는다.
        private void Raycast(int budget, UiFrame frame, Func<Transform, int> identify)
        {
            int n = _probes.Count;
            if (budget < n) frame.issues.Add("ray_budget");
            var events = EventSystem.current;
            var pointer = events && budget > 0 ? new PointerEventData(events) : null;
            for (int i = 0; i < n; i++)
            {
                var p = _probes[(_offset + i) % n];
                if (i >= budget) { p.node.issues.Add("ray_skipped"); continue; }
                if (!PointerReady(events, pointer, p.target)) { p.node.issues.Add("ray_unknown"); continue; }
                try
                {
                    pointer.Reset();
                    pointer.position = p.point;
                    _hits.Clear();
                    events.RaycastAll(pointer, _hits);
                    GameObject top = null;
                    for (int j = 0; j < _hits.Count; j++)
                        if (_hits[j].gameObject) { top = _hits[j].gameObject; break; }
                    if (!top) { if (!p.transparent) p.node.issues.Add("miss"); continue; }
                    p.node.rayHitId = identify(top.transform);
                    var receiver = ExecuteEvents.GetEventHandler<IPointerDownHandler>(top);
                    if (!receiver) receiver = ExecuteEvents.GetEventHandler<IPointerClickHandler>(top);
                    if (receiver) p.node.rayReceiverId = identify(receiver.transform);
                    bool own = receiver && p.target && receiver == p.target.gameObject;
                    if (own && p.transparent) p.node.issues.Add("ghost");
                    else if (!own && !p.transparent) p.node.issues.Add("blocked");
                }
                catch (Exception)
                {
                    // 사용자 정의 Raycaster 실패를 성공으로 기록하거나 예외 원문을 내보내지 않는다.
                    p.node.issues.Add("ray_unknown");
                    frame.partial = true;
                    budget = 0;
                }
            }
            _offset = (_offset + Math.Min(n, budget)) % n;
        }

        private static bool PointerReady(EventSystem events, PointerEventData pointer, RectTransform target) =>
            events && events.isActiveAndEnabled && pointer != null && target && target.gameObject.activeInHierarchy;
    }
}
#endif
