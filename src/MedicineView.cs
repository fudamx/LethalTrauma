using System.Collections.Generic;
using GameNetcodeStuff;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace LethalTrauma;

public sealed partial class Plugin
{
    readonly Dictionary<PlayerControllerB,MedicineView> medicalViews=new();
    readonly List<PlayerControllerB> oldViews=new();

    partial void DrawMedicine(FieldSession session)
    {
        foreach(var p in StartOfRound.Instance.allPlayerScripts)
        {
            if(p==null || !p.isPlayerControlled || p.isPlayerDead) continue;
            if(!medicalViews.TryGetValue(p,out var view)) medicalViews[p]=view=new MedicineView();
            var item=Cases.Held(p);
            var kit=Storage.Get(item);
            int slot=session.OfferedSlot(p.actualClientId,kit);
            view.Bag(item,kit,slot);
            var report=p==owner?Body.State():session.Read(p.actualClientId);
            var pose=p==owner?Medicine.Pose(Body):session.Pose(p.actualClientId);
            view.Dress(p,report,pose,p==owner && !Native.Third && !Body.Crawling);
            var kind=session.Held(item);
            view.Unpack(item,kind,Medicine.Gesture(pose),p==owner?Body.Progress:-1);
            if(p==owner) view.Screen(item,kind,p,Measurement);
        }
        foreach(var pair in medicalViews)
            if(pair.Key==null || pair.Key.isPlayerDead || !pair.Key.isPlayerControlled)
            {
                pair.Value.Clear();
                oldViews.Add(pair.Key!);
            }
        foreach(var key in oldViews) medicalViews.Remove(key);
        oldViews.Clear();
    }

    partial void ClearMedicine()
    {
        foreach(var view in medicalViews.Values) view.Clear();
        medicalViews.Clear();
    }
}

internal sealed class MedicineView
{
    readonly List<GameObject> wraps=new();
    SkinnedMeshRenderer? suit,sleeves;
    ulong applied;
    Report support;
    const Report Splinted=(Report)(15<<18);

    static Transform? Find(Transform[] bones,Site site)
    {
        if((int)site>=12)
        {
            string spine=site==Site.Pelvis || site==Site.Abdomen?"spine.001":"spine.002";
            foreach(var bone in bones) if(bone!=null && bone.name==spine) return bone;
            return null;
        }
        var limb=(Limb)((int)site/3);
        bool leg=(int)limb<2,left=(int)limb%2==0;
        string side=left?"l":"r",full=left?"left":"right";
        Transform? top=null,lower=null,end=null;
        foreach(var bone in bones)
        {
            if(bone==null) continue;
            string name=bone.name.ToLowerInvariant().Replace("mixamorig:","").Replace("_","").Replace(".","");
            if(BoneNames.Match(bone.name,limb)) top=bone;
            if(leg?(name=="shin"+side || name==full+"leg" || name==full+"lowerleg"):
                (name=="arm"+side+"lower" || name=="lowerarm"+side || name=="forearm"+side || name==full+"forearm")) lower=bone;
            if(leg?(name=="foot"+side || name==full+"foot"):(name=="hand"+side || name==full+"hand")) end=bone;
        }
        return (int)site%3==0?top??lower:(int)site%3==2?end??lower??top:lower??top;
    }

    void Wrap(Transform[] bones,Site site,bool pressure,bool splint)
    {
        var bone=Find(bones,site);
        if(bone==null) return;
        bool torso=(int)site>=12;
        bool leg=(int)site<6;
        float width=torso?.53f:leg?((int)site%3==0?.255f:.193f):.173f;
        float depth=torso?.395f:width;
        var axis=bone.childCount==0?bone.up:bone.GetChild(0).position-bone.position;
        if(axis.sqrMagnitude<.0001f) axis=bone.up;
        var band=new GameObject(splint?"LT splint":"LT dressing");
        wraps.Add(band);
        band.transform.SetPositionAndRotation(bone.position+axis.normalized*(torso?.055f:
            (int)site%3==2?.025f:Mathf.Min(.18f,axis.magnitude*.49f)),
            Quaternion.FromToRotation(bone.up,axis.normalized)*bone.rotation);
        band.transform.SetParent(bone,true);
        if(splint)
        {
            foreach(float sign in new[]{-1f,1f})
            {
                World.Part(band,PrimitiveType.Cube,Vector3.right*(sign*width*.51f),
                    new Vector3(.026f,leg?.35f:.259f,.054f),0xCF8139);
                World.Part(band,PrimitiveType.Cylinder,Vector3.up*(sign*(leg?.118f:.085f)),
                    new Vector3(width+.04f,.016f,depth+.025f),0xE2D9B6);
            }
        }
        else
        {
            World.Part(band,PrimitiveType.Cylinder,Vector3.zero,new Vector3(width,.054f,depth),0xE5DABE);
            World.Part(band,PrimitiveType.Cylinder,Vector3.zero,new Vector3(width+.005f,.023f,depth+.005f),
                pressure?0x772B29:0xB9AA8E);
        }
    }

