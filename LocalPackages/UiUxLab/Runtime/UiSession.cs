#if UNITY_EDITOR || (DEVELOPMENT_BUILD && UIUX_LAB)
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using Clock = System.Diagnostics.Stopwatch;

namespace UiUxLab
{
    /// <summary>Single main-thread session. Call Tick once per frame, then Dispose in OnDisable.</summary>
    public sealed class UiSession : IDisposable
    {
        sealed class Identity : IEqualityComparer<Transform>
        {
            public bool Equals(Transform x, Transform y) => ReferenceEquals(x,y);
            public int GetHashCode(Transform x) => RuntimeHelpers.GetHashCode(x);
        }

        struct Wait
        {
            public RectTransform target;
            public int id;
            public bool on;
            public double deadline;
        }

        const long Cap=24*1024*1024;
        private static readonly Regex ValidCode=new Regex(@"\A[A-Za-z][A-Za-z0-9_-]{0,31}\z");
        private readonly RectTransform _root;
        private readonly Camera _view;
        private readonly bool _xr;
        private readonly int _hz, _limit, _rays;
        private readonly float _dpi, _minMm, _minAngle;
        private readonly UiSampler _adapter=new UiSampler();
        private readonly UiHistory _history=new UiHistory();
        private readonly UiPageCheck _page=new UiPageCheck();
        private readonly Dictionary<Transform,int> _ids=new Dictionary<Transform,int>(new Identity());
        private readonly List<Transform> _reverse=new List<Transform>{null};
        private readonly Dictionary<int,int> _bindings=new Dictionary<int,int>();
        private readonly Dictionary<int,UiNode> _unique=new Dictionary<int,UiNode>();
        private readonly List<Wait> _pending=new List<Wait>();
        private readonly List<string> _dirty=new List<string>();
        private RectTransform _fitChild, _fitBox;
        private int _fitId;
        private readonly Vector3[] _corners=new Vector3[4];
        private readonly Clock _clock=Clock.StartNew();
        private readonly Footer _end=new Footer();
        private readonly UTF8Encoding _utf8=new UTF8Encoding(false);
        private readonly StreamWriter _file;
        private long _used;
        private int _lastTick=-1;
        private double _next, _start;
        private Trial _task;
        private bool _stopping;
        public UiFrame Last { get; private set; }
        public bool Closed { get; private set; }
        public bool IsTask => _task!=null;
        public int Count => _end.frames;
        public string FileName { get; }
        public bool Partial => _end.partial;
        public double Seconds => _clock.Elapsed.TotalSeconds;

        public UiSession(RectTransform root, Camera view=null, bool xr=false, int hz=5, int limit=96,
            int rays=8, float minMm=7, float minAngle=1.5f)
        {
            if (!root || !Application.isPlaying || !root.gameObject.scene.IsValid())
                throw new ArgumentException("Select a play-mode RectTransform.");
            if (xr && !view) throw new ArgumentException("Select the actual XR camera.");
            if (hz<1 || hz>30 || limit<1 || limit>256 || rays<0 || rays>32 ||
                !UiHistory.Finite(minMm) || !UiHistory.Finite(minAngle) || minMm<=0 || minAngle<=0)
                throw new ArgumentOutOfRangeException("settings");
            _root=root; _view=view; _xr=xr; _hz=hz; _limit=limit; _rays=rays;
            _minMm=minMm; _minAngle=minAngle;
            _adapter.Include=item=>_ids.TryGetValue(item,out int i) && (_bindings.ContainsKey(i) || i==_fitId);
            _dpi=Screen.dpi;
            if (!UiHistory.Finite(_dpi) || _dpi<0) _dpi=0;
            string path=Application.persistentDataPath;
            if (string.IsNullOrWhiteSpace(path)) throw new IOException("Local data directory is unavailable.");
            path=Directory.CreateDirectory(Path.Combine(path,"UiUxLab")).FullName;
            FileName=Path.Combine(path,Guid.NewGuid().ToString("N")+".jsonl");
            _file=new StreamWriter(new FileStream(FileName,FileMode.CreateNew,FileAccess.Write,FileShare.Read),_utf8);
            try
            {
                Write(new SessionHeader{mode=xr?"xr":"mobile",hz=hz,dpi=_dpi,minMm=minMm,minAngle=minAngle});
                _file.Flush();
            }
            catch { _file.Dispose(); throw; }
        }

