using System;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace LethalTrauma;

public sealed partial class Plugin
{
    partial void ConfigureMotion()
    {
        ConfigureHelmet();
        HeadMotion.Gain=Config.Bind(Sections.Group("Comfort","CameraMotion"),"CameraMotion",1f,new ConfigDescription(
            "Movement, landing, dynamic field of view and helmet inertia. Zero disables them.",
            new AcceptableValueRange<float>(0,1))).Value;
    }

    // Last writer after third-person, rescue, crawling and first-person body offsets.
    internal void ClampView()
    {
        if(owner==null || !owner.IsOwner || !owner.isPlayerControlled || owner.isPlayerDead ||
            owner.gameplayCamera==null) return;
        var view=owner.gameplayCamera.transform;
        if(!Native.Third)
            HeadMotion.FrameView(owner,!owner.inTerminalMenu && !owner.inSpecialInteractAnimation &&
                !owner.isClimbingLadder && !owner.IsInspectingItem);
        var feet=owner.transform.position;
        var target=view.position;
        target.y=MotionRules.FloorHeight(target.y,feet.y);
        if(!Native.Third && !Body.OnCot && !Body.Carried && !Body.Terminal &&
           !owner.inVehicleAnimation && !owner.inSpecialInteractAnimation && StartOfRound.Instance!=null)
        {
            // Use the capsule axis at eye height, independent of animated chest bones.
            var controller=owner.thisController;
            float radius=Mathf.Max(0,MotionRules.CameraRadius(controller!=null?controller.radius:.12f)-.001f);
            var origin=new Vector3(feet.x,target.y,feet.z);
            var offset=Vector3.ClampMagnitude(target-origin,radius);
            if(!Body.Crawling && !Body.Life.Down && !owner.isClimbingLadder)
                offset=Vector3.ClampMagnitude(offset+owner.transform.forward*radius,radius);
            float distance=offset.magnitude;
            if(distance>.0001f)
            {
                var direction=offset/distance;
                if(Physics.SphereCast(origin,.12f,direction,out var hit,distance+.005f,
                    StartOfRound.Instance.collidersAndRoomMaskAndDefault,QueryTriggerInteraction.Ignore))
                    offset=direction*Mathf.Clamp(hit.distance-.005f,0,distance);
            }
            target=origin+offset;
        }
        HeadMotion.Commit(view,target);
        UpdateHelmet(owner);
    }

    partial void ClearMotion() { HeadMotion.Reset(); HelmetView.Close(); }

    // Remove offsets in reverse render order, before vanilla integrates FOV and look input.
    partial void RestoreMotion()=>HeadMotion.Restore();
    internal void BeforeLook()
    {
        if(!HeadMotion.Applied) return;
        Native.Restore();
        rig.Restore();
        RestoreMotion();
    }
}

[HarmonyPatch(typeof(PlayerControllerB))]
internal static class HeadMotion
{
    internal static float Gain=1;
    internal static bool External;
    static float scan, roll, rollSpeed, fov, zoomSpeed, vertical, bounceSpeed, compression,
        lastStep=-10, interval=.45f, side=1, bob, bobSpeed, stride, strideSpeed, fall;
    static bool grounded;
    static int frame=-1;
    static Camera? camera;
    static Vector3 position;
    static Quaternion rotation;
    static float baseFov;
    static Camera? projected;
    static Matrix4x4 adjusted;
    internal static void FrameView(PlayerControllerB player,bool motion)
    {
        var cam=player.gameplayCamera;
        if(!cam.enabled || cam.orthographic || cam.stereoEnabled || cam.usePhysicalProperties) return;
        var expected=Matrix4x4.Perspective(cam.fieldOfView,cam.aspect,cam.nearClipPlane,cam.farClipPlane);
        var actual=cam.projectionMatrix;
        for(int i=0;i<16;i++)
            if(!AuditRules.Stock(actual[i],expected[i])) return;
        var f=GlassRules.ViewFov(cam.fieldOfView,0);
        if(motion && Gain>0 && (cam.fieldOfView>71 || (cam.fieldOfView<66 && cam.fieldOfView>65.95f))) cam.fieldOfView=f;
        // The game stretches its 4:3 buffer to the entire display. Keep the
        // buffer and Camera.aspect intact. Only correct a stock perspective.
        if(cam.targetTexture!=null && Screen.width>0 && Screen.height>0)
        {
            var m=cam.projectionMatrix;
            float x=GlassRules.HorizontalProjection(m.m11,Screen.width,Screen.height);
            if(m.m00>0 && m.m11>0 && Mathf.Abs(m.m11/m.m00-cam.aspect)<.001f &&
                Mathf.Abs(m.m00-x)>.001f && m.m02==0 && m.m12==0)
            {
                m.m00=x;
                projected=cam;
                cam.projectionMatrix=adjusted=m;
            }
        }
        if(motion) Visor.FrameRim(player,cam);
    }
    static Transform? guarded;
    static Vector3 unguarded;
    internal static bool Applied=>camera!=null || guarded!=null;
    internal static void Commit(Transform view,Vector3 position)
    {
        guarded=view;
        unguarded=view.localPosition;
        view.position=position;
    }

    internal static void UndoGuard()
    {
        if(guarded!=null) guarded.localPosition=unguarded;
        guarded=null;
    }

