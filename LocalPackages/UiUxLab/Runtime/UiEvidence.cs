#if UNITY_EDITOR || (DEVELOPMENT_BUILD && UIUX_LAB) || (PANDA_QA_PLAYER && !UNITY_EDITOR)
using System;
using System.Collections.Generic;

namespace UiUxLab
{
    // No names, content, device identities or gaze/controller coordinates are serialized.
    [Serializable] public sealed class UiNode
    {
        public int id, parent;
        // Read-only center-ray evidence. IDs are supplied by the caller's
        // identify function; no input is sent and no object names are stored.
        public int rayHitId, rayReceiverId;
        public float[] rect = new float[4];
        public bool visible, active, text;
        public float angle = -1;
        public List<string> issues = new List<string>();
    }

    [Serializable] public sealed class UiFrame
    {
        public string kind = "frame";
        public int frame, w, h;
        public double t;
        public float[] safe = new float[4];
        public bool partial;
        public float costMs;
        public List<string> issues = new List<string>();
        public List<UiNode> nodes = new List<UiNode>();
    }

    [Serializable] internal sealed class SessionHeader
    {
        public string kind = "meta", mode;
        public int v = 1, hz;
        public float dpi, minMm, minAngle;
    }

    [Serializable] internal sealed class Marker
    {
        public string kind = "mark", code;
        public double t;
        public int id, value, direction, count;
        public float aux, range, step;
    }

    [Serializable] internal sealed class Trial
    {
        public string kind = "task", code, result;
        public double t, ms;
        public int actions, errors, help, goalActions, goalMs;
    }

    [Serializable] internal sealed class Footer
    {
        public string kind = "end";
        public double t;
        public int frames, marks, tasks;
        public bool partial;
    }

    // Deterministic geometry and history. Runtime adapter supplies observations, never input.
    public sealed class UiHistory
    {
        private sealed class Last
        {
            public UiNode node;
            public int moves;
            public double born, seen;
            public bool absent;
            public readonly Queue<double> flips = new Queue<double>();
        }
        private readonly Dictionary<int,Last> _history = new Dictionary<int,Last>();
        private readonly Dictionary<int,int> _parents = new Dictionary<int,int>();
        private readonly List<int> _missing = new List<int>();
        private readonly List<UiNode> _candidates = new List<UiNode>();
        private UiFrame _last;

        public static void Add(List<string> list, string code)
        {
            if (!list.Contains(code)) list.Add(code);
        }

        public static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);

        private static bool Moved(float[] a, float[] b, float limit)
        {
            for (int i=0; i<4; i++) if (Math.Abs(a[i]-b[i])>limit) return true;
            return false;
        }

        private bool IsParent(int parent, int child)
        {
            for (int i=0; i<_parents.Count && _parents.TryGetValue(child,out int next); i++)
            {
                if (next==parent) return true;
                if (next==0) return false;
                child=next;
            }
            return false;
        }

        private static bool Intersects(float[] a, float[] b)
        {
            double dx=Math.Min(a[0]+a[2],b[0]+b[2])-Math.Max(a[0],b[0]);
            double dy=Math.Min(a[1]+a[3],b[1]+b[3])-Math.Max(a[1],b[1]);
            return dx>0 && dy>0 && dx*dy>=.15*Math.Min(a[2]*a[3],b[2]*b[3]);
        }

        public void Reset()
        {
            _history.Clear();
            _last=null;
        }

