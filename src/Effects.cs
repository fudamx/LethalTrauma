using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalTrauma;

internal sealed class Effects
{
    private AudioEchoFilter? echo;
    private AudioLowPassFilter? lowPass;
    readonly Dictionary<PlayerControllerB,AudioSource> mouths=new();
    readonly Dictionary<(Breath,int),AudioClip> breaths=new();
    readonly AudioClip?[] valves=new AudioClip?[4];
    static AudioClip? impact;
    internal static void Fall(Vector3 position)
    {
        if(impact==null)
        {
            var samples=BreathSound.Fall();
            impact=AudioClip.Create("LT suit impact",samples.Length,1,BreathSound.Rate,false);
            impact.SetData(samples,0);
        }
        var go=new GameObject("LT fall");
        go.transform.position=position;
        var source=go.AddComponent<AudioSource>();
        source.clip=impact; source.spatialBlend=1; source.volume=.74f;
        source.minDistance=2; source.maxDistance=11; source.rolloffMode=AudioRolloffMode.Linear;
        source.PlayDelayed(.22f);
        Object.Destroy(go,1f);
    }
    public static void Whisper(PlayerControllerB player,int data)
    {
        if(player==null || player.isPlayerDead || RoundManager.Instance==null) return;
        var origin=player.playerEye!=null?player.playerEye.position:player.transform.position+Vector3.up;
        float force=BreathEvent.Force(data);
        RoundManager.Instance.PlayAudibleNoise(origin,1.4f+force*6,.05f+.34f*force,0,
            player.isInHangarShipRoom && StartOfRound.Instance.hangarDoorsClosed,0);
    }

    internal void Respire(PlayerControllerB p,int data,bool local,float pressure=-1)
    {
        var kind=BreathEvent.Kind(data);
        if(!local) RespiratoryRig.Receive(p,data);
        mouths.TryGetValue(p,out var source);
        if(kind>=Breath.Hold || Plugin.InhaleGain<=0)
        {
            if(source!=null) source.Stop();
            return;
        }
        var anchor=p.playerEye!=null?p.playerEye:p.gameplayCamera.transform;
        if(source==null || source.transform.parent!=anchor)
        {
            if(source!=null) Object.Destroy(source.gameObject);
            var go=new GameObject("LT mouth");
            go.transform.SetParent(anchor,false);
            go.transform.localPosition=new Vector3(0,-.09f,.055f);
            source=mouths[p]=go.AddComponent<AudioSource>();
            source.playOnAwake=false;
            source.spatialBlend=1;
            source.dopplerLevel=0;
            source.minDistance=1;
            source.rolloffMode=AudioRolloffMode.Linear;
            go.AddComponent<AudioLowPassFilter>().enabled=false;
        }
        source.Stop();
        float effort=BreathEvent.Force(data);
        var clipKey=(kind,kind==Breath.Exhale?(data>>4)&15:0);
        if(!breaths.TryGetValue(clipKey,out var clip))
        {
            var samples=BreathSound.Airflow(kind,effort);
            clip=AudioClip.Create("LT "+kind,samples.Length,1,BreathSound.Rate,false);
            clip.SetData(samples,0);
            breaths[clipKey]=clip;
        }
        var listener=StartOfRound.Instance.audioListener;
        bool blocked=!local && listener!=null && Physics.Linecast(source.transform.position,listener.transform.position,
            StartOfRound.Instance.collidersAndRoomMaskAndDefault,QueryTriggerInteraction.Ignore);
        var filter=source.GetComponent<AudioLowPassFilter>();
        filter.enabled=blocked;
        if(blocked) filter.cutoffFrequency=1100;
        source.maxDistance=3+6*effort;
        source.volume=Plugin.InhaleGain*(.065f+.24f*effort)*(blocked?.32f:1);
        source.pitch=kind==Breath.Pant?1+.24f*effort:1;
        source.clip=clip;
        source.Play();
        if(pressure<=0 || kind==Breath.Cough || kind==Breath.Choke) return;
        bool outward=kind==Breath.Exhale,low=pressure<.15f;
        int index=(outward?1:0)+(low?2:0);
        var valve=valves[index];
        if(valve==null)
        {
            var signal=BreathSound.Regulator(outward,low);
            valve=AudioClip.Create(low?"LT low pressure":"LT regulator",signal.Length,1,BreathSound.Rate,false);
            valve.SetData(signal,0);
            valves[index]=valve;
        }
        source.PlayOneShot(valve);
    }