        public bool Owns(Transform target) => !Closed && _root && target && (target==_root || target.IsChildOf(_root));
        public Transform Resolve(int id) => id>0 && id<_reverse.Count ? _reverse[id] : null;
        private int Id(Transform value)
        {
            if (!value) return 0;
            if (_ids.TryGetValue(value,out var id)) return id;
            if (_ids.Count>=8192) throw new InvalidOperationException("Identity limit reached.");
            id=_reverse.Count; _ids.Add(value,id); _reverse.Add(value); return id;
        }
        private bool Write(object value)
        {
            if (Closed) return false;
            try
            {
                string line=JsonUtility.ToJson(value);
                int bytes=_utf8.GetByteCount(line)+1;
                if (!(value is Footer) && (_used+bytes>Cap-512 || _end.marks+_end.tasks>=20000))
                {
                    _end.partial=true;
                    if (!_stopping) Stop(true);
                    return false;
                }
                _file.Write(line); _file.Write('\n'); _used+=bytes;
                return true;
            }
            catch
            {
                _end.partial=true;
                Release();
                throw;
            }
        }
        private static void Code(string code)
        {
            if (code==null || !ValidCode.IsMatch(code)) throw new ArgumentException("Use a short anonymous action code.");
        }
        private void Record(string code,int id=0,int value=0,float aux=0,double? at=null)
        {
            if (Write(new Marker{t=at??Seconds,code=code,id=id,value=value,aux=aux})) _end.marks++;
        }
        public void Mark(string code,Transform target=null)
        {
            if (Closed) return;
            Code(code);
            if (target && !Owns(target)) throw new ArgumentException("Outside scope.");
            switch (code)
            {
                case "overhang": case "fitStart": case "expect": case "reached": case "late": case "bind": case "page":
                case "taskBegin": case "missed": case "tap": case "help": case "unmatched":
                    throw new ArgumentException("Reserved marker.");
            }
            Record(code,Id(target));
        }

        public void WatchFit(RectTransform child,RectTransform box)
        {
            if (Closed || !Owns(child) || !Owns(box) || child==box || !child.IsChildOf(box))
                throw new ArgumentException("Specify one child and containing panel in scope.");
            _fitChild=child; _fitBox=box; _fitId=Id(child);
            Record("fitStart",_fitId);
        }
        public void ClearFit()
        {
            _fitId=0; _fitChild=null; _fitBox=null;
        }
        private void Fit(UiFrame f)
        {
            if (_fitId==0) return;
            if (!Owns(_fitChild) || !Owns(_fitBox) || !_fitChild.IsChildOf(_fitBox))
            {
                UiHistory.Add(f.issues,"fitLost");
                f.partial=true;
                ClearFit();
                return;
            }
            if (!_fitChild.gameObject.activeInHierarchy) return;
            Rect r=_fitBox.rect;
            _fitChild.GetWorldCorners(_corners);
            float excess=0;
            foreach (var c in _corners)
            {
                Vector3 q=_fitBox.InverseTransformPoint(c);
                excess=Mathf.Max(excess,Mathf.Max(r.xMin-q.x,q.x-r.xMax),Mathf.Max(r.yMin-q.y,q.y-r.yMax));
            }
            if (!UiHistory.Finite(excess) || r.width<=0 || r.height<=0)
            {
                UiHistory.Add(f.issues,"fitLost"); f.partial=true;
            }
            else if (excess>.5f)
            {
                var node=f.nodes.Find(x=>x.id==_fitId);
                UiHistory.Add(node!=null?node.issues:f.issues,"outsideParent");
                Record("overhang",_fitId,aux:excess,at:f.t);
            }
        }

        // An expectation observes activeInHierarchy. Occlusion and first rendered pixels are independent.
        public void ExpectActive(RectTransform target,bool on,int timeoutMs=1000)
        {
            if (Closed) return;
            if (!Owns(target) || timeoutMs<1 || timeoutMs>600000 || _pending.Count>=32)
                throw new ArgumentException("Check target, timeout or pending limit.");
            int id=Id(target);
            _pending.Add(new Wait{target=target,id=id,on=on,deadline=Seconds+.001*timeoutMs});
            Record("expect",id,on?1:0,timeoutMs);
        }

        // Anonymous slot indices never leave memory. Unbind on return to pool.
        public void Bind(RectTransform row,int expectedIndex,int observedIndex)
        {
            if (Closed) return;
            if (!Owns(row) || expectedIndex<0 || observedIndex<0) throw new ArgumentException("Expected two row indices.");
            int id=Id(row);
            _bindings[id]=observedIndex;
            if (expectedIndex!=observedIndex) UiHistory.Add(_dirty,"staleBind");
            Record("bind",id);
        }
        public void Unbind(RectTransform row)
        {
            if (!Closed && row && _ids.TryGetValue(row,out int id)) _bindings.Remove(id);
        }

        public void Page(int direction,int shownIndex,int count,float offset,float range,float step)
        {
            if (Closed) return;
            _page.Observe(_dirty,direction,shownIndex,count,offset,range,step);
            if (Write(new Marker{t=Seconds,code="page",value=shownIndex,aux=offset,
                direction=direction,count=count,range=range,step=step})) _end.marks++;
        }

