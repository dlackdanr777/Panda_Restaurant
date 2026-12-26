#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Optional, QA only. No input injection, scene mutation, account initialization or publishing.
namespace LocalQa.Pages
{
    public sealed class PandaFilmWindow : EditorWindow
    {
        string code="P01", folder;
        int phase, fps=15, seconds=8, frames, width, height, lastFrame;
        bool reviewed, running;
        double started, due;
        MethodInfo check;
        IDisposable audioTrace;
        Action meter;
        void AttachTrace()
        {
            try
            {
                var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("PandaSoundTrace",false)).FirstOrDefault(t=>t!=null);
                if(type==null)throw new InvalidOperationException("No audio observer");
                audioTrace=(IDisposable)Activator.CreateInstance(type,folder,started);
                meter=(Action)Delegate.CreateDelegate(typeof(Action),audioTrace,"Sample");
            }
            catch(Exception e){Debug.LogWarning("Audio trace unavailable: "+e.GetType().Name);}
        }
        static readonly string[] Phases={"baseline","after","retest"};
        [MenuItem("Tools/UI UX Lab/Panda Film")]
        static void Open()=>GetWindow<PandaFilmWindow>("Panda Film");
        void OnEnable()
        {
            EditorApplication.update+=Tick;
            EditorApplication.playModeStateChanged+=State;
            AssemblyReloadEvents.beforeAssemblyReload+=Abort;
        }
        void OnDisable()
        {
            EditorApplication.update-=Tick;
            EditorApplication.playModeStateChanged-=State;
            AssemblyReloadEvents.beforeAssemblyReload-=Abort;
            Abort();
        }
        void State(PlayModeStateChange s){if(s!=PlayModeStateChange.EnteredPlayMode) Abort();}
        void Abort()=>Stop("INTERRUPTED");
        bool Safe()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isPaused || EditorApplication.isCompiling ||
                EditorApplication.isUpdating || !reviewed || EditorUtility.scriptCompilationFailed) return false;
            if(check==null)
                check=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("PopupStoreGameViewCapture",false))
                    .FirstOrDefault(t=>t!=null)?.GetMethod("SafeOwner", BindingFlags.Static|BindingFlags.NonPublic);
            return check!=null && check.ReturnType==typeof(bool) && (bool)check.Invoke(null,null);
        }
        void OnGUI()
        {
            if(Event.current.type==EventType.KeyDown && Event.current.keyCode==KeyCode.Escape){Abort();return;}
            if(running)
            {
                GUILayout.Label("Frames requested: "+frames);
                if(GUILayout.Button("Stop / incomplete")) Abort();
                return;
            }
            code=EditorGUILayout.TextField("Case",code);
            phase=EditorGUILayout.Popup("Phase",phase,Phases);
            seconds=EditorGUILayout.IntSlider("Seconds",seconds,2,20);
            fps=EditorGUILayout.IntSlider("Requested FPS",fps,5,30);
            reviewed=EditorGUILayout.ToggleLeft("Offline dummy data only. Game view cleared for local capture.",reviewed);
            EditorGUILayout.HelpBox("Game View PNG only. Separate audio metrics only. Never measure performance while recording. Stop before leaving the approved view.",MessageType.Info);
            if(GUILayout.Button("Capture Game View"))
            {
                try {
                    if (!System.Text.RegularExpressions.Regex.IsMatch(code,@"\A[PUFS][0-9]{2}\z") || !Safe())
                    {ShowNotification(new GUIContent("Blocked: case or isolated Stage1 owner"));return;}
                    width=Screen.width; height=Screen.height;
                    if(width<=0||height<=0||(long)width*height*seconds*fps>1200000000L)
                    {ShowNotification(new GUIContent("Reduce duration or FPS"));return;}
                    folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../Temp/PandaFilm",Guid.NewGuid().ToString("D")));
                    Directory.CreateDirectory(folder);
                    File.WriteAllText(Path.Combine(folder,"capture.txt"),string.Join("\n",code,Phases[phase],
                        DateTime.UtcNow.ToString("o"),width.ToString(),height.ToString(),fps.ToString(),seconds.ToString()));
                    File.WriteAllText(Path.Combine(folder,"frames.csv"),"index,requestedMs,unityFrame\n");
                    frames=0; lastFrame=-1; started=due=EditorApplication.timeSinceStartup;running=true; AttachTrace();
                } catch(Exception e){Abort();Debug.LogException(e);}
            }
        }
        void Tick()
        {
            if(!running)return;
            try {
                double now=EditorApplication.timeSinceStartup;
                if(!Safe() || Screen.width!=width || Screen.height!=height || Input.GetKeyDown(KeyCode.Escape))
                {Abort();return;}
                meter?.Invoke();
                if(now-started>=seconds){Stop(frames>=2?"REQUESTS_DONE":"INCOMPLETE");return;}
                if(now<due || Time.frameCount==lastFrame)return;
                lastFrame=Time.frameCount;
                ScreenCapture.CaptureScreenshot(Path.Combine(folder,frames.ToString("D5")+".png"));
                File.AppendAllText(Path.Combine(folder,"frames.csv"),frames+","+
                    ((now-started)*1000).ToString("F3",CultureInfo.InvariantCulture)+","+lastFrame+"\n");
                frames++; due=now+1d/fps; Repaint();
            }catch(Exception e){Abort();Debug.LogException(e);}
        }
        void Stop(string status)
        {
            if(!running)return;
            running=false; reviewed=false;
            meter=null;
            try {audioTrace?.Dispose();}catch(Exception e){Debug.LogException(e);}
            audioTrace=null;
            File.WriteAllText(Path.Combine(folder,"state.txt"),status);
            Debug.Log("Panda Film "+status+" "+folder);Repaint();
        }
    }
}
#endif
