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
        AudioSource.PlayClipAtPoint(clip,p.gameplayCamera.transform.position,.23f);
    }

    public void Sound(PlayerControllerB? p, bool down)
    {
        if (!down || p == null) { ClearFilters(); return; }
        var listener = p.activeAudioListener;
        if (listener == null || !listener.isActiveAndEnabled) listener = StartOfRound.Instance.audioListener;
        if (listener == null) return;
        if (echo != null && echo.gameObject == listener.gameObject) return;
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
        for(int i=0;i<breaths.Length;i++)
        {
            if(breaths[i]!=null) Object.Destroy(breaths[i]);
            breaths[i]=null;
        }
    }
}