        public void BeginTask(string code,int goalMs=0,int goalActions=0)
        {
            if (Closed || _task!=null) throw new InvalidOperationException("Cannot begin another task.");
            Code(code);
            if (goalMs<0 || goalMs>1000000000 || goalActions<0) throw new ArgumentOutOfRangeException("goals");
            _task=new Trial{code=code,goalMs=goalMs,goalActions=goalActions};
            _start=Seconds;
            Record("taskBegin");
        }

        // One explicit manual or instrumented input, never an injected click. A wrong input counts once.
        public void Action(bool mistake=false)
        {
            if (Closed || _task==null) return;
            _task.actions++;
            if (mistake) _task.errors++;
            Record(mistake?"missed":"tap");
        }
        public void Help()
        {
            if (!Closed && _task!=null) { _task.help++; Record("help"); }
        }
        public void Finish(string result)
        {
            if (Closed || _task==null) return;
            if (result!="ok" && result!="fail" && result!="abort") throw new ArgumentException("Unknown result.");
            var saved=_task; _task=null;
            saved.t=Seconds; saved.ms=1000*(saved.t-_start); saved.result=result;
            if (Write(saved)) _end.tasks++;
        }
        public void Tick(bool force=false)
        {
            if (Closed || _stopping) return;
            int frame=Time.frameCount;
            double t=Seconds;
            if (_lastTick==frame || (!force && t<_next)) return;
            _lastTick=frame;
            _next=t+1d/_hz;
            try
            {
                var safe=Screen.safeArea;
                var f=new UiFrame{frame=frame,t=t,w=Screen.width,h=Screen.height,
                    safe=new[]{safe.x,safe.y,safe.width,safe.height}};
                f.issues.AddRange(_dirty);
                _dirty.Clear();
                if (f.w<=0 || f.h<=0 || (!_xr && (safe.width<=0 || safe.height<=0))) f.partial=true;
                _adapter.Sample(_root,_view,_xr,_limit,_rays,Id,f);
                _history.Inspect(f,_xr,_dpi,_hz,_minMm,_minAngle);
                if (f.issues.Contains("resized")) _page.Reset();
                Fit(f);
                if (Closed) return;
                _unique.Clear();
                foreach (var node in f.nodes)
                {
                    if (!node.visible || !_bindings.TryGetValue(node.id,out int key)) continue;
                    if (_unique.TryGetValue(key,out var previous))
                    {
                        UiHistory.Add(previous.issues,"duplicateBind");
                        UiHistory.Add(node.issues,"duplicateBind");
                    }
                    _unique[key]=node;
                }
                for (int i=_pending.Count-1;i>=0;i--)
                {
                    Wait e=_pending[i];
                    bool owned=Owns(e.target);
                    bool achieved=owned && e.target.gameObject.activeInHierarchy==e.on;
                    if (owned && !achieved && t<e.deadline) continue;
                    _pending.RemoveAt(i);
                    if (!owned)
                    {
                        f.partial=true;
                        UiHistory.Add(f.issues,"unmatched");
                        Record("unmatched",e.id,at:t);
                        if (Closed) return;
                        continue;
                    }
                    bool timely=achieved && t<=e.deadline;
                    Record(timely?"reached":"late",e.id,at:t);
                    if (Closed) return;
                    if (!timely) UiHistory.Add(f.issues,"late");
                }
                f.costMs=(float)((Seconds-t)*1000);
                if (f.costMs>5) UiHistory.Add(f.issues,"budget");
                if (!Write(f)) return;
                Last=f; _end.frames++; _end.partial|=f.partial;
                if (_end.frames%_hz==0) _file.Flush();
                if (_end.frames>=2500 || !_root || (_xr && !_view)) Stop(true);
            }
            catch
            {
                if (!Closed) Stop(true);
                throw;
            }
        }

        public void Stop(bool interrupted=false)
        {
            if (Closed || _stopping) return;
            _stopping=true;
            try
            {
                _end.partial|=interrupted || _end.frames==0 || _task!=null || _pending.Count!=0 || _dirty.Count!=0;
                if (_task!=null) Finish("abort");
                if (_pending.Count!=0 || _dirty.Count!=0) Record("unmatched");
                _end.t=Seconds;
                Write(_end);
            }
            finally { Release(); }
        }
        private void Release()
        {
            if (Closed) return;
            Closed=true; _clock.Stop();
            ClearFit(); _ids.Clear(); _reverse.Clear(); _bindings.Clear(); _pending.Clear(); _unique.Clear();
            _history.Reset();
            try { _file.Dispose(); }
            catch { _end.partial=true; throw; }
        }
        public void Dispose() => Stop();
    }
}
#endif
