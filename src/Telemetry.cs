using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace LethalTrauma;

public sealed partial class Plugin
{
    readonly RadarECG radar=new();
    AudioClip? injector;
    partial void UpdateResponse(PlayerControllerB p, FieldSession link)
    {
        var life=Body.Life;
        if(life.Acute || life.Rebound && (p.isSprinting || life.Toxicity==2))
        {
            float drain=life.Critical?.32f:life.Acute?.19f:life.Toxicity==2?.13f:.065f;
            p.sprintMeter=Mathf.Max(0,p.sprintMeter-Time.deltaTime*drain);
        }
    }
    partial void DrawTelemetry()
    {
        if(field!=null && StartOfRound.Instance!=null) radar.Update(StartOfRound.Instance,field);
        else radar.Clear();
    }
    partial void ClearTelemetry()
    {
        radar.Clear();
        if(injector!=null) Object.Destroy(injector);
        injector=null;
    }
    internal void Click(ulong id)
    {
        var p=World.Player(id);
        if(p==null || InhaleGain<=0) return;
        if(injector==null)
        {
            var samples=new float[BreathSound.Rate/3];
            var random=new System.Random(38);
            for(int i=0;i<samples.Length;i++)
            {
                float t=i/(float)BreathSound.Rate;
                float noise=(float)(random.NextDouble()*2-1);
                float hiss=t<.028f?0:.19f*Mathf.Exp(-11*(t-.028f));
                samples[i]=.6f*Mathf.Sin(11000*t)*Mathf.Exp(-160*t)+noise*(hiss+.36f*Mathf.Exp(-230*t));
            }
            injector=Clip("LT auto-injector",samples);
        }
        AudioSource.PlayClipAtPoint(injector,p.transform.position+Vector3.up*1.25f,.65f*InhaleGain);
    }
    static void ShockWave(Vector3 origin,bool lightning,float scale)
    {
        var mod=Instance;
        var p=mod?.owner;
        var round=StartOfRound.Instance;
        if(round==null || round.shipIsLeaving || mod==null || p==null || !p.isPlayerControlled ||
            p.isPlayerDead || p.gameplayCamera==null || !float.IsFinite(scale) ||
            lightning && (p.isInsideFactory || p.isInHangarShipRoom)) return;
        var cam=p.gameplayCamera.transform;
        var delta=origin-cam.position;
        if(!float.IsFinite(delta.sqrMagnitude) || delta.sqrMagnitude>(lightning?2304:400)) return;
        float facing=delta.sqrMagnitude<.01f?1:Vector3.Dot(cam.forward,delta.normalized);
        bool clear=!Physics.Linecast(cam.position,origin,round.collidersAndRoomMaskAndDefault,QueryTriggerInteraction.Ignore);
        mod.Body.Life.FlashTrauma(delta.magnitude,facing,clear,lightning,scale);
    }

    [HarmonyPatch(typeof(StunGrenadeItem),nameof(StunGrenadeItem.StunExplosion))]
    static class StunResponse
    {
        static void Postfix(Vector3 __0,float __2)=>ShockWave(__0,false,__2);
    }

    // LightningStrike can redirect or abort a bolt. Its last call receives the resolved hit.
    [HarmonyPatch(typeof(StormyWeather),"PlayThunderEffects")]
    static class StormResponse
    {
        static void Postfix(Vector3 __0)=>ShockWave(__0+Vector3.up*.45f,true,1);
    }
}

internal sealed partial class FieldSession
{
    partial void InjectSound(ulong actor)=>Plugin.Instance?.Click(actor);
}