    void ClearWraps()
    {
        foreach(var obj in wraps) if(obj!=null) Object.Destroy(obj);
        wraps.Clear();
    }

    internal void Dress(PlayerControllerB player,Report report,ulong pose,bool first)
    {
        var model=player.thisPlayerModel;
        var arms=first?player.thisPlayerModelArms:null;
        ulong masks=pose&0xffffffffff00UL;
        var flags=report&(Splinted|Report.Loss);
        if(applied==masks && support==flags && suit==model && sleeves==arms) return;
        ClearWraps();
        applied=masks; support=flags; suit=model; sleeves=arms;
        if(model==null || (masks==0 && (flags&Splinted)==0)) return;
        var all=model.bones;
        var hands=arms!=null?arms.bones:all;
        for(int i=0;i<(int)Site.None;i++)
        {
            if((Medicine.Dressings(pose)&(1<<i))==0 ||
                (i<12 && (flags&TraumaState.Flag((Limb)(i/3)))!=0)) continue;
            Wrap(i>=6 && i<12?hands:all,(Site)i,(Medicine.Pressure(pose)&(1<<i))!=0,false);
        }
        for(int i=0;i<4;i++)
            if((flags&TraumaState.SupportBit((Limb)i))!=0 && (flags&TraumaState.Flag((Limb)i))==0)
                Wrap(i<2?all:hands,Anatomy.Part((Limb)i,1),false,true);
    }

    Transform? wrapped,seal;
    float start;
    Care previous;
    bool peeled;

    internal void Unpack(GrabbableObject? prop,Supply kind,Care care,float progress)
    {
        var model=kind!=Supply.Empty && kind==MedicalKit.Required(care)?Native.MedicalModel(prop):null;
        if(wrapped!=model || previous!=care || model==null)
        {
            if(seal!=null) Object.Destroy(seal.gameObject);
            wrapped=model; seal=null; previous=care; start=Time.time; peeled=false;
        }
        if(model==null || peeled) return;
        // Remote viewers run the same short gesture locally, without frame packets.
        if(progress<0) progress=(Time.time-start)/TraumaState.Seconds(care);
        float peel=Medicine.Unpack(progress);
        if(peel>=1)
        {
            if(seal!=null) Object.Destroy(seal.gameObject);
            seal=null; peeled=true; return;
        }
        if(seal==null)
        {
            var strip=Group("LT tamper seal",model,Vector3.zero);
            seal=strip.transform;
            float width=kind switch
            {
                Supply.Epinephrine=>.052f,Supply.Relief=>.09f,Supply.Tank=>.149f,Supply.BloodBag=>.16f,
                Supply.Oxygen=>.19f,Supply.Splint=>.18f,_=>.225f
            };
            float depth=kind==Supply.BloodBag?.06f:kind==Supply.Pressure?.14f:width;
            World.Part(strip,PrimitiveType.Cube,Vector3.zero,new Vector3(width,.042f,depth),0xE2DFCE);
            World.Part(strip,PrimitiveType.Cube,Vector3.right*(width*.52f),new Vector3(.034f,.046f,depth+.003f),0xA43931);
        }
        seal.localPosition=new Vector3(.17f*peel,.065f*Mathf.Sin(peel*Mathf.PI),0);
        seal.localRotation=Quaternion.Euler(0,20*peel,-75*peel);
        seal.localScale=Vector3.one*(1-peel*peel);
    }

    Transform? device;
    TextMeshProUGUI? readout;
    Quaternion resting;

    internal void Screen(GrabbableObject? item,Supply kind,PlayerControllerB player,string measurement)
    {
        var model=kind==Supply.Monitor || kind==Supply.Scanner?Native.MedicalModel(item):null;
        if(device!=model || model==null)
        {
            if(device!=null) device.localRotation=resting;
            if(readout!=null) Object.Destroy(readout.transform.parent.gameObject);
            readout=null; device=null;
        }
        if(model==null || player.gameplayCamera==null || HUDManager.Instance?.chatText==null) return;
        if(readout==null)
        {
            device=model;
            resting=model.localRotation;
            var panel=new GameObject("LT instrument LCD",typeof(RectTransform),typeof(Canvas));
            panel.transform.SetParent(model,false);
            panel.transform.localPosition=new Vector3(0,.016f,-.039f);
            panel.transform.localScale=Vector3.one*.0005f;
            ((RectTransform)panel.transform).sizeDelta=new Vector2(296,166);
            var canvas=panel.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.WorldSpace;
            canvas.worldCamera=player.gameplayCamera;
            var label=new GameObject("LT measurement",typeof(RectTransform));
            label.transform.SetParent(panel.transform,false);
            readout=label.AddComponent<TextMeshProUGUI>();
            readout.rectTransform.sizeDelta=new Vector2(288,162);
            readout.font=HUDManager.Instance.chatText.font;
            readout.color=new Color32(104,255,194,255);
            readout.enableAutoSizing=true;
            readout.fontSizeMin=12; readout.fontSizeMax=kind==Supply.Monitor?38:29;
            readout.alignment=TextAlignmentOptions.Center;
            readout.raycastTarget=false;
        }
        // The LCD stays attached to the handheld model. Turn its face toward the wearer.
        if(!Native.Third) model.rotation=player.gameplayCamera.transform.rotation;
        else model.localRotation=resting;
        string text=measurement.Length==0?"[LMB] READ":measurement;
        if(readout.text!=text) readout.text=text;
    }