    internal void ClearBreaths()
    {
        foreach(var source in mouths.Values) if(source!=null) Object.Destroy(source.gameObject);
        mouths.Clear();
        for(int i=0;i<valves.Length;i++)
        {
            if(valves[i]!=null) Object.Destroy(valves[i]);
            valves[i]=null;
        }
    }

    AudioSource? tinnitus;
    AudioClip? tone;
    void Ring(PlayerControllerB? p,float level)
    {
        if(p==null || p.gameplayCamera==null || level<=0)
        {
            if(tinnitus!=null) { tinnitus.Stop(); Object.Destroy(tinnitus); tinnitus=null; }
            return;
        }
        if(tone==null)
        {
            var data=new float[BreathSound.Rate];
            for(int i=0;i<data.Length;i++) data[i]=(float)System.Math.Sin(i*(2*System.Math.PI*1450/BreathSound.Rate));
            tone=AudioClip.Create("LT ringing",data.Length,1,BreathSound.Rate,false);
            tone.SetData(data,0);
        }
        if(tinnitus!=null && tinnitus.gameObject!=p.gameplayCamera.gameObject)
        {
            tinnitus.Stop();
            Object.Destroy(tinnitus);
            tinnitus=null;
        }
        if(tinnitus==null)
        {
            tinnitus=p.gameplayCamera.gameObject.AddComponent<AudioSource>();
            tinnitus.spatialBlend=0; tinnitus.loop=true; tinnitus.volume=0;
            tinnitus.clip=tone; tinnitus.Play();
        }
        tinnitus.volume=.017f*level;
    }

    public void Sound(PlayerControllerB? p, bool down)
    {
        var state=p==null?null:Plugin.StateFor(p);
        float hearing=state?.Hearing??0;
        var life=state?.Life;
        float distress=life?.Distress??0;
        float silence=down?1:life?.Collapse??0;
        Ring(p,down?0:Mathf.Max(hearing,distress+.65f*(life?.Gasp??0))*Plugin.RingGain);
        if(tinnitus!=null) tinnitus.pitch=1+.56f*(life?.Panic??0)-.26f*(life?.ShockFade??0);
        float recovery=Mathf.Max(Mathf.Max(distress,life?.Tension??0),Mathf.Max(life?.Recovery??0,hearing*.74f));
        recovery=Mathf.Max(recovery,life?.Muffling??0);
        if ((!down && recovery<=0) || p == null) { ClearFilters(); return; }
        var listener = p.activeAudioListener;
        if (listener == null || !listener.isActiveAndEnabled) listener = StartOfRound.Instance.audioListener;
        if (listener == null) return;
        if (echo != null && echo.gameObject == listener.gameObject)
        {
            float mix=down?1:recovery;
            echo.dryMix=(1-.71f*mix)*(1-silence);
            echo.wetMix=.045f*mix*(1-silence);
            if(lowPass!=null) lowPass.cutoffFrequency=480+21520*(1-mix)*(1-mix);
            return;
        }

        ClearFilters();
        lowPass=listener.gameObject.AddComponent<AudioLowPassFilter>();
        if(lowPass!=null)
        {
            lowPass.cutoffFrequency=down?480f:480+21520*(1-recovery)*(1-recovery);
            lowPass.lowpassResonanceQ=1f;
        }
        echo=listener.gameObject.AddComponent<AudioEchoFilter>();
        if(echo!=null)
        {
            echo.delay=170f;
            echo.decayRatio=.18f;
            echo.wetMix=.045f*recovery*(1-silence);
            echo.dryMix=(1-.71f*recovery)*(1-silence);
        }
    }

    private void ClearFilters()
    {
        if(echo!=null) { echo.enabled=false; Object.Destroy(echo); }
        if(lowPass!=null) { lowPass.enabled=false; Object.Destroy(lowPass); }
        echo=null;
        lowPass=null;
    }
    public void Close()
    {

        ClearFilters();
        ClearBreaths();
        Ring(null,0);
        if(tone!=null) Object.Destroy(tone);
        tone=null;
        if(impact!=null) Object.Destroy(impact);
        impact=null;
        foreach(var clip in breaths.Values) if(clip!=null) Object.Destroy(clip);
        breaths.Clear();
    }
}
