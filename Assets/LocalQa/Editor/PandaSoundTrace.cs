#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Lives in Assembly-CSharp-Editor. Never records samples to disk or changes the mixer.
public sealed class PandaSoundTrace : IDisposable
{
    readonly string folder;
    readonly double start;
    readonly SoundManager manager;
    readonly List<string> rows = new List<string>(2200);
    readonly float[] buffer = new float[1024];
    readonly bool stereo;
    double last = -1;
    int dropped;
    bool ended, failed;
    public PandaSoundTrace(string path,double epoch)
    {
        manager=SoundManager.TryGetExistingInstance();
        if(manager==null) throw new InvalidOperationException("No existing audio owner");
        folder=path;start=epoch;
        stereo=AudioSettings.speakerMode==AudioSpeakerMode.Stereo;
        rows.Add("requestedMs,unityFrame,dsp,event,assetGuid,sourceVolume,estimatedVolume,pitch,offsetSec,poolMuted,engineSuppressed,listenerPaused,listenerVolume,leftPeak,leftRms,rightPeak,rightRms");
        manager.EffectPlaybackRequested+=Request;
    }
    bool Accept()
    {
        if(ended || failed)return false;
        if(rows.Count<8193)return true;
        dropped++;return false;
    }
    string Prefix(string kind)=>FormattableString.Invariant($"{(EditorApplication.timeSinceStartup-start)*1000:F3},{Time.frameCount},{AudioSettings.dspTime:F6},{kind},");
    string Settings()=>FormattableString.Invariant($"{manager.IsEffectAudioMuted},{manager.SuppressNativePlaybackForTests},{AudioListener.pause},{AudioListener.volume:F5},");
    void Request(SoundManager.EffectPlaybackDiagnostic e)
    {
        if(!Accept())return;
        try
        {
            string id=e.Clip==null?"":AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(e.Clip));
            rows.Add(Prefix("pool_request")+FormattableString.Invariant($"{id},{e.Volume:F5},{e.EffectiveVolume:F5},{e.Pitch:F4},{e.StartSeconds:F5},")+Settings()+",,,");
        }
        catch(Exception){failed=true;}
    }
    string Channel(int channel)
    {
        AudioListener.GetOutputData(buffer,channel);
        double sq=0;float peak=0;
        foreach(float sample in buffer)
        {
            if(float.IsNaN(sample)||float.IsInfinity(sample))throw new InvalidDataException();
            peak=Math.Max(peak,Math.Abs(sample));sq+=(double)sample*sample;
        }
        return FormattableString.Invariant($"{peak:F8},{Math.Sqrt(sq/buffer.Length):F8}");
    }
    public void Sample()
    {
        if(!Accept())return;
        if(manager==null||manager!=SoundManager.TryGetExistingInstance()){failed=true;return;}
        double now=AudioSettings.dspTime;
        if(now<=last)return;
        last=now;
        try {rows.Add(Prefix("mix_sample")+",,,,,"+Settings()+Channel(0)+","+(stereo?Channel(1):","));}
        catch(Exception){failed=true;}
    }
    public void Dispose()
    {
        if(ended)return;
        ended=true;
        if(!ReferenceEquals(manager,null))manager.EffectPlaybackRequested-=Request;
        File.WriteAllLines(Path.Combine(folder,"audio.csv"),rows);
        File.WriteAllText(Path.Combine(folder,"audio_state.txt"),
            $"failed={failed}\ndropped={dropped}\nrate={AudioSettings.outputSampleRate}\nstereo={stereo}\n");
    }
}
#endif
