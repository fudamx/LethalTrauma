using UnityEngine;

namespace LethalTrauma;

internal sealed partial class FieldSession
{
    partial void MountGauge(Packet p)
    {
        var model=World.Model(p.Arg);
        if(model==null || model.GetComponent<PressureGauge>()!=null) return;
        model.AddComponent<PressureGauge>().Build(this,p.Peer);
    }
}

internal sealed class PressureGauge : MonoBehaviour
{
    FieldSession session=null!;
    ulong id;
    Transform dial=null!, needle=null!;

    internal void Build(FieldSession link,ulong tank)
    {
        session=link;
        id=tank;
        dial=new GameObject("LT regulator").transform;
        dial.SetParent(transform,false);
        dial.localPosition=Vector3.up*.116f;
        Transform Part(PrimitiveType shape,Vector3 position,Vector3 size,int color)
        {
            World.Part(dial.gameObject,shape,position,size,color);
            return dial.GetChild(dial.childCount-1);
        }
        var face=Quaternion.Euler(90,0,0);
        Part(PrimitiveType.Cylinder,Vector3.back*.071f,new Vector3(.113f,.014f,.113f),0x293133).localRotation=face;
        Part(PrimitiveType.Cylinder,Vector3.back*.085f,new Vector3(.099f,.002f,.099f),0xFAF2CF).localRotation=face;
        for(int i=0;i<=20;i++)
        {
            var angle=Quaternion.Euler(0,0,125-i*12.5f);
            var position=angle*Vector3.up*.041f+Vector3.back*.088f;
            Part(PrimitiveType.Cube,position,new Vector3(.006f,i%5==0?.014f:.009f,.001f),
                i<3?0xD91F13:i<6?0xE2830B:0x16784C).localRotation=angle;
        }
        needle=new GameObject("LT pressure needle").transform;
        needle.SetParent(dial,false);
        needle.localPosition=Vector3.back*.09f;
        var arm=Part(PrimitiveType.Cube,Vector3.zero,new Vector3(.004f,.043f,.002f),0x190F13);
        arm.SetParent(needle,false);
        arm.localPosition=Vector3.up*.016f;
        Part(PrimitiveType.Cylinder,Vector3.back*.092f,new Vector3(.014f,.002f,.014f),0x303234).localRotation=face;
    }

    void LateUpdate()
    {
        needle.localRotation=Quaternion.Euler(0,0,125-250*session.Pressure(id));
        // Swivel around the cylinder axis so either hand can read the dial.
        var cam=StartOfRound.Instance?.localPlayerController?.gameplayCamera;
        if(cam==null) return;
        var eye=transform.InverseTransformPoint(cam.transform.position);
        dial.localRotation=Quaternion.Euler(0,Mathf.Atan2(-eye.x,-eye.z)*Mathf.Rad2Deg,0);
    }
}
