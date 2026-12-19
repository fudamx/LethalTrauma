using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using BepInEx.Configuration;
using GameNetcodeStuff;

namespace LethalTrauma;

public sealed partial class Plugin
{
    ConfigEntry<bool> immersive=null!, inertia=null!, handLag=null!;
    ConfigEntry<float> optics=null!;
    void ConfigureHelmet()
    {
        immersive=Config.Bind(Sections.Hud,"HelmetCamImmersive",true,"Eye-level helmet optics and movement.");
        inertia=Config.Bind(Sections.Hud,"HelmetCameraInertia",true,"Spring movement of the visor and step impulses.");
        handLag=Config.Bind(Sections.Hud,"DecoupledFlashlightSway",true,"Let the visible hand and light follow turns.");
        optics=Config.Bind(Sections.Hud,"VisorOpticsIntensity",1f,new ConfigDescription("Lens curvature, dark grain and brief light adaptation. Zero disables optics.",new AcceptableValueRange<float>(0,1)));
    }

    void UpdateHelmet(PlayerControllerB p)
    {
        bool active=immersive.Value && !Native.Third && !p.isPlayerDead && !p.inTerminalMenu &&
            !p.isClimbingLadder && !p.inSpecialInteractAnimation && !p.IsInspectingItem &&
            !p.inVehicleAnimation && !Body.OnCot && !Body.Terminal && !Body.Life.Down && !grid.Open && !showPanel;
        HelmetView.Tick(p,active,inertia.Value,handLag.Value,optics.Value);
    }
}

internal static class HelmetView
{
    static Camera? camera;
    static Volume? volume;
    static VolumeProfile? profile;
    static LensDistortion lens=null!;
    static FilmGrain grain=null!;
    static ColorAdjustments color=null!;
    static Quaternion last;
    static Vector3 lag,velocity;
    static float impulse,exposure,due,previous;
    static bool grounded;
    static int hp;
    static Transform? hand,item,beam;
    static Quaternion rotation;
    static Vector3 shift;
    static bool applied;
    static readonly Pose[] saved=new Pose[3];
    internal static Vector3 Shell {get;private set;}
    internal static bool Blocked {get;private set;}

    internal static void Step(float side) => impulse=side*.45f;

