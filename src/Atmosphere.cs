using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object=UnityEngine.Object;

namespace LethalTrauma;
public sealed partial class Plugin
{
    internal Atmosphere Psychology=>atmosphere;
    internal float GlassLight=>atmosphere.GlassLight;
}
// HDRP 12 has manual focus ranges but no Gaussian DepthOfField mode.
// Blur only the gameplay scene before post-processing and HUD composition.
[System.Serializable]
internal sealed class FaintBlur : CustomPass
{
    internal Camera? View;
    internal float Strength;
    RTHandle? scratch;

    protected override void Execute(CustomPassContext ctx)
    {
        if(Strength<=.01f || ctx.hdCamera.camera!=View || ctx.cameraColorBuffer.rt==null ||
            ctx.cameraColorBuffer.rt.antiAliasing>1) return;
        scratch??=RTHandles.Alloc(Vector2.one,colorFormat:ctx.cameraColorBuffer.rt.graphicsFormat,
            filterMode:FilterMode.Bilinear,name:"LT defocus");
        CustomPassUtils.GaussianBlur(ctx,ctx.cameraColorBuffer,ctx.cameraColorBuffer,scratch,
            sampleCount:9,radius:5*Strength,downSample:false);
    }

    protected override void Cleanup()
    {
        scratch?.Release();
        scratch=null;
    }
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
    DepthOfField? focus;
    FaintBlur? gaussian;
    float narrow,defocus,exposureSpeed;
    internal static bool Torch(PlayerControllerB player)=>
        (player.currentlyHeldObjectServer is FlashlightItem held && held.isBeingUsed) ||
        (player.pocketedFlashlight is FlashlightItem pocket && pocket.isBeingUsed);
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
    internal string Status="LT 0.42.0 | Waiting for player";
    readonly Dictionary<int,AudioClip> sounds=new();
    AudioSource? heartbeat;
    readonly HashSet<PlayerControllerB> visible=new(), mourned=new();
    float nextBeat,scan,threat,noiseDue;

    internal void Noise(Vector3 source,float range,float volume,int repeat)
    {
        var p=StartOfRound.Instance?.localPlayerController;
        if(p==null || !p.isPlayerControlled || p.isPlayerDead || repeat>0 || volume<.75f ||
           range<=0 || Time.time<noiseDue) return;
        float proximity=Mathf.Clamp01(1-Vector3.Distance(source,p.transform.position)/range);
        if(proximity<=0) return;
        noiseDue=Time.time+1.6f;
        Plugin.Instance?.Body.Life.Fright(.3f*proximity*Mathf.Clamp01(volume));
    }

