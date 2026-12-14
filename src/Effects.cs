using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalTrauma;

internal sealed class Effects
{
    private AudioEchoFilter? echo;
    private AudioLowPassFilter? lowPass;
    readonly AudioClip?[] breaths=new AudioClip?[4];
    int next;
    AudioSource? helmet;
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
    public static void Whisper(PlayerControllerB player)
    {
        if(player==null || player.isPlayerDead || RoundManager.Instance==null) return;
        var origin=player.transform.position+Vector3.up*(player.isCrouching?.85f:1.35f);
        RoundManager.Instance.PlayAudibleNoise(origin,2.2f,.09f,0,
            player.isInHangarShipRoom && StartOfRound.Instance.hangarDoorsClosed,0);
    }


    public void Inhale(PlayerControllerB p)
    {
        if (p.gameplayCamera == null || Plugin.InhaleGain<=0) return;
        int slot=next++%breaths.Length;
        var clip=breaths[slot];
        if(clip==null)
        {
            var samples=BreathSound.Make(slot);
            clip=AudioClip.Create("LT inhale",samples.Length,1,BreathSound.Rate,false);
            clip.SetData(samples,0);
            breaths[slot]=clip;
        }
        if(helmet==null || helmet.transform!=p.gameplayCamera.transform)
        {
            if(helmet!=null) Object.Destroy(helmet);
            helmet=p.gameplayCamera.gameObject.AddComponent<AudioSource>();
            helmet.playOnAwake=false;
            helmet.spatialBlend=0;
            helmet.dopplerLevel=0;
            helmet.reverbZoneMix=0;
        }
        helmet.PlayOneShot(clip,.088f*Plugin.InhaleGain);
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
        Ring(p,down?0:hearing*Plugin.RingGain);
        float recovery=Mathf.Max(state?.Life.Recovery??0,hearing*.74f);
        if ((!down && recovery<=0) || p == null) { ClearFilters(); return; }
        var listener = p.activeAudioListener;
        if (listener == null || !listener.isActiveAndEnabled) listener = StartOfRound.Instance.audioListener;
        if (listener == null) return;
        if (echo != null && echo.gameObject == listener.gameObject)
        {
            float mix=down?1:recovery;
            echo.dryMix=1-.71f*mix;
            echo.wetMix=.045f*mix;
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
            echo.wetMix=.045f;
            echo.dryMix=down?.29f:1-.71f*recovery;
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
        if(helmet!=null) Object.Destroy(helmet);
        Ring(null,0);
        if(tone!=null) Object.Destroy(tone);
        tone=null;
        if(impact!=null) Object.Destroy(impact);
        helmet=null; impact=null;
        for(int i=0;i<breaths.Length;i++)
        {
            if(breaths[i]!=null) Object.Destroy(breaths[i]);
            breaths[i]=null;
        }
    }
}
