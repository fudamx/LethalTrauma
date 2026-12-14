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
        if (p.gameplayCamera == null) return;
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
        helmet.PlayOneShot(clip,.088f);
    }

    public void Sound(PlayerControllerB? p, bool down)
    {
        float recovery=p==null?0:Plugin.StateFor(p)?.Life.Recovery??0;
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
        if(!down) return;
        ClearFilters();
        lowPass=listener.gameObject.AddComponent<AudioLowPassFilter>();
        if(lowPass!=null)
        {
            lowPass.cutoffFrequency=480f;
            lowPass.lowpassResonanceQ=1f;
        }
        echo=listener.gameObject.AddComponent<AudioEchoFilter>();
        if(echo!=null)
        {
            echo.delay=170f;
            echo.decayRatio=.18f;
            echo.wetMix=.045f;
            echo.dryMix=.29f;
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
        if(impact!=null) Object.Destroy(impact);
        helmet=null; impact=null;
        for(int i=0;i<breaths.Length;i++)
        {
            if(breaths[i]!=null) Object.Destroy(breaths[i]);
            breaths[i]=null;
        }
    }
}