        // A review candidate is not an assertion that an animation or intentional overlay is wrong.
        public void Inspect(UiFrame f, bool xr, float dpi, int hz, float minMm=7, float minAngle=1.5f)
        {
            if (_last!=null)
            {
                if (f.t-_last.t>Math.Max(.5,3d/hz) || f.t<_last.t)
                {
                    Add(f.issues,"gap");
                    f.partial=true;
                }
                if (f.w!=_last.w || f.h!=_last.h || Moved(f.safe,_last.safe,.5f))
                    Add(f.issues,"resized");
            }
            if (f.partial || f.issues.Contains("resized")) _history.Clear();
            _candidates.Clear();
            _parents.Clear();
            foreach (UiNode n in f.nodes)
            {
                _parents[n.id]=n.parent;
                if (!_history.TryGetValue(n.id,out var prev))
                {
                    prev=new Last {born=f.t};
                    _history.Add(n.id,prev);
                }
                var a=n.rect;
                bool valid=a!=null && a.Length==4 && Finite(a[0]) && Finite(a[1]) &&
                    Finite(a[2]) && Finite(a[3]) && a[2]>0 && a[3]>0 && !n.issues.Contains("projection_unknown");
                bool scrolling=n.issues.Contains("scroll");
                if (prev.node!=null)
                {
                    if (n.visible!=(prev.node.visible && !prev.absent)) prev.flips.Enqueue(f.t);
                    while (prev.flips.Count>0 && f.t-prev.flips.Peek()>1) prev.flips.Dequeue();
                    if (prev.flips.Count>=3 && !scrolling) Add(n.issues,"flicker");
                    // Compare screen-space stability only. Head motion moves all projected XR nodes.
                    if (!xr && !scrolling && valid && n.visible && !prev.absent && prev.node.visible && prev.node.rect!=null && prev.node.rect.Length==4 &&
                        f.t-prev.born>=.35 && Moved(a,prev.node.rect,3)) prev.moves++;
                    else prev.moves=0;
                    if (prev.moves>=3) Add(n.issues,"drift");
                }
                prev.node=n; prev.seen=f.t; prev.absent=false;
                if (!n.visible || !n.active || !valid || scrolling) continue;
                if (xr)
                {
                    if (!Finite(n.angle) || n.angle<=0) Add(n.issues,"gaze_unknown");
                    else if (n.angle<minAngle) Add(n.issues,"narrow");
                }
                else
                {
                    if (dpi<=0 || !Finite(dpi)) Add(n.issues,"dpi_unknown");
                    else if (25.4*Math.Min(a[2],a[3])/dpi<minMm) Add(n.issues,"small");
                }
                _candidates.Add(n);
            }
            _missing.Clear();
            foreach (var pair in _history)
            {
                if (_parents.ContainsKey(pair.Key)) continue;
                var old=pair.Value;
                if (f.t-old.seen>1 || old.node.issues.Contains("scroll"))
                    _missing.Add(pair.Key);
                else if (!old.absent)
                {
                    if (old.node.visible) old.flips.Enqueue(f.t);
                    old.absent=true;
                    old.moves=0;
                }
            }
            foreach (int id in _missing) _history.Remove(id);
            for (int i=0; i<_candidates.Count; i++)
            for (int j=0; j<i; j++)
            {
                UiNode a=_candidates[i], b=_candidates[j];
                if (!Intersects(a.rect,b.rect) || IsParent(a.id,b.id) || IsParent(b.id,a.id)) continue;
                Add(a.issues,"overlap"); Add(b.issues,"overlap");
            }
            if (f.partial) _history.Clear();
            _last=f;
        }
    }

    // One observation per settled page. A drag, resize or filter change starts a new baseline.
    public sealed class UiPageCheck
    {
        private int _lastIndex;
        private float _lastOffset, _lastRange, _lastStep;
        private bool _ready;
        public void Reset() { _ready=false; }

        public void Observe(List<string> issues, int direction, int index, int count,
            float offset, float range, float step)
        {
            if (direction < -1 || direction > 1 || !UiHistory.Finite(offset) || !UiHistory.Finite(range) ||
                !UiHistory.Finite(step) || step<=0 || range<0 || range/step>1000000)
                throw new ArgumentOutOfRangeException("page");
            bool expectedPages=range>.5f;
            int expected=expectedPages ? (int)Math.Ceiling(range/step)+1 : 0;
            if (count!=expected || (count>0 && (index<0 || index>=count)) ||
                offset<-.5f || offset>range+.5f ||
                (count>0 && ((offset<=.01f && index!=0) || (range-offset<=.01f && index!=count-1))))
                UiHistory.Add(issues,"pageMismatch");
            if (_ready && direction!=0 && Math.Abs(_lastRange-range)<=.1f && Math.Abs(_lastStep-step)<=.1f)
            {
                long delta=(long)index-_lastIndex;
                if (Math.Abs(delta)>1) UiHistory.Add(issues,"pageSkip");
                if (direction*(offset-_lastOffset)<=.001f || direction*delta<=0)
                    UiHistory.Add(issues,"pageEdge");
                if (Math.Abs(offset-Math.Min(range,Math.Max(0,(long)_lastIndex+direction)*step))>.5f)
                    UiHistory.Add(issues,"pageMismatch");
            }
            _lastIndex=index; _lastOffset=offset; _lastRange=range; _lastStep=step; _ready=true;
        }
    }
}
#endif
