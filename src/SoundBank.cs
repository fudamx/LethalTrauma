using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LethalTrauma;

public sealed partial class Plugin
{
    partial void LoadAudio()=>SoundBank.Load();
    partial void BindAudio(bool active)=>SoundBank.Bind(active);
    partial void ReleaseAudio()=>SoundBank.Close();
}

internal static class SoundBank
{
    // Only owned clips may be destroyed. Native references live for one binding.
    static readonly Dictionary<string,AudioClip> owned=new();
    static readonly Dictionary<string,AudioClip[]> groups=new();
    static readonly Dictionary<string,int> last=new();
    static readonly System.Random random=new();

    internal static void Load()
    {
        var assembly=typeof(SoundBank).Assembly;
        const string prefix="LethalTrauma.Sounds.";
        foreach(string path in assembly.GetManifestResourceNames())
        {
            if(!path.StartsWith(prefix,System.StringComparison.Ordinal) || !path.EndsWith(".wav")) continue;
            string name=path.Substring(prefix.Length,path.Length-prefix.Length-4);
            using var stream=assembly.GetManifestResourceStream(path);
            var samples=BreathSound.Read(stream);
            if(samples==null) {Debug.LogWarning("[LT] Invalid recording "+name);continue;}
            var clip=AudioClip.Create("LT "+name,samples.Length,1,BreathSound.Rate,false);
            if(clip.SetData(samples,0)) owned.Add(name,clip);
            else Object.Destroy(clip);
        }
    }

    internal static void Bind(bool active)
    {
        groups.Clear();last.Clear();
        if(!active) return;
        var library=new Dictionary<string,AudioClip>(owned);
        foreach(var c in Resources.FindObjectsOfTypeAll<AudioClip>())
            if(c!=null && c.length>0 && c.loadState!=AudioDataLoadState.Failed &&
               !library.ContainsKey(c.name)) library.Add(c.name,c);
        void Map(string cue,params string[] names)
        {
            var options=new List<AudioClip>();
            foreach(string name in names)
                if(library.TryGetValue(name,out var c)) options.Add(c);
            if(options.Count>0) groups[cue]=options.ToArray();
            else Debug.LogWarning("[LT] No recording for "+cue);
        }
        Map("Inhale","Inhale1","Inhale2","Inhale3");
        Map("Exhale","Exhale1","Exhale2");
        Map("Cough","Cough1","Cough2");
        Map("Pant","Pant1","Pant2");
        Map("Gasp","Breath1","Breath2","Breath3");
        Map("Choke","Wheeze","Cough2");
        Map("Beat","HeartBeat","HeartBeat2");
        Map("Fabric","Rustle1","Rustle2","Rustle3","Rustle4");
        Map("Tank","MetalClank1","ShakeSpraycanFull1","ShakeSpraycanFull2");
        Map("MetalStep","MetalWalk1new","MetalWalk2new","MetalWalk3new","MetalWalk4new","MetalWalk5new");
        Map("Limp","BootStomp1","BootStomp2","BootStomp3");
        Map("Pain","TakeDamage","Wheeze");
        Map("Fall","HeightDamage","BootStomp3");
        Map("Valve","SprayStart","SprayEmpty");
        Map("Click","SmallClick","RemoteClick","FlashlightClickMini");
        Map("ECG","ComputerBeep1","ComputerBeep2","ComputerBeep5");
        Map("Ring","EarsRinging","HeadSwellingRinging");
        Map("Snap","ScissorsSnip","CrackEgg");
        Map("Break","CrackNeck","CrackEgg");
        Map("Wrap","ButlerSuitRustle","Rustle4");
        Debug.Log($"[LT] Audio ready: {owned.Count} embedded, {groups.Count} cues");
    }

    internal static void Close()
    {
        Bind(false);
        foreach(var clip in owned.Values) if(clip!=null) Object.Destroy(clip);
        owned.Clear();
    }

    internal static AudioClip? Pick(string key)
    {
        if(!groups.TryGetValue(key,out var options)) return null;
        int i=random.Next(options.Length);
        if(options.Length>1 && last.TryGetValue(key,out int prev) && i==prev)
            i=(i+1+random.Next(options.Length-1))%options.Length;
        last[key]=i;
        return options[i];
    }

    internal static float Vary(AudioSource source,float gain)
    {
        source.pitch=.94f+.12f*(float)random.NextDouble();
        return Mathf.Clamp01(gain*(.92f+.08f*(float)random.NextDouble()));
    }

    internal static void One(AudioSource source,string key,float gain)
    {
        if(gain<=0) return;
        var clip=Pick(key);
        if(clip!=null) source.PlayOneShot(clip,Vary(source,gain));
    }

    internal static void At(string key,Vector3 position,float gain,float delay=0)
    {
        if(gain<=0) return;
        var clip=Pick(key);
        if(clip==null) return;
        var go=new GameObject("LT "+key);
        go.transform.position=position;
        var source=go.AddComponent<AudioSource>();
        source.clip=clip;source.spatialBlend=1;source.dopplerLevel=0;
        source.minDistance=1;source.maxDistance=8;source.rolloffMode=AudioRolloffMode.Linear;
        source.volume=Vary(source,gain);
        source.PlayDelayed(delay);
        Object.Destroy(go,delay+clip.length/source.pitch+.15f);
    }
}