    GrabbableObject? bag;
    GameObject? tray;
    Transform? hinge;
    readonly GameObject?[] contents=new GameObject?[MedicalKit.Size];
    readonly Supply[] stock=new Supply[MedicalKit.Size];
    float opened;

    static GameObject Group(string name,Transform parent,Vector3 position)
    {
        var obj=new GameObject(name);
        obj.transform.SetParent(parent,false);
        obj.transform.localPosition=position;
        return obj;
    }

    // Fit the hinged insert to the carrier, including converted belt bags.
    void Open(GrabbableObject prop)
    {
        bag=prop;
        var bounds=new Bounds(Vector3.zero,new Vector3(.28f,.14f,.16f));
        foreach(var mesh in prop.GetComponentsInChildren<MeshFilter>())
        {
            if(mesh.sharedMesh==null) continue;
            var b=mesh.sharedMesh.bounds;
            var toBag=prop.transform.worldToLocalMatrix*mesh.transform.localToWorldMatrix;
            for(int i=0;i<8;i++)
                bounds.Encapsulate(toBag.MultiplyPoint3x4(new Vector3((i&1)==0?b.min.x:b.max.x,
                    (i&2)==0?b.min.y:b.max.y,(i&4)==0?b.min.z:b.max.z)));
        }
        tray=Group("LT medical tray",prop.transform,new Vector3(bounds.center.x,bounds.max.y,bounds.center.z));
        tray.transform.localScale=new Vector3(bounds.size.x,1,bounds.size.z);
        World.Part(tray,PrimitiveType.Cube,Vector3.zero,new Vector3(1,.018f,1),0x212928);
        World.Part(tray,PrimitiveType.Cube,Vector3.up*.015f,new Vector3(.025f,.03f,1),0x59685A);
        World.Part(tray,PrimitiveType.Cube,Vector3.up*.015f,new Vector3(1,.03f,.025f),0x59685A);
        hinge=Group("LT hinge",tray.transform,new Vector3(0,.046f,.5f)).transform;
        World.Part(hinge.gameObject,PrimitiveType.Cube,Vector3.back*.5f,new Vector3(1,.024f,1),0x803934);
        World.Part(hinge.gameObject,PrimitiveType.Cube,new Vector3(0,0,-.5f),new Vector3(.38f,.027f,.16f),0xF5EBDD);
        World.Part(hinge.gameObject,PrimitiveType.Cube,new Vector3(0,0,-.5f),new Vector3(.1f,.027f,.56f),0xF5EBDD);
    }

    internal void Bag(GrabbableObject? prop,MedicalKit? kit,int slot)
    {
        if(tray!=null && prop!=bag) RemoveBag();
        if(prop==null || kit==null || slot<0)
        {
            if(tray==null) return;
            opened=Mathf.MoveTowards(opened,0,Time.deltaTime*5);
            if(opened<=0) { RemoveBag(); return; }
        }
        else
        {
            if(tray==null) Open(prop);
            opened=Mathf.MoveTowards(opened,1,Time.deltaTime*4);
            for(int i=0;i<contents.Length;i++)
            {
                if(stock[i]!=kit[i])
                {
                    if(contents[i]!=null) Object.Destroy(contents[i]);
                    stock[i]=kit[i];
                    if(stock[i]==Supply.Empty) {contents[i]=null;continue;}
                    var cell=contents[i]=Group("LT "+stock[i],tray!.transform,
                        new Vector3((i%2-.5f)*.5f,.024f,(i/2-.5f)*.5f));
                    World.Part(cell,PrimitiveType.Cube,Vector3.zero,new Vector3(.37f,.03f,.36f),0xEADDBD);
                    World.Part(cell,PrimitiveType.Cube,Vector3.zero,new Vector3(.1f,.032f,.37f),0x973E33);
                }
                if(contents[i]!=null) contents[i]!.transform.localScale=Vector3.one*(i==slot?1:.77f);
            }
        }
        hinge!.localRotation=Quaternion.Euler(112*Mathf.SmoothStep(0,1,opened),0,0);
    }

    void RemoveBag()
    {
        if(tray!=null) Object.Destroy(tray);
        bag=null; tray=null; hinge=null; opened=0;
        System.Array.Clear(contents,0,contents.Length);
        System.Array.Clear(stock,0,stock.Length);
    }

    internal void Clear()
    {
        RemoveBag();
        ClearWraps();
        if(seal!=null) Object.Destroy(seal.gameObject);
        if(device!=null) device.localRotation=resting;
        if(readout!=null) Object.Destroy(readout.transform.parent.gameObject);
        device=null; readout=null;
    }
}

internal static partial class Native
{
    internal static Transform? MedicalModel(GrabbableObject? prop)=>
        table.TryGetValue(Cases.Id(prop),out var e) && e.model!=null && e.bound?e.model.transform:null;
}
