using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object=UnityEngine.Object;

namespace LethalTrauma;
public sealed partial class Plugin
{
    internal float GlassLight=>atmosphere.GlassLight;
}
internal sealed class Atmosphere
{
    internal float GlassLight=>Mathf.InverseLerp(.035f,.7f,luminance);
    readonly EyeAdaptation eyes=new();
    Volume? volume;
    VolumeProfile? profile;
    ColorAdjustments? color;
    Vignette? tunnel;
    Bloom? bloom;
    MotionBlur? blur;
    float beat;
    RenderTexture? probe;
    readonly float[] samples=new float[48];
    bool pending;
    int generation;
    float luminance=.35f,next,adapt;
    readonly Dictionary<PlayerControllerB,(Vector3 position,float distance)> tracks=new();
    ChromaticAberration? aberration;
    readonly FrameWindow frames=new();
    float nextDiagnostic;
    internal string Performance=>frames.Summary;
    internal bool Diagnostic;
    internal string Status="LT 0.28.9 | Waiting for player";
    readonly Dictionary<int,AudioClip> sounds=new();
    AudioSource? heartbeat;
    float nextBeat,scan,threat;
    bool alone;
    AudioClip Sound(int id)
    {
        if(sounds.TryGetValue(id,out var clip)) return clip;
        var samples=id==4?BreathSound.Make(0):BreathSound.Foley(id);
        clip=AudioClip.Create("LT foley "+id,samples.Length,1,BreathSound.Rate,false);
        clip.SetData(samples,0);
        return sounds[id]=clip;
    }
    internal void NearbyBreath(PlayerControllerB p)
    {
        var go=new GameObject("LT nearby breath");
        go.transform.SetParent(p.transform,false);
        go.transform.localPosition=Vector3.up*1.45f;
        var source=go.AddComponent<AudioSource>();
        source.clip=Sound(4); source.volume=.055f; source.dopplerLevel=0; source.spatialBlend=1; source.maxDistance=4;
        source.rolloffMode=AudioRolloffMode.Linear;
        source.Play();Object.Destroy(go,1.3f);
    }
    void Sample(Camera cam)
    {
        if(pending || Time.unscaledTime<next) return;
        next=Time.unscaledTime+.1f;
        if(cam.targetTexture==null || !SystemInfo.supportsAsyncGPUReadback)
        {
            LightProbes.GetInterpolatedProbe(cam.transform.position,null,out var sh);
            luminance=eyes.Sample(Mathf.Clamp01((sh[0,0]+sh[1,0]+sh[2,0])*.25f));
            return;
        }
        if(probe==null) probe=new RenderTexture(12,8,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
        var previous=RenderTexture.active;
        try {Graphics.Blit(cam.targetTexture,probe);}
        finally {RenderTexture.active=previous;}
        int token=generation;

        pending=true;
        AsyncGPUReadback.Request(probe,0,TextureFormat.RGBA32,request=>
        {
            if(token!=generation) return;
            pending=false;
            if(request.hasError) return;
            var pixels=request.GetData<Color32>();
            if(pixels.Length!=96) return;
            int index=0;
            for(int y=1;y<7;y++) for(int x=2;x<10;x++)
            {
                var c=pixels[y*12+x];
                float l=(.2126f*c.r+.7152f*c.g+.0722f*c.b)/255f;
                samples[index++]=l;
            }
            luminance=eyes.Sample(EyeAdaptation.Meter(samples));
        });
    }

    internal void Update(PlayerControllerB player,TraumaState body)
    {
        var life=body.Life;
        var cam=player.gameplayCamera;
        if(cam==null) return;
        if(!life.Down && !life.EyesClosed) Sample(cam);
        float bright=Mathf.InverseLerp(.48f,.9f,luminance);
        bool moving=player.moveInputVector.sqrMagnitude>.01f && !life.Down;
        bool sprint=player.isSprinting && body.CanRun && moving;
        float effort=moving?((sprint?0:body.Crawling?24:11)+Mathf.Clamp((player.carryWeight-1)*21,0,24)):0;
        float injury=((body.Regional&Report.Concussion)!=0?14f:0)+body.FeltPain*15+body.Shock*32+body.Bleeding*6+life.Missing*4+Mathf.Clamp((60-player.health)*.25f,0,15);
        if(Time.time>=scan)
        {
            scan=Time.time+.35f; alone=true; threat=0;
            foreach(var mate in StartOfRound.Instance.allPlayerScripts)
                if(mate!=null && mate!=player && mate.isPlayerControlled && !mate.isPlayerDead &&
                    (mate.transform.position-player.transform.position).sqrMagnitude<100) {alone=false;break;}
            var enemies=RoundManager.Instance?.SpawnedEnemies;
            if(enemies!=null) foreach(var enemy in enemies)
                if(enemy!=null && !enemy.isEnemyDead && enemy.isOutside!=player.isInsideFactory)
                    threat=Mathf.Max(threat,Mathf.InverseLerp(13,2,Vector3.Distance(player.transform.position,enemy.transform.position)));
        }
        bool safe=player.isInHangarShipRoom || StartOfRound.Instance.inShipPhase;
        float pressure=life.Surroundings(Time.deltaTime,safe?0:Mathf.InverseLerp(.25f,.025f,luminance),
            safe?0:threat,!safe && alone,body.FeltPain);
        life.Stress(Time.deltaTime,Mathf.Max(StartOfRound.Instance.fearLevel,pressure),bright,sprint,effort,injury);
        float gain=Mathf.Max(BreathSound.BeatVolume(life.Pulse,Plugin.BeatGain),
            (.26f*life.ShockFade+.44f*life.Panic)*Plugin.BeatGain);
        beat=Mathf.Max(0,beat-Time.deltaTime*life.Pulse/16);
        if(heartbeat!=null && heartbeat.gameObject!=cam.gameObject)
        {
            heartbeat.Stop();
            Object.Destroy(heartbeat);
            heartbeat=null;
        }
        if(life.Down || (gain<=0 && life.Distress<=0))
        {
            if(heartbeat!=null && heartbeat.isPlaying) heartbeat.Stop();
        }
        else if(Time.time>=nextBeat)
        {
            beat=1;
            nextBeat=Time.time+60/life.Pulse;
            if(heartbeat==null)
            {
                heartbeat=cam.gameObject.AddComponent<AudioSource>();
                heartbeat.playOnAwake=false;
                heartbeat.spatialBlend=0;
                heartbeat.dopplerLevel=0;
                heartbeat.reverbZoneMix=0;
            }
            if(gain>0) heartbeat.PlayOneShot(Sound(-1),gain);
        }
        eyes.Update(life.EyesClosed && !life.Down?0:Time.deltaTime,luminance,!player.isUnderwater && !life.Down && !body.Terminal,Plugin.GlareScale);
        adapt=eyes.EV;
        float fade=life.Down?0:life.Distress;
        float narrow=life.Down?0:life.Tunnel(beat);
        if(volume==null && (Mathf.Abs(adapt)>.001f || body.Sight>0 || narrow>0 || fade>0))
        {
            var obj=new GameObject("LT outdoor adaptation");
            var hd=cam.GetComponent<HDAdditionalCameraData>();
            if(hd!=null)
            {
                int mask=hd.volumeLayerMask.value;
                for(int i=0;i<32;i++) if((mask&(1<<i))!=0){obj.layer=i;break;}
            }
            volume=obj.AddComponent<Volume>();
            volume.isGlobal=true;volume.priority=1000;
            profile=ScriptableObject.CreateInstance<VolumeProfile>();
            color=profile.Add<ColorAdjustments>(false);
            aberration=profile.Add<ChromaticAberration>(false);
            tunnel=profile.Add<Vignette>(false);
            bloom=profile.Add<Bloom>(false);
            blur=profile.Add<MotionBlur>(false);
            volume.sharedProfile=profile;
        }
        if(volume!=null && color!=null)
        {
            // Fade the override itself, including when returning to the game's grade.
            color.postExposure.Override(adapt<0?-.42f:1.48f);
            float normal=Mathf.Clamp01(adapt/(adapt<0?-.42f:1.48f));
            float visual=life.Down?0:body.Sight;
            volume.weight=Mathf.Max(Mathf.Max(normal,visual),Mathf.Max(fade,narrow));
            float weight=Mathf.Max(.001f,volume.weight);
            float strength=fade/weight;
            color.saturation.Override(-90*strength);
            color.contrast.Override(-32*strength);
            color.colorFilter.Override(Color.Lerp(Color.white,new Color(.68f,.83f,1),life.ShockFade/weight));
            color.saturation.overrideState=color.contrast.overrideState=color.colorFilter.overrideState=fade>0;
            if(tunnel!=null)
            {
                tunnel.active=narrow>0;
                tunnel.intensity.Override(.94f*narrow/weight);
                tunnel.smoothness.Override(.83f);
            }
            if(bloom!=null && blur!=null)
            {
                bloom.active=blur.active=fade>0 && Plugin.GlareScale>0;
                bloom.intensity.Override(.42f*strength*Plugin.GlareScale);
                blur.intensity.Override(.35f*strength*Plugin.GlareScale);
            }
            if(aberration!=null)
            {
                aberration.active=visual>0;
                if(visual>0) aberration.intensity.Override(.52f*visual/volume.weight);
            }
            if(volume.weight>normal) color.postExposure.Override(adapt/weight);
        }
    }

    void Crawl(PlayerControllerB p)
    {
        var pos=p.transform.localPosition;
        if(!tracks.TryGetValue(p,out var state)) state=(pos,0);
        float step=Vector3.ProjectOnPlane(pos-state.position,Vector3.up).magnitude;
        float d=step>.85f?0:state.distance+step;
        tracks[p]=(pos,d>=.43f?0:d);
        if(d<.43f) return;
        var round=StartOfRound.Instance;
        var surfaces=round.footstepSurfaces;
        if(surfaces==null || surfaces.Length==0) return;
        int idx=Mathf.Clamp(p.currentFootstepSurfaceIndex,0,surfaces.Length-1);
        if(Physics.Raycast(p.transform.position+Vector3.up*.38f,Vector3.down,out var hit,1.35f,
            round.collidersAndRoomMaskAndDefault,QueryTriggerInteraction.Ignore))
            for(int i=0;i<surfaces.Length;i++)
                if(surfaces[i]!=null && surfaces[i].surfaceTag==hit.collider.tag){idx=i;break;}
        string tag=surfaces[idx]?.surfaceTag?.ToLowerInvariant()??"";
        int type=tag.Contains("metal")?2:tag.Contains("grass") || tag.Contains("snow")?0:
            tag.Contains("gravel") || tag.Contains("rock")?3:1;
        var clip=Sound(type);
        var go=new GameObject("LT fabric drag");
        go.transform.position=p.transform.position+Vector3.up*.18f;
        var audio=go.AddComponent<AudioSource>();
        audio.spatialBlend=1;audio.minDistance=1.2f;audio.maxDistance=8;
        audio.pitch=Random.Range(.91f,1.08f);audio.volume=.28f;
        go.AddComponent<AudioLowPassFilter>().cutoffFrequency=2450;
        audio.clip=clip; audio.Play();
        Object.Destroy(go,clip.length/audio.pitch+.1f);
    }

    internal void After(PlayerControllerB? owner,TraumaState body,FieldSession field)
    {
        if(owner==null) return;
        if(Diagnostic)
        {
            if(frames.Add(Time.unscaledDeltaTime)) Debug.Log($"[LT frame] {Performance} | {Status}");
        }
        else frames.Reset();
        if(Diagnostic && Time.unscaledTime>=nextDiagnostic)
        {
            nextDiagnostic=Time.unscaledTime+.25f;
            Status=$"LT 0.28.9 | {Native.BodyStatus} | glass {Visor.GlassStatus} | fog {body.Life.Fog:P0} | blood {Plugin.Instance?.trails.glass:P0}";
        }
        foreach(var p in StartOfRound.Instance.allPlayerScripts)
        {
            if(p==null) continue;
            var flags=p==owner?body.State():field.Read(p.actualClientId);
            if(p.isPlayerControlled && !p.isPlayerDead && (flags&(Report.LostLegs|Report.Prone))!=0 &&
               (flags&(Report.Down|Report.Head))==0 && !field.Passenger(p.actualClientId,out _)) Crawl(p);
            else tracks.Remove(p);
        }
    }
    internal void Clear()
    {
        eyes.Update(0,0,false);generation++;pending=false;adapt=next=0;luminance=.35f;
        if(volume!=null) Object.Destroy(volume.gameObject);
        if(aberration!=null) Object.Destroy(aberration);
        aberration=null;
        if(tunnel!=null) Object.Destroy(tunnel);
        if(bloom!=null) Object.Destroy(bloom);
        if(blur!=null) Object.Destroy(blur);
        if(color!=null) Object.Destroy(color);
        if(profile!=null) Object.Destroy(profile);
        if(probe!=null) Object.Destroy(probe);
        Diagnostic=false;frames.Reset();nextDiagnostic=0;
        foreach(var clip in sounds.Values) if(clip!=null) Object.Destroy(clip);
        if(heartbeat!=null) { heartbeat.Stop(); Object.Destroy(heartbeat); heartbeat=null; }
        sounds.Clear();scan=nextBeat=threat=0;
        tracks.Clear();volume=null;profile=null;probe=null;color=null;
    }
}