internal sealed class RadarECG
{
    const int Width=256,Height=48;
    readonly Color32[] pixels=new Color32[Width*Height];
    RawImage? trace;
    TextMeshProUGUI? label;
    Texture2D? texture;
    AudioSource? speaker;
    AudioClip? tone;
    PlayerControllerB? previous;
    double beat;
    float last,due;
    TraceState state;
    int lastBpm=-1;
    void Build(ManualCameraRenderer screen,TMP_Text name)
    {
        var go=new GameObject("LT radar ECG",typeof(RectTransform),typeof(CanvasRenderer),typeof(RawImage));
        go.layer=name.gameObject.layer;
        go.transform.SetParent(name.transform.parent,false);
        trace=go.GetComponent<RawImage>();
        trace.raycastTarget=false;
        trace.rectTransform.sizeDelta=new Vector2(128,24);
        trace.rectTransform.localPosition=name.transform.localPosition+Vector3.right*123;
        texture=new Texture2D(Width,Height,TextureFormat.RGBA32,false){name="LT ECG",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
        trace.texture=texture;
        var text=new GameObject("Vitals",typeof(RectTransform),typeof(CanvasRenderer),typeof(TextMeshProUGUI));
        text.layer=go.layer;
        text.transform.SetParent(go.transform,false);
        label=text.GetComponent<TextMeshProUGUI>();
        label.font=name.font;
        label.fontSize=13;
        label.alignment=TextAlignmentOptions.Center;
        label.raycastTarget=false;
        label.rectTransform.sizeDelta=new Vector2(108,24);
        label.rectTransform.localPosition=Vector3.right*119;
        speaker=screen.gameObject.AddComponent<AudioSource>();
        speaker.playOnAwake=false;
        speaker.spatialBlend=1;
        speaker.dopplerLevel=0;
        speaker.minDistance=.5f;
        speaker.maxDistance=5;
        speaker.rolloffMode=AudioRolloffMode.Linear;
        speaker.loop=true;
        var samples=new float[12000];
        for(int i=0;i<samples.Length;i++) samples[i]=Mathf.Sin(2*Mathf.PI*880*i/samples.Length);
        tone=AudioClip.Create("LT telemetry",samples.Length,1,12000,false);
        tone.SetData(samples,0);
        speaker.clip=tone;
    }
    internal void Update(StartOfRound round,FieldSession link)
    {
        var screen=round.mapScreen;
        var name=round.mapScreenPlayerName;
        var target=screen==null?null:screen.targetedPlayer;
        if(screen==null || name==null || !name.gameObject.activeInHierarchy || target==null ||
            !target.isPlayerControlled && !target.isPlayerDead)
        {
            if(trace!=null) trace.gameObject.SetActive(false);
            if(speaker!=null && speaker.isPlaying) speaker.Stop();
            previous=null;
            return;
        }
        if(trace==null || trace.transform.parent!=name.transform.parent){Clear();Build(screen,name);}
        if(!trace!.gameObject.activeSelf) trace.gameObject.SetActive(true);
        var now=Time.time;
        bool changed=target!=previous;
        if(!changed && now<due) return;
        if(changed) {beat=0;last=now;lastBpm=-1;previous=target;}
        due=now+.04f;
        ulong id=target.actualClientId;
        int reading=link.Reading(id);
        var next=Cardiac.Classify(link.Read(id),reading,link.Stage(id),target.isPlayerDead);
        int bpm=reading&255;
        if(next!=state || bpm!=lastBpm)
        {
            label!.text=next switch {
                TraceState.Flat=>target.isPlayerDead?"--- DEAD":"--- DOWN",
                TraceState.NoSignal=>"NO SIGNAL",
                TraceState.Critical=>$"{bpm} CRIT",
                TraceState.Arrhythmia=>$"{bpm} OD",
                TraceState.Fast=>$"{bpm} HIGH",
                _=>$"{bpm} BPM"};
            lastBpm=bpm;state=next;
        }
        speaker!.volume=.055f*Plugin.BeatGain;
        if(state==TraceState.Flat && !speaker.isPlaying) speaker.Play();
        if(state!=TraceState.Flat && speaker.isPlaying) speaker.Stop();
        beat+=(now-last)*bpm/60.0;last=now;
        Color colour=state switch {
            TraceState.Normal=>new Color(.14f,1,.76f),
            TraceState.Fast=>new Color(1,.74f,.12f),
            TraceState.NoSignal=>Color.gray,
            _=>new Color(1,.17f,.12f)*(.88f+.12f*Mathf.Sin(now*5))};
        label!.color=colour;
        var bg=new Color32(4,18,21,222);
        for(int i=0;i<pixels.Length;i++) pixels[i]=bg;
        int old=0;
        for(int x=0;x<Width;x++)
        {
            float y=Cardiac.Wave(state,beat-(Width-1-x)*2.4*bpm/(60*Width));
            int row=Mathf.Clamp(17+Mathf.RoundToInt(24*y),2,Height-3);
            if(x==0) old=row;
            if(state!=TraceState.NoSignal)
                for(int j=Mathf.Min(row,old)-1;j<=Mathf.Max(row,old)+1;j++) pixels[j*Width+x]=colour;
            old=row;
        }
        texture!.SetPixels32(pixels);
        texture.Apply(false);
    }
    internal void Clear()
    {
        if(trace!=null) Object.Destroy(trace.gameObject);
        if(speaker!=null) {speaker.Stop();Object.Destroy(speaker);}
        if(texture!=null) Object.Destroy(texture);
        if(tone!=null) Object.Destroy(tone);
        previous=null;trace=null;speaker=null;texture=null;tone=null;
    }
}