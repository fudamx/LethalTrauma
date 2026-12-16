using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LethalTrauma;

// Separate rigid sections follow the animated joint chain. Never reparent the rig.
internal sealed class ProstheticView
{
    internal static Transform? Bone(SkinnedMeshRenderer skin,int index,int segment)
    {
        if(skin.rootBone==null) return null;
        string side=(index&1)==0?".L":".R";
        if(index>=2 && segment<2)
        {
            var arm=Find(skin.rootBone,"arm"+side+(segment==0?"_upper":"_lower"));
            if(arm!=null) return arm;
        }
        string name=(index<2?segment==0?"thigh":segment==1?"shin":"foot":
            segment==0?"upper_arm":segment==1?"forearm":"hand")+side;
        return Find(skin.rootBone,name);
    }
    static Transform? Find(Transform parent,string name)
    {
        if(parent.name==name) return parent;
        for(int i=0;i<parent.childCount;i++)
        {
            var found=Find(parent.GetChild(i),name);
            if(found!=null) return found;
        }
        return null;
    }

    sealed class Assembly
    {
        internal readonly List<GameObject> sections=new();
        internal byte status;
        internal bool first,seen,sleeves;
        internal SkinnedMeshRenderer? skin,arms;
        internal void Remove()
        {
            foreach(var part in sections) if(part!=null) {part.SetActive(false); Object.Destroy(part);}
        }
    }
    readonly Dictionary<PlayerControllerB,Assembly> active=new();
    readonly List<PlayerControllerB> stale=new();
    internal void Begin(){foreach(var a in active.Values) a.seen=false;}
    internal void End()
    {
        stale.Clear();
        foreach(var pair in active) if(!pair.Value.seen) { pair.Value.Remove(); stale.Add(pair.Key); }
        foreach(var p in stale) active.Remove(p);
    }

    internal void Show(PlayerControllerB player,byte status,bool first)
    {
        var skin=player.thisPlayerModel;
        var arms=player.thisPlayerModelArms;
        if(skin==null || skin.rootBone==null) return;
        // The idle arms-only rig sits behind the eye. Use the full body until
        // the first-person animator actually raises the hands to hold an item.
        bool sleeves=first && player.isHoldingObject && arms!=null;
        if(active.TryGetValue(player,out var prior))
        {
            if(prior.status==status && prior.first==first && prior.sleeves==sleeves && prior.skin==skin && prior.arms==arms)
            { prior.seen=true; return; }
            prior.Remove();
        }
        var a=active[player]=new Assembly{status=status,first=first,sleeves=sleeves,seen=true,skin=skin,arms=arms};
        for(int i=0;i<4;i++)
        {
            int type=TraumaState.Socket(status,i);
            if(type!=1 && type!=2) continue;
            bool arm=i>=2;
            var model=sleeves && arm && arms!=null && Bone(arms,i,0)!=null?arms:skin;
            int layer=player.IsOwner && arms!=null?arms.gameObject.layer:skin.gameObject.layer;
            if(player.IsOwner && player.gameplayCamera!=null && (player.gameplayCamera.cullingMask&(1<<layer))==0)
                layer=0;
            for(int j=0;j<3;j++)
            {
                var joint=Bone(model,i,j);
                if(joint==null) continue;
                var next=j==2?null:Bone(model,i,j+1);
                var part=new GameObject("LT "+(Prosthesis)type+" "+joint.name);
                a.sections.Add(part);
                var t=part.transform;
                t.SetParent(joint,false);
                var axis=next==null?Vector3.up:joint.InverseTransformPoint(next.position);
                if(axis.sqrMagnitude<.00001f) axis=Vector3.up;
                t.localRotation=Quaternion.FromToRotation(Vector3.up,axis);
                float unit=Mathf.Max(.001f,Mathf.Abs(t.lossyScale.y));
                float length=next!=null?axis.magnitude:(arm?.16f:.24f)/unit;
                float r=(arm?.048f:.073f)/unit;
                Build(part,length,r,j,arm,type==2);
                foreach(var renderer in part.GetComponentsInChildren<MeshRenderer>(true))
                {
                    renderer.gameObject.layer=layer;
                    if(first) renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
        }
    }

    static void Build(GameObject root,float h,float r,int segment,bool arm,bool hydraulic)
    {
        const int steel=0x9CAAB5,carbon=0x202734;
        int shell=hydraulic?0xE2E9ED:0x5D605E, trim=hydraulic?0x29C9E1:0xDE842A;
        void Rod(float x,float y,float radius,float height,int color)=>
            World.Part(root,PrimitiveType.Cylinder,new Vector3(x*r,y*h,0),new Vector3(radius*r*2,height*h*.5f,radius*r*2),color);
        void Plate(float x,float y,float z,float width,float height,float depth,int color)=>
            World.Part(root,PrimitiveType.Cube,new Vector3(x*r,y*h,z*r),new Vector3(width*r,height*h,depth*r),color);
        World.Part(root,PrimitiveType.Sphere,Vector3.zero,Vector3.one*r*1.72f,carbon);
        if(segment==2)
        {
            Plate(0,.32f,0,1.9f,.65f,arm?1:1.55f,shell);
            Plate(0,.32f,-.5f,1.96f,.55f,.34f,trim);
            if(arm)
            {
                for(int i=0;i<4;i++) Plate((i-1.5f)*.46f,.79f,0,.36f,.42f,.65f,steel);
                Plate(-1,.47f,.4f,.55f,.36f,.6f,carbon);
            }
            else Plate(0,.55f,.68f,2,.98f,.54f,carbon);
            return;
        }
        Rod(0,.5f,.44f,1,steel);
        Rod(0,.18f,1.08f,.32f,shell);
        Rod(0,.31f,1.1f,.065f,trim);
        Rod(0,.91f,.92f,.12f,carbon);
        for(int s=-1;s<=1;s+=2)
        {
            if(hydraulic)
            {
                Rod(s*.64f,.59f,.22f,.62f,steel);
                Rod(s*.64f,.48f,.33f,.34f,carbon);
                Rod(s*.64f,.65f,.34f,.045f,trim);
            }
            else Plate(s*.72f,.59f,0,.28f,.61f,.62f,shell);
        }
        if(hydraulic) Plate(0,.52f,-.5f,.46f,.35f,.2f,trim);
    }
}