    void Scan(PlayerControllerB player,Vitals life)
    {
        scan=Time.time+.2f;
        alone=true;
        threat=0;
        var origin=player.transform.position;
        foreach(var mate in StartOfRound.Instance.allPlayerScripts)
        {
            if(mate==null || mate==player) continue;
            if(mate.isPlayerDead)
            {
                bool witnessed=visible.Remove(mate);
                if(mourned.Contains(mate) || life.EyesClosed || life.Down) continue;
                var corpse=mate.deadBody;
                if(!witnessed && (corpse==null || !player.HasLineOfSightToPosition(corpse.transform.position,55,15))) continue;
                mourned.Add(mate);
                life.Fright(witnessed?.55f:.34f);
                continue;
            }
            visible.Remove(mate);
            mourned.Remove(mate);
            if(!mate.isPlayerControlled || (mate.transform.position-origin).sqrMagnitude>225) continue;
            alone=false;
            if(!life.EyesClosed && !life.Down && player.HasLineOfSightToPosition(mate.transform.position+Vector3.up,55,16))
                visible.Add(mate);
        }
        var enemies=RoundManager.Instance?.SpawnedEnemies;
        if(enemies!=null) foreach(var enemy in enemies)
            if(enemy!=null && enemy.isActiveAndEnabled && !enemy.isEnemyDead && enemy.isOutside!=player.isInsideFactory)
                threat=Mathf.Max(threat,Mathf.InverseLerp(13,2,Vector3.Distance(origin,enemy.transform.position)));
    }
    bool alone;
    AudioClip Sound(int id)
    {
        if(sounds.TryGetValue(id,out var clip)) return clip;
        var samples=BreathSound.Foley(id);
        clip=AudioClip.Create("LT foley "+id,samples.Length,1,BreathSound.Rate,false);
        clip.SetData(samples,0);
        return sounds[id]=clip;
    }
    void Sample(Camera cam)
    {
        if(pending || Time.unscaledTime<next) return;
        next=Time.unscaledTime+1f/12;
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
        if(!life.EyesClosed && !body.Terminal && cam.enabled) Sample(cam);
        float bright=Mathf.InverseLerp(.48f,.9f,luminance);
        bool moving=player.moveInputVector.sqrMagnitude>.01f && !life.Down;
        bool sprint=player.isSprinting && body.CanRun && moving;
        float effort=moving?((sprint?0:body.Crawling?24:11)+Mathf.Clamp((player.carryWeight-1)*21,0,24)):0;
        float injury=((body.Regional&Report.Concussion)!=0?14f:0)+body.FeltPain*15+body.Shock*32+body.Bleeding*6+life.Missing*4+Mathf.Clamp((60-player.health)*.25f,0,15);
        if(Time.time>=scan) Scan(player,life);
        bool safe=player.isInHangarShipRoom || StartOfRound.Instance.inShipPhase;
        float insanity=player.insanityLevel/Mathf.Max(1,player.maxInsanityLevel);
        float pressure=life.Surroundings(Time.deltaTime,player.isInsideFactory?Mathf.InverseLerp(.25f,.025f,luminance):0,
            threat,alone,body.FeltPain,Mathf.Max(StartOfRound.Instance.fearLevel,insanity),safe);
        life.Irritant=RespiratoryRig.Irritant(player);
        life.Load=moving?Mathf.Clamp01((player.carryWeight-1)*.84f+(player.isExhausted?.8f:0)):0;
        life.Stress(Time.deltaTime,pressure,bright,sprint,effort,injury);
        float gain=Mathf.Max(BreathSound.BeatVolume(life.Pulse,Plugin.BeatGain),
            (.26f*life.ShockFade+.44f*life.Panic)*Plugin.BeatGain)+.3f*life.Tension*Plugin.BeatGain;
        if(life.Acute) gain=Mathf.Max(gain,.78f*Plugin.BeatGain);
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
                heartbeat.bypassListenerEffects=true;
                heartbeat.dopplerLevel=0;
                heartbeat.reverbZoneMix=0;
            }
            if(gain>0) heartbeat.PlayOneShot(Sound(-1),Mathf.Min(1,1.28f*gain));
        }
        eyes.Update(life.EyesClosed && !life.Down?0:Time.deltaTime,luminance,!life.Down && !body.Terminal,Plugin.GlareScale,Torch(player));
        if(eyes.Flash) life.Flash();
        adapt=Mathf.SmoothDamp(adapt,eyes.EV,ref exposureSpeed,.12f,2,Time.deltaTime);
        float darkness=life.Darkness;
        float bleach=life.Down || darkness>0?0:Mathf.Clamp01(life.Bleach+(life.Acute?.35f*bright:0))*Plugin.GlareScale;
        float fade=life.Down || life.Stimulated?0:life.Distress;
        float smooth=1-Mathf.Exp(-6*Time.deltaTime);
        narrow+=((life.Down?0:life.Critical?1:life.Acute?.90f:life.Stimulated?.05f:life.Stage==StressStage.Panic?.98f:Mathf.Max(life.Tunnel(beat),.58f*life.Strain))*Plugin.GlareScale-narrow)*smooth;
        defocus+=(Mathf.Max(life.Critical?.98f:life.Rebound?(life.Toxicity==2?.38f:.18f):0,Mathf.Max(life.Hypoxia,life.ShockFade))*Plugin.GlareScale-defocus)*smooth;
        if(narrow<.001f) narrow=0;
        if(volume==null && (darkness>0 || bleach>.001f || Mathf.Abs(adapt)>.001f || body.Sight>0 || narrow>0 || fade>0 || defocus>.002f))
        {
            var obj=new GameObject("LT Human Vision");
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
            focus=profile.Add<DepthOfField>(false);
            focus.focusMode.Override(DepthOfFieldMode.Manual);
            focus.nearFocusStart.Override(0);
            focus.nearFocusEnd.Override(.1f);
            volume.sharedProfile=profile;
            var passes=obj.AddComponent<CustomPassVolume>();
            passes.isGlobal=true;
            passes.injectionPoint=CustomPassInjectionPoint.BeforePostProcess;
            gaussian=new FaintBlur {name="LT pre-faint",enabled=false};
            passes.customPasses.Add(gaussian);
        }
        if(volume!=null && color!=null)
        {
            // Fade the override itself, including when returning to the game's grade.
            defocus=Mathf.Clamp01(defocus)*(1-darkness);
            float normal=Mathf.Clamp01(adapt/(adapt<0?-.42f:.9f));
            float visual=life.Down?0:body.Sight;
            volume.weight=Mathf.Max(Mathf.Max(normal,visual),Mathf.Max(defocus,Mathf.Max(fade,narrow)));
            volume.weight=Mathf.Clamp01(Mathf.Max(volume.weight,Mathf.Max(bleach,darkness)));
            float weight=Mathf.Max(.001f,volume.weight);
            float strength=fade/weight;
            color.saturation.Override(-90*strength);
            color.contrast.Override(-12*Mathf.Clamp01(strength));
            color.colorFilter.Override(Color.Lerp(Color.white,new Color(.68f,.83f,1),life.ShockFade/weight));
            color.saturation.overrideState=color.contrast.overrideState=color.colorFilter.overrideState=fade>0;
            if(gaussian!=null)
            {
                gaussian.View=cam;
                gaussian.Strength=defocus;
                gaussian.enabled=defocus>.01f;
            }
            if(focus!=null)
            {
                focus.active=defocus>.005f;
                focus.farFocusStart.Override(Mathf.Lerp(14,.24f,Mathf.Sqrt(defocus)));
                focus.farFocusEnd.Override(Mathf.Lerp(42,1.3f,Mathf.Sqrt(defocus)));
            }
            if(tunnel!=null)
            {
                tunnel.active=narrow>0 || darkness>0;
                tunnel.intensity.Override(.94f*Mathf.Max(narrow,darkness)/weight);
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
            if(normal>.0001f || bleach>.0001f || darkness>0)
                color.postExposure.Override(GlassRules.Exposure(adapt,bleach,darkness)/weight);
            else color.postExposure.overrideState=false;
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
        audio.pitch=Random.Range(.91f,1.08f);audio.volume=.28f*RespiratoryRig.StepGain(p);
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
            Status=$"LT 0.42.0 | {Native.BodyStatus} | stress {body.Life.StressLevel:F0}% {body.Life.Stage} | glass {Visor.GlassStatus} | fog {body.Life.Fog:P0} | blood {Plugin.Instance?.trails.glass:P0}";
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
        if(focus!=null) Object.Destroy(focus);
        gaussian=null;
        exposureSpeed=narrow=defocus=0;
        if(color!=null) Object.Destroy(color);
        if(profile!=null) Object.Destroy(profile);
        if(probe!=null) Object.Destroy(probe);
        Diagnostic=false;frames.Reset();nextDiagnostic=0;
        foreach(var clip in sounds.Values) if(clip!=null) Object.Destroy(clip);
        if(heartbeat!=null) { heartbeat.Stop(); Object.Destroy(heartbeat); heartbeat=null; }
        visible.Clear();mourned.Clear();noiseDue=0;
        sounds.Clear();scan=nextBeat=threat=0;
        tracks.Clear();volume=null;profile=null;probe=null;color=null;
    }
}

[HarmonyLib.HarmonyPatch(typeof(RoundManager),"PlayAudibleNoise")]
internal static class StressNoise
{
    static void Postfix(Vector3 __0,float __1,float __2,int __3)
        =>Plugin.Instance?.Psychology.Noise(__0,__1,__2,__3);
}
