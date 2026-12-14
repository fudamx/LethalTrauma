using System;

namespace LethalTrauma;

// Consecutive groups of three follow Limb order. Each site occupies four bits.
internal enum Site { LeftThigh,LeftShin,LeftFoot,RightThigh,RightShin,RightFoot,
    LeftShoulder,LeftForearm,LeftHand,RightShoulder,RightForearm,RightHand,
    Neck,Abdomen,Eye,Ear,Head,Chest,Pelvis,Lung,None }
internal enum Lesion { None,Bruise,Dislocation,Hairline,Fracture,Shattered }
internal struct Anatomy
{
    internal ulong Low,High;
    internal bool Any=>Low!=0 || High!=0;
    internal Lesion this[Site site]
    {
        get
        {
            int i=(int)site;
            if((uint)i>=(int)Site.None) return 0;
            int value=(int)(((i<16?Low:High)>>(4*(i%16)))&15);
            return value<=(int)Lesion.Shattered?(Lesion)value:0;
        }
        set
        {
            int i=(int)site;
            if((uint)i>=(int)Site.None) return;
            int shift=4*(i%16);
            ulong mask=~(15UL<<shift),bits=(ulong)value<<shift;
            if(i<16) Low=(Low&mask)|bits;
            else High=(High&mask)|bits;
        }
    }
    internal static Site Part(Limb limb,int segment)=>limb==Limb.Head?Site.Head:(Site)(3*(int)limb+Math.Clamp(segment,0,2));
    internal static Lesion Grade(int loss,int threshold)
    {
        int n=Math.Max(1,threshold);
        if(loss<=0) return 0;
        if(loss<n) return loss>=n*.75f?Lesion.Dislocation:Lesion.Bruise;
        return loss>=n*2?Lesion.Shattered:loss>=n*1.4f?Lesion.Fracture:Lesion.Hairline;
    }
    internal void Record(Site area,Lesion kind)
    {
        if(kind>this[area]) this[area]=kind;
    }
    internal void Remove(Limb limb)
    {
        for(int i=0;i<3;i++) this[Part(limb,i)]=0;
    }
    internal Site Worst(Limb limb)
    {
        var worst=Site.None;
        for(int i=0;i<3;i++)
        {
            var site=Part(limb,i);
            if(this[site]>this[worst]) worst=site;
        }
        return worst;
    }
    internal static string Name(Site site)=>site switch
    {
        Site.LeftThigh or Site.RightThigh=>"Thigh",
        Site.LeftShin or Site.RightShin=>"Shin",
        Site.LeftFoot or Site.RightFoot=>"Foot",
        Site.LeftShoulder or Site.RightShoulder=>"Shoulder",
        Site.LeftForearm or Site.RightForearm=>"Forearm",
        Site.LeftHand or Site.RightHand=>"Hand",
        _=>site.ToString()
    };
    internal static string Label(Lesion kind)=>kind switch
    {
        Lesion.Bruise=>"Bruised",Lesion.Dislocation=>"Dislocated",
        Lesion.Hairline=>"Fracture I",Lesion.Fracture=>"Fracture II",Lesion.Shattered=>"Fracture III",_=>"OK"
    };
    internal string Symptoms()
    {
        string s="";
        for(int i=(int)Site.Neck;i<=(int)Site.Ear;i++)
            if(this[(Site)i]!=0) s+=(s==""?"":" / ")+Name((Site)i);
        return s;
    }
}

internal sealed partial class TraumaState
{
    internal Anatomy Details,ExamDetails;
    internal float Ring,Blur;
    internal float Dizziness=>Math.Min(1,concussion/12);
    internal float Hearing=>Math.Max(Math.Min(1,Ring/8),Dizziness*.36f);
    internal float Sight=>Math.Max(Math.Min(1,Blur/10),Dizziness*.35f);
    internal float GripPenalty=>HandDelay(Details,State());
    internal static float HandDelay(Anatomy chart,Report report)
    {
            float penalty=0;
            for(int i=2;i<4;i++)
            {
                var arm=(Limb)i;
                if((report&(SupportBit(arm)|Flag(arm)))!=0) continue;
                float delay=0;
                for(int j=0;j<3;j++)
                {
                    var grade=chart[Anatomy.Part(arm,j)];
                    if(grade!=0) delay=Math.Max(delay,(.035f+.035f*j)+.016f*(int)grade);
                }
                penalty+=delay;
            }
            return penalty;
    }
    internal void Detail(Site site,Lesion kind)
    {
        if(site==Site.None || Terminal || kind==0) return;
        if((int)site<12)
        {
            var limb=(Limb)((int)site/3);
            if(Lost(limb)!=0) return;
            if(kind>=Lesion.Dislocation && kind>Details[site]) limbs[(int)limb]=Condition.Broken;
        }
        Details.Record(site,kind);
        if(site==Site.Eye) Blur=Math.Max(Blur,kind==Lesion.Bruise?24:60);
        if(site==Site.Ear) Ring=Math.Max(Ring,kind==Lesion.Bruise?18:50);
        if(site==Site.Neck && kind>=Lesion.Fracture) Injure(Report.Internal);
        if(site==Site.Abdomen && kind>=Lesion.Fracture) Injure(Report.Internal);
        Pain=Math.Max(Pain,.12f*(int)kind);
        Cancel();
    }
    internal void Localize(CauseOfDeath cause,int loss,Site site)
    {
        if(cause==CauseOfDeath.Blast && loss>=15) Detail(Site.Ear,loss>=40?Lesion.Fracture:Lesion.Bruise);
        if(cause==CauseOfDeath.Blast && loss>=35) Detail(Site.Eye,Lesion.Bruise);
        if(cause==CauseOfDeath.Strangulation && loss>0) site=Site.Neck;
        if(site==Site.None && cause==CauseOfDeath.Crushing && loss>=20) site=Site.Abdomen;
        if(site==Site.None && cause==CauseOfDeath.Scratching && loss>=20) site=Site.Eye;
        if(site==Site.Head && loss>=15) Injure(Report.Concussion);
        if(site==Site.Pelvis && loss>=25) Injure(Report.Pelvis);
        if(site==Site.Chest && loss>=20) Injure(Report.Ribs);
        if(site!=Site.None) Detail(site,loss>=40?Lesion.Fracture:Lesion.Bruise);
        
    }
    internal float GaitScale
    {
        get
        {
            float scale=1;
            for(int i=0;i<2;i++)
            {
                var limb=(Limb)i;
                var worst=Details.Worst(limb);
                var lesion=Details[worst];
                if(lesion==0 || this[limb]==Condition.Splinted) continue;
                float effect=lesion switch {Lesion.Bruise=>.95f,Lesion.Dislocation=>.92f,Lesion.Fracture=>.88f,Lesion.Shattered=>.65f,_=>1};
                if(lesion!=Lesion.Hairline) effect-=.015f*((int)worst%3);
                scale=Math.Min(scale,effect);
            }
            return scale;
        }
    }
}
