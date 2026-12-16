using System;
namespace LethalTrauma;

internal static class MotionRules
{
    internal static void Stagger(ref float x,ref float y,float tilt)
    {
        if(tilt<=0 || y==0) return;
        // A positive helmet roll leans to the left. Never move an idle player.
        float angle=.22f*tilt*tilt*Math.Sign(y);
        float c=(float)Math.Cos(angle),s=(float)Math.Sin(angle);
        float old=x;
        x=old*c-y*s;
        y=old*s+y*c;
    }

    internal static float Approach(float current,float target,float rate,float dt) =>
        current+(target-current)*(1f-(float)Math.Exp(-rate*Math.Max(0,dt)));
    internal static float Limp(Report state,byte fittings=0)
    {
        float Severity(Limb side)=>(state&TraumaState.FractureBit(side))!=0?1:
            (state&TraumaState.SupportBit(side))!=0?.42f:0;
        float injury=Severity(Limb.LeftLeg)-Severity(Limb.RightLeg);
        if(injury!=0) return injury;
        return TraumaState.MetalStep(fittings,true)?.55f:TraumaState.MetalStep(fittings,false)?-.55f:0;
    }
    internal static float Plant(float lift)=>1-Math.Clamp((lift-.035f)/.15f,0,1);
    internal static bool Gear(string key)=>key.Contains("backpack") || key.Contains("tank") ||
        key.Contains("oxygen") || key.Contains("airpack") || key.Contains("helmet") || key.Contains("visor");

    internal static bool EquipmentBone(string key)=>BoneNames.Match(key,Limb.Head) || Gear(key);

    internal static int[] SuitFaces(int[] indices,float[] weight)
    {
        int n=0;
        for(int i=0;i<indices.Length;i+=3)
        {
            int a=indices[i],b=indices[i+1],c=indices[i+2];
            if(weight[a]>.5f && weight[b]>.5f && weight[c]>.5f) continue;
            indices[n++]=a;indices[n++]=b;indices[n++]=c;
        }
        if(n!=indices.Length) Array.Resize(ref indices,n);
        return indices;
    }

    internal static bool FirstPerson(bool owner,bool third,bool living,bool incapacitated)=>
        owner && !third && living && !incapacitated;

    internal static float BodyLead(bool crawl,float chestZ,float eyeZ,float downward=0,float neckZ=float.NegativeInfinity)
    {
        float t=Math.Clamp((downward-.25f)/.65f,0,1);
        float pitch=t*t*(3-2*t);
        float front=Math.Max(chestZ+(crawl?.50f:.36f),neckZ+.24f);
        return Math.Clamp(front+.10f*pitch-eyeZ,0,crawl?1.1f:.65f);
    }

    internal static float Downhill(float alignment,float normalY)
    {
        if(normalY<=.55f || Math.Abs(alignment)<=.1f) return 1;
        float grade=alignment*(float)Math.Sqrt(Math.Max(0,1-normalY*normalY));
        if(Math.Abs(grade)<=.1f) return 1;
        return Math.Clamp(1+(grade>0?.27f:.82f)*(grade-Math.Sign(grade)*.1f),.48f,1.18f);
    }

    internal const float ThighCut=.32f;

    internal static float CrawlPitch(float degrees)=>Math.Clamp(degrees,-85f,78f);

    internal static bool Torso(string bone)=>bone is "spine" or "hips" or "pelvis" or "mixamorig:hips"
        or "spine.001" or "spine.002" or "spine.003" or "chest" or "upperchest"
        or "mixamorig:spine" or "mixamorig:spine1" or "mixamorig:spine2";
}