    internal static void Tick(PlayerControllerB p,bool active,bool inertia,bool sway,float strength)
    {
        Restore();
        Blocked=p.inTerminalMenu || p.isClimbingLadder || p.inSpecialInteractAnimation || p.IsInspectingItem;
        if(!active || camera!=p.gameplayCamera)
        {
            if(camera is not null) Close();
            if(!active) return;
        }
        var cam=p.gameplayCamera;
        if(cam==null) return;
        var view=cam.transform;
        if(camera==null)
        {
            camera=cam;
            last=view.rotation;
            hp=p.health;
            grounded=p.thisController.isGrounded;
            RenderPipelineManager.beginCameraRendering+=Begin;
            RenderPipelineManager.endCameraRendering+=End;
        }
        float dt=Mathf.Clamp(Time.deltaTime,.001f,.05f);
        var delta=(Quaternion.Inverse(view.rotation)*last).eulerAngles;
        last=view.rotation;
        var turn=new Vector3(Mathf.DeltaAngle(0,delta.x),Mathf.DeltaAngle(0,delta.y),0);
        bool contact=p.thisController.isGrounded;
        if(hp>p.health) impulse=1.1f;
        else if(grounded!=contact) impulse=contact?.8f:-.4f;
        grounded=contact;
        hp=p.health;
        impulse*=Mathf.Exp(-13*dt);
        var target=Vector3.ClampMagnitude(turn*(.026f/dt),6);
        lag=Vector3.SmoothDamp(lag,target,ref velocity,.082f,160,dt);
        var jolt=new Vector3(Mathf.Abs(impulse),0,impulse)*HeadMotion.Gain;
        Shell=inertia?lag*(.11f*HeadMotion.Gain)+jolt:Vector3.zero;
        var held=p.currentlyHeldObjectServer;
        if(sway && held && p.isHoldingObject && !p.isGrabbingObjectAnimation)
        {
            hand=p.localItemHolder.parent;
            item=held.transform;
            beam=held is FlashlightItem f && f.flashlightBulb?f.flashlightBulb.transform:null;
            rotation=view.rotation*Quaternion.Euler(lag+jolt*2)*Quaternion.Inverse(view.rotation);
            shift=view.TransformVector(new Vector3(lag.y,-lag.x+impulse,0)*.002f);
        }
        else hand=item=beam=null;
        if(strength<=0) { if(volume) volume!.enabled=false; return; }
        if(!volume)
        {
            var go=new GameObject("LT visor optics");
            go.transform.SetParent(view,false);
            volume=go.AddComponent<Volume>();
            volume.isGlobal=true;
            volume.priority=12010;
            profile=ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile=profile;
            lens=profile.Add<LensDistortion>();
            grain=profile.Add<FilmGrain>();
            color=profile.Add<ColorAdjustments>();
            lens.intensity.Override(-.16f);
            lens.scale.Override(1.035f);
            grain.response.Override(.85f);
            previous=-1;
        }
        volume!.enabled=true;
        volume.weight=strength;
        if(Time.unscaledTime>=due)
        {
            due=Time.unscaledTime+.12f;
            LightProbes.GetInterpolatedProbe(view.position,null,out var sh);
            float light=Mathf.Clamp01((sh[0,0]+sh[1,0]+sh[2,0])*.25f);
            if(held is FlashlightItem flash && flash.flashlightBulb && flash.flashlightBulb.isActiveAndEnabled &&
               Physics.Raycast(flash.flashlightBulb.transform.position,flash.flashlightBulb.transform.forward,2.4f,
                   StartOfRound.Instance.collidersAndRoomMaskAndDefault,QueryTriggerInteraction.Ignore)) light=1;
            if(previous>=0 && light-previous>.2f) exposure=-.36f*(light-previous);
            previous=light;
            grain.intensity.Override(.085f*(1-light));
        }
        exposure=Mathf.MoveTowards(exposure,0,dt*.72f);
        color.postExposure.value=exposure;
        color.postExposure.overrideState=exposure!=0;
    }

    // Only the gameplay camera sees these offsets. Restore children after parents.
    static void Begin(ScriptableRenderContext context,Camera cam)
    {
        if(cam!=camera || applied || !item || !hand) return;
        Save(hand,0); Save(item,1); Save(beam,2);
        applied=true;
        var pivot=hand!.position;
        Move(hand,0,pivot); Move(item,1,pivot); Move(beam,2,pivot);
    }
    static void Save(Transform? t,int i)
    {
        if(t) saved[i]=new Pose(t!.position,t.rotation);
    }
    static void Move(Transform? t,int i,Vector3 pivot)
    {
        if(t) t!.SetPositionAndRotation(pivot+shift+rotation*(saved[i].position-pivot),rotation*saved[i].rotation);
    }
    static void End(ScriptableRenderContext context,Camera cam) { if(cam==camera) Restore(); }
    static void Restore()
    {
        if(!applied) return;
        applied=false;
        if(hand) hand!.SetPositionAndRotation(saved[0].position,saved[0].rotation);
        if(item) item!.SetPositionAndRotation(saved[1].position,saved[1].rotation);
        if(beam) beam!.SetPositionAndRotation(saved[2].position,saved[2].rotation);
    }
    internal static void Close()
    {
        Restore();
        RenderPipelineManager.beginCameraRendering-=Begin;
        RenderPipelineManager.endCameraRendering-=End;
        if(volume) { volume!.enabled=false; Object.Destroy(volume.gameObject); }
        if(profile) { foreach(var c in profile!.components) Object.Destroy(c); Object.Destroy(profile); }
        camera=null; volume=null; profile=null;
        hand=item=beam=null;
        Shell=lag=velocity=Vector3.zero;
        exposure=impulse=due=0;
    }
}
