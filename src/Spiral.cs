using UnityEngine;
using GameNetcodeStuff;
using System.Collections.Generic;
using Object=UnityEngine.Object;
namespace LethalTrauma;

internal sealed class Spiral
{
    readonly Dictionary<PlayerControllerB,(GameObject model,float born,Transform? neck)> active=new();
    readonly List<PlayerControllerB> gone=new();

    internal void Update(FieldSession link)
    {
        gone.Clear();
        foreach(var pair in active)
        {
            var p=pair.Key;
            if(p==null || p.isPlayerDead || !p.isPlayerControlled || (link.Missing(p.actualClientId)&Report.Spring)==0)
            {Object.Destroy(pair.Value.model);gone.Add(p!);}
        }
        foreach(var p in gone) active.Remove(p);
    }
    internal void Draw(PlayerControllerB p,Transform? hips)
    {
        if(!active.TryGetValue(p,out var entry))
        {
            var go=new GameObject("LT neck spring");
            Transform? neck=null;
            if(hips!=null) foreach(var b in hips.GetComponentsInChildren<Transform>())
                if(BoneNames.Match(b.name,Limb.Head)){neck=b;break;}
            const int n=72;
            Vector3 Point(int i)
            {
                float a=i*Mathf.PI/8;
                return new Vector3(.087f*Mathf.Cos(a),.44f*i/n,.087f*Mathf.Sin(a));
            }
            for(int i=0;i<n;i++)
            {
                var a=Point(i);var b=Point(i+1);
                World.Part(go,PrimitiveType.Cylinder,(a+b)*.5f,new Vector3(.024f,(a-b).magnitude*.57f,.024f),0x6B685E);
                go.transform.GetChild(i).localRotation=Quaternion.FromToRotation(Vector3.up,b-a);
            }
            entry=(go,Time.time,neck);
            active[p]=entry;
        }
        var t=entry.model.transform;
        var axis=hips==null ? p.transform.up : (entry.neck==null?-p.transform.forward:(entry.neck.position-hips.position).normalized);
        var basePoint=entry.neck!=null?entry.neck.position : hips!=null? hips.position+axis*.57f:p.transform.position+Vector3.up*1.48f;
        t.SetPositionAndRotation(basePoint-axis*.045f,Quaternion.FromToRotation(Vector3.up,axis));
        float age=Time.time-entry.born;
        t.localScale=new Vector3(1,Mathf.Max(.015f,1-Mathf.Exp(-age*6)*Mathf.Cos(age*16)),1);
    }
    internal void Clear(){foreach(var a in active.Values)Object.Destroy(a.model);active.Clear();}
}