    internal static void Restore()
    {
        if(projected!=null && projected.projectionMatrix.Equals(adjusted)) projected.ResetProjectionMatrix();
        projected=null;
        Visor.RestoreRim();
        if(camera==null) return;
        camera.transform.localPosition=position;
        if(!External)
        {
            camera.transform.localRotation=rotation;
            camera.fieldOfView=baseFov;
        }
        camera=null;
    }

    internal static void Reset()
    {
        Restore();
        frame=-1;
        lastStep=-10;
        scan=fall=roll=rollSpeed=fov=zoomSpeed=vertical=bounceSpeed=compression=bob=bobSpeed=stride=strideSpeed=0;
    }

    [HarmonyPrefix,HarmonyPatch("Update")]
    static void Before(PlayerControllerB __instance)
    {
        if(Plugin.StateFor(__instance) is not TraumaState state) return;
        Plugin.Instance!.BeforeLook();
        if(state.Life.Sealed && __instance.isUnderwater) StartOfRound.Instance.drowningTimer=1;
    }

    [HarmonyPostfix,HarmonyPatch("PlayFootstepSound")]
    static void Step(PlayerControllerB __instance)
    {
        if(Plugin.StateFor(__instance)==null || Time.time-lastStep<.14f) return;
        float elapsed=Time.time-lastStep;
        interval=elapsed<.85f?Mathf.Clamp(elapsed,.22f,.72f):__instance.isSprinting?.29f:.46f;
        side=-side;
        HelmetView.Step(side);
        var body=Plugin.StateFor(__instance);
        if(body!=null && !body.Crawling && !body.Immobile && TraumaState.MetalStep(body.Prosthetics,side<0))
            Plugin.Instance?.MetalFoot(__instance);
        lastStep=Time.time;
    }

    static bool Duplicate()
    {
        foreach(var entry in Chainloader.PluginInfos.Values)
        {
            string key=(entry.Metadata.GUID+entry.Metadata.Name).Replace(" ","").Replace("-","").Replace("_","").Replace(".","");
            if(key.IndexOf("cameraoverhaul",StringComparison.OrdinalIgnoreCase)>=0) return true;
        }
        return false;
    }

    internal static void Apply(PlayerControllerB p)
    {
        if(Plugin.StateFor(p) is not TraumaState body || !p.IsOwner || !p.isPlayerControlled ||
            Native.Third || p.inTerminalMenu || p.isClimbingLadder || p.IsInspectingItem || p.inSpecialInteractAnimation || body.Terminal || body.Life.Down ||
            p.gameplayCamera==null || frame==Time.frameCount || Time.deltaTime<=0) return;
        if(Time.unscaledTime>=scan) { External=Duplicate(); scan=Time.unscaledTime+2; }
        if(body.OnCot && MedicalCot.Available)
        {
            frame=Time.frameCount;
            camera=p.gameplayCamera;
            position=camera.transform.localPosition;
            rotation=camera.transform.localRotation;
            baseFov=camera.fieldOfView;
            camera.transform.position=MedicalCot.Frame.TransformPoint(new Vector3(-.885f,.76f,0));
            return;
        }
        if(Gain<=0) return;
        if(frame!=Time.frameCount-1 || frame<0) { Reset(); grounded=p.thisController.isGrounded; }
        frame=Time.frameCount;
        var velocity=p.transform.InverseTransformDirection(p.thisController.velocity);
        Advance(Mathf.Min(Time.deltaTime,.06f),velocity,p.thisController.isGrounded,
            p.isSprinting,body.Crawling?.14f:1-.65f*Mathf.Abs(MotionRules.Limp(body.State(),body.Prosthetics)));
        camera=p.gameplayCamera;
        position=camera.transform.localPosition;
        rotation=camera.transform.localRotation;
        baseFov=camera.fieldOfView;
        camera.transform.localPosition=position+Vector3.up*(((External?0:bob)+vertical)*Gain);
        if(External) return;
        camera.transform.localRotation=rotation*Quaternion.Euler(0,0,Mathf.Clamp(roll+stride,-2.5f,2.5f)*Gain);
        camera.fieldOfView=baseFov<66?baseFov:GlassRules.ViewFov(baseFov,fov*Gain);
    }

    internal static void Advance(float dt,Vector3 velocity,bool contact,bool sprint,float mobility)
    {
        float bank=-2.25f*Mathf.Clamp(velocity.x/3,-1,1);
        roll=Mathf.SmoothDamp(roll,contact?bank:0,ref rollSpeed,.115f,35,dt);
        float zoom=sprint?3*Mathf.Clamp01(velocity.z/4):0;
        fov=Mathf.SmoothDamp(fov,zoom,ref zoomSpeed,.25f,40,dt);
        if(!contact) fall=Mathf.Max(fall,-velocity.y);
        else
        {
            if(!grounded) compression=-Mathf.InverseLerp(1.5f,14,fall)*.083f;
            fall=0;
        }
        grounded=contact;
        vertical=Mathf.SmoothDamp(vertical,compression,ref bounceSpeed,.079f,3,dt);
        compression*=Mathf.Exp(-11*dt);
        float phase=Mathf.Clamp01((Time.time-lastStep)/interval)*Mathf.PI;
        float wave=contact?Mathf.Sin(phase)*mobility*(sprint?1:.66f):0;
        bob=Mathf.SmoothDamp(bob,.022f*wave*wave,ref bobSpeed,.055f,1,dt);
        stride=Mathf.SmoothDamp(stride,.48f*wave*side,ref strideSpeed,.065f,12,dt);
    }
}
