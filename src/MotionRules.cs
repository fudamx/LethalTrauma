using System;
namespace LethalTrauma;

internal static class MotionRules
{
    // Exact order statistic without sorting the entire support surface.
    internal static float SupportHeight(System.Collections.Generic.List<float> data)
    {
        int k=data.Count/50,left=0,right=data.Count-1;
        while(left<right)
        {
            float pivot=data[(left+right)/2];
            int i=left,j=right;
            while(i<=j)
            {
                while(data[i]<pivot) i++;
                while(data[j]>pivot) j--;
                if(i>j) break;
                float t=data[i];data[i++]=data[j];data[j--]=t;
            }
            if(k<=j) right=j;
            else if(k>=i) left=i;
            else break;
        }
        return data[k];
    }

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
            if(weight[a]>0 || weight[b]>0 || weight[c]>0) continue;
            indices[n++]=a;indices[n++]=b;indices[n++]=c;
        }
        if(n!=indices.Length) Array.Resize(ref indices,n);
        return indices;
    }

    internal static bool FirstPerson(bool owner,bool third,bool living,bool incapacitated)=>
        owner && !third && living && !incapacitated;

    internal static float CameraRadius(float radius)=>Math.Clamp(radius,0,.12f);

    // Smooth maximum with a flat tangent at the safety plane.
    internal static float FloorHeight(float height,float feet)
    {
        float bottom=GlassRules.CameraHeight(feet,feet)+.001f;
        if(!float.IsFinite(height) || height<=bottom-.04f) return bottom;
        if(height>=bottom+.04f) return height;
        float d=height-bottom+.04f;
        return bottom+d*d/.16f;
    }

    internal static bool ArmBone(string name)
    {
        string key=name.ToLowerInvariant().Replace("_","").Replace("-","").Replace(".","");
        return BoneNames.Sleeve(name)!=Report.None || key.Contains("shoulder") || key.Contains("clavicle")
            || key.Contains("upperarm") || key.Contains("lowerarm") || key.Contains("forearm")
            || key.Contains("hand") || key.Contains("finger") || key.Contains("thumb")
            || key.Contains("wrist") || key.Contains("elbow") || key.StartsWith("armllower") || key.StartsWith("armrlower");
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
