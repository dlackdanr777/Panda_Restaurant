using System;
using System.IO;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace UiUxLab.Editor
{
    public sealed class AuditWindow : EditorWindow
    {
        public static UiSession Current { get; private set; }
        private ObjectField _root, _camera, _expected, _fitBox, _fitChild;
        private Toggle _xr;
        private IntegerField _rate, _cap, _rays, _deadline, _goalMs, _goalCount, _inspect;
        private FloatField _mm, _angle;
        private TextField _code;
        private Label _status, _summary, _file;
        private VisualElement _config, _commands, _task;
        private Button _begin, _startTask;
        private string _path;
        private int _seen;
        private double _nextPaint;
        private bool Running => Current!=null && !Current.Closed;

        [MenuItem("Tools/UI UX Lab/Observe")]
        public static void Open()
        {
            var w=GetWindow<AuditWindow>();
            w.titleContent=new GUIContent("UI · UX Lab");
            w.minSize=new Vector2(360,440);
        }

        private void OnEnable()
        {
            EditorApplication.pauseStateChanged+=OnPause;
            EditorApplication.playModeStateChanged+=OnPlayMode;
            EditorApplication.update+=Poll;
        }

        private void OnDisable()
        {
            EditorApplication.pauseStateChanged-=OnPause;
            EditorApplication.playModeStateChanged-=OnPlayMode;
            EditorApplication.update-=Poll;
            Stop(true);
        }

        private void OnPause(PauseState state)
        {
            if (state==PauseState.Paused) Stop(true);
        }

        private void OnPlayMode(PlayModeStateChange state)
        {
            if (state==PlayModeStateChange.ExitingPlayMode) Stop(true);
        }

        private T Field<T>(VisualElement parent,T field) where T : VisualElement
        {
            parent.Add(field);
            field.style.marginBottom=4;
            return field;
        }

        private VisualElement Row(VisualElement parent)
        {
            var row=Field(parent,new VisualElement());
            row.style.flexDirection=FlexDirection.Row;
            row.style.flexWrap=Wrap.Wrap;
            return row;
        }

        private Label Note(VisualElement p,string s)
        {
            var label=Field(p,new Label(s));
            label.style.whiteSpace=WhiteSpace.Normal;
            label.style.marginTop=5;
            return label;
        }

        private Button Command(VisualElement p,string name,Action action)
        {
            var b=Field(p,new Button(()=>Guard(action)){text=name});
            b.style.height=28;
            b.style.flexGrow=1;
            return b;
        }

        public void CreateGUI()
        {
            rootVisualElement.Clear();
            var body=new ScrollView();
            rootVisualElement.Add(body);
            body.style.flexGrow=1;
            body.style.paddingLeft=10; body.style.paddingRight=10;
            var heading=Note(body,"UI · UX Lab     |     uGUI");
            heading.style.fontSize=18;
            heading.style.unityFontStyleAndWeight=FontStyle.Bold;
            Note(body,"Play 모드에서 검사할 패널을 지정하세요. 창을 닫기 전에 기록을 종료하세요.");
            _config=Field(body,new VisualElement());
            _root=Field(_config,new ObjectField("검사 영역"){objectType=typeof(RectTransform),allowSceneObjects=true});
            Command(_config,"현재 선택한 RectTransform 사용",()=>_root.value=Selection.activeTransform as RectTransform);
            _xr=Field(_config,new Toggle("XR 월드 공간"));
            _camera=Field(_config,new ObjectField("관찰 카메라"){objectType=typeof(Camera),allowSceneObjects=true});
            var settings=Field(_config,new Foldout{text="측정 설정",value=false});
            _rate=Field(settings,new IntegerField("초당 표본 1–30"){value=5});
            _cap=Field(settings,new IntegerField("요소 한도 1–256"){value=96});
            _rays=Field(settings,new IntegerField("모바일 입력 검사 0–32"){value=8});
            _mm=Field(settings,new FloatField("모바일 기준 mm"){value=7});
            _angle=Field(settings,new FloatField("XR 기준 각도 °"){value=1.5f});
            Note(settings,"크기 기준은 검토용 초깃값입니다. 짧은 전환은 15~30Hz에서 좁은 영역으로 확인하세요.");
            _begin=Command(_config,"기록 시작",Begin);
            _status=Note(body,"대기 중");
            _summary=Note(body,"");
            _commands=Field(body,new VisualElement());
            var bar=Row(_commands);
            Command(bar,"지금 표식",()=>Current.Mark("checkpoint"));
            Command(bar,"기록 종료",()=>Stop(false));
            _inspect=Field(_commands,new IntegerField("요소 번호"){value=1});
            Command(_commands,"해당 오브젝트 표시",()=>{
                var obj=Current.Resolve(_inspect.value);
                if (!obj) throw new InvalidOperationException("이미 제거됐거나 없는 번호입니다.");
                EditorGUIUtility.PingObject(obj.gameObject);
            });
            var fit=Field(_commands,new Foldout{text="패널 경계 이탈 감시",value=false});
            _fitBox=Field(fit,new ObjectField("부모 영역"){objectType=typeof(RectTransform),allowSceneObjects=true});
            _fitChild=Field(fit,new ObjectField("검사할 자식"){objectType=typeof(RectTransform),allowSceneObjects=true});
            var pair=Row(fit);
            Command(pair,"감시 시작",()=>Current.WatchFit(_fitChild.value as RectTransform,_fitBox.value as RectTransform));
            Command(pair,"감시 해제",()=>Current.ClearFit());
            var check=Field(_commands,new Foldout{text="동적 패널의 활성화/비활성화 기한",value=false});
            _expected=Field(check,new ObjectField("관찰할 패널"){objectType=typeof(RectTransform),allowSceneObjects=true});
            _deadline=Field(check,new IntegerField("제한 시간 ms"){value=2000});
            var checks=Row(check);
            Command(checks,"열림 대기",()=>Expect(true));
            Command(checks,"닫힘 대기",()=>Expect(false));
            Note(check,"먼저 대기 버튼을 누르고 게임에서 조작하세요. 입력이 시작될 때부터 재려면 코드에서 ExpectActive를 호출합니다.");
            Note(_commands,"과제 관찰 · 관찰자가 직접 셉니다. 이름 대신 영문 과제 코드만 사용하세요.");
            _code=Field(_commands,new TextField("과제 코드"){value="open",maxLength=32});
            _goalMs=Field(_commands,new IntegerField("목표 ms · 0 미설정"){value=10000});
            _goalCount=Field(_commands,new IntegerField("목표 조작 수"){value=3});
            _startTask=Command(_commands,"과제 시작",()=>Current.BeginTask(_code.value,_goalMs.value,_goalCount.value));
            _task=Field(_commands,new VisualElement());
            var input=Row(_task);
            Command(input,"조작 +1",()=>Current.Action());
            Command(input,"오조작 +1",()=>Current.Action(true));
            Command(input,"도움 +1",()=>Current.Help());
            var end=Row(_task);
            Command(end,"성공",()=>Current.Finish("ok"));
            Command(end,"실패",()=>Current.Finish("fail"));
            Command(end,"중단",()=>Current.Finish("abort"));
            _file=Note(body,_path??"종료 후 JSONL을 오프라인 보고서에 여세요.");
            Command(body,"마지막 기록 위치 열기",()=>{
                if (!File.Exists(_path)) throw new InvalidOperationException("세션 파일이 없습니다.");
                EditorUtility.RevealInFinder(_path);
            });
            State();
        }

        private void Expect(bool on)
        {
            var target=_expected.value as RectTransform;
            if (!Current.Owns(target)) throw new ArgumentException("같은 검사 범위의 패널을 선택하세요.");
            Current.ExpectActive(target,on,_deadline.value);
        }

        private void Guard(Action action)
        {
            try { action(); State(); }
            catch (Exception e)
            {
                if (_status!=null) _status.text="확인 필요 · "+e.Message;
                State();
            }
        }

        private void Begin()
        {
            if (Running || !EditorApplication.isPlaying || EditorApplication.isPaused)
                throw new InvalidOperationException("실행 중인 Play 모드에서 시작하세요.");
            var s=new UiSession(_root.value as RectTransform,_camera.value as Camera,
                _xr.value,_rate.value,_cap.value,_rays.value,_mm.value,_angle.value);
            Current=s;
            _path=s.FileName; _file.text=_path;
            _seen=0; _nextPaint=0; _status.text="기록 중"; _summary.text="";
        }

        private void Stop(bool interrupted)
        {
            var s=Current;
            Current=null;
            if (s==null) return;
            try
            {
                s.Stop(interrupted);
                if (_status!=null) _status.text=(s.Partial?"부분 기록":"기록 종료")+" · "+s.Count+"개 표본";
            }
            catch (Exception e) { if (_status!=null) _status.text="저장 오류 · "+e.GetType().Name; }
            State();
        }

        private void State()
        {
            if (_commands==null) return;
            _commands.SetEnabled(Running);
            _config.SetEnabled(!Running);
            _begin.SetEnabled(!Running);
            _startTask.SetEnabled(Running && !Current.IsTask);
            _task.SetEnabled(Running && Current.IsTask);
        }

        private void Poll()
        {
            if (Current==null || EditorApplication.isPaused) return;
            try
            {
                var s=Current;
                s.Tick();
                if (s.Closed) { Stop(false); return; }
                if (_status==null || s.Count==_seen || s.Seconds<_nextPaint) return;
                _seen=s.Count; _nextPaint=s.Seconds+.2;
                UiFrame f=s.Last;
                int n=0; string first=null;
                foreach (var node in f.nodes)
                {
                    if (node.issues.Count==0) continue;
                    n++;
                    if (first==null) first="#"+node.id+"  "+string.Join(", ",node.issues);
                }
                _status.text=$"기록 {s.Count} · 요소 {f.nodes.Count} · 신호 있는 요소 {n} · {f.costMs:F2} ms";
                _summary.text=string.Join(", ",f.issues)+" "+(first??"");
            }
            catch (Exception e)
            {
                Stop(true);
                if (_status!=null) _status.text="수집 중단 · "+e.GetType().Name;
            }
        }
    }
}